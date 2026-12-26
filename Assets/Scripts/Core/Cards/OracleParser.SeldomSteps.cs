using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Sentences of seldom played cards that go on from what the first step did: what was milled, exiled, moved or copied, and what
    // happens otherwise.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] StepRewords = new[]
        {
            // "That Hero" is the creature that was just mentioned. Cards and things that are no creatures stay as they are.
            (@"\bthat (?!Aura|Equipment|Saga|Vehicle|Food|Treasure|Clue|Forest|Island|Swamp|Plains|Mountain|Gate|Desert|Curse|Class|Room|Case|Siege|Blood|Map)(?-i:[A-Z][a-z]+)(?='s | |[.,])(?! (?:cards?|spells?|tokens?|[A-Z]))", "that creature"),
            (@"^(Whenever an? Vehicle you control enters, )it becomes an artifact creature", "$1that Vehicle becomes an artifact creature"),
            (@"\b(mill an? [a-z]+|mill [a-z]+ cards) and choose an opponent at random\. ", "$1. Choose an opponent at random. "),
            (@"\b(with base power and toughness \d+/\d+) and ([a-z]+)\b(?=[.,])", "$1 and has $2"),
            (@"\b(if ~ dealt damage to another creature this turn, put an? \+1/\+1 counter on) it\b", "$1 ~"),
            (@"^For each of (up to X target [a-z ]+?), (create an? [^.""]*?Aura enchantment token named [A-Z][A-Za-z ]+?) attached to that creature\. Those tokens have enchant creature and (""[^""]+"")", "$2 with enchant creature and $3 attached to $1."),
            (@"\bdiscards all cards from their hand, then draws that many cards plus one\b", "discards their hand, then draws that many cards plus one")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Nouns, conditions and amounts

        private static readonly Regex OwnedElsewhere = new Regex("^(?<noun>.+?) you own but don't control$", Options);
        private static readonly Regex KindsOfCreature = new Regex("^(?<non>nontoken )?(?<kinds>(?-i:[A-Z][a-z]+)(?:, (?-i:[A-Z][a-z]+))*,? (?:or|and/or) (?-i:[A-Z][a-z]+))(?<rest>(?: creature)? card| creature)$", Options);
        private static readonly Regex BlocksEquipped = new Regex("^(?<noun>.+?) that's blocking (?<what>equipped creature|enchanted creature)$", Options);

        private bool AddStepQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = OwnedElsewhere.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => card.OwnerId == c.ControllerId && card.ControllerId != c.ControllerId);
                text = match.Groups["noun"].Value;
                return true;
            }
            match = BlocksEquipped.Match(text);
            if (match.Success)
            {
                // Once it is a target, moving the Equipment to another creature changes nothing.
                conditions.Add((card, c) => (c.SourceThen != null ? c.SourceThen.HostId : c.Source.AttachedToId) is int host && c.State.Combat?.FindBlockedBy(card.InstanceId).Any(a => a.CardId == host) == true);
                text = match.Groups["noun"].Value;
                return true;
            }
            match = KindsOfCreature.Match(text);
            if (match.Success)
            {
                var kinds = Regex.Matches(match.Groups["kinds"].Value, "[A-Z][a-z]+").Cast<Match>().Select(k => ParseType(k.Value)).ToList();
                if (kinds.Contains(null)) return false;
                conditions.Add((card, _) => kinds.Any(card.Effective.HasType));
                text = match.Groups["non"].Value + match.Groups["rest"].Value.Trim();
                return true;
            }
            return false;
        }

        private static readonly Regex MovedCardValue = new Regex("^the (?<how>exiled|sacrificed|discarded|milled) card's mana value is (?<n>\\d+) or (?<side>greater|less)$", Options);
        private static readonly Regex FirstOfGame = new Regex("^~ is the first spell you've cast this game$", Options);
        private static readonly Regex TemptedOften = new Regex("^the Ring has tempted you (?<n>[a-z]+) or more times this game$", Options);
        private static readonly Regex SneakedIn = new Regex("^(?:~|its|it|her|his|their)(?:'s)? sneak cost was paid this turn$", Options);

        private Condition ParseStepCondition(string text)
        {
            var match = MovedCardValue.Match(text);
            if (match.Success)
            {
                var (n, isMore, to) = (int.Parse(match.Groups["n"].Value), match.Groups["side"].Value.Equals("greater", StringComparison.OrdinalIgnoreCase), match.Groups["how"].Value.Equals("exiled", StringComparison.OrdinalIgnoreCase) ? ZoneType.Exile : ZoneType.Graveyard);
                return new Condition(text, c => c.MovedCards.Any(o => o.To == to && (isMore ? o.Card.ManaValue >= n : o.Card.ManaValue <= n)));
            }
            if (FirstOfGame.IsMatch(text)) return new Condition(text, c => c.State.SpellsCast.All(o => o.PlayerId != c.ControllerId));
            match = TemptedOften.Match(text);
            if (match.Success) return new Condition(text, c => c.Controller.TimesTempted >= ParseWord(match.Groups["n"].Value.ToLowerInvariant()));
            if (SneakedIn.IsMatch(text) && !_isSpell && ParseCondition("~ entered this turn") is Condition isNew) return new Condition(text, c => isNew.IsMet(c) && Condition.CastWith("Sneak").IsMet(c));
            return null;
        }

        private static readonly Regex WhoLostCreatures = new Regex("^(?:the number of )?opponents? who controlled an? (?<what>[a-z]+) (?<how>returned|destroyed|exiled|sacrificed) this way$", Options);
        private static readonly Regex BuriedPermanents = new Regex("^the number of permanents put into graveyards from the battlefield this turn$", Options);

        private Amount ParseStepAmount(string text)
        {
            var match = WhoLostCreatures.Match(text);
            if (match.Success && ParseType(match.Groups["what"].Value) is string type)
            {
                var to = match.Groups["how"].Value.ToLowerInvariant() == "returned" ? ZoneType.Hand : match.Groups["how"].Value.ToLowerInvariant() == "exiled" ? ZoneType.Exile : ZoneType.Graveyard;
                return new Amount(text, c => c.MovedCards.Where(o => o.From == ZoneType.Battlefield && o.To == to && o.Card.Looks.HasType(type) && o.Card.ControllerId != c.ControllerId).Select(o => o.Card.ControllerId).Distinct().Count());
            }
            return BuriedPermanents.IsMatch(text) ? PermanentsBuried : null;
        }

        /// <summary>For gravestorm.</summary>
        private static readonly Amount PermanentsBuried = new Amount("the permanents put into graveyards from the battlefield this turn",
            c => c.State.History.Count(e => e.Type == TriggerType.Dies));

        private static readonly Regex KnownFromEvent = new Regex("^(?:that amount|the amount of life you (?:gained|lost)|the number of cards looked at while scrying this way|the number of counters on that creature)$", Options);

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomSteps =
        {
            new Rule(@"(?<who>that player|you|target player|target opponent) (?:discards?|discard) (?:their|your) hand, then draws? that many cards plus one", (p, m) =>
                p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who ? new Script(c => SeldomStep.Rummage(c, who)) : null),
            new Rule(@"(?<cards>~|it|that creature) attacks that player this (?:combat|turn) if able", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? p.On(m, cards => new Act(c =>
                {
                    if (!(who.Find(c).FirstOrDefault() is PlayerState player)) return;
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Keywords = new[] { Keyword.MustAttackPlayer + player.PlayerId } }, Duration.EndOfTurn, c.ControllerId));
                })) : null),
            new Rule(@"it's (?<look>an? \d+/\d+ [A-Za-z ]+? creature(?: with [a-z, ]+?)? in addition to its other types)", (p, m) => p.ParseBecoming("it becomes " + m.Groups["look"].Value)),
            new Rule(@"(?<who>its controller) searches their library for (?<what>[^,]+), puts it onto the battlefield tapped with a (?<type>[a-z]+) counter on it, then shuffles", (p, m) =>
                p.ParseSentence($"{m.Groups["who"].Value} searches their library for {m.Groups["what"].Value}, puts it onto the battlefield tapped, then shuffles") is Effect search ? new Sequence(search, new Act(c =>
                {
                    foreach (var moved in c.MovedCards.Where(o => o.From == ZoneType.Library && o.To == ZoneType.Battlefield).ToList()) c.Game.AddCounters(moved.Card.CardId, m.Groups["type"].Value.ToLowerInvariant(), 1);
                })) : null),
            new Rule(@"it fights up to one target creature you don't control with the same mana value", (p, m) =>
            {
                var one = p._scope.It;
                var other = one?.Text != CardSet.TriggerCard.Text ? null : p.ParseCards("up to one target creature you don't control");
                if (other == null) return null;
                var last = p._scope.Targets.Count - 1;
                p._scope.Targets[last] = p._scope.Targets[last].Narrow(new CardFilter("creature with the same mana value") { Where = (card, c) => c.Trigger?.Card != null && card.ManaValue == c.Remember(c.Trigger.Card).ManaValue });
                return new Fight(one, other);
            }),
            new Rule(@"it deals (?<n>\d+) damage to target opponent or planeswalker and (?<two>\d+) damage to up to one target creature that player or that planeswalker's controller controls", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec("target opponent or planeswalker", new CardFilter("planeswalker", "Planeswalker")) { Players = Side.Opponent });
                p._scope.Targets.Add(new TargetSpec("up to one target creature that player controls", new CardFilter("creature", "Creature"))
                {
                    IsOptional = true,
                    FitsAfter = (target, before, state) => target.CardId is int id && before.Count > first
                        && (before[first].PlayerId ?? (before[first].CardId is int walker ? state.GetCard(walker).ControllerId : -1)) == state.GetCard(id).ControllerId
                });
                return new Act(c =>
                {
                    var from = c.Source.InstanceId;
                    var hits = new[] { (c.Targets[first], int.Parse(m.Groups["n"].Value)), (c.Targets[first + 1], int.Parse(m.Groups["two"].Value)) }.Where(h => !h.Item1.IsNone).ToList();
                    c.Game.DealDamage(from, hits);
                });
            }),
            new Rule(@"remove all but one \+1/\+1 counter from (?:it|~), then you gain 1 life for each \+1/\+1 counter removed this way", (p, m) => new Act(c =>
            {
                var gone = Math.Max(0, c.Source.GetCounters(CounterType.PlusOnePlusOne) - 1);
                if (gone == 0) return;
                c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, -gone);
                c.Game.ChangeLife(c.ControllerId, gone);
            })),
            new Rule(@"it gains bloodthirst (?<n>\d+)", (p, m) =>
                p._scope.IsAboutCastSpell ? new Act(c => SeldomStep.GrowIfBloodied(c, int.Parse(m.Groups["n"].Value))) : null)
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomStepPassages =
        {
            // "Draw a card if it has seven or more counters on it. If it doesn't, scry 1."
            new Rule(@"(?<before>[^""]+?\. )??(?:Then )?(?<does>[^.""]+?) if (?<if>[^.,""]+)\. (?:Otherwise|If (?:it|you|they) (?:doesn't|don't|isn't|aren't)), (?<else>[^.""]+)\.(?<rest>.*)", (p, m) =>
            {
                var before = m.Groups["before"].Success ? p.ParseEffect(m.Groups["before"].Value.Trim()) : new Sequence();
                var condition = before == null ? null : p.ParseCondition(m.Groups["if"].Value);
                var (it, that) = (p._scope.It, p._scope.That);
                var does = condition == null ? null : p.ParseSentence(m.Groups["does"].Value);
                (p._scope.It, p._scope.That) = (it, that);
                var otherwise = does == null ? null : p.ParseSentence(m.Groups["else"].Value);
                return otherwise == null ? null : p.Then(m, new Sequence(before, new Conditional(condition, does, otherwise)));
            }),
            new Rule(@"(?<one>mills? [^.,]+), then (?<two>return any number of [^.]+\.)", (p, m) =>
            {
                var one = p.ParseSentence(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseEffect(m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule(@"(?<mill>mill (?:#) cards), then you may put an? (?<what>[^.]+?) card from among the milled cards on top of your library\.", (p, m) =>
            {
                var mill = p.ParseSentence(m.Groups["mill"].Value);
                var filter = mill == null ? null : p.ParsePileCards(m.Groups["what"].Value + " card");
                return filter == null ? null : new Sequence(mill, new Script(c => SeldomStep.PutBack(c, filter)));
            }),
            new Rule(@"For each opponent who has (?<n>[a-z]+) or more poison counters as you cast ~, put up to one target creature card from that player's graveyard onto the battlefield under your control\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                var n = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                p.AddTargetForEachGraveyard("creature card", new CardFilter("creature card", "Creature") { Where = (card, c) => c.State.GetPlayer(card.OwnerId).PoisonCounters >= n }, withYours: false, isOptional: true);
                var cards = p.FromTargets(start);
                return new Script(c => c.Game.PutOntoBattlefieldTogether(cards.Find(c).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false));
            }),
            new Rule(@"for each graveyard with an instant or sorcery card in it, exile target instant or sorcery card from that graveyard\. If two or more cards are exiled this way, choose one of them at random(?: and|\.) copy it\. You may cast the copy without paying its mana cost\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                p.AddTargetForEachGraveyard("instant or sorcery card", new CardFilter("instant or sorcery card", "Instant", "Sorcery"), withYours: true, isOptional: false);
                var cards = p.FromTargets(start);
                return new Script(c => SeldomStep.StealSpell(c, cards));
            }),
            new Rule(@"each player mills that many cards\. For each player, you may cast a card that player milled this way without paying its mana cost\.", (p, m) =>
                p._scope.ThatMuch is Amount many ? new Script(c => SeldomStep.MillAndCast(c, many)) : null),
            new Rule(@"Return (?<what>target [^.]+?) from your graveyard to your hand\. If (?<if>[^,.]+), instead return that card to the battlefield\.", (p, m) =>
            {
                var card = p.ParseCards(m.Groups["what"].Value + " from your graveyard");
                var condition = card == null ? null : p.ParseCondition(m.Groups["if"].Value);
                return condition == null ? null : new Script(c => condition.IsMet(c) ? c.Game.PutOntoBattlefieldTogether(card.Find(c).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false) : new ReturnToHand(card).Run(c));
            }),
            new Rule(@"Return up to two target creature cards from your graveyard to your hand\. If ~ was bargained, you may put one of those cards with mana value (?<n>\d+) or less onto the battlefield instead of putting it into your hand\.", (p, m) =>
            {
                var cards = p.ParseCards("up to two target creature cards from your graveyard");
                var condition = cards == null ? null : p.ParseCondition("~ was bargained");
                return condition == null ? null : new Script(c => SeldomStep.ReturnBetter(c, cards, condition.IsMet(c), int.Parse(m.Groups["n"].Value)));
            }),
            new Rule(@"exile a permanent card from your graveyard at random, then create a tapped token that's a copy of that card\. If the exiled card is a land card, repeat this process\.", (p, m) => new Script(SeldomStep.Remake)),
            new Rule(@"(?<may>You may [^.]+)\. If you do, choose a creature\. (?<then>Whenever that creature .+)", (p, m) =>
            {
                var cost = p.ParseCost(Regex.Replace(m.Groups["may"].Value, "^You may ", "", Options));
                if (cost == null || cost.HasX) return null;
                p._scope.It = p._scope.That = p._scope.Those = CardSet.Selected;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new OptionalMay(Wording.Capitalize(Regex.Replace(m.Groups["may"].Value, "^You may ", "", Options)) + "?", new Sequence(new Script(c => SeldomDeed.Choose(c, CardFilter.Creature, 1)), then)) { Cost = cost };
            }),
            new Rule(@"you may blight (?<n>\d+)\. If you do, (?<then>.+)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseEffect(Regex.Replace(m.Groups["then"].Value, @"\bthe blighted creature\b", "that creature", Options));
                return then == null ? null : new Script(c => SeldomStep.BlightFor(c, int.Parse(m.Groups["n"].Value), then));
            }),
            new Rule(@"you may copy it\. If you do, you may choose new targets for the copy\. If the copy is a permanent spell, it gains (?<what>[a-z]+)\.", (p, m) =>
            {
                if (!p._scope.IsAboutCastSpell || ParseKeywords(m.Groups["what"].Value) == null) return null;
                var changes = new CopyChanges();
                changes.Abilities.Keywords.AddRange(ParseKeywords(m.Groups["what"].Value));
                return new OptionalMay("Copy that spell?", new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true, Changes = changes });
            }),
            new Rule(@"(?<surveil>surveil \d+)\. If you put a card with mana value less than or equal to (?<n>[^.]+?) into your graveyard this way, put that card into your hand\.", (p, m) =>
            {
                var (surveil, most) = (p.ParseSentence(m.Groups["surveil"].Value), p.ParseExpression(m.Groups["n"].Value));
                return surveil == null || most == null ? null : new Sequence(surveil, new Act(c =>
                {
                    var limit = most.Evaluate(c);
                    c.Game.MoveCards(c.MovedCards.Where(o => o.From == ZoneType.Library && o.To == ZoneType.Graveyard && o.Card.ManaValue <= limit).Select(o => o.Card.CardId).Where(id => c.State.GetCard(id).Zone == ZoneType.Graveyard).Distinct().ToList(), ZoneType.Hand);
                }));
            }),
            new Rule(@"look at the top (?<n>[a-z]+) cards of your library and separate them into a face-down pile and a face-up pile\. An opponent chooses one of those piles\. Put that pile into your hand and the other into your graveyard\.", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new Script(c => SeldomStep.HidePile(c, n)) : null),
            new Rule(@"Move all (?<type>\+1/\+1|[a-z]+) counters from (?<from>[^.]+?) onto (?<to>[^.]+)\. If one or more \k<type> counters are moved this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["from"].Value);
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                p._scope.ThatMuch = Amount.ThatMany;
                var then = to == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => SeldomStep.MoveCounters(c, from, to, m.Groups["type"].Value.ToLowerInvariant(), then));
            }),
            new Rule(@"exile cards from the top of your library until you exile a nonland card\. You may cast that card without paying its mana cost if the spell's mana value is less than or equal to (?<n>[^.]+)\. Otherwise, put it into your hand\.", (p, m) =>
                p.ParseExpression(m.Groups["n"].Value) is Amount most ? new Script(c => SeldomStep.DigAndCast(c, most)) : null),
            new Rule(@"look at the top (?<n>[a-z]+) cards of your library\. You may put an? (?<what>[A-Za-z ]+? card) from among them onto the battlefield\. Then if (?<if>[^,.]+), put the rest into your hand\. Otherwise, put the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                var (n, filter, condition) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParsePileCards(m.Groups["what"].Value), p.ParseCondition(m.Groups["if"].Value));
                return n < 1 || filter == null || condition == null ? null : new Script(c => SeldomStep.KeepAll(c, n, filter, condition));
            }),
            new Rule(@"exile the top five cards of your library\. You may cast an artifact spell from among them this turn\. If you do, it has affinity for artifacts\.", (p, m) => new Sequence(new ExileTop(PlayerSet.You, 5),
                new AllowPlaying(CardSet.Selected, Duration.EndOfTurn)
                {
                    OnlySpells = true, Most = 1, Spells = new CardFilter("artifact spell", "Artifact"), CostsLess = new Amount("artifacts you control", c => c.Controller.Battlefield.Count(o => o.Effective.HasType("Artifact")))
                }))
        };

        /// <summary>One target for each graveyard, counted by seat so that it stays the same one when a player leaves.</summary>
        private void AddTargetForEachGraveyard(string text, CardFilter filter, bool withYours, bool isOptional)
        {
            for (var i = withYours ? 0 : 1; i <= 3; i++)
            {
                var number = i;
                var spec = new TargetSpec($"target {text} from {(i == 0 ? "your graveyard" : "the graveyard of opponent " + i)}", new CardFilter(filter.Text)
                {
                    Where = (card, c) => number < c.State.Players.Count && card.OwnerId == (c.ControllerId + number) % c.State.Players.Count && filter.Matches(card, c)
                }, ZoneType.Graveyard);
                if (!isOptional) spec.IsNeededIfPossible = true;
                _scope.Targets.Add(Optional(spec));
            }
        }

        private CardSet FromTargets(int start)
        {
            var count = _scope.Targets.Count - start;
            return new CardSet("those cards", c => Enumerable.Range(start, count).SelectMany(i => CardSet.Target(i).Find(c)).ToList(), c => Enumerable.Range(start, count).SelectMany(i => CardSet.Target(i).Recall(c)).ToList());
        }
    }
}

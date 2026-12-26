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
    // Sentences that cards of many years use for things the engine could already do, and small additions to them: "if you don't",
    // "discard a card or sacrifice a land", "whichever is greater", "a card at random", and modes after "when you do".
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] PlainRewords = new[]
        {
            // Names of abilities with digits or exclamation marks.
            (@"^(?:10,000 Needles|I LOVE Squirrels!) — ", ""),
            (@"\byou may discard all the cards in your hand\. If you do, draw that many cards\.", "you may discard your hand. If you do, draw a card for each card discarded this way."),
            (@"\bif (?:it|~) has (power|toughness) (\d+) or (greater|less),", "if its $1 is $2 or $3,"),
            (@"\bThen (destroy|exile|draw|return|sacrifice) ([^.,]+?) if its power is exactly (\d+)\.", "Then if its power is $3, $1 $2."),
            (@"\bChoose a color\. ([^."",]+? gains?) protection from the chosen color until end of turn\.", "$1 protection from the color of your choice until end of turn."),
            (@"\bIf that (?:permanent|creature|artifact) had mana value (\d+) or (less|greater),", "If its mana value was $1 or $2,"),
            (@"\b(have|has) (crew|fabricate|afterlife) (\d+)\.$", "$1 \"$2 $3\"."),
            (@"\b(is|are) (an? )?(\d+/\d+) (Spirit|Insect|Zombie)(s?) with ([a-z ]+?) in addition to", "$1 $2$3 $4 creature$5 with $6 in addition to"),
            (@"\b(Sacrifice another creature: Draw cards equal to the sacrificed creature's toughness), then discard cards equal to its power\.", "$1. Discard X cards, where X is the sacrificed creature's power."),
            (@"\. Then (you may (?:discard|exile) [^.,]+\. If you do,)", ". $1"),
            (@"\bThe token created this way gains\b", "That token gains"),
            (@"^Mobilize X, where X is (its power|[^.]+)\.$", "Whenever ~ attacks, create X tapped and attacking 1/1 red Warrior creature tokens, where X is $1. Sacrifice them at the beginning of the next end step."),
            (@"\bcreate a token that's a copy of ([^.,]+?) and that's tapped and attacking\b", "create a tapped and attacking token that's a copy of $1"),
            (@"\bChoose (any number of|up to [a-z]+) (target [^.]+?)\. Each of those creatures gains ", "$1 $2 gain "),
            (@"\bChoose (up to [a-z]+ target [^.]+? cards in your graveyard) that were put there from the battlefield this turn\. Return them to the battlefield( tapped)?\.", "Return $1 that were put there from the battlefield this turn to the battlefield$2."),
            (@"\ban? ([a-z]+) creature card or an? ([a-z]+) creature card from\b", "a $1 or $2 creature card from"),
            (@"\b(each opponent) also (discards|loses|sacrifices)\b", "$1 $2"),
            (@"\b([Ss]acrifice ~) and (thirteen [A-Z][a-z]+ tokens)(?=:)", "$1, sacrifice $2"),
            (@"^Creature cards you own that aren't on the battlefield have flash\.$", "You may cast creature spells as though they had flash."),
            (@"(?<=\. )Return the exiled cards to the battlefield under\b", "Return those cards to the battlefield under"),
            (@"\badd (six|seven|eight) (\{[WUBRGC]\})\. ", "add $1 $2. ")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>The same for one sentence, which can become two.</summary>
        private static readonly (Regex From, string To)[] PlainMeanings = new[]
        {
            ("^(?<verb>destroy|exile|tap|untap|goad) (?<one>(?:up to one )?target [^,]+?) and (?<two>up to one target [^,]+)$", "${verb} ${one}. ${verb} ${two}"),
            ("^(?<verb>counter target .+?) unless its controller (?<how>discards|sacrifices|exiles|returns) (?<what>[^,]+)$", "${verb} unless they ${how} ${what}")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Amounts, conditions and costs

        private static readonly Regex Greater = new Regex("^(?<one>the number of [^,]+?|your life total) or (?<two>the number of [^,]+), whichever is (?<how>greater|less)$", Options);
        private static readonly Regex Unspent = new Regex("^unspent (?:(?<color>white|blue|black|red|green|colorless) )?mana you have$", Options);

        private static readonly Regex OfTheDead = new Regex("^the (?<stat>power|toughness|mana value) of the creature that died$", Options);

        private Amount ParsePlainAmount(string text)
        {
            var dead = OfTheDead.Match(text);
            if (dead.Success)
            {
                // Not "that creature", which can be a target by now.
                var stat = dead.Groups["stat"].Value.ToLowerInvariant();
                return new Amount(text, c => c.Trigger?.Card == null ? 0 : c.Remember(c.Trigger.Card) is CardSnapshot it ? stat == "power" ? it.Power : stat == "toughness" ? it.Toughness : it.ManaValue : 0);
            }
            var match = Greater.Match(text);
            if (!match.Success) return null;
            var one = ParseExpression(match.Groups["one"].Value);
            var two = one == null ? null : ParseExpression(match.Groups["two"].Value);
            var isMost = match.Groups["how"].Value.Equals("greater", StringComparison.OrdinalIgnoreCase);
            return two == null ? null : new Amount(text, c => isMost ? Math.Max(one.Evaluate(c), two.Evaluate(c)) : Math.Min(one.Evaluate(c), two.Evaluate(c)));
        }

        private static Amount ParsePlainCount(string text)
        {
            if (Regex.IsMatch(text, "^cards? in your library$", Options)) return new Amount(text, c => c.Controller.Library.Count);
            var match = Unspent.Match(text);
            if (!match.Success) return null;
            if (!match.Groups["color"].Success) return new Amount(text, c => c.Controller.ManaPool.Total);
            var type = (ManaType)Array.IndexOf(new[] { "white", "blue", "black", "red", "green", "colorless" }, match.Groups["color"].Value.ToLowerInvariant());
            return new Amount(text, c => c.Controller.ManaPool[type]);
        }

        private Condition ParsePlainCondition(string text)
        {
            if (Regex.IsMatch(text, "^(?:the|its) gift was promised$", Options))
            {
                var name = _behavior.CastingOptions.FirstOrDefault(o => o.Name.StartsWith("Gift ", StringComparison.Ordinal))?.Name;
                return name == null ? null : Condition.CastWith(name);
            }
            var match = Regex.Match(text, "^that (?<what>enchantment|artifact|creature|permanent|land|spell) is an? (?<type>[A-Z][a-z]+|artifact|creature|enchantment|land|planeswalker)$", Options);
            if (!match.Success || _scope.That == null) return null;
            var filter = ParsePermanents(match.Groups["type"].Value);
            var that = match.Groups["what"].Value.Equals("spell", StringComparison.OrdinalIgnoreCase) ? ThatSpell : FindEventCard(match.Groups["what"].Value) ?? _scope.That;
            return filter == null ? null : new Condition(text, c => that.Recall(c).Any(o => filter.Matches(o, c)));
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex GroupBecomes = new Regex("^one or more (?<who>.+?) (?<what>become tapped|become blocked)$", Options);
        private static readonly Regex FirstUpkeep = new Regex("^the beginning of (?<whose>enchanted player's|your) first upkeep each turn$", Options);
        private static readonly Regex DrawsNth = new Regex("^you draw your (?<nth>second|third|fourth|fifth) card in a turn$", Options);
        private static readonly Regex OthersFlip = new Regex("^(?<who>an opponent|a player) (?<how>wins|loses) a coin flip$", Options);

        private List<TriggerCondition> ParsePlainEvent(string text)
        {
            var match = GroupBecomes.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["who"].Value);
                if (filter == null) return null;
                return One(new TriggerCondition(match.Groups["what"].Value.EndsWith("tapped", StringComparison.OrdinalIgnoreCase) ? TriggerType.BecomesTapped : TriggerType.BecomesBlocked, TriggerSubject.Matching, filter)
                {
                    IsOncePerMoment = true
                });
            }
            match = FirstUpkeep.Match(text);
            if (match.Success)
            {
                var upkeep = ParseEvent($"the beginning of {match.Groups["whose"].Value} upkeep");
                if (upkeep?.Count != 1 || upkeep[0].Fits != null) return null;
                upkeep[0].Fits = (_, c) => c.State.History.Count(e => e.Type == TriggerType.BeginningOfUpkeep) <= 1;
                return upkeep;
            }
            match = DrawsNth.Match(text);
            if (match.Success) return ParseEvent($"you draw your {match.Groups["nth"].Value} card each turn");
            match = OthersFlip.Match(text);
            if (match.Success)
            {
                var hasWon = match.Groups["how"].Value.Equals("wins", StringComparison.OrdinalIgnoreCase);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.FlipsCoin) { Player = ParseSide(match.Groups["who"].Value), Fits = (e, _) => e.Amount == (hasWon ? 1 : 0) });
            }
            if (!Regex.IsMatch(text, "^the beginning of the monarch's end step$", Options)) return null;
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            return One(new TriggerCondition(TriggerType.EndStep) { Fits = (_, c) => c.State.MonarchId == c.State.ActivePlayerId });
        }

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] PlainPassages =
        {
            // "You may put a land card from your hand onto the battlefield. If you don't, draw a card."
            new Rule(@"(?<may>You may (?:put|sacrifice|discard|return|exile) [^.]+)\. If you don't(?: put a card onto the battlefield this way)?, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var may = p.ParseSentence(m.Groups["may"].Value);
                var before = p._scope.Targets.Count;
                var then = may == null ? null : p.ParseSentence(m.Groups["then"].Value);
                if (then == null || p._scope.Targets.Count != before) return null;
                // Nothing moves when it is only about counters, so the answer counts.
                var isAboutCounters = Regex.IsMatch(m.Groups["may"].Value, "^You may put [^.]+? counters? on ", Options);
                return p.Then(m, isAboutCounters ? new Script(c => LateMiddleScripts.IfYouDoNot(c, may, then)) : new Script(c => PlainScripts.OrElse(c, may, then)));
            }),
            new Rule(@"You may (?<one>(?:discard|sacrifice|exile|pay) [^.,]+?) or (?<two>(?:discard|sacrifice|exile|pay) [^.,]+)\. If you do, (?<then>.+)", (p, m) =>
            {
                var (one, two) = (p.ParseCost(m.Groups["one"].Value), p.ParseCost(m.Groups["two"].Value));
                if (one == null || two == null || one.HasX || two.HasX) return null;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Script(c => PlainScripts.PayEither(c, new[] { (UpperFirst(m.Groups["one"].Value), one), (UpperFirst(m.Groups["two"].Value), two) }, then));
            }),
            new Rule(@"Discard a card\. If you do, (?<then>.+)", (p, m) =>
            {
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Script(c => PlainScripts.IfMoved(c, new DiscardCards(PlayerSet.You, 1), then));
            }),
            new Rule(@"Exile all (?<what>[a-z ]*?)cards from (?<who>target player|target opponent)'s graveyard\. (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + "card");
                var who = filter == null ? null : p.ParsePlayers(m.Groups["who"].Value);
                if (who == null) return null;
                var cards = p._scope.Mention(new CardSet("those cards", c => who.Find(c).SelectMany(o => o.Graveyard).Where(o => filter.Matches(o, c)).ToList()));
                var each = Regex.Match(m.Groups["then"].Value, @"^You gain (?<n>\d+) life for each card exiled this way\.$", Options);
                if (!each.Success) return null;
                return new Sequence(new ExilePermanent(cards), new GainLife(PlayerSet.You, new Amount("life for the exiled cards", c => int.Parse(each.Groups["n"].Value) * c.MovedCards.Count(o => o.From == ZoneType.Graveyard && o.To == ZoneType.Exile))));
            }),
            new Rule(@"Tap all (?<what>[^.]+?) (?<who>target player|target opponent) controls\. (?:They|Those (?:creatures|permanents)) don't untap during (?:their controllers?'s?|that player's) next untap steps?\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var who = filter == null || filter.Side != Side.Any ? null : p.ParsePlayers(m.Groups["who"].Value);
                if (who == null) return null;
                var cards = new CardSet("those permanents", c => who.Find(c).SelectMany(o => o.Battlefield).Where(o => filter.Matches(o, c)).ToList());
                return new Sequence(new TapPermanent(cards), new SkipUntap(cards));
            }),
            new Rule(@"(?<first>Destroy all [^.]+)\. Each player loses life equal to the number of creatures they controlled that were destroyed this way\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                return first == null ? null : new Sequence(first, new ForEachOwnAmount(PlayerSet.Everyone,
                    (o, c) => c.MovedCards.Count(x => x.Card.Cause == MoveCause.Destroyed && x.Card.Looks.HasType("Creature") && x.Card.ControllerId == o.PlayerId), (o, n) => new LoseLife(o, n)));
            }),
            new Rule(@"Each opponent discards a card, then each opponent who didn't discard a nonland card this way loses (?<n>\d+) life\.", (p, m) =>
                new Sequence(new DiscardCards(PlayerSet.Opponents, 1), new LoseLife(new PlayerSet("each of those opponents", c => PlayerSet.Opponents.Find(c)
                    .Where(o => !c.MovedCards.Any(x => x.Card.Cause == MoveCause.Discarded && x.Card.OwnerId == o.PlayerId && !x.Card.Looks.HasType("Land")))), int.Parse(m.Groups["n"].Value)))),
            new Rule(@"For each (?<what>[^.,]+?) (?<who>target player|target opponent) controls, create a token that's a copy of (?:it|that creature|that permanent)\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var who = filter == null || filter.Side != Side.Any ? null : p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new CreateTokenCopy(new CardSet("those permanents", c => who.Find(c).SelectMany(o => o.Battlefield).Where(o => filter.Matches(o, c)).ToList()), 1);
            }),
            new Rule(@"You may pay any amount of life\. If you do, draw that many cards\.", (p, m) => new Script(c => PlainScripts.PayLifeToDraw(c))),
            new Rule(@"Choose a card at random in your graveyard\. If it's an? (?<what>[a-z]+) card, put it onto the battlefield\. Otherwise, put it into your hand\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                return filter == null ? null : new Script(c => PlainScripts.RandomFromGraveyard(c, filter));
            }),
            new Rule(@"Search your library for a card, then shuffle and put that card third from the top\.", (p, m) => new Script(PlainScripts.SearchToThird)),
            new Rule(@"Choose target creature you control\. (?<verb>Destroy|Exile) (?<whose>all|each) creatures? with (?<stat>power|toughness) less than that creature's (?:power|toughness)\.", (p, m) =>
            {
                p._scope.Targets.Add(TargetSpec.YourCreature);
                var target = p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                int Size(CardInstance o) => isPower ? o.Power : o.Toughness;
                var small = new CardSet("smaller creatures", c => target.Find(c).Take(1).SelectMany(t => c.State.Battlefield.Where(o => o.IsCreature && Size(o) < Size(t))).ToList());
                return m.Groups["verb"].Value.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? new DestroyPermanent(small) : (Effect)new ExilePermanent(small);
            }),
            new Rule(@"Counter target spell unless its controller pays \{(?<n>\d+)\} plus an additional \{(?<more>\d+)\} for each (?<each>[^.,]+)\.", (p, m) =>
            {
                var target = p.ParseCards("target spell");
                var each = target == null ? null : p.ParseCount(m.Groups["each"].Value);
                var (n, more) = (int.Parse(m.Groups["n"].Value), int.Parse(m.Groups["more"].Value));
                return each == null ? null : new UnlessPays(PlayerSet.ControllerOf(target), c => Cost.OfMana("{" + (n + more * each.Evaluate(c)) + "}"), new CounterSpell(target));
            })
        };

        private static string UpperFirst(string text) => text.Substring(0, 1).ToUpperInvariant() + text.Substring(1);

        // ---------------------------------------------------------------- Modes that are chosen later

        private static readonly Regex ModesLater = new Regex(@"^(?:(?<may>You may )(?<first>[^.\n]+)|(?<first>[^.\n]+))\. When you do, (?<modes>choose [^\n]+ —\s*\n.+)$", Options | RegexOptions.Singleline);

        /// <summary>"You may sacrifice another creature. When you do, choose two": the modes belong to an ability of its own.</summary>
        private Effect ParseModesLater(string text)
        {
            if (_isSeldom && ParsePaidOften(text) is Effect often) return often;
            var match = ModesLater.Match(text);
            if (!match.Success) return null;
            var isMay = match.Groups["may"].Success;
            var first = match.Groups["first"].Value;
            var question = AskWhether(PlayerSet.You, first);
            // "You may sacrifice it" can be about another creature than this one, which no cost can say.
            var isAboutAnother = isMay && Regex.IsMatch(first, @"\b(?:it|that creature)$", Options) && _scope.It?.Text != CardSet.Source.Text;
            var cost = isMay && !isAboutAnother ? ParseCost(first) : null;
            if (cost?.HasX == true) return null;
            var does = cost != null ? new Nothing() : ParseSentence(first);
            if (does == null) return null;
            if (cost != null) _scope.Mention(cost.Sacrifice != null && cost.SacrificeCount == 1 ? CardSet.Sacrificed : null);
            var modes = ParseModesOfAnother(UpperFirst(match.Groups["modes"].Value), _scope.Targets.Count > 0, out var number);
            if (modes == null) return null;
            var then = new WhenYouDo("When you do, " + match.Groups["modes"].Value, modes) { Number = number };
            if (isAboutAnother) return new OptionalMay(question, new Script(c => PlainScripts.IfMoved(c, does, then)));
            return !isMay ? WhenDone(does, then) : new OptionalMay(question, WhenDone(does, then)) { Cost = cost };
        }

        /// <summary>The modes of an ability that triggers later. Its targets are its own.</summary>
        private Mode[] ParseModesOfAnother(string text, bool forgetsIt, out (int Minimum, int Maximum) number)
        {
            var outer = _scope;
            _scope = outer.Copy();
            _scope.Targets.Clear();
            if (forgetsIt) _scope.Mention(null);
            var modes = ParseModes(text, out var minimum, out var maximum);
            var usesX = _scope.UsesX && _scope.X == null;
            _scope = outer;
            number = (minimum, maximum);
            return modes == null || usesX || _moreModesIf != null || _onlyNewModes || _hasOwnPlayers || _mayChooseNoMode ? null : modes.ToArray();
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex UnlessSo = new Regex(@"^(?<does>(?:discard|draw|sacrifice|exile|destroy|you lose|~ deals) [^,]+?) unless (?<if>~ (?:entered|attacked|dealt) [^,]+|you control [^,]+|it's [^,]+)$", Options);
        private static readonly Regex Turned = new Regex("^return (?<cards>it|~|that card) to the battlefield (?<tapped>tapped and )?transformed under (?:its owner's|your) control$", Options);
        private static readonly Regex EachOfTwo = new Regex(@"^(?<from>~|it) deals (?<n>\d+) damage to each of (?<many>up to|one or) two targets$", Options);
        private static readonly Regex ChoosesFromPile = new Regex(
            @"^(?:you may )?put an? (?<what>[a-z ,]+?) card from (?<from>a graveyard|your hand or graveyard|your graveyard) onto the battlefield(?<tapped> tapped)?(?: under your control)?(?: with (?<n>an?|two|three) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it)?$", Options);
        private static readonly Regex LosesCounters = new Regex(@"^remove (?<n>an?|two|three) (?<type>[+-]1/[+-]1|[a-z]+) counters? from (?<cards>~|it|that creature|that permanent|equipped creature|enchanted creature)$", Options);
        private static readonly Regex OutOfCombat = new Regex("^remove (?<cards>enchanted creature|equipped creature) from combat$", Options);
        private static readonly Regex GraveyardPart = new Regex("^exile all (?<what>[a-z ]*?cards) from (?<who>target player|target opponent|that player)'s graveyard$", Options);
        private static readonly Regex AttachesThat = new Regex("^(?:you may )?attach (?<what>it|that enchantment|that Aura) to the token$", Options);

        private Effect ParsePlainSentence(string text)
        {
            var match = UnlessSo.Match(text);
            if (match.Success)
            {
                var does = ParseClause(match.Groups["does"].Value);
                var condition = does == null ? null : ParseCondition(match.Groups["if"].Value);
                return condition == null ? null : new Conditional(condition.Not, does);
            }
            match = Turned.Match(text);
            if (match.Success)
            {
                var isYours = text.EndsWith("your control", StringComparison.OrdinalIgnoreCase);
                var isTapped = match.Groups["tapped"].Success;
                return On(match, cards => new Script(c => PlainScripts.ReturnTransformed(c, cards, isYours, isTapped)));
            }
            match = EachOfTwo.Match(text);
            if (match.Success)
            {
                if (match.Groups["from"].Value != "~" && _scope.It?.Text != CardSet.Source.Text) return null;
                var first = _scope.Targets.Count;
                for (var i = 0; i < 2; i++)
                {
                    var target = TargetSpec.AnyTarget;
                    (target.IsOptional, target.IsDistinct) = (i > 0 || match.Groups["many"].Value.StartsWith("up", StringComparison.OrdinalIgnoreCase), true);
                    _scope.Targets.Add(target);
                }
                var n = int.Parse(match.Groups["n"].Value);
                return new Act(c => c.Game.DealDamage(c.Source.InstanceId, c.Targets.Skip(first).Take(2).Where(t => !t.IsNone).ToList(), n));
            }
            match = ChoosesFromPile.Match(text);
            if (match.Success && IsYou)
            {
                var filter = ParsePileCards(match.Groups["what"].Value + " card");
                if (filter == null) return null;
                var from = match.Groups["from"].Value.ToLowerInvariant();
                var (isTapped, isMay) = (match.Groups["tapped"].Success, text.StartsWith("you may", StringComparison.OrdinalIgnoreCase));
                _scope.Mention(CardSet.Selected);
                var puts = new Script(c => PlainScripts.PutFromPiles(c, filter, from.Contains("hand"), from == "a graveyard", isTapped, isMay));
                if (!match.Groups["type"].Success) return puts;
                return EnterWith.Create(puts, match.Groups["type"].Value.ToLowerInvariant(), ParseWord(match.Groups["n"].Value.ToLowerInvariant()));
            }
            match = LosesCounters.Match(text);
            if (match.Success)
            {
                var (n, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value.ToLowerInvariant());
                return On(match, c => new RemoveCounters(c, type, n));
            }
            match = OutOfCombat.Match(text);
            if (match.Success) return On(match, c => new RemoveFromCombat(c));
            match = GraveyardPart.Match(text);
            if (match.Success)
            {
                var filter = ParsePileCards(Regex.Replace(match.Groups["what"].Value, "s$", ""));
                var who = filter == null ? null : ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new ExilePermanent(_scope.Mention(new CardSet("those cards", c => who.Find(c).SelectMany(p => p.Graveyard).Where(o => filter.Matches(o, c)).ToList())));
            }
            match = AttachesThat.Match(text);
            if (match.Success && _scope.EventCard is CardSet aura && _scope.It?.Text == CardSet.Selected.Text)
            {
                var attach = new Act(c =>
                {
                    var (what, to) = (aura.Find(c).FirstOrDefault(), CardSet.Selected.Find(c).FirstOrDefault());
                    if (what != null && to != null) c.Game.Attach(what.InstanceId, to.InstanceId);
                });
                return text.StartsWith("you may", StringComparison.OrdinalIgnoreCase) ? new OptionalMay(new Question("Attach <0> to <1>?", ("it", (c, _) => NameAll(aura, c)), ("the token", (c, _) => NameAll(CardSet.Selected, c))), attach) : (Effect)attach;
            }
            return null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] PlainStaticRules =
        {
            new StaticRule(@"if an? (?<what>[^,]*?creature[^,]*?) would die, (?:instead exile it and you gain (?<life>\d+) life|exile it instead\. When you do, (?<when>.+))", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                if (cards == null) return null;
                var instead = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = cards, OnlyFromBattlefield = true };
                if (m.Groups["life"].Success) instead.AlsoGainsLife = int.Parse(m.Groups["life"].Value);
                else
                {
                    var text = m.Groups["when"].Value + ".";
                    p._scope.Mention(null);
                    var modes = p.ParseModes(text, out _, out _);
                    if (modes == null || modes.Count != 1 || modes[0].Targets.Count > 0) return null;
                    instead.WhenDone = new TriggeredAbility("When you do, " + text, new TriggerCondition(TriggerType.EndStep), modes[0]);
                }
                return new[] { new StaticAbility(m.Value) { Replacement = instead } };
            })
        };
    }
}

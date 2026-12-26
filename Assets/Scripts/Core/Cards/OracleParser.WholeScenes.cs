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
    // Several sentences that only mean something together: "choose a creature that player controls. Each player sacrifices the others",
    // "at the beginning of the next end step, if any of those cards remain exiled, ...", "for each player who chose money, ...".
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] SceneRewords = new[]
        {
            (@"\bput that card onto the battlefield with an additional \+1/\+1 counter on it, then shuffle\.", "put that card onto the battlefield, then shuffle. Put a +1/+1 counter on that creature."),
            (@"\bShuffle (this card|~) into your library from your graveyard(?:, then draw|\. Draw) a card\.", "Shuffle $1 from your graveyard into your library. Draw a card."),
            (@"\b(look at|reveal) that many cards from the top of your library\b", "$1 the top that many cards of your library"),
            (@"\bFor as long as that creature has (an? [a-z]+ counter) on it, it's (an? [A-Z][a-z]+ in addition to its other types)\.", "It's $2 for as long as it has $1 on it."),
            (@"\bWhenever a counter is put on ([^,.]+), ([^.]+)\. This ability triggers only once each turn\.", "Whenever one or more counters are put on $1, $2. This ability triggers only once each turn."),
            (@"\bcreates (a [^.""]*?) token named ([A-Z][A-Za-z ]+)\. It has ([a-z]+), ([a-z]+), and ("".+"")$", "creates $1 token named $2 with $3 and $4, and $5"),
            (@"\bremove all charge counters from ~\. Add one mana of any color for each charge counter removed this way\.", "exchange all charge counters on ~ for mana of any color."),
            (@"\bYou have no maximum hand size for as long as you control (?:~|this Saga)\.", "You have no maximum hand size while you control ~."),
            (@"^(At the beginning of each end step, if you gained life this turn, distribute up to) that many\b", "$1 as many as the life gained")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Events

        private static readonly Regex FirstUpkeepEachTurn = new Regex("^the beginning of enchanted player's first upkeep each turn$", Options);
        private static readonly Regex AttackedByPlayer = new Regex("^a player attacks you with one or more creatures$", Options);
        private static readonly Regex SpentLess = new Regex("^the amount of mana spent to cast it was less than its mana value$", Options);

        private List<TriggerCondition> ParseSceneEvent(string text)
        {
            if (FirstUpkeepEachTurn.IsMatch(text)) return Demand(ParseEvent("the beginning of enchanted player's upkeep"), (e, c) => c.State.History.Count(o => o.Type == TriggerType.BeginningOfUpkeep) <= 1);
            return AttackedByPlayer.IsMatch(text) ? ParseEvent("one or more creatures attack you") : null;
        }

        private Condition ParseSceneCondition(string text)
        {
            if ((ParseSharedCondition(text) ?? ParseMiddleCondition(text) ?? ReadFrom(MoreMiddleConditions, text) ?? ReadFrom(LateMiddleConditions, text) ?? ParseGapCondition(text) ?? ParseLastCondition(text) ?? ParseLastTextCondition(text) ?? (_isSeldom ? ReadFrom(LastMiddleConditions, text) ?? ParseSeldomCondition(text) : null)) is Condition shared) return shared;
            if (SpentLess.IsMatch(text)) return new Condition(text, c => c.Trigger?.Card is CardInstance card && card.ManaSpent.Count < card.ManaValue);
            return null;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex EntersGrown = new Regex($@"^if (?:that card|it) has mana value (?<max>\d+) or less, it enters with (?<n>{Number}) additional \+1/\+1 counters? on it$", Options);
        private static readonly Regex DivideGained = new Regex("^distribute up to as many as the life gained (?<type>[+-]1/[+-]1) counters among any number of other target creatures$", Options);
        private static readonly Regex HandSizeWhile = new Regex("^you have no maximum hand size while you control ~$", Options);
        private static readonly Regex EveryOwnColor = new Regex("^(?<cards>.+? you control) gain protection from each of that creature's colors until end of turn$", Options);
        private static readonly Regex OwnCardType = new Regex("^(?<cards>.+?) gains protection from the card type of your choice until end of turn$", Options);
        private static readonly Regex DestroysIfAttacked = new Regex("^at the beginning of the next end step, destroy that creature if it attacked this turn$", Options);
        private static readonly Regex PutsAttached = new Regex("^return (?<cards>any number of target Aura and/or Equipment cards from your graveyard|target Aura card from your graveyard|target Equipment card from your graveyard) to the battlefield attached to (?<to>enchanted creature|~)$", Options);
        private static readonly Regex ExileBoth = new Regex("^exile ~ and each (?<what>[a-z]+ and [a-z]+ your opponents control)$", Options);
        private static readonly Regex TokensOfEach = new Regex("^for each of (?<cards>X target permanents), create X tokens that are copies of that permanent$", Options);
        private static readonly Regex IfTokenIs = new Regex("^if the token (?<not>isn't|is) an? (?<type>[a-z]+), (?<then>.+)$", Options);

        private static readonly Regex TurnsIntoMana = new Regex("^exchange all (?<type>[a-z]+) counters on ~ for mana of any color$", Options);
        private static readonly Regex ThatOnesEndStep = new Regex("^return (?:that card|those cards) to the battlefield under its owner's control at the beginning of that player's next end step$", Options);
        private static readonly Regex PutsBelow = new Regex("^put target spell or nonland permanent into its owner's library second from the top$", Options);
        private static readonly Regex PutsEachBelow = new Regex("^put those permanents into its owner's library third from the top$", Options);
        private static readonly Regex TwiceRadiation = new Regex("^that player gets twice that many rad counters$", Options);

        private static readonly Regex ShufflesItself = new Regex("^shuffle ~ from your graveyard into your library$", Options);

        private Effect ParseSceneSentence(string text)
        {
            if (ShufflesItself.IsMatch(text))
            {
                return new Act(c =>
                {
                    // It was discarded as a cost, so it is where that has put it.
                    if (c.Source.Zone != ZoneType.Graveyard || c.Source.ZoneChangeCount > c.Item.SourceSnapshot.ZoneChangeCount + 1) return;
                    c.Game.MoveCard(c.Source.InstanceId, ZoneType.Library);
                    c.Game.Shuffle(c.Source.OwnerId);
                });
            }
            if (TwiceRadiation.IsMatch(text) && _scope.ThatMuch != null) return new AddPlayerCounters(_scope.ThatPlayer ?? PlayerSet.TriggerPlayer, CounterType.Rad, _scope.ThatMuch.Times(2));
            if (PutsEachBelow.IsMatch(text) && _scope.Those is CardSet those)
            {
                return new Act(c =>
                {
                    foreach (var card in those.Find(c).ToList()) TailScripts.PutBelowTheTop(c, card, 3);
                });
            }
            if (PutsBelow.IsMatch(text))
            {
                _scope.Targets.Add(new TargetSpec("target spell or nonland permanent", new CardFilter("nonland permanent") { NoneOf = new[] { "Land" } }) { AlsoSpells = new CardFilter("spell") });
                var target = CardSet.Target(_scope.Targets.Count - 1);
                return new Act(c =>
                {
                    if (!(target.Find(c).FirstOrDefault() is CardInstance card)) return;
                    if (card.Zone == ZoneType.Stack) c.Game.TakeFromStack(card.InstanceId, ZoneType.Library);
                    TailScripts.PutBelowTheTop(c, card, 2);
                });
            }
            if (ThatOnesEndStep.IsMatch(text))
            {
                var exiled = _scope.That ?? _scope.It ?? CardSet.Selected;
                return new Script(c =>
                {
                    var card = exiled.Recall(c).FirstOrDefault(o => o.Zone == ZoneType.Exile);
                    if (card == null) return Enumerable.Empty<ChoiceRequest>();
                    var (pinned, owner) = (Pin(c, new CardSet("that card", x => exiled.Recall(x))), card.OwnerId);
                    return new SetUpTrigger("Return that card to the battlefield under its owner's control.", new TriggerCondition(TriggerType.EndStep) { Fits = (e, _) => e.PlayerId == owner },
                        new Script(x => x.Game.PutOntoBattlefieldTogether(pinned.Find(x).Select(o => o.InstanceId).ToList(), o => o.OwnerId, false))).Run(c);
                });
            }
            var counters = TurnsIntoMana.Match(text);
            if (counters.Success)
            {
                var type = counters.Groups["type"].Value.ToLowerInvariant();
                return new Script(c =>
                {
                    var count = c.IsSourceStillThere ? c.Source.GetCounters(type) : 0;
                    if (count == 0) return Enumerable.Empty<ChoiceRequest>();
                    c.Game.AddCounters(c.Source.InstanceId, type, -count);
                    return new AddMana(count).Run(c);
                });
            }
            var match = EntersGrown.Match(text);
            if (match.Success)
            {
                var number = ParseNumber(match.Groups["n"].Value);
                var most = int.Parse(match.Groups["max"].Value);
                return !(_scope.It is CardSet it) ? null : new Conditional(new Condition("it has that mana value", c => it.Find(c).Any(o => o.Zone == ZoneType.Battlefield && o.ManaValue <= most)), new AddCounters(it, CounterType.PlusOnePlusOne, number));
            }
            match = DivideGained.Match(text);
            if (match.Success)
            {
                var before = _scope.ThatMuch;
                _scope.ThatMuch = ParseExpression("the amount of life you gained this turn");
                var does = _scope.ThatMuch == null ? null : ParseSentence($"distribute that many {match.Groups["type"].Value} counters among any number of other target creatures");
                _scope.ThatMuch = before;
                return does;
            }
            if (HandSizeWhile.IsMatch(text))
            {
                return new Act(c =>
                {
                    var (card, changes) = (c.Source, c.Source.ZoneChangeCount);
                    if (!c.IsSourceStillThere) return;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("You have no maximum hand size.")
                    {
                        RemovesMaximumHandSize = true,
                        Condition = new Condition("you control it", x => card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == changes && card.ControllerId == x.ControllerId)
                    }, Duration.Permanent);
                });
            }
            match = EveryOwnColor.Match(text);
            if (match.Success && _scope.That is CardSet that)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                return filter == null ? null : new Script(c => new GrantKeywordUntilEot(CardSet.All(filter), that.Recall(c).SelectMany(o => c.Remember(o).Looks.Colors).Distinct().Select(ProtectionFromColor).ToArray()).Run(c));
            }
            match = OwnCardType.Match(text);
            if (match.Success) return On(match, cards => new Script(c => SceneScripts.ProtectFromCardType(c, cards, CardTypesToChoose, ProtectionFromType)));
            if (DestroysIfAttacked.IsMatch(text) && _scope.That is CardSet attacker)
            {
                return new SetUpTrigger("At the beginning of the next end step, destroy that creature if it attacked this turn.", new TriggerCondition(TriggerType.EndStep),
                    new Conditional(new Condition("it attacked this turn", c => attacker.Find(c).Any(o => c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card == o && e.Snapshot?.ZoneChangeCount == o.ZoneChangeCount))), new DestroyPermanent(attacker)));
            }
            match = PutsAttached.Match(text);
            if (match.Success)
            {
                var to = match.Groups["to"].Value == "~" ? CardSet.Source : CardSet.Attached;
                return On(match, cards => new Script(c => SceneScripts.PutAttached(c, cards.Find(c).ToList(), to)));
            }
            match = ExileBoth.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^([a-z]+) and ([a-z]+) ", "$1s and $2s ", Options));
                return filter == null ? null : new ExilePermanent(new CardSet(text, c => c.State.Battlefield.Where(o => (o == c.Source && c.IsSourceStillThere) || filter.Matches(o, c)).ToList()));
            }
            match = TokensOfEach.Match(text);
            if (match.Success) return On(match, cards => new CreateTokenCopy(cards, Amount.X));
            match = IfTokenIs.Match(text);
            if (match.Success)
            {
                var type = Capitalize(match.Groups["type"].Value);
                var isNot = match.Groups["not"].Value.EndsWith("t", StringComparison.OrdinalIgnoreCase);
                if (ParseType(type) == null) return null;
                _scope.Mention(CardSet.Selected);
                var then = ParseSentence(match.Groups["then"].Value);
                return then == null ? null : new Conditional(new Condition(text, c => CardSet.Selected.Find(c).Any(o => o.Effective.HasType(type) != isNot)), then);
            }
            return null;
        }

        private static string ProtectionFromColor(ManaType color) => Keyword.ProtectionFrom + new[] { "white", "blue", "black", "red", "green" }[(int)color];

        // ---------------------------------------------------------------- Several sentences

        /// <summary>The cards that "those cards" means now, as they are now: a card that has moved since is another object.</summary>
        private static CardSet Pin(EffectContext c, CardSet cards)
        {
            var pinned = cards.Find(c).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            return new CardSet("those cards", _ => pinned.Where(o => o.Card.Zone == ZoneType.Exile && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card).ToList());
        }

        private static readonly Rule[] ScenePassages =
        {
            new Rule(@"Exile all opponents' graveyards\. (?<rest>You may cast .+)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                p._scope.HasPile = true;
                return p.Then(m, new Act(c =>
                {
                    var cards = PlayerSet.Opponents.Find(c).SelectMany(o => o.Graveyard).Select(o => o.InstanceId).ToList();
                    c.Game.MoveCards(cards, ZoneType.Exile);
                    c.Selected.Clear();
                    c.Selected.AddRange(cards.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
                }));
            }),
            new Rule(@"You may return target nonland permanent card from your graveyard to your hand\. If that land is a Plains, you may return that nonland permanent card to the battlefield instead\.", (p, m) =>
            {
                var cards = p.ParseCards("target nonland permanent card from your graveyard");
                var land = p._scope.EventCard ?? CardSet.TriggerCard;
                return cards == null ? null : new Script(c => SceneScripts.ReturnToEither(c, cards, land.Recall(c).Any(o => c.Remember(o).Looks.HasType("Plains"))));
            }),
            new Rule(@"(?<first>Exile target card from a graveyard)\. When an? (?<what>[a-z]+) card is exiled this way, (?<then>.+)", (p, m) =>
            {
                var type = Capitalize(m.Groups["what"].Value);
                var first = CardTypes.Contains(type) ? p.ParseSentence(m.Groups["first"].Value) : null;
                var then = first == null ? null : p.ParseWhenYouDo(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Conditional(new Condition($"a {m.Groups["what"].Value} card was exiled", c => c.MovedCards.Any(o => o.To == ZoneType.Exile && o.Card.Looks.HasType(type))), then));
            }),
            new Rule(@"(?<first>Exile the top card of your library)\. You may cast that card\. If you don't, (?<then>[^.]+)\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var card = p._scope.It ?? CardSet.Selected;
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Act(c => c.LastAmount = 0), new CastNow(card) { IsFree = false }, new Conditional(new Condition("you didn't", c => c.LastAmount == 0), then));
            }),
            new Rule(@"Discover (?<n>\d+)\. If the discovered card's mana value is less than \k<n>, create a number of tapped Treasure tokens equal to the difference\.", (p, m) =>
            {
                var n = int.Parse(m.Groups["n"].Value);
                var missing = new Amount("the difference", c => c.Selected.Count == 0 ? 0 : Math.Max(0, n - c.State.GetCard(c.Selected[0]).ManaValue));
                return new Sequence(new DigForSpell(n, isDiscover: true), new CreateToken(Tokens.FindArtifact("Treasure"), missing) { IsTapped = true, IsInAddition = true });
            }),
            new Rule(@"For each player, choose a creature that player controls\. Each player sacrifices all creatures they control not chosen this way\.", (p, m) =>
                new Script(c => SceneScripts.KeepOneOfEach(c, new[] { "Creature" }, o => o.IsCreature))),
            new Rule(@"For each player, you choose from among the permanents that player controls an artifact, a creature, an enchantment, and a planeswalker\. Then each player sacrifices all other nonland permanents they control\.", (p, m) =>
                new Script(c => SceneScripts.KeepOneOfEach(c, new[] { "Artifact", "Creature", "Enchantment", "Planeswalker" }, o => !o.Effective.HasType("Land")))),
            new Rule(@"Exile the top X cards of target opponent's library\. You may play lands and cast spells from among cards exiled this way without paying their mana costs\.", (p, m) =>
            {
                var exile = p.ParseSentence("Exile the top X cards of target opponent's library");
                var cards = p._scope.It ?? CardSet.Selected;
                return exile == null ? null : new Sequence(exile, new Script(c => SceneScripts.PlayAny(c, cards)));
            }),
            new Rule(@"Exile target spell\. It becomes plotted\.", (p, m) =>
            {
                var index = p.AddStackTarget("target spell");
                return index < 0 ? null : new Sequence(new Act(c =>
                {
                    c.Selected.Clear();
                    var item = StackTargets.Find(c, index);
                    if (item == null) return;
                    c.Game.TakeFromStack(item.SourceCardId, ZoneType.Exile);
                    if (!item.IsCopy && c.State.GetCard(item.SourceCardId).Zone == ZoneType.Exile) c.Selected.Add(item.SourceCardId);
                }), new AllowPlaying(CardSet.Selected, Duration.Permanent) { Who = PlayerSet.OwnerOf(CardSet.Selected), OnlySpells = true, IsForLaterTurns = true, IsFree = true, IsSorcerySpeed = true, Name = "Plot" });
            }),
            new Rule(@"Until end of turn, you may cast (?<what>[a-z ]+?) spells from (?<zone>any|your) graveyard\. If a spell cast this way would be put into a graveyard, exile it instead\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value.Replace(" and ", " or ") + " card");
                return filter == null ? null : p.Then(m, new ChangeRules(new[]
                {
                    new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Graveyard, OfAnyOwner = m.Groups["zone"].Value.ToLowerInvariant() == "any", ForSpells = true, ExilesAfterwards = true, Cards = filter } }
                }, Duration.EndOfTurn));
            }),
            new Rule(@"Reveal a card from your hand or the top card of your library\. If you reveal a creature card this way, put it onto the battlefield\.", (p, m) => new Script(SceneScripts.RevealCreature)),
            // What is left of the exiled cards at the end of the turn.
            new Rule(@"At the beginning of the next end step, if any of those cards remain exiled, (?:put them into your graveyard|return them to their owners' graveyards)(?:, then create an? (?<token>[^.]+) for each card put into your graveyard this way\. Those tokens have (?<quote>"".+""))?\.?", (p, m) =>
            {
                if (!(p._scope.It is CardSet cards)) return null;
                var token = m.Groups["token"].Success ? p.ParseTokenDefinition($"{m.Groups["token"].Value} with {m.Groups["quote"].Value}") : null;
                if (m.Groups["token"].Success && token == null) return null;
                return new Script(c =>
                {
                    var left = Pin(c, cards);
                    return new SetUpTrigger("The cards that are still exiled go to the graveyard.", new TriggerCondition(TriggerType.EndStep), new Script(x =>
                    {
                        var moved = left.Find(x).ToList();
                        x.Game.MoveCards(moved.Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
                        var count = moved.Count(o => o.Zone == ZoneType.Graveyard && o.OwnerId == x.ControllerId);
                        return token == null || count == 0 ? Enumerable.Empty<ChoiceRequest>() : new CreateToken(token, count, PlayerSet.You).Run(x);
                    })).Run(c);
                });
            }),
            new Rule(@"At the beginning of your next end step, ~ deals (?<n>\d+) damage to each opponent for each of those cards that are still exiled\.", (p, m) =>
            {
                if (!(p._scope.It is CardSet cards)) return null;
                return new Script(c =>
                {
                    var left = Pin(c, cards);
                    return new SetUpTrigger(m.Value, new TriggerCondition(TriggerType.EndStep) { Player = Side.You },
                        new DealDamage(new Amount("damage for each card", x => int.Parse(m.Groups["n"].Value) * left.Find(x).Count()), null, PlayerSet.Opponents)).Run(c);
                });
            }),
            new Rule(@"Choose target spell, then flip a coin\. If you win the flip, gain control of that spell and you may choose new targets for it\. If you lose the flip, counter that spell\.", (p, m) =>
            {
                var index = p.AddStackTarget("target spell");
                return index < 0 ? null : new FlipCoin(new TakeSpell(c => StackTargets.Find(c, index)) { MayChooseTargets = true }, new Act(c =>
                {
                    if (StackTargets.Find(c, index) is StackItem item) c.Game.CounterSpell(item.SourceCardId);
                }));
            }),
            new Rule(@"Target opponent exiles the top (?<n>[a-z]+) cards of their library, then you may put any number of land cards that player owns from exile onto the battlefield under your control\.", (p, m) =>
            {
                var exile = p.ParseSentence($"Exile the top {m.Groups["n"].Value} cards of target opponent's library");
                var who = PlayerSet.Target(p._scope.Targets.Count - 1);
                return exile == null ? null : new Sequence(exile, new Script(c => SceneScripts.TakeLandsFromExile(c, who)));
            }),
            new Rule(@"Look at the top five cards of your library\. As many times as you choose, you may pay 1 life, put those cards on the bottom of your library in any order, then look at the top five cards of your library\. Then shuffle and put the last cards you looked at this way on top in any order\.",
                (p, m) => new Script(SceneScripts.LookAgain)),
            new Rule(@"(?<first>Exile an instant or sorcery card at random from your graveyard)\. Then copy each card exiled with ~\. You may cast any number of the copies without paying their mana costs\.", (p, m) =>
                new Script(SceneScripts.Bombard)),
            new Rule(@"You may attach target Aura or Equipment attached to a creature you control to target creature you control\.", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec("target Aura or Equipment attached to a creature you control", new CardFilter("Aura or Equipment attached to a creature you control")
                {
                    Where = (card, c) => (card.IsAura || card.IsEquipment) && card.AttachedToId is int id && c.State.GetCard(id) is CardInstance host && host.IsCreature && host.ControllerId == c.ControllerId
                }));
                p._scope.Targets.Add(TargetSpec.YourCreature);
                return new OptionalMay("Attach it to the other creature?", new Act(c =>
                {
                    var (card, host) = (CardSet.Target(first).Find(c).FirstOrDefault(), CardSet.Target(first + 1).Find(c).FirstOrDefault());
                    if (card != null && host != null && SceneScripts.CanBeAttached(card, host, c)) c.Game.Attach(card.InstanceId, host.InstanceId);
                }));
            }),
            new Rule(@"Search your library for a (?<what>[A-Za-z]+) card and reveal it\. If (?<if>[^,.]+), you may put that card onto the battlefield tapped\. If you don't put the card onto the battlefield, put it into your hand\. Then shuffle\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                var condition = p.ParseCondition(m.Groups["if"].Value);
                return filter == null || condition == null ? null : new Script(c => SceneScripts.FindForEither(c, filter, condition));
            }),
            new Rule(@"Choose (?<cards>up to two target creatures)\. Until your next turn, whenever either of those creatures deals combat damage, (?<then>[^.]+)\.", (p, m) =>
                p.On(m, cards => p.ParseSentence(m.Groups["then"].Value) is Effect then
                    ? new SetUpTrigger("Whenever either of those creatures deals combat damage, " + m.Groups["then"].Value + ".", new TriggerCondition(TriggerType.DealsCombatDamage) { Fits = (e, _) => e.IsAllDamage || e.PlayerId == null }, then) { Cards = cards, IsRepeated = true, Lasts = Duration.UntilYourNextTurn }
                    : null)),
            new Rule(@"(?<first>Look at a card at random in target player's hand)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers("target player");
                return who == null ? null : p.Then(m, new Script(c => SceneScripts.LookAtRandomCard(c, who)));
            }),
            new Rule(@"Any number of target players each mill (?<n>[a-z]+) cards\. If (?<if>[^,.]+), each of those players mills (?<more>[a-z]+) cards instead\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var (few, many) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), ParseWord(m.Groups["more"].Value.ToLowerInvariant()));
                return condition == null || few < 1 || many < 1 ? null : MillEither();

                Effect MillEither()
                {
                    var first = p._scope.Targets.Count;
                    if (p.ParseSentence($"any number of target players each mill {m.Groups["n"].Value} cards") == null) return null;
                    var last = p._scope.Targets.Count;
                    var who = new PlayerSet("those players", c => Enumerable.Range(first, last - first).SelectMany(i => PlayerSet.Target(i).Find(c)).ToList());
                    return new Mill(who, new Amount("cards", c => condition.IsMet(c) ? many : few));
                }
            }),
            new Rule(@"Each opponent may sacrifice a nontoken creature of their choice\. Each opponent who doesn't loses (?<n>\d+) life for each (?<what>[^.]+)\.", (p, m) =>
            {
                var filter = p.ParsePermanents("nontoken creature");
                var each = p.ParseExpression("the number of " + Regex.Replace(m.Groups["what"].Value, @"\bcard\b", "cards"));
                return filter == null || each == null ? null : new EachUnless(PlayerSet.Opponents, new[] { ("Sacrifice a nontoken creature", new Cost { Sacrifice = filter }) },
                    new LoseLife(PlayerSet.Deciding, new Amount("life for each card", c => int.Parse(m.Groups["n"].Value) * each.Evaluate(c))));
            }),
            new Rule(@"Choose a player\. They put two \+1/\+1 counters on a creature they control\. Choose a second player to draw a card\. Then choose a third player to create two Treasure tokens\.", (p, m) => new Script(SceneScripts.Bestow)),
            new Rule(@"Each opponent chooses money, friends, or secrets\. For each player who chose money, you and that player each create a Treasure token\. For each player who chose friends, you and that player each create a 1/1 green and white Citizen creature token\. For each player who chose secrets, you and that player each draw a card\.",
                (p, m) => new Script(SceneScripts.HoldCeremony)),
            new Rule(@"You and target opponent each reveal the top card of your library\. You each lose life equal to the mana value of the card revealed by the other player\. You each put the card you revealed into your hand\.", (p, m) =>
            {
                var who = p.ParsePlayers("target opponent");
                return who == null ? null : new Act(c => SceneScripts.Duel(c, who));
            }),
            new Rule(@"You may search your library for an Aura card with mana value less than or equal to that Aura and with a different name than each Aura you control, put that card onto the battlefield attached to ~, then shuffle\.", (p, m) => new Script(SceneScripts.FindAura)),
            new Rule(@"Put each creature card exiled with ~ onto the battlefield under your control with a flying counter on it\. Each of them is a 1/1 Spirit in addition to its other types\.", (p, m) =>
                new Script(c => SceneScripts.ReleaseGhosts(c, FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && o.Face.IsCreature).ToList()))),
            new Rule(@"(?<first>Target player [^.]+)\. That player may copy (?:this spell|~) and may choose a new target for that copy\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var who = p._scope.ThatPlayer ?? PlayerSet.Target(p._scope.Targets.Count - 1);
                return first == null || !p._isSpell ? null : new Sequence(first, new Script(c => SceneScripts.LetCopy(c, who)));
            }),
            new Rule(@"Each player may put two \+1/\+1 counters on a creature they control\. If a player does, creatures that player controls can't attack you or planeswalkers you control until your next turn\.", (p, m) => new Script(SceneScripts.Advocate)),
            new Rule(@"Target opponent chooses a permanent they control and returns it to its owner's hand\. Then they shuffle each nonland permanent they control into its owner's library\.", (p, m) =>
            {
                var who = p.ParsePlayers("target opponent");
                return who == null ? null : new Script(c => SceneScripts.KeepAlmostNothing(c, who));
            }),
            new Rule(@"Each player chooses a color\. Then exile each permanent unless it's colorless or it's only the color its controller chose\.", (p, m) => new Script(SceneScripts.KeepOneColor)),
            new Rule(@"Roll two d12 and choose one result\. ~ deals damage equal to that result to each creature\. Then create a number of Treasure tokens equal to the other result\.", (p, m) => new Script(SceneScripts.Endeavor)),
            new Rule(@"Exile all cards from target player's library, then that player shuffles their hand into their library\.", (p, m) =>
            {
                var who = p.ParsePlayers("target player");
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c))
                    {
                        c.Game.MoveCards(player.Library.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
                        c.Game.MoveCards(player.Hand.Select(o => o.InstanceId).ToList(), ZoneType.Library);
                        c.Game.Shuffle(player.PlayerId);
                    }
                });
            }),
            new Rule(@"You may reveal the top card of your library\. If you do, (?<cast>you may cast that card without paying its mana cost if the two spells have the same mana value|counter that spell if it has the same mana value as the revealed card)\.", (p, m) =>
            {
                var isCast = m.Groups["cast"].Value.StartsWith("you", StringComparison.OrdinalIgnoreCase);
                return new Script(c => SceneScripts.CompareTop(c, isCast));
            }),
            new Rule(@"Separate all permanents target player controls into two piles\. That player sacrifices all permanents in the pile of their choice\.", (p, m) =>
            {
                var who = p.ParsePlayers("target player");
                return who == null ? null : new Script(c => SceneScripts.SplitPermanents(c, who));
            }),
            new Rule(@"(?<first>Put X \+1/\+1 counters on target creature you control)\. Then counter up to one target spell unless its controller pays (?:mana equal to|\{X\}, where X is) the greatest power among creatures you control\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var index = first == null ? -1 : p.AddStackTarget("target spell");
                if (index < 0) return null;
                Optional(p._scope.Targets[index]);
                return new Sequence(first, new Script(c => SceneScripts.CounterUnlessPower(c, index)));
            }),
            new Rule(@"For each creature you control with power greater than that creature's base power, put a number of \+1/\+1 counters on that creature equal to the difference\.", (p, m) => new Act(c =>
            {
                foreach (var (card, more) in c.Controller.Battlefield.Where(o => o.IsCreature).Select(o => (o, o.Power - o.Effective.BasePower)).Where(o => o.Item2 > 0).ToList()) c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, more);
            })),
            new Rule(@"Copy that spell for each other creature you control that the spell could target\. Each copy targets a different one of those creatures\.", (p, m) => new Script(SceneScripts.CopyForOthers)),
            new Rule(@"(?<first>Target creature you control fights target creature an opponent controls)\. If the creature the opponent controls is dealt excess damage this way, add that much (?<color>\{[WUBRG]\})\.(?<rest>.*)", (p, m) =>
            {
                var before = p._scope.Targets.Count;
                var fight = p.ParseSentence(m.Groups["first"].Value);
                if (fight == null || p._scope.Targets.Count != before + 2) return null;
                var color = ParseColor(m.Groups["color"].Value.Trim('{', '}')) ?? ManaCost.Parse(m.Groups["color"].Value).Colors.First();
                return p.Then(m, new Sequence(fight, new Act(c =>
                {
                    var hurt = CardSet.Target(before + 1).Recall(c).FirstOrDefault();
                    var excess = hurt == null ? 0 : c.State.History.Skip(c.EventsBefore).Where(e => e.Card == hurt && e.Type == TriggerType.IsDealtDamage && !e.IsAllDamage).Sum(e => e.Excess);
                    if (excess > 0) c.Game.AddMana(c.ControllerId, Enumerable.Repeat(color, excess).ToArray());
                })));
            })
        };
    }
}

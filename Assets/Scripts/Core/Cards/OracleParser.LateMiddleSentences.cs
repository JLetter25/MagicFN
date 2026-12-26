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
    // Sentences with the words of OracleParser.LateMiddleWords.cs. What they do is in Effects/LateMiddleEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Regex OwnerAndOthers = new Regex("^its owner (?<one>(?:draws?|loses?|gains?|discards?|mills?) [^.]+?) and each other player (?<two>[^.]+)$", Options);

        /// <summary>"Its owner draws a card and each other player loses 1 life": everybody but the owner, and not the opponents of whoever controlled it.</summary>
        private Effect ParseOwnerAndOthers(string text)
        {
            var match = OwnerAndOthers.Match(text);
            if (!match.Success || !((_scope.It ?? _scope.That) is CardSet card)) return null;
            var owner = PlayerSet.OwnerOf(card);
            var others = new PlayerSet("each other player", c =>
            {
                var ids = owner.Find(c).Select(o => o.PlayerId).ToList();
                return PlayerSet.Everyone.Find(c).Where(o => !ids.Contains(o.PlayerId)).ToList();
            });
            var (one, two) = (ParsePredicate(owner, ToBaseVerb(match.Groups["one"].Value)), ParsePredicate(others, ToBaseVerb(match.Groups["two"].Value)));
            return one == null || two == null ? null : new Sequence(one, two);
        }

        private static readonly Rule[] LateMiddleSentences =
        {
            new Rule("shuffle your graveyard into your library", (p, m) => new Act(c =>
            {
                c.Game.MoveCards(c.Controller.Graveyard.Select(o => o.InstanceId).ToList(), ZoneType.Library);
                c.Game.Shuffle(c.ControllerId);
            })),
            new Rule(@"add that much (?<mana>\{[WUBRGC]\})", (p, m) =>
            {
                if (!(p._scope.ThatMuch is Amount much) || !(ParseMana(m.Groups["mana"].Value) is { } mana)) return null;
                var isKept = p._keepsLateMana = new bool[1];
                return new Act(c => c.Game.AddMana(c.ControllerId, Enumerable.Repeat(mana[0], Math.Max(0, much.Evaluate(c))).ToArray(), isKept[0]));
            }),
            new Rule("until end of turn, you don't lose this mana as steps and phases end", (p, m) => p.KeepLateMana()),
            new Rule("you don't lose this mana as steps and phases end until end of turn", (p, m) => p.KeepLateMana()),
            new Rule("you may play X additional lands this turn", (p, m) =>
            {
                p._scope.UsesX = true;
                return new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { ExtraLandPlays = c.X }, Duration.EndOfTurn));
            }),
            new Rule(@"return ~ from your graveyard to the battlefield tapped(?<attacks> and attacking)? with an? (?<type>[+-]1/[+-]1|[a-z]+) counter on it", (p, m) =>
                p.ParseSentence($"return ~ from your graveyard to the battlefield tapped{m.Groups["attacks"].Value}") is Effect back ? EnterAs.Create(back, new AddCounters(CardSet.Selected, m.Groups["type"].Value.ToLowerInvariant(), 1)) : null),
            new Rule("incubate (?<n>#) (?<times>two|three|four|five) times", (p, m) => p.With(m, n => new Repeat(WordIn(m, "times"), new Incubate(n)))),
            new Rule("(?<cards>target creature|that creature|it) phases out until ~ leaves the battlefield", (p, m) => p._isSpell ? null : p.On(m, cards => new PhaseOut(cards) { UntilSourceLeaves = true })),
            new Rule("remove all attacking creatures from combat and untap them", (p, m) => new Act(LateMiddleScripts.StopAttack)),
            new Rule("copy (?<what>target [^.]*?spell) with (?<with>[^.]+?)(?<new> and (?:you )?may choose new targets for the copy)?", (p, m) =>
            {
                var filter = p.ParseSpells($"{m.Groups["what"].Value.Substring(7)}s with {m.Groups["with"].Value}")?.Filter;
                if (filter == null) return null;
                p._scope.Targets.Add(new TargetSpec($"{m.Groups["what"].Value} with {m.Groups["with"].Value}", filter, ZoneType.Stack));
                var index = p._scope.Targets.Count - 1;
                p._scope.Mention(CardSet.Target(index));
                return p._scope.Copied = new CopyOnStack(c => StackTargets.Find(c, index)) { MayChooseTargets = m.Groups["new"].Success };
            }),
            new Rule("(?:it|that creature) gains (?<a>[a-z ]+?) if (?<ifa>[^,.]+?) and (?<b>[a-z ]+?) if (?<ifb>[^,.]+) until your next turn", (p, m) =>
            {
                Effect Read(string keyword, string when) => p.ParseCondition(when) is Condition condition && p.ParseSentence($"it gains {keyword} until your next turn") is Effect gain ? new Conditional(condition, gain) : null;
                var (one, two) = (Read(m.Groups["a"].Value, m.Groups["ifa"].Value), Read(m.Groups["b"].Value, m.Groups["ifb"].Value));
                return one == null || two == null ? null : new Sequence(one, two);
            }),
            new Rule("each creature attacks each combat if able(?<other> and attacks a player other than you if able)? until your next turn", (p, m) =>
                new ChangeEvenLater(new CardFilter("creatures", "Creature"), c => new Modification { Keywords = m.Groups["other"].Success ? new[] { Keyword.MustAttack, Keyword.AttacksOthersThan + c.ControllerId } : new[] { Keyword.MustAttack } }, Duration.UntilYourNextTurn)),
            new Rule("(?<cards>it|~|that creature|that token) can't be sacrificed this turn", (p, m) => p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Keywords = new[] { Keyword.CannotBeSacrificed } }))),
            new Rule(@"put (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? on up to one (?<what>(?!target)[^.]+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value + "s") ?? p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                return p.With(m, n => new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Battlefield, 1) { IsUpTo = true }, new AddCounters(CardSet.Selected, m.Groups["type"].Value.ToLowerInvariant(), n)));
            }),
            new Rule(@"(?<who>that creature's controller|its controller) may have ~ deal (?<then>\d+ damage to [^.]+)", (p, m) =>
            {
                var card = p._scope.That ?? p._scope.It;
                var then = card == null ? null : p.ParseSentence("~ deals " + m.Groups["then"].Value);
                return then == null ? null : new OptionalMay($"Have it deal {m.Groups["then"].Value}?", then) { Who = PlayerSet.ControllerOf(card) };
            }),
            new Rule(@"~ deals (?<n>\d+|X) damage to up to one (?<to>target player or planeswalker|target creature)", (p, m) =>
            {
                var before = p._scope.Targets.Count;
                var effect = p.ParseSentence($"~ deals {m.Groups["n"].Value} damage to {m.Groups["to"].Value}");
                if (effect == null || p._scope.Targets.Count != before + 1) return null;
                Optional(p._scope.Targets[before]);
                return effect;
            }),
            new Rule(@"(?<one>~ gets [^,.""]+? until end of turn) and (?<two>deals? [^.]+)", (p, m) =>
            {
                var one = p.ParseSentence(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseSentence("~ " + m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule(@"exile up to twice X (?<what>target cards from graveyards)", (p, m) =>
            {
                var before = p._scope.Targets.Count;
                var effect = p.ParseSentence("exile up to X " + m.Groups["what"].Value);
                if (effect == null) return null;
                foreach (var target in p._scope.Targets.Skip(before)) target.Number = new Amount("twice X", c => 2 * c.X);
                return effect;
            }),
            new Rule(@"(?<cards>[^.]*?target [^.]+?) phase out at the beginning of the next end step", (p, m) => p.On(m, cards => new SetUpTrigger("They phase out.", ParseLaterStep("the next end step"), new PhaseOut(cards)), allowGroups: true)),
            new Rule(@"untap (?<cards>target [^.]+?) and remove it from combat", (p, m) => p.On(m, cards => new Sequence(new UntapPermanent(cards), new RemoveFromCombat(cards)))),
            new Rule("exile all but the bottom card of target player's library", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) c.Game.MoveCards(player.Library.Take(player.Library.Count - 1).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
                });
            }),
            new Rule(@"~ deals (?<one>\d+ damage to target [^.]+?) and (?<two>\d+ damage to target [^.]+)", (p, m) =>
            {
                var one = p.ParseSentence("~ deals " + m.Groups["one"].Value);
                var two = one == null ? null : p.ParseSentence("~ deals " + m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule("draw a card for each (?<what>tapped creature) its controller controls", (p, m) => new DrawCards(PlayerSet.You, new Amount("the tapped creatures of that player", c =>
                CardSet.Attached.Recall(c).Select(o => c.Remember(o).ControllerId).Distinct().Sum(id => c.State.Battlefield.Count(o => o.IsCreature && o.IsTapped && o.ControllerId == id))))),
            new Rule("you may cast an? (?<what>[a-z, ]*?spell) from your (?<from>graveyard|hand or graveyard)(?<life> by paying life equal to its mana value rather than paying its mana cost)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value)?.Filter;
                if (spells == null) return null;
                var hand = m.Groups["from"].Value.StartsWith("hand", StringComparison.OrdinalIgnoreCase);
                return new CastNow(new CardSet("those cards", c => hand ? c.Controller.Hand.Concat(c.Controller.Graveyard) : c.Controller.Graveyard), spells) { IsFree = false, PaysLifeInstead = m.Groups["life"].Success };
            }),
            new Rule("you may cast a (?<what>[a-z ]*?spell) from your hand, from your graveyard, or from among cards you own in exile without paying its mana cost", (p, m) => p.ParseSpells(m.Groups["what"].Value)?.Filter is CardFilter spells
                ? new CastNow(new CardSet("those cards", c => c.Controller.Hand.Concat(c.Controller.Graveyard).Concat(c.State.Cards.Where(o => o.Zone == ZoneType.Exile && o.OwnerId == c.ControllerId))), spells) : null),
            new Rule(@"(?<may>you may )?return (?<what>(?:up to one )?target [^.]*? cards?) with mana value (?<how>equal to|less than or equal to) (?<n>that spell's mana value|the number of [^.]+? in your graveyard) from your graveyard to (?<to>your hand|the battlefield)", (p, m) =>
            {
                var before = p._scope.Targets.Count;
                var isExact = m.Groups["how"].Value.StartsWith("equal", StringComparison.OrdinalIgnoreCase);
                var isAboutSpell = m.Groups["n"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase);
                if (isAboutSpell && !p._scope.IsAboutCastSpell) return null;
                var value = isAboutSpell ? new Amount(m.Groups["n"].Value, c => c.Trigger?.Snapshot?.ManaValue ?? -1) : p.ParseExpression(m.Groups["n"].Value);
                var effect = value == null ? null : p.ParseSentence($"{m.Groups["may"].Value}return {m.Groups["what"].Value} from your graveyard to {m.Groups["to"].Value}");
                if (effect == null || p._scope.Targets.Count != before + 1) return null;
                p._scope.Targets[before] = p._scope.Targets[before].Narrow(new CardFilter(m.Groups["what"].Value) { Where = (card, c) => isExact ? card.ManaValue == value.Evaluate(c) : card.ManaValue <= value.Evaluate(c) });
                return effect;
            }),
            new Rule(@"add (?<colors>\{[WUBRGC]\}(?:, \{[WUBRGC]\})*,? or \{[WUBRGC]\})", (p, m) => new AddMana(1) { Colors = Regex.Matches(m.Groups["colors"].Value, @"(?<=\{)[WUBRGC]", RegexOptions.IgnoreCase).Cast<Match>().Select(o => (ManaType)Enum.Parse(typeof(ManaType), o.Value, true)).ToArray() }),
            new Rule("you choose which creatures attack this turn", (p, m) => new Act(c => c.State.AttacksChosenBy = c.ControllerId)),
            new Rule("you choose which creatures block this turn and how those creatures block", (p, m) => new Act(c => c.State.BlocksChosenBy.Add((c.ControllerId, false)))),
            new Rule("creatures your opponents control block this turn if able, and you choose how those creatures block", (p, m) => new Sequence(
                new ChangeEvenLater(new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent }, _ => new Modification { Keywords = new[] { Keyword.MustBlock } }, Duration.EndOfTurn),
                new Act(c => c.State.BlocksChosenBy.Add((c.ControllerId, true))))),
            new Rule("the next (?<what>[a-z ]*?spell(?: of the chosen type)?) you cast this turn can be cast (?<how>as though it had flash|without paying its mana cost)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value)?.Filter;
                if (spells == null) return null;
                var isFlash = m.Groups["how"].Value.StartsWith("as", StringComparison.OrdinalIgnoreCase);
                return new ChangeRules(isFlash ? new[] { new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.CastAsThoughFlash) { Player = Side.You, Cards = spells, IsOnlyNext = true } } }
                    : new[] { ZoneType.Hand, ZoneType.Command, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Library }.Select(zone => new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = zone, ForSpells = true, IsFree = true, Cards = spells, IsOnlyNext = true, OnlyIfCastable = zone != ZoneType.Hand && zone != ZoneType.Command, OfAnyOwner = zone == ZoneType.Exile }
                    }).ToArray(), Duration.EndOfTurn);
            }),
            new Rule("destroy (?<cards>target [^.]+?) unless its controller has ~ deal damage to them equal to (?:his|her|its) power", (p, m) => p.On(m, cards => new AskPlayer(PlayerSet.ControllerOf(cards), "Take the damage, or let {0} be destroyed?",
                new DealDamage(Amount.PowerOf(CardSet.Source), null, PlayerSet.ControllerOf(cards)), new DestroyPermanent(cards)) { About = cards, Answers = ("Take the damage", "Let it be destroyed") })),
            new Rule("each opponent dealt combat damage this game by a creature named (?<name>[^.]+?) loses life equal to the amount of life you gained this turn", (p, m) =>
            {
                var name = m.Groups["name"].Value == "~" ? p._name : m.Groups["name"].Value;
                return !(p.ParseExpression("the amount of life you gained this turn") is Amount life) ? null : new Act(c =>
                {
                    var gained = life.Evaluate(c);
                    foreach (var player in PlayerSet.Opponents.Find(c).Where(o => gained > 0 && c.State.CombatDamageThisGame.Contains((name, o.PlayerId))).ToList()) c.Game.ChangeLife(player.PlayerId, -gained);
                });
            }),
            new Rule("you and those players each draw a card, then discard a card at random", (p, m) =>
            {
                var attackers = p._scope.Those;
                if (attackers == null) return null;
                // Only who is attacked, and not who controls an attacked planeswalker.
                var all = new PlayerSet("you and those players", c =>
                {
                    var ids = LateMiddleScripts.FindAttackedPlayers(c, attackers);
                    return PlayerSet.Everyone.Find(c).Where(o => o.PlayerId == c.ControllerId || ids.Contains(o.PlayerId)).ToList();
                });
                return new Sequence(new DrawCards(all, 1), new DiscardAtRandom(all, 1));
            }),
            new Rule("that attacking player creates (?<token>an? tapped [^.]+? token[^.]*?) that's attacking that opponent", (p, m) =>
            {
                var attacker = new PlayerSet("that attacking player", c => new[] { c.State.GetPlayer(c.State.ActivePlayerId) });
                var whom = PlayerSet.TriggerPlayer;
                return p.ParsePredicate(attacker, "create " + m.Groups["token"].Value) is Effect create ? new Sequence(create, new JoinAttack(CardSet.Selected) { Whom = whom }) : null;
            }),
            new Rule("exile the top card of each of those opponents' libraries", (p, m) =>
            {
                var sources = p._scope.Those;
                if (sources == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new ExileTop(new PlayerSet("those opponents", c => LateMiddleScripts.FindHurtPlayers(c, sources).Where(id => id != c.ControllerId).Select(c.State.GetPlayer).ToList()), 1);
            }),
            new Rule("roll a six-sided die plus an additional six-sided die for each mana from Treasures spent to activate this ability", (p, m) =>
                new RollDice(new Amount("the dice", c => 1 + (c.Item?.Payment.Count(u => u.IsFromTreasure) ?? 0)), 6)),
            new Rule("choose a card at random exiled with ~ and put it onto the battlefield(?<tapped> tapped)?", (p, m) => new Script(c => LateMiddleScripts.PutExiledAtRandom(c, m.Groups["tapped"].Success))),
            new Rule("search your library for up to (?<n>[a-z]+) (?<what>[^.,]+? cards) (?:that have|with) different names, exile them, then shuffle", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                return noun == null || !noun.IsCard || noun.HasZone || WordIn(m, "n") < 1 ? null : new Script(c => LateMiddleScripts.SearchToExile(c, noun.Filter, WordIn(m, "n")));
            }),
            new Rule("(?<who>defending player|target opponent) chooses an? (?<what>[^.]+? card) in your graveyard", (p, m) =>
            {
                var who = m.Groups["who"].Value.StartsWith("def", StringComparison.OrdinalIgnoreCase) ? p.ParsePlayers("defending player") : p.AddPlayerTarget(TargetSpec.Opponent);
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (who == null || noun == null || !noun.IsCard || noun.HasZone) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.That = CardSet.Selected;
                return new Script(c => LateMiddleScripts.ChooseFromYourGraveyard(c, who, noun.Filter));
            }),
            new Rule("~'s owner (?<does>[^.]+?), then that player (?<then>[^.]+)", (p, m) =>
            {
                var owner = PlayerSet.OwnerOf(CardSet.Source);
                var one = p.ParsePredicate(owner, ToBaseVerb(m.Groups["does"].Value));
                p._scope.ThatPlayer = owner;
                var two = one == null ? null : p.ParseSentence("that player " + m.Groups["then"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule("~ deals damage equal to the excess to any target other than that permanent", (p, m) =>
            {
                if (p._scope.ThatMuch == null) return null;
                var excess = p._scope.ThatMuch;
                var effect = p.ParseSentence("~ deals 1 damage to any target");
                if (effect == null) return null;
                p._scope.Targets[p._scope.Targets.Count - 1] = p._scope.Targets.Last().Narrow(new CardFilter("other permanents") { Where = (card, c) => card != c.Trigger?.Card });
                return new DealDamage(excess, p._scope.Targets.Count - 1);
            }),
            new Rule("copy (?<what>target activated or triggered ability) you control from another legendary source that's not a commander", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec(m.Value.Substring(5), null) { Abilities = (item, c) => item.ControllerId == c.ControllerId && item.SourceCardId != c.Source.InstanceId &&
                    (item.SourceSnapshot?.Looks ?? c.State.GetCard(item.SourceCardId).Effective).HasType("Legendary") && !c.State.GetCard(item.SourceCardId).IsCommander });
                var index = p._scope.Targets.Count - 1;
                return p._scope.Copied = new CopyOnStack(c => StackTargets.Find(c, index));
            }),
            new Rule("two target players exchange life totals", (p, m) =>
            {
                var (one, two) = (p.AddPlayerTarget(TargetSpec.Player), p.AddPlayerTarget(TargetSpec.Player));
                p._lifeOfTwo = new Amount("the difference between their life totals", c => one.Find(c).Concat(two.Find(c)).ToList() is var both && both.Count == 2 ? Math.Abs(both[0].Life - both[1].Life) : 0);
                return new Act(c => LateMiddleScripts.ExchangeLife(c, one, two));
            }),
            new Rule(@"(?<cards>(?:up to X )?target creatures?(?: you control)?) gains? (?<gained>[a-z ]+) until end of turn and can't be blocked this turn except by creatures with (?<with>[a-z ]+)", (p, m) =>
            {
                var (gained, with) = (ParseKeywords(m.Groups["gained"].Value), ParseKeywords(m.Groups["with"].Value));
                return gained == null || with?.Length != 1 ? null : p.On(m, cards => new Act(c =>
                {
                    var those = cards.Find(c).ToList();
                    if (those.Count == 0) return;
                    c.Game.AddContinuousEffect(new ContinuousEffect(those, new Modification { Keywords = gained }, Duration.EndOfTurn, c.ControllerId));
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.BlockRestriction) { Cards = Fixed(those, "those creatures"), OtherCards = new CardFilter($"creatures with {with[0]}", "Creature") { WithKeyword = with[0] } }
                    }, Duration.EndOfTurn);
                }), true);
            }),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LateMiddlePassages =
        {
            new Rule(@"Copy any number of target instant (?:and/)?or sorcery spells\. You may choose new targets for the copies\.", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                for (var i = 0; i < MaximumTargets; i++) p._scope.Targets.Add(new TargetSpec("target instant or sorcery spell", new CardFilter("instant or sorcery spell", "Instant", "Sorcery"), ZoneType.Stack) { IsOptional = true, CanStop = true, IsDistinct = true });
                return new Script(c => LateMiddleScripts.CopySpells(c, first));
            }),
            new Rule(@"You may draw cards equal to (?<x>[^.]+)\. If you do, discard that many cards\.(?<rest>.*)", (p, m) => p.ParseExpression(m.Groups["x"].Value) is Amount count
                ? p.Then(m, new OptionalMay("Draw cards and discard as many?", new Sequence(new DrawCards(PlayerSet.You, count), new DiscardCards(PlayerSet.You, count)))) : null),
            new Rule(@"You may (?<cost>pay MANA)\. If you do, (?<then>create [^"".]+""[^""]+"")\.?", (p, m) => p.Paid(PlayerSet.You, m)),
            new Rule(@"You may (?<first>[^.]+)\. If you don't, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var first = p.ParseSentence("you may " + m.Groups["first"].Value) ?? (m.Groups["first"].Value == "cast it" && p._scope.It != null ? new CastNow(p._scope.It) { IsFree = false } : null);
                var before = (p._scope.It, p._scope.That);
                var then = first is OptionalMay || first is CastNow ? p.ParseSentence(m.Groups["then"].Value) : null;
                // "It gains haste until end of turn" after a token is about that token.
                if (!(then is CreateToken)) (p._scope.It, p._scope.That) = before;
                return then == null ? null : p.Then(m, new Script(c => LateMiddleScripts.IfYouDoNot(c, first, then)));
            }),
            new Rule(@"(?<one>[^.]+?) if (?<if>[^.]+)\. Otherwise, (?<else>you may pay \{X\}\. When you do, .+)", (p, m) =>
            {
                var (when, one) = (p.ParseCondition(m.Groups["if"].Value), p.ParseSentence(m.Groups["one"].Value));
                var otherwise = when == null || one == null ? null : p.ParseEffect(Wording.Capitalize(m.Groups["else"].Value));
                return otherwise == null ? null : new Conditional(when, one, otherwise);
            }),
            new Rule(@"Choose an opponent\. At the beginning of that player's next end step, (?<one>[^.]+?) if (?<not>they didn't attack you that turn)\. Otherwise, (?<two>[^.]+)\.", (p, m) =>
            {
                var (one, two) = (p.ParseSentence(m.Groups["one"].Value), p.ParseSentence(m.Groups["two"].Value));
                return one == null || two == null ? null : new Script(c => LateMiddleScripts.WatchNextTurn(c, m.Value, one, two));
            }),
            new Rule(@"(?<who>That opponent|They) may pay (?<mana>\{X\}, where X is (?<x>[^.]+)|MANA)\. If they don't, (?:they can't attack (?<you>you)|creatures they control can't attack (?<what>[A-Z][a-z]+s you control)) this (?:combat|turn)\.", (p, m) =>
            {
                var who = p._scope.ThatPlayer;
                var x = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : null;
                var filter = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : null;
                if (who == null || m.Groups["x"].Success != (x != null) || m.Groups["what"].Success != (filter != null)) return null;
                return new UnlessPays(who, c => new Cost { Mana = x == null ? ManaCost.Parse(m.Groups["mana"].Value) : ManaCost.Parse($"{{{x.Evaluate(c)}}}") }, new Act(c =>
                {
                    var ids = who.Find(c).Select(o => o.PlayerId).ToList();
                    var you = c.ControllerId;
                    c.Game.AddRule(c.Source, you, new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.AttackBan)
                        {
                            Player = Side.Any, Forbids = (state, attacker, target, _) => ids.Contains(attacker.ControllerId) && (filter == null ? target.PlayerId == you
                                : target.CardId is int id && state.TryGetCard(id, out var card) && card.ControllerId == you && filter.Matches(card, new EffectContext(state, c.Source, you)))
                        }
                    }, Duration.EndOfTurn);
                }));
            }),
            new Rule(@"(?<cards>Target creature) phases out until ~ leaves the battlefield\. Tap that creature as it phases in this way\.", (p, m) => p._isSpell ? null : p.On(m, cards => new PhaseOut(cards) { UntilSourceLeaves = true, EntersTapped = true })),
            new Rule(@"Untap all creatures, then those creatures phase out until ~ leaves the battlefield\. Put a (?<type>[a-z]+) counter on ~ for each creature that phased out this way\.", (p, m) => p._isSpell ? null
                : new Act(c => LateMiddleScripts.PhaseOutAll(c, m.Groups["type"].Value.ToLowerInvariant()))),
            new Rule(@"Choose left or right\. Each player gains control of all (?<what>[^.]+?) controlled by the next player in the chosen direction\.", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter
                ? new Script(c => LateMiddleScripts.PassAround(c, filter)) : null),
            new Rule(@"Choose left or right\. Until your next turn, each player may attack only the nearest opponent in the last chosen direction and planeswalkers controlled by that opponent\.", (p, m) =>
                new Script(c => LateMiddleScripts.AttackOneWay(c, m.Value))),
            new Rule(@"Each player rolls a d(?<sides>\d+)\. If one or more opponents had the highest result, ~ can't attack those players or planeswalkers they control this combat\.", (p, m) =>
                new Act(c => LateMiddleScripts.RollToAttack(c, int.Parse(m.Groups["sides"].Value), m.Value))),
            new Rule(@"(?:The|Until end of turn, the) next time they would draw a card this turn, instead they exile the top card of their library\. They may play it this turn\.", (p, m) => p._scope.ThatPlayer is PlayerSet who
                ? new Act(c => LateMiddleScripts.ExileInsteadOfDraw(c, who, m.Value)) : null),
            new Rule(@"Flip a coin\. (?:If you lose the flip, (?<lose>[^.]+\.) )?If you win the flip, (?<win>you may [^.]+\. If you do, .+)", (p, m) =>
            {
                var lose = m.Groups["lose"].Success ? p.ParseEffect(Wording.Capitalize(m.Groups["lose"].Value)) : null;
                var win = m.Groups["lose"].Success && lose == null ? null : p.ParseEffect(Wording.Capitalize(m.Groups["win"].Value));
                return win == null ? null : new FlipCoin(win, lose ?? new Sequence());
            }),
            new Rule(@"You may (?<first>[^.]+)\. If you do, (?<then>[^.]+)\. If you don't, (?<else>[^.]+)\.", (p, m) =>
            {
                var both = p.ParseEffect($"You may {m.Groups["first"].Value}. If you do, {m.Groups["then"].Value}.");
                var before = (p._scope.It, p._scope.That);
                if (before.It == null && p._scope.It == null) p._scope.It = p._scope.This;
                var otherwise = both is OptionalMay || both is Script ? p.ParseSentence(m.Groups["else"].Value) : null;
                (p._scope.It, p._scope.That) = before;
                return otherwise == null ? null : new Script(c => LateMiddleScripts.IfYouDoNot(c, both, otherwise));
            }),
            new Rule(@"That source's controller exiles a card from their hand at random\. If it's a land card, you may put it onto the battlefield under your control\. Otherwise, you may cast it without paying its mana cost\.", (p, m) =>
                new Script(c => LateMiddleScripts.UseRandomCard(c, MiddleScripts.ControllerOfSource))),
            new Rule(@"Remove all attacking creatures from combat and untap them\. After this phase, there is an additional combat phase\. Each of those creatures attacks that combat if able\. They can't attack you or planeswalkers you control that combat\.", (p, m) =>
                new Act(c => LateMiddleScripts.StartOver(c, m.Value))),
            new Rule(@"Starting with you, each player chooses up to one (?<what>[^.]+?) from among permanents your opponents control\. Exile those permanents\.", (p, m) => p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "\\bpermanent\\b", "permanents") + " your opponents control") is CardFilter filter
                ? new Script(c => LateMiddleScripts.EachChoosesToExile(c, filter)) : null),
            new Rule(@"You may cast up to (?<n>two|three) instant and/or sorcery spells with total mana value (?<total>\d+) or less from your graveyard and/or hand without paying their mana costs\. If those spells would be put into your graveyard, exile them instead\.(?<rest>.*)", (p, m) =>
                p.Then(m, new Script(c => LateMiddleScripts.CastWithTotal(c, WordIn(m, "n"), int.Parse(m.Groups["total"].Value))))),
            new Rule(@"Search your library for (?<one>an? [^.]+? card)\. If (?<if>~ was kicked|this spell was kicked), instead search your library for (?<two>[^.]+)\. (?:Reveal those cards|reveal them), put them into your hand, then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var when = p.ParseCondition(m.Groups["if"].Value);
                var usual = p.ParseNoun(Regex.Replace(m.Groups["one"].Value, "^an? ", "", Options));
                var kinds = Regex.Split(m.Groups["two"].Value, " and ").Select(o => p.ParseNoun(Regex.Replace(o, "^an? ", "", Options))).ToList();
                if (when == null || kinds.Append(usual).Any(n => n == null || !n.IsCard || n.HasZone)) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Conditional(when, new SearchForEach(kinds.Select(k => k.Filter).ToArray(), ZoneType.Hand, false), new SearchLibrary(usual.Filter, ZoneType.Hand)));
            }),
            new Rule(@"Each opponent chooses an artifact, a creature, an enchantment, and a planeswalker from among the nonland permanents they control, then sacrifices the rest\.", (p, m) =>
                new Script(c => MiddleScripts.KeepOneOfEach(c, new[] { "Artifact", "Creature", "Enchantment", "Planeswalker" }, PlayerSet.Opponents))),
            new Rule(@"Target player adds (?<n>#) mana of any one color\. The next spell they cast this turn has cascade\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => LateMiddleScripts.GiveManaAndCascade(c, who, ParseWord(m.Groups["n"].Value.ToLowerInvariant())));
            }),
            new Rule(@"If (?<if>[^.]+?), (?<then>[^.]+)\. Otherwise, (?<else>[^.]+)\. (?<rest>Then if .+)", (p, m) => p.ParseEffect($"If {m.Groups["if"].Value}, {m.Groups["then"].Value}. Otherwise, {m.Groups["else"].Value}.") is Effect either ? p.Then(m, either) : null),
            new Rule(@"You may cast an artifact, instant, or sorcery spell from your graveyard\. If an instant or sorcery spell cast this way would be put into your graveyard, exile it instead\.", (p, m) =>
                new CastNow(new CardSet("your graveyard", c => c.Controller.Graveyard), new CardFilter("artifact, instant, or sorcery card", "Artifact", "Instant", "Sorcery")) { IsFree = false, ExilesWhich = o => o.Face.HasType("Instant") || o.Face.HasType("Sorcery") }),
            new Rule(@"(?<exile>Exile up to one target [^.]+?)(?: and copy it|\. Copy it)\. You may cast the copy\.(?: If you do, (?<then>[^.]+)\.)?", (p, m) =>
            {
                var exile = p.ParseSentence(m.Groups["exile"].Value);
                var card = p._scope.It;
                var then = !m.Groups["then"].Success ? new Sequence() : exile == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return exile == null || then == null || card == null ? null : new Script(c => LateMiddleScripts.CastExiledCopy(c, exile, card, then));
            }),
            new Rule(@"(?<once>Choose an? [^.]+? and create a tapped and attacking token that's a copy of it\. Sacrifice that token at the beginning of the next end step\.) Repeat this process once\.", (p, m) =>
            {
                var match = Regex.Match(m.Groups["once"].Value, "^Choose an? (?<what>[^.]+?) and create", Options);
                var filter = p.ParsePermanents(Regex.Replace(match.Groups["what"].Value, "\\bcreature\\b", "creatures")) ?? p.ParsePermanents(match.Groups["what"].Value);
                if (filter == null) return null;
                return new Script(c => LateMiddleScripts.CopyRiders(c, filter, 2));
            }),
            new Rule(@"Choose a number between 1 and 5\. Flip that many coins\. For each flip you win, draw a card\. For each flip you lose, ~ deals 2 damage to you\. If you won five flips this way, (?<then>you may cast spells from your hand this turn without paying their mana costs)\.", (p, m) =>
            {
                var rules = p.ParseStaticRules("you may cast spells from your hand without paying their mana costs");
                return rules == null ? null : new Script(c => LateMiddleScripts.FlipForFortune(c, rules));
            }),
            new Rule(@"For each player, choose friend or foe\. Each friend (?<friend>[^.]+)\. Each foe (?<foe>[^.]+)\.", (p, m) =>
            {
                var (friends, foes) = (LateMiddleScripts.SideOf("each friend", true), LateMiddleScripts.SideOf("each foe", false));
                var friend = p.ParsePredicate(friends, ToBaseVerb(m.Groups["friend"].Value));
                var foe = friend == null ? null : p.ParsePredicate(foes, ToBaseVerb(m.Groups["foe"].Value));
                return foe == null ? null : new Sequence(new Script(LateMiddleScripts.ChooseFriends), friend, foe);
            }),
            new Rule(@"(?<add>Add [^.]+\. Spend this mana only [^.]+\.) (?<rest>.+)", (p, m) => p.ParseEffect(m.Groups["add"].Value) is Effect add ? p.Then(m, add) : null),
            new Rule(@"Choose target creature\. Until your next turn, if that creature would deal combat damage to one of your opponents, it deals (?<times>double|triple) that damage to that player instead\.", (p, m) =>
            {
                var cards = p.ParseCards("target creature");
                var times = m.Groups["times"].Value.Equals("double", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
                return cards == null ? null : new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList())
                    {
                        var (id, count) = (card.InstanceId, card.ZoneChangeCount);
                        c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                        {
                            Rule = new RuleChange(RuleType.Damage) { Times = times, OnlyCombat = true, OnlyToPlayers = true, Harmed = Side.Opponent, Player = Side.Any, Cards = new CardFilter(card.Name) { Where = (o, _) => o.InstanceId == id && o.ZoneChangeCount == count } }
                        }, Duration.UntilYourNextTurn);
                    }
                });
            }),
            new Rule(@"Exile the top card of (?<whose>[a-z' ]+?)'s library face down\. You may look at it for as long as it remains exiled\.", (p, m) => p.ParsePlayers(m.Groups["whose"].Value) is PlayerSet whose ? new ExileTop(whose, 1) { IsHidden = true, IsKnownToYou = true } : null),
            new Rule(@"Exile the bottom card of each opponent's library face down\. For as long as those cards remain exiled, you may look at them, you may cast permanent spells from among them, and you may spend mana as though it were mana of any color to cast those spells\.", (p, m) =>
                new Sequence(new Act(LateMiddleScripts.ExileBottomCards), new AllowPlaying(CardSet.Selected, Duration.Permanent) { OnlySpells = true, SpendsAnyMana = true, Spells = new CardFilter("permanent card") { Where = (card, _) => card.Face.IsPermanent } })),
            new Rule(@"For each player, you choose a creature that player controls\. Then each player sacrifices all other creatures they control that don't share a creature type with the chosen creature they control\.", (p, m) => new Script(LateMiddleScripts.Winnow)),
            new Rule(@"(?<one>Create [^.]+?\.) If you rolled (?:an? )?(?<n>\d+) or higher, instead create that token and (?<two>[^.]+)\.", (p, m) =>
            {
                if (!(p._leastRoll is int least)) return null;
                var (one, two) = (p.ParseEffect(m.Groups["one"].Value), p.ParseSentence("create " + m.Groups["two"].Value));
                var more = int.Parse(m.Groups["n"].Value);
                // Every die that is good enough counts for itself.
                Amount Rolls(int from) => new Amount("the dice", c => c.Trigger?.Dice?.Results.Count(r => r >= from) ?? 0);
                return one == null || two == null ? null : new Sequence(new Repeat(Rolls(least), one), new Repeat(Rolls(more), two));
            }),
            new Rule(@"Choose a kind of counter at random that ~ doesn't have on it from among (?<kinds>[^.]+)\. Put a counter of that kind on ~\.", (p, m) =>
            {
                var kinds = Regex.Split(m.Groups["kinds"].Value, ",? and |, ").Select(o => o.Trim().ToLowerInvariant()).Where(o => o.Length > 0).ToList();
                return kinds.Any(k => k != CounterType.PlusOnePlusOne && ParseKeywords(k) == null) ? null : new Act(c => LateMiddleScripts.AddRandomKind(c, kinds));
            }),
            new Rule(@"Create a token that's a copy of it at the beginning of the next end step\. The token enters with half that many \+1/\+1 counters on it, rounded down\.", (p, m) =>
            {
                var (it, much) = (p._scope.It, p._scope.ThatMuch);
                return it == null || much == null ? null : new Act(c => LateMiddleScripts.SplitLater(c, it, much.Evaluate(c) / 2, m.Value));
            }),
            new Rule(@"Sacrifice it\. If you do, return those cards to the battlefield under their owner's control\.", (p, m) => p._scope.Those is CardSet those && !p._isSpell ? new Script(c => LateMiddleScripts.OpenUrn(c, those)) : null),
            new Rule(@"Surveil (?<n>\d+)\. If you put an? (?<what>[^.]+? card) into your graveyard this way, put that card into your hand\.", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                return noun == null || !noun.IsCard || noun.HasZone ? null : new Script(c => LateMiddleScripts.SurveilAndTake(c, int.Parse(m.Groups["n"].Value), noun.Filter));
            }),
            new Rule(@"Exile that card instead of putting it into (?<whose>your|a) graveyard as it resolves\.(?<back> If you do, return it to your hand at the beginning of the next end step\.)?", (p, m) => !p._scope.IsAboutCastSpell ? null
                : new Act(c => LateMiddleScripts.ExileAsItResolves(c, m.Groups["whose"].Value.Equals("your", StringComparison.OrdinalIgnoreCase), m.Groups["back"].Success))),
            new Rule(@"exile it instead of putting it into a graveyard as it resolves\.", (p, m) => p._scope.IsAboutCastSpell ? new Act(c => LateMiddleScripts.ExileAsItResolves(c, false, false)) : null),
            new Rule(@"Choose one of them at random\. You may cast it without paying its mana cost\.", (p, m) => p._scope.Those is CardSet those ? new Script(c => LateMiddleScripts.CastOneAtRandom(c, those)) : null),
            new Rule(@"That player exiles it, then exiles cards from the top of their library until they exile a card that shares a card type with it\. That player may cast that card without paying its mana cost\. Then they put all cards exiled with ~ on the bottom of their library in a random order\.", (p, m) =>
                p._scope.IsAboutCastSpell ? new Script(LateMiddleScripts.BrewStorm) : null),
            new Rule(@"That player exiles it\. If the player does, they may cast a spell from among other cards exiled with ~ without paying its mana cost\.", (p, m) => p._scope.IsAboutCastSpell ? new Script(LateMiddleScripts.UsePool) : null),
            new Rule(@"Each opponent reveals cards from the top of their library until they reveal X land cards, then puts all cards revealed this way into their graveyard\.", (p, m) =>
            {
                p._scope.UsesX = true;
                return new Act(LateMiddleScripts.GrindMinds);
            }),
            new Rule(@"Counter all spells your opponents control and all abilities your opponents control\. (?<token>Create an? [^.]+? token(?: with [^.]+?)?) for each of them\.", (p, m) =>
            {
                p._scope.Factor = new Amount("the countered ones", c => c.LastAmount);
                var create = p.ParseSentence(m.Groups["token"].Value);
                p._scope.Factor = null;
                return create == null ? null : new Script(c => LateMiddleScripts.CounterAllAndCreate(c, create));
            }),
            new Rule(@"That player chooses draw step, main phase, or combat phase\. The player skips each instance of the chosen step or phase this turn\.", (p, m) => new Script(c => LateMiddleScripts.SkipSomething(c, m.Value))),
            new Rule(@"Choose a color\. Target player adds (?<n>#) mana of the chosen color for each (?:artifact|creature|permanent) sacrificed this way\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => LateMiddleScripts.AddForSacrificed(c, who, ParseWord(m.Groups["n"].Value.ToLowerInvariant())));
            }),
            new Rule(@"You may cast up to one target instant card and/or up to one target sorcery card from your graveyard each with mana value X or less without paying their mana costs\. If a spell cast this way would be put into your graveyard, exile it instead\. If X is (?<n>\d+) or more, copy each of those spells twice\. You may choose new targets for the copies\.", (p, m) =>
            {
                p._scope.UsesX = true;
                foreach (var type in new[] { "Instant", "Sorcery" })
                {
                    p._scope.Targets.Add(Optional(new TargetSpec($"target {type.ToLowerInvariant()} card from your graveyard with mana value X or less", new CardFilter($"{type.ToLowerInvariant()} card", type) { Side = Side.You, Where = (card, c) => card.ManaValue <= c.X }, ZoneType.Graveyard)));
                }
                var first = p._scope.Targets.Count - 2;
                return new Script(c => LateMiddleScripts.FinishPromise(c, first, int.Parse(m.Groups["n"].Value)));
            }),
            new Rule(@"(?<first>.+?) If ~ was cast from a graveyard, exile it, then put it onto the battlefield transformed under its owner's control with an? (?<type>[a-z]+) counter on it\.", (p, m) =>
                p._isSpell && p.ParseEffect(m.Groups["first"].Value) is Effect first ? new Sequence(first, new Script(c => LateMiddleScripts.ReturnAsPermanent(c, m.Groups["type"].Value.ToLowerInvariant()))) : null),
            new Rule(@"Until end of turn, (?<rule>you may cast [a-z ]+? from your graveyard by foraging in addition to paying their other costs\. If you cast a spell this way, that creature enters with an? [a-z]+ counter on it)\.", (p, m) =>
                p.ParseStaticRules(m.Groups["rule"].Value) is List<StaticAbility> rules ? new ChangeRules(rules, Duration.EndOfTurn) : null),
        };
    }
}

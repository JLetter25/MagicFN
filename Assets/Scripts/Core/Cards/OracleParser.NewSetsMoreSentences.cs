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
    // Sentences of the newest sets. See OracleParser.NewSetsMore.cs. What they do is in Effects/MoreNewSetEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        // What a player does, without the player: "Target opponent exiles ..." and "Exile ..." See ParsePredicate.
        private static readonly Rule[] NewSetPlayerRules =
        {
            // When several are as great, that player chooses one of them.
            new Rule("exile an? (?<one>[a-z]+)(?: or (?<two>[a-z]+))? (?:they|you) control with the greatest (?<stat>mana value|power) among \\k<one>s(?: and \\k<two>s)? (?:they|you) control", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["one"].Value + (m.Groups["two"].Success ? " or " + m.Groups["two"].Value : "")) is CardFilter what)) return null;
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                p._scope.Mention(CardSet.Selected);
                return new SacrificeGreatest(p._who, what, card => isPower ? card.Power : card.ManaValue) { IsExile = true };
            }),
        };

        /// <summary>A sentence whose targets have to fit one more demand, which the usual words for them do not know.</summary>
        /// <param name="text">The sentence without it.</param>
        /// <param name="also">The demand, or null when it is not understood.</param>
        /// <param name="words">How the player reads it.</param>
        private Effect ParseWithNarrowTargets(string text, CardFilter also, string words)
        {
            var start = _scope.Targets.Count;
            if (also == null || !(ParseClause(text) is Effect does)) return null;
            for (var i = start; i < _scope.Targets.Count; i++)
            {
                var name = _scope.Targets[i].Text;
                _scope.Targets[i] = _scope.Targets[i].Narrow(also);
                _scope.Targets[i].Text = $"{name} {words}";
            }
            return does;
        }

        private static readonly Rule[] MoreNewSetSentences =
        {
            // ---------------------------------------------------------------- Two things in one sentence

            new Rule(@"(?<who>~|it|that creature) has base power (?<n>\d+) and (?<more>gains [^.]+?) until end of turn", (p, m) =>
                p.ParseClause($"{m.Groups["who"].Value} has base power {m.Groups["n"].Value} until end of turn") is Effect first && p.ParseClause($"{m.Groups["who"].Value} {m.Groups["more"].Value} until end of turn") is Effect second
                    ? new Sequence(first, second) : null),
            new Rule(@"(?<deals>~ deals # damage to [^.,]+?) and (?<more>gains [a-z ]+ until end of turn)", (p, m) =>
                p.ParseSentence(m.Groups["deals"].Value) is Effect first && p.ParseClause("~ " + m.Groups["more"].Value) is Effect second ? new Sequence(first, second) : null),
            new Rule("if (?<if>[^,]+), (?<then>whenever .+? this turn, .+)", (p, m) =>
                p.ParseCondition(m.Groups["if"].Value) is Condition condition && p.ParseSentence(m.Groups["then"].Value) is Effect then ? new Conditional(condition, then) : null),
            // Both are gone at the same moment.
            new Rule("(?:it|~) and (?<cards>(?:up to one )?(?:other )?target [^.,]+?) phase out", (p, m) => p._isSpell ? null : p.On(m, cards =>
                new PhaseOut(new CardSet("both of them", c => CardSet.Source.Find(c).Concat(cards.Find(c)).Distinct().ToList())))),
            new Rule(@"(?<who>it|that permanent|that creature|~) gains (?<keywords>[a-z ]+), ""(?<one>[^""]+?),?"",? and ""(?<two>[^""]+)""", (p, m) =>
            {
                var who = Regex.Replace(m.Groups["who"].Value, "^that permanent$", "it", Options);
                var steps = new[] { m.Groups["keywords"].Value, $"\"{m.Groups["one"].Value.TrimEnd('.')}.\"", $"\"{m.Groups["two"].Value.TrimEnd('.')}.\"" }.Select(has => p.ParseClause($"{who} gains {has}")).ToArray();
                return steps.Contains(null) ? null : new Sequence(steps);
            }),

            // ---------------------------------------------------------------- Targets with words of their own

            new Rule("exchange control of (?<both>two other target [^,.]+?) controlled by different players", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                if (!(p.ParseCards(m.Groups["both"].Value) is CardSet both) || p._scope.Targets.Count != start + 2) return null;
                foreach (var target in p._scope.Targets.Skip(start)) target.HasOwnController = true;
                p._scope.Exchanged = both;
                return new ExchangeControl(both, null);
            }),
            new Rule("(?<does>.+? target [^.]+? card from your graveyard) chosen at random", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                if (!(p.ParseSentence(m.Groups["does"].Value) is Effect does) || p._scope.Targets.Count != start + 1) return null;
                p._scope.Targets[start].IsAtRandom = true;
                return does;
            }),
            new Rule("(?<exile>exile up to one target creature) other than enchanted creature (?<until>until ~ leaves the battlefield)", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                if (!(p.ParseSentence($"{m.Groups["exile"].Value} {m.Groups["until"].Value}") is Effect exile) || p._scope.Targets.Count != start + 1) return null;
                p._scope.Targets[start] = p._scope.Targets[start].Narrow(new CardFilter("creature other than enchanted creature") { Where = (card, c) => c.Source.AttachedToId != card.InstanceId });
                p._scope.Targets[start].Text = "up to one target creature other than enchanted creature";
                return exile;
            }),
            new Rule("the owner of (?<cards>up to one (?:other )?target [^.,]+?) puts it on their choice of the top or bottom of their library", (p, m) =>
                p.On(m, cards => new Script(c => RemainingScripts.OwnersPutAway(c, cards.Find(c).ToList())))),
            new Rule("target spell or creature's owner puts it on their choice of the top or bottom of their library", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target spell or creature", CardFilter.Creature) { AlsoSpells = new CardFilter("spell") });
                var cards = CardSet.Target(p._scope.Targets.Count - 1);
                return new Script(c => RemainingScripts.OwnersPutAway(c, cards.Find(c).ToList()));
            }),

            // Whose loyalty it was does not matter when it is gone as the spell resolves: then no damage is dealt.
            new Rule("(?<cards>target planeswalker you control) deals damage equal to its loyalty to (?<to>target .+)", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["cards"].Value);
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new DealDamage(new Amount("its loyalty", c => from.Find(c).Sum(o => o.GetCounters(CounterType.Loyalty))), to) { From = from };
            }),
            new Rule("(?<does>(?<cards>target .+?) becomes an? [^.,]+? with base power and toughness) each equal to X plus (?<n>\\d+) until end of turn", (p, m) =>
            {
                if (p._scope.X != null) return null;
                p._scope.UsesX = true;
                p._scope.X = Amount.X.Plus(int.Parse(m.Groups["n"].Value));
                var does = p.ParseSentence(m.Groups["does"].Value + " X/X until end of turn");
                p._scope.X = null;
                return does;
            }),
            new Rule("(?<does>(?:~|it) deals damage equal to its power to each of up to) X targets(?:, where X is (?<x>.+))?", (p, m) =>
            {
                var x = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : p._scope.X;
                if (x == null || p._isSpell) return null;
                p._scope.UsesX = true;
                var start = p._scope.Targets.Count;
                var does = p.DamageEach(Amount.PowerOf(CardSet.Source), MaximumTargets, true);
                foreach (var target in p._scope.Targets.Skip(start)) target.Number = x;
                return does;
            }),
            new Rule("(?<tap>for each opponent, tap up to one target creature that player controls) (?<with>with lesser power) and goad it", (p, m) =>
            {
                var lesser = new CardFilter("creature with lesser power") { Where = (card, c) => card.Power < c.Remember(c.Source).Power };
                return p._isSpell || !(p.ParseWithNarrowTargets(m.Groups["tap"].Value, lesser, m.Groups["with"].Value) is Effect tap) || !(p._scope.Those is CardSet those) ? null : new Sequence(tap, new Goad(those));
            }),
            new Rule("(?<does>for each opponent, [^,.]*?up to one target (?<what>[^,.]+?) that player controls) (?<with>with(?:out)? an? [a-z]+ counter on it)", (p, m) =>
                p.ParseWithNarrowTargets(m.Groups["does"].Value, p.ParsePermanents($"{m.Groups["what"].Value} {m.Groups["with"].Value}"), m.Groups["with"].Value)),
            new Rule("each of those creatures (?:has|gains) \"(?<what>[^\"]+)\" for as long as it has an? (?<type>[a-z]+) counter on it", (p, m) =>
                p._scope.Those is CardSet each && ParseQuoted(m.Groups["what"].Value) is CardBehavior gained
                    ? new Script(c => MoreNewSetScripts.EachWhileItHasCounter(c, each, new Modification { Abilities = gained }, m.Groups["type"].Value.ToLowerInvariant())) : null),

            // ---------------------------------------------------------------- Rules for this turn

            // It changes the rules and not the creatures, so it counts for those that come later as well (611.2c).
            new Rule("(?<what>creatures you control with toughness greater than their power) assign combat damage equal to their toughness rather than their power (?:until end of turn|this turn)", (p, m) =>
                p.ParsePermanents("creature you control with toughness greater than its power") is CardFilter what ? new Act(c =>
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(Wording.Capitalize(m.Value) + ".") { Rule = new RuleChange(RuleType.DamageByToughness) { Cards = what } }, Duration.EndOfTurn)) : null),
            new Rule("(?<cards>target creature(?: with [a-z ]+?)?) can't be blocked this turn except by creatures with (?<with>[a-z ]+)", (p, m) =>
                ParseKeywords(m.Groups["with"].Value) is string[] with && with.Length == 1 ? p.On(m, cards => new Act(c =>
                {
                    var those = cards.Find(c).ToList();
                    if (those.Count > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{those[0].Name} can't be blocked except by creatures with {m.Groups["with"].Value}.")
                    {
                        Rule = new RuleChange(RuleType.BlockRestriction) { Cards = Fixed(those, "that creature"), OtherCards = new CardFilter("creatures with " + with[0], "Creature") { WithKeyword = with[0] } }
                    }, Duration.EndOfTurn);
                })) : null),

            // ---------------------------------------------------------------- Copies

            // X is what was chosen for the spell, also for one that costs nothing.
            new Rule(@"copy (?<what>it|that spell) X times(?<new>(?: and|,)(?: you)? may choose new targets for the copies)?", (p, m) =>
            {
                if (!(p._isSpell && p._scope.It?.Text == CardSet.Source.Text) && !p.IsSpellThatWasCast(m.Groups["what"].Value)) return null;
                return p._scope.Copied = new CopyOnStack(StackTargets.OfTrigger, XOfTheSpell) { MayChooseTargets = m.Groups["new"].Success };
            }),
            new Rule("~ becomes a copy of (?<what>up to one target artifact, non-Aura enchantment, or land)(?:, except (?<except>.+?))? until your next turn", (p, m) =>
            {
                var changes = m.Groups["except"].Success ? ParseCopyChanges(m.Groups["except"].Value) : new CopyChanges();
                if (changes == null) return null;
                p._scope.Targets.Add(new TargetSpec(m.Groups["what"].Value, new CardFilter("artifact, non-Aura enchantment, or land")
                {
                    Where = (card, _) => card.Effective.HasType("Artifact") || card.Effective.HasType("Land") || (card.Effective.HasType("Enchantment") && !card.Effective.HasType("Aura"))
                }) { IsOptional = true });
                return new BecomeCopy(CardSet.Source, CardSet.Target(p._scope.Targets.Count - 1), changes, false) { Lasts = Duration.UntilYourNextTurn };
            }),

            // ---------------------------------------------------------------- For a while

            new Rule("gain control of (?<cards>target .+?) until the end of your next turn", (p, m) => p.On(m, cards => new GainControl(cards, Duration.UntilEndOfYourNextTurn))),
            new Rule(@"(?<cards>it|that creature|that permanent|~) gains ""(?<gained>[^""]+)"" until the end of your next turn", (p, m) =>
                ParseQuoted(m.Groups["gained"].Value) is CardBehavior gained ? p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Abilities = gained }) { Duration = Duration.UntilEndOfYourNextTurn }) : null),
            new Rule("until the end of your next turn, (?<cards>target creature(?: [^.,]+)?) attacks that player each combat if able", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? p.On(m, cards => new ChangeUntilEot(cards, c => new Modification { Keywords = who.Find(c).Take(1).Select(player => Keyword.MustAttackPlayer + player.PlayerId).ToArray() })
                {
                    Duration = Duration.UntilEndOfYourNextTurn
                }) : null),
            new Rule("whenever (?<cards>that creature|it) attacks (?<whom>a player|the monarch) this turn, (?<then>.+)", (p, m) => p.WatchWithTargets(m.Value, p.FindMeant(m.Groups["cards"].Value), TriggerType.Attacks,
                m.Groups["then"].Value, Duration.EndOfTurn, true, (e, c) => e.DoneTo is int player && (m.Groups["whom"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase) || c.State.MonarchId == player))),

            new Rule("whenever (?:either|any) of those creatures deals combat damage to a player this combat, (?<then>.+)", (p, m) =>
            {
                if (!(p.WatchWithTargets(m.Value, p._scope.Those, TriggerType.DealsCombatDamage, m.Groups["then"].Value, Duration.EndOfTurn, true) is SetUpTrigger watch)) return null;
                watch.IsOnlyThisCombat = true;
                return watch;
            }),
            new Rule("until your next turn, whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value, Duration.UntilYourNextTurn)),
            new Rule("(?:until end of turn, )?whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value)),
            new Rule("at the beginning of the end step (?:on|of) your next turn, (?<then>.+)", (p, m) =>
                p.ParseSentence(m.Groups["then"].Value) is Effect then ? new Script(c => MoreNewSetScripts.AtEndOfNextTurn(c, Wording.Capitalize(m.Value) + ".", then)) : null),
            new Rule("(?<who>it|that creature|that permanent) (?<what>can't become untapped|doesn't untap during its controller's untap step) for as long as (?<while>you control ~|~ remains on the battlefield)", (p, m) =>
            {
                if (p._isSpell || !(p.FindMeant(m.Groups["who"].Value) is CardSet cards)) return null;
                var keyword = m.Groups["what"].Value.StartsWith("can't", StringComparison.OrdinalIgnoreCase) ? Keyword.CannotBecomeUntapped : Keyword.DoesNotUntap;
                var isYours = m.Groups["while"].Value.StartsWith("you", StringComparison.OrdinalIgnoreCase);
                return new ForAsLongAs(new ChangeUntilEot(cards, _ => new Modification { Keywords = new[] { keyword } }), (source, controllerId) => !isYours || source.ControllerId == controllerId);
            }),

            // ---------------------------------------------------------------- Cards that go somewhere

            new Rule("return (?<cards>it|that card) to the battlefield under (?<whose>your|its owner's) control tapped and attacking", (p, m) =>
                p.ParseClause($"return {m.Groups["cards"].Value} to the battlefield tapped under {m.Groups["whose"].Value} control") is Effect back ? new Sequence(back, new JoinAttack(CardSet.Selected)) : null),
            new Rule("put a random (?<what>[^.]+? card) from among them (?<to>onto the battlefield|into your hand)", (p, m) =>
                p._scope.HasPile && p.ParsePileCards(m.Groups["what"].Value) is CardFilter what ? new TakeFromPile(ParsePlace(m.Groups["to"].Value), (what, 1)) { IsAtRandom = true } : null),
            new Rule("you may put an? (?<what>[^.]+? card) milled this way into your hand", (p, m) =>
            {
                if (!(p.ParsePileCards(m.Groups["what"].Value) is CardFilter what)) return null;
                p.MentionMilled();
                return new Script(c => MoreNewSetScripts.TakeMilled(c, what, null));
            }),

            new Rule("put (?<cards>up to one target [^.]+?) onto the battlefield under its owner's control", (p, m) => p.On(m, cards =>
            {
                p._scope.Mention(CardSet.Selected);
                return new MoveToZone(cards, ZoneType.Battlefield) { SelectsCards = true };
            })),
            // Nothing is targeted. All of them enter together.
            new Rule("(?:then )?for each opponent, put an? (?<what>[^.]+? card) from that player's graveyard(?<when> that was put there from their library this turn)? onto the battlefield under your control", (p, m) =>
            {
                var noun = p.ParseNoun($"{m.Groups["what"].Value} from an opponent's graveyard{m.Groups["when"].Value}");
                if (noun?.Filter == null || !noun.IsCard) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new Sequence(new Script(c => MoreNewSetScripts.ChooseFromEachGraveyard(c, noun.Filter)), new MoveToZone(CardSet.Selected, ZoneType.Battlefield) { UnderYourControl = true, SelectsCards = true });
            }),
            // One more of each kind, all at the same time.
            new Rule("for each kind of counter on target permanent or player, give that permanent or player another counter of that kind", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target permanent or player", new CardFilter("permanent")) { Players = Side.Any });
                var index = p._scope.Targets.Count - 1;
                return new Act(c => MoreNewSetScripts.GiveOneOfEach(c, c.Targets[index])) { Needs = c => MoreNewSetScripts.FindKinds(c, c.Targets[index]).Any() };
            }),

            // Names with a comma.
            new Rule(@"you may search your library for a card named (?<name>[A-Z][^.,]+, [^.,]+), reveal it, put it into your hand, then shuffle", (p, m) =>
            {
                var name = m.Groups["name"].Value;
                return new OptionalMay($"Search your library for {name}?", new SearchLibrary(new CardFilter("card named " + name) { Where = (card, _) => card.IsNamed(name) }, ZoneType.Hand));
            }),
            // What is attached is chosen now and not targeted, so an attached card with hexproof can be chosen as well.
            new Rule("destroy up to one (?<what>Equipment|Aura) attached to (?<to>that creature|it)", (p, m) =>
            {
                var (host, what) = (p.FindMeant(m.Groups["to"].Value), p.ParsePermanents(m.Groups["what"].Value));
                if (host == null || what == null) return null;
                var attached = new CardFilter(m.Groups["what"].Value + " attached to it") { Where = (card, c) => what.Matches(card, c) && host.Find(c).Any(o => card.AttachedToId == o.InstanceId) };
                return new Sequence(new ChooseCards(PlayerSet.You, attached, ZoneType.Battlefield, 1) { IsUpTo = true, Sentence = m.Value }, new DestroyPermanent(CardSet.Selected));
            }),
        };
    }
}

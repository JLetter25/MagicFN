#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Banding (702.22), attackers that become blocked or unblocked by an effect (509.1h), blockers that change places, and what lasts until the end
    // of combat (500.5a). These rules are only used for lines that nothing else explains.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] BandRewords = new[]
        {
            (@"""(bands with other [^"".]+)\.""", "$1."),
            (@"^(Whenever ~ (?:blocks or )?becomes blocked by an? (?-i:([A-Z][a-z]+)), [^.]*?)that \2\b", "$1that creature"),
            (@"\b(unless) that ability's controller (pays)\b", "$1 its controller $2"),
            (@"\bremove ~ from combat and it can't block this turn\. Creatures it was blocking that had become blocked by only ~ this combat become unblocked\.",
                "~ leaves combat and can't block this turn.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Regex BandedWith = new Regex("^(?<noun>.+?) banded with (?:it|~)$", Options);

        private bool AddBandQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = BandedWith.Match(text);
            if (!match.Success) return false;
            conditions.Add((card, c) => c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == c.Source.InstanceId) is AttackingCreature attack &&
                c.State.Combat.FindBand(attack).Any(a => a.CardId == card.InstanceId));
            text = match.Groups["noun"].Value;
            return true;
        }

        private static readonly Reading<CardSet>[] BandCards =
        {
            // A spell attacks nobody. All opponents of the active player are defending players during combat, and whoever casts the spell chooses one of them (802.2, 802.2a).
            new Reading<CardSet>("target (?<noun>[^,.]+?) defending player controls", (p, m) =>
            {
                if (!p._isSpell || !(p.ParsePermanents(m.Groups["noun"].Value) is CardFilter cards)) return null;
                var fits = cards.Where;
                cards.Where = (card, c) => fits?.Invoke(card, c) != false && c.State.Step.IsCombat() && card.ControllerId != c.State.ActivePlayerId;
                p._scope.Targets.Add(new TargetSpec(m.Value, cards));
                return p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
            })
        };

        // ---------------------------------------------------------------- Lines, conditions and rules

        private static readonly Reading<object>[] BandLines =
        {
            // The same as a rule for each of the two.
            new Reading<object>(@"(?<while>As long as [^,.]+, )?prevent all damage (?<by>(?-i:[A-Z][a-z]+s)) would deal to (?<one>~) and to (?<two>[^,.]+)\.", (p, m) =>
            {
                string To(string whom) => Wording.Capitalize($"{m.Groups["while"].Value}prevent all damage that would be dealt to {m.Groups[whom].Value} by {m.Groups["by"].Value}.");
                return p.TryBoth(To("one"), To("two")) ? (object)true : null;
            })
        };

        private static readonly Reading<Condition>[] BandConditions =
        {
            new Reading<Condition>("this ability has been activated (?<n>[a-z]+) or more times this turn", (p, m) =>
            {
                var count = WordIn(m, "n");
                return count < 1 ? null : new Condition(m.Value, c => BlockScripts.CountActivations(c) >= count);
            }),
            new Reading<Condition>("at least one other (?<one>(?-i:[A-Z][a-z]+)) creature is blocking that creature and no non-(?<two>[A-Za-z]+) creatures are blocking that creature", (p, m) =>
            {
                var type = ParseType(m.Groups["one"].Value);
                if (type == null || m.Groups["one"].Value != m.Groups["two"].Value || !(p._scope.That is CardSet that)) return null;
                return new Condition(m.Value, c =>
                {
                    var ids = that.Find(c).SelectMany(o => c.State.Combat?.Attackers.Where(a => a.CardId == o.InstanceId).SelectMany(a => a.BlockerIds) ?? Enumerable.Empty<int>());
                    var blockers = ids.Select(c.State.GetCard).ToList();
                    return blockers.Any(b => b != c.Source) && blockers.All(b => b.Effective.HasType(type));
                });
            })
        };

        private static readonly StaticRule[] BandStaticRules =
        {
            new StaticRule("attacking doesn't cause (?<cards>creatures [^,.]+?) to tap", (p, m) =>
                p.ParsePermanents(m.Groups["cards"].Value) is CardFilter cards ? Only(m, new RuleChange(RuleType.AttacksWithoutTapping) { Cards = cards }) : null)
        };

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] BandPassages =
        {
            new Rule(@"Remove (?<cards>target creature defending player controls) from combat\. Creatures it was blocking that had become blocked by only that creature this combat become unblocked\. " +
                     @"You may have it block an attacking creature of your choice\.", (p, m) =>
                p.On(m, cards => new Script(c => BlockScripts.BlockAnew(c, cards, countsEffects: true, isOptional: true)))),
            new Rule(@"Remove (?<cards>target blocking creature) from combat\. Creatures it was blocking that hadn't become blocked by another creature this combat become unblocked, then it blocks " +
                     @"an attacking creature of your choice\.", (p, m) =>
                p.On(m, cards => new Script(c => BlockScripts.BlockAnew(c, cards, countsEffects: false, isOptional: false)))),
            new Rule(@"Choose two target blocking creatures controlled by the same opponent\. If each of those creatures could block all creatures that the other is blocking, remove both of them from combat\. " +
                     @"Each one then blocks all creatures the other was blocking\.", (p, m) =>
            {
                var first = p.AddTwoTargets("target blocking creature an opponent controls", new CardFilter("blocking creature", "Creature") { IsBlocking = true, Side = Side.Opponent }, haveOneController: true);
                return new Act(c => BlockScripts.SwapBlocks(c, CardSet.Target(first), CardSet.Target(first + 1)));
            }),
            new Rule(@"Choose two target blocked attacking creatures\. If each of those creatures could be blocked by all creatures that the other is blocked by, each creature that's blocking exactly one of those " +
                     @"attacking creatures stops blocking it and is blocking the other attacking creature\.", (p, m) =>
            {
                var first = p.AddTwoTargets("target blocked attacking creature", new CardFilter("blocked attacking creature", "Creature")
                {
                    IsAttacking = true, Where = (card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId && a.IsBlocked) == true
                }, haveOneController: false);
                return new Act(c => BlockScripts.SwapBlockers(c, CardSet.Target(first), CardSet.Target(first + 1)));
            }),
            new Rule(@"(?<first>~ deals # damage to you unless you [^.]+\.) If (?:~|it) deals damage to you this way, (?<then>[^.]+\.)", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                p._scope.It = p._scope.This;
                var then = first == null ? null : p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value));
                return then == null ? null : new Sequence(first, new Conditional(new Condition("it has dealt damage to you",
                    c => c.State.History.Skip(c.EventsBefore).Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId == c.ControllerId)), then));
            }),
            new Rule(@"You may have ~ gain ""~ can't attack"" until end of combat\. If you do, (?<rule>attacking doesn't cause [^,.]+? to tap) this combat if ~ is untapped\.", (p, m) =>
            {
                var rules = p.ParseStaticRules(m.Groups["rule"].Value);
                if (rules == null) return null;
                var whileUntapped = rules.Select(r => new StaticAbility(m.Groups["rule"].Value) { Rule = r.Rule, Condition = new Condition("~ is untapped", c => c.IsSourceStillThere && !c.Source.IsTapped) }).ToList();
                return new OptionalMay("Let ~ stay home, so that your attacking creatures are not tapped?", new Sequence(
                    new GrantKeywordUntilEot(CardSet.Source, Keyword.CannotAttack) { Duration = Duration.EndOfCombat }, new ChangeRules(whileUntapped, Duration.EndOfCombat)));
            }),
            new Rule(@"You may have that opponent gain control of ~ until end of combat\. If you do, choose a player or planeswalker that opponent is attacking\. ~ is attacking that player or planeswalker\.",
                (p, m) => new Script(BlockScripts.JoinAttack))
        };

        /// <summary>Two different targets of the same kind.</summary>
        /// <returns>The number of the first one.</returns>
        private int AddTwoTargets(string text, CardFilter filter, bool haveOneController)
        {
            var first = _scope.Targets.Count;
            _scope.Targets.Add(new TargetSpec(text, filter));
            _scope.Targets.Add(new TargetSpec("another " + text, filter)
            {
                FitsAfter = (target, before, state) => before.Count <= first || (target != before[first] &&
                    (!haveOneController || state.GetCard(target.CardId.Value).ControllerId == state.GetCard(before[first].CardId.Value).ControllerId))
            });
            return first;
        }

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] BandSentences =
        {
            new Rule("(?<cards>[^,.]*?attacking creatures?) becomes? blocked", (p, m) =>
                p.On(m, cards => new Act(c => c.Game.BecomeBlocked(cards.Find(c).Select(o => o.InstanceId).ToList())), allowGroups: true)),
            new Rule("~ leaves combat and can't block this turn", (p, m) => new Sequence(
                new Act(c => { if (c.IsSourceStillThere) BlockScripts.LeaveBlocks(c, c.Source, countsEffects: true); }), new GrantKeywordUntilEot(CardSet.Source, Keyword.CannotBlock))),
            // Whoever loses banding loses "bands with other" as well (702.22b), but not the other way around.
            new Rule(@"(?<cards>target creature) loses (?<banding>banding and )?all ""bands with other"" abilities until end of turn", (p, m) =>
                p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { RemoveKeywords = new[] { m.Groups["banding"].Success ? Keyword.Banding : Keyword.BandsWithOther } }))),
            new Rule(@"put a \+1/\+1 counter on (?<cards>target creature) or that creature gains (?<keywords>[^.]+)", (p, m) =>
            {
                var gained = Regex.Split(m.Groups["keywords"].Value, ", or |, | or ", Options).Select(k => (Text: k, Keywords: ParseKeywords(k))).ToList();
                if (gained.Any(k => k.Keywords == null)) return null;
                return p.On(m, cards => new ModalChoice(p._who, new[] { ("Put a +1/+1 counter on it", (Effect)new AddCounters(cards, CounterType.PlusOnePlusOne, 1)) }.Concat(gained.Select(k =>
                    ($"Give it {k.Text}", (Effect)new ChangeUntilEot(cards, _ => new Modification { Keywords = k.Keywords }) { Duration = Duration.Permanent }))).ToArray()));
            }),
            new Rule("exchange its power and the power of target creature it's blocking until end of combat", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec("target creature it's blocking", new CardFilter("creature it's blocking", "Creature")
                {
                    Where = (card, c) => c.State.Combat?.FindBlockedBy(c.Source.InstanceId).Any(a => a.CardId == card.InstanceId) == true
                }));
                return new Act(c => BlockScripts.ExchangePower(c, CardSet.Target(index)));
            }),
            new Rule("(?<what>[^.]+) until end of combat", (p, m) => UntilEndOfCombat(p.ParseClause(m.Groups["what"].Value + " until end of turn")))
        };

        /// <summary>The same as "until end of turn", but it is over before that. Null for an effect that cannot end then.</summary>
        private static Effect UntilEndOfCombat(Effect effect)
        {
            switch (effect)
            {
                case ModifyStatsUntilEot stats: stats.Duration = Duration.EndOfCombat; return stats;
                case GrantKeywordUntilEot keywords: keywords.Duration = Duration.EndOfCombat; return keywords;
                case ChangeUntilEot change: change.Duration = Duration.EndOfCombat; return change;
                default: return null;
            }
        }
    }
}

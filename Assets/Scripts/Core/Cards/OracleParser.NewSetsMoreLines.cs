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
    // Whole lines of the newest sets, and what is always true. See OracleParser.NewSetsMore.cs.
    internal sealed partial class OracleParser
    {
        /// <summary>The result is false when the line cannot do what it says.</summary>
        private static readonly Reading<object>[] MoreNewSetLines =
        {
            // Its power stays what it is for everything else.
            new Reading<object>(@"As long as (?:equipped|enchanted) creature's toughness is greater than its power, it assigns combat damage equal to its toughness rather than its power\.", (p, m) =>
            {
                p._behavior.Statics.AddRange(Only(m, new RuleChange(RuleType.DamageByToughness)
                {
                    Cards = new CardFilter("the creature with it") { Where = (card, c) => c.Source.AttachedToId == card.InstanceId && card.Toughness > card.Power }
                }));
                return true;
            }),
            new Reading<object>(@"Each other creature you control gets \+(?<p>\d+)/\+(?<t>\d+) as long as it's not attacking or blocking\.", (p, m) =>
            {
                if (!(p.ParsePermanents("other creatures you control") is CardFilter others)) return false;
                p._behavior.Statics.Add(new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Matching,
                    Cards = new CardFilter("other creatures you control that aren't attacking or blocking")
                    {
                        Where = (card, c) => others.Matches(card, c) && !(c.State.Combat is CombatState combat && (combat.Attackers.Any(a => a.CardId == card.InstanceId) || combat.FindBlockedBy(card.InstanceId).Any()))
                    },
                    Change = new Modification { Power = int.Parse(m.Groups["p"].Value), Toughness = int.Parse(m.Groups["t"].Value) },
                });
                return true;
            }),
            // It keeps no other creature types.
            new Reading<object>(@"(?<who>Enchanted creature) is an? (?<what>[^.]+? with base power and toughness \d+/\d+)\. It can't attack and loses all abilities\.", (p, m) =>
                p.TryLine($"{m.Groups["who"].Value} loses all abilities and is {Wording.AddArticle(m.Groups["what"].Value)}.") && p.TryLine(m.Groups["who"].Value + " can't attack.")),
            // As many of each kind as the permanent has as it is copied. The counters are not part of the copy itself (707.2).
            new Reading<object>(@"(?<copy>You may have ~ enter as a copy of [^.,]+)(?<except>, except it isn't legendary)?\. If you do, it enters with additional counters on it equal to the same number and kinds of counters the copied permanent has on it\.", (p, m) =>
            {
                if (!p.TryLine($"{m.Groups["copy"].Value}{m.Groups["except"].Value}.")) return false;
                var isNotLegendary = m.Groups["except"].Success;
                p._behavior.EntersAsCopy.ChangesFor = (_, original, _) =>
                {
                    var changes = new CopyChanges { IsNotLegendary = isNotLegendary };
                    foreach (var kind in original.Counters) changes.Counters.AddRange(Enumerable.Repeat((kind.Key, (string)null), kind.Value));
                    return changes;
                };
                return true;
            }),
        };

        // ---------------------------------------------------------------- What is always true

        private static readonly StaticRule[] MoreNewSetStatics =
        {
            new StaticRule(@"creature spells you control and creature cards you own in any zone other than the battlefield or the stack get \+(?<p>\d+)/\+(?<t>\d+)", (p, m) =>
                new[] { new StaticAbility(m.Value) { CreaturesElsewhereGet = (int.Parse(m.Groups["p"].Value), int.Parse(m.Groups["t"].Value)) } }),
            new StaticRule(@"once during each of your turns, you may pay \{0\} rather than pay the mana cost for a spell you cast from exile", (p, m) => Once(m, Condition.YourTurn,
                new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Exile, OfAnyOwner = true, ForSpells = true, IsFree = true, OnlyIfCastable = true })),
            // Also for lethal damage, but not when it is sacrificed or has no toughness left.
            new StaticRule(@"if (?<what>an?(?:other)? [^,.]+?) with an? (?<type>[+-]1/[+-]1|[a-z]+) counter on it would be destroyed, instead remove all \k<type> counters from it and all damage already dealt to it is healed", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return p.ParseRuleCards(m.Groups["what"].Value) is CardFilter what ? Replace(m, new ReplacementEffect(ReplacementType.LosesCountersInstead)
                {
                    Player = Side.Any, CounterType = type, Cards = new CardFilter($"{what.Text} with {Wording.AddArticle(type)} counter on it") { Where = (card, c) => card.GetCounters(type) > 0 && what.Matches(card, c) }
                }) : null;
            }),
            new StaticRule("if (?<who>enchanted (?:player|opponent)) would lose life, they lose twice that much life instead", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.LoseLife) { Player = Side.Any, IsOnlyForEnchanted = true, Times = 2 })),
            new StaticRule("each creature you control with toughness greater than its power stations permanents using its toughness rather than its power", (p, m) =>
                Only(m, new RuleChange(RuleType.StationsWithToughness) { Player = Side.You })),
            // A creature of every type has all of them.
            new StaticRule(@"each (?<what>[^.,]+? you control) gets \+(?<n>\d+)/\+\k<n> for each of its creature types(?:, to a maximum of (?<most>\d+))?", (p, m) =>
            {
                if (p.ParsePermanents(m.Groups["what"].Value) is not CardFilter what) return null;
                var (n, most) = (int.Parse(m.Groups["n"].Value), m.Groups["most"].Success ? int.Parse(m.Groups["most"].Value) : int.MaxValue);
                var size = new Amount("its creature types", c => c.Affected == null ? 0 : Math.Min(most,
                    n * (c.Affected.Effective.IsEveryCreatureType ? Subtypes.CreatureTypes.Count : c.Affected.Effective.Types.Where(Subtypes.IsCreatureType).Distinct().Count())));
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = what, Change = new Modification { Power = size, Toughness = size } } };
            }),
            new StaticRule(@"if you would put one or more (?<type>[+-]1/[+-]1|[a-z]+) counters on (?<what>an? [^,.]+?), put twice that many \k<type> counters on that [a-z]+ instead", (p, m) => p.ParseRuleCards(m.Groups["what"].Value) is CardFilter cards
                ? Replace(m, new ReplacementEffect(ReplacementType.PlaceCounters) { Player = Side.You, Cards = cards, CounterType = m.Groups["type"].Value.ToLowerInvariant(), Times = 2, IsAboutWhoPuts = true }) : null),
        };
    }
}

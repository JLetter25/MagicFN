using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Banding and "bands with other" (702.22): which attackers may be one band, and who divides combat damage because of it. That a band is
    /// blocked together is in <see cref="GameEngine"/>.
    /// </summary>
    internal static class Banding
    {
        private const string Named = "creatures named ";

        /// <summary>
        /// Whether these attackers may be one band: all of them have banding, or all but one. Or they share what one of them bands with, such as
        /// legendary creatures (702.22c).
        /// </summary>
        public static bool CanBeBand(IReadOnlyCollection<CardInstance> creatures)
        {
            var withBanding = creatures.Count(c => c.HasKeyword(Keyword.Banding));
            return (withBanding > 0 && withBanding >= creatures.Count - 1) || FindOthers(creatures).Any(others => creatures.All(c => IsOne(c, others)));
        }

        /// <summary>Who else may join a band. They have to attack the same player, planeswalker or battle (702.22d).</summary>
        public static List<AttackingCreature> FindPartners(GameState state, IReadOnlyCollection<AttackingCreature> band, IEnumerable<AttackingCreature> others) =>
            others.Where(o => !band.Contains(o) && o.Target == band.First().Target && CanBeBand(band.Append(o).Select(a => state.GetCard(a.CardId)).ToList())).ToList();

        /// <summary>
        /// Whether the player whose creatures these are divides the damage of a creature that fights all of them: one has banding, or one bands with
        /// others like itself and another of those is there (702.22j, 702.22k).
        /// </summary>
        public static bool DividesDamage(IReadOnlyCollection<CardInstance> creatures) =>
            creatures.Any(c => c.HasKeyword(Keyword.Banding)) || FindOthers(creatures).Any(others => creatures.Count(c => IsOne(c, others)) > 1);

        /// <summary>Whether the defending player divides the damage of this attacker. Then none of it can trample over the blockers.</summary>
        public static bool IsLeftToDefender(GameState state, AttackingCreature attack) => DividesDamage(attack.BlockerIds.Select(state.GetCard).ToList());

        /// <summary>Who divides the combat damage of a creature. Usually that is its controller.</summary>
        public static int FindDivider(GameState state, int creatureId)
        {
            if (state.Combat.Attackers.FirstOrDefault(a => a.CardId == creatureId) is AttackingCreature attack)
            {
                return IsLeftToDefender(state, attack) ? attack.DefendingPlayerId : state.GetCard(creatureId).ControllerId;
            }
            var blocked = state.Combat.FindBlockedBy(creatureId).Select(a => state.GetCard(a.CardId)).ToList();
            return (DividesDamage(blocked) ? blocked[0] : state.GetCard(creatureId)).ControllerId;
        }

        /// <summary>
        /// The usual division when it is left to the player whose creatures get the damage: nobody dies, if that is possible. Otherwise all of it
        /// goes to one creature, which dies anyway or is worth least.
        /// </summary>
        public static List<DamageAssignment> SpareMost(GameState state, CardInstance source, IEnumerable<CardInstance> victims)
        {
            var left = Math.Max(0, ActionRules.GetCombatDamage(state, source));
            var all = victims.Select(v => (Card: v, Room: Math.Min(left, GetRoom(state, source, v)))).OrderByDescending(v => v.Room).ToList();
            if (all.Sum(v => v.Room) < left)
            {
                var one = all.OrderBy(v => v.Card.DamageMarked + GetAssigned(state, v.Card) >= ActionRules.GetDamageToDie(v.Card) ? 0 : 1).ThenBy(v => BasicBot.GetValue(v.Card)).First().Card;
                return new List<DamageAssignment> { new DamageAssignment(GameTarget.Card(one.InstanceId), left) };
            }
            var parts = new List<DamageAssignment>();
            foreach (var (card, room) in all)
            {
                var amount = Math.Min(left, room);
                if (amount > 0) parts.Add(new DamageAssignment(GameTarget.Card(card.InstanceId), amount));
                left -= amount;
            }
            return parts;
        }

        /// <summary>How much damage of this source a creature can take without dying.</summary>
        private static int GetRoom(GameState state, CardInstance source, CardInstance victim)
        {
            var shrinks = source.HasKeyword(Keyword.Wither) || source.HasKeyword(Keyword.Infect);
            if (victim.IsProtectedFrom(source) || (victim.HasKeyword(Keyword.Indestructible) && !shrinks)) return int.MaxValue;
            return source.HasKeyword(Keyword.Deathtouch) ? 0 : Math.Max(0, ActionRules.GetDamageToDie(victim) - victim.DamageMarked - GetAssigned(state, victim) - 1);
        }

        /// <summary>How much damage other creatures deal to it in this step, as far as that has been divided.</summary>
        private static int GetAssigned(GameState state, CardInstance victim) =>
            state.Combat.Attackers.Where(a => a.Assignment != null).SelectMany(a => a.Assignment).Concat(state.Combat.BlockerAssignments.Values.SelectMany(parts => parts))
                .Where(p => p.Target == GameTarget.Card(victim.InstanceId)).Sum(p => p.Amount);

        /// <summary>With whom these band. A creature that is not one of them itself does not count (702.22c).</summary>
        private static IEnumerable<string> FindOthers(IEnumerable<CardInstance> creatures) => creatures.SelectMany(c => c.Effective.Keywords
            .Where(k => k.StartsWith(Keyword.BandsWithOther, StringComparison.OrdinalIgnoreCase)).Select(k => k.Substring(Keyword.BandsWithOther.Length)).Where(others => IsOne(c, others))).Distinct();

        private static bool IsOne(CardInstance creature, string others) =>
            others.StartsWith(Named, StringComparison.OrdinalIgnoreCase) ? creature.IsNamed(others.Substring(Named.Length)) : creature.Effective.HasType("Legendary");
    }
}

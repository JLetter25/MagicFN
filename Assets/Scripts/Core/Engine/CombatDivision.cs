using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// The combat damage of all attackers is looked at as a whole (510.1e). Before any damage of a creature with trample goes on, all that block it
    /// need lethal damage, and what other attackers deal to them in the same step counts for that (702.19b). The player divides the damage of one
    /// attacker after the other. So each may leave to the next ones what these can still give, and has to give what the ones before it relied on.
    /// </summary>
    internal static class CombatDivision
    {
        /// <summary>How often one blocker or another is tried for deathtouch. Only a great many shared blockers need more, and then the division is refused.</summary>
        private const int MostTries = 10_000;

        /// <summary>With more damage than this, only the smallest and the greatest amounts are looked at.</summary>
        private const int ManyAmounts = 400;

        /// <summary>Something that has to get enough before the damage of an attacker may go on.</summary>
        private sealed class Need
        {
            public GameTarget Target { get; set; }
            public int Lethal { get; set; }
            public int Loyalty { get; set; }
            public int Given { get; set; }
            public bool HasDeathtouch { get; set; }

            /// <summary>Any damage of a source with deathtouch is lethal, but the loyalty of a planeswalker still counts in full (702.19c).</summary>
            public int Open => Math.Max(0, Math.Max(HasDeathtouch ? Math.Min(1, Lethal) : Lethal, Loyalty) - Given);
            public bool CanUseDeathtouch => !HasDeathtouch && Lethal > 0;

            public void TakeDeathtouch(Source from)
            {
                from.Left--;
                Given++;
                HasDeathtouch = true;
            }

            public void GiveBack(Source from)
            {
                from.Left++;
                Given--;
                HasDeathtouch = false;
            }
        }

        /// <summary>An attacker that can still give damage to one or another.</summary>
        private sealed class Source
        {
            public int Left { get; set; }
            public bool HasDeathtouch { get; set; }
            public IReadOnlyCollection<GameTarget> To { get; set; }

            public bool CanGiveTo(Need need) => Left > 0 && To.Contains(need.Target);
        }

        /// <summary>
        /// Who can get combat damage of an attacker besides being attacked by one that nothing blocks: the blockers are level 0, what is attacked is
        /// level 1, and for trample over planeswalkers the player is level 2. Nothing goes to a level before those below it have enough.
        /// </summary>
        public static List<(GameTarget Target, int Level)> FindLevels(GameState state, AttackingCreature attack)
        {
            var levels = attack.BlockerIds.Select(id => (Target: GameTarget.Card(id), Level: 0)).ToList();
            var isOverPlaneswalker = ActionRules.TramplesOverPlaneswalker(state, attack);
            if (!isOverPlaneswalker && !state.GetCard(attack.CardId).HasKeyword(Keyword.Trample)) return levels;
            // A planeswalker that is a creature as well can block what attacks it.
            if (ActionRules.CanDamageTarget(state, attack) && levels.All(l => l.Target != attack.Target)) levels.Add((attack.Target, 1));
            if (isOverPlaneswalker) levels.Add((GameTarget.Player(attack.DefendingPlayerId), 2));
            return levels;
        }

        /// <summary>Whether another attacker can deal damage to a blocker of this one, or to the planeswalker that both trample over.</summary>
        public static bool IsShared(GameState state, AttackingCreature attack)
        {
            var own = FindLevels(state, attack).Where(l => l.Target.CardId != null).Select(l => l.Target).ToList();
            return own.Count > 0 && state.Combat.Attackers.Any(o => o != attack && FindLevels(state, o).Any(l => own.Contains(l.Target)));
        }

        /// <summary>Whether the damage of all attackers can still become legal as a whole.</summary>
        /// <param name="state">The game. The damage of some attackers has been divided already.</param>
        /// <param name="attack">Whose damage is being divided.</param>
        /// <param name="parts">What it has given so far.</param>
        /// <param name="open">Who can still get something of it.</param>
        /// <param name="left">How much that is.</param>
        public static bool CanBeLegal(GameState state, AttackingCreature attack, IReadOnlyCollection<DamageAssignment> parts, IReadOnlyCollection<GameTarget> open, int left)
        {
            var (needs, sources) = (new List<Need>(), new List<Source>());
            var given = new List<(DamageAssignment Part, bool HasDeathtouch)>();
            foreach (var other in state.Combat.Attackers)
            {
                var attacker = state.GetCard(other.CardId);
                var damage = ActionRules.GetCombatDamage(state, attacker);
                if (damage <= 0 || !ActionRules.DealsDamageNow(state, attacker)) continue;
                var (hasDeathtouch, levels, isThis) = (attacker.HasKeyword(Keyword.Deathtouch), FindLevels(state, other), other == attack);
                var certain = isThis ? parts : other.Assignment ?? FindCertain(state, other, levels, damage);
                if (isThis && left > 0) sources.Add(new Source { Left = left, HasDeathtouch = hasDeathtouch, To = open });
                if (certain == null)
                {
                    sources.Add(new Source { Left = damage, HasDeathtouch = hasDeathtouch, To = levels.Select(l => l.Target).ToList() });
                    continue;
                }
                given.AddRange(certain.Where(p => p.Amount > 0).Select(p => (p, hasDeathtouch)));

                // Only what lies before the farthest target that gets something needs enough.
                var reached = levels.Where(l => certain.Any(p => p.Target == l.Target && p.Amount > 0)).Select(l => l.Level).DefaultIfEmpty(0).Max();
                if (isThis && left > 0) reached = Math.Max(reached, levels.Where(l => open.Contains(l.Target)).Select(l => l.Level).DefaultIfEmpty(0).Min());
                var isAsUnblocked = !(isThis && left > 0) && ActionRules.DamagesAsUnblocked(state, other) && levels.Where(l => l.Level == 0).All(l => certain.All(p => p.Target != l.Target || p.Amount == 0));
                foreach (var (target, level) in levels.Where(l => l.Level < reached && !(isAsUnblocked && l.Level == 0)))
                {
                    var need = needs.FirstOrDefault(n => n.Target == target);
                    if (need == null) needs.Add(need = new Need { Target = target });
                    var card = state.GetCard(target.CardId.Value);
                    if (level == 0) need.Lethal = Math.Max(0, ActionRules.GetDamageToDie(card) - card.DamageMarked);
                    if (reached == 2 && target == other.Target) need.Loyalty = card.GetCounters(CounterType.Loyalty);
                }
            }
            foreach (var (part, hasDeathtouch) in given)
            {
                if (!(needs.FirstOrDefault(n => n.Target == part.Target) is Need need)) continue;
                need.Given += part.Amount;
                need.HasDeathtouch |= hasDeathtouch;
            }
            return CanAllGetEnough(needs, sources);
        }

        /// <summary>What an undivided attacker deals in any case, or null when it can go to one or another.</summary>
        private static IReadOnlyCollection<DamageAssignment> FindCertain(GameState state, AttackingCreature attack, IReadOnlyList<(GameTarget Target, int Level)> levels, int damage)
        {
            if (levels.Count > 1 || ActionRules.DamagesAsUnblocked(state, attack)) return null;
            var target = levels.Count == 1 ? levels[0].Target : !attack.IsBlocked && ActionRules.CanDamageTarget(state, attack) ? attack.Target : (GameTarget?)null;
            return target == null ? Array.Empty<DamageAssignment>() : new[] { new DamageAssignment(target.Value, damage) };
        }

        private static bool CanAllGetEnough(List<Need> needs, List<Source> sources)
        {
            // What only one attacker can give has to come from it.
            for (var isDone = false; !isDone;)
            {
                isDone = true;
                foreach (var need in needs.Where(n => n.Open > 0))
                {
                    var from = sources.Where(s => s.CanGiveTo(need)).ToList();
                    if (from.Count == 0) return false;
                    if (from.Count > 1) continue;
                    if (from[0].HasDeathtouch && need.CanUseDeathtouch) need.TakeDeathtouch(from[0]);
                    var amount = need.Open;
                    if (amount > from[0].Left) return false;
                    from[0].Left -= amount;
                    need.Given += amount;
                    isDone = false;
                }
            }
            var tries = 0;
            return TryDeathtouch(needs.Where(n => n.Open > 0).OrderByDescending(n => n.Open).ToList(), sources, 0, ref tries);
        }

        /// <summary>Tries which of them get one damage from a source with deathtouch, and whether the others get enough then.</summary>
        private static bool TryDeathtouch(List<Need> needs, List<Source> sources, int index, ref int tries)
        {
            if (++tries > MostTries) return false;
            if (index == needs.Count) return IsThereEnough(needs, sources);
            var need = needs[index];
            foreach (var source in sources.Where(s => need.CanUseDeathtouch && s.HasDeathtouch && s.CanGiveTo(need)).ToList())
            {
                need.TakeDeathtouch(source);
                var works = TryDeathtouch(needs, sources, index + 1, ref tries);
                need.GiveBack(source);
                if (works) return true;
            }
            return TryDeathtouch(needs, sources, index + 1, ref tries);
        }

        private static bool IsThereEnough(List<Need> needs, List<Source> sources)
        {
            var left = sources.Select(s => s.Left).ToArray();
            var given = new int[sources.Count, needs.Count];
            for (var i = 0; i < needs.Count; i++)
            {
                for (var open = needs[i].Open; open > 0;)
                {
                    var amount = Take(i, open, new HashSet<int>());
                    if (amount == 0) return false;
                    open -= amount;
                }
            }
            return true;

            // Takes something from an attacker that has some left, or else from one that gives it to another who can get it from somewhere else.
            int Take(int need, int most, HashSet<int> seen)
            {
                for (var s = 0; s < sources.Count; s++)
                {
                    if (!sources[s].To.Contains(needs[need].Target) || !seen.Add(s)) continue;
                    if (left[s] > 0)
                    {
                        var amount = Math.Min(most, left[s]);
                        left[s] -= amount;
                        given[s, need] += amount;
                        return amount;
                    }
                    for (var other = 0; other < needs.Count; other++)
                    {
                        if (other == need || given[s, other] == 0) continue;
                        var moved = Take(other, Math.Min(most, given[s, other]), seen);
                        if (moved == 0) continue;
                        given[s, other] -= moved;
                        given[s, need] += moved;
                        return moved;
                    }
                }
                return 0;
            }
        }

        /// <summary>How much a target can get so that everything can still become legal, from the least to the most.</summary>
        /// <param name="state">The game.</param>
        /// <param name="attack">Whose damage is being divided.</param>
        /// <param name="parts">What it has given so far.</param>
        /// <param name="target">Who is next.</param>
        /// <param name="later">Who can get something after that.</param>
        /// <param name="left">How much there is for all of them.</param>
        public static List<int> FindAmounts(GameState state, AttackingCreature attack, IReadOnlyCollection<DamageAssignment> parts, GameTarget target, IReadOnlyCollection<GameTarget> later, int left)
        {
            if (later.Count == 0) return new List<int> { left };
            var amounts = left <= ManyAmounts ? Enumerable.Range(0, left + 1) : Enumerable.Range(0, ManyAmounts / 2).Concat(Enumerable.Range(left - ManyAmounts / 2 + 1, ManyAmounts / 2));
            return amounts.Where(n => CanBeLegal(state, attack, parts.Append(new DamageAssignment(target, n)).ToList(), later, left - n)).ToList();
        }

        /// <summary>
        /// The usual division when a blocker is shared: the same as without that, as far as everything can become legal then. Each blocker in turn gets
        /// what it needs, or as close to it as possible, and the last target gets the rest.
        /// </summary>
        public static List<DamageAssignment> DivideAsUsual(GameState state, AttackingCreature attack)
        {
            var left = Math.Max(0, ActionRules.GetCombatDamage(state, state.GetCard(attack.CardId)));
            var shares = ActionRules.GetDamageShares(state, attack.CardId).OrderBy(s => s.Level).ToList();
            var parts = new List<DamageAssignment>();
            for (var i = 0; i < shares.Count; i++)
            {
                var wanted = Math.Min(left, shares[i].Needs);
                var amounts = FindAmounts(state, attack, parts, shares[i].Target, shares.Skip(i + 1).Select(s => s.Target).ToList(), left);
                var amount = amounts.OrderBy(n => Math.Abs(n - wanted)).ThenByDescending(n => n).DefaultIfEmpty(wanted).First();
                if (amount > 0 || shares[i].Level == 0) parts.Add(new DamageAssignment(shares[i].Target, amount));
                left -= amount;
            }
            return parts;
        }
    }
}

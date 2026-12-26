using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    /// <summary>Mana that a player has made and not spent yet. Mana that is the same in everything a player can see is counted together.</summary>
    public readonly struct FloatingMana
    {
        private static readonly string[] Names = { "white", "blue", "black", "red", "green", "colorless" };

        public FloatingMana(ManaType type, int count, string limit = "", bool isKept = false)
        {
            Type = type;
            Count = count;
            Limit = limit;
            IsKept = isKept;
        }

        public ManaType Type { get; }
        public int Count { get; }

        /// <summary>What it can only be spent on, or what it does for a spell, such as "only to cast a creature spell". Empty for ordinary mana.</summary>
        public string Limit { get; }

        /// <param name="mana">What to call it, such as "This mana".</param>
        internal static string DescribeLimit(string mana, string limit) =>
            limit.StartsWith("and then: ", StringComparison.Ordinal) ? $"When {char.ToLowerInvariant(mana[0])}{mana.Substring(1)} is spent: {limit.Substring("and then: ".Length).TrimEnd('.')}."
            : limit.StartsWith("and ", StringComparison.Ordinal) ? $"{Wording.Capitalize(limit.Substring("and ".Length))}." : $"{mana} is {limit}.";

        /// <summary>A sentence about <see cref="Limit"/>, or nothing for ordinary mana.</summary>
        public string DescribeLimit() => Limit.Length == 0 ? "" : DescribeLimit($"The {TypeName} mana with the golden ring", Limit);

        /// <summary>"white" for W, and "colorless" for C.</summary>
        public string TypeName => Names[(int)Type];

        /// <summary>Whether it is still there after this part of the turn. All other mana is lost then (500.5).</summary>
        public bool IsKept { get; }

        /// <summary>Ordinary mana first, in the order of the colors.</summary>
        public static IReadOnlyList<FloatingMana> Find(GameState state, PlayerState player)
        {
            if (player.ManaPool.Total == 0) return Array.Empty<FloatingMana>();
            var keeps = FindKeeping(state, player);
            return player.ManaPool.Units.GroupBy(u => (u.Type, Limit: u.Restriction?.Text ?? "", IsKept: u.IsKept || u.IsForCombat || keeps(u.Type) != null))
                .OrderBy(g => g.Key.Limit.Length > 0).ThenBy(g => g.Key.Type).ThenBy(g => g.Key.Limit, StringComparer.Ordinal).ThenBy(g => g.Key.IsKept)
                .Select(g => new FloatingMana(g.Key.Type, g.Count(), g.Key.Limit, g.Key.IsKept)).ToList();
        }

        /// <summary>What becomes of unspent mana as a step ends: the type that it has then, or null when it is lost.</summary>
        internal static Func<ManaType, ManaType?> FindKeeping(GameState state, PlayerState player)
        {
            var kept = state.FindRules(RuleType.KeepsMana, player).Select(r => r.Ability.Rule).ToList();
            return type => kept.Any(k => k.BecomesMana == null && (k.OnlyFor == null || k.OnlyFor == type)) ? type : kept.FirstOrDefault(k => k.BecomesMana != null)?.BecomesMana;
        }
    }
}

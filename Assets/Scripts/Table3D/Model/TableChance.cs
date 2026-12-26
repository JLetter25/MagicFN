using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Table3D
{
    /// <summary>One coin or die on the table.</summary>
    public readonly struct ChancePiece
    {
        public ChancePiece(int number, bool isIgnored) => (Number, IsIgnored) = (number, isIgnored);

        /// <summary>What the die shows. For a coin, 1 is heads and 0 is tails.</summary>
        public int Number { get; }

        /// <summary>True when a card says that this one does not count.</summary>
        public bool IsIgnored { get; }
    }

    /// <summary>What a flipped coin or rolled dice have shown, for everybody to see.</summary>
    public sealed class TableChance
    {
        /// <param name="sides">How many sides the dice have, or 0 for a coin.</param>
        /// <param name="pieces">What they show.</param>
        /// <param name="results">What the dice that count have become, with what was added. Empty for a coin.</param>
        public TableChance(int sides, IReadOnlyList<ChancePiece> pieces, IReadOnlyList<int> results)
        {
            Sides = sides;
            Pieces = pieces;
            Results = results;
        }

        public int Sides { get; }
        public bool IsCoin => Sides == 0;
        public IReadOnlyList<ChancePiece> Pieces { get; }
        public IReadOnlyList<int> Results { get; }

        /// <summary>Null when nobody has called heads or tails.</summary>
        public bool? CalledHeads { get; internal set; }

        /// <summary>Null when nobody wins or loses by it.</summary>
        public bool? HasWon { get; internal set; }

        /// <summary>True when somebody has changed the result of a roll, and nothing was rolled anew.</summary>
        public bool IsChange { get; internal set; }

        /// <summary>For a coin: whether the one that counts came up heads.</summary>
        public bool IsHeads => IsCoin && Pieces.Any(p => !p.IsIgnored && p.Number == 1);

        /// <summary>In a word or two, for what it was about: "Won", "Tails" or "14".</summary>
        public string Short => HasWon is bool hasWon ? hasWon ? "Won" : "Lost" : IsCoin ? Capital(IsHeads) : string.Join(", ", Results);

        public static string Side(bool isHeads) => isHeads ? "heads" : "tails";
        private static string Capital(bool isHeads) => Wording.Capitalize(Side(isHeads));

        /// <summary>Whether two belong into one line: coins of the same player for the same thing.</summary>
        internal static bool IsAlike(TableEvent a, TableEvent b) => IsAlikeOnTable(a, b) && a.TargetPlayerId == b.TargetPlayerId && a.TargetCard?.CardIds[0] == b.TargetCard?.CardIds[0];

        /// <summary>The same for coins that lie next to each other. There each one can have the name of what it is for.</summary>
        public static bool IsAlikeOnTable(TableEvent a, TableEvent b) => a == b || (a.Chance.IsCoin && b.Chance.IsCoin && a.PlayerId == b.PlayerId && a.Card?.Name == b.Card?.Name &&
            a.Chance.CalledHeads == b.Chance.CalledHeads && a.Chance.HasWon == null == (b.Chance.HasWon == null));

        /// <summary>Which card says so and what it is about, such as "for Impulsive Maneuvers (Grizzly Bears)". Empty when neither is known.</summary>
        public static string DescribeReason(IReadOnlyList<TableEvent> group, Func<int, string> whom)
        {
            var aims = group.Select(e => e.TargetPlayerId is int id ? whom(id) : e.TargetCard?.Name).Distinct().ToList();
            var aim = aims.Count == 1 ? aims[0] : null;
            var card = group[0].Card?.Name;
            return card == null && aim == null ? "" : card == null || aim == null ? $"for {card ?? aim}" : $"for {card} ({aim})";
        }

        /// <summary>What was called, such as "You call heads". Without a call, what is done, such as "Bot 1 rolls 2 dice with 20 sides".</summary>
        /// <param name="group">Events that are alike.</param>
        /// <param name="who">Puts a player before a verb, such as "You flip" and "Bot 1 flips".</param>
        public static string DescribeStart(IReadOnlyList<TableEvent> group, Func<int, string, string> who)
        {
            var (player, one) = (group[0].PlayerId, group[0].Chance);
            if (one.IsChange) return $"{who(player, "change")} the result";
            if (one.CalledHeads is bool call) return $"{who(player, "call")} {Side(call)}";
            if (one.IsCoin) return $"{who(player, "flip")} {(group.Count == 1 ? "a coin" : $"{group.Count} coins")}";
            return $"{who(player, "roll")} {(one.Pieces.Count == 1 ? "a die" : $"{one.Pieces.Count} dice")} with {one.Sides} sides";
        }

        /// <summary>What came of it, such as "Tails. You lose the flip" or "14 + 3 = 17".</summary>
        public static string DescribeResult(IReadOnlyList<TableEvent> group, Func<int, string, string> who)
        {
            var (player, one) = (group[0].PlayerId, group[0].Chance);
            if (!one.IsCoin)
            {
                var kept = one.Pieces.Where(p => !p.IsIgnored).Select(p => p.Number).ToList();
                var more = one.Results.Sum() - kept.Sum();
                var shown = string.Join(" and ", kept);
                return one.IsChange || more == 0 || kept.Count != 1 ? string.Join(" and ", one.Results) : $"{shown} {(more > 0 ? "+" : "-")} {Math.Abs(more)} = {one.Results[0]}";
            }
            var heads = group.Count(e => e.Chance.IsHeads);
            var sides = group.Count == 1 ? Capital(one.IsHeads) : $"{heads} heads, {group.Count - heads} tails";
            if (one.HasWon == null) return sides;
            var won = group.Count(e => e.Chance.HasWon == true);
            return group.Count == 1 ? $"{sides}. {who(player, won == 1 ? "win" : "lose")} the flip" : $"{sides}. {who(player, "win")} {(won == 0 ? "none" : won.ToString())} of them";
        }
    }
}

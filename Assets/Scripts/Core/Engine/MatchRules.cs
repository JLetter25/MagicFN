using System;

namespace Commander.Core.Engine
{
    /// <summary>What a mulligan costs. Every one of them draws seven new cards.</summary>
    public enum MulliganRule
    {
        /// <summary>One card each, but the first is free in a game that begins with more than two players.</summary>
        Official,

        /// <summary>The first is free in every game, and later ones cost one card each.</summary>
        FirstIsFree,

        /// <summary>None of them costs a card.</summary>
        AllAreFree,

        /// <summary>Everybody keeps their first hand.</summary>
        None
    }

    /// <summary>The rules that players may agree on before a game. Without changes they are the official ones.</summary>
    public sealed class MatchRules
    {
        public const int OfficialPoison = 10;
        public const int OfficialCommanderDamage = 21;

        /// <param name="mulligans">What a mulligan costs.</param>
        /// <param name="lethalPoison">How many poison counters make a player lose, or null if none do.</param>
        /// <param name="lethalCommanderDamage">How much combat damage by one commander makes a player lose, or null if none does.</param>
        public MatchRules(MulliganRule mulligans = MulliganRule.Official, int? lethalPoison = OfficialPoison, int? lethalCommanderDamage = OfficialCommanderDamage)
        {
            if (lethalPoison < 1) throw new ArgumentOutOfRangeException(nameof(lethalPoison));
            if (lethalCommanderDamage < 1) throw new ArgumentOutOfRangeException(nameof(lethalCommanderDamage));
            Mulligans = mulligans;
            LethalPoison = lethalPoison;
            LethalCommanderDamage = lethalCommanderDamage;
        }

        public MulliganRule Mulligans { get; }

        /// <summary>Null when nobody loses to poison. Players still get the counters, because cards look at them.</summary>
        public int? LethalPoison { get; }

        /// <summary>Null when nobody loses to commander damage. It is still counted.</summary>
        public int? LethalCommanderDamage { get; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>What a cost takes besides mana. A permanent cannot do both: be sacrificed for the cost, and be sacrificed for its mana.</summary>
    internal sealed class RestOfCost
    {
        public int Life { get; set; }

        /// <summary>Mana that costs energy, as from Aether Hub, can only use what is left of it.</summary>
        public int Energy { get; set; }

        /// <summary>For what the player still has to choose. Nothing is chosen here, it only has to be possible.</summary>
        public List<PermanentNeed> Needs { get; } = new List<PermanentNeed>();

        /// <summary>The permanents that are chosen already and leave the battlefield for the cost, so they may as well be tapped for mana before that.</summary>
        public HashSet<CardInstance> Leaving { get; } = new HashSet<CardInstance>();

        /// <summary>Adds what several parts of a cost need, such as "sacrifice a Swamp and a Forest". One permanent can only be one of them.</summary>
        /// <param name="parts">What fits for each part, and for how many permanents it is enough if they are all that is left.</param>
        /// <param name="isTapped">Whether the permanents are tapped for it. Otherwise it is enough that they are still there.</param>
        public void Add(IReadOnlyList<(IReadOnlyList<CardInstance> Cards, int Spare)> parts, bool isTapped)
        {
            // It is possible if there are enough for all the parts together, for some of them, and for each one.
            for (var chosen = 1; chosen < 1 << Math.Min(parts.Count, MostParts); chosen++)
            {
                var some = parts.Where((_, i) => (chosen >> i & 1) != 0).ToList();
                var cards = new HashSet<CardInstance>(some.SelectMany(p => p.Cards));
                Needs.Add(new PermanentNeed(cards, Math.Max(0, cards.Count - some.Sum(p => p.Cards.Count - p.Spare)), isTapped));
            }
        }

        private const int MostParts = 6;
    }

    /// <summary>Some permanents, of which a cost needs a few. The others can be given up for mana.</summary>
    internal sealed class PermanentNeed
    {
        private readonly HashSet<CardInstance> _cards;
        private readonly bool _isTapped;

        public PermanentNeed(HashSet<CardInstance> cards, int spare, bool isTapped)
        {
            _cards = cards;
            Spare = spare;
            _isTapped = isTapped;
        }

        /// <summary>How many of them can be used for mana.</summary>
        public int Spare { get; }

        /// <summary>How many of them cannot be used for the cost any more after that.</summary>
        public int CountTaken(CardUse use) => ((_isTapped ? use.TakesCard : use.Leaves) && _cards.Contains(use.Card) ? 1 : 0) + (_isTapped && use.TakesBy && _cards.Contains(use.By) ? 1 : 0);
    }
}

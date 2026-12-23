using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    public enum CoverageLevel
    {
        /// <summary>The engine carries out every line of the card.</summary>
        Full,
        /// <summary>Some lines work and others do nothing.</summary>
        Partial,
        /// <summary>The card can be played, but none of its rules text does anything.</summary>
        Unimplemented
    }

    /// <summary>How much of one card the engine carries out.</summary>
    public sealed class CardCoverage
    {
        internal CardCoverage(CardDefinition card, int quantity)
        {
            Name = card.Name;
            Quantity = quantity;
            var faces = Enumerable.Range(0, System.Math.Max(1, card.CardFaces.Length)).Select(i => CardCharacteristics.Of(card, i).Behavior).ToList();
            IsRegistered = faces.All(f => f.IsRegistered);
            ImplementedLines = faces.SelectMany(f => f.ImplementedLines).ToList();
            UnimplementedLines = faces.SelectMany(f => f.UnimplementedLines).ToList();
            Level = UnimplementedLines.Count == 0 ? CoverageLevel.Full
                : ImplementedLines.Count == 0 ? CoverageLevel.Unimplemented : CoverageLevel.Partial;
        }

        public string Name { get; }

        /// <summary>Copies in the deck.</summary>
        public int Quantity { get; }
        public CoverageLevel Level { get; }

        /// <summary>True when somebody has written the card down in <see cref="CardRegistry"/>.</summary>
        public bool IsRegistered { get; }
        public IReadOnlyList<string> ImplementedLines { get; }

        /// <summary>The exact lines that do nothing in the game. Notes in brackets are about the card as a whole.</summary>
        public IReadOnlyList<string> UnimplementedLines { get; }
    }

    /// <summary>
    /// Says honestly which cards of a deck work. A card only counts as Full when every line of its rules text was
    /// understood, so nothing is claimed to work that the engine leaves out.
    /// </summary>
    public sealed class DeckCoverageReport
    {
        private DeckCoverageReport(string deckName, IEnumerable<CardCoverage> cards, IEnumerable<string> unknownCards)
        {
            DeckName = deckName;
            Cards = cards.ToList();
            UnknownCards = unknownCards.ToList();
        }

        public string DeckName { get; }
        public IReadOnlyList<CardCoverage> Cards { get; }

        /// <summary>Cards without data, for example because the lookup failed. They are not part of any count.</summary>
        public IReadOnlyList<string> UnknownCards { get; }
        public int Total => Cards.Sum(c => c.Quantity);
        public int Full => Count(CoverageLevel.Full);
        public int Partial => Count(CoverageLevel.Partial);
        public int Unimplemented => Count(CoverageLevel.Unimplemented);

        public string Summary => $"{Full}/{Total} Full, {Partial} Partial, {Unimplemented} Unimplemented" +
                                 (UnknownCards.Count == 0 ? "" : $", {UnknownCards.Count} without card data");

        /// <summary>Copies of cards at this level.</summary>
        public int Count(CoverageLevel level) => Cards.Where(c => c.Level == level).Sum(c => c.Quantity);

        /// <param name="deck">Commanders and mainboard count, other boards do not.</param>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>, as the Scryfall client returns it.</param>
        public static DeckCoverageReport Create(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            var entries = deck.Commanders.Concat(deck.Mainboard).Where(e => e.Quantity > 0).ToList();
            return new DeckCoverageReport(deck.Name,
                entries.Where(e => cards.ContainsKey(e.LookupKey)).Select(e => new CardCoverage(cards[e.LookupKey], e.Quantity)),
                entries.Where(e => !cards.ContainsKey(e.LookupKey)).Select(e => e.Name));
        }

        /// <summary>For decks without an import, such as the mock decks.</summary>
        public static DeckCoverageReport Create(string deckName, IEnumerable<CardDefinition> cards) =>
            new DeckCoverageReport(deckName, cards.GroupBy(c => c.Name).Select(g => new CardCoverage(g.First(), g.Count())), Enumerable.Empty<string>());

        /// <summary>The summary, and below it every card that does not fully work with the lines that are missing.</summary>
        public string ToText()
        {
            var lines = new List<string> { $"{DeckName}: {Summary}" };
            foreach (var level in new[] { CoverageLevel.Unimplemented, CoverageLevel.Partial })
            {
                foreach (var card in Cards.Where(c => c.Level == level).OrderBy(c => c.Name))
                {
                    lines.Add($"{level}: {(card.Quantity > 1 ? card.Quantity + " " : "")}{card.Name}");
                    lines.AddRange(card.UnimplementedLines.Select(l => "    - " + l.Replace("\n", " ")));
                }
            }
            if (UnknownCards.Count > 0) lines.Add("No card data: " + string.Join(", ", UnknownCards));
            return string.Join("\n", lines);
        }
    }
}

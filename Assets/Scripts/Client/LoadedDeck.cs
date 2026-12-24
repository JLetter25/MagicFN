using System.Collections.Generic;
using Commander.Core.Models;

namespace Commander.Client
{
    /// <summary>An imported deck together with the card data that was looked up for it.</summary>
    internal sealed class LoadedDeck
    {
        public LoadedDeck(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            Deck = deck;
            Cards = cards;
        }

        public DeckList Deck { get; }
        public IReadOnlyDictionary<string, CardDefinition> Cards { get; }

        public void Deconstruct(out DeckList deck, out IReadOnlyDictionary<string, CardDefinition> cards) => (deck, cards) = (Deck, Cards);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>A player's name and deck at the start of a game.</summary>
    public sealed class PlayerSeat
    {
        public PlayerSeat(string name, IEnumerable<CardDefinition> commanders, IEnumerable<CardDefinition> library)
        {
            Name = name;
            Commanders = commanders.ToList();
            Library = library.ToList();
        }

        public string Name { get; }
        public IReadOnlyList<CardDefinition> Commanders { get; }

        /// <summary>One entry per copy. The order does not matter, because the engine shuffles.</summary>
        public IReadOnlyList<CardDefinition> Library { get; }

        /// <summary>Builds a seat from an imported deck. Cards that could not be looked up are left out.</summary>
        public static PlayerSeat FromDeck(string name, DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            IEnumerable<CardDefinition> Expand(IEnumerable<CardEntry> entries) => entries
                .Where(e => cards.ContainsKey(e.LookupKey))
                .SelectMany(e => Enumerable.Repeat(cards[e.LookupKey], Math.Max(0, e.Quantity)));

            return new PlayerSeat(name, Expand(deck.Commanders), Expand(deck.Mainboard));
        }
    }

    public sealed class GameOptions
    {
        /// <summary>Who takes the first turn. Null picks a random player, which depends only on the seed.</summary>
        public int? StartingPlayerId { get; set; }

        /// <summary>
        /// Whether a player's first mulligan does not cost a card. Null follows the rules, where it is free in a game
        /// that begins with more than two players.
        /// </summary>
        public bool? HasFreeFirstMulligan { get; set; }

        /// <summary>
        /// Divides combat damage among several blockers without asking: lethal damage to each in turn, and the
        /// rest to the last one or, with trample, to whatever is attacked.
        /// </summary>
        public bool AutoAssignDamage { get; set; }

        /// <summary>When to give up on a game that seems to go on forever.</summary>
        public GameLimits Limits { get; set; } = new GameLimits();
    }
}

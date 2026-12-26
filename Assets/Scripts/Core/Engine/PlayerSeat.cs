using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>A player's name and deck at the start of a game.</summary>
    public sealed class PlayerSeat
    {
        public PlayerSeat(string name, IEnumerable<CardDefinition> commanders, IEnumerable<CardDefinition> library, CardDefinition companion = null)
        {
            Companion = companion;
            Name = name;
            Commanders = commanders.ToList();
            Library = library.ToList();
        }

        public string Name { get; }
        public IReadOnlyList<CardDefinition> Commanders { get; }

        /// <summary>One entry per copy. The order does not matter, because the engine shuffles.</summary>
        public IReadOnlyList<CardDefinition> Library { get; }

        /// <summary>Waits outside the game, if the deck keeps to what it asks for. Null for none.</summary>
        public CardDefinition Companion { get; }

        /// <summary>Builds a seat from an imported deck. Cards that could not be looked up are left out.</summary>
        public static PlayerSeat FromDeck(string name, DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            IEnumerable<CardDefinition> Expand(IEnumerable<CardEntry> entries) => entries
                .Where(e => cards.ContainsKey(e.LookupKey))
                .SelectMany(e => Enumerable.Repeat(cards[e.LookupKey], Math.Max(0, e.Quantity)));

            return new PlayerSeat(name, Expand(deck.Commanders), Expand(deck.Mainboard),
                deck.Companion != null && cards.TryGetValue(deck.Companion.LookupKey, out var companion) ? companion : null);
        }
    }

    public sealed class GameOptions
    {
        /// <summary>Who takes the first turn. Null picks a random player, which depends only on the seed.</summary>
        public int? StartingPlayerId { get; set; }

        /// <summary>The official rules, unless the players agree on something else.</summary>
        public MatchRules Rules { get; set; } = new MatchRules();

        /// <summary>Gives tokens their pictures. Without it they have none, which changes nothing else.</summary>
        public TokenPictures TokenPictures { get; set; }

        /// <summary>
        /// Divides combat damage among several blockers without asking: lethal damage to each in turn, and the
        /// rest to the last one or, with trample, to whatever is attacked.
        /// </summary>
        public bool AutoAssignDamage { get; set; }

        /// <summary>When to give up on a game that seems to go on forever.</summary>
        public GameLimits Limits { get; set; } = new GameLimits();

        /// <summary>
        /// For games of people: a mistake in this program ends only the spell or ability it happened in, and not the game.
        /// Tests leave it off, because they have to find such mistakes.
        /// </summary>
        public bool SkipsFaults { get; set; }

        /// <summary>
        /// For tests: cards that move and permanents that are destroyed always wait, as if somebody had to decide about them. That shows
        /// effects that look at them too early. Otherwise the game is the same.
        /// </summary>
        public bool HoldsMoves { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Commander.Core.Models;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>One player before the game, as a guest sees it.</summary>
    public sealed class LobbyPlayer
    {
        public LobbyPlayer(string name, string deckName, bool isBot, bool isYou, string bracket = null, string problem = null)
        {
            Name = name;
            DeckName = deckName;
            IsBot = isBot;
            IsYou = isYou;
            Bracket = bracket;
            Problem = problem;
        }

        public string Name { get; }

        /// <summary>Null until a deck has been chosen.</summary>
        public string DeckName { get; }
        public bool IsBot { get; }
        public bool IsYou { get; }

        /// <summary>What to call the bracket of the deck, or null without a deck. See <see cref="BracketReport.Label"/>.</summary>
        public string Bracket { get; }

        /// <summary>Why the deck may not be played in this match, or null when it may.</summary>
        public string Problem { get; }
    }

    /// <summary>What a guest knows while the host prepares a game.</summary>
    public sealed class Lobby
    {
        public Lobby(IReadOnlyList<LobbyPlayer> players, IReadOnlyList<MatchFact> rules)
        {
            Players = players;
            Rules = rules;
        }

        /// <summary>The first one is the host.</summary>
        public IReadOnlyList<LobbyPlayer> Players { get; }

        /// <summary>What the host has set for the match.</summary>
        public IReadOnlyList<MatchFact> Rules { get; }

        internal void Write(MessageWriter writer)
        {
            writer.WriteList(Players, p =>
            {
                writer.Write(p.Name);
                writer.Write(p.DeckName ?? "");
                writer.Write(p.IsBot);
                writer.Write(p.IsYou);
                writer.Write(p.Bracket ?? "");
                writer.Write(p.Problem ?? "");
            });
            writer.WriteList(Rules, r =>
            {
                writer.Write(r.Name);
                writer.Write(r.Value);
                writer.Write(r.IsChanged);
            });
        }

        internal static Lobby Read(MessageReader reader) => new Lobby(reader.ReadList(() =>
        {
            var name = reader.ReadString();
            var deck = reader.ReadString();
            return new LobbyPlayer(name, deck.Length == 0 ? null : deck, reader.ReadBoolean(), reader.ReadBoolean(), ReadOptionalText(reader), ReadOptionalText(reader));
        }), reader.ReadList(() => new MatchFact(reader.ReadString(), reader.ReadString(), reader.ReadBoolean())));

        private static string ReadOptionalText(MessageReader reader)
        {
            var text = reader.ReadString();
            return text.Length == 0 ? null : text;
        }
    }

    /// <summary>Texts and decks that come from other people.</summary>
    internal static class Visitors
    {
        public const int LongestName = 20;
        private const int LongestText = 200;
        private const int MostCards = 1000;

        /// <summary>A name that cannot break the interface: one line, not too long, and without the signs that Unity takes for markup.</summary>
        public static string CleanName(string name, string fallback)
        {
            var clean = Clean(name, LongestName);
            return clean.Length == 0 ? fallback : clean;
        }

        private static string Clean(string text, int longest)
        {
            var clean = new StringBuilder();
            foreach (var sign in text ?? "") if (!char.IsControl(sign) && !char.IsSurrogate(sign) && sign != '<' && sign != '>') clean.Append(sign);
            var result = clean.ToString().Trim();
            return result.Length <= longest ? result : result.Substring(0, longest).Trim();
        }

        /// <summary>Two players with the same name could not be told apart.</summary>
        public static string MakeUnique(string name, IEnumerable<string> taken)
        {
            var others = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
            var unique = name;
            for (var number = 2; others.Contains(unique); number++) unique = $"{name} {number}";
            return unique;
        }

        /// <summary>Only which cards are in the deck. The host looks up what they do, so nobody can bring cards of their own making.</summary>
        public static void WriteDeck(MessageWriter writer, DeckList deck)
        {
            writer.Write(deck.Name);
            writer.Write(deck.SourceId);
            writer.WriteOptional(deck.StatedBracket);
            foreach (var entries in new[] { deck.Commanders, deck.Mainboard, deck.AllEntries.Skip(deck.Commanders.Count + deck.Mainboard.Count).ToList() })
            {
                writer.WriteList(entries, e =>
                {
                    writer.Write(e.Name);
                    writer.Write(e.Quantity);
                    writer.Write(e.SetCode);
                    writer.Write(e.CollectorNumber);
                });
            }
        }

        public static DeckList ReadDeck(MessageReader reader)
        {
            var deck = new DeckList { Name = Clean(reader.ReadString(), 60), SourceId = Clean(reader.ReadString(), LongestText), StatedBracket = reader.ReadOptional() };
            if (deck.StatedBracket < CommanderBrackets.Lowest || deck.StatedBracket > CommanderBrackets.Highest) deck.StatedBracket = null;
            var companions = new List<CardEntry>();
            foreach (var entries in new[] { deck.Commanders, deck.Mainboard, companions })
            {
                entries.AddRange(reader.ReadList(() => new CardEntry
                {
                    Name = Clean(reader.ReadString(), LongestText), Quantity = reader.ReadInt32(),
                    SetCode = Clean(reader.ReadString(), 20), CollectorNumber = Clean(reader.ReadString(), 20)
                }));
            }
            deck.Companion = companions.FirstOrDefault();
            if (deck.Name.Length == 0) deck.Name = "Deck";
            var isPossible = deck.AllEntries.All(e => e.Quantity > 0 && e.Quantity <= MostCards) && deck.AllEntries.Sum(e => (long)e.Quantity) <= MostCards;
            return isPossible ? deck : throw new FormatException("That is not a deck.");
        }
    }
}

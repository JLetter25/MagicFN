using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Four small decks for trying out the rules without a connection. They hold simple cards that all work
    /// completely. They ignore the singleton rule on purpose: repeated legends make the legend rule come up.
    /// </summary>
    public static class MockDecks
    {
        private const int DeckSize = 100;
        private const int BasicLands = 40;

        /// <summary>One seat per player, for 2 to 4 players. The fourth deck has two partner commanders.</summary>
        public static IReadOnlyList<PlayerSeat> CreateSeats(int count) =>
            Enumerable.Range(0, count).Select(i => CreateSeat(i, "Player " + (i + 1))).ToList();

        public static PlayerSeat CreateSeat(int deckIndex, string playerName)
        {
            switch (deckIndex % 4)
            {
                case 0:
                    return Build(playerName, "GW", Commander("Jasmine Boreal", "{3}{G}{W}", "Human", 4, 5, "GW"));
                case 1:
                    return Build(playerName, "WU", Commander("Tobias Andrion", "{3}{W}{U}", "Human Advisor", 4, 4, "WU"));
                case 2:
                    return Build(playerName, "BR", Commander("Barktooth Warbeard", "{4}{B}{R}{R}", "Human Warrior", 6, 5, "BR"));
                default:
                    return Build(playerName, "UR",
                        Commander("Mock Partner of Embers", "{2}{R}", "Elemental", 3, 2, "R", "Partner"),
                        Commander("Mock Partner of Tides", "{2}{U}", "Elemental", 2, 3, "U", "Partner"));
            }
        }

        public static CardDefinition BasicLand(char color)
        {
            var type = new Dictionary<char, string>
            {
                ['W'] = "Plains", ['U'] = "Island", ['B'] = "Swamp", ['R'] = "Mountain", ['G'] = "Forest"
            }[color];
            return Card(type, "", "Basic Land — " + type, $"({{T}}: Add {{{color}}}.)");
        }

        public static CardDefinition Creature(string name, string cost, string subtypes, int power, int toughness, string text = "") =>
            Card(name, cost, "Creature — " + subtypes, text, power, toughness);

        public static CardDefinition Commander(string name, string cost, string subtypes, int power, int toughness,
            string colorIdentity, string text = "")
        {
            var card = Card(name, cost, "Legendary Creature — " + subtypes, text, power, toughness);
            card.ColorIdentity = colorIdentity.Select(c => c.ToString()).ToArray();
            return card;
        }

        public static CardDefinition Card(string name, string cost, string typeLine, string text = "",
            int? power = null, int? toughness = null, int? loyalty = null) => new CardDefinition
        {
            Id = "mock:" + name,
            OracleId = "mock:" + name,
            Name = name,
            Layout = "normal",
            ManaCost = cost,
            TypeLine = typeLine,
            OracleText = text,
            Power = power?.ToString(),
            Toughness = toughness?.ToString(),
            Loyalty = loyalty?.ToString()
        };

        private static PlayerSeat Build(string playerName, string colors, params CardDefinition[] commanders)
        {
            var spells = colors.SelectMany(SpellsOf).Concat(new[]
            {
                Card("Sol Ring", "{1}", "Artifact", "{T}: Add {C}{C}."),
                Card("Arcane Signet", "{2}", "Artifact", "{T}: Add one mana of any color in your commander's color identity."),
                Card("Darksteel Myr", "{3}", "Artifact Creature — Myr", "Indestructible", 0, 1),
                Card("Ornithopter", "{0}", "Artifact Creature — Thopter", "Flying", 0, 2)
            }).ToList();

            var lands = Enumerable.Range(0, BasicLands).Select(i => BasicLand(colors[i % colors.Length]));
            var others = Enumerable.Range(0, DeckSize - BasicLands - commanders.Length).Select(i => spells[i % spells.Count]);
            return new PlayerSeat(playerName, commanders, lands.Concat(others));
        }

        private static IEnumerable<CardDefinition> SpellsOf(char color)
        {
            switch (color)
            {
                case 'W':
                    return new[]
                    {
                        Card("Isamaru, Hound of Konda", "{W}", "Legendary Creature — Dog", "", 2, 2),
                        Creature("Glory Seeker", "{1}{W}", "Human Soldier", 2, 2),
                        Creature("Serra Angel", "{3}{W}{W}", "Angel", 4, 4, "Flying, vigilance"),
                        Card("Raise the Alarm", "{1}{W}", "Instant", "Create two 1/1 white Soldier creature tokens.")
                    };
                case 'U':
                    return new[]
                    {
                        Creature("Coral Merfolk", "{1}{U}", "Merfolk", 2, 1),
                        Creature("Wind Drake", "{2}{U}", "Drake", 2, 2, "Flying"),
                        Creature("Air Elemental", "{3}{U}{U}", "Elemental", 4, 4, "Flying"),
                        Card("Divination", "{2}{U}", "Sorcery", "Draw two cards.")
                    };
                case 'B':
                    return new[]
                    {
                        Creature("Walking Corpse", "{1}{B}", "Zombie", 2, 2),
                        Creature("Scathe Zombies", "{2}{B}", "Zombie", 2, 2),
                        Creature("Bog Imp", "{1}{B}", "Imp", 1, 1, "Flying"),
                        Card("Sign in Blood", "{B}{B}", "Sorcery", "Target player draws two cards and loses 2 life.")
                    };
                case 'R':
                    return new[]
                    {
                        Creature("Raging Goblin", "{R}", "Goblin Berserker", 1, 1, "Haste"),
                        Creature("Boggart Brute", "{2}{R}", "Goblin Warrior", 3, 2, "Menace"),
                        Creature("Hill Giant", "{3}{R}", "Giant", 3, 3),
                        Card("Lightning Bolt", "{R}", "Instant", "Lightning Bolt deals 3 damage to any target.")
                    };
                case 'G':
                    return new[]
                    {
                        Creature("Llanowar Elves", "{G}", "Elf Druid", 1, 1, "{T}: Add {G}."),
                        Creature("Grizzly Bears", "{1}{G}", "Bear", 2, 2),
                        Creature("Centaur Courser", "{2}{G}", "Centaur Warrior", 3, 3),
                        Creature("Giant Spider", "{3}{G}", "Spider", 2, 4, "Reach")
                    };
                default:
                    throw new ArgumentOutOfRangeException(nameof(color));
            }
        }
    }
}

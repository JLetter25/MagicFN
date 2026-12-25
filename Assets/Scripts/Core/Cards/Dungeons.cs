using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    /// <summary>One room of a dungeon, and the numbers of the rooms that its arrows lead to.</summary>
    public sealed class DungeonRoom
    {
        public DungeonRoom(string name, string text, params int[] next)
        {
            Name = name;
            Text = text;
            Next = next;
        }

        public string Name { get; }
        public string Text { get; }
        public IReadOnlyList<int> Next { get; }
    }

    /// <summary>
    /// The dungeons that players venture into (rules 309 and 701.49), and the initiative (rule 727). A dungeon lies in the command
    /// zone of its player like an emblem. The number of the room is its <see cref="CardInstance.ClassLevel"/>, from 1.
    /// </summary>
    public static class Dungeons
    {
        public const string Undercity = "Undercity";
        public const string TypeLine = "Dungeon";

        private static readonly Dictionary<string, DungeonRoom[]> All = new Dictionary<string, DungeonRoom[]>
        {
            ["Lost Mine of Phandelver"] = new[]
            {
                new DungeonRoom("Cave Entrance", "Scry 1.", 2, 3),
                new DungeonRoom("Goblin Lair", "Create a 1/1 red Goblin creature token.", 4, 5),
                new DungeonRoom("Mine Tunnels", "Create a Treasure token.", 5, 6),
                new DungeonRoom("Storeroom", "Put a +1/+1 counter on target creature.", 7),
                new DungeonRoom("Dark Pool", "Each opponent loses 1 life and you gain 1 life.", 7),
                new DungeonRoom("Fungi Cavern", "Target creature gets -4/-0 until your next turn.", 7),
                new DungeonRoom("Temple of Dumathoin", "Draw a card.")
            },
            ["Dungeon of the Mad Mage"] = new[]
            {
                new DungeonRoom("Yawning Portal", "You gain 1 life.", 2),
                new DungeonRoom("Dungeon Level", "Scry 1.", 3, 4),
                new DungeonRoom("Goblin Bazaar", "Create a Treasure token.", 5),
                new DungeonRoom("Twisted Caverns", "Target creature can't attack until your next turn.", 5),
                new DungeonRoom("Lost Level", "Scry 2.", 6, 7),
                new DungeonRoom("Runestone Caverns", "Exile the top two cards of your library. You may play them.", 8),
                new DungeonRoom("Muiral's Graveyard", "Create two 1/1 black Skeleton creature tokens.", 8),
                new DungeonRoom("Deep Mines", "Scry 3.", 9),
                new DungeonRoom("Mad Wizard's Lair", "Draw three cards and reveal them. You may cast one of them without paying its mana cost.")
            },
            ["Tomb of Annihilation"] = new[]
            {
                new DungeonRoom("Trapped Entry", "Each player loses 1 life.", 2, 4),
                new DungeonRoom("Veils of Fear", "Each player loses 2 life unless they discard a card.", 3),
                new DungeonRoom("Sandfall Cell", "Each player loses 2 life unless they sacrifice a creature, artifact, or land of their choice.", 5),
                new DungeonRoom("Oubliette", "Discard a card and sacrifice a creature, an artifact, and a land.", 5),
                new DungeonRoom("Cradle of the Death God", "Create The Atropal, a legendary 4/4 black God Horror creature token with deathtouch.")
            },
            [Undercity] = new[]
            {
                new DungeonRoom("Secret Entrance", "Search your library for a basic land card, reveal it, put it into your hand, then shuffle.", 2, 3),
                new DungeonRoom("Forge", "Put two +1/+1 counters on target creature.", 4, 5),
                new DungeonRoom("Lost Well", "Scry 2.", 5, 6),
                new DungeonRoom("Trap!", "Target player loses 5 life.", 7),
                new DungeonRoom("Arena", "Goad target creature.", 7, 8),
                new DungeonRoom("Stash", "Create a Treasure token.", 8),
                new DungeonRoom("Archives", "Draw a card.", 9),
                new DungeonRoom("Catacombs", "Create a 4/1 black Skeleton creature token with menace.", 9),
                new DungeonRoom("Throne of the Dead Three", "Reveal the top ten cards of your library. Put a creature card from among them onto the battlefield with three +1/+1 counters on it. It gains hexproof until your next turn. Then shuffle.")
            }
        };

        /// <summary>The ones that "venture into the dungeon" can enter. Undercity needs the initiative.</summary>
        public static IEnumerable<string> Common => All.Keys.Where(n => n != Undercity);
        public static IEnumerable<string> Names => All.Keys;

        public static IReadOnlyList<DungeonRoom> GetRooms(string name) => All[name];

        public static bool IsDungeon(CardInstance card) => card.IsEmblem && card.Definition.Layout == Designations.Layout && All.ContainsKey(card.Definition.Name);

        /// <summary>The dungeon that a player is in, or null.</summary>
        public static CardInstance Find(PlayerState player) => player.CommandZone.FirstOrDefault(IsDungeon);

        /// <summary>The room that a player is in, or null.</summary>
        public static DungeonRoom FindRoom(PlayerState player) => Find(player) is CardInstance dungeon ? All[dungeon.Definition.Name][dungeon.ClassLevel - 1] : null;

        /// <summary>The text of a dungeon, or null for anything else.</summary>
        public static string FindText(string name) => !All.TryGetValue(name, out var rooms) ? null
            : string.Join("\n", rooms.Select(r => $"{r.Name} — {r.Text}" + (r.Next.Count == 0 ? "" : $" (Leads to: {string.Join(", ", r.Next.Select(n => rooms[n - 1].Name))})")));

        /// <summary>"When you move your venture marker into this room, ..." for each of the rooms.</summary>
        internal static CardBehavior FindBehavior(string name)
        {
            if (!All.TryGetValue(name, out var rooms)) return null;
            var behavior = new CardBehavior();
            for (var i = 0; i < rooms.Length; i++)
            {
                var number = i + 1;
                var read = OracleParser.Parse(name, "", TypeLine, "When ~ enters, " + char.ToLowerInvariant(rooms[i].Text[0]) + rooms[i].Text.Substring(1));
                if (read.Triggers.Count != 1) throw new InvalidOperationException($"The room {rooms[i].Name} is not understood.");
                behavior.Triggers.Add(new TriggeredAbility($"{rooms[i].Name} — {rooms[i].Text}", new TriggerCondition(TriggerType.EntersRoom, TriggerSubject.Source)
                {
                    Fits = (e, _) => e.Amount == number
                }, read.Triggers[0].Modes.ToArray()));
            }
            return behavior;
        }
    }
}

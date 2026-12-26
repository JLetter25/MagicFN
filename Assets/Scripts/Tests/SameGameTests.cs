using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// The same people make the same choices with the ready-made decks, once at tables on one computer and then over the
    /// network, where one is the host and the others are guests. It has to be the same game every time, to the last line of the log.
    /// </summary>
    public sealed class SameGameTests
    {
        private const float Frame = 0.1f;

        /// <summary>
        /// Plays by what the table shows. The choices depend only on how many there were before, not on time, so a slow
        /// connection changes nothing.
        /// </summary>
        private sealed class Person
        {
            private readonly int _seed;
            private int _count;

            public Person(int seed) => _seed = seed;

            private int Next(int count)
            {
                // The same on every computer and in every version of .NET, unlike string.GetHashCode.
                var number = unchecked((uint)(_seed * 7919 + ++_count) * 2654435761u);
                return (int)((number >> 8) % (uint)count);
            }

            public void Act(Table table)
            {
                if (!table.IsWaitingForYou && !table.IsResponding) return;
                if (table.Picks != null)
                {
                    Fight(table);
                    return;
                }
                var cards = TableClicker.AllCards(table.GetView()).ToList();
                var actions = table.GetActions().Concat(cards.SelectMany(table.GetActions))
                    .OrderBy(a => a.Text, StringComparer.Ordinal).ThenBy(a => a.CardId).ToList(); // Everybody has their own order of the players.
                if (actions.Any(a => !a.IsQuiet)) actions.RemoveAll(a => a.IsQuiet);
                var button = table.MainButton;
                if (actions.Count == 0 && button == null) return;
                if (actions.Count > 0 && (button == null || Next(4) > 0)) table.Submit(actions[Next(actions.Count)]);
                else button.Press();
            }

            private void Fight(Table table)
            {
                if (table.MainButton == null) return; // Already sent.
                table.Picks.StartOver();
                if (table.YourDecision == DecisionType.DeclareAttackers && Next(4) > 0)
                {
                    foreach (var card in TableClicker.AllCards(table.GetView()).Where(table.CanPick).OrderBy(c => c.CardIds[0]).ToList())
                    {
                        if (Next(2) == 0) continue;
                        table.Pick(card);
                        while (table.Picks.Undecided.Count > 0) table.Picks.Choose(table.Picks.Options[0]);
                    }
                }
                table.MainButton?.Press();
            }
        }

        private static TablePace Pace => new TablePace { Response = 30, BotAction = 0.1f, Look = 0.1f, LookAtOwn = 0.1f, Part = 0.1f };

        private static IReadOnlyList<DeckList> Decks => PracticeDecks.CreateAll();

        /// <summary>What everybody can see at the end, and the whole log.</summary>
        private static List<string> Describe(GameState state, IReadOnlyList<string> log) => log
            .Concat(state.Players.Select(p => $"{p.Name}: {p.Life} life, {p.Hand.Count} in hand, {p.Library.Count} in the library, graveyard {string.Join(", ", p.Graveyard.Select(c => c.Name))}, " +
                                             $"battlefield {string.Join(", ", p.Battlefield.Select(c => $"{c.Name} {c.Power}/{c.Toughness}{(c.IsTapped ? " tapped" : "")}"))}")).ToList();

        private static GameSetup CreateSetup(int people, int seed)
        {
            var setup = new GameSetup { YourName = "Hannah" };
            setup.Choose(Decks[seed % Decks.Count], PracticeCards.Find(Decks[seed % Decks.Count]));
            setup.SetPlayerCount(people + 1);
            setup.Match.ResponseSeconds = (int)Pace.Response;
            return setup;
        }

        private static DeckList DeckOf(int guest, int seed) => Decks[(seed + guest + 1) % Decks.Count];

        private static IReadOnlyDictionary<string, CardDefinition> BotCards => Decks.SelectMany(PracticeCards.Find).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First().Value);

        private static List<string> PlayOnOneComputer(int people, int seed, int turns)
        {
            var setup = CreateSetup(people, seed);
            for (var i = 0; i < people - 1; i++)
            {
                var guest = new GameSetup.Guest("Guest " + (i + 1));
                setup.AddGuest(guest);
                guest.Choose(DeckOf(i, seed), PracticeCards.Find(DeckOf(i, seed)));
            }
            setup.SetPlayerCount(people + 1);
            var tables = TableGame.CreateShared(seed, setup.CreateSeats(BotCards), Enumerable.Range(0, people).ToDictionary(i => i, _ => Pace), new GameOptions { Rules = setup.Match.CreateRules() });
            var persons = Enumerable.Range(0, people).Select(i => new Person(seed + i)).ToList();
            var state = tables[0].State;
            for (var i = 0; i < 200000 && !state.IsGameOver && state.TurnNumber <= turns; i++)
            {
                for (var person = 0; person < people && state.TurnNumber <= turns; person++) persons[person].Act(tables[person]);
                foreach (var table in tables.Values) table.Tick(Frame);
            }
            return Describe(state, tables[0].Log);
        }

        private static List<string> PlayOnline(int people, int seed, int turns, double delay)
        {
            var network = new TestNetwork();
            var setup = CreateSetup(people, seed);
            using (var host = new HostSession(network.HostAsync(default).Result, setup, "1.0", (deck, _) => Task.FromResult(PracticeCards.Find(deck))))
            {
                var guests = Enumerable.Range(0, people - 1).Select(i => new GuestSession(c => network.JoinAsync("TEST", c), "Guest " + (i + 1), GuestSession.CreateKey(), "1.0")).ToList();
                void Pass(float seconds)
                {
                    for (var time = 0f; time < seconds; time += Frame)
                    {
                        network.Pass(Frame);
                        host.Tick(Frame, Frame);
                        foreach (var guest in guests) guest.Tick(Frame);
                    }
                }
                Pass(1);
                for (var i = 0; i < guests.Count; i++) guests[i].ChooseDeck(DeckOf(i, seed));
                Pass(1);
                setup.SetPlayerCount(people + 1);
                Assert.That(host.Start(seed, BotCards, Pace), Is.True, setup.Hint);
                network.Delay = delay;
                Pass(0.5f);
                var persons = Enumerable.Range(0, people).Select(i => new Person(seed + i)).ToList();
                var state = host.Table.State;
                for (var i = 0; i < 200000 && !state.IsGameOver && state.TurnNumber <= turns; i++)
                {
                    persons[0].Act(host.Table);
                    for (var person = 1; person < people; person++) if (guests[person - 1].Table != null) persons[person].Act(guests[person - 1].Table);
                    if (state.TurnNumber <= turns) Pass(Frame);
                }
                var end = Describe(state, host.Table.Log);
                Pass(3);
                foreach (var guest in guests) guest.Dispose();
                return end;
            }
        }

        [TestCase(2, 1)]
        [TestCase(2, 4)]
        [TestCase(3, 2)]
        [TestCase(2, 18)]
        [TestCase(3, 13)]
        public void TheSameGameIsPlayedOnOneComputerAndOnline(int people, int seed)
        {
            const int turns = 24;
            var alone = PlayOnOneComputer(people, seed, turns);
            Assert.That(alone, Has.Count.GreaterThan(100), "Something has to happen.");
            foreach (var delay in new[] { 0, 0.35 })
            {
                var online = PlayOnline(people, seed, turns, delay);
                for (var i = 0; i < Math.Min(alone.Count, online.Count); i++) Assert.That(online[i], Is.EqualTo(alone[i]), $"Line {i} with a delay of {delay}, after: {string.Join(" | ", alone.Skip(Math.Max(0, i - 3)).Take(Math.Min(i, 3)))}");
                Assert.That(online, Has.Count.EqualTo(alone.Count));
            }
        }
    }
}

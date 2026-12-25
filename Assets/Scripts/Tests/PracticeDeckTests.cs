using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The ready-made decks, and whole games in which bots play them.</summary>
    public sealed class PracticeDeckTests
    {
        private static readonly HashSet<string> Basics = new HashSet<string> { "Plains", "Island", "Swamp", "Mountain", "Forest" };

        private static IEnumerable<string> Names => PracticeDecks.CreateAll().Select(d => d.Name);

        private static DeckList Deck(string name) => PracticeDecks.CreateAll().Single(d => d.Name == name);

        [TestCaseSource(nameof(Names))]
        public void ItIsACompleteCommanderDeck(string name)
        {
            var deck = Deck(name);
            Assert.That(deck.TotalCards, Is.EqualTo(100));
            Assert.That(deck.Commanders, Has.Count.EqualTo(1));
            Assert.That(deck.AllEntries.Select(e => e.Name), Is.Unique);
            Assert.That(deck.AllEntries.Where(e => e.Quantity > 1).Select(e => e.Name), Is.SubsetOf(Basics));
            var cards = PracticeCards.Find(deck);
            Assert.That(deck.Mainboard.Where(e => cards[e.LookupKey].TypeLine.Contains("Land")).Sum(e => e.Quantity), Is.InRange(36, 45));
        }

        [TestCaseSource(nameof(Names))]
        public void TheMenuCanFindItAgain(string name)
        {
            Assert.That(PracticeDecks.Find(Deck(name).SourceId).Name, Is.EqualTo(name));
            Assert.That(PracticeDecks.Find("123456"), Is.Null, "That could be a deck from Archidekt.");
        }

        /// <summary>A problem in a test game must not come from a bot's card.</summary>
        [TestCaseSource(nameof(Names))]
        public void EveryLineOfEveryCardWorks(string name)
        {
            var deck = Deck(name);
            var report = DeckCoverageReport.Create(deck, PracticeCards.Find(deck));
            Assert.That(report.UnknownCards, Is.Empty, "Add their official text to PracticeCards.");
            Assert.That(report.Full, Is.EqualTo(report.Total), report.ToText());
        }

        /// <summary>The decks from the first one on sit down together, so that all of them get their turn.</summary>
        [TestCase(2, 0)]
        [TestCase(2, 6)]
        [TestCase(3, 2)]
        [TestCase(3, 5)]
        [TestCase(4, 0)]
        [TestCase(4, 4)]
        public void BotsFinishTheirGames(int players, int firstDeck)
        {
            var seats = Enumerable.Range(0, players).Select(i => PracticeDecks.Create(firstDeck + i)).Select(d => PlayerSeat.FromDeck(d.Name, d, PracticeCards.Find(d))).ToList();
            var engine = new GameEngine(71 + firstDeck, seats);
            BotGames.Play(engine);
            Assert.That(engine.State.TurnNumber, Is.LessThanOrEqualTo(players * 30));
        }
    }

    /// <summary>Games that bots play among themselves.</summary>
    internal static class BotGames
    {
        /// <summary>Plays to the end, and fails when the game breaks, stands still or has no winner.</summary>
        public static void Play(GameEngine engine)
        {
            var bots = engine.State.Players.Select(p => new BasicBot(p.PlayerId)).ToList();
            engine.Start();
            for (var i = 0; i < 20000 && !engine.State.IsGameOver; i++)
            {
                var action = bots[engine.State.DecisionPlayerId].Choose(engine.State);
                Assert.That(engine.SubmitAction(action).Error, Is.Null, action.Describe(engine.State));
                Assert.That(RandomGameTests.FindProblem(engine.State), Is.Null);
            }
            Assert.That(engine.State.IsGameOver, Is.True, $"Still running on turn {engine.State.TurnNumber}.");
            Assert.That(engine.State.WinnerId, Is.Not.Null, string.Join("\n", engine.Log.Skip(engine.Log.Count - 5)));
        }
    }
}

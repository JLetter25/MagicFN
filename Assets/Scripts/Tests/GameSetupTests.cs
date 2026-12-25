using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What the main menu settles before any cards are dealt.</summary>
    public sealed class GameSetupTests
    {
        private static readonly IReadOnlyDictionary<string, CardDefinition> NoCards = new Dictionary<string, CardDefinition>();
        private static readonly IReadOnlyDictionary<string, CardDefinition> Cards =
            new[] { MockDecks.Commander("Krenko, Mob Boss", "{2}{R}{R}", "Goblin", 3, 3, "R"), MockDecks.BasicLand('R') }
                .ToDictionary(c => CardEntry.NameKey(c.Name));

        private static DeckList Deck(string name)
        {
            var deck = new DeckList { Name = name };
            deck.Commanders.Add(new CardEntry { Name = "Krenko, Mob Boss" });
            deck.Mainboard.Add(new CardEntry { Name = "Mountain", Quantity = 99 });
            return deck;
        }

        [Test]
        public void YouNeedADeckAndTheBotsDoNot()
        {
            var setup = new GameSetup();
            Assert.That(setup.PlayerCount, Is.EqualTo(2));
            Assert.That(setup.CanStart, Is.False);
            Assert.That(setup.Hint, Does.Contain("Play This Deck"));

            setup.SelectPlayer(1);
            setup.Choose(Deck("Goblins"), Cards);
            Assert.That(setup.CanStart, Is.False, "Only the bot has one.");

            setup.SelectPlayer(0);
            setup.Choose(Deck("Mine"), Cards);
            Assert.That(setup.CanStart, Is.True);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(0), "Another choice replaces your deck.");
            Assert.That((setup.GetDeckName(0), setup.GetDeckName(1)), Is.EqualTo(("Mine", "Goblins")));
        }

        [Test]
        public void BotsDoNotPlayAReadyMadeDeckThatSomeoneChose()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            var chosen = Core.Engine.PracticeDecks.Create(0);
            setup.Choose(chosen, new Dictionary<string, CardDefinition>());
            Assert.That(setup.PracticeDecks.Select(d => d.SourceId), Is.Unique.And.None.EqualTo(chosen.SourceId));
            Assert.That(setup.PracticeDecks.Count, Is.EqualTo(3));
        }

        [Test]
        public void EveryBotHasAPracticeDeckUntilItGetsAnother()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            Assert.That(setup.GetDeckName(0), Is.Null);
            Assert.That(setup.PracticeDecks.Select(d => d.Name), Is.Unique.And.EqualTo(new[] { 1, 2, 3 }.Select(setup.GetDeckName)));

            var original = setup.GetDeckName(2);
            setup.SelectPlayer(2);
            setup.Choose(Deck("Goblins"), Cards);
            Assert.That(setup.GetDeckName(2), Is.EqualTo("Goblins"));
            Assert.That(setup.PracticeDecks, Has.Count.EqualTo(2));
            setup.TakeBack();
            Assert.That(setup.GetDeckName(2), Is.EqualTo(original));
        }

        [Test]
        public void ChangingTheNumberOfBotsKeepsTheirDecks()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            setup.SelectPlayer(3);
            setup.Choose(Deck("Goblins"), Cards);
            setup.SetPlayerCount(2);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(0));
            setup.SetPlayerCount(4);
            Assert.That(setup.GetDeckName(3), Is.EqualTo("Goblins"));
            Assert.That(() => setup.SetPlayerCount(5), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => setup.SetPlayerCount(1), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => setup.SelectPlayer(4), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void EveryoneSitsDownWithTheirOwnDeck()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(3);
            setup.Choose(Deck("Mine"), Cards);

            // Only the first bot's cards could be looked up.
            var practice = setup.PracticeDecks[0].AllEntries.ToDictionary(e => e.LookupKey, e => MockDecks.Creature(e.Name, "{1}", "Bear", 2, 2));
            var seats = setup.CreateSeats(practice);
            Assert.That(seats.Select(s => s.Name), Is.EqualTo(new[] { "Player 1", "Bot 1", "Bot 2" }));
            Assert.That(seats[0].Commanders.Single().Name, Is.EqualTo("Krenko, Mob Boss"));
            Assert.That(seats[0].Library, Has.Count.EqualTo(99));
            Assert.That(seats[1].Commanders.Single().Name, Is.EqualTo(setup.PracticeDecks[0].Commanders.Single().Name));
            Assert.That(seats[1].Library, Has.Count.EqualTo(99));
            Assert.That(seats[2].Commanders.Single().Id, Does.StartWith("mock:"), "Without its cards, a bot still gets a deck.");
            Assert.That(setup.CreateSeats(NoCards)[1].Commanders.Single().Id, Does.StartWith("mock:"));
        }
    }
}

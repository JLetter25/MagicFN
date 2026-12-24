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
        public void AGameNeedsAChosenDeck()
        {
            var setup = new GameSetup();
            Assert.That(setup.PlayerCount, Is.EqualTo(2));
            Assert.That(setup.CanStart, Is.False);

            setup.Choose(Deck("Goblins"), Cards);
            Assert.That(setup.CanStart, Is.True);
            Assert.That(setup.GetDeck(0).Name, Is.EqualTo("Goblins"));
            Assert.That(setup.GetDeck(1), Is.Null);
            Assert.That(setup.Hint, Does.Contain("Player 2").And.Not.Contain("Player 1"));
        }

        [Test]
        public void ADeckOfAPlayerWhoDroppedOutDoesNotCount()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(3);
            setup.SelectPlayer(2);
            setup.Choose(Deck("Goblins"), Cards);
            setup.SetPlayerCount(2);
            Assert.That(setup.CanStart, Is.False);

            setup.SetPlayerCount(3);
            Assert.That(setup.GetDeck(2).Name, Is.EqualTo("Goblins"));
            Assert.That(setup.CanStart, Is.True);
        }

        [Test]
        public void ChoosingMovesOnToTheNextPlayerWithoutADeck()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            setup.SelectPlayer(1);
            setup.Choose(Deck("A"), Cards);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(0));
            setup.Choose(Deck("B"), Cards);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(2));
            setup.Choose(Deck("C"), Cards);
            setup.Choose(Deck("D"), Cards);
            Assert.That(Enumerable.Range(0, 4).Select(p => setup.GetDeck(p).Name), Is.EqualTo(new[] { "B", "A", "C", "D" }));
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(3), "Everyone has a deck, so there is nobody to move on to.");

            setup.SelectPlayer(0);
            setup.Choose(Deck("E"), Cards);
            Assert.That(setup.GetDeck(0).Name, Is.EqualTo("E"));
        }

        [Test]
        public void ChangingTheNumberOfPlayersKeepsTheChoosingPlayerInTheGame()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            setup.SelectPlayer(3);
            setup.SetPlayerCount(2);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(0));

            setup.Choose(Deck("A"), Cards);
            setup.Choose(Deck("B"), Cards);
            setup.SetPlayerCount(3);
            Assert.That(setup.ChoosingPlayer, Is.EqualTo(2), "The new player is the only one without a deck.");
            Assert.That(() => setup.SetPlayerCount(5), Throws.InstanceOf<ArgumentOutOfRangeException>());
            Assert.That(() => setup.SelectPlayer(3), Throws.InstanceOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void EveryPlayerSitsDownWithTheirOwnDeck()
        {
            var setup = new GameSetup();
            setup.SetPlayerCount(3);
            setup.SelectPlayer(1);
            setup.Choose(Deck("Goblins"), Cards);

            var seats = setup.CreateSeats();
            Assert.That(seats.Select(s => s.Name), Is.EqualTo(new[] { "Player 1", "Player 2", "Player 3" }));
            Assert.That(seats[1].Commanders.Single().Name, Is.EqualTo("Krenko, Mob Boss"));
            Assert.That(seats[1].Library.Count, Is.EqualTo(99));
            Assert.That(seats[0].Commanders.Single().Name, Is.EqualTo("Jasmine Boreal"), "A built-in deck.");

            var game = new TableGame(1, seats);
            Assert.That(game.State.GetPlayer(1).Hand.Select(c => c.Name).Distinct(), Is.EqualTo(new[] { "Mountain" }));
        }
    }
}

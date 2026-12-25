using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The official brackets: what the cards of a deck say about its bracket, what the owner says, and the limit of a match.</summary>
    public sealed class BracketTests
    {
        private static DeckList CreateDeck(int? stated, params string[] cards)
        {
            var deck = new DeckList { Name = "Mine", SourceId = "1", StatedBracket = stated };
            deck.Commanders.Add(new CardEntry { Name = "Krenko, Mob Boss" });
            deck.Mainboard.AddRange(cards.Select(c => new CardEntry { Name = c }));
            return deck;
        }

        private static GameSetup CreateSetup(int limit, int? stated, params string[] cards)
        {
            var setup = new GameSetup();
            setup.Choose(CreateDeck(stated, cards), new Dictionary<string, CardDefinition>());
            setup.Match.HighestBracket = limit;
            return setup;
        }

        [TestCase(1, "Sol Ring", "Time Warp")]
        [TestCase(3, "Rhystic Study")]
        [TestCase(3, "Rhystic Study", "Cyclonic Rift", "Tergrid, God of Fright // Tergrid's Lantern")]
        [TestCase(4, "Rhystic Study", "Cyclonic Rift", "Force of Will", "Farewell")]
        [TestCase(4, "Mana Vault")]
        [TestCase(4, "Mana Vault", "Mox Opal", "Chrome Mox", "Farewell", "Gamble", "Entomb")]
        [TestCase(5, "Mana Vault", "Mox Opal", "Chrome Mox", "Mox Amber")]
        [TestCase(5, "Force of Will", "Farewell", "Gamble", "Entomb", "Intuition", "Humility", "Ad Nauseam")]
        [TestCase(4, "Time Warp", "Temporal Manipulation")]
        [TestCase(5, "Armageddon")]
        public void TheCardsGiveTheLowestPossibleBracket(int bracket, params string[] cards)
        {
            var report = BracketReport.Create(CreateDeck(null, cards));
            Assert.That(report.LowestPossible, Is.EqualTo(bracket));
            Assert.That(report.Reason.Length > 0, Is.EqualTo(bracket > 1));
        }

        [Test]
        public void TheOfficialListIsComplete()
        {
            Assert.That(CommanderBrackets.GameChangers.Distinct().Count(), Is.EqualTo(59), "As of " + CommanderBrackets.RulesDate);
            Assert.That(CommanderBrackets.IsGameChanger("Sol Ring"), Is.False);
        }

        [TestCase(null, "bracket not set")]
        [TestCase(2, "bracket 2")]
        [TestCase(null, "bracket 3 or higher", "Rhystic Study")]
        [TestCase(2, "bracket 3 or higher", "Rhystic Study")]
        [TestCase(4, "bracket 4", "Rhystic Study")]
        [TestCase(null, "bracket 5", "Armageddon")]
        public void WhatTheOwnerSaysCountsUnlessTheCardsNeedMore(int? stated, string label, params string[] cards) =>
            Assert.That(BracketReport.Create(CreateDeck(stated, cards)).Label, Is.EqualTo(label));

        [Test]
        public void TheRealCardCountsAndNotTheNameInTheDeck()
        {
            var deck = CreateDeck(null, "Forest");
            var cards = new Dictionary<string, CardDefinition> { [CardEntry.NameKey("Forest")] = MockDecks.Card("Mana Vault", "{1}", "Artifact") };
            Assert.That(BracketReport.Create(deck, cards).LowestPossible, Is.EqualTo(4));
        }

        [Test]
        public void LowerBracketsAreAlwaysWelcome()
        {
            for (var limit = CommanderBrackets.Lowest; limit <= CommanderBrackets.Highest; limit++)
            {
                for (var bracket = CommanderBrackets.Lowest; bracket <= CommanderBrackets.Highest; bracket++)
                {
                    Assert.That(CreateSetup(limit, bracket).CanStart, Is.EqualTo(bracket <= limit), $"Bracket {bracket} with a limit of {limit}");
                }
            }
            Assert.That(MatchChoices.ExplainBrackets(3), Does.Contain("1 to 3").And.Contain("Lower ones are always fine"));
        }

        [Test]
        public void ADeckAboveTheLimitIsExplained()
        {
            var setup = CreateSetup(3, null, "Mana Vault");
            Assert.That(setup.CanStart, Is.False);
            Assert.That(setup.Hint, Is.EqualTo("Your deck is bracket 4 or higher, and this match is for brackets 1 to 3. It has 1 Game Changer for fast mana (Mana Vault). " +
                                               "Choose another deck, or change the match settings."));
            Assert.That(CreateSetup(3, 4).Hint, Does.Contain("Your deck is bracket 4,").And.Contain("You gave it that bracket yourself."));
        }

        [Test]
        public void AllProblemsOfADeckAreToldAtOnce()
        {
            var setup = CreateSetup(3, null, "Mana Vault", "Sol Ring");
            setup.Match.BannedCards = new[] { "Sol Ring" };
            Assert.That(setup.FindProblem(TableGame.You, isYours: true), Does.Contain("banned cards: Sol Ring.").And.Contain("brackets 1 to 3"));
            Assert.That(setup.GetBracketLabel(TableGame.You), Is.EqualTo("bracket 4+"));
        }

        [Test]
        public void AMissingBracketIsPointedOutOnlyWithALimit()
        {
            Assert.That(CreateSetup(3, null).Hint, Does.StartWith("Ready.").And.Contain("You have not said which bracket"));
            Assert.That(CreateSetup(3, 2).Hint, Does.StartWith("Ready.").And.Not.Contain("bracket"));
            Assert.That(CreateSetup(5, null).Hint, Does.Not.Contain("bracket"));
        }

        [Test]
        public void ABracketCanBeChangedAfterTheDeckWasChosen()
        {
            var setup = CreateSetup(2, 3);
            setup.SetBracket("another", 1);
            Assert.That(setup.CanStart, Is.False);
            setup.SetBracket("1", 2);
            Assert.That(setup.CanStart, Is.True);
        }

        [Test]
        public void ReadyMadeDecksFitEveryMatch() =>
            Assert.That(PracticeDecks.CreateAll().Select(d => BracketReport.Create(d).LowestPossible), Is.All.EqualTo(CommanderBrackets.Lowest));

        [Test]
        public void BracketsOfDecksAreRemembered()
        {
            var local = new LocalSettings();
            local.SetDeckBracket("123", 3);
            local.SetDeckBracket("ready-made:Red Raiders", 2);
            local.SetDeckBracket("9", 4);
            local.SetDeckBracket("9", null);
            var copy = LocalSettings.FromText(local.ToText());
            Assert.That(new[] { copy.GetDeckBracket("123"), copy.GetDeckBracket("ready-made:Red Raiders"), copy.GetDeckBracket("9") }, Is.EqualTo(new int?[] { 3, 2, null }));
        }
    }
}

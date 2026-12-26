using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>What happens instead of drawing a card (121.2 to 121.7, 614.11, 616.1), with every kind of effect that draws.</summary>
    public sealed class DrawTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        /// <summary>A sorcery for {0} that does this.</summary>
        private static void Do(TestGame game, string text, params string[] answers)
        {
            game.Notice();
            game.Resolve(0, Sorcery(text, "{0}"), "");
            game.ResolveStack(answers);
        }

        private static int[] Hands(TestGame game) => game.State.Players.Select(p => p.Hand.Count).ToArray();

        private static int[] Drawn(TestGame game, int[] before) => game.State.Players.Select((p, i) => p.Hand.Count - before[i]).ToArray();

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);

        // ---------------------------------------------------------------- The number of cards (121.2a)

        [TestCase("Draw a card.", 1, 0)]
        [TestCase("Draw two cards.", 1, 1)]
        [TestCase("Draw seven cards.", 1, 1)]
        public void AlmsCollectorSharesOnlyDrawsOfSeveralCards(string text, int you, int collector)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            var before = Hands(game);
            Do(game, text);
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { you, collector, 0, 0 }));
        }

        [Test]
        public void AlmsCollectorComesBeforeDredge()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            var (before, library) = (Hands(game), game.Player(0).Library.Count);
            Do(game, "Draw three cards.", "Dredge Stinkweed Imp");
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { 1, 1, 0, 0 }));
            Assert.That((imp.Zone, library - game.Player(0).Library.Count), Is.EqualTo((ZoneType.Hand, 5)));
        }

        [TestCase("Draw two cards.")]
        [TestCase("Draw a card.")]
        public void AlmsCollectorAppliesOnceTogetherWithThoughtReflection(string text)
        {
            // Two cards become one each, and that one is doubled. One card is doubled first, and then there are two to share.
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            game.Put(0, Real("Thought Reflection"));
            var before = Hands(game);
            Do(game, text);
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { text.Contains("two") ? 2 : 1, 1, 0, 0 }));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void YouChooseAmongTwoAlmsCollectors(int chosen)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            game.Put(2, Real("Alms Collector"));
            var before = Hands(game);
            Do(game, "Draw four cards.", "P" + chosen);
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { 1, chosen == 1 ? 1 : 0, chosen == 2 ? 1 : 0, 0 }));
        }

        [Test]
        public void TwoPlayersWithAlmsCollectorsBothDrawTwo()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Alms Collector"));
            game.Put(2, Real("Alms Collector"));
            var before = Hands(game);
            game.Resolve(0, Real("Vision Skeins"), "CU");
            game.ResolveStack("P1", "P2");
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { 1, 3, 3, 1 }), "P0 and P3 each share with one of them, and those two with each other.");
        }

        [TestCase(0, 3)]
        [TestCase(1, 2)]
        public void PhialOfGaladrielReplacesOnlyTheFirstOfTwoDraws(int inHand, int drawn)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < inHand; i++) game.Put(0, Bear, ZoneType.Hand);
            game.Put(0, Real("Phial of Galadriel"));
            var before = Hands(game);
            Do(game, "Draw two cards.");
            Assert.That(Drawn(game, before)[0], Is.EqualTo(drawn));
        }

        [TestCase(1, 2)]
        [TestCase(2, 3)]
        [TestCase(3, 4)]
        public void EachPhialAddsOneCard(int phials, int drawn)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < phials; i++) game.Put(0, Enchantment("If you would draw a card while you have no cards in hand, draw two cards instead."));
            Do(game, "Draw a card.");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(drawn));
        }

        [TestCase(1, 2)]
        [TestCase(2, 4)]
        [TestCase(3, 8)]
        public void EachThoughtReflectionDoubles(int reflections, int drawn)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < reflections; i++) game.Put(0, Real("Thought Reflection"));
            var before = Hands(game);
            Do(game, "Draw a card.");
            Assert.That(Drawn(game, before)[0], Is.EqualTo(drawn));
        }

        // ---------------------------------------------------------------- Every kind of effect that draws

        [Test]
        public void DredgeWorksForDrawsOfSingleCards()
        {
            foreach (var (name, mana, answers) in new[]
            {
                ("Kwain, Itinerant Meddler", "", new[] { "Draw a card", "Don't draw", "Don't draw", "Don't draw", "Dredge Stinkweed Imp" }),
                ("Thrasios, Triton Hero", "CCCC", new[] { "Leave it on top", "Dredge Stinkweed Imp" })
            })
            {
                var game = new TestGame().Main();
                game.PutOnTop(0, Bear);
                var (card, imp) = (game.Put(0, Real(name)), game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard));
                game.GiveMana(0, mana);
                game.Use(0, card, name.StartsWith("Kwain") ? "Each player may draw" : "Scry 1");
                game.ResolveStack(answers);
                Assert.That((imp.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 40)), name + ": what is dredged was not drawn.");
            }
        }

        [Test]
        public void KwainGivesLifeToWhoeverReallyDrew()
        {
            var game = new TestGame().Main();
            var kwain = game.Put(0, Real("Kwain, Itinerant Meddler"));
            game.Put(1, Real("Notion Thief"));
            var before = Hands(game);
            game.Use(0, kwain, "Each player may draw");
            game.ResolveStack("Draw a card", "Don't draw", "Draw a card", "Don't draw");
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { 0, 2, 0, 0 }));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 41, 40, 40 }));
        }

        [Test]
        public void SylvanLibraryLooksOnlyAtCardsThatWereReallyDrawn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sylvan Library"));
            for (var i = 0; i < 2; i++) game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Draw a card");
            var hand = game.Player(0).Hand.ToList();
            game.ResolveStack("Draw two cards", "Dredge Stinkweed Imp", "Dredge Stinkweed Imp");
            Assert.That(game.Options.Count, Is.EqualTo(2), "Nothing but the card of the draw step was drawn, so there is only the price left.");
            Assert.That(game.State.PendingChoice.CardId, Is.Not.Null);
            game.Say("Pay 4 life");
            Assert.That((game.State.PendingChoice, game.Player(0).Life, game.Player(0).Hand.Count - hand.Count), Is.EqualTo(((PendingChoice)null, 36, 2)));
        }

        [Test]
        public void ThePuzzleBoxCanBeDredged()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Teferi's Puzzle Box"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            EmptyHand(game, 1);
            for (var i = 0; i < 2; i++) game.Put(1, Bear, ZoneType.Hand);
            game.PassAround();
            var imp = game.Put(1, Real("Stinkweed Imp"), ZoneType.Graveyard);
            game.ResolveStack("Any order", "Dredge Stinkweed Imp");
            Assert.That((imp.Zone, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Hand, 3)));
        }

        [Test]
        public void NotionThiefTakesTheNewHandsOfOthers()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Notion Thief"));
            foreach (var player in new[] { 0, 1, 2, 3 }) EmptyHand(game, player);
            foreach (var player in new[] { 0, 1, 2 }) game.Put(player, Bear, ZoneType.Hand);
            var warrior = game.Put(0, Real("Whirlpool Warrior"));
            game.GiveMana(0, "R");
            game.Use(0, warrior, "Each player shuffles");
            game.ResolveStack();
            Assert.That(Hands(game), Is.EqualTo(new[] { 0, 3, 0, 0 }));
        }

        [Test]
        public void ManaAbilitiesCanDrawSomethingElse()
        {
            var game = new TestGame().Main();
            var selvala = game.Put(0, Real("Selvala, Explorer Returned"));
            for (var player = 0; player < 4; player++) game.PutOnTop(player, Bear);
            game.Put(2, Real("Notion Thief"));
            var before = Hands(game);
            game.Use(0, selvala, "Each player reveals");
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Life), Is.EqualTo((4, 44)));
            Assert.That(Drawn(game, before), Is.EqualTo(new[] { 0, 0, 4, 0 }));
        }

        // ---------------------------------------------------------------- Who really drew

        [Test]
        public void CutADealCountsPlayersAndNotCards()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Thought Reflection"));
            var imp = game.Put(2, Real("Stinkweed Imp"), ZoneType.Graveyard);
            var before = Hands(game);
            game.Resolve(0, Real("Cut a Deal"), "WCC");
            game.ResolveStack("Dredge Stinkweed Imp");
            Assert.That((imp.Zone, Drawn(game, before)), Is.EqualTo((ZoneType.Hand, new[] { 2, 2, 1, 1 })).Using<(ZoneType Zone, int[] Drawn)>((one, two) => one.Zone == two.Zone && one.Drawn.SequenceEqual(two.Drawn)));
        }

        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void AncientExcavationDiscardsWhatWasDrawn(bool dredges, int kept)
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Hand);
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            game.Resolve(0, Real("Ancient Excavation"), "UBCC");
            game.ResolveStack(dredges ? "Dredge Stinkweed Imp" : "Draw a card");
            // Without dredge there are three more questions whether to dredge, and the hand is three cards larger before the discard.
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.StartsWith("Draw a card") || o.StartsWith("Discard Bear") || o.StartsWith("Discard Forest")));
            Assert.That((game.Player(0).Hand.Count, imp.Zone), Is.EqualTo((3 + kept, dredges ? ZoneType.Hand : ZoneType.Graveyard)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PactWeaponGetsNothingFromAReplacedDraw(bool isReplaced)
        {
            var game = new TestGame().Main();
            var (weapon, bear) = (game.Put(0, Real("Pact Weapon")), game.Put(0, Bear));
            Effects(game).Attach(weapon.InstanceId, bear.InstanceId);
            if (isReplaced) game.Put(0, Real("Thought Reflection"));
            for (var i = 0; i < 2; i++) game.PutOnTop(0, MockDecks.Card("Giant", "{4}{G}", "Creature — Giant", "", 5, 5));
            var hand = game.Player(0).Hand.Count;
            game.Attack((bear, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo(isReplaced ? (2, 40, 2) : (7, 35, 1)));
        }

        // ---------------------------------------------------------------- Several at once

        [TestCase("Use Thought Reflection", 0, 2)]
        [TestCase("Dredge", 5, 1)]
        public void YouChooseBetweenDredgeAndSomethingElse(string answer, int milled, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thought Reflection"));
            game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            var (before, graveyard) = (Hands(game), game.Player(0).Graveyard.Count);
            // Each of the two cards of the Reflection could be dredged as well.
            Do(game, "Draw a card.", milled > 0 ? new[] { answer } : new[] { answer, "Draw a card", "Draw a card" });
            Assert.That((Drawn(game, before)[0], game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((cards, milled)));
        }

        [Test]
        public void WhatTheReflectionDrawsCanBeDredged()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thought Reflection"));
            for (var i = 0; i < 2; i++) game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            Do(game, "Draw a card.", "Use Thought Reflection", "Dredge Stinkweed Imp", "Dredge Stinkweed Imp");
            Assert.That((game.Player(0).Hand.Count(c => c.Name == "Stinkweed Imp"), game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((2, 10)));
        }

        [Test]
        public void ADredgedCardCanBringTheNextOne()
        {
            // The first dredge puts another card with dredge into the graveyard, and that can replace the second draw.
            var game = new TestGame().Main();
            var second = game.PutOnTop(0, Real("Golgari Grave-Troll"));
            var first = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            Do(game, "Draw two cards.", "Dredge Stinkweed Imp", "Dredge Golgari Grave-Troll");
            Assert.That((first.Zone, second.Zone, game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, 10)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WhoeverDrawsChoosesBetweenWinningAndNotionThief(bool wins)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Laboratory Maniac"));
            game.Put(1, Real("Notion Thief"));
            var library = game.Player(0).Library.Select(c => c.InstanceId).ToList();
            Effects(game).MoveCards(library, ZoneType.Exile);
            Do(game, "Draw a card.", wins ? "Use Laboratory Maniac" : "P1 draws it");
            Assert.That(game.State.IsGameOver, Is.EqualTo(wins));
            if (wins) Assert.That(game.State.WinnerId, Is.EqualTo(0));
        }

        [Test]
        public void NarsetDoesNotCountDrawsThatWereReplaced()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Narset, Parter of Veils"));
            game.Put(0, Real("Underrealm Lich"));
            // The card of the draw step was drawn before the Lich came, so this turn is over for drawing.
            var before = Hands(game);
            Do(game, "Draw a card.");
            Assert.That(Drawn(game, before)[0], Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            before = Hands(game);
            var graveyard = game.Player(0).Graveyard.Count(c => c.Name == "Forest");
            game.Resolve(0, Instant("Draw three cards.", "{0}"), "");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((Drawn(game, before)[0], game.Player(0).Graveyard.Count(c => c.Name == "Forest") - graveyard), Is.EqualTo((3, 6)));
        }

        [Test]
        public void ScriptsAskAboutTheLibraryOfLeng()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            game.Put(0, Real("Library of Leng"));
            var one = game.Put(0, MockDecks.Card("One", "{G}", "Creature — Bear", "", 2, 2), ZoneType.Hand);
            var two = game.Put(0, MockDecks.Card("Two", "{G}", "Creature — Bear", "", 2, 2), ZoneType.Hand);
            game.Resolve(0, Real("Path of the Pyromancer"), "RCCCC");
            game.ResolveStack("Put One on top", "Discard the rest");
            Assert.That((one.Zone, two.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, 2)));
        }
    }
}

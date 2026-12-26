using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// In which order cards lie on top or on the bottom of a library or in a graveyard (401.4 and 404.3), looking at top cards (701.22 and 701.25),
    /// and the legend rule, which happens together with all other state-based actions (704.3 and 704.5j).
    /// </summary>
    public sealed class CardOrderTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Plain(string name) => MockDecks.Creature(name, "{G}", "Beast", 1, 1);
        private static CardDefinition Hero(string name, string text = "") => MockDecks.Card(name, "{G}", "Legendary Creature — Elf", text, 2, 2);
        private static List<string> Top(TestGame game, int count, int player = 0) => game.Player(player).Library.Take(count).Select(c => c.Name).ToList();
        private static List<string> Bottom(TestGame game, int count, int player = 0) => game.Player(player).Library.Skip(game.Player(player).Library.Count - count).Select(c => c.Name).ToList();

        /// <summary>The first name is the top card.</summary>
        private static void Stack(TestGame game, int player, params string[] names)
        {
            foreach (var name in names.Reverse()) game.PutOnTop(player, Plain(name));
        }

        private static void EmptyHand(TestGame game, int player = 0) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Exile);

        // ---------------------------------------------------------------- On top and on the bottom of a library

        [TestCase("A", "D")]
        [TestCase("D", "A")]
        public void BrainstormPutsCardsBackInAnyOrder(string first, string second)
        {
            var game = new TestGame().Main();
            EmptyHand(game);
            Stack(game, 0, "A", "B", "C");
            game.Put(0, Plain("D"), ZoneType.Hand);
            game.Cast(0, Real("Brainstorm"), "U");
            game.PassAround();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(4));
            game.Say(first, second);
            if (game.State.PendingChoice != null) game.Say(first);
            Assert.That(Top(game, 2), Is.EqualTo(new[] { first, second }));
        }

        [Test]
        public void ImpulseLetsYouOrderTheRestOnTheBottom()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C", "D");
            game.Cast(0, Real("Impulse"), "CU");
            game.PassAround();
            game.Say("B", "C", "A");
            Assert.That((game.State.PendingChoice, game.Player(0).Hand.Last().Name), Is.EqualTo(((PendingChoice)null, "B")), "The last card has only one place left.");
            Assert.That(Bottom(game, 3), Is.EqualTo(new[] { "C", "A", "D" }));
        }

        [Test]
        public void AnyOrderIsAnAnswerToo()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C", "D");
            game.Cast(0, Real("Impulse"), "CU");
            game.PassAround();
            game.Say("B", "Any order");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(Bottom(game, 3), Is.EquivalentTo(new[] { "A", "C", "D" }));
        }

        [Test]
        public void TheSameCardTwiceNeedsNoOrder()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "A", "A", "B");
            game.Cast(0, Real("Impulse"), "CU");
            game.PassAround();
            game.Say("B");
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void ARandomOrderIsNobodysChoice()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C", "D");
            game.Cast(0, Sorcery("Look at the top four cards of your library. Put one of them into your hand and the rest on the bottom of your library in a random order."), "G");
            game.PassAround();
            game.Say("B");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(Bottom(game, 3), Is.EquivalentTo(new[] { "A", "C", "D" }));
        }

        [Test]
        public void EachOwnerArrangesTheirOwnCreatures()
        {
            var game = new TestGame().Main(1);
            foreach (var name in new[] { "A", "B" }) game.Put(0, Plain(name));
            foreach (var name in new[] { "C", "D" }) game.Put(1, Plain(name));
            game.Put(2, Plain("E"));
            game.Resolve(1, Sorcery("Create a 1/1 green Elf creature token."), "G");
            game.Cast(1, Real("Terminus"), "WWCCCC");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "The player whose turn it is comes first.");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "C", "D", "Any order" }), "A token is no card.");
            game.Say("D");
            Assert.That((game.State.PendingChoice.PlayerId, game.State.Battlefield.Count()), Is.EqualTo((0, 0)));
            game.Say("B");
            Assert.That(game.State.PendingChoice, Is.Null, "One card needs no order.");
            Assert.That((string.Join("", Bottom(game, 2)), string.Join("", Bottom(game, 2, 1)), string.Join("", Bottom(game, 1, 2))), Is.EqualTo(("BA", "DC", "E")));
        }

        [Test]
        public void ACommanderJoinsTheOthersWhenItsOwnerLetsItGo()
        {
            var game = new TestGame().Main();
            var leader = game.Put(0, Hero("Leader"), isCommander: true);
            foreach (var name in new[] { "A", "B" }) game.Put(0, Plain(name));
            game.Cast(0, Real("Terminus"), "WWCCCC");
            game.PassAround();
            game.Say("Let it go");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Leader", "A", "B", "Any order" }));
            game.Say("B", "Leader");
            Assert.That((leader.Zone, string.Join(",", Bottom(game, 3))), Is.EqualTo((ZoneType.Library, "B,Leader,A")));
        }

        [Test]
        public void AetherspoutsPutsSomeOnTopAndSomeOnTheBottom()
        {
            var game = new TestGame().Main();
            var attackers = new[] { "Fox", "Owl", "Cat", "Dog" }.Select(n => game.Put(0, Plain(n))).ToList();
            game.Attack(attackers.Select(a => (a, At(1))).ToArray());
            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.Cast(1, Real("Aetherspouts"), "CCCUU");
            while (game.State.PendingChoice == null) game.Pass();
            while (game.State.PendingChoice?.Type != ChoiceType.CardOrder)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0), "The owner decides.");
                Assert.That(game.State.Battlefield.Count(), Is.EqualTo(4), "Nothing moves before all places are chosen.");
                game.Say(new[] { "Fox", "Cat" }.Any(n => game.State.PendingChoice.Prompt.Contains(n)) ? "top" : "bottom");
            }
            game.Say("Cat", "Dog");
            Assert.That((string.Join(",", Top(game, 2)), string.Join(",", Bottom(game, 2))), Is.EqualTo(("Cat,Fox", "Dog,Owl")));
        }

        [Test]
        public void CardsThatAreShuffledInNeedNoOrder()
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "A", "B" }) game.Put(0, Plain(name), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Each player shuffles their hand and graveyard into their library, then draws seven cards."), "G");
            Assert.That((game.State.PendingChoice == null, game.Player(0).Hand.Count), Is.EqualTo((true, 7)));
        }

        [Test]
        public void PuzzleBoxDrawsAfterTheOldHandIsArranged()
        {
            var game = new TestGame().Main();
            game.Put(3, Real("Teferi's Puzzle Box"));
            EmptyHand(game, 1);
            foreach (var name in new[] { "A", "B" }) game.Put(1, Plain(name), ZoneType.Hand);
            game.AdvanceTo(TurnStep.Draw, 1);
            var drawn = game.Player(1).Hand.Last().Name;
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(1).Hand.Count), Is.EqualTo((1, 0)), "The new cards come later.");
            game.Say("B", drawn);
            Assert.That((game.Player(1).Hand.Count, string.Join(",", Bottom(game, 3, 1))), Is.EqualTo((3, $"B,{drawn},A")));
        }

        [Test]
        public void ATopCardIsNotShownBeforeTheOrderIsChosen()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Play with the top card of your library revealed."));
            var creatures = new[] { "A", "B" }.Select(n => game.Put(0, Plain(n)).InstanceId).ToList();
            Effects(game).MoveCards(creatures, ZoneType.Library);
            game.Notice();
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.CardOrder));
            Assert.That(game.State.TopCardViews, Is.Empty);
            game.Say("B");
            Assert.That((game.State.TopCardViews.Count(), game.Player(0).Library[0].Name), Is.EqualTo((1, "B")));
        }

        // ---------------------------------------------------------------- Scry and surveil

        [Test]
        public void ScryArrangesWhatStaysAndWhatGoes()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C", "D");
            game.Cast(0, Sorcery("Scry 4."), "G");
            game.PassAround();
            foreach (var word in new[] { "bottom", "top", "bottom", "top" }) game.Say(word);
            game.Say("D");
            Assert.That(string.Join("", Top(game, 2)), Is.EqualTo("DB"));
            game.Say("C");
            Assert.That(string.Join("", Bottom(game, 2)), Is.EqualTo("CA"));
        }

        [Test]
        public void EverybodyScriesAtOnce()
        {
            var game = new TestGame(2).Main();
            Stack(game, 0, "A", "B");
            Stack(game, 1, "C", "D");
            game.Cast(0, Sorcery("Each player scries 1."), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("bottom");
            Assert.That((game.State.PendingChoice.PlayerId, string.Join("", Top(game, 2))), Is.EqualTo((1, "AB")), "The card moves when the other player has decided, too (701.22c).");
            game.Say("bottom");
            Assert.That((Top(game, 1)[0], Top(game, 1, 1)[0], Bottom(game, 1)[0], Bottom(game, 1, 1)[0]), Is.EqualTo(("B", "D", "A", "C")));
        }

        [TestCase(0, 60, 40)]
        [TestCase(1, 0, 41)]
        [TestCase(2, 0, 41)]
        public void ScryingWithoutCardsStillCounts(int count, int cards, int life)
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you scry, you gain 1 life."));
            if (cards == 0) Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            game.Resolve(0, Sorcery($"Scry {count}."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(life), "Scry 0 is no scry, but an empty library does not matter (701.22b and 701.22d).");
        }

        [Test]
        public void SurveilArrangesWhatStays()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C");
            game.Cast(0, Sorcery("Surveil 3."), "G");
            game.PassAround();
            game.Say("top", "graveyard", "top");
            game.Say("C");
            Assert.That((string.Join("", Top(game, 2)), game.Player(0).Graveyard.First().Name), Is.EqualTo(("CA", "B")));
        }

        [Test]
        public void PonderArrangesTheTop()
        {
            var game = new TestGame().Main();
            Stack(game, 0, "A", "B", "C");
            game.Cast(0, Real("Ponder"), "U");
            game.PassAround();
            game.Say("C", "A");
            game.Say("No");
            Assert.That((game.Player(0).Hand.Last().Name, string.Join("", Top(game, 2))), Is.EqualTo(("C", "AB")));
        }

        // ---------------------------------------------------------------- Graveyards

        [TestCase(true)]
        [TestCase(false)]
        public void TheOrderInAGraveyardIsAskedWhenSomethingLooksAtIt(bool hasShallowGrave)
        {
            var game = new TestGame().Main();
            if (hasShallowGrave) game.Put(0, Real("Shallow Grave"), ZoneType.Hand);
            var (one, two) = (game.Put(0, Plain("A")), game.Put(0, Plain("B")));
            game.Cast(0, Sorcery("Destroy all creatures."), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(hasShallowGrave ? ChoiceType.CardOrder : (ChoiceType?)null));
            if (!hasShallowGrave) return;
            game.Say("A");
            game.Resolve(0, Real("Shallow Grave"), "CB");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void MilledCardsCanBeArrangedToo()
        {
            var game = new TestGame().Main();
            var grave = game.Put(0, Real("Shallow Grave"), ZoneType.Hand);
            Stack(game, 0, "A", "B", "C");
            game.Cast(0, Sorcery("Mill three cards."), "G");
            game.PassAround();
            game.Say("B", "C");
            Assert.That(game.Player(0).Graveyard.Where(c => c.Name.Length == 1).Select(c => c.Name), Is.EqualTo(new[] { "A", "C", "B" }), "The last card of a graveyard is its top card.");
            Assert.That(grave.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // ---------------------------------------------------------------- The legend rule

        [Test]
        public void TheLegendRuleHappensWithTheOtherDeaths()
        {
            var game = new TestGame().Main();
            var mourner = game.Put(0, Creature(1, 1, "Whenever another creature dies, you gain 1 life."));
            var hero = game.Put(0, Hero("Hero"));
            // The damage and the second hero are noticed at the same moment.
            game.Cast(0, Sorcery("Create a token that's a copy of target creature. ~ deals 1 damage to each creature."), "G", On(hero));
            game.PassAround();
            Assert.That((game.State.PendingChoice?.Type, mourner.Zone), Is.EqualTo((ChoiceType.LegendRule, ZoneType.Battlefield)));
            game.Choose(0);
            Assert.That((mourner.Zone, game.Named(0, "Hero").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "The mourner sees the hero leave together with it.");
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void AKeptLegendCanDieAnyway(bool keepsTheHurtOne, int left)
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Hero("Hero"));
            game.Cast(0, Sorcery("~ deals 2 damage to target creature. Create a token that's a copy of that creature."), "G", On(hero));
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.LegendRule));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == hero.InstanceId == keepsTheHurtOne));
            Assert.That((game.State.PendingChoice == null, hero.Zone, game.Named(0, "Hero").Count), Is.EqualTo((true, ZoneType.Graveyard, left)));
        }

        [Test]
        public void TwoPlayersChooseTheirLegendsBeforeAnyLeaves()
        {
            var game = new TestGame().Main(1);
            foreach (var player in new[] { 0, 1 }) for (var i = 0; i < 2; i++) game.Put(player, Hero("Hero"));
            game.Notice();
            Assert.That((game.State.PendingChoice.PlayerId, game.State.PendingChoice.Type), Is.EqualTo((1, ChoiceType.LegendRule)));
            game.Choose(0);
            Assert.That((game.State.PendingChoice.PlayerId, game.State.Battlefield.Count()), Is.EqualTo((0, 4)));
            game.Choose(0);
            Assert.That((game.Named(0, "Hero").Count, game.Named(1, "Hero").Count), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- At the table

        [TestCase(false, 60, "", false)]
        [TestCase(true, 60, "", true)]
        [TestCase(false, 12, "", true)]
        [TestCase(false, 60, "The Temporal Anchor", true)]
        public void ThePlayerIsOnlyAskedAboutBottomsWhenItMatters(bool stopsEverywhere, int cards, string watcher, bool isAsked)
        {
            var test = new TestGame(librarySize: cards).Main();
            if (watcher != "") test.Put(0, MockDecks.Card(watcher, "{4}", "Artifact", "{T}: Put the bottom card of your library into your hand."));
            Stack(test, 0, "A", "B", "C", "D");
            test.Cast(0, Real("Impulse"), "CU");
            test.PassAround();
            test.Say("B");
            Assert.That(test.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CardOrder));
            var table = new TableGame(test.Engine, pace: new TablePace { StopsEverywhere = stopsEverywhere });
            for (var i = 0; i < 20; i++) table.Tick(0.2f);
            Assert.That(test.State.PendingChoice?.Type == ChoiceType.CardOrder, Is.EqualTo(isAsked));
        }

        [Test]
        public void BotsArrangeCardsToo()
        {
            var game = new TestGame().Main();
            foreach (var player in Enumerable.Range(0, 4)) foreach (var name in new[] { "A", "B", "C" }) game.Put(player, Plain(name));
            game.Cast(0, Real("Terminus"), "WWCCCC");
            game.PassAround();
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Submit(new BasicBot(game.State.DecisionPlayerId).Choose(game.State));
            Assert.That((game.State.PendingChoice, game.State.Battlefield.Count()), Is.EqualTo(((PendingChoice)null, 0)));
        }
    }
}

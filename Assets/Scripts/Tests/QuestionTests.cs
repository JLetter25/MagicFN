using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>How questions are put to the person at the screen, and what is told about the moments between them.</summary>
    public sealed class QuestionTests
    {
        private static TableGame Wait(TableGame game)
        {
            for (var i = 0; i < 2000 && !game.IsWaitingForYou && !game.IsResponding && !game.IsOver; i++) game.Tick(0.1f);
            return game;
        }

        [Test]
        public void TheOpeningHandIsAQuestionWithTwoAnswers()
        {
            var question = Wait(new TableGame(5, MockDecks.CreateSeats(2))).GetQuestion();
            Assert.That(question.Look, Is.EqualTo(QuestionLook.Answers));
            Assert.That(question.Cards, Is.Empty);
            Assert.That(question.Others.Select(a => a.Text), Is.EqualTo(new[] { "Keep this hand", "Mulligan" }));
        }

        [Test]
        public void CardsFromALibraryAreShownAsPictures()
        {
            var test = new TestGame(2).Main();
            test.Resolve(0, RulesText.Sorcery("Search your library for a basic land card, reveal it, put it into your hand, then shuffle."), "{G}");
            var game = Wait(new TableGame(test.Engine));
            var question = game.GetQuestion();
            Assert.That(question.Look, Is.EqualTo(QuestionLook.Pictures));
            Assert.That(question.Cards.Select(a => game.GetCard(a).Name).Distinct(), Is.EqualTo(new[] { "Forest" }));
            Assert.That(question.Others.Select(a => a.Text), Is.EqualTo(new[] { "Find nothing" }));
        }

        [Test]
        public void TargetsAreChosenOnTheTableAndYoursAreNamed()
        {
            var test = new TestGame(2).Main();
            test.Put(0, Bear);
            test.Put(1, Bear);
            for (var i = 0; i < 2; i++) test.Put(0, MockDecks.BasicLand('R'));
            var bolt = test.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            var game = Wait(new TableGame(test.Engine));
            game.Submit(game.GetAllPlays().Single(a => a.CardId == bolt.InstanceId));
            var question = game.GetQuestion();
            Assert.That(question.Look, Is.EqualTo(QuestionLook.OnTable));
            Assert.That(question.Cards.Select(a => a.Text), Is.EquivalentTo(new[] { "Bear (yours) [2/2]", "Bear (P1) [2/2]" }));
            Assert.That(question.Others.Select(a => a.Text), Is.EquivalentTo(new[] { "You", "P1", "Cancel" }));
        }

        [Test]
        public void NobodyIsLeftWonderingWhyTheyCouldNotBlock()
        {
            var test = new TestGame(2).Main(1);
            var giant = test.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5));
            var game = new TableGame(test.Engine);
            var prompts = new HashSet<string>();
            for (var i = 0; i < 2000 && test.State.ActivePlayerId == 1 && !game.IsOver; i++)
            {
                if (test.State.Combat != null) prompts.Add(game.Prompt);
                game.Tick(0.05f);
            }
            Assert.That(giant.IsTapped, Is.True, "It has attacked.");
            Assert.That(prompts, Has.Member("P1 attacks you."));
        }

        [Test]
        public void YouReadWhatASpellIsAimedAtBeforeYouAnswer()
        {
            var test = new TestGame(2).Main(1);
            var bear = test.Put(0, Bear);
            test.Put(0, MockDecks.BasicLand('U'));
            test.Put(0, MockDecks.BasicLand('U'));
            test.Put(0, TestCards.Counterspell, ZoneType.Hand);
            test.Cast(1, TestCards.LightningBolt, "R", On(bear));
            var game = Wait(new TableGame(test.Engine));
            Assert.That(game.IsResponding, Is.True);
            Assert.That(game.Prompt, Does.StartWith("P1: Lightning Bolt on your Bear."));
            Assert.That(game.GetView().StackItems.Last().Text, Is.EqualTo("Lightning Bolt on your Bear"));
        }

        [Test]
        public void ScryingSeveralCardsSaysWhichOneIsMeant()
        {
            var test = new TestGame(2).Main();
            test.PutOnTop(0, Bear);
            test.PutOnTop(0, MockDecks.BasicLand('U'));
            test.Resolve(0, RulesText.Sorcery("Scry 2."), "{G}");
            Assert.That(test.State.PendingChoice.Prompt, Does.EndWith("scry 2: where does Island go? It is card 1 of 2. From the top they are Island, Bear."));
        }

        [Test]
        public void AnAttackerThatNobodyCanBlockIsNamed()
        {
            var test = new TestGame(2).Main(1);
            test.Put(0, Bear);
            var bird = test.Put(1, MockDecks.Card("Bird", "{1}{U}", "Creature \u2014 Bird", "Flying", 3, 3));
            var giant = test.Put(1, MockDecks.Creature("Giant", "{3}{R}", "Giant", 5, 5));
            test.AdvanceTo(TurnStep.DeclareAttackers, 1);
            test.Submit(new DeclareAttackers(1, new AttackDeclaration(bird.InstanceId, GameTarget.Player(0)), new AttackDeclaration(giant.InstanceId, GameTarget.Player(0))));
            var game = Wait(new TableGame(test.Engine));
            Assert.That(game.Prompt, Is.EqualTo("2 creatures attack you. Without blocks you take 8 damage. You have nothing that can block Bird. Click each creature that should block Giant."));
        }

        [Test]
        public void TheVictimOfPathToExileReadsWhatTheSearchIsAbout()
        {
            var test = new TestGame(2).Main(1);
            var bear = test.Put(0, Bear);
            test.Cast(1, TestCards.PathToExile, "W", On(bear));
            var game = Wait(new TableGame(test.Engine));
            for (var i = 0; i < 400 && game.YourDecision != DecisionType.Choice; i++) game.Tick(0.1f);
            Assert.That(game.Prompt, Does.Contain("Path to Exile"));
            Assert.That(game.Explanation, Does.StartWith("You look through your library").And.Not.Contain("Exile:"));
        }

        // ---------------------------------------------------------------- What happened

        private static List<string> Tell(TestGame test, int from)
        {
            var recorder = new TableEventRecorder(0);
            foreach (var e in test.Events.Skip(from)) recorder.Listen(e, test.State);
            var story = new TableStory(0, id => id == 0 ? "You" : "P" + id);
            story.Add(recorder.Take());
            return story.Lines.Where(l => !l.IsTurn).Select(l => l.Text).ToList();
        }

        [Test]
        public void WhatACardCostsIsToldAfterWhatItIsFor()
        {
            var test = new TestGame(2).Main();
            var stone = test.Put(0, TestCards.MindStone);
            test.GiveMana(0, "C");
            var from = test.Events.Count;
            test.Use(0, stone, "Draw a card");
            Assert.That(Tell(test, from), Is.EqualTo(new[] { "You use Mind Stone: {1}, {T}, Sacrifice this artifact: Draw a card", "Mind Stone goes to the graveyard" }));
        }

        [Test]
        public void DamageToAPlaneswalkerIsTold()
        {
            var test = new TestGame(2);
            var bear = test.Put(0, Bear);
            var walker = test.Put(1, MockDecks.Card("Ana", "{3}", "Legendary Planeswalker — Ana", "+1: Draw a card.", loyalty: 5));
            test.Main();
            var from = test.Events.Count;
            test.Fight(bear, GameTarget.Card(walker.InstanceId));
            test.PassAround();
            Assert.That(Tell(test, from), Has.Member("Bear deals 2 damage to Ana"));
        }

        // ---------------------------------------------------------------- Bots

        [Test]
        public void ABotPutsCuriosityOnItsOwnCreature()
        {
            var test = new TestGame(2).Main(1);
            var own = test.Put(1, Bear);
            test.Put(0, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5));
            test.Put(1, MockDecks.BasicLand('U'));
            var curiosity = test.Put(1, MockDecks.Card("Curiosity", "{U}", "Enchantment — Aura",
                "Enchant creature\nWhenever enchanted creature deals damage to an opponent, you may draw a card."), ZoneType.Hand);
            var bot = new BasicBot(1);
            for (var i = 0; i < 20 && curiosity.Zone != ZoneType.Stack; i++) test.Submit(bot.Choose(test.State));
            Assert.That(test.State.Stack.Last().Targets, Is.EqualTo(new[] { On(own) }));
        }
    }
}

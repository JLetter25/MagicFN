using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Whoever is asked about a card that does not lie open on the table has to see that card, and not only its name.</summary>
    public sealed class ShownCardTests
    {
        private static TableGame TableOf(TestGame game, int player = 0) =>
            TableGame.CreateShared(game.Engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() })[player];

        /// <summary>For example "Bear: stays on top", with a star at the one that is asked about.</summary>
        private static string[] Shown(Table table) =>
            table.GetQuestion().Shown.Select(s => $"{(s.IsAsked ? "*" : "")}{s.Card.Name}{(s.Note.Length > 0 ? ": " + s.Note : "")}").ToArray();

        private static TestGame WithTop(params CardDefinition[] cards)
        {
            var game = new TestGame(2).Main();
            foreach (var card in cards.Reverse()) game.PutOnTop(0, card);
            return game;
        }

        [Test]
        public void AScryShowsAllCardsAndWhatWasDecided()
        {
            var game = WithTop(Bear, LightningBolt, Counterspell);
            game.Cast(0, RulesText.Instant("Scry 3."), "{G}");
            game.ResolveStack();
            var table = TableOf(game);
            Assert.That(table.GetQuestion().Look, Is.EqualTo(QuestionLook.Answers));
            Assert.That(Shown(table), Is.EqualTo(new[] { "*Bear", "Lightning Bolt", "Counterspell" }));
            game.Choose(ChoiceType.YesOrNo, "Leave it on top");
            Assert.That(Shown(table), Is.EqualTo(new[] { "Bear: stays on top", "*Lightning Bolt", "Counterspell" }));
            game.Choose(ChoiceType.YesOrNo, "Put it on the bottom");
            Assert.That(Shown(table), Is.EqualTo(new[] { "Bear: stays on top", "Lightning Bolt: to the bottom", "*Counterspell" }));
            game.Choose(ChoiceType.YesOrNo, "Leave it on top");
            // In which order is asked with pictures as the answers.
            Assert.That((table.GetQuestion().Look, table.GetQuestion().Cards.Count, table.GetQuestion().Shown.Count), Is.EqualTo((QuestionLook.Pictures, 2, 0)));
        }

        [Test]
        public void SurveilShowsItsCardsToNobodyElse()
        {
            var game = WithTop(Bear, LightningBolt);
            game.Cast(0, RulesText.Instant("Surveil 2."), "{G}");
            game.ResolveStack();
            var tables = TableGame.CreateShared(game.Engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() });
            game.Choose(ChoiceType.YesOrNo, "Put it into your graveyard");
            Assert.That(Shown(tables[0]), Is.EqualTo(new[] { "Bear: into the graveyard", "*Lightning Bolt" }));
            Assert.That(tables[1].GetQuestion(), Is.Null);
            Assert.That(tables[1].GetShownCards(), Is.Empty);
        }

        [Test]
        public void CardsThatCannotBeTakenAreSeenAsWell()
        {
            var game = WithTop(Bear, LightningBolt, Forest);
            game.Cast(0, RulesText.Instant("Look at the top three cards of your library. You may reveal a creature card from among them and put it into your hand. Put the rest on the bottom of your library in a random order."), "{G}");
            game.ResolveStack();
            var question = TableOf(game).GetQuestion();
            Assert.That(question.Look, Is.EqualTo(QuestionLook.Pictures));
            Assert.That(question.Cards.Count, Is.EqualTo(1));
            Assert.That(question.Shown.Select(s => s.Card.Name), Is.EqualTo(new[] { "Lightning Bolt", "Forest" }));
        }

        [Test]
        public void ACardOnTheTableIsNotShownAgain()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Mulldrifter"), ZoneType.Graveyard);
            game.Cast(0, RulesText.Instant("You may draw a card."), "{G}");
            game.ResolveStack();
            Assert.That(TableOf(game).GetQuestion()?.Shown ?? new ShownCard[0], Is.Empty);
        }

        [Test]
        public void AGuestSeesTheSameCards()
        {
            var game = WithTop();
            game.PutOnTop(1, Counterspell);
            game.PutOnTop(1, Bear);
            game.Main(1);
            game.Cast(1, RulesText.Instant("Scry 2."), "{G}");
            game.ResolveStack();
            var here = TableOf(game, 1);
            var remote = new RemoteTable(new TableReceiver().Read(new MessageReader(new TableSender(here, 1).Write())), _ => { });
            Assert.That(Shown(here).Length, Is.EqualTo(2));
            Assert.That(Shown(remote), Is.EqualTo(Shown(here)));
            Assert.That(remote.GetQuestion().Shown[0].Card.SeatId, Is.EqualTo(TableGame.You));
        }
    }
}

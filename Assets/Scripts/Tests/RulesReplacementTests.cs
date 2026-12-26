using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Events that are prevented or replaced, state triggers, and looking at the top of a library.</summary>
    public sealed class RulesReplacementTests
    {
        private static GameTarget At(int player) => GameTarget.Player(player);

        /// <summary>603.8: the ability waits until its last one has left the stack, instead of triggering again and again.</summary>
        [Test]
        public void AStateTriggerWaitsForItsLastOne()
        {
            var game = new TestGame().Main();
            var depths = game.Put(0, RealCards.Real("Dark Depths"), ZoneType.Hand);
            game.Submit(new PlayLand(0, depths.InstanceId));
            RulesText.Effects(game).AddCounters(depths.InstanceId, "ice", -10);
            game.Cast(0, RulesText.Instant("You gain 1 life."), "G");
            Assert.That(game.State.Stack.Count(i => i.SourceCardId == depths.InstanceId), Is.EqualTo(1));
            game.Cast(0, RulesText.Instant("You gain 1 life."), "G");
            Assert.That(game.State.Stack.Count(i => i.SourceCardId == depths.InstanceId), Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(depths.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        /// <summary>615.5: what happens because damage was prevented uses the amount that was prevented.</summary>
        [Test]
        public void PreventedDamageCanDoSomethingElse()
        {
            var game = new TestGame().Main();
            game.Put(0, RealCards.Real("Vigor"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, RulesText.Instant("This spell deals 3 damage to target creature."), "G", TestGame.On(bear));
            Assert.That(bear.DamageMarked, Is.Zero);
            Assert.That(RulesText.Stats(bear), Is.EqualTo((5, 5)));
        }

        /// <summary>615.12: damage that can't be prevented is dealt, and nothing that depends on preventing it happens.</summary>
        [Test]
        public void DamageThatCannotBePreventedIsDealt()
        {
            var game = new TestGame().Main();
            var baloth = game.Put(0, RealCards.Real("Frenzied Baloth"));
            game.Attack((baloth, At(1)));
            game.Resolve(0, RulesText.Instant("Prevent all combat damage that would be dealt this turn."), "G");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        /// <summary>614.5: a replacement effect changes an event only once, so two of them do not pass a card back and forth.</summary>
        [Test]
        public void TwoPlayersWhoTakeEachOthersDrawsDoNotGoOnForever()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1 }) game.Put(player, RealCards.Real("Notion Thief"));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToArray();
            game.Resolve(0, RulesText.Instant("Target player draws a card."), "G", At(2));
            // The player who would draw chooses which of the two applies first, and then the other one takes the card back.
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Say("P0 draws it");
            var drawn = game.State.Players.Select((p, i) => p.Hand.Count - hands[i]).ToArray();
            Assert.That(drawn, Is.EqualTo(new[] { 0, 1, 0, 0 }));
        }

        /// <summary>701.22a: look at all the cards first, then choose which go to the bottom and in which order the others stay.</summary>
        [Test]
        public void ScryShowsAllCardsAndTheKeptOnesCanBeOrdered()
        {
            var game = new TestGame().Main();
            foreach (var color in "WUB") game.PutOnTop(0, MockDecks.BasicLand(color));
            game.Resolve(0, RulesText.Instant("Scry 3."), "G");
            foreach (var name in new[] { "Swamp", "Island", "Plains" }) Assert.That(game.State.PendingChoice.Prompt, Does.Contain(name));
            game.Say("Leave it", "Put it", "Leave it", "Plains");
            Assert.That(game.Player(0).Library.Take(2).Select(c => c.Name), Is.EqualTo(new[] { "Plains", "Swamp" }));
            Assert.That(game.Player(0).Library.Last().Name, Is.EqualTo("Island"));
        }

        /// <summary>406.3: whoever may play a face-down card in exile may look at it, and nobody else.</summary>
        [Test]
        public void OnlyWhoeverMayPlayAFaceDownCardMayLookAtIt()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear, ZoneType.Library);
            game.Resolve(0, RealCards.Real("Praetor's Grasp"), "BBC", At(1));
            game.Say("Bear");
            Assert.That(Enumerable.Range(0, 4).Where(i => bear.IsKnownTo(i)), Is.EqualTo(new[] { 0 }));
        }
    }
}

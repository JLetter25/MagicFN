using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Delayed triggered abilities (rule 603.7) and effects with a time limit.</summary>
    public sealed class DelayedTriggerTests
    {
        [Test]
        public void FlickerwispReturnsTheCardAtTheNextEndStep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Flickerwisp"), "WWC");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile), "The ability still has to resolve.");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void PactOfNegationIsPaidInTheNextUpkeepOrTheGameIsLost()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame().Main(1);
                var spell = game.Cast(1, TestCards.NightsWhisper, "BB");
                game.Pass();
                game.Pass();
                game.Pass();
                game.Cast(0, Real("Pact of Negation"), "", On(spell));
                game.PassAround();
                Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That(game.State.Stack, Has.Count.EqualTo(1));
                if (pays) game.GiveMana(0, "UUCCC");
                game.PassAround();
                if (game.State.PendingChoice != null && game.State.PendingChoice.PlayerId == 0) game.Say(pays ? "Pay" : "Don't pay");
                Assert.That(game.Player(0).HasLost, Is.EqualTo(!pays));
            }
        }

        [Test]
        public void ArcaneDenialDrawsInTheNextUpkeepOfAnyone()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, TestCards.NightsWhisper, "BB");
            game.Pass();
            game.Cast(1, Real("Arcane Denial"), "UU", On(spell));
            game.PassAround();
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(hands));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
            hands = game.State.Players.Select(p => p.Hand.Count).ToList(); // One of them had to discard.
            game.ResolveStack();
            game.Choose(ChoiceType.TriggerOrder, "", 1);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            game.Say("Yes", "2");
            game.ResolveStack();
            Assert.That(game.Player(1).Hand, Has.Count.EqualTo(hands[1] + 1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hands[0] + 2));
        }

        [Test]
        public void KardurAlsoForcesCreaturesThatComeLater()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Kardur, Doomscourge"), "BRCC");
            game.ResolveStack();
            game.Main(1);
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1), "");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, GameTarget.Player(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, GameTarget.Player(2))));
        }

        [Test]
        public void HighTideCountsForEveryoneUntilTheEndOfTheTurn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("High Tide"), "U");
            var island = game.Put(0, MockDecks.BasicLand('U'));
            var forest = game.Put(0, Forest);
            game.Submit(new TapForMana(0, island.InstanceId));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.Main(1);
            var theirs = game.Put(1, MockDecks.BasicLand('U'));
            game.Submit(new TapForMana(1, theirs.InstanceId));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(1));
        }
    }
}

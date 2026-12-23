using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class TurnAndPriorityTests
    {
        [TestCase(4, 8)]
        [TestCase(3, 8)]
        [TestCase(2, 7)]
        public void OnlyTwoPlayerGamesSkipTheFirstDraw(int players, int expectedHand)
        {
            var game = new TestGame(players);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.TurnNumber, Is.EqualTo(1));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(expectedHand));

            game.AdvanceTo(TurnStep.PrecombatMain, activePlayer: 1);
            Assert.That(game.Player(1).Hand, Has.Count.EqualTo(8), "Everyone else always draws.");
        }

        [Test]
        public void StepsFollowEachOtherAndTheTurnPassesToTheNextPlayer()
        {
            var game = new TestGame();
            game.Put(0, TestGame.Bear); // Without a possible attacker the combat steps are skipped.
            game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.Attack((game.Player(0).Battlefield[0], GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.Upkeep, 1); // Nobody can act in the untap step, so the game never stops there.

            var firstTurn = game.Events.OfType<PhaseChanged>().Where(e => e.TurnNumber == 1).Select(e => e.Step);
            Assert.That(firstTurn, Is.EqualTo(new[]
            {
                TurnStep.Untap, TurnStep.Upkeep, TurnStep.Draw, TurnStep.PrecombatMain, TurnStep.BeginningOfCombat,
                TurnStep.DeclareAttackers, TurnStep.DeclareBlockers, TurnStep.CombatDamage, TurnStep.EndOfCombat,
                TurnStep.PostcombatMain, TurnStep.EndStep, TurnStep.Cleanup
            }));
            Assert.That(game.State.TurnNumber, Is.EqualTo(2));
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void WithoutAttackersThereAreNoBlocksAndNoDamage()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Events.OfType<PhaseChanged>().Select(e => e.Step),
                Has.Member(TurnStep.DeclareAttackers).And.No.Member(TurnStep.DeclareBlockers).And.No.Member(TurnStep.CombatDamage));
        }

        [Test]
        public void PriorityGoesAroundFromTheActivePlayerAndThenTheStepEnds()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.PrecombatMain, activePlayer: 2);
            foreach (var expected in new[] { 2, 3, 0, 1 })
            {
                Assert.That(game.State.PriorityPlayerId, Is.EqualTo(expected));
                Assert.That(game.State.Step, Is.EqualTo(TurnStep.PrecombatMain));
                game.Pass();
            }
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(2));
        }

        [Test]
        public void UntapAndCleanupGiveNoPriority()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.Upkeep, 1);

            // Each step's events end where the next step begins.
            var step = TurnStep.Setup;
            foreach (var gameEvent in game.Events)
            {
                if (gameEvent is PhaseChanged change) step = change.Step;
                if (gameEvent is PriorityChanged) Assert.That(step, Is.Not.EqualTo(TurnStep.Untap).And.Not.EqualTo(TurnStep.Cleanup));
            }
        }

        [Test]
        public void AStateBasedActionDuringCleanupGivesPriorityAndASecondCleanup()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.EndStep);
            var commander = game.Put(0, MockDecks.Commander("Boss", "{G}", "Bear", 2, 2, "G"), ZoneType.Hand, isCommander: true);
            game.PassAround();

            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.DiscardToHandSize));
            while (game.State.PendingChoice.Type == ChoiceType.DiscardToHandSize)
            {
                game.Choose(game.State.PendingChoice.Options.Count - 1);
            }
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CommanderReturn));
            game.Choose(0);

            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Command));
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.Cleanup));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));

            game.PassAround();
            Assert.That(game.Events.OfType<PhaseChanged>().Count(e => e.Step == TurnStep.Cleanup), Is.EqualTo(2));
            Assert.That(game.State.TurnNumber, Is.EqualTo(2));
        }

        [Test]
        public void HandIsDiscardedToSevenAndDamageWearsOffInCleanup()
        {
            var game = new TestGame();
            var bear = game.Put(3, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep);
            bear.DamageMarked = 1;
            game.PassAround();

            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.DiscardToHandSize));
            game.Choose(3);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(7));
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(1));
            Assert.That(bear.DamageMarked, Is.Zero);
        }

        [Test]
        public void OnlyTheHolderOfPriorityCanAct()
        {
            var game = new TestGame();
            game.AssertRejected(new PassPriority(1), "waiting for P0");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).Single(), Is.TypeOf<Concede>());
        }

        [Test]
        public void ActingMeansThatEveryoneHasToPassAgain()
        {
            var game = new TestGame();
            var elf = game.Put(1, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1, "{T}: Add {G}."));
            game.Pass();
            game.Submit(new TapForMana(1, elf.InstanceId));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
            for (var i = 0; i < 3; i++) game.Pass();

            Assert.That(game.State.Step, Is.EqualTo(TurnStep.Upkeep));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0), "P0 passed before P1 acted, so P0 is asked again.");
        }

        [Test]
        public void OneLandPerTurnAndOnlyInYourOwnMainPhase()
        {
            var game = new TestGame();
            game.AssertRejected(new PlayLand(0, game.Player(0).Hand[0].InstanceId), "main phase");
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.CountActions<PlayLand>(0), Is.EqualTo(8));

            game.Submit(new PlayLand(0, game.Player(0).Hand[0].InstanceId));
            Assert.That(game.Player(0).Battlefield, Has.Count.EqualTo(1));
            Assert.That(game.CountActions<PlayLand>(0), Is.Zero);
            game.AssertRejected(new PlayLand(0, game.Player(0).Hand[0].InstanceId), "already played a land");

            game.Pass();
            game.AssertRejected(new PlayLand(1, game.Player(1).Hand[0].InstanceId), "main phase");
        }

        [Test]
        public void UnspentManaIsLostWhenTheStepEnds()
        {
            var game = new TestGame();
            game.GiveMana(0, "GG");
            game.PassAround();
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void PermanentsUntapOnlyInTheirControllersUntapStep()
        {
            var game = new TestGame();
            var mine = game.Put(0, TestGame.Forest);
            var theirs = game.Put(1, TestGame.Forest);
            mine.IsTapped = theirs.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(theirs.IsTapped, Is.False);
            Assert.That(mine.IsTapped, Is.True);
        }

        [Test]
        public void ConcedingSkipsThePlayerInPriorityAndTurnOrder()
        {
            var game = new TestGame();
            game.Submit(new Concede(1)); // Allowed although P0 has priority.
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));
            game.Pass();
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(game.State.TurnNumber, Is.EqualTo(2));
            game.AssertRejected(new PassPriority(1), "no longer in the game");
        }

        [Test]
        public void WhenTheLastPlayerToPassConcedesTheStepStillEnds()
        {
            var game = new TestGame();
            for (var i = 0; i < 3; i++) game.Pass();
            game.Submit(new Concede(3));
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.Draw));
        }

        [Test]
        public void ATurnGoesOnWhenItsPlayerLeaves()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.PrecombatMain);
            game.Submit(new Concede(0));
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.PrecombatMain));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void TheLastPlayerStandingWins()
        {
            var game = new TestGame();
            game.Submit(new Concede(0));
            game.Submit(new Concede(2));
            Assert.That(game.State.IsGameOver, Is.False);
            game.Submit(new Concede(1));

            Assert.That(game.State.IsGameOver, Is.True);
            Assert.That(game.State.WinnerId, Is.EqualTo(3));
            Assert.That(game.LastEvent<GameEnded>().WinnerId, Is.EqualTo(3));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 3), Is.Empty);
            game.AssertRejected(new PassPriority(3), "over");
        }
    }
}

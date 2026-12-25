using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Endless loops must end the game with an explanation, because otherwise Unity would freeze.</summary>
    public sealed class LoopGuardTests
    {
        private static CardDefinition EndlessLife => MockDecks.Card("Endless Life", "{G}", "Enchantment", "Whenever you gain life, you gain 1 life.");
        private static CardDefinition Healing => MockDecks.Card("Healing", "{G}", "Instant", "You gain 1 life.");

        /// <summary>Does the same thing over and over again.</summary>
        private sealed class EndlessResolver : IEffectResolver
        {
            private readonly Func<IGameEffects, ChoiceRequest> _step;

            public EndlessResolver(Func<IGameEffects, ChoiceRequest> step) => _step = step;

            public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game)
            {
                while (true)
                {
                    var request = _step(game);
                    if (request != null) yield return request;
                }
            }
        }

        private static TestGame Create(Action<GameLimits> change, IEffectResolver effects = null)
        {
            var options = new GameOptions { AutoAssignDamage = true };
            change(options.Limits);
            return new TestGame(options: options, effects: effects).Main();
        }

        private static void AssertStopped(TestGame game, string limit, int value)
        {
            var trip = game.Events.OfType<LoopGuardTripped>().Single();
            Assert.That(trip.Limit, Is.EqualTo(limit));
            Assert.That(trip.Value, Is.EqualTo(value));
            Assert.That(trip.Diagnostics, Does.Contain("Stopped after " + value).And.Contain("Turn"));
            Assert.That(game.State.IsGameOver, Is.True);
            Assert.That(game.Events.OfType<GameEnded>().Single().WinnerId, Is.Null, "Nobody wins an endless loop.");
            Assert.That(game.Engine.SubmitAction(new PassPriority(0)).Error, Does.Contain("over"));
        }

        /// <summary>A program with a mistake in one card.</summary>
        private sealed class BrokenResolver : IEffectResolver
        {
            private readonly CardEffectResolver _others = new CardEffectResolver();

            public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game)
            {
                if (item.Name == "Broken") throw new InvalidOperationException("This card is broken.");
                foreach (var request in _others.Resolve(item, game)) yield return request;
            }
        }

        [Test]
        public void AMistakeInOneCardDoesNotEndTheGame()
        {
            var broken = MockDecks.Card("Broken", "{G}", "Instant", "You gain 1 life.");
            var test = new TestGame(2, new BrokenResolver(), options: new GameOptions { SkipsFaults = true }).Main();
            var table = new TableGame(test.Engine);
            var card = test.Resolve(0, broken, "G");
            Assert.That((card.Zone, test.State.Stack.Count, test.State.Decision, test.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 0, DecisionType.Priority, 40)));
            Assert.That(test.Events.OfType<FaultSkipped>().Single().Name, Is.EqualTo("Broken"));
            Assert.That(table.TakeNotice(), Does.StartWith("Broken did not work"));
            Assert.That(table.TakeNotice(), Is.Null);
            Assert.That(table.LastFault, Is.TypeOf<InvalidOperationException>());

            test.Resolve(0, Healing, "G");
            Assert.That(test.Player(0).Life, Is.EqualTo(41), "The next card works again.");
            Assert.Throws<InvalidOperationException>(() => new TestGame(2, new BrokenResolver()).Main().Resolve(0, broken, "G"), "Tests have to find such mistakes.");
        }

        [Test]
        public void ATriggerThatSetsItselfOffForeverEndsTheGame()
        {
            var game = Create(l => l.TriggersPerTurn = 25);
            game.Put(0, EndlessLife);
            game.Cast(0, Healing, "G");
            for (var i = 0; i < 1000 && !game.State.IsGameOver; i++) game.Pass();
            AssertStopped(game, nameof(GameLimits.TriggersPerTurn), 25);
            Assert.That(game.Player(0).Life, Is.InRange(60, 70), "Everything before the stop really happened.");
        }

        [Test]
        public void TheDefaultLimitsStopItAsWell()
        {
            var game = Create(l => { });
            game.Put(0, EndlessLife);
            game.Cast(0, Healing, "G");
            for (var i = 0; i < 20000 && !game.State.IsGameOver; i++) game.Pass();
            AssertStopped(game, nameof(GameLimits.TriggersPerTurn), new GameLimits().TriggersPerTurn);
        }

        [Test]
        public void ANewTurnStartsCountingTriggersFromZero()
        {
            var game = Create(l => l.TriggersPerTurn = 3);
            game.Put(0, MockDecks.Card("Garden", "{G}", "Enchantment", "At the beginning of each upkeep, you gain 1 life."));
            for (var i = 0; i < 6; i++) game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
            Assert.That(game.Events.OfType<LoopGuardTripped>(), Is.Empty);
        }

        /// <summary>
        /// Each creature keeps the others alive, and has just enough damage to die as soon as the one before it
        /// is gone. So every round of state-based actions kills exactly one.
        /// </summary>
        [TestCase(10, false)]
        [TestCase(3, true)]
        public void StateBasedActionsStopAfterTooManyRounds(int limit, bool isStopped)
        {
            const int count = 6;
            var game = Create(l => l.StateBasedActionRounds = limit);
            for (var i = 0; i < count; i++)
            {
                var card = game.Put(0, MockDecks.Creature("Link " + i, "{G}", "Wall", 0, 1, "Other creatures you control get +0/+1."));
                card.DamageMarked = count - i;
            }
            game.Pass();

            if (isStopped) AssertStopped(game, nameof(GameLimits.StateBasedActionRounds), limit);
            else Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(count));
        }

        [Test]
        public void EndlessRecalculationIsStopped()
        {
            var bearId = 0;
            var game = Create(l => l.Recalculations = 100, new EndlessResolver(g =>
            {
                g.AddCounters(bearId, CounterType.PlusOnePlusOne, 1);
                return g.State.GetCard(bearId).Power > 0 ? null : throw new InvalidOperationException();
            }));
            bearId = game.Put(0, TestGame.Bear).InstanceId;
            game.Resolve(0, Healing, "G");
            AssertStopped(game, nameof(GameLimits.Recalculations), 100);
        }

        [Test]
        public void AnEffectThatNeverFinishesIsStopped()
        {
            var game = Create(l => l.StepsPerAction = 100, new EndlessResolver(g => new ChoiceRequest(ChoiceType.YesOrNo, 0, "Again?", new[] { new ChoiceOption("Yes") })));
            game.Resolve(0, Healing, "G");
            AssertStopped(game, nameof(GameLimits.StepsPerAction), 100);
        }

        [Test]
        public void TokensCannotFillTheMemory()
        {
            var game = Create(l => l.Permanents = 30);
            game.Resolve(0, MockDecks.Card("Swarm", "{G}", "Sorcery", "Create ten 1/1 white Soldier creature tokens."), "G");
            Assert.That(game.State.Battlefield.Count(), Is.EqualTo(10));
            var doubler = MockDecks.Card("Doubler", "{G}", "Enchantment", "If one or more tokens would be created under your control, twice that many of those tokens are created instead.");
            for (var i = 0; i < 3; i++) game.Put(0, doubler);
            game.Resolve(0, MockDecks.Card("Swarm", "{G}", "Sorcery", "Create ten 1/1 white Soldier creature tokens."), "G");
            AssertStopped(game, nameof(GameLimits.Permanents), 30);
        }
    }
}

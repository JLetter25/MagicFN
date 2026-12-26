using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>What everybody did in numbers.</summary>
    public sealed class StatsTests
    {
        private static TableEventRecorder Listen(TestGame game, int viewer = 0)
        {
            var recorder = new TableEventRecorder(viewer);
            foreach (var e in game.Events) recorder.Listen(e, game.State);
            return recorder;
        }

        private static PlayerStats Count(TestGame game, int player) => Listen(game).GetStats(game.State).Game[player];

        [Test]
        public void SpellsCreaturesTokensAndDrawsAreCounted()
        {
            var game = new TestGame(2).Main();
            game.Events.Clear();
            game.Cast(0, Bear, "GG");
            game.ResolveStack();
            game.Cast(0, RaiseTheAlarm, "WW");
            game.ResolveStack();
            game.Cast(0, RulesText.Instant("Draw two cards."), "{G}");
            game.ResolveStack();
            game.Pass();
            Assert.That(Count(game, 0).Describe(), Is.EqualTo("2 cards drawn, 3 spells cast, 1 creature cast, 2 tokens made"));
            Assert.That(Count(game, 1).Describe(), Is.Empty);
        }

        [Test]
        public void DamageCountsForBothSides()
        {
            var game = new TestGame(2);
            var (attacker, other) = (game.Put(0, Bear), game.Put(0, Bear));
            var blocker = game.Put(1, Bear);
            game.Main();
            game.Events.Clear();
            game.Attack((attacker, GameTarget.Player(1)), (other, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(blocker.InstanceId, attacker.InstanceId) }));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Count(game, 0).Describe(), Is.EqualTo("2 damage to players, 2 damage to permanents, 1 creature lost"));
            Assert.That(Count(game, 1).Describe(), Is.EqualTo("2 damage to permanents, 2 damage taken, 1 creature lost"));
        }

        [Test]
        public void TheOpeningHandIsNotDrawn()
        {
            var game = new TestGame(2);
            Assert.That(Count(game, 0)[StatKind.CardsDrawn] + Count(game, 1)[StatKind.CardsDrawn], Is.LessThan(3));
        }

        [Test]
        public void ATurnEndsWithItsNumbers()
        {
            var game = new TestGame(2).Main();
            game.Events.Clear();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var recorder = Listen(game);
            var ends = recorder.Take().Where(e => e.Kind == TableEventKind.TurnEnds).ToList();
            Assert.That(ends.Select(e => (e.PlayerId, e.Text)), Is.EqualTo(new[] { (1, "1 card drawn") }));
            var story = new TableStory(0, id => "P" + id);
            story.Add(ends);
            Assert.That(story.Lines.Single().Text, Is.EqualTo("P1's turn in numbers: 1 card drawn"));
            var stats = recorder.GetStats(game.State);
            Assert.That((stats.LastTurn[1][StatKind.CardsDrawn], stats.Turn[1][StatKind.CardsDrawn], stats.Game[1][StatKind.CardsDrawn]), Is.EqualTo((1, 0, 1)));
        }

        /// <summary>Nothing is lost or counted twice in whole games, and a guest gets the same numbers, from their own seat.</summary>
        [Test]
        public void TheNumbersOfWholeGamesFit([Range(2, 4)] int players)
        {
            var engine = new GameEngine(70 + players, MockDecks.CreateSeats(players));
            var draws = new int[players];
            engine.EventRaised += e => { if (e is CardDrawn drawn) draws[drawn.PlayerId]++; };
            var tables = TableGame.CreateShared(engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() });
            var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
            for (var i = 0; i < 20000 && !engine.State.IsGameOver; i++) tables[0].Submit(bots[engine.State.DecisionPlayerId].Choose(engine.State));
            Assert.That(engine.State.IsGameOver, Is.True);

            var stats = tables[0].GetStats().Game;
            Assert.That(stats.Select(s => s[StatKind.CardsDrawn]), Is.EqualTo(draws));
            Assert.That(stats.Sum(s => s[StatKind.DamageToPlayers]), Is.EqualTo(stats.Sum(s => s[StatKind.DamageTaken])).And.GreaterThan(0));
            Assert.That(stats.All(s => s[StatKind.CreaturesCast] <= s[StatKind.SpellsCast]), Is.True);

            var remote = new RemoteTable(new TableReceiver().Read(new MessageReader(new TableSender(tables[1], 1).Write())), _ => { });
            for (var i = 0; i < players; i++) Assert.That(remote.GetStats().Game[i].Describe(), Is.EqualTo(stats[(i + 1) % players].Describe()));
        }
    }
}

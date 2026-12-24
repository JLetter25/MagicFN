using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Opening hands, and whole games played by simple bots with the mock decks.</summary>
    public sealed class FullGameTests
    {
        [Test]
        public void TheFirstMulliganIsFreeAndLaterOnesCostACardEach()
        {
            var engine = new GameEngine(5, MockDecks.CreateSeats(4), new GameOptions { StartingPlayerId = 2 });
            engine.Start();
            var state = engine.State;
            void Choose(int option) => Assert.That(engine.SubmitAction(
                new ResolveChoice(state.DecisionPlayerId, state.PendingChoice.Id, option)).IsAccepted, Is.True);

            Assert.That(state.DecisionPlayerId, Is.EqualTo(2), "Decisions start with the starting player.");
            var firstHand = state.GetPlayer(2).Hand.ToList();
            Choose(1);
            for (var i = 0; i < 3; i++) Choose(0);
            Assert.That(state.DecisionPlayerId, Is.EqualTo(2));
            Assert.That(state.GetPlayer(2).Hand, Has.Count.EqualTo(7).And.Not.EquivalentTo(firstHand));

            Choose(1);
            Choose(0);
            Assert.That(state.PendingChoice.Type, Is.EqualTo(ChoiceType.PutCardOnBottom));
            var card = state.GetCard(state.PendingChoice.Options[3].CardId.Value);
            Choose(3);

            Assert.That(state.GetPlayer(2).Hand, Has.Count.EqualTo(6));
            Assert.That(state.GetPlayer(2).Library.Last(), Is.SameAs(card));
            Assert.That(state.TurnNumber, Is.EqualTo(1));
            Assert.That(state.ActivePlayerId, Is.EqualTo(2));
        }

        [Test]
        public void MulligansEndWhenNoCardsWouldBeLeft()
        {
            var engine = new GameEngine(5, MockDecks.CreateSeats(2), new GameOptions { StartingPlayerId = 0 });
            engine.Start();
            engine.SubmitAction(new ResolveChoice(0, engine.State.PendingChoice.Id, 0));
            while (engine.State.PendingChoice.Options.Count == 2)
            {
                engine.SubmitAction(new ResolveChoice(1, engine.State.PendingChoice.Id, 1));
            }
            Assert.That(engine.State.GetPlayer(1).MulligansTaken, Is.EqualTo(7), "Between two players, each mulligan costs a card.");
        }

        [Test]
        public void ATinyDeckCannotOweMoreCardsThanItsHandHolds()
        {
            var seats = new[] { new PlayerSeat("Tiny", new CardDefinition[0], new[] { TestGame.Forest, TestGame.Bear }), MockDecks.CreateSeat(0, "Other") };
            var engine = new GameEngine(5, seats, new GameOptions { StartingPlayerId = 0 });
            engine.Start();
            var state = engine.State;
            void Choose(int option) => engine.SubmitAction(new ResolveChoice(state.DecisionPlayerId, state.PendingChoice.Id, option));

            for (var i = 0; i < 4; i++) Choose(state.DecisionPlayerId == 0 ? 1 : 0);
            while (state.PendingChoice != null) Choose(0);
            Assert.That(state.WinnerId, Is.EqualTo(1), "The tiny deck could not draw seven cards.");
        }

        [Test]
        public void InvalidSetupsAreRefused()
        {
            Assert.That(() => new GameEngine(1, MockDecks.CreateSeats(1)), Throws.ArgumentException);
            Assert.That(() => new GameEngine(1, MockDecks.CreateSeats(5)), Throws.ArgumentException);
            Assert.That(() => new GameEngine(1, MockDecks.CreateSeats(2), new GameOptions { StartingPlayerId = 2 }), Throws.ArgumentException);
        }

        [Test]
        public void TheEngineRunsWithoutAnyListener()
        {
            // On another thread, because the bug this guards against was an endless loop that froze Unity.
            var engine = new GameEngine(1, MockDecks.CreateSeats(2));
            Assert.That(Task.Run(engine.Start).Wait(5000), Is.True);
            Assert.That(engine.State.Decision, Is.EqualTo(DecisionType.Choice));
        }

        [Test]
        public void AListenerMayActFromInsideAnEvent()
        {
            var engine = new GameEngine(1, MockDecks.CreateSeats(2));
            var sequence = new List<int>();
            engine.EventRaised += e =>
            {
                sequence.Add(e.Sequence);
                if (e is ChoiceRequested request) engine.SubmitAction(new ResolveChoice(request.Choice.PlayerId, request.Choice.Id, 0));
            };
            engine.Start();
            Assert.That(engine.State.Step, Is.EqualTo(TurnStep.Upkeep));
            Assert.That(sequence, Is.EqualTo(Enumerable.Range(1, sequence.Count)), "Events arrive once each and in order.");
        }

        [TestCase(4, 11)]
        [TestCase(4, 12)]
        [TestCase(3, 13)]
        [TestCase(2, 14)]
        public void SensibleBotsFinishAGame(int players, int seed)
        {
            var engine = new GameEngine(seed, MockDecks.CreateSeats(players));
            engine.Start();
            Play(engine, new Random(seed), ChooseSensibly, 60000);

            Assert.That(engine.State.IsGameOver, Is.True, $"Still running on turn {engine.State.TurnNumber}.");
            Assert.That(engine.State.TurnNumber, Is.GreaterThan(players * 3));
            Assert.That(engine.Log, Has.Some.Contains("from the command zone").And.Some.Contains("deals"));
        }

        [Test]
        public void RandomPlayNeverBreaksTheGame([Range(1, 8)] int seed)
        {
            var engine = new GameEngine(seed, MockDecks.CreateSeats(2 + seed % 3));
            engine.Start();
            Play(engine, new Random(seed), (_, actions, random) => actions[random.Next(actions.Count)], 2500);
        }

        /// <summary>Lands of all colors, so that nearly everything gets cast.</summary>
        [Test]
        public void CreatureTypeDecksCanBePlayed([Range(21, 24)] int seed)
        {
            var library = CreatureTypeTests.Deck.SelectMany(c => Enumerable.Repeat(c, 2)).Concat(Enumerable.Repeat(CreatureTypeTests.CavernOfSouls, 4))
                .Concat("WUBRG".SelectMany(c => Enumerable.Repeat(MockDecks.BasicLand(c), 7))).ToList();
            var engine = new GameEngine(seed, Enumerable.Range(0, 2 + seed % 3).Select(i => new PlayerSeat("P" + i, new[] { CreatureTypeTests.Morophon }, library)).ToList());
            engine.Start();
            Play(engine, new Random(seed), ChooseSensibly, 4000);
            Assert.That(engine.Log, Has.Some.Contains(" chooses ").And.None.Contains("Loop guard"));
        }

        [Test]
        public void ReplayingTheSameActionsGivesTheSameGame()
        {
            var original = new GameEngine(77, MockDecks.CreateSeats(4));
            original.Start();
            var actions = Play(original, new Random(77), ChooseSensibly, 3000);

            var replay = new GameEngine(77, MockDecks.CreateSeats(4));
            replay.Start();
            foreach (var action in actions) Assert.That(replay.SubmitAction(action).IsAccepted, Is.True);
            Assert.That(replay.Log, Is.EqualTo(original.Log));

            var other = new GameEngine(78, MockDecks.CreateSeats(4));
            other.Start();
            Assert.That(other.State.GetPlayer(0).Hand.Select(c => c.InstanceId),
                Is.Not.EqualTo(new GameEngineProbe(77).FirstHand), "Another seed should shuffle differently.");
        }

        private sealed class GameEngineProbe
        {
            public GameEngineProbe(int seed)
            {
                var engine = new GameEngine(seed, MockDecks.CreateSeats(4));
                engine.Start();
                FirstHand = engine.State.GetPlayer(0).Hand.Select(c => c.InstanceId).ToList();
            }

            public List<int> FirstHand { get; }
        }

        private delegate GameAction Bot(GameState state, IReadOnlyList<GameAction> actions, Random random);

        /// <summary>Plays until the game ends or the limit is reached, and checks the state all the way.</summary>
        private static List<GameAction> Play(GameEngine engine, Random random, Bot bot, int maximumActions)
        {
            var state = engine.State;
            var cardCount = CountRealCards(state);
            var played = new List<GameAction>();
            while (!state.IsGameOver && played.Count < maximumActions)
            {
                var actions = LegalActionGenerator.GetLegalActions(state, state.DecisionPlayerId).Where(a => !(a is Concede) && !IsCancel(state, a)).ToList();
                Assert.That(actions, Is.Not.Empty, $"Nobody can continue: {state.Decision} in {state.Step}.");
                var action = bot(state, actions, random);
                var result = engine.SubmitAction(action);
                Assert.That(result.Error, Is.Null, action.GetType().Name + " was offered but refused.");
                played.Add(action);
                if (played.Count % 10 == 0) CheckState(state, cardCount);
            }
            CheckState(state, cardCount);
            return played;
        }

        /// <summary>Taking back a spell leads nowhere, and a bot could do it forever.</summary>
        private static bool IsCancel(GameState state, GameAction action) =>
            action is ResolveChoice choice && state.PendingChoice.Options[choice.OptionIndex].IsCancel;

        private static int CountRealCards(GameState state) => state.Cards.Count(c => !c.IsToken);

        /// <summary>Every card must be in exactly the place that it says it is in.</summary>
        private static void CheckState(GameState state, int cardCount)
        {
            Assert.That(CountRealCards(state), Is.EqualTo(cardCount));
            var located = new HashSet<int>(state.Stack.Where(i => i.Kind == StackItemKind.Spell).Select(i => i.SourceCardId));
            var total = located.Count;
            foreach (var player in state.Players)
            {
                foreach (ZoneType zone in Enum.GetValues(typeof(ZoneType)))
                {
                    if (zone == ZoneType.Stack) continue;
                    foreach (var card in player.GetZone(zone))
                    {
                        if (card.Zone != zone || card.HasLeftGame) Assert.Fail($"{card} is listed in {zone} but says {card.Zone}.");
                        if ((zone == ZoneType.Battlefield ? card.ControllerId : card.OwnerId) != player.PlayerId) Assert.Fail($"{card} is with the wrong player.");
                        located.Add(card.InstanceId);
                        total++;
                    }
                }
            }
            Assert.That(total, Is.EqualTo(located.Count), "A card is in two places.");
            Assert.That(located.Count, Is.EqualTo(state.Cards.Count(c => !c.HasLeftGame)), "A card is missing.");
            if (!state.IsGameOver) Assert.That(state.GetPlayer(state.DecisionPlayerId).HasLost, Is.False);
        }

        /// <summary>Plays lands, taps for what it can afford, casts everything, and attacks with everything.</summary>
        private static GameAction ChooseSensibly(GameState state, IReadOnlyList<GameAction> actions, Random random)
        {
            GameAction Pick(IEnumerable<GameAction> from)
            {
                var list = from.ToList();
                return list.Count == 0 ? null : list[random.Next(list.Count)];
            }

            if (state.Decision == DecisionType.Choice) return actions[0];
            if (state.Decision == DecisionType.DeclareAttackers)
            {
                var most = actions.Cast<DeclareAttackers>().Max(a => a.Attacks.Count);
                return Pick(actions.Where(a => ((DeclareAttackers)a).Attacks.Count == most));
            }
            if (state.Decision == DecisionType.DeclareBlockers) return Pick(actions);

            var player = state.GetPlayer(state.DecisionPlayerId);
            var action = Pick(actions.Where(a => a is PlayLand)) ?? Pick(actions.Where(a => a is CastSpell));
            if (action != null) return action;

            var isMyMainPhase = state.ActivePlayerId == player.PlayerId && state.Step.IsMainPhase() && state.Stack.Count == 0;
            var taps = actions.OfType<TapForMana>().ToList();
            var available = player.ManaPool.Total + taps.Select(t => t.CardId).Distinct().Count();
            var canAffordSomething = player.Hand.Concat(player.CommandZone).Any(card => card.Face.ManaCost != null &&
                CostOf(card.Definition.ManaCost) + (card.Zone == ZoneType.Command && player.CommanderTaxByCardId.TryGetValue(card.InstanceId, out var tax) ? tax : 0) <= available);
            return isMyMainPhase && canAffordSomething && taps.Count > 0 ? Pick(taps) : new PassPriority(player.PlayerId);
        }

        private static int CostOf(string manaCost) => manaCost.Split('{', '}').Where(s => s.Length > 0)
            .Sum(s => int.TryParse(s, out var number) ? number : 1);
    }
}

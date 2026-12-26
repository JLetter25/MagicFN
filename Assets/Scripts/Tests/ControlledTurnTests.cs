using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Rule 724: one player makes the decisions of another one during their turn, in the engine and at the table.</summary>
    public sealed class ControlledTurnTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);

        /// <summary>One player will control the next turn of another one.</summary>
        private static void TakeTurn(TestGame game, int player, int from)
        {
            while (game.State.DecisionPlayerId != player) game.Pass();
            game.Resolve(player, Instant("You control target player during that player's next turn."), "G", At(from));
        }

        private static (int Active, int Asked, int Decider) Who(TestGame game) => (game.State.ActivePlayerId, game.State.DecisionPlayerId, game.State.DeciderId);

        // ---------------------------------------------------------------- The rules

        [Test]
        public void MindslaverGivesYouTheirWholeNextTurn()
        {
            var game = new TestGame(3).Main();
            var slaver = game.Put(0, Real("Mindslaver"));
            game.GiveMana(0, "CCCC");
            game.Use(0, slaver, "control target player", At(2));
            game.ResolveStack();
            Assert.That(slaver.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Who(game), Is.EqualTo((1, 1, 1)), "It is about another turn.");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(Who(game), Is.EqualTo((2, 2, 0)), "They are still the active player (724.3).");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Who(game), Is.EqualTo((2, 2, 0)));
            game.Pass();
            Assert.That((game.State.DecisionPlayerId, game.State.DeciderId), Is.EqualTo((0, 0)), "Everybody else goes on deciding for themselves (724.8).");
            game.Pass();
            Assert.That((game.State.DecisionPlayerId, game.State.DeciderId), Is.EqualTo((1, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(Who(game), Is.EqualTo((2, 2, 2)), "Only one turn.");
        }

        [Test]
        public void TheirOwnCardsAndManaAreUsed()
        {
            var game = new TestGame(2).Main();
            TakeTurn(game, 0, 1);
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var card = game.Put(1, Sorcery("Draw two cards, then discard a card."), ZoneType.Hand);
            game.GiveMana(1, "GG");
            game.Submit(new CastSpell(1, card.InstanceId));
            Assert.That(game.State.Stack.Single().ControllerId, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId, game.State.DeciderId), Is.EqualTo((DecisionType.Choice, 1, 0)));
            game.Choose(0);
            game.Attack((bear, At(0)));
            Assert.That(game.State.Combat.Attackers.Single().DefendingPlayerId, Is.EqualTo(0));
        }

        [Test]
        public void TheLastEffectCounts()
        {
            var game = new TestGame(3).Main();
            TakeTurn(game, 0, 1);
            TakeTurn(game, 2, 1);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(2), "724.1a");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(1), "The other one is over as well.");
        }

        [Test]
        public void ATurnThatIsSkippedDoesNotCount()
        {
            var game = new TestGame(2).Main();
            Effects(game).SkipNext(1, null, 1);
            TakeTurn(game, 0, 1);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(0), "724.1b");
        }

        [Test]
        public void YouCanControlYourself()
        {
            var game = new TestGame(3).Main();
            TakeTurn(game, 1, 0);
            TakeTurn(game, 0, 0);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Who(game), Is.EqualTo((0, 0, 0)), "724.9");
        }

        [Test]
        public void EmrakulGivesThemTheTurnAfterThat()
        {
            var game = new TestGame(3).Main();
            game.Cast(0, Real("Emrakul, the Promised End"), "CCCCCCCCCCCCC");
            if (game.State.PendingChoice != null) game.Say("P1");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Who(game), Is.EqualTo((1, 1, 0)));
            var turn = game.State.TurnNumber;
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That((game.State.TurnNumber, Who(game)), Is.EqualTo((turn + 1, (1, 1, 1))));
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SecretOfBloodbendingIsOnlyForCombatWithoutTheCost(bool isPaid)
        {
            var game = new TestGame(2).Main();
            var secret = game.Put(0, Real("Secret of Bloodbending"), ZoneType.Hand);
            game.GiveMana(0, isPaid ? "UUUUCCCCCCCCCC" : "UUUU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(s => s.CardId == secret.InstanceId).First());
            if (game.State.PendingChoice != null) game.Say(game.Options.FirstOrDefault(o => o.StartsWith(isPaid ? "Additional" : "Normally")) ?? "P1");
            if (game.State.PendingChoice != null) game.Say("P1");
            game.ResolveStack();
            Assert.That(secret.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(isPaid ? 0 : 1));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.GetDecider(1), Is.EqualTo(isPaid ? 0 : 1));
        }

        [Test]
        public void ItEndsWhenThePlayerWhoDecidesLeaves()
        {
            var game = new TestGame(3).Main();
            TakeTurn(game, 0, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(Who(game), Is.EqualTo((1, 1, 0)));
            game.Submit(new Concede(0));
            Assert.That(Who(game), Is.EqualTo((1, 1, 1)), "800.4a");
        }

        [Test]
        public void TheControlledPlayerCanStillConcede()
        {
            var game = new TestGame(3).Main();
            TakeTurn(game, 0, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Submit(new Concede(1));
            Assert.That((game.Player(1).HasLost, game.State.IsGameOver), Is.EqualTo((true, false)), "724.6");
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(Who(game), Is.EqualTo((2, 2, 2)));
        }

        [Test]
        public void WhoeverControlsAPlayerSeesWhatTheySee()
        {
            var game = new TestGame(3).Main(1);
            var secret = game.PutOnTop(1, Bear);
            game.Resolve(1, Sorcery("Manifest the top card of your library."), "G");
            Assert.That((secret.IsFaceDown, secret.IsKnownTo(0), secret.IsKnownTo(1)), Is.EqualTo((true, false, true)));
            TakeTurn(game, 0, 1);
            Assert.That(secret.IsKnownTo(0), Is.False, "Not yet.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((secret.IsKnownTo(0), secret.IsKnownTo(2)), Is.EqualTo((true, false)), "724.4");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(secret.IsKnownTo(0), Is.False);
        }

        // ---------------------------------------------------------------- At the table

        /// <summary>Whoever is asked for a card to discard at the end of a turn takes the first one.</summary>
        private static void Wait(IEnumerable<TableGame> tables, System.Func<bool> until)
        {
            for (var i = 0; i < 3000 && !until(); i++)
            {
                foreach (var table in tables)
                {
                    if (table.YourDecision == DecisionType.Choice) table.Submit(table.GetActions()[0]);
                    else table.Tick(0.1f);
                }
            }
            Assert.That(until(), Is.True, "The game did not get there.");
        }

        /// <summary>You are in your main phase and will control the next turn of the second player.</summary>
        private static TestGame CreateControlled(int players = 2)
        {
            var game = new TestGame(players).Main();
            TakeTurn(game, 0, 1);
            game.Put(1, Forest, ZoneType.Hand);
            game.Put(1, Bear);
            return game;
        }

        [Test]
        public void YouPlayTheTurnOfABotWithItsCards()
        {
            var game = CreateControlled();
            var table = new TableGame(game.Engine);
            Wait(new[] { table }, () => table.IsWaitingForYou);
            Assert.That((table.NearSeat, table.GetView().Seats[1].Hand.Any(c => c.IsFaceUp)), Is.EqualTo((0, false)));
            Assert.That(table.GetView().Seats[1].Details, Does.Contain("P0 controls the next turn"));
            table.MainButton.Press();
            Wait(new[] { table }, () => table.IsWaitingForYou && game.State.ActivePlayerId == 1);

            var view = table.GetView();
            Assert.That((table.NearSeat, view.NearSeat, view.Seats[1].Hand.All(c => c.IsFaceUp), view.Seats[1].IsDeciding, view.Seats[0].IsDeciding), Is.EqualTo((1, 1, true, false, true)));
            Assert.That(view.Seats[1].Details, Does.Contain("Controlled by P0"));
            Assert.That(table.Prompt, Is.EqualTo("You control P1 this turn. You can still play a land. Click a glowing card to play it."));
            var layout = new TableLayout(view, 16);
            Assert.That(layout.Cards.Where(c => c.Card.Zone == ZoneType.Hand && !c.Card.IsPile).Select(c => c.Card.SeatId).Distinct(), Is.EqualTo(new[] { 1 }), "Their hand lies in front of you.");
            var own = layout.Cards.Single(c => c.Card.Zone == ZoneType.Hand && c.Card.IsPile).Card;
            Assert.That((own.SeatId, own.Count, view.Seats[0].DescribePile(ZoneType.Hand, true).Text), Is.EqualTo((0, game.Player(0).Hand.Count, "Your hand")), "Yours can be looked through.");
            var land = view.Seats[1].Hand.First(c => c.Name == "Forest");
            var before = game.Player(1).Battlefield.Count;
            Assert.That(table.Submit(table.GetActions(land).First()).IsAccepted, Is.True);
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(before + 1));

            Wait(new[] { table }, () => table.IsWaitingForYou);
            Assert.That(table.MainButton.Text, Is.EqualTo("Go to Combat"));
            table.MainButton.Press();
            Wait(new[] { table }, () => table.IsWaitingForYou);
            Assert.That((table.YourDecision, table.Picks.IsAttack), Is.EqualTo((DecisionType.DeclareAttackers, true)));
            table.Pick(table.GetView().Seats[1].FrontRow.Single());
            table.MainButton.Press();
            Wait(new[] { table }, () => game.State.Step == TurnStep.PostcombatMain || game.State.ActivePlayerId == 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "Their creature has attacked you, because you wanted that.");

            Wait(new[] { table }, () => table.IsWaitingForYou && game.State.ActivePlayerId == 0);
            Assert.That((table.NearSeat, table.GetView().Seats[1].Hand.Any(c => c.IsFaceUp)), Is.EqualTo((0, false)));
        }

        [Test]
        public void EverybodyReadsWhoDecides()
        {
            var game = CreateControlled(3);
            var tables = TableGame.CreateShared(game.Engine, Enumerable.Range(0, 3).ToDictionary(i => i, _ => new TablePace()));
            Wait(tables.Values, () => tables[0].IsWaitingForYou);
            tables[0].MainButton.Press();
            Wait(tables.Values, () => game.State.ActivePlayerId == 1 && game.State.Step == TurnStep.PrecombatMain && tables[0].IsWaitingForYou);
            Assert.That(tables[0].WaitingFor, Is.Null);
            Assert.That(tables[1].WaitingFor, Is.EqualTo("P0 chooses what to play for you"));
            Assert.That(tables[2].WaitingFor, Is.EqualTo("P0 chooses what to play for P1"));
            Assert.That((tables[1].IsWaitingForYou, tables[1].MainButton, tables[1].GetAllPlays().Count, tables[1].NearSeat), Is.EqualTo((false, (TableButton)null, 0, 1)));
            Assert.That(tables[1].GetView().Seats[1].Hand.All(c => c.IsFaceUp), Is.True, "They still see their own cards.");
            Assert.That(tables[2].GetView().Seats[1].Hand.Any(c => c.IsFaceUp), Is.False);
        }

        [Test]
        public void AGuestCanControlTheHost()
        {
            var game = new TestGame(2).Main(1);
            TakeTurn(game, 1, 0);
            var tables = TableGame.CreateShared(game.Engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() });
            Wait(tables.Values, () => tables[1].IsWaitingForYou);
            tables[1].MainButton.Press();
            Wait(tables.Values, () => game.State.ActivePlayerId == 0 && tables[1].IsWaitingForYou);
            var sent = new List<byte[]>();
            var guest = new RemoteTable(new TableReceiver().Read(new MessageReader(new TableSender(tables[1], 1).Write())), sent.Add);
            Assert.That(guest.NearSeat, Is.EqualTo(1), "A guest is always the first player on their own screen.");
            Assert.That(guest.GetView().Seats[1].Hand.All(c => c.IsFaceUp), Is.True);
            var land = guest.GetView().Seats[1].Hand.First(c => c.Name == "Forest");
            Assert.That(guest.GetActions(land).Select(a => a.Text), Is.EqualTo(new[] { "Play land: Forest" }));
        }

        [Test]
        public void ABotThatControlsYouDoesAsLittleAsPossible()
        {
            var game = new TestGame(2).Main(1);
            TakeTurn(game, 1, 0);
            for (var i = 0; i < 4; i++) game.Put(0, Bear, ZoneType.Hand);
            var bear = game.Put(0, Bear);
            var table = new TableGame(game.Engine);
            Wait(new[] { table }, () => game.State.ActivePlayerId == 0);
            var turn = game.State.TurnNumber;
            Wait(new[] { table }, () => game.State.TurnNumber > turn);
            Assert.That((game.Player(0).Battlefield.Count, bear.IsTapped, game.Player(0).Hand.Count), Is.EqualTo((1, false, 7)));
            Wait(new[] { table }, () => table.IsWaitingForYou && game.State.ActivePlayerId == 0);
        }

        /// <summary>Two people and a bot who take each other's turns all the time. People do anything that the table offers them.</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void WholeGamesGoOn(int seed)
        {
            var take = MockDecks.Card("Take the Turn", "{1}{G}", "Sorcery", "You control target opponent during that player's next turn.");
            var fight = MockDecks.Card("Take the Fight", "{G}", "Instant", "You control target opponent during their next combat phase.");
            var deck = Enumerable.Range(0, 60).Select(i => i % 5 == 0 ? take : i % 5 == 1 ? fight : i % 5 == 2 ? Bear : Forest).ToList();
            var engine = new GameEngine(seed, new[] { "Hannah", "Greg", "Bot 1" }.Select(name => new PlayerSeat(name, new CardDefinition[0], deck)).ToList());
            var tables = TableGame.CreateShared(engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace { StopsEverywhere = seed == 3 } });
            var state = engine.State;
            var random = new System.Random(seed);
            var (taken, still) = (0, 0);
            for (var i = 0; i < 60000 && !state.IsGameOver; i++)
            {
                var before = (engine.Log.Count, state.DecisionPlayerId, state.Decision, state.PendingChoice?.Id);
                foreach (var pair in tables)
                {
                    var (seat, table) = (pair.Key, pair.Value);
                    if (table.IsWaitingForYou || table.IsResponding)
                    {
                        Assert.That(state.DeciderId, Is.EqualTo(seat));
                        Assert.That(table.NearSeat, Is.EqualTo(state.DecisionPlayerId));
                        if (state.DecisionPlayerId != seat) taken++;
                        Act(table, random);
                    }
                    foreach (var other in table.GetView().Seats.Where(s => !s.HasLost && s.Hand.Any(c => c.IsFaceUp))) Assert.That(state.GetDecider(other.PlayerId) == seat || other.PlayerId == seat, Is.True);
                    table.Tick(1);
                }
                still = before == (engine.Log.Count, state.DecisionPlayerId, state.Decision, state.PendingChoice?.Id) ? still + 1 : 0;
                Assert.That(still, Is.LessThan(100), () => "Nothing happens any more: " + tables[0].Prompt);
            }
            Assert.That(state.IsGameOver, Is.True);
            Assert.That(taken, Is.GreaterThan(20));
        }

        private static void Act(TableGame table, System.Random random)
        {
            var picks = table.Picks;
            foreach (var creature in picks?.Creatures.Where(_ => random.Next(3) > 0).ToList() ?? new List<int>())
            {
                picks.Pick(creature);
                if (picks.Options.Count > 0) picks.Choose(picks.Options[random.Next(picks.Options.Count)]);
            }
            var actions = table.GetActions().Concat(table.GetAllPlays()).ToList();
            var result = actions.Count > 0 && (table.MainButton == null || random.Next(4) > 0) ? table.Submit(actions[random.Next(actions.Count)]) : table.MainButton.Press();
            Assert.That(result.Error, Is.Null);
        }
    }
}

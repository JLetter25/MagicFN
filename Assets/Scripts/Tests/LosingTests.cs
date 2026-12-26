using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The board of a player who has lost stays on the table for everybody to see, also when the game goes on without its cards (800.4a).</summary>
    public sealed class LosingTests
    {
        private static string[] Names(SeatView seat) => seat.Battlefield.Select(c => $"{c.Name} x{c.Count}").ToArray();

        [Test]
        public void NothingLeavesTheTableWhenTheLastOpponentLoses()
        {
            // 104.2a: the game is over at once, so nobody is there to take cards away from.
            var test = new TestGame(2).Main();
            var bear = test.Put(1, TestGame.Bear);
            var table = new TableGame(test.Engine);
            test.Submit(new Concede(1));
            Assert.That((test.State.IsGameOver, test.State.WinnerId.Value, table.IsOver), Is.EqualTo((true, 0, true)));
            Assert.That((bear.Zone, bear.HasLeftGame), Is.EqualTo((ZoneType.Battlefield, false)));
            Assert.That(Names(table.GetView().Seats[1]), Is.EqualTo(new[] { "Bear x1" }));
        }

        [Test]
        public void TheOthersPlayOnNextToTheBoardOfWhoeverIsOut()
        {
            var test = new TestGame(3).Main();
            var bear = test.Put(1, TestGame.Bear);
            for (var i = 0; i < 3; i++) test.Put(1, TestGame.Forest);
            test.Put(1, TestGame.Bear, ZoneType.Graveyard);
            var table = new TableGame(test.Engine);
            test.Submit(new Concede(1));

            Assert.That((test.State.IsGameOver, bear.HasLeftGame, test.State.Battlefield.Any()), Is.EqualTo((false, true, false)), "For the game it is gone.");
            var seat = table.GetView().Seats[1];
            Assert.That((seat.HasLost, seat.Hand.Count, seat.Hand.Any(c => c.IsFaceUp)), Is.EqualTo((true, 7, false)), "Hidden cards stay hidden.");
            Assert.That(Names(seat), Is.EqualTo(new[] { "Bear x1", "Forest x3" }));
            var pile = table.GetView().Seats[1].Graveyard;
            Assert.That(table.GetCards(pile).Select(c => c.Name), Is.EqualTo(new[] { "Bear" }));
            Assert.That(table.GetView().Seats[1].Battlefield.SelectMany(table.GetActions), Is.Empty);

            // It stays like that to the end.
            test.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(Names(table.GetView().Seats[1]), Is.EqualTo(new[] { "Bear x1", "Forest x3" }));
            test.Submit(new Concede(2));
            Assert.That(test.State.IsGameOver, Is.True);
            Assert.That(Names(table.GetView().Seats[1]), Is.EqualTo(new[] { "Bear x1", "Forest x3" }));
        }

        [Test]
        public void TheirFightIsOver()
        {
            var test = new TestGame(3);
            var bear = test.Put(0, TestGame.Bear);
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var table = new TableGame(test.Engine);
            test.Attack((bear, GameTarget.Player(1)));
            Assert.That(table.GetView().Seats[0].Battlefield.Single().Notes, Has.Member("attacks P1"));
            test.Submit(new Concede(0));
            Assert.That(table.GetView().Seats[0].Battlefield.Single().Notes, Is.Empty);
        }

        [Test]
        public void ABorrowedCardIsShownOnlyWithItsOwner()
        {
            // 800.4a: it goes back when control of it ends with the player who has left.
            var test = new TestGame(3).Main(1);
            var bear = test.Put(0, TestGame.Bear);
            test.Put(1, TestGame.Forest);
            test.Resolve(1, RealCards.Real("Control Magic"), "UUCC", TestGame.On(bear));
            var table = new TableGame(test.Engine);
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            test.Submit(new Concede(1));
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            var view = table.GetView();
            Assert.That(Names(view.Seats[0]), Is.EqualTo(new[] { "Bear x1" }));
            Assert.That(Names(view.Seats[1]), Is.EquivalentTo(new[] { "Control Magic x1", "Forest x1" }));
            Assert.That(view.Seats[1].Battlefield.All(c => !c.IsTucked), Is.True, "Nothing is there for it to lie under.");
        }

        [Test]
        public void ANewGameBeginsWithEmptySeats()
        {
            var test = new TestGame(3).Main();
            test.Put(1, TestGame.Bear);
            var table = new TableGame(test.Engine);
            test.Submit(new Concede(1));
            Assert.That(table.GetView().Seats[1].Battlefield, Is.Not.Empty);
            var karn = test.Put(0, RealCards.Real("Karn Liberated"));
            ((IGameEffects)test.Engine).AddCounters(karn.InstanceId, CounterType.Loyalty, 30);
            test.Use(0, karn, "Restart the game");
            test.ResolveStack();
            Assert.That(test.State.Restarts, Is.EqualTo(1));
            Assert.That(table.GetView().Seats[1].Battlefield, Is.Empty);
        }
    }
}

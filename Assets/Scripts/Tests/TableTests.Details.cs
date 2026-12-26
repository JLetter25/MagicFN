using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // What you read before you choose: what an ability costs and does, why another one cannot be used, and the mana that you have not spent.
    public sealed partial class TableTests
    {
        private static (TestGame Test, TableGame Game) CreateRich(params (string Card, ZoneType Zone)[] cards)
        {
            var test = CreateMain();
            foreach (var color in "WUBRG") PutLands(test, color, 3);
            foreach (var (card, zone) in cards) test.Put(0, RealCards.Real(card), zone);
            return (test, new TableGame(test.Engine));
        }

        private static TableCard FindNamed(TableGame game, string name) => AllCards(game.GetView()).Single(c => c.Name == name);

        private static ActionDetails Answer(Table game, string text) => game.GetActions().Single(a => a.Text.StartsWith(text)).Details;

        private static RemoteTable CreateGuest(TableGame game) => new RemoteTable(new TableReceiver().Read(new MessageReader(new TableSender(game, 0).Write())), _ => { });

        [Test]
        public void AnAbilitySaysWhatItCostsAndDoes()
        {
            var (test, game) = CreateRich(("Umezawa's Jitte", ZoneType.Battlefield));
            var bear = test.Put(0, TestGame.Bear);
            foreach (var table in new Table[] { game, CreateGuest(game) })
            {
                var jitte = FindNamed(game, "Umezawa's Jitte");
                var equip = table.GetActions(jitte).Single().Details;
                Assert.That((equip.Name, equip.Cost, equip.Text, equip.Now), Is.EqualTo(("Equip", "{2}", "", "Can target Bear.")));
                Assert.That(equip.Meaning, Is.EqualTo("Pay the cost to attach it to a creature of yours, in your main phase."));
                Assert.That(equip.Targets.Single().CardId, Is.EqualTo((int?)bear.InstanceId));
                var closed = table.GetClosedActions(jitte).Single();
                Assert.That((closed.Name, closed.Cost), Is.EqualTo(("", "Remove a charge counter from Umezawa's Jitte")));
                Assert.That(closed.Text, Does.StartWith("Choose one").And.Contain("You gain 2 life."));
                Assert.That(closed.Problem, Is.EqualTo("Umezawa's Jitte does not have enough charge counters."));
            }
        }

        [Test]
        public void NobodyElseSeesWhatYouCannotUse()
        {
            var test = CreateMain();
            test.Put(1, RealCards.Real("Umezawa's Jitte"));
            var game = new TableGame(test.Engine);
            Assert.That(game.GetClosedActions(FindNamed(game, "Umezawa's Jitte")), Is.Empty);
        }

        [Test]
        public void EachWayToCastSaysWhatIsDifferent()
        {
            var (test, game) = CreateRich(("Burst Lightning", ZoneType.Hand), ("Cyclonic Rift", ZoneType.Hand));
            test.Put(1, TestGame.Bear);
            Assert.That(game.Submit(game.GetActions(FindNamed(game, "Burst Lightning")).Single()).Error, Is.Null);
            foreach (var table in new Table[] { game, CreateGuest(game) })
            {
                var usual = table.GetActions()[0].Details;
                var kicked = table.GetActions().Single(a => a.Details?.Name == "Kicker").Details;
                Assert.That((usual.Name, usual.Cost, usual.Text), Is.EqualTo(("Cast it normally", "{R}", "Burst Lightning deals 2 damage to any target.")));
                Assert.That((kicked.Cost, kicked.Text), Is.EqualTo(("{4}{R}", "If this spell was kicked, it deals 4 damage instead.")));
            }
            game.Submit(game.GetActions().Single(a => a.IsQuiet));

            Assert.That(game.Submit(game.GetActions(FindNamed(game, "Cyclonic Rift")).Single()).Error, Is.Null);
            var overload = game.GetActions().Single(a => a.Details?.Name == "Overload").Details;
            Assert.That((overload.Cost, overload.Text), Is.EqualTo(("{6}{U}", "Return each nonland permanent you don't control to its owner's hand.")));
        }

        [Test]
        public void TheCallToChooseATargetSaysWhatHappensToIt()
        {
            var (test, game) = CreateRich(("Burst Lightning", ZoneType.Hand));
            test.Put(1, TestGame.Bear);
            game.Submit(game.GetActions(FindNamed(game, "Burst Lightning")).Single());
            game.Submit(game.GetActions().Single(a => a.Details?.Name == "Kicker"));
            Assert.That(test.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Target));
            foreach (var table in new Table[] { game, CreateGuest(game) }) Assert.That(table.Outcome, Does.Contain("it deals 4 damage instead"));
        }

        [Test]
        public void ModesThatCannotBeChosenAreShownWithTheReason()
        {
            var (test, game) = CreateRich(("Cryptic Command", ZoneType.Hand));
            game.Submit(game.GetActions(FindNamed(game, "Cryptic Command")).Single());
            foreach (var table in new Table[] { game, CreateGuest(game) })
            {
                var closed = table.GetQuestion().Closed.Single();
                Assert.That((closed.Text, closed.Problem), Is.EqualTo(("Counter target spell.", "There is no target for this now.")));
            }
            game.Submit(game.GetActions().Single(a => a.Text.StartsWith("Draw a card")));
            Assert.That(game.GetQuestion().Closed.Select(c => c.Problem), Is.EquivalentTo(new[] { "There is no target for this now.", "Chosen" }));
        }

        [Test]
        public void CastingACardDoesNotSayWhatCyclingItDoes()
        {
            var (_, game) = CreateRich(("Decree of Justice", ZoneType.Hand));
            var plays = game.GetActions(FindNamed(game, "Decree of Justice")).Select(a => a.Details).ToList();
            Assert.That(plays.Select(p => p.Name), Is.EquivalentTo(new[] { "Cast Decree of Justice", "Cycling" }));
            Assert.That(plays.Single(p => p.Name != "Cycling").Text, Is.EqualTo("Create X 4/4 white Angel creature tokens with flying."));
        }

        [Test]
        public void ManaThatWouldBeLostIsSaidBeforeYouGoOn()
        {
            var test = CreateMain();
            var game = new TableGame(test.Engine);
            Assert.That(game.WillLoseMana, Is.False);
            test.GiveMana(0, "GG");
            var red = new ManaUnit(ManaType.R, restriction: new ManaRestriction("only to cast a creature spell", p => p.Spell != null));
            test.Player(0).ManaPool.Add(red);
            foreach (var table in new Table[] { new TableGame(test.Engine), CreateGuest(new TableGame(test.Engine)) })
            {
                Assert.That(table.WillLoseMana, Is.True);
                var seat = table.GetView().Seats[table.NearSeat];
                Assert.That(seat.Mana.Select(m => (m.Type, m.Count, m.Limit)), Is.EqualTo(new[] { (ManaType.G, 2, ""), (ManaType.R, 1, "only to cast a creature spell") }));
                Assert.That(seat.ManaLimits, Is.EqualTo(new[] { "red mana only to cast a creature spell" }));
                Assert.That(seat.Mana[1].DescribeLimit(), Is.EqualTo("The red mana with the golden ring is only to cast a creature spell."));
            }
        }

        [Test]
        public void ManaThatStaysIsNotCalledLost()
        {
            var test = CreateMain();
            test.Put(0, RealCards.Real("Omnath, Locus of Mana"));
            test.GiveMana(0, "GG");
            Assert.That(new TableGame(test.Engine).WillLoseMana, Is.False);
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Keyword abilities on real cards, with their official text.</summary>
    public sealed class RealKeywordTests
    {
        private static CardDefinition Legend => MockDecks.Card("Boss", "{4}{R}", "Legendary Creature — Ogre", "", 4, 4);

        [Test]
        public void ACrewedVehicleIsACreatureUntilTheEndOfTheTurn()
        {
            var game = new TestGame().Main();
            var copter = game.Put(0, Real("Smuggler's Copter"));
            Assert.That(copter.Effective.HasType("Creature"), Is.False);
            var bear = game.Put(0, Bear);
            bear.SummoningSickness = true; // Crewing does not mind.
            game.Use(0, copter, "Crew");
            if (game.State.PendingChoice != null) game.Say("Tap Bear");
            game.ResolveStack();
            Assert.That((bear.IsTapped, copter.Effective.HasType("Creature"), copter.Power), Is.EqualTo((true, true, 3)));
            game.Attack((copter, GameTarget.Player(1)));
            game.ResolveStack("Yes", "Discard");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(copter.Effective.HasType("Creature"), Is.False);
        }

        [Test]
        public void MyriadMakesAttackersForTheOtherOpponents()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var blade = game.Put(0, Real("Blade of Selves"));
            game.GiveMana(0, "CCCC");
            game.Use(0, blade, "Equip", On(bear));
            game.ResolveStack();
            game.Attack((bear, GameTarget.Player(1)));
            game.ResolveStack("Create a copy", "Create a copy");
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(3));
            Assert.That(game.Named(0, "Bear").All(b => b.IsTapped), Is.True);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38, 38 }));
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1), "The tokens are exiled at the end of combat.");
        }

        [Test]
        public void DisruptDecorumGoads()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Disrupt Decorum"), "RRCC");
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1), "");
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, GameTarget.Player(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, GameTarget.Player(3))));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EchoIsPaidOnce(bool pays)
        {
            var game = new TestGame().Main();
            var guide = game.Resolve(0, Real("Karmic Guide"), "WWCCC");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (pays) game.GiveMana(0, "WWCCC");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say(pays ? "Pay" : "Don't pay");
            game.ResolveStack();
            Assert.That(guide.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard));
            if (!pays) return;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void CumulativeUpkeepGrows()
        {
            var game = new TestGame().Main();
            var remora = game.Put(0, Real("Mystic Remora"));
            foreach (var cost in new[] { "C", "CC" })
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.GiveMana(0, cost);
                game.PassAround();
                if (game.State.PendingChoice != null) game.Say("Pay");
                Assert.That((remora.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            }
            Assert.That(remora.GetCounters("age"), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Don't pay");
            Assert.That(remora.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ReboundCastsTheSpellAgainInTheNextUpkeep()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var ephemerate = game.Resolve(0, Real("Ephemerate"), "W", On(bear));
            Assert.That((ephemerate.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            bear = game.Named(0, "Bear").Single();
            var before = bear.ZoneChangeCount;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Cast Ephemerate");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(ephemerate.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bear.ZoneChangeCount, Is.GreaterThan(before));
        }

        [Test]
        public void TransmuteFindsTheSameManaValue()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(0, Bear);
            var muddle = game.Put(0, Real("Muddle the Mixture"), ZoneType.Hand);
            game.GiveMana(0, "UUC");
            var transmute = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == muddle.InstanceId);
            game.Submit(transmute);
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Find Bear", "Find nothing" }));
            game.Say("Find Bear");
            Assert.That((bear.Zone, muddle.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void ExtortDrainsForAManaAndSwampsGiveMore()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Crypt Ghast"));
            var swamp = game.Put(0, MockDecks.BasicLand('B'));
            game.Submit(new TapForMana(0, swamp.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.Cast(0, TestCards.Sorcery("You gain 1 life."), "G");
            game.PassAround();
            game.Say("Pay");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 44, 39, 39, 39 }));
        }

        [Test]
        public void InfectGivesPoisonAndTheColossusIsShuffledAway()
        {
            var game = new TestGame().Main();
            var colossus = game.Put(0, Real("Blightsteel Colossus"));
            game.Fight(colossus, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((40, true)), "Eleven poison counters are enough.");
            var library = game.Player(0).Library.Count;
            game.Resolve(0, TestCards.Sorcery("Each player sacrifices a creature of their choice."), "G");
            Assert.That(colossus.Zone, Is.EqualTo(ZoneType.Library));
            Assert.That(game.Player(0).Library, Has.Count.EqualTo(library + 1));
        }

        [Test]
        public void ChannelWorksFromTheHandAndIsCheaperWithLegends()
        {
            var game = new TestGame().Main();
            game.Put(0, Legend);
            var target = game.Put(1, Real("Propaganda"));
            var boseiju = game.Put(0, Real("Boseiju, Who Endures"), ZoneType.Hand);
            game.GiveMana(0, "G");
            var channel = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == boseiju.InstanceId);
            game.Submit(channel);
            if (game.State.PendingChoice != null) game.Say("Propaganda");
            game.ResolveStack();
            Assert.That((target.Zone, boseiju.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "The other player may search.");
        }

        [Test]
        public void ImproviseTapsArtifacts()
        {
            var game = new TestGame().Main();
            var rocks = Enumerable.Range(0, 5).Select(_ => game.Put(0, TestCards.MindStone)).ToList();
            var cannoneer = game.Cast(0, Real("Kappa Cannoneer"), "U");
            while (game.State.PendingChoice != null) game.Say("Tap Mind Stone");
            Assert.That(rocks.All(r => r.IsTapped), Is.True);
            game.ResolveStack();
            Assert.That((cannoneer.Power, cannoneer.Toughness), Is.EqualTo((5, 5)));
        }

        [Test]
        public void RegenerationSavesACreatureOnce()
        {
            var game = new TestGame().Main();
            var asceticism = game.Put(0, Real("Asceticism"));
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "GC");
            game.Use(0, asceticism, "Regenerate", On(bear));
            game.ResolveStack();
            var destroy = TestCards.Sorcery("Destroy all creatures.");
            game.Resolve(0, destroy, "G");
            Assert.That((bear.Zone, bear.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Resolve(0, destroy, "G");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Delve, convoke, X, and other ways to pay, with the official text of real cards.</summary>
    public sealed class RealCostTests
    {
        private static void FillGraveyard(TestGame game, int player, int count)
        {
            for (var i = 0; i < count; i++) game.Put(player, Forest, ZoneType.Graveyard);
        }

        [Test]
        public void DelvePaysGenericManaWithTheGraveyard()
        {
            var game = new TestGame().Main();
            FillGraveyard(game, 0, 7);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Treasure Cruise"), "U");
            Assert.That(game.Player(0).Graveyard, Is.Empty);
            Assert.That(game.Player(0).Exile, Has.Count.EqualTo(7));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 3));
        }

        [Test]
        public void DelveCannotPayColoredMana()
        {
            var game = new TestGame().Main();
            FillGraveyard(game, 0, 10);
            var cruise = game.Put(0, Real("Treasure Cruise"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, cruise.InstanceId), "mana");
        }

        [Test]
        public void DelveLetsThePlayerKeepCards()
        {
            var game = new TestGame().Main();
            FillGraveyard(game, 0, 7);
            game.Cast(0, Real("Treasure Cruise"), "UCCC");
            Assert.That(game.Options.Take(4), Is.EqualTo(new[] { "4", "5", "6", "7" }));
            game.Say("4", "Exile", "Exile", "Exile", "Exile");
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(3));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void ConvokeTapsCreaturesForTheirColorOrGenericMana()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear)).ToList();
            bears[0].SummoningSickness = true; // Convoke does not mind.
            game.GiveMana(0, "GGG");
            var chord = game.Put(0, Real("Chord of Calling"), ZoneType.Hand);
            game.Submit(new CastSpell(0, chord.InstanceId, x: 3));
            while (game.State.PendingChoice != null) game.Say("Tap Bear");
            Assert.That(bears.All(b => b.IsTapped), Is.True);
            Assert.That(game.State.Stack.Single().X, Is.EqualTo(3));
        }

        [Test]
        public void ConvokeCannotPayAnotherColor()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 7; i++) game.Put(0, Bear);
            var reckoning = game.Put(0, Real("Hour of Reckoning"), ZoneType.Hand);
            game.GiveMana(0, "WW");
            game.AssertRejected(new CastSpell(0, reckoning.InstanceId), "mana");
        }

        [Test]
        public void ExsanguinateGainsWhatWasLost()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Exsanguinate"), ZoneType.Hand);
            game.GiveMana(0, "BBCCCC");
            game.Submit(new CastSpell(0, card.InstanceId, x: 4));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 52, 36, 36, 36 }));
        }

        [Test]
        public void FierceGuardianshipIsFreeOnlyWithACommander()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, TestCards.NightsWhisper, "BB");
            game.Pass();
            var guardianship = game.Put(1, Real("Fierce Guardianship"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(1, guardianship.InstanceId, targets: new[] { On(spell) }), "mana");
            game.Put(1, Bear, isCommander: true);
            game.Submit(new CastSpell(1, guardianship.InstanceId, targets: new[] { On(spell) }));
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void SnuffOutCostsLifeWithASwamp()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var snuffOut = game.Put(0, Real("Snuff Out"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, snuffOut.InstanceId, targets: new[] { On(bear) }), "mana");
            game.Put(0, MockDecks.BasicLand('B'));
            game.Submit(new CastSpell(0, snuffOut.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 36)));
        }

        [Test]
        public void ToxicDelugeCostsXLife()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var giant = game.Put(2, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4));
            var deluge = game.Put(0, Real("Toxic Deluge"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            game.Submit(new CastSpell(0, deluge.InstanceId, x: 3));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            game.PassAround();
            Assert.That((bear.Zone, giant.Power, giant.Toughness), Is.EqualTo((ZoneType.Graveyard, 1, 1)));
        }

        [Test]
        public void CyclonicRiftOverloadedReturnsEverythingOfTheOthers()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Bear);
            var theirs = new[] { game.Put(1, Bear), game.Put(2, Real("Propaganda")) };
            var land = game.Put(1, Forest);
            var rift = game.Put(0, Real("Cyclonic Rift"), ZoneType.Hand);
            game.GiveMana(0, "UCCCCCC");
            game.Submit(new CastSpell(0, rift.InstanceId, option: "Overload"));
            game.PassAround();
            Assert.That(theirs.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Hand));
            Assert.That((mine.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void PropagandaTaxesEveryAttacker()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Propaganda"));
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, bears.Select(b => new AttackDeclaration(b.InstanceId, GameTarget.Player(1))).ToArray()), "");
            Assert.That(bears.Any(b => b.IsTapped), Is.False);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(bears[0].InstanceId, GameTarget.Player(2))));
            Assert.That(bears[0].IsTapped, Is.True);
        }

        [Test]
        public void UnderworldBreachGivesEscapeAndLeavesAtTheEndStep()
        {
            var game = new TestGame().Main();
            var breach = game.Put(0, Real("Underworld Breach"));
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Graveyard);
            game.GiveMana(0, "R");
            FillGraveyard(game, 0, 2);
            game.AssertRejected(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }), "");
            FillGraveyard(game, 0, 1);
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.Say("Exile Forest", "Exile Forest", "Exile Forest");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That((bolt.Zone, game.Player(0).Exile.Count), Is.EqualTo((ZoneType.Graveyard, 3)), "Escape does not exile the spell itself.");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(breach.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SnapcasterMageGrantsFlashbackForATurn()
        {
            var game = new TestGame().Main();
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Snapcaster Mage"), "UC");
            if (game.State.PendingChoice != null) game.Say("Lightning Bolt");
            game.ResolveStack();
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 37)));
        }

        [Test]
        public void BolassCitadelPaysWithLife()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bolas's Citadel"));
            var bear = game.PutOnTop(0, Bear);
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 38)));
        }
    }
}

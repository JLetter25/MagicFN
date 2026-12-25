using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Wordings that only a few cards use: exploring, divided damage, doing something unless, replacing and so on.</summary>
    public sealed class RealWordingTests
    {
        private static readonly ZoneType Field = ZoneType.Battlefield;

        [Test]
        public void AMapExploresAndFindsALand()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var own = game.Put(0, Creature(1, 1));
            game.Resolve(0, Real("Get Lost"), "CW", On(own));
            var maps = game.Named(0, "Map");
            Assert.That(maps, Has.Count.EqualTo(2));
            var land = game.PutOnTop(0, Forest);
            game.GiveMana(0, "CC");
            game.Use(0, maps[0], "explores", On(bear));
            game.ResolveStack();
            Assert.That((land.Zone, bear.Power), Is.EqualTo((ZoneType.Hand, 2)));
            var other = game.PutOnTop(0, Bear);
            game.Use(0, maps[1], "explores", On(bear));
            game.ResolveStack("graveyard");
            Assert.That((other.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [Test]
        public void FuryDividesItsDamage()
        {
            var game = new TestGame().Main();
            var small = game.Put(1, Creature(1, 1));
            var large = game.Put(1, Creature(3, 3));
            game.Resolve(0, Real("Fury"), "CCCRR");
            // One is enough for the small one, and the last target gets what is left.
            game.Say(small.Name, large.Name, "No target", "1 for " + small.Name);
            game.ResolveStack();
            Assert.That((small.Zone, large.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ArchfiendOfDepravityLeavesTwoCreatures()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Archfiend of Depravity"));
            for (var i = 0; i < 4; i++) game.Put(1, Bear);
            game.AdvanceTo(TurnStep.EndStep, 1);
            for (var i = 0; i < 10 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(game.Named(1, "Bear"), Has.Count.EqualTo(2));
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void ChartACourseDiscardsUnlessYouAttacked(bool attacks, int drawn)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            if (attacks)
            {
                game.Attack((bear, GameTarget.Player(1)));
                game.AdvanceTo(TurnStep.PostcombatMain);
            }
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Chart a Course"), "CU");
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(before + drawn));
        }

        [Test]
        public void MogisHurtsUnlessACreatureIsSacrificed()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mogis, God of Slaughter"));
            var bear = game.Put(2, Bear);
            game.Main(1);
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "There is nothing to sacrifice.");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.ResolveStack("Sacrifice");
            game.Main(2);
            Assert.That((game.Player(2).Life, bear.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void TopiaryStomperNeedsSevenLandsToAttack()
        {
            var game = new TestGame().Main();
            var stomper = game.Put(0, Real("Topiary Stomper"));
            var attack = new AttackDeclaration(stomper.InstanceId, GameTarget.Player(1));
            for (var i = 0; i < 6; i++) game.Put(0, Forest);
            game.State.Touch();
            Assert.That(ActionRules.GetAttackerError(game.State, 0, attack), Is.Not.Null);
            game.Put(0, Forest);
            game.State.Touch();
            Assert.That(ActionRules.GetAttackerError(game.State, 0, attack), Is.Null);
        }

        [Test]
        public void CanopyGargantuanLooksAtEachCreatureAlone()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Real("Canopy Gargantuan"));
            var bear = game.Put(0, Bear);
            var wall = game.Put(0, Creature(0, 4));
            game.Main(0);
            Assert.That((Stats(bear), Stats(wall), giant.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(((4, 4), (4, 8), 0)));
        }

        [Test]
        public void BruvacDoublesMilling()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bruvac the Grandiloquent"));
            game.Resolve(0, Sorcery("Each player mills two cards."), "G");
            Assert.That(Enumerable.Range(0, 4).Select(i => game.Player(i).Graveyard.Count(c => !c.Definition.TypeLine.Contains("Sorcery"))), Is.EqualTo(new[] { 2, 4, 4, 4 }));
        }

        [Test]
        public void DivineVisitationMakesAngelsOfCreatureTokensOnly()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Divine Visitation"));
            game.Resolve(0, Sorcery("Create two 1/1 white Soldier creature tokens. Create a Treasure token."), "G");
            Assert.That((game.Named(0, "Angel").Count, game.Named(0, "Soldier").Count, game.Named(0, "Treasure").Count), Is.EqualTo((2, 0, 1)));
        }

        [Test]
        public void MaddeningCacophonyMillsHalfWhenKicked()
        {
            var game = new TestGame().Main();
            var size = game.Player(1).Library.Count;
            game.GiveMana(0, "CCCUCU");
            var spell = game.Put(0, Real("Maddening Cacophony"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Kicker"));
            game.ResolveStack();
            Assert.That(game.Player(1).Graveyard, Has.Count.EqualTo((size + 1) / 2));
        }

        [Test]
        public void FlareOfMaliceTakesTheMostExpensiveCreature()
        {
            var game = new TestGame().Main();
            var cheap = game.Put(1, Bear);
            var expensive = game.Put(1, MockDecks.Creature("Giant", "{6}{G}{G}", "Giant", 8, 8));
            game.Resolve(0, Real("Flare of Malice"), "CCBB");
            Assert.That((cheap.Zone, expensive.Zone), Is.EqualTo((Field, ZoneType.Graveyard)));
        }

        [Test]
        public void RampantRejuvenatorCountsThePowerItHad()
        {
            var game = new TestGame().Main();
            var plant = game.Resolve(0, Real("Rampant Rejuvenator"), "CCCG");
            Assert.That(plant.Power, Is.EqualTo(2));
            var forests = game.Named(0, "Forest").Count;
            Effects(game).Destroy(new[] { plant.InstanceId });
            game.PassAround();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")), Is.EqualTo(forests + 2));
        }
    }
}

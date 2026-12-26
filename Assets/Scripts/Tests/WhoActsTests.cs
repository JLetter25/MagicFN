using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Who puts counters somewhere or taps something, also when no spell or ability does it: costs, damage, the start of a main
    /// phase, and permanents that enter with counters (122.6, 614.16, 120.3).
    /// </summary>
    public sealed class WhoActsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void Finish(TestGame game)
        {
            game.Notice();
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }
        }

        [Test]
        public void VorinclexDoublesWhatALoyaltyAbilityCosts()
        {
            // "If an effect replaces the number of counters that would be placed on a planeswalker, such as that of Vorinclex ..., that replacement happens only once, at the time payment is made."
            var game = new TestGame().Main(0);
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 1 life.\n−2: Draw a card."));
            game.Put(0, Real("Vorinclex, Monstrous Raider"));
            game.Use(0, walker, "+1");
            Assert.That(walker.Loyalty, Is.EqualTo(5));
            Finish(game);
            Assert.That(walker.Loyalty, Is.EqualTo(5));

            var other = new TestGame().Main(0);
            walker = other.Put(0, Planeswalker(3, "+1: You gain 1 life.\n−2: Draw a card."));
            other.Put(1, Real("Vorinclex, Monstrous Raider"));
            other.Use(0, walker, "+1");
            Assert.That(walker.Loyalty, Is.EqualTo(3), "Half of one, rounded down.");
        }

        [Test]
        public void DoublingSeasonDoesNotChangeCosts()
        {
            // "If you activate an ability whose cost has you put loyalty counters on a planeswalker, the number you put on isn't doubled."
            var game = new TestGame().Main(0);
            var walker = game.Put(0, Planeswalker(3, "+1: You gain 1 life.\n−2: Draw a card."));
            game.Put(0, Real("Doubling Season"));
            game.Use(0, walker, "+1");
            Assert.That(walker.Loyalty, Is.EqualTo(4));
            Finish(game);
            var druid = game.Put(0, Creature(1, 5, "Put a -1/-1 counter on this creature: Untap this creature."));
            Effects(game).SetTapped(druid.InstanceId, true);
            game.Use(0, druid, "Untap");
            Assert.That(druid.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(1));
        }

        [Test]
        public void LaezelAddsOneToEachLoyaltyCost()
        {
            var game = new TestGame().Main(0);
            game.Put(0, Real("Lae'zel, Vlaakith's Champion"));
            var walker = game.Cast(0, Planeswalker(3, "+1: You gain 1 life.\n−2: Draw a card."), "WUBRGWUBRG");
            game.ResolveStack();
            Assert.That(walker.Loyalty, Is.EqualTo(4), "It enters with one more.");
            game.Use(0, walker, "+1");
            Assert.That(walker.Loyalty, Is.EqualTo(6));
        }

        [Test]
        public void SagasGetTheirCountersTwice()
        {
            // 715.3a makes the first counter a replacement effect, and 715.3c the others a turn-based action, which is no effect.
            const string text = "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — You gain 1 life.\nII — You gain 10 life.\nIII — You gain 100 life.";
            var game = new TestGame().Main(0);
            game.Put(0, Real("Doubling Season"));
            var saga = game.Cast(0, Permanent("Enchantment — Saga", text), "WUBRGWUBRG");
            Finish(game);
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(2));
            Assert.That(game.Player(0).Life, Is.EqualTo(51), "The first two chapters.");

            game = new TestGame().Main(3);
            game.Put(0, Real("Doubling Season"));
            saga = game.Put(0, Permanent("Enchantment — Saga", text));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(1));

            game = new TestGame().Main(3);
            game.Put(0, Real("Vorinclex, Monstrous Raider"));
            saga = game.Put(0, Permanent("Enchantment — Saga", text));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(2));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(51));
        }

        [Test]
        public void EverythingThatACreatureEntersWithIsCountedOnce()
        {
            // "If a creature you control would enter the battlefield with a number of +1/+1 counters on it, it enters with that many plus one instead."
            var game = new TestGame().Main(0);
            game.Put(0, Real("Hardened Scales"));
            game.Put(0, Real("Renata, Called to the Hunt"));
            var ballista = game.Put(0, Real("Walking Ballista"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Submit(new CastSpell(0, ballista.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That(Counters(ballista), Is.EqualTo(4), "Two, one from Renata, and one more.");
        }

        [Test]
        public void WhoeverControlsADamagingCreaturePutsTheCounters()
        {
            // Nest of Scarabs: "If a creature with wither or infect deals damage to a creature, the controller of the creature with wither or infect puts that many -1/-1 counters on the second creature."
            var game = new TestGame().Main(0);
            game.Put(1, Real("Nest of Scarabs"));
            game.Put(0, Real("Nest of Scarabs"));
            var attacker = game.Put(0, Creature(4, 4));
            var blocker = game.Put(1, Creature(2, 2, "Wither"));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Finish(game);
            Assert.That(attacker.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(2));
            Assert.That(game.Named(1, "Insect").Count, Is.EqualTo(2));
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(0));
        }

        [Test]
        public void WindingConstrictorAddsToInfect()
        {
            var game = new TestGame().Main(0);
            game.Put(0, Real("Winding Constrictor"));
            var target = game.Put(0, Creature(4, 7));
            var source = game.Put(1, Creature(2, 2, "Infect"));
            Effects(game).DealDamage(source.InstanceId, GameTarget.Card(target.InstanceId), 2);
            Assert.That(target.GetCounters(CounterType.MinusOneMinusOne), Is.EqualTo(3));
            Effects(game).DealDamage(source.InstanceId, GameTarget.Player(0), 2);
            Assert.That(game.Player(0).PoisonCounters, Is.EqualTo(3));
        }

        [Test]
        public void AllWillBeOneSeesEveryKindOfCounter()
        {
            // "This might be due to a spell or ability resolving, a permanent you control entering the battlefield with counters, or combat damage from a source with toxic, infect, or wither."
            var game = new TestGame().Main(0);
            game.Put(0, Real("All Will Be One"));
            game.Cast(0, Planeswalker(3, "+1: You gain 1 life."), "WUBRGWUBRG");
            game.ResolveStack();
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "It entered with three.");

            var toxic = game.Put(0, Creature(1, 1, "Toxic 2"));
            game.Attack((toxic, GameTarget.Player(2)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.Notice();
            game.Say("P1");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).PoisonCounters), Is.EqualTo((35, 2)));
        }

        [Test]
        public void ALandWithCountersIsPlayedByItsOwner()
        {
            // What an opponent did just before does not matter.
            var game = new TestGame().Main(0);
            game.Put(0, Real("Vorinclex, Monstrous Raider"));
            var walker = game.Put(1, Permanent("Artifact", "{0}: You gain 1 life."));
            game.Pass();
            game.Use(1, walker, "gain");
            game.ResolveStack();
            var land = game.Put(0, Permanent("Land", "This land enters with two charge counters on it.\n{T}: Add {C}."), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.GetCounters(CounterType.Charge), Is.EqualTo(4));
        }

        [Test]
        public void OnlyWhoeverIsToldToTapsACreature()
        {
            // "It won't trigger if a spell or ability you control instructs an opponent to tap a creature they control. For example, ... Tangle Wire ..."
            var game = new TestGame().Main(0);
            game.Put(0, Permanent("Enchantment", "Whenever you tap an untapped creature an opponent controls, you gain 1 life."));
            var walker = game.Put(0, Permanent("Artifact", "{0}: Scry 1.\n{1}: Tap target creature."));
            var theirs = game.Put(1, Creature(2, 2));
            var others = game.Put(1, Creature(2, 2));
            game.Use(0, walker, "Scry");
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((theirs, GameTarget.Player(0)));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "They tapped it themselves.");

            var wire = game.Put(0, Real("Tangle Wire"));
            Effects(game).AddCounters(wire.InstanceId, "fade", 2);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Finish(game);
            Assert.That((theirs.IsTapped, others.IsTapped), Is.EqualTo((true, false)));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// Continuous effects and their layers (611, 613), replacement effects (614, 616) and state-based actions (704).
    /// RULES.md lists which rule each test is for.
    /// </summary>
    public sealed class RulesObjectTests
    {
        private static void Pump(TestGame game, CardInstance card, string text) => game.Resolve(0, Instant(text), "G", TestGame.On(card));

        // ---------------------------------------------------------------- Layers

        [Test]
        public void ChangesOfPowerApplyAfterBasePowerIsSetWhateverTheirOrder()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(5, 5));
            Pump(game, beast, "Target creature gets +3/+3 until end of turn.");
            game.Put(0, Enchantment("Creatures you control have base power and toughness 1/1."));
            Assert.That(Stats(beast), Is.EqualTo((4, 4)));
        }

        [Test]
        public void CountersApplyOnTopOfASetBasePower()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(5, 5));
            Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Put(0, Enchantment("Creatures you control have base power and toughness 1/1."));
            Assert.That(Stats(beast), Is.EqualTo((3, 3)));
        }

        [Test]
        public void TheLatestEffectThatSetsBasePowerWins()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(5, 5));
            game.Put(0, Enchantment("Creatures you control have base power and toughness 1/1."));
            var later = game.Put(0, Enchantment("Creatures you control have base power and toughness 7/7."));
            Assert.That(Stats(beast), Is.EqualTo((7, 7)));
            game.Engine.MoveCard(later, ZoneType.Exile);
            Assert.That(Stats(beast), Is.EqualTo((1, 1)));
        }

        [Test]
        public void AbilitiesGainedAfterLosingAllOfThemStay()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2, "Trample"));
            Pump(game, beast, "Target creature gains flying until end of turn.");
            game.Put(0, Enchantment("Creatures you control lose all abilities."));
            Assert.That((beast.HasKeyword(Keyword.Trample), beast.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false)));
            Pump(game, beast, "Target creature gains lifelink until end of turn.");
            Assert.That(beast.HasKeyword(Keyword.Lifelink), Is.True);
        }

        [Test]
        public void AStarIsZeroWhenItsAbilityIsLost()
        {
            var game = new TestGame().Main();
            game.Put(1, TestCards.LightningBolt, ZoneType.Graveyard);
            var goyf = game.Put(0, TestCards.Tarmogoyf);
            Assert.That(Stats(goyf), Is.EqualTo((1, 2)));
            game.Put(0, Enchantment("Creatures you control lose all abilities."));
            Assert.That(Stats(goyf), Is.EqualTo((0, 1)));
        }

        [Test]
        public void ASetBasePowerReplacesAStar()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, TestCards.Tarmogoyf);
            game.Put(0, Enchantment("Creatures you control have base power and toughness 4/4."));
            Assert.That(Stats(goyf), Is.EqualTo((4, 4)));
        }

        [Test]
        public void ASpellOnlyAffectsWhatWasThereWhenItResolved()
        {
            var game = new TestGame().Main();
            var early = game.Put(0, Creature(2, 2));
            game.Resolve(0, Instant("Creatures you control get +1/+1 until end of turn."), "G");
            var late = game.Put(0, Creature(2, 2));
            Assert.That((Stats(early), Stats(late)), Is.EqualTo(((3, 3), (2, 2))));
        }

        [Test]
        public void AStaticAbilityAlsoAffectsWhatComesLater()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Creatures you control get +1/+1."));
            var late = game.Put(0, Creature(2, 2));
            Assert.That(Stats(late), Is.EqualTo((3, 3)));
        }

        [Test]
        public void ANumberIsFixedWhenTheSpellResolves()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            game.Resolve(0, Instant("Target creature gets +X/+X until end of turn, where X is the number of creatures you control."), "G", TestGame.On(beast));
            game.Put(0, Creature(1, 1));
            Assert.That(Stats(beast), Is.EqualTo((3, 3)));
        }

        [Test]
        public void EffectsDoNotFollowAPermanentThatLeaves()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            Pump(game, beast, "Target creature gets +3/+3 until end of turn.");
            Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Engine.MoveCard(beast, ZoneType.Exile);
            game.Engine.MoveCard(beast, ZoneType.Battlefield, controllerId: 0);
            Assert.That(Stats(beast), Is.EqualTo((2, 2)));
            Assert.That(beast.SummoningSickness, Is.True);
        }

        [Test]
        public void TheLatestControlEffectWinsAndTheEarlierOneIsStillThere()
        {
            var game = new TestGame().Main();
            var beast = game.Put(2, Creature(2, 2));
            game.Resolve(0, Aura("Enchant creature\nYou control enchanted creature."), "G", TestGame.On(beast));
            Assert.That(beast.ControllerId, Is.Zero);
            game.Pass();
            game.Resolve(1, Instant("Gain control of target creature until end of turn."), "G", TestGame.On(beast));
            Assert.That(beast.ControllerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(beast.ControllerId, Is.Zero);
        }

        // ---------------------------------------------------------------- Replacement effects

        [Test]
        public void TwoDoublingsMultiply()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Enchantment("If you would gain life, you gain twice that much life instead."));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(44), "Each of them applies once.");
        }

        [Test]
        public void TheAffectedPlayerGetsTheBetterOrderOfReplacements()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If you would gain life, you gain twice that much life instead."));
            game.Put(0, Enchantment("If you would gain life, you gain that much life plus 1 instead."));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(44), "(1 + 1) x 2 is more than 1 x 2 + 1.");
        }

        private static CardDefinition CounterDoubler => Enchantment(
            "If one or more +1/+1 counters would be put on a creature you control, twice that many +1/+1 counters are put on it instead.");

        [Test]
        public void CountersThatAPermanentEntersWithAreDoubledToo()
        {
            var game = new TestGame().Main();
            game.Put(0, CounterDoubler);
            var hydra = game.Resolve(0, Creature(0, 0, "This creature enters with two +1/+1 counters on it."), "G");
            Assert.That(Stats(hydra), Is.EqualTo((4, 4)));
        }

        [Test]
        public void LoyaltyIsAlsoAddedAsCounters()
        {
            var game = new TestGame().Main();
            var doubler = new StaticAbility("Doubles all counters")
            {
                Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Player = Side(true), Times = 2, OnlyByEffects = true }
            };
            var source = MockDecks.Card("Counter Doubler", "{G}", "Enchantment");
            CardCharacteristics.Of(source, 0).Behavior.Statics.Add(doubler);
            game.Put(0, source);
            var walker = game.Resolve(0, Planeswalker(3, "+1: You gain 1 life."), "G");
            Assert.That(walker.Loyalty, Is.EqualTo(6));
            game.Submit(new ActivateAbility(0, walker.InstanceId));
            Assert.That(walker.Loyalty, Is.EqualTo(7), "A cost is not an effect, so it is not doubled.");
        }

        private static Commander.Core.Effects.Side Side(bool isYou) => isYou ? Commander.Core.Effects.Side.You : Commander.Core.Effects.Side.Opponent;

        [Test]
        public void ACardThatIsExiledInsteadDoesNotDie()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("If a card would be put into a graveyard from anywhere, exile it instead."));
            var beast = game.Put(0, Creature(2, 2, "When this creature dies, draw a card."));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand));
        }

        // ---------------------------------------------------------------- State-based actions

        [Test]
        public void NothingIsCheckedWhileSomethingResolves()
        {
            var game = new TestGame().Main();
            game.Player(0).Life = 2;
            game.Resolve(0, Sorcery("You lose 5 life. You gain 10 life."), "G");
            Assert.That(game.Player(0).HasLost, Is.False);
            Assert.That(game.Player(0).Life, Is.EqualTo(7));
        }

        [Test]
        public void EverythingThatAppliesHappensTogether()
        {
            var game = new TestGame().Main();
            var watcher = game.Put(0, Creature(1, 1, "Whenever another creature dies, you gain 1 life."));
            var others = Enumerable.Range(0, 2).Select(_ => game.Put(1, Creature(1, 1))).ToList();
            game.Resolve(0, Sorcery("All creatures get -1/-1 until end of turn."), "G");
            Assert.That(others.Append(watcher).Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void OnlyTheNewestWorldPermanentStays()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Permanent("World Enchantment"));
            var second = game.Put(1, Permanent("World Enchantment", "Creatures you control get +1/+1."));
            game.Pass();
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TheLegendRuleLooksAtEachPlayerAlone()
        {
            var game = new TestGame().Main();
            var legend = MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "Indestructible", 2, 2);
            var one = game.Put(0, legend);
            var other = game.Put(1, legend);
            game.Pass();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority));
            Assert.That(new[] { one.Zone, other.Zone }, Is.All.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheLegendRuleDoesNotDestroy()
        {
            var game = new TestGame().Main();
            var legend = MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "Indestructible", 2, 2);
            var first = game.Put(0, legend);
            var second = game.Put(0, legend);
            game.Pass();
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.LegendRule, 0)));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == second.InstanceId));
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AnEquipmentThatBecomesACreatureComesOff()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"));
            sword.AttachedToId = beast.InstanceId;
            game.State.MutableContinuousEffects.Add(new ContinuousEffect(new[] { sword },
                new Modification { AddTypes = new[] { "Creature" }, SetPower = 1, SetToughness = 1 }, Duration.Permanent, 0));
            game.State.Touch();
            game.Pass();
            Assert.That(sword.AttachedToId, Is.Null);
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Stats(beast), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ASagaWithoutItsChaptersIsNotSacrificed()
        {
            var game = new TestGame().Main();
            var saga = game.Put(0, Permanent("Enchantment — Saga", "I — You gain 1 life.\nII — You gain 1 life."));
            game.State.MutableContinuousEffects.Add(new ContinuousEffect(new[] { saga }, new Modification { RemovesAbilities = true }, Duration.Permanent, 0));
            Effects(game).AddCounters(saga.InstanceId, CounterType.Lore, 2);
            game.Pass();
            Assert.That(saga.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(2), "Only Sagas with chapters get lore counters.");
        }

        [Test]
        public void AnAuraWhoseCreatureStopsMatchingFallsOff()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            var aura = game.Put(0, Aura("Enchant creature you control\nEnchanted creature gets +1/+1."));
            aura.AttachedToId = beast.InstanceId;
            game.Pass();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(1, Instant("Gain control of target creature until end of turn."), "G", TestGame.On(beast));
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AttachingToTheSameCreatureAgainDoesNothing()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {1}"));
            Effects(game).Attach(sword.InstanceId, beast.InstanceId);
            var timestamp = sword.Timestamp;
            Effects(game).Attach(sword.InstanceId, beast.InstanceId);
            Assert.That(sword.Timestamp, Is.EqualTo(timestamp));
        }

        [Test]
        public void SacrificingIgnoresIndestructible()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2, "Indestructible"));
            game.Resolve(0, Sorcery("Each opponent sacrifices a creature."), "G");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DamageStaysMarkedWhenToughnessShrinksLater()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(4, 4));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Battlefield));
            Pump(game, beast, "Target creature gets -1/-1 until end of turn.");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }
    }
}

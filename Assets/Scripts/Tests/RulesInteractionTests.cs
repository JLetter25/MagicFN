using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// Counters with rules of their own (122), dependency (613.8), keyword actions (701), and what happens in the
    /// first and last steps of a turn (502, 513, 514). RULES.md lists which rule each test is for.
    /// </summary>
    public sealed class RulesInteractionTests
    {
        private static void AddCounters(TestGame game, CardInstance card, string type, int amount) => Effects(game).AddCounters(card.InstanceId, type, amount);

        // ---------------------------------------------------------------- Counters

        [Test]
        public void AStunCounterIsRemovedInsteadOfUntapping()
        {
            var game = new TestGame(2).Main();
            var beast = game.Put(0, Creature(2, 2));
            AddCounters(game, beast, CounterType.Stun, 1);
            Effects(game).SetTapped(beast.InstanceId, true);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((beast.IsTapped, beast.GetCounters(CounterType.Stun)), Is.EqualTo((true, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(beast.IsTapped, Is.False);
        }

        [Test]
        public void AStunCounterStaysOnAnUntappedPermanent()
        {
            var game = new TestGame(2).Main();
            var beast = game.Put(0, Creature(2, 2));
            AddCounters(game, beast, CounterType.Stun, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(beast.GetCounters(CounterType.Stun), Is.EqualTo(1));
        }

        [Test]
        public void AShieldCounterStopsOneDestruction()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            AddCounters(game, beast, CounterType.Shield, 1);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Assert.That((beast.Zone, beast.GetCounters(CounterType.Shield)), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void OneShieldCounterStopsAllDamageDealtAtTheSameTime()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2));
            AddCounters(game, attacker, CounterType.Shield, 2);
            game.Fight(attacker, GameTarget.Player(1), game.Put(1, Creature(2, 2)), game.Put(1, Creature(3, 3)));
            game.PassAround();
            Assert.That((attacker.Zone, attacker.DamageMarked, attacker.GetCounters(CounterType.Shield)), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void AShieldCounterDoesNotSaveFromZeroToughnessOrASacrifice()
        {
            var game = new TestGame().Main();
            var small = game.Put(1, Creature(1, 1));
            AddCounters(game, small, CounterType.Shield, 1);
            game.Resolve(0, Instant("Target creature gets -1/-1 until end of turn."), "G", TestGame.On(small));
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Graveyard));

            var other = game.Put(1, Creature(1, 1));
            AddCounters(game, other, CounterType.Shield, 1);
            game.Resolve(0, Sorcery("Each opponent sacrifices a creature."), "G");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACreatureWithAFinalityCounterIsExiledAndDoesNotDie()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature dies, you gain 1 life."));
            var beast = game.Put(0, Creature(2, 2));
            AddCounters(game, beast, CounterType.Finality, 1);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That((beast.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 40)));
        }

        [Test]
        public void AKeywordCounterWorksIfItIsNewerThanTheLossOfAbilities()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            AddCounters(game, beast, "trample", 1);
            Assert.That(beast.HasKeyword(Keyword.Trample), Is.True);
            game.Put(0, Enchantment("Creatures you control lose all abilities."));
            AddCounters(game, beast, "flying", 1);
            Assert.That((beast.HasKeyword(Keyword.Trample), beast.HasKeyword(Keyword.Flying)), Is.EqualTo((false, true)));
        }

        // ---------------------------------------------------------------- Dependency

        [Test]
        public void ALordThatLosesItsAbilitiesGivesNothingAnyMore()
        {
            var game = new TestGame().Main();
            var lord = game.Put(0, Creature(2, 2, "Other creatures you control have flying."));
            var beast = game.Put(0, Creature(2, 2));
            Assert.That(beast.HasKeyword(Keyword.Flying), Is.True);
            game.Resolve(0, Aura("Enchant creature\nEnchanted creature loses all abilities."), "G", TestGame.On(lord));
            Assert.That(beast.HasKeyword(Keyword.Flying), Is.False);
        }

        [Test]
        public void OfTwoCreaturesThatTakeAwayEachOthersAbilitiesTheOlderOneWins()
        {
            var game = new TestGame().Main();
            var older = game.Put(0, Creature(2, 2, "Reach\nOther creatures you control lose all abilities."));
            var newer = game.Put(0, Creature(2, 2, "Reach\nOther creatures you control lose all abilities."));
            Assert.That((older.HasKeyword(Keyword.Reach), newer.HasKeyword(Keyword.Reach)), Is.EqualTo((true, false)));
        }

        // ---------------------------------------------------------------- Damage

        [TestCase("Infect")]
        [TestCase("Wither")]
        public void DeathtouchAlsoWorksWhenDamageBecomesCounters(string keyword)
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 1, "Deathtouch, " + keyword.ToLowerInvariant()));
            var blocker = game.Put(1, Creature(5, 5));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.PassAround();
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void FightingDealsDamageBothWaysButIsNoCombatDamage()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var own = game.Put(0, Creature(3, 3, "Lifelink\nWhenever this creature deals combat damage, draw a card."));
            var other = game.Put(1, Creature(2, 2));
            game.Resolve(0, Sorcery("Target creature you control fights target creature you don't control."), "G", TestGame.On(own), TestGame.On(other));
            game.ResolveStack();
            Assert.That((own.DamageMarked, other.Zone, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((2, ZoneType.Graveyard, 43, hand)));
        }

        [Test]
        public void NobodyFightsWhenOneOfTheTwoIsGone()
        {
            var game = new TestGame().Main();
            var own = game.Put(0, Creature(3, 3));
            var other = game.Put(1, Creature(2, 2));
            game.Cast(0, Sorcery("Target creature you control fights target creature you don't control."), "G", TestGame.On(own), TestGame.On(other));
            game.Engine.MoveCard(other, ZoneType.Exile);
            game.PassAround();
            Assert.That(own.DamageMarked, Is.Zero);
        }

        // ---------------------------------------------------------------- The stack and other players

        [Test]
        public void AbilitiesThatTriggerWhileOthersGoOnTheStackGoOnTop()
        {
            // Player 1's ability targets player 0's creature. Its ward triggers too late to go below player 1's other ability.
            var game = new TestGame(2).Main();
            game.Put(0, Creature(1, 1, "Ward {1}"));
            game.Put(1, Enchantment("At the beginning of each upkeep, you gain 1 life."));
            game.Put(1, Enchantment("At the beginning of each upkeep, target creature gets +1/+1 until end of turn."));
            game.AdvanceTo(TurnStep.EndStep, 1);
            while (game.State.Step != TurnStep.Upkeep)
            {
                if (game.State.PendingChoice?.Type == ChoiceType.DiscardToHandSize) game.Choose(0);
                else game.Pass();
            }
            game.Choose(ChoiceType.TriggerOrder, "target creature", player: 1);
            Assert.That(game.State.Stack.Select(i => i.ControllerId), Is.EqualTo(new[] { 1, 1, 0 }));
        }

        [Test]
        public void EverybodyDrawsInTurnOrder()
        {
            var game = new TestGame().Main(2);
            var before = game.Events.Count;
            game.Resolve(2, Sorcery("Each player draws a card."), "G");
            Assert.That(game.Events.Skip(before).OfType<CardMoved>().Where(m => m.To == ZoneType.Hand).Select(m => m.OwnerId), Is.EqualTo(new[] { 2, 3, 0, 1 }));
        }

        [Test]
        public void EverybodyChoosesBeforeAnybodyDiscards()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Creature(1, 1), ZoneType.Hand);
            game.Put(1, Creature(1, 1), ZoneType.Hand);
            game.Resolve(0, Sorcery("Each player discards a card."), "G");
            game.Choose(ChoiceType.Card, "Beast", player: 0);
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Player(0).Graveyard.Any(c => c.IsCreature), Is.False);
            game.Choose(ChoiceType.Card, "Beast", player: 1);
            Assert.That(game.State.Players.Select(p => p.Graveyard.Count(c => c.IsCreature)), Is.EqualTo(new[] { 1, 1 }));
        }

        [Test]
        public void ATargetThatLeftAndCameBackIsNotTheSameObject()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            game.Engine.MoveCard(beast, ZoneType.Exile);
            game.Engine.MoveCard(beast, ZoneType.Battlefield, controllerId: 1);
            game.PassAround();
            Assert.That((beast.Zone, beast.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void OnePermanentCannotPayTwoCosts()
        {
            var game = new TestGame().Main();
            var altar = game.Put(0, Creature(1, 1, "Sacrifice this creature, Sacrifice a creature: You gain 5 life."));
            game.AssertRejected(new ActivateAbility(0, altar.InstanceId), "nothing you could sacrifice");
            game.Put(0, Creature(1, 1));
            game.Submit(new ActivateAbility(0, altar.InstanceId));
        }

        [Test]
        public void LifeOfANegativeAmountIsNotGained()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 5, "{G}: You gain life equal to this creature's power."));
            game.Resolve(0, Instant("Target creature gets -4/-0 until end of turn."), "G", TestGame.On(beast));
            game.GiveMana(0, "G");
            game.Submit(new ActivateAbility(0, beast.InstanceId));
            game.ResolveStack();
            Assert.That((beast.Power, game.Player(0).Life), Is.EqualTo((-2, 40)));
        }

        // ---------------------------------------------------------------- Beginning and end of a turn

        [Test]
        public void AbilitiesThatTriggerWhileUntappingWaitForTheUpkeep()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority));
        }

        [Test]
        public void AnEndStepAbilityThatArrivesInTheEndStepWaitsForTheNextOne()
        {
            var game = new TestGame().Main();
            game.AdvanceTo(TurnStep.EndStep);
            game.Resolve(0, Creature(1, 1, "Flash\nAt the beginning of each end step, you gain 1 life."), "G");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void DamageAndEffectsUntilEndOfTurnEndTogether()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2));
            game.Resolve(0, Instant("Target creature gets +0/+3 until end of turn."), "G", TestGame.On(beast));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            Assert.That((beast.Toughness, beast.DamageMarked), Is.EqualTo((5, 3)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((beast.Zone, beast.Toughness, beast.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 2, 0)));
        }

        [Test]
        public void ADiscardInTheCleanupStepCanTriggerAndGivesPriority()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Enchantment("Whenever you discard a card, you gain 1 life."));
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.Cleanup);
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.DiscardToHandSize));
            game.Choose(0);
            Assert.That((game.State.Step, game.State.Decision, game.State.Stack.Count), Is.EqualTo((TurnStep.Cleanup, DecisionType.Priority, 1)));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.PassAround();
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void AfterAnExtraTurnTheNormalOrderGoesOn()
        {
            var game = new TestGame(3).Main();
            game.Resolve(0, TestCards.TimeWarp, "UUUUU", GameTarget.Player(2));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Permanents that leave

        [Test]
        public void ATokenThatLeavesIsNoticedAndThenCeasesToExist()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature leaves the battlefield, you gain 1 life."));
            game.Resolve(0, Sorcery("Create a 1/1 green Beast creature token."), "G");
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", TestGame.On(token));
            game.ResolveStack();
            Assert.That((token.HasLeftGame, game.Player(0).Hand.Contains(token), game.Player(0).Life), Is.EqualTo((true, false, 41)));
        }

        [Test]
        public void AnAuraNoticesTheDeathOfItsCreature()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            var aura = game.Resolve(0, Aura("Enchant creature\nWhen enchanted creature dies, you gain 1 life."), "G", TestGame.On(beast));
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That((aura.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 41)));
        }

        [Test]
        public void TheLegendRuleAlsoCountsBorrowedPermanents()
        {
            var game = new TestGame().Main();
            var queen = MockDecks.Commander("Queen", "{G}", "Elf", 2, 2, "G");
            var own = game.Put(0, queen);
            var borrowed = game.Put(1, queen);
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn."), "G", TestGame.On(borrowed));
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.LegendRule));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == own.InstanceId));
            Assert.That((own.Zone, game.Player(1).Graveyard.Contains(borrowed)), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void APlayerWhoLosesDuringTheirOwnSpellStillLetsTheGameGoOn()
        {
            var game = new TestGame().Main();
            game.Player(0).Life = 2;
            var beast = game.Put(1, Creature(1, 1));
            game.Resolve(0, Sorcery("You lose 2 life. Each opponent sacrifices a creature."), "G");
            Assert.That((game.Player(0).HasLost, beast.Zone, game.State.Decision), Is.EqualTo((true, ZoneType.Graveyard, DecisionType.Priority)));
        }

        // ---------------------------------------------------------------- Triggers in combat, and keywords that are triggers

        [Test]
        public void AttackingTriggersOnceForEachCreatureAndOnceForThePlayer()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you attack, you gain 10 life."));
            var walker = game.Put(1, Planeswalker(5));
            var attackers = Enumerable.Range(0, 2).Select(_ => game.Put(0, Creature(1, 1, "Whenever this creature attacks, you gain 1 life."))).ToList();
            game.Attack((attackers[0], GameTarget.Player(1)), (attackers[1], TestGame.On(walker)));
            while (game.State.Decision == DecisionType.Choice) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(52));
        }

        [Test]
        public void AnnihilatorMakesTheAttackedPlayerSacrifice()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 1, 1, 2 }) game.Put(player, TestGame.Forest);
            game.Attack((game.Put(0, Creature(1, 1, "Annihilator 2")), GameTarget.Player(1)));
            game.PassAround();
            while (game.State.Decision == DecisionType.Choice) game.Choose(0);
            Assert.That((game.Player(1).Battlefield.Count, game.Player(2).Battlefield.Count), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ProwessTriggersForNoncreatureSpellsOnly()
        {
            var game = new TestGame().Main();
            var monk = game.Put(0, Creature(1, 1, "Prowess"));
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(Stats(monk), Is.EqualTo((2, 2)));
            game.Resolve(0, Creature(1, 1), "G");
            Assert.That(Stats(monk), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ExtortTakesOneLifeFromEachOpponent()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "Extort"));
            game.Cast(0, Instant("You gain 1 life."), "GW");
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 44, 39, 39, 39 }));
        }

        [Test]
        public void AfterlifeLeavesFlyingSpirits()
        {
            var game = new TestGame().Main();
            var priest = game.Put(0, Creature(1, 1, "Afterlife 2"));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(priest));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.HasKeyword(Keyword.Flying) && Stats(c) == (1, 1)), Is.EqualTo(2));
        }

        [Test]
        public void AffinityCountsYourArtifacts()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 0, 1 }) game.Put(player, Permanent("Artifact"));
            var golem = game.Put(0, Permanent("Artifact", "Affinity for artifacts", "{3}"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, golem.InstanceId), "mana");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, golem.InstanceId));
        }

        // ---------------------------------------------------------------- Cards

        [Test]
        public void ALandWithAnotherBasicTypeAlsoMakesThatMana()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, TestGame.Forest);
            game.Put(0, Enchantment("Each land is a Swamp in addition to its other land types."));
            Assert.That(land.Effective.ManaOptions.SelectMany(o => o.Produces), Is.EquivalentTo(new[] { ManaType.G, ManaType.B }));
        }

        [Test]
        public void ManaValueLooksAtBothHalvesAndAtTheFront()
        {
            var game = new TestGame().Main();
            var split = game.Put(0, TestCards.TwoFaced("split", Instant("You gain 1 life.", "{1}{G}"), Instant("You gain 2 life.", "{2}{G}")), ZoneType.Hand);
            Assert.That(split.ManaValue, Is.EqualTo(5));
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, split.InstanceId, 0));
            Assert.That(split.ManaValue, Is.EqualTo(2));

            var wolf = game.Put(0, TestCards.TwoFaced("transform", MockDecks.Creature("Villager", "{2}{G}", "Human", 1, 1), MockDecks.Creature("Howler", "", "Wolf", 3, 3)));
            Effects(game).Transform(wolf.InstanceId);
            Assert.That((wolf.Name, wolf.ManaValue), Is.EqualTo(("Howler", 3)));
        }

        // ---------------------------------------------------------------- Cards with two parts

        [Test]
        public void AnOmenIsShuffledIntoTheLibrary()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, TestCards.TwoFaced("adventure", Creature(4, 4), Permanent("Sorcery — Omen", "You gain 3 life.")), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, card.InstanceId, 1));
            game.PassAround();
            Assert.That((game.Player(0).Life, card.Zone, game.Player(0).Library.Contains(card)), Is.EqualTo((43, ZoneType.Library, true)));
        }

        [Test]
        public void AnAbilityDoesNotTurnItsPermanentBackOver()
        {
            var game = new TestGame().Main();
            var wolf = game.Put(0, TestCards.TwoFaced("transform", Creature(2, 2, "{G}: Transform this creature."), Creature(4, 4, "{G}: Transform this creature.")));
            game.GiveMana(0, "GG");
            game.Submit(new ActivateAbility(0, wolf.InstanceId));
            game.Submit(new ActivateAbility(0, wolf.InstanceId));
            game.ResolveStack();
            Assert.That(wolf.CurrentFaceIndex, Is.EqualTo(1));
        }
    }
}

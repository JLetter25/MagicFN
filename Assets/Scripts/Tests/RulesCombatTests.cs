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
    /// Combat as the Comprehensive Rules describe it (sections 506 to 511, and the keywords that change it). RULES.md
    /// lists which rule each test is for.
    /// </summary>
    public sealed class RulesCombatTests
    {
        private static void BecomeNoncreature(TestGame game, CardInstance card)
        {
            // No card the engine knows says this, but the rule matters for permanents that are animated for a while.
            card.CopiedFace = CardCharacteristics.Of(MockDecks.Card("Idle Machine", "{G}", "Artifact", "", 3, 3), 0);
            game.State.Touch();
        }

        // ---------------------------------------------------------------- Taking part in combat

        [Test]
        public void ACreatureThatStopsBeingOneLeavesCombat()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3));
            game.Attack((attacker, GameTarget.Player(1)));
            BecomeNoncreature(game, attacker);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void AnAttackerThatChangesControllerLeavesCombat()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3));
            game.Attack((attacker, GameTarget.Player(1)));
            game.PassAround();
            game.Pass();
            game.Resolve(1, Instant("Gain control of target creature until end of turn."), "G", TestGame.On(attacker));
            Assert.That(game.State.Combat.Attackers, Is.Empty);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void APlaneswalkerThatLeftAndCameBackIsNotAttackedAnyMore()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(5));
            var attacker = game.Put(0, Creature(3, 3));
            game.Attack((attacker, TestGame.On(walker)));
            game.Engine.MoveCard(walker, ZoneType.Exile);
            game.Engine.MoveCard(walker, ZoneType.Battlefield, controllerId: 1);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(walker.Loyalty, Is.EqualTo(5), "It is a new object, and nothing attacks it.");
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "The damage does not go to its controller instead.");
        }

        [Test]
        public void APlaneswalkerThatChangesControllerIsNotAttackedAnyMore()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(5));
            var attacker = game.Put(0, Creature(3, 3, "Trample"));
            game.Attack((attacker, TestGame.On(walker)));
            game.Resolve(0, Instant("Gain control of target permanent until end of turn."), "G", TestGame.On(walker));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(walker.Loyalty, Is.EqualTo(5));
        }

        [Test]
        public void TheControllerOfALostPlaneswalkerStillBlocks()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(5));
            var attacker = game.Put(0, Creature(3, 3));
            var blocker = game.Put(1, Creature(3, 3));
            game.Attack((attacker, TestGame.On(walker)));
            game.Engine.MoveCard(walker, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)));
            game.PassAround();
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TappingABlockerDoesNotStopItsBlockOrItsDamage()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3));
            var blocker = game.Put(1, Creature(3, 3));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.Resolve(0, Instant("Tap target creature."), "G", TestGame.On(blocker));
            Assert.That(blocker.IsTapped, Is.True);
            game.PassAround();
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EvasionGainedAfterBlocksComesTooLate()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3));
            var blocker = game.Put(1, Creature(1, 1));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", TestGame.On(attacker));
            game.PassAround();
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void OneAttackCanSpreadOverSeveralPlayersAndPlaneswalkers()
        {
            var game = new TestGame().Main();
            var walker = game.Put(2, Planeswalker(4));
            var creatures = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature(2, 2))).ToList();
            game.Attack((creatures[0], GameTarget.Player(1)), (creatures[1], TestGame.On(walker)), (creatures[2], GameTarget.Player(3)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(new[] { 1, 2, 3 }.Select(i => game.Player(i).Life), Is.EqualTo(new[] { 38, 40, 38 }));
            Assert.That(walker.Loyalty, Is.EqualTo(2));
        }

        [Test]
        public void YouCannotAttackYourOwnPlaneswalkerOrBlockForSomebodyElse()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2));
            var own = game.Put(0, Planeswalker(4));
            var bystander = game.Put(2, Creature(2, 2));
            var defender = game.Put(1, Creature(2, 2));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(attacker.InstanceId, TestGame.On(own))), "Only an opponent");
            game.Attack((attacker, GameTarget.Player(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(bystander.InstanceId, attacker.InstanceId)), "you control");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(defender.InstanceId, attacker.InstanceId)));
        }

        // ---------------------------------------------------------------- Combat damage

        [Test]
        public void CombatDamageIsDealtAtTheSameTime()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2));
            var blocker = game.Put(1, Creature(2, 2));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.PassAround();
            Assert.That(new[] { attacker.Zone, blocker.Zone }, Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void PowerOfZeroOrLessDealsNoDamage()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 5, "Lifelink"));
            game.Attack((attacker, GameTarget.Player(1)));
            game.Resolve(0, Instant("Target creature gets -3/-0 until end of turn."), "G", TestGame.On(attacker));
            Assert.That(attacker.Power, Is.EqualTo(-2));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 40)));
        }

        [Test]
        public void LosingFirstStrikeAfterTheFirstStepDoesNotGiveASecondHit()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2));
            var giver = game.Put(0, Aura("Enchant creature\nEnchanted creature has first strike."));
            giver.AttachedToId = attacker.InstanceId;
            game.Attack((attacker, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            game.Engine.MoveCard(giver, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void GainingFirstStrikeAfterTheFirstStepStillAllowsTheNormalHit()
        {
            var game = new TestGame().Main();
            var fast = game.Put(0, Creature(1, 1, "First strike"));
            var slow = game.Put(0, Creature(2, 2));
            game.Attack((fast, GameTarget.Player(1)), (slow, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.Resolve(0, Instant("Target creature gains first strike until end of turn."), "G", TestGame.On(slow));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void DoubleStrikeGainedAfterTheFirstStepStillHitsOnce()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2, "First strike"));
            game.Attack((attacker, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage);
            game.Resolve(0, Instant("Target creature gains double strike until end of turn."), "G", TestGame.On(attacker));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(36), "It has double strike when the second step begins.");
        }

        // ---------------------------------------------------------------- Keywords

        [Test]
        public void TrampleAndDeathtouchNeedOnlyOneDamagePerBlocker()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(5, 5, "Trample, deathtouch"));
            var blockers = new[] { game.Put(1, Creature(1, 6)), game.Put(1, Creature(1, 7)) };
            game.Fight(attacker, GameTarget.Player(1), blockers);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(blockers.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TrampleCountsDamageThatTheBlockerAlreadyHas()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(5, 5, "Trample"));
            var blocker = game.Put(1, Creature(1, 4));
            blocker.DamageMarked = 3;
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void TrampleIgnoresThatTheBlockerIsProtectedOrIndestructible()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(5, 5, "Trample"));
            var blocker = game.Put(1, Creature(1, 2, "Protection from green\nIndestructible"));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "Lethal damage has to be assigned, not dealt.");
            Assert.That(blocker.DamageMarked, Is.Zero);
        }

        [Test]
        public void ATramplerWhoseBlockerIsGoneDealsAllItsDamage()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(5, 5, "Trample"));
            var blocker = game.Put(1, Creature(1, 4));
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.Engine.MoveCard(blocker, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void DeathtouchOnlyMattersUntilTheNextCheck()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 1, "Deathtouch"));
            var blocker = game.Put(1, Creature(0, 9));
            var shield = game.Put(1, Aura("Enchant creature\nEnchanted creature has indestructible."));
            shield.AttachedToId = blocker.InstanceId;
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.PassAround();
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(shield, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Battlefield), "It was dealt deathtouch damage before the last check.");
        }

        [Test]
        public void DamageStaysWhenIndestructibleEnds()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2));
            var shield = game.Put(1, Aura("Enchant creature\nEnchanted creature has indestructible."));
            shield.AttachedToId = bear.InstanceId;
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(shield, ZoneType.Graveyard);
            game.Pass();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SeveralInstancesOfLifelinkCountOnce()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2, "Lifelink"));
            game.Put(0, Enchantment("Creatures you control have lifelink."));
            game.Attack((attacker, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void LifelinkIsRememberedWhenTheSourceIsGone()
        {
            var game = new TestGame().Main();
            var shooter = game.Put(0, Creature(1, 1, "Sacrifice this creature: It deals 2 damage to any target."));
            game.Put(0, Enchantment("Creatures you control have lifelink."));
            game.Submit(new ActivateAbility(0, shooter.InstanceId, targets: new[] { GameTarget.Player(1) }));
            Assert.That(shooter.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void DeathtouchIsRememberedWhenTheSourceIsGone()
        {
            var game = new TestGame().Main();
            var shooter = game.Put(0, Creature(1, 1, "Sacrifice this creature: It deals 1 damage to any target."));
            game.Put(0, Enchantment("Creatures you control have deathtouch."));
            var giant = game.Put(1, Creature(9, 9));
            game.Submit(new ActivateAbility(0, shooter.InstanceId, targets: new[] { TestGame.On(giant) }));
            game.PassAround();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LifelinkOfABorrowedSourceGoesToItsLastController()
        {
            var game = new TestGame().Main();
            var shooter = game.Put(1, Creature(1, 1, "Lifelink\nSacrifice this creature: It deals 2 damage to any target."));
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn."), "G", TestGame.On(shooter));
            game.Submit(new ActivateAbility(0, shooter.InstanceId, targets: new[] { GameTarget.Player(2) }));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 40)));
        }

        [Test]
        public void DamageThatOneSourceDealsAtOnceIsOneEvent()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(5, 5, "Trample, lifelink\nWhenever this creature deals combat damage, draw a card."));
            game.Put(0, Enchantment("Whenever you gain life, each opponent loses 1 life."));
            var blockers = new[] { game.Put(1, Creature(1, 2)), game.Put(1, Creature(1, 2)) };
            var hand = game.Player(0).Hand.Count;
            game.Fight(attacker, GameTarget.Player(1), blockers);
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
            Assert.That(game.Player(2).Life, Is.EqualTo(39), "Life was gained once.");
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
        }

        [Test]
        public void SeveralSourcesWithLifelinkGainLifeSeparately()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you gain life, each opponent loses 1 life."));
            var attackers = new[] { game.Put(0, Creature(1, 1, "Lifelink")), game.Put(0, Creature(1, 1, "Lifelink")) };
            game.Attack((attackers[0], GameTarget.Player(1)), (attackers[1], GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
        }

        [Test]
        public void ADamageTriggerForPlayersCountsEachPlayer()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to each opponent.\nWhenever this creature deals damage to an opponent, you gain 1 life."));
            game.Submit(new ActivateAbility(0, pinger.InstanceId));
            game.PassAround();
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ToxicAddsPoisonToTheNormalDamage()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2, "Toxic 3"));
            game.Attack((attacker, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, game.Player(1).PoisonCounters), Is.EqualTo((38, 3)));
        }

        [Test]
        public void InfectOnlyMattersForPlayersAndCreatures()
        {
            var game = new TestGame().Main();
            var walker = game.Put(1, Planeswalker(5));
            var attacker = game.Put(0, Creature(2, 2, "Infect"));
            game.Attack((attacker, TestGame.On(walker)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(walker.Loyalty, Is.EqualTo(3));
            Assert.That(game.Player(1).PoisonCounters, Is.Zero);
        }

        [Test]
        public void ACreatureWithMenaceStaysBlockedByOneOfTwoBlockers()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3, "Menace"));
            var blockers = new[] { game.Put(1, Creature(1, 1)), game.Put(1, Creature(1, 1)) };
            game.Fight(attacker, GameTarget.Player(1), blockers);
            game.Engine.MoveCard(blockers[0], ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(blockers[1].Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void VigilanceLostAfterAttackingDoesNotTap()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(3, 3));
            var giver = game.Put(0, Enchantment("Creatures you control have vigilance."));
            game.Attack((attacker, GameTarget.Player(1)));
            game.Engine.MoveCard(giver, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(attacker.IsTapped, Is.False);
        }

        [TestCase("Shadow", "", false)]
        [TestCase("", "Shadow", false)]
        [TestCase("Shadow", "Shadow", true)]
        [TestCase("Horsemanship", "", false)]
        [TestCase("Horsemanship", "Horsemanship", true)]
        [TestCase("Flying", "Reach", true)]
        [TestCase("Flying", "", false)]
        [TestCase("Fear", "", false)]
        [TestCase("Intimidate", "", true, TestName = "Intimidate lets a creature of the same color block")]
        [TestCase("Forestwalk", "", false)]
        [TestCase("Islandwalk", "", true)]
        [TestCase("Protection from green", "", false)]
        [TestCase("Protection from red", "", true)]
        [TestCase("Skulk", "", false)]
        public void EvasionDecidesWhoCanBlock(string attackerText, string blockerText, bool canBlock)
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 2, attackerText));
            var blocker = game.Put(1, Creature(3, 3, blockerText));
            game.Put(1, TestGame.Forest);
            game.Attack((attacker, GameTarget.Player(1)));
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == blocker.InstanceId), Is.EqualTo(canBlock));
        }
    }
}

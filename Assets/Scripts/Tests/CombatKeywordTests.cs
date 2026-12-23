using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class CombatKeywordTests
    {
        private static readonly GameTarget Defender = GameTarget.Player(1);

        private static CardDefinition Creature(int power, int toughness, string text = "", string cost = "{G}") =>
            MockDecks.Creature($"{power}/{toughness} {text}", cost, "Beast", power, toughness, text);

        private static bool HadFirstStrikeStep(TestGame game) => game.Events.OfType<PhaseChanged>().Any(e => e.Step == TurnStep.FirstStrikeDamage);

        [Test]
        public void FirstStrikeKillsABlockerBeforeItStrikesBack()
        {
            var game = new TestGame();
            var knight = game.Put(0, Creature(2, 2, "First strike"));
            var bear = game.Put(1, Creature(2, 2));
            game.Fight(knight, Defender, bear);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(knight.DamageMarked, Is.Zero);
            Assert.That(HadFirstStrikeStep(game), Is.True);
        }

        [Test]
        public void TheExtraDamageStepOnlyExistsWhenItMatters()
        {
            var game = new TestGame();
            game.Put(0, Creature(2, 2, "First strike")); // Stays at home.
            game.Fight(game.Put(0, Creature(3, 3)), Defender);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(HadFirstStrikeStep(game), Is.False);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void DoubleStrikeDealsDamageTwice()
        {
            var game = new TestGame();
            game.Fight(game.Put(0, Creature(3, 3, "Double strike")), Defender);
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            Assert.That(game.Events.OfType<DamageDealt>().Select(d => d.Amount), Is.EqualTo(new[] { 3, 3 }));
        }

        [TestCase("Double strike", 40)] // Still blocked, although the blocker is dead by the second strike.
        [TestCase("Double strike, trample", 36)] // 1 over the blocker, and then all 3.
        public void DoubleStrikeAgainstABlockerThatDiesInBetween(string text, int life)
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(3, 3, text));
            var blocker = game.Put(1, Creature(3, 2));
            game.Fight(attacker, Defender, blocker);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(attacker.DamageMarked, Is.Zero);
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void DeathtouchKillsAnythingThatCanBeDestroyed()
        {
            var game = new TestGame();
            var snake = game.Put(1, Creature(1, 1, "Deathtouch"));
            var giant = game.Put(0, Creature(5, 5));
            game.Fight(giant, Defender, snake);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(snake.Zone, Is.EqualTo(ZoneType.Graveyard));

            var golem = game.Put(0, Creature(1, 5, "Indestructible"));
            var viper = game.Put(1, Creature(1, 2, "Deathtouch"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Fight(golem, Defender, viper);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("Trample", 0, 39)] // 3 and 1 are lethal, so 1 is left.
        [TestCase("Trample, deathtouch", 0, 37)] // 1 for each blocker is enough.
        [TestCase("Trample", 2, 37)] // Damage that is already there counts.
        public void TrampleSendsOnlyTheExcessThrough(string text, int damageBefore, int life)
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(5, 5, text));
            var blockers = new[] { game.Put(1, Creature(1, 3)), game.Put(1, Creature(1, 1)) };
            blockers[0].DamageMarked = damageBefore;
            game.Fight(attacker, Defender, blockers);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(blockers.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void TrampleGoesOnToTheAttackedPlaneswalker()
        {
            var game = new TestGame();
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 5));
            var attacker = game.Put(0, Creature(4, 4, "Trample"));
            game.Fight(attacker, TestGame.On(walker), game.Put(1, Creature(1, 1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(walker.Loyalty, Is.EqualTo(2));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void LifelinkSavesAPlayerWhoWouldDieFromTheSameCombat()
        {
            var game = new TestGame();
            game.Player(1).Life = 3;
            var unblocked = game.Put(0, Creature(3, 3));
            var blocked = game.Put(0, Creature(2, 2));
            var healer = game.Put(1, Creature(2, 4, "Lifelink"));
            game.Attack((unblocked, Defender), (blocked, Defender));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(healer.InstanceId, blocked.InstanceId)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).HasLost, Is.False);
            Assert.That(game.Player(1).Life, Is.EqualTo(2));
        }

        [Test]
        public void InfectGivesPoisonToPlayersAndCountersToCreatures()
        {
            var game = new TestGame();
            game.Player(1).PoisonCounters = 7;
            var blight = game.Put(0, Creature(3, 3, "Infect"));
            var wall = game.Put(2, Creature(0, 5));
            game.Fight(blight, GameTarget.Player(2), wall);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((wall.Power, wall.Toughness, wall.DamageMarked), Is.EqualTo((-3, 2, 0)));

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Fight(blight, Defender);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(10));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void ProtectionStopsBlocksDamageAndTargets()
        {
            var game = new TestGame();
            var paladin = game.Put(0, Creature(2, 2, "Protection from red"));
            var goblin = game.Put(1, Creature(3, 3, "", "{R}"));
            var bear = game.Put(1, Creature(2, 3));
            game.Attack((paladin, Defender));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(goblin.InstanceId, paladin.InstanceId)), "protection");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, paladin.InstanceId)));

            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, bolt.InstanceId, targets: new[] { TestGame.On(paladin) }), "protection");
            game.Resolve(0, MockDecks.Card("Fire Storm", "{R}", "Instant", "Fire Storm deals 5 damage to each creature."), "R");
            Assert.That(paladin.DamageMarked, Is.Zero);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("Hexproof", false, true)]
        [TestCase("Shroud", false, false)]
        [TestCase("Hexproof from white", true, true)]
        public void HexproofAndShroudLimitWhoCanTarget(string keyword, bool byOpponent, bool byController)
        {
            var game = new TestGame().Main();
            var creature = game.Put(0, Creature(2, 2, keyword));
            var bolts = new[] { game.Put(0, TestCards.LightningBolt, ZoneType.Hand), game.Put(1, TestCards.LightningBolt, ZoneType.Hand) };
            game.GiveMana(0, "R");
            game.GiveMana(1, "R");

            bool CanTarget(int player) => ActionRules.GetError(game.State,
                new CastSpell(player, bolts[player].InstanceId, targets: new[] { TestGame.On(creature) })) == null;
            Assert.That(CanTarget(0), Is.EqualTo(byController));
            game.Pass();
            Assert.That(CanTarget(1), Is.EqualTo(byOpponent));
        }

        [Test]
        public void SomeCreaturesHaveToAttack()
        {
            var game = new TestGame();
            var berserker = game.Put(0, Creature(2, 2, "This creature attacks each combat if able."));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.PassAround();
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().All(a => a.Attacks.Count > 0), Is.True);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(berserker.InstanceId, GameTarget.Player(2))));

            game.Put(0, Creature(1, 1));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            berserker.IsTapped = true;
            game.PassAround();
            game.Submit(new DeclareAttackers(0)); // It is not able to, and the other creature does not have to.
        }

        [Test]
        public void TheAttackingPlayerDividesDamageAmongSeveralBlockers()
        {
            var game = new TestGame(options: new GameOptions());
            var attacker = game.Put(0, Creature(5, 5, "Trample"));
            var small = game.Put(1, Creature(0, 1));
            var big = game.Put(1, Creature(0, 3));
            game.Fight(attacker, Defender, small, big);
            game.PassAround();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId), Is.EqualTo((DecisionType.AssignDamage, 0)));

            AssignDamage Assign(int toSmall, int toBig, int toPlayer) => new AssignDamage(0, attacker.InstanceId,
                new DamageAssignment(TestGame.On(small), toSmall), new DamageAssignment(TestGame.On(big), toBig), new DamageAssignment(Defender, toPlayer));
            game.AssertRejected(Assign(1, 3, 0), "exactly 5");
            game.AssertRejected(Assign(1, 2, 2), "lethal damage");
            game.AssertRejected(new PassPriority(0), "assigned first");
            game.Submit(Assign(0, 5, 0));
            Assert.That(big.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield), "The player may ignore a blocker.");
        }

        [Test]
        public void TheSuggestedDivisionIsAlwaysLegal()
        {
            var game = new TestGame(options: new GameOptions());
            var attacker = game.Put(0, Creature(6, 6, "Trample, deathtouch"));
            var blockers = Enumerable.Range(1, 3).Select(i => game.Put(1, Creature(0, i))).ToArray();
            game.Fight(attacker, Defender, blockers);
            game.PassAround();
            var suggestion = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<AssignDamage>().First();
            game.Submit(suggestion);
            Assert.That(blockers.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void WardCountersUnlessItsCostIsPaid()
        {
            var game = new TestGame().Main();
            var warded = game.Put(1, Creature(2, 2, "Ward {2}"));
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(warded));
            Assert.That(game.State.Stack.Last().ControllerId, Is.EqualTo(1), "Ward triggers above the spell.");
            game.PassAround();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard), "Nobody is asked about a cost that cannot be paid.");
            Assert.That(warded.Zone, Is.EqualTo(ZoneType.Battlefield));

            game.Cast(0, TestCards.LightningBolt, "RGG", TestGame.On(warded));
            game.PassAround();
            game.Choose(ChoiceType.Payment, "Pay {2}", 0);
            game.PassAround();
            Assert.That(warded.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void WardCanCostLifeAndIgnoresItsOwnController()
        {
            var game = new TestGame().Main();
            var warded = game.Put(1, Creature(2, 2, "Ward—Pay 3 life."));
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(warded));
            game.PassAround();
            game.Choose(ChoiceType.Payment, "Don't pay");
            Assert.That(warded.Zone, Is.EqualTo(ZoneType.Battlefield));

            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(warded));
            game.PassAround();
            game.Choose(ChoiceType.Payment, "Pay 3 life");
            Assert.That(game.Player(0).Life, Is.EqualTo(37));

            var own = game.Put(0, Creature(2, 2, "Ward {2}"));
            game.PassAround();
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(own));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
        }
    }
}

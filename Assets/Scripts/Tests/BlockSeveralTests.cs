using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>Creatures that can block more than one attacker, by the rules 509.1a, 509.3 and 510.1d.</summary>
    public sealed class BlockSeveralTests
    {
        private static readonly GameTarget Defender = GameTarget.Player(1);

        private static BlockDeclaration Block(CardInstance blocker, CardInstance attacker) => new BlockDeclaration(blocker.InstanceId, attacker.InstanceId);

        private static DeclareBlockers Blocks(CardInstance blocker, params CardInstance[] attackers) => new DeclareBlockers(1, attackers.Select(a => Block(blocker, a)).ToArray());

        /// <summary>Attacks with creatures of these sizes, up to where player 1 blocks.</summary>
        private static CardInstance[] Attack(TestGame game, params (int Power, int Toughness)[] sizes)
        {
            var attackers = sizes.Select(s => game.Put(0, Creature(s.Power, s.Toughness))).ToArray();
            game.Attack(attackers.Select(a => (a, Defender)).ToArray());
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            return attackers;
        }

        [Test]
        public void BraveTheSandsLetsEachCreatureBlockTwo()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Brave the Sands"));
            var blocker = game.Put(1, Creature(1, 9));
            var attackers = Attack(game, (2, 2), (3, 3), (4, 4));
            Assert.That(CardReasonsOf(game, blocker), Does.Contain("an block an additional creature"));
            game.AssertRejected(Blocks(blocker, attackers), "no more than 2");
            game.AssertRejected(Blocks(blocker, attackers[0], attackers[0]), "only once");
            game.Submit(Blocks(blocker, attackers[0], attackers[1]));
            game.PassAround();
            Assert.That((game.Player(1).Life, blocker.DamageMarked), Is.EqualTo((36, 5)), "Both hit the blocker, and only the third the player.");
        }

        [Test]
        public void SeveralOfTheseCardsCountTogether()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Brave the Sands"));
            game.Put(1, Real("High Ground"));
            var giant = game.Put(1, Real("Two-Headed Giant of Foriys"));
            var attackers = Attack(game, (1, 1), (1, 1), (1, 1), (1, 1), (1, 1));
            game.AssertRejected(Blocks(giant, attackers), "no more than 4");
            game.Submit(Blocks(giant, attackers.Take(4).ToArray()));
        }

        [Test]
        public void WithoutSuchACardACreatureBlocksOnlyOne()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Brave the Sands")); // This one is the opponent's.
            var blocker = game.Put(1, Creature(1, 9));
            var attackers = Attack(game, (1, 1), (1, 1));
            game.AssertRejected(Blocks(blocker, attackers), "only block one");
        }

        [TestCase("Wall of Glare")]
        [TestCase("Palace Guard")]
        [TestCase("Watcher in the Web")]
        public void SomeCreaturesBlockAWholeRow(string name)
        {
            var game = new TestGame(2).Main();
            var blocker = game.Put(1, Real(name));
            var attackers = Attack(game, Enumerable.Repeat((0, 1), 8).ToArray());
            game.Submit(Blocks(blocker, attackers));
            Assert.That(game.State.Combat.Attackers.All(a => a.IsBlocked), Is.True);
        }

        [Test]
        public void AnAuraAndASpellCanGrantIt([Values] bool isSpell)
        {
            var game = new TestGame(2).Main(1);
            var blocker = game.Put(1, Creature(0, 5));
            if (!isSpell) game.Resolve(1, Real("Entangler"), "WWWW", TestGame.On(blocker));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            if (isSpell) game.Pass();
            if (isSpell) game.Resolve(1, Real("Valor Made Real"), "W", TestGame.On(blocker));
            var attackers = Attack(game, (1, 1), (1, 1), (1, 1));
            game.Submit(Blocks(blocker, attackers));
            game.PassAround();
            Assert.That((blocker.DamageMarked, game.Player(1).Life), Is.EqualTo((3, 40)));
            Assert.That(CardReasonsOf(game, blocker), Is.EqualTo("Can block any number of creatures from " + (isSpell ? "Valor Made Real, until end of turn" : "Entangler")));
        }

        private static string CardReasonsOf(TestGame game, CardInstance card) => string.Join("; ",
            new TableView(game.State, 1).Seats[1].FrontRow.Single(c => c.CardIds.Contains(card.InstanceId)).Reasons.Where(r => !r.Contains("damage this turn")));

        [Test]
        public void TheDefendingPlayerDividesTheDamageOfTheBlocker()
        {
            var game = new TestGame(options: new GameOptions());
            var guard = game.Put(1, Real("Palace Guard"));
            guard.AddCounters("+1/+1", 3);
            var attackers = Attack(game, (1, 2), (1, 3));
            game.Submit(Blocks(guard, attackers));
            game.PassAround();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId), Is.EqualTo((DecisionType.AssignDamage, 1)));

            AssignDamage Assign(int first, int second) => new AssignDamage(1, guard.InstanceId,
                new DamageAssignment(TestGame.On(attackers[0]), first), new DamageAssignment(TestGame.On(attackers[1]), second));
            game.AssertRejected(Assign(4, 4), "exactly 4");
            game.AssertRejected(new AssignDamage(1, guard.InstanceId, new DamageAssignment(GameTarget.Player(0), 4)), "that it blocks");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<AssignDamage>().First().Parts.Select(p => p.Amount), Is.EqualTo(new[] { 2, 2 }));
            game.Submit(Assign(1, 3));
            Assert.That(attackers.Select(a => a.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
            Assert.That(attackers[0].DamageMarked, Is.EqualTo(1));
        }

        [Test]
        public void AnAttackerWithSeveralBlockersIsDividedBeforeTheBlocker()
        {
            var game = new TestGame(options: new GameOptions());
            var guard = game.Put(1, Real("Palace Guard"));
            var helper = game.Put(1, Creature(0, 5));
            var attackers = Attack(game, (3, 3), (1, 1));
            game.Submit(new DeclareBlockers(1, Block(guard, attackers[0]), Block(guard, attackers[1]), Block(helper, attackers[0])));
            game.PassAround();
            Assert.That((game.State.AssigningCardId.Value, game.State.DecisionPlayerId), Is.EqualTo((attackers[0].InstanceId, 0)));
            game.Submit(new AssignDamage(0, attackers[0].InstanceId, new DamageAssignment(TestGame.On(helper), 3)));
            Assert.That((game.State.AssigningCardId.Value, game.State.DecisionPlayerId), Is.EqualTo((guard.InstanceId, 1)));
            game.Submit(new AssignDamage(1, guard.InstanceId, new DamageAssignment(TestGame.On(attackers[1]), 1)));
            Assert.That((guard.DamageMarked, helper.DamageMarked, attackers[0].DamageMarked, attackers[1].Zone), Is.EqualTo((1, 3, 0, ZoneType.Graveyard)));
        }

        // Rule 702.19b: what other attackers deal to the same blocker in the same step counts for how much damage is lethal.
        [TestCase("Trample", 5, "Trample", 5, 36)] // 6 of the 10 are enough together.
        [TestCase("Trample", 3, "Trample", 4, 39)] // The first one deals 3, and the second one adds what is missing.
        [TestCase("Trample", 5, "", 4, 37)] // The other one deals all of its 4 to the blocker.
        [TestCase("", 4, "Trample", 5, 37)]
        [TestCase("Trample", 5, "Deathtouch", 1, 35)] // Any damage from deathtouch is lethal.
        [TestCase("Trample, deathtouch", 5, "Trample", 5, 31)]
        [TestCase("Trample", 5, "First strike", 4, 37)] // This damage is already there.
        [TestCase("Trample, first strike", 5, "Trample", 5, 36)]
        [TestCase("Trample", 5, "", 0, 40)]
        public void TrampleCountsWhatOthersDealToTheSameBlocker(string first, int firstPower, string second, int secondPower, int life)
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("Brave the Sands"));
            var blocker = game.Put(1, Creature(0, 6));
            var attackers = new[] { game.Put(0, Creature(firstPower, 9, first)), game.Put(0, Creature(secondPower, 9, second)) };
            game.Attack(attackers.Select(a => (a, Defender)).ToArray());
            game.PassAround();
            game.Submit(Blocks(blocker, attackers));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void TheDivisionOfOneAttackerCountsForTheNext()
        {
            var game = new TestGame(2, options: new GameOptions()).Main();
            game.Put(1, Real("Brave the Sands"));
            var (shared, own) = (game.Put(1, Creature(0, 6)), game.Put(1, Creature(0, 2)));
            var attackers = new[] { game.Put(0, Creature(6, 9, "Trample")), game.Put(0, Creature(4, 9)), game.Put(0, Creature(5, 9, "Trample")) };
            game.Attack(attackers.Select(a => (a, Defender)).ToArray());
            game.PassAround();
            game.Submit(new DeclareBlockers(1, Block(shared, attackers[0]), Block(own, attackers[0]), Block(shared, attackers[1])));
            game.PassAround();
            Assert.That((game.State.Decision, game.State.AssigningCardId), Is.EqualTo((DecisionType.AssignDamage, (int?)attackers[0].InstanceId)));
            AssignDamage Assign(int toShared, int toOwn, int beyond) => new AssignDamage(0, attackers[0].InstanceId, new DamageAssignment(TestGame.On(shared), toShared),
                new DamageAssignment(TestGame.On(own), toOwn), new DamageAssignment(Defender, beyond));
            game.AssertRejected(Assign(1, 2, 3), "lethal");
            game.AssertRejected(Assign(2, 1, 3), "lethal");
            game.Submit(Assign(2, 2, 2));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, shared.Zone, own.Zone), Is.EqualTo((40 - 2 - 5, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ABlockerWithDoubleStrikeDividesItsDamageTwice()
        {
            var game = new TestGame(options: new GameOptions());
            game.Put(1, Real("High Ground"));
            var blocker = game.Put(1, Creature(2, 9, "Double strike"));
            var attackers = Attack(game, (1, 3), (1, 3));
            game.Submit(Blocks(blocker, attackers));
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.FirstStrikeDamage));
            game.Submit(new AssignDamage(1, blocker.InstanceId, new DamageAssignment(TestGame.On(attackers[0]), 2)));
            game.PassAround();
            Assert.That((game.State.Step, game.State.Decision), Is.EqualTo((TurnStep.CombatDamage, DecisionType.AssignDamage)), "It is asked again.");
            game.Submit(new AssignDamage(1, blocker.InstanceId, new DamageAssignment(TestGame.On(attackers[0]), 1), new DamageAssignment(TestGame.On(attackers[1]), 1)));
            Assert.That((attackers[0].Zone, attackers[1].DamageMarked, blocker.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1, 2)));
        }

        [Test]
        public void WhenOneAttackerIsGoneTheOtherGetsAllTheDamage()
        {
            var game = new TestGame(options: new GameOptions());
            game.Put(1, Real("High Ground"));
            var blocker = game.Put(1, Creature(4, 9));
            var attackers = Attack(game, (1, 3), (1, 5));
            game.Submit(Blocks(blocker, attackers));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(attackers[0]));
            game.PassAround();
            Assert.That(game.State.Decision, Is.Not.EqualTo(DecisionType.AssignDamage));
            Assert.That(attackers[1].DamageMarked, Is.EqualTo(4));
        }

        [Test]
        public void WheneverThisBlocksHappensOnceButPerCreatureForACreature()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("High Ground"));
            var blocker = game.Put(1, Creature(0, 9, "Whenever this creature blocks, you gain 1 life.\nWhenever this creature blocks a creature, you gain 10 life."));
            var attackers = Attack(game, (0, 3), (0, 3));
            game.Submit(Blocks(blocker, attackers));
            while (game.State.Decision == DecisionType.Choice) game.Choose(0); // The order of the triggers.
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(61));
        }

        [Test]
        public void LureTakesOnlyOneOfTheBlocks()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("High Ground"));
            var blocker = game.Put(1, Creature(0, 9));
            var lured = game.Put(0, Creature(1, 1));
            var other = game.Put(0, Creature(1, 1));
            game.Resolve(0, Real("Lure"), "GGG", TestGame.On(lured));
            game.Attack((other, Defender), (lured, Defender));
            game.PassAround();
            game.AssertRejected(Blocks(blocker, other), "has to block");
            Assert.That(LegalActionGenerator.GetSmallestBlock(game.State, 1).Blocks.Count, Is.EqualTo(1));
            game.Submit(Blocks(blocker, other, lured));
        }

        [Test]
        public void TwoLuredAttackersHaveToBeBlockedByOneThatCan()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Real("High Ground"));
            var blocker = game.Put(1, Creature(0, 9));
            var lured = new[] { game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)) };
            foreach (var one in lured) game.Resolve(0, Real("Lure"), "GGG", TestGame.On(one));
            game.Attack(lured.Select(l => (l, Defender)).ToArray());
            game.PassAround();
            game.AssertRejected(Blocks(blocker, lured[0]), "has to block");
            Assert.That(LegalActionGenerator.GetSmallestBlock(game.State, 1).Blocks.Count, Is.EqualTo(2));
        }

        [Test]
        public void SilentArbiterCountsBlockersAndNotBlocks()
        {
            var game = new TestGame(2).Main();
            var guard = game.Put(1, Real("Palace Guard"));
            var helper = game.Put(1, Creature(0, 5));
            var attackers = new[] { game.Put(0, Creature(1, 1)), game.Put(0, Creature(1, 1)) };
            game.Attack(attackers.Select(a => (a, Defender)).ToArray());
            game.Put(1, Real("Silent Arbiter"));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, Block(guard, attackers[0]), Block(helper, attackers[1])), "No more than 1");
            game.Submit(Blocks(guard, attackers));
        }

        [Test]
        public void ABotUsesItToStayAlive()
        {
            var game = new TestGame(2).Main();
            game.Player(1).Life = 3;
            var guard = game.Put(1, Real("Palace Guard"));
            Attack(game, (3, 3), (3, 3), (3, 3));
            var blocks = (DeclareBlockers)new BasicBot(1).Choose(game.State);
            game.Submit(blocks);
            Assert.That((blocks.Blocks.Count, blocks.Blocks.All(b => b.BlockerId == guard.InstanceId)), Is.EqualTo((3, true)));
        }

        // ---------------------------------------------------------------- Choosing it at the table

        private const int Guard = 10;
        private const int Bear = 11;
        private static readonly GameTarget A = GameTarget.Card(1);
        private static readonly GameTarget B = GameTarget.Card(2);
        private static readonly GameTarget C = GameTarget.Card(3);

        /// <summary>The Guard can block two attackers, and the Bear one.</summary>
        private static CombatPicks Create() => new CombatPicks(false, new[] { Guard, Bear }.SelectMany(c => new[] { A, B, C }.Select(t => (c, t))),
            most: new System.Collections.Generic.Dictionary<int, int> { [Guard] = 2 });

        [Test]
        public void ClickingAgainAsksForAnotherAttacker()
        {
            var picks = Create();
            picks.Pick(Guard);
            picks.Choose(A);
            Assert.That(picks.CanTakeMore(Guard), Is.True);
            picks.Pick(Guard);
            Assert.That((picks.Undecided.Single(), picks.Targets[Guard].Single()), Is.EqualTo((Guard, A)));
            picks.Choose(C);
            Assert.That(picks.Targets[Guard], Is.EqualTo(new[] { A, C }));
            Assert.That(picks.CanTakeMore(Guard), Is.False);
            picks.Pick(Guard);
            Assert.That((picks.Targets.Count, picks.Undecided.Count, picks.IsChanged), Is.EqualTo((0, 0, false)), "When it can block no more, a click calls it back.");
        }

        [Test]
        public void AClickWhileItWaitsCallsItBack()
        {
            var picks = Create();
            picks.Pick(Guard);
            picks.Choose(A);
            picks.Pick(Guard);
            picks.Pick(Guard);
            Assert.That((picks.Targets.Count, picks.Undecided.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public void FirstTheAttackersAndThenTheBlocker()
        {
            var picks = Create();
            picks.Choose(A);
            picks.Pick(Guard);
            picks.Pick(Bear);
            picks.Choose(B);
            picks.Pick(Guard);
            picks.Pick(Bear);
            Assert.That(picks.Targets[Guard], Is.EqualTo(new[] { A, B }));
            Assert.That(picks.Targets[Bear], Is.EqualTo(new[] { B }), "This one can only block one, so it changes.");
            picks.Pick(Guard);
            Assert.That(picks.Targets[Guard], Is.EqualTo(new[] { A }), "Only the block that is aimed at is taken back.");
        }

        [Test]
        public void TheTableShowsAndSendsSeveralBlocks()
        {
            var test = new TestGame(2, options: new GameOptions());
            var guard = test.Put(0, Real("Palace Guard"));
            var attackers = new[] { test.Put(1, Creature(1, 1)), test.Put(1, Creature(2, 2)) };
            test.AdvanceTo(TurnStep.DeclareAttackers, 1);
            test.Submit(new DeclareAttackers(1, attackers.Select(a => new AttackDeclaration(a.InstanceId, GameTarget.Player(0))).ToArray()));
            test.PassAround();
            var game = new TableGame(test.Engine);
            TableCard Show() => game.GetView().Seats[0].FrontRow.Single(c => c.CardIds.Contains(guard.InstanceId));

            game.Pick(Show());
            game.Picks.Choose(TestGame.On(attackers[0]));
            Assert.That(game.Prompt, Does.EndWith("Palace Guard can block another attacker too: click it again."));
            game.Pick(Show());
            Assert.That(game.DescribePick(Show()), Is.EqualTo($"blocks {attackers[0].Name} and {attackers[1].Name}"), "Only one is left, so there is nothing to ask.");
            Assert.That(game.GetArrows().Count(a => a.Kind == TableArrowKind.Block), Is.EqualTo(2));
            Assert.That((game.Prompt.Contains("you take"), game.MainButton.Text), Is.EqualTo((false, "Block with 1")));
            Assert.That(game.MainButton.Press().IsAccepted, Is.True);
            Assert.That(test.State.Combat.Attackers.All(a => a.BlockerIds.Single() == guard.InstanceId), Is.True);
            Assert.That(Show().Notes, Does.Contain($"blocks {attackers[0].Name} and {attackers[1].Name}"));
        }
    }
}

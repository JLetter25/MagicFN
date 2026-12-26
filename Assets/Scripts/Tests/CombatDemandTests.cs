using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What creatures have to do as attackers and blockers are declared: as much as possible without breaking a restriction (508.1c, 508.1d, 509.1b, 509.1c).</summary>
    public sealed partial class CombatDemandTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);
        private static CardDefinition Creature(string name, params string[] text) => MockDecks.Creature(name, "{2}", "Beast", 3, 3, string.Join("\n", text));
        private static CardDefinition Enchantment(string text) => MockDecks.Card("Edict", "{2}", "Enchantment", text);

        private const string HasToAttack = "This creature attacks each combat if able.";
        private const string HasToBlock = "This creature blocks each combat if able.";
        private const string Crawlspace = "No more than two creatures can attack you each combat.";
        private const string Lure = "All creatures able to block this creature do so.";
        private const string MustBeBlocked = "This creature must be blocked if able.";
        private const string NotAlone = "This creature can't attack or block alone.";

        /// <summary>A creature of player 0 that these players have goaded.</summary>
        private static CardInstance PutGoaded(TestGame game, string name, params int[] goaders)
        {
            var creature = game.Put(0, Creature(name));
            foreach (var player in goaders) Goad(game, creature, player);
            return creature;
        }

        private static IGameEffects Effects(TestGame game) => game.Engine;

        private static void Goad(TestGame game, CardInstance creature, int player) => Effects(game)
            .Attach(game.Put(player, MockDecks.Card("Impetus", "{2}", "Enchantment — Aura", "Enchant creature\nEnchanted creature is goaded.")).InstanceId, creature.InstanceId);

        private static string FindError(TestGame game, params (CardInstance Attacker, GameTarget Target)[] attacks) =>
            ActionRules.GetError(game.State, new DeclareAttackers(game.State.ActivePlayerId, attacks.Select(a => new AttackDeclaration(a.Attacker.InstanceId, a.Target)).ToArray()));

        private static string FindError(TestGame game, params (CardInstance Blocker, CardInstance Attacker)[] blocks) =>
            ActionRules.GetError(game.State, new DeclareBlockers(game.State.DecisionPlayerId, blocks.Select(b => new BlockDeclaration(b.Blocker.InstanceId, b.Attacker.InstanceId)).ToArray()));

        private static TestGame Attacking(TestGame game)
        {
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            return game;
        }

        // ---------------------------------------------------------------- Attacks

        [Test]
        public void OnlyTwoOfThreeGoadedCreaturesCanAttackCrawlspace()
        {
            var game = new TestGame(3);
            var goaded = new[] { "A", "B", "C" }.Select(n => PutGoaded(game, n, 1)).ToArray();
            game.Put(2, Real("Crawlspace"));
            Attacking(game);
            // "Attacks a player other than you if able": two of them can. The third still "attacks each combat if able".
            Assert.That(FindError(game, (goaded[0], At(2)), (goaded[1], At(2)), (goaded[2], At(1))), Is.Null);
            Assert.That(FindError(game, (goaded[2], At(2)), (goaded[0], At(1)), (goaded[1], At(2))), Is.Null, "Which two is up to the player.");
            Assert.That(FindError(game, (goaded[0], At(2)), (goaded[1], At(2)), (goaded[2], At(2))), Is.EqualTo("Only 2 creatures can attack P2."));
            Assert.That(FindError(game, (goaded[0], At(2)), (goaded[1], At(1)), (goaded[2], At(1))), Does.Match("^[BC] has to attack P2, because it is goaded.$"));
            Assert.That(FindError(game, (goaded[0], At(2)), (goaded[1], At(2))), Is.EqualTo("C has to attack P1, because it is goaded."));
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Does.Contain("has to attack P2"));
        }

        [Test]
        public void TwoGoadedCreaturesHaveToAttackTheOnlyOpponentWithCrawlspace()
        {
            var game = new TestGame(2);
            var goaded = new[] { "A", "B", "C" }.Select(n => PutGoaded(game, n, 1)).ToArray();
            var bear = game.Put(0, Creature("Bear"));
            game.Put(1, Real("Crawlspace"));
            Attacking(game);
            Assert.That(FindError(game, (goaded[0], At(1)), (goaded[2], At(1))), Is.Null);
            Assert.That(FindError(game, (goaded[0], At(1))), Is.EqualTo("B has to attack, because it is goaded."));
            Assert.That(FindError(game, (goaded[0], At(1)), (bear, At(1))), Is.EqualTo("B has to attack instead of Bear, because it is goaded."));
        }

        [Test]
        public void NobodyIsInTheWayOfAGoadedCreature()
        {
            // Two that are free to do what they want have taken the places at the only player whom the goaded one has to attack.
            var game = new TestGame(3);
            var goaded = PutGoaded(game, "Goaded", 1);
            var (one, two) = (game.Put(0, Creature("One")), game.Put(0, Creature("Two")));
            game.Put(2, Real("Crawlspace"));
            Attacking(game);
            Assert.That(FindError(game, (one, At(2)), (two, At(2))), Is.EqualTo("Goaded has to attack P2 instead of Two, because it is goaded."));
            Assert.That(FindError(game, (one, At(2)), (two, At(2)), (goaded, At(1))), Is.EqualTo("Goaded has to attack P2 instead of Two, because it is goaded."));
            Assert.That(FindError(game, (one, At(2)), (two, At(1)), (goaded, At(2))), Is.Null);
        }

        [Test]
        public void TheOneWithMoreDemandsAttacksWhenOnlyOneCan()
        {
            var game = new TestGame(2).Main();
            // Each effect is a requirement of its own, and a goaded creature has two of them for every player who did it.
            var once = game.Put(0, Creature("Once", HasToAttack));
            var twice = game.Put(0, Creature("Twice", HasToAttack));
            game.Put(1, Enchantment("Creatures your opponents control with power 4 or greater attack each combat if able."));
            game.Resolve(0, MockDecks.Card("Growth", "{G}", "Sorcery", "Put a +1/+1 counter on target creature."), "G", On(twice));
            game.Put(1, Real("Silent Arbiter"));
            Attacking(game);
            Assert.That(FindError(game, (once, At(1))), Is.EqualTo("Twice has to attack instead of Once."));
            Assert.That(FindError(game, (twice, At(1))), Is.Null);
        }

        [Test]
        public void ACreatureOfTwoGoadersCountsMoreThanOneOfOneGoader()
        {
            var game = new TestGame(4);
            var (one, two) = (PutGoaded(game, "One", 1), PutGoaded(game, "Two", 1, 2));
            game.Put(3, Real("Silent Arbiter"));
            Attacking(game);
            Assert.That(FindError(game, (one, At(3))), Does.Contain("Two has to attack P3 instead of One"));
            Assert.That(FindError(game, (two, At(1))), Does.Contain("Two has to attack P3"));
            Assert.That(FindError(game, (two, At(3))), Is.Null);
        }

        [Test]
        public void OnlyOneCreatureCanAttackTheEternalWanderer()
        {
            var game = new TestGame(2);
            var goaded = new[] { "A", "B" }.Select(n => PutGoaded(game, n, 1)).ToArray();
            game.Put(1, Enchantment("Creatures can't attack you."));
            var wanderer = game.Put(1, Real("The Eternal Wanderer"));
            Effects(game).AddCounters(wanderer.InstanceId, "loyalty", 5);
            Attacking(game);
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Does.Contain("has to attack"));
            Assert.That(FindError(game, (goaded[1], On(wanderer))), Is.Null);
            Assert.That(FindError(game, (goaded[0], On(wanderer)), (goaded[1], On(wanderer))), Is.EqualTo("Only 1 creature can attack The Eternal Wanderer."));
        }

        [Test]
        public void MasterOfCrueltiesStaysHomeWhenAnotherHasToAttack()
        {
            // "If you control another creature with an ability that says it must attack if able, that creature must attack and Master of Cruelties won't be able to."
            var game = new TestGame(3);
            var (master, bear) = (game.Put(0, Real("Master of Cruelties")), game.Put(0, Creature("Bear", HasToAttack)));
            Attacking(game);
            Assert.That(FindError(game, (master, At(1))), Is.EqualTo("Bear has to attack instead of Master of Cruelties."));
            Assert.That(FindError(game, (master, At(1)), (bear, At(1))), Does.Contain("can only attack alone"));
            Assert.That(FindError(game, (bear, At(1))), Is.Null);
        }

        [Test]
        public void AGoadedMasterOfCrueltiesIsAsGoodAsOneOtherGoadedCreature([Values(1, 2)] int others)
        {
            var game = new TestGame(3);
            var master = game.Put(0, Real("Master of Cruelties"));
            Goad(game, master, 1);
            var goaded = Enumerable.Range(0, others).Select(i => (PutGoaded(game, "Goaded", 1), At(2))).ToArray();
            Attacking(game);
            Assert.That(FindError(game, goaded), Is.Null);
            Assert.That(FindError(game, (master, At(2))) == null, Is.EqualTo(others == 1));
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Is.Not.Null);
        }

        [Test]
        public void ACreatureThatCannotAttackAloneTakesSomebodyAlong()
        {
            // "If a creature that can't attack alone also must attack if able, its controller must attack with it and another creature if able."
            var game = new TestGame(2);
            var construct = game.Put(0, Creature("Construct", "This creature can't attack alone."));
            Goad(game, construct, 1);
            var bear = game.Put(0, Creature("Bear"));
            Attacking(game);
            Assert.That(FindError(game, (construct, At(1))), Is.EqualTo("Construct can't attack alone."));
            Assert.That(FindError(game, (bear, At(1))), Does.Contain("Construct has to attack"));
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Does.Contain("has to attack"));
            Assert.That(FindError(game, (construct, At(1)), (bear, At(1))), Is.Null);
        }

        [TestCase("tapped")]
        [TestCase("Silent Arbiter")]
        [TestCase("costs mana")]
        public void ACreatureThatCannotAttackAloneStaysHomeWhenNobodyCanGoWithIt(string why)
        {
            var game = new TestGame(2);
            var construct = game.Put(0, MockDecks.Creature("Construct", "{B}", "Construct", 2, 1, "This creature can't attack alone.\n" + HasToAttack));
            var bear = game.Put(0, TestGame.Bear);
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Forest);
            if (why == "tapped") bear.IsTapped = true;
            if (why == "Silent Arbiter") game.Put(1, Real("Silent Arbiter"));
            if (why == "costs mana") game.Put(1, Enchantment("Nonblack creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."));
            Attacking(game);
            if (why == "tapped") bear.IsTapped = true;
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Is.Null);
            Assert.That(FindError(game, (construct, At(1))), Is.EqualTo("Construct can't attack alone."));
            Assert.That(FindError(game, (construct, At(1)), (bear, At(1))) == null, Is.EqualTo(why == "costs mana"));
            // Whoever pays for the other one has a companion for it.
            if (why == "costs mana") Assert.That(FindError(game, (bear, At(1))), Is.EqualTo("Construct has to attack."));
        }

        [Test]
        public void WarsTollIsFollowedAsFarAsCrawlspaceAllows()
        {
            var game = new TestGame(2);
            game.Put(1, Real("War's Toll"));
            game.Put(1, Real("Crawlspace"));
            var bears = new[] { "A", "B", "C" }.Select(n => game.Put(0, Creature(n))).ToArray();
            Attacking(game);
            Assert.That(FindError(game, new (CardInstance, GameTarget)[0]), Is.Null, "Nobody has to begin.");
            Assert.That(FindError(game, (bears[0], At(1))), Is.EqualTo("B has to attack."));
            Assert.That(FindError(game, (bears[0], At(1)), (bears[2], At(1))), Is.Null);
        }

        [Test]
        public void TheGameAndBotsKnowHowManyCanAttack()
        {
            var game = new TestGame(3);
            for (var i = 0; i < 4; i++) PutGoaded(game, "Goaded", 1);
            game.Put(0, Creature("Bear"));
            game.Put(2, Real("Crawlspace"));
            Attacking(game);
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>().ToList();
            Assert.That(offers.Count, Is.GreaterThan(4));
            foreach (var offer in offers) Assert.That((offer.Attacks.Count(a => a.Target == At(2)), offer.Attacks.Count >= 4), Is.EqualTo((2, true)));
            var bot = (DeclareAttackers)new BasicBot(0).Choose(game.State);
            Assert.That(bot.Attacks.Count(a => a.Target == At(2)), Is.EqualTo(2));
            game.Submit(bot);
        }

        // ---------------------------------------------------------------- Blocks

        /// <summary>Player 0 attacks player 1 with these creatures, and player 1 blocks.</summary>
        private static CardInstance[] Attack(TestGame game, params CardDefinition[] cards)
        {
            var attackers = cards.Select(c => game.Put(0, c)).ToArray();
            game.Attack(attackers.Select(a => (a, At(1))).ToArray());
            game.PassAround();
            return attackers;
        }

        [Test]
        public void TwoHaveToBlockACreatureWithMenaceWhenOneOfThemHasTo()
        {
            // The example of rule 509.1c.
            var game = new TestGame(2).Main();
            var (eager, other) = (game.Put(1, Creature("Eager", HasToBlock)), game.Put(1, Creature("Other")));
            var attacker = Attack(game, Creature("Attacker", "Menace"))[0];
            Assert.That(FindError(game, (eager, attacker), (other, attacker)), Is.Null);
            Assert.That(FindError(game, (eager, attacker)), Does.Contain("menace"));
            Assert.That(FindError(game, (other, attacker)), Does.Contain("menace"));
            Assert.That(FindError(game, new (CardInstance, CardInstance)[0]), Is.EqualTo("Eager has to block."));
        }

        [Test]
        public void TheOnlyCreatureThatMayBlockIsTheOneThatHasTo()
        {
            var game = new TestGame(2).Main();
            var (eager, other) = (game.Put(1, Creature("Eager", HasToBlock)), game.Put(1, Creature("Other")));
            var attacker = Attack(game, Creature("Attacker"))[0];
            game.Put(1, Real("Silent Arbiter"));
            Assert.That(FindError(game, (other, attacker)), Is.EqualTo("Eager has to block instead of Other."));
            Assert.That(FindError(game, (other, attacker), (eager, attacker)), Is.EqualTo("No more than 1 creature can block."));
            Assert.That(FindError(game, (eager, attacker)), Is.Null);
        }

        [Test]
        public void TheOneThatCanBlockBothIsNotEnoughWhenAnotherHasTo()
        {
            // Two attackers have to be blocked. One blocker can stop either of them, and the other only the one that does not fly.
            var game = new TestGame(2).Main();
            var (spider, bear) = (game.Put(1, Creature("Spider", "Reach")), game.Put(1, Creature("Bear")));
            var attackers = Attack(game, Creature("Walker", MustBeBlocked), Creature("Flyer", "Flying\n" + MustBeBlocked));
            Assert.That(FindError(game, (spider, attackers[0])), Is.EqualTo("Flyer has to be blocked."));
            Assert.That(FindError(game, (spider, attackers[0]), (bear, attackers[0])), Is.EqualTo("Flyer has to be blocked."));
            Assert.That(FindError(game, (spider, attackers[1]), (bear, attackers[0])), Is.Null);
            Assert.That(LegalActionGenerator.GetSmallestBlock(game.State, 1).Blocks.Count, Is.EqualTo(2));
        }

        [TestCase(30, 12)]
        [TestCase(23, 11)]
        [TestCase(1, 0)]
        public void AsManyAsPossibleOfManyDifferentAttackersWithMenaceAreBlocked(int blockers, int expected)
        {
            // The first has to be blocked once, the second twice and so on, so no two of them are alike.
            var game = new TestGame(2).Main();
            for (var i = 0; i < blockers; i++) game.Put(1, Creature("Blocker"));
            var attackers = Attack(game, Enumerable.Range(1, 12).Select(i => Creature("Attacker" + i, Enumerable.Repeat(MustBeBlocked, i).Prepend("Menace").ToArray())).ToArray());
            var blocks = LegalActionGenerator.GetSmallestBlock(game.State, 1);
            Assert.That(ActionRules.GetError(game.State, blocks), Is.Null);
            Assert.That(attackers.Where(a => blocks.Blocks.Count(b => b.AttackerId == a.InstanceId) == 2), Is.EqualTo(attackers.Skip(12 - expected)));
            Assert.That(blocks.Blocks.Count, Is.EqualTo(expected * 2));
        }

        [Test]
        public void SomebodyElseBlocksAsWellWhenACreatureCannotDoItAlone()
        {
            // "If an effect says the Beast token attacks or blocks "if able" and you control one or more other creatures that are able to attack or block,
            // you must attack or block with the Beast token and at least one other creature."
            var game = new TestGame(2).Main();
            var (beast, other) = (game.Put(1, Creature("Beast", NotAlone, HasToBlock)), game.Put(1, Creature("Other")));
            var attackers = Attack(game, Creature("One"), Creature("Two"));
            Assert.That(FindError(game, (beast, attackers[0])), Is.EqualTo("Beast can't block alone."));
            Assert.That(FindError(game, new (CardInstance, CardInstance)[0]), Is.EqualTo("Beast has to block."));
            Assert.That(FindError(game, (beast, attackers[0]), (other, attackers[1])), Is.Null, "They need not block the same creature.");
        }

        [Test]
        public void NobodyBlocksWhenACreatureCannotDoItAloneAndIsTheOnlyOne()
        {
            var game = new TestGame(2).Main();
            var beast = game.Put(1, Creature("Beast", NotAlone, HasToBlock));
            game.Put(1, Creature("Tired")).IsTapped = true;
            var attacker = Attack(game, Creature("One"))[0];
            Assert.That(FindError(game, new (CardInstance, CardInstance)[0]), Is.Null);
            Assert.That(FindError(game, (beast, attacker)), Is.EqualTo("Beast can't block alone."));
        }

        [Test]
        public void BlockersOfOtherPlayersDoNotCount()
        {
            // 802.4b: "When determining whether a defending player's blocks are legal, ignore any creatures attacking other players and any blocking creatures controlled by other players."
            var game = new TestGame(3).Main();
            var attackers = new[] { game.Put(0, Creature("One")), game.Put(0, Creature("Two")) };
            var (first, second, beast) = (game.Put(1, Creature("First")), game.Put(2, Creature("Second")), game.Put(2, Creature("Beast", NotAlone)));
            game.Attack((attackers[0], At(1)), (attackers[1], At(2)));
            game.Put(1, Real("Silent Arbiter"));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(first.InstanceId, attackers[0].InstanceId)));
            Assert.That(FindError(game, (beast, attackers[1])), Is.EqualTo("Beast can't block alone."));
            Assert.That(FindError(game, (second, attackers[1])), Is.Null, "Each player can block with one creature.");
        }

        [Test]
        public void WhoeverPaysForABlockHasToGetTheMostOutOfIt()
        {
            // "If there's a cost associated with having the creature block, no player is forced to pay that cost, so it doesn't block if that cost isn't paid."
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Creature("Bear"));
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Forest);
            var attackers = Attack(game, Creature("Lured", Lure), Creature("Other"));
            game.Put(0, Enchantment("Creatures can't block unless their controller pays {1} for each of those creatures."));
            Assert.That(FindError(game, new (CardInstance, CardInstance)[0]), Is.Null);
            Assert.That(FindError(game, (bear, attackers[0])), Is.Null);
            Assert.That(FindError(game, (bear, attackers[1])), Is.EqualTo("Bear has to block Lured."));
        }
    }
}

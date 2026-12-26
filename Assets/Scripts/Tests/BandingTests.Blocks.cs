using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Effects that change what blocks, becomes blocked or becomes unblocked (509.1g, 509.1h, 509.3), and what lasts until the end of combat (500.5a).
    public sealed partial class BandingTests
    {
        private const string WhenBlocks = "Whenever this creature blocks, you gain 1 life.";
        private const string WhenBlocked = "Whenever this creature becomes blocked, you gain 1 life.";
        private const string WhenBlockedByOne = "Whenever this creature becomes blocked by a creature, you gain 1 life.";

        private static CardInstance PutReady(TestGame game, int player, string name)
        {
            var card = game.Put(player, Real(name));
            card.SummoningSickness = false;
            return card;
        }

        private static void PassTo(TestGame game, int player)
        {
            for (var i = 0; i < 4 && game.State.PriorityPlayerId != player; i++) game.Pass();
        }

        // ---------------------------------------------------------------- Blocking creatures

        [Test]
        public void ABlockerWhoseAttackerIsGoneIsStillBlocking()
        {
            // 509.1g: "It remains a blocking creature until it's removed from combat or the combat phase ends, whichever comes first."
            var game = Start();
            var (ox, bear) = (game.Put(0, Named("Ox", 5, 5)), game.Put(1, Bear));
            AttackPlayer(game, ox);
            Block(game, (bear, ox));
            ((IGameEffects)game.Engine).RemoveFromCombat(ox.InstanceId);
            game.Resolve(0, TestCards.Instant("Destroy target blocking creature."), "G", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ItStopsBlockingWithTheCombat()
        {
            var game = Start();
            var (ox, bear) = (game.Put(0, Named("Ox", 1, 5)), game.Put(1, Bear));
            AttackPlayer(game, ox);
            Block(game, (bear, ox));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var spell = game.Put(0, TestCards.Instant("Destroy target blocking creature."), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) })), Is.Not.Null);
        }

        // ---------------------------------------------------------------- Attackers that become blocked

        [Test]
        public void CurtainOfLightBlocksWithoutABlocker()
        {
            // "Curtain of Light does trigger bushido abilities."
            var game = Start();
            var (samurai, guard) = (game.Put(0, Named("Samurai", 2, 2, "Bushido 1")), game.Put(1, Named("Guard", 0, 9)));
            AttackPlayer(game, samurai);
            Block(game);
            PassTo(game, 1);
            var cards = game.Player(1).Hand.Count;
            game.Cast(1, Real("Curtain of Light"), "CW", On(samurai));
            game.ResolveStack();
            Assert.That((AttackOf(game, samurai).IsBlocked, samurai.Power, game.Player(1).Hand.Count), Is.EqualTo((true, 3, cards + 1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, guard.DamageMarked), Is.EqualTo((40, 0)), "A blocked creature that nothing blocks deals no combat damage (510.1c).");
        }

        [Test]
        public void TrampleGoesThroughCurtainOfLight()
        {
            // "Since the creature with trample has no blocker to assign damage to, all the damage will be assigned to the defending player."
            var game = Start();
            var ox = game.Put(0, Named("Ox", 5, 5, "Trample"));
            game.Put(1, Bear);
            AttackPlayer(game, ox);
            Block(game);
            PassTo(game, 1);
            game.Cast(1, Real("Curtain of Light"), "CW", On(ox));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void CurtainOfLightHasItsTime()
        {
            // "Cast this spell only during combat after blockers are declared."
            var game = Start();
            var ox = game.Put(0, Named("Ox", 5, 5));
            game.Put(1, Bear);
            var curtain = game.Put(1, Real("Curtain of Light"), ZoneType.Hand);
            game.GiveMana(1, "CW");
            AttackPlayer(game, ox);
            PassTo(game, 1);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, curtain.InstanceId, targets: new[] { On(ox) })), Is.Not.Null);
            game.Pass();
            game.Submit(new DeclareBlockers(1));
            PassTo(game, 1);
            game.GiveMana(1, "CW");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, curtain.InstanceId, targets: new[] { On(ox) })), Is.Null);
        }

        [Test]
        public void DazzlingBeautyBlocksWhatNobodyCanBlock()
        {
            // "Works on creatures that can't be blocked and on creatures that have special blocking requirements."
            var game = Start();
            var ghost = game.Put(0, Named("Ghost", 5, 5, "This creature can't be blocked."));
            game.Put(1, Bear);
            AttackPlayer(game, ghost);
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
            PassTo(game, 1);
            game.Cast(1, Real("Dazzling Beauty"), "CCW", On(ghost));
            game.ResolveStack();
            var cards = game.Player(1).Hand.Count;
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(cards + 1), "The card comes at the beginning of the next turn's upkeep.");
        }

        [Test]
        public void ChokingVinesHurtWhateverIsBlocked()
        {
            // "You may target a blocked creature with Choking Vines. Choking Vines will deal 1 damage to it, and have no other effect on it." and
            // "any 'When this creature becomes blocked' abilities that creature has will trigger. Any 'When this creature becomes blocked by a
            // creature' abilities that creature has won't trigger."
            var game = Start();
            var ox = game.Put(0, Named("Ox", 1, 5, WhenBlocked));
            var (elf, wolf) = (game.Put(0, Named("Elf", 1, 5, WhenBlockedByOne)), game.Put(0, Named("Wolf", 1, 5, WhenBlocked)));
            var bear = game.Put(1, Bear);
            AttackPlayer(game, ox, elf, wolf);
            Block(game, (bear, wolf));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            PassTo(game, 1);
            game.GiveMana(1, "GCCC");
            var vines = game.Put(1, Real("Choking Vines"), ZoneType.Hand);
            game.Submit(new CastSpell(1, vines.InstanceId, targets: new[] { On(ox), On(elf), On(wolf) }, x: 3));
            game.ResolveStack();
            Assert.That((ox.DamageMarked, elf.DamageMarked, wolf.DamageMarked, game.Player(0).Life), Is.EqualTo((1, 1, 1, 42)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void FogPatchBlocksAllAttackers()
        {
            var game = Start();
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 5)), game.Put(0, Named("Wolf", 2, 2)));
            game.Put(1, Bear);
            AttackPlayer(game, ox, wolf);
            Block(game);
            PassTo(game, 1);
            game.Cast(1, Real("Fog Patch"), "CG");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        // ---------------------------------------------------------------- Attackers that become unblocked

        [Test]
        public void BalduvianWarlordChangesABlock()
        {
            // "If the targeted creature has a 'When this creature blocks' ability, it will trigger when Balduvian Warlord's ability resolves and the
            // creature blocks again." and "If an attacking creature has an ability that triggers 'When this creature becomes blocked,' it triggers
            // when a creature blocks it due to the Warlord's ability only if it was unblocked at that point."
            var game = Start();
            var warlord = PutReady(game, 0, "Balduvian Warlord");
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 5, WhenBlocked)), game.Put(0, Named("Wolf", 2, 2, WhenBlocked)));
            var guard = game.Put(1, Named("Guard", 0, 9, WhenBlocks));
            AttackPlayer(game, ox, wolf);
            Block(game, (guard, wolf));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 41)));
            game.Use(0, warlord, "Remove target blocking creature", On(guard));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.Prompt, string.Join(" | ", game.Options)), Is.EqualTo(("Which creature does Guard block?", "Ox | Wolf")));
            game.Say("Ox");
            game.ResolveStack();
            Assert.That((BlockersOf(game, ox), AttackOf(game, wolf).IsBlocked, game.Player(0).Life, game.Player(1).Life), Is.EqualTo(("Guard", false, 42, 42)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, guard.DamageMarked), Is.EqualTo((40, 5)), "\"it will deal its combat damage to the defending player\"");
        }

        [Test]
        public void BalduvianWarlordCanChooseTheSameAttacker()
        {
            // "The targeted creature that's removed from combat may then block the attacking creature that it was originally blocking. If so, that
            // creature will no longer be unblocked."
            var game = Start();
            var warlord = PutReady(game, 0, "Balduvian Warlord");
            var (wolf, guard) = (game.Put(0, Named("Wolf", 2, 2, WhenBlocked + "\n" + WhenBlockedByOne)), game.Put(1, Named("Guard", 0, 9)));
            AttackPlayer(game, wolf);
            Block(game, (guard, wolf));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Use(0, warlord, "Remove target blocking creature", On(guard));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((BlockersOf(game, wolf), AttackOf(game, wolf).IsBlocked, game.Player(0).Life), Is.EqualTo(("Guard", true, 44)), "It was unblocked in between.");
        }

        [Test]
        public void WhoeverWasBlockedByTwoStaysBlocked()
        {
            // "The attacking creature will become unblocked only if the targeted creature was the only one that blocked it this combat, even if all
            // the other creatures that were blocking it are no longer on the battlefield or are no longer blocking it."
            var game = Start();
            var warlord = PutReady(game, 0, "Balduvian Warlord");
            var (ox, wolf) = (game.Put(0, Named("Ox", 1, 5)), game.Put(0, Named("Wolf", 2, 2, WhenBlockedByOne)));
            var (guard, bear) = (game.Put(1, Named("Guard", 0, 9)), game.Put(1, Bear));
            AttackPlayer(game, ox, wolf);
            Block(game, (guard, wolf), (bear, wolf));
            game.ResolveStack();
            ((IGameEffects)game.Engine).Destroy(new[] { bear.InstanceId });
            game.Use(0, warlord, "Remove target blocking creature", On(guard));
            game.ResolveStack("Ox");
            Assert.That((AttackOf(game, wolf).IsBlocked, BlockersOf(game, wolf), BlockersOf(game, ox)), Is.EqualTo((true, "", "Guard")));
        }

        [Test]
        public void FalseOrdersOffersToLeaveItOut()
        {
            var game = Start();
            var (ox, guard) = (game.Put(0, Named("Ox", 5, 5)), game.Put(1, Named("Guard", 0, 9)));
            AttackPlayer(game, ox);
            Block(game, (guard, ox));
            game.Cast(0, Real("False Orders"), "R", On(guard));
            game.ResolveStack();
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Ox | None"));
            game.Say("None");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, guard.DamageMarked), Is.EqualTo((35, 0)));
        }

        [Test]
        public void FalseOrdersCanAimAtACreatureThatDoesNotBlock()
        {
            // "Remove target creature defending player controls from combat. ... You may have it block an attacking creature of your choice."
            var game = Start();
            var ox = game.Put(0, Named("Ox", 5, 5));
            var (bear, own) = (game.Put(1, Bear), game.Put(0, Named("Elf", 1, 1)));
            AttackPlayer(game, ox);
            Block(game);
            var orders = game.Put(0, Real("False Orders"), ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, orders.InstanceId, targets: new[] { On(own) })), Is.Not.Null, "It is not a defending player's.");
            game.Submit(new CastSpell(0, orders.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack("Ox");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, bear.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void YdwenEfreetMayRunAway(bool wins)
        {
            var game = Start();
            var (ox, efreet) = (game.Put(0, Named("Ox", 5, 5)), game.Put(1, Real("Ydwen Efreet")));
            AttackPlayer(game, ox);
            game.LoadDice(2, wins ? 1 : 2);
            Block(game, (efreet, ox));
            game.ResolveStack();
            Assert.That((AttackOf(game, ox).IsBlocked, efreet.HasKeyword(Keyword.CannotBlock)), Is.EqualTo((wins, !wins)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(wins ? 40 : 35));
        }

        // ---------------------------------------------------------------- Blockers that change places

        [Test]
        public void SorrowsPathExchangesTwoBlockers()
        {
            // "Abilities that trigger whenever one of the targeted creatures blocks will trigger when the first ability resolves ... Abilities that
            // trigger whenever one of the attacking creatures becomes blocked will not trigger again, because they never stopped being blocked
            // creatures. Abilities that trigger whenever a creature blocks one of the attacking creatures will trigger again, though".
            var game = Start();
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 5, WhenBlocked)), game.Put(0, Named("Wolf", 3, 3, WhenBlockedByOne)));
            var (guard, bear) = (game.Put(1, Named("Guard", 0, 9, WhenBlocks)), game.Put(1, Named("Bear", 2, 9)));
            var path = game.Put(0, Real("Sorrow's Path"));
            AttackPlayer(game, ox, wolf);
            Block(game, (guard, ox), (bear, wolf));
            while (game.State.PendingChoice != null) game.Choose(0); // In which order the two abilities go on the stack.
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 41)));
            game.Use(0, path, "Choose two target", On(guard), On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The second ability triggers and goes on top of the first one.");
            game.PassAround();
            Assert.That((game.Player(0).Life, ox.DamageMarked, wolf.DamageMarked, BlockersOf(game, ox)), Is.EqualTo((40, 2, 2, "Guard")), "It resolves first.");
            game.ResolveStack();
            Assert.That((BlockersOf(game, ox), BlockersOf(game, wolf)), Is.EqualTo(("Bear", "Guard")));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 42)), "The wolf is blocked by a creature again, but the ox does not become blocked again.");
        }

        [Test]
        public void SorrowsPathNeedsBothToBeAble()
        {
            // "take into account evasion abilities (like flying), protection abilities, and other blocking restrictions ... Take into account whether
            // those creatures are tapped".
            foreach (var isTapped in new[] { false, true })
            {
                var game = Start();
                var (bird, wolf) = (game.Put(0, Named("Falcon", 3, 9, isTapped ? "" : "Flying")), game.Put(0, Named("Wolf", 3, 9)));
                var (spider, bear) = (game.Put(1, Named("Spider", 0, 9, "Reach")), game.Put(1, Named("Bear", 2, 9)));
                var path = game.Put(0, Real("Sorrow's Path"));
                AttackPlayer(game, bird, wolf);
                Block(game, (spider, bird), (bear, wolf));
                if (isTapped) bear.IsTapped = true;
                game.Use(0, path, "Choose two target", On(spider), On(bear));
                game.ResolveStack();
                Assert.That((BlockersOf(game, bird), BlockersOf(game, wolf)), Is.EqualTo(("Spider", "Bear")));
            }
        }

        [Test]
        public void SorrowsPathWithNothingLeftToBlock()
        {
            // "if all the creatures that one of the targeted creatures was blocking have left combat, then the other targeted creature is considered
            // to be able to block all creatures the first creature is blocking. If the ability has its full effect, the second creature will be
            // removed from combat but not returned to combat; it doesn't block anything."
            var game = Start();
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 9)), game.Put(0, Named("Wolf", 3, 9)));
            var (guard, bear) = (game.Put(1, Named("Guard", 0, 9)), game.Put(1, Named("Bear", 2, 9)));
            var path = game.Put(0, Real("Sorrow's Path"));
            AttackPlayer(game, ox, wolf);
            Block(game, (guard, ox), (bear, wolf));
            ((IGameEffects)game.Engine).RemoveFromCombat(ox.InstanceId);
            game.Use(0, path, "Choose two target", On(guard), On(bear));
            game.ResolveStack();
            Assert.That((BlockersOf(game, wolf), game.State.Combat.IsBlocking(guard.InstanceId), game.State.Combat.IsBlocking(bear.InstanceId)), Is.EqualTo(("Guard", true, false)));
        }

        [Test]
        public void SorrowsPathNeedsTwoOfOneOpponent()
        {
            var game = Start(3);
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 9)), game.Put(0, Named("Wolf", 3, 9)));
            var (one, two) = (game.Put(1, Named("Guard", 0, 9)), game.Put(2, Named("Bear", 2, 9)));
            var path = game.Put(0, Real("Sorrow's Path"));
            game.Attack((ox, At(1)), (wolf, At(2)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(one.InstanceId, ox.InstanceId)));
            game.Submit(new DeclareBlockers(2, new BlockDeclaration(two.InstanceId, wolf.InstanceId)));
            game.AssertRejected(new ActivateAbility(0, path.InstanceId, 0, new[] { On(one), On(two) }), "");
        }

        [Test]
        public void SorrowsPathHurtsWheneverItIsTapped()
        {
            // "The second ability triggers any time it becomes tapped, whether to pay for its ability or not."
            var game = Start();
            var path = game.Put(0, Real("Sorrow's Path"));
            var bear = game.Put(0, Bear);
            ((IGameEffects)game.Engine).SetTapped(path.InstanceId, true);
            game.Notice();
            game.ResolveStack();
            Assert.That((game.Player(0).Life, bear.Zone), Is.EqualTo((38, ZoneType.Graveyard)));
        }

        [Test]
        public void GeneralJarkeldExchangesThemWithoutBlockingAgain()
        {
            // "The new blocker does not trigger any abilities which trigger on creatures becoming blockers, because the creatures were already
            // blockers and the simple change of who is blocking does not trigger such abilities."
            var game = Start();
            var jarkeld = PutReady(game, 1, "General Jarkeld");
            var (ox, wolf) = (game.Put(0, Named("Ox", 5, 9)), game.Put(0, Named("Wolf", 3, 9)));
            var (guard, bear, elf) = (game.Put(1, Named("Guard", 0, 9, WhenBlocks)), game.Put(1, Named("Bear", 2, 9, WhenBlocks)), game.Put(1, Named("Elf", 1, 9, WhenBlocks)));
            AttackPlayer(game, ox, wolf);
            Block(game, (guard, ox), (bear, wolf), (elf, wolf));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(43));
            PassTo(game, 1);
            game.Use(1, jarkeld, "Choose two target", On(ox), On(wolf));
            game.ResolveStack();
            Assert.That((BlockersOf(game, ox), BlockersOf(game, wolf), game.Player(1).Life), Is.EqualTo(("Bear, Elf", "Guard", 43)));
        }

        [Test]
        public void GeneralJarkeldChecksWhetherAllCouldBlock()
        {
            var game = Start();
            var jarkeld = PutReady(game, 1, "General Jarkeld");
            var (ox, bird) = (game.Put(0, Named("Ox", 5, 9)), game.Put(0, Named("Falcon", 3, 9, "Flying")));
            var (guard, spider) = (game.Put(1, Named("Guard", 0, 9)), game.Put(1, Named("Spider", 2, 9, "Reach")));
            AttackPlayer(game, ox, bird);
            Block(game, (guard, ox), (spider, bird));
            PassTo(game, 1);
            game.Use(1, jarkeld, "Choose two target", On(ox), On(bird));
            game.ResolveStack();
            Assert.That((BlockersOf(game, ox), BlockersOf(game, bird)), Is.EqualTo(("Guard", "Spider")), "The guard cannot block a creature with flying.");
        }

        // ---------------------------------------------------------------- Until end of combat

        [Test]
        public void SereneMasterExchangesPower()
        {
            // "say Serene Master is enchanted with Lightning Talons, which gives it +3/+0, and it blocks a 5/5 creature. After the exchange, Serene
            // Master would be an 8/2 creature ..., and the other creature would be 3/5."
            var game = Start();
            var (giant, master) = (game.Put(0, Named("Giant", 5, 5)), game.Put(1, Real("Serene Master")));
            var talons = game.Put(1, MockDecks.Card("Talons", "{2}{R}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +3/+0 and has first strike."));
            ((IGameEffects)game.Engine).Attach(talons.InstanceId, master.InstanceId);
            AttackPlayer(game, giant);
            Block(game, (master, giant));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((master.Power, master.Toughness, giant.Power, giant.Toughness), Is.EqualTo((8, 2, 3, 5)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((giant.Zone, master.Power), Is.EqualTo((ZoneType.Graveyard, 8)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(master.Power, Is.EqualTo(3));
        }

        [Test]
        public void SereneMasterNeedsBothOnTheBattlefield()
        {
            // "The exchange is made only if both Serene Master and the target creature are on the battlefield when the ability resolves."
            var game = Start();
            var (giant, master) = (game.Put(0, Named("Giant", 5, 5)), game.Put(1, Real("Serene Master")));
            AttackPlayer(game, giant);
            Block(game, (master, giant));
            while (game.State.PendingChoice != null) game.Choose(0);
            ((IGameEffects)game.Engine).Destroy(new[] { master.InstanceId });
            game.ResolveStack();
            Assert.That(giant.Power, Is.EqualTo(5));
        }

        [Test]
        public void JadeStatueIsACreatureOnlyInCombat()
        {
            // "If Jade Statue's ability has been activated, abilities that trigger 'at end of combat' will see Jade Statue as an artifact creature."
            var game = Start();
            var (statue, ox) = (game.Put(1, Real("Jade Statue")), game.Put(0, Named("Ox", 2, 5)));
            game.GiveMana(1, "CC");
            PassTo(game, 1);
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(1, statue.InstanceId, 0)), Is.Not.Null, "\"Activate only during combat.\"");
            AttackPlayer(game, ox);
            game.GiveMana(1, "CC");
            PassTo(game, 1);
            game.Use(1, statue, "becomes a 3/6");
            game.ResolveStack();
            Block(game, (statue, ox));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((statue.IsCreature, statue.Power, statue.Toughness, statue.Effective.HasType("Golem"), ox.DamageMarked), Is.EqualTo((true, 3, 6, true, 3)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((statue.IsCreature, statue.Zone), Is.EqualTo((false, ZoneType.Battlefield)));
        }

        [Test]
        public void MurkDwellersGrowWhenNothingBlocksThem()
        {
            var game = Start();
            var dwellers = game.Put(0, Real("Murk Dwellers"));
            game.Put(1, Bear);
            AttackPlayer(game, dwellers);
            Block(game);
            game.ResolveStack();
            Assert.That(dwellers.Power, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, dwellers.Power), Is.EqualTo((36, 2)));
        }

        [Test]
        public void GlyphOfDestructionIsForAWall()
        {
            var game = Start();
            var (ox, wall) = (game.Put(0, Named("Ox", 5, 12)), game.Put(1, Named("Stone", 0, 4, "Defender", "Wall")));
            AttackPlayer(game, ox);
            Block(game, (wall, ox));
            PassTo(game, 1);
            game.Cast(1, Real("Glyph of Destruction"), "R", On(wall));
            game.ResolveStack();
            Assert.That(wall.Power, Is.EqualTo(10));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((wall.Power, wall.DamageMarked, ox.DamageMarked), Is.EqualTo((0, 0, 10)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void JohanStaysHomeSoThatNobodyIsTapped()
        {
            var game = Start();
            var (johan, bear) = (PutReady(game, 0, "Johan"), game.Put(0, Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack("Yes");
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new AttackDeclaration(johan.InstanceId, At(1)))), Is.Not.Null);
            AttackPlayer(game, bear);
            Assert.That((bear.IsTapped, johan.IsTapped), Is.EqualTo((false, false)));
        }

        [Test]
        public void JohanHelpsOnlyWhileUntapped()
        {
            var game = Start();
            var (johan, bear) = (PutReady(game, 0, "Johan"), game.Put(0, Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack("Yes");
            johan.IsTapped = true;
            AttackPlayer(game, bear);
            Assert.That(bear.IsTapped, Is.True);
        }

        // ---------------------------------------------------------------- Tahngarth, First Mate

        [Test]
        public void TahngarthFightsForWhoeverAttacks()
        {
            // "Although Tahngarth is an attacking creature if it uses its triggered ability, it was never declared as an attacking creature." and
            // "Tahngarth may end up attacking its owner this way."
            var game = Start(3);
            var tahngarth = game.Put(0, Real("Tahngarth, First Mate"));
            tahngarth.IsTapped = true;
            var bear = game.Put(1, Bear);
            game.Main(1);
            tahngarth.IsTapped = true;
            game.Attack((bear, At(0)));
            game.ResolveStack("Give control");
            Assert.That((tahngarth.ControllerId, tahngarth.IsTapped, AttackOf(game, tahngarth).Target), Is.EqualTo((1, true, At(0))));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(0).Life, tahngarth.ControllerId), Is.EqualTo((33, 1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(tahngarth.ControllerId, Is.EqualTo(0));
        }

        [Test]
        public void TahngarthStaysWhileUntappedOrWhenItsControllerWants()
        {
            var game = Start(3);
            var (tahngarth, bear) = (game.Put(0, Real("Tahngarth, First Mate")), game.Put(1, Bear));
            game.Main(1);
            game.Attack((bear, At(2)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game = Start(3);
            (tahngarth, bear) = (game.Put(0, Real("Tahngarth, First Mate")), game.Put(1, Bear));
            game.Main(1);
            tahngarth.IsTapped = true;
            game.Attack((bear, At(2)));
            game.ResolveStack("Keep it");
            Assert.That((tahngarth.ControllerId, game.State.Combat.Attackers.Count), Is.EqualTo((0, 1)));
        }

        [Test]
        public void TahngarthAttacksOnlyWhoIsStillAttacked()
        {
            // "If there's no player or planeswalker to choose this way but you still choose to give the opponent control of Tahngarth, Tahngarth
            // isn't attacking."
            var game = Start(3);
            var (tahngarth, bear) = (game.Put(0, Real("Tahngarth, First Mate")), game.Put(1, Bear));
            game.Main(1);
            tahngarth.IsTapped = true;
            game.Attack((bear, At(2)));
            ((IGameEffects)game.Engine).RemoveFromCombat(bear.InstanceId);
            game.ResolveStack("Give control");
            Assert.That((tahngarth.ControllerId, game.State.Combat.Attackers.Count), Is.EqualTo((1, 0)));
        }

        // ---------------------------------------------------------------- Abilities that count how often they are used

        [Test]
        public void DragonWhelpBurnsOutTheFourthTime()
        {
            // "if you activate Dragon Whelp's ability five times, for example, two different delayed triggered abilities will trigger at the
            // beginning of the next end step".
            var game = Start();
            var whelp = game.Put(0, Real("Dragon Whelp"));
            for (var i = 0; i < 3; i++) Pump(game, whelp);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.Stack.Count, whelp.Power), Is.EqualTo((0, 5)));
            game = Start();
            whelp = game.Put(0, Real("Dragon Whelp"));
            for (var i = 0; i < 5; i++) Pump(game, whelp);
            game.AdvanceTo(TurnStep.EndStep);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.State.Stack.Count, whelp.Power), Is.EqualTo((2, 7)));
            game.ResolveStack();
            Assert.That(whelp.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DragonWhelpInTheEndStepHasOneMoreTurn()
        {
            // "If the fourth (or more) time Dragon Whelp's ability is activated during the same turn happens to be during that turn's end step, the
            // delayed triggered ability won't trigger until the beginning of the next turn's end step."
            var game = Start();
            var whelp = game.Put(0, Real("Dragon Whelp"));
            for (var i = 0; i < 3; i++) Pump(game, whelp);
            game.AdvanceTo(TurnStep.EndStep);
            Pump(game, whelp);
            game.Main(1);
            Assert.That(whelp.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(whelp.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ManaAbilitiesAreCountedToo()
        {
            var game = Start();
            var hand = game.Put(0, Real("Initiates of the Ebon Hand"));
            for (var i = 0; i < 4; i++)
            {
                game.GiveMana(0, "C");
                game.Submit(new TapForMana(0, hand.InstanceId, 0));
            }
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(hand.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        private static void Pump(TestGame game, CardInstance dragon)
        {
            game.GiveMana(0, "R");
            game.Use(0, dragon, "gets +1/+0");
            game.ResolveStack();
        }

        // ---------------------------------------------------------------- "If it deals damage to you this way"

        [Test]
        public void MinionOfLeshracIsTappedByItsOwnDamage()
        {
            var game = Start();
            var minion = game.Put(0, Real("Minion of Leshrac"));
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, minion.IsTapped), Is.EqualTo((35, true)), "There is nothing else to sacrifice.");
        }

        [Test]
        public void MinionOfLeshracStaysUntappedWhenTheDamageIsPrevented()
        {
            // "If you don't sacrifice a creature at the beginning of your upkeep ... but you somehow prevent all the damage Minion of Leshrac would
            // deal to you, then you don't tap Minion of Leshrac."
            var game = Start();
            var minion = game.Put(0, Real("Minion of Leshrac"));
            game.Put(0, TestCards.Enchantment("Prevent all damage that would be dealt to you."));
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, minion.IsTapped), Is.EqualTo((40, false)));
        }

        [Test]
        public void MishrasWarMachineWantsACard()
        {
            foreach (var discards in new[] { true, false })
            {
                var game = Start();
                var machine = game.Put(0, Real("Mishra's War Machine"));
                game.Main(1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.ResolveStack();
                Assert.That(game.State.PendingChoice, Is.Not.Null);
                game.Choose(discards ? 0 : game.Options.Count - 1);
                while (game.State.PendingChoice != null) game.Choose(0);
                game.ResolveStack();
                Assert.That((game.Player(0).Life, machine.IsTapped), Is.EqualTo(discards ? (40, false) : (37, true)));
            }
        }
    }
}

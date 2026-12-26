using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Rules that only few cards need, with the official text and rulings of those cards: abilities that wait until something is so (603.8), attacks that depend on whom (508.1c), what can't have
    /// more counters (704.5r), and the sectors of Space Beleren (702.158).
    /// </summary>
    public sealed class UnusualRuleTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") => MockDecks.Card(name, cost, "Creature — " + type, text, power, toughness);
        private static CardDefinition Island => MockDecks.BasicLand('U');

        private static string AttackError(TestGame game, CardInstance attacker, int player) =>
            ActionRules.GetAttackerError(game.State, attacker.ControllerId, new AttackDeclaration(attacker.InstanceId, GameTarget.Player(player)));

        // ---------------------------------------------------------------- What is so (603.8)

        [Test]
        public void LastLaughEndsWithoutCreatures()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var laugh = game.Put(0, Real("Last Laugh"));
            game.PassAround();
            Assert.That(laugh.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", On(bear));
            Assert.That(game.State.Stack.Any(i => i.SourceCardId == laugh.InstanceId), Is.True, "It uses the stack, and players can respond.");
            game.ResolveStack();
            Assert.That(laugh.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AnEnchantmentThatBecomesACreatureIsNoEnchantmentAnyMore()
        {
            var game = new TestGame().Main();
            var sleeper = game.Put(0, Real("Veiled Crocodile"));
            var cards = game.Player(2).Hand.ToList();
            foreach (var card in cards.Skip(1)) game.Engine.MoveCard(card, ZoneType.Exile);
            Assert.That(sleeper.IsCreature, Is.False);
            game.Engine.MoveCard(cards[0], ZoneType.Exile);
            game.PassAround();
            game.ResolveStack();
            Assert.That((sleeper.Power, sleeper.Toughness, sleeper.Effective.HasType("Crocodile"), sleeper.Effective.HasType("Enchantment")), Is.EqualTo((4, 4, true, false)));
        }

        [Test]
        public void OpalAcrolithGoesBackAndForth()
        {
            var game = new TestGame().Main(1);
            var opal = game.Put(0, Real("Opal Acrolith"));
            game.Resolve(1, Bear, "GC");
            game.ResolveStack();
            Assert.That((opal.IsCreature, opal.Power, opal.Toughness), Is.EqualTo((true, 2, 4)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, opal, "becomes an enchantment");
            game.PassAround();
            Assert.That((opal.IsCreature, opal.Effective.HasType("Enchantment"), opal.Effective.HasType("Soldier")), Is.EqualTo((false, true, false)));

            // It costs nothing, so somebody may do it as often as they like. Only the last time counts, and nothing piles up.
            var effects = game.State.ContinuousEffects.Count;
            for (var i = 0; i < 5; i++)
            {
                game.Use(0, opal, "becomes an enchantment");
                game.PassAround();
            }
            Assert.That((game.State.ContinuousEffects.Count, opal.IsCreature), Is.EqualTo((effects, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Bear, "GC");
            game.ResolveStack();
            Assert.That((opal.IsCreature, opal.Effective.HasType("Enchantment")), Is.EqualTo((true, false)));
        }

        [TestCase("Endangered Armodon", ZoneType.Graveyard)]
        [TestCase("Lurking Jackals", ZoneType.Battlefield)]
        public void OtherThingsThatAreSo(string name, ZoneType zone)
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real(name));
            game.Put(0, Creature("Imp", "{B}", 1, 1));
            game.Player(3).Life = 10;
            game.PassAround();
            game.ResolveStack();
            Assert.That((card.Zone, zone == ZoneType.Graveyard || card.IsCreature), Is.EqualTo((zone, true)));
        }

        [Test]
        public void HiddenPredatorsWaitForAStrongCreatureOfAnOpponent()
        {
            var game = new TestGame().Main();
            var predators = game.Put(0, Real("Hidden Predators"));
            game.Put(0, Creature("Own Giant", "{G}", 5, 5));
            game.Put(1, Creature("Small", "{G}", 3, 5));
            game.PassAround();
            Assert.That(predators.IsCreature, Is.False);
            game.Put(2, Creature("Giant", "{G}", 4, 1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((predators.IsCreature, predators.Power), Is.EqualTo((true, 4)));
        }

        // ---------------------------------------------------------------- Attacks that depend on whom (508.1c)

        [Test]
        public void DandanAttacksOnlyWhereThereAreIslands()
        {
            var game = new TestGame().Main();
            var island = game.Put(0, Island);
            game.Put(2, Island);
            var fish = game.Put(0, Real("Dandân"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((AttackError(game, fish, 1), AttackError(game, fish, 2)), Is.EqualTo(("Dandân can't attack P1.", (string)null)));
            game.Submit(new DeclareAttackers(0));
            game.Resolve(0, Instant("Return target permanent to its owner's hand."), "G", On(island));
            game.ResolveStack();
            Assert.That(fish.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheGoonNeedsMoreCreatures()
        {
            var game = new TestGame().Main();
            var goon = game.Put(0, Real("Goblin Goon"));
            game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((AttackError(game, goon, 1) == null, AttackError(game, goon, 2) == null), Is.EqualTo((false, true)));
            game.Put(0, Bear);
            Assert.That(AttackError(game, goon, 1), Is.Null);
        }

        [Test]
        public void TheGoonAlsoNeedsMoreCreaturesToBlock()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var goon = game.Put(1, Real("Goblin Goon"));
            game.Attack((bear, GameTarget.Player(1)));
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(goon.InstanceId, bear.InstanceId)), Is.EqualTo("Goblin Goon can't block."));
            game.Put(1, Bear);
            Assert.That(ActionRules.GetBlockerError(game.State, 1, new BlockDeclaration(goon.InstanceId, bear.InstanceId)), Is.Null);
        }

        [Test]
        public void SomeAttackOnlyCertainPlayers()
        {
            var game = new TestGame().Main();
            var (hireling, octopus, gargoyle) = (game.Put(0, Real("Crown-Hunter Hireling")), game.Put(0, Real("Godhunter Octopus")), game.Put(0, Real("Vantress Gargoyle")));
            game.State.MonarchId = 2;
            var bear = game.Put(3, Bear);
            for (var i = 0; i < 7; i++) game.Put(1, Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            bool[] Can(CardInstance card) => new[] { 1, 2, 3 }.Select(p => AttackError(game, card, p) == null).ToArray();
            Assert.That(Can(hireling), Is.EqualTo(new[] { false, true, false }));
            Assert.That(Can(gargoyle), Is.EqualTo(new[] { true, false, false }));
            Assert.That(Can(octopus), Is.EqualTo(new[] { false, false, false }));
            var aura = game.Put(0, MockDecks.Card("Growth", "{G}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."));
            aura.AttachedToId = bear.InstanceId;
            Assert.That(Can(octopus), Is.EqualTo(new[] { false, false, true }), "An enchanted permanent is enough.");
        }

        // ---------------------------------------------------------------- Counter limits (704.5r)

        [Test]
        public void RasputinHasNoMoreThanSevenDreams()
        {
            var game = new TestGame().Main();
            var rasputin = game.Resolve(0, Real("Rasputin Dreamweaver"), "CCCCWU");
            Assert.That(rasputin.GetCounters("dream"), Is.EqualTo(7));
            ((IGameEffects)game.Engine).AddCounters(rasputin.InstanceId, "dream", 3);
            game.PassAround();
            Assert.That(rasputin.GetCounters("dream"), Is.EqualTo(7));
        }

        [TestCase(false, 7)]
        [TestCase(true, 6)]
        public void RasputinDreamsWhenHeStartsTheTurnUntapped(bool isTapped, int expected)
        {
            var game = new TestGame().Main();
            var rasputin = game.Resolve(0, Real("Rasputin Dreamweaver"), "CCCCWU");
            game.Submit(new TapForMana(0, rasputin.InstanceId));
            Assert.That((rasputin.GetCounters("dream"), game.Player(0).ManaPool.ToString()), Is.EqualTo((6, "{C}")));
            if (isTapped) ((IGameEffects)game.Engine).SetTapped(rasputin.InstanceId, true);
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((rasputin.IsTapped, rasputin.GetCounters("dream")), Is.EqualTo((false, expected)));
        }

        // ---------------------------------------------------------------- Sectors (702.158, 704.5u)

        private static (TestGame Game, CardInstance Beleren, CardInstance Mine, CardInstance[] Theirs) DivideTheBattlefield()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, Creature("Mine", "{G}", 2, 2));
            var theirs = new[] { game.Put(1, Creature("First", "{G}", 2, 2)), game.Put(1, Creature("Second", "{G}", 2, 2)), game.Put(2, Creature("Third", "{G}", 2, 2)) };
            var beleren = game.Resolve(0, Real("Space Beleren"), "CCWU");
            return (game, beleren, mine, theirs);
        }

        [Test]
        public void OpponentsChooseTheirSectorsFirst()
        {
            var (game, _, mine, theirs) = DivideTheBattlefield();
            Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.CardId.Value), Is.EqualTo((1, theirs[0].InstanceId)));
            game.Say("Alpha");
            game.Say("Beta");
            Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.CardId.Value), Is.EqualTo((2, theirs[2].InstanceId)));
            game.Say("Gamma");
            Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.CardId.Value), Is.EqualTo((0, mine.InstanceId)));
            Assert.That(game.Options, Is.EqualTo(new[] { "Alpha sector (1 creature)", "Beta sector (1 creature)", "Gamma sector (1 creature)" }));
            game.Say("Alpha");
            Assert.That(theirs.Append(mine).Select(c => c.Sector), Is.EqualTo(new[] { "alpha", "beta", "gamma", "alpha" }));
        }

        [Test]
        public void CreaturesAreBlockedOnlyInTheirSector()
        {
            var (game, beleren, mine, theirs) = DivideTheBattlefield();
            game.Say("Alpha", "Beta", "Gamma", "Beta");
            game.Use(0, beleren, "Creatures in each sector");
            game.PassAround();
            Assert.That((beleren.Loyalty, ActionRules.GetEvasionError(game.State, mine, theirs[0]) == null, ActionRules.GetEvasionError(game.State, mine, theirs[1]) == null), Is.EqualTo((4, false, true)));
            // Without space sculptor there are no sectors any more, and everybody can block again.
            game.Resolve(0, Instant("Destroy target planeswalker."), "G", On(beleren));
            Assert.That((mine.Sector, ActionRules.GetEvasionError(game.State, mine, theirs[0])), Is.EqualTo(((string)null, (string)null)));
        }

        [Test]
        public void ANewCreatureNeedsASectorAndTheOthersKeepTheirs()
        {
            var (game, beleren, mine, theirs) = DivideTheBattlefield();
            game.Say("Alpha", "Beta", "Gamma", "Beta");
            game.Resolve(0, Creature("New", "{G}", 1, 1), "G");
            game.Say("Beta");
            game.Use(0, beleren, "Put a +1/+1 counter");
            game.PassAround();
            game.Say("Beta sector (3 creatures)");
            Assert.That((mine.Power, theirs[1].Power, theirs[0].Power, game.Named(0, "New").Single().Power), Is.EqualTo((3, 3, 2, 2)));
        }

        /// <summary>"Once a permanent gets a sector designation, it keeps it until no player controls a permanent with space sculptor or an ability whose source has space sculptor."</summary>
        [Test]
        public void TheLastAbilityStillKnowsTheSectors()
        {
            var (game, beleren, mine, theirs) = DivideTheBattlefield();
            game.Say("Alpha", "Alpha", "Gamma", "Beta");
            ((IGameEffects)game.Engine).AddCounters(beleren.InstanceId, CounterType.Loyalty, 2);
            game.Use(0, beleren, "Destroy all creatures");
            Assert.That((beleren.Zone, mine.Sector), Is.EqualTo((ZoneType.Graveyard, "beta")));
            game.PassAround();
            game.Say("Alpha");
            Assert.That(theirs.Append(mine).Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { false, false, true, true }));
            Assert.That(mine.Sector, Is.Null);
        }

        // ---------------------------------------------------------------- Several creatures that deal damage together

        /// <summary>"If one of the two target creatures you control is an illegal target as Band Together resolves, the other will still deal damage equal to its power."</summary>
        [TestCase(false, 5)]
        [TestCase(true, 3)]
        public void CreaturesThatBandTogetherHurtAtOnce(bool oneIsGone, int expected)
        {
            var game = new TestGame().Main();
            var (small, large) = (game.Put(0, MockDecks.Creature("Small", "{G}", "Elf", 2, 2)), game.Put(0, MockDecks.Creature("Large", "{G}", "Elf", 3, 3)));
            var wall = game.Put(1, MockDecks.Creature("Wall", "{W}", "Wall", 0, 9));
            game.Cast(0, Real("Band Together"), "GCC", On(small), On(large), On(wall));
            if (oneIsGone) game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", On(small));
            game.ResolveStack();
            Assert.That((wall.DamageMarked, small.DamageMarked + large.DamageMarked), Is.EqualTo((expected, 0)));
        }

        /// <summary>The second creature is another one, and does not have to be there.</summary>
        [Test]
        public void FriendlyRivalryNeedsALegendForItsSecondCreature()
        {
            var game = new TestGame().Main();
            var (bear, hound) = (game.Put(0, Bear), game.Put(0, Real("Isamaru, Hound of Konda")));
            var wall = game.Put(1, MockDecks.Creature("Wall", "{W}", "Wall", 0, 9));
            game.Resolve(0, Real("Friendly Rivalry"), "RG", On(bear), On(hound), On(wall));
            Assert.That(wall.DamageMarked, Is.EqualTo(4));

            game.Put(0, Real("Friendly Rivalry"), ZoneType.Hand);
            game.GiveMana(0, "RG");
            var again = game.Player(0).Hand.Last();
            game.Submit(new CastSpell(0, again.InstanceId));
            game.Say(game.Options.First(o => o.StartsWith("Isamaru")));
            Assert.That(game.Options.Any(o => o.StartsWith("Isamaru") || o.StartsWith("Bear")), Is.False);
        }

        /// <summary>"You choose how many counters to remove from Geistflame Reservoir as you activate its second ability, not as it resolves."</summary>
        [Test]
        public void AnyNumberOfCountersIsChosenWithTheCost()
        {
            var game = new TestGame().Main();
            var man = game.Put(0, Real("The Astonishing Ant-Man"));
            ((IGameEffects)game.Engine).AddCounters(man.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.GiveMana(0, "GCC");
            game.Submit(new ActivateAbility(0, man.InstanceId, 0, x: 2));
            Assert.That(man.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.Effective.HasType("Insect")), Is.EqualTo(2));

            var reservoir = game.Put(0, Real("Geistflame Reservoir"));
            ((IGameEffects)game.Engine).AddCounters(reservoir.InstanceId, "charge", 4);
            game.GiveMana(0, "RC");
            game.Submit(new ActivateAbility(0, reservoir.InstanceId, 0, targets: new[] { GameTarget.Player(1) }, x: 4));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, reservoir.GetCounters("charge")), Is.EqualTo((36, 0)));
        }

        // ---------------------------------------------------------------- Teams

        /// <summary>102.4: in a game without teams, "your team" is you, and nobody has teammates.</summary>
        [Test]
        public void YourTeamIsYou()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Regna, the Redeemer"));
            game.Put(0, Real("Sylvia Brightspear"));
            var (mine, other) = (game.Put(0, MockDecks.Creature("Drake", "{R}", "Dragon", 1, 1)), game.Put(1, MockDecks.Creature("Wyrm", "{R}", "Dragon", 1, 1)));
            Assert.That((mine.HasKeyword(Keyword.DoubleStrike), other.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, false)));
            game.Resolve(0, Instant("Target player gains 3 life."), "G", GameTarget.Player(1));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            int Warriors() => game.State.Battlefield.Count(c => c.IsToken && c.Effective.HasType("Warrior"));
            Assert.That(Warriors(), Is.EqualTo(0));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Resolve(0, Instant("You gain 3 life."), "G");
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That((Warriors(), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((2, 2)));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Real("Imperial Mask"), "WCCCC");
            Assert.That(game.State.Battlefield.Count(c => c.Name == "Imperial Mask"), Is.EqualTo(1));
        }
    }
}

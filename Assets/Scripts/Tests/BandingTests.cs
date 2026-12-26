using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Banding and "bands with other" (702.22): attackers that are blocked together, and damage that the other player divides. The sentences in
    /// quotation marks are from the official rules and rulings.
    /// </summary>
    public sealed partial class BandingTests
    {
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "", string type = "Beast") => MockDecks.Creature(name, "{G}", type, power, toughness, text);
        private static CardDefinition Legend(string name, int power = 2, int toughness = 2) => MockDecks.Card(name, "{W}", "Legendary Creature — Human", "", power, toughness);

        /// <summary>A game that stops when somebody has to divide combat damage.</summary>
        private static TestGame Start(int players = 2) => new TestGame(players, options: new GameOptions()).Main();

        private static void AttackPlayer(TestGame game, params CardInstance[] attackers) => game.Attack(attackers.Select(a => (a, At(1))).ToArray());

        /// <summary>Everybody has seen the attacks, and then player 1 blocks.</summary>
        private static void Block(TestGame game, params (CardInstance Blocker, CardInstance Attacker)[] blocks)
        {
            game.ResolveStack();
            game.PassAround();
            game.Submit(new DeclareBlockers(1, blocks.Select(b => new BlockDeclaration(b.Blocker.InstanceId, b.Attacker.InstanceId)).ToArray()));
        }

        private static AttackingCreature AttackOf(TestGame game, CardInstance card) => game.State.Combat.Attackers.Single(a => a.CardId == card.InstanceId);
        private static string BlockersOf(TestGame game, CardInstance attacker) => string.Join(", ", AttackOf(game, attacker).BlockerIds.Select(id => game.State.GetCard(id).Name));
        private static string BandOf(TestGame game, CardInstance attacker) => string.Join(", ", game.State.Combat.FindBand(AttackOf(game, attacker)).Select(a => game.State.GetCard(a.CardId).Name));
        private static AssignDamage Give(int player, CardInstance creature, params (GameTarget Target, int Amount)[] parts) =>
            new AssignDamage(player, creature.InstanceId, parts.Select(p => new DamageAssignment(p.Target, p.Amount)).ToArray());

        // ---------------------------------------------------------------- Who is in a band

        [Test]
        public void WhoeverBlocksOneOfABandBlocksAllOfIt()
        {
            // The example of 702.22: "A player attacks with a band consisting of a creature with flying and a creature with swampwalk. The defending
            // player, who controls a Swamp, can block the flying creature if able. If they do, then the creature with swampwalk will also become
            // blocked by the blocking creature(s)."
            var game = Start();
            var (pegasus, wraith) = (game.Put(0, Real("Mesa Pegasus")), game.Put(0, Named("Wraith", 3, 3, "Swampwalk")));
            var spider = game.Put(1, Named("Spider", 0, 9, "Reach"));
            game.Put(1, MockDecks.BasicLand('B'));
            AttackPlayer(game, pegasus, wraith);
            Assert.That((game.State.PendingChoice.Prompt, string.Join(" | ", game.Options)), Is.EqualTo(("Who attacks in a band with Mesa Pegasus?", "Wraith | Nobody")));
            game.Say("Wraith");
            Block(game, (spider, pegasus));
            Assert.That((BlockersOf(game, pegasus), BlockersOf(game, wraith)), Is.EqualTo(("Spider", "Spider")));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).Life, spider.DamageMarked), Is.EqualTo((40, 4)));
        }

        [Test]
        public void TheOtherOneCannotBeBlockedItself()
        {
            var game = Start();
            var (pegasus, wraith) = (game.Put(0, Real("Mesa Pegasus")), game.Put(0, Named("Wraith", 3, 3, "Swampwalk")));
            var spider = game.Put(1, Named("Spider", 0, 9, "Reach"));
            game.Put(1, MockDecks.BasicLand('B'));
            AttackPlayer(game, pegasus, wraith);
            game.Say("Wraith");
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(spider.InstanceId, wraith.InstanceId)), "");
        }

        [Test]
        public void OnlyOneOfABandMayBeWithoutBanding()
        {
            // "A maximum of one nonbanding creature can join an attacking band no matter how many creatures with banding are in it."
            var game = Start();
            var hero = game.Put(0, Real("Benalish Hero"));
            var (infantry, bear, wolf) = (game.Put(0, Real("Benalish Infantry")), game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            AttackPlayer(game, hero, infantry, bear, wolf);
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Benalish Infantry | Bear | Wolf | Nobody"));
            game.Say("Bear");
            Assert.That((game.State.PendingChoice.Prompt, string.Join(" | ", game.Options)), Is.EqualTo(("Who else attacks in a band with Benalish Hero and Bear?", "Benalish Infantry | No more")));
            game.Say("Benalish Infantry");
            Assert.That(game.State.PendingChoice, Is.Null, "Nobody else could join them, and the wolf has no banding.");
            Assert.That((BandOf(game, hero), BandOf(game, bear), BandOf(game, wolf)), Is.EqualTo(("Benalish Infantry, Bear", "Benalish Hero, Benalish Infantry", "")));
            Assert.That(game.Engine.Log, Does.Contain("Benalish Hero and Bear and Benalish Infantry attack in a band."));
        }

        [Test]
        public void ThereCanBeSeveralBandsAndNobodyIsInTwo()
        {
            var game = Start();
            var (hero, infantry) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Real("Benalish Infantry")));
            var (bear, wolf) = (game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            AttackPlayer(game, hero, infantry, bear, wolf);
            game.Say("Bear", "No more");
            Assert.That((game.State.PendingChoice.Prompt, string.Join(" | ", game.Options)), Is.EqualTo(("Who attacks in a band with Benalish Infantry?", "Wolf | Nobody")));
            game.Say("Wolf");
            Assert.That((BandOf(game, hero), BandOf(game, infantry)), Is.EqualTo(("Bear", "Wolf")));
            var guard = game.Put(1, Named("Guard", 0, 9));
            Block(game, (guard, wolf));
            Assert.That((BlockersOf(game, hero), BlockersOf(game, bear), BlockersOf(game, infantry), BlockersOf(game, wolf)), Is.EqualTo(("", "", "Guard", "Guard")));
        }

        [Test]
        public void ABandAttacksOneAndTheSame()
        {
            // 702.22d: "All creatures in an attacking band must attack the same player, planeswalker, or battle."
            var game = Start(3);
            var hero = game.Put(0, Real("Benalish Hero"));
            var (bear, wolf, elf) = (game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)), game.Put(0, Named("Elf", 1, 1)));
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Jace", "+1: You gain 1 life."));
            ((IGameEffects)game.Engine).AddCounters(walker.InstanceId, CounterType.Loyalty, 5);
            game.Attack((hero, At(1)), (bear, At(2)), (wolf, On(walker)), (elf, At(1)));
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Elf | Nobody"));
        }

        [Test]
        public void NobodyIsAskedWhenThereIsNoBandToForm()
        {
            var game = Start(3);
            var (hero, bear, wolf) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            game.Attack((hero, At(1)), (bear, At(2)), (wolf, At(2)));
            Assert.That((game.State.PendingChoice, game.State.Step), Is.EqualTo(((PendingChoice)null, TurnStep.DeclareAttackers)));
            Assert.That(hero.IsTapped, Is.True);
        }

        [Test]
        public void ABandLastsWhenBandingIsLost()
        {
            // 702.22e: "Once an attacking band has been announced, it lasts for the rest of combat, even if something later removes banding or
            // 'bands with other' from one or more of the creatures in the band."
            var game = Start();
            var (hero, bear, guard) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Bear), game.Put(1, Named("Guard", 0, 9)));
            AttackPlayer(game, hero, bear);
            game.Say("Bear");
            game.Resolve(0, TestCards.Instant("Target creature loses all abilities until end of turn."), "G", On(hero));
            Assert.That(hero.HasKeyword(Keyword.Banding), Is.False);
            Block(game, (guard, bear));
            Assert.That((BlockersOf(game, hero), BlockersOf(game, bear)), Is.EqualTo(("Guard", "Guard")));
        }

        [Test]
        public void WhoeverLeavesCombatLeavesTheBand()
        {
            // 702.22f: "An attacking creature that's removed from combat is also removed from the band it was in."
            var game = Start();
            var (hero, infantry, bear, guard) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Real("Benalish Infantry")), game.Put(0, Bear), game.Put(1, Named("Guard", 0, 9)));
            AttackPlayer(game, hero, infantry, bear);
            game.Say("Benalish Infantry", "Bear");
            ((IGameEffects)game.Engine).RemoveFromCombat(hero.InstanceId);
            Assert.That((BandOf(game, infantry), BandOf(game, bear)), Is.EqualTo(("Bear", "Benalish Infantry")), "The two others are still one band.");
            Block(game, (guard, bear));
            Assert.That(BlockersOf(game, infantry), Is.EqualTo("Guard"));
        }

        [Test]
        public void ABandIsBlockedByAnEffectAsAWhole()
        {
            // 702.22i: "If one member of a band would become blocked due to an effect, the entire band becomes blocked."
            var game = Start();
            var (hero, bear, wolf) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            var runner = game.Put(1, Real("Trap Runner"));
            runner.SummoningSickness = false;
            AttackPlayer(game, hero, bear, wolf);
            game.Say("Bear");
            Block(game);
            game.Pass();
            game.Use(1, runner, "becomes blocked", On(bear));
            game.ResolveStack();
            Assert.That((AttackOf(game, hero).IsBlocked, AttackOf(game, bear).IsBlocked, AttackOf(game, wolf).IsBlocked), Is.EqualTo((true, true, false)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "Only the wolf gets through.");
        }

        [Test]
        public void EachInABandKeepsItsOwnAbilities()
        {
            // 702.22g: "Banding doesn't cause attacking creatures to share abilities, nor does it remove any abilities."
            var game = Start();
            var (pegasus, bear) = (game.Put(0, Real("Mesa Pegasus")), game.Put(0, Bear));
            AttackPlayer(game, pegasus, bear);
            game.Say("Bear");
            Assert.That((bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Banding), pegasus.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false, true)));
        }

        // ---------------------------------------------------------------- Bands with other

        [Test]
        public void BandsWithOtherTakesAnyNumberOfItsKind()
        {
            // 702.22c: "They may also declare that one or more attacking [quality] creatures with 'bands with other [quality]' and any number of
            // other attacking [quality] creatures are all in a band."
            var game = Start();
            game.Put(0, Real("Cathedral of Serra"));
            var (white, green, other) = (game.Put(0, Legend("White")), game.Put(0, MockDecks.Card("Green", "{G}", "Legendary Creature — Elf", "", 2, 2)), game.Put(0, MockDecks.Card("Blue", "{U}", "Legendary Creature — Merfolk", "", 2, 2)));
            var bear = game.Put(0, Bear);
            AttackPlayer(game, green, white, other, bear);
            Assert.That((game.State.PendingChoice.Prompt, string.Join(" | ", game.Options)), Is.EqualTo(("Who attacks in a band with White?", "Green | Blue | Nobody")));
            game.Say("Green", "Blue");
            Assert.That(BandOf(game, white), Is.EqualTo("Green, Blue"));
        }

        [Test]
        public void WolvesOfTheHuntBandWithEachOther()
        {
            var game = Start();
            var hunter = game.Put(0, Real("Master of the Hunt"));
            for (var i = 0; i < 3; i++)
            {
                game.GiveMana(0, "GGGG");
                game.Use(0, hunter, "Create a 1/1");
                game.ResolveStack();
            }
            var wolves = game.Named(0, "Wolves of the Hunt");
            Assert.That(wolves.Count, Is.EqualTo(3));
            foreach (var wolf in wolves) wolf.SummoningSickness = false;
            var bear = game.Put(0, Bear);
            AttackPlayer(game, wolves[0], wolves[1], wolves[2], bear);
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Wolves of the Hunt | Wolves of the Hunt | Nobody"), "The bear has another name.");
            game.Say("Wolves of the Hunt", "Wolves of the Hunt");
            Assert.That(game.State.Combat.FindBand(AttackOf(game, wolves[2])).Count, Is.EqualTo(2));
        }

        [Test]
        public void WhoeverLosesBandingLosesBandsWithOther()
        {
            // 702.22b: "If an effect causes a permanent to lose banding, the permanent loses all 'bands with other' abilities as well."
            var game = Start();
            game.Put(0, Real("Cathedral of Serra"));
            var (one, two) = (game.Put(0, Legend("One")), game.Put(0, Legend("Two")));
            Assert.That(one.Effective.Keywords.Any(k => k.StartsWith(Keyword.BandsWithOther)), Is.True);
            var tolaria = game.Put(0, Real("Tolaria"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Use(0, tolaria, "loses banding", On(one));
            game.ResolveStack();
            Assert.That(one.Effective.Keywords.Any(k => k.StartsWith(Keyword.BandsWithOther)), Is.False);
            game.Main();
            AttackPlayer(game, one, two);
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Who attacks in a band with Two?"), "It can still be in the band of the other.");
        }

        [Test]
        public void ShelkinBrownieLeavesNormalBanding()
        {
            // "Can only remove 'bands with other' and not normal 'banding' ability."
            var game = Start();
            game.Put(0, Real("Cathedral of Serra"));
            var (one, hero, brownie) = (game.Put(0, Legend("One")), game.Put(0, Real("Benalish Hero")), game.Put(0, Real("Shelkin Brownie")));
            brownie.SummoningSickness = false;
            game.Use(0, brownie, "bands with other", On(one));
            game.ResolveStack();
            Assert.That(one.Effective.Keywords.Any(k => k.StartsWith(Keyword.BandsWithOther)), Is.False);
            brownie.IsTapped = false;
            game.Use(0, brownie, "bands with other", On(hero));
            game.ResolveStack();
            Assert.That(hero.HasKeyword(Keyword.Banding), Is.True);
        }

        // ---------------------------------------------------------------- Damage

        [Test]
        public void TheDefenderDividesDamageAmongBlockersWithBanding()
        {
            // 702.22j: "if an attacking creature is being blocked by a creature with banding ... the defending player (rather than the active
            // player) chooses how the attacking creature's damage is assigned. That player can divide that creature's combat damage as they choose
            // among any creatures blocking it."
            var game = Start();
            var ox = game.Put(0, Named("Ox", 5, 5, "Trample"));
            var (shield, bear) = (game.Put(1, Real("Shield Bearer")), game.Put(1, Bear));
            AttackPlayer(game, ox);
            Block(game, (shield, ox), (bear, ox));
            game.PassAround();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId, game.State.AssigningCardId), Is.EqualTo((DecisionType.AssignDamage, 1, (int?)ox.InstanceId)));
            game.AssertRejected(Give(0, ox, (On(bear), 5)), "");
            game.AssertRejected(Give(1, ox, (On(shield), 3), (At(1), 2)), "");
            game.Submit(Give(1, ox, (On(shield), 5)));
            Assert.That((shield.Zone, bear.Zone, game.Player(1).Life, ox.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 40, 2)));
        }

        [Test]
        public void WithoutBandingTheAttackerDivides()
        {
            var game = Start();
            var ox = game.Put(0, Named("Ox", 5, 5));
            var (wolf, bear) = (game.Put(1, Named("Wolf", 2, 2)), game.Put(1, Bear));
            AttackPlayer(game, ox);
            Block(game, (wolf, ox), (bear, ox));
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
        }

        [Test]
        public void TheDefenderDividesForTwoThatBandWithOther()
        {
            // "or by both a [quality] creature with 'bands with other [quality]' and another [quality] creature"
            foreach (var hasAnother in new[] { true, false })
            {
                var game = Start();
                var ox = game.Put(0, Named("Ox", 5, 5));
                game.Put(1, Real("Cathedral of Serra"));
                var (one, two) = (game.Put(1, Legend("One")), game.Put(1, hasAnother ? MockDecks.Card("Two", "{G}", "Legendary Creature — Elf", "", 2, 2) : Bear));
                AttackPlayer(game, ox);
                Block(game, (one, ox), (two, ox));
                game.PassAround();
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(hasAnother ? 1 : 0));
            }
        }

        [Test]
        public void TheAttackerDividesDamageOfWhoBlocksABand()
        {
            // 702.22k: "if a blocking creature is blocking a creature with banding ... the active player (rather than the defending player) chooses
            // how the blocking creature's damage is assigned."
            var game = Start();
            var (hero, bear, guard) = (game.Put(0, Real("Benalish Hero")), game.Put(0, Bear), game.Put(1, Named("Guard", 3, 9)));
            AttackPlayer(game, hero, bear);
            game.Say("Bear");
            Block(game, (guard, hero));
            game.PassAround();
            Assert.That((game.State.DecisionPlayerId, game.State.AssigningCardId), Is.EqualTo((0, (int?)guard.InstanceId)));
            game.AssertRejected(Give(1, guard, (On(bear), 3)), "");
            game.Submit(Give(0, guard, (On(hero), 3)));
            Assert.That((hero.Zone, bear.Zone, guard.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 3)));
        }

        [Test]
        public void TheUsualDivisionSparesAsManyAsPossible()
        {
            var game = Start();
            var ox = game.Put(0, Named("Ox", 4, 5));
            var (shield, wall) = (game.Put(1, Real("Shield Bearer")), game.Put(1, Named("Wall", 0, 4)));
            AttackPlayer(game, ox);
            Block(game, (shield, ox), (wall, ox));
            game.PassAround();
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<AssignDamage>().First());
            Assert.That((shield.Zone, wall.Zone, shield.DamageMarked + wall.DamageMarked), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 4)));
        }

        [Test]
        public void TheUsualDivisionGivesUpTheLeastWhenOneHasToDie()
        {
            var game = Start();
            var ox = game.Put(0, Named("Ox", 7, 7));
            var (hero, giant) = (game.Put(1, Real("Benalish Hero")), game.Put(1, Named("Giant", 5, 5)));
            AttackPlayer(game, ox);
            Block(game, (hero, ox), (giant, ox));
            game.PassAround();
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<AssignDamage>().First());
            Assert.That((hero.Zone, giant.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void DamageAsThoughNotBlockedIsUpToTheDefender()
        {
            // Thorn Elemental: "If blocked by a creature with banding, the defending player decides whether or not the damage is assigned 'as though
            // it weren't blocked.'"
            var game = Start();
            var elemental = game.Put(0, Named("Thorn", 7, 7, "You may have this creature assign its combat damage as though it weren't blocked."));
            var hero = game.Put(1, Real("Benalish Hero"));
            AttackPlayer(game, elemental);
            Block(game, (hero, elemental));
            game.PassAround();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId), Is.EqualTo((DecisionType.AssignDamage, 1)));
            game.Submit(Give(1, elemental, (On(hero), 7)));
            Assert.That((hero.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        // ---------------------------------------------------------------- Real cards

        [Test]
        public void IcatianSkirmishersGiveTheirBandFirstStrike()
        {
            var game = Start();
            var (skirmishers, bear, wolf) = (game.Put(0, Real("Icatian Skirmishers")), game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            AttackPlayer(game, skirmishers, bear, wolf);
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.FirstStrike), wolf.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((true, false)));
        }

        [Test]
        public void UrzasEngineGivesItsBandTrample()
        {
            var game = Start();
            var (engine, bear, wolf) = (game.Put(0, Real("Urza's Engine")), game.Put(0, Bear), game.Put(0, Named("Wolf", 2, 2)));
            game.GiveMana(0, "CCC");
            game.Use(0, engine, "gains banding");
            game.ResolveStack();
            AttackPlayer(game, engine, bear, wolf);
            game.Say("Bear");
            game.GiveMana(0, "CCC");
            game.Use(0, engine, "gain trample");
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.Trample), wolf.HasKeyword(Keyword.Trample)), Is.EqualTo((true, false)));
        }

        [Test]
        public void CamelProtectsItsBandFromDeserts()
        {
            var game = Start();
            var (camel, bear, wolf) = (game.Put(0, Real("Camel")), game.Put(0, Named("Bear", 2, 1)), game.Put(0, Named("Wolf", 2, 1)));
            var desert = MockDecks.Card("Desert", "", "Land — Desert", "{T}: Add {C}.\n{T}: This land deals 1 damage to target attacking creature. Activate only during the end of combat step.");
            var deserts = Enumerable.Range(0, 3).Select(_ => game.Put(1, desert)).ToList();
            AttackPlayer(game, camel, bear, wolf);
            game.Say("Bear");
            game.AdvanceTo(TurnStep.EndOfCombat);
            foreach (var (land, victim) in deserts.Zip(new[] { camel, bear, wolf }, (d, v) => (d, v)))
            {
                while (game.State.PriorityPlayerId != 1) game.Pass();
                game.Use(1, land, "deals 1 damage", On(victim));
                game.ResolveStack();
            }
            Assert.That((camel.Zone, bear.Zone, wolf.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void BatteringRamHasBandingUntilTheEndOfCombat()
        {
            var game = Start();
            var (ram, bear, wall) = (game.Put(0, Real("Battering Ram")), game.Put(0, Bear), game.Put(1, Named("Wall", 0, 9, "Defender", "Wall")));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That(ram.HasKeyword(Keyword.Banding), Is.True);
            AttackPlayer(game, ram, bear);
            game.Say("Bear");
            Block(game, (wall, bear));
            game.ResolveStack();
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Battlefield), "It is destroyed at end of combat.");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(ram.HasKeyword(Keyword.Banding), Is.True, "500.5a: it lasts until the end of the phase, not until the beginning of that step.");
            game.ResolveStack();
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(ram.HasKeyword(Keyword.Banding), Is.False);
        }

        [Test]
        public void WallOfCaltropsNeedsAnotherWallAndNobodyElse()
        {
            foreach (var with in new[] { "Wall", "Wall and Bear", "" })
            {
                var game = Start();
                var ox = game.Put(0, Named("Ox", 5, 5));
                var caltrops = game.Put(1, Real("Wall of Caltrops"));
                var (wall, bear) = (game.Put(1, Named("Stone", 0, 4, "Defender", "Wall")), game.Put(1, Bear));
                AttackPlayer(game, ox);
                var blockers = new[] { caltrops }.Concat(with.Contains("Wall") ? new[] { wall } : new CardInstance[0]).Concat(with.Contains("Bear") ? new[] { bear } : new CardInstance[0]);
                Block(game, blockers.Select(b => (b, ox)).ToArray());
                game.ResolveStack();
                Assert.That(caltrops.HasKeyword(Keyword.Banding), Is.EqualTo(with == "Wall"), with);
            }
        }

        [Test]
        public void DireWolvesNeedAPlains()
        {
            var game = Start();
            var wolves = game.Put(0, Real("Dire Wolves"));
            Assert.That(wolves.HasKeyword(Keyword.Banding), Is.False);
            game.Put(0, MockDecks.BasicLand('W'));
            game.Notice();
            Assert.That(wolves.HasKeyword(Keyword.Banding), Is.True);
        }

        [TestCase("Helm of Chatzuk", "C")]
        [TestCase("Baton of Morale", "CC")]
        [TestCase("Icatian Infantry", "C")]
        [TestCase("Beast Walkers", "G")]
        public void SomethingGivesBandingUntilEndOfTurn(string name, string mana)
        {
            var game = Start();
            var (source, bear) = (game.Put(0, Real(name)), game.Put(0, Bear));
            source.SummoningSickness = false;
            game.GiveMana(0, mana);
            var isForItself = source.IsCreature;
            game.Use(0, source, "gains banding", isForItself ? new GameTarget[0] : new[] { On(bear) });
            game.ResolveStack();
            Assert.That((isForItself ? source : bear).HasKeyword(Keyword.Banding), Is.True);
            game.Main(1);
            Assert.That((isForItself ? source : bear).HasKeyword(Keyword.Banding), Is.False);
        }

        [Test]
        public void OtherWaysToBanding()
        {
            var game = Start();
            var (wall, bird) = (game.Put(0, Named("Stone", 0, 4, "Defender", "Wall")), game.Put(0, Named("Falcon", 1, 1, "Flying", "Bird")));
            game.Put(0, Real("Fortified Area"));
            Assert.That((wall.HasKeyword(Keyword.Banding), wall.Power), Is.EqualTo((true, 1)));
            var soraya = game.Put(0, Real("Soraya the Falconer"));
            game.GiveMana(0, "CW");
            game.Use(0, soraya, "gains banding", On(bird));
            game.ResolveStack();
            Assert.That((bird.HasKeyword(Keyword.Banding), bird.Power), Is.EqualTo((true, 2)));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Cooperation"), "CCW", On(bear));
            Assert.That(bear.HasKeyword(Keyword.Banding), Is.True);
            game.Resolve(0, Real("Errand of Duty"), "CW");
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).HasKeyword(Keyword.Banding), Is.True);
        }

        [Test]
        public void NaturesBlessingLasts()
        {
            // "This ability has no duration."
            var game = Start();
            var (blessing, bear) = (game.Put(0, Real("Nature's Blessing")), game.Put(0, Bear));
            foreach (var answer in new[] { "+1/+1 counter", "banding", "first strike", "trample" })
            {
                game.Put(0, Forest, ZoneType.Hand);
                game.GiveMana(0, "GW");
                game.Use(0, blessing, "Put a +1/+1 counter", On(bear));
                while (game.State.PendingChoice != null && game.State.Stack.Count == 0) game.Choose(0); // What is discarded.
                game.ResolveStack(answer);
            }
            game.Main(1);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Banding), bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Trample)), Is.EqualTo((3, true, true, true)));
        }

        [Test]
        public void UrzasAvengerChoosesOneOfFour()
        {
            var game = Start();
            var avenger = game.Put(0, Real("Urza's Avenger"));
            game.Use(0, avenger, "your choice of");
            game.ResolveStack("anding");
            Assert.That((avenger.Power, avenger.Toughness, avenger.HasKeyword(Keyword.Banding)), Is.EqualTo((3, 3, true)));
        }

        [Test]
        public void AyeshaTanakaWatchesArtifacts()
        {
            var game = Start();
            var ayesha = game.Put(0, Real("Ayesha Tanaka"));
            ayesha.SummoningSickness = false;
            var (relic, sage) = (game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", "{T}: You gain 5 life.")), game.Put(1, Named("Sage", 1, 1, "{T}: You gain 5 life.")));
            sage.SummoningSickness = false;
            game.Pass();
            game.Use(1, sage, "You gain 5 life");
            var ofSage = game.State.Stack.Last().Id;
            game.Use(1, relic, "You gain 5 life");
            var ofRelic = game.State.Stack.Last().Id;
            game.Pass();
            game.AssertRejected(new ActivateAbility(0, ayesha.InstanceId, 0, new[] { GameTarget.Ability(ofSage) }), "");
            game.Use(0, ayesha, "Counter target activated ability", GameTarget.Ability(ofRelic));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(45), "Nobody could pay {W} for the ability of the artifact.");
        }

        [Test]
        public void SplinteringWindHurtsWhoeverLetsTheSplinterGo()
        {
            var game = Start();
            var (wind, bear, elf) = (game.Put(0, Real("Splintering Wind")), game.Put(1, Bear), game.Put(0, Named("Elf", 1, 1)));
            game.GiveMana(0, "CCG");
            game.Use(0, wind, "deals 1 damage", On(bear));
            game.ResolveStack();
            var splinter = game.Named(0, "Splinter").Single();
            Assert.That((bear.DamageMarked, splinter.HasKeyword(Keyword.Flying)), Is.EqualTo((1, true)));
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Don't pay");
            game.ResolveStack();
            Assert.That((game.Named(0, "Splinter").Count, game.Player(0).Life, elf.Zone, bear.Zone), Is.EqualTo((0, 39, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void ABotAttacksWithoutBands()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Benalish Hero"));
            game.Put(0, Bear);
            game.Attack(game.Player(0).Battlefield.Select(c => (c, At(1))).ToArray());
            game.Submit(new BasicBot(0).Choose(game.State));
            Assert.That((game.State.PendingChoice, game.State.Combat.Attackers.Any(a => a.Band != null)), Is.EqualTo(((PendingChoice)null, false)));
        }
    }
}

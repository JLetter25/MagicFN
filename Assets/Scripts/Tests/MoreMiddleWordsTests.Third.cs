using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards from Omo, Queen of Vesuva to Skyfisher Spider.
    public sealed partial class MoreMiddleWordsTests
    {
        private static IGameEffects Effects(TestGame game) => game.Engine;

        /// <summary>Uses a loyalty ability by its place on the card.</summary>
        private static void Loyalty(TestGame game, CardInstance walker, int index, params GameTarget[] targets) => game.Submit(new ActivateAbility(0, walker.InstanceId, index, targets));

        private static void Mill(TestGame game, int player, int count) => Effects(game).Mill(player, game.Player(player).Library.Take(count).Select(c => c.InstanceId).ToList());

        private static CardDefinition Doom => MockDecks.Card("Doom", "{B}", "Instant", "Destroy target permanent.");
        private static CardDefinition Healing => MockDecks.Card("Healing", "{W}", "Instant", "You gain 3 life.");
        private static CardDefinition Sword => MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equip {3}");

        // ---------------------------------------------------------------- What permanents are

        [Test]
        public void OmoMakesLandsAndCreaturesEverything()
        {
            var game = Start();
            var forest = game.Put(0, TestGame.Forest);
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, Real("Omo, Queen of Vesuva"), "CCG");
            var targets = 0;
            while (game.State.PendingChoice != null && targets++ < 6)
            {
                var index = game.Options.FindIndex(o => o.Contains("Forest") || o.Contains("Grizzly"));
                game.Choose(index < 0 ? 0 : index);
            }
            game.ResolveStack();
            Assert.That((forest.GetCounters("everything"), bear.GetCounters("everything")), Is.EqualTo((1, 1)));
            Assert.That(new[] { "Island", "Swamp", "Desert", "Urza's", "Gate" }.All(forest.Effective.HasType), Is.True);
            Assert.That(new[] { "Goblin", "Elf" }.All(bear.Effective.HasType), Is.True);
            Assert.That(bear.Effective.HasType("Desert") || forest.Effective.HasType("Goblin"), Is.False);
        }

        [Test]
        public void SoulstoneSanctuaryStaysACreature()
        {
            var game = Start();
            var sanctuary = game.Put(0, Real("Soulstone Sanctuary"));
            game.GiveMana(0, "CCCC");
            game.Use(0, sanctuary, "becomes a 3/3");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((sanctuary.IsCreature, sanctuary.Power, sanctuary.Effective.HasType("Land"), sanctuary.Effective.HasType("Goblin"), sanctuary.HasKeyword(Keyword.Vigilance)),
                Is.EqualTo((true, 3, true, true, true)));
        }

        [Test]
        public void SarkhanTurnsPlaneswalkersIntoDragons()
        {
            var game = Start();
            var sarkhan = game.Put(0, Real("Sarkhan the Masterless"));
            var other = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 3));
            Loyalty(game, sarkhan, 0);
            game.ResolveStack();
            Assert.That((sarkhan.Power, sarkhan.IsCreature, sarkhan.IsPlaneswalker, other.IsCreature, other.IsPlaneswalker), Is.EqualTo((4, true, false, true, false)), "it is no longer a planeswalker");
            Assert.That(other.HasKeyword(Keyword.Flying) && other.Effective.HasType("Dragon"), Is.True);
            Assert.That(sarkhan.Loyalty, Is.EqualTo(6));
            Effects(game).DealDamage(sarkhan.InstanceId, On(other), 1);
            Assert.That(other.Loyalty, Is.EqualTo(3), "damage does not remove loyalty from a creature that is no planeswalker");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((sarkhan.IsCreature, sarkhan.IsPlaneswalker), Is.EqualTo((false, true)));
            var theirs = game.Put(1, Creature("Raider", "{R}", 2, 3));
            game.Put(0, Creature("Wyrm", "{R}", 4, 4, "Dragon"));
            game.Attack((theirs, On(sarkhan)));
            game.ResolveStack();
            Assert.That(theirs.DamageMarked, Is.EqualTo(1));
        }

        [Test]
        public void OkoLeavesNothingOfAnArtifact()
        {
            var game = Start();
            var oko = game.Put(0, Real("Oko, Thief of Crowns"));
            var rock = game.Put(0, Rock);
            Loyalty(game, oko, 1, On(rock));
            game.ResolveStack();
            Assert.That((rock.IsCreature, rock.Power, rock.Effective.HasType("Elk"), rock.Effective.HasType("Artifact"), rock.Effective.ManaOptions.Any()), Is.EqualTo((true, 3, true, false, false)));
        }

        [Test]
        public void KothsMountainIsStillALand()
        {
            var game = Start();
            var koth = game.Put(0, Real("Koth of the Hammer"));
            var mountain = game.Put(0, MockDecks.BasicLand('R'));
            Loyalty(game, koth, 0, On(mountain));
            game.ResolveStack();
            Assert.That((mountain.IsCreature, mountain.Power, mountain.Effective.HasType("Land"), mountain.Effective.HasType("Mountain")), Is.EqualTo((true, 4, true, true)));
        }

        [Test]
        public void DuneChanterMakesDesertsOfAllYourLands()
        {
            var game = Start();
            var chanter = game.Put(0, Real("Dune Chanter"));
            var forest = game.Put(0, TestGame.Forest);
            var buried = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var theirs = game.Put(1, TestGame.Forest);
            Assert.That((forest.Effective.HasType("Desert"), buried.Effective.HasType("Desert"), theirs.Effective.HasType("Desert")), Is.EqualTo((true, true, false)));
            TakeMana(game, 0, forest, isLast: true);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            game.Use(0, chanter, "Mill two cards");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void CalixExilesUntilYourEnchantmentLeaves()
        {
            var game = Start();
            var calix = game.Put(0, Real("Calix, Destiny's Hand"));
            var glow = game.Put(0, Glow);
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            Loyalty(game, calix, 1, On(bear), On(glow));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Doom, "B", On(calix));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile), "it waits for the enchantment and not for Calix");
            game.Resolve(0, Doom, "B", On(glow));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- When you do

        [Test]
        public void GrishnakhBorrowsWhatHisArmyCanHandle()
        {
            var game = Start();
            var small = game.Put(1, Creature("Small", "{G}", 2, 2));
            var large = game.Put(1, Creature("Large", "{G}", 3, 3));
            small.IsTapped = true;
            game.Resolve(0, Real("Grishnákh, Brash Instigator"), "CCR");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).Power, Is.EqualTo(2));
            Assert.That((small.ControllerId, large.ControllerId, small.IsTapped, small.HasKeyword(Keyword.Haste)), Is.EqualTo((0, 1, false, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(small.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void ForayOfOrcsDealsThePowerOfTheArmy()
        {
            var game = Start();
            var army = game.Put(0, Creature("Host", "{B}", 1, 1, "Zombie Army"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 4, 4));
            game.Resolve(0, Real("Foray of Orcs"), "CCCR");
            Finish(game);
            Assert.That((army.Power, army.Effective.HasType("Orc"), bear.DamageMarked), Is.EqualTo((3, true, 3)));
        }

        [Test]
        public void CraigBooneAsksTheControllerOfTheTarget()
        {
            foreach (var takesIt in new[] { false, true })
            {
                var game = Start();
                var boone = game.Put(0, Real("Craig Boone, Novac Guard"));
                var second = game.Put(0, Creature("Second", "{G}", 1, 1));
                var bear = game.Put(1, Creature("Grizzly", "{G}", 4, 4));
                game.Attack((boone, At(2)), (second, At(2)));
                game.ResolveStack();
                Assert.That(boone.GetCounters("quest"), Is.EqualTo(2));
                game.Choose(ChoiceType.Target, "Grizzly");
                game.ResolveStack();
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
                game.Choose(takesIt ? 0 : 1);
                Assert.That((bear.DamageMarked, game.Player(1).Life, game.Player(0).Life), Is.EqualTo(takesIt ? (0, 38, 42) : (2, 40, 42)));
            }
        }

        [Test]
        public void SkyfisherSpiderTradesACreature()
        {
            var game = Start();
            var offering = game.Put(0, Creature("Offering", "{G}", 1, 1));
            var rock = game.Put(1, Rock);
            var spider = game.Resolve(0, Real("Skyfisher Spider"), "CCBG");
            game.ResolveStack("Sacrifice", "Rock");
            Assert.That((offering.Zone, rock.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            game.Resolve(0, Doom, "B", On(spider));
            Finish(game);
            Assert.That((game.Player(0).Life, spider.Zone), Is.EqualTo((42, ZoneType.Exile)), "the Spider counts itself");
        }

        // ---------------------------------------------------------------- Costs

        [Test]
        public void TrinispherePutsAFloorUnderEveryCost()
        {
            var game = Start();
            var sphere = game.Put(0, Real("Trinisphere"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1), ZoneType.Hand);
            var big = game.Put(0, Creature("Big", "{3}{G}", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "GC");
            Assert.That(FindError(game, 0, elf), Is.Not.Null);
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, elf), Is.Null);
            Assert.That(FindError(game, 0, big), Is.Not.Null, "it still costs four");
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, big), Is.Null);
            sphere.IsTapped = true;
            game.Submit(new CastSpell(0, elf.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3), "a tapped Trinisphere does nothing");
        }

        [Test]
        public void CarthMakesLoyaltyAbilitiesCheaper()
        {
            var game = Start();
            game.Put(0, Real("Carth the Lion"));
            var karn = game.Put(0, Real("Karn, Scion of Urza"));
            Loyalty(game, karn, 2);
            Assert.That(karn.Loyalty, Is.EqualTo(4), "[-2] costs [-1]");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void CarthLooksForAPlaneswalkerWhenOneDies()
        {
            var game = Start();
            game.Put(0, Real("Carth the Lion"));
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 3));
            var next = game.PutOnTop(0, Real("Karn, Scion of Urza"));
            game.Resolve(0, Doom, "B", On(walker));
            Finish(game);
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void AvatarOfWoeCountsAllGraveyards()
        {
            var game = Start();
            var avatar = game.Put(0, Real("Avatar of Woe"), ZoneType.Hand);
            for (var i = 0; i < 9; i++) game.Put(i % 4, Creature("Dead" + i, "{G}", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "BB");
            Assert.That(FindError(game, 0, avatar), Is.Not.Null);
            game.Put(2, Creature("Tenth", "{G}", 1, 1), ZoneType.Graveyard);
            Assert.That(FindError(game, 0, avatar), Is.Null);
        }

        [Test]
        public void WillFixesTheReductionWhenItResolves()
        {
            var game = Start();
            var will = game.Put(0, Real("Will, Scion of Peace"));
            game.Resolve(0, Healing, "W");
            game.Submit(new ActivateAbility(0, will.InstanceId, 0));
            game.ResolveStack();
            game.Resolve(0, Healing, "W");
            var white = game.Put(0, Creature("White", "{4}{W}", 4, 4), ZoneType.Hand);
            var red = game.Put(0, Creature("Red", "{1}{R}", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "W");
            Assert.That(FindError(game, 0, white), Is.Not.Null, "three less, and not six");
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, white), Is.Null);
            game.GiveMana(0, "R");
            Assert.That(FindError(game, 0, red), Is.Null, "two mana for two");
        }

        [Test]
        public void RowanCountsTheLifeYouLost()
        {
            var game = Start();
            var rowan = game.Put(0, Real("Rowan, Scion of War"));
            Effects(game).ChangeLife(0, -5);
            game.Submit(new ActivateAbility(0, rowan.InstanceId, 0));
            game.ResolveStack();
            var black = game.Put(0, Creature("Black", "{5}{B}", 5, 5), ZoneType.Hand);
            game.GiveMana(0, "B");
            Assert.That(FindError(game, 0, black), Is.Null);
        }

        [Test]
        public void HyldasCrownIsCheaperInYourTurn()
        {
            var game = Start();
            var crown = game.Put(0, Real("Hylda's Crown of Winter"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            game.Use(0, crown, "Tap target creature", On(bear));
            game.ResolveStack();
            Assert.That((bear.IsTapped, crown.IsTapped), Is.EqualTo((true, true)));
            game.GiveMana(0, "CCC");
            game.Use(0, crown, "Draw a card");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void YasharnForbidsPayingWithLifeAndPermanents()
        {
            var game = Start();
            game.Put(0, Real("Yasharn, Implacable Earth"));
            var altar = game.Put(1, MockDecks.Card("Altar", "{2}", "Artifact", "Sacrifice a creature: You gain 1 life.\nSacrifice a land: You gain 2 life.\nPay 1 life: You gain 3 life."));
            game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            game.Put(1, TestGame.Forest);
            game.Pass();
            Assert.That((CanUse(game, 1, altar, "gain 1"), CanUse(game, 1, altar, "gain 2"), CanUse(game, 1, altar, "gain 3")), Is.EqualTo((false, true, false)), "only lands may be sacrificed");
        }

        [Test]
        public void YasharnFindsAForestAndAPlains()
        {
            var game = Start();
            game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Resolve(0, Real("Yasharn, Implacable Earth"), "CCGW");
            Finish(game);
            Assert.That(game.Player(0).Hand.Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "Forest", "Plains" }));
        }

        [Test]
        public void ReidaneTaxesAndSlowsOpponents()
        {
            var game = Start();
            game.Put(0, RealTwoFacedCards.Real("Reidane, God of the Worthy"));
            var snow = MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", "");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var land = game.Put(1, snow, ZoneType.Hand);
            game.Submit(new PlayLand(1, land.InstanceId));
            Assert.That(land.IsTapped, Is.True);
            var spell = game.Put(1, MockDecks.Card("Large", "{3}{W}", "Sorcery", "You gain 3 life."), ZoneType.Hand);
            game.GiveMana(1, "CCCCW");
            Assert.That(FindError(game, 1, spell), Is.Not.Null);
            game.GiveMana(1, "C");
            Assert.That(FindError(game, 1, spell), Is.Null);
        }

        // ---------------------------------------------------------------- Graveyards, libraries and exile

        [Test]
        public void TheMasterRaisesOnlyWhatWasMilled()
        {
            var game = Start();
            var master = game.Put(0, Real("The Master, Transcendent"));
            var old = game.Put(1, Creature("Old", "{R}", 1, 1), ZoneType.Graveyard);
            var milled = game.PutOnTop(1, Creature("Milled", "{R}", 7, 7, "Elf"));
            Mill(game, 1, 1);
            var index = 0;
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, master.InstanceId, index, new[] { On(old) })), Is.Not.Null);
            game.Submit(new ActivateAbility(0, master.InstanceId, index, new[] { On(milled) }));
            game.ResolveStack();
            Assert.That((milled.ControllerId, milled.Power, milled.Toughness, milled.Effective.HasType("Mutant"), milled.Effective.HasType("Elf")), Is.EqualTo((0, 3, 3, true, false)));
            Assert.That(milled.Effective.Colors, Is.EqualTo(new[] { ManaType.G }));
        }

        [Test]
        public void KarnLetsAnOpponentChooseAndKeepsTheOther()
        {
            var game = Start();
            var karn = game.Put(0, Real("Karn, Scion of Urza"));
            var first = game.PutOnTop(0, Creature("First", "{G}", 1, 1));
            var second = game.PutOnTop(0, Creature("Second", "{G}", 1, 1));
            Loyalty(game, karn, 0);
            game.ResolveStack();
            while (game.State.PendingChoice.PlayerId == 0) game.Choose(0);
            game.Choose(ChoiceType.Card, "First");
            Assert.That((first.Zone, second.Zone, second.GetCounters("silver")), Is.EqualTo((ZoneType.Hand, ZoneType.Exile, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Loyalty(game, karn, 1);
            Finish(game);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void KarnsConstructCountsArtifacts()
        {
            var game = Start();
            var karn = game.Put(0, Real("Karn, Scion of Urza"));
            game.Put(0, Rock);
            Loyalty(game, karn, 2);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).Power, Is.EqualTo(2));
        }

        [Test]
        public void PressTheEnemyFreesASpellOfTheSameSize()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var small = game.Put(0, MockDecks.Card("Small", "{1}{W}", "Instant", "You gain 5 life."), ZoneType.Hand);
            game.Put(0, MockDecks.Card("Great", "{2}{W}", "Instant", "You gain 9 life."), ZoneType.Hand);
            game.Resolve(0, Real("Press the Enemy"), "CCUU", On(rock));
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Options.Any(o => o.Contains("Great")), Is.False);
            Finish(game);
            Assert.That((small.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 45)));
        }

        [Test]
        public void EmperorOfBonesRaisesWhatItExiled()
        {
            var game = Start();
            var emperor = game.Put(0, Real("Emperor of Bones"));
            var elf = game.Put(1, Creature("Elf", "{G}", 3, 3), ZoneType.Graveyard);
            while (game.State.Step != TurnStep.BeginningOfCombat || game.State.PendingChoice != null)
            {
                if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, "Elf"); else game.Pass();
            }
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "CB");
            game.Use(0, emperor, "Adapt");
            Finish(game);
            Assert.That((elf.Zone, elf.ControllerId, elf.GetCounters("finality"), elf.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 0, 1, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Exile), "sacrificed, and exiled by the finality counter");
        }

        [Test]
        public void BeholdTheSinisterSixNeedsDifferentNames()
        {
            var game = Start();
            var (first, twin, other) = (game.Put(0, Creature("Same", "{G}", 1, 1), ZoneType.Graveyard), game.Put(0, Creature("Same", "{G}", 1, 1), ZoneType.Graveyard), game.Put(0, Creature("Other", "{G}", 1, 1), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Behold the Sinister Six!"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCB");
            Assert.That(FindError(game, 0, spell, null, On(first), On(twin)), Is.Not.Null);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(first), On(other) }));
            game.ResolveStack();
            Assert.That((first.Zone, twin.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SanctumOfAllDoublesOtherShrines()
        {
            var game = Start();
            game.Put(0, Real("Sanctum of All"));
            for (var i = 0; i < 4; i++) game.Put(0, MockDecks.Card("Shrine" + i, "{W}", "Enchantment — Shrine", ""));
            var shrine = game.Put(0, MockDecks.Card("Fountain", "{W}", "Enchantment — Shrine", "Whenever you cast a creature spell, you gain 1 life."), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(shrine.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Creature("Elf", "{G}", 1, 1), "G");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void ZoyowasJusticeLetsTheOwnerDiscover()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var spell = game.Put(0, Real("Zoyowa's Justice"), ZoneType.Hand);
            var free = game.Put(1, MockDecks.Card("Token Rock", "{0}", "Artifact", ""));
            game.GiveMana(0, "CR");
            Assert.That(FindError(game, 0, spell, null, On(free)), Is.Not.Null, "mana value 1 or greater");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(rock) }));
            Finish(game);
            Assert.That(rock.Zone, Is.Not.EqualTo(ZoneType.Graveyard));
            Assert.That(rock.Zone == ZoneType.Battlefield || rock.Zone == ZoneType.Hand, Is.True, "it is the only nonland card in that library");
            Assert.That(rock.OwnerId, Is.EqualTo(1));
        }

        [Test]
        public void OblationShufflesAndDraws()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            game.Resolve(0, Real("Oblation"), "CCW", On(rock));
            Assert.That((rock.Zone == ZoneType.Library || rock.Zone == ZoneType.Hand, game.Player(1).Hand.Count), Is.EqualTo((true, 2)));
        }

        [Test]
        public void GrimoireOfTheDeadRaisesEverything()
        {
            var game = Start();
            var grimoire = game.Put(0, Real("Grimoire of the Dead"));
            var (mine, theirs) = (game.Put(0, Creature("Mine", "{G}", 1, 1), ZoneType.Graveyard), game.Put(2, Creature("Theirs", "{G}", 1, 1), ZoneType.Graveyard));
            var bolt = game.Put(2, Bolt, ZoneType.Graveyard);
            game.Put(0, Bolt, ZoneType.Hand);
            Add(game, grimoire, "study", 2);
            game.GiveMana(0, "C");
            game.Use(0, grimoire, "Put a study counter");
            Finish(game);
            Assert.That(grimoire.GetCounters("study"), Is.EqualTo(3));
            grimoire.IsTapped = false;
            game.Use(0, grimoire, "Put all creature cards");
            Finish(game);
            Assert.That((mine.ControllerId, mine.Zone, theirs.ControllerId, theirs.Zone, bolt.Zone, grimoire.Zone),
                Is.EqualTo((0, ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(theirs.Effective.HasType("Zombie") && theirs.Effective.HasType("Bear") && theirs.Effective.Colors.Contains(ManaType.B) && theirs.Effective.Colors.Contains(ManaType.G), Is.True);
        }

        [Test]
        public void RaulCastsWhatWasMilledOnce()
        {
            var game = Start();
            game.Put(0, Real("Raul, Trouble Shooter"));
            var old = game.Put(0, Creature("Old", "{0}", 1, 1), ZoneType.Graveyard);
            var first = game.PutOnTop(0, Creature("First", "{0}", 1, 1));
            var second = game.PutOnTop(0, Creature("Second", "{0}", 1, 1));
            Mill(game, 0, 2);
            Assert.That((CanPlay(game, 0, old), CanPlay(game, 0, first), CanPlay(game, 0, second)), Is.EqualTo((false, true, true)));
            game.Submit(new CastSpell(0, first.InstanceId));
            Finish(game);
            Assert.That((first.Zone, CanPlay(game, 0, second)), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void KaghaPlaysWhatCameFromTheLibrary()
        {
            var game = Start();
            var kagha = game.Put(0, Real("Kagha, Shadow Archdruid"));
            var elf = game.PutOnTop(0, Creature("Elf", "{0}", 1, 1));
            var bolt = game.PutOnTop(0, MockDecks.Card("Spark", "{0}", "Sorcery", "You gain 1 life."));
            game.Attack((kagha, At(1)));
            game.ResolveStack();
            Assert.That((kagha.HasKeyword(Keyword.Deathtouch), elf.Zone, bolt.Zone), Is.EqualTo((true, ZoneType.Graveyard, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((CanPlay(game, 0, elf), CanPlay(game, 0, bolt)), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(game, 0, elf), Is.False);
        }

        [Test]
        public void BanonCastsWhatDidNotDie()
        {
            var game = Start();
            game.Put(0, Real("Banon, the Returners' Leader"));
            var died = game.Put(0, Creature("Died", "{0}", 1, 1));
            var milled = game.PutOnTop(0, Creature("Milled", "{0}", 1, 1));
            game.Resolve(0, Doom, "B", On(died));
            Mill(game, 0, 1);
            Assert.That((CanPlay(game, 0, died), CanPlay(game, 0, milled)), Is.EqualTo((false, true)));
        }

        [Test]
        public void IrohGivesFlashbackInYourTurn()
        {
            var game = Start();
            game.Put(0, Real("Iroh, Grand Lotus"));
            var bolt = game.Put(0, MockDecks.Card("Storm", "{2}{R}", "Instant", "You gain 2 life."), ZoneType.Graveyard);
            var lesson = game.Put(0, MockDecks.Card("Tale", "{4}{U}", "Instant — Lesson", "You gain 4 life."), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 0, lesson)), Is.EqualTo((false, true)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == lesson.InstanceId));
            Finish(game);
            Assert.That((lesson.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 44)));
            game.GiveMana(0, "CCR");
            Assert.That(CanPlay(game, 0, bolt), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            game.Pass();
            game.Pass();
            game.GiveMana(0, "CCR");
            Assert.That(CanPlay(game, 0, bolt), Is.False);
        }

        [Test]
        public void ThadaAdelBorrowsAnArtifactForTheTurn()
        {
            var game = Start();
            var thada = game.Put(0, Real("Thada Adel, Acquisitor"));
            var rock = game.PutOnTop(1, Rock);
            game.Fight(thada, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game);
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CC");
            Assert.That(CanPlay(game, 0, rock), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 0, rock) || CanPlay(game, 1, rock), Is.False);
        }

        [Test]
        public void LoyalInventorNeedsAnAssassinForTheHand()
        {
            foreach (var hasAssassin in new[] { false, true })
            {
                var game = Start();
                if (hasAssassin) game.Put(0, Creature("Blade", "{B}", 1, 1, "Assassin"));
                var rock = game.PutOnTop(0, Rock);
                game.Resolve(0, Real("Loyal Inventor"), "CCU");
                Finish(game);
                Assert.That(hasAssassin ? rock.Zone == ZoneType.Hand : game.Player(0).Library[0] == rock, Is.True);
            }
        }

        [Test]
        public void OreskosExplorerCountsPlayersWithMoreLands()
        {
            var game = Start();
            game.Put(1, TestGame.Forest);
            game.Put(2, TestGame.Forest);
            for (var i = 0; i < 3; i++) game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Resolve(0, Real("Oreskos Explorer"), "CW");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void PrismaticUndercurrentsCountsColors()
        {
            var game = Start();
            game.Put(0, Creature("Elf", "{G}{W}", 1, 1));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Resolve(0, Real("Prismatic Undercurrents"), "CCCG");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
            foreach (var land in game.Player(0).Hand.ToList()) game.Submit(new PlayLand(0, land.InstanceId));
        }
    }
}

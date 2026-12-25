using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Abilities that neither "watch" nor "watch more" in DotNet/Commander.Tools sets off, because they need something special
    /// to happen. The cards have their official text, and what is expected follows that text.
    /// </summary>
    public sealed class RareTriggerTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Murder => MockDecks.Card("Murder", "{1}{B}{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Shock => MockDecks.Card("Shock", "{R}", "Instant", "Shock deals 2 damage to any target.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        private static CardInstance CastFor(TestGame game, string name, string option, string mana)
        {
            var card = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, option: option));
            game.ResolveStack();
            return card;
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void ForbiddenOrchardGivesAnOpponentASpirit()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Forbidden Orchard"));
            game.Submit(new TapForMana(0, land.InstanceId));
            game.ResolveStack();
            game.ResolveStack("P2");
            Assert.That(game.Named(2, "Spirit"), Has.Count.EqualTo(1));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void ManabarbsHurtsWhoeverTapsALand()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Manabarbs"));
            game.Submit(new TapForMana(1, game.Put(1, TestGame.Forest).InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void VorinclexKeepsTheLandsOfOpponentsTapped()
        {
            var game = new TestGame(2).Main(0);
            game.Put(0, Real("Vorinclex, Voice of Hunger"));
            var mine = game.Put(0, TestGame.Forest);
            game.Submit(new TapForMana(0, mine.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.Main(1);
            var theirs = game.Put(1, TestGame.Forest);
            var other = game.Put(1, TestGame.Forest);
            game.Submit(new TapForMana(1, theirs.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(1));
            game.Main(0);
            other.IsTapped = true;
            game.Main(1);
            Assert.That((theirs.IsTapped, other.IsTapped), Is.EqualTo((true, false)));
            game.Main(0).Main(1);
            Assert.That(theirs.IsTapped, Is.False);
        }

        [Test]
        public void TreasureNabberKeepsTheArtifactUntilTheEndOfYourNextTurn()
        {
            var game = new TestGame(2).Main(1);
            game.Put(0, Real("Treasure Nabber"));
            var rock = game.Put(1, MockDecks.Card("Rock", "{2}", "Artifact", "{T}: Add {C}."));
            game.Submit(new TapForMana(1, rock.InstanceId));
            game.ResolveStack();
            Assert.That(rock.ControllerId, Is.Zero);
            game.Main(0);
            Assert.That(rock.ControllerId, Is.Zero);
            game.Main(1);
            Assert.That(rock.ControllerId, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Other ways to cast

        [Test]
        public void OffspringMakesASmallCopy()
        {
            var game = new TestGame().Main();
            CastFor(game, "Coruscation Mage", "Offspring", "RCCC");
            var mages = game.Named(0, "Coruscation Mage");
            Assert.That(mages.Select(m => (m.IsToken, m.Power, m.Toughness)), Is.EquivalentTo(new[] { (false, 2, 2), (true, 1, 1) }));
            game.Cast(0, Shock, "R", At(1));
            game.ResolveStack();
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
        }

        [Test]
        public void DashReturnsTheCreatureToTheHand()
        {
            var game = new TestGame().Main();
            var ragavan = CastFor(game, "Ragavan, Nimble Pilferer", "Dash", "RC");
            Assert.That(ragavan.Effective.HasKeyword("Haste"), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(ragavan.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void BlitzDrawsACardWhenTheCreatureIsSacrificed()
        {
            var game = new TestGame().Main();
            var jaxis = CastFor(game, "Jaxis, the Troublemaker", "Blitz", "RC");
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(jaxis.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1).Or.EqualTo(7));
        }

        [Test]
        public void WarpExilesTheCreatureAndItCanBeCastLater()
        {
            var game = new TestGame().Main();
            var haliya = CastFor(game, "Haliya, Guided by Light", "Warp", "W");
            Assert.That(haliya.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(haliya.Zone, Is.EqualTo(ZoneType.Exile));
            game.Main(0);
            game.GiveMana(0, "WCC");
            game.Submit(new CastSpell(0, haliya.InstanceId, option: CastSpell.Normally));
            game.ResolveStack();
            Assert.That(haliya.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(haliya.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase("Kicker", "CCCCCC", 3)]
        [TestCase(CastSpell.Normally, "CCC", 1)]
        public void SkyclaveRelicCopiesItselfWhenKicked(string option, string mana, int relics)
        {
            var game = new TestGame().Main();
            CastFor(game, "Skyclave Relic", option, mana);
            var all = game.Named(0, "Skyclave Relic");
            Assert.That(all, Has.Count.EqualTo(relics));
            Assert.That(all.Count(r => r.IsTapped), Is.EqualTo(relics - 1));
        }

        [TestCase(2, 0)]
        [TestCase(3, 1)]
        public void DwarvenMineMakesADwarfOnlyWhenItEntersUntapped(int mountains, int dwarves)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < mountains; i++) game.Put(0, MockDecks.BasicLand('R'));
            var mine = game.Put(0, Real("Dwarven Mine"), ZoneType.Hand);
            game.Submit(new PlayLand(0, mine.InstanceId));
            game.ResolveStack();
            Assert.That(mine.IsTapped, Is.EqualTo(dwarves == 0));
            Assert.That(game.Named(0, "Dwarf"), Has.Count.EqualTo(dwarves));
        }

        // ---------------------------------------------------------------- Whose turn it is

        [Test]
        public void WavebreakHippocampDrawsOnceInEachTurnOfAnOpponent()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Wavebreak Hippocamp"));
            var cards = game.Player(0).Hand.Count;
            game.Cast(0, Shock, "R", At(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            foreach (var turn in new[] { 1, 2 })
            {
                game.AdvanceTo(TurnStep.Upkeep, turn);
                cards = game.Player(0).Hand.Count;
                while (game.State.DecisionPlayerId != 0) game.Pass();
                game.Cast(0, Shock, "R", At(1));
                game.ResolveStack();
                if (game.State.Step == TurnStep.Upkeep) while (game.State.DecisionPlayerId != 0) game.Pass();
                game.Cast(0, Shock, "R", At(1));
                game.ResolveStack();
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            }
        }

        [Test]
        public void ValgavothGrowsOncePerTurnOfTheOpponentWhoLosesLife()
        {
            var game = new TestGame(3).Main();
            var valgavoth = game.Put(0, Real("Valgavoth, Harrower of Souls"));
            game.Resolve(0, Shock, "R", At(1));
            game.ResolveStack();
            Assert.That(valgavoth.Power, Is.EqualTo(4));
            game.Main(1);
            game.Resolve(1, Shock, "R", At(2));
            game.ResolveStack();
            Assert.That(valgavoth.Power, Is.EqualTo(4));
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(1, Shock, "R", At(1));
                game.ResolveStack();
            }
            Assert.That(valgavoth.Power, Is.EqualTo(5));
        }

        [Test]
        public void AngelicAccordLooksAtTheWholeTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Angelic Accord"));
            var gain = MockDecks.Card("Gain", "{W}", "Sorcery", "You gain 2 life.");
            game.Resolve(0, gain, "W");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Named(0, "Angel"), Is.Empty);
            game.Main(0);
            game.Resolve(0, gain, "W");
            game.Resolve(0, gain, "W");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Named(0, "Angel"), Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- What dies or leaves

        [Test]
        public void RatadrabikBringsALegendBackAsAZombie()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ratadrabik of Urborg"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{4}{W}", "Legendary Creature — Human", "Trample", 6, 6));
            game.Resolve(0, Murder, "BBC", On(hero));
            game.ResolveStack();
            var copy = game.Named(0, "Hero").Single();
            Assert.That((copy.IsToken, copy.Power, copy.Toughness), Is.EqualTo((true, 2, 2)));
            Assert.That(copy.Effective.HasType("Legendary"), Is.False);
            Assert.That(copy.Effective.HasType("Human") && copy.Effective.HasType("Zombie"), Is.True);
            Assert.That(copy.Effective.HasKeyword("Trample") && copy.Effective.HasKeyword("Vigilance"), Is.True);
        }

        [Test]
        public void ForsakenMinerReturnsAfterACrime()
        {
            var game = new TestGame().Main();
            var miner = game.Put(0, Real("Forsaken Miner"), ZoneType.Graveyard);
            game.GiveMana(0, "B");
            game.Cast(0, Shock, "R", At(1));
            game.ResolveStack("Pay");
            Assert.That(miner.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(0, ZoneType.Battlefield)]
        [TestCase(1, ZoneType.Graveyard)]
        public void NetherTraitorOnlyReturnsForYourGraveyard(int owner, ZoneType expected)
        {
            var game = new TestGame().Main();
            var traitor = game.Put(0, Real("Nether Traitor"), ZoneType.Graveyard);
            var bear = game.Put(owner, TestGame.Bear);
            game.GiveMana(0, "B");
            game.Cast(0, Murder, "BBC", On(bear));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Pay");
            Assert.That(traitor.Zone, Is.EqualTo(expected));
        }

        [Test]
        public void OutpostSiegeWithDragonsCountsCreaturesThatLeave()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Outpost Siege"), "RCCC");
            game.ResolveStack("Dragons");
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Murder, "BBC", On(bear));
            game.ResolveStack("P2");
            Assert.That(game.Player(2).Life, Is.EqualTo(39));
            game.Main(1).Main(0);
            Assert.That(game.Player(0).Exile, Is.Empty);
        }

        // ---------------------------------------------------------------- Combat

        [Test]
        public void NehebHurtsWhoeverBlocksHim()
        {
            var game = new TestGame().Main();
            var neheb = game.Put(0, Real("Neheb, the Eternal"));
            var bear = game.Put(1, TestGame.Bear);
            game.Fight(neheb, At(1), bear);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void GrazilaxxTakesABlockedCreatureBack()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Grazilaxx, Illithid Scholar"));
            var attacker = game.Put(0, TestGame.Bear);
            game.Fight(attacker, At(1), game.Put(1, TestGame.Bear));
            game.ResolveStack("Yes");
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ScourgeOfTheThroneAttacksTwice()
        {
            var game = new TestGame().Main();
            game.Player(1).Life = 60;
            var scourge = game.Put(0, Real("Scourge of the Throne"));
            game.Attack((scourge, At(1)));
            game.ResolveStack("Dethrone");
            Assert.That(scourge.Power, Is.EqualTo(6));
            Assert.That(scourge.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(54));
            game.Attack((scourge, At(1)));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(47));
        }

        [Test]
        public void MarduDoublesWhatAnAttackSetsOff()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Windcrag Siege"), "RWC");
            game.ResolveStack("Mardu");
            var raider = game.Put(0, MockDecks.Card("Raider", "{R}", "Creature — Orc", "Whenever this creature attacks, you gain 1 life.", 1, 1));
            game.Fight(raider, At(1));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Raider");
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void JeskaiMakesAGoblinWithHaste()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Windcrag Siege"), "RWC");
            game.ResolveStack("Jeskai");
            game.Main(1).Main(0);
            var goblin = game.Named(0, "Goblin").Single();
            Assert.That(goblin.Effective.HasKeyword("Haste") && goblin.Effective.HasKeyword("Lifelink"), Is.True);
            game.Main(1);
            Assert.That(goblin.Effective.HasKeyword("Haste"), Is.False);
        }

        // ---------------------------------------------------------------- Spells and abilities

        [Test]
        public void AFlyerThatFightsWithFrontierSiege()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Frontier Siege"), "GCCC");
            game.ResolveStack("Dragons");
            var bear = game.Put(1, TestGame.Bear);
            var bird = game.Cast(0, MockDecks.Creature("Bird", "{2}{W}", "Bird", 3, 4, "Flying"), "WCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.ResolveStack(game.State.PendingChoice.Type == ChoiceType.YesOrNo ? "Yes" : "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bird.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void IllusionistsBracersCopyAnAbility()
        {
            var game = new TestGame().Main();
            var bracers = game.Put(0, Real("Illusionist's Bracers"));
            var monk = game.Put(0, MockDecks.Card("Monk", "{W}", "Creature — Monk", "{0}: You gain 1 life.", 1, 1));
            game.GiveMana(0, "CCC");
            game.Use(0, bracers, "Equip", On(monk));
            game.ResolveStack();
            game.Use(0, monk, "gain 1 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void LeafCrownedVisionaryAsksForEveryElf()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Leaf-Crowned Visionary"));
            var cards = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            game.Cast(0, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1), "G");
            game.ResolveStack("Pay");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            Assert.That(game.Named(0, "Elf").Single().Power, Is.EqualTo(2));
        }

        [Test]
        public void PearlEarOnlyDrawsForAModifiedPermanent()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Pearl-Ear, Imperial Advisor"));
            var bear = game.Put(0, TestGame.Bear);
            var cloak = MockDecks.Card("Cloak", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
            var cards = game.Player(0).Hand.Count;
            game.Cast(0, cloak, "W", On(bear));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            game.Cast(0, cloak, "W", On(bear));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void ThunderbreakRegentPunishesWhoeverTargetsADragon()
        {
            var game = new TestGame().Main(1);
            var regent = game.Put(0, Real("Thunderbreak Regent"));
            game.Cast(1, Shock, "R", On(regent));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.Cast(1, Shock, "R", At(0));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void CaretakersTalentCopiesATokenAtLevelTwo()
        {
            var game = new TestGame().Main();
            var talent = game.Put(0, Real("Caretaker's Talent"));
            game.Resolve(0, MockDecks.Card("Make", "{R}", "Sorcery", "Create a 1/1 red Goblin creature token."), "R");
            game.ResolveStack();
            game.GiveMana(0, "W");
            game.Use(0, talent, "Level 2");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Goblin");
            Assert.That(game.Named(0, "Goblin"), Has.Count.EqualTo(2));
            game.GiveMana(0, "WCCC");
            game.Use(0, talent, "Level 3");
            game.ResolveStack();
            Assert.That(game.Named(0, "Goblin").Select(g => g.Power), Is.All.EqualTo(3));
        }

        // ---------------------------------------------------------------- Spacecraft and speed

        [Test]
        public void ASpacecraftGetsItsAbilitiesWithItsCharge()
        {
            var game = new TestGame().Main();
            var craft = game.Put(0, Real("Uthros Research Craft"));
            var rock = MockDecks.Card("Rock", "{1}", "Artifact");
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, rock, "C");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
            craft.AddCounters("charge", 3);
            game.Cast(0, rock, "C");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            Assert.That(craft.GetCounters("charge"), Is.EqualTo(4));
            Assert.That(craft.IsCreature, Is.False);
            craft.AddCounters("charge", 8);
            game.PassAround();
            Assert.That(craft.IsCreature && craft.Effective.HasKeyword("Flying"), Is.True);
            Assert.That(craft.Power, Is.EqualTo(3));
        }

        [TestCase(7, 40)]
        [TestCase(8, 38)]
        public void HearthhullOnlyBurnsWhenItIsCharged(int charge, int life)
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("Hearthhull, the Worldseed"));
            ship.AddCounters("charge", charge);
            game.Put(0, TestGame.Forest);
            game.Cast(0, MockDecks.Card("Dig", "{R}", "Sorcery", "Sacrifice a land."), "R");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Forest");
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [TestCase(3, 1)]
        [TestCase(4, 2)]
        public void MendicantCoreCopiesArtifactsAtMaxSpeed(int speed, int rocks)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mendicant Core, Guidelight"));
            game.Player(0).Speed = speed;
            game.GiveMana(0, "C");
            game.Cast(0, MockDecks.Card("Rock", "{1}", "Artifact"), "C");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Pay");
            Assert.That(game.Named(0, "Rock"), Has.Count.EqualTo(rocks));
        }

        // ---------------------------------------------------------------- Others

        [Test]
        public void DuskLegionDuelistDrawsOncePerTurn()
        {
            var game = new TestGame().Main();
            var duelist = game.Put(0, Real("Dusk Legion Duelist"));
            var cards = game.Player(0).Hand.Count;
            var grow = MockDecks.Card("Grow", "{G}", "Instant", "Put two +1/+1 counters on target creature.");
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, grow, "G", On(duelist));
                game.ResolveStack();
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [TestCase(2, 0)]
        [TestCase(3, 3)]
        public void AgentOfTreacheryCountsWhatYouDoNotOwn(int taken, int drawn)
        {
            var game = new TestGame().Main();
            var agent = game.Put(0, Real("Agent of Treachery"));
            for (var i = 0; i < taken; i++)
            {
                var bear = game.Put(1, TestGame.Bear);
                game.Cast(0, MockDecks.Card("Take", "{U}", "Sorcery", "Gain control of target creature."), "U", On(bear));
                game.ResolveStack();
            }
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(drawn));
        }

        [Test]
        public void ProsperOnlyCountsCardsFromExile()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Prosper, Tome-Bound"));
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            var forest = game.Player(0).Exile.Single();
            game.Main(1).Main(0);
            Assert.That(game.Named(0, "Treasure"), Is.Empty);
            game.Submit(new PlayLand(0, forest.InstanceId));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(1));
        }

        [Test]
        public void BrunaReturnsAnAngelWhenSheIsCast()
        {
            var game = new TestGame().Main();
            var angel = game.Put(0, MockDecks.Creature("Seraph", "{4}{W}", "Angel", 4, 4), ZoneType.Graveyard);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Cast(0, Real("Bruna, the Fading Light"), "WWCCCCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.ResolveStack(game.State.PendingChoice.Type == ChoiceType.YesOrNo ? "Yes" : "Seraph");
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void UlamogShufflesTheGraveyardAwayEvenFromTheHand()
        {
            var game = new TestGame().Main();
            var ulamog = game.Put(0, Real("Ulamog, the Infinite Gyre"), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            foreach (var card in game.Player(0).Hand.Where(c => c != ulamog).ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.Cast(0, MockDecks.Card("Drop", "{B}", "Sorcery", "Discard a card."), "B");
            game.ResolveStack();
            Assert.That((ulamog.Zone, bear.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Library)));
        }

        [Test]
        public void MithrilCoatPutsItselfOnALegend()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, MockDecks.Card("Hero", "{4}{W}", "Legendary Creature — Human", "", 2, 2));
            game.Put(0, TestGame.Bear);
            var coat = game.Cast(0, Real("Mithril Coat"), "CCC");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Hero");
            Assert.That(coat.AttachedToId, Is.EqualTo(hero.InstanceId));
            Assert.That(hero.Effective.HasKeyword("Indestructible"), Is.True);
        }

        [Test]
        public void AnEquipmentThatBecomesALandComesOff()
        {
            var game = new TestGame(2).Main();
            var dagger = game.Put(0, TestCards.TwoFaced("transform", MockDecks.Card("Dowsing Dagger", "{2}", "Artifact — Equipment",
                "When this Equipment enters, target opponent creates two 0/2 green Plant creature tokens with defender.\nEquipped creature gets +2/+1.\n" +
                "Whenever equipped creature deals combat damage to a player, you may transform this Equipment.\nEquip {2}"),
                MockDecks.Card("Lost Vale", "", "Land", "{T}: Add three mana of any one color.")));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CC");
            game.Use(0, dagger, "Equip", On(bear));
            game.ResolveStack();
            game.Fight(bear, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            game.ResolveStack("Yes");
            Assert.That(dagger.Name, Is.EqualTo("Lost Vale"));
            Assert.That(dagger.AttachedToId, Is.Null);
        }
    }
}

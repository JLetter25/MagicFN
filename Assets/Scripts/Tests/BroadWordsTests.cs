using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Sentences that say something about many cards at once: abilities for cards in a hand or a graveyard, keywords for all spells of a
    /// player, rules about lands, draws, life and damage, and spells that may be cast at instant speed. With the official text of real cards.
    /// </summary>
    public sealed class BroadWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Heal => MockDecks.Card("Heal", "{W}", "Instant", "Target player gains 3 life.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Shatter => MockDecks.Card("Shatter", "{R}", "Instant", "Destroy target nonland permanent.");
        private static CardDefinition Blade => MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+0.\nEquip {1}");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static IGameEffects Effects(TestGame game) => game.Engine;

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();
        private static void Destroy(TestGame game, CardInstance card) => game.Resolve(0, Shatter, "R", TestGame.On(card));
        private static int[] Lives(TestGame game) => game.State.Players.Select(p => p.Life).ToArray();

        private static bool CanCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        private static bool CanPlayLand(TestGame game, int player) => game.CountActions<PlayLand>(player) > 0;

        // ---------------------------------------------------------------- Abilities for cards that are not on the battlefield

        [Test]
        public void TectonicReformationGivesLandsInTheHandCycling()
        {
            var game = Start();
            var reformation = game.Put(0, Real("Tectonic Reformation"));
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            Assert.That(bear.Effective.Activated, Is.Empty);
            game.GiveMana(0, "R");
            game.Use(0, land, "ycling");
            game.ResolveStack();
            Assert.That((land.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 2)));
            var second = game.Put(0, TestGame.Forest, ZoneType.Hand);
            Destroy(game, reformation);
            Assert.That(second.Effective.Activated, Is.Empty, "only while the enchantment is there");
        }

        [Test]
        public void RhetTombMysticGivesOnlyCreatureCardsOfItsPlayerCycling()
        {
            var game = Start();
            game.Put(0, Real("Rhet-Tomb Mystic"));
            var (bear, theirs, land) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(1, TestGame.Bear, ZoneType.Hand), game.Put(0, TestGame.Forest, ZoneType.Hand));
            Assert.That((theirs.Effective.Activated.Count, land.Effective.Activated.Count), Is.EqualTo((0, 0)));
            game.GiveMana(0, "UU");
            game.Use(0, bear, "ycling");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void FluctuatorMakesCyclingCheaper()
        {
            var game = Start();
            game.Put(0, Real("Fluctuator"));
            var card = game.Put(0, Real("Tectonic Reformation"), ZoneType.Hand);
            game.Use(0, card, "ycling");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard), "{2} less is nothing");
        }

        [Test]
        public void MishraGivesArtifactsInTheGraveyardUnearth()
        {
            var game = Start();
            game.Put(0, Real("Mishra, Tamer of Mak Fawa"));
            var rock = game.Put(0, Rock, ZoneType.Graveyard);
            game.GiveMana(0, "CBR");
            game.Use(0, rock, "nearth");
            game.ResolveStack();
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void MishraGivesEverythingWard()
        {
            var game = Start();
            var mishra = game.Put(0, Real("Mishra, Tamer of Mak Fawa"));
            var fodder = game.Put(1, TestGame.Bear);
            game.Pass();
            game.Cast(1, Kill, "B", TestGame.On(mishra));
            game.ResolveStack("Sacrifice");
            Assert.That(Zones(mishra, fodder), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
        }

        [Test]
        public void NecrobloomGivesLandsInTheGraveyardDredge()
        {
            var game = Start();
            game.Put(0, Real("The Necrobloom"));
            var land = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.Cast(0, MockDecks.Card("Look", "{U}", "Sorcery", "Draw a card."), "U");
            game.ResolveStack("Forest");
            Assert.That((land.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Hand, 3)), "two milled cards and the spell");
        }

        [Test]
        public void LoreholdGivesInstantsMiracle()
        {
            var game = Start();
            game.Put(0, Real("Lorehold, the Historian"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var bolt = game.PutOnTop(0, Bolt);
            game.GiveMana(0, "CC");
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));
            game.Say("Reveal it");
            game.GiveMana(0, "CC");
            game.ResolveStack("Cast");
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        // ---------------------------------------------------------------- Keywords for spells

        [Test]
        public void ThrummingStoneLetsSpellsRipple()
        {
            var game = Start();
            game.Put(0, Real("Thrumming Stone"));
            game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, Rock);
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, TestGame.Bear, "GG");
            game.ResolveStack("Reveal", "Cast Bear", "Cast Bear", "Rock", "Don't", "Don't");
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(3));
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 2).Any(c => c.Name == "Rock"), Is.True, "the rest is at the bottom");
        }

        [Test]
        public void SilverquillGivesInstantsCasualty()
        {
            var game = Start();
            game.Put(0, Real("Silverquill, the Disputant"));
            var bear = game.Put(0, TestGame.Bear);
            var bolt = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.Say("Casualty", "Bear");
            game.ResolveStack("P2");
            Assert.That((bear.Zone, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 37, 37)));
        }

        [Test]
        public void SilverquillLecturerDemonstratesCreatureSpells()
        {
            var game = Start();
            game.Put(0, Real("Silverquill Lecturer"));
            game.Cast(0, TestGame.Bear, "GG");
            game.ResolveStack("Yes", "P2");
            Assert.That((game.Named(0, "Bear").Count, game.Named(2, "Bear").Count), Is.EqualTo((2, 1)));
            Assert.That(game.Named(0, "Bear").Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void RadiantScrollwielderGivesSpellsLifelink()
        {
            var game = Start();
            game.Put(0, Real("Radiant Scrollwielder"));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(Lives(game).Take(2), Is.EqualTo(new[] { 43, 37 }));
        }

        [Test]
        public void MoleculeManIsOnlyForNonlandCards()
        {
            var game = Start();
            game.Put(0, Real("Molecule Man"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var ring = game.PutOnTop(0, Rock);
            game.AdvanceTo(TurnStep.Draw, 0);
            game.ResolveStack("Reveal it", "Cast");
            game.ResolveStack();
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Battlefield), "for {0}");
        }

        // ---------------------------------------------------------------- As though it had flash

        [Test]
        public void TimelyWardIsAnInstantOnlyForACommander()
        {
            var game = Start();
            var (bear, boss) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Boss", "{G}", 2, 2), isCommander: true));
            game.Pass();
            var ward = game.Put(1, Real("Timely Ward"), ZoneType.Hand);
            game.GiveMana(1, "WWW");
            var options = LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Where(a => a.CardId == ward.InstanceId).ToList();
            Assert.That(options, Is.Not.Empty);
            game.AssertRejected(new CastSpell(1, ward.InstanceId, targets: new[] { TestGame.On(bear) }, option: options[0].Option), "");
            game.Submit(new CastSpell(1, ward.InstanceId, targets: new[] { TestGame.On(boss) }, option: options[0].Option));
            game.ResolveStack();
            Assert.That((ward.Zone, boss.HasKeyword("Indestructible")), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void SilverScrutinyIsAnInstantForThreeOrLess()
        {
            var game = Start();
            game.Pass();
            var card = game.Put(1, Real("Silver Scrutiny"), ZoneType.Hand);
            game.GiveMana(1, "UUUUUU");
            var option = LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(a => a.CardId == card.InstanceId).Option;
            game.AssertRejected(new CastSpell(1, card.InstanceId, x: 4, option: option), "");
            game.Submit(new CastSpell(1, card.InstanceId, x: 3, option: option));
            game.ResolveStack();
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(3));
        }

        [Test]
        public void QuickenIsForTheNextSorceryOnly()
        {
            var game = Start();
            game.Pass();
            var (first, second) = (game.Put(1, TestCards.Sorcery("You gain 2 life."), ZoneType.Hand), game.Put(1, TestCards.Sorcery("You gain 4 life."), ZoneType.Hand));
            game.GiveMana(1, "GG");
            Assert.That(CanCast(game, 1, first), Is.False);
            game.Cast(1, Real("Quicken"), "U");
            game.ResolveStack();
            while (game.State.DecisionPlayerId != 1) game.Pass();
            Assert.That(CanCast(game, 1, first), Is.True);
            game.Submit(new CastSpell(1, first.InstanceId));
            Assert.That(CanCast(game, 1, second), Is.False);
        }

        [Test]
        public void FinalWordPhantomWorksInTheEndStepsOfOpponents()
        {
            var game = Start();
            game.Put(1, Real("Final-Word Phantom"));
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(1, "GG");
            Assert.That(CanCast(game, 1, bear), Is.False);
            game.AdvanceTo(TurnStep.EndStep, 0);
            while (game.State.DecisionPlayerId != 1) game.Pass();
            game.GiveMana(1, "GG");
            Assert.That(CanCast(game, 1, bear), Is.True);
        }

        // ---------------------------------------------------------------- What a spell costs

        [Test]
        public void IceOutCostsLessWhenItIsBargained()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            var bolt = game.Cast(0, Bolt, "R", At(1));
            var ice = game.Put(0, Real("Ice Out"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.AssertRejected(new CastSpell(0, ice.InstanceId, targets: new[] { TestGame.On(bolt) }, option: CastSpell.Normally), "");
            game.Submit(new CastSpell(0, ice.InstanceId, targets: new[] { TestGame.On(bolt) }));
            if (game.State.PendingChoice != null) game.Say("Rock");
            game.ResolveStack();
            Assert.That(Zones(rock, bolt), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void ErtaisScornNeedsTwoSpellsOfOneOpponent()
        {
            var game = Start();
            var scorn = game.Put(0, Real("Ertai's Scorn"), ZoneType.Hand);
            game.Pass();
            var first = game.Cast(1, Bolt, "R", At(2));
            game.ResolveStack();
            game.Pass();
            game.Cast(1, Bolt, "R", At(2));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "UU");
            Assert.That(CanCast(game, 0, scorn), Is.True);
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GeyserDrakeHelpsOnlyInTheTurnsOfOthers()
        {
            var game = Start();
            game.Put(0, Real("Geyser Drake"));
            var trick = game.Put(0, TestCards.Instant("You gain 2 life.", "{1}{G}"), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(CanCast(game, 0, trick), Is.False);
            game.Main(1);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "G");
            Assert.That(CanCast(game, 0, trick), Is.True);
        }

        [Test]
        public void SilverFurMasterMakesNinjutsuCheaper()
        {
            var game = Start();
            game.Put(0, Real("Silver-Fur Master"));
            var other = game.Put(0, Creature("Sneak", "{B}", 1, 1, "Rogue"));
            var ninja = game.Put(0, Real("Silver-Fur Master"), ZoneType.Hand);
            Assert.That(other.Power, Is.EqualTo(2));
            game.Fight(other, At(1));
            game.GiveMana(0, "U");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == ninja.InstanceId), Is.False, "{U}{B} has no generic mana to save");
        }

        [Test]
        public void AncientImperiosaurGrowsWithTheCreaturesThatConvokedIt()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear);
            var dinosaur = game.Put(0, Real("Ancient Imperiosaur"), ZoneType.Hand);
            game.GiveMana(0, "GGGGG");
            game.Submit(new CastSpell(0, dinosaur.InstanceId));
            game.Say("Tap Bear", "Tap Bear");
            game.ResolveStack();
            Assert.That((dinosaur.Power, dinosaur.Toughness), Is.EqualTo((10, 10)));
        }

        [Test]
        public void IrencragFeatAllowsOneMoreSpell()
        {
            var game = Start();
            game.Resolve(0, Real("Irencrag Feat"), "RRRR");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(7));
            var (first, second) = (game.Put(0, Rock, ZoneType.Hand), game.Put(0, Rock, ZoneType.Hand));
            game.Submit(new CastSpell(0, first.InstanceId));
            game.ResolveStack();
            Assert.That(CanCast(game, 0, second), Is.False);
        }

        // ---------------------------------------------------------------- Rules for lands, draws, life and damage

        [Test]
        public void AggressiveMiningStopsLandsAndTurnsThemIntoCards()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            Assert.That(CanPlayLand(game, 0), Is.True);
            var mining = game.Put(0, Real("Aggressive Mining"));
            Assert.That(CanPlayLand(game, 0), Is.False);
            game.Use(0, mining, "Sacrifice a land");
            if (game.State.PendingChoice != null) game.Say("Forest");
            game.ResolveStack();
            Assert.That((land.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        [TestCase("Tainted Remedy")]
        [TestCase("Plague Drone")]
        public void OpponentsLoseLifeInsteadOfGainingIt(string name)
        {
            var game = Start();
            game.Put(0, Real(name));
            game.Resolve(0, Heal, "W", At(1));
            game.Resolve(0, Heal, "W", At(0));
            Assert.That(Lives(game).Take(2), Is.EqualTo(new[] { 43, 37 }));
        }

        [Test]
        public void ArchonOfCoronationKeepsTheLifeOfTheMonarch()
        {
            var game = Start();
            game.Put(0, Real("Archon of Coronation"));
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "it did not enter in the usual way, so nobody is the monarch");
            game.Cast(0, Real("Archon of Coronation"), "WWWWWW");
            game.ResolveStack();
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void MaralenStopsDrawingButLetsEverybodySearch()
        {
            var game = Start();
            game.Put(0, Real("Maralen of the Mornsong"));
            game.Resolve(0, MockDecks.Card("Look", "{U}", "Sorcery", "Draw a card."), "U");
            Assert.That(game.Player(0).Hand, Is.Empty);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life), Is.EqualTo((1, 37)));
        }

        [Test]
        public void MornsongAriaAlsoStopsLifeGain()
        {
            var game = Start();
            game.Put(0, Real("Mornsong Aria"));
            game.Resolve(0, Heal, "W", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void AbyssalPersecutorKeepsOpponentsInTheGame()
        {
            var game = Start();
            var demon = game.Put(0, Real("Abyssal Persecutor"));
            Effects(game).ChangeLife(1, -40);
            game.Resolve(0, Heal, "W", At(2));
            Assert.That((game.Player(1).HasLost, game.Player(1).Life), Is.EqualTo((false, 0)));
            Destroy(game, demon);
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void AncientAdamantoiseTakesAllDamageAndKeepsIt()
        {
            var game = Start();
            var (turtle, bear) = (game.Put(0, Real("Ancient Adamantoise")), game.Put(0, TestGame.Bear));
            game.Resolve(0, Bolt, "R", At(0));
            game.Resolve(0, Bolt, "R", TestGame.On(bear));
            Assert.That((game.Player(0).Life, bear.Zone, turtle.DamageMarked), Is.EqualTo((40, ZoneType.Battlefield, 6)));
            game.Main(1);
            Assert.That(turtle.DamageMarked, Is.EqualTo(6), "it is not removed at the end of a turn");
        }

        [Test]
        public void AdamantoiseLeavesTenTappedTreasures()
        {
            var game = Start();
            var turtle = game.Put(0, Real("Ancient Adamantoise"));
            Effects(game).Destroy(new[] { turtle.InstanceId });
            game.Pass();
            game.ResolveStack();
            Assert.That((turtle.Zone, game.Named(0, "Treasure").Count(c => c.IsTapped)), Is.EqualTo((ZoneType.Exile, 10)));
        }

        [Test]
        public void InstillEnergyLetsANewCreatureAttackAndUntapsIt()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            bear.SummoningSickness = true;
            var aura = game.Resolve(0, Real("Instill Energy"), "G", TestGame.On(bear));
            game.Attack((bear, At(1)));
            Assert.That((bear.IsTapped, bear.HasKeyword("Haste")), Is.EqualTo((true, false)));
            game.Use(0, aura, "Untap");
            game.ResolveStack();
            Assert.That(bear.IsTapped, Is.False);
        }

        [Test]
        public void BanefireFromFiveOnCannotBeStopped()
        {
            var game = Start();
            var small = game.Put(0, Real("Banefire"), ZoneType.Hand);
            game.GiveMana(0, "RRRRR");
            game.Submit(new CastSpell(0, small.InstanceId, x: 4, targets: new[] { At(1) }));
            game.Resolve(0, TestCards.Counterspell, "UU", TestGame.On(small));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            var large = game.Put(0, Real("Banefire"), ZoneType.Hand);
            game.GiveMana(0, "RRRRRR");
            game.Submit(new CastSpell(0, large.InstanceId, x: 5, targets: new[] { At(1) }));
            game.Resolve(0, TestCards.Counterspell, "UU", TestGame.On(large));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        // ---------------------------------------------------------------- Sentences of their own

        [Test]
        public void RealityAcidTakesThePermanentWithIt()
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var acid = game.Resolve(0, Real("Reality Acid"), "UUU", TestGame.On(rock));
            Destroy(game, acid);
            game.ResolveStack();
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DoomsdayLeavesFiveCardsInTheChosenOrder()
        {
            var game = Start();
            var old = game.Put(0, Bolt, ZoneType.Graveyard);
            var rock = game.PutOnTop(0, Rock);
            game.Cast(0, Real("Doomsday"), "BBB");
            // Only Forests are left after the first two, so there is nothing more to choose.
            game.ResolveStack("Bolt", "Rock");
            Assert.That(game.Player(0).Library.Select(c => c.Name), Is.EqualTo(new[] { "Bolt", "Rock", "Forest", "Forest", "Forest" }));
            Assert.That((game.Player(0).Life, old.Zone, rock.Zone), Is.EqualTo((20, ZoneType.Library, ZoneType.Library)));
        }

        [Test]
        public void DuneblastSparesOneCreature()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Wolf", "{G}", 2, 2)));
            game.Cast(0, Real("Duneblast"), "WWWWBBG");
            game.ResolveStack("Wolf");
            Assert.That(Zones(mine, theirs), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void SummaryDismissalExilesSpellsAndCountersAbilities()
        {
            var game = Start();
            var elf = game.Put(0, Creature("Pinger", "{R}", 1, 1));
            var bolt = game.Cast(0, Bolt, "R", At(1));
            var ping = game.Put(0, MockDecks.Card("Wand", "{1}", "Artifact", "{T}: Wand deals 1 damage to any target."));
            game.Use(0, ping, "Wand", At(1));
            game.Cast(0, Real("Summary Dismissal"), "UUUU");
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Life, elf.Zone), Is.EqualTo((ZoneType.Exile, 40, ZoneType.Battlefield)));
        }

        [Test]
        public void SpearOfHeliodOnlyHitsWhatHurtYou()
        {
            var game = Start();
            var spear = game.Put(1, Real("Spear of Heliod"));
            var (attacker, other) = (game.Put(0, Creature("Ox", "{W}", 2, 4)), game.Put(0, Creature("Cow", "{W}", 2, 4)));
            game.Fight(attacker, At(1));
            game.PassAround();
            while (game.State.DecisionPlayerId != 1) game.Pass();
            game.GiveMana(1, "WWW");
            var index = spear.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Destroy"));
            game.AssertRejected(new ActivateAbility(1, spear.InstanceId, index, new[] { TestGame.On(other) }), "");
            game.Use(1, spear, "Destroy", TestGame.On(attacker));
            game.ResolveStack();
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void InfantryShieldMobilizesTheWarriorsOfItsPower()
        {
            var game = Start();
            var ox = game.Put(0, Creature("Ox", "{W}", 3, 4));
            var shield = game.Put(0, Real("Infantry Shield"));
            game.GiveMana(0, "CC");
            game.Use(0, shield, "Equip", TestGame.On(ox));
            game.ResolveStack();
            game.Attack((ox, At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Warrior").Count(c => c.IsTapped), Is.EqualTo(3));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Warrior"), Is.Empty);
        }

        [Test]
        public void HuntersBlowgunChangesWithTheTurn()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CC");
            game.Use(0, game.Put(0, Real("Hunter's Blowgun")), "Equip", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((bear.HasKeyword("Deathtouch"), bear.HasKeyword("Reach")), Is.EqualTo((true, false)));
            game.Main(1);
            Assert.That((bear.HasKeyword("Deathtouch"), bear.HasKeyword("Reach")), Is.EqualTo((false, true)));
        }

        [Test]
        public void SuperSoldierSerumPicksUpEquipment()
        {
            var game = Start();
            var (bear, blade) = (game.Put(0, TestGame.Bear), game.Put(0, Blade));
            game.Resolve(0, Real("Super-Soldier Serum"), "WW", TestGame.On(bear));
            game.Attack((bear, At(1)));
            game.Say("Blade");
            game.ResolveStack();
            Assert.That((bear.Power, blade.AttachedToId), Is.EqualTo((5, (int?)bear.InstanceId)));
        }

        [Test]
        public void SoulSnareIsForAttackers()
        {
            var game = Start();
            var snare = game.Put(1, Real("Soul Snare"));
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((bear, At(1)));
            while (game.State.DecisionPlayerId != 1) game.Pass();
            game.GiveMana(1, "W");
            game.Use(1, snare, "Exile", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void NeedleDropNeedsATargetThatWasDamaged()
        {
            var game = Start();
            var drop = game.Put(0, Real("Needle Drop"), ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, 0, drop), Is.False);
            game.Resolve(0, Bolt, "R", At(1));
            game.AssertRejected(new CastSpell(0, drop.InstanceId, targets: new[] { At(2) }), "");
            game.Submit(new CastSpell(0, drop.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((36, 1)));
        }

        [Test]
        public void GeneralMarhaultCountsTheBlockers()
        {
            var game = Start();
            game.Put(0, Real("General Marhault Elsdragon"));
            var bear = game.Put(0, TestGame.Bear);
            var blockers = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.Fight(bear, At(1), blockers);
            game.ResolveStack();
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((8, 8)));
        }

        [Test]
        public void FumikoCountsTheAttackers()
        {
            var game = Start();
            var fumiko = game.Put(0, Real("Fumiko the Lowblood"));
            var (bear, blocker) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Attack((fumiko, At(1)), (bear, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, fumiko.InstanceId)));
            game.ResolveStack();
            Assert.That((fumiko.Power, fumiko.Toughness), Is.EqualTo((5, 4)));
        }

        [Test]
        public void SecurityBypassWorksForALonelyAttacker()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Put(1, TestGame.Bear);
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Resolve(0, Real("Security Bypass"), "UU", TestGame.On(bear));
            game.Fight(bear, At(1));
            game.PassAround();
            game.ResolveStack("Bear");
            Assert.That((game.Player(1).Life, bear.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((38, 1)));
        }

        [Test]
        public void HatefulEidolonCountsOnlyYourAuras()
        {
            var game = Start();
            game.Put(0, Real("Hateful Eidolon"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Gryff's Boon"), "W", TestGame.On(bear));
            game.Resolve(0, Real("Gryff's Boon"), "W", TestGame.On(bear));
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void UmbraMysticSavesTheEnchantedPermanent()
        {
            var game = Start();
            game.Put(0, Real("Umbra Mystic"));
            var bear = game.Put(0, TestGame.Bear);
            var boon = game.Resolve(0, Real("Gryff's Boon"), "W", TestGame.On(bear));
            Destroy(game, bear);
            Assert.That(Zones(bear, boon), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
        }

        [Test]
        public void GryffsBoonComesBackAttached()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var boon = game.Put(0, Real("Gryff's Boon"), ZoneType.Graveyard);
            game.GiveMana(0, "WWWW");
            game.Use(0, boon, "Return", TestGame.On(bear));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Bear");
            Assert.That((boon.AttachedToId, bear.Power), Is.EqualTo(((int?)bear.InstanceId, 3)));
        }

        [Test]
        public void TaintedSigilCountsTheLifeThatAllLost()
        {
            var game = Start();
            var sigil = game.Put(0, Real("Tainted Sigil"));
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Bolt, "R", At(0));
            game.Use(0, sigil, "Sacrifice");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void LupinePrototypeWaitsForAnEmptyHand()
        {
            var game = Start();
            var (wolf, _) = (game.Put(0, Real("Lupine Prototype")), game.Put(0, TestGame.Bear));
            foreach (var player in game.State.Players) game.Put(player.PlayerId, TestGame.Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(wolf.InstanceId, At(1))), "");
            game.Engine.MoveCard(game.Player(2).Hand[0], ZoneType.Graveyard);
            foreach (var card in game.Player(2).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(wolf.InstanceId, At(1))));
        }

        [Test]
        public void PhyrexianAtlasAndIxhelLookForPoison()
        {
            var game = Start();
            var atlas = game.Put(0, Real("Phyrexian Atlas"));
            game.Put(0, Real("Ixhel, Scion of Atraxa"));
            Effects(game).AddPoison(1, 3);
            Effects(game).AddPoison(2, 2);
            game.Submit(new TapForMana(0, atlas.InstanceId));
            game.ResolveStack();
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 39, 40, 40 }));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Exile.Count(c => c.IsHidden)), Is.EqualTo(new[] { 0, 1, 0, 0 }));
        }

        [Test]
        public void FinalActTakesTheCountersOfOpponents()
        {
            var game = Start();
            Effects(game).AddPoison(1, 4);
            Effects(game).AddPoison(0, 4);
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Final Act"), "BBBBBB");
            game.Say("loses all counters", "No more");
            game.ResolveStack();
            Assert.That((game.Player(0).PoisonCounters, game.Player(1).PoisonCounters, bear.Zone), Is.EqualTo((4, 0, ZoneType.Battlefield)));
        }

        [Test]
        public void BreakthroughKeepsTheChosenNumber()
        {
            var game = Start();
            var card = game.Put(0, Real("Breakthrough"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, card.InstanceId, x: 1));
            game.ResolveStack("Forest", "Forest", "Forest");
            Assert.That((game.Player(0).Hand.Count, game.State.PendingChoice), Is.EqualTo((1, (PendingChoice)null)));
        }

        [Test]
        public void BiorhythmCountsForEachPlayer()
        {
            var game = Start();
            for (var i = 0; i < 4; i++) game.Put(i, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            game.Resolve(0, Real("Biorhythm"), "GGGGGGGG");
            Assert.That(Lives(game), Is.EqualTo(new[] { 1, 1, 2, 1 }));
        }

        [Test]
        public void HaakonComesOnlyFromTheGraveyardAndBringsKnights()
        {
            var game = Start();
            var (hand, haakon) = (game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Hand), game.Put(0, Real("Haakon, Stromgald Scourge"), ZoneType.Graveyard));
            var knight = game.Put(0, Creature("Squire", "{W}", 1, 1, "Knight"), ZoneType.Graveyard);
            game.GiveMana(0, "BBBW");
            Assert.That((CanCast(game, 0, hand), CanCast(game, 0, haakon), CanCast(game, 0, knight)), Is.EqualTo((false, true, false)));
            game.Submit(new CastSpell(0, haakon.InstanceId));
            game.ResolveStack();
            Assert.That(CanCast(game, 0, knight), Is.True);
        }

        [Test]
        public void EbondeathNeedsADeathInThisTurn()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Ebondeath, Dracolich"), ZoneType.Graveyard);
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "BBBB");
            Assert.That(CanCast(game, 0, dragon), Is.False);
            Destroy(game, bear);
            Assert.That(CanCast(game, 0, dragon), Is.True);
        }

        [Test]
        public void TheoristsSanctumEntersUntappedWithAJace()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Jace, Again", "{2}{U}", "Legendary Planeswalker — Jace", "0: Draw a card."), ZoneType.Hand);
            var land = game.Put(0, Real("Theorist's Sanctum"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            if (game.State.PendingChoice != null) game.Choose(0);
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void NimDeathmantleBringsTheCreatureBack()
        {
            var game = Start();
            var mantle = game.Put(0, Real("Nim Deathmantle"));
            var bear = game.Put(0, TestGame.Bear);
            Destroy(game, bear);
            game.GiveMana(0, "CCCC");
            game.ResolveStack("Pay");
            Assert.That((bear.Zone, mantle.AttachedToId, bear.Power), Is.EqualTo((ZoneType.Battlefield, (int?)bear.InstanceId, 4)));
            Assert.That(bear.HasKeyword("Intimidate"), Is.True);
        }

        [Test]
        public void MarthaJonesSlipsPastAfterAClue()
        {
            var game = Start();
            var martha = game.Put(0, Real("Martha Jones"));
            game.Resolve(0, TestCards.Sorcery("Investigate."), "G");
            var clue = game.Named(0, "Clue").Single();
            game.GiveMana(0, "CC");
            game.Use(0, clue, "Sacrifice");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            game.Put(1, TestGame.Bear);
            game.Fight(martha, At(1));
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority), "nobody can block");
        }
    }
}

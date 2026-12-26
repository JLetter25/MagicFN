using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Cards that say something no other card says in the same way: costs of any number of things, targets that somebody else chooses,
    // Aura tokens, colors of spells, and hand sizes.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Trinket(string name, string cost) => MockDecks.Card(name, cost, "Artifact", "");
        private static CardDefinition Sword(string cost) => MockDecks.Card("Sword", cost, "Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {1}");

        /// <summary>Passes priority on until this player has it.</summary>
        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static bool CanUse(TestGame game, int player, CardInstance card, string text) => LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>()
            .Any(a => a.CardId == card.InstanceId && card.Effective.Activated[a.AbilityIndex].Text.Contains(text));

        [Test]
        public void LizardIsStillATypeForLizard()
        {
            var game = Start();
            var angel = game.Put(1, MockDecks.Card("Angel", "{W}", "Creature — Angel", "Flying", 5, 5));
            game.Resolve(0, Real("Lizard, Connors's Curse"), "GGGG");
            Finish(game, "Angel");
            Assert.That((angel.Power, angel.HasKeyword(Keyword.Flying), angel.Effective.HasType("Lizard"), angel.Effective.HasType("Angel")), Is.EqualTo((4, false, true, false)));
            Assert.That(angel.Effective.Colors, Is.EquivalentTo(new[] { ManaType.G }));
        }

        [Test]
        public void SpiderManNoMoreAndHonestWorkLeaveACitizen()
        {
            var game = Start();
            var angel = game.Put(1, MockDecks.Card("Angel", "{W}", "Creature — Angel", "Flying", 5, 5));
            var giant = game.Put(1, MockDecks.Card("Giant", "{R}", "Creature — Giant", "Haste", 5, 5));
            game.Resolve(0, Real("Spider-Man No More"), "UU", At(angel));
            Finish(game);
            Assert.That((angel.Power, angel.Toughness, angel.HasKeyword(Keyword.Flying), angel.HasKeyword(Keyword.Defender)), Is.EqualTo((1, 1, false, true)));
            Assert.That((angel.Effective.HasType("Citizen"), angel.Effective.HasType("Angel"), angel.Name), Is.EqualTo((true, false, "Angel")));

            AddCounters(game, giant, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Real("Honest Work"), "U", At(giant));
            Finish(game);
            Assert.That((giant.Name, giant.Power, giant.IsTapped, Counters(giant), giant.HasKeyword(Keyword.Haste)), Is.EqualTo(("Humble Merchant", 1, true, 0, false)));
            Assert.That(giant.Effective.ManaOptions.Count, Is.EqualTo(1));
        }

        [Test]
        public void WizardsRocketsGiveAnyColorsForX()
        {
            var game = Start();
            var rockets = game.Resolve(0, Real("Wizard's Rockets"), "C");
            Assert.That(rockets.IsTapped, Is.True);
            game.Engine.State.GetCard(rockets.InstanceId).IsTapped = false;
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            var hand = game.Player(0).Hand.Count;
            game.Submit(new ActivateAbility(0, rockets.InstanceId, 0, x: 2) { TapsForMana = true });
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("U") || o.Contains("lue")) is var i && i >= 0 ? i : 0);
            Assert.That((game.Player(0).ManaPool.Total, rockets.Zone), Is.EqualTo((2, ZoneType.Graveyard)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void PrototypePortalCostsTheManaValueOfTheExiledCard()
        {
            var game = Start();
            var ring = game.Put(0, Trinket("Trinket", "{2}"), ZoneType.Hand);
            var portal = game.Resolve(0, Real("Prototype Portal"), "CCCC");
            Finish(game, "Yes", "Trinket");
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, 0, portal, "copy of the exiled"), Is.False, "X is two and cannot be chosen.");
            game.GiveMana(0, "CC");
            game.Use(0, portal, "copy of the exiled");
            Finish(game);
            Assert.That((game.Named(0, "Trinket").Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 1)));

            var empty = game.Put(0, Real("Prototype Portal"));
            game.GiveMana(0, "CCCC");
            Assert.That(CanUse(game, 0, empty, "copy of the exiled"), Is.False, "Without an exiled card X has no value.");
        }

        [Test]
        public void ScrapWelderReturnsOnlyWhatIsCheaper()
        {
            var game = Start();
            var welder = game.Put(0, Real("Scrap Welder"));
            var (three, two, free) = (game.Put(0, Trinket("Three", "{3}")), game.Put(0, Trinket("Two", "{2}"), ZoneType.Graveyard), game.Put(0, Trinket("Free", "{0}")));
            var same = game.Put(0, Trinket("Same", "{3}"), ZoneType.Graveyard);
            game.Use(0, welder, "Return target");
            Assert.That(game.Options.Any(o => o == "X = 0"), Is.False, "Nothing costs less than nothing.");
            Finish(game);
            Assert.That((three.Zone, two.Zone, same.Zone, free.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
            Assert.That(two.HasKeyword(Keyword.Haste), Is.True);
        }

        [Test]
        public void FabricationFoundryExilesArtifactsWithTotalManaValueX()
        {
            var game = Start();
            var foundry = game.Put(0, Real("Fabrication Foundry"));
            var (one, two) = (game.Put(0, Trinket("One", "{1}")), game.Put(0, Trinket("Two", "{2}")));
            var (engine, titan) = (game.Put(0, Trinket("Engine", "{3}"), ZoneType.Graveyard), game.Put(0, Trinket("Titan", "{4}"), ZoneType.Graveyard));
            game.GiveMana(0, "CCW");
            game.Use(0, foundry, "Return target");
            Finish(game, "X = 3", "Engine");
            Assert.That((engine.Zone, titan.Zone, one.Zone, two.Zone, foundry.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
        }

        [Test]
        public void HandOfVecnaHelpsTheEquippedCreatureOrVecna()
        {
            var game = Start();
            var hand = game.Put(0, Real("Hand of Vecna"));
            var bear = game.Put(0, TestGame.Bear);
            var vecna = game.Put(0, Creature("Vecna", "{B}", 1, 1, "Zombie"));
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Use(0, hand, "Pay 1 life for each", At(bear));
            Finish(game);
            Assert.That((game.Player(0).Life, hand.AttachedToId), Is.EqualTo((38, (int?)bear.InstanceId)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Say("Vecna");
            Assert.That((vecna.Power, bear.Power), Is.EqualTo((3, 2)));
        }

        [Test]
        public void DoomsdayConfluenceChoosesAsManyModesAsX()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(1, TestGame.Forest, ZoneType.Hand);
            var spell = game.Put(0, Real("Doomsday Confluence"), ZoneType.Hand);
            game.GiveMana(0, "BBBBBBB");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Say("X = 3", "Dalek", "Each player", "Dalek");
            Assert.That(game.State.PendingChoice, Is.Null);
            Finish(game);
            Assert.That((game.Named(0, "Dalek").Count, bear.Zone, game.Player(1).Hand.Count), Is.EqualTo((2, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void MoggAssassinLetsTheOpponentChooseTheOtherCreature()
        {
            var game = Start();
            var assassin = game.Put(0, Real("Mogg Assassin"));
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(0, Creature("Giant", "{6}", 6, 6)));
            game.Use(0, assassin, "Flip a coin");
            game.Choose(ChoiceType.Target, "Bear", 0);
            Assert.That(game.Options.Any(o => o.Contains("Cancel")), Is.False);
            game.Choose(ChoiceType.Target, "Giant", 1);
            Assert.That(assassin.IsTapped, Is.True);
            Finish(game);
            Assert.That((bear.Zone == ZoneType.Graveyard) != (giant.Zone == ZoneType.Graveyard), Is.True, "One of the two, depending on the coin.");
        }

        [Test]
        public void KarplusanMinotaurFlipsForEachAgeCounter()
        {
            var game = Start(2);
            var minotaur = game.Put(0, Real("Karplusan Minotaur"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes", "Flip", "P0");
            Assert.That(minotaur.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Life + game.Player(1).Life, Is.EqualTo(79), "Either way somebody or something gets 1 damage.");
            var asked = game.State.TurnNumber;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes", "Flip", "P0");
            Assert.That((game.Player(0).Life + game.Player(1).Life, minotaur.GetCounters("age"), game.State.TurnNumber > asked), Is.EqualTo((77, 2, true)));
        }

        [Test]
        public void ArenaLetsAnOpponentChooseTheirCreature()
        {
            var game = Start();
            var arena = game.Put(0, Real("Arena"));
            var giant = game.Put(0, Creature("Giant", "{6}", 6, 6));
            var (bear, wolf, other) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Wolf", "{G}", 1, 1)), game.Put(2, Creature("Ox", "{W}", 2, 4)));
            game.GiveMana(0, "CCC");
            game.Use(0, arena, "Those creatures fight");
            game.Say("Giant");
            game.Choose(ChoiceType.Player, "P1", 0);
            Assert.That(game.Options.Any(o => o.Contains("Ox")), Is.False);
            game.Choose(ChoiceType.Target, "Wolf", 1);
            Finish(game);
            Assert.That((wolf.Zone, bear.Zone, giant.IsTapped, giant.DamageMarked, other.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true, 1, false)));
        }

        [Test]
        public void BladegriffPrototypeLetsTheHurtPlayerChoose()
        {
            var game = Start();
            var griffin = game.Put(0, Real("Bladegriff Prototype"));
            var (mine, theirs, others) = (game.Put(0, Rock), game.Put(1, Trinket("Keepsake", "{1}")), game.Put(2, Trinket("Relic", "{1}")));
            game.Fight(griffin, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(ChoiceType.Target, "Relic", 1);
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone, others.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void ConfusionInTheRanksExchangesWhatEnters()
        {
            var game = Start();
            game.Put(0, Real("Confusion in the Ranks"));
            var (rock, bear) = (game.Put(1, Rock), game.Put(0, TestGame.Bear));
            game.Put(1, Creature("Ox", "{W}", 2, 4));
            var wolf = game.Put(2, Creature("Wolf", "{G}", 1, 1), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PostcombatMain, 2);
            game.GiveMana(2, "G");
            game.Submit(new CastSpell(2, wolf.InstanceId));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Any(o => o.Contains("Rock"))), Is.EqualTo((2, false)));
            game.Say("Bear");
            Finish(game);
            Assert.That((wolf.ControllerId, bear.ControllerId, rock.ControllerId), Is.EqualTo((0, 2, 1)));
        }

        [Test]
        public void ZidaneMakesTreasuresForWhatIsTaken()
        {
            var game = Start();
            var theirs = game.Put(1, Creature("Giant", "{6}", 6, 6));
            var zidane = game.Resolve(0, Real("Zidane, Tantalus Thief"), "RRRRW");
            Finish(game, "Giant");
            Assert.That((theirs.ControllerId, theirs.HasKeyword(Keyword.Lifelink)), Is.EqualTo((0, true)));
            var steal = MockDecks.Card("Steal", "{U}", "Sorcery", "Gain control of target creature.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(theirs.ControllerId, Is.EqualTo(1));
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1), "The opponent gained control of the creature again at the end of the turn.");
            game.Resolve(1, steal, "U", At(zidane));
            Finish(game);
            Assert.That((zidane.ControllerId, game.Named(0, "Treasure").Count, game.Named(1, "Treasure").Count), Is.EqualTo((1, 2, 0)), "Zidane sees itself being taken.");
        }

        [Test]
        public void HellishRebukePunishesDamageToWhoeverCastIt()
        {
            var game = Start();
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{6}", 6, 6)));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            game.Pass();
            game.Pass();
            game.Resolve(0, Real("Hellish Rebuke"), "BBB");
            var late = game.Put(1, Creature("Late", "{G}", 1, 1));
            game.Attack((bear, At(0)), (giant, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Finish(game);
            Assert.That((bear.Zone, giant.Zone, late.Zone, game.Player(1).Life, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, 38, 38)));
        }

        [Test]
        public void LilyBowenGrowsUntilItIsTooLarge()
        {
            var game = Start();
            var lily = game.Resolve(0, Real("Lily Bowen, Raging Grandma"), "GGGG");
            Assert.That(Counters(lily), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(Counters(lily), Is.EqualTo(4));
            AddCounters(game, lily, CounterType.PlusOnePlusOne, 13);
            var life = game.Player(0).Life;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((Counters(lily), game.Player(0).Life), Is.EqualTo((1, life + 16)));
        }

        [Test]
        public void SmokeSpiritsAidPutsAnAuraOnEachTarget()
        {
            var game = Start();
            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(2, Creature("Giant", "{6}", 6, 6)));
            var knight = game.Put(1, MockDecks.Card("Knight", "{W}", "Creature — Knight", "Protection from enchantments", 2, 2));
            game.Cast(0, Real("Smoke Spirits' Aid"), "RRRR");
            Finish(game, "X = 3", "Bear", "Giant", "Knight");
            Assert.That(game.Named(0, "Smoke Blessing").Select(a => a.AttachedToId), Is.EquivalentTo(new[] { (int?)bear.InstanceId, giant.InstanceId }), "None is created for a creature that it could not be on.");
            Assert.That(game.Named(0, "Smoke Blessing")[0].Effective.Colors, Is.EquivalentTo(new[] { ManaType.R }));
            var life = game.Player(1).Life;
            PassTo(game, 2);
            game.Resolve(2, Murder, "B", At(bear));
            Finish(game);
            Assert.That((game.Player(1).Life, game.Named(0, "Treasure").Count, game.Named(0, "Smoke Blessing").Count, knight.Zone), Is.EqualTo((life - 1, 1, 1, ZoneType.Battlefield)));
        }

        [Test]
        public void ScrivsContractRewardsAttacksOnYourOpponents()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Scriv, the Obligator"), "WWBB");
            Finish(game, "Bear");
            Assert.That(game.Named(0, "Contract").Single().AttachedToId, Is.EqualTo(bear.InstanceId));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, At(2)));
            Finish(game);
            Assert.That((bear.Power, game.Player(1).Life), Is.EqualTo((4, 40)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, At(0)));
            Finish(game);
            Assert.That((bear.Power, game.Player(1).Life), Is.EqualTo((2, 38)));
        }

        [Test]
        public void WinterMakesHandsSmaller()
        {
            var game = Start();
            game.Put(0, Real("Winter, Misanthropic Guide"));
            Assert.That(game.Player(1).HandSizeLimit, Is.EqualTo(7));
            foreach (var card in new[] { Rock, Glow, Bolt, TestGame.Bear }) game.Put(0, card, ZoneType.Graveyard);
            Assert.That((game.Player(0).HandSizeLimit, game.Player(1).HandSizeLimit), Is.EqualTo((7, 3)));
            game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            Assert.That(game.Player(1).HandSizeLimit, Is.EqualTo(2));
            var tower = MockDecks.Card("Tower", "", "Land", "You have no maximum hand size.");
            game.Put(1, tower);
            Assert.That((game.Player(1).HasNoMaximumHandSize, game.Player(2).HasNoMaximumHandSize), Is.EqualTo((true, false)), "The newer one counts.");

            game = Start();
            game.Put(1, tower);
            game.Put(0, Real("Winter, Misanthropic Guide"));
            foreach (var card in new[] { Rock, Glow, Bolt, TestGame.Bear }) game.Put(0, card, ZoneType.Graveyard);
            Assert.That((game.Player(1).HasNoMaximumHandSize, game.Player(1).HandSizeLimit), Is.EqualTo((false, 3)));
        }

        [Test]
        public void RebbecProtectsArtifactsFromTheirOwnManaValues()
        {
            var game = Start();
            game.Put(0, Real("Rebbec, Architect of Ascension"));
            var (one, rock) = (game.Put(0, Trinket("One", "{1}")), game.Put(0, Rock));
            var smash = MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact.");
            var blast = MockDecks.Card("Blast", "{1}{R}", "Instant", "Destroy target artifact.");
            var first = game.Put(1, smash, ZoneType.Hand);
            game.GiveMana(1, "RRR");
            PassTo(game, 1);
            game.AssertRejected(new CastSpell(1, first.InstanceId, targets: new[] { At(rock) }), "");
            game.Resolve(1, blast, "RR", At(rock));
            Assert.That((rock.Zone, one.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "Nothing of yours costs two.");
        }

        [Test]
        public void PrimordialMistLetsYouPlayWhatWasFaceDown()
        {
            var game = Start();
            var mist = game.Put(0, Real("Primordial Mist"));
            game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Yes");
            var forest = game.Player(0).Battlefield.Single(c => c.IsFaceDown);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, mist, "You may play that card");
            game.Choose(0);
            Assert.That((forest.Zone, forest.IsFaceDown), Is.EqualTo((ZoneType.Exile, false)));
            Finish(game);
            Assert.That(CanPlay(game, 0, forest), Is.True);
            game.Submit(new PlayLand(0, forest.InstanceId));
            Assert.That(forest.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheCapitolineTriadExilesHistoricCards()
        {
            var game = Start();
            var triad = game.Put(0, Real("The Capitoline Triad"));
            var bear = game.Put(0, TestGame.Bear);
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 1);
            var huge = Enumerable.Range(0, 3).Select(i => game.Put(0, Trinket("Colossus" + i, "{9}"), ZoneType.Graveyard)).ToList();
            game.Put(0, Creature("Giant", "{9}", 6, 6), ZoneType.Graveyard);
            Assert.That(CanUse(game, 0, triad, "emblem"), Is.False, "27, and the Giant is not historic.");
            huge.Add(game.Put(0, MockDecks.Card("Legend", "{4}", "Legendary Enchantment", ""), ZoneType.Graveyard));
            game.Put(0, Trinket("Small", "{1}"), ZoneType.Graveyard);
            game.Use(0, triad, "emblem");
            game.Say("Colossus0", "Colossus1", "Colossus2");
            Assert.That(game.Options.Any(o => o.Contains("enough")), Is.False);
            game.Say("Legend", "enough");
            Finish(game);
            Assert.That((huge.All(c => c.Zone == ZoneType.Exile), game.Player(0).Graveyard.Count), Is.EqualTo((true, 2)));
            Assert.That((bear.Power, triad.Power), Is.EqualTo((10, 9)));
        }

        [Test]
        public void BabaLysagaCountsTheTypesOfWhatWasSacrificed()
        {
            var game = Start();
            var baba = game.Put(0, Real("Baba Lysaga, Night Witch"));
            var (being, land) = (game.Put(0, MockDecks.Card("Strider", "{3}", "Artifact Creature — Robot", "", 3, 3)), game.Put(0, TestGame.Forest));
            game.Use(0, baba, "Sacrifice up to three");
            game.Say("Strider", "Forest", "enough");
            Finish(game);
            Assert.That((being.Zone, land.Zone, game.Player(1).Life, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 37, 43, 3)));
        }

        [Test]
        public void TectonicSplitTakesHalfOfTheLands()
        {
            var game = Start();
            for (var i = 0; i < 5; i++) game.Put(0, TestGame.Forest);
            game.Put(1, TestGame.Forest);
            var split = game.Cast(0, Real("Tectonic Split"), "GGGGGG");
            Finish(game);
            Assert.That((split.Zone, game.Named(0, "Forest").Count, game.Named(1, "Forest").Count), Is.EqualTo((ZoneType.Battlefield, 2, 1)));
            Assert.That(split.HasKeyword(Keyword.Hexproof), Is.True);
        }

        [Test]
        public void CaptainAmericaThrowsTheEquipment()
        {
            var game = Start();
            var captain = game.Put(0, Real("Captain America, First Avenger"));
            var (shield, sword) = (game.Put(0, MockDecks.Card("Shield", "{3}", "Artifact — Equipment", "Equip {1}")), game.Put(0, Sword("{1}")));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CCC");
            Assert.That(CanUse(game, 0, captain, "Unattach"), Is.False);
            game.Engine.State.GetCard(shield.InstanceId).AttachedToId = captain.InstanceId;
            game.Engine.State.GetCard(sword.InstanceId).AttachedToId = captain.InstanceId;
            game.Use(0, captain, "Unattach");
            game.Say("Shield", "Bear", "P2", "No target", "2 for");
            Finish(game);
            Assert.That((bear.Zone, game.Player(2).Life, shield.AttachedToId, shield.Zone, sword.AttachedToId), Is.EqualTo((ZoneType.Graveyard, 39, (int?)null, ZoneType.Battlefield, (int?)captain.InstanceId)));
        }

        [Test]
        public void SageOfHoursTakesATurnForEachFiveCounters()
        {
            var game = Start();
            var sage = game.Put(0, Real("Sage of Hours"));
            Assert.That(CanUse(game, 0, sage, "extra turn"), Is.False);
            AddCounters(game, sage, CounterType.PlusOnePlusOne, 12);
            game.Use(0, sage, "extra turn");
            Finish(game);
            Assert.That((Counters(sage), game.State.ExtraTurns.Count(p => p == 0)), Is.EqualTo((0, 2)));
        }

        [Test]
        public void PenancePutsACardOnTopAndPreventsDamage()
        {
            var game = Start();
            var penance = game.Put(0, Real("Penance"));
            var relic = game.Put(0, Trinket("Relic", "{1}"), ZoneType.Hand);
            PassTo(game, 1);
            var bolt = game.Cast(1, Bolt, "R", At(0));
            PassTo(game, 0);
            game.Use(0, penance, "prevent that damage");
            game.Say("Relic");
            Assert.That(game.Player(0).Library[0], Is.EqualTo(relic));
            Finish(game, "Bolt");
            Assert.That((game.Player(0).Life, bolt.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void StalkingLeoninRevealsThePlayerOnce()
        {
            var game = Start();
            var leonin = game.Resolve(0, Real("Stalking Leonin"), "WWW");
            Finish(game, "P1");
            var (bear, other) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Wolf", "{G}", 1, 1)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(CanUse(game, 0, leonin, "Reveal the player"), Is.False);
            game.Attack((bear, At(0)), (other, At(2)));
            PassTo(game, 0);
            game.Use(0, leonin, "Reveal the player", At(bear));
            Finish(game);
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That(CanUse(game, 0, leonin, "Reveal the player"), Is.False);
        }

        [Test]
        public void EightAndAHalfTailsPaintsSpellsAndPermanents()
        {
            var game = Start();
            var tails = game.Put(0, Real("Eight-and-a-Half-Tails"));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CWC");
            game.Use(0, tails, "protection from white", At(bear));
            Finish(game);
            PassTo(game, 1);
            game.Cast(1, Murder, "B", At(bear));
            PassTo(game, 0);
            var murder = game.State.Stack[0].SourceCardId;
            game.Use(0, tails, "becomes white", At(game.State.GetCard(murder)));
            game.PassAround();
            Assert.That(game.State.GetCard(murder).Effective.Colors, Is.EquivalentTo(new[] { ManaType.W }));
            Finish(game);
            Assert.That((bear.Zone, game.State.GetCard(murder).Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)), "A white spell has no legal target any more.");

            var wolf = game.Cast(0, Creature("Wolf", "{G}", 1, 1), "G");
            game.GiveMana(0, "C");
            game.Use(0, tails, "becomes white", At(wolf));
            Finish(game);
            Assert.That(wolf.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(wolf.Effective.Colors, Is.EquivalentTo(new[] { ManaType.W }), "The permanent stays white until the end of the turn.");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(wolf.Effective.Colors, Is.EquivalentTo(new[] { ManaType.G }));
        }

        [Test]
        public void DargoCostsLessForEachSacrifice()
        {
            var game = Start();
            var dargo = game.Put(0, Real("Dargo, the Shipwrecker"), ZoneType.Hand);
            var things = Enumerable.Range(0, 4).Select(i => game.Put(0, Trinket("Thing" + i, "{1}"))).ToList();
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, 0, dargo), Is.True, "Three sacrifices take off six generic mana.");
            game.Submit(new CastSpell(0, dargo.InstanceId));
            Assert.That(game.Options.Any(o => o.StartsWith("2 time")), Is.False);
            Finish(game, "3 times");
            Assert.That((dargo.Zone, things.Count(t => t.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Battlefield, 3)));

            game = Start();
            dargo = game.Put(0, Real("Dargo, the Shipwrecker"), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear);
            ((IGameEffects)game.Engine).Sacrifice(new[] { bear.InstanceId });
            game.GiveMana(0, "CCCR");
            Assert.That(CanCast(game, 0, dargo), Is.False);
            game.GiveMana(0, "C");
            Assert.That(CanCast(game, 0, dargo), Is.True, "What was sacrificed earlier in the turn counts too.");
        }

        [Test]
        public void HierophantBioTitanCostsLessForCounters()
        {
            var game = Start();
            var titan = game.Put(0, Real("Hierophant Bio-Titan"), ZoneType.Hand);
            var (bear, wolf) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Wolf", "{G}", 1, 1)));
            AddCounters(game, bear, CounterType.PlusOnePlusOne, 3);
            AddCounters(game, wolf, CounterType.PlusOnePlusOne, 2);
            game.GiveMana(0, "GG");
            Assert.That(CanCast(game, 0, titan), Is.True);
            game.Submit(new CastSpell(0, titan.InstanceId, option: "Remove +1/+1 counters"));
            Finish(game);
            Assert.That((titan.Zone, Counters(bear) + Counters(wolf)), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ExterminateIsCopiedForEachDalek()
        {
            var game = Start();
            var daleks = Enumerable.Range(0, 3).Select(i => game.Put(0, Creature("Dalek" + i, "{B}", 3, 3, "Dalek"))).ToList();
            var victims = Enumerable.Range(0, 4).Select(i => game.Put(1, Creature("Victim" + i, "{B}", 3, 3))).ToList();
            var spell = game.Put(0, Real("Exterminate!"), ZoneType.Hand);
            game.GiveMana(0, "BBBB");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Replicate"));
            game.Say("2 times", "Victim0", "Dalek0", "Dalek1");
            game.ResolveStack();
            game.Say("Victim1", "Victim2");
            Finish(game);
            Assert.That((daleks.Count(d => d.IsTapped), victims.Count(v => v.Zone == ZoneType.Graveyard), game.Player(1).Life), Is.EqualTo((2, 3, 31)));
        }

        [Test]
        public void FloorboardsAndStarnheimUseTheXOfTheOtherCost()
        {
            var game = Start();
            var card = game.Put(0, Real("From Under the Floorboards"), ZoneType.Hand);
            var looting = MockDecks.Card("Loot", "{U}", "Sorcery", "Discard a card.");
            game.GiveMana(0, "BBBBBB");
            game.Resolve(0, looting, "U");
            Finish(game, "Cast", "Yes", "X = 4");
            Assert.That((game.Named(0, "Zombie").Count, game.Player(0).Life, card.Zone), Is.EqualTo((4, 44, ZoneType.Graveyard)));
            Assert.That(game.Named(0, "Zombie").All(z => z.IsTapped), Is.True);

            game = Start();
            game.Resolve(0, Real("Starnheim Unleashed"), "CCWW");
            Assert.That(game.Named(0, "Angel Warrior").Count, Is.EqualTo(1));
            var angels = game.Put(0, Real("Starnheim Unleashed"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, angels, "Foretell");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCW");
            CastIt(game, 0, angels);
            Finish(game, "X = 2");
            Assert.That(game.Named(0, "Angel Warrior").Count, Is.EqualTo(3));
        }

        [Test]
        public void NethergoyfEscapesForFourCardTypes()
        {
            var game = Start();
            var goyf = game.Put(0, Real("Nethergoyf"), ZoneType.Graveyard);
            game.Put(0, Rock, ZoneType.Graveyard);
            game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.GiveMana(0, "BBB");
            Assert.That(CanCast(game, 0, goyf), Is.False);
            game.Put(0, Glow, ZoneType.Graveyard);
            Assert.That(CanCast(game, 0, goyf), Is.False, "The Nethergoyf is one of the cards, but only other ones count.");
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            CastIt(game, 0, goyf);
            Assert.That(game.Options.Any(o => o.Contains("enough")), Is.False);
            game.Say("Rock", "Forest", "Glow", "Bolt", "enough");
            Finish(game);
            Assert.That((goyf.Zone, bolt.Zone, game.Player(0).Graveyard.Count, goyf.Power, goyf.Toughness), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, 1, 1, 2)));
        }

        [Test]
        public void DanceOfTheTumbleweedsMakesAnElementalAsLargeAsYourLands()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Forest);
            var dance = game.Put(0, Real("Dance of the Tumbleweeds"), ZoneType.Hand);
            game.PutOnTop(0, TestGame.Forest);
            game.GiveMana(0, "GGGGGG");
            game.Submit(new CastSpell(0, dance.InstanceId, modes: new[] { 0, 1 }));
            Finish(game, "Forest");
            Assert.That(game.Named(0, "Elemental").Single().Power, Is.EqualTo(4), "The land comes first.");
        }

        [Test]
        public void LongstalkBrawlAddsACounterForTheGift()
        {
            foreach (var isPromised in new[] { false, true })
            {
                var game = Start();
                var (bear, foe) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Ox", "{W}", 2, 3)));
                var brawl = game.Put(0, Real("Longstalk Brawl"), ZoneType.Hand);
                game.GiveMana(0, "G");
                game.Submit(new CastSpell(0, brawl.InstanceId, targets: new[] { At(bear), At(foe) }, option: isPromised ? "Gift a tapped Fish" : CastSpell.Normally));
                Finish(game, "P2");
                Assert.That((bear.Zone, foe.Zone, game.Named(2, "Fish").Count), Is.EqualTo((isPromised ? ZoneType.Battlefield : ZoneType.Graveyard, isPromised ? ZoneType.Graveyard : ZoneType.Battlefield, isPromised ? 1 : 0)));
            }
        }

        // ---------------------------------------------------------------- Colors, mana and copies

        [Test]
        public void PaintersServantAddsAColorToEverything()
        {
            var game = Start();
            var (bear, rock, bolt, buried) = (game.Put(0, TestGame.Bear), game.Put(1, Rock), game.Put(1, Bolt, ZoneType.Hand), game.Put(2, Glow, ZoneType.Graveyard));
            var knight = game.Put(1, MockDecks.Card("Knight", "{W}", "Creature — Knight", "Protection from blue", 2, 2));
            var painter = game.Resolve(0, Real("Painter's Servant"), "CC");
            Finish(game, "Blue");
            foreach (var (card, color) in new[] { (bear, ManaType.G), (bolt, ManaType.R), (buried, ManaType.W) }) Assert.That(card.Effective.Colors, Is.EquivalentTo(new[] { color, ManaType.U }), card.Name);
            Assert.That(rock.Effective.Colors, Is.EquivalentTo(new[] { ManaType.U }), "It was colorless and has only the new color.");
            Assert.That(game.Player(2).Library[0].Effective.Colors, Does.Contain(ManaType.U));

            // Spells have the color too, so the Knight cannot be their target, and a spell against blue spells works.
            PassTo(game, 0);
            game.Put(0, MockDecks.Card("Blast", "{R}", "Instant", "Counter target blue spell."), ZoneType.Hand);
            game.GiveMana(0, "R");
            var red = game.Cast(0, Bolt, "R", At(1));
            var blast = game.Player(0).Hand.Single();
            game.Submit(new CastSpell(0, blast.InstanceId, targets: new[] { At(red) }));
            game.PassAround();
            Assert.That((red.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            var second = game.Put(0, Bolt, ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, second.InstanceId, targets: new[] { At(knight) }), "");

            // What changes a color later takes away the one of the Servant.
            game.Resolve(0, MockDecks.Card("Wisps", "{W}", "Instant", "Target creature becomes white until end of turn."), "W", At(bear));
            Assert.That(bear.Effective.Colors, Is.EquivalentTo(new[] { ManaType.W }));

            game.Put(0, Real("Mycosynth Lattice"));
            Assert.That(bear.Effective.Colors.Count + rock.Effective.Colors.Count + bolt.Effective.Colors.Count, Is.EqualTo(0), "The newer effect counts.");
            game.Resolve(0, Murder, "B", At(painter));
            Assert.That(buried.Effective.Colors.Count, Is.EqualTo(0));

            game = Start();
            game.Put(0, Real("Mycosynth Lattice"));
            game.Resolve(0, Real("Painter's Servant"), "CC");
            Finish(game, "Red");
            Assert.That(game.Put(1, Glow, ZoneType.Hand).Effective.Colors, Is.EquivalentTo(new[] { ManaType.R }));
        }

        [Test]
        public void PlasmCaptureCountsTheXOfTheSpell()
        {
            var game = Start();
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "RRRRRR");
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { At(1) }, x: 5));
            PassTo(game, 1);
            game.Cast(1, Real("Plasm Capture"), "GGUU", At(blaze));
            Finish(game);
            Assert.That((game.Player(1).Life, blaze.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));
            Finish(game);
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(6));
        }

        [Test]
        public void XanatharPlaysFromTheLibraryOfAnOpponent()
        {
            var game = Start();
            game.Put(0, Real("Xanathar, Guild Kingpin"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Say("P1");
            var (spell, land) = (game.PutOnTop(1, Glow), game.PutOnTop(1, TestGame.Forest));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            PassTo(game, 1);
            Assert.That(CanCast(game, 1, bolt), Is.True, "It can still answer the ability.");
            game.ResolveStack();
            PassTo(game, 1);
            Assert.That(CanCast(game, 1, bolt), Is.False);
            Assert.That(game.State.TopCardViews, Is.EquivalentTo(new[] { (1, (int?)0) }));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((CanPlay(game, 0, land), CanCast(game, 0, spell)), Is.EqualTo((true, false)));
            game.Submit(new PlayLand(0, land.InstanceId));
            game.GiveMana(0, "BB");
            Assert.That((land.ControllerId, CanCast(game, 0, spell)), Is.EqualTo((0, true)), "Black mana pays for the white spell.");
            CastIt(game, 0, spell);
            Finish(game);
            Assert.That(spell.ControllerId, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.GiveMana(1, "R");
            PassTo(game, 1);
            Assert.That((CanCast(game, 1, bolt), game.State.TopCardViews.Any()), Is.EqualTo((true, false)));
        }

        [Test]
        public void MiragePhalanxCopiesBothOfThePair()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var phalanx = game.Resolve(0, Real("Mirage Phalanx"), "CCCCRR");
            game.ResolveStack("Pair with Bear");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            while (game.State.Stack.Count > 0 || game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice?.Options.Any(o => o.Label.Contains("Pair")) != true, Is.True, "The token has no soulbond, so nobody is asked about another pair.");
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Mirage Phalanx").Count), Is.EqualTo((2, 2)));
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(tokens.All(t => t.HasKeyword(Keyword.Haste)), Is.True);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count(c => c.IsToken), phalanx.FindPartner()), Is.EqualTo((0, bear)));
        }

        [Test]
        public void GameOfChaosDoublesTheStakes()
        {
            var game = Start();
            game.Cast(0, Real("Game of Chaos"), "RRR", At(1));
            game.PassAround();
            var life = (40, 40);
            foreach (var stakes in new[] { 1, 2, 4, 8 })
            {
                var hasWon = game.Player(0).Life > life.Item1;
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(hasWon ? 0 : 1), "Whoever has won decides.");
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((life.Item1 + (hasWon ? stakes : -stakes), life.Item2 - (hasWon ? stakes : -stakes))));
                life = (game.Player(0).Life, game.Player(1).Life);
                game.Say(stakes == 8 ? "No" : "Yes");
            }
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)));
        }

        [Test]
        public void MagusLuceaKaneCopiesTheNextSpellOrAbilityWithX()
        {
            var game = Start();
            var magus = game.Put(0, Real("Magus Lucea Kane"));
            game.Submit(new TapForMana(0, magus.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "No {X}, so no copy.");
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { At(1) }, x: 4));
            game.ResolveStack();
            game.Say("P2");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((33, 36)));
            game.GiveMana(0, "RR");
            game.Cast(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to each opponent."), "R");
            game.Say("X = 2");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.State.Stack.Count), Is.EqualTo((33 - 2, 0)), "Only the next one is copied.");

            game = Start();
            magus = game.Put(0, Real("Magus Lucea Kane"));
            var drum = game.Put(0, MockDecks.Card("Drum", "{1}", "Artifact", "{X}: You gain X life."));
            game.Submit(new TapForMana(0, magus.InstanceId));
            game.Submit(new ActivateAbility(0, drum.InstanceId, 0, x: 2));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        [Test]
        public void DogUmbraDependsOnWhoControlsTheCreature()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Wolf", "{G}", 1, 1)));
            var umbra = game.Resolve(0, Real("Dog Umbra"), "CW", At(mine));
            game.Resolve(0, Murder, "B", At(mine));
            Assert.That((mine.Zone, umbra.Zone, mine.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, false)));
            umbra = game.Resolve(0, Real("Dog Umbra"), "CW", At(theirs));
            Assert.That((theirs.HasKeyword(Keyword.CannotAttack), theirs.HasKeyword(Keyword.CannotBlock)), Is.EqualTo((true, true)));
            game.Resolve(0, Murder, "B", At(theirs));
            Assert.That((theirs.Zone, umbra.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void BrassInfiniscopeGivesHalfOfX()
        {
            var game = Start();
            var scope = game.Put(0, Real("Brass Infiniscope"));
            game.Submit(new TapForMana(0, scope.InstanceId));
            game.GiveMana(0, "RRRR");
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { At(1) }, x: 5));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, game.Player(1).Life), Is.EqualTo((42, hand, 35)));
        }

        [Test]
        public void BerserkersFrenzyDecidesTheBlocks()
        {
            var seen = new HashSet<bool>();
            for (var skipped = 0; skipped < 20 && seen.Count < 2; skipped++)
            {
                var game = Start();
                for (var i = 0; i < skipped; i++) game.State.Random.Next(20);
                var (bear, wolf, ox) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Wolf", "{G}", 1, 1)), game.Put(1, Creature("Ox", "{W}", 2, 4)));
                game.Cast(0, Real("Berserker's Frenzy"), "CCR");
                game.PassAround();
                var roll = game.State.History.Last(e => e.Type == TriggerType.RollsDice);
                Assert.That(game.State.History.Count(e => e.Type == TriggerType.RollsDie), Is.EqualTo(1), "The ignored roll never happened.");
                var isHigh = roll.Amount >= 15;
                if (!seen.Add(isHigh)) continue;
                if (!isHigh) game.Say("Choose Wolf", "Done");
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                game.Submit(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, At(1))));
                while (game.State.Decision == DecisionType.Priority) game.Pass();
                if (isHigh)
                {
                    Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
                    while (game.State.PendingChoice != null) game.Say(game.State.PendingChoice.Prompt.Contains("Wolf") ? "Block Bear" : "Don't block");
                    Assert.That(game.State.Combat.FindBlockedBy(wolf.InstanceId).Count(), Is.EqualTo(1));
                    Assert.That(game.State.Combat.FindBlockedBy(ox.InstanceId).Any(), Is.False);
                }
                else
                {
                    game.AssertRejected(new DeclareBlockers(1), "");
                    game.Submit(new DeclareBlockers(1, new BlockDeclaration(wolf.InstanceId, bear.InstanceId)));
                }
            }
            Assert.That(seen.Count, Is.EqualTo(2));
        }

        [Test]
        public void Celebr8000GetsWhatTheDiceSay()
        {
            var keywords = new Dictionary<int, string> { [2] = Keyword.Menace, [3] = Keyword.Vigilance, [4] = Keyword.Lifelink, [5] = Keyword.Flying, [6] = Keyword.Indestructible };
            var seen = new HashSet<int>();
            var doubles = 0;
            for (var skipped = 0; skipped < 40; skipped++)
            {
                var game = Start();
                for (var i = 0; i < skipped; i++) game.State.Random.Next(6);
                var celebr = game.Put(0, Real("Celebr-8000"));
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                Finish(game);
                var results = game.State.History.Where(e => e.Type == TriggerType.RollsDie).Select(e => e.Die.Result).ToList();
                Assert.That(results.Count, Is.EqualTo(2));
                Assert.That(celebr.Power, Is.EqualTo(3 + results.Count(r => r == 1)));
                foreach (var pair in keywords) Assert.That(celebr.HasKeyword(pair.Value), Is.EqualTo(results.Contains(pair.Key)), pair.Value);
                Assert.That(celebr.HasKeyword(Keyword.DoubleStrike), Is.EqualTo(results[0] == results[1]));
                seen.UnionWith(results);
                doubles += results[0] == results[1] ? 1 : 0;
            }
            Assert.That((seen.Count, doubles > 0), Is.EqualTo((6, true)));
        }

        [Test]
        public void TheMimeoplasmTakesTwoCreatureCards()
        {
            var game = Start();
            var angel = game.Put(1, MockDecks.Card("Angel", "{W}", "Creature — Angel", "Flying\nAngel enters with a +1/+1 counter on it.", 5, 5), ZoneType.Graveyard);
            var alone = game.Cast(0, Real("The Mimeoplasm"), "CCBGU");
            Finish(game);
            Assert.That((alone.Zone, angel.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)), "One card is not enough.");
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var ooze = game.Cast(0, Real("The Mimeoplasm"), "CCBGU");
            Finish(game, "Copy Angel", "Exile Bear");
            Assert.That((ooze.Name, ooze.Power, Counters(ooze), ooze.HasKeyword(Keyword.Flying)), Is.EqualTo(("Angel", 8, 3, true)));
            Assert.That((angel.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void UltimateMagicMeteorDestroysMoreFromExile()
        {
            var game = Start();
            var (rock, forest, theirs, mine) = (game.Put(1, Rock), game.Put(1, TestGame.Forest), game.Put(2, TestGame.Forest), game.Put(0, Rock));
            var titan = game.Put(1, Creature("Titan", "{9}", 9, 9));
            game.Resolve(0, Real("Ultimate Magic: Meteor"), "CCCCCR");
            Assert.That((titan.DamageMarked, rock.Zone, theirs.Zone), Is.EqualTo((7, ZoneType.Battlefield, ZoneType.Battlefield)));
            var meteor = game.Put(0, Real("Ultimate Magic: Meteor"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, meteor, "Foretell");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCR");
            CastIt(game, 0, meteor);
            Finish(game, "Rock");
            Assert.That((titan.DamageMarked, rock.Zone, forest.Zone, theirs.Zone, mine.Zone), Is.EqualTo((7, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void DesertWarfareBringsDesertsBack()
        {
            var game = Start();
            game.Put(0, Real("Desert Warfare"));
            var desert = MockDecks.Card("Dunes", "", "Land — Desert", "{T}: Add {C}.\n{T}, Sacrifice ~: You gain 1 life.".Replace("~", "Dunes"));
            var (used, thrown, forest) = (game.Put(0, desert), game.Put(0, desert, ZoneType.Hand), game.Put(0, TestGame.Forest, ZoneType.Hand));
            var milled = game.PutOnTop(0, desert);
            game.Use(0, used, "gain 1 life");
            Finish(game);
            game.Resolve(0, MockDecks.Card("Loss", "{B}", "Sorcery", "Discard two cards, then mill a card."), "B");
            Finish(game);
            Assert.That(new[] { used, thrown, milled, forest }.All(c => c.Zone == ZoneType.Graveyard), Is.True);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That((used.Zone, thrown.Zone, milled.Zone, forest.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            game.Put(0, desert);
            game.Put(0, desert);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game);
            var warriors = game.Named(0, "Sand Warrior");
            Assert.That((warriors.Count, warriors.All(w => w.HasKeyword(Keyword.Haste) && w.Effective.Colors.Count == 3)), Is.EqualTo((5, true)));
        }

        [Test]
        public void QuicksilverElementalPaysWithBlueMana()
        {
            var game = Start();
            var elemental = game.Put(0, Real("Quicksilver Elemental"));
            var priest = game.Put(1, MockDecks.Card("Priest", "{W}", "Creature — Cleric", "Flying\n{W}{R}: Priest gets +2/+2 until end of turn.", 1, 1));
            game.GiveMana(0, "U");
            game.Use(0, elemental, "gains all activated abilities", At(priest));
            Finish(game);
            Assert.That(elemental.HasKeyword(Keyword.Flying), Is.False);
            game.GiveMana(0, "GG");
            Assert.That(CanUse(game, 0, elemental, "+2/+2"), Is.False, "Only blue mana counts as any color.");
            game.GiveMana(0, "UU");
            game.Use(0, elemental, "+2/+2");
            Finish(game);
            Assert.That((elemental.Power, game.Player(0).ManaPool.Total), Is.EqualTo((5, 2)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(elemental.Effective.Activated.Count, Is.EqualTo(1));
        }

        [Test]
        public void SummonBrynhildrAllowsTheCardInTurnsWithALoreCounter()
        {
            var game = Start();
            var card = game.PutOnTop(0, MockDecks.Card("Hymn", "{W}", "Instant", "You gain 3 life."));
            var saga = game.Resolve(0, Real("Summon: Brynhildr"), "CR");
            Finish(game);
            game.GiveMana(0, "W");
            Assert.That((card.Zone, CanCast(game, 0, card)), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(0, "W");
            PassTo(game, 0);
            Assert.That(CanCast(game, 0, card), Is.False, "No lore counter this turn.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            game.GiveMana(0, "W");
            Assert.That((saga.GetCounters(CounterType.Lore), CanCast(game, 0, card)), Is.EqualTo((2, true)));
            var bear = game.Cast(0, TestGame.Bear, "CG");
            Finish(game);
            var wolf = game.Resolve(0, Creature("Wolf", "{G}", 1, 1), "G");
            Assert.That((bear.HasKeyword(Keyword.Haste), wolf.HasKeyword(Keyword.Haste)), Is.EqualTo((true, false)));
        }

        [Test]
        public void CoramPlaysMilledCardsOfEverybody()
        {
            var game = Start();
            var coram = game.Put(0, Real("Coram, the Undertaker"));
            var old = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var (mine, theirs, others) = (game.PutOnTop(0, TestGame.Forest), game.PutOnTop(1, Creature("Giant", "{R}", 6, 6)), game.PutOnTop(2, Hymn));
            Assert.That((coram.Power, coram.Toughness), Is.EqualTo((0, 5)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((coram, At(1)));
            Finish(game);
            Assert.That((coram.Power, mine.Zone, theirs.Zone, others.Zone), Is.EqualTo((6, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
            game.GiveMana(0, "W");
            Assert.That((CanCast(game, 0, others), CanCast(game, 0, theirs)), Is.EqualTo((true, false)), "A creature needs a main phase.");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.GiveMana(0, "RW");
            Assert.That((CanPlay(game, 0, mine), CanPlay(game, 0, old), CanCast(game, 0, theirs), CanCast(game, 0, others)), Is.EqualTo((true, false, true, true)));
            CastIt(game, 0, theirs);
            Finish(game);
            Assert.That((theirs.ControllerId, theirs.Zone, CanCast(game, 0, others)), Is.EqualTo((0, ZoneType.Battlefield, false)), "One spell each turn.");
            game.Submit(new PlayLand(0, mine.InstanceId));
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RepeatedReverberationCopiesTwice()
        {
            var game = Start();
            game.Resolve(0, Real("Repeated Reverberation"), "CCRR");
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Bolt, "R", At(1));
            game.ResolveStack();
            game.Say("P2", "Bear");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, bear.Zone), Is.EqualTo((37, 37, ZoneType.Graveyard)));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(34));

            var walker = game.Put(0, Walker());
            AddCounters(game, walker, CounterType.Loyalty, 4 - walker.Loyalty);
            game.Resolve(0, Real("Repeated Reverberation"), "CCRR");
            game.Resolve(0, Creature("Wolf", "{G}", 1, 1), "G");
            game.Use(0, walker, "gain 1 life");
            Finish(game);
            Assert.That((game.Player(0).Life, walker.Loyalty), Is.EqualTo((43, 5)));

            // Two of them: the second is copied twice, so that the next spell is copied six times.
            game = Start();
            game.Resolve(0, Real("Repeated Reverberation"), "CCRR");
            game.Resolve(0, Real("Repeated Reverberation"), "CCRR");
            Finish(game);
            game.Cast(0, Hymn, "W");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + 7 * 3));
        }
    }
}

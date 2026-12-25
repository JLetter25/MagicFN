using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>The same as <see cref="FurtherRulingTests"/>, for more of the same cards.</summary>
    public sealed class LongTailRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Artifact(int cost) => MockDecks.Card("Artifact " + cost, "{" + cost + "}", "Artifact");
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 60 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>What triggered by a direct change waits for the next time that somebody may act.</summary>
        private static void Settle(TestGame game)
        {
            game.Resolve(game.State.ActivePlayerId, Instant("You gain 1 life."), "G");
            AnswerAll(game);
        }

        [Test]
        public void LaeliaGrowsOnceForSeveralCardsAndForDelve()
        {
            var game = new TestGame().Main();
            var laelia = game.Put(0, Real("Laelia, the Blade Reforged"));
            game.Resolve(0, Sorcery("Exile the top three cards of your library."), "G");
            game.ResolveStack();
            Assert.That(Counters(laelia), Is.EqualTo(1));
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "U");
            var spell = game.Put(0, Sorcery("Delve\nDraw a card.", "{2}{U}"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId));
            AnswerAll(game);
            Assert.That(Counters(laelia), Is.EqualTo(2));
        }

        [Test]
        public void KinnanDoublesAStoneAndNotALand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Kinnan, Bonder Prodigy"));
            var (stone, land) = (game.Put(0, TestCards.MindStone), game.Put(0, Forest));
            game.Submit(new TapForMana(0, stone.InstanceId));
            game.Submit(new TapForMana(0, land.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.C], game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((2, 1)));
        }

        [Test]
        public void TeysaDoublesDyingButNotSacrificing()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Teysa Karlov"));
            game.Put(0, Enchantment("Whenever you sacrifice a creature, you gain 1 life."));
            game.Put(0, Enchantment("Whenever a creature dies, you gain 10 life."));
            game.Put(0, Creature(1, 1, "When this creature leaves the battlefield, you gain 100 life."));
            game.Resolve(0, Sorcery("Sacrifice a creature."), "G");
            game.Say("1/1 Beast When this creature leaves the battlefield, you gain 100 life.");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + 1 + 20 + 200));
        }

        [Test]
        public void PriestOfForgottenGodsNeedsNoTargets()
        {
            var game = new TestGame().Main();
            var priest = game.Put(0, Real("Priest of Forgotten Gods"));
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            game.Main(1);
            game.Main(0);
            var cards = game.Player(0).Hand.Count;
            game.Submit(new ActivateAbility(0, priest.InstanceId));
            game.Say("No target");
            AnswerAll(game);
            Assert.That((game.Player(0).ManaPool[ManaType.B], game.Player(0).Hand.Count), Is.EqualTo((2, cards + 1)));
        }

        [Test]
        public void RankleDoesOneThingAfterTheOther()
        {
            var game = new TestGame(2).Main();
            var rankle = game.Put(0, Real("Rankle, Master of Pranks"));
            var bear = game.Put(1, Bear);
            foreach (var player in new[] { 0, 1 })
            {
                foreach (var card in game.Player(player).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            }
            game.Attack((rankle, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            AnswerAll(game);
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life, bear.Zone, rankle.Zone), Is.EqualTo((1, 36, ZoneType.Graveyard, ZoneType.Graveyard)), "The card is drawn after the discard.");
        }

        [Test]
        public void TwoButchersOfMalakirFight()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Butcher of Malakir"));
            game.Put(1, Real("Butcher of Malakir"));
            var first = game.Put(0, Bear);
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            for (var i = 0; i < 2; i++) game.Put(1, Bear);
            game.Engine.MoveCard(first, ZoneType.Graveyard);
            Settle(game);
            Assert.That(Enumerable.Range(0, 2).Select(p => game.Player(p).Battlefield.Count(c => c.IsCreature)), Is.EqualTo(new[] { 2, 1 }), "Each Butcher was sacrificed first and still triggered for itself.");
        }

        [Test]
        public void DeadeyeNavigatorPairsAgain()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "When this creature enters, you gain 5 life."));
            var navigator = game.Resolve(0, Real("Deadeye Navigator"), "UUCCCC");
            AnswerAll(game);
            for (var i = 1; i <= 2; i++)
            {
                game.GiveMana(0, "UC");
                game.Use(0, bear, "Exile this");
                AnswerAll(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(40 + (5 * i)), navigator.Name);
            }
        }

        [Test]
        public void HangarbackWalkerCountsWhatItHad()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Real("Hangarback Walker"), ZoneType.Hand);
            game.GiveMana(0, "CCCC");
            game.Submit(new CastSpell(0, walker.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That(Counters(walker), Is.EqualTo(2));
            game.Resolve(0, Sorcery("Put three -1/-1 counters on target creature."), "G", On(walker));
            game.ResolveStack();
            Assert.That(game.Named(0, "Thopter").Count, Is.EqualTo(2));
        }

        [Test]
        public void ThaliaBeatsAPaidShockLand()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Thalia, Heretic Cathar"));
            var land = game.Put(1, TestCards.StompingGround, ZoneType.Hand);
            game.Submit(new PlayLand(1, land.InstanceId));
            AnswerAll(game);
            Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
            var basic = game.Put(1, Forest, ZoneType.Graveyard);
            game.Resolve(1, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            Assert.That(basic.IsTapped, Is.False);
        }

        [Test]
        public void ABorrowedElixirGoesToItsOwner()
        {
            var game = new TestGame().Main();
            var elixir = game.Put(1, Real("Elixir of Immortality"));
            var (mine, theirs) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Gain control of target artifact."), "G", On(elixir));
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, elixir.InstanceId));
            game.ResolveStack();
            Assert.That((elixir.Zone, elixir.OwnerId, mine.Zone, theirs.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Library, 1, ZoneType.Library, ZoneType.Graveyard, 45)));
        }

        [Test]
        public void TerastodonGivesElephantsOnlyForWhatWasDestroyed()
        {
            var game = new TestGame().Main();
            var (land, safe) = (game.Put(1, Forest), game.Put(2, RealCards.Card("Safe", "{1}", "Artifact", "Indestructible", null, null)));
            game.Resolve(0, Real("Terastodon"), "GGCCCCCC");
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                game.Choose(0);
            }
            AnswerAll(game);
            Assert.That((land.Zone, safe.Zone, game.Named(1, "Elephant").Count, game.Named(2, "Elephant").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1, 0)));
        }

        [Test]
        public void TreasureNabberKeepsItUntilTheEndOfYourNextTurn()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Treasure Nabber"));
            var stone = game.Put(1, TestCards.MindStone);
            game.Submit(new TapForMana(1, stone.InstanceId));
            game.Pass();
            AnswerAll(game);
            Assert.That((stone.ControllerId, stone.IsTapped), Is.EqualTo((0, true)));
            game.Main(0);
            Assert.That((stone.ControllerId, stone.IsTapped), Is.EqualTo((0, false)));
            game.Main(1);
            Assert.That(stone.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void MerenReturnsOrGives()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Meren of Clan Nel Toth"));
            var bear = game.Put(0, Bear);
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            Settle(game);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((game.Player(0).GetCounters("experience"), bear.Zone), Is.EqualTo((1, ZoneType.Hand)));
        }

        [Test]
        public void TorturedExistenceCannotReturnTheDiscardedCard()
        {
            var game = new TestGame().Main();
            var existence = game.Put(0, Real("Tortured Existence"));
            game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "B");
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, existence.InstanceId)), Is.Not.Null, "The graveyard is empty when the target is chosen.");
        }

        [Test]
        public void OrimsChantLetsThoseWhoAttackAlreadyGoOn()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Bear);
            game.Attack((bear, At(0)));
            game.GiveMana(0, "WW");
            while (game.State.PriorityPlayerId != 0) game.Pass();
            var chant = game.Put(0, Real("Orim's Chant"), ZoneType.Hand);
            game.Submit(new CastSpell(0, chant.InstanceId, targets: new[] { At(1) }));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(game.Options.FindIndex(o => o.Contains("Kick")) is int kick && kick >= 0 ? kick : 0);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Put(1, Instant("Draw a card."), ZoneType.Hand);
            game.GiveMana(1, "GG");
            Assert.That((game.Player(0).Life, game.CountActions<CastSpell>(1)), Is.EqualTo((38, 0)));
        }

        [Test]
        public void BloodMoonTakesTheAbilityToEnterTapped()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Blood Moon"));
            var land = game.Put(0, TestCards.TempleOfMystery, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            Assert.That((land.IsTapped, land.Effective.HasType("Mountain"), land.Name), Is.EqualTo((false, true, "Temple of Mystery")));
            game.Submit(new TapForMana(0, land.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(1));
        }

        [TestCase("{4}{R}{W}{W}", "WCCCC")]
        [TestCase("{R}{G}", "")]
        public void MorophonTakesOffOneManaOfEachColor(string cost, string mana)
        {
            var game = new TestGame().Main();
            var morophon = game.Put(0, Real("Morophon, the Boundless"), ZoneType.Graveyard);
            game.Cast(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(morophon));
            game.PassAround();
            game.Say("Elf");
            var elf = game.Resolve(0, MockDecks.Creature("Large Elf", cost, "Elf", 3, 3), mana);
            Assert.That((elf.Zone, elf.Power), Is.EqualTo((ZoneType.Battlefield, 4)));
        }

        [Test]
        public void ItThatBetraysTakesWhatWasPaid()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("It That Betrays"));
            var bear = game.Put(1, Bear);
            game.Put(1, Creature(1, 1, "Sacrifice a creature: You gain 1 life."));
            Effects(game).CreateTokens(1, Creature(1, 1), 1, false);
            var altar = game.Player(1).Battlefield.First(c => c.Effective.Activated.Count > 0);
            game.Submit(new ActivateAbility(1, altar.InstanceId));
            game.Say("Bear");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((bear.Zone, bear.ControllerId, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 0, 40)));
        }

        [Test]
        public void PatriarchsBiddingAddsUpAllTypes()
        {
            var game = new TestGame(2).Main();
            var (bear, elf, crab) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(1, MockDecks.Creature("E", "{G}", "Elf", 1, 1), ZoneType.Graveyard), game.Put(0, MockDecks.Creature("C", "{G}", "Crab", 1, 1), ZoneType.Graveyard));
            game.Cast(0, Real("Patriarch's Bidding"), "BBCCC");
            game.PassAround();
            game.Say("Elf", "Bear");
            Assert.That(new[] { bear, elf, crab }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard }));
        }

        [TestCase("Destroy all creatures.", 0)]
        [TestCase("Return all creatures to their owners' hands.", 1)]
        public void DourPortMageSeesWhatLeavesWithIt(string text, int drawn)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dour Port-Mage"));
            for (var i = 0; i < 2; i++) Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Sorcery(text), "G");
            game.ResolveStack();
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(drawn));
        }

        [Test]
        public void DeepglowSkateDoublesEachKind()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(bear.InstanceId, "shield", 1);
            game.Resolve(0, Real("Deepglow Skate"), "UCCCC");
            game.Say("Bear");
            AnswerAll(game, 0);
            Assert.That((Counters(bear), bear.GetCounters("shield")), Is.EqualTo((4, 2)));
        }

        [Test]
        public void VoidWinnowerForbidsZeroAndTwo()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Void Winnower"));
            game.GiveMana(1, "GGG");
            var cards = new[] { "{0}", "{G}", "{1}{G}" }.Select(cost => game.Put(1, MockDecks.Card("Cost " + cost, cost, "Artifact"), ZoneType.Hand)).ToList();
            Assert.That(cards.Select(c => ActionRules.GetError(game.State, new CastSpell(1, c.InstanceId)) == null), Is.EqualTo(new[] { false, true, false }));
        }

        [Test]
        public void FieryConfluenceIsThreeSeparateHits()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("If a source would deal damage to you, prevent 1 of that damage."));
            game.GiveMana(0, "RRCC");
            var spell = game.Put(0, Real("Fiery Confluence"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1, 1, 1 }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 34)));
        }

        [Test]
        public void ArchfiendOfDepravityAsksThePlayer()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Archfiend of Depravity"));
            var all = Enumerable.Range(1, 4).Select(i => game.Put(1, MockDecks.Creature("Beast " + i, "{G}", "Beast", 1, 1))).ToList();
            game.AdvanceTo(TurnStep.EndStep);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            AnswerAll(game);
            Assert.That(all.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(2));
        }

        [Test]
        public void CharmingPrinceBringsHomeWhatOthersTook()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Main(1);
            game.Resolve(1, Sorcery("Gain control of target creature."), "G", On(bear));
            game.Main(0);
            game.Cast(0, Real("Charming Prince"), "WC");
            game.PassAround();
            game.Choose(game.Options.FindIndex(o => o.StartsWith("Exile")));
            AnswerAll(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PlatinumAngelKeepsEverybodyInTheGame()
        {
            var game = new TestGame().Main();
            var angel = game.Put(0, Real("Platinum Angel"));
            Effects(game).ChangeLife(0, -50);
            game.Main(1);
            game.Resolve(1, Sorcery("You win the game."), "G");
            Assert.That((game.State.IsGameOver, game.State.LivingPlayers.Count()), Is.EqualTo((false, 4)));
            game.Engine.MoveCard(angel, ZoneType.Graveyard);
            Settle(game);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void AngelsGraceStopsDamageAtOneAndNotLoss()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(3, 3, "Lifelink"));
            game.Resolve(0, Real("Angel's Grace"), "W");
            Effects(game).DealDamage(bear.InstanceId, At(0), 60);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((1, 100)));
            Effects(game).ChangeLife(0, -5);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((-4, false)));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void TreeOfPerditionKeepsItsCountersOutOfTheExchange()
        {
            var game = new TestGame().Main(3);
            var tree = game.Put(0, Real("Tree of Perdition"));
            game.Main(0);
            Effects(game).AddCounters(tree.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Submit(new ActivateAbility(0, tree.InstanceId, 0, new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, tree.Toughness), Is.EqualTo((15, 42)));
        }

        [Test]
        public void MassacreGirlGoesOnAsLongAsCreaturesDie()
        {
            var game = new TestGame().Main();
            var all = Enumerable.Range(1, 4).Select(i => game.Put(1, Creature(i, i))).ToList();
            var large = game.Put(2, Creature(6, 6));
            var girl = game.Resolve(0, Real("Massacre Girl"), "BBCCC");
            game.ResolveStack();
            Assert.That((all.Count(c => c.Zone == ZoneType.Graveyard), large.Toughness, girl.Toughness), Is.EqualTo((4, 1, 4)));
        }

        [Test]
        public void SongOfTheDryadsMakesALandThatKeepsItsName()
        {
            var game = new TestGame().Main();
            var hero = game.Put(1, RealCards.Card("Old Hero", "{G}", "Legendary Creature — Bear", "Flying", "2", "2"));
            game.Resolve(0, Real("Song of the Dryads"), "GCC", On(hero));
            Assert.That((hero.Name, hero.IsCreature, hero.Effective.HasType("Legendary"), hero.Effective.HasType("Forest"), hero.Effective.HasType("Bear"), hero.HasKeyword(Keyword.Flying), hero.Effective.Colors.Count),
                Is.EqualTo(("Old Hero", false, true, true, false, false, 0)));
        }

        [Test]
        public void WoundReflectionCountsLossAndNotTheDifference()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Real("Wound Reflection"));
            Effects(game).ChangeLife(1, -1);
            Effects(game).ChangeLife(1, 6);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((45 - 1 - 2, 40)));
        }

        [Test]
        public void RunawaySteamKinStopsAtThree()
        {
            var game = new TestGame().Main();
            var kin = game.Put(0, Real("Runaway Steam-Kin"));
            Effects(game).AddCounters(kin.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Cast(0, Sorcery("You gain 1 life.", "{R}"), "R");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Submit(new TapForMana(0, kin.InstanceId));
            Assert.That((Counters(kin), game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((0, 3)));
        }

        [Test]
        public void JinGitaxiasLeavesOpponentsWithoutAHand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Jin-Gitaxias, Core Augur"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(7));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(0));
        }

        [Test]
        public void FathomMageDrawsForEachCounter()
        {
            var game = new TestGame().Main();
            var mage = game.Put(0, Real("Fathom Mage"));
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Sorcery("Put three +1/+1 counters on target creature."), "G", On(mage));
            AnswerAll(game);
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(3));
        }

        [Test]
        public void JuriDealsNothingWithNegativePower()
        {
            var game = new TestGame().Main();
            var juri = game.Put(0, Real("Juri, Master of the Revue"));
            game.Resolve(0, Sorcery("Target creature gets -4/-4 until end of turn."), "G", On(juri));
            AnswerAll(game);
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Player(p).Life), Is.All.EqualTo(40));
        }

        [TestCase(true, 2)]
        [TestCase(false, 1)]
        public void ReturnToDustTakesTwoInYourMainPhase(bool isMain, int exiled)
        {
            var game = new TestGame().Main();
            var both = new[] { game.Put(1, Artifact(1)), game.Put(1, Artifact(2)) };
            if (!isMain) game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "WWCC");
            var spell = game.Put(0, Real("Return to Dust"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: both.Select(On).ToArray()));
            AnswerAll(game);
            Assert.That(both.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(exiled));
        }

        [Test]
        public void HostageTakerGivesBackWhatWasNotCast()
        {
            var game = new TestGame().Main();
            var (bear, other) = (game.Put(1, Bear), game.Put(1, Artifact(2)));
            var taker = game.Resolve(0, Real("Hostage Taker"), "UBCC");
            game.Say("Bear");
            AnswerAll(game);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, other.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield)));
            game.Engine.MoveCard(taker, ZoneType.Graveyard);
            Settle(game);
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PortRazerCannotAttackTheSamePlayerTwice()
        {
            var game = new TestGame().Main();
            var razer = game.Put(0, Real("Port Razer"));
            game.Attack((razer, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(LegalActionGenerator.GetPossibleAttacks(game.State, 0).Select(a => a.Target.PlayerId), Is.EquivalentTo(new int?[] { 2, 3 }));
        }

        [Test]
        public void CasualtiesOfWarWaitsWithTriggers()
        {
            var game = new TestGame().Main();
            var (guard, land) = (game.Put(1, Creature(1, 1, "When this creature dies, you gain 1 life for each land you control.")), game.Put(1, Forest));
            game.GiveMana(0, "BBGGCC");
            var spell = game.Put(0, Real("Casualties of War"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1, 3 }, targets: new[] { On(guard), On(land) }));
            game.ResolveStack();
            Assert.That((guard.Zone, land.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 40)));
        }

        [Test]
        public void ProftsMemoryCountsCardsFromBefore()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Draw two cards."), "G");
            game.Resolve(0, Real("Proft's Eidetic Memory"), "UC");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            AnswerAll(game);
            Assert.That(Counters(bear), Is.EqualTo(3), "One card in the draw step, two by the sorcery, and one by the enchantment.");
        }

        [TestCase(2, 0, 1, 0)]
        [TestCase(1, 1, 1, 1)]
        public void BonehoardDracosaurMakesOneOfEach(int lands, int others, int dinosaurs, int treasures)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bonehoard Dracosaur"));
            for (var i = 0; i < lands; i++) game.PutOnTop(0, Forest);
            for (var i = 0; i < others; i++) game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((game.Named(0, "Dinosaur").Count, game.Named(0, "Treasure").Count), Is.EqualTo((dinosaurs, treasures)));
        }

        [Test]
        public void ThousandYearStormCountsCounteredSpellsAndNotCopies()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thousand-Year Storm"));
            var spell = game.Cast(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, TestCards.Counterspell, "UU", On(spell));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.Resolve(0, Instant("You gain 10 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(70));
        }

        [Test]
        public void KozilekCountsTheHandWithoutItself()
        {
            var game = new TestGame().Main();
            while (game.Player(0).Hand.Count > 4) game.Engine.MoveCard(game.Player(0).Hand[0], ZoneType.Graveyard);
            game.Cast(0, RealCards.Card("Kozilek, the Great Distortion", "{8}{C}{C}", "Legendary Creature — Eldrazi",
                "When you cast this spell, if you have fewer than seven cards in hand, draw cards equal to the difference.\nMenace", "12", "12"), "CCCCCCCCCC");
            game.PassAround();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(7));
        }

        [Test]
        public void VraskaWithPaidLifeHasTwoLess()
        {
            var game = new TestGame().Main();
            var vraska = game.Put(0, Real("Vraska, Betrayal's Sting"), ZoneType.Hand);
            game.GiveMana(0, "BCCCC");
            game.Submit(new CastSpell(0, vraska.InstanceId, phyrexianPaidWithLife: 1));
            game.ResolveStack();
            Assert.That((vraska.GetCounters(CounterType.Loyalty), game.Player(0).Life), Is.EqualTo((4, 38)));
        }

        [Test]
        public void MiirymCopiesALegendOnlyOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Miirym, Sentinel Wyrm"));
            game.Resolve(0, RealCards.Card("Old Dragon", "{R}", "Legendary Creature — Dragon", "", "4", "4"), "R");
            game.ResolveStack();
            Assert.That(game.Named(0, "Old Dragon").Select(c => (c.IsToken, c.Effective.HasType("Legendary"))), Is.EquivalentTo(new[] { (false, true), (true, false) }));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// What happens when real cards meet each other. What is expected comes from the official rules and rulings, and where the
    /// order in which cards came into play must not matter, both orders are tried.
    /// </summary>
    public sealed class CardInteractionTests
    {
        private static TestGame Game() => new TestGame(2).Main();

        private static string Types(CardInstance card) => string.Join(" ", card.Effective.Types.OrderBy(t => t));

        private static string Mana(CardInstance card) =>
            string.Concat(card.Effective.ManaOptions.SelectMany(o => o.Produces).Distinct().OrderBy(c => c));

        private static string Size(CardInstance card) => card.Power + "/" + card.Toughness;

        private static int Tokens(TestGame game, int player) => game.Player(player).Battlefield.Count(c => c.IsToken);

        /// <summary>Lets everything resolve. Player 1 is the target wherever one is asked for.</summary>
        private static void Settle(TestGame game)
        {
            for (var i = 0; i < 300 && !game.State.IsGameOver && (game.State.Stack.Count > 0 || game.State.Decision == DecisionType.Choice); i++)
            {
                if (game.State.Decision != DecisionType.Choice) game.Pass();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Type == ChoiceType.Target ? game.Options.IndexOf("P1") : 0));
            }
        }

        /// <summary>Puts two cards into play, in either order, and gives them back in the order they are named here.</summary>
        private static (CardInstance, CardInstance) PutBoth(TestGame game, (int Player, string Name) one, (int Player, string Name) two, bool isTurnedAround)
        {
            if (!isTurnedAround) return (game.Put(one.Player, Real(one.Name)), game.Put(two.Player, Real(two.Name)));
            var second = game.Put(two.Player, Real(two.Name));
            return (game.Put(one.Player, Real(one.Name)), second);
        }

        // ---------------------------------------------------------------- Lands that become something else

        [Test]
        public void BloodMoonMakesNonbasicLandsMountainsAndNothingElse()
        {
            var game = Game();
            var tower = game.Put(0, Real("Command Tower"));
            var seat = game.Put(0, Real("Seat of the Synod"));
            var fountain = game.Put(0, Real("Hallowed Fountain"));
            var forest = game.Put(0, Real("Forest"));
            var moon = game.Put(1, Real("Blood Moon"));

            Assert.That((Types(tower), Mana(tower), tower.Effective.Activated.Count), Is.EqualTo(("Land Mountain", "R", 0)));
            Assert.That((Types(seat), Mana(seat)), Is.EqualTo(("Artifact Land Mountain", "R")));
            Assert.That((Types(fountain), Mana(fountain)), Is.EqualTo(("Land Mountain", "R")));
            Assert.That((Types(forest), Mana(forest)), Is.EqualTo(("Basic Forest Land", "G")));

            game.Engine.MoveCard(moon, ZoneType.Graveyard);
            Assert.That((Types(tower), Types(fountain), Mana(fountain)), Is.EqualTo(("Land", "Island Land Plains", "WU")));
        }

        [Test]
        public void UrborgIsOnlyAMountainUnderBloodMoon([Values] bool isMoonFirst)
        {
            var game = Game();
            var (urborg, _) = PutBoth(game, (0, "Urborg, Tomb of Yawgmoth"), (1, "Blood Moon"), isMoonFirst);
            var forest = game.Put(0, Real("Forest"));

            Assert.That((Types(urborg), Mana(urborg)), Is.EqualTo(("Land Legendary Mountain", "R")));
            Assert.That(Mana(forest), Is.EqualTo("G"));
        }

        [Test]
        public void BetweenBloodMoonAndADryadTheNewerOneCounts([Values] bool isMoonFirst)
        {
            var game = Game();
            PutBoth(game, (0, "Dryad of the Ilysian Grove"), (1, "Blood Moon"), isMoonFirst);

            Assert.That(Mana(game.Put(0, Real("Command Tower"))), Is.EqualTo(isMoonFirst ? "WUBRG" : "R"));
        }

        [Test]
        public void AshayasCreaturesAreLandsForEveryOtherEffect([Values] bool isAshayaFirst)
        {
            var game = Game();
            PutBoth(game, (0, "Dryad of the Ilysian Grove"), (0, "Ashaya, Soul of the Wild"), isAshayaFirst);
            var bears = game.Put(0, Real("Grizzly Bears"));

            Assert.That((bears.IsCreature, bears.Effective.HasType("Land")), Is.EqualTo((true, true)));
            Assert.That(Mana(bears).Length, Is.EqualTo(5));
        }

        [Test]
        public void AshayasCreaturesAreMountainsUnderBloodMoon([Values] bool isMoonFirst)
        {
            var game = Game();
            var (ashaya, _) = PutBoth(game, (0, "Ashaya, Soul of the Wild"), (0, "Blood Moon"), isMoonFirst);
            var elves = game.Put(0, Real("Llanowar Elves"));

            Assert.That((Types(elves), Mana(elves)), Is.EqualTo(("Creature Druid Elf Land Mountain", "R")));
            // Without its ability Ashaya's power and toughness are 0, but nobody checks that before the next action.
            Assert.That(Size(ashaya), Is.EqualTo("0/0"));
        }

        [Test]
        public void SongOfTheDryadsEndsBloodMoon()
        {
            var game = Game();
            var moon = game.Put(1, Real("Blood Moon"));
            var tower = game.Put(0, Real("Command Tower"));
            var song = game.Put(0, Real("Song of the Dryads"));
            song.AttachedToId = moon.InstanceId;
            game.State.Touch();

            Assert.That((Types(moon), Mana(moon), Types(tower)), Is.EqualTo(("Forest Land", "G", "Land")));
        }

        [Test]
        public void SongOfTheDryadsLeavesNothingOfACreature()
        {
            var game = Game();
            var norn = game.Put(1, Real("Elesh Norn, Grand Cenobite"));
            game.Resolve(0, Real("Song of the Dryads"), "GGG", TestGame.On(norn));

            Assert.That((Types(norn), Mana(norn)), Is.EqualTo(("Forest Land Legendary", "G")));
            Assert.That((norn.Effective.Colors.Count, norn.Effective.Keywords.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public void SpreadingSeasOnUrborgEndsItsEffect()
        {
            var game = Game();
            var urborg = game.Put(1, Real("Urborg, Tomb of Yawgmoth"));
            var forest = game.Put(1, Real("Forest"));
            Assert.That(Mana(forest), Is.EqualTo("BG"));

            game.Resolve(0, Real("Spreading Seas"), "UU", TestGame.On(urborg));
            Assert.That((Types(urborg), Mana(urborg), Mana(forest)), Is.EqualTo(("Island Land Legendary", "U", "G")));
        }

        // ---------------------------------------------------------------- Abilities, power and toughness

        [Test]
        public void HumilityStopsWhatOtherCreaturesGiveButNotEnchantments([Values] bool isHumilityFirst)
        {
            var game = Game();
            var (norn, _) = PutBoth(game, (0, "Elesh Norn, Grand Cenobite"), (0, "Humility"), isHumilityFirst);
            var bears = game.Put(0, Real("Grizzly Bears"));
            Assert.That((Size(norn), Size(bears), norn.HasKeyword(Keyword.Vigilance)), Is.EqualTo(("1/1", "1/1", false)));

            Effects(game).AddCounters(bears.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Put(0, Real("Glorious Anthem"));
            Assert.That((Size(norn), Size(bears)), Is.EqualTo(("2/2", "3/3")));
        }

        [Test]
        public void ALordSeesTypesThatAnotherCardGives([Values] bool isLordFirst)
        {
            var game = Game();
            CardInstance adaptation;
            (adaptation, _) = PutBoth(game, (0, "Arcane Adaptation"), (0, "Elvish Archdruid"), isLordFirst);
            adaptation.ChosenType = "Elf";
            game.State.Touch();

            Assert.That(Size(game.Put(0, Real("Grizzly Bears"))), Is.EqualTo("3/3"));
        }

        [Test]
        public void ALandWithEveryCreatureTypeGetsWhatALordGives()
        {
            var game = Game();
            game.Put(0, Real("Elvish Archdruid"));
            var mutavault = game.Put(0, Real("Mutavault"));
            game.GiveMana(0, "C");
            game.Use(0, mutavault, "becomes a 2/2");
            Settle(game);

            Assert.That(Size(mutavault), Is.EqualTo("3/3"));
        }

        [Test]
        public void ACloneOfAnAnimatedLandIsOnlyALand()
        {
            var game = Game();
            var mutavault = game.Put(0, Real("Mutavault"));
            game.GiveMana(0, "C");
            game.Use(0, mutavault, "becomes a 2/2");
            Settle(game);
            var clone = game.Resolve(0, Real("Clone"), "UUUU");
            game.Choose(0);

            Assert.That((clone.Zone, Types(clone)), Is.EqualTo((ZoneType.Battlefield, "Land")));
        }

        [Test]
        public void AnAbilityThatIsGivenToACreatureWorksForOthers()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var elves = game.Put(0, Real("Llanowar Elves"));
            var crown = Aura("Enchant creature\nEnchanted creature has \"Other creatures you control get +1/+1.\"");
            var aura = game.Resolve(0, crown, "G", TestGame.On(bears));
            Assert.That((Size(bears), Size(elves)), Is.EqualTo(("2/2", "2/2")));

            // What gives the ability has to go first, because the ability depends on it.
            game.Engine.MoveCard(aura, ZoneType.Graveyard);
            Assert.That(Size(elves), Is.EqualTo("1/1"));
        }

        [Test]
        public void ArchetypeOfImaginationWinsOverAFlyingCounter()
        {
            var game = Game();
            var avenger = game.Put(1, Real("Peregrine Drake"));
            game.Put(0, Real("Archetype of Imagination"));
            Effects(game).AddCounters(avenger.InstanceId, "flying", 1);

            Assert.That(avenger.HasKeyword(Keyword.Flying), Is.False);
        }

        [Test]
        public void TheReasonsForWhatACardIsAreListedInTheOrderTheyApply()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var anthem = game.Put(0, Real("Glorious Anthem"));
            var humility = game.Put(0, Real("Humility"));
            Assert.That(Size(bears), Is.EqualTo("2/2"));

            var changes = LayerSystem.Explain(game.State, bears);
            Assert.That(changes.Select(c => c.Source).Distinct(), Is.EqualTo(new[] { humility, anthem }));
            Assert.That(changes.Where(c => c.SetsStats).Select(c => c.Source), Is.EqualTo(new[] { humility }));
            Assert.That(changes.Last().After.Power, Is.EqualTo(2));
            Assert.That(Size(bears), Is.EqualTo("2/2"));
        }

        // ---------------------------------------------------------------- Triggers

        [Test]
        public void CreaturesThatDieTogetherSeeEachOtherDie()
        {
            var game = Game();
            game.Put(0, Real("Blood Artist"));
            game.Put(0, Real("Grizzly Bears"));
            game.Put(1, Real("Grizzly Bears"));
            game.Resolve(0, Real("Wrath of God"), "WWWW");
            Settle(game);

            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 37)));
        }

        [Test]
        public void MikaeusReturnsCreaturesThatDiedWithIt()
        {
            var game = Game();
            game.Put(0, Real("Mikaeus, the Unhallowed"));
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Real("Wrath of God"), "WWWW");
            Settle(game);

            Assert.That((bears.Zone, bears.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void EffectsThatRepeatTriggersAddUp()
        {
            var game = Game();
            game.Put(0, Real("Panharmonicon"));
            game.Put(0, Real("Yarok, the Desecrated"));
            game.Put(0, Real("Soul Warden"));
            game.Resolve(0, Real("Grizzly Bears"), "GG");
            Settle(game);

            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void EleshNornStopsOnlyTheTriggersOfOpponents()
        {
            var game = Game();
            game.Put(0, Real("Elesh Norn, Mother of Machines"));
            game.Put(0, Real("Soul Warden"));
            game.Put(1, Real("Soul Warden"));
            game.Resolve(0, Real("Grizzly Bears"), "GG");
            Settle(game);

            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 40)));
        }

        [Test]
        public void ACreatureWithoutAbilitiesDoesNotTrigger()
        {
            var game = Game();
            game.Put(0, Real("Humility"));
            game.Put(0, Real("Blood Artist"));
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(bears));
            Settle(game);

            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void AGodThatIsNoCreatureDoesNotCountAsOneEntering()
        {
            var game = Game();
            game.Put(0, Real("Soul Warden"));
            game.Resolve(0, Real("Purphoros, God of the Forge"), "RRRR");
            Settle(game);

            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void ACreatureThatIsGoneStillDealsDamageForItsLastPower()
        {
            var game = Game();
            game.Put(0, Real("Warstorm Surge"));
            var bears = game.Resolve(0, Real("Grizzly Bears"), "GG");
            game.Choose(ChoiceType.Target, "P1");
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(bears));
            Settle(game);

            Assert.That((bears.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        // ---------------------------------------------------------------- Replacement effects

        [TestCase("Rest in Peace", 40)]
        [TestCase("Leyline of the Void", 41)]
        public void ATokenIsNoCardSoOnlySomeCardsKeepItFromDying(string hate, int life)
        {
            var game = Game();
            game.Put(1, Real(hate));
            game.Put(0, Real("Blood Artist"));
            game.Resolve(0, Real("Raise the Alarm"), "WW");
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(game.Player(0).Battlefield.First(c => c.IsToken)));
            Settle(game);

            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [TestCase("Rest in Peace")]
        [TestCase("Leyline of the Void")]
        public void ACreatureCardThatIsExiledInsteadDoesNotDieForOthersEither(string hate)
        {
            var game = Game();
            game.Put(1, Real(hate));
            game.Put(0, Real("Blood Artist"));
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(bears));
            Settle(game);

            Assert.That((bears.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 40)));
        }

        [Test]
        public void VorinclexHalvesTheCountersThatAnOpponentsPermanentEntersWith()
        {
            // The controller of the entering permanent puts them on it, also in the turn of somebody else (122.6a).
            var game = Game();
            game.Put(0, Real("Vorinclex, Monstrous Raider"));

            Assert.That(game.Put(1, Real("Ugin, the Ineffable")).Loyalty, Is.EqualTo(2));
            Assert.That(game.Put(0, Real("Ugin, the Ineffable")).Loyalty, Is.EqualTo(8));
        }

        [Test]
        public void TwoDoublersOfTokensMakeFourTimesAsMany()
        {
            var game = Game();
            game.Put(0, Real("Doubling Season"));
            game.Put(0, Real("Parallel Lives"));
            game.Resolve(0, Real("Raise the Alarm"), "WW");

            Assert.That(Tokens(game, 0), Is.EqualTo(8));
        }

        [Test]
        public void ThePlayerWhoIsHurtGetsTheBetterOrderOfMoreDamage()
        {
            // Three times 3, and then 2 more, is less than three times 5.
            var game = Game();
            game.Put(0, Real("Torbran, Thane of Red Fell"));
            game.Put(0, Real("Fiery Emancipation"));
            game.Resolve(0, Real("Lightning Bolt"), "R", GameTarget.Player(1));

            Assert.That(game.Player(1).Life, Is.EqualTo(29));
        }

        [Test]
        public void ALandThatLosesItsAbilitiesEntersUntapped()
        {
            // The land would have no ability on the battlefield, so there is nothing that taps it or asks for life (614.12).
            var game = Game();
            game.Put(1, Real("Blood Moon"));
            foreach (var name in new[] { "Temple of Mystery", "Hallowed Fountain" })
            {
                var land = game.Put(0, Real(name), ZoneType.Hand);
                game.Player(0).LandsPlayedThisTurn = 0;
                game.Submit(new PlayLand(0, land.InstanceId));
                Assert.That((land.IsTapped, game.State.Stack.Count, game.State.Decision), Is.EqualTo((false, 0, DecisionType.Priority)), name);
            }
        }

        [Test]
        public void ACreatureThatLosesItsAbilitiesEntersWithoutItsCounters()
        {
            var game = Game();
            game.Put(1, Real("Humility"));
            var ballista = game.Put(0, Real("Walking Ballista"), ZoneType.Hand);
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, ballista.InstanceId, x: 2));
            game.PassAround();

            Assert.That((Size(ballista), ballista.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(("1/1", 0)));
        }

        // ---------------------------------------------------------------- Copies, control and blinking

        [Test]
        public void ThespiansStageThatCopiesDarkDepthsHasNoIce()
        {
            var game = Game();
            var stage = game.Put(0, Real("Thespian's Stage"));
            var depths = game.Put(0, Real("Dark Depths"));
            Effects(game).AddCounters(depths.InstanceId, "ice", 10 - depths.GetCounters("ice"));
            game.GiveMana(0, "GG");
            game.Use(0, stage, "becomes a copy", TestGame.On(depths));
            // Both are legendary. The new one is kept.
            for (var i = 0; i < 20 && game.State.Decision != DecisionType.Choice; i++) game.Pass();
            game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == stage.InstanceId)));
            Settle(game);

            Assert.That((depths.Zone, stage.Zone, Tokens(game, 0)), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ACopyOfDarkDepthsThatEntersHasIce()
        {
            var game = Game();
            game.Put(1, Real("Dark Depths"));
            var vesuva = game.Put(0, Real("Vesuva"), ZoneType.Hand);
            game.Submit(new PlayLand(0, vesuva.InstanceId));
            game.Choose(0);

            Assert.That((vesuva.Name, vesuva.GetCounters("ice"), vesuva.IsTapped), Is.EqualTo(("Dark Depths", 10, true)));
        }

        [Test]
        public void ASparkDoubleOfALegendStaysNextToIt()
        {
            var game = Game();
            var norn = game.Put(0, Real("Elesh Norn, Grand Cenobite"));
            var copy = game.Resolve(0, Real("Spark Double"), "UUUU");
            game.Choose(0);

            Assert.That((norn.Zone, copy.Zone, Size(copy), Size(norn)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, "7/10", "6/9")));
        }

        [Test]
        public void WhoGetsABorrowedCreatureBackDependsOnHowItIsReturned()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            game.Resolve(0, Real("Control Magic"), "UUUU", TestGame.On(bears));
            // Cloudshift returns it "under your control".
            game.Resolve(0, Real("Cloudshift"), "W", TestGame.On(bears));
            Assert.That((bears.ControllerId, game.Player(0).Graveyard.Any(c => c.Name == "Control Magic")), Is.EqualTo((0, true)));

            var elves = game.Put(1, Real("Llanowar Elves"));
            game.Resolve(0, Real("Control Magic"), "UUUU", TestGame.On(elves));
            // Ephemerate returns it under its owner's control.
            game.Resolve(0, Real("Ephemerate"), "W", TestGame.On(elves));
            Assert.That(elves.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void HomewardPathIsNewerThanControlMagic()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            game.Resolve(0, Real("Control Magic"), "UUUU", TestGame.On(bears));
            var path = game.Put(1, Real("Homeward Path"));
            game.Pass();
            game.Use(1, path, "gains control");
            Settle(game);

            Assert.That(bears.ControllerId, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Counting what is there

        [TestCase(4, 40)]
        [TestCase(5, 37)]
        public void ValakutDoesNotCountTheMountainThatEnters(int others, int life)
        {
            var game = Game();
            game.Put(0, Real("Valakut, the Molten Pinnacle"));
            for (var i = 0; i < others; i++) game.Put(0, Real("Mountain"));
            game.Submit(new PlayLand(0, game.Put(0, Real("Mountain"), ZoneType.Hand).InstanceId));
            Settle(game);

            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [Test]
        public void CardsThatTakeDrawsAlsoGetWhatOtherCardsMakeOfThem()
        {
            // Every card that Notion Thief takes is a draw of its controller: twice as many with the Archive, and 2 life each.
            var game = Game();
            game.Put(0, Real("Notion Thief"));
            game.Put(0, Real("Alhammarret's Archive"));
            game.Resolve(0, Real("Wheel of Fortune"), "RRR");
            Settle(game);

            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((28, 0)));
        }

        [Test]
        public void PersistAndUndyingReturnACreatureOnlyOnce()
        {
            var game = Game();
            game.Put(0, Real("Mikaeus, the Unhallowed"));
            var finks = game.Put(0, Real("Kitchen Finks"));
            game.Resolve(0, Real("Doom Blade"), "BB", TestGame.On(finks));
            Settle(game);

            Assert.That((finks.Zone, finks.GetCounters(CounterType.PlusOnePlusOne) + finks.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ProtectionTakesAwayTheAuraThatControlsTheCreature()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            var aura = game.Resolve(0, Real("Control Magic"), "UUUU", TestGame.On(bears));
            var sword = game.Put(0, Real("Sword of Fire and Ice"));
            game.GiveMana(0, "CC");
            game.Use(0, sword, "Equip", TestGame.On(bears));
            Settle(game);

            Assert.That((aura.Zone, bears.ControllerId, sword.AttachedToId), Is.EqualTo((ZoneType.Graveyard, 1, (int?)bears.InstanceId)));
        }

        // ---------------------------------------------------------------- Blocks that have to be made

        [Test]
        public void EverybodyWhoCanHasToBlockACreatureWithLure()
        {
            var game = Game();
            var lured = game.Put(0, Real("Grizzly Bears"));
            var other = game.Put(0, Real("Llanowar Elves"));
            game.Resolve(0, Real("Lure"), "GGG", TestGame.On(lured));
            var (one, two, tapped) = (game.Put(1, Real("Grizzly Bears")), game.Put(1, Real("Llanowar Elves")), game.Put(1, Real("Grizzly Bears")));
            tapped.IsTapped = true;
            game.Attack((lured, GameTarget.Player(1)), (other, GameTarget.Player(1)));
            game.PassAround();

            BlockDeclaration Block(CardInstance blocker, CardInstance attacker) => new BlockDeclaration(blocker.InstanceId, attacker.InstanceId);
            game.AssertRejected(new DeclareBlockers(1), "has to block Grizzly Bears");
            game.AssertRejected(new DeclareBlockers(1, Block(one, lured), Block(two, other)), "has to block Grizzly Bears");
            var smallest = LegalActionGenerator.GetSmallestBlock(game.State, 1);
            Assert.That(smallest.Blocks.Select(b => (b.BlockerId, b.AttackerId)), Is.EquivalentTo(new[] { (one.InstanceId, lured.InstanceId), (two.InstanceId, lured.InstanceId) }));
            game.Submit(smallest);
        }

        [Test]
        public void LureWithMenaceNeedsTwoBlockers([Values(1, 2)] int blockers)
        {
            var game = Game();
            var lured = game.Put(0, Creature(2, 2, "Menace"));
            game.Resolve(0, Real("Lure"), "GGG", TestGame.On(lured));
            for (var i = 0; i < blockers; i++) game.Put(1, Real("Grizzly Bears"));
            game.Attack((lured, GameTarget.Player(1)));
            game.PassAround();

            // One creature alone cannot block it, so nothing has to be done.
            Assert.That(LegalActionGenerator.GetSmallestBlock(game.State, 1).Blocks.Count, Is.EqualTo(blockers == 1 ? 0 : 2));
        }

        [Test]
        public void OneBlockerIsEnoughForACreatureThatMustBeBlocked()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Real("Joraga Invocation"), "GGGGGG");
            game.Put(1, Real("Llanowar Elves"));
            game.Put(1, Real("Grizzly Bears"));
            game.Attack((bears, GameTarget.Player(1)));
            game.PassAround();

            game.AssertRejected(new DeclareBlockers(1), "Grizzly Bears has to be blocked.");
            var smallest = LegalActionGenerator.GetSmallestBlock(game.State, 1);
            Assert.That(smallest.Blocks.Count, Is.EqualTo(1));
            game.Submit(smallest);
        }

        // ---------------------------------------------------------------- Damage

        [Test]
        public void PariahTakesTheDamageOfItsOwner()
        {
            var game = Game();
            var wall = game.Put(0, Creature(0, 7));
            game.Resolve(0, Real("Pariah"), "WWW", TestGame.On(wall));
            game.Resolve(0, Real("Lightning Bolt"), "R", GameTarget.Player(0));

            Assert.That((game.Player(0).Life, wall.DamageMarked), Is.EqualTo((40, 3)));
        }

        [Test]
        public void PariahOnTheAttackerTurnsItsDamageAround()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Put(1, Real("Pariah")).AttachedToId = bears.InstanceId;
            game.State.Touch();
            game.Fight(bears, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain);

            Assert.That((game.Player(1).Life, bears.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void PalisadeGiantAlsoTakesTheDamageOfOtherPermanents()
        {
            var game = Game();
            var giant = game.Put(0, Real("Palisade Giant"));
            game.Put(0, Real("Grizzly Bears"));
            game.Put(0, Real("Llanowar Elves"));
            // Once for each creature on the battlefield: the giant, the bears and the elves.
            game.Resolve(0, Sorcery("~ deals 1 damage to each creature."), "G");

            Assert.That((giant.DamageMarked, game.Player(0).Battlefield.Count(c => c.IsCreature)), Is.EqualTo((3, 3)));
        }

        [Test]
        public void TwoGiantsDoNotPassDamageOnForever()
        {
            var game = Game();
            var giants = new[] { game.Put(0, Real("Palisade Giant")), game.Put(0, Real("Palisade Giant")) };
            game.Resolve(0, Real("Lightning Bolt"), "R", GameTarget.Player(0));
            // The one that is chosen first hands it on to the other one, so the player chooses which one keeps it.
            var ask = game.State.PendingChoice;
            Assert.That((ask.Type, ask.PlayerId, ask.Prompt), Is.EqualTo((ChoiceType.InsteadOfDamage, 0, "Lightning Bolt would deal 3 damage to you. What happens?")));
            Assert.That(ask.Options.Select(o => (o.Label, o.CardId.Value)), Is.EquivalentTo(giants.Select(g => ("Palisade Giant takes it instead", g.InstanceId))));
            game.Choose(ask.Options.ToList().FindIndex(o => o.CardId == giants[1].InstanceId));

            Assert.That((game.Player(0).Life, giants[0].DamageMarked, giants[1].DamageMarked), Is.EqualTo((40, 0, 3)));
        }

        [Test]
        public void DoranMakesToughnessCount()
        {
            var game = Game();
            game.Put(1, Real("Doran, the Siege Tower"));
            var wall = game.Put(0, Creature(1, 4));
            game.Fight(wall, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain);

            Assert.That((game.Player(1).Life, wall.Power), Is.EqualTo((36, 1)));
        }

        // ---------------------------------------------------------------- Power that changes places with toughness

        [Test]
        public void SwitchingComesAfterEverythingElse()
        {
            var game = Game();
            var wall = game.Put(0, Creature(1, 4));
            game.Resolve(0, Real("Inside Out"), "UU", TestGame.On(wall));
            Assert.That(Size(wall), Is.EqualTo("4/1"));

            // +0/+1 from a later effect still raises what was the toughness, and that is the power now (613.4d).
            game.Resolve(0, Instant("Target creature gets +0/+1 until end of turn."), "G", TestGame.On(wall));
            Assert.That(Size(wall), Is.EqualTo("5/1"));
            game.Resolve(0, Real("Inside Out"), "UU", TestGame.On(wall));
            Assert.That(Size(wall), Is.EqualTo("1/5"));
        }

        // ---------------------------------------------------------------- Turns that end early or never begin

        [Test]
        public void TimeStopExilesTheStackAndTheTurnIsOver()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Real("Giant Growth"), "G", TestGame.On(bears));
            var bolt = game.Cast(0, Real("Lightning Bolt"), "R", GameTarget.Player(1));
            game.Pass();
            var stop = game.Put(1, Real("Time Stop"), ZoneType.Hand);
            game.GiveMana(1, "UUUUUU");
            game.Submit(new CastSpell(1, stop.InstanceId));
            game.PassAround();
            for (var i = 0; i < 20 && game.State.Decision == DecisionType.Choice; i++) game.Choose(0);

            Assert.That((bolt.Zone, stop.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 40)));
            Assert.That((game.State.ActivePlayerId, game.State.Step, Size(bears)), Is.EqualTo((1, TurnStep.Upkeep, "2/2")));
        }

        [Test]
        public void ATurnThatEndsInCombatDealsNoDamage()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var sundial = game.Put(0, Real("Sundial of the Infinite"));
            game.Attack((bears, GameTarget.Player(1)));
            game.GiveMana(0, "C");
            game.Use(0, sundial, "End the turn");
            game.PassAround();
            for (var i = 0; i < 20 && game.State.Decision == DecisionType.Choice; i++) game.Choose(0);

            Assert.That((game.State.ActivePlayerId, game.Player(1).Life, game.State.Combat), Is.EqualTo((1, 40, (CombatState)null)));
        }

        [Test]
        public void SundialPutsOffWhatHappensAtTheNextEndStep()
        {
            // "At the beginning of the next end step" waits, because this turn has no end step any more. It happens in the next one.
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            game.Resolve(0, Sorcery("Target creature gains haste until end of turn. Sacrifice it at the beginning of the next end step."), "G", TestGame.On(bears));
            var sundial = game.Put(0, Real("Sundial of the Infinite"));
            game.GiveMana(0, "C");
            game.Use(0, sundial, "End the turn");
            game.PassAround();
            for (var i = 0; i < 20 && game.State.Decision == DecisionType.Choice; i++) game.Choose(0);
            Assert.That((game.State.ActivePlayerId, bears.Zone), Is.EqualTo((1, ZoneType.Battlefield)));

            game.AdvanceTo(TurnStep.EndStep);
            Settle(game);
            Assert.That(bears.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void StasisLeavesEverythingTapped()
        {
            var game = Game();
            game.Put(0, Real("Stasis"));
            var forest = game.Put(1, Real("Forest"));
            forest.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);

            Assert.That(forest.IsTapped, Is.True);
        }

        [Test]
        public void ASkippedTurnDoesNotBegin()
        {
            var game = Game();
            game.Resolve(0, Real("Meditate"), "UUU");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var turns = game.Player(0).TurnsTaken;
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.AdvanceTo(TurnStep.Upkeep);

            // Player 1 has two turns in a row, and then it is player 0's turn again.
            Assert.That((game.State.ActivePlayerId, game.Player(0).TurnsTaken), Is.EqualTo((1, turns)));
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void StrangleholdTakesAwayExtraTurnsOfOpponents()
        {
            var game = Game();
            game.Put(1, Real("Stranglehold"));
            game.Resolve(0, Real("Time Walk"), "UU");
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.AdvanceTo(TurnStep.Upkeep);

            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void StonehornDignitaryTakesAwayOneCombatPhase()
        {
            var game = Game();
            game.Put(1, Real("Grizzly Bears"));
            game.Resolve(0, Real("Stonehorn Dignitary"), "WWWW");
            Settle(game);
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That(game.Engine.Log, Has.Some.Contains("P1 skips it"));

            game.AdvanceTo(TurnStep.EndStep, 1);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
        }

        // ---------------------------------------------------------------- Effects that last as long as something else

        [Test]
        public void SowerGivesTheCreatureBackWhenItLeaves()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            var sower = game.Resolve(0, Real("Sower of Temptation"), "UUUU");
            game.Choose(ChoiceType.Target, "Grizzly Bears");
            game.ResolveStack();
            Assert.That(bears.ControllerId, Is.EqualTo(0));

            game.Resolve(0, Real("Doom Blade"), "BB", TestGame.On(sower));
            Assert.That(bears.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void SowerThatIsAlreadyGoneTakesNothing()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            var sower = game.Resolve(0, Real("Sower of Temptation"), "UUUU");
            game.Choose(ChoiceType.Target, "Grizzly Bears");
            game.Resolve(0, Real("Doom Blade"), "BB", TestGame.On(sower));
            game.ResolveStack();

            Assert.That((sower.Zone, bears.ControllerId), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [TestCase("Leave it tapped", 0)]
        [TestCase("Untap it", 1)]
        public void RubiniaKeepsTheCreatureWhileSheStaysTapped(string answer, int controller)
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            var rubinia = game.Put(0, Real("Rubinia Soulsinger"));
            game.Use(0, rubinia, "Gain control", TestGame.On(bears));
            game.PassAround();
            Assert.That(bears.ControllerId, Is.EqualTo(0));

            game.AdvanceTo(TurnStep.EndStep, 1);
            for (var i = 0; i < 20 && game.State.PendingChoice?.Prompt.StartsWith("Untap") != true; i++)
            {
                if (game.State.Decision == DecisionType.Choice) game.Choose(0);
                else game.Pass();
            }
            game.Say(answer);
            Assert.That((game.State.ActivePlayerId, bears.ControllerId, rubinia.IsTapped), Is.EqualTo((0, controller, controller == 0)));
        }

        // ---------------------------------------------------------------- Counters

        [Test]
        public void SolemnityLetsAPersistentCreatureReturnEveryTime()
        {
            var game = Game();
            game.Put(0, Real("Solemnity"));
            var finks = game.Put(0, Real("Kitchen Finks"));
            for (var i = 1; i <= 3; i++)
            {
                game.Resolve(0, Real("Doom Blade"), "BB", TestGame.On(finks));
                Settle(game);
                Assert.That((finks.Zone, Size(finks), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, "3/2", 40 + 2 * i)));
            }
        }

        [Test]
        public void DarkDepthsUnderSolemnityWakesUpAtOnce()
        {
            var game = Game();
            game.Put(0, Real("Solemnity"));
            game.Submit(new PlayLand(0, game.Put(0, Real("Dark Depths"), ZoneType.Hand).InstanceId));
            Settle(game);

            Assert.That(Tokens(game, 0), Is.EqualTo(1));
        }

        [Test]
        public void NothingIsPaidForMysticRemoraUnderSolemnity()
        {
            var game = Game();
            game.Put(0, Real("Solemnity"));
            var remora = game.Put(0, Real("Mystic Remora"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep);
            game.ResolveStack();
            Assert.That((remora.Zone, remora.GetCounters("age")), Is.EqualTo((ZoneType.Battlefield, 0)));
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void SolemnityDoesNotTouchPlaneswalkers()
        {
            var game = Game();
            game.Put(0, Real("Solemnity"));
            Assert.That(game.Put(0, Real("Ugin, the Ineffable")).Loyalty, Is.EqualTo(4));
        }

        [Test]
        public void MeliraStopsPoisonAndCountersThatMakeCreaturesSmaller()
        {
            var game = Game();
            game.Put(1, Real("Melira, Sylvok Outcast"));
            var bears = game.Put(1, Real("Grizzly Bears"));
            Effects(game).AddPoison(1, 3);
            Effects(game).AddCounters(bears.InstanceId, CounterType.MinusOneMinusOne, 1);
            Effects(game).AddCounters(bears.InstanceId, CounterType.PlusOnePlusOne, 1);

            Assert.That((game.Player(1).PoisonCounters, Size(bears)), Is.EqualTo((0, "3/3")));
        }

        [Test]
        public void WindingConstrictorAddsOneOfEachKindAlsoForPlayers()
        {
            var game = Game();
            var snake = game.Put(0, Real("Winding Constrictor"));
            Effects(game).AddCounters(snake.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddPlayerCounters(0, "energy", 2);
            Effects(game).AddPlayerCounters(1, "energy", 2);

            Assert.That((snake.GetCounters(CounterType.PlusOnePlusOne), game.Player(0).Counters["energy"], game.Player(1).Counters["energy"]), Is.EqualTo((2, 3, 2)));
        }
    }
}

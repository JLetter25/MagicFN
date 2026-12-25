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
    }
}

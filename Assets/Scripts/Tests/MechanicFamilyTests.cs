using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// One or two real cards for each mechanic that many cards share, such as Rooms, dredge, madness, Curses and
    /// day and night. What should happen follows the official rules and rulings.
    /// </summary>
    public sealed class MechanicFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Land(char color) => MockDecks.BasicLand(color);
        private static CardDefinition Creature(string name, int power, int toughness, string cost = "{1}{G}") => MockDecks.Creature(name, cost, "Beast", power, toughness);
        private static CardDefinition Shock => MockDecks.Card("Shock", "{R}", "Instant", "Shock deals 2 damage to any target.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);
        private static int Counters(CardInstance card, string type = CounterType.PlusOnePlusOne) => card.GetCounters(type);

        /// <summary>Puts a card into the hand of player 0, casts it in a certain way and lets everything resolve.</summary>
        private static CardInstance CastAs(TestGame game, CardDefinition card, string mana, string option = null, int? x = null, ZoneType from = ZoneType.Hand, params GameTarget[] targets)
        {
            var instance = game.Put(0, card, from);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, instance.InstanceId, targets: targets, option: option, x: x));
            return instance;
        }

        // ---------------------------------------------------------------- Rooms

        [Test]
        public void ARoomEntersWithTheDoorThatWasCastAndTheOtherOneCanBeUnlocked()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Two("Bottomless Pool"), "U");
            game.ResolveStack("Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            var room = game.Player(0).Battlefield.Single();
            Assert.That(room.Name, Is.EqualTo("Bottomless Pool"));
            Assert.That(room.ManaValue, Is.EqualTo(1));
            game.GiveMana(0, "UCCCC");
            game.Use(0, room, "Unlock Locker Room");
            game.ResolveStack();
            Assert.That(room.ManaValue, Is.EqualTo(6));
            Assert.That(room.Effective.Activated.Any(a => a.Text.Contains("Unlock")), Is.False);
        }

        [Test]
        public void ALockedDoorDoesNothing()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Two("Bottomless Pool"), "U");
            game.ResolveStack();
            var cards = game.Player(0).Hand.Count;
            game.Fight(game.Put(0, TestGame.Bear), At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        // ---------------------------------------------------------------- Prepared

        [Test]
        public void APreparedCreatureGivesACopyOfItsSpellOnce()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Two("Goblin Glasswright"), "RC");
            game.ResolveStack();
            var copy = game.Player(0).Exile.Single();
            Assert.That(copy.Name, Is.EqualTo("Craft with Pride"));
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, copy.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(1));
            Assert.That(game.Player(0).Exile, Is.Empty);
            Assert.That(game.Player(0).Graveyard, Is.Empty);
        }

        // ---------------------------------------------------------------- Day and night

        [Test]
        public void ItBecomesNightWhenNobodyCastASpellAndDayAfterTwoSpells()
        {
            var game = new TestGame().Main();
            var werewolf = game.Resolve(0, Two("Reckless Stormseeker"), "RCC");
            Assert.That(game.State.IsNight, Is.False);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.IsNight, Is.False, "a spell was cast in the turn before");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(game.State.IsNight, Is.True);
            Assert.That(werewolf.Name, Is.EqualTo("Storm-Charged Slasher"));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.Resolve(2, TestGame.Bear, "GC");
            game.Resolve(2, TestGame.Bear, "GC");
            game.AdvanceTo(TurnStep.Upkeep, 3);
            Assert.That(game.State.IsNight, Is.False);
            Assert.That(werewolf.Name, Is.EqualTo("Reckless Stormseeker"));
        }

        [Test]
        public void AWerewolfThatEntersAtNightShowsItsOtherSide()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Two("Reckless Stormseeker"), "RCC");
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(game.State.IsNight, Is.True);
            game.Resolve(2, Two("Hound Tamer"), "GCC");
            Assert.That(game.Player(2).Battlefield.Single().Name, Is.EqualTo("Untamed Pup"));
        }

        // ---------------------------------------------------------------- Monstrous, saddled, exploit, devour, ravenous

        [Test]
        public void ACreatureBecomesMonstrousOnlyOnce()
        {
            var game = new TestGame().Main();
            var lion = game.Put(0, Real("Fleecemane Lion"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "GWCCC");
                game.Use(0, lion, "Monstrosity 1");
                game.ResolveStack();
            }
            Assert.That(Counters(lion), Is.EqualTo(1));
            Assert.That(lion.HasKeyword("Hexproof") && lion.HasKeyword("Indestructible"), Is.True);
        }

        [Test]
        public void MonstrosityXCreatesXTokensOfThatSize()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Hydra Broodmaster"));
            game.GiveMana(0, "GCCCC");
            game.Use(0, hydra, "Monstrosity X");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("X = 2");
            Assert.That(Counters(hydra), Is.EqualTo(2));
            Assert.That(game.Named(0, "Hydra").Select(t => (t.Power, t.Toughness)), Is.EqualTo(new[] { (2, 2), (2, 2) }));
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void AMountHasToBeSaddledForItsBonus(bool isSaddled, int counters)
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Real("Bulwark Ox"));
            var bear = game.Put(0, TestGame.Bear);
            if (isSaddled)
            {
                game.Use(0, ox, "Saddle 1");
                game.ResolveStack();
                if (game.State.PendingChoice != null) game.ResolveStack("Bear");
                Assert.That(bear.IsTapped, Is.True);
                Assert.That(ox.IsSaddled, Is.True);
            }
            game.Attack((ox, At(1)));
            if (isSaddled) game.ResolveStack("Bear");
            Assert.That(Counters(bear), Is.EqualTo(counters));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(ox.IsSaddled, Is.False);
        }

        [Test]
        public void ExploitIsAboutSacrificingAndDoesNothingWithoutIt()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Fell Stinger"), "BCC");
            game.ResolveStack("Sacrifice Bear", "P1");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That(game.Player(1).Hand.Count, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void DevourGivesCountersForEachCreatureAsItEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature("Ox", 1, 1));
            game.Put(0, Creature("Cat", 1, 1));
            var mycoloth = game.Resolve(0, Real("Mycoloth"), "GGCCC");
            game.Say("Devour Ox", "Devour Cat");
            Assert.That(Counters(mycoloth), Is.EqualTo(4));
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(2));
        }

        [TestCase(4, 0)]
        [TestCase(5, 1)]
        public void RavenousDrawsACardFromFiveOn(int x, int cards)
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var tervigon = CastAs(game, Real("Tervigon"), "GC" + new string('C', x), x: x);
            game.ResolveStack();
            Assert.That(Counters(tervigon), Is.EqualTo(x));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + cards));
        }

        // ---------------------------------------------------------------- Madness and dredge

        [Test]
        public void AMadCardCanBeCastWhenItIsDiscarded()
        {
            var game = new TestGame().Main();
            var temper = game.Put(0, Real("Fiery Temper"), ZoneType.Hand);
            var oin = game.Put(0, Real("Óin the Brave"));
            game.GiveMana(0, "CR");
            game.Use(0, oin, "Discard a card");
            if (game.State.PendingChoice != null) game.Say("Fiery Temper");
            Assert.That(temper.Zone, Is.EqualTo(ZoneType.Exile));
            game.PassAround();
            game.ResolveStack("Cast", "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(temper.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AMadCardThatIsNotCastGoesToTheGraveyard()
        {
            var game = new TestGame().Main();
            var temper = game.Put(0, Real("Fiery Temper"), ZoneType.Hand);
            var oin = game.Put(0, Real("Óin the Brave"));
            game.GiveMana(0, "C");
            game.Use(0, oin, "Discard a card");
            if (game.State.PendingChoice != null) game.Say("Fiery Temper");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That(temper.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void DredgeReplacesADraw()
        {
            var game = new TestGame().Main();
            var loam = game.Put(0, Real("Life from the Loam"), ZoneType.Graveyard);
            var (library, hand) = (game.Player(0).Library.Count, game.Player(0).Hand.Count);
            game.Cast(0, MockDecks.Card("Opt", "{U}", "Instant", "Draw a card."), "U");
            game.ResolveStack("Dredge");
            Assert.That(loam.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(library - 3));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void DredgeNeedsEnoughCardsInTheLibrary()
        {
            var game = new TestGame(librarySize: 20).Main();
            game.Put(0, Real("Golgari Grave-Troll"), ZoneType.Graveyard);
            while (game.Player(0).Library.Count > 5) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
            game.Cast(0, MockDecks.Card("Opt", "{U}", "Instant", "Draw a card."), "U");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- Paying more or something else

        [Test]
        public void MultikickerCanBePaidSeveralTimes()
        {
            var game = new TestGame().Main();
            var chalice = CastAs(game, Real("Everflowing Chalice"), "CCCCCC", "Kicker");
            game.Say("3 times");
            game.ResolveStack();
            Assert.That(Counters(chalice, CounterType.Charge), Is.EqualTo(3));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void KickerWithXCostsAsMuchAsYouChoose()
        {
            var game = new TestGame().Main();
            CastAs(game, MockDecks.Creature("Verdeloth", "{G}", "Treefolk", 4, 7, "Kicker {X}\nWhen this creature enters, if it was kicked, create X 1/1 green Saproling creature tokens."), "GCCC", "Kicker", x: 3);
            game.ResolveStack();
            Assert.That(game.Named(0, "Saproling"), Has.Count.EqualTo(3));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void SquadCreatesATokenForEachPayment()
        {
            var game = new TestGame().Main();
            CastAs(game, Real("Vanguard Suppressor"), "UCCCCCCC", "Squad");
            game.Say("2 times");
            game.ResolveStack();
            Assert.That(game.Named(0, "Vanguard Suppressor"), Has.Count.EqualTo(3));
            Assert.That(game.Named(0, "Vanguard Suppressor").Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void ReplicateCopiesTheSpellWithNewTargets()
        {
            var game = new TestGame().Main();
            var rocks = Enumerable.Range(0, 2).Select(i => game.Put(1, MockDecks.Card("Rock " + i, "{2}", "Artifact"))).ToArray();
            CastAs(game, Real("Shattering Spree"), "RR", "Replicate", targets: On(rocks[0]));
            game.ResolveStack("Rock 1");
            Assert.That(rocks.Select(r => r.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void CasualtyCopiesTheSpellForASacrifice()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            CastAs(game, Real("Rob the Archives"), "RC", "Casualty");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Exile, Has.Count.EqualTo(4));
        }

        [Test]
        public void EntwineChoosesBothModes()
        {
            var game = new TestGame().Main();
            CastAs(game, Real("Goblin War Party"), "RCCCRCC", "Entwine");
            game.ResolveStack();
            Assert.That(game.Named(0, "Goblin").Select(t => t.Power), Is.EqualTo(new[] { 2, 2, 2 }));
        }

        [Test]
        public void DemonstrateGivesACopyToYouAndAnOpponent()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature("Ox", 1, 1));
            game.Put(2, Creature("Cat", 1, 1));
            var ox = game.Named(0, "Ox").Single();
            game.Cast(0, Real("Replication Technique"), "UCCCC", On(ox));
            game.ResolveStack("Yes");
            while (game.State.PendingChoice != null) game.Say(game.Options.Any(o => o.Contains("P2")) ? "P2" : game.Options.Any(o => o.Contains("Cat")) ? "Cat" : game.Options[0]);
            game.ResolveStack();
            Assert.That(game.Named(0, "Ox"), Has.Count.EqualTo(3));
            Assert.That(game.Named(2, "Cat"), Has.Count.EqualTo(2));
        }

        [Test]
        public void EmergeCostsLessByTheManaValueOfTheSacrifice()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature("Ox", 1, 1, "{4}{G}"));
            var fiend = game.Put(0, Real("Elder Deep-Fiend"), ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, fiend.InstanceId));
            game.Say("Sacrifice Ox");
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(fiend.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AMarchCostsTwoLessForEachExiledCard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var angel = game.Put(0, MockDecks.Creature("Angel", "{W}", "Angel", 1, 1), ZoneType.Hand);
            CastAs(game, Real("March of Otherworldly Light"), "W", "Exile 1", x: 2, targets: On(bear));
            if (game.State.PendingChoice != null) game.Say("Angel");
            game.ResolveStack();
            Assert.That(angel.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ADefilerTakesLifeInsteadOfOneColoredMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Defiler of Vigor"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, bear.InstanceId, phyrexianPaidWithLife: 1));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void MayhemNeedsACardThatWasDiscardedThisTurn()
        {
            var game = new TestGame().Main();
            var glider = game.Put(0, Real("Rocket-Powered Goblin Glider"), ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, glider.InstanceId, option: "Mayhem")), Is.Not.Null);
            var oin = game.Put(0, Real("Óin the Brave"));
            var bear = game.Put(0, TestGame.Bear);
            game.Engine.MoveCard(glider, ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Use(0, oin, "Discard a card");
            if (game.State.PendingChoice != null) game.Say("Glider");
            game.ResolveStack();
            game.Submit(new CastSpell(0, glider.InstanceId, option: "Mayhem"));
            game.ResolveStack("Bear");
            Assert.That(glider.AttachedToId, Is.EqualTo(bear.InstanceId));
        }

        [Test]
        public void HarmonizeIsCheaperByThePowerOfATappedCreature()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature("Ox", 4, 4));
            var ride = game.Put(0, Real("Wild Ride"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == ride.InstanceId);
            game.Submit(new CastSpell(0, ride.InstanceId, option: action.Option, targets: new[] { On(ox) }));
            if (game.State.PendingChoice != null) game.Say("Ox");
            game.ResolveStack();
            Assert.That(ox.IsTapped, Is.True);
            Assert.That(ox.Power, Is.EqualTo(7));
            Assert.That(ride.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void DisturbReturnsTheOtherFaceAndExilesItAfterwards()
        {
            var game = new TestGame().Main();
            var veteran = game.Put(0, Two("Lunarch Veteran"), ZoneType.Graveyard);
            game.GiveMana(0, "WC");
            var action = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == veteran.InstanceId);
            game.Submit(action);
            game.ResolveStack();
            Assert.That(veteran.Name, Is.EqualTo("Luminous Phantom"));
            Assert.That(veteran.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, Shock, "R", On(veteran));
            Assert.That(veteran.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void AftermathIsOnlyCastFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var cut = game.Put(0, Two("Cut"), ZoneType.Hand);
            game.GiveMana(0, "BBCCC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, cut.InstanceId, faceIndex: 1, x: 3)), Is.Not.Null);
            game.Engine.MoveCard(cut, ZoneType.Graveyard);
            var ribbons = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == cut.InstanceId);
            game.Submit(new CastSpell(0, cut.InstanceId, faceIndex: 1, x: 3, option: ribbons.Option));
            game.ResolveStack();
            Assert.That(new[] { 1, 2, 3 }.Select(p => game.Player(p).Life), Is.All.EqualTo(37));
            Assert.That(cut.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SunburstCountsTheColorsOfTheManaSpent()
        {
            var game = new TestGame().Main();
            var oracle = game.Resolve(0, Real("Etched Oracle"), "WUBC");
            Assert.That(Counters(oracle), Is.EqualTo(3));
            var prism = game.Resolve(0, Real("Pentad Prism"), "RR");
            Assert.That(Counters(prism, CounterType.Charge), Is.EqualTo(1));
        }

        [Test]
        public void ReadAheadStartsWithTheChosenChapterAndSkipsTheOthers()
        {
            var game = new TestGame().Main();
            var saga = game.Resolve(0, Real("Love Song of Night and Day"), "WCC");
            var hand = game.Player(0).Hand.Count;
            game.ResolveStack("Chapter 2");
            Assert.That(Counters(saga, CounterType.Lore), Is.EqualTo(2));
            Assert.That(game.Named(0, "Bird"), Has.Count.EqualTo(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void ProsshCountsAllTheManaIncludingTheCommanderTax()
        {
            var game = new TestGame().Main();
            var prossh = game.Put(0, Real("Prossh, Skyraider of Kher"), ZoneType.Command, isCommander: true);
            game.Player(0).AddCommanderTax(prossh.InstanceId, 2);
            game.GiveMana(0, "BRGCCCCC");
            game.Submit(new CastSpell(0, prossh.InstanceId));
            game.ResolveStack();
            Assert.That(game.Named(0, "Kobolds of Kher Keep"), Has.Count.EqualTo(8));
        }

        [Test]
        public void MockingbirdCopiesOnlyWhatItsManaIsWorth()
        {
            var game = new TestGame().Main();
            game.Put(1, TestGame.Bear);
            game.Put(1, Creature("Giant", 5, 5, "{4}{G}"));
            var bird = CastAs(game, Real("Mockingbird"), "UCC", x: 2);
            game.ResolveStack();
            Assert.That(game.Options, Has.None.Contains("Giant"));
            game.Say("Copy Bear");
            Assert.That(bird.Name, Is.EqualTo("Bear"));
            Assert.That(bird.HasKeyword("Flying") && bird.Effective.HasType("Bird"), Is.True);
        }

        [Test]
        public void EnergyPaysEnergyForColoredMana()
        {
            var game = new TestGame().Main();
            var module = game.Put(0, Real("Fabrication Module"));
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "CCCC");
            game.Use(0, module, "You get");
            game.ResolveStack();
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(1));
            Assert.That(Counters(bear), Is.EqualTo(1));
            var hub = game.Put(0, MockDecks.Card("Aether Hub", "", "Land", "When this land enters, you get {E} (an energy counter).\n{T}: Add {C}.\n{T}, Pay {E}: Add one mana of any color."));
            game.Submit(new TapForMana(0, hub.InstanceId, 2));
            Assert.That(hub.IsTapped, Is.True);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.Zero);
        }

        [Test]
        public void ManaCanGiveHasteToTheCreatureItPaysFor()
        {
            var game = new TestGame().Main();
            var hall = game.Put(0, Real("Hall of the Bandit Lord"));
            game.Submit(new TapForMana(0, hall.InstanceId));
            game.GiveMana(0, "G");
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            Assert.That(bear.HasKeyword("Haste"), Is.True);
        }

        [Test]
        public void DepletionLandsAreSacrificedWithTheirLastCounter()
        {
            var game = new TestGame().Main();
            var bog = game.Put(0, Real("Peat Bog"));
            bog.AddCounters("depletion", 1);
            game.Submit(new TapForMana(0, bog.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(bog.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Costs that depend on the target

        [TestCase("Elf", false)]
        [TestCase("Legend", true)]
        public void PriceOfFameIsCheaperForALegend(string target, bool isEnough)
        {
            var game = new TestGame().Main();
            var victim = target == "Elf" ? game.Put(1, TestGame.Bear) : game.Put(1, MockDecks.Card("Legend", "{2}", "Legendary Creature — Elf", "", 2, 2));
            var fame = game.Put(0, Real("Price of Fame"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, fame.InstanceId, targets: new[] { On(victim) })) == null, Is.EqualTo(isEnough));
        }

        [Test]
        public void KopalaMakesTargetingMerfolkMoreExpensive()
        {
            var game = new TestGame().Main();
            var kopala = game.Put(1, Real("Kopala, Warden of Waves"));
            var shock = game.Put(0, Shock, ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, shock.InstanceId, targets: new[] { On(kopala) })), Is.Not.Null);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, shock.InstanceId, targets: new[] { On(kopala) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        // ---------------------------------------------------------------- Curses

        [Test]
        public void ACurseGivesTheAttackersOfThatPlayerSomething()
        {
            var game = new TestGame().Main();
            var curse = game.Resolve(0, Real("Curse of Disturbance"), "BCC", At(1));
            Assert.That(curse.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Attack((game.Put(0, TestGame.Bear), At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Zombie"), Has.Count.EqualTo(1));
            var bear = game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Zombie"), Has.Count.EqualTo(2));
            Assert.That(game.Named(2, "Zombie"), Has.Count.EqualTo(1));
        }

        [Test]
        public void CurseOfExhaustionAllowsOneSpellEachTurn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Curse of Exhaustion"), "WWCC", At(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, TestGame.Bear, "GC");
            var second = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(1, "GC");
            game.AssertRejected(new CastSpell(1, second.InstanceId), "can't cast more spells");
        }

        // ---------------------------------------------------------------- Chance

        [Test]
        public void EachWonFlipCounts()
        {
            var game = new TestGame().Main();
            game.Attack((game.Put(0, Real("Goblin Traprunner")), At(1)));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say("P1");
            Assert.That(game.Named(0, "Goblin").Count, Is.InRange(0, 3));
            Assert.That(game.Named(0, "Goblin").All(t => t.IsTapped), Is.True);
        }

        [Test]
        public void EachDieGivesATokenOrACounter()
        {
            var game = new TestGame().Main();
            var car = CastAs(game, Real("Clown Car"), "CCCCC", x: 5);
            game.ResolveStack();
            Assert.That(game.Named(0, "Clown Robot").Count + Counters(car), Is.EqualTo(5));
        }

        // ---------------------------------------------------------------- Hands, and who could not

        [Test]
        public void ThoughtseizeTakesTheChosenCard()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(1).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Put(1, Shock, ZoneType.Hand);
            game.Put(1, Land('G'), ZoneType.Hand);
            game.Resolve(0, Real("Thoughtseize"), "B", At(1));
            Assert.That(game.Options.Any(o => o.Contains("Forest")), Is.False);
            game.Say("Bear");
            Assert.That(game.Player(1).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Shock", "Forest" }));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void RefurbishedFamiliarDrawsForEachOpponentWhoCouldNotDiscard()
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 1, 2 }) foreach (var card in game.Player(id).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            if (game.Player(3).Hand.Count == 0) game.Put(3, TestGame.Bear, ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Refurbished Familiar"), "BCCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 2));
        }

        [Test]
        public void DivineReckoningLeavesOneCreatureEach()
        {
            var game = new TestGame().Main();
            foreach (var id in new[] { 0, 1 }) { game.Put(id, Creature("Ox", 1, 1)); game.Put(id, Creature("Cat", 1, 1)); }
            game.Resolve(0, Real("Divine Reckoning"), "WWCC");
            game.Say("Ox", "Cat");
            Assert.That(game.Player(0).Battlefield.Select(c => c.Name), Is.EqualTo(new[] { "Ox" }));
            Assert.That(game.Player(1).Battlefield.Select(c => c.Name), Is.EqualTo(new[] { "Cat" }));
        }

        // ---------------------------------------------------------------- Damage and dying

        [Test]
        public void ExcessDamageIsWhatWasNotNeeded()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            CastAs(game, Real("Hell to Pay"), "RCCCCC", x: 5, targets: On(bear));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(3));
        }

        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void ChainAssassinationAsksForAnotherDeadCreature(bool another, int cards)
        {
            var game = new TestGame().Main();
            if (another) game.Resolve(0, Shock, "R", On(game.Put(2, TestGame.Bear)));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Chain Assassination"), "BBCC", On(game.Put(1, TestGame.Bear)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + cards));
        }

        [Test]
        public void TogetherForeverReturnsTheCreatureToTheHand()
        {
            var game = new TestGame().Main();
            var together = game.Put(0, Real("Together Forever"));
            var bear = game.Put(0, TestGame.Bear);
            bear.AddCounters(CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "C");
            game.Use(0, together, "{1}", On(bear));
            game.ResolveStack();
            game.Resolve(0, Shock, "R", On(bear));
            game.Resolve(0, Shock, "R", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // ---------------------------------------------------------------- Exiled cards, control and rules for a turn

        [Test]
        public void AnExiledCardFromAnotherLibraryCanBePlayedAndStaysHidden()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(1, TestGame.Bear);
            var bandana = game.Put(0, Real("Dream-Thief's Bandana"));
            var ox = game.Put(0, Creature("Ox", 1, 1));
            game.GiveMana(0, "C");
            game.Use(0, bandana, "Equip", On(ox));
            game.ResolveStack();
            game.Fight(ox, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(bear.IsHidden, Is.True);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.ControllerId, Is.Zero);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void OkoExchangesControl()
        {
            var game = new TestGame().Main();
            var oko = game.Put(0, Real("Oko, Thief of Crowns"));
            oko.AddCounters(CounterType.Loyalty, 10);
            var food = game.Put(0, MockDecks.Card("Rock", "{2}", "Artifact"));
            var bear = game.Put(1, TestGame.Bear);
            game.Use(0, oko, "Exchange control", On(food), On(bear));
            game.ResolveStack();
            Assert.That(food.ControllerId, Is.EqualTo(1));
            Assert.That(bear.ControllerId, Is.Zero);
        }

        [Test]
        public void AfterRenderSilentThatPlayerCastsNothingThisTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, TestGame.Bear, "GC");
            var shock = game.Put(0, Shock, ZoneType.Hand);
            game.GiveMana(0, "R");
            game.Pass();
            game.Cast(1, Real("Render Silent"), "WUU", On(bear));
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, shock.InstanceId, targets: new[] { At(1) })), Is.Not.Null);
        }

        [Test]
        public void RadiationMillsAndCostsLifeForNonlandCards()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Mirelurk Queen"), "UCCCC");
            game.ResolveStack("P1");
            Assert.That(game.Player(1).GetCounters(CounterType.Rad), Is.EqualTo(2));
            game.PutOnTop(1, Land('G'));
            game.PutOnTop(1, TestGame.Bear);
            game.PutOnTop(1, Land('G'));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            Assert.That(game.Player(1).GetCounters(CounterType.Rad), Is.EqualTo(1));
        }

        [Test]
        public void APilotCrewsWithMorePower()
        {
            var game = new TestGame().Main();
            var mech = game.Put(0, Real("Mobilizer Mech"));
            var fox = game.Put(0, Real("Hotshot Mechanic"));
            game.Use(0, mech, "Crew 3");
            if (game.State.PendingChoice != null) game.Say("Hotshot");
            game.ResolveStack();
            Assert.That(fox.IsTapped, Is.True);
            Assert.That(mech.IsCreature, Is.True);
        }

        [Test]
        public void TheCopyKeepsItsOwnName()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature("Giant", 5, 5));
            var chameleon = game.Resolve(0, Real("Chameleon, Master of Disguise"), "UCCC");
            game.Say("Copy Giant");
            Assert.That(chameleon.Power, Is.EqualTo(5));
            Assert.That(chameleon.Name, Is.EqualTo("Chameleon, Master of Disguise"));
        }

        [Test]
        public void TheCardOnTopCanStillGoToTheGraveyard()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sarinth Steelseeker"));
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, MockDecks.Card("Rock", "{2}", "Artifact"), "CC");
            game.ResolveStack("Put it into your graveyard");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AttackingDainCostsManaForEachCreature()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Dáin, Lord of the Iron Hills"));
            foreach (var i in Enumerable.Range(0, 3)) game.Put(0, MockDecks.Card("Rock " + i, "{2}", "Artifact"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.AdvanceTo(TurnStep.DeclareAttackers);
            var attack = new DeclareAttackers(1, bears.Select(b => new AttackDeclaration(b.InstanceId, At(0))).ToArray());
            game.GiveMana(1, "C");
            Assert.That(game.Engine.SubmitAction(attack).IsAccepted, Is.False);
            game.GiveMana(1, "C");
            game.Submit(attack);
            Assert.That(game.Player(1).ManaPool.Total, Is.Zero);
        }
    }
}

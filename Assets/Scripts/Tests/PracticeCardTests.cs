using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// What the cards in the ready-made decks do, with their official text. These decks are the first that people play, so
    /// nothing in them may surprise. Simple cards, such as creatures with only keywords, are tested by <see cref="PracticeDeckTests"/>.
    /// </summary>
    public sealed class PracticeCardTests
    {
        private static CardDefinition Bear => TestGame.Bear;
        private static CardDefinition Bolt => Card("Lightning Bolt");

        private static CardDefinition Card(string name) => PracticeCards.Find(name);

        private static CardDefinition Creature(string name, string type, int power = 2, int toughness = 2, string cost = "{1}{G}") => MockDecks.Creature(name, cost, type, power, toughness);

        private static int Count(TestGame game, int player, string name) => game.Named(player, name).Count;

        /// <summary>Casts a card from the hand and lets it resolve. The answers are for what it asks, in order.</summary>
        private static CardInstance Play(TestGame game, string name, string mana, params string[] answers)
        {
            var card = game.Cast(0, Card(name), mana);
            foreach (var answer in answers)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                game.Say(answer);
            }
            game.ResolveStack();
            return card;
        }

        private static void Attach(CardInstance equipment, CardInstance creature) => equipment.AttachedToId = creature.InstanceId;

        // ---------------------------------------------------------------- Kicker, flashback, evoke and echo

        [TestCase("Normally", "R", 2, false)]
        [TestCase("Kicker", "RR", 3, true)]
        public void GoblinBushwhackerIsKicked(string option, string mana, int power, bool hasHaste)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Play(game, "Goblin Bushwhacker", mana, mana == "R" ? new string[0] : new[] { option });
            Assert.That((bear.Power, bear.HasKeyword("Haste")), Is.EqualTo((power, hasHaste)));
        }

        [Test]
        public void JosuVessBringsEightKnights()
        {
            var game = new TestGame().Main();
            Play(game, "Josu Vess, Lich Knight", "BBBCCCCCCC", "Kicker");
            Assert.That(Count(game, 0, "Zombie Knight"), Is.EqualTo(8));
            Assert.That(game.Named(0, "Zombie Knight").All(z => z.HasKeyword("Menace")));
        }

        [TestCase("Normally", "GC", 2)]
        [TestCase("Kicker", "GCCCCC", 4)]
        public void SaprolingMigrationIsKicked(string option, string mana, int count)
        {
            var game = new TestGame().Main();
            Play(game, "Saproling Migration", mana, count == 2 ? new string[0] : new[] { option });
            Assert.That(Count(game, 0, "Saproling"), Is.EqualTo(count));
        }

        [Test]
        public void IntoTheRoilDrawsWhenKicked()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            Play(game, "Into the Roil", "UUCC", "Kicker", "Bear");
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, hand + 1)));
        }

        [TestCase("Beast Attack", "GGGCC", "Beast", 1)]
        [TestCase("Moan of the Unhallowed", "BBCCCCC", "Zombie", 2)]
        public void FlashbackMakesTokensAndExilesTheCard(string name, string mana, string token, int count)
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Card(name), ZoneType.Graveyard);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId));
            game.ResolveStack();
            Assert.That((Count(game, 0, token), card.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((count, ZoneType.Exile, 0)));
        }

        [Test]
        public void FireboltAndThinkTwiceHaveFlashback()
        {
            var game = new TestGame().Main();
            var firebolt = game.Put(0, Card("Firebolt"), ZoneType.Graveyard);
            game.GiveMana(0, "RCCCC");
            game.Submit(new CastSpell(0, firebolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, firebolt.Zone), Is.EqualTo((38, ZoneType.Exile)));

            var think = game.Put(0, Card("Think Twice"), ZoneType.Graveyard);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UCC");
            game.Submit(new CastSpell(0, think.InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, think.Zone), Is.EqualTo((hand + 1, ZoneType.Exile)));
        }

        [Test]
        public void ShriekmawIsSacrificedAfterEvoke()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var maw = game.Put(0, Card("Shriekmaw"), ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.Submit(new CastSpell(0, maw.InstanceId));
            while (game.State.Stack.Count > 0 || game.State.PendingChoice != null)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }
            Assert.That((bear.Zone, maw.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DerangedHermitHasEcho(bool pays)
        {
            var game = new TestGame().Main();
            var hermit = Play(game, "Deranged Hermit", "GGCCC");
            Assert.That(game.Named(0, "Squirrel").Select(s => (s.Power, s.Toughness)).ToList(), Is.EqualTo(Enumerable.Repeat((2, 2), 4).ToList()));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            if (pays) game.GiveMana(0, "GGCCC");
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say(pays ? "Pay" : "Don't pay");
            game.ResolveStack();
            Assert.That(hermit.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard));
            Assert.That(game.Named(0, "Squirrel").Select(s => s.Power).ToList(), Is.EqualTo(Enumerable.Repeat(pays ? 2 : 1, 4).ToList()));
        }

        // ---------------------------------------------------------------- Planeswalkers

        private static (TestGame Game, CardInstance Walker) WithWalker(string name)
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Card(name));
            ((IGameEffects)game.Engine).AddCounters(walker.InstanceId, CounterType.Loyalty, 9 - walker.Loyalty);
            return (game, walker);
        }

        [Test]
        public void GarrukWildspeakerDoesAllThree()
        {
            var (game, garruk) = WithWalker("Garruk Wildspeaker");
            var lands = new[] { game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest) };
            foreach (var land in lands) land.IsTapped = true;
            game.Use(0, garruk, "Untap two", TestGame.On(lands[0]), TestGame.On(lands[1]));
            game.ResolveStack();
            Assert.That((lands.Any(l => l.IsTapped), garruk.Loyalty), Is.EqualTo((false, 10)));

            game.Main();
            game.Use(0, garruk, "Beast");
            game.ResolveStack();
            Assert.That((Count(game, 0, "Beast"), garruk.Loyalty), Is.EqualTo((1, 9)));

            game.Main();
            game.Use(0, garruk, "+3/+3");
            game.ResolveStack();
            var beast = game.Named(0, "Beast").Single();
            Assert.That((beast.Power, beast.Toughness, beast.HasKeyword("Trample"), garruk.Loyalty), Is.EqualTo((6, 6, true, 5)));
        }

        [Test]
        public void GarrukPrimalHunterDoesAllThree()
        {
            var (game, garruk) = WithWalker("Garruk, Primal Hunter");
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            game.Use(0, garruk, "Beast");
            game.ResolveStack();
            Assert.That((Count(game, 0, "Beast"), garruk.Loyalty), Is.EqualTo((1, 10)));

            game.Main();
            var library = game.Player(0).Library.Count;
            game.Use(0, garruk, "Draw cards");
            game.ResolveStack();
            Assert.That((library - game.Player(0).Library.Count, garruk.Loyalty), Is.EqualTo((3, 7)));

            game.Main();
            game.Use(0, garruk, "Wurm");
            game.ResolveStack();
            Assert.That((Count(game, 0, "Wurm"), garruk.Loyalty), Is.EqualTo((game.Player(0).Battlefield.Count(c => c.Name == "Forest"), 1)));
        }

        [Test]
        public void ElspethKnightErrantDoesAllThree()
        {
            var (game, elspeth) = WithWalker("Elspeth, Knight-Errant");
            var bear = game.Put(0, Bear);
            game.Use(0, elspeth, "+3/+3", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, bear.Toughness, bear.HasKeyword("Flying"), elspeth.Loyalty), Is.EqualTo((5, 5, true, 10)));

            game.Main();
            game.Use(0, elspeth, "emblem");
            game.ResolveStack();
            Assert.That(elspeth.Loyalty, Is.EqualTo(2));
            game.Resolve(0, Card("Doom Blade"), "BC", TestGame.On(bear));
            Assert.That((bear.Zone, elspeth.HasKeyword("Indestructible")), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void ElspethSunsChampionDoesAllThree()
        {
            var (game, elspeth) = WithWalker("Elspeth, Sun's Champion");
            var (small, large) = (game.Put(1, Bear), game.Put(0, Creature("Giant", "Giant", 4, 4)));
            game.Use(0, elspeth, "Destroy");
            game.ResolveStack();
            Assert.That((small.Zone, large.Zone, elspeth.Loyalty), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 6)));

            game.Main();
            game.Use(0, elspeth, "Soldier");
            game.ResolveStack();
            Assert.That((Count(game, 0, "Soldier"), elspeth.Loyalty), Is.EqualTo((3, 7)));

            game.Main();
            game.Use(0, elspeth, "emblem");
            game.ResolveStack();
            Assert.That(game.Named(0, "Soldier").All(s => s.Power == 3 && s.HasKeyword("Flying")));
            Assert.That((small.Power, elspeth.Zone), Is.EqualTo((2, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Equipment and Auras

        [TestCase("Kitesail Apprentice", 2, "Flying")]
        [TestCase("Kor Duelist", 1, "Double strike")]
        [TestCase("Leonin Den-Guard", 2, "Vigilance")]
        public void SomeCreaturesAreBetterWithEquipment(string name, int power, string keyword)
        {
            var game = new TestGame().Main();
            var (creature, boots) = (game.Put(0, Card(name)), game.Put(0, Card("Lightning Greaves")));
            Assert.That((creature.Power, creature.HasKeyword(keyword)), Is.EqualTo((1, false)));
            Attach(boots, creature);
            Assert.That((creature.Power, creature.HasKeyword(keyword)), Is.EqualTo((power, true)));
        }

        [Test]
        public void PuresteelPaladinDrawsAndEquipsForFree()
        {
            var game = new TestGame().Main();
            var paladin = game.Put(0, Card("Puresteel Paladin"));
            var library = game.Player(0).Library.Count;
            var plate = Play(game, "Darksteel Plate", "CCC", "Yes");
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(1));
            Assert.That(plate.Effective.Activated.Count(a => a.Text.Contains("{0}")), Is.Zero);
            game.Put(0, Card("Sol Ring"));
            game.Put(0, Card("Arcane Signet"));
            game.Use(0, plate, "{0}", TestGame.On(paladin));
            game.ResolveStack();
            Assert.That(plate.AttachedToId, Is.EqualTo(paladin.InstanceId));
        }

        [TestCase("Bonesplitter", "C", 1)]
        [TestCase("Sky Skiff", "CC", 1)]
        [TestCase("Sol Ring", "C", 0)]
        public void SramDrawsForEquipmentAndVehicles(string name, string mana, int drawn)
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Sram, Senior Edificer"));
            var library = game.Player(0).Library.Count;
            Play(game, name, mana);
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(drawn));
        }

        [Test]
        public void DanithaMakesEquipmentCheaper()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Danitha Capashen, Paragon"));
            Assert.That(Play(game, "Darksteel Plate", "CC").Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Play(game, "Bonesplitter", "").Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void StoneforgeMysticFindsAndPlaysEquipment()
        {
            var game = new TestGame().Main();
            var sword = game.PutOnTop(0, Card("Loxodon Warhammer"));
            var mystic = Play(game, "Stoneforge Mystic", "WC", "Yes", "Loxodon Warhammer");
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Hand));
            mystic.SummoningSickness = false;
            game.GiveMana(0, "WC");
            game.Use(0, mystic, "You may put");
            game.ResolveStack("Yes");
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void HeliodsPilgrimFindsAnAura()
        {
            var game = new TestGame().Main();
            var aura = game.PutOnTop(0, Card("Curiosity"));
            Play(game, "Heliod's Pilgrim", "WCC", "Yes", "Curiosity");
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void TianaSavesEquipment()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Tiana, Ship's Caretaker"));
            var axe = game.Put(0, Card("Bonesplitter"));
            game.Resolve(0, Card("Disenchant"), "WC", TestGame.On(axe));
            game.ResolveStack();
            Assert.That(axe.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Yes");
            Assert.That(axe.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void HammerOfNazahnAttachesOtherEquipment()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Hammer of Nazahn"));
            var bear = game.Put(0, Bear);
            var axe = Play(game, "Bonesplitter", "C", "Yes");
            Assert.That((axe.AttachedToId, bear.Power), Is.EqualTo(((int?)bear.InstanceId, 4)));
        }

        [TestCase("Curiosity", "Yes")]
        [TestCase("Mask of Memory", "Yes")]
        public void WhatIsAttachedDrawsForDamage(string name, string answer)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Attach(game.Put(0, Card(name)), bear);
            var library = game.Player(0).Library.Count;
            game.Fight(bear, GameTarget.Player(1));
            game.PassAround();
            game.ResolveStack(answer);
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(name == "Curiosity" ? 1 : 2));
        }

        // ---------------------------------------------------------------- When something enters, dies or is cast

        [Test]
        public void KnightOfTheWhiteOrchidLooksAtOpponentsLands()
        {
            var game = new TestGame().Main();
            var plains = game.PutOnTop(0, MockDecks.BasicLand('W'));
            game.Put(0, TestGame.Forest);
            Play(game, "Knight of the White Orchid", "WW");
            Assert.That(plains.Zone, Is.EqualTo(ZoneType.Library));
            game.Put(2, TestGame.Forest);
            game.Put(2, TestGame.Forest);
            Play(game, "Knight of the White Orchid", "WW", "Yes", "Plains");
            Assert.That((plains.Zone, plains.IsTapped), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void LysAlanaHuntmasterMakesAnElfForEveryElfSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Lys Alana Huntmaster"));
            Play(game, "Llanowar Elves", "G", "Yes");
            Play(game, "Balduvian Bears", "GC");
            Assert.That(Count(game, 0, "Elf Warrior"), Is.EqualTo(1));
        }

        [Test]
        public void ElvishWarmasterTriggersOnceEachTurn()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Elvish Warmaster"));
            Play(game, "Llanowar Elves", "G");
            Play(game, "Elvish Mystic", "G");
            Assert.That(Count(game, 0, "Elf Warrior"), Is.EqualTo(1));
        }

        [Test]
        public void FaerieMiscreantNeedsAnother()
        {
            var game = new TestGame().Main();
            var library = game.Player(0).Library.Count;
            Play(game, "Faerie Miscreant", "U");
            Assert.That(game.Player(0).Library, Has.Count.EqualTo(library));
            Play(game, "Faerie Miscreant", "U");
            Assert.That(game.Player(0).Library, Has.Count.EqualTo(library - 1));
        }

        [Test]
        public void GoblinRingleaderTakesTheGoblins()
        {
            var game = new TestGame().Main();
            var goblins = new[] { game.PutOnTop(0, Card("Boggart Brute")), game.PutOnTop(0, Card("Goblin Instigator")) };
            var other = game.PutOnTop(0, Bear);
            var library = game.Player(0).Library.Count;
            Play(game, "Goblin Ringleader", "RCCC");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(goblins.Select(g => g.Zone).ToList(), Is.All.EqualTo(ZoneType.Hand));
            Assert.That((other.Zone, game.Player(0).Library.Count), Is.EqualTo((ZoneType.Library, library - 2)));
        }

        [Test]
        public void AugurOfBolasTakesASpell()
        {
            var game = new TestGame().Main();
            var bolt = game.PutOnTop(0, Bolt);
            Play(game, "Augur of Bolas", "UC", "Lightning Bolt");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EarthshakerDreadmawCountsOtherDinosaurs()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Colossadactyl"));
            game.Put(1, Card("Colossadactyl"));
            game.Put(0, Card("Woodland Changeling"));
            var library = game.Player(0).Library.Count;
            Play(game, "Earthshaker Dreadmaw", "GGCCCC");
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(2));
        }

        [Test]
        public void ThaliasLieutenantGrowsWithHumans()
        {
            var game = new TestGame().Main();
            var human = game.Put(0, Creature("Farmer", "Human"));
            var lieutenant = Play(game, "Thalia's Lieutenant", "WC");
            Assert.That((human.Power, lieutenant.Power), Is.EqualTo((3, 1)));
            Play(game, "Gather the Townsfolk", "WC");
            Assert.That((human.Power, lieutenant.Power), Is.EqualTo((3, 3)));
        }

        [Test]
        public void RotlungReanimatorAnswersToClerics()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Rotlung Reanimator"));
            var cleric = game.Put(1, Creature("Priest", "Cleric"));
            game.Resolve(0, Bolt, "R", TestGame.On(cleric));
            game.ResolveStack();
            game.Resolve(0, Bolt, "R", TestGame.On(game.Put(1, Bear)));
            game.ResolveStack();
            Assert.That((Count(game, 0, "Zombie"), Count(game, 1, "Zombie")), Is.EqualTo((1, 0)));
        }

        [Test]
        public void GrowingRanksPopulates()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Growing Ranks"));
            Play(game, "Call of the Conclave", "GW");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(Count(game, 0, "Centaur"), Is.EqualTo(2));
        }

        [Test]
        public void IntangibleVirtueHelpsOnlyTokens()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Card("Intangible Virtue"));
            Play(game, "Call of the Conclave", "GW");
            var token = game.Named(0, "Centaur").Single();
            Assert.That((token.Power, token.Toughness, token.HasKeyword("Vigilance"), bear.Power), Is.EqualTo((4, 4, true, 2)));
        }

        [Test]
        public void ConclaveMentorAddsACounter()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Conclave Mentor"));
            var knight = Play(game, "Knight of Autumn", "GWC", "Put two");
            Assert.That(knight.Counters[CounterType.PlusOnePlusOne], Is.EqualTo(3));
        }

        [Test]
        public void PrideSovereignCountsOtherCatsAndStaysTapped()
        {
            var game = new TestGame().Main();
            var sovereign = game.Put(0, Card("Pride Sovereign"));
            game.Put(1, Creature("Stray", "Cat"));
            sovereign.SummoningSickness = false;
            game.GiveMana(0, "W");
            game.Use(0, sovereign, "Exert");
            game.ResolveStack();
            Assert.That((sovereign.Power, Count(game, 0, "Cat")), Is.EqualTo((4, 2)));
            game.Main();
            Assert.That(sovereign.IsTapped, "An exerted creature does not untap in the next untap step.");
            game.Main();
            Assert.That(sovereign.IsTapped, Is.False);
        }

        // ---------------------------------------------------------------- Lands, mana and life

        [Test]
        public void SomeSpellsCostLess()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Undead Warchief"));
            var ghoul = Play(game, "Cadaver Imp", "BBC");
            Assert.That(ghoul.Zone, Is.EqualTo(ZoneType.Battlefield), "An Imp is no Zombie.");
            Assert.That(Play(game, "Maalfeld Twins", "BCCCC").Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Put(0, Card("Goblin Electromancer"));
            Assert.That(Play(game, "Divination", "UC").Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Put(0, Card("Wind Drake"));
            Assert.That(Play(game, "Winged Words", "U").Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TempestDjinnCountsBasicIslands()
        {
            var game = new TestGame().Main();
            var djinn = game.Put(0, Card("Tempest Djinn"));
            game.Put(0, MockDecks.BasicLand('U'));
            game.Put(0, MockDecks.BasicLand('U'));
            game.Put(1, MockDecks.BasicLand('U'));
            game.Put(0, Card("Steam Vents"));
            Assert.That(djinn.Power, Is.EqualTo(2));
        }

        [TestCase(1, true)]
        [TestCase(2, false)]
        public void OvergrownFarmlandNeedsTwoOtherLands(int lands, bool isTapped)
        {
            var game = new TestGame().Main();
            for (var i = 0; i < lands; i++) game.Put(0, TestGame.Forest);
            var land = game.Put(0, Card("Overgrown Farmland"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.EqualTo(isTapped));
        }

        [TestCase('G', 2)]
        [TestCase('R', 1)]
        public void OranRiefHydraLikesForests(char color, int counters)
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Card("Oran-Rief Hydra"));
            game.Submit(new PlayLand(0, game.Put(0, MockDecks.BasicLand(color), ZoneType.Hand).InstanceId));
            game.ResolveStack();
            Assert.That(hydra.Counters[CounterType.PlusOnePlusOne], Is.EqualTo(counters));
        }

        [Test]
        public void DiregrafGhoulEntersTapped()
        {
            var game = new TestGame().Main();
            Assert.That(Play(game, "Diregraf Ghoul", "B").IsTapped);
        }

        [TestCase(6, 2, 2)]
        [TestCase(5, 5, 4)]
        public void FatefulHourStartsAtFiveLife(int life, int humans, int power)
        {
            var game = new TestGame().Main();
            var (bear, doomsayer) = (game.Put(0, Bear), game.Put(0, Card("Thraben Doomsayer")));
            game.Player(0).Life = life;
            Play(game, "Gather the Townsfolk", "WC");
            Assert.That((Count(game, 0, "Human"), bear.Power, doomsayer.Power), Is.EqualTo((humans, power, 2)));
        }

        [Test]
        public void AShocklandEntersTappedWithoutPaying()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Card("Steam Vents"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Choose(1);
            Assert.That((land.IsTapped, game.Player(0).Life), Is.EqualTo((true, 40)));
        }

        // ---------------------------------------------------------------- Counterspells and charms

        [Test]
        public void EssenceScatterAndExcludeOnlyCounterCreatures()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, Bolt, "R", GameTarget.Player(1));
            foreach (var name in new[] { "Essence Scatter", "Exclude" })
            {
                var counter = game.Put(0, Card(name), ZoneType.Hand);
                game.GiveMana(0, "UCC");
                game.AssertRejected(new CastSpell(0, counter.InstanceId, targets: new[] { GameTarget.Card(game.State.Stack.Single().SourceCardId) }), "");
                game.Player(0).ManaPool.Clear();
            }
            game.ResolveStack();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));

            var bear = game.Cast(0, Bear, "GC");
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Card("Exclude"), "UCC", GameTarget.Card(game.State.Stack.Single().SourceCardId));
            Assert.That((bear.Zone, library - game.Player(0).Library.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SpiketailHatchlingAsksForOneMana(bool pays)
        {
            var game = new TestGame().Main();
            var hatchling = game.Put(1, Card("Spiketail Hatchling"));
            var bolt = game.Cast(0, Bolt, pays ? "RC" : "R", GameTarget.Player(1));
            game.Pass();
            game.Use(1, hatchling, "Counter", GameTarget.Card(game.State.Stack.Single().SourceCardId));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say(pays ? "Pay" : "Don't pay");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bolt.Zone, hatchling.Zone), Is.EqualTo((pays ? 37 : 40, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        private static CardInstance Charm(TestGame game, string name, string mana, int mode, params GameTarget[] targets)
        {
            var card = game.Put(0, Card(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, targets: targets, modes: new[] { mode }));
            game.ResolveStack();
            return card;
        }

        [Test]
        public void BorosCharmDoesAllThree()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Charm(game, "Boros Charm", "RW", 0, GameTarget.Player(1));
            Charm(game, "Boros Charm", "RW", 1);
            Charm(game, "Boros Charm", "RW", 2, TestGame.On(bear));
            Assert.That((game.Player(1).Life, bear.HasKeyword("Indestructible"), bear.HasKeyword("Double strike")), Is.EqualTo((36, true, true)));
        }

        [Test]
        public void IzzetCharmDoesAllThree()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            Charm(game, "Izzet Charm", "UR", 1, TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            var (hand, library) = (game.Player(0).Hand.Count, game.Player(0).Library.Count);
            Charm(game, "Izzet Charm", "UR", 2);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Player(0).Hand.Count - hand, library - game.Player(0).Library.Count), Is.EqualTo((0, 2)));
            var bolt = game.Cast(0, Bolt, "R", GameTarget.Player(1));
            Charm(game, "Izzet Charm", "UR", 0, TestGame.On(bolt));
            if (game.State.PendingChoice != null) game.Say("Don't pay");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void SelesnyaCharmDoesAllThree()
        {
            var game = new TestGame().Main();
            var (bear, giant) = (game.Put(0, Bear), game.Put(1, Creature("Giant", "Giant", 5, 5)));
            Charm(game, "Selesnya Charm", "GW", 0, TestGame.On(bear));
            Charm(game, "Selesnya Charm", "GW", 1, TestGame.On(giant));
            Charm(game, "Selesnya Charm", "GW", 2);
            Assert.That((bear.Power, bear.HasKeyword("Trample"), giant.Zone, Count(game, 0, "Knight")), Is.EqualTo((4, true, ZoneType.Exile, 1)));
        }

        [Test]
        public void AbradeAlsoDestroysArtifacts()
        {
            var game = new TestGame().Main();
            var ring = game.Put(1, Card("Sol Ring"));
            Charm(game, "Abrade", "RC", 1, TestGame.On(ring));
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void KnightOfAutumnDoesTheOtherTwo()
        {
            var game = new TestGame().Main();
            Play(game, "Knight of Autumn", "GWC", "You gain 4 life");
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            var ring = game.Put(1, Card("Sol Ring"));
            Play(game, "Knight of Autumn", "GWC", "Destroy");
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WitherLeavesCounters()
        {
            var game = new TestGame().Main();
            var (butcher, giant) = (game.Put(0, Card("Rustrazor Butcher")), game.Put(1, Creature("Giant", "Giant", 5, 5)));
            game.Fight(butcher, GameTarget.Player(1), giant);
            game.PassAround();
            Assert.That((giant.Counters[CounterType.MinusOneMinusOne], butcher.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }
    }
}

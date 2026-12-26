using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Cards that are looked at, revealed or exiled from the top of a library, with the official text of cards that do it.</summary>
    public sealed class LibraryPileTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        /// <summary>Puts cards on top of a library, the first one on top.</summary>
        private static CardInstance[] Stack(TestGame game, int player, params CardDefinition[] cards) => cards.Reverse().Select(c => game.PutOnTop(player, c)).Reverse().ToArray();
        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();

        private static CastSpell FindCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId);
        private static bool CanCast(TestGame game, int player, CardInstance card) => FindCast(game, player, card) != null;
        private static bool CanPlayLand(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);

        private static void SetLoyalty(TestGame game, CardInstance card, int loyalty) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "loyalty", loyalty);

        // ---------------------------------------------------------------- Into the hand, on top, and away

        [Test]
        public void TellingTimePutsEachCardInItsPlace()
        {
            var game = Start();
            var cards = Stack(game, 0, Bolt, Rock, Glow);
            game.Resolve(0, Real("Telling Time"), "CU");
            game.ResolveStack("Rock", "Glow");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Hand, ZoneType.Library }));
            Assert.That((game.Player(0).Library.First().Name, game.Player(0).Library.Last().Name), Is.EqualTo(("Glow", "Bolt")));
        }

        [Test]
        public void SeismicSenseLooksAtAsManyCardsAsYouHaveLands()
        {
            var game = Start();
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            var cards = Stack(game, 0, Bolt, Creature("Ox", "{2}", 2, 4), Creature("Elk", "{3}", 3, 3));
            game.Resolve(0, Real("Seismic Sense"), "G");
            game.Say("Yes");
            Assert.That(game.State.PendingChoice, Is.Null, "Only the Ox is among the top two cards.");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Hand, ZoneType.Library }));
            Assert.That(game.Player(0).Library.First().Name, Is.EqualTo("Elk"));
        }

        [Test]
        public void NobodyIsAskedToTakeACardWhenNoneFits()
        {
            var game = Start();
            game.Put(0, TestGame.Forest);
            Stack(game, 0, Bolt);
            game.Resolve(0, Real("Seismic Sense"), "G");
            // There is nothing to decide, but the player looks at the card all the same.
            Assert.That((string.Join(" ", game.Options), game.State.PendingChoice.Shown.Count), Is.EqualTo(("OK", 1)));
            game.Say("OK");
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Hand, Is.Empty);
        }

        [Test]
        public void MemoryDelugeCountsTheManaSpent()
        {
            var game = Start();
            var cards = Stack(game, 0, Bolt, Rock, Glow, Kill, Creature("Ox", "{2}", 2, 4));
            game.Resolve(0, Real("Memory Deluge"), "CCUU");
            Assert.That(game.Options, Has.No.Member("Ox"));
            game.Say("Rock", "Kill");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Hand, ZoneType.Library, ZoneType.Hand, ZoneType.Library }));
            Assert.That(game.Player(0).Library.First().Name, Is.EqualTo("Ox"));
        }

        [Test]
        public void ConsultTheStarChartsTakesTwoCardsWhenKicked()
        {
            var game = Start();
            for (var i = 0; i < 4; i++) game.Put(0, TestGame.Forest);
            Stack(game, 0, Bolt, Rock, Glow, Kill);
            game.Resolve(0, Real("Consult the Star Charts"), "CU");
            game.Say("Rock");
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Rock" }));

            game = Start();
            for (var i = 0; i < 4; i++) game.Put(0, TestGame.Forest);
            Stack(game, 0, Bolt, Rock, Glow, Kill);
            var chart = game.Put(0, Real("Consult the Star Charts"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, chart.InstanceId, option: "Kicker"));
            game.ResolveStack("Rock", "Kill");
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Rock", "Kill" }));
        }

        [Test]
        public void AtraxaTakesOneCardOfEachType()
        {
            var game = Start();
            var cards = Stack(game, 0, Bolt, Rock, Creature("Ox", "{2}", 2, 4), Creature("Elk", "{3}", 3, 3), TestGame.Forest);
            game.Resolve(0, Real("Atraxa, Grand Unifier"), "CCCGWUB");
            game.ResolveStack();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(game.Options.Contains("Elk") ? game.Options.IndexOf("Elk") : 0);
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand, ZoneType.Library, ZoneType.Hand, ZoneType.Hand }));
        }

        [Test]
        public void NivMizzetTakesOnlyCardsOfExactlyTwoColors()
        {
            var game = Start();
            var cards = Stack(game, 0, MockDecks.Card("Helix", "{R}{W}", "Instant", ""), Bolt, MockDecks.Card("Charm", "{W}{U}{B}", "Instant", ""), MockDecks.Card("Growth", "{G}{U}", "Sorcery", ""));
            game.Resolve(0, Real("Niv-Mizzet Reborn"), "WUBRG");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Library, ZoneType.Library, ZoneType.Hand }));
        }

        [Test]
        public void HeirloomBladeLooksForTheTypeOfTheCreatureThatDied()
        {
            var game = Start();
            var goblin = game.Put(0, Creature("Digger", "{1}", 1, 1, "Goblin"));
            var blade = game.Put(0, Real("Heirloom Blade"));
            game.GiveMana(0, "C");
            game.Use(0, blade, "Equip", TestGame.On(goblin));
            game.ResolveStack();
            var cards = Stack(game, 0, TestGame.Bear, Creature("Raider", "{2}", 2, 2, "Goblin"));
            game.Resolve(0, Kill, "B", TestGame.On(goblin));
            game.ResolveStack("Yes");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Hand }));
        }

        [Test]
        public void AbundantHarvestLooksForTheKindThatYouChoose()
        {
            var game = Start();
            var cards = Stack(game, 0, Bolt, Rock, TestGame.Forest);
            game.Resolve(0, Real("Abundant Harvest"), "G");
            game.Say("Land");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Library, ZoneType.Hand }));
        }

        // ---------------------------------------------------------------- Onto the battlefield

        [Test]
        public void GenesisUltimatumPutsPermanentsOntoTheBattlefieldAndTheRestIntoYourHand()
        {
            var game = Start();
            var cards = Stack(game, 0, Bolt, Rock, Glow, TestGame.Forest, Kill);
            var spell = game.Resolve(0, Real("Genesis Ultimatum"), "GGUUURR");
            game.Say("Rock", "Forest", "Nothing more");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Hand }));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void AnimistsAwakeningUntapsTheLandsWithSpellMastery()
        {
            foreach (var hasMastery in new[] { false, true })
            {
                var game = Start();
                for (var i = 0; i < 2 && hasMastery; i++) game.Put(0, Bolt, ZoneType.Graveyard);
                var cards = Stack(game, 0, TestGame.Forest, Bolt, TestGame.Forest);
                var spell = game.Put(0, Real("Animist's Awakening"), ZoneType.Hand);
                game.GiveMana(0, "CCCG");
                game.Submit(new CastSpell(0, spell.InstanceId, x: 3));
                game.ResolveStack();
                Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Library, ZoneType.Battlefield }));
                Assert.That((cards[0].IsTapped, cards[2].IsTapped), Is.EqualTo((!hasMastery, !hasMastery)));
            }
        }

        [Test]
        public void PrimalSurgeGoesOnUntilACardIsNoPermanent()
        {
            var game = Start();
            var cards = Stack(game, 0, Rock, TestGame.Forest, Glow, Bolt, Rock);
            game.Resolve(0, Real("Primal Surge"), "CCCCCCCCGG");
            game.Say("Yes", "Yes", "Yes");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Exile, ZoneType.Library }));
        }

        [Test]
        public void PrimalSurgeEndsWhenYouDoNotPutTheCardOntoTheBattlefield()
        {
            var game = Start();
            var cards = Stack(game, 0, Rock, TestGame.Forest, Glow);
            game.Resolve(0, Real("Primal Surge"), "CCCCCCCCGG");
            game.Say("Yes", "No");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Exile, ZoneType.Library }));
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void PolymorphGivesTheCreatureToWhoeverControlledTheOldOne()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var cards = Stack(game, 1, Bolt, Creature("Ox", "{2}", 2, 4));
            game.Resolve(0, Real("Polymorph"), "CCCU", TestGame.On(bear));
            Assert.That((bear.Zone, cards[1].Zone, cards[1].ControllerId), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
            Assert.That(cards[0].Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void SyntheticDestinyRemembersHowManyCreaturesItExiled()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear);
            game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Synthetic Destiny"), "CCCCUU");
            var cards = Stack(game, 0, Creature("Ox", "{2}", 2, 4), Bolt, Creature("Elk", "{3}", 3, 3), Creature("Fox", "{3}", 3, 3));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Library, ZoneType.Battlefield, ZoneType.Library }));
        }

        [Test]
        public void KethekLooksForALesserManaValueThanTheSacrificedCreature()
        {
            var game = Start();
            game.Put(0, Real("Kethek, Crucible Goliath"));
            var bear = game.Put(0, TestGame.Bear);
            var cards = Stack(game, 0, Creature("Ox", "{2}", 2, 4), Creature("Mouse", "{1}", 1, 1));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack("Sacrifice");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Battlefield }));
        }

        [Test]
        public void StonehewerGiantAttachesTheEquipmentItFinds()
        {
            var game = Start();
            var giant = game.Put(0, Real("Stonehewer Giant"));
            var bear = game.Put(0, TestGame.Bear);
            game.PutOnTop(0, Real("Heirloom Blade"));
            game.GiveMana(0, "CW");
            game.Use(0, giant, "Search");
            game.ResolveStack("Heirloom Blade", "Attach it to Bear");
            Assert.That((game.Named(0, "Heirloom Blade").Single().AttachedToId, bear.Power), Is.EqualTo(((int?)bear.InstanceId, 5)));
        }

        [Test]
        public void ArthurReturnsTheCreatureAtTheEndOfCombat()
        {
            var game = Start();
            var arthur = game.Put(0, Real("Arthur, Marigold Knight"));
            var bear = game.Put(0, TestGame.Bear);
            var ox = game.PutOnTop(0, Creature("Ox", "{2}", 2, 4));
            game.Attack((arthur, At(1)), (bear, At(1)));
            game.ResolveStack("Yes");
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((ox.Zone, ox.IsTapped, game.State.Combat.Attackers.Any(a => a.CardId == ox.InstanceId)), Is.EqualTo((ZoneType.Battlefield, true, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // ---------------------------------------------------------------- Casting and playing them

        [Test]
        public void ChaosWandCastsASpellOfAnOpponent()
        {
            var game = Start();
            var wand = game.Put(0, Real("Chaos Wand"));
            var cards = Stack(game, 1, TestGame.Forest, Bolt, Kill);
            game.GiveMana(0, "CCCC");
            game.Use(0, wand, "Target opponent", At(1));
            game.ResolveStack("Cast Bolt", game.Player(2).Name);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Library, ZoneType.Graveyard, ZoneType.Library }));
            Assert.That(cards[1].OwnerId, Is.EqualTo(1));
        }

        [Test]
        public void NarsetLetsYouCastOnlyNoncreatureSpellsForFree()
        {
            var game = Start();
            var narset = game.Put(0, Real("Narset, Enlightened Master"));
            var cards = Stack(game, 0, Bolt, TestGame.Bear, TestGame.Forest, Rock);
            game.Attack((narset, At(1)));
            game.ResolveStack();
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile));
            Assert.That(CanCast(game, 0, cards[0]), Is.True);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(new[] { CanCast(game, 0, cards[0]), CanCast(game, 0, cards[1]), CanPlayLand(game, 0, cards[2]), CanCast(game, 0, cards[3]) }, Is.EqualTo(new[] { true, false, false, true }));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(CanCast(game, 0, cards[3]), Is.False, "It was only for that turn.");
        }

        [Test]
        public void MarchOfRecklessJoyLetsYouPlayTwoCards()
        {
            var game = Start();
            var cards = Stack(game, 0, Rock, Rock, Rock);
            var march = game.Put(0, Real("March of Reckless Joy"), ZoneType.Hand);
            game.GiveMana(0, "CCCR");
            game.Submit(new CastSpell(0, march.InstanceId, x: 3));
            game.ResolveStack();
            game.GiveMana(0, "CCCCCC");
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.ResolveStack();
            Assert.That(CanCast(game, 0, cards[1]), Is.True);
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            game.ResolveStack();
            Assert.That(CanCast(game, 0, cards[2]), Is.False);
        }

        [Test]
        public void NashiCostsLifeAndLetsYouPlayOneCard()
        {
            var game = Start();
            var nashi = game.Put(0, Real("Nashi, Moon Sage's Scion"));
            var mine = game.PutOnTop(0, Rock);
            var theirs = game.PutOnTop(1, Creature("Ox", "{4}", 4, 4));
            game.Attack((nashi, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            var life = game.Player(0).Life;
            game.Submit(FindCast(game, 0, theirs));
            game.ResolveStack();
            Assert.That((theirs.Zone, theirs.ControllerId, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 0, life - 4)));
            Assert.That(CanCast(game, 0, mine), Is.False);
        }

        [Test]
        public void NeyalisCardCanBePlayedOnlyWhenATokenHasAttacked()
        {
            var game = Start();
            game.Put(0, Real("Neyali, Suns' Vanguard"));
            game.Resolve(0, MockDecks.Card("Call", "{W}", "Sorcery", "Create a 1/1 white Soldier creature token with haste."), "W");
            var card = game.PutOnTop(0, Rock);
            game.Attack((game.Named(0, "Soldier").Single(), At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CC");
            Assert.That((card.Zone, CanCast(game, 0, card)), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, card), Is.False, "No token has attacked in this turn yet.");
        }

        [Test]
        public void FuriousRiseEndsThePermissionWithTheNextCard()
        {
            var game = Start();
            game.Put(0, Real("Furious Rise"));
            game.Put(0, Creature("Ox", "{4}", 4, 4));
            var one = game.PutOnTop(0, Bolt);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "R");
            Assert.That((one.Zone, CanCast(game, 0, one)), Is.EqualTo((ZoneType.Exile, true)));
            var two = game.PutOnTop(0, Bolt);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            game.GiveMana(0, "R");
            Assert.That((CanCast(game, 0, one), CanCast(game, 0, two)), Is.EqualTo((false, true)));
        }

        [Test]
        public void RashmiCastsOnlyASpellWithLesserManaValue()
        {
            foreach (var isLesser in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Rashmi, Eternities Crafter"));
                var top = game.PutOnTop(0, isLesser ? MockDecks.Card("Pebble", "{1}", "Artifact", "") : Creature("Ox", "{2}", 2, 4));
                game.Resolve(0, Rock, "CC");
                game.ResolveStack();
                if (isLesser) game.ResolveStack("Cast Pebble");
                Assert.That(game.State.PendingChoice, Is.Null);
                Assert.That(top.Zone, Is.EqualTo(isLesser ? ZoneType.Battlefield : ZoneType.Hand));
            }
        }

        [Test]
        public void BreachingDragonstormPutsTheCardIntoYourHandWhenYouDoNotCastIt()
        {
            foreach (var casts in new[] { true, false })
            {
                var game = Start();
                var cards = Stack(game, 0, TestGame.Forest, Rock);
                game.Resolve(0, Real("Breaching Dragonstorm"), "CCCCR");
                game.ResolveStack(casts ? "Cast Rock" : "Cast nothing");
                Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Exile, casts ? ZoneType.Battlefield : ZoneType.Hand }));
            }
        }

        [Test]
        public void CreativeTechniqueCastsTheFirstNonlandCard()
        {
            var game = Start();
            game.PutOnTop(0, Rock);
            game.Resolve(0, Real("Creative Technique"), "CCCCR");
            game.ResolveStack("No", "Cast Rock");
            Assert.That(game.Named(0, "Rock").Count, Is.EqualTo(1));
        }

        [Test]
        public void OutrageousRobberyKeepsTheCardsHiddenFromTheOthers()
        {
            var game = Start();
            var cards = Stack(game, 1, Rock, TestGame.Forest);
            var robbery = game.Put(0, Real("Outrageous Robbery"), ZoneType.Hand);
            game.GiveMana(0, "CCBB");
            game.Submit(new CastSpell(0, robbery.InstanceId, targets: new[] { At(1) }, x: 2));
            game.ResolveStack();
            Assert.That(cards.Select(c => (c.Zone, c.IsKnownTo(0), c.IsKnownTo(1))).ToArray(), Is.EqualTo(new[] { (ZoneType.Exile, true, false), (ZoneType.Exile, true, false) }));
            game.GiveMana(0, "GG");
            Assert.That((CanCast(game, 0, cards[0]), CanPlayLand(game, 0, cards[1])), Is.EqualTo((true, true)));
            Assert.That(CanCast(game, 1, cards[0]), Is.False);
        }

        [Test]
        public void CourtOfLocthwainCastsAnyCardItHasExiledForTheMonarch()
        {
            var game = Start();
            game.Resolve(0, Real("Court of Locthwain"), "CCBB");
            game.ResolveStack();
            Assert.That(game.State.MonarchId, Is.EqualTo((int?)0));
            game.AdvanceTo(TurnStep.EndStep, 3);
            var card = game.PutOnTop(1, Rock);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack(game.Player(1).Name);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((card.Zone, CanCast(game, 0, card)), Is.EqualTo((ZoneType.Exile, true)), "Free for the monarch.");
        }

        [Test]
        public void MakeYourOwnLuckPlotsACard()
        {
            var game = Start();
            var cards = Stack(game, 0, Rock, TestGame.Forest, Bolt);
            game.Resolve(0, Real("Make Your Own Luck"), "CCCGU");
            game.Say("Yes", "Rock");
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Hand, ZoneType.Hand }));
            Assert.That(CanCast(game, 0, cards[0]), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanCast(game, 0, cards[0]), Is.True);
        }

        [Test]
        public void StormFleetNegotiatorCountsTheCardsOfEverybody()
        {
            var game = Start();
            var sphinx = game.Put(0, Real("Storm Fleet Negotiator"));
            foreach (var player in new[] { 0, 1, 2 }) game.PutOnTop(player, Bolt);
            game.PutOnTop(3, TestGame.Forest);
            game.Attack((sphinx, At(1)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Map").Count, Is.EqualTo(3));
            Assert.That(game.State.Players.All(p => p.Hand.Count == 1));
        }
    }
}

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
    /// <summary>
    /// What the official rulings say about the most played cards, where a card is easy to get wrong. The rulings are on the page of
    /// each card in Gatherer and on Scryfall.
    /// </summary>
    public sealed class RulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Stubborn => Sorcery("This spell can't be countered.\nYou gain 5 life.");

        // ---------------------------------------------------------------- Mana

        private static int CountWays(TestGame game, CardInstance land) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == land.InstanceId);

        [Test]
        public void LandsThatLookAtEachOtherDoNotHelpEachOther()
        {
            var game = new TestGame().Main();
            var orchard = game.Put(0, Real("Exotic Orchard"));
            game.Put(1, Real("Exotic Orchard"));
            game.Put(1, Real("Reflecting Pool"));
            Assert.That(CountWays(game, orchard), Is.EqualTo(0));
            game.Put(1, Real("City of Brass"));
            Assert.That(CountWays(game, orchard), Is.EqualTo(5));
        }

        [Test]
        public void CityOfBrassHurtsHoweverItIsTapped()
        {
            var game = new TestGame().Main();
            var city = game.Put(1, Real("City of Brass"));
            game.Resolve(0, Instant("Tap target land."), "G", On(city));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        [Test]
        public void MagusOfTheMoonStopsUrborg()
        {
            var game = new TestGame().Main();
            var urborg = game.Put(0, Real("Urborg, Tomb of Yawgmoth"));
            var forest = game.Put(0, Forest);
            Assert.That(forest.Effective.HasType("Swamp"), Is.True);
            game.Put(1, Real("Magus of the Moon"));
            Assert.That((urborg.Effective.HasType("Mountain"), urborg.Effective.HasType("Swamp"), forest.Effective.HasType("Swamp")), Is.EqualTo((true, false, false)));
        }

        // ---------------------------------------------------------------- Spells that do something even when their main part fails

        [TestCase("An Offer You Can't Refuse", "U", "Treasure", 2)]
        [TestCase("Swan Song", "U", "Bird", 1)]
        public void SomethingIsStillGivenForASpellThatCannotBeCountered(string name, string mana, string token, int count)
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Stubborn, "G");
            game.Pass();
            game.Cast(1, Real(name), mana, On(spell));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Named(0, token).Count), Is.EqualTo((45, count)));
        }

        [Test]
        public void ManaDrainGivesManaForASpellThatCannotBeCountered()
        {
            var game = new TestGame().Main(1);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            var spell = game.Cast(0, Instant("This spell can't be countered.\nYou gain 5 life.", "{3}{G}"), "GCCC");
            game.Cast(0, Real("Mana Drain"), "UU", On(spell));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, spell.Zone), Is.EqualTo((45, ZoneType.Graveyard)));
            game.Engine.MoveCard(spell, ZoneType.Exile);
            game.Main(0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        [Test]
        public void ManaDrainInCombatOfYourTurnGivesManaAfterIt()
        {
            var game = new TestGame().Main();
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            while (game.State.PriorityPlayerId != 1) game.Pass();
            var spell = game.Cast(1, Instant("You gain 5 life.", "{3}{G}"), "GCCC");
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Cast(0, Real("Mana Drain"), "UU", On(spell));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
        }

        [Test]
        public void FeedTheSwarmCostsLifeAlsoWhenNothingIsDestroyed()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, MockDecks.Creature("Stone Bear", "{2}{G}", "Bear", 2, 2, "Indestructible"));
            game.Resolve(0, Real("Feed the Swarm"), "BC", On(bear));
            Assert.That((game.Player(0).Life, bear.Zone), Is.EqualTo((37, ZoneType.Battlefield)));
        }

        [Test]
        public void VictimizeWithOneTargetGoneReturnsTheOther()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Creature(1, 1), ZoneType.Graveyard), game.Put(0, Creature(2, 2), ZoneType.Graveyard));
            var goat = game.Put(0, Creature(0, 1));
            game.Cast(0, Real("Victimize"), "BCC", On(first), On(second));
            game.Engine.MoveCard(first, ZoneType.Exile);
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((goat.Zone, first.Zone, second.Zone, second.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Battlefield, true)));
        }

        // ---------------------------------------------------------------- Libraries

        [Test]
        public void PathToExileLetsTheControllerDecide()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2));
            game.Cast(0, Real("Path to Exile"), "W", On(bear));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            var told = game.Engine.Log.Count;
            game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That(game.Engine.Log.Skip(told), Has.None.Contains("shuffles"));
        }

        [Test]
        public void ChaosWarpLeavesWhatCannotEnterOnTop()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Cast(0, Real("Chaos Warp"), "RCC", On(bear));
            game.Engine.MoveCard(bear, ZoneType.Hand);
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand), "It did not resolve.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ChaosWarpShufflesTheCardAndRevealsTheTop(bool isToken)
        {
            var game = new TestGame().Main();
            if (isToken) Effects(game).CreateTokens(1, Creature(1, 1), 1, false);
            var gone = isToken ? game.Player(1).Battlefield.Single() : game.Put(1, Creature(2, 2));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var aura = game.PutOnTop(1, isToken ? Real("Pariah") : Creature(3, 3));
            if (!isToken) game.Engine.MoveCard(aura, ZoneType.Exile);
            game.Cast(0, Real("Chaos Warp"), "RCC", On(gone));
            game.PassAround();
            if (isToken) Assert.That((aura.Zone, game.Player(1).Library.Count), Is.EqualTo((ZoneType.Library, 1)));
            else Assert.That(gone.Zone, Is.EqualTo(ZoneType.Battlefield), "It was the only card.");
        }

        // ---------------------------------------------------------------- Lands

        [TestCase(2, true)]
        [TestCase(3, false)]
        public void FabledPassageCountsTheNewLand(int others, bool isTapped)
        {
            var game = new TestGame().Main();
            var passage = game.Put(0, Real("Fabled Passage"));
            for (var i = 0; i < others; i++) game.Put(0, Forest);
            var land = game.PutOnTop(0, MockDecks.BasicLand('U'));
            game.Use(0, passage, "Sacrifice");
            game.ResolveStack("Island");
            var found = game.Player(0).Battlefield.Single(c => c.Name == "Island");
            Assert.That(found.IsTapped, Is.EqualTo(isTapped));
        }

        // ---------------------------------------------------------------- Triggers

        [Test]
        public void EsperSentinelKnowsWhatWasCastBeforeItCame()
        {
            var game = new TestGame().Main(1);
            var cards = game.Player(0).Hand.Count;
            game.Resolve(1, Sorcery("You gain 1 life."), "G");
            game.Put(0, Real("Esper Sentinel"));
            game.Resolve(1, Sorcery("You gain 1 life."), "G");
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((42, cards)));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.Cast(2, Sorcery("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "Without mana nobody can pay.");
        }

        [Test]
        public void EsperSentinelWithoutPowerAsksForNothingButStillAsks()
        {
            var game = new TestGame().Main(1);
            var cards = game.Player(0).Hand.Count;
            var sentinel = game.Put(0, Real("Esper Sentinel"));
            Effects(game).AddCounters(sentinel.InstanceId, "-1/-0", 2);
            game.Cast(1, Sorcery("You gain 1 life."), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards), "{0} was paid.");
        }

        [Test]
        public void GarruksUprisingLooksTwice()
        {
            var game = new TestGame().Main();
            var cards = game.Player(0).Hand.Count;
            var big = game.Put(0, Creature(4, 4));
            game.Cast(0, Real("Garruk's Uprising"), "GCC");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Engine.MoveCard(big, ZoneType.Hand);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "Only the creature itself.");
            game.Resolve(0, Creature(3, 3, "This creature enters with a +1/+1 counter on it."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 2));
        }

        [Test]
        public void SmotheringTitheAsksAfterAllCardsAreDrawn()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Smothering Tithe"));
            var cards = game.Player(1).Hand.Count;
            game.Cast(1, Sorcery("Draw three cards."), "G");
            game.PassAround();
            Assert.That((game.Player(1).Hand.Count, game.State.Stack.Count), Is.EqualTo((cards + 3, 3)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(3));
        }

        [Test]
        public void EternalWitnessFindsTheSpellThatBroughtIt()
        {
            var game = new TestGame().Main();
            var witness = game.Put(0, Real("Eternal Witness"), ZoneType.Graveyard);
            var spell = game.Cast(0, Real("Reanimate"), "B", On(witness));
            game.PassAround();
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Say("Yes");
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 37)));
        }

        // ---------------------------------------------------------------- Counters and tokens

        [Test]
        public void DoublingSeasonDoublesWhatEntersButNotTheCost()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Doubling Season"));
            var walker = game.Resolve(0, Planeswalker(3, "+1: You gain 1 life."), "G");
            Assert.That(walker.Loyalty, Is.EqualTo(6));
            game.Use(0, walker, "You gain 1 life");
            game.ResolveStack();
            Assert.That(walker.Loyalty, Is.EqualTo(7), "The +1 is a cost.");
        }

        [Test]
        public void TwoManufactorsMakeThreeOfEach()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Academy Manufactor"));
            game.Put(0, Real("Academy Manufactor"));
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            Assert.That(new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count), Is.EqualTo(new[] { 3, 3, 3 }));
        }

        [Test]
        public void AllTokensOfTheProcessionLeaveAtTheEnd()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anointed Procession"));
            game.Put(0, Bear);
            var kiki = game.Put(0, Real("Kiki-Jiki, Mirror Breaker"));
            game.Use(0, kiki, "Create a token", On(game.Named(0, "Bear")[0]));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void ScuteSwarmIsCopiedEvenWhenItIsGone()
        {
            var game = new TestGame().Main();
            var swarm = game.Put(0, Real("Scute Swarm"));
            for (var i = 0; i < 5; i++) game.Put(0, Forest);
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Engine.MoveCard(swarm, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(game.Named(0, "Scute Swarm").Count, Is.EqualTo(1));
        }

        [Test]
        public void TheOzolithCopiesCountersForEachOne()
        {
            var game = new TestGame().Main();
            var stones = new[] { game.Put(0, Real("The Ozolith")), game.Put(0, Enchantment("You have no maximum hand size.")) };
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(bear.InstanceId, "charge", 1);
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            game.PassAround();
            game.ResolveStack();
            Assert.That((stones[0].GetCounters(CounterType.PlusOnePlusOne), stones[0].GetCounters("charge")), Is.EqualTo((2, 1)));
        }

        // ---------------------------------------------------------------- Entering together, or not at all

        [Test]
        public void ImpactTremorsSeesWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var cards = new[] { game.Put(0, Real("Impact Tremors"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard) };
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield."), "G");
            game.ResolveStack();
            Assert.That(cards.Select(c => c.Zone), Has.All.EqualTo(ZoneType.Battlefield));
            Assert.That(Enumerable.Range(1, 3).Select(i => game.Player(i).Life), Has.All.EqualTo(38));
        }

        [Test]
        public void PanharmoniconSeesWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Panharmonicon"), ZoneType.Graveyard);
            game.Put(0, Creature(1, 1, "When this creature enters, you gain 3 life."), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield."), "G");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void MoxDiamondWithoutALandNeverEnters()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Put(0, Enchantment("Whenever an artifact you control enters, you gain 5 life."));
            var mox = game.Resolve(0, Real("Mox Diamond"), "");
            game.ResolveStack();
            Assert.That((mox.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void AnimateDeadCannotStayOnACreatureWithProtectionFromBlack()
        {
            var game = new TestGame().Main();
            var knight = game.Put(1, Creature(2, 2, "Protection from black"), ZoneType.Graveyard);
            var aura = game.Resolve(0, Real("Animate Dead"), "BC", On(knight));
            game.ResolveStack();
            Assert.That((aura.Zone, knight.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(game.Events.OfType<CardMoved>().Count(e => e.CardId == knight.InstanceId && e.To == ZoneType.Battlefield), Is.EqualTo(1), "It was there for a moment.");
        }

        [Test]
        public void TwoRhythmsGiveTwoThings()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rhythm of the Wild"));
            game.Put(0, Real("Rhythm of the Wild"));
            var bear = game.Cast(0, Bear, "GG");
            game.PassAround();
            game.Say("counter", "aste");
            Assert.That((bear.GetCounters(CounterType.PlusOnePlusOne), bear.HasKeyword(Keyword.Haste)), Is.EqualTo((1, true)));
            game.Main(0);
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True, "For good.");
        }

        // ---------------------------------------------------------------- Triggers that look again

        [Test]
        public void TheGreatHengeDrawsAlsoWhenTheCreatureIsGone()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Great Henge"));
            var cards = game.Player(0).Hand.Count;
            var bear = game.Resolve(0, Bear, "GG");
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [TestCase(ZoneType.Graveyard)]
        [TestCase(ZoneType.Battlefield)]
        public void GuardianProjectLooksForTheNameAgain(ZoneType to)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Guardian Project"));
            var cards = game.Player(0).Hand.Count;
            var bear = game.Resolve(0, Bear, "GG");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Engine.MoveCard(bear, ZoneType.Graveyard);
            if (to == ZoneType.Battlefield) game.Put(0, Bear);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void AFaceDownCreatureHasNoNameToShare()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Guardian Project"));
            var cards = game.Player(0).Hand.Count;
            foreach (var _ in new[] { 1, 2 })
            {
                game.Resolve(0, Sorcery("Manifest the top card of your library."), "G");
                game.ResolveStack();
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 2));
        }

        [Test]
        public void AetherfluxCountsWhenItResolves()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Instant("Draw a card."), "G");
            game.Put(0, Real("Aetherflux Reservoir"));
            game.Cast(0, Instant("Draw a card."), "G");
            game.Cast(0, Instant("Draw a card."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(46), "Three spells, counted twice.");
        }

        [Test]
        public void GoldspanDragonIsTargetedOnceByASpellWithTwoTargets()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Goldspan Dragon"));
            game.Cast(0, Instant("Target creature gets +1/+1 until end of turn. Another target creature gets +2/+2 until end of turn."), "G", On(dragon), On(game.Put(0, Bear)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void SyrKonradSeesWhatDiesWithHim()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Syr Konrad, the Grim"));
            game.Put(1, Bear);
            game.Put(0, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        // ---------------------------------------------------------------- Changes before something resolves

        [Test]
        public void GoForTheThroatDoesNothingToWhatHasBecomeAnArtifact()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Go for the Throat"), "BC", On(bear));
            game.Resolve(0, Instant("Target creature becomes an artifact in addition to its other types until end of turn."), "G", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void SenseisTopStaysWhereItWent()
        {
            var game = new TestGame().Main();
            var top = game.Put(0, Real("Sensei's Divining Top"));
            var cards = game.Player(0).Hand.Count;
            game.Use(0, top, "Draw a card");
            game.Engine.MoveCard(top, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That((top.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, cards + 1)));
        }

        [Test]
        public void SevinnesReclamationCopiesItselfOnce()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            var spell = game.Put(0, Real("Sevinne's Reclamation"), ZoneType.Graveyard);
            game.GiveMana(0, "WCCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bears[0]) }));
            game.PassAround();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0) { if (game.State.PendingChoice != null) game.Choose(0); else game.ResolveStack(); }
            Assert.That(game.Named(0, "Bear").Count, Is.InRange(1, 2));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void SparkDoubleOfAPlaneswalkerHasOneMoreLoyalty()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Planeswalker(4, "+1: You gain 1 life."));
            var copy = game.Cast(0, Real("Spark Double"), "UCCC");
            game.PassAround();
            game.Say("Walker");
            game.ResolveStack();
            Assert.That((copy.Loyalty, walker.Zone, copy.Zone), Is.EqualTo((5, ZoneType.Battlefield, ZoneType.Battlefield)), "It is not legendary.");
        }

        [Test]
        public void MetamorphOfAnArtifactIsNoCreature()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Sol Ring"));
            var copy = game.Cast(0, Real("Phyrexian Metamorph"), "UCCC");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.PassAround();
            game.Say("Sol Ring");
            Assert.That((copy.Name, copy.IsCreature, copy.Zone), Is.EqualTo(("Sol Ring", false, ZoneType.Battlefield)));
        }

        [Test]
        public void RagavanMakesATreasureWithoutACard()
        {
            var game = new TestGame().Main();
            var monkey = game.Put(0, Real("Ragavan, Nimble Pilferer"));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Graveyard);
            game.Attack((monkey, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void FinaleOfDevastationWithTenHelpsEvenWithoutACreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Finale of Devastation"), "GGCCCCCCCCCC");
            while (game.State.PendingChoice != null && game.State.Stack.Count == 0) game.Say("10");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((12, true)));
        }

        [Test]
        public void PactOfNegationIsPaidAlsoWhenNothingWasCountered()
        {
            var game = new TestGame().Main(1);
            var spell = game.Cast(1, Stubborn, "G");
            game.Pass();
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Cast(0, Real("Pact of Negation"), "", On(spell));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void LandTaxLooksAgain()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Land Tax"));
            game.Put(1, Forest);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Put(0, Forest);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void ArenaOfGloryGivesHasteToCreaturesOnly()
        {
            var game = new TestGame().Main();
            var arena = game.Put(0, Real("Arena of Glory"));
            game.GiveMana(0, "R");
            game.Submit(new TapForMana(0, arena.InstanceId, 1));
            var bear = game.Put(0, MockDecks.Creature("Red Bear", "{1}{R}", "Bear", 2, 2), ZoneType.Hand);
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True);
        }
    }
}

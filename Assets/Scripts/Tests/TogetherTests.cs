using System;
using System.Collections.Generic;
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
    /// Several players who choose or do something at the same time (101.4, 608.2e, 608.2f and 701.23i), cards that search a library in a way of
    /// their own, and tokens that are created together (111 and 701.7).
    /// </summary>
    public sealed class TogetherTests
    {
        private const string Mourner = "Whenever a creature dies, you gain 1 life.";
        private const string Greeter = "Whenever another creature enters, you gain 1 life.";

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static CardDefinition Plain(string name) => MockDecks.Creature(name, "{G}", "Beast", 1, 1);
        private static string Lives(TestGame game) => string.Join(",", game.State.Players.Select(p => p.Life));
        private static string Hands(TestGame game) => string.Join(",", game.State.Players.Select(p => p.Hand.Count));
        private static string Boards(TestGame game) => string.Join(",", game.State.Players.Select(p => p.Battlefield.Count));

        private static void EmptyHands(TestGame game)
        {
            foreach (var player in game.State.Players) Effects(game).MoveCards(player.Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);
        }

        /// <summary>Resolves what is on the stack. Whoever is asked gives the next answer in the list, and before each answer it is checked that nothing has happened yet.</summary>
        /// <returns>Who was asked, one after the other.</returns>
        private static string Decide(TestGame game, Func<bool> isUntouched, params string[] answers)
        {
            var asked = new List<int>();
            if (game.State.PendingChoice == null) game.PassAround();
            foreach (var answer in answers)
            {
                Assert.That(game.State.PendingChoice, Is.Not.Null, $"Nobody is asked about \"{answer}\".");
                Assert.That(isUntouched(), Is.True, $"Something happened before \"{answer}\".");
                asked.Add(game.State.DecisionPlayerId);
                var option = game.Options.FindIndex(o => o.Contains(answer));
                Assert.That(option, Is.GreaterThanOrEqualTo(0), $"\"{answer}\" is not one of: {string.Join(" / ", game.Options)}");
                game.Choose(option);
            }
            return string.Join(",", asked);
        }

        private static CardInstance Announce(TestGame game, int player, string name, string mana, int? x = null, params GameTarget[] targets)
        {
            var card = game.Put(player, Real(name), ZoneType.Hand);
            game.GiveMana(player, mana);
            game.Submit(new CastSpell(player, card.InstanceId, 0, targets, x: x));
            return card;
        }

        // ---------------------------------------------------------------- Everybody decides, and then it happens

        [Test]
        public void KillingWaveIsPaidWhenEverybodyHasDecided()
        {
            var game = new TestGame().Main();
            var mourner = game.Put(0, Creature(1, 1, Mourner));
            var (one, two) = (game.Put(1, Plain("First")), game.Put(1, Plain("Second")));
            Announce(game, 0, "Killing Wave", "BCC", x: 2);
            var asked = Decide(game, () => Lives(game) == "40,40,40,40" && game.State.Battlefield.Count() == 3, "Sacrifice it", "Pay 2 life", "Sacrifice it");
            Assert.That(asked, Is.EqualTo("0,1,1"));
            Assert.That(new[] { mourner, one, two }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard }));
            game.ResolveStack();
            Assert.That(Lives(game), Is.EqualTo("42,38,40,40"), "The mourner leaves together with the other creature and sees both die.");
        }

        [Test]
        public void KillingWaveAsksOnlyWhoHasEnoughLife()
        {
            var game = new TestGame().Main();
            game.Player(1).Life = 5;
            for (var i = 0; i < 3; i++) game.Put(1, Plain("Beast " + i));
            Announce(game, 0, "Killing Wave", "BCC", x: 2);
            Assert.That(Decide(game, () => game.Player(1).Life == 5, "Pay", "Pay"), Is.EqualTo("1,1"));
            Assert.That((game.Player(1).Life, game.Player(1).Battlefield.Count), Is.EqualTo((1, 2)));
        }

        [Test]
        public void OrzhovAdvokistGivesAllCountersAtOnce()
        {
            var game = new TestGame().Main();
            var advokist = game.Put(0, Real("Orzhov Advokist"));
            var bear = game.Put(1, Bear);
            game.Put(1, Real("All Will Be One"));
            game.Put(2, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var asked = Decide(game, () => Counters(advokist) + Counters(bear) == 0, "Orzhov Advokist", "Bear", "No counters");
            Assert.That((asked, Counters(advokist), Counters(bear)), Is.EqualTo(("0,1,2", 2, 2)));
            // Each player puts the counters there, so this is about the bear only.
            Assert.That(game.State.PendingChoice, Is.Not.Null, "All Will Be One needs a target.");
            game.Say(game.Player(0).Name);
            game.ResolveStack();
            Assert.That(Lives(game), Is.EqualTo("38,40,40,40"));
        }

        [Test]
        public void ImposingGrandeurDiscardsAllHandsBeforeAnybodyDraws()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            foreach (var player in new[] { 0, 1 }) for (var i = 0; i < player + 1; i++) game.Put(player, Forest, ZoneType.Hand);
            foreach (var player in new[] { 0, 1, 2 }) game.Put(player, MockDecks.Card("Leader " + player, "{" + (player + 2) + "}", "Legendary Creature — Bear", "", 2, 2), ZoneType.Command, isCommander: true);
            Announce(game, 0, "Imposing Grandeur", "CCCCR");
            var before = game.State.History.Count;
            var asked = Decide(game, () => Hands(game) == "1,2,0,0", "Discard and draw", "Discard and draw", "Keep your hand", "Keep your hand");
            Assert.That((asked, Hands(game)), Is.EqualTo(("0,1,2,3", "2,3,0,0")));
            var events = game.State.History.Skip(before).Select(e => e.Type).ToList();
            Assert.That(events.FindLastIndex(e => e == TriggerType.Discards), Is.LessThan(events.FindIndex(e => e == TriggerType.DrawsCard)));
        }

        [Test]
        public void WillOfTheJeskaiKeepsAllHandsUntilEverybodyHasDecided()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            foreach (var player in new[] { 0, 1 }) game.Put(player, Forest, ZoneType.Hand);
            Announce(game, 0, "Will of the Jeskai", "CCCR");
            if (game.State.PendingChoice != null) game.Say("discard their hand");
            var asked = Decide(game, () => Hands(game) == "1,1,0,0", "Yes", "Yes", "Yes", "No");
            Assert.That((asked, Hands(game)), Is.EqualTo(("0,1,2,3", "5,5,5,0")), "An empty hand can be discarded, too.");
        }

        [Test]
        public void TemptWithReflectionsGivesAllOpponentsTheirTokensAtOnce()
        {
            var game = new TestGame().Main();
            var greeter = game.Put(0, Creature(1, 1, Greeter));
            game.Cast(0, Real("Tempt with Reflections"), "CCCU", On(greeter));
            Assert.That(Decide(game, () => Boards(game) == "2,0,0,0", "Yes", "Yes", "No"), Is.EqualTo("1,2,3"));
            game.ResolveStack();
            Assert.That(Boards(game), Is.EqualTo("4,1,1,0"));
            // The first token is seen by one creature. The two of the opponents see each other, and are seen by two creatures of yours. Then you get
            // one token for each of the two opponents, one after the other.
            Assert.That(Lives(game), Is.EqualTo("50,43,43,40"));
        }

        [Test]
        public void AcererakTakesAllCreaturesAtOnce()
        {
            var game = new TestGame().Main();
            var lich = game.Put(0, Real("Acererak the Archlich"));
            var mourner = game.Put(1, Creature(1, 1, Mourner));
            var bear = game.Put(2, Bear);
            game.Attack((lich, At(3)));
            var asked = Decide(game, () => mourner.Zone == ZoneType.Battlefield && game.Named(0, "Zombie").Count == 0, "Sacrifice", "Sacrifice");
            Assert.That((asked, mourner.Zone, bear.Zone, game.Named(0, "Zombie").Count), Is.EqualTo(("1,2", ZoneType.Graveyard, ZoneType.Graveyard, 1)));
            game.Notice();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The mourner sees both creatures leave.");
        }

        [Test]
        public void ClackbridgeTrollRewardsYouOnlyOnce()
        {
            var game = new TestGame().Main();
            var troll = game.Put(0, Real("Clackbridge Troll"));
            var mourner = game.Put(1, Creature(1, 1, Mourner));
            var bear = game.Put(3, Bear);
            var cards = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            var asked = Decide(game, () => mourner.Zone == ZoneType.Battlefield && !troll.IsTapped, "Sacrifice", "Sacrifice");
            Assert.That((asked, mourner.Zone, bear.Zone, troll.IsTapped), Is.EqualTo(("1,3", ZoneType.Graveyard, ZoneType.Graveyard, true)));
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((43, cards + 1)));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(42));
        }

        [Test]
        public void BrowbeatHurtsAllVolunteersAtOnce()
        {
            var game = new TestGame().Main();
            var cards = game.Player(0).Hand.Count;
            Announce(game, 0, "Browbeat", "CCR", null, At(0));
            var hand = game.Player(0).Hand.Count;
            var asked = Decide(game, () => Lives(game) == "40,40,40,40", "No", "Yes", "No", "Yes");
            Assert.That((asked, Lives(game), hand, game.Player(0).Hand.Count), Is.EqualTo(("0,1,2,3", "40,35,40,35", cards, cards)));
        }

        [Test]
        public void PoxLetsEverybodyChooseBeforeAnybodyDiscards()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            foreach (var player in new[] { 0, 1 }) foreach (var card in new[] { Bear, Forest, Forest }) game.Put(player, card, ZoneType.Hand);
            Announce(game, 0, "Pox", "BBB");
            game.PassAround();
            Assert.That(Lives(game), Is.EqualTo("26,26,26,26"));
            Assert.That(Decide(game, () => Hands(game) == "3,3,0,0", "Bear", "Forest"), Is.EqualTo("0,1"));
            Assert.That(Hands(game), Is.EqualTo("2,2,0,0"));
            Assert.That(game.Player(1).Graveyard.Single().Name, Is.EqualTo("Forest"));
        }

        [Test]
        public void HeartwoodStorytellerDrawsWhenAllOpponentsHaveDecided()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            game.Put(1, Real("Heartwood Storyteller"));
            game.Cast(0, Sorcery("You gain 1 life."), "G");
            Assert.That(Decide(game, () => Hands(game) == "0,0,0,0", "Yes", "No", "Yes"), Is.EqualTo("1,2,3"));
            Assert.That(Hands(game), Is.EqualTo("0,1,0,1"));
        }

        [Test]
        public void KozilekLetsBothPlayersChooseBeforeAnyCardMoves()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            foreach (var player in new[] { 0, 1 }) foreach (var name in new[] { "One", "Two", "Three" }) game.Put(player, Plain(name), ZoneType.Hand);
            Announce(game, 0, "Kozilek, the Broken Reality", "CCCCCCCCC");
            game.Say(game.Player(0).Name, game.Player(1).Name);
            Assert.That(Decide(game, () => Hands(game) == "3,3,0,0", "One", "Two", "Three", "One"), Is.EqualTo("0,0,1,1"));
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Single().Name), Is.EqualTo((1 + 4, "Two")));
            Assert.That(game.State.Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(4));
        }

        [Test]
        public void MasterOfCeremoniesGivesToBoth()
        {
            var game = new TestGame().Main();
            EmptyHands(game);
            game.Put(0, Real("Master of Ceremonies"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hands = Hands(game).Split(',').Select(int.Parse).ToList();
            Assert.That(Decide(game, () => Boards(game) == "1,0,0,0", "Money", "Money", "Secrets"), Is.EqualTo("1,2,3"));
            Assert.That(Enumerable.Range(0, 4).Select(p => game.Named(p, "Treasure").Count), Is.EqualTo(new[] { 2, 1, 1, 0 }));
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 1, 0, 0, 1 }));
        }

        [Test]
        public void ObNixilisSeesEverybodyLoseLifeAtOnce()
        {
            var game = new TestGame().Main();
            var demon = game.Put(0, Real("Ob Nixilis, Captive Kingpin"));
            game.Resolve(0, Sorcery("Each opponent loses 1 life."), "G");
            game.ResolveStack();
            Assert.That((Lives(game), Counters(demon)), Is.EqualTo(("40,39,39,39", 1)));
        }

        // ---------------------------------------------------------------- Searches

        [Test]
        public void SchemingSymmetryLetsBothChooseBeforeAnythingMoves()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Plain("Mine"), ZoneType.Library), game.Put(1, Plain("Theirs"), ZoneType.Library));
            Announce(game, 0, "Scheming Symmetry", "B", null, At(1), At(0));
            var before = game.Player(0).Library.ToList();
            Assert.That(Decide(game, () => game.Player(0).Library.SequenceEqual(before), "Mine", "Theirs"), Is.EqualTo("0,1"), "In turn order, and not in the order of the targets.");
            Assert.That((game.Player(0).Library[0], game.Player(1).Library[0]), Is.EqualTo((mine, theirs)));
        }

        [Test]
        public void SchemingSymmetryHasToFindSomething()
        {
            var game = new TestGame().Main();
            game.Put(0, Plain("Mine"), ZoneType.Library);
            Announce(game, 0, "Scheming Symmetry", "B", null, At(1), At(0));
            game.PassAround();
            Assert.That(game.Options.All(o => o.StartsWith("Find ")) && !game.Options.Contains("Find nothing"), Is.True, "\"A card\" without any quality has to be found (701.23d).");
        }

        [TestCase("Scheming Symmetry", "B")]
        [TestCase("Long-Term Plans", "CCU")]
        [TestCase("Entomb", "B")]
        [TestCase("Beseech the Mirror", "CBBB")]
        [TestCase("Doomsday", "BBB")]
        [TestCase("Intuition", "CCU")]
        public void OppositionAgentTakesWhatIsFound(string name, string mana)
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Opposition Agent"));
            var prize = game.Put(0, Plain("Prize"), ZoneType.Library);
            var targets = name == "Scheming Symmetry" ? new[] { At(0), At(1) } : name == "Intuition" ? new[] { At(1) } : new GameTarget[0];
            Announce(game, 0, name, mana, null, targets);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "The agent decides for whoever searches.");
            game.Say("Prize");
            Assert.That(game.State.PendingChoice == null || game.State.DecisionPlayerId == 1, Is.True);
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((prize.Zone, game.Player(0).Graveyard.Contains(prize)), Is.EqualTo((ZoneType.Exile, false)));
            Assert.That(prize.IsFaceDown || prize.IsHidden, Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "W");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == prize.InstanceId), Is.True, "With mana of any type.");
        }

        [Test]
        public void OppositionAgentLeavesNothingOfDoomsday()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Opposition Agent"));
            game.Put(0, Bear, ZoneType.Graveyard);
            Announce(game, 0, "Doomsday", "BBB");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Player(0).Library.Count, game.Player(0).Graveyard.Single().Name, game.Player(0).Life), Is.EqualTo((0, "Doomsday", 20)), "Everything that was not found is exiled by the spell.");
        }

        [Test]
        public void AvenMindcensorShowsOnlyFourCardsToAnySearch()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Aven Mindcensor"));
            game.Put(0, Plain("Deep"), ZoneType.Library);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Plain("Top " + i));
            Announce(game, 0, "Long-Term Plans", "CCU");
            game.PassAround();
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find Top 0", "Find Top 1", "Find Top 2", "Find Top 3" }));
            game.Say("Top 2");
            Assert.That(game.Player(0).Library[2].Name, Is.EqualTo("Top 2"));
        }

        [Test]
        public void LeoninArbiterStopsEverySearch()
        {
            var game = new TestGame().Main();
            var salvaged = game.Put(0, Plain("Lost"), ZoneType.Graveyard);
            game.Put(0, Plain("Lost"), ZoneType.Library);
            game.Put(1, Real("Leonin Arbiter"));
            var hand = game.Player(0).Hand.Count;
            Announce(game, 0, "Secret Salvage", "CCCBB", null, On(salvaged));
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, salvaged.Zone, game.Player(0).Hand.Count), Is.EqualTo((true, ZoneType.Exile, hand)));
        }

        [Test]
        public void SecretSalvageFindsAllWithTheSameName()
        {
            var game = new TestGame().Main();
            var salvaged = game.Put(0, Plain("Lost"), ZoneType.Graveyard);
            for (var i = 0; i < 3; i++) game.Put(0, Plain("Lost"), ZoneType.Library);
            Announce(game, 0, "Secret Salvage", "CCCBB", null, On(salvaged));
            Decide(game, () => game.Player(0).Hand.All(c => c.Name != "Lost"), "Find Lost", "Find Lost", "Find nothing more");
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Lost"), Is.EqualTo(2));
        }

        [Test]
        public void KassandraAlsoLooksInHandAndGraveyard()
        {
            var game = new TestGame().Main();
            var spear = MockDecks.Card("The Spear of Leonidas", "{2}", "Legendary Artifact — Equipment", "Equip {2}");
            var held = game.Put(0, spear, ZoneType.Hand);
            game.Put(0, spear, ZoneType.Graveyard);
            game.Put(0, spear, ZoneType.Library);
            game.Resolve(0, Real("Kassandra, Eagle Bearer"), "CRW");
            game.PassAround();
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Find The Spear of Leonidas", "Find The Spear of Leonidas (hand)", "Find The Spear of Leonidas (graveyard)", "Find nothing" }));
            game.Say("(hand)");
            Assert.That(held.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LongTermPlansPutTheCardOnTheBottomOfASmallLibrary()
        {
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            var plan = game.PutOnTop(0, Plain("Plan"));
            Effects(game).MoveCards(game.Player(0).Library.Skip(2).Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            Announce(game, 0, "Long-Term Plans", "CCU");
            game.PassAround();
            game.Say("Plan");
            Assert.That((game.Player(0).Library.Count, game.Player(0).Library.Last()), Is.EqualTo((2, plan)));
        }

        [Test]
        public void KrosanVergeFindsAForestAndAPlains()
        {
            var game = new TestGame().Main();
            var verge = game.Put(0, Real("Krosan Verge"));
            var plains = game.Put(0, MockDecks.BasicLand('W'), ZoneType.Library);
            game.GiveMana(0, "CC");
            game.Use(0, verge, "Search");
            Decide(game, () => game.Player(0).Battlefield.Count == 0, "Find Forest", "Find Plains");
            Assert.That(game.Player(0).Battlefield.Select(c => (c.Name, c.IsTapped)), Is.EquivalentTo(new[] { ("Forest", true), (plains.Name, true) }));
        }

        // ---------------------------------------------------------------- Tokens that are created together

        [Test]
        public void TokensOfSeveralKindsEnterTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more tokens you control enter, you gain 1 life."));
            Announce(game, 0, "Farmer Cotton", "GWCC", x: 2);
            game.ResolveStack();
            Assert.That((game.Named(0, "Halfling").Count, game.Named(0, "Food").Count, game.Player(0).Life), Is.EqualTo((2, 2, 41)));
        }

        [Test]
        public void TheTwoWurmsOfWurmcoilEngineStayDifferent()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever one or more tokens you control enter, you gain 1 life."));
            var engine = game.Put(0, Real("Wurmcoil Engine"));
            Effects(game).Destroy(new[] { engine.InstanceId });
            game.Notice();
            game.ResolveStack();
            var wurms = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(wurms.Select(w => (w.HasKeyword(Keyword.Deathtouch), w.HasKeyword(Keyword.Lifelink))), Is.EquivalentTo(new[] { (true, false), (false, true) }));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void DivineVisitationTurnsBothWurmsIntoAngels()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Divine Visitation"));
            var engine = game.Put(0, Real("Wurmcoil Engine"));
            Effects(game).Destroy(new[] { engine.InstanceId });
            game.Notice();
            game.ResolveStack();
            Assert.That(game.Named(0, "Angel").Select(Stats), Is.EqualTo(new[] { (4, 4), (4, 4) }));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2));
        }

        [Test]
        public void ManufactorsMultiplyEachOther()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Real("Academy Manufactor"));
            game.Resolve(0, Sorcery("Create a Food token."), "G");
            Assert.That(new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count), Is.EqualTo(new[] { 3, 3, 3 }));
        }

        [Test]
        public void PeregrinTookAddsAFoodBeforeTheManufactorCounts()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Peregrin Took"));
            game.Put(0, Real("Academy Manufactor"));
            game.Resolve(0, Sorcery("Create a Treasure token."), "G");
            Assert.That(new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count), Is.EqualTo(new[] { 2, 2, 2 }), "The player may choose the better order (616.1).");
        }

        [Test]
        public void XornAddsOneTreasureForAllOfThem()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Xorn"));
            game.Resolve(0, Sorcery("Create three tapped Treasure tokens."), "G");
            Assert.That(game.Named(0, "Treasure").Select(c => c.IsTapped), Is.EqualTo(new[] { true, true, true, true }));
        }

        [Test]
        public void SquirrelsOfChatterfangComeInTheSameWay()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Chatterfang, Squirrel General"));
            game.Resolve(0, Sorcery("Create two tapped 1/1 green Elf creature tokens. They gain haste until end of turn."), "G");
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That(tokens.Select(c => (c.Name, c.IsTapped, c.HasKeyword(Keyword.Haste))), Is.EquivalentTo(new[] { ("Elf", true, true), ("Elf", true, true), ("Squirrel", true, true), ("Squirrel", true, true) }));
        }

        [Test]
        public void IncubatorsEnterWithTheirCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Doubling Season"));
            game.Resolve(0, Sorcery("Incubate 2."), "G");
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(Counters), Is.EqualTo(new[] { 4, 4 }), "Twice as many tokens, and twice as many counters on each.");
        }

        [Test]
        public void SquirrelsThatJoinAnIncubatorGetItsCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Chatterfang, Squirrel General"));
            game.Resolve(0, Sorcery("Incubate 3."), "G");
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(Counters), Is.EqualTo(new[] { 3, 3 }), "What the effect says about the token counts for the Squirrel, too.");
        }

        [Test]
        public void OversimplifyGrowsOnlyTheFractals()
        {
            var game = new TestGame().Main();
            var squirrel = game.Put(0, Real("Chatterfang, Squirrel General"));
            game.Put(1, Bear);
            game.Resolve(0, Real("Oversimplify"), "CCCGU");
            Assert.That(squirrel.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(Enumerable.Range(0, 4).Select(p => string.Join("+", game.Player(p).Battlefield.Select(Counters))), Is.EqualTo(new[] { "3", "2", "", "" }));
        }

        [Test]
        public void FanaticOfMogisWithLifelinkGainsLifeOnce()
        {
            var game = new TestGame().Main();
            var pridemate = game.Put(0, Creature(2, 2, "Whenever you gain life, put a +1/+1 counter on this creature."));
            game.Put(0, Enchantment("Creatures you control have lifelink."));
            game.Resolve(0, Real("Fanatic of Mogis"), "CCCR");
            game.ResolveStack();
            Assert.That((Lives(game), Counters(pridemate)), Is.EqualTo(("43,39,39,39", 1)), "One source that deals damage once (702.15e).");
        }
    }
}

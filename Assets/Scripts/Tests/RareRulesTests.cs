using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Rules that only a few cards need: champion, forecast, and votes for players and creatures.</summary>
    public sealed class RareRulesTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Faerie => MockDecks.Creature("Faerie", "{U}", "Faerie", 1, 1);

        // ---------------------------------------------------------------- Champion (702.72)

        [Test]
        public void AChampionedCardIsAwayUntilTheChampionLeaves()
        {
            var game = new TestGame(2).Main();
            var faerie = game.Put(0, Faerie);
            var land = game.Put(1, Forest);
            var clique = game.Cast(0, Real("Mistbind Clique"), "UCCC");
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Exile Faerie", "Sacrifice Mistbind Clique" }), "Not itself, although it is a Faerie as well.");
            game.Choose(0);
            game.Say("P1");
            game.ResolveStack();
            Assert.That((faerie.Zone, clique.Zone, land.IsTapped), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, true)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(clique));
            game.ResolveStack();
            Assert.That((faerie.Zone, clique.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WithoutAnotherOneItIsSacrificed(bool isThereAnother)
        {
            var game = new TestGame(2).Main();
            var faerie = isThereAnother ? game.Put(0, Faerie) : null;
            game.Put(1, Faerie);
            var clique = game.Cast(0, Real("Mistbind Clique"), "UCCC");
            game.ResolveStack();
            if (isThereAnother) game.Say("Sacrifice Mistbind Clique");
            game.ResolveStack();
            Assert.That((clique.Zone, game.State.PendingChoice == null), Is.EqualTo((ZoneType.Graveyard, true)), "Nothing was championed.");
            if (isThereAnother) Assert.That(faerie.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ProphetsTakeATurnForAMerfolk()
        {
            var game = new TestGame(2).Main();
            var merfolk = game.Put(0, MockDecks.Creature("Merfolk", "{U}", "Merfolk", 1, 1));
            var prophets = game.Put(0, Real("Wanderwine Prophets"));
            game.Fight(prophets, At(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            game.Say("Sacrifice 1 Merfolk");
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.EndsWith("Merfolk")));
            game.ResolveStack();
            Assert.That((merfolk.Zone, game.State.ExtraTurns.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        // ---------------------------------------------------------------- Forecast (702.57)

        [Test]
        public void ForecastWorksFromTheHandOnceInYourUpkeep()
        {
            var game = new TestGame(2);
            var card = game.Put(0, Real("Skyscribing"), ZoneType.Hand);
            game.Main();
            game.GiveMana(0, "UCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId), Is.False, "Not in the main phase.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId), Is.False, "Not in the upkeep of others.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "UUCCCC");
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Submit(new ActivateAbility(0, card.InstanceId, 0));
            game.ResolveStack();
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Hand));
            game.AssertRejected(new ActivateAbility(0, card.InstanceId, 0), "once");
        }

        [Test]
        public void TheTableStopsInTheUpkeepForWhatWorksOnlyThen()
        {
            var game = new TestGame(2).Main(1);
            for (var i = 0; i < 3; i++) game.Put(0, MockDecks.BasicLand('U'));
            game.Put(0, Real("Skyscribing"), ZoneType.Hand);
            var table = new TableGame(game.Engine);
            for (var i = 0; i < 2000 && game.State.ActivePlayerId == 1; i++) table.Tick(0.1f);
            for (var i = 0; i < 20 && !table.IsResponding; i++) table.Tick(0.1f);
            Assert.That((table.IsResponding, game.State.Step, table.GetAllPlays().Count, table.MainButton?.Text), Is.EqualTo((true, TurnStep.Upkeep, 1, "Go On")));
        }

        [Test]
        public void NecrologiaCanBeCastAfterEndTurn()
        {
            var game = new TestGame(2).Main();
            for (var i = 0; i < 5; i++) game.Put(0, MockDecks.BasicLand('B'));
            game.Put(0, Real("Necrologia"), ZoneType.Hand);
            var table = new TableGame(game.Engine);
            for (var i = 0; i < 100 && !table.IsWaitingForYou; i++) table.Tick(0.1f);
            Assert.That(table.MainButton.Text, Is.EqualTo("End Turn"));
            table.MainButton.Press();
            for (var i = 0; i < 100 && !table.IsResponding; i++) table.Tick(0.1f);
            Assert.That((game.State.ActivePlayerId, game.State.Step), Is.EqualTo((0, TurnStep.EndStep)));
        }

        // ---------------------------------------------------------------- Votes (701.38)

        [Test]
        public void MobVerdictHurtsWhoGetsVotes()
        {
            var game = new TestGame(3).Main();
            var (yours, theirs, last) = (game.Put(0, Bear), game.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4)), game.Put(2, Bear));
            game.Cast(0, Real("Mob Verdict"), "RRCCCC");
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "P1", "P2" }), "Another player, so not yourself.");
            game.Say("P1");
            Assert.That((game.State.DecisionPlayerId, game.Engine.Log.Any(l => l.Contains("votes for"))), Is.EqualTo((1, false)), "The votes are secret until the end.");
            game.Say("P0");
            var cards = game.Player(0).Hand.Count;
            game.Say("P1");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 36, 40 }));
            Assert.That((yours.Zone, theirs.Zone, last.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield)));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1), "One vote was for you.");
            Assert.That(game.Engine.Log.Any(l => l.Contains("P1 for P0")), Is.True);
        }

        [Test]
        public void CirdanGivesCardsToWhoGetsVotesAndPermanentsToOthers()
        {
            var game = new TestGame(3).Main();
            foreach (var player in new[] { 0, 1, 2 }) game.Put(player, Bear, ZoneType.Hand);
            var cirdan = game.Put(0, Real("Círdan the Shipwright"));
            var cards = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Attack((cirdan, At(1)));
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(3), "Players may vote for themselves.");
            game.Say("P0", "P0", "P2");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "Only P1 has got no vote.");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards[0] + 2));
            Assert.That(game.Player(2).Hand.Count, Is.EqualTo(cards[2] + 1));
            game.Say("Yes");
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Count, game.Named(2, "Bear").Count), Is.EqualTo((0, 1, 0)));
        }

        [Test]
        public void TrespassersGetAStunCounterForEachVote()
        {
            var game = new TestGame(3).Main();
            game.Put(0, MockDecks.Creature("Yours", "{G}", "Bear", 2, 2));
            var (first, second, third) = (game.Put(1, Bear), game.Put(1, MockDecks.Creature("Elk", "{G}", "Elk", 3, 3)), game.Put(2, MockDecks.Creature("Ox", "{G}", "Ox", 2, 4)));
            game.Cast(0, Real("Trap the Trespassers"), "UUCC");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Yours")), Is.False);
            foreach (var name in new[] { "Bear", "Ox", "Bear" }) game.Choose(game.Options.FindIndex(o => o.Contains(name)));
            Assert.That(new[] { first, second, third }.Select(c => (c.IsTapped, c.GetCounters(CounterType.Stun))), Is.EqualTo(new[] { (true, 2), (false, 0), (true, 1) }));
        }

        [Test]
        public void VotesForPlayersCanBeClickedAtTheTable()
        {
            var game = new TestGame(3).Main();
            game.Cast(0, Real("Mob Verdict"), "RRCCCC");
            var table = new TableGame(game.Engine);
            for (var i = 0; i < 100 && table.YourDecision != DecisionType.Choice; i++) table.Tick(0.1f);
            Assert.That((table.GetActions(1).Count, table.GetActions(2).Count, table.GetActions(0).Count), Is.EqualTo((1, 1, 0)));
            Assert.That(table.GetQuestion().Look, Is.EqualTo(QuestionLook.OnTable));
        }

        // ---------------------------------------------------------------- Mana for a player of your choice (rule 605.1a)

        [Test]
        public void VictoryChimesPaysForYourOwnSpellByItself()
        {
            var game = new TestGame(3).Main();
            var chimes = game.Put(0, Real("Victory Chimes"));
            var rock = game.Put(0, MockDecks.Card("Rock", "{1}", "Artifact", ""), ZoneType.Hand);
            game.Submit(new CastSpell(0, rock.InstanceId) { TapsForMana = true });
            Assert.That((chimes.IsTapped, game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, true, 1)));
        }

        [Test]
        public void VictoryChimesGivesManaToAnotherPlayerWithoutTheStack()
        {
            var game = new TestGame(3).Main();
            var chimes = game.Put(0, Real("Victory Chimes"));
            game.Submit(new TapForMana(0, chimes.InstanceId, 1));
            Assert.That((game.State.Stack.Count, string.Join("/", game.Options)), Is.EqualTo((0, "P1/P2")));
            game.Say("P2");
            Assert.That(game.State.Players.Select(p => p.ManaPool.Total), Is.EqualTo(new[] { 0, 0, 1 }));
            Assert.That(chimes.IsTapped, Is.True);
        }

        [Test]
        public void WhoeverGetsManaFromSpectralSearchlightChoosesTheColor()
        {
            var game = new TestGame(3).Main();
            var light = game.Put(0, Real("Spectral Searchlight"));
            var last = light.Effective.ManaOptions.Count - 1;
            game.Submit(new TapForMana(0, light.InstanceId, last));
            game.Say("P1");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Say("{R}");
            Assert.That(game.Player(1).ManaPool.Units.Select(u => u.Type), Is.EqualTo(new[] { ManaType.R }));
            light.IsTapped = false;
            var faerie = game.Put(0, Faerie, ZoneType.Hand);
            game.Submit(new CastSpell(0, faerie.InstanceId) { TapsForMana = true });
            Assert.That((light.IsTapped, game.State.Stack.Count), Is.EqualTo((true, 1)), "For yourself it is a mana ability like that of any other artifact.");
        }

        // ---------------------------------------------------------------- Smaller differences

        [Test]
        public void WorldPermanentsThatEnterTogetherAllGo()
        {
            var game = new TestGame().Main();
            var old = game.Put(1, MockDecks.Card("Old World", "{G}", "World Enchantment", ""));
            foreach (var name in new[] { "First World", "Second World" }) game.Put(0, MockDecks.Card(name, "{G}", "World Enchantment", ""), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all enchantment cards from your graveyard to the battlefield."), "G");
            Assert.That(game.State.Battlefield.Count(c => c.Effective.HasType("World")), Is.EqualTo(0));
            Assert.That((old.Zone, game.Player(0).Graveyard.Count(c => c.Name.EndsWith("World"))), Is.EqualTo((ZoneType.Graveyard, 2)));
            game.Resolve(0, MockDecks.Card("New World", "{G}", "World Enchantment", ""), "G");
            Assert.That(game.State.Battlefield.Count(c => c.Effective.HasType("World")), Is.EqualTo(1));
        }

        [Test]
        public void HelpersOfWaterbendingPayOnlyForThat()
        {
            foreach (var islands in new[] { 2, 3 })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < 8; i++) game.Put(0, MockDecks.Card("Rock " + i, "{1}", "Artifact", ""));
                for (var i = 0; i < islands; i++) game.Put(0, MockDecks.BasicLand('U'));
                var spell = game.Put(0, Real("Spirit Water Revival"), ZoneType.Hand);
                var ways = LegalActionGenerator.GetPlays(game.State, 0).OfType<CastSpell>().Where(c => c.CardId == spell.InstanceId).ToList();
                Assert.That(ways.Count > 0, Is.EqualTo(islands == 3), "The {1} of the spell itself needs mana.");
                if (islands == 2) continue;
                game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
                while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("aterbend") || o.StartsWith("Tap Rock")));
                Assert.That((game.State.Stack.Count, game.Player(0).Battlefield.Count(c => c.IsTapped && c.Name.StartsWith("Rock"))), Is.EqualTo((1, 6)));
            }
        }

        [Test]
        public void ACopyKeepsTheGiftAndWhoHasLeftGetsNone()
        {
            var game = new TestGame().Main();
            var cards = game.Player(3).Hand.Count;
            game.Cast(0, Real("Dawn's Truce"), "WC");
            game.Say("Gift");
            game.Say("P3");
            game.Resolve(0, Instant("Copy target instant spell."), "G", On(game.State.GetCard(game.State.Stack.Single().SourceCardId)));
            game.ResolveStack();
            Assert.That(game.Player(3).Hand.Count, Is.EqualTo(cards + 2));

            var second = game.Put(1, Bear);
            game.Cast(0, Real("Into the Flood Maw"), "U", TestGame.On(second));
            game.Say("Gift");
            game.Say("P3");
            game.Submit(new Concede(3));
            game.ResolveStack();
            Assert.That((second.Zone, Enumerable.Range(0, 3).Sum(i => game.Named(i, "Fish").Count)), Is.EqualTo((ZoneType.Hand, 0)));
        }

        [Test]
        public void OneOrMoreCreaturesThatReturnTogetherTriggerOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Welcome", "{W}", "Enchantment", "Whenever one or more creatures you control enter, you gain 1 life."));
            for (var i = 0; i < 3; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Player(0).Life), Is.EqualTo((3, 41)));
        }
    }
}

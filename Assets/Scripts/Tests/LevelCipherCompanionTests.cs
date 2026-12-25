using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Level up (702.87 and 711), cipher (702.99) and companion (702.139), with the official text of real cards.</summary>
    public sealed class LevelCipherCompanionTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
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

        private static List<ActivateAbility> Abilities(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Where(a => a.CardId == card.InstanceId).ToList();

        private static List<TapForMana> Mana(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<TapForMana>().Where(a => a.CardId == card.InstanceId).ToList();

        // ---------------------------------------------------------------- Level up

        private static void LevelUp(TestGame game, CardInstance card, int times)
        {
            for (var i = 0; i < times; i++)
            {
                game.GiveMana(0, "GG");
                game.Use(0, card, "Level up");
                game.ResolveStack();
            }
        }

        [Test]
        public void JoragaTreespeakerGrowsWithItsLevels()
        {
            var game = Start();
            var elf = game.Put(0, Real("Joraga Treespeaker"));
            var other = game.Put(0, Creature("Archer", "{G}", 1, 1, "Elf"));
            Assert.That((elf.Power, elf.Toughness, Mana(game, 0, elf).Count), Is.EqualTo((1, 1, 0)), "no level");
            LevelUp(game, elf, 1);
            Assert.That((elf.Power, elf.Toughness, Mana(game, 0, elf).Count), Is.EqualTo((1, 2, 1)), "level 1");
            LevelUp(game, elf, 3);
            Assert.That((elf.GetCounters(CounterType.Level), elf.Toughness, Mana(game, 0, other).Count), Is.EqualTo((4, 2, 0)), "level 4");
            LevelUp(game, elf, 1);
            Assert.That((elf.Toughness, Mana(game, 0, elf).Count, Mana(game, 0, other).Count), Is.EqualTo((4, 1, 1)), "level 5 gives it to all Elves, and it is one itself");
        }

        [Test]
        public void LevelsSetTheBasePowerAndToughness()
        {
            var game = Start();
            var elf = game.Put(0, Real("Joraga Treespeaker"));
            ((IGameEffects)game.Engine).AddCounters(elf.InstanceId, CounterType.PlusOnePlusOne, 1);
            LevelUp(game, elf, 1);
            Assert.That((elf.Power, elf.Toughness), Is.EqualTo((2, 3)), "711.4b: the counter is added to 1/2");
        }

        [Test]
        public void LevelUpIsOnlyPossibleAsASorcery()
        {
            var game = Start();
            var elf = game.Put(0, Real("Joraga Treespeaker"));
            game.GiveMana(0, "GG");
            Assert.That(Abilities(game, 0, elf), Is.Not.Empty);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.GiveMana(0, "GG");
            Assert.That(Abilities(game, 0, elf), Is.Empty);
        }

        // ---------------------------------------------------------------- Cipher

        [Test]
        public void HiddenStringsIsEncodedAndCastAgainAfterDamage()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var (land, theirs) = (game.Put(0, TestGame.Forest), game.Put(1, TestGame.Bear));
            var strings = game.Cast(0, Real("Hidden Strings"), "UU", TestGame.On(land), TestGame.On(theirs));
            game.ResolveStack("Yes", "Tap", "Yes", "Tap", "Bear");
            Assert.That((strings.Zone, land.IsTapped, theirs.IsTapped), Is.EqualTo((ZoneType.Exile, true, true)));
            game.Fight(bear, At(1));
            game.PassAround();
            game.ResolveStack("Cast", "Forest", "Bear", "Yes", "Untap", "Yes", "Untap");
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That((strings.Zone, land.IsTapped), Is.EqualTo((ZoneType.Exile, false)), "the card itself stays in exile");
        }

        [Test]
        public void CipherIsAChoiceAndNeedsACreature()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            var theirs = game.Put(1, TestGame.Bear);
            var alone = game.Cast(0, Real("Hidden Strings"), "UU", TestGame.On(land), TestGame.On(theirs));
            game.ResolveStack("Yes", "Tap", "Yes", "Tap");
            Assert.That(alone.Zone, Is.EqualTo(ZoneType.Graveyard), "no creature of its player");
            game.Put(0, TestGame.Bear);
            var refused = game.Cast(0, Real("Hidden Strings"), "UU", TestGame.On(land), TestGame.On(theirs));
            game.ResolveStack("Yes", "Untap", "Yes", "Untap", "None");
            Assert.That(refused.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACreatureThatLeavesLosesTheEncodedSpell()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Whispering Madness"), "UUBB");
            game.ResolveStack("Bear");
            game.Engine.MoveCard(bear, ZoneType.Hand);
            game.Engine.MoveCard(bear, ZoneType.Battlefield);
            bear.SummoningSickness = false;
            game.Fight(bear, At(1));
            game.PassAround();
            Assert.That((game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((0, (ChoiceRequest)null)));
        }

        [Test]
        public void WhisperingMadnessDrawsTheGreatestNumberForEveryone()
        {
            var game = Start();
            game.Put(0, TestGame.Bear, ZoneType.Hand);
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Resolve(0, Real("Whispering Madness"), "UUBB");
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 3, 3, 3, 3 }));
        }

        [Test]
        public void WhoControlsTheEncodedCreatureCastsTheCopy()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Whispering Madness"), "UUBB");
            game.ResolveStack("Bear");
            game.Resolve(0, MockDecks.Card("Give Away", "{U}", "Sorcery", "Target opponent gains control of target creature you control."), "U", At(1), TestGame.On(bear));
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Put(2, TestGame.Bear, ZoneType.Hand);
            game.Fight(bear, At(2));
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Companion

        private static CardDefinition With(CardDefinition card, string colors)
        {
            card.ColorIdentity = colors.Select(c => c.ToString()).ToArray();
            return card;
        }

        private static CardDefinition Boss => Costing(2, With(MockDecks.Card("Boss", "{1}{W}", "Legendary Creature — Human", "", 2, 2), "WB"));
        private static CardDefinition Bear => Costing(2, TestGame.Bear);

        /// <summary>Scryfall says the mana value of every card.</summary>
        private static CardDefinition Costing(int manaValue, CardDefinition card)
        {
            card.Cmc = manaValue;
            return card;
        }

        private static GameEngine Begin(string companion, string colors, IEnumerable<CardDefinition> library)
        {
            var seats = new[]
            {
                new PlayerSeat("P0", new[] { Boss }, library, With(Real(companion), colors)),
                new PlayerSeat("P1", new CardDefinition[0], Enumerable.Repeat(TestGame.Forest, 60))
            };
            var engine = new GameEngine(1, seats, new GameOptions { AutoAssignDamage = true, StartingPlayerId = 0 }, null);
            engine.Start();
            while (engine.State.PendingChoice?.Type == ChoiceType.Mulligan)
            {
                Assert.That(engine.SubmitAction(new ResolveChoice(engine.State.DecisionPlayerId, engine.State.PendingChoice.Id, 0)).Error, Is.Null);
            }
            while (engine.State.Step != TurnStep.PrecombatMain) engine.SubmitAction(new PassPriority(engine.State.DecisionPlayerId));
            return engine;
        }

        [Test]
        public void LurrusWaitsOutsideTheGameAndComesForThree()
        {
            var engine = Begin("Lurrus of the Dream-Den", "WB", Enumerable.Repeat(TestGame.Forest, 60));
            var lurrus = engine.State.GetPlayer(0).CommandZone.Single(c => c.IsCompanion);
            Assert.That(lurrus.IsCommander, Is.False);
            bool CanFetch() => LegalActionGenerator.GetLegalActions(engine.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == lurrus.InstanceId);
            Assert.That(CanFetch(), Is.False, "it costs {3}");
            Assert.That(LegalActionGenerator.GetLegalActions(engine.State, 0).OfType<CastSpell>().Any(a => a.CardId == lurrus.InstanceId), Is.False);
            for (var i = 0; i < 3; i++) engine.State.GetPlayer(0).ManaPool.Add(ManaType.W);
            Assert.That(CanFetch(), Is.True);
            Assert.That(LegalActionGenerator.GetLegalActions(engine.State, 0).OfType<CastSpell>().Any(a => a.CardId == lurrus.InstanceId), Is.False, "never cast from outside the game");
            var action = LegalActionGenerator.GetLegalActions(engine.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == lurrus.InstanceId);
            Assert.That(engine.SubmitAction(action).Error, Is.Null);
            Assert.That((lurrus.Zone, engine.State.Stack.Count, engine.State.GetPlayer(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0, 0)), "a special action without the stack");
        }

        [Test]
        public void ACompanionThatDoesNotFitTheDeckStaysOut()
        {
            var engine = Begin("Lurrus of the Dream-Den", "WB", Enumerable.Repeat(TestGame.Forest, 59).Append(Costing(5, Creature("Big One", "{4}{G}", 5, 5))));
            Assert.That(engine.State.GetPlayer(0).CommandZone.Any(c => c.IsCompanion), Is.False);
        }

        private static string Problem(string companion, string colors, params CardDefinition[] deck) => Companions.FindProblem(With(Real(companion), colors), new[] { Boss }, deck);

        [Test]
        public void EachCompanionAsksForItsOwnDeck()
        {
            var (bear, forest) = (Bear, TestGame.Forest);
            var (one, three, five) = (Costing(1, Creature("One", "{G}", 1, 1)), Costing(3, Creature("Three", "{2}{G}", 3, 3)), Costing(5, Creature("Five", "{4}{G}", 5, 5)));
            var (ring, bolt) = (MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}{C}."), MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target."));
            Assert.That(Problem("Lurrus of the Dream-Den", "WB", bear, forest, one, ring, bolt), Is.Null);
            Assert.That(Problem("Lurrus of the Dream-Den", "WB", bear, three), Does.Contain("Three").And.Not.Contain("Bear"));
            Assert.That(Problem("Gyruda, Doom of Depths", "B", bear, forest), Is.Null);
            Assert.That(Problem("Gyruda, Doom of Depths", "B", bear, one), Does.Contain("One"));
            Assert.That(Problem("Keruga, the Macrosage", "W", three, five, forest), Does.Contain("Boss").And.Not.Contain("Three"), "the commander counts, too");
            Assert.That(Problem("Kaheera, the Orphanguard", "W", Creature("Lion", "{W}", 2, 2, "Cat"), bolt), Does.Contain("Boss").And.Not.Contain("Lion"));
            Assert.That(Problem("Umori, the Collector", "B", bear, forest, one), Is.Null);
            Assert.That(Problem("Umori, the Collector", "B", bear, forest, bolt), Does.Contain("Bolt"));
            Assert.That(Problem("Zirda, the Dawnwaker", "W", ring, forest, bolt), Does.Contain("Boss").And.Not.Contain("Ring").And.Not.Contain("Forest"));
        }

        [Test]
        public void ACompanionNeedsTheColorsOfTheCommander() =>
            Assert.That(Problem("Lurrus of the Dream-Den", "UB", Bear), Does.Contain("color"));

        [Test]
        public void AnOrdinaryCardIsNoCompanion() => Assert.That(Problem("Hidden Strings", "", Bear), Does.Contain("cannot be a companion"));
    }
}

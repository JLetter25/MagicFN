using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Whole games in which everybody does random legal things with cards that interact in many ways. Nobody thought of
    /// these situations beforehand, so only what must be true in every game is checked, after every single action.
    /// </summary>
    public sealed class RandomGameTests
    {
        private static readonly CardDefinition[] Cards = CreateCards().ToArray();

        private static IEnumerable<CardDefinition> CreateCards()
        {
            CardDefinition Creature(int power, int toughness, string text) => RulesText.Creature(power, toughness, text);

            // Combat
            foreach (var text in new[]
            {
                "Flying, lifelink", "First strike", "Double strike", "Deathtouch, reach", "Trample, haste", "Menace", "Infect", "Wither", "Toxic 1", "Vigilance, indestructible",
                "Protection from green", "Hexproof", "Ward {1}", "Shadow", "Skulk", "Defender", "This creature attacks each combat if able.", "Trample, deathtouch"
            }) yield return Creature(3, 3, text);

            // Abilities of creatures
            yield return Creature(1, 1, "Whenever another creature dies, you gain 1 life.");
            yield return Creature(2, 2, "When this creature dies, draw a card.");
            yield return Creature(1, 1, "When this creature leaves the battlefield, each opponent loses 1 life.");
            yield return Creature(2, 2, "When this creature enters, destroy target artifact.");
            yield return Creature(1, 1, "Sacrifice this creature: It deals 1 damage to any target.");
            yield return Creature(1, 1, "{T}: This creature deals 1 damage to any target.");
            yield return Creature(2, 2, "Other Beasts you control get +1/+1.");
            yield return Creature(0, 0, "This creature enters with two +1/+1 counters on it.");
            yield return Creature(2, 2, "Whenever this creature attacks, create a 1/1 white Soldier creature token.");
            yield return TestCards.Tarmogoyf;
            yield return TestCards.SolemnSimulacrum;
            yield return MockDecks.Card("Clone", "{3}{U}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0);
            yield return MockDecks.Card("Lonely Legend", "{G}", "Legendary Creature — Elf", "Haste", 2, 2);

            // Permanents that change the rules for others
            yield return RulesText.Enchantment("If you would gain life, you gain twice that much life instead.");
            yield return RulesText.Enchantment("If you would gain life, you gain that much life plus 1 instead.");
            yield return RulesText.Enchantment("If one or more +1/+1 counters would be put on a creature you control, twice that many +1/+1 counters are put on it instead.");
            yield return RulesText.Enchantment("If a card would be put into a graveyard from anywhere, exile it instead.");
            yield return RulesText.Enchantment("Creatures you control lose all abilities.");
            yield return RulesText.Enchantment("Creatures you control have base power and toughness 1/1.");
            yield return RulesText.Enchantment("You may play an additional land on each of your turns.");
            yield return RulesText.Permanent("World Enchantment", "Creatures you control get +1/+1.");
            yield return RulesText.Permanent("Enchantment — Saga", "I, II — You gain 1 life.\nIII — Draw a card.");
            yield return TestCards.RhysticStudy;
            yield return TestCards.SmotheringTithe;
            yield return RulesText.Aura("Enchant creature\nYou control enchanted creature.");
            yield return RulesText.Aura("Enchant creature\nEnchanted creature gets -2/-2.");
            yield return RulesText.Aura("Enchant creature you control\nEnchanted creature gets +2/+2 and has trample.");
            yield return TestCards.Skullclamp;
            yield return TestCards.LightningGreaves;
            yield return RulesText.Planeswalker(3, "+1: You gain 1 life.\n-2: Create a 1/1 white Soldier creature token.");
            yield return TestCards.MindStone;

            // Mana that somebody has to make by hand, and what it is good for
            yield return RulesText.Permanent("Artifact", "Sacrifice a creature: Add {C}{C}.");
            yield return RulesText.Permanent("Artifact", "Sacrifice a creature: Add one mana of any color.");
            yield return RulesText.Permanent("Artifact", "Sacrifice an artifact: Add {C}{C}.");
            yield return RulesText.Enchantment("Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you.");
            yield return MockDecks.Card("Cheaper With Creatures", "{6}{R}", "Sorcery", "This spell costs {1} less to cast for each creature on the battlefield.\nDraw two cards.");

            // Spells
            yield return TestCards.LightningBolt;
            yield return TestCards.Counterspell;
            yield return TestCards.SwordsToPlowshares;
            yield return TestCards.PathToExile;
            yield return TestCards.BeastWithin;
            yield return TestCards.ChaosWarp;
            yield return TestCards.SwanSong;
            yield return TestCards.CyclonicRift;
            yield return TestCards.WrathOfGod;
            yield return TestCards.Dismember;
            yield return TestCards.NightsWhisper;
            yield return TestCards.TimeWarp;
            yield return TestCards.Cultivate;
            yield return RulesText.Sorcery("Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn.");
            yield return RulesText.Sorcery("Put target creature card from a graveyard onto the battlefield under your control.");
            yield return RulesText.Sorcery("Return all creature cards from your graveyard to the battlefield.");
            yield return RulesText.Sorcery("Each opponent sacrifices a creature.");
            yield return RulesText.Sorcery("All creatures get -1/-1 until end of turn.");
            yield return RulesText.Instant("Create a token that's a copy of target creature.");
            yield return RulesText.Instant("Put two +1/+1 counters on target creature.");
            yield return RulesText.Instant("Put a -1/-1 counter on target creature.");
            yield return RulesText.Instant("Proliferate.");
            yield return RulesText.Instant("Creatures you control gain indestructible until end of turn.");

            foreach (var land in new[] { TestCards.EvolvingWilds, TestCards.StompingGround, TestCards.TempleOfMystery, TestCards.CommandTower, TestCards.ReliquaryTower }) yield return land;
        }

        private static GameEngine CreateGame(int seed)
        {
            var random = new Random(seed);
            var seats = Enumerable.Range(0, 2 + seed % 3).Select(i =>
            {
                var commander = MockDecks.Commander("Boss " + i, "{1}{G}", "Giant", 4, 4, "WUBRG", i % 2 == 0 ? "Trample" : "When this creature dies, draw a card.");
                var library = Enumerable.Range(0, 60).Select(_ => Cards[random.Next(Cards.Length)]).Concat("WUBRG".SelectMany(c => Enumerable.Repeat(MockDecks.BasicLand(c), 8)));
                return new PlayerSeat("P" + i, new[] { commander }, library);
            }).ToList();
            // In some of them all cards that move wait, as if somebody had to decide about them.
            return new GameEngine(seed, seats, new GameOptions { HoldsMoves = seed % 4 == 3 });
        }

        /// <summary>Casts and uses something most of the time, passes now and then, and very rarely concedes.</summary>
        private static GameAction Choose(GameState state, Random random)
        {
            var playerId = state.DecisionPlayerId;
            if (random.Next(2000) == 0) return new Concede(random.Next(2) == 0 ? playerId : state.LivingPlayers.Last().PlayerId);
            var plays = LegalActionGenerator.GetPlays(state, playerId);
            if (plays.Count > 0 && random.Next(100) < 45) return plays[random.Next(plays.Count)];
            if (state.Decision == DecisionType.Priority && random.Next(100) < 10)
            {
                var byHand = LegalActionGenerator.GetPlaysByHand(state, playerId);
                if (byHand.Count > 0) return byHand[random.Next(byHand.Count)].Play;
            }
            if (state.Decision == DecisionType.Priority && random.Next(100) < 97) return new PassPriority(playerId);

            var actions = LegalActionGenerator.GetLegalActions(state, playerId).Where(a => !(a is Concede)).ToList();
            Assert.That(actions, Is.Not.Empty, $"Nobody can continue: {state.Decision} in {state.Step}.");
            var action = actions[random.Next(actions.Count)];
            if (action is DeclareAttackers attack) attack.PaysByHand = random.Next(2) == 0;
            if (action is DeclareBlockers block) block.PaysByHand = random.Next(2) == 0;
            return action;
        }

        [Test]
        public void TheGameStaysValidWhateverPlayersDo([Range(1, 40)] int seed)
        {
            var engine = CreateGame(seed);
            var sequence = 0;
            engine.EventRaised += e => Assert.That(e.Sequence, Is.EqualTo(++sequence), "Events arrive once each and in order.");
            engine.Start();
            var random = new Random(seed);
            for (var i = 0; i < 1500 && !engine.State.IsGameOver; i++)
            {
                var action = Choose(engine.State, random);
                var result = engine.SubmitAction(action);
                var problem = result.Error != null ? $"{action.GetType().Name} was offered but refused: {result.Error}" : GameChecks.FindProblem(engine.State);
                if (problem != null) Assert.Fail($"{problem}\nAction {i}, turn {engine.State.TurnNumber}, {engine.State.Step}. The last lines of the log:\n{string.Join("\n", engine.Log.Skip(engine.Log.Count - 15))}");
            }
            Assert.That(engine.Log, Has.None.Contains("Loop guard"));
        }

        [Test]
        public void TheSameActionsGiveTheSameRandomGame()
        {
            var original = CreateGame(5);
            original.Start();
            var random = new Random(5);
            var replay = CreateGame(5);
            replay.Start();
            for (var i = 0; i < 800 && !original.State.IsGameOver; i++)
            {
                var action = Choose(original.State, random);
                original.SubmitAction(action);
                Assert.That(replay.SubmitAction(action).IsAccepted, Is.True);
            }
            Assert.That(replay.Log, Is.EqualTo(original.Log));
        }
    }
}

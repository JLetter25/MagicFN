using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The rules that players can change before a game. The official ones are tested with the rules they belong to.</summary>
    public sealed class MatchRulesTests
    {
        private static GameOptions With(MatchRules rules) => new GameOptions { AutoAssignDamage = true, Rules = rules };

        private static CardDefinition Boss(string text = "") => MockDecks.Commander("Boss", "{G}", "Giant", 6, 9, "G", text);

        private static int CountCardsAfterMulligans(int players, MulliganRule rule, int mulligans)
        {
            var engine = new GameEngine(5, MockDecks.CreateSeats(players), new GameOptions { StartingPlayerId = 0, Rules = new MatchRules(rule) });
            engine.Start();
            var state = engine.State;
            while (state.TurnNumber == 0)
            {
                var isAgain = state.PendingChoice.Type == ChoiceType.Mulligan && state.DecisionPlayerId == 0 && state.GetPlayer(0).MulligansTaken < mulligans;
                Assert.That(engine.SubmitAction(new ResolveChoice(state.DecisionPlayerId, state.PendingChoice.Id, isAgain ? 1 : 0)).Error, Is.Null);
            }
            Assert.That(state.GetPlayer(0).MulligansTaken, Is.EqualTo(mulligans));
            return state.GetPlayer(0).Hand.Count;
        }

        [TestCase(2, MulliganRule.Official, 1, 6)]
        [TestCase(4, MulliganRule.Official, 2, 6)]
        [TestCase(2, MulliganRule.FirstIsFree, 1, 7)]
        [TestCase(2, MulliganRule.FirstIsFree, 3, 5)]
        [TestCase(4, MulliganRule.FirstIsFree, 2, 6)]
        [TestCase(2, MulliganRule.AllAreFree, 9, 7)]
        public void MulligansCostWhatThePlayersAgreedOn(int players, MulliganRule rule, int mulligans, int cards) =>
            Assert.That(CountCardsAfterMulligans(players, rule, mulligans), Is.EqualTo(cards));

        [Test]
        public void WithoutMulligansTheFirstTurnBeginsAtOnce()
        {
            var engine = new GameEngine(5, MockDecks.CreateSeats(3), new GameOptions { StartingPlayerId = 0, Rules = new MatchRules(MulliganRule.None) });
            engine.Start();
            Assert.That((engine.State.TurnNumber, engine.State.Decision), Is.EqualTo((1, DecisionType.Priority)));
            Assert.That(engine.State.GetPlayer(2).Hand, Has.Count.EqualTo(7));
        }

        [TestCase(12, true)]
        [TestCase(13, false)]
        [TestCase(null, false)]
        public void CommanderDamageIsDeadlyFromTheChosenAmount(int? lethal, bool isLost)
        {
            var game = new TestGame(options: With(new MatchRules(lethalCommanderDamage: lethal)));
            var boss = game.Put(0, Boss("Double strike"), isCommander: true);
            game.Player(1).Life = 100;
            game.Attack((boss, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).CommanderDamageReceivedByCardId[boss.InstanceId], Is.EqualTo(12), "It is always counted.");
            Assert.That(game.Player(1).HasLost, Is.EqualTo(isLost));
            if (isLost) Assert.That(game.Engine.Log, Has.Some.Contains("took 12 combat damage from one commander"));
        }

        [Test]
        public void EverybodyBeginsWithTheChosenLifeAndCardsKnowIt()
        {
            var game = new TestGame(options: With(new MatchRules(startingLife: 20)));
            Assert.That(game.State.Players.Select(p => p.Life), Is.All.EqualTo(20));
            // The official text of Righteous Valkyrie, in part.
            game.Put(0, MockDecks.Creature("Valkyrie", "{2}{W}", "Angel Cleric", 2, 4,
                "As long as you have at least 7 life more than your starting life total, creatures you control get +2/+2."));
            game.Player(0).Life = 26;
            Assert.That(game.Put(0, TestGame.Bear).Power, Is.EqualTo(2));
            game.Player(0).Life = 27;
            Assert.That(game.Put(0, TestGame.Bear).Power, Is.EqualTo(4));
        }

        [TestCase(6, true)]
        [TestCase(7, false)]
        [TestCase(null, false)]
        public void PoisonIsDeadlyFromTheChosenAmount(int? lethal, bool isLost)
        {
            var game = new TestGame(options: With(new MatchRules(lethalPoison: lethal)));
            game.Attack((game.Put(0, MockDecks.Creature("Blight", "{G}", "Horror", 6, 6, "Infect")), GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((game.Player(1).PoisonCounters, game.Player(1).Life), Is.EqualTo((6, 40)));
            Assert.That(game.Player(1).HasLost, Is.EqualTo(isLost));
        }

        [Test]
        public void ABotOnlyFearsCommanderDamageThatCounts([Values(true, false)] bool counts)
        {
            var game = new TestGame(options: With(new MatchRules(lethalCommanderDamage: counts ? 6 : (int?)null)));
            var boss = game.Put(0, Boss(), isCommander: true);
            game.Put(1, TestGame.Bear);
            game.Attack((boss, GameTarget.Player(1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            Assert.That(((DeclareBlockers)new BasicBot(1).Choose(game.State)).Blocks.Count, Is.EqualTo(counts ? 1 : 0));
        }

        private static IEnumerable<TestCaseData> EveryKindOfMatch()
        {
            foreach (MulliganRule mulligans in System.Enum.GetValues(typeof(MulliganRule)))
            {
                yield return new TestCaseData(mulligans, (int?)MatchRules.OfficialPoison, (int?)MatchRules.OfficialCommanderDamage);
                yield return new TestCaseData(mulligans, (int?)1, (int?)1);
                yield return new TestCaseData(mulligans, null, null);
            }
        }

        [TestCaseSource(nameof(EveryKindOfMatch))]
        public void BotsFinishTheirGames(MulliganRule mulligans, int? poison, int? commanderDamage)
        {
            for (var players = 2; players <= 4; players++)
            {
                var engine = new GameEngine(30 + players, MockDecks.CreateSeats(players), With(new MatchRules(mulligans, poison, commanderDamage)));
                var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
                engine.Start();
                for (var i = 0; i < 20000 && !engine.State.IsGameOver; i++)
                {
                    Assert.That(engine.SubmitAction(bots[engine.State.DecisionPlayerId].Choose(engine.State)).Error, Is.Null);
                }
                Assert.That(engine.State.IsGameOver, Is.True, $"{players} players, still running on turn {engine.State.TurnNumber}.");
            }
        }
    }
}

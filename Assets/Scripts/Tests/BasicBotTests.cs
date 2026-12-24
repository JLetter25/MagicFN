using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class BasicBotTests
    {
        private static readonly CardDefinition Giant = MockDecks.Creature("Giant", "{3}{R}", "Giant", 5, 5);
        private static readonly CardDefinition Spider = MockDecks.Creature("Spider", "{3}{G}", "Spider", 2, 4, "Reach");
        private static readonly CardDefinition Kavu = MockDecks.Creature("Flametongue Kavu", "{3}{R}", "Kavu", 4, 2,
            "When this creature enters, it deals 4 damage to target creature.");
        private static readonly CardDefinition Mountain = MockDecks.BasicLand('R');

        private static GameAction Choose(TestGame game, int player = 0) => new BasicBot(player).Choose(game.State);

        /// <summary>The first player's main phase, after they have played their land.</summary>
        private static TestGame CreateMain(int lands = 0)
        {
            var game = new TestGame(3).Main();
            game.Player(0).LandsPlayedThisTurn = 1;
            for (var i = 0; i < lands; i++) game.Put(0, Mountain);
            return game;
        }

        [Test]
        public void ItPlaysALandAndThenTheMostExpensiveCardItCanAfford()
        {
            var game = CreateMain(3);
            game.Player(0).LandsPlayedThisTurn = 0;
            var giant = game.Put(0, Giant, ZoneType.Hand);
            game.Put(0, MockDecks.Creature("Goblin", "{R}", "Goblin", 1, 1), ZoneType.Hand);

            Assert.That(Choose(game), Is.InstanceOf<PlayLand>());
            while (game.State.Stack.Count == 0) game.Submit(new BasicBot(0).Choose(game.State));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Stack));
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>(), "It lets its own spell resolve.");
            game.ResolveStack();
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>(), "Nothing else can be paid for.");
        }

        [Test]
        public void ItDoesNothingInAnotherPlayersTurn()
        {
            var game = CreateMain();
            game.Put(1, Mountain);
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.Pass();
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
            Assert.That(LegalActionGenerator.GetPlays(game.State, 1), Is.Not.Empty);
            Assert.That(Choose(game, 1), Is.InstanceOf<PassPriority>());
        }

        [Test]
        public void DamageKillsTheBestCreatureItCanAndOtherwiseHitsAPlayer()
        {
            var game = CreateMain(1);
            game.Put(0, TestGame.Bear);
            game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            game.Put(1, Giant);
            Assert.That(((CastSpell)Choose(game)).Targets.Single().PlayerId, Is.EqualTo(1), "Three damage does not kill the Giant.");

            var bear = game.Put(2, TestGame.Bear);
            Assert.That(((CastSpell)Choose(game)).Targets, Is.EqualTo(new[] { TestGame.On(bear) }));
        }

        [Test]
        public void ItKeepsCardsThatWouldOnlyHurtItself()
        {
            var game = CreateMain(4);
            game.Put(0, Kavu, ZoneType.Hand);
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>(), "The Kavu would have to shoot itself.");
            var victim = game.Put(1, TestGame.Bear);

            var bot = new BasicBot(0);
            game.Submit(bot.Choose(game.State));
            game.ResolveStack();
            while (game.State.Decision == DecisionType.Choice) game.Submit(bot.Choose(game.State));
            game.ResolveStack();
            Assert.That(victim.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GoodThingsGoToItsOwnCreatures()
        {
            var game = CreateMain(1);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(1, Giant);
            game.Put(0, TestCards.Sorcery("Target creature gets +3/+3 until end of turn.", "{R}"), ZoneType.Hand);
            Assert.That(((CastSpell)Choose(game)).Targets, Is.EqualTo(new[] { TestGame.On(bear) }));
        }

        [Test]
        public void ItDestroysAllCreaturesOnlyWhenTheOthersLoseMore()
        {
            var game = CreateMain();
            foreach (var _ in Enumerable.Range(0, 4)) game.Put(0, MockDecks.BasicLand('W'));
            game.Put(0, TestCards.WrathOfGod, ZoneType.Hand);
            var giant = game.Put(0, Giant);
            game.Put(1, TestGame.Bear);
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>());

            game.Put(1, Giant);
            game.Put(2, Giant);
            Assert.That(Choose(game), Is.InstanceOf<CastSpell>());
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ItAttacksWhereNobodyCanBlockWell()
        {
            var game = CreateMain();
            var bear = game.Put(0, TestGame.Bear);
            game.Put(1, Giant);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            var attack = ((DeclareAttackers)Choose(game)).Attacks.Single();
            Assert.That(attack.AttackerId, Is.EqualTo(bear.InstanceId));
            Assert.That(attack.Target.PlayerId, Is.EqualTo(2));
        }

        [Test]
        public void ItDoesNotGangUpOnOnePlayer()
        {
            var game = CreateMain();
            game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(((DeclareAttackers)Choose(game)).Attacks.Single().Target.PlayerId, Is.EqualTo(1), "The next player.");
            game.Player(1).Life = 38;
            Assert.That(((DeclareAttackers)Choose(game)).Attacks.Single().Target.PlayerId, Is.EqualTo(2), "The one with the most life.");
        }

        [Test]
        public void ItStaysHomeWhenEveryAttackWouldBeALoss()
        {
            var game = CreateMain();
            game.Put(0, TestGame.Bear);
            game.Put(1, Giant);
            game.Put(2, Giant);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(((DeclareAttackers)Choose(game)).Attacks, Is.Empty);
        }

        [Test]
        public void ItBlocksWhenThatIsGoodAndOtherwiseOnlyToSurvive()
        {
            var game = CreateMain();
            var bear = game.Put(0, TestGame.Bear);
            var giant = game.Put(0, Giant);
            var spider = game.Put(1, Spider);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, GameTarget.Player(1)), new AttackDeclaration(giant.InstanceId, GameTarget.Player(1))));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();

            var block = ((DeclareBlockers)Choose(game, 1)).Blocks.Single();
            Assert.That((block.BlockerId, block.AttackerId), Is.EqualTo((spider.InstanceId, bear.InstanceId)));

            game.Player(1).Life = 4;
            Assert.That(((DeclareBlockers)Choose(game, 1)).Blocks.Single().AttackerId, Is.EqualTo(giant.InstanceId), "The Giant alone would be deadly.");
        }

        [TestCase(0, true)]
        [TestCase(3, false)]
        [TestCase(7, true)]
        public void ItMulligansHandsWithoutAGoodNumberOfLands(int lands, bool isMulligan)
        {
            // The whole library is the same as the opening hand should be.
            var library = Enumerable.Repeat(Mountain, lands).Concat(Enumerable.Repeat(TestGame.Bear, 7 - lands)).ToList();
            var engine = new GameEngine(1, new[] { new PlayerSeat("A", new CardDefinition[0], library), MockDecks.CreateSeat(0, "B") }, new GameOptions { StartingPlayerId = 0 });
            engine.Start();
            var answer = (ResolveChoice)new BasicBot(0).Choose(engine.State);
            Assert.That(answer.OptionIndex, Is.EqualTo(isMulligan ? 1 : 0));
        }

        [TestCase(2, 31)]
        [TestCase(3, 32)]
        [TestCase(4, 36)]
        public void BotsPlayWholeGamesTheSameWayEveryTime(int players, int seed)
        {
            var first = Play(players, seed);
            Assert.That(first.State.IsGameOver, Is.True, $"Still running on turn {first.State.TurnNumber}.");
            Assert.That(first.State.WinnerId, Is.Not.Null, string.Join("\n", first.Log.Skip(first.Log.Count - 5)));
            Assert.That(first.Log, Has.Some.Contains("blocks").And.Some.Contains("from the command zone"));
            Assert.That(Play(players, seed).Log, Is.EqualTo(first.Log));
        }

        private static GameEngine Play(int players, int seed)
        {
            var engine = new GameEngine(seed, MockDecks.CreateSeats(players));
            var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
            engine.Start();
            for (var i = 0; i < 20000 && !engine.State.IsGameOver; i++)
            {
                var action = bots[engine.State.DecisionPlayerId].Choose(engine.State);
                Assert.That(engine.SubmitAction(action).Error, Is.Null, action.Describe(engine.State));
            }
            return engine;
        }

        [Test]
        public void EveryPracticeDeckIsACompleteCommanderDeck()
        {
            var basics = new HashSet<string> { "Forest", "Plains", "Mountain" };
            foreach (var deck in PracticeDecks.CreateAll())
            {
                Assert.That(deck.TotalCards, Is.EqualTo(100), deck.Name);
                Assert.That(deck.Commanders, Has.Count.EqualTo(1));
                Assert.That(deck.AllEntries.Select(e => e.Name), Is.Unique, deck.Name);
                Assert.That(deck.AllEntries.Where(e => e.Quantity > 1).Select(e => e.Name), Is.SubsetOf(basics));
                Assert.That(deck.Mainboard.Single(e => basics.Contains(e.Name)).Quantity, Is.InRange(36, 43), deck.Name);
            }
            Assert.That(PracticeDecks.Create(3).Name, Is.EqualTo(PracticeDecks.Create(0).Name), "There are always enough for every bot.");
        }
    }
}

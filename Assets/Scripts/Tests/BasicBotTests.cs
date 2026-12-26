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
        public void ItDoesNotPlayALandThatOnlyReturnsItself()
        {
            var game = CreateMain();
            game.Player(0).LandsPlayedThisTurn = 0;
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            var karoo = MockDecks.Card("Boilerworks", "", "Land", "This land enters tapped.\nWhen this land enters, return a land you control to its owner's hand.\n{T}: Add {U}{R}.");
            game.Put(0, karoo, ZoneType.Hand);
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>());

            var mountain = game.Put(0, Mountain);
            for (var i = 0; i < 20 && mountain.Zone == ZoneType.Battlefield; i++) game.Submit(new BasicBot(game.State.DecisionPlayerId).Choose(game.State));
            Assert.That(mountain.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Player(0).Battlefield.Single().Name, Is.EqualTo("Boilerworks"));
        }

        [Test]
        public void ItDoesNothingInTheMiddleOfAnotherPlayersTurn()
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
            game.Put(0, TestCards.Sorcery("This spell deals 3 damage to any target.", "{R}"), ZoneType.Hand);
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
        public void NothingBadIsAimedAtItsOwnSideJustBecauseTheOthersHaveNothing()
        {
            var game = CreateMain(4);
            game.Put(0, Giant);
            game.Put(0, Kavu, ZoneType.Hand);
            game.Put(0, TestCards.Sorcery("Destroy target creature.", "{R}"), ZoneType.Hand);
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>());

            // It has no choice when the card is already there.
            game = CreateMain();
            var (big, small) = (game.Put(0, Giant), game.Put(0, TestGame.Bear));
            game.Cast(0, Kavu, "RRRR");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Target));
            game.Submit(Choose(game));
            game.ResolveStack();
            Assert.That((big.Zone, small.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void AFurtherTargetIsLeftOutBeforeItHurtsItself()
        {
            var game = CreateMain();
            game.Put(0, Giant);
            var victim = game.Put(1, TestGame.Bear);
            game.Cast(0, RulesText.Creature(6, 6, "When this creature enters, it deals 3 damage divided as you choose among one, two, or three targets."), "{G}");
            game.PassAround();
            for (var i = 0; i < 10 && game.State.PendingChoice?.PlayerId == 0; i++) game.Submit(Choose(game));
            var chosen = game.State.Stack.Last().Targets.Where(t => !t.IsNone).ToList();
            Assert.That(chosen.All(t => t.PlayerId > 0 || t.CardId == victim.InstanceId), Is.True, string.Join(", ", chosen));
            Assert.That(chosen.Count, Is.EqualTo(3), "The Bear and both opponents.");
        }

        [Test]
        public void WhatIsMeantForItsOwnSideStillGoesThere()
        {
            var game = CreateMain(1);
            var giant = game.Put(0, Giant);
            game.Put(0, TestCards.Sorcery("Exile target creature you control, then return it to the battlefield under its owner's control.", "{R}"), ZoneType.Hand);
            Assert.That(((CastSpell)Choose(game)).Targets, Is.EqualTo(new[] { TestGame.On(giant) }));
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
            Assert.That(first.Log, Has.Some.Contains("blocks").And.Some.Contains("from the command zone"));
            Assert.That(Play(players, seed).Log, Is.EqualTo(first.Log));
        }

        private static GameEngine Play(int players, int seed)
        {
            var engine = new GameEngine(seed, MockDecks.CreateSeats(players));
            BotGames.Play(engine);
            return engine;
        }

        /// <summary>In these games everybody used to stay at home behind more than 30 creatures until the cards ran out.</summary>
        [TestCase(1001)]
        [TestCase(1003)]
        [TestCase(1025)]
        [TestCase(1029)]
        [TestCase(1038)]
        public void FullBoardsDoNotBringTheGameToAStandstill(int seed)
        {
            var engine = new GameEngine(seed, Enumerable.Range(0, 4).Select(i => MockDecks.CreateSeat(seed % 1000 + i, "P" + i)).ToList());
            BotGames.Play(engine);
            Assert.That(engine.State.TurnNumber, Is.LessThanOrEqualTo(4 * 30));
        }

        // ---------------------------------------------------------------- Instants and responses

        /// <summary>The first player's turn with cards for the second one, who is a bot.</summary>
        private static (TestGame Game, BasicBot Bot) CreateOpponent(char color, int lands)
        {
            var game = CreateMain();
            for (var i = 0; i < lands; i++) game.Put(1, MockDecks.BasicLand(color));
            return (game, new BasicBot(1));
        }

        [Test]
        public void InstantsWaitForTheEndOfTheTurnBeforeItsOwn()
        {
            var (game, bot) = CreateOpponent('R', 1);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.AdvanceTo(TurnStep.EndStep);
            game.Pass();
            Assert.That(((CastSpell)bot.Choose(game.State)).Targets, Is.EqualTo(new[] { TestGame.On(bear) }));

            var early = CreateMain(1);
            early.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            early.Put(1, TestGame.Bear);
            Assert.That(Choose(early), Is.InstanceOf<PassPriority>(), "Its own turn.");
        }

        [Test]
        public void ItCountersWhatMatters()
        {
            var (game, bot) = CreateOpponent('U', 2);
            game.Put(1, TestCards.Counterspell, ZoneType.Hand);
            game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            Assert.That(bot.Choose(game.State), Is.InstanceOf<PassPriority>(), "A Bear is not worth it.");
            game.ResolveStack();

            var giant = game.Cast(0, Giant, "RRRR");
            game.Pass();
            game.Submit(bot.Choose(game.State));
            game.ResolveStack();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ItCountersWithASpellOfSeveralLines()
        {
            var (game, bot) = CreateOpponent('U', 3);
            game.Put(1, TestCards.Instant("Counter target creature spell.\nDraw a card.", "{2}{U}"), ZoneType.Hand);
            var giant = game.Cast(0, Giant, "RRRR");
            game.Pass();
            Assert.That(((CastSpell)bot.Choose(game.State)).Targets, Is.EqualTo(new[] { TestGame.On(giant) }));
        }

        [Test]
        public void ItKillsAnAttackerAndNotSomethingElse()
        {
            var (game, bot) = CreateOpponent('R', 1);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Spider);
            var elf = game.Put(2, MockDecks.Creature("Elf", "{4}{G}", "Elf", 4, 1));
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.Attack((bear, GameTarget.Player(1)));
            game.Pass();
            Assert.That(((CastSpell)bot.Choose(game.State)).Targets, Is.EqualTo(new[] { TestGame.On(bear) }));
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ItHelpsACreatureThatWouldLoseAFight()
        {
            var growth = TestCards.Instant("Target creature gets +3/+3 until end of turn.");
            var (game, bot) = CreateOpponent('G', 1);
            var attacker = game.Put(0, MockDecks.Creature("Ogre", "{2}{R}", "Ogre", 3, 3));
            var blocker = game.Put(1, TestGame.Bear);
            game.Put(1, growth, ZoneType.Hand);
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.Pass();
            Assert.That(((CastSpell)bot.Choose(game.State)).Targets, Is.EqualTo(new[] { TestGame.On(blocker) }));

            var idle = CreateOpponent('G', 1);
            idle.Game.Put(1, growth, ZoneType.Hand);
            idle.Game.Put(1, TestGame.Bear);
            idle.Game.AdvanceTo(TurnStep.EndStep);
            idle.Game.Pass();
            Assert.That(idle.Bot.Choose(idle.Game.State), Is.InstanceOf<PassPriority>(), "It would be wasted without a fight.");
        }

        [Test]
        public void ItLeavesManaForAnInstantOnceItHasEnoughLands()
        {
            var game = CreateMain(5);
            game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            game.Put(0, MockDecks.Creature("Titan", "{4}{R}", "Giant", 6, 6), ZoneType.Hand);
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>());
            var giant = game.Put(0, Giant, ZoneType.Hand);
            Assert.That(((CastSpell)Choose(game)).CardId, Is.EqualTo(giant.InstanceId));
        }

        // ---------------------------------------------------------------- Abilities

        [Test]
        public void ItUsesAnAbilityOnlyOncePerTurn()
        {
            var game = CreateMain(3);
            game.Put(0, RulesText.Permanent("Artifact", "{1}: You gain 1 life. Activate only as a sorcery."));
            var bot = new BasicBot(0);
            var action = bot.Choose(game.State);
            Assert.That(action, Is.InstanceOf<ActivateAbility>());
            game.Submit(action);
            game.ResolveStack();
            Assert.That(bot.Choose(game.State), Is.InstanceOf<PassPriority>());
        }

        [Test]
        public void ItEquipsItsBestCreatureBeforeCombat()
        {
            var game = CreateMain(2);
            game.Put(0, TestGame.Bear);
            var giant = game.Put(0, Giant);
            game.Put(0, TestCards.Skullclamp);
            Assert.That(((ActivateAbility)Choose(game)).Targets, Is.EqualTo(new[] { TestGame.On(giant) }));
        }

        [Test]
        public void ItCrewsAVehicleWithThoseWhoCouldNotAttack()
        {
            var game = CreateMain();
            var vehicle = game.Put(0, MockDecks.Card("Boat", "{3}", "Artifact — Vehicle", "Crew 1", 4, 4));
            var bear = game.Put(0, TestGame.Bear);
            bear.SummoningSickness = true;
            var giant = game.Put(0, Giant);
            giant.SummoningSickness = true;
            var bot = new BasicBot(0);
            while (game.State.Stack.Count == 0) game.Submit(bot.Choose(game.State));
            game.ResolveStack();
            Assert.That((vehicle.IsCreature, bear.IsTapped, giant.IsTapped), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void ItKeepsWhatAnAbilityWouldCost()
        {
            var game = CreateMain(3);
            game.Put(0, Giant);
            game.Put(0, RulesText.Permanent("Artifact", "Sacrifice a creature: You gain 1 life. Activate only as a sorcery."));
            game.Put(0, RulesText.Permanent("Artifact", "Pay 5 life: Draw a card. Activate only as a sorcery."));
            game.Player(0).Life = 12;
            Assert.That(Choose(game), Is.InstanceOf<PassPriority>());
        }

        [Test]
        public void APlaneswalkerIsUsedAndAttacked()
        {
            var game = CreateMain();
            var mine = game.Put(0, RulesText.Planeswalker(3, "+1: You gain 1 life.\n-3: Draw a card."));
            var theirs = game.Put(1, RulesText.Planeswalker(3, "+1: You gain 1 life."));
            var bear = game.Put(0, TestGame.Bear);
            game.Player(2).Life = 1;
            game.Put(2, Giant);
            Assert.That(((ActivateAbility)Choose(game)).AbilityIndex, Is.EqualTo(0), "The other one would use it up.");
            game.AdvanceTo(TurnStep.DeclareAttackers);
            var attack = ((DeclareAttackers)Choose(game)).Attacks.Single();
            Assert.That((attack.AttackerId, attack.Target), Is.EqualTo((bear.InstanceId, TestGame.On(theirs))));
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ItNeverPaysAllItsLifeForX()
        {
            var game = CreateMain(1);
            game.Put(0, RulesText.Sorcery("As an additional cost to cast this spell, pay X life.\nDraw X cards.", "{R}"), ZoneType.Hand);
            var bot = new BasicBot(0);
            for (var i = 0; i < 6 && game.State.ActivePlayerId == 0 && game.State.Step == TurnStep.PrecombatMain && game.State.Stack.Count == 0; i++) game.Submit(bot.Choose(game.State));
            Assert.That(game.Player(0).Life, Is.InRange(1, 40));
        }

        [Test]
        public void ItRisksMoreAsTheGameGoesOn()
        {
            var game = CreateMain();
            game.Put(0, TestGame.Bear);
            game.Put(1, Giant);
            game.Put(2, Giant);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(((DeclareAttackers)Choose(game)).Attacks, Is.Empty);
            game.State.TurnNumber = 18 * 3;
            Assert.That(((DeclareAttackers)Choose(game)).Attacks.Count, Is.EqualTo(1));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// Starting and ending the game (103, 104), players who leave (800.4) and Commander (903). RULES.md lists which rule
    /// each test is for.
    /// </summary>
    public sealed class RulesPlayerTests
    {
        private static CardDefinition CommanderCard(string name = "Boss", int power = 5, string text = "") =>
            MockDecks.Commander(name, "{G}", "Giant", power, 9, "G", text);

        // ---------------------------------------------------------------- Starting the game

        [TestCase(2, 6)]
        [TestCase(3, 7)]
        [TestCase(4, 7)]
        public void TheFirstMulliganIsOnlyFreeWithMoreThanTwoPlayers(int players, int cards)
        {
            var engine = new GameEngine(5, MockDecks.CreateSeats(players), new GameOptions { StartingPlayerId = 0 });
            engine.Start();
            var state = engine.State;
            void Choose(int option) => Assert.That(engine.SubmitAction(new ResolveChoice(state.DecisionPlayerId, state.PendingChoice.Id, option)).IsAccepted, Is.True);
            Choose(1);
            while (state.PendingChoice != null) Choose(0);
            Assert.That(state.GetPlayer(0).Hand, Has.Count.EqualTo(cards));
        }

        [Test]
        public void EverybodyStartsWithFortyLifeAndSevenCards()
        {
            var game = new TestGame();
            Assert.That(game.State.Players.Select(p => (p.Life, p.Hand.Count)), Is.All.EqualTo((40, 7)));
        }

        // ---------------------------------------------------------------- Commander

        [Test]
        public void CommanderTaxAlsoCountsCastsThatWereCountered()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, CommanderCard(), ZoneType.Command, isCommander: true);
            for (var cast = 0; cast < 3; cast++)
            {
                game.GiveMana(0, "G" + new string('G', 2 * cast));
                game.Submit(new CastSpell(0, boss.InstanceId));
                Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
                game.Pass();
                game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(boss));
                game.Choose(ChoiceType.CommanderReturn, "Return it", player: 0);
            }
            Assert.That(game.Player(0).CommanderTaxByCardId[boss.InstanceId], Is.EqualTo(6));
        }

        [Test]
        public void ReductionsAlsoLowerCommanderTax()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, CommanderCard(), ZoneType.Command, isCommander: true);
            game.Player(0).AddCommanderTax(boss.InstanceId, 4);
            game.Put(0, Enchantment("Creature spells you cast cost {1} less to cast."));
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, boss.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero, "{G} + 4 - 1.");
        }

        [Test]
        public void ACommanderDiesBeforeItGoesToTheCommandZone()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, CommanderCard(text: "When this creature dies, you gain 3 life."), isCommander: true);
            game.Resolve(0, Instant("Destroy target creature."), "G", TestGame.On(boss));
            game.Choose(ChoiceType.CommanderReturn, "Return it", player: 0);
            game.ResolveStack();
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Command));
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void CommanderDamageCountsAcrossDeathsAndControllers()
        {
            var game = new TestGame().Main();
            var boss = game.Put(1, CommanderCard(power: 11), isCommander: true);
            game.Player(2).AddCommanderDamage(boss.InstanceId, 10);
            game.Engine.MoveCard(boss, ZoneType.Command);
            game.Engine.MoveCard(boss, ZoneType.Battlefield, controllerId: 1);
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn. It gains haste until end of turn."), "G", TestGame.On(boss));
            game.Attack((boss, GameTarget.Player(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).HasLost, Is.True, "10 + 11 damage from the same commander.");
        }

        [Test]
        public void YourOwnCommanderCanKillYou()
        {
            var game = new TestGame().Main();
            var boss = game.Put(1, CommanderCard(power: 21), isCommander: true);
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn. It gains haste until end of turn."), "G", TestGame.On(boss));
            game.Player(1).Life = 100;
            game.Attack((boss, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        [Test]
        public void ACopyOfACommanderIsNotACommander()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, CommanderCard(power: 21), isCommander: true);
            game.Pass();
            game.Resolve(1, Instant("Create a token that's a copy of target creature."), "G", TestGame.On(boss));
            var copy = game.Player(1).Battlefield.Single(c => c.IsToken);
            Assert.That(copy.IsCommander, Is.False);
            game.Player(2).Life = 100;
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((copy, GameTarget.Player(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(79));
            Assert.That(game.Player(2).HasLost, Is.False);
        }

        [Test]
        public void InfectFromACommanderIsStillCommanderDamage()
        {
            var game = new TestGame().Main();
            var boss = game.Put(0, CommanderCard(power: 3, text: "Infect"), isCommander: true);
            game.Attack((boss, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).CommanderDamageReceivedByCardId[boss.InstanceId], Is.EqualTo(3));
            Assert.That((game.Player(1).Life, game.Player(1).PoisonCounters), Is.EqualTo((40, 3)));
        }

        // ---------------------------------------------------------------- Players who leave

        [Test]
        public void BorrowedPermanentsGoBackWhenTheBorrowerLeaves()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            game.Resolve(0, Aura("Enchant creature\nYou control enchanted creature."), "G", TestGame.On(beast));
            Assert.That(beast.ControllerId, Is.Zero);
            game.Submit(new Concede(0));
            Assert.That((beast.Zone, beast.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void PermanentsThatEnteredUnderThePlayerWhoLeavesAreExiled()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", TestGame.On(beast));
            Assert.That(beast.ControllerId, Is.Zero);
            game.Submit(new Concede(0));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(1).Exile, Has.Member(beast));
        }

        [Test]
        public void APermanentThatWouldReturnToAPlayerWhoLeftIsExiled()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Put target creature card from a graveyard onto the battlefield under your control."), "G", TestGame.On(beast));
            game.Pass();
            game.Pass();
            game.Resolve(2, Instant("Gain control of target creature until end of turn."), "G", TestGame.On(beast));
            Assert.That(beast.ControllerId, Is.EqualTo(2));
            game.Submit(new Concede(0));
            Assert.That(beast.ControllerId, Is.EqualTo(2), "The effect goes on.");
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ThePermanentsOfAPlayerWhoLeavesLeaveTheBattlefieldButDoNotDie()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever another creature leaves the battlefield, you gain 1 life."));
            game.Put(0, Enchantment("Whenever another creature dies, you gain 10 life."));
            game.Put(1, Creature(2, 2));
            game.Put(1, Creature(3, 3));
            game.Submit(new Concede(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void CombatGoesOnWithoutAnAttackedPlayerOrTheAttackingOne()
        {
            var game = new TestGame().Main();
            var attackers = new[] { game.Put(0, Creature(2, 2)), game.Put(0, Creature(2, 2)) };
            game.Attack((attackers[0], GameTarget.Player(1)), (attackers[1], GameTarget.Player(2)));
            game.Submit(new Concede(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((attackers[1], GameTarget.Player(2)));
            game.Submit(new Concede(0));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
        }

        [Test]
        public void ASpellThatTargetsAPlayerWhoLeftDoesNothing()
        {
            var game = new TestGame().Main();
            game.Cast(0, Instant("Target player loses 3 life. You gain 3 life."), "G", GameTarget.Player(1));
            game.Submit(new Concede(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void EffectsUntilTheNextTurnOfAPlayerWhoLeftEndWhenThatTurnWouldBegin()
        {
            var game = new TestGame().Main(1);
            var beast = game.Put(3, Creature(2, 2));
            game.State.MutableContinuousEffects.Add(new ContinuousEffect(new[] { beast }, new Modification { Power = 5 }, Duration.UntilYourNextTurn, 1));
            game.State.Touch();
            game.Submit(new Concede(1));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(beast.Power, Is.EqualTo(7), "It does not end at once.");
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That(beast.Power, Is.EqualTo(2), "Player 1's turn would have been between those of 0 and 2.");
        }

        [Test]
        public void TheSpellsOfAPlayerWhoLeavesInResponseAreGoneButOthersResolve()
        {
            var game = new TestGame().Main();
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.Pass();
            game.Cast(1, Instant("You gain 2 life."), "G");
            game.Submit(new Concede(1));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void ExtraTurnsOfAPlayerWhoLeftAreSkipped()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.TimeWarp, "UUUUU", GameTarget.Player(2));
            game.Submit(new Concede(2));
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void TheLastPlayerWinsAtOnceEvenWithSpellsOnTheStack()
        {
            var game = new TestGame(2).Main();
            game.Cast(0, Instant("You lose 50 life."), "G");
            game.Submit(new Concede(1));
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)0)));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class StateBasedActionTests
    {
        private static CardDefinition Legend => MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "", 2, 2);

        private static CardDefinition CommanderCard(string name, int power) =>
            MockDecks.Commander(name, "{G}", "Giant", power, 9, "G", "Partner");

        /// <summary>Lets an effect run through the public effect interface when a spell resolves.</summary>
        private sealed class Effect : IEffectResolver
        {
            public System.Action<IGameEffects> Action;

            public IEnumerable<ChoiceRequest> Resolve(StackItem item, IGameEffects game)
            {
                Action(game);
                yield break;
            }
        }

        private static TestGame ResolveEffect(System.Action<TestGame, IGameEffects> action, System.Action<TestGame> setUp = null)
        {
            var effect = new Effect();
            var game = new TestGame(effects: effect);
            setUp?.Invoke(game);
            effect.Action = effects => action(game, effects);
            var spell = game.Put(0, MockDecks.Card("Spell", "{G}", "Instant"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.PassAround();
            return game;
        }

        [Test]
        public void ZeroLifeLoses()
        {
            var game = ResolveEffect((_, effects) => effects.ChangeLife(1, -40));
            AssertLost(game, 1, StateBasedAction.ZeroLife);
        }

        [Test]
        public void TenPoisonLosesAndNineDoesNot()
        {
            var game = new TestGame();
            game.Player(2).PoisonCounters = 9;
            game.Pass();
            Assert.That(game.Player(2).HasLost, Is.False);
            game.Player(2).PoisonCounters = 10;
            game.Pass();
            AssertLost(game, 2, StateBasedAction.TenPoison);
        }

        [Test]
        public void DrawingFromAnEmptyLibraryLosesButAnEmptyLibraryDoesNot()
        {
            var game = new TestGame(librarySize: 8);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Library, Is.Empty);
            Assert.That(game.Player(0).HasLost, Is.False);

            game.AdvanceTo(TurnStep.EndStep, 3);
            for (var i = 0; i < 40 && !game.Player(0).HasLost; i++)
            {
                if (game.State.Decision == DecisionType.Choice) game.Choose(0); else game.Pass();
            }
            AssertLost(game, 0, StateBasedAction.EmptyLibraryDraw);
        }

        [Test]
        public void TwentyOneCombatDamageFromOneCommanderLoses()
        {
            var game = new TestGame();
            var commander = game.Put(0, CommanderCard("Boss", 11), isCommander: true);
            game.Player(1).Life = 100;
            game.Attack((commander, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).CommanderDamageReceivedByCardId[commander.InstanceId], Is.EqualTo(11));
            Assert.That(game.Player(1).HasLost, Is.False);

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((commander, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(78));
            AssertLost(game, 1, StateBasedAction.CommanderDamage);
        }

        [Test]
        public void DamageFromTwoPartnersIsNotAddedUp()
        {
            var game = new TestGame();
            var first = game.Put(0, CommanderCard("First", 11), isCommander: true);
            var second = game.Put(0, CommanderCard("Second", 10), isCommander: true);
            game.Attack((first, GameTarget.Player(1)), (second, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(19));
            Assert.That(game.Player(1).CommanderDamageReceivedByCardId.Values, Is.EquivalentTo(new[] { 11, 10 }));
            Assert.That(game.Player(1).HasLost, Is.False);
        }

        [Test]
        public void OnlyCombatDamageCountsAsCommanderDamage()
        {
            CardInstance commander = null;
            var game = ResolveEffect((_, effects) => effects.DealDamage(commander.InstanceId, GameTarget.Player(1), 25),
                g => commander = g.Put(0, CommanderCard("Boss", 5), isCommander: true));
            Assert.That(game.Player(1).Life, Is.EqualTo(15));
            Assert.That(game.Player(1).CommanderDamageReceivedByCardId, Is.Empty);
        }

        [Test]
        public void PlayersWhoLoseTogetherDrawTheGame()
        {
            var game = ResolveEffect((g, effects) =>
            {
                foreach (var player in g.State.Players) effects.ChangeLife(player.PlayerId, -50);
            });
            Assert.That(game.State.IsGameOver, Is.True);
            Assert.That(game.State.WinnerId, Is.Null);
        }

        [Test]
        public void ZeroToughnessKillsEvenIndestructibleCreatures()
        {
            CardInstance myr = null;
            ResolveEffect((_, effects) => effects.AddCounters(myr.InstanceId, CounterType.MinusOneMinusOne, 1),
                g => myr = g.Put(1, MockDecks.Creature("Myr", "{3}", "Myr", 0, 1, "Indestructible")));
            Assert.That(myr.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(myr.Counters, Is.Empty);
        }

        [Test]
        public void LethalDamageDestroysUnlessIndestructible()
        {
            CardInstance bear = null, printed = null, granted = null;
            ResolveEffect((_, effects) =>
            {
                foreach (var card in new[] { bear, printed, granted }) effects.DealDamage(card.InstanceId, GameTarget.Card(card.InstanceId), 2);
            }, g =>
            {
                bear = g.Put(1, TestGame.Bear);
                printed = g.Put(1, MockDecks.Creature("Myr", "{3}", "Myr", 0, 1, "Indestructible"));
                granted = g.Put(1, TestGame.Bear);
                granted.GrantKeyword("Indestructible");
            });
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(printed.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(granted.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void UnknownToughnessDoesNotKillACreature()
        {
            var card = TestCard("*", "1+*");
            var game = new TestGame();
            var creature = game.Put(0, card);
            game.Pass();
            Assert.That(creature.Zone, Is.EqualTo(ZoneType.Battlefield));

            CardDefinition TestCard(string power, string toughness)
            {
                var definition = MockDecks.Creature("Goyf", "{1}{G}", "Lhurgoyf", 0, 0);
                definition.Power = power;
                definition.Toughness = toughness;
                return definition;
            }
        }

        [Test]
        public void LegendRuleLetsTheControllerKeepOne()
        {
            var game = new TestGame();
            var first = game.Put(1, Legend);
            var second = game.Put(1, Legend);
            var other = game.Put(2, Legend);
            game.Pass();

            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.LegendRule));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.AssertRejected(new PassPriority(1), "choice");
            game.Choose(1);
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield), "The rule only looks at one player's permanents.");
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
        }

        [TestCase(ZoneType.Graveyard)]
        [TestCase(ZoneType.Exile)]
        public void ACommanderCanReturnToTheCommandZone(ZoneType zone)
        {
            CardInstance commander = null;
            var game = ResolveEffect((_, effects) => effects.MoveCard(commander.InstanceId, zone),
                g => commander = g.Put(2, CommanderCard("Boss", 5), isCommander: true));

            Assert.That(commander.Zone, Is.EqualTo(zone), "It gets there first, so that it counts as having died.");
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CommanderReturn));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.Choose(0);
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Command));
            Assert.That(game.Player(2).CommandZone, Has.Member(commander));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));
        }

        [Test]
        public void ACommanderLeftInTheGraveyardIsNotAskedAboutAgain()
        {
            CardInstance commander = null;
            var game = ResolveEffect((_, effects) => effects.MoveCard(commander.InstanceId, ZoneType.Graveyard),
                g => commander = g.Put(0, CommanderCard("Boss", 5), isCommander: true));
            game.Choose(1);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Events.OfType<ChoiceRequested>().Count(e => e.Choice.Type == ChoiceType.CommanderReturn), Is.EqualTo(1));
        }

        [TestCase(ZoneType.Hand, 0, ZoneType.Command)]
        [TestCase(ZoneType.Hand, 1, ZoneType.Hand)]
        [TestCase(ZoneType.Library, 0, ZoneType.Command)]
        [TestCase(ZoneType.Library, 1, ZoneType.Library)]
        public void ACommanderIsAskedAboutBeforeItReachesAHandOrLibrary(ZoneType destination, int answer, ZoneType expected)
        {
            CardInstance commander = null;
            var game = ResolveEffect((_, effects) => effects.MoveCard(commander.InstanceId, destination),
                g => commander = g.Put(1, CommanderCard("Boss", 5), isCommander: true));

            Assert.That(commander.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CommanderRedirect));
            game.Choose(answer);
            Assert.That(commander.Zone, Is.EqualTo(expected));
            Assert.That(game.Player(1).GetZone(expected), Has.Member(commander));
            Assert.That(game.Player(1).Battlefield, Is.Empty);
        }

        [Test]
        public void DrawingPastACommanderInTheLibraryStillDrawsTheOtherCards()
        {
            CardInstance commander = null;
            var game = ResolveEffect((_, effects) => effects.DrawCards(1, 3), g =>
            {
                commander = g.Put(1, CommanderCard("Boss", 5), ZoneType.Library, isCommander: true);
                var library = g.Player(1).MutableZone(ZoneType.Library);
                library.Remove(commander);
                library.Insert(0, commander);
            });
            Assert.That(game.Player(1).Hand, Has.Count.EqualTo(9));
            game.Choose(1);
            Assert.That(game.Player(1).Hand, Has.Count.EqualTo(10).And.Member(commander));
        }

        [Test]
        public void APlayerWhoLosesTakesTheirCardsAlong()
        {
            CardInstance bear = null, stolen = null;
            var game = ResolveEffect((_, effects) => effects.ChangeLife(1, -40), g =>
            {
                bear = g.Put(1, TestGame.Bear);
                stolen = g.Put(2, TestGame.Bear, ZoneType.Hand);
                g.Engine.MoveCard(stolen, ZoneType.Battlefield, controllerId: 1);
            });
            Assert.That(bear.HasLeftGame, Is.True);
            Assert.That(game.State.TryGetCard(bear.InstanceId, out _), Is.False);
            Assert.That(stolen.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(2).Exile, Has.Member(stolen));
            Assert.That(game.State.Battlefield, Is.Empty);
        }

        private static void AssertLost(TestGame game, int playerId, StateBasedAction reason)
        {
            Assert.That(game.Player(playerId).HasLost, Is.True);
            Assert.That(game.LastEvent<PlayerLost>().PlayerId, Is.EqualTo(playerId));
            Assert.That(game.Events.OfType<SbaTriggered>().Last().Action, Is.EqualTo(reason));
            Assert.That(game.State.IsGameOver, Is.False);
        }
    }
}

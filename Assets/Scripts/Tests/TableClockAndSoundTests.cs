using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The time you have at the table, and what there is to hear.</summary>
    public sealed class TableClockAndSoundTests
    {
        private static TableGame Create(TestGame test, float turn = 0, int timeOuts = 0, float response = 3) =>
            new TableGame(test.Engine, new TablePace { Turn = turn, TimeOuts = timeOuts, Response = response });

        private static void TickUntilYouWait(TableGame game)
        {
            for (var i = 0; i < 2000 && !game.IsWaitingForYou && !game.IsOver; i++) game.Tick(1);
            Assert.That(game.IsWaitingForYou, Is.True, game.Prompt);
        }

        [Test]
        public void WithoutALimitTheGameWaits()
        {
            var game = Create(new TestGame(2).Main());
            Assert.That(game.TurnTimeLeft, Is.Null);
            Assert.That(game.Tick(100000), Is.False);
            Assert.That((game.State.TurnNumber, game.Part), Is.EqualTo((1, (TurnPart?)TurnPart.Main1)));
        }

        [Test]
        public void TimeOutsComeFirstAndThenTheTurnEnds()
        {
            var game = Create(new TestGame(2).Main(), turn: 60, timeOuts: 1);
            Assert.That(game.Tick(59), Is.False);
            Assert.That(game.TurnTimeLeft, Is.EqualTo(1));
            game.Tick(1);
            Assert.That((game.TimeOutsLeft, game.TurnTimeLeft, game.State.TurnNumber), Is.EqualTo((0, (float?)30, 1)));
            Assert.That(game.IsWaitingForYou, Is.True);

            game.Tick(30);
            Assert.That(game.IsWaitingForYou, Is.False);
            for (var i = 0; i < 50 && game.State.TurnNumber == 1; i++) game.Tick(1);
            Assert.That(game.State.TurnNumber, Is.EqualTo(2));
            TickUntilYouWait(game);
            Assert.That(game.TurnTimeLeft, Is.EqualTo(60), "The next turn has its own time.");
        }

        [Test]
        public void WithoutTimeYouKeepYourHand()
        {
            var game = new TableGame(5, MockDecks.CreateSeats(2), new TablePace { Turn = 20 }, new GameOptions { StartingPlayerId = 0 });
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Mulligan));
            game.Tick(20);
            game.Tick(5);
            Assert.That((game.State.GetPlayer(0).HasKeptHand, game.State.GetPlayer(0).MulligansTaken), Is.EqualTo((true, 0)));
        }

        [Test]
        public void AttackersThatWerePickedStillAttack()
        {
            var test = new TestGame(2);
            var bear = test.Put(0, TestGame.Bear);
            test.Put(0, TestGame.Bear);
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var game = Create(test, turn: 60);
            game.Pick(TableCard.FaceUp(test.State, 0, new[] { bear }, TableGame.You));
            game.Tick(60);
            Assert.That(test.State.Combat.Attackers.Select(a => a.CardId), Is.EqualTo(new[] { bear.InstanceId }));
        }

        [Test]
        public void YouCanHaveAsLongAsYouLikeToRespond()
        {
            var test = new TestGame(2).Main(1);
            foreach (var card in test.Player(0).Hand.ToList()) test.Engine.MoveCard(card, ZoneType.Library);
            for (var i = 0; i < 2; i++) test.Put(0, MockDecks.BasicLand('U'));
            test.Put(0, TestCards.Counterspell, ZoneType.Hand);
            test.GiveMana(1, "GG");
            var bear = test.Put(1, TestGame.Bear, ZoneType.Hand);
            test.Submit(new CastSpell(1, bear.InstanceId));
            test.Pass();
            var game = Create(test, response: 0);
            Assert.That((game.IsResponding, game.IsWaitingForYou, game.ResponseLeft), Is.EqualTo((true, true, (float?)null)));
            game.Tick(10000);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Stack));
            Assert.That(game.MainButton.Text, Is.EqualTo("Don't Respond"));
            Assert.That(game.MainButton.Press().Error, Is.Null);
            Assert.That(game.IsResponding, Is.False);
        }

        [Test]
        public void AGameGoesOnWhenYouNeverDoAnything([Range(2, 4)] int players)
        {
            var game = new TableGame(players, MockDecks.CreateSeats(players), new TablePace { Turn = 15, TimeOuts = 2 });
            for (var i = 0; i < 30000 && !game.IsOver; i++) game.Tick(5);
            Assert.That(game.IsOver, Is.True, $"Turn {game.State.TurnNumber}: {game.Prompt}");
        }

        // ---------------------------------------------------------------- Sounds

        private static SoundType[] Cast(TestGame test, CardDefinition card, params GameTarget[] targets)
        {
            test.GiveMana(0, "WUBRGWUBRG");
            var game = Create(test);
            var spell = test.Put(0, card, ZoneType.Hand);
            game.TakeSounds();
            Assert.That(game.Submit(new CastSpell(0, spell.InstanceId, 0, targets)).Error, Is.Null);
            for (var i = 0; i < 100 && test.State.Stack.Count > 0; i++) game.Tick(1);
            return game.TakeSounds().ToArray();
        }

        [Test]
        public void AnInstantAndItsDamageCanBeHeard()
        {
            var test = new TestGame(2).Main();
            Assert.That(Cast(test, TestCards.LightningBolt, GameTarget.Player(1)), Is.EqualTo(new[] { SoundType.PlayerDamage, SoundType.Instant }));
            var giant = test.Put(1, MockDecks.Creature("Giant", "{R}", "Giant", 5, 5));
            Assert.That(Cast(test, TestCards.LightningBolt, TestGame.On(giant)), Is.EqualTo(new[] { SoundType.CreatureDamage, SoundType.Instant }));
        }

        [Test]
        public void ACreatureThatEntersCanBeHeard() => Assert.That(Cast(new TestGame(2).Main(), TestGame.Bear), Is.EqualTo(new[] { SoundType.Creature }));

        [TestCase(2, false)]
        [TestCase(3, true)]
        public void SeveralCreaturesAtOnceAreABoardWipe(int creatures, bool isWipe)
        {
            var test = new TestGame(2).Main();
            for (var i = 0; i < creatures; i++) test.Put(i % 2, TestGame.Bear);
            Assert.That(Cast(test, TestCards.WrathOfGod), Is.EqualTo(isWipe ? new[] { SoundType.BoardWipe, SoundType.Sorcery } : new[] { SoundType.Sorcery }));
        }
    }
}

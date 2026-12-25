using System.Linq;
using Commander.Core.Engine;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Choosing who attacks and blocks whom.</summary>
    public sealed class CombatPicksTests
    {
        private const int Bear = 10;
        private const int Wolf = 11;
        private const int Goaded = 12;
        private static readonly GameTarget P1 = GameTarget.Player(1);
        private static readonly GameTarget P2 = GameTarget.Player(2);
        private static readonly GameTarget P3 = GameTarget.Player(3);

        /// <summary>Two creatures that can attack anybody, and one that has to attack P2 or P3.</summary>
        private static CombatPicks Create() => new CombatPicks(true,
            new[] { Bear, Wolf }.SelectMany(c => new[] { P1, P2, P3 }.Select(t => (c, t))).Concat(new[] { (Goaded, P2), (Goaded, P3) }), new[] { (Goaded, P2) });

        [Test]
        public void FirstTheCreatureAndThenThePlayer()
        {
            var picks = Create();
            picks.Pick(Bear);
            Assert.That(picks.Undecided, Is.EqualTo(new[] { Bear }));
            Assert.That(picks.Choose(P3), Is.True);
            picks.Pick(Wolf);
            Assert.That(picks.Undecided, Is.EqualTo(new[] { Wolf }), "Each creature may attack somebody else.");
            Assert.That(picks.Choose(P1), Is.True);
            Assert.That((picks.Targets[Bear].Single(), picks.Targets[Wolf].Single(), picks.Aim), Is.EqualTo((P3, P1, (GameTarget?)null)));
        }

        [Test]
        public void FirstThePlayerAndThenTheCreatures()
        {
            var picks = Create();
            picks.Choose(P1);
            picks.Pick(Bear);
            picks.Pick(Wolf);
            Assert.That((picks.Targets[Bear].Single(), picks.Targets[Wolf].Single(), picks.Undecided.Count), Is.EqualTo((P1, P1, 0)));
            picks.Choose(P2);
            Assert.That(picks.Targets[Bear].Single(), Is.EqualTo(P1), "Those that were sent before stay there.");
            picks.Pick(Bear);
            Assert.That(picks.Targets[Bear].Single(), Is.EqualTo(P2), "Selecting it again sends it to the new one.");
            picks.Pick(Bear);
            Assert.That(picks.Targets.Contains(Bear), Is.False, "And once more calls it back.");
        }

        [Test]
        public void ACreatureCanBeSentToSomebodyElseOrCalledBack()
        {
            var picks = Create();
            picks.Pick(Bear);
            picks.Choose(P1);
            picks.Pick(Bear);
            Assert.That((picks.Undecided.Single(), picks.Targets.Contains(Bear)), Is.EqualTo((Bear, false)));
            picks.Pick(Bear);
            Assert.That(picks.Undecided, Is.Empty);
            Assert.That(picks.IsChanged, Is.False);
        }

        [Test]
        public void ACreatureThatCannotGoThereKeepsWaiting()
        {
            var picks = Create();
            picks.Pick(Goaded); // It had a target from the start.
            picks.Pick(Bear);
            Assert.That(picks.Choose(P1), Is.False);
            Assert.That((picks.Targets[Bear].Single(), picks.Undecided.Single()), Is.EqualTo((P1, Goaded)));
            Assert.That(picks.Choose(P3), Is.True);
            Assert.That(picks.Targets[Goaded].Single(), Is.EqualTo(P3));
        }

        [Test]
        public void EverythingWaitsForOneAnswerOrFollowsTheOthers()
        {
            var picks = Create();
            picks.PickAll();
            Assert.That(picks.Undecided, Is.EquivalentTo(new[] { Bear, Wolf }));
            Assert.That(picks.HasIdleCreatures, Is.False);
            picks.Choose(P3);
            Assert.That((picks.Targets[Bear].Single(), picks.Targets[Wolf].Single(), picks.Targets[Goaded].Single()), Is.EqualTo((P3, P3, P2)));

            picks.StartOver();
            Assert.That(picks.Targets.Select(t => t.Key), Is.EqualTo(new[] { Goaded }));
            picks.Pick(Bear);
            picks.Choose(P1);
            picks.PickAll();
            Assert.That(picks.Targets[Wolf].Single(), Is.EqualTo(P1));
        }

        [Test]
        public void WithOneOpponentThereIsNothingToAsk()
        {
            var picks = new CombatPicks(true, new[] { (Bear, P1), (Wolf, P1) });
            picks.Pick(Bear);
            Assert.That(picks.Targets[Bear].Single(), Is.EqualTo(P1));
            picks.Pick(Bear);
            Assert.That((picks.Targets.Count, picks.Undecided.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public void TheTableListsWhomYouCanAttack()
        {
            var test = new TestGame(4);
            var bear = test.Put(0, TestGame.Bear);
            var walker = test.Put(2, RulesText.Planeswalker(4));
            var land = test.Put(3, MockDecks.BasicLand('G'));
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var game = new TableGame(test.Engine);
            Assert.That(game.Prompt, Is.EqualTo("Click one of your creatures, then the player it should attack."));
            Assert.That(game.FindCombatTarget(Show(test, 3, land)), Is.EqualTo(P3), "Any permanent stands for its player.");
            Assert.That(game.FindCombatTarget(Show(test, 2, walker)), Is.EqualTo(GameTarget.Card(walker.InstanceId)));
            Assert.That(game.FindCombatTarget(Show(test, 0, bear)), Is.Null);

            game.Pick(Show(test, 0, bear));
            Assert.That(game.Prompt, Is.EqualTo($"Now click whom {bear.Name} should attack."));
            Assert.That(game.DescribePick(Show(test, 0, bear)), Is.EqualTo("attacks whom?"));
            game.Picks.Choose(P2);
            Assert.That(game.GetCombatOptions().Select(o => o.Text), Is.EqualTo(new[]
            {
                "P1 (40 life)", "P2 (40 life): 1 attacker, 2 damage", "P3 (40 life)", $"{walker.Name} (of P2)"
            }));
            Assert.That(game.MainButton.Text, Is.EqualTo("Attack with 1"));
        }

        [Test]
        public void NoArrowsAreLeftWhenTheGameIsOver()
        {
            var test = new TestGame(2);
            var bear = test.Put(1, TestGame.Bear);
            test.Player(0).Life = 2;
            test.AdvanceTo(TurnStep.DeclareAttackers, 1);
            test.Submit(new DeclareAttackers(1, new AttackDeclaration(bear.InstanceId, GameTarget.Player(0))));
            Assert.That(TableArrow.Find(test.State).Count(), Is.EqualTo(1));
            while (!test.State.IsGameOver) test.Submit(LegalActionGenerator.GetLegalActions(test.State, test.State.DecisionPlayerId)[0]);
            Assert.That(TableArrow.Find(test.State), Is.Empty);
        }

        [Test]
        public void TheTableSaysWhyACreatureCannotAttack()
        {
            var test = new TestGame(3);
            test.Put(0, TestGame.Bear);
            var tapped = test.Put(0, TestGame.Bear);
            var land = test.Put(0, MockDecks.BasicLand('G'));
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            tapped.IsTapped = true;
            var game = new TableGame(test.Engine);
            Assert.That(game.ExplainWhyNot(Show(test, 0, tapped)), Is.EqualTo($"{tapped.Name} is tapped."));
            Assert.That(game.ExplainWhyNot(Show(test, 0, land)), Is.EqualTo("Forest is not a creature, so it cannot attack."));
            tapped.IsTapped = false;
            tapped.SummoningSickness = true;
            game = new TableGame(test.Engine);
            Assert.That(game.ExplainWhyNot(Show(test, 0, tapped)), Is.EqualTo($"{tapped.Name} is new this turn. It can attack from your next turn on."));
        }

        private static TableCard Show(TestGame test, int seat, CardInstance card) => TableCard.FaceUp(test.State, seat, new[] { card }, TableGame.You);
    }
}

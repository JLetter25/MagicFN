using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // More than one combat in a turn (500.8), played with the buttons of the table.
    public sealed partial class TableTests
    {
        /// <summary>Uses the ability of a permanent that says this. It has to glow.</summary>
        private static void Use(TableGame game, CardInstance card, string text)
        {
            var action = game.GetActions(Find(game, card)).Single(a => a.Text.Contains(text));
            Assert.That(game.Submit(action).Error, Is.Null);
            WaitForYou(game);
        }

        /// <summary>Attacks a player with these creatures, and waits until there is something to do again.</summary>
        private static void Attack(TableGame game, int player, params CardInstance[] creatures)
        {
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareAttackers), game.Prompt);
            foreach (var creature in creatures) game.Pick(Find(game, creature));
            if (game.MainButton == null) game.Picks.Choose(GameTarget.Player(player));
            Press(game.MainButton, $"Attack with {creatures.Length}");
            WaitForYou(game);
        }

        private static void Answer(TableGame game, string text)
        {
            Assert.That(game.Submit(game.GetActions().Single(a => a.Text == text)).Error, Is.Null);
            WaitForYou(game);
        }

        /// <summary>Your main phase with Aggravated Assault, a Bear, ten Mountains, and a land in your hand, so that there is always something left to play.</summary>
        private static (TestGame Test, TableGame Game, CardInstance Assault, CardInstance Bear) CreateAssault()
        {
            var test = CreateMain();
            PutLands(test, 'R', 10);
            test.Put(0, TestGame.Forest, ZoneType.Hand);
            var (assault, bear) = (test.Put(0, RealCards.Real("Aggravated Assault")), test.Put(0, TestGame.Bear));
            return (test, new TableGame(test.Engine), assault, bear);
        }

        [Test]
        public void AggravatedAssaultAfterCombatLeadsToAnotherOne()
        {
            var (test, game, assault, bear) = CreateAssault();
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, bear);
            for (var combat = 2; combat <= 3; combat++)
            {
                Assert.That((game.Part, game.MainButton.Text, game.SecondButton == null, bear.IsTapped), Is.EqualTo(((TurnPart?)TurnPart.Main2, "End Turn", true, true)));
                Use(game, assault, "Untap all");
                Assert.That((bear.IsTapped, game.SecondButton.Text), Is.EqualTo((false, "End Turn")));
                Assert.That(game.Prompt, Does.StartWith("Your turn. You have another combat. You can still play a land."));
                Press(game.MainButton, "Go to Combat");
                WaitForYou(game);
                Attack(game, 1, bear);
                Assert.That(test.Player(1).Life, Is.EqualTo(40 - 2 * combat));
            }
            Press(game.MainButton, "End Turn");
            WaitForYou(game);
            Assert.That(test.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void AggravatedAssaultBeforeCombatLeadsToTwoOfThem()
        {
            var (test, game, assault, bear) = CreateAssault();
            Use(game, assault, "Untap all");
            Assert.That(game.Prompt, Does.StartWith("Your turn. You have 2 combats."));
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, bear);
            Assert.That((game.Part, bear.IsTapped), Is.EqualTo(((TurnPart?)TurnPart.Main2, true)));
            Assert.That(game.Prompt, Does.StartWith("Your turn. You have another combat."), "The usual one is still to come, although the Bear is tapped.");
            Use(game, assault, "Untap all");
            Assert.That(game.Prompt, Does.StartWith("Your turn. You have 2 more combats."));
            for (var combat = 2; combat <= 3; combat++)
            {
                Press(game.MainButton, "Go to Combat");
                WaitForYou(game);
                if (combat == 2) Attack(game, 1, bear); // Nothing untaps it for the last one.
            }
            Assert.That((test.Player(1).Life, game.Part, game.MainButton.Text), Is.EqualTo((36, (TurnPart?)TurnPart.Main2, "End Turn")));
        }

        [Test]
        public void WithNothingLeftToPlayTheAddedCombatComesByItself()
        {
            var test = CreateMain();
            PutLands(test, 'R', 5);
            var (assault, bear) = (test.Put(0, RealCards.Real("Aggravated Assault")), test.Put(0, TestGame.Bear));
            var game = new TableGame(test.Engine);
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, bear);
            Use(game, assault, "Untap all");
            Assert.That((game.Part, test.State.Decision), Is.EqualTo(((TurnPart?)TurnPart.Combat, DecisionType.DeclareAttackers)));
            Attack(game, 1, bear);
            Assert.That(test.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void EndingTheTurnSkipsAnAddedCombat()
        {
            var (test, game, assault, _) = CreateAssault();
            Use(game, assault, "Untap all");
            Press(game.SecondButton, "End Turn");
            while (test.State.ActivePlayerId == 0)
            {
                Assert.That(game.IsWaitingForYou, Is.False, game.Prompt);
                game.Tick(1);
            }
            Assert.That(test.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void DowsingDaggerPaysForAggravatedAssault()
        {
            var test = CreateMain(3);
            PutLands(test, 'G', 6);
            var (dagger, assault) = (test.Put(0, RealTwoFacedCards.Real("Dowsing Dagger"), ZoneType.Hand), test.Put(0, RealCards.Real("Aggravated Assault")));
            var bear = test.Put(0, TestGame.Bear);
            var game = new TableGame(test.Engine);
            Use(game, dagger, "Dowsing Dagger");
            Assert.That((game.Prompt, game.Outcome), Is.EqualTo(("Dowsing Dagger: choose target opponent.",
                "When Dowsing Dagger enters, target opponent creates two 0/2 green Plant creature tokens with defender.")));
            Answer(game, "P2");
            Assert.That(test.Player(2).Battlefield.Count(c => c.Name == "Plant" && c.IsToken && c.HasKeyword(Keyword.Defender) && c.Toughness == 2), Is.EqualTo(2));

            Use(game, dagger, "Equip");
            game.Submit(game.GetActions().First(a => a.CardId == bear.InstanceId));
            WaitForYou(game);
            Assert.That((dagger.AttachedToId == bear.InstanceId, bear.Power, bear.Toughness), Is.EqualTo((true, 4, 3)));
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, bear);
            Assert.That(game.Prompt, Is.EqualTo("Dowsing Dagger: Transform Dowsing Dagger?"));
            Assert.That(game.Explanation, Does.EndWith("The other side is Lost Vale, a land. It says: \"{T}: Add three mana of any one color.\""));
            Answer(game, "Yes");
            Assert.That((dagger.Name, dagger.IsTapped, dagger.AttachedToId == null, bear.Power, test.Player(1).Life), Is.EqualTo(("Lost Vale", false, true, 2, 36)));
            Assert.That(game.GetView().Seats[0].BackRow.Any(c => c.CardIds.Contains(dagger.InstanceId)), Is.True, "It lies with the lands.");
            Assert.That(string.Join(", ", game.GetManaActions(Find(game, dagger)).Select(a => a.Text.Substring(a.Text.IndexOf('{')))),
                Is.EqualTo("{W}{W}{W}, {U}{U}{U}, {B}{B}{B}, {R}{R}{R}, {G}{G}{G}"));

            // Three red mana from Lost Vale, and two of the Forests.
            Use(game, assault, "Untap all");
            Assert.That((dagger.IsTapped, test.Player(0).Battlefield.Count(c => c.Name == "Forest" && c.IsTapped), bear.IsTapped), Is.EqualTo((true, 6, false)));
            Attack(game, 1, bear);
            Assert.That(test.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void ACreatureThatComesAsCombatBeginsCanAttack()
        {
            var test = CreateMain();
            test.Put(0, TestGame.Forest, ZoneType.Hand);
            var bear = test.Put(0, TestGame.Bear);
            bear.SummoningSickness = true;
            var helm = test.Put(0, RealCards.Real("Helm of the Host"));
            helm.AttachedToId = bear.InstanceId;
            var game = new TableGame(test.Engine);
            Assert.That(game.SecondButton.Text, Is.EqualTo("End Turn"), "The Bear cannot attack yet, but its copy will have haste.");
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            var copy = test.Player(0).Battlefield.Single(c => c.IsToken);
            Attack(game, 1, copy);
            Assert.That(test.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void MoraugUntapsForTheCombatOfALandAfterCombat()
        {
            var test = CreateMain();
            var lands = Enumerable.Range(0, 2).Select(_ => test.Put(0, TestGame.Forest, ZoneType.Hand)).ToList();
            test.Player(0).LandsPlayedThisTurn = -1;
            var moraug = test.Put(0, RealCards.Real("Moraug, Fury of Akoum"));
            var game = new TableGame(test.Engine);
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, moraug);
            Assert.That((test.Player(1).Life, moraug.IsTapped), Is.EqualTo((33, true)));
            Use(game, lands[0], "Forest");
            Assert.That((moraug.IsTapped, game.SecondButton.Text), Is.EqualTo((true, "End Turn")), "It untaps only as that combat begins.");
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Attack(game, 1, moraug);
            Assert.That(test.Player(1).Life, Is.EqualTo(25));
        }

        [Test]
        public void ACombatThatIsSkippedIsNotOffered()
        {
            var test = CreateMain();
            test.Put(0, TestGame.Forest, ZoneType.Hand);
            test.Put(0, TestGame.Bear);
            test.Player(0).StepsToSkip.Add(TurnStep.BeginningOfCombat);
            var game = new TableGame(test.Engine);
            Assert.That((game.MainButton.Text, game.SecondButton == null), Is.EqualTo(("End Turn", true)));
        }
    }
}

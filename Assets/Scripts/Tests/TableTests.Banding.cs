using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // Banding (702.22): who attacks together, and damage that the other player divides.
    public sealed partial class TableTests
    {
        [Test]
        public void ABandIsFormedAndShownAtTheTable()
        {
            var test = new TestGame(2, options: new GameOptions()).Main();
            var (hero, bear) = (test.Put(0, RealCards.Real("Benalish Hero")), test.Put(0, TestGame.Bear));
            var guard = test.Put(1, MockDecks.Creature("Guard", "{G}", "Beast", 3, 9));
            var tables = TableGame.CreateShared(test.Engine, Enumerable.Range(0, 2).ToDictionary(i => i, _ => new TablePace()));
            var (yours, theirs) = (tables[0], tables[1]);
            test.Attack((hero, GameTarget.Player(1)), (bear, GameTarget.Player(1)));

            Assert.That((yours.Prompt, theirs.WaitingFor), Is.EqualTo(("Who attacks in a band with Benalish Hero?", "P0 chooses who attacks in a band")));
            Assert.That(string.Join(", ", yours.GetActions().Select(a => a.Text)), Is.EqualTo("Bear [2/2, tapped, attacks P1], Nobody"));
            Assert.That(yours.Explanation, Does.StartWith("Creatures with banding can attack together with others"));
            test.Say("Bear");
            Assert.That((Find(theirs, hero).Notes.Contains("in a band with Bear"), Find(yours, bear).Notes.Contains("in a band with Benalish Hero")), Is.EqualTo((true, true)));

            test.PassAround();
            test.Submit(new DeclareBlockers(1, new BlockDeclaration(guard.InstanceId, bear.InstanceId)));
            Assert.That(Find(yours, guard).Notes, Does.Contain("blocks Benalish Hero and Bear"));
            test.PassAround();
            Assert.That(test.State.Decision, Is.EqualTo(DecisionType.AssignDamage));
            Assert.That((yours.Prompt, yours.Explanation), Is.EqualTo(("Because of banding, you divide the 3 damage of Guard. Who gets it?", "Deal Damage divides it so that as few of your creatures die as possible.")));
            Assert.That(theirs.WaitingFor, Does.StartWith("P0 "));
            Assert.That(string.Join(", ", yours.GetActions().Select(a => a.Text)), Is.EqualTo("Guard deals 3 to Benalish Hero, Guard deals 3 to Bear, Divide It Yourself"));
            Assert.That(yours.MainButton.Text, Is.EqualTo("Deal Damage"));
            yours.MainButton.Press();
            Assert.That((hero.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "The hero is worth less.");
        }

        [Test]
        public void BandingIsExplainedInWords()
        {
            Assert.That(WordHelp.FindMeaning("Banding"), Does.Contain("Whoever blocks one blocks all"));
            var test = CreateMain(players: 2);
            var hero = test.Put(0, RealCards.Real("Benalish Hero"));
            var game = new TableGame(test.Engine);
            Assert.That(WordHelp.Explain(Find(game, hero), 5).Any(line => line.Contains("Banding")), Is.True);
        }
    }
}

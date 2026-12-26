using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // Assist: another person helps to pay for a spell (702.132).
    public sealed partial class TableTests
    {
        /// <summary>Two people and two bots. The first one has an Island and Huddle Up, and the second one two Forests.</summary>
        private static (TestGame Test, CardInstance Huddle, IReadOnlyDictionary<int, TableGame> Tables) CreateHuddle(int islands = 1)
        {
            var test = CreateMain(players: 4);
            PutLands(test, 'U', islands);
            for (var i = 0; i < 2; i++) test.Put(1, TestGame.Forest);
            for (var i = 0; i < 2; i++) test.Put(2, TestGame.Forest);
            var huddle = test.Put(0, RealCards.Real("Huddle Up"), ZoneType.Hand);
            return (test, huddle, TableGame.CreateShared(test.Engine, Enumerable.Range(0, 2).ToDictionary(i => i, _ => new TablePace())));
        }

        [Test]
        public void ASpellThatNeedsHelpIsFoundByClickingIt()
        {
            var (_, huddle, tables) = CreateHuddle();
            var (yours, theirs) = (tables[0], tables[1]);
            Assert.That(yours.GetActions(Find(yours, huddle)), Is.Empty, "It does not glow, because it takes more than a click.");
            Assert.That(yours.Prompt, Is.EqualTo("Your turn. You can still play Huddle Up if another player helps to pay for it. Click it to ask."));
            Assert.That(yours.ExplainWhyNotPlay(Find(yours, huddle)), Is.EqualTo("Huddle Up costs 3 mana, and you have 1 left. Click it to ask another player to help pay for it."));
            var offer = yours.GetManaActions(Find(yours, huddle)).Single();
            Assert.That(offer.Text, Is.EqualTo("Cast Huddle Up {2}{U} (ask for help)"));

            Assert.That(yours.Submit(offer).Error, Is.Null);
            foreach (var name in new[] { "You", "P1" }) Assert.That(yours.Submit(yours.GetActions().First(a => a.Text.StartsWith(name))).Error, Is.Null);
            Assert.That(string.Join(", ", yours.GetActions().Select(a => a.Text)), Is.EqualTo("P1 (up to {2}), Cancel"), "Bots do not help, so they are not asked.");
            Assert.That((yours.GetQuestion().Look, theirs.WaitingFor), Is.EqualTo((QuestionLook.Answers, "P0 chooses whom to ask for help with a spell")));
            Assert.That(yours.Explanation, Does.StartWith("The spell has assist"));
            yours.Submit(yours.GetActions()[0]);

            Assert.That((yours.WaitingFor, theirs.WaitingFor), Is.EqualTo(("P1 decides whether to help pay for a spell", (string)null)));
            Assert.That(string.Join(", ", theirs.GetActions().Select(a => a.Text)), Is.EqualTo("Pay {2}, Pay nothing"));
            Assert.That(theirs.Prompt, Does.StartWith("P0 casts Huddle Up targeting P0 and P1 and asks you to help pay for it."));
            Assert.That(theirs.GetQuestion().Shown.Select(s => s.Card.Name), Is.EqualTo(new[] { "Huddle Up" }), "They see what they pay for.");
            theirs.Submit(theirs.GetActions()[0]);
            Assert.That(huddle.Zone, Is.EqualTo(ZoneType.Stack));
        }

        [Test]
        public void WhoeverCanPayAloneMayStillAskForHelp()
        {
            var (_, huddle, tables) = CreateHuddle(islands: 3);
            var yours = tables[0];
            Assert.That(yours.Submit(yours.GetActions(Find(yours, huddle)).Single()).Error, Is.Null);
            foreach (var name in new[] { "You", "P1" }) yours.Submit(yours.GetActions().First(a => a.Text.StartsWith(name)));
            Assert.That(string.Join(", ", yours.GetActions().Select(a => a.Text)), Is.EqualTo("P1 (up to {2}), Nobody, Cancel"));
        }

        [Test]
        public void AgainstBotsNobodyCanBeAsked()
        {
            var (test, huddle, _) = CreateHuddle();
            var game = new TableGame(test.Engine);
            Assert.That((game.Prompt.Contains("Huddle Up"), game.GetManaActions(Find(game, huddle)).Count), Is.EqualTo((false, 0)));
            Assert.That(game.ExplainWhyNotPlay(Find(game, huddle)), Is.EqualTo("Huddle Up costs 3 mana, and you have 1 left."));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Rules that only some cards need, with the official text of such cards. RULES.md lists which rule each test is for.
    /// </summary>
    public sealed class RulesGapTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);

        // ---------------------------------------------------------------- Dividing damage and counters (601.2d)

        [Test]
        public void DamageIsDividedWhileTheSpellIsCast()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)) };
            game.Cast(0, Real("Fire Covenant"), "BCR");
            game.Say("4", bears[0].Name, bears[1].Name);
            Assert.That(game.Options.Take(3), Is.EqualTo(new[] { 1, 2, 3 }.Select(n => $"{n} for {bears[0].Name}")), "The other one needs at least 1.");
            game.Say("3 for " + bears[0].Name);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.ResolveStack();
            Assert.That((bears[0].Zone, bears[1].DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ATargetThatIsGoneTakesItsShareWithIt()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)) };
            game.Resolve(0, Real("Inferno Titan"), "CCCCRR");
            game.Say(bears[0].Name, bears[1].Name, "No target", "2 for " + bears[0].Name);
            game.Engine.MoveCard(bears[0], ZoneType.Hand);
            game.ResolveStack();
            Assert.That(bears[1].DamageMarked, Is.EqualTo(1), "The 2 for the other one are lost.");
        }

        [Test]
        public void ACopyKeepsTheDivision()
        {
            var game = new TestGame().Main();
            var walls = new[] { game.Put(1, Creature(0, 8)), game.Put(1, Creature(0, 9)) };
            var spell = game.Cast(0, Real("Fire Covenant"), "BCR");
            game.Say("4", walls[0].Name, walls[1].Name, "3 for " + walls[0].Name);
            game.Cast(0, Real("Reverberate"), "RR", On(spell));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(walls.Select(w => w.DamageMarked), Is.EqualTo(new[] { 6, 2 }));
        }

        [Test]
        public void ASingleTargetGetsEverythingWithoutAQuestion()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Electrolyze"), "CUR", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The explanations of words on cards.</summary>
    public sealed class WordHelpTests
    {
        private static TableCard Show(string name, string text)
        {
            var test = new TestGame(2);
            var card = test.Put(0, MockDecks.Creature(name, "{1}", "Bear", 2, 2, text));
            return TableCard.FaceUp(test.State, 0, new[] { card }, 0);
        }

        private static string[] FindWords(TableCard card) => WordHelp.Explain(card, 9).Select(l => l.Split(':')[0]).ToArray();

        [Test]
        public void WordsAreExplainedInTheOrderOfTheText() =>
            Assert.That(FindWords(Show("Test", "Trample, haste\nWhen Test enters, scry 2.")), Is.EqualTo(new[] { "Trample", "Haste", "Scry" }));

        [Test]
        public void OnlyWholeWordsCountAndNoNames() => Assert.That(FindWords(Show("Storm Reach", "Haste\nWhen Storm Reach dies, flashbacks count.")), Is.EqualTo(new[] { "Haste", "Flashback" }));

        [Test]
        public void TheNameOfAnAbilityIsNotExplained() =>
            Assert.That(FindWords(Show("Test", "Sneak Attack — When Test enters, scry 2.\nLandfall — Whenever a land you control enters, you gain 1 life.\nSneak {1}{U}")),
                Is.EqualTo(new[] { "Scry", "Landfall", "Sneak" }));

        [Test]
        public void ACreatureThatIsNewSaysSo()
        {
            var test = new TestGame(2);
            var card = test.Put(0, TestGame.Bear);
            card.SummoningSickness = true;
            var lines = WordHelp.Explain(TableCard.FaceUp(test.State, 0, new[] { card }, 0), 9);
            Assert.That(lines.Single(), Does.StartWith("Summoning sick"));
        }

        [Test]
        public void AFaceDownCardIsNotExplained() => Assert.That(WordHelp.Explain(TableCard.FaceDown(0, ZoneType.Hand), 9), Is.Empty);
    }
}

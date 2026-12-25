using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>A text must work completely or be reported. Guessing would be worse than doing nothing.</summary>
    public sealed class OracleParserTests
    {
        private static CardCoverage Read(string typeLine, string text) =>
            DeckCoverageReport.Create("One card", new[] { MockDecks.Card("Test Card", "{1}{G}", typeLine, text, 2, 2) }).Cards.Single();

        [TestCase("Instant", "Destroy target creature.")]
        [TestCase("Instant", "Exile target artifact or enchantment.")]
        [TestCase("Instant", "Test Card deals 4 damage to target creature or planeswalker.")]
        [TestCase("Instant", "Counter target noncreature spell.")]
        [TestCase("Instant", "Target creature gets +2/+2 until end of turn.")]
        [TestCase("Sorcery", "Draw two cards, then discard a card.")]
        [TestCase("Sorcery", "Each opponent loses 2 life and you gain 2 life.")]
        [TestCase("Sorcery", "Return target creature card from your graveyard to the battlefield.")]
        [TestCase("Creature — Elf", "Flying, vigilance\n{T}: Add {G}.")]
        [TestCase("Creature — Elf", "When this creature enters, draw a card.")]
        [TestCase("Creature — Elf", "Other Elves you control get +1/+1.")]
        [TestCase("Enchantment", "Landfall — Whenever a land you control enters, you gain 1 life.")]
        [TestCase("Artifact — Equipment", "Equipped creature gets +1/+1.\nEquip {2} ({2}: Attach to target creature you control. Equip only as a sorcery.)")]
        public void StandardTextsAreUnderstood(string typeLine, string text)
        {
            var card = Read(typeLine, text);
            Assert.That(card.UnimplementedLines, Is.Empty);
            Assert.That(card.Level, Is.EqualTo(CoverageLevel.Full));
            Assert.That(card.IsRegistered, Is.False);
            Assert.That(card.ImplementedLines, Has.Count.EqualTo(text.Split('\n').Length));
        }

        /// <summary>Each of them looks a lot like a text that is supported.</summary>
        [TestCase("Instant", "Destroy target creature that sneezed this turn.")]
        [TestCase("Instant", "Destroy target creature. Its controller sings a song.")]
        [TestCase("Instant", "Destroy target creature unless its controller sings a song.")]
        [TestCase("Instant", "Counter target spell or nonland permanent.")]
        [TestCase("Instant", "Target creature gets +2/+2 until the next full moon.")]
        [TestCase("Instant", "Draw two cards at the beginning of the next full moon.")]
        [TestCase("Sorcery", "Sacrifice a creature. You gain life equal to that creature's shoe size.")]
        [TestCase("Creature — Elf", "When this creature enters on a Tuesday, draw a card.")]
        [TestCase("Creature — Elf", "Whenever you sneeze, draw a card.")]
        [TestCase("Creature — Elf", "Other Elves you control get +1/+1 on Tuesdays.")]
        [TestCase("Creature — Elf", "Protection from Tuesdays")]
        [TestCase("Creature — Elf", "Bananas, dances")]
        [TestCase("Instant", "Kicker {X} and sneeze")]
        [TestCase("Creature — Elf", "{T}: Add {G}. Then sneeze.")]
        public void AnythingElseIsReportedWordForWord(string typeLine, string text)
        {
            var card = Read(typeLine, text);
            Assert.That(card.Level, Is.EqualTo(CoverageLevel.Unimplemented));
            Assert.That(card.UnimplementedLines, Is.EqualTo(new[] { text }));
        }

        [Test]
        public void ALineThatIsNotUnderstoodDoesNothingAtAll()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var spell = game.Resolve(0, TestCards.Sorcery("Destroy target creature. Its controller sings a song."), "G");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void PlayersReadTheNameOfTheCard()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, MockDecks.Creature("Curious Elf", "{G}", "Elf", 1, 1, "When this creature dies, you may exile it. If you do, draw a card.\n{G}: This creature gets +1/+1 until end of turn."));
            Assert.That(elf.Effective.Activated.Single().Text, Is.EqualTo("{G}: Curious Elf gets +1/+1 until end of turn."));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(elf));
            Assert.That(game.State.Stack.Single().Describe(), Does.Contain("When Curious Elf dies"));
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Not.Contain("~"));
        }

        [Test]
        public void SomeLinesCanWorkWithoutTheOthers()
        {
            var card = Read("Creature — Elf", "Flying\nWhenever you sneeze, draw a card.");
            Assert.That(card.Level, Is.EqualTo(CoverageLevel.Partial));
            Assert.That(card.ImplementedLines, Is.EqualTo(new[] { "Flying" }));
            Assert.That(card.UnimplementedLines, Is.EqualTo(new[] { "Whenever you sneeze, draw a card." }));
        }

        [Test]
        public void KeywordsInOneLineAreReportedOneByOne()
        {
            var card = Read("Creature — Elf", "Flying, bananas, trample");
            Assert.That(card.ImplementedLines, Is.EqualTo(new[] { "Flying, trample" }));
            Assert.That(card.UnimplementedLines, Is.EqualTo(new[] { "bananas" }));
        }

        [TestCase("")]
        [TestCase("(Just a reminder.)")]
        public void ACardWithoutRulesTextWorks(string text) => Assert.That(Read("Creature — Elf", text).Level, Is.EqualTo(CoverageLevel.Full));

        [Test]
        public void EachPlayerDecidesForThemselves()
        {
            var game = new TestGame(2).Main();
            game.Resolve(0, TestCards.Sorcery("Each player may draw a card."), "G");
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.Choose(ChoiceType.YesOrNo, "Yes", 0);
            game.Choose(ChoiceType.YesOrNo, "No", 1);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { hands[0] + 1, hands[1] }));
        }

        [Test]
        public void ATutorPutsTheCardOnTopAfterShuffling()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Library);
            game.Resolve(0, TestCards.Sorcery("Search your library for a creature card, reveal it, then shuffle and put that card on top."), "G");
            game.Choose(ChoiceType.Card, "Bear", 0);
            Assert.That(game.Player(0).Library[0], Is.SameAs(bear));
        }

        [Test]
        public void OpponentsAreNotCountedTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.Enchantment("At the beginning of your end step, if an opponent controls two or more creatures, you gain 1 life."));
            game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack, Is.Empty);
            game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- The report

        private static DeckList Deck => new DeckList
        {
            Name = "Mixed Deck",
            Commanders = { new CardEntry { Name = "Boss", Quantity = 1 } },
            Mainboard =
            {
                new CardEntry { Name = "Forest", Quantity = 30 },
                new CardEntry { Name = "Half", Quantity = 2 },
                new CardEntry { Name = "Riddle", Quantity = 1 },
                new CardEntry { Name = "Lost Card", Quantity = 1 }
            },
            Excluded = { new ExcludedCard(new CardEntry { Name = "Riddle", Quantity = 4 }, "Sideboard") }
        };

        [Test]
        public void TheReportCountsCopiesOfCommandersAndMainboard()
        {
            var cards = new Dictionary<string, CardDefinition>();
            foreach (var entry in Deck.Commanders.Concat(Deck.Mainboard).Where(e => e.Name != "Lost Card"))
            {
                cards[entry.LookupKey] = entry.Name == "Forest" ? TestGame.Forest
                    : entry.Name == "Boss" ? MockDecks.Creature("Boss", "{G}", "Ogre", 5, 5, "Trample")
                    : entry.Name == "Half" ? MockDecks.Creature("Half", "{G}", "Elf", 1, 1, "Flying\nDance.")
                    : MockDecks.Card("Riddle", "{G}", "Sorcery", "What has it got in its pockets?");
            }
            var report = DeckCoverageReport.Create(Deck, cards);
            Assert.That((report.Total, report.Full, report.Partial, report.Unimplemented), Is.EqualTo((34, 31, 2, 1)));
            Assert.That(report.UnknownCards, Is.EqualTo(new[] { "Lost Card" }));
            Assert.That(report.Summary, Is.EqualTo("31/34 Full, 2 Partial, 1 Unimplemented, 1 without card data"));
            Assert.That(report.ToText().Split('\n'), Is.EqualTo(new[]
            {
                "Mixed Deck: 31/34 Full, 2 Partial, 1 Unimplemented, 1 without card data",
                "Unimplemented: Riddle",
                "    - What has it got in its pockets?",
                "Partial: 2 Half",
                "    - Dance.",
                "No card data: Lost Card"
            }));
        }

        [Test]
        public void ProblemsWithTheKindOfCardAreReportedToo()
        {
            var card = MockDecks.Creature("Flipper", "{G}", "Human", 1, 1);
            var flip = TestCards.TwoFaced("unknown", card, MockDecks.Creature("Flipped", "", "Spirit", 3, 3));
            var coverage = DeckCoverageReport.Create("One card", new[] { flip }).Cards.Single();
            Assert.That(coverage.Level, Is.Not.EqualTo(CoverageLevel.Full));
            Assert.That(coverage.UnimplementedLines.Single(), Does.StartWith("[The second face"));
        }
    }
}

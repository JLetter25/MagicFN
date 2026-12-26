using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Permanents that exile something for as long as they stay, and looking at the top of a library.</summary>
    public sealed class LinkedExileTests
    {
        private static CardDefinition BanishingLight => MockDecks.Card("Banishing Light", "{2}{W}", "Enchantment",
            "When this enchantment enters, exile target nonland permanent an opponent controls until this enchantment leaves the battlefield.");
        private static CardDefinition OblivionRing => MockDecks.Card("Oblivion Ring", "{2}{W}", "Enchantment",
            "When this enchantment enters, exile another target nonland permanent.\nWhen this enchantment leaves the battlefield, return the exiled card to the battlefield under its owner's control.");
        private static CardDefinition Ponder => MockDecks.Card("Ponder", "{U}", "Sorcery",
            "Look at the top three cards of your library, then put them back in any order. You may shuffle.\nDraw a card.");
        private static CardDefinition Disenchant => MockDecks.Card("Disenchant", "{1}{W}", "Instant", "Destroy target artifact or enchantment.");

        private static CardDefinition[] Jailers => new[] { BanishingLight, OblivionRing };

        [Test]
        public void TheseCardsWorkCompletely()
        {
            foreach (var card in Jailers.Append(Ponder))
            {
                Assert.That(DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines, Is.Empty, card.Name);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TheCardComesBackWhenThePermanentLeaves(int index)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            var jailer = game.Resolve(0, Jailers[index], "WWW");
            game.Choose(ChoiceType.Target, "Bear (P1)", 0);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Disenchant, "WW", TestGame.On(jailer));
            Assert.That(game.State.Stack, Has.Count.EqualTo(index), "Only the old wording uses the stack for it.");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [TestCase(0, ZoneType.Battlefield)] // The time is over before it began.
        [TestCase(1, ZoneType.Exile)] // Nothing was exiled yet when it left, so nothing returns.
        public void ThePermanentMayLeaveInResponse(int index, ZoneType zone)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            var jailer = game.Resolve(0, Jailers[index], "WWW");
            game.Choose(ChoiceType.Target, "Bear (P1)", 0);
            game.Resolve(0, Disenchant, "WW", TestGame.On(jailer));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void TheCardIsBackBeforeAnybodyCanDoAnything()
        {
            // 610.3: right after the event, also when that is a state-based action such as lethal damage.
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            var priest = game.Resolve(0, RulesText.Creature(2, 2, "When this creature enters, exile target creature an opponent controls until this creature leaves the battlefield."), "G");
            game.Choose(ChoiceType.Target, "Bear (P1)", 0);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, RulesText.Instant("~ deals 3 damage to target creature."), "G", TestGame.On(priest));
            Assert.That((priest.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void TheCardComesBackWhenThePlayerLeavesTheGame()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            game.Resolve(0, BanishingLight, "WWW");
            game.Choose(ChoiceType.Target, "Bear (P1)", 0);
            game.ResolveStack();
            game.Submit(new Concede(0));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AnExiledTokenDoesNotComeBack()
        {
            var game = new TestGame().Main();
            var token = game.Engine.CreateCard(1, TestGame.Bear, ZoneType.Battlefield, isToken: true);
            game.Put(2, TestGame.Bear);
            var light = game.Resolve(0, BanishingLight, "WWW");
            game.Choose(ChoiceType.Target, "Bear (P1)", 0);
            game.ResolveStack();
            game.Resolve(0, Disenchant, "WW", TestGame.On(light));
            Assert.That(token.HasLeftGame, Is.True);
            Assert.That(game.Player(1).Battlefield, Is.Empty);
        }

        [TestCase("No")]
        [TestCase("Yes")]
        public void PonderArrangesTheTopCards(string shuffle)
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Third", "Second", "First" })
            {
                game.Player(0).MutableZone(ZoneType.Library).Insert(0, game.Put(0, MockDecks.Creature(name, "{G}", "Elf", 1, 1), ZoneType.Library));
                game.Player(0).MutableZone(ZoneType.Library).RemoveAt(game.Player(0).Library.Count - 1);
            }
            var below = game.Player(0).Library[3];
            game.Resolve(0, Ponder, "U");
            game.Choose(ChoiceType.CardOrder, "Third", 0);
            game.Choose(ChoiceType.CardOrder, "First", 0);
            game.Choose(ChoiceType.YesOrNo, shuffle, 0);
            if (shuffle == "Yes") return;
            Assert.That(game.Player(0).Hand.Last().Name, Is.EqualTo("Third"));
            Assert.That(game.Player(0).Library.Take(2).Select(c => c.Name), Is.EqualTo(new[] { "First", "Second" }));
            Assert.That(game.Player(0).Library[2], Is.SameAs(below));
        }
    }
}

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

        // ---------------------------------------------------------------- Hands that are exiled face down

        /// <summary>The names of these cards without the Forests of the library and the first hand.</summary>
        private static string[] Names(System.Collections.Generic.IEnumerable<CardInstance> cards) => cards.Select(c => c.Name).Where(n => n != "Forest").OrderBy(n => n).ToArray();

        /// <summary>Puts a card with this name into the hand of player 0.</summary>
        private static CardInstance Hold(TestGame game, string name) => game.Put(0, MockDecks.Creature(name, "{G}", "Elf", 1, 1), ZoneType.Hand);

        private static CardInstance OnTop(TestGame game, string name) => game.PutOnTop(0, MockDecks.Creature(name, "{G}", "Elf", 1, 1));

        [Test]
        public void MoonringMirrorSwapsTheHandForWhatItHasMirrored()
        {
            // "If you choose to use Moonring Mirror's second ability, you return all the cards you own exiled by both of its abilities, but not any of the
            // cards you just exiled from your hand."
            var game = new TestGame(2).Main();
            game.Put(0, RealCards.Real("Moonring Mirror"));
            var (mirrored, drawn) = (OnTop(game, "Mirrored"), OnTop(game, "Drawn"));
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            game.ResolveStack();
            Assert.That((drawn.Zone, mirrored.Zone, mirrored.IsHidden), Is.EqualTo((ZoneType.Hand, ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            OnTop(game, "Mirrored later");
            OnTop(game, "Drawn for the turn");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Yes");
            Assert.That((Names(game.Player(0).Hand), drawn.Zone, drawn.IsHidden), Is.EqualTo((new[] { "Mirrored" }, ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            // What was exiled from the hand a turn ago comes back together with what was mirrored since.
            game.ResolveStack("Yes");
            Assert.That(Names(game.Player(0).Hand), Is.EqualTo(new[] { "Drawn", "Mirrored later" }));
            Assert.That(mirrored.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void IgnorantBlissGivesTheHandBackAtTheNextEndStep(bool isInEndStep)
        {
            var game = new TestGame(2).Main();
            var card = Hold(game, "Card");
            if (isInEndStep) game.AdvanceTo(TurnStep.EndStep);
            OnTop(game, "Drawn");
            game.Resolve(0, RealCards.Real("Ignorant Bliss"), "RC");
            Assert.That((card.Zone, card.IsHidden, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, true, 0)));
            if (isInEndStep)
            {
                // "If you cast this during the End step, you won't return the cards to your hand or draw a card until the next turn's End step."
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That((card.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 0)));
            }
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(Names(game.Player(0).Hand), Is.EqualTo(new[] { "Card", "Drawn" }));
        }

        [Test]
        public void IgnorantBlissKeepsTheCardsWhenItsAbilityIsCountered()
        {
            // "If the delayed triggered ability is countered (for example, with Voidslime), the cards remain exiled forever."
            var game = new TestGame(2).Main();
            var card = Hold(game, "Card");
            game.Resolve(0, RealCards.Real("Ignorant Bliss"), "RC");
            game.AdvanceTo(TurnStep.EndStep);
            game.Resolve(0, TestCards.Instant("Counter target activated or triggered ability."), "G", GameTarget.Ability(game.State.Stack.Single().Id));
            game.ResolveStack();
            Assert.That((card.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 0)));
        }

        [Test]
        public void DuplicityLosesTheSecondHandWithItsController()
        {
            var game = new TestGame(2).Main();
            var kept = Hold(game, "Kept");
            for (var i = 5; i > 0; i--) OnTop(game, $"Top {i}");
            var duplicity = game.Resolve(0, RealCards.Real("Duplicity"), "UUCCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Exile.Select(c => (c.Name, c.IsHidden)), Is.EquivalentTo(Enumerable.Range(1, 5).Select(i => ($"Top {i}", true))));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack("Kept");
            Assert.That(kept.Zone, Is.EqualTo(ZoneType.Graveyard), "One card is discarded at the end of each turn.");
            var second = Hold(game, "Second");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Yes");
            Assert.That((second.Zone, string.Join(", ", Names(game.Player(0).Hand))), Is.EqualTo((ZoneType.Exile, "Top 1, Top 2, Top 3, Top 4, Top 5")));
            // "Taking control of another player's Duplicity will trigger the ability that causes the cards they exiled to be put into their owner's graveyard."
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Pass();
            game.Resolve(1, TestCards.Instant("Gain control of target enchantment."), "G", TestGame.On(duplicity));
            game.ResolveStack();
            Assert.That((duplicity.ControllerId, second.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        [Test]
        public void KnowledgeVaultGivesItsCardsForTheHand()
        {
            // "You can activate the second ability any time you have priority, including in response to itself. However, you will only be able to sacrifice
            // the Vault as the first such ability resolves."
            var game = new TestGame(2).Main();
            var vault = game.Put(0, RealCards.Real("Knowledge Vault"));
            var held = Hold(game, "Held");
            var stored = OnTop(game, "Stored");
            game.GiveMana(0, "CC");
            game.Use(0, vault, "Exile the top card");
            game.ResolveStack();
            Assert.That((stored.Zone, stored.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            game.Use(0, vault, "Sacrifice");
            game.Use(0, vault, "Sacrifice");
            Assert.That(vault.Zone, Is.EqualTo(ZoneType.Battlefield), "Nothing is sacrificed before the ability resolves.");
            game.ResolveStack();
            Assert.That((vault.Zone, held.Zone, stored.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Hand)));
        }

        [Test]
        public void KnowledgeVaultLosesItsCardsWhenItIsDestroyed()
        {
            var game = new TestGame(2).Main();
            var vault = game.Put(0, RealCards.Real("Knowledge Vault"));
            var held = Hold(game, "Held");
            var stored = OnTop(game, "Stored");
            game.GiveMana(0, "CC");
            game.Use(0, vault, "Exile the top card");
            game.ResolveStack();
            game.Resolve(0, Disenchant, "WW", TestGame.On(vault));
            game.ResolveStack();
            Assert.That((held.Zone, stored.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void KyrenArchiveGivesItsCardsForTheHand()
        {
            var game = new TestGame(2).Main();
            var archive = game.Put(0, RealCards.Real("Kyren Archive"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var stored = OnTop(game, "Stored");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Yes");
            Assert.That((stored.Zone, stored.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var held = game.Player(0).Hand.ToList();
            Assert.That(held, Is.Not.Empty);
            game.GiveMana(0, "CCCCC");
            game.Use(0, archive, "Put all cards");
            Assert.That((held.All(c => c.Zone == ZoneType.Graveyard), archive.Zone), Is.EqualTo((true, ZoneType.Graveyard)), "Both are part of the cost.");
            game.ResolveStack();
            Assert.That(Names(game.Player(0).Hand), Is.EqualTo(new[] { "Stored" }));
        }
    }
}

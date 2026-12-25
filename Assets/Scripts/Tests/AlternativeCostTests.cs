using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Flashback, evoke, and exiling cards from the hand to pay for spells.</summary>
    public sealed class AlternativeCostTests
    {
        private static CardDefinition FaithlessLooting => MockDecks.Card("Faithless Looting", "{R}", "Sorcery",
            "Draw two cards, then discard two cards.\nFlashback {2}{R} (You may cast this card from your graveyard for its flashback cost. Then exile it.)");
        private static CardDefinition DeepAnalysis => MockDecks.Card("Deep Analysis", "{3}{U}", "Sorcery",
            "Target player draws two cards.\nFlashback—{1}{U}, Pay 3 life. (You may cast this card from your graveyard for its flashback cost. Then exile it.)");
        private static CardDefinition DreadReturn => MockDecks.Card("Dread Return", "{2}{B}{B}", "Sorcery",
            "Return target creature card from your graveyard to the battlefield.\nFlashback—Sacrifice three creatures.");
        private static CardDefinition Mulldrifter => MockDecks.Creature("Mulldrifter", "{4}{U}", "Elemental", 2, 2,
            "Flying\nWhen this creature enters, draw two cards.\nEvoke {2}{U} (You may cast this spell for its evoke cost. If you do, it's sacrificed when it enters.)");
        private static CardDefinition Solitude => MockDecks.Creature("Solitude", "{3}{W}{W}", "Elemental Incarnation", 3, 2,
            "Flash\nLifelink\nWhen this creature enters, exile up to one other target creature. That creature's controller gains life equal to its power.\nEvoke—Exile a white card from your hand.");
        private static CardDefinition ForceOfWill => MockDecks.Card("Force of Will", "{3}{U}{U}", "Instant",
            "You may pay 1 life and exile a blue card from your hand rather than pay this spell's mana cost.\nCounter target spell.");
        private static CardDefinition BlueCard => MockDecks.Card("Blue Card", "{U}", "Sorcery", "Draw a card.");

        [Test]
        public void TheseCardsWorkCompletely()
        {
            foreach (var card in new[] { FaithlessLooting, DeepAnalysis, DreadReturn, Mulldrifter, Solitude, ForceOfWill })
            {
                Assert.That(DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines, Is.Empty, card.Name);
            }
        }

        [TestCase("Sorcery", "Flashback—Sing three blue songs.")]
        [TestCase("Creature — Elf", "Flashback {R}")]
        [TestCase("Creature — Elf", "Evoke—Sing a song.")]
        public void OtherCostsAreReported(string typeLine, string text)
        {
            var card = MockDecks.Card("Test Card", "{G}", typeLine, text, 2, 2);
            Assert.That(DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines, Is.EqualTo(new[] { text }));
        }

        // ---------------------------------------------------------------- Flashback

        [Test]
        public void FlashbackCanAskForRevealedCards()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, MockDecks.Card("Song", "{G}", "Sorcery", "You gain 3 life.\nFlashback—Reveal three blue cards from your hand."), ZoneType.Graveyard);
            var blue = MockDecks.Creature("Drake", "{U}", "Drake", 1, 1);
            for (var i = 0; i < 2; i++) game.Put(0, blue, ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.False);
            game.Put(0, blue, ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == spell.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Drake"), Is.EqualTo(3));
        }

        private static void DiscardTwo(TestGame game)
        {
            game.Choose(0);
            game.Choose(0);
        }

        [Test]
        public void FlashbackWorksOnceFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var looting = game.Resolve(0, FaithlessLooting, "R");
            DiscardTwo(game);
            Assert.That(looting.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand));

            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, looting.InstanceId), "mana");
            game.GiveMana(0, "RR");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == looting.InstanceId);
            Assert.That(cast.Describe(game.State), Is.EqualTo("Cast Faithless Looting {2}{R} (Flashback)"));
            game.Submit(cast);
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
            game.PassAround();
            DiscardTwo(game);
            Assert.That(looting.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(4));
        }

        [Test]
        public void FlashbackIsNotOfferedFromTheHand()
        {
            var game = new TestGame().Main();
            var looting = game.Put(0, FaithlessLooting, ZoneType.Hand);
            game.GiveMana(0, "RRR");
            game.AssertRejected(new CastSpell(0, looting.InstanceId, option: "Flashback"), "cannot be cast");
            game.Submit(new CastSpell(0, looting.InstanceId));
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
        }

        [Test]
        public void OnlyTheOwnerAndOnlyFlashbackCardsCanBeCastFromAGraveyard()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, FaithlessLooting, ZoneType.Graveyard);
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Graveyard);
            game.GiveMana(0, "RRR");
            game.AssertRejected(new CastSpell(0, theirs.InstanceId), "You can only cast");
            game.AssertRejected(new CastSpell(0, bolt.InstanceId), "You can only cast");
        }

        [Test]
        public void ACounteredFlashbackSpellIsExiledToo()
        {
            var game = new TestGame().Main();
            var looting = game.Put(0, FaithlessLooting, ZoneType.Graveyard);
            game.GiveMana(0, "RRR");
            game.Submit(new CastSpell(0, looting.InstanceId));
            game.Pass();
            game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(looting));
            Assert.That(looting.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void FlashbackCanCostLife()
        {
            var game = new TestGame().Main();
            var analysis = game.Put(0, DeepAnalysis, ZoneType.Graveyard);
            var hand = game.Player(2).Hand.Count;
            game.GiveMana(0, "UU");
            game.Submit(new CastSpell(0, analysis.InstanceId, targets: new[] { GameTarget.Player(2) }));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(2).Hand.Count), Is.EqualTo((37, hand + 2)));
        }

        [Test]
        public void FlashbackCanCostCreatures()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, DreadReturn, ZoneType.Graveyard);
            var giant = game.Put(0, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5), ZoneType.Graveyard);
            game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear);
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "sacrifice");
            game.Put(0, TestGame.Bear);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(giant) }));
            for (var i = 0; i < 3; i++) game.Choose(ChoiceType.Card, "Sacrifice Bear", 0);
            game.PassAround();
            Assert.That(game.Player(0).Battlefield, Is.EqualTo(new[] { giant }));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Evoke

        [TestCase("Evoke", "UUU", ZoneType.Graveyard)]
        [TestCase(CastSpell.Normally, "UUUUU", ZoneType.Battlefield)]
        public void EvokeSacrificesTheCreatureButKeepsTheCards(string option, string mana, ZoneType zone)
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var drifter = game.Put(0, Mulldrifter, ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, drifter.InstanceId, option: option));
            game.PassAround();
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.TriggerOrder, "evoke", 0);
            game.ResolveStack();
            Assert.That(drifter.Zone, Is.EqualTo(zone));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 2));
        }

        [Test]
        public void ThePlayerIsAskedWhetherToEvoke()
        {
            var game = new TestGame().Main();
            game.Cast(0, Mulldrifter, "UUUUU");
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CastingOption));
            Assert.That(game.Options, Has.Some.EqualTo("Evoke {2}{U}"));
        }

        [Test]
        public void EvokeCanCostACardFromTheHand()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var solitude = game.Put(0, Solitude, ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, solitude.InstanceId), "mana");
            game.AssertRejected(new CastSpell(0, solitude.InstanceId, option: "Evoke"), "exile");
            var white = game.Put(0, TestCards.RaiseTheAlarm, ZoneType.Hand);
            game.Submit(new CastSpell(0, solitude.InstanceId));
            // It is the only white card, but it can still be taken back.
            game.Choose(ChoiceType.Card, "Exile Raise the Alarm", 0);
            Assert.That(white.Zone, Is.EqualTo(ZoneType.Exile));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Zone, solitude.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
            Assert.That(game.Player(1).Life, Is.EqualTo(42));
        }

        [Test]
        public void ForceOfWillIsFreeWithAnotherBlueCard()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            var force = game.Put(1, ForceOfWill, ZoneType.Hand);
            var other = game.Put(1, BlueCard, ZoneType.Hand);
            game.Submit(new CastSpell(1, force.InstanceId, targets: new[] { TestGame.On(bear) }));
            game.Choose(ChoiceType.Card, "Exile Blue Card", 1);
            game.PassAround();
            Assert.That((bear.Zone, other.Zone, force.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Graveyard)));
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }
    }
}

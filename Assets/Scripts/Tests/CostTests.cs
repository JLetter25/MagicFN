using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class CostTests
    {
        private static CardDefinition Blaze => MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target.");

        private static string TryCast(TestGame game, CardInstance card, string option = null, int player = 0) =>
            ActionRules.GetError(game.State, new CastSpell(player, card.InstanceId, option: option));

        [Test]
        public void XIsChosenUpToWhatThePoolCanPay()
        {
            var game = new TestGame().Main();
            var blaze = game.Cast(0, Blaze, "RGGG");
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.X));
            Assert.That(game.Options, Is.EqualTo(new[] { "X = 0", "X = 1", "X = 2", "X = 3", "Cancel" }));
            Assert.That(blaze.Zone, Is.EqualTo(ZoneType.Hand), "Nothing happens until all choices are made.");
            game.Choose(ChoiceType.X, "X = 2");
            game.Choose(ChoiceType.Target, "P3");
            Assert.That(blaze.Zone, Is.EqualTo(ZoneType.Stack));
            Assert.That(game.State.Stack.Single().X, Is.EqualTo(2));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            game.PassAround();
            Assert.That(game.Player(3).Life, Is.EqualTo(38));
        }

        [Test]
        public void XAndTheTargetCanComeAlongWithTheAction()
        {
            var game = new TestGame().Main();
            var blaze = game.Put(0, Blaze, ZoneType.Hand);
            game.GiveMana(0, "RGG");
            var targets = new[] { GameTarget.Player(1) };
            game.AssertRejected(new CastSpell(0, blaze.InstanceId, targets: targets, x: 3), "X cannot");
            game.AssertRejected(new CastSpell(0, blaze.InstanceId, targets: targets, x: -1), "X cannot");
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: targets, x: 2));
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void CancellingASpellChangesNothing()
        {
            var game = new TestGame().Main();
            var blaze = game.Cast(0, Blaze, "RGG");
            game.Choose(ChoiceType.X, "X = 1");
            game.Choose(ChoiceType.Target, "Cancel");
            Assert.That(blaze.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));
        }

        [Test]
        public void PhyrexianManaCostsAColorOrTwoLife()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Cast(0, TestCards.Dismember, "G", TestGame.On(giant));
            game.PassAround();
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Life, Is.EqualTo(36), "Only one way was possible, so nobody was asked.");

            var second = game.Put(1, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Cast(0, TestCards.Dismember, "GBB", TestGame.On(second));
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.PhyrexianPayment));
            Assert.That(game.State.PendingChoice.Options.Where(o => !o.IsCancel).Select(o => o.Value), Is.EqualTo(new[] { 0, 1, 2 }));
            game.Choose(ChoiceType.PhyrexianPayment, "Pay 4 life");
            Assert.That(game.Player(0).Life, Is.EqualTo(32));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
        }

        [TestCase(3, true)] // 1 symbol with life.
        [TestCase(2, false)] // Paying 2 life would be allowed, but the second symbol needs 2 more.
        public void PhyrexianManaNeedsEnoughLife(int life, bool isPossible)
        {
            var game = new TestGame().Main();
            game.Player(0).Life = life;
            game.Put(1, TestGame.Bear);
            var dismember = game.Put(0, TestCards.Dismember, ZoneType.Hand);
            game.GiveMana(0, life == 3 ? "GB" : "G");
            Assert.That(TryCast(game, dismember) == null, Is.EqualTo(isPossible));
        }

        [Test]
        public void SnowManaComesFromSnowPermanents()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, MockDecks.Card("Icy Thing", "{S}{G}", "Artifact"), ZoneType.Hand);
            var forest = game.Put(0, TestGame.Forest);
            var other = game.Put(0, TestGame.Forest);
            var snow = game.Put(0, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", "({T}: Add {G}.)"));
            game.Submit(new TapForMana(0, forest.InstanceId));
            game.Submit(new TapForMana(0, other.InstanceId));
            Assert.That(TryCast(game, spell), Does.Contain("mana"));
            game.Submit(new TapForMana(0, snow.InstanceId));
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void ReductionsOnlyLowerTheGenericPart()
        {
            var game = new TestGame().Main();
            var big = game.Put(0, MockDecks.Creature("Big", "{2}{G}{G}", "Beast", 4, 4), ZoneType.Hand);
            var small = game.Put(0, MockDecks.Creature("Small", "{G}{G}", "Beast", 2, 2), ZoneType.Hand);
            game.GiveMana(0, "G");
            for (var i = 0; i < 3; i++) game.Put(0, TestCards.Enchantment("Creature spells you cast cost {1} less to cast."));
            Assert.That(TryCast(game, big), Does.Contain("mana"));
            game.GiveMana(0, "G");
            Assert.That(TryCast(game, big), Is.Null, "{2}{G}{G} minus {3} is {G}{G}.");
            Assert.That(TryCast(game, small), Is.Null);
        }

        [Test]
        public void ColoredReductionsAndIncreasesAreCountedTogether()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, MockDecks.Creature("Beast", "{1}{G}{G}", "Beast", 4, 4), ZoneType.Hand);
            var ritual = game.Put(0, TestCards.Sorcery("You gain 1 life."), ZoneType.Hand);
            game.Put(0, TestCards.Enchantment("Creature spells you cast cost {G} less to cast."));
            game.Put(1, TestCards.Enchantment("Noncreature spells cost {1} more to cast."));
            game.GiveMana(0, "G");
            Assert.That(TryCast(game, beast), Does.Contain("mana"));
            Assert.That(TryCast(game, ritual), Does.Contain("mana"));
            game.GiveMana(0, "R");
            Assert.That(TryCast(game, beast), Is.Null);
            Assert.That(TryCast(game, ritual), Is.Null);
        }

        [Test]
        public void BlasphemousActGetsCheaperWithEachCreature()
        {
            var game = new TestGame().Main();
            var act = game.Put(0, TestCards.BlasphemousAct, ZoneType.Hand);
            for (var i = 0; i < 10; i++) game.Put(i % 4, TestGame.Bear);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, act.InstanceId));
            game.PassAround();
            Assert.That(game.State.Battlefield, Is.Empty);
        }

        [Test]
        public void CommanderColorsDecideWhatCommandTowerMakes()
        {
            var game = new TestGame().Main();
            var tower = game.Put(0, TestCards.CommandTower);
            var signet = game.Put(0, TestCards.ArcaneSignet);
            Assert.That(game.CountActions<TapForMana>(0), Is.Zero, "Without a commander there are no colors.");

            game.Player(0).CommanderColorIdentity = new[] { "W", "B" };
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().ToList();
            Assert.That(actions, Has.Count.EqualTo(4));
            foreach (var card in new[] { tower, signet }) game.Submit(actions.Last(a => a.CardId == card.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Is.EqualTo("{B}{B}"));
        }

        [Test]
        public void FellwarStoneLooksAtTheLandsOfOpponents()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, TestCards.FellwarStone);
            game.Put(0, MockDecks.BasicLand('W'));
            Assert.That(game.CountActions<TapForMana>(0), Is.EqualTo(1), "Only the own Plains.");
            game.Put(2, MockDecks.BasicLand('U'));
            game.Put(3, MockDecks.BasicLand('R'));
            var colors = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == stone.InstanceId)
                .Select(a => stone.Effective.ManaOptions[a.OptionIndex].Produces.Single());
            Assert.That(colors, Is.EquivalentTo(new[] { ManaType.U, ManaType.R }));
        }

        [Test]
        public void RestrictedManaOnlyPaysForWhatItAllows()
        {
            var game = new TestGame().Main();
            var grove = game.Put(0, MockDecks.Card("Grove", "", "Land", "{T}: Add {G}. Spend this mana only to cast creature spells."));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var stone = game.Put(0, TestCards.MindStone, ZoneType.Hand);
            game.Submit(new TapForMana(0, grove.InstanceId));
            game.GiveMana(0, "G");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(TryCast(game, stone), Does.Contain("mana"));
            game.Submit(new CastSpell(0, bear.InstanceId));
        }

        [Test]
        public void AdditionalCostsArePaidWhenTheSpellIsCast()
        {
            var game = new TestGame().Main();
            var reap = game.Put(0, TestCards.Sorcery("As an additional cost to cast this spell, sacrifice a creature.\nDraw two cards."), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(TryCast(game, reap), Is.Not.Null, "There is no creature yet.");
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, reap.InstanceId));
            game.Choose(ChoiceType.Card, "Sacrifice Bear");
            Assert.That(bears.Count(b => b.Zone == ZoneType.Graveyard), Is.EqualTo(1));
            Assert.That(reap.Zone, Is.EqualTo(ZoneType.Stack));
            game.PassAround();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand - 1 + 2));
        }

        [Test]
        public void DiscardingCanBeACost()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            var voice = game.Put(0, TestCards.Sorcery("As an additional cost to cast this spell, discard a card.\nDraw two cards."), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That(TryCast(game, voice), Is.Not.Null, "The spell cannot be discarded to pay for itself.");
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Submit(new CastSpell(0, voice.InstanceId));
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Card, "Discard Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(2));
        }

        [TestCase("Kicker", 1)]
        [TestCase(CastSpell.Normally, 0)]
        public void KickerIsOptionalAndRemembered(string option, int lifeGained)
        {
            var game = new TestGame().Main();
            var card = MockDecks.Creature("Kicked Bear", "{G}", "Bear", 2, 2, "Kicker {2}\nWhen this creature enters, if it was kicked, you gain 1 life.");
            var bear = game.Put(0, card, ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, bear.InstanceId, option: option));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + lifeGained));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(option == "Kicker" ? 0 : 2));
        }

        [Test]
        public void ThePlayerIsAskedHowToCastWhenThereAreSeveralWays()
        {
            var game = new TestGame().Main();
            game.Put(1, TestGame.Bear);
            game.Cast(0, TestCards.CyclonicRift, "UUUUUUU");
            game.Choose(ChoiceType.CastingOption, "Overload");
            Assert.That(game.State.Stack.Single().CastingOption, Is.EqualTo("Overload"));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void AlternativeCostsCanBeFree()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, TestCards.Instant("If you control a commander, you may cast this spell without paying its mana cost.\nYou gain 3 life.", "{3}{G}"), ZoneType.Hand);
            Assert.That(TryCast(game, spell), Does.Contain("mana"));
            game.Put(0, TestGame.Bear, isCommander: true);
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }
    }
}

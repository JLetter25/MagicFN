using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Parts of a spell that only count when an additional cost was paid: their targets (601.2c, 702.33g) and the source of their damage.
    public sealed class KickedSpellTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget On(CardInstance card) => GameTarget.Card(card.InstanceId);
        private static GameTarget At(int playerId) => GameTarget.Player(playerId);

        private static TestGame Start(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static void Cast(TestGame game, string name, string mana, bool isKicked, params GameTarget[] targets)
        {
            var spell = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: targets, option: isKicked ? "Kicker" : CastSpell.Normally));
        }

        // ---------------------------------------------------------------- Targets

        [Test]
        public void TheSecondTargetIsOnlyChosenWhenItWasKicked()
        {
            var game = Start();
            var (bear, other) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            Cast(game, "Jilt", "CU", false, On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));

            var third = game.Put(1, TestGame.Bear);
            Cast(game, "Jilt", "CCRU", true, On(other), On(third));
            game.ResolveStack();
            Assert.That((other.Zone, third.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [Test]
        public void NobodyIsAskedForATargetThatWasNotPaidFor()
        {
            var game = Start();
            var (bear, other, jilt) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(0, Real("Jilt"), ZoneType.Hand));
            game.GiveMana(0, "CCRU");
            game.Submit(new CastSpell(0, jilt.InstanceId, option: CastSpell.Normally));
            game.Choose(ChoiceType.Target, "Bear");
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((ChoiceRequest)null, 1)));
            game.ResolveStack();
            Assert.That((bear.Zone, other.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        [Test]
        public void TheTargetOfTheKickedPartIsNoTargetWithoutIt()
        {
            var game = Start();
            var (bear, other, jilt) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(0, Real("Jilt"), ZoneType.Hand));
            game.GiveMana(0, "CCRU");
            game.AssertRejected(new CastSpell(0, jilt.InstanceId, targets: new[] { On(bear), On(other) }, option: CastSpell.Normally), "only chosen when the cost for it is paid");
            game.AssertRejected(new CastSpell(0, jilt.InstanceId, targets: new[] { On(bear) }, option: "Kicker"), "It needs 2 targets");
        }

        [Test]
        public void ItCannotBeKickedWithoutASecondTarget()
        {
            var game = Start();
            var (bear, jilt) = (game.Put(1, TestGame.Bear), game.Put(0, Real("Jilt"), ZoneType.Hand));
            game.GiveMana(0, "CCRU");
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == jilt.InstanceId).Select(a => a.Option).Distinct().ToList();
            Assert.That(ways.Any(o => o == "Kicker"), Is.False, string.Join(", ", ways));
            Assert.That(ways, Is.Not.Empty);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(false, 3, 0)]
        [TestCase(true, 3, 2)]
        public void ProbeTargetsAPlayerOnlyWithItsKicker(bool isKicked, int drawn, int discarded)
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Bear, ZoneType.Hand);
            Cast(game, "Probe", "CCCCUB", isKicked, isKicked ? new[] { At(1) } : new GameTarget[0]);
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Graveyard.Count), Is.EqualTo((drawn - 2, discarded)));
        }

        [Test]
        public void TwoCardsAreOnlyNeededWhenBothComeBack()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            Cast(game, "Urborg Repossession", "CB", false, On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 42)));
        }

        // ---------------------------------------------------------------- The source of the damage

        [Test]
        public void TheSpellDealsTheDamageAndNotItsFirstTarget()
        {
            var game = Start();
            // A creature with deathtouch and lifelink goes back to its hand. The damage is that of Jilt, which is red and blue and has neither.
            var viper = game.Put(1, MockDecks.Creature("Viper", "{B}", "Snake", 1, 1, "Deathtouch, lifelink"));
            var giant = game.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4));
            Cast(game, "Jilt", "CCRU", true, On(viper), On(giant));
            game.ResolveStack();
            Assert.That((giant.Zone, giant.DamageMarked, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 2, 40)));
        }

        [Test]
        public void CinderclasmItselfDamagesEachCreature()
        {
            var game = Start();
            var viper = game.Put(1, MockDecks.Creature("Viper", "{B}", "Snake", 1, 1, "Deathtouch, lifelink"));
            var giant = game.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4));
            Cast(game, "Cinderclasm", "CRR", true);
            game.ResolveStack();
            Assert.That((viper.Zone, giant.Zone, giant.DamageMarked, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 2, 40)));
        }

        [Test]
        public void ProtectionFromTheColorOfTheSpellStopsItsDamage()
        {
            var game = Start();
            var rock = game.Put(1, MockDecks.Card("Rock", "{4}", "Artifact"));
            var knight = game.Put(1, MockDecks.Creature("Knight", "{2}", "Knight", 2, 2, "Protection from green"));
            Cast(game, "Orim's Thunder", "CCWR", true, On(rock), On(knight));
            game.ResolveStack();
            Assert.That((rock.Zone, knight.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }
    }
}

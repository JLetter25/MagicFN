using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Copies of spells and abilities on the stack (rule 707.10), and storm and cascade.</summary>
    public sealed class SpellCopyTests
    {
        [Test]
        public void ReverberateCopiesWithANewTarget()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Cast(0, Real("Reverberate"), "RR", On(bolt));
            game.PassAround();
            game.Say("P2");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 37)), "The copy resolves first.");
            game.PassAround();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(2), "The copy is not a card.");
        }

        [Test]
        public void TheCopyMayKeepItsTarget()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Cast(0, Real("Reverberate"), "RR", On(bolt));
            game.PassAround();
            game.Say("Keep P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
        }

        [Test]
        public void WhoeverCopiesASpellControlsTheCopy()
        {
            var game = new TestGame().Main();
            var whisper = game.Cast(0, TestCards.NightsWhisper, "BB");
            game.Pass();
            var hand = game.Player(1).Hand.Count;
            game.Cast(1, Real("Reverberate"), "RR", On(whisper));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count), Is.EqualTo((38, hand + 2)));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void NarsetsReversalReturnsTheOriginal()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Pass();
            game.Cast(1, Real("Narset's Reversal"), "UU", On(bolt));
            game.PassAround();
            game.Say("P0");
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 40)));
        }

        [Test]
        public void StormCountsTheSpellsBeforeIt()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.NightsWhisper, "BB");
            game.Resolve(0, TestCards.NightsWhisper, "BB");
            game.Cast(0, Real("Grapeshot"), "RC", GameTarget.Player(1));
            game.ResolveStack("P2", "Keep P1");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((38, 39)));
            Assert.That(game.Player(0).Graveyard, Has.Count.EqualTo(3));
        }

        [Test]
        public void CascadeCastsACheaperCardAndBottomsTheRest()
        {
            var game = new TestGame().Main();
            var library = game.Player(0).Library.Count;
            var bear = game.PutOnTop(0, Bear);
            game.PutOnTop(0, Forest);
            var apex = MockDecks.Card("Cascade Bear", "{3}{G}", "Creature — Bear", "Cascade", 3, 3);
            var cast = game.Cast(0, apex, "GGGG");
            game.PassAround();
            Assert.That(game.Options[0], Does.Contain("Bear"));
            game.Choose(0);
            Assert.That(cast.Zone, Is.EqualTo(ZoneType.Stack), "The spell with cascade waits below.");
            game.ResolveStack();
            Assert.That((bear.Zone, cast.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
            Assert.That(game.Player(0).Exile, Is.Empty);
            Assert.That(game.Player(0).Library, Has.Count.EqualTo(library + 1), "The land went to the bottom.");
        }

        [Test]
        public void AnAbilityOfASourceThatIsGoneCanBeCopied()
        {
            var game = new TestGame().Main();
            var camera = game.Put(0, Real("Peter Parker's Camera"));
            camera.AddCounters("film", 1);
            var food = game.Put(0, MockDecks.Card("Snack", "{1}", "Artifact", "{T}, Sacrifice this artifact: You gain 3 life."));
            game.Use(0, food, "gain 3 life");
            Assert.That(food.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.GiveMana(0, "CC");
            game.Use(0, camera, "Copy target");
            game.Say("gain 3 life");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void StrionicResonatorCopiesATrigger()
        {
            var game = new TestGame().Main();
            var resonator = game.Put(0, Real("Strionic Resonator"));
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, MockDecks.Creature("Scholar", "{G}", "Human", 1, 1, "When this creature enters, draw a card."), "G");
            game.PassAround();
            game.GiveMana(0, "CC");
            game.Use(0, resonator, "Copy target");
            if (game.State.PendingChoice != null) game.Say("draw a card");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 2));
        }

        [Test]
        public void DeflectingSwatChangesTheTarget()
        {
            var game = new TestGame().Main();
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Pass();
            game.Cast(1, Real("Deflecting Swat"), "RCC", On(bolt));
            game.PassAround();
            game.Say("P0");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 40)));
        }
    }
}

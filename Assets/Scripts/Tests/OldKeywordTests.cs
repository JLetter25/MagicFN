using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Old keywords that ten cards or fewer have, with those cards: recover, ripple, epic, haunt, aura swap, fortify, fateseal and beam me up.</summary>
    public sealed partial class OldKeywordTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Ogre => MockDecks.Creature("Ogre", "{2}{R}", "Ogre", 3, 3);

        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static CardInstance InGraveyard(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Graveyard);
        private static int PlaceInLibrary(TestGame game, CardInstance card) => game.Player(card.OwnerId).Library.ToList().IndexOf(card);
        private static string Names(IEnumerable<CardInstance> cards) => string.Join(", ", cards.Select(c => c.Name));

        /// <summary>Destroys all of these at the same time.</summary>
        private static void Destroy(TestGame game, params CardInstance[] cards)
        {
            ((IGameEffects)game.Engine).Destroy(cards.Select(c => c.InstanceId).ToList());
            game.Notice();
        }

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        /// <summary>A game in which nobody has a hand.</summary>
        private static TestGame EmptyHands(int players = 4)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        // ---------------------------------------------------------------- Recover (702.59)

        [Test]
        public void RecoverReturnsTheCardOrExilesIt()
        {
            var game = EmptyHands();
            var (icefall, rot) = (InGraveyard(game, Real("Icefall")), (CardInstance)null);
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear) };
            Destroy(game, bears[2]);
            Assert.That(game.State.Stack, Is.Empty, "It went to somebody else's graveyard.");

            game.GiveMana(0, "RR");
            Destroy(game, bears[0]);
            game.ResolveStack("Pay");
            Assert.That((icefall.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 0)));

            rot = InGraveyard(game, Real("Krovikan Rot"));
            game.GiveMana(0, "BBB");
            Destroy(game, bears[1]);
            game.ResolveStack("Don't pay");
            Assert.That((rot.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 3)));
        }

        [Test]
        public void RecoverWithoutTheManaExilesTheCard()
        {
            var game = EmptyHands();
            var icefall = InGraveyard(game, Real("Icefall"));
            Destroy(game, game.Put(0, Bear));
            game.ResolveStack();
            Assert.That((icefall.Zone, game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, (PendingChoice)null)), "Nobody is asked about what cannot be paid.");
        }

        [Test]
        public void RecoverCountsTokensAndWhatOthersControlled()
        {
            var game = EmptyHands();
            var harvest = InGraveyard(game, Real("Grim Harvest"));
            game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
            game.GiveMana(0, "BBB");
            Destroy(game, game.Named(0, "Soldier").Single());
            game.ResolveStack("Pay");
            Assert.That(harvest.Zone, Is.EqualTo(ZoneType.Hand), "A token is put into the graveyard, too, before it is gone.");

            game.Engine.MoveCard(harvest, ZoneType.Graveyard);
            var bear = game.Put(0, Bear);
            bear.ControllerId = 1;
            game.GiveMana(0, "BBB");
            Destroy(game, bear);
            game.ResolveStack("Pay");
            Assert.That(harvest.Zone, Is.EqualTo(ZoneType.Hand), "It is put into its owner's graveyard, whoever controlled it.");
        }

        [Test]
        public void ARecoveredCardIsNotExiledByTheNextOne()
        {
            var game = EmptyHands();
            var icefall = InGraveyard(game, Real("Icefall"));
            game.GiveMana(0, "RR");
            Destroy(game, game.Put(0, Bear), game.Put(0, Ogre));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "Once for each creature.");
            game.ResolveStack("Pay");
            Assert.That((icefall.Zone, game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((ZoneType.Hand, 0, (PendingChoice)null)), "The card in the hand is another object (400.7).");
        }

        [Test]
        public void GarzasAssassinCostsHalfOfTheLife()
        {
            var game = EmptyHands();
            var assassin = game.Put(0, Real("Garza's Assassin"));
            var (bear, ogre) = (game.Put(0, Bear), game.Put(0, Ogre));
            Destroy(game, assassin, bear);
            Assert.That(game.State.Stack, Is.Empty, "It was not in the graveyard yet when the other creature died (603.10a).");
            game.Player(0).Life = 39;
            Destroy(game, ogre);
            game.ResolveStack("Pay");
            Assert.That((assassin.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Hand, 19)), "Half of 39 is 20, rounded up.");
        }

        // ---------------------------------------------------------------- Ripple (702.60)

        /// <summary>Puts these on top of the library of player 0. The first one is on top.</summary>
        private static CardInstance[] Stack(TestGame game, params CardDefinition[] cards)
        {
            var found = cards.Reverse().Select(c => game.PutOnTop(0, c)).ToArray();
            return found.Reverse().ToArray();
        }

        [Test]
        public void RippleCastsTheOthersWithTheSameName()
        {
            var game = EmptyHands();
            var cards = Stack(game, Real("Surging Sentinels"), Forest, Real("Surging Sentinels"), Bear, Real("Surging Sentinels"), Ogre);
            game.Cast(0, Real("Surging Sentinels"), "WWW");
            game.ResolveStack("Reveal them", "Surging Sentinels", "Surging Sentinels");
            // Each of the two has ripple of its own (702.60a), and looks at what is on top by then.
            Assert.That(game.State.Stack.Count, Is.GreaterThan(1));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Say(game.Options.Any(o => o.Contains("Reveal them")) ? "Reveal them" : game.Options.Any(o => o.Contains("Surging")) ? "Surging" : game.Options[0]);
            }
            Assert.That(game.Named(0, "Surging Sentinels").Count, Is.EqualTo(4));
            Assert.That(cards.Where(c => c.Name != "Surging Sentinels").All(c => c.Zone == ZoneType.Library && PlaceInLibrary(game, c) > 10), Is.True, "All others are on the bottom.");
        }

        [Test]
        public void RippleIsAChoice()
        {
            var game = EmptyHands();
            var cards = Stack(game, Real("Surging Sentinels"), Forest, Bear, Ogre);
            game.Cast(0, Real("Surging Sentinels"), "WWW");
            game.ResolveStack("Don't reveal them");
            Assert.That((game.Named(0, "Surging Sentinels").Count, Names(game.Player(0).Library.Take(4))), Is.EqualTo((1, "Surging Sentinels, Forest, Bear, Ogre")));
            game.Cast(0, Real("Surging Sentinels"), "WWW");
            game.ResolveStack("Reveal them");
            Assert.That(game.Options.Count, Is.EqualTo(2), "Only the one with the same name, or none.");
            game.Say("Cast nothing");
            // They go to the bottom in any order, and the first answer keeps this one highest.
            game.Say("Surging Sentinels");
            Finish(game);
            Assert.That((game.Named(0, "Surging Sentinels").Count, PlaceInLibrary(game, cards[0])), Is.EqualTo((2, game.Player(0).Library.Count - 4)));
        }

        [Test]
        public void RippleKnowsTheNameOfACounteredSpell()
        {
            var game = EmptyHands();
            Stack(game, Forest, Real("Surging Flame"));
            var flame = game.Cast(0, Real("Surging Flame"), "RR", GameTarget.Player(1));
            game.Pass();
            game.Cast(1, Counterspell, "UU", GameTarget.Card(flame.InstanceId));
            while (flame.Zone == ZoneType.Stack) game.Pass();
            game.ResolveStack("Reveal them", "Surging Flame", game.Player(2).Name);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Say("Don't"); else game.Pass();
            }
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 38)));
        }

        [Test]
        public void RippleFindsAurasAndLooksAtASmallLibrary()
        {
            var game = EmptyHands();
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            Stack(game, Forest, Real("Surging Might"));
            var (bear, ogre) = (game.Put(0, Bear), game.Put(0, Ogre));
            game.Cast(0, Real("Surging Might"), "GGG", On(bear));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.ResolveStack("Reveal them", "Surging Might", "Ogre", "Reveal them");
            game.ResolveStack();
            Assert.That((bear.Power, ogre.Power, Names(game.Player(0).Library)), Is.EqualTo((4, 5, "Forest")));
        }

        [Test]
        public void ThrummingStoneAddsAnotherRipple()
        {
            // "If you cast a spell that already has ripple (such as Surging Flame, which has ripple 4) while Thrumming Stone is on the battlefield, both ripple abilities will trigger separately."
            var game = EmptyHands();
            game.Put(0, Real("Thrumming Stone"));
            game.Cast(0, Real("Surging Flame"), "RR", GameTarget.Player(1));
            Assert.That(game.State.PendingChoice != null || game.State.Stack.Count == 3, Is.True);
            while (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3), "The spell and two abilities.");
        }

        [Test]
        public void RippleCastsEitherHalfOfASplitCard()
        {
            // "If you cast half of a split card (for example, Hit) and reveal another one of those split cards when the ripple ability resolves (for example, Hit // Run), you may cast either half ..."
            var game = EmptyHands();
            game.Put(0, Real("Thrumming Stone"));
            Stack(game, RealTwoFacedCards.Real("Wear"));
            var (fire, rock) = (InHand(game, RealTwoFacedCards.Real("Wear")), game.Put(1, MockDecks.Card("Rock", "{2}", "Artifact", "")));
            game.Put(1, MockDecks.Card("Oath", "{W}", "Enchantment", ""));
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, fire.InstanceId, targets: new[] { On(rock) }));
            while (game.State.PendingChoice != null && !game.Options.Any(o => o.Contains("Reveal them"))) game.Choose(0);
            game.ResolveStack("Reveal them");
            var options = string.Join(" | ", game.Options);
            Assert.That(options, Does.Contain("Wear").And.Contain("Tear"));
        }

        // ---------------------------------------------------------------- Epic (702.50)

        [Test]
        public void EpicCopiesTheSpellAtEachOfYourUpkeeps()
        {
            var game = EmptyHands(2);
            InHand(game, Forest);
            var swarm = game.Resolve(0, Real("Endless Swarm"), "GGGGGGGG");
            Assert.That((game.Named(0, "Snake").Count, swarm.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
            var bolt = InHand(game, LightningBolt);
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }), "can't cast");

            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.Stack, Is.Empty, "Only at your own upkeeps.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Named(0, "Snake").Count, Is.EqualTo(1 + 2), "The copy counts the hand as it is now.");

            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The copies have no epic of their own.");
        }

        [Test]
        public void EpicStopsOnlySpellsAndNotTheirCopies()
        {
            // 702.50b: "effects (such as the epic ability itself) can still put copies of spells onto the stack."
            var game = EmptyHands(2);
            game.Resolve(0, Real("Endless Swarm"), "GGGGGGGG");
            var land = InHand(game, Forest);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield), "Lands are not cast.");
            // The opponent is not touched by it.
            game.Pass();
            game.Cast(1, LightningBolt, "R", GameTarget.Player(0));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void ACounteredEpicSpellDoesNothing()
        {
            var game = EmptyHands(2);
            var ideal = game.Cast(0, Real("Enduring Ideal"), "WWWWWWW");
            game.Pass();
            game.Cast(1, Counterspell, "UU", GameTarget.Card(ideal.InstanceId));
            game.ResolveStack();
            var bolt = InHand(game, LightningBolt);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((game.Player(1).Life, game.State.Stack.Count), Is.EqualTo((37, 0)));
        }

        [Test]
        public void EnduringIdealSearchesAgainEachTime()
        {
            var game = EmptyHands(2);
            Stack(game, Enchantment("Creatures you control get +1/+1."), Bear, MockDecks.Card("Second", "{G}", "Enchantment", "You have hexproof."));
            game.Cast(0, Real("Enduring Ideal"), "WWWWWWW");
            game.ResolveStack("Second");
            Assert.That(game.Named(0, "Second").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.Face.HasType("Enchantment")), Is.EqualTo(2));
        }

        [Test]
        public void TheCopiesOfUndyingFlamesMayHaveOtherTargets()
        {
            var game = EmptyHands();
            Stack(game, Forest, Forest, Ogre, Forest, Bear);
            game.Resolve(0, Real("Undying Flames"), "RRRRRR", GameTarget.Player(1));
            Assert.That((game.Player(1).Life, game.Player(0).Exile.Count(c => c.Name == "Ogre")), Is.EqualTo((37, 1)));
            for (var player = 1; player < 4; player++) game.AdvanceTo(TurnStep.Upkeep, player);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack(game.Player(2).Name);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 38)));
        }

        [Test]
        public void UndyingFlamesDoesNothingWithoutALibrary()
        {
            // "If you have no cards in your library, Undying Flames does nothing."
            var game = EmptyHands(2);
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Resolve(0, Real("Undying Flames"), "RRRRRR", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void NeverendingTormentTakesAsManyCardsAsYouHold()
        {
            var game = EmptyHands(2);
            InHand(game, Forest);
            InHand(game, Forest);
            game.PutOnTop(1, Ogre);
            var library = game.Player(1).Library.Count;
            game.Cast(0, Real("Neverending Torment"), "BBBBBB", GameTarget.Player(1));
            game.ResolveStack("Ogre");
            Assert.That((game.Player(1).Library.Count, game.Player(1).Exile.Count(c => c.Name == "Ogre")), Is.EqualTo((library - 2, 1)));
        }

        [Test]
        public void EternalDominionTakesAPermanentFromALibrary()
        {
            var game = EmptyHands(2);
            game.PutOnTop(1, LightningBolt);
            var ogre = game.PutOnTop(1, Ogre);
            game.Cast(0, Real("Eternal Dominion"), "UUUUUUUUUU", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Lightning Bolt")), Is.False);
            game.Say("Ogre");
            game.ResolveStack();
            Assert.That((ogre.Zone, ogre.ControllerId, ogre.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void WhoeverCopiesAnEpicSpellHasTheEpicToo()
        {
            // 707.10: a copy of a spell has all of its abilities. Only the epic ability itself leaves epic out.
            var game = EmptyHands(2);
            var swarm = game.Cast(0, Real("Endless Swarm"), "GGGGGGGG");
            game.Pass();
            InHand(game, Forest, 1);
            game.Cast(1, Instant("Copy target instant or sorcery spell.", "{U}"), "U", GameTarget.Card(swarm.InstanceId));
            game.ResolveStack();
            Assert.That(game.Named(1, "Snake").Count, Is.EqualTo(1));
            var bolt = InHand(game, LightningBolt, 1);
            game.GiveMana(1, "R");
            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { GameTarget.Player(0) }), "can't cast");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Named(1, "Snake").Count, Is.GreaterThan(1));
        }
    }
}

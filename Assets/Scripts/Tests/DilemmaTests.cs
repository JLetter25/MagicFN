using System;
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
    /// <summary>
    /// Dilemmas: a player faces one as they choose one or more modes for a spell or an ability. The tests follow the official texts and the rulings
    /// of October 7, 2026. With them are other modal abilities of the same cards.
    /// </summary>
    public sealed class DilemmaTests
    {
        private const string OneOfTwo = "Choose one —\n• You gain 1 life.\n• You gain 5 life.";

        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static string Zones(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone));
        private static string Sizes(params CardInstance[] cards) => string.Join(" ", cards.Select(c => $"{c.Power}/{c.Toughness}"));

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        /// <summary>Puts a card into play and returns the game with it.</summary>
        private static (TestGame Game, CardInstance Card) With(string name)
        {
            var game = EmptyHands();
            return (game, game.Put(0, Real(name)));
        }

        // ---------------------------------------------------------------- When it is one

        [Test]
        public void ADilemmaIsFacedAsTheModeIsChosen()
        {
            // "An ability that triggers whenever a player faces a dilemma will resolve before the spell or ability that caused it to trigger."
            var (game, _) = With("Elim Garak, Simple Tailor");
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 5 life");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.State.Stack.Count), Is.EqualTo((42, 38, 1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
        }

        [Test]
        public void ADilemmaCountsEvenIfTheSpellIsCountered()
        {
            var (game, _) = With("Elim Garak, Simple Tailor");
            var spell = game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 5 life");
            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.Cast(1, Counterspell, "UU", On(spell));
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
        }

        [Test]
        public void SeveralModesAreOneDilemma()
        {
            // "If a player chooses more than one mode for a spell or ability, that player still faced only one dilemma."
            var (game, card) = With("Melkotian Adjudicator");
            game.Cast(0, Instant("Choose one or more —\n• You gain 1 life.\n• You gain 5 life.\n• Draw a card."), "G");
            game.Say("You gain 1 life", "You gain 5 life", "Draw a card");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count, Sizes(card)), Is.EqualTo((46, 1, "3/2")));
        }

        [Test]
        public void WithoutAModeThereIsNoDilemma()
        {
            // "If a player chooses no modes for a spell or ability, the player did not face a dilemma."
            foreach (var chooses in new[] { false, true })
            {
                var (game, card) = With("Melkotian Adjudicator");
                game.Put(0, Real("Shadrix Silverquill"));
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                if (chooses)
                {
                    game.Say("draws a card", "Inkling");
                    while (game.State.PendingChoice != null) game.Choose(0);
                }
                else
                {
                    game.Say("No more modes");
                }
                game.ResolveStack();
                Assert.That(Sizes(card), Is.EqualTo(chooses ? "3/2" : "2/1"));
            }
        }

        [Test]
        public void CopiesAndOtherPlayersDoNotCount()
        {
            var (game, card) = With("Melkotian Adjudicator");
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 5 life");
            game.PassAround();
            Assert.That(Sizes(card), Is.EqualTo("3/2"));
            var spell = game.State.Stack.Single();
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", GameTarget.Card(spell.SourceCardId));
            Assert.That((game.State.Stack.Count, Sizes(card)), Is.EqualTo((2, "3/2")), "The copy has the same mode, and nobody has chosen it.");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(50));

            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.Cast(1, Instant(OneOfTwo), "G");
            game.Say("You gain 5 life");
            game.ResolveStack();
            Assert.That(Sizes(card), Is.EqualTo("3/2"));
        }

        [Test]
        public void SpreeTieredAndEntwineAreModal()
        {
            // "Spells with spree or tiered are modal spells."
            var (game, card) = With("Melkotian Adjudicator");
            game.Put(1, Bear);
            game.Cast(0, Real("Final Showdown"), "WCWW");
            game.Say("All creatures lose all abilities");
            if (game.State.PendingChoice != null) game.Say("No more modes");
            game.ResolveStack();
            Assert.That(card.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1), "Spree");

            game = EmptyHands();
            card = game.Put(0, Real("Melkotian Adjudicator"));
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Ice Magic"), "UC");
            game.Say("Blizzard");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That((card.GetCounters(CounterType.PlusOnePlusOne), bear.Zone), Is.EqualTo((1, ZoneType.Hand)), "Tiered");

            game = EmptyHands();
            card = game.Put(0, Real("Melkotian Adjudicator"));
            var tooth = game.Put(0, Real("Tooth and Nail"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCCCCC");
            game.Submit(new CastSpell(0, tooth.InstanceId, option: "Entwine"));
            game.PassAround();
            Assert.That((card.GetCounters(CounterType.PlusOnePlusOne), game.State.Stack.Count), Is.EqualTo((1, 1)), "Entwine");
        }

        [Test]
        public void AbilitiesWithModesCountAsWell()
        {
            var (game, card) = With("Melkotian Adjudicator");
            var jitte = game.Put(0, Real("Umezawa's Jitte"));
            ((IGameEffects)game.Engine).AddCounters(jitte.InstanceId, "charge", 1);
            game.Use(0, jitte, "Choose one");
            game.Say("You gain 2 life");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, Sizes(card)), Is.EqualTo((42, "3/2")));

            game.Put(0, Real("Retreat to Coralhelm"));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Say("Scry 1");
            game.PassAround();
            Assert.That(Sizes(card), Is.EqualTo("4/3"));
        }

        [Test]
        public void ACardThatSaysOtherwiseIsNoDilemma()
        {
            // Kicked or not, with a target or with a color: none of these are modes.
            var (game, card) = With("Melkotian Adjudicator");
            game.Resolve(0, Instant("You may draw a card."), "G");
            game.Say("Yes");
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(Sizes(card), Is.EqualTo("2/1"));
        }

        // ---------------------------------------------------------------- What happens then

        [Test]
        public void EveryCardHasItsOwnAnswerToADilemma()
        {
            var game = EmptyHands(3);
            game.Put(0, Real("Seven of Nine"));
            game.Put(0, Real("Obsidian Order Operative"));
            var reno = game.Put(0, Real("Jett Reno, Problem Solver"));
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 1 life");
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life, game.Player(1).Life, game.Player(2).Life, Sizes(reno)), Is.EqualTo((1, 42, 39, 39, "2/3")));
        }

        [Test]
        public void JettRenoLooksAtItsPowerAsTheAbilityResolves()
        {
            var (game, reno) = With("Jett Reno, Problem Solver");
            var tap = Instant("Tap target creature.");
            game.PutOnTop(0, Forest);
            game.Resolve(0, tap, "G", On(reno));
            game.ResolveStack("Put it into your graveyard");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count(c => c.Name == "Forest")), Is.EqualTo((0, 1)));

            // Stronger in response, and still so when it is gone.
            reno.IsTapped = false;
            game.Cast(0, tap, "G", On(reno));
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Cast(0, Instant("Target creature gets +3/+3 until end of turn."), "G", On(reno));
            game.PassAround();
            game.Cast(0, Instant("Destroy target creature."), "G", On(reno));
            game.PassAround();
            Assert.That(reno.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.Player(0).Hand.Count), Is.EqualTo(((PendingChoice)null, 1)), "It had power 4 when it left.");
        }

        [Test]
        public void TellMeWhatYouSeeComesBackForMore()
        {
            foreach (var lets in new[] { true, false })
            {
                var game = EmptyHands();
                var tell = game.Resolve(0, Real("Tell Me What You See"), "BC", Array.Empty<GameTarget>());
                game.ResolveStack();
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
                game.Choose(lets ? 0 : 1);
                if (!lets) game.Say("Leave it on top");
                game.ResolveStack();
                Assert.That((game.Player(0).Hand.Count, game.Player(1).Life), Is.EqualTo(lets ? (1, 40) : (0, 36)));
                game.Cast(0, Instant(OneOfTwo), "G");
                game.Say("You gain 1 life");
                game.ResolveStack("Yes");
                Assert.That(tell.Zone, Is.EqualTo(ZoneType.Hand));
            }
        }

        [Test]
        public void GabrielLorcaReturnsFromTheGraveyard()
        {
            var game = EmptyHands();
            var (lorca, other) = (game.Put(0, Real("Gabriel Lorca, Mirror Menace"), ZoneType.Graveyard), game.Put(0, Real("Gabriel Lorca, Mirror Menace")));
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 1 life");
            game.GiveMana(0, "B");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The one on the battlefield has nothing to do.");
            game.ResolveStack("Pay {B}");
            Assert.That(Zones(lorca, other), Is.EqualTo("Hand Battlefield"));
        }

        // ---------------------------------------------------------------- How many this turn

        [Test]
        public void SiskoCallsAnOfficerForEachDilemma()
        {
            var (game, sisko) = With("Captain Benjamin Sisko");
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Instant(OneOfTwo), "G");
                game.Say("You gain 1 life");
                game.ResolveStack();
            }
            game.Cast(0, Instant("Choose one or more —\n• You gain 1 life.\n• You gain 5 life."), "G");
            game.Say("You gain 1 life", "You gain 5 life");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Officer").Count, Is.EqualTo(3));
            Assert.That(sisko.Zone, Is.EqualTo(ZoneType.Battlefield));

            // The next turn starts at none again.
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Officer").Count, Is.EqualTo(3));
        }

        [Test]
        public void SiskoCastsWhatHisOfficersCanManage()
        {
            var (game, sisko) = With("Captain Benjamin Sisko");
            game.Put(0, MockDecks.Creature("Ensign", "{1}", "Human Officer", 1, 1));
            var cards = new[] { LightningBolt, Forest, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4), Bear, Counterspell }.Select(c => game.PutOnTop(0, c)).ToArray();
            game.GiveMana(0, "WUBRGCC");
            game.Use(0, sisko, "Exile the top five");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Giant") || o.Contains("Forest")), Is.False, string.Join(" | ", game.Options));
            game.Say("Cast Lightning Bolt", "P1");
            game.Say("Cast Bear");
            if (game.State.PendingChoice != null) game.Say("Cast nothing");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, Zones(cards)), Is.EqualTo((37, "Graveyard Exile Exile Battlefield Exile")));
        }

        [Test]
        public void TheCaretakerLooksAsTheEndStepStarts()
        {
            var (game, _) = With("The Caretaker");
            game.PutOnTop(1, LightningBolt);
            var land = game.PutOnTop(1, Forest);
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 1 life");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            game.Say("Cast Lightning Bolt", "P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37));

            // "Casting a modal spell or activating a modal ability during your end step won't cause the ability to trigger."
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Cast(0, Instant(OneOfTwo), "G");
            game.Say("You gain 1 life");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.State.Stack.Count, game.State.Step), Is.EqualTo(((PendingChoice)null, 0, TurnStep.EndStep)));
        }

        // ---------------------------------------------------------------- Cards with modes

        [Test]
        public void CaptainKirkDoesMoreWithAnEmptyHand()
        {
            var game = EmptyHands();
            game.Put(0, Forest, ZoneType.Hand);
            game.Resolve(0, Real("Captain James T. Kirk"), "RCC");
            game.Say("Create a 1/1 red Officer");
            Assert.That(game.State.PendingChoice, Is.Null, "Only one with a card in the hand.");
            game.ResolveStack();
            Assert.That((game.Named(0, "Officer").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 1)));

            // "If you have no cards in hand as the first mode happens, you'll simply draw a card."
            game = EmptyHands();
            var kirk = game.Resolve(0, Real("Captain James T. Kirk"), "RCC");
            game.Say("Discard a card", "Create a 1/1 red Officer", "Creatures you control get +1/+0");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Named(0, "Officer").Count, Sizes(kirk, game.Named(0, "Officer")[0])), Is.EqualTo((1, 1, "3/2 2/1")));
        }

        [Test]
        public void McCoySavesAnotherCreatureOrBringsBackACard()
        {
            var game = EmptyHands();
            var (bear, doctor) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.Creature("Medic", "{1}", "Human Doctor", 1, 1), ZoneType.Graveyard));
            game.Resolve(0, Real("Dr. Leonard \"Bones\" McCoy"), "GGC");
            game.Say("Return target non-Doctor");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That(Zones(bear, doctor), Is.EqualTo("Hand Graveyard"));

            game = EmptyHands();
            var theirs = game.Put(1, Bear);
            game.Resolve(0, Real("Dr. Leonard \"Bones\" McCoy"), "GGC");
            game.Say("Bear");
            game.ResolveStack();
            game.Resolve(0, LightningBolt, "R", On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((theirs.Zone, theirs.ControllerId, Sizes(theirs)), Is.EqualTo((ZoneType.Battlefield, 1, "3/3")));
        }

        [Test]
        public void RaffiMusikerNeedsNoTarget()
        {
            var game = EmptyHands();
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Commander Raffi Musiker"), "BCC");
            game.Say("Exile up to one target card");
            game.Say(game.Options.First(o => !o.Contains("Bear")));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 42)));

            // "However, if you do and the target card is an illegal target as the ability tries to resolve, it won't resolve and none of its effects will happen."
            void ClearTable() => game.Engine.MoveCard(game.Named(0, "Commander Raffi Musiker").Single(), ZoneType.Exile);
            ClearTable();
            game.Resolve(0, Real("Commander Raffi Musiker"), "BCC");
            game.Say("Exile up to one target card", "Bear");
            game.Engine.MoveCard(bear, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));

            ClearTable();
            game.Resolve(0, Real("Commander Raffi Musiker"), "BCC");
            game.Say("Investigate");
            game.ResolveStack();
            Assert.That((game.Named(0, "Clue").Count, game.Player(0).Life), Is.EqualTo((1, 40)));
        }
    }
}

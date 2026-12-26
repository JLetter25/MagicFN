using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Who may look at cards that are exiled face down (406.3 and 702.75a), when face-down permanents are shown to everybody (708.9), and what the table says about both.</summary>
    public sealed class HiddenCardTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static string WhoKnows(TestGame game, CardInstance card) => string.Join(",", game.State.Players.Where(p => card.IsKnownTo(p.PlayerId)).Select(p => p.PlayerId));
        private static string NotesOf(TestGame game, CardInstance card, int viewer) => string.Join(" / ", CardNotes.Get(game.State, card, viewer).Where(n => n.StartsWith("hides") || n.StartsWith("exiled")));

        private static (CardInstance Land, CardInstance Hidden) HideSomething(TestGame game)
        {
            var hidden = game.PutOnTop(0, Bear);
            var land = game.Put(0, Real("Mosswort Bridge"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack("Hide Bear");
            return (land, hidden);
        }

        private static CardInstance CastFaceDown(TestGame game, int player, string name)
        {
            var card = game.Put(player, Real(name), ZoneType.Hand);
            game.GiveMana(player, "CCC");
            game.Submit(new CastSpell(player, card.InstanceId, faceIndex: card.PlayableFaces.Last()));
            return card;
        }

        // ---------------------------------------------------------------- Exiled face down

        [Test]
        public void EveryoneWhoHasControlledAHideawayLandMayLookAtTheCard()
        {
            // Ruling of Mosswort Bridge: "Any player who has controlled a permanent with a hideaway ability since a card was exiled with it may look at that card."
            var game = new TestGame().Main();
            var (land, hidden) = HideSomething(game);
            Assert.That(WhoKnows(game, hidden), Is.EqualTo("0"));
            game.Resolve(0, Sorcery("Target opponent gains control of target land you control."), "G", At(2), On(land));
            Assert.That((land.ControllerId, WhoKnows(game, hidden)), Is.EqualTo((2, "0,2")));
            game.Resolve(0, Sorcery("Destroy target land."), "G", On(land));
            Assert.That((land.Zone, WhoKnows(game, hidden)), Is.EqualTo((ZoneType.Graveyard, "0,2")), "They may go on looking at it (406.3).");
        }

        [Test]
        public void ANewControllerPlaysTheHiddenCard()
        {
            var game = new TestGame().Main();
            var (land, hidden) = HideSomething(game);
            game.Resolve(0, Sorcery("Target opponent gains control of target land you control."), "G", At(2), On(land));
            game.Put(2, MockDecks.Creature("Giant", "{9}", "Giant", 10, 10));
            game.Main(2);
            game.GiveMana(2, "G");
            game.Use(2, land, "play");
            game.PassAround();
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((hidden.Zone, hidden.ControllerId, hidden.OwnerId), Is.EqualTo((ZoneType.Battlefield, 2, 0)));
        }

        [Test]
        public void IfTheLandChangesHandsFirstBothMayLook()
        {
            // "The player who controls the permanent that exiled this card may look at this card", and whoever has looked at it before exiling it may go on.
            var game = new TestGame().Main();
            var hidden = game.PutOnTop(0, Bear);
            var land = game.Put(0, Real("Mosswort Bridge"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Resolve(0, Instant("Target opponent gains control of target land you control."), "G", At(3), On(land));
            game.ResolveStack("Hide Bear");
            Assert.That((hidden.IsHidden, WhoKnows(game, hidden)), Is.EqualTo((true, "0,3")));
        }

        [Test]
        public void UginMayAlwaysLookAtTheCardAgain()
        {
            // Rulings of Ugin, the Ineffable.
            var game = new TestGame().Main();
            var top = game.PutOnTop(0, Bear);
            var ugin = game.Put(0, Real("Ugin, the Ineffable"));
            ugin.AddCounters(CounterType.Loyalty, 4);
            game.Use(0, ugin, "Exile the top card");
            game.ResolveStack();
            Assert.That((top.Zone, top.IsHidden, WhoKnows(game, top)), Is.EqualTo((ZoneType.Exile, true, "0")));
            var token = game.Named(0, "Spirit").Single();
            game.Resolve(0, Sorcery("Target opponent gains control of target creature you control."), "G", At(1), On(token));
            Assert.That((token.ControllerId, WhoKnows(game, top)), Is.EqualTo((1, "0")), "\"If another player gains control of the Spirit token, that player can't look at the exiled card.\"");
            game.Resolve(0, Sorcery("Destroy target creature."), "G", On(token));
            game.ResolveStack();
            Assert.That((top.Zone, top.IsHidden), Is.EqualTo((ZoneType.Hand, false)));
        }

        [Test]
        public void WhoeverWasAllowedToLookMayGoOn()
        {
            // 406.3: "even if the instruction allowing the player to do so no longer applies".
            var game = new TestGame().Main();
            var top = game.PutOnTop(1, Bear);
            game.Resolve(0, Sorcery("Exile the top card of target opponent's library face down. You may look at and play that card this turn."), "G", At(1));
            Assert.That((top.IsHidden, WhoKnows(game, top)), Is.EqualTo((true, "0")));
            game.GiveMana(0, "GG");
            bool CanCast() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == top.InstanceId);
            Assert.That(CanCast(), Is.True);
            game.Main();
            game.GiveMana(0, "GG");
            Assert.That((WhoKnows(game, top), CanCast()), Is.EqualTo(("0", false)));
        }

        [Test]
        public void ACardThatComesBackIsForgotten()
        {
            // It is another object after that, so nobody may look at it when it is hidden again.
            var game = new TestGame().Main();
            var (_, hidden) = HideSomething(game);
            Effects(game).MoveCards(new[] { hidden.InstanceId }, ZoneType.Library);
            Effects(game).ExileFaceDown(new[] { hidden.InstanceId });
            Assert.That((hidden.Zone, WhoKnows(game, hidden)), Is.EqualTo((ZoneType.Exile, "")));
        }

        // ---------------------------------------------------------------- What the table says

        [Test]
        public void TheLandSaysWhatItHides()
        {
            var game = new TestGame().Main();
            var (land, hidden) = HideSomething(game);
            Assert.That((NotesOf(game, land, 0), NotesOf(game, land, 1)), Is.EqualTo(("hides Bear", "hides a card")));
            var seats = new[] { 0, 1 }.Select(viewer => new TableView(game.State, viewer).Seats[0].Exile).ToList();
            Assert.That((seats[0].IsFaceUp, seats[0].Name, seats[1].IsFaceUp, seats[1].Name), Is.EqualTo((true, "Bear", false, "")));
            Assert.That(seats[0].Notes, Has.Member("face down for others"));
            Effects(game).MoveCards(new[] { hidden.InstanceId }, ZoneType.Hand);
            Assert.That(NotesOf(game, land, 0), Is.Empty);
        }

        [Test]
        public void SeveralHiddenCardsAreCounted()
        {
            var game = new TestGame().Main();
            var devil = game.Put(0, Real("Asmodeus the Archfiend"));
            game.GiveMana(0, "BBB");
            game.Use(0, devil, "Draw seven cards");
            game.ResolveStack();
            Assert.That((NotesOf(game, devil, 0), NotesOf(game, devil, 1)), Is.EqualTo(("hides 7 cards", "hides 7 cards")));
        }

        [Test]
        public void APermanentSaysWhatItWillGiveBack()
        {
            var game = new TestGame().Main();
            game.Put(1, Bear);
            var ring = game.Resolve(0, Real("Oblivion Ring"), "WWW");
            game.ResolveStack();
            Assert.That((NotesOf(game, ring, 0), NotesOf(game, ring, 1)), Is.EqualTo(("exiled Bear", "exiled Bear")));
        }

        [Test]
        public void APermanentThatHasNothingMoreToDoWithTheCardDoesNotNameIt()
        {
            var game = new TestGame().Main();
            var ooze = game.Put(0, Real("Scavenging Ooze"));
            var bear = game.Put(1, Bear, ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Use(0, ooze, "Exile target card", On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, ooze.Power, NotesOf(game, ooze, 0)), Is.EqualTo((ZoneType.Exile, 3, "")));
        }

        // ---------------------------------------------------------------- Shown to everybody

        [Test]
        public void FaceDownCardsOfAPlayerWhoLeavesAreShown()
        {
            var game = new TestGame().Main(1);
            CastFaceDown(game, 1, "Willbender");
            game.ResolveStack();
            CastFaceDown(game, 1, "Hooded Hydra");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var other = game.Put(2, Bear);
            Effects(game).TurnFaceDown(other.InstanceId);
            game.Submit(new Concede(1));
            Assert.That(game.Engine.Log, Has.Some.EqualTo("The face-down cards of P1 were Willbender, Hooded Hydra."));
            Assert.That(game.Engine.Log, Has.None.StartsWith("The face-down card of P2"), "Only those of the player who leaves.");
            Assert.That((other.IsFaceDown, WhoKnows(game, other)), Is.EqualTo((true, "2")));
        }

        [Test]
        public void AtTheEndOfTheGameEverythingIsShown()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, 0, "Willbender");
            game.ResolveStack();
            Assert.That(new TableView(game.State, 1).Seats[0].FrontRow.Any(c => c.Name.Contains("Willbender")), Is.False);
            for (var player = 1; player < 4; player++) game.Submit(new Concede(player));
            Assert.That((game.State.IsGameOver, card.IsFaceDown, WhoKnows(game, card)), Is.EqualTo((true, true, "0,1,2,3")));
            Assert.That(game.Engine.Log, Has.Some.EqualTo("The face-down card of P0 was Willbender."));
            var shown = new TableView(game.State, 1).Seats[0].FrontRow.Single(c => c.Name.Contains("Willbender"));
            Assert.That((shown.Name, shown.Text.StartsWith("A 2/2 creature. Under it: ")), Is.EqualTo(("Willbender (face down)", true)));
            Assert.That(shown.Notes, Has.Member("face down"));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What the game table shows, to whom, and where.</summary>
    public sealed class TableTests
    {
        private static IEnumerable<TableCard> AllCards(TableView view) => view.Stack.Concat(view.Seats.SelectMany(s =>
            s.CommandZone.Concat(s.Hand).Concat(s.FrontRow).Concat(s.BackRow).Concat(new[] { s.Library, s.Graveyard, s.Exile }.Where(p => p != null))));

        // ---------------------------------------------------------------- Hidden cards

        [Test]
        public void NobodysHandIsOpenUntilTheDecidingPlayerOpensIt()
        {
            var game = new TableGame(5, MockDecks.CreateSeats(4), new GameOptions { StartingPlayerId = 2 });
            Assert.That(game.NeedsHandover, Is.True);
            Assert.That(game.NearPlayerId, Is.EqualTo(2));
            Assert.That(game.GetView().Seats.SelectMany(s => s.Hand).Any(c => c.IsFaceUp), Is.False);

            game.OpenHand();
            var seats = game.GetView().Seats;
            Assert.That(seats[2].Hand.Select(c => c.Name), Is.EqualTo(game.State.GetPlayer(2).Hand.Select(c => c.Name)));
            Assert.That(seats.Where(s => s.PlayerId != 2).SelectMany(s => s.Hand).Any(c => c.IsFaceUp), Is.False);
        }

        [Test]
        public void AFaceDownCardSaysNothingAboutItself()
        {
            var view = new TableView(new TestGame().State, 0);
            var hidden = AllCards(view).Where(c => !c.IsFaceUp).ToList();
            Assert.That(hidden, Has.Count.EqualTo(3 * 7 + 4), "Three closed hands and four libraries.");
            foreach (var card in hidden)
            {
                Assert.That(card.CardIds, Is.Empty);
                Assert.That(card.Definition, Is.Null);
                Assert.That(card.Name + card.TypeLine + card.Text + card.ManaCost + card.Stats, Is.Empty);
                Assert.That(card.Colors, Is.Empty);
            }
        }

        [Test]
        public void TheHandClosesWhenSomebodyElseDecides()
        {
            var test = new TestGame();
            test.Main();
            var game = new TableGame(test.Engine);
            game.OpenHand();
            Assert.That(game.ViewerId, Is.EqualTo(0));

            game.Submit(new PassPriority(0));
            Assert.That(game.ViewerId, Is.Null);
            Assert.That(game.NearPlayerId, Is.EqualTo(0), "The table does not turn before player 1 has the screen.");
            game.OpenHand();
            Assert.That((game.ViewerId, game.NearPlayerId), Is.EqualTo(((int?)1, 1)));
        }

        [Test]
        public void TheHandStaysOpenWhenEveryonePassesAndTheSamePlayerDecidesAgain()
        {
            var test = new TestGame();
            test.Main();
            test.Put(0, TestCards.ReliquaryTower); // So that nobody is asked to discard at the end of the turn.
            var game = new TableGame(test.Engine);
            game.OpenHand();
            game.PassForEveryone();
            Assert.That(game.State.Step, Is.Not.EqualTo(TurnStep.PrecombatMain));
            Assert.That(game.ViewerId, Is.EqualTo(0));

            game.PassToNextTurn();
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
            Assert.That(game.ViewerId, Is.Null);
        }

        [Test]
        public void ActionsAndQuestionsAreOnlyShownWithTheHandOpen()
        {
            var test = new TestGame();
            test.Main();
            var game = new TableGame(test.Engine);
            Assert.That(game.GetActions().Select(a => a.Action.GetType()), Is.EqualTo(new[] { typeof(PassPriority) }));
            game.OpenHand();
            Assert.That(game.GetActions().Any(a => a.Action is PlayLand), Is.True);

            var opening = new TableGame(5, MockDecks.CreateSeats(2));
            Assert.That(opening.GetActions(), Is.Empty);
            Assert.That(opening.Prompt, Does.Contain("has to choose something"));
            opening.OpenHand();
            Assert.That(opening.GetActions().Count(a => a.Action is ResolveChoice), Is.EqualTo(2));
            Assert.That(opening.Prompt, Does.Contain(opening.State.PendingChoice.Prompt));
        }

        // ---------------------------------------------------------------- Zones

        [Test]
        public void EveryZoneIsShown()
        {
            var test = new TestGame();
            test.Main();
            var host = test.Put(1, TestGame.Bear);
            test.Put(1, TestGame.Bear);
            var clamp = test.Put(1, TestCards.Skullclamp);
            clamp.AttachedToId = host.InstanceId;
            for (var i = 0; i < 3; i++) test.Put(1, TestGame.Forest);
            test.Put(1, TestGame.Forest).IsTapped = true;
            test.Put(1, TestCards.MindStone);
            test.Put(1, TestCards.LightningBolt, ZoneType.Graveyard);
            test.Put(1, TestCards.WrathOfGod, ZoneType.Graveyard);
            test.Put(1, TestCards.Counterspell, ZoneType.Exile);
            test.Put(1, TestCards.SolemnSimulacrum, ZoneType.Command, isCommander: true);
            test.Cast(0, TestCards.NightsWhisper, "BB");

            var view = new TableView(test.State, 0);
            var seat = view.Seats[1];
            Assert.That(seat.FrontRow.Select(c => c.Name), Is.EqualTo(new[] { "Bear", "Skullclamp", "Bear" }), "Equipment lies next to its creature.");
            Assert.That(seat.FrontRow[0].Stats, Is.EqualTo("3/1"));
            Assert.That(seat.BackRow.Select(c => (c.Name, c.Count, c.IsTapped)), Is.EqualTo(new[] { ("Forest", 3, false), ("Forest", 1, true), ("Mind Stone", 1, false) }));
            Assert.That((seat.Graveyard.Name, seat.Graveyard.Count), Is.EqualTo(("Wrath of God", 2)), "The newest card is on top.");
            Assert.That(seat.Exile.Name, Is.EqualTo("Counterspell"));
            Assert.That(seat.Library.IsFaceUp, Is.False);
            Assert.That(seat.CommandZone.Single().IsCommander, Is.True);
            Assert.That(view.Stack.Single().Name, Is.EqualTo("Night's Whisper"));
            Assert.That(view.Seats[0].Graveyard, Is.Null);
        }

        // ---------------------------------------------------------------- Selecting cards

        [Test]
        public void ACardOffersItsOwnActions()
        {
            var test = new TestGame();
            test.Main();
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
            var game = new TableGame(test.Engine);
            game.OpenHand();
            var seat = game.GetView().Seats[0];
            Assert.That(game.GetActions(seat.Hand[0]).Single().Action, Is.TypeOf<PlayLand>());
            var lands = seat.BackRow.Single();
            Assert.That(lands.Count, Is.EqualTo(2));
            Assert.That(game.Submit(game.GetActions(lands).Single().Action).IsAccepted, Is.True);
            Assert.That(test.Player(0).ManaPool.Total, Is.EqualTo(1));
            Assert.That(game.GetActions(game.GetView().Seats[1].Hand[0]), Is.Empty);
        }

        [Test]
        public void SelectingACreatureStepsThroughItsAttacksAndBlocks()
        {
            var test = new TestGame(3);
            var attacker = test.Put(0, TestGame.Bear);
            var blocker = test.Put(1, TestGame.Bear);
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var game = new TableGame(test.Engine);
            TableCard Card(int seat) => game.GetView().Seats[seat].FrontRow.Single();
            Assert.That(game.CanPick(Card(0)), Is.False, "The hand is still closed.");

            game.OpenHand();
            Assert.That(game.CanPick(Card(1)), Is.False);
            var picks = new List<string>();
            for (var i = 0; i < 4; i++)
            {
                game.Pick(Card(0));
                picks.Add(game.DescribePick(Card(0)));
            }
            Assert.That(picks, Is.EqualTo(new[] { "attacks P1", "attacks P2", null, "attacks P1" }));
            Assert.That(game.Submit(game.GetActions()[0].Action).IsAccepted, Is.True);
            Assert.That(test.State.Combat.Attackers.Single().CardId, Is.EqualTo(attacker.InstanceId));

            game.PassForEveryone();
            Assert.That(test.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            Assert.That(game.ViewerId, Is.Null);
            game.OpenHand();
            game.Pick(Card(1));
            Assert.That(game.DescribePick(Card(1)), Is.EqualTo("blocks Bear"));
            Assert.That(game.Submit(game.GetActions()[0].Action).IsAccepted, Is.True);
            Assert.That(test.State.Combat.Attackers.Single().BlockerIds, Is.EqualTo(new[] { blocker.InstanceId }));
        }

        // ---------------------------------------------------------------- Layout

        [Test]
        public void ThePlayersSitInTurnOrderFromTheNearSide([Range(2, 4)] int players, [Range(0, 1)] int near)
        {
            var layout = new TableLayout(new TableView(new TestGame(players).State, near), near);
            Assert.That(layout.Seats.Select(s => s.PlayerId), Is.EqualTo(Enumerable.Range(0, players).Select(i => (near + i) % players)));
            Assert.That(layout.Seats.Select(s => s.IsNear), Is.EqualTo(Enumerable.Range(0, players).Select(i => i == 0)));
            var far = layout.Seats.Skip(1).ToList();
            for (var i = 1; i < far.Count; i++) Assert.That(far[i].Left, Is.GreaterThan(far[i - 1].Right));
        }

        /// <summary>Plays whole games through the table, as players who share a screen would.</summary>
        [Test]
        public void AWholeGameCanBePlayedAtTheTable([Range(2, 4)] int players)
        {
            var game = new TableGame(players, MockDecks.CreateSeats(players));
            var random = new Random(players);
            var most = 0;
            for (var i = 0; i < 4000 && !game.State.IsGameOver; i++)
            {
                if (game.NeedsHandover)
                {
                    CheckTable(game);
                    game.OpenHand();
                }
                CheckTable(game);
                most = Math.Max(most, game.State.Battlefield.Count());
                var actions = game.GetActions().Where(a => !a.IsQuiet).ToList();
                Assert.That(actions, Is.Not.Empty, game.Prompt);
                foreach (var card in game.GetView().Seats[game.ViewerId.Value].FrontRow.Where(game.CanPick))
                {
                    if (game.State.Decision == DecisionType.DeclareAttackers && random.Next(2) == 0) game.Pick(card);
                }
                if (game.State.Decision == DecisionType.Priority && random.Next(3) == 0)
                {
                    game.PassForEveryone();
                    continue;
                }
                actions = game.GetActions().Where(a => !a.IsQuiet).ToList();
                var result = game.Submit(actions[random.Next(actions.Count)].Action);
                Assert.That(result.Error, Is.Null);
            }
            Assert.That(most, Is.GreaterThan(players * 3), "The game should get far enough to fill the table.");
        }

        private static void CheckTable(TableGame game)
        {
            var view = game.GetView();
            var state = game.State;
            Assert.That(view.Seats.Where(s => s.PlayerId != game.ViewerId).SelectMany(s => s.Hand).Any(c => c.IsFaceUp), Is.False);

            var hidden = new HashSet<int>(state.Players.SelectMany(p => p.PlayerId == game.ViewerId ? p.Library : p.Library.Concat(p.Hand)).Select(c => c.InstanceId));
            var shown = AllCards(view).SelectMany(c => c.CardIds).ToList();
            Assert.That(shown.Any(hidden.Contains), Is.False, "A hidden card is on show.");
            Assert.That(shown, Is.Unique);
            var stackCards = state.Stack.Where(i => i.Kind == StackItemKind.Spell).Count(i => state.TryGetCard(i.SourceCardId, out _));
            Assert.That(shown, Has.Count.EqualTo(stackCards + state.Players.Sum(p => p.Battlefield.Count + p.Graveyard.Count + p.Exile.Count + p.CommandZone.Count +
                (p.PlayerId == game.ViewerId ? p.Hand.Count : 0))), "Every open card is on the table once.");

            var layout = new TableLayout(view, game.NearPlayerId);
            Assert.That(layout.Cards.Select(c => c.Card), Is.EquivalentTo(AllCards(view)));
            foreach (var place in layout.Cards)
            {
                if (Math.Abs(place.X) + place.Width / 2 > TableLayout.TableWidth / 2 + 0.001f) Assert.Fail($"{place.Card.Name} hangs over the side.");
                if (Math.Abs(place.Z) + place.Depth / 2 > TableLayout.TableDepth / 2) Assert.Fail($"{place.Card.Name} hangs over the edge.");
                if (view.Stack.Contains(place.Card)) continue;
                var seat = layout.Seats.Single(s => s.PlayerId == place.Card.SeatId);
                if (place.X - place.Width / 2 < seat.Left - 0.001f || place.X + place.Width / 2 > seat.Right + 0.001f || (place.Z < 0) != seat.IsNear)
                {
                    Assert.Fail($"{place.Card.Name} lies with the wrong player.");
                }
            }
        }
    }
}

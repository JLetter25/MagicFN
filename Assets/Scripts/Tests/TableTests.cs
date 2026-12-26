using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What the game table shows, to whom, and where.</summary>
    public sealed partial class TableTests
    {
        private static IEnumerable<TableCard> AllCards(TableView view) => view.Stack.Concat(view.Seats.SelectMany(s =>
            s.CommandZone.Concat(s.Hand).Concat(s.Battlefield).Concat(new[] { s.Library, s.Graveyard, s.Exile }.Where(p => p != null))));

        /// <summary>Lets time pass until it is up to the person at the screen.</summary>
        private static TableGame WaitForYou(TableGame game)
        {
            for (var i = 0; i < 2000 && !game.IsWaitingForYou && !game.IsOver; i++) game.Tick(1);
            Assert.That(game.IsWaitingForYou || game.IsOver, Is.True, game.Prompt);
            return game;
        }

        /// <summary>Lets time pass in small steps until it is up to the person at the screen, or they can respond.</summary>
        private static TableGame WaitForAChance(TableGame game)
        {
            for (var i = 0; i < 2000 && !game.IsWaitingForYou && !game.IsResponding && !game.IsOver; i++) game.Tick(0.1f);
            return game;
        }

        private static void Press(TableButton button, string text)
        {
            Assert.That(button?.Text, Is.EqualTo(text));
            Assert.That(button.Press().Error, Is.Null);
        }

        private static TableCard Find(TableGame game, CardInstance card) => AllCards(game.GetView()).Single(c => c.CardIds.Contains(card.InstanceId));

        /// <summary>Your first main phase with nothing in anybody's hand.</summary>
        private static TestGame CreateMain(int players = 2, int you = TableGame.You)
        {
            var test = new TestGame(players);
            foreach (var player in test.State.Players) Empty(player);
            test.Main(you);
            foreach (var player in test.State.Players) Empty(player);
            return test;
        }

        private static void Empty(PlayerState player)
        {
            foreach (var card in player.Hand.ToList())
            {
                player.MutableZone(ZoneType.Hand).Remove(card);
                player.MutableZone(ZoneType.Library).Add(card);
                card.Zone = ZoneType.Library;
            }
        }

        // ---------------------------------------------------------------- Hidden cards

        [Test]
        public void OnlyYourOwnHandIsOpen()
        {
            var game = new TableGame(5, MockDecks.CreateSeats(4), options: new GameOptions { StartingPlayerId = 2 });
            var seats = game.GetView().Seats;
            Assert.That(seats[0].Hand.Select(c => c.Name), Is.EqualTo(game.State.GetPlayer(0).Hand.Select(c => c.Name)));
            Assert.That(seats.Skip(1).SelectMany(s => s.Hand).Any(c => c.IsFaceUp), Is.False);
            Assert.That(seats[1].Sizes, Is.EqualTo("Hand 7, Library 92"));
        }

        [Test]
        public void WhoMayPlayAFaceDownCardSeesItAndNobodyElseDoes()
        {
            var test = CreateMain();
            var card = test.Put(0, MockDecks.Card("Secret", "{1}{U}", "Instant", "Draw a card.\nForetell {U}"), ZoneType.Hand);
            test.GiveMana(0, "CC");
            test.Use(0, card, "Foretell");
            Assert.That(card.IsHidden, Is.True);
            Assert.That(new TableView(test.State, 0).Seats[0].Exile.Name, Is.EqualTo("Secret"));
            Assert.That(new TableView(test.State, 1).Seats[0].Exile.IsFaceUp, Is.False);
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

        /// <summary>A bot's question can name cards from its hand.</summary>
        [Test]
        public void NothingShowsWhatABotIsAskedAbout()
        {
            var game = new TableGame(5, MockDecks.CreateSeats(2), options: new GameOptions { StartingPlayerId = 1 });
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Prompt, Is.EqualTo("The others look at their opening hands."));
            Assert.That(game.GetActions(), Is.Empty);
            Assert.That(game.MainButton, Is.Null);
        }

        [Test]
        public void YouCanCastYourOwnForetoldCardFromExile()
        {
            var test = CreateMain();
            var card = test.Put(0, RealCards.Real("Saw It Coming"), ZoneType.Hand);
            test.GiveMana(0, "CC");
            test.Use(0, card, "Foretell");
            test.Main(1);
            test.Cast(1, TestGame.Bear, "GG");
            test.Pass();
            test.GiveMana(0, "UC");
            var game = WaitForAChance(new TableGame(test.Engine));
            var pile = game.GetView().Seats[0].Exile;
            Assert.That(game.GetCards(pile).Single().Name, Is.EqualTo("Saw It Coming"));
            Assert.That(game.GetActions(pile), Is.Not.Empty);
        }

        [Test]
        public void WhatPlayersHaveIsInTheirDetails()
        {
            var test = CreateMain();
            IGameEffects effects = test.Engine;
            effects.AddPlayerCounters(1, CounterType.Energy, 3);
            effects.BecomeMonarch(1);
            effects.IncreaseSpeed(1);
            effects.ImproveRing(1);
            var bear = test.Put(1, TestGame.Bear);
            effects.ChooseRingBearer(1, bear.InstanceId);
            var suspended = test.Put(1, TestGame.Bear, ZoneType.Exile);
            effects.AddCounters(suspended.InstanceId, CounterType.Time, 4);
            var seat = new TableView(test.State, 0).Seats[1];
            Assert.That(seat.Details, Does.Contain("Energy 3, Monarch, Speed 1, Tempted by the Ring 1"));
            Assert.That(seat.FrontRow.Single().Notes, Has.Member("carries the Ring"));
            Assert.That(seat.Exile.Notes, Is.EqualTo(new[] { "4 time" }));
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
            Assert.That(seat.FrontRow.Select(c => c.Name), Is.EqualTo(new[] { "Skullclamp", "Bear", "Bear" }), "Equipment lies next to its creature.");
            Assert.That(seat.FrontRow[1].Stats, Is.EqualTo("3/1"));
            Assert.That(seat.BackRow.Select(c => (c.Name, c.Count, c.IsTapped)), Is.EqualTo(new[] { ("Forest", 3, false), ("Forest", 1, true) }));
            Assert.That(seat.SideRow.Select(c => c.Name), Is.EqualTo(new[] { "Mind Stone" }));
            Assert.That((seat.Graveyard.Name, seat.Graveyard.Count), Is.EqualTo(("Wrath of God", 2)), "The newest card is on top.");
            Assert.That(seat.Exile.Name, Is.EqualTo("Counterspell"));
            Assert.That(seat.Library.IsFaceUp, Is.False);
            Assert.That(seat.CommandZone.Single().IsCommander, Is.True);
            Assert.That(view.Stack.Single().Name, Is.EqualTo("Night's Whisper"));
            Assert.That(view.Seats[0].Graveyard, Is.Null);
        }

        // ---------------------------------------------------------------- Your turn

        [Test]
        public void EmptyPartsGoByAndYourMainPhaseWaits()
        {
            var game = new TableGame(5, MockDecks.CreateSeats(2), options: new GameOptions { StartingPlayerId = 0 });
            Assert.That(game.IsWaitingForYou, Is.True, "The opening hand is up to you.");
            Assert.That(game.GetActions().Select(a => a.Text), Is.EqualTo(new[] { "Keep this hand", "Mulligan" }));
            game.Submit(game.GetActions()[0].Action);

            WaitForYou(game);
            Assert.That((game.State.TurnNumber, game.Part), Is.EqualTo((1, (TurnPart?)TurnPart.Main1)));
            Assert.That(game.Tick(1000), Is.False, "It waits as long as it takes.");
            Assert.That(game.Part, Is.EqualTo(TurnPart.Main1));
        }

        [Test]
        public void EachPartOfATurnCanBeSeen()
        {
            var game = new TableGame(CreateMain(you: 1).Engine);
            var parts = new List<TurnPart>();
            for (var i = 0; i < 400 && !(game.IsWaitingForYou && game.State.ActivePlayerId == 0); i++)
            {
                if (parts.LastOrDefault() != game.Part || parts.Count == 0) parts.Add(game.Part.Value);
                game.Tick(0.05f);
            }
            Assert.That(parts, Is.EqualTo(new[] { TurnPart.Main1, TurnPart.Combat, TurnPart.Main2, TurnPart.End, TurnPart.Upkeep, TurnPart.Draw }));
        }

        [Test]
        public void OneButtonLeadsThroughTheTurn()
        {
            var test = CreateMain(3);
            var bear = test.Put(0, TestGame.Bear);
            var other = test.Put(0, TestGame.Bear);
            var game = new TableGame(test.Engine);
            Assert.That(game.SecondButton.Text, Is.EqualTo("End Turn"));
            Press(game.MainButton, "Go to Combat");

            WaitForYou(game);
            Assert.That(test.State.Decision, Is.EqualTo(DecisionType.DeclareAttackers));
            Assert.That(game.MainButton.Text, Is.EqualTo("Don't Attack"));
            game.Pick(Find(game, bear));
            Assert.That(game.MainButton, Is.Null, "First the bear has to know whom it attacks.");
            Assert.That(game.Picks.Choose(GameTarget.Player(2)), Is.True);
            Press(game.SecondButton, "Attack with Everything");
            Assert.That(game.DescribePick(Find(game, other)), Is.EqualTo("attacks P2"), "Everything goes where the first one goes.");
            Assert.That(game.SecondButton.Text, Is.EqualTo("Start Over"));
            Press(game.MainButton, "Attack with 2");

            WaitForYou(game);
            Assert.That(test.Player(2).Life, Is.EqualTo(36));
            Assert.That(test.State.TurnNumber, Is.GreaterThan(1), "With nothing left to play, the turn ends by itself.");
        }

        [Test]
        public void TheSecondMainPhaseWaitsOnlyIfYouCanDoSomething()
        {
            var test = CreateMain();
            test.Put(0, TestGame.Bear);
            test.Put(0, TestGame.Forest, ZoneType.Hand);
            var game = new TableGame(test.Engine);
            Press(game.MainButton, "Go to Combat");
            WaitForYou(game);
            Press(game.MainButton, "Don't Attack");
            WaitForYou(game);
            Assert.That(game.Part, Is.EqualTo(TurnPart.Main2));
            var turn = test.State.TurnNumber;
            Press(game.MainButton, "End Turn");
            WaitForYou(game);
            Assert.That(test.State.TurnNumber, Is.EqualTo(turn + 2), "The bot had its turn in between.");
        }

        [Test]
        public void EndingTheTurnSkipsTheRestOfIt()
        {
            var test = CreateMain();
            test.Put(0, TestGame.Bear);
            test.Put(0, TestGame.Forest, ZoneType.Hand);
            var game = new TableGame(test.Engine);
            Press(game.SecondButton, "End Turn");
            while (test.State.ActivePlayerId == 0)
            {
                Assert.That(game.IsWaitingForYou, Is.False, game.Prompt);
                game.Tick(1);
            }
            Assert.That(test.Player(1).Life, Is.EqualTo(40));
            WaitForYou(game);
            Assert.That((test.State.ActivePlayerId, game.Part), Is.EqualTo((0, (TurnPart?)TurnPart.Main1)), "Your next turn waits again.");
        }

        [Test]
        public void WithoutAttackersTheTurnGoesStraightToItsEnd()
        {
            var game = new TableGame(CreateMain().Engine);
            Assert.That(game.MainButton.Text, Is.EqualTo("End Turn"));
            Assert.That(game.SecondButton, Is.Null);
            Assert.That(game.Prompt, Does.Contain("nothing left to do"));
        }

        [Test]
        public void APlayableCardGlowsAndPaysForItself()
        {
            var test = CreateMain();
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
            var land = test.Put(0, TestGame.Forest, ZoneType.Hand);
            var bear = test.Put(0, TestGame.Bear, ZoneType.Hand);
            var giant = test.Put(0, MockDecks.Creature("Giant", "{5}{G}", "Giant", 6, 6), ZoneType.Hand);
            var game = new TableGame(test.Engine);

            Assert.That(game.GetActions(Find(game, land)).Single().Action, Is.TypeOf<PlayLand>());
            Assert.That(game.GetActions(Find(game, giant)), Is.Empty, "It costs too much.");
            var lands = game.GetView().Seats[0].BackRow.Single();
            Assert.That(lands.Count, Is.EqualTo(2));
            Assert.That(game.GetActions(lands), Is.Empty, "Lands do not glow just because they make mana.");
            Assert.That(game.GetManaActions(lands).Single().Text, Does.StartWith("Tap Forest"));

            Assert.That(game.Submit(game.GetActions(Find(game, bear)).Single().Action).IsAccepted, Is.True);
            Assert.That(test.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(2));
            Assert.That(game.GetView().Stack.Single().Name, Is.EqualTo("Bear"));
            WaitForYou(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield), "Your own spell resolves without another click.");
            Assert.That(game.Part, Is.EqualTo(TurnPart.Main1));
        }

        [Test]
        public void CardsAndPlayersCanBeClickedAsTargets()
        {
            var test = CreateMain(3);
            test.Put(0, MockDecks.BasicLand('R'));
            var bolt = test.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            var bear = test.Put(2, TestGame.Bear);
            var game = new TableGame(test.Engine);
            game.Submit(game.GetActions(Find(game, bolt)).Single().Action);

            Assert.That(game.IsWaitingForYou, Is.True);
            Assert.That(game.GetActions(Find(game, bear)), Has.Count.EqualTo(1));
            Assert.That(game.GetActions().Any(a => a.IsQuiet), Is.True, "It can still be taken back.");
            game.Submit(game.GetActions(1).Single().Action);
            WaitForYou(game);
            Assert.That(test.Player(1).Life, Is.EqualTo(37));
        }

        // ---------------------------------------------------------------- A bot's turn

        [Test]
        public void TheGameDoesNotStopWhenYouCannotRespond()
        {
            var test = CreateMain(you: 1);
            test.Put(1, MockDecks.BasicLand('G'));
            test.Put(1, MockDecks.BasicLand('G'));
            var bear = test.Put(1, TestGame.Bear, ZoneType.Hand);
            var game = new TableGame(test.Engine);
            while (test.State.ActivePlayerId == 1)
            {
                Assert.That(game.IsWaitingForYou || game.IsResponding, Is.False, game.Prompt);
                game.Tick(0.1f);
            }
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void YouGetAMomentToRespondToASpell()
        {
            var test = CreateMain(you: 1);
            for (var i = 0; i < 2; i++) test.Put(1, TestGame.Forest);
            for (var i = 0; i < 2; i++) test.Put(0, MockDecks.BasicLand('U'));
            var bear = test.Put(1, TestGame.Bear, ZoneType.Hand);
            var counter = test.Put(0, TestCards.Counterspell, ZoneType.Hand);
            var game = WaitForAChance(new TableGame(test.Engine, new TablePace { Response = 2 }));

            Assert.That(game.Prompt, Does.StartWith("P1: Bear."));
            Assert.That(game.ResponseLeft, Is.EqualTo(1).Within(0.01));
            Assert.That(game.GetActions(Find(game, counter)), Has.Count.EqualTo(1), "The card glows.");
            Assert.That(game.IsWaitingForYou, Is.False);
            game.Tick(1);
            Assert.That(game.ResponseLeft, Is.EqualTo(0.5).Within(0.01));

            game.Submit(game.GetActions(Find(game, counter)).Single().Action);
            if (test.State.Decision == DecisionType.Choice)
            {
                Assert.That(game.IsWaitingForYou, Is.True, "The time stops while you choose.");
                game.Submit(game.GetActions(Find(game, bear)).Single().Action);
            }
            WaitForAChance(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheMomentToRespondPassesUnlessYouStopTheTime()
        {
            TableGame Create()
            {
                var test = CreateMain(you: 1);
                for (var i = 0; i < 2; i++) test.Put(1, TestGame.Forest);
                for (var i = 0; i < 2; i++) test.Put(0, MockDecks.BasicLand('U'));
                test.Put(1, TestGame.Bear, ZoneType.Hand);
                test.Put(0, TestCards.Counterspell, ZoneType.Hand);
                return WaitForAChance(new TableGame(test.Engine));
            }

            var game = Create();
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.Tick(5.9f);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.Tick(0.2f);
            Assert.That(game.State.Stack, Is.Empty);

            game = Create();
            Press(game.SecondButton, "Wait");
            Assert.That(game.Tick(1000), Is.False);
            Assert.That((game.IsWaitingForYou, game.ResponseLeft, game.SecondButton), Is.EqualTo((true, (float?)null, (TableButton)null)));
            Press(game.MainButton, "Don't Respond");
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void YouAreAskedToBlockAndToRespondWhenABotAttacksYou()
        {
            var test = CreateMain(3, you: 1);
            var attacker = test.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5));
            var blocker = test.Put(0, TestGame.Bear);
            test.Player(2).Life = 30; // The bot goes for whoever has more.
            test.Put(0, MockDecks.BasicLand('R'));
            test.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            var game = WaitForAChance(new TableGame(test.Engine));
            Assert.That(game.IsResponding, Is.False, "There is a better moment after the blocks.");
            Assert.That(test.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            Assert.That(game.MainButton.Text, Is.EqualTo("Don't Block"));
            Assert.That(game.Prompt, Is.EqualTo("1 creature attacks you. Without blocks you take 5 damage. Click each creature that should block Giant."));
            game.Pick(Find(game, blocker));
            Assert.That(game.DescribePick(Find(game, blocker)), Is.EqualTo("blocks Giant"));
            Assert.That(game.GetArrows().Select(a => (a.Kind, a.FromCardId, a.ToCardId, a.ToPlayerId, a.IsPlanned)), Is.EqualTo(new[]
            {
                (TableArrowKind.Attack, attacker.InstanceId, (int?)null, (int?)0, false),
                (TableArrowKind.Block, blocker.InstanceId, (int?)attacker.InstanceId, (int?)null, true)
            }));
            Press(game.MainButton, "Block with 1");
            Assert.That(test.State.Combat.Attackers.Single().BlockerIds, Is.EqualTo(new[] { blocker.InstanceId }));
            WaitForAChance(game);
            Assert.That(game.Prompt, Does.StartWith("The blocks are set"));
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        /// <summary>A bot's turn with a Lightning Bolt and a Mountain in your hands, and what the bot casts.</summary>
        private static TableGame CreateAnswer(TestGame test, CardDefinition spell, TablePace pace = null)
        {
            for (var i = 0; i < 2; i++) test.Put(1, TestGame.Forest);
            test.Put(0, MockDecks.BasicLand('R'));
            test.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            test.Put(1, spell, ZoneType.Hand);
            return new TableGame(test.Engine, pace);
        }

        [Test]
        public void YouAreNotAskedWhenNoAnswerMakesSense()
        {
            var test = CreateMain(you: 1);
            var game = CreateAnswer(test, TestGame.Bear);
            for (var i = 0; i < 1000 && test.State.Step != TurnStep.EndStep; i++)
            {
                game.Tick(0.1f);
                if (test.State.Step != TurnStep.EndStep) Assert.That(game.IsResponding, Is.False, game.Prompt);
            }
            Assert.That(test.Player(1).Battlefield.Count(c => c.IsCreature), Is.EqualTo(1));
            WaitForAChance(game);
            Assert.That((game.IsResponding, test.State.Step), Is.EqualTo((true, TurnStep.EndStep)), "The last chance before your own turn.");
        }

        [Test]
        public void OnlyTheTurnBeforeYoursEndsWithAQuestion()
        {
            var test = CreateMain(3, you: 1);
            var game = CreateAnswer(test, MockDecks.BasicLand('G'));
            WaitForAChance(game);
            Assert.That((game.IsResponding, test.State.ActivePlayerId, test.State.Step), Is.EqualTo((true, 2, TurnStep.EndStep)));
        }

        [Test]
        public void TheGameCanStopAtEveryStep()
        {
            var test = CreateMain(you: 1);
            var game = CreateAnswer(test, TestGame.Bear, new TablePace { StopsEverywhere = true });
            WaitForAChance(game);
            Assert.That((game.IsResponding, game.IsWaitingForYou, test.State.Stack.Count, game.SecondButton), Is.EqualTo((true, true, 1, (TableButton)null)));
            Assert.That(game.Tick(1000), Is.False, "Without a time.");
            Press(game.MainButton, "Don't Respond");
        }

        [Test]
        public void AtEveryStepYouCanAnswerYourOwnSpell()
        {
            TableGame Cast(bool stops)
            {
                var test = CreateMain();
                for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
                var bear = test.Put(0, TestGame.Bear, ZoneType.Hand);
                var game = CreateAnswer(test, TestGame.Bear, new TablePace { StopsEverywhere = stops });
                game.Submit(game.GetActions(Find(game, bear)).Single());
                return game;
            }

            Assert.That(Cast(false).IsWaitingForYou, Is.False);
            var stopped = Cast(true);
            Assert.That(stopped.IsWaitingForYou, Is.True);
            Press(stopped.MainButton, "Let It Happen");
            WaitForYou(stopped);
            Assert.That(stopped.State.Stack, Is.Empty);
        }

        [Test]
        public void TheOrderOfYourAbilitiesCanBeLeftToTheGame()
        {
            var test = CreateMain();
            CardDefinition Watcher(string name, string effect) => MockDecks.Creature(name, "{1}", "Bear", 1, 1, "Whenever another creature enters, " + effect);
            test.Put(0, Watcher("First", "you gain 1 life."));
            test.Put(0, Watcher("Second", "you gain 2 life."));
            test.Put(0, Watcher("Third", "you gain 4 life."));
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
            var bear = test.Put(0, TestGame.Bear, ZoneType.Hand);
            var life = test.Player(0).Life;
            var game = WaitForYou(new TableGame(test.Engine));
            game.Submit(game.GetActions(Find(game, bear)).Single());
            WaitForYou(game);
            Assert.That(test.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.TriggerOrder));
            Press(game.MainButton, "Any Order");
            WaitForYou(game);
            Assert.That((test.State.Decision, test.Player(0).Life), Is.EqualTo((DecisionType.Priority, life + 7)));
        }

        [Test]
        public void ACardThatCannotBePlayedSaysWhy()
        {
            var test = CreateMain();
            var bear = test.Put(0, TestGame.Bear, ZoneType.Hand);
            test.Put(0, TestGame.Forest);
            var game = WaitForYou(new TableGame(test.Engine));
            Assert.That(game.ExplainWhyNotPlay(Find(game, bear)), Is.EqualTo("Bear costs 2 mana, and you have 1 left."));
            test.Put(0, TestGame.Forest);
            game = new TableGame(test.Engine);
            Assert.That(game.ExplainWhyNotPlay(Find(game, bear)), Is.Null);
        }

        [Test]
        public void TheTableStopsWhenYouAreOut()
        {
            var test = CreateMain(3);
            var game = new TableGame(test.Engine);
            Assert.That(game.Concede().IsAccepted, Is.True);
            Assert.That((game.IsOver, game.State.IsGameOver), Is.EqualTo((true, false)));
            Assert.That(game.Tick(100), Is.False);
            Assert.That(game.Prompt, Is.EqualTo("You are out of the game."));
            Assert.That((game.MainButton, game.SecondButton), Is.EqualTo(((TableButton)null, (TableButton)null)));
        }

        [Test]
        public void BeingOutIsADefeatAndNotADraw()
        {
            TableEnd EndOf(TableGame game, bool othersPlayOn) => new TableEnd(game.GetView(), id => "Player " + (id + 1), othersPlayOn);

            var three = new TableGame(CreateMain(3).Engine);
            three.Concede();
            var end = EndOf(three, othersPlayOn: true);
            Assert.That((end.Title, end.IsLost, end.Text), Is.EqualTo(("Defeat", true, "You are out of the game. The others play on.")));
            Assert.That(three.GetView().Seats.Select(end.Describe), Is.EqualTo(new[] { "Out", "Still in", "Still in" }));
            Assert.That(EndOf(three, othersPlayOn: false).Text, Is.EqualTo("You are out of the game, with 2 players left."));

            var two = new TableGame(CreateMain(2).Engine);
            Assert.That(EndOf(two, othersPlayOn: false).Title, Is.EqualTo("Draw"), "Everybody is still in when a runaway game is stopped");
            two.Concede();
            end = EndOf(two, othersPlayOn: false);
            Assert.That((end.Title, end.IsWon), Is.EqualTo(("Defeat", false)));
            Assert.That(two.GetView().Seats.Select(end.Describe), Is.EqualTo(new[] { "Out", "Winner" }));
            Assert.That(end.Text, Does.StartWith("Player 2 wins with "));
        }

        // ---------------------------------------------------------------- Layout

        [Test]
        public void TheOpponentsAreAcrossTheTopInTurnOrder([Range(2, 4)] int players)
        {
            var layout = new TableLayout(new TableView(new TestGame(players).State, TableGame.You), 15);
            Assert.That(layout.Seats.Select(s => s.PlayerId), Is.EqualTo(Enumerable.Range(0, players)));
            for (var i = 2; i < players; i++) Assert.That(layout.Seats[i].Left, Is.GreaterThan(layout.Seats[i - 1].Right));
            Assert.That(layout.Seats.Skip(1).Select(s => s.LabelZ), Is.All.GreaterThan(layout.Seats[0].LabelZ));
        }

        [Test]
        public void YourOwnCardsAreTheLargest()
        {
            var test = CreateMain();
            test.Put(0, TestGame.Bear, ZoneType.Hand);
            test.Put(0, TestGame.Bear);
            test.Put(1, TestGame.Bear);
            var layout = new TableLayout(new TableView(test.State, TableGame.You), 15);
            float ScaleOf(int seat, ZoneType zone) => layout.Cards.Single(c => c.Card.SeatId == seat && c.Card.Zone == zone).Scale;
            Assert.That(ScaleOf(0, ZoneType.Hand), Is.GreaterThan(ScaleOf(0, ZoneType.Battlefield)));
            Assert.That(ScaleOf(0, ZoneType.Battlefield), Is.GreaterThan(ScaleOf(1, ZoneType.Battlefield)));
        }

        [Test]
        public void TappedCardsInAFullRowStayWithTheirPlayer()
        {
            var test = CreateMain();
            for (var i = 0; i < 30; i++) test.Put(1, MockDecks.Creature("Creature " + i, "{G}", "Bear", 1 + i % 3, 2)).IsTapped = i < 29;
            CheckTable(new TableGame(test.Engine), 11);
        }

        [Test]
        public void ABotCanCounterYourSpellAndThenItIsYourTurnAgain()
        {
            var test = CreateMain();
            test.Put(1, MockDecks.BasicLand('U'));
            test.Put(1, MockDecks.BasicLand('U'));
            test.Put(1, TestCards.Counterspell, ZoneType.Hand);
            var giant = test.Put(0, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5), ZoneType.Hand);
            test.GiveMana(0, "CCCC");
            var game = new TableGame(test.Engine);
            Assert.That(game.Submit(new CastSpell(TableGame.You, giant.InstanceId)).Error, Is.Null);
            for (var i = 0; i < 50 && !game.IsWaitingForYou; i++) game.Tick(1);
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That((test.State.ActivePlayerId, game.Part), Is.EqualTo((TableGame.You, (TurnPart?)TurnPart.Main1)));
        }

        [Test]
        public void LookingAtOnePlayerGivesThemTheTableAndKeepsYourHand([Range(0, 2)] int seat)
        {
            var test = new TestGame(3);
            for (var i = 0; i < 3; i++)
            {
                test.Put(i, TestGame.Bear);
                test.Put(i, TestGame.Forest);
            }
            test.Put(0, TestGame.Bear, ZoneType.Hand);
            var view = new TableView(test.State, TableGame.You);
            var board = new TableLayout(view, 15);
            var close = new TableLayout(view, 15, seat);

            Assert.That(close.Seats[0].PlayerId, Is.EqualTo(seat));
            Assert.That(close.Seats.Select(s => s.PlayerId), Is.EquivalentTo(new[] { 0, 1, 2 }), "Everyone's life stays in view.");
            Assert.That(close.Cards.Where(c => c.Card.Zone == ZoneType.Battlefield).Select(c => c.Card.SeatId), Is.All.EqualTo(seat));
            Assert.That(close.Cards.Where(c => c.Card.Zone == ZoneType.Hand).Select(c => c.Card), Is.EquivalentTo(view.Seats[0].Hand));
            float Largest(TableLayout layout) => layout.Cards.Where(c => c.Card.Zone == ZoneType.Battlefield && c.Card.SeatId == seat).Max(c => c.Scale);
            Assert.That(Largest(close), Is.GreaterThan(Largest(board)));
            CheckRows(close);
        }

        [Test]
        public void EveryCardLiesInItsMarkedPlace([Values(null, 0, 1)] int? closeSeat)
        {
            var test = CreateMain();
            foreach (var zone in new[] { ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile })
            {
                test.Put(0, TestGame.Bear, zone);
                test.Put(1, TestGame.Bear, zone);
            }
            test.Put(0, TestGame.Bear, ZoneType.Hand);
            var layout = new TableLayout(new TableView(test.State, TableGame.You), 15, closeSeat);
            Assert.That(layout.Areas.Where(a => a.IsEmpty).Select(a => a.Area).Intersect(new[] { MatArea.Creatures, MatArea.Graveyard, MatArea.Exile }), Is.Empty);
            foreach (var place in layout.Cards)
            {
                Assert.That(layout.Areas.Any(a => !a.IsEmpty && a.PlayerId == place.Card.SeatId && a.Left <= place.X && a.Right >= place.X && a.Bottom <= place.Z && a.Top >= place.Z),
                    Is.True, $"{place.Card.Name} in {place.Card.Zone}");
            }
        }

        [Test]
        public void AHandThatYouMayLookAtIsAPileOfItsPlayer()
        {
            var test = CreateMain(3);
            var (bolt, bear) = (test.Put(1, TestCards.LightningBolt, ZoneType.Hand), test.Put(1, TestGame.Bear, ZoneType.Hand));
            test.Put(0, TestGame.Bear, ZoneType.Hand);
            TableLayout Lay(int? closeSeat = null, int viewer = 0) => new TableLayout(new TableView(test.State, viewer), 15, closeSeat);
            Assert.That(Lay().Cards.Count(c => c.Card.Zone == ZoneType.Hand), Is.EqualTo(1), "Nobody shows a hand.");

            test.Put(0, MockDecks.Card("Glasses", "{U}", "Enchantment", "Your opponents play with their hands revealed."));
            var game = new TableGame(test.Engine);
            foreach (var layout in new[] { Lay(), Lay(1) })
            {
                var place = layout.Cards.Single(c => c.Card.Zone == ZoneType.Hand && c.Card.SeatId == 1);
                Assert.That((place.Card.IsPile, place.Card.Count, place.Card.Name), Is.EqualTo((true, 2, "Lightning Bolt")));
                Assert.That(game.GetCards(place.Card).SelectMany(c => c.CardIds), Is.EqualTo(new[] { bolt.InstanceId, bear.InstanceId }));
                Assert.That(layout.Areas.Any(a => a.Area == MatArea.Hand && a.PlayerId == 1 && a.Left <= place.X && a.Right >= place.X && a.Bottom <= place.Z && a.Top >= place.Z), Is.True);
                Assert.That(layout.Cards.Count(c => c.Card.Zone == ZoneType.Hand && c.Card.SeatId == 0 && !c.Card.IsPile), Is.EqualTo(1), "Yours lies in front of you as always.");
                CheckRows(layout);
            }
            Assert.That(Lay(viewer: 1).Cards.Where(c => c.Card.Zone == ZoneType.Hand).Select(c => c.Card.SeatId), Is.All.EqualTo(1), "They see only their own cards.");
            var seat = game.GetView().Seats[1];
            Assert.That((seat.FindPile(ZoneType.Hand).Count, seat.DescribePile(ZoneType.Hand, false).Text), Is.EqualTo((2, "P1's hand")));
            Assert.That(game.GetView().Seats[2].FindPile(ZoneType.Hand), Is.Null, "It is empty.");
        }

        [Test]
        public void TopCardsThatEverybodySeesLieOnTheTable([Range(0, 2)] int viewer)
        {
            var test = CreateMain(3);
            test.Put(1, RealCards.Real("Lantern of Insight"));
            var layout = new TableLayout(new TableView(test.State, viewer), 15);
            Assert.That(layout.Cards.Where(c => c.Card.Zone == ZoneType.Library && c.Card.IsFaceUp).Select(c => c.Card.SeatId), Is.EquivalentTo(new[] { 0, 1, 2 }));
            CheckRows(layout);
        }

        [Test]
        public void CardsOfOpponentsThatYouMayPlayAreOnTheTable()
        {
            var test = CreateMain(3);
            test.Put(0, RealCards.Real("Xanathar, Guild Kingpin"));
            test.Put(0, RealCards.Real("Sen Triplets"));
            test.AdvanceTo(TurnStep.Upkeep, 0);
            foreach (var card in test.Player(0).Hand.Concat(test.Player(1).Hand).ToList()) test.Engine.MoveCard(card, ZoneType.Exile);
            test.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            test.Put(1, TestGame.Bear, ZoneType.Hand);
            test.PutOnTop(2, TestCards.LightningBolt);
            // Two abilities, and each of them asks for an opponent.
            for (var i = 0; i < 10 && (test.State.PendingChoice != null || test.State.Stack.Count > 0); i++)
            {
                if (test.State.PendingChoice == null) test.ResolveStack();
                else if (test.State.PendingChoice.Type == ChoiceType.Target) test.Say(test.State.PendingChoice.Prompt.StartsWith("Sen") ? "P1" : "P2");
                else test.Choose(0);
            }
            test.Put(0, MockDecks.BasicLand('R'));
            var game = new TableGame(test.Engine);
            WaitForYou(game);
            var guest = new RemoteTable(new TableReceiver().Read(new MessageReader(new TableSender(game, 0).Write())), _ => { });
            foreach (var table in new Table[] { game, guest })
            {
                var layout = new TableLayout(table.GetView(), 15);
                var hand = layout.Cards.Single(c => c.Card.Zone == ZoneType.Hand && c.Card.SeatId == 1).Card;
                Assert.That(table.GetActions(hand).Select(a => a.Text), Is.EqualTo(new[] { "Cast Lightning Bolt {R}" }), "The pile glows.");
                Assert.That(table.GetCards(hand).Select(c => (c.Name, table.GetActions(c).Count)), Is.EqualTo(new[] { ("Lightning Bolt", 1), ("Bear", 0) }));
                var library = layout.Cards.Single(c => c.Card.Zone == ZoneType.Library && c.Card.SeatId == 2).Card;
                Assert.That((library.Name, library.Count, table.GetActions(library).Count), Is.EqualTo(("Lightning Bolt", test.Player(2).Library.Count, 1)));
                Assert.That(layout.Cards.Any(c => c.Card.Zone == ZoneType.Library && c.Card.SeatId == 1), Is.False, "Nothing is to be seen there.");
            }
            Assert.That(game.Submit(game.GetActions(game.GetView().Seats[1].OpenHand).Single()).Error, Is.Null);
        }

        [Test]
        public void TheFreeViewStaysOnTheTable()
        {
            var camera = new TableCamera();
            camera.MoveBy(5, 5, 15);
            Assert.That((camera.X, camera.Z), Is.EqualTo((0f, 0f)), "Only the free view can be moved.");

            for (var i = 0; i < 20; i++) camera.ZoomAt(3, -2, 1.2f, 15);
            Assert.That(camera.Mode, Is.EqualTo(TableCameraMode.Free));
            camera.MoveBy(100, -100, 15);
            for (var i = 0; i < 100; i++) camera.Tick(0.1f);
            Assert.That(camera.Zoom, Is.EqualTo(TableCamera.MaximumZoom));
            Assert.That(camera.X + 15 / camera.Zoom / 2, Is.EqualTo(7.5f).Within(0.001f));
            Assert.That(camera.Z - TableLayout.TableDepth / camera.Zoom / 2, Is.EqualTo(-TableLayout.TableDepth / 2).Within(0.001f));

            for (var i = 0; i < 20; i++) camera.ZoomAt(0, 0, 0.8f, 15);
            for (var i = 0; i < 100; i++) camera.Tick(0.1f);
            Assert.That(camera.Mode, Is.EqualTo(TableCameraMode.Board));
            Assert.That((camera.X, camera.Z, camera.Zoom), Is.EqualTo((0f, 0f, 1f)));
            Assert.That(camera.Tick(0.1f), Is.False);
        }

        [Test]
        public void ZoomingKeepsThePlaceUnderTheMouse()
        {
            var camera = new TableCamera();
            camera.ZoomAt(2, 1, 2, 15);
            for (var i = 0; i < 100; i++) camera.Tick(0.1f);
            Assert.That((2 - camera.X) * camera.Zoom, Is.EqualTo(2).Within(0.001f));
            Assert.That((1 - camera.Z) * camera.Zoom, Is.EqualTo(1).Within(0.001f));
        }

        [Test]
        public void NoCreatureLiesUnderWhatIsAboutToHappen([Range(2, 4)] int players, [Values(1, 8, 25)] int creatures)
        {
            var test = new TestGame(players);
            test.Main(0);
            for (var i = 0; i < creatures; i++) test.Put(0, MockDecks.Creature("Creature " + i, "{G}", "Bear", 1, 1));
            var free = new TableLayout(new TableView(test.State, TableGame.You), 16);
            var giant = test.Put(0, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5), ZoneType.Hand);
            test.GiveMana(0, "CCCC");
            Assert.That(test.Engine.SubmitAction(new CastSpell(TableGame.You, giant.InstanceId)).Error, Is.Null);

            var view = new TableView(test.State, TableGame.You);
            var layout = new TableLayout(view, 16);
            var spell = layout.Cards.Single(c => view.Stack.Contains(c.Card));
            Assert.That(spell.X - spell.Width / 2, Is.GreaterThanOrEqualTo(layout.CalloutRight));
            var row = layout.Cards.Where(c => c.Card.SeatId == 0 && c.Card.Zone == ZoneType.Battlefield).ToList();
            Assert.That(row, Has.Count.EqualTo(creatures));
            Assert.That(row.Max(c => c.X + c.Width / 2), Is.LessThan(layout.CalloutLeft + 0.001f));
            foreach (var card in row.Concat(free.Cards)) Assert.That(card.VisibleWidth, Is.GreaterThan(card.Width / 2));
            if (creatures <= 8) Assert.That(free.Cards.Where(c => c.Card.Zone == ZoneType.Battlefield).Min(c => c.Scale), Is.GreaterThanOrEqualTo(2));
            CheckRows(layout);
        }

        [Test]
        public void EveryCreatureOfAnOpponentCanBeReadInFull([Range(2, 4)] int players, [Values(5, 15, 24)] int creatures)
        {
            var test = new TestGame(players);
            for (var player = 1; player < players; player++)
            {
                for (var i = 0; i < creatures; i++) test.Put(player, MockDecks.Creature("Creature " + i, "{G}", "Bear", 1, 1));
            }
            var layout = new TableLayout(new TableView(test.State, TableGame.You), 17.5f);
            foreach (var card in layout.Cards.Where(c => c.Card.SeatId > 0 && c.Card.Zone == ZoneType.Battlefield)) Assert.That(card.VisibleWidth, Is.EqualTo(card.Width).Within(0.01f));
            CheckRows(layout);
        }

        [TestCase(7)]
        [TestCase(12)]
        [TestCase(16)]
        public void TheCostsInYourHandCanBeSeen(int cards)
        {
            var test = CreateMain();
            for (var i = 0; i < cards; i++) test.Put(0, TestGame.Bear, ZoneType.Hand);
            var hand = new TableLayout(new TableView(test.State, TableGame.You), 15).Cards.Where(c => c.Card.Zone == ZoneType.Hand).ToList();
            foreach (var card in hand) Assert.That(card.VisibleWidth, Is.EqualTo(card.Width).Within(0.01f));
        }

        [Test]
        public void YouCanUseAnAbilityOfAnOpponentsCardThatIsForEverybody()
        {
            var test = CreateMain();
            var arbiter = test.Put(1, RealCards.Real("Leonin Arbiter"));
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
            var game = WaitForYou(new TableGame(test.Engine));
            var action = game.GetActions(Find(game, arbiter)).Single();
            Assert.That(action.Text, Does.Contain("ignore"));
            Assert.That(game.Submit(action).Error, Is.Null);
            Assert.That(test.Player(0).Battlefield.All(c => c.IsTapped), Is.True);
            Assert.That(game.GetActions(Find(game, arbiter)).Count, Is.EqualTo(0));
        }

        [Test]
        public void ABlockedCreatureThatMayHitThePlayerAsksForIt()
        {
            var test = new TestGame(2, options: new GameOptions()).Main();
            foreach (var player in test.State.Players) Empty(player);
            var bear = test.Put(0, TestGame.Bear);
            var wall = test.Put(1, MockDecks.Creature("Wall", "{W}", "Wall", 0, 9));
            test.Resolve(0, RealCards.Real("Indomitable Might"), "GGGG", TestGame.On(bear));
            test.Fight(bear, GameTarget.Player(1), wall);
            test.PassAround();
            var game = WaitForYou(new TableGame(test.Engine));
            Assert.That(game.Prompt, Is.EqualTo("Bear is blocked, but may deal its 5 damage as though it was not. Who gets it?"));
            Assert.That(game.Explanation, Does.Contain("the blockers get none of it"));
            var question = game.GetQuestion();
            var answer = question.Others.Single(a => a.Text == "Bear deals 5 to P1");
            Assert.That(game.Submit(answer).Error, Is.Null);
            Assert.That(test.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void CommanderDamageIsNamedFirstAndShort()
        {
            var test = CreateMain();
            var commander = test.Put(0, MockDecks.Creature("Krenko, Mob Boss", "{4}", "Goblin", 5, 5), isCommander: true);
            test.Attack((commander, GameTarget.Player(1)));
            test.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(new TableView(test.State, TableGame.You).Seats[1].Details, Is.EqualTo("5 damage from Krenko"));
        }

        [Test]
        public void TheNumbersOfSeveralCommandersComeBeforeTheirNames()
        {
            var test = CreateMain();
            var first = test.Put(0, MockDecks.Creature("Krenko, Mob Boss", "{4}", "Goblin", 5, 5), isCommander: true);
            var second = test.Put(0, MockDecks.Creature("Kodama of the North Tree", "{4}", "Spirit", 6, 4), isCommander: true);
            test.Attack((first, GameTarget.Player(1)), (second, GameTarget.Player(1)));
            test.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(new TableView(test.State, TableGame.You).Seats[1].Details, Is.EqualTo("6 / 5 damage from Kodama / Krenko"));
        }

        /// <summary>The label of an opponent has room for about 60 letters with 1920 x 1080 pixels.</summary>
        [Test]
        public void PoisonAndTwoCommandersWithLongNamesFitTheLabel()
        {
            var test = CreateMain();
            var first = test.Put(0, MockDecks.Creature("Captain Lannery Storm", "{4}", "Pirate", 6, 5), isCommander: true);
            var second = test.Put(0, MockDecks.Creature("Commodore Guff", "{4}", "Human", 5, 4), isCommander: true);
            test.Attack((first, GameTarget.Player(1)), (second, GameTarget.Player(1)));
            test.AdvanceTo(TurnStep.EndOfCombat);
            test.Player(1).PoisonCounters = 5;
            var details = new TableView(test.State, TableGame.You).Seats[1].Details;
            Assert.That(details, Is.EqualTo("Poison 5, 6 / 5 damage from Captain\u2026 / Commodore\u2026"));
            Assert.That(details.Length, Is.LessThan(60));
        }

        /// <summary>Plays whole games through the table, as an impatient person without a plan would.</summary>
        [Test]
        public void AWholeGameCanBePlayedAtTheTable([Range(2, 4)] int players)
        {
            var game = new TableGame(players, MockDecks.CreateSeats(players));
            var random = new Random(players);
            var most = 0;
            var decisions = 0;
            for (var i = 0; i < 6000 && !game.IsOver; i++)
            {
                if (i % 5 == 0) CheckTable(game, 11 + random.Next(10));
                most = Math.Max(most, game.State.Battlefield.Count());
                if (!game.IsWaitingForYou && (!game.IsResponding || random.Next(4) > 0))
                {
                    game.Tick(1);
                    continue;
                }

                decisions++;
                var cards = AllCards(game.GetView()).ToList();
                foreach (var card in cards.Where(game.CanPick).Where(_ => random.Next(2) == 0)) game.Pick(card);
                while (game.Picks?.Undecided.Count > 0)
                {
                    var creature = game.Picks.Undecided[0];
                    var options = game.GetCombatOptions();
                    game.Picks.Choose(options[random.Next(options.Count)].Target);
                    if (random.Next(20) == 0 && game.Picks.Undecided.Contains(creature)) game.Picks.Pick(creature);
                }
                var actions = game.GetActions().Concat(cards.SelectMany(game.GetActions)).Where(a => !a.IsQuiet).ToList();
                if (game.IsWaitingForYou) Assert.That(actions.Count > 0 || game.MainButton != null, Is.True, "There is no way on: " + game.Prompt);
                var button = random.Next(6) == 0 ? game.SecondButton ?? game.MainButton : game.MainButton;
                if (actions.Count > 0 && (button == null || random.Next(3) > 0)) Assert.That(game.Submit(actions[random.Next(actions.Count)].Action).Error, Is.Null);
                else if (button != null && !button.Press().IsAccepted)
                {
                    // Picked blocks can be wrong together, for example a single creature against menace.
                    game.Picks.StartOver();
                    Assert.That(game.MainButton.Press().Error, Is.Null);
                }
            }
            Assert.That(decisions, Is.GreaterThan(20));
            Assert.That(most, Is.GreaterThan(players * 3), "The game should get far enough to fill the table.");
        }

        private static void CheckTable(TableGame game, float width)
        {
            var view = game.GetView();
            var state = game.State;
            Assert.That(view.Seats.Skip(1).SelectMany(s => s.Hand).Any(c => c.IsFaceUp), Is.False);

            var hidden = new HashSet<int>(state.Players.SelectMany(p => p.PlayerId == TableGame.You ? p.Library : p.Library.Concat(p.Hand)).Select(c => c.InstanceId));
            var shown = AllCards(view).SelectMany(c => c.CardIds).ToList();
            Assert.That(shown.Any(hidden.Contains), Is.False, "A hidden card is on show.");
            Assert.That(shown, Is.Unique);
            var stackCards = state.Stack.Where(i => i.Kind == StackItemKind.Spell).Count(i => state.TryGetCard(i.SourceCardId, out _));
            Assert.That(shown, Has.Count.EqualTo(stackCards + state.Players.Sum(p => p.Battlefield.Count + p.Graveyard.Count + p.Exile.Count + p.CommandZone.Count +
                (p.PlayerId == TableGame.You ? p.Hand.Count : 0))), "Every open card is on the table once.");

            var layout = new TableLayout(view, width);
            Assert.That(layout.Cards.Select(c => c.Card), Is.EquivalentTo(AllCards(view).Where(c => c.IsFaceUp || c.SeatId == TableGame.You)));
            foreach (var place in layout.Cards)
            {
                if (Math.Abs(place.X) + place.Width / 2 > layout.Width / 2 + 0.001f) Assert.Fail($"{place.Card.Name} hangs over the side.");
                if (Math.Abs(place.Z) + place.Depth / 2 > TableLayout.TableDepth / 2) Assert.Fail($"{place.Card.Name} hangs over the edge.");
                if (view.Stack.Contains(place.Card)) continue;
                var seat = layout.Seats.Single(s => s.PlayerId == place.Card.SeatId);
                if (place.X - place.Width / 2 < seat.Left - 0.001f || place.X + place.Width / 2 > seat.Right + 0.001f)
                {
                    Assert.Fail($"{place.Card.Name} lies with the wrong player.");
                }
            }
            CheckRows(layout);
        }

        private static void CheckRows(TableLayout layout)
        {
            // Rows must not cover each other. The depth of a tapped card is smaller, so this looks at the untapped size.
            // Spells on the stack, and the artifacts of an opponent, lie next to a row.
            foreach (var spell in layout.Cards.Where(c => c.Card.Zone == ZoneType.Stack))
            foreach (var card in layout.Cards.Where(c => c.Card.Zone != ZoneType.Stack))
            {
                var isBeside = Math.Abs(spell.X - card.X) >= (spell.Width + card.Width) / 2 - 0.001f;
                var isAbove = Math.Abs(spell.Z - card.Z) >= (spell.Scale + card.Scale) * TableLayout.CardDepth / 2 - 0.001f;
                Assert.That(isBeside || isAbove, $"{spell.Card.Name} covers {card.Card.Name}.");
            }
            var cards = layout.Cards.Where(c => c.Card.Zone != ZoneType.Stack).ToList();
            for (var i = 0; i < cards.Count; i++)
            for (var j = 0; j < i; j++)
            {
                var (a, b) = (cards[i], cards[j]);
                if (a.Z == b.Z) continue; // In one row they may overlap.
                var isBeside = Math.Abs(a.X - b.X) >= (a.Width + b.Width) / 2 - 0.001f;
                var isAbove = Math.Abs(a.Z - b.Z) >= (a.Scale + b.Scale) * TableLayout.CardDepth / 2 - 0.001f;
                if (!isBeside && !isAbove) Assert.Fail($"{a.Card.Name} covers {b.Card.Name}.");
            }
        }
    }
}

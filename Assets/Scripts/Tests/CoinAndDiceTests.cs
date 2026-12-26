using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Who calls a coin (705), and that everybody sees coins and dice, what they are for and what came of them.</summary>
    public sealed class CoinAndDiceTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        /// <summary>Attacks with a Bear while Impulsive Maneuvers is there, and stops at the call.</summary>
        private static (TestGame Game, CardInstance Bear) AttackWithBear(params string[] others)
        {
            var game = new TestGame(3) { AsksForCalls = true };
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Real("Impulsive Maneuvers"));
            foreach (var name in others) game.Put(0, Real(name));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((bear, GameTarget.Player(1)));
            game.ResolveStack();
            return (game, bear);
        }

        private static IReadOnlyList<TableEvent> Record(TestGame game, int viewer = 0)
        {
            var recorder = new TableEventRecorder(viewer);
            foreach (var e in game.Events) recorder.Listen(e, game.State);
            return recorder.Take();
        }

        private static List<string> Tell(TestGame game, int viewer = 0)
        {
            var story = new TableStory(viewer, id => "Bot " + id);
            story.Add(Record(game, viewer));
            return story.Lines.Select(l => l.Text).ToList();
        }

        // ---------------------------------------------------------------- Calling

        [Test]
        public void ThePlayerWhoFlipsCallsHeadsOrTails([Values(true, false)] bool callsHeads, [Values(true, false)] bool isHeads)
        {
            var (game, bear) = AttackWithBear();
            var question = game.State.PendingChoice;
            Assert.That((question.Type, question.PlayerId, question.Prompt), Is.EqualTo((ChoiceType.CoinCall, 0, "Impulsive Maneuvers: heads or tails? Call the coin for Bear.")));
            Assert.That(game.Options, Is.EqualTo(new[] { "Heads", "Tails" }));
            game.LoadDice(2, isHeads ? 1 : 2);
            game.Say(callsHeads ? "Heads" : "Tails");

            var flip = game.LastEvent<CoinFlipped>();
            Assert.That((flip.PlayerId, flip.Subject, flip.Coins.Single().IsHeads), Is.EqualTo((0, TestGame.On(bear), isHeads)));
            Assert.That((flip.CalledHeads.Value, flip.HasWon.Value), Is.EqualTo((callsHeads, callsHeads == isHeads)));
            Assert.That(game.State.FindNextDamage(bear).Value, Is.EqualTo(callsHeads == isHeads ? 2 : 0));
            var note = callsHeads == isHeads ? "next damage doubled" : "next damage prevented";
            Assert.That(new TableView(game.State, 1).Seats[0].FrontRow.Single().Notes, Has.Member(note));

            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(callsHeads == isHeads ? 36 : 40));
            Assert.That(new TableView(game.State, 1).Seats[0].FrontRow.Single().Notes, Has.None.StartsWith("next damage"));
        }

        [Test]
        public void WithKrarksThumbOneOfTwoCoinsIsIgnored()
        {
            var (game, _) = AttackWithBear("Krark's Thumb");
            game.LoadDice(2, 1, 2);
            game.Say("Tails");
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Impulsive Maneuvers: Krark's Thumb gives you one coin that wins and one that loses for Bear. Which one counts?"));
            game.Say("The one that wins");
            var flip = game.LastEvent<CoinFlipped>();
            Assert.That(flip.Coins.Select(c => (c.IsHeads, c.IsIgnored)), Is.EqualTo(new[] { (true, true), (false, false) }));
            Assert.That(flip.HasWon.Value, Is.True);
        }

        [Test]
        public void ACoinThatACardDecidesIsNotCalled()
        {
            // 705.3: an effect says that it comes up heads and is won.
            var (game, bear) = AttackWithBear("Edgar, King of Figaro");
            Assert.That(game.State.PendingChoice, Is.Null);
            var flip = game.LastEvent<CoinFlipped>();
            Assert.That((flip.CalledHeads == null, flip.HasWon.Value, flip.Coins.Single().IsHeads), Is.EqualTo((true, true, true)));
            Assert.That(game.State.FindNextDamage(bear).Value, Is.EqualTo(2));
        }

        [Test]
        public void NobodyCallsWhenACardOnlyAsksForHeadsOrTails()
        {
            // 705.2: nobody wins or loses such a flip.
            var game = new TestGame(2) { AsksForCalls = true }.Main();
            game.LoadDice(2, 1, 2, 1, 1);
            game.Resolve(0, Real("Mana Clash"), "R", GameTarget.Player(1));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 39)));
            Assert.That(game.Events.OfType<CoinFlipped>().Select(f => (f.PlayerId, f.Coins.Single().IsHeads, f.CalledHeads == null, f.HasWon == null)),
                Is.EqualTo(new[] { (0, true, true, true), (1, false, true, true), (0, true, true, true), (1, true, true, true) }));
        }

        [Test]
        public void HeadsCanBeCalledForTheRestOfTheTurn()
        {
            var test = new TestGame(2) { AsksForCalls = true };
            var bears = Enumerable.Range(0, 4).Select(_ => test.Put(0, TestGame.Bear)).ToList();
            test.Put(0, Real("Impulsive Maneuvers"));
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var table = new TableGame(test.Engine);
            table.Submit(new DeclareAttackers(0, bears.Select(b => new AttackDeclaration(b.InstanceId, GameTarget.Player(1))).ToArray()));
            void Wait()
            {
                for (var i = 0; i < 400 && table.GetQuestion() == null && test.Events.OfType<CoinFlipped>().Count() < 4; i++)
                {
                    if (table.MainButton?.Text == "Any Order") table.MainButton.Press();
                    table.Tick(0.1f);
                }
            }
            Wait();
            if (table.MainButton?.Text == "Any Order") table.MainButton.Press();
            Wait();
            Assert.That(test.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CoinCall));
            Assert.That(table.MainButton, Is.Null, "Whoever sees a coin for the first time chooses a side.");
            table.Submit(new ResolveChoice(0, test.State.PendingChoice.Id, 1));
            Wait();
            Assert.That(table.MainButton.Text, Is.EqualTo("Heads All Turn"));
            table.MainButton.Press();
            Wait();
            Assert.That(test.Events.OfType<CoinFlipped>().Select(f => f.CalledHeads.Value), Is.EqualTo(new[] { false, true, true, true }));
        }

        // ---------------------------------------------------------------- What everybody sees

        [Test]
        public void EverybodyIsToldAboutACoin()
        {
            var (game, _) = AttackWithBear();
            game.LoadDice(2, 2);
            game.Say("Heads");
            Assert.That(Tell(game), Has.Member("You call heads for Impulsive Maneuvers (Bear): Tails. You lose the flip"));
            Assert.That(Tell(game, 1), Has.Member("Bot 0 calls heads for Impulsive Maneuvers (Bear): Tails. Bot 0 loses the flip"));
            var seen = Record(game, 2).Single(e => e.Kind == TableEventKind.Chance);
            Assert.That((seen.Card.Name, seen.TargetCard.Name, seen.Chance.IsHeads, seen.Chance.Short), Is.EqualTo(("Impulsive Maneuvers", "Bear", false, "Lost")));
        }

        [Test]
        public void EverybodyIsToldAboutDice()
        {
            var game = new TestGame(2);
            var bear = game.Put(0, TestGame.Bear);
            var delina = game.Put(0, Real("Delina, Wild Mage"));
            game.Put(0, MockDecks.Creature("Pixie Guide", "{1}{U}", "Faerie", 1, 3, "Flying\nGrant an Advantage — If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll."));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((delina, GameTarget.Player(1)));
            game.Say("Bear");
            game.LoadDice(20, 3, 12);
            game.ResolveStack();
            var roll = game.LastEvent<DiceRolled>();
            Assert.That((roll.Sides, roll.Subject, roll.Results.Single()), Is.EqualTo((20, TestGame.On(bear), 12)));
            Assert.That(roll.Dice.Select(d => (d.Number, d.IsIgnored)), Is.EquivalentTo(new[] { (3, true), (12, false) }));
            Assert.That(Tell(game, 1), Has.Member("Bot 0 rolls 2 dice with 20 sides for Delina, Wild Mage (Bear): 12"));
        }

        [Test]
        public void WhatIsAddedToADieIsShown()
        {
            var one = new TableEvent(TableEventKind.Chance, 0) { Chance = new TableChance(20, new[] { new ChancePiece(14, false) }, new[] { 17 }) };
            Assert.That(TableChance.DescribeResult(new[] { one }, (_, verb) => verb), Is.EqualTo("14 + 3 = 17"));
        }

        [Test]
        public void TheGameWaitsUntilTheCoinWasSeen()
        {
            var (game, bear) = AttackWithBear();
            TableLayout Lay() => new TableLayout(new TableView(game.State, 0), 14);
            var motion = new TableMotion();
            motion.Show(Lay(), new TableEvent[0]);
            game.Events.Clear();
            game.LoadDice(2, 1);
            game.Say("Heads");
            motion.Show(Lay(), Record(game));
            Assert.That((motion.IsBusy, motion.IsBeforeHit, motion.Chance.Count, motion.ChancePart), Is.EqualTo((true, true, 1, 0f)));
            for (var i = 0; i < 10; i++) motion.Tick(0.1f);
            Assert.That((motion.IsBusy, motion.ChancePart), Is.EqualTo((true, 1f)), "It lies there and can be read.");
            for (var i = 0; i < 15; i++) motion.Tick(0.1f);
            Assert.That((motion.IsBusy, motion.Chance == null), Is.EqualTo((false, true)));
            Assert.That(motion.Flashes.Single(f => f.Part != null).Text, Is.EqualTo("Won"), "Above the Bear.");
            for (var i = 0; i < 15; i++) motion.Tick(0.1f);
            Assert.That(motion.Flashes, Is.Empty);
        }

        [Test]
        public void WithoutAnimationsNothingWaits()
        {
            var (game, _) = AttackWithBear();
            var motion = new TableMotion { Speed = 0 };
            motion.Show(new TableLayout(new TableView(game.State, 0), 14), new TableEvent[0]);
            game.Say("Heads");
            motion.Show(new TableLayout(new TableView(game.State, 0), 14), Record(game));
            Assert.That((motion.IsBusy, motion.Chance == null), Is.EqualTo((false, true)));
        }
    }
}

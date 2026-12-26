using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Players must always be able to see whom the game waits for, why they are asked something, and why a card is not what is
    /// printed on it. The same has to be true for the host and for a guest.
    /// </summary>
    public sealed class ClarityTests
    {
        private static IReadOnlyList<string> Why(TestGame game, CardInstance card, int viewerId = 0) => CardReasons.Get(game.State, card, viewerId);

        // ---------------------------------------------------------------- Why a card has changed

        [Test]
        public void CountersOfAnyKindAreAReasonForOtherNumbers()
        {
            var game = new TestGame().Main();
            var wall = game.Put(0, RulesText.Creature(0, 5, "{0}: Put a -0/-1 counter on this creature."));
            game.Use(0, wall, "-0");
            game.ResolveStack();
            Assert.That(CardReasons.Get(game.State, wall, 0), Is.EqualTo(new[] { "0/4 now, and 0/5 on the card:", "-0/-1 from counters" }));
        }

        [Test]
        public void ACardThatIsWhatItSaysNeedsNoReason()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            Assert.That(Why(game, bear), Is.Empty);
            Assert.That(CardReasons.GetStatsTrend(bear), Is.Zero);
        }

        [Test]
        public void EverythingThatChangesTheNumbersIsNamed()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Put(0, Real("Glorious Anthem"));
            game.Resolve(0, RulesText.Instant("Put two +1/+1 counters on target creature."), "{G}", On(bear));
            Assert.That(Why(game, bear), Is.EqualTo(new[] { "5/5 now, and 2/2 on the card:", "+1/+1 from Glorious Anthem", "+2/+2 from counters" }));
            Assert.That(CardReasons.GetStatsTrend(bear), Is.EqualTo(1));
        }

        [Test]
        public void ASpellThatIsOverIsNamedWithItsEnd()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spell = game.Resolve(0, RulesText.Instant("Target creature gets +3/+3 and gains trample until end of turn."), "{G}", On(bear));
            Assert.That(Why(game, bear).Last(), Is.EqualTo($"Trample, +3/+3 from {spell.Name}, until end of turn"));
        }

        [Test]
        public void ALineThatDoesNothingIsSaid()
        {
            var game = new TestGame().Main();
            var odd = game.Put(0, MockDecks.Card("Odd One", "{G}", "Creature — Elf", "Players can't sing during combat.", 1, 1));
            Assert.That(Why(game, odd), Is.EqualTo(new[] { "Does nothing in this game yet: \"Players can't sing during combat.\"" }));
        }

        // ---------------------------------------------------------------- Questions

        private static IReadOnlyDictionary<int, TableGame> Share(TestGame game) =>
            TableGame.CreateShared(game.Engine, new Dictionary<int, TablePace> { [0] = new TablePace(), [1] = new TablePace() });

        [Test]
        public void AQuestionSaysWhichAbilityAsksAndExplainsItsWords()
        {
            var game = new TestGame(2).Main();
            game.PutOnTop(0, Forest);
            var theater = game.Put(0, MockDecks.Card("Quiet Theater", "", "Land", "When this land enters, surveil 1."), ZoneType.Hand);
            var tables = Share(game);
            tables[0].Submit(new PlayLand(0, theater.InstanceId));
            for (var i = 0; i < 50 && game.State.Decision != DecisionType.Choice; i++) foreach (var table in tables.Values) table.Tick(1);

            Assert.That(tables[0].Explanation, Does.StartWith("The card says: \"When Quiet Theater enters, surveil 1.\"").And.Contain("Surveil: Look at that many cards"));
            Assert.That(tables[1].WaitingFor, Is.EqualTo("P0 makes a choice for Quiet Theater"));
            Assert.That(tables[1].Prompt + tables[1].Explanation, Does.Not.Contain("Forest"), "Only one player looks at the card.");
        }

        [Test]
        public void AVoteShowsTheTextOfTheCardToTheEnd()
        {
            var game = new TestGame(2).Main();
            game.Cast(0, RealCards.Real("Magister of Worth"), "WBCCCC");
            var tables = Share(game);
            for (var i = 0; i < 50 && game.State.Decision != DecisionType.Choice; i++) foreach (var table in tables.Values) table.Tick(1);
            Assert.That(tables[0].Explanation, Does.Contain("destroy all creatures other than this creature.\"").Or.Contain("destroy all creatures other than Magister of Worth.\""));
        }

        [Test]
        public void EverybodyReadsWhoHasToBlock()
        {
            var game = new TestGame(2);
            var bear = game.Put(0, Bear);
            game.Put(1, Bear);
            game.Main();
            var tables = Share(game);
            game.Attack((bear, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            Assert.That((tables[0].WaitingFor, tables[1].WaitingFor), Is.EqualTo(("P1 chooses what to block with", (string)null)));
        }

        // ---------------------------------------------------------------- What happened

        private static IReadOnlyList<string> Tell(TestGame game)
        {
            var recorder = new TableEventRecorder(0);
            foreach (var e in game.Events) recorder.Listen(e, game.State);
            var story = new TableStory(0, id => "P" + id);
            story.Add(recorder.Take());
            return story.Lines.Select(l => l.Text).ToList();
        }

        [Test]
        public void TheStorySaysWhatATriggerDoesAndWhoTakesWhat()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, MockDecks.Card("Rosa, the Baker", "{G}", "Creature — Elf", "When Rosa, the Baker enters, you gain 3 life.", 1, 1), "{G}");
            game.ResolveStack();
            game.Resolve(0, RulesText.Sorcery("Gain control of target creature until end of turn."), "{G}", On(bear));
            game.Resolve(0, RulesText.Instant("Put two +1/+1 counters on target creature."), "{G}", On(bear));
            Assert.That(Tell(game), Has.Member("Rosa, the Baker triggers: you gain 3 life").And.Member("You take control of Bear").And.Member("Bear gets 2 +1/+1 counters"));
        }

        [Test]
        public void EverybodyIsToldWhichModesWereChosen()
        {
            // 601.2b: "If the spell is modal, the player announces the mode choice."
            const string damage = "Boros Charm deals 4 damage to target player or planeswalker";
            var game = new TestGame(2).Main();
            var charm = game.Put(0, RealCards.Real("Boros Charm"), ZoneType.Hand);
            game.GiveMana(0, "RW");
            game.Submit(new CastSpell(0, charm.InstanceId, targets: new[] { GameTarget.Player(1) }, modes: new[] { 0 }));
            Assert.That(game.Engine.Log.Last(), Is.EqualTo($"P0 casts Boros Charm targeting P1: {damage}."));
            var tables = Share(game);
            Assert.That(tables[1].GetView().StackItems.Single().Text, Is.EqualTo($"Boros Charm on you: {damage}."));
            Assert.That(Tell(game), Has.Member($"You cast Boros Charm on P1: {damage}"));
        }

        [Test]
        public void TheSameModeIsNamedOnce()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            var confluence = game.Put(0, RealCards.Real("Mystic Confluence"), ZoneType.Hand);
            game.GiveMana(0, "UUCCC");
            game.Submit(new CastSpell(0, confluence.InstanceId, targets: new[] { On(bear) }, modes: new[] { 1, 2, 2 }));
            Assert.That(game.State.Stack.Single().DescribeModes(), Is.EqualTo("Return target creature to its owner's hand. Draw a card. (2 times)"));
        }

        [Test]
        public void WhatAnOpponentHasChosenIsTold()
        {
            var game = new TestGame(2).Main();
            game.Cast(0, RealCards.Real("Library of Lat-Nam"), "UCCCC");
            game.Choose(1);
            Assert.That(game.Engine.Log.Last(), Is.EqualTo("P0 casts Library of Lat-Nam. P1 has chosen: You search your library for a card, put that card into your hand, then shuffle."));
        }

        // ---------------------------------------------------------------- Whole games

        /// <summary>Two people and a bot, with cards that do all kinds of things.</summary>
        private static (GameEngine Engine, IReadOnlyDictionary<int, TableGame> Tables) CreateGame(int seed)
        {
            var random = new Random(seed);
            var cards = Names.Select(Real).ToList();
            var commanders = cards.Where(c => c.TypeLine.StartsWith("Legendary Creature", StringComparison.Ordinal)).ToList();
            var seats = new[] { "Hannah", "Greg", "Bot 1" }.Select(name => new PlayerSeat(name, new[] { commanders[random.Next(commanders.Count)] },
                Enumerable.Range(0, 60).Select(_ => cards[random.Next(cards.Count)]).Concat("WUBRG".SelectMany(c => Enumerable.Repeat(MockDecks.BasicLand(c), 8))))).ToList();
            var engine = new GameEngine(seed, seats);
            return (engine, TableGame.CreateShared(engine, new Dictionary<int, TablePace> { [0] = new TablePace { StopsEverywhere = seed % 3 == 0 }, [1] = new TablePace() }));
        }

        [Test]
        public void EveryMomentOfAGameIsClear([Range(1, 12)] int seed)
        {
            var (engine, tables) = CreateGame(seed);
            var state = engine.State;
            var random = new Random(seed);
            var bots = tables.Keys.ToDictionary(id => id, id => new BasicBot(id));
            var checkedVersion = -1;
            var decisions = 0;
            for (var i = 0; i < 2500 && !state.IsGameOver && decisions < 500; i++)
            {
                var id = state.DecisionPlayerId;
                if (!tables.TryGetValue(id, out var yours) || !yours.IsWaitingForYou)
                {
                    foreach (var table in tables.Values) table.Tick(1);
                    continue;
                }
                decisions++;
                if (state.Version != checkedVersion) foreach (var card in state.Battlefield) CheckReasons(state, card);
                checkedVersion = state.Version;
                CheckQuestion(state, yours);
                var others = tables[1 - id];
                if (!others.IsOver) CheckWaiting(state, others);

                var legal = LegalActionGenerator.GetLegalActions(state, id).Where(a => !(a is Concede)).ToList();
                if (!yours.Submit(random.Next(4) == 0 ? legal[random.Next(legal.Count)] : bots[id].Choose(state)).IsAccepted) yours.Submit(legal[0]);
            }
            Assert.That(decisions, Is.GreaterThan(30));
        }

        private static void CheckQuestion(GameState state, TableGame yours)
        {
            Assert.That(yours.WaitingFor, Is.Null, "The game does not wait for somebody else.");
            Assert.That(yours.Prompt, Does.Match("[.?!]$"), "It is a whole sentence.");
            Assert.That(yours.Explanation, Does.Not.Contain("..").And.Not.Contain("  "));
            foreach (var text in yours.GetActions().Select(a => a.Text).Concat(new[] { yours.Prompt, yours.Explanation }))
            {
                Assert.That(text, Does.Not.Contain("(#").And.Not.Contain("(s)").And.Not.Contain("player 0").And.Not.Contain("player 1").And.Not.Contain("~"), "Players do not know such words.");
            }
            foreach (var action in yours.GetActions()) Assert.That(action.Text, Is.Not.Empty);
            var details = yours.GetActions().Concat(yours.GetAllPlays()).Concat(yours.GetAllManaActions()).Where(a => a.Details != null).Select(a => a.Details).ToList();
            foreach (var one in details) Assert.That((one.Text + one.Meaning + one.Name + one.Cost).Length > 0 && one.Problem.Length == 0, Is.True, "It says something.");
            var closed = yours.GetAllClosedActions().SelectMany(c => c.Closed).Concat(yours.GetClosedAnswers()).ToList();
            foreach (var one in closed) Assert.That(one.Problem, Is.Not.Empty, one.Text);
            foreach (var text in details.Concat(closed).SelectMany(d => new[] { d.Name, d.Cost, d.Text, d.Meaning, d.Now, d.Problem }).Append(yours.Outcome))
            {
                Assert.That(text, Does.Not.Contain("~").And.Not.Contain("  ").And.Not.Contain("..").And.Not.Contain("{}"));
            }
            var question = yours.GetQuestion();
            Assert.That(question == null, Is.EqualTo(yours.GetActions().Count == 0));
            var shown = question?.Cards.Concat(question.Others).Select(a => a.Text) ?? new string[0];
            Assert.That(yours.GetActions().Select(a => a.Text).Except(shown), Is.Empty, "Every answer can be given.");
            Assert.That(yours.GetActions().Count > 0 || yours.MainButton != null || yours.Picks != null, Is.True, $"There is nothing to answer with: {yours.Prompt}");
        }

        private static void CheckWaiting(GameState state, TableGame others)
        {
            Assert.That(others.WaitingFor, Does.StartWith(state.GetPlayer(state.DecisionPlayerId).Name + " "));
            Assert.That(others.Prompt, Does.Contain(others.WaitingFor));
            if (state.Decision != DecisionType.Choice) return;
            // The answers may be cards that only the other player sees.
            var hidden = state.PendingChoice.Options.Where(o => o.CardId != null).Select(o => state.GetCard(o.CardId.Value))
                .Where(c => c.Zone == ZoneType.Hand || c.Zone == ZoneType.Library).Select(c => c.Name).ToList();
            var open = state.Cards.Where(c => c.Zone != ZoneType.Hand && c.Zone != ZoneType.Library).Select(c => c.Name)
                .Concat(state.Stack.Select(i => i.Name)).ToList(); // Such as a card with miracle, which has been revealed.
            foreach (var name in hidden.Except(open)) Assert.That(others.WaitingFor, Does.Not.Contain(name));
        }

        /// <summary>Adds up all that is told, and compares it with what the game says.</summary>
        private static void CheckReasons(GameState state, CardInstance card)
        {
            var told = CardReasons.Get(state, card, 0);
            var text = $"{card.Name}: {string.Join(" / ", told)}";
            foreach (var line in told) Assert.That(line, Does.Not.Match("player [0-9]|~"), text);

            var steps = LayerSystem.Explain(state, card);
            var counters = card.GetCounters(CounterType.PlusOnePlusOne) - card.GetCounters(CounterType.MinusOneMinusOne) + card.FindOtherStatCounters().Power;
            var sum = steps.Where(s => !s.SetsStats).Sum(s => s.After.Power - s.Before.Power);
            sum += state.Battlefield.Where(c => c.IsEquipment && c.AttachedToId == card.InstanceId).Sum(c => c.GetCounters(CounterType.Hone));
            var set = steps.LastOrDefault(s => s.SetsStats);
            var isCounted = card.Face.Behavior.Power != null;
            if (card.IsCreature && !isCounted) Assert.That((set?.After.Power ?? card.Face.Power) + sum + counters, Is.EqualTo(card.Power), text);
            if (card.IsCreature && (card.Power != card.Face.Power || card.Toughness != card.Face.Toughness))
            {
                Assert.That(told, Has.Some.StartsWith($"{card.Power}/{card.Toughness} now"), text);
                if (!isCounted && card.Face.Behavior.Toughness == null) Assert.That(told.Count, Is.GreaterThan(1), text);
            }
            foreach (var type in card.Effective.Types.Except(card.Face.Types)) Assert.That(text, Does.Contain(type));
            foreach (var keyword in card.Effective.Keywords.Where(k => Keyword.Simple.Contains(k) || Keyword.IsLandwalk(k)).Except(card.Face.Behavior.Keywords, StringComparer.OrdinalIgnoreCase))
            {
                Assert.That(text.ToLowerInvariant(), Does.Contain(keyword.ToLowerInvariant()));
            }
            if (card.ControllerId != card.OwnerId) Assert.That(text, Does.Contain("control it").Or.Contain("controls it"));
        }

        // ---------------------------------------------------------------- Online

        [Test]
        public void AGuestReadsTheSameAsAtTheHostsTable()
        {
            // Which cards meet in one random game changes with every new card, so all games together have to show each kind of text.
            var games = Enumerable.Range(21, 6).Select(ReadAsAGuest).ToList();
            Assert.That((games.Any(g => g.Reasons > 0), games.Any(g => g.Explanations > 0), games.Any(g => g.Waits > 0)), Is.EqualTo((true, true, true)));
        }

        private static string Describe(TableAction action) => action.Details is ActionDetails d ? $"{action.Text}|{d.Name}|{d.Cost}|{d.Text}|{d.Meaning}|{d.Now}|{d.Targets.Count}" : action.Text;

        private static (int Reasons, int Explanations, int Waits) ReadAsAGuest(int seed)
        {
            var (engine, tables) = CreateGame(seed);
            var state = engine.State;
            var bots = tables.Keys.ToDictionary(id => id, id => new BasicBot(id));
            var guest = tables[1];
            var sender = new TableSender(guest, 1);
            var receiver = new TableReceiver();
            RemoteTable remote = null;
            var seen = (Reasons: 0, Explanations: 0, Waits: 0);
            for (var i = 0; i < 1500 && !state.IsGameOver; i++)
            {
                if (sender.Write() is byte[] message)
                {
                    var reader = new MessageReader(message);
                    var news = receiver.Read(reader);
                    if (remote == null) remote = new RemoteTable(news, _ => { });
                    else remote.Receive(news);
                    Assert.That((remote.Explanation, remote.WaitingFor, remote.Prompt), Is.EqualTo((guest.Explanation, guest.WaitingFor, guest.Prompt)));
                    Assert.That((remote.Outcome, remote.WillLoseMana), Is.EqualTo((guest.Outcome, guest.WillLoseMana)));
                    Assert.That(remote.GetActions().Select(Describe), Is.EqualTo(guest.GetActions().Select(Describe)));
                    Assert.That(remote.GetClosedAnswers().Select(c => c.Text + c.Problem), Is.EqualTo(guest.GetClosedAnswers().Select(c => c.Text + c.Problem)));
                    Assert.That(remote.GetShownCards().Select(s => s.Card.Name + s.Note + s.IsAsked), Is.EqualTo(guest.GetShownCards().Select(s => s.Card.Name + s.Note + s.IsAsked)));
                    var here = remote.GetView().Seats.SelectMany(s => s.Battlefield).OrderBy(c => c.CardIds[0]).ToList();
                    var there = guest.GetView().Seats.SelectMany(s => s.Battlefield).OrderBy(c => c.CardIds[0]).ToList();
                    Assert.That(here.Select(c => string.Join("/", c.Reasons) + c.StatsTrend), Is.EqualTo(there.Select(c => string.Join("/", c.Reasons) + c.StatsTrend)));
                    seen.Reasons += here.Sum(c => c.Reasons.Count);
                    if (remote.Explanation.Length > 0) seen.Explanations++;
                    if (remote.WaitingFor != null) seen.Waits++;
                }
                var id = state.DecisionPlayerId;
                if (tables.TryGetValue(id, out var decider) && decider.IsWaitingForYou) decider.Submit(bots[id].Choose(state));
                else foreach (var table in tables.Values) table.Tick(1);
            }
            return seen;
        }
    }
}

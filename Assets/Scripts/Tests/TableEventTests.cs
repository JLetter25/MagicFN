using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What the table tells about a game, and how the cards move to their places.</summary>
    public sealed class TableEventTests
    {
        private static TableStory Tell(TestGame test, IEnumerable<GameEvent> events, int viewer = 0)
        {
            var story = new TableStory(viewer, id => id == viewer ? "You" : "Bot " + id);
            story.Add(Record(test, events, viewer));
            return story;
        }

        private static IReadOnlyList<TableEvent> Record(TestGame test, IEnumerable<GameEvent> events, int viewer = 0)
        {
            var recorder = new TableEventRecorder(viewer);
            foreach (var e in events) recorder.Listen(e, test.State);
            return recorder.Take();
        }

        [Test]
        public void DoubleStrikeIsStillOneCreature()
        {
            var test = new TestGame(2);
            var ace = test.Put(0, MockDecks.Card("Fencing Ace", "{1}{W}", "Creature — Human Soldier", "Double strike", 1, 1));
            test.Attack((ace, GameTarget.Player(1)));
            test.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text), Has.Member("Fencing Ace deals 2 damage to Bot 1"));
        }

        [Test]
        public void TheStoryTellsWhatPhasesOutAndIn()
        {
            var test = new TestGame(2).Main();
            for (var i = 0; i < 2; i++) test.Put(0, RealCards.Real("Breezekeeper"));
            test.Events.Clear();
            test.AdvanceTo(TurnStep.Upkeep, 1);
            test.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text), Has.Member("2 x Breezekeeper phase out"));
            Assert.That(new TableView(test.State, 1).Seats[0].Details, Does.Contain("Phased out: Breezekeeper / Breezekeeper"));
            test.Events.Clear();
            test.AdvanceTo(TurnStep.Upkeep, 1);
            test.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text), Has.Member("2 x Breezekeeper phase in"));
        }

        [Test]
        public void TheStoryTellsWhatACardTurnsInto()
        {
            var test = new TestGame(2).Main();
            var cards = new[] { "Dowsing Dagger", "Dowsing Dagger" }.Select(n => test.Put(0, RealTwoFacedCards.Real(n))).ToList();
            var vigilante = test.Put(0, RealCards.Real("Nantuko Vigilante"), ZoneType.Hand);
            test.GiveMana(0, "CCCGC");
            test.Submit(new CastSpell(0, vigilante.InstanceId, faceIndex: vigilante.PlayableFaces.Last()));
            test.ResolveStack();
            test.Events.Clear();
            foreach (var card in cards) ((IGameEffects)test.Engine).Transform(card.InstanceId);
            test.Use(0, vigilante, "morph cost");
            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text), Has.Member("2 x Dowsing Dagger become Lost Vale").And.Member("You turn Nantuko Vigilante face up"));
            Assert.That(Tell(test, test.Events, viewer: 1).Lines.Select(l => l.Text), Has.Member("Bot 0 turns Nantuko Vigilante face up"));
        }

        // ---------------------------------------------------------------- Hidden cards

        [Test]
        public void AFaceDownCreatureStaysUnknownWhenItPhasesOut()
        {
            var test = new TestGame(2).Main();
            var hydra = test.Put(0, RealCards.Real("Hooded Hydra"), ZoneType.Hand);
            test.GiveMana(0, "CCC");
            test.Submit(new CastSpell(0, hydra.InstanceId, faceIndex: hydra.PlayableFaces.Last()));
            test.ResolveStack();
            test.Events.Clear();
            ((IGameEffects)test.Engine).PhaseOut(new[] { hydra.InstanceId });
            test.Pass(); // Events arrive after an action.
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.PhasedOut));
            Assert.That(string.Join(" ", Tell(test, test.Events, viewer: 1).Lines.Select(l => l.Text)), Does.Contain("phases out").And.Not.Contain("Hydra"));
            Assert.That(new TableView(test.State, 1).Seats[0].Details, Does.Contain("Phased out: ").And.Not.Contain("Hydra"));
        }

        [Test]
        public void NobodyLearnsWhatAnotherPlayerDraws()
        {
            var test = new TestGame(3);
            test.AdvanceTo(TurnStep.PrecombatMain, 1);
            foreach (var viewer in new[] { 0, 1 })
            {
                var draws = Record(test, test.Events, viewer).Where(e => e.Kind == TableEventKind.CardMoved && e.ToZone == ZoneType.Hand).ToList();
                Assert.That(draws, Has.Count.GreaterThanOrEqualTo(22));
                Assert.That(draws.All(d => (d.Card != null) == (d.PlayerId == viewer)), Is.True);
            }
        }

        [Test]
        public void ACardExiledFaceDownStaysUnknown()
        {
            var test = new TestGame(2).Main();
            var card = test.Player(1).Library[0];
            test.Events.Clear();
            test.Engine.MoveCard(card, ZoneType.Exile);
            card.IsHidden = true;
            test.Pass(); // Events arrive after an action.
            var moved = Record(test, test.Events).Single(e => e.Kind == TableEventKind.CardMoved && e.ToZone == ZoneType.Exile);
            Assert.That(moved.Card, Is.Null);
        }

        [Test]
        public void OnlyItsOwnerKnowsAForetoldCard()
        {
            var test = new TestGame(2).Main();
            var card = test.Put(0, RealCards.Real("Saw It Coming"), ZoneType.Hand);
            test.GiveMana(0, "CC");
            var lines = test.Engine.Log.Count;
            test.Events.Clear();
            test.Use(0, card, "Foretell");

            Assert.That(test.Engine.Log.Skip(lines), Is.EqualTo(new[] { "P0 exiles a card from their hand face down." }));
            Assert.That(Record(test, test.Events, 0).Single(e => e.ToZone == ZoneType.Exile).Card.Name, Is.EqualTo("Saw It Coming"));
            Assert.That(Record(test, test.Events, 1).Where(e => e.Card != null || e.Text.Length > 0), Is.Empty);

            var own = new TableView(test.State, 0).Seats[0];
            Assert.That((own.Exile.Name, own.Exile.Notes.Single()), Is.EqualTo(("Saw It Coming", "face down for others")));
            var others = new TableView(test.State, 1).Seats[0];
            Assert.That((others.Exile.IsFaceUp, others.Exile.Count, others.Exile.Name), Is.EqualTo((false, 1, "")));
        }

        /// <summary>Nothing that comes out of whole games may name a card that the viewer cannot know.</summary>
        [Test]
        public void EventsOfWholeGamesGiveNothingAway([Range(2, 4)] int players)
        {
            var engine = new GameEngine(40 + players, MockDecks.CreateSeats(players));
            var recorders = Enumerable.Range(0, players).Select(i => new TableEventRecorder(i)).ToList();
            engine.EventRaised += e => recorders.ForEach(r => r.Listen(e, engine.State));
            var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
            var stories = Enumerable.Range(0, players).Select(i => new TableStory(i, id => "P" + id)).ToList();
            engine.Start();
            for (var i = 0; i < 20000 && !engine.State.IsGameOver; i++)
            {
                engine.SubmitAction(bots[engine.State.DecisionPlayerId].Choose(engine.State));
                for (var viewer = 0; viewer < players; viewer++)
                {
                    var events = recorders[viewer].Take();
                    Assert.That(events.Any(e => e.Card != null && e.PlayerId != viewer && e.FromZone == ZoneType.Library && e.ToZone == ZoneType.Hand && e.Kind == TableEventKind.CardMoved), Is.False);
                    stories[viewer].Add(events);
                }
            }
            Assert.That(engine.State.IsGameOver, Is.True);
            foreach (var line in stories.SelectMany(s => s.Lines))
            {
                Assert.That(line.Text.Trim(), Is.EqualTo(line.Text).And.Not.Contains("  ").And.Not.Empty);
            }
        }

        // ---------------------------------------------------------------- The story

        [Test]
        public void AFightIsToldInAFewLines()
        {
            var test = new TestGame(3);
            var bear = test.Put(1, TestGame.Bear);
            var second = test.Put(1, TestGame.Bear);
            var wolf = test.Put(1, MockDecks.Creature("Wolf", "{G}", "Wolf", 1, 1));
            var wall = test.Put(0, MockDecks.Creature("Giant", "{4}", "Giant", 5, 5));
            test.AdvanceTo(TurnStep.DeclareAttackers, 1);
            test.Submit(new DeclareAttackers(1, new[] { bear, second, wolf }.Select(c => new AttackDeclaration(c.InstanceId, GameTarget.Player(0))).ToArray()));
            test.AdvanceTo(TurnStep.DeclareBlockers);
            if (test.State.Decision == DecisionType.DeclareBlockers) test.Submit(new DeclareBlockers(0, new BlockDeclaration(wall.InstanceId, wolf.InstanceId)));
            test.AdvanceTo(TurnStep.PostcombatMain);

            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text).SkipWhile(l => l != "Bot 1's turn"), Is.EqualTo(new[]
            {
                "Bot 1's turn", "Bot 1 attacks you with 2 x Bear and Wolf", "Giant blocks Wolf", "2 x Bear deal 4 damage to you", "Wolf dies from damage"
            }));
        }

        [Test]
        public void LongListsAreCountedAndLosingIsToldInWords()
        {
            var test = new TestGame(2);
            var story = new TableStory(0, id => "Bot " + id);
            var attackers = new[] { "A", "B", "C", "D", "D", "E" }.Select(n => test.Put(1, MockDecks.Creature(n, "{G}", "Wolf", 1, 1))).ToList();
            story.Add(attackers.Select(c => new TableEvent(TableEventKind.Attack, 1) { Card = TableCard.FaceUp(test.State, 1, new[] { c }, 0), TargetPlayerId = 0 }).ToList());
            story.Add(new[] { new TableEvent(TableEventKind.PlayerOut, 0) { Text = "has no life left" }, new TableEvent(TableEventKind.PlayerOut, 1) { Text = "has no life left" } });
            Assert.That(story.Lines.Select(l => l.Text), Is.EqualTo(new[]
            {
                "Bot 1 attacks you with A, B, C and 3 others", "You have no life left and are out of the game", "Bot 1 has no life left and is out of the game"
            }));
        }

        [Test]
        public void ATokenThatDiesHasAName()
        {
            var test = new TestGame(2).Main();
            var token = test.Engine.CreateCard(1, TestGame.Bear, ZoneType.Battlefield, isToken: true);
            test.Events.Clear();
            test.Engine.MoveCard(token, ZoneType.Graveyard);
            test.Pass();
            Assert.That(token.HasLeftGame, Is.True);
            Assert.That(Tell(test, test.Events).Lines.Select(l => l.Text), Does.Contain("Bear dies"));
        }

        [Test]
        public void TheStoryGoesBackToYourLastTurn()
        {
            var story = new TableStory(0, id => id == 0 ? "You" : "Bot " + id);
            foreach (var player in new[] { 0, 1, 0, 1, 0 }) story.Add(new[] { new TableEvent(TableEventKind.TurnBegins, player), new TableEvent(TableEventKind.LifeChanged, player) { Amount = 2 } });
            Assert.That(story.Lines.Select(l => l.Text), Is.EqualTo(new[] { "Your turn", "You gain 2 life", "Bot 1's turn", "Bot 1 gains 2 life", "Your turn", "You gain 2 life" }));
        }

        // ---------------------------------------------------------------- Moving cards

        private static TableLayout Lay(TestGame test) => new TableLayout(new TableView(test.State, 0), 16);

        private static MovingCard Find(TableMotion motion, CardInstance card) => motion.Cards.Single(c => c.Card.CardIds.Contains(card.InstanceId));

        [Test]
        public void ACardFliesToItsNewPlaceAndArrives()
        {
            var test = new TestGame(2).Main();
            var bear = test.Put(0, TestGame.Bear);
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            Assert.That(motion.IsBusy, Is.False, "The first look at a table shows it as it is.");
            var before = Find(motion, bear).Now;

            test.Events.Clear();
            test.Engine.MoveCard(bear, ZoneType.Graveyard);
            var layout = Lay(test);
            motion.Show(layout, new TableEvent[0]);
            Assert.That((motion.IsBusy, Find(motion, bear).IsFlying), Is.EqualTo((true, true)));
            Assert.That((Find(motion, bear).Now.X, Find(motion, bear).Now.Z), Is.EqualTo((before.X, before.Z)));
            motion.Tick(0.1f);
            motion.Show(Lay(test), new TableEvent[0]); // Looking again, as when a picture has loaded, changes nothing.
            Assert.That(motion.IsBusy, Is.True);
            for (var i = 0; i < 10; i++) motion.Tick(0.05f);
            Assert.That(motion.IsBusy, Is.False);
            CheckArrived(motion, layout);
        }

        [Test]
        public void DamageIsShownBeforeCreaturesDie()
        {
            var test = new TestGame(2);
            var bear = test.Put(0, TestGame.Bear);
            var wolf = test.Put(1, MockDecks.Creature("Wolf", "{G}", "Wolf", 1, 1));
            test.AdvanceTo(TurnStep.DeclareAttackers, 0);
            test.Submit(new DeclareAttackers(0, new AttackDeclaration(bear.InstanceId, GameTarget.Player(1))));
            test.AdvanceTo(TurnStep.DeclareBlockers);
            if (test.State.Decision == DecisionType.DeclareBlockers) test.Submit(new DeclareBlockers(1, new BlockDeclaration(wolf.InstanceId, bear.InstanceId)));
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            var place = Find(motion, wolf).Now;
            test.Events.Clear();
            test.AdvanceTo(TurnStep.PostcombatMain);
            var layout = Lay(test);
            motion.Show(layout, Record(test, test.Events));

            motion.Tick(0.24f);
            Assert.That(motion.Flashes.Count(f => f.Part != null), Is.EqualTo(2), "Both creatures are hit.");
            Assert.That(Find(motion, wolf).Now.X, Is.EqualTo(place.X).Within(0.001f), "The wolf has not left yet.");
            Assert.That(motion.IsBeforeHit, Is.True);
            for (var i = 0; i < 40; i++) motion.Tick(0.05f);
            Assert.That((motion.IsBusy, motion.Flashes.Count), Is.EqualTo((false, 0)));
            CheckArrived(motion, layout);
        }

        /// <summary>Moves cards, and tells what the table is told about it.</summary>
        private static IReadOnlyList<TableEvent> Move(TestGame test, params (CardInstance Card, ZoneType To)[] moves)
        {
            var events = new List<GameEvent>();
            foreach (var (card, to) in moves)
            {
                var from = card.Zone;
                test.Engine.MoveCard(card, to);
                events.Add(new CardMoved(card.InstanceId, card.OwnerId, from, to));
            }
            return Record(test, events);
        }

        /// <summary>A card is taken up and put down again, and one from a library turns over on its way.</summary>
        [Test]
        public void ACardIsLiftedOnItsWay()
        {
            var test = new TestGame(2).Main();
            var card = test.Put(0, TestGame.Bear, ZoneType.Library);
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            var events = Move(test, (card, ZoneType.Hand));
            motion.Show(Lay(test), events);
            Assert.That(Find(motion, card).Lift.Flip, Is.EqualTo(1), "Its back is up at first.");
            motion.Tick(0.1f);
            Assert.That(Find(motion, card).Lift.Height, Is.GreaterThan(0));
            Assert.That(Find(motion, card).Lift.Flip, Is.InRange(0.01f, 0.99f));
            for (var i = 0; i < 20; i++) motion.Tick(0.05f);
            Assert.That(motion.Cards.All(c => c.Lift.IsFlat), Is.True);
        }

        [Test]
        public void EffectsFollowWhatHappensAndNothingWaitsForThem()
        {
            var test = new TestGame(2).Main();
            var bear = test.Put(0, TestGame.Bear);
            var land = test.Put(0, MockDecks.BasicLand('G'), ZoneType.Hand);
            var other = test.Put(0, TestGame.Bear, ZoneType.Hand);
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            Assert.That(motion.TakeEffects(), Is.Empty);
            var place = Find(motion, bear).Now;

            var events = Move(test, (bear, ZoneType.Graveyard), (land, ZoneType.Battlefield), (other, ZoneType.Battlefield));
            motion.Show(Lay(test), events);
            var effects = motion.TakeEffects();
            Assert.That(effects.Select(e => e.Kind), Is.EquivalentTo(new[] { TableEffectKind.Destroy, TableEffectKind.Land }), "A land comes quietly.");
            var end = effects.Single(e => e.Kind == TableEffectKind.Destroy);
            Assert.That((end.X, end.Z, end.Color), Is.EqualTo((place.X, place.Z, TableEffectColor.Green)), "It is where the card was.");
            Assert.That(motion.TakeEffects(), Is.Empty, "Each is shown once.");

            for (var i = 0; i < 9; i++) motion.Tick(0.05f);
            Assert.That(motion.IsBusy, Is.False);
        }

        [Test]
        public void ManyPermanentsThatLeaveMakeOneWave()
        {
            var test = new TestGame(2).Main();
            var bears = Enumerable.Range(0, 30).Select(i => test.Put(i % 2, MockDecks.Creature("Bear " + i, "{G}", "Bear", 2, 2))).ToList();
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            var events = Move(test, bears.Select(b => (b, ZoneType.Graveyard)).ToArray());
            motion.Show(Lay(test), events);
            var effects = motion.TakeEffects();
            Assert.That(effects.Count(e => e.Kind == TableEffectKind.Wave), Is.EqualTo(1));
            Assert.That(effects.Count, Is.LessThanOrEqualTo(TableMotion.MostEffects + 1));
        }

        [Test]
        public void WithoutAnimationsCardsAreThereAtOnce()
        {
            var test = new TestGame(2).Main();
            var motion = new TableMotion { Speed = 0 };
            motion.Show(Lay(test), new TableEvent[0]);
            test.Put(0, TestGame.Bear);
            motion.Show(Lay(test), new TableEvent[0]);
            Assert.That(motion.IsBusy, Is.False);
            Assert.That(motion.TakeEffects(), Is.Empty);
            CheckArrived(motion, Lay(test));
        }

        [Test]
        public void WhatIsAttachedGoesAlongWithAnAttacker()
        {
            var test = new TestGame(2).Main();
            var bear = test.Put(0, TestGame.Bear);
            foreach (var name in new[] { "Boots", "Gloves" }) test.Put(0, MockDecks.Card(name, "{2}", "Artifact — Equipment", "Equipped creature has haste.\nEquip {1}")).AttachedToId = bear.InstanceId;
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            var hit = new TableEvent(TableEventKind.Damage, 0) { Card = TableCard.FaceUp(test.State, 0, new[] { bear }, 0), TargetPlayerId = 1, Amount = 2, IsCombat = true };
            motion.Show(Lay(test), new[] { hit });
            var (host, attached) = (motion.Cards.Single(c => c.Card.Name == bear.Name), motion.Cards.Where(c => c.Card.IsTucked).ToList());
            Assert.That(attached.Count, Is.EqualTo(2));
            var places = attached.Select(c => (X: c.Now.X - host.Now.X, Z: c.Now.Z - host.Now.Z)).ToList();
            var start = host.Now.Z;
            motion.Tick(0.21f);
            Assert.That(host.Now.Z - start, Is.GreaterThan(1));
            for (var i = 0; i < 2; i++)
            {
                Assert.That(attached[i].Now.X - host.Now.X, Is.EqualTo(places[i].X).Within(0.05f));
                Assert.That(attached[i].Now.Z - host.Now.Z, Is.EqualTo(places[i].Z).Within(0.05f));
            }
            motion.Tick(1);
            CheckArrived(motion, Lay(test));
        }

        /// <summary>The steps of a slow or fast computer do not end exactly when a flight does.</summary>
        [Test]
        public void ACardIsPutDownWhateverTheSteps([Values(0.007f, 0.0166667f, 0.05f, 0.1f, 0.13f)] float step)
        {
            var test = new TestGame(2).Main();
            var bear = test.Put(0, TestGame.Bear);
            var motion = new TableMotion();
            motion.Show(Lay(test), new TableEvent[0]);
            foreach (var zone in new[] { ZoneType.Graveyard, ZoneType.Exile, ZoneType.Hand, ZoneType.Battlefield })
            {
                var events = Move(test, (bear, zone));
                motion.Show(Lay(test), events);
                Assert.That(motion.IsBusy, Is.True);
                for (var i = 0; i < 500 && motion.IsBusy; i++) motion.Tick(step);
                CheckArrived(motion, Lay(test));
            }
        }

        /// <summary>Whatever happens in a game, every card ends where the layout has it.</summary>
        [Test]
        public void CardsAlwaysArriveInWholeGames([Range(2, 4)] int players)
        {
            var engine = new GameEngine(60 + players, MockDecks.CreateSeats(players));
            var recorder = new TableEventRecorder(0);
            engine.EventRaised += e => recorder.Listen(e, engine.State);
            var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
            engine.Start();
            var motion = new TableMotion();
            var hasMoved = false;
            for (var i = 0; i < 1500 && !engine.State.IsGameOver; i++)
            {
                engine.SubmitAction(bots[engine.State.DecisionPlayerId].Choose(engine.State));
                var layout = new TableLayout(new TableView(engine.State, 0), 16);
                motion.Show(layout, recorder.Take());
                hasMoved |= motion.IsBusy;
                Assert.That(motion.DrawOrder.Where(c => !c.IsLeaving), Is.EquivalentTo(motion.Cards));
                if (i % 3 == 0) motion.Tick(0.1f);
                else
                {
                    for (var t = 0; t < 40 && motion.IsBusy; t++) motion.Tick(0.1f);
                    Assert.That(motion.IsBusy, Is.False);
                    CheckArrived(motion, layout);
                }
            }
            Assert.That(hasMoved, Is.True);
        }

        [Test]
        public void AHandIsAFanAndTheCardPointedAtComesUp()
        {
            var test = new TestGame(2).Main();
            for (var i = 0; i < 9; i++) test.Put(0, TestGame.Bear, ZoneType.Hand);
            var layout = Lay(test);
            var hand = layout.Cards.Where(c => c.Card.Zone == ZoneType.Hand && c.Card.SeatId == 0).ToList();
            Assert.That(hand.First().Tilt, Is.EqualTo(-hand.Last().Tilt).Within(0.001f).And.LessThan(0));
            Assert.That(hand.First().Drop, Is.GreaterThan(hand[hand.Count / 2].Drop));
            Assert.That(hand.Min(c => c.Pose.Z - c.Depth / 2), Is.GreaterThan(-TableLayout.TableDepth / 2), "The line with the artist stays in view.");

            var motion = new TableMotion();
            motion.Show(layout, new TableEvent[0]);
            foreach (var place in new[] { hand.First(), hand.Last() })
            {
                motion.Raise(place.Card);
                for (var i = 0; i < 20; i++) motion.Tick(0.02f);
                var card = motion.Cards.Single(c => c.Card == place.Card);
                Assert.That(card.Shown.Scale, Is.GreaterThan(card.Now.Scale));
                Assert.That(card.Shown.Z - TableLayout.CardDepth * card.Shown.Scale / 2, Is.EqualTo(card.Now.Z - TableLayout.CardDepth * card.Now.Scale / 2).Within(0.001f), "It does not leave the mouse.");
                Assert.That(System.Math.Abs(card.Shown.X) + TableLayout.CardWidth * card.Shown.Scale / 2, Is.LessThanOrEqualTo(layout.Width / 2 + 0.001f), "All of it can be seen.");
                Assert.That(motion.Cards.Count(c => c.Raised > 0), Is.EqualTo(1));
            }
            motion.Raise(null);
            for (var i = 0; i < 20; i++) motion.Tick(0.02f);
            Assert.That(motion.Cards.All(c => c.Shown.Scale == c.Now.Scale), Is.True);
            Assert.That(motion.Tick(0.02f), Is.False);
            Assert.That(motion.IsBusy, Is.False, "The game does not wait for it.");
        }

        /// <summary>Cards have to stand out from it, whatever the colors of the commander.</summary>
        [Test]
        public void TheBackgroundStaysDark([Values("", "W", "R", "WUBRG", "C")] string colors)
        {
            var pixels = BackdropPainter.Paint(64, 36, colors.Select(c => c.ToString()));
            Assert.That(pixels.Length, Is.EqualTo(64 * 36 * 3));
            Assert.That(pixels.Max(), Is.InRange((byte)60, (byte)165));
            Assert.That(BackdropPainter.Paint(64, 36, colors.Select(c => c.ToString())), Is.EqualTo(pixels));
        }

        private static void CheckArrived(TableMotion motion, TableLayout layout)
        {
            Assert.That(motion.DrawOrder.Any(c => c.IsLeaving), Is.False);
            Assert.That(motion.Cards.All(c => c.Lift.Height == 0 && c.Lift.Flip == 0), Is.True, "Every card lies on the table.");
            for (var i = 0; i < layout.Cards.Count; i++)
            {
                var (now, place, pose) = (motion.Cards[i].Now, layout.Cards[i], layout.Cards[i].Pose);
                if (System.Math.Abs(now.X - pose.X) + System.Math.Abs(now.Z - pose.Z) + System.Math.Abs(now.Scale - pose.Scale) + System.Math.Abs(now.Turn - pose.Turn) > 0.02f) Assert.Fail($"{place.Card.Name} has not arrived.");
            }
        }
    }
}

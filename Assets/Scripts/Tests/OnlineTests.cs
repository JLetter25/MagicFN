using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Network;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Games between several computers, over a network inside the test.</summary>
    public sealed partial class OnlineTests
    {
        private const float Frame = 0.1f;

        /// <summary>A host and some guests.</summary>
        private sealed class Meeting : IDisposable
        {
            public readonly TestNetwork Network = new TestNetwork();
            public readonly GameSetup Setup = new GameSetup { YourName = "Hannah" };
            public readonly HostSession Host;
            public readonly List<GuestSession> Guests = new List<GuestSession>();
            public readonly List<string> Notices = new List<string>();

            public Meeting(params string[] guests)
            {
                Host = new HostSession(Network.HostAsync(default).Result, Setup, "1.0", (deck, _) => Task.FromResult(FindCards(deck)));
                var (own, cards) = CreateDeck(0);
                Setup.Choose(own, cards);
                foreach (var name in guests) Join(name);
                Pass(1);
            }

            public GuestSession Join(string name, string key = null, int protocol = Protocol.Version)
            {
                var guest = new GuestSession(c => Network.JoinAsync("TEST", c), name, key ?? GuestSession.CreateKey(), "1.0", protocol);
                Guests.Add(guest);
                return guest;
            }

            public void Pass(float seconds, Action each = null)
            {
                for (var time = 0f; time < seconds; time += Frame)
                {
                    Network.Pass(Frame);
                    Host.Tick(Frame, Frame);
                    foreach (var guest in Guests) guest.Tick(Frame);
                    while (Host.TakeNotice() is string notice) Notices.Add(notice);
                    each?.Invoke();
                }
            }

            public void Start(int seed = 7, TablePace pace = null)
            {
                for (var i = 0; i < Guests.Count; i++) Guests[i].ChooseDeck(CreateDeck(i + 1).Deck);
                Pass(1);
                Assert.That(Setup.CanStart, Is.True, Setup.Hint);
                Assert.That(Host.Start(seed, new Dictionary<string, CardDefinition>(), pace ?? new TablePace()), Is.True);
                Pass(0.5f);
            }

            /// <summary>Everybody plays until the game is over.</summary>
            public void Play(int mostFrames, Action<int> each = null)
            {
                var clickers = Enumerable.Range(0, Guests.Count + 1).Select(i => new TableClicker(i)).ToList();
                for (var frame = 0; frame < mostFrames && Host.IsGameRunning; frame++)
                {
                    each?.Invoke(frame);
                    clickers[0].Act(Host.Table);
                    for (var i = 0; i < Guests.Count; i++) if (Guests[i].Table != null) clickers[i + 1].Act(Guests[i].Table);
                    Pass(Frame);
                }
                foreach (var clicker in clickers) Assert.That(clicker.Decisions, Is.GreaterThan(10));
            }

            public void Dispose()
            {
                foreach (var guest in Guests) guest.Dispose();
                Host.Dispose();
            }
        }

        private static (DeckList Deck, IReadOnlyDictionary<string, CardDefinition> Cards) CreateDeck(int number)
        {
            var seat = MockDecks.CreateSeat(number, "");
            var deck = new DeckList { Name = "Deck " + number, SourceId = "mock-" + number };
            deck.Commanders.AddRange(seat.Commanders.Select(c => new CardEntry { Name = c.Name }));
            deck.Mainboard.AddRange(seat.Library.GroupBy(c => c.Name).Select(g => new CardEntry { Name = g.Key, Quantity = g.Count() }));
            return (deck, FindCards(deck));
        }

        private static readonly Dictionary<string, CardDefinition> Cards = Enumerable.Range(0, 4).Select(i => MockDecks.CreateSeat(i, ""))
            .SelectMany(s => s.Commanders.Concat(s.Library)).GroupBy(c => CardEntry.NameKey(c.Name)).ToDictionary(g => g.Key, g => g.First());

        private static IReadOnlyDictionary<string, CardDefinition> FindCards(DeckList deck) =>
            deck.AllEntries.Where(e => Cards.ContainsKey(e.LookupKey)).GroupBy(e => e.LookupKey).ToDictionary(g => g.Key, g => Cards[g.Key]);

        /// <summary>What a guest sees is the same as what the host's game shows for their seat, but with themselves first.</summary>
        private static void CheckSameTable(Meeting meeting)
        {
            for (var i = 0; i < meeting.Guests.Count; i++)
            {
                var seat = i + 1;
                var state = meeting.Host.Table.State;
                var truth = new TableView(state, seat);
                var seen = meeting.Guests[i].Table.GetView();
                Assert.That(seen.Seats.Count, Is.EqualTo(truth.Seats.Count));
                for (var player = 0; player < truth.Seats.Count; player++)
                {
                    var (a, b) = (truth.Seats[(seat + player) % truth.Seats.Count], seen.Seats[player]);
                    Assert.That((b.PlayerId, b.Name, b.Life, b.HasLost, b.IsActive, b.IsDeciding, b.Details), Is.EqualTo((player, a.Name, a.Life, a.HasLost, a.IsActive, a.IsDeciding, a.Details)));
                    Assert.That(b.Battlefield.All(c => c.SeatId == player), Is.True);
                    // Players who are out keep what they had on the table, but not in the game. See LosingTests.
                    if (a.HasLost && truth.Seats.Count > 2)
                    {
                        var kept = meeting.Host.Table.GetView().Seats[a.PlayerId];
                        Assert.That(b.Battlefield.Concat(b.CommandZone).Select(c => (c.Name, c.Count)), Is.EqualTo(kept.Battlefield.Concat(kept.CommandZone).Select(c => (c.Name, c.Count))));
                        if (b.Graveyard != null) Assert.That(meeting.Guests[i].Table.GetCards(b.Graveyard).Count, Is.EqualTo(b.Graveyard.Count));
                        continue;
                    }
                    Assert.That(b.Battlefield.Concat(b.Hand).Concat(b.CommandZone).Select(Describe),
                        Is.EqualTo(a.Battlefield.Concat(a.Hand).Concat(a.CommandZone).Select(Describe)));
                    Assert.That(b.Mana, Is.EqualTo(a.Mana));
                    Assert.That(b.Hand.All(c => c.IsFaceUp), Is.EqualTo(player == TableGame.You || a.Hand.Count == 0));
                    if (b.Graveyard != null) Assert.That(meeting.Guests[i].Table.GetCards(b.Graveyard).Select(c => c.Name), Is.EqualTo(state.GetPlayer(a.PlayerId).Graveyard.Reverse().Select(c => c.Name)));
                }
                Assert.That(meeting.Guests[i].Table.Log, Is.EqualTo(meeting.Host.Table.Log));
                Assert.That(meeting.Guests[i].Table.TakeEvents().Select(e => e.Card).Where(c => c != null && c.Zone == ZoneType.Battlefield).All(c => c.Definition != null), Is.True);
            }
        }

        private static string Describe(TableCard card) => $"{string.Join(",", card.CardIds)} {card.Name} {card.TypeLine} {card.Text} {card.ManaCost} {card.Stats} {string.Join(",", card.Notes)} " +
                                                          $"{string.Join(",", card.Colors)} {card.IsTapped} {card.IsTucked} {string.Join(",", card.Marks.Select(m => m.Symbol.Name + m.IsGiven))} {card.IsCommander} {card.Zone} {card.Count} {card.Definition?.Id}";

        [Test]
        public void AWholeGameCanBePlayedOnline([Range(1, 3)] int guests)
        {
            using (var meeting = new Meeting(new[] { "Anna", "Ben", "Cleo" }.Take(guests).ToArray()))
            {
                if (guests == 1) meeting.Setup.SetPlayerCount(3); // With a bot.
                meeting.Start(guests);
                meeting.Play(20000, frame =>
                {
                    if (frame % 25 == 0) CheckSameTable(meeting);
                });
                Assert.That(meeting.Host.IsGameRunning, Is.False, "The game should end.");
                meeting.Pass(1);
                CheckSameTable(meeting);
                foreach (var guest in meeting.Guests) Assert.That((guest.IsConnected, guest.Table.IsOver, guest.EndReason), Is.EqualTo((true, true, (string)null)));
                Assert.That(meeting.Guests.Count(g => g.Table.Prompt == "You win the game!") + (meeting.Host.Table.Prompt == "You win the game!" ? 1 : 0), Is.LessThanOrEqualTo(1));
            }
        }

        [Test]
        public void ASlowConnectionThatBreaksNowAndThenDoesNotStopAGame()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Network.Delay = 0.4;
                meeting.Start(3);
                meeting.Play(40000, frame =>
                {
                    if (frame % 300 == 299) meeting.Network.Cut();
                    if (frame % 1000 == 999) meeting.Network.Swallow();
                });
                Assert.That(meeting.Host.IsGameRunning, Is.False, "The game should end.");
                meeting.Network.Delay = 0;
                meeting.Pass(20);
                CheckSameTable(meeting);
                Assert.That(meeting.Notices, Has.Member("Anna is back."));
            }
        }

        [Test]
        public void HiddenCardsAreNeverSent()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Start();
                var state = meeting.Host.Table.State;
                var clickers = Enumerable.Range(0, 3).Select(i => new TableClicker(i)).ToList();
                var seen = new HashSet<int>();
                var secrets = state.Cards.Where(c => c.OwnerId == TableGame.You).ToDictionary(c => c.InstanceId, c => c);
                for (var frame = 0; frame < 1500 && meeting.Host.IsGameRunning; frame++)
                {
                    meeting.Pass(Frame, () =>
                    {
                        foreach (var card in secrets.Values.Where(c => c.Zone != ZoneType.Library && c.Zone != ZoneType.Hand)) seen.Add(card.InstanceId);
                    });
                    foreach (var guest in meeting.Guests)
                    {
                        var table = guest.Table;
                        var ids = TableClicker.AllCards(table.GetView()).SelectMany(c => c.CardIds)
                            .Concat(table.GetArrows().SelectMany(a => new[] { a.FromCardId, a.ToCardId ?? 0 }))
                            .Concat(table.GetActions().Select(a => a.CardId ?? 0))
                            .Concat(table.TakeEvents().SelectMany(e => new[] { e.Card, e.TargetCard }).Where(c => c != null).SelectMany(c => c.CardIds));
                        Assert.That(ids.Where(id => secrets.ContainsKey(id) && !seen.Contains(id)), Is.Empty);
                    }
                    clickers[0].Act(meeting.Host.Table);
                    for (var i = 0; i < 2; i++) clickers[i + 1].Act(meeting.Guests[i].Table);
                }
                Assert.That(seen.Count, Is.GreaterThan(5));
            }
        }

        /// <summary>Looks into the messages themselves, and not only at what the receiver makes of them.</summary>
        [Test]
        public void TheNamesOfHiddenCardsAreInNoMessage()
        {
            var network = new TestNetwork();
            var setup = new GameSetup();
            var secret = MockDecks.Creature("Zebra of Secrets", "{9}{G}{G}{G}", "Zebra", 1, 1);
            var cards = new Dictionary<string, CardDefinition>(Cards) { [CardEntry.NameKey(secret.Name)] = secret };
            var deck = new DeckList { Name = "Secrets" };
            deck.Commanders.Add(new CardEntry { Name = "Jasmine Boreal" });
            deck.Mainboard.Add(new CardEntry { Name = secret.Name, Quantity = 99 });
            setup.Choose(deck, cards);
            using (var host = new HostSession(network.HostAsync(default).Result, setup, "1", (d, _) => Task.FromResult(FindCards(d))))
            using (var guest = new GuestSession(c => network.JoinAsync("", c), "Anna", GuestSession.CreateKey(), "1"))
            {
                void Pass(int frames)
                {
                    for (var i = 0; i < frames; i++)
                    {
                        host.Tick(Frame, Frame);
                        guest.Tick(Frame);
                        if (host.Table?.IsWaitingForYou == true) new TableClicker(i).Act(host.Table);
                        if (guest.Table?.IsWaitingForYou == true) new TableClicker(i).Act(guest.Table);
                    }
                }
                Pass(10);
                guest.ChooseDeck(CreateDeck(1).Deck);
                Pass(10);
                host.Start(987654321, cards, new TablePace());
                var state = host.Table.State;
                while (host.IsGameRunning && state.TurnNumber < 8) Pass(1);
                Assert.That(state.Players[0].Hand, Is.Not.Empty);
                var known = state.Cards.Any(c => c.Name == secret.Name && c.Zone != ZoneType.Hand && c.Zone != ZoneType.Library);
                if (known) Assert.Fail("This test needs a game in which the card stays hidden. Discarding shows it.");
                Assert.That(network.ToGuests.Count, Is.GreaterThan(20));
                foreach (var message in network.ToGuests)
                {
                    var content = ((System.IO.MemoryStream)new MessageReader(message).BaseStream).ToArray();
                    Assert.That(Encoding.UTF8.GetString(content), Does.Not.Contain("Zebra"));
                    Assert.That(Contains(content, BitConverter.GetBytes(987654321)), Is.False, "The seed gives all cards away.");
                }
            }
        }

        private static bool Contains(byte[] content, byte[] part) => Enumerable.Range(0, Math.Max(0, content.Length - part.Length + 1)).Any(i => part.Select((b, j) => content[i + j] == b).All(b => b));

        [Test]
        public void TheGameWaitsForSomebodyWhoIsGoneAndThenABotPlaysOn()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                meeting.Network.IsDown = true;
                meeting.Network.Cut();
                meeting.Pass(1);
                Assert.That(meeting.Notices.Last(), Does.StartWith("Anna has lost the connection."));
                Assert.That((meeting.Guests[0].IsConnected, meeting.Guests[0].Table.MainButton, meeting.Guests[0].Table.IsWaitingForYou), Is.EqualTo((false, (TableButton)null, false)));

                var host = new TableClicker(1);
                meeting.Pass(40, () => host.Act(meeting.Host.Table));
                var turn = meeting.Host.Table.State.TurnNumber;
                var kept = meeting.Host.Table.State.Players[1].HasKeptHand;
                Assert.That((turn, kept), Is.EqualTo((0, false)), "Nobody decides about Anna's opening hand.");
                meeting.Pass(60, () => host.Act(meeting.Host.Table));
                Assert.That(meeting.Host.Table.State.TurnNumber, Is.GreaterThan(1), "A bot has taken over.");

                meeting.Network.IsDown = false;
                meeting.Pass(5);
                Assert.That(meeting.Notices.Last(), Is.EqualTo("Anna is back."));
                Assert.That(meeting.Guests[0].IsConnected, Is.True);
                CheckSameTable(meeting);
            }
        }

        [Test]
        public void EverybodyReadsWhyTheGameStandsStill()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Start();
                var host = new TableClicker(1);
                var ben = new TableClicker(2);
                void Others()
                {
                    host.Act(meeting.Host.Table);
                    ben.Act(meeting.Guests.Last().Table);
                }
                meeting.Pass(20, Others); // Everybody has kept but Anna.
                Assert.That(meeting.Host.Table.State.DecisionPlayerId, Is.EqualTo(1));
                Assert.That(meeting.Guests[1].Table.Prompt, Is.EqualTo("Anna looks at an opening hand."));
                meeting.Guests.RemoveAt(0); // Her computer has crashed.
                meeting.Network.Cut();
                meeting.Pass(5, Others);
                Assert.That(meeting.Guests[0].IsConnected, Is.True, "Ben is back at once.");
                foreach (var table in new Table[] { meeting.Host.Table, meeting.Guests[0].Table })
                {
                    Assert.That(table.Prompt, Does.StartWith("Anna has lost the connection. The game waits a minute"));
                }
                meeting.Pass(70);
                foreach (var table in new Table[] { meeting.Host.Table, meeting.Guests[0].Table }) Assert.That(table.Prompt, Does.Not.Contain("Anna has lost"));
            }
        }

        [Test]
        public void AGuestLearnsWhatToDoWhenTheHostIsGoneForLong()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                meeting.Network.IsDown = true;
                meeting.Network.Cut();
                meeting.Pass(3);
                Assert.That(meeting.Guests[0].Table.Prompt, Is.EqualTo("The connection is lost. Trying to come back..."));
                meeting.Pass(20);
                Assert.That(meeting.Guests[0].Table.Prompt, Does.Contain("Ask the host").And.Contain("Leave Game"));
                meeting.Network.IsDown = false;
                meeting.Pass(5);
                Assert.That(meeting.Guests[0].Table.Prompt, Does.Not.Contain("lost"));
            }
        }

        [Test]
        public void TheHostIsToldAboutANewCodeAndAboutWhoComesTooLate()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                meeting.Network.Code = "OTHER";
                meeting.Pass(1);
                Assert.That(meeting.Notices.Last(), Does.StartWith("Your code has changed to OTHER."));
                meeting.Join("Eve");
                meeting.Pass(1);
                Assert.That(meeting.Notices.Last(), Does.StartWith("Eve wants to join"));
            }
        }

        [Test]
        public void APulledPlugIsNoticed()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                meeting.Network.IsDown = true;
                meeting.Network.Swallow();
                meeting.Pass(5);
                Assert.That(meeting.Guests[0].IsConnected, Is.True);
                meeting.Pass(10);
                Assert.That(meeting.Guests[0].IsConnected, Is.False);
                Assert.That(meeting.Notices.Last(), Does.StartWith("Anna has lost the connection."));
            }
        }

        [Test]
        public void SomebodyWhoRestartsTheAppGetsTheirPlaceBack()
        {
            using (var meeting = new Meeting())
            {
                var key = GuestSession.CreateKey();
                meeting.Join("Anna", key);
                meeting.Pass(1);
                meeting.Start();
                meeting.Guests.Clear();
                var again = meeting.Join("Anna", key);
                meeting.Pass(2);
                Assert.That((again.EndReason, again.Name, again.Table?.GetView().Seats[0].Name), Is.EqualTo(((string)null, "Anna", "Anna")));
                CheckSameTable(meeting);

                var stranger = meeting.Join("Eve");
                meeting.Pass(1);
                Assert.That(stranger.EndReason, Does.StartWith("This game has already started."));
                Assert.That(stranger.Table, Is.Null);
            }
        }

        [Test]
        public void SomebodyWhoLeavesIsReplacedByABot()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                meeting.Start();
                meeting.Guests[0].Dispose();
                meeting.Guests.RemoveAt(0);
                meeting.Pass(1);
                Assert.That(meeting.Notices.Last(), Is.EqualTo("Anna has left. A bot plays on for them."));
                Assert.That(meeting.Guests[0].Table.TakeNotice(), Is.EqualTo("Anna has left. A bot plays on for them."));
                Assert.That(meeting.Host.Table.State.Players[1].HasLost, Is.False);
            }
        }

        [Test]
        public void AnotherProtocolIsRefusedWithAReason()
        {
            using (var meeting = new Meeting())
            {
                var old = meeting.Join("Anna", protocol: Protocol.Version - 1);
                var recent = meeting.Join("Ben", protocol: Protocol.Version + 1);
                meeting.Pass(1);
                Assert.That(old.EndReason, Does.Contain("Get the newer version to join."));
                Assert.That(recent.EndReason, Does.Contain("The host needs the newer version."));
                Assert.That(meeting.Setup.Guests, Is.Empty);
            }
        }

        [Test]
        public void TheLobbyShowsWhoPlaysWhat()
        {
            using (var meeting = new Meeting("Anna", "anna", "<b>Ben</b>\n"))
            {
                Assert.That(meeting.Setup.PlayerCount, Is.EqualTo(4));
                Assert.That(meeting.Setup.CanStart, Is.False);
                Assert.That(meeting.Setup.Hint, Is.EqualTo("Anna is still choosing a deck."));
                meeting.Guests[1].ChooseDeck(CreateDeck(2).Deck);
                meeting.Setup.Match.Poison = 5;
                meeting.Pass(1);
                Assert.That(meeting.Guests[1].IsDeckChecked && meeting.Guests[1].DeckProblem == null, Is.True);
                var lobby = meeting.Guests[1].Lobby;
                Assert.That(lobby.Players.Select(p => (p.Name, p.DeckName, p.IsBot, p.IsYou)), Is.EqualTo(new[]
                {
                    ("Hannah", "Deck 0", false, false), ("Anna", null, false, false), ("anna 2", "Deck 2", false, true), ("bBen/b", null, false, false)
                }));
                Assert.That(lobby.Rules.Select(r => (r.Name, r.Value, r.IsChanged)), Is.EqualTo(meeting.Setup.Match.Describe().Select(r => (r.Name, r.Value, r.IsChanged))), "Guests see all settings.");
                Assert.That(lobby.Rules.Where(r => r.IsChanged).Select(r => (r.Name, r.Value)), Is.EqualTo(new[] { ("Poison", "5 to lose") }));

                var late = meeting.Join("Dora");
                meeting.Pass(1);
                Assert.That(late.EndReason, Is.EqualTo("This game is full."));
                meeting.Guests[0].Dispose();
                meeting.Pass(1);
                Assert.That(meeting.Setup.Guests.Select(g => g.Name), Is.EqualTo(new[] { "anna 2", "bBen/b" }));
                Assert.That(meeting.Guests[1].Lobby.Players[1].IsYou, Is.True);
            }
        }

        [Test]
        public void ADeckThatDoesNotWorkIsExplained()
        {
            using (var meeting = new Meeting("Anna"))
            {
                var deck = new DeckList { Name = "Nonsense" };
                deck.Mainboard.Add(new CardEntry { Name = "No Such Card" });
                meeting.Guests[0].ChooseDeck(deck);
                meeting.Pass(1);
                Assert.That(meeting.Guests[0].DeckProblem, Does.StartWith("The host does not know the cards"));
                meeting.Setup.Match.BannedCards = new[] { "Tobias Andrion" };
                meeting.Guests[0].ChooseDeck(CreateDeck(1).Deck);
                meeting.Pass(1);
                Assert.That(meeting.Guests[0].Lobby.Players[1].Problem, Does.StartWith("Your deck").And.Contain("Tobias Andrion"));
                Assert.That(meeting.Setup.CanStart, Is.False);
            }
        }

        [Test]
        public void AGuestSeesTheBracketLimitAndWhyTheirDeckDoesNotFit()
        {
            using (var meeting = new Meeting("Anna", "Ben"))
            {
                var deck = CreateDeck(1).Deck;
                deck.StatedBracket = 4;
                meeting.Guests[0].ChooseDeck(deck);
                meeting.Guests[1].ChooseDeck(CreateDeck(2).Deck);
                meeting.Pass(1);
                Assert.That(meeting.Setup.CanStart, Is.True);
                meeting.Setup.Match.HighestBracket = 3; // After everybody has chosen.
                meeting.Pass(1);
                Assert.That(meeting.Setup.CanStart, Is.False);
                Assert.That(meeting.Setup.Hint, Does.StartWith("The deck of Anna is bracket 4, and this match is for brackets 1 to 3."));
                var (anna, ben) = (meeting.Guests[0].Lobby, meeting.Guests[1].Lobby);
                Assert.That(anna.Rules.Single(r => r.Name == "Brackets").Value, Is.EqualTo("1 to 3"));
                Assert.That(anna.Players[1].Problem, Is.EqualTo("Your deck is bracket 4, and this match is for brackets 1 to 3. You gave it that bracket yourself."));
                Assert.That((ben.Players[1].Bracket, ben.Players[2].Bracket, ben.Players[2].Problem), Is.EqualTo(("bracket 4", "bracket not set", (string)null)));

                deck.StatedBracket = 3;
                meeting.Guests[0].ChooseDeck(deck);
                meeting.Pass(1);
                Assert.That((meeting.Setup.CanStart, meeting.Guests[0].Lobby.Players[1].Problem), Is.EqualTo((true, (string)null)));
            }
        }

        [Test]
        public void TheSamePeopleCanPlayAgain()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                var first = meeting.Guests[0].Table;
                first.Concede();
                meeting.Pass(1);
                Assert.That(meeting.Host.IsGameRunning, Is.False);
                Assert.That(first.IsOver, Is.True);
                meeting.Start(8);
                Assert.That(meeting.Guests[0].Table, Is.Not.SameAs(first));
                Assert.That(meeting.Guests[0].Table.IsOver, Is.False);
                CheckSameTable(meeting);
            }
        }

        /// <summary>A guest's app may be changed by its owner, so the host checks everything.</summary>
        [Test]
        public void WrongMessagesDoNoHarm()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Start();
                var random = new Random(5);
                for (var i = 0; i < 300; i++)
                {
                    var line = meeting.Network.JoinAsync("", default).Result;
                    var hello = new MessageWriter(GuestMessage.Hello);
                    var noise = new byte[random.Next(60)];
                    random.NextBytes(noise);
                    if (random.Next(2) == 0) hello.Write(Protocol.Greeting);
                    hello.Write(noise);
                    line.Send(random.Next(2) == 0 ? hello.ToMessage() : noise);
                    meeting.Pass(Frame);
                }
                var game = meeting.Host.Table;
                Assert.That(meeting.Setup.Guests.Count, Is.EqualTo(1));
                Assert.That(game.State.IsGameOver, Is.False);
                CheckSameTable(meeting);
            }
        }

        [Test]
        public void AGuestCannotDoWhatWasNotOffered()
        {
            var network = new TestNetwork();
            var setup = new GameSetup();
            var (deck, cards) = CreateDeck(0);
            setup.Choose(deck, cards);
            using (var host = new HostSession(network.HostAsync(default).Result, setup, "1", (d, _) => Task.FromResult(FindCards(d))))
            {
                var key = GuestSession.CreateKey();
                var random = new Random(3);
                IConnection line = null;
                void Greet()
                {
                    line = network.JoinAsync("", default).Result;
                    var hello = new MessageWriter(GuestMessage.Hello);
                    hello.Write(Protocol.Greeting);
                    hello.Write(Protocol.Version);
                    hello.Write("1");
                    hello.Write("Eve");
                    hello.Write(key);
                    line.Send(hello.ToMessage());
                    host.Tick(Frame, Frame);
                }
                Greet();
                setup.Guests[0].Choose(deck, cards);
                host.Start(1, cards, new TablePace());
                var clicker = new TableClicker(1);
                for (var i = 0; i < 4000 && host.IsGameRunning; i++)
                {
                    if (line.IsClosed) Greet();
                    var act = new MessageWriter(GuestMessage.Act);
                    act.Write(random.Next(3) > 0 ? FindRevision(host) : random.Next());
                    var kind = (GuestAct)random.Next(6);
                    act.Write((byte)(kind == GuestAct.Concede ? 77 : (byte)kind));
                    act.Write(random.Next(-2, 6));
                    act.Write(random.Next(-2, 200));
                    act.Write(random.Next(2) == 0);
                    act.Write(random.Next(-2, 200));
                    line.Send(act.ToMessage());
                    network.Pass(Frame);
                    host.Tick(Frame, Frame);
                    clicker.Act(host.Table);
                }
                Assert.That(host.Table.State.TurnNumber, Is.GreaterThan(3), "The game goes on in spite of that.");
            }
        }

        /// <summary>Everybody's creatures cost nothing and can block any number, so that a guest soon has the chance.</summary>
        [Test]
        public void AGuestCanBlockSeveralAttackersWithOneCreature()
        {
            var network = new TestNetwork();
            var setup = new GameSetup();
            var wall = MockDecks.Creature("Wide Wall", "{0}", "Wall", 1, 1, "This creature can block any number of creatures.");
            var (deck, cards) = CreateDeck(0);
            var walls = cards.ToDictionary(c => c.Key, c => c.Value.TypeLine.Contains("Legendary") || c.Value.TypeLine.Contains("Land") ? c.Value : wall);
            setup.Choose(deck, walls);
            using (var host = new HostSession(network.HostAsync(default).Result, setup, "1", (_, __) => Task.FromResult<IReadOnlyDictionary<string, CardDefinition>>(walls)))
            using (var guest = new GuestSession(c => network.JoinAsync("TEST", c), "Anna", GuestSession.CreateKey(), "1"))
            {
                void Pass(float seconds)
                {
                    for (var time = 0f; time < seconds; time += Frame)
                    {
                        network.Pass(Frame);
                        host.Tick(Frame, Frame);
                        guest.Tick(Frame);
                    }
                }
                Pass(1);
                guest.ChooseDeck(deck);
                Pass(1);
                Assert.That(host.Start(1, new Dictionary<string, CardDefinition>(), new TablePace()), Is.True, setup.Hint);
                var clickers = new[] { new TableClicker(1), new TableClicker(2) };
                for (var i = 0; i < 4000 && host.IsGameRunning; i++)
                {
                    var picks = guest.Table?.Picks;
                    var blocker = picks?.IsAttack == false && picks.Options.Count > 1 && guest.Table.IsWaitingForYou && guest.Table.MainButton != null
                        ? guest.Table.GetView().Seats[0].FrontRow.FirstOrDefault(guest.Table.CanPick) : null;
                    if (blocker != null)
                    {
                        foreach (var attacker in picks.Options.Take(2))
                        {
                            guest.Table.Pick(blocker);
                            if (picks.Undecided.Count > 0) picks.Choose(attacker);
                        }
                        Assert.That(guest.Table.DescribePick(blocker), Does.Contain(" and "));
                        guest.Table.MainButton.Press();
                        Pass(0.5f);
                        Assert.That(host.Table.State.Combat.FindBlockedBy(blocker.CardIds[0]).Count(), Is.EqualTo(2));
                        return;
                    }
                    clickers[0].Act(host.Table);
                    if (guest.Table != null) clickers[1].Act(guest.Table);
                    Pass(Frame);
                }
                Assert.Fail("There was never a chance to block two.");
            }
        }

        /// <summary>A guest knows this number from the last message.</summary>
        private static int FindRevision(HostSession host) => host.Table.Revision;

        [Test]
        public void GuestsHaveTheTimeOfTheMatchToRespond([Values(0, 10)] int seconds)
        {
            var (timed, untimed) = (0, 0);
            // In some games a guest never has anything to respond with.
            for (var seed = 7; seed < 17 && timed + untimed == 0; seed++)
            {
                using (var meeting = new Meeting("Anna"))
                {
                    meeting.Start(seed);
                    meeting.Setup.Match.ResponseSeconds = seconds; // It also counts when the host changes it during the game.
                    meeting.Pass(0.5f);
                    meeting.Play(6000, _ =>
                    {
                        var table = meeting.Guests[0].Table;
                        if (!table.IsResponding) return;
                        if (table.ResponseLeft == null) untimed++;
                        else timed++;
                    });
                    Assert.That(meeting.Guests[0].EndReason, Is.Null);
                }
            }
            Assert.That((timed > 0, untimed > 0), Is.EqualTo((seconds > 0, seconds == 0)));
        }

        [Test]
        public void AGuestCanStopAtEveryStepAndSeesWhyCardsCannotBePlayed()
        {
            using (var meeting = new Meeting("Anna"))
            {
                meeting.Guests[0].SetStopsEverywhere(true);
                var (stops, reasons) = (0, 0);
                meeting.Start();
                meeting.Play(6000, _ =>
                {
                    var table = meeting.Guests[0].Table;
                    if (!table.IsWaitingForYou) return;
                    if (table.IsResponding && table.ResponseLeft == null) stops++;
                    if (table.YourDecision == DecisionType.Priority && table.GetView().Seats[0].Hand.Any(c => table.ExplainWhyNotPlay(c)?.Contains(" mana") == true)) reasons++;
                });
                Assert.That((stops > 0, reasons > 0), Is.EqualTo((true, true)));
                Assert.That(meeting.Guests[0].EndReason, Is.Null);
            }
        }

        [Test]
        public void ComputersConnectDirectly()
        {
            var service = new TcpService(0);
            using (var listener = service.HostAsync(default).Result)
            {
                var port = listener.Code.Split(':')[1];
                var guest = service.JoinAsync("127.0.0.1:" + port, default).Result;
                IConnection host = null;
                Assert.That(SpinWait.SpinUntil(() => listener.TryAccept(out host), 5000), Is.True);
                var large = Enumerable.Range(0, 300000).Select(i => (byte)(i * 7)).ToArray();
                guest.Send(new byte[] { 1, 2, 3 });
                guest.Send(large);
                byte[] message = null;
                Assert.That(SpinWait.SpinUntil(() => host.TryReceive(out message), 5000), Is.True);
                Assert.That(message, Is.EqualTo(new byte[] { 1, 2, 3 }));
                Assert.That(SpinWait.SpinUntil(() => host.TryReceive(out message), 5000), Is.True);
                Assert.That(message.SequenceEqual(large), Is.True);
                host.Send(new byte[] { 9 });
                host.Dispose();
                Assert.That(SpinWait.SpinUntil(() => guest.IsClosed, 5000), Is.True);
                Assert.That(guest.TryReceive(out message) && message[0] == 9, Is.True, "The last words still arrive.");
            }
        }

        [Test]
        public void AddressesAreUnderstood()
        {
            Assert.That(TcpService.TryParse(" 192.168.1.20 ", out var host, out var port) && host == "192.168.1.20" && port == TcpService.DefaultPort, Is.True);
            Assert.That(TcpService.TryParse("10.0.0.5:4000", out host, out port) && host == "10.0.0.5" && port == 4000, Is.True);
            Assert.That(TcpService.TryParse("", out _, out _) || TcpService.TryParse("10.0.0.5:x", out _, out _) || TcpService.TryParse("a b", out _, out _), Is.False);
        }

        // ---------------------------------------------------------------- As the screens see it

        private static OnlinePlay CreatePlay(int? deck)
        {
            var setup = new GameSetup();
            if (deck is int number)
            {
                var (own, cards) = CreateDeck(number);
                setup.Choose(own, cards);
            }
            return new OnlinePlay(setup, "1.0", (d, _) => Task.FromResult(FindCards(d)));
        }

        private static void Pass(TestNetwork network, float seconds, params OnlinePlay[] plays)
        {
            for (var time = 0f; time < seconds; time += Frame)
            {
                network.Pass(Frame);
                foreach (var play in plays) play.Tick(Frame, Frame);
                Thread.Sleep(1); // Opening and joining finish in the background.
            }
        }

        [Test]
        public void HostingAndJoiningIsToldInWords()
        {
            var network = new TestNetwork();
            using var host = CreatePlay(0);
            using var guest = CreatePlay(1);
            Assert.That(host.IsOn, Is.False);
            host.Host(network, "Hannah");
            Pass(network, 1, host);
            Assert.That(host.IsReady && host.IsHost, Is.True);
            Assert.That(host.Code, Is.EqualTo("TEST"));

            guest.Join(network, "TEST", "Gus", GuestSession.CreateKey());
            Assert.That(guest.IsReady, Is.False);
            Pass(network, 2, host, guest);
            Assert.That(guest.Status, Is.EqualTo("You have joined Hannah's game as Gus."));
            Assert.That(guest.Hint, Is.EqualTo("Ready. Hannah starts the game."), "A deck that was chosen before is sent along.");
            Assert.That(host.TakeNotice(), Is.EqualTo("Gus has joined."));

            Assert.That(guest.StartGame(1, new Dictionary<string, CardDefinition>(), new TablePace()), Is.False);
            Assert.That(host.StartGame(1, new Dictionary<string, CardDefinition>(), new TablePace()), Is.True);
            Pass(network, 1, host, guest);
            Assert.That(host.IsGameRunning && guest.IsGameRunning, Is.True);
            Assert.That(guest.Table.GetView().Seats[0].Name, Is.EqualTo("Gus"));
            Assert.That(host.StartGame(1, new Dictionary<string, CardDefinition>(), new TablePace()), Is.False, "A running game must not end by accident.");

            host.Stop();
            Pass(network, 1, host, guest);
            Assert.That(guest.IsOn || host.IsOn, Is.False);
            Assert.That(guest.Problem, Is.EqualTo("The host has closed the game."));
        }

        [Test]
        public void AFailedAttemptSaysWhy()
        {
            var network = new TestNetwork { IsDown = true };
            using var guest = CreatePlay(null);
            guest.Join(network, "TEST", "Gus", GuestSession.CreateKey());
            Pass(network, 1, guest);
            Assert.That(guest.IsOn, Is.False);
            Assert.That(guest.Problem, Is.EqualTo("Nobody is there."));
        }

        [Test]
        public void AfterHostingYouPlayAloneAgain()
        {
            var network = new TestNetwork();
            var setup = new GameSetup();
            setup.SetPlayerCount(4);
            using var host = new OnlinePlay(setup, "1.0", (d, _) => Task.FromResult(FindCards(d)));
            using var guest = CreatePlay(1);
            host.Host(network, "Hannah");
            Pass(network, 1, host);
            guest.Join(network, "TEST", "Gus", GuestSession.CreateKey());
            Pass(network, 1, host, guest);
            Assert.That(setup.Guests.Count, Is.EqualTo(1));
            host.Stop();
            Assert.That(setup.Guests, Is.Empty);
            Assert.That(setup.PlayerCount, Is.EqualTo(4), "The bots are back.");
            Assert.That(setup.NameOf(0), Is.EqualTo("Player 1"));
        }

        [TestCase("Bot 2", "B2")]
        [TestCase("Anna", "A")]
        [TestCase("X", "X")]
        [TestCase("7", "7")]
        public void InitialsTellBotsApart(string name, string expected) => Assert.That(GameSetup.GetInitials(name), Is.EqualTo(expected));

        [TestCase(1)]
        [TestCase(7)]
        [TestCase(1000)]
        public void PiecesBecomeTheSameMessagesAgain(int longestPiece)
        {
            var random = new Random(1);
            var messages = new[] { 1, 3, 996, 1000, 5000 }.Select(length =>
            {
                var message = new byte[length];
                random.NextBytes(message);
                return message;
            }).ToList();
            var pieces = new MessagePieces();
            var arrived = messages.SelectMany(m => MessagePieces.Cut(m, longestPiece)).SelectMany(p =>
            {
                Assert.That(p.Length, Is.LessThanOrEqualTo(longestPiece));
                return pieces.Add(p);
            }).ToList();
            Assert.That(arrived, Is.EqualTo(messages));
        }

        [Test]
        public void PiecesWithAnImpossibleLengthAreNotTaken() =>
            Assert.That(() => new MessagePieces().Add(new byte[] { 255, 255, 255, 127, 0 }), Throws.TypeOf<FormatException>());

        [TestCase("192.168.1.20", true)]
        [TestCase("192.168.1.20:4000", true)]
        [TestCase(" localhost ", true)]
        [TestCase("JKBT6M", false)]
        public void AnAddressIsNotACode(string code, bool isAddress) => Assert.That(TcpService.IsAddress(code), Is.EqualTo(isAddress));

        [Test]
        public void TheCompanionOfAGuestReachesTheHost()
        {
            var deck = CreateDeck(1).Deck;
            Assert.That(Send(deck).Companion, Is.Null);
            deck.Companion = new CardEntry { Name = "Lurrus of the Dream-Den", Quantity = 1, SetCode = "iko", CollectorNumber = "226" };
            var arrived = Send(deck);
            Assert.That((arrived.Companion.LookupKey, arrived.TotalCards), Is.EqualTo((deck.Companion.LookupKey, deck.TotalCards)));

            DeckList Send(DeckList sent)
            {
                var writer = new MessageWriter(GuestMessage.Hello);
                Visitors.WriteDeck(writer, sent);
                return Visitors.ReadDeck(new MessageReader(writer.ToMessage()));
            }
        }
    }
}

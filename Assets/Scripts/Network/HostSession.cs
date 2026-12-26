using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>
    /// The host's side of an online game. It lets guests in, looks after their decks, and runs the one real game. Guests get
    /// to know what they may see, and say what they want to do. Whether that is allowed is decided here.
    /// </summary>
    /// <remarks>Everything happens in <see cref="Tick"/>, on the thread that calls it.</remarks>
    public sealed class HostSession : IDisposable
    {
        /// <summary>The game waits this many seconds for somebody who has lost the connection. Then a bot plays for them.</summary>
        public const float Patience = 60;

        /// <summary>A computer that connects has to say hello within this many seconds.</summary>
        private const float GreetingTime = 10;
        private const int MostStrangers = 8;
        private const float LobbyInterval = 0.25f;
        private static readonly byte[] Ping = new MessageWriter(HostMessage.Ping).ToMessage();

        private readonly IListener _listener;
        private readonly GameSetup _setup;
        private readonly string _version;
        private readonly Func<DeckList, CancellationToken, Task<IReadOnlyDictionary<string, CardDefinition>>> _findCards;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private readonly List<PeerLine> _strangers = new List<PeerLine>();
        private readonly List<Player> _players = new List<Player>();
        private readonly Queue<string> _notices = new Queue<string>();
        private float _untilLobby;
        private string _knownCode;

        /// <summary>The own pictures of everybody. They go through this computer, because guests only know the host.</summary>
        private readonly PictureShelf _shelf = new PictureShelf();
        private PlayerStyle _style = PlayerStyle.Automatic;

        /// <summary>The mats and backs of the people in the last game, by seat. They stay when somebody leaves.</summary>
        private readonly Dictionary<int, PlayerStyle> _seatStyles = new Dictionary<int, PlayerStyle>();
        private float _untilStyles;

        /// <summary>Lets a guest who comes back tell a new game from the one they know.</summary>
        private int _gameNumber = new Random().Next();
        private bool _isChanged;
        private (int, int)? _seen;

        /// <summary>A guest, for as long as the host remembers them.</summary>
        private sealed class Player
        {
            public string Key;
            public GameSetup.Guest Guest;
            public string Name => Guest.Name;

            /// <summary>Null while the connection is lost.</summary>
            public PeerLine Line;
            public bool StopsEverywhere;
            public byte[] SentLobby;
            public PlayerStyle Style = PlayerStyle.Automatic;
            public PictureExchange Pictures;
            public byte[] SentStyles;
            public DeckList NewDeck;
            public Task<IReadOnlyDictionary<string, CardDefinition>> Cards;

            // Only in a game.
            public TableGame Game;
            public TablePace Pace;
            public int Seat;
            public TableSender Sender;
            public float Gone;
            public bool HasLeft;
        }

        /// <param name="listener">Where guests come in. The session closes it in the end.</param>
        /// <param name="setup">Who plays what. Guests are added to it and removed from it.</param>
        /// <param name="version">The version of this app, for a guest whose app does not fit.</param>
        /// <param name="findCards">Looks up the cards of a deck, by <see cref="CardEntry.LookupKey"/>.</param>
        public HostSession(IListener listener, GameSetup setup, string version, Func<DeckList, CancellationToken, Task<IReadOnlyDictionary<string, CardDefinition>>> findCards)
        {
            _listener = listener;
            _knownCode = listener.Code;
            _setup = setup;
            _version = version;
            _findCards = findCards;
        }

        /// <summary>What friends have to enter to join.</summary>
        public string Code => _listener.Code;

        /// <summary>The host's own view of the game, or null before the first one.</summary>
        public TableGame Table { get; private set; }

        /// <summary>True until somebody has won, also when the host is out already.</summary>
        public bool IsGameRunning => Table != null && !Table.State.IsGameOver;

        /// <summary>Something the host should know, such as who has come or gone. Each is only said once.</summary>
        public string TakeNotice() => _notices.Count == 0 ? Table?.TakeNotice() : _notices.Dequeue();

        /// <summary>Starts a game with everybody who is there.</summary>
        /// <param name="seed">Decides the shuffles. It stays on this computer.</param>
        /// <param name="practiceCards">See <see cref="GameSetup.CreateSeats"/>.</param>
        /// <param name="pace">The host's own pace.</param>
        /// <returns>False when it cannot start yet, for example because somebody has just come in without a deck.</returns>
        public bool Start(int seed, IReadOnlyDictionary<string, CardDefinition> practiceCards, TablePace pace)
        {
            foreach (var player in _players.Where(p => p.Line == null).ToList()) Forget(player);
            if (!_setup.CanStart) return false;
            var seats = _setup.CreateSeats(practiceCards);
            var paces = new Dictionary<int, TablePace> { [TableGame.You] = pace };
            for (var i = 0; i < _setup.Guests.Count; i++)
            {
                var player = _players.Single(p => p.Guest == _setup.Guests[i]);
                player.Seat = i + 1;
                player.Pace = new TablePace { Turn = pace.Turn, TimeOuts = pace.TimeOuts, TimeOut = pace.TimeOut, BotAction = pace.BotAction, Look = pace.Look, LookAtOwn = pace.LookAtOwn, Part = pace.Part };
                SetResponse(player);
                paces[player.Seat] = player.Pace;
            }
            var games = TableGame.CreateShared(seed, seats, paces, _setup.CreateOptions());
            Table = games[TableGame.You];
            _gameNumber++;
            _seatStyles.Clear();
            _seatStyles[TableGame.You] = _style;
            foreach (var player in _players) _seatStyles[player.Seat] = player.Style;
            foreach (var player in _players)
            {
                player.Game = games[player.Seat];
                player.Gone = 0;
                player.HasLeft = false;
                BeginSending(player);
            }
            _isChanged = true;
            return true;
        }

        private void BeginSending(Player player)
        {
            var started = new MessageWriter(HostMessage.Started);
            started.Write(_gameNumber);
            player.Line.Send(started.ToMessage());
            player.Sender = new TableSender(player.Game, player.Seat);
            TellAboutStyles(player);
        }

        /// <summary>Sends somebody away. In a running game a bot takes over.</summary>
        public void Remove(GameSetup.Guest guest)
        {
            var player = _players.FirstOrDefault(p => p.Guest == guest);
            if (player == null) return;
            if (player.Line != null) Close(player.Line, "The host has removed you from the game.");
            player.Line = null;
            player.Key = null; // Joining again is up to the host.
            Leave(player);
        }

        /// <summary>Lets time pass, also while the host looks at a menu.</summary>
        /// <param name="seconds">Since the last time.</param>
        /// <param name="yourSeconds">The same for the host's own view and the bots, which wait while the host watches cards move.</param>
        /// <returns>True when something has changed that the host can see.</returns>
        public bool Tick(float seconds, float yourSeconds)
        {
            _listener.Poll();
            if (_listener.Code != _knownCode)
            {
                _knownCode = _listener.Code;
                _notices.Enqueue($"Your code has changed to {_knownCode}. Send it to whoever has lost the connection.");
                _isChanged = true;
            }
            LetIn(seconds);
            foreach (var player in _players.ToList()) Serve(player, seconds);
            if (IsGameRunning)
            {
                Table.Tick(yourSeconds);
                foreach (var player in _players.Where(p => p.Game != null)) TickGame(player, seconds);
            }
            foreach (var player in _players.Where(p => p.Line != null && p.Sender != null))
            {
                if (player.Sender.Write() is byte[] news) player.Line.Send(news);
                if (player.Game.TakeNotice() is string text) SendNotice(player, text);
            }
            if (!IsGameRunning) TellAboutLobby(seconds);
            _untilStyles -= seconds;
            if (_untilStyles <= 0)
            {
                _untilStyles = LobbyInterval;
                foreach (var player in _players.Where(p => p.Line != null)) TellAboutStyles(player);
            }

            var now = Table == null ? ((int, int)?)null : (Table.Revision, Table.TimeChanges);
            var isChanged = _isChanged || now != _seen;
            _seen = now;
            _isChanged = false;
            return isChanged;
        }

        // ---------------------------------------------------------------- Coming and going

        private void LetIn(float seconds)
        {
            while (_strangers.Count < MostStrangers && _listener.TryAccept(out var connection)) _strangers.Add(new PeerLine(connection, Ping));
            foreach (var stranger in _strangers.ToList())
            {
                stranger.Tick(seconds);
                var isDone = false;
                try
                {
                    if (stranger.TryReceive(out var message)) isDone = Greet(stranger, message);
                    else if (!stranger.IsLost && stranger.Silence < GreetingTime) continue;
                }
                catch (Exception e) when (MessageReader.IsWrongMessage(e))
                {
                    // Not one of our games.
                }
                _strangers.Remove(stranger);
                if (!isDone) stranger.Dispose();
            }
        }

        /// <returns>False when the connection is of no use.</returns>
        private bool Greet(PeerLine line, MessageReader message)
        {
            if (message.Type != (byte)GuestMessage.Hello || message.ReadString() != Protocol.Greeting) return false;
            var protocol = message.ReadInt32();
            var version = message.ReadString();
            if (protocol != Protocol.Version)
            {
                Refuse(line, $"The host has version {_version} of the game and you have {Visitors.CleanName(version, "another one")}. They do not fit together. " +
                             (protocol < Protocol.Version ? "Get the newer version to join. If that is a beta, choose Beta in the settings first."
                                 : "The host needs the newer version. If yours is a beta, the host can choose Beta in the settings, or you Stable."));
                return true;
            }
            var name = message.ReadString();
            var key = message.ReadString();
            if (key.Length < 16) return false;

            var known = _players.FirstOrDefault(p => p.Key == key);
            if (known != null)
            {
                if (known.Line != null) Close(known.Line, "You have joined this game from another window.");
                Return(known, line);
                return true;
            }
            if (IsGameRunning)
            {
                Refuse(line, "This game has already started. Ask the host to let you into the next one.");
                _notices.Enqueue($"{Visitors.CleanName(name, "Somebody")} wants to join, but this game is running. They can come into the next one.");
                return true;
            }
            var taken = Enumerable.Range(0, _setup.PlayerCount).Select(_setup.NameOf).Concat(new[] { "You" });
            var guest = new GameSetup.Guest(Visitors.MakeUnique(Visitors.CleanName(name, "Guest"), taken));
            if (!_setup.AddGuest(guest))
            {
                Refuse(line, "This game is full.");
                return true;
            }
            var player = new Player { Key = key, Guest = guest, Line = line };
            _players.Add(player);
            Welcome(player);
            Tell($"{guest.Name} has joined.", player);
            return true;
        }

        private void Welcome(Player player)
        {
            var welcome = new MessageWriter(HostMessage.Welcome);
            welcome.Write(player.Name);
            player.Line.Send(welcome.ToMessage());
            player.SentLobby = null;
            player.SentStyles = null;
            player.Pictures = new PictureExchange(_shelf, () => new MessageWriter(HostMessage.AskPicture), () => new MessageWriter(HostMessage.PicturePart), player.Line.Send);
            player.Pictures.Want(PictureExchange.FindOwn(new[] { player.Style }));
            _isChanged = true;
        }

        private void Return(Player player, PeerLine line)
        {
            var wasGone = player.Line == null;
            player.Line = line;
            Welcome(player);
            if (player.Game == null) return;
            SetResponse(player);
            player.Gone = 0;
            player.HasLeft = false;
            player.Game.IsAway = false;
            player.Game.IsLost = false;
            BeginSending(player);
            if (wasGone && IsGameRunning) Tell($"{player.Name} is back.", player);
        }

        private void Lose(Player player)
        {
            player.Line.Dispose();
            player.Line = null;
            player.Sender = null;
            player.Gone = 0;
            _isChanged = true;
            if (player.Game == null) Leave(player);
            // Whoever is out, or was there until the end, may still come back to look.
            else if (IsGameRunning && !player.Game.IsOver)
            {
                player.Game.IsLost = true;
                Tell($"{player.Name} has lost the connection. The game waits up to {Patience:0} seconds for them.", player);
            }
        }

        /// <summary>For somebody who does not want to come back, or who is not needed any more.</summary>
        private void Leave(Player player)
        {
            player.Line?.Dispose();
            player.Line = null;
            player.Sender = null;
            _isChanged = true;
            var isNeeded = player.Game != null && IsGameRunning && !player.Game.IsOver;
            Tell($"{player.Name} has left." + (isNeeded ? " A bot plays on for them." : ""), player);
            if (isNeeded)
            {
                player.HasLeft = true;
                player.Game.IsAway = true;
            }
            else Forget(player);
        }

        private void Forget(Player player)
        {
            _players.Remove(player);
            _setup.RemoveGuest(player.Guest);
            player.Line?.Dispose();
        }

        // ---------------------------------------------------------------- Listening to guests

        private void Serve(Player player, float seconds)
        {
            if (player.Cards != null && player.Cards.IsCompleted) FinishDeck(player);
            if (player.Line == null)
            {
                if (IsGameRunning) return;
                player.Gone += seconds;
                if (player.Gone >= Patience || player.HasLeft || player.Game == null) Forget(player);
                return;
            }
            player.Line.Tick(seconds);
            try
            {
                while (player.Line != null && player.Line.TryReceive(out var message)) Handle(player, message);
            }
            catch (Exception e) when (MessageReader.IsWrongMessage(e))
            {
                Lose(player);
                return;
            }
            if (player.Line?.IsLost == true) Lose(player);
        }

        private void Handle(Player player, MessageReader message)
        {
            switch ((GuestMessage)message.Type)
            {
                case GuestMessage.Deck:
                    player.NewDeck = Visitors.ReadDeck(message);
                    player.Cards = _findCards(player.NewDeck, _closing.Token);
                    break;
                case GuestMessage.Stops:
                    player.StopsEverywhere = message.ReadBoolean();
                    SetResponse(player);
                    break;
                case GuestMessage.Act:
                    if (player.Game != null && player.Sender != null) Act(player, message);
                    break;
                case GuestMessage.Style:
                    player.Style = PictureExchange.ReadStyle(message);
                    if (player.Game != null) _seatStyles[player.Seat] = player.Style;
                    CleanShelf();
                    player.Pictures.Want(PictureExchange.FindOwn(new[] { player.Style }));
                    _isChanged = true;
                    break;
                case GuestMessage.AskPicture:
                    player.Pictures.Give(message);
                    break;
                case GuestMessage.PicturePart:
                    if (player.Pictures.Take(message)) _isChanged = true;
                    break;
                case GuestMessage.Leave:
                    Leave(player);
                    break;
            }
        }

        /// <summary>Everybody has the time of the match. A guest gets a little more, for the way there and back.</summary>
        private void SetResponse(Player player)
        {
            if (player.Pace == null) return;
            player.Pace.StopsEverywhere = player.StopsEverywhere;
            player.Pace.Response = _setup.Match.ResponseSeconds <= 0 ? 0 : _setup.Match.ResponseSeconds + TableSender.ResponseGrace;
        }

        private void FinishDeck(Player player)
        {
            var (deck, task) = (player.NewDeck, player.Cards);
            player.Cards = null;
            player.NewDeck = null;
            string problem = null;
            if (task.IsFaulted || task.IsCanceled) problem = "The host could not look up the cards of your deck. Choose it again.";
            else
            {
                var missing = deck.AllEntries.Where(e => !task.Result.ContainsKey(e.LookupKey)).Select(e => e.Name).ToList();
                if (deck.Mainboard.Count == 0 || missing.Count == deck.AllEntries.Count()) problem = "The host does not know the cards of this deck. Choose another one.";
                else if (missing.Count > 0) problem = $"These cards were not found and are left out: {string.Join(", ", missing.Take(3))}{(missing.Count > 3 ? "..." : "")}.";
                if (missing.Count < deck.AllEntries.Count() && deck.Mainboard.Count > 0) player.Guest.Choose(deck, task.Result);
            }
            _isChanged = true;
            if (player.Line == null) return;
            var answer = new MessageWriter(HostMessage.DeckProblem);
            answer.Write(problem ?? "");
            player.Line.Send(answer.ToMessage());
        }

        /// <summary>
        /// Does what the guest has chosen from what they were offered. A message that comes too late is about something that is
        /// over, so it is not carried out.
        /// </summary>
        private void Act(Player player, MessageReader message)
        {
            var game = player.Game;
            var revision = message.ReadInt32();
            var act = (GuestAct)message.ReadByte();
            if (act == GuestAct.Concede)
            {
                if (!game.IsOver) game.Concede();
                return;
            }
            if (revision != game.Revision || !IsGameRunning)
            {
                if (act != GuestAct.Hold) Answer(player, "That came too late. The game had already gone on.");
                return;
            }
            var result = default(ActionResult);
            switch (act)
            {
                case GuestAct.Hold:
                    game.Hold();
                    return;
                case GuestAct.MainButton when game.Combat == null:
                    result = game.MainButton?.Press() ?? default;
                    break;
                case GuestAct.SecondButton when game.Combat == null:
                    result = game.SecondButton?.Press() ?? default;
                    break;
                case GuestAct.Offer:
                    var number = message.ReadInt32();
                    if (number < 0 || number >= player.Sender.Offers.Count) throw new FormatException("There was no such offer.");
                    result = game.Submit(player.Sender.Offers[number]);
                    break;
                case GuestAct.Combat when game.Combat != null:
                    result = Fight(player, message);
                    break;
                default: throw new FormatException("That was not offered.");
            }
            if (!result.IsAccepted) Answer(player, "Not allowed: " + result.Error);
            else if (revision == game.Revision) Answer(player, ""); // Nothing has changed, so no news will come.
        }

        private ActionResult Fight(Player player, MessageReader message)
        {
            var game = player.Game;
            var players = game.State.Players.Count;
            var picks = message.ReadList(() =>
            {
                var creature = message.ReadInt32();
                var target = TableSender.ReadTarget(message);
                // Back from the guest's numbers to those of the game.
                return (Creature: creature, Target: target.PlayerId is int id ? GameTarget.Player(TableSender.Renumber(id, -player.Seat, players)) : target);
            });
            if (picks.Any(p => !game.Picks.GetPossibleTargets(p.Creature).Contains(p.Target))) throw new FormatException("That was not offered.");
            return game.Submit(game.Picks.IsAttack
                ? new DeclareAttackers(player.Seat, picks.Select(p => new AttackDeclaration(p.Creature, p.Target)).ToArray())
                : (GameAction)new DeclareBlockers(player.Seat, picks.Select(p => new BlockDeclaration(p.Creature, p.Target.CardId.Value)).ToArray()));
        }

        // ---------------------------------------------------------------- Telling guests

        private void TickGame(Player player, float seconds)
        {
            if (player.Line == null && !player.HasLeft && !player.Game.IsAway)
            {
                player.Gone += seconds;
                if (player.Gone < Patience) return;
                player.Game.IsAway = true;
                if (!player.Game.IsOver) Tell($"{player.Name} is still away. A bot plays for them until they are back.", player);
            }
            SetResponse(player); // The host may change it during a game.
            player.Game.Tick(seconds);
        }

        private static void Answer(Player player, string text)
        {
            var answer = new MessageWriter(HostMessage.Answer);
            answer.Write(text);
            player.Line.Send(answer.ToMessage());
        }

        /// <summary>Tells everybody but the one it is about.</summary>
        private void Tell(string text, Player about)
        {
            _notices.Enqueue(text);
            foreach (var player in _players.Where(p => p != about && p.Line != null)) SendNotice(player, text);
        }

        private static void SendNotice(Player player, string text)
        {
            var notice = new MessageWriter(HostMessage.Notice);
            notice.Write(text);
            player.Line.Send(notice.ToMessage());
        }

        private void TellAboutLobby(float seconds)
        {
            _untilLobby -= seconds;
            if (_untilLobby > 0) return;
            _untilLobby = LobbyInterval;
            foreach (var player in _players.Where(p => p.Line != null))
            {
                var you = 1 + _setup.Guests.ToList().IndexOf(player.Guest);
                var writer = new MessageWriter(HostMessage.Lobby);
                new Lobby(Enumerable.Range(0, _setup.PlayerCount).Select(i => new LobbyPlayer(_setup.NameOf(i), _setup.GetDeckName(i), _setup.IsBot(i), i == you,
                        _setup.GetBracketLabel(i), _setup.FindProblem(i, isYours: i == you))).ToList(),
                    _setup.Match.Describe()).Write(writer);
                var lobby = writer.ToMessage();
                if (player.SentLobby != null && player.SentLobby.SequenceEqual(lobby)) continue;
                player.SentLobby = lobby;
                player.Line.Send(lobby);
            }
        }

        // ---------------------------------------------------------------- Mats and card backs

        /// <summary>What the host has chosen. It can change at any time.</summary>
        public void SetStyle(PlayerStyle style)
        {
            _style = style;
            if (Table != null) _seatStyles[TableGame.You] = style;
            CleanShelf();
            foreach (var kind in new[] { StyleKind.Mat, StyleKind.Back }) if (style.GetPicture(kind) is OwnPicture picture) _shelf.Add(picture);
            _isChanged = true;
        }

        /// <summary>What the player at the table has chosen, or null for a bot.</summary>
        public PlayerStyle GetStyle(int seat) => _seatStyles.TryGetValue(seat, out var style) ? _shelf.Complete(style.Mat, style.Back) : null;

        private void CleanShelf() => _shelf.Keep(PictureExchange.FindOwn(_players.Select(p => p.Style).Concat(_seatStyles.Values).Append(_style)));

        /// <summary>
        /// Tells a guest what the others have chosen, whenever that is something new. Before their first game the places are those of the
        /// lobby, so that the pictures are there when the game begins. A picture that is still on its way here is told about later.
        /// </summary>
        private void TellAboutStyles(Player player)
        {
            var isInGame = player.Game != null;
            var count = isInGame ? player.Game.State.Players.Count : _setup.PlayerCount;
            var seats = isInGame ? _seatStyles.ToList() : _players.Select(p => new KeyValuePair<int, PlayerStyle>(1 + _setup.Guests.ToList().IndexOf(p.Guest), p.Style))
                .Append(new KeyValuePair<int, PlayerStyle>(TableGame.You, _style)).ToList();
            var own = isInGame ? player.Seat : 1 + _setup.Guests.ToList().IndexOf(player.Guest);
            var writer = new MessageWriter(HostMessage.Styles);
            writer.WriteList(seats.Where(s => s.Key != own).OrderBy(s => s.Key).ToList(), seat =>
            {
                writer.Write((byte)TableSender.Renumber(seat.Key, own, count));
                var style = _shelf.Complete(seat.Value.Mat, seat.Value.Back);
                PictureExchange.WriteStyle(writer, new PlayerStyle(style.Mat.OwnHash != null && style.MatPicture == null ? default : style.Mat,
                    style.Back.OwnHash != null && style.BackPicture == null ? default : style.Back));
            });
            var styles = writer.ToMessage();
            if (player.SentStyles != null && player.SentStyles.SequenceEqual(styles)) return;
            player.SentStyles = styles;
            player.Line.Send(styles);
        }

        private static void Refuse(PeerLine line, string reason)
        {
            var refusal = new MessageWriter(HostMessage.Refused);
            refusal.Write(reason);
            line.Send(refusal.ToMessage());
            line.Dispose();
        }

        private static void Close(PeerLine line, string reason)
        {
            var closed = new MessageWriter(HostMessage.Closed);
            closed.Write(reason);
            line.Send(closed.ToMessage());
            line.Dispose();
        }

        public void Dispose()
        {
            _closing.Cancel();
            foreach (var stranger in _strangers) stranger.Dispose();
            foreach (var player in _players.ToList())
            {
                if (player.Line != null) Close(player.Line, "The host has closed the game.");
                player.Line = null;
                Forget(player);
            }
            _listener.Dispose();
        }
    }
}

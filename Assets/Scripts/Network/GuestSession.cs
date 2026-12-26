using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>
    /// The side of somebody who has joined a game on another computer. When the connection is lost, it goes on trying to come
    /// back, until the host says that there is no point or the player gives up.
    /// </summary>
    /// <remarks>Everything happens in <see cref="Tick"/>, on the thread that calls it.</remarks>
    public sealed class GuestSession : IDisposable
    {
        /// <summary>Between two tries to come back, in seconds.</summary>
        private const float RetryInterval = 3;

        /// <summary>After so many seconds without a connection, the host may not come back.</summary>
        private const float LongLoss = 20;
        private static readonly byte[] Ping = new MessageWriter(GuestMessage.Ping).ToMessage();

        private readonly Func<CancellationToken, Task<IConnection>> _connect;
        private readonly string _name;
        private readonly string _key;
        private readonly string _version;
        private readonly int _protocol;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private bool _stopsEverywhere;
        private Task<IConnection> _connecting;
        private PeerLine _line;
        private float _untilRetry;
        private float _lostSeconds;
        private bool _wasWelcome;
        private DeckList _deck;
        private readonly PictureShelf _shelf = new PictureShelf();
        private PictureExchange _pictures;
        private PlayerStyle _style = PlayerStyle.Automatic;
        private Dictionary<int, PlayerStyle> _others = new Dictionary<int, PlayerStyle>();
        private bool _showsPictures = true;
        private TableReceiver _receiver;
        private int? _gameNumber;
        private bool _isNewGame;
        private string _notice;
        private bool _isChanged = true;

        /// <param name="connect">Reaches the host. It is called again after the connection was lost.</param>
        /// <param name="name">What the others should call you.</param>
        /// <param name="key">A secret of this player, from <see cref="CreateKey"/>. With the same one you get your place back, even after a restart.</param>
        /// <param name="version">The version of this app.</param>
        public GuestSession(Func<CancellationToken, Task<IConnection>> connect, string name, string key, string version)
            : this(connect, name, key, version, Protocol.Version) { }

        internal GuestSession(Func<CancellationToken, Task<IConnection>> connect, string name, string key, string version, int protocol)
        {
            _connect = connect;
            _name = name;
            _key = key;
            _version = version;
            _protocol = protocol;
            Connect();
        }

        /// <summary>Nobody can guess it, so nobody can take your place.</summary>
        public static string CreateKey()
        {
            var bytes = new byte[24];
            using (var random = System.Security.Cryptography.RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Convert.ToBase64String(bytes);
        }

        public bool IsConnected => _line != null && _wasWelcome;

        /// <summary>What to tell about a lost connection. After a while it says what else can be done.</summary>
        public string LossText => _lostSeconds < LongLoss ? "The connection is lost. Trying to come back..."
            : "The connection is still lost. Ask the host whether the game is still open. If they have a new code, select Leave Game in the menu and join with that one. You get your place back.";

        /// <summary>Why it is over for good, or null while it is not.</summary>
        public string EndReason { get; private set; }

        /// <summary>What the host calls you. It can differ from your name when somebody else has the same one.</summary>
        public string Name { get; private set; }

        /// <summary>The players before a game, or null as long as the host has not told.</summary>
        public Lobby Lobby { get; private set; }

        /// <summary>The game, or null before the first one.</summary>
        public RemoteTable Table { get; private set; }

        /// <summary>What the host says about your deck, or null when it is fine.</summary>
        public string DeckProblem { get; private set; }

        /// <summary>True until the host has answered about the deck you chose last.</summary>
        public bool IsDeckChecked { get; private set; }

        /// <summary>Something you should know about the others, or null. Each is only said once. At the table, the table says it.</summary>
        public string TakeNotice()
        {
            var notice = _notice;
            _notice = null;
            return notice;
        }

        public void ChooseDeck(DeckList deck)
        {
            _deck = deck;
            DeckProblem = null;
            IsDeckChecked = false;
            SendDeck();
        }

        private void SendDeck()
        {
            if (_deck == null || !IsConnected) return;
            var writer = new MessageWriter(GuestMessage.Deck);
            Visitors.WriteDeck(writer, _deck);
            _line.Send(writer.ToMessage());
        }

        /// <summary>See <see cref="TablePace.StopsEverywhere"/>. It may change during a game.</summary>
        public void SetStopsEverywhere(bool value)
        {
            if (_stopsEverywhere == value) return;
            _stopsEverywhere = value;
            if (IsConnected) SendStops();
        }

        private void SendStops()
        {
            var writer = new MessageWriter(GuestMessage.Stops);
            writer.Write(_stopsEverywhere);
            _line.Send(writer.ToMessage());
        }

        // ---------------------------------------------------------------- Mats and card backs

        /// <summary>What you have chosen. It can change at any time.</summary>
        public void SetStyle(PlayerStyle style)
        {
            _style = style;
            KeepPictures();
            foreach (var kind in new[] { StyleKind.Mat, StyleKind.Back }) if (style.GetPicture(kind) is OwnPicture picture) _shelf.Add(picture);
            if (IsConnected) SendStyle();
        }

        /// <summary>Without this, the own pictures of others are not even fetched.</summary>
        public bool ShowsPictures
        {
            get => _showsPictures;
            set
            {
                if (_showsPictures == value) return;
                _showsPictures = value;
                _isChanged = true;
                KeepPictures();
                _pictures?.Want(FindWanted());
            }
        }

        /// <summary>What a player at your table has chosen, or null for a bot. You are the first.</summary>
        public PlayerStyle GetStyle(int player) => player == TableGame.You ? _style : _others.TryGetValue(player, out var style) ? _shelf.Complete(style.Mat, style.Back) : null;

        private IEnumerable<(StyleKind, string)> FindWanted() => _showsPictures ? PictureExchange.FindOwn(_others.Values) : Enumerable.Empty<(StyleKind, string)>();

        private void KeepPictures() => _shelf.Keep(FindWanted().Concat(PictureExchange.FindOwn(new[] { _style })));

        private void SendStyle()
        {
            var writer = new MessageWriter(GuestMessage.Style);
            PictureExchange.WriteStyle(writer, _style);
            _line.Send(writer.ToMessage());
        }

        private void ReadStyles(MessageReader message)
        {
            var others = new Dictionary<int, PlayerStyle>();
            foreach (var (player, style) in message.ReadList(() => (message.ReadByte(), PictureExchange.ReadStyle(message))))
            {
                if (player == TableGame.You || player >= GameEngine.MaximumPlayers) throw new InvalidDataException("There is no such player.");
                others[player] = style;
            }
            _others = others;
            KeepPictures();
            _pictures?.Want(FindWanted());
            _isChanged = true;
        }

        /// <summary>Lets time pass.</summary>
        /// <returns>True when something has changed that can be seen.</returns>
        public bool Tick(float seconds)
        {
            if (EndReason == null)
            {
                CountLoss(seconds);
                if (_line == null) TryToConnect(seconds);
                else Listen(seconds);
            }
            var isChanged = _isChanged;
            _isChanged = false;
            return (Table?.Tick(seconds) ?? false) || isChanged;
        }

        private void CountLoss(float seconds)
        {
            var before = LossText;
            _lostSeconds = IsConnected || Name == null ? 0 : _lostSeconds + seconds;
            if (Table != null) Table.LossText = LossText;
            if (LossText != before) _isChanged = true;
        }

        // ---------------------------------------------------------------- The connection

        private void Connect() => _connecting = _connect(_closing.Token);

        private void TryToConnect(float seconds)
        {
            if (_connecting == null)
            {
                _untilRetry -= seconds;
                if (_untilRetry <= 0) Connect();
                return;
            }
            if (!_connecting.IsCompleted) return;
            var attempt = _connecting;
            _connecting = null;
            if (attempt.Status == TaskStatus.RanToCompletion)
            {
                _line = new PeerLine(attempt.Result, Ping);
                var hello = new MessageWriter(GuestMessage.Hello);
                hello.Write(Protocol.Greeting);
                hello.Write(_protocol);
                hello.Write(_version);
                hello.Write(_name);
                hello.Write(_key);
                _line.Send(hello.ToMessage());
                return;
            }
            // At first a wrong address is likely. Later it is a matter of time.
            if (Name == null) End(attempt.Exception?.GetBaseException() is OnlineException e ? e.Message : "Could not reach the host: " + (attempt.Exception?.GetBaseException().Message ?? "it took too long."));
            else _untilRetry = RetryInterval;
        }

        private void Listen(float seconds)
        {
            _line.Tick(seconds);
            try
            {
                while (_line != null && _line.TryReceive(out var message)) Handle(message);
            }
            catch (Exception e) when (MessageReader.IsWrongMessage(e))
            {
                Lose();
                return;
            }
            if (_line?.IsLost == true) Lose();
        }

        private void Lose()
        {
            _line.Dispose();
            _line = null;
            _isChanged = true;
            if (Name == null)
            {
                End("The host did not answer. Both of you may need the same version of the game.");
                return;
            }
            _wasWelcome = false;
            _untilRetry = RetryInterval / 3;
            if (Table != null) Table.IsConnected = false;
        }

        private void End(string reason)
        {
            EndReason = reason;
            _isChanged = true;
            _wasWelcome = false;
            _line?.Dispose();
            _line = null;
            if (Table != null) Table.IsConnected = false;
        }

        // ---------------------------------------------------------------- Listening to the host

        private void Handle(MessageReader message)
        {
            switch ((HostMessage)message.Type)
            {
                case HostMessage.Refused:
                case HostMessage.Closed:
                    End(message.ReadString());
                    break;
                case HostMessage.Welcome:
                    Name = message.ReadString();
                    _wasWelcome = true;
                    _isChanged = true;
                    if (Table != null) Table.IsConnected = true;
                    SendDeck();
                    if (_stopsEverywhere) SendStops();
                    _pictures = new PictureExchange(_shelf, () => new MessageWriter(GuestMessage.AskPicture), () => new MessageWriter(GuestMessage.PicturePart), bytes => _line?.Send(bytes));
                    SendStyle();
                    _pictures.Want(FindWanted());
                    break;
                case HostMessage.Styles:
                    ReadStyles(message);
                    break;
                case HostMessage.AskPicture:
                    _pictures?.Give(message);
                    break;
                case HostMessage.PicturePart:
                    if (_pictures?.Take(message) == true) _isChanged = true;
                    break;
                case HostMessage.Lobby:
                    Lobby = Lobby.Read(message);
                    _isChanged = true;
                    break;
                case HostMessage.DeckProblem:
                    var problem = message.ReadString();
                    DeckProblem = problem.Length == 0 ? null : problem;
                    IsDeckChecked = true;
                    _isChanged = true;
                    break;
                case HostMessage.Started:
                    var number = message.ReadInt32();
                    _isNewGame = number != _gameNumber;
                    _gameNumber = number;
                    _receiver = new TableReceiver();
                    break;
                case HostMessage.Table:
                    if (_receiver == null) break;
                    var news = _receiver.Read(message);
                    // After coming back it can still be the game that the table is showing.
                    if (Table == null || _isNewGame) Table = new RemoteTable(news, bytes => _line?.Send(bytes));
                    else Table.Receive(news);
                    _isNewGame = false;
                    _isChanged = true;
                    break;
                case HostMessage.Answer:
                    Table?.ReceiveRefusal(message.ReadString());
                    break;
                case HostMessage.Notice:
                    var notice = message.ReadString();
                    if (Table != null && !Table.IsOver) Table.Tell(notice);
                    else _notice = notice;
                    _isChanged = true;
                    break;
            }
        }

        /// <summary>Leaves for good. In a running game a bot takes over.</summary>
        public void Dispose()
        {
            _closing.Cancel();
            if (_line != null) _line.Send(new MessageWriter(GuestMessage.Leave).ToMessage());
            End("You have left the game.");
            // An attempt that still succeeds is not needed any more.
            _connecting?.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
            _connecting = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Commander.Table3D;

namespace Commander.Network
{
    /// <summary>
    /// Playing online, as the screens see it: off, hosting a game, or being a guest in one. It opens and closes the sessions,
    /// and says in words how things stand.
    /// </summary>
    /// <remarks>Call everything from the same thread.</remarks>
    public sealed class OnlinePlay : IDisposable
    {
        private readonly GameSetup _setup;
        private readonly string _version;
        private bool _stopsEverywhere;
        private PlayerStyle _style = PlayerStyle.Automatic;
        private bool _showsPictures = true;
        private readonly Func<DeckList, CancellationToken, Task<IReadOnlyDictionary<string, CardDefinition>>> _findCards;
        private readonly string _usualName;
        private CancellationTokenSource _closing;
        private Task<IListener> _opening;
        private HostSession _host;
        private GuestSession _guest;
        private int _usualPlayers;
        private bool _isChanged;

        /// <param name="setup">What you play, and who else does while you host.</param>
        /// <param name="version">The version of this app.</param>
        /// <param name="findCards">Looks up the cards of a guest's deck, by <see cref="CardEntry.LookupKey"/>.</param>
        public OnlinePlay(GameSetup setup, string version, Func<DeckList, CancellationToken, Task<IReadOnlyDictionary<string, CardDefinition>>> findCards)
        {
            _setup = setup;
            _version = version;
            _findCards = findCards;
            _usualName = setup.YourName;
        }

        public bool IsOn => _opening != null || _host != null || _guest != null;
        public bool IsHost => _host != null;

        /// <summary>True as soon as you try to join.</summary>
        public bool IsGuest => _guest != null;

        /// <summary>True once friends can join you, or once you have reached the host.</summary>
        public bool IsReady => _host != null || _guest?.Name != null;

        /// <summary>What friends have to enter, or null when you are not hosting.</summary>
        public string Code => _host?.Code;

        /// <summary>Why the last attempt or game has ended, or null. It stays until the next attempt.</summary>
        public string Problem { get; private set; }

        /// <summary>The online game as you see it, or null.</summary>
        public Table Table => _host != null ? _host.Table : (Table)_guest?.Table;

        /// <summary>True until somebody has won, also when you are out already.</summary>
        public bool IsGameRunning => _host != null ? _host.IsGameRunning : _guest?.Table?.GetView().Seats.Count(s => !s.HasLost) > 1;

        /// <summary>Everybody in the game that you are a guest in, or null.</summary>
        public Lobby Lobby => _guest?.Lobby;

        /// <summary>How the connection is, in a sentence.</summary>
        public string Status =>
            _opening != null ? "Opening your game..."
            : _host != null ? "You are hosting. Friends join with"
            : _guest == null ? ""
            : _guest.Name == null ? "Looking for the game..."
            : !_guest.IsConnected ? _guest.LossText
            : Lobby == null ? "You have joined the game."
            : $"You have joined {Lobby.Players[0].Name}'s game as {_guest.Name}.";

        /// <summary>What to do next in the menu, or null when it is the same as without others.</summary>
        public string Hint
        {
            get
            {
                if (IsGameRunning) return "The online game is running. Continue Game goes back to it.";
                if (IsHost && _setup.Guests.Count == 0 && _setup.CanStart && _setup.ChoosingPlayer == TableGame.You)
                {
                    return "Nobody has joined yet. Send your friends the code and wait for them, or start with bots only.";
                }
                if (_guest == null) return null;
                if (!_setup.HasDeck(TableGame.You)) return "Open a deck on the left, look through it, then select Play This Deck.";
                if (!_guest.IsConnected) return Status;
                if (!_guest.IsDeckChecked) return "The host is looking up your deck...";
                var you = Lobby?.Players.FirstOrDefault(p => p.IsYou);
                if (you?.Problem != null) return $"{you.Problem} Choose another deck, or ask {Lobby.Players[0].Name} to change the match settings.";
                var isIn = you?.DeckName != null;
                var next = isIn ? $"Ready. {Lobby.Players[0].Name} starts the game." : "";
                return _guest.DeckProblem == null ? next : $"{_guest.DeckProblem} {next}".Trim();
            }
        }

        /// <summary>Opens a game that friends can join.</summary>
        /// <param name="service">How they reach you.</param>
        /// <param name="name">What they call you.</param>
        public void Host(IOnlineService service, string name)
        {
            Stop();
            Problem = null;
            _usualPlayers = _setup.PlayerCount;
            _setup.YourName = Visitors.CleanName(name, _usualName);
            _closing = new CancellationTokenSource();
            _opening = Start(() => service.HostAsync(_closing.Token));
            _isChanged = true;
        }

        /// <param name="service">How to reach the host.</param>
        /// <param name="code">What the host has passed on.</param>
        /// <param name="name">What others should call you.</param>
        /// <param name="key">See <see cref="GuestSession.CreateKey"/>. The same one as last time gives you your place back.</param>
        public void Join(IOnlineService service, string code, string name, string key)
        {
            Stop();
            Problem = null;
            _setup.SelectPlayer(TableGame.You);
            _guest = new GuestSession(token => Start(() => service.JoinAsync(code, token)), name, key, _version);
            _guest.SetStopsEverywhere(_stopsEverywhere);
            _guest.SetStyle(_style);
            _guest.ShowsPictures = _showsPictures;
            if (_setup.GetDeck(TableGame.You) is DeckList deck) _guest.ChooseDeck(deck);
            _isChanged = true;
        }

        /// <summary>A service that fails right away is treated like one that fails later.</summary>
        private static async Task<T> Start<T>(Func<Task<T>> begin) => await begin().ConfigureAwait(false);

        /// <summary>Tells the host about the deck that you have chosen. Nothing happens when you are not a guest.</summary>
        public void ChooseDeck(DeckList deck)
        {
            _guest?.ChooseDeck(deck);
            _isChanged = true;
        }

        /// <summary>See <see cref="TablePace.StopsEverywhere"/>. It is remembered for the next game you join.</summary>
        public void SetStopsEverywhere(bool value)
        {
            _stopsEverywhere = value;
            _guest?.SetStopsEverywhere(value);
        }

        /// <summary>Your mat and card back, which everybody in the game sees. They are remembered for the next game, too.</summary>
        public void SetStyle(PlayerStyle style)
        {
            _style = style;
            _host?.SetStyle(style);
            _guest?.SetStyle(style);
        }

        /// <summary>False hides the pictures that others have added themselves. What comes with the game is still shown.</summary>
        public bool ShowsPictures
        {
            get => _showsPictures;
            set
            {
                _showsPictures = value;
                if (_guest != null) _guest.ShowsPictures = value;
                _isChanged = true;
            }
        }

        /// <summary>What a player at the online table has chosen. Null for a bot, and for everybody when there is no online game.</summary>
        public PlayerStyle GetStyle(int player)
        {
            var style = _host != null ? _host.GetStyle(player) : _guest?.GetStyle(player);
            return style != null && !_showsPictures && player != TableGame.You ? style.WithoutPictures() : style;
        }

        /// <summary>See <see cref="HostSession.Start"/>.</summary>
        public bool StartGame(int seed, IReadOnlyDictionary<string, CardDefinition> practiceCards, TablePace pace) =>
            _host != null && !_host.IsGameRunning && _host.Start(seed, practiceCards, pace);

        public void Remove(GameSetup.Guest guest) => _host?.Remove(guest);

        /// <summary>Something about the others, or null. Each is only said once.</summary>
        public string TakeNotice() => _host != null ? _host.TakeNotice() : _guest?.TakeNotice() ?? _guest?.Table?.TakeNotice();

        /// <summary>Lets time pass, also while you look at a menu.</summary>
        /// <param name="seconds">Since the last time.</param>
        /// <param name="yourSeconds">See <see cref="HostSession.Tick"/>.</param>
        /// <returns>True when something has changed that can be seen.</returns>
        public bool Tick(float seconds, float yourSeconds)
        {
            var isChanged = _isChanged;
            _isChanged = false;
            if (_opening?.IsCompleted == true)
            {
                FinishOpening();
                isChanged = true;
            }
            if (_host != null) isChanged |= _host.Tick(seconds, yourSeconds);
            if (_guest == null) return isChanged;
            isChanged |= _guest.Tick(seconds);
            if (_guest.EndReason == null) return isChanged;
            var reason = _guest.EndReason;
            Stop();
            Problem = reason;
            return true;
        }

        private void FinishOpening()
        {
            var opening = _opening;
            _opening = null;
            if (opening.Status == TaskStatus.RanToCompletion)
            {
                _host = new HostSession(opening.Result, _setup, _version, _findCards);
                _host.SetStyle(_style);
                return;
            }
            Problem = opening.Exception?.GetBaseException() is OnlineException e ? e.Message : "The game could not be opened. Check your internet connection and try again.";
            Stop();
        }

        /// <summary>Stops hosting, or leaves.</summary>
        public void Stop()
        {
            if (!IsOn) return;
            _closing?.Cancel();
            // One that still opens is not needed any more.
            _opening?.ContinueWith(t => t.Result.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
            _opening = null;
            _host?.Dispose();
            _guest?.Dispose();
            _guest = null;
            _setup.RemoveGuests();
            if (_closing != null) _setup.SetPlayerCount(_usualPlayers); // Guests may have taken the places of bots.
            _closing = null;
            _host = null;
            _setup.YourName = _usualName;
            _isChanged = true;
        }

        public void Dispose() => Stop();
    }
}

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Commander.Network;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Games with friends on other computers. An online game goes on while you look at the menu or the settings, because the
    // others are still there.
    public sealed partial class GameTable
    {
        private OnlinePlay _online;
        private OnlinePanel _onlinePanel;

        /// <summary>The online game that was shown last.</summary>
        private Table _onlineGame;
        private bool _wasOnline;
        private bool _ranInBackground;

        private bool IsOnlineGame => _game != null && _game == _onlineGame;

        /// <summary>There is something to go back to at the table.</summary>
        private bool CanContinue => _game != null && (!_game.IsOver || (IsOnlineGame && _online.IsGameRunning));

        /// <summary>For how many seconds a second try to quit is taken as an answer.</summary>
        private const float SureToQuitTime = 10;
        private float _askedToQuitAt = float.NegativeInfinity;

        private void LoadOnline()
        {
            _online = new OnlinePlay(_setup, Application.version, FindCards);
            _online.SetStopsEverywhere(_local.StopsEverywhere);
            _online.SetStyle(_yourStyle);
            _online.ShowsPictures = _local.ShowsOtherPictures;
            Application.wantsToQuit += AskBeforeQuitting;
        }

        /// <summary>Quitting, also with the keys or the window, takes a second try while others are in the game.</summary>
        private bool AskBeforeQuitting()
        {
            if (_online?.IsGameRunning != true || (_online.IsHost && _setup.Guests.Count == 0) || Time.realtimeSinceStartup - _askedToQuitAt < SureToQuitTime) return true;
            _askedToQuitAt = Time.realtimeSinceStartup;
            Announce(_online.IsHost ? "Your friends are still playing, and the game ends when you quit. Quit once more to do that."
                : "The game is still running. Quit once more to leave it. A bot plays on for you.");
            return false;
        }

        private void Announce(string notice)
        {
            SetStatus(notice);
            _menu.Tell(notice);
            _match.Tell(notice);
        }

        private void UnloadOnline()
        {
            Application.wantsToQuit -= AskBeforeQuitting;
            _online?.Dispose();
            _online = null;
            _onlineGame = null;
            _onlinePanel = null;
            StayAwake(false);
        }

        private void AddOnlinePanel(VisualElement root)
        {
            _onlinePanel = new OnlinePanel(_online, () =>
            {
                if (!_isAtTable) OpenMatch();
            });
            root.Add(_onlinePanel);
        }

        private async Task<IReadOnlyDictionary<string, CardDefinition>> FindCards(DeckList deck, CancellationToken token) =>
            (await _services.Scryfall.ResolveAsync(deck.AllEntries, null, token)).Cards;

        /// <summary>Without this, the others would lose the connection as soon as you look at another window.</summary>
        private void StayAwake(bool isOnline)
        {
            if (isOnline == _wasOnline) return;
            _wasOnline = isOnline;
            if (isOnline) _ranInBackground = Application.runInBackground;
            Application.runInBackground = isOnline || _ranInBackground;
        }

        private void TickOnline(float seconds)
        {
            // Your own view waits until the cards have arrived. Nobody else has to wait for that, or for your settings.
            var isWatching = _isAtTable && !IsWindowOpen && _motion.IsBusy;
            var isChanged = _online.Tick(seconds, isWatching ? 0 : seconds);
            StayAwake(_online.IsOn);
            while (_online.TakeNotice() is string notice) Announce(notice);
            if (!isChanged) return;

            _needsRefresh = true;
            var game = _online.Table;
            if (_online.Problem != null) LookForUpdate(ShortestUpdateInterval); // It may be that the others have a newer version.
            if (game != null && game != _onlineGame) ShowOnlineGame(game, "");
            else if (game == null && _onlineGame != null) EndOnlineGame();
            else if (!_online.IsOn && _online.Problem != null && !_isAtTable) _onlinePanel.Open();
            _onlinePanel.ShowState();
            if (_isAtTable) return;
            _match.ShowSetup();
            _menu.ShowState();
        }

        private void ShowOnlineGame(Table game, string note)
        {
            _onlineGame = game;
            _onlinePanel.Close();
            ShowGame(game, $"Newest first. You are {game.GetView().Seats[TableGame.You].Name}.", note);
        }

        /// <summary>The connection is over for good. The end of a game can still be looked at.</summary>
        private void EndOnlineGame()
        {
            var wasShown = IsOnlineGame;
            _onlineGame = null;
            if (!wasShown) return;
            if (_isAtTable && _game.IsOver)
            {
                SetStatus(_online.Problem ?? "");
                return;
            }
            _game = null;
            if (_isAtTable) OpenMenu();
            if (_online.Problem != null) _onlinePanel.Open();
        }

        private bool StartOnlineGame(IReadOnlyDictionary<string, CardDefinition> practiceCards, string note)
        {
            if (!_online.StartGame(fixedSeed != 0 ? fixedSeed : CreateSecretSeed(), practiceCards, CreatePace())) return false;
            ShowOnlineGame(_online.Table, note);
            return true;
        }

        /// <summary>Whoever knows the seed knows everybody's cards, so it is not shown either.</summary>
        private static int CreateSecretSeed()
        {
            var bytes = new byte[4];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return BitConverter.ToInt32(bytes, 0);
        }
    }
}

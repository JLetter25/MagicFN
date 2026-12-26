using System.Collections;
using System.Linq;
using Commander.Client;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // The settings window, what the settings change, the sounds, and the time that is left in your turn.
    public sealed partial class GameTable
    {
        private const string MatchKey = "Commander.Match";
        private const string LocalKey = "Commander.Local";

        /// <summary>From here on the time is shown in red.</summary>
        private const float ShortTime = 15;

        /// <summary>For how long, in seconds, the game waits until the window has its new size.</summary>
        private const float ResizeTime = 2;

        private Coroutine _placing;
        private LocalSettings _local;
        private GameAudio _audio;
        private SettingsPanel _settings;
        private TablePace _pace;
        private Label _turnTime;

        private void LoadSettings()
        {
            EarlierName.BringSettings();
            _setup.Match = MatchSettings.FromText(PlayerPrefs.GetString(MatchKey), PlayerPrefs.GetString(LocalKey));
            _local = LocalSettings.FromText(PlayerPrefs.GetString(LocalKey));
            _audio = new GameAudio(_local, gameObject);
            ApplyLocalSettings();
            if (_local.Width > 0 || FindOtherMonitor() != null) ApplyDisplay();
        }

        private void UnloadSettings()
        {
            if (_local != null) SaveSettings();
            _audio?.Dispose();
            _audio = null;
            _settings = null;
        }

        /// <summary>After a change in the lobby.</summary>
        private void KeepLobbySettings()
        {
            ApplyLocalSettings(); // For the time to respond.
            SaveSettings();
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetString(MatchKey, _setup.Match.ToText());
            PlayerPrefs.SetString(LocalKey, _local.ToText());
            PlayerPrefs.Save();
        }

        /// <summary>Goes on top of everything else, so it is added last.</summary>
        private void AddSettingsPanel(VisualElement root)
        {
            _settings = new SettingsPanel(_setup, _local, _ownPictures, _stylePictures, FindFitting, ApplyLocalSettings, ApplyDisplay, _audio.Play, () =>
            {
                SaveSettings();
                _match.ShowSetup(); // Another limit or list of banned cards can decide whether a game may start.
            }, () => _updater?.IsBeta == true);
            root.Add(_settings);
        }

        private void AddTurnTime(VisualElement bar) => _turnTime = bar.Add(new Label { name = "turn-time" }, "turn-time");

        private void OpenSettings() => _settings.Open(isGameRunning: _isAtTable && !_game.IsOver, isGuest: _online.IsGuest);

        private void ToggleSettingsWithEscape()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame != true) return;
            if (_settings.IsOpen) _settings.Close();
            else if (_help.IsOpen) _help.Close();
            else if (_stats.IsOpen) _stats.Close();
            else if (_onlinePanel.IsOpen) _onlinePanel.Close();
            else if (!_isAtTable && _match.IsOpen) OpenMainMenu();
            else if (_isAtTable && _selected != null) CloseCardMenu();
            else OpenSettings();
        }

        private void ApplyLocalSettings()
        {
            // The limit does nothing while Unity waits for the screen.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _local.FrameRate;
            _audio.ApplyVolume();
            if (_pace != null) (_pace.Response, _pace.StopsEverywhere) = (_setup.Match.ResponseSeconds, _local.StopsEverywhere);
            _online?.SetStopsEverywhere(_local.StopsEverywhere);
            ShowEveryStep();
            ApplyStyle();
        }

        /// <summary>The monitor that was chosen, if the game is on another one now. Null when it is there already or not connected.</summary>
        private DisplayInfo? FindOtherMonitor()
        {
            if (Application.isEditor) return null;
            var monitors = SettingsPanel.FindMonitors();
            return _local.FindMonitor(monitors.Select(m => m.name).ToList()) is int place && !monitors[place].Equals(Screen.mainWindowDisplayInfo) ? monitors[place] : (DisplayInfo?)null;
        }

        private void ApplyDisplay()
        {
            if (Application.isEditor) return; // The editor decides the size.
            if (_placing != null) StopCoroutine(_placing);
            _placing = StartCoroutine(PlaceWindow());
        }

        /// <summary>Goes to the chosen monitor and takes the chosen size there. Both take several frames.</summary>
        private IEnumerator PlaceWindow()
        {
            // The size has to fit the monitor that the game is on in the end, so moving comes first. Unity keeps full screen on the way.
            if (FindOtherMonitor() is DisplayInfo other)
            {
                yield return Screen.MoveMainWindowTo(other, new Vector2Int(Mathf.Max(0, other.workArea.x), Mathf.Max(0, other.workArea.y)));
                yield return null;
            }
            // Of the monitor that the game is on, which need not be the main one.
            var monitor = Screen.mainWindowDisplayInfo;
            var (width, height) = _local.FindSize(monitor.width, monitor.height);
            Screen.SetResolution(width, height, _local.IsFullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
            // The size changes at the end of the frame, or later when the game enters or leaves the full screen.
            var until = Time.unscaledTime + ResizeTime;
            do yield return null;
            while (Time.unscaledTime < until && (Screen.fullScreen != _local.IsFullscreen || Screen.width != width || Screen.height != height));
            yield return null;
            if (!Screen.fullScreen) yield return CenterWindow(width, height);
            _placing = null;
            if (_settings?.IsOpen == true) _settings.ShowDisplay(); // It says which monitor and sizes there are.
        }

        /// <summary>A window grows from where it is, and its edges could leave the screen, with the button that closes it.</summary>
        private static IEnumerator CenterWindow(int width, int height)
        {
            var monitor = Screen.mainWindowDisplayInfo;
            var free = monitor.workArea;
            yield return Screen.MoveMainWindowTo(monitor, new Vector2Int(free.x + Mathf.Max(0, (free.width - width) / 2), free.y + Mathf.Max(0, (free.height - height) / 2)));
        }

        private TablePace CreatePace() => _pace = new TablePace
        {
            Response = _setup.Match.ResponseSeconds, StopsEverywhere = _local.StopsEverywhere, BotAction = botSeconds, Turn = _setup.Match.TurnSeconds, TimeOuts = _setup.Match.TimeOuts
        };

        private void PlaySounds()
        {
            foreach (var sound in _game.TakeSounds()) _audio.Play(sound);
        }

        private void ShowTurnTime()
        {
            var left = _game.TurnTimeLeft;
            _turnTime.style.display = left == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (left == null) return;
            _turnTime.text = MatchSettings.FormatTime(left.Value) + (_game.TimeOutsLeft > 0 ? $" +{_game.TimeOutsLeft}" : "");
            _turnTime.tooltip = $"Your time in this turn, and {_game.TimeOutsLeft} time-outs of 30 seconds";
            _turnTime.EnableInClassList("turn-time--short", left < ShortTime && _game.IsWaitingForYou);
        }
    }
}

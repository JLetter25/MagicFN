using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The settings, in one window over the menu or the table: the rules of the next match, and what only concerns you.
    /// Everything counts as soon as it is changed, so there is nothing to confirm.
    /// </summary>
    internal sealed class SettingsPanel : VisualElement
    {
        private const string StyleSheetResource = "SettingsPanel";

        private enum Tab { Match, Play, Styles, Sound, Display }

        private static readonly (Tab Value, string Name)[] Tabs = { (Tab.Match, "Match Rules"), (Tab.Play, "Your Game"), (Tab.Styles, "Mats & Backs"), (Tab.Sound, "Sound"), (Tab.Display, "Display") };

        private static readonly (int Value, string Name)[] InterfaceSizes = { (85, "Small"), (100, "Normal"), (120, "Large") };

        private static readonly (SoundType Value, string Name)[] Sounds =
        {
            (SoundType.Creature, "Creatures"), (SoundType.CreatureDamage, "Damage to creatures"), (SoundType.PlayerDamage, "Damage to players"),
            (SoundType.BoardWipe, "Board wipes"), (SoundType.Instant, "Instants"), (SoundType.Sorcery, "Sorceries")
        };

        private readonly GameSetup _setup;
        private readonly LocalSettings _local;
        private readonly OwnPictures _ownPictures;
        private readonly StylePictures _stylePictures;
        private readonly Func<StyleKind, Texture2D> _findFitting;
        private readonly Action _onLocalChange;
        private readonly Action _onDisplayChange;
        private readonly Action<SoundType> _onListen;
        private readonly Action _onClose;
        private readonly Func<bool> _isBeta;
        private readonly Dictionary<Tab, Button> _tabs = new Dictionary<Tab, Button>();
        private readonly Label _note;
        private readonly ScrollView _rows;
        private Tab _tab;
        private bool _isGameRunning;
        private bool _isGuest;

        /// <param name="setup">Has the settings of the next match.</param>
        /// <param name="local">What only concerns you.</param>
        /// <param name="ownPictures">The mats and card backs that you have added.</param>
        /// <param name="stylePictures">Loads all mats and card backs.</param>
        /// <param name="findFitting">The mat and the card back that fit your deck.</param>
        /// <param name="onLocalChange">After a change of volume, speed or time to respond.</param>
        /// <param name="onDisplayChange">After a change of the resolution or of full screen.</param>
        /// <param name="onListen">Plays a sound that was turned on.</param>
        /// <param name="onClose">After the window is closed.</param>
        /// <param name="isBeta">Tells whether this app is a beta itself.</param>
        public SettingsPanel(GameSetup setup, LocalSettings local, OwnPictures ownPictures, StylePictures stylePictures, Func<StyleKind, Texture2D> findFitting, Action onLocalChange, Action onDisplayChange, Action<SoundType> onListen, Action onClose, Func<bool> isBeta)
        {
            _setup = setup;
            _local = local;
            _ownPictures = ownPictures;
            _stylePictures = stylePictures;
            _findFitting = findFitting;
            _onLocalChange = onLocalChange;
            _onDisplayChange = onDisplayChange;
            _onListen = onListen;
            _onClose = onClose;
            _isBeta = isBeta;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("window-back");
            name = "settings";

            var window = this.Add(new VisualElement(), "settings-window");
            window.AddToClassList("window");
            var top = window.Add(new VisualElement(), "settings-top");
            top.Add(new Label("Settings"), "title").AddToClassList("settings-title");
            foreach (var tab in Tabs) _tabs[tab.Value] = top.Add(new Button(() => ShowTab(tab.Value)) { text = tab.Name, name = tab.Value.ToString().ToLowerInvariant() + "-tab" }, "choice");
            top.Add(new VisualElement(), "settings-space");
            top.Add(new Button(Close) { text = "Done", name = "close-settings" }, "primary-button");
            _note = window.Add(new Label(), "note");
            _rows = window.Add(new ScrollView(), "settings-rows");
            style.display = DisplayStyle.None;
        }

        public bool IsOpen => style.display == DisplayStyle.Flex;

        /// <param name="isGameRunning">True when the match settings come too late for the game at the table.</param>
        /// <param name="isGuest">True when somebody else decides about the match.</param>
        public void Open(bool isGameRunning, bool isGuest)
        {
            _isGuest = isGuest;
            _isGameRunning = isGameRunning;
            style.display = DisplayStyle.Flex;
            // At the table, the match can no longer be changed.
            ShowTab(isGameRunning || isGuest ? Tab.Play : Tab.Match);
        }

        /// <summary>The same window, for choosing a mat and a card back.</summary>
        public void OpenStyles(bool isGameRunning, bool isGuest)
        {
            Open(isGameRunning, isGuest);
            ShowTab(Tab.Styles);
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
            _onClose();
        }

        private void ShowTab(Tab tab)
        {
            _tab = tab;
            foreach (var button in _tabs) button.Value.EnableInClassList("choice--on", button.Key == tab);
            _rows.scrollOffset = Vector2.zero;
            _note.text = tab == Tab.Match ? _isGuest ? "Your own rules count when you host or play alone. In this game the host's rules count." : _isGameRunning ? "These count from the next game. Only the time to respond counts at once." : "The rules of the next game." : tab == Tab.Styles ? "Everybody at the table sees them. You can change them at any time." : "Only for you, and right away.";
            Rebuild();
        }

        /// <summary>Called when a change adds or removes a row, but not while a slider moves, because that would let go of it.</summary>
        private void Rebuild()
        {
            _rows.Clear();
            if (_tab == Tab.Match) BuildMatch(_setup.Match);
            else if (_tab == Tab.Play) BuildPlay();
            else if (_tab == Tab.Styles) BuildStyles();
            else if (_tab == Tab.Sound) BuildSound();
            else BuildDisplay();
        }

        // ---------------------------------------------------------------- The tabs

        private void BuildMatch(MatchSettings match)
        {
            AddSlider("Starting life", 1, MatchSettings.MostStartingLife, match.StartingLife, value => match.StartingLife = value);
            AddChoices("Time to respond", MatchChoices.ResponseTimes, () => match.ResponseSeconds, value => ChangeLocal(() => match.ResponseSeconds = value),
                "How long cards glow when somebody can answer. The same for everybody.");
            AddChoices("Highest bracket", MatchChoices.Brackets, () => match.HighestBracket, value => match.HighestBracket = value, MatchChoices.ExplainBrackets(match.HighestBracket));
            AddSwitch("Allow banned cards", match.AllowsBannedCards, value => match.AllowsBannedCards = value, "Cards on the official Commander ban list.");
            AddChoices("Mulligans", MatchChoices.Mulligans, () => match.Mulligans, value => match.Mulligans = value, "Official: the first one is free with three or more players.");

            AddSwitch("Commander damage", match.HasCommanderDamage, value => match.HasCommanderDamage = value);
            if (match.HasCommanderDamage) AddSlider("Damage to lose", 1, MatchSettings.MostCommanderDamage, match.CommanderDamage, value => match.CommanderDamage = value);

            AddSwitch("Poison counters", match.HasPoison, value => match.HasPoison = value, "When off, nobody loses to poison.");
            if (match.HasPoison) AddSlider("Counters to lose", 1, MatchSettings.MostPoison, match.Poison, value => match.Poison = value);

            AddChoices("Turn timer", MatchChoices.TurnTimes, () => match.TurnSeconds, value => match.TurnSeconds = value, "Runs only while the game waits for you.");
            if (match.TurnSeconds > 0)
            {
                var counts = Enumerable.Range(0, MatchSettings.MostTimeOuts + 1).Select(i => (i, i.ToString())).ToArray();
                AddChoices("Time-outs", counts, () => match.TimeOuts, value => match.TimeOuts = value, "Each adds 30 seconds when your time runs out. After the last one your turn ends.");
            }

            var names = AddRow("Also ban", "One card name per line.").Add(new TextField { multiline = true, name = "banned-cards" }, "text-field");
            names.AddToClassList("settings-names");
            names.SetValueWithoutNotify(string.Join("\n", match.BannedCards));
            names.RegisterValueChangedCallback(e =>
            {
                if (e.target == names) match.BannedCards = e.newValue.Split('\n');
            });

            _rows.Add(new Button(() =>
            {
                ChangeLocal(() => _setup.Match = new MatchSettings());
                Rebuild();
            }) { text = "Back to Official Rules", name = "official-rules" }, "plain-button").AddToClassList("settings-reset");
        }

        private void BuildPlay()
        {
            AddSwitch("Stop at every step", _local.StopsEverywhere, value => ChangeLocal(() => _local.StopsEverywhere = value), "Also in quiet steps, after your own spells, and for choices that hardly ever matter, such as the order of cards on the bottom of your library. E switches it at the table.");
            AddSwitch("Explain words", _local.ExplainsWords, value => ChangeLocal(() => _local.ExplainsWords = value), "What the words on the card you point at mean, and the keywords of what you choose.");
            AddChoices("Animations", new[] { (0, "Off"), (1, "Normal"), (2, "Fast") }, () => _local.AnimationSpeed, value => ChangeLocal(() => _local.AnimationSpeed = value),
                "How cards move. The game waits until they have arrived.");
            AddSwitch("Special effects", _local.ShowsEffects, value => ChangeLocal(() => _local.ShowsEffects = value), "Light and sparks for spells, hits and large moments, and a table that shakes a little. The game never waits for them.");
            AddSwitch("Update by itself", _local.UpdatesItself, value => ChangeLocal(() => _local.UpdatesItself = value), "Gets new versions from GitHub, and installs them when you quit.");
            if (_local.UpdatesItself)
            {
                AddChoices("Versions", new[] { (false, "Stable"), (true, "Beta") }, () => _local.GetsBetas ?? _isBeta(), value => ChangeLocal(() => _local.GetsBetas = value),
                    "Beta gets new things first, and has more mistakes. Friends should choose the same.");
            }
        }

        private void BuildStyles()
        {
            AddRow("Play mat", null).Add(new StylePicker(StyleKind.Mat, _ownPictures, _stylePictures, _findFitting(StyleKind.Mat), () => _local.Mat, value => ChangeLocal(() => _local.Mat = value)));
            AddRow("Card back", null).Add(new StylePicker(StyleKind.Back, _ownPictures, _stylePictures, _findFitting(StyleKind.Back), () => _local.Back, value => ChangeLocal(() => _local.Back = value)));
            AddSwitch("Others' pictures", _local.ShowsOtherPictures, value => ChangeLocal(() => _local.ShowsOtherPictures = value),
                "Shows the pictures that other players have added themselves. When off, you see one that fits their deck.");
        }

        private void BuildSound()
        {
            AddSlider("Volume", 0, 100, _local.Volume, value => ChangeLocal(() => _local.Volume = value));
            AddSlider("Music", 0, 100, _local.MusicVolume, value => ChangeLocal(() => _local.MusicVolume = value));
            AddSlider("Sound effects", 0, 100, _local.EffectsVolume, value => ChangeLocal(() => _local.EffectsVolume = value));

            var sounds = AddRow("Sounds", null);
            foreach (var sound in Sounds)
            {
                var toggle = sounds.Add(new Toggle { text = sound.Name, name = "sound-" + sound.Value }, "option");
                toggle.AddToClassList("settings-sound");
                toggle.SetValueWithoutNotify(_local.IsOn(sound.Value));
                toggle.RegisterValueChangedCallback(e =>
                {
                    ChangeLocal(() => _local.Turn(sound.Value, e.newValue));
                    if (e.newValue) _onListen(sound.Value);
                });
            }

        }

        private void BuildDisplay()
        {
            var sizes = InterfaceSizes.Where(s => s.Value <= 100 || GetScale(s.Value) > GetScale(100)).ToArray();
            AddChoices("Interface size", sizes, () => Math.Min(_local.InterfaceSize, sizes.Max(s => s.Value)), value => ChangeLocal(() => _local.InterfaceSize = value),
                sizes.Length < InterfaceSizes.Length ? "Text and buttons. This window has no room for larger ones." : "Text and buttons. Smaller ones leave more room for the cards.");
            AddSlider("Frame rate limit", LocalSettings.SlowestFrameRate, LocalSettings.FastestFrameRate, _local.FrameRate, value => ChangeLocal(() => _local.FrameRate = value));
            if (Application.isEditor)
            {
                AddRow("Resolution", "The Unity editor decides the size of the game. This can be changed in the finished app.");
                return;
            }
            AddSwitch("Full screen", _local.IsFullscreen, value =>
            {
                _local.IsFullscreen = value;
                _onDisplayChange();
            });
            var monitors = FindMonitors();
            if (monitors.Count > 1)
            {
                // The one that the game is on is marked, also after it was moved there in another way.
                var names = LocalSettings.NameMonitors(monitors.Select(m => (m.name, m.width, m.height)));
                AddChoices("Monitor", names.Select((n, i) => (i, n)).ToArray(), () => monitors.IndexOf(Screen.mainWindowDisplayInfo), value =>
                {
                    _local.SetMonitor(monitors[value].name, value);
                    _onDisplayChange();
                }, "Where the game is shown, now and when it starts.");
            }
            // Buttons, because Unity's own list opens outside of the window, without our look, and over other settings.
            var monitor = Screen.mainWindowDisplayInfo;
            var resolutions = LocalSettings.ChooseSizes(Screen.resolutions.Select(r => (r.width, r.height)), monitor.width, monitor.height, (_local.Width, _local.Height));
            AddChoices("Resolution", resolutions.Select(s => (s, s.Width == 0 ? "Automatic" : $"{s.Width} x {s.Height}")).ToArray(), () => (_local.Width, _local.Height), value =>
            {
                _local.SetResolution(value.Width, value.Height);
                _onDisplayChange();
            }, "Automatic is the sharpest. A window is never larger than the screen.");
        }

        /// <summary>All monitors, in the order of the computer.</summary>
        internal static List<DisplayInfo> FindMonitors()
        {
            var monitors = new List<DisplayInfo>();
            Screen.GetDisplayLayout(monitors);
            return monitors;
        }

        /// <summary>After the window has moved, which takes a moment.</summary>
        public void ShowDisplay()
        {
            if (_tab == Tab.Display) Rebuild();
        }

        private static float GetScale(int percent) => ScreenScale.Find(Screen.width, Screen.height, percent);

        private void ChangeLocal(Action change)
        {
            change();
            _onLocalChange();
        }

        // ---------------------------------------------------------------- Rows

        /// <returns>The place for the controls, to the right of the name.</returns>
        private VisualElement AddRow(string text, string note)
        {
            var row = _rows.Add(new VisualElement(), "settings-row");
            row.Add(new Label(text), "settings-name");
            var right = row.Add(new VisualElement(), "settings-value");
            var controls = right.Add(new VisualElement(), "settings-controls");
            if (note != null) right.Add(new Label(note), "note");
            return controls;
        }

        private void AddChoices<T>(string text, IReadOnlyList<(T Value, string Name)> choices, Func<T> get, Action<T> set, string note)
        {
            var row = AddRow(text, note);
            foreach (var choice in choices)
            {
                var button = row.Add(new Button(() =>
                {
                    set(choice.Value);
                    Rebuild();
                }) { text = choice.Name }, "choice");
                button.AddToClassList("settings-choice");
                button.EnableInClassList("choice--on", EqualityComparer<T>.Default.Equals(get(), choice.Value));
            }
        }

        private void AddSwitch(string text, bool value, Action<bool> set, string note = null)
        {
            var toggle = AddRow(text, note).Add(new Toggle { text = value ? "On" : "Off" }, "option");
            toggle.SetValueWithoutNotify(value);
            toggle.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                Rebuild();
            });
        }

        private void AddSlider(string text, int least, int most, int value, Action<int> set)
        {
            var row = AddRow(text, null);
            var slider = row.Add(new SliderInt(least, most), "slider");
            slider.AddToClassList("settings-slider");
            var number = row.Add(new Label(value.ToString()), "settings-number");
            slider.SetValueWithoutNotify(value);
            slider.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                number.text = e.newValue.ToString();
            });
        }
    }
}

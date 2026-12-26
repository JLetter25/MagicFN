using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>What only concerns you: the flow of your game, the picture and the sound. Volumes go from 0 to 100.</summary>
    public sealed class LocalSettings
    {
        public const int SlowestFrameRate = 30;
        public const int FastestFrameRate = 240;
        public const int SmallestInterface = 80;
        public const int LargestInterface = 140;

        /// <summary>In parts of the screen. The rest is for the title bar and the task bar.</summary>
        private const float LargestWindow = 0.85f;

        // The interface does not fit well on less, and more sizes than this only make it hard to choose.
        private const int SmallestWidth = 1280;
        private const int SmallestHeight = 720;
        private const int MostSizes = 11;
        private const float SameShape = 0.02f;

        private readonly Dictionary<string, int> _deckBrackets = new Dictionary<string, int>();
        private readonly HashSet<SoundType> _silent = new HashSet<SoundType>();
        private int _frameRate = 60;
        private int _interfaceSize = 100;
        private int _animationSpeed = 1;
        private int _volume = 80;
        private int _musicVolume = 30;
        private int _effectsVolume = 80;

        /// <summary>See <see cref="TablePace.StopsEverywhere"/>.</summary>
        public bool StopsEverywhere { get; set; }

        /// <summary>Explains the words on a card below its picture.</summary>
        public bool ExplainsWords { get; set; } = true;

        /// <summary>Looks for new versions of the app, and installs them.</summary>
        public bool UpdatesItself { get; set; } = true;

        /// <summary>
        /// Also gets versions that are still being tried. Null until somebody chooses: then an app that is a beta itself goes on
        /// with betas, and any other one with stable versions.
        /// </summary>
        public bool? GetsBetas { get; set; }

        /// <summary>1 is normal, 2 is twice as fast, and 0 shows cards at their new places at once.</summary>
        public int AnimationSpeed { get => _animationSpeed; set => _animationSpeed = Math.Max(0, Math.Min(2, value)); }

        /// <summary>Light, sparks, and a table that shakes. Without them cards and arrows still move.</summary>
        public bool ShowsEffects { get; set; } = true;

        /// <summary>Your play mat and card back.</summary>
        public StyleChoice Mat { get; set; }
        public StyleChoice Back { get; set; }

        /// <summary>Shows the pictures that other players have added themselves.</summary>
        public bool ShowsOtherPictures { get; set; } = true;

        /// <summary>In pixels. 0 when none was chosen, see <see cref="FindSize"/>.</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }
        public bool IsFullscreen { get; set; } = true;

        /// <summary>The name of the monitor that was chosen for the game. Empty until somebody chooses: then the computer decides.</summary>
        public string Monitor { get; private set; } = "";

        /// <summary>Its place among all of them, because two of the same make can have the same name.</summary>
        public int MonitorNumber { get; private set; }

        public void SetMonitor(string name, int number)
        {
            Monitor = (name ?? "").Trim();
            MonitorNumber = Monitor.Length > 0 ? Math.Max(0, number) : 0;
        }

        /// <summary>Which of the monitors that are there now is the chosen one. Null without a choice, or while it is not connected.</summary>
        public int? FindMonitor(IReadOnlyList<string> names)
        {
            if (Monitor.Length == 0) return null;
            if (MonitorNumber < names.Count && names[MonitorNumber]?.Trim() == Monitor) return MonitorNumber;
            var place = names.ToList().FindIndex(n => n?.Trim() == Monitor);
            return place < 0 ? (int?)null : place;
        }

        /// <summary>How large text and buttons are, in percent of the usual size on this screen.</summary>
        public int InterfaceSize { get => _interfaceSize; set => _interfaceSize = Math.Max(SmallestInterface, Math.Min(LargestInterface, value)); }

        /// <summary>The most pictures per second.</summary>
        public int FrameRate { get => _frameRate; set => _frameRate = Math.Max(SlowestFrameRate, Math.Min(FastestFrameRate, value)); }

        /// <summary>Of everything.</summary>
        public int Volume { get => _volume; set => _volume = Percent(value); }
        public int MusicVolume { get => _musicVolume; set => _musicVolume = Percent(value); }
        public int EffectsVolume { get => _effectsVolume; set => _effectsVolume = Percent(value); }

        /// <summary>From 0 to 1, for the speakers.</summary>
        public float MusicLoudness => Volume * MusicVolume / 10000f;

        /// <summary>From 0 to 1, and 0 for a sound that is turned off.</summary>
        public float GetLoudness(SoundType type) => IsOn(type) ? Volume * EffectsVolume / 10000f : 0;

        public bool IsOn(SoundType type) => !_silent.Contains(type);

        public void Turn(SoundType type, bool isOn)
        {
            if (isOn) _silent.Remove(type);
            else _silent.Add(type);
        }

        /// <summary>The bracket that you gave one of your decks, or null.</summary>
        /// <param name="deckId">See <see cref="DeckList.SourceId"/>.</param>
        public int? GetDeckBracket(string deckId) => _deckBrackets.TryGetValue(deckId, out var bracket) ? bracket : (int?)null;

        public void SetDeckBracket(string deckId, int? bracket)
        {
            if (bracket >= CommanderBrackets.Lowest && bracket <= CommanderBrackets.Highest) _deckBrackets[deckId] = bracket.Value;
            else _deckBrackets.Remove(deckId);
        }

        public void SetResolution(int width, int height)
        {
            var isSize = width > 0 && height > 0;
            Width = isSize ? width : 0;
            Height = isSize ? height : 0;
        }

        /// <summary>
        /// The size to draw in. The whole screen is filled in its own resolution unless another was chosen, and a window is
        /// small enough that its edges stay on the screen.
        /// </summary>
        /// <param name="screenWidth">Of the monitor, in pixels.</param>
        /// <param name="screenHeight">Of the monitor, in pixels.</param>
        public (int Width, int Height) FindSize(int screenWidth, int screenHeight)
        {
            var (width, height) = Width > 0 ? (Width, Height) : (screenWidth, screenHeight);
            var part = IsFullscreen ? 1 : LargestWindow;
            var fit = Math.Min(1, Math.Min(screenWidth * part / width, screenHeight * part / height));
            return ((int)Math.Round(width * fit), (int)Math.Round(height * fit));
        }

        /// <summary>The sizes to choose from: 0 by 0 for no choice, then those of the monitor from large to small.</summary>
        /// <param name="offered">What the monitor can show, in any order. The same size can be in it for several frame rates.</param>
        /// <param name="chosen">Stays in the list, also when this monitor does not have it.</param>
        public static IReadOnlyList<(int Width, int Height)> ChooseSizes(IEnumerable<(int Width, int Height)> offered, int screenWidth, int screenHeight, (int Width, int Height) chosen)
        {
            var sizes = offered.Where(s => s.Width >= SmallestWidth && s.Height >= SmallestHeight && s.Width <= screenWidth && s.Height <= screenHeight)
                .Distinct().OrderByDescending(s => (long)s.Width * s.Height).ToList();
            // Another shape than the screen has would leave black bars.
            var fitting = sizes.Where(s => Math.Abs((float)s.Width / s.Height * screenHeight / screenWidth - 1) < SameShape).ToList();
            var listed = (fitting.Count > 1 ? fitting : sizes).Take(MostSizes);
            // Each keeps its place whichever is chosen, so that the buttons do not move under the mouse.
            return new[] { (0, 0) }.Concat(listed.Append(chosen).Where(s => s.Item1 > 0).Distinct().OrderByDescending(s => (long)s.Item1 * s.Item2)).ToList();
        }

        /// <summary>What to call the monitors in a list. The names of Windows are no help, such as "\\.\DISPLAY1", and they can be the same.</summary>
        public static IReadOnlyList<string> NameMonitors(IEnumerable<(string Name, int Width, int Height)> monitors) => monitors.Select((m, i) =>
        {
            var name = m.Name?.Trim() ?? "";
            return $"{i + 1}: {(name.Length == 0 || name.StartsWith("\\\\", StringComparison.Ordinal) ? "" : name + ", ")}{m.Width} x {m.Height}";
        }).ToList();

        public string ToText()
        {
            var text = new SettingsText();
            text.Set("stops-everywhere", StopsEverywhere);
            text.Set("explains-words", ExplainsWords);
            text.Set("animation-speed", AnimationSpeed);
            text.Set("special-effects", ShowsEffects);
            text.Set("updates", UpdatesItself);
            text.Set("mat", new[] { Mat.ToString() });
            text.Set("back", new[] { Back.ToString() });
            text.Set("other-pictures", ShowsOtherPictures);
            if (GetsBetas is bool getsBetas) text.Set("betas", getsBetas);
            text.Set("width", Width);
            text.Set("height", Height);
            text.Set("fullscreen", IsFullscreen);
            text.Set("monitor", new[] { Monitor }.Where(m => m.Length > 0));
            text.Set("monitor-number", MonitorNumber);
            text.Set("frame-rate", FrameRate);
            text.Set("interface-size", InterfaceSize);
            text.Set("volume", Volume);
            text.Set("music", MusicVolume);
            text.Set("effects", EffectsVolume);
            text.Set("deck-brackets", _deckBrackets.Select(d => $"{d.Value} {d.Key}"));
            text.Set("silent", _silent.Select(s => s.ToString()));
            return text.ToString();
        }

        public static LocalSettings FromText(string saved)
        {
            var text = new SettingsText(saved);
            var settings = new LocalSettings();
            settings.StopsEverywhere = text.Get("stops-everywhere", settings.StopsEverywhere);
            settings.ExplainsWords = text.Get("explains-words", settings.ExplainsWords);
            settings.AnimationSpeed = text.Get("animation-speed", settings.AnimationSpeed);
            settings.ShowsEffects = text.Get("special-effects", settings.ShowsEffects);
            settings.UpdatesItself = text.Get("updates", settings.UpdatesItself);
            settings.Mat = StyleChoice.Parse(StyleKind.Mat, text.GetLines("mat").FirstOrDefault());
            settings.Back = StyleChoice.Parse(StyleKind.Back, text.GetLines("back").FirstOrDefault());
            settings.ShowsOtherPictures = text.Get("other-pictures", settings.ShowsOtherPictures);
            var betas = text.Get("betas", -1);
            if (betas >= 0) settings.GetsBetas = betas > 0;
            settings.SetResolution(text.Get("width", 0), text.Get("height", 0));
            settings.IsFullscreen = text.Get("fullscreen", settings.IsFullscreen);
            settings.SetMonitor(text.GetLines("monitor").FirstOrDefault(), text.Get("monitor-number", 0));
            settings.FrameRate = text.Get("frame-rate", settings.FrameRate);
            settings.InterfaceSize = text.Get("interface-size", settings.InterfaceSize);
            settings.Volume = text.Get("volume", settings.Volume);
            settings.MusicVolume = text.Get("music", settings.MusicVolume);
            settings.EffectsVolume = text.Get("effects", settings.EffectsVolume);
            foreach (var line in text.GetLines("deck-brackets"))
            {
                if (line.Length > 2 && line[1] == ' ' && char.IsDigit(line[0])) settings.SetDeckBracket(line.Substring(2), line[0] - '0');
            }
            foreach (var name in text.GetLines("silent"))
            {
                if (Enum.TryParse(name, out SoundType type)) settings.Turn(type, false);
            }
            return settings;
        }

        private static int Percent(int value) => Math.Max(0, Math.Min(100, value));
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>
    /// Named values as text, one per line, for remembering settings. A value that is missing or makes no sense counts as
    /// not set, so settings from an older or newer version never stop the game.
    /// </summary>
    internal sealed class SettingsText
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>();

        public SettingsText(string text = null)
        {
            foreach (var line in (text ?? "").Split('\n'))
            {
                var split = line.IndexOf('=');
                if (split > 0) _values[line.Substring(0, split)] = line.Substring(split + 1).TrimEnd('\r');
            }
        }

        public void Set(string name, int value) => _values[name] = value.ToString(CultureInfo.InvariantCulture);
        public void Set(string name, bool value) => Set(name, value ? 1 : 0);
        public void Set(string name, IEnumerable<string> lines) => _values[name] = string.Join("|", lines.Select(Uri.EscapeDataString));

        public int Get(string name, int other) =>
            _values.TryGetValue(name, out var text) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : other;

        public bool Get(string name, bool other) => Get(name, other ? 1 : 0) != 0;

        public IReadOnlyList<string> GetLines(string name) => _values.TryGetValue(name, out var text)
            ? text.Split('|').Where(l => l.Length > 0).Select(Uri.UnescapeDataString).ToList()
            : (IReadOnlyList<string>)Array.Empty<string>();

        public override string ToString() => string.Join("\n", _values.Select(v => $"{v.Key}={v.Value}"));
    }
}

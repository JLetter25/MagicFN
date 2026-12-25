using System.Text.RegularExpressions;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>A mana cost as a row of round symbols, such as a 2 and two green ones for {2}{G}{G}.</summary>
    internal sealed class ManaCostView : VisualElement
    {
        private static readonly Regex Symbol = new Regex(@"\{([^}]+)\}");

        /// <summary>The colors of the symbols W, U, B, R and G, as in Look.uss.</summary>
        private static readonly (char Letter, string Color)[] Colors = { ('W', "#F7ECC4"), ('U', "#86BEF0"), ('B', "#BCA9C8"), ('R', "#F38E70"), ('G', "#82C88C") };
        private string _cost;

        public ManaCostView() => AddToClassList("mana-cost");

        /// <summary>Rules text without braces: colored letters for mana, and words for tapping. For labels with rich text.</summary>
        public static string ToReadable(string text) => Symbol.Replace(text ?? "", match =>
        {
            var symbol = match.Groups[1].Value;
            if (symbol == "T") return "Tap";
            if (symbol == "Q") return "Untap";
            var index = System.Array.FindIndex(Colors, c => c.Letter == symbol[0]);
            return index < 0 ? symbol : $"<color={Colors[index].Color}>{symbol}</color>";
        });

        public void Show(string cost)
        {
            if (cost == _cost) return;
            _cost = cost;
            Clear();
            foreach (Match match in Symbol.Matches(cost ?? ""))
            {
                // Symbols that can be paid in several ways, such as {W/U}, have the color of the first one.
                var text = match.Groups[1].Value;
                var label = this.Add(new Label(text.Replace("/", "")), "mana");
                label.EnableInClassList("mana--long", label.text.Length > 1);
                if ("WUBRG".IndexOf(text[0]) >= 0) label.AddToClassList("mana-" + text[0]);
            }
        }
    }
}

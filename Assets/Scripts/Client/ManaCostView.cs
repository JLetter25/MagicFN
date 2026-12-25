using System.Text.RegularExpressions;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>A mana cost as a row of round symbols, such as a 2 and two green ones for {2}{G}{G}.</summary>
    internal sealed class ManaCostView : VisualElement
    {
        private static readonly Regex Symbol = new Regex(@"\{([^}]+)\}");
        private string _cost;

        public ManaCostView() => AddToClassList("mana-cost");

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
                if ("WUBRG".IndexOf(text[0]) >= 0) label.AddToClassList("mana-" + text[0]);
            }
        }
    }
}

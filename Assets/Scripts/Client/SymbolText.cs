using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>Rules text with round mana symbols between its words, instead of {2}{G}. Text without symbols is one ordinary label.</summary>
    internal sealed class SymbolText : VisualElement
    {
        // A symbol, with others and what follows directly, such as the colon in "{2}{U}:", or a word.
        private static readonly Regex Piece = new Regex(@"[^\s{}]*(?:\{[^{}]+\}[^\s{}]*)+|\S+");
        private static readonly Regex Part = new Regex(@"\{(?<symbol>[^{}]+)\}|(?<text>[^{}]+)");
        private string _text = "";

        public SymbolText(string text = "")
        {
            AddToClassList("symbol-text");
            pickingMode = PickingMode.Ignore;
            this.text = text;
        }

        /// <summary>Named like the one of a label, which it stands for.</summary>
        public string text
        {
            get => _text;
            set
            {
                value = value ?? "";
                if (value == _text) return;
                _text = value;
                Clear();
                foreach (var line in value.Split('\n')) AddLine(line);
            }
        }

        private void AddLine(string line)
        {
            if (line.IndexOf('{') < 0)
            {
                AddWords(this, line, "symbol-text-plain");
                return;
            }
            var row = Child(this, "symbol-text-line");
            // Words in front of a symbol stay single, so that the line can break between them.
            foreach (Match piece in Piece.Matches(line))
            {
                if (piece.Value.IndexOf('{') < 0)
                {
                    AddWords(row, piece.Value, "symbol-text-word");
                    continue;
                }
                var group = Child(row, "symbol-text-group");
                foreach (Match part in Part.Matches(piece.Value))
                {
                    if (part.Groups["symbol"].Success) group.Add(ManaCostView.CreateSymbol(part.Groups["symbol"].Value));
                    else AddWords(group, part.Value, "symbol-text-part");
                }
            }
        }

        private static VisualElement Child(VisualElement parent, string className) => parent.Add(new VisualElement { pickingMode = PickingMode.Ignore }, className);

        private static void AddWords(VisualElement parent, string words, string className) => parent.Add(new Label(words) { pickingMode = PickingMode.Ignore }, className);
    }
}

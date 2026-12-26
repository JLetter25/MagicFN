using System;
using System.Text.RegularExpressions;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// A question that is written while the card is read, such as "Exile it?". What "it" or "that player" stands for is only known when it is asked. Then the question has the name in it.
    /// </summary>
    public sealed class Question
    {
        private readonly string _text;
        private readonly (string Words, Func<EffectContext, PlayerState, string> FindName)[] _names;

        /// <param name="text">With &lt;0&gt;, &lt;1&gt; and so on where the names belong.</param>
        /// <param name="names">How to find each name for the player who is asked, and the words that are there when that gives none.</param>
        internal Question(string text, params (string Words, Func<EffectContext, PlayerState, string> FindName)[] names)
        {
            _text = text;
            _names = names;
        }

        public static implicit operator Question(string text) => new Question(text);

        /// <summary>What to ask this player.</summary>
        internal string For(EffectContext context, PlayerState player)
        {
            // What was targeted gets its name first, because its description can have such words in it, too: "with mana value X or less".
            var text = context.FillIn(_text, Mark);
            for (var i = 0; i < _names.Length; i++) text = text.Replace($"<{i}>", _names[i].FindName(context, player) ?? _names[i].Words);
            return text;
        }

        private string Mark(string description)
        {
            for (var i = 0; i < _names.Length; i++) description = Regex.Replace(description, $@"\b{Regex.Escape(_names[i].Words)}\b", $"<{i}>");
            return description;
        }
    }
}

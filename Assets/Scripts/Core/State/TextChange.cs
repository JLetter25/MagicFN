using System;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    /// <summary>The kinds of words that cards replace in a text.</summary>
    internal enum WordKind
    {
        Color,
        BasicLandType,
        CreatureType
    }

    /// <summary>What one effect does to the text of an object (612). It never changes a name, and what is copied does not have it (707.2).</summary>
    internal sealed class TextChange
    {
        private readonly CardCharacteristics _box;
        private readonly (WordKind Kind, string From, string To) _words;

        /// <summary>The text box of another object instead of its own (612.5).</summary>
        public TextChange(CardCharacteristics box) => _box = box;

        /// <summary>One word instead of another of the same kind, everywhere in the text and in the type line (612.2).</summary>
        public TextChange(WordKind kind, string from, string to) => _words = (kind, from, to);

        /// <summary>Permanent means for as long as this is the same object.</summary>
        public Duration Lasts { get; set; } = Duration.Permanent;

        /// <summary>Whether it is over before that. Null when nothing else ends it.</summary>
        public Func<bool> IsOver { get; set; }

        public CardCharacteristics Apply(CardCharacteristics face) => _box != null ? face.WithTextOf(_box) : face.WithWord(_words.Kind, _words.From, _words.To);
    }
}

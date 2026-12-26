using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;

namespace Commander.Core.Engine
{
    /// <summary>Tokens of one kind, out of all those that an effect creates at the same moment.</summary>
    public sealed class TokenKind
    {
        public TokenKind(CardDefinition token, int count, bool isTapped = false)
        {
            Token = token;
            Count = count;
            IsTapped = isTapped;
        }

        internal TokenKind(CardSnapshot original, int count, bool isTapped, CopyChanges changes = null)
        {
            Original = original;
            Changes = changes;
            Count = count;
            IsTapped = isTapped;
        }

        /// <summary>Null for a copy of something.</summary>
        public CardDefinition Token { get; }
        public int Count { get; }
        public bool IsTapped { get; }

        /// <summary>What it copies, or null.</summary>
        internal CardSnapshot Original { get; }
        internal CopyChanges Changes { get; }

        internal string Name => Token?.Name ?? Original.Name;
        internal string TypeLine => Token?.TypeLine ?? Original.Face.With(Changes).TypeLine;

        /// <summary>Other tokens in their place. Whatever else the effect said, such as that they are tapped, still counts.</summary>
        internal TokenKind As(CardDefinition token) => new TokenKind(token, Count, IsTapped);
        internal TokenKind AsCopyOf(CardSnapshot original) => new TokenKind(original, Count, IsTapped);

        public override string ToString() => Original == null ? Wording.Count(Count, Name + " token") : Wording.Count(Count, "token") + " copying " + Name;
    }
}

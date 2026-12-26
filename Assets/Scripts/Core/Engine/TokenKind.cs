using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>Tokens of one kind, out of all those that an effect creates at the same moment.</summary>
    public sealed class TokenKind
    {
        private CardCharacteristics _face;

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

        /// <summary>What such a token is. All copies of the same kind share it.</summary>
        internal CardCharacteristics Face => _face ?? (_face = Original == null ? CardCharacteristics.Of(Token, 0) : Original.Face.With(Changes));

        /// <summary>Two Treasures are the same, but not a Golem with flying and a Golem with trample.</summary>
        internal bool IsSameAs(TokenKind other) => Original == null && other.Original == null && IsTapped == other.IsTapped && Token.Name == other.Token.Name && Token.TypeLine == other.Token.TypeLine &&
            Token.OracleText == other.Token.OracleText && Token.Power == other.Token.Power && Token.Toughness == other.Token.Toughness && Token.Colors.SequenceEqual(other.Token.Colors);

        /// <summary>Whether a copy of that permanent would be exactly this, so that nobody has to choose between them.</summary>
        internal bool IsCopyOf(CardInstance permanent)
        {
            var face = new CardSnapshot(permanent).Face;
            return Face == face || (Original == null && face == CardCharacteristics.Of(permanent.Definition, 0) && IsSameAs(new TokenKind(permanent.Definition, Count, IsTapped)));
        }

        internal TokenKind WithCount(int count) => Original == null ? new TokenKind(Token, count, IsTapped) : new TokenKind(Original, count, IsTapped, Changes) { _face = _face };

        /// <summary>Other tokens in their place. Whatever else the effect said, such as that they are tapped, still counts.</summary>
        internal TokenKind As(CardDefinition token) => new TokenKind(token, Count, IsTapped);
        internal TokenKind AsCopyOf(CardSnapshot original) => new TokenKind(original, Count, IsTapped);

        public override string ToString() => Original == null ? Wording.Count(Count, Token.Name + " token") : Wording.Count(Count, "token") + " copying " + Original.Name;
    }
}

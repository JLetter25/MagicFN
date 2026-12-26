using System;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>Which halves of a Room are unlocked. The permanent keeps this, also while it is a copy of something else (709.5c).</summary>
    [Flags]
    internal enum UnlockedHalves { None = 0, Left = 1, Right = 2, Both = 3 }

    /// <summary>
    /// All faces of one card, or of a copy of it. A token that copies a double-faced card has both of its faces (707.8a), a copy of a flip
    /// card can flip (707.3), and a copy of a Room has both doors (709.5b). The exceptions of what copied it count for every face.
    /// </summary>
    internal sealed class FaceSet
    {
        private readonly FaceSet _original;
        private readonly CopyChanges _changes;
        private readonly CardCharacteristics _self;
        private readonly CardCharacteristics[] _faces;

        private FaceSet(CardDefinition card)
        {
            Card = card;
            _faces = new CardCharacteristics[card.CardFaces.Length + 1 + SpecialFace.Count];
            IsSplit = card.Layout == "split" && card.CardFaces.Length == 2;
            IsRoom = IsSplit && card.CardFaces[0].TypeLine.Contains("Room");
        }

        private FaceSet(FaceSet original, CopyChanges changes, CardCharacteristics self) : this(original.Card) => (_original, _changes, _self) = (original, changes, self);

        /// <summary>The faces that are printed on a card. All copies of the card share its definition, so they are read only once.</summary>
        public static FaceSet Of(CardDefinition card) => card.Faces ?? (card.Faces = new FaceSet(card));

        /// <summary>The card with this printed on it, apart from exceptions.</summary>
        public CardDefinition Card { get; }
        public bool IsSplit { get; }
        public bool IsRoom { get; }
        public bool IsFlipCard => Card.Layout == "flip";

        /// <summary>Whether there is a spell in its text box of which a prepared creature gives a copy (723.2b).</summary>
        public bool IsPreparation => Card.Layout == "prepare";

        /// <summary>What a split card is everywhere but on the stack and on the battlefield (709.4), and also a spell that was cast with fuse.</summary>
        public CardCharacteristics BothHalves => this[Card.CardFaces.Length];

        /// <param name="index">A face, the number of faces for <see cref="BothHalves"/>, or one of <see cref="SpecialFace"/>.</param>
        public CardCharacteristics this[int index]
        {
            get
            {
                var place = index >= SpecialFace.First ? Card.CardFaces.Length + 1 + index - SpecialFace.First : index;
                return _faces[place] ?? (_faces[place] = Create(index));
            }
        }

        private CardCharacteristics Create(int index)
        {
            // Whatever it is, face down it is a 2/2 creature without a name, and nothing that is copied from that has another face.
            if (SpecialFace.IsFaceDown(index)) return CardCharacteristics.OfFaceDown(this[0], index);
            return (_original == null ? CardCharacteristics.Create(Card, index) : _original[index].Change(_changes, _self)).PutInto(this, index);
        }

        /// <param name="changes">The exceptions, or null.</param>
        /// <param name="self">What becomes the copy, for exceptions that keep something of it.</param>
        public FaceSet With(CopyChanges changes, CardCharacteristics self = null) => changes == null ? this : new FaceSet(this, changes, self);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// What a card can look like besides its printed faces. They are used like the number of a face, so everything that works
    /// with faces also works with them.
    /// </summary>
    internal static class SpecialFace
    {
        public const int First = 100;

        /// <summary>A Room with both of its doors unlocked.</summary>
        public const int RoomWithBothDoors = First;

        /// <summary>A Room that was not cast, so both of its doors are locked.</summary>
        public const int RoomWithoutDoors = First + 1;

        /// <summary>A face-down spell or permanent. See <see cref="Cards.FaceDown"/>.</summary>
        public const int FaceDown = First + 2;

        /// <summary>The same with ward {2}, for disguise and cloak.</summary>
        public const int FaceDownWithWard = First + 3;

        /// <summary>For bestow, mutate, prototype and cleave. See <see cref="AlternateFace"/>.</summary>
        public const int Alternate = First + 4;

        /// <summary>For "return it to the battlefield face down. It's a Forest land."</summary>
        public const int FaceDownForest = First + 5;

        /// <summary>For "They're 2/2 Cyberman artifact creatures.": what the effect says is what the card is from the start (708.2a).</summary>
        public const int FaceDownCyberman = First + 6;

        /// <summary>For "They're 2/2 Horror creatures."</summary>
        public const int FaceDownHorror = First + 7;
        public const int Count = 8;

        public static bool IsFaceDown(int faceIndex) =>
            faceIndex == FaceDown || faceIndex == FaceDownWithWard || faceIndex == FaceDownForest || faceIndex == FaceDownCyberman || faceIndex == FaceDownHorror;

        /// <summary>What a Room is on the battlefield. A locked half has no name, mana cost or rules text (709.5).</summary>
        public static int OfRoom(UnlockedHalves unlocked) =>
            unlocked == UnlockedHalves.Both ? RoomWithBothDoors : unlocked == UnlockedHalves.None ? RoomWithoutDoors : unlocked == UnlockedHalves.Left ? 0 : 1;
    }

    /// <summary>
    /// The printed characteristics of one face of a card, in the form the rules engine needs. What a permanent
    /// currently looks like, with all effects applied, is <see cref="CardInstance.Effective"/>.
    /// </summary>
    public sealed class CardCharacteristics
    {
        private readonly string[] _types;

        private CardCharacteristics(string name, string manaCost, string typeLine, string oracleText, IReadOnlyList<string> colors,
            string power, string toughness, string loyalty, string defense, CardBehavior behavior)
        {
            Name = name;
            // A token without a name of its own is a "Bird Token", so it has another name than a card that is called Bird (111.4).
            var isNamedByType = typeLine.StartsWith("Token ", StringComparison.Ordinal) && typeLine.EndsWith("— " + name, StringComparison.Ordinal);
            Names = FaceDown.IsName(name) ? Array.Empty<string>() : new[] { isNamedByType ? name + " Token" : name };
            ManaCost = ManaCost.Parse(manaCost);
            TypeLine = typeLine;
            OracleText = oracleText;
            // "Token" is written there as well, but it is not a type. The halves of a split card can have different ones: "Instant // Sorcery".
            _types = typeLine.Replace(Subtypes.TimeLord, "").Split(new[] { ' ', '—', '/' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t != "Token")
                .Concat(typeLine.Contains(Subtypes.TimeLord) ? new[] { Subtypes.TimeLord } : Array.Empty<string>()).ToArray();
            Behavior = behavior;
            IsEveryCreatureType = HasKeyword(Keyword.Changeling);
            Colors = colors.Count > 0 ? colors.Select(c => (ManaType)"WUBRG".IndexOf(c, StringComparison.Ordinal)).ToArray()
                : ManaCost == null || behavior.Keywords.Contains("Devoid") ? Array.Empty<ManaType>() : ManaCost.Colors.ToArray();

            Power = ParseNumber(power);
            Toughness = ParseNumber(toughness);
            HasVariableToughness = toughness != null && !int.TryParse(toughness, out _);
            Loyalty = ParseNumber(loyalty);
            HasLoyaltyX = loyalty == "X";
            Defense = ParseNumber(defense);
        }

        /// <summary>A copy of another face with exceptions.</summary>
        private CardCharacteristics(CardCharacteristics original, CopyChanges changes, CardCharacteristics self)
        {
            var size = changes.KeepsSize ? self : null;
            var named = changes.KeepsName && self != null ? self : original;
            (Name, Names) = (named.Name, named.Names);
            ManaCost = changes.HasNoManaCost ? null : original.ManaCost;
            _costOfHalves = changes.HasNoManaCost ? null : original._costOfHalves;
            OracleText = changes.MoreText == null ? original.OracleText : original.OracleText + "\n" + changes.MoreText;
            Colors = changes.Colors == null ? original.Colors : changes.AddsColors ? original.Colors.Union(changes.Colors).ToArray() : changes.Colors;
            Power = changes.Power ?? size?.Power ?? original.Power;
            Toughness = changes.Toughness ?? size?.Toughness ?? original.Toughness;
            Loyalty = changes.Loyalty ?? original.Loyalty;
            HasLoyaltyX = original.HasLoyaltyX && changes.Loyalty == null;
            Defense = original.Defense;
            Form = changes.Form;
            HasVariableToughness = original.HasVariableToughness && changes.Toughness == null && size == null;
            _types = original._types.Where(t => (!changes.ReplacesCardTypes || t == "Legendary" || t == "Snow" || t == "Basic") && (!changes.IsNotLegendary || t != "Legendary") && !(changes.ReplacesCreatureTypes && Subtypes.IsCreatureType(t))).Union(changes.AddTypes).ToArray();
            TypeLine = WriteTypeLine(_types);
            Behavior = original.Behavior.With(changes.Abilities);
            if (changes.LosesSoulbond) Behavior.Triggers.RemoveAll(t => t.Text.StartsWith("Soulbond", StringComparison.Ordinal));
            if (changes.LosesEpic) Behavior.Keywords.RemoveAll(k => Keyword.Is(k, Keyword.Epic));
            if (changes.VanishingIfMissing > 0 && !original.Behavior.HasVanishing) Suspend.AddVanishing(Behavior, changes.VanishingIfMissing, "Vanishing " + changes.VanishingIfMissing);
            if (!_types.Contains("Land")) Behavior.ManaOptions.RemoveAll(o => o.IsOfLandType);
            if (changes.Power != null || size != null) Behavior.Power = null;
            if (changes.Toughness != null || size != null) Behavior.Toughness = null;
            IsEveryCreatureType = HasKeyword(Keyword.Changeling);
        }

        /// <summary>The same card with the text box of another one (612.5). Its name in that text is this card.</summary>
        private CardCharacteristics(CardCharacteristics original, CardCharacteristics text)
        {
            (Name, Names, ManaCost, _costOfHalves, TypeLine, Colors, _types) = (original.Name, original.Names, original.ManaCost, original._costOfHalves, original.TypeLine, original.Colors, original._types);
            (Power, Toughness, Loyalty, Defense) = (original.Power, original.Toughness, original.Loyalty, original.Defense);
            HasLoyaltyX = original.HasLoyaltyX;
            (OracleText, Behavior, HasVariableToughness) = (text.OracleText, text.Behavior, text.Behavior.Toughness != null);
            IsEveryCreatureType = HasKeyword(Keyword.Changeling);
        }

        /// <summary>The same card after "change the text by replacing all instances of one creature type", or of another kind of word (612.2). Its name stays.</summary>
        private CardCharacteristics(CardCharacteristics original, WordKind kind, string from, string to)
        {
            (Name, Names, ManaCost, _costOfHalves, Colors) = (original.Name, original.Names, original.ManaCost, original._costOfHalves, original.Colors);
            (Power, Toughness, Loyalty, Defense) = (original.Power, original.Toughness, original.Loyalty, original.Defense);
            (HasLoyaltyX, HasVariableToughness, IsEveryCreatureType) = (original.HasLoyaltyX, original.HasVariableToughness, original.IsEveryCreatureType);
            _types = original._types.Select(t => t == from ? to : t).Distinct().ToArray();
            (TypeLine, OracleText, Behavior) = (WriteTypeLine(_types), OracleParser.ReplaceWord(kind, original.OracleText, original.Name, from, to), original.Behavior);
            // A land also makes other mana by another type, without a word in its text (305.6).
            if (OracleText == original.OracleText && (kind != WordKind.BasicLandType || _types.SequenceEqual(original._types))) return;
            var behavior = OracleParser.Parse(Name, ManaCost?.Text, TypeLine, OracleText);
            OracleParser.AddBodyOfStation(behavior, Toughness > 0, TypeLine, OracleText);
            // The new word is one of the same kind, so what could be read before can be read now.
            if (behavior.UnimplementedLines.Count <= original.Behavior.UnimplementedLines.Count) Behavior = behavior;
        }

        internal CardCharacteristics WithWord(WordKind kind, string from, string to) => new CardCharacteristics(this, kind, from, to);

        /// <summary>
        /// All faces of the card that has this one. Null for what a card is while it is face down, and for a card with an exchanged text box.
        /// </summary>
        internal FaceSet Faces { get; private set; }

        /// <summary>Its number among <see cref="Faces"/>.</summary>
        internal int Index { get; private set; }

        internal CardCharacteristics PutInto(FaceSet faces, int index)
        {
            (Faces, Index) = (faces, index);
            return this;
        }

        /// <summary>What players read. A card without a name is described here.</summary>
        public string Name { get; }

        /// <summary>
        /// The names that count for the rules (201.2). A split card has two of them, and so has a Room with both doors unlocked. A face-down
        /// card and a Room with both doors locked have none.
        /// </summary>
        internal IReadOnlyList<string> Names { get; private set; }

        /// <summary>Null for lands and other cards that cannot be cast for a mana cost.</summary>
        public ManaCost ManaCost { get; }

        /// <summary>The mana cost as players read it: the two halves of a split card have one each.</summary>
        public string CostText => _costOfHalves ?? ManaCost?.Text ?? "";
        private string _costOfHalves;

        public string TypeLine { get; }
        public string OracleText { get; }
        public IReadOnlyList<ManaType> Colors { get; }

        /// <summary>Unknown amounts such as "*" count as 0 here. See <see cref="CardBehavior.Power"/>.</summary>
        public int Power { get; }
        public int Toughness { get; }
        public int Loyalty { get; }

        /// <summary>Whether its loyalty is the X that was chosen for its cost.</summary>
        internal bool HasLoyaltyX { get; }

        /// <summary>For battles.</summary>
        public int Defense { get; }

        /// <summary>What was chosen for "As ~ enters, it becomes your choice of ...", such as "a 3/3 creature with flying". Null for all others.</summary>
        internal string Form { get; }

        /// <summary>True for toughness such as "*", which needs the card's own rules text to work out.</summary>
        public bool HasVariableToughness { get; }

        /// <summary>What the card does.</summary>
        public CardBehavior Behavior { get; }
        public IReadOnlyList<ManaOption> ManaOptions => Behavior.ManaOptions;
        public IReadOnlyList<string> Types => _types;

        /// <summary>For changeling. <see cref="Types"/> only has the printed ones.</summary>
        public bool IsEveryCreatureType { get; }

        public bool IsLand => HasType("Land");
        public bool IsCreature => HasType("Creature");
        public bool IsPlaneswalker => HasType("Planeswalker");
        public bool IsLegendary => HasType("Legendary");
        public bool IsPermanent => !HasType("Instant") && !HasType("Sorcery");

        internal static bool IsPermanentType(string typeLine) => !typeLine.Contains("Instant") && !typeLine.Contains("Sorcery");

        /// <summary>Checks supertypes, card types and subtypes alike.</summary>
        public bool HasType(string type) => _types.Contains(type) || (IsEveryCreatureType && Subtypes.IsCreatureType(type));

        /// <summary>
        /// True when the card itself has the ability. Cards that merely mention or grant it do not count,
        /// which is why this reads the rules text and not Scryfall's keyword list.
        /// </summary>
        public bool HasKeyword(string keyword) => Behavior.Keywords.Any(k => Keyword.Is(k, keyword));

        /// <summary>True for a split card whose halves can be cast together.</summary>
        internal static bool CanFuse(CardDefinition card) =>
            card.Layout == "split" && card.CardFaces.Length == 2 && card.CardFaces.Any(f => f.OracleText.Contains(Keyword.Fuse));

        /// <param name="card">The card.</param>
        /// <param name="faceIndex">A face, the number of faces for both halves of a split card with fuse, or one of <see cref="SpecialFace"/>.</param>
        public static CardCharacteristics Of(CardDefinition card, int faceIndex) => FaceSet.Of(card)[faceIndex];

        /// <summary>What a card looks like while it is face down.</summary>
        /// <param name="up">What it is when it is turned face up: the printed card, or what it is a copy of.</param>
        /// <param name="faceIndex">One of the face-down ones of <see cref="SpecialFace"/>.</param>
        internal static CardCharacteristics OfFaceDown(CardCharacteristics up, int faceIndex)
        {
            if (faceIndex == SpecialFace.FaceDownForest) return Build(FaceDown.LandName, "", "Land — Forest", "", Array.Empty<string>(), FaceDown.CreateForest(up));
            var hasWard = faceIndex == SpecialFace.FaceDownWithWard;
            return Build(FaceDown.Name, "", FaceDown.FindTypeLine(faceIndex), hasWard ? "Ward {2}" : "", Array.Empty<string>(), FaceDown.Create(up, hasWard), "2", "2");
        }

        private static CardCharacteristics Build(string name, string mana, string typeLine, string text, IReadOnlyList<string> colors, CardBehavior behavior, string power = null, string toughness = null, params string[] names) =>
            new CardCharacteristics(name, mana, typeLine, text, colors, power, toughness, null, null, behavior) { Names = names };

        private static CardCharacteristics CreateSpecial(CardDefinition card, int faceIndex)
        {
            var (left, right) = (Of(card, 0), card.CardFaces.Length > 1 ? Of(card, 1) : null);
            switch (faceIndex)
            {
                // What a locked door says does not exist, but the ways to open it do.
                case SpecialFace.RoomWithBothDoors:
                    return JoinHalves(card, left, right, Doors.WithoutDoors(left.Behavior).With(Doors.WithoutDoors(right.Behavior)));
                case SpecialFace.RoomWithoutDoors:
                    return Build(card.Name + " (locked)", "", left.TypeLine, "", Array.Empty<string>(), Doors.CreateLocked(left, right));
                case SpecialFace.Alternate:
                    var alternate = left.Behavior.Alternate;
                    return Build(left.Name, alternate.ManaCost ?? left.ManaCost.Text, alternate.FindTypeLine(left), alternate.Text ?? left.OracleText, Array.Empty<string>(),
                        alternate.CreateBehavior(left), alternate.Power, alternate.Toughness, left.Name);
                default: throw new ArgumentOutOfRangeException(nameof(faceIndex));
            }
        }

        /// <summary>What both halves of a split card are together (709.4).</summary>
        private static CardCharacteristics JoinHalves(CardDefinition card, CardCharacteristics left, CardCharacteristics right, CardBehavior behavior)
        {
            var both = Build(card.Name, left.ManaCost.Plus(right.ManaCost).Text, left.TypeLine == right.TypeLine ? left.TypeLine : $"{left.TypeLine} // {right.TypeLine}",
                left.OracleText + "\n" + right.OracleText, Array.Empty<string>(), behavior, names: new[] { left.Name, right.Name });
            both._costOfHalves = $"{left.ManaCost.Text} // {right.ManaCost.Text}";
            return both;
        }

        /// <summary>For <see cref="FaceSet"/>, which keeps them.</summary>
        internal static CardCharacteristics Create(CardDefinition card, int faceIndex)
        {
            if (faceIndex >= SpecialFace.First) return CreateSpecial(card, faceIndex);
            if (card.CardFaces.Length == 0)
            {
                return new CardCharacteristics(card.Name, card.ManaCost, card.TypeLine, card.OracleText, card.Colors,
                    card.Power, card.Toughness, card.Loyalty, card.Defense, CardRegistry.GetBehavior(card, 0));
            }
            if (faceIndex == card.CardFaces.Length) return JoinHalves(card, Of(card, 0), Of(card, 1), CardBehavior.Fuse(Of(card, 0).Behavior, Of(card, 1).Behavior));
            var face = card.CardFaces[faceIndex];
            // The mana cost and the color of a flip card stay when it is flipped (710.1c).
            if (faceIndex == 1 && card.Layout == "flip")
            {
                var front = card.CardFaces[0];
                return new CardCharacteristics(face.Name, front.ManaCost, face.TypeLine, face.OracleText, front.Colors, face.Power, face.Toughness, null, null, CardRegistry.GetBehavior(card, 1));
            }
            return new CardCharacteristics(face.Name, face.ManaCost, face.TypeLine, face.OracleText, face.Colors,
                face.Power, face.Toughness, face.Loyalty, face.Defense, CardRegistry.GetBehavior(card, faceIndex));
        }

        /// <param name="changes">Null for no changes.</param>
        /// <param name="self">What becomes the copy, for changes that keep something of it.</param>
        internal CardCharacteristics With(CopyChanges changes, CardCharacteristics self = null) => changes == null ? this : Faces == null ? Change(changes, self) : Faces.With(changes, self)[Index];

        /// <summary>For a merged permanent: the faces of all its cards from top to bottom, and which of them can turn over. Null for all others.</summary>
        internal IReadOnlyList<(CardCharacteristics Face, bool IsDoubleFaced)> Parts { get; private set; }

        /// <summary>What a copy of a merged permanent becomes, which is only one card.</summary>
        internal CardCharacteristics WithoutParts => Parts == null ? this : _withoutParts ?? (_withoutParts = Change(new CopyChanges(), null));
        private CardCharacteristics _withoutParts;

        /// <summary>One permanent made from several cards. The one on top gives everything but the abilities, which all of them have (702.140e).</summary>
        internal static CardCharacteristics Merge(IReadOnlyList<(CardCharacteristics Face, bool IsDoubleFaced)> parts)
        {
            var below = parts.Skip(1).Select(p => p.Face).ToList();
            var changes = new CopyChanges { MoreText = string.Join("\n", below.Select(f => f.OracleText)) };
            foreach (var face in below) changes.Abilities.Include(face.Behavior);
            var merged = parts[0].Face.Change(changes, null);
            merged.Parts = parts;
            return merged;
        }

        /// <summary>The same for this face alone.</summary>
        internal CardCharacteristics Change(CopyChanges changes, CardCharacteristics self) => new CardCharacteristics(this, changes, self);

        internal CardCharacteristics WithTextOf(CardCharacteristics other) => new CardCharacteristics(this, other);

        private static readonly string[] SuperAndCardTypes =
        {
            "Basic", "Legendary", "Snow", "World", "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery", "Tribal"
        };

        private static string WriteTypeLine(IReadOnlyCollection<string> types)
        {
            var subtypes = types.Except(SuperAndCardTypes).ToList();
            return string.Join(" ", SuperAndCardTypes.Where(types.Contains)) + (subtypes.Count == 0 ? "" : " — " + string.Join(" ", subtypes));
        }

        /// <summary>A star counts as zero, so "1+*" is 1.</summary>
        private static int ParseNumber(string text) => int.TryParse(text?.Replace("+*", ""), out var number) ? number : 0;
    }
}

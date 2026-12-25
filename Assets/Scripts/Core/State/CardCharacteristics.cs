using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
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
            ManaCost = ManaCost.Parse(manaCost);
            TypeLine = typeLine;
            OracleText = oracleText;
            // "Token" is written there as well, but it is not a type.
            _types = typeLine.Replace(Subtypes.TimeLord, "").Split(new[] { ' ', '—' }, StringSplitOptions.RemoveEmptyEntries).Where(t => t != "Token")
                .Concat(typeLine.Contains(Subtypes.TimeLord) ? new[] { Subtypes.TimeLord } : Array.Empty<string>()).ToArray();
            Behavior = behavior;
            IsEveryCreatureType = HasKeyword(Keyword.Changeling);
            Colors = colors.Count > 0 ? colors.Select(c => (ManaType)"WUBRG".IndexOf(c, StringComparison.Ordinal)).ToArray()
                : ManaCost == null || behavior.Keywords.Contains("Devoid") ? Array.Empty<ManaType>() : ManaCost.Colors.ToArray();

            Power = ParseNumber(power);
            Toughness = ParseNumber(toughness);
            HasVariableToughness = toughness != null && !int.TryParse(toughness, out _);
            Loyalty = ParseNumber(loyalty);
            Defense = ParseNumber(defense);
        }

        /// <summary>A copy of another face with exceptions.</summary>
        private CardCharacteristics(CardCharacteristics original, CopyChanges changes)
        {
            Name = original.Name;
            ManaCost = changes.HasNoManaCost ? null : original.ManaCost;
            OracleText = original.OracleText;
            Colors = changes.Colors == null ? original.Colors : changes.AddsColors ? original.Colors.Union(changes.Colors).ToArray() : changes.Colors;
            Power = changes.Power ?? original.Power;
            Toughness = changes.Toughness ?? original.Toughness;
            Loyalty = original.Loyalty;
            Defense = original.Defense;
            HasVariableToughness = original.HasVariableToughness && changes.Toughness == null;
            _types = original._types.Where(t => (!changes.IsNotLegendary || t != "Legendary") && !(changes.ReplacesCreatureTypes && Subtypes.IsCreatureType(t))).Union(changes.AddTypes).ToArray();
            TypeLine = WriteTypeLine(_types);
            Behavior = original.Behavior.With(changes.Abilities);
            if (changes.Power != null) Behavior.Power = null;
            if (changes.Toughness != null) Behavior.Toughness = null;
            IsEveryCreatureType = HasKeyword(Keyword.Changeling);
        }

        public string Name { get; }

        /// <summary>Null for lands and other cards that cannot be cast for a mana cost.</summary>
        public ManaCost ManaCost { get; }
        public string TypeLine { get; }
        public string OracleText { get; }
        public IReadOnlyList<ManaType> Colors { get; }

        /// <summary>Unknown amounts such as "*" count as 0 here. See <see cref="CardBehavior.Power"/>.</summary>
        public int Power { get; }
        public int Toughness { get; }
        public int Loyalty { get; }

        /// <summary>For battles.</summary>
        public int Defense { get; }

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
        /// <param name="faceIndex">A face, or the number of faces for both halves of a split card with fuse.</param>
        public static CardCharacteristics Of(CardDefinition card, int faceIndex)
        {
            // All copies of a card share their definition, so this work is done once per card.
            var cache = card.Characteristics ?? (card.Characteristics = new CardCharacteristics[card.CardFaces.Length + 1]);
            return cache[faceIndex] ?? (cache[faceIndex] = Create(card, faceIndex));
        }

        private static CardCharacteristics Create(CardDefinition card, int faceIndex)
        {
            if (card.CardFaces.Length == 0)
            {
                return new CardCharacteristics(card.Name, card.ManaCost, card.TypeLine, card.OracleText, card.Colors,
                    card.Power, card.Toughness, card.Loyalty, card.Defense, CardRegistry.GetBehavior(card, 0));
            }
            if (faceIndex == card.CardFaces.Length)
            {
                var (left, right) = (Of(card, 0), Of(card, 1));
                return new CardCharacteristics(card.Name, left.ManaCost.Plus(right.ManaCost).Text, left.TypeLine, left.OracleText + "\n" + right.OracleText,
                    Array.Empty<string>(), null, null, null, null, CardBehavior.Fuse(left.Behavior, right.Behavior));
            }
            var face = card.CardFaces[faceIndex];
            return new CardCharacteristics(face.Name, face.ManaCost, face.TypeLine, face.OracleText, face.Colors,
                face.Power, face.Toughness, face.Loyalty, face.Defense, CardRegistry.GetBehavior(card, faceIndex));
        }

        /// <param name="changes">Null for no changes.</param>
        internal CardCharacteristics With(CopyChanges changes) => changes == null ? this : new CardCharacteristics(this, changes);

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

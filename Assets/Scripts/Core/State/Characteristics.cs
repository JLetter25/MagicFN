using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    /// <summary>
    /// What a card currently looks like, after all continuous effects. It is worked out from scratch whenever
    /// something has changed, so nothing ever has to be undone.
    /// </summary>
    public sealed class Characteristics
    {
        private readonly HashSet<string> _types;
        private readonly HashSet<ManaType> _colors;
        private readonly List<string> _keywords;
        private readonly List<TriggeredAbility> _triggers;
        private readonly List<ActivatedAbility> _activated;
        private readonly List<StaticAbility> _statics;
        private readonly List<ManaOption> _manaOptions;

        internal Characteristics(CardCharacteristics printed)
        {
            _types = new HashSet<string>(printed.Types);
            _colors = new HashSet<ManaType>(printed.Colors);
            _keywords = new List<string>(printed.Behavior.Keywords);
            _triggers = new List<TriggeredAbility>(printed.Behavior.Triggers);
            _activated = new List<ActivatedAbility>(printed.Behavior.Activated);
            _statics = new List<StaticAbility>(printed.Behavior.Statics);
            _manaOptions = new List<ManaOption>(printed.Behavior.ManaOptions);
            IsEveryCreatureType = printed.IsEveryCreatureType;
            Power = printed.Power;
            Toughness = printed.Toughness;
        }

        public IReadOnlyCollection<string> Types => _types;

        /// <summary>For changeling and "is every creature type". <see cref="Types"/> does not list them.</summary>
        public bool IsEveryCreatureType { get; private set; }
        public IReadOnlyCollection<ManaType> Colors => _colors;

        /// <summary>The power before counters and effects such as "gets +1/+1". Only known on the battlefield.</summary>
        public int BasePower { get; internal set; }
        public IReadOnlyList<string> Keywords => _keywords;
        public IReadOnlyList<TriggeredAbility> Triggers => _triggers;
        public IReadOnlyList<ActivatedAbility> Activated => _activated;
        public IReadOnlyList<StaticAbility> Statics => _statics;
        public IReadOnlyList<ManaOption> ManaOptions => _manaOptions;
        public int Power { get; internal set; }
        public int Toughness { get; internal set; }

        /// <summary>True when the toughness is "*" and the engine does not know how to work it out.</summary>
        public bool HasUnknownToughness { get; internal set; }
        internal bool HasLostAbilities { get; private set; }

        /// <summary>Checks supertypes, card types and subtypes alike.</summary>
        public bool HasType(string type) => _types.Contains(type) || (IsEveryCreatureType && Subtypes.IsCreatureType(type));
        internal bool HasAnyCreatureType => IsEveryCreatureType || _types.Any(Subtypes.IsCreatureType);
        public bool IsPermanent => !HasType("Instant") && !HasType("Sorcery");
        public bool HasKeyword(string keyword) => _keywords.Any(k => Keyword.Is(k, keyword));

        /// <param name="change">What to do.</param>
        /// <param name="chosenType">The creature type that was chosen for the source of the change, if any.</param>
        internal void ChangeTypes(Modification change, string chosenType)
        {
            // Without a choice, "are the chosen type" has nothing to put in the place of the types it would take away.
            if (change.AddsChosenType && chosenType == null) return;
            if (change.RemovesCreatureTypes)
            {
                _types.RemoveWhere(Subtypes.IsCreatureType);
                IsEveryCreatureType = false;
            }
            if (change.ReplacesTypes)
            {
                _types.RemoveWhere(t => t != "Legendary" && t != "Basic" && t != "Snow" && t != "World");
                IsEveryCreatureType = false;
            }
            foreach (var type in change.RemoveTypes) _types.Remove(type);
            // What is no creature has no creature types either.
            if (change.RemoveTypes.Contains("Creature") && !_types.Contains("Kindred"))
            {
                _types.RemoveWhere(Subtypes.IsCreatureType);
                IsEveryCreatureType = false;
            }
            _types.UnionWith(change.AddTypes);
            if (change.AddsChosenType) _types.Add(chosenType);
            IsEveryCreatureType |= change.MakesEveryCreatureType;
        }

        internal void SetColors(IEnumerable<ManaType> colors)
        {
            _colors.Clear();
            _colors.UnionWith(colors);
        }

        internal void AddKeyword(string keyword)
        {
            if (_cannotHave?.Any(k => Keyword.Is(k, keyword)) != true) _keywords.Add(keyword);
        }

        /// <param name="keyword">For hexproof, "hexproof from ..." goes as well.</param>
        /// <param name="isForGood">Whether it can't get it back in the same calculation.</param>
        internal void RemoveKeyword(string keyword, bool isForGood)
        {
            _keywords.RemoveAll(k => Keyword.Is(k, keyword) || (Keyword.Is(keyword, Keyword.Hexproof) && k.StartsWith(Keyword.HexproofFrom, StringComparison.OrdinalIgnoreCase)));
            if (isForGood) (_cannotHave = _cannotHave ?? new List<string>()).Add(keyword);
        }

        private List<string> _cannotHave;

        internal void AddAbilities(CardBehavior abilities)
        {
            _keywords.AddRange(abilities.Keywords);
            _triggers.AddRange(abilities.Triggers);
            _activated.AddRange(abilities.Activated);
            _manaOptions.AddRange(abilities.ManaOptions);
        }

        internal void RemoveAbilities()
        {
            HasLostAbilities = true;
            _keywords.Clear();
            _triggers.Clear();
            _activated.Clear();
            _statics.Clear();
            _manaOptions.Clear();
        }
    }
}

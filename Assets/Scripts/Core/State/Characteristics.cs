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
            Power = printed.Power;
            Toughness = printed.Toughness;
        }

        public IReadOnlyCollection<string> Types => _types;
        public IReadOnlyCollection<ManaType> Colors => _colors;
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
        public bool HasType(string type) => _types.Contains(type);
        public bool IsPermanent => !HasType("Instant") && !HasType("Sorcery");
        public bool HasKeyword(string keyword) => _keywords.Any(k => Keyword.Is(k, keyword));

        internal void AddTypes(IEnumerable<string> types) => _types.UnionWith(types);

        internal void SetColors(IEnumerable<ManaType> colors)
        {
            _colors.Clear();
            _colors.UnionWith(colors);
        }

        internal void AddKeyword(string keyword) => _keywords.Add(keyword);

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

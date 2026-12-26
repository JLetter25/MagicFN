using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>The kinds of characteristics, to find out what an effect looks at.</summary>
    [Flags]
    internal enum Aspects { None = 0, Types = 1, Colors = 2, Abilities = 4, Stats = 8 }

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

        /// <summary>For each of the triggers: the timestamp of the effect that gave it, or 0 for one of its own.</summary>
        private readonly List<int> _grants;
        private readonly List<ActivatedAbility> _activated;
        private readonly List<StaticAbility> _statics;
        private readonly List<ManaOption> _manaOptions;

        // Static abilities that an effect has given it, with the time of that effect.
        private Dictionary<StaticAbility, int> _staticTimestamps;
        private bool _hasLostRulesText;
        private int _power;
        private int _toughness;

        /// <summary>What anybody has looked at. The layer system sets it back before it wants to know.</summary>
        [ThreadStatic] internal static Aspects Reads;

        private T Read<T>(T value, Aspects aspect)
        {
            Reads |= aspect;
            return value;
        }

        internal Characteristics(CardCharacteristics printed)
        {
            _types = new HashSet<string>(printed.Types);
            _colors = new HashSet<ManaType>(printed.Colors);
            _keywords = new List<string>(printed.Behavior.Keywords);
            _triggers = new List<TriggeredAbility>(printed.Behavior.Triggers);
            _grants = new List<int>(new int[_triggers.Count]);
            _activated = new List<ActivatedAbility>(printed.Behavior.Activated);
            _statics = new List<StaticAbility>(printed.Behavior.Statics);
            _manaOptions = new List<ManaOption>(printed.Behavior.ManaOptions);
            _isEveryCreatureType = printed.IsEveryCreatureType;
            _printed = printed;
            _power = printed.Power;
            _toughness = printed.Toughness;
        }

        private readonly CardCharacteristics _printed;

        private Characteristics(Characteristics original)
        {
            _printed = original._printed;
            _types = new HashSet<string>(original._types);
            _colors = new HashSet<ManaType>(original._colors);
            _keywords = new List<string>(original._keywords);
            _triggers = new List<TriggeredAbility>(original._triggers);
            _grants = new List<int>(original._grants);
            _activated = new List<ActivatedAbility>(original._activated);
            _statics = new List<StaticAbility>(original._statics);
            _manaOptions = new List<ManaOption>(original._manaOptions);
            _staticTimestamps = original._staticTimestamps == null ? null : new Dictionary<StaticAbility, int>(original._staticTimestamps);
            _cannotHave = original._cannotHave?.ToList();
            _origins = original._origins == null ? null : new Dictionary<Ability, (int, int)>(original._origins);
            _hasLostRulesText = original._hasLostRulesText;
            _isEveryCreatureType = original._isEveryCreatureType;
            _hasNewTypes = original._hasNewTypes;
            HasUnknownToughness = original.HasUnknownToughness;
            HasLostAbilities = original.HasLostAbilities;
            (BasePower, BaseToughness) = (original.BasePower, original.BaseToughness);
            _power = original._power;
            _toughness = original._toughness;
        }

        /// <summary>To try out what an effect would do.</summary>
        internal Characteristics Copy() => new Characteristics(this);

        public IReadOnlyCollection<string> Types => Read(_types, Aspects.Types);

        /// <summary>For changeling and "is every creature type". <see cref="Types"/> does not list them.</summary>
        public bool IsEveryCreatureType => Read(_isEveryCreatureType, Aspects.Types);
        private bool _isEveryCreatureType;
        private bool _hasNewTypes;
        public IReadOnlyCollection<ManaType> Colors => Read(_colors, Aspects.Colors);

        /// <summary>The power before counters and effects such as "gets +1/+1". Only known on the battlefield.</summary>
        public int BasePower { get; internal set; }
        public int BaseToughness { get; internal set; }
        public IReadOnlyList<string> Keywords => Read(_keywords, Aspects.Abilities);
        public IReadOnlyList<TriggeredAbility> Triggers => Read(_triggers, Aspects.Abilities);
        public IReadOnlyList<ActivatedAbility> Activated => Read(_activated, Aspects.Abilities);
        public IReadOnlyList<StaticAbility> Statics => Read(_statics, Aspects.Abilities);
        public IReadOnlyList<ManaOption> ManaOptions => Read(_manaOptions, Aspects.Abilities);
        internal bool HasManaAbility => CardBehavior.IsAnyForMana(ManaOptions, Activated, Statics);
        public int Power { get => Read(_power, Aspects.Stats); internal set => _power = value; }
        public int Toughness { get => Read(_toughness, Aspects.Stats); internal set => _toughness = value; }

        /// <summary>True when the toughness is "*" and the engine does not know how to work it out.</summary>
        public bool HasUnknownToughness { get; internal set; }
        internal bool HasLostAbilities { get; private set; }

        /// <summary>Checks supertypes, card types and subtypes alike.</summary>
        public bool HasType(string type) => Types.Contains(type) || (IsEveryCreatureType && Subtypes.IsCreatureType(type));
        internal bool HasAnyCreatureType => IsEveryCreatureType || Types.Any(Subtypes.IsCreatureType);
        public bool IsPermanent => !HasType("Instant") && !HasType("Sorcery");
        public bool HasKeyword(string keyword) => Keywords.Any(k => Keyword.Is(k, keyword));

        /// <param name="change">What to do.</param>
        /// <param name="chosenType">The creature type that was chosen for the source of the change, if any.</param>
        internal void ChangeTypes(Modification change, string chosenType)
        {
            // Without a choice, "are the chosen type" has nothing to put in the place of the types it would take away.
            if (change.AddsChosenType && chosenType == null) return;
            if (change.RemovesCreatureTypes)
            {
                _types.RemoveWhere(Subtypes.IsCreatureType);
                _isEveryCreatureType = false;
            }
            if (change.ReplacesTypes)
            {
                _types.RemoveWhere(t => t != "Legendary" && t != "Basic" && t != "Snow" && t != "World");
                _isEveryCreatureType = false;
            }
            foreach (var type in change.RemoveTypes) _types.Remove(type);
            if (change.SetsLandTypes)
            {
                // The land forgets its old land types and its rules text with them (305.7).
                _types.RemoveWhere(Subtypes.LandTypes.Contains);
                RemoveAbilities();
                _hasLostRulesText = true;
            }
            // What is no creature has no creature types either.
            if (change.RemoveTypes.Contains("Creature") && !_types.Contains("Kindred"))
            {
                _types.RemoveWhere(Subtypes.IsCreatureType);
                _isEveryCreatureType = false;
            }
            _hasNewTypes = true;
            _types.UnionWith(change.AddTypes);
            if (change.AddsChosenType) _types.Add(chosenType);
            _isEveryCreatureType |= change.MakesEveryCreatureType;
        }

        internal void AddTypes(IEnumerable<string> types)
        {
            _hasNewTypes = true;
            _types.UnionWith(types);
        }

        /// <summary>
        /// "It's an Angel in addition to its other types" does nothing for what is no creature (205.3d). A land that is one only until
        /// end of turn is no Angel after that, but is one again as soon as it becomes a creature again.
        /// </summary>
        internal void DropTypesOfOthers()
        {
            if (!_hasNewTypes || _types.Contains("Creature") || _types.Contains("Kindred")) return;
            _types.RemoveWhere(Subtypes.IsCreatureType);
            _isEveryCreatureType = false;
        }

        internal void SetColors(IEnumerable<ManaType> colors)
        {
            _colors.Clear();
            _colors.UnionWith(colors);
        }

        internal void AddColors(IEnumerable<ManaType> colors) => _colors.UnionWith(colors);

        internal void AddKeyword(string keyword)
        {
            if (!CannotHave(keyword)) _keywords.Add(keyword);
        }

        /// <param name="keyword">For hexproof, "hexproof from ..." goes as well, and for banding "bands with other ..." (702.22b).</param>
        /// <param name="isForGood">Whether it can't get it back in the same calculation.</param>
        internal void RemoveKeyword(string keyword, bool isForGood)
        {
            _keywords.RemoveAll(k => Keyword.Is(k, keyword) || (Keyword.Is(keyword, Keyword.Hexproof) && k.StartsWith(Keyword.HexproofFrom, StringComparison.OrdinalIgnoreCase)) ||
                ((Keyword.Is(keyword, Keyword.Banding) || keyword == Keyword.BandsWithOther) && k.StartsWith(Keyword.BandsWithOther, StringComparison.OrdinalIgnoreCase)));
            if (isForGood) (_cannotHave = _cannotHave ?? new List<string>()).Add(keyword);
        }

        private List<string> _cannotHave;

        /// <summary>For "and can't have or gain flying".</summary>
        internal bool CannotHave(string keyword) => _cannotHave?.Any(k => Keyword.Is(k, keyword)) == true;

        /// <summary>Every land with a basic land type can be tapped for that mana, whatever is written on it (305.6).</summary>
        internal void AddLandMana()
        {
            if (!_types.Contains("Land")) return;
            for (var i = 0; i < Subtypes.BasicLandTypes.Length; i++)
            {
                var type = Subtypes.BasicLandTypes[i];
                if (_types.Contains(type) && (_hasLostRulesText || !_printed.HasType(type))) _manaOptions.Add(new ManaOption((ManaType)i));
            }
        }

        /// <summary>For "Mana abilities of this land cost an additional 1 life to activate."</summary>
        internal void ChargeLifeForMana(int life)
        {
            for (var i = 0; i < _manaOptions.Count; i++) _manaOptions[i] = _manaOptions[i].ForMoreLife(life);
        }

        internal bool HasStatic(StaticAbility ability) => _statics.Contains(ability);

        /// <summary>When it got this ability from an effect, or 0 for its own.</summary>
        internal int GetStaticTimestamp(StaticAbility ability) => _staticTimestamps != null && _staticTimestamps.TryGetValue(ability, out var timestamp) ? timestamp : 0;

        /// <summary>When something gave this ability to the permanent, or 0 when it is its own.</summary>
        internal int FindGrant(int trigger) => _grants[trigger];

        /// <param name="abilities">The new abilities.</param>
        /// <param name="timestamp">Of the effect that gives them.</param>
        internal void AddAbilities(CardBehavior abilities, int timestamp)
        {
            _statics.AddRange(abilities.Statics);
            foreach (var ability in abilities.Statics) (_staticTimestamps = _staticTimestamps ?? new Dictionary<StaticAbility, int>())[ability] = timestamp;
            _keywords.AddRange(abilities.Keywords);
            _triggers.AddRange(abilities.Triggers);
            _grants.AddRange(abilities.Triggers.Select(_ => timestamp));
            _activated.AddRange(abilities.Activated);
            _manaOptions.AddRange(abilities.ManaOptions);
        }

        /// <summary>For "has all activated abilities of ...". Mana abilities are activated abilities, too.</summary>
        internal void AddActivated(CardInstance from, int timestamp, bool onlyLoyalty, bool onceEach = false, bool alsoTriggered = false)
        {
            // They only work on the battlefield, so abilities for the hand or the graveyard are of no use there.
            var other = from.Zone == ZoneType.Battlefield ? from.Effective : new Characteristics(from.Face);
            var added = other._activated.Where(a => !a.IsByRules && (!onlyLoyalty || a.IsLoyalty)).ToList();
            NoteOrigin(added, from);
            _activated.AddRange(added);
            if (onceEach) _onceEach.UnionWith(added);
            if (alsoTriggered)
            {
                var triggered = other._triggers.ToList();
                NoteOrigin(triggered, from);
                _triggers.AddRange(triggered);
                _grants.AddRange(triggered.Select(_ => timestamp));
                _keywords.AddRange(other._keywords.Where(Keyword.IsTriggered));
            }
            if (onlyLoyalty) return;
            // The number keeps two abilities apart that say the same.
            var before = _manaOptions.Count;
            _manaOptions.AddRange(other._manaOptions.Select((o, i) => onceEach && o.OnceFor == null ? o.OnlyOnce($"mana ability {before + i + 1}") : o).ToList());
        }

        // Which card abilities come from that it does not have itself.
        private Dictionary<Ability, (int CardId, int ZoneChanges)> _origins;

        private void NoteOrigin(IEnumerable<Ability> abilities, CardInstance from)
        {
            _origins = _origins ?? new Dictionary<Ability, (int, int)>();
            foreach (var ability in abilities.Where(a => !_activated.Contains(a) && !_triggers.Contains(a) && !_origins.ContainsKey(a))) _origins[ability] = (from.InstanceId, from.ZoneChangeCount);
        }

        /// <summary>
        /// The card that an ability was taken from, or null for one of its own. Abilities about "the exiled card" only mean what abilities from the same card
        /// have exiled (607.5).
        /// </summary>
        internal (int CardId, int ZoneChanges)? FindOrigin(Ability ability) => ability != null && _origins != null && _origins.TryGetValue(ability, out var origin) ? origin : ((int, int)?)null;

        /// <summary>Abilities that say nothing of a limit themselves, but were given with "only once each turn".</summary>
        internal bool IsOnceEachTurn(ActivatedAbility ability) => ability.IsOncePerTurn || _onceEach.Contains(ability);
        private readonly HashSet<ActivatedAbility> _onceEach = new HashSet<ActivatedAbility>();

        internal void RemoveAbilities()
        {
            HasLostAbilities = true;
            _keywords.Clear();
            _triggers.Clear();
            _grants.Clear();
            _activated.RemoveAll(a => !a.IsByRules);
            _statics.Clear();
            _manaOptions.Clear();
        }
    }
}

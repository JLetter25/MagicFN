using System;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// Lets a player play a card that is not in their hand, or play it in an unusual way, as in "You may play that
    /// card this turn" and "You may cast it without paying its mana cost".
    /// </summary>
    public sealed class PlayPermission
    {
        public int PlayerId { get; set; }

        /// <summary>The card it is for. When the card moves, the permission is gone.</summary>
        public int CardId { get; set; }
        public int ZoneChanges { get; set; }
        public bool ForLands { get; set; } = true;
        public bool ForSpells { get; set; } = true;
        public bool IsFree { get; set; }

        /// <summary>For "casts it if able": there is no way to take it back.</summary>
        internal bool IsForced { get; set; }

        /// <summary>"As though it had flash."</summary>
        public bool IsAnyTime { get; set; }

        /// <summary>For "you may spend mana as though it were mana of any color to cast it".</summary>
        public ManaUse Spends { get; set; }

        /// <summary>For "If that spell would be put into a graveyard, exile it instead."</summary>
        public bool ExilesAfterwards { get; set; }

        /// <summary>For "If that spell would be put into a graveyard, put it on the bottom of its owner's library instead."</summary>
        internal bool GoesUnderLibrary { get; set; }

        /// <summary>For "pay life equal to its mana value rather than pay its mana cost".</summary>
        public bool PaysLifeInstead { get; set; }

        /// <summary>For "by paying an amount of {E} equal to its mana value rather than paying its mana cost".</summary>
        internal bool PaysEnergyInstead { get; set; }

        /// <summary>For a defeated Siege, which is cast with its other side up.</summary>
        internal bool IsTransformed { get; set; }

        /// <summary>Paid instead of the mana cost, or null. As for warp and plot.</summary>
        public ManaCost InsteadOfMana { get; set; }

        /// <summary>For flashback and escape whose cost is like the mana cost.</summary>
        internal bool IsInsteadOfMana { get; set; }

        /// <summary>Whether it takes the place of the mana cost. A spell can have only one cost that does. (118.9a)</summary>
        internal bool IsInstead => IsFree || InsteadOfMana != null || PaysLifeInstead || PaysEnergyInstead || IsInsteadOfMana;

        /// <summary>"Spells you cast this way cost {2} less to cast."</summary>
        internal Effects.Amount CostsLess { get; set; }

        /// <summary>"Each land played this way enters tapped."</summary>
        internal bool LandsEnterTapped { get; set; }
        public Cost Extra { get; set; }

        /// <summary>For flashback and the like that something else has given to the card. It becomes the way it was cast.</summary>
        public string Name { get; set; }

        /// <summary>For plot: only when a sorcery could be cast.</summary>
        public bool IsSorcerySpeed { get; set; }

        /// <summary>The turn on which it can be used first.</summary>
        public int FirstTurn { get; set; }
        public Duration Duration { get; set; } = Duration.EndOfTurn;
        public int Turn { get; set; }

        /// <summary>Set for "once each turn": the permanent that allows it.</summary>
        public CardInstance OnceFrom { get; set; }
        public object OnceKey { get; set; }

        /// <summary>For another cost for what something else allows: that other permission, whose own limit counts as well.</summary>
        internal PlayPermission AlsoUses { get; set; }

        /// <summary>For "If you cast a spell this way, it gains ...": what the permanent gets, or null.</summary>
        internal ManaGift Gift { get; set; }

        /// <summary>For "When you do, ...": the ability, and the permanent and the player it belongs to.</summary>
        internal (TriggeredAbility Ability, CardInstance Source, int ControllerId)? WhenPlayed { get; set; }

        /// <summary>The name of what allows it, which tells several permissions for one card apart.</summary>
        internal string From { get; set; }

        /// <summary>Whether it can only be used for some cards or once each turn, so that another one is the better choice.</summary>
        internal bool IsLimited => OnceFrom != null || OnceKey is PlayLimit || AlsoUses?.IsLimited == true;

        /// <summary>For "a permanent spell of each permanent type": "creature", or null when the type does not matter.</summary>
        internal string As { get; set; }

        /// <summary>For "as an Adventure": only the side with this type can be cast. Null for all.</summary>
        internal string OnlyType { get; set; }

        /// <summary>For "a permanent spell with mana value 2 or less": whether a side of the card may be cast with the mana value that a chosen X gives it. Null when that does not matter.</summary>
        internal Func<int, int, bool> AllowsManaValue { get; set; }

        /// <summary>For "during any turn you attacked with a token". Null for always.</summary>
        internal Func<bool> IsUsable { get; set; }

        /// <summary>For "for as long as you control this creature". Once this is true the permission ends, and it never comes back.</summary>
        internal Func<bool> IsOver { get; set; }

        /// <summary>Another cost for what a second permission allows. Everything else that this one says about the spell counts as well.</summary>
        /// <param name="other">The second permission, or null when the card can be cast from there by itself.</param>
        internal PlayPermission For(PlayPermission other)
        {
            if (other == null) return this;
            var (ownExtra, own) = (Extra, AllowsManaValue);
            Extra = ownExtra == null ? other.Extra : other.Extra == null ? ownExtra : ownExtra.With(other.Extra);
            if (other.AllowsManaValue != null) AllowsManaValue = (faceIndex, value) => own?.Invoke(faceIndex, value) != false && other.AllowsManaValue(faceIndex, value);
            if (Spends == ManaUse.AsItIs) Spends = other.Spends;
            IsAnyTime |= other.IsAnyTime;
            (ExilesAfterwards, GoesUnderLibrary, IsTransformed, CostsLess, Gift, AlsoUses) = (other.ExilesAfterwards, other.GoesUnderLibrary, other.IsTransformed, other.CostsLess, other.Gift, other);
            return this;
        }

        public bool IsFor(CardInstance card) => card.InstanceId == CardId && card.ZoneChangeCount == ZoneChanges && IsUsable?.Invoke() != false;
    }

    /// <summary>How many more cards of a group can be played: for "you may play one of those cards" and "up to two of them".</summary>
    internal sealed class PlayLimit
    {
        public int Left { get; set; }
    }

    /// <summary>A change to the rules that a resolved spell or ability leaves behind, such as "Your opponents can't cast spells this turn."</summary>
    internal sealed class RuleEffect
    {
        public RuleEffect(CardInstance source, int controllerId, StaticAbility ability, Duration duration, int turn)
        {
            Source = source;
            ControllerId = controllerId;
            Ability = ability;
            Duration = duration;
            Turn = turn;
        }

        public CardInstance Source { get; }
        public int ControllerId { get; }
        public StaticAbility Ability { get; }
        public Duration Duration { get; internal set; }
        public int Turn { get; }

        /// <summary>For "for as long as this creature remains tapped": once it is over, it does not come back.</summary>
        internal Func<bool> IsOver { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    public enum Duration { EndOfTurn, UntilYourNextTurn, UntilEndOfYourNextTurn, UntilYourNextEndStep, Permanent, EndOfCombat }

    /// <summary>
    /// A change to certain permanents that a resolved spell or ability leaves behind. Changes from static
    /// abilities are not stored: they are true for as long as the ability is there.
    /// </summary>
    public sealed class ContinuousEffect
    {
        private readonly Dictionary<int, int> _affected;

        /// <param name="cards">The permanents it applies to. Permanents that show up later are not affected.</param>
        /// <param name="change">What it changes.</param>
        /// <param name="duration">When it ends.</param>
        /// <param name="controllerId">Whose effect it is.</param>
        public ContinuousEffect(IEnumerable<CardInstance> cards, Modification change, Duration duration, int controllerId)
        {
            _affected = cards.Where(c => c.Zone == Models.ZoneType.Battlefield).ToDictionary(c => c.InstanceId, c => c.ZoneChangeCount);
            Change = change;
            Duration = duration;
            ControllerId = controllerId;
        }

        public Modification Change { get; }
        public Duration Duration { get; internal set; }
        public int ControllerId { get; }

        /// <summary>For "gain control of": who controls the permanents while this lasts.</summary>
        public int? NewControllerId { get; internal set; }

        /// <summary>Effects apply in the order in which they started.</summary>
        internal int Timestamp { get; set; }
        internal int Turn { get; set; }

        /// <summary>The spell or the permanent whose ability it comes from, if that is known.</summary>
        public int? SourceCardId { get; internal set; }

        /// <summary>For "for as long as you control this creature". Once this is true the effect ends, and it never comes back.</summary>
        internal Func<bool> IsOver { get; set; }

        /// <summary>
        /// What some of the permanents could not have when this began, as with Archetype of Courage. The effect was never made for those, so they do not
        /// get it later either.
        /// </summary>
        private HashSet<(int CardId, string Keyword)> _neverGiven;

        internal bool NeverGives(CardInstance card, string keyword) => _neverGiven?.Contains((card.InstanceId, keyword)) == true;

        internal void LeaveOut(CardInstance card, string keyword) => (_neverGiven = _neverGiven ?? new HashSet<(int, string)>()).Add((card.InstanceId, keyword));

        internal bool IsEmpty => _affected.Count == 0 && AlsoLater == null;

        /// <summary>For effects such as "creatures your opponents control attack this turn if able", which also count for those that come later.</summary>
        internal Func<CardInstance, bool> AlsoLater { get; set; }

        /// <summary>
        /// Whether it does again what another one still does, to the same permanents and for as long. Then only the later one counts, because somebody may do this as often as they like
        /// ("{0}: This permanent becomes an enchantment").
        /// </summary>
        internal bool Repeats(ContinuousEffect other) => Duration == other.Duration && (Duration == Duration.Permanent || (Turn == other.Turn && ControllerId == other.ControllerId))
            && NewControllerId == null && other.NewControllerId == null && IsOver == null && other.IsOver == null && AlsoLater == null && other.AlsoLater == null
            && _affected.Count == other._affected.Count && _affected.All(other._affected.Contains) && Change.Repeats(other.Change);

        /// <summary>A permanent that has left and come back is a new object, so the effect no longer applies.</summary>
        internal bool Affects(CardInstance card) => AlsoLater?.Invoke(card) == true || _affected.TryGetValue(card.InstanceId, out var count) && count == card.ZoneChangeCount;
    }

    /// <summary>
    /// A permanent that became a copy of something for a while. Of several the last one counts (613.7), and when that ends, the permanent is
    /// whatever the ones before it made of it.
    /// </summary>
    internal sealed class CopyForAWhile
    {
        private readonly int _zoneChanges;

        /// <param name="card">The permanent.</param>
        /// <param name="before">What it was a copy of until then, or null.</param>
        /// <param name="lasts">When it ends by itself.</param>
        /// <param name="playerId">Whose turn or end step that is about.</param>
        public CopyForAWhile(CardInstance card, CardCharacteristics before, Duration lasts, int playerId)
        {
            (Card, _zoneChanges) = (card, card.ZoneChangeCount);
            (Before, Face) = (before, card.CopiedFace);
            (Lasts, PlayerId) = (lasts, playerId);
        }

        public CardInstance Card { get; }
        public CardCharacteristics Before { get; set; }

        /// <summary>What it is a copy of meanwhile.</summary>
        public CardCharacteristics Face { get; set; }
        public Duration Lasts { get; }
        public int PlayerId { get; }

        /// <summary>For "for as long as this Equipment remains attached to it". Null when only time ends it.</summary>
        public Func<bool> IsOver { get; set; }

        /// <summary>A permanent that has left and come back is a new object, which this is no longer about.</summary>
        public bool IsGone => Card.ZoneChangeCount != _zoneChanges;
    }
}

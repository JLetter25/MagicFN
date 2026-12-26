using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    public enum Duration { EndOfTurn, UntilYourNextTurn, UntilEndOfYourNextTurn, UntilYourNextEndStep, Permanent }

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

        /// <summary>A permanent that has left and come back is a new object, so the effect no longer applies.</summary>
        internal bool Affects(CardInstance card) => AlsoLater?.Invoke(card) == true || _affected.TryGetValue(card.InstanceId, out var count) && count == card.ZoneChangeCount;
    }
}

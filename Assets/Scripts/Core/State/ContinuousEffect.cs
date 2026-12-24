using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;

namespace Commander.Core.State
{
    public enum Duration { EndOfTurn, UntilYourNextTurn, UntilEndOfYourNextTurn, Permanent }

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
        public Duration Duration { get; }
        public int ControllerId { get; }

        /// <summary>For "gain control of": who controls the permanents while this lasts.</summary>
        public int? NewControllerId { get; internal set; }

        /// <summary>Effects apply in the order in which they started.</summary>
        internal int Timestamp { get; set; }
        internal int Turn { get; set; }
        internal bool IsEmpty => _affected.Count == 0;

        /// <summary>A permanent that has left and come back is a new object, so the effect no longer applies.</summary>
        internal bool Affects(CardInstance card) => _affected.TryGetValue(card.InstanceId, out var count) && count == card.ZoneChangeCount;
    }
}

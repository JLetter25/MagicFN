using System.Collections.Generic;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// The abilities never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    /// <summary>
    /// What a suspended card does in exile (702.62): a time counter goes in each upkeep, and with the last one, however that was
    /// removed, its owner may play it. The third part, exiling it from the hand, is only on cards with suspend and a cost.
    /// </summary>
    internal static class Suspend
    {
        /// <summary>How a spell that was suspended counts as cast.</summary>
        public const string Name = "Suspend";

        /// <summary>For cards that gain suspend while they are in exile.</summary>
        public static CardBehavior WhileExiled { get; } = CreateBehavior();

        /// <summary>For suspend and vanishing.</summary>
        public static TriggerCondition LastTimeCounter => new TriggerCondition(TriggerType.CounterRemoved, TriggerSubject.Source)
        {
            CounterType = CounterType.Time, Fits = (e, _) => e.Card.GetCounters(CounterType.Time) == 0
        };

        public static IEnumerable<TriggeredAbility> CreateTriggers(string text) => new[]
        {
            new TriggeredAbility(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new Mode("Remove a time counter", new RemoveCounters(CardSet.Source, CounterType.Time, 1)))
            {
                Zone = ZoneType.Exile, Condition = new Condition("it has time counters", c => c.Source.IsSuspended)
            },
            new TriggeredAbility(text, LastTimeCounter, new Mode("Play it without paying its mana cost", new CastNow(CardSet.Source) { Name = Name, IncludesLands = true })) { Zone = ZoneType.Exile }
        };

        /// <summary>
        /// Vanishing: a time counter goes in each upkeep, and the permanent with the last one, however that was removed (702.63).
        /// </summary>
        /// <param name="behavior">What gets it.</param>
        /// <param name="number">How many time counters it enters with. 0 for vanishing without a number.</param>
        /// <param name="text">What players read.</param>
        public static void AddVanishing(CardBehavior behavior, int number, string text)
        {
            behavior.HasVanishing = true;
            if (number > 0) behavior.Enters = (behavior.Enters ?? new EntersRule()).With(CounterType.Time, number);
            behavior.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new Mode("Remove a time counter", new RemoveCounters(CardSet.Source, CounterType.Time, 1)))
            {
                Condition = new Condition("it has a time counter", c => c.Source.GetCounters(CounterType.Time) > 0)
            });
            behavior.Triggers.Add(new TriggeredAbility(text, LastTimeCounter, new Mode("Sacrifice it", new Sacrifice(CardSet.Source))));
        }

        private static CardBehavior CreateBehavior()
        {
            var behavior = new CardBehavior { HasSuspend = true };
            behavior.Triggers.AddRange(CreateTriggers("Suspend"));
            return behavior;
        }
    }
}

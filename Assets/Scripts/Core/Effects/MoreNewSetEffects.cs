using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What cards of the newest sets do when it takes more than a few lines. See OracleParser.NewSetsMore.cs.</summary>
    internal static class MoreNewSetScripts
    {
        /// <summary>
        /// "Put ten charge counters on it. If you do, remove ten charge counters from it at the beginning of the next end step." When it gets none, there
        /// is nothing to do later.
        /// </summary>
        public static IEnumerable<ChoiceRequest> PutForNow(EffectContext c, CardSet cards, string type, int count)
        {
            var before = cards.Find(c).ToDictionary(o => o, o => o.GetCounters(type));
            foreach (var card in before.Keys) c.Game.AddCounters(card.InstanceId, type, count);
            c.Selected.Clear();
            c.Selected.AddRange(before.Where(o => o.Key.GetCounters(type) > o.Value).Select(o => o.Key.InstanceId));
            if (c.Selected.Count == 0) yield break;
            var later = new SetUpTrigger($"At the beginning of the next end step, remove {Wording.Number(count)} {type} counters from it.", new TriggerCondition(TriggerType.EndStep), new RemoveCounters(CardSet.Selected, type, count));
            foreach (var request in later.Run(c)) yield return request;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Questions in which a player picks several cards.</summary>
    internal static class Picking
    {
        /// <summary>Any number of these cards, one after the other or all at once.</summary>
        /// <param name="label">Such as "Reveal {0}".</param>
        /// <param name="stop">Such as "Reveal no more".</param>
        /// <param name="picked">Gets what was picked, in this order.</param>
        public static IEnumerable<ChoiceRequest> AnyNumber(int playerId, string prompt, IEnumerable<CardInstance> cards, string label, string stop, List<CardInstance> picked)
        {
            const int all = 1;
            var left = cards.ToList();
            while (left.Count > 0)
            {
                var options = left.Select(c => new ChoiceOption(string.Format(label, c.Name), c.InstanceId)).ToList();
                if (left.Count > 1) options.Add(new ChoiceOption(string.Format(label, $"all {left.Count} of them"), value: all));
                options.Add(new ChoiceOption(stop));
                var ask = new ChoiceRequest(ChoiceType.Card, playerId, prompt, options);
                yield return ask;
                var chosen = left.Where(c => ask.Answer.Value == all || c.InstanceId == ask.CardId).ToList();
                if (chosen.Count == 0) yield break;
                picked.AddRange(chosen);
                left.RemoveAll(chosen.Contains);
            }
        }
    }
}

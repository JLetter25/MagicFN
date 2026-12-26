using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    internal static class AfterThatScripts
    {
        /// <summary>Rule 701.71: loyalty counters on a Jace token of yours, which is created first if there is none.</summary>
        public static IEnumerable<ChoiceRequest> EmpowerJace(EffectContext c, Amount count)
        {
            var n = count.Evaluate(c);
            List<CardInstance> FindJaces() => c.Controller.Battlefield.Where(o => o.IsToken && o.IsPlaneswalker && o.Effective.HasType("Jace")).ToList();
            if (FindJaces().Count == 0) foreach (var request in c.CreateTokens(c.ControllerId, Tokens.Jace, 1)) yield return request;
            var options = FindJaces();
            if (options.Count == 0) yield break;
            var jace = options[0];
            if (options.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, "Choose a Jace token to empower.", options, "Empower {0}");
                yield return ask;
                jace = options.First(o => o.InstanceId == ask.CardId);
            }
            if (n > 0) c.Game.AddCounters(jace.InstanceId, CounterType.Loyalty, n);
        }

        /// <summary>Grindstone: again and again, for as long as the two cards share a color.</summary>
        public static IEnumerable<ChoiceRequest> RepeatForColors(EffectContext c, Effect mill, bool onlyNonland)
        {
            while (true)
            {
                var before = c.MovedCards.Count();
                foreach (var request in mill.Run(c)) yield return request;
                var milled = c.MovedCards.Skip(before).Where(m => m.Card.Cause == MoveCause.Milled && EffectContext.IsPublic(m.To)).Select(m => m.Card)
                    .Where(card => !onlyNonland || !card.Looks.HasType("Land")).ToList();
                if (milled.Count < 2 || !milled[0].Looks.Colors.Intersect(milled[1].Looks.Colors).Any()) yield break;
            }
        }
    }
}

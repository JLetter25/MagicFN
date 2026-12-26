using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LastStaples.cs do.</summary>
    internal static class LastScripts
    {
        private static CardSet These(IEnumerable<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>"Choose a counter on target permanent. Put an additional counter of that kind on that permanent."</summary>
        public static IEnumerable<ChoiceRequest> AddOneOfAKind(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).Where(o => o.Counters.Count > 0).ToList())
            {
                var kinds = card.Counters.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose which counter {card.Name} gets one more of.", kinds.Select((k, i) => new ChoiceOption($"A {k} counter", value: i)), card.InstanceId);
                if (kinds.Count > 1) yield return ask;
                c.Game.AddCounters(card.InstanceId, kinds[kinds.Count > 1 ? ask.Value : 0], 1);
            }
        }

        /// <summary>"Search your library for a red instant card and cast that card without paying its mana cost. Then shuffle."</summary>
        public static IEnumerable<ChoiceRequest> SearchAndCast(EffectContext c, CardFilter what)
        {
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, Wording.One(what.Text), o => what.Matches(o, c), 1, found)) yield return request;
            if (found.Count > 0) foreach (var request in new CastNow(These(found)).Run(c)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }
    }
}

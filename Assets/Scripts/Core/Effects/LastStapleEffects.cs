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

        /// <summary>"Search your library for a red instant card and cast that card without paying its mana cost. Then shuffle."</summary>
        public static IEnumerable<ChoiceRequest> SearchAndCast(EffectContext c, CardFilter what)
        {
            var found = new List<CardInstance>();
            foreach (var request in SingleCards.Search(c, c.Controller, c.Controller, what.Text, o => what.Matches(o, c), 1, found)) yield return request;
            if (found.Count > 0) foreach (var request in new CastNow(These(found)).Run(c)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the last of the seldom played cards do. See OracleParser.SeldomRare.cs and OracleParser.SeldomRareScenes.cs.</summary>
    internal static class SeldomRare
    {
        private static CardSet These(IReadOnlyList<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>Tokens that were returned count as well, although they are gone at once. A commander that goes to the command zone instead does not.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAndCount(EffectContext c, CardSet cards, Effect then)
        {
            var returned = cards.Find(c).Select(o => (Card: o, Count: o.ZoneChangeCount)).ToList();
            c.Game.MoveCards(returned.Select(o => o.Card.InstanceId).ToList(), ZoneType.Hand);
            if (c.State.IsMoveOpen) yield return null;
            c.ChosenNumber = returned.Count(o => o.Card.ZoneChangeCount != o.Count && (o.Card.IsToken || o.Card.Zone == ZoneType.Hand));
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>The target opponent exiles cards until there is one of a kind, and you may cast it at once.</summary>
        public static IEnumerable<ChoiceRequest> CastFromTheirs(EffectContext c, CardFilter wanted, ManaGift gift)
        {
            var player = PlayerSet.Target().Find(c).FirstOrDefault();
            if (player == null) yield break;
            var found = SingleCards.ExileUntil(c, player, o => wanted.Matches(o, c)).Where(o => wanted.Matches(o, c)).ToList();
            foreach (var request in new CastNow(These(found)) { Gift = gift }.Run(c)) yield return request;
        }

        /// <summary>"You may sacrifice X Foods. When you do, ...": the number is chosen first, and nothing follows when it is 0.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeX(EffectContext c, CardFilter filter, Effect then)
        {
            var possible = c.Controller.Battlefield.Where(o => filter.Matches(o, c) && !o.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
            var chosen = new List<CardInstance>();
            while (chosen.Count < possible.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: sacrifice {Wording.One(filter.Text)}?{(chosen.Count == 0 ? "" : $" ({chosen.Count} so far)")}", possible.Except(chosen), "Sacrifice {0}", chosen.Count == 0 ? "Sacrifice nothing" : "No more");
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (chosen.Count == 0) yield break;
            c.Game.Sacrifice(chosen.Select(o => o.InstanceId).ToList());
            c.LastAmount = chosen.Count;
            foreach (var request in then.Run(c)) yield return request;
        }
    }
}

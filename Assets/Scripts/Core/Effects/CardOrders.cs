using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// In which order cards lie in a library or a graveyard. Whoever owns cards that go to the same place together may arrange them (401.4 and
    /// 404.3). The engine asks about that itself, see <see cref="OpenOrder"/>. Here is what an effect says about it.
    /// </summary>
    internal static class CardOrders
    {
        private static readonly Regex AboutGraveyards = new Regex(@"\b(?:top|bottom)(?: [a-z]+){0,3} cards? (?:of|in|from) (?:[a-z']+ ){1,3}graveyard|\bcards? (?:is |are )?(?:directly )?(?:above|below) ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex AboutBottoms = new Regex(@"\bbottom(?: [a-z]+){0,2} cards?\b|\bfrom the bottom of\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Whoever still has so few cards will soon draw those from the bottom as well.</summary>
        private const int FewCards = 20;

        /// <summary>"On the bottom in a random order", which nobody may change.</summary>
        public static void PutOnBottomAtRandom(EffectContext c, IEnumerable<CardInstance> cards)
        {
            var ids = cards.Select(o => o.InstanceId).ToList();
            c.State.Random.Shuffle(ids);
            c.Game.MoveCards(ids, ZoneType.Library, toLibraryBottom: true, isInOrder: true);
        }

        /// <summary>Asks in which order cards go on top of a library, before they move. This is for whoever is told to do it, and that may not be their owner.</summary>
        /// <param name="order">The answer, from the topmost card on.</param>
        public static IEnumerable<ChoiceRequest> Arrange(EffectContext c, PlayerState player, IEnumerable<CardInstance> cards, List<int> order)
        {
            var left = cards.ToList();
            // The same card twice can lie either way.
            while (CountNames(left) > 1)
            {
                var options = left.Select(o => new ChoiceOption($"Put {o.Name} there", o.InstanceId)).ToList();
                if (left.Count > 2) options.Add(new ChoiceOption(order.Count == 0 ? "Keep this order" : "The rest as they are"));
                var ask = new ChoiceRequest(ChoiceType.CardOrder, player.PlayerId, $"{c.Source.Name}: choose the card that goes {(order.Count == 0 ? "on top" : "next")}.", options);
                yield return ask;
                if (ask.CardId == null) break;
                order.Add(ask.CardId.Value);
                left.RemoveAll(o => o.InstanceId == ask.CardId);
            }
            order.AddRange(left.Select(o => o.InstanceId));
        }

        internal static int CountNames(IEnumerable<CardInstance> cards) => cards.Select(o => o.Name).Distinct().Count();

        /// <summary>True for a card that makes a difference between cards by where they lie in a graveyard, or on the bottom of a library.</summary>
        internal static bool IsAboutOrder(CardDefinition card, ZoneType zone) => (zone == ZoneType.Graveyard ? AboutGraveyards : AboutBottoms).IsMatch(card.OracleText ?? "");

        /// <summary>
        /// True for a question about the order on the bottom of a library, as long as it takes many turns to get there. Whoever does not
        /// want to stop everywhere is not asked then.
        /// </summary>
        public static bool HardlyMatters(GameState state) => state.PendingChoice?.Type == ChoiceType.CardOrder && state.PendingChoice.Request == null &&
            state.OpenOrders.FirstOrDefault() is OpenOrder open && open.IsBottom && state.GetPlayer(open.OwnerId).Library.Count > FewCards && !state.IsOrderNoticed(open.OwnerId, ZoneType.Library);
    }
}

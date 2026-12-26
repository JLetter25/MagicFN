using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Cards that take something out of somebody's library, often together with everything that has the same name in the hand and the graveyard.</summary>
    internal static class Extractions
    {
        /// <summary>The name under which <see cref="EffectContext.RememberAs"/> keeps the cards that came from a hand.</summary>
        public const string FromHand = "exiled from a hand";

        private static string Name(ZoneType zone) => zone.ToString().ToLowerInvariant();

        /// <summary>
        /// "Search that player's graveyard, hand, and library for all cards with that name and exile them. Then that player shuffles." For "all cards" those in the
        /// graveyard have to be found, because everybody sees them. Nobody has to find a card in a hidden zone, and for "any number of cards" none at all (701.23b).
        /// </summary>
        /// <param name="c">What makes its controller search.</param>
        /// <param name="player">Whose cards are searched.</param>
        /// <param name="names">The names that are looked for. Without any the zones are searched all the same, and for null nobody searches.</param>
        /// <param name="most">How many cards can be exiled.</param>
        /// <param name="isAll">True for "all cards with that name".</param>
        /// <param name="onlyLibrary">For cards that search nothing else.</param>
        public static IEnumerable<ChoiceRequest> ExileNamed(EffectContext c, PlayerState player, IReadOnlyList<string> names, int most, bool isAll, bool onlyLibrary = false)
        {
            if (names == null)
            {
                c.Selected.Clear();
                c.RememberAs(FromHand, Enumerable.Empty<int>());
                c.Game.Shuffle(player.PlayerId);
                yield break;
            }
            // Whoever cannot search libraries still searches the other two zones.
            var searcher = c.Controller;
            var canSearch = Searching.IsPossible(c, searcher, player);
            var library = canSearch ? Searching.FindCards(c, searcher, player) : Enumerable.Empty<CardInstance>();
            var left = (onlyLibrary ? library : player.Graveyard.Concat(player.Hand).Concat(library)).Where(o => o.HasNameOf(names)).ToList();
            var found = isAll ? left.Where(o => o.Zone == ZoneType.Graveyard).ToList() : new List<CardInstance>();
            left.RemoveAll(found.Contains);
            var what = names.Count == 1 ? $"which {names[0]} of {player.Name}" : $"which of these cards of {player.Name}";
            while (left.Count > 0 && found.Count < most)
            {
                // Those with one name in the same zone are all alike.
                var options = left.GroupBy(o => (o.Name, o.Zone)).Select(g => new ChoiceOption($"Exile {g.Key.Name} from the {Name(g.Key.Zone)}{(g.Count() > 1 ? $" ({g.Count()} there)" : "")}", g.First().InstanceId)).ToList();
                var all = left.Count == 1 || left.Count > most - found.Count ? null
                    : new ChoiceOption($"Exile all {left.Count} of them ({string.Join(", ", left.GroupBy(o => o.Zone).Select(g => $"{g.Count()} from the {Name(g.Key)}"))})");
                if (all != null) options.Insert(0, all);
                options.Add(new ChoiceOption(found.Count == 0 ? "Exile nothing" : "Exile nothing more"));
                var ask = new ChoiceRequest(ChoiceType.Card, canSearch ? Searching.FindChooser(c, searcher, player) : searcher.PlayerId,
                    $"{c.Source.Name}: {what} do you exile?{(most == int.MaxValue ? "" : $" ({found.Count} of {most} chosen)")}", options, c.Source.InstanceId);
                yield return ask;
                if (all != null && ask.Answer == all)
                {
                    found.AddRange(left);
                    break;
                }
                if (!(ask.CardId is int id)) break;
                found.Add(c.State.GetCard(id));
                left.RemoveAll(o => o.InstanceId == id);
            }

            c.RememberAs(FromHand, found.Where(o => o.Zone == ZoneType.Hand).Select(o => o.InstanceId));
            c.Selected.Clear();
            c.Selected.AddRange(found.Select(o => o.InstanceId));
            c.Game.Write($"{searcher.Name} exiles {(found.Count == 0 ? "nothing" : string.Join(", ", found.Select(o => $"{o.Name} from the {Name(o.Zone)}")))} of {player.Name}.");
            if (canSearch) Searching.Finish(c, player, searcher, found.Where(o => o.Zone == ZoneType.Library).ToList());
            c.Game.MoveCards(found.Where(o => o.Zone != ZoneType.Exile).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>"You choose a nonland card from it", when the hand has been revealed. The cards stay where they are, unless they are exiled.</summary>
        public static IEnumerable<ChoiceRequest> ChooseInHand(EffectContext c, PlayerSet who, CardFilter cards, int most, bool isUpTo, bool exiles)
        {
            c.Selected.Clear();
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var left = player.Hand.Where(o => cards.Matches(o, c)).ToList();
            while (left.Count > 0 && c.Selected.Count < most)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose a card from {player.Name}'s hand{(most > 1 ? $" ({c.Selected.Count} of up to {most} chosen)" : "")}.", left,
                    exiles ? "Exile {0}" : "Choose {0}", !isUpTo ? null : c.Selected.Count == 0 ? "None" : "Nothing more");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                c.Selected.Add(id);
                left.RemoveAll(o => o.InstanceId == id);
            }
            if (exiles) c.Game.MoveCards(c.Selected.ToList(), ZoneType.Exile);
            else if (c.Selected.Count > 0) c.Game.Write($"{c.Controller.Name} chooses {c.State.GetCard(c.Selected[0]).Name}.");
        }

        /// <summary>"Search target player's library for three cards and exile them. Then that player shuffles."</summary>
        /// <param name="c">What makes its controller search.</param>
        /// <param name="player">Whose library it is.</param>
        /// <param name="what">How the cards are called in the question, or null for any card.</param>
        /// <param name="cards">What can be found, or null for any card.</param>
        /// <param name="count">How many of them.</param>
        /// <param name="isUpTo">For "up to three cards". Otherwise as many as possible have to be found, when any card will do (701.23d).</param>
        /// <param name="to">Where they go.</param>
        /// <param name="then">What happens before the library is shuffled, or null.</param>
        public static IEnumerable<ChoiceRequest> TakeOut(EffectContext c, PlayerState player, string what, CardFilter cards, int count, bool isUpTo, ZoneType to, Effect then = null)
        {
            var (searcher, found) = (c.Controller, new List<CardInstance>());
            foreach (var request in Searching.Run(c, player, searcher, $"{what} in {player.Name}'s library", o => cards == null || cards.Matches(o, c), count, found, mustFind: cards == null && !isUpTo)) yield return request;
            c.Selected.Clear();
            c.Selected.AddRange(found.Select(o => o.InstanceId));
            c.Game.MoveCards(c.Selected.ToList(), to);
            if (c.State.IsMoveOpen) yield return null;
            if (found.Count > 0) c.Game.Write($"{searcher.Name} finds {string.Join(", ", found.Select(o => o.Name))} in {player.Name}'s library.");
            if (then != null) foreach (var request in then.Run(c)) yield return request;
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>For Head Games: a hand goes on top of its owner's library, and somebody else chooses that many cards for it out of the whole library.</summary>
        public static IEnumerable<ChoiceRequest> ExchangeHand(EffectContext c, PlayerState player)
        {
            var (searcher, found, hand) = (c.Controller, new List<CardInstance>(), player.Hand.Select(o => o.InstanceId).ToList());
            // Their order only matters for somebody who does not see the whole library.
            c.Game.MoveCards(hand, ZoneType.Library, isInOrder: !c.State.FindRules(RuleType.SearchesOnlyTop, searcher).Any());
            if (c.State.IsMoveOpen) yield return null;
            // "That many" are those that were really put there, and not a commander that went elsewhere.
            var count = hand.Count(id => c.State.GetCard(id).Zone == ZoneType.Library);
            foreach (var request in Searching.Run(c, player, searcher, $"{Wording.Count(count, "card")} for {player.Name}'s hand", _ => true, count, found, mustFind: true)) yield return request;
            c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Hand);
            if (c.State.IsMoveOpen) yield return null;
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>For Knowledge Exploitation: "You may cast that card without paying its mana cost. Then that player shuffles."</summary>
        public static IEnumerable<ChoiceRequest> CastFromLibrary(EffectContext c, PlayerState player, string what, CardFilter cards)
        {
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, player, c.Controller, $"{what} in {player.Name}'s library", o => cards.Matches(o, c), 1, found)) yield return request;
            foreach (var request in new CastNow(new CardSet("that card", _ => found)).Run(c)) yield return request;
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>"Choose a card name", which is <see cref="EffectContext.ChosenType"/> after that.</summary>
        public static IEnumerable<ChoiceRequest> ChooseName(EffectContext c, string kind)
        {
            var ask = ChooseCardName.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, kind);
            yield return ask;
            c.ChosenType = ask.Answer.Label;
            c.Game.Write($"{c.Controller.Name} names {ask.Answer.Label}.");
        }
    }
}

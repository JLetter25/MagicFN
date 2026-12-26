using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the wordings in OracleParser.SeldomSentences.cs do with cards that come back, Auras, colors and mana.</summary>
    internal static class SeldomMoves
    {
        /// <summary>"Return all creature cards in your graveyard that were put there from the battlefield this turn to the battlefield."</summary>
        /// <param name="onlyYours">Whether only your graveyard counts.</param>
        /// <param name="onlyDead">True for cards from the battlefield, false for cards from anywhere this turn, and null for all cards that are there.</param>
        /// <param name="isYours">Whether you control what comes back, and not its owner.</param>
        public static IEnumerable<ChoiceRequest> ReturnTheDead(EffectContext c, CardFilter filter, Side whose, bool? onlyDead, bool toHand, bool isTapped, bool isYours)
        {
            bool Fits(CardInstance card)
            {
                if (!filter.Matches(card, c)) return false;
                if (onlyDead == null) return true;
                var put = c.State.History.LastOrDefault(e => e.Type == TriggerType.PutIntoGraveyard && e.Card == card);
                return put != null && (!onlyDead.Value || put.CameFrom == ZoneType.Battlefield);
            }

            var cards = c.State.LivingPlayers.Where(p => whose == Side.Any || (p.PlayerId == c.ControllerId) == (whose == Side.You)).SelectMany(p => p.Graveyard).Where(Fits).Select(o => o.InstanceId).ToList();
            c.Selected.Clear();
            if (toHand) c.Game.MoveCards(cards, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(cards, o => isYours ? c.ControllerId : o.OwnerId, isTapped)) yield return request;
            if (c.State.IsMoveOpen) yield return null;
            c.Selected.AddRange(cards.Where(id => c.State.TryGetCard(id, out var card) && card.Zone == (toHand ? ZoneType.Hand : ZoneType.Battlefield)));
        }

        /// <summary>"Return target Aura or Equipment card from your graveyard to the battlefield attached to a creature you control."</summary>
        public static IEnumerable<ChoiceRequest> ReturnAttached(EffectContext c, CardSet cards, CardFilter host)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var hosts = host.FindIn(ZoneType.Battlefield, c).Where(o => SceneScripts.CanBeAttached(card, o, c)).ToList();
                if (hosts.Count == 0)
                {
                    // An Aura that cannot be attached stays where it is (303.4i).
                    if (!card.Face.HasType("Aura")) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                    continue;
                }
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what is {card.Name} attached to?", hosts, "Attach it to {0}");
                yield return ask;
                var chosen = c.State.GetCard(ask.CardId.Value);
                foreach (var request in SceneScripts.PutAttached(c, new[] { card }, new CardSet("it", _ => new[] { chosen }))) yield return request;
            }
        }

        /// <summary>"Target creature becomes the color or colors of your choice until end of turn."</summary>
        public static IEnumerable<ChoiceRequest> BecomeColors(EffectContext c, CardSet cards)
        {
            var all = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
            var names = new[] { "White", "Blue", "Black", "Red", "Green" };
            var chosen = new List<ManaType>();
            while (chosen.Count < all.Length)
            {
                var options = Enumerable.Range(0, all.Length).Where(i => !chosen.Contains(all[i])).Select(i => new ChoiceOption(names[i], value: i));
                if (chosen.Count > 0) options = options.Append(new ChoiceOption("No more colors", value: -1));
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which {(chosen.Count == 0 ? "color" : "color as well")}?", options, c.Source.InstanceId);
                yield return ask;
                if (ask.Value < 0) break;
                chosen.Add(all[ask.Value]);
            }
            var colors = chosen.ToArray();
            foreach (var request in new ChangeUntilEot(cards, _ => new Modification { SetColors = colors }).Run(c)) yield return request;
        }

        /// <summary>"Forage": exile three cards from your graveyard or sacrifice a Food. (701.61)</summary>
        /// <param name="then">What happens if the player did it.</param>
        public static IEnumerable<ChoiceRequest> Forage(EffectContext c, Effect then)
        {
            bool IsFood(CardInstance o) => o.Effective.HasType("Food") && o.CanBeSacrificed;
            var foods = c.Controller.Battlefield.Where(IsFood).ToList();
            var options = new List<ChoiceOption>();
            if (c.Controller.Graveyard.Count >= 3) options.Add(new ChoiceOption("Exile three cards from your graveyard", value: 1));
            if (foods.Count > 0) options.Add(new ChoiceOption("Sacrifice a Food", value: 2));
            if (options.Count == 0) yield break;
            options.Add(new ChoiceOption("Do not forage", value: 0));
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: forage?", options, c.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) yield break;
            var count = ask.Value == 1 ? 3 : 1;
            var chosen = new List<int>();
            while (chosen.Count < count)
            {
                var left = (ask.Value == 1 ? c.Controller.Graveyard : foods).Where(o => !chosen.Contains(o.InstanceId)).ToList();
                var pick = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: forage ({chosen.Count + 1} of {count}).", left, ask.Value == 1 ? "Exile {0}" : "Sacrifice {0}");
                yield return pick;
                chosen.Add(pick.CardId.Value);
            }
            if (ask.Value == 1) c.Game.MoveCards(chosen, ZoneType.Exile);
            else c.Game.Sacrifice(chosen);
            if (c.State.IsMoveOpen) yield return null;
            foreach (var request in then.Run(c)) yield return request;
        }
    }
}

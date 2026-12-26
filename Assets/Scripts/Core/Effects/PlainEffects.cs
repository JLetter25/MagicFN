using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Steps for the sentences in OracleParser.PlainWords.cs.</summary>
    internal static class PlainScripts
    {
        /// <summary>"You may put a land card from your hand onto the battlefield. If you don't, draw a card."</summary>
        public static IEnumerable<ChoiceRequest> OrElse(EffectContext c, Effect may, Effect otherwise)
        {
            var before = c.State.Moves.Count;
            var selected = c.Selected.ToList();
            foreach (var request in may.Run(c)) yield return request;
            if (c.State.Moves.Count > before) yield break;
            // "It" is still the same card, also after it could not be put anywhere.
            c.Selected.Clear();
            c.Selected.AddRange(selected);
            foreach (var request in otherwise.Run(c)) yield return request;
        }

        /// <summary>"Discard a card. If you do, draw a card."</summary>
        public static IEnumerable<ChoiceRequest> IfMoved(EffectContext c, Effect first, Effect then)
        {
            var before = c.State.Moves.Count;
            foreach (var request in first.Run(c)) yield return request;
            if (c.State.Moves.Count == before) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"You may discard a card or sacrifice a land. If you do, ..."</summary>
        public static IEnumerable<ChoiceRequest> PayEither(EffectContext c, IReadOnlyList<(string Text, Cost Cost)> ways, Effect then)
        {
            var possible = ways.Where(w => c.Game.CouldPay(c.ControllerId, w.Cost, c.Source)).ToList();
            if (possible.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: what do you want to do?",
                possible.Select((w, i) => new ChoiceOption(w.Text, value: i)).Append(new ChoiceOption("Nothing", value: -1)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value < 0) yield break;
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, possible[ask.Value].Cost.For(c), possible[ask.Value].Text + "?", c.Source, payment)) yield return request;
            if (!payment.IsSuccess) yield break;
            c.Pay(payment.PaidCards);
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"You may pay any amount of life. If you do, draw that many cards."</summary>
        public static IEnumerable<ChoiceRequest> PayLifeToDraw(EffectContext c)
        {
            // Nobody can draw more cards than there are, so more life would only be lost.
            var most = Math.Min(c.Controller.Life, c.Controller.Library.Count);
            if (most <= 0 || !c.Game.CouldPay(c.ControllerId, new Cost { Life = 1 }, c.Source)) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how much life do you pay?",
                Enumerable.Range(0, most + 1).Select(n => new ChoiceOption(n == 0 ? "Pay nothing" : $"Pay {n} life", value: n)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) yield break;
            c.Game.ChangeLife(c.ControllerId, -ask.Value);
            foreach (var request in Draws.Take(c, c.ControllerId, ask.Value)) yield return request;
        }

        /// <summary>"Choose a card at random in your graveyard. If it's a creature card, put it onto the battlefield. Otherwise, put it into your hand."</summary>
        public static IEnumerable<ChoiceRequest> RandomFromGraveyard(EffectContext c, CardFilter ontoBattlefield)
        {
            if (c.Controller.Graveyard.Count == 0) yield break;
            var card = c.Controller.Graveyard[c.State.Random.Next(c.Controller.Graveyard.Count)];
            c.Game.Write($"{c.Source.Name} chooses {card.Name} at random.");
            if (!ontoBattlefield.Matches(card, c)) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
        }

        /// <summary>"Search your library for a card, then shuffle and put that card third from the top."</summary>
        public static IEnumerable<ChoiceRequest> SearchToThird(EffectContext c)
        {
            if (!Searching.IsPossible(c, c.Controller))
            {
                c.Game.Shuffle(c.ControllerId);
                yield break;
            }
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you search for?", c.Controller.Library.OrderBy(o => o.Name).ToList(), "Take {0}", "None");
            yield return ask;
            c.Game.ReportSearch(c.ControllerId);
            c.Game.Shuffle(c.ControllerId);
            if (!(ask.CardId is int id)) yield break;
            // The order of the others stays random.
            var top = c.Controller.Library.Select(o => o.InstanceId).Where(o => o != id).Take(2).Append(id).ToList();
            c.Game.ArrangeLibraryTop(c.ControllerId, top);
        }

        /// <summary>"Return it to the battlefield transformed under its owner's control."</summary>
        public static IEnumerable<ChoiceRequest> ReturnTransformed(EffectContext c, CardSet cards, bool isYours, bool isTapped)
        {
            // "Exile it, then return it": it has moved, but only because this effect did that.
            var there = cards.Find(c);
            var moved = cards.Recall(c).Where(o => !there.Contains(o) && !o.HasLeftGame && c.MovedCards.Any(m => m.Card.CardId == o.InstanceId && m.To == o.Zone && m.Card.ZoneChangeCount == o.ZoneChangeCount - 1)).ToList();
            foreach (var card in there.Concat(moved))
            {
                // Something without another face stays where it is (712.14b).
                if (card.Definition.CardFaces.Length < 2) continue;
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, isYours ? c.ControllerId : card.OwnerId, isTapped, 1)) yield return request;
            }
        }

        /// <summary>"You may put a land card from a graveyard onto the battlefield tapped under your control."</summary>
        public static IEnumerable<ChoiceRequest> PutFromPiles(EffectContext c, CardFilter filter, bool alsoHand, bool isAnyGraveyard, bool isTapped, bool isMay)
        {
            c.Selected.Clear();
            var cards = (isAnyGraveyard ? c.State.LivingPlayers.SelectMany(p => p.Graveyard) : c.Controller.Graveyard).Concat(alsoHand ? c.Controller.Hand : Enumerable.Empty<CardInstance>())
                .Where(o => filter.Matches(o, c)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you put onto the battlefield?", cards, "Put {0} onto the battlefield", isMay ? "None" : null);
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, isTapped)) yield return request;
            if (c.State.GetCard(id).Zone == ZoneType.Battlefield) c.Selected.Add(id);
        }
    }
}

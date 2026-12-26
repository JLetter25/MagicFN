using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the last of the seldom played cards do. OracleParser.SeldomRareScenes.cs has the sentences that lead here.</summary>
    internal static class SeldomLast
    {
        private static CardSet These(IReadOnlyList<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>The cards in exile that are creature cards and were exiled with the source. What was only a creature on the battlefield is none.</summary>
        private static List<CardInstance> FindExiledCreatures(EffectContext c) =>
            OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && !o.IsHidden && o.Face.IsCreature).ToList();

        /// <summary>
        /// "For as long as this Equipment remains attached to it, that creature becomes a copy of a creature card exiled with this Equipment." Nothing happens when
        /// it is not attached to that creature any more, and the player chooses again each time.
        /// </summary>
        public static IEnumerable<ChoiceRequest> CopyWhileAttached(EffectContext c)
        {
            var (gear, times) = (c.Source, c.Source.ZoneChangeCount);
            if (!c.IsSourceStillThere || gear.AttachedToId != c.Trigger?.Amount) yield break;
            var host = c.State.GetCard(gear.AttachedToId.Value);
            var cards = FindExiledCreatures(c);
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{gear.Name}: what does {host.Name} become a copy of?", cards, "Copy {0}");
            yield return ask;
            var entered = host.ZoneChangeCount;
            bool IsOver() => gear.Zone != ZoneType.Battlefield || gear.ZoneChangeCount != times || gear.AttachedToId != host.InstanceId || host.ZoneChangeCount != entered;
            c.Game.BecomeCopy(host.InstanceId, c.State.GetCard(ask.CardId.Value).FaceToCopy, isOver: IsOver);
        }

        /// <summary>"Choose a creature card exiled with ~." The permanent remembers it until the next choice.</summary>
        public static IEnumerable<ChoiceRequest> ChooseExiled(EffectContext c)
        {
            var cards = FindExiledCreatures(c);
            if (!c.IsSourceStillThere || cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: whose abilities does it have from now on?", cards, "{0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Source.NotedCard = (card.InstanceId, card.ZoneChangeCount);
            c.State.Touch();
            c.Game.Write($"{c.Controller.Name} chooses {card.Name} for {c.Source.Name}.");
        }

        /// <summary>"The last chosen card", as long as it is still in exile.</summary>
        public static IEnumerable<CardInstance> FindLastChosen(EffectContext c) =>
            c.Source.NotedCard is (int CardId, int ZoneChanges) noted && c.State.TryGetCard(noted.CardId, out var card) && card.Zone == ZoneType.Exile && card.ZoneChangeCount == noted.ZoneChanges
                ? new[] { card } : Array.Empty<CardInstance>();

        /// <summary>
        /// "For each fellowship vote, the voter chooses a creature they control. You gain control of each creature chosen this way, and they gain ..." They choose in
        /// turn order, and may choose the same one again for another vote.
        /// </summary>
        public static IEnumerable<ChoiceRequest> TakeVoted(EffectContext c, int vote, CardFilter what, CardBehavior given)
        {
            var chosen = new List<CardInstance>();
            foreach (var voter in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                for (var left = c.Votes.Count(v => v.PlayerId == voter.PlayerId && v.Choice == vote); left > 0; left--)
                {
                    var own = voter.Battlefield.Where(o => what.Matches(o, c)).ToList();
                    if (own.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(voter.PlayerId, $"{c.Source.Name}: which {what.Text} do you choose? {c.Controller.Name} gains control of it.", own, "Choose {0}");
                    yield return ask;
                    var card = c.State.GetCard(ask.CardId.Value);
                    c.Game.Write($"{voter.Name} chooses {card.Name}.");
                    if (!chosen.Contains(card)) chosen.Add(card);
                }
            }
            if (chosen.Count == 0) yield break;
            foreach (var request in new GainControl(These(chosen), Duration.Permanent).Run(c)) yield return request;
            foreach (var request in new GainForGood(These(chosen), given).Run(c)) yield return request;
        }
    }
}

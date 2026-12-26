using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the old keywords and ability words do that only a few cards have.</summary>
    internal static class OldScripts
    {
        /// <summary>Reveals cards from the top of the library, casts those with the same name for free, and puts the others on the bottom (702.60a).</summary>
        public static IEnumerable<ChoiceRequest> Ripple(EffectContext c, int count)
        {
            var cards = c.Controller.Library.Take(count).ToList();
            var names = (c.Trigger?.Snapshot ?? c.Remember(c.Source)).Names;
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}, ripple {count}: reveal the top {Wording.Count(cards.Count, "card")} of your library? You may cast each one named {c.Source.Name} for free, and the others go on the bottom.",
                c.Source.InstanceId, "Reveal them", "Don't reveal them");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", cards.Select(o => o.Name))}.");
            var there = cards.ToDictionary(o => o, o => o.ZoneChangeCount);
            var left = new CardSet("those cards", _ => cards.Where(o => o.Zone == ZoneType.Library && o.ZoneChangeCount == there[o]).ToList());
            foreach (var request in new CastNow(left, new CardFilter("spells with the same name") { Where = (card, _) => card.HasNameOf(names) }) { IsAnyNumber = true }.Run(c)) yield return request;
            c.Game.MoveCards(left.Find(c).Select(o => o.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>"Exile it haunting target creature." (702.55a)</summary>
        public static readonly Effect Haunt = new Sequence(new ExilePermanent(CardSet.TriggerCard) { SelectsCards = true }, new Act(c =>
        {
            var haunted = CardSet.Target().Find(c).FirstOrDefault();
            if (haunted == null) return;
            foreach (var card in CardSet.Selected.Find(c).Where(o => o.Zone == ZoneType.Exile))
            {
                card.Haunts = (haunted.InstanceId, haunted.ZoneChangeCount);
                c.Game.Write($"{card.Name} haunts {haunted.Name}.");
            }
        }));

        /// <summary>"You may exchange this permanent with an Aura card in your hand." When one half of that is not possible, nothing happens (702.65).</summary>
        public static IEnumerable<ChoiceRequest> SwapAura(EffectContext c)
        {
            var aura = c.Source;
            if (!c.IsSourceStillThere || aura.OwnerId != c.ControllerId) yield break;
            var host = aura.AttachedToId is int hostId ? c.State.GetCard(hostId) : null;
            var player = aura.AttachedToPlayerId is int playerId ? c.State.GetPlayer(playerId) : null;
            var options = c.Controller.Hand.Where(o => o.Face.HasType("Aura") && (host != null ? SceneScripts.CanBeAttached(o, host, c) : player != null && SceneScripts.CanEnchant(o, player))).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{aura.Name}: exchange it with which Aura card from your hand? That one will be on {host?.Name ?? player.Name} instead.", options, "Exchange it with {0}", "Don't exchange it");
            yield return ask;
            if (!(ask.CardId is int newId)) yield break;
            var other = c.State.GetCard(newId);
            foreach (var request in c.Game.PutOntoBattlefield(newId, c.ControllerId, false))
            {
                // Where it goes is not a choice here.
                var there = other.Zone == ZoneType.Battlefield || request == null ? null
                    : request.Options.FirstOrDefault(o => host != null ? request.Type == ChoiceType.Card && o.CardId == host.InstanceId : request.Type == ChoiceType.Player && o.Value == player.PlayerId);
                if (there != null) request.Answer = there;
                else yield return request;
            }
            if (other.Zone == ZoneType.Battlefield) c.Game.MoveCards(new[] { aura.InstanceId }, ZoneType.Hand);
        }
    }
}

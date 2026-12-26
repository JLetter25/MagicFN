using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Mutate: a creature spell that becomes a part of a creature (702.140 and 731).
    public sealed partial class GameEngine
    {
        /// <summary>Without a legal target the spell is an ordinary creature spell again.</summary>
        private static void StopMutating(CardInstance card)
        {
            if (card.CopiedFace != null) card.CopiedFace = card.GetFace(0);
            card.CurrentFaceIndex = 0;
        }

        /// <summary>
        /// The creature stays the same object, so nothing enters the battlefield: it keeps its counters, what is attached to it, and
        /// whether it is tapped. It has the name, types and size of the card on top, and the abilities of all of them.
        /// </summary>
        private IEnumerable<ChoiceRequest> Mutate(CardInstance card, StackItem spell)
        {
            var host = State.GetCard(spell.LegalTargets.First(t => t.CardId != null).CardId.Value);
            StopMutating(card);
            var part = card.Face;
            var ask = ChoiceRequest.YesOrNo(spell.ControllerId, $"{part.Name} mutates. Does it go over or under {host.Name}? The creature on top gives the name, types and size. The abilities of both count.",
                card.InstanceId, $"{part.Name} on top", $"{host.Name} on top");
            yield return ask;
            var isOnTop = ask.IsYes;
            var wasFaceDown = host.IsFaceDown;
            WriteLog($"{part.Name} mutates {(isOnTop ? "over" : "under")} {host.Name}.");

            var printed = wasFaceDown ? host.GetFace(host.FaceWhenUp) : host.GetFace(host.CurrentFaceIndex);
            var results = new Dictionary<CardCharacteristics, CardCharacteristics>();
            CardCharacteristics Merge(CardCharacteristics old)
            {
                if (!results.TryGetValue(old ?? printed, out var result)) results[old ?? printed] = result = isOnTop ? Combine(part, old ?? printed) : Combine(old ?? printed, part);
                return result;
            }
            // A copy that ends later leaves the rest of the merged permanent as it is.
            foreach (var copy in State.CopiesForAWhile.Where(o => o.Card == host && !o.IsGone)) (copy.Before, copy.Face) = (Merge(copy.Before), Merge(copy.Face));
            var merged = Merge(host.CopiedFace);
            Relocate(card, ZoneType.Merged, false, 0, card.OwnerId);
            // Only the card on top decides whether the permanent is face down (731.2e).
            if (wasFaceDown && isOnTop) host.CurrentFaceIndex = host.FaceWhenUp;
            host.CopiedFace = merged;
            host.MergeWith(card, isOnTop);
            State.Touch();
            Trigger(new TriggerEvent(TriggerType.Mutates) { Card = host, PlayerId = host.ControllerId });
        }

        private static CardCharacteristics Combine(CardCharacteristics top, CardCharacteristics below)
        {
            var changes = new CopyChanges { MoreText = below.OracleText };
            changes.Abilities.Include(below.Behavior);
            return top.With(changes);
        }

        /// <summary>A card that was exiled, and those that were exiled with it as parts of the same permanent and are still there.</summary>
        private static IEnumerable<CardInstance> WithExiledParts(CardInstance card) => card.Zone != ZoneType.Exile ? new[] { card }
            : new[] { card }.Concat(card.ExiledWith.Where(p => p.Card.Zone == ZoneType.Exile && p.Card.ZoneChangeCount == p.ZoneChanges).Select(p => p.Card));

        private IEnumerable<ChoiceRequest> EnterWithExiledParts(CardInstance card, int controllerId, bool isTapped)
        {
            var entered = new List<CardInstance>();
            foreach (var one in WithExiledParts(card).ToList())
            {
                foreach (var request in EnterBattlefield(one, controllerId, isTapped, 0, entered: entered)) yield return request;
            }
            foreach (var one in entered) AnnounceEntering(one, entered);
        }
    }
}

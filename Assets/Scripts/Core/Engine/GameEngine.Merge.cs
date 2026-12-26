using System;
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
        private static void StopMutating(CardInstance card) => card.CurrentFaceIndex = 0;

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

            var printed = host.GetFace(wasFaceDown ? host.FaceWhenUp : host.CurrentFaceIndex);
            var results = new Dictionary<CardCharacteristics, CardCharacteristics>();
            CardCharacteristics Merge(CardCharacteristics old)
            {
                if (results.TryGetValue(old ?? printed, out var result)) return result;
                // A card that is a copy of something else can turn over as well, but nothing about it changes then (701.27c).
                var parts = (old?.Parts ?? new[] { (Flip((old ?? printed).WithoutParts, host.IsFlipped), old == null && host.IsDoubleFaced) }).ToList();
                parts.Insert(isOnTop ? 0 : parts.Count, (part, card.IsDoubleFaced));
                return results[old ?? printed] = CardCharacteristics.Merge(parts);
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

        private static CardCharacteristics Flip(CardCharacteristics face, bool isFlipped) => isFlipped && face.Faces?.IsFlipCard == true ? face.Faces[1] : face;

        /// <summary>For a merged permanent that is flipped (731.2h) or transformed (731.2i): exchanges the faces of the cards that it is made of.</summary>
        private void ChangeParts(CardInstance card, Func<CardCharacteristics, bool, CardCharacteristics> change)
        {
            CardCharacteristics Change(CardCharacteristics merged) => merged?.Parts == null ? merged : CardCharacteristics.Merge(merged.Parts.Select(p => (change(p.Face, p.IsDoubleFaced), p.IsDoubleFaced)).ToList());
            var now = card.CopiedFace;
            card.CopiedFace = Change(now);
            foreach (var copy in State.CopiesForAWhile.Where(o => o.Card == card && !o.IsGone))
            {
                (copy.Before, copy.Face) = (Change(copy.Before), copy.Face == now ? card.CopiedFace : Change(copy.Face));
            }
        }

        /// <summary>Whether one of the cards of a merged permanent has another face that a permanent can have.</summary>
        private static bool HasPartToTurnOver(CardInstance card, int face) =>
            card.CopiedFace?.Parts?.Any(p => p.IsDoubleFaced && p.Face.Index == face && p.Face.Faces[1 - face].IsPermanent) == true;

        private void TurnPartsOver(CardInstance card) =>
            ChangeParts(card, (face, isDoubleFaced) => isDoubleFaced && face.Faces[1 - face.Index].IsPermanent ? face.Faces[1 - face.Index] : face);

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

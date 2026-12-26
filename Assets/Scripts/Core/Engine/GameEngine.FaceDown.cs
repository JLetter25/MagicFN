using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Face-down spells and permanents (708).
    public sealed partial class GameEngine
    {
        IEnumerable<ChoiceRequest> IGameEffects.PutFaceDown(int cardId, int controllerId, bool isCloaked, bool isTapped)
        {
            var card = State.GetCard(cardId);
            foreach (var request in EnterBattlefield(card, controllerId, isTapped, isCloaked ? SpecialFace.FaceDownWithWard : SpecialFace.FaceDown)) yield return request;
            if (card.Zone == ZoneType.Battlefield && card.IsFaceDown) card.IsManifested = true;
        }

        IEnumerable<ChoiceRequest> IGameEffects.PutFaceDownAs(int cardId, int controllerId, int faceIndex, bool isTapped) => EnterBattlefield(State.GetCard(cardId), controllerId, isTapped, faceIndex);

        IEnumerable<ChoiceRequest> IGameEffects.PutFaceDownTogether(IReadOnlyList<(int CardId, int ControllerId)> cards, bool isCloaked, int? faceIndex)
        {
            var entered = new List<CardInstance>();
            foreach (var (cardId, controllerId) in cards)
            {
                foreach (var request in EnterBattlefield(State.GetCard(cardId), controllerId, false, faceIndex ?? (isCloaked ? SpecialFace.FaceDownWithWard : SpecialFace.FaceDown), entered: entered)) yield return request;
            }
            if (faceIndex == null) foreach (var card in entered.Where(c => c.IsFaceDown)) card.IsManifested = true;
            RememberPutOntoBattlefield(entered);
            foreach (var card in entered) AnnounceEntering(card, entered);
        }

        IEnumerable<ChoiceRequest> IGameEffects.TurnFaceUp(int cardId, int x, bool withCounter)
        {
            var card = State.GetCard(cardId);
            if (card.Zone == ZoneType.Exile && card.IsHidden)
            {
                card.IsHidden = false;
                WriteLog($"{card.Name} is turned face up in exile.");
            }
            if (card.Zone != ZoneType.Battlefield || !card.IsFaceDown || FaceDown.IsHeldDown(State, card)) yield break;
            var player = State.GetPlayer(card.ControllerId);
            var front = card.CopiedFace ?? card.GetFace(card.FaceWhenUp);
            if (!front.IsPermanent)
            {
                // It is shown and stays as it is (701.40g).
                WriteLog($"{player.Name} reveals {front.Name}, which stays face down.");
                yield break;
            }
            if (front.Behavior.EntersAsCopy is CopyRule copy && copy.AlsoWhenTurnedUp && !LosesAbilitiesWhenTurnedUp(card))
            {
                var originals = copy.Cards.FindIn(copy.Zone, new EffectContext(State, card, card.ControllerId)).Where(c => c != card).ToList();
                var ask = ChoiceRequest.ForCards(card.ControllerId, $"{front.Name}: choose what it copies.", originals, "Copy {0}", "Copy nothing");
                if (originals.Count > 0) yield return ask;
                if (ask.Answer != null && ask.CardId is int id)
                {
                    WriteLog($"{front.Name} becomes a copy of {State.GetCard(id).Name} as it is turned face up.");
                    var face = State.GetCard(id).FaceToCopy.With(copy.Changes, front);
                    card.CopyWhileFaceUp = (face, card.CopiedFace);
                    card.CopiedFace = front = face;
                }
            }
            card.CurrentFaceIndex = card.FaceWhenUp;
            card.IsManifested = false;
            card.Timestamp = State.NextId++;
            State.Touch();
            Raise(new CardTransformed(card.InstanceId, card.CurrentFaceIndex, null), $"{player.Name} turns {card.Name} face up.");
            // These counters are put on it while it is turned, so nobody can respond before they are there (708.11).
            var counters = (withCounter ? 1 : 0) + front.Behavior.CountersWhenTurnedUp;
            if (counters > 0) ((IGameEffects)this).AddCounters(cardId, CounterType.PlusOnePlusOne, counters);
            Trigger(new TriggerEvent(TriggerType.TurnedFaceUp) { Card = card, PlayerId = card.ControllerId, Amount = x });
        }

        void IGameEffects.TurnFaceDown(int cardId, int faceIndex)
        {
            var card = State.GetCard(cardId);
            // Double-faced and meld cards cannot be turned face down (712.13), and nothing that has one of them in it (731.2j).
            if (card.Zone != ZoneType.Battlefield || card.IsFaceDown || card.MergedCards.Append(card).Any(c => c.IsDoubleFaced || c.Definition.Layout == "meld")) return;
            var name = card.Name;
            card.FaceWhenUp = card.CurrentFaceIndex;
            card.CurrentFaceIndex = faceIndex;
            // If it has become a copy of something else since then, it stays that.
            if (card.CopyWhileFaceUp != null && card.CopyWhileFaceUp.Value.Copy == card.CopiedFace) card.CopiedFace = card.CopyWhileFaceUp.Value.Before;
            card.CopyWhileFaceUp = null;
            State.Touch();
            WriteLog($"{name} is turned face down.");
        }

        /// <summary>Whether something takes away the abilities that this card would have face up, so that they don't change how it is turned.</summary>
        private bool LosesAbilitiesWhenTurnedUp(CardInstance card)
        {
            var before = card.CurrentFaceIndex;
            card.CurrentFaceIndex = card.FaceWhenUp;
            State.Touch();
            var loses = card.Effective.HasLostAbilities;
            card.CurrentFaceIndex = before;
            State.Touch();
            return loses;
        }

        /// <summary>When such a card goes anywhere but onto the battlefield, everybody sees which one it was (708.9).</summary>
        private void RevealFaceDown(CardInstance card, ZoneType destination)
        {
            if (card.IsFaceDown && destination != ZoneType.Battlefield && !card.IsToken) WriteLog($"The face-down card was {card.GetFace(0).Name}.");
        }

        /// <summary>The same for all spells and permanents of players who leave the game, and for everybody's at the end of it (708.9).</summary>
        private void RevealFaceDownCards(IEnumerable<PlayerState> owners)
        {
            foreach (var player in owners)
            {
                var names = State.Cards.Where(c => c.OwnerId == player.PlayerId && !c.HasLeftGame && c.IsFaceDown && !c.IsToken).SelectMany(c => c.MergedCards.Prepend(c)).Select(c => c.GetFace(0).Name).ToList();
                if (names.Count > 0) WriteLog($"{(names.Count == 1 ? "The face-down card" : "The face-down cards")} of {player.Name} {(names.Count == 1 ? "was" : "were")} {string.Join(", ", names)}.");
            }
        }
    }
}

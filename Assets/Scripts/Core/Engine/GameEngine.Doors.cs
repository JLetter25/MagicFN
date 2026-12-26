using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Things that a permanent or the game can be: prepared, unlocked, monstrous, saddled, and day or night.
    public sealed partial class GameEngine
    {
        // ---------------------------------------------------------------- Prepared creatures (723)

        void IGameEffects.SetPrepared(int cardId, bool isPrepared)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || (card.PreparedCopyId != null) == isPrepared) return;
            if (!isPrepared)
            {
                card.PreparedCopyId = null;
                return;
            }
            if (card.Definition.Layout != "prepare" || card.CopiedFace != null) return;
            var copy = AddCopy(card.Definition, card.ControllerId);
            (copy.CurrentFaceIndex, copy.OnlyFace) = (1, 1);
            card.PreparedCopyId = copy.InstanceId;
            State.PlayPermissions.Add(new PlayPermission { PlayerId = card.ControllerId, CardId = copy.InstanceId, ZoneChanges = copy.ZoneChangeCount, ForLands = false, Duration = Duration.Permanent });
            State.Touch();
            WriteLog($"{card.Name} is prepared: its controller may cast {copy.Name}.");
        }

        private CardInstance AddCopy(CardDefinition definition, int playerId, ZoneType zone = ZoneType.Exile)
        {
            var copy = new CardInstance(State, State.NextId++, definition, playerId, isCommander: false, isToken: true) { Zone = zone };
            State.AddCard(copy);
            State.GetPlayer(playerId).MutableZone(zone).Add(copy);
            State.Touch();
            return copy;
        }

        CardInstance IGameEffects.CopyCard(int cardId, int playerId, ZoneType zone) => AddCopy(State.GetCard(cardId).Definition, playerId, zone);

        CardInstance IGameEffects.CopyCardByName(CardDefinition card, int playerId)
        {
            AddPicture(card);
            return AddCopy(card, playerId, ZoneType.Outside);
        }

        /// <summary>The creature is not prepared any more once the copy has been cast.</summary>
        private void ForgetPreparedCopy(CardInstance copy)
        {
            foreach (var card in State.Battlefield.Where(c => c.PreparedCopyId == copy.InstanceId)) card.PreparedCopyId = null;
        }

        /// <summary>A copy stays in exile only as long as its creature is prepared, and whoever controls the creature may cast it.</summary>
        private void CheckPreparedCopies()
        {
            foreach (var copy in State.Players.SelectMany(p => p.Exile).Where(c => c.OnlyFace != null && !State.StrayTokens.Contains(c)).ToList())
            {
                var creature = State.Battlefield.FirstOrDefault(c => c.PreparedCopyId == copy.InstanceId);
                if (creature == null) State.StrayTokens.Add(copy);
                else foreach (var permission in State.PlayPermissions.Where(p => p.IsFor(copy))) permission.PlayerId = creature.ControllerId;
            }
        }

        // ---------------------------------------------------------------- Rooms (709.5)

        /// <summary>A Room that was not cast enters with both of its doors locked, and a daybound creature turns over at night.</summary>
        private int FindFaceForEntering(CardInstance card, int faceIndex, bool wasCast)
        {
            if (faceIndex >= SpecialFace.First) return faceIndex;
            if (!wasCast && card.Definition.Layout == "split" && card.Definition.CardFaces.Length == 2 && card.GetFace(0).HasType("Room")) return SpecialFace.RoomWithoutDoors;
            return State.IsNight == true && faceIndex == 0 && card.Definition.Layout == "transform" && card.GetFace(0).HasKeyword(Keyword.Daybound) ? 1 : faceIndex;
        }

        void IGameEffects.UnlockDoor(int cardId, int half)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || !card.IsRoom || card.CurrentFaceIndex == half || card.CurrentFaceIndex == SpecialFace.RoomWithBothDoors) return;
            var isFull = card.CurrentFaceIndex != SpecialFace.RoomWithoutDoors;
            card.CurrentFaceIndex = isFull ? SpecialFace.RoomWithBothDoors : half;
            State.Touch();
            WriteLog($"{State.GetPlayer(card.ControllerId).Name} unlocks {card.GetFace(half).Name}.");
            AnnounceDoor(card, half, isFull);
        }

        /// <summary>That half has no name, cost or rules text any more. Nothing triggers for it (709.5g).</summary>
        void IGameEffects.LockDoor(int cardId, int half)
        {
            var card = State.GetCard(cardId);
            var isFull = card.CurrentFaceIndex == SpecialFace.RoomWithBothDoors;
            if (card.Zone != ZoneType.Battlefield || !card.IsRoom || (!isFull && card.CurrentFaceIndex != half)) return;
            WriteLog($"{State.GetPlayer(card.ControllerId).Name} locks {card.GetFace(half).Name}.");
            card.CurrentFaceIndex = isFull ? 1 - half : SpecialFace.RoomWithoutDoors;
            State.Touch();
        }

        private void AnnounceDoor(CardInstance card, int half, bool isFull) =>
            Trigger(new TriggerEvent(TriggerType.UnlocksDoor) { Card = card, PlayerId = card.ControllerId, Door = card.GetFace(half).Name, IsFullyUnlocked = isFull });

        // ---------------------------------------------------------------- Monstrous and saddled

        void IGameEffects.BecomeMonstrous(int cardId, int counters)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.IsMonstrous) return;
            if (counters > 0) ((IGameEffects)this).AddCounters(cardId, CounterType.PlusOnePlusOne, counters);
            (card.IsMonstrous, card.MonstrousX) = (true, counters);
            State.Touch();
            WriteLog($"{card.Name} becomes monstrous.");
            Trigger(new TriggerEvent(TriggerType.BecomesMonstrous) { Card = card, PlayerId = card.ControllerId, Amount = counters });
        }

        void IGameEffects.Saddle(int cardId, IReadOnlyList<(int CardId, int ZoneChanges)> by)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield) return;
            card.SaddledBy.AddRange(by);
            if (card.IsSaddled) return;
            card.IsSaddled = true;
            State.Touch();
            WriteLog($"{card.Name} is saddled.");
            Trigger(new TriggerEvent(TriggerType.BecomesSaddled) { Card = card, PlayerId = card.ControllerId });
        }

        // ---------------------------------------------------------------- Day and night (732)

        void IGameEffects.SetNight(bool isNight)
        {
            if (State.IsNight == isNight) return;
            var isFirst = State.IsNight == null;
            State.IsNight = isNight;
            State.Touch();
            WriteLog(isNight ? "It becomes night." : "It becomes day.");
            foreach (var card in State.Battlefield.Where(c => c.CurrentFaceIndex == (isNight ? 0 : 1) && c.HasKeyword(isNight ? Keyword.Daybound : Keyword.Nightbound)).ToList()) TurnOver(card);
            if (!isFirst) Trigger(new TriggerEvent(TriggerType.DayChanges) { PlayerId = State.ActivePlayerId });
        }

        /// <summary>
        /// In every untap step: it becomes night when the player of the turn before cast no spells, and day when they cast two or
        /// more (502.2). Permanents with daybound or nightbound bring day and night into the game.
        /// </summary>
        private void CheckDayAndNight()
        {
            if (State.IsNight == null || State.LastActivePlayerId < 0) return;
            var cast = State.SpellsLastTurn.TryGetValue(State.LastActivePlayerId, out var count) ? count : 0;
            if (State.IsNight == false && cast == 0) ((IGameEffects)this).SetNight(true);
            else if (State.IsNight == true && cast >= 2) ((IGameEffects)this).SetNight(false);
        }

        /// <summary>For a permanent with daybound or nightbound that has just entered: the first one starts the day, or the night.</summary>
        private void StartDayOrNight(CardInstance card)
        {
            if (State.IsNight != null) return;
            if (card.HasKeyword(Keyword.Daybound)) ((IGameEffects)this).SetNight(false);
            else if (card.HasKeyword(Keyword.Nightbound)) ((IGameEffects)this).SetNight(true);
        }
    }
}

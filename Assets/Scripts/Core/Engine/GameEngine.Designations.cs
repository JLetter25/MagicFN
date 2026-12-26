using System;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // What players are and have besides cards and life: the monarch, the city's blessing, energy, the Ring and speed.
    public sealed partial class GameEngine
    {
        private const int PermanentsForBlessing = 10;
        private const int MaximumRingAbilities = 4;

        /// <summary>
        /// Shows a designation as a card in the player's command zone. Like an emblem, it can have abilities and nothing
        /// can touch it.
        /// </summary>
        private CardInstance AddDesignation(PlayerState player, string name)
        {
            var card = CreateCard(player.PlayerId, Designations.Create(name), ZoneType.Command);
            card.IsEmblem = true;
            State.Touch();
            return card;
        }

        private static CardInstance FindDesignation(PlayerState player, string name) =>
            player.CommandZone.FirstOrDefault(c => c.IsEmblem && c.Definition.Layout == Designations.Layout && c.Name == name);

        /// <summary>Checks what a player gets for the permanents they control, at any time and without the stack.</summary>
        private void UpdateDesignations()
        {
            foreach (var player in State.LivingPlayers.ToList())
            {
                CheckBlessingAndStory(player);
                if (player.Speed == 0 && player.Battlefield.Any(c => c.HasKeyword(Keyword.StartYourEngines)))
                {
                    AddDesignation(player, Designations.Speed);
                    ((IGameEffects)this).IncreaseSpeed(player.PlayerId);
                }
            }
        }

        /// <summary>
        /// Ascend and storied work at once, also in the middle of an effect that asks about them next (702.131b, 702.195a), and before the game
        /// looks at what triggers (702.131d, 702.195c).
        /// </summary>
        private void CheckBlessingAndStory(PlayerState player)
        {
            if (!player.HasCitysBlessing && player.Battlefield.Count >= PermanentsForBlessing && player.Battlefield.Any(c => c.HasKeyword(Keyword.Ascend))) CheckCitysBlessing(player);
            if (player.HasEnduringStory || !player.Battlefield.Any(c => c.HasKeyword("Storied")) || player.Battlefield.Count(c => c.Effective.HasType("Artifact") || c.Effective.HasType("Legendary") || c.Effective.HasType("Saga")) < 3) return;
            player.HasEnduringStory = true;
            AddDesignation(player, Designations.EnduringStory);
            WriteLog($"{player.Name} has an enduring story for the rest of the game.");
        }

        private void CheckCitysBlessing(PlayerState player)
        {
            if (player.HasCitysBlessing || player.Battlefield.Count < PermanentsForBlessing) return;
            player.HasCitysBlessing = true;
            AddDesignation(player, Designations.CitysBlessing);
            WriteLog($"{player.Name} gets the city's blessing.");
        }

        void IGameEffects.IncreaseSpeed(int playerId)
        {
            var player = State.GetPlayer(playerId);
            if (player.Speed >= Designations.MaximumSpeed) return;
            player.Speed++;
            State.Touch();
            WriteLog($"{player.Name}'s speed is {player.Speed}{(player.Speed == Designations.MaximumSpeed ? " (max speed)" : "")}.");
        }

        // ---------------------------------------------------------------- The monarch

        void IGameEffects.BecomeMonarch(int playerId)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost || State.MonarchId == playerId) return;
            if (State.MonarchId is int before && FindDesignation(State.GetPlayer(before), Designations.Monarch) is CardInstance old) RemoveCopy(old);
            State.MonarchId = playerId;
            AddDesignation(player, Designations.Monarch);
            WriteLog($"{player.Name} is the monarch now.");
            Trigger(new TriggerEvent(TriggerType.BecomesMonarch) { PlayerId = playerId });
        }

        /// <summary>When the monarch leaves the game, it is the active player, or else the next one.</summary>
        private void PassOnMonarchy()
        {
            if (!(State.MonarchId is int id) || !State.GetPlayer(id).HasLost) return;
            State.MonarchId = null;
            var next = State.TurnOrderFrom(State.ActivePlayerId).FirstOrDefault(p => !p.HasLost);
            if (next != null) ((IGameEffects)this).BecomeMonarch(next.PlayerId);
        }

        // ---------------------------------------------------------------- The Ring

        void IGameEffects.ImproveRing(int playerId)
        {
            var player = State.GetPlayer(playerId);
            player.TimesTempted++;
            var ring = FindDesignation(player, Designations.Ring) ?? AddDesignation(player, Designations.Ring);
            ring.ClassLevel = Math.Min(MaximumRingAbilities, player.TimesTempted);
            State.Touch();
            WriteLog($"The Ring tempts {player.Name}.");
        }

        void IGameEffects.ChooseRingBearer(int playerId, int? cardId)
        {
            var player = State.GetPlayer(playerId);
            var card = cardId is int id ? State.GetCard(id) : null;
            if (card != null)
            {
                player.RingBearerChoice = (card.InstanceId, card.ZoneChangeCount);
                WriteLog($"{card.Name} carries the Ring for {player.Name}.");
                State.Touch();
            }
            Trigger(new TriggerEvent(TriggerType.TemptedByRing) { Card = player.RingBearer, PlayerId = playerId });
        }

        // ---------------------------------------------------------------- Counters and mana

        void IGameEffects.AddPlayerCounters(int playerId, string type, int amount)
        {
            var player = State.GetPlayer(playerId);
            if (amount > 0) amount = ChangePlayerCounters(player, amount, type);
            if (amount > 0 && type == CounterType.Energy) amount = ReplaceAmount(ReplacementType.GetEnergy, playerId, null, amount);
            if (amount == 0 || player.HasLost) return;
            player.ChangeCounters(type, amount);
            if (type == CounterType.Rad && FindDesignation(player, Designations.Radiation) == null) AddDesignation(player, Designations.Radiation);
            State.Touch();
            WriteLog($"{player.Name} has {player.GetCounters(type)} {type}.");
            if (amount > 0) Trigger(new TriggerEvent(TriggerType.GetsCounters) { PlayerId = playerId, Amount = amount, CounterType = type, DoneBy = ActingPlayerId });
        }

        void IGameEffects.LoseRadCounters(int playerId, int amount)
        {
            var player = State.GetPlayer(playerId);
            player.ChangeCounters(CounterType.Rad, -Math.Min(amount, player.GetCounters(CounterType.Rad)));
            State.Touch();
            WriteLog($"{player.Name} has {player.GetCounters(CounterType.Rad)} rad.");
        }

        void IGameEffects.AddCombatMana(int playerId, ManaType type, int count)
        {
            for (var i = 0; i < count; i++) State.GetPlayer(playerId).ManaPool.Add(new ManaUnit(type, isForCombat: true));
        }

        /// <summary>For decayed: "When it attacks, sacrifice it at end of combat."</summary>
        private void SacrificeAfterCombat(CardInstance card)
        {
            var count = card.ZoneChangeCount;
            var ability = new TriggeredAbility(Keyword.Decayed, new TriggerCondition(TriggerType.EndOfCombat), new Mode(Keyword.Decayed, new Act(c =>
            {
                if (card.ZoneChangeCount == count) c.Game.Sacrifice(new[] { card.InstanceId });
            })));
            State.DelayedTriggers.Add(new DelayedTrigger { Ability = ability, Source = card, SourceSnapshot = new CardSnapshot(card), ControllerId = card.ControllerId });
        }
    }
}

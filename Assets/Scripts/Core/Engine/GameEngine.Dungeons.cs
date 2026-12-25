using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Dungeons and the initiative: rules 309, 701.49 and 727.
    public sealed partial class GameEngine
    {
        void IGameEffects.EnterRoom(int playerId, string dungeon, int number)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost) return;
            var card = Dungeons.Find(player) ?? AddDesignation(player, dungeon);
            card.ClassLevel = number;
            State.Touch();
            WriteLog($"{player.Name} enters {Dungeons.GetRooms(dungeon)[number - 1].Name} ({dungeon}).");
            Trigger(new TriggerEvent(TriggerType.EntersRoom) { Card = card, PlayerId = playerId, Amount = number });
        }

        void IGameEffects.CompleteDungeon(int playerId)
        {
            var player = State.GetPlayer(playerId);
            if (!(Dungeons.Find(player) is CardInstance dungeon)) return;
            RemoveCopy(dungeon);
            player.CompletedDungeons.Add(dungeon.Definition.Name);
            State.Touch();
            WriteLog($"{player.Name} completes {dungeon.Definition.Name}.");
            Trigger(new TriggerEvent(TriggerType.CompletesDungeon) { PlayerId = playerId });
        }

        /// <summary>A dungeon leaves once its last room has done what it does (704.5t).</summary>
        private bool CompleteDungeons()
        {
            var done = State.LivingPlayers.Where(p => Dungeons.FindRoom(p)?.Next.Count == 0 && !HasOpenTrigger(Dungeons.Find(p), TriggerType.EntersRoom)).ToList();
            foreach (var player in done) ((IGameEffects)this).CompleteDungeon(player.PlayerId);
            return done.Count > 0;
        }

        void IGameEffects.TakeInitiative(int playerId)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost) return;
            if (State.InitiativeId != playerId)
            {
                if (State.InitiativeId is int before && FindDesignation(State.GetPlayer(before), Designations.Initiative) is CardInstance old) RemoveCopy(old);
                State.InitiativeId = playerId;
                AddDesignation(player, Designations.Initiative);
            }
            WriteLog($"{player.Name} takes the initiative.");
            Trigger(new TriggerEvent(TriggerType.TakesInitiative) { PlayerId = playerId });
        }

        /// <summary>When the player who has it leaves the game, the active player takes it, or else the next one.</summary>
        private void PassOnInitiative()
        {
            if (!(State.InitiativeId is int id) || !State.GetPlayer(id).HasLost) return;
            State.InitiativeId = null;
            var next = State.TurnOrderFrom(State.ActivePlayerId).FirstOrDefault(p => !p.HasLost);
            if (next != null) ((IGameEffects)this).TakeInitiative(next.PlayerId);
        }
    }
}

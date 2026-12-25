using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Companions (702.139).
    public sealed partial class GameEngine
    {
        /// <summary>Shows the companion next to the commander, where it waits for its player to pay for it. One that does not fit the deck stays out.</summary>
        private void AddCompanion(int playerId, CardDefinition companion, PlayerSeat seat)
        {
            var name = State.GetPlayer(playerId).Name;
            if (Companions.FindProblem(companion, seat.Commanders, seat.Library) is string problem)
            {
                WriteLog($"{name} plays without a companion. {problem}");
                return;
            }
            CreateCard(playerId, companion, ZoneType.Command).IsCompanion = true;
            WriteLog($"{name} has {companion.Name} as their companion.");
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Sectors, for a permanent with space sculptor (702.158).
    public sealed partial class GameEngine
    {
        internal static readonly string[] Sectors = { "alpha", "beta", "gamma" };

        /// <summary>
        /// Asks for the sector of the next creature that has none (704.5u). Whoever has a permanent with space sculptor comes last. When nobody has one any more, and
        /// no ability of one is waiting, all sectors are forgotten (702.158b).
        /// </summary>
        /// <returns>Whether somebody was asked.</returns>
        private bool AskAboutSectors()
        {
            var sculptors = State.Battlefield.Where(c => c.HasKeyword(Keyword.SpaceSculptor)).Select(c => c.ControllerId).ToList();
            if (sculptors.Count == 0)
            {
                if (State.Stack.Any(i => i.SourceSnapshot?.Looks.Keywords.Contains(Keyword.SpaceSculptor) == true)) return false;
                foreach (var card in State.Battlefield) card.Sector = null;
                return false;
            }
            var creatures = State.Battlefield.Where(c => c.IsCreature && c.Sector == null).ToList();
            var player = State.TurnOrderFrom(State.ActivePlayerId).Where(p => creatures.Any(c => c.ControllerId == p.PlayerId)).OrderBy(p => sculptors.Contains(p.PlayerId)).FirstOrDefault();
            if (player == null) return false;
            var next = creatures.First(c => c.ControllerId == player.PlayerId);
            Ask(ChoiceType.Sector, player, $"Which sector does {next.Name} go to?", Sectors.Select((s, i) => new ChoiceOption(DescribeSector(State, s), value: i)), next.InstanceId);
            return true;
        }

        /// <summary>With the number of creatures in it, because nobody wants to count them.</summary>
        internal static string DescribeSector(GameState state, string sector)
        {
            var count = state.Battlefield.Count(c => c.IsCreature && c.Sector == sector);
            return $"{Wording.Capitalize(sector)} sector ({count} creature{(count == 1 ? "" : "s")})";
        }
    }
}

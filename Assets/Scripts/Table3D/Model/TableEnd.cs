using System;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>How a game has ended for you. It ends for you when you are out, also while others play on.</summary>
    public sealed class TableEnd
    {
        private readonly SeatView _winner;
        private readonly bool _isDraw;

        /// <param name="view">The table at that moment.</param>
        /// <param name="nameOf">What to call a player.</param>
        /// <param name="othersPlayOn">Whether the game goes on without you, as it does online.</param>
        public TableEnd(TableView view, Func<int, string> nameOf, bool othersPlayOn)
        {
            var left = view.Seats.Where(s => !s.HasLost).ToList();
            _winner = left.Count == 1 ? left[0] : null;
            IsWon = _winner?.PlayerId == TableGame.You;
            IsLost = !IsWon && left.Count > 0 && left.All(s => s.PlayerId != TableGame.You);
            _isDraw = !IsWon && !IsLost;
            Title = IsWon ? "Victory" : IsLost ? "Defeat" : "Draw";
            Text = IsWon ? $"You win with {_winner.Life} life left."
                : _winner != null ? $"{nameOf(_winner.PlayerId)} wins with {_winner.Life} life left."
                : _isDraw ? "Nobody wins this game."
                : othersPlayOn ? "You are out of the game. The others play on." : $"You are out of the game, with {left.Count} players left.";
        }

        public bool IsWon { get; }
        public bool IsLost { get; }
        public string Title { get; }
        public string Text { get; }

        /// <summary>How the game went for a player, in one or two words.</summary>
        public string Describe(SeatView seat) => IsWinner(seat) ? "Winner" : seat.HasLost ? "Out" : _isDraw ? "Draw" : "Still in";

        public bool IsWinner(SeatView seat) => _winner != null && seat.PlayerId == _winner.PlayerId;
    }
}

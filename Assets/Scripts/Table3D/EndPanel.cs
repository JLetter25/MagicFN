using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>The end of a game: who has won, how everybody stands, and what you can do now.</summary>
    internal sealed class EndPanel : VisualElement
    {
        private const string StyleSheetResource = "EndPanel";

        private readonly CardArt _art;
        private readonly Label _title;
        private readonly Label _text;
        private readonly VisualElement _players;
        private readonly Button _playAgain;
        private readonly Button _menu;

        /// <param name="art">For the pictures of the players.</param>
        /// <param name="onPlayAgain">Starts another game with the same decks.</param>
        /// <param name="onMenu">Goes back to the menu.</param>
        public EndPanel(CardArt art, Action onPlayAgain, Action onMenu)
        {
            _art = art;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("end");
            name = "end";

            var window = this.Add(new VisualElement(), "end-window");
            _title = window.Add(new Label { name = "end-title" }, "end-title");
            _text = window.Add(new Label { name = "end-text" }, "end-text");
            _players = window.Add(new VisualElement(), "end-players");
            var buttons = window.Add(new VisualElement(), "end-buttons");
            buttons.Add(new Button(Close) { text = "Look at the Table", name = "end-look" }, "plain-button");
            _menu = buttons.Add(new Button(onMenu) { name = "end-menu" }, "plain-button");
            _playAgain = buttons.Add(new Button(() =>
            {
                Close();
                onPlayAgain();
            }) { text = "Play Again", name = "end-again" }, "primary-button");
            style.display = DisplayStyle.None;
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
            RemoveFromClassList("end--shown");
        }

        /// <param name="view">The table as it is now.</param>
        /// <param name="commanders">By player.</param>
        /// <param name="nameOf">What to call a player.</param>
        /// <param name="canPlayAgain">False when that is not up to you alone.</param>
        public void Open(TableView view, IReadOnlyDictionary<int, CardDefinition> commanders, Func<int, string> nameOf, bool canPlayAgain)
        {
            var left = view.Seats.Where(s => !s.HasLost).ToList();
            var winner = left.Count == 1 ? left[0] : null;
            var isYours = winner?.PlayerId == TableGame.You;
            _title.text = winner == null ? "Draw" : isYours ? "Victory" : "Defeat";
            _title.EnableInClassList("end-title--won", isYours);
            _title.EnableInClassList("end-title--lost", winner != null && !isYours);
            _text.text = winner == null ? "Nobody wins this game." : isYours ? $"You win with {winner.Life} life left." : $"{nameOf(winner.PlayerId)} wins with {winner.Life} life left.";
            _playAgain.style.display = canPlayAgain ? DisplayStyle.Flex : DisplayStyle.None;
            _menu.text = canPlayAgain ? "Main Menu" : "Back to the Lobby";

            foreach (var picture in _players.Query<Label>(className: "player-picture").ToList()) _art.Forget(picture);
            _players.Clear();
            foreach (var seat in view.Seats.OrderBy(s => s.HasLost))
            {
                var player = _players.Add(new VisualElement(), "end-player");
                player.EnableInClassList("end-player--winner", seat == winner);
                var picture = player.Add(new Label(GameSetup.GetInitials(nameOf(seat.PlayerId))), "player-picture");
                picture.AddToClassList("player-color-" + seat.PlayerId);
                _art.Show(picture, commanders.TryGetValue(seat.PlayerId, out var commander) ? commander : null);
                player.Add(new Label(nameOf(seat.PlayerId)), "end-name");
                player.Add(new Label(seat == winner ? "Winner" : seat.HasLost ? "Out" : "Draw"), "end-result");
                player.Add(new Label($"{seat.Life} life"), "note");
            }
            style.display = DisplayStyle.Flex;
            // Added after the first layout, so that it fades in.
            schedule.Execute(() => AddToClassList("end--shown")).StartingIn(20);
        }
    }
}

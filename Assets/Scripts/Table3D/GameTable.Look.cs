using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // What makes the table livelier and does not change what it says: the art of the commanders, hits that can be felt, and
    // the end of the game.
    public sealed partial class GameTable
    {
        /// <summary>How long a player's label shows a hit, in milliseconds.</summary>
        private const long HitTime = 180;

        /// <summary>Every player's commander, which stands for them as a picture.</summary>
        private readonly Dictionary<int, CardDefinition> _commanders = new Dictionary<int, CardDefinition>();
        private CardArt _art;
        private VisualElement _hurt;
        private EndPanel _endPanel;

        /// <summary>The game whose end has been shown already, so that it can be closed to look at the table.</summary>
        private Table _endedGame;

        /// <summary>That end was for everybody, and not only for you.</summary>
        private bool _isEndFinal;

        /// <summary>Remembers them from the beginning of the game, when they are all in the command zone.</summary>
        private void FindCommanders(TableView view)
        {
            foreach (var seat in view.Seats)
            {
                if (_commanders.ContainsKey(seat.PlayerId)) continue;
                var cards = seat.CommandZone.Where(c => c.IsCommander && c.Definition != null).ToList();
                if (cards.Count == 0) continue;
                _commanders[seat.PlayerId] = cards[0].Definition;
                _commanderCards[seat.PlayerId] = cards;
            }
            // A guest does not get the color identity.
            if (_commanders.TryGetValue(TableGame.You, out var yours)) _playMat.SetColors(yours.ColorIdentity.Count > 0 ? yours.ColorIdentity : TableStyles.FindColors(_commanderCards[TableGame.You]));
        }

        private void BuildHurt() => _hurt = _tableArea.Add(new VisualElement { name = "hurt", pickingMode = PickingMode.Ignore }, "hurt");

        /// <summary>The label of a player who loses life flares up, and when it is you, so does the edge of the table.</summary>
        private void ShowHit(SeatLabel label)
        {
            Flare(label.Root, "seat--hit");
            if (label.PlayerId != TableGame.You) return;
            _hurt.BringToFront(); // The labels of cards are added later.
            Flare(_hurt, "hurt--on");
        }

        private static void Flare(VisualElement element, string className)
        {
            element.AddToClassList(className);
            element.schedule.Execute(() => element.RemoveFromClassList(className)).StartingIn(HitTime);
        }

        // ---------------------------------------------------------------- Players who are out while others play on

        private readonly List<(VisualElement Root, int PlayerId)> _veils = new List<(VisualElement, int)>();

        /// <summary>
        /// Puts gray glass over everything that belonged to them. Their cards still lie there, and pointing at one shows it as usual. Whoever looks
        /// at one player closely wants to see the cards, so there is none then.
        /// </summary>
        private void ShowVeils(TableView view)
        {
            var gone = view.Seats.Count(s => !s.HasLost) < 2 || _view.Seat != null ? new List<int>() : view.Seats.Where(s => s.HasLost).Select(s => s.PlayerId).ToList();
            for (var i = _veils.Count - 1; i >= 0; i--)
            {
                if (gone.Contains(_veils[i].PlayerId)) continue;
                _veils[i].Root.RemoveFromHierarchy();
                _veils.RemoveAt(i);
            }
            foreach (var id in gone.Where(id => _veils.All(v => v.PlayerId != id)))
            {
                var veil = new VisualElement { name = "veil", pickingMode = PickingMode.Ignore };
                veil.AddToClassList("veil");
                veil.Add(new Label("Out of the game") { pickingMode = PickingMode.Ignore }, "veil-text");
                _tableArea.Add(veil);
                _veils.Add((veil, id));
            }
            // Above the cards, whose labels may be added later, and below everything else.
            foreach (var (veil, _) in _veils) veil.PlaceInFront(_cardLabels[_cardLabels.Count - 1].Root);
        }

        private void PlaceVeils()
        {
            foreach (var (veil, id) in _veils)
            {
                var areas = _layout.Areas.Where(a => a.PlayerId == id && a.Area != MatArea.Hand).ToList();
                veil.style.display = areas.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                if (areas.Count == 0) continue;
                var topLeft = ToTableArea(areas.Min(a => a.Left), areas.Max(a => a.Top));
                SetBounds(veil, new Rect(topLeft, ToTableArea(areas.Max(a => a.Right), areas.Min(a => a.Bottom)) - topLeft));
            }
        }

        // ---------------------------------------------------------------- The end

        private void AddEndPanel(VisualElement root)
        {
            _endedGame = null;
            _endPanel = new EndPanel(_art, () => _match.PlayAgain(), OpenMenu);
            root.Add(_endPanel);
        }

        /// <summary>
        /// Tells once how it ended for you, after the last hit has been seen. When friends played on without you, it tells
        /// once more who has won in the end.
        /// </summary>
        private void ShowEnd(TableView view)
        {
            if (!_game.IsOver || _motion.IsBusy) return;
            var isFinal = view.Seats.Count(s => !s.HasLost) <= 1;
            if (_endedGame == _game && (_isEndFinal || !isFinal)) return;
            _endedGame = _game;
            _isEndFinal = isFinal;
            _endPanel.Open(view, _game.GetStats(), _commanders, NameOf, canPlayAgain: !IsOnlineGame);
        }
    }
}

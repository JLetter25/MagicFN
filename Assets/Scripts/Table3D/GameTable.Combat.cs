using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Choosing who attacks and blocks whom, and the arrows that show it.
    public sealed partial class GameTable
    {
        private static readonly Color AttackColor = new Color(1, 0.38f, 0.30f);
        private static readonly Color BlockColor = new Color(0.36f, 0.72f, 1);
        private static readonly Color TargetColor = new Color(1, 0.80f, 0.36f);

        /// <summary>How solid the arrows are that you can still change.</summary>
        private const float PlannedStrength = 0.8f;

        private ArrowLayer _arrowLayer;
        private IReadOnlyList<TableArrow> _arrows = new List<TableArrow>();
        private Vector2? _mouse;

        private void BuildCombat()
        {
            _arrows = new List<TableArrow>();
            _mouse = null;
            _arrowLayer = new ArrowLayer { name = "arrows" };
            _arrowLayer.AddToClassList("area-names"); // It covers the whole table as well.
            _tableArea.Add(_arrowLayer);
            _tableArea.RegisterCallback<PointerMoveEvent>(e => FollowMouse(_tableArea.WorldToLocal(e.position)));
            _tableArea.RegisterCallback<PointerLeaveEvent>(_ => FollowMouse(null));
            // The space between the cards of an opponent also stands for the player.
            _tableArea.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target != _tableArea || _game?.Picks == null || _layout == null || _view.Mode == TableCameraMode.Free) return;
                var place = ToTable(_tableArea.WorldToLocal(e.position));
                foreach (var area in _layout.Areas.Where(a => a.Area == MatArea.Seat && place.x > a.Left && place.x < a.Right && place.y > a.Bottom && place.y < a.Top))
                {
                    if (!(_game.FindCombatTarget(area.PlayerId) is GameTarget target)) continue;
                    ChooseCombatTarget(target);
                    return;
                }
            });
        }

        /// <summary>The arrow of a creature that does not know its target yet ends at the mouse.</summary>
        private void FollowMouse(Vector2? place)
        {
            _mouse = place;
            if (_arrows.Any(IsOpen)) PlaceArrows();
        }

        private static bool IsOpen(TableArrow arrow) => arrow.ToCardId == null && arrow.ToPlayerId == null;

        /// <summary>Selecting a card can be about the fight.</summary>
        /// <returns>False when it is not.</returns>
        private bool SelectForCombat(TableCard card)
        {
            if (_game.CanPick(card))
            {
                _selected = null;
                SetStatus("");
                _game.Pick(card);
                Refresh();
                return true;
            }
            if (_game.FindCombatTarget(card) is GameTarget target)
            {
                ChooseCombatTarget(target);
                return true;
            }
            if (!(_game.ExplainWhyNot(card) is string reason)) return false;
            SetStatus(reason);
            return true;
        }

        private void ChooseCombatTarget(GameTarget target)
        {
            var isDone = _game.Picks.Choose(target);
            SetStatus(isDone ? "" : _game.Picks.IsAttack ? "That creature cannot attack there. Choose somebody else." : "That creature cannot block this attacker. Choose another one.");
            _selected = null;
            Refresh();
        }

        private IEnumerable<Choice> FindCombatChoices() => _game.GetCombatOptions().Select(option => new Choice
        {
            Text = option.Text, IsOn = option.IsAim, Click = () => ChooseCombatTarget(option.Target),
            Card = option.Target.CardId is int id ? _layout.Cards.Select(p => p.Card).FirstOrDefault(c => c.CardIds.Contains(id)) : null
        });

        private void ShowArrows()
        {
            _arrows = _game.GetArrows();
            PlaceArrows();
        }

        private void PlaceArrows()
        {
            var shown = new List<ArrowLayer.Arrow>();
            foreach (var arrow in _arrows)
            {
                if (!(FindBounds(arrow.FromCardId) is Rect from)) continue;
                var to = IsOpen(arrow) ? _mouse is Vector2 mouse ? new Rect(mouse, Vector2.zero) : (Rect?)null
                    : arrow.ToCardId is int card ? FindBounds(card) : FindSeatBounds(arrow.ToPlayerId.Value);
                if (to == null || float.IsNaN(from.x) || float.IsNaN(to.Value.x) || from == to) continue;
                var color = arrow.Kind == TableArrowKind.Attack ? AttackColor : arrow.Kind == TableArrowKind.Block ? BlockColor : TargetColor;
                if (arrow.IsPlanned) color.a = PlannedStrength;
                shown.Add(new ArrowLayer.Arrow(FindEdge(from, to.Value.center), FindEdge(to.Value, from.center), color));
            }
            _arrowLayer.Show(shown);
        }

        /// <summary>Where the line from the middle of the area to that place leaves the area.</summary>
        private static Vector2 FindEdge(Rect area, Vector2 place)
        {
            var way = place - area.center;
            var part = Mathf.Min(way.x == 0 ? 1 : area.width / 2 / Mathf.Abs(way.x), way.y == 0 ? 1 : area.height / 2 / Mathf.Abs(way.y));
            return area.center + way * Mathf.Min(1, part);
        }

        /// <summary>Where the card is on the screen. If the current view leaves it out, its player stands for it.</summary>
        private Rect? FindBounds(int cardId)
        {
            foreach (var place in _layout.Cards)
            {
                if (place.Card.CardIds.Contains(cardId)) return GetBounds(place);
            }
            foreach (var seat in _shownView.Seats)
            {
                if (seat.FrontRow.Concat(seat.BackRow).Any(c => c.CardIds.Contains(cardId))) return FindSeatBounds(seat.PlayerId);
            }
            return null;
        }

        private Rect? FindSeatBounds(int playerId)
        {
            for (var i = 0; i < _layout.Seats.Count; i++)
            {
                if (_layout.Seats[i].PlayerId == playerId) return GetBounds(_layout.Seats[i], isLarge: i == 0);
            }
            return null;
        }
    }
}

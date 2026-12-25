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
            var isAttackingYou = _game.Picks?.IsAttack == false && card.IsFaceUp &&
                                 _arrows.Any(a => a.Kind == TableArrowKind.Attack && a.FromCardId == card.CardIds[0] && a.ToPlayerId == TableGame.You);
            if (!((isAttackingYou ? $"None of your creatures can block {card.Name}." : _game.ExplainWhyNot(card)) is string reason)) return false;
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
                if (!(FindBounds(arrow.FromCardId) is Rect from) || float.IsNaN(from.x)) continue;
                if (!(FindArrowEnd(arrow, from) is Vector2 end) || float.IsNaN(end.x)) continue;
                var color = arrow.Kind == TableArrowKind.Attack ? AttackColor : arrow.Kind == TableArrowKind.Block ? BlockColor : TargetColor;
                if (arrow.IsPlanned) color.a = PlannedStrength;
                shown.Add(new ArrowLayer.Arrow(FindArrowStart(from, end), end, color));
            }
            _arrowLayer.Show(shown);
        }

        /// <summary>On the edge of the card, so that the arrow does not cover the card itself.</summary>
        private static Vector2 FindArrowStart(Rect from, Vector2 end)
        {
            if (from.Contains(end)) return from.center;
            // Near the middle of the edge, so that it is clear which card an arrow belongs to.
            var way = end - from.center;
            var x = from.center.x + Mathf.Clamp(way.x, -from.width, from.width) * 0.2f;
            return new Vector2(x, end.y < from.yMin ? from.yMin : end.y > from.yMax ? from.yMax : from.center.y);
        }

        private Vector2? FindArrowEnd(TableArrow arrow, Rect from)
        {
            if (IsOpen(arrow)) return _mouse;
            if (arrow.ToCardId is int card)
            {
                // Well inside the card, because in a full row its edge is also that of the next one.
                return FindBounds(card) is Rect to && to != from ? to.center + (from.center - to.center).normalized * Mathf.Min(to.width, to.height) * 0.25f : (Vector2?)null;
            }
            // Several arrows to the same player end next to each other, so that they can be told apart.
            var player = arrow.ToPlayerId.Value;
            if (!(FindSeatBounds(player) is Rect label) || label == from) return null;
            var isLarge = _layout.Seats[0].PlayerId == player;
            // A player with the largest part of the table is attacked along the whole row of creatures.
            var area = isLarge && (from.center.x < label.xMin || from.center.x > label.xMax) ? FindCreatureRow(player) ?? label : label;
            var inset = Mathf.Min(area.width / 2, 24);
            var x = Mathf.Clamp(from.center.x, area.xMin + inset, area.xMax - inset);
            return new Vector2(x, from.center.y < area.center.y ? area.yMin : area.yMax);
        }

        private Rect? FindCreatureRow(int player)
        {
            foreach (var area in _layout.Areas)
            {
                if (area.PlayerId != player || area.Area != MatArea.Creatures) continue;
                var topLeft = ToTableArea(area.Left, area.Top);
                return new Rect(topLeft, ToTableArea(area.Right, area.Bottom) - topLeft);
            }
            return null;
        }

        /// <summary>Where the card is on the screen. If the current view leaves it out, its player stands for it.</summary>
        private Rect? FindBounds(int cardId)
        {
            for (var i = 0; i < _layout.Cards.Count; i++)
            {
                if (_layout.Cards[i].Card.CardIds.Contains(cardId)) return GetBounds(_layout.Cards[i], _motion.Cards[i].Now);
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

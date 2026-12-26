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

        /// <summary>An attack that is blocked steps back behind the shield.</summary>
        private const float BlockedStrength = 0.5f;

        /// <summary>Between the points of arrows with the same target, in the measure of the table.</summary>
        private const float ArrowGap = 0.42f;
        private const float ShieldGap = 0.5f;

        private ArrowObjects _arrowObjects;
        private IReadOnlyList<TableArrow> _arrows = new List<TableArrow>();
        private Vector2? _mouse;

        private void BuildCombat()
        {
            _arrows = new List<TableArrow>();
            _mouse = null;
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
                                 _arrows.Any(a => a.Kind == TableArrowKind.Attack && a.FromCardId == card.CardIds[0] && a.ToPlayerId == _game.NearSeat);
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
            var shown = new List<ArrowObjects.Arrow>();
            var ends = new List<(TableArrow Arrow, Rect From, ArrowEnd End)>();
            foreach (var arrow in _arrows)
            {
                if (!(FindBounds(arrow.FromCardId) is Rect from) || float.IsNaN(from.x)) continue;
                if (!(FindArrowEnd(arrow, from) is ArrowEnd end) || float.IsNaN(end.Place.x)) continue;
                ends.Add((arrow, from, end));
            }
            foreach (var (arrow, from, end) in ends)
            {
                // Several with the same target end next to each other, in the order of their cards, so that they can be told apart and do not cross.
                var same = ends.Where(e => e.Arrow.Kind == arrow.Kind && !IsOpen(arrow) && e.Arrow.ToCardId == arrow.ToCardId && e.Arrow.ToPlayerId == arrow.ToPlayerId && e.End.Place.y == end.Place.y)
                    .OrderBy(e => e.From.center.x).Select(e => e.Arrow).ToList();
                var step = same.Count < 2 ? 0 : Mathf.Min((arrow.Kind == TableArrowKind.Block ? ShieldGap : ArrowGap) * _pixelsPerUnit * _view.Zoom, (end.Right - end.Left) / (same.Count - 1));
                var half = step * (same.Count - 1) / 2;
                var middle = same.Count < 2 ? end.Place.x : ends.Where(e => same.Contains(e.Arrow)).Average(e => e.End.Place.x);
                var x = same.Count < 2 ? end.Place.x : Mathf.Clamp(middle, end.Left + half, Mathf.Max(end.Left + half, end.Right - half)) - half + step * same.IndexOf(arrow);

                var color = arrow.Kind == TableArrowKind.Attack ? AttackColor : arrow.Kind == TableArrowKind.Block ? BlockColor : TargetColor;
                if (arrow.IsPlanned) color.a = PlannedStrength;
                if (arrow.Kind == TableArrowKind.Attack && _arrows.Any(a => a.Kind == TableArrowKind.Block && a.ToCardId == arrow.FromCardId)) color.a *= BlockedStrength;
                var (start, outwards) = FindArrowStart(from, end.Place);
                shown.Add(new ArrowObjects.Arrow(arrow, ToTable(start), outwards, ToTable(new Vector2(x, end.Place.y)), end.Onwards, color));
            }
            _arrowObjects.Show(shown, isInstant: _local.AnimationSpeed == 0);
        }

        /// <summary>In the middle of the upper or lower edge of the card, so that it is clear where an arrow comes from and it does not cover the card itself.</summary>
        private static (Vector2 Place, Vector2 Outwards) FindArrowStart(Rect from, Vector2 end)
        {
            if (from.Contains(end)) return (from.center, Vector2.zero);
            var isUp = end.y < from.center.y;
            return (new Vector2(from.center.x, isUp ? from.yMin : from.yMax), isUp ? Vector2.up : Vector2.down);
        }

        /// <summary>Where an arrow ends, which way it goes there, and how far to the side it may end instead.</summary>
        private readonly struct ArrowEnd
        {
            public ArrowEnd(Vector2 place, Vector2 onwards, float left, float right)
            {
                Place = place;
                Onwards = onwards;
                Left = left;
                Right = right;
            }

            public Vector2 Place { get; }

            /// <summary>With Y towards the top of the screen, as on the table.</summary>
            public Vector2 Onwards { get; }
            public float Left { get; }
            public float Right { get; }
        }

        private ArrowEnd? FindArrowEnd(TableArrow arrow, Rect from)
        {
            if (IsOpen(arrow)) return _mouse is Vector2 mouse ? new ArrowEnd(mouse, Vector2.zero, mouse.x, mouse.x) : (ArrowEnd?)null;
            if (arrow.ToCardId is int card)
            {
                if (!(FindBounds(card) is Rect to) || to == from) return null;
                var isBelow = from.center.y > to.center.y;
                // A shield stands right before the attacker, where its own arrow begins. Others end well inside the card.
                var inside = to.height * (arrow.Kind == TableArrowKind.Block ? -0.13f : 0.25f);
                return new ArrowEnd(new Vector2(to.center.x, isBelow ? to.yMax - inside : to.yMin + inside), isBelow ? Vector2.up : Vector2.down, to.xMin + to.width * 0.1f, to.xMax - to.width * 0.1f);
            }
            var player = arrow.ToPlayerId.Value;
            if (!(FindSeatBounds(player) is Rect label) || label == from) return null;
            var inset = Mathf.Min(label.width / 2, 40);
            var x = Mathf.Clamp(from.center.x, label.xMin + inset, label.xMax - inset);
            // The label of the player with the largest part of the table is only at the left. Arrows from everywhere are spread over it.
            if (_layout.Seats[0].PlayerId == player) x = Mathf.Lerp(label.xMin + inset, label.xMax - inset, from.center.x / _tableArea.layout.width);
            var isAbove = from.center.y < label.center.y;
            return new ArrowEnd(new Vector2(x, isAbove ? label.yMin : label.yMax), isAbove ? Vector2.down : Vector2.up, label.xMin + inset, label.xMax - inset);
        }

        /// <summary>Where the card is on the screen. If the current view leaves it out, its player stands for it.</summary>
        private Rect? FindBounds(int cardId)
        {
            for (var i = 0; i < _layout.Cards.Count; i++)
            {
                if (_layout.Cards[i].Card.CardIds.Contains(cardId)) return GetBounds(_layout.Cards[i], Project(_motion.Cards[i].Now, _motion.Cards[i].Lift));
            }
            foreach (var seat in _shownView.Seats)
            {
                if (seat.Battlefield.Any(c => c.CardIds.Contains(cardId))) return FindSeatBounds(seat.PlayerId);
            }
            return null;
        }

        private Rect? FindSeatBounds(int playerId)
        {
            for (var i = 0; i < _layout.Seats.Count; i++)
            {
                if (_layout.Seats[i].PlayerId == playerId) return GetBounds(_layout.Seats[i]);
            }
            return null;
        }
    }
}

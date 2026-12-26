using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.Models;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// What a card can do, right beside it: what each ability costs and does, and why some cannot be used now. The answers to questions look the
    /// same, and what they could be aimed at lights up. The mana that would be lost is next to the button with which you would lose it.
    /// </summary>
    public sealed partial class GameTable
    {
        private const float MenuGap = 10;
        private const float MenuMargin = 8;

        private VisualElement _cardMenu;
        private Label _cardMenuTitle;
        private ScrollView _cardMenuRows;
        private string _shownCardMenu;

        /// <summary>The highest place that the card in the hand has had since then. It is raised while the mouse is on it, and the list must neither lie under it nor follow it down.</summary>
        private float _cardMenuBottom;
        private VisualElement _unspentMana;
        private VisualElement _unspentPips;
        private Label _unspentNote;
        private SymbolText _calloutOutcome;
        private IReadOnlyList<GameTarget> _shownTargets = Array.Empty<GameTarget>();

        private void BuildActions(VisualElement side)
        {
            _shownCardMenu = null;
            _shownTargets = Array.Empty<GameTarget>();
            _cardMenu = _tableArea.Add(new VisualElement { name = "card-menu" }, "card-menu");
            _cardMenu.style.display = DisplayStyle.None;
            _cardMenu.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            _cardMenu.RegisterCallback<WheelEvent>(e => e.StopPropagation());
            _cardMenu.RegisterCallback<GeometryChangedEvent>(_ => PlaceCardMenu());
            var top = _cardMenu.Add(new VisualElement(), "card-menu-top");
            _cardMenuTitle = top.Add(new Label(), "card-menu-title");
            top.Add(new Button(CloseCardMenu) { text = "Close", name = "close-card-menu" }, "quiet-button");
            _cardMenuRows = _cardMenu.Add(new ScrollView { name = "card-menu-rows" }, "card-menu-rows");
            // Next to the cards, and not on one of them.
            _tableArea.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == _tableArea && _selected != null) CloseCardMenu();
            });

            _unspentMana = new VisualElement { name = "unspent-mana", pickingMode = PickingMode.Ignore };
            _unspentMana.AddToClassList("unspent-mana");
            side.Insert(side.IndexOf(_time), _unspentMana);
            _unspentPips = _unspentMana.Add(new VisualElement(), "unspent-mana-pips");
            _unspentNote = _unspentMana.Add(new Label(), "unspent-mana-note");
        }

        // ---------------------------------------------------------------- Beside the card

        private bool IsCardMenuOpen => _selected != null && !IsPile(_selected) && !IsAsking;

        private void CloseCardMenu()
        {
            _selected = null;
            Refresh();
        }

        private bool HasMenu(TableCard card) => _game.GetActions(card).Count + _game.GetManaActions(card).Count + _game.GetClosedActions(card).Count > 0;

        private void ShowCardMenu()
        {
            if (IsCardMenuOpen && (FindBounds(_selected.CardIds[0]) == null || !HasMenu(_selected))) _selected = null;
            if (!IsCardMenuOpen)
            {
                if (_shownCardMenu == null) return;
                _shownCardMenu = null;
                _cardMenu.style.display = DisplayStyle.None;
                _cardMenuRows.Clear();
                ShowTargets(null);
                return;
            }
            var actions = _game.GetActions(_selected).Concat(_game.GetManaActions(_selected)).ToList();
            var closed = _game.GetClosedActions(_selected);
            // The same as before is not made anew, so that a click on it is never lost.
            var content = $"{_selected.CardIds[0]}|{_game.QuestionId}|{string.Join("|", actions.Select(a => $"{a.Text}{a.Details?.Cost}{a.Details?.Now}"))}|{string.Join("|", closed.Select(c => $"{c.Cost}{c.Text}{c.Problem}"))}";
            _cardMenu.style.display = DisplayStyle.Flex;
            PutOnTop(_cardMenu);
            if (content == _shownCardMenu) return;
            if (_shownCardMenu?.StartsWith($"{_selected.CardIds[0]}|", StringComparison.Ordinal) != true) _cardMenuBottom = float.MaxValue;
            _shownCardMenu = content;
            ShowTargets(null);
            _cardMenuTitle.text = _selected.Name;
            _cardMenuRows.Clear();
            if (actions.Count > 0 && _game.ExplainWhyNotPlay(_selected) is string reason) _cardMenuRows.Add(new SymbolText(reason), "card-menu-note");
            // Several that read the same, such as those of equal cards, share a line.
            foreach (var same in actions.GroupBy(a => a.Text)) _cardMenuRows.Add(CreateAnswer(same.First()));
            foreach (var one in closed) _cardMenuRows.Add(new ActionRow(one, _local.ExplainsWords, null));
        }

        /// <summary>Beside the card, or above it in the hand, where the cards next to it are.</summary>
        private void PlaceCardMenu()
        {
            if (!IsCardMenuOpen || !(FindBounds(_selected.CardIds[0]) is Rect card)) return;
            var area = _tableArea.layout.size;
            var size = _cardMenu.layout.size;
            if (float.IsNaN(size.x) || float.IsNaN(area.x) || float.IsNaN(card.x)) return;
            float left;
            float top;
            if (_selected.Zone == ZoneType.Hand)
            {
                left = card.center.x - size.x / 2;
                var raised = _cardLabels.Where(l => l.Card?.CardIds.Contains(_selected.CardIds[0]) == true).Select(l => l.Face.worldBound.yMin - _tableArea.worldBound.yMin).FirstOrDefault(y => !float.IsNaN(y));
                _cardMenuBottom = Mathf.Min(_cardMenuBottom, card.yMin, raised);
                top = _cardMenuBottom - size.y - MenuGap;
            }
            else
            {
                left = card.xMax + MenuGap;
                if (left + size.x > area.x - MenuMargin) left = card.xMin - size.x - MenuGap;
                top = card.center.y - size.y / 2;
            }
            _cardMenu.style.left = Mathf.Clamp(left, MenuMargin, Mathf.Max(MenuMargin, area.x - size.x - MenuMargin));
            _cardMenu.style.top = Mathf.Clamp(top, MenuMargin, Mathf.Max(MenuMargin, area.y - size.y - MenuMargin));
        }

        // ---------------------------------------------------------------- One of several things to choose

        /// <summary>A line with what it costs and does, or a plain button when its text says everything.</summary>
        private VisualElement CreateAnswer(TableAction action)
        {
            var details = action.Details;
            if (details == null)
            {
                var button = new Button(() => Submit(action)) { text = ManaCostView.ToReadable(action.Text) };
                button.AddToClassList("plain-button");
                button.EnableInClassList("danger", action.IsQuiet);
                return button;
            }
            var row = new ActionRow(details, _local.ExplainsWords, () => Submit(action));
            row.RegisterCallback<PointerEnterEvent>(_ => ShowTargets(details.Targets));
            row.RegisterCallback<PointerLeaveEvent>(_ => ShowTargets(null));
            return row;
        }

        /// <summary>Lights up what could be aimed at, on the table itself.</summary>
        private void ShowTargets(IReadOnlyList<GameTarget> targets)
        {
            _shownTargets = targets ?? Array.Empty<GameTarget>();
            var cards = new HashSet<int>(_shownTargets.Where(t => t.CardId != null).Select(t => t.CardId.Value));
            foreach (var label in _cardLabels) label.Root.EnableInClassList("table-card--target", label.Card != null && cards.Count > 0 && label.Card.CardIds.Any(cards.Contains));
            foreach (var label in _seatLabels) label.Root.EnableInClassList("seat--target", _shownTargets.Any(t => t.PlayerId == label.PlayerId));
        }

        /// <summary>While you choose a target, for example: what will happen to it, in the words of the card.</summary>
        private string FindOutcome() => _game.Outcome.Length == 0 || _game.Prompt.Contains(_game.Outcome) ? "" : _game.Outcome;

        // ---------------------------------------------------------------- Mana that is not spent yet

        private void ShowUnspentMana()
        {
            var mana = _shownView.Seats[_shownView.NearSeat].Mana;
            _unspentMana.style.display = mana.Count == 0 || _game.IsOver ? DisplayStyle.None : DisplayStyle.Flex;
            if (mana.Count == 0) return;
            _unspentPips.Clear();
            _unspentPips.Add(new Label("Unspent mana"), "unspent-mana-title");
            foreach (var one in mana) AddMana(_unspentPips, one, LargeManaSize);
            var limits = mana.Select(m => m.DescribeLimit()).Distinct();
            var loss = _game.WillLoseMana ? mana.All(m => !m.IsKept) ? "It is lost when you go on." : "Some of it is lost when you go on." : "";
            _unspentNote.text = string.Join(" ", limits.Append(loss).Where(t => t.Length > 0));
            _unspentNote.style.display = _unspentNote.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            _unspentMana.EnableInClassList("unspent-mana--lost", _game.WillLoseMana);
        }
    }
}

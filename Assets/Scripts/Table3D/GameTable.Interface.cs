using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // The side panel, and the text on the table. The text is a layer in front of the camera, so it stays sharp and
    // upright, also on cards that are tapped. It is what the mouse points at, too.
    public sealed partial class GameTable
    {
        private const int VisibleLogLines = 60;

        private readonly List<CardLabel> _cardLabels = new List<CardLabel>();
        private readonly List<SeatLabel> _seatLabels = new List<SeatLabel>();

        /// <summary>The card whose uses, or whose pile, the side panel lists.</summary>
        private TableCard _selected;

        private VisualElement _root;
        private VisualElement _tableArea;
        private Button _playerCount;
        private TextField _seedField;
        private TextField _decksField;
        private Button _newGameButton;
        private Label _status;
        private Label _turn;
        private Label _prompt;
        private Button _openHand;
        private Button _everyonePasses;
        private Button _nextTurn;
        private ScrollView _actions;
        private Label _stack;
        private Label _log;
        private Image _previewImage;
        private Label _previewText;

        private sealed class CardLabel
        {
            public VisualElement Root;
            public Label Name;
            public Label Notes;
            public Label Stats;
            public Label Count;
            public TableCard Card;
        }

        private sealed class SeatLabel
        {
            public VisualElement Root;
            public Label Name;
            public Label Details;
        }

        // ---------------------------------------------------------------- Text on the table

        private void ShowLabels(TableView view)
        {
            while (_cardLabels.Count < _layout.Cards.Count) _cardLabels.Add(CreateCardLabel());
            for (var i = 0; i < _cardLabels.Count; i++)
            {
                var label = _cardLabels[i];
                label.Card = i < _layout.Cards.Count ? _layout.Cards[i].Card : null;
                label.Root.style.display = label.Card == null ? DisplayStyle.None : DisplayStyle.Flex;
                if (label.Card != null) ShowCard(label);
            }

            while (_seatLabels.Count < _layout.Seats.Count) _seatLabels.Add(CreateSeatLabel());
            for (var i = 0; i < _seatLabels.Count; i++)
            {
                var label = _seatLabels[i];
                label.Root.style.display = i < _layout.Seats.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= _layout.Seats.Count) continue;
                var seat = view.Seats[_layout.Seats[i].PlayerId];
                label.Name.text = $"{seat.Name}   {(seat.HasLost ? "out of the game" : seat.Life + " life")}" + (seat.IsActive ? "   (their turn)" : "");
                label.Details.text = seat.Details;
                label.Root.EnableInClassList("seat--deciding", seat.IsDeciding);
                label.Root.EnableInClassList("seat--lost", seat.HasLost);
            }
            PlaceLabels();
        }

        private void ShowCard(CardLabel label)
        {
            var card = label.Card;
            var pick = _game.DescribePick(card);
            label.Name.text = _images.Get(card) == null ? card.Name : ""; // The image has the name on it.
            label.Notes.text = pick ?? string.Join(", ", card.Notes);
            label.Stats.text = card.Stats;
            label.Count.text = card.Count > 1 ? card.Zone == ZoneType.Battlefield ? "x" + card.Count : GetPileName(card) + card.Count : "";
            label.Root.EnableInClassList("table-card--usable", _game.CanPick(card) || _game.GetActions(card).Count > 0);
            label.Root.EnableInClassList("table-card--picked", pick != null);
            label.Root.EnableInClassList("table-card--commander", card.IsCommander);
        }

        private static string GetPileName(TableCard card) =>
            card.Zone == ZoneType.Library ? "Deck " : card.Zone == ZoneType.Graveyard ? "Grave " : card.Zone == ZoneType.Exile ? "Exile " : "";

        private void PlaceLabels()
        {
            for (var i = 0; i < _layout.Cards.Count && i < _cardLabels.Count; i++)
            {
                var place = _layout.Cards[i];
                var left = place.X - place.Width / 2;
                var topLeft = ToTableArea(left, place.Y, place.Z + place.Depth / 2);
                var bottomLeft = ToTableArea(left, place.Y, place.Z - place.Depth / 2);
                var bottomRight = ToTableArea(left + place.VisibleWidth, place.Y, place.Z - place.Depth / 2);
                SetBounds(_cardLabels[i].Root, bottomLeft.x, topLeft.y, bottomRight.x - bottomLeft.x, bottomLeft.y - topLeft.y);
            }
            for (var i = 0; i < _layout.Seats.Count && i < _seatLabels.Count; i++)
            {
                var seat = _layout.Seats[i];
                var left = ToTableArea(seat.Left, 0, seat.LabelZ);
                var right = ToTableArea(seat.Right, 0, seat.LabelZ);
                SetBounds(_seatLabels[i].Root, left.x, left.y - 22, right.x - left.x, 44);
            }
        }

        /// <summary>From a place on the table to one in the interface, which counts from the upper left.</summary>
        private Vector2 ToTableArea(float x, float y, float z)
        {
            var place = tableCamera.WorldToViewportPoint(transform.TransformPoint(new Vector3(x, y, z)));
            return new Vector2(place.x * _tableArea.layout.width, (1 - place.y) * _tableArea.layout.height);
        }

        private static void SetBounds(VisualElement element, float left, float top, float width, float height)
        {
            if (float.IsNaN(left) || float.IsNaN(top)) return; // The interface has no size before its first layout.
            element.style.left = left;
            element.style.top = top;
            element.style.width = width;
            element.style.height = height;
        }

        private CardLabel CreateCardLabel()
        {
            var root = _tableArea.Add(new VisualElement(), "table-card");
            var label = new CardLabel
            {
                Root = root,
                Name = root.Add(new Label(), "table-card-name"),
                Notes = root.Add(new Label(), "table-card-notes"),
                Count = root.Add(new Label(), "table-card-count"),
                Stats = root.Add(new Label(), "table-card-stats")
            };
            foreach (var child in root.Children()) child.pickingMode = PickingMode.Ignore;
            root.RegisterCallback<PointerEnterEvent>(_ => ShowPreview(label.Card));
            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (label.Card != null) SelectCard(label.Card);
            });
            return label;
        }

        private SeatLabel CreateSeatLabel()
        {
            var root = _tableArea.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "seat");
            return new SeatLabel { Root = root, Name = root.Add(new Label(), "seat-name"), Details = root.Add(new Label(), "seat-details") };
        }

        // ---------------------------------------------------------------- Side panel

        private void ShowPanel()
        {
            var state = _game.State;
            _turn.text = state.Step == TurnStep.Setup ? "Opening hands"
                : $"Turn {state.TurnNumber}: {state.GetPlayer(state.ActivePlayerId).Name}, {ToWords(state.Step)}";
            _prompt.text = _game.Prompt;
            _openHand.style.display = _game.NeedsHandover ? DisplayStyle.Flex : DisplayStyle.None;
            if (_game.NeedsHandover) _openHand.text = $"I am {state.GetPlayer(state.DecisionPlayerId).Name}: show my hand";
            _everyonePasses.SetEnabled(state.Decision == DecisionType.Priority);
            _nextTurn.SetEnabled(state.Decision == DecisionType.Priority || state.Decision == DecisionType.DeclareAttackers);

            ShowActions();
            _stack.text = state.Stack.Count == 0 ? "Empty" : string.Join("\n", state.Stack.Reverse().Select(DescribeStackItem));
            _log.text = string.Join("\n", _game.Log.Skip(_game.Log.Count - VisibleLogLines).Reverse());
            ShowPreview(null);
        }

        private void ShowActions()
        {
            _actions.Clear();
            var actions = _game.GetActions();
            if (_selected != null)
            {
                _actions.Add(new Button(() => Change(() => { })) { text = "Back to all actions" }, "action-button");
                actions = _game.GetActions(_selected);
                if (_selected.Zone == ZoneType.Graveyard || _selected.Zone == ZoneType.Exile)
                {
                    var names = _selected.CardIds.Select(id => _game.State.GetCard(id).Name);
                    _actions.Add(new Label($"{_selected.Zone}, top first:\n{string.Join("\n", names)}"), "hint");
                }
                else if (actions.Count == 0) _actions.Add(new Label($"{_selected.Name} has nothing to do right now."), "hint");
            }
            // Actions that read the same, like tapping one of seven Forests, share a button.
            foreach (var group in actions.GroupBy(a => a.Text))
            {
                var action = group.First();
                var button = _actions.Add(new Button(() => Submit(action.Action))
                {
                    text = group.Count() == 1 ? action.Text : $"{action.Text}  (x{group.Count()})"
                }, "action-button");
                button.EnableInClassList("action-button--quiet", action.IsQuiet);
            }
        }

        private string DescribeStackItem(StackItem item)
        {
            var targets = item.Targets.Where(t => !t.IsNone).Select(t => t.PlayerId is int player
                ? _game.State.GetPlayer(player).Name : _game.State.GetCard(t.CardId.Value).Name).ToList();
            return $"{_game.State.GetPlayer(item.ControllerId).Name}: {item.Describe()}" + (targets.Count == 0 ? "" : $" (targets {string.Join(", ", targets)})");
        }

        /// <summary>Shows a card large enough to read. A face-down card shows nothing.</summary>
        private void ShowPreview(TableCard card)
        {
            var image = card == null ? null : _images.Get(card);
            _previewImage.image = image;
            _previewImage.style.display = image == null ? DisplayStyle.None : DisplayStyle.Flex;
            _previewText.style.display = image == null ? DisplayStyle.Flex : DisplayStyle.None;
            _previewText.text = card == null ? "Point at a card to read it."
                : !card.IsFaceUp ? card.Zone == ZoneType.Library ? $"Library: {card.Count} cards" : "A face-down card"
                : $"{card.Name}  {card.ManaCost}\n{card.TypeLine}  {card.Stats}\n{card.Text}" + (card.Notes.Count == 0 ? "" : $"\n({string.Join(", ", card.Notes)})");
        }

        private static string ToWords(TurnStep step) => Regex.Replace(step.ToString(), "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = message;
            _status.EnableInClassList("status--error", isError);
        }

        private void BuildInterface(VisualElement root)
        {
            _root = root;
            _cardLabels.Clear();
            _seatLabels.Clear();
            var columns = root.Add(new VisualElement(), "table-columns");
            _tableArea = columns.Add(new VisualElement { name = "table-area" }, "table-area");
            _tableArea.RegisterCallback<GeometryChangedEvent>(_ => FrameTable());

            var side = columns.Add(new VisualElement(), "table-side");
            var setup = side.Add(new VisualElement(), "setup-row");
            _playerCount = setup.Add(new Button(ChangePlayerCount) { text = $"Players: {players}", name = "player-count" }, "action-button");
            _seedField = setup.Add(new TextField("Seed") { value = seed.ToString(), name = "seed" }, "text-field");
            _newGameButton = setup.Add(new Button(NewGame) { text = "New Game", name = "new-game" }, "primary-button");
            _decksField = side.Add(new TextField("Archidekt decks")
            {
                name = "decks",
                tooltip = "Optional. Up to one link or ID per player, separated by spaces. Everyone else gets a mock deck."
            }, "text-field");
            _decksField.AddToClassList("decks-field");
            _status = side.Add(new Label { name = "status" }, "status");

            _turn = side.Add(new Label { name = "turn" }, "side-heading");
            _prompt = side.Add(new Label { name = "prompt" }, "side-prompt");
            _openHand = side.Add(new Button(() => Change(_game.OpenHand)) { name = "open-hand" }, "primary-button");
            _openHand.AddToClassList("open-hand");
            var passes = side.Add(new VisualElement(), "setup-row");
            _everyonePasses = passes.Add(new Button(() => Change(_game.PassForEveryone)) { text = "Everyone Passes", name = "everyone-passes" }, "action-button");
            _nextTurn = passes.Add(new Button(() => Change(_game.PassToNextTurn)) { text = "Skip to Next Turn", name = "next-turn" }, "action-button");
            _actions = side.Add(new ScrollView { name = "actions" }, "table-actions");

            var preview = side.Add(new VisualElement(), "table-preview");
            _previewImage = preview.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "table-preview-image");
            _previewText = preview.Add(new Label(), "table-preview-text");
            side.Add(new Label("Stack (top first)"), "hint");
            _stack = side.Add(new ScrollView(), "table-stack").Add(new Label { name = "stack" }, "small-text");
            side.Add(new Label("Log (newest first)"), "hint");
            _log = side.Add(new ScrollView(), "table-log").Add(new Label { name = "log" }, "small-text");
        }

        private void ChangePlayerCount()
        {
            players = players == GameEngine.MaximumPlayers ? GameEngine.MinimumPlayers : players + 1;
            _playerCount.text = $"Players: {players}";
            SetStatus("Select New Game to play with this many players.");
        }
    }
}

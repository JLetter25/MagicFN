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
    // The parts of the turn along the top, the side panel, and the text on the table. That text is a layer in front of
    // the camera, so it stays sharp and upright, also on cards that are tapped. It is what the mouse points at, too.
    public sealed partial class GameTable
    {
        private const int VisibleLogLines = 60;

        /// <summary>The part of a card's height with the artist and copyright lines, which nothing may cover.</summary>
        private const float CreditLines = 0.075f;

        /// <summary>The part of a card's height with its name.</summary>
        private const float NameLine = 0.11f;

        private static readonly (TurnPart Part, string Name)[] TurnParts =
        {
            (TurnPart.Upkeep, "Untap, Upkeep"), (TurnPart.Draw, "Draw"), (TurnPart.Main1, "Main 1"),
            (TurnPart.Combat, "Combat"), (TurnPart.Main2, "Main 2"), (TurnPart.End, "End")
        };

        private readonly List<CardLabel> _cardLabels = new List<CardLabel>();
        private readonly List<SeatLabel> _seatLabels = new List<SeatLabel>();
        private readonly List<Label> _turnParts = new List<Label>();
        private List<Choice> _choices = new List<Choice>();

        /// <summary>The card whose uses, or whose pile, the side panel lists.</summary>
        private TableCard _selected;
        private int? _question;

        // What the mouse points at: a card on the table, or a card in the side panel.
        private CardLabel _pointedLabel;
        private TableCard _pointedCard;
        private TableCard _lastPreviewed;

        private VisualElement _root;
        private VisualElement _columns;
        private VisualElement _tableArea;
        private VisualElement _turnBar;
        private Label _turn;
        private Label _status;
        private Label _prompt;
        private ScrollView _choiceList;
        private VisualElement _time;
        private VisualElement _timeLeft;
        private Button _secondButton;
        private Button _mainButton;
        private Button _giveUp;
        private bool _isSureToGiveUp;
        private Label _stack;
        private Label _logTitle;
        private Label _log;
        private Image _previewImage;
        private Label _previewText;
        private Label _previewNotes;

        private sealed class CardLabel
        {
            public VisualElement Root;
            public VisualElement Glow;
            public VisualElement Text;
            public Label Name;
            public Label Notes;
            public Label Stats;
            public Label Count;
            public TableCard Card;
            public bool IsGlowing;
        }

        private sealed class SeatLabel
        {
            public VisualElement Root;
            public Label Name;
            public Label Life;
            public Label Details;
            public int PlayerId;
        }

        /// <summary>A line in the side panel.</summary>
        private sealed class Choice
        {
            public string Text;

            /// <summary>Null for a line that is just text.</summary>
            public Action Click;
            public bool IsQuiet;

            /// <summary>What the preview shows while the mouse points at the line.</summary>
            public TableCard Card;
        }

        // ---------------------------------------------------------------- The turn

        private void ShowTurn()
        {
            var state = _game.State;
            var isYours = state.ActivePlayerId == TableGame.You;
            _turn.text = _game.Part == null ? "Opening hands" : isYours ? "Your turn" : $"{state.GetPlayer(state.ActivePlayerId).Name}'s turn";
            _turnBar.EnableInClassList("turn-bar--yours", isYours && _game.Part != null);
            for (var i = 0; i < TurnParts.Length; i++) _turnParts[i].EnableInClassList("turn-part--now", TurnParts[i].Part == _game.Part);
        }

        /// <summary>What moves between two changes of the game: the time that is left, and the glow.</summary>
        private void ShowTime()
        {
            var left = _game.ResponseLeft;
            _time.style.visibility = left == null ? Visibility.Hidden : Visibility.Visible;
            _timeLeft.style.width = Length.Percent((left ?? 0) * 100);

            var speed = _game.IsResponding ? 9 : 3;
            var strength = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * speed);
            foreach (var label in _cardLabels)
            {
                if (label.IsGlowing) label.Glow.style.opacity = strength;
            }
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
                label.PlayerId = seat.PlayerId;
                label.Name.text = seat.PlayerId == TableGame.You ? "You" : seat.Name;
                label.Life.text = seat.HasLost ? "out" : seat.Life.ToString();
                label.Details.text = seat.Details;
                label.Root.EnableInClassList("seat--active", seat.IsActive);
                label.Root.EnableInClassList("seat--lost", seat.HasLost);
                label.Root.EnableInClassList("seat--usable", _game.GetActions(seat.PlayerId).Count > 0);
            }
            PlaceLabels();
        }

        private void ShowCard(CardLabel label)
        {
            var card = label.Card;
            var pick = _game.DescribePick(card);
            var isOnBattlefield = card.Zone == ZoneType.Battlefield;
            label.Name.text = _images.Get(card) == null ? card.Name : ""; // The image has the name on it.
            ShowTag(label.Notes, pick ?? string.Join(", ", card.Notes));
            // Before it is on the battlefield, the numbers on the image are right.
            ShowTag(label.Stats, isOnBattlefield || _images.Get(card) == null ? card.Stats : "");
            ShowTag(label.Count, card.Count > 1 ? isOnBattlefield ? "x" + card.Count : GetPileName(card) + card.Count : "");
            label.IsGlowing = _game.CanPick(card) || _game.GetActions(card).Count > 0;
            label.Glow.style.display = label.IsGlowing || pick != null ? DisplayStyle.Flex : DisplayStyle.None;
            label.Glow.EnableInClassList("glow--respond", _game.IsResponding);
            label.Glow.EnableInClassList("glow--picked", pick != null);
            label.Root.EnableInClassList("table-card--commander", card.IsCommander);
            label.Root.EnableInClassList("table-card--pile", !isOnBattlefield && card.Count > 1);
            label.Root.EnableInClassList("table-card--small", card.SeatId != TableGame.You && card.Zone != ZoneType.Stack);
        }

        /// <summary>These have a dark box behind them, which must not be there without a text.</summary>
        private static void ShowTag(Label label, string text)
        {
            label.text = text;
            label.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static string GetPileName(TableCard card) =>
            card.Zone == ZoneType.Library ? "Deck " : card.Zone == ZoneType.Graveyard ? "Grave " : card.Zone == ZoneType.Exile ? "Exile " : "";

        private void PlaceLabels()
        {
            for (var i = 0; i < _layout.Cards.Count && i < _cardLabels.Count; i++)
            {
                var place = _layout.Cards[i];
                var left = place.X - place.Width / 2;
                var topLeft = ToTableArea(left, place.Z + place.Depth / 2);
                var bottomRight = ToTableArea(left + place.VisibleWidth, place.Z - place.Depth / 2);
                var (width, height) = (bottomRight.x - topLeft.x, bottomRight.y - topLeft.y);
                SetBounds(_cardLabels[i].Root, topLeft.x, topLeft.y, width, height);
                if (float.IsNaN(height)) continue;
                // The lower edge of a tapped card is on the left.
                var isTapped = place.Card.IsTapped;
                _cardLabels[i].Text.style.left = isTapped ? height * TableLayout.CardDepth / TableLayout.CardWidth * CreditLines : 0;
                _cardLabels[i].Text.style.bottom = isTapped ? 0 : height * CreditLines;
                _cardLabels[i].Name.style.minHeight = isTapped ? 0 : height * NameLine;
            }
            for (var i = 0; i < _layout.Seats.Count && i < _seatLabels.Count; i++)
            {
                var seat = _layout.Seats[i];
                var left = ToTableArea(seat.Left, seat.LabelZ);
                var right = ToTableArea(seat.LabelRight, seat.LabelZ);
                var isYours = seat.PlayerId == TableGame.You;
                var height = isYours ? 60 : 36;
                _seatLabels[i].Root.EnableInClassList("seat--yours", isYours);
                SetBounds(_seatLabels[i].Root, left.x, left.y - height / 2f, right.x - left.x, height);
            }
        }

        /// <summary>From a place on the table to one in the interface, which counts from the upper left.</summary>
        private Vector2 ToTableArea(float x, float z)
        {
            var place = tableCamera.WorldToViewportPoint(transform.TransformPoint(new Vector3(x, 0, z)));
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
            var glow = root.Add(new VisualElement(), "glow");
            glow.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "glow-inside");
            var text = root.Add(new VisualElement(), "table-card-text");
            var label = new CardLabel
            {
                Root = root,
                Glow = glow,
                Text = text,
                Name = text.Add(new Label(), "table-card-name"),
                Notes = text.Add(new Label(), "table-card-notes")
            };
            text.Add(new VisualElement(), "table-card-space");
            label.Count = text.Add(new Label(), "table-card-count");
            label.Stats = text.Add(new Label(), "table-card-stats");
            foreach (var child in root.Children().Concat(text.Children())) child.pickingMode = PickingMode.Ignore;
            root.RegisterCallback<PointerEnterEvent>(_ => PointAt(label, null));
            root.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_pointedLabel == label) PointAt(null, null);
            });
            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (label.Card != null) SelectCard(label.Card);
            });
            return label;
        }

        private SeatLabel CreateSeatLabel()
        {
            var root = _tableArea.Add(new VisualElement(), "seat");
            var label = new SeatLabel
            {
                Root = root,
                Life = root.Add(new Label(), "seat-life"),
                Name = root.Add(new Label(), "seat-name"),
                Details = root.Add(new Label(), "seat-details")
            };
            foreach (var child in root.Children()) child.pickingMode = PickingMode.Ignore;
            root.RegisterCallback<ClickEvent>(_ => SelectPlayer(label.PlayerId));
            return label;
        }

        // ---------------------------------------------------------------- Side panel

        private void ShowPanel()
        {
            var state = _game.State;
            _prompt.text = _game.Prompt;
            ShowButton(_mainButton, _game.MainButton);
            ShowButton(_secondButton, _game.SecondButton);
            _giveUp.style.visibility = _game.IsOver ? Visibility.Hidden : Visibility.Visible;
            _giveUp.text = "Give Up";
            _isSureToGiveUp = false;

            // A new question comes before whatever was being looked at.
            var question = state.PendingChoice?.Id;
            if (question != _question) _selected = null;
            _question = question;
            ShowChoices(FindChoices());

            _stack.text = state.Stack.Count == 0 ? "" : "Next to happen:\n" + string.Join("\n", state.Stack.Reverse().Select(DescribeStackItem));
            _stack.style.display = state.Stack.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            // The names of the steps, in square brackets, are in the bar at the top.
            _log.text = string.Join("\n", _game.Log.Reverse().Where(line => !line.StartsWith("[", StringComparison.Ordinal)).Take(VisibleLogLines));
            ShowPreview();
        }

        /// <summary>A button that is not needed keeps its place, so that nothing jumps.</summary>
        private static void ShowButton(Button button, TableButton content)
        {
            button.style.visibility = content == null ? Visibility.Hidden : Visibility.Visible;
            if (content != null) button.text = content.Text;
        }

        private List<Choice> FindChoices()
        {
            var choices = new List<Choice>();
            var actions = _game.GetActions();
            if (_selected != null)
            {
                actions = _game.GetActions(_selected).Concat(_game.GetManaActions(_selected)).ToList();
                var isPile = IsPile(_selected);
                if (isPile) choices.Add(new Choice { Text = $"{_selected.Zone}, top first. Point at a name to see the card." });
                else choices.Add(new Choice { Text = actions.Count == 0 ? $"{_selected.Name} has nothing to do right now." : _selected.Name });
                if (isPile) choices.AddRange(_game.GetCards(_selected).Select(c => new Choice { Text = c.Name, Card = c }));
            }
            // Answers that read the same share a button.
            choices.AddRange(actions.GroupBy(a => a.Text).Select(g => new Choice
            {
                Text = g.Key, Click = () => Submit(g.First()), IsQuiet = g.First().IsQuiet, Card = _game.GetCard(g.First())
            }));
            if (_selected != null) choices.Add(new Choice { Text = "Close", Click = () => Do(() => default), IsQuiet = true });
            return choices;
        }

        /// <summary>Lines that stay the same are not made anew, so that a click on one is never lost.</summary>
        private void ShowChoices(List<Choice> choices)
        {
            var isSame = choices.Count == _choices.Count && !choices.Where((c, i) => c.Text != _choices[i].Text || c.Click == null != (_choices[i].Click == null)).Any();
            _choices = choices;
            if (isSame) return;

            _choiceList.Clear();
            if (_pointedLabel == null) _pointedCard = null;
            for (var i = 0; i < choices.Count; i++)
            {
                var index = i;
                var line = choices[i].Click == null
                    ? _choiceList.Add(new Label(choices[i].Text), choices[i].Card == null ? "hint" : "pile-card")
                    : (VisualElement)_choiceList.Add(new Button(() => _choices[index].Click()) { text = choices[i].Text }, "action-button");
                line.EnableInClassList("action-button--quiet", choices[i].IsQuiet);
                if (choices[i].Card == null) continue;
                line.RegisterCallback<PointerEnterEvent>(_ => PointAt(null, _choices[index].Card));
                line.RegisterCallback<PointerLeaveEvent>(_ => PointAt(null, null));
            }
        }

        private string DescribeStackItem(StackItem item)
        {
            var targets = item.Targets.Where(t => !t.IsNone).Select(t => t.PlayerId is int player
                ? NameOf(player) : _game.State.NameOf(t)).ToList();
            return $"{NameOf(item.ControllerId)}: {item.Describe()}" + (targets.Count == 0 ? "" : $" (at {string.Join(", ", targets)})");
        }

        private string NameOf(int player) => player == TableGame.You ? "You" : _game.State.GetPlayer(player).Name;

        // ---------------------------------------------------------------- The large card

        private void PointAt(CardLabel label, TableCard card)
        {
            _pointedLabel = label;
            _pointedCard = card;
            ShowPreview();
        }

        /// <summary>
        /// Shows a card large enough to read: the one the mouse points at, or else what is about to happen. After that
        /// the last card stays.
        /// </summary>
        private void ShowPreview()
        {
            var card = _pointedLabel?.Card ?? _pointedCard ?? _game?.GetTopOfStack() ?? _lastPreviewed;
            _lastPreviewed = card;
            var image = card == null ? null : _images.Get(card);
            _previewImage.image = image;
            _previewImage.style.display = image == null ? DisplayStyle.None : DisplayStyle.Flex;
            _previewText.style.display = image == null ? DisplayStyle.Flex : DisplayStyle.None;
            _previewText.text = card == null ? "Point at a card to read it."
                : !card.IsFaceUp ? card.Zone == ZoneType.Library ? $"Library: {card.Count} cards" : "A face-down card"
                : $"{card.Name}  {card.ManaCost}\n{card.TypeLine}\n\n{card.Text}";
            var notes = card == null || card.Zone != ZoneType.Battlefield ? Enumerable.Empty<string>() : new[] { card.Stats }.Concat(card.Notes);
            _previewNotes.text = string.Join(", ", notes.Where(n => n.Length > 0));
        }

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = message;
            _status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            _status.EnableInClassList("status--error", isError);
        }

        /// <summary>It takes a second click, because it cannot be taken back.</summary>
        private void GiveUp()
        {
            if (_isSureToGiveUp)
            {
                Do(_game.Concede);
                return;
            }
            _isSureToGiveUp = true;
            _giveUp.text = "Really give up?";
        }

        private void BuildInterface(VisualElement root)
        {
            _root = root;
            _cardLabels.Clear();
            _seatLabels.Clear();
            _turnParts.Clear();
            _choices.Clear();
            _pointedLabel = null;
            _pointedCard = _lastPreviewed = _selected = null;

            _columns = root.Add(new VisualElement(), "table-columns");
            var left = _columns.Add(new VisualElement(), "table-main");
            _turnBar = left.Add(new VisualElement { name = "turn-bar" }, "turn-bar");
            _turn = _turnBar.Add(new Label { name = "turn" }, "turn-name");
            AddTurnTime(_turnBar);
            foreach (var part in TurnParts) _turnParts.Add(_turnBar.Add(new Label(part.Name), "turn-part"));
            _tableArea = left.Add(new VisualElement { name = "table-area" }, "table-area");
            _tableArea.RegisterCallback<GeometryChangedEvent>(_ => FrameTable());

            var side = _columns.Add(new VisualElement(), "table-side");
            var top = side.Add(new VisualElement(), "side-row");
            top.Add(new Button(OpenMenu) { text = "Back to Menu", name = "back-to-menu" }, "action-button");
            top.Add(new Button(OpenSettings) { text = "Settings", name = "table-settings" }, "action-button");
            _giveUp = top.Add(new Button(GiveUp) { name = "give-up" }, "action-button");
            _giveUp.AddToClassList("action-button--quiet");

            var preview = side.Add(new VisualElement(), "table-preview");
            _previewImage = preview.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "table-preview-image");
            _previewText = preview.Add(new Label(), "table-preview-text");
            _previewNotes = side.Add(new Label(), "table-preview-notes");

            _logTitle = side.Add(new Label { name = "log-title" }, "hint");
            _log = side.Add(new ScrollView(), "table-log").Add(new Label { name = "log" }, "small-text");
            _stack = side.Add(new Label { name = "stack" }, "table-stack");
            _status = side.Add(new Label { name = "status" }, "status");
            _prompt = side.Add(new Label { name = "prompt" }, "side-prompt");
            _choiceList = side.Add(new ScrollView { name = "choices" }, "table-choices");

            _time = side.Add(new VisualElement { name = "time" }, "time");
            _timeLeft = _time.Add(new VisualElement(), "time-left");
            _secondButton = side.Add(new Button(() => Do(() => _game.SecondButton?.Press() ?? default)) { name = "second-button" }, "second-button");
            _mainButton = side.Add(new Button(() => Do(() => _game.MainButton?.Press() ?? default)) { name = "main-button" }, "primary-button");
            _mainButton.AddToClassList("main-button");

            _menu = new MainMenu(_services, _setup, StartGame, ShowTable, OpenSettings);
            root.Add(_menu);
            AddSettingsPanel(root);
        }
    }
}

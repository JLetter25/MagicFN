using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // The bar along the top, the side panel, and the text on the table. That text is a layer in front of the camera, so
    // it stays sharp and upright, also on cards that are tapped. It is what the mouse points at, too.
    public sealed partial class GameTable
    {
        private const int VisibleLogLines = 60;

        /// <summary>The part of a card's height with the artist and copyright lines, which nothing may cover.</summary>
        private const float CreditLines = 0.075f;

        /// <summary>Where the box with power and toughness is on most cards, in parts of the card's height and width.</summary>
        private const float StatsBottom = 0.042f;
        private const float StatsHeight = 0.082f;
        private const float StatsWidth = 0.2f;

        /// <summary>Opponents' cards are too small for these. Pointing at the card still shows them.</summary>
        private const string FaceDownNote = "face down for others";
        private static readonly string[] MinorNotes = { "summoning sick", "token" };

        /// <summary>How the note of an attacking creature begins. On small cards an arrow takes its place.</summary>
        private const string AttackNote = "attacks ";

        /// <summary>On a card that is less wide than this, the usual small text of two tags covers each other.</summary>
        private const float TinyCard = 42;

        /// <summary>Small labels, and the narrow one of the close view, have no room for more letters than this in the usual size.</summary>
        private const int LongDetails = 44;

        /// <summary>A note with at most this many letters, such as "1 damage", stays on one line.</summary>
        private const int ShortNote = 14;

        /// <summary>How long a change of a life total is shown, in seconds.</summary>
        private const float LifeChangeTime = 2.5f;

        /// <summary>How high the line is that tells whose turn begins, in parts of the table's depth of 10.</summary>
        private const float BannerHeight = 0.94f;

        /// <summary>Cards of opponents have the larger text from this size on.</summary>
        private const float LargeText = 1.8f;

        /// <summary>Your own cards have the smaller text up to this size.</summary>
        private const float SmallText = 1.4f;

        /// <summary>A text with more letters than this is smaller in the box that tells what is about to happen.</summary>
        private const int LongCallout = 150;

        /// <summary>How much higher that box can become for a long text.</summary>
        private const float MostCalloutGrowth = 1.7f;

        /// <summary>What "attacks Bot 1" needs on a card.</summary>
        private const float AttackNoteWidth = 110;

        /// <summary>Cards that show less than this have only one line for the name, and shorter notes.</summary>
        private const float NarrowCard = 90;

        /// <summary>The part of a card's height with its name.</summary>
        private const float NameLine = 0.11f;

        private static readonly (TurnPart Part, string Name)[] TurnParts =
        {
            (TurnPart.Upkeep, "Upkeep"), (TurnPart.Draw, "Draw"), (TurnPart.Main1, "Main 1"),
            (TurnPart.Combat, "Combat"), (TurnPart.Main2, "Main 2"), (TurnPart.End, "End")
        };

        private readonly List<CardLabel> _cardLabels = new List<CardLabel>();
        private readonly List<SeatLabel> _seatLabels = new List<SeatLabel>();
        private readonly List<Label> _turnParts = new List<Label>();
        private readonly List<Label> _areaLabels = new List<Label>();
        private readonly Dictionary<int, (int Life, int Change, float Until)> _shownLife = new Dictionary<int, (int, int, float)>();
        private List<Choice> _choices = new List<Choice>();

        /// <summary>The card whose abilities are listed beside it, or the pile that is open.</summary>
        private TableCard _selected;
        private int? _question;

        // What the mouse points at: a card on the table, or a card in the side panel.
        private CardLabel _pointedLabel;
        private TableCard _pointedCard;
        private TableCard _lastPreviewed;

        private VisualElement _root;
        private VisualElement _columns;
        private VisualElement _tableArea;
        private VisualElement _areaNames;
        private VisualElement _callout;
        private Label _calloutPicture;
        private Label _calloutTitle;
        private SymbolText _calloutText;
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

        /// <summary>For how many seconds a second click on Give Up is taken as an answer.</summary>
        private const float SureToGiveUpTime = 5;
        private float _askedToGiveUpAt = float.NegativeInfinity;
        private bool IsSureToGiveUp => Time.unscaledTime - _askedToGiveUpAt < SureToGiveUpTime;
        private VisualElement _logPanel;
        private Button _logButton;
        private Label _logTitle;
        private Label _log;
        private Image _previewImage;
        private Label _previewText;
        private Label _previewNotes;

        private sealed class CardLabel
        {
            public VisualElement Root;
            public VisualElement Face;
            public Texture2D Picture;
            public VisualElement Glow;
            public VisualElement Text;
            public Label Name;
            public Label Notes;
            public Label Stats;
            public Label Count;
            public VisualElement Marks;
            public TableCard Card;
            public bool IsGlowing;
        }

        private sealed class SeatLabel
        {
            public VisualElement Root;
            public Label Picture;
            public Label Name;
            public Label Life;
            public Label LifeChange;
            public Label Sizes;
            public Label Details;

            /// <summary>What the player has not spent yet.</summary>
            public VisualElement Mana;

            /// <summary>Right of the life total.</summary>
            public VisualElement Text;
            public int PlayerId;
        }

        /// <summary>A line in the side panel.</summary>
        private sealed class Choice
        {
            public string Text;

            /// <summary>Null for a line that is just text.</summary>
            public Action Click;
            public bool IsQuiet;

            /// <summary>For the current one of several.</summary>
            public bool IsOn;

            /// <summary>What the preview shows while the mouse points at the line.</summary>
            public TableCard Card;
        }

        // ---------------------------------------------------------------- The turn

        private void ShowTurn(TableView view)
        {
            var active = view.Seats.FirstOrDefault(s => s.IsActive);
            var isYours = active?.PlayerId == TableGame.You;
            _turn.text = _game.Part == null ? "Opening hands" : active == null ? "The game is over" : isYours ? "Your turn" : $"{active.Name}'s turn";
            _turnBar.EnableInClassList("bar--yours", isYours && _game.Part != null);
            for (var i = 0; i < TurnParts.Length; i++) _turnParts[i].EnableInClassList("turn-part--now", TurnParts[i].Part == _game.Part && !_game.IsOver);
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
            foreach (var label in _seatLabels)
            {
                var isShown = _shownLife.TryGetValue(label.PlayerId, out var life) && life.Change != 0;
                label.LifeChange.style.opacity = isShown ? Mathf.Clamp01(life.Until - Time.unscaledTime) : 0;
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
                if (label.Card != null) ShowCard(label, _motion.IsBusy && _motion.Cards[i].IsFlying);
            }

            // Who has lost, for example, is not given away before the hit.
            if (!_motion.IsBeforeHit)
            {
                ShowSeats(view);
                ShowAreaNames();
                ShowVeils(view);
            }
            ShowQuestion();
            ShowCallout();
            _callout.EnableInClassList("callout--long", _calloutText.text.Length + _calloutOutcome.text.Length > LongCallout);
            PlaceLabels();
        }

        private void ShowSeats(TableView view)
        {
            while (_seatLabels.Count < _layout.Seats.Count) _seatLabels.Add(CreateSeatLabel());
            for (var i = 0; i < _seatLabels.Count; i++)
            {
                var label = _seatLabels[i];
                label.Root.style.display = i < _layout.Seats.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i >= _layout.Seats.Count) continue;
                var seat = view.Seats[_layout.Seats[i].PlayerId];
                label.PlayerId = seat.PlayerId;
                label.Name.text = NameOf(seat.PlayerId);
                ShowPicture(label.Picture, seat.PlayerId);
                ShowLife(label, seat);
                label.Sizes.text = seat.Sizes;
                ShowTag(label.Details, seat.PlayerId == _shownView.NearSeat ? seat.Details : string.Join(", ", seat.ManaLimits.Prepend(seat.Details).Where(d => d.Length > 0)));
                // Your label has lines of its own for these, over its whole width. In the close view it is less high.
                var place = i == 0 && _view.Seat == null ? label.Root : label.Text;
                if (label.Details.parent != place) place.Add(label.Details);
                ShowMana(label, seat, i == 0 && _view.Seat == null);
                label.Root.tooltip = seat.Details.Length == 0 ? seat.Sizes : $"{seat.Sizes}, {seat.Details}";
                label.Root.EnableInClassList("seat--large", i == 0);
                label.Root.EnableInClassList("seat--close", i == 0 && _view.Seat != null);
                label.Root.EnableInClassList("seat--long", (i > 0 || _view.Seat != null) && seat.Details.Length > LongDetails);
                label.Root.EnableInClassList("seat--yours", seat.PlayerId == TableGame.You);
                label.Root.EnableInClassList("seat--active", seat.IsActive);
                label.Root.EnableInClassList("seat--lost", seat.HasLost);
                label.Root.EnableInClassList("seat--deciding", IsWaitedFor(seat.PlayerId));
                label.Root.EnableInClassList("seat--usable", _game.GetActions(seat.PlayerId).Count > 0 || _game.FindCombatTarget(seat.PlayerId) != null);
                label.Root.EnableInClassList("seat--aim", _game.Picks?.Aim?.PlayerId == seat.PlayerId);
            }
        }

        /// <summary>Changes that come quickly after each other are added up.</summary>
        private void ShowLife(SeatLabel label, SeatView seat)
        {
            var now = Time.unscaledTime;
            var last = _shownLife.TryGetValue(seat.PlayerId, out var shown) ? shown : (seat.Life, 0, 0);
            var oldLife = last.Life;
            if (last.Life != seat.Life)
            {
                var change = seat.Life - last.Life + (now < last.Until ? last.Change : 0);
                var isTold = seat.Life < last.Life && _damageShownUntil.TryGetValue(seat.PlayerId, out var until) && now < until;
                last = isTold ? (seat.Life, 0, 0) : (seat.Life, change, now + LifeChangeTime);
            }
            _shownLife[seat.PlayerId] = last;
            label.Life.text = seat.HasLost ? "out" : seat.Life.ToString();
            label.LifeChange.text = last.Change > 0 ? "+" + last.Change : last.Change.ToString();
            label.LifeChange.EnableInClassList("seat-life-change--loss", last.Change < 0);
            if (seat.Life < oldLife) ShowHit(label);
        }

        private void ShowPicture(Label label, int playerId)
        {
            var picture = playerId < playerPictures.Length ? playerPictures[playerId] : null;
            if (picture != null) label.style.backgroundImage = new StyleBackground(picture);
            else _art.Show(label, _commanders.TryGetValue(playerId, out var commander) ? commander : null);
            // Bots differ by their number, and not by their first letter.
            var name = NameOf(playerId);
            label.text = picture != null ? "" : GameSetup.GetInitials(name);
            for (var i = 0; i < GameEngine.MaximumPlayers; i++) label.EnableInClassList("player-color-" + i, i == playerId);
        }

        /// <summary>Marked places say what they are for while they are empty.</summary>
        private void ShowAreaNames()
        {
            while (_areaLabels.Count < _layout.Areas.Count) _areaLabels.Add(_areaNames.Add(new Label { pickingMode = PickingMode.Ignore }, "area-name"));
            for (var i = 0; i < _areaLabels.Count; i++)
            {
                var isShown = i < _layout.Areas.Count && _layout.Areas[i].IsEmpty;
                _areaLabels[i].style.display = isShown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!isShown) continue;
                var area = _layout.Areas[i];
                var isSmall = area.PlayerId != _layout.Seats[0].PlayerId && area.PlayerId != _shownView.NearSeat;
                _areaLabels[i].text = isSmall && area.Area == MatArea.CommandZone ? "Command" : GetAreaName(area.Area);
                _areaLabels[i].EnableInClassList("area-name--small", isSmall);
                _areaLabels[i].EnableInClassList("area-name--row", area.Area == MatArea.Creatures || area.Area == MatArea.Lands || area.Area == MatArea.Support);
            }
        }

        private static string GetAreaName(MatArea area)
        {
            switch (area)
            {
                case MatArea.Creatures: return "Creatures";
                case MatArea.Lands: return "Lands";
                case MatArea.Support: return "Artifacts and enchantments";
                case MatArea.CommandZone: return "Commander";
                case MatArea.Library: return "Deck";
                case MatArea.Graveyard: return "Grave";
                case MatArea.Exile: return "Exile";
                case MatArea.Hand: return "Your hand";
                default: return "";
            }
        }

        /// <summary>What is about to happen, on the table itself, because abilities have no card there.</summary>
        private void ShowCallout()
        {
            var stack = _shownView.StackItems;
            // A question for you comes first.
            var isAsked = ShowQuestionInCallout();
            var isShown = isAsked || (!IsAsking && ShowWaiting(stack.Count > 0));
            var outcome = isAsked ? FindOutcome() : "";
            _calloutOutcome.text = outcome;
            _calloutOutcome.style.display = outcome.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            _callout.style.display = isShown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!isShown || isAsked || stack.Count == 0) return;
            var top = stack[stack.Count - 1];
            ShowPicture(_calloutPicture, top.PlayerId);
            var verb = top.IsSpell ? "cast" : "use";
            _calloutTitle.text = (top.PlayerId == TableGame.You ? $"You {verb}" : $"{NameOf(top.PlayerId)} {verb}s")
                                 + (stack.Count == 1 ? "" : $" (then {stack.Count - 1} more)");
            _calloutText.text = top.Text;
            _callout.tooltip = string.Join("\n", stack.Reverse().Select(i => $"{NameOf(i.PlayerId)}: {i.Text}"));
        }

        private void ShowCard(CardLabel label, bool isFlying)
        {
            var card = label.Card;
            var pick = _game.DescribePick(card);
            var isOnBattlefield = card.Zone == ZoneType.Battlefield;
            // The image has the name on it, and on the back only you may read what is under it.
            label.Name.text = card.IsTurned ? card.NameUnderBack : _images.Get(card) == null ? card.Name : "";
            label.Root.EnableInClassList("table-card--back", card.IsTurned);
            var isAcross = _view.Mode != TableCameraMode.Free && card.SeatId != _shownView.NearSeat && card.SeatId != _view.Seat && card.Zone != ZoneType.Stack;
            var place = _layout.Cards.FirstOrDefault(c => c.Card == card);
            // A card on its way has no place yet.
            var isPlaced = place.Card != null;
            var isSmall = isAcross ? place.Scale < LargeText : isOnBattlefield && isPlaced && place.Scale < SmallText;
            var isAttacking = (pick ?? card.Notes.FirstOrDefault())?.StartsWith(AttackNote, StringComparison.Ordinal) == true;
            var isNarrow = isPlaced && place.VisibleWidth * _pixelsPerUnit < NarrowCard;
            var notes = pick ?? string.Join(", ", isAcross || isAttacking ? card.Notes.Except(MinorNotes) : isNarrow ? ShortenNotes(card.Notes) : card.Notes);
            // On a small card there is only room for whom it attacks. Pointing at it tells the rest.
            var isShort = isAttacking && (isSmall || (isPlaced && place.VisibleWidth * _pixelsPerUnit < AttackNoteWidth));
            // Only its left edge can be seen, and what it is on lies right next to it.
            if (card.IsTucked) notes = pick ?? "";
            if (card.IsTurned && notes == FaceDownNote) notes = ""; // Its back says that already.
            ShowTag(label.Notes, isShort ? "\u00BB " + (pick ?? card.Notes[0]).Substring(AttackNote.Length) : notes);
            label.Notes.EnableInClassList("table-card-notes--attack", isAttacking);
            // Before it is on the battlefield, the numbers on the image are right.
            ShowTag(label.Stats, isOnBattlefield || card.IsTurned || _images.Get(card) == null ? card.Stats : "");
            ShowStatsTrend(label);
            ShowTag(label.Count, card.Count > 1 && !isFlying ? isOnBattlefield ? "x" + card.Count : GetPileName(card) + card.Count : "");
            var isCombatTarget = _game.FindCombatTarget(card)?.CardId != null;
            label.IsGlowing = _game.CanPick(card) || isCombatTarget || _game.GetActions(card).Count > 0;
            label.Glow.style.display = label.IsGlowing || pick != null ? DisplayStyle.Flex : DisplayStyle.None;
            label.Glow.EnableInClassList("glow--respond", _game.IsResponding);
            label.Glow.EnableInClassList("glow--picked", pick != null || isCombatTarget);
            label.Glow.EnableInClassList("glow--block", pick != null && _game.Picks?.IsAttack == false);
            label.Root.EnableInClassList("table-card--commander", card.IsCommander);
            label.Root.EnableInClassList("table-card--pile", !isOnBattlefield && card.Count > 1);
            label.Root.EnableInClassList("table-card--small", isSmall);
            // A tapped card is only as high as it is wide otherwise, and needs room for two lines.
            label.Root.EnableInClassList("table-card--tiny", isSmall && isPlaced && place.Scale * TableLayout.CardWidth * _pixelsPerUnit < TinyCard);
            // Otherwise a long name would be broken into single letters.
            label.Root.EnableInClassList("table-card--narrow", isNarrow);
        }

        /// <summary>For a narrow card of your own. That it cannot attack yet has to be seen there, too.</summary>
        private static IEnumerable<string> ShortenNotes(IEnumerable<string> notes) => notes.Where(n => n != "token").Select(n => n == "summoning sick" ? "sick" : n);

        /// <summary>These have a dark box behind them, which must not be there without a text.</summary>
        private static void ShowTag(Label label, string text)
        {
            label.text = text;
            label.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private static string GetPileName(TableCard card) =>
            card.Zone == ZoneType.Library ? "Deck " : card.Zone == ZoneType.Graveyard ? "Grave " : card.Zone == ZoneType.Exile ? "Exile " : card.Zone == ZoneType.Hand ? "Hand " : "";

        private void PlaceLabels()
        {
            for (var i = 0; i < _layout.Cards.Count && i < _cardLabels.Count; i++)
            {
                var place = _layout.Cards[i];
                var moving = _motion.Cards[i];
                var now = Project(moving.Now, moving.Lift);
                SetBounds(_cardLabels[i].Root, GetBounds(place, now));
                // The mouse finds a raised card in its old place, so that it does not lose the cards next to it.
                var isRaised = moving.Raised > 0;
                var bounds = isRaised ? GetFullBounds(place.Card.IsTapped, moving.Shown) : GetBounds(place, now);
                var (width, height) = (bounds.width, bounds.height);
                if (float.IsNaN(height)) continue;
                PlaceFace(_cardLabels[i], bounds, isRaised, isRaised ? moving.Shown : now, isRaised ? place.Card.ShowsBack ? FindBack(place.Card.OwnerId) : _images.Get(place.Card) : null, GetFullBounds(place.Card.IsTapped, now).width);
                // The lower edge of a tapped card is on the left.
                var isTapped = place.Card.IsTapped;
                _cardLabels[i].Text.style.left = isTapped ? height * TableLayout.CardDepth / TableLayout.CardWidth * CreditLines : 0;
                // The numbers cover the printed ones. They are right of the credit lines, so they may be lower than the rest.
                _cardLabels[i].Text.style.bottom = isTapped ? 0 : height * StatsBottom;
                _cardLabels[i].Count.style.marginBottom = isTapped ? 0 : height * (CreditLines - StatsBottom);
                _cardLabels[i].Stats.style.minHeight = isTapped ? 0 : height * StatsHeight;
                _cardLabels[i].Stats.style.minWidth = isTapped ? 0 : Mathf.Min(width, height * TableLayout.CardWidth / TableLayout.CardDepth * StatsWidth);
                _cardLabels[i].Name.style.minHeight = isTapped ? 0 : height * NameLine;
                PlaceMarks(_cardLabels[i], width, height, isTapped);
            }
            for (var i = 0; i < _layout.Seats.Count && i < _seatLabels.Count; i++)
            {
                SetBounds(_seatLabels[i].Root, GetBounds(_layout.Seats[i]));
            }
            for (var i = 0; i < _layout.Areas.Count && i < _areaLabels.Count; i++)
            {
                var area = _layout.Areas[i];
                var topLeft = ToTableArea(area.Left, area.Top);
                var bottomRight = ToTableArea(area.Right, area.Bottom);
                SetBounds(_areaLabels[i], new Rect(topLeft, bottomRight - topLeft));
            }
            PlaceVeils();
            PlaceCardMenu();
            PlaceArrows();
            PlaceFlashes();
            // These stay in view, whatever part of the table that shows.
            var middle = _tableArea.layout.size / 2;
            SetBounds(_callout, new Rect(middle.x + _layout.CalloutLeft * _pixelsPerUnit, middle.y - (_layout.CalloutZ + _layout.CalloutHeight / 2) * _pixelsPerUnit,
                (_layout.CalloutRight - _layout.CalloutLeft) * _pixelsPerUnit, _layout.CalloutHeight * _pixelsPerUnit));
            // A long text needs more, down over the piles, where nothing is chosen on the table.
            _callout.style.minHeight = _callout.style.height;
            _callout.style.maxHeight = _layout.CalloutHeight * _pixelsPerUnit * MostCalloutGrowth;
            _callout.style.height = StyleKeyword.Auto;
            _callout.EnableInClassList("callout--tall", _view.Seat == null);
            _banner.style.top = middle.y - (_layout.CalloutZ + BannerHeight / 2) * _pixelsPerUnit;
            _banner.style.height = BannerHeight * _pixelsPerUnit;
        }

        /// <summary>Where the part of the card that can be seen is on the screen, also while the card is on its way.</summary>
        private Rect GetBounds(CardPlacement place, CardPose pose)
        {
            var size = pose.Scale / place.Scale;
            var left = pose.X - place.Width * size / 2;
            var topLeft = ToTableArea(left, pose.Z + place.Depth * size / 2);
            return new Rect(topLeft, ToTableArea(left + place.VisibleWidth * size, pose.Z - place.Depth * size / 2) - topLeft);
        }

        /// <summary>Where all of the card is, also what lies under the next one.</summary>
        private Rect GetFullBounds(bool isTapped, CardPose pose)
        {
            var half = new Vector2(isTapped ? TableLayout.CardDepth : TableLayout.CardWidth, isTapped ? TableLayout.CardWidth : TableLayout.CardDepth) * pose.Scale / 2;
            var topLeft = ToTableArea(pose.X - half.x, pose.Z + half.y);
            return new Rect(topLeft, ToTableArea(pose.X + half.x, pose.Z - half.y) - topLeft);
        }

        /// <summary>The glow and the text go with the card when it is raised, and lean with it in the hand.</summary>
        private static void PlaceFace(CardLabel label, Rect bounds, bool isRaised, CardPose pose, Texture2D picture, float fullWidth)
        {
            label.Root.EnableInClassList("table-card--raised", isRaised);
            // The frames of the cards next to it are over all pictures on the table, so a raised card has its own here.
            if (picture != label.Picture)
            {
                label.Picture = picture;
                label.Face.style.backgroundImage = picture == null ? new StyleBackground(StyleKeyword.Null) : new StyleBackground(picture);
            }
            var root = label.Root;
            label.Face.style.left = bounds.x - root.style.left.value.value;
            label.Face.style.top = bounds.y - root.style.top.value.value;
            label.Face.style.width = bounds.width;
            label.Face.style.height = bounds.height;
            // A quarter turn, which is a tapped card, has labels that stay upright.
            var lean = label.Card.IsTapped || pose.Turn > 0.5f ? 0 : pose.Turn * 90;
            label.Face.style.rotate = new Rotate(new Angle(lean, AngleUnit.Degree));
            label.Face.style.transformOrigin = new TransformOrigin((isRaised ? bounds.width : fullWidth) / 2, bounds.height / 2, 0);
        }

        /// <summary>Where the player's label is.</summary>
        private Rect GetBounds(SeatPlacement seat)
        {
            var left = ToTableArea(seat.Left, seat.LabelZ);
            // Text does not grow when you zoom in, so the label only gets wider.
            var height = seat.LabelHeight * _pixelsPerUnit;
            return new Rect(left.x, left.y - height / 2, ToTableArea(seat.LabelRight, seat.LabelZ).x - left.x, height);
        }

        private static void SetBounds(VisualElement element, Rect bounds)
        {
            if (float.IsNaN(bounds.x) || float.IsNaN(bounds.y)) return; // The interface has no size before its first layout.
            element.style.left = bounds.x;
            element.style.top = bounds.y;
            element.style.width = bounds.width;
            element.style.height = bounds.height;
        }

        private CardLabel CreateCardLabel()
        {
            var root = _tableArea.Add(new VisualElement(), "table-card");
            var face = root.Add(new VisualElement(), "table-card-face");
            var glow = face.Add(new VisualElement(), "glow");
            var text = face.Add(new VisualElement(), "table-card-text");
            var label = new CardLabel
            {
                Root = root,
                Face = face,
                Glow = glow,
                Text = text,
                Name = text.Add(new Label(), "table-card-name"),
                Notes = text.Add(new Label(), "table-card-notes")
            };
            text.Add(new VisualElement(), "table-card-space");
            text.Add(label.Marks = CreateMarks());
            label.Count = text.Add(new Label(), "table-card-count");
            label.Stats = text.Add(new Label(), "table-card-stats");
            foreach (var child in root.Query<VisualElement>().ToList().Where(c => c != root)) child.pickingMode = PickingMode.Ignore;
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
                Picture = root.Add(new Label(), "player-picture"),
                Life = root.Add(new Label(), "seat-life")
            };
            label.LifeChange = label.Life.Add(new Label(), "seat-life-change");
            var text = label.Text = root.Add(new VisualElement(), "seat-text");
            var heading = text.Add(new VisualElement(), "seat-heading");
            label.Name = heading.Add(new Label(), "seat-name");
            label.Sizes = heading.Add(new Label(), "seat-sizes");
            label.Details = text.Add(new Label(), "seat-details");
            label.Mana = CreateMana(); // ShowMana puts it in its place.
            foreach (var child in root.Query<VisualElement>().ToList().Where(c => c != root)) child.pickingMode = PickingMode.Ignore;
            root.RegisterCallback<ClickEvent>(_ => SelectPlayer(label.PlayerId));
            return label;
        }

        // ---------------------------------------------------------------- Side panel

        private void ShowPanel()
        {
            // A question in the middle is not repeated, so that the story keeps its room. A name such as "Bot 2" stays on one line.
            var prompt = IsAsking ? "Answer the question in the middle of the table." : _game.Prompt;
            _prompt.text = ManaCostView.ToReadable(_shownView.Seats.Aggregate(prompt, (text, seat) => text.Replace(seat.Name, seat.Name.Replace(' ', '\u00A0'))));
            ShowPromptReason();
            ShowUnspentMana();
            ShowButton(_mainButton, MainButtonText);
            WatchMainButton();
            ShowButton(_secondButton, _game.SecondButton?.Text);
            _giveUp.style.visibility = _game.IsOver ? Visibility.Hidden : Visibility.Visible;
            ShowGiveUp();

            // A new question comes before whatever was being looked at.
            var question = _game.QuestionId;
            if (question != _question) _selected = null;
            _question = question;
            ShowCardMenu();
            ShowChoices(FindChoices());

            // The names of the steps, in square brackets, are in the bar at the top.
            _log.text = string.Join("\n", _game.Log.Reverse().Where(line => !line.StartsWith("[", StringComparison.Ordinal)).Take(VisibleLogLines));
            ShowStory();
            ShowPreview();
        }

        /// <summary>A button that is not needed keeps its place, so that nothing jumps.</summary>
        private static void ShowButton(Button button, string text)
        {
            button.style.visibility = text == null ? Visibility.Hidden : Visibility.Visible;
            if (text != null) button.text = text;
        }

        private List<Choice> FindChoices()
        {
            var choices = new List<Choice>();
            // What is in the box, or beside the card, is not said twice.
            if (IsAsking || _selected != null) return choices;
            var actions = _game.GetActions();
            // Answers that read the same share a button.
            choices.AddRange(actions.GroupBy(a => a.Text).Select(g => new Choice
            {
                Text = g.Key, Click = () => Submit(g.First()), IsQuiet = g.First().IsQuiet, Card = _game.GetCard(g.First())
            }));
            choices.AddRange(FindCombatChoices());
            return choices;
        }

        /// <summary>Lines that stay the same are not made anew, so that a click on one is never lost.</summary>
        private void ShowChoices(List<Choice> choices)
        {
            var isSame = choices.Count == _choices.Count && !choices.Where((c, i) => c.Text != _choices[i].Text || c.Click == null != (_choices[i].Click == null)).Any();
            _choices = choices;
            if (isSame)
            {
                for (var i = 0; i < choices.Count; i++) _choiceList[i].EnableInClassList("choice--on", choices[i].IsOn);
                return;
            }

            _choiceList.Clear();
            if (_pointedLabel == null) _pointedCard = null;
            for (var i = 0; i < choices.Count; i++)
            {
                var index = i;
                var line = choices[i].Click == null
                    ? _choiceList.Add(new Label(choices[i].Text), choices[i].Card == null ? "note" : "pile-card")
                    : (VisualElement)_choiceList.Add(new Button(() => _choices[index].Click()) { text = ManaCostView.ToReadable(choices[i].Text) }, "plain-button");
                line.EnableInClassList("danger", choices[i].IsQuiet);
                line.EnableInClassList("choice--on", choices[i].IsOn);
                if (choices[i].Card == null) continue;
                line.RegisterCallback<PointerEnterEvent>(_ => PointAt(null, _choices[index].Card));
                line.RegisterCallback<PointerLeaveEvent>(_ => PointAt(null, null));
            }
        }

        private string NameOf(int player) => player == TableGame.You ? "You" : _shownView.Seats[player].Name;

        // ---------------------------------------------------------------- The large card

        private void PointAt(CardLabel label, TableCard card)
        {
            _pointedLabel = label;
            _pointedCard = card;
            _motion.Raise(label?.Card);
            // A name in the side panel shows which card on the table it means.
            foreach (var other in _cardLabels)
            {
                other.Root.EnableInClassList("table-card--pointed", card?.IsFaceUp == true && other.Card?.IsFaceUp == true && other.Card.CardIds.Contains(card.CardIds[0]));
            }
            ShowPreview();
        }

        /// <summary>
        /// Shows a card large enough to read: the one the mouse points at, or else what is about to happen. After that
        /// the last card stays.
        /// </summary>
        private void ShowPreview()
        {
            var card = _pointedLabel?.Card ?? _pointedCard ?? _game?.GetTopOfStack() ?? _lastPreviewed;
            // The last card may have changed or left the table since then.
            var current = card == null ? null : _layout?.Cards.Select(c => c.Card).FirstOrDefault(c => c == card || c.CardIds.Intersect(card.CardIds).Any());
            card = _lastPreviewed = current ?? card;
            var image = card == null ? null : _images.Get(card);
            _previewImage.image = image;
            _previewImage.style.display = image == null ? DisplayStyle.None : DisplayStyle.Flex;
            _previewText.style.display = image == null ? DisplayStyle.Flex : DisplayStyle.None;
            _previewText.text = card == null ? "Point at a card to read it."
                : !card.IsFaceUp ? card.Zone == ZoneType.Library ? $"Library: {card.Count} cards" : "A face-down card"
                : $"{card.Name}  {card.ManaCost}\n{card.TypeLine}\n\n{card.Text}";
            var notes = current == null || (card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Exile) ? Enumerable.Empty<string>() : new[] { card.Stats }.Concat(card.Notes);
            _previewNotes.text = string.Join(", ", notes.Where(n => n.Length > 0).Select(n => n.Length <= ShortNote ? n.Replace(' ', '\u00A0') : n));
            ShowPreviewMarks(card);
            ShowCardReasons(card);
        }

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = ManaCostView.ToReadable(message);
            _status.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
            _status.EnableInClassList("status--error", isError);
        }

        private void ToggleLog()
        {
            var isOpen = _logPanel.style.display == DisplayStyle.None;
            _logPanel.style.display = isOpen ? DisplayStyle.Flex : DisplayStyle.None;
            _storyList.style.display = isOpen ? DisplayStyle.None : DisplayStyle.Flex;
            _logButton.EnableInClassList("view--on", isOpen);
        }

        /// <summary>It takes a second click, because it cannot be taken back.</summary>
        private void GiveUp()
        {
            if (IsSureToGiveUp)
            {
                _askedToGiveUpAt = float.NegativeInfinity;
                Do(_game.Concede);
                return;
            }
            _askedToGiveUpAt = Time.unscaledTime;
            ShowGiveUp();
        }

        /// <summary>What the others do must not take the question away, so only time does.</summary>
        private void ShowGiveUp() => _giveUp.text = IsSureToGiveUp ? "Really?" : "Give Up";

        private void BuildInterface(VisualElement root)
        {
            _root = root;
            _cardLabels.Clear();
            _seatLabels.Clear();
            _turnParts.Clear();
            _areaLabels.Clear();
            _veils.Clear();
            _choices.Clear();
            _pointedLabel = null;
            _pointedCard = _lastPreviewed = _selected = null;
            _askedToGiveUpAt = float.NegativeInfinity;

            _columns = root.Add(new VisualElement(), "table-rows");
            _turnBar = _columns.Add(new VisualElement { name = "turn-bar" }, "bar");
            _turnBar.Add(new Button(OpenMenu) { text = "Menu", name = "back-to-menu" }, "plain-button");
            _turn = _turnBar.Add(new Label { name = "turn" }, "turn-name");
            AddTurnTime(_turnBar);
            var parts = _turnBar.Add(new VisualElement(), "turn-parts");
            foreach (var part in TurnParts) _turnParts.Add(parts.Add(new Label(part.Name), "turn-part"));
            _turnBar.Add(new VisualElement(), "bar-space");
            BuildViewButtons(_turnBar);
            _logButton = _turnBar.Add(new Button(ToggleLog) { text = "Log (L)", name = "log-button" }, "quiet-button");
            _turnBar.Add(new Button(OpenSettings) { text = "Settings", name = "table-settings" }, "quiet-button");
            _giveUp = _turnBar.Add(new Button(GiveUp) { name = "give-up" }, "quiet-button");
            _giveUp.AddToClassList("danger");

            var columns = _columns.Add(new VisualElement(), "table-columns");
            _tableArea = columns.Add(new VisualElement { name = "table-area" }, "table-area");
            _areaNames = _tableArea.Add(new VisualElement { pickingMode = PickingMode.Ignore }, "area-names");
            BuildCombat();
            BuildBanner();
            BuildHurt();
            _callout = _tableArea.Add(new VisualElement { name = "callout" }, "callout");
            _calloutPicture = _callout.Add(new Label(), "player-picture");
            var calloutText = _callout.Add(new VisualElement(), "seat-text");
            _calloutTitle = calloutText.Add(new Label(), "callout-title");
            _calloutText = calloutText.Add(new SymbolText(), "callout-text");
            _calloutOutcome = calloutText.Add(new SymbolText { name = "callout-outcome" }, "callout-outcome");
            _tableArea.RegisterCallback<GeometryChangedEvent>(_ => FrameTable());
            RegisterViewInput();

            var side = columns.Add(new VisualElement(), "table-side");
            var preview = side.Add(new VisualElement(), "table-preview");
            // As high as a card is at the width of the side panel, which depends on the screen.
            preview.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (e.newRect.width != e.oldRect.width) preview.style.height = e.newRect.width * TableLayout.CardDepth / TableLayout.CardWidth;
            });
            _previewImage = preview.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "table-preview-image");
            _previewText = preview.Add(new Label(), "table-preview-text");
            _previewNotes = side.Add(new Label(), "table-preview-notes");

            _logPanel = side.Add(new VisualElement { name = "log-panel" }, "table-log");
            _logTitle = _logPanel.Add(new Label { name = "log-title" }, "note");
            _log = _logPanel.Add(new ScrollView(), "table-log-lines").Add(new Label { name = "log" }, "note");
            _logPanel.style.display = DisplayStyle.None;
            BuildStory(side);
            _status = side.Add(new Label { name = "status" }, "status");
            _prompt = side.Add(new Label { name = "prompt" }, "side-prompt");
            _choiceList = side.Add(new ScrollView { name = "choices" }, "table-choices");

            _time = side.Add(new VisualElement { name = "time" }, "time");
            _timeLeft = _time.Add(new VisualElement(), "time-left");
            _secondButton = side.Add(new Button(PressSecondButton) { name = "second-button" }, "plain-button");
            _secondButton.AddToClassList("second-button");
            _mainButton = side.Add(new Button(PressMainButton) { name = "main-button" }, "primary-button");
            _mainButton.AddToClassList("main-button");
            BuildActions(side);

            _match = new MatchMenu(_services, _setup, _local, KeepLobbySettings, _online, _art, StartGame, () => CanContinue, ShowTable, OpenSettings, OpenStyles, OpenMainMenu);
            root.Add(_match);
            _menu = new MainMenu(_match, _online, _art, () => CanContinue, new MainMenu.Actions
            {
                Continue = ShowTable, Play = () => OpenMatch(), Online = () => _onlinePanel.Open(), Decks = () => OpenMatch(isForDecks: true),
                Settings = OpenSettings, Styles = OpenStyles, Help = () => _help.Open(), LookForUpdate = _updater == null ? (Action)null : AskForUpdate
            }, CreateUpdateBar());
            root.Add(_menu);
            AddEndPanel(root);
            AddHelp(root);
            AddWhy();
            AddOnlinePanel(root);
            AddSettingsPanel(root);
            BuildQuestion();
            BuildChance();
        }
    }
}

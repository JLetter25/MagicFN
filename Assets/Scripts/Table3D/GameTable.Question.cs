using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Questions are in the middle of the table, because they were overlooked in the side panel. A few answers are buttons in a
    // box, and cards that do not lie open on the table are shown as pictures. The same box is for looking through a pile. What
    // is chosen on the table itself, such as a target, is said in the callout.
    public sealed partial class GameTable
    {
        /// <summary>More answers than this stand next to each other.</summary>
        private const int MostLines = 6;

        /// <summary>More answers than this stay in the side panel when cards on the table are chosen.</summary>
        private const int MostCalloutAnswers = 4;

        // The box with pictures. The widths fit .question-card and .question in GameQuestion.uss.
        private const int FewestColumns = 3;
        private const int MostColumns = 7;
        private const float PictureWidth = 188;
        private const float BoxFrame = 60;
        private const float WidestBox = 0.9f;

        private VisualElement _questionPlace;
        private VisualElement _questionBox;
        private Image _questionPicture;
        private Label _questionPictureText;
        private TableCard _questionSubject;
        private Label _questionTitle;
        private SymbolText _questionText;
        private SymbolText _questionReason;
        private ScrollView _questionCards;
        private ScrollView _questionAnswers;
        private VisualElement _questionButtons;
        private VisualElement _calloutAnswers;
        private readonly List<(TableCard Card, Image Picture, Label Name)> _questionPictures = new List<(TableCard, Image, Label)>();

        /// <summary>What the box and the callout now offer, so that they are only made anew when that changes.</summary>
        private string _shownAnswers;
        private string _shownCalloutAnswers;

        /// <summary>The question whose box was put aside to look at the table.</summary>
        private int? _hiddenQuestion;

        /// <summary>True while a question of yours is in the box.</summary>
        private bool IsAsking { get; set; }

        /// <summary>You choose attacks or blocks.</summary>
        private bool IsFighting => _game.Picks != null && _game.IsWaitingForYou;

        /// <summary>The callout asks you something, so it needs its place.</summary>
        private bool IsAskingOnTable => IsFighting || (_game.GetQuestion() is TableQuestion question && (question.Look == QuestionLook.OnTable || IsQuestionHidden));

        private void BuildQuestion()
        {
            _shownAnswers = _shownCalloutAnswers = null;
            _hiddenQuestion = null;
            IsAsking = false;
            var styles = Resources.Load<StyleSheet>("GameQuestion");
            // This covers the whole table to keep the box in its middle, whatever the size of the box.
            _questionPlace = _tableArea.Add(new VisualElement { name = "question-place" }, "question-place");
            _questionPlace.styleSheets.Add(styles);
            _questionPlace.style.display = DisplayStyle.None;
            _questionPlace.RegisterCallback<ClickEvent>(e =>
            {
                e.StopPropagation();
                if (e.target == _questionPlace && !IsAsking) ClosePile();
            });
            _questionBox = _questionPlace.Add(new VisualElement { name = "question" }, "question");
            _questionPicture = _questionBox.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "question-picture");
            _questionPictureText = _questionPicture.Add(new Label(), "question-card-face");
            _questionPicture.RegisterCallback<PointerEnterEvent>(_ => PointAt(null, _questionSubject));
            _questionPicture.RegisterCallback<PointerLeaveEvent>(_ => PointAt(null, null));
            var text = _questionBox.Add(new VisualElement(), "question-text");
            _questionTitle = text.Add(new Label(), "callout-title");
            _questionText = text.Add(new SymbolText { name = "question-prompt" }, "question-prompt");
            _questionReason = text.Add(new SymbolText { name = "question-reason" }, "question-reason");
            _questionCards = text.Add(new ScrollView { name = "question-cards" }, "question-cards");
            _questionAnswers = text.Add(new ScrollView { name = "question-answers" }, "question-answers");
            _questionButtons = text.Add(new VisualElement(), "question-buttons");

            _calloutAnswers = _calloutText.parent.Add(new VisualElement { name = "callout-answers" }, "callout-answers");
            _calloutAnswers.styleSheets.Add(styles);
        }

        private void ShowQuestion()
        {
            // It may follow from the coin that is still in the air.
            var question = _motion.Chance != null ? null : _game.GetQuestion();
            IsAsking = question != null && question.Look != QuestionLook.OnTable && !IsQuestionHidden;
            var pile = IsAsking ? null : FindOpenPile();
            var isShown = IsAsking || pile != null;
            if (!isShown) _questionPlace.style.display = DisplayStyle.None;
            // Around a question the table can still be used, for example to read a card.
            _questionPlace.pickingMode = pile != null ? PickingMode.Position : PickingMode.Ignore;
            if (!isShown)
            {
                IsNewContent(null, hasPictures: false);
                return;
            }
            // A card of the hand that was clicked just before would stay raised over the box.
            if (_pointedLabel != null && _questionPlace.style.display != DisplayStyle.Flex) PointAt(null, null);
            _questionPlace.style.display = DisplayStyle.Flex;
            PutOnTop(_questionPlace);
            if (pile != null) ShowPile(pile);
            else ShowQuestion(question);
            FitBox(pile != null || HasPictures(question));
            foreach (var (card, picture, label) in _questionPictures)
            {
                var image = _images.Get(card);
                picture.image = image;
                label.style.display = image == null ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>
        /// Labels of cards are added to the table later, and would lie over it and take its clicks. An element that is moved while
        /// the mouse button is down loses the click, so it is only done when needed.
        /// </summary>
        private void PutOnTop(VisualElement element)
        {
            for (var i = _tableArea.IndexOf(element) + 1; i < _tableArea.childCount; i++)
            {
                if (_tableArea[i].pickingMode == PickingMode.Ignore) continue;
                element.BringToFront();
                return;
            }
        }

        private bool IsQuestionHidden => _hiddenQuestion != null && _hiddenQuestion == _game.QuestionId;

        private void ShowQuestion(TableQuestion question)
        {
            var hasPictures = HasPictures(question);
            _questionSubject = hasPictures || question.Shown.Count == 0 ? null : question.Shown[0].Card;
            _questionPicture.style.display = _questionSubject == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (_questionSubject != null)
            {
                var image = _images.Get(_questionSubject);
                _questionPicture.image = image;
                _questionPictureText.text = DescribeFace(_questionSubject);
                _questionPictureText.style.display = image == null ? DisplayStyle.Flex : DisplayStyle.None;
            }
            // The answers say what they do themselves. Otherwise it helps to know what the number, for example, is for.
            var outcome = question.Others.Any(a => a.Details != null) ? "" : FindOutcome();
            ShowQuestionText("Your choice", _game.Prompt, string.Join("\n", new[] { outcome, _game.Explanation }.Where(t => t.Length > 0)));
            var main = _game.MainButton?.Text;
            if (!IsNewContent($"{_game.QuestionId}|{_game.YourDecision}|{main}|{string.Join("|", question.Cards.Concat(question.Others).Select(a => a.Text).Concat(question.Closed.Select(c => c.Text + c.Problem)))}", hasPictures)) return;

            if (question.Look == QuestionLook.Answers && hasPictures)
            {
                foreach (var shown in question.Shown) AddShownCard(shown).EnableInClassList("question-card--asked", shown.IsAsked);
            }
            // Lands are the ones that are there most often and matter least.
            var hasSeveralOwners = question.Cards.Select(a => _game.GetCard(a).SeatId).Distinct().Count() > 1;
            foreach (var same in question.Cards.GroupBy(a => (a.Text, _game.GetCard(a).SeatId)).OrderBy(g => IsLand(_game.GetCard(g.First()))))
            {
                var answer = same.First();
                var tile = AddPicture(_game.GetCard(answer), same.Count());
                tile.AddToClassList("question-card--usable");
                tile.Add(new Label(answer.Text), "question-card-text");
                if (hasSeveralOwners) tile.Add(new Label(same.Key.SeatId == TableGame.You ? "yours" : NameOf(same.Key.SeatId)), "question-card-text");
                tile.RegisterCallback<ClickEvent>(_ => Submit(answer));
            }
            // What cannot be chosen comes after what can.
            if (question.Look == QuestionLook.Pictures) foreach (var shown in question.Shown) AddShownCard(shown).AddToClassList("question-card--seen");
            foreach (var answer in question.Others.Where(a => a.Details != null)) _questionAnswers.Add(CreateAnswer(answer));
            foreach (var closed in question.Closed) _questionAnswers.Add(new ActionRow(closed, _local.ExplainsWords, null));
            foreach (var answer in question.Others.Where(a => a.Details == null)) _questionAnswers.Add(CreateAnswer(answer));
            _questionAnswers.EnableInClassList("question-answers--many", question.Others.Count > MostLines);
            if (main != null) _questionButtons.Add(new Button(PressMainButton) { text = main }, "primary-button");
            if (_game.QuestionId is int id)
            {
                _questionButtons.Add(new Button(() =>
                {
                    _hiddenQuestion = id;
                    Refresh();
                }) { text = "Look at the Table", name = "hide-question" }, "quiet-button");
            }
        }

        /// <summary>Several cards stand in a row, and a single one that the question is about beside the text.</summary>
        private static bool HasPictures(TableQuestion question) => question.Look == QuestionLook.Pictures || question.Shown.Count > 1;

        /// <summary>A card to look at, which is not an answer.</summary>
        private VisualElement AddShownCard(ShownCard shown)
        {
            var tile = AddPicture(shown.Card, 1);
            if (shown.Note.Length > 0) tile.Add(new Label(shown.Note), "question-card-text").AddToClassList("question-card-note");
            return tile;
        }

        private static string DescribeFace(TableCard card) => $"{card.Name}  {card.ManaCost}\n{card.TypeLine}\n\n{card.Text}";

        /// <summary>The box is as wide as its cards need, but leaves room for the text above them.</summary>
        private void FitBox(bool hasPictures)
        {
            if (!hasPictures)
            {
                _questionBox.style.width = StyleKeyword.Null;
                return;
            }
            var width = _tableArea.layout.width;
            var most = float.IsNaN(width) || width <= 0 ? MostColumns : Mathf.Clamp(Mathf.FloorToInt((width * WidestBox - BoxFrame) / PictureWidth), FewestColumns, MostColumns);
            _questionBox.style.width = Mathf.Clamp(_questionPictures.Count, FewestColumns, most) * PictureWidth + BoxFrame;
        }

        private static bool IsLand(TableCard card) => card.TypeLine.Contains("Land");

        private void ShowQuestionText(string title, string prompt, string reason)
        {
            _questionTitle.text = title;
            _questionText.text = prompt;
            _questionReason.text = reason;
            _questionReason.style.display = reason.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Empties the box when something else belongs into it.</summary>
        private bool IsNewContent(string content, bool hasPictures)
        {
            if (content == _shownAnswers) return false;
            _shownAnswers = content;
            if (_pointedLabel == null && _questionPictures.Any(p => p.Card == _pointedCard)) _pointedCard = null; // It goes away without the mouse leaving it.
            _questionPictures.Clear();
            _questionCards.Clear();
            _questionAnswers.Clear();
            _questionButtons.Clear();
            _questionCards.scrollOffset = _questionAnswers.scrollOffset = Vector2.zero;
            _questionCards.style.display = hasPictures ? DisplayStyle.Flex : DisplayStyle.None;
            _questionBox.EnableInClassList("question--cards", hasPictures);
            return true;
        }

        private VisualElement AddPicture(TableCard card, int count)
        {
            var tile = _questionCards.Add(new VisualElement(), "question-card");
            var picture = tile.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "question-card-picture");
            var text = picture.Add(new Label(DescribeFace(card)), "question-card-face");
            if (count > 1) picture.Add(new Label("x" + count), "question-card-count");
            tile.RegisterCallback<PointerEnterEvent>(_ => PointAt(null, card));
            tile.RegisterCallback<PointerLeaveEvent>(_ => PointAt(null, null));
            _questionPictures.Add((card, picture, text));
            return tile;
        }

        // ---------------------------------------------------------------- Looking through a pile

        /// <summary>The graveyard, exile or open hand that is being looked at, as it is now.</summary>
        private TableCard FindOpenPile() => _selected == null || !IsPile(_selected) ? null : _shownView.Seats[_selected.SeatId].FindPile(_selected.Zone);

        private void ClosePile()
        {
            _selected = null;
            Refresh();
        }

        private void ShowPile(TableCard pile)
        {
            var cards = _game.GetCards(pile);
            _questionPicture.style.display = DisplayStyle.None;
            var (title, text, help) = _shownView.Seats[pile.SeatId].DescribePile(pile.Zone, pile.SeatId == TableGame.You);
            ShowQuestionText(title, text, help);
            var plays = cards.Select(c => _game.GetActions(c).Concat(_game.GetManaActions(c)).ToList()).ToList();
            if (!IsNewContent($"{pile.SeatId}|{pile.Zone}|{string.Join("|", cards.Select((c, i) => $"{c.CardIds[0]}{string.Join("/", plays[i].Select(a => a.Text))}"))}", hasPictures: true)) return;
            for (var i = 0; i < cards.Count; i++)
            {
                var tile = AddPicture(cards[i], 1);
                foreach (var play in plays[i]) tile.Add(CreateAnswer(play));
            }
            _questionButtons.Add(new Button(ClosePile) { text = "Close", name = "close-pile" }, "primary-button");
        }

        // ---------------------------------------------------------------- What is chosen on the table

        /// <summary>Says in the callout what to select on the table, and has the other answers there.</summary>
        /// <returns>False when nothing is asked, or when the box asks it.</returns>
        private bool ShowQuestionInCallout()
        {
            var question = _game.GetQuestion();
            var isFight = IsFighting;
            var isShown = IsAskingOnTable;
            var offers = new List<(string Text, System.Action Click, bool IsQuiet)>();
            if (isShown && question != null)
            {
                if (question.Look != QuestionLook.OnTable) offers.Add((question.Look == QuestionLook.Pictures ? "Show the Cards" : "Show the Answers", ShowHiddenQuestion, false));
                else
                {
                    // Players are selected on the table. Taking it back always has to be at hand.
                    var answers = question.Others.Where(a => a.PlayerId == null).ToList();
                    if (answers.Count > MostCalloutAnswers) answers.RemoveAll(a => !a.IsQuiet);
                    offers.AddRange(answers.Select(a => (a.Text, (System.Action)(() => Submit(a)), a.IsQuiet)));
                }
            }
            var key = $"{_game.QuestionId}|{string.Join("|", offers.Select(o => o.Text))}";
            if (key != _shownCalloutAnswers)
            {
                _shownCalloutAnswers = key;
                _calloutAnswers.Clear();
                foreach (var (text, click, isQuiet) in offers) _calloutAnswers.Add(new Button(click) { text = ManaCostView.ToReadable(text) }, "plain-button").EnableInClassList("danger", isQuiet);
            }
            _calloutAnswers.style.display = offers.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _callout.EnableInClassList("callout--asking", isShown);
            if (!isShown) return false;
            if (_questionPlace.style.display == DisplayStyle.None) PutOnTop(_callout);
            ShowPicture(_calloutPicture, TableGame.You);
            _calloutTitle.text = !isFight ? "Your choice" : _game.Picks.IsAttack ? "Your attack" : "Your blocks";
            _calloutText.text = _game.Prompt;
            _calloutWaiting.style.display = DisplayStyle.None;
            _callout.tooltip = _game.Explanation;
            return true;
        }

        private void ShowHiddenQuestion()
        {
            _hiddenQuestion = null;
            Refresh();
        }
    }
}

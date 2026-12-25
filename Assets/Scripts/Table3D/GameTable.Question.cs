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
    // A question with a few answers is also in the middle of the table, because it was overlooked in the side panel.
    // One about a hidden card, as for scry and surveil, shows the card.
    public sealed partial class GameTable
    {
        private const int MostAnswers = 5;

        private VisualElement _questionPanel;
        private Image _questionPicture;
        private Label _questionText;
        private Label _questionReason;
        private VisualElement _questionAnswers;

        /// <summary>What the answers now say, so that they are only made anew when they change.</summary>
        private string _shownAnswers;

        private bool IsAsking => _questionPanel.style.display == DisplayStyle.Flex;

        private void BuildQuestion()
        {
            _shownAnswers = null;
            _questionPanel = _tableArea.Add(new VisualElement { name = "question" }, "question");
            _questionPanel.styleSheets.Add(Resources.Load<StyleSheet>("GameQuestion"));
            _questionPanel.style.display = DisplayStyle.None;
            _questionPicture = _questionPanel.Add(new Image { scaleMode = ScaleMode.ScaleToFit }, "question-picture");
            var text = _questionPanel.Add(new VisualElement(), "question-text");
            text.Add(new Label("Your choice"), "callout-title");
            _questionText = text.Add(new Label { name = "question-prompt" }, "question-prompt");
            _questionReason = text.Add(new Label { name = "question-reason" }, "question-reason");
            _questionAnswers = text.Add(new VisualElement(), "question-answers");
            // Its size is only known after it was shown.
            _questionPanel.RegisterCallback<GeometryChangedEvent>(_ => PlaceQuestion());
        }

        private void ShowQuestion()
        {
            var answers = _game.YourDecision == DecisionType.Choice ? _game.GetActions() : new List<TableAction>();
            var subject = _game.GetTopOfStack();
            // Cards are chosen on the table or in the side panel, where there is room for their names.
            var isShown = subject != null && answers.Count > 0 && answers.Count <= MostAnswers && answers.All(a => _game.GetCard(a) == null);
            _questionPanel.style.display = isShown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!isShown)
            {
                _shownAnswers = null;
                return;
            }
            var picture = subject.Zone == ZoneType.Library ? _images.Get(subject) : null;
            _questionPicture.image = picture;
            _questionPicture.style.display = picture == null ? DisplayStyle.None : DisplayStyle.Flex;
            _questionText.text = _game.Prompt;
            _questionReason.text = _game.Explanation;
            _questionReason.style.display = _questionReason.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            var shown = $"{_game.QuestionId}\n{string.Join("\n", answers.Select(a => a.Text))}";
            if (shown == _shownAnswers) return;
            _shownAnswers = shown;
            _questionAnswers.Clear();
            foreach (var answer in answers) _questionAnswers.Add(new Button(() => Submit(answer)) { text = answer.Text }, "plain-button");
        }

        private void PlaceQuestion()
        {
            if (!IsAsking || float.IsNaN(_questionPanel.layout.height)) return;
            _questionPanel.style.left = (_tableArea.layout.width - _questionPanel.layout.width) / 2;
            _questionPanel.style.top = Mathf.Max(0, (_tableArea.layout.height - _questionPanel.layout.height) / 2);
        }
    }
}

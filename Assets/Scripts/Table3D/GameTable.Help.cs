using System.Linq;
using Commander.Client;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // Help while playing: the page about how to play, what the words on a card mean, the keys for the buttons, and the
    // switch for stopping at every step.
    public sealed partial class GameTable
    {
        private const string HelpSeenKey = "Commander.HelpSeen";

        /// <summary>How long the mouse rests on a card before its words are explained, in seconds.</summary>
        private const float WordHelpDelay = 0.4f;
        private const int MostWords = 4;
        private const float WordHelpMargin = 10;

        /// <summary>The same as in HelpPanel.uss.</summary>
        private const float WordHelpWidth = 300;

        /// <summary>A button that has just become another one ignores clicks for so long, so that a double click does not do two things.</summary>
        private const float ButtonGuard = 0.35f;

        private HelpPanel _help;
        private StatsPanel _stats;
        private Label _wordHelp;
        private Button _everyStep;
        private TableCard _explainedCard;
        private float _explainAt;
        private string _mainText = "";
        private float _mainTextSince;

        /// <summary>A window covers the table, so keys and clicks are not for the game.</summary>
        private bool IsWindowOpen => _settings.IsOpen || _help.IsOpen || _stats.IsOpen;

        private void AddHelp(VisualElement root)
        {
            _help = new HelpPanel();
            root.Add(_help);
            _stats = new StatsPanel();
            root.Add(_stats);

            _wordHelp = _tableArea.Add(new Label { name = "word-help", pickingMode = PickingMode.Ignore }, "word-help");
            _wordHelp.styleSheets.Add(Resources.Load<StyleSheet>(HelpPanel.StyleSheetResource));
            _wordHelp.style.display = DisplayStyle.None;
            _explainedCard = null;
            _mainText = "";

            _turnBar.Insert(_turnBar.IndexOf(_logButton), new Button(_help.Open) { text = "Help (H)", name = "open-help" });
            _turnBar.Q<Button>("open-help").AddToClassList("quiet-button");
            _turnBar.Insert(_turnBar.IndexOf(_logButton), new Button(OpenStats) { text = "Stats (S)", name = "open-stats", tooltip = "What everybody did in numbers, in a turn and in the whole game." });
            _turnBar.Q<Button>("open-stats").AddToClassList("quiet-button");
            // Only there while it is on, so that nobody wonders why the game stops so often.
            _everyStep = new Button(ToggleEveryStep) { text = "Every step (E)", name = "every-step", tooltip = "The game stops at every step in which you can do something." };
            _everyStep.AddToClassList("view");
            _everyStep.AddToClassList("view--on");
            _turnBar.Insert(_turnBar.IndexOf(_logButton), _everyStep);
            ShowEveryStep();

            // Space is for the large button, and not for whichever button was clicked last.
            _columns.RegisterCallback<NavigationSubmitEvent>(e => e.StopImmediatePropagation(), TrickleDown.TrickleDown);
        }

        /// <summary>The first game ever begins with the page about how to play.</summary>
        private void ShowHelpOnce()
        {
            if (PlayerPrefs.GetInt(HelpSeenKey) != 0) return;
            PlayerPrefs.SetInt(HelpSeenKey, 1);
            _help.Open();
        }

        private void OpenStats() => _stats.Open(_game.GetStats(), NameOf);

        private void ToggleEveryStep()
        {
            _local.StopsEverywhere = !_local.StopsEverywhere;
            ApplyLocalSettings();
            SetStatus(_local.StopsEverywhere ? "The game now stops at every step in which you can do something." : "The game goes on by itself again.");
        }

        private void ShowEveryStep()
        {
            if (_everyStep != null) _everyStep.style.display = _local.StopsEverywhere ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---------------------------------------------------------------- The buttons

        /// <summary>What the large button says, or null without one. When the game is over it goes back to the menu.</summary>
        private string MainButtonText => _game.IsOver ? "Back to Menu" : _game.MainButton?.Text;

        /// <summary>Remembers when the large button became another one.</summary>
        private void WatchMainButton()
        {
            var text = MainButtonText ?? "";
            if (text == _mainText) return;
            _mainText = text;
            _mainTextSince = Time.unscaledTime;
        }

        private void PressMainButton()
        {
            if (_mainText.Length == 0 || Time.unscaledTime - _mainTextSince < ButtonGuard) return;
            if (_game.IsOver) OpenMenu();
            else Do(() => _game.MainButton?.Press() ?? default);
        }

        private void PressSecondButton() => Do(() => _game.SecondButton?.Press() ?? default);

        /// <summary>Stops the time to respond, and never does what else the second button may say, such as ending the turn.</summary>
        private void StopTime()
        {
            if (_game.IsResponding) Do(_game.Hold);
        }

        /// <summary>A button that is clicked takes the keys with it when it disappears, and so does a window that closes.</summary>
        private void KeepKeysWorking()
        {
            if (Mouse.current?.leftButton.isPressed == true || _columns.focusController?.focusedElement == _columns) return;
            _columns.Focus();
        }

        private void PressMainButtonWithSpace()
        {
            if (!_endPanel.IsOpen && Keyboard.current?.spaceKey.wasPressedThisFrame == true) PressMainButton();
        }

        // ---------------------------------------------------------------- Words

        /// <summary>Explains the card under the mouse, and why you cannot play it, after a moment.</summary>
        private void ShowWordHelp()
        {
            var card = _pointedLabel?.Card ?? _pointedCard;
            if (card != _explainedCard)
            {
                // The table makes new cards whenever something happens. It is still the same one then.
                var isSame = card?.IsFaceUp == true && _explainedCard?.IsFaceUp == true && card.CardIds[0] == _explainedCard.CardIds[0];
                _explainedCard = card;
                if (!isSame) _wordHelp.style.display = DisplayStyle.None;
                _explainAt = isSame ? Time.unscaledTime : Time.unscaledTime + WordHelpDelay;
            }
            if (Time.unscaledTime < _explainAt) return;
            _explainAt = float.MaxValue;

            // The list beside the card explains it already, and is in the same place.
            if (IsCardMenuOpen && card?.CardIds.Contains(_selected.CardIds[0]) == true) card = null;
            var lines = card == null || !_local.ExplainsWords ? Enumerable.Empty<string>() : WordHelp.Explain(card, MostWords);
            if (card != null && _game.ExplainWhyNotPlay(card) is string reason) lines = new[] { reason }.Concat(lines);
            var text = string.Join("\n", lines);
            _wordHelp.text = text;
            _wordHelp.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (text.Length == 0) return;
            _wordHelp.BringToFront();
            if (_pointedLabel != null && (card.Zone == ZoneType.Hand || (card.Zone == ZoneType.Command && card.SeatId == _game.NearSeat)))
            {
                // Right above your own cards, where you are looking.
                var table = _tableArea.worldBound;
                var place = _pointedLabel.Face.worldBound; // Where it is drawn, because a raised card is higher than its place.
                _wordHelp.style.left = Mathf.Clamp(place.center.x - table.x - WordHelpWidth / 2, WordHelpMargin, Mathf.Max(WordHelpMargin, table.width - WordHelpWidth - WordHelpMargin));
                _wordHelp.style.right = StyleKeyword.Auto;
                _wordHelp.style.top = StyleKeyword.Auto;
                _wordHelp.style.bottom = table.yMax - place.y + WordHelpMargin;
                return;
            }
            _wordHelp.style.top = WordHelpMargin;
            _wordHelp.style.bottom = StyleKeyword.Auto;
            // Next to the large card, or on the other side when that would cover the card itself.
            var isRight = _pointedLabel == null || _pointedLabel.Root.worldBound.center.x < _tableArea.worldBound.center.x;
            _wordHelp.style.right = isRight ? WordHelpMargin : StyleKeyword.Auto;
            _wordHelp.style.left = isRight ? StyleKeyword.Auto : (StyleLength)WordHelpMargin;
        }
    }
}

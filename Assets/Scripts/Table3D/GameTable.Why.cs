using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>Tells what the game waits for and why, and why a card is not what is printed on it.</summary>
    public sealed partial class GameTable
    {
        private const string WhyStyleSheet = "WhyPanel";

        private Label _promptReason;
        private ScrollView _cardReasons;
        private Label _calloutWaiting;
        private IReadOnlyList<string> _shownReasons;

        private void AddWhy()
        {
            _root.styleSheets.Add(Resources.Load<StyleSheet>(WhyStyleSheet));

            _promptReason = new Label { name = "prompt-reason" };
            _promptReason.AddToClassList("prompt-reason");
            _prompt.parent.Insert(_prompt.parent.IndexOf(_prompt) + 1, _promptReason);

            _cardReasons = new ScrollView { name = "card-reasons" };
            _cardReasons.AddToClassList("card-reasons");
            _previewNotes.parent.Insert(_previewNotes.parent.IndexOf(_previewNotes) + 1, _cardReasons);
            _shownReasons = null;

            _calloutWaiting = _calloutText.parent.Add(new Label { pickingMode = PickingMode.Ignore }, "callout-text");
            _calloutWaiting.AddToClassList("callout-waiting");
        }

        private void ShowPromptReason()
        {
            var text = IsAsking ? "" : _game.Explanation;
            _promptReason.text = text;
            _promptReason.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Under the large card.</summary>
        private void ShowCardReasons(TableCard card)
        {
            var reasons = card?.Reasons ?? new string[0];
            if (_shownReasons != null && _shownReasons.SequenceEqual(reasons)) return;
            _shownReasons = reasons;
            _cardReasons.Clear();
            foreach (var reason in reasons) _cardReasons.Add(new Label(reason), "card-reason");
            _cardReasons.style.display = reasons.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>The numbers are green or red when they are not those on the card.</summary>
        private static void ShowStatsTrend(CardLabel label)
        {
            label.Stats.EnableInClassList("table-card-stats--up", label.Card.StatsTrend > 0);
            label.Stats.EnableInClassList("table-card-stats--down", label.Card.StatsTrend < 0);
        }

        /// <summary>In the middle of the table, where everybody looks: what is about to happen, and whom that waits for.</summary>
        /// <returns>False when there is nothing to show.</returns>
        private bool ShowWaiting(bool hasStack)
        {
            var waiting = _game.WaitingFor;
            _calloutWaiting.style.display = hasStack && waiting != null ? DisplayStyle.Flex : DisplayStyle.None;
            _calloutWaiting.text = waiting ?? "";
            if (hasStack) return true;
            // Whoever is just playing their own turn is named at the top already.
            var decider = _shownView.Seats.FirstOrDefault(s => s.IsDeciding);
            if (waiting == null || decider == null || decider.IsActive) return false;
            ShowPicture(_calloutPicture, decider.PlayerId);
            _calloutTitle.text = $"Waiting for {NameOf(decider.PlayerId)}";
            _calloutText.text = waiting;
            _callout.tooltip = waiting;
            return true;
        }

        private bool IsWaitedFor(int playerId) => _shownView.Seats[playerId].IsDeciding && (playerId == TableGame.You ? _game.IsWaitingForYou : _game.WaitingFor != null);
    }
}

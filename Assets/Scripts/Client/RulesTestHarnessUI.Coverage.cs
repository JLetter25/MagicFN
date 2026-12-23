using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Cards;
using Commander.Core.Engine;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    // The panel that says which cards of a deck the engine can really play.
    public sealed partial class RulesTestHarnessUI
    {
        private readonly List<DeckCoverageReport> _reports = new List<DeckCoverageReport>();
        private VisualElement _coverageView;
        private ScrollView _coverageList;

        private void BuildCoverageView(VisualElement root)
        {
            _coverageView = root.Add(new VisualElement { name = "coverage-view" }, "coverage");
            var buttons = _coverageView.Add(new VisualElement(), "toolbar");
            buttons.Add(new Button(() => ShowView(isCoverage: false)) { text = "Back to the Game", name = "coverage-close" }, "primary-button");
            buttons.Add(new Button(CopyCoverage) { text = "Copy as Text", name = "coverage-copy" }, "plain-button").AddToClassList("coverage-button");
            _coverageView.Add(new Label("Full: every line of rules text works. Partial: some lines work, and the ones listed here do nothing. " +
                "Unimplemented: no line works. Commanders and mainboard are counted by copies."), "coverage-help");
            _coverageList = _coverageView.Add(new ScrollView { name = "coverage-list" }, "coverage-list");
            ShowView(isCoverage: false);
        }

        private void ShowView(bool isCoverage)
        {
            _coverageView.style.display = isCoverage ? DisplayStyle.Flex : DisplayStyle.None;
            if (_gameView != null) _gameView.style.display = isCoverage ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private async void CheckCoverage() => await LoadAsync(LoadCoverageAsync);

        /// <summary>For the pasted decks, or for the mock decks if there are none. A running game is not affected.</summary>
        private async Task<string> LoadCoverageAsync(CancellationToken token)
        {
            var links = ReadLinks();
            var reports = new List<DeckCoverageReport>();
            for (var i = 0; i < links.Length; i++)
            {
                SetStatus($"Checking deck {i + 1} of {links.Length}...");
                var (deck, cards) = await LoadDeckAsync(links[i], token);
                reports.Add(DeckCoverageReport.Create(deck, cards));
            }
            if (links.Length == 0)
            {
                reports.AddRange(MockDecks.CreateSeats(players).Select(s => DeckCoverageReport.Create(s.Name + "'s mock deck", s.Commanders.Concat(s.Library))));
            }

            _reports.Clear();
            _reports.AddRange(reports);
            _coverageList.Clear();
            foreach (var report in _reports) ShowReport(report);
            _coverageList.scrollOffset = Vector2.zero;
            ShowView(isCoverage: true);
            return links.Length == 0 ? "Paste a deck link into the field above to check that deck." : "";
        }

        private void ShowReport(DeckCoverageReport report)
        {
            _coverageList.Add(new Label(report.DeckName), "turn");
            _coverageList.Add(new Label(report.Summary), "coverage-summary");
            foreach (var level in new[] { CoverageLevel.Unimplemented, CoverageLevel.Partial })
            {
                var cards = report.Cards.Where(c => c.Level == level).OrderBy(c => c.Name).ToList();
                if (cards.Count > 0) _coverageList.Add(new Label($"{level} ({cards.Sum(c => c.Quantity)})"), "side-title");
                foreach (var card in cards)
                {
                    _coverageList.Add(new Label(card.Quantity == 1 ? card.Name : $"{card.Quantity} x {card.Name}"), "coverage-card");
                    foreach (var line in card.UnimplementedLines) _coverageList.Add(new Label(line), "coverage-line");
                }
            }
            if (report.UnknownCards.Count > 0) _coverageList.Add(new Label("No card data: " + string.Join(", ", report.UnknownCards)), "coverage-line");
        }

        private void CopyCoverage()
        {
            GUIUtility.systemCopyBuffer = string.Join("\n\n", _reports.Select(r => r.ToText()));
            SetStatus("The report is in the clipboard.");
        }
    }
}

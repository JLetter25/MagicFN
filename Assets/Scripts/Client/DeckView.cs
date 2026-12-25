using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>
    /// A look into one deck: its commander, whether it is legal, how much of it the game can play, and all its
    /// cards with a preview of the selected one.
    /// </summary>
    internal sealed class DeckView : VisualElement, IDisposable
    {
        private const string StyleSheetResource = "DeckView";

        private readonly List<Row> _rows = new List<Row>();
        private readonly Label _deckName;
        private readonly Label _commanders;
        private readonly Label _counts;
        private readonly Label _verdict;
        private readonly Label _coverage;
        private readonly ScrollView _issues;
        private readonly ListView _cardList;
        private readonly CardPreview _preview;

        private readonly struct Row
        {
            public Row(CardEntry entry, CardDefinition card, bool isCommander)
            {
                Entry = entry;
                Card = card;
                IsCommander = isCommander;
            }

            public CardEntry Entry { get; }
            /// <summary>Null when the card could not be found.</summary>
            public CardDefinition Card { get; }
            public bool IsCommander { get; }
        }

        public DeckView(ScryfallClient scryfall)
        {
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("columns");
            var deckColumn = this.Add(new VisualElement(), "deck-column");
            _deckName = deckColumn.Add(new Label(), "deck-name");
            _commanders = deckColumn.Add(new Label(), "deck-detail");
            _counts = deckColumn.Add(new Label(), "deck-detail");
            _coverage = deckColumn.Add(new Label { name = "coverage" }, "deck-detail");
            _verdict = deckColumn.Add(new Label { name = "verdict" }, "verdict");
            _issues = deckColumn.Add(new ScrollView(), "issues");
            _cardList = deckColumn.Add(new ListView(_rows, 28, MakeRow, BindRow)
            {
                name = "card-list",
                selectionType = SelectionType.Single,
                makeNoneElement = MakeEmptyMessage
            }, "card-list");
            _preview = new CardPreview(scryfall);
            Add(_preview);
            _cardList.selectedIndicesChanged += indices =>
            {
                var index = indices.DefaultIfEmpty(-1).First();
                if (index >= 0 && index < _rows.Count) _preview.Show(_rows[index].Entry.Name, _rows[index].Card);
            };
        }

        public void ShowNothing()
        {
            _rows.Clear();
            _cardList.ClearSelection();
            _cardList.RefreshItems();
            _issues.Clear();
            _deckName.text = "";
            _commanders.text = "";
            _counts.text = "";
            _coverage.text = "";
            _verdict.text = "";
            _verdict.RemoveFromClassList("verdict--pass");
            _verdict.RemoveFromClassList("verdict--fail");
            _preview.ShowNothing();
        }

        /// <summary>Shows the deck with its commander selected.</summary>
        public void Show(DeckList deck, CardResolveResult result)
        {
            ShowNothing();
            _deckName.text = deck.Name;
            _commanders.text = "Commander: " +
                (deck.Commanders.Count == 0 ? "none" : string.Join(" + ", deck.Commanders.Select(c => c.Name)));

            var excluded = deck.Excluded.GroupBy(x => x.Reason)
                .Select(g => $"{g.Sum(x => x.Entry.Quantity)} {g.Key}").ToList();
            _counts.text = $"{deck.TotalCards} cards" +
                (excluded.Count == 0 ? "" : $"  (left out: {string.Join(", ", excluded)})");

            var coverage = DeckCoverageReport.Create(deck, result.Cards);
            _coverage.text = $"In the game: {coverage.Full} cards work fully, {coverage.Partial} partly, {coverage.Unimplemented} not yet";

            var report = CommanderValidator.Validate(deck, result.Cards);
            var errors = report.Errors.Count();
            var warnings = report.Warnings.Count() + deck.ImportWarnings.Count + result.Warnings.Count;
            _verdict.text = (report.IsValid ? "Legal Commander deck" : $"Not a legal Commander deck, {errors} error(s)") +
                (warnings == 0 ? "" : $", {warnings} warning(s)");
            _verdict.AddToClassList(report.IsValid ? "verdict--pass" : "verdict--fail");

            foreach (var issue in report.Issues) AddIssue(issue.Message, issue.Severity == ValidationSeverity.Error);
            foreach (var warning in deck.ImportWarnings.Concat(result.Warnings)) AddIssue(warning, isError: false);

            _rows.AddRange(ToRows(deck.Commanders, result, true));
            _rows.AddRange(ToRows(deck.Mainboard, result, false).OrderBy(r => r.Entry.Name, StringComparer.OrdinalIgnoreCase));
            _cardList.RefreshItems();
            if (_rows.Count > 0) _cardList.SetSelection(0);
        }

        public void Dispose() => _preview.Dispose();

        private static IEnumerable<Row> ToRows(IEnumerable<CardEntry> entries, CardResolveResult result, bool isCommander) =>
            entries.Select(e => new Row(e, result.Cards.TryGetValue(e.LookupKey, out var card) ? card : null, isCommander));

        private void AddIssue(string message, bool isError) =>
            _issues.Add(new Label((isError ? "Error: " : "Warning: ") + message), isError ? "issue--error" : "issue--warning");

        private static VisualElement MakeEmptyMessage()
        {
            var label = new Label("No deck loaded.");
            label.AddToClassList("list-empty");
            return label;
        }

        private static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.AddToClassList("row");
            foreach (var part in new[] { "quantity", "name", "type" })
            {
                row.Add(new Label { name = part }, "row-" + part);
            }
            row.Add(new ManaCostView { name = "cost" }, "row-cost");
            return row;
        }

        private void BindRow(VisualElement element, int index)
        {
            var row = _rows[index];
            element.EnableInClassList("row--commander", row.IsCommander);
            element.EnableInClassList("row--missing", row.Card == null);
            element.Q<Label>("quantity").text = row.Entry.Quantity.ToString();
            element.Q<Label>("name").text = row.Entry.Name;
            element.Q<Label>("type").text = row.Card?.FrontTypeLine ?? "Not found";
            element.Q<ManaCostView>("cost").Show(row.Card?.ManaCost);
        }
    }
}

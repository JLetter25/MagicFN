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
        /// <summary>A name with more letters than this is written smaller.</summary>
        private const int LongName = 36;

        private readonly Label _deckName;
        private readonly VisualElement _header;
        private readonly VisualElement _art;
        private readonly Label _artist;
        private readonly ManaCostView _colors;
        private readonly Label _commanders;
        private readonly Label _counts;
        private readonly Label _verdict;
        private readonly Label _coverage;
        private readonly ScrollView _issues;
        private readonly ListView _cardList;
        private readonly CardPreview _preview;
        private readonly CardArt _pictures;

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
            _pictures = new CardArt(scryfall);
            _header = deckColumn.Add(new VisualElement(), "deck-header");
            var picture = _header.Add(new VisualElement(), "deck-picture");
            _art = picture.Add(new VisualElement { name = "deck-art" }, "art");
            _art.AddToClassList("deck-art");
            _artist = picture.Add(new Label(), "art-credit");
            var facts = _header.Add(new VisualElement(), "deck-facts");
            var title = facts.Add(new VisualElement(), "deck-title");
            _deckName = title.Add(new Label(), "deck-name");
            _colors = title.Add(new ManaCostView(), "deck-colors");
            _commanders = facts.Add(new Label(), "deck-detail");
            var chips = facts.Add(new VisualElement(), "deck-chips");
            _verdict = chips.Add(new Label { name = "verdict" }, "chip");
            _coverage = chips.Add(new Label { name = "coverage" }, "chip");
            _counts = chips.Add(new Label(), "chip");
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
            _header.style.visibility = Visibility.Hidden;
            _pictures.Show(_art, null);
            _artist.text = "";
            _colors.Show("");
        }

        /// <summary>Shows the deck with its commander selected.</summary>
        public void Show(DeckList deck, CardResolveResult result)
        {
            ShowNothing();
            _header.style.visibility = Visibility.Visible;
            _deckName.text = deck.Name;
            _deckName.EnableInClassList("deck-name--long", deck.Name.Length > LongName);
            _commanders.text = deck.Commanders.Count == 0 ? "No commander" : string.Join(" + ", deck.Commanders.Select(c => c.Name));
            var commanders = deck.Commanders.Select(c => result.Cards.TryGetValue(c.LookupKey, out var card) ? card : null).Where(c => c != null).ToList();
            _pictures.Show(_art, commanders.FirstOrDefault());
            _artist.text = GetCredit(commanders.FirstOrDefault());
            _colors.Show(GetColors(commanders));

            var excluded = deck.Excluded.GroupBy(x => x.Reason)
                .Select(g => $"{g.Sum(x => x.Entry.Quantity)} {g.Key}").ToList();
            _counts.text = $"{deck.TotalCards} cards" +
                (excluded.Count == 0 ? "" : $"  (left out: {string.Join(", ", excluded)})");

            var coverage = DeckCoverageReport.Create(deck, result.Cards);
            var isComplete = coverage.Partial + coverage.Unimplemented == 0;
            _coverage.text = isComplete ? "Every card works" : $"{coverage.Full} cards work fully, {coverage.Partial} partly, {coverage.Unimplemented} not yet";
            _coverage.EnableInClassList("verdict--pass", isComplete);
            _coverage.EnableInClassList("verdict--warning", !isComplete);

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

        public void Dispose()
        {
            _preview.Dispose();
            _pictures.Dispose();
        }

        /// <summary>The artist, for a place that shows the art without its frame.</summary>
        public static string GetCredit(CardDefinition card) => string.IsNullOrEmpty(card?.Artist) || card.GetImageUris()?.ArtCrop == null ? "" : "Art: " + card.Artist;

        /// <summary>The colors of a deck with these commanders, as mana symbols.</summary>
        public static string GetColors(IReadOnlyCollection<CardDefinition> commanders)
        {
            var colors = "WUBRG".Where(color => commanders.Any(c => c.ColorIdentity.Contains(color.ToString()))).Select(color => $"{{{color}}}").ToList();
            return colors.Count > 0 || commanders.Count == 0 ? string.Concat(colors) : "{C}";
        }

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

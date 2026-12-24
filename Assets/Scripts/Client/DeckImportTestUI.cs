using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>
    /// Step 1 test screen: loads an Archidekt deck, looks its cards up, validates it, and previews cards.
    /// Play Game opens the rules screen with the decks loaded here.
    /// Add it to an empty GameObject and press Play; it builds its whole interface itself.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Commander/Deck Import Test UI")]
    public sealed class DeckImportTestUI : MonoBehaviour
    {
        private const string StyleSheetResource = "DeckImportTestUI";

        [SerializeField, Tooltip("Deck link or ID that is filled in when the screen opens.")]
        private string initialDeck = "https://archidekt.com/decks/26484365";

        private DeckServices _services;
        private CancellationTokenSource _loadCancellation;
        private CancellationTokenSource _previewCancellation;

        private readonly List<Row> _rows = new List<Row>();

        /// <summary>The last decks loaded, oldest first: one per seat of the next game.</summary>
        private readonly List<LoadedDeck> _gameDecks = new List<LoadedDeck>();
        private CardDefinition _previewCard;
        private int _previewFace;
        private Texture2D _previewTexture;

        private TextField _deckField;
        private Toggle _includeSideboard;
        private Toggle _useSavedCopy;
        private Button _loadButton;
        private Button _playButton;
        private Label _status;
        private Label _deckName;
        private Label _commanders;
        private Label _counts;
        private Label _verdict;
        private ScrollView _issues;
        private ListView _cardList;
        private Image _cardImage;
        private Label _imageStatus;
        private Button _flipButton;
        private Label _cardName;
        private Label _cardType;
        private Label _cardText;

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

        private void OnEnable()
        {
            _services = new DeckServices();
            BuildInterface(GetComponent<UIDocument>().OpenScreen(StyleSheetResource));
        }

        private void OnDisable()
        {
            Cancel(ref _loadCancellation);
            Cancel(ref _previewCancellation);
            _services?.Dispose();
            _services = null;
            ReplacePreviewTexture(null);
            _rows.Clear();
            _gameDecks.Clear();
        }

        // ---------------------------------------------------------------- Loading

        private async void LoadDeck()
        {
            Cancel(ref _loadCancellation);
            var source = _loadCancellation = new CancellationTokenSource();
            var token = source.Token;

            _loadButton.SetEnabled(false);
            _playButton.SetEnabled(false);
            ClearDeck();
            try
            {
                var started = Time.realtimeSinceStartup;
                var options = new ArchidektImportOptions
                {
                    IncludeSideboard = _includeSideboard.value,
                    UseSavedCopy = _useSavedCopy.value
                };
                SetStatus(options.UseSavedCopy ? "Opening the saved copy..." : "Fetching the deck from Archidekt...");
                var deck = await _services.Importer.ImportAsync(_deckField.value, options, token);
                token.ThrowIfCancellationRequested();

                SetStatus($"Looking up {deck.AllEntries.Count()} cards...");
                // Created here so that progress is reported on the main thread. Late reports are dropped.
                var progress = new Progress<string>(message =>
                {
                    if (_loadCancellation == source && !_loadButton.enabledSelf) SetStatus(message);
                });
                var result = await _services.Scryfall.ResolveAsync(deck.AllEntries, progress, token);
                token.ThrowIfCancellationRequested();

                var report = CommanderValidator.Validate(deck, result.Cards);
                ShowDeck(deck, result, report);
                AddGameDeck(new LoadedDeck(deck, result.Cards));

                var seconds = Time.realtimeSinceStartup - started;
                SetStatus($"Loaded in {seconds:0.0} s: {result.FromNetwork} cards from Scryfall, " +
                          $"{result.FromCache} from the disk cache, {result.Unresolved.Count} not found." +
                          (deck.SavedAt == null ? "" : $" Deck list saved on {deck.SavedAt:g}.") +
                          $" Play Game uses: {string.Join(", ", _gameDecks.Select(d => d.Deck.Name))}.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The screen was closed or another load started.
            }
            catch (ServiceException e)
            {
                SetStatus(e.Message, isError: true);
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                SetStatus("Something went wrong while loading the deck. See the Console for details.", isError: true);
            }
            finally
            {
                if (_loadCancellation == source)
                {
                    _loadButton.SetEnabled(true);
                    _playButton.SetEnabled(true);
                }
            }
        }

        private void ClearDeck()
        {
            _rows.Clear();
            _cardList.ClearSelection();
            _cardList.RefreshItems();
            _issues.Clear();
            _deckName.text = "";
            _commanders.text = "";
            _counts.text = "";
            _verdict.text = "";
            _verdict.RemoveFromClassList("verdict--pass");
            _verdict.RemoveFromClassList("verdict--fail");
            ShowCard(default);
        }

        private void ShowDeck(DeckList deck, CardResolveResult result, ValidationReport report)
        {
            _deckName.text = deck.Name;
            _commanders.text = "Commander: " +
                (deck.Commanders.Count == 0 ? "none" : string.Join(" + ", deck.Commanders.Select(c => c.Name)));

            var excluded = deck.Excluded.GroupBy(x => x.Reason)
                .Select(g => $"{g.Sum(x => x.Entry.Quantity)} {g.Key}").ToList();
            _counts.text = $"{deck.TotalCards} cards" +
                (excluded.Count == 0 ? "" : $"  (left out: {string.Join(", ", excluded)})");

            var errors = report.Errors.Count();
            var warnings = report.Warnings.Count() + deck.ImportWarnings.Count + result.Warnings.Count;
            _verdict.text = (report.IsValid ? "PASS: legal Commander deck" : $"FAIL: {errors} error(s)") +
                (warnings == 0 ? "" : $", {warnings} warning(s)");
            _verdict.AddToClassList(report.IsValid ? "verdict--pass" : "verdict--fail");

            foreach (var issue in report.Issues) AddIssue(issue.Message, issue.Severity == ValidationSeverity.Error);
            foreach (var warning in deck.ImportWarnings.Concat(result.Warnings)) AddIssue(warning, isError: false);

            _rows.AddRange(ToRows(deck.Commanders, result, true));
            _rows.AddRange(ToRows(deck.Mainboard, result, false).OrderBy(r => r.Entry.Name, StringComparer.OrdinalIgnoreCase));
            _cardList.RefreshItems();
            if (_rows.Count > 0) _cardList.SetSelection(0);
        }

        private static IEnumerable<Row> ToRows(IEnumerable<CardEntry> entries, CardResolveResult result, bool isCommander) =>
            entries.Select(e => new Row(e, result.Cards.TryGetValue(e.LookupKey, out var card) ? card : null, isCommander));

        private void AddIssue(string message, bool isError)
        {
            var label = new Label((isError ? "Error: " : "Warning: ") + message);
            label.AddToClassList(isError ? "issue--error" : "issue--warning");
            _issues.Add(label);
        }

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = message;
            _status.EnableInClassList("status--error", isError);
        }

        // ---------------------------------------------------------------- Playing

        /// <summary>Loading a deck again replaces it. When every seat has a deck, the oldest one makes room.</summary>
        private void AddGameDeck(LoadedDeck loaded)
        {
            _gameDecks.RemoveAll(d => d.Deck.SourceUrl == loaded.Deck.SourceUrl);
            if (_gameDecks.Count == GameEngine.MaximumPlayers) _gameDecks.RemoveAt(0);
            _gameDecks.Add(loaded);
            _playButton.text = $"Play Game ({_gameDecks.Count})";
        }

        /// <summary>Hides this screen, with everything loaded on it, until the game is closed.</summary>
        private void PlayGame()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            root.style.display = DisplayStyle.None;
            RulesTestHarnessUI.Open(_gameDecks, onClosed: () => root.style.display = DisplayStyle.Flex);
        }

        // ---------------------------------------------------------------- Card preview

        private void ShowCard(Row row)
        {
            _previewCard = row.Card;
            _previewFace = 0;
            if (row.Entry == null)
            {
                _cardName.text = "";
                _cardType.text = "";
                _cardText.text = "Select a card to preview it.";
            }
            else if (row.Card == null)
            {
                _cardName.text = row.Entry.Name;
                _cardType.text = "";
                _cardText.text = "This card was not found on Scryfall.";
            }
            else
            {
                var card = row.Card;
                _cardName.text = string.IsNullOrEmpty(card.ManaCost) ? card.Name : $"{card.Name}  {card.ManaCost}";
                _cardType.text = card.TypeLine + FormatStats(card);
                _cardText.text = card.OracleText;
            }
            _flipButton.style.display = row.Card != null && row.Card.ImageCount > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            ShowCardImage();
        }

        private static string FormatStats(CardDefinition card)
        {
            if (card.Power != null) return $"  ({card.Power}/{card.Toughness})";
            return card.Loyalty != null ? $"  (loyalty {card.Loyalty})" : "";
        }

        private void FlipCard()
        {
            if (_previewCard == null) return;
            _previewFace = (_previewFace + 1) % _previewCard.ImageCount;
            ShowCardImage();
        }

        private async void ShowCardImage()
        {
            Cancel(ref _previewCancellation);
            ReplacePreviewTexture(null);
            _imageStatus.text = "";
            if (_previewCard == null) return;

            var token = (_previewCancellation = new CancellationTokenSource()).Token;
            _imageStatus.text = "Loading image...";
            try
            {
                var path = await _services.Scryfall.GetCardImageAsync(_previewCard, _previewFace, token);
                token.ThrowIfCancellationRequested();
                if (path == null)
                {
                    _imageStatus.text = "Scryfall has no image for this card.";
                    return;
                }

                var texture = await CardTextureLoader.LoadAsync(path, token);
                ReplacePreviewTexture(texture);
                _imageStatus.text = "";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Another card was selected first.
            }
            catch (Exception e)
            {
                if (!(e is ServiceException)) Debug.LogException(e, this);
                if (!token.IsCancellationRequested) _imageStatus.text = e.Message;
            }
        }

        private void ReplacePreviewTexture(Texture2D texture)
        {
            if (_cardImage != null) _cardImage.image = texture;
            if (_previewTexture != null) Destroy(_previewTexture);
            _previewTexture = texture;
        }

        private static void Cancel(ref CancellationTokenSource source)
        {
            source?.Cancel();
            source?.Dispose();
            source = null;
        }

        // ---------------------------------------------------------------- Interface

        private void BuildInterface(VisualElement root)
        {

            var toolbar = root.Add(new VisualElement(), "toolbar");
            _deckField = toolbar.Add(new TextField("Archidekt deck") { value = initialDeck, name = "deck-url" }, "text-field");
            _deckField.RegisterCallback<KeyDownEvent>(e =>
            {
                var isEnter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
                if (isEnter && _loadButton.enabledSelf) LoadDeck();
            }, TrickleDown.TrickleDown);
            _includeSideboard = toolbar.Add(new Toggle { text = "Include sideboard", name = "include-sideboard" }, "option");
            _useSavedCopy = toolbar.Add(new Toggle { text = "Use saved copy", name = "use-saved-copy" }, "option");
            _loadButton = toolbar.Add(new Button(LoadDeck) { text = "Load Deck", name = "load-deck" }, "primary-button");
            _playButton = toolbar.Add(new Button(PlayGame) { text = "Play Game", name = "play-game" }, "primary-button");
            _playButton.AddToClassList("play-button");

            _status = root.Add(new Label("Enter a public Archidekt deck link or ID, then select Load Deck. Load up to one deck per player, then select Play Game. " +
                "Players without a deck get a mock deck."), "status");

            var columns = root.Add(new VisualElement(), "columns");
            var deckColumn = columns.Add(new VisualElement(), "deck-column");
            _deckName = deckColumn.Add(new Label(), "deck-name");
            _commanders = deckColumn.Add(new Label(), "deck-detail");
            _counts = deckColumn.Add(new Label(), "deck-detail");
            _verdict = deckColumn.Add(new Label { name = "verdict" }, "verdict");
            _issues = deckColumn.Add(new ScrollView(), "issues");
            _cardList = deckColumn.Add(new ListView(_rows, 28, MakeRow, BindRow)
            {
                name = "card-list",
                selectionType = SelectionType.Single,
                makeNoneElement = MakeEmptyMessage
            }, "card-list");
            _cardList.selectedIndicesChanged += indices =>
            {
                var index = indices.DefaultIfEmpty(-1).First();
                if (index >= 0 && index < _rows.Count) ShowCard(_rows[index]);
            };

            var preview = columns.Add(new VisualElement(), "preview-column");
            _cardImage = preview.Add(new Image { name = "card-image", scaleMode = ScaleMode.ScaleToFit }, "card-image");
            _imageStatus = _cardImage.Add(new Label(), "image-status");
            _flipButton = preview.Add(new Button(FlipCard) { text = "Show other side", name = "flip-card" }, "primary-button");
            _flipButton.AddToClassList("flip-button");
            _cardName = preview.Add(new Label(), "card-name");
            _cardType = preview.Add(new Label(), "card-type");
            _cardText = preview.Add(new ScrollView(), "card-text-area").Add(new Label(), "card-text");

            ShowCard(default);
        }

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
            foreach (var part in new[] { "quantity", "name", "type", "cost" })
            {
                row.Add(new Label { name = part }, "row-" + part);
            }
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
            element.Q<Label>("cost").text = row.Card?.ManaCost ?? "";
        }

    }
}

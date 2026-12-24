using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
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

        /// <summary>The last decks loaded, oldest first: one per seat of the next game.</summary>
        private readonly List<LoadedDeck> _gameDecks = new List<LoadedDeck>();

        private TextField _deckField;
        private Toggle _includeSideboard;
        private Toggle _useSavedCopy;
        private Button _loadButton;
        private Button _playButton;
        private Label _status;
        private DeckView _deckView;

        private void OnEnable()
        {
            _services = new DeckServices();
            BuildInterface(GetComponent<UIDocument>().OpenScreen(StyleSheetResource));
        }

        private void OnDisable()
        {
            CancelLoading();
            _deckView?.Dispose();
            _deckView = null;
            _services?.Dispose();
            _services = null;
            _gameDecks.Clear();
        }

        // ---------------------------------------------------------------- Loading

        private async void LoadDeck()
        {
            CancelLoading();
            var source = _loadCancellation = new CancellationTokenSource();
            var token = source.Token;

            _loadButton.SetEnabled(false);
            _playButton.SetEnabled(false);
            _deckView.ShowNothing();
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

                _deckView.Show(deck, result);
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

        private void CancelLoading()
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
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

            _deckView = new DeckView(_services.Scryfall);
            root.Add(_deckView);
        }
    }
}

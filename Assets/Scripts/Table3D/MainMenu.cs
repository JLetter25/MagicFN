using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The first screen: the saved and the ready-made decks, a look into each of them, which one you play, and how many
    /// bots there are. No cards are dealt before Start Game is selected.
    /// </summary>
    internal sealed class MainMenu : VisualElement, IDisposable
    {
        private const string StyleSheetResource = "MainMenu";

        private readonly DeckServices _services;
        private readonly GameSetup _setup;
        private readonly Action<IReadOnlyList<PlayerSeat>, string> _onStart;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private CancellationTokenSource _loading;

        /// <summary>The deck that is open, once all of it is loaded.</summary>
        private LoadedDeck _openDeck;
        private string _openDeckId;
        private bool _isStarting;

        private readonly Texture2D _background;
        private readonly ScrollView _savedDecks;
        private readonly TextField _deckField;
        private readonly Button _addButton;
        private readonly Label _status;
        private readonly Button _chooseButton;
        private readonly Button _practiceButton;
        private readonly Toggle _includeSideboard;
        private readonly DeckView _deckView;
        private readonly List<Button> _playerCounts = new List<Button>();
        private readonly VisualElement _seats;
        private readonly Label _hint;
        private readonly Button _continueButton;
        private readonly Button _startButton;

        /// <param name="services">For the decks and their cards.</param>
        /// <param name="setup">What has been chosen so far. It stays when the table is shown.</param>
        /// <param name="onStart">Gets everyone's name and deck, and something to know about the game or nothing.</param>
        /// <param name="onContinue">Goes back to the game that is waiting.</param>
        /// <param name="onSettings">Opens the settings.</param>
        public MainMenu(DeckServices services, GameSetup setup, Action<IReadOnlyList<PlayerSeat>, string> onStart, Action onContinue, Action onSettings)
        {
            _services = services;
            _setup = setup;
            _onStart = onStart;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("menu");
            _background = Backdrop.Create();
            style.backgroundImage = new StyleBackground(_background);

            var top = this.Add(new VisualElement(), "menu-top");
            top.Add(new Label("MagicFN"), "title");
            top.Add(new Label("Commander"), "menu-format");
            top.Add(new Button(onSettings) { text = "Settings", name = "open-settings" }, "plain-button");
            if (!Application.isEditor) top.Add(new Button(Application.Quit) { text = "Quit", name = "quit" }, "plain-button");
            _continueButton = top.Add(new Button(onContinue) { text = "Continue Game", name = "continue-game" }, "primary-button");

            var middle = this.Add(new VisualElement(), "menu-middle");
            var left = middle.Add(new VisualElement(), "menu-decks");
            left.AddToClassList("panel");
            left.Add(new Label("Saved decks"), "heading");
            _savedDecks = left.Add(new ScrollView { name = "saved-decks" }, "saved-decks");
            var add = left.Add(new VisualElement(), "menu-add");
            _deckField = add.Add(new TextField { name = "deck-link", tooltip = "A public Archidekt deck link, or just its number." }, "text-field");
            _deckField.textEdition.placeholder = "Paste an Archidekt link";
            _deckField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) AddDeck();
            }, TrickleDown.TrickleDown);
            _addButton = add.Add(new Button(AddDeck) { text = "Add", name = "add-deck" }, "plain-button");
            _status = left.Add(new Label { name = "menu-status" }, "status");

            var right = middle.Add(new VisualElement(), "menu-deck");
            right.AddToClassList("panel");
            var choose = right.Add(new VisualElement(), "menu-choose");
            _chooseButton = choose.Add(new Button(ChooseDeck) { name = "choose-deck" }, "primary-button");
            _practiceButton = choose.Add(new Button(() =>
            {
                _setup.TakeBack();
                ShowSetup();
            }) { text = "Back to Practice Deck", name = "practice-deck" }, "plain-button");
            _includeSideboard = choose.Add(new Toggle { text = "Include sideboard", name = "include-sideboard" }, "option");
            _includeSideboard.RegisterValueChangedCallback(_ =>
            {
                if (_openDeckId != null) LoadDeck(_openDeckId, isDownload: false);
            });
            _deckView = new DeckView(services.Scryfall);
            right.Add(_deckView);

            var bottom = this.Add(new VisualElement(), "menu-bottom");
            bottom.AddToClassList("panel");
            var players = bottom.Add(new VisualElement(), "menu-players");
            players.Add(new Label("Bots"), "heading");
            for (var count = GameEngine.MinimumPlayers; count <= GameEngine.MaximumPlayers; count++)
            {
                var number = count;
                _playerCounts.Add(players.Add(new Button(() =>
                {
                    _setup.SetPlayerCount(number);
                    ShowSetup();
                }) { text = (number - 1).ToString(), name = "bots-" + (number - 1) }, "choice"));
            }
            _seats = bottom.Add(new VisualElement(), "menu-seats");
            _startButton = bottom.Add(new Button(StartGame) { text = "Start Game", name = "start-game" }, "primary-button");
            _startButton.AddToClassList("menu-start");
            _hint = this.Add(new Label { name = "menu-hint" }, "note");
            _hint.AddToClassList("menu-hint");

            ShowSetup();
            ShowSavedDecks(openFirst: true);
        }

        /// <param name="canContinue">True when a game is waiting at the table.</param>
        public void Open(bool canContinue)
        {
            _continueButton.style.display = canContinue ? DisplayStyle.Flex : DisplayStyle.None;
            style.display = DisplayStyle.Flex;
        }

        public void Close() => style.display = DisplayStyle.None;

        public void Dispose()
        {
            _closing.Cancel();
            _closing.Dispose();
            CancelLoading();
            _deckView.Dispose();
            UnityEngine.Object.Destroy(_background);
        }

        // ---------------------------------------------------------------- Saved decks

        private async void ShowSavedDecks(bool openFirst)
        {
            var token = _closing.Token;
            try
            {
                var importer = _services.Importer;
                var decks = await Task.Run(importer.GetSavedDecks, token);
                if (token.IsCancellationRequested) return;

                _savedDecks.Clear();
                if (decks.Count == 0) _savedDecks.Add(new Label("None yet. Add your first deck below, or try a ready-made one."), "note");
                foreach (var deck in decks) _savedDecks.Add(CreateDeckButton(deck));
                var readyMade = PracticeDecks.CreateAll();
                _savedDecks.Add(new Label("Ready-made decks"), "heading").AddToClassList("menu-ready-made");
                foreach (var deck in readyMade) _savedDecks.Add(CreateDeckButton(deck));
                if (openFirst && _openDeckId == null) OpenSavedDeck((decks.Count > 0 ? decks : readyMade)[0].SourceId);
                ShowOpenDeck();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The menu was closed.
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("The saved decks could not be listed. See the Console for details.", isError: true);
            }
        }

        private Button CreateDeckButton(DeckList deck)
        {
            var button = new Button(() => OpenSavedDeck(deck.SourceId)) { userData = deck.SourceId };
            button.AddToClassList("choice");
            button.AddToClassList("saved-deck");
            button.Add(new Label(deck.Name), "saved-deck-name");
            var commanders = deck.Commanders.Count == 0 ? "No commander" : string.Join(" + ", deck.Commanders.Select(c => c.Name));
            button.Add(new Label($"{commanders}\n{deck.TotalCards} cards{(deck.SavedAt == null ? "" : $", saved on {deck.SavedAt:d}")}"), "saved-deck-details");
            return button;
        }

        private void ShowOpenDeck()
        {
            foreach (var button in _savedDecks.Children().OfType<Button>()) button.EnableInClassList("choice--on", _openDeckId != null && Equals(button.userData, _openDeckId));
        }

        // ---------------------------------------------------------------- Loading

        private void OpenSavedDeck(string deckId)
        {
            _includeSideboard.SetValueWithoutNotify(false);
            LoadDeck(deckId, isDownload: false);
        }

        /// <summary>Downloading a deck also saves it. A link that was added before gets the current version.</summary>
        private void AddDeck()
        {
            if (!_addButton.enabledSelf) return;
            _includeSideboard.SetValueWithoutNotify(false);
            LoadDeck(_deckField.value, isDownload: true);
        }

        private async void LoadDeck(string deck, bool isDownload)
        {
            CancelLoading();
            var source = _loading = new CancellationTokenSource();
            var token = source.Token;
            _openDeck = null;
            _openDeckId = isDownload ? null : deck;
            _deckView.ShowNothing();
            _addButton.SetEnabled(!isDownload);
            ShowOpenDeck();
            ShowSetup();
            try
            {
                SetStatus(isDownload ? "Getting the deck from Archidekt..." : "Opening the deck...");
                var options = new ArchidektImportOptions { UseSavedCopy = !isDownload, IncludeSideboard = _includeSideboard.value };
                var list = (isDownload ? null : PracticeDecks.Find(deck)) ?? await _services.Importer.ImportAsync(deck, options, token);
                token.ThrowIfCancellationRequested();

                // Created here so that progress is reported on the main thread. Late reports are dropped.
                var progress = new Progress<string>(message =>
                {
                    if (_loading == source) SetStatus(message);
                });
                var cards = await _services.Scryfall.ResolveAsync(list.AllEntries, progress, token);
                token.ThrowIfCancellationRequested();

                _deckView.Show(list, cards);
                _openDeck = new LoadedDeck(list, cards.Cards);
                _openDeckId = list.SourceId;
                SetStatus(isDownload && list.SavedAt == null ? $"Saved: {list.Name}" : "");
                if (isDownload)
                {
                    _deckField.value = "";
                    ShowSavedDecks(openFirst: false);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The menu was closed, or another deck was opened.
            }
            catch (ServiceException e)
            {
                SetStatus(e.Message, isError: true);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("The deck could not be opened. See the Console for details.", isError: true);
            }
            finally
            {
                if (_loading == source)
                {
                    CancelLoading();
                    _addButton.SetEnabled(true);
                    ShowSetup();
                }
            }
        }

        private void CancelLoading()
        {
            _loading?.Cancel();
            _loading?.Dispose();
            _loading = null;
        }

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = message;
            _status.EnableInClassList("status--error", isError);
        }

        // ---------------------------------------------------------------- Who plays what

        private void ChooseDeck()
        {
            _setup.Choose(_openDeck.Deck, _openDeck.Cards);
            ShowSetup();
        }

        /// <summary>
        /// Looks up the cards of the bots' practice decks first. That takes a few seconds the first time, and works without a
        /// connection afterwards.
        /// </summary>
        private async void StartGame()
        {
            if (_isStarting || !_setup.CanStart) return;
            var token = _closing.Token;
            var entries = _setup.PracticeDecks.SelectMany(d => d.AllEntries).ToList();
            IReadOnlyDictionary<string, CardDefinition> cards = new Dictionary<string, CardDefinition>();
            _isStarting = true;
            ShowSetup();
            try
            {
                if (entries.Count > 0)
                {
                    _hint.text = "Getting the bots' decks ready...";
                    cards = (await _services.Scryfall.ResolveAsync(entries, null, token)).Cards;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return; // The menu was closed.
            }
            catch (Exception e)
            {
                if (!(e is ServiceException)) Debug.LogException(e);
            }
            finally
            {
                _isStarting = false;
            }
            if (token.IsCancellationRequested) return;
            ShowSetup();
            _onStart(_setup.CreateSeats(cards), entries.All(e => cards.ContainsKey(e.LookupKey)) ? ""
                : "The bots' decks could not be downloaded, so the bots play simpler ones without pictures.");
        }

        /// <summary>Shows what has been chosen. Also needed after the settings of the match have changed.</summary>
        public void ShowSetup()
        {
            var choosing = _setup.ChoosingPlayer;
            _chooseButton.text = choosing == TableGame.You ? "Play This Deck" : $"Give This Deck to {GameSetup.GetPlayerName(choosing)}";
            _chooseButton.SetEnabled(_openDeck != null && _openDeck.Cards.Count > 0);
            _practiceButton.style.display = choosing != TableGame.You && _setup.HasDeck(choosing) ? DisplayStyle.Flex : DisplayStyle.None;
            _includeSideboard.SetEnabled(_openDeck != null);
            for (var i = 0; i < _playerCounts.Count; i++)
            {
                _playerCounts[i].EnableInClassList("choice--on", GameEngine.MinimumPlayers + i == _setup.PlayerCount);
            }

            _seats.Clear();
            for (var i = 0; i < _setup.PlayerCount; i++)
            {
                var player = i;
                var seat = _seats.Add(new Button(() =>
                {
                    _setup.SelectPlayer(player);
                    ShowSetup();
                }) { name = "seat-" + (player + 1) }, "choice");
                seat.AddToClassList("menu-seat");
                seat.EnableInClassList("choice--on", player == choosing);
                seat.Add(new Label(player == TableGame.You ? "Y" : "B" + player), "player-picture").AddToClassList("player-color-" + player);
                var text = seat.Add(new VisualElement(), "seat-text");
                text.Add(new Label(player == TableGame.You ? "You" : GameSetup.GetPlayerName(player) + (_setup.HasDeck(player) ? "" : ", practice deck")), "menu-seat-name");
                text.Add(new Label(_setup.GetDeckName(player) ?? "No deck yet"), "menu-seat-deck");
            }
            _startButton.SetEnabled(_setup.CanStart && !_isStarting);
            var rules = _setup.Match.Describe();
            _hint.text = _setup.Hint + (rules.Count == 0 ? "" : $" Match: {string.Join(", ", rules)}.");
        }
    }
}

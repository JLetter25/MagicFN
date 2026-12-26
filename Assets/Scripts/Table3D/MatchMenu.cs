using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Network;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// What comes after the main menu: the saved and the ready-made decks, a look into each of them, which one you play, and
    /// how many bots there are, and what counts in the match. No cards are dealt before Start Game is selected. While you host a game or have joined one, it
    /// also shows who is there. It can be opened for the decks alone, too.
    /// </summary>
    internal sealed class MatchMenu : VisualElement, IDisposable
    {
        private const string StyleSheetResource = "MatchMenu";

        /// <summary>How long a button waits for the second click, in milliseconds.</summary>
        private const long SureTime = 3000;

        /// <summary>A game does not wait longer than this for the pictures of its tokens, in milliseconds.</summary>
        private const int TokenTime = 6000;

        private readonly DeckServices _services;
        private readonly GameSetup _setup;
        private readonly LocalSettings _local;
        private readonly Action _onSettingsChange;
        private readonly OnlinePlay _online;
        private readonly Action<IReadOnlyDictionary<string, CardDefinition>, string> _onStart;
        private readonly Func<bool> _canContinue;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private CancellationTokenSource _loading;

        /// <summary>The deck that is open, once all of it is loaded.</summary>
        private LoadedDeck _openDeck;
        private string _openDeckId;
        private bool _isStarting;
        private bool _isSureToLeave;
        private bool _isSureToStart;
        private string _shownSetup;

        /// <summary>Only the decks are shown, and not who plays.</summary>
        private bool _isForDecks;

        private readonly CardArt _art;

        /// <summary>The commanders of all decks in the menu that have been looked up, by <see cref="CardEntry.LookupKey"/>.</summary>
        private readonly Dictionary<string, CardDefinition> _commanders = new Dictionary<string, CardDefinition>();
        private readonly BackdropImage _background;
        private readonly Label _title;
        private readonly VisualElement _players;
        private readonly ScrollView _savedDecks;
        private readonly TextField _deckField;
        private readonly Button _addButton;
        private readonly Label _status;
        private readonly Button _chooseButton;
        private readonly Button _practiceButton;
        private readonly Toggle _includeSideboard;
        private readonly DeckView _deckView;
        private readonly VisualElement _deckPanel;
        private readonly VisualElement _bracket;
        private readonly Label _bracketNote;
        private readonly List<Button> _brackets = new List<Button>();
        private readonly MatchPanel _match;
        private readonly List<Button> _playerCounts = new List<Button>();
        private readonly VisualElement _bots;
        private readonly VisualElement _seats;
        private readonly VisualElement _onlineBar;
        private readonly Label _onlineStatus;
        private readonly Label _code;
        private readonly Button _copyButton;
        private readonly Label _notice;
        private readonly Button _leaveButton;
        private readonly Label _hint;
        private readonly Button _continueButton;
        private readonly Button _startButton;

        /// <param name="services">For the decks and their cards.</param>
        /// <param name="setup">What has been chosen so far. It stays when the table is shown.</param>
        /// <param name="local">Remembers the brackets of your decks.</param>
        /// <param name="onSettingsChange">After something for the match or a bracket was changed here.</param>
        /// <param name="online">The friends who play along.</param>
        /// <param name="art">For the pictures of the commanders.</param>
        /// <param name="onStart">Gets the cards for the bots' practice decks, and something to know about the game or nothing.</param>
        /// <param name="canContinue">Tells whether a game is waiting at the table.</param>
        /// <param name="onContinue">Goes back to that game.</param>
        /// <param name="onSettings">Opens the settings.</param>
        /// <param name="onStyles">Opens the choice of a mat and a card back.</param>
        /// <param name="onBack">Goes back to the main menu.</param>
        public MatchMenu(DeckServices services, GameSetup setup, LocalSettings local, Action onSettingsChange, OnlinePlay online, CardArt art, Action<IReadOnlyDictionary<string, CardDefinition>, string> onStart,
            Func<bool> canContinue, Action onContinue, Action onSettings, Action onStyles, Action onBack)
        {
            _services = services;
            _setup = setup;
            _local = local;
            _onSettingsChange = onSettingsChange;
            _online = online;
            _art = art;
            _onStart = onStart;
            _canContinue = canContinue;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("menu");
            _background = new BackdropImage(this);

            var top = this.Add(new VisualElement(), "menu-top");
            top.Add(new Button(onBack) { text = "Main Menu", name = "open-main-menu" }, "plain-button");
            _title = top.Add(new Label { name = "menu-title" }, "title");
            top.Add(new Button(onStyles) { text = "Mats & Backs", name = "match-styles" }, "plain-button");
            top.Add(new Button(onSettings) { text = "Settings", name = "match-settings" }, "plain-button");
            _continueButton = top.Add(new Button(onContinue) { text = "Continue Game", name = "continue-game" }, "primary-button");

            _onlineBar = this.Add(new VisualElement(), "menu-online");
            _onlineBar.AddToClassList("panel");
            _onlineStatus = _onlineBar.Add(new Label { name = "online-status" }, "strong");
            _code = _onlineBar.Add(new Label { name = "online-code" }, "menu-code");
            _copyButton = _onlineBar.Add(new Button(() =>
            {
                GUIUtility.systemCopyBuffer = _online.Code;
                Tell("Copied. Send it to your friends.");
            }) { text = "Copy", name = "copy-code" }, "plain-button");
            _notice = _onlineBar.Add(new Label { name = "online-notice" }, "note");
            _notice.AddToClassList("menu-notice");
            _leaveButton = _onlineBar.Add(new Button(Leave) { name = "leave-online" }, "plain-button");
            _leaveButton.AddToClassList("danger");
            _leaveButton.AddToClassList("menu-leave");

            var middle = this.Add(new VisualElement(), "menu-middle");
            var left = middle.Add(new VisualElement(), "menu-decks");
            left.AddToClassList("panel");
            left.Add(new Label("Saved decks"), "heading");
            _savedDecks = left.Add(new ScrollView { name = "saved-decks" }, "saved-decks");
            var add = left.Add(new VisualElement(), "menu-add");
            _deckField = add.Add(new TextField { name = "deck-link", tooltip = "A public Archidekt deck link, or just its number." }, "text-field");
            _deckField.SetHint("Paste an Archidekt link");
            _deckField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) AddDeck();
            }, TrickleDown.TrickleDown);
            _addButton = add.Add(new Button(AddDeck) { text = "Add", name = "add-deck" }, "plain-button");
            _status = left.Add(new Label { name = "menu-status" }, "status");

            var right = _deckPanel = middle.Add(new VisualElement(), "menu-deck");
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
            _bracket = right.Add(new VisualElement { name = "deck-bracket" }, "menu-bracket");
            _bracket.Add(new Label("This deck's bracket"), "strong");
            for (var number = CommanderBrackets.Lowest; number <= CommanderBrackets.Highest; number++)
            {
                var bracket = number;
                _brackets.Add(_bracket.Add(new Button(() => SetBracket(bracket)) { text = number.ToString(), name = "deck-bracket-" + number }, "choice"));
            }
            _bracketNote = _bracket.Add(new Label { name = "deck-bracket-note" }, "note");
            _deckView = new DeckView(services.Scryfall);
            right.Add(_deckView);
            _match = middle.Add(new MatchPanel(setup, () =>
            {
                _onSettingsChange();
                ShowSetup();
            }, onSettings), "menu-match");

            var bottom = _players = this.Add(new VisualElement(), "menu-bottom");
            bottom.AddToClassList("panel");
            var players = _bots = bottom.Add(new VisualElement(), "menu-players");
            players.Add(new Label("Bots"), "heading");
            for (var count = 0; count < GameEngine.MaximumPlayers; count++)
            {
                var number = count;
                _playerCounts.Add(players.Add(new Button(() =>
                {
                    _setup.SetPlayerCount(1 + _setup.Guests.Count + number);
                    ShowSetup();
                }) { text = number.ToString(), name = "bots-" + number }, "choice"));
            }
            _seats = bottom.Add(new VisualElement(), "menu-seats");
            _startButton = bottom.Add(new Button(PressStart) { name = "start-game" }, "primary-button");
            _startButton.AddToClassList("menu-start");
            _hint = this.Add(new Label { name = "menu-hint" }, "note");
            _hint.AddToClassList("menu-hint");
            this.Add(new Label("Card images and art are © Wizards of the Coast and come from Scryfall."), "menu-credit");

            ShowSetup();
            ShowSavedDecks(openFirst: true);
        }

        /// <summary>After another deck or its commander has been loaded.</summary>
        public event Action DeckChanged;

        public bool IsOpen => style.display == DisplayStyle.Flex;

        /// <summary>The deck you play, or the open one until you have chosen, or null while there is none.</summary>
        public DeckList YourDeck => _setup.GetDeck(TableGame.You) ?? _openDeck?.Deck;

        /// <param name="isForDecks">Shows only the decks. Choosing one goes on to the game.</param>
        public void Open(bool isForDecks = false)
        {
            _isForDecks = isForDecks;
            if (isForDecks) _setup.SelectPlayer(TableGame.You); // Otherwise the deck could go to a bot that is not shown.
            ForgetLeaving();
            _isSureToStart = false;
            ShowSetup();
            style.display = DisplayStyle.Flex;
        }

        public void Close() => style.display = DisplayStyle.None;

        public void Dispose()
        {
            _closing.Cancel();
            _closing.Dispose();
            CancelLoading();
            _deckView.Dispose();
            _background.Dispose();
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

                foreach (var art in _savedDecks.Query(className: "saved-deck-art").ToList()) _art.Forget(art);
                _savedDecks.Clear();
                if (decks.Count == 0) _savedDecks.Add(new Label("None yet. Add your first deck below, or try a ready-made one."), "note");
                foreach (var deck in decks) _savedDecks.Add(CreateDeckButton(deck));
                var readyMade = PracticeDecks.CreateAll();
                _savedDecks.Add(new Label("Ready-made decks"), "heading").AddToClassList("menu-ready-made");
                foreach (var deck in readyMade) _savedDecks.Add(CreateDeckButton(deck));
                ShowCommanders(decks.Concat(readyMade));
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
            button.Add(new VisualElement(), "art").AddToClassList("saved-deck-art");
            var text = button.Add(new VisualElement(), "saved-deck-text");
            text.Add(new Label(deck.Name), "saved-deck-name");
            var commanders = deck.Commanders.Count == 0 ? "No commander" : string.Join(" + ", deck.Commanders.Select(c => c.Name));
            text.Add(new Label(commanders), "saved-deck-details");
            var bottom = text.Add(new VisualElement(), "saved-deck-bottom");
            bottom.Add(new ManaCostView(), "saved-deck-colors");
            bottom.Add(new Label(), "saved-deck-credit");
            if (deck.SavedAt != null)
            {
                var remove = button.Add(new Button { text = "\u00D7", tooltip = "Remove this deck from the list" }, "quiet-button");
                remove.AddToClassList("saved-deck-remove");
                remove.clicked += () => RemoveDeck(deck, remove);
            }
            button.tooltip = $"{deck.TotalCards} cards{(deck.SavedAt == null ? "" : $", saved on {deck.SavedAt:d}")}";
            return button;
        }

        /// <summary>Takes a second click. The deck stays on Archidekt, and whoever plays it keeps it for the next game.</summary>
        private void RemoveDeck(DeckList deck, Button button)
        {
            if (!button.ClassListContains("danger"))
            {
                button.AddToClassList("danger");
                button.text = "Remove";
                button.schedule.Execute(() =>
                {
                    button.RemoveFromClassList("danger");
                    button.text = "\u00D7";
                }).ExecuteLater(SureTime);
                return;
            }
            if (!_services.Importer.RemoveSavedCopy(deck.SourceId))
            {
                SetStatus("The deck could not be removed.", isError: true);
                return;
            }
            var wasOpen = Equals(_openDeckId, deck.SourceId);
            if (wasOpen)
            {
                CancelLoading();
                _openDeck = null;
                _openDeckId = null;
                _deckView.ShowNothing();
                ShowSetup();
            }
            SetStatus($"Removed: {deck.Name}. Its link still works.");
            ShowSavedDecks(openFirst: wasOpen);
        }

        /// <summary>
        /// Looks up all commanders at once and then shows their art and colors. The menu can be used without them, so nothing
        /// is said when that fails.
        /// </summary>
        private async void ShowCommanders(IEnumerable<DeckList> decks)
        {
            var token = _closing.Token;
            var list = decks.ToList();
            try
            {
                var missing = list.SelectMany(d => d.Commanders).Where(c => !_commanders.ContainsKey(c.LookupKey)).ToList();
                if (missing.Count > 0)
                {
                    foreach (var card in (await _services.Scryfall.ResolveAsync(missing, null, token)).Cards) _commanders[card.Key] = card.Value;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (ServiceException)
            {
                // No connection.
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (token.IsCancellationRequested) return;
            foreach (var button in _savedDecks.Children().OfType<Button>())
            {
                var cards = FindCommanders(list.FirstOrDefault(d => Equals(d.SourceId, button.userData)));
                _art.Show(button.Q(className: "saved-deck-art"), cards.FirstOrDefault());
                button.Q<ManaCostView>().Show(DeckView.GetColors(cards));
                button.Q<Label>(className: "saved-deck-credit").text = DeckView.GetCredit(cards.FirstOrDefault());
            }
            _shownSetup = null; // The pictures of the players are here now, too.
            ShowSetup();
            DeckChanged?.Invoke();
        }

        /// <returns>Those whose cards are known already.</returns>
        public IReadOnlyList<CardDefinition> FindCommanders(DeckList deck) => deck == null ? new List<CardDefinition>()
            : deck.Commanders.Select(c => _commanders.TryGetValue(c.LookupKey, out var card) ? card : null).Where(c => c != null).ToList();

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

                list.StatedBracket = _local.GetDeckBracket(list.SourceId);
                _deckView.Show(list, cards);
                _openDeck = new LoadedDeck(list, cards.Cards);
                _openDeckId = list.SourceId;
                foreach (var commander in list.Commanders.Where(c => cards.Cards.ContainsKey(c.LookupKey))) _commanders[commander.LookupKey] = cards.Cards[commander.LookupKey];
                _background.Show(FindCommanders(list));
                DeckChanged?.Invoke();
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

        /// <summary>Another game with the same decks.</summary>
        public void PlayAgain() => StartGame();

        /// <summary>It takes a second click while another game is waiting, because that one is gone then.</summary>
        private void PressStart()
        {
            if (!_isSureToStart && _canContinue())
            {
                _isSureToStart = true;
                ShowSetup();
                return;
            }
            _isSureToStart = false;
            StartGame();
        }

        private void ChooseDeck()
        {
            _setup.Choose(_openDeck.Deck, _openDeck.Cards);
            if (_setup.ChoosingPlayer == TableGame.You) _online.ChooseDeck(_openDeck.Deck);
            _isForDecks = false; // On to the game.
            ShowSetup();
        }

        /// <summary>What you say about the open deck. The chosen one, once more, takes it back.</summary>
        private void SetBracket(int bracket)
        {
            var deck = _openDeck.Deck;
            deck.StatedBracket = deck.StatedBracket == bracket ? (int?)null : bracket;
            _local.SetDeckBracket(deck.SourceId, deck.StatedBracket);
            _setup.SetBracket(deck.SourceId, deck.StatedBracket);
            if (_setup.GetDeck(TableGame.You) is DeckList yours && yours.SourceId == deck.SourceId) _online.ChooseDeck(yours);
            _onSettingsChange();
            ShowSetup();
        }

        private void ShowBracket()
        {
            _bracket.style.display = _openDeck != null && _openDeck.Cards.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_openDeck == null) return;
            var report = BracketReport.Create(_openDeck.Deck, _openDeck.Cards);
            for (var i = 0; i < _brackets.Count; i++)
            {
                var number = CommanderBrackets.Lowest + i;
                _brackets[i].SetEnabled(number >= report.LowestPossible);
                _brackets[i].EnableInClassList("choice--on", report.IsStated && report.Stated == number);
            }
            var cards = report.LowestPossible == CommanderBrackets.Lowest ? "Its cards fit every bracket." : $"{report.LowestPossible} or higher, because of {report.Reason}.";
            _bracketNote.text = (report.IsStated ? $"{CommanderBrackets.GetName(report.Bracket)}. " : "") + cards +
                (report.IsStated ? "" : " Choose how strong it is meant to be. Combos are not checked.");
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
                _hint.text = "Getting the pictures of tokens...";
                var tokens = _services.Scryfall.ResolveTokensAsync(_setup.FindAllCards(cards).ToList(), token);
                _setup.TokenPictures = await Task.WhenAny(tokens, Task.Delay(TokenTime, token)) == tokens ? new TokenPictures(await tokens) : null;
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
            _onStart(cards, entries.All(e => cards.ContainsKey(e.LookupKey)) ? ""
                : "The bots' decks could not be downloaded, so the bots play simpler ones without pictures.");
        }

        /// <summary>Shows what has been chosen. Also needed after the settings of the match have changed.</summary>
        public void ShowSetup()
        {
            _continueButton.style.display = _canContinue() ? DisplayStyle.Flex : DisplayStyle.None;
            ShowOnline();
            _title.text = _isForDecks ? "Decks" : _online.IsReady ? "Online Game" : "New Game";
            _players.style.display = _isForDecks ? DisplayStyle.None : DisplayStyle.Flex;
            _hint.style.visibility = _isForDecks ? Visibility.Hidden : Visibility.Visible; // The credit next to it needs its line.
            var choosing = _setup.ChoosingPlayer;
            _chooseButton.text = choosing == TableGame.You ? "Play This Deck" : $"Give This Deck to {GameSetup.GetPlayerName(choosing)}";
            _chooseButton.SetEnabled(_openDeck != null && _openDeck.Cards.Count > 0);
            _practiceButton.style.display = choosing != TableGame.You && _setup.HasDeck(choosing) ? DisplayStyle.Flex : DisplayStyle.None;
            _includeSideboard.SetEnabled(_openDeck != null);
            for (var i = 0; i < _playerCounts.Count; i++)
            {
                // Guests take places, too. Without any there has to be a bot.
                var count = 1 + _setup.Guests.Count + i;
                _playerCounts[i].style.display = count >= GameEngine.MinimumPlayers && count <= GameEngine.MaximumPlayers ? DisplayStyle.Flex : DisplayStyle.None;
                _playerCounts[i].EnableInClassList("choice--on", count == _setup.PlayerCount);
            }

            ShowBracket();
            _match.style.display = _isForDecks ? DisplayStyle.None : DisplayStyle.Flex;
            _deckPanel.EnableInClassList("menu-deck--narrow", !_isForDecks);
            _match.Show(_online.IsGuest, _online.Lobby, _canContinue());
            ShowSeats(choosing);
            _bots.style.display = _online.IsGuest ? DisplayStyle.None : DisplayStyle.Flex;
            _startButton.style.display = _online.IsGuest ? DisplayStyle.None : DisplayStyle.Flex;
            _startButton.text = _isSureToStart && _canContinue() ? "End the Other Game?" : "Start Game";
            _startButton.SetEnabled(_setup.CanStart && !_isStarting && !_online.IsGameRunning);
            _hint.text = _online.Hint ?? _setup.Hint;
        }

        /// <summary>They are only made anew when they differ, because news about the others must not take a click away.</summary>
        private void ShowSeats(int choosing)
        {
            var lobby = _online.IsGuest ? _online.Lobby?.Players : null;
            var shown = lobby != null ? string.Join("|", lobby.Select(p => $"{p.Name}/{p.DeckName}/{p.IsBot}/{p.IsYou}/{p.Bracket}/{p.Problem}"))
                : _online.IsGuest ? "" : $"{choosing}|{_online.IsHost}|{string.Join("|", Enumerable.Range(0, _setup.PlayerCount).Select(p => $"{_setup.NameOf(p)}/{_setup.GetDeckName(p)}/{_setup.HasDeck(p)}/{_setup.IsBot(p)}/{_setup.GetBracketLabel(p)}/{_setup.FindProblem(p, false)}"))}";
            if (shown == _shownSetup) return;
            _shownSetup = shown;
            foreach (var picture in _seats.Query<Label>(className: "player-picture").ToList()) _art.Forget(picture);
            _seats.Clear();
            if (lobby != null)
            {
                for (var i = 0; i < lobby.Count; i++)
                {
                    var place = AddOtherSeat(i, lobby[i].IsYou ? "You" : lobby[i].Name, lobby[i].DeckName ?? (lobby[i].IsYou ? "No deck yet" : "Choosing a deck..."),
                        lobby[i].Bracket, lobby[i].Problem);
                    // Of the others, the host only tells the name of the deck.
                    if (lobby[i].IsYou && lobby[i].DeckName != null) _art.Show(place.Q<Label>(className: "player-picture"), FindCommanders(_setup.FindDeck(TableGame.You)).FirstOrDefault());
                }
                return;
            }
            if (_online.IsGuest) return;
            for (var i = 0; i < _setup.PlayerCount; i++)
            {
                var player = i;
                if (_setup.FindGuest(player) is GameSetup.Guest guest)
                {
                    var place = AddOtherSeat(player, guest.Name, guest.Deck?.Name ?? "Choosing a deck...", _setup.GetBracketLabel(player), _setup.FindProblem(player, isYours: false));
                    var card = guest.Deck?.Commanders.Select(c => guest.Cards != null && guest.Cards.TryGetValue(c.LookupKey, out var found) ? found : null).FirstOrDefault(c => c != null);
                    _art.Show(place.Q<Label>(className: "player-picture"), card);
                    place.Add(CreateRemoveButton(guest, "remove-" + (player + 1)), "quiet-button").AddToClassList("danger");
                    continue;
                }
                var seat = _seats.Add(new Button(() =>
                {
                    _setup.SelectPlayer(player);
                    ShowSetup();
                }) { name = "seat-" + (player + 1) }, "choice");
                seat.AddToClassList("menu-seat");
                seat.EnableInClassList("choice--on", player == choosing);
                var problem = _setup.FindProblem(player, isYours: player == TableGame.You);
                seat.EnableInClassList("menu-seat--problem", problem != null);
                var picture = seat.Add(new Label(player == TableGame.You ? "Y" : "B" + player), "player-picture");
                picture.AddToClassList("player-color-" + player);
                _art.Show(picture, FindCommanders(_setup.FindDeck(player)).FirstOrDefault());
                var text = seat.Add(new VisualElement(), "seat-text");
                text.Add(new Label(Describe(player == TableGame.You ? "You" : GameSetup.GetPlayerName(player), _setup.HasDeck(player) || !_setup.IsBot(player) ? _setup.GetBracketLabel(player) : "practice deck", problem)), "menu-seat-name");
                text.Add(new Label(_setup.GetDeckName(player) ?? "No deck yet"), "menu-seat-deck");
            }
        }

        /// <summary>The first line of a seat, such as "Anna, bracket 3".</summary>
        private static string Describe(string playerName, string bracket, string problem) =>
            problem != null ? playerName + ": does not fit" : bracket == null ? playerName : $"{playerName}, {bracket}";

        /// <summary>A seat that cannot be selected.</summary>
        private VisualElement AddOtherSeat(int player, string playerName, string deckName, string bracket, string problem)
        {
            var seat = _seats.Add(new VisualElement { name = "seat-" + (player + 1) }, "menu-seat");
            seat.AddToClassList("menu-seat--guest");
            seat.EnableInClassList("menu-seat--problem", problem != null);
            seat.Add(new Label(playerName == "You" ? "Y" : GameSetup.GetInitials(playerName)), "player-picture").AddToClassList("player-color-" + player);
            var text = seat.Add(new VisualElement(), "seat-text");
            text.Add(new Label(Describe(playerName, bracket, problem)) { tooltip = playerName }, "menu-seat-name");
            text.Add(new Label(deckName), "menu-seat-deck");
            return seat;
        }

        // ---------------------------------------------------------------- Playing with friends

        /// <summary>It takes a second click while the guest is playing.</summary>
        private Button CreateRemoveButton(GameSetup.Guest guest, string buttonName)
        {
            var button = new Button { text = "\u00D7", name = buttonName, tooltip = "Remove this player" };
            var isSure = false;
            button.clicked += () =>
            {
                if (isSure || !_online.IsGameRunning)
                {
                    _online.Remove(guest);
                    return;
                }
                isSure = true;
                button.text = "Remove?";
                button.AddToClassList("menu-seat-sure");
            };
            return button;
        }

        /// <summary>Something about the others.</summary>
        public void Tell(string notice) => _notice.text = notice;

        private void ShowOnline()
        {
            _onlineBar.style.display = _online.IsReady ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_online.IsReady)
            {
                _isSureToLeave = false;
                _notice.text = "";
                return;
            }
            _onlineStatus.text = _online.Status;
            _code.style.display = _copyButton.style.display = _online.IsHost ? DisplayStyle.Flex : DisplayStyle.None;
            _code.text = _online.Code ?? "";
            _leaveButton.text = LeaveText;
        }

        /// <summary>What a click on the button that ends the online game does now.</summary>
        public string LeaveText => _online.IsHost ? _isSureToLeave ? "Really Stop?" : "Stop Hosting" : _isSureToLeave ? "Really Leave?" : "Leave Game";

        /// <summary>The next click is the first one again.</summary>
        public void ForgetLeaving() => _isSureToLeave = false;

        /// <summary>Ends the online game for you. It takes a second click when others are in the game.</summary>
        public void Leave()
        {
            if (!_isSureToLeave && (_online.IsGameRunning || _setup.Guests.Count > 0))
            {
                _isSureToLeave = true;
                ShowOnline();
                return;
            }
            _isSureToLeave = false;
            _online.Stop();
            ShowSetup();
        }
    }
}

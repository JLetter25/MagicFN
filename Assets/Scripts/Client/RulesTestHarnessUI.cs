using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Client
{
    /// <summary>
    /// Test screen that plays a real game with the rules engine, with every player's cards face up. It only shows
    /// the engine's state and submits its legal actions. The deck import screen opens it, or add it to an empty
    /// GameObject and press Play.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Commander/Rules Test Harness UI")]
    public sealed partial class RulesTestHarnessUI : MonoBehaviour
    {
        private const string StyleSheetResource = "RulesTestHarnessUI";
        private const int VisibleLogLines = 100;

        /// <summary>A safety net: no turn comes near this many passes, so a rules bug cannot freeze Unity.</summary>
        private const int MaximumAutomaticActions = 1000;

        [SerializeField, Range(GameEngine.MinimumPlayers, GameEngine.MaximumPlayers)]
        private int players = GameEngine.MaximumPlayers;

        [SerializeField, Tooltip("The same seed and decks always give the same shuffles.")]
        private int seed = 1;

        /// <summary>Decks that need no download, by their link.</summary>
        private readonly Dictionary<string, LoadedDeck> _loadedDecks = new Dictionary<string, LoadedDeck>();

        /// <summary>Null when no other screen opened this one.</summary>
        private Action _onClosed;

        private DeckServices _services;
        private CancellationTokenSource _loadCancellation;
        private GameEngine _engine;
        private LoopGuardTripped _loopStop;
        private bool _needsRefresh;

        private readonly List<PlayerPanel> _panels = new List<PlayerPanel>();
        private Button _playerCount;
        private IntegerField _seedField;
        private TextField _decksField;
        private Button _newGameButton;
        private Button _coverageButton;
        private Label _status;
        private VisualElement _gameView;
        private VisualElement _playerArea;
        private Label _turn;
        private Label _prompt;
        private Button _everyonePasses;
        private Button _nextTurn;
        private ScrollView _actions;
        private ScrollView _stack;
        private Label _log;

        private GameState State => _engine.State;

        private sealed class PlayerPanel
        {
            public int PlayerId;
            public VisualElement Root;
            public Label Tags;
            public Label Life;
            public Label Counts;
            public Label CommanderInfo;
            public ScrollView Cards;
        }

        /// <summary>Opens this screen in front and starts a game with the given decks.</summary>
        /// <param name="onClosed">Called when the player leaves the game to go back.</param>
        internal static void Open(IEnumerable<LoadedDeck> decks, Action onClosed)
        {
            // Inactive until it has its decks, because OnEnable starts the game.
            var screen = new GameObject("Rules Test Harness");
            screen.SetActive(false);
            var harness = screen.AddComponent<RulesTestHarnessUI>();
            foreach (var loaded in decks) harness._loadedDecks[loaded.Deck.SourceUrl] = loaded;
            harness._onClosed = onClosed;
            screen.SetActive(true);
        }

        private void Close()
        {
            Destroy(gameObject);
            _onClosed();
        }

        private void OnEnable()
        {
            _services = new DeckServices();
            var document = GetComponent<UIDocument>();
            document.sortingOrder = 1; // In front of the deck import screen, in case both are on.
            BuildInterface(document.OpenScreen(StyleSheetResource));
            NewGame();
        }

        private void OnDisable()
        {
            CancelLoading();
            CloseGame();
            _services?.Dispose();
            _services = null;
        }

        private void Update()
        {
            if (!_needsRefresh || _engine == null) return;
            _needsRefresh = false;
            Refresh();
        }

        // ---------------------------------------------------------------- Starting a game

        private async void NewGame() => await LoadAsync(async token =>
        {
            var links = ReadLinks();
            var seats = MockDecks.CreateSeats(players).ToList();
            var notes = new List<string>();
            for (var i = 0; i < Math.Min(links.Length, seats.Count); i++)
            {
                SetStatus($"Loading deck {i + 1} of {Math.Min(links.Length, seats.Count)}...");
                var (deck, cards) = await LoadDeckAsync(links[i], token);
                var errors = CommanderValidator.Validate(deck, cards).Errors.Count();
                notes.Add($"{seats[i].Name} plays {deck.Name}" +
                    (errors == 0 ? "." : $", which has {errors} deck error(s). The deck import screen lists them."));
                seats[i] = PlayerSeat.FromDeck(seats[i].Name, deck, cards);
            }
            if (links.Length > seats.Count) notes.Add($"Only the first {seats.Count} decks are used.");

            BeginGame(seats);
            return notes.Count == 0 ? "Playing with the built-in mock decks." : string.Join(" ", notes);
        });

        private string[] ReadLinks() => _decksField.value.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);

        private async Task<LoadedDeck> LoadDeckAsync(string link, CancellationToken token)
        {
            if (_loadedDecks.TryGetValue(link, out var loaded)) return loaded;
            var deck = await _services.Importer.ImportAsync(link, null, token);
            var cards = await _services.Scryfall.ResolveAsync(deck.AllEntries, null, token);
            token.ThrowIfCancellationRequested();
            return new LoadedDeck(deck, cards.Cards);
        }

        /// <summary>Runs one load at a time, and shows its result or what went wrong as the status.</summary>
        private async Task LoadAsync(Func<CancellationToken, Task<string>> load)
        {
            CancelLoading();
            var source = _loadCancellation = new CancellationTokenSource();
            var token = source.Token;
            SetLoading(true);
            try
            {
                SetStatus(await load(token));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The screen was closed.
            }
            catch (ServiceException e)
            {
                SetStatus(e.Message, isError: true);
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                SetStatus("That did not work. See the Console for details.", isError: true);
            }
            finally
            {
                if (_loadCancellation == source) SetLoading(false);
            }
        }

        private void SetLoading(bool isLoading)
        {
            _newGameButton.SetEnabled(!isLoading);
            _coverageButton.SetEnabled(!isLoading);
        }

        private void BeginGame(IReadOnlyList<PlayerSeat> seats)
        {
            CloseGame();
            seed = _seedField.value;
            _engine = new GameEngine(seed, seats);
            _engine.EventRaised += OnGameEvent;
            BuildPlayerPanels();
            ShowView(isCoverage: false);
            _engine.Start();
        }

        private void CloseGame()
        {
            if (_engine != null) _engine.EventRaised -= OnGameEvent;
            _engine = null;
            _loopStop = null;
            ClearPicks();
        }

        private void CancelLoading()
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
        }

        private void OnGameEvent(GameEvent gameEvent)
        {
            _needsRefresh = true;
            if (gameEvent is LoopGuardTripped stop) _loopStop = stop;
        }

        // ---------------------------------------------------------------- Acting

        private bool Submit(GameAction action)
        {
            var result = _engine.SubmitAction(action);
            if (result.IsAccepted) ClearPicks();
            SetStatus(result.IsAccepted ? "" : "Not allowed: " + result.Error, !result.IsAccepted);
            return result.IsAccepted;
        }

        /// <summary>All players pass until the top of the stack resolves or the step ends.</summary>
        private void PassForEveryone()
        {
            var (turn, step, stack) = (State.TurnNumber, State.Step, State.Stack.Count);
            ActWhile(() => State.Decision == DecisionType.Priority && State.TurnNumber == turn && State.Step == step && State.Stack.Count == stack);
        }

        /// <summary>Passes, and neither attacks nor blocks unless it has to, until the next turn or a question to answer.</summary>
        private void SkipToNextTurn()
        {
            var turn = State.TurnNumber;
            ActWhile(() => State.TurnNumber == turn);
        }

        private void ActWhile(Func<bool> isUnfinished)
        {
            for (var i = 0; i < MaximumAutomaticActions && !State.IsGameOver && isUnfinished(); i++)
            {
                var player = State.DecisionPlayerId;
                GameAction action;
                switch (State.Decision)
                {
                    case DecisionType.Priority: action = new PassPriority(player); break;
                    case DecisionType.DeclareAttackers: action = LegalActionGenerator.GetLegalActions(State, player).OfType<DeclareAttackers>().First(); break;
                    case DecisionType.DeclareBlockers: action = LegalActionGenerator.GetSmallestBlock(State, player); break;
                    default: return;
                }
                if (!Submit(action)) return;
            }
        }

        // ---------------------------------------------------------------- Showing the state

        private void Refresh()
        {
            foreach (var panel in _panels) ShowPlayer(panel);

            var isSetup = State.Step == TurnStep.Setup;
            _turn.text = isSetup ? "Opening hands" : $"Turn {State.TurnNumber}: {State.GetPlayer(State.ActivePlayerId).Name}, {ToWords(State.Step)}" +
                (State.ExtraTurns.Count == 0 ? "" : $" (then an extra turn for {string.Join(", ", State.ExtraTurns.Reverse().Select(id => State.GetPlayer(id).Name))})");
            _prompt.text = GetPrompt();
            _everyonePasses.SetEnabled(State.Decision == DecisionType.Priority);
            _nextTurn.SetEnabled(State.Decision == DecisionType.Priority || State.Decision == DecisionType.DeclareAttackers || State.Decision == DecisionType.DeclareBlockers);
            ShowActions();

            _stack.Clear();
            foreach (var item in State.Stack.Reverse()) _stack.Add(new Label(DescribeStackItem(item)), "card");
            if (State.Stack.Count == 0) _stack.Add(new Label("Empty"), "player-detail");

            _log.text = string.Join("\n", _engine.Log.Skip(_engine.Log.Count - VisibleLogLines).Reverse());
        }

        private string DescribeStackItem(StackItem item)
        {
            var targets = item.Targets.Where(t => !t.IsNone).Select(NameOf).ToList();
            return $"{State.GetPlayer(item.ControllerId).Name}: {item.Describe()}" + (targets.Count == 0 ? "" : $" (targets {string.Join(", ", targets)})");
        }

        private string GetPrompt()
        {
            if (_loopStop != null) return $"The loop guard has stopped the game. {_loopStop.Diagnostics}";
            if (State.IsGameOver) return State.WinnerId is int winner ? $"{State.GetPlayer(winner).Name} wins the game." : "The game is a draw.";
            var name = State.GetPlayer(State.DecisionPlayerId).Name;
            switch (State.Decision)
            {
                case DecisionType.Choice: return $"{name}: {State.PendingChoice.Prompt}";
                case DecisionType.DeclareAttackers: return $"{name} declares attackers. Click a creature to change what it attacks.";
                case DecisionType.DeclareBlockers: return $"{name} declares blockers. Click a creature to change what it blocks.";
                case DecisionType.AssignDamage:
                    var attacker = State.GetCard(State.AssigningCardId.Value);
                    return $"{name} divides {attacker.Power} damage from {attacker.Name}. With trample, the blockers need lethal damage first.";
                default: return $"{name} has priority.";
            }
        }

        private void ShowPlayer(PlayerPanel panel)
        {
            var player = State.GetPlayer(panel.PlayerId);
            var isActing = !State.IsGameOver && State.DecisionPlayerId == player.PlayerId;
            var isActive = State.TurnNumber > 0 && State.ActivePlayerId == player.PlayerId;
            panel.Root.EnableInClassList("player--acting", isActing);
            panel.Root.EnableInClassList("player--lost", player.HasLost);
            panel.Tags.text = player.HasLost ? "Out of the game" : string.Join(", ", new[]
            {
                isActive ? "Active player" : null,
                isActing ? State.Decision == DecisionType.Priority ? "Has priority" : "Decides" : null
            }.Where(t => t != null));
            panel.Life.text = $"{player.Life} life";
            panel.Counts.text = $"Poison {player.PoisonCounters} | Library {player.Library.Count} | Graveyard {player.Graveyard.Count} | " +
                $"Exile {player.Exile.Count} | Land plays {player.LandPlaysRemaining} | Mana {(player.ManaPool.Total == 0 ? "none" : player.ManaPool.ToString())}" +
                (player.HasNoMaximumHandSize ? " | No maximum hand size" : "");

            var damage = player.CommanderDamageReceivedByCardId.Select(d => $"{State.GetCard(d.Key).Name} {d.Value}").ToList();
            panel.CommanderInfo.text = damage.Count == 0 ? "" : "Commander damage taken: " + string.Join(", ", damage);
            panel.CommanderInfo.style.display = damage.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;

            panel.Cards.Clear();
            ShowZone(panel.Cards, "Command zone", player.CommandZone, card => DescribeCommander(player, card));
            ShowZone(panel.Cards, "Battlefield", player.Battlefield.OrderBy(c => c.Effective.HasType("Land") && !c.IsCreature), DescribePermanent);
            ShowZone(panel.Cards, "Hand", player.Hand, card => card.Name + " " + card.Face.ManaCost?.Text);
            ShowZone(panel.Cards, "Graveyard", player.Graveyard, card => card.Name);
            ShowZone(panel.Cards, "Exile", player.Exile, card => card.Name);
        }

        /// <summary>Shows a zone that is not empty. Cards that look the same share one entry.</summary>
        private static void ShowZone(VisualElement parent, string title, IEnumerable<CardInstance> cards, Func<CardInstance, string> describe)
        {
            var groups = cards.GroupBy(card => (Text: describe(card), card.IsTapped, card.IsCommander)).ToList();
            if (groups.Count == 0) return;

            parent.Add(new Label($"{title} ({groups.Sum(g => g.Count())})"), "zone-title");
            var zone = parent.Add(new VisualElement(), "zone");
            foreach (var group in groups)
            {
                var label = zone.Add(new Label((group.Count() == 1 ? "" : $"{group.Count()} x ") + group.Key.Text), "card");
                label.EnableInClassList("card--tapped", group.Key.IsTapped);
                label.EnableInClassList("card--commander", group.Key.IsCommander);
            }
        }

        private static string DescribeCommander(PlayerState player, CardInstance card) =>
            $"{card.Name} {card.Face.ManaCost?.Text}" + (player.CommanderTaxByCardId.TryGetValue(card.InstanceId, out var tax) ? $" + {{{tax}}} tax" : "");

        private string DescribePermanent(CardInstance card)
        {
            var notes = GetNotes(card);
            return NameWithStats(card) + (notes.Count == 0 ? "" : $" ({string.Join(", ", notes)})");
        }

        private List<string> GetNotes(CardInstance card)
        {
            var notes = new List<string>();
            if (card.IsToken) notes.Add("token");
            if (card.IsCreature) notes.AddRange(card.Effective.Keywords.Distinct().Select(k => k.ToLowerInvariant()));
            if (card.ChosenType != null) notes.Add($"chose {card.ChosenType}");
            if (card.IsTapped) notes.Add("tapped");
            if (card.IsCreature && card.SummoningSickness) notes.Add("new");
            if (card.DamageMarked > 0) notes.Add($"{card.DamageMarked} damage");
            notes.AddRange(card.Counters.Where(c => c.Value > 0).Select(c => $"{c.Value} {c.Key}"));
            if (card.AttachedToId is int host) notes.Add($"on {State.GetCard(host).Name}");
            if (card.ProtectorId is int protector) notes.Add($"protected by {State.GetPlayer(protector).Name}");
            if (card.ControllerId != card.OwnerId) notes.Add($"owned by {State.GetPlayer(card.OwnerId).Name}");

            var attack = State.Combat?.Attackers.FirstOrDefault(a => a.CardId == card.InstanceId);
            if (attack != null) notes.Add($"attacks {NameOf(attack.Target)}");
            var blocked = State.Combat?.FindBlockedBy(card.InstanceId).Select(a => State.GetCard(a.CardId).Name).ToList();
            if (blocked?.Count > 0) notes.Add($"blocks {string.Join(" and ", blocked)}");
            return notes;
        }

        private static string NameWithStats(CardInstance card) =>
            card.IsCreature ? $"{card.Name} {card.Power}/{card.Toughness}" : card.Name;

        private string NameOf(GameTarget target) =>
            target.PlayerId is int player ? State.GetPlayer(player).Name : State.NameOf(target);

        private static string ToWords(TurnStep step) => Regex.Replace(step.ToString(), "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

        // ---------------------------------------------------------------- Interface

        private void BuildInterface(VisualElement root)
        {
            var toolbar = root.Add(new VisualElement(), "toolbar");
            if (_onClosed != null) toolbar.Add(new Button(Close) { text = "Back to Decks", name = "back-to-decks" }, "plain-button");
            _playerCount = toolbar.Add(new Button(ChangePlayerCount) { text = $"Players: {players}", name = "player-count" }, "plain-button");
            _seedField = toolbar.Add(new IntegerField("Seed") { value = seed, name = "seed" }, "text-field");
            _seedField.AddToClassList("seed-field");
            _decksField = toolbar.Add(new TextField("Archidekt decks (optional)")
            {
                name = "decks",
                value = string.Join(" ", _loadedDecks.Keys),
                tooltip = "Up to one link or ID per player, separated by spaces. Everyone else gets a mock deck."
            }, "text-field");
            _newGameButton = toolbar.Add(new Button(NewGame) { text = "New Game", name = "new-game" }, "primary-button");
            _coverageButton = toolbar.Add(new Button(CheckCoverage) { text = "Coverage", name = "coverage" }, "plain-button");
            _coverageButton.AddToClassList("coverage-button");
            _status = root.Add(new Label { name = "status" }, "status");
            BuildCoverageView(root);

            var columns = _gameView = root.Add(new VisualElement(), "columns");
            _playerArea = columns.Add(new VisualElement(), "players");

            var side = columns.Add(new VisualElement(), "side");
            _turn = side.Add(new Label { name = "turn" }, "turn");
            _prompt = side.Add(new Label { name = "prompt" }, "prompt");
            var shortcuts = side.Add(new VisualElement(), "shortcuts");
            _everyonePasses = shortcuts.Add(new Button(PassForEveryone) { text = "Everyone Passes", name = "everyone-passes" }, "primary-button");
            _everyonePasses.AddToClassList("shortcut--first");
            _nextTurn = shortcuts.Add(new Button(SkipToNextTurn) { text = "Skip to Next Turn", name = "next-turn" }, "primary-button");
            _actions = side.Add(new ScrollView { name = "actions" }, "actions");
            side.Add(new Label("Stack (top first)"), "side-title");
            _stack = side.Add(new ScrollView { name = "stack" }, "stack");
            side.Add(new Label("Log (newest first)"), "side-title");
            _log = side.Add(new ScrollView(), "log").Add(new Label { name = "log" }, "log-text");
        }

        private void ChangePlayerCount()
        {
            players = players == GameEngine.MaximumPlayers ? GameEngine.MinimumPlayers : players + 1;
            _playerCount.text = $"Players: {players}";
            SetStatus("Select New Game to play with this many players.");
        }

        private void BuildPlayerPanels()
        {
            _playerArea.Clear();
            _panels.Clear();
            VisualElement row = null;
            foreach (var player in State.Players)
            {
                if (player.PlayerId % 2 == 0) row = _playerArea.Add(new VisualElement(), "player-row");
                var root = row.Add(new VisualElement { name = "player-" + player.PlayerId }, "player");
                var header = root.Add(new VisualElement(), "player-header");
                header.Add(new Label(player.Name), "player-name");
                _panels.Add(new PlayerPanel
                {
                    PlayerId = player.PlayerId,
                    Root = root,
                    Tags = header.Add(new Label(), "player-tags"),
                    Life = header.Add(new Label(), "player-life"),
                    Counts = root.Add(new Label(), "player-detail"),
                    CommanderInfo = root.Add(new Label(), "player-detail"),
                    Cards = root.Add(new ScrollView(), "player-cards")
                });
            }
        }

        private void SetStatus(string message, bool isError = false)
        {
            _status.text = message;
            _status.EnableInClassList("status--error", isError);
        }
    }
}

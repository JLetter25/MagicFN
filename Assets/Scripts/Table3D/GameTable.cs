using System;
using System.Collections.Generic;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The game table for one person, against bots or friends on other computers, seen from straight above. It shows the
    /// state of the game with the card prefab, and submits its legal actions. The main menu comes first.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Commander/Game Table")]
    public sealed partial class GameTable : MonoBehaviour
    {
        private const string StyleSheetResource = "GameTable";

        /// <summary>
        /// Everything that lies on the table looks as if there were no perspective. A card that is lifted comes closer, and the
        /// lower the camera is, the more that can be seen.
        /// </summary>
        private const float CameraHeight = 12;

        /// <summary>A little room around the outermost cards.</summary>
        private const float Margin = 1.01f;

        /// <summary>A hiccup must not use up the time for a response.</summary>
        private const float LongestFrame = 0.1f;

        /// <summary>The others are on real time, also while this window is hidden and drawn only now and then.</summary>
        private const float LongestOnlineFrame = 1;

        [SerializeField, Tooltip("Assets/Prefabs/CardPrefab")]
        private GameObject cardPrefab;

        [SerializeField, Tooltip("Leave empty for the main camera. The table moves it so that everything is in view.")]
        private Camera tableCamera;

        [SerializeField, Tooltip("The background of the play mat. Leave empty for a plain one.")]
        private Texture2D playMatPicture;

        [SerializeField, Tooltip("A picture for each player, you first. Without one, the first letter of the name is shown.")]
        private Texture2D[] playerPictures = new Texture2D[0];

        [SerializeField, Range(0.1f, 5), Tooltip("How many seconds a bot waits before each thing it does.")]
        private float botSeconds = 0.8f;

        [SerializeField, Tooltip("For repeating a game: the same seed and decks always give the same shuffles. 0 shuffles anew for every game.")]
        private int fixedSeed;

        private readonly GameSetup _setup = new GameSetup();
        private DeckServices _services;
        private MainMenu _menu;
        private MatchMenu _match;
        private CardImages _images;
        private CardObjects _cardObjects;
        private PlayMat _playMat;

        /// <summary>What the camera shows at the table. In the menus it shows nothing, because the cards would shine through a little.</summary>
        private int _shownLayers;
        private Table _game;
        private TableView _shownView;
        private TableLayout _layout;
        private float _tableWidth = TableLayout.MinimumWidth;

        /// <summary>How large the table is on the screen when all of it is in view.</summary>
        private float _pixelsPerUnit = 1;
        private bool _isAtTable;
        private System.Exception _reportedFault;
        private bool _needsRefresh;

        private void OnEnable()
        {
            if (cardPrefab == null || (tableCamera == null && (tableCamera = Camera.main) == null))
            {
                Debug.LogError("The game table needs the card prefab and a camera.", this);
                enabled = false;
                return;
            }
            _shownLayers = tableCamera.cullingMask;
            _services = new DeckServices();
            _images = new CardImages(_services.Scryfall, () => _needsRefresh = true);
            _cardObjects = new CardObjects(cardPrefab, transform);
            _playMat = new PlayMat(transform, playMatPicture);
            _arrowObjects = new ArrowObjects(transform);
            _effects = new EffectLayer(transform);
            _art = new CardArt(_services.Scryfall);
            LoadStyles();
            LoadSettings();
            LoadOnline();
            LoadUpdates();
            ApplyScale();
            BuildInterface(GetComponent<UIDocument>().OpenScreen(StyleSheetResource, _panelSettings));
            OpenMenu();
        }

        private void OnDisable()
        {
            _isAtTable = false;
            if (_services != null && tableCamera != null) tableCamera.cullingMask = _shownLayers;
            UnloadUpdates();
            UnloadOnline();
            UnloadSettings();
            _menu?.Dispose();
            _menu = null;
            _match?.Dispose();
            _match = null;
            _art?.Dispose();
            _art = null;
            _game = null;
            _layout = null;
            _cardObjects?.Dispose();
            _cardObjects = null;
            _images?.Dispose();
            _images = null;
            _services?.Dispose();
            _services = null;
            _playMat?.Dispose();
            _playMat = null;
            UnloadStyles();
            _arrowObjects?.Dispose();
            _arrowObjects = null;
            _effects?.Dispose();
            _effects = null;
        }

        private void OnDestroy()
        {
            if (_panelSettings != null) Destroy(_panelSettings);
        }

        private void Update()
        {
            ApplyScale();
            ToggleSettingsWithEscape();
            var seconds = Mathf.Min(Time.deltaTime, LongestFrame);
            TickUpdates();
            TickOnline(Mathf.Min(Time.unscaledDeltaTime, LongestOnlineFrame));
            if (_game == null || !_isAtTable || IsWindowOpen) return;
            KeepKeysWorking();
            PressMainButtonWithSpace();
            // Nothing new happens before you have seen the last thing. Online it can happen, but it is shown after that.
            if (!IsOnlineGame && _game.Tick(_motion.IsBusy ? 0 : seconds)) _needsRefresh = true;
            if (!IsOnlineGame && _game.TakeNotice() is string notice) SetStatus(notice, isError: true);
            ReportFault();
            if (_needsRefresh && !(IsOnlineGame && _motion.IsBusy)) Refresh();
            Animate(seconds);
            TickEffects(seconds);
            if (_view.Tick(Time.unscaledDeltaTime)) PlaceCamera();
            ShowTime();
            ShowTurnTime();
            ShowGiveUp();
            ShowWordHelp();
            PlaySounds();
        }

        /// <summary>The players only read that something did not work. The log of the app has what is needed to repair it.</summary>
        private void ReportFault()
        {
            if (!(_game is TableGame game) || game.LastFault == _reportedFault) return;
            _reportedFault = game.LastFault;
            if (_reportedFault != null) Debug.LogException(_reportedFault);
        }

        // ---------------------------------------------------------------- The menus

        /// <summary>Leaves the table. With friends, that leads to where they are.</summary>
        private void OpenMenu()
        {
            if (_online.IsReady) OpenMatch();
            else OpenMainMenu();
        }

        /// <summary>A game that is not over waits at the table, and can be continued from both menus.</summary>
        private void OpenMainMenu()
        {
            HideTable();
            _match.Close();
            _menu.Open();
        }

        /// <param name="isForDecks">See <see cref="MatchMenu.Open"/>.</param>
        private void OpenMatch(bool isForDecks = false)
        {
            HideTable();
            _menu.Close();
            _match.Open(isForDecks);
        }

        private void HideTable()
        {
            _isAtTable = false;
            tableCamera.cullingMask = 0;
            _columns.style.display = DisplayStyle.None;
            _endPanel.Close();
        }

        private void ShowTable()
        {
            _isAtTable = true;
            tableCamera.cullingMask = _shownLayers;
            _menu.Close();
            _match.Close();
            _columns.style.display = DisplayStyle.Flex;
            _columns.Focus(); // For the keys.
        }

        /// <param name="practiceCards">See <see cref="GameSetup.CreateSeats"/>.</param>
        /// <param name="note">Something to know about this game, or nothing.</param>
        private void StartGame(IReadOnlyDictionary<string, CardDefinition> practiceCards, string note)
        {
            if (_online.IsOn)
            {
                if (!StartOnlineGame(practiceCards, note)) _match.ShowSetup(); // Somebody has just come or gone.
                return;
            }
            var seed = fixedSeed != 0 ? fixedSeed : new System.Random().Next(1, 1000000);
            var game = new TableGame(seed, _setup.CreateSeats(practiceCards), CreatePace(), _setup.CreateOptions());
            ShowGame(game, $"Newest first. You are Player 1. Seed {seed}", note);
        }

        private void ShowGame(Table game, string logTitle, string note)
        {
            _game = game;
            _logTitle.text = logTitle;
            _selected = null;
            _lastPreviewed = null;
            _shownLife.Clear();
            _commanders.Clear();
            _commanderCards.Clear();
            _endPanel.Close();
            StartStory();
            _view.ShowBoard();
            SetStatus(note);
            _match.Tell(""); // What was said about the others belongs to the game before.
            ShowTable();
            Refresh();
            ShowHelpOnce();
        }

        // ---------------------------------------------------------------- Acting

        private void Submit(TableAction action) => Do(() => _game.Submit(action));

        /// <summary>Does something that changes what the table shows, and shows it at once.</summary>
        private void Do(Func<ActionResult> act)
        {
            var result = act();
            SetStatus(result.IsAccepted ? "" : "Not allowed: " + result.Error, !result.IsAccepted);
            _selected = null;
            Refresh();
        }

        /// <summary>
        /// A card is played right away when that is all it can do. The abilities of permanents are listed first, because
        /// they can cost something, and so are the cards of a pile.
        /// </summary>
        private void SelectCard(TableCard card)
        {
            var actions = _game.GetActions(card);
            if (actions.Count == 1 && !actions[0].IsAbility && !IsPile(card) && _game.GetManaActions(card).Count == 0)
            {
                Submit(actions[0]);
                return;
            }
            if (SelectForCombat(card)) return;
            if (IsCardMenuOpen && _selected.CardIds[0] == card.CardIds[0])
            {
                CloseCardMenu(); // A second click takes the list away again.
                return;
            }
            if (actions.Count == 0 && _game.GetManaActions(card).Count == 0 && _game.ExplainWhyNotPlay(card) is string reason)
            {
                _selected = null;
                SetStatus(reason);
                Refresh();
                return;
            }
            if (actions.Count == 0 && _game.GetQuestion() != null && card.Zone == ZoneType.Battlefield)
            {
                SetStatus($"{card.Name} is not one of the answers. Click a glowing card, or a button.");
                return;
            }
            _selected = card.IsFaceUp && (IsPile(card) || HasMenu(card)) ? card : null;
            SetStatus(_selected != null || !card.IsFaceUp ? "" : $"{card.Name} has nothing to do right now.");
            if (actions.Count > 0) _game.Hold(); // Reading the list must not cost the time to respond.
            Refresh();
        }

        private static bool IsPile(TableCard card) => card.IsPile;

        /// <summary>Chooses the player as a target or to attack when that is the question, and otherwise looks at them closely.</summary>
        private void SelectPlayer(int playerId)
        {
            var actions = _game.GetActions(playerId);
            if (actions.Count > 0) Submit(actions[0]);
            else if (_game.FindCombatTarget(playerId) is GameTarget target) ChooseCombatTarget(target);
            else LookAt(playerId);
        }

        // ---------------------------------------------------------------- Showing the state

        private void Refresh()
        {
            _needsRefresh = false;
            ReturnToOwnCards();
            var view = _shownView = _game.GetView();
            _layout = new TableLayout(view, _tableWidth, _view.Seat, IsAskingOnTable);
            FindCommanders(view);
            ShowEvents();
            _playMat.Show(_layout.Areas, _layout.Mats, player => FindPicture(StyleKind.Mat, player));
            if (!_motion.IsBeforeHit) ShowTurn(view);
            ShowView();
            ShowLabels(view);
            ShowArrows();
            if (!_motion.IsBeforeHit || !_game.IsOver) ShowPanel(); // The end is not told before the last hit.
            ShowEnd(view);
            _images.ReleaseUnused();
            if (!_settings.IsOpen) _stylePictures.ReleaseUnused(); // The settings show more of them than the table.
        }
    }
}

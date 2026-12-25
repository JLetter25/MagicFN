using System;
using System.Collections.Generic;
using Commander.Client;
using Commander.Core.Engine;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The game table for one person against bots, seen from straight above. It shows the rules engine's state with the
    /// card prefab, and submits its legal actions. The main menu comes first.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Commander/Game Table")]
    public sealed partial class GameTable : MonoBehaviour
    {
        private const string StyleSheetResource = "GameTable";
        private const float CameraHeight = 20;

        /// <summary>A little room around the outermost cards.</summary>
        private const float Margin = 1.01f;

        /// <summary>A hiccup must not use up the time for a response.</summary>
        private const float LongestFrame = 0.1f;
        private static readonly Color TableColor = new Color(0.10f, 0.20f, 0.17f);

        [SerializeField, Tooltip("Assets/Prefabs/CardPrefab")]
        private GameObject cardPrefab;

        [SerializeField, Tooltip("Leave empty for the main camera. The table moves it so that everything is in view.")]
        private Camera tableCamera;

        [SerializeField, Range(0.1f, 5), Tooltip("How many seconds a bot waits before each thing it does.")]
        private float botSeconds = 0.8f;

        [SerializeField, Tooltip("For repeating a game: the same seed and decks always give the same shuffles. 0 shuffles anew for every game.")]
        private int fixedSeed;

        private readonly GameSetup _setup = new GameSetup();
        private DeckServices _services;
        private MainMenu _menu;
        private CardImages _images;
        private CardObjects _cardObjects;
        private GameObject _surface;
        private Material _surfaceMaterial;
        private TableGame _game;
        private TableLayout _layout;
        private float _tableWidth = TableLayout.MinimumWidth;
        private bool _isAtTable;
        private bool _needsRefresh;

        private void OnEnable()
        {
            if (cardPrefab == null || (tableCamera == null && (tableCamera = Camera.main) == null))
            {
                Debug.LogError("The game table needs the card prefab and a camera.", this);
                enabled = false;
                return;
            }
            _services = new DeckServices();
            _images = new CardImages(_services.Scryfall, () => _needsRefresh = true);
            _cardObjects = new CardObjects(cardPrefab, transform);
            CreateSurface();
            LoadSettings();
            BuildInterface(GetComponent<UIDocument>().OpenScreen(StyleSheetResource));
            OpenMenu();
        }

        private void OnDisable()
        {
            _isAtTable = false;
            UnloadSettings();
            _menu?.Dispose();
            _menu = null;
            _game = null;
            _layout = null;
            _cardObjects?.Dispose();
            _cardObjects = null;
            _images?.Dispose();
            _images = null;
            _services?.Dispose();
            _services = null;
            if (_surface != null) Destroy(_surface);
            if (_surfaceMaterial != null) Destroy(_surfaceMaterial);
            if (tableCamera != null) tableCamera.rect = new Rect(0, 0, 1, 1);
        }

        private void Update()
        {
            ToggleSettingsWithEscape();
            if (_game == null || !_isAtTable || _settings.IsOpen) return;
            if (_game.Tick(Mathf.Min(Time.deltaTime, LongestFrame))) _needsRefresh = true;
            if (_needsRefresh) Refresh();
            ShowTime();
            ShowTurnTime();
            PlaySounds();
        }

        private void CreateSurface()
        {
            _surface = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _surface.name = "Table";
            _surface.transform.SetParent(transform, worldPositionStays: false);
            // Unity's plane is 10 units wide. The table goes on beyond the camera's view.
            _surface.transform.localScale = new Vector3(8, 1, 3);
            _surfaceMaterial = _cardObjects.CreateMaterial(TableColor, null);
            _surface.GetComponent<Renderer>().sharedMaterial = _surfaceMaterial;
        }

        // ---------------------------------------------------------------- The menu

        /// <summary>A game that is not over waits at the table, and can be continued from the menu.</summary>
        private void OpenMenu()
        {
            _isAtTable = false;
            _columns.style.display = DisplayStyle.None;
            _menu.Open(canContinue: _game != null && !_game.IsOver);
        }

        private void ShowTable()
        {
            _isAtTable = true;
            _menu.Close();
            _columns.style.display = DisplayStyle.Flex;
        }

        /// <param name="seats">You and the bots.</param>
        /// <param name="note">Something to know about this game, or nothing.</param>
        private void StartGame(IReadOnlyList<PlayerSeat> seats, string note)
        {
            var seed = fixedSeed != 0 ? fixedSeed : new System.Random().Next(1, 1000000);
            _game = new TableGame(seed, seats, CreatePace(), new GameOptions { Rules = _setup.Match.CreateRules() });
            _logTitle.text = $"Log (newest first), you are Player 1, seed {seed}";
            _selected = null;
            _lastPreviewed = null;
            SetStatus(note);
            ShowTable();
            Refresh();
        }

        // ---------------------------------------------------------------- Acting

        private void Submit(TableAction action) => Do(() => _game.Submit(action.Action));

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
            if (actions.Count == 1 && !(actions[0].Action is ActivateAbility) && !IsPile(card))
            {
                Submit(actions[0]);
                return;
            }
            if (_game.CanPick(card)) _game.Pick(card);
            else _selected = card.IsFaceUp ? card : null;
            if (actions.Count > 0) _game.Hold(); // Reading the list must not cost the time to respond.
            Refresh();
        }

        private static bool IsPile(TableCard card) => card.Zone == ZoneType.Graveyard || card.Zone == ZoneType.Exile;

        private void SelectPlayer(int playerId)
        {
            var actions = _game.GetActions(playerId);
            if (actions.Count > 0) Submit(actions[0]);
        }

        // ---------------------------------------------------------------- Showing the state

        private void Refresh()
        {
            _needsRefresh = false;
            var view = _game.GetView();
            _layout = new TableLayout(view, _tableWidth);
            _cardObjects.Show(_layout.Cards, _images);
            ShowTurn();
            ShowLabels(view);
            ShowPanel();
            _images.ReleaseUnused();
        }

        /// <summary>Points the camera straight down, and makes the table as wide as the space next to the side panel.</summary>
        private void FrameTable()
        {
            var screen = _root.worldBound;
            var area = _tableArea.worldBound;
            if (!(screen.width > 0 && screen.height > 0 && area.width > 0 && area.height > 0)) return;
            tableCamera.rect = new Rect((area.xMin - screen.xMin) / screen.width, (screen.yMax - area.yMax) / screen.height,
                area.width / screen.width, area.height / screen.height);

            var shape = area.width / area.height;
            _tableWidth = Mathf.Max(TableLayout.MinimumWidth, TableLayout.TableDepth * shape);
            tableCamera.orthographic = true;
            tableCamera.orthographicSize = Mathf.Max(TableLayout.TableDepth, _tableWidth / shape) / 2 * Margin;
            tableCamera.transform.SetPositionAndRotation(transform.position + transform.up * CameraHeight, transform.rotation * Quaternion.Euler(90, 0, 0));
            if (_game != null) Refresh();
        }
    }
}

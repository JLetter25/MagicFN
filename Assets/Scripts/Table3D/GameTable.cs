using System;
using System.Linq;
using Commander.Client;
using Commander.Core.Engine;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The game table for players who share one screen. It shows the rules engine's state with the card prefab, and
    /// submits its legal actions. Only the hand of the player who has the screen is open. The main menu comes first.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    [AddComponentMenu("Commander/Game Table")]
    public sealed partial class GameTable : MonoBehaviour
    {
        private const string StyleSheetResource = "GameTable";
        private static readonly Color TableColor = new Color(0.10f, 0.20f, 0.17f);

        [SerializeField, Tooltip("Assets/Prefabs/CardPrefab")]
        private GameObject cardPrefab;

        [SerializeField, Tooltip("Leave empty for the main camera. The table moves it so that everything is in view.")]
        private Camera tableCamera;

        [SerializeField, Range(30, 90), Tooltip("How steeply the camera looks down. 90 is straight from above.")]
        private float cameraAngle = 68;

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
            BuildInterface(GetComponent<UIDocument>().OpenScreen(StyleSheetResource));
            OpenMenu();
        }

        private void OnDisable()
        {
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
            if (_needsRefresh && _game != null) Refresh();
        }

        private void CreateSurface()
        {
            _surface = GameObject.CreatePrimitive(PrimitiveType.Plane);
            _surface.name = "Table";
            _surface.transform.SetParent(transform, worldPositionStays: false);
            // Unity's plane is 10 units wide. The table goes on beyond the camera's view.
            _surface.transform.localScale = new Vector3(TableLayout.TableWidth / 5, 1, TableLayout.TableDepth / 5);
            _surfaceMaterial = _cardObjects.CreateMaterial(TableColor, null);
            _surface.GetComponent<Renderer>().sharedMaterial = _surfaceMaterial;
        }

        // ---------------------------------------------------------------- The menu

        /// <summary>A game that is not over waits at the table, and can be continued from the menu.</summary>
        private void OpenMenu()
        {
            _columns.style.display = DisplayStyle.None;
            _menu.Open(canContinue: _game != null && !_game.State.IsGameOver);
        }

        private void ShowTable()
        {
            _menu.Close();
            _columns.style.display = DisplayStyle.Flex;
        }

        private void StartGame()
        {
            var seed = fixedSeed != 0 ? fixedSeed : new System.Random().Next(1, 1000000);
            _game = new TableGame(seed, _setup.CreateSeats());
            _selected = null;
            _logTitle.text = $"Log (newest first), seed {seed}";
            SetStatus("");
            ShowTable();
            Refresh();
        }

        // ---------------------------------------------------------------- Acting

        private void Submit(GameAction action)
        {
            var result = _game.Submit(action);
            SetStatus(result.IsAccepted ? "" : "Not allowed: " + result.Error, !result.IsAccepted);
            Change(() => { });
        }

        /// <summary>Does something that changes what the table shows, and shows it at once.</summary>
        private void Change(Action change)
        {
            change();
            _selected = null;
            Refresh();
        }

        /// <summary>A card with a single use is used right away. Otherwise its uses are listed.</summary>
        private void SelectCard(TableCard card)
        {
            var actions = _game.GetActions(card);
            if (_game.CanPick(card)) Change(() => _game.Pick(card));
            else if (actions.Count == 1) Submit(actions[0].Action);
            else
            {
                _selected = card.IsFaceUp ? card : null;
                Refresh();
            }
        }

        // ---------------------------------------------------------------- Showing the state

        private void Refresh()
        {
            _needsRefresh = false;
            var view = _game.GetView();
            _layout = new TableLayout(view, _game.NearPlayerId);
            _cardObjects.Show(_layout.Cards, _images);
            _images.ReleaseUnused();
            ShowLabels(view);
            ShowPanel();
        }

        /// <summary>Moves the camera back until the whole table fits next to the side panel.</summary>
        private void FrameTable()
        {
            var screen = _root.worldBound;
            var area = _tableArea.worldBound;
            if (!(screen.width > 0 && screen.height > 0 && area.width > 0 && area.height > 0)) return;
            tableCamera.rect = new Rect((area.xMin - screen.xMin) / screen.width, (screen.yMax - area.yMax) / screen.height,
                area.width / screen.width, area.height / screen.height);

            const float halfWidth = TableLayout.TableWidth / 2;
            const float halfDepth = TableLayout.TableDepth / 2;
            var corners = new[]
            {
                new Vector3(-halfWidth, 0, -halfDepth), new Vector3(halfWidth, 0, -halfDepth),
                new Vector3(-halfWidth, 0, halfDepth), new Vector3(halfWidth, 0, halfDepth)
            }.Select(transform.TransformPoint).ToList();
            var view = tableCamera.transform;
            view.rotation = transform.rotation * Quaternion.Euler(cameraAngle, 0, 0);
            for (var distance = 5f; distance < 60; distance += 0.1f)
            {
                view.position = transform.position - view.forward * distance;
                if (corners.All(IsInView)) break;
            }
            if (_layout != null) PlaceLabels();
        }

        private bool IsInView(Vector3 point)
        {
            var place = tableCamera.WorldToViewportPoint(point);
            return place.z > 0 && place.x >= 0 && place.x <= 1 && place.y >= 0 && place.y <= 1;
        }
    }
}

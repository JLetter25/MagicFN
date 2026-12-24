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
    /// The game table for players who share one screen. It shows the rules engine's state with the card prefab, and
    /// submits its legal actions. Only the hand of the player who has the screen is open.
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

        [SerializeField, Range(GameEngine.MinimumPlayers, GameEngine.MaximumPlayers)]
        private int players = GameEngine.MaximumPlayers;

        [SerializeField, Tooltip("The same seed and decks always give the same shuffles.")]
        private int seed = 1;

        private DeckServices _services;
        private CancellationTokenSource _loadCancellation;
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
            NewGame();
        }

        private void OnDisable()
        {
            CancelLoading();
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

        // ---------------------------------------------------------------- Starting a game

        private async void NewGame()
        {
            CancelLoading();
            var source = _loadCancellation = new CancellationTokenSource();
            var token = source.Token;
            _newGameButton.SetEnabled(false);
            try
            {
                var seats = MockDecks.CreateSeats(players).ToList();
                var links = _decksField.value.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (var i = 0; i < Math.Min(links.Length, seats.Count); i++)
                {
                    SetStatus($"Loading deck {i + 1} of {Math.Min(links.Length, seats.Count)}...");
                    seats[i] = await LoadSeatAsync(seats[i].Name, links[i], token);
                }
                if (!int.TryParse(_seedField.value, out seed))
                {
                    SetStatus("The seed has to be a whole number.", isError: true);
                    return;
                }
                _game = new TableGame(seed, seats);
                _selected = null;
                SetStatus(links.Length == 0 ? "Playing with the built-in mock decks." : "");
                Refresh();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The table was closed.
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
                if (_loadCancellation == source) _newGameButton.SetEnabled(true);
            }
        }

        private async Task<PlayerSeat> LoadSeatAsync(string playerName, string link, CancellationToken token)
        {
            var deck = await _services.Importer.ImportAsync(link, null, token);
            var cards = await _services.Scryfall.ResolveAsync(deck.AllEntries, null, token);
            token.ThrowIfCancellationRequested();
            return PlayerSeat.FromDeck(playerName, deck, cards.Cards);
        }

        private void CancelLoading()
        {
            _loadCancellation?.Cancel();
            _loadCancellation?.Dispose();
            _loadCancellation = null;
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

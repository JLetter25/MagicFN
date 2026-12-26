using System.Linq;
using Commander.Client;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    // The ways to look at the table: the full board, one player, or freely with the mouse. Each has a key and a button.
    public sealed partial class GameTable
    {
        private const float ZoomPerStep = 1.12f;

        private readonly TableCamera _view = new TableCamera();
        private Button _boardButton;
        private Button _playerButton;
        private Button _freeButton;
        private PanelSettings _panelSettings;
        private (int Width, int Height, int Percent) _scaledFor;

        /// <summary>The mouse button that moves the table, while it is held down.</summary>
        private int? _dragButton;

        /// <summary>What the last look at the game wanted from you, to notice when that changes.</summary>
        private (bool IsResponding, DecisionType Decision) _lastNeed;

        private void BuildViewButtons(VisualElement bar)
        {
            var views = bar.Add(new VisualElement(), "views");
            _boardButton = views.Add(new Button(ShowBoard) { text = "Full board (B)", name = "view-board" }, "view");
            _playerButton = views.Add(new Button(LookAtNextPlayer) { name = "view-player", tooltip = "Or select a player's name." }, "view");
            _freeButton = views.Add(new Button(ShowFree) { text = "Free (F)", name = "view-free", tooltip = "Scroll to zoom, and drag the table to move it." }, "view");
        }

        private void ShowBoard()
        {
            _view.ShowBoard();
            Refresh();
        }

        private void ShowFree()
        {
            _view.ShowFree();
            Refresh();
        }

        /// <summary>A second time goes back to the full board.</summary>
        private void LookAt(int seat)
        {
            if (seat >= _shownView.Seats.Count) return;
            if (_view.Seat == seat) _view.ShowBoard();
            else _view.ShowPlayer(seat);
            Refresh();
        }

        /// <summary>First the opponents, then you, then the full board.</summary>
        private void LookAtNextPlayer()
        {
            var seats = _shownView.Seats.Where(p => !p.HasLost).Select(p => p.PlayerId).OrderBy(id => id == TableGame.You).ThenBy(id => id).ToList();
            var next = _view.Seat is int seat ? seats.IndexOf(seat) + 1 : 0;
            if (next < seats.Count) _view.ShowPlayer(seats[next]);
            else _view.ShowBoard();
            Refresh();
        }

        /// <summary>When your own cards are suddenly needed, such as for a response or for blocks, they come into view.</summary>
        private void ReturnToOwnCards()
        {
            var need = (_game.IsResponding, _game.IsWaitingForYou ? _game.YourDecision : DecisionType.None);
            var isNew = need != _lastNeed && (need.IsResponding || need.Item2 == DecisionType.DeclareAttackers || need.Item2 == DecisionType.DeclareBlockers);
            _lastNeed = need;
            if (isNew && _view.Seat != _game.NearSeat) _view.ShowBoard();
        }

        private void ShowView()
        {
            _boardButton.EnableInClassList("view--on", _view.Mode == TableCameraMode.Board);
            _playerButton.EnableInClassList("view--on", _view.Mode == TableCameraMode.Player);
            _playerButton.text = _view.Seat is int seat ? $"{NameOf(seat)} ({seat + 1})" : $"One player (1-{_shownView.Seats.Count})";
            _freeButton.EnableInClassList("view--on", _view.Mode == TableCameraMode.Free);
        }

        private void RegisterViewInput()
        {
            _columns.focusable = true;
            _columns.RegisterCallback<KeyDownEvent>(e =>
            {
                if (_game == null || IsWindowOpen || _endPanel.IsOpen || e.commandKey || e.ctrlKey || e.altKey) return;
                if (e.keyCode == KeyCode.B) ShowBoard();
                else if (e.keyCode == KeyCode.F) ShowFree();
                else if (e.keyCode == KeyCode.L) ToggleLog();
                else if (e.keyCode == KeyCode.H) _help.Open();
                else if (e.keyCode == KeyCode.S) OpenStats();
                else if (e.keyCode == KeyCode.E) ToggleEveryStep();
                else if (e.keyCode == KeyCode.W) StopTime();
                else if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha4) LookAt(e.keyCode - KeyCode.Alpha1);
                else return;
                e.StopPropagation();
            });
            _tableArea.RegisterCallback<WheelEvent>(e =>
            {
                if (_game == null) return;
                var mode = _view.Mode;
                var place = ToTable(_tableArea.WorldToLocal(e.mousePosition));
                _view.ZoomAt(place.x, place.y, Mathf.Pow(ZoomPerStep, -Mathf.Clamp(e.delta.y, -3, 3)), _tableWidth);
                if (_view.Mode != mode) Refresh();
                e.StopPropagation();
            });
            // The left button moves the table only next to the cards, and the others do it everywhere.
            _tableArea.RegisterCallback<PointerDownEvent>(e =>
            {
                if (_view.Mode != TableCameraMode.Free || (e.button == 0 && e.target != _tableArea)) return;
                _dragButton = e.button;
                _tableArea.CapturePointer(e.pointerId);
            });
            _tableArea.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_dragButton == null) return;
                var scale = _pixelsPerUnit * _view.Zoom;
                _view.MoveBy(-e.deltaPosition.x / scale, e.deltaPosition.y / scale, _tableWidth);
                PlaceCamera();
            });
            _tableArea.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == _dragButton) _tableArea.ReleasePointer(e.pointerId);
            });
            _tableArea.RegisterCallback<PointerCaptureOutEvent>(_ => _dragButton = null);
        }

        /// <summary>Text and buttons keep a good size on every screen. Call it in every frame, because a window can change at any time.</summary>
        private void ApplyScale()
        {
            var size = (Screen.width, Screen.height, _local.InterfaceSize);
            if (size == _scaledFor) return;
            _scaledFor = size;
            if (_panelSettings == null) _panelSettings = Commander.Client.VisualElementExtensions.CopyPanelSettings();
            _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panelSettings.scale = ScreenScale.Find(size.Item1, size.Item2, size.Item3);
        }

        /// <summary>
        /// Makes the table as wide as the space next to the side panel. The play mat goes on behind the panel.
        /// </summary>
        private void FrameTable()
        {
            var screen = _root.worldBound;
            var area = _tableArea.worldBound;
            if (!(screen.width > 0 && screen.height > 0 && area.width > 0 && area.height > 0)) return;
            _tableWidth = Mathf.Max(TableLayout.MinimumWidth, TableLayout.TableDepth * area.width / area.height);
            _pixelsPerUnit = Mathf.Min(area.height / TableLayout.TableDepth, area.width / _tableWidth) / Margin;

            var size = screen.size / _pixelsPerUnit;
            var middle = GetScreenMiddle() / _pixelsPerUnit;
            _playMat.Resize(new Rect(middle.x - size.x / 2, middle.y - size.y / 2, size.x, size.y));
            if (_game != null) Refresh();
            PlaceCamera();
        }

        /// <summary>From the middle of the table's part of the screen to the middle of the screen, with Y going up.</summary>
        private Vector2 GetScreenMiddle()
        {
            var way = _root.worldBound.center - _tableArea.worldBound.center;
            return new Vector2(way.x, -way.y);
        }

        /// <summary>Points the camera straight down, and puts the text where the cards are.</summary>
        private void PlaceCamera()
        {
            var scale = _pixelsPerUnit * _view.Zoom;
            var middle = FindCameraPlace();
            var place = new Vector3(middle.x, CameraHeight, middle.y);
            // What lies on the table is where it would be without perspective.
            tableCamera.orthographic = false;
            tableCamera.fieldOfView = 2 * Mathf.Atan(_root.worldBound.height / scale / 2 / CameraHeight) * Mathf.Rad2Deg;
            tableCamera.clearFlags = CameraClearFlags.SolidColor;
            tableCamera.backgroundColor = Backdrop.Edge;
            tableCamera.transform.SetPositionAndRotation(transform.TransformPoint(place), transform.rotation * Quaternion.Euler(90, 0, 0));
            if (_layout != null) PlaceLabels();
        }

        /// <summary>From a place on the table to one in the interface, which counts from the upper left.</summary>
        private Vector2 ToTableArea(float x, float z)
        {
            var scale = _pixelsPerUnit * _view.Zoom;
            return _tableArea.layout.size / 2 + new Vector2((x - _view.X - _effects.Shake.x) * scale, (_view.Z + _effects.Shake.y - z) * scale);
        }

        private Vector2 ToTable(Vector2 place)
        {
            var way = (place - _tableArea.layout.size / 2) / (_pixelsPerUnit * _view.Zoom);
            return new Vector2(_view.X + way.x + _effects.Shake.x, _view.Z - way.y + _effects.Shake.y);
        }
    }
}

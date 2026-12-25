using System;

namespace Commander.Table3D
{
    /// <summary>The ways to look at the table.</summary>
    public enum TableCameraMode
    {
        /// <summary>Everybody's cards, with your own as the largest.</summary>
        Board,

        /// <summary>One player has the table, and your hand stays.</summary>
        Player,

        /// <summary>You move over the table and zoom yourself.</summary>
        Free
    }

    /// <summary>
    /// Which part of the table is in view. It is always seen straight from above. Going from one place to another takes a
    /// moment, so that you can follow it.
    /// </summary>
    public sealed class TableCamera
    {
        public const float MaximumZoom = 4;

        /// <summary>About how many seconds it takes to get most of the way.</summary>
        private const float Smoothness = 0.09f;

        private float _x;
        private float _z;
        private float _zoom = 1;

        public TableCameraMode Mode { get; private set; }

        /// <summary>The player to look at closely, or null.</summary>
        public int? Seat { get; private set; }

        /// <summary>The middle of what is in view.</summary>
        public float X { get; private set; }
        public float Z { get; private set; }

        /// <summary>1 shows the whole table, and 2 half of its width and depth.</summary>
        public float Zoom { get; private set; } = 1;

        public void ShowBoard()
        {
            Mode = TableCameraMode.Board;
            Seat = null;
            (_x, _z, _zoom) = (0, 0, 1);
        }

        public void ShowPlayer(int seat)
        {
            ShowBoard();
            Mode = TableCameraMode.Player;
            Seat = seat;
        }

        /// <summary>Starts from the full board, a little closer.</summary>
        public void ShowFree()
        {
            if (Mode == TableCameraMode.Free) return;
            ShowBoard();
            Mode = TableCameraMode.Free;
            _zoom = 1.5f;
        }

        /// <summary>
        /// Zooms in or out, and keeps the given place where it is on the screen. This also starts the free view, and all the
        /// way out is the full board again.
        /// </summary>
        /// <param name="factor">More than 1 to come closer.</param>
        public void ZoomAt(float x, float z, float factor, float tableWidth)
        {
            if (Mode != TableCameraMode.Free)
            {
                if (factor <= 1) return;
                ShowBoard();
                Mode = TableCameraMode.Free;
            }
            var zoom = Clamp(_zoom * factor, 1, MaximumZoom);
            var share = _zoom / zoom;
            (_x, _z, _zoom) = (x + (_x - x) * share, z + (_z - z) * share, zoom);
            StayOnTable(tableWidth);
            if (zoom <= 1) ShowBoard();
        }

        /// <summary>Moves what is in view, in the free view only.</summary>
        public void MoveBy(float x, float z, float tableWidth)
        {
            if (Mode != TableCameraMode.Free) return;
            _x += x;
            _z += z;
            StayOnTable(tableWidth);
            // The table has to stick to the mouse.
            (X, Z) = (_x, _z);
        }

        /// <returns>True when something moved.</returns>
        public bool Tick(float seconds)
        {
            if (X == _x && Z == _z && Zoom == _zoom) return false;
            var share = 1 - (float)Math.Exp(-seconds / Smoothness);
            X += (_x - X) * share;
            Z += (_z - Z) * share;
            Zoom += (_zoom - Zoom) * share;
            if (Math.Abs(X - _x) + Math.Abs(Z - _z) + Math.Abs(Zoom - _zoom) < 0.002f) (X, Z, Zoom) = (_x, _z, _zoom);
            return true;
        }

        private void StayOnTable(float tableWidth)
        {
            var (x, z) = (tableWidth / 2 * (1 - 1 / _zoom), TableLayout.TableDepth / 2 * (1 - 1 / _zoom));
            _x = Clamp(_x, -x, x);
            _z = Clamp(_z, -z, z);
        }

        private static float Clamp(float value, float least, float most) => Math.Max(least, Math.Min(most, value));
    }
}

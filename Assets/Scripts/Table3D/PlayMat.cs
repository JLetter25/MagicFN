using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>What the cards lie on: a picture, and the marked places for each kind of card.</summary>
    internal sealed class PlayMat : IDisposable
    {
        private const float Corner = 0.09f;
        private const float LineWidth = 0.018f;

        /// <summary>A picture is darkened, so that the cards stand out from it.</summary>
        private static readonly Color PictureColor = new Color(0.62f, 0.62f, 0.66f);
        private static readonly Color PlaceColor = new Color(0.02f, 0.04f, 0.08f, 0.32f);
        private static readonly Color SeatColor = new Color(0.02f, 0.04f, 0.08f, 0.24f);

        /// <summary>It looks brighter than its share says, because Unity mixes light instead of screen colors.</summary>
        private static readonly Color LineColor = new Color(0.70f, 0.80f, 1f, 0.075f);

        private readonly Texture2D _picture;
        private readonly Texture2D _ownBackground;
        private readonly Material _backgroundMaterial;
        private readonly Material _placeMaterial;
        private readonly Mesh _backgroundMesh;
        private readonly Mesh _placeMesh;
        private readonly GameObject _root;
        private readonly Transform _background;
        private List<Rect> _shown = new List<Rect>();

        /// <param name="picture">The background, or null for a plain one.</param>
        public PlayMat(Transform parent, Texture2D picture)
        {
            _picture = picture;
            _ownBackground = picture == null ? Backdrop.Create() : null;
            _root = new GameObject("Play Mat");
            _root.transform.SetParent(parent, worldPositionStays: false);

            var square = new FlatShapes();
            square.AddBox(new Rect(-0.5f, -0.5f, 1, 1), Vector2.zero, Color.white);
            _backgroundMesh = square.ToMesh();
            _backgroundMaterial = FlatShapes.CreateMaterial(picture == null ? Color.white : PictureColor, picture == null ? _ownBackground : picture);
            _background = FlatShapes.CreateObject("Background", _root.transform, _backgroundMesh, _backgroundMaterial, -2).transform;
            _placeMesh = new Mesh { hideFlags = HideFlags.DontSave };
            _placeMaterial = FlatShapes.CreateMaterial(Color.white);
            FlatShapes.CreateObject("Places", _root.transform, _placeMesh, _placeMaterial, -1);
        }

        /// <summary>Makes the background as large as the screen. A picture reaches beyond it rather than being stretched.</summary>
        public void Resize(Rect area)
        {
            var size = area.size;
            if (_picture != null)
            {
                var shape = (float)_picture.width / _picture.height;
                size = new Vector2(Mathf.Max(size.x, size.y * shape), Mathf.Max(size.y, size.x / shape));
            }
            _background.localPosition = new Vector3(area.center.x, 0, area.center.y);
            _background.localScale = new Vector3(size.x, 1, size.y);
        }

        public void Show(IReadOnlyList<AreaPlacement> areas)
        {
            var places = areas.Select(a => Rect.MinMaxRect(a.Left, a.Bottom, a.Right, a.Top)).ToList();
            if (places.SequenceEqual(_shown)) return;
            _shown = places;
            var shapes = new FlatShapes();
            for (var i = 0; i < areas.Count; i++)
            {
                var isSeat = areas[i].Area == MatArea.Seat;
                shapes.AddBox(places[i], Vector2.one * Corner, isSeat ? SeatColor : PlaceColor);
                if (!isSeat) shapes.AddBorder(places[i], Corner, LineWidth, LineColor, LineColor);
            }
            shapes.WriteTo(_placeMesh);
        }

        public void Dispose()
        {
            if (_root != null) Object.Destroy(_root);
            foreach (var item in new Object[] { _ownBackground, _backgroundMaterial, _placeMaterial, _backgroundMesh, _placeMesh })
            {
                if (item != null) Object.Destroy(item);
            }
        }
    }
}

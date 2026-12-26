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
        private const float LineWidth = 0.014f;
        private const float SeatLineWidth = 0.035f;

        /// <summary>A picture is darkened, so that the cards stand out from it.</summary>
        private static readonly Color PictureColor = new Color(0.62f, 0.62f, 0.66f);
        private static readonly Color PlaceColor = new Color(0.01f, 0.02f, 0.05f, 0.30f);
        private static readonly Color SeatTopColor = new Color(0.01f, 0.02f, 0.05f, 0.52f);
        private static readonly Color SeatBottomColor = new Color(0.01f, 0.02f, 0.05f, 0.16f);
        private static readonly Color RowColor = new Color(0.01f, 0.02f, 0.05f, 0.14f);

        /// <summary>It looks brighter than its share says, because Unity mixes light instead of screen colors.</summary>
        private static readonly Color LineColor = new Color(0.80f, 0.86f, 1f, 0.06f);

        /// <summary>The circles and the star in the middle of your side.</summary>
        private static readonly Color OrnamentColor = new Color(0.85f, 0.90f, 1f, 0.022f);
        private const float OrnamentSize = 1.95f;

        /// <summary>The same as player-color-0 and so on in GameTable.uss.</summary>
        private static readonly Color[] PlayerColors =
        {
            new Color32(255, 184, 77, 255), new Color32(134, 167, 255, 255), new Color32(255, 143, 177, 255), new Color32(112, 217, 164, 255)
        };

        private readonly Texture2D _picture;
        private Texture2D _ownBackground;
        private string _ownColors = "";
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

        /// <summary>Lights a mat without a picture in the colors of your commander.</summary>
        /// <param name="colors">Letters from WUBRG.</param>
        public void SetColors(IReadOnlyList<string> colors)
        {
            var key = Backdrop.GetKey(colors);
            if (_picture != null || key == _ownColors) return;
            _ownColors = key;
            Object.Destroy(_ownBackground);
            _backgroundMaterial.mainTexture = _ownBackground = Backdrop.Create(colors);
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
                switch (areas[i].Area)
                {
                    case MatArea.Seat:
                        shapes.AddBox(places[i], Vector2.one * Corner, SeatBottomColor, SeatTopColor);
                        // A line in the player's color tells whose place it is.
                        var line = new Rect(places[i].x + Corner, places[i].y, places[i].width - 2 * Corner, SeatLineWidth);
                        var color = PlayerColors[areas[i].PlayerId % PlayerColors.Length];
                        shapes.AddBox(line, Vector2.one * SeatLineWidth / 2, new Color(color.r, color.g, color.b, 0.35f));
                        break;
                    case MatArea.Creatures:
                        AddOrnament(shapes, places[i].center);
                        break;
                    case MatArea.Lands:
                    case MatArea.Support:
                        shapes.AddBox(places[i], Vector2.one * Corner, RowColor);
                        break;
                    case MatArea.Hand:
                        break;
                    default:
                        // Piles are the places that stay when they are empty.
                        shapes.AddBox(places[i], Vector2.one * Corner, PlaceColor);
                        shapes.AddBorder(places[i], Corner, LineWidth, LineColor, LineColor);
                        break;
                }
            }
            shapes.WriteTo(_placeMesh);
        }

        /// <summary>Your side is mostly empty when a game begins, so something quiet is there to look at.</summary>
        private static void AddOrnament(FlatShapes shapes, Vector2 center)
        {
            shapes.AddRing(center, OrnamentSize, 0.03f, OrnamentColor);
            shapes.AddRing(center, OrnamentSize * 0.94f, 0.012f, OrnamentColor);
            shapes.AddRing(center, OrnamentSize * 0.52f, 0.018f, OrnamentColor);
            var dark = new Color(OrnamentColor.r, OrnamentColor.g, OrnamentColor.b, OrnamentColor.a * 0.45f);
            shapes.AddStar(center, Vector2.one * OrnamentSize * 0.9f, 0.24f, OrnamentColor, dark);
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

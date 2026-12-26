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

        /// <summary>The dark rubber under a mat, which can be seen around it.</summary>
        private const float EdgeWidth = 0.035f;
        private const float MatCorner = 0.16f;
        private static readonly Color EdgeColor = new Color(0.03f, 0.03f, 0.035f);

        /// <summary>On a picture the places are darker and have thin tan lines, as on a printed mat.</summary>
        private static readonly Color PrintedLineColor = new Color(0.85f, 0.78f, 0.58f, 0.20f);
        private static readonly Color PrintedPlaceColor = new Color(0.01f, 0.015f, 0.03f, 0.42f);
        private static readonly Color PrintedRowColor = new Color(0.01f, 0.015f, 0.03f, 0.30f);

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
        private readonly Mesh _edgeMesh;
        private readonly List<(GameObject Object, Mesh Mesh, Material Material)> _mats = new List<(GameObject, Mesh, Material)>();
        private List<Rect> _shown = new List<Rect>();
        private List<Texture2D> _shownPictures = new List<Texture2D>();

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
            _background = FlatShapes.CreateObject("Background", _root.transform, _backgroundMesh, _backgroundMaterial, -5).transform;
            _placeMesh = new Mesh { hideFlags = HideFlags.DontSave };
            _placeMaterial = FlatShapes.CreateMaterial(Color.white);
            _edgeMesh = new Mesh { hideFlags = HideFlags.DontSave };
            FlatShapes.CreateObject("Edges", _root.transform, _edgeMesh, _placeMaterial, -4);
            FlatShapes.CreateObject("Places", _root.transform, _placeMesh, _placeMaterial, -2);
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

        /// <param name="areas">The marked places.</param>
        /// <param name="mats">Where the mats of the players lie.</param>
        /// <param name="findPicture">What is on a player's mat, or null for one without a picture.</param>
        public void Show(IReadOnlyList<AreaPlacement> areas, IReadOnlyList<MatPlacement> mats, Func<int, StylePicture?> findPicture)
        {
            var places = areas.Select(a => Rect.MinMaxRect(a.Left, a.Bottom, a.Right, a.Top)).ToList();
            var pictures = mats.Select(m => findPicture(m.PlayerId)).ToList();
            var textures = pictures.Select(p => p?.Texture).ToList();
            if (places.SequenceEqual(_shown) && textures.SequenceEqual(_shownPictures)) return;
            _shown = places;
            _shownPictures = textures;
            ShowMats(mats, pictures);
            var printed = new HashSet<int>(mats.Where((m, i) => pictures[i] != null).Select(m => m.PlayerId));
            var shapes = new FlatShapes();
            for (var i = 0; i < areas.Count; i++)
            {
                var isPrinted = printed.Contains(areas[i].PlayerId);
                switch (areas[i].Area)
                {
                    case MatArea.Seat:
                        if (!isPrinted) shapes.AddBox(places[i], Vector2.one * Corner, SeatBottomColor, SeatTopColor);
                        // A line in the player's color tells whose place it is.
                        var line = new Rect(places[i].x + Corner, places[i].y, places[i].width - 2 * Corner, SeatLineWidth);
                        var color = PlayerColors[areas[i].PlayerId % PlayerColors.Length];
                        shapes.AddBox(line, Vector2.one * SeatLineWidth / 2, new Color(color.r, color.g, color.b, 0.35f));
                        break;
                    case MatArea.Creatures:
                        if (!isPrinted) AddOrnament(shapes, places[i].center);
                        break;
                    case MatArea.Lands:
                    case MatArea.Support:
                        shapes.AddBox(places[i], Vector2.one * Corner, isPrinted ? PrintedRowColor : RowColor);
                        if (isPrinted) shapes.AddBorder(places[i], Corner, LineWidth, PrintedLineColor, PrintedLineColor);
                        break;
                    case MatArea.Hand:
                        break;
                    default:
                        // Piles are the places that stay when they are empty.
                        shapes.AddBox(places[i], Vector2.one * Corner, isPrinted ? PrintedPlaceColor : PlaceColor);
                        shapes.AddBorder(places[i], Corner, LineWidth, isPrinted ? PrintedLineColor : LineColor, isPrinted ? PrintedLineColor : LineColor);
                        break;
                }
            }
            shapes.WriteTo(_placeMesh);
        }

        private void ShowMats(IReadOnlyList<MatPlacement> mats, IReadOnlyList<StylePicture?> pictures)
        {
            var edges = new FlatShapes();
            var count = 0;
            for (var i = 0; i < mats.Count; i++)
            {
                if (!(pictures[i] is StylePicture picture)) continue;
                if (_mats.Count == count)
                {
                    var (newMesh, newMaterial) = (new Mesh { hideFlags = HideFlags.DontSave }, FlatShapes.CreateMaterial(Color.white));
                    _mats.Add((FlatShapes.CreateObject("Mat", _root.transform, newMesh, newMaterial, -3).gameObject, newMesh, newMaterial));
                }
                var (shape, mesh, material) = _mats[count++];
                var area = Rect.MinMaxRect(mats[i].Left, mats[i].Bottom, mats[i].Right, mats[i].Top);
                edges.AddBox(area, Vector2.one * MatCorner, EdgeColor);
                area = Rect.MinMaxRect(area.xMin + EdgeWidth, area.yMin + EdgeWidth, area.xMax - EdgeWidth, area.yMax - EdgeWidth);
                var part = MatShape.Fit((float)picture.Texture.width / picture.Texture.height, area.width / area.height, picture.Frame);
                var printed = new FlatShapes { ImagePart = new Rect(part.X, part.Y, part.Width, part.Height) };
                printed.AddBox(area, Vector2.one * (MatCorner - EdgeWidth), Color.white);
                printed.WriteTo(mesh);
                var shade = MatShape.FindShade(picture.Light);
                material.color = new Color(shade, shade, shade).gamma; // Unity makes colors of a material linear again.
                material.mainTexture = picture.Texture;
                shape.SetActive(true);
            }
            for (var i = count; i < _mats.Count; i++) _mats[i].Object.SetActive(false);
            edges.WriteTo(_edgeMesh);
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
            foreach (var item in new Object[] { _ownBackground, _backgroundMaterial, _placeMaterial, _backgroundMesh, _placeMesh, _edgeMesh }.Concat(_mats.SelectMany(m => new Object[] { m.Mesh, m.Material })))
            {
                if (item != null) Object.Destroy(item);
            }
        }
    }
}

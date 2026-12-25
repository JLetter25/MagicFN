using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>
    /// The cards on the table as copies of the card prefab. As they are seen straight from above, only a face with rounded
    /// corners and a shadow are drawn.
    /// </summary>
    internal sealed class CardObjects : IDisposable
    {
        private static readonly Color BackColor = new Color(0.075f, 0.085f, 0.15f);
        private static readonly Color BackLineColor = new Color(0.80f, 0.60f, 0.32f);
        private static readonly Color BackMiddleColor = new Color(0.13f, 0.16f, 0.28f);
        private static readonly Color BackLightColor = new Color(0.20f, 0.25f, 0.42f);

        // A card without a picture, such as a token: the parts of its face as shares of the color of the card.
        private static readonly Color PlainFrameColor = Gray(0.34f);
        private static readonly Color PlainLineColor = Gray(1);
        private static readonly Color PlainArtTopColor = Gray(0.95f);
        private static readonly Color PlainArtBottomColor = Gray(0.45f);
        private static readonly Color PlainTextColor = Gray(0.62f);

        /// <summary>The rounded corners of a real card, as a part of its width.</summary>
        private const float Corner = 0.047f;
        private const float ShadowWidth = 0.13f;

        /// <summary>The light comes from the top of the screen, so the shadow is a little lower than the card.</summary>
        private const float ShadowDrop = 0.035f;
        private static readonly Color ShadowColor = new Color(0, 0, 0, 0.5f);

        /// <summary>Raised cards are drawn over all others.</summary>
        private const int RaisedOrder = 10000;
        private static readonly Color MultiColor = new Color(0.72f, 0.60f, 0.28f);
        private static readonly Color ColorlessColor = new Color(0.52f, 0.52f, 0.55f);
        private static readonly Dictionary<ManaType, Color> Colors = new Dictionary<ManaType, Color>
        {
            [ManaType.W] = new Color(0.80f, 0.77f, 0.66f),
            [ManaType.U] = new Color(0.22f, 0.42f, 0.66f),
            [ManaType.B] = new Color(0.25f, 0.22f, 0.27f),
            [ManaType.R] = new Color(0.66f, 0.27f, 0.20f),
            [ManaType.G] = new Color(0.24f, 0.47f, 0.28f)
        };

        private readonly GameObject _prefab;
        private readonly Transform _parent;
        private readonly Vector3 _size;
        private readonly Material _backMaterial;
        private readonly Material _shadowMaterial;
        private readonly Mesh _faceMesh;
        private readonly Mesh _plainMesh;
        private readonly Mesh _backMesh;
        private readonly Mesh _shadowMesh;
        private readonly Dictionary<Color, Material> _colorMaterials = new Dictionary<Color, Material>();
        private readonly Dictionary<Texture2D, Material> _imageMaterials = new Dictionary<Texture2D, Material>();
        private readonly List<(Transform Card, Renderer Shadow, Renderer Face)> _cards = new List<(Transform, Renderer, Renderer)>();

        public CardObjects(GameObject prefab, Transform parent)
        {
            _prefab = prefab;
            _parent = parent;
            _size = prefab.transform.localScale;
            _backMaterial = FlatShapes.CreateMaterial(Color.white);
            _shadowMaterial = FlatShapes.CreateMaterial(Color.white);

            // Both stretch with the card, so they are one wide and one deep.
            var square = new Rect(-0.5f, -0.5f, 1, 1);
            var face = new FlatShapes();
            face.AddBox(square, new Vector2(Corner, Corner * _size.x / _size.z), Color.white);
            _faceMesh = face.ToMesh();
            var back = new FlatShapes();
            back.AddBox(square, new Vector2(Corner, Corner * _size.x / _size.z), BackColor);
            AddFrame(back, 0.42f, 0.444f, 0.012f, BackLineColor);
            back.AddBox(Center(0.40f, 0.43f), Vector2.one * Corner, BackLightColor, BackMiddleColor);
            // Large corners make circles, and squares on their corner are stars.
            var tall = _size.x / _size.z;
            AddCircle(back, 0.31f, tall, BackLineColor);
            AddCircle(back, 0.295f, tall, BackColor);
            back.AddStar(Vector2.zero, new Vector2(0.27f, 0.27f * tall), 0.30f, BackLineColor, BackLightColor);
            AddCircle(back, 0.07f, tall, BackColor);
            AddCircle(back, 0.045f, tall, BackLineColor);
            _backMesh = back.ToMesh();
            var plain = new FlatShapes();
            plain.AddBox(square, new Vector2(Corner, Corner * _size.x / _size.z), PlainFrameColor);
            plain.AddBox(new Rect(-0.44f, 0.375f, 0.88f, 0.085f), new Vector2(0.03f, 0.02f), PlainTextColor);
            plain.AddBox(new Rect(-0.44f, -0.06f, 0.88f, 0.42f), new Vector2(0.03f, 0.02f), PlainArtBottomColor, PlainArtTopColor);
            plain.AddStar(new Vector2(0, 0.15f), new Vector2(0.17f, 0.17f * tall), 0.32f, PlainLineColor, PlainArtTopColor);
            plain.AddBox(new Rect(-0.44f, -0.455f, 0.88f, 0.38f), new Vector2(0.03f, 0.02f), PlainTextColor);
            _plainMesh = plain.ToMesh();
            var shadow = new FlatShapes();
            var below = new Rect(-0.47f, -0.47f - ShadowDrop, 0.94f, 0.94f);
            shadow.AddBox(below, Vector2.one * Corner, ShadowColor);
            shadow.AddBorder(below, Corner, ShadowWidth, ShadowColor, new Color(0, 0, 0, 0));
            _shadowMesh = shadow.ToMesh();
        }

        /// <param name="cards">With the lowest one first.</param>
        public void Show(IReadOnlyList<MovingCard> cards, CardImages images)
        {
            while (_cards.Count < cards.Count) _cards.Add(CreateCard());
            var used = new HashSet<Texture2D>();
            for (var i = 0; i < _cards.Count; i++)
            {
                if (i >= cards.Count) continue;
                var (face, card) = (_cards[i].Face, cards[i].Card);
                var image = images.Get(card);
                if (image != null) used.Add(image);
                face.sharedMaterial = GetFaceMaterial(card, image);
                face.GetComponent<MeshFilter>().sharedMesh = !card.IsFaceUp ? _backMesh : image == null ? _plainMesh : _faceMesh;
            }
            Place(cards);
            foreach (var old in _imageMaterials.Keys.Where(t => !used.Contains(t)).ToList())
            {
                Object.Destroy(_imageMaterials[old]);
                _imageMaterials.Remove(old);
            }
        }

        /// <summary>Puts the cards of the last <see cref="Show"/>, or the first of them, where they are now.</summary>
        public void Place(IReadOnlyList<MovingCard> cards)
        {
            for (var i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i].Card;
                if (card.gameObject.activeSelf != i < cards.Count) card.gameObject.SetActive(i < cards.Count);
                if (i >= cards.Count) continue;
                var pose = cards[i].Shown;
                var order = i * 2 + (cards[i].Raised > 0 ? RaisedOrder : 0);
                (_cards[i].Shadow.sortingOrder, _cards[i].Face.sortingOrder) = (order, order + 1);
                card.localPosition = new Vector3(pose.X, TableLayout.CardThickness / 2, pose.Z);
                card.localScale = new Vector3(_size.x * pose.Scale, _size.y, _size.z * pose.Scale);
                card.localRotation = Quaternion.Euler(0, pose.Turn * 90, 0);
            }
        }

        public void Dispose()
        {
            foreach (var (card, _, _) in _cards)
            {
                if (card != null) Object.Destroy(card.gameObject);
            }
            _cards.Clear();
            foreach (var material in _colorMaterials.Values.Concat(_imageMaterials.Values).Append(_backMaterial).Append(_shadowMaterial)) Object.Destroy(material);
            Object.Destroy(_faceMesh);
            Object.Destroy(_plainMesh);
            Object.Destroy(_backMesh);
            Object.Destroy(_shadowMesh);
        }

        private (Transform, Renderer, Renderer) CreateCard()
        {
            var card = Object.Instantiate(_prefab, _parent);
            card.GetComponentInChildren<Renderer>().enabled = false;
            // Later cards lie on top of earlier ones, each on its own shadow.
            var order = _cards.Count * 2;
            return (card.transform, FlatShapes.CreateObject("Shadow", card.transform, _shadowMesh, _shadowMaterial, order), FlatShapes.CreateObject("Face", card.transform, _faceMesh, _backMaterial, order + 1));
        }

        private static Color Gray(float part) => new Color(part, part, part);

        private static Rect Center(float halfWidth, float halfHeight) => new Rect(-halfWidth, -halfHeight, 2 * halfWidth, 2 * halfHeight);

        private static void AddFrame(FlatShapes shapes, float halfWidth, float halfHeight, float width, Color color) =>
            shapes.AddBorder(Center(halfWidth - width, halfHeight - width), Corner, width, color, color);

        /// <param name="tall">The width of a card as a part of its height, because the shapes stretch with the card.</param>
        private static void AddCircle(FlatShapes shapes, float radius, float tall, Color color) =>
            shapes.AddBox(Center(radius, radius * tall), new Vector2(radius, radius * tall), color);

        private Material GetFaceMaterial(TableCard card, Texture2D image)
        {
            if (!card.IsFaceUp) return _backMaterial;
            if (image != null)
            {
                return _imageMaterials.TryGetValue(image, out var known) ? known : _imageMaterials[image] = FlatShapes.CreateMaterial(Color.white, image);
            }
            var color = card.Colors.Count == 0 ? ColorlessColor : card.Colors.Count > 1 ? MultiColor
                : Colors.TryGetValue(card.Colors.First(), out var single) ? single : ColorlessColor;
            return _colorMaterials.TryGetValue(color, out var material) ? material : _colorMaterials[color] = FlatShapes.CreateMaterial(color);
        }
    }
}

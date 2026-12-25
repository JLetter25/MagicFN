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
        private static readonly Color BackColor = new Color(0.17f, 0.15f, 0.27f);
        private static readonly Color BackLineColor = new Color(0.52f, 0.46f, 0.72f);
        private static readonly Color BackMiddleColor = new Color(0.26f, 0.22f, 0.42f);

        /// <summary>The rounded corners of a real card, as a part of its width.</summary>
        private const float Corner = 0.047f;
        private const float ShadowWidth = 0.05f;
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
        private readonly Mesh _backMesh;
        private readonly Mesh _shadowMesh;
        private readonly Dictionary<Color, Material> _colorMaterials = new Dictionary<Color, Material>();
        private readonly Dictionary<Texture2D, Material> _imageMaterials = new Dictionary<Texture2D, Material>();
        private readonly List<(Transform Card, Renderer Face)> _cards = new List<(Transform, Renderer)>();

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
            back.AddBox(new Rect(-0.41f, -0.435f, 0.82f, 0.87f), Vector2.one * Corner, BackLineColor);
            back.AddBox(new Rect(-0.39f, -0.42f, 0.78f, 0.84f), Vector2.one * Corner, BackMiddleColor);
            // Large corners make these two ovals.
            back.AddBox(new Rect(-0.21f, -0.24f, 0.42f, 0.48f), new Vector2(0.21f, 0.24f), BackLineColor);
            back.AddBox(new Rect(-0.19f, -0.225f, 0.38f, 0.45f), new Vector2(0.19f, 0.225f), BackColor);
            _backMesh = back.ToMesh();
            var shadow = new FlatShapes();
            shadow.AddBox(square, Vector2.one * Corner, new Color(0, 0, 0, 0.55f));
            shadow.AddBorder(square, Corner, ShadowWidth, new Color(0, 0, 0, 0.55f), new Color(0, 0, 0, 0));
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
                face.GetComponent<MeshFilter>().sharedMesh = card.IsFaceUp ? _faceMesh : _backMesh;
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
                var pose = cards[i].Now;
                card.localPosition = new Vector3(pose.X, TableLayout.CardThickness / 2, pose.Z);
                card.localScale = new Vector3(_size.x * pose.Scale, _size.y, _size.z * pose.Scale);
                card.localRotation = Quaternion.Euler(0, pose.Turn * 90, 0);
            }
        }

        public void Dispose()
        {
            foreach (var (card, _) in _cards)
            {
                if (card != null) Object.Destroy(card.gameObject);
            }
            _cards.Clear();
            foreach (var material in _colorMaterials.Values.Concat(_imageMaterials.Values).Append(_backMaterial).Append(_shadowMaterial)) Object.Destroy(material);
            Object.Destroy(_faceMesh);
            Object.Destroy(_backMesh);
            Object.Destroy(_shadowMesh);
        }

        private (Transform, Renderer) CreateCard()
        {
            var card = Object.Instantiate(_prefab, _parent);
            card.GetComponentInChildren<Renderer>().enabled = false;
            // Later cards lie on top of earlier ones, each on its own shadow.
            var order = _cards.Count * 2;
            FlatShapes.CreateObject("Shadow", card.transform, _shadowMesh, _shadowMaterial, order);
            return (card.transform, FlatShapes.CreateObject("Face", card.transform, _faceMesh, _backMaterial, order + 1));
        }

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

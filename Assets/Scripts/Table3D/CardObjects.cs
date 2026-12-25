using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>The cards on the table as copies of the card prefab. The prefab gets a face on its upper side.</summary>
    internal sealed class CardObjects : IDisposable
    {
        private static readonly Color BackColor = new Color(0.36f, 0.23f, 0.15f);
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
        private readonly Material _baseMaterial;
        private readonly Material _backMaterial;
        private readonly Dictionary<Color, Material> _colorMaterials = new Dictionary<Color, Material>();
        private readonly Dictionary<Texture2D, Material> _imageMaterials = new Dictionary<Texture2D, Material>();
        private readonly List<(Transform Card, Renderer Face)> _cards = new List<(Transform, Renderer)>();

        public CardObjects(GameObject prefab, Transform parent)
        {
            _prefab = prefab;
            _parent = parent;
            _size = prefab.transform.localScale;
            _baseMaterial = prefab.GetComponentInChildren<Renderer>().sharedMaterial;
            _backMaterial = CreateMaterial(BackColor, null);
        }

        /// <summary>A dull material like the prefab's, which the caller destroys.</summary>
        public Material CreateMaterial(Color color, Texture2D image)
        {
            var material = new Material(_baseMaterial) { color = color, mainTexture = image, hideFlags = HideFlags.DontSave };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.1f);
            return material;
        }

        public void Show(IReadOnlyList<CardPlacement> placements, CardImages images)
        {
            while (_cards.Count < placements.Count) _cards.Add(CreateCard());
            var used = new HashSet<Texture2D>();
            for (var i = 0; i < _cards.Count; i++)
            {
                var (card, face) = _cards[i];
                card.gameObject.SetActive(i < placements.Count);
                if (i >= placements.Count) continue;

                var place = placements[i];
                card.localPosition = new Vector3(place.X, place.Y + TableLayout.CardThickness / 2, place.Z);
                // The thickness stays, so that rows with cards of different sizes lie equally flat.
                card.localScale = new Vector3(_size.x * place.Scale, _size.y, _size.z * place.Scale);
                card.localRotation = Quaternion.Euler(0, place.Card.IsTapped ? 90 : 0, 0);
                var image = images.Get(place.Card);
                if (image != null) used.Add(image);
                face.sharedMaterial = GetFaceMaterial(place.Card, image);
            }
            foreach (var old in _imageMaterials.Keys.Where(t => !used.Contains(t)).ToList())
            {
                Object.Destroy(_imageMaterials[old]);
                _imageMaterials.Remove(old);
            }
        }

        public void Dispose()
        {
            foreach (var (card, _) in _cards)
            {
                if (card != null) Object.Destroy(card.gameObject);
            }
            _cards.Clear();
            foreach (var material in _colorMaterials.Values.Concat(_imageMaterials.Values)) Object.Destroy(material);
            Object.Destroy(_backMaterial);
        }

        private (Transform, Renderer) CreateCard()
        {
            var card = Object.Instantiate(_prefab, _parent);
            card.GetComponentInChildren<Renderer>().sharedMaterial = _backMaterial;

            // A separate square for the face, because an image on the prefab's box would show on all six sides.
            // It stretches with the box, and lies just above it.
            var face = GameObject.CreatePrimitive(PrimitiveType.Quad);
            face.name = "Face";
            Object.Destroy(face.GetComponent<Collider>());
            face.transform.SetParent(card.transform, worldPositionStays: false);
            face.transform.localPosition = new Vector3(0, 0.7f, 0);
            face.transform.localRotation = Quaternion.Euler(90, 0, 0);
            return (card.transform, face.GetComponent<Renderer>());
        }

        private Material GetFaceMaterial(TableCard card, Texture2D image)
        {
            if (!card.IsFaceUp) return _backMaterial;
            if (image != null)
            {
                return _imageMaterials.TryGetValue(image, out var known) ? known : _imageMaterials[image] = CreateMaterial(Color.white, image);
            }
            var color = card.Colors.Count == 0 ? ColorlessColor : card.Colors.Count > 1 ? MultiColor
                : Colors.TryGetValue(card.Colors.First(), out var single) ? single : ColorlessColor;
            return _colorMaterials.TryGetValue(color, out var material) ? material : _colorMaterials[color] = CreateMaterial(color, null);
        }
    }
}

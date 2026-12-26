using System;
using System.Collections.Generic;
using UnityEngine;

namespace Commander.Table3D
{
    /// <summary>
    /// The arrows between cards and players. They are solid, rise over the table in an arc with a shadow below, and light
    /// runs along them to their target.
    /// </summary>
    internal sealed class ArrowObjects : IDisposable
    {
        private const int Steps = 26;

        /// <summary>Half of the width of the body, and the size of the head, in parts of the table's depth of 10.</summary>
        private const float BodyWidth = 0.062f;
        private const float HeadWidth = 0.17f;
        private const float HeadLength = 0.36f;
        private const float Outline = 0.022f;

        /// <summary>The body is thinner where it begins.</summary>
        private const float TailShare = 0.45f;

        /// <summary>How far an arrow bends to the side, as a part of its length, so that arrows across cards are easy to follow.</summary>
        private const float Bend = 0.08f;
        private const float UpperTable = 2;
        private const float UpperBend = 0.2f;
        private const float Shortest = 0.3f;

        /// <summary>From this number on they get thinner.</summary>
        private const int ManyArrows = 6;

        /// <summary>How long a new arrow takes to reach its target, in seconds.</summary>
        private const float GrowTime = 0.2f;

        private static readonly Color OutlineColor = new Color(0.03f, 0.03f, 0.06f, 0.95f);
        private static readonly Vector3 LightWay = new Vector3(-0.45f, 0.75f, 0.5f).normalized;

        /// <summary>Over all cards except for the one of your hand that is raised.</summary>
        private const int Order = 8000;

        private readonly EffectMesh _mesh;
        private readonly Dictionary<(TableArrowKind, int, int?, int?), float> _ages = new Dictionary<(TableArrowKind, int, int?, int?), float>();
        private List<Arrow> _arrows = new List<Arrow>();
        private readonly Vector3[] _points = new Vector3[Steps + 1];
        private readonly Vector3[] _sides = new Vector3[Steps + 1];

        public readonly struct Arrow
        {
            public Arrow(TableArrow source, Vector2 from, Vector2 to, Color color)
            {
                Key = (source.Kind, source.FromCardId, source.ToCardId, source.ToPlayerId);
                From = from;
                To = to;
                Color = color;
            }

            internal (TableArrowKind, int, int?, int?) Key { get; }

            /// <summary>On the table, with Y towards the top of the screen.</summary>
            public Vector2 From { get; }
            public Vector2 To { get; }
            public Color Color { get; }
        }

        public ArrowObjects(Transform parent) => _mesh = new EffectMesh("Arrows", parent, Order);

        public void Show(List<Arrow> arrows, bool isInstant)
        {
            if (arrows.Count == 0 && _arrows.Count == 0) return;
            var known = new HashSet<(TableArrowKind, int, int?, int?)>();
            foreach (var arrow in arrows)
            {
                known.Add(arrow.Key);
                if (!_ages.ContainsKey(arrow.Key) || isInstant) _ages[arrow.Key] = isInstant ? GrowTime : 0;
            }
            if (_ages.Count > known.Count)
            {
                foreach (var old in new List<(TableArrowKind, int, int?, int?)>(_ages.Keys))
                {
                    if (!known.Contains(old)) _ages.Remove(old);
                }
            }
            _arrows = arrows;
            Draw();
        }

        /// <summary>New arrows grow. After that only the shader moves something.</summary>
        public void Tick(float seconds)
        {
            var isGrowing = false;
            foreach (var arrow in _arrows)
            {
                var age = _ages[arrow.Key];
                if (age >= GrowTime) continue;
                _ages[arrow.Key] = age + seconds;
                isGrowing = true;
            }
            if (isGrowing) Draw();
        }

        private void Draw()
        {
            _mesh.Clear();
            foreach (var arrow in _arrows)
            {
                var part = Mathf.Clamp01(_ages[arrow.Key] / GrowTime);
                Draw(arrow, 1 - (1 - part) * (1 - part), _arrows.Count > ManyArrows ? 0.75f : 1);
            }
            _mesh.Apply();
        }

        private void Draw(Arrow arrow, float part, float size)
        {
            var way = arrow.To - arrow.From;
            var length = way.magnitude;
            if (length < Shortest) return;
            size *= Mathf.Clamp(length / 1.3f, 0.5f, 1);
            var center = (arrow.From + arrow.To) / 2;
            var aside = new Vector2(-way.y, way.x);
            // At the top of the table it would go up behind the labels of the players.
            var middle = center + (center.y > UpperTable && aside.y > 0 ? -aside * UpperBend : aside * Bend);
            var top = Mathf.Min(1.5f, 0.12f + length * 0.17f);

            Vector3 Find(float t)
            {
                var place = Vector2.Lerp(Vector2.Lerp(arrow.From, middle, t), Vector2.Lerp(middle, arrow.To, t), t);
                return new Vector3(place.x, 0.05f + 4 * top * t * (1 - t), place.y);
            }

            // The head takes the last part, and the body ends under it.
            var neck = Mathf.Max(0.02f, part - HeadLength * size / length);
            for (var i = 0; i <= Steps; i++) _points[i] = Find(neck * i / Steps);
            var tip = Find(part);
            for (var i = 0; i <= Steps; i++)
            {
                var forward = i == Steps ? tip - _points[i] : _points[i + 1] - _points[i];
                _sides[i] = new Vector3(forward.z, 0, -forward.x).normalized; // To the right.
            }

            var color = arrow.Color;
            AddBand(0.11f * size, new Color(0, 0, 0, 0.55f * color.a), EffectShape.Band | EffectShape.Solid, tip, isShadow: true);
            if (_mesh.HasShapes) AddBand(0.30f * size, new Color(color.r, color.g, color.b, 0.5f * color.a), EffectShape.Band, tip, isShadow: false);

            var along = 0f;
            for (var i = 0; i < Steps; i++) AddOutline(i);
            AddHead(tip, size, Outline, OutlineColor);
            for (var i = 0; i < Steps; i++)
            {
                var step = (_points[i + 1] - _points[i]).magnitude;
                AddBody(i, along, along + step);
                along += step;
            }
            AddHead(tip, size, 0, color);

            float Width(int i) => BodyWidth * size * Mathf.Lerp(TailShare, 1, (float)i / Steps);

            void AddOutline(int i)
            {
                var (a, b) = (_sides[i] * (Width(i) + Outline * size), _sides[i + 1] * (Width(i + 1) + Outline * size));
                AddPlain(_points[i] - a, _points[i + 1] - b, _points[i + 1] + b, _points[i] + a, new Color(OutlineColor.r, OutlineColor.g, OutlineColor.b, OutlineColor.a * color.a));
            }

            // A roof with two sides, of which one is in the light.
            void AddBody(int i, float from, float to)
            {
                var (a, b) = (_sides[i] * Width(i), _sides[i + 1] * Width(i + 1));
                var (up, upNext) = (Vector3.up * Width(i), Vector3.up * Width(i + 1));
                for (var side = -1; side <= 1; side += 2)
                {
                    var shade = Shade(color, new Vector3(_sides[i].x * side, 1, _sides[i].z * side));
                    _mesh.Add(EffectShape.ArrowBody | EffectShape.Solid, _points[i] + a * side, _points[i + 1] + b * side, _points[i + 1] + upNext, _points[i] + up,
                        new Vector2(from, side), new Vector2(to, side), new Vector2(to, 0), new Vector2(from, 0), shade, 1);
                }
            }
        }

        private void AddBand(float width, Color color, EffectShape shape, Vector3 tip, bool isShadow)
        {
            for (var i = 0; i < Steps; i++)
            {
                var (from, to) = (_points[i], i == Steps - 1 ? Vector3.Lerp(_points[i + 1], tip, 0.6f) : _points[i + 1]);
                if (isShadow) (from, to) = (Drop(from), Drop(to));
                var (a, b) = (_sides[i] * width, _sides[i + 1] * width);
                _mesh.Add(shape, from - a, to - b, to + b, from + a, new Vector2(0, -1), new Vector2(0, -1), new Vector2(0, 1), new Vector2(0, 1), color, 1);
            }
        }

        /// <summary>The light comes from above the screen, so what is higher throws its shadow lower. The same is true for cards.</summary>
        private static Vector3 Drop(Vector3 place) => new Vector3(place.x + place.y * CardObjects.ShadowRight, 0, place.z - place.y * CardObjects.ShadowDown - 0.03f);

        /// <summary>Two barbs and a ridge, like the point of an arrow.</summary>
        private void AddHead(Vector3 tip, float size, float grow, Color color)
        {
            var isOutline = grow > 0;
            var neck = _points[Steps];
            var side = _sides[Steps];
            var forward = (tip - neck).normalized;
            var length = (tip - neck).magnitude;
            var width = Mathf.Min(HeadWidth * size, length * 0.6f) + grow * size * 1.6f;
            var back = neck - forward * (length * 0.18f + grow * size * 1.4f);
            var front = tip + forward * grow * size * 2;
            var notch = neck + forward * length * 0.08f;
            var ridge = isOutline ? notch : notch + Vector3.up * HeadWidth * size * 0.75f;
            for (var way = -1; way <= 1; way += 2)
            {
                var shade = isOutline ? new Color(color.r, color.g, color.b, color.a) : Shade(color, new Vector3(side.x * way, 0.9f, side.z * way), 1.12f);
                if (isOutline) AddPlain(back + side * width * way, front, front, notch - forward * grow, shade);
                else
                {
                    _mesh.Add(EffectShape.ArrowBody | EffectShape.Solid, back + side * width * way, front, front, ridge, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, shade);
                }
            }
        }

        private void AddPlain(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color) =>
            _mesh.Add(EffectShape.ArrowBody | EffectShape.Solid, a, b, c, d, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, color);

        private static Color Shade(Color color, Vector3 up, float strength = 1)
        {
            var light = (0.42f + 0.75f * Mathf.Max(0, Vector3.Dot(up.normalized, LightWay))) * strength;
            var white = Mathf.Max(0, light - 1) * 0.7f;
            return new Color(Mathf.Lerp(color.r * light, 1, white), Mathf.Lerp(color.g * light, 1, white), Mathf.Lerp(color.b * light, 1, white), color.a);
        }

        public void Dispose() => _mesh.Dispose();
    }
}

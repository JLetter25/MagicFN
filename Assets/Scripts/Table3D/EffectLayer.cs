using System;
using System.Collections.Generic;
using UnityEngine;

namespace Commander.Table3D
{
    /// <summary>
    /// Light, sparks and smoke for what happens on the table, from <see cref="TableEffect"/>. All of it is drawn with two
    /// meshes: one under the cards and one over them. The pictures of cards are never changed.
    /// </summary>
    internal sealed class EffectLayer : IDisposable
    {
        private const int MostParticles = 1100;

        /// <summary>Under all cards, but over the play mat.</summary>
        private const int LowOrder = -1;
        private const int HighOrder = 20000;

        /// <summary>When pictures take this much longer than they should, there are fewer particles.</summary>
        private const float SlowShare = 1.6f;
        private const float SlowFrame = 0.024f;
        private const float FewestShare = 0.3f;

        private const float ShakeTime = 0.34f;
        private const float LargestShake = 0.085f;

        private static readonly Color Ember = new Color(1, 0.52f, 0.18f);
        private static readonly Color Smoke = new Color(0.10f, 0.09f, 0.12f);
        private static readonly Color Dust = new Color(0.52f, 0.50f, 0.52f);
        private static readonly Color Healing = new Color(0.52f, 1, 0.56f);
        private static readonly Color Harm = new Color(0.74f, 0.30f, 0.95f);
        private static readonly Color Pale = new Color(0.88f, 0.94f, 1);
        private static readonly Color Denied = new Color(0.36f, 0.72f, 1);

        private struct Particle
        {
            public EffectShape Shape;
            public Vector3 Place;
            public Vector3 Speed;

            /// <summary>What pulls it down, or up when it is less than 0, and what slows it.</summary>
            public float Fall;
            public float Drag;
            public Vector2 Size;

            /// <summary>Its size at the end, as a part of that at the beginning.</summary>
            public float Growth;
            public float Angle;
            public float Spin;

            /// <summary>Less than 0 until it begins.</summary>
            public float Age;
            public float Life;

            /// <summary>The part of its life in which it appears.</summary>
            public float Rise;
            public Color Color;
            public float Number;
            public bool IsLow;

            /// <summary>Looks where it flies.</summary>
            public bool IsPointed;
        }

        private struct Bolt
        {
            public Vector3 From;
            public Vector3 To;
            public Color Color;
            public float Strength;
            public float Age;
            public float Time;
            public float Side;
        }

        private readonly EffectMesh _low;
        private readonly EffectMesh _high;
        private readonly Particle[] _particles = new Particle[MostParticles];
        private readonly List<Bolt> _bolts = new List<Bolt>();
        private readonly List<(float Wait, float Strength)> _shakes = new List<(float, float)>();
        private readonly System.Random _random = new System.Random();
        private int _count;
        private float _share = 1;
        private float _shakeAge = ShakeTime;
        private float _shakeStrength;

        public EffectLayer(Transform parent)
        {
            _low = new EffectMesh("Effects under Cards", parent, LowOrder);
            _high = new EffectMesh("Effects", parent, HighOrder);
        }

        /// <summary>False when the app lacks the shader for it.</summary>
        public bool IsAvailable => _high.HasShapes;

        /// <summary>How far the table is moved by a heavy hit at this moment.</summary>
        public Vector2 Shake { get; private set; }

        public void Clear()
        {
            _count = 0;
            _bolts.Clear();
            _shakes.Clear();
            _shakeAge = ShakeTime;
            Shake = Vector2.zero;
            Draw();
        }

        /// <param name="seconds">In the time of the animations.</param>
        /// <param name="frame">How long the last picture really took, and how long it should.</param>
        public void Tick(float seconds, float frame, float goal)
        {
            if (_count == 0 && _bolts.Count == 0 && _shakes.Count == 0 && Shake == Vector2.zero) return;
            // The game comes first: a slow computer gets less of this.
            var isSlow = frame > SlowFrame && frame > goal * SlowShare;
            _share = Mathf.Clamp(_share + (isSlow ? -0.06f : 0.01f), FewestShare, 1);
            for (var i = _bolts.Count - 1; i >= 0; i--) Fly(i, seconds);
            for (var i = 0; i < _count;)
            {
                ref var one = ref _particles[i];
                one.Age += seconds;
                if (one.Age >= one.Life)
                {
                    _particles[i] = _particles[--_count];
                    continue;
                }
                if (one.Age > 0)
                {
                    one.Speed *= Mathf.Exp(-one.Drag * seconds);
                    one.Speed.y -= one.Fall * seconds;
                    one.Place += one.Speed * seconds;
                    one.Angle += one.Spin * seconds;
                    if (one.Place.y < 0.01f)
                    {
                        // What falls on the table bounces a little.
                        one.Place.y = 0.01f;
                        one.Speed = new Vector3(one.Speed.x * 0.5f, -one.Speed.y * 0.3f, one.Speed.z * 0.5f);
                    }
                }
                i++;
            }
            TickShake(seconds);
            Draw();
        }

        private void TickShake(float seconds)
        {
            for (var i = _shakes.Count - 1; i >= 0; i--)
            {
                var (wait, strength) = _shakes[i];
                if (wait > seconds)
                {
                    _shakes[i] = (wait - seconds, strength);
                    continue;
                }
                _shakes.RemoveAt(i);
                (_shakeAge, _shakeStrength) = (0, Mathf.Max(strength, _shakeStrength * (1 - _shakeAge / ShakeTime)));
            }
            _shakeAge = Mathf.Min(ShakeTime, _shakeAge + seconds);
            var left = 1 - _shakeAge / ShakeTime;
            Shake = left <= 0 ? Vector2.zero : new Vector2(Mathf.Sin(_shakeAge * 71), Mathf.Cos(_shakeAge * 57)) * (left * left * _shakeStrength * LargestShake);
        }

        private void Draw()
        {
            _low.Clear();
            _high.Clear();
            for (var i = 0; i < _count; i++)
            {
                ref var one = ref _particles[i];
                if (one.Age <= 0) continue;
                var part = one.Age / one.Life;
                var color = one.Color;
                color.a *= part < one.Rise ? part / one.Rise : 1 - Mathf.Pow((part - one.Rise) / (1 - one.Rise), 2);
                var grown = Mathf.Lerp(1, one.Growth, 1 - (1 - part) * (1 - part));
                var angle = one.IsPointed ? Mathf.Atan2(one.Speed.z, one.Speed.x) : one.Angle;
                (one.IsLow ? _low : _high).Add(one.Shape, one.Place, one.Size.x * grown, one.Size.y * grown, angle, color, one.Number);
            }
            foreach (var bolt in _bolts)
            {
                if (bolt.Age < 0) continue;
                var place = FindPlace(bolt, bolt.Age / bolt.Time);
                var size = 0.24f + 0.22f * bolt.Strength;
                _high.Add(EffectShape.Glow, place, size * 2.2f, size * 2.2f, 0, Fade(bolt.Color, 0.75f));
                _high.Add(EffectShape.Rays, place, size * 1.7f, size * 1.7f, bolt.Age * 9, Fade(bolt.Color, 0.9f), bolt.Side);
                _high.Add(EffectShape.Glow, place, size * 0.75f, size * 0.75f, 0, Color.Lerp(bolt.Color, Color.white, 0.8f));
            }
            _low.Apply();
            _high.Apply();
        }

        // ---------------------------------------------------------------- What belongs to what happens

        public void Play(TableEffect effect)
        {
            var place = new Vector3(effect.X, 0.05f, effect.Z);
            var color = FindColor(effect.Color);
            var strength = effect.Strength;
            var wait = effect.Delay;
            // A player has no card there, but a label that is wide and covers the middle.
            var isPlayer = effect.Scale <= 0;
            var size = isPlayer ? 1 : effect.Scale;
            switch (effect.Kind)
            {
                case TableEffectKind.Cast:
                    Frame(effect, color, wait, 0.6f, 0.9f);
                    Add(new Particle { Shape = EffectShape.Runes, Place = place, Size = Vector2.one * size * 0.85f, Growth = 1.25f, Spin = 1.5f, Life = 0.85f, Rise = 0.2f, Color = Fade(color, 0.95f), IsLow = true }, wait);
                    Motes(place, size * 0.5f, 6 + (int)(strength * 16), color, wait, 1.3f);
                    if (strength < 0.7f) break;
                    Add(new Particle { Shape = EffectShape.Rays, Place = place, Size = Vector2.one * size * 1.5f, Growth = 1.2f, Spin = 0.5f, Life = 0.8f, Rise = 0.15f, Color = color, Number = Random(), IsLow = true }, wait);
                    break;

                case TableEffectKind.Land:
                    Frame(effect, color, wait, 0.45f, 0.35f + strength * 0.6f);
                    Ring(place, size * (0.55f + strength * 0.5f), color, wait, 0.4f, 0.35f + strength * 0.5f, isLow: true);
                    Puffs(place, size * 0.42f, 5 + (int)(strength * 9), Dust, wait, 0.25f + strength * 0.2f, isLow: true);
                    if (strength < 0.6f) break;
                    // The large ones are felt.
                    Ring(place, size * 1.6f, color, wait + 0.05f, 0.55f, 0.8f, isLow: true);
                    Add(new Particle { Shape = EffectShape.Rays, Place = place, Size = Vector2.one * size * 1.35f, Growth = 1.25f, Life = 0.7f, Rise = 0.1f, Color = color, Number = Random(), IsLow = true }, wait);
                    Sparks(place, Vector3.zero, 14, color, wait, 2.4f * size);
                    AddShake(wait, (strength - 0.4f) * 0.9f);
                    break;

                case TableEffectKind.Token:
                    Frame(effect, color, wait, 0.5f, 0.6f);
                    Motes(place, size * 0.4f, 8, Color.Lerp(color, Color.white, 0.4f), wait, 1.1f);
                    break;

                case TableEffectKind.Ability:
                    Frame(effect, color, wait, 0.4f, 0.6f);
                    Ring(place, size * 0.62f, color, wait, 0.35f, 0.4f, isLow: true);
                    break;

                case TableEffectKind.Bolt:
                    var side = (Random() - 0.5f) * 0.5f;
                    _bolts.Add(new Bolt { From = new Vector3(effect.FromX, 0.15f, effect.FromZ), To = place, Color = color, Strength = strength, Age = -wait, Time = Mathf.Max(0.05f, effect.Time), Side = side });
                    break;

                case TableEffectKind.Strike:
                    var way = new Vector3(effect.X - effect.FromX, 0, effect.Z - effect.FromZ).normalized;
                    var hit = Color.Lerp(color, Ember, 0.35f);
                    Flash(place, 0.75f + strength * 0.8f, Color.Lerp(hit, Color.white, 0.45f), wait, 0.22f);
                    Ring(place, 0.65f + strength, hit, wait, 0.34f, 0.5f + strength * 0.5f, isLow: false);
                    Sparks(place, way, 7 + (int)(strength * 22), hit, wait, 2.4f + strength * 3);
                    if (strength > 0.4f) Add(new Particle { Shape = EffectShape.Rays, Place = place, Size = Vector2.one * (0.7f + strength * 0.9f), Growth = 1.3f, Life = 0.35f, Rise = 0.05f, Color = hit, Number = Random() }, wait);
                    if (strength >= 0.5f) AddShake(wait, strength);
                    break;

                case TableEffectKind.Destroy:
                    Frame(effect, Ember, wait, 0.5f, 0.8f);
                    Puffs(place, size * 0.4f, 4 + (int)(strength * 8), Smoke, wait, 0.45f, isLow: false);
                    Embers(place, size * 0.42f, 8 + (int)(strength * 20), Color.Lerp(Ember, color, 0.25f), wait);
                    Splinters(place, size, 3 + (int)(strength * 8), Color.Lerp(Smoke, color, 0.45f), wait, isShining: false);
                    Ring(place, size * 0.9f, Ember, wait, 0.38f, 0.5f, isLow: true);
                    break;

                case TableEffectKind.Exile:
                    Frame(effect, Pale, wait, 0.6f, 1);
                    Add(new Particle { Shape = EffectShape.Ring, Place = place, Size = Vector2.one * size * 1.25f, Growth = 0.15f, Life = 0.45f, Rise = 0.3f, Color = Pale, Number = 0.07f, IsLow = true }, wait);
                    Add(new Particle { Shape = EffectShape.Runes, Place = place, Size = Vector2.one * size, Growth = 0.4f, Spin = -5, Life = 0.55f, Rise = 0.2f, Color = Fade(Pale, 0.7f), IsLow = true }, wait);
                    Motes(place, size * 0.4f, 8 + (int)(strength * 14), Pale, wait + 0.05f, 2.6f);
                    break;

                case TableEffectKind.Return:
                    Frame(effect, Denied, wait, 0.4f, 0.7f);
                    Motes(place, size * 0.4f, 8, Denied, wait, 1.6f);
                    break;

                case TableEffectKind.Counter:
                    Flash(place, size * 0.9f, Pale, wait, 0.14f);
                    Ring(place, size * 1.2f, Denied, wait, 0.4f, 1, isLow: false);
                    Splinters(place, size, 16, Denied, wait, isShining: true);
                    Sparks(place, Vector3.zero, 12, Denied, wait, 3);
                    break;

                case TableEffectKind.Grow:
                    Frame(effect, Healing, wait, 0.55f, 0.75f);
                    Motes(place, size * 0.42f, 6 + (int)(strength * 16), Healing, wait, 1.5f);
                    break;

                case TableEffectKind.Shrink:
                    Frame(effect, Harm, wait, 0.55f, 0.8f);
                    Puffs(place, size * 0.35f, 5, Color.Lerp(Smoke, Harm, 0.35f), wait, 0.35f, isLow: false);
                    break;

                case TableEffectKind.Heal:
                    Glow(place, 0.9f + strength, Healing, wait, 0.7f);
                    Motes(place, 0.9f, 10 + (int)(strength * 24), Healing, wait, 1.5f);
                    break;

                case TableEffectKind.Drain:
                    Glow(place, 0.9f + strength, Harm, wait, 0.6f);
                    Embers(place, 0.9f, 8 + (int)(strength * 20), Harm, wait);
                    break;

                case TableEffectKind.Wave:
                    // Most of it is under the cards, because everybody wants to see which ones are left.
                    Flash(place, 3.6f, Fade(Color.Lerp(color, Color.white, 0.5f), 0.5f), wait, 0.2f);
                    Ring(place, 8, color, wait, 0.7f, 0.45f, isLow: false);
                    Ring(place, 8, color, wait, 0.75f, 0.8f, isLow: true);
                    Ring(place, 5.5f, Ember, wait + 0.08f, 0.7f, 0.8f, isLow: true);
                    Add(new Particle { Shape = EffectShape.Rays, Place = place, Size = Vector2.one * 5, Growth = 1.4f, Spin = 0.3f, Life = 0.7f, Rise = 0.08f, Color = Fade(color, 0.8f), Number = Random(), IsLow = true }, wait);
                    Sparks(place, Vector3.zero, 46, Color.Lerp(color, Ember, 0.5f), wait, 8);
                    AddShake(wait, strength * 1.2f);
                    break;

                case TableEffectKind.PlayerOut:
                    Flash(place, 2.4f, Fade(Color.white, 0.7f), wait, 0.22f);
                    Ring(place, 4.5f, Ember, wait, 0.8f, 0.6f, isLow: false);
                    Ring(place, 2.6f, Pale, wait + 0.1f, 0.7f, 0.9f, isLow: false);
                    Add(new Particle { Shape = EffectShape.Rays, Place = place, Size = Vector2.one * 3.6f, Growth = 1.3f, Life = 0.9f, Rise = 0.08f, Color = Ember, Number = Random(), IsLow = true }, wait);
                    Puffs(place, 1.2f, 16, Smoke, wait, 0.9f, isLow: false);
                    Sparks(place, Vector3.zero, 50, Ember, wait, 7);
                    Embers(place, 1.4f, 34, Ember, wait + 0.1f);
                    AddShake(wait, 1.3f);
                    break;
            }
        }

        private static Color FindColor(TableEffectColor color)
        {
            switch (color)
            {
                case TableEffectColor.White: return new Color(1, 0.93f, 0.68f);
                case TableEffectColor.Blue: return new Color(0.32f, 0.66f, 1);
                case TableEffectColor.Black: return new Color(0.66f, 0.38f, 0.95f);
                case TableEffectColor.Red: return new Color(1, 0.42f, 0.20f);
                case TableEffectColor.Green: return new Color(0.42f, 0.95f, 0.42f);
                case TableEffectColor.Many: return new Color(1, 0.78f, 0.32f);
                default: return new Color(0.78f, 0.85f, 0.95f);
            }
        }

        // ---------------------------------------------------------------- The parts they are made of

        private float Random() => (float)_random.NextDouble();

        private float Random(float least, float most) => least + (most - least) * Random();

        private int Reduce(int number) => Mathf.Max(1, Mathf.RoundToInt(number * _share));

        private static Color Fade(Color color, float strength) => new Color(color.r, color.g, color.b, color.a * strength);

        private void Add(Particle particle, float wait)
        {
            if (_count >= MostParticles) return;
            particle.Age = -wait;
            _particles[_count++] = particle;
        }

        private void AddShake(float wait, float strength) => _shakes.Add((wait, Mathf.Clamp(strength, 0, 1.3f)));

        /// <summary>Light that comes out from under a card. The card itself stays as it is.</summary>
        private void Frame(TableEffect effect, Color color, float wait, float life, float strength)
        {
            if (effect.Scale <= 0) return;
            // The shape is 1.7 times as large as the card, see the shader.
            var size = new Vector2(TableLayout.CardWidth, TableLayout.CardDepth) * effect.Scale / 2 * 1.7f;
            Add(new Particle { Shape = EffectShape.CardFrame, Place = new Vector3(effect.X, 0.01f, effect.Z), Size = size, Growth = 1.08f, Angle = -effect.Turn * Mathf.PI / 2, Life = life, Rise = 0.15f, Color = Fade(color, strength), IsLow = true }, wait);
        }

        private void Glow(Vector3 place, float size, Color color, float wait, float life) =>
            Add(new Particle { Shape = EffectShape.Glow, Place = place, Size = new Vector2(size * 1.5f, size), Growth = 1.2f, Life = life, Rise = 0.25f, Color = Fade(color, 0.7f) }, wait);

        private void Flash(Vector3 place, float size, Color color, float wait, float life) =>
            Add(new Particle { Shape = EffectShape.Glow, Place = place, Size = Vector2.one * size * 0.7f, Growth = 1.7f, Life = life, Rise = 0.1f, Color = color }, wait);

        private void Ring(Vector3 place, float size, Color color, float wait, float life, float strength, bool isLow) =>
            Add(new Particle { Shape = EffectShape.Ring, Place = place, Size = Vector2.one * size * 0.3f, Growth = 1 / 0.3f, Life = life, Rise = 0.05f, Color = Fade(color, strength), Number = 0.075f, IsLow = isLow }, wait);

        /// <param name="way">Most go there, or everywhere when it is 0.</param>
        private void Sparks(Vector3 place, Vector3 way, int number, Color color, float wait, float speed)
        {
            for (var i = Reduce(number); i > 0; i--)
            {
                var angle = Random(0, 2 * Mathf.PI);
                var flight = (new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) + way * 0.9f) * speed * Random(0.35f, 1);
                flight.y = Random(0.5f, 3);
                Add(new Particle
                {
                    Shape = EffectShape.Spark, Place = place, Speed = flight, Fall = 6, Drag = 3.2f, Size = new Vector2(Random(0.10f, 0.24f), Random(0.018f, 0.034f)),
                    Growth = 0.3f, Life = Random(0.28f, 0.62f), Rise = 0.02f, Color = Color.Lerp(color, Color.white, Random(0, 0.5f)), IsPointed = true
                }, wait + Random(0, 0.03f));
            }
        }

        /// <summary>Small lights that rise.</summary>
        private void Motes(Vector3 place, float spread, int number, Color color, float wait, float speed)
        {
            for (var i = Reduce(number); i > 0; i--)
            {
                var from = place + new Vector3(Random(-spread, spread), 0, Random(-spread, spread) * 0.9f);
                var size = Random(0.045f, 0.10f);
                Add(new Particle
                {
                    Shape = EffectShape.Glow, Place = from, Speed = new Vector3(Random(-0.15f, 0.15f), speed * Random(0.6f, 1.2f), Random(0.25f, 0.8f) * speed * 0.6f), Drag = 1.2f,
                    Size = Vector2.one * size, Growth = 0.4f, Life = Random(0.45f, 0.95f), Rise = 0.2f, Color = Color.Lerp(color, Color.white, 0.25f)
                }, wait + Random(0, 0.25f));
            }
        }

        /// <summary>Glowing bits that are blown away and go out.</summary>
        private void Embers(Vector3 place, float spread, int number, Color color, float wait)
        {
            for (var i = Reduce(number); i > 0; i--)
            {
                var way = new Vector3(Random(-1, 1), 0, Random(-1, 1));
                var size = Random(0.025f, 0.06f);
                Add(new Particle
                {
                    Shape = EffectShape.Glow, Place = place + way * spread, Speed = way * Random(0.3f, 1.3f) + Vector3.up * Random(0.8f, 2.6f), Fall = -0.4f, Drag = 1.6f,
                    Size = Vector2.one * size * 1.6f, Growth = 0.2f, Life = Random(0.45f, 1.05f), Rise = 0.05f, Color = Color.Lerp(color, new Color(1, 0.85f, 0.5f), Random(0, 0.6f))
                }, wait + Random(0, 0.12f));
            }
        }

        private void Puffs(Vector3 place, float spread, int number, Color color, float wait, float size, bool isLow)
        {
            for (var i = Reduce(number); i > 0; i--)
            {
                var angle = Random(0, 2 * Mathf.PI);
                var way = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Add(new Particle
                {
                    Shape = EffectShape.Smoke | EffectShape.Solid, Place = place + way * spread, Speed = way * Random(0.5f, 1.1f) + Vector3.up * Random(0.1f, 0.6f), Drag = 2.6f,
                    Size = Vector2.one * size * Random(0.7f, 1.2f), Growth = 1.8f, Angle = angle, Spin = Random(-1, 1), Life = Random(0.4f, 0.75f), Rise = 0.15f,
                    Color = Fade(color, 0.5f), Number = Random(), IsLow = isLow
                }, wait);
            }
        }

        private void Splinters(Vector3 place, float spread, int number, Color color, float wait, bool isShining)
        {
            for (var i = Reduce(number); i > 0; i--)
            {
                var way = new Vector3(Random(-1, 1), 0, Random(-1, 1));
                var size = Random(0.05f, 0.13f) * Mathf.Sqrt(spread);
                Add(new Particle
                {
                    Shape = isShining ? EffectShape.Splinter : EffectShape.Splinter | EffectShape.Solid, Place = place + new Vector3(way.x * TableLayout.CardWidth, 0, way.z * TableLayout.CardDepth) * spread / 2,
                    Speed = way * Random(1.2f, 3) + Vector3.up * Random(1.5f, 4), Fall = 9, Drag = 1.2f, Size = new Vector2(size, size * Random(0.8f, 1.6f)), Growth = 0.7f,
                    Angle = Random(0, 6), Spin = Random(-11, 11), Life = Random(0.5f, 0.85f), Rise = 0.02f, Color = Color.Lerp(color, Color.white, Random(0, 0.3f)), Number = Random(-0.6f, 0.6f)
                }, wait);
            }
        }

        // ---------------------------------------------------------------- Bolts

        private static Vector3 FindPlace(Bolt bolt, float part)
        {
            part = Mathf.Clamp01(part);
            part = part * (0.55f + 0.45f * part); // It gets faster.
            var way = bolt.To - bolt.From;
            var arc = Mathf.Sin(Mathf.PI * part);
            return bolt.From + way * part + new Vector3(-way.z, 0, way.x) * (bolt.Side * arc) + Vector3.up * (arc * Mathf.Min(1.4f, 0.3f + way.magnitude * 0.2f));
        }

        private void Fly(int i, float seconds)
        {
            var bolt = _bolts[i];
            var before = Mathf.Max(0, bolt.Age);
            bolt.Age += seconds;
            if (bolt.Age > 0)
            {
                // The trail is as dense on a slow computer as on a fast one.
                var number = Mathf.Clamp(Mathf.CeilToInt((Mathf.Min(bolt.Age, bolt.Time) - before) / bolt.Time * 34 * _share), 1, 34);
                for (var n = 0; n < number; n++)
                {
                    var place = FindPlace(bolt, Mathf.Lerp(before, bolt.Age, (n + Random()) / number) / bolt.Time);
                    var size = (0.10f + 0.13f * bolt.Strength) * Random(0.6f, 1.2f);
                    Add(new Particle
                    {
                        Shape = EffectShape.Glow, Place = place, Speed = new Vector3(Random(-0.5f, 0.5f), Random(-0.3f, 0.3f), Random(-0.5f, 0.5f)), Drag = 2, Size = Vector2.one * size * 1.5f,
                        Growth = 0.15f, Life = Random(0.18f, 0.42f), Rise = 0.02f, Color = Color.Lerp(bolt.Color, Color.white, Random(0, 0.3f))
                    }, 0);
                }
            }
            if (bolt.Age >= bolt.Time) _bolts.RemoveAt(i);
            else _bolts[i] = bolt;
        }

        public void Dispose()
        {
            _low.Dispose();
            _high.Dispose();
        }
    }
}

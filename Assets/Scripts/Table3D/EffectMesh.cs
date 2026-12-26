using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>What a square of an <see cref="EffectMesh"/> shows. The numbers are also in TableEffects.shader.</summary>
    internal enum EffectShape
    {
        Glow = 0,
        Spark = 1,
        Ring = 2,
        CardFrame = 3,
        Runes = 4,
        Smoke = 5,
        Rays = 6,
        Splinter = 7,
        Pulse = 9,
        ArrowBody = 10,
        Band = 11,
        Shield = 16,
        Socket = 17,

        /// <summary>Added to another one that covers what is under it instead of shining. Those must not have the bits of 4, 32 or 64.</summary>
        Solid = 100
    }

    /// <summary>
    /// Many squares that are drawn at once, and written anew in every frame in which something moves. It makes no garbage, and
    /// costs nothing while it is empty.
    /// </summary>
    internal sealed class EffectMesh : IDisposable
    {
        private const string ShaderName = "TableEffects";
        private const int FirstSize = 256;
        private const int LargestSize = 16000;
        private const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        [StructLayout(LayoutKind.Sequential)]
        private struct Corner
        {
            public Vector3 Place;
            public Color Color;
            public Vector4 Shape;
        }

        private static readonly VertexAttributeDescriptor[] Parts =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4)
        };

        private readonly Mesh _mesh;
        private readonly Renderer _renderer;
        private readonly Material _material;
        private Corner[] _corners = new Corner[0];
        private int _count;

        /// <param name="order">See <see cref="Renderer.sortingOrder"/>.</param>
        public EffectMesh(string name, Transform parent, int order)
        {
            var shader = Resources.Load<Shader>(ShaderName);
            HasShapes = shader != null && shader.isSupported;
            // Without its shader there are still plain shapes, which are enough for arrows.
            _material = HasShapes ? new Material(shader) { hideFlags = HideFlags.DontSave } : FlatShapes.CreateMaterial(Color.white);
            _mesh = new Mesh { hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            Grow(FirstSize);
            _renderer = FlatShapes.CreateObject(name, parent, _mesh, _material, order);
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.enabled = false;
        }

        /// <summary>False when the app was built without the shader. Then everything is a plain square.</summary>
        public bool HasShapes { get; }
        public int Count => _count;

        public void Clear() => _count = 0;

        /// <summary>A square that lies flat over the table.</summary>
        /// <param name="angle">In radians, counterclockwise as seen from above.</param>
        public void Add(EffectShape shape, Vector3 middle, float halfWidth, float halfDepth, float angle, Color color, float number = 0)
        {
            var (x, z) = (Mathf.Cos(angle), Mathf.Sin(angle));
            var right = new Vector3(x * halfWidth, 0, z * halfWidth);
            var up = new Vector3(-z * halfDepth, 0, x * halfDepth);
            Add(shape, middle - right - up, middle - right + up, middle + right + up, middle + right - up, new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1), color, number);
        }

        /// <summary>Any four corners, one after the other around it.</summary>
        /// <param name="color">As on the screen.</param>
        public void Add(EffectShape shape, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 atA, Vector2 atB, Vector2 atC, Vector2 atD, Color color, float number = 0)
        {
            if (_count >= LargestSize) return;
            if ((_count + 1) * 4 > _corners.Length) Grow(Mathf.Min(LargestSize, _count * 2));
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
            var first = _count++ * 4;
            Set(first, a, atA);
            Set(first + 1, b, atB);
            Set(first + 2, c, atC);
            Set(first + 3, d, atD);

            void Set(int i, Vector3 place, Vector2 part) => _corners[i] = new Corner { Place = place, Color = color, Shape = new Vector4(part.x, part.y, (float)shape, number) };
        }

        /// <summary>Shows what was added since <see cref="Clear"/>.</summary>
        public void Apply()
        {
            if (_renderer.enabled != _count > 0) _renderer.enabled = _count > 0;
            if (_count == 0) return;
            _mesh.SetVertexBufferData(_corners, 0, 0, _count * 4, 0, Quick);
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, _count * 6), Quick);
        }

        private void Grow(int size)
        {
            Array.Resize(ref _corners, size * 4);
            var indices = new ushort[size * 6];
            for (var i = 0; i < size; i++)
            {
                var (corner, place) = (i * 4, i * 6);
                (indices[place], indices[place + 1], indices[place + 2]) = ((ushort)corner, (ushort)(corner + 1), (ushort)(corner + 2));
                (indices[place + 3], indices[place + 4], indices[place + 5]) = ((ushort)corner, (ushort)(corner + 2), (ushort)(corner + 3));
            }
            _mesh.SetVertexBufferParams(size * 4, Parts);
            _mesh.SetIndexBufferParams(size * 6, IndexFormat.UInt16);
            _mesh.SetIndexBufferData(indices, 0, 0, indices.Length, Quick);
            // It is always in view, so nobody has to find out where it is.
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1000);
        }

        public void Dispose()
        {
            if (_renderer != null) Object.Destroy(_renderer.gameObject);
            Object.Destroy(_material);
            Object.Destroy(_mesh);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Commander.Table3D
{
    /// <summary>
    /// Flat shapes that lie on the table and look up. Light does not change their colors, so card images look as they
    /// should. What lies on top is decided by <see cref="Renderer.sortingOrder"/>.
    /// </summary>
    internal sealed class FlatShapes
    {
        private const string ShaderName = "Sprites/Default";
        private const int CornerSteps = 6;

        /// <summary>For the shapes that are added next. Less than 0 is under the others.</summary>
        public float Height { get; set; }

        /// <summary>Which part of its picture the next shapes show. All of it, if nothing else is said.</summary>
        public Rect ImagePart { get; set; } = new Rect(0, 0, 1, 1);

        private readonly List<Vector3> _points = new List<Vector3>();
        private readonly List<Vector2> _imagePoints = new List<Vector2>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _triangles = new List<int>();

        /// <summary>The caller destroys it.</summary>
        public static Material CreateMaterial(Color color, Texture2D image = null) =>
            new Material(Shader.Find(ShaderName)) { color = color, mainTexture = image, hideFlags = HideFlags.DontSave };

        public static Renderer CreateObject(string name, Transform parent, Mesh mesh, Material material, int order)
        {
            var shape = new GameObject(name);
            shape.transform.SetParent(parent, worldPositionStays: false);
            shape.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = shape.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            return renderer;
        }

        /// <param name="area">X to the right and Y towards the top of the screen.</param>
        public void AddBox(Rect area, Vector2 corner, Color color) => AddBox(area, corner, color, color);

        /// <summary>A box whose color changes from its lower to its upper edge.</summary>
        public void AddBox(Rect area, Vector2 corner, Color bottom, Color top)
        {
            var middle = AddPoint(area.center, area, Color.Lerp(bottom, top, 0.5f));
            var edge = AddOutline(area, corner, bottom, top, area);
            for (var i = 0; i < edge.Count; i++) AddTriangle(middle, edge[i], edge[(i + 1) % edge.Count]);
        }

        /// <summary>A line around the area, or with another outer color one that fades.</summary>
        public void AddBorder(Rect area, float corner, float width, Color inner, Color outer)
        {
            var outside = new Rect(area.x - width, area.y - width, area.width + 2 * width, area.height + 2 * width);
            var from = AddOutline(area, Vector2.one * corner, inner, inner, area);
            var to = AddOutline(outside, Vector2.one * (corner + width), outer, outer, area);
            for (var i = 0; i < from.Count; i++)
            {
                var next = (i + 1) % from.Count;
                AddTriangle(from[i], to[i], to[next]);
                AddTriangle(from[i], to[next], from[next]);
            }
        }

        /// <summary>A star with four long points and, between them, four short ones. Each point has a light and a dark side.</summary>
        /// <param name="inner">How far the sides between the points come in, as a part of the size.</param>
        public void AddStar(Vector2 center, Vector2 size, float inner, Color light, Color dark)
        {
            const int points = 16;
            Vector2 Find(int i)
            {
                var length = i % 4 == 0 ? 1 : i % 2 == 0 ? 0.62f : inner;
                var angle = i * 2 * Mathf.PI / points;
                return center + new Vector2(Mathf.Sin(angle) * size.x, Mathf.Cos(angle) * size.y) * length;
            }
            var around = new Rect(center - size, 2 * size);
            for (var i = 0; i < points; i++)
            {
                var color = i % 2 == 0 ? light : dark;
                AddTriangle(AddPoint(center, around, color), AddPoint(Find(i), around, color), AddPoint(Find(i + 1), around, color));
            }
        }

        /// <summary>A thin circle.</summary>
        public void AddRing(Vector2 center, float radius, float width, Color color)
        {
            const int steps = 96;
            var around = new Rect(center - Vector2.one * radius, Vector2.one * radius * 2);
            int Point(int i, float far) => AddPoint(center + new Vector2(Mathf.Sin(i * 2 * Mathf.PI / steps), Mathf.Cos(i * 2 * Mathf.PI / steps)) * far, around, color);
            for (var i = 0; i < steps; i++)
            {
                var (a, b, c, d) = (Point(i, radius - width), Point(i, radius), Point(i + 1, radius), Point(i + 1, radius - width));
                AddTriangle(a, b, c);
                AddTriangle(a, c, d);
            }
        }

        public void WriteTo(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_points);
            mesh.SetUVs(0, _imagePoints);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
        }

        public Mesh ToMesh()
        {
            var mesh = new Mesh { hideFlags = HideFlags.DontSave };
            WriteTo(mesh);
            return mesh;
        }

        /// <summary>Clockwise as seen from above, which is the side that Unity shows.</summary>
        private List<int> AddOutline(Rect area, Vector2 corner, Color bottom, Color upper, Rect imageArea)
        {
            var edge = new List<int>();
            for (var side = 0; side < 4; side++)
            {
                // From the upper right to the lower right, the lower left and the upper left.
                var right = side < 2;
                var top = side == 0 || side == 3;
                var center = new Vector2(right ? area.xMax - corner.x : area.xMin + corner.x, top ? area.yMax - corner.y : area.yMin + corner.y);
                for (var i = 0; i <= CornerSteps; i++)
                {
                    var angle = (90 - 90 * side - 90f * i / CornerSteps) * Mathf.Deg2Rad;
                    var place = center + new Vector2(Mathf.Cos(angle) * corner.x, Mathf.Sin(angle) * corner.y);
                    edge.Add(AddPoint(place, imageArea, bottom == upper ? bottom : Color.Lerp(bottom, upper, Mathf.InverseLerp(area.yMin, area.yMax, place.y))));
                }
            }
            return edge;
        }

        private int AddPoint(Vector2 place, Rect imageArea, Color color)
        {
            _points.Add(new Vector3(place.x, Height, place.y));
            _imagePoints.Add(ImagePart.min + Vector2.Scale(ImagePart.size, Rect.PointToNormalized(imageArea, place)));
            // Unlike the colors of a material, those of a mesh are not converted by Unity.
            _colors.Add(QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color);
            return _points.Count - 1;
        }

        private void AddTriangle(int a, int b, int c)
        {
            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }
    }
}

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
        public void AddBox(Rect area, Vector2 corner, Color color)
        {
            var middle = AddPoint(area.center, area, color);
            var edge = AddOutline(area, corner, color, area);
            for (var i = 0; i < edge.Count; i++) AddTriangle(middle, edge[i], edge[(i + 1) % edge.Count]);
        }

        /// <summary>A line around the area, or with another outer color one that fades.</summary>
        public void AddBorder(Rect area, float corner, float width, Color inner, Color outer)
        {
            var outside = new Rect(area.x - width, area.y - width, area.width + 2 * width, area.height + 2 * width);
            var from = AddOutline(area, Vector2.one * corner, inner, area);
            var to = AddOutline(outside, Vector2.one * (corner + width), outer, area);
            for (var i = 0; i < from.Count; i++)
            {
                var next = (i + 1) % from.Count;
                AddTriangle(from[i], to[i], to[next]);
                AddTriangle(from[i], to[next], from[next]);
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
        private List<int> AddOutline(Rect area, Vector2 corner, Color color, Rect imageArea)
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
                    edge.Add(AddPoint(center + new Vector2(Mathf.Cos(angle) * corner.x, Mathf.Sin(angle) * corner.y), imageArea, color));
                }
            }
            return edge;
        }

        private int AddPoint(Vector2 place, Rect imageArea, Color color)
        {
            _points.Add(new Vector3(place.x, 0, place.y));
            _imagePoints.Add(Rect.PointToNormalized(imageArea, place));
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

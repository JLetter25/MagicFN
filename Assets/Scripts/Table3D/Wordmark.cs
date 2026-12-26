using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>The name of the game as its logo: three crystals that make a crown, and the name in two colors.</summary>
    /// <remarks>
    /// The crown is our own drawing. The app icon and .github/banner.svg show the same one, so change all three together.
    /// </remarks>
    internal sealed class Wordmark : VisualElement
    {
        public Wordmark()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("wordmark");
            this.Add(new Crown(), "wordmark-crown");
            this.Add(new Label("Mana"));
            this.Add(new Label("FN"), "wordmark-end");
        }

        /// <summary>The crown alone, for other drawings.</summary>
        public static void DrawCrown(Painter2D painter, Vector2 middle, float size) => Crown.Draw(painter, middle, size);

        private sealed class Crown : VisualElement
        {
            /// <summary>The drawing is this wide and high.</summary>
            private const float Size = 100;

            /// <summary>Closes the hair-thin gaps that smooth edges leave between two facets.</summary>
            private const float EdgeWidth = 0.35f;

            private static readonly Facet[] Facets =
            {
                new Facet(0xC9D6FF, 13.3f, 25.4f, 9.4f, 44.2f, 20.3f, 44.5f),
                new Facet(0x86A6FF, 13.3f, 25.4f, 20.3f, 44.5f, 30.7f, 33.3f),
                new Facet(0x86A6FF, 9.4f, 44.2f, 20.3f, 44.5f, 33.9f, 71.1f, 28.7f, 73.7f),
                new Facet(0x5F7FE6, 20.3f, 44.5f, 30.7f, 33.3f, 43.3f, 66.3f, 33.9f, 71.1f),
                new Facet(0xC8F5DD, 86.7f, 25.4f, 69.3f, 33.3f, 75.4f, 42.3f),
                new Facet(0x70D9A4, 86.7f, 25.4f, 75.4f, 42.3f, 90.6f, 44.2f),
                new Facet(0x70D9A4, 69.3f, 33.3f, 75.4f, 42.3f, 61.9f, 68.9f, 56.7f, 66.3f),
                new Facet(0x44B581, 75.4f, 42.3f, 90.6f, 44.2f, 71.3f, 73.7f, 61.9f, 68.9f),
                new Facet(0xFFEFC6, 50, 6, 35, 24.6f, 47, 31.2f),
                new Facet(0xFFC76B, 50, 6, 47, 31.2f, 65, 24.6f),
                new Facet(0xFFC76B, 35, 24.6f, 47, 31.2f, 47, 72, 39.8f, 72),
                new Facet(0xF5A030, 47, 31.2f, 65, 24.6f, 60.2f, 72, 47, 72),
                new Facet(0xFFD88F, 24, 77, 76, 77, 74.5f, 81.5f, 25.5f, 81.5f),
                new Facet(0xE08E22, 25.5f, 81.5f, 74.5f, 81.5f, 73, 88, 27, 88),
            };

            public Crown()
            {
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                var size = Mathf.Min(contentRect.width, contentRect.height);
                if (size > 0) Draw(context.painter2D, contentRect.center, size);
            }

            public static void Draw(Painter2D painter, Vector2 middle, float size)
            {
                var scale = size / Size;
                var corner = middle - Vector2.one * size / 2;
                painter.lineWidth = EdgeWidth * scale;
                painter.lineJoin = LineJoin.Round;
                foreach (var facet in Facets)
                {
                    painter.fillColor = painter.strokeColor = facet.Color;
                    painter.BeginPath();
                    for (var i = 0; i < facet.Corners.Length; i += 2)
                    {
                        var point = corner + new Vector2(facet.Corners[i], facet.Corners[i + 1]) * scale;
                        if (i == 0) painter.MoveTo(point);
                        else painter.LineTo(point);
                    }
                    painter.ClosePath();
                    painter.Fill();
                    painter.Stroke();
                }
            }
        }

        private readonly struct Facet
        {
            public readonly Color32 Color;

            /// <summary>Across and down, in turn.</summary>
            public readonly float[] Corners;

            public Facet(int color, params float[] corners)
            {
                Color = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 255);
                Corners = corners;
            }
        }
    }
}

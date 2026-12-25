using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>Draws the arrows between cards and players, over the card images and under all text.</summary>
    internal sealed class ArrowLayer : VisualElement
    {
        private const float Width = 5;
        private const float EdgeWidth = 9;
        private const float HeadLength = 20;
        private const float HeadWidth = 11;

        /// <summary>How far an arrow bends to the side, as a part of its length, so that arrows across cards are easy to follow.</summary>
        private const float Bend = 0.1f;

        private static readonly Color EdgeColor = new Color(0.03f, 0.04f, 0.08f, 0.85f);
        private List<Arrow> _arrows = new List<Arrow>();

        public readonly struct Arrow
        {
            public Arrow(Vector2 from, Vector2 to, Color color)
            {
                From = from;
                To = to;
                Color = color;
            }

            public Vector2 From { get; }
            public Vector2 To { get; }
            public Color Color { get; }
        }

        public ArrowLayer()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public void Show(List<Arrow> arrows)
        {
            if (arrows.Count == 0 && _arrows.Count == 0) return;
            _arrows = arrows;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            foreach (var arrow in _arrows)
            {
                var way = arrow.To - arrow.From;
                if (way.magnitude < HeadLength) continue;
                var middle = (arrow.From + arrow.To) / 2 + new Vector2(-way.y, way.x) * Bend;
                var direction = (arrow.To - middle).normalized;
                DrawShape(painter, arrow, middle, direction, EdgeColor, EdgeWidth, (EdgeWidth - Width) / 2);
                DrawShape(painter, arrow, middle, direction, arrow.Color, Width, 0);
            }
        }

        /// <param name="grow">How much larger the head is on all sides.</param>
        private static void DrawShape(Painter2D painter, Arrow arrow, Vector2 middle, Vector2 direction, Color color, float width, float grow)
        {
            var side = new Vector2(-direction.y, direction.x) * (HeadWidth + grow * 1.5f);
            var neck = arrow.To - direction * (HeadLength + grow);
            painter.strokeColor = color;
            painter.fillColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(arrow.From);
            painter.QuadraticCurveTo(middle, neck);
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(arrow.To + direction * grow * 2);
            painter.LineTo(neck + side);
            painter.LineTo(neck - side);
            painter.ClosePath();
            painter.Fill();
        }
    }
}

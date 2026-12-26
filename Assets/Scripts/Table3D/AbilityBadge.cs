using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>The symbol of an ability in a dark circle, in any size. A golden circle means that another card gives the ability.</summary>
    internal sealed class AbilityBadge : VisualElement
    {
        private const float LineWidth = 2.6f;

        /// <summary>How much of the circle the symbol fills.</summary>
        private const float SymbolPart = 0.68f;
        private static readonly Color CircleColor = new Color(0.047f, 0.067f, 0.114f, 0.94f);
        private static readonly Color EdgeColor = new Color(1, 1, 1, 0.30f);
        private static readonly Color GivenColor = new Color(1, 0.77f, 0.38f);
        private static readonly Color SymbolColor = Color.white;
        private static readonly Color LimitColor = new Color(1, 0.54f, 0.46f);

        private AbilityMark _mark;

        public AbilityBadge()
        {
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        public void Show(AbilityMark mark, float size)
        {
            style.width = style.height = size;
            if (_mark.Symbol == mark.Symbol && _mark.IsGiven == mark.IsGiven) return;
            _mark = mark;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            var size = contentRect.width;
            if (_mark.Symbol == null || !(size > 0)) return;
            var painter = context.painter2D;
            var middle = contentRect.center;
            var edge = Mathf.Max(1, size * 0.07f);
            painter.fillColor = CircleColor;
            painter.strokeColor = _mark.IsGiven ? GivenColor : EdgeColor;
            painter.lineWidth = _mark.IsGiven ? edge * 1.4f : edge;
            painter.BeginPath();
            painter.Arc(middle, size / 2 - edge / 2, 0, 360);
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();

            var scale = size * SymbolPart / SymbolPath.Size;
            var corner = middle - Vector2.one * SymbolPath.Size * scale / 2;
            var color = _mark.Symbol.IsLimit ? LimitColor : SymbolColor;
            if (_mark.Symbol.Fill.Count > 0)
            {
                painter.fillColor = color;
                AddPath(painter, _mark.Symbol.Fill, corner, scale);
                painter.Fill(FillRule.OddEven);
            }
            if (_mark.Symbol.Line.Count == 0) return;
            painter.strokeColor = color;
            painter.lineWidth = LineWidth * scale;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            AddPath(painter, _mark.Symbol.Line, corner, scale);
            painter.Stroke();
        }

        private static void AddPath(Painter2D painter, IReadOnlyList<SymbolPath> path, Vector2 corner, float scale)
        {
            painter.BeginPath();
            foreach (var step in path)
            {
                Vector2 Point(int i) => corner + new Vector2(step.Numbers[i * 2], step.Numbers[i * 2 + 1]) * scale;
                switch (step.Kind)
                {
                    case 'M': painter.MoveTo(Point(0)); break;
                    case 'L': painter.LineTo(Point(0)); break;
                    case 'C': painter.BezierCurveTo(Point(0), Point(1), Point(2)); break;
                    default: painter.ClosePath(); break;
                }
            }
        }
    }
}

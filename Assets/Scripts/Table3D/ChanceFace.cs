using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>A coin or a die, drawn by us in any size. A coin has the crown of the logo on its heads and a star on its tails.</summary>
    internal sealed class ChanceFace : VisualElement
    {
        /// <summary>How often a coin turns over while it is in the air.</summary>
        private const int Turns = 5;

        /// <summary>How high it flies, in parts of its size.</summary>
        private const float Height = 0.45f;

        /// <summary>How often a die shows another number while it rolls.</summary>
        private const int Tumbles = 12;
        private const float IgnoredOpacity = 0.35f;

        private static readonly Color GoldEdge = new Color32(224, 142, 34, 255);
        private static readonly Color Gold = new Color32(86, 58, 20, 255);
        private static readonly Color SilverEdge = new Color32(150, 166, 204, 255);
        private static readonly Color Silver = new Color32(46, 55, 82, 255);
        private static readonly Color Star = new Color32(214, 224, 250, 255);
        private static readonly Color Die = new Color32(52, 74, 148, 255);
        private static readonly Color DieEdge = new Color32(134, 167, 255, 255);

        private readonly Label _number;
        private TableChance _chance;
        private int _index;
        private bool _showsHeads = true;

        public ChanceFace()
        {
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0;
            style.alignItems = Align.Center;
            style.justifyContent = Justify.Center;
            _number = new Label { pickingMode = PickingMode.Ignore };
            _number.AddToClassList("strong");
            _number.style.marginLeft = _number.style.marginRight = _number.style.marginTop = _number.style.marginBottom = 0;
            _number.style.paddingLeft = _number.style.paddingRight = _number.style.paddingTop = _number.style.paddingBottom = 0;
            _number.style.unityTextAlign = TextAnchor.MiddleCenter;
            Add(_number);
            generateVisualContent += Draw;
        }

        public void Show(TableChance chance, int index, float size)
        {
            (_chance, _index) = (chance, index);
            style.width = style.height = size;
            // In a triangle, the middle is lower.
            _number.style.top = chance.Sides == 4 ? size * 0.12f : 0;
            _number.style.fontSize = size * (chance.Sides == 4 ? 0.3f : 0.4f);
            _number.style.display = chance.IsCoin ? DisplayStyle.None : DisplayStyle.Flex;
            MarkDirtyRepaint();
        }

        /// <param name="part">From 0 to 1 while it is in the air.</param>
        public void Toss(float part)
        {
            var piece = _chance.Pieces[_index];
            var isLying = part >= 1;
            style.opacity = isLying && piece.IsIgnored ? IgnoredOpacity : 1;
            // It slows down, like something that lands.
            var way = 1 - (1 - part) * (1 - part);
            style.translate = new Translate(0, -Mathf.Sin(part * Mathf.PI) * Height * resolvedStyle.height);
            if (_chance.IsCoin)
            {
                var angle = way * Turns * 2 * Mathf.PI;
                var turn = isLying ? 1 : Mathf.Cos(angle);
                style.scale = new Scale(new Vector2(Mathf.Max(0.06f, Mathf.Abs(turn)), 1));
                var showsHeads = turn >= 0 == (piece.Number == 1);
                if (showsHeads == _showsHeads) return;
                _showsHeads = showsHeads;
                MarkDirtyRepaint();
                return;
            }
            style.scale = new Scale(Vector2.one);
            style.rotate = new Rotate(isLying ? 0 : (1 - way) * -540);
            // Only for the eye: what the die really shows is known from the beginning.
            _number.text = (isLying || _chance.IsChange ? piece.Number : ((int)(way * Tumbles) * 7 + _index * 3 + piece.Number) % _chance.Sides + 1).ToString();
        }

        private void Draw(MeshGenerationContext context)
        {
            var size = Mathf.Min(contentRect.width, contentRect.height);
            if (_chance == null || !(size > 0)) return;
            var painter = context.painter2D;
            var middle = contentRect.center;
            painter.lineWidth = size * 0.05f;
            painter.lineJoin = LineJoin.Round;
            if (_chance.IsCoin) DrawCoin(painter, middle, size);
            else DrawDie(painter, middle, size);
        }

        private void DrawCoin(Painter2D painter, Vector2 middle, float size)
        {
            painter.fillColor = _showsHeads ? Gold : Silver;
            painter.strokeColor = _showsHeads ? GoldEdge : SilverEdge;
            AddCircle(painter, middle, size * 0.47f);
            painter.Fill();
            painter.Stroke();
            painter.lineWidth = size * 0.015f;
            AddCircle(painter, middle, size * 0.40f);
            painter.Stroke();
            if (_showsHeads)
            {
                Wordmark.DrawCrown(painter, middle - Vector2.up * size * 0.01f, size * 0.62f);
                return;
            }
            painter.fillColor = Star;
            AddCorners(painter, middle, size * 0.33f, 16, i => i % 4 == 0 ? 1 : i % 2 == 0 ? 0.62f : 0.28f);
            painter.Fill();
        }

        private void DrawDie(Painter2D painter, Vector2 middle, float size)
        {
            painter.fillColor = Die;
            painter.strokeColor = DieEdge;
            // As one sees such a die from above.
            var corners = _chance.Sides == 4 ? 3 : _chance.Sides == 6 || _chance.Sides == 8 || _chance.Sides == 10 ? 4 : _chance.Sides == 12 ? 5 : 6;
            var center = corners == 3 ? middle + Vector2.up * size * 0.1f : middle;
            AddCorners(painter, center, size * (corners == 3 ? 0.55f : 0.47f), corners, i => _chance.Sides == 10 && i % 2 == 1 ? 0.86f : 1, _chance.Sides == 6 ? Mathf.PI / 4 : 0);
            painter.Fill();
            painter.Stroke();
        }

        private static void AddCircle(Painter2D painter, Vector2 middle, float radius)
        {
            painter.BeginPath();
            painter.Arc(middle, radius, 0, 360);
            painter.ClosePath();
        }

        /// <param name="length">How far away each corner is, as a part of the size.</param>
        /// <param name="turn">Where the first corner is, from the top.</param>
        private static void AddCorners(Painter2D painter, Vector2 middle, float size, int count, System.Func<int, float> length, float turn = 0)
        {
            painter.BeginPath();
            for (var i = 0; i < count; i++)
            {
                var angle = turn + i * 2 * Mathf.PI / count;
                var point = middle + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * size * length(i);
                if (i == 0) painter.MoveTo(point);
                else painter.LineTo(point);
            }
            painter.ClosePath();
        }
    }
}

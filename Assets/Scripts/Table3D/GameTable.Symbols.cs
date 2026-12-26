using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Core.State;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>The symbols of abilities on the cards and under the large card, and the mana that a player has not spent yet.</summary>
    public sealed partial class GameTable
    {
        /// <summary>The size of a symbol as a part of the card's width, and its limits in pixels.</summary>
        private const float BadgePart = 0.16f;
        private const float SmallestBadge = 14;
        private const float LargestBadge = 28;
        private const float BadgeGap = 2;

        /// <summary>From the edge of the card, in pixels.</summary>
        private const float BadgeSide = 4;
        private const float PreviewBadge = 22;
        private const float ManaSize = 22;
        private const float LargeManaSize = 26;

        private static readonly Dictionary<ManaType, Color> ManaColors = new Dictionary<ManaType, Color>
        {
            [ManaType.W] = new Color32(250, 240, 200, 255), [ManaType.U] = new Color32(120, 190, 245, 255), [ManaType.B] = new Color32(178, 160, 190, 255),
            [ManaType.R] = new Color32(245, 135, 105, 255), [ManaType.G] = new Color32(125, 205, 140, 255), [ManaType.C] = new Color32(205, 208, 216, 255)
        };
        private const float LimitRing = 3;
        private static readonly Color LimitColor = new Color32(255, 184, 77, 255);
        private static readonly Color ManaTextColor = new Color32(18, 20, 30, 255);

        private VisualElement _previewMarks;

        /// <summary>At the lower left of a card, above the lines with the artist, which nothing may cover.</summary>
        private static void PlaceMarks(CardLabel label, float width, float height, bool isTapped)
        {
            var marks = label.Card.IsTucked ? new AbilityMark[0] : label.Card.Marks;
            label.Marks.style.display = marks.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (marks.Count == 0) return;
            var full = isTapped ? height : height * TableLayout.CardWidth / TableLayout.CardDepth;
            var size = Mathf.Round(Mathf.Clamp(full * BadgePart, SmallestBadge, LargestBadge));
            // Next to the numbers, or above how many cards there are.
            var hasCount = label.Card.Count > 1;
            var hasStats = !hasCount && label.Card.Stats.Length > 0;
            label.Marks.style.position = hasCount ? Position.Relative : Position.Absolute;
            label.Marks.style.left = hasCount ? 0 : BadgeSide;
            label.Marks.style.bottom = hasCount ? 0 : isTapped ? BadgeGap : height * (CreditLines - StatsBottom);
            label.Marks.style.maxWidth = Mathf.Max(size + BadgeGap, width - 2 * BadgeSide - (hasStats ? FindStatsWidth(label) : 0));
            while (label.Marks.childCount < marks.Count) label.Marks.Add(new AbilityBadge { style = { marginRight = BadgeGap, marginTop = BadgeGap } });
            for (var i = 0; i < label.Marks.childCount; i++)
            {
                label.Marks[i].style.display = i < marks.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i < marks.Count) ((AbilityBadge)label.Marks[i]).Show(marks[i], size);
            }
        }

        /// <summary>About as much as the numbers at the right need. The interface only knows it after its next layout.</summary>
        private static float FindStatsWidth(CardLabel label)
        {
            var letters = label.Card.Stats.Length;
            return label.Root.ClassListContains("table-card--tiny") ? 8 + 7 * letters : label.Root.ClassListContains("table-card--small") ? 14 + 8.5f * letters : 22 + 10 * letters;
        }

        private static VisualElement CreateMarks() => new VisualElement
        {
            style = { flexShrink = 0, flexDirection = FlexDirection.Row, flexWrap = Wrap.WrapReverse, alignItems = Align.Center }
        };

        /// <summary>Under the large card the symbols have their names, so that you learn them.</summary>
        private void ShowPreviewMarks(TableCard card)
        {
            if (_previewMarks == null || _previewMarks.parent != _previewNotes.parent)
            {
                _previewMarks = new VisualElement { name = "card-abilities", style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, justifyContent = Justify.Center, flexShrink = 0 } };
                _previewNotes.parent.Insert(_previewNotes.parent.IndexOf(_previewNotes) + 1, _previewMarks);
            }
            var marks = card?.Marks ?? new AbilityMark[0];
            _previewMarks.style.display = marks.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            _previewMarks.Clear();
            foreach (var mark in marks)
            {
                var line = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginRight = 10, marginBottom = 4 } };
                var badge = new AbilityBadge { style = { marginRight = 5 } };
                badge.Show(mark, PreviewBadge);
                line.Add(badge);
                line.Add(new Label(mark.Symbol.Name) { style = { fontSize = 14 } });
                _previewMarks.Add(line);
            }
        }

        /// <summary>Next to the name of an opponent, and in a line of its own in your label.</summary>
        private static void ShowMana(SeatLabel label, SeatView seat, bool isLarge)
        {
            var row = label.Mana;
            var place = isLarge ? label.Root : label.Sizes.parent;
            if (row.parent != place) place.Insert(isLarge ? place.childCount : place.IndexOf(label.Sizes), row);
            row.style.display = seat.Mana.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            row.style.width = isLarge ? Length.Percent(100) : new StyleLength(StyleKeyword.Auto);
            row.style.marginTop = isLarge ? 4 : 0;
            row.Clear();
            if (seat.Mana.Count == 0) return;
            row.Add(new Label("Mana") { style = { fontSize = isLarge ? 14 : 12, marginLeft = isLarge ? 4 : 0, marginRight = 6, paddingLeft = 0, paddingRight = 0 } });
            foreach (var one in seat.Mana) AddMana(row, one, isLarge ? LargeManaSize : ManaSize);
        }

        /// <summary>A round symbol and how often it is there. What may only be spent on something has a golden ring.</summary>
        private static void AddMana(VisualElement row, FloatingMana mana, float size)
        {
            var color = ManaColors[mana.Type];
            var ring = mana.Limit.Length > 0 ? LimitRing : 0;
            row.Add(new Label(mana.Type.ToString())
            {
                pickingMode = PickingMode.Ignore,
                style =
                {
                    width = size, height = size, marginLeft = 0, marginRight = 2, marginTop = 0, marginBottom = 0, paddingLeft = 0, paddingRight = 0, paddingTop = 0, paddingBottom = 0,
                    borderTopLeftRadius = size / 2, borderTopRightRadius = size / 2, borderBottomLeftRadius = size / 2, borderBottomRightRadius = size / 2,
                    borderLeftWidth = ring, borderRightWidth = ring, borderTopWidth = ring, borderBottomWidth = ring,
                    borderLeftColor = LimitColor, borderRightColor = LimitColor, borderTopColor = LimitColor, borderBottomColor = LimitColor,
                    backgroundColor = color, color = ManaTextColor, fontSize = size * 0.62f, unityTextAlign = TextAnchor.MiddleCenter, unityFontStyleAndWeight = FontStyle.Bold, flexShrink = 0
                }
            });
            row.Add(new Label(mana.Count == 1 ? "" : "x" + mana.Count)
            {
                pickingMode = PickingMode.Ignore, style = { fontSize = size * 0.65f, color = color, marginLeft = 0, marginRight = 7, paddingLeft = 0, paddingRight = 0, flexShrink = 0 }
            });
        }

        private static VisualElement CreateMana() => new VisualElement { name = "mana", pickingMode = PickingMode.Ignore, style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0 } };
    }
}

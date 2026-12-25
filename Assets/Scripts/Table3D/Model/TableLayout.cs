using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>Where a card lies. X goes right, Z goes towards the top of the screen, and Y goes up from the table.</summary>
    public readonly struct CardPlacement
    {
        public CardPlacement(TableCard card, float x, float y, float z, float scale, float visibleWidth)
        {
            Card = card;
            X = x;
            Y = y;
            Z = z;
            Scale = scale;
            VisibleWidth = visibleWidth;
        }

        public TableCard Card { get; }
        public float X { get; }

        /// <summary>The height of the card's lower side.</summary>
        public float Y { get; }
        public float Z { get; }

        /// <summary>How large the card is, compared with the card prefab.</summary>
        public float Scale { get; }

        /// <summary>How much of the card, from its left, the next card in the row leaves free.</summary>
        public float VisibleWidth { get; }
        public float Width => (Card.IsTapped ? TableLayout.CardDepth : TableLayout.CardWidth) * Scale;
        public float Depth => (Card.IsTapped ? TableLayout.CardWidth : TableLayout.CardDepth) * Scale;
    }

    /// <summary>The part of the table that belongs to a player.</summary>
    public readonly struct SeatPlacement
    {
        public SeatPlacement(int playerId, float left, float right, float labelRight, float labelZ)
        {
            PlayerId = playerId;
            Left = left;
            Right = right;
            LabelRight = labelRight;
            LabelZ = labelZ;
        }

        public int PlayerId { get; }
        public float Left { get; }
        public float Right { get; }

        /// <summary>The label with the player's name begins at <see cref="Left"/> and ends here.</summary>
        public float LabelRight { get; }
        public float LabelZ { get; }
    }

    /// <summary>
    /// Puts the cards on the table for the person at the screen. Their own cards take up most of it, with the hand at the
    /// bottom. The opponents are next to each other at the top, smaller, in turn order from the left. Their hands and
    /// libraries are only numbers in their labels, because there is nothing to see.
    /// </summary>
    public sealed class TableLayout
    {
        // The size of CardPrefab.
        public const float CardWidth = 0.63f;
        public const float CardDepth = 0.88f;
        public const float CardThickness = 0.01f;

        /// <summary>From the top of the screen to the bottom. The width depends on the shape of the window.</summary>
        public const float TableDepth = 10;
        public const float MinimumWidth = 11;

        private const float Gap = 0.08f;
        private const float SeatGap = 0.35f;

        /// <summary>Cards that overlap lie on each other, so that they do not flicker.</summary>
        private const float Lift = 0.012f;

        /// <summary>The middle of a row, and the size of its cards.</summary>
        private readonly struct Row
        {
            public Row(float z, float scale)
            {
                Z = z;
                Scale = scale;
            }

            public float Z { get; }
            public float Scale { get; }
            public float CardWidth => TableLayout.CardWidth * Scale;
        }

        // From the top to the bottom.
        private const float OpponentLabel = 4.72f;
        private static readonly Row OpponentLands = new Row(4.05f, 0.9f);
        private static readonly Row OpponentCreatures = new Row(2.94f, 1.5f);
        private static readonly Row Stack = new Row(1.71f, 1.2f);
        private static readonly Row Creatures = new Row(0.09f, 2.3f);
        private static readonly Row Lands = new Row(-1.66f, 1.5f);
        private static readonly Row Hand = new Row(-3.66f, 2.85f);

        private readonly List<CardPlacement> _cards = new List<CardPlacement>();
        private readonly List<SeatPlacement> _seats = new List<SeatPlacement>();

        /// <param name="view">What to show.</param>
        /// <param name="width">How wide the table is when it is <see cref="TableDepth"/> deep.</param>
        public TableLayout(TableView view, float width)
        {
            Width = Math.Max(MinimumWidth, width);
            var edge = Width / 2;
            AddOwnSeat(view.Seats[TableGame.You], -edge, edge);

            var opponents = view.Seats.Where(s => s.PlayerId != TableGame.You).ToList();
            var share = (Width - SeatGap * (opponents.Count - 1)) / opponents.Count;
            for (var i = 0; i < opponents.Count; i++)
            {
                var left = -edge + i * (share + SeatGap);
                AddOpponent(opponents[i], left, left + share);
            }
            AddRow(view.Stack, -edge / 2, edge / 2, Stack);
        }

        public float Width { get; }

        /// <summary>Later cards lie on top of earlier ones.</summary>
        public IReadOnlyList<CardPlacement> Cards => _cards;

        /// <summary>The first one is your own.</summary>
        public IReadOnlyList<SeatPlacement> Seats => _seats;

        private void AddOwnSeat(SeatView seat, float left, float right)
        {
            // The label shares a row with the stack.
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, left / 2 - Gap, Stack.Z));
            AddRow(seat.FrontRow, left, right, Creatures);
            AddRow(seat.BackRow, left, AddPiles(right, Lands, seat.Library, seat.Graveyard, seat.Exile), Lands);

            var commandRight = left + Hand.CardWidth * (seat.CommandZone.Count > 1 ? 1.5f : 1);
            AddRow(seat.CommandZone, left, commandRight, Hand);
            AddRow(seat.Hand, commandRight + Gap * 3, right, Hand);
        }

        private void AddOpponent(SeatView seat, float left, float right)
        {
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, right, OpponentLabel));
            AddRow(seat.FrontRow, left, right, OpponentCreatures);
            var commandRight = left + OpponentLands.CardWidth * (seat.CommandZone.Count > 1 ? 1.5f : 1);
            AddRow(seat.CommandZone, left, commandRight, OpponentLands);
            AddRow(seat.BackRow, commandRight + Gap, AddPiles(right, OpponentLands, seat.Graveyard, seat.Exile), OpponentLands);
        }

        /// <summary>Each pile has a fixed place, also when there is none.</summary>
        /// <returns>Where the free space to the left of the piles ends.</returns>
        private float AddPiles(float right, Row row, params TableCard[] piles)
        {
            var width = row.CardWidth + Gap;
            var left = right - piles.Length * width;
            for (var i = 0; i < piles.Length; i++)
            {
                if (piles[i] != null) AddRow(new[] { piles[i] }, left + i * width, left + (i + 1) * width, row);
            }
            return left - Gap;
        }

        /// <summary>Puts cards side by side in the middle of the given space. They overlap if there are too many.</summary>
        private void AddRow(IReadOnlyList<TableCard> cards, float left, float right, Row row)
        {
            if (cards.Count == 0) return;
            var widths = cards.Select(c => (c.IsTapped ? CardDepth : CardWidth) * row.Scale).ToList();
            // Where each card would begin, counted from the first one. Tapped cards are wider, so any of them can be the one
            // that reaches the end of the space first.
            var starts = widths.Select((_, i) => widths.Take(i).Sum(w => w + Gap)).ToList();
            var squeeze = Enumerable.Range(1, cards.Count - 1).Select(i => Math.Max(0, right - left - widths[i]) / starts[i]).Append(1).Min();
            var total = widths.Select((w, i) => starts[i] * squeeze + w).Max();

            var x = (left + right - total) / 2;
            for (var i = 0; i < cards.Count; i++)
            {
                var step = (widths[i] + Gap) * squeeze;
                var visible = i == cards.Count - 1 ? widths[i] : Math.Min(widths[i], step);
                _cards.Add(new CardPlacement(cards[i], x + widths[i] / 2, i * Lift, row.Z, row.Scale, visible));
                x += step;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>Where a card lies. X goes right, Z goes away from the viewer, and Y goes up from the table.</summary>
    public readonly struct CardPlacement
    {
        public CardPlacement(TableCard card, float x, float y, float z, float visibleWidth)
        {
            Card = card;
            X = x;
            Y = y;
            Z = z;
            VisibleWidth = visibleWidth;
        }

        public TableCard Card { get; }
        public float X { get; }

        /// <summary>The height of the card's lower side.</summary>
        public float Y { get; }
        public float Z { get; }

        /// <summary>How much of the card, from its left, the next card in the row leaves free.</summary>
        public float VisibleWidth { get; }
        public float Width => Card.IsTapped ? TableLayout.CardDepth : TableLayout.CardWidth;
        public float Depth => Card.IsTapped ? TableLayout.CardWidth : TableLayout.CardDepth;
    }

    /// <summary>The part of the table that belongs to a player.</summary>
    public readonly struct SeatPlacement
    {
        public SeatPlacement(int playerId, float left, float right, bool isNear)
        {
            PlayerId = playerId;
            Left = left;
            Right = right;
            IsNear = isNear;
        }

        public int PlayerId { get; }
        public float Left { get; }
        public float Right { get; }

        /// <summary>True for the seat on the viewer's side.</summary>
        public bool IsNear { get; }

        /// <summary>Where the player's name goes, at the outer edge of the table.</summary>
        public float LabelZ => IsNear ? -TableLayout.LabelRow : TableLayout.LabelRow;
    }

    /// <summary>
    /// Puts the cards on the table: one player along the near side, and the others next to each other along the
    /// far side, in turn order from the left. All cards face the viewer, so nobody's cards are upside down.
    /// </summary>
    public sealed class TableLayout
    {
        // The size of CardPrefab.
        public const float CardWidth = 0.63f;
        public const float CardDepth = 0.88f;
        public const float CardThickness = 0.01f;

        public const float TableWidth = 12.4f;
        public const float TableDepth = 9.4f;

        // Distances from the middle of the table, where the stack is.
        internal const float FrontRow = 1.15f;
        internal const float BackRow = 2.15f;
        internal const float OuterRow = 3.2f;
        internal const float LabelRow = 4.2f;

        private const float Gap = 0.08f;
        private const float SeatGap = 0.35f;

        /// <summary>Cards that overlap lie on each other, so that they do not flicker.</summary>
        private const float Lift = 0.012f;

        private readonly List<CardPlacement> _cards = new List<CardPlacement>();
        private readonly List<SeatPlacement> _seats = new List<SeatPlacement>();

        /// <param name="view">What to show.</param>
        /// <param name="nearPlayerId">Who sits on the viewer's side.</param>
        public TableLayout(TableView view, int nearPlayerId)
        {
            var count = view.Seats.Count;
            AddSeat(view.Seats[nearPlayerId], -TableWidth / 2, TableWidth / 2, isNear: true);
            var width = (TableWidth - SeatGap * (count - 2)) / (count - 1);
            for (var i = 0; i < count - 1; i++)
            {
                var left = -TableWidth / 2 + i * (width + SeatGap);
                AddSeat(view.Seats[(nearPlayerId + 1 + i) % count], left, left + width, isNear: false);
            }
            AddRow(view.Stack, -TableWidth / 4, TableWidth / 4, 0);
        }

        /// <summary>Later cards lie on top of earlier ones.</summary>
        public IReadOnlyList<CardPlacement> Cards => _cards;
        public IReadOnlyList<SeatPlacement> Seats => _seats;

        private void AddSeat(SeatView seat, float left, float right, bool isNear)
        {
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, isNear));
            var side = isNear ? -1 : 1;
            AddRow(seat.FrontRow, left, right, side * FrontRow);
            AddRow(seat.BackRow, left, right, side * BackRow);

            // The outer row has the commanders on the left, the hand, and then a fixed place for each pile.
            var z = side * OuterRow;
            var commandWidth = CardWidth * 1.4f;
            AddRow(seat.CommandZone, left, left + commandWidth, z);
            var piles = new[] { seat.Library, seat.Graveyard, seat.Exile };
            var pilesLeft = right - piles.Length * (CardWidth + Gap);
            for (var i = 0; i < piles.Length; i++)
            {
                if (piles[i] == null) continue;
                var pileLeft = pilesLeft + i * (CardWidth + Gap);
                AddRow(new[] { piles[i] }, pileLeft, pileLeft + CardWidth + Gap, z, isPile: true);
            }
            AddRow(seat.Hand, left + commandWidth + Gap, pilesLeft - Gap, z);
        }

        /// <summary>Puts cards side by side in the middle of the given space. They overlap if there are too many.</summary>
        private void AddRow(IReadOnlyList<TableCard> cards, float left, float right, float z, bool isPile = false)
        {
            if (cards.Count == 0) return;
            var widths = cards.Select(c => c.IsTapped && !isPile ? CardDepth : CardWidth).ToList();
            var last = widths[widths.Count - 1];
            var steps = widths.Take(widths.Count - 1).Sum(w => w + Gap);
            var scale = steps == 0 ? 1 : Math.Min(1, Math.Max(0, right - left - last) / steps);

            var x = (left + right) / 2 - (steps * scale + last) / 2;
            for (var i = 0; i < cards.Count; i++)
            {
                var step = (widths[i] + Gap) * scale;
                var visible = i == cards.Count - 1 ? widths[i] : Math.Min(widths[i], step);
                _cards.Add(new CardPlacement(cards[i], x + widths[i] / 2, i * Lift, z, visible));
                x += step;
            }
        }
    }
}

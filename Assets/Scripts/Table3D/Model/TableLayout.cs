using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>Where a card lies. X goes right, Z goes towards the top of the screen, and Y goes up from the table.</summary>
    public readonly struct CardPlacement
    {
        public CardPlacement(TableCard card, float x, float y, float z, float scale, float visibleWidth, float tilt = 0, float drop = 0)
        {
            Card = card;
            X = x;
            Y = y;
            Z = z;
            Scale = scale;
            VisibleWidth = visibleWidth;
            Tilt = tilt;
            Drop = drop;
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

        /// <summary>How far a card in a fanned hand leans to the right, in degrees.</summary>
        public float Tilt { get; }

        /// <summary>How much lower than the rest of its row a card in a fanned hand lies.</summary>
        public float Drop { get; }

        /// <summary>How the card is drawn when it has arrived.</summary>
        public CardPose Pose => new CardPose(X, Z - Drop, Scale, Card.IsTapped ? 1 : Tilt / 90);
        public float Width => (Card.IsTapped ? TableLayout.CardDepth : TableLayout.CardWidth) * Scale;
        public float Depth => (Card.IsTapped ? TableLayout.CardWidth : TableLayout.CardDepth) * Scale;
    }

    /// <summary>The part of the table that belongs to a player.</summary>
    public readonly struct SeatPlacement
    {
        public SeatPlacement(int playerId, float left, float right, float labelRight, float labelZ, float labelHeight)
        {
            LabelHeight = labelHeight;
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
        public float LabelHeight { get; }
    }

    /// <summary>Where the play mat of a player lies.</summary>
    public readonly struct MatPlacement
    {
        public MatPlacement(int playerId, float left, float right, float bottom, float top)
        {
            PlayerId = playerId;
            Left = left;
            Right = right;
            Bottom = bottom;
            Top = top;
        }

        public int PlayerId { get; }
        public float Left { get; }
        public float Right { get; }
        public float Bottom { get; }
        public float Top { get; }
    }

    /// <summary>What a marked place on the play mat is for.</summary>
    public enum MatArea { Seat, Creatures, Lands, Support, CommandZone, Library, Graveyard, Exile, Hand }

    /// <summary>A marked place on the play mat.</summary>
    public readonly struct AreaPlacement
    {
        public AreaPlacement(MatArea area, int playerId, float left, float right, float bottom, float top, bool isEmpty)
        {
            Area = area;
            PlayerId = playerId;
            Left = left;
            Right = right;
            Bottom = bottom;
            Top = top;
            IsEmpty = isEmpty;
        }

        public MatArea Area { get; }
        public int PlayerId { get; }
        public float Left { get; }
        public float Right { get; }
        public float Bottom { get; }
        public float Top { get; }

        /// <summary>Only then is there room to say what the place is for.</summary>
        public bool IsEmpty { get; }
    }

    /// <summary>
    /// Puts the cards on the table for the person at the screen. Their own cards take up most of it, with the hand at the
    /// bottom. The opponents are next to each other at the top, smaller, in turn order from the left. Their hands and
    /// libraries are only numbers in their labels as long as there is nothing to see. When one player is looked at closely,
    /// the table belongs to that player, and of the others only the labels and your own hand stay.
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

        /// <summary>A hand is held like a fan: the outermost cards lean the most, in degrees, and lie the lowest.</summary>
        private const float MostTilt = 5;
        private const float TiltPerCard = 1.4f;
        private const float MostDrop = 0.12f;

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
            public Row With(float scale) => new Row(Z, scale);
        }

        /// <summary>The rows from the top to the bottom. Together they fill the depth of the table.</summary>
        private sealed class Rows
        {
            public Row OpponentLands;
            public Row OpponentCreatures;
            public Row Creatures;
        }

        private const float OpponentLabel = 4.72f;
        private const float OpponentLabelHeight = 0.52f;

        /// <summary>A single opponent has the whole width, so their cards can be larger.</summary>
        private static readonly Rows OneOpponent = new Rows
        {
            OpponentLands = new Row(3.89f, 1.2f), OpponentCreatures = new Row(2.34f, 2.1f), Creatures = new Row(0.12f, 2.45f)
        };

        private static readonly Rows ManyOpponents = new Rows
        {
            OpponentLands = new Row(3.98f, 1), OpponentCreatures = new Row(2.49f, 2.2f), Creatures = new Row(0.22f, 2.5f)
        };

        private static readonly Row Lands = new Row(-1.7f, 1.5f);
        private static readonly Row Hand = new Row(-3.66f, 2.55f);

        /// <summary>Creatures get smaller before they overlap, but not smaller than this.</summary>
        private const float SmallestOpponentCreature = 1.5f;
        private const float SmallestCreature = 2;

        /// <summary>Your creatures may overlap a little, because they are easier to read in one row of large cards.</summary>
        private const float LeastOfYours = 0.55f;
        private const int MostCreatureRows = 3;

        /// <summary>The same for your hand, so that you can see what cards cost. A card you point at gets larger.</summary>
        private const float SmallestHand = 1.3f;

        /// <summary>Untapped cards are narrower than tapped ones. Counting on this width keeps a row from changing when cards tap.</summary>
        private const float UsualWidth = 0.7f;

        /// <summary>How much of an attached card can be seen, from its left. The rest lies under the card that it is attached to.</summary>
        private const float TuckedPart = 0.42f;

        /// <summary>Lands, artifacts and enchantments get smaller before they overlap, but not smaller than this.</summary>
        private const float SmallestLand = 1.25f;
        private const float SmallestCloseLand = 1.9f;

        /// <summary>How much of the row your artifacts and enchantments get when your lands need all of it, and the most those of an opponent get beside the creatures.</summary>
        private const float SupportShare = 0.3f;
        private const float MostOpponentSupport = 0.4f;

        /// <summary>Your label is to the left of your lands.</summary>
        private const float LabelWidth = 4;

        // What is about to happen is shown at the right end of your creatures: the spells, and to their left what they do.
        private const float StackScale = 2;
        private const float StackWidth = 1.7f;
        private const float CalloutWidth = 3.2f;

        // The same when one player has the table. The labels of the others and your hand stay where they are.
        private static readonly Row CloseStack = new Row(3.89f, 1.2f);
        private const float CloseLabelHeight = 1.04f;

        /// <summary>The box is less high there, so it is wider.</summary>
        private const float CloseCalloutWidth = 4.8f;
        private static readonly Row CloseCreatures = new Row(1.84f, 3.3f);
        private static readonly Row CloseLands = new Row(-0.96f, 2.8f);

        private readonly List<CardPlacement> _cards = new List<CardPlacement>();
        private readonly List<SeatPlacement> _seats = new List<SeatPlacement>();
        private readonly List<AreaPlacement> _areas = new List<AreaPlacement>();
        private readonly List<MatPlacement> _mats = new List<MatPlacement>();
        private readonly int _nearSeat;

        /// <param name="view">What to show.</param>
        /// <param name="width">How wide the table is when it is <see cref="TableDepth"/> deep.</param>
        /// <param name="closeSeat">The player to look at closely, or null for the full board.</param>
        /// <param name="isAsking">Keeps the place of the box free, also when nothing is about to happen.</param>
        public TableLayout(TableView view, float width, int? closeSeat = null, bool isAsking = false)
        {
            Width = Math.Max(MinimumWidth, width);
            _nearSeat = view.NearSeat;
            var edge = Width / 2;
            var you = view.Seats[view.NearSeat];
            var large = view.Seats[closeSeat ?? view.NearSeat];
            var isClose = closeSeat != null;
            var others = view.Seats.Where(s => s != large).ToList();
            var rows = others.Count == 1 ? OneOpponent : ManyOpponents;
            var hasBox = isAsking || view.StackItems.Count > 0 || view.Stack.Count > 0;
            var stackLeft = edge - (view.Stack.Count > 0 ? StackWidth : 0);
            if (isClose)
            {
                AddCloseSeat(large, large == you, -edge, edge, hasBox ? -edge / 2 - Gap : -Gap);
                AddRow(view.Stack, -edge / 2, edge / 2, CloseStack);
                (CalloutLeft, CalloutRight) = (_cards.Where(c => view.Stack.Contains(c.Card)).Select(c => c.X + c.Width / 2 + Gap).Append(-CalloutWidth / 2).Max(), edge);
                CalloutRight = Math.Min(CalloutRight, CalloutLeft + CloseCalloutWidth);
                (CalloutZ, CalloutHeight) = (CloseStack.Z, CloseLabelHeight);
            }
            else
            {
                (CalloutLeft, CalloutRight) = (stackLeft - CalloutWidth, stackLeft - Gap);
                (CalloutZ, CalloutHeight) = (rows.Creatures.Z, CardDepth * rows.Creatures.Scale);
                AddYourSeat(you, -edge, edge, rows.Creatures, hasBox ? CalloutLeft - Gap : edge);
            }
            AddHand(you, -edge, edge, isClose && large != you);

            var share = (Width - SeatGap * (others.Count - 1)) / others.Count;
            for (var i = 0; i < others.Count; i++)
            {
                var left = -edge + i * (share + SeatGap);
                if (isClose) _seats.Add(new SeatPlacement(others[i].PlayerId, left, left + share, left + share, OpponentLabel, OpponentLabelHeight));
                else AddOpponent(others[i], left, left + share, rows);
            }
            if (!isClose) AddRow(view.Stack, stackLeft, edge, rows.Creatures.With(StackScale));
        }

        public float Width { get; }

        // Where the box is that tells what is about to happen. No card lies there while something is.
        public float CalloutLeft { get; }
        public float CalloutRight { get; }
        public float CalloutZ { get; }
        public float CalloutHeight { get; }

        /// <summary>Later cards lie on top of earlier ones.</summary>
        public IReadOnlyList<CardPlacement> Cards => _cards;

        /// <summary>The first one has the largest part of the table. That is your own, unless you look at someone else.</summary>
        public IReadOnlyList<SeatPlacement> Seats => _seats;

        /// <summary>The marked places. Each seat comes before the places in it.</summary>
        public IReadOnlyList<AreaPlacement> Areas => _areas;

        /// <summary>The play mats. They do not overlap, and everything of a player lies on theirs. In the close view the others have none.</summary>
        public IReadOnlyList<MatPlacement> Mats => _mats;

        private void AddMat(SeatView seat, float left, float right, float bottom, Row creatures) =>
            _mats.Add(new MatPlacement(seat.PlayerId, left - Gap, right + Gap, bottom, creatures.Z + CardDepth * creatures.Scale / 2 + Gap));

        private void AddYourSeat(SeatView seat, float left, float right, Row creatures, float creaturesRight)
        {
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, left + LabelWidth, Lands.Z, CardDepth * Lands.Scale));
            AddMat(seat, left, right, -TableDepth / 2, creatures);
            AddCreatures(seat, left, right, creaturesRight, creatures);
            AddLands(seat, left + LabelWidth + Gap, right, Lands, SmallestLand, 0);
        }

        /// <summary>The label of the player who is looked at closely shares a row with the stack.</summary>
        private void AddCloseSeat(SeatView seat, bool isYours, float left, float right, float labelRight)
        {
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, labelRight, CloseStack.Z, CloseLabelHeight));
            AddMat(seat, left, right, seat.PlayerId == _nearSeat ? -TableDepth / 2 : CloseLands.Z - CardDepth * CloseLands.Scale / 2 - Gap, CloseCreatures);
            AddCreatures(seat, left, right, right, CloseCreatures);
            AddLands(seat, isYours ? left : AddCommandZone(seat, left, CloseLands), right, CloseLands, SmallestCloseLand, LeastOfYours);
        }

        private void AddCreatures(SeatView seat, float left, float right, float freeRight, Row row)
        {
            AddArea(MatArea.Creatures, seat, left, right, row, seat.FrontRow.Count == 0);
            AddCreatureRows(seat.FrontRow, left, freeRight, row, SmallestCreature, LeastOfYours, (left + right) / 2);
        }

        /// <summary>Lands on the left, and artifacts and enchantments between them and the piles. Each side can use what the other does not need.</summary>
        private void AddLands(SeatView seat, float left, float right, Row row, float smallest, float leastVisible)
        {
            var landsRight = AddPiles(seat, right, row, WithOpenHand(seat, MatArea.Library, MatArea.Graveyard, MatArea.Exile));
            var width = landsRight - left;
            float FindNeed(IReadOnlyList<TableCard> cards) => CountPlaces(cards) * (UsualWidth * row.Scale + Gap);
            var free = width - FindNeed(seat.BackRow);
            var need = FindNeed(seat.SideRow);
            var least = Math.Min(SupportShare * width, Math.Max(row.CardWidth, Math.Max(free, need)));
            var supportLeft = landsRight - Math.Max(least, Math.Min(need, Math.Max(width / 2, free)));
            AddArea(MatArea.Lands, seat, left, supportLeft - Gap, row, seat.BackRow.Count == 0);
            AddCreatureRows(seat.BackRow, left, supportLeft - Gap, row, smallest, leastVisible);
            AddArea(MatArea.Support, seat, supportLeft, landsRight, row, seat.SideRow.Count == 0);
            AddCreatureRows(seat.SideRow, supportLeft, landsRight, row, smallest, leastVisible);
        }

        /// <summary>How many whole cards need as much room as these.</summary>
        private static float CountPlaces(IEnumerable<TableCard> cards) => cards.Sum(c => c.IsTucked ? TuckedPart : 1);

        /// <summary>The row with cards as large as they can be without overlapping, within limits.</summary>
        private static Row Fit(Row row, float cards, float width, float smallest, float cardWidth = UsualWidth)
        {
            if (cards == 0) return row;
            return row.With(Math.Max(smallest, Math.Min(row.Scale, (width - Gap * (cards - 1)) / (cardWidth * cards))));
        }

        /// <summary>Your hand is always there, because you can need it at any time.</summary>
        private void AddHand(SeatView you, float left, float right, bool isOtherSeatLarge)
        {
            var handLeft = AddCommandZone(you, left, Hand) + Gap;
            AddArea(MatArea.Hand, you, handLeft, right, Hand, !isOtherSeatLarge && you.Hand.Count == 0);
            AddRow(you.Hand, handLeft + Gap, right - Gap, Fit(Hand, you.Hand.Count, right - handLeft - 2 * Gap, SmallestHand, CardWidth), isFan: true);
        }

        private void AddOpponent(SeatView seat, float left, float right, Rows rows)
        {
            _seats.Add(new SeatPlacement(seat.PlayerId, left, right, right, OpponentLabel, OpponentLabelHeight));
            var (creatures, lands) = (rows.OpponentCreatures, rows.OpponentLands);
            var bottom = creatures.Z - CardDepth * creatures.Scale / 2 - Gap;
            _areas.Add(new AreaPlacement(MatArea.Seat, seat.PlayerId, left - Gap, right + Gap, bottom, TableDepth / 2, false));
            _mats.Add(new MatPlacement(seat.PlayerId, left - Gap, right + Gap, bottom, TableDepth / 2));
            AddCreatureRows(seat.FrontRow, left, AddOpponentSupport(seat, left, right, creatures), creatures, SmallestOpponentCreature, 1);
            var landsLeft = AddCommandZone(seat, left, lands);
            // Their deck is only a number, unless you may look at its top card and perhaps play it.
            var piles = seat.Library?.IsFaceUp == true ? new[] { MatArea.Library, MatArea.Graveyard, MatArea.Exile } : new[] { MatArea.Graveyard, MatArea.Exile };
            AddRow(seat.BackRow, landsLeft, AddPiles(seat, right, lands, WithOpenHand(seat, piles)), lands);
        }

        /// <summary>Two rows of small cards at the right of the creatures, only when there are any.</summary>
        /// <returns>Where the creatures end.</returns>
        private float AddOpponentSupport(SeatView seat, float left, float right, Row creatures)
        {
            if (seat.SideRow.Count == 0) return right;
            var scale = (creatures.Scale - Gap / CardDepth) / 2;
            var groups = Group(seat.SideRow);
            var rows = new[] { groups.Take((groups.Count + 1) / 2), groups.Skip((groups.Count + 1) / 2) }.Select(r => r.SelectMany(g => g).ToList()).ToList();
            var width = Math.Min(MostOpponentSupport * (right - left), rows.Max(CountPlaces) * (CardDepth * scale + Gap));
            AddArea(MatArea.Support, seat, right - width, right, creatures, false);
            for (var i = 0; i < 2; i++) AddRow(rows[i], right - width, right, new Row(creatures.Z + (0.5f - i) * (CardDepth * scale + Gap), scale));
            return right - width - Gap;
        }

        /// <summary>Each card with what is attached to it, which must not be torn apart.</summary>
        private static List<List<TableCard>> Group(IReadOnlyList<TableCard> cards)
        {
            var groups = new List<List<TableCard>>();
            for (var i = 0; i < cards.Count; i++)
            {
                if (i == 0 || !cards[i - 1].IsTucked) groups.Add(new List<TableCard>());
                groups[groups.Count - 1].Add(cards[i]);
            }
            return groups;
        }

        /// <summary>A hand that you may look at has a place in front of the other piles. That of whoever is nearest lies at the bottom anyway.</summary>
        private MatArea[] WithOpenHand(SeatView seat, params MatArea[] piles) => seat.PlayerId != _nearSeat && seat.OpenHand != null ? piles.Prepend(MatArea.Hand).ToArray() : piles;

        /// <summary>
        /// In several rows when there are too many for one. Otherwise they would cover each other's power and toughness.
        /// </summary>
        /// <param name="leastVisible">How much of the width of a card has to be seen, from 0 to 1.</param>
        private void AddCreatureRows(IReadOnlyList<TableCard> cards, float left, float right, Row row, float smallest, float leastVisible, float? middle = null)
        {
            if (cards.Count == 0) return;
            var width = right - left;
            var places = CountPlaces(cards);
            bool HasRoom(float inRow, float scale) => inRow * (UsualWidth * scale * leastVisible + Gap) - Gap <= width + 0.001f;
            var fitted = Fit(row, places, width, smallest);
            if (leastVisible <= 0 || HasRoom(places, fitted.Scale))
            {
                AddRow(cards, left, right, fitted, middle: middle);
                return;
            }
            var count = 2;
            while (count < MostCreatureRows && !HasRoom((float)Math.Ceiling(places / count), FindScale(count))) count++;
            var inEach = (float)Math.Ceiling(places / count);
            var inRows = Enumerable.Range(0, count).Select(_ => new List<TableCard>()).ToList();
            var current = 0;
            foreach (var group in Group(cards))
            {
                if (current < count - 1 && inRows[current].Count > 0 && CountPlaces(inRows[current]) + CountPlaces(group) > inEach + 0.001f) current++;
                inRows[current].AddRange(group);
            }
            var part = Fit(row.With(FindScale(count)), inEach, width, 0.8f * FindScale(count));
            var step = CardDepth * FindScale(count) + Gap;
            for (var i = 0; i < count; i++)
            {
                AddRow(inRows[i], left, right, new Row(row.Z + step * ((count - 1) / 2f - i), part.Scale), middle: middle);
            }

            float FindScale(int rows) => (row.Scale - Gap * (rows - 1) / CardDepth) / rows;
        }

        /// <returns>Where the free space to the right of it begins.</returns>
        private float AddCommandZone(SeatView seat, float left, Row row)
        {
            var right = left + row.CardWidth * (seat.CommandZone.Count > 1 ? 1.5f : 1);
            AddArea(MatArea.CommandZone, seat, left, right, row, seat.CommandZone.Count == 0);
            AddRow(seat.CommandZone, left, right, row);
            return right + Gap;
        }

        private void AddArea(MatArea area, SeatView seat, float left, float right, Row row, bool isEmpty)
        {
            var half = CardDepth * row.Scale / 2;
            _areas.Add(new AreaPlacement(area, seat.PlayerId, left, right, row.Z - half, row.Z + half, isEmpty));
        }

        /// <summary>Each pile has a fixed place, also when there is none.</summary>
        /// <returns>Where the free space to the left of the piles ends.</returns>
        private float AddPiles(SeatView seat, float right, Row row, params MatArea[] piles)
        {
            var width = row.CardWidth + Gap;
            var left = right - piles.Length * width + Gap;
            for (var i = 0; i < piles.Length; i++)
            {
                var pile = piles[i] == MatArea.Library ? seat.Library : piles[i] == MatArea.Graveyard ? seat.Graveyard : piles[i] == MatArea.Hand ? seat.OpenHand : seat.Exile;
                AddArea(piles[i], seat, left + i * width, left + i * width + row.CardWidth, row, pile == null);
                if (pile != null) AddRow(new[] { pile }, left + i * width, left + i * width + row.CardWidth, row);
            }
            return left - Gap;
        }

        /// <summary>
        /// Puts cards side by side in the middle of the given space, or as near as possible to another middle. They overlap if
        /// there are too many.
        /// </summary>
        private void AddRow(IReadOnlyList<TableCard> cards, float left, float right, Row row, bool isFan = false, float? middle = null)
        {
            if (cards.Count == 0) return;
            var widths = cards.Select(c => (c.IsTapped ? CardDepth : CardWidth) * row.Scale).ToList();
            // Where each card would begin, counted from the first one. Tapped cards are wider, so any of them can be the one
            // that reaches the end of the space first.
            var steps = widths.Select((w, i) => cards[i].IsTucked && i < cards.Count - 1 ? w * TuckedPart : w + Gap).ToList();
            var starts = steps.Select((_, i) => steps.Take(i).Sum()).ToList();
            var squeeze = Enumerable.Range(1, cards.Count - 1).Select(i => Math.Max(0, right - left - widths[i]) / starts[i]).Append(1).Min();
            var total = widths.Select((w, i) => starts[i] * squeeze + w).Max();

            var x = Math.Max(left, Math.Min(right - total, (middle ?? (left + right) / 2) - total / 2));
            for (var i = 0; i < cards.Count; i++)
            {
                var step = steps[i] * squeeze;
                var visible = i == cards.Count - 1 ? widths[i] : Math.Min(widths[i], step);
                var tilt = isFan ? (i - (cards.Count - 1) / 2f) * Math.Min(TiltPerCard, 2 * MostTilt / Math.Max(1, cards.Count - 1)) : 0;
                var drop = MostDrop * tilt * tilt / (MostTilt * MostTilt);
                _cards.Add(new CardPlacement(cards[i], x + widths[i] / 2, i * Lift, row.Z, row.Scale, visible, tilt, drop));
                x += step;
            }
        }
    }
}

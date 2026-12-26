using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>A card on the table where it is at this moment, which may be on its way.</summary>
    public sealed class MovingCard
    {
        internal MovingCard(TableCard card, CardPose to, float width)
        {
            Card = card;
            To = Now = From = Shown = to;
            VisibleWidth = width;
        }

        public TableCard Card { get; }

        /// <summary>Where and how it lies now.</summary>
        public CardPose Now { get; internal set; }

        /// <summary>The same with a card of your hand raised while it is pointed at. Only the drawing of the card follows this.</summary>
        public CardPose Shown { get; internal set; }

        /// <summary>From 0 in its place to 1 when it is raised.</summary>
        public float Raised { get; internal set; }

        /// <summary>Like <see cref="CardPlacement.VisibleWidth"/> when it has arrived.</summary>
        public float VisibleWidth { get; }

        /// <summary>True for a card that has already left its place, and is only shown until it has arrived.</summary>
        public bool IsLeaving { get; internal set; }

        /// <summary>True for a card that goes from one place to another, over the others.</summary>
        public bool IsFlying { get; internal set; }

        internal CardPose From { get; set; }
        internal CardPose To { get; set; }

        /// <summary>The moment when it starts to move.</summary>
        internal float Start { get; set; }

        /// <summary>For an attacker that hits: where it goes, and comes back from.</summary>
        internal (float X, float Z)? Hits { get; set; }
        internal float HitStart { get; set; }

        internal void Follow(MovingCard old)
        {
            (From, Start, Hits, HitStart, IsFlying) = (old.From, old.Start, old.Hits, old.HitStart, old.IsFlying);
        }
    }

    /// <summary>The middle of a card, its size, and how far it is turned: 0 is upright and 1 tapped.</summary>
    public readonly struct CardPose
    {
        public CardPose(float x, float z, float scale, float turn)
        {
            X = x;
            Z = z;
            Scale = scale;
            Turn = turn;
        }

        public float X { get; }
        public float Z { get; }
        public float Scale { get; }
        public float Turn { get; }

        internal static CardPose Between(CardPose a, CardPose b, float part) =>
            new CardPose(a.X + (b.X - a.X) * part, a.Z + (b.Z - a.Z) * part, a.Scale + (b.Scale - a.Scale) * part, a.Turn + (b.Turn - a.Turn) * part);

        internal bool IsNear(CardPose other) => Math.Abs(X - other.X) + Math.Abs(Z - other.Z) + Math.Abs(Scale - other.Scale) + Math.Abs(Turn - other.Turn) < 0.01f;
    }

    /// <summary>A number that rises from a card or a player, or a shot that flies there.</summary>
    public sealed class TableFlash
    {
        internal TableFlash(string text, float fromX, float fromZ, float x, float z, float start, float time)
        {
            Text = text;
            FromX = fromX;
            FromZ = fromZ;
            X = x;
            Z = z;
            Start = start;
            Time = time;
        }

        /// <summary>Null for a shot.</summary>
        public string Text { get; }
        public float FromX { get; }
        public float FromZ { get; }
        public float X { get; }
        public float Z { get; }
        internal float Start { get; }
        internal float Time { get; }

        /// <summary>From 0 to 1 while it is shown, and otherwise null.</summary>
        public float? Part { get; internal set; }
    }

    /// <summary>
    /// Moves the cards from where they were to where they are now, and shows damage. It only looks at what the table shows
    /// before and after, together with what happened in between. So it cannot change the game, and also works for a game that
    /// runs elsewhere.
    /// </summary>
    public sealed class TableMotion
    {
        /// <summary>How long a card is on its way, in seconds.</summary>
        private const float FlightTime = 0.38f;

        /// <summary>From the start of an attack to the hit, and how long that and the way back take.</summary>
        private const float HitTime = 0.22f;
        private const float LungeTime = 0.5f;

        /// <summary>How much of the way to its target an attacker goes.</summary>
        private const float LungeWay = 0.45f;
        private const float ShotTime = 0.3f;
        private const float NumberTime = 1.1f;

        /// <summary>The size of a card that comes from or goes to a player's label.</summary>
        private const float SmallScale = 0.5f;

        /// <summary>How long a card of your hand takes to come up, and how much larger it is then.</summary>
        private const float RaiseTime = 0.1f;
        private const float RaisedScale = 3.3f;

        private int? _raised;
        private List<MovingCard> _cards = new List<MovingCard>();
        private readonly List<TableFlash> _flashes = new List<TableFlash>();
        private TableLayout _layout;
        private float _time;
        private float _busyTime;
        private float _hitTime;

        /// <summary>How fast everything goes: 1 is normal, and 0 turns it off.</summary>
        public float Speed { get; set; } = 1;

        /// <summary>The cards of the last layout, in the same order.</summary>
        public IReadOnlyList<MovingCard> Cards => _cards;

        /// <summary>All cards to draw, with the lowest first.</summary>
        public IReadOnlyList<MovingCard> DrawOrder { get; private set; } = Array.Empty<MovingCard>();
        public IReadOnlyList<TableFlash> Flashes => _flashes;

        /// <summary>True while cards are on their way. The game should wait for that, so that nothing is missed.</summary>
        public bool IsBusy => _time < _busyTime;

        /// <summary>True until the damage of the last events is dealt. Until then nobody should see what comes of it.</summary>
        public bool IsBeforeHit => _time < _hitTime;

        /// <summary>Raises the card of your hand that is pointed at, so that all of it can be seen, or none.</summary>
        public void Raise(TableCard card) => _raised = card != null && card.Zone == ZoneType.Hand && card.IsFaceUp && !card.IsPile ? card.CardIds[0] : (int?)null;

        /// <summary>Forgets where the cards were, for a new game.</summary>
        public void Reset()
        {
            _cards = new List<MovingCard>();
            _flashes.Clear();
            DrawOrder = Array.Empty<MovingCard>();
            _layout = null;
            _raised = null;
            _time = _busyTime = _hitTime = 0;
        }

        /// <param name="layout">Where everything lies now.</param>
        /// <param name="events">What happened since the last time.</param>
        /// <param name="isSameView">False when the table is looked at in another way, because then nothing has really moved.</param>
        public void Show(TableLayout layout, IReadOnlyList<TableEvent> events, bool isSameView = true)
        {
            var next = layout.Cards.Select(p => new MovingCard(p.Card, p.Pose, p.VisibleWidth)).ToList();
            var leaving = new List<MovingCard>();
            if (Speed > 0 && _layout != null && isSameView)
            {
                var start = _time + AddFlashes(events);
                _hitTime = Math.Max(_hitTime, start);
                leaving = Connect(next, layout, events, start);
                foreach (var card in next.Concat(leaving)) _busyTime = Math.Max(_busyTime, FindEnd(card));
            }
            else
            {
                _flashes.Clear();
                _busyTime = _hitTime = _time;
            }
            foreach (var card in next.Where(c => c.Card.Zone == ZoneType.Hand && c.Card.IsFaceUp && !c.Card.IsPile))
            {
                card.Raised = _cards.FirstOrDefault(c => c.Raised > 0 && c.Card.Zone == ZoneType.Hand && c.Card.CardIds[0] == card.Card.CardIds[0])?.Raised ?? 0;
            }
            _layout = layout;
            _cards = next;
            DrawOrder = leaving.Where(c => !c.IsFlying).Concat(next.Where(c => !c.IsFlying)).Concat(next.Concat(leaving).Where(c => c.IsFlying)).ToList();
            Place();
        }

        /// <returns>False when nothing moves.</returns>
        public bool Tick(float seconds)
        {
            var isRaising = TickRaised(seconds);
            if (!IsBusy && _flashes.Count == 0)
            {
                if (isRaising) Place();
                return isRaising;
            }
            _time += seconds * Speed;
            Place();
            _flashes.RemoveAll(f => _time > f.Start + f.Time);
            if (!IsBusy && DrawOrder.Any(c => c.IsLeaving)) DrawOrder = DrawOrder.Where(c => !c.IsLeaving).ToList();
            return true;
        }

        private bool TickRaised(float seconds)
        {
            var isChanged = false;
            foreach (var card in _cards)
            {
                var goal = card.Card.IsFaceUp && card.Card.CardIds[0] == _raised ? 1 : 0;
                if (card.Raised == goal) continue;
                var step = Speed <= 0 ? 1 : seconds / RaiseTime;
                card.Raised = goal > card.Raised ? Math.Min(1, card.Raised + step) : Math.Max(0, card.Raised - step);
                isChanged = true;
            }
            return isChanged;
        }

        /// <summary>Its lower edge stays where it is, so that the mouse does not lose it, and all of it stays on the table.</summary>
        private CardPose GetRaised(MovingCard card)
        {
            if (card.Raised <= 0 || _layout == null) return card.Now;
            var now = card.Now;
            var scale = Math.Max(now.Scale, RaisedScale);
            var room = Math.Max(0, _layout.Width / 2 - TableLayout.CardWidth * scale / 2);
            var x = Math.Max(-room, Math.Min(room, now.X));
            return CardPose.Between(now, new CardPose(x, now.Z + TableLayout.CardDepth * (scale - now.Scale) / 2, scale, 0), card.Raised);
        }

        private static float FindEnd(MovingCard card) => Math.Max(card.Hits == null ? 0 : card.HitStart + LungeTime,
            card.IsLeaving || !card.From.IsNear(card.To) ? card.Start + FlightTime : 0);

        private void Place()
        {
            foreach (var card in DrawOrder)
            {
                var part = Speed <= 0 ? 1 : Math.Max(0, Math.Min(1, (_time - card.Start) / FlightTime));
                part = 1 - (1 - part) * (1 - part) * (1 - part);
                var pose = CardPose.Between(card.From, card.To, part);
                if (card.Hits is (float _, float _) target && _time < card.HitStart + LungeTime)
                {
                    // Quickly there, and more slowly back.
                    var time = _time - card.HitStart;
                    var way = time < HitTime ? time / HitTime : 1 - (time - HitTime) / (LungeTime - HitTime);
                    way = way * way * LungeWay;
                    pose = new CardPose(pose.X + (target.X - pose.X) * way, pose.Z + (target.Z - pose.Z) * way, pose.Scale, pose.Turn);
                }
                card.Now = pose;
                card.Shown = GetRaised(card);
            }
            foreach (var flash in _flashes)
            {
                var part = (_time - flash.Start) / flash.Time;
                flash.Part = part >= 0 && part <= 1 ? part : (float?)null;
            }
        }

        /// <summary>Finds out where the cards of the new layout come from, and which cards have gone.</summary>
        /// <returns>The cards that are only shown on their way out.</returns>
        private List<MovingCard> Connect(List<MovingCard> next, TableLayout layout, IReadOnlyList<TableEvent> events, float start)
        {
            var before = new Dictionary<int, MovingCard>();
            foreach (var card in _cards) foreach (var id in card.Card.CardIds) before[id] = card;
            var moves = new Dictionary<int, TableEvent>();
            foreach (var e in events.Where(e => e.Kind == TableEventKind.CardMoved && e.Card != null)) moves[e.Card.CardIds[0]] = e;
            var firstMoves = new Dictionary<int, TableEvent>();
            foreach (var e in events.Reverse().Where(e => e.Kind == TableEventKind.CardMoved && e.Card != null)) firstMoves[e.Card.CardIds[0]] = e;

            foreach (var card in next)
            {
                card.Start = start;
                if (!card.Card.IsFaceUp) continue;
                var id = card.Card.CardIds[0];
                if (before.TryGetValue(id, out var old) && (old.Card.CardIds[0] == id || old.Card.Zone == card.Card.Zone))
                {
                    // Whatever is under way to the same place just goes on.
                    if (old.To.IsNear(card.To) && old.Card.Zone == card.Card.Zone)
                    {
                        if (FindEnd(old) > _time) card.Follow(old);
                        continue;
                    }
                    card.From = old.Now;
                    card.IsFlying = old.Card.Zone != card.Card.Zone;
                }
                else if (firstMoves.TryGetValue(id, out var move))
                {
                    card.From = FindPlace(layout, move.FromZone, move.PlayerId) ?? Shrink(card.To, 0.6f);
                    card.IsFlying = true;
                }
                else if (old == null && card.Card.Zone == ZoneType.Battlefield) card.From = Shrink(card.To, 0.6f);
            }
            foreach (var hit in events.Where(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card != null))
            {
                var attacker = next.FirstOrDefault(c => c.Card.IsFaceUp && c.Card.CardIds[0] == hit.Card.CardIds[0] && c.Card.Zone == ZoneType.Battlefield);
                if (attacker != null) (attacker.Hits, attacker.HitStart) = (FindTarget(hit), _time);
            }

            var shown = new Dictionary<int, MovingCard>();
            foreach (var card in next.Where(c => c.Card.IsFaceUp)) shown[card.Card.CardIds[0]] = card;
            var places = new Dictionary<int, MovingCard>();
            foreach (var card in next) foreach (var id in card.Card.CardIds) places[id] = card;
            var leaving = new List<MovingCard>();
            foreach (var old in _cards.Where(c => c.Card.IsFaceUp && !shown.ContainsKey(c.Card.CardIds[0])))
            {
                var id = old.Card.CardIds[0];
                CardPose? to = places.TryGetValue(id, out var place) ? place.To
                    : moves.TryGetValue(id, out var move) ? FindPlace(layout, move.ToZone, move.PlayerId) : null;
                // Those of a player who is out, for example, just vanish.
                to = to ?? Shrink(old.Now, 0.3f);
                // A pile that gets a new top card stays visible until that one has arrived.
                var isPile = old.Card.Zone == ZoneType.Graveyard || old.Card.Zone == ZoneType.Exile;
                leaving.Add(new MovingCard(old.Card, to.Value, old.VisibleWidth)
                {
                    From = old.Now, Start = start, HitStart = _time, IsLeaving = true, IsFlying = !isPile || !old.Now.IsNear(to.Value),
                    Hits = events.Where(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card != null && e.Card.CardIds[0] == id).Select(FindTarget).FirstOrDefault()
                });
            }
            leaving.AddRange(DrawOrder.Where(c => c.IsLeaving && FindEnd(c) > _time && !shown.ContainsKey(c.Card.CardIds[0])));
            return leaving;
        }

        /// <summary>Damage comes before what follows from it, such as creatures that die.</summary>
        /// <returns>How long the cards wait.</returns>
        private float AddFlashes(IReadOnlyList<TableEvent> events)
        {
            var start = 0f;
            // Several attackers that hit the same player make one large number.
            foreach (var group in events.Where(e => e.Kind == TableEventKind.Damage).GroupBy(e => (e.IsCombat, e.TargetPlayerId, Target: e.TargetCard?.CardIds[0])))
            {
                if (!(FindTarget(group.First()) is (float _, float _) target)) continue;
                var number = group.Key.TargetPlayerId is int player ? FindNumberPlace(player) : target;
                var delay = group.Key.IsCombat ? HitTime : 0;
                if (!group.Key.IsCombat)
                {
                    foreach (var shot in group.Where(e => e.Card != null))
                    {
                        if (!(FindSource(shot) is (float _, float _) source)) continue;
                        _flashes.Add(new TableFlash(null, source.X, source.Z, target.X, target.Z, _time, ShotTime));
                        delay = ShotTime;
                    }
                }
                _flashes.Add(new TableFlash("-" + group.Sum(e => e.Amount), number.X, number.Z, number.X, number.Z, _time + delay, NumberTime));
                start = Math.Max(start, delay + 0.12f);
            }
            return start;
        }

        /// <summary>Next to the label of the player, because on it the number would mix with the life total.</summary>
        private (float X, float Z) FindNumberPlace(int player)
        {
            var isLarge = _layout.Seats[0].PlayerId == player;
            var seat = _layout.Seats.First(s => s.PlayerId == player);
            return isLarge ? (seat.LabelRight + 0.45f, seat.LabelZ) : ((seat.Left + seat.LabelRight) / 2, seat.LabelZ - 0.95f);
        }

        private (float X, float Z)? FindTarget(TableEvent damage) => damage.TargetPlayerId is int player ? FindSeat(_layout, player)
            : damage.TargetCard == null ? null : FindShown(damage.TargetCard.CardIds[0]);

        /// <summary>A card that is not in view, or was never on the table, acts from its player's label.</summary>
        private (float X, float Z)? FindSource(TableEvent damage) => FindShown(damage.Card.CardIds[0]) ?? FindSeat(_layout, damage.PlayerId);

        private (float X, float Z)? FindShown(int id)
        {
            var card = _cards.FirstOrDefault(c => c.Card.CardIds.Contains(id));
            return card == null ? ((float X, float Z)?)null : (card.Now.X, card.Now.Z);
        }

        private static (float X, float Z)? FindSeat(TableLayout layout, int player)
        {
            foreach (var seat in layout.Seats)
            {
                if (seat.PlayerId == player) return ((seat.Left + seat.LabelRight) / 2, seat.LabelZ);
            }
            return null;
        }

        /// <summary>The marked place for the zone, or the player's label if there is none.</summary>
        private static CardPose? FindPlace(TableLayout layout, ZoneType zone, int player)
        {
            if (zone == ZoneType.Stack || zone == ZoneType.PhasedOut || zone == ZoneType.Merged || zone == ZoneType.Outside) return null;
            var kind = zone == ZoneType.Library ? MatArea.Library : zone == ZoneType.Graveyard ? MatArea.Graveyard : zone == ZoneType.Exile ? MatArea.Exile
                : zone == ZoneType.Command ? MatArea.CommandZone : zone == ZoneType.Hand ? MatArea.Hand : MatArea.Creatures;
            foreach (var area in layout.Areas)
            {
                if (area.PlayerId == player && area.Area == kind) return new CardPose((area.Left + area.Right) / 2, (area.Bottom + area.Top) / 2, (area.Top - area.Bottom) / TableLayout.CardDepth, 0);
            }
            return FindSeat(layout, player) is (float _, float _) seat ? new CardPose(seat.X, seat.Z, SmallScale, 0) : (CardPose?)null;
        }

        private static CardPose Shrink(CardPose pose, float part) => new CardPose(pose.X, pose.Z, pose.Scale * part, pose.Turn);
    }
}

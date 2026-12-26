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

        /// <summary>How it is held over the table at this moment. Only what is drawn follows this.</summary>
        public CardLift Lift { get; internal set; }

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

        /// <summary>True when its target hits back. They meet halfway.</summary>
        internal bool IsMet { get; set; }

        /// <summary>For a card that is hit: how far it is pushed, and when.</summary>
        internal (float X, float Z)? Push { get; set; }
        internal float PushStart { get; set; }

        /// <summary>True for a card that comes from where nobody could see its face, or goes there. It turns over on its way.</summary>
        internal bool IsTurning { get; set; }

        internal void Follow(MovingCard old)
        {
            (From, Start, Hits, HitStart, IsMet, IsFlying, IsTurning) = (old.From, old.Start, old.Hits, old.HitStart, old.IsMet, old.IsFlying, old.IsTurning);
        }
    }

    /// <summary>How a card is held over the table while it moves. All of it is 0 for a card that lies there.</summary>
    public readonly struct CardLift
    {
        public CardLift(float x, float z, float height, float leanX, float leanZ, float flip)
        {
            X = x;
            Z = z;
            Height = height;
            LeanX = leanX;
            LeanZ = leanZ;
            Flip = flip;
        }

        /// <summary>How far it is pushed from its place.</summary>
        public float X { get; }
        public float Z { get; }

        /// <summary>Over the table, in the same measure as its width and depth.</summary>
        public float Height { get; }

        /// <summary>How much its right and its upper edge are lower than the other side, in degrees.</summary>
        public float LeanX { get; }
        public float LeanZ { get; }

        /// <summary>From 0 with its face up to 1 with its back up.</summary>
        public float Flip { get; }
        public bool IsFlat => X == 0 && Z == 0 && Height == 0 && LeanX == 0 && LeanZ == 0 && Flip == 0;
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

        /// <summary>For a coin that was won, and not for damage.</summary>
        public bool IsGood { get; internal set; }

        /// <summary>From 0 to 1 while it is shown, and otherwise null.</summary>
        public float? Part { get; internal set; }
    }

    /// <summary>
    /// Moves the cards from where they were to where they are now, and shows damage. It only looks at what the table shows
    /// before and after, together with what happened in between. So it cannot change the game, and also works for a game that
    /// runs elsewhere.
    /// </summary>
    public sealed partial class TableMotion
    {
        /// <summary>How long a card is on its way, in seconds.</summary>
        private const float FlightTime = 0.38f;

        /// <summary>From the start of an attack to the hit, and how long that and the way back take.</summary>
        private const float HitTime = 0.22f;
        private const float LungeTime = 0.5f;

        /// <summary>How much of the way to its target an attacker goes: until they touch, but not less or more than this.</summary>
        private const float ShortestLunge = 0.45f;
        private const float LongestLunge = 0.88f;

        /// <summary>First it draws back, for this part of the time until the hit, and by this part of the way.</summary>
        private const float DrawBackTime = 0.4f;
        private const float DrawBack = 0.05f;
        private const float LungeHeight = 0.9f;

        /// <summary>Several that attack the same player stay next to each other, this much closer than before.</summary>
        private const float Formation = 0.5f;

        /// <summary>A card that flies far goes higher, up to this.</summary>
        private const float FlightHeight = 1.9f;
        private const float FlightLean = 24;

        /// <summary>How far a hit pushes a card, and for how long.</summary>
        private const float PushWay = 0.16f;
        private const float PushTime = 0.32f;
        private const float ShotTime = 0.3f;
        private const float NumberTime = 1.1f;

        /// <summary>How long coins and dice are in the air, and how long they can be read after that.</summary>
        internal const float TossTime = 0.9f;
        internal const float ReadTime = 1.5f;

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

        /// <summary>When what the last events tell of begins, which is after their coins and dice have been seen.</summary>
        private float _moment;
        private float _chanceStart;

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

        /// <summary>The coins and dice that everybody looks at now, or null. What comes of them waits until they are gone.</summary>
        public IReadOnlyList<TableEvent> Chance { get; private set; }

        /// <summary>From 0 to 1 while they are in the air, and 1 when they lie there.</summary>
        public float ChancePart => Math.Max(0, Math.Min(1, (_time - _chanceStart) / TossTime));

        /// <summary>Raises the card of your hand that is pointed at, so that all of it can be seen, or none.</summary>
        public void Raise(TableCard card) => _raised = card != null && card.Zone == ZoneType.Hand && card.IsFaceUp && !card.IsPile ? card.CardIds[0] : (int?)null;

        /// <summary>Forgets where the cards were, for a new game.</summary>
        public void Reset()
        {
            _cards = new List<MovingCard>();
            _flashes.Clear();
            _effects.Clear();
            DrawOrder = Array.Empty<MovingCard>();
            _layout = null;
            _raised = null;
            _time = _busyTime = _hitTime = 0;
            Chance = null;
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
                AddChance(events);
                var start = _moment + AddFlashes(events);
                _hitTime = Math.Max(_hitTime, start);
                leaving = Connect(next, layout, events, start);
                FindEffects(next, layout, events, start - _time);
                foreach (var card in next.Concat(leaving)) _busyTime = Math.Max(_busyTime, FindEnd(card));
            }
            else
            {
                _flashes.Clear();
                _busyTime = _hitTime = _time;
                Chance = null;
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
            if (_time >= _chanceStart + TossTime + ReadTime) Chance = null;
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
            card.IsLeaving || card.IsFlying || !card.From.IsNear(card.To) ? card.Start + FlightTime : 0);

        private void Place()
        {
            foreach (var card in DrawOrder)
            {
                // When nothing is on its way any more, everything lies in its place, however the times were rounded.
                var part = Speed <= 0 || !IsBusy ? 1 : Math.Max(0, Math.Min(1, (_time - card.Start) / FlightTime));
                part = 1 - (1 - part) * (1 - part) * (1 - part);
                var pose = CardPose.Between(card.From, card.To, part);
                var lift = part > 0 && part < 1 ? FindFlight(card, part) : new CardLift(0, 0, 0, 0, 0, part <= 0 && card.IsTurning && !card.IsLeaving ? 1 : 0);
                if (card.Hits is (float _, float _) target && IsBusy && _time < card.HitStart + LungeTime)
                {
                    var (way, height, lean) = FindLunge(_time - card.HitStart);
                    var (x, z) = (target.X - pose.X, target.Z - pose.Z);
                    var length = Math.Max(0.001f, (float)Math.Sqrt(x * x + z * z));
                    way *= card.IsMet ? ShortestLunge : Math.Max(ShortestLunge, Math.Min(LongestLunge, 1 - TableLayout.CardDepth * pose.Scale / 2 / length));
                    pose = new CardPose(pose.X + x * way, pose.Z + z * way, pose.Scale, pose.Turn);
                    lift = new CardLift(0, 0, height, lean * x / length, lean * z / length, lift.Flip);
                }
                if (card.Push is (float _, float _) push && _time >= card.PushStart && _time < card.PushStart + PushTime)
                {
                    var time = (_time - card.PushStart) / PushTime;
                    var way = (float)Math.Sin(Math.PI * Math.Sqrt(time));
                    lift = new CardLift(lift.X + push.X * way, lift.Z + push.Z * way, lift.Height, lift.LeanX - push.X * way * 90, lift.LeanZ - push.Z * way * 90, lift.Flip);
                }
                card.Now = pose;
                card.Lift = lift;
                card.Shown = GetRaised(card);
            }
            foreach (var flash in _flashes)
            {
                var part = (_time - flash.Start) / flash.Time;
                flash.Part = part >= 0 && part <= 1 ? part : (float?)null;
            }
        }

        /// <summary>A card that changes its place on the table only slides. Any other is taken up and put down again.</summary>
        private static CardLift FindFlight(MovingCard card, float part)
        {
            if (!card.IsFlying) return default;
            var (x, z) = (card.To.X - card.From.X, card.To.Z - card.From.Z);
            var length = (float)Math.Sqrt(x * x + z * z);
            var arc = (float)Math.Sin(Math.PI * part);
            var lean = length < 0.01f ? 0 : FlightLean * arc * Math.Min(1, length / 2) / length;
            // It has turned over by the time that it comes down.
            var turned = Math.Min(1, part * 1.25f);
            turned = turned * turned * (3 - 2 * turned);
            return new CardLift(0, 0, arc * Math.Min(FlightHeight, 0.35f + length * 0.3f), lean * x, lean * z, !card.IsTurning ? 0 : card.IsLeaving ? turned : 1 - turned);
        }

        /// <returns>The part of the way, the height, and how far the front is down.</returns>
        private static (float Way, float Height, float Lean) FindLunge(float time)
        {
            if (time < 0) return default;
            if (time < HitTime)
            {
                var part = time / HitTime;
                if (part < DrawBackTime)
                {
                    var back = (float)Math.Sin(part / DrawBackTime * Math.PI / 2);
                    return (-DrawBack * back, LungeHeight * back, -20 * back);
                }
                part = (part - DrawBackTime) / (1 - DrawBackTime);
                return (-DrawBack + (1 + DrawBack) * part * part, LungeHeight * (1 - 0.75f * part * part), -20 + 45 * part);
            }
            var home = Math.Min(1, (time - HitTime) / (LungeTime - HitTime));
            var left = 1 - home * home * (3 - 2 * home);
            return (left, LungeHeight * 0.25f * left + 0.35f * (float)Math.Sin(Math.PI * home), 25 * left * (1 - home));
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

            var pushes = FindPushes(events);
            foreach (var card in next)
            {
                card.Start = start;
                if (card.Card.IsFaceUp) Push(card, card.Card.CardIds[0]);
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
                    card.IsTurning = card.IsFlying && old.Card.IsFaceUp && old.Card.Zone == ZoneType.Library;
                }
                else if (firstMoves.TryGetValue(id, out var move))
                {
                    card.From = FindPlace(layout, move.FromZone, move.PlayerId) ?? Shrink(card.To, 0.6f);
                    card.IsFlying = true;
                    card.IsTurning = move.FromZone == ZoneType.Library || move.FromZone == ZoneType.Hand;
                }
                else if (old == null && card.Card.Zone == ZoneType.Battlefield) card.From = Shrink(card.To, 0.6f);
            }
            foreach (var hit in events.Where(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card != null))
            {
                var attacker = next.FirstOrDefault(c => c.Card.IsFaceUp && c.Card.CardIds[0] == hit.Card.CardIds[0] && c.Card.Zone == ZoneType.Battlefield);
                if (attacker != null) (attacker.Hits, attacker.HitStart, attacker.IsMet) = (FindAim(hit, events), _moment, IsMutual(hit, events));
            }
            // What is attached to a card lies right before it in the layout, and goes along.
            for (var i = next.Count - 2; i >= 0; i--)
            {
                var (card, host) = (next[i], next[i + 1]);
                if (!card.Card.IsTucked || !(host.Hits is (float _, float _) aim) || host.HitStart != _moment) continue;
                (card.Hits, card.HitStart, card.IsMet) = ((aim.X + card.To.X - host.To.X, aim.Z + card.To.Z - host.To.Z), _moment, host.IsMet);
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
                var gone = new MovingCard(old.Card, to.Value, old.VisibleWidth)
                {
                    From = old.Now, Start = start, HitStart = _moment, IsLeaving = true, IsFlying = !isPile || !old.Now.IsNear(to.Value),
                    Hits = events.Where(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card != null && e.Card.CardIds[0] == id).Select(e => FindAim(e, events)).FirstOrDefault(),
                    IsMet = events.Any(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card?.CardIds[0] == id && IsMutual(e, events)),
                    IsTurning = moves.TryGetValue(id, out var last) && (last.ToZone == ZoneType.Library || last.ToZone == ZoneType.Hand)
                };
                Push(gone, id);
                leaving.Add(gone);
            }
            leaving.AddRange(DrawOrder.Where(c => c.IsLeaving && FindEnd(c) > _time && !shown.ContainsKey(c.Card.CardIds[0])));
            return leaving;

            void Push(MovingCard card, int id)
            {
                if (pushes.TryGetValue(id, out var push)) (card.Push, card.PushStart) = push;
                else if (before.TryGetValue(id, out var old) && old.Push != null && old.Card.CardIds[0] == id && _time < old.PushStart + PushTime) (card.Push, card.PushStart) = (old.Push, old.PushStart);
            }
        }

        /// <summary>Where an attacker goes.</summary>
        private (float X, float Z)? FindAim(TableEvent hit, IReadOnlyList<TableEvent> events)
        {
            if (!(FindTarget(hit) is (float _, float _) target) || hit.TargetPlayerId == null || !(FindSource(hit) is (float _, float _) source)) return FindTarget(hit);
            var middle = events.Where(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card != null && e.TargetPlayerId == hit.TargetPlayerId).Average(e => FindSource(e)?.X ?? source.X);
            return (target.X + (source.X - middle) * Formation, target.Z);
        }

        /// <summary>True when two creatures hit each other in the same fight.</summary>
        private static bool IsMutual(TableEvent hit, IReadOnlyList<TableEvent> events) => hit.IsCombat && hit.Card != null && hit.TargetCard != null &&
            events.Any(e => e.Kind == TableEventKind.Damage && e.IsCombat && e.Card?.CardIds[0] == hit.TargetCard.CardIds[0] && e.TargetCard?.CardIds[0] == hit.Card.CardIds[0]);

        /// <summary>Cards that are hit give way, away from what has hit them.</summary>
        private Dictionary<int, ((float X, float Z), float Start)> FindPushes(IReadOnlyList<TableEvent> events)
        {
            var pushes = new Dictionary<int, ((float X, float Z), float Start)>();
            foreach (var hit in events.Where(e => e.Kind == TableEventKind.Damage && e.Card != null && e.TargetCard != null && e.Amount > 0))
            {
                if (!(FindSource(hit) is (float _, float _) source) || !(FindTarget(hit) is (float _, float _) target)) continue;
                var (x, z) = (target.X - source.X, target.Z - source.Z);
                var length = (float)Math.Sqrt(x * x + z * z);
                if (length < 0.01f) continue;
                var way = PushWay * Math.Min(1.6f, 0.6f + hit.Amount * 0.12f) / length;
                pushes[hit.TargetCard.CardIds[0]] = ((x * way, z * way), _moment + (hit.IsCombat ? HitTime : ShotTime));
            }
            return pushes;
        }

        /// <summary>Coins and dice come before everything else, because the rest follows from them. What they are for says how it went, too.</summary>
        private void AddChance(IReadOnlyList<TableEvent> events)
        {
            _moment = _time;
            var chance = events.Where(e => e.Kind == TableEventKind.Chance).ToList();
            if (chance.Count == 0) return;
            (Chance, _chanceStart) = (chance, _time);
            _moment = _time + TossTime + ReadTime;
            _busyTime = Math.Max(_busyTime, _moment);
            // The numbers lie under the coins, so they come after them.
            foreach (var group in chance.Where(e => e.TargetCard != null).GroupBy(e => e.TargetCard.CardIds[0]))
            {
                if (!(FindShown(group.Key) is (float _, float _) place)) continue;
                var last = group.Last().Chance;
                _flashes.Add(new TableFlash(last.Short, place.X, place.Z, place.X, place.Z, _moment, NumberTime) { IsGood = last.HasWon != false });
            }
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
                        _flashes.Add(new TableFlash(null, source.X, source.Z, target.X, target.Z, _moment, ShotTime));
                        delay = ShotTime;
                    }
                }
                _flashes.Add(new TableFlash("-" + group.Sum(e => e.Amount), number.X, number.Z, number.X, number.Z, _moment + delay, NumberTime));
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

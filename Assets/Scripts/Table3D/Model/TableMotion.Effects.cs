using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    // The light and sparks that belong to what happens. They begin when the cards are where they should be, and nothing waits for them.
    public sealed partial class TableMotion
    {
        /// <summary>More at once would only be a mess. The strongest stay.</summary>
        internal const int MostEffects = 16;

        /// <summary>From here on, permanents that leave together make one large wave.</summary>
        private const int WavePermanents = 4;

        /// <summary>The part of a flight after which a card seems to have arrived.</summary>
        private const float Arrival = 0.8f;

        private readonly List<TableEffect> _effects = new List<TableEffect>();

        /// <summary>What is new to see since the last time.</summary>
        public IReadOnlyList<TableEffect> TakeEffects()
        {
            if (_effects.Count == 0) return Array.Empty<TableEffect>();
            var effects = _effects.ToList();
            _effects.Clear();
            return effects;
        }

        /// <param name="next">The cards of the new layout. Those of the last one are still in <see cref="Cards"/>.</param>
        /// <param name="start">How long the cards wait for the damage before them.</param>
        private void FindEffects(IReadOnlyList<MovingCard> next, TableLayout layout, IReadOnlyList<TableEvent> events, float start)
        {
            var found = new List<TableEffect>();
            var arrival = start + FlightTime * Arrival;

            TableEffect Add(TableEffectKind kind, TableEvent item, CardPose place, float delay, float strength)
            {
                var effect = new TableEffect(kind, place.X, place.Z, delay, Math.Max(0, Math.Min(1, strength)), FindColor(item.Card)) { Scale = place.Scale, Turn = place.Turn };
                found.Add(effect);
                return effect;
            }

            foreach (var item in events)
            {
                var id = item.Card?.CardIds.Count > 0 ? item.Card.CardIds[0] : (int?)null;
                switch (item.Kind)
                {
                    case TableEventKind.SpellCast when FindPose(next, id, ZoneType.Stack) is CardPose spell:
                        Add(TableEffectKind.Cast, item, spell, arrival, 0.25f + FindWeight(item.Card));
                        break;
                    case TableEventKind.TokenMade when FindPose(next, id, ZoneType.Battlefield) is CardPose token:
                        Add(TableEffectKind.Token, item, token, start, 0.2f);
                        break;
                    case TableEventKind.CardMoved when item.ToZone == ZoneType.Battlefield && item.FromZone != ZoneType.PhasedOut && item.Card != null && !IsLand(item.Card):
                        if (FindPose(next, id, ZoneType.Battlefield) is CardPose place) Add(TableEffectKind.Land, item, place, arrival, 0.2f + FindWeight(item.Card));
                        break;
                    case TableEventKind.CardMoved when item.FromZone == ZoneType.Battlefield && item.ToZone != ZoneType.Battlefield && item.ToZone != ZoneType.PhasedOut:
                        if (!(FindPose(_cards, id, ZoneType.Battlefield) is CardPose old)) break;
                        var left = item.ToZone == ZoneType.Graveyard ? TableEffectKind.Destroy : item.ToZone == ZoneType.Exile ? TableEffectKind.Exile : TableEffectKind.Return;
                        Add(left, item, old, start, (IsCreature(item.Card) ? 0.4f : 0.15f) + FindWeight(item.Card) / 2);
                        break;
                    case TableEventKind.Stopped when item.Text == TableEvent.Countered && FindPose(_cards, id, ZoneType.Stack) is CardPose stopped:
                        Add(TableEffectKind.Counter, item, stopped, start, 0.6f);
                        break;
                    case TableEventKind.AbilityUsed:
                    case TableEventKind.AbilityTriggered:
                        // Quiet, because there are so many of them.
                        if (item.Card != null && !IsLand(item.Card) && FindPose(next, id, ZoneType.Battlefield) is CardPose user) Add(TableEffectKind.Ability, item, user, start, 0.1f);
                        break;
                    case TableEventKind.CountersChanged when FindPose(next, id, ZoneType.Battlefield) is CardPose bearer:
                        var isBetter = item.Amount > 0 && item.Text != CounterType.MinusOneMinusOne && item.Text != CounterType.Stun;
                        Add(isBetter ? TableEffectKind.Grow : TableEffectKind.Shrink, item, bearer, start, 0.1f + Math.Abs(item.Amount) * 0.05f);
                        break;
                    case TableEventKind.LifeChanged when item.Amount != 0 && !item.IsRoutine && FindSeat(layout, item.PlayerId) is (float _, float _) seat:
                        Add(item.Amount > 0 ? TableEffectKind.Heal : TableEffectKind.Drain, item, new CardPose(seat.X, seat.Z, 0, 0), start, 0.15f + Math.Abs(item.Amount) * 0.05f);
                        break;
                    case TableEventKind.PlayerOut when FindSeat(_layout, item.PlayerId) is (float _, float _) loser:
                        Add(TableEffectKind.PlayerOut, item, new CardPose(loser.X, loser.Z, 0, 0), start, 1);
                        break;
                    case TableEventKind.Damage when item.Amount > 0 && FindTarget(item) is (float _, float _) target:
                        AddHit(item, new CardPose(target.X, target.Z, item.TargetPlayerId != null ? 0 : FindPose(_cards, item.TargetCard?.CardIds[0], null)?.Scale ?? 1, 0));
                        break;
                }
            }

            void AddHit(TableEvent hit, CardPose target)
            {
                var source = FindSource(hit) ?? (target.X, target.Z);
                var strength = 0.15f + hit.Amount * 0.07f;
                var wait = _moment - _time;
                if (!hit.IsCombat && hit.Card != null)
                {
                    var bolt = Add(TableEffectKind.Bolt, hit, target, wait, strength);
                    (bolt.FromX, bolt.FromZ, bolt.Time) = (source.X, source.Z, ShotTime);
                }
                // Two that hit each other meet in the middle, and that is one clash.
                if (IsMutual(hit, events)) target = new CardPose((source.X + target.X) / 2, (source.Z + target.Z) / 2, target.Scale, 0);
                var strike = Add(TableEffectKind.Strike, hit, target, wait + (hit.IsCombat ? HitTime : hit.Card != null ? ShotTime : 0), strength);
                (strike.FromX, strike.FromZ) = (source.X, source.Z);
            }

            var gone = found.Where(e => e.Kind == TableEffectKind.Destroy || e.Kind == TableEffectKind.Exile || e.Kind == TableEffectKind.Return).ToList();
            if (gone.Count >= WavePermanents && !events.Any(e => e.Kind == TableEventKind.PlayerOut || (e.Kind == TableEventKind.Damage && e.IsCombat)))
            {
                _effects.Add(new TableEffect(TableEffectKind.Wave, gone.Average(e => e.X), gone.Average(e => e.Z), start, Math.Min(1, 0.5f + gone.Count * 0.05f), gone[0].Color));
            }
            // Many hits on the same place, or tokens in one pile, are one that is stronger.
            var together = found.GroupBy(e => (e.Kind, X: (int)Math.Round(e.X * 20), Z: (int)Math.Round(e.Z * 20), IsFrom: e.Kind == TableEffectKind.Bolt ? (e.FromX, e.FromZ) : default)).Select(same =>
            {
                var first = same.OrderByDescending(e => e.Strength).First();
                first.Strength = Math.Min(1, first.Strength + 0.07f * (same.Count() - 1));
                return first;
            });
            _effects.AddRange(together.OrderByDescending(e => e.Strength).Take(MostEffects));
            // Nobody takes them while the effects are turned off.
            if (_effects.Count > 4 * MostEffects) _effects.RemoveRange(0, _effects.Count - 4 * MostEffects);
        }

        private static CardPose? FindPose(IReadOnlyList<MovingCard> cards, int? id, ZoneType? zone) =>
            id == null ? null : cards.FirstOrDefault(c => (zone == null || c.Card.Zone == zone) && c.Card.CardIds.Contains(id.Value))?.To;

        private static bool IsLand(TableCard card) => card.TypeLine.Contains("Land");

        private static bool IsCreature(TableCard card) => card != null && card.TypeLine.Contains("Creature");

        /// <summary>Expensive cards and commanders are larger moments. A card that you may not know has no weight that could tell which one it is.</summary>
        private static float FindWeight(TableCard card) => card == null ? 0 : Math.Min(0.6f, (float)(card.Definition?.Cmc ?? 0) * 0.075f) + (card.IsCommander ? 0.2f : 0);

        private static TableEffectColor FindColor(TableCard card)
        {
            if (card == null || card.Colors.Count == 0) return TableEffectColor.None;
            if (card.Colors.Count > 1) return TableEffectColor.Many;
            switch (card.Colors.First())
            {
                case ManaType.W: return TableEffectColor.White;
                case ManaType.U: return TableEffectColor.Blue;
                case ManaType.B: return TableEffectColor.Black;
                case ManaType.R: return TableEffectColor.Red;
                case ManaType.G: return TableEffectColor.Green;
                default: return TableEffectColor.None;
            }
        }
    }
}

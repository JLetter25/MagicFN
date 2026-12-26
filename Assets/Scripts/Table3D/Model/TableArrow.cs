using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    public enum TableArrowKind { Attack, Block, Target }

    /// <summary>Shows on the table who attacks, blocks or aims at whom.</summary>
    public sealed class TableArrow
    {
        public TableArrow(TableArrowKind kind, int fromCardId, int? toCardId, int? toPlayerId, bool isPlanned = false)
        {
            Kind = kind;
            FromCardId = fromCardId;
            ToCardId = toCardId;
            ToPlayerId = toPlayerId;
            IsPlanned = isPlanned;
        }

        public TableArrowKind Kind { get; }
        public int FromCardId { get; }

        /// <summary>Null when it points at a player, or, with that being null as well, at nothing yet.</summary>
        public int? ToCardId { get; }
        public int? ToPlayerId { get; }

        /// <summary>True for your own attacks and blocks until you confirm them.</summary>
        public bool IsPlanned { get; }

        /// <summary>The current fight, and what the next thing on the stack aims at.</summary>
        internal static IEnumerable<TableArrow> Find(GameState state)
        {
            if (state.IsGameOver) yield break;
            foreach (var attack in state.Combat?.Attackers ?? Enumerable.Empty<AttackingCreature>())
            {
                if (!attack.HasLostTarget && (attack.Target.CardId != null || !state.GetPlayer(attack.DefendingPlayerId).HasLost)) yield return new TableArrow(TableArrowKind.Attack, attack.CardId, attack.Target.CardId, attack.Target.PlayerId);
                foreach (var blocker in attack.BlockerIds) yield return new TableArrow(TableArrowKind.Block, blocker, attack.CardId, null);
            }
            var top = state.Stack.LastOrDefault();
            // From a hidden zone the arrow would begin nowhere.
            if (top == null || !state.TryGetCard(top.SourceCardId, out var source) || source.Zone == ZoneType.Hand || source.Zone == ZoneType.Library) yield break;
            foreach (var target in top.Targets.Where(t => t.PlayerId != null || t.CardId != null).Distinct())
            {
                yield return new TableArrow(TableArrowKind.Target, top.SourceCardId, target.CardId, target.PlayerId);
            }
        }

        internal static IEnumerable<TableArrow> Find(CombatPicks picks)
        {
            var kind = picks.IsAttack ? TableArrowKind.Attack : TableArrowKind.Block;
            return picks.Pairs.Select(p => new TableArrow(kind, p.CreatureId, p.Target.CardId, p.Target.PlayerId, isPlanned: true))
                .Concat(picks.Undecided.Select(id => new TableArrow(kind, id, null, null, isPlanned: true)));
        }
    }
}

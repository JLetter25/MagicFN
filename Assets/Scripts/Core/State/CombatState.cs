using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.State
{
    /// <summary>One creature and the player or planeswalker it attacks.</summary>
    public readonly struct AttackDeclaration
    {
        public AttackDeclaration(int attackerId, GameTarget target)
        {
            AttackerId = attackerId;
            Target = target;
        }

        public int AttackerId { get; }
        public GameTarget Target { get; }
    }

    /// <summary>One creature and the attacker it blocks.</summary>
    public readonly struct BlockDeclaration
    {
        public BlockDeclaration(int blockerId, int attackerId)
        {
            BlockerId = blockerId;
            AttackerId = attackerId;
        }

        public int BlockerId { get; }
        public int AttackerId { get; }
    }

    /// <summary>A part of a creature's combat damage and who or what gets it.</summary>
    public readonly struct DamageAssignment
    {
        public DamageAssignment(GameTarget target, int amount)
        {
            Target = target;
            Amount = amount;
        }

        public GameTarget Target { get; }
        public int Amount { get; }
    }

    public sealed class AttackingCreature
    {
        private readonly List<int> _blockerIds = new List<int>();
        private readonly HashSet<int> _everBlockedBy = new HashSet<int>();

        internal AttackingCreature(int cardId, GameTarget target, int defendingPlayerId, bool isAtPlaneswalker)
        {
            CardId = cardId;
            Target = target;
            DefendingPlayerId = defendingPlayerId;
            IsAtPlaneswalker = isAtPlaneswalker;
        }

        public int CardId { get; }
        public GameTarget Target { get; internal set; }

        /// <summary>The attacked player, the controller of the attacked planeswalker, or the protector of the attacked battle.</summary>
        public int DefendingPlayerId { get; internal set; }

        /// <summary>Whether it attacks a planeswalker. Stays true when that is removed from combat.</summary>
        internal bool IsAtPlaneswalker { get; set; }

        /// <summary>
        /// True once the attacked planeswalker or battle has left the battlefield, changed controllers or stopped being
        /// one. The attacker goes on attacking, but it does not deal damage to anything any more, even if the card comes back.
        /// </summary>
        public bool HasLostTarget { get; internal set; }

        /// <summary>Stays true when all blockers leave combat, because the attacker remains blocked.</summary>
        public bool IsBlocked { get; private set; }
        public IReadOnlyList<int> BlockerIds => _blockerIds;

        /// <summary>The number of the band it attacks in, or null (702.22c). It keeps that for the rest of the combat, whatever happens to banding (702.22e).</summary>
        internal int? Band { get; set; }

        /// <summary>How the damage of the current step was divided, or null.</summary>
        internal IReadOnlyList<DamageAssignment> Assignment { get; set; }

        /// <summary>See <see cref="CombatState.AddBlock"/>, which also notes that the creature is blocking.</summary>
        internal void AddBlocker(int cardId)
        {
            IsBlocked = true;
            _blockerIds.Add(cardId);
            _everBlockedBy.Add(cardId);
        }

        internal void RemoveBlocker(int cardId) => _blockerIds.Remove(cardId);

        /// <summary>Whether an effect has said that it becomes blocked, without a creature that blocks it (509.1h).</summary>
        internal bool WasBlockedByEffect { get; private set; }

        internal void BlockByEffect() => IsBlocked = WasBlockedByEffect = true;
        internal void Unblock() => IsBlocked = false;

        /// <summary>Whether another creature than this one has blocked it in this combat, also when that is gone by now.</summary>
        internal bool WasBlockedByAnother(int cardId) => _everBlockedBy.Any(id => id != cardId);
    }

    /// <summary>Who attacks and blocks whom in the current combat phase.</summary>
    public sealed class CombatState
    {
        private readonly List<AttackingCreature> _attackers;
        private readonly HashSet<int> _blocking = new HashSet<int>();

        internal CombatState(IEnumerable<AttackingCreature> attackers, IEnumerable<int> defendersInTurnOrder)
        {
            _attackers = attackers.ToList();
            DefendersToDeclare = defendersInTurnOrder.ToList();
        }

        public IReadOnlyList<AttackingCreature> Attackers => _attackers;

        /// <summary>The total power of the creatures that were declared as attackers, at that moment.</summary>
        internal int DeclaredPower { get; set; }

        /// <summary>Attacked players who have not declared blockers yet, in turn order.</summary>
        internal List<int> DefendersToDeclare { get; }

        /// <summary>For "target creature blocks it this combat if able": who has to block whom, if that is possible.</summary>
        internal List<BlockDeclaration> RequiredBlocks { get; } = new List<BlockDeclaration>();

        /// <summary>For "you choose which creatures block this combat and how those creatures block": who does it for all players.</summary>
        internal int? BlocksChosenBy { get; set; }

        /// <summary>The attackers that a creature blocks. Usually there is no more than one.</summary>
        public IEnumerable<AttackingCreature> FindBlockedBy(int cardId) => _attackers.Where(a => a.BlockerIds.Contains(cardId));

        /// <summary>Whether it is a blocking creature. It stays one until it leaves combat, also when nothing of what it blocked is there any more (509.1g).</summary>
        public bool IsBlocking(int cardId) => _blocking.Contains(cardId);

        /// <summary>All creatures that attack or block.</summary>
        internal IEnumerable<int> Fighters => _attackers.Select(a => a.CardId).Concat(_blocking);

        internal void AddBlock(AttackingCreature attack, int blockerId)
        {
            attack.AddBlocker(blockerId);
            _blocking.Add(blockerId);
        }

        /// <summary>The other attackers of its band. When one of them becomes blocked, all of them do (702.22h). Whoever has left combat is in no band any more (702.22f).</summary>
        public IReadOnlyList<AttackingCreature> FindBand(AttackingCreature attack) =>
            attack.Band == null ? (IReadOnlyList<AttackingCreature>)System.Array.Empty<AttackingCreature>() : _attackers.Where(a => a != attack && a.Band == attack.Band).ToList();

        /// <summary>How the damage of blockers that block several attackers was divided in the current step.</summary>
        internal Dictionary<int, IReadOnlyList<DamageAssignment>> BlockerAssignments { get; } = new Dictionary<int, IReadOnlyList<DamageAssignment>>();

        /// <summary>Creatures that had first strike or double strike when the first damage step began.</summary>
        internal HashSet<int> FirstStrikers { get; } = new HashSet<int>();

        /// <summary>Attackers that something told to attack when they were declared, such as goad.</summary>
        internal HashSet<int> HadToAttack { get; } = new HashSet<int>();

        /// <param name="attacker">A creature that is attacking without having been declared.</param>
        /// <param name="canStillBlock">Whether blockers have yet to be declared.</param>
        internal void AddAttacker(AttackingCreature attacker, bool canStillBlock)
        {
            _attackers.Add(attacker);
            if (canStillBlock && !DefendersToDeclare.Contains(attacker.DefendingPlayerId)) DefendersToDeclare.Add(attacker.DefendingPlayerId);
        }

        /// <summary>Another player, planeswalker or battle is attacked instead.</summary>
        internal void Redirect(AttackingCreature attacker, GameTarget target, int defenderId, bool isAtPlaneswalker, bool canStillBlock)
        {
            (attacker.Target, attacker.DefendingPlayerId, attacker.IsAtPlaneswalker, attacker.HasLostTarget) = (target, defenderId, isAtPlaneswalker, false);
            if (!canStillBlock) return;
            DefendersToDeclare.RemoveAll(id => _attackers.All(a => a.DefendingPlayerId != id));
            if (!DefendersToDeclare.Contains(defenderId)) DefendersToDeclare.Add(defenderId);
        }

        /// <summary>Takes a permanent out of combat, whether it attacks, blocks or is attacked.</summary>
        internal void Remove(int cardId)
        {
            foreach (var attacker in _attackers.Where(a => a.Target.CardId == cardId)) attacker.HasLostTarget = true;
            _attackers.RemoveAll(a => a.CardId == cardId);
            _blocking.Remove(cardId);
            foreach (var attacker in _attackers) attacker.RemoveBlocker(cardId);
        }
    }
}

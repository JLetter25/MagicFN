using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>
    /// Who attacks or blocks whom, while you are still choosing. It works both ways around: select creatures and then whom
    /// they go to, or first whom, and then every creature you select goes there.
    /// </summary>
    /// <remarks>It knows nothing about the game but what each creature could do, so it also works far away from the game.</remarks>
    public sealed class CombatPicks
    {
        private readonly ILookup<int, GameTarget> _possible;
        private readonly IReadOnlyDictionary<int, int> _most;
        private readonly List<(int CreatureId, GameTarget Target)> _start;
        private readonly Dictionary<int, List<GameTarget>> _targets = new Dictionary<int, List<GameTarget>>();
        private readonly List<int> _undecided = new List<int>();
        private GameTarget? _last;

        /// <param name="isAttack">False for blocks.</param>
        /// <param name="possible">Every pair of a creature and something it can attack or block.</param>
        /// <param name="start">What is picked from the start, for creatures that have to attack.</param>
        /// <param name="most">For creatures that can block more than one attacker: how many.</param>
        public CombatPicks(bool isAttack, IEnumerable<(int CreatureId, GameTarget Target)> possible, IEnumerable<(int CreatureId, GameTarget Target)> start = null,
            IReadOnlyDictionary<int, int> most = null)
        {
            IsAttack = isAttack;
            _possible = possible.ToLookup(p => p.CreatureId, p => p.Target);
            _start = (start ?? Enumerable.Empty<(int CreatureId, GameTarget Target)>()).ToList();
            _most = most ?? new Dictionary<int, int>();
            PutStart();
            Options = _possible.SelectMany(p => p).Distinct().ToList();
        }

        public bool IsAttack { get; }

        /// <summary>Everything that can be attacked or blocked by at least one creature.</summary>
        public IReadOnlyList<GameTarget> Options { get; }

        /// <summary>The creatures that can attack or block something.</summary>
        internal IEnumerable<int> Creatures => _possible.Select(p => p.Key);

        internal IEnumerable<GameTarget> GetPossibleTargets(int creatureId) => _possible[creatureId];

        /// <summary>What was picked from the start.</summary>
        internal IReadOnlyList<(int CreatureId, GameTarget Target)> Start => _start;

        /// <summary>How many attackers a creature can block. It attacks only one player.</summary>
        internal int GetMost(int creatureId) => _most.TryGetValue(creatureId, out var most) ? most : 1;

        /// <summary>The attacks or blocks so far, by creature. Only a blocker can have more than one.</summary>
        public ILookup<int, GameTarget> Targets => Pairs.ToLookup(p => p.CreatureId, p => p.Target);

        /// <summary>The same as pairs of a creature and what it attacks or blocks.</summary>
        public IEnumerable<(int CreatureId, GameTarget Target)> Pairs => _targets.SelectMany(p => p.Value, (p, target) => (p.Key, target));

        /// <summary>True for a creature that blocks something and can block another attacker as well.</summary>
        public bool CanTakeMore(int creatureId) => _targets.TryGetValue(creatureId, out var taken) && taken.Count < GetMost(creatureId) && _possible[creatureId].Except(taken).Any();

        /// <summary>The creatures that are selected, but do not know yet whom to attack or block.</summary>
        public IReadOnlyList<int> Undecided => _undecided;

        /// <summary>Where the creatures go that are selected from now on, or null when each waits for you to say it.</summary>
        public GameTarget? Aim { get; private set; }

        public bool CanPick(int creatureId) => _possible.Contains(creatureId);
        public bool CanChoose(GameTarget target) => Options.Contains(target);

        /// <summary>True when some creature is not doing anything yet.</summary>
        public bool HasIdleCreatures => _possible.Any(p => !_targets.ContainsKey(p.Key) && !_undecided.Contains(p.Key));

        /// <summary>True when there is something to take back.</summary>
        public bool IsChanged => _undecided.Count > 0 || !Pairs.ToHashSet().SetEquals(_start);

        /// <summary>
        /// Sends the creature to where it should go, asks where that is, or calls it back if it is there already. One that can block
        /// several attackers gets another one, until it has no more left.
        /// </summary>
        public void Pick(int creatureId)
        {
            if (!CanPick(creatureId)) return;
            var wanted = FindTarget(creatureId, Aim);
            if (_undecided.Remove(creatureId))
            {
                _targets.Remove(creatureId);
                return;
            }
            if (_targets.TryGetValue(creatureId, out var taken))
            {
                var isThere = wanted != null && taken.Contains(wanted.Value);
                if (isThere && taken.Count > 1)
                {
                    taken.Remove(wanted.Value);
                    return;
                }
                if (isThere || !CanTakeMore(creatureId))
                {
                    var hadSeveral = taken.Count > 1;
                    _targets.Remove(creatureId);
                    // Another choice may be what you want. If not, a second click calls it back.
                    if (isThere || (wanted == null && (Aim != null || hadSeveral))) return;
                }
            }
            Send(creatureId, wanted);
        }

        /// <summary>
        /// Sends the waiting creatures there. When none are waiting, it is where the next ones go, until it is chosen again.
        /// </summary>
        /// <returns>False when a waiting creature cannot go there, and still waits.</returns>
        public bool Choose(GameTarget target)
        {
            if (!CanChoose(target)) return false;
            if (_undecided.Count == 0)
            {
                Aim = Aim == target ? (GameTarget?)null : target;
                return true;
            }
            foreach (var creature in _undecided.Where(c => _possible[c].Contains(target)).ToList())
            {
                _undecided.Remove(creature);
                Send(creature, target);
            }
            return _undecided.Count == 0;
        }

        /// <summary>Selects all that are left. They follow the others, or wait until you say where they go.</summary>
        public void PickAll()
        {
            foreach (var creature in _possible.Select(p => p.Key).Where(c => !_targets.ContainsKey(c) && !_undecided.Contains(c)).ToList())
            {
                Send(creature, FindTarget(creature, Aim ?? _last));
            }
        }

        public void StartOver()
        {
            _undecided.Clear();
            PutStart();
            Aim = _last = null;
        }

        private void PutStart()
        {
            _targets.Clear();
            foreach (var pick in _start) Add(pick.CreatureId, pick.Target);
        }

        private void Add(int creature, GameTarget target)
        {
            if (!_targets.TryGetValue(creature, out var taken)) _targets[creature] = taken = new List<GameTarget>();
            if (!taken.Contains(target)) taken.Add(target);
        }

        private void Send(int creature, GameTarget? target)
        {
            if (target == null)
            {
                _undecided.Add(creature);
                return;
            }
            Add(creature, target.Value);
            _last = target;
        }

        /// <summary>With only one thing to attack or block there is nothing to ask.</summary>
        private GameTarget? FindTarget(int creature, GameTarget? wish)
        {
            var targets = _possible[creature].ToList();
            if (wish != null && targets.Contains(wish.Value)) return wish;
            if (CanTakeMore(creature)) targets = targets.Except(_targets[creature]).ToList();
            return targets.Count == 1 ? targets[0] : (GameTarget?)null;
        }
    }

    /// <summary>One of the things that your creatures can attack or block, for a list to choose from.</summary>
    public sealed class CombatOption
    {
        internal CombatOption(GameTarget target, string text, bool isAim)
        {
            Target = target;
            Text = text;
            IsAim = isAim;
        }

        public GameTarget Target { get; }
        public string Text { get; }

        /// <summary>True when the creatures you select next go there.</summary>
        public bool IsAim { get; }
    }
}

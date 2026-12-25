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
        private readonly Dictionary<int, GameTarget> _start;
        private readonly Dictionary<int, GameTarget> _targets;
        private readonly List<int> _undecided = new List<int>();
        private GameTarget? _last;

        /// <param name="isAttack">False for blocks.</param>
        /// <param name="possible">Every pair of a creature and something it can attack or block.</param>
        /// <param name="start">What is picked from the start, for creatures that have to attack.</param>
        public CombatPicks(bool isAttack, IEnumerable<(int CreatureId, GameTarget Target)> possible, IEnumerable<(int CreatureId, GameTarget Target)> start = null)
        {
            IsAttack = isAttack;
            _possible = possible.ToLookup(p => p.CreatureId, p => p.Target);
            _start = (start ?? Enumerable.Empty<(int CreatureId, GameTarget Target)>()).ToDictionary(p => p.CreatureId, p => p.Target);
            _targets = new Dictionary<int, GameTarget>(_start);
            Options = _possible.SelectMany(p => p).Distinct().ToList();
        }

        public bool IsAttack { get; }

        /// <summary>Everything that can be attacked or blocked by at least one creature.</summary>
        public IReadOnlyList<GameTarget> Options { get; }

        /// <summary>The creatures that can attack or block something.</summary>
        internal IEnumerable<int> Creatures => _possible.Select(p => p.Key);

        internal IEnumerable<GameTarget> GetPossibleTargets(int creatureId) => _possible[creatureId];

        /// <summary>What was picked from the start.</summary>
        internal IReadOnlyDictionary<int, GameTarget> Start => _start;

        /// <summary>The attacks or blocks so far, by creature.</summary>
        public IReadOnlyDictionary<int, GameTarget> Targets => _targets;

        /// <summary>The creatures that are selected, but do not know yet whom to attack or block.</summary>
        public IReadOnlyList<int> Undecided => _undecided;

        /// <summary>Where the creatures go that are selected from now on, or null when each waits for you to say it.</summary>
        public GameTarget? Aim { get; private set; }

        public bool CanPick(int creatureId) => _possible.Contains(creatureId);
        public bool CanChoose(GameTarget target) => Options.Contains(target);

        /// <summary>True when some creature is not doing anything yet.</summary>
        public bool HasIdleCreatures => _possible.Any(p => !_targets.ContainsKey(p.Key) && !_undecided.Contains(p.Key));

        /// <summary>True when there is something to take back.</summary>
        public bool IsChanged => _undecided.Count > 0 || _targets.Count != _start.Count || _targets.Any(p => !_start.TryGetValue(p.Key, out var target) || target != p.Value);

        /// <summary>Sends the creature to where it should go, asks where that is, or calls it back if it is there already.</summary>
        public void Pick(int creatureId)
        {
            if (!CanPick(creatureId)) return;
            var wanted = FindTarget(creatureId, Aim);
            if (_undecided.Remove(creatureId)) return;
            if (_targets.TryGetValue(creatureId, out var target))
            {
                _targets.Remove(creatureId);
                // Another choice may be what you want. If not, a second click calls it back.
                if (wanted == target || (wanted == null && Aim != null)) return;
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
            _targets.Clear();
            foreach (var pick in _start) _targets[pick.Key] = pick.Value;
            Aim = _last = null;
        }

        private void Send(int creature, GameTarget? target)
        {
            if (target == null)
            {
                _undecided.Add(creature);
                return;
            }
            _targets[creature] = target.Value;
            _last = target;
        }

        /// <summary>With only one thing to attack or block there is nothing to ask.</summary>
        private GameTarget? FindTarget(int creature, GameTarget? wish)
        {
            var targets = _possible[creature].ToList();
            return wish != null && targets.Contains(wish.Value) ? wish : targets.Count == 1 ? targets[0] : (GameTarget?)null;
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

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Costs that depend on what is targeted. They are known only after the targets, so until then the cheapest target counts,
    // and a target that makes the spell too expensive cannot be chosen.
    internal sealed partial class Announcement
    {
        /// <summary>How much generic mana each of these takes off when a card is targeted. Less than 0 means that it costs more.</summary>
        private readonly List<Func<GameTarget, int>> _targetReductions = new List<Func<GameTarget, int>>();

        /// <summary>How much generic mana it takes off when two targets are like this.</summary>
        private readonly List<(Func<CardInstance, bool> Fits, int Less)> _reductionsForTwo = new List<(Func<CardInstance, bool>, int)>();

        /// <summary>How much generic mana each target takes off, whatever it is.</summary>
        private int _reductionForEachTarget;
        private GameTarget? _candidate;
        private bool _isWorkingOutTargets;

        private void AddTargetReduction(Func<CardInstance, int> reduction) => AddTargetReduction((GameTarget t) => t.CardId is int id ? reduction(State.GetCard(id)) : 0);

        /// <summary>For spells and abilities on the stack as targets.</summary>
        private void AddTargetReduction(Func<StackItem, int> reduction) => AddTargetReduction((GameTarget t) =>
            State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Ability ? i.Id == t.AbilityId : i.SourceCardId == t.CardId) is StackItem item ? reduction(item) : 0);

        private void AddTargetReduction(Func<GameTarget, int> reduction)
        {
            _targetReductions.Add(reduction);
            Context.CanPayWithTarget = CanPayWithTarget;
        }

        private void AddReductionForTwo(Func<CardInstance, bool> fits, int less)
        {
            _reductionsForTwo.Add((fits, less));
            Context.CanPayWithTarget = CanPayWithTarget;
        }

        private void AddReductionForEachTarget(int reduction)
        {
            _reductionForEachTarget += reduction;
            Context.CanPayWithTarget = CanPayWithTarget;
        }

        /// <summary>True when the cost depends on the targets in any way.</summary>
        internal bool CostsByTargets => CostsByNumber || _targetReductions.Count > 0 || _reductionsForTwo.Count > 0;

        /// <summary>True when the cost depends on how many targets there are, as with strive.</summary>
        internal bool CostsByNumber => Face?.Behavior.Strive != null || _reductionForEachTarget != 0;

        /// <summary>Whether it can still be paid for when no more targets are added than those that are needed.</summary>
        internal bool CanStopAddingTargets() =>
            CanPayTargets(Targets.Concat(TargetSpecs.Skip(Targets.Count).TakeWhile(t => t.IsOptional).Select(_ => GameTarget.None)).ToList());

        /// <summary>Why these cannot be all the targets, or null. None is open then, so what they cost together is known.</summary>
        internal string FindTargetError(IReadOnlyList<GameTarget> targets)
        {
            var asksForEach = Context.CanPayWithTarget;
            Context.CanPayWithTarget = null;
            var error = Targeting.GetError(TargetSpecs, Targeting.FillUp(TargetSpecs, targets), Context);
            Context.CanPayWithTarget = asksForEach;
            return error ?? (CanPayTargets(targets) ? null : "There is not enough mana for these targets.");
        }

        /// <summary>Until the targets are chosen, as many count as are best for the player.</summary>
        private int GetReductionForNumber()
        {
            if (_reductionForEachTarget == 0) return 0;
            var isLess = _reductionForEachTarget > 0;
            if (Ability != null && Modes.Count == 0)
            {
                var counts = Ability.Modes.Select(m => m.Targets.Count(t => isLess || !t.IsOptional)).DefaultIfEmpty(0).ToList();
                return _reductionForEachTarget * (!isLess ? counts.Min() : Ability.MaximumModes > 1 ? counts.Sum() : counts.Max());
            }
            var count = Targets.Count(t => !t.IsNone) + (_candidate == null ? 0 : 1);
            var open = TargetSpecs.Skip(Targets.Count + (_candidate == null ? 0 : 1));
            return _reductionForEachTarget * (count + open.Count(t => isLess || !t.IsOptional));
        }

        private int TargetReduction
        {
            get
            {
                if (_reductionForEachTarget != 0 && !_isWorkingOutTargets) return GetReductionForNumber() + ReductionByCards;
                return ReductionByCards;
            }
        }

        /// <summary>
        /// Each of these counts once, however many of the targets it is about. A target that costs more counts as soon as it is chosen,
        /// and as long as targets are open, the best ones for the player.
        /// </summary>
        private int ReductionByCards
        {
            get
            {
                if ((_targetReductions.Count == 0 && _reductionsForTwo.Count == 0) || _isWorkingOutTargets) return 0;
                var chosen = Targets.Where(t => !t.IsNone).ToList();
                if (_candidate != null) chosen.Add(_candidate.Value);
                // Until the modes are chosen, the best one counts.
                var open = Ability != null && Modes.Count == 0
                    ? Ability.Modes.Select(m => FindOpenTargets(m.Targets)).ToList()
                    : new List<List<(bool, List<GameTarget> Targets)>> { FindOpenTargets(TargetSpecs.Skip(Targets.Count + (_candidate == null ? 0 : 1))) };
                var forTwo = _reductionsForTwo.Sum(r =>
                {
                    bool Fits(GameTarget target) => target.CardId is int id && r.Fits(State.GetCard(id));
                    return chosen.Count(Fits) + open.Select(o => o.Count(t => t.Targets.Any(Fits))).DefaultIfEmpty(0).Max() >= 2 ? r.Less : 0;
                });
                return forTwo + _targetReductions.Sum(r =>
                {
                    var known = chosen.Select(r).OrderByDescending(Math.Abs).FirstOrDefault();
                    if (known < 0) return known;
                    var best = open.Select(o => FindBest(r, o)).DefaultIfEmpty(0).Max();
                    return known == 0 ? best : Math.Max(known, best);
                });
            }
        }

        /// <summary>The best that the open targets can do: one of them makes it cheaper, or all that are needed can be something that does not cost more.</summary>
        private static int FindBest(Func<GameTarget, int> reduction, List<(bool IsNeeded, List<GameTarget> Targets)> open)
        {
            var best = open.SelectMany(o => o.Targets).Select(reduction).DefaultIfEmpty(0).Max();
            return best > 0 ? best : open.Where(o => o.IsNeeded && o.Targets.Count > 0).Select(o => o.Targets.Max(reduction)).DefaultIfEmpty(0).Min();
        }

        private List<(bool IsNeeded, List<GameTarget> Targets)> FindOpenTargets(IEnumerable<TargetSpec> specs)
        {
            _isWorkingOutTargets = true;
            var open = specs.Select(s => (!s.IsOptional, Targeting.GetLegalTargets(s, Context).ToList())).ToList();
            _isWorkingOutTargets = false;
            return open;
        }

        private bool CanPayWithTarget(GameTarget target)
        {
            if (_isWorkingOutTargets || _candidate != null) return true;
            _candidate = target;
            var isPossible = GetPhyrexianChoices(X).Any();
            _candidate = null;
            return isPossible;
        }
    }
}

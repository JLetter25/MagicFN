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
            CanPayStrive(Targets.Concat(TargetSpecs.Skip(Targets.Count).TakeWhile(t => t.IsOptional).Select(_ => GameTarget.None)).ToList());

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

        private int ReductionByCards
        {
            get
            {
                if ((_targetReductions.Count == 0 && _reductionsForTwo.Count == 0) || _isWorkingOutTargets) return 0;
                var specs = TargetSpecs;
                var chosen = Targets.Where(t => t.CardId != null || t.AbilityId != null).ToList();
                var count = Targets.Count;
                if (_candidate != null)
                {
                    chosen.Add(_candidate.Value);
                    count++;
                }
                var isOpen = count < specs.Count || (Ability != null && Modes.Count == 0);
                var isBeforeModes = specs.Count == 0 && Ability != null;
                var forTwo = _reductionsForTwo.Sum(r =>
                {
                    bool Fits(GameTarget target) => target.CardId is int id && r.Fits(State.GetCard(id));
                    var open = !isOpen ? 0 : (isBeforeModes ? Ability.Modes.SelectMany(m => m.Targets) : specs.Skip(count)).Count(s => FindTargetCards(new[] { s }).Any(Fits));
                    return chosen.Count(Fits) + open >= 2 ? r.Less : 0;
                });
                if (_targetReductions.Count == 0) return forTwo;
                if (isOpen) chosen.AddRange(FindTargetCards(isBeforeModes ? Ability.Modes.SelectMany(m => m.Targets).ToList() : specs));
                return forTwo + _targetReductions.Sum(r =>
                {
                    var amounts = chosen.Select(r).DefaultIfEmpty(0).ToList();
                    return isOpen ? amounts.Max() : amounts.OrderByDescending(Math.Abs).First();
                });
            }
        }

        private List<GameTarget> FindTargetCards(IEnumerable<TargetSpec> specs)
        {
            _isWorkingOutTargets = true;
            var cards = specs.SelectMany(s => Targeting.GetLegalTargets(s, Context)).Where(t => t.CardId != null || t.AbilityId != null).Distinct().ToList();
            _isWorkingOutTargets = false;
            return cards;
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

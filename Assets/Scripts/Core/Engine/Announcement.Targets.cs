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
        private readonly List<Func<CardInstance, int>> _targetReductions = new List<Func<CardInstance, int>>();
        private CardInstance _candidate;
        private bool _isWorkingOutTargets;

        private void AddTargetReduction(Func<CardInstance, int> reduction)
        {
            _targetReductions.Add(reduction);
            Context.CanPayWithTarget = CanPayWithTarget;
        }

        private int TargetReduction
        {
            get
            {
                if (_targetReductions.Count == 0 || _isWorkingOutTargets) return 0;
                var specs = TargetSpecs;
                var chosen = Targets.Where(t => t.CardId != null).Select(t => State.GetCard(t.CardId.Value)).ToList();
                var count = Targets.Count;
                if (_candidate != null)
                {
                    chosen.Add(_candidate);
                    count++;
                }
                var isOpen = count < specs.Count || (Ability != null && Modes.Count == 0);
                if (isOpen) chosen.AddRange(FindTargetCards(specs.Count == 0 && Ability != null ? Ability.Modes.SelectMany(m => m.Targets).ToList() : specs));
                return _targetReductions.Sum(r =>
                {
                    var amounts = chosen.Select(r).DefaultIfEmpty(0).ToList();
                    return isOpen ? amounts.Max() : amounts.OrderByDescending(Math.Abs).First();
                });
            }
        }

        private List<CardInstance> FindTargetCards(IEnumerable<TargetSpec> specs)
        {
            _isWorkingOutTargets = true;
            var cards = specs.SelectMany(s => Targeting.GetLegalTargets(s, Context)).Where(t => t.CardId != null).Select(t => t.CardId.Value).Distinct().Select(id => State.GetCard(id)).ToList();
            _isWorkingOutTargets = false;
            return cards;
        }

        private bool CanPayWithTarget(CardInstance card)
        {
            if (_isWorkingOutTargets || _candidate != null) return true;
            _candidate = card;
            var isPossible = GetPhyrexianChoices(X).Any();
            _candidate = null;
            return isPossible;
        }
    }
}

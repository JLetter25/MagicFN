using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Each player chooses a creature they control. Destroy the rest." Everybody chooses first, and then it happens at once.</summary>
    internal sealed class KeepChosen : Effect
    {
        private readonly CardFilter _filter;
        private readonly Amount _count;
        private readonly string _verb;

        /// <param name="filter">What is chosen from, whoever controls it.</param>
        /// <param name="count">How many each player keeps.</param>
        /// <param name="verb">What happens to the rest: destroy, exile, sacrifice or return (to their owners' hands).</param>
        public KeepChosen(CardFilter filter, Amount count, string verb)
        {
            _filter = filter;
            _count = count;
            _verb = verb;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var kept = new HashSet<int>();
            var all = _filter.FindIn(ZoneType.Battlefield, context).ToList();
            foreach (var player in context.State.TurnOrderFrom(context.State.ActivePlayerId))
            {
                var own = all.Where(c => c.ControllerId == player.PlayerId).ToList();
                var count = _count.Evaluate(context);
                // Whoever has no more than that keeps all of them.
                if (own.Count <= count) kept.UnionWith(own.Select(c => c.InstanceId));
                else for (var i = 0; i < count; i++)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: choose what you keep.", own.Where(c => !kept.Contains(c.InstanceId)), "Keep {0}");
                    yield return ask;
                    kept.Add(ask.CardId.Value);
                }
            }
            var rest = all.Where(c => !kept.Contains(c.InstanceId)).Select(c => c.InstanceId).ToList();
            context.Selected.Clear();
            context.Selected.AddRange(rest);
            if (_verb == "destroy") context.Game.Destroy(rest);
            else if (_verb == "exile") context.Game.MoveCards(rest, ZoneType.Exile);
            else if (_verb == "return") context.Game.MoveCards(rest, ZoneType.Hand);
            else context.Game.Sacrifice(rest);
        }
    }

    /// <summary>"Target player can't cast spells this turn."</summary>
    internal sealed class ForbidSpells : SimpleEffect
    {
        private readonly PlayerSet _who;
        private readonly CardFilter _spells;

        /// <param name="who">Who can't.</param>
        /// <param name="spells">Which spells, or null for all.</param>
        internal Duration Duration { get; set; } = Duration.EndOfTurn;

        public ForbidSpells(PlayerSet who, CardFilter spells)
        {
            _who = who;
            _spells = spells;
        }

        protected override void Apply(EffectContext context)
        {
            var ids = _who.Find(context).Select(p => p.PlayerId).ToList();
            if (ids.Count == 0) return;
            var rule = new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = _spells, OnlyPlayerIds = ids };
            context.Game.AddRule(context.Source, context.ControllerId, new StaticAbility("Some players can't cast spells for now.") { Rule = rule }, Duration);
        }
    }
}

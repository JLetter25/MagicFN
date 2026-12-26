using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// Changes certain damage for a while: "prevent the next 3 damage that would be dealt to any target this turn", "the next time a source of
    /// your choice would deal damage to you this turn, that damage is dealt to target creature you control instead".
    /// </summary>
    internal sealed class ChangeDamage : Effect
    {
        private readonly string _text;
        private readonly RuleChange _rule;

        /// <param name="text">The sentence.</param>
        /// <param name="rule">What is the same each time.</param>
        public ChangeDamage(string text, RuleChange rule)
        {
            _text = text;
            _rule = rule;
        }

        /// <summary>For "the next 3 damage". Null for all of it.</summary>
        public Amount Most { get; set; }

        /// <summary>For "divided as you choose": each target has as much of it as was announced.</summary>
        public bool IsDivided { get; set; }

        /// <summary>For "the next time".</summary>
        public bool IsOnce { get; set; }

        /// <summary>Whom the damage would be dealt to, if that is certain when this happens. Null for what the rule says, which can also be a permanent that enters later.</summary>
        public Func<EffectContext, IEnumerable<GameTarget>> To { get; set; }

        /// <summary>For "~ and/or you": one shield for all of them. Otherwise each has its own (615.11).</summary>
        public bool IsShared { get; set; }

        /// <summary>What would deal the damage, if that is certain. Null for what the rule says.</summary>
        public CardSet By { get; set; }

        /// <summary>"A red source of your choice" (609.7a). The rule says that it has to be red, also when it deals the damage (609.7b).</summary>
        public bool IsChosen { get; set; }

        /// <summary>Who is dealt the damage instead. Null when it is not redirected.</summary>
        public DamageTaker Taker { get; set; }

        public Duration Duration { get; set; } = Duration.EndOfTurn;

        /// <summary>For "this combat".</summary>
        public bool OnlyThisCombat { get; set; }

        /// <summary>What else happens when this has prevented damage. "That much" is how much. Null for nothing.</summary>
        public Effect Then { get; set; }

        /// <summary><see cref="Then"/> is about what would have dealt the damage, so that it happens for each source.</summary>
        public bool IsForEachSource { get => _rule.IsForEachSource; set => _rule.IsForEachSource = value; }

        /// <summary>For "if damage from a black source is prevented this way": what the source has to be like then.</summary>
        public CardFilter ThenOnlyFrom { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var most = Most?.Evaluate(context);
            // An effect that redirects the damage to nobody does nothing (614.9).
            var taker = Taker?.Fix(context);
            if (most <= 0 || (Taker != null && taker == null)) yield break;

            IReadOnlyList<DamageDealer> dealers = null;
            if (IsChosen)
            {
                var sources = DamageSources.Find(context, _rule);
                if (sources.Count == 0) yield break;
                var options = sources.Select((s, i) => new ChoiceOption(s.Label, s.CardId, i));
                var ask = new ChoiceRequest(ChoiceType.DamageSource, context.ControllerId, $"{context.Source.Name}: {_text}. Choose the source of the damage.", options);
                yield return ask;
                dealers = new[] { sources[ask.Value].Dealer };
                context.Game.Write($"{context.Controller.Name} chooses {sources[ask.Value].Name} for {context.Source.Name}.");
            }
            else if (By != null)
            {
                dealers = By.Find(context).Select(o => new DamageDealer(o)).ToList();
                if (dealers.Count == 0) yield break;
            }

            var all = To?.Invoke(context).Distinct().ToList();
            var groups = all == null ? new List<List<GameTarget>> { null } : IsShared && all.Count > 0 ? new List<List<GameTarget>> { all } : all.Select(t => new List<GameTarget> { t }).ToList();
            foreach (var those in groups)
            {
                var rule = _rule.Copy();
                (rule.DealtBy, rule.Taker) = (dealers, taker);
                if (most != null || IsOnce) rule.Shield = new DamageShield { Left = IsDivided ? context.Shares.ElementAtOrDefault(context.Targets.ToList().IndexOf(those[0])) : most };
                if (those != null) rule.HarmOnly(context.State, those);
                if (Then != null) (rule.WhenPrevented, rule.CountsTogether, rule.Worth) = ((game, now, _, __, amount) => Follow(context, now, amount), true, 1);
                context.Game.AddRule(context.Source, context.ControllerId, new StaticAbility(_text) { Rule = rule, Condition = OnlyThisCombat ? ThisCombat(context.State) : null }, Duration);
            }
        }

        private void Follow(EffectContext context, EffectContext now, int amount)
        {
            (context.Prevented, context.PreventedAmount) = (now.Prevented, amount);
            if (ThenOnlyFrom != null && !now.Prevented.Fits(ThenOnlyFrom, now)) return;
            // Nobody has to decide anything for the effects that the parser allows here.
            foreach (var _ in Then.Run(context)) { }
        }

        private static Condition ThisCombat(GameState state)
        {
            var combat = state.CombatsThisTurn;
            return new Condition("this combat", c => c.State.CombatsThisTurn == combat && c.State.Step >= TurnStep.BeginningOfCombat && c.State.Step <= TurnStep.EndOfCombat);
        }
    }

    /// <summary>What can be chosen as "a source of your choice" (609.7a).</summary>
    internal sealed class DamageSource
    {
        internal DamageSource(CardInstance card, CardSnapshot then, string label)
        {
            Dealer = new DamageDealer(card, then);
            (Name, Label, CardId) = (then?.Name ?? card.Name, label, then == null ? card.InstanceId : (int?)null);
        }

        public DamageDealer Dealer { get; }
        public string Name { get; }
        public string Label { get; }

        /// <summary>Null for an object that is gone, because the card is something else now.</summary>
        public int? CardId { get; }
    }

    internal static class DamageSources
    {
        /// <summary>
        /// Permanents, spells, what abilities on the stack or for later came from, and what lies face up in the command zone. The most dangerous
        /// ones come first.
        /// </summary>
        /// <param name="c">The effect that asks.</param>
        /// <param name="rule">Which sources it is about.</param>
        public static List<DamageSource> Find(EffectContext c, RuleChange rule)
        {
            var state = c.State;
            bool Fits(CardInstance card) => RuleChange.IsAbout(rule.Player, c.ControllerId, card.ControllerId) && rule.Cards?.Matches(card, c) != false;
            var stack = state.Stack.Where(i => i != c.Item).Reverse().ToList();
            var spells = stack.Where(i => i.Kind == StackItemKind.Spell).Select(i => state.GetCard(i.SourceCardId));
            var permanents = state.Battlefield.OrderByDescending(o => !o.AttackTarget.IsNone).ThenByDescending(o => o.IsCreature ? o.Power : 0);
            var found = spells.Concat(permanents).Where(Fits).OrderByDescending(o => o.ControllerId != c.ControllerId).Select(o => new DamageSource(o, null, $"Choose {o.Name}")).ToList();

            // An ability can still deal damage when the permanent that it came from, or whose departure set it off, is gone.
            var abilities = stack.Where(i => i.Kind == StackItemKind.Ability).ToList();
            var left = abilities.Select(i => i.Trigger).Where(t => t != null && (t.Type == TriggerType.Dies || t.Type == TriggerType.LeavesBattlefield || t.Type == TriggerType.Sacrificed));
            var gone = abilities.Select(i => i.SourceSnapshot).Concat(left.Select(t => t.Snapshot)).Concat(state.DelayedTriggers.Select(t => t.SourceSnapshot))
                .Where(s => s != null && state.GetCard(s.CardId) is var card && (card.ZoneChangeCount != s.ZoneChangeCount || (card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Stack)))
                .GroupBy(s => (s.CardId, s.ZoneChangeCount)).Select(same => same.First())
                .Where(s => RuleChange.IsAbout(rule.Player, c.ControllerId, s.ControllerId) && rule.Cards?.MatchesSnapshot(s, c) != false);
            found.AddRange(gone.Select(s => new DamageSource(state.GetCard(s.CardId), s, $"Choose {s.Name}, which is gone but has an ability that is still to come")));

            var commandZone = state.LivingPlayers.SelectMany(p => p.CommandZone).Where(o => !o.IsFaceDown && (o.IsEmblem || o.IsCommander));
            found.AddRange(commandZone.Where(Fits).Select(o => new DamageSource(o, null, $"Choose {o.Name}")));
            return found;
        }
    }
}

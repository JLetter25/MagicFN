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
    /// What an effect was about when it set up a delayed triggered ability, so that "it" and "that card" still mean
    /// the same later. Cards that have changed zones since are new objects and no longer found.
    /// </summary>
    public sealed class EffectMemory
    {
        private readonly EffectContext _then;
        private readonly Dictionary<int, int> _zoneChanges;
        private readonly bool _wasTriggerCardThere;

        internal EffectMemory(EffectContext context)
        {
            _then = context;
            _wasTriggerCardThere = context.IsTriggerCardStillThere;
            Selected = context.Selected.ToList();
            X = context.X;
            var ids = Selected.Concat(context.Targets.Where(t => t.CardId != null).Select(t => t.CardId.Value)).Concat(context.Trigger?.Card == null ? new int[0] : new[] { context.Trigger.Card.InstanceId });
            _zoneChanges = ids.Distinct().ToDictionary(id => id, id => context.State.GetCard(id).ZoneChangeCount);
            // A spell that was countered is still remembered with its X.
            foreach (var id in _zoneChanges.Keys) Snapshots[id] = context.Remember(context.State.GetCard(id)) ?? new CardSnapshot(context.State.GetCard(id));
            foreach (var target in context.Targets.Where(t => t.CardId != null)) Spent[target.CardId.Value] = context.CountManaSpent(context.State.GetCard(target.CardId.Value));
            LastAmount = context.LastAmount;
            (Prevented, PreventedAmount) = (context.Prevented, context.PreventedAmount);
            Exiled = context.CountExiled();
            Moved = context.MovedCards.ToList();
            DieResults = context.DieResults;
            ChosenType = context.ChosenType;
            ChosenPlayerId = context.ChosenPlayerId;
            Paid = context.Paid.ToList();
            ChosenNumber = context.ChosenNumber;
            Named = context.Named;
        }

        /// <summary>See <see cref="EffectContext.Origin"/>. What an ability sets up for later belongs to the same card.</summary>
        internal (int CardId, int ZoneChanges)? Origin => _then.Origin;
        internal (int CardId, int ZoneChanges)? Giver => _then.Giver;

        private List<int> Selected { get; }
        private Dictionary<int, CardSnapshot> Snapshots { get; } = new Dictionary<int, CardSnapshot>();
        private Dictionary<int, int> Spent { get; } = new Dictionary<int, int>();
        private int LastAmount { get; }
        private DamagePart Prevented { get; }
        private int PreventedAmount { get; }
        private int Exiled { get; }
        private List<(CardSnapshot Card, ZoneType From, ZoneType To)> Moved { get; }
        private IReadOnlyList<int> DieResults { get; }
        private string ChosenType { get; }
        private int? ChosenPlayerId { get; }
        private List<(Cards.CostKind Kind, CardSnapshot Card)> Paid { get; }
        internal int X { get; }
        private int ChosenNumber { get; }
        private IReadOnlyDictionary<string, List<int>> Named { get; }

        /// <summary>For triggers on events with a card, such as "when that creature dies", the new event counts and not the old one.</summary>
        internal bool KeepsNewEvent { get; set; }

        /// <summary>For "when you do", where the targets are chosen when the new ability goes on the stack.</summary>
        internal bool HasOwnTargets { get; set; }

        private bool IsSame(EffectContext now, int cardId) => now.State.GetCard(cardId).ZoneChangeCount == _zoneChanges[cardId];

        /// <summary>The tokens that were meant when this was set up, and that are still there.</summary>
        internal IEnumerable<CardInstance> FindTokens(EffectContext now) => Selected.Where(id => IsSame(now, id)).Select(now.State.GetCard).Where(c => c.IsToken);

        /// <summary>What is known already while the targets are chosen: "when you do, ... with mana value X or less, where X is the result".</summary>
        internal void RestoreAmounts(EffectContext now)
        {
            (now.LastAmount, now.DieResults, now.MovedEarlier, now.Origin, now.Giver) = (LastAmount, DieResults, Moved, Origin, Giver);
            if (!HasOwnTargets) return;
            foreach (var named in Named) now.RememberAs(named.Key, named.Value);
            now.Selected.AddRange(Selected.Where(id => IsSame(now, id)));
        }

        internal void Restore(EffectContext now)
        {
            foreach (var snapshot in Snapshots.Values) if (!now.Snapshots.ContainsKey(snapshot.CardId)) now.Snapshots[snapshot.CardId] = snapshot;
            if (!HasOwnTargets) now.Targets = _then.Targets.Select(t => t.CardId is int id && !IsSame(now, id) ? GameTarget.None : t).ToList();
            foreach (var spent in Spent) now.SpentBefore[spent.Key] = spent.Value;
            if (!HasOwnTargets) now.TargetsThen = _then.TargetsThen ?? _then.Targets;
            now.Selected.AddRange(Selected.Where(id => IsSame(now, id)));
            now.LastAmount = LastAmount;
            (now.Prevented, now.PreventedAmount) = (Prevented, PreventedAmount);
            now.ChosenNumber = ChosenNumber;
            foreach (var named in Named) now.RememberAs(named.Key, named.Value);
            if (HasOwnTargets) now.MovedEarlier = Moved;
            else now.ExiledBefore = Exiled;
            now.DieResults = DieResults;
            now.ChosenType = ChosenType;
            now.ChosenPlayerId = ChosenPlayerId;
            now.Pay(Paid);
            if (KeepsNewEvent) return;
            now.Trigger = _then.Trigger;
            now.IsTriggerCardStillThere = _wasTriggerCardThere && _then.Trigger?.Card != null && IsSame(now, _then.Trigger.Card.InstanceId);
        }
    }

    /// <summary>An ability that a resolved spell or ability has set up for later. It does not need its source any more.</summary>
    public sealed class DelayedTrigger
    {
        public TriggeredAbility Ability { get; internal set; }
        public CardInstance Source { get; internal set; }
        public CardSnapshot SourceSnapshot { get; internal set; }
        public int ControllerId { get; internal set; }
        public EffectMemory Memory { get; internal set; }

        /// <summary>For "whenever ... this turn". Otherwise it triggers once.</summary>
        public bool IsRepeated { get; internal set; }

        /// <summary>For "whenever ... this turn" and "until your next turn, whenever ...". One that waits for a certain moment is permanent.</summary>
        public Duration Lasts { get; internal set; } = Duration.Permanent;

        /// <summary>The turn in which it was set up.</summary>
        internal int Turn { get; set; }

        /// <summary>Set for one ability that waits for several events: the same object for all of them. The first one uses it up.</summary>
        internal object Shared { get; set; }
    }

    /// <summary>"At the beginning of the next end step, ..." and "When that creature dies this turn, ...".</summary>
    internal sealed class SetUpTrigger : SimpleEffect
    {
        private readonly TriggerCondition _when;
        private readonly Effect _effect;
        private readonly string _text;

        public SetUpTrigger(string text, TriggerCondition when, Effect effect)
        {
            _text = text;
            _when = when;
            _effect = effect;
        }

        /// <summary>For events that happen to certain cards. Null for the beginning of a step.</summary>
        public CardSet Cards { get; set; }
        public bool IsRepeated { get; set; }
        public bool IsOnlyThisTurn
        {
            get => Lasts == Duration.EndOfTurn;
            set => Lasts = value ? Duration.EndOfTurn : Duration.Permanent;
        }

        /// <summary>See <see cref="DelayedTrigger.Lasts"/>.</summary>
        internal Duration Lasts { get; set; } = Duration.Permanent;

        /// <summary>For "whenever ... this combat". There may be another combat phase in the same turn.</summary>
        internal bool IsOnlyThisCombat { get; set; }

        /// <summary>Whether "that player" and the like mean what happens then, even if the event is not about a permanent.</summary>
        internal bool KeepsNewEvent { get; set; }

        /// <summary>For "when you next cast a spell or activate an ability": the other events that it waits for. It triggers once for all of them.</summary>
        internal TriggerCondition[] OrWhen { get; set; } = System.Array.Empty<TriggerCondition>();

        /// <summary>What the delayed ability targets. That is chosen when it triggers.</summary>
        internal TargetSpec[] Targets { get; set; } = System.Array.Empty<TargetSpec>();

        /// <summary>The same trigger with something else to do.</summary>
        public SetUpTrigger With(Func<Effect, Effect> change) => new SetUpTrigger(_text, _when, change(_effect))
        {
            Cards = Cards, IsRepeated = IsRepeated, Lasts = Lasts, IsOnlyThisCombat = IsOnlyThisCombat, KeepsNewEvent = KeepsNewEvent, OrWhen = OrWhen, Targets = Targets
        };

        protected override void Apply(EffectContext context)
        {
            var when = _when;
            if (Cards != null)
            {
                var watched = Cards.Find(context).ToDictionary(c => c.InstanceId, c => c.ZoneChangeCount);
                if (watched.Count == 0) return;
                when = new TriggerCondition(_when.Type, TriggerSubject.Matching, new CardFilter(Cards.Text) { Where = (card, _) => watched.TryGetValue(card.InstanceId, out var n) && n == card.ZoneChangeCount })
                {
                    OnlyToPlayers = _when.OnlyToPlayers, OrToPlaneswalkers = _when.OrToPlaneswalkers, Player = _when.Player, Fits = _when.Fits
                };
            }
            if (IsOnlyThisCombat)
            {
                var combat = context.State.Combat;
                if (combat == null) return;
                when = when.AndOnly((_, c) => c.State.Combat == combat);
            }
            var shared = OrWhen.Length == 0 ? null : new object();
            foreach (var one in OrWhen.Prepend(when))
            {
                context.Game.AddDelayedTrigger(new DelayedTrigger
                {
                    Ability = new TriggeredAbility(_text.Replace("~", context.Source.Name), one, new Mode(_text, _effect, Targets)),
                    Source = context.Source,
                    SourceSnapshot = context.IsSourceStillThere ? new CardSnapshot(context.Source) : context.Item.SourceSnapshot,
                    ControllerId = context.ControllerId,
                    Memory = new EffectMemory(context)
                    {
                        KeepsNewEvent = KeepsNewEvent || Cards != null || _when.Subject != TriggerSubject.Anything || !_when.IsAboutTime,
                        HasOwnTargets = Targets.Length > 0
                    },
                    IsRepeated = IsRepeated,
                    Lasts = Lasts,
                    Turn = context.State.TurnNumber,
                    Shared = shared
                });
            }
        }
    }
}

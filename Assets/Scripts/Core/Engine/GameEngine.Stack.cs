using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Triggered abilities, and what happens to the stack.
    public sealed partial class GameEngine
    {
        // ---------------------------------------------------------------- Triggers

        /// <summary>
        /// Finds every ability that this event sets off. They wait in State.PendingTriggers until the next time
        /// a player would get priority.
        /// </summary>
        private void Trigger(TriggerEvent happened)
        {
            Record(happened);
            foreach (var (when, does) in happened.Card?.Face.Behavior.AsHappens ?? NothingToDo)
            {
                if (when == happened.Type && happened.Card.Zone == ZoneType.Battlefield && !happened.Card.Effective.HasLostAbilities) ((IGameEffects)this).DoAsItHappens(happened.Card, does);
            }
            FireDelayedTriggers(happened);
            foreach (var (ability, source, place) in FindListeners(State, happened))
            {
                if (IsTriggered(ability, source, happened, source.Effective.FindGrant(place))) AddTrigger(ability, source, happened);
            }
        }

        /// <summary>Whether a player has an ability that waits for something that has not happened yet, such as the beginning of combat. Its "if" may still keep it from triggering.</summary>
        internal static bool IsAwaited(GameState state, int playerId, TriggerEvent coming) =>
            state.DelayedTriggers.Any(d => d.ControllerId == playerId && d.Ability.When.Type == coming.Type) ||
            FindListeners(state, coming).Any(l => l.Source.ControllerId == playerId && WaitsFor(state, l.Ability, l.Source, coming));

        /// <summary>All abilities that an event could set off where their cards are now, with their places among the abilities of these cards.</summary>
        private static IEnumerable<(TriggeredAbility Ability, CardInstance Source, int Place)> FindListeners(GameState state, TriggerEvent happened)
        {
            var sources = state.Battlefield.Concat(state.Emblems).ToList();
            sources.AddRange(state.LivingPlayers.SelectMany(p => p.Graveyard).Where(c => c != happened.Card && c.Face.Behavior.Triggers.Any(t => t.Zone == ZoneType.Graveyard)));
            sources.AddRange(state.LivingPlayers.SelectMany(p => p.Exile).Where(c => c != happened.Card && !c.IsHidden && (c.HasGainedSuspend || c.Face.Behavior.Triggers.Concat(c.Given?.Triggers ?? Enumerable.Empty<TriggeredAbility>()).Any(t => t.Zone == ZoneType.Exile))));
            sources.AddRange(state.LivingPlayers.SelectMany(p => p.CommandZone).Where(c => c != happened.Card && !c.IsEmblem && c.Face.Behavior.Triggers.Any(t => t.IsAlsoInCommandZone)));
            // A spell can trigger when it is cast itself, and a card when it is discarded.
            if (happened.Card != null && happened.Card.Zone != ZoneType.Battlefield && !happened.Card.IsEmblem) sources.Add(happened.Card);
            foreach (var source in sources)
            {
                var looks = source.Effective;
                for (var i = 0; i < looks.Triggers.Count; i++)
                {
                    var ability = looks.Triggers[i];
                    // Abilities of cards in graveyards only work there, except for those on what has just happened to the card itself.
                    if ((ability.Zone == ZoneType.Graveyard) != (source.Zone == ZoneType.Graveyard) && (source != happened.Card || ability.Zone == ZoneType.Graveyard)) continue;
                    if (ability.Zone == ZoneType.Hand || (ability.Zone == ZoneType.Exile ? source.Zone != ZoneType.Exile : source.Zone == ZoneType.Exile && source != happened.Card)) continue;
                    if (source.Zone == ZoneType.Command && !source.IsEmblem && source != happened.Card && !ability.IsAlsoInCommandZone) continue;
                    yield return (ability, source, i);
                }
            }
        }

        private static readonly List<(TriggerType When, Effect Does)> NothingToDo = new List<(TriggerType When, Effect Does)>();

        void IGameEffects.DoAsItHappens(CardInstance card, Effect does)
        {
            var moves = card.ZoneChangeCount;
            State.AsItHappened.Enqueue((card.ControllerId, () => card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == moves ? does.Run(ContextOf(card, card.ControllerId)) : Enumerable.Empty<ChoiceRequest>()));
        }

        void IGameEffects.DoAtOnce(int playerId, IEnumerable<ChoiceRequest> what)
        {
            // It can depend on what already waits.
            if (State.AsItHappened.Count > 0)
            {
                State.AsItHappened.Enqueue((playerId, () => what));
                return;
            }
            var doing = what.GetEnumerator();
            if (doing.MoveNext()) State.AsItHappened.Enqueue((playerId, () => GoOn(doing)));
        }

        /// <summary>The rest of something that has stopped at a question.</summary>
        private static IEnumerable<ChoiceRequest> GoOn(IEnumerator<ChoiceRequest> doing)
        {
            do yield return doing.Current;
            while (doing.MoveNext());
        }

        /// <summary>For "As this Aura is turned face up, you may attach it to a creature." It comes before everything else, and nobody can respond.</summary>
        IEnumerable<ChoiceRequest> IGameEffects.DoWhatHappened()
        {
            while (State.AsItHappened.Count > 0) foreach (var request in State.AsItHappened.Dequeue().Do()) yield return request;
        }

        /// <summary>For what a card does by itself, without the stack.</summary>
        private EffectContext ContextOf(CardInstance card, int controllerId) =>
            new EffectContext(this, new StackItem(State.NextId++, StackItemKind.Ability, controllerId, card) { SourceSnapshot = new CardSnapshot(card) }, Array.Empty<GameTarget>());

        private void AddTrigger(TriggeredAbility ability, CardInstance source, TriggerEvent happened)
        {
            if (happened.Card != null && happened.Snapshot == null) happened.Snapshot = new CardSnapshot(happened.Card);
            if (source.Zone == ZoneType.Battlefield && FindReplacements(ReplacementType.DoesNotTrigger, source.ControllerId, source).Any(r => IsCausedBy(r, happened, source))) return;
            // "Triggers only once each turn" is part of the ability, so nothing makes it trigger again.
            var isRoom = Dungeons.IsDungeon(source);
            var isSpell = source.Zone == ZoneType.Stack;
            var times = 1 + ((source.Zone != ZoneType.Battlefield && !isRoom && !source.IsEmblem && !isSpell) || ability.IsOncePerTurn ? 0
                : FindReplacements(ReplacementType.TriggersAgain, source.ControllerId, source).Count(r => (!source.IsEmblem || isRoom || r.IncludesEmblems) && (!isSpell || r.IncludesSpells) && (r.Cause == TriggerType.EntersRoom) == isRoom && (r.Cause == null || IsCausedBy(r, happened, source))));
            if (ability.When.IsForEach && !ability.IsOncePerTurn) times *= Math.Max(1, happened.Amount);
            for (var i = 0; i < times; i++)
            {
                _guard.Count(nameof(GameLimits.TriggersPerTurn), _guard.Limits.TriggersPerTurn, DescribeSituation);
                State.PendingTriggers.Add(new PendingTrigger(ability, source, source.ControllerId, happened));
            }
        }

        /// <summary>Abilities that trigger because something is so, and not because it happens. They wait until the last one is gone.</summary>
        private void FireStateTriggers()
        {
            foreach (var card in State.Battlefield.ToList())
            {
                foreach (var ability in card.Effective.Triggers.Where(t => t.When.Type == TriggerType.StateHolds).ToList())
                {
                    var context = new EffectContext(State, card, card.ControllerId);
                    if (IsWaiting(card, ability) || !ability.When.Fits(null, context) || !context.Allows(ability)) continue;
                    AddTrigger(ability, card, new TriggerEvent(TriggerType.StateHolds) { Card = card, PlayerId = card.ControllerId });
                }
            }
        }

        private bool IsWaiting(CardInstance card, TriggeredAbility ability) => State.PendingTriggers.Any(t => t.Source == card && t.Ability == ability) ||
            State.Stack.Any(i => i.SourceCardId == card.InstanceId && i.Ability == ability);

        /// <summary>For "if a creature dying causes a triggered ability ... to trigger".</summary>
        private bool IsCausedBy(ReplacementEffect replacement, TriggerEvent happened, CardInstance source)
        {
            var cause = replacement.Cause;
            // Dying is also leaving the battlefield and going to a graveyard, and the other way around. "Whenever you attack" has no card, but creatures attacked.
            var isIt = cause == TriggerType.CastSpell ? happened.Type == TriggerType.CastSpell || happened.Type == TriggerType.CopiesSpell
                : cause == happened.Type || (cause == TriggerType.Dies && ((happened.Type == TriggerType.LeavesBattlefield && happened.IsDeath) || (happened.Type == TriggerType.PutIntoGraveyard && happened.IsFromBattlefield))) ||
                    (cause == TriggerType.LeavesBattlefield && (happened.Type == TriggerType.Dies || (happened.Type == TriggerType.PutIntoGraveyard && happened.IsFromBattlefield)));
            if (!isIt || (cause == TriggerType.CastSpell && happened.PlayerId != source.ControllerId)) return false;
            if (cause == TriggerType.DealsCombatDamage && happened.PlayerId == null) return false;
            if (happened.Card == null) return cause == TriggerType.Attacks || cause == TriggerType.DrawsCard;
            return replacement.CausedBy.MatchesSnapshot(happened.Snapshot, new EffectContext(State, source, source.ControllerId));
        }

        /// <param name="ability">The ability.</param>
        /// <param name="source">What has it.</param>
        /// <param name="happened">What has happened.</param>
        /// <param name="grant">When something gave the ability to the source, or 0 for its own. The same ability given twice has its own limit each time.</param>
        private bool IsTriggered(TriggeredAbility ability, CardInstance source, TriggerEvent happened, int grant)
        {
            if (!WaitsFor(State, ability, source, happened)) return false;
            var (when, context) = (ability.When, new EffectContext(State, source, source.ControllerId));
            return (ability.DoneOnce == null || !context.WasDone(ability.DoneOnce)) && FitsHistory(when, source, happened, context) && EffectContext.ForEvent(State, source, happened).Allows(ability) &&
                   (!when.IsOncePerMoment || IsNewMoment(ability, when, source, happened)) && (!ability.IsOncePerTurn || source.UseOncePerTurn(grant == 0 ? ability.SharedLimit ?? ability : (ability.SharedLimit ?? ability, grant)));
        }

        /// <summary>Whether something is what an ability waits for. What has happened before it, and an "if", can still keep the ability from triggering.</summary>
        internal static bool WaitsFor(GameState state, TriggeredAbility ability, CardInstance source, TriggerEvent happened)
        {
            var when = ability.When;
            var type = when.Type == TriggerType.OpponentCastsSpell ? TriggerType.CastSpell
                : when.Type == TriggerType.Landfall ? TriggerType.EntersBattlefield : when.Type;
            if (happened.Type != type && !(when.OrCopies && happened.Type == TriggerType.CopiesSpell)) return false;

            var side = when.Type == TriggerType.OpponentCastsSpell ? Side.Opponent : when.Player;
            if (side != Side.Any && (happened.PlayerId == null || (happened.PlayerId == source.ControllerId) != (side == Side.You))) return false;
            // Damage to several players and permanents at once is one event, except for abilities that ask who was dealt it.
            if ((type == TriggerType.DealsDamage || type == TriggerType.DealsCombatDamage) && when.OnlyToPlayers == happened.IsAllDamage) return false;
            if (type == TriggerType.IsDealtDamage && when.IsForEachSource == happened.IsAllDamage) return false;
            if (when.OnlyToPlayers && happened.PlayerId == null && !(when.OrToBattles && happened.IsToBattle) && !(when.OrToPlaneswalkers && happened.IsToPlaneswalker)) return false;
            if (when.OnlyFromSpells && happened.Item?.Kind != StackItemKind.Spell) return false;
            if (when.ExceptFromBattlefield && happened.IsFromBattlefield) return false;
            if (when.CounterType != null && when.CounterType != happened.CounterType) return false;
            if (when.Chapter != 0 && when.Chapter != happened.Chapter) return false;
            if (source.Zone != ZoneType.Battlefield && when.Subject != TriggerSubject.Source && !source.IsEmblem && ability.Zone != ZoneType.Graveyard && ability.Zone != ZoneType.Exile &&
                !(ability.IsAlsoInCommandZone && source.Zone == ZoneType.Command)) return false;

            var context = new EffectContext(state, source, source.ControllerId);
            if (when.Type == TriggerType.Landfall)
            {
                if (!happened.Card.Effective.HasType("Land") || happened.Card.ControllerId != source.ControllerId) return false;
            }
            else if (!FitsSubject(when, source, happened, context))
            {
                return false;
            }
            return when.Fits?.Invoke(happened, context) != false;
        }

        private static bool FitsSubject(TriggerCondition when, CardInstance source, TriggerEvent happened, EffectContext context)
        {
            // What deals damage can be gone by then, for example because it was sacrificed for the ability that deals it. Its own abilities are gone with it.
            var isGone = (happened.Type == TriggerType.DealsDamage || happened.Type == TriggerType.DealsCombatDamage) && !happened.IsCardStillThere;
            switch (when.Subject)
            {
                case TriggerSubject.Source: return happened.Card == source && !isGone;
                case TriggerSubject.Attached: return happened.Card != null && happened.Card.InstanceId == source.AttachedToId && !isGone;
                // What left a graveyard may be anywhere now, and look like something else there.
                // A creature whose own ability triggered as it entered may be gone by the time that ability is put on the stack.
                case TriggerSubject.Matching: return happened.Card != null && !happened.IsUnknown && (isGone || when.Type == TriggerType.LeavesGraveyard || when.Type == TriggerType.CausesTrigger
                    ? when.Cards.MatchesSnapshot(happened.Snapshot, context) : when.Cards.Matches(happened.Card, context));
                // "Whenever you attack" happens once per combat, and has no card.
                default: return when.Type != TriggerType.Attacks || happened.Card == null;
            }
        }

        /// <summary>
        /// Abilities that triggered together go on the stack in turn order, beginning with the active player, so
        /// the last player's abilities resolve first. Everyone orders their own.
        /// </summary>
        private void PutNextTriggerOnStack()
        {
            State.PendingTriggers.RemoveAll(t => State.GetPlayer(t.ControllerId).HasLost);
            if (State.Step == TurnStep.Cleanup) State.CleanupNeedsPriority = true;
            // What triggers while these are put on the stack, such as ward, has to wait until all of them are there.
            if (!State.PendingTriggers.Any(t => t.IsBeingPutOnStack))
            {
                foreach (var trigger in State.PendingTriggers) trigger.IsBeingPutOnStack = true;
            }
            var player = State.TurnOrderFrom(State.ActivePlayerId)
                .FirstOrDefault(p => State.PendingTriggers.Any(t => t.IsBeingPutOnStack && t.ControllerId == p.PlayerId));
            if (player != null) StartProcess(player, PutTriggerOnStack(player));
        }

        private IEnumerable<ChoiceRequest> PutTriggerOnStack(PlayerState player)
        {
            var own = State.PendingTriggers.Where(t => t.IsBeingPutOnStack && t.ControllerId == player.PlayerId).ToList();
            var trigger = own.FirstOrDefault(t => t.Ability.IsForLater) ?? own[0];
            // The order of several copies of the same ability makes no difference.
            var different = own.GroupBy(t => (t.Ability, t.Source.Name)).Select(g => g.First()).ToList();
            if (different.Count > 1 && !trigger.Ability.IsForLater)
            {
                var ask = new ChoiceRequest(ChoiceType.TriggerOrder, player.PlayerId,
                    $"{own.Count} of your abilities triggered. Which one goes on the stack next? The last one resolves first.",
                    different.Select((t, i) => new ChoiceOption($"{t.Source.Name}: {t.Ability.Text}", t.Source.InstanceId, i)));
                yield return ask;
                trigger = different[ask.Value];
            }
            State.PendingTriggers.Remove(trigger);

            var announcement = Announcement.ForTriggered(State, player, trigger.Source, trigger.Ability, trigger.SourceSnapshot, trigger.Event);
            trigger.Memory?.RestoreAmounts(announcement.Context);
            // "When this enters, each creature gets -X/-X" means the X that was paid for it.
            var knownX = trigger.Memory?.X ?? (trigger.Event?.Type == TriggerType.EntersBattlefield && trigger.Event.Card == trigger.Source ? trigger.Source.SpellX : (int?)null);
            var choices = new Outcome();
            foreach (var request in MakeChoices(announcement, Array.Empty<int>(), knownX, Array.Empty<GameTarget>(), null, false, choices)) yield return request;
            if (!choices.IsSuccess)
            {
                WriteLog($"{trigger.Source.Name}'s ability has no legal target.");
                ReportCausedTrigger(trigger, null);
                yield break;
            }

            var item = PutOnStack(announcement, StackItemKind.Ability);
            item.Trigger = trigger.Event;
            item.SourceSnapshot = trigger.SourceSnapshot;
            item.Memory = trigger.Memory;
            Raise(new AbilityTriggered(item), $"{item.Describe()}{DescribeTargets(item)}");
            TriggerTargets(item);
            ReportDeeds(item);
            ReportCausedTrigger(trigger, item);
        }

        /// <summary>
        /// For "whenever a creature attacking causes a triggered ability of that creature to trigger", and the same for one that enters. What that sets
        /// off goes on top of the ability.
        /// </summary>
        /// <param name="trigger">What has just triggered.</param>
        /// <param name="item">The ability on the stack, or null if it had no legal target.</param>
        private void ReportCausedTrigger(PendingTrigger trigger, StackItem item)
        {
            var (source, happened, when) = (trigger.Source, trigger.Event, trigger.Ability.When);
            if (happened == null || trigger.Memory != null || !IsOwnDoing()) return;
            Trigger(new TriggerEvent(TriggerType.CausesTrigger) { Card = source, Snapshot = trigger.SourceSnapshot, PlayerId = trigger.ControllerId, Item = item, Cause = happened.Type });

            bool IsOwnDoing()
            {
                if (happened.Type == TriggerType.Attacks && (source.Zone != ZoneType.Battlefield || !source.IsCreature)) return false;
                if (happened.Card == source) return happened.Type == TriggerType.Attacks || happened.Type == TriggerType.EntersBattlefield;
                // "Whenever you attack" has no card, and "whenever one or more creatures attack" only one of them.
                if (happened.Type == TriggerType.Attacks) return (happened.Card == null || when.IsOncePerMoment) && !source.AttackTarget.IsNone;
                // The same for "whenever one or more creatures you control enter".
                return happened.Type == TriggerType.EntersBattlefield && when.IsOncePerMoment && happened.Moment != null && when.Cards?.Matches(source, new EffectContext(State, source, trigger.ControllerId)) == true &&
                    State.History.Any(e => e.Type == TriggerType.EntersBattlefield && e.Moment == happened.Moment && e.Card == source);
            }
        }

        /// <summary>
        /// What somebody has done by casting a spell, activating an ability or putting a triggered one on the stack, and not by copying it or by
        /// choosing new targets: facing a dilemma (700.17) and committing a crime (700.13).
        /// </summary>
        private void ReportDeeds(StackItem item)
        {
            if (item.Modes.Count > 0 && item.Ability?.HasModesToChoose == true) Trigger(new TriggerEvent(TriggerType.FacesDilemma) { PlayerId = item.ModeChooserId ?? item.ControllerId, Item = item });
            var isCrime = item.Targets.Any(t => (t.PlayerId is int playerId && playerId != item.ControllerId) ||
                (t.AbilityId is int abilityId && State.Stack.Any(i => i.Id == abilityId && i.ControllerId != item.ControllerId)) ||
                (t.CardId is int cardId && State.GetCard(cardId) is CardInstance card &&
                 (card.Zone == ZoneType.Graveyard ? card.OwnerId : card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Stack ? card.ControllerId : item.ControllerId) != item.ControllerId));
            if (isCrime) Trigger(new TriggerEvent(TriggerType.CommitsCrime) { PlayerId = item.ControllerId });
        }

        /// <summary>The targets of a spell or ability. A card that has moved is another object, so how often it has done that counts as well.</summary>
        private static List<(GameTarget Target, int Moves)> FindAims(StackItem item) => item.Targets.Select((t, i) => (t, i < item.TargetZoneChanges.Count ? item.TargetZoneChanges[i] : 0)).ToList();

        /// <summary>Tells players and permanents that something targets them, which is what ward waits for.</summary>
        /// <param name="item">What targets them.</param>
        /// <param name="before">What it had as targets already, when they were changed. Those do not become targets again. Null for something new.</param>
        private void TriggerTargets(StackItem item, IReadOnlyCollection<(GameTarget Target, int Moves)> before = null)
        {
            var targets = FindAims(item).Where(t => before?.Contains(t) != true).Select(t => t.Target).ToList();
            foreach (var id in targets.Where(t => t.PlayerId != null).Select(t => t.PlayerId.Value).Distinct())
            {
                Trigger(new TriggerEvent(TriggerType.PlayerBecomesTarget) { PlayerId = item.ControllerId, DoneTo = id, Item = item });
            }
            foreach (var id in targets.Where(t => t.CardId != null).Select(t => t.CardId.Value).Distinct())
            {
                var card = State.GetCard(id);
                if (card.Zone == ZoneType.Stack) Trigger(new TriggerEvent(TriggerType.SpellBecomesTarget) { Card = card, PlayerId = item.ControllerId, Item = item });
                if (card.Zone != ZoneType.Battlefield) continue;
                var happened = new TriggerEvent(TriggerType.BecomesTarget) { Card = card, PlayerId = item.ControllerId, Item = item };
                Trigger(happened);
                if (card.ControllerId == item.ControllerId || State.FindRules(RuleType.IgnoresHexproof).Any(r => r.Ability.Rule.IgnoresWard && r.Fits(r.Ability.Rule.Cards, card))) continue;
                foreach (var ward in card.Effective.Keywords.Select(Ward.Parse).Where(w => w != null)) AddTrigger(ward, card, happened);
            }
        }

        // ---------------------------------------------------------------- Resolving

        private IEnumerable<ChoiceRequest> Resolve(StackItem item)
        {
            var card = State.GetCard(item.SourceCardId);
            State.Resolving = item;
            item.LegalTargets = FindLegalTargets(item, card);
            // Without a legal target, a bestowed spell becomes a creature again (702.103e).
            if (item.Kind == StackItemKind.Spell && card.IsBestowed && item.LegalTargets.All(t => t.IsNone)) card.CurrentFaceIndex = 0;
            // So does one with mutate (702.140b).
            else if (item.Kind == StackItemKind.Spell && card.Face.Behavior.IsMutating && item.LegalTargets.All(t => t.IsNone)) StopMutating(card);
            else if (item.Targets.Any(t => !t.IsNone) && item.LegalTargets.All(t => t.IsNone) && !item.TargetSpecs.Any(s => s.MayBecomeIllegal))
            {
                RemoveFromStack(item, isCountered: false, $"{item.Name} has no legal target left and does nothing.", hasLostTargets: true);
                yield break;
            }
            if (item.Ability is TriggeredAbility triggered && !new EffectContext(this, item, item.LegalTargets).Allows(triggered))
            {
                RemoveFromStack(item, isCountered: false, $"{item.Name}'s ability no longer applies.");
                yield break;
            }

            Raise(new StackResolved(item), $"{item.Describe()} resolves.");
            if (item.Kind == StackItemKind.Ability) card.CountResolution(item.Ability, item.SourceSnapshot?.ZoneChangeCount ?? card.ZoneChangeCount);
            if (item.Kind == StackItemKind.Spell && card.Face.Behavior.IsMutating)
            {
                foreach (var request in Mutate(card, item)) yield return request;
            }
            else if (item.Kind == StackItemKind.Spell && card.Face.IsPermanent)
            {
                foreach (var request in EnterBattlefield(card, item.ControllerId, false, card.CurrentFaceIndex, item, copiedFace: card.CopiedFace)) yield return request;
            }
            else
            {
                if (item.Kind == StackItemKind.Spell) ReportMissingRules(card);
                if (item.Kind == StackItemKind.Spell && card.HasKeyword(Keyword.Ascend)) CheckCitysBlessing(State.GetPlayer(item.ControllerId));
                foreach (var request in _effects.Resolve(item, this)) yield return request;
            }
            // An effect may have moved the card already. A permanent that cannot enter goes to the graveyard, too.
            if (item.Kind == StackItemKind.Spell && card.Zone == ZoneType.Stack && !card.HasLeftGame)
            {
                foreach (var end in card.Ends.Where(e => e.AskedPlayerId != null && !card.IsToken).ToList())
                {
                    var ask = ChoiceRequest.YesOrNo(end.AskedPlayerId.Value, $"{end.With?.Name ?? card.Name}: exile {card.Name} instead of putting it into its owner's graveyard?", card.InstanceId, "Exile it", "Put it into the graveyard");
                    yield return ask;
                    if (!ask.IsYes) card.Ends.Remove(end);
                }
                FinishSpell(card, item);
                // It stays on the stack until its controller has decided what happens to it instead.
                if (State.IsMoveOpen) yield return null;
            }
            TakeOffStack(item);
            if (item.Ability is TriggeredAbility done && done.When.Type == TriggerType.ChapterReached && done.When.Chapter == (item.SourceSnapshot?.Face ?? card.Face).Behavior.LastChapter)
            {
                Trigger(new TriggerEvent(TriggerType.FinalChapterResolves) { Card = card, Snapshot = item.SourceSnapshot, PlayerId = item.ControllerId });
            }
        }

        /// <summary>The final part of a spell that has resolved and has not put itself anywhere (608.2n).</summary>
        private void FinishSpell(CardInstance card, StackItem item)
        {
            if (card.HasKeyword(Keyword.Paradigm)) StartParadigm(card, item.ControllerId);
            foreach (var _ in card.Effective.Keywords.Where(k => Keyword.Is(k, Keyword.Epic))) StartEpic(card, item);
            if (card.IsToken) RemoveCopy(card);
            // "Exile this spell" is something that the spell does, and not something that happens instead of something else (702.192a).
            else if (card.HasKeyword(Keyword.Paradigm)) MoveCard(card, ZoneType.Exile, text: $"{card.Name} is exiled.");
            else Begin(new CardMove(new[] { card }, ZoneType.Graveyard) { Resolved = item, Cause = MoveCause.Resolved });
        }

        /// <summary>"That spell gains rebound."</summary>
        private bool IsGivenRebound(StackItem item, CardInstance card) => State.FindRules(RuleType.SpellsHaveKeyword, State.GetPlayer(item.ControllerId))
            .Any(r => Keyword.Is(r.Ability.Rule.Keyword, Keyword.Rebound) && r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>"At the beginning of your next upkeep, you may cast this card from exile without paying its mana cost."</summary>
        private void ReboundLater(CardInstance card, int playerId)
        {
            const string text = "Rebound";
            State.DelayedTriggers.Add(new DelayedTrigger
            {
                Ability = new TriggeredAbility(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You }, new Mode(text, new CastNow(CardSet.Source))),
                Source = card, SourceSnapshot = new CardSnapshot(card), ControllerId = playerId
            });
        }

        /// <summary>The first spell with its name that resolves for a player comes back at the beginning of each of their first main phases (702.192).</summary>
        private void StartParadigm(CardInstance card, int playerId)
        {
            const string text = "Paradigm";
            if (State.DelayedTriggers.Any(t => t.ControllerId == playerId && t.Ability.Text == text && t.Source.Name == card.Name)) return;
            State.DelayedTriggers.Add(new DelayedTrigger
            {
                Ability = new TriggeredAbility(text, new TriggerCondition(TriggerType.PrecombatMain) { Player = Side.You }, new Mode(text, new CastCopyFromExile())),
                Source = card, SourceSnapshot = new CardSnapshot(card), ControllerId = playerId, IsRepeated = true
            });
        }

        /// <summary>
        /// "For the rest of the game, you can't cast spells," and "At the beginning of each of your upkeeps for the rest of the game, copy this spell except for its epic
        /// ability. If the spell has any targets, you may choose new targets for the copy." (702.50)
        /// </summary>
        private void StartEpic(CardInstance card, StackItem item)
        {
            const string text = "Epic";
            ((IGameEffects)this).AddRule(card, item.ControllerId, new StaticAbility("You can't cast spells.") { Rule = new RuleChange(RuleType.CannotCast) { Player = Side.You } }, Duration.Permanent);
            State.DelayedTriggers.Add(new DelayedTrigger
            {
                Ability = new TriggeredAbility(text, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You },
                    new Mode(text, new CopyOnStack(_ => item) { MayChooseTargets = true, Changes = new CopyChanges { LosesEpic = true } })),
                Source = card, SourceSnapshot = new CardSnapshot(card), ControllerId = item.ControllerId, IsRepeated = true
            });
            WriteLog($"{State.GetPlayer(item.ControllerId).Name} can't cast spells for the rest of the game.");
        }

        /// <summary>A copy of a spell just ceases to exist.</summary>
        private void RemoveCopy(CardInstance card)
        {
            RemoveFromZone(card);
            card.HasLeftGame = true;
        }

        /// <summary>The targets again, with None in place of those that are gone or not legal any more.</summary>
        private IReadOnlyList<GameTarget> FindLegalTargets(StackItem item, CardInstance source)
        {
            var context = CreateTargetContext(item, source);
            context.SetTrigger(item.Trigger);
            return item.Targets.Select((target, i) =>
            {
                if (target.AbilityId is int abilityId && State.Stack.All(i2 => i2.Id != abilityId)) return GameTarget.None;
                if (target.CardId is int id && (!State.TryGetCard(id, out var card) || card.ZoneChangeCount != item.TargetZoneChanges[i])) return GameTarget.None;
                if (i < item.TargetSpecs.Count)
                {
                    // "That player" is the one who was chosen, also when they are no longer a legal target themselves.
                    context.Targets = item.Targets.Skip(item.TargetSpecs[i].Start).ToList();
                    return Targeting.GetError(item.TargetSpecs[i], target, context) == null ? target : GameTarget.None;
                }
                return target.PlayerId is int playerId && State.GetPlayer(playerId).HasLost ? GameTarget.None : target;
            }).ToList();
        }

        /// <summary>A spell can still be copied after it has left the stack, so what it was there is written down (707.10).</summary>
        private void TakeOffStack(StackItem item)
        {
            if (State.MutableStack.Remove(item) && item.Kind == StackItemKind.Spell && State.GetCard(item.SourceCardId) is CardInstance card && card.Zone == ZoneType.Stack)
            {
                item.LastLooks = (card.CurrentFaceIndex, card.ChosenType);
            }
            State.Touch();
        }

        /// <summary>For something that is countered or has no legal targets.</summary>
        private void RemoveFromStack(StackItem item, bool isCountered, string text, ZoneType destination = ZoneType.Graveyard, bool hasLostTargets = false, int cardsAbove = 0)
        {
            Raise(new StackItemRemoved(item, isCountered, hasLostTargets), text);
            TakeOffStack(item);
            var card = State.GetCard(item.SourceCardId);
            if (item.Kind != StackItemKind.Spell || card.HasLeftGame) return;
            if (card.IsToken) RemoveCopy(card);
            else Begin(new CardMove(new[] { card }, destination) { CardsAbove = cardsAbove });
        }

        private void Counter(StackItem item, ZoneType destination = ZoneType.Graveyard)
        {
            if (item == null) return;
            if (item.Kind == StackItemKind.Spell && (item.CannotBeCountered || IsSure(item) || State.GetCard(item.SourceCardId).HasKeyword(Keyword.CannotBeCountered) ||
                State.FindRules(RuleType.SpellsCannotBeCountered, State.GetPlayer(item.ControllerId)).Any(r => !r.Ability.Rule.IsOnlyNext && (!r.Ability.Rule.OnlyBySpells || (State.Resolving?.Kind == StackItemKind.Spell && r.Fits(r.Ability.Rule.OtherCards, State.GetCard(State.Resolving.SourceCardId)))) && r.Fits(r.Ability.Rule.Cards, State.GetCard(item.SourceCardId)))))
            {
                WriteLog($"{item.Name} can't be countered.");
                return;
            }
            if (item.Kind == StackItemKind.Ability && State.FindRules(RuleType.SpellsCannotBeCountered, State.GetPlayer(item.ControllerId)).Any(r => r.Ability.Rule.AlsoAbilities))
            {
                WriteLog($"{item.Name} can't be countered.");
                return;
            }
            if (item.Kind == StackItemKind.Spell) Trigger(new TriggerEvent(TriggerType.CountersSpell) { Card = State.GetCard(item.SourceCardId), PlayerId = ActingPlayerId });
            RemoveFromStack(item, isCountered: true, $"{item.Name} is countered.", destination);
        }
    }
}

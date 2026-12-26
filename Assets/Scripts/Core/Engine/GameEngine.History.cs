using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // What has happened this turn, and abilities that wait for something to happen later.
    public sealed partial class GameEngine
    {
        private void Record(TriggerEvent happened)
        {
            if (happened.Card != null && happened.Snapshot == null) happened.Snapshot = new CardSnapshot(happened.Card);
            if (happened.Source != null && happened.SourceThen == null) happened.SourceThen = new CardSnapshot(happened.Source);
            State.History.Add(happened);
            State.Touch(); // Some static abilities count what happened, as in "gets +1/+0 for each time it has attacked this turn".
        }

        private const int RememberedTurns = 8;

        /// <param name="playerId">Whose turn it was.</param>
        private void ForgetTurn(int playerId)
        {
            State.PastTurns.Add((playerId, State.History.ToList()));
            if (State.PastTurns.Count > RememberedTurns) State.PastTurns.RemoveAt(0);
            State.SpellsLastTurn = State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId != null).GroupBy(e => e.PlayerId.Value).ToDictionary(g => g.Key, g => g.Count());
            State.History.Clear();
            State.Touch();
            State.Moves.Clear();
            (State.CombatsThisTurn, State.MainPhasesThisTurn) = (0, 0);
            State.AttacksChosenBy = null;
            State.ChosenAttackers = null;
            State.BlocksChosenBy.Clear();
        }

        private bool IsFirstDrawInDrawStep(PlayerState player) => State.Step == TurnStep.Draw && State.ActivePlayerId == player.PlayerId &&
            !State.History.Any(e => e.Type == TriggerType.DrawsCard && e.PlayerId == player.PlayerId && e.IsFirstInDrawStep);

        /// <summary>For "their second spell each turn": counts what fits the ability, including what has just happened.</summary>
        private bool FitsHistory(TriggerCondition when, CardInstance source, TriggerEvent happened, EffectContext context)
        {
            if (when.IsAlone && !(happened.Moment is List<AttackingCreature> attackers && attackers.Count == 1)) return false;
            if (when.OnlyUntapped && happened.Card.IsTapped) return false;
            if (when.IsFirstThisTurn && State.History.Count(e => e.Type == happened.Type && e.Card == happened.Card && e.Snapshot.ZoneChangeCount == happened.Card.ZoneChangeCount) != 1) return false;
            if (when.CounterNumber > 0 && !(happened.Card.GetCounters(when.CounterType) >= when.CounterNumber && happened.Card.GetCounters(when.CounterType) - happened.Amount < when.CounterNumber)) return false;
            if (when.ExceptFirstInDrawStep && happened.IsFirstInDrawStep) return false;
            if (when.IsFirstOfItsKind && State.History.Any(e => e != happened && (e.Moment == null || e.Type == TriggerType.LoseLife || !Equals(e.Moment, happened.Moment)) && IsSameKind(when, source, e, happened, context))) return false;
            return when.NumberThisTurn == 0 || when.NumberThisTurn == State.History.Count(e =>
                e.Type == happened.Type && e.PlayerId == happened.PlayerId && (when.Cards == null || e == happened || when.Cards.MatchesSnapshot(e.Snapshot, context)));
        }

        /// <summary>Whether something earlier this turn was also what an ability is about.</summary>
        private static bool IsSameKind(TriggerCondition when, CardInstance source, TriggerEvent earlier, TriggerEvent happened, EffectContext context)
        {
            if (earlier.Type != happened.Type || earlier.PlayerId != happened.PlayerId || earlier.IsAllDamage != happened.IsAllDamage) return false;
            if (when.Subject == TriggerSubject.Source && earlier.Card != source) return false;
            if (when.Subject == TriggerSubject.Attached && earlier.Card?.InstanceId != source.AttachedToId) return false;
            if (when.Subject == TriggerSubject.Matching && !when.Cards.MatchesSnapshot(earlier.Snapshot, context)) return false;
            return when.Fits?.Invoke(earlier, context) != false;
        }

        /// <summary>For "one or more": damage counts once for each player it is dealt to, counters once for each permanent or player, and everything else just once.</summary>
        /// <param name="ability">The ability, or the delayed trigger.</param>
        private static bool IsNewMoment(object ability, TriggerCondition when, CardInstance source, TriggerEvent happened) => happened.Moment == null ||
            source.UseOncePerTurn((ability, happened.Moment, happened.Type == TriggerType.CounterPlaced ? -1 - happened.Card.InstanceId : !when.IsOnceForAllPlayers &&
                (when.IsOncePerPlayer || happened.Type == TriggerType.DealsCombatDamage || happened.Type == TriggerType.DealsDamage || happened.Type == TriggerType.GetsCounters) ? happened.PlayerId : null));

        void IGameEffects.Report(TriggerEvent happened) => Trigger(happened);

        /// <summary>Takes mana out of a player's pool, and counts how much they have spent this turn.</summary>
        private void SpendMana(PlayerState player, IEnumerable<ManaUnit> payment)
        {
            var mana = payment.ToList();
            player.ManaPool.Spend(mana);
            if (mana.Count == 0) return;
            var before = State.History.Where(e => e.Type == TriggerType.SpendsMana && e.PlayerId == player.PlayerId).Sum(e => e.Amount);
            Trigger(new TriggerEvent(TriggerType.SpendsMana) { PlayerId = player.PlayerId, Amount = mana.Count, Total = before + mana.Count });
        }

        private void FireDelayedTriggers(TriggerEvent happened)
        {
            foreach (var delayed in State.DelayedTriggers.Where(d => IsReady(d, happened)).ToList())
            {
                if (!State.DelayedTriggers.Contains(delayed)) continue;
                if (!delayed.IsRepeated) State.DelayedTriggers.RemoveAll(d => d == delayed || (d.Shared != null && d.Shared == delayed.Shared));
                _guard.Count(nameof(GameLimits.TriggersPerTurn), _guard.Limits.TriggersPerTurn, DescribeSituation);
                State.PendingTriggers.Add(new PendingTrigger(delayed.Ability, delayed.Source, delayed.ControllerId, happened) { SourceSnapshot = delayed.SourceSnapshot, Memory = delayed.Memory });
            }
        }

        private bool IsReady(DelayedTrigger delayed, TriggerEvent happened)
        {
            var when = delayed.Ability.When;
            if (when.Type != happened.Type) return false;
            if (when.Player != Side.Any && (happened.PlayerId == delayed.ControllerId) != (when.Player == Side.You)) return false;
            if (when.OnlyToPlayers && happened.PlayerId == null) return false;
            if ((when.Type == TriggerType.DealsDamage || when.Type == TriggerType.DealsCombatDamage) && when.OnlyToPlayers == happened.IsAllDamage) return false;
            if (when.Type == TriggerType.IsDealtDamage && when.IsForEachSource == happened.IsAllDamage) return false;
            var context = new EffectContext(State, delayed.Source, delayed.ControllerId);
            if (when.Fits != null && !when.Fits(happened, context)) return false;
            return (when.Cards == null || (happened.Card != null && when.Cards.Matches(happened.Card, context))) && (!when.IsOncePerMoment || IsNewMoment(delayed, when, delayed.Source, happened));
        }

        void IGameEffects.AddDelayedTrigger(DelayedTrigger trigger) => State.DelayedTriggers.Add(trigger);

        void IGameEffects.AddReflexiveTrigger(DelayedTrigger trigger, TriggerEvent happened) => State.PendingTriggers.Add(
            new PendingTrigger(trigger.Ability, trigger.Source, trigger.ControllerId, happened) { SourceSnapshot = trigger.SourceSnapshot, Memory = trigger.Memory });

        void IGameEffects.ReportSearch(int playerId, int? libraryOwnerId)
        {
            // Every card that cares says "their library".
            if (libraryOwnerId == null || libraryOwnerId == playerId) Trigger(new TriggerEvent(TriggerType.SearchesLibrary) { PlayerId = playerId });
        }

        // For ninjutsu: a card on its way onto the battlefield, and whom it will be attacking.
        private (int CardId, GameTarget Target)? _entersAttacking;

        void IGameEffects.LetEnterAttacking(int? cardId, GameTarget target) => _entersAttacking = cardId is int id ? (id, target) : ((int, GameTarget)?)null;

        void IGameEffects.PutIntoAttack(int cardId, GameTarget target)
        {
            var card = State.GetCard(cardId);
            if (State.Combat == null || card.Zone != ZoneType.Battlefield || !card.IsCreature || card.ControllerId != State.ActivePlayerId) return;
            if (State.Combat.Attackers.Any(a => a.CardId == cardId) || !(ActionRules.GetDefendingPlayer(State, target) is int defender)) return;
            State.Combat.AddAttacker(new AttackingCreature(cardId, target, defender, IsPlaneswalker(target)), canStillBlock: State.Step <= TurnStep.DeclareAttackers);
            State.Touch();
        }

        void IGameEffects.RedirectAttack(int cardId, GameTarget target)
        {
            var attack = State.Combat?.Attackers.FirstOrDefault(a => a.CardId == cardId);
            if (attack == null || !(ActionRules.GetDefendingPlayer(State, target) is int defender) || defender == State.GetCard(cardId).ControllerId) return;
            State.Combat.Redirect(attack, target, defender, IsPlaneswalker(target), State.Step <= TurnStep.DeclareAttackers);
            State.Touch();
            WriteLog($"{State.GetCard(cardId).Name} now attacks {(target.CardId is int id ? State.GetCard(id).Name : State.GetPlayer(defender).Name)}.");
        }

        // It is blocking, but it never "blocked", so only what is about the attacker triggers (509.3a, 509.3c, 509.3d).
        void IGameEffects.PutIntoBlock(int cardId, int attackerId)
        {
            var card = State.GetCard(cardId);
            var attack = State.Combat?.Attackers.FirstOrDefault(a => a.CardId == attackerId);
            if (attack == null || attack.DefendingPlayerId != card.ControllerId || attack.HasLostTarget || card.Zone != ZoneType.Battlefield || !card.IsCreature || attack.BlockerIds.Contains(cardId)) return;
            var wasBlocked = attack.IsBlocked;
            attack.AddBlocker(cardId);
            State.Touch();
            WriteLog($"{card.Name} blocks {State.GetCard(attackerId).Name}.");
            Trigger(new TriggerEvent(TriggerType.IsBlockedBy) { Card = State.GetCard(attackerId), Source = card, PlayerId = card.ControllerId });
            if (!wasBlocked) Trigger(new TriggerEvent(TriggerType.BecomesBlocked) { Card = State.GetCard(attackerId), PlayerId = card.ControllerId });
        }

        // State-based actions take the player out of the game right after the effect.
        void IGameEffects.LoseGame(int playerId, string reason) => State.GetPlayer(playerId).ReasonToLose = State.GetPlayer(playerId).ReasonToLose ?? reason;

        void IGameEffects.WinGame(int playerId, string reason)
        {
            // 104.2b and 101.2: every card that keeps somebody in the game also says that the others can't win, so nobody loses then.
            var safe = State.LivingPlayers.FirstOrDefault(p => p.PlayerId != playerId && State.FindRules(RuleType.CannotLoseTheGame, p).Any());
            if (safe != null)
            {
                WriteLog($"{State.GetPlayer(playerId).Name} can't win the game now, because {safe.Name} can't lose it.");
                return;
            }
            foreach (var player in State.LivingPlayers.Where(p => p.PlayerId != playerId))
            {
                ((IGameEffects)this).LoseGame(player.PlayerId, reason);
                player.LosesToWinner = true;
            }
        }
    }
}

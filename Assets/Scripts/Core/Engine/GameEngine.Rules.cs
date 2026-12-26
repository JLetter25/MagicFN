using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // What resolved spells and abilities allow and forbid for a while, casting in the middle of an effect, and copies on the stack.
    public sealed partial class GameEngine
    {
        // ---------------------------------------------------------------- Changes that last for a while

        /// <param name="isOver">Gets the duration, whose effect it is, and the turn in which it started.</param>
        private void EndTemporaryRules(Func<Duration, int, int, bool> isOver)
        {
            State.PlayPermissions.RemoveAll(p => isOver(p.Duration, p.PlayerId, p.Turn));
            EndCopies(o => isOver(o.Lasts, o.PlayerId, 0));
            if (State.RuleEffects.RemoveAll(e => isOver(e.Duration, e.ControllerId, e.Turn)) > 0) State.Touch();
            EndEffects(e => isOver(e.Duration, e.ControllerId, e.Turn));
        }

        void IGameEffects.AddRule(CardInstance source, int controllerId, StaticAbility ability, Duration duration)
        {
            State.RuleEffects.Add(new RuleEffect(source, controllerId, ability, duration, State.TurnNumber));
            State.Touch();
        }

        void IGameEffects.AllowPlaying(PlayPermission permission)
        {
            permission.Turn = State.TurnNumber;
            State.PlayPermissions.Add(permission);
            if (State.TryGetCard(permission.CardId, out var card) && card.ZoneChangeCount == permission.ZoneChanges) card.ShowTo(permission.PlayerId);
        }

        private void UsePermission(PlayPermission permission)
        {
            if (permission.AlsoUses != null) UsePermission(permission.AlsoUses);
            permission.OnceFrom?.UseOncePerTurn(permission.OnceKey);
            // "You may play one of those cards": the permission for the others is gone.
            if (permission.OnceKey is PlayLimit limit && --limit.Left <= 0) State.PlayPermissions.RemoveAll(p => p.OnceKey == permission.OnceKey);
        }

        void IGameEffects.AddUpkeepSteps(int count, bool isAfterThisStep)
        {
            count = Math.Min(count, 100); // Enough for any game, and an end to a turn.
            if (isAfterThisStep) State.MoreUpkeeps += count;
            else State.ExtraPhases.InsertRange(0, Enumerable.Repeat(TurnStep.Upkeep, Math.Max(0, count)));
        }

        void IGameEffects.AddEndStep() => State.MoreEndSteps++;

        void IGameEffects.AddExtraPhases(params TurnStep[] phases) => State.ExtraPhases.InsertRange(0, phases);

        void IGameEffects.SkipNextUntap(int cardId)
        {
            if (State.TryGetCard(cardId, out var card) && card.Zone == ZoneType.Battlefield) card.SkipsNextUntap = true;
        }

        void IGameEffects.Exert(int cardId, int playerId)
        {
            if (!State.TryGetCard(cardId, out var card) || card.Zone != ZoneType.Battlefield) return;
            card.ExertedBy.Add(playerId);
            WriteLog($"{State.GetPlayer(playerId).Name} exerts {card.Name}, so it stays tapped in the next untap step.");
            Trigger(new TriggerEvent(TriggerType.Exerts) { Card = card, PlayerId = playerId });
        }

        void IGameEffects.SkipNextUntap(int playerId, Func<CardInstance, bool> which) => State.GetPlayer(playerId).StayTapped.Add(which);

        void IGameEffects.RemoveMaximumHandSize(int playerId) => State.GetPlayer(playerId).NoMaximumHandSizeSince = State.NextId++;

        void IGameEffects.CreateEmblem(int playerId, CardDefinition emblem, bool onlyThisTurn)
        {
            var card = CreateCard(playerId, emblem, ZoneType.Command);
            (card.IsEmblem, card.IsOnlyThisTurn) = (true, onlyThisTurn);
            State.Touch();
            WriteLog($"{State.GetPlayer(playerId).Name} {(onlyThisTurn ? "can use this until end of turn" : "gets an emblem")}: {emblem.OracleText}");
        }

        // ---------------------------------------------------------------- Casting while something resolves

        /// <summary>The ways in which an effect could let a player cast a card right now.</summary>
        private List<Announcement> FindWaysToCast(PlayerState player, CardInstance card, PlayPermission permission, CardFilter spells) => (permission.IsTransformed ? new[] { 1 } : card.PlayableFaces)
            .Where(i => i < Math.Max(1, card.Definition.CardFaces.Length) && !card.GetFace(i).IsLand)
            .Where(i => spells?.MatchesSpell(card, i, new EffectContext(State, card, player.PlayerId)) != false && ActionRules.FindCastingBan(State, player, card, i) == null)
            .SelectMany(i => ActionRules.GetWaysToCast(State, player, card, i, permission, tapsForMana: true)).Where(w => w.FindProblem() == null).ToList();

        bool IGameEffects.CanCast(int playerId, int cardId, PlayPermission permission, CardFilter spells) =>
            State.TryGetCard(cardId, out var card) && FindWaysToCast(State.GetPlayer(playerId), card, permission, spells).Count > 0;

        IEnumerable<ChoiceRequest> IGameEffects.Cast(int playerId, int cardId, PlayPermission permission, CardFilter spells, Outcome outcome)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost || !State.TryGetCard(cardId, out var card)) return Enumerable.Empty<ChoiceRequest>();
            return Cast(player, card, FindWaysToCast(player, card, permission, spells), null, outcome);
        }

        bool IGameEffects.CanPlayLand(int playerId, int cardId) => State.TryGetCard(cardId, out var card) && card.GetFace(0).IsLand && !State.FindRules(RuleType.CannotPlayLands, State.GetPlayer(playerId)).Any() &&
            State.ActivePlayerId == playerId && State.GetPlayer(playerId).LandPlaysRemaining > 0;

        IEnumerable<ChoiceRequest> IGameEffects.PlayLand(int playerId, int cardId)
        {
            var (player, card) = (State.GetPlayer(playerId), State.GetCard(cardId));
            var from = card.Zone;
            player.LandsPlayedThisTurn++;
            foreach (var request in EnterBattlefield(card, playerId, false, 0, text: $"{player.Name} plays {card.GetFace(0).Name}.")) yield return request;
            Trigger(new TriggerEvent(TriggerType.PlaysLand) { Card = card, PlayerId = playerId, CameFrom = AsSeenBy(playerId, card, from) });
        }

        void IGameEffects.ExileFaceDown(IReadOnlyList<int> cardIds, int? knownTo)
        {
            ((IGameEffects)this).MoveCards(cardIds, ZoneType.Exile);
            foreach (var card in cardIds.Select(State.GetCard).Where(c => c.Zone == ZoneType.Exile))
            {
                card.IsHidden = true;
                if (knownTo is int viewer) card.ShowTo(viewer);
            }
        }

        void IGameEffects.RemoveFromCombat(int cardId)
        {
            State.Combat?.Remove(cardId);
            State.Touch();
        }

        void IGameEffects.SetClassLevel(int cardId, int level)
        {
            var card = State.GetCard(cardId);
            card.ClassLevel = level;
            State.Touch();
            WriteLog($"{card.Name} is level {level} now.");
            Trigger(new TriggerEvent(TriggerType.ReachesLevel) { Card = card, PlayerId = card.ControllerId, Chapter = level });
        }

        // ---------------------------------------------------------------- Copies on the stack

        /// <summary>
        /// Copies a spell or ability with all choices that were made for it. The copy was not cast or activated.
        /// </summary>
        IEnumerable<ChoiceRequest> IGameEffects.CopyStackItem(StackItem original, int controllerId, bool mayChooseTargets, CopyChanges changes, GameTarget? onlyTarget)
        {
            if (State.GetPlayer(controllerId).HasLost) yield break;
            _guard.Count(nameof(GameLimits.TriggersPerTurn), _guard.Limits.TriggersPerTurn, DescribeSituation);
            var card = State.GetCard(original.SourceCardId);
            if (original.Kind == StackItemKind.Spell ? card.Face.Behavior.CannotBeCopied : original.Ability is ActivatedAbility { CannotBeCopied: true })
            {
                WriteLog($"{card.Name} can't be copied.");
                yield break;
            }
            var (targets, zoneChanges) = (original.Targets, original.TargetZoneChanges);
            if (onlyTarget is GameTarget aim)
            {
                if (!CouldOnlyTarget(original, controllerId, aim)) yield break;
                targets = targets.Select(t => t.IsNone ? t : aim).ToList();
                zoneChanges = targets.Select(t => t.CardId is int id ? State.GetCard(id).ZoneChangeCount : 0).ToList();
            }
            if (original.Kind == StackItemKind.Spell)
            {
                var spell = card;
                card = new CardInstance(State, State.NextId++, spell.Definition, controllerId, isCommander: false, isToken: true)
                {
                    Zone = ZoneType.Stack,
                    CurrentFaceIndex = spell.CurrentFaceIndex,
                    // A copy of a double-faced spell has both faces, and becomes a token that can transform (707.10g).
                    OwnFaces = spell.OwnFaces.With(changes),
                    SpellX = original.X,
                    ChosenType = spell.ChosenType
                };
                State.AddCard(card);
            }
            var copy = new StackItem(State.NextId++, original.Kind, controllerId, card, original.Ability)
            {
                IsCopy = true,
                Modes = original.Modes,
                X = original.X,
                Noted = original.Noted,
                CastingOption = original.CastingOption,
                GiftedPlayerId = original.GiftedPlayerId,
                Given = original.Given,
                Targets = targets,
                Shares = original.Shares,
                TargetSpecs = original.TargetSpecs,
                TargetZoneChanges = zoneChanges,
                Trigger = original.Trigger,
                SourceSnapshot = original.SourceSnapshot,
                Memory = original.Memory,
                PaidCards = original.PaidCards,
                TimesPaid = original.TimesPaid
            };
            if (mayChooseTargets)
            {
                foreach (var request in ChooseNewTargets(copy, controllerId)) yield return request;
            }
            State.MutableStack.Add(copy);
            State.Touch();
            WriteLog($"{State.GetPlayer(controllerId).Name} copies {copy.Describe()}{DescribeTargets(copy)}.");
            if (copy.Kind == StackItemKind.Spell) Trigger(new TriggerEvent(TriggerType.CopiesSpell) { Card = card, PlayerId = controllerId, Item = copy });
            TriggerTargets(copy);
        }

        bool IGameEffects.CouldOnlyTarget(StackItem item, int controllerId, GameTarget target) => CouldOnlyTarget(item, controllerId, target);

        private bool CouldOnlyTarget(StackItem item, int controllerId, GameTarget target)
        {
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId), controllerId);
            var specs = item.TargetSpecs.Where((_, i) => i < item.Targets.Count && !item.Targets[i].IsNone).ToList();
            return specs.Count > 0 && specs.All(s => Targeting.GetError(s, target, context) == null);
        }

        IEnumerable<ChoiceRequest> IGameEffects.ChooseNewTargets(StackItem item, int playerId, bool mustChange)
        {
            foreach (var request in ChooseNewTargets(item, playerId, mustChange)) yield return request;
            TriggerTargets(item);
        }

        void IGameEffects.ChangeTarget(StackItem item, GameTarget target)
        {
            var index = item.Targets.ToList().FindIndex(t => !t.IsNone);
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId));
            if (index < 0 || index >= item.TargetSpecs.Count || Targeting.GetError(item.TargetSpecs[index], target, context) != null) return;
            var (targets, changes) = (item.Targets.ToList(), item.TargetZoneChanges.ToList());
            targets[index] = target;
            changes[index] = target.CardId is int id ? State.GetCard(id).ZoneChangeCount : 0;
            (item.Targets, item.TargetZoneChanges) = (targets, changes);
            WriteLog($"{item.Name} now targets {State.NameOf(target)}.");
            TriggerTargets(item);
        }

        /// <summary>What decides whether something is a legal target of a spell or ability that is on the stack already.</summary>
        private EffectContext CreateTargetContext(StackItem item, CardInstance source, int? controllerId = null)
        {
            var context = new EffectContext(State, source, controllerId ?? item.ControllerId, item.SourceSnapshot) { AnnouncedX = item.X, AnnouncedTimes = () => item.TimesPaid, TargetsOf = item };
            // How a spell was cast can decide how many targets it has, as with "if it was kicked, instead choose any number of targets".
            if (item.Kind == StackItemKind.Spell) context.AnnouncedOption = () => item.CastingOption;
            item.Memory?.RestoreAmounts(context);
            context.Origin = item.Origin;
            context.Pay(item.PaidCards);
            return context;
        }

        /// <summary>Each target can stay as it is, even one that is not legal any more.</summary>
        private IEnumerable<ChoiceRequest> ChooseNewTargets(StackItem item, int playerId, bool mustChange = false)
        {
            var targets = item.Targets.ToList();
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId));
            for (var i = 0; i < targets.Count && i < item.TargetSpecs.Count; i++)
            {
                if (targets[i].IsNone) continue;
                var others = targets.Where((_, n) => n != i).ToList();
                context.Targets = targets.Skip(item.TargetSpecs[i].Start).ToList();
                var options = Targeting.GetLegalTargets(item.TargetSpecs[i], context, others).Where(t => t != targets[i]).Select(CreateTargetOption).ToList();
                if (options.Count == 0) continue;
                if (!mustChange) options.Insert(0, new ChoiceOption("Keep " + State.NameOf(targets[i])) { Target = targets[i] });
                var ask = new ChoiceRequest(ChoiceType.Target, playerId, $"{item.Name}: choose {item.TargetSpecs[i].Text}.", options, item.SourceCardId);
                yield return ask;
                targets[i] = ask.Answer.Target;
            }
            item.Targets = targets;
            item.TargetZoneChanges = targets.Select((t, i) => t.CardId is int id ? (t == item.Targets[i] && i < item.TargetZoneChanges.Count && item.TargetZoneChanges[i] != State.GetCard(id).ZoneChangeCount
                && Targeting.GetError(item.TargetSpecs[i], t, context) != null ? item.TargetZoneChanges[i] : State.GetCard(id).ZoneChangeCount) : 0).ToList();
        }
    }
}

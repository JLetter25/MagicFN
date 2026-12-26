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

        /// <param name="permission">What allows the player to play the card.</param>
        /// <param name="card">The land or the spell.</param>
        private void UsePermission(PlayPermission permission, CardInstance card)
        {
            if (permission.AlsoUses != null) UsePermission(permission.AlsoUses, card);
            if (permission.WhenPlayed is (TriggeredAbility ability, CardInstance source, int controllerId))
            {
                State.PendingTriggers.Add(new PendingTrigger(ability, source, controllerId, new TriggerEvent(ability.When.Type) { Card = card, PlayerId = permission.PlayerId }));
            }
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

        void IGameEffects.CreateEmblem(int playerId, CardDefinition emblem, bool onlyThisTurn, CardInstance of)
        {
            var card = CreateCard(playerId, emblem, ZoneType.Command);
            (card.IsEmblem, card.IsOnlyThisTurn) = (true, onlyThisTurn);
            if (of != null) card.EmblemOf = (of.InstanceId, of.ZoneChangeCount);
            State.Touch();
            WriteLog($"{State.GetPlayer(playerId).Name} {(onlyThisTurn ? "can use this until end of turn" : "gets an emblem")}: {emblem.OracleText}");
        }

        // ---------------------------------------------------------------- Casting while something resolves

        /// <summary>The ways in which an effect could let a player cast a card right now. Where the game cannot pay for any of them, the player may still be able to do it by hand (605.3a).</summary>
        private List<Announcement> FindWaysToCast(PlayerState player, CardInstance card, PlayPermission permission, CardFilter spells)
        {
            var all = (permission.IsTransformed ? new[] { 1 } : card.PlayableFaces)
                .Where(i => !card.GetFace(i).IsLand && !ActionRules.IsFusedElsewhere(player, card, i))
                .Where(i => spells?.MatchesSpell(card, i, new EffectContext(State, card, player.PlayerId)) != false && ActionRules.FindCastingBan(State, player, card, i) == null)
                .SelectMany(i => ActionRules.GetWaysToCast(State, player, card, i, permission, tapsForMana: true)).ToList();
            var possible = all.Where(w => w.FindProblem() == null).ToList();
            if (possible.Count > 0 || !ManaByHand.IsAvailable(State, player)) return possible;
            foreach (var way in all) way.IsByHand = true;
            return all.Where(w => w.FindProblem() == null).ToList();
        }

        IReadOnlyList<int> IGameEffects.FindSidesToCast(int playerId, int cardId, PlayPermission permission, CardFilter spells) =>
            State.TryGetCard(cardId, out var card) ? FindWaysToCast(State.GetPlayer(playerId), card, permission, spells).Select(w => w.FaceIndex).Distinct().ToList() : new List<int>();

        IEnumerable<ChoiceRequest> IGameEffects.Cast(int playerId, int cardId, PlayPermission permission, CardFilter spells, Outcome outcome)
        {
            var player = State.GetPlayer(playerId);
            if (player.HasLost || !State.TryGetCard(cardId, out var card)) return Enumerable.Empty<ChoiceRequest>();
            return Cast(player, card, FindWaysToCast(player, card, permission, spells), null, outcome);
        }

        IEnumerable<ChoiceRequest> IGameEffects.OfferLand(int playerId, int cardId, string asker, Outcome outcome)
        {
            var player = State.GetPlayer(playerId);
            if (!State.TryGetCard(cardId, out var card) || State.ActivePlayerId != playerId || player.LandPlaysRemaining <= 0 || State.FindRules(RuleType.CannotPlayLands, player).Any()) yield break;
            // Whoever plays a card with two faces chooses one that is a land (712.9).
            var faces = card.PlayableFaces.Where(i => card.GetFace(i).IsLand).ToList();
            if (faces.Count == 0) yield break;
            var options = faces.Select(i => new ChoiceOption("Play " + card.GetFace(i).Name, value: i + 1)).Append(new ChoiceOption("Don't play it"));
            var ask = new ChoiceRequest(ChoiceType.YesOrNo, playerId, $"{asker}: play {string.Join(" or ", faces.Select(i => card.GetFace(i).Name))}?", options, cardId);
            yield return ask;
            if (!ask.IsYes) yield break;
            var (face, from) = (ask.Value - 1, card.Zone);
            player.LandsPlayedThisTurn++;
            foreach (var request in EnterBattlefield(card, playerId, false, face, text: $"{player.Name} plays {card.GetFace(face).Name}.", isPlayed: true)) yield return request;
            Trigger(new TriggerEvent(TriggerType.PlaysLand) { Card = card, PlayerId = playerId, CameFrom = AsSeenBy(playerId, card, from) });
            outcome.IsSuccess = true;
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
                var (faceIndex, chosenType) = original.LastLooks ?? (spell.CurrentFaceIndex, spell.ChosenType);
                card = new CardInstance(State, State.NextId++, spell.Definition, controllerId, isCommander: false, isToken: true)
                {
                    Zone = ZoneType.Stack,
                    CurrentFaceIndex = faceIndex,
                    // A copy of a double-faced spell has both faces, and becomes a token that can transform (707.10g).
                    OwnFaces = spell.OwnFaces.With(changes),
                    SpellX = original.X,
                    ChosenType = chosenType
                };
                State.AddCard(card);
            }
            var copy = new StackItem(State.NextId++, original.Kind, controllerId, card, original.Ability)
            {
                IsCopy = true,
                Modes = original.Modes,
                ModeChooserId = original.ModeChooserId,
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
            // Whoever has left the game in the meantime gets no copy (800.4b).
            if (State.GetPlayer(controllerId).HasLost) yield break;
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
            var before = FindAims(item);
            foreach (var request in ChooseNewTargets(item, playerId, mustChange)) yield return request;
            TriggerTargets(item, before);
        }

        void IGameEffects.ChangeTarget(StackItem item, GameTarget target)
        {
            var index = item.Targets.ToList().FindIndex(t => !t.IsNone);
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId));
            if (index < 0 || index >= item.TargetSpecs.Count || Targeting.GetError(item.TargetSpecs[index], target, context) != null) return;
            var (before, targets) = (FindAims(item), item.Targets.ToList());
            targets[index] = target;
            SetTargets(item, targets);
            WriteLog($"{item.Name} now targets {State.NameOf(target)}.");
            TriggerTargets(item, before);
        }

        void IGameEffects.ReselectTargets(StackItem item, Func<GameTarget, bool> mayBe)
        {
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId));
            var (before, targets) = (FindAims(item), item.Targets.ToList());
            var isNew = new bool[targets.Count];
            for (var i = 0; i < targets.Count && i < item.TargetSpecs.Count; i++)
            {
                if (targets[i].IsNone) continue;
                // Those before it have been selected already, and those after it are about to be.
                var options = Targeting.GetLegalTargets(item.TargetSpecs[i], context, targets.Take(i).ToList()).Where(mayBe).ToList();
                if (options.Count == 0) continue;
                targets[i] = options[State.Random.Next(options.Count)];
                isNew[i] = true;
            }
            SetTargets(item, targets, i => !isNew[i]);
            WriteLog($"{item.Name}{(isNew.Any(n => n) ? " has new targets now:" : " keeps its targets:")}{DescribeTargets(item)}.");
            TriggerTargets(item, before);
        }

        /// <param name="item">What targets them.</param>
        /// <param name="targets">All of its targets.</param>
        /// <param name="isKept">Which of them stay the object that was chosen before, even if the card has moved since. Null for those that are the same.</param>
        private void SetTargets(StackItem item, IReadOnlyList<GameTarget> targets, Func<int, bool> isKept = null)
        {
            var (old, moves) = (item.Targets, item.TargetZoneChanges);
            item.TargetZoneChanges = targets.Select((t, i) => i < moves.Count && (isKept?.Invoke(i) ?? t == old[i]) ? moves[i] : t.CardId is int id ? State.GetCard(id).ZoneChangeCount : 0).ToList();
            item.Targets = targets;
        }

        void IGameEffects.GiveSpell(StackItem item, int playerId)
        {
            if (item.ControllerId == playerId || State.GetPlayer(playerId).HasLost || !State.Stack.Contains(item)) return;
            item.TakenBy.Add(playerId);
            LetCardFollow(item);
            WriteLog($"{State.GetPlayer(playerId).Name} gains control of {item.Name}.");
        }

        /// <summary>The card of a spell has the same controller as the spell.</summary>
        private void LetCardFollow(StackItem item)
        {
            if (item.Kind == StackItemKind.Spell) State.GetCard(item.SourceCardId).ControllerId = item.ControllerId;
            State.Touch();
        }

        /// <summary>What decides whether something is a legal target of a spell or ability that is on the stack already.</summary>
        private EffectContext CreateTargetContext(StackItem item, CardInstance source, int? controllerId = null)
        {
            var context = new EffectContext(State, source, controllerId ?? item.ControllerId, item.SourceSnapshot) { AnnouncedX = item.X, AnnouncedTimes = name => item.TimesPaid != null && item.TimesPaid.TryGetValue(name, out var times) ? times : 0, TargetsOf = item };
            // How a spell was cast can decide how many targets it has, as with "if it was kicked, instead choose any number of targets".
            if (item.Kind == StackItemKind.Spell) context.AnnouncedOption = () => item.CastingOption;
            item.Memory?.RestoreAmounts(context);
            context.Origin = item.Origin;
            context.ModeChooserId = item.ModeChooserId;
            context.Pay(item.PaidCards);
            return context;
        }

        /// <summary>
        /// Each target can stay as it is, even one that is not legal any more. Only the final set of targets has to fit together (115.7e), so two of
        /// them can also change places.
        /// </summary>
        private IEnumerable<ChoiceRequest> ChooseNewTargets(StackItem item, int playerId, bool mustChange = false)
        {
            var (old, specs) = (item.Targets, item.TargetSpecs);
            var count = Math.Min(old.Count, specs.Count);
            var context = CreateTargetContext(item, State.GetCard(item.SourceCardId));
            var chosen = new List<GameTarget>();
            for (var i = 0; i < count; i++)
            {
                var number = i;
                // For "two target creatures" it makes no difference which one is the first, unless something is divided among them. It does for "target creature" and "another target creature".
                bool IsSameAnyway(GameTarget target) => item.Shares.Count == 0 && specs[number].IsDistinct &&
                    Enumerable.Range(number + 1, count - number - 1).Any(n => old[n] == target && specs[n].Text == specs[number].Text && specs[n].Cards == specs[number].Cards && specs[n].Start == specs[number].Start);
                var options = old[i].IsNone ? new List<ChoiceOption>() : Targeting.GetLegalTargets(specs[i], context, chosen)
                    .Where(t => t != old[number] && !IsSameAnyway(t) && CanFinish(chosen.Append(t).ToList())).Select(CreateTargetOption).ToList();
                var isKept = options.Count == 0 || (!mustChange && CanKeep(chosen) && CanFinish(chosen.Append(old[i]).ToList()));
                if (options.Count > 0)
                {
                    if (isKept) options.Insert(0, new ChoiceOption("Keep " + State.NameOf(old[i])) { Target = old[i] });
                    var ask = new ChoiceRequest(ChoiceType.Target, playerId, $"{item.Name}: choose {specs[i].Describe(context)}.", options, item.SourceCardId);
                    yield return ask;
                    chosen.Add(ask.Answer.Target);
                }
                else chosen.Add(old[i]);
            }
            chosen.AddRange(old.Skip(count));
            // A card that has moved is another object. It is only a target again when it is a legal one.
            SetTargets(item, chosen, i =>
            {
                if (chosen[i] != old[i] || i >= count) return chosen[i] == old[i];
                context.Targets = chosen.Skip(specs[i].Start).ToList();
                return Targeting.GetError(specs[i], chosen[i], context) != null;
            });

            // A target can stay unless what was chosen before it does not go with it.
            bool CanKeep(List<GameTarget> before) => before.SequenceEqual(old.Take(before.Count)) || specs[before.Count].GoesWith(old[before.Count], before, context);

            bool CanFinish(List<GameTarget> before)
            {
                if (before.Count == count || before.SequenceEqual(old.Take(before.Count))) return true;
                var next = before.Count;
                if (old[next].IsNone) return CanFinish(before.Append(old[next]).ToList());
                if (CanKeep(before) && CanFinish(before.Append(old[next]).ToList())) return true;
                return Targeting.GetLegalTargets(specs[next], context, before).ToList().Any(t => CanFinish(before.Append(t).ToList()));
            }
        }
    }
}

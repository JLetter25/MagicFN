using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // The basic changes that card effects are made of.
    public sealed partial class GameEngine
    {
        /// <summary>Puts the top cards into the hand. What may happen instead of that was decided before, see <see cref="Draws"/>.</summary>
        private void DrawCards(PlayerState player, int count)
        {
            if (player.HasLost || count <= 0) return;
            if (State.Step != TurnStep.Setup) player.LastDrawTurn = State.TurnNumber;
            if (State.Step != TurnStep.Setup && (count > 1 || !IsFirstDrawInDrawStep(player))) player.LastFurtherDrawTurn = State.TurnNumber;
            var drawn = 0;
            for (; drawn < count; drawn++)
            {
                if (!State.CanDraw(player)) break;
                var card = player.Library.FirstOrDefault(c => !IsAwaitingMove(c));
                if (card == null)
                {
                    player.AttemptedDrawFromEmptyLibrary = true;
                    WriteLog($"{player.Name} cannot draw from an empty library.");
                    break;
                }
                _isDrawing = true;
                MoveCard(card, ZoneType.Hand);
                _isDrawing = false;
                card.DrawnOnTurn = State.TurnNumber;
                if (State.Step == TurnStep.Setup) continue;
                Raise(new CardDrawn(player.PlayerId));
                var isFirstThisTurn = !State.History.Any(e => e.Type == TriggerType.DrawsCard && e.PlayerId == player.PlayerId);
                Trigger(new TriggerEvent(TriggerType.DrawsCard) { PlayerId = player.PlayerId, Amount = 1, IsFirstInDrawStep = IsFirstDrawInDrawStep(player), Drawn = card });
                if (!isFirstThisTurn || card.Zone != ZoneType.Hand) continue;
                State.Miracles.AddRange(card.Effective.Triggers.Where(t => t.Zone == ZoneType.Hand).Select(t => (card, card.ZoneChangeCount, t, card)));
                var seen = new TriggerEvent(TriggerType.RevealsFirstDraw) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = player.PlayerId };
                foreach (var source in player.Battlefield.ToList())
                {
                    var looks = source.Effective;
                    State.Miracles.AddRange(looks.Triggers.Where((t, i) => IsTriggered(t, source, seen, looks.FindGrant(i))).Select(t => (card, card.ZoneChangeCount, t, source)));
                }
            }
            if (drawn > 0) WriteLog($"{player.Name} draws {(drawn == 1 ? "a card" : drawn + " cards")}.");
        }

        /// <summary>Miracle: the ability only triggers when the card is revealed as it is drawn, so nobody else has to know about it (702.94a).</summary>
        private void AskAboutMiracle()
        {
            var (card, count, _, source) = State.Miracles[0];
            var player = State.GetPlayer(card.OwnerId);
            if (card.Zone != ZoneType.Hand || card.ZoneChangeCount != count || player.HasLost)
            {
                State.Miracles.RemoveAt(0);
                return;
            }
            Ask(ChoiceType.Miracle, player, $"You have drawn {card.Name}. Reveal it{(source == card ? ", to cast it for its miracle cost" : $" for {source.Name}")}?", new[]
            {
                new ChoiceOption("Reveal it", value: 1), new ChoiceOption("Keep it hidden")
            }, card.InstanceId);
        }

        /// <param name="player">Who discards.</param>
        /// <param name="cards">What is discarded.</param>
        /// <param name="onTop">Those of them that go on top of the library, the last one last. Null for none.</param>
        /// <param name="isCost">Whether they are paid for something, which no effect can forbid any more.</param>
        private void DiscardCards(PlayerState player, IReadOnlyList<CardInstance> cards, IReadOnlyList<CardInstance> onTop = null, bool isCost = false)
        {
            var discarded = cards.Where(c => c.Zone == ZoneType.Hand && !c.HasLeftGame).ToList();
            if (discarded.Count == 0 || (!isCost && State.IsKeptFrom(player, "discard"))) return;
            // Nobody gets to see what goes on top of the library.
            var hidden = onTop == null ? new List<CardInstance>() : onTop.Where(discarded.Contains).ToList();
            WriteLog($"{player.Name} discards {string.Join(", ", discarded.Where(c => !hidden.Contains(c)).Select(c => c.Name).Concat(hidden.Count == 0 ? new string[0] : new[] { Wording.Count(hidden.Count, "card") }))}.");
            var doneBy = State.Resolving?.ControllerId;
            var move = new CardMove(discarded, ZoneType.Graveyard)
            {
                Cause = MoveCause.Discarded,
                WhenDone = () =>
                {
                    foreach (var card in discarded) Trigger(new TriggerEvent(TriggerType.Discards) { Card = card, PlayerId = player.PlayerId, Moment = discarded, DoneBy = doneBy, IsUnknown = hidden.Contains(card) });
                }
            };
            move.OnTop.AddRange(hidden);
            Begin(move);
        }

        /// <param name="cards">What is sacrificed, if that is possible.</param>
        /// <param name="isByEffect">Whether the spell or ability that resolves asks for it. Otherwise it is a cost, a rule, or an ability of what enters the battlefield.</param>
        private void SacrificeCards(IReadOnlyList<CardInstance> cards, bool isByEffect = false)
        {
            var sacrificed = cards.Where(c => c.Zone == ZoneType.Battlefield && !c.HasLeftGame && (isByEffect ? c.CanBeSacrificed : !c.HasKeyword(Keyword.CannotBeSacrificed))).ToList();
            foreach (var card in sacrificed)
            {
                WriteLog($"{State.GetPlayer(card.ControllerId).Name} sacrifices {card.Name}.");
                Trigger(new TriggerEvent(TriggerType.Sacrificed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId, Moment = sacrificed });
            }
            MoveTogether(sacrificed, ZoneType.Graveyard, cause: MoveCause.Sacrificed);
        }

        // Who does something that is not said by the spell or ability that resolves, if there is one: who pays, and whose creature deals damage.
        private int? _acting;

        /// <summary>Whose spell or ability is doing something right now, or whose turn it is when none is.</summary>
        private int ActingPlayerId => _acting ?? State.Resolving?.ControllerId ?? State.ActivePlayerId;

        private void DoAs(int playerId, Action action)
        {
            var before = _acting;
            _acting = playerId;
            try { action(); }
            finally { _acting = before; }
        }

        private void SetTapped(CardInstance card, bool isTapped)
        {
            if (card.IsTapped == isTapped || (!isTapped && card.HasKeyword(Keyword.CannotBecomeUntapped))) return;
            if (!isTapped && card.GetCounters(CounterType.Stun) > 0)
            {
                WriteLog($"{card.Name} loses a stun counter instead of untapping.");
                ChangeCounters(card, CounterType.Stun, -1);
                return;
            }
            card.IsTapped = isTapped;
            Raise(new CardTapped(card.InstanceId, isTapped));
            Trigger(new TriggerEvent(isTapped ? TriggerType.BecomesTapped : TriggerType.BecomesUntapped) { Card = card, PlayerId = card.ControllerId, DoneBy = ActingPlayerId, Moment = _tapping ?? State.Resolving ?? (State.Step == TurnStep.Untap ? (object)State.TurnNumber : null) });
        }

        /// <summary>For "whenever one or more creatures become tapped": what is tapped together while attacking or paying. The untap step is one moment too.</summary>
        private object _tapping;

        /// <param name="player">Whose life it is.</param>
        /// <param name="change">What is gained, or lost when it is negative.</param>
        /// <param name="isReplaced">For a loss that happens instead of another one, whose amount has been changed already.</param>
        private void ChangeLife(PlayerState player, int change, bool isReplaced = false)
        {
            if (change < 0 && _lostTogether != null && _rescued.Contains(player.PlayerId)) return;
            if (change > 0 && State.FindRules(RuleType.CannotGainLife, player).Any()) return;
            if (change > 0 && State.FindRules(RuleType.LosesInsteadOfGaining, player).Any()) change = -change;
            if (change != 0 && State.FindRules(RuleType.LifeCannotChange, player).Any()) return;
            if (change < 0 && State.FindRules(RuleType.CannotLoseLife, player).Any()) return;
            if (change > 0) change = ReplaceAmount(ReplacementType.GainLife, player.PlayerId, change);
            if (change < 0 && !isReplaced) change = -ReplaceAmount(ReplacementType.LoseLife, player.PlayerId, -change, wantsFew: true);
            if (change == 0 || player.HasLost) return;
            if (change < 0 && !isReplaced && player.Life + change <= 0)
            {
                // Of several, one that can transform is the best choice (616.1).
                foreach (var rescue in State.FindRules(RuleType.TransformsAtNoLife, player).OrderBy(r => ((IGameEffects)this).CanTransform(r.Source.InstanceId) ? 0 : 1).Take(1))
                {
                    Rescue(player, rescue);
                    return;
                }
            }
            player.Life = Numbers.Add(player.Life, change);
            State.Touch();
            Raise(new LifeChanged(player.PlayerId, change, player.Life), $"{player.Name} is at {player.Life} life.");
            if (change < 0 && _lostTogether != null)
            {
                _lostTogether.TryGetValue(player.PlayerId, out var already);
                _lostTogether[player.PlayerId] = already - change;
                return;
            }
            Trigger(new TriggerEvent(change > 0 ? TriggerType.GainLife : TriggerType.LoseLife) { PlayerId = player.PlayerId, Amount = Math.Abs(change), Moment = change < 0 ? State.Resolving : null });
        }

        /// <summary>What each player loses by damage that is dealt at the same time. For "whenever a player loses life" that is one loss.</summary>
        private Dictionary<int, int> _lostTogether;

        /// <summary>Whose loss by damage that is dealt at the same time was replaced as a whole.</summary>
        private readonly HashSet<int> _rescued = new HashSet<int>();

        /// <summary>The creature transforms, and the life total becomes the number. Without transforming the player loses the game.</summary>
        private void Rescue(PlayerState player, ActiveStatic rescue)
        {
            var turns = rescue.Source.TimesTurnedOver;
            ((IGameEffects)this).Transform(rescue.Source.InstanceId);
            var isTurned = rescue.Source.TimesTurnedOver != turns;
            // Damage that is dealt at the same time is one loss, so none of it counts, also not what came first.
            if (_lostTogether != null && _lostTogether.TryGetValue(player.PlayerId, out var already))
            {
                _lostTogether.Remove(player.PlayerId);
                player.Life += already;
            }
            ChangeLife(player, rescue.Ability.Rule.Number - player.Life, isReplaced: true);
            if (_lostTogether != null) _rescued.Add(player.PlayerId);
            if (!isTurned) ((IGameEffects)this).LoseGame(player.PlayerId, $"lost to {rescue.Source.Name}");
        }

        /// <summary>Losing life as a cost, for "whenever you pay life".</summary>
        private void PayLife(PlayerState player, int life)
        {
            if (life <= 0) return;
            ChangeLife(player, -life);
            Trigger(new TriggerEvent(TriggerType.PaysLife) { PlayerId = player.PlayerId, Amount = life });
        }

        bool IGameEffects.CanGetCounters(int cardId, string counterType) => !CannotGetCounters(State.GetCard(cardId), counterType);

        private bool CannotGetCounters(CardInstance card, string type) => CannotGetCounters(State, card, type);

        private static bool CannotGetCounters(GameState state, CardInstance card, string type) => state.FindRules(RuleType.CannotGetCounters).Any(r =>
            r.Ability.Rule.Cards != null && r.Fits(r.Ability.Rule.Cards, card) && (r.Ability.Rule.CounterType == null || r.Ability.Rule.CounterType == type));

        private bool CannotLoseCounters(CardInstance card, string type) => State.FindRules(RuleType.KeepsCounters).Any(r =>
            string.Equals(r.Ability.Rule.CounterType, type, StringComparison.OrdinalIgnoreCase) && r.Fits(r.Ability.Rule.Cards, card));

        /// <summary>
        /// Counters that no effect puts there, but a cost, damage or the start of a main phase. "If you would put" counts for them
        /// too, and "if an effect would put" does not (614.16).
        /// </summary>
        private void PutCounters(CardInstance card, string type, int amount, int doneBy) =>
            ChangeCounters(card, type, CountCounters(card, type, amount, doneBy, isByEffect: false), doneBy);

        /// <summary>What the events of counters have in common that are put somewhere at the same time, see <see cref="IGameEffects.PutTogether"/>.</summary>
        private object _putTogether;

        void IGameEffects.PutTogether(Action put) => PutTogether(new object(), put);

        private void PutTogether(object moment, Action put)
        {
            var outer = _putTogether;
            _putTogether = outer ?? moment;
            try { put(); }
            finally { _putTogether = outer; }
        }

        /// <summary>Adds or, with a negative amount, removes counters, exactly as many as given.</summary>
        private void ChangeCounters(CardInstance card, string type, int amount, int? doneBy = null)
        {
            if (amount > 0 && CannotGetCounters(card, type)) return;
            if (amount < 0 && CannotLoseCounters(card, type)) return;
            var before = card.GetCounters(type);
            card.AddCounters(type, amount);
            var after = card.GetCounters(type);
            if (after == before) return;
            Raise(new CountersChanged(card.InstanceId, type, after, after - before));

            if (after > before)
            {
                var isByEvolve = State.Resolving?.Ability is TriggeredAbility { IsEvolve: true } && State.Resolving.SourceCardId == card.InstanceId;
                Trigger(new TriggerEvent(TriggerType.CounterPlaced) { Card = card, PlayerId = card.ControllerId, Amount = after - before, CounterType = type, DoneBy = doneBy ?? ActingPlayerId, IsByEvolve = isByEvolve, Moment = _putTogether });
            }
            else
            {
                Trigger(new TriggerEvent(TriggerType.CounterRemoved) { Card = card, PlayerId = card.ControllerId, Amount = before - after, CounterType = type, DoneBy = ActingPlayerId });
            }
            if (type == CounterType.Lore)
            {
                for (var chapter = before + 1; chapter <= after; chapter++)
                {
                    Trigger(new TriggerEvent(TriggerType.ChapterReached) { Card = card, Chapter = chapter });
                    if (chapter == card.Face.Behavior.LastChapter) Trigger(new TriggerEvent(TriggerType.FinalChapterTriggers) { Card = card, PlayerId = card.ControllerId });
                }
            }
            if (type == CounterType.Defense && after == 0) Trigger(new TriggerEvent(TriggerType.Defeated) { Card = card });
        }

        private void AddPoison(PlayerState player, int amount)
        {
            amount = amount > 0 ? CountCounters(player, "poison", amount) : Math.Max(amount, -player.PoisonCounters);
            if (amount == 0) return;
            player.PoisonCounters = Numbers.Add(player.PoisonCounters, amount);
            WriteLog($"{player.Name} has {player.PoisonCounters} poison counters.");
            if (amount > 0) Trigger(new TriggerEvent(TriggerType.GetsCounters) { PlayerId = player.PlayerId, Amount = amount, CounterType = "poison", DoneBy = ActingPlayerId, Moment = _putTogether });
        }

        private static int ParseToxic(string keyword) =>
            keyword.StartsWith(Keyword.Toxic + " ", StringComparison.OrdinalIgnoreCase) && int.TryParse(keyword.Substring(Keyword.Toxic.Length + 1), out var n) ? n : 0;

        // ---------------------------------------------------------------- Control

        /// <summary>
        /// Moves permanents to whoever controls them now. The effect that started last decides; when it ends, the
        /// permanent goes back.
        /// </summary>
        private void UpdateControl()
        {
            var abandoned = new List<CardInstance>();
            // What has moved may end an effect that lasts "for as long as you control ~", and that may move something else.
            var hasMoved = true;
            for (var round = 0; hasMoved && round < 10; round++)
            {
                if (State.MutableContinuousEffects.RemoveAll(e => e.IsOver?.Invoke() == true) > 0) State.Touch();
                EndCopies(o => o.IsOver?.Invoke() == true);
                State.PlayPermissions.RemoveAll(p => p.IsOver?.Invoke() == true);
                if (State.RuleEffects.RemoveAll(r => r.IsOver?.Invoke() == true) > 0) State.Touch();
                hasMoved = false;
                abandoned.Clear();
                // Looked at before anything changes, because abilities of these permanents trigger for whoever controlled them until now.
                foreach (var card in State.Battlefield.ToList())
                {
                    var controllerId = FindController(card);
                    if (controllerId != card.ControllerId && !State.GetPlayer(controllerId).HasLost) Trigger(new TriggerEvent(TriggerType.ChangesControl) { Card = card, PlayerId = card.ControllerId, DoneBy = controllerId });
                }
                foreach (var card in State.Battlefield.ToList())
                {
                    var controllerId = FindController(card);
                    if (State.GetPlayer(controllerId).HasLost) abandoned.Add(card);
                    else if (controllerId != card.ControllerId)
                    {
                        MoveTo(card, controllerId);
                        hasMoved = true;
                    }
                }
                // An effect can also end while the permanent is phased out. Nobody notices that, and it comes back under the control of whoever has it then (702.26f).
                foreach (var card in FindPhasedOut())
                {
                    var controllerId = FindController(card);
                    if (State.GetPlayer(controllerId).HasLost) abandoned.Add(card);
                    else if (controllerId != card.ControllerId) (card.ControllerId, card.SummoningSickness) = (controllerId, true);
                }
            }
            // Nobody is left to take these back.
            if (abandoned.Count > 0) MoveTogether(abandoned, ZoneType.Exile);

            void MoveTo(CardInstance card, int controllerId)
            {
                // It is still an ability of whoever loses control.
                Trigger(new TriggerEvent(TriggerType.LosesControl) { Card = card, PlayerId = card.ControllerId });
                State.Combat?.Remove(card.InstanceId);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                State.GetPlayer(controllerId).MutableZone(ZoneType.Battlefield).Add(card);
                card.ControllerId = controllerId;
                card.SummoningSickness = true;
                card.HasSuspendHaste = false;
                State.Touch();
                ShowHiddenCards(card);
                Raise(new ControlChanged(card.InstanceId, controllerId), $"{State.GetPlayer(controllerId).Name} controls {card.Name}.");
            }
        }

        private int FindController(CardInstance card)
        {
            var controllerId = card.BaseControllerId;
            var timestamp = -1;
            foreach (var effect in State.ContinuousEffects.Where(e => e.NewControllerId != null && e.Affects(card)))
            {
                if (effect.Timestamp > timestamp && !State.GetPlayer(effect.NewControllerId.Value).HasLost)
                {
                    (controllerId, timestamp) = (effect.NewControllerId.Value, effect.Timestamp);
                }
            }
            // What has phased out together with it still counts then.
            var auras = card.Zone == ZoneType.PhasedOut ? FindPhasedOut().Where(c => c.Face.Behavior.Statics.Any(s => s.GrantsControl)) : State.FindStatics(s => s.GrantsControl).Select(s => s.Source);
            foreach (var source in auras.Where(a => a.AttachedToId == card.InstanceId))
            {
                if (source.Timestamp > timestamp && !State.GetPlayer(source.ControllerId).HasLost) (controllerId, timestamp) = (source.ControllerId, source.Timestamp);
            }
            return controllerId;
        }

        /// <summary>Ends effects whose time is up.</summary>
        private void EndEffects(Func<ContinuousEffect, bool> isOver)
        {
            if (State.MutableContinuousEffects.RemoveAll(e => isOver(e)) == 0) return;
            State.Touch();
            UpdateControl();
        }

        // ---------------------------------------------------------------- IGameEffects

        private List<CardInstance> FindCards(IReadOnlyList<int> ids) => ids.Select(State.GetCard).Where(c => !c.HasLeftGame).ToList();

        DealtDamage IGameEffects.DealDamage(int sourceCardId, GameTarget target, int amount) =>
            ((IGameEffects)this).DealDamage(sourceCardId, new[] { target }, amount);

        DealtDamage IGameEffects.DealDamage(int sourceCardId, IReadOnlyList<GameTarget> targets, int amount) =>
            ((IGameEffects)this).DealDamage(targets.Select(t => (sourceCardId, t, amount)).ToList());

        DealtDamage IGameEffects.DealDamage(int sourceCardId, IReadOnlyList<(GameTarget Target, int Amount)> hits) =>
            ((IGameEffects)this).DealDamage(hits.Select(h => (sourceCardId, h.Target, h.Amount)).ToList());

        DealtDamage IGameEffects.DealDamage(IReadOnlyList<(int SourceCardId, GameTarget Target, int Amount)> hits) =>
            DealDamage(hits.Select(h => (Source: State.GetCard(h.SourceCardId), h.Target, h.Amount)).Select(h => new DamagePart(h.Source, h.Target, h.Amount, FindLastKnown(h.Source))), isCombatDamage: false);

        /// <summary>
        /// The source of the ability that resolves, as it was on the battlefield, if it has left. Null when the card is still
        /// the object that the ability means.
        /// </summary>
        private CardSnapshot FindLastKnown(CardInstance source)
        {
            var then = State.Resolving?.SourceSnapshot?.CardId == source.InstanceId ? State.Resolving.SourceSnapshot
                : State.Resolving?.Trigger?.Snapshot?.CardId == source.InstanceId ? State.Resolving.Trigger.Snapshot : null;
            if (then == null || then.ZoneChangeCount == source.ZoneChangeCount) return null;
            // It may have changed between being used and leaving.
            return source.LastKnown?.ZoneChangeCount == then.ZoneChangeCount ? source.LastKnown : then;
        }

        void IGameEffects.ChangeLife(int playerId, int change) => ChangeLife(State.GetPlayer(playerId), change);
        void IGameEffects.PayLife(int playerId, int life) => PayLife(State.GetPlayer(playerId), life);

        void IGameEffects.DrawCards(int playerId, int count) => DrawCards(State.GetPlayer(playerId), count);
        int IGameEffects.CountDraws(int playerId, int count) => ReplaceAmount(ReplacementType.DrawSeveral, playerId, count);
        bool IGameEffects.IsFirstDrawInDrawStep(int playerId) => IsFirstDrawInDrawStep(State.GetPlayer(playerId));

        void IGameEffects.Discard(int playerId, IReadOnlyList<int> cardIds) => DiscardCards(State.GetPlayer(playerId), FindCards(cardIds));

        IEnumerable<ChoiceRequest> IGameEffects.DiscardByEffect(int playerId, IReadOnlyList<int> cardIds)
        {
            var (player, onTop) = (State.GetPlayer(playerId), new List<CardInstance>());
            var why = State.FindRules(RuleType.DiscardsOntoLibrary, player).FirstOrDefault(r => !r.Ability.Rule.OnlyByOpponents || (State.Resolving != null && State.Resolving.ControllerId != playerId));
            while (why.Source != null)
            {
                var options = FindCards(cardIds).Where(c => c.Zone == ZoneType.Hand && !onTop.Contains(c)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(playerId, $"{why.Source.Name}: put a card that you discard on top of your library instead of into your graveyard?", options, "Put {0} on top", "Discard the rest into your graveyard");
                yield return ask;
                if (ask.CardId == null) break;
                onTop.Add(State.GetCard(ask.CardId.Value));
            }
            DiscardCards(player, FindCards(cardIds), onTop);
        }

        /// <summary>
        /// While a mana ability happens whose amount was not known before: the mana that it makes, what that is like, and for whom it is. It
        /// only goes into the pool afterwards, together with what other cards do to it. Empty at any other time.
        /// </summary>
        private (List<ManaUnit> Mana, ManaUnit Like, int PlayerId) _making;

        void IGameEffects.AddMana(int playerId, ManaType[] mana, bool isKept, ManaRestriction restriction)
        {
            if (mana.Length == 0) return;
            if (_making.Mana != null && _making.PlayerId == playerId)
            {
                var like = _making.Like;
                _making.Mana.AddRange(mana.Select(type => like.As(type, restriction, isKept)));
                return;
            }
            var source = State.Resolving == null ? null : State.GetCard(State.Resolving.SourceCardId);
            foreach (var type in mana) State.GetPlayer(playerId).ManaPool.Add(new ManaUnit(type, source?.Effective.HasType("Snow") == true, restriction, isKept, from: source));
            Raise(new ManaAdded(playerId, null, mana));
        }

        void IGameEffects.AddCounters(int cardId, string counterType, int amount, int? byPlayerId)
        {
            var card = State.GetCard(cardId);
            if ((card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Exile) || card.HasLeftGame) return;
            DoAs(byPlayerId ?? ActingPlayerId, () =>
            {
                ChangeCounters(card, counterType, card.Zone == ZoneType.Battlefield ? CountCounters(card, counterType, amount, ActingPlayerId) : amount);
            });
        }

        int IGameEffects.MoveCounters(int fromId, int toId, string counterType, int count) => ((IGameEffects)this).MoveCounters(new[] { (fromId, toId, counterType, count) });

        int IGameEffects.MoveCounters(IReadOnlyList<(int FromId, int ToId, string CounterType, int Count)> moves)
        {
            IGameEffects game = this;
            var moved = new List<(int ToId, string CounterType, int Count)>();
            foreach (var (fromId, toId, type, wanted) in moves)
            {
                var (from, to) = (State.GetCard(fromId), State.GetCard(toId));
                var count = Math.Min(wanted, from.GetCounters(type));
                if (count <= 0 || from == to || from.Zone != ZoneType.Battlefield || to.Zone != ZoneType.Battlefield) continue;
                if (CannotGetCounters(to, type) || CannotLoseCounters(from, type)) continue;
                game.AddCounters(fromId, type, -count);
                moved.Add((toId, type, count));
            }
            game.PutTogether(() =>
            {
                foreach (var group in moved.GroupBy(m => (m.ToId, m.CounterType))) game.AddCounters(group.Key.ToId, group.Key.CounterType, group.Sum(m => m.Count));
            });
            return moved.Sum(m => m.Count);
        }

        void IGameEffects.TakeFromStack(int cardId, ZoneType destination)
        {
            var item = State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId);
            if (item != null) RemoveFromStack(item, isCountered: false, $"{item.Name} leaves the stack.", destination);
        }

        void IGameEffects.AttachToPlayer(int cardId, int playerId)
        {
            var (card, player) = (State.GetCard(cardId), State.GetPlayer(playerId));
            if (card.Zone != ZoneType.Battlefield || !card.IsAura || player.HasLost || player.IsProtectedFrom(card)) return;
            TakeOff(card);
            card.AttachedToPlayerId = playerId;
            card.Timestamp = State.NextId++;
            State.Touch();
            WriteLog($"{card.Name} is attached to {player.Name}.");
        }

        void IGameEffects.Unattach(int cardId)
        {
            TakeOff(State.GetCard(cardId));
            State.Touch();
        }

        void IGameEffects.AddPoison(int playerId, int amount) => AddPoison(State.GetPlayer(playerId), amount);

        void IGameEffects.MoveCard(int cardId, ZoneType destination, bool toLibraryBottom) =>
            ((IGameEffects)this).MoveCards(new[] { cardId }, destination, toLibraryBottom);

        void IGameEffects.PutIntoLibraries(IReadOnlyList<int> onTop, IReadOnlyList<int> onBottom) =>
            Begin(new CardMove(FindCards(onTop.Concat(onBottom).ToList()), ZoneType.Library) { Under = FindCards(onBottom) });

        void IGameEffects.PutBeneath(int cardId, int cardsAbove)
        {
            var spell = State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId);
            if (spell != null) RemoveFromStack(spell, isCountered: false, $"{spell.Name} leaves the stack.", ZoneType.Library, cardsAbove: cardsAbove);
            else Begin(new CardMove(FindCards(new[] { cardId }), ZoneType.Library) { CardsAbove = cardsAbove });
        }

        void IGameEffects.MoveCards(IReadOnlyList<int> cardIds, ZoneType destination, bool toLibraryBottom, bool isInOrder)
        {
            if (destination == ZoneType.Stack) throw new ArgumentException("Cards get onto the stack by being cast.", nameof(destination));
            Begin(new CardMove(FindCards(cardIds).Where(c => destination != ZoneType.Exile || c.CanBeExiled), destination) { ToBottom = toLibraryBottom, IsInOrder = isInOrder });
            // Whatever an ability of a permanent exiles is "exiled with" it (607.2a).
            if (destination == ZoneType.Exile && State.Resolving?.Kind == StackItemKind.Ability && State.Stack.Contains(State.Resolving)) ((IGameEffects)this).LinkExiledCards(State.Resolving, cardIds, false);
        }

        void IGameEffects.DeclineMadness(int cardId) => MoveTogether(FindCards(new[] { cardId }), ZoneType.Graveyard, cause: MoveCause.NotCast);

        IEnumerable<ChoiceRequest> IGameEffects.PutOntoBattlefield(int cardId, int controllerId, bool isTapped, int faceIndex)
        {
            if (!State.TryGetCard(cardId, out var card) || card.IsToken) yield break;
            foreach (var request in card.ExiledWith.Count == 0 ? EnterBattlefield(card, controllerId, isTapped, faceIndex) : EnterWithExiledParts(card, controllerId, isTapped)) yield return request;
            if (card.Zone == ZoneType.Battlefield) RememberPutOntoBattlefield(new[] { card });
        }

        /// <summary>For "the creature put onto the battlefield with ~", if an ability of a permanent does it that is still there.</summary>
        private void RememberPutOntoBattlefield(IEnumerable<CardInstance> cards)
        {
            if (!(State.Resolving?.SourceSnapshot is CardSnapshot source) || State.GetCard(source.CardId).ZoneChangeCount != source.ZoneChangeCount) return;
            State.GetCard(source.CardId).HasPutOntoBattlefield.AddRange(cards.Select(c => (c.InstanceId, c.ZoneChangeCount)));
        }

        Action<CardInstance> IGameEffects.AsItEnters { get; set; }
        Func<CardInstance, IEnumerable<(string Type, int Amount)>> IGameEffects.CountersForEntering { get; set; }
        Func<CardInstance, bool> IGameEffects.EntersTapped { get; set; }
        bool IGameEffects.IsEnteringWithoutAbilities { get; set; }
        TargetSpec IGameEffects.EntersEnchanting { get; set; }
        Func<CardInstance, CardInstance> IGameEffects.EntersAttachedTo { get; set; }

        IEnumerable<ChoiceRequest> IGameEffects.PutOntoBattlefieldTogether(IReadOnlyList<int> cardIds, Func<CardInstance, int> findController, bool isTapped)
        {
            var cards = FindCards(cardIds).Where(c => !c.IsToken).SelectMany(WithExiledParts).Distinct().ToList();
            return EnterTogether(cards, (card, entered) => EnterBattlefield(card, findController(card), isTapped, 0, entered: entered), RememberPutOntoBattlefield);
        }

        void IGameEffects.Destroy(IReadOnlyList<int> cardIds, bool canRegenerate) => DestroyCards(FindCards(cardIds), canRegenerate);

        void IGameEffects.Sacrifice(IReadOnlyList<int> cardIds, bool isByEffect) => SacrificeCards(FindCards(cardIds), isByEffect);

        void IGameEffects.CounterSpell(int cardId) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId));

        void IGameEffects.CounterAndExile(int cardId) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId), ZoneType.Exile);

        void IGameEffects.CounterInto(int cardId, ZoneType zone) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId), zone);

        void IGameEffects.CounterStackItem(int stackItemId) => Counter(State.Stack.FirstOrDefault(i => i.Id == stackItemId));

        void IGameEffects.LinkExiledCards(StackItem ability, IReadOnlyList<int> cardIds, bool isUntilSourceLeaves, Func<GameState, bool> isOver, bool isForController)
        {
            if (ability.SourceSnapshot == null) return; // A spell is gone afterwards, so nothing can ask what was exiled with it.
            foreach (var link in FindCards(cardIds).Where(c => c.Zone == ZoneType.Exile)
                .Select(c => new LinkedExile(ability.SourceSnapshot, c, isUntilSourceLeaves) { IsOver = isOver, Origin = ability.Origin, IsForController = isForController }).ToList())
            {
                var already = State.LinkedExiles.FindIndex(link.IsSameAs);
                if (already < 0) State.LinkedExiles.Add(link);
                else if (isUntilSourceLeaves || isOver != null || isForController) State.LinkedExiles[already] = link;
            }
            if (isForController && State.TryGetCard(ability.SourceSnapshot.CardId, out var source) && source.Zone == ZoneType.Battlefield) ShowHiddenCards(source);
        }

        /// <summary>Lets whoever controls a permanent look at what it hides. Those who have controlled it before may still do that (406.3).</summary>
        private void ShowHiddenCards(CardInstance permanent)
        {
            foreach (var link in State.LinkedExiles.Where(l => l.IsForController && l.SourceId == permanent.InstanceId && l.SourceZoneChanges == permanent.ZoneChangeCount))
            {
                link.Find(State)?.ShowTo(permanent.ControllerId);
            }
        }

        void IGameEffects.ArrangeLibraryTop(int playerId, IReadOnlyList<int> cardIds)
        {
            var library = State.GetPlayer(playerId).MutableZone(ZoneType.Library);
            var cards = FindCards(cardIds).Where(library.Contains).ToList();
            library.RemoveAll(cards.Contains);
            library.InsertRange(0, cards);
            State.Touch();
        }

        void IGameEffects.SetTapped(int cardId, bool isTapped, int? byPlayerId)
        {
            if (State.TryGetCard(cardId, out var card) && card.Zone == ZoneType.Battlefield) DoAs(byPlayerId ?? ActingPlayerId, () => SetTapped(card, isTapped));
        }

        void IGameEffects.Attach(int cardId, int toCardId) => Attach(State.GetCard(cardId), State.GetCard(toCardId));

        void IGameEffects.AddContinuousEffect(ContinuousEffect effect)
        {
            if (effect.IsEmpty) return;
            effect.Timestamp = State.NextId++;
            effect.Turn = State.TurnNumber;
            effect.SourceCardId = effect.SourceCardId ?? State.Resolving?.SourceCardId;
            foreach (var card in State.Battlefield.Where(effect.Affects))
            {
                foreach (var keyword in effect.Change.Keywords.Where(card.Effective.CannotHave)) effect.LeaveOut(card, keyword);
            }
            State.MutableContinuousEffects.RemoveAll(effect.Repeats);
            State.MutableContinuousEffects.Add(effect);
            State.Touch();
            if (effect.NewControllerId != null) UpdateControl();
        }

        void IGameEffects.SkipNext(int playerId, TurnStep? step, int count)
        {
            var player = State.GetPlayer(playerId);
            if (step == null) player.TurnsToSkip += count;
            else player.StepsToSkip.AddRange(Enumerable.Repeat(step.Value, count));
        }

        /// <summary>In the order of rule 725.1. State-based actions are checked next, and then <see cref="GoToCleanup"/> goes on.</summary>
        void IGameEffects.EndTurn()
        {
            WriteLog("The turn ends.");
            ExileStack();
            State.Combat = null;
            State.ExtraPhases.Clear();
            State.StepAfterExtraPhases = null;
            (State.MoreUpkeeps, State.MoreEndSteps, State.IsLoneUpkeep) = (0, 0, false);
            State.IsTurnEnding = true;
            State.Touch();
        }

        void IGameEffects.EmptyMana(int playerId)
        {
            State.GetPlayer(playerId).ManaPool.EndStep(true, true, _ => null);
            State.Touch();
        }

        /// <summary>Does what ending a turn and ending a combat phase have in common. (725.1a and b)</summary>
        private void ExileStack()
        {
            State.PendingTriggers.Clear();
            foreach (var item in State.Stack.ToList())
            {
                var card = State.GetCard(item.SourceCardId);
                if (item.Kind == StackItemKind.Spell && card.Zone == ZoneType.Stack)
                {
                    if (card.IsToken) RemoveCopy(card);
                    else MoveCard(card, ZoneType.Exile);
                }
                TakeOffStack(item);
            }
        }

        /// <summary>Outside of a combat phase nothing happens. (725.2)</summary>
        void IGameEffects.EndCombat()
        {
            if (State.Step < TurnStep.BeginningOfCombat || State.Step > TurnStep.EndOfCombat) return;
            WriteLog("The combat phase ends.");
            ExileStack();
            State.Combat = null;
            State.IsCombatEnding = true;
            State.Touch();
        }

        /// <summary>Goes on after the combat phase, without its end of combat step, so nothing triggers there.</summary>
        private void LeaveCombat()
        {
            State.IsCombatEnding = false;
            EndStep(isEndOfTurn: false, isEndOfCombat: true);
            EnterNextPhase(TurnStep.PostcombatMain);
        }

        private void GoToCleanup()
        {
            State.IsTurnEnding = false;
            EndStep(isEndOfTurn: true, isEndOfCombat: true);
            EnterStep(TurnStep.Cleanup);
        }

        void IGameEffects.AddExtraTurn(int playerId, Action<ExtraTurn> asItBegins)
        {
            State.MutableExtraTurns.Add(new ExtraTurn(playerId, asItBegins));
            WriteLog($"{State.GetPlayer(playerId).Name} takes an extra turn after this one.");
        }

        void IGameEffects.ControlNextTurn(int playerId, TurnControl control)
        {
            State.GetPlayer(playerId).TurnControls.Add(control);
            var when = $"{State.GetPlayer(playerId).Name}'s next {(control.IsOnlyForCombat ? "combat" : "turn")}";
            WriteLog($"{State.GetPlayer(control.ControllerId).Name} makes the decisions during {when}.");
        }

        void IGameEffects.Shuffle(int playerId) => Shuffle(State.GetPlayer(playerId));

        bool IGameEffects.CanTransform(int cardId)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame || !CanTurnOver(card) || State.FindRules(RuleType.CannotTransform).Any(r => r.Fits(r.Ability.Rule.Cards, card))) return false;
            // An ability only turns its own permanent over if that has not happened since the ability went on the stack, and a delayed one if not since it was made (701.27g).
            var then = State.Resolving?.Kind == StackItemKind.Ability && State.Resolving.SourceCardId == cardId ? State.Resolving.SourceSnapshot : null;
            if (then != null && then.ZoneChangeCount == card.ZoneChangeCount && then.TimesTurnedOver != card.TimesTurnedOver) return false;
            return !card.HasKeyword(Keyword.Daybound) && !card.HasKeyword(Keyword.Nightbound); // Only day and night turn these over.
        }

        void IGameEffects.Transform(int cardId)
        {
            if (((IGameEffects)this).CanTransform(cardId)) TurnOver(State.GetCard(cardId));
        }

        void IGameEffects.Flip(int cardId)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.IsFlipped) return;
            var before = card.Name;
            // A copy of a flip card is flipped as well, and stays that whatever it becomes later (710.4).
            card.IsFlipped = true;
            if (card.MergedCards.Count > 0) ChangeParts(card, (face, _) => Flip(face, true));
            if (card.Name != before) WriteLog($"{before} is flipped and is {card.Name} now.");
        }

        /// <summary>
        /// Both kinds of double-faced cards can transform (712.3), but not into an instant or a sorcery (701.27e). One that is a copy of
        /// something else turns over like any other, and goes on being that copy (701.27c). So does a token that copies such a card (707.8a).
        /// </summary>
        private static bool CanTurnOver(CardInstance card)
        {
            if (card.MergedCards.Count > 0) return !card.IsFaceDown && (HasPartToTurnOver(card, 0) || HasPartToTurnOver(card, 1));
            return card.CurrentFaceIndex <= 1 && card.IsDoubleFaced && card.GetFace(1 - card.CurrentFaceIndex).IsPermanent;
        }

        private void TurnOver(CardInstance card)
        {
            if (!CanTurnOver(card)) return;
            var before = card.Name;
            if (card.MergedCards.Count > 0) TurnPartsOver(card);
            if (card.IsDoubleFaced) card.CurrentFaceIndex = 1 - card.CurrentFaceIndex;
            card.TimesTurnedOver++;
            card.Timestamp = State.NextId++;
            Raise(new CardTransformed(card.InstanceId, card.CurrentFaceIndex), $"{before} transforms into {card.Name}.");
            Trigger(new TriggerEvent(TriggerType.Transforms) { Card = card, PlayerId = card.ControllerId });
        }

        void IGameEffects.Write(string text) => WriteLog(text);

        void IGameEffects.Show(GameEvent happened, string text) => Raise(happened, text);
    }
}

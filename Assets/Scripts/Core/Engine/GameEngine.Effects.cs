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
        private void DrawCards(PlayerState player, int count)
        {
            if (player.HasLost || count <= 0) return;
            count = State.Step == TurnStep.Setup ? count : ReplaceAmount(ReplacementType.Draw, player.PlayerId, null, count);
            var drawn = 0;
            for (; drawn < count; drawn++)
            {
                var limits = State.Step == TurnStep.Setup ? null : State.FindRules(RuleType.DrawLimit, player).Select(r => r.Ability.Rule.Number).ToList();
                if (limits?.Count > 0 && State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == player.PlayerId) >= limits.Min()) break;
                var card = player.Library.FirstOrDefault(c => !IsAwaitingMove(c));
                if (card == null)
                {
                    player.AttemptedDrawFromEmptyLibrary = true;
                    WriteLog($"{player.Name} cannot draw from an empty library.");
                    break;
                }
                MoveOrAsk(new[] { card }, ZoneType.Hand, toBottom: false);
                if (State.Step != TurnStep.Setup) Trigger(new TriggerEvent(TriggerType.DrawsCard) { PlayerId = player.PlayerId, Amount = 1, IsFirstInDrawStep = IsFirstDrawInDrawStep(player) });
            }
            if (drawn > 0) WriteLog($"{player.Name} draws {(drawn == 1 ? "a card" : drawn + " cards")}.");
        }

        private void DiscardCards(PlayerState player, IReadOnlyList<CardInstance> cards)
        {
            var discarded = cards.Where(c => c.Zone == ZoneType.Hand && !c.HasLeftGame).ToList();
            if (discarded.Count == 0) return;
            WriteLog($"{player.Name} discards {string.Join(", ", discarded.Select(c => c.Name))}.");
            MoveTogether(discarded, ZoneType.Graveyard);
            foreach (var card in discarded) Trigger(new TriggerEvent(TriggerType.Discards) { Card = card, PlayerId = player.PlayerId, Moment = discarded });
        }

        private void SacrificeCards(IReadOnlyList<CardInstance> cards)
        {
            var sacrificed = cards.Where(c => c.Zone == ZoneType.Battlefield && !c.HasLeftGame).ToList();
            foreach (var card in sacrificed)
            {
                WriteLog($"{State.GetPlayer(card.ControllerId).Name} sacrifices {card.Name}.");
                Trigger(new TriggerEvent(TriggerType.Sacrificed) { Card = card, Snapshot = new CardSnapshot(card), PlayerId = card.ControllerId, Moment = sacrificed });
            }
            MoveTogether(sacrificed, ZoneType.Graveyard);
        }

        private void DestroyCards(IReadOnlyList<CardInstance> cards)
        {
            var destroyed = cards.Where(c => c.Zone == ZoneType.Battlefield && !c.HasLeftGame && !c.HasKeyword(Keyword.Indestructible)).ToList();
            foreach (var card in destroyed) WriteLog($"{card.Name} is destroyed.");
            MoveTogether(destroyed, ZoneType.Graveyard);
        }

        private void SetTapped(CardInstance card, bool isTapped)
        {
            if (card.IsTapped == isTapped) return;
            if (!isTapped && card.GetCounters(CounterType.Stun) > 0)
            {
                ChangeCounters(card, CounterType.Stun, -1);
                return;
            }
            card.IsTapped = isTapped;
            Raise(new CardTapped(card.InstanceId, isTapped));
            if (isTapped) Trigger(new TriggerEvent(TriggerType.BecomesTapped) { Card = card, PlayerId = card.ControllerId });
        }

        private void ChangeLife(PlayerState player, int change)
        {
            if (change > 0 && State.FindRules(RuleType.CannotGainLife, player).Any()) return;
            if (change != 0 && State.FindRules(RuleType.LifeCannotChange, player).Any()) return;
            if (change > 0) change = ReplaceAmount(ReplacementType.GainLife, player.PlayerId, null, change);
            if (change == 0 || player.HasLost) return;
            player.Life += change;
            State.Touch();
            Raise(new LifeChanged(player.PlayerId, change, player.Life), $"{player.Name} is at {player.Life} life.");
            Trigger(new TriggerEvent(change > 0 ? TriggerType.GainLife : TriggerType.LoseLife) { PlayerId = player.PlayerId, Amount = Math.Abs(change) });
        }

        /// <summary>Adds or, with a negative amount, removes counters, exactly as many as given.</summary>
        private void ChangeCounters(CardInstance card, string type, int amount)
        {
            var before = card.GetCounters(type);
            card.AddCounters(type, amount);
            var after = card.GetCounters(type);
            if (after == before) return;
            Raise(new CountersChanged(card.InstanceId, type, after));

            if (after > before)
            {
                Trigger(new TriggerEvent(TriggerType.CounterPlaced) { Card = card, PlayerId = card.ControllerId, Amount = after - before, CounterType = type });
            }
            if (type == CounterType.Lore)
            {
                for (var chapter = before + 1; chapter <= after; chapter++)
                {
                    Trigger(new TriggerEvent(TriggerType.ChapterReached) { Card = card, Chapter = chapter });
                }
            }
            if (type == CounterType.Defense && after == 0) Trigger(new TriggerEvent(TriggerType.Defeated) { Card = card });
        }

        /// <summary>What permanents and earlier effects make of damage: less, more, or none at all.</summary>
        private int ChangeDamage(CardInstance source, GameTarget target, int amount, bool isCombatDamage)
        {
            var harmedCard = target.CardId is int id ? State.GetCard(id) : null;
            var harmed = State.GetPlayer(target.PlayerId ?? harmedCard.ControllerId);
            var rules = State.FindRules(RuleType.Damage).Where(r =>
            {
                var rule = r.Ability.Rule;
                if ((rule.OnlyCombat && !isCombatDamage) || (rule.OnlyNoncombat && isCombatDamage)) return false;
                if ((rule.OnlyToPlayers && harmedCard != null) || (rule.OnlyToPermanents && harmedCard == null)) return false;
                if (!r.IsAbout(State.GetPlayer(source.ControllerId)) || !RuleChange.IsAbout(rule.Harmed, r.ControllerId, harmed.PlayerId)) return false;
                if (rule.HarmedCards != null && (harmedCard == null || !r.Fits(rule.HarmedCards, harmedCard))) return false;
                return r.Fits(rule.Cards, source);
            }).ToList();
            if (rules.Any(r => r.Ability.Rule.Prevents))
            {
                WriteLog($"The damage from {source.Name} is prevented.");
                return 0;
            }
            // Whoever is dealt the damage may choose the order, and adding last is best for them.
            foreach (var rule in rules) amount *= rule.Ability.Rule.Times;
            return amount + rules.Sum(r => r.Ability.Rule.Number);
        }

        private void DealDamage(CardInstance source, GameTarget target, int amount, bool isCombatDamage, object moment = null)
        {
            if (amount <= 0 || (target.CardId is int harmedCardId && (!State.TryGetCard(harmedCardId, out var victim) || victim.Zone != ZoneType.Battlefield))) return;
            if (target.PlayerId is int harmedPlayerId && State.GetPlayer(harmedPlayerId).HasLost) return;
            amount = ChangeDamage(source, target, amount, isCombatDamage);
            if (amount <= 0) return;
            if (target.PlayerId is int playerId)
            {
                var player = State.GetPlayer(playerId);
                if (player.IsProtectedFrom(source))
                {
                    WriteLog($"{player.Name} has protection from {source.Name}.");
                    return;
                }
                Raise(new DamageDealt(source.InstanceId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {player.Name}.");
                if (isCombatDamage && source.IsCommander) player.AddCommanderDamage(source.InstanceId, amount);

                var poison = isCombatDamage ? source.Effective.Keywords.Sum(ParseToxic) : 0;
                if (source.HasKeyword(Keyword.Infect)) poison += amount;
                else ChangeLife(player, -amount);
                if (poison > 0) AddPoison(player, poison);
            }
            else
            {
                if (!State.TryGetCard(target.CardId.Value, out var card) || card.Zone != ZoneType.Battlefield) return;
                if (card.IsProtectedFrom(source))
                {
                    WriteLog($"{card.Name} has protection from {source.Name}.");
                    return;
                }
                Raise(new DamageDealt(source.InstanceId, target, amount, isCombatDamage), $"{source.Name} deals {amount} damage to {card.Name}.");
                // Looked up first, because removing the last loyalty counter does not change what it was.
                var (isPlaneswalker, isBattle) = (card.IsPlaneswalker, card.IsBattle);
                if (card.IsCreature)
                {
                    if (source.HasKeyword(Keyword.Infect) || source.HasKeyword(Keyword.Wither)) ChangeCounters(card, CounterType.MinusOneMinusOne, amount);
                    else card.DamageMarked += amount;
                    if (source.HasKeyword(Keyword.Deathtouch)) card.HasDeathtouchDamage = true;
                }
                if (isPlaneswalker) ChangeCounters(card, CounterType.Loyalty, -amount);
                if (isBattle) ChangeCounters(card, CounterType.Defense, -amount);
            }

            // Lifelink is part of the damage itself and does not use the stack.
            if (source.HasKeyword(Keyword.Lifelink)) ChangeLife(State.GetPlayer(source.ControllerId), amount);
            Trigger(new TriggerEvent(TriggerType.DealsDamage) { Card = source, PlayerId = target.PlayerId, Amount = amount, Moment = moment });
            if (target.CardId is int harmedId) Trigger(new TriggerEvent(TriggerType.IsDealtDamage) { Card = State.GetCard(harmedId), PlayerId = State.GetCard(harmedId).ControllerId, Amount = amount, Moment = moment });
            var isToBattle = target.CardId is int damagedId && State.GetCard(damagedId).IsBattle;
            if (isCombatDamage) Trigger(new TriggerEvent(TriggerType.DealsCombatDamage) { Card = source, PlayerId = target.PlayerId, Amount = amount, IsToBattle = isToBattle, Moment = moment });
        }

        private void AddPoison(PlayerState player, int amount)
        {
            player.PoisonCounters += amount;
            WriteLog($"{player.Name} has {player.PoisonCounters} poison counters.");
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
            foreach (var card in State.Battlefield.ToList())
            {
                var controllerId = FindController(card);
                if (controllerId == card.ControllerId) continue;
                State.Combat?.Remove(card.InstanceId);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                State.GetPlayer(controllerId).MutableZone(ZoneType.Battlefield).Add(card);
                card.ControllerId = controllerId;
                card.SummoningSickness = true;
                State.Touch();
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
            foreach (var (source, _) in State.FindStatics(s => s.GrantsControl).Where(s => s.Source.AttachedToId == card.InstanceId))
            {
                if (source.Timestamp > timestamp) (controllerId, timestamp) = (source.ControllerId, source.Timestamp);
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

        void IGameEffects.DealDamage(int sourceCardId, GameTarget target, int amount) =>
            DealDamage(State.GetCard(sourceCardId), target, amount, isCombatDamage: false);

        void IGameEffects.ChangeLife(int playerId, int change) => ChangeLife(State.GetPlayer(playerId), change);

        void IGameEffects.DrawCards(int playerId, int count) => DrawCards(State.GetPlayer(playerId), count);

        void IGameEffects.Discard(int playerId, IReadOnlyList<int> cardIds) => DiscardCards(State.GetPlayer(playerId), FindCards(cardIds));

        void IGameEffects.AddMana(int playerId, params ManaType[] mana)
        {
            foreach (var type in mana) State.GetPlayer(playerId).ManaPool.Add(type);
            if (mana.Length > 0) Raise(new ManaAdded(playerId, null, mana));
        }

        void IGameEffects.AddCounters(int cardId, string counterType, int amount)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame) return;
            if (amount > 0) amount = ReplaceAmount(ReplacementType.PlaceCounters, card.ControllerId, card, amount, counterType);
            ChangeCounters(card, counterType, amount);
        }

        void IGameEffects.AddPoison(int playerId, int amount) => AddPoison(State.GetPlayer(playerId), amount);

        void IGameEffects.MoveCard(int cardId, ZoneType destination, bool toLibraryBottom) =>
            ((IGameEffects)this).MoveCards(new[] { cardId }, destination, toLibraryBottom);

        void IGameEffects.MoveCards(IReadOnlyList<int> cardIds, ZoneType destination, bool toLibraryBottom)
        {
            if (destination == ZoneType.Stack) throw new ArgumentException("Cards get onto the stack by being cast.", nameof(destination));
            MoveOrAsk(FindCards(cardIds), destination, toLibraryBottom);
        }

        IEnumerable<ChoiceRequest> IGameEffects.PutOntoBattlefield(int cardId, int controllerId, bool isTapped, int faceIndex) =>
            State.TryGetCard(cardId, out var card) && !card.IsToken
                ? EnterBattlefield(card, controllerId, isTapped, faceIndex)
                : Enumerable.Empty<ChoiceRequest>();

        void IGameEffects.Destroy(IReadOnlyList<int> cardIds) => DestroyCards(FindCards(cardIds));

        void IGameEffects.Sacrifice(IReadOnlyList<int> cardIds) => SacrificeCards(FindCards(cardIds));

        void IGameEffects.CounterSpell(int cardId) =>
            Counter(State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == cardId));

        void IGameEffects.CounterStackItem(int stackItemId) => Counter(State.Stack.FirstOrDefault(i => i.Id == stackItemId));

        IReadOnlyList<int> IGameEffects.CreateTokens(int playerId, CardDefinition token, int count, bool isTapped) =>
            CreateTokens(State.GetPlayer(playerId), token, count, isTapped).Select(c => c.InstanceId).ToList();

        IEnumerable<ChoiceRequest> IGameEffects.CreateTokenCopies(int playerId, CardSnapshot original, int count, bool isTapped, CopyChanges changes, List<int> created) =>
            CreateTokenCopies(State.GetPlayer(playerId), original, count, isTapped, changes, created);

        void IGameEffects.LinkExiledCards(StackItem ability, IReadOnlyList<int> cardIds, bool isUntilSourceLeaves) =>
            State.LinkedExiles.AddRange(FindCards(cardIds).Where(c => c.Zone == ZoneType.Exile).Select(c => new LinkedExile(ability.SourceSnapshot, c, isUntilSourceLeaves)));

        void IGameEffects.ArrangeLibraryTop(int playerId, IReadOnlyList<int> cardIds)
        {
            var library = State.GetPlayer(playerId).MutableZone(ZoneType.Library);
            var cards = FindCards(cardIds).Where(library.Contains).ToList();
            library.RemoveAll(cards.Contains);
            library.InsertRange(0, cards);
            State.Touch();
        }

        void IGameEffects.SetTapped(int cardId, bool isTapped)
        {
            if (State.TryGetCard(cardId, out var card) && card.Zone == ZoneType.Battlefield) SetTapped(card, isTapped);
        }

        void IGameEffects.Attach(int cardId, int toCardId) => Attach(State.GetCard(cardId), State.GetCard(toCardId));

        void IGameEffects.AddContinuousEffect(ContinuousEffect effect)
        {
            if (effect.IsEmpty) return;
            effect.Timestamp = State.NextId++;
            effect.Turn = State.TurnNumber;
            State.MutableContinuousEffects.Add(effect);
            State.Touch();
            if (effect.NewControllerId != null) UpdateControl();
        }

        void IGameEffects.AddExtraTurn(int playerId)
        {
            State.MutableExtraTurns.Add(playerId);
            WriteLog($"{State.GetPlayer(playerId).Name} takes an extra turn after this one.");
        }

        void IGameEffects.Shuffle(int playerId) => Shuffle(State.GetPlayer(playerId));

        void IGameEffects.Transform(int cardId)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame || card.CopiedFace != null || card.Definition.Layout != "transform") return;
            var before = card.Name;
            card.CurrentFaceIndex = 1 - card.CurrentFaceIndex;
            Raise(new CardTransformed(card.InstanceId, card.CurrentFaceIndex), $"{before} transforms into {card.Name}.");
        }

        void IGameEffects.Write(string text) => WriteLog(text);
    }
}

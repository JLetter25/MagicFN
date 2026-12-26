using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Moving cards between zones, and permanents that enter the battlefield.
    public sealed partial class GameEngine
    {
        /// <summary>Adds a new card to the game. Tests also use it to set up positions.</summary>
        internal CardInstance CreateCard(int ownerId, CardDefinition definition, ZoneType zone, bool isCommander = false, bool isToken = false)
        {
            var card = new CardInstance(State, State.NextId++, definition, ownerId, isCommander, isToken);
            State.AddCard(card);
            PutIntoZone(card, zone, toBottom: true, faceIndex: 0, controllerId: ownerId);
            if (zone == ZoneType.Battlefield && !isToken) GivePrintedCounters(card);
            return card;
        }

        /// <summary>For permanents that tests put onto the battlefield without the event of entering it.</summary>
        private void GivePrintedCounters(CardInstance card)
        {
            foreach (var (type, amount) in FindPrintedCounters(card)) card.AddCounters(type, CountOnEntering(card, type, amount));
        }

        /// <summary>Moves a card right away. Commander replacement is the business of the caller.</summary>
        internal void MoveCard(CardInstance card, ZoneType destination, bool toBottom = false, int faceIndex = 0,
            int? controllerId = null, string text = null)
        {
            if (text != null) WriteLog(text);
            MoveTogether(new[] { card }, destination, toBottom, faceIndex, controllerId);
            if (card.Zone == ZoneType.Battlefield) GivePrintedCounters(card);
        }

        /// <summary>
        /// Moves cards at the same moment. Abilities that trigger when permanents leave look back in time, so they
        /// are found while everything is still in place, and see each other.
        /// </summary>
        private void MoveTogether(IReadOnlyList<CardInstance> cards, ZoneType destination, bool toBottom = false, int faceIndex = 0, int? controllerId = null, object moment = null,
            IReadOnlyList<CardInstance> toLibrary = null, IReadOnlyList<CardInstance> onBottom = null, MoveCause cause = MoveCause.Other)
        {
            moment = moment ?? new object();
            if (toLibrary == null && destination == ZoneType.Graveyard && cards.Any(MayGoToLibrary))
            {
                State.HeldMoves.Add(new HeldMove(cards, moment, cause));
                return;
            }
            bool GoesUnder(CardInstance c) => destination == ZoneType.Graveyard && c.Zone == ZoneType.Stack && !c.IsExiledFromStack && c.Ends.Any(e => !e.OnlyAsItResolves && e.Zone == ZoneType.Library);
            var under = cards.Where(GoesUnder).ToList();
            // A token that has left the battlefield stays where it is until it ceases to exist (111.8).
            var moves = cards.Where(c => !c.HasLeftGame && !State.StrayTokens.Contains(c)).Select(c => (Card: c, To: toLibrary?.Contains(c) == true || under.Contains(c) ? ZoneType.Library : ReplaceDestination(c, destination)))
                .OrderBy(m => toLibrary == null ? -1 : toLibrary.ToList().IndexOf(m.Card)).ToList();
            foreach (var (card, to) in moves)
            {
                if (card.Zone != ZoneType.Battlefield || to == ZoneType.Battlefield) continue;
                var snapshot = card.LastKnown = new CardSnapshot(card)
                {
                    Attachments = card.FindAttachments().ToList(), AttachedIds = State.Battlefield.Where(o => o.AttachedToId == card.InstanceId).Select(o => o.InstanceId).ToList()
                };
                if (card.AttachedToId is int hostId && State.TryGetCard(hostId, out var host) && host.Zone == ZoneType.Battlefield) snapshot.Host = (host, host.ZoneChangeCount);
                if (to == ZoneType.Graveyard) Trigger(new TriggerEvent(TriggerType.Dies) { Card = card, Snapshot = snapshot, PlayerId = card.ControllerId, Moment = moment });
                Trigger(new TriggerEvent(TriggerType.LeavesBattlefield) { IsDeath = to == ZoneType.Graveyard, MovesTo = to, Card = card, Snapshot = snapshot, PlayerId = card.ControllerId, Moment = moment, CrafterId = _crafterId });
                EndLinkedExiles(card);
            }
            // "Instead exile it with a void counter on it": found while whatever says so is still there.
            var marks = moves.Where(m => destination == ZoneType.Graveyard && m.To == ZoneType.Exile).Select(m => (m.Card, Type: FindExileInstead(m.Card).Select(r => r.CounterType).FirstOrDefault(t => t != null))).Where(m => m.Type != null).ToList();
            var causes = moves.Where(m => destination == ZoneType.Graveyard && m.To == ZoneType.Exile).Select(m => (m.Card, By: FindExileSource(m.Card), Was: new CardSnapshot(m.Card))).Where(m => m.By.Source != null).ToList();
            var intoGraveyards = destination == ZoneType.Graveyard && moves.Sum(m => 1 + m.Card.MergedCards.Count) > 1 ? moves.SelectMany(m => m.Card.MergedCards.Append(m.Card)).ToList() : null;
            foreach (var (card, to) in moves) Relocate(card, to, toBottom || under.Contains(card) || onBottom?.Contains(card) == true, faceIndex, controllerId ?? card.OwnerId, moment: moment, cause: cause);
            if (intoGraveyards != null) LetOwnersArrange(intoGraveyards, ZoneType.Graveyard, false);
            foreach (var (card, type) in marks.Where(m => m.Card.Zone == ZoneType.Exile && !m.Card.IsToken)) card.AddCounters(type, 1);
            foreach (var (card, by, was) in causes)
            {
                FinishExileInstead(card, by);
                by.Effect.ExilesFor?.Invoke(this, by.Source, was);
            }
            // "Shuffle it into its owner's library instead."
            foreach (var ownerId in moves.Where(m => destination == ZoneType.Graveyard && m.To == ZoneType.Library && toLibrary?.Contains(m.Card) != true && !under.Contains(m.Card)).Select(m => m.Card.OwnerId).Distinct()) Shuffle(State.GetPlayer(ownerId));
            foreach (var (card, _) in moves.Where(m => m.To == ZoneType.Battlefield)) AnnounceEntering(card, moment);
        }

        // ---------------------------------------------------------------- On top of a library instead of into a graveyard

        /// <summary>"If this permanent would be put into a graveyard, you may put it on top of its owner's library instead."</summary>
        private bool MayGoToLibrary(CardInstance card) => card.Zone == ZoneType.Battlefield && !card.HasLeftGame && !card.IsExiledWhenLeaving &&
            card.Effective.Statics.Any(s => s.Replacement?.Type == ReplacementType.MayGoToLibrary && s.Condition?.IsMet(new EffectContext(State, card, card.ControllerId)) != false);

        /// <summary>Asks about one card after the other. Each one goes on top of those before it, so the player also decides about their order.</summary>
        private void AskAboutHeldMove()
        {
            var held = State.HeldMoves[0];
            var cards = held.Cards.Where(c => c.Card.ZoneChangeCount == c.ZoneChangeCount && !c.Card.HasLeftGame).Select(c => c.Card).ToList();
            var open = cards.Where(c => MayGoToLibrary(c) && !held.ToLibrary.Contains(c) && !held.Done.Contains(c.ControllerId) && !State.GetPlayer(c.ControllerId).HasLost).ToList();
            var player = State.TurnOrderFrom(State.ActivePlayerId).FirstOrDefault(p => open.Any(c => c.ControllerId == p.PlayerId));
            if (player == null)
            {
                State.HeldMoves.RemoveAt(0);
                foreach (var card in held.ToLibrary.Where(cards.Contains)) WriteLog($"{card.Name} goes on top of {State.GetPlayer(card.OwnerId).Name}'s library instead of into the graveyard.");
                MoveTogether(cards, ZoneType.Graveyard, moment: held.Moment, toLibrary: held.ToLibrary, cause: held.Cause);
                return;
            }
            var own = open.Where(c => c.ControllerId == player.PlayerId).ToList();
            var isOne = own.Count == 1 && held.ToLibrary.Count == 0;
            Ask(ChoiceType.LibraryInstead, player, isOne ? $"{own[0].Name} would go to the graveyard. Put it on top of its owner's library instead?" : "These would go to the graveyard. Which one goes on top of its owner's library next?",
                own.Select(c => new ChoiceOption(c.OwnerId == player.PlayerId ? $"Put {c.Name} on top of your library" : $"Put {c.Name} on top of {State.GetPlayer(c.OwnerId).Name}'s library", c.InstanceId))
                    .Append(new ChoiceOption(isOne ? "Let it go to the graveyard" : "Let the rest go to the graveyard")), isOne ? own[0].InstanceId : (int?)null);
        }

        // ---------------------------------------------------------------- Phasing

        void IGameEffects.PhaseOut(IReadOnlyList<int> cardIds, CardInstance until, bool returnsTapped)
        {
            var leaving = FindCards(cardIds).Where(c => c.Zone == ZoneType.Battlefield).ToList();
            var moment = new object();
            if (until != null) State.LinkedPhases.AddRange(leaving.Select(c => (c, until, until.ZoneChangeCount, returnsTapped)));
            // What is attached to them goes along, and so does what is attached to that.
            for (var i = 0; i < leaving.Count; i++) leaving.AddRange(State.Battlefield.Where(c => c.AttachedToId == leaving[i].InstanceId && !leaving.Contains(c)).ToList());
            foreach (var card in leaving)
            {
                State.Combat?.Remove(card.InstanceId);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                State.GetPlayer(card.OwnerId).MutableZone(ZoneType.PhasedOut).Add(card);
                card.Zone = ZoneType.PhasedOut;
            }
            State.Touch();
            if (leaving.Count > 0) WriteLog($"{string.Join(", ", leaving.Select(c => c.Name))} {(leaving.Count == 1 ? "phases" : "phase")} out.");
            foreach (var card in leaving) Trigger(new TriggerEvent(TriggerType.PhasesOut) { Card = card, PlayerId = card.ControllerId, Moment = moment });
        }

        /// <summary>Without the cards of players who have left the game, who took them along (702.26k).</summary>
        private List<CardInstance> FindPhasedOut() => State.Cards.Where(c => c.Zone == ZoneType.PhasedOut && !c.HasLeftGame).ToList();

        /// <summary>Nothing enters the battlefield by this, so no ability triggers and no counters are lost.</summary>
        private void PhaseIn(PlayerState player)
        {
            var away = FindPhasedOut();
            // What is attached to something comes back together with it, whoever controls it.
            PhaseIn(away, away.Where(c => c.ControllerId == player.PlayerId && !away.Any(host => host.InstanceId == c.AttachedToId) && State.LinkedPhases.All(l => l.Card != c)).ToList());
        }

        private void PhaseIn(IReadOnlyList<CardInstance> away, List<CardInstance> returning)
        {
            for (var i = 0; i < returning.Count; i++) returning.AddRange(away.Where(c => c.AttachedToId == returning[i].InstanceId && !returning.Contains(c)).ToList());
            foreach (var card in returning)
            {
                State.GetPlayer(card.OwnerId).MutableZone(ZoneType.PhasedOut).Remove(card);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Add(card);
                card.Zone = ZoneType.Battlefield;
                // The copy of its spell was gone in the meantime (723.3c).
                if (card.IsPrepared) AddPreparedCopy(card);
            }
            if (returning.Count == 0) return;
            State.Touch();
            WriteLog($"{string.Join(", ", returning.Select(c => c.Name))} {(returning.Count == 1 ? "phases" : "phase")} in.");
        }

        // ---------------------------------------------------------------- Becoming a copy

        void IGameEffects.BecomeCopy(int cardId, CardCharacteristics face, Duration lasts, int playerId, Func<bool> isOver)
        {
            var card = State.GetCard(cardId);
            if (card.Zone != ZoneType.Battlefield) return;
            WriteLog($"{card.Name} becomes a copy of {face.Name}.");
            var before = card.CopiedFace;
            card.CopiedFace = face;
            card.ForgetUses(face.Behavior);
            if (lasts == Duration.Permanent && isOver == null) return;
            // "Until the next end step" is about the next one of anybody, which is this turn's as long as it has not begun.
            if (lasts == Duration.UntilYourNextEndStep) playerId = State.TurnOrderFrom(State.ActivePlayerId).Skip(State.Step < TurnStep.EndStep ? 0 : 1).FirstOrDefault()?.PlayerId ?? State.ActivePlayerId;
            State.CopiesForAWhile.Add(new CopyForAWhile(card, before, lasts, playerId) { IsOver = isOver });
        }

        /// <summary>Ends copies that were only for a while, the last one first. A permanent that became a copy of something else since then stays that.</summary>
        private void EndCopies(Func<CopyForAWhile, bool> isOver)
        {
            var copies = State.CopiesForAWhile;
            foreach (var copy in copies.Where(o => o.IsGone || isOver(o)).Reverse().ToList())
            {
                var later = copies.Skip(copies.IndexOf(copy) + 1).FirstOrDefault(o => o.Card == copy.Card);
                copies.Remove(copy);
                if (copy.IsGone) continue;
                if (later == null && copy.Card.CopiedFace == copy.Face) copy.Card.CopiedFace = copy.Before;
                else if (later?.Before == copy.Face) later.Before = copy.Before;
            }
        }

        private void Relocate(CardInstance card, ZoneType destination, bool toBottom, int faceIndex, int controllerId, CardCharacteristics copiedFace = null, object moment = null, MoveCause cause = MoveCause.Other)
        {
            var from = card.Zone;
            var before = new CardSnapshot(card) { Cause = cause };
            State.Moves.Add((before, from, destination));
            var snapshot = from == ZoneType.Graveyard && destination != ZoneType.Graveyard ? before : null;
            RevealFaceDown(card, destination);
            var parts = card.MergedCards.ToList();
            // What a card says about its counters must be there in the zone that it leaves.
            var hasLostAbilities = card.Face.Behavior.KeepsCounters && card.Effective.HasLostAbilities;
            RemoveFromZone(card);
            var kept = destination != ZoneType.Hand && destination != ZoneType.Library && !card.IsFaceDown && card.Face.Behavior.KeepsCounters && !hasLostAbilities ? card.Counters.ToList() : null;
            card.ResetForZoneChange();
            foreach (var counters in kept ?? new List<KeyValuePair<string, int>>()) card.AddCounters(counters.Key, counters.Value);
            card.ZoneChangeCount++;
            card.CameFrom = card.IsToken ? (ZoneType?)null : from;
            card.CopiedFace = copiedFace;
            PutIntoZone(card, destination, toBottom, faceIndex, controllerId);
            card.AwaitsCommandZoneChoice = card.IsCommander && (destination == ZoneType.Graveyard || destination == ZoneType.Exile);
            // Tokens only ever enter the battlefield when they are created.
            if (card.IsToken && destination == ZoneType.Battlefield) Raise(new TokenCreated(card.InstanceId, controllerId));
            else Raise(new CardMoved(card.InstanceId, card.OwnerId, from, destination));
            if (snapshot != null) Trigger(new TriggerEvent(TriggerType.LeavesGraveyard) { Card = card, Snapshot = snapshot, PlayerId = card.OwnerId, Moment = moment });
            if (destination == ZoneType.Exile && !card.IsToken) Trigger(new TriggerEvent(TriggerType.PutIntoExile) { Card = card, PlayerId = card.OwnerId, Moment = moment ?? State.Resolving, CameFrom = from });
            if (destination == ZoneType.Graveyard && !card.IsToken) Trigger(new TriggerEvent(TriggerType.PutIntoGraveyard) { Card = card, PlayerId = card.OwnerId, Moment = moment, CameFrom = from, IsFromBattlefield = from == ZoneType.Battlefield || from == ZoneType.Merged });
            // All cards of a merged permanent go where it goes (731.3).
            foreach (var part in parts) Relocate(part, destination, toBottom, 0, part.OwnerId, moment: moment);
            if (destination == ZoneType.Exile) card.ExiledWith = parts.Where(p => !p.IsToken).Select(p => (p, p.ZoneChangeCount)).ToList();
        }

        /// <summary>Cards that were exiled until this permanent leaves will return.</summary>
        private void EndLinkedExiles(CardInstance source)
        {
            bool IsOver(LinkedExile link) => link.IsUntilSourceLeaves && link.SourceId == source.InstanceId && link.SourceZoneChanges == source.ZoneChangeCount;
            State.CardsToReturn.AddRange(State.LinkedExiles.Where(IsOver));
            State.LinkedExiles.RemoveAll(IsOver);
            // "Phases out until this leaves the battlefield"
            var links = State.LinkedPhases.Where(l => l.Until == source && l.ZoneChanges == source.ZoneChangeCount).ToList();
            if (links.Count == 0) return;
            State.LinkedPhases.RemoveAll(links.Contains);
            foreach (var link in links.Where(l => l.ReturnsTapped)) link.Card.IsTapped = true;
            var away = FindPhasedOut();
            PhaseIn(away, links.Select(l => l.Card).Where(away.Contains).ToList());
        }

        private bool HasCardsToReturn()
        {
            // "Exile target creature until an opponent becomes the monarch." Whoever has to be asked first may have changed that.
            foreach (var link in State.LinkedExiles.Where(l => l.IsOver != null).ToList())
            {
                if (!link.IsOver(State)) continue;
                State.LinkedExiles.Remove(link);
                State.CardsToReturn.Add(link);
            }
            return State.CardsToReturn.Count > 0;
        }

        /// <summary>One owner at a time, because the others still get their cards when that player leaves the game.</summary>
        private IEnumerable<ChoiceRequest> ReturnNextExiledCards()
        {
            var ownerId = State.GetCard(State.CardsToReturn[0].CardId).OwnerId;
            bool IsNext(LinkedExile link) => State.GetCard(link.CardId).OwnerId == ownerId;
            var cards = State.CardsToReturn.Where(IsNext).Select(l => l.Find(State)).Where(c => c != null && !c.IsToken).SelectMany(WithExiledParts).Distinct().ToList();
            State.CardsToReturn.RemoveAll(IsNext);
            // They return to where they were (610.3), which for a card from a hand or a graveyard is not the battlefield.
            foreach (var card in cards.Where(c => c.CameFrom == ZoneType.Hand || c.CameFrom == ZoneType.Graveyard).ToList())
            {
                cards.Remove(card);
                MoveCard(card, card.CameFrom.Value);
            }
            foreach (var request in ReturnToBattlefield(cards)) yield return request;
        }

        IEnumerable<ChoiceRequest> IGameEffects.ReturnExiledCards()
        {
            if (!HasCardsToReturn()) yield break;
            var game = (IGameEffects)this;
            // What an effect says about something else that it puts onto the battlefield is not about these.
            var before = (game.AsItEnters, game.IsEnteringWithoutAbilities, game.EntersEnchanting);
            (game.AsItEnters, game.IsEnteringWithoutAbilities, game.EntersEnchanting) = (null, false, null);
            while (HasCardsToReturn())
            {
                foreach (var request in ReturnNextExiledCards()) yield return request;
            }
            (game.AsItEnters, game.IsEnteringWithoutAbilities, game.EntersEnchanting) = before;
        }

        private IEnumerable<ChoiceRequest> ReturnToBattlefield(IReadOnlyList<CardInstance> cards)
        {
            var entered = new List<CardInstance>();
            foreach (var card in cards)
            {
                foreach (var request in EnterBattlefield(card, card.OwnerId, false, 0, text: $"{card.Name} returns to the battlefield.", entered: entered)) yield return request;
            }
            foreach (var card in entered) AnnounceEntering(card, entered);
        }

        /// <summary>For "exile it instead of putting it into a graveyard".</summary>
        private ZoneType ReplaceDestination(CardInstance card, ZoneType destination)
        {
            if (card.IsExiledFromStack && card.Zone == ZoneType.Stack) return ZoneType.Exile;
            if (card.Zone == ZoneType.Battlefield && card.IsExiledWhenLeaving && destination != ZoneType.Battlefield) return ZoneType.Exile;
            if (destination != ZoneType.Graveyard) return destination;
            if (card.Zone == ZoneType.Stack && card.Ends.Any(e => !e.OnlyAsItResolves && e.Zone == ZoneType.Exile)) return ZoneType.Exile;
            if (card.Zone == ZoneType.Battlefield && (card.IsExiledIfDying || card.GetCounters(CounterType.Finality) > 0)) return ZoneType.Exile;
            if (FindExileInstead(card).Any()) return ZoneType.Exile;
            var behavior = (card.Zone == ZoneType.Battlefield ? card.Face : card.GetFace(0)).Behavior;
            if (behavior.ExiledInsteadOfGraveyard || (behavior.ExiledInsteadOfDying && card.Zone == ZoneType.Battlefield && card.IsCreature)) return ZoneType.Exile;
            return behavior.ShufflesInsteadOfGraveyard ? ZoneType.Library : destination;
        }

        private IEnumerable<ReplacementEffect> FindExileInstead(CardInstance card) =>
            FindReplacements(ReplacementType.ExileInsteadOfGraveyard, card.OwnerId, card).Where(r => (!card.IsToken || !r.OnlyCards) && (!r.OnlyFromBattlefield || card.Zone == ZoneType.Battlefield));

        /// <summary>The permanent whose ability exiles a card instead, for "exiled with" and what else that ability does.</summary>
        private (CardInstance Source, int ControllerId, ReplacementEffect Effect, CardSnapshot Before) FindExileSource(CardInstance card)
        {
            var all = FindExileInstead(card).ToList();
            var found = State.FindStatics(s => s.Replacement?.Type == ReplacementType.ExileInsteadOfGraveyard).FirstOrDefault(s => all.Contains(s.Ability.Replacement));
            return found.Source == null ? default : (found.Source, found.ControllerId, found.Ability.Replacement, new CardSnapshot(found.Source));
        }

        private void FinishExileInstead(CardInstance card, (CardInstance Source, int ControllerId, ReplacementEffect Effect, CardSnapshot Before) by)
        {
            if (card.Zone == ZoneType.Exile && !card.IsToken) State.LinkedExiles.Add(new LinkedExile(by.Before, card, false));
            if (card.Zone == ZoneType.Exile) by.Effect.AfterExile?.Invoke(this, card);
            if (by.Effect.AlsoCreates != null) ((IGameEffects)this).CreateTokens(by.ControllerId, by.Effect.AlsoCreates(new EffectContext(State, by.Source, by.ControllerId, by.Before)), 1, false);
            if (by.Effect.AlsoGainsLife > 0) ((IGameEffects)this).ChangeLife(by.ControllerId, by.Effect.AlsoGainsLife);
            if (by.Effect.WhenDone != null) State.PendingTriggers.Add(new PendingTrigger(by.Effect.WhenDone, by.Source, by.ControllerId, null) { SourceSnapshot = by.Before });
        }

        /// <param name="type">What is about to happen.</param>
        /// <param name="playerId">Who it happens to.</param>
        /// <param name="card">The card it happens to, if any.</param>
        /// <param name="except">Permanents whose abilities do not count, or null.</param>
        private IEnumerable<ReplacementEffect> FindReplacements(ReplacementType type, int playerId, CardInstance card, IReadOnlyCollection<CardInstance> except = null) =>
            // As a permanent enters, its own effect counts only if it is about nothing but that permanent (614.12).
            State.FindStatics(s => s.Replacement?.Type == type).Where(s => except?.Contains(s.Source) != true || (s.Source == card && s.Ability.Replacement.Cards?.IsItself == true)).Where(s =>
            {
                var replacement = s.Ability.Replacement;
                if (replacement.OnlyPlayers) return false;
                if (replacement.Player != Side.Any && (playerId == s.ControllerId) != (replacement.Player == Side.You)) return false;
                return replacement.Cards == null || (card != null && replacement.Cards.Matches(card, new EffectContext(State, s.Source, s.ControllerId)));
            }).Select(s => s.Ability.Replacement);

        /// <summary>
        /// For "twice that many" and "that many plus one". The affected player may choose the order. That is not asked,
        /// because more is what they want almost always, and adding before multiplying gives the most.
        /// </summary>
        private int ReplaceAmount(ReplacementType type, int playerId, CardInstance card, int amount, string counterType = null,
            IReadOnlyCollection<CardInstance> except = null, CardCharacteristics token = null, int? doneBy = null, bool isByEffect = true)
        {
            // Who puts counters on something can be another player than the one who controls it.
            var all = type != ReplacementType.PlaceCounters ? FindReplacements(type, playerId, card, except)
                : FindReplacements(type, playerId, card, except).Where(r => !r.IsAboutWhoPuts).Concat(FindReplacements(type, doneBy ?? ActingPlayerId, card, except).Where(r => r.IsAboutWhoPuts));
            foreach (var replacement in all.Where(r => isByEffect || !r.OnlyByEffects).OrderBy(r => r.IsHalved ? int.MaxValue : r.Times))
            {
                if (replacement.IsHalved)
                {
                    amount /= 2;
                    continue;
                }
                if ((replacement.OnlyTokenName != null && token?.Name != replacement.OnlyTokenName) || (replacement.OnlyCreatureTokens && token?.TypeLine.Contains("Creature") != true)) continue;
                if (replacement.CounterType == null || replacement.CounterType == counterType) amount = amount * replacement.Times + replacement.Plus;
            }
            return amount;
        }

        void IGameEffects.Mill(IReadOnlyList<int> cardIds) => MillCards(FindCards(cardIds));

        private void MillCards(IReadOnlyList<CardInstance> cards)
        {
            MoveTogether(cards, ZoneType.Graveyard, cause: MoveCause.Milled);
            var moment = new object();
            foreach (var card in cards) Trigger(new TriggerEvent(TriggerType.Mills) { Card = card, PlayerId = card.OwnerId, Moment = moment });
        }

        int IGameEffects.FindScryCount(int playerId, int count) => ReplaceAmount(ReplacementType.Scry, playerId, null, count);

        int IGameEffects.FindMillCount(int playerId, int count) => count <= 0 ? 0 : ReplaceAmount(ReplacementType.Mill, playerId, null, count);

        private void PutIntoZone(CardInstance card, ZoneType zone, bool toBottom, int faceIndex, int controllerId)
        {
            card.Zone = zone;
            card.CurrentFaceIndex = faceIndex;
            card.ControllerId = controllerId;
            card.BaseControllerId = controllerId;
            if (zone == ZoneType.Stack) return; // The caller adds the stack item, which knows what was paid and chosen.
            if (card.IsToken && zone != ZoneType.Battlefield)
            {
                // It is not a card (108.2b), so nothing that looks for cards in this zone may find it until it ceases to exist (111.7).
                State.StrayTokens.Add(card);
                State.Touch();
                return;
            }

            var cards = State.GetPlayer(controllerId).MutableZone(zone);
            if (zone == ZoneType.Library && !toBottom) cards.Insert(0, card);
            else cards.Add(card);
            // Static abilities also work from the graveyard, and those of emblems from the command zone.
            if (zone == ZoneType.Battlefield || zone == ZoneType.Graveyard || zone == ZoneType.Command) card.Timestamp = State.NextId++;
            if (zone == ZoneType.Battlefield) card.SummoningSickness = true;
            State.Touch();
            if (zone == ZoneType.Command && card.IsCommander) Trigger(new TriggerEvent(TriggerType.PutIntoCommandZone) { Card = card, PlayerId = card.OwnerId });
        }

        /// <summary>
        /// Counters that a permanent enters with are put on it like any others, so effects may change their number. Its
        /// controller puts them there (122.6a), whoever's spell or turn it is.
        /// </summary>
        private int CountOnEntering(CardInstance card, string type, int amount, IReadOnlyCollection<CardInstance> together = null) =>
            ReplaceAmount(ReplacementType.PlaceCounters, card.ControllerId, card, amount, type, WithItself(card, together), doneBy: card.ControllerId);

        private static IReadOnlyCollection<CardInstance> WithItself(CardInstance card, IReadOnlyCollection<CardInstance> together) =>
            together == null ? new[] { card } : together.Append(card).ToArray();

        private void RemoveFromZone(CardInstance card)
        {
            State.Touch();
            if (card.Zone == ZoneType.Stack)
            {
                foreach (var item in State.Stack.Where(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId).ToList()) TakeOffStack(item);
                return;
            }
            if (card.Zone == ZoneType.Battlefield)
            {
                State.Combat?.Remove(card.InstanceId);
                foreach (var attached in State.Battlefield.Where(c => c.AttachedToId == card.InstanceId).ToList()) attached.AttachedToId = null;
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                return;
            }
            State.GetPlayer(card.OwnerId).MutableZone(card.Zone).Remove(card);
        }

        // ---------------------------------------------------------------- Entering the battlefield

        /// <summary>
        /// Puts a card onto the battlefield, with everything that is decided "as it enters": whether it is tapped,
        /// what it copies, which creature type is chosen, what an Aura enchants, who protects a battle, and which
        /// counters it has.
        /// </summary>
        /// <param name="card">A card in any zone. Instants and sorceries stay where they are.</param>
        /// <param name="controllerId">Who will control it.</param>
        /// <param name="isTapped">True when the effect that puts it there says so.</param>
        /// <param name="faceIndex">The face that is up.</param>
        /// <param name="spell">The spell that resolves, or null when an effect does this.</param>
        /// <param name="text">A line for the log.</param>
        /// <param name="copiedFace">For melded cards, and for tokens that copy what was a copy itself, merged or face down.</param>
        /// <param name="entered">
        /// For permanents that enter together: gets the card, and the caller announces all of them afterwards.
        /// </param>
        /// <param name="changes">The exceptions of a token that is a copy, for the counters among them.</param>
        /// <param name="plusOneCounters">For a token that something creates with this many +1/+1 counters.</param>
        private IEnumerable<ChoiceRequest> EnterBattlefield(CardInstance card, int controllerId, bool isTapped, int faceIndex,
            StackItem spell = null, string text = null, CardCharacteristics copiedFace = null, List<CardInstance> entered = null, CopyChanges changes = null, int plusOneCounters = 0)
        {
            var player = State.GetPlayer(controllerId);
            if (copiedFace == null) faceIndex = FindFaceForEntering(card, faceIndex, wasCast: spell != null);
            var face = copiedFace ?? card.GetFace(faceIndex);
            if (!face.IsPermanent || player.HasLost) yield break;
            if ((card.Zone == ZoneType.Graveyard || card.Zone == ZoneType.Library) &&
                State.FindRules(RuleType.CannotEnterFromGraveyardOrLibrary).FirstOrDefault(r => r.Fits(r.Ability.Rule.Cards, card)) is ActiveStatic ban && ban.Source != null)
            {
                WriteLog($"{card.Name} can't enter the battlefield because of {ban.Source.Name}.");
                yield break;
            }

            if (spell == null && State.FindRules(RuleType.ExilesUncast).FirstOrDefault(r => r.Fits(r.Ability.Rule.Cards, card)) is ActiveStatic keeper && keeper.Source != null)
            {
                WriteLog($"{card.Name} is exiled because of {keeper.Source.Name}.");
                if (card.Zone != ZoneType.Exile) MoveCard(card, ZoneType.Exile);
                yield break;
            }

            // An ability that the permanent would lose at once does not change how it enters (614.12), as with Blood Moon and Humility.
            var hasOwnRules = !LosesAbilitiesOnEntering(card, controllerId, faceIndex, copiedFace);

            // Others may make a copy of it. Its own words about what it copies do not matter then, whichever of them comes first, but who gets it is decided before (616.1).
            var mirrors = FindMirrors(card, controllerId, faceIndex, copiedFace, entered);
            if (mirrors.Count > 0)
            {
                if (hasOwnRules && face.Behavior.Enters?.IsForOpponent == true) foreach (var request in ChooseReceiver(card, face.Name, controllerId, id => controllerId = id)) yield return request;
                player = State.GetPlayer(controllerId);
                var looks = mirrors.Select(m => m.Original()).Distinct().ToList();
                var ask = new ChoiceRequest(ChoiceType.Mode, controllerId, $"{face.Name}: what does it enter as a copy of?", looks.Select((l, i) => new ChoiceOption($"Copy {l.Name}", value: i)), card.InstanceId);
                if (looks.Count > 1) yield return ask;
                var original = looks.Count > 1 ? looks[ask.Value] : looks[0];
                WriteLog($"{face.Name} enters as a copy of {original.Name}.");
                (copiedFace, changes) = (original, null);
                // A face-down permanent stays as it is and only becomes the copy when it is turned face up (708.10).
                face = SpecialFace.IsFaceDown(faceIndex) ? CardCharacteristics.OfFaceDown(copiedFace, faceIndex) : copiedFace;
                hasOwnRules = !LosesAbilitiesOnEntering(card, controllerId, faceIndex, copiedFace);
            }

            // What it copies comes first, because everything after that is about what it has become.
            var copiesOnlyThisTurn = false;
            (WhenYouDo Then, int CardId)? whenCopied = null;
            CardInstance exiledToo = null;
            CardCharacteristics uncopied = null;
            var isCopyWhileFaceUp = false;
            var copied = new List<CardInstance>();
            // A copy of something that enters as a copy itself may choose again (616.1f), but not the same one, which would change nothing.
            while (hasOwnRules && face.Behavior.EntersAsCopy is CopyRule copy)
            {
                var originals = copy.Cards.FindIn(copy.Zone, new EffectContext(State, card, controllerId)).Where(c => c != card && !copied.Contains(c) && entered?.Contains(c) != true).ToList();
                var count = copied.Count;
                if (originals.Count > (copy.ExilesTwo ? 1 : 0))
                {
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: choose what it copies.", originals, "Copy {0}", "Copy nothing");
                    yield return ask;
                    if (ask.CardId != null && copy.ExilesTwo)
                    {
                        var other = ChoiceRequest.ForCards(controllerId, $"{face.Name}: choose the other creature card, whose power is the number of +1/+1 counters.",
                            originals.Where(c => c.InstanceId != ask.CardId), "Exile {0}");
                        yield return other;
                        exiledToo = State.GetCard(other.CardId.Value);
                        ((IGameEffects)this).MoveCards(new[] { ask.CardId.Value, exiledToo.InstanceId }, ZoneType.Exile);
                    }
                    if (ask.CardId != null)
                    {
                        var original = State.GetCard(ask.CardId.Value);
                        copied.Add(original);
                        (uncopied, isCopyWhileFaceUp) = (copiedFace, copy.AlsoWhenTurnedUp);
                        changes = copy.ChangesFor == null ? copy.Changes : copy.ChangesFor(face, original, controllerId);
                        copiesOnlyThisTurn = copy.IsUntilEndOfTurn;
                        if (copy.WhenDone != null) whenCopied = (copy.WhenDone, original.InstanceId);
                        WriteLog($"{face.Name} enters as a copy of {original.Name}.");
                        face = copiedFace = original.FaceToCopy.With(changes, face);
                        isTapped |= copy.IsTapped;
                        hasOwnRules = !LosesAbilitiesOnEntering(card, controllerId, faceIndex, copiedFace);
                    }
                }
                if (copied.Count == count) break;
            }

            // What was chosen counts as if it were printed, so a copy of it has that as well (707.2), and then chooses for itself.
            if (hasOwnRules && face.Behavior.EntersAsOneOf is IReadOnlyList<CopyChanges> forms)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, controllerId, $"{face.Name}: what does it enter as?", forms.Select((f, i) => new ChoiceOption(Wording.Capitalize(f.Form), value: i)), card.InstanceId);
                yield return ask;
                WriteLog($"{face.Name} enters as {forms[ask.Value].Form}.");
                face = copiedFace = face.With(forms[ask.Value]);
            }

            // Whoever gets it makes the other choices.
            if (hasOwnRules && face.Behavior.Enters?.IsForOpponent == true)
            {
                foreach (var request in ChooseReceiver(card, face.Name, controllerId, id => controllerId = id)) yield return request;
                player = State.GetPlayer(controllerId);
            }

            if (hasOwnRules && face.Behavior.Enters?.Price is EntersPrice price)
            {
                var given = new List<CardInstance>();
                var context = new EffectContext(State, card, controllerId);
                while (given.Count < price.Count)
                {
                    var possible = (price.IsDiscard ? player.Hand : player.Battlefield).Where(c => c != card && !given.Contains(c) && entered?.Contains(c) != true && price.Cards.Matches(c, context) &&
                        (price.IsDiscard || !c.HasKeyword(Keyword.CannotBeSacrificed))).ToList();
                    if (possible.Count == 0) break;
                    var word = price.IsDiscard ? "discard" : "sacrifice";
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: {word} {price.Cards.Text} for it to enter, or it goes to the graveyard.", possible, (price.IsDiscard ? "Discard" : "Sacrifice") + " {0}", price.IsOptional ? $"Put {face.Name} into the graveyard" : null);
                    yield return ask;
                    if (ask.CardId == null) break;
                    given.Add(State.GetCard(ask.CardId.Value));
                }
                if (given.Count > 0 && price.IsDiscard) ((IGameEffects)this).Discard(controllerId, given.Select(c => c.InstanceId).ToList());
                else if (given.Count > 0) SacrificeCards(given);
                if (given.Count < price.Count)
                {
                    WriteLog($"{face.Name} doesn't enter the battlefield.");
                    if (!card.IsToken) MoveCard(card, ZoneType.Graveyard);
                    yield break;
                }
            }

            string chosenType = null;
            if (hasOwnRules && face.Behavior.ChoosesTypeFrom != null)
            {
                var ask = ChooseCreatureType.CreateRequest(State, controllerId, card, face.Name, face.Behavior.ChoosesTypeFrom);
                yield return ask;
                chosenType = ask.Answer.Label;
                WriteLog($"{player.Name} chooses {chosenType} for {face.Name}.");
            }

            var chosenPlayerIds = Array.Empty<int>();
            if (hasOwnRules && face.Behavior.ChoosesPlayer is Side among)
            {
                var ask = new ChoiceRequest(ChoiceType.Target, controllerId, $"{face.Name}: choose {(among == Side.Opponent ? "an opponent" : "a player")}.",
                    State.LivingPlayers.Where(p => among != Side.Opponent || p.PlayerId != controllerId).OrderBy(p => p.PlayerId == controllerId ? 1 : 0).Select(p => CreateTargetOption(GameTarget.Player(p.PlayerId))), card.InstanceId);
                yield return ask;
                chosenPlayerIds = new[] { ask.Answer.Target.PlayerId.Value };
                WriteLog($"{player.Name} chooses {State.GetPlayer(chosenPlayerIds[0]).Name} for {face.Name}.");
            }

            var notedNumber = 0;
            (int, int)? notedCard = null;
            if (hasOwnRules && face.Behavior.Notes is EnteringNote note)
            {
                if (note == EnteringNote.LifeTotal) notedNumber = player.Life;
                else if (note == EnteringNote.LifePaid)
                {
                    var amounts = Enumerable.Range(0, Math.Max(0, player.Life) + 1).Where(player.CanPayLife);
                    var ask = new ChoiceRequest(ChoiceType.X, controllerId, $"{face.Name}: how much life do you pay?", amounts.Select(n => new ChoiceOption($"{n} life", value: n)), card.InstanceId);
                    yield return ask;
                    notedNumber = ask.Value;
                    if (notedNumber > 0) ((IGameEffects)this).ChangeLife(controllerId, -notedNumber);
                }
                else if (player.Battlefield.Where(c => c.IsCreature && c != card && entered?.Contains(c) != true).ToList() is var others && others.Count > 0)
                {
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: choose another creature you control.", others, "Choose {0}");
                    yield return ask;
                    notedCard = (ask.CardId.Value, State.GetCard(ask.CardId.Value).ZoneChangeCount);
                }
            }

            int? attachTo = null;
            int? enchantedPlayerId = null;
            // Some effects make an Aura of a card that is none.
            var enchantGiven = card.IsToken ? null : ((IGameEffects)this).EntersEnchanting;
            var enchant = enchantGiven ?? (face.HasType("Aura") ? face.Behavior.Enchant : null);
            if (enchant != null)
            {
                // A copy of an Aura was not cast as one, so its spell has no target.
                if (spell != null && copiedFace == null && enchantGiven == null)
                {
                    attachTo = spell.LegalTargets[0].CardId;
                    enchantedPlayerId = spell.LegalTargets[0].PlayerId;
                }
                else if (enchant.Cards == null)
                {
                    var players = FindPlayersToEnchant(card, enchant, player);
                    if (players.Count == 0) yield break;
                    var ask = new ChoiceRequest(ChoiceType.Player, controllerId, $"{face.Name}: choose which player it enchants.", players.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
                    yield return ask;
                    enchantedPlayerId = ask.Value;
                }
                else
                {
                    var hosts = FindCardsToEnchant(card, enchant, controllerId, entered);
                    if (hosts.Count == 0) yield break;
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: choose what it enchants.", hosts, "Enchant {0}");
                    yield return ask;
                    attachTo = ask.CardId;
                }
            }

            int? protectorId = null;
            if (face.HasType("Battle"))
            {
                var ask = new ChoiceRequest(ChoiceType.Player, controllerId, $"{face.Name}: choose an opponent to protect it.",
                    State.TurnOrderFrom(controllerId).Where(p => p != player).Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
                yield return ask;
                protectorId = ask.Value;
            }

            var rule = hasOwnRules ? face.Behavior.Enters : null;
            var enterContext = spell != null ? new EffectContext(this, spell, spell.LegalTargets) : rule?.First != null || rule?.MayTapFor != null ? ContextOf(card, controllerId) : new EffectContext(State, card, controllerId);
            enterContext.ChosenType = chosenType;
            if (entered != null) enterContext.EntersWith = entered;
            foreach (var request in rule?.First?.Run(enterContext) ?? Enumerable.Empty<ChoiceRequest>()) yield return request;
            isTapped |= spell?.ManaGifts.Any(g => g.EntersTapped) == true || spell?.CastingOption == "Sneak";
            var isTappedAnyway = isTapped;
            if (!isTapped && rule?.IsTapped == true && (rule.UntappedIf == null || !State.Before(entered, () => rule.UntappedIf.IsMet(enterContext))))
            {
                isTapped = true;
                if (rule.LifeToEnterUntapped > 0 && player.CanPayLife(rule.LifeToEnterUntapped))
                {
                    var ask = ChoiceRequest.YesOrNo(controllerId, $"Pay {rule.LifeToEnterUntapped} life for {face.Name}?", card.InstanceId,
                        $"Pay {rule.LifeToEnterUntapped} life", "Let it enter tapped");
                    yield return ask;
                    if (ask.IsYes)
                    {
                        PayLife(player, rule.LifeToEnterUntapped);
                        isTapped = false;
                    }
                }
            }
            if (isTapped && rule?.RevealToEnterUntapped != null && !isTappedAnyway)
            {
                var cards = player.Hand.Concat(rule.IsBeheld ? player.Battlefield : Enumerable.Empty<CardInstance>()).Where(c => c != card && entered?.Contains(c) != true && rule.RevealToEnterUntapped.Matches(c, enterContext)).ToList();
                if (cards.Count > 0)
                {
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: reveal a card so that it enters untapped?", cards, "Reveal {0}", "Let it enter tapped");
                    yield return ask;
                    if (ask.CardId != null)
                    {
                        WriteLog($"{player.Name} reveals {State.GetCard(ask.CardId.Value).Name}.");
                        isTapped = false;
                    }
                }
            }
            if (rule?.MayTapFor != null)
            {
                var ask = ChoiceRequest.YesOrNo(controllerId, $"{face.Name}: let it enter tapped?", card.InstanceId, $"Let it enter tapped: {rule.MayTapForText}", isTapped ? "Enter without that" : "Let it enter untapped");
                yield return ask;
                if (ask.IsYes)
                {
                    isTapped = true;
                    foreach (var request in rule.MayTapFor.Run(enterContext)) yield return request;
                }
            }
            var counters = rule?.CounterCount == null ? 0 : State.Before(entered, () => rule.CounterCount.Evaluate(enterContext));
            var moreCounters = rule?.MoreCounters == null ? new List<(string Type, int Count)>()
                : State.Before(entered, () => rule.MoreCounters.Select(m => (Type: m.Item1, Count: m.Item2.Evaluate(enterContext))).Where(m => m.Count > 0).ToList());
            if (exiledToo?.Power > 0) moreCounters.Add((CounterType.PlusOnePlusOne, exiledToo.Power));
            if (rule?.CounterChoice != null)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, controllerId, $"{face.Name}: which counter does it enter with?", rule.CounterChoice.Select((t, i) => new ChoiceOption($"A {t} counter", value: i)), card.InstanceId);
                yield return ask;
                moreCounters.Add((rule.CounterChoice[ask.Answer.Value], 1));
            }

            var devoured = new List<CardInstance>();
            while (rule?.Devours > 0)
            {
                // Creatures that enter at the same time cannot be devoured, because they are not there yet.
                var prey = player.Battlefield.Where(c => (rule.DevoursOnly == null ? c.IsCreature : rule.DevoursOnly.Matches(c, enterContext)) && !devoured.Contains(c) && entered?.Contains(c) != true && !c.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
                if (prey.Count == 0) break;
                var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: sacrifice {(rule.DevoursOnly == null ? "a creature" : Wording.One(rule.DevoursOnly.Text))} to devour it? It gets {Wording.Count(rule.Devours, "+1/+1 counter")} for each.", prey, "Devour {0}", "Devour nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                devoured.Add(State.GetCard(ask.CardId.Value));
            }
            if (devoured.Count > 0)
            {
                SacrificeCards(devoured);
                moreCounters.Add((CounterType.PlusOnePlusOne, devoured.Count * rule.Devours));
            }

            if (text != null) WriteLog(text);
            Relocate(card, ZoneType.Battlefield, false, faceIndex, controllerId, copiedFace);
            if (spell?.TakenBy.Count > 0) KeepWithTakers(card, spell);
            // The half that was cast is unlocked. On a copy of a Room, and on one that was not cast, both are locked (709.5d).
            var door = spell != null && copiedFace == null && card.IsRoom ? faceIndex : (int?)null;
            if (door != null) card.UnlockedHalves = FindHalf(door.Value);
            card.EnchantGiven = enchantGiven;
            if (!card.IsToken) ((IGameEffects)this).AsItEnters?.Invoke(card);
            card.ChosenType = chosenType;
            card.ChosenPlayerIds = chosenPlayerIds;
            foreach (var writeDown in enterContext.OnEntering) writeDown(card);
            (card.NotedNumber, card.NotedCard) = (notedNumber, notedCard);
            if (copiesOnlyThisTurn) State.CopiesForAWhile.Add(new CopyForAWhile(card, uncopied, Duration.EndOfTurn, controllerId));
            if (isCopyWhileFaceUp) card.CopyWhileFaceUp = (copiedFace, uncopied);
            if (whenCopied is var (then, copiedId))
            {
                var context = new EffectContext(State, card, controllerId);
                context.Selected.Add(copiedId);
                then.SetUp(this, context);
            }
            // Only now does the card have the controller that other permanents look at.
            // Neither it nor what enters with it was there yet to have a say (614.12).
            var newcomers = WithItself(card, entered);
            card.IsTapped = (isTapped || FindReplacements(ReplacementType.EntersTapped, controllerId, card, newcomers).Any()) && !FindReplacements(ReplacementType.EntersUntapped, controllerId, card, newcomers).Any();
            rule?.Does?.Invoke(this, card);
            card.ProtectorId = protectorId;
            card.CastingOption = spell?.CastingOption;
            card.GiftedPlayerId = spell?.GiftedPlayerId;
            card.Given = spell?.Given;
            card.HasSuspendHaste = spell?.CastingOption == Suspend.Name;
            card.TimesPaid = spell?.TimesPaid ?? 0;
            card.CastById = spell != null && !card.IsToken ? spell.OriginalControllerId : (int?)null;
            card.CastFrom = spell?.CastFrom;
            card.ManaSpent = spell != null && !card.IsToken ? spell.ManaSpent : null;
            card.Convokers = spell != null && !card.IsToken ? spell.Convokers : Array.Empty<(CardInstance, int)>();
            card.TreasureMana = spell != null && !card.IsToken ? spell.TreasureMana : 0;
            card.ArtifactMana = spell != null && !card.IsToken ? spell.ArtifactMana : 0;
            card.SpellX = spell?.X ?? 0;
            if (enchantedPlayerId is int enchantedId)
            {
                card.AttachedToPlayerId = enchantedId;
                WriteLog($"{card.Name} is attached to {State.GetPlayer(enchantedId).Name}.");
            }
            // Animate Dead is attached to a card in a graveyard at first.
            if (attachTo != null && enchant.Zone != ZoneType.Battlefield) card.AttachedToId = attachTo;
            else if (attachTo != null) Attach(card, State.GetCard(attachTo.Value));
            // It enters with all of its counters at once, so "that many plus one" happens only once for each kind.
            var gets = FindPrintedCounters(card);
            if (counters > 0) gets.Add((rule.CounterType, counters));
            foreach (var (counter, onlyIfType) in changes?.Counters ?? new List<(string Counter, string OnlyIfType)>())
            {
                if (onlyIfType == null || face.HasType(onlyIfType)) gets.Add((counter, 1));
            }
            if (changes?.CountersOfX != null && spell?.X > 0) gets.Add((changes.CountersOfX, spell.X));
            foreach (var gift in (spell?.ManaGifts ?? Array.Empty<ManaGift>()).Where(g => g.Counter != null))
            {
                var number = !gift.IsForEachCast ? 1 : player.CommanderTaxByCardId.TryGetValue(card.InstanceId, out var tax) ? tax / CommanderTaxStep : 0;
                if (number > 0) gets.Add((gift.Counter, number));
            }
            if (spell?.ManaGifts.Any(g => g.GivesHaste) == true)
            {
                var ends = spell.ManaGifts.Any(g => g.GivesHaste && !g.IsOnlyThisTurn) ? Duration.Permanent : Duration.EndOfTurn;
                ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Haste } }, ends, controllerId));
            }
            foreach (var gift in spell?.ManaGifts ?? Array.Empty<ManaGift>()) GiveAfterPlaying(card, gift, controllerId);
            gets.AddRange(moreCounters);
            if (plusOneCounters > 0) gets.Add((CounterType.PlusOnePlusOne, plusOneCounters));
            gets.AddRange(FindCountersForEntering(card, entered));
            for (var riots = card.Effective.Keywords.Count(k => Keyword.Is(k, Keyword.Riot)); riots > 0; riots--)
            {
                var ask = ChoiceRequest.YesOrNo(controllerId, $"{card.Name} has riot. How does it enter?", card.InstanceId, "With a +1/+1 counter", "With haste");
                var canGetCounter = !CannotGetCounters(card, CounterType.PlusOnePlusOne);
                if (canGetCounter) yield return ask;
                if (canGetCounter && ask.IsYes) gets.Add((CounterType.PlusOnePlusOne, 1));
                else ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Haste } }, Duration.Permanent, controllerId));
            }
            // Compleated: two loyalty counters fewer for each symbol that was paid for with life.
            GiveOnEntering(card, gets, entered, spell?.PhyrexianPaidWithLife > 0 && card.HasKeyword("Compleated") ? 2 * spell.PhyrexianPaidWithLife : 0);
            if (face.Behavior.IsSacrificedAfterFlash && spell?.WasSorceryTime == false)
            {
                var changesNow = card.ZoneChangeCount;
                var itself = new CardSet(card.Name, _ => card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == changesNow ? new[] { card } : Array.Empty<CardInstance>());
                foreach (var request in new SetUpTrigger("At the beginning of the next cleanup step, ~'s controller sacrifices it.", new TriggerCondition(TriggerType.CleanupStep), new Sacrifice(itself)).Run(enterContext)) yield return request;
            }
            if (rule?.ExchangesText == true)
            {
                var others = State.Battlefield.Where(o => o != card && o.IsCreature && !o.IsFaceDown).ToList();
                var ask = ChoiceRequest.ForCards(controllerId, $"{card.Name}: exchange text boxes with which creature? Each of them then does what is written on the other.", others, "Exchange with {0}", "Exchange nothing");
                if (others.Count > 0) yield return ask;
                if (others.Count > 0 && ask.CardId is int otherId)
                {
                    card.ExchangeText(State.GetCard(otherId));
                    WriteLog($"{card.Name} and {State.GetCard(otherId).Name} exchange text boxes.");
                }
            }
            ReportMissingRules(card);
            // "The exiled card" of a permanent is also one that was exiled to cast it (607.2).
            foreach (var (_, paid) in spell == null || spell.IsCopy ? Enumerable.Empty<(CostKind, CardSnapshot)>() : spell.PaidCards.Where(p => p.Kind == CostKind.Exile || p.Kind == CostKind.ExilePermanent))
            {
                if (!State.TryGetCard(paid.CardId, out var used) || used.Zone != ZoneType.Exile || used.ZoneChangeCount != paid.ZoneChangeCount + 1) continue;
                State.LinkedExiles.Add(new LinkedExile(card.InstanceId, card.ZoneChangeCount, used));
            }
            // It enters attacking, so it does already when something looks at it as it enters.
            if (_entersAttacking is (int attackerId, GameTarget attacked) && attackerId == card.InstanceId) ((IGameEffects)this).PutIntoAttack(attackerId, attacked);
            if (spell?.CastingOption == "Sneak" && spell.PaidCards.FirstOrDefault(p => p.Kind == CostKind.ReturnToHand).Card is CardSnapshot unblocked) ((IGameEffects)this).PutIntoAttack(card.InstanceId, unblocked.Attacks);
            if (entered == null) AnnounceEntering(card);
            else entered.Add(card);
            if (HasChapters(card))
            {
                var chapter = 1;
                if (card.HasKeyword("Read ahead") || State.FindRules(RuleType.SagasReadAhead, player).Any())
                {
                    var ask = new ChoiceRequest(ChoiceType.X, controllerId, $"{card.Name}: with which chapter does it start?", Enumerable.Range(1, card.Face.Behavior.LastChapter).Select(n => new ChoiceOption($"Chapter {n}", value: n)), card.InstanceId);
                    yield return ask;
                    chapter = CountOnEntering(card, CounterType.Lore, ask.Value, entered);
                    // The chapters before it are skipped, so only this one triggers.
                    card.AddCounters(CounterType.Lore, Math.Max(0, chapter - 1));
                    chapter = Math.Min(chapter, 1);
                }
                else chapter = CountOnEntering(card, CounterType.Lore, 1, entered);
                ChangeCounters(card, CounterType.Lore, chapter, controllerId);
            }
            if (door != null) AnnounceDoor(card, door.Value);
            if (rule?.IsPrepared == true) ((IGameEffects)this).SetPrepared(card.InstanceId, true);
            if (rule?.StartsDay == true && State.IsNight == null) ((IGameEffects)this).SetNight(false);
            StartDayOrNight(card);
        }

        /// <summary>
        /// For a permanent whose spell somebody gained control of: whoever put the spell on the stack is its controller by default (110.2b), so that player
        /// gets it when the others have left the game (800.4c).
        /// </summary>
        private void KeepWithTakers(CardInstance card, StackItem spell)
        {
            card.BaseControllerId = spell.OriginalControllerId;
            // They are there from the start, so nothing changes hands now.
            foreach (var takerId in spell.TakenBy)
            {
                State.MutableContinuousEffects.Add(new ContinuousEffect(new[] { card }, new Modification(), Duration.Permanent, takerId) { NewControllerId = takerId, Timestamp = State.NextId++, Turn = State.TurnNumber });
            }
            State.Touch();
        }

        /// <summary>"It enters under the control of an opponent of your choice."</summary>
        private IEnumerable<ChoiceRequest> ChooseReceiver(CardInstance card, string name, int controllerId, Action<int> choose)
        {
            var opponents = State.TurnOrderFrom(controllerId).Where(p => p.PlayerId != controllerId).ToList();
            if (opponents.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Player, controllerId, $"{name}: choose which opponent gets it.", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
            yield return ask;
            choose(ask.Value);
            WriteLog($"{name} enters under the control of {State.GetPlayer(ask.Value).Name}.");
        }

        /// <summary>What makes a copy of this permanent as it enters, although it does not say so itself (Mystic Reflection). Each is used once, for all that enters together.</summary>
        private List<RuleChange> FindMirrors(CardInstance card, int controllerId, int faceIndex, CardCharacteristics copiedFace, List<CardInstance> entered)
        {
            var open = FindOpenMirrors(entered);
            if (open.Count == 0) return new List<RuleChange>();
            var found = TryOut(card, controllerId, faceIndex, copiedFace, () => open.Where(r => r.Fits(r.Ability.Rule.Cards, card)).Select(r => r.Ability.Rule).ToList());
            foreach (var rule in found) rule.UsedFor = entered ?? new object();
            return found;
        }

        private List<ActiveStatic> FindOpenMirrors(List<CardInstance> entered) =>
            State.FindRules(RuleType.NextEnterAsCopies).Where(r => r.Ability.Rule.UsedFor == null || r.Ability.Rule.UsedFor == entered).ToList();

        /// <summary>Whether something that is there already takes away the abilities of this card once it is a permanent.</summary>
        private bool LosesAbilitiesOnEntering(CardInstance card, int controllerId, int faceIndex, CardCharacteristics copiedFace)
        {
            if (((IGameEffects)this).IsEnteringWithoutAbilities && !card.IsToken) return true;
            if (State.FindStatics(s => s.Change?.TakesAllAbilities == true).Count == 0) return false;
            return TryOut(card, controllerId, faceIndex, copiedFace, () => card.Effective.HasLostAbilities);
        }

        /// <summary>Looks at a card as it would be on the battlefield (614.12), and puts it back.</summary>
        private T TryOut<T>(CardInstance card, int controllerId, int faceIndex, CardCharacteristics copiedFace, Func<T> look)
        {
            var before = (card.Zone, card.ControllerId, card.CurrentFaceIndex, card.CopiedFace, card.Timestamp);
            var battlefield = State.GetPlayer(controllerId).MutableZone(ZoneType.Battlefield);
            battlefield.Add(card);
            (card.Zone, card.ControllerId, card.CurrentFaceIndex, card.CopiedFace, card.Timestamp) = (ZoneType.Battlefield, controllerId, faceIndex, copiedFace, State.NextId);
            State.Touch();
            var seen = look();
            battlefield.Remove(card);
            (card.Zone, card.ControllerId, card.CurrentFaceIndex, card.CopiedFace, card.Timestamp) = before;
            State.Touch();
            return seen;
        }

        /// <summary>The loyalty of a planeswalker and the defense of a battle.</summary>
        private static List<(string Type, int Amount)> FindPrintedCounters(CardInstance card)
        {
            var found = new List<(string Type, int Amount)>();
            if (card.Face.IsPlaneswalker) found.Add((CounterType.Loyalty, card.Face.Loyalty + (card.Face.HasLoyaltyX ? card.SpellX : 0)));
            if (card.Face.HasType("Battle")) found.Add((CounterType.Defense, card.Face.Defense));
            return found;
        }

        /// <param name="lessLoyalty">For compleated.</param>
        private void GiveOnEntering(CardInstance card, IEnumerable<(string Type, int Amount)> gets, IReadOnlyCollection<CardInstance> together, int lessLoyalty = 0)
        {
            foreach (var (type, amount) in gets.GroupBy(g => g.Type).Select(g => (g.Key, g.Sum(o => o.Amount))).ToList())
            {
                var number = CountOnEntering(card, type, amount, together);
                // Its controller decides whether these are taken away before or after the number is changed, and wants the higher one.
                if (type == CounterType.Loyalty && lessLoyalty > 0) number = Math.Max(0, Math.Max(number - lessLoyalty, CountOnEntering(card, type, Math.Max(0, amount - lessLoyalty), together)));
                ChangeCounters(card, type, number, card.ControllerId);
            }
        }

        /// <summary>For "Each other creature you control enters with an additional +1/+1 counter on it."</summary>
        /// <param name="card">Has just entered.</param>
        /// <param name="together">What entered at the same time. Those permanents were not there yet to have a say.</param>
        private List<(string Type, int Amount)> FindCountersForEntering(CardInstance card, IReadOnlyCollection<CardInstance> together)
        {
            var gets = new List<(string Type, int Amount)>();
            // An amount such as "equal to its toughness" is about the permanent with the ability.
            foreach (var active in State.FindStatics(s => s.Replacement?.Type == ReplacementType.EntersWithCounters && (s.Replacement.Amount != null || s.Replacement.AmountFor != null)).Where(s => together?.Contains(s.Source) != true).ToList())
            {
                var context = new EffectContext(State, active.Source, active.ControllerId);
                if (!active.Ability.Replacement.Cards.Matches(card, context)) continue;
                var count = active.Ability.Replacement.AmountFor?.Invoke(card) ?? active.Ability.Replacement.Amount.Evaluate(context);
                if (count > 0) gets.Add((active.Ability.Replacement.CounterType, count));
                if (active.Ability.Replacement.Becomes is Modification change) ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, change, Duration.Permanent, active.ControllerId));
                // "... and as a Mutant in addition to its other types."
                if (active.Ability.Replacement.AddsTypes is IReadOnlyList<string> types)
                {
                    ((IGameEffects)this).AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = types }, Duration.Permanent, active.ControllerId));
                }
            }
            gets.AddRange(FindReplacements(ReplacementType.EntersWithCounters, card.ControllerId, card, together).Where(r => r.Amount == null && r.AmountFor == null).Select(r => (r.CounterType, r.Plus)));
            return gets;
        }

        /// <summary>A card must not look as if it worked when some of its text does nothing.</summary>
        private void ReportMissingRules(CardInstance card)
        {
            var missing = card.Face.Behavior.UnimplementedLines;
            if (missing.Count > 0) WriteLog($"Not implemented on {card.Name}: {string.Join(" / ", missing.Select(l => l.Replace("\n", " ")))}");
        }

        /// <param name="card">Has just entered.</param>
        /// <param name="moment">The same for everything that entered together, or null.</param>
        private void AnnounceEntering(CardInstance card, object moment = null)
        {
            card.EnteredWith = moment ?? card;
            CheckBlessingAndStory(State.GetPlayer(card.ControllerId));
            Trigger(new TriggerEvent(TriggerType.EntersBattlefield) { Card = card, PlayerId = card.ControllerId, Moment = moment, CameFrom = card.CameFrom });
        }

        // What an Aura that was not cast can enter attached to. Nothing is targeted, so hexproof does not matter, but protection does (303.4f).

        private List<CardInstance> FindCardsToEnchant(CardInstance aura, TargetSpec enchant, int controllerId, ICollection<CardInstance> entered) =>
            enchant.Cards.FindIn(enchant.Zone, new EffectContext(State, aura, controllerId)).Where(c => !c.IsProtectedFrom(aura) && entered?.Contains(c) != true).ToList();

        private List<PlayerState> FindPlayersToEnchant(CardInstance aura, TargetSpec enchant, PlayerState player) =>
            State.TurnOrderFrom(player.PlayerId).Where(p => (enchant.Players != Side.Opponent || p != player) && !p.IsProtectedFrom(aura)).ToList();

        bool IGameEffects.HasSomethingToEnchant(int cardId, int controllerId)
        {
            var card = State.GetCard(cardId);
            if (!card.Face.HasType("Aura") || !(card.Face.Behavior.Enchant is TargetSpec enchant)) return true;
            return enchant.Cards == null ? FindPlayersToEnchant(card, enchant, State.GetPlayer(controllerId)).Count > 0 : FindCardsToEnchant(card, enchant, controllerId, null).Count > 0;
        }

        /// <summary>
        /// Attaches an Aura or Equipment, unless it is there already or could not stay on that permanent.
        /// </summary>
        private void Attach(CardInstance card, CardInstance to)
        {
            if (card.Zone != ZoneType.Battlefield || to.Zone != ZoneType.Battlefield || card == to || card.AttachedToId == to.InstanceId) return;
            // Nothing else can be attached (701.3b), such as a Food that is created together with a Role.
            if (!card.IsAura && !card.IsEquipment && !card.Effective.HasType("Fortification")) return;
            if (to.IsProtectedFrom(card) || (card.IsCreature && !card.Face.Behavior.IsReconfigurable) || (card.IsEquipment && !to.IsCreature && !MakesCreature(card)) || !MayAttachTo(card, to)) return;
            if (card.IsAura && (card.Enchant != null || card.EnchantsOnly != null) && !CanEnchant(card, to)) return;
            TakeOff(card);
            card.AttachedToId = to.InstanceId;
            card.Timestamp = State.NextId++;
            // Whoever gets control of a creature this way has it already when their abilities look at what has happened to it.
            if (card.Effective.Statics.Any(a => a.GrantsControl)) UpdateControl();
            Trigger(new TriggerEvent(TriggerType.BecomesAttached) { Card = card, PlayerId = card.ControllerId, Amount = to.InstanceId });
            Raise(new PermanentAttached(card.InstanceId, to.InstanceId), $"{card.Name} is attached to {to.Name}.");
        }

        /// <summary>For Luxior, Giada's Gift: what it is attached to is a creature because of it.</summary>
        private static bool MakesCreature(CardInstance card) => card.Effective.Statics.Any(s => s.AppliesTo == TriggerSubject.Attached && s.Change?.AddTypes?.Contains("Creature") == true);

        /// <summary>"~ can be attached only to a creature with power 4 or greater."</summary>
        internal static bool MayAttachTo(CardInstance card, CardInstance to) => card.Effective.Statics.Where(s => s.Rule?.Type == RuleType.AttachesOnlyTo)
            .All(s => s.Rule.Cards.Matches(to, new EffectContext(card.Game, card, card.ControllerId)));

        // ---------------------------------------------------------------- Commanders

        /// <summary>
        /// Moves cards, but lets a commander's owner choose the command zone over a hand or library. The
        /// commander stays where it is until that is answered, which happens before anything else.
        /// </summary>
        /// <param name="cards">What moves, at the same time.</param>
        /// <param name="destination">A zone of their owners.</param>
        /// <param name="toBottom">For libraries: all of them go to the bottom.</param>
        /// <param name="isInOrder">For libraries: nobody may arrange them.</param>
        /// <param name="under">For libraries: these go to the bottom, and the others on top.</param>
        private void MoveOrAsk(IReadOnlyList<CardInstance> cards, ZoneType destination, bool toBottom, bool isInOrder = false, IReadOnlyList<CardInstance> under = null)
        {
            var isAsked = destination == ZoneType.Hand || destination == ZoneType.Library;
            var arranged = destination == ZoneType.Library && !isInOrder ? cards.SelectMany(c => c.MergedCards.Append(c)).ToLookup(c => toBottom || under?.Contains(c) == true) : null;
            foreach (var card in cards.Where(c => isAsked && c.IsCommander && c.MergedCards.Count == 0 && !c.HasLeftGame && !IsAwaitingMove(c)))
            {
                State.CommanderMoves.Add(new CommanderMove(card.InstanceId, destination, toBottom || under?.Contains(card) == true));
            }
            var others = cards.Where(c => !IsAwaitingMove(c)).ToList();
            // Cards that go on top of a library are put there from the last to the first, so that they keep their order.
            if (destination == ZoneType.Library && !toBottom) others.Reverse();
            // The cards of a merged permanent move together. The question is only about the commander among them.
            var commanders = others.Where(c => isAsked && c.MergedCards.Count > 0 && c.IsCommander).Select(c => c.CommanderPart).ToList();
            MoveTogether(others, destination, toBottom, onBottom: under);
            State.CommanderMoves.AddRange(commanders.Where(c => c.Zone == destination).Select(c => new CommanderMove(c.InstanceId, destination, toBottom || under?.Contains(c) == true)));
            if (arranged != null) foreach (var place in arranged) LetOwnersArrange(place.ToList(), ZoneType.Library, place.Key);
        }

        /// <summary>
        /// For cards that went to the same place of their owner's library or to the same graveyard at the same time (401.4 and 404.3). It hardly
        /// ever matters how cards lie in a graveyard, so that is only asked when a player knows of a card that looks at it.
        /// </summary>
        private void LetOwnersArrange(IReadOnlyList<CardInstance> cards, ZoneType zone, bool isBottom)
        {
            foreach (var player in State.TurnOrderFrom(State.ActivePlayerId))
            {
                // A commander whose owner is still being asked may join the others.
                var own = cards.Where(c => c.OwnerId == player.PlayerId && !c.IsToken && !c.HasLeftGame && (c.Zone == zone || IsAwaitingMove(c))).ToList();
                if (CardOrders.CountNames(own) < 2 || (zone == ZoneType.Graveyard && !State.IsOrderNoticed(player.PlayerId, zone))) continue;
                var order = new OpenOrder(player.PlayerId, zone, isBottom, State.Resolving?.Name);
                foreach (var card in own.Where(c => !IsAwaitingMove(c))) order.Add(card);
                State.OpenOrders.Add(order);
            }
        }

        private void AskAboutOrder()
        {
            var open = State.OpenOrders[0];
            var owner = State.GetPlayer(open.OwnerId);
            var left = owner.HasLost ? new List<CardInstance>() : open.FindLeft(State);
            // The same card twice can lie either way.
            if (open.IsDone || CardOrders.CountNames(left) < 2)
            {
                State.OpenOrders.RemoveAt(0);
                if (open.Chosen.Count > 0 && !owner.HasLost) Arrange(owner.MutableZone(open.Zone), open.Chosen.Concat(left).ToList(), isUpwards: open.Zone == ZoneType.Graveyard);
                return;
            }
            var place = open.Zone == ZoneType.Graveyard ? "in your graveyard" : open.IsBottom ? "on the bottom of your library" : "on top of your library";
            var question = open.Chosen.Count == 0 ? $"which of these cards lies highest {place}?" : $"which one lies below {open.Chosen.Last().Name} {place}?";
            var options = left.Select(c => new ChoiceOption(c.Name, c.InstanceId)).ToList();
            if (open.Chosen.Count == 0 || left.Count > 2) options.Add(new ChoiceOption(open.Chosen.Count == 0 ? "Any order" : "The rest in any order"));
            Ask(ChoiceType.CardOrder, owner, open.Cause == null ? Wording.Capitalize(question) : $"{open.Cause}: {question}", options);
        }

        /// <summary>Exchanges the places of cards in a library or graveyard, whatever lies between them.</summary>
        /// <param name="zone">Where they are.</param>
        /// <param name="cards">From the highest to the lowest.</param>
        /// <param name="isUpwards">The highest card is the last one of the zone and not the first.</param>
        private void Arrange(List<CardInstance> zone, List<CardInstance> cards, bool isUpwards)
        {
            var places = cards.Select(c => zone.IndexOf(c)).OrderBy(i => isUpwards ? -i : i).ToList();
            for (var i = 0; i < cards.Count; i++) zone[places[i]] = cards[i];
            State.Touch();
        }

        private bool IsAwaitingMove(CardInstance card) => State.CommanderMoves.Any(m => m.CardId == card.InstanceId);

        private void AskAboutCommanderMove()
        {
            var move = State.CommanderMoves[0];
            var card = State.GetCard(move.CardId);
            var place = move.Destination == ZoneType.Hand ? "hand" : "library";
            Ask(ChoiceType.CommanderRedirect, State.GetPlayer(card.OwnerId),
                $"{card.Name} would go to your {place}. Put it into the command zone instead?", new[]
                {
                    new ChoiceOption("Put it into the command zone"),
                    new ChoiceOption($"Let it go to your {place}")
                }, card.InstanceId);
        }

        /// <summary>Puts a card of a library that has just been shuffled somewhere among the others.</summary>
        private void MixIn(CardInstance card)
        {
            if (card.Zone != ZoneType.Library) return;
            var library = State.GetPlayer(card.OwnerId).MutableZone(ZoneType.Library);
            library.Remove(card);
            library.Insert(State.Random.Next(library.Count + 1), card);
            State.Touch();
        }

        private void Shuffle(PlayerState player)
        {
            foreach (var move in State.CommanderMoves.Where(m => m.Destination == ZoneType.Library && State.GetCard(m.CardId).OwnerId == player.PlayerId)) move.IsShuffled = true;
            State.Random.Shuffle(player.MutableZone(ZoneType.Library));
            State.OpenOrders.RemoveAll(o => o.OwnerId == player.PlayerId && o.Zone == ZoneType.Library);
            State.Touch();
            WriteLog($"{player.Name} shuffles their library.");
        }
    }
}

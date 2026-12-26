using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Permanents that enter the battlefield, phase out and in, or become copies, and cards that return from exile.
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

        // ---------------------------------------------------------------- Phasing

        void IGameEffects.PhaseOut(IReadOnlyList<int> cardIds, CardInstance until, bool returnsTapped)
        {
            var leaving = FindCards(cardIds).Where(c => c.Zone == ZoneType.Battlefield).Distinct().ToList();
            var moment = new object();
            // What is attached to them goes along, and so does what is attached to that.
            for (var i = 0; i < leaving.Count; i++) leaving.AddRange(State.Battlefield.Where(c => c.AttachedToId == leaving[i].InstanceId && !leaving.Contains(c)).ToList());
            foreach (var card in leaving)
            {
                var host = card.AttachedToId is int hostId && State.TryGetCard(hostId, out var found) ? found : null;
                card.Phased = new PhasedStatus(card.ControllerId, host, isIndirect: leaving.Contains(host));
                if (until != null && !card.Phased.IsIndirect) State.LinkedPhases.Add((card, until, until.ZoneChangeCount, returnsTapped));
                State.Combat?.Remove(card.InstanceId);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Remove(card);
                State.GetPlayer(card.OwnerId).MutableZone(ZoneType.PhasedOut).Add(card);
                card.Zone = ZoneType.PhasedOut;
            }
            State.Touch();
            if (leaving.Count > 0) RaisePhasing(leaving, isOut: true);
            foreach (var card in leaving) Trigger(new TriggerEvent(TriggerType.PhasesOut) { Card = card, PlayerId = card.ControllerId, Moment = moment });
        }

        private void RaisePhasing(IReadOnlyCollection<CardInstance> cards, bool isOut) =>
            Raise(new PermanentsPhased(cards.Select(c => c.InstanceId).ToList(), isOut), $"{string.Join(", ", cards.Select(c => c.Name))} {(cards.Count == 1 ? "phases" : "phase")} {(isOut ? "out" : "in")}.");

        /// <summary>Without the cards of players who have left the game, who took them along (702.26k).</summary>
        private List<CardInstance> FindPhasedOut() => State.Players.SelectMany(p => p.MutableZone(ZoneType.PhasedOut)).Where(c => !c.HasLeftGame).ToList();

        /// <summary>
        /// The first thing in an untap step: this player's permanents with phasing phase out, and at the same moment those come back that phased
        /// out under the player's control, whoever controls them now (502.1 and 702.26a).
        /// </summary>
        private void TakeTurnsPhasing(PlayerState player)
        {
            var returning = FindPhasedOut().Where(c => !IsWaitingForHost(c) && (c.Phased == null ? c.ControllerId : c.Phased.UnderPlayerId ?? player.PlayerId) == player.PlayerId && State.LinkedPhases.All(l => l.Card != c)).ToList();
            var leaving = player.Battlefield.Where(c => c.HasKeyword(Keyword.Phasing)).Select(c => c.InstanceId).ToList();
            if (leaving.Count > 0) ((IGameEffects)this).PhaseOut(leaving);
            PhaseIn(returning);
        }

        /// <summary>Whether it went along with a permanent that is still away. If that is gone for good, it comes back alone.</summary>
        private bool IsWaitingForHost(CardInstance card) => card.Phased?.IsIndirect == true && card.AttachedToId is int id && State.TryGetCard(id, out var host) && host.Zone == ZoneType.PhasedOut &&
            !host.HasLeftGame && host.ZoneChangeCount == card.Phased.HostZoneChanges;

        /// <summary>Nothing enters the battlefield by this, so no such ability triggers and no counters are lost.</summary>
        private void PhaseIn(List<CardInstance> returning)
        {
            var away = FindPhasedOut();
            // What went along with something comes back together with it, whoever controls it.
            for (var i = 0; i < returning.Count; i++) returning.AddRange(away.Where(c => c.Phased?.IsIndirect == true && c.AttachedToId == returning[i].InstanceId && !returning.Contains(c)).ToList());
            if (returning.Count == 0) return;
            foreach (var card in returning)
            {
                State.GetPlayer(card.OwnerId).MutableZone(ZoneType.PhasedOut).Remove(card);
                State.GetPlayer(card.ControllerId).MutableZone(ZoneType.Battlefield).Add(card);
                card.Zone = ZoneType.Battlefield;
            }
            foreach (var card in returning)
            {
                // It is still attached if that is the same object as before (702.26i). State-based actions do the rest.
                if (card.AttachedToId is int id && !(State.TryGetCard(id, out var host) && host.Zone == ZoneType.Battlefield && (card.Phased == null || host.ZoneChangeCount == card.Phased.HostZoneChanges))) card.AttachedToId = null;
                if (card.AttachedToPlayerId is int cursed && State.GetPlayer(cursed).HasLost) card.AttachedToPlayerId = null;
                card.Phased = null;
                // The copy of its spell was gone in the meantime (723.3c).
                if (card.IsPrepared) AddPreparedCopy(card);
            }
            State.Touch();
            RaisePhasing(returning, isOut: false);
            var moment = new object();
            foreach (var card in returning) Trigger(new TriggerEvent(TriggerType.PhasesIn) { Card = card, PlayerId = card.ControllerId, Moment = moment });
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
            PhaseIn(links.Select(l => l.Card).Intersect(FindPhasedOut()).ToList());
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
            var before = (game.AsItEnters, game.CountersForEntering, game.EntersTapped, game.IsEnteringWithoutAbilities, game.EntersEnchanting, game.EntersAttachedTo);
            (game.AsItEnters, game.CountersForEntering, game.EntersTapped, game.IsEnteringWithoutAbilities, game.EntersEnchanting, game.EntersAttachedTo) = (null, null, null, false, null, null);
            while (HasCardsToReturn())
            {
                foreach (var request in ReturnNextExiledCards()) yield return request;
            }
            (game.AsItEnters, game.CountersForEntering, game.EntersTapped, game.IsEnteringWithoutAbilities, game.EntersEnchanting, game.EntersAttachedTo) = before;
        }

        private IEnumerable<ChoiceRequest> ReturnToBattlefield(IReadOnlyList<CardInstance> cards)
        {
            foreach (var request in EnterTogether(cards, (card, entered) => EnterBattlefield(card, card.OwnerId, false, 0, text: $"{card.Name} returns to the battlefield.", entered: entered))) yield return request;
        }

        void IGameEffects.Mill(IReadOnlyList<int> cardIds) => MillCards(FindCards(cardIds));

        private void MillCards(IReadOnlyList<CardInstance> cards)
        {
            Begin(new CardMove(cards, ZoneType.Graveyard)
            {
                Cause = MoveCause.Milled,
                WhenDone = () =>
                {
                    foreach (var card in cards) Trigger(new TriggerEvent(TriggerType.Mills) { Card = card, PlayerId = card.OwnerId, Moment = cards });
                }
            });
        }

        int IGameEffects.FindScryCount(int playerId, int count) => ReplaceAmount(ReplacementType.Scry, playerId, count);

        // Whoever mills because of somebody else wants to keep their cards.
        int IGameEffects.FindMillCount(int playerId, int count) => count <= 0 ? 0 : ReplaceAmount(ReplacementType.Mill, playerId, count, wantsFew: ActingPlayerId != playerId);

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
            CountCounters(card, type, amount, card.ControllerId, WithItself(card, together));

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
        /// <param name="isPlayed">For a land that a player plays.</param>
        private IEnumerable<ChoiceRequest> EnterBattlefield(CardInstance card, int controllerId, bool isTapped, int faceIndex, StackItem spell = null, string text = null,
            CardCharacteristics copiedFace = null, List<CardInstance> entered = null, CopyChanges changes = null, int plusOneCounters = 0, bool isPlayed = false)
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
                    var ask = ChoiceRequest.ForCards(controllerId, $"{face.Name}: {word} {Wording.One(price.Cards.Text)}{(price.Count == 1 ? "" : $" ({given.Count + 1} of {price.Count})")} for it to enter, or it goes to the graveyard.", possible, (price.IsDiscard ? "Discard" : "Sacrifice") + " {0}", price.IsOptional ? $"Put {face.Name} into the graveyard" : null);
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
            if (hasOwnRules && face.Behavior.Enters?.BeforeChoosing is Effect before)
            {
                foreach (var request in before.Run(ContextOf(card, controllerId))) yield return request;
            }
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

            int? attachTo = ((IGameEffects)this).EntersAttachedTo?.Invoke(card)?.InstanceId;
            int? enchantedPlayerId = null;
            // Some effects make an Aura of a card that is none.
            var enchantGiven = card.IsToken ? null : ((IGameEffects)this).EntersEnchanting;
            var enchant = enchantGiven ?? (face.HasType("Aura") ? face.Behavior.Enchant : null);
            if (enchant != null && attachTo == null)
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
                    FindProtectors(face.HasType("Siege"), controllerId).Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
                yield return ask;
                protectorId = ask.Value;
            }

            var rule = hasOwnRules ? face.Behavior.Enters : null;
            var enterContext = spell != null ? new EffectContext(this, spell, spell.LegalTargets) : rule?.First != null || rule?.MayTapFor != null ? ContextOf(card, controllerId) : new EffectContext(State, card, controllerId);
            enterContext.ChosenType = chosenType;
            if (entered != null) enterContext.EntersWith = entered;
            foreach (var request in rule?.First?.Run(enterContext) ?? Enumerable.Empty<ChoiceRequest>()) yield return request;
            isTapped |= spell?.ManaGifts.Any(g => g.EntersTapped) == true || CastingOption.Includes(spell?.CastingOption, "Sneak");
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
                // It does not matter which of the cards that enter together from a hand is there first, because all of them can still be revealed.
                var cards = player.Hand.Union(_arriving.FromHand.Where(c => c.OwnerId == controllerId)).Concat(rule.IsBeheld ? player.Battlefield.Where(c => entered?.Contains(c) != true) : Enumerable.Empty<CardInstance>())
                    .Where(c => c != card && rule.RevealToEnterUntapped.Matches(c, enterContext)).ToList();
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
                if (State.IsMoveOpen) yield return null;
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
            var isTappedByEffect = isTapped || ((IGameEffects)this).EntersTapped?.Invoke(card) == true;
            card.IsTapped = (isTappedByEffect || FindReplacements(ReplacementType.EntersTapped, controllerId, card, newcomers).Any()) && !FindReplacements(ReplacementType.EntersUntapped, controllerId, card, newcomers).Any();
            rule?.Does?.Invoke(this, card);
            card.ProtectorId = protectorId;
            card.CastingOption = spell?.CastingOption;
            card.GiftedPlayerId = spell?.GiftedPlayerId;
            card.Given = spell?.Given;
            card.HasSuspendHaste = CastingOption.Includes(spell?.CastingOption, Suspend.Name);
            card.TimesPaid = spell?.TimesPaid;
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
            if (attachTo != null && enchant != null && enchant.Zone != ZoneType.Battlefield) card.AttachedToId = attachTo;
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
            gets.AddRange(FindCountersOfEffect(card));
            if (plusOneCounters > 0) gets.Add((CounterType.PlusOnePlusOne, plusOneCounters));
            gets.AddRange(FindCountersForEntering(card, entered));
            foreach (var request in ChooseAsItEnters(card, rule, gets, entered)) yield return request;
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
            if (CastingOption.Includes(spell?.CastingOption, "Sneak") && spell.PaidCards.FirstOrDefault(p => p.Kind == CostKind.ReturnToHand).Card is CardSnapshot unblocked) ((IGameEffects)this).PutIntoAttack(card.InstanceId, unblocked.Attacks);
            if (entered == null) AnnounceEntering(card, isPlayed: isPlayed);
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
        /// <param name="doneBy">Who puts the counters there. That is its controller, unless the effect says something else (122.6a).</param>
        private void GiveOnEntering(CardInstance card, IEnumerable<(string Type, int Amount)> gets, IReadOnlyCollection<CardInstance> together, int lessLoyalty = 0, int? doneBy = null)
        {
            PutTogether(new object(), () =>
            {
                foreach (var (type, amount) in gets.GroupBy(g => g.Type).Select(g => (g.Key, g.Sum(o => o.Amount))).ToList())
                {
                    var number = CountCounters(card, type, amount, doneBy ?? card.ControllerId, WithItself(card, together));
                    // Its controller decides whether these are taken away before or after the number is changed, and wants the higher one.
                    if (type == CounterType.Loyalty && lessLoyalty > 0) number = Math.Max(0, Math.Max(number - lessLoyalty, CountOnEntering(card, type, Math.Max(0, amount - lessLoyalty), together)));
                    ChangeCounters(card, type, number, doneBy ?? card.ControllerId);
                }
            });
        }

        /// <summary>For "return it to the battlefield with a +1/+1 counter on it".</summary>
        private IEnumerable<(string Type, int Amount)> FindCountersOfEffect(CardInstance card) => ((IGameEffects)this).CountersForEntering?.Invoke(card) ?? Enumerable.Empty<(string Type, int Amount)>();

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
                var count = active.Ability.Replacement.AmountFor?.Invoke(card) ?? State.Before(WithItself(card, together), () => active.Ability.Replacement.Amount.Evaluate(context));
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
        /// <param name="isPlayed">Whether it is a land that was played.</param>
        private void AnnounceEntering(CardInstance card, object moment = null, bool isPlayed = false)
        {
            card.EnteredWith = moment ?? card;
            CheckBlessingAndStory(State.GetPlayer(card.ControllerId));
            Trigger(new TriggerEvent(TriggerType.EntersBattlefield) { Card = card, PlayerId = card.ControllerId, Moment = moment, CameFrom = card.CameFrom, IsPlayed = isPlayed });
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
            if (!card.IsAura && !card.IsEquipment && !card.IsFortification) return;
            if (to.IsProtectedFrom(card) || (card.IsCreature && !card.Face.Behavior.IsReconfigurable) || (card.IsEquipment && !to.IsCreature && !MakesCreature(card)) || !MayAttachTo(card, to)) return;
            if (card.IsFortification && !to.Effective.HasType("Land")) return;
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
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Cards that go from one zone to another, what may happen to them instead, and what somebody has to decide before that.
    public sealed partial class GameEngine
    {
        // ---------------------------------------------------------------- Events that wait for a decision

        /// <summary>What a player has to decide about an event before it happens.</summary>
        private sealed class HeldQuestion
        {
            public HeldQuestion(ChoiceType type, PlayerState player, string prompt, IEnumerable<ChoiceOption> options, Action<ChoiceOption> answer, int? cardId = null)
            {
                (Type, Player, Prompt, Options, Answer, CardId) = (type, player, prompt, options.ToList(), answer, cardId);
            }

            public ChoiceType Type { get; }
            public PlayerState Player { get; }
            public string Prompt { get; }
            public IReadOnlyList<ChoiceOption> Options { get; }

            /// <summary>Remembers the answer. The event goes on only when nothing else is open about it.</summary>
            public Action<ChoiceOption> Answer { get; }
            public int? CardId { get; }
        }

        private HeldQuestion _heldQuestion;

        /// <summary>Lets something happen at once, or as soon as everybody has decided what they have to decide about it.</summary>
        private void Begin(HeldEvent what)
        {
            if (FindQuestion(what) == null && !IsHeldForTest(what)) Finish(what);
            else State.HeldEvents.Add(what);
        }

        /// <summary>See <see cref="GameOptions.HoldsMoves"/>. Draws are left out, because miracle looks at the card right away.</summary>
        private bool IsHeldForTest(HeldEvent what) => _options.HoldsMoves && _isRunning && !_isDrawing &&
            (!(what is CardMove move) || move.Destination == ZoneType.Graveyard || move.Destination == ZoneType.Hand || move.Destination == ZoneType.Library);

        private bool _isDrawing;

        private void ContinueHeldEvent()
        {
            var held = State.HeldEvents[0];
            if (FindQuestion(held) is HeldQuestion question)
            {
                AskAbout(question);
                return;
            }
            // What follows from it comes before what waited behind it.
            var others = State.HeldEvents.Skip(1).ToList();
            State.HeldEvents.Clear();
            Finish(held);
            State.HeldEvents.AddRange(others);
        }

        private void AskAbout(HeldQuestion question)
        {
            _heldQuestion = question;
            Ask(question.Type, question.Player, question.Prompt, question.Options, question.CardId);
        }

        /// <summary>The next thing that somebody has to decide, in turn order (101.4), or null.</summary>
        private HeldQuestion FindQuestion(HeldEvent what) => what is CardMove move ? FindQuestion(move) : what is HeldDamage damage ? FindQuestion(damage) : FindQuestion((Destruction)what);

        private void Finish(HeldEvent what)
        {
            if (what is CardMove move) Finish(move);
            else if (what is HeldDamage damage) Finish(damage);
            else Finish((Destruction)what);
        }

        // ---------------------------------------------------------------- Moving cards

        /// <summary>Moves a card, unless somebody has to decide about that first.</summary>
        internal void MoveCard(CardInstance card, ZoneType destination, bool toBottom = false, int faceIndex = 0, int? controllerId = null, string text = null)
        {
            if (text != null) WriteLog(text);
            MoveTogether(new[] { card }, destination, toBottom, faceIndex, controllerId);
            if (card.Zone == ZoneType.Battlefield) GivePrintedCounters(card);
        }

        /// <summary>
        /// Moves cards at the same moment. When somebody has to decide about one of them, all of them stay where they are until then:
        /// a commander may go to the command zone instead of a hand or library, and of several effects that send a card somewhere
        /// else than to the graveyard its controller chooses one.
        /// </summary>
        private void MoveTogether(IReadOnlyList<CardInstance> cards, ZoneType destination, bool toBottom = false, int faceIndex = 0, int? controllerId = null, object moment = null, MoveCause cause = MoveCause.Other) =>
            Begin(new CardMove(cards, destination, moment) { ToBottom = toBottom, FaceIndex = faceIndex, ControllerId = controllerId, Cause = cause });

        private HeldQuestion FindQuestion(CardMove move)
        {
            if (move.Destination != ZoneType.Graveyard && move.Destination != ZoneType.Hand && move.Destination != ZoneType.Library) return null;
            var cards = move.FindCards();
            if (move.Destination == ZoneType.Graveyard)
            {
                foreach (var player in State.TurnOrderFrom(State.ActivePlayerId))
                {
                    var own = cards.Where(c => FindWhoDecides(c) == player.PlayerId).ToList();
                    if (own.Count > 0 && (AskAboutTop(move, own, player) ?? AskWhatHappensInstead(move, own, player)) is HeldQuestion question) return question;
                }
            }
            var commanders = cards.Where(c => c.IsCommander).Select(c => (Card: c, Part: c.MergedCards.Count > 0 ? c.CommanderPart : c)).Where(c => !move.ToCommandZone.ContainsKey(c.Part)).ToList();
            if (commanders.Count == 0) return null;
            return State.TurnOrderFrom(State.ActivePlayerId).SelectMany(p => commanders.Where(c => c.Part.OwnerId == p.PlayerId)).Select(c => AskAboutCommander(move, c.Card, c.Part)).FirstOrDefault(q => q != null);
        }

        private static int FindWhoDecides(CardInstance card) => card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Stack ? card.ControllerId : card.OwnerId;

        /// <summary>903.9b. Of a merged permanent only the card that is the commander goes there (903.9c).</summary>
        private HeldQuestion AskAboutCommander(CardMove move, CardInstance card, CardInstance part)
        {
            var destination = FindDestination(move, card).Zone;
            if (destination != ZoneType.Hand && destination != ZoneType.Library) return null;
            var place = destination == ZoneType.Hand ? "hand" : "library";
            return new HeldQuestion(ChoiceType.CommanderRedirect, State.GetPlayer(part.OwnerId), $"{part.Name} would go to your {place}. Put it into the command zone instead?", new[]
            {
                new ChoiceOption("Put it into the command zone", value: 1), new ChoiceOption($"Let it go to your {place}")
            }, answer => move.ToCommandZone[part] = answer.Value == 1, part.InstanceId);
        }

        /// <summary>Where a card goes, after everything that changes that.</summary>
        private (ZoneType Zone, bool ToBottom, Detour By) FindDestination(CardMove move, CardInstance card)
        {
            if (move.Destination == ZoneType.Graveyard)
            {
                if (move.OnTop.Contains(card)) return (ZoneType.Library, false, null);
                var detours = FindDetours(card, move);
                if (detours.Count == 0) return (ZoneType.Graveyard, false, null);
                move.Chosen.TryGetValue(card, out var chosen);
                var detour = detours.Find(d => d.Kind.Equals(chosen)) ?? detours[0];
                return (detour.Zone, detour.ToBottom, detour);
            }
            return IsExiledAnyway(card) && move.Destination != ZoneType.Battlefield ? (ZoneType.Exile, false, null) : (move.Destination, move.ToBottom || move.Under?.Contains(card) == true, null);
        }

        /// <summary>
        /// Abilities that trigger when permanents leave look back in time, so they are found while everything is still in place, and see each other.
        /// </summary>
        private void Finish(CardMove move)
        {
            var moment = move.Moment;
            var cards = move.FindCards();
            // Cards that go on top of a library are put there from the last to the first, so that they keep their order.
            if (move.Destination == ZoneType.Library && !move.ToBottom) cards.Reverse();
            var moves = cards.OrderBy(c => move.OnTop.IndexOf(c)).Select(c =>
            {
                var (zone, toBottom, by) = FindDestination(move, c);
                var isRedirected = c.MergedCards.Count == 0 && move.ToCommandZone.TryGetValue(c, out var isWanted) && isWanted;
                return (Card: c, To: isRedirected ? ZoneType.Command : zone, ToBottom: toBottom, By: by);
            }).ToList();
            foreach (var (card, _, _, _) in moves.Where(m => m.To == ZoneType.Command && move.Destination != ZoneType.Command)) WriteLog($"{card.Name} goes to the command zone instead.");
            // Nobody gets to see what is discarded onto a library.
            foreach (var card in move.OnTop.Where(cards.Contains)) WriteLog($"{(move.IsDiscard ? "A discarded card" : card.Name)} goes on top of {State.GetPlayer(card.OwnerId).Name}'s library instead of into the graveyard.");
            foreach (var (_, _, _, by) in moves.Where(m => m.By?.Log != null)) WriteLog(by.Log);
            foreach (var group in moves.Where(m => m.To == ZoneType.Exile && m.By?.Source.Source != null).GroupBy(m => m.By.Source.Source))
            {
                WriteLog($"{group.Key.Name} exiles {(group.Count() > 5 ? Wording.Count(group.Count(), "card") : string.Join(", ", group.Select(m => m.Card.Name)))} instead.");
            }
            foreach (var (card, to, _, _) in moves)
            {
                if (card.Zone != ZoneType.Battlefield || to == ZoneType.Battlefield) continue;
                var snapshot = card.LastKnown = new CardSnapshot(card)
                {
                    Attachments = card.FindAttachments().ToList(), AttachedIds = State.Battlefield.Where(o => o.AttachedToId == card.InstanceId).Select(o => o.InstanceId).ToList()
                };
                if (card.AttachedToId is int hostId && State.TryGetCard(hostId, out var host) && host.Zone == ZoneType.Battlefield) snapshot.Host = (host, host.ZoneChangeCount);
                if (to == ZoneType.Graveyard && card.IsCreature) Raise(new CreatureDied(card.InstanceId, card.ControllerId));
                if (to == ZoneType.Graveyard) Trigger(new TriggerEvent(TriggerType.Dies) { Card = card, Snapshot = snapshot, PlayerId = card.ControllerId, Moment = moment });
                Trigger(new TriggerEvent(TriggerType.LeavesBattlefield) { IsDeath = to == ZoneType.Graveyard, MovesTo = to, Card = card, Snapshot = snapshot, PlayerId = card.ControllerId, Moment = moment, CrafterId = _crafterId });
                EndLinkedExiles(card);
            }
            // What did something else to a card, as it was before anything moves.
            var causes = moves.Where(m => m.By?.Source.Source != null).Select(m => (m.Card, By: m.By.Source, Before: new CardSnapshot(m.By.Source.Source), Was: new CardSnapshot(m.Card))).ToList();
            var parts = moves.Select(m => (m.To, m.ToBottom, Cards: m.Card.MergedCards.Append(m.Card).ToList())).ToList();
            foreach (var (card, to, toBottom, _) in moves)
            {
                Relocate(card, to, toBottom, move.FaceIndex, move.ControllerId ?? card.OwnerId, moment: moment, cause: move.IsDiscard && move.OnTop.Contains(card) ? MoveCause.DiscardedUnseen : move.Cause);
            }
            if (move.CardsAbove > 0) foreach (var (card, _, _, _) in moves.Where(m => m.Card.Zone == ZoneType.Library)) PutUnder(card, move.CardsAbove);
            foreach (var part in move.ToCommandZone.Where(p => p.Value).Select(p => p.Key).Where(p => p.Zone == ZoneType.Hand || p.Zone == ZoneType.Library).ToList())
            {
                WriteLog($"{part.Name} goes to the command zone instead.");
                Relocate(part, ZoneType.Command, false, 0, part.OwnerId, moment: moment);
            }
            if (move.Destination == ZoneType.Graveyard) LetOwnersArrange(parts.Where(p => p.To == ZoneType.Graveyard).SelectMany(p => p.Cards).ToList(), ZoneType.Graveyard, false);
            if (move.Destination == ZoneType.Library && !move.IsInOrder)
            {
                foreach (var isBottom in new[] { false, true }) LetOwnersArrange(parts.Where(p => p.To == ZoneType.Library && p.ToBottom == isBottom).SelectMany(p => p.Cards).ToList(), ZoneType.Library, isBottom);
            }
            foreach (var (card, by, before, was) in causes) FinishDetour(card, by, before, was);
            foreach (var (card, _, _, by) in moves.Where(m => m.By?.Then != null && m.Card.Zone == m.By.Zone)) by.Then(card);
            // A library is shuffled even if its card goes to the command zone (701.24c).
            foreach (var ownerId in moves.Where(m => m.By?.IsShuffled == true).Select(m => m.Card.OwnerId).Concat(move.Shuffled).Distinct().ToList()) Shuffle(State.GetPlayer(ownerId));
            foreach (var (card, _, _, _) in moves.Where(m => m.To == ZoneType.Battlefield)) AnnounceEntering(card, moment);
            move.WhenDone?.Invoke();
        }

        /// <summary>For a card that has just been put on top of a library: puts it under some of those that were there.</summary>
        private void PutUnder(CardInstance card, int cardsAbove)
        {
            var library = State.GetPlayer(card.OwnerId).MutableZone(ZoneType.Library);
            library.Remove(card);
            library.Insert(Math.Min(cardsAbove, library.Count), card);
            State.Touch();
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
            var written = from == ZoneType.Stack && destination == ZoneType.Battlefield ? card.TextChanges : Array.Empty<TextChange>();
            card.ResetForZoneChange();
            foreach (var change in written) card.ChangeText(change);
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
            if (destination == ZoneType.Library && from != ZoneType.Library && !card.IsToken) Trigger(new TriggerEvent(TriggerType.PutIntoLibrary) { Card = card, PlayerId = card.OwnerId, Moment = moment ?? State.Resolving, CameFrom = from });
            if (destination == ZoneType.Exile && !card.IsToken) Trigger(new TriggerEvent(TriggerType.PutIntoExile) { Card = card, PlayerId = card.OwnerId, Moment = moment ?? State.Resolving, CameFrom = from });
            if (destination == ZoneType.Graveyard && !card.IsToken) Trigger(new TriggerEvent(TriggerType.PutIntoGraveyard) { Card = card, PlayerId = card.OwnerId, Moment = moment, CameFrom = from, IsFromBattlefield = from == ZoneType.Battlefield || from == ZoneType.Merged });
            // All cards of a merged permanent go where it goes (731.3).
            foreach (var part in parts) Relocate(part, destination, toBottom, 0, part.OwnerId, moment: moment);
            if (destination == ZoneType.Exile) card.ExiledWith = parts.Where(p => !p.IsToken).Select(p => (p, p.ZoneChangeCount)).ToList();
        }

        /// <summary>Whether a card is on its way somewhere else, and only waits until somebody has decided about it.</summary>
        private bool IsAwaitingMove(CardInstance card) => State.HeldEvents.Any(e => e is CardMove && e.Contains(card));

        private void Shuffle(PlayerState player)
        {
            // What is still on its way there is shuffled into it.
            if (State.HeldEvents.OfType<CardMove>().LastOrDefault(m => m.Destination == ZoneType.Library && m.FindCards().Any(c => c.OwnerId == player.PlayerId || c.MergedCards.Any(p => p.OwnerId == player.PlayerId))) is CardMove coming)
            {
                coming.Shuffled.Add(player.PlayerId);
                return;
            }
            State.Random.Shuffle(player.MutableZone(ZoneType.Library));
            State.OpenOrders.RemoveAll(o => o.OwnerId == player.PlayerId && o.Zone == ZoneType.Library);
            State.Touch();
            WriteLog($"{player.Name} shuffles their library.");
        }

        // ---------------------------------------------------------------- Instead of the graveyard

        /// <summary>One thing that happens to a card instead of going to a graveyard.</summary>
        private sealed class Detour
        {
            public Detour(ZoneType zone, string text)
            {
                (Zone, Text, Kind) = (zone, text, zone);
            }

            public ZoneType Zone { get; }
            public bool ToBottom { get; set; }
            public bool IsShuffled { get; set; }

            /// <summary>What the player reads who chooses.</summary>
            public string Text { get; }

            /// <summary>What everybody reads when it happens, or null.</summary>
            public string Log { get; set; }

            /// <summary>The ability that does it, or nothing for what the card says about itself and for effects that are about this card alone.</summary>
            public ActiveStatic Source { get; set; }

            /// <summary>What follows once the card is there, or null.</summary>
            public Action<CardInstance> Then { get; set; }

            /// <summary>Greater than zero when something good comes along for the player who chooses, less when it is good for somebody else, and zero for nothing.</summary>
            public int Worth { get; set; }

            /// <summary>The same for those between which there is nothing to choose.</summary>
            public object Kind { get; set; }
        }

        /// <summary>For flashback and unearth: "If it would leave the battlefield, exile it instead of putting it anywhere else."</summary>
        private static bool IsExiledAnyway(CardInstance card) => (card.Zone == ZoneType.Stack && card.IsExiledFromStack) || (card.Zone == ZoneType.Battlefield && card.IsExiledWhenLeaving);

        /// <summary>
        /// What may happen to a card instead of going to a graveyard, or nothing. With several effects its controller chooses one (616.1), and its
        /// owner when nobody controls it. Those that nobody would choose are left out: whoever plays Rest in Peace against Kalitas gives them no Zombie.
        /// </summary>
        private List<Detour> FindDetours(CardInstance card, CardMove move)
        {
            var (isPermanent, isSpell, chooserId) = (card.Zone == ZoneType.Battlefield, card.Zone == ZoneType.Stack, FindWhoDecides(card));
            var whose = card.OwnerId == chooserId ? "your" : "its owner's";
            var all = new List<Detour>();
            if (IsExiledAnyway(card) || (isPermanent && (card.IsExiledIfDying || card.GetCounters(CounterType.Finality) > 0))) all.Add(new Detour(ZoneType.Exile, "Exile it"));
            foreach (var end in card.Ends.Where(e => isSpell && !e.OnlyAsItResolves))
            {
                all.Add(end.Zone == ZoneType.Library ? new Detour(ZoneType.Library, $"Put it on the bottom of {whose} library") { ToBottom = true, Kind = "bottom" } : new Detour(end.Zone, "Exile it"));
            }
            if (move.Resolved != null) all.AddRange(FindOwnDetours(card, move.Resolved, whose));
            foreach (var by in FindReplacers(ReplacementType.ExileInsteadOfGraveyard, card.OwnerId, card))
            {
                var what = by.Ability.Replacement;
                if ((what.OnlyCards && card.IsToken) || (what.OnlyFromBattlefield && !isPermanent)) continue;
                var isMore = what.HasMore || by.Source.Face.OracleText.IndexOf("exiled with", StringComparison.OrdinalIgnoreCase) >= 0;
                all.Add(new Detour(ZoneType.Exile, $"{by.Source.Name}: {by.Ability.Text}")
                {
                    Source = by, Worth = !isMore ? 0 : by.ControllerId == chooserId ? 1 : -1, Kind = !isMore ? ZoneType.Exile : what.CounterType ?? (object)(by.ControllerId, by.Ability.Text)
                });
            }
            // A permanent has to have its own ability at that moment.
            var behavior = (isPermanent ? card.Face : card.GetFace(0)).Behavior;
            if (!isPermanent || !card.Effective.HasLostAbilities)
            {
                if (behavior.ExiledInsteadOfGraveyard || (behavior.ExiledInsteadOfDying && isPermanent && card.IsCreature)) all.Add(new Detour(ZoneType.Exile, "Exile it"));
                if (behavior.ShufflesInsteadOfGraveyard) all.Add(new Detour(ZoneType.Library, $"Shuffle it into {whose} library") { IsShuffled = true });
            }
            // First into exile, and from there it can be cast (702.35a).
            if (move.IsDiscard && card.Face.Behavior.Madness != null)
            {
                all.Add(new Detour(ZoneType.Exile, "Exile it, so that you may cast it for its madness cost")
                {
                    Kind = "Madness", Worth = 1, Then = c => AddTrigger(new TriggeredAbility("Madness", new TriggerCondition(TriggerType.Discards, TriggerSubject.Source),
                        new Mode("Cast it for its madness cost, or put it into your graveyard.", new CastForMadness())), c, new TriggerEvent(TriggerType.Discards) { Card = c, PlayerId = c.OwnerId })
                });
            }
            if (all.Count < 2) return all;
            // This one still counts when something else was chosen first.
            if (IsExiledAnyway(card)) all.RemoveAll(d => d.Zone != ZoneType.Exile);
            // A token is gone wherever it goes.
            return all.Where(d => d.Worth == all.Max(o => o.Worth)).GroupBy(d => card.IsToken && d.Worth == 0 ? ZoneType.Exile : d.Kind).Select(same => same.First()).OrderBy(d => d.Zone == ZoneType.Exile ? 1 : 0).ToList();
        }

        /// <summary>For a spell that has resolved: what itself or something else says about the way it ends.</summary>
        private IEnumerable<Detour> FindOwnDetours(CardInstance card, StackItem spell, string whose)
        {
            if (CastingOption.Includes(spell.CastingOption, Keyword.Buyback)) yield return new Detour(ZoneType.Hand, $"Return it to {whose} hand (buyback)") { Kind = Keyword.Buyback, Worth = 1, Log = $"{card.Name} returns to its owner's hand." };
            // "Your graveyard" and "from your hand": not for a card of somebody else.
            if (spell.IsFromHandOf(spell.ControllerId) && (card.HasKeyword(Keyword.Rebound) || IsGivenRebound(spell, card)))
            {
                yield return new Detour(ZoneType.Exile, "Exile it, so that you may cast it once more in your next upkeep (rebound)") { Kind = Keyword.Rebound, Worth = 1, Log = $"{card.Name} rebounds.", Then = c => ReboundLater(c, spell.ControllerId) };
            }
            if (card.Face.HasType("Adventure"))
            {
                yield return new Detour(ZoneType.Exile, "Exile it, so that you may cast it later as what it is without the Adventure") { Kind = "Adventure", Worth = 1, Log = $"{card.GetFace(0).Name} goes on an adventure.", Then = c => c.AdventurerId = spell.ControllerId };
            }
            if (card.Face.HasType("Omen")) yield return new Detour(ZoneType.Library, $"Shuffle it into {whose} library (Omen)") { Kind = "Omen", Worth = 1, IsShuffled = true };
            foreach (var end in card.Ends.Where(e => e.OnlyAsItResolves && !(e.OnlyOwn && card.OwnerId != spell.ControllerId)))
            {
                var isToHand = end.Zone == ZoneType.Hand;
                yield return new Detour(end.Zone, isToHand ? $"{end.Cause}: put it into {whose} hand" : $"{end.Cause}: exile it{(end.CounterType == null ? "" : $" with {Wording.AddArticle(end.CounterType)} counter")}")
                {
                    Kind = end, Worth = end.ControllerId == spell.ControllerId ? 1 : -1, Log = isToHand ? $"{card.Name} returns to its owner's hand." : $"{card.Name} is exiled.", Then = c =>
                    {
                        if (end.CounterType != null) ((IGameEffects)this).AddCounters(c.InstanceId, end.CounterType, 1);
                        if (end.With != null) State.LinkedExiles.Add(new LinkedExile(end.With, c, false));
                        end.Then?.Invoke(c);
                    }
                };
            }
        }

        private HeldQuestion AskWhatHappensInstead(CardMove move, IReadOnlyList<CardInstance> cards, PlayerState player)
        {
            var open = cards.Where(c => !move.OnTop.Contains(c) && !move.Chosen.ContainsKey(c)).Select(c => (Card: c, Detours: FindDetours(c, move))).Where(c => c.Detours.Count > 1).ToList();
            if (open.Count == 0) return null;
            var (card, detours) = open[0];
            var same = open.Where(c => c.Detours.Select(d => d.Kind).SequenceEqual(detours.Select(d => d.Kind))).Select(c => c.Card).ToList();
            var options = detours.Select((d, i) => new ChoiceOption(d.Text, value: i)).ToList();
            if (same.Count > 1) options.AddRange(detours.Select((d, i) => new ChoiceOption($"The same for all {same.Count} cards: {d.Text}", value: detours.Count + i)));
            return new HeldQuestion(ChoiceType.InsteadOfGraveyard, player, $"{card.Name} would go to {(card.OwnerId == player.PlayerId ? "your" : "its owner's")} graveyard. What happens to it instead?", options, answer =>
            {
                foreach (var one in answer.Value < detours.Count ? new List<CardInstance> { card } : same) move.Chosen[one] = detours[answer.Value % detours.Count].Kind;
            }, card.InstanceId);
        }

        /// <summary>What else such an effect does: a counter on the card, a token, life, or an ability that triggers.</summary>
        private void FinishDetour(CardInstance card, ActiveStatic by, CardSnapshot before, CardSnapshot was)
        {
            var effect = by.Ability.Replacement;
            if (card.Zone == ZoneType.Exile && !card.IsToken)
            {
                if (effect.CounterType != null) card.AddCounters(effect.CounterType, 1);
                State.LinkedExiles.Add(new LinkedExile(before, card, false));
            }
            if (card.Zone == ZoneType.Exile) effect.AfterExile?.Invoke(this, card);
            if (effect.AlsoCreates != null) ((IGameEffects)this).CreateTokens(by.ControllerId, effect.AlsoCreates(new EffectContext(State, by.Source, by.ControllerId, before)), 1, false);
            if (effect.AlsoGainsLife > 0) ((IGameEffects)this).ChangeLife(by.ControllerId, effect.AlsoGainsLife);
            if (effect.WhenDone != null) State.PendingTriggers.Add(new PendingTrigger(effect.WhenDone, by.Source, by.ControllerId, null) { SourceSnapshot = before });
            effect.ExilesFor?.Invoke(this, by.Source, was);
        }

        /// <summary>"If this permanent would be put into a graveyard, you may put it on top of its owner's library instead."</summary>
        private bool MayGoToLibrary(CardInstance card) => card.Zone == ZoneType.Battlefield && !card.IsExiledWhenLeaving &&
            card.Effective.Statics.Any(s => s.Replacement?.Type == ReplacementType.MayGoToLibrary && s.Condition?.IsMet(new EffectContext(State, card, card.ControllerId)) != false);

        /// <summary>Asks about one card after the other. Each one goes on top of those before it, so the player also decides about their order.</summary>
        private HeldQuestion AskAboutTop(CardMove move, IReadOnlyList<CardInstance> cards, PlayerState player)
        {
            if (move.Done.Contains(player.PlayerId)) return null;
            var open = cards.Where(c => !move.OnTop.Contains(c) && MayGoToLibrary(c)).ToList();
            if (open.Count == 0) return null;
            var isOne = open.Count == 1 && move.OnTop.Count == 0;
            var options = open.Select(c => new ChoiceOption(c.OwnerId == player.PlayerId ? $"Put {c.Name} on top of your library" : $"Put {c.Name} on top of {State.GetPlayer(c.OwnerId).Name}'s library", c.InstanceId))
                .Append(new ChoiceOption(isOne ? "Let it go to the graveyard" : "Let the rest go to the graveyard"));
            return new HeldQuestion(ChoiceType.LibraryInstead, player, isOne ? $"{open[0].Name} would go to the graveyard. Put it on top of its owner's library instead?" : "These would go to the graveyard. Which one goes on top of its owner's library next?", options, answer =>
            {
                if (answer.CardId is int id) move.OnTop.Add(State.GetCard(id));
                else move.Done.Add(player.PlayerId);
            }, isOne ? open[0].InstanceId : (int?)null);
        }

        // ---------------------------------------------------------------- The order of cards

        /// <summary>
        /// For cards that went to the same place of their owner's library or to the same graveyard at the same time (401.4 and 404.3). It hardly
        /// ever matters how cards lie in a graveyard, so that is only asked when a player knows of a card that looks at it.
        /// </summary>
        private void LetOwnersArrange(IReadOnlyList<CardInstance> cards, ZoneType zone, bool isBottom)
        {
            if (cards.Count < 2) return;
            foreach (var player in State.TurnOrderFrom(State.ActivePlayerId))
            {
                var own = cards.Where(c => c.OwnerId == player.PlayerId && !c.IsToken && !c.HasLeftGame && c.Zone == zone).ToList();
                if (CardOrders.CountNames(own) < 2 || (zone == ZoneType.Graveyard && !State.IsOrderNoticed(player.PlayerId, zone))) continue;
                var order = new OpenOrder(player.PlayerId, zone, isBottom, State.Resolving?.Name);
                foreach (var card in own) order.Add(card);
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
    }
}

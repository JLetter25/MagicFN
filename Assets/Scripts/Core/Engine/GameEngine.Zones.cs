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
            return card;
        }

        /// <summary>Moves a card right away. Commander replacement is the business of the caller.</summary>
        internal void MoveCard(CardInstance card, ZoneType destination, bool toBottom = false, int faceIndex = 0,
            int? controllerId = null, string text = null)
        {
            if (text != null) WriteLog(text);
            MoveTogether(new[] { card }, destination, toBottom, faceIndex, controllerId);
        }

        /// <summary>
        /// Moves cards at the same moment. Abilities that trigger when permanents leave look back in time, so they
        /// are found while everything is still in place, and see each other.
        /// </summary>
        private void MoveTogether(IReadOnlyList<CardInstance> cards, ZoneType destination, bool toBottom = false, int faceIndex = 0, int? controllerId = null)
        {
            var moves = cards.Where(c => !c.HasLeftGame).Select(c => (Card: c, To: ReplaceDestination(c, destination))).ToList();
            foreach (var (card, to) in moves)
            {
                if (card.Zone != ZoneType.Battlefield || to == ZoneType.Battlefield) continue;
                var snapshot = new CardSnapshot(card);
                if (to == ZoneType.Graveyard) Trigger(new TriggerEvent(TriggerType.Dies) { Card = card, Snapshot = snapshot, PlayerId = card.ControllerId });
                Trigger(new TriggerEvent(TriggerType.LeavesBattlefield) { Card = card, Snapshot = snapshot, PlayerId = card.ControllerId });
            }
            foreach (var (card, to) in moves) Relocate(card, to, toBottom, faceIndex, controllerId ?? card.OwnerId);
            foreach (var (card, _) in moves.Where(m => m.To == ZoneType.Battlefield)) AnnounceEntering(card);
        }

        private void Relocate(CardInstance card, ZoneType destination, bool toBottom, int faceIndex, int controllerId)
        {
            var from = card.Zone;
            RemoveFromZone(card);
            card.ResetForZoneChange();
            card.ZoneChangeCount++;
            PutIntoZone(card, destination, toBottom, faceIndex, controllerId);
            card.AwaitsCommandZoneChoice = card.IsCommander && (destination == ZoneType.Graveyard || destination == ZoneType.Exile);
            Raise(new CardMoved(card.InstanceId, card.OwnerId, from, destination));
        }

        /// <summary>For "exile it instead of putting it into a graveyard".</summary>
        private ZoneType ReplaceDestination(CardInstance card, ZoneType destination)
        {
            if (destination != ZoneType.Graveyard) return destination;
            return FindReplacements(ReplacementType.ExileInsteadOfGraveyard, card.OwnerId, card).Any() ? ZoneType.Exile : destination;
        }

        /// <param name="type">What is about to happen.</param>
        /// <param name="playerId">Who it happens to.</param>
        /// <param name="card">The card it happens to, if any.</param>
        private IEnumerable<ReplacementEffect> FindReplacements(ReplacementType type, int playerId, CardInstance card) =>
            State.FindStatics(s => s.Replacement?.Type == type).Where(s =>
            {
                var replacement = s.Ability.Replacement;
                if (replacement.Player != Side.Any && (playerId == s.Source.ControllerId) != (replacement.Player == Side.You)) return false;
                return replacement.Cards == null || (card != null && replacement.Cards.Matches(card, new EffectContext(State, s.Source, s.Source.ControllerId)));
            }).Select(s => s.Ability.Replacement);

        /// <summary>For "twice that many" and "that many plus one".</summary>
        private int ReplaceAmount(ReplacementType type, int playerId, CardInstance card, int amount, string counterType = null)
        {
            foreach (var replacement in FindReplacements(type, playerId, card))
            {
                if (replacement.CounterType == null || replacement.CounterType == counterType) amount = amount * replacement.Times + replacement.Plus;
            }
            return amount;
        }

        private void PutIntoZone(CardInstance card, ZoneType zone, bool toBottom, int faceIndex, int controllerId)
        {
            card.Zone = zone;
            card.CurrentFaceIndex = faceIndex;
            card.ControllerId = controllerId;
            card.BaseControllerId = controllerId;
            if (zone == ZoneType.Stack) return; // The caller adds the stack item, which knows what was paid and chosen.

            var cards = State.GetPlayer(controllerId).MutableZone(zone);
            if (zone == ZoneType.Library && !toBottom) cards.Insert(0, card);
            else cards.Add(card);
            if (zone == ZoneType.Battlefield)
            {
                card.SummoningSickness = true;
                card.Timestamp = State.NextId++;
                if (card.Face.IsPlaneswalker) card.AddCounters(CounterType.Loyalty, card.Face.Loyalty);
                if (card.Face.HasType("Battle")) card.AddCounters(CounterType.Defense, card.Face.Defense);
            }
            else if (card.IsToken)
            {
                State.StrayTokens.Add(card);
            }
            State.Touch();
        }

        private void RemoveFromZone(CardInstance card)
        {
            State.Touch();
            if (card.Zone == ZoneType.Stack)
            {
                State.MutableStack.RemoveAll(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId);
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
        /// what an Aura enchants, who protects a battle, and which counters it has.
        /// </summary>
        /// <param name="card">A card in any zone. Instants and sorceries stay where they are.</param>
        /// <param name="controllerId">Who will control it.</param>
        /// <param name="isTapped">True when the effect that puts it there says so.</param>
        /// <param name="faceIndex">The face that is up.</param>
        /// <param name="spell">The spell that resolves, or null when an effect does this.</param>
        /// <param name="text">A line for the log.</param>
        private IEnumerable<ChoiceRequest> EnterBattlefield(CardInstance card, int controllerId, bool isTapped, int faceIndex,
            StackItem spell = null, string text = null)
        {
            var player = State.GetPlayer(controllerId);
            var face = card.GetFace(faceIndex);
            if (!face.IsPermanent || player.HasLost) yield break;

            int? attachTo = null;
            if (face.HasType("Aura") && face.Behavior.Enchant != null)
            {
                if (spell != null)
                {
                    attachTo = spell.LegalTargets[0].CardId;
                }
                else
                {
                    // Without a spell nothing is targeted, so hexproof does not matter.
                    var context = new EffectContext(State, card, controllerId);
                    var hosts = face.Behavior.Enchant.Cards?.FindIn(ZoneType.Battlefield, context).Where(c => !c.IsProtectedFrom(card)).ToList();
                    if (hosts == null || hosts.Count == 0) yield break;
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

            var rule = face.Behavior.Enters;
            var enterContext = spell == null ? new EffectContext(State, card, controllerId) : new EffectContext(this, spell, spell.LegalTargets);
            if (!isTapped && rule?.IsTapped == true && rule.UntappedIf?.IsMet(enterContext) != true)
            {
                isTapped = true;
                if (rule.LifeToEnterUntapped > 0 && player.Life >= rule.LifeToEnterUntapped)
                {
                    var ask = ChoiceRequest.YesOrNo(controllerId, $"Pay {rule.LifeToEnterUntapped} life for {face.Name}?", card.InstanceId,
                        $"Pay {rule.LifeToEnterUntapped} life", "Let it enter tapped");
                    yield return ask;
                    if (ask.IsYes)
                    {
                        ChangeLife(player, -rule.LifeToEnterUntapped);
                        isTapped = false;
                    }
                }
            }
            var counters = rule?.CounterCount?.Evaluate(enterContext) ?? 0;

            if (text != null) WriteLog(text);
            Relocate(card, ZoneType.Battlefield, false, faceIndex, controllerId);
            // Only now does the card have the controller that other permanents look at.
            card.IsTapped = isTapped || FindReplacements(ReplacementType.EntersTapped, controllerId, card).Any();
            card.ProtectorId = protectorId;
            card.CastingOption = spell?.CastingOption;
            if (attachTo != null) Attach(card, State.GetCard(attachTo.Value));
            if (counters > 0) ChangeCounters(card, rule.CounterType, counters);
            ReportMissingRules(card);
            AnnounceEntering(card);
            if (face.Behavior.LastChapter > 0) ChangeCounters(card, CounterType.Lore, 1);
        }

        /// <summary>A card must not look as if it worked when some of its text does nothing.</summary>
        private void ReportMissingRules(CardInstance card)
        {
            var missing = card.Face.Behavior.UnimplementedLines;
            if (missing.Count > 0) WriteLog($"Not implemented on {card.Name}: {string.Join(" / ", missing.Select(l => l.Replace("\n", " ")))}");
        }

        private void AnnounceEntering(CardInstance card) =>
            Trigger(new TriggerEvent(TriggerType.EntersBattlefield) { Card = card, PlayerId = card.ControllerId });

        private IReadOnlyList<CardInstance> CreateTokens(PlayerState player, CardDefinition definition, int count, bool isTapped)
        {
            if (player.HasLost) return Array.Empty<CardInstance>();
            count = ReplaceAmount(ReplacementType.CreateTokens, player.PlayerId, null, count);
            LoopGuard.Check(nameof(GameLimits.Permanents), State.Battlefield.Count() + count, _guard.Limits.Permanents, DescribeSituation);

            var tokens = new List<CardInstance>();
            for (var i = 0; i < count; i++)
            {
                var token = CreateCard(player.PlayerId, definition, ZoneType.Battlefield, isToken: true);
                token.IsTapped = isTapped || FindReplacements(ReplacementType.EntersTapped, player.PlayerId, token).Any();
                Raise(new TokenCreated(token.InstanceId, player.PlayerId));
                tokens.Add(token);
            }
            if (count > 0) WriteLog($"{player.Name} creates {count} {definition.Name} token{(count == 1 ? "" : "s")}.");
            foreach (var token in tokens) AnnounceEntering(token);
            return tokens;
        }

        /// <summary>Attaches an Aura or Equipment, unless the permanent has protection from it.</summary>
        private void Attach(CardInstance card, CardInstance to)
        {
            if (card.Zone != ZoneType.Battlefield || to.Zone != ZoneType.Battlefield || card == to || to.IsProtectedFrom(card)) return;
            card.AttachedToId = to.InstanceId;
            card.Timestamp = State.NextId++;
            Raise(new PermanentAttached(card.InstanceId, to.InstanceId), $"{card.Name} is attached to {to.Name}.");
        }

        // ---------------------------------------------------------------- Commanders

        /// <summary>
        /// Moves cards, but lets a commander's owner choose the command zone over a hand or library. The
        /// commander stays where it is until that is answered, which happens before anything else.
        /// </summary>
        private void MoveOrAsk(IReadOnlyList<CardInstance> cards, ZoneType destination, bool toBottom)
        {
            var isAsked = destination == ZoneType.Hand || destination == ZoneType.Library;
            foreach (var card in cards.Where(c => isAsked && c.IsCommander && !c.HasLeftGame && !IsAwaitingMove(c)))
            {
                State.CommanderMoves.Add(new CommanderMove(card.InstanceId, destination, toBottom));
            }
            var others = cards.Where(c => !IsAwaitingMove(c)).ToList();
            // Cards that go on top of a library are put there from the last to the first, so that they keep their order.
            if (destination == ZoneType.Library && !toBottom) others.Reverse();
            MoveTogether(others, destination, toBottom);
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

        private void Shuffle(PlayerState player)
        {
            State.Random.Shuffle(player.MutableZone(ZoneType.Library));
            State.Touch();
            WriteLog($"{player.Name} shuffles their library.");
        }
    }
}

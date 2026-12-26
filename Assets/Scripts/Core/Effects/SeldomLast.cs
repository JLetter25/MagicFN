using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the last of the seldom played cards do. OracleParser.SeldomRareScenes.cs has the sentences that lead here.</summary>
    internal static class SeldomLast
    {
        private static CardSet These(IReadOnlyList<CardInstance> cards) => new CardSet("those cards", _ => cards);

        /// <summary>The cards in exile that are creature cards and were exiled with the source. What was only a creature on the battlefield is none.</summary>
        private static List<CardInstance> FindExiledCreatures(EffectContext c) =>
            OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && !o.IsHidden && o.Face.IsCreature).ToList();

        /// <summary>
        /// "For as long as this Equipment remains attached to it, that creature becomes a copy of a creature card exiled with this Equipment." Nothing happens when
        /// it is not attached to that creature any more, and the player chooses again each time.
        /// </summary>
        public static IEnumerable<ChoiceRequest> CopyWhileAttached(EffectContext c)
        {
            var (gear, times) = (c.Source, c.Source.ZoneChangeCount);
            if (!c.IsSourceStillThere || gear.AttachedToId != c.Trigger?.Amount) yield break;
            var host = c.State.GetCard(gear.AttachedToId.Value);
            var cards = FindExiledCreatures(c);
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{gear.Name}: what does {host.Name} become a copy of?", cards, "Copy {0}");
            yield return ask;
            var entered = host.ZoneChangeCount;
            bool IsOver() => gear.Zone != ZoneType.Battlefield || gear.ZoneChangeCount != times || gear.AttachedToId != host.InstanceId || host.ZoneChangeCount != entered;
            c.Game.BecomeCopy(host.InstanceId, c.State.GetCard(ask.CardId.Value).FaceToCopy, isOver: IsOver);
        }

        /// <summary>"Choose a creature card exiled with ~." The permanent remembers it until the next choice.</summary>
        public static IEnumerable<ChoiceRequest> ChooseExiled(EffectContext c)
        {
            var cards = FindExiledCreatures(c);
            if (!c.IsSourceStillThere || cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: whose abilities does it have from now on?", cards, "{0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Source.NotedCard = (card.InstanceId, card.ZoneChangeCount);
            c.State.Touch();
            c.Game.Write($"{c.Controller.Name} chooses {card.Name} for {c.Source.Name}.");
        }

        /// <summary>"The last chosen card", as long as it is still in exile.</summary>
        public static IEnumerable<CardInstance> FindLastChosen(EffectContext c) =>
            c.Source.NotedCard is (int CardId, int ZoneChanges) noted && c.State.TryGetCard(noted.CardId, out var card) && card.Zone == ZoneType.Exile && card.ZoneChangeCount == noted.ZoneChanges
                ? new[] { card } : Array.Empty<CardInstance>();

        /// <summary>
        /// "Exile the top four cards of your library in a face-down pile, then ... in a face-up pile. An opponent chooses one of those piles. Put that pile into your
        /// graveyard. Look at the cards in the other pile." Until then nobody may look at the face-down pile. The sentences after it are about the other pile.
        /// </summary>
        public static IEnumerable<ChoiceRequest> LoseOnePile(EffectContext c, int count)
        {
            List<CardInstance> Exile(bool isHidden)
            {
                var cards = c.Controller.Library.Take(count).ToList();
                var ids = cards.Select(o => o.InstanceId).ToList();
                if (isHidden) c.Game.ExileFaceDown(ids);
                else c.Game.MoveCards(ids, ZoneType.Exile);
                // A commander may have gone somewhere else.
                return cards.Where(o => o.Zone == ZoneType.Exile).ToList();
            }

            var (hidden, open) = (Exile(true), Exile(false));
            var names = open.Count == 0 ? "no cards" : string.Join(", ", open.Select(o => o.Name));
            c.Game.Write($"{c.Source.Name}: the face-up pile has {names}, and the face-down pile {Wording.Count(hidden.Count, "card")}.");
            c.Pile = new LibraryPile(Array.Empty<CardInstance>());
            c.Selected.Clear();
            foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
            if (hidden.Count == 0 || !(c.ChosenPlayerId is int chooser)) yield break;
            var options = new List<ChoiceOption> { new ChoiceOption("Face up: " + names, value: 0), new ChoiceOption($"Face down: {Wording.Count(hidden.Count, "card")}", value: 1) };
            // A small library leaves fewer cards for the second pile, or none. A bot takes the first option.
            if (open.Count < hidden.Count) options.Reverse();
            var ask = new ChoiceRequest(ChoiceType.Mode, chooser, $"{c.Source.Name}: which pile goes into the graveyard of {c.Controller.Name}, who may cast a spell from the other one for free and keeps the rest?", options, c.Source.InstanceId).Showing(open, _ => "face up").OrSomebodyElse();
            yield return ask;
            var (lost, kept) = ask.Value == 0 ? (open, hidden) : (hidden, open);
            c.Game.MoveCards(lost.Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
            if (c.State.IsMoveOpen) yield return null;
            if (kept == hidden) foreach (var card in kept) card.ShowTo(c.ControllerId);
            c.State.Touch();
            c.Pile = new LibraryPile(kept);
            c.Selected.AddRange(kept.Select(o => o.InstanceId));
        }

        /// <summary>"Note one of its creature types that hasn't been noted" for the permanent with this ability. A changeling offers all that are left.</summary>
        public static IEnumerable<ChoiceRequest> NoteType(EffectContext c, CardSet it)
        {
            if (!c.IsSourceStillThere || !(it.Recall(c).FirstOrDefault() is CardInstance card)) yield break;
            var looks = c.Remember(card).Looks;
            var types = Subtypes.CreatureTypes.Where(t => looks.HasType(t) && !c.Source.NotedWords.Contains(t)).ToList();
            if (types.Count == 0) yield break;
            var ask = ChooseCreatureType.CreateRequest(c.State, c.ControllerId, c.Source, c.Source.Name, types);
            yield return ask;
            c.Source.NoteWord(ask.Answer.Label);
            c.Game.Write($"{c.Controller.Name} notes {ask.Answer.Label} for {c.Source.Name}.");
        }

        /// <summary>
        /// "Choose a card name that hasn't been chosen from among ... Create a copy of the card with the chosen name. You may cast the copy." The name is used up even
        /// if the copy is not cast. The copy is made outside the game (707.13), so it is not cast from exile, and it is gone when nobody casts it.
        /// </summary>
        public static IEnumerable<ChoiceRequest> CastByName(EffectContext c, IReadOnlyList<CardDefinition> cards)
        {
            // It remembers only its own names, also when it has left the battlefield in the meantime.
            var used = c.IsSourceStillThere ? c.Source.NotedWords : c.Remember(c.Source).NotedWords;
            var left = cards.Where(o => !used.Contains(o.Name)).ToList();
            if (left.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which card do you make a copy of? Each name can be chosen only once.",
                left.Select((o, i) => new ChoiceOption($"{o.Name} {o.ManaCost}", value: i)), c.Source.InstanceId) { IsAlwaysAsked = true };
            yield return ask;
            var card = left[ask.Value];
            if (c.IsSourceStillThere) c.Source.NoteWord(card.Name);
            else c.Remember(c.Source).NotedWords.Add(card.Name);
            c.Game.Write($"{c.Controller.Name} chooses {card.Name} for {c.Source.Name}.");
            var copy = c.Game.CopyCardByName(card, c.ControllerId);
            foreach (var request in new CastNow(new CardSet("the copy", _ => new[] { copy })) { IsFree = false }.Run(c)) yield return request;
            if (copy.Zone == ZoneType.Outside) c.State.StrayTokens.Add(copy);
        }

        /// <summary>
        /// "For each fellowship vote, the voter chooses a creature they control. You gain control of each creature chosen this way, and they gain ..." They choose in
        /// turn order, and may choose the same one again for another vote.
        /// </summary>
        public static IEnumerable<ChoiceRequest> TakeVoted(EffectContext c, int vote, CardFilter what, CardBehavior given)
        {
            var chosen = new List<CardInstance>();
            foreach (var voter in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                for (var left = c.Votes.Count(v => v.PlayerId == voter.PlayerId && v.Choice == vote); left > 0; left--)
                {
                    var own = voter.Battlefield.Where(o => what.Matches(o, c)).ToList();
                    if (own.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(voter.PlayerId, $"{c.Source.Name}: which {what.Text} do you choose? {c.Controller.Name} gains control of it.", own, "Choose {0}");
                    yield return ask;
                    var card = c.State.GetCard(ask.CardId.Value);
                    c.Game.Write($"{voter.Name} chooses {card.Name}.");
                    if (!chosen.Contains(card)) chosen.Add(card);
                }
            }
            if (chosen.Count == 0) yield break;
            foreach (var request in new GainControl(These(chosen), Duration.Permanent).Run(c)) yield return request;
            foreach (var request in new GainForGood(These(chosen), given).Run(c)) yield return request;
        }
    }
}

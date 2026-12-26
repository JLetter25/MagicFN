using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Manifest the top card of your library", "cloak the top two cards of your library" and "manifest dread".</summary>
    internal sealed class Manifest : Effect
    {
        private readonly PlayerSet _who;
        private readonly Amount _count;

        public Manifest(PlayerSet who, Amount count)
        {
            _who = who;
            _count = count;
        }

        /// <summary>Cloaked cards have ward {2} while they are face down.</summary>
        public bool IsCloak { get; set; }

        /// <summary>Of the top two cards, one is manifested and the other goes to the graveyard.</summary>
        public bool IsDread { get; set; }

        /// <summary>The player chooses a card from their hand instead.</summary>
        public bool IsFromHand { get; set; }

        /// <summary>Whose library it is, or null for that of the player who does it.</summary>
        public PlayerSet From { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var count = _count.Evaluate(context);
            var made = new List<int>();
            if (IsFromHand)
            {
                // Everybody chooses before any card moves (101.4). Only cards from a library are manifested one at a time (701.40e).
                var chosen = new List<(int CardId, int PlayerId)>();
                foreach (var player in _who.Find(context).ToList())
                {
                    for (var i = 0; i < count && i < player.Hand.Count; i++)
                    {
                        var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: which card from your hand do you put onto the battlefield face down?", player.Hand.Where(o => chosen.All(p => p.CardId != o.InstanceId)).ToList(), "Put {0} face down");
                        yield return ask;
                        chosen.Add((ask.CardId.Value, player.PlayerId));
                    }
                    if (chosen.Count(p => p.PlayerId == player.PlayerId) is var number && number > 0) context.Game.Write($"{player.Name} puts {Wording.Count(number, "card")} from their hand onto the battlefield face down.");
                }
                foreach (var request in context.Game.PutFaceDownTogether(chosen, IsCloak)) yield return request;
                made.AddRange(chosen.Select(p => p.CardId).Where(id => context.State.GetCard(id).Zone == ZoneType.Battlefield));
            }
            foreach (var player in IsFromHand ? new List<PlayerState>() : _who.Find(context).ToList())
            {
                foreach (var owner in From == null ? new List<PlayerState> { player } : From.Find(context).ToList())
                {
                    // One at a time, because each of them may set something off.
                    for (var i = 0; i < count && owner.Library.Count > 0; i++)
                    {
                        var card = owner.Library[0];
                        var other = IsDread && owner.Library.Count > 1 ? owner.Library[1] : null;
                        if (other != null)
                        {
                            var ask = ChoiceRequest.ForCards(player.PlayerId, $"{context.Source.Name}: which card do you put onto the battlefield face down? The other one goes to your graveyard.",
                                new[] { card, other }, "Manifest {0}");
                            yield return ask;
                            if (ask.CardId == other.InstanceId) (card, other) = (other, card);
                        }
                        context.Game.Write($"{player.Name} {(IsCloak ? "cloaks" : "manifests")} a card from the top of {(owner == player ? "their" : owner.Name + "'s")} library.");
                        foreach (var request in context.Game.PutFaceDown(card.InstanceId, player.PlayerId, IsCloak)) yield return request;
                        if (card.Zone == ZoneType.Battlefield) made.Add(card.InstanceId);
                        if (other != null) context.Game.MoveCard(other.InstanceId, ZoneType.Graveyard);
                        if (context.State.IsMoveOpen) yield return null;
                    }
                }
            }
            context.Selected.Clear();
            context.Selected.AddRange(made);
        }
    }

    /// <summary>"Turn target face-down creature face up", or face down.</summary>
    internal sealed class TurnOverCards : Effect
    {
        private readonly CardSet _cards;
        private readonly bool _isFaceUp;

        public TurnOverCards(CardSet cards, bool isFaceUp)
        {
            _cards = cards;
            _isFaceUp = isFaceUp;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            foreach (var card in _cards.Find(context).ToList())
            {
                if (!_isFaceUp) context.Game.TurnFaceDown(card.InstanceId);
                else foreach (var request in context.Game.TurnFaceUp(card.InstanceId)) yield return request;
            }
        }
    }
}

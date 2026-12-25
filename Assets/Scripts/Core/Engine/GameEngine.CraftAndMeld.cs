using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // Meld: two cards that become one permanent (701.42 and 713). Craft: picking what is exiled for it (702.167).
    public sealed partial class GameEngine
    {
        IEnumerable<ChoiceRequest> IGameEffects.Meld(int cardId, int partnerId, int controllerId, bool isTapped)
        {
            var (card, partner) = (State.GetCard(cardId), State.GetCard(partnerId));
            MoveTogether(new List<CardInstance> { card, partner }, ZoneType.Exile);
            // Tokens and cards that only look like the right ones stay in exile (701.42c).
            var result = card.IsToken || partner.IsToken ? null : MeldedCards.FindResult(card.Definition, partner.Definition);
            if (result == null || card.Zone != ZoneType.Exile || partner.Zone != ZoneType.Exile) yield break;

            // The only thing about a definition that is ever filled in later, as for tokens.
            if (result.ImageUris == null) result.ImageUris = _options.TokenPictures?.Find(result);
            var entered = new List<CardInstance>();
            foreach (var request in EnterBattlefield(card, controllerId, isTapped, 0, text: $"{card.Name} and {partner.Name} meld into {result.Name}.",
                copiedFace: CardCharacteristics.Of(result, 0), entered: entered)) yield return request;
            if (entered.Count == 0) yield break;
            Relocate(partner, ZoneType.Merged, false, 0, partner.OwnerId);
            card.MeldWith(partner, result);
            AnnounceEntering(card, entered);
        }

        /// <summary>One card after the other. With "or more" the player says when it is enough.</summary>
        private IEnumerable<ChoiceRequest> ChooseMaterials(Announcement a, CraftMaterials materials, bool canCancel)
        {
            var chosen = new List<CardInstance>();
            while (true)
            {
                var cards = materials.FindNext(chosen, a.FindCraftMaterials().ToList(), a.Context);
                var isEnough = materials.IsComplete(chosen.Count);
                if (cards.Count == 0)
                {
                    a.HasMaterials = isEnough;
                    yield break;
                }
                var options = cards.Select(c => new ChoiceOption($"Exile {c.Name}{(c.Zone == ZoneType.Graveyard ? " from your graveyard" : "")}", c.InstanceId)).ToList();
                if (isEnough) options.Insert(0, new ChoiceOption("That is enough"));
                if (canCancel) options.Add(CreateCancel());
                var ask = new ChoiceRequest(ChoiceType.Card, a.Player.PlayerId, $"{a.Card.Name}: choose what to craft with ({materials.Text}{(chosen.Count > 0 ? $", {chosen.Count} so far" : "")}).", options, a.Card.InstanceId);
                yield return ask;
                if (ask.Answer.IsCancel) yield break;
                if (ask.CardId == null)
                {
                    a.HasMaterials = true;
                    yield break;
                }
                var card = State.GetCard(ask.CardId.Value);
                chosen.Add(card);
                a.CostCards.Add((card.Zone == ZoneType.Graveyard ? CostKind.ExileFromGraveyard : CostKind.ExilePermanent, card.InstanceId));
            }
        }
    }
}

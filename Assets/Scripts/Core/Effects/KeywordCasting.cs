using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What the keywords about casting do when they resolve.

    /// <summary>Madness: the discarded card is in exile, and is cast from there or goes to the graveyard.</summary>
    internal sealed class CastForMadness : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var card = context.Source;
            if (card.Zone != ZoneType.Exile || !context.IsSourceStillThere) yield break;
            var cost = card.Face.Behavior.Madness;
            var zoneChanges = card.ZoneChangeCount;
            var player = context.State.GetPlayer(card.OwnerId);
            var permission = new PlayPermission
            {
                PlayerId = player.PlayerId, CardId = card.InstanceId, ZoneChanges = zoneChanges, Name = "Madness",
                InsteadOfMana = cost.InsteadOfMana, Extra = cost.Extra
            };
            if (context.Game.CanCast(player.PlayerId, card.InstanceId, permission, null))
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"Cast {card.Name} for its madness cost ({cost.Name})?", card.InstanceId, "Cast " + card.Name, "Put it into your graveyard");
                yield return ask;
                if (ask.IsYes) foreach (var request in context.Game.Cast(player.PlayerId, card.InstanceId, permission, null, new Outcome())) yield return request;
            }
            if (card.Zone == ZoneType.Exile && card.ZoneChangeCount == zoneChanges) context.Game.MoveCard(card.InstanceId, ZoneType.Graveyard);
        }
    }

    /// <summary>Demonstrate: "You may copy it. If you do, choose an opponent to also copy it."</summary>
    internal sealed class Demonstrate : Effect
    {
        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var spell = context.Trigger?.Item;
            if (spell == null || !context.State.Stack.Contains(spell)) yield break;
            var ask = ChoiceRequest.YesOrNo(context.ControllerId, $"Copy {spell.Name}? Then an opponent copies it as well.", context.Source.InstanceId);
            yield return ask;
            if (!ask.IsYes) yield break;
            foreach (var request in context.Game.CopyStackItem(spell, context.ControllerId, true, null)) yield return request;
            var opponents = PlayerSet.Opponents.Find(context).ToList();
            if (opponents.Count == 0) yield break;
            var choice = new ChoiceRequest(ChoiceType.Player, context.ControllerId, $"{spell.Name}: choose an opponent who copies it, too.",
                opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), context.Source.InstanceId);
            yield return choice;
            foreach (var request in context.Game.CopyStackItem(spell, choice.Value, true, null)) yield return request;
        }
    }

    /// <summary>Dredge: a card in the graveyard comes back instead of a card being drawn.</summary>
    internal static class Dredge
    {
        /// <summary>Asks about each card on its own as long as something can be dredged.</summary>
        public static IEnumerable<ChoiceRequest> Draw(GameState state, IGameEffects game, PlayerState player, int count)
        {
            while (count > 0)
            {
                var cards = player.Graveyard.Where(c => NumberOf(c) > 0 && NumberOf(c) <= player.Library.Count).ToList();
                if (cards.Count == 0) break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, "Dredge instead of drawing a card? Dredging mills as many cards as its number says.", cards, "Dredge {0}", "Draw a card");
                yield return ask;
                count--;
                if (ask.CardId == null)
                {
                    game.DrawCards(player.PlayerId, 1);
                    continue;
                }
                var card = state.GetCard(ask.CardId.Value);
                game.Write($"{player.Name} dredges {card.Name}.");
                game.MoveCards(player.Library.Take(NumberOf(card)).Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
                game.MoveCard(card.InstanceId, ZoneType.Hand);
            }
            if (count > 0) game.DrawCards(player.PlayerId, count);
        }

        public static bool IsPossible(PlayerState player) => player.Graveyard.Any(c => NumberOf(c) > 0 && NumberOf(c) <= player.Library.Count);

        private static int NumberOf(CardInstance card) => card.Effective.Keywords.Where(k => k.StartsWith("Dredge ", System.StringComparison.Ordinal)).Select(k => int.Parse(k.Substring(7))).DefaultIfEmpty(0).Max();
    }
}

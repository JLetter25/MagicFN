using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.OwnSentences.cs do when it takes more than a few lines.</summary>
    internal static class OwnScripts
    {
        /// <summary>What was put onto the battlefield this way and is still there.</summary>
        internal static List<CardInstance> FindEntered(EffectContext c, CardFilter what) => c.MovedCards.Where(m => m.To == ZoneType.Battlefield)
            .Select(m => (Card: c.State.GetCard(m.Card.CardId), Count: m.Card.ZoneChangeCount + 1)).Where(o => o.Card.Zone == ZoneType.Battlefield && o.Card.ZoneChangeCount == o.Count && what.Matches(o.Card, c))
            .Select(o => o.Card).ToList();

        /// <summary>"You may attach one of them to a Samurai you control."</summary>
        public static IEnumerable<ChoiceRequest> AttachOneOfThem(EffectContext c, CardFilter what, CardFilter to)
        {
            List<CardInstance> FindHosts(CardInstance card) => to.FindIn(ZoneType.Battlefield, c).Where(o => o.InstanceId != card.AttachedToId && SceneScripts.CanBeAttached(card, o, c)).ToList();
            var options = FindEntered(c, what).Where(o => FindHosts(o).Count > 0).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one do you attach?", options, "Attach {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var card = c.State.GetCard(id);
            var host = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you attach {card.Name} to?", FindHosts(card), "Attach it to {0}");
            yield return host;
            c.Game.Attach(id, host.CardId.Value);
        }

        /// <summary>"Put up to three lore counters on it."</summary>
        public static IEnumerable<ChoiceRequest> PutUpTo(EffectContext c, CardSet cards, string type, int most)
        {
            foreach (var card in cards.Find(c).Where(o => c.Game.CanGetCounters(o.InstanceId, type)))
            {
                var ask = SeldomTwist.AskForNumber(c, c.ControllerId, $"how many {type} counters do you put on {card.Name}?", 0, most);
                yield return ask;
                if (ask.Value > 0) c.Game.AddCounters(card.InstanceId, type, ask.Value);
            }
        }
    }
}

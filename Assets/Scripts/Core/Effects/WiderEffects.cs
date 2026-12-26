using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Steps for whole families of sentences that are about several players. The parser puts them together.</summary>
    internal static class WiderScripts
    {
        /// <summary>
        /// "Each player puts a creature card from their graveyard onto the battlefield." All of them choose first, and then all
        /// cards move together.
        /// </summary>
        public static IEnumerable<ChoiceRequest> MoveOwn(EffectContext c, PlayerSet who, CardFilter filter, Amount count, ZoneType[] from, PilePlace to, bool isUpTo)
        {
            var chosen = new List<CardInstance>();
            foreach (var player in who.Find(c).ToList())
            {
                var left = count.Evaluate(c);
                for (; left > 0; left--)
                {
                    var options = from.SelectMany(player.GetZone).Where(o => !chosen.Contains(o) && filter.Matches(o, c)).ToList();
                    if (options.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: {to.Describe(Wording.One(filter.Text))}.", options, "{0}", isUpTo ? "Nothing more" : null);
                    yield return ask;
                    if (ask.CardId == null) break;
                    chosen.Add(c.State.GetCard(ask.CardId.Value));
                }
            }
            c.Selected.Clear();
            c.Selected.AddRange(chosen.Select(o => o.InstanceId));
            c.LastAmount = chosen.Count;
            foreach (var request in to.Put(c, chosen)) yield return request;
        }

        /// <summary>"For each opponent, choose a creature that player controls." Whoever controls the effect chooses all of them.</summary>
        public static IEnumerable<ChoiceRequest> ChooseOfEach(EffectContext c, bool onlyOpponents, CardFilter filter, ZoneType zone, bool isUpTo)
        {
            c.Selected.Clear();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).Where(p => !onlyOpponents || p.PlayerId != c.ControllerId).ToList())
            {
                var options = player.GetZone(zone).Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {Wording.One(filter.Text)} of {player.Name}.", options, "{0}", isUpTo ? "None" : null);
                yield return ask;
                if (ask.CardId == null) continue;
                c.Selected.Add(ask.CardId.Value);
                c.Game.Write($"{c.Controller.Name} chooses {c.State.GetCard(ask.CardId.Value).Name}.");
            }
        }

        /// <summary>"Put its counters on target creature": all that it had when it was last there.</summary>
        public static void PassOnCounters(EffectContext c, CardInstance from, CardSet to)
        {
            var counters = (from.Zone == ZoneType.Battlefield ? from.Counters : c.Remember(from).Counters).ToList();
            foreach (var card in to.Find(c).ToList()) foreach (var pair in counters) c.Game.AddCounters(card.InstanceId, pair.Key, pair.Value);
        }

        /// <summary>Menace, and it can't block, for as long as it stays there (701.60).</summary>
        public static void Suspect(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield && !o.IsSuspected).ToList())
            {
                card.IsSuspected = true;
                c.Game.Write($"{card.Name} is suspected.");
                c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.Menace, Keyword.CannotBlock } }, Duration.Permanent, c.ControllerId));
            }
        }
    }
}

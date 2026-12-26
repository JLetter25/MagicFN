using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.OtherWords.cs do.</summary>
    internal static class OtherScripts
    {
        /// <summary>Players add mana, each of a color they choose when no mana is given.</summary>
        public static IEnumerable<ChoiceRequest> GiveMana(EffectContext c, PlayerSet who, ManaType[] mana)
        {
            foreach (var player in who.Find(c).ToList())
            {
                if (mana != null)
                {
                    c.Game.AddMana(player.PlayerId, mana);
                    continue;
                }
                var colors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
                var ask = new ChoiceRequest(ChoiceType.Color, player.PlayerId, $"{c.Source.Name}: which color of mana?", colors.Select(m => new ChoiceOption(CardReasons.NameColor(m), value: (int)m)), c.Source.InstanceId);
                yield return ask;
                c.Game.AddMana(player.PlayerId, new[] { (ManaType)ask.Value });
            }
        }

        public static IEnumerable<ChoiceRequest> AttachToOne(EffectContext c, CardSet what, CardFilter to)
        {
            foreach (var card in what.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())
            {
                var options = to.FindIn(ZoneType.Battlefield, c).Where(o => SceneScripts.CanBeAttached(card, o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose what {card.Name} is attached to.", options, "Attach it to {0}");
                yield return ask;
                c.Game.Attach(card.InstanceId, ask.CardId.Value);
            }
        }

        public static void MarkExiled(EffectContext c, CardSet cards, string type, int count)
        {
            foreach (var card in cards.Find(c).Concat(c.MovedCards.Where(m => m.To == ZoneType.Exile).Select(m => c.State.GetCard(m.Card.CardId))).Distinct().Where(o => o.Zone == ZoneType.Exile && !o.HasLeftGame).ToList())
            {
                c.Game.AddCounters(card.InstanceId, type, count);
            }
        }

        /// <summary>Each of the players may put counters on something of their own.</summary>
        public static IEnumerable<ChoiceRequest> EachMayGrow(EffectContext c, PlayerSet who, CardFilter filter, string type, int count)
        {
            c.Selected.Clear();
            var chosen = new List<(int CardId, int PlayerId)>();
            foreach (var player in who.Find(c).ToList())
            {
                var options = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: put {Wording.Count(count, type + " counter")} on which of yours?", options, "Choose {0}", "Nothing");
                yield return ask;
                if (ask.CardId != null) chosen.Add((ask.CardId.Value, player.PlayerId));
            }
            c.Selected.AddRange(chosen.Select(o => o.CardId));
            foreach (var (id, player) in chosen) c.Game.AddCounters(id, type, count, player);
        }

        /// <summary>Each of the players returns something of their own. All of them choose first.</summary>
        public static IEnumerable<ChoiceRequest> ReturnOwn(EffectContext c, PlayerSet who, CardFilter filter, int count)
        {
            c.Selected.Clear();
            foreach (var player in who.Find(c).ToList())
            {
                var options = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                for (var i = 0; i < count && options.Count > 0; i++)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: what goes back to your hand?", options, "Return {0}");
                    yield return ask;
                    c.Selected.Add(ask.CardId.Value);
                    options.RemoveAll(o => o.InstanceId == ask.CardId);
                }
            }
            c.Game.MoveCards(c.Selected.ToList(), ZoneType.Hand);
        }

        /// <summary>"Put a card exiled with this into its owner's graveyard."</summary>
        public static IEnumerable<ChoiceRequest> TakeExiledWith(EffectContext c, CardFilter filter, ZoneType zone, bool isOptional, bool isTapped = false)
        {
            c.Selected.Clear();
            var options = OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of the exiled cards?", options, "Choose {0}", isOptional ? "None" : null);
            yield return ask;
            if (ask.CardId == null) yield break;
            var id = ask.CardId.Value;
            if (zone != ZoneType.Battlefield) c.Game.MoveCard(id, zone);
            else foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, isTapped)) yield return request;
            c.Selected.Add(id);
        }
    }
}

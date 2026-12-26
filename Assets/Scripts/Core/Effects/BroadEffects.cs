using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Effects that ask something, for the sentences in OracleParser.BroadWords.cs.</summary>
    internal static class BroadScripts
    {
        /// <summary>
        /// Ripple: the top cards of the library are revealed, and those with the same name as the spell can be cast for free. The rest goes to
        /// the bottom. (702.60)
        /// </summary>
        public static IEnumerable<ChoiceRequest> Ripple(EffectContext c, int count)
        {
            if (c.Trigger?.Card == null || c.Controller.Library.Count == 0) yield break;
            var (name, names) = (c.Trigger.Snapshot?.Name ?? c.Trigger.Card.Name, c.Trigger.Snapshot?.Names ?? c.Trigger.Card.Names);
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: reveal the top {count} cards of your library and cast those named {name}?", c.Source.InstanceId, "Reveal them", "Don't reveal them");
            yield return ask;
            if (!ask.IsYes) yield break;
            var revealed = c.Controller.Library.Take(count).ToList();
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", revealed.Select(o => o.Name))}.");
            var same = new CardSet("the revealed cards", _ => revealed.Where(o => o.Zone == ZoneType.Library && o.HasNameOf(names)).ToList());
            foreach (var request in new CastNow(same) { IsAnyNumber = true }.Run(c)) yield return request;
            c.Game.MoveCards(revealed.Where(o => o.Zone == ZoneType.Library).Select(o => o.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>"Cumulative upkeep—Add {R}": does it once for each age counter, or sacrifices the permanent.</summary>
        public static IEnumerable<ChoiceRequest> UpkeepByDoing(EffectContext c, string what, Effect effect)
        {
            if (!c.IsSourceStillThere || c.Source.Zone != ZoneType.Battlefield) yield break;
            c.Game.AddCounters(c.Source.InstanceId, "age", 1);
            var age = c.Source.GetCounters("age");
            if (age == 0) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: pay its upkeep? {what}{(age == 1 ? "" : $", {age} times")}.", c.Source.InstanceId, "Pay", "Sacrifice it");
            yield return ask;
            if (!ask.IsYes)
            {
                c.Game.Sacrifice(new[] { c.Source.InstanceId });
                yield break;
            }
            for (var i = 0; i < age; i++) foreach (var request in effect.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> OpponentGainsLife(EffectContext c)
        {
            var opponents = PlayerSet.Opponents.Find(c).ToList();
            if (opponents.Count == 0) yield break;
            var gains = opponents[0].PlayerId;
            if (opponents.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: which opponent gains 1 life?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);
                yield return ask;
                gains = ask.Value;
            }
            c.Game.ChangeLife(gains, 1);
        }

        /// <summary>"Choose up to one creature. Destroy the rest." The choice is not a target.</summary>
        public static IEnumerable<ChoiceRequest> SpareOne(EffectContext c, Func<CardInstance, Effect> then)
        {
            var creatures = c.State.Battlefield.Where(o => o.IsCreature).ToList();
            CardInstance spared = null;
            if (creatures.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature do you spare?", creatures, "Spare {0}", "Spare none");
                yield return ask;
                if (ask.CardId is int id) spared = c.State.GetCard(id);
            }
            foreach (var request in then(spared).Run(c)) yield return request;
        }

        /// <summary>"Each player discards any number of cards, then draws that many cards." Everybody chooses before anybody discards.</summary>
        public static IEnumerable<ChoiceRequest> DiscardAndDraw(EffectContext c, PlayerSet who)
        {
            var chosen = new List<(PlayerState Player, List<int> Cards)>();
            foreach (var player in who.Find(c).ToList())
            {
                var cards = new List<int>();
                while (cards.Count < player.Hand.Count)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: discard any number of cards and draw as many ({cards.Count} so far).", player.Hand.Where(o => !cards.Contains(o.InstanceId)), "Discard {0}", "Nothing more");
                    yield return ask;
                    if (ask.CardId == null) break;
                    cards.Add(ask.CardId.Value);
                }
                chosen.Add((player, cards));
            }
            foreach (var (player, cards) in chosen) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, cards)) yield return request;
            foreach (var (player, cards) in chosen.Where(o => o.Cards.Count > 0)) foreach (var request in Draws.Take(c, player.PlayerId, cards.Count)) yield return request;
        }

        /// <summary>Doomsday: five cards from library and graveyard stay as the library, in the order in which they are chosen.</summary>
        public static IEnumerable<ChoiceRequest> KeepFive(EffectContext c)
        {
            var player = c.Controller;
            c.Game.ReportSearch(player.PlayerId);
            var kept = new List<CardInstance>();
            var all = player.Library.Concat(player.Graveyard).ToList();
            while (kept.Count < 5 && kept.Count < all.Count)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: choose five cards to keep. The first one is drawn first ({kept.Count} so far).", all.Except(kept), "Keep {0}");
                yield return ask;
                kept.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Game.MoveCards(all.Except(kept).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            var fromGraveyard = kept.Where(o => o.Zone == ZoneType.Graveyard).Select(o => o.InstanceId).ToList();
            if (fromGraveyard.Count > 0) c.Game.MoveCards(fromGraveyard, ZoneType.Library, isInOrder: true);
            c.Game.ArrangeLibraryTop(player.PlayerId, kept.Where(o => o.Zone == ZoneType.Library).Select(o => o.InstanceId).ToList());
        }

        /// <summary>"Put all commanders from the command zone onto the battlefield under your control."</summary>
        public static IEnumerable<ChoiceRequest> TakeCommanders(EffectContext c) =>
            c.Game.PutOntoBattlefieldTogether(c.State.LivingPlayers.SelectMany(p => p.CommandZone).Where(o => o.IsCommander).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, false);

        /// <summary>"Exile all other spells and counter all abilities." The spell itself is no longer on the stack for this.</summary>
        public static void ClearTheStack(EffectContext c)
        {
            foreach (var item in c.State.Stack.Where(i => i != c.Item).ToList())
            {
                if (item.Kind == StackItemKind.Spell) c.Game.TakeFromStack(item.SourceCardId, ZoneType.Exile);
                else c.Game.CounterStackItem(item.Id);
            }
        }

        /// <summary>"Put a creature card from among the milled cards onto the battlefield under your control."</summary>
        public static IEnumerable<ChoiceRequest> PutMilled(EffectContext c, CardFilter filter)
        {
            var cards = c.Selected.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Graveyard && filter.Matches(o, c)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card enters under your control?", cards, "Take {0}");
            yield return ask;
            foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, false)) yield return request;
        }

        public static void LoseCounters(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).ToList())
            {
                if (player.PoisonCounters > 0) c.Game.AddPoison(player.PlayerId, -player.PoisonCounters);
                foreach (var type in player.Counters.Where(n => n.Value > 0).Select(n => n.Key).ToList()) c.Game.AddPlayerCounters(player.PlayerId, type, -player.GetCounters(type));
            }
        }

        /// <summary>"Each player's life total becomes the number of creatures they control."</summary>
        public static void LifeBecomes(EffectContext c, CardFilter what)
        {
            var totals = PlayerSet.Everyone.Find(c).Select(p => (Player: p, Life: p.Battlefield.Count(o => what.Matches(o, c)))).ToList();
            foreach (var (player, life) in totals.Where(t => t.Life != t.Player.Life)) c.Game.ChangeLife(player.PlayerId, life - player.Life);
        }

        /// <summary>"When this Aura leaves the battlefield, enchanted permanent's controller sacrifices it."</summary>
        public static void SacrificeEnchanted(EffectContext c)
        {
            var attached = CardSet.Attached.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
            if (attached != null) c.Game.Sacrifice(new[] { attached.InstanceId });
        }

        /// <summary>"You may move any number of +1/+1 counters from this creature onto another target creature."</summary>
        public static IEnumerable<ChoiceRequest> MoveAny(EffectContext c, CardSet to)
        {
            var target = to.Find(c).FirstOrDefault();
            var most = c.Source.GetCounters(CounterType.PlusOnePlusOne);
            if (target == null || !c.IsSourceStillThere || most == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how many +1/+1 counters move onto {target.Name}?",
                Enumerable.Range(0, most + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) yield break;
            c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, -ask.Value);
            c.Game.AddCounters(target.InstanceId, CounterType.PlusOnePlusOne, ask.Value);
        }

        /// <summary>"Return this card from your graveyard to the battlefield attached to target creature."</summary>
        public static IEnumerable<ChoiceRequest> ReturnAttached(EffectContext c, CardSet to)
        {
            var host = to.Find(c).FirstOrDefault();
            if (host == null || c.Source.Zone != ZoneType.Graveyard || !c.IsSourceStillThere) yield break;
            // An Aura that cannot enchant the creature stays where it is. (303.4i)
            var enchant = c.Source.Enchant;
            if (enchant?.Cards?.Matches(host, c) == false || host.IsProtectedFrom(c.Source)) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(c.Source.InstanceId, c.ControllerId, false)) yield return request;
            if (c.Source.Zone == ZoneType.Battlefield) c.Game.Attach(c.Source.InstanceId, host.InstanceId);
        }
    }
}

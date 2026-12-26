using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What the wordings in OracleParser.TailFamilies.cs do.

    /// <summary>"It endures 2": two +1/+1 counters on it, or a 2/2 white Spirit. Without it, only the Spirit is left.</summary>
    internal sealed class Endure : Effect
    {
        private readonly CardSet _cards;
        private readonly Amount _count;

        public Endure(CardSet cards, Amount count)
        {
            _cards = cards;
            _count = count;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var count = _count.Evaluate(context);
            if (count <= 0) yield break;
            var there = _cards.Find(context).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            foreach (var card in _cards.Recall(context))
            {
                var player = context.State.GetPlayer(context.Remember(card).ControllerId);
                if (player.HasLost) continue;
                if (there.Contains(card))
                {
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{card.Name} endures {count}: choose one.", new[]
                    {
                        new ChoiceOption($"Put {Wording.Count(count, "+1/+1 counter")} on {card.Name}", card.InstanceId, 0),
                        new ChoiceOption($"Create a {count}/{count} white Spirit", value: 1)
                    }, card.InstanceId);
                    yield return ask;
                    if (ask.Value == 0)
                    {
                        context.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, count);
                        continue;
                    }
                }
                foreach (var request in context.CreateTokens(player.PlayerId, Tokens.Creature("Spirit", count, count, new[] { "W" }), 1)) yield return request;
            }
        }
    }

    /// <summary>"Incubate 3": an Incubator token with three +1/+1 counters, which can transform into a creature.</summary>
    internal sealed class Incubate : Effect
    {
        private readonly Amount _count;
        public Incubate(Amount count) => _count = count;

        /// <summary>For "its controller incubates X".</summary>
        public PlayerSet Who { get; internal set; } = PlayerSet.You;

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var count = Math.Max(0, _count.Evaluate(context));
            foreach (var player in Who.Find(context).ToList())
            {
                var created = new List<int>();
                foreach (var request in context.CreateTokens(player.PlayerId, Tokens.Incubator, 1, created: created)) yield return request;
                foreach (var id in created)
                {
                    if (count > 0) context.Game.AddCounters(id, CounterType.PlusOnePlusOne, count);
                }
            }
        }
    }

    internal static class TailScripts
    {
        public static IEnumerable<ChoiceRequest> ReturnAtRandom(EffectContext c, CardFilter filter, bool toHand, bool isTapped)
        {
            c.Selected.Clear();
            var options = filter.FindIn(ZoneType.Graveyard, c).ToList();
            if (options.Count == 0) yield break;
            var card = options[c.State.Random.Next(options.Count)];
            c.Selected.Add(card.InstanceId);
            if (toHand) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, isTapped)) yield return request;
        }

        /// <summary>"Into its owner's library third from the top". With fewer cards there, it is the last one. (401.7)</summary>
        public static void PutBelowTheTop(EffectContext c, CardInstance card, int place)
        {
            c.Game.MoveCard(card.InstanceId, ZoneType.Library);
            if (card.Zone != ZoneType.Library) return;
            var top = c.State.GetPlayer(card.OwnerId).Library.Take(place).Select(o => o.InstanceId).Where(id => id != card.InstanceId).ToList();
            c.Game.ArrangeLibraryTop(card.OwnerId, top.Append(card.InstanceId).ToList());
        }

        /// <summary>"Exile cards from the top of your library until you exile cards with total mana value 4 or greater."</summary>
        public static void ExileUpToTotal(EffectContext c, PlayerSet who, int total)
        {
            c.Selected.Clear();
            foreach (var player in who.Find(c))
            {
                var (cards, sum) = (new List<int>(), 0);
                foreach (var card in player.Library)
                {
                    cards.Add(card.InstanceId);
                    if ((sum += card.ManaValue) >= total) break;
                }
                c.Game.MoveCards(cards, ZoneType.Exile);
                c.Selected.AddRange(cards.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
            }
        }

        /// <summary>A life total becomes a number by gaining or losing the difference. (119.5)</summary>
        public static void SetLife(EffectContext c, PlayerSet who, int life)
        {
            foreach (var player in who.Find(c).ToList())
            {
                if (life != player.Life) c.Game.ChangeLife(player.PlayerId, life - player.Life);
            }
        }

        /// <summary>"You recruit": draw a card, then discard a card, and get a Human Soldier for a nonland card.</summary>
        public static IEnumerable<ChoiceRequest> Recruit(EffectContext c)
        {
            foreach (var request in new DrawCards(PlayerSet.You, 1).Run(c)) yield return request;
            var before = c.State.History.Count;
            foreach (var request in new DiscardCards(PlayerSet.You, 1).Run(c)) yield return request;
            if (!c.State.History.Skip(before).Any(e => e.Type == TriggerType.Discards && e.PlayerId == c.ControllerId && !e.Snapshot.Looks.HasType("Land"))) yield break;
            foreach (var request in c.CreateTokens(c.ControllerId, Tokens.Creature("Human Soldier", 1, 1, new[] { "W" }), 1)) yield return request;
        }

        /// <summary>The amounts are all worked out before anybody is dealt damage.</summary>
        public static void HurtEach(EffectContext c, CardSet source, PlayerSet who, Amount amount)
        {
            var from = source.Recall(c).FirstOrDefault();
            if (from == null) return;
            var before = c.CurrentPlayerId;
            var amounts = new List<(int PlayerId, int Amount)>();
            foreach (var player in who.Find(c))
            {
                c.CurrentPlayerId = player.PlayerId;
                amounts.Add((player.PlayerId, amount.Evaluate(c)));
            }
            c.CurrentPlayerId = before;
            foreach (var (playerId, damage) in amounts.Where(a => a.Amount > 0)) c.Game.DealDamage(from.InstanceId, GameTarget.Player(playerId), damage);
        }
    }
}

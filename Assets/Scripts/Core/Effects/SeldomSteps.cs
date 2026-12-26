using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomSteps.cs do.</summary>
    internal static class SeldomStep
    {
        private static void Select(EffectContext c, IEnumerable<int> ids)
        {
            var all = ids.ToList();
            c.Selected.Clear();
            c.Selected.AddRange(all);
        }

        /// <summary>"Discards their hand, then draws that many cards plus one."</summary>
        public static IEnumerable<ChoiceRequest> Rummage(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c))
            {
                var hand = player.Hand.Select(o => o.InstanceId).ToList();
                foreach (var request in c.Game.DiscardByEffect(player.PlayerId, hand)) yield return request;
                foreach (var request in Draws.Take(c, player.PlayerId, hand.Count + 1)) yield return request;
            }
        }

        /// <summary>For Bloodlord of Vaasgoth: whether an opponent was hurt counts at the moment the creature enters.</summary>
        public static void GrowIfBloodied(EffectContext c, int counters)
        {
            if (!(c.Trigger?.Card is CardInstance spell) || spell.Zone != ZoneType.Stack) return;
            var changes = spell.ZoneChangeCount + 1;
            var rule = new ReplacementEffect(ReplacementType.EntersWithCounters)
            {
                Cards = new CardFilter(spell.Name) { Where = (card, _) => card == spell && card.ZoneChangeCount == changes }, CounterType = CounterType.PlusOnePlusOne,
                Amount = new Amount("bloodthirst", x => x.State.History.Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId != x.ControllerId) ? counters : 0)
            };
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{spell.Name} has bloodthirst {counters}.") { Replacement = rule }, Duration.EndOfTurn);
        }

        /// <summary>For Lluwen: one of the milled cards goes on top of the library.</summary>
        public static IEnumerable<ChoiceRequest> PutBack(EffectContext c, CardFilter filter)
        {
            var options = c.MovedCards.Where(o => o.From == ZoneType.Library && o.Card.OwnerId == c.ControllerId).Select(o => c.State.GetCard(o.Card.CardId)).Where(o => o.Zone == ZoneType.Graveyard && filter.Matches(o, c)).Distinct().ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card goes on top of your library?", options, "Put {0} on top", "None");
            yield return ask;
            if (ask.CardId is int id) c.Game.MoveCard(id, ZoneType.Library);
        }

        /// <summary>For Mysterious Stranger.</summary>
        public static IEnumerable<ChoiceRequest> StealSpell(EffectContext c, CardSet cards)
        {
            var ids = cards.Find(c).Select(o => o.InstanceId).ToList();
            c.Game.MoveCards(ids, ZoneType.Exile);
            var exiled = ids.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Exile).ToList();
            if (exiled.Count < 2) yield break;
            var one = exiled[c.State.Random.Next(exiled.Count)];
            c.Game.Write($"{one.Name} is chosen at random.");
            foreach (var request in SeldomScripts.CastCopies(c, new CardSet(one.Name, _ => new[] { one }), true, null)) yield return request;
        }

        /// <summary>For The Ur-Sphinx.</summary>
        public static IEnumerable<ChoiceRequest> MillAndCast(EffectContext c, Amount count)
        {
            foreach (var request in new Mill(PlayerSet.Everyone, count).Run(c)) yield return request;
            var milled = c.MovedCards.Where(o => o.From == ZoneType.Library && o.To == ZoneType.Graveyard).Select(o => c.State.GetCard(o.Card.CardId)).Distinct().ToList();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var theirs = new CardSet($"the cards {player.Name} milled", _ => milled.Where(o => o.OwnerId == player.PlayerId && o.Zone == ZoneType.Graveyard));
                foreach (var request in new CastNow(theirs).Run(c)) yield return request;
            }
        }

        /// <summary>For Back for Seconds.</summary>
        public static IEnumerable<ChoiceRequest> ReturnBetter(EffectContext c, CardSet cards, bool isBetter, int most)
        {
            var ids = cards.Find(c).Select(o => o.InstanceId).ToList();
            var small = ids.Select(c.State.GetCard).Where(o => o.ManaValue <= most).ToList();
            if (isBetter && small.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one do you put onto the battlefield instead of into your hand?", small, "{0}", "None");
                yield return ask;
                if (ask.CardId is int id)
                {
                    ids.Remove(id);
                    foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
                }
            }
            c.Game.MoveCards(ids, ZoneType.Hand);
        }

        /// <summary>For Sin, Spira's Punishment. Each time there is one card less, so it always ends.</summary>
        public static IEnumerable<ChoiceRequest> Remake(EffectContext c)
        {
            while (true)
            {
                var options = c.Controller.Graveyard.Where(o => !o.Face.HasType("Instant") && !o.Face.HasType("Sorcery")).ToList();
                if (options.Count == 0) yield break;
                var card = options[c.State.Random.Next(options.Count)];
                var snapshot = new CardSnapshot(card);
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (card.Zone == ZoneType.Graveyard) yield break;
                foreach (var request in c.Game.CreateTokenCopies(c.ControllerId, new[] { snapshot }, 1, true, null, new List<int>())) yield return request;
                if (!card.GetFace(0).IsLand) yield break;
            }
        }

        /// <summary>"You may blight 1. If you do, ...": what follows can be about the creature with the counter.</summary>
        public static IEnumerable<ChoiceRequest> BlightFor(EffectContext c, int count, Effect then)
        {
            var options = c.Controller.Battlefield.Where(o => o.IsCreature).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: blight {count}? Which creature gets {Wording.Count(count, "-1/-1 counter")}?", options, "{0}", "Don't");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.AddCounters(id, CounterType.MinusOneMinusOne, count);
            Select(c, new[] { id });
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Curator of Destinies: you make the piles, and an opponent sees only one of them.</summary>
        public static IEnumerable<ChoiceRequest> HidePile(EffectContext c, int count)
        {
            var cards = c.Controller.Library.Take(count).ToList();
            foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
            if (cards.Count == 0 || !(c.ChosenPlayerId is int chooser)) yield break;
            var open = new List<CardInstance>();
            foreach (var card in cards)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: where does {card.Name} go? An opponent takes one pile for your hand and sees only the face-up one.", card.InstanceId, "Into the face-up pile", "Into the face-down pile");
                yield return ask;
                if (ask.IsYes) open.Add(card);
            }
            var hidden = cards.Except(open).ToList();
            var names = open.Count == 0 ? "nothing" : string.Join(", ", open.Select(o => o.Name));
            c.Game.Write($"{c.Controller.Name} makes a face-up pile with {names}, and a face-down pile with {Wording.Count(hidden.Count, "card")}.");
            var pick = ChoiceRequest.YesOrNo(chooser, $"{c.Source.Name}: which pile goes into {c.Controller.Name}'s hand? The other goes into the graveyard.", c.Source.InstanceId, $"Face up: {names}", $"Face down: {Wording.Count(hidden.Count, "card")}");
            yield return pick;
            c.Game.MoveCards((pick.IsYes ? open : hidden).Select(o => o.InstanceId).ToList(), ZoneType.Hand);
            c.Game.MoveCards((pick.IsYes ? hidden : open).Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
        }

        public static IEnumerable<ChoiceRequest> MoveCounters(EffectContext c, CardSet from, CardSet to, string type, Effect then)
        {
            var (one, other) = (from.Find(c).FirstOrDefault(), to.Find(c).FirstOrDefault());
            if (one == null || other == null || one == other || one.GetCounters(type) == 0) yield break;
            var (count, before) = (one.GetCounters(type), other.GetCounters(type));
            c.Game.AddCounters(other.InstanceId, type, count);
            // A permanent that cannot have counters gets none, and then they stay where they are.
            if (other.GetCounters(type) == before) yield break;
            c.Game.AddCounters(one.InstanceId, type, -count);
            c.LastAmount = count;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Bre of Clan Stoutarm.</summary>
        public static IEnumerable<ChoiceRequest> DigAndCast(EffectContext c, Amount most)
        {
            var exiled = new List<CardInstance>();
            CardInstance found = null;
            while (found == null && c.Controller.Library.Count > 0)
            {
                var card = c.Controller.Library[0];
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                exiled.Add(card);
                if (!card.GetFace(0).IsLand) found = card;
            }
            if (exiled.Count > 0) c.Game.Write($"{c.Controller.Name} exiles {string.Join(", ", exiled.Select(o => o.Name))}.");
            if (found?.Zone != ZoneType.Exile) yield break;
            var changes = found.ZoneChangeCount;
            foreach (var request in new CastNow(new CardSet(found.Name, _ => new[] { found })) { MaximumManaValue = most }.Run(c)) yield return request;
            if (found.Zone == ZoneType.Exile && found.ZoneChangeCount == changes) c.Game.MoveCard(found.InstanceId, ZoneType.Hand);
        }

        /// <summary>For Nine-Fingers Keene.</summary>
        public static IEnumerable<ChoiceRequest> KeepAll(EffectContext c, int count, CardFilter filter, Condition condition)
        {
            var cards = c.Controller.Library.Take(count).ToList();
            c.Game.Write($"{c.Controller.Name} looks at the top {Wording.Count(cards.Count, "card")} of their library.");
            var options = cards.Where(o => filter.Matches(o, c)).ToList();
            var ask = new ChoiceRequest(ChoiceType.Card, c.ControllerId, $"{c.Source.Name}: you see {string.Join(", ", cards.Select(o => o.Name).DefaultIfEmpty("nothing"))}. Which one do you put onto the battlefield?",
                options.Select(o => new ChoiceOption("Put " + o.Name, cardId: o.InstanceId)).Append(new ChoiceOption("None")), c.Source.InstanceId);
            yield return ask;
            if (ask.CardId is int id)
            {
                cards.Remove(c.State.GetCard(id));
                foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
            }
            var rest = cards.Where(o => o.Zone == ZoneType.Library).OrderBy(_ => c.State.Random.Next(1000000)).Select(o => o.InstanceId).ToList();
            if (condition.IsMet(c)) c.Game.MoveCards(rest, ZoneType.Hand);
            else foreach (var one in rest) c.Game.MoveCard(one, ZoneType.Library, toLibraryBottom: true);
        }
    }
}

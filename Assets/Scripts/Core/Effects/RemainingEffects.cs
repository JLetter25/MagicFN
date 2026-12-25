using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Effects that ask something, for the sentences in OracleParser.RemainingWords.cs.</summary>
    internal static class RemainingScripts
    {
        /// <summary>"Choose a player with the most life or tied for most life. Target creature can't be blocked by creatures that player controls this turn."</summary>
        public static IEnumerable<ChoiceRequest> CannotBeBlockedByPlayer(EffectContext c, CardSet cards)
        {
            var target = cards.Find(c).FirstOrDefault();
            if (target == null) yield break;
            var most = c.State.LivingPlayers.Max(p => p.Life);
            var players = c.State.LivingPlayers.Where(p => p.Life == most).ToList();
            var chosen = players[0].PlayerId;
            if (players.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: whose creatures can't block {target.Name}?", players.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);
                yield return ask;
                chosen = ask.Value;
            }
            var (id, changes) = (target.InstanceId, target.ZoneChangeCount);
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{target.Name} can't be blocked by creatures of {c.State.GetPlayer(chosen).Name}.")
            {
                Rule = new RuleChange(RuleType.BlockRestriction)
                {
                    Cards = new CardFilter(target.Name) { Where = (card, _) => card.InstanceId == id && card.ZoneChangeCount == changes },
                    OtherCards = new CardFilter("creatures of other players") { Where = (card, _) => card.ControllerId != chosen }
                }
            }, Duration.EndOfTurn);
        }

        /// <summary>"Its owner puts it on their choice of the top or bottom of their library", for several cards. Everybody chooses first.</summary>
        public static IEnumerable<ChoiceRequest> OwnersPutAway(EffectContext c, IReadOnlyList<CardInstance> cards)
        {
            var bottom = new List<int>();
            var top = new List<int>();
            foreach (var card in cards.OrderBy(o => c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList().FindIndex(p => p.PlayerId == o.OwnerId)))
            {
                var ask = ChoiceRequest.YesOrNo(card.OwnerId, $"{c.Source.Name}: where does {card.Name} go?", card.InstanceId, "On top of the library", "On the bottom of the library");
                yield return ask;
                (ask.IsYes ? top : bottom).Add(card.InstanceId);
            }
            if (top.Count > 0) c.Game.MoveCards(top, ZoneType.Library);
            if (bottom.Count > 0) c.Game.MoveCards(bottom, ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>"Sacrifice any number of artifacts, enchantments, and/or tokens. Return that many creature cards from your graveyard to the battlefield."</summary>
        public static IEnumerable<ChoiceRequest> SacrificeAndReturn(EffectContext c, CardFilter what, CardFilter cards)
        {
            var given = new List<int>();
            while (true)
            {
                var left = c.Controller.Battlefield.Where(o => what.Matches(o, c) && !given.Contains(o.InstanceId) && !o.HasKeyword(Keyword.CannotBeSacrificed)).ToList();
                if (left.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: sacrifice any number, and return as many cards ({given.Count} so far).", left, "Sacrifice {0}", "Nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                given.Add(ask.CardId.Value);
            }
            if (given.Count == 0) yield break;
            c.Game.Sacrifice(given);
            var returned = new List<int>();
            while (returned.Count < given.Count)
            {
                var left = c.Controller.Graveyard.Where(o => cards.Matches(o, c) && !returned.Contains(o.InstanceId)).ToList();
                if (left.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card returns ({returned.Count + 1} of {given.Count})?", left, "Return {0}");
                yield return ask;
                returned.Add(ask.CardId.Value);
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(returned, _ => c.ControllerId, false)) yield return request;
        }

        /// <summary>
        /// Returns the exiled cards under their owners' control, with one more counter on those that have the type for it.
        /// </summary>
        /// <param name="find">Which counter a card gets, and what it has to be for that.</param>
        public static IEnumerable<ChoiceRequest> ReturnGrown(EffectContext c, params (string Counter, string Type)[] counters)
        {
            var cards = CardSet.Selected.Find(c).Where(o => o.Zone == ZoneType.Exile).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(cards.Select(o => o.InstanceId).ToList(), id => id.OwnerId, false)) yield return request;
            foreach (var card in cards.Where(o => o.Zone == ZoneType.Battlefield))
            {
                foreach (var counter in counters.Where(o => card.Effective.HasType(o.Type)).Select(o => o.Counter).ToList()) c.Game.AddCounters(card.InstanceId, counter, 1);
            }
        }

        /// <summary>"Return it to the battlefield with one fewer revival counter on it at the beginning of the next end step."</summary>
        public static IEnumerable<ChoiceRequest> ReturnWithFewer(EffectContext c, string type)
        {
            var had = 0;
            c.Trigger?.Snapshot?.Counters.TryGetValue(type, out had);
            var (card, changes) = (c.Source, c.Source.ZoneChangeCount);
            if (!c.IsTriggerCardStillThere) return Enumerable.Empty<ChoiceRequest>();
            return new SetUpTrigger("Return it to the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(x => Return(x))).Run(c);

            IEnumerable<ChoiceRequest> Return(EffectContext x)
            {
                if (card.ZoneChangeCount != changes) yield break;
                foreach (var request in x.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false)) yield return request;
                if (card.Zone == ZoneType.Battlefield && had > 1) x.Game.AddCounters(card.InstanceId, type, had - 1);
            }
        }
    }
}

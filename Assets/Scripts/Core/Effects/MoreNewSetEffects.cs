using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What cards of the newest sets do when it takes more than a few lines. See OracleParser.NewSetsMore.cs.</summary>
    internal static class MoreNewSetScripts
    {
        /// <summary>
        /// "Put ten charge counters on it. If you do, remove ten charge counters from it at the beginning of the next end step." When it gets none, there
        /// is nothing to do later.
        /// </summary>
        public static IEnumerable<ChoiceRequest> PutForNow(EffectContext c, CardSet cards, string type, int count)
        {
            var before = cards.Find(c).ToDictionary(o => o, o => o.GetCounters(type));
            foreach (var card in before.Keys) c.Game.AddCounters(card.InstanceId, type, count);
            c.Selected.Clear();
            c.Selected.AddRange(before.Where(o => o.Key.GetCounters(type) > o.Value).Select(o => o.Key.InstanceId));
            if (c.Selected.Count == 0) yield break;
            var later = new SetUpTrigger($"At the beginning of the next end step, remove {Wording.Number(count)} {type} counters from it.", new TriggerCondition(TriggerType.EndStep), new RemoveCounters(CardSet.Selected, type, count));
            foreach (var request in later.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Spells

        /// <summary>"If you cast a spell this way, ..." happens as soon as it is cast, before anything of it resolves.</summary>
        public static IEnumerable<ChoiceRequest> CastAndThen(EffectContext c, CastNow cast, Effect then)
        {
            c.LastAmount = 0;
            foreach (var request in cast.Run(c)) yield return request;
            if (c.LastAmount < 1) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Create a copy of this card. You may cast the copy." It is paid for like any other spell, and a copy that is not cast is gone (704.5e).</summary>
        public static IEnumerable<ChoiceRequest> CastCopyOfItself(EffectContext c)
        {
            if (!c.IsSourceStillThere) yield break;
            var copy = c.Game.CopyCard(c.Source.InstanceId, c.ControllerId);
            foreach (var request in new CastNow(new CardSet(copy.Name, _ => new[] { copy })) { IsFree = false }.Run(c)) yield return request;
            if (copy.Zone == ZoneType.Exile) c.State.StrayTokens.Add(copy);
        }

        // ---------------------------------------------------------------- Cards

        /// <summary>
        /// "Target opponent reveals X cards from their hand. You choose one of those cards. That player exiles it." They choose what they reveal, and
        /// reveal everything when they have no more than that. The chosen card is the one that "it" means afterwards.
        /// </summary>
        public static IEnumerable<ChoiceRequest> ChooseOfRevealed(EffectContext c, PlayerSet who, Amount count, bool isExiled)
        {
            c.Selected.Clear();
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var n = Math.Max(0, count.Evaluate(c));
            var (left, shown) = (player.Hand.ToList(), new List<CardInstance>());
            if (left.Count <= n) shown.AddRange(left);
            while (shown.Count < n && shown.Count < left.Count)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {Wording.Count(n - shown.Count, shown.Count == 0 ? "card" : "more card")} do you reveal? {c.Controller.Name} chooses one of them.",
                    left.Except(shown), "Reveal {0}").Showing(left, o => shown.Contains(o) ? "revealed" : null);
                yield return ask;
                shown.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (shown.Count == 0) yield break;
            c.Game.Write($"{player.Name} reveals {string.Join(", ", shown.Select(o => o.Name))}.");
            var one = shown[0];
            if (shown.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of these cards does {player.Name} {(isExiled ? "exile" : "discard")}?", shown, "{0}").Showing(shown);
                yield return ask;
                one = c.State.GetCard(ask.CardId.Value);
            }
            if (!isExiled)
            {
                foreach (var request in c.Game.DiscardByEffect(player.PlayerId, new[] { one.InstanceId })) yield return request;
            }
            else
            {
                c.Game.MoveCards(new[] { one.InstanceId }, ZoneType.Exile);
                if (c.State.IsMoveOpen) yield return null;
                if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, new[] { one.InstanceId }, false);
            }
            c.Selected.Clear();
            if (!isExiled || one.Zone == ZoneType.Exile) c.Selected.Add(one.InstanceId);
        }

        /// <summary>"Exile up to one creature card from that player's graveyard." Nothing is targeted.</summary>
        public static IEnumerable<ChoiceRequest> ChooseFromGraveyardOf(EffectContext c, PlayerSet who, CardFilter filter, string does)
        {
            c.Selected.Clear();
            var cards = who.Find(c).SelectMany(p => p.Graveyard).Where(o => filter.Matches(o, c)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you {does}?", cards, Wording.Capitalize(does) + " {0}", "None").Showing(cards);
            yield return ask;
            if (ask.CardId is int id) c.Selected.Add(id);
        }

        /// <summary>"You may put a land card from among them into your hand", for cards that were milled just now, and perhaps "If you don't, ...".</summary>
        /// <param name="otherwise">What happens when none of them was put into the hand, also when none could be. Null for nothing.</param>
        public static IEnumerable<ChoiceRequest> TakeMilled(EffectContext c, CardFilter filter, Effect otherwise)
        {
            if (c.State.IsMoveOpen) yield return null;
            var milled = c.FindSelected().ToList();
            var options = milled.Where(o => filter.Matches(o, c)).ToList();
            if (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: put {Wording.One(filter.Text)} into your hand?", options, "Take {0}", "Take nothing").Showing(milled);
                yield return ask;
                if (ask.CardId is int id)
                {
                    c.Game.MoveCard(id, ZoneType.Hand);
                    yield break;
                }
            }
            if (otherwise != null) foreach (var request in otherwise.Run(c)) yield return request;
        }

        /// <summary>For Sanar, Innovative First-Year.</summary>
        public static IEnumerable<ChoiceRequest> ExileOneOfEachColor(EffectContext c)
        {
            var (pile, chosen) = (c.Pile, new List<CardInstance>());
            c.Selected.Clear();
            var colors = c.Controller.Battlefield.SelectMany(o => o.Effective.Colors).Distinct().OrderBy(o => o).ToList();
            foreach (var color in pile == null ? new List<ManaType>() : colors)
            {
                var options = pile.Rest.Where(o => o.Effective.Colors.Contains(color) && !chosen.Contains(o)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile a {ManaCost.NameColor(color)} card? You may cast it this turn.", options, "Exile {0}", "None").Showing(pile.Rest, o => chosen.Contains(o) ? "chosen" : null);
                yield return ask;
                if (ask.CardId is int id) chosen.Add(c.State.GetCard(id));
            }
            c.Game.MoveCards(chosen.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            if (c.State.IsMoveOpen) yield return null;
            c.Game.Shuffle(c.ControllerId);
            c.Selected.AddRange(chosen.Where(o => o.Zone == ZoneType.Exile).Select(o => o.InstanceId));
        }

        // ---------------------------------------------------------------- Tokens

        /// <summary>A Curse token attached to a player. It is not created when it could not be there (303.4i).</summary>
        public static IEnumerable<ChoiceRequest> CreateCurse(EffectContext c, CardDefinition curse, PlayerSet who)
        {
            var trial = new CardInstance(c.State, 0, curse, c.ControllerId, false, true);
            var players = who.Find(c).Where(p => !p.HasLost && !p.IsProtectedFrom(trial)).ToList();
            foreach (var player in players)
            {
                var created = new List<int>();
                foreach (var request in c.CreateTokens(c.ControllerId, curse, 1, created: created)) yield return request;
                // With Doubling Season there are two of them, and another effect may have made something else of them.
                foreach (var id in created.Where(id => c.State.GetCard(id).IsAura)) c.Game.AttachToPlayer(id, player.PlayerId);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Do this only once each turn", for casting a card. It counts once a card was cast.</summary>
    internal sealed class OnceEachTurn : Effect
    {
        private readonly Effect _effect;
        public OnceEachTurn(Effect effect) => _effect = effect;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (context.Source.WasUsedThisTurn(this)) yield break;
            context.LastAmount = 0;
            foreach (var request in _effect.Run(context)) yield return request;
            if (context.LastAmount > 0) context.Source.UseOncePerTurn(this);
        }
    }

    /// <summary>What the passages in OracleParser.LastWords.cs do.</summary>
    internal static class LastWordScripts
    {
        /// <summary>"If an ability of a permanent is countered this way, that permanent loses all abilities for as long as ~ remains on the battlefield."</summary>
        public static void CounterAndSilence(EffectContext c, int target)
        {
            if (!(StackTargets.Find(c, target) is StackItem item)) return;
            c.TargetControllers[target] = item.ControllerId;
            c.Game.CounterStackItem(item.Id);
            var card = c.State.GetCard(item.SourceCardId);
            var isSame = item.SourceSnapshot == null || item.SourceSnapshot.ZoneChangeCount == card.ZoneChangeCount;
            if (c.State.Stack.Any(i => i.Id == item.Id) || !c.IsSourceStillThere || c.Source.Zone != ZoneType.Battlefield || !isSame || card.Zone != ZoneType.Battlefield) return;
            if (!card.Effective.HasType("Artifact") && !card.IsCreature && !card.IsPlaneswalker) return;
            var (source, changes) = (c.Source, c.Source.ZoneChangeCount);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { RemovesAbilities = true }, Duration.Permanent, c.ControllerId)
            {
                IsOver = () => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != changes
            });
        }

        /// <summary>"You may remove a hit counter from a card that player owns in exile. If you do, ..."</summary>
        public static IEnumerable<ChoiceRequest> TakeCounterInExile(EffectContext c, PlayerSet who, string type, Effect then)
        {
            var cards = who.Find(c).SelectMany(p => p.Exile).Where(o => o.GetCounters(type) > 0).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: remove a {type} counter from a card in exile?", cards, "Remove it from {0}", "Don't remove one");
            yield return ask;
            if (ask.CardId == null) yield break;
            c.Game.AddCounters(ask.CardId.Value, type, -1);
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Create a token that's a copy of one of them."</summary>
        public static IEnumerable<ChoiceRequest> CopyOneOf(EffectContext c, CardSet cards)
        {
            // What has left the battlefield since is copied as it last was there.
            var those = cards.Recall(c).Distinct().ToList();
            if (those.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: create a copy of which one?", those, "Copy {0}");
            if (those.Count > 1) yield return ask;
            var one = those.Count > 1 ? c.State.GetCard(ask.CardId.Value) : those[0];
            foreach (var request in new CreateTokenCopy(new CardSet(one.Name, _ => new[] { one }), 1).Run(c)) yield return request;
        }
    }
}

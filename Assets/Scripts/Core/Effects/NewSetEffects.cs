using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// "For as long as that player is the monarch": what the other effect starts ends as soon as that is no longer so, and it does not even start after it
    /// (611.2b). It does not matter what becomes of the card with the ability, unlike in <see cref="ForAsLongAs"/>.
    /// </summary>
    internal sealed class WhileSo : Effect
    {
        private readonly Effect _effect;
        private readonly Func<EffectContext, Func<bool>> _find;

        /// <param name="effect">What happens.</param>
        /// <param name="find">Finds out, as this happens, what has to stay so.</param>
        public WhileSo(Effect effect, Func<EffectContext, Func<bool>> find)
        {
            _effect = effect;
            _find = find;
        }

        internal override bool IsPossible(EffectContext context) => _find(context)() && _effect.IsPossible(context);

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var isSo = _find(context);
            if (!isSo()) yield break;
            var before = context.State.ContinuousEffects.ToList();
            foreach (var request in _effect.Run(context)) yield return request;
            foreach (var effect in context.State.ContinuousEffects.Except(before)) (effect.IsOver, effect.Duration) = (() => !isSo(), Duration.Permanent);
        }
    }

    /// <summary>What cards of the newest sets do when it takes more than a few lines. See OracleParser.NewSets.cs.</summary>
    internal static class NewSetScripts
    {
        // ---------------------------------------------------------------- Counters

        /// <summary>"Put a stun counter on one of them": the player chooses which one now, among those that are still there.</summary>
        public static IEnumerable<ChoiceRequest> PutOnOne(EffectContext c, CardSet cards, string type)
        {
            if (c.State.IsMoveOpen) yield return null;
            var options = cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).Distinct().ToList();
            if (options.Count == 0) yield break;
            var card = options[0];
            if (options.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which one gets {Wording.AddArticle(type)} counter?", options, "{0}");
                yield return ask;
                card = c.State.GetCard(ask.CardId.Value);
            }
            c.Game.AddCounters(card.InstanceId, type, 1);
        }

        /// <summary>For "Remove all counters from target permanent. Draw a card for each counter removed this way."</summary>
        public static void RemoveAll(EffectContext c, CardSet cards)
        {
            var removed = 0;
            foreach (var card in cards.Find(c).ToList())
            {
                foreach (var kind in card.Counters.ToList())
                {
                    var before = card.GetCounters(kind.Key);
                    c.Game.AddCounters(card.InstanceId, kind.Key, -kind.Value);
                    removed += before - card.GetCounters(kind.Key);
                }
            }
            c.LastAmount = removed;
        }

        // ---------------------------------------------------------------- Hands and copies

        /// <summary>"As ~ enters, look at an opponent's hand": which opponent is chosen first.</summary>
        public static IEnumerable<ChoiceRequest> LookAtHand(EffectContext c)
        {
            var opponents = PlayerSet.Opponents.Find(c);
            if (opponents.Count == 0) yield break;
            var opponent = opponents[0];
            if (opponents.Count > 1)
            {
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: whose hand do you look at?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);
                yield return ask;
                opponent = c.State.GetPlayer(ask.Value);
            }
            c.Game.Write($"{c.Controller.Name} looks at the hand of {opponent.Name}.");
            c.Game.LookAt(c.ControllerId, opponent.Hand);
        }

        /// <summary>"Copy those exiled cards. You may cast up to three of the copies without paying their mana costs." The other copies are gone after that.</summary>
        public static IEnumerable<ChoiceRequest> CastSomeCopies(EffectContext c, CardSet cards, int most)
        {
            var copies = cards.Find(c).Where(o => o.Zone == ZoneType.Exile && !o.IsToken).ToList().Select(o => c.Game.CopyCard(o.InstanceId, c.ControllerId)).ToList();
            foreach (var request in new CastNow(new CardSet("the copies", _ => copies)) { IsAnyNumber = true, Most = most }.Run(c)) yield return request;
            c.State.StrayTokens.AddRange(copies.Where(o => o.Zone == ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Damage

        /// <summary>"That creature" in "whenever damage from a creature is prevented this way", as long as it is still there.</summary>
        public static CardSet PreventedSource { get; } = new CardSet("that creature", c =>
            c.Prevented is DamagePart part && part.Source.Zone == ZoneType.Battlefield && part.Source.ZoneChangeCount == part.ZoneChangeCount ? new[] { part.Source } : Array.Empty<CardInstance>());
    }
}

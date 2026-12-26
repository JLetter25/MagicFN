using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the ability words do that only a few cards have, such as kinship and radiance.</summary>
    internal static class AbilityWordScripts
    {
        /// <summary>"Hold for Ransom's controller sacrifices it and draws a card." Who that is has to be known before it is sacrificed.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeAndDraw(EffectContext c, CardSet cards)
        {
            var controllers = PlayerSet.ControllerOf(cards).Find(c).ToList();
            foreach (var request in new Sacrifice(cards) { IsByTheirControllers = true }.Run(c)) yield return request;
            foreach (var request in new DrawCards(new PlayerSet("its controller", _ => controllers), 1).Run(c)) yield return request;
        }

        /// <summary>"You may look at the top card of your library. If it shares a creature type with this creature, you may reveal it. If you do, ..."</summary>
        public static IEnumerable<ChoiceRequest> Kinship(EffectContext c, Effect then)
        {
            var card = c.Controller.Library.FirstOrDefault();
            if (card == null) yield break;
            // The player has looked at it also when it cannot be revealed.
            c.Game.LookAt(c.ControllerId, new[] { card });
            if (!Subtypes.ShareCreatureType(card.Effective, c.Remember(c.Source).Looks)) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: the top card of your library is {card.Name}. Reveal it?", c.Source.InstanceId, "Reveal it", "Don't reveal it");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            c.Selected.Clear();
            c.Selected.Add(card.InstanceId);
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Reveal any number of green cards in your hand." They are "those cards" and "the cards revealed this way" after that.</summary>
        public static IEnumerable<ChoiceRequest> RevealAnyNumber(EffectContext c, CardFilter filter)
        {
            var picked = new List<CardInstance>();
            var cards = c.Controller.Hand.Where(o => filter.Matches(o, c)).ToList();
            foreach (var request in Picking.AnyNumber(c.ControllerId, $"{c.Source.Name}: reveal which cards from your hand?", cards, "Reveal {0}", "Reveal no more", picked)) yield return request;
            if (picked.Count > 0) c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", picked.Select(o => o.Name))}.");
            c.Selected.Clear();
            c.Selected.AddRange(picked.Select(o => o.InstanceId));
            c.Pile = new LibraryPile(picked);
            c.LastAmount = picked.Count;
        }

        /// <summary>For radiance: the target, and what shares a color with it.</summary>
        public static IEnumerable<CardInstance> Radiate(EffectContext c, CardSet one, CardFilter others)
        {
            var targets = one.Find(c);
            return targets.Concat(others.FindIn(ZoneType.Battlefield, c).Where(o => targets.Any(t => t != o && t.Effective.Colors.Intersect(o.Effective.Colors).Any())));
        }

        /// <summary>"Other creatures can't attack this turn": other than that one, and also those that come later.</summary>
        public static IEnumerable<ChoiceRequest> OthersCannotAttack(EffectContext c, CardSet one)
        {
            // The damage may have destroyed it, and then nothing can attack.
            if (c.State.IsMoveOpen) yield return null;
            var safe = one.Find(c).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            ForbidAttacks(c, card => !safe.Contains((card, card.ZoneChangeCount)));
        }

        public static IEnumerable<ChoiceRequest> TheirsCannotAttack(EffectContext c, PlayerSet players)
        {
            var ids = players.Find(c).Select(p => p.PlayerId).ToList();
            ForbidAttacks(c, card => ids.Contains(card.ControllerId));
            yield break;
        }

        private static void ForbidAttacks(EffectContext c, Func<CardInstance, bool> affects) =>
            c.Game.AddContinuousEffect(new ContinuousEffect(new CardInstance[0], new Modification { Keywords = new[] { Keyword.CannotAttack } }, Duration.EndOfTurn, c.ControllerId)
            {
                AlsoLater = card => card.Effective.HasType("Creature") && affects(card)
            });
    }
}

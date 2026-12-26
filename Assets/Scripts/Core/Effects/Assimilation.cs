using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// To assimilate something is to get control of it with a +1/+1 counter, as a Borg artifact creature that has no other creature types. What is not
    /// on the battlefield enters that way (701.72).
    /// </summary>
    internal static class Assimilation
    {
        private const string Mark = "assimilated";
        private const string WithSourceMark = "assimilated with the source";

        /// <param name="enter">Puts the cards onto the battlefield under the control of the player who assimilates them.</param>
        public static Effect Entering(Effect enter) => EnterAs.Create(enter, new Act(c => Change(c, CardSet.Selected.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())));

        public static Effect OfPermanents(CardSet cards) => new Act(c =>
        {
            var permanents = cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            if (permanents.Count == 0) return;
            c.Game.AddContinuousEffect(new ContinuousEffect(permanents, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = c.ControllerId });
            Change(c, permanents);
        }) { Needs = c => cards.Find(c).Count > 0 };

        private static void Change(EffectContext c, IReadOnlyCollection<CardInstance> cards)
        {
            if (cards.Count == 0) return;
            c.Game.PutTogether(() => { foreach (var card in cards) c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 1); });
            c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { RemovesCreatureTypes = true, AddTypes = new[] { "Artifact", "Creature", "Borg" } }, Duration.Permanent, c.ControllerId));
            c.RememberAs(Mark, c.Recalled(Mark).Concat(cards.Select(o => o.InstanceId)));
            if (c.IsSourceStillThere) c.Source.HasAssimilated.AddRange(cards.Select(o => (o.InstanceId, o.ZoneChangeCount)));
        }

        /// <summary>For "If you can't, ...".</summary>
        public static bool HasHappened(EffectContext c) => c.Recalled(Mark).Count > 0;

        /// <summary>
        /// The permanents "assimilated with" the source, whatever they have become since (607.2). An effect that exiles them finds the same cards again in
        /// exile, to return them.
        /// </summary>
        public static CardSet WithSource(string text) => new CardSet(text, c =>
        {
            var known = c.Recalled(WithSourceMark);
            if (known.Count > 0) return known.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Battlefield || o.Zone == ZoneType.Exile).ToList();
            var found = c.State.Battlefield.Where(o => c.Source.HasAssimilated.Contains((o.InstanceId, o.ZoneChangeCount))).ToList();
            c.RememberAs(WithSourceMark, found.Select(o => o.InstanceId));
            return found;
        });
    }
}

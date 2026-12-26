using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LastMiddleCasting.cs do when it takes more than a few lines.</summary>
    internal static class LastMiddleCasting
    {
        /// <summary>The card of this ability, which was exiled to pay for it and is still there.</summary>
        public static CardSet ExiledSelf => new CardSet("this card", c => IsExiledSelf(c) ? new[] { c.Source } : Array.Empty<CardInstance>());

        private static bool IsExiledSelf(EffectContext c) => c.Source.Zone == ZoneType.Exile && c.Item?.SourceSnapshot != null && c.Source.ZoneChangeCount == c.Item.SourceSnapshot.ZoneChangeCount + 1;

        /// <summary>"When you cast it this turn, ...": for cards that can be cast from where they are now.</summary>
        public static IEnumerable<ChoiceRequest> WhenCast(EffectContext c, CardSet cards, string text, Effect then)
        {
            // Being cast is the next move of each of them. After any other it is a new object.
            var watched = cards.Find(c).ToDictionary(o => o.InstanceId, o => o.ZoneChangeCount + 1);
            if (watched.Count == 0) return Enumerable.Empty<ChoiceRequest>();
            var when = new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter(cards.Text) { Where = (card, _) => watched.TryGetValue(card.InstanceId, out var n) && n == card.ZoneChangeCount }) { Player = Side.You };
            return new SetUpTrigger(text, when, then) { Lasts = Duration.EndOfTurn, KeepsNewEvent = true }.Run(c);
        }

        /// <summary>"Target land gains ... until this card is cast from exile." If the card leaves exile in another way, the land keeps it.</summary>
        public static void GainUntilCast(EffectContext c, CardSet cards, Modification change)
        {
            var (card, afterCasting, isExiled) = (c.Source, c.Source.ZoneChangeCount + 1, IsExiledSelf(c));
            c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), change, Duration.Permanent, c.ControllerId)
            {
                // Only by being cast does a card come from exile onto the stack.
                IsOver = () => isExiled && card.Zone == ZoneType.Stack && card.ZoneChangeCount == afterCasting
            });
        }

        /// <summary>"Whenever ... this turn, copy the exiled card. You may cast the copy without paying its mana cost."</summary>
        public static IEnumerable<ChoiceRequest> CastCopiesLater(EffectContext c, CardSet cards, SetUpTrigger later)
        {
            var exiled = cards.Find(c).Where(o => o.Zone == ZoneType.Exile).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            if (exiled.Count == 0) return Enumerable.Empty<ChoiceRequest>();
            return later.With(_ => new Script(x => StapleScripts.CastCopies(x, exiled.Where(o => o.Card.Zone == ZoneType.Exile && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card).ToList()))).Run(c);
        }

        /// <summary>For Triple Triad: the card that you own of those that were exiled, and all that have a lesser mana value.</summary>
        public static IEnumerable<CardInstance> FindWon(EffectContext c)
        {
            var cards = c.Selected.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Exile).ToList();
            var own = cards.FirstOrDefault(o => o.OwnerId == c.ControllerId);
            return own == null ? Enumerable.Empty<CardInstance>() : cards.Where(o => o == own || o.ManaValue < own.ManaValue);
        }
    }
}

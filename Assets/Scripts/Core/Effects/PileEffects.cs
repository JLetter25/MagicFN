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
    /// "Look at the top four cards of that player's library, exile one of them face down, then put the rest on the bottom
    /// of that library in a random order."
    /// </summary>
    internal sealed class ExileFromTop : Effect
    {
        private readonly PlayerSet _whose;
        private readonly Amount _count;
        private readonly int _exiled;

        public ExileFromTop(PlayerSet whose, Amount count, int exiled)
        {
            _whose = whose;
            _count = count;
            _exiled = exiled;
        }

        /// <summary>The rest goes there and not to the bottom of the library.</summary>
        public bool RestToGraveyard { get; set; }

        /// <summary>The rest goes to the bottom in any order, and not in a random one.</summary>
        internal bool IsInAnyOrder { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var player = _whose.Find(context).FirstOrDefault();
            context.Selected.Clear();
            var cards = player?.Library.Take(Math.Max(0, _count.Evaluate(context))).ToList();
            if (cards == null || cards.Count == 0) yield break;
            var chosen = new List<int>();
            while (chosen.Count < _exiled && chosen.Count < cards.Count)
            {
                var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: exile one of the top cards of {player.Name}'s library face down.", cards.Where(c => !chosen.Contains(c.InstanceId)), "Exile {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            context.Game.ExileFaceDown(chosen, context.ControllerId);
            context.Game.LinkExiledCards(context.Item, chosen, false);
            var rest = cards.Where(c => !chosen.Contains(c.InstanceId)).ToList();
            if (RestToGraveyard) context.Game.MoveCards(rest.Select(c => c.InstanceId).ToList(), ZoneType.Graveyard);
            else if (IsInAnyOrder) context.Game.MoveCards(rest.Select(c => c.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true);
            else CardOrders.PutOnBottomAtRandom(context, rest);
            context.Selected.AddRange(chosen.Where(id => context.State.GetCard(id).Zone == ZoneType.Exile));
        }
    }

    /// <summary>"Exchange control of two target creatures." Nothing happens unless both are still there and two players control them. (701.12)</summary>
    internal sealed class ExchangeControl : SimpleEffect
    {
        private readonly CardSet _one;
        private readonly CardSet _other;

        /// <param name="one">Both permanents when <paramref name="other"/> is null.</param>
        /// <param name="other">The second permanent.</param>
        public ExchangeControl(CardSet one, CardSet other)
        {
            _one = one;
            _other = other;
        }

        private List<CardInstance> FindBoth(EffectContext context)
        {
            var cards = _one.Find(context).Concat(_other?.Find(context) ?? Enumerable.Empty<CardInstance>()).Where(c => c.Zone == ZoneType.Battlefield).Distinct().ToList();
            return cards.Count == 2 && cards[0].ControllerId != cards[1].ControllerId ? cards : null;
        }

        /// <summary>It is all or nothing (701.12a and 701.12b).</summary>
        internal override bool IsPossible(EffectContext context) => FindBoth(context) != null;

        protected override void Apply(EffectContext context)
        {
            var cards = FindBoth(context);
            context.Selected.Clear();
            if (cards == null) return;
            var controllers = cards.Select(c => c.ControllerId).ToList();
            for (var i = 0; i < 2; i++)
            {
                context.Game.AddContinuousEffect(new ContinuousEffect(new[] { cards[i] }, new Modification(), Duration.Permanent, context.ControllerId) { NewControllerId = controllers[1 - i] });
            }
            context.Selected.AddRange(cards.Select(c => c.InstanceId));
        }
    }
}

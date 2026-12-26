using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"You choose a nonland card from it. That player discards that card." The hand has been revealed before.</summary>
    internal sealed class TakeFromHand : Effect
    {
        private readonly PlayerSet _who;
        private readonly CardFilter _filter;
        private readonly int _count;

        public TakeFromHand(PlayerSet who, CardFilter filter, int count)
        {
            _who = who;
            _filter = filter;
            _count = count;
        }

        /// <summary>False when the cards are exiled.</summary>
        public bool Discards { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            context.Selected.Clear();
            foreach (var player in _who.Find(context).ToList())
            {
                var chosen = new List<int>();
                while (chosen.Count < _count)
                {
                    var options = player.Hand.Where(c => !chosen.Contains(c.InstanceId) && _filter.Matches(c, context)).ToList();
                    if (options.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(context.ControllerId, $"{context.Source.Name}: choose a card from {player.Name}'s hand.", options, Discards ? "Discard {0}" : "Exile {0}");
                    yield return ask;
                    chosen.Add(ask.CardId.Value);
                }
                context.Selected.AddRange(chosen);
                context.LastAmount = chosen.Count;
                if (!Discards) context.Game.MoveCards(chosen, Models.ZoneType.Exile);
                else foreach (var request in context.Game.DiscardByEffect(player.PlayerId, chosen)) yield return request;
            }
        }
    }
}

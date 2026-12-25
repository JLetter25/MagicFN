using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// "Starting with you, each player votes for time or money" (rule 701.38). The votes stay in
    /// <see cref="EffectContext.Votes"/> for the sentences that follow.
    /// </summary>
    internal sealed class Vote : Effect
    {
        private readonly Func<EffectContext, IReadOnlyList<ChoiceOption>> _findChoices;

        public Vote(IReadOnlyList<string> words) => _findChoices = _ => words.Select((w, i) => new ChoiceOption(char.ToUpperInvariant(w[0]) + w.Substring(1), value: i)).ToList();
        public Vote(CardFilter permanents) => _findChoices = c => permanents.FindIn(ZoneType.Battlefield, c).Select(o => new ChoiceOption(o.Name, o.InstanceId)).ToList();

        /// <summary>Nobody sees what the others chose before all have voted.</summary>
        public bool IsSecret { get; set; }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            context.Votes.Clear();
            var choices = _findChoices(context);
            if (choices.Count == 0) yield break;
            foreach (var voter in context.State.TurnOrderFrom(context.ControllerId).Where(p => !p.HasLost).ToList())
            {
                // Somebody else may choose for everybody, and some have more votes than one.
                var decides = context.State.FindRules(RuleType.ChoosesVotes).Select(r => (int?)r.ControllerId).LastOrDefault() ?? voter.PlayerId;
                var isMine = decides == voter.PlayerId;
                var times = 1 + context.State.FindRules(RuleType.VotesAgain).Count(r => r.ControllerId == voter.PlayerId);
                for (var i = 0; i < times; i++)
                {
                    // More votes than the first are optional, because "you may vote an additional time".
                    var options = i == 0 ? choices : choices.Concat(new[] { new ChoiceOption("Don't vote again", value: -1) }).ToList();
                    var ask = new ChoiceRequest(choices[0].CardId == null ? ChoiceType.Mode : ChoiceType.Card, decides, $"{context.Source.Name}: {(isMine ? "what do you vote for?" : $"what does {voter.Name} vote for?")}", options, context.Source.InstanceId);
                    yield return ask;
                    if (ask.Value == -1) break;
                    context.Votes.Add((voter.PlayerId, ask.CardId ?? ask.Value));
                    if (!IsSecret) context.Game.Write($"{voter.Name} votes for {choices.First(o => (o.CardId ?? o.Value) == (ask.CardId ?? ask.Value)).Label}.");
                }
            }
            if (IsSecret) context.Game.Write("The votes: " + string.Join(", ", context.Votes.Select(v => $"{context.State.GetPlayer(v.PlayerId).Name} for {choices.First(o => (o.CardId ?? o.Value) == v.Choice).Label}")) + ".");
        }

        /// <summary>The permanents with the most votes, or tied for it.</summary>
        public static CardSet Winners => new CardSet("the ones with the most votes", c =>
        {
            var counts = c.Votes.GroupBy(v => v.Choice).ToList();
            var most = counts.Count == 0 ? 0 : counts.Max(g => g.Count());
            return counts.Where(g => g.Count() == most).Select(g => c.State.GetCard(g.Key)).Where(o => o.Zone == ZoneType.Battlefield);
        });
    }

    /// <summary>"For each money vote, ...": once for each, with the voter as <see cref="PlayerSet.Deciding"/>.</summary>
    internal sealed class ForEachVote : Effect
    {
        private readonly int _choice;
        private readonly Effect _effect;

        public ForEachVote(int choice, Effect effect)
        {
            _choice = choice;
            _effect = effect;
        }

        public override IEnumerable<ChoiceRequest> Run(EffectContext context)
        {
            var before = context.DecidingPlayerId;
            foreach (var vote in context.Votes.Where(v => v.Choice == _choice).ToList())
            {
                context.DecidingPlayerId = vote.PlayerId;
                foreach (var request in _effect.Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }
}

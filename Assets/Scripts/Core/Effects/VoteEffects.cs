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
        private readonly bool _mayBeVoter = true;

        public Vote(IReadOnlyList<string> words) => _findChoices = _ => words.Select((w, i) => new ChoiceOption(char.ToUpperInvariant(w[0]) + w.Substring(1), value: i)).ToList();
        public Vote(CardFilter permanents) => _findChoices = c => permanents.FindIn(ZoneType.Battlefield, c).Select(o => new ChoiceOption(o.Name, o.InstanceId)).ToList();

        /// <summary>For a player. The number of a vote is the player's.</summary>
        public Vote(bool mayBeVoter)
        {
            _mayBeVoter = mayBeVoter;
            _findChoices = c => c.State.TurnOrderFrom(c.ControllerId).Where(p => !p.HasLost).Select(p => new ChoiceOption(p.Name, value: p.PlayerId) { Target = GameTarget.Player(p.PlayerId) }).ToList();
        }

        /// <summary>Nobody sees what the others chose before all have voted.</summary>
        public bool IsSecret { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            context.Votes.Clear();
            var all = _findChoices(context);
            if (all.Count == 0) yield break;
            foreach (var voter in context.State.TurnOrderFrom(context.ControllerId).ToList())
            {
                if (voter.HasLost) continue; // They left while others voted.
                // Somebody else may choose for everybody, and some have more votes than one.
                var decides = context.State.FindRules(RuleType.ChoosesVotes).Select(r => (int?)r.ControllerId).LastOrDefault() ?? voter.PlayerId;
                var isMine = decides == voter.PlayerId;
                var choices = _mayBeVoter ? all : all.Where(o => o.Value != voter.PlayerId).ToList();
                if (choices.Count == 0) continue;
                var times = 1 + context.State.FindRules(RuleType.VotesAgain).Count(r => r.ControllerId == voter.PlayerId);
                for (var i = 0; i < times; i++)
                {
                    // More votes than the first are optional, because "you may vote an additional time".
                    var options = i == 0 ? choices : choices.Concat(new[] { new ChoiceOption("Don't vote again", value: -1) }).ToList();
                    var ask = new ChoiceRequest(choices[0].CardId == null ? ChoiceType.Mode : ChoiceType.Card, decides, $"{context.Source.Name}: {(isMine ? "what do you vote for?" : $"what does {voter.Name} vote for?")}", options, context.Source.InstanceId);
                    if (!isMine) ask.OrSomebodyElse();
                    yield return ask;
                    if (ask.Value == -1 || voter.HasLost) break;
                    context.Votes.Add((voter.PlayerId, ask.CardId ?? ask.Value));
                    if (!IsSecret) context.Game.Write($"{voter.Name} votes for {choices.First(o => (o.CardId ?? o.Value) == (ask.CardId ?? ask.Value)).Label}.");
                }
            }
            if (context.Votes.Count > 0) context.Game.Report(new TriggerEvent(TriggerType.FinishesVoting) { PlayerId = context.ControllerId, Votes = context.Votes.ToList() });
            if (IsSecret) context.Game.Write("The votes: " + string.Join(", ", context.Votes.Select(v => $"{context.State.GetPlayer(v.PlayerId).Name} for {all.First(o => (o.CardId ?? o.Value) == v.Choice).Label}")) + ".");
        }

        /// <summary>How many votes a player has received, when the votes were for players.</summary>
        public static int CountFor(EffectContext c, int playerId) => c.Votes.Count(v => v.Choice == playerId);

        public static IEnumerable<ChoiceRequest> DrawForVotes(EffectContext c, PlayerSet who)
        {
            foreach (var player in who.Find(c).Where(p => CountFor(c, p.PlayerId) > 0))
            {
                foreach (var request in new DrawCards(new PlayerSet(player.Name, _ => new[] { player }), CountFor(c, player.PlayerId)).Run(c)) yield return request;
            }
        }

        public static void HurtForVotes(EffectContext c, int damage)
        {
            var hits = PlayerSet.Opponents.Find(c).Select(p => (Player: p, Amount: damage * CountFor(c, p.PlayerId))).Where(p => p.Amount > 0)
                .SelectMany(p => p.Player.Battlefield.Where(o => o.IsCreature).Select(o => GameTarget.Card(o.InstanceId)).Prepend(GameTarget.Player(p.Player.PlayerId)).Select(t => (t, p.Amount))).ToList();
            c.Game.DealDamage(c.Source.InstanceId, hits);
        }

        /// <summary>As many stun counters as votes, on each creature that has any.</summary>
        public static void Stun(EffectContext c)
        {
            foreach (var votes in c.Votes.GroupBy(v => v.Choice).OrderBy(g => g.Key).ToList())
            {
                if (!c.State.TryGetCard(votes.Key, out var creature) || creature.Zone != ZoneType.Battlefield) continue;
                c.Game.AddCounters(creature.InstanceId, CounterType.Stun, votes.Count());
                c.Game.SetTapped(creature.InstanceId, true);
            }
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

        /// <summary>Whether the effect uses the number of votes itself, and does everything at once.</summary>
        internal bool IsTogether { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var before = context.DecidingPlayerId;
            if (IsTogether)
            {
                if (context.Votes.Any(v => v.Choice == _choice)) foreach (var request in _effect.Run(context)) yield return request;
                yield break;
            }
            foreach (var vote in context.Votes.Where(v => v.Choice == _choice).ToList())
            {
                context.DecidingPlayerId = vote.PlayerId;
                foreach (var request in _effect.Run(context)) yield return request;
            }
            context.DecidingPlayerId = before;
        }
    }
}

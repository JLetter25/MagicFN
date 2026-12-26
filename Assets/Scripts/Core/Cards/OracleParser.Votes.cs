using System;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Votes: what players vote for, and what the votes do. The words mean nothing outside of the text that names them.
    internal sealed partial class OracleParser
    {
        private static readonly Regex Voting = new Regex("^(?:starting with you, )?each player (?<secret>secretly )?votes for (?:(?<a>[a-z]+) or (?<b>[a-z]+)|(?:an? )?(?<cards>.+?))(?:, then those votes are revealed)?$", Options);
        private static readonly Regex PerVote = new Regex("^for each (?<word>[a-z]+) vote, (?<rest>.+)$", Options);

        /// <summary>What each player does with their own graveyard.</summary>
        private static readonly Rule[] GraveyardPlayerRules =
        {
            new Rule("return (?:each|all) (?<what>[a-z]+(?: [a-z]+)? cards?) from their graveyard to the battlefield", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                var who = p._who;
                return noun == null || !noun.IsCard || noun.HasZone ? null : new MoveToZone(new CardSet(m.Value, c => who.Find(c).SelectMany(o => o.Graveyard).Where(o => noun.Filter.Matches(o, c)).ToList()), ZoneType.Battlefield);
            }),
            new Rule("return up to (?<n>#) cards from their graveyard to their hand", (p, m) => p.With(m, n =>
                new Sequence(new ChooseCards(p._who, new CardFilter("cards"), ZoneType.Graveyard, n) { IsUpTo = true, IsFromOwn = true }, new MoveToZone(CardSet.Selected, ZoneType.Hand))))
        };

        private static readonly Regex VoteForPlayer = new Regex("^(?<another>another )?player$", Options);

        private Effect ParseVote(string text)
        {
            var match = Voting.Match(text);
            if (match.Success && VoteForPlayer.Match(match.Groups["cards"].Value) is var player && player.Success)
            {
                _scope.IsVoteForPlayer = true;
                return new Vote(mayBeVoter: !player.Groups["another"].Success) { IsSecret = match.Groups["secret"].Success };
            }
            if (match.Success && match.Groups["cards"].Success)
            {
                var cards = ParsePermanents(match.Groups["cards"].Value);
                return cards == null ? null : new Vote(cards) { IsSecret = match.Groups["secret"].Success };
            }
            if (match.Success)
            {
                _scope.Votes = new[] { match.Groups["a"].Value.ToLowerInvariant(), match.Groups["b"].Value.ToLowerInvariant() };
                return new Vote(_scope.Votes) { IsSecret = match.Groups["secret"].Success };
            }
            if (Regex.IsMatch(text, "^exile each permanent with the most votes or tied for most votes$", Options)) return new ExilePermanent(Vote.Winners);
            if (Regex.IsMatch(text, "^choose a permanent owned by the voter and gain control of it$", Options))
            {
                return new Script(c =>
                {
                    var voter = PlayerSet.Deciding.Find(c).First();
                    var theirs = new CardFilter($"permanent owned by {voter.Name}") { Where = (card, _) => card.OwnerId == voter.PlayerId };
                    return new Sequence(new ChooseCards(PlayerSet.You, theirs, ZoneType.Battlefield, 1), new GainControl(CardSet.Selected, Duration.Permanent)).Run(c);
                });
            }
            if (_scope.IsVoteForPlayer && ParseReceivedVotes(text) is Effect received) return received;
            if (Regex.IsMatch(text, "^for each creature with one or more votes, put that many stun counters on it, then tap it$", Options)) return new Act(Vote.Stun);
            match = PerVote.Match(text);
            var choice = match.Success ? FindVote(match.Groups["word"].Value) : -1;
            if (choice < 0) return null;
            var (effect, isTogether) = ParseForEach(() => ParseClause(match.Groups["rest"].Value), CountVotes(choice));
            return effect == null ? null : new ForEachVote(choice, effect) { IsTogether = isTogether };
        }

        /// <summary>What votes for players do.</summary>
        private Effect ParseReceivedVotes(string text)
        {
            if (Regex.IsMatch(text, "^each player draws a card for each vote they received$", Options)) return new Script(c => Vote.DrawForVotes(c, PlayerSet.Everyone));
            if (Regex.IsMatch(text, "^for each vote you received, draw a card$", Options)) return new Script(c => Vote.DrawForVotes(c, PlayerSet.You));
            var match = Regex.Match(text, "^for each vote an opponent received, ~ deals (?<n>[0-9]+) damage to that player and each creature that player controls$", Options);
            return match.Success ? new Act(c => Vote.HurtForVotes(c, int.Parse(match.Groups["n"].Value))) : null;
        }

        private int FindVote(string word) => Array.IndexOf(_scope.Votes, word.ToLowerInvariant());

        /// <summary>"The number of security votes" and "for each death vote".</summary>
        private Amount ParseVoteCount(string text)
        {
            var match = Regex.Match(text, "^(?<word>[a-z]+) votes?$", Options);
            var choice = match.Success ? FindVote(match.Groups["word"].Value) : -1;
            return choice < 0 ? null : CountVotes(choice);
        }

        private static Amount CountVotes(int choice) => new Amount("the votes for it", c => c.Votes.Count(v => v.Choice == choice));

        private Condition ParseVoteCondition(string text)
        {
            var match = Regex.Match(text, "^(?<word>[a-z]+) gets more votes(?<tie> or the vote is tied)?$", Options);
            var choice = match.Success ? FindVote(match.Groups["word"].Value) : -1;
            if (choice < 0) return null;
            var winsTies = match.Groups["tie"].Success;
            return new Condition(text, c => c.Votes.Count(v => v.Choice == choice) - c.Votes.Count(v => v.Choice != choice) is var lead && (lead > 0 || (winsTies && lead == 0)));
        }

        private static readonly StaticRule VoteStaticRule = new StaticRule("While voting, you may vote an additional time|You choose how each player votes", (p, m) =>
            Only(m, new RuleChange(m.Value.StartsWith("While", StringComparison.OrdinalIgnoreCase) ? RuleType.VotesAgain : RuleType.ChoosesVotes) { Player = Side.You }));
    }
}

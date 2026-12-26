using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>What you should know about something before you choose it. The parts are separate, so that whoever knows the card can skip what they do not need.</summary>
    public sealed class ActionDetails
    {
        /// <summary>So many targets are named. More are only counted, and the table shows them.</summary>
        private const int MostNames = 3;
        private static readonly Regex TypeCycling = new Regex("^(?<type>[A-Z][a-z]+(?: [a-z]+)?)cycling$", RegexOptions.CultureInvariant);

        internal ActionDetails(string name, string cost, string text, string meaning, string now, string problem, IReadOnlyList<GameTarget> targets)
        {
            Name = name;
            Cost = cost;
            Text = text;
            Meaning = meaning;
            Now = now;
            Problem = problem;
            Targets = targets;
        }

        /// <summary>For example "Equip" or "Cast Fire". Empty for an ability without a name.</summary>
        public string Name { get; }

        /// <summary>What it costs now, with symbols such as {T}.</summary>
        public string Cost { get; }

        /// <summary>What it does, in the words of the card.</summary>
        public string Text { get; }

        /// <summary>What the keyword means, for people who do not know it. Empty without one.</summary>
        public string Meaning { get; }

        /// <summary>What that is in this game: how large a number is, how much loyalty is left, and what can be aimed at.</summary>
        public string Now { get; }

        /// <summary>Why it cannot be chosen now. Empty when it can.</summary>
        public string Problem { get; }

        /// <summary>What it could be aimed at, to show it on the table.</summary>
        public IReadOnlyList<GameTarget> Targets { get; }

        /// <returns>Null when there is nothing to say.</returns>
        internal static ActionDetails Find(GameState state, GameAction action, int viewerId) => ActionFacts.Of(state, action) is ActionFacts facts ? From(state, facts, viewerId) : null;

        internal static ActionDetails From(GameState state, ActionFacts facts, int viewerId)
        {
            var targets = facts.Targets.Where(t => t.CardId != null || t.PlayerId != null).ToList();
            var now = string.Join(" ", new[] { facts.Now, DescribeTargets(state, targets, viewerId) }.Where(t => t.Length > 0));
            return new ActionDetails(facts.Name, facts.Cost, facts.Effect, FindMeaning(facts.Keyword), now, facts.Problem ?? "", targets);
        }

        internal static ActionDetails Closed(string text, string reason) => new ActionDetails("", "", text, "", "", reason, Array.Empty<GameTarget>());

        private static string DescribeTargets(GameState state, IReadOnlyList<GameTarget> targets, int viewerId)
        {
            if (targets.Count == 0) return "";
            var names = targets.Select(t => t.PlayerId == viewerId ? "you" : CardNotes.NameOf(state, t, viewerId)).Distinct().ToList();
            if (names.Count > MostNames) return $"{targets.Count} possible targets.";
            return $"Can target {(names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[names.Count - 1])}.";
        }

        private static string FindMeaning(string keyword)
        {
            if (keyword == null) return "";
            if (WordHelp.FindMeaning(keyword) is string known) return known;
            var cycling = TypeCycling.Match(keyword);
            if (cycling.Success) return $"Pay the cost and discard it to search your library for {Core.Cards.Wording.AddArticle(cycling.Groups["type"].Value is var type && type == "Basic land" ? "basic land" : type)} card.";
            // "Equip legendary creature" and "Commander ninjutsu"
            return keyword.Split(' ').Select(w => WordHelp.FindMeaning(Core.Cards.Wording.Capitalize(w))).FirstOrDefault(m => m != null) ?? "";
        }
    }
}

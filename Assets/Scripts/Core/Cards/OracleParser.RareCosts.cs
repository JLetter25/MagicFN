using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Costs besides the usual ones: counters of other permanents, "tap X", waterbend, blight, evidence, and costs with "or".
    internal sealed partial class OracleParser
    {
        private const string AnyCounterType = @"[+-]\d/[+-]\d|[a-z]+";
        private static readonly Regex TakesCounters = new Regex($@"^remove (?<count>{Number}) (?:(?<type>{AnyCounterType}) )?counters? from (?:among )?(?<from>.+)$", Options);

        /// <summary>Null when it is not one of these, and false when it is one that cannot be paid here.</summary>
        private bool? AddRareCost(Cost cost, string part)
        {
            switch (part.ToLowerInvariant())
            {
                case "{q}": return cost.UntapsSource = true;
                case "return ~ to its owner's hand": return cost.ReturnsSource = true;
            }
            var match = Regex.Match(part, $@"^waterbend (?<mana>{Mana})$", Options);
            if (match.Success) return cost.Mana == null && AddCost(cost, match.Groups["mana"].Value) && (cost.IsWaterbend = true);
            match = Regex.Match(part, @"^(?<what>blight|collect evidence) (?<n>\d+)$", Options);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                if (match.Groups["what"].Value.Equals("blight", StringComparison.OrdinalIgnoreCase)) cost.Blight = n;
                else cost.Evidence = n;
                return true;
            }
            match = Regex.Match(part, "^(?<what>tap X untapped|discard X) (?<noun>.+)$", Options);
            if (match.Success)
            {
                if (match.Groups["what"].Value.StartsWith("tap", StringComparison.OrdinalIgnoreCase)) return cost.Tap == null && (cost.IsTapX = (cost.Tap = ParsePermanents(match.Groups["noun"].Value)) != null);
                var noun = ParseNoun(match.Groups["noun"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone || cost.DiscardCount > 0) return false;
                cost.Discard = noun.Filter;
                return cost.IsDiscardX = true;
            }
            match = Regex.Match(part, $"^untap (?<count>{Number}) tapped (?<noun>.+)$", Options);
            if (match.Success)
            {
                cost.Untap = ParsePermanents(match.Groups["noun"].Value);
                cost.UntapCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.Untap != null && cost.UntapCount > 0;
            }
            match = Regex.Match(part, $"^exile (?<count>another|{Number}) (?<other>other )?(?<noun>.+ you control)$", Options);
            if (match.Success)
            {
                var isOther = match.Groups["count"].Value == "another";
                cost.PermanentExile = ParseThings((isOther || match.Groups["other"].Success ? "other " : "") + match.Groups["noun"].Value);
                cost.PermanentExileCount = isOther ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.PermanentExile != null && cost.PermanentExileCount > 0;
            }
            match = TakesCounters.Match(part);
            // Counters of one kind on the card itself have their own place.
            if (!match.Success || (match.Groups["from"].Value == "~" && match.Groups["type"].Success)) return null;
            if (cost.TakesCountersFrom != null) return false;
            cost.TakesCounterX = match.Groups["count"].Value == "X";
            cost.TakesCounterCount = cost.TakesCounterX ? 0 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
            cost.TakesCounterType = match.Groups["type"].Success ? match.Groups["type"].Value : null;
            cost.TakesCountersFromOne = Regex.IsMatch(match.Groups["from"].Value, "^(?:an?|another) ", Options);
            cost.TakesCountersFrom = match.Groups["from"].Value == "~" ? new CardFilter("this") { Where = (card, c) => card == c.Source } : ParsePermanents(Regex.Replace(match.Groups["from"].Value, "^(?:an?) ", "", Options));
            return cost.TakesCountersFrom != null && (cost.TakesCounterX || cost.TakesCounterCount > 0);
        }

        /// <summary>A noun for permanents, or two of them: "another creature or a Treasure".</summary>
        private CardFilter ParseThings(string text)
        {
            if (ParsePermanents(text) is CardFilter one) return one;
            var parts = Regex.Split(text, ",? or (?=an? |another )", Options);
            if (parts.Length != 2) return null;
            var filters = parts.Select(p => ParsePermanents(Regex.Replace(p, "^an? ", "", Options))).ToList();
            return filters.Any(f => f == null) ? null : new CardFilter(text) { Where = (card, c) => filters.Any(f => f.Matches(card, c)) };
        }

        private static readonly Regex Forage = new Regex("(?<=^|, )Forage(?=$|, )", Options);

        /// <summary>"{3}, {T} or {U}, {T}: ..." and "Forage: ...", where the player chooses how to pay: they become one ability for each way.</summary>
        private bool TryActivatedEitherWay(string costText, string text, string line)
        {
            List<string> ways = null;
            if (Forage.IsMatch(costText)) ways = new[] { "Exile three cards from your graveyard", "Sacrifice a Food" }.Select(way => Forage.Replace(costText, way)).ToList();
            else
            {
                var split = Regex.Match(costText, @"^(?<first>\{[^ ]+\}(?:, .+)?) or (?<second>\{.+|(?:pay|sacrifice|discard|tap|remove|exile) .+)$", Options);
                if (split.Success) ways = new List<string> { split.Groups["first"].Value, Capitalize(split.Groups["second"].Value) };
            }
            if (ways == null || ways.Any(way => ParseCost(way) == null)) return false;
            var before = (_behavior.Activated.Count, _behavior.ManaOptions.Count);
            foreach (var way in ways)
            {
                _scope = new Scope();
                if (TryActivated(way, text, $"{way}: {text}")) continue;
                _behavior.Activated.RemoveRange(before.Item1, _behavior.Activated.Count - before.Item1);
                _behavior.ManaOptions.RemoveRange(before.Item2, _behavior.ManaOptions.Count - before.Item2);
                return false;
            }
            return true;
        }
    }
}

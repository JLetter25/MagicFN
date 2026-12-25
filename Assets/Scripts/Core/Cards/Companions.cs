using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>What a companion asks of the deck it starts next to.</summary>
    internal sealed class CompanionRule
    {
        /// <param name="text">As on the card.</param>
        /// <param name="findOffenders">The cards of a deck that do not fit.</param>
        public CompanionRule(string text, Func<IReadOnlyList<CardDefinition>, IEnumerable<CardDefinition>> findOffenders)
        {
            Text = text;
            FindOffenders = findOffenders;
        }

        public string Text { get; }
        public Func<IReadOnlyList<CardDefinition>, IEnumerable<CardDefinition>> FindOffenders { get; }
    }

    /// <summary>
    /// Companions (702.139). In Commander one more card may start outside the game when the deck, with its commanders, keeps to what
    /// it asks for, and when its colors are among those of the commanders (903.11).
    /// </summary>
    internal static class Companions
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private const int MinimumDeckSize = 100;
        private static readonly Regex Symbol = new Regex(@"\{[^}]+\}", Options);

        // A cost in front of a colon, but not in quotation marks, and keywords whose reminder text has it there.
        private static readonly Regex HasColon = new Regex(@"^[^"":\n]*: |^(?:equip|cycling|\w+cycling|crew|level up|outlast|reconfigure|fortify|unearth|scavenge|embalm|eternalize|ninjutsu|transmute|reinforce|encore|craft|station)\b", Options | RegexOptions.Multiline);

        /// <summary>Null when the text is not understood.</summary>
        public static CompanionRule Parse(string text)
        {
            CompanionRule Each(Func<CardDefinition, bool> fits) => new CompanionRule(text, deck => deck.Where(c => !fits(c)));

            var match = Regex.Match(text, @"^each permanent card in your starting deck has mana value (?<n>\d+) or less$", Options);
            if (match.Success)
            {
                var most = int.Parse(match.Groups["n"].Value);
                return Each(c => !IsPermanent(c) || c.Cmc <= most);
            }
            if (Regex.IsMatch(text, "^each permanent card in your starting deck has an activated ability$", Options)) return Each(c => !IsPermanent(c) || HasActivated(c));
            if (Regex.IsMatch(text, "^no card in your starting deck has more than one of the same mana symbol in its mana cost$", Options))
            {
                return Each(c => Symbol.Matches(c.Layout == "split" || c.ManaCost.Length > 0 ? c.ManaCost : FirstCost(c)).Cast<Match>().GroupBy(m => m.Value).All(g => g.Count() == 1));
            }
            match = Regex.Match(text, "^your starting deck contains only cards with (?<which>even|odd) mana values(?<lands> and land cards)?$", Options);
            if (match.Success)
            {
                var (rest, lands) = (match.Groups["which"].Value.ToLowerInvariant() == "odd" ? 1 : 0, match.Groups["lands"].Success);
                return Each(c => (lands && IsType(c, "Land")) || (int)c.Cmc % 2 == rest);
            }
            match = Regex.Match(text, @"^your starting deck contains only cards with mana value (?<n>\d+) or greater and land cards$", Options);
            if (match.Success)
            {
                var least = int.Parse(match.Groups["n"].Value);
                return Each(c => IsType(c, "Land") || c.Cmc >= least);
            }
            // A Commander deck has exactly 100 cards, so this can only be met by a deck without a limit.
            if (Regex.IsMatch(text, "^your starting deck contains at least twenty cards more than the minimum deck size$", Options))
            {
                return new CompanionRule(text, deck => deck.Count >= MinimumDeckSize + 20 ? Enumerable.Empty<CardDefinition>() : deck.Take(1));
            }
            match = Regex.Match(text, "^each creature card in your starting deck is an? (?<types>[a-z, ]+) card$", Options);
            if (match.Success)
            {
                var types = Regex.Split(match.Groups["types"].Value, ", or |, | or ", Options).Select(t => t.Trim()).ToList();
                return Each(c => !IsType(c, "Creature") || c.Keywords.Contains(Keyword.Changeling) || types.Any(t => IsType(c, t)));
            }
            if (Regex.IsMatch(text, "^each nonland card in your starting deck shares a card type$", Options))
            {
                return new CompanionRule(text, deck =>
                {
                    // The type that most cards have is what the others miss.
                    var spells = deck.Where(c => !IsType(c, "Land")).ToList();
                    return spells.Count == 0 ? spells : new[] { "Creature", "Artifact", "Enchantment", "Instant", "Sorcery", "Planeswalker", "Battle", "Kindred" }
                        .Select(t => spells.Where(c => !IsType(c, t)).ToList()).OrderBy(o => o.Count).First();
                });
            }
            return Regex.IsMatch(text, "^each nonland card in your starting deck has a different name$", Options)
                ? new CompanionRule(text, deck => deck.Where(c => !IsType(c, "Land")).GroupBy(c => c.Name).Where(g => g.Count() > 1).Select(g => g.First())) : null;
        }

        /// <summary>Why the card cannot be the companion of this deck, as a sentence, or null when it can.</summary>
        public static string FindProblem(CardDefinition companion, IReadOnlyList<CardDefinition> commanders, IReadOnlyList<CardDefinition> others)
        {
            if (!(CardCharacteristics.Of(companion, 0).Behavior.Companion is CompanionRule rule)) return $"{companion.Name} cannot be a companion.";
            var colors = commanders.SelectMany(c => c.ColorIdentity).ToList();
            if (companion.ColorIdentity.Any(c => !colors.Contains(c))) return $"{companion.Name} cannot be the companion of this deck, because it has a color that the commander does not have.";
            var offenders = rule.FindOffenders(commanders.Concat(others).ToList()).Select(c => c.Name).Distinct().ToList();
            if (offenders.Count == 0) return null;
            var names = rule.Text.IndexOf("at least", StringComparison.OrdinalIgnoreCase) >= 0 ? ""
                : $" These cards do not fit: {string.Join(", ", offenders.Take(3))}{(offenders.Count > 3 ? $" and {offenders.Count - 3} more" : "")}.";
            return $"{companion.Name} cannot be the companion of this deck. It asks for this: {rule.Text}.{names}";
        }

        private static string FirstCost(CardDefinition card) => card.CardFaces.Length > 0 ? card.CardFaces[0].ManaCost : card.ManaCost;
        private static bool IsType(CardDefinition card, string type) => card.FrontTypeLine.Split(' ').Contains(type, StringComparer.OrdinalIgnoreCase);
        private static bool IsPermanent(CardDefinition card) => !IsType(card, "Instant") && !IsType(card, "Sorcery");

        private static bool HasActivated(CardDefinition card)
        {
            var behavior = CardCharacteristics.Of(card, 0).Behavior;
            return behavior.Activated.Any(a => !a.IsByRules) || behavior.ManaOptions.Count > 0 || HasColon.IsMatch(card.CardFaces.Length > 0 ? card.CardFaces[0].OracleText : card.OracleText);
        }
    }
}

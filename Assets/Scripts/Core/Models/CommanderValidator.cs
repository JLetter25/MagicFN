using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Commander.Core.Models
{
    /// <summary>
    /// Checks a deck against the Commander deck construction rules. It never throws for a bad deck:
    /// every problem ends up in the returned report.
    /// </summary>
    /// <remarks>
    /// Deck size, singleton, color identity, legality and the number of commanders are errors. Whether a
    /// card may be a commander, and whether two commanders may be paired, are warnings, because those
    /// checks read oracle text and a new mechanic could make them wrong.
    /// </remarks>
    public static class CommanderValidator
    {
        public const int RequiredDeckSize = 100;

        private const string ColorOrder = "WUBRG";
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private static readonly Regex AnyNumberOfCopies =
            new Regex(@"deck can have any number of cards named", Options);

        private static readonly Regex LimitedCopies =
            new Regex(@"deck can have up to (?<count>\w+) cards named", Options);

        // Whtz, the Bibliophile.
        private static readonly Regex NoMaximumDeckSize =
            new Regex(@"has no maximum deck size", Options);

        // The Prismatic Piper, Faceless One and Clara Oswald.
        private static readonly Regex ChoosesColor =
            new Regex(@"is your commander, choose a color before the game begins", Options);

        private static readonly Regex PartnerLine =
            new Regex(@"^Partner(?:\s*—\s*(?<group>[^(\n]+)| with (?<name>[^(\n]+))?\s*(?:\(|$)",
                Options | RegexOptions.Multiline);

        private static readonly string[] NumberWords =
        {
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen",
            "nineteen", "twenty"
        };

        /// <param name="deck">The deck to check.</param>
        /// <param name="cards">Resolved cards, keyed by <see cref="CardEntry.LookupKey"/>.</param>
        public static ValidationReport Validate(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            if (deck == null) throw new ArgumentNullException(nameof(deck));
            if (cards == null) throw new ArgumentNullException(nameof(cards));

            var issues = new List<ValidationIssue>();
            var resolved = new List<ResolvedEntry>();
            foreach (var entry in deck.AllEntries)
            {
                if (cards.TryGetValue(entry.LookupKey, out var card) && card != null)
                {
                    resolved.Add(new ResolvedEntry(entry, card));
                }
                else
                {
                    issues.Add(Error(ValidationRule.UnresolvedCard,
                        $"{entry.Name} could not be found, so its rules were not checked.", entry.Name));
                }
            }

            var commanders = resolved.Where(r => deck.Commanders.Contains(r.Entry)).Select(r => r.Card).ToList();

            CheckDeckSize(deck, commanders, issues);
            CheckCommanders(deck, commanders, issues);
            CheckSingleton(resolved, issues);
            CheckColorIdentity(deck, commanders, resolved, issues);
            CheckLegality(resolved, issues);
            CheckOutsideTheGame(resolved, issues);
            if (deck.Companion != null && cards.TryGetValue(deck.Companion.LookupKey, out var companion) && companion != null)
            {
                var others = resolved.Where(r => r.Entry != deck.Companion && !deck.Commanders.Contains(r.Entry)).SelectMany(r => Enumerable.Repeat(r.Card, Math.Max(0, r.Entry.Quantity))).ToList();
                // The deck can be played without it.
                if (Cards.Companions.FindProblem(companion, commanders, others) is string problem) issues.Add(Warning(ValidationRule.Companion, problem, companion.Name));
            }

            return new ValidationReport(issues.OrderByDescending(i => i.Severity));
        }

        /// <summary>
        /// How many copies of a card a deck may contain, or null when there is no limit.
        /// </summary>
        public static int? GetCopyLimit(CardDefinition card)
        {
            if (IsBasicLand(card)) return null;
            if (AnyNumberOfCopies.IsMatch(card.OracleText)) return null;

            var limited = LimitedCopies.Match(card.OracleText);
            if (limited.Success)
            {
                var text = limited.Groups["count"].Value;
                if (int.TryParse(text, out var number)) return number;
                var index = Array.IndexOf(NumberWords, text.ToLowerInvariant());
                if (index > 0) return index;
            }
            return 1;
        }

        private static void CheckDeckSize(DeckList deck, List<CardDefinition> commanders, List<ValidationIssue> issues)
        {
            var total = deck.TotalCards;
            if (total == RequiredDeckSize) return;
            if (total > RequiredDeckSize && commanders.Any(c => NoMaximumDeckSize.IsMatch(c.OracleText))) return;

            var difference = Math.Abs(total - RequiredDeckSize);
            var direction = total < RequiredDeckSize ? "short" : "over";
            issues.Add(Error(ValidationRule.DeckSize,
                $"Deck has {total} cards but needs exactly {RequiredDeckSize} including commanders ({difference} {direction})."));
        }

        private static void CheckCommanders(DeckList deck, List<CardDefinition> commanders, List<ValidationIssue> issues)
        {
            var count = deck.Commanders.Sum(c => c.Quantity);
            if (count == 0)
            {
                issues.Add(Error(ValidationRule.CommanderCount, "Deck has no commander."));
                return;
            }
            if (count > 2)
            {
                issues.Add(Error(ValidationRule.CommanderCount, $"Deck has {count} commanders; the most allowed is 2."));
                return;
            }

            foreach (var card in commanders.Where(c => !CanBeCommander(c)))
            {
                issues.Add(Warning(ValidationRule.CommanderEligibility,
                    $"{card.Name} does not look like a legal commander ({card.FrontTypeLine}).", card.Name));
            }

            if (commanders.Count == 2 && !CanPair(commanders[0], commanders[1]) && !CanPair(commanders[1], commanders[0]))
            {
                issues.Add(Warning(ValidationRule.CommanderPairing,
                    $"{commanders[0].Name} and {commanders[1].Name} have no partner-style ability that lets them be commanders together."));
            }
        }

        private static void CheckSingleton(List<ResolvedEntry> resolved, List<ValidationIssue> issues)
        {
            // Grouped by oracle ID so that different printings count as the same card.
            foreach (var group in resolved.GroupBy(r => OracleKey(r.Card)))
            {
                var card = group.First().Card;
                var copies = group.Sum(r => r.Entry.Quantity);
                var limit = GetCopyLimit(card);
                if (limit == null || copies <= limit) continue;

                issues.Add(Error(ValidationRule.Singleton,
                    $"{card.Name} appears {copies} times; the limit is {limit}.", card.Name));
            }
        }

        private static void CheckColorIdentity(DeckList deck, List<CardDefinition> commanders,
            List<ResolvedEntry> resolved, List<ValidationIssue> issues)
        {
            if (deck.Commanders.Count == 0) return; // Already reported, and there is nothing to compare with.
            if (commanders.Count < deck.Commanders.Count)
            {
                issues.Add(Warning(ValidationRule.ColorIdentity,
                    "Color identity was not checked because a commander could not be found."));
                return;
            }

            var allowed = new HashSet<string>(commanders.SelectMany(c => c.ColorIdentity));
            var violations = resolved
                .GroupBy(r => OracleKey(r.Card))
                .Select(g => g.First().Card)
                .Where(c => c.ColorIdentity.Any(color => !allowed.Contains(color)))
                .ToList();
            if (violations.Count == 0) return;

            var extraColors = violations.SelectMany(c => c.ColorIdentity).Where(c => !allowed.Contains(c)).Distinct().ToList();
            var choosers = commanders.Where(c => ChoosesColor.IsMatch(c.OracleText)).ToList();
            if (extraColors.Count <= choosers.Count)
            {
                issues.Add(Warning(ValidationRule.ColorIdentity,
                    $"Color identity is only met if {JoinNames(choosers)} is chosen to be {FormatColors(extraColors)}."));
                return;
            }

            var rulebreaker = commanders.FirstOrDefault(Cards.Rulebreakers.ChangesColors);
            var forbidden = rulebreaker == null ? violations : Cards.Rulebreakers.FindForbidden(rulebreaker, violations, allowed);
            foreach (var card in forbidden ?? violations)
            {
                var message = $"{card.Name} has color identity {FormatColors(card.ColorIdentity)}, " +
                              $"outside the commander's {FormatColors(allowed)}.";
                // A wording that nobody knows yet is left to the players.
                issues.Add(forbidden == null
                    ? Warning(ValidationRule.ColorIdentity,
                        $"{message} Check that {rulebreaker.Name}'s Rulebreaker ability allows it.", card.Name)
                    : Error(ValidationRule.ColorIdentity,
                        rulebreaker == null ? message : $"{message} {rulebreaker.Name}'s Rulebreaker ability doesn't allow it either.", card.Name));
            }
        }

        private static void CheckLegality(List<ResolvedEntry> resolved, List<ValidationIssue> issues)
        {
            foreach (var card in resolved.GroupBy(r => OracleKey(r.Card)).Select(g => g.First().Card))
            {
                if (card.IsCommanderLegal) continue;

                switch (card.CommanderLegality)
                {
                    case null:
                        issues.Add(Warning(ValidationRule.FormatLegality,
                            $"{card.Name} has no Commander legality listed.", card.Name));
                        break;
                    case "banned":
                        issues.Add(Error(ValidationRule.FormatLegality,
                            $"{card.Name} is banned in Commander.", card.Name));
                        break;
                    default:
                        issues.Add(Error(ValidationRule.FormatLegality,
                            $"{card.Name} is not legal in Commander.", card.Name));
                        break;
                }
            }
        }

        /// <summary>These cards are allowed, but a Commander game has no cards outside the game for them (903.11).</summary>
        private static void CheckOutsideTheGame(List<ResolvedEntry> resolved, List<ValidationIssue> issues)
        {
            foreach (var card in resolved.GroupBy(r => OracleKey(r.Card)).Select(g => g.First().Card))
            {
                // Companions and "learn" only mention it in their reminder text.
                if (Regex.Replace(card.OracleText, @"\([^)]*\)", "").IndexOf("outside the game", StringComparison.OrdinalIgnoreCase) < 0) continue;
                issues.Add(Warning(ValidationRule.OutsideTheGame, $"{card.Name} looks for cards outside the game. A Commander game has none, so that part does nothing.", card.Name));
            }
        }

        private static bool IsBasicLand(CardDefinition card) =>
            HasType(card, "Basic") && HasType(card, "Land");

        private static bool CanBeCommander(CardDefinition card)
        {
            if (card.OracleText.IndexOf("can be your commander", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!HasType(card, "Legendary")) return false;
            if (HasType(card, "Creature") || HasType(card, "Background")) return true;
            if ((HasType(card, "Vehicle") || HasType(card, "Spacecraft")) && card.Power != null) return true;

            // Grist, the Hunger Tide is a creature everywhere except on the battlefield.
            return Regex.IsMatch(card.OracleText, @"isn't on the battlefield, it's an? [^.\n]*creature", Options);
        }

        private static bool CanPair(CardDefinition first, CardDefinition second)
        {
            if (HasLine(first, "Choose a Background") && HasType(second, "Background")) return true;
            if (HasLine(first, "Doctor's companion") && second.FrontTypeLine.Contains("Time Lord Doctor")) return true;

            var a = PartnerLine.Match(first.OracleText);
            var b = PartnerLine.Match(second.OracleText);
            if (!a.Success || !b.Success) return false;
            if (a.Groups["name"].Success || b.Groups["name"].Success)
            {
                // "Partner with" only works when each card names the other.
                return second.HasName(a.Groups["name"].Value) && first.HasName(b.Groups["name"].Value);
            }

            // Plain partner pairs with plain partner, and "Partner—X" pairs with the same X.
            return string.Equals(a.Groups["group"].Value.Trim(), b.Groups["group"].Value.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasLine(CardDefinition card, string ability) =>
            Regex.IsMatch(card.OracleText, "^" + Regex.Escape(ability), Options | RegexOptions.Multiline);

        private static bool HasType(CardDefinition card, string type) =>
            card.FrontTypeLine.Split(' ').Contains(type);

        private static string OracleKey(CardDefinition card) =>
            string.IsNullOrEmpty(card.OracleId) ? CardEntry.NameKey(card.Name) : card.OracleId;

        private static string FormatColors(IEnumerable<string> colors)
        {
            var text = string.Concat(colors.OrderBy(c => ColorOrder.IndexOf(c, StringComparison.Ordinal)));
            return text.Length == 0 ? "colorless" : text;
        }

        private static string JoinNames(IEnumerable<CardDefinition> cards) =>
            string.Join(" and ", cards.Select(c => c.Name));

        private static ValidationIssue Error(ValidationRule rule, string message, string cardName = null) =>
            new ValidationIssue(ValidationSeverity.Error, rule, message, cardName);

        private static ValidationIssue Warning(ValidationRule rule, string message, string cardName = null) =>
            new ValidationIssue(ValidationSeverity.Warning, rule, message, cardName);

        private readonly struct ResolvedEntry
        {
            public ResolvedEntry(CardEntry entry, CardDefinition card)
            {
                Entry = entry;
                Card = card;
            }

            public CardEntry Entry { get; }
            public CardDefinition Card { get; }
        }
    }
}

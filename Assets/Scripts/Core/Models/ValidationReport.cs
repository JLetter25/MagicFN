using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Models
{
    public enum ValidationSeverity
    {
        /// <summary>Worth a look, but does not make the deck invalid.</summary>
        Warning,
        /// <summary>Makes the deck invalid.</summary>
        Error
    }

    public enum ValidationRule
    {
        DeckSize,
        CommanderCount,
        CommanderEligibility,
        CommanderPairing,
        Singleton,
        ColorIdentity,
        FormatLegality,
        UnresolvedCard,
        Companion,
        /// <summary>Some of what the card does is never possible in a Commander game.</summary>
        OutsideTheGame
    }

    public sealed class ValidationIssue
    {
        public ValidationIssue(ValidationSeverity severity, ValidationRule rule, string message, string cardName = null)
        {
            Severity = severity;
            Rule = rule;
            Message = message;
            CardName = cardName;
        }

        public ValidationSeverity Severity { get; }
        public ValidationRule Rule { get; }
        public string Message { get; }

        /// <summary>The card at fault, or null when the issue concerns the whole deck.</summary>
        public string CardName { get; }

        public override string ToString() => $"{Severity} [{Rule}] {Message}";
    }

    public sealed class ValidationReport
    {
        private readonly List<ValidationIssue> _issues;

        public ValidationReport(IEnumerable<ValidationIssue> issues)
        {
            _issues = issues.ToList();
        }

        public IReadOnlyList<ValidationIssue> Issues => _issues;
        public IEnumerable<ValidationIssue> Errors => _issues.Where(i => i.Severity == ValidationSeverity.Error);
        public IEnumerable<ValidationIssue> Warnings => _issues.Where(i => i.Severity == ValidationSeverity.Warning);

        /// <summary>True when there are no errors. Warnings do not count against the deck.</summary>
        public bool IsValid => !Errors.Any();
    }
}

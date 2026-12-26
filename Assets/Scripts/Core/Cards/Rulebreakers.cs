using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Models;

namespace Commander.Core.Cards
{
    /// <summary>
    /// "Rulebreaker" abilities, with which a commander lets cards of other colors into its deck (903.5e). They only matter before the game. "No maximum
    /// deck size" is in <see cref="CommanderValidator"/>.
    /// </summary>
    internal static class Rulebreakers
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline;
        private const string Basics = "(?: and |, and your deck can have )any basic land cards";

        private static readonly Regex Allows = new Regex($@"^(?:Rulebreaker — )?A deck with this commander can have (?:(?<lands>any land cards)|(?<what>[^.\n]+?) cards(?: with mana value (?<least>\d+) or greater)? of any color identity{Basics})\.", Options);
        private static readonly Regex AllowsOneColor = new Regex($@"^(?:Rulebreaker — )?If [^.\n]+? is your commander, the color identity of (?<what>[^.\n]+?) cards in your deck can include one color of your choice not in your commander's color identity{Basics}\.", Options);
        private static readonly Regex IsAboutColors = new Regex(@"^Rulebreaker — [^\n]*(?:color identity|land cards)", Options);
        private static readonly Regex Changeling = new Regex("^Changeling", Options);

        /// <summary>For the text reader: whether a line, with or without the ability word, is one that <see cref="CommanderValidator"/> checks. It does nothing in a game.</summary>
        public static bool IsUnderstood(string line) => Allows.IsMatch(line) || AllowsOneColor.IsMatch(line) || Regex.IsMatch(line, @"^A deck with this commander has no maximum deck size\.$", Options);

        /// <summary>Whether this commander lets cards of other colors into the deck.</summary>
        public static bool ChangesColors(CardDefinition commander) => IsAboutColors.IsMatch(commander.OracleText);

        /// <summary>
        /// Which of these cards stay forbidden, or null when the text is not understood.
        /// </summary>
        /// <param name="commander">The card with the ability.</param>
        /// <param name="cards">Cards with a color that the commanders don't have.</param>
        /// <param name="identity">The colors of the commanders.</param>
        public static List<CardDefinition> FindForbidden(CardDefinition commander, IEnumerable<CardDefinition> cards, ICollection<string> identity)
        {
            var match = Allows.Match(commander.OracleText);
            if (match.Success)
            {
                if (match.Groups["lands"].Success) return cards.Where(c => !Is(c, "Land")).ToList();
                var least = match.Groups["least"].Success ? int.Parse(match.Groups["least"].Value) : 0;
                return cards.Where(c => !IsBasicLand(c) && !(IsOneOf(c, match.Groups["what"].Value) && c.Cmc >= least)).ToList();
            }
            match = AllowsOneColor.Match(commander.OracleText);
            if (!match.Success) return null;
            var others = cards.Where(c => !IsBasicLand(c)).ToList();
            IEnumerable<string> FindExtra(CardDefinition card) => card.ColorIdentity.Where(c => !identity.Contains(c));
            // The color is the same for all of them, so the one is chosen that allows the most.
            var possible = others.Where(c => IsOneOf(c, match.Groups["what"].Value) && FindExtra(c).Count() == 1).GroupBy(c => FindExtra(c).Single())
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
            return possible == null ? others : others.Except(possible).ToList();
        }

        /// <summary>"Angel", "artifact creature and Equipment" or "instant and sorcery". A list like that names kinds of cards, and each card has to be one of them.</summary>
        private static bool IsOneOf(CardDefinition card, string kinds) => Regex.Split(kinds, " and ").Any(kind => kind.Split(' ').All(type => Is(card, type)));

        /// <summary>Outside of a game only the front face counts (712.8a), and changeling is every creature type there, too (702.73a).</summary>
        private static bool Is(CardDefinition card, string type)
        {
            if (card.FrontTypeLine.Split(' ').Contains(type, StringComparer.OrdinalIgnoreCase)) return true;
            var text = card.CardFaces.Length > 0 ? card.CardFaces[0].OracleText : card.OracleText;
            return Subtypes.IsCreatureType(type) && Changeling.IsMatch(text ?? "");
        }

        private static bool IsBasicLand(CardDefinition card) => Is(card, "Basic") && Is(card, "Land");
    }
}

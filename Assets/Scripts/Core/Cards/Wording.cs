using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Commander.Core.Cards
{
    /// <summary>Small changes that make texts from cards fit into a question.</summary>
    public static class Wording
    {
        // "creatures and/or planeswalkers", but not "Plains" or "colorless".
        private static readonly Regex Plural = new Regex(@"\b(?<one>card|creature|permanent|land|artifact|enchantment|token|planeswalker|spell|player|opponent)s\b", RegexOptions.CultureInvariant);

        /// <summary>"land cards" becomes "a land card", for choosing one at a time.</summary>
        public static string One(string things)
        {
            var one = Plural.Replace(things, "${one}");
            var first = one.Split(' ')[0].ToLowerInvariant();
            return new[] { "a", "an", "another", "any", "the", "one", "this", "that", "target", "each" }.Contains(first) ? one : AddArticle(one);
        }

        public static string AddArticle(string thing) => (thing.Length > 0 && "aeiouAEIOU".IndexOf(thing[0]) >= 0 ? "an " : "a ") + thing;

        /// <summary>For example "1 card" or "2 cards".</summary>
        public static string Count(int number, string thing) => number == 1 ? $"1 {thing}" : $"{number} {thing}s";

        private static readonly string[] Numbers = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };

        /// <summary>"two" for 2, as rules text writes it.</summary>
        public static string Number(int number) => number >= 0 && number < Numbers.Length ? Numbers[number] : number.ToString();

        public static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

        /// <summary>Long texts end after the last whole word that fits.</summary>
        public static string Shorten(string text, int most)
        {
            if (text.Length <= most) return text;
            var end = text.LastIndexOf(' ', most);
            return text.Substring(0, end > 0 ? end : most).TrimEnd(',', '.', ';') + "\u2026";
        }

        /// <summary>"Pay {2}" and "Pay 2 life", but "Sacrifice 1 creature".</summary>
        public static string DescribePayment(string cost) => cost[0] == '{' || char.IsDigit(cost[0]) ? "Pay " + cost : Capitalize(cost);
    }
}

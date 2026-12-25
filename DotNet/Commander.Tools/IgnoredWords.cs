using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Tools
{
    /// <summary>
    /// Finds words that the text reader skips. Each card that counts as Full is read again with a few words left out. When the
    /// card still does exactly the same, those words made no difference, and either they mean nothing or the card is wrong.
    /// </summary>
    internal static class IgnoredWords
    {
        private const int LongestPhrase = 3;

        public static int Print(int count, string path)
        {
            var found = new ConcurrentBag<(string Words, string Card, string Line)>();
            var cards = PopularCards.Get(count);
            Parallel.ForEach(cards.Where(c => DeckCoverageReport.Create("", new[] { c }).Cards[0].Level == CoverageLevel.Full), card =>
            {
                foreach (var (name, cost, type, text) in FacesOf(card))
                {
                    var whole = OracleParser.Parse(name, cost, type, text);
                    if (whole.UnimplementedLines.Count > 0) continue;
                    var structure = Structure.Of(whole);
                    foreach (var (words, line) in Find(text, changed =>
                    {
                        var other = OracleParser.Parse(name, cost, type, changed);
                        return other.UnimplementedLines.Count == 0 && Structure.Of(other) == structure;
                    })) found.Add((words, card.Name, line));
                }
            });
            var lines = found.GroupBy(f => f.Words.ToLowerInvariant()).OrderByDescending(g => g.Count())
                .SelectMany(g => g.OrderBy(f => f.Card).Select((f, i) => $"{(i == 0 ? g.Count().ToString() : "")}\t{f.Words}\t{f.Card}\t{f.Line}"));
            if (path == null) foreach (var line in lines) Console.WriteLine(line);
            else File.WriteAllLines(path, lines);
            return 0;
        }

        /// <summary>What the engine has understood of some cards, next to their text.</summary>
        public static int Explain(int count, int first, IReadOnlyCollection<string> names)
        {
            var cards = PopularCards.Get(count).Skip(first).Where(c => names.Count == 0 || names.Any(c.HasName));
            foreach (var card in cards)
            {
                for (var face = 0; face < Math.Max(1, card.CardFaces.Length); face++)
                {
                    var looks = CardCharacteristics.Of(card, face);
                    var text = card.CardFaces.Length > face ? card.CardFaces[face].OracleText : card.OracleText;
                    Console.WriteLine($"## {looks.Name} ({looks.TypeLine})\n{text}\n=> {Structure.Of(looks.Behavior, true)}");
                    foreach (var line in looks.Behavior.UnimplementedLines) Console.WriteLine("NOT UNDERSTOOD: " + line);
                }
            }
            return 0;
        }

        private static IEnumerable<(string Name, string Cost, string Type, string Text)> FacesOf(CardDefinition card) => card.CardFaces.Length == 0
            ? new[] { (card.Name, card.ManaCost, card.TypeLine, card.OracleText) }
            : card.CardFaces.Select(f => (f.Name, f.ManaCost, f.TypeLine, f.OracleText));

        private static IEnumerable<(string Words, string Line)> Find(string text, Func<string, bool> isTheSame)
        {
            var lines = Regex.Replace(text, @" ?\([^)]*\)", "").Split('\n');
            for (var l = 0; l < lines.Length; l++)
            {
                var words = Regex.Matches(lines[l], @"[\w'’+/{}\-]+");
                var isIgnored = new bool[words.Count];
                for (var length = 1; length <= LongestPhrase; length++)
                {
                    for (var start = 0; start + length <= words.Count; start++)
                    {
                        if (Enumerable.Range(start, length).Any(i => isIgnored[i])) continue;
                        var from = words[start].Index;
                        var to = words[start + length - 1].Index + words[start + length - 1].Length;
                        // The space in front goes too, or the one behind at the start of a line.
                        if (from > 0 && lines[l][from - 1] == ' ') from--;
                        else if (to < lines[l].Length && lines[l][to] == ' ') to++;
                        var changed = lines.ToArray();
                        changed[l] = lines[l].Remove(from, to - from);
                        if (changed[l].Length > 0) changed[l] = char.ToUpperInvariant(changed[l][0]) + changed[l].Substring(1);
                        if (!isTheSame(string.Join("\n", changed))) continue;
                        for (var i = start; i < start + length; i++) isIgnored[i] = true;
                        yield return (string.Join(" ", words.Skip(start).Take(length).Select(w => w.Value)), lines[l]);
                    }
                }
            }
        }
    }
}

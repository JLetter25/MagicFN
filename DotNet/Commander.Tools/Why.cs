using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Commander.Core.Cards;

namespace Commander.Tools
{
    /// <summary>
    /// For every line that does nothing: which part of it the parser does not understand. Sorted by that part, so that
    /// wordings that are missing on many cards stand together. It only looks at the parser from outside.
    /// </summary>
    internal static class Why
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Scope = typeof(OracleParser).GetNestedType("Scope", Private);

        public static int Write(int count, string path)
        {
            var cards = PopularCards.Get(count);
            var perCard = new List<string>[cards.Count];
            System.Threading.Tasks.Parallel.For(0, cards.Count, i =>
            {
                var results = perCard[i] = new List<string>();
                var report = DeckCoverageReport.Create("", new[] { cards[i] }).Cards[0];
                foreach (var face in cards[i].CardFaces.Length > 0 ? cards[i].CardFaces : new Core.Models.CardFace[] { null })
                {
                    var (name, cost, type) = face == null ? (cards[i].Name, cards[i].ManaCost, cards[i].TypeLine) : (face.Name, face.ManaCost, face.TypeLine);
                    var text = face == null ? cards[i].OracleText : face.OracleText;
                    foreach (var line in OracleParser.SplitLines(text).Where(l => report.UnimplementedLines.Any(u => u.EndsWith(l, StringComparison.Ordinal))))
                    {
                        results.Add($"{Explain(name, cost ?? "", type ?? "", line).Replace("\n", " / ")}\t{i + 1}\t{report.UnimplementedLines.Count}\t{name}");
                    }
                }
            });
            var results = perCard.SelectMany(r => r).ToList();
            results.Sort(StringComparer.OrdinalIgnoreCase);
            if (path == null) results.ForEach(Console.WriteLine);
            else File.WriteAllLines(path, results);
            return 0;
        }

        private static object Call(object parser, string method, params object[] arguments)
        {
            try
            {
                return typeof(OracleParser).GetMethod(method, Private).Invoke(parser, arguments);
            }
            catch (TargetInvocationException)
            {
                return null;
            }
        }

        private static string Explain(string name, string cost, string type, string line)
        {
            var parser = Activator.CreateInstance(typeof(OracleParser), Private, null, new object[] { name, cost, type }, null);
            void Reset() => typeof(OracleParser).GetField("_scope", Private).SetValue(parser, Activator.CreateInstance(Scope, true));
            var text = (string)Call(parser, "Normalize", line);
            text = Regex.Replace(text, @"^[IV, ]+ — |^(?:[+-]?\d+|-X): ", "");
            Reset();

            var isSpell = type.Contains("Instant") || type.Contains("Sorcery");
            var trigger = Regex.Match(text, "^(?:When|Whenever|At) (?<when>.+)$", RegexOptions.Singleline);
            if (trigger.Success && !isSpell)
            {
                text = Regex.Replace(trigger.Groups["when"].Value, @" This ability triggers only once each turn\.$", "");
                var found = false;
                for (var comma = text.IndexOf(", ", StringComparison.Ordinal); comma > 0; comma = text.IndexOf(", ", comma + 2, StringComparison.Ordinal))
                {
                    Reset();
                    if (Call(parser, "ParseEvent", text.Substring(0, comma)) == null) continue;
                    text = text.Substring(comma + 2);
                    found = true;
                    break;
                }
                if (!found) return "EVENT\t" + text;
                var condition = Regex.Match(text, "^if (?<condition>[^,]+), (?<rest>.+)$", RegexOptions.Singleline);
                if (condition.Success)
                {
                    if (Call(parser, "ParseCondition", condition.Groups["condition"].Value) == null) return "CONDITION\t" + condition.Groups["condition"].Value;
                    text = condition.Groups["rest"].Value;
                }
                return Effect(parser, text);
            }
            var activated = Regex.Match(text, @"^(?<cost>[^:""\n]+): (?<text>.+)$", RegexOptions.Singleline);
            if (activated.Success && !isSpell)
            {
                if (Call(parser, "ParseCost", activated.Groups["cost"].Value) == null) return "COST\t" + activated.Groups["cost"].Value + "\t" + activated.Groups["text"].Value;
                text = Regex.Replace(activated.Groups["text"].Value, @" Activate only (?:as a sorcery|once each turn|during your turn)\.", "");
                return Effect(parser, text);
            }
            return isSpell ? Effect(parser, text) : "STATIC\t" + text;
        }

        private static string Effect(object parser, string text)
        {
            if (text.Contains("\n")) 
            {
                foreach (var mode in text.Split('\n').Skip(1).Select(m => Regex.Replace(m.TrimStart('•', ' '), @"^[A-Z][^.]{1,40}? — ", "")))
                {
                    if (Call(parser, "ParseEffect", mode) == null) return Effect(parser, mode);
                }
                return "MODES\t" + text.Replace("\n", " / ");
            }
            var sentences = ((IEnumerable<string>)Call(parser, "SplitSentences", text)).ToList();
            var scope = typeof(OracleParser).GetField("_scope", Private);
            var start = scope.GetValue(parser);
            var copy = Scope.GetMethod("Copy", Private);
            for (var known = sentences.Count; known >= 0; known--)
            {
                scope.SetValue(parser, copy.Invoke(start, null));
                if (known > 0 && Call(parser, "ParseEffect", string.Join(" ", sentences.Take(known))) == null) continue;
                if (known == sentences.Count) return "WHOLE\t" + text;
                return "SENTENCE\t" + sentences[known] + (known > 0 ? " <<< " + sentences[known - 1] : "") + (known + 1 < sentences.Count ? " >>> " + string.Join(" ", sentences.Skip(known + 1)) : "");
            }
            return "SENTENCE\t" + text;
        }
    }
}

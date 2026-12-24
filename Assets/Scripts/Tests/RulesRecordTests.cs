using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Keeps RULES.md honest: the tests it names exist, and it names every test that was written for a rule.</summary>
    public sealed class RulesRecordTests
    {
        private static readonly string[] Statuses = { "Tested", "Partly", "Missing", "Left out" };

        [Test]
        public void EveryNamedTestExists()
        {
            var unknown = FindNamedTests().Where(name => !IsTest(name)).ToList();
            Assert.That(unknown, Is.Empty, "RULES.md names tests that do not exist: " + string.Join(", ", unknown));
        }

        [Test]
        public void EveryTestForARuleIsNamed()
        {
            var named = FindNamedTests();
            var missing = typeof(RulesRecordTests).Assembly.GetTypes()
                .Where(t => Regex.IsMatch(t.Name, "^Rules[A-Za-z]+Tests$") && t != typeof(RulesRecordTests))
                .SelectMany(t => t.GetMethods().Where(m => IsTest($"{t.Name}.{m.Name}")).Select(m => $"{t.Name}.{m.Name}"))
                .Except(named).ToList();
            Assert.That(missing, Is.Empty, "RULES.md does not say which rule these tests are for: " + string.Join(", ", missing));
        }

        [Test]
        public void EveryRuleHasAStatusThatFitsItsTests()
        {
            var rows = Read().Split('\n').Where(l => Regex.IsMatch(l, @"^\| [0-9]")).Select(l => l.Split('|').Select(c => c.Trim()).ToArray()).ToList();
            Assert.That(rows, Is.Not.Empty);
            foreach (var row in rows)
            {
                var rule = row[1] + " " + row[2];
                Assert.That(row, Has.Length.EqualTo(6), rule);
                Assert.That(Statuses.Any(s => row[3].StartsWith(s, StringComparison.Ordinal)), Is.True, $"{rule}: unknown status \"{row[3]}\"");
                if (row[3].StartsWith("Tested", StringComparison.Ordinal)) Assert.That(row[4], Is.Not.Empty, rule + " names no test.");
                else if (!row[3].StartsWith("Partly", StringComparison.Ordinal)) Assert.That(row[4], Is.Empty, rule + " has a test after all.");
            }
        }

        private static string[] FindNamedTests() =>
            Regex.Matches(Read(), "`([A-Za-z]+Tests\\.[A-Za-z0-9]+)`").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();

        private static bool IsTest(string name)
        {
            var parts = name.Split('.');
            return typeof(RulesRecordTests).Assembly.GetTypes().Where(t => t.Name == parts[0]).SelectMany(t => t.GetMethods())
                .Any(m => m.Name == parts[1] && m.GetCustomAttributes(false).Any(a => a is TestAttribute || a is TestCaseAttribute || a is TestCaseSourceAttribute));
        }

        /// <summary>Unity runs in the project folder, and "dotnet test" somewhere below it.</summary>
        private static string Read()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
            {
                for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
                {
                    var path = Path.Combine(folder.FullName, "RULES.md");
                    if (File.Exists(path)) return File.ReadAllText(path).Replace("\r", "");
                }
            }
            throw new FileNotFoundException("RULES.md is missing from the project folder.");
        }
    }
}

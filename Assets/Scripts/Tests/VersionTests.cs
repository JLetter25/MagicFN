using System.IO;
using System.Text.RegularExpressions;
using Commander.Services;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Keeps the version numbers in the documents the same as the ones in the project.</summary>
    public sealed class VersionTests
    {
        [Test]
        public void TheNewestVersionInTheChangelogIsTheVersionOfTheGame()
        {
            var version = Find("CHANGELOG.md", @"^## (\d+\.\d+\.\d+) - \d{4}-\d{2}-\d{2}\r?$");
            Assert.That(Find("ProjectSettings/ProjectSettings.asset", @"^  bundleVersion: (\S+)"), Is.EqualTo(version));
            Assert.That(ServiceHttp.UserAgent, Is.EqualTo("CommanderClient/" + version));
        }

        [TestCase("README.md")]
        [TestCase("CLAUDE.md")]
        public void TheDocumentsNameTheUnityVersionOfTheProject(string document)
        {
            var version = Find("ProjectSettings/ProjectVersion.txt", @"^m_EditorVersion: (\S+)");
            var named = Regex.Matches(File.ReadAllText(Path.Combine(FindProjectFolder(), document)), @"\b6\d{3}\.\d+\.\d+[abfp]\d+\b");
            Assert.That(named, Is.Not.Empty);
            foreach (Match match in named) Assert.That(match.Value, Is.EqualTo(version));
        }

        /// <summary>What the first match of the pattern has in its brackets.</summary>
        private static string Find(string file, string pattern)
        {
            var match = Regex.Match(File.ReadAllText(Path.Combine(FindProjectFolder(), file)), pattern, RegexOptions.Multiline);
            Assert.That(match.Success, Is.True, $"{file} has no line like {pattern}");
            return match.Groups[1].Value;
        }

        /// <summary>Unity runs tests in the project folder, and dotnet test in a folder below it.</summary>
        internal static string FindProjectFolder()
        {
            var folder = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "ProjectSettings", "ProjectVersion.txt"))) folder = folder.Parent;
            Assert.That(folder, Is.Not.Null, "The project folder was not found.");
            return folder.FullName;
        }
    }
}

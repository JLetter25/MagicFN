using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Unity needs a .meta file for everything in Assets. Files that are made without Unity are easily missing one.</summary>
    public sealed class ProjectFilesTests
    {
        private static string[] FindFiles() => Directory.GetFiles(Path.Combine(VersionTests.FindProjectFolder(), "Assets"), "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileName(f).StartsWith(".")).ToArray();

        [Test]
        public void EveryFileHasItsMetaFile()
        {
            var files = FindFiles();
            Assert.That(files.Where(f => Path.GetExtension(f) != ".meta" && !File.Exists(f + ".meta")), Is.Empty);
        }

        [Test]
        public void NoTwoFilesHaveTheSameNumber()
        {
            var numbers = FindFiles().Where(f => Path.GetExtension(f) == ".meta").Select(f => (File: f, Guid: Regex.Match(File.ReadAllText(f), "^guid: (\\w+)", RegexOptions.Multiline).Groups[1].Value));
            Assert.That(numbers.GroupBy(n => n.Guid).Where(g => g.Key.Length == 0 || g.Count() > 1).SelectMany(g => g.Select(n => n.File)), Is.Empty);
        }
    }
}

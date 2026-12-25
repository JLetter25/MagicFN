using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Commander.Services;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>How the app finds, checks and installs a new version, in a folder of its own and without a connection.</summary>
    public sealed class UpdateTests
    {
        private const string Files = "https://github.com/JLetter25/MagicFN/releases/download/";

        /// <summary>No system gives a process this number.</summary>
        private const int NoProcess = 99999999;

        private static readonly Version Current = new Version("0.7.0");

        private string _folder;

        [SetUp]
        public void MakeFolder()
        {
            // The letters mean something to shells, and folders of people have such names.
            _folder = Path.Combine(Path.GetTempPath(), "MagicFN test $HOME & 'é' " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void RemoveFolder() => Directory.Delete(_folder, recursive: true);

        // ---------------------------------------------------------------- Finding

        [TestCase("v0.7.1", true)]
        [TestCase("v0.10.0", true)]
        [TestCase("v0.7.0", false)]
        [TestCase("v0.6.9", false)]
        [TestCase("0.8.0", false)]
        [TestCase("v0.8.0-test", false)]
        public void OnlyANewerVersionIsAnUpdate(string tag, bool isUpdate)
        {
            var update = Find(Describe(tag, new byte[] { 1 }));
            Assert.That(update != null, Is.EqualTo(isUpdate));
            if (isUpdate) Assert.That("v" + update.Version, Is.EqualTo(tag));
        }

        [Test]
        public void AVersionWithoutAnAppForThisSystemIsNoUpdate() => Assert.That(Find(Describe("v0.8.0", new byte[] { 1 }, system: "Mac")), Is.Null);

        [Test]
        public void AVersionWithoutAChecksumIsNoUpdate() => Assert.That(Find(Describe("v0.8.0", new byte[] { 1 }).Replace("sha256:", "")), Is.Null);

        [Test]
        public void AFileFromAnotherPlaceIsNoUpdate() => Assert.That(Find(Describe("v0.8.0", new byte[] { 1 }).Replace(Files, "https://example.com/")), Is.Null);

        [Test]
        public void BeforeTheFirstReleaseThereIsNoUpdate() => Assert.That(Find(null), Is.Null);

        [Test]
        public void AnAnswerThatIsNoReleaseIsAnError() => Assert.That(() => Find("<html>Sign in to this network</html>"), Throws.TypeOf<ServiceException>());

        // ---------------------------------------------------------------- Getting ready

        [Test]
        public void ANewVersionIsDownloadedAndUnpackedNextToTheApp()
        {
            MakeWindowsApp();
            var updater = CreateUpdater(MakeZip(("MagicFN/MagicFN.exe", "new"), ("MagicFN/MagicFN_Data/level0", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), string.Join("\n", _log));
            Assert.That(updater.Version, Is.EqualTo(new Version("0.8.0")));
            Assert.That(updater.Progress, Is.EqualTo(1));
            Assert.That(Read("Update/new/MagicFN/MagicFN_Data/level0"), Is.EqualTo("new"));
            Assert.That(Read("MagicFN.exe"), Is.EqualTo("old"), "The running app must not be touched.");
        }

        [Test]
        public void AChangedDownloadIsNotUsed()
        {
            MakeWindowsApp();
            var zip = MakeZip(("MagicFN/MagicFN.exe", "new"));
            var changed = (byte[])zip.Clone();
            changed[changed.Length / 2] ^= 1;
            var updater = CreateUpdater(zip, changed);
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(_log, Has.Some.Contains("as it was published"));
        }

        [Test]
        public void ADownloadThatStandsStillIsGivenUp()
        {
            MakeWindowsApp();
            var zip = MakeZip(("MagicFN/MagicFN.exe", "new"));
            var updater = CreateUpdater(zip, new StuckStream());
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(_log, Has.Some.Contains("could not be downloaded"));
        }

        [Test]
        public void FilesOutsideOfTheFolderAreNotUnpacked()
        {
            MakeWindowsApp();
            var updater = CreateUpdater(MakeZip(("MagicFN/MagicFN.exe", "new"), ("../../../stray.txt", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(_folder), "stray.txt")), Is.False);
        }

        [Test]
        public void AVersionThatCouldNotBeInstalledIsLeftToThePerson()
        {
            MakeWindowsApp();
            Write("Update/failed.txt", "0.8.0\r\n");
            var updater = CreateUpdater(MakeZip(("MagicFN/MagicFN.exe", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.ByHand));
        }

        [Test]
        public void WhatIsLeftOfTheLastUpdateIsRemoved()
        {
            MakeWindowsApp();
            Write("Update/old/MagicFN.exe", "older");
            Write("Update/install.cmd", "");
            var place = AppPlace.Find(Path.Combine(_folder, "MagicFN_Data"), isMac: false);
            Look(new Updater(CreatePage(null, null), place, Current, _log.Add));
            Assert.That(Directory.Exists(Path.Combine(_folder, "Update")), Is.False);
        }

        [Test]
        public void AnAppThatTheMacRunsFromAHiddenPlaceIsLeftToThePerson()
        {
            Assert.That(AppPlace.Find("/private/var/folders/x/AppTranslocation/1/d/MagicFN.app/Contents", isMac: true).CanBeReplaced, Is.False);
            Assert.That(AppPlace.Find("/Applications/MagicFN.app/Contents", isMac: true).CanBeReplaced, Is.True);
        }

        [Test]
        public void TheEditorHasNoAppToUpdate()
        {
            Assert.That(AppPlace.Find("/Users/me/MagicFN/Assets", isMac: true), Is.Null);
            Assert.That(AppPlace.Find("/Users/me/MagicFN/Assets", isMac: false), Is.Null);
        }

        // ---------------------------------------------------------------- Installing on a Mac

        [Test]
        public void TheMacAppIsExchangedOnceItIsClosed()
        {
            var place = MakeMacApp();
            using (var app = Process.Start(new ProcessStartInfo("/bin/sleep", "1") { UseShellExecute = false }))
            using (var installing = place.StartInstalling(new Version("0.8.0"), restarts: false, app.Id))
            {
                Assert.That(Read("MagicFN.app/Contents/version"), Is.EqualTo("old"));
                app.WaitForExit();
                Assert.That(installing.WaitForExit(20000), Is.True);
            }
            Assert.That(Read("MagicFN.app/Contents/version"), Is.EqualTo("new"));
            Assert.That(Directory.Exists(Path.Combine(_folder, ".MagicFN update", "old")), Is.False);
            Assert.That(place.FindFailed(), Is.Null);
        }

        [Test]
        public void TheOldMacAppStaysWhenTheNewOneIsMissing()
        {
            var place = MakeMacApp();
            Directory.Delete(Path.Combine(_folder, ".MagicFN update", "new"), recursive: true);
            using (var installing = place.StartInstalling(new Version("0.8.0"), restarts: false, NoProcess)) Assert.That(installing.WaitForExit(20000), Is.True);
            Assert.That(Read("MagicFN.app/Contents/version"), Is.EqualTo("old"));
            Assert.That(place.FindFailed(), Is.EqualTo("0.8.0"));
        }

        // ---------------------------------------------------------------- Helpers

        private readonly List<string> _log = new List<string>();

        private static void Look(Updater updater) => Task.Run(() => updater.LookAsync(CancellationToken.None)).GetAwaiter().GetResult();

        private static GameUpdate Find(string release) => Task.Run(() => CreatePage(release, null).FindAsync(Current, "Windows", CancellationToken.None)).GetAwaiter().GetResult();

        private Updater CreateUpdater(byte[] published, byte[] received = null) => CreateUpdater(published, new MemoryStream(received ?? published));

        private Updater CreateUpdater(byte[] published, Stream received) =>
            new Updater(CreatePage(Describe("v0.8.0", published), received), AppPlace.Find(Path.Combine(_folder, "MagicFN_Data"), isMac: false), Current, _log.Add);

        private static ReleasePage CreatePage(string release, Stream file) => new ReleasePage(new HttpClient(new TestPage(release, file)), TimeSpan.FromSeconds(1));

        /// <summary>The parts of GitHub's answer that the app reads.</summary>
        private static string Describe(string tag, byte[] file, string system = "Windows")
        {
            string checksum;
            using (var hash = SHA256.Create()) checksum = BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            var name = $"MagicFN-{tag.TrimStart('v')}-{system}.zip";
            return $"{{\"tag_name\":\"{tag}\",\"assets\":[{{\"name\":\"{name}\",\"size\":{file.Length},\"digest\":\"sha256:{checksum}\",\"browser_download_url\":\"{Files}{tag}/{name}\"}}]}}";
        }

        private static byte[] MakeZip(params (string Name, string Text)[] files)
        {
            using (var memory = new MemoryStream())
            {
                using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var file in files)
                    {
                        using (var writer = new StreamWriter(zip.CreateEntry(file.Name).Open())) writer.Write(file.Text);
                    }
                }
                return memory.ToArray();
            }
        }

        private void MakeWindowsApp()
        {
            Write("MagicFN.exe", "old");
            Write("MagicFN_Data/level0", "old");
        }

        /// <summary>With a new version that is unpacked already.</summary>
        private AppPlace MakeMacApp()
        {
            if (!File.Exists("/bin/sh")) Assert.Ignore("This needs the shell of a Mac or of Linux.");
            Write("MagicFN.app/Contents/version", "old");
            Write(".MagicFN update/new/MagicFN/MagicFN.app/Contents/version", "new");
            return AppPlace.Find(Path.Combine(_folder, "MagicFN.app", "Contents"), isMac: true);
        }

        private string Read(string file) => File.ReadAllText(Path.Combine(_folder, file));

        private void Write(string file, string text)
        {
            var path = Path.Combine(_folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        /// <summary>Stands for GitHub. Without a release it answers that there is none.</summary>
        private sealed class TestPage : HttpMessageHandler
        {
            private readonly string _release;
            private readonly Stream _file;

            public TestPage(string release, Stream file)
            {
                _release = release;
                _file = file;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var isFile = request.RequestUri.Host == "github.com";
                if (!isFile && _release == null) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = isFile ? (HttpContent)new StreamContent(_file) : new StringContent(_release) });
            }
        }

        /// <summary>A connection on which nothing arrives any more.</summary>
        private sealed class StuckStream : MemoryStream
        {
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => new TaskCompletionSource<int>().Task;
        }
    }
}

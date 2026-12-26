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
        private const string Files = "https://github.com/JLetter25/ManaFN/releases/download/";

        /// <summary>No system gives a process this number.</summary>
        private const int NoProcess = 99999999;

        private static readonly Version Current = new Version("0.7.0");

        private string _folder;

        [SetUp]
        public void MakeFolder()
        {
            // The letters mean something to shells, and folders of people have such names.
            _folder = Path.Combine(Path.GetTempPath(), "ManaFN test $HOME & 'é' " + Guid.NewGuid().ToString("N"));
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

        // The page got its new name after the game did, and older versions have only files with the old one.
        [TestCase("ManaFN", "ManaFN")]
        [TestCase("MagicFN", "ManaFN")]
        [TestCase("ManaFN", "MagicFN")]
        public void BothNamesOfTheGameAreKnown(string page, string file)
        {
            var update = Find(Describe("v0.8.0", new byte[] { 1 }).Replace(Files, $"https://github.com/JLetter25/{page}/releases/download/").Replace("ManaFN-", file + "-"));
            Assert.That(update.Url, Is.EqualTo($"https://github.com/JLetter25/{page}/releases/download/v0.8.0/{file}-0.8.0-Windows.zip"));
        }

        [Test]
        public void TheFileWithTheNewNameIsTakenWhenThereAreBoth()
        {
            var release = Describe("v0.8.0", new byte[] { 1 });
            var file = release.Substring(release.IndexOf("[{") + 1).TrimEnd('}', ']') + "}";
            var update = Find(release.Replace("[{", "[" + file.Replace("ManaFN-", "MagicFN-") + ",{"));
            Assert.That(update.Url, Does.EndWith("/ManaFN-0.8.0-Windows.zip"));
        }

        [Test]
        public void BeforeTheFirstReleaseThereIsNoUpdate() => Assert.That(Find(null), Is.Null);

        [Test]
        public void AnAnswerThatIsNoReleaseIsAnError() => Assert.That(() => Find("<html>Sign in to this network</html>"), Throws.TypeOf<ServiceException>());

        // ---------------------------------------------------------------- Stable and beta

        // The app is 0.7.0. The stable version comes first, and then the betas.
        [TestCase("0.8.0", "0.9.0 0.9.1", null, "0.8.0", TestName = "Without a choice, a stable app gets stable versions")]
        [TestCase("0.8.0", "0.9.0 0.9.1", false, "0.8.0", TestName = "Stable gets no beta")]
        [TestCase("0.8.0", "0.9.0 0.9.1", true, "0.9.1", TestName = "Beta gets the newest beta")]
        [TestCase("0.9.2", "0.9.0 0.9.1", true, "0.9.2", TestName = "Beta gets a newer stable version, too")]
        [TestCase("0.6.0", "0.7.0 0.7.1", null, "0.7.1", TestName = "Without a choice, a beta goes on with betas")]
        [TestCase("0.6.0", "0.7.0 0.7.1", false, "0.6.0", TestName = "Leaving the betas goes back to the stable version")]
        [TestCase("0.7.0", "0.6.9", false, null, TestName = "A beta that was declared stable stays")]
        [TestCase("0.6.0", "0.6.9", false, null, TestName = "An app that is on no list is never made older")]
        [TestCase(null, "0.9.0", false, null, TestName = "Before the first stable version, Stable gets nothing")]
        [TestCase(null, "0.9.0", true, "0.9.0", TestName = "Before the first stable version, Beta gets the beta")]
        public void TheChoiceDecidesWhichVersionsCount(string stable, string betas, bool? wantsBetas, string expected)
        {
            var list = "[" + string.Join(",", Array.ConvertAll(betas.Split(' '), b => Describe("v" + b, new byte[] { 1 }, isBeta: true))) + "]";
            var page = CreatePage(stable == null ? null : Describe("v" + stable, new byte[] { 1 }), null, list);
            var news = Task.Run(() => page.FindAsync(Current, "Windows", wantsBetas, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(news.Update?.Version.ToString(), Is.EqualTo(expected));
            Assert.That(news.CurrentIsBeta, Is.EqualTo(betas.StartsWith("0.7.0")));
        }

        [Test]
        public void ABetaThatIsReadyIsDroppedWhenItIsNoLongerWanted()
        {
            MakeWindowsApp();
            var zip = MakeZip(("ManaFN/ManaFN.exe", "new"));
            var page = CreatePage(Describe("v0.7.0", zip), new MemoryStream(zip), "[" + Describe("v0.8.0", zip, isBeta: true) + "]");
            var updater = new Updater(page, AppPlace.Find(Path.Combine(_folder, "ManaFN_Data"), isMac: false), Current, _log.Add);
            Task.Run(() => updater.LookAsync(true, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), string.Join("\n", _log));
            Task.Run(() => updater.LookAsync(false, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(Directory.Exists(Path.Combine(_folder, "Update")), Is.False);
        }

        [Test]
        public void ABetaThatIsReadyIsDroppedWithoutAConnection()
        {
            MakeWindowsApp();
            var zip = MakeZip(("ManaFN/ManaFN.exe", "new"));
            var github = new TestPage(Describe("v0.7.0", zip), new MemoryStream(zip), "[" + Describe("v0.8.0", zip, isBeta: true) + "]");
            var updater = new Updater(new ReleasePage(new HttpClient(github)), AppPlace.Find(Path.Combine(_folder, "ManaFN_Data"), isMac: false), Current, _log.Add);
            Task.Run(() => updater.LookAsync(true, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), string.Join("\n", _log));
            github.IsDown = true;
            Task.Run(() => updater.LookAsync(true, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), "Nothing else was chosen.");
            Task.Run(() => updater.LookAsync(false, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
        }

        [Test]
        public void OnlyALookWithAnAnswerSaysThatThisIsTheNewestVersion()
        {
            MakeWindowsApp();
            var github = new TestPage(Describe("v0.7.0", new byte[] { 1 }), null, "[]") { IsDown = true };
            var updater = new Updater(new ReleasePage(new HttpClient(github)), AppPlace.Find(Path.Combine(_folder, "ManaFN_Data"), isMac: false), Current, _log.Add);
            Task.Run(() => updater.LookAsync(false, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.HasFailed, Is.True);
            github.IsDown = false;
            Task.Run(() => updater.LookAsync(false, CancellationToken.None)).GetAwaiter().GetResult();
            Assert.That(updater.HasFailed, Is.False, string.Join("\n", _log));
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
        }

        // ---------------------------------------------------------------- Getting ready

        [Test]
        public void ANewVersionIsDownloadedAndUnpackedNextToTheApp()
        {
            MakeWindowsApp();
            var updater = CreateUpdater(MakeZip(("ManaFN/ManaFN.exe", "new"), ("ManaFN/ManaFN_Data/level0", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), string.Join("\n", _log));
            Assert.That(updater.Version, Is.EqualTo(new Version("0.8.0")));
            Assert.That(updater.Progress, Is.EqualTo(1));
            Assert.That(Read("Update/new/ManaFN/ManaFN_Data/level0"), Is.EqualTo("new"));
            Assert.That(Read("ManaFN.exe"), Is.EqualTo("old"), "The running app must not be touched.");
        }

        // Shortcuts lead to the program, so it keeps the name that it has on this computer. Its data has to be called like it.
        [TestCase("MagicFN", "ManaFN")]
        [TestCase("ManaFN", "MagicFN")]
        public void AWindowsAppKeepsItsFileName(string installed, string published)
        {
            Write(installed + ".exe", "old");
            Write(installed + "_Data/level0", "old");
            var zip = MakeZip(($"{published}/{published}.exe", "new"), ($"{published}/{published}_Data/level0", "new"));
            var updater = new Updater(CreatePage(Describe("v0.8.0", zip), new MemoryStream(zip)), AppPlace.Find(Path.Combine(_folder, installed + "_Data"), isMac: false), Current, _log.Add);
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.Ready), string.Join("\n", _log));
            Assert.That(Read($"Update/new/{published}/{installed}.exe"), Is.EqualTo("new"));
            Assert.That(Read($"Update/new/{published}/{installed}_Data/level0"), Is.EqualTo("new"));
            Assert.That(File.Exists(Path.Combine(_folder, "Update", "new", published, published + ".exe")), Is.False);
        }

        [Test]
        public void AChangedDownloadIsNotUsed()
        {
            MakeWindowsApp();
            var zip = MakeZip(("ManaFN/ManaFN.exe", "new"));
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
            var zip = MakeZip(("ManaFN/ManaFN.exe", "new"));
            var updater = CreateUpdater(zip, new StuckStream());
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(_log, Has.Some.Contains("could not be downloaded"));
        }

        [Test]
        public void FilesOutsideOfTheFolderAreNotUnpacked()
        {
            MakeWindowsApp();
            var updater = CreateUpdater(MakeZip(("ManaFN/ManaFN.exe", "new"), ("../../../stray.txt", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.None));
            Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(_folder), "stray.txt")), Is.False);
        }

        [Test]
        public void AVersionThatCouldNotBeInstalledIsLeftToThePerson()
        {
            MakeWindowsApp();
            Write("Update/failed.txt", "0.8.0\r\n");
            var updater = CreateUpdater(MakeZip(("ManaFN/ManaFN.exe", "new")));
            Look(updater);
            Assert.That(updater.State, Is.EqualTo(UpdateState.ByHand));
        }

        [Test]
        public void WhatIsLeftOfTheLastUpdateIsRemoved()
        {
            MakeWindowsApp();
            Write("Update/old/ManaFN.exe", "older");
            Write("Update/install.cmd", "");
            var place = AppPlace.Find(Path.Combine(_folder, "ManaFN_Data"), isMac: false);
            Look(new Updater(CreatePage(null, null), place, Current, _log.Add));
            Assert.That(Directory.Exists(Path.Combine(_folder, "Update")), Is.False);
        }

        [Test]
        public void AnAppThatTheMacRunsFromAHiddenPlaceIsReplacedWhereItReallyIs()
        {
            const string hidden = "/private/var/folders/x/AppTranslocation/1/d/ManaFN.app/Contents";
            var known = AppPlace.Find(hidden, isMac: true, app => app.EndsWith("/d/ManaFN.app") ? "/Users/me/Downloads/ManaFN/ManaFN.app" : null);
            Assert.That(known.CanBeReplaced, Is.True);
            Assert.That(known.ZipFile, Does.StartWith("/Users/me/Downloads/ManaFN/.ManaFN update"));
            var unknown = AppPlace.Find(hidden, isMac: true, _ => null);
            Assert.That(unknown.CanBeReplaced, Is.False);
            Assert.That(unknown.ShouldMove, Is.True);
            var usual = AppPlace.Find("/Applications/ManaFN.app/Contents", isMac: true);
            Assert.That(usual.CanBeReplaced, Is.True);
            Assert.That(usual.ShouldMove, Is.False);
        }

        [Test]
        public void TheEditorHasNoAppToUpdate()
        {
            Assert.That(AppPlace.Find("/Users/me/ManaFN/Assets", isMac: true), Is.Null);
            Assert.That(AppPlace.Find("/Users/me/ManaFN/Assets", isMac: false), Is.Null);
        }

        // ---------------------------------------------------------------- Installing on a Mac

        [Test]
        public void TheMacAppIsExchangedOnceItIsClosed()
        {
            var place = MakeMacApp();
            using (var app = Process.Start(new ProcessStartInfo("/bin/sleep", "1") { UseShellExecute = false }))
            using (var installing = place.StartInstalling(new Version("0.8.0"), restarts: false, app.Id))
            {
                Assert.That(Read("ManaFN.app/Contents/version"), Is.EqualTo("old"));
                app.WaitForExit();
                Assert.That(installing.WaitForExit(20000), Is.True);
            }
            Assert.That(Read("ManaFN.app/Contents/version"), Is.EqualTo("new"));
            Assert.That(Directory.Exists(Path.Combine(_folder, ".ManaFN update", "old")), Is.False);
            Assert.That(place.FindFailed(), Is.Null);
        }

        [Test]
        public void AMacAppWithTheOldNameIsExchangedToo()
        {
            if (!File.Exists("/bin/sh")) Assert.Ignore("This needs the shell of a Mac or of Linux.");
            Write("MagicFN.app/Contents/version", "old");
            Write(".ManaFN update/new/ManaFN/ManaFN.app/Contents/version", "new");
            var place = AppPlace.Find(Path.Combine(_folder, "MagicFN.app", "Contents"), isMac: true);
            using (var installing = place.StartInstalling(new Version("0.8.0"), restarts: false, NoProcess)) Assert.That(installing.WaitForExit(20000), Is.True);
            Assert.That(Read("MagicFN.app/Contents/version"), Is.EqualTo("new"));
        }

        [Test]
        public void TheOldMacAppStaysWhenTheNewOneIsMissing()
        {
            var place = MakeMacApp();
            Directory.Delete(Path.Combine(_folder, ".ManaFN update", "new"), recursive: true);
            using (var installing = place.StartInstalling(new Version("0.8.0"), restarts: false, NoProcess)) Assert.That(installing.WaitForExit(20000), Is.True);
            Assert.That(Read("ManaFN.app/Contents/version"), Is.EqualTo("old"));
            Assert.That(place.FindFailed(), Is.EqualTo("0.8.0"));
        }

        // ---------------------------------------------------------------- Helpers

        private readonly List<string> _log = new List<string>();

        private static void Look(Updater updater) => Task.Run(() => updater.LookAsync(null, CancellationToken.None)).GetAwaiter().GetResult();

        private static GameUpdate Find(string release) => Task.Run(() => CreatePage(release, null).FindAsync(Current, "Windows", null, CancellationToken.None)).GetAwaiter().GetResult().Update;

        private Updater CreateUpdater(byte[] published, byte[] received = null) => CreateUpdater(published, new MemoryStream(received ?? published));

        private Updater CreateUpdater(byte[] published, Stream received) =>
            new Updater(CreatePage(Describe("v0.8.0", published), received), AppPlace.Find(Path.Combine(_folder, "ManaFN_Data"), isMac: false), Current, _log.Add);

        private static ReleasePage CreatePage(string release, Stream file, string list = "[]") => new ReleasePage(new HttpClient(new TestPage(release, file, list)), TimeSpan.FromSeconds(1));

        /// <summary>The parts of GitHub's answer that the app reads.</summary>
        private static string Describe(string tag, byte[] file, string system = "Windows", bool isBeta = false)
        {
            string checksum;
            using (var hash = SHA256.Create()) checksum = BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            var name = $"ManaFN-{tag.TrimStart('v')}-{system}.zip";
            return $"{{\"tag_name\":\"{tag}\",\"draft\":false,\"prerelease\":{(isBeta ? "true" : "false")},\"assets\":[{{\"name\":\"{name}\",\"size\":{file.Length},\"digest\":\"sha256:{checksum}\",\"browser_download_url\":\"{Files}{tag}/{name}\"}}]}}";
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
            Write("ManaFN.exe", "old");
            Write("ManaFN_Data/level0", "old");
        }

        /// <summary>With a new version that is unpacked already.</summary>
        private AppPlace MakeMacApp()
        {
            if (!File.Exists("/bin/sh")) Assert.Ignore("This needs the shell of a Mac or of Linux.");
            Write("ManaFN.app/Contents/version", "old");
            Write(".ManaFN update/new/ManaFN/ManaFN.app/Contents/version", "new");
            return AppPlace.Find(Path.Combine(_folder, "ManaFN.app", "Contents"), isMac: true);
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
            private readonly string _list;

            public TestPage(string release, Stream file, string list)
            {
                _release = release;
                _file = file;
                _list = list;
            }

            public bool IsDown { get; set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (IsDown) throw new HttpRequestException("No connection.");
                var isFile = request.RequestUri.Host == "github.com";
                if (request.RequestUri.Query != "") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_list) });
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

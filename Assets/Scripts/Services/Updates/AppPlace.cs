using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace Commander.Services
{
    /// <summary>
    /// Where the app lies on this computer, and how a new version takes its place there. An app cannot replace itself while it
    /// runs, so a small script does that after it was closed.
    /// </summary>
    /// <remarks>
    /// The new version is unpacked next to the old one. So both are on the same disk, where moving is quick and works as a
    /// whole or not at all. When something fails, the script puts the old version back.
    /// </remarks>
    public sealed class AppPlace
    {
        private const string FailedName = "failed.txt";

        private readonly bool _isMac;

        /// <summary>On a Mac the app itself, and on Windows the folder that it is in.</summary>
        private readonly string _app;
        private readonly string _program;
        private readonly string _work;

        private AppPlace(bool isMac, string app, string program, string work)
        {
            _isMac = isMac;
            _app = app;
            _program = program;
            _work = work;
        }

        /// <param name="dataPath">Unity's Application.dataPath: MagicFN.app/Contents, or the folder MagicFN_Data.</param>
        /// <param name="findOriginal">For tests. Finds where an app really lies that a Mac runs from a hidden place.</param>
        /// <returns>Null when this is not an app of the expected kind, such as in the editor.</returns>
        public static AppPlace Find(string dataPath, bool isMac, Func<string, string> findOriginal = null)
        {
            var data = Path.GetFullPath(dataPath);
            var parent = Path.GetDirectoryName(data);
            if (parent == null) return null;
            if (isMac)
            {
                if (Path.GetFileName(data) != "Contents" || !parent.EndsWith(".app", StringComparison.Ordinal)) return null;
                if (MacPlace.IsHidden(parent)) parent = (findOriginal ?? MacPlace.FindOriginal)(parent) ?? parent;
                return new AppPlace(true, parent, null, Path.Combine(Path.GetDirectoryName(parent), ".MagicFN update"));
            }
            const string ending = "_Data";
            var name = Path.GetFileName(data);
            if (!name.EndsWith(ending, StringComparison.Ordinal)) return null;
            return new AppPlace(false, parent, name.Substring(0, name.Length - ending.Length) + ".exe", Path.Combine(parent, "Update"));
        }

        /// <summary>As in the names of the zip files.</summary>
        public string SystemName => _isMac ? "Mac" : "Windows";

        public string ZipFile => Path.Combine(_work, "new.zip");

        private string NewFolder => Path.Combine(_work, "new");
        private string OldFolder => Path.Combine(_work, "old");
        private string FailedFile => Path.Combine(_work, FailedName);
        private string Script => Path.Combine(_work, _isMac ? "install.sh" : "install.cmd");

        /// <summary>False when only the hidden place is known, see <see cref="MacPlace"/>.</summary>
        public bool CanBeReplaced => !_isMac || !MacPlace.IsHidden(_app);

        /// <summary>Moving the app to the Applications folder could help when it cannot be changed where it is.</summary>
        public bool ShouldMove => _isMac && _app.IndexOf("/Applications/", StringComparison.Ordinal) < 0;

        /// <summary>The version that could not be installed the last time, or null.</summary>
        public string FindFailed() => File.Exists(FailedFile) ? File.ReadAllText(FailedFile).Trim() : null;

        /// <summary>Removes what is left of the last update, and makes room for the next one.</summary>
        public void Prepare()
        {
            Clear();
            Directory.CreateDirectory(_work);
        }

        /// <summary>Removes what is left of the last update. Only the note about a failed one stays.</summary>
        public void Clear()
        {
            if (!Directory.Exists(_work)) return;
            foreach (var folder in Directory.GetDirectories(_work)) Directory.Delete(folder, recursive: true);
            foreach (var file in Directory.GetFiles(_work))
            {
                if (Path.GetFileName(file) != FailedName) File.Delete(file);
            }
            if (!File.Exists(FailedFile)) Directory.Delete(_work);
        }

        /// <summary>Unpacks the zip file and checks that the app is in it.</summary>
        /// <exception cref="ServiceException">It is not what the app builder makes.</exception>
        public void Unpack()
        {
            Directory.CreateDirectory(NewFolder);
            if (_isMac)
            {
                // ZipFile would lose what makes the app start on a Mac: its links and the marks of its files.
                using (var ditto = Process.Start(new ProcessStartInfo("/usr/bin/ditto", $"-x -k \"{ZipFile}\" \"{NewFolder}\"") { UseShellExecute = false }))
                {
                    ditto.WaitForExit();
                    if (ditto.ExitCode != 0) throw new ServiceException("The new version could not be unpacked.");
                }
            }
            else
            {
                Extract();
            }
            if (_isMac ? !Directory.Exists(Path.Combine(NewApp, "Contents")) : !File.Exists(Path.Combine(NewApp, "MagicFN.exe"))) throw new ServiceException("The new version has no app in it.");
            File.Delete(ZipFile);
        }

        /// <summary>The zip file has one folder with everything in it.</summary>
        private string NewApp => _isMac ? Path.Combine(NewFolder, "MagicFN", "MagicFN.app") : Path.Combine(NewFolder, "MagicFN");

        private void Extract()
        {
            var root = Path.GetFullPath(NewFolder) + Path.DirectorySeparatorChar;
            using (var zip = System.IO.Compression.ZipFile.OpenRead(ZipFile))
            {
                foreach (var entry in zip.Entries)
                {
                    var path = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!path.StartsWith(root, StringComparison.Ordinal)) throw new ServiceException("The new version has a file in the wrong place.");
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        Directory.CreateDirectory(path);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    entry.ExtractToFile(path);
                }
            }
        }

        /// <summary>Starts the script that waits until this app is closed, and then exchanges the two versions.</summary>
        /// <param name="restarts">Opens the app again afterwards, also when the old version had to stay.</param>
        /// <param name="processId">What has to be closed first. This app when left out.</param>
        public Process StartInstalling(Version version, bool restarts, int? processId = null)
        {
            File.WriteAllText(Script, _isMac ? UpdateScripts.Mac.Replace("\r\n", "\n") : UpdateScripts.Windows.Replace("\r\n", "\n").Replace("\n", "\r\n"));
            // Paths are given as the working directory and as variables, so that no letter in them can mean something to the shell.
            var start = _isMac ? new ProcessStartInfo("/bin/sh", Path.GetFileName(Script)) : new ProcessStartInfo("cmd.exe", "/d /c " + Path.GetFileName(Script));
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.WorkingDirectory = _work;
            using (var current = Process.GetCurrentProcess()) start.EnvironmentVariables["MAGICFN_PROCESS"] = (processId ?? current.Id).ToString();
            start.EnvironmentVariables["MAGICFN_APP"] = _app;
            start.EnvironmentVariables["MAGICFN_PROGRAM"] = _program ?? "";
            start.EnvironmentVariables["MAGICFN_NEW"] = NewApp;
            start.EnvironmentVariables["MAGICFN_OLD"] = OldFolder;
            start.EnvironmentVariables["MAGICFN_FAILED"] = FailedFile;
            start.EnvironmentVariables["MAGICFN_VERSION"] = version.ToString();
            start.EnvironmentVariables["MAGICFN_RESTARTS"] = restarts ? "yes" : "no";
            return Process.Start(start);
        }
    }
}

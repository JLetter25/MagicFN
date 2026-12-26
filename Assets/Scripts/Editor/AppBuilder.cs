using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Commander.Services;
using UnityEditor;
using UnityEditor.Analytics;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.EngineDiagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Commander.Editor
{
    /// <summary>
    /// Makes the app for people without Unity: one zip file for Mac and one for Windows, in the folder Builds, and both once
    /// more for apps with the old name of the game. Each has a
    /// note about opening it. The app is not signed by a known developer, so both systems warn about it.
    /// </summary>
    public static class AppBuilder
    {
        private const string MenuPath = "ManaFN/Build App for Friends";
        private const string OutputFolder = "Builds";
        private const string NoteName = "Read me first.txt";

        private const string MacNote =
@"Opening ManaFN on a Mac

The Mac warns you, because this app is not registered with Apple. Only open it if
you got it from somebody you trust.

1. Move ManaFN to your Applications folder.
2. Double-click it. The Mac says that it cannot check the app. Select Done.
3. Open System Settings > Privacy & Security, and scroll down to ManaFN.
   Select Open Anyway, and confirm it. You only need to do this once.
";

        private const string WindowsNote =
@"Opening ManaFN on Windows

1. Right-click the zip file and select Extract All. The game does not work from
   inside the zip file, and needs all the files next to it.
2. Double-click ManaFN.exe.
3. Windows may say that it protected your PC, because this app is not registered with
   Microsoft. Only go on if you got it from somebody you trust: select More info,
   then Run anyway.

If there is no Run anyway, Smart App Control is on. It cannot make an exception for
one app.
";

        private const string SharedNote =
@"
Joining a friend

1. Select Play Online and enter your name.
2. Enter the code that your friend has sent you, and select Join.
3. Select a deck on the left, and then Play This Deck. Your friend starts the game.

Everybody needs the same version of ManaFN. It gets new versions by itself, and installs
them when you quit.

The first game needs an internet connection, to download the cards.
To close the game, select Quit in the main menu.

ManaFN is an unofficial project made by a fan. It is not made, approved or supported
by Wizards of the Coast. Magic: The Gathering, its cards and their pictures are the
property of Wizards of the Coast LLC. Card data and pictures come from Scryfall, and
decks from Archidekt. Neither of them is part of this project.
";

        [MenuItem(MenuPath)]
        private static void BuildFromMenu()
        {
            try
            {
                var files = Build();
                EditorUtility.RevealInFinder(files[0]);
            }
            catch (BuildFailedException e)
            {
                Debug.LogError(e.Message);
                EditorUtility.DisplayDialog("The app was not made", e.Message, "OK");
            }
        }

        /// <summary>For the command line: -batchmode -quit -executeMethod Commander.Editor.AppBuilder.Build</summary>
        /// <returns>The zip files.</returns>
        public static IReadOnlyList<string> Build()
        {
            var files = new List<string>();
            if (IsInstalled(BuildTarget.StandaloneWindows64))
            {
                // Otherwise a Mac may make an app for ARM processors, which does not start on most PCs.
                EditorUserBuildSettings.SetPlatformSettings(BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneWindows64), "Architecture", "x64");
                Build(files, BuildTarget.StandaloneWindows64, "Windows", ".exe", WindowsNote);
            }
            else
            {
                Debug.LogWarning("There is no Windows app, because Windows Build Support (Mono) is not installed. Add it in Unity Hub: Installs > Add modules.");
            }

            // Last, so that the editor of a Mac ends up with its own platform. Zip files made on Windows lose the mark that
            // lets a Mac start the app.
            if (Application.platform == RuntimePlatform.OSXEditor && IsInstalled(BuildTarget.StandaloneOSX))
            {
#if UNITY_EDITOR_OSX
                // Also for friends with an older Mac.
                UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.x64ARM64;
#endif
                Build(files, BuildTarget.StandaloneOSX, "Mac", ".app", MacNote);
            }
            if (files.Count == 0) throw new BuildFailedException("Neither Mac nor Windows Build Support is installed. Add one in Unity Hub: Installs > Add modules.");
            foreach (var file in files) Debug.Log($"Made: {file}");
            return files;
        }

        private static bool IsInstalled(BuildTarget target) => BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target);

        private static void Build(List<string> files, BuildTarget target, string system, string extension, string note)
        {
            // The zip file has one folder, so that nothing is spread over the downloads of the person who opens it.
            var work = Path.GetFullPath(Path.Combine(OutputFolder, system));
            var folder = Path.Combine(work, Application.productName);
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
            Directory.CreateDirectory(folder);

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Path.Combine(folder, Application.productName + extension),
                target = target,
                targetGroup = BuildTargetGroup.Standalone
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException($"The {system} app was not made: {report.summary.result}, {report.summary.totalErrors} errors. See the Console for details.");
            }

            // Unity puts files for finding crashes next to the app, and names them this way.
            foreach (var name in new[] { "*DoNotShip*", "*DontShip*" })
            {
                foreach (var extra in Directory.GetDirectories(folder, name)) Directory.Delete(extra, recursive: true);
            }
            File.WriteAllText(Path.Combine(folder, NoteName), (note + SharedNote).Replace("\r\n", "\n").Replace("\n", "\r\n"));

            var zip = Path.GetFullPath(Path.Combine(OutputFolder, $"{Application.productName}-{Application.version}-{system}.zip"));
            File.Delete(zip);
            Compress(folder, zip);
            files.Add(zip);
            AddForOldApps(files, work, folder, system, extension);
        }

        /// <summary>
        /// The same app once more under the name that it had up to version 0.16.0, because those apps look for exactly that
        /// when they update themselves. They no longer can once the repository has its new name, so this can go then.
        /// </summary>
        private static void AddForOldApps(List<string> files, string work, string folder, string system, string extension)
        {
            var name = Application.productName;
            var oldFolder = Path.Combine(work, ReleasePage.OldName);
            Directory.Move(folder, oldFolder);
            Rename(oldFolder, name + extension, ReleasePage.OldName + extension);
            // The program for Windows finds its data by its own name.
            if (extension == ".exe") Rename(oldFolder, name + "_Data", ReleasePage.OldName + "_Data");
            var zip = Path.GetFullPath(Path.Combine(OutputFolder, $"{ReleasePage.OldName}-{Application.version}-{system}.zip"));
            File.Delete(zip);
            Compress(oldFolder, zip);
            files.Add(zip);
        }

        private static void Rename(string folder, string from, string to)
        {
            var path = Path.Combine(folder, from);
            if (File.Exists(path)) File.Move(path, Path.Combine(folder, to));
            else Directory.Move(path, Path.Combine(folder, to)); // An app of a Mac is a folder.
        }

        private static void Compress(string folder, string zip)
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                ZipFile.CreateFromDirectory(folder, zip, System.IO.Compression.CompressionLevel.Optimal, includeBaseDirectory: true);
                return;
            }
            // ZipFile would lose what makes the app start on a Mac: its links and the marks of its files.
            using (var ditto = Process.Start(new ProcessStartInfo("/usr/bin/ditto", $"-c -k --norsrc --keepParent \"{folder}\" \"{zip}\"") { UseShellExecute = false }))
            {
                ditto.WaitForExit();
                if (ditto.ExitCode != 0) throw new BuildFailedException($"The zip file could not be made: {zip}");
            }
        }
    }

    /// <summary>
    /// Keeps the app from reporting to Unity, in every build. Unity turns that on by itself for a project that is linked to its
    /// cloud, separately for each platform.
    /// </summary>
    /// <remarks>
    /// Unity changes to the platform of the app after the first build steps, and the platform brings its own setting. So this
    /// has to be a later step.
    /// </remarks>
    internal sealed class NoReports : IPostBuildPlayerScriptDLLs
    {
        public int callbackOrder => int.MaxValue;

        public void OnPostBuildPlayerScriptDLLs(BuildReport report)
        {
            EngineDiagnosticsSettings.enabled = false;
            // The diagnostics have turned this on, and it stays on without them. Online play does not need it.
            using (var connect = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/UnityConnectSettings.asset")[0]))
            {
                connect.FindProperty("m_Enabled").boolValue = false;
                connect.ApplyModifiedPropertiesWithoutUndo();
            }
            if (AnalyticsSettings.deviceStatsEnabledInBuild) throw new BuildFailedException("The app would report to Unity, and that could not be turned off.");
        }
    }
}

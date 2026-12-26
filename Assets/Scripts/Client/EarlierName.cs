using System;
using System.IO;
using System.Runtime.InteropServices;
using Commander.Services;
using UnityEngine;

namespace Commander.Client
{
    /// <summary>
    /// Finds what the app has saved under the name that it had up to version 0.16.0. Unity names the places after the game: on
    /// Windows and in the editor. The app for Mac is not affected, because its places are named after the app id, which stays.
    /// </summary>
    public static class EarlierName
    {
        private const string BroughtKey = "SettingsBrought";
        private static readonly string[] Caches = { "DeckCache", "ScryfallCache" };

        /// <summary>
        /// Where decks and cards are saved. Whoever has some under the earlier name keeps using that folder. Nothing is
        /// moved, so nothing can be lost halfway, and an older version of the app still finds everything.
        /// </summary>
        public static string DataFolder
        {
            get
            {
                var folder = Application.persistentDataPath;
                if (Path.GetFileName(folder) != ReleasePage.AppName || HasCache(folder)) return folder;
                var earlier = Path.Combine(Path.GetDirectoryName(folder), ReleasePage.OldName);
                return HasCache(earlier) ? earlier : folder;
            }
        }

        private static bool HasCache(string folder)
        {
            foreach (var cache in Caches)
            {
                if (Directory.Exists(Path.Combine(folder, cache))) return true;
            }
            return false;
        }

        /// <summary>Copies the settings once, before any are read. On Windows they are in the registry.</summary>
        public static void BringSettings()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || PlayerPrefs.HasKey(BroughtKey)) return;
            var company = "Software\\" + Application.companyName + "\\";
            if (RegCreateKeyW(CurrentUser, company + ReleasePage.AppName, out var target) == 0)
            {
                RegCopyTreeW(CurrentUser, company + ReleasePage.OldName, target); // Fails when there are none, which is fine.
                RegCloseKey(target);
            }
            PlayerPrefs.SetInt(BroughtKey, 1);
        }

        private static readonly IntPtr CurrentUser = new IntPtr(unchecked((int)0x80000001));

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegCreateKeyW(IntPtr key, string name, out IntPtr result);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegCopyTreeW(IntPtr source, string name, IntPtr target);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr key);
    }
}

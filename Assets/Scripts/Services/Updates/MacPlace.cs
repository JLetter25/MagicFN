using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Commander.Services
{
    /// <summary>
    /// Finds the real place of an app on a Mac. A Mac shows an app that was downloaded, and not moved with the Finder since, a
    /// read-only picture of itself in a hidden folder ("app translocation"). So the app has to ask where it really lies.
    /// </summary>
    /// <remarks>Apple has these functions in its Security framework without describing them, so nothing here may count on them.</remarks>
    internal static class MacPlace
    {
        private const string Security = "/System/Library/Frameworks/Security.framework/Security";
        private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const int LongestPath = 4096;

        public static bool IsHidden(string path) => path.IndexOf("/AppTranslocation/", StringComparison.Ordinal) >= 0;

        /// <returns>Null when the Mac does not tell.</returns>
        public static string FindOriginal(string path)
        {
            var url = IntPtr.Zero;
            var original = IntPtr.Zero;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(path);
                url = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, bytes, (IntPtr)bytes.Length, 1);
                if (url == IntPtr.Zero) return null;
                original = SecTranslocateCreateOriginalPathForURL(url, IntPtr.Zero);
                if (original == IntPtr.Zero) return null;
                var buffer = new byte[LongestPath];
                if (CFURLGetFileSystemRepresentation(original, 1, buffer, (IntPtr)buffer.Length) == 0) return null;
                var found = Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0)).TrimEnd('/');
                return found.Length == 0 || IsHidden(found) ? null : found;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return null;
            }
            finally
            {
                if (original != IntPtr.Zero) CFRelease(original);
                if (url != IntPtr.Zero) CFRelease(url);
            }
        }

        [DllImport(Security)]
        private static extern IntPtr SecTranslocateCreateOriginalPathForURL(IntPtr translocated, IntPtr error);

        [DllImport(Foundation)]
        private static extern IntPtr CFURLCreateFromFileSystemRepresentation(IntPtr allocator, byte[] path, IntPtr length, byte isDirectory);

        [DllImport(Foundation)]
        private static extern byte CFURLGetFileSystemRepresentation(IntPtr url, byte resolvesAgainstBase, byte[] buffer, IntPtr length);

        [DllImport(Foundation)]
        private static extern void CFRelease(IntPtr value);
    }
}

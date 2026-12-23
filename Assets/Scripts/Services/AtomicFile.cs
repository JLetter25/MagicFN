using System;
using System.IO;

namespace Commander.Services
{
    internal static class AtomicFile
    {
        /// <summary>Writes to a temporary file first, so that a crash never leaves half a file behind.</summary>
        public static void Write(string path, byte[] bytes)
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, bytes);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}

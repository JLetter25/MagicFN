using System;

namespace Commander.Services
{
    /// <summary>A version of the app that can be downloaded.</summary>
    public sealed class GameUpdate
    {
        public GameUpdate(Version version, string url, long size, string sha256)
        {
            Version = version;
            Url = url;
            Size = size;
            Sha256 = sha256;
        }

        public Version Version { get; }

        /// <summary>Of the zip file for this system.</summary>
        public string Url { get; }

        /// <summary>In bytes.</summary>
        public long Size { get; }

        /// <summary>In small hexadecimal letters. A download with another one is not used.</summary>
        public string Sha256 { get; }
    }

    public enum UpdateState
    {
        /// <summary>This is the newest version, or nobody has looked yet.</summary>
        None,
        Downloading,

        /// <summary>It is installed when the app is closed.</summary>
        Ready,

        /// <summary>There is a new version, but it cannot be installed here without help.</summary>
        ByHand
    }
}

using System.Collections.Generic;
using Commander.Network;
using Commander.Relay;

namespace Commander.Table3D
{
    /// <summary>The ways to reach each other. To add another one, add it here and nowhere else.</summary>
    internal static class OnlineWays
    {
        private static readonly IOnlineService Direct = new TcpService();
        private static readonly IOnlineService Internet = new UnityRelay();

        /// <summary>For the host to choose from, the usual one first.</summary>
        public static readonly IReadOnlyList<(string Name, string Note, IOnlineService Service)> All = new (string, string, IOnlineService)[]
        {
            ("Host Online", "For friends anywhere. The connection goes through Unity's servers.", Internet),
            ("Host on This Network", "For computers in the same home, on the same Wi-Fi.", Direct)
        };

        /// <summary>The service that a code belongs to. The code of a direct connection is an address, such as 192.168.1.20.</summary>
        public static IOnlineService Find(string code) => TcpService.IsAddress(code) ? Direct : Internet;
    }
}

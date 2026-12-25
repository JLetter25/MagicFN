using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Commander.NetPlay
{
    /// <summary>Passes everything on between a guest and the host, but late, and cuts the connection now and then.</summary>
    internal static class BadLine
    {
        /// <param name="port">Where the guest connects.</param>
        /// <param name="to">The port of the host.</param>
        /// <param name="delay">In milliseconds, each way.</param>
        /// <param name="cut">Milliseconds until a connection is cut.</param>
        public static async Task Run(int port, int to, int delay, int cut)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            while (true)
            {
                var guest = await listener.AcceptTcpClientAsync();
                var host = new TcpClient();
                await host.ConnectAsync(IPAddress.Loopback, to);
                _ = Pass(guest, host, delay);
                _ = Pass(host, guest, delay);
                _ = Task.Delay(cut).ContinueWith(_ =>
                {
                    guest.Dispose();
                    host.Dispose();
                });
            }
        }

        private static async Task Pass(TcpClient from, TcpClient to, int delay)
        {
            var waiting = new BlockingCollection<(DateTime Due, byte[] Bytes)>();
            _ = Task.Run(async () =>
            {
                try
                {
                    foreach (var (due, bytes) in waiting.GetConsumingEnumerable())
                    {
                        var left = due - DateTime.UtcNow;
                        if (left > TimeSpan.Zero) await Task.Delay(left);
                        await to.GetStream().WriteAsync(bytes);
                    }
                }
                catch (Exception)
                {
                    // Cut.
                }
                to.Dispose();
            });
            try
            {
                var buffer = new byte[16384];
                int count;
                while ((count = await from.GetStream().ReadAsync(buffer)) > 0) waiting.Add((DateTime.UtcNow.AddMilliseconds(delay), buffer[..count]));
            }
            catch (Exception)
            {
                // Cut.
            }
            waiting.CompleteAdding();
        }
    }
}

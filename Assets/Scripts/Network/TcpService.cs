using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Commander.Network
{
    /// <summary>
    /// Connects computers directly, without any service in between. That works in the same network, and over the internet
    /// only when the host's router lets the port through. The data is not encrypted.
    /// </summary>
    public sealed class TcpService : IOnlineService
    {
        public const int DefaultPort = 47655;
        private const int JoinTimeout = 8000;

        private readonly int _port;

        /// <param name="port">Where to host. 0 takes any free port.</param>
        public TcpService(int port = DefaultPort)
        {
            _port = port;
        }

        public Task<IListener> HostAsync(CancellationToken cancellation)
        {
            try
            {
                return Task.FromResult<IListener>(new Listener(_port));
            }
            catch (SocketException e)
            {
                throw new OnlineException(e.SocketErrorCode == SocketError.AddressAlreadyInUse
                    ? "This computer is already hosting a game. Close the other one first."
                    : $"This computer cannot host a game: {e.Message}", e);
            }
        }

        public async Task<IConnection> JoinAsync(string code, CancellationToken cancellation)
        {
            if (!TryParse(code, out var host, out var port)) throw new OnlineException("That is not an address. It looks like 192.168.1.20.");
            var client = new TcpClient();
            try
            {
                var connecting = client.ConnectAsync(host, port);
                if (await Task.WhenAny(connecting, Task.Delay(JoinTimeout, cancellation)).ConfigureAwait(false) != connecting)
                {
                    // Closing the socket ends the attempt, and its error is of no interest any more.
                    _ = connecting.ContinueWith(t => t.Exception, TaskScheduler.Default);
                    cancellation.ThrowIfCancellationRequested();
                    throw new OnlineException($"Nobody answers at {code.Trim()}. Check the address, and that both computers are in the same network.");
                }
                await connecting.ConfigureAwait(false);
                return new TcpConnection(client);
            }
            catch (SocketException e)
            {
                client.Dispose();
                throw new OnlineException(e.SocketErrorCode == SocketError.ConnectionRefused
                    ? $"There is no game at {code.Trim()} right now."
                    : $"Could not reach {code.Trim()}: {e.Message}", e);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }

        /// <summary>Tells an address from the short code of another service.</summary>
        public static bool IsAddress(string code) =>
            code != null && (code.IndexOf('.') >= 0 || code.IndexOf(':') >= 0 || code.Trim().Equals("localhost", StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads "address" or "address:port".</summary>
        internal static bool TryParse(string code, out string host, out int port)
        {
            host = (code ?? "").Trim();
            port = DefaultPort;
            var colon = host.LastIndexOf(':');
            if (colon >= 0 && host.IndexOf(':') == colon)
            {
                if (!int.TryParse(host.Substring(colon + 1), out port) || port < 1 || port > IPEndPoint.MaxPort) return false;
                host = host.Substring(0, colon);
            }
            return Uri.CheckHostName(host) != UriHostNameType.Unknown;
        }

        /// <summary>The addresses of this computer, those of a home network first.</summary>
        internal static IReadOnlyList<string> GetOwnAddresses()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)).Select(a => a.ToString())
                    .Where(a => !a.StartsWith("169.254.", StringComparison.Ordinal)).Distinct()
                    .OrderBy(a => a.StartsWith("192.168.", StringComparison.Ordinal) ? 0 : a.StartsWith("10.", StringComparison.Ordinal) ? 1 : 2).ToList();
            }
            catch (NetworkInformationException)
            {
                return Array.Empty<string>();
            }
        }

        private sealed class Listener : IListener
        {
            private readonly TcpListener _listener;

            public Listener(int port)
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                var address = GetOwnAddresses().FirstOrDefault() ?? "127.0.0.1";
                Code = Port == DefaultPort ? address : $"{address}:{Port}";
            }

            private int Port { get; }
            public string Code { get; }
            public void Poll() { }

            public bool TryAccept(out IConnection connection)
            {
                connection = null;
                try
                {
                    if (!_listener.Pending()) return false;
                    connection = new TcpConnection(_listener.AcceptTcpClient());
                    return true;
                }
                catch (SocketException)
                {
                    return false; // Whoever it was has gone already.
                }
            }

            public void Dispose() => _listener.Stop();
        }
    }

    /// <summary>Messages over TCP, each with its length in front. Sending and receiving happen in the background.</summary>
    internal sealed class TcpConnection : IConnection
    {
        /// <summary>When this much waits to be sent, the other side has stopped listening.</summary>
        private const int MostWaitingBytes = 16 * 1024 * 1024;

        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly ConcurrentQueue<byte[]> _received = new ConcurrentQueue<byte[]>();
        private readonly ConcurrentQueue<byte[]> _toSend = new ConcurrentQueue<byte[]>();
        private readonly SemaphoreSlim _hasToSend = new SemaphoreSlim(0);
        private int _waitingBytes;
        private int _receivedBytes;
        private volatile bool _isClosed;
        private volatile bool _isFinishing;

        public TcpConnection(TcpClient client)
        {
            _client = client;
            _client.NoDelay = true;
            _stream = client.GetStream();
            Task.Run(ReceiveAll);
            Task.Run(SendAll);
        }

        public bool IsClosed => _isClosed;
        public void Poll() { }

        public void Send(byte[] message)
        {
            if (_isClosed || _isFinishing) return;
            if (message.Length > Protocol.LongestMessage) throw new ArgumentException("The message is too long.", nameof(message));
            if (Interlocked.Add(ref _waitingBytes, message.Length) > MostWaitingBytes)
            {
                Close();
                return;
            }
            _toSend.Enqueue(message);
            _hasToSend.Release();
        }

        public bool TryReceive(out byte[] message)
        {
            if (!_received.TryDequeue(out message)) return false;
            Interlocked.Add(ref _receivedBytes, -message.Length);
            return true;
        }

        private async Task ReceiveAll()
        {
            try
            {
                var header = new byte[4];
                while (await ReadFully(header).ConfigureAwait(false))
                {
                    var length = header[0] | header[1] << 8 | header[2] << 16 | header[3] << 24;
                    if (length <= 0 || length > Protocol.LongestMessage) break; // Not one of our games.
                    var message = new byte[length];
                    if (!await ReadFully(message).ConfigureAwait(false)) break;
                    if (Interlocked.Add(ref _receivedBytes, length) > MostWaitingBytes) break;
                    _received.Enqueue(message);
                }
            }
            catch (Exception)
            {
                // The connection is gone, whatever the reason.
            }
            Close();
        }

        private async Task<bool> ReadFully(byte[] buffer)
        {
            for (var done = 0; done < buffer.Length;)
            {
                var count = await _stream.ReadAsync(buffer, done, buffer.Length - done).ConfigureAwait(false);
                if (count == 0) return false;
                done += count;
            }
            return true;
        }

        private async Task SendAll()
        {
            try
            {
                while (!_isClosed)
                {
                    await _hasToSend.WaitAsync().ConfigureAwait(false);
                    if (!_toSend.TryDequeue(out var message))
                    {
                        if (_isFinishing) break;
                        continue;
                    }
                    var frame = new byte[message.Length + 4];
                    for (var i = 0; i < 4; i++) frame[i] = (byte)(message.Length >> (8 * i));
                    Buffer.BlockCopy(message, 0, frame, 4, message.Length);
                    await _stream.WriteAsync(frame, 0, frame.Length).ConfigureAwait(false);
                    Interlocked.Add(ref _waitingBytes, -message.Length);
                }
            }
            catch (Exception)
            {
                // The connection is gone, whatever the reason.
            }
            Close();
        }

        private void Close()
        {
            _isClosed = true;
            _client.Dispose();
            _hasToSend.Release();
        }

        /// <summary>What has been sent before still goes out, such as the reason for closing.</summary>
        public void Dispose()
        {
            if (_isClosed || _isFinishing) return;
            _isFinishing = true;
            _hasToSend.Release();
            Task.Delay(2000).ContinueWith(_ => Close(), TaskScheduler.Default);
        }
    }
}

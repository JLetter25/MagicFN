using System;
using System.Collections.Generic;
using System.Threading;
using Commander.Network;
using Unity.Collections;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;

namespace Commander.Relay
{
    /// <summary>One computer's end of the connection to Unity's relay server, with lines to other computers through it.</summary>
    internal sealed class RelayEnd : IDisposable
    {
        /// <summary>A line on which nothing arrives for so long is gone. In milliseconds.</summary>
        private const int DisconnectTimeout = 15000;

        /// <summary>When everything ends, the last words get this many tries to go out, with a short pause after each.</summary>
        private const int LastTries = 4;
        private const int LastPause = 20;

        private readonly List<RelayLine> _lines = new List<RelayLine>();
        private NetworkDriver _driver;
        private readonly NetworkPipeline _pipeline;

        public RelayEnd(RelayServerData relay)
        {
            var settings = new NetworkSettings();
            settings.WithNetworkConfigParameters(disconnectTimeoutMS: DisconnectTimeout);
            settings.WithRelayParameters(ref relay);
            _driver = NetworkDriver.Create(settings);
            _pipeline = _driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
            if (_driver.Bind(NetworkEndpoint.AnyIpv4) != 0)
            {
                _driver.Dispose();
                throw new OnlineException("This computer could not open a connection. Check your internet connection and try again.");
            }
        }

        /// <summary>True once the relay server has given up on this computer, for example after a long time without internet.</summary>
        public bool IsForgotten => _driver.IsCreated && _driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;

        public bool Listen() => _driver.Listen() == 0;

        public RelayLine Connect(NetworkEndpoint relay, bool ownsEnd) => AddLine(_driver.Connect(relay), ownsEnd);

        public RelayLine Accept()
        {
            if (!_driver.IsCreated) return null;
            var connection = _driver.Accept();
            return connection == default ? null : AddLine(connection, ownsEnd: false);
        }

        private RelayLine AddLine(NetworkConnection connection, bool ownsEnd)
        {
            var line = new RelayLine(this, connection, ownsEnd);
            _lines.Add(line);
            return line;
        }

        public void Poll()
        {
            if (!_driver.IsCreated) return;
            _driver.ScheduleUpdate().Complete();
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                _lines[i].Exchange(ref _driver, _pipeline);
                if (_lines[i].IsClosed) _lines.RemoveAt(i);
            }
            _driver.ScheduleFlushSend(default).Complete();
        }

        public void Dispose()
        {
            if (!_driver.IsCreated) return;
            foreach (var line in _lines) line.Finish();
            for (var i = 0; i < LastTries && _lines.Count > 0; i++)
            {
                Poll();
                Thread.Sleep(LastPause);
            }
            foreach (var line in _lines) line.Close(ref _driver);
            _lines.Clear();
            _driver.ScheduleUpdate().Complete();
            _driver.Dispose();
        }
    }

    /// <summary>A line to one other computer through the relay server.</summary>
    internal sealed class RelayLine : IConnection
    {
        /// <summary>What fits into one packet for certain, also with everything that the relay server and the encryption add.</summary>
        private const int LongestPiece = 1000;

        /// <summary>When this many pieces wait, the other side has stopped listening.</summary>
        private const int MostWaitingPieces = 16 * 1024;

        /// <summary>How long a line that was closed here stays open for its last words. In seconds.</summary>
        private const double LastWordsTime = 1;

        private readonly RelayEnd _end;
        private readonly bool _ownsEnd;
        private readonly NetworkConnection _connection;
        private readonly MessagePieces _pieces = new MessagePieces();
        private readonly Queue<byte[]> _toSend = new Queue<byte[]>();
        private readonly Queue<byte[]> _received = new Queue<byte[]>();
        private DateTime? _finishedAt;
        private bool _isConnected;

        /// <param name="end">Has the driver.</param>
        /// <param name="connection">The connection in that driver.</param>
        /// <param name="ownsEnd">True for a guest, whose only line this is.</param>
        public RelayLine(RelayEnd end, NetworkConnection connection, bool ownsEnd)
        {
            _end = end;
            _connection = connection;
            _ownsEnd = ownsEnd;
            _isConnected = !ownsEnd; // Somebody whom the host accepts is there already.
        }

        public bool IsClosed { get; private set; }

        /// <summary>The host's lines all share one driver, which the listener looks after.</summary>
        public void Poll()
        {
            if (_ownsEnd) _end.Poll();
        }

        public void Send(byte[] message)
        {
            if (IsClosed || _finishedAt != null) return;
            foreach (var piece in MessagePieces.Cut(message, LongestPiece)) _toSend.Enqueue(piece);
        }

        public bool TryReceive(out byte[] message)
        {
            message = _received.Count > 0 ? _received.Dequeue() : null;
            return message != null;
        }

        /// <summary>Takes in what has arrived, and sends as much as fits.</summary>
        internal void Exchange(ref NetworkDriver driver, NetworkPipeline pipeline)
        {
            NetworkEvent.Type kind;
            while (!IsClosed && (kind = driver.PopEventForConnection(_connection, out var reader)) != NetworkEvent.Type.Empty)
            {
                if (kind == NetworkEvent.Type.Connect) _isConnected = true;
                else if (kind == NetworkEvent.Type.Disconnect) IsClosed = true;
                else if (kind == NetworkEvent.Type.Data) Receive(ref driver, reader);
            }
            while (!IsClosed && _isConnected && _toSend.Count > 0 && TrySend(ref driver, pipeline, _toSend.Peek())) _toSend.Dequeue();
            var isOver = _finishedAt is DateTime time && (DateTime.UtcNow - time).TotalSeconds > LastWordsTime;
            if (!IsClosed && (isOver || _toSend.Count > MostWaitingPieces)) Close(ref driver);
        }

        private void Receive(ref NetworkDriver driver, DataStreamReader reader)
        {
            using var bytes = new NativeArray<byte>(reader.Length, Allocator.Temp);
            reader.ReadBytes(bytes);
            if (_finishedAt != null) return;
            try
            {
                foreach (var message in _pieces.Add(bytes.ToArray())) _received.Enqueue(message);
            }
            catch (FormatException)
            {
                Close(ref driver); // Not one of our games.
            }
        }

        /// <returns>False when too much is under way already. Then it is tried again a moment later.</returns>
        private bool TrySend(ref NetworkDriver driver, NetworkPipeline pipeline, byte[] piece)
        {
            if (driver.BeginSend(pipeline, _connection, out var writer) != 0) return false;
            using var bytes = new NativeArray<byte>(piece, Allocator.Temp);
            if (!writer.WriteBytes(bytes))
            {
                driver.AbortSend(writer);
                return false;
            }
            return driver.EndSend(writer) >= 0;
        }

        internal void Close(ref NetworkDriver driver)
        {
            if (IsClosed) return;
            IsClosed = true;
            driver.Disconnect(_connection);
        }

        /// <summary>Nothing more is said after this. What has been said before still goes out.</summary>
        internal void Finish() => _finishedAt ??= DateTime.UtcNow;

        public void Dispose()
        {
            Finish();
            if (_ownsEnd) _end.Dispose();
        }
    }
}

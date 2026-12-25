using System;

namespace Commander.Network
{
    /// <summary>
    /// A connection that notices when the other side has gone silently, as with a pulled plug. Both sides send something now
    /// and then for that.
    /// </summary>
    internal sealed class PeerLine : IDisposable
    {
        private readonly IConnection _connection;
        private readonly byte[] _ping;
        private float _sinceSent;
        private float _sinceReceived;

        public PeerLine(IConnection connection, byte[] ping)
        {
            _connection = connection;
            _ping = ping;
        }

        /// <summary>How long nothing has arrived, in seconds.</summary>
        public float Silence => _sinceReceived;
        public bool IsLost => _connection.IsClosed || _sinceReceived > Protocol.Silence;

        public void Tick(float seconds)
        {
            _connection.Poll();
            _sinceReceived += seconds;
            _sinceSent += seconds;
            if (_sinceSent >= Protocol.PingInterval) Send(_ping);
        }

        public void Send(byte[] message)
        {
            _sinceSent = 0;
            _connection.Send(message);
        }

        public bool TryReceive(out MessageReader message)
        {
            message = null;
            if (!_connection.TryReceive(out var bytes)) return false;
            _sinceReceived = 0;
            message = new MessageReader(bytes);
            return true;
        }

        public void Dispose() => _connection.Dispose();
    }
}

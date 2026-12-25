using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Network;

namespace Commander.Tests
{
    /// <summary>A network inside the test, with its own clock. It can be slow, and its connections can break.</summary>
    internal sealed class TestNetwork : IOnlineService
    {
        private readonly Random _random = new Random(1);
        private readonly List<End> _ends = new List<End>();
        private Listener _listener;
        private double _now;

        /// <summary>How long a message is under way, in seconds. It varies by half of that.</summary>
        public double Delay { get; set; }

        /// <summary>While this is on, nobody can connect.</summary>
        public bool IsDown { get; set; }

        /// <summary>What friends have to enter. It changes when the host was away for long.</summary>
        public string Code { get; set; } = "TEST";

        /// <summary>Every message that guests have received.</summary>
        public List<byte[]> ToGuests { get; } = new List<byte[]>();

        public void Pass(double seconds) => _now += seconds;

        /// <summary>Ends all connections at once.</summary>
        public void Cut()
        {
            foreach (var end in _ends) end.IsClosed = true;
        }

        /// <summary>Lets everything that is sent from now on vanish without a word, as with a pulled plug.</summary>
        public void Swallow()
        {
            foreach (var end in _ends) end.IsSwallowing = true;
        }

        public Task<IListener> HostAsync(CancellationToken cancellation) => Task.FromResult<IListener>(_listener = new Listener(this));

        public Task<IConnection> JoinAsync(string code, CancellationToken cancellation)
        {
            if (IsDown || _listener == null) return Task.FromException<IConnection>(new OnlineException("Nobody is there."));
            var guest = new End(this, isGuest: true);
            var host = new End(this, isGuest: false) { Other = guest };
            guest.Other = host;
            _ends.AddRange(new[] { guest, host });
            _listener.Waiting.Enqueue(host);
            return Task.FromResult<IConnection>(guest);
        }

        private sealed class Listener : IListener
        {
            public readonly Queue<IConnection> Waiting = new Queue<IConnection>();
            private readonly TestNetwork _network;
            public Listener(TestNetwork network) => _network = network;
            public string Code => _network.Code;
            public void Poll() { }
            public void Dispose() { }

            public bool TryAccept(out IConnection connection)
            {
                connection = Waiting.Count > 0 ? Waiting.Dequeue() : null;
                return connection != null;
            }
        }

        private sealed class End : IConnection
        {
            private readonly TestNetwork _network;
            private readonly bool _isGuest;
            private readonly Queue<(double Time, byte[] Message)> _arriving = new Queue<(double, byte[])>();
            private double _last;

            public End(TestNetwork network, bool isGuest)
            {
                _network = network;
                _isGuest = isGuest;
            }

            public End Other;
            public bool IsSwallowing;
            public bool IsClosed { get; set; }
            public void Poll() { }

            public void Send(byte[] message)
            {
                if (IsClosed || IsSwallowing) return;
                Other._last = Math.Max(Other._last, _network._now + _network.Delay * (0.75 + _network._random.NextDouble() / 2));
                Other._arriving.Enqueue((Other._last, message));
            }

            public bool TryReceive(out byte[] message)
            {
                message = null;
                if (_arriving.Count == 0 || _arriving.Peek().Time > _network._now) return false;
                message = _arriving.Dequeue().Message;
                if (_isGuest) _network.ToGuests.Add(message);
                return true;
            }

            public void Dispose() => IsClosed = Other.IsClosed = true;
        }
    }
}

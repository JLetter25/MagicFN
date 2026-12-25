using System;
using System.Threading;
using System.Threading.Tasks;

namespace Commander.Network
{
    /// <summary>
    /// A way to reach other computers. The rest of the game only knows these three interfaces, so another service can take
    /// the place of this one without changes anywhere else.
    /// </summary>
    public interface IOnlineService
    {
        /// <summary>Opens a place that others can join.</summary>
        /// <exception cref="OnlineException">With a message for the player.</exception>
        Task<IListener> HostAsync(CancellationToken cancellation);

        /// <param name="code">What the host has passed on, such as a code or an address.</param>
        /// <param name="cancellation">Stops trying.</param>
        /// <exception cref="OnlineException">With a message for the player.</exception>
        Task<IConnection> JoinAsync(string code, CancellationToken cancellation);
    }

    /// <summary>The host's side of a service, open until it is disposed.</summary>
    public interface IListener : IDisposable
    {
        /// <summary>What friends have to enter.</summary>
        string Code { get; }

        /// <summary>Lets the service do its work. Call it often, and always from the same thread.</summary>
        void Poll();

        /// <returns>False when nobody new is there.</returns>
        bool TryAccept(out IConnection connection);
    }

    /// <summary>
    /// A line to one other computer. Messages arrive whole, once and in order, or the connection closes. Nothing here waits.
    /// </summary>
    public interface IConnection : IDisposable
    {
        /// <summary>Lets the service do its work. Call it often, and always from the same thread.</summary>
        void Poll();
        void Send(byte[] message);

        /// <summary>Messages that arrived before the connection closed can still be received.</summary>
        bool TryReceive(out byte[] message);
        bool IsClosed { get; }
    }

    /// <summary>Something about the connection that the player should read.</summary>
    public sealed class OnlineException : Exception
    {
        public OnlineException(string message, Exception inner = null) : base(message, inner) { }
    }
}

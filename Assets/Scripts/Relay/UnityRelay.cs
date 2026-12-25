using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Commander.Network;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

namespace Commander.Relay
{
    /// <summary>
    /// Connects computers over the internet through Unity's relay servers. Nobody has to change their router, nobody gets to
    /// know the address of the others, and the way to the server is encrypted. Friends join with a short code.
    /// </summary>
    /// <remarks>
    /// It needs a Unity project that is linked in the Project Settings, with Relay turned on in the Unity Cloud. Players are
    /// signed in without a name or an account.
    /// </remarks>
    public sealed class UnityRelay : IOnlineService
    {
        private const string ConnectionType = "dtls";

        /// <summary>More than there are places, because somebody who comes back can overlap with their lost connection.</summary>
        private const int MostConnections = 8;

        public async Task<IListener> HostAsync(CancellationToken cancellation)
        {
            var (end, code) = await OpenAsync(cancellation);
            return new Listener(end, code);
        }

        private static async Task<(RelayEnd End, string Code)> OpenAsync(CancellationToken cancellation)
        {
            try
            {
                await SignInAsync();
                cancellation.ThrowIfCancellationRequested();
                var allocation = await RelayService.Instance.CreateAllocationAsync(MostConnections);
                cancellation.ThrowIfCancellationRequested();
                // The server forgets the place when nobody connects to it soon, so that comes before the code.
                var end = new RelayEnd(allocation.ToRelayServerData(ConnectionType));
                try
                {
                    if (!end.Listen()) throw new OnlineException("This computer could not open a game. Try again.");
                    var getting = RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                    while (!getting.IsCompleted)
                    {
                        end.Poll();
                        await Task.Yield();
                    }
                    var code = await getting;
                    cancellation.ThrowIfCancellationRequested();
                    return (end, code);
                }
                catch
                {
                    end.Dispose();
                    throw;
                }
            }
            catch (Exception e) when (e is RequestFailedException || e is ServicesInitializationException)
            {
                throw Explain(e);
            }
        }

        public async Task<IConnection> JoinAsync(string code, CancellationToken cancellation)
        {
            try
            {
                await SignInAsync();
                cancellation.ThrowIfCancellationRequested();
                var allocation = await RelayService.Instance.JoinAllocationAsync(code.Trim().ToUpperInvariant());
                cancellation.ThrowIfCancellationRequested();
                var relay = allocation.ToRelayServerData(ConnectionType);
                return new RelayEnd(relay).Connect(relay.Endpoint, ownsEnd: true);
            }
            catch (Exception e) when (e is RequestFailedException || e is ServicesInitializationException)
            {
                throw Explain(e);
            }
        }

        private static async Task SignInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private static OnlineException Explain(Exception e)
        {
            var reason = (e as RelayServiceException)?.Reason;
            switch (reason)
            {
                case RelayExceptionReason.JoinCodeNotFound:
                case RelayExceptionReason.AllocationNotFound:
                case RelayExceptionReason.InvalidRequest:
                case RelayExceptionReason.InvalidArgument:
                    return new OnlineException("There is no game with this code right now. Check the code with the host.", e);
                case RelayExceptionReason.NetworkError:
                    return new OnlineException("The service for online games cannot be reached. Check your internet connection and try again.", e);
                default:
                    return new OnlineException($"The service for online games does not work right now: {e.Message}", e);
            }
        }

        private sealed class Listener : IListener
        {
            private readonly CancellationTokenSource _closing = new CancellationTokenSource();
            private readonly Queue<RelayLine> _waiting = new Queue<RelayLine>();
            private RelayEnd _end;
            private Task<(RelayEnd End, string Code)> _opening;
            private DateTime _nextTry;

            public Listener(RelayEnd end, string code)
            {
                _end = end;
                Code = code;
            }

            /// <summary>It is another one after this computer was without internet for long.</summary>
            public string Code { get; private set; }

            public void Poll()
            {
                if (_opening != null) FinishOpening();
                if (_end == null)
                {
                    if (_opening == null && DateTime.UtcNow >= _nextTry) _opening = OpenAsync(_closing.Token);
                    return;
                }
                _end.Poll();
                while (_end.Accept() is RelayLine line) _waiting.Enqueue(line);
                if (!_end.IsForgotten) return;
                _end.Dispose();
                _end = null;
            }

            private void FinishOpening()
            {
                if (!_opening.IsCompleted) return;
                if (_opening.Status == TaskStatus.RanToCompletion) (_end, Code) = _opening.Result;
                else
                {
                    _ = _opening.Exception; // Seen. It is tried again.
                    _nextTry = DateTime.UtcNow.AddSeconds(5);
                }
                _opening = null;
            }

            public bool TryAccept(out IConnection connection)
            {
                connection = _waiting.Count > 0 ? _waiting.Dequeue() : null;
                return connection != null;
            }

            public void Dispose()
            {
                _closing.Cancel();
                _end?.Dispose();
                _end = null;
            }
        }
    }
}

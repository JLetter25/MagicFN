using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

// The shared limiter has to outlive a Play session, or restarting Play would cut a lockout short.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Services
{
    /// <summary>
    /// Runs requests one at a time with a minimum gap between them, and can hold all of them back after
    /// the server says to slow down.
    /// </summary>
    public sealed class RequestRateLimiter
    {
        /// <summary>
        /// The one limiter for api.scryfall.com. It is shared by the whole process because Scryfall counts
        /// requests per machine, not per client object.
        /// </summary>
        public static readonly RequestRateLimiter Scryfall = new RequestRateLimiter(TimeSpan.FromMilliseconds(500));

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly TimeSpan _interval;
        private readonly Func<TimeSpan> _clock;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;
        private TimeSpan _nextAllowed = TimeSpan.Zero;

        /// <param name="interval">The shortest time from the end of one request to the start of the next.</param>
        /// <param name="clock">Test hook: a clock that only moves forward.</param>
        /// <param name="delay">Test hook: how to wait.</param>
        public RequestRateLimiter(TimeSpan interval, Func<TimeSpan> clock = null,
            Func<TimeSpan, CancellationToken, Task> delay = null)
        {
            _interval = interval;
            var stopwatch = Stopwatch.StartNew();
            _clock = clock ?? (() => stopwatch.Elapsed);
            _delay = delay ?? Task.Delay;
        }

        /// <param name="request">
        /// Sends the request. It returns its result and how long to hold back later requests, which is
        /// <see cref="TimeSpan.Zero"/> unless the server asked for a pause.
        /// </param>
        /// <param name="onWait">Called with the time left before a wait begins.</param>
        /// <param name="cancellationToken">Cancels waiting as well as the request.</param>
        public async Task<T> RunAsync<T>(Func<Task<(T Result, TimeSpan Lockout)>> request, Action<TimeSpan> onWait,
            CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var wait = _nextAllowed - _clock();
                if (wait > TimeSpan.Zero)
                {
                    onWait?.Invoke(wait);
                    await _delay(wait, cancellationToken).ConfigureAwait(false);
                }

                var pause = _interval;
                try
                {
                    var (result, lockout) = await request().ConfigureAwait(false);
                    if (lockout > pause) pause = lockout;
                    return result;
                }
                finally
                {
                    _nextAllowed = _clock() + pause;
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}

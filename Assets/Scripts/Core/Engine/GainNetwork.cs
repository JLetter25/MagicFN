using System;
using System.Collections.Generic;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Shares out places so that the gain is as large as possible, for example who attacks whom when only two creatures can attack somebody. Units go
    /// from <see cref="Start"/> to <see cref="End"/> over ways that only so many can take. Each takes the best route that is left, and may send back others
    /// that went before. That is the method of successive shortest paths, so nothing else has a larger gain.
    /// </summary>
    internal sealed class GainNetwork
    {
        public const int Start = 0;
        public const int End = 1;

        private readonly List<Way> _ways = new List<Way>();
        private int _points = 2;

        public int AddPoint() => _points++;

        /// <param name="most">How many units can take this way.</param>
        /// <param name="gain">What each of them brings, which may be less than nothing.</param>
        /// <returns>How many have taken it in the end.</returns>
        public Func<int> AddWay(int from, int to, int most, long gain = 0)
        {
            var (way, back) = (new Way(from, to, gain) { Left = most }, new Way(to, from, -gain));
            (way.Back, back.Back) = (back, way);
            _ways.Add(way);
            _ways.Add(back);
            return () => back.Left;
        }

        /// <param name="atLeast">So many units go even when the last of them bring nothing.</param>
        public void Solve(int atLeast = 0)
        {
            for (var sent = 0; FindBestRoute(out var gain) is List<Way> route && (gain > 0 || sent < atLeast);)
            {
                var count = gain > 0 ? int.MaxValue : atLeast - sent;
                foreach (var way in route) count = Math.Min(count, way.Left);
                foreach (var way in route)
                {
                    way.Left -= count;
                    way.Back.Left += count;
                }
                sent += count;
            }
        }

        private List<Way> FindBestRoute(out long gain)
        {
            var gains = new long?[_points];
            var last = new Way[_points];
            gains[Start] = 0;
            for (var isChanged = true; isChanged;)
            {
                isChanged = false;
                foreach (var way in _ways)
                {
                    if (way.Left == 0 || !(gains[way.From] + way.Gain is long found) || found <= gains[way.To]) continue;
                    (gains[way.To], last[way.To], isChanged) = (found, way, true);
                }
            }
            gain = gains[End] ?? 0;
            if (gains[End] == null) return null;
            var route = new List<Way>();
            for (var point = End; point != Start; point = last[point].From) route.Add(last[point]);
            return route;
        }

        private sealed class Way
        {
            public Way(int from, int to, long gain) => (From, To, Gain) = (from, to, gain);

            public int From { get; }
            public int To { get; }
            public long Gain { get; }
            public int Left { get; set; }

            /// <summary>For units that are sent back.</summary>
            public Way Back { get; set; }
        }
    }
}

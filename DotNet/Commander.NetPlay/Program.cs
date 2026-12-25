using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Network;
using Commander.Table3D;
using Commander.Tests;

namespace Commander.NetPlay
{
    /// <summary>
    /// Plays complete online games between separate programs on this computer, with real connections. Every player acts at
    /// random. Without arguments it starts a host, three guests and a bad line, breaks things while they play, and checks
    /// that everybody saw the same end.
    /// </summary>
    /// <remarks>
    /// dotnet run --project DotNet/Commander.NetPlay [seed]
    /// host PORT SEED GUESTS, join ADDRESS NAME KEY DECK, and line PORT TO DELAY CUT are the parts that it starts.
    /// </remarks>
    internal static class Program
    {
        /// <summary>The clocks of all players run this much faster, so that a game does not take an hour.</summary>
        private const float Speed = 6;
        private const int FrameMilliseconds = 10;
        private const int HostPort = 47700;
        private const int LinePort = 47701;
        private static readonly TimeSpan LongestGame = TimeSpan.FromMinutes(6);

        private static readonly Dictionary<string, CardDefinition> Cards = Enumerable.Range(0, 4).Select(i => MockDecks.CreateSeat(i, ""))
            .SelectMany(s => s.Commanders.Concat(s.Library)).GroupBy(c => CardEntry.NameKey(c.Name)).ToDictionary(g => g.Key, g => g.First());

        private static async Task<int> Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            switch (args.FirstOrDefault())
            {
                case "host": return Host(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
                case "join": return Join(args[1], args[2], args[3], int.Parse(args[4]));
                case "line":
                    await BadLine.Run(int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]));
                    return 0;
                default: return PlayAll(args.Length > 0 ? int.Parse(args[0]) : 1);
            }
        }

        // ---------------------------------------------------------------- One player

        private static int Host(int port, int seed, int guests)
        {
            var setup = new GameSetup();
            ChooseDeck(setup, 0);
            using var online = new OnlinePlay(setup, "test", (deck, _) => Task.FromResult(FindCards(deck)));
            online.Host(new TcpService(port), "Host");
            var clicker = new TableClicker(seed);
            var hasStarted = false;
            return Run(online, clicker, () =>
            {
                if (hasStarted || setup.Guests.Count < guests || !setup.CanStart) return;
                hasStarted = online.StartGame(seed, new Dictionary<string, CardDefinition>(), new TablePace());
                if (hasStarted) Console.WriteLine("STARTED");
            });
        }

        private static int Join(string address, string name, string key, int deck)
        {
            var setup = new GameSetup();
            ChooseDeck(setup, deck);
            using var online = new OnlinePlay(setup, "test", (_, __) => throw new InvalidOperationException("Only the host looks up cards."));
            var service = new TcpService();
            online.Join(service, address, name, key, 3);
            return Run(online, new TableClicker(deck * 100), () => { });
        }

        /// <summary>Plays until the game is over, and then says how it ended.</summary>
        private static int Run(OnlinePlay online, TableClicker clicker, Action each)
        {
            var clock = Stopwatch.StartNew();
            var last = clock.Elapsed;
            var endedAt = TimeSpan.Zero;
            var problem = "";
            var wasLost = false;
            while (clock.Elapsed < LongestGame)
            {
                Thread.Sleep(FrameMilliseconds);
                var now = clock.Elapsed;
                var seconds = (float)Math.Min(0.1 * Speed, (now - last).TotalSeconds * Speed);
                last = now;
                online.Tick(seconds, seconds);
                each();
                while (online.TakeNotice() is string notice) Console.WriteLine("NOTICE " + notice);
                var isLost = online.IsGuest && online.IsReady && online.Status.StartsWith("The connection is lost", StringComparison.Ordinal);
                if (isLost != wasLost) Console.WriteLine(isLost ? "LOST" : "BACK");
                wasLost = isLost;
                if (online.Problem != null)
                {
                    problem = online.Problem;
                    break;
                }
                if (online.Table == null) continue;
                if (online.IsGameRunning)
                {
                    if (!online.Table.IsOver) clicker.Act(online.Table);
                    continue;
                }
                if (endedAt == TimeSpan.Zero)
                {
                    endedAt = now;
                    var seats = online.Table.GetView().Seats.OrderBy(s => s.Name, StringComparer.Ordinal);
                    Console.WriteLine("RESULT " + string.Join("; ", seats.Select(s => $"{s.Name} {(s.HasLost ? "lost" : "won")} at {s.Life}")));
                }
                // The host stays a while for those who have the slowest line.
                if (now - endedAt > TimeSpan.FromSeconds(online.IsHost ? 12 : 1)) break;
            }
            Console.WriteLine($"DONE {clicker.Decisions} decisions. {problem}");
            return endedAt == TimeSpan.Zero ? 1 : 0;
        }

        private static void ChooseDeck(GameSetup setup, int number)
        {
            var seat = MockDecks.CreateSeat(number, "");
            var deck = new DeckList { Name = "Deck " + number, SourceId = "mock-" + number };
            deck.Commanders.AddRange(seat.Commanders.Select(c => new CardEntry { Name = c.Name }));
            deck.Mainboard.AddRange(seat.Library.GroupBy(c => c.Name).Select(g => new CardEntry { Name = g.Key, Quantity = g.Count() }));
            setup.Choose(deck, FindCards(deck));
        }

        private static IReadOnlyDictionary<string, CardDefinition> FindCards(DeckList deck) =>
            deck.AllEntries.Where(e => Cards.ContainsKey(e.LookupKey)).GroupBy(e => e.LookupKey).ToDictionary(g => g.Key, g => Cards[g.Key]);

        // ---------------------------------------------------------------- Everybody

        private static int PlayAll(int seed)
        {
            var programs = new List<Player>();
            try
            {
                var host = Start(programs, "Host", "host", HostPort, seed, 3);
                Thread.Sleep(500);
                // 150 ms each way, and cut every 8 seconds.
                Start(programs, "Line", "line", LinePort, HostPort, 150, 8000);
                Thread.Sleep(500);
                var good = Start(programs, "Good", "join", $"127.0.0.1:{HostPort}", "Good", GuestSession.CreateKey(), 1);
                var slow = Start(programs, "Slow", "join", $"127.0.0.1:{LinePort}", "Slow", GuestSession.CreateKey(), 2);
                var key = GuestSession.CreateKey();
                var crashing = Start(programs, "Crash", "join", $"127.0.0.1:{HostPort}", "Crash", key, 3);
                if (!host.WaitFor(l => l == "STARTED", 30)) return Fail("The game did not start.");
                Thread.Sleep(2500);
                Console.WriteLine("Crash is killed, and comes back after two seconds.");
                crashing.Kill();
                Thread.Sleep(2000);
                crashing = Start(programs, "Crash", "join", $"127.0.0.1:{HostPort}", "Crash", key, 3);

                var players = new[] { host, good, slow, crashing };
                foreach (var player in players)
                {
                    if (!player.WaitFor(l => l.StartsWith("DONE", StringComparison.Ordinal), LongestGame.TotalSeconds)) return Fail($"{player.Name} did not finish.");
                }
                var results = players.Select(p => p.Lines.FirstOrDefault(l => l.StartsWith("RESULT", StringComparison.Ordinal))).ToList();
                if (results.Any(r => r == null) || results.Distinct().Count() != 1) return Fail("Not everybody saw the same end.");
                if (!host.Lines.Contains("NOTICE Crash is back.")) return Fail("The one who crashed did not come back.");
                if (!slow.Lines.Contains("BACK")) return Fail("The bad line was never cut, so this proves too little.");
                Console.WriteLine($"All four programs saw the same end. The bad line was cut {slow.Lines.Count(l => l == "LOST")} times.");
                return 0;
            }
            finally
            {
                foreach (var program in programs) program.Kill();
            }
        }

        private static int Fail(string reason)
        {
            Console.WriteLine("FAILED: " + reason);
            return 1;
        }

        private static Player Start(List<Player> programs, string name, params object[] arguments)
        {
            var player = new Player(name, arguments.Select(a => a.ToString()));
            programs.Add(player);
            return player;
        }

        /// <summary>One of the programs, with everything it has said.</summary>
        private sealed class Player
        {
            private readonly Process _process;
            private readonly List<string> _lines = new List<string>();

            public Player(string name, IEnumerable<string> arguments)
            {
                Name = name;
                var start = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, UseShellExecute = false };
                foreach (var argument in arguments) start.ArgumentList.Add(argument);
                _process = new Process { StartInfo = start };
                _process.OutputDataReceived += (_, e) =>
                {
                    if (e.Data == null) return;
                    lock (_lines) _lines.Add(e.Data);
                    Console.WriteLine($"{name}: {e.Data}");
                };
                _process.Start();
                _process.BeginOutputReadLine();
            }

            public string Name { get; }

            public IReadOnlyList<string> Lines
            {
                get
                {
                    lock (_lines) return _lines.ToList();
                }
            }

            public bool WaitFor(Func<string, bool> isWanted, double seconds)
            {
                for (var waited = 0.0; waited < seconds; waited += 0.05)
                {
                    if (Lines.Any(isWanted)) return true;
                    Thread.Sleep(50);
                }
                return false;
            }

            public void Kill()
            {
                if (!_process.HasExited) _process.Kill();
            }
        }
    }
}

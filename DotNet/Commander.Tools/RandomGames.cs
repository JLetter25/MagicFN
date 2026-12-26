using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Tests;

namespace Commander.Tools
{
    /// <summary>
    /// Games in which everybody does random legal things with real cards that count as Full. That a line was understood does
    /// not mean that it works in play, and here crashes and impossible situations show up.
    /// </summary>
    internal static class RandomGames
    {
        private const int ActionsPerGame = 2500;
        private const int CardsPerDeck = 60;

        /// <summary>Makes all colors at once, so that most cards can be cast early in the game.</summary>
        private static readonly CardDefinition Land = MockDecks.Card("Test Land", "", "Land", "{T}: Add {W}{U}{B}{R}{G}.");

        /// <param name="games">How many.</param>
        /// <param name="firstSeed">The same seed and cards always give the same game.</param>
        /// <param name="count">How many of the most played cards to choose from.</param>
        /// <param name="namesPath">A file with one card name per line. Half of each deck is then made of these.</param>
        public static int Play(int games, int firstSeed, int count, string namesPath)
        {
            var popular = PopularCards.Get(count);
            var full = new bool[popular.Count];
            Parallel.For(0, popular.Count, i => full[i] = DeckCoverageReport.Create("", new[] { popular[i] }).Cards[0].Level == CoverageLevel.Full);
            var pool = popular.Where((card, i) => full[i] && !card.TypeLine.Contains("Basic Land")).ToArray();
            var names = namesPath == null ? null : new HashSet<string>(File.ReadLines(namesPath).Select(l => l.Trim()));
            var special = names == null ? pool : pool.Where(c => names.Contains(c.Name)).ToArray();
            if (special.Length == 0) throw new ArgumentException("None of these cards is Full.");

            var problems = new ConcurrentBag<(int Seed, string Text)>();
            var resolved = new ConcurrentDictionary<string, int>();
            var (finished, loops) = (0, 0);
            Parallel.For(firstSeed, firstSeed + games, seed =>
            {
                var engine = Create(seed, pool, special);
                var isStopped = false;
                engine.EventRaised += e =>
                {
                    if (e is StackResolved done && done.Item.Kind == StackItemKind.Spell) resolved.AddOrUpdate(engine.State.GetCard(done.Item.SourceCardId).Definition.Name, 1, (_, n) => n + 1);
                    if (!(e is LoopGuardTripped)) return;
                    isStopped = true;
                    System.Threading.Interlocked.Increment(ref loops);
                };
                var problem = Run(engine, seed, () => isStopped);
                if (problem != null) problems.Add((seed, problem));
                if (engine.State.IsGameOver) System.Threading.Interlocked.Increment(ref finished);
            });

            Console.WriteLine($"{games} games, {finished} of them to the end, {loops} stopped by the loop guard, {problems.Count} with a problem.");
            Console.WriteLine($"{special.Count(c => resolved.ContainsKey(c.Name)):N0} of {special.Length:N0} cards were cast and resolved. {special.Count(c => c.TypeLine.Contains("Land")):N0} have a land side.");
            if (names != null) Console.WriteLine("Never cast: " + string.Join(", ", special.Where(c => !resolved.ContainsKey(c.Name)).Select(c => c.Name)));
            foreach (var group in problems.GroupBy(p => p.Text.Split('\n')[0]).OrderByDescending(g => g.Count()).Take(25))
            {
                var first = group.OrderBy(p => p.Seed).First();
                Console.WriteLine($"\n=== {group.Count()} times, first with seed {first.Seed}: {first.Text}");
            }
            return problems.IsEmpty ? 0 : 1;
        }

        private static GameEngine Create(int seed, CardDefinition[] pool, CardDefinition[] special)
        {
            var random = new Random(seed);
            var commanders = pool.Where(c => c.FrontTypeLine.Contains("Legendary") && c.FrontTypeLine.Contains("Creature")).ToArray();
            var seats = Enumerable.Range(0, 2 + seed % 3).Select(i => new PlayerSeat("P" + i, new[] { commanders[random.Next(commanders.Length)] },
                Enumerable.Range(0, CardsPerDeck).Select(n => n % 2 == 0 ? special[random.Next(special.Length)] : pool[random.Next(pool.Length)]).Concat(Enumerable.Repeat(Land, 100 - 1 - CardsPerDeck)))).ToList();
            return new GameEngine(seed, seats, new GameOptions { HoldsMoves = Watch.HoldsMoves });
        }

        /// <param name="engine">The game.</param>
        /// <param name="seed">For the choices.</param>
        /// <param name="isStopped">Whether the loop guard has ended the game.</param>
        /// <returns>What went wrong, or null.</returns>
        private static string Run(GameEngine engine, int seed, Func<bool> isStopped)
        {
            var random = new Random(seed);
            GameAction action = null;
            var number = 0;
            string Describe(string problem) => $"{problem}\n{action}, action {number}, turn {engine.State.TurnNumber}, {engine.State.Step}. The end of the log:\n{string.Join("\n", engine.Log.Skip(engine.Log.Count - 12))}";
            try
            {
                engine.Start();
                for (; number < ActionsPerGame && !engine.State.IsGameOver; number++)
                {
                    action = Choose(engine.State, random);
                    if (action == null) return Describe($"Nobody can continue: {engine.State.Decision}");
                    var result = engine.SubmitAction(action);
                    if (result.Error != null) return Describe($"{action.GetType().Name} was offered but refused: {result.Error}");
                    if (GameChecks.FindProblem(engine.State, isStopped()) is string problem) return Describe(problem);
                }
                return null;
            }
            catch (Exception e)
            {
                return Describe($"{e.GetType().Name}: {e.Message.Split('\n')[0]} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Commander."))?.Trim()}") + "\n" + e.StackTrace;
            }
        }

        private static GameAction Choose(GameState state, Random random)
        {
            var playerId = state.DecisionPlayerId;
            var plays = LegalActionGenerator.GetPlays(state, playerId);
            // Everybody may be asked to help pay for a spell with assist.
            var others = state.LivingPlayers.Select(p => p.PlayerId).Where(id => id != playerId).ToList();
            plays = plays.Concat(LegalActionGenerator.GetPlaysWithHelp(state, playerId, others)).ToList();
            foreach (var spell in plays.OfType<CastSpell>()) spell.Assistants = others;
            if (plays.Count > 0 && random.Next(100) < 50) return plays[random.Next(plays.Count)];
            if (state.Decision == DecisionType.Priority && random.Next(100) < 10)
            {
                var byHand = LegalActionGenerator.GetPlaysByHand(state, playerId);
                if (byHand.Count > 0) return byHand[random.Next(byHand.Count)].Play;
            }
            if (state.Decision == DecisionType.Priority && random.Next(100) < 97) return new PassPriority(playerId);
            var actions = LegalActionGenerator.GetLegalActions(state, playerId).Where(a => !(a is Concede)).ToList();
            var action = actions.Count == 0 ? null : actions[random.Next(actions.Count)];
            if (action is DeclareAttackers attack) attack.PaysByHand = random.Next(2) == 0;
            if (action is DeclareBlockers block) block.PaysByHand = random.Next(2) == 0;
            return action;
        }
    }
}

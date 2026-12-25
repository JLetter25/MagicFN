using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Services;
using Commander.Tests;

namespace Commander.Tools
{
    /// <summary>Whole games between bots with the practice decks, to see that every one of them ends and which decks win.</summary>
    internal static class BotGames
    {
        private const int MaximumTurns = 400;

        public static int Play(int games, int firstSeed)
        {
            var decks = PracticeDecks.CreateAll();
            var cards = FindCards(decks.SelectMany(d => d.AllEntries));
            var results = new ConcurrentBag<(int Seed, int Rounds, string Winner, string Problem)>();
            Parallel.For(firstSeed, firstSeed + games, seed => results.Add(PlayOne(seed, decks, cards)));

            var problems = results.Where(r => r.Problem != null).OrderBy(r => r.Seed).ToList();
            Console.WriteLine($"{games} games, {problems.Count} with a problem, {results.Average(r => r.Rounds):0.0} rounds on average, {results.Max(r => r.Rounds)} at most.");
            foreach (var deck in results.Where(r => r.Winner != null).GroupBy(r => r.Winner).OrderByDescending(g => g.Count())) Console.WriteLine($"{deck.Count(),5} won by {deck.Key}");
            foreach (var problem in problems.Take(10)) Console.WriteLine($"Seed {problem.Seed}: {problem.Problem}");
            return problems.Count == 0 ? 0 : 1;
        }

        private static (int, int, string, string) PlayOne(int seed, IReadOnlyList<DeckList> decks, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            var random = new Random(seed);
            var players = 2 + seed % 3;
            var seats = Enumerable.Range(0, players).Select(_ => decks[random.Next(decks.Count)]).Select((d, i) => PlayerSeat.FromDeck($"{d.Name} ({i + 1})", d, cards)).ToList();
            var engine = new GameEngine(seed, seats, new GameOptions { AutoAssignDamage = true });
            var bots = Enumerable.Range(0, players).Select(i => new BasicBot(i)).ToList();
            int Rounds() => (engine.State.TurnNumber + players - 1) / players;
            try
            {
                engine.Start();
                while (!engine.State.IsGameOver && engine.State.TurnNumber <= MaximumTurns)
                {
                    var action = bots[engine.State.DecisionPlayerId].Choose(engine.State);
                    var result = engine.SubmitAction(action);
                    if (result.Error != null) return (seed, Rounds(), null, $"A bot tried {action}: {result.Error}");
                    if (GameChecks.FindProblem(engine.State) is string problem) return (seed, Rounds(), null, problem);
                }
            }
            catch (Exception e)
            {
                return (seed, Rounds(), null, e.ToString());
            }
            if (!engine.State.IsGameOver) return (seed, Rounds(), null, "The game does not end.");
            var winner = engine.State.WinnerId is int id ? seats[id].Name.Split(" (")[0] : null;
            return (seed, Rounds(), winner, engine.Log.FirstOrDefault(l => l.StartsWith("Loop guard")));
        }

        internal static IReadOnlyDictionary<string, CardDefinition> FindCards(IEnumerable<CardEntry> entries)
        {
            var cache = new ScryfallDiskCache(Path.Combine(PopularCards.Folder, "decks"), TimeSpan.FromDays(3650));
            using (var http = ServiceHttp.CreateClient())
            {
                var result = new ScryfallClient(http, cache).ResolveAsync(entries).GetAwaiter().GetResult();
                if (result.Unresolved.Count > 0) throw new InvalidOperationException("No card data for " + string.Join(", ", result.Unresolved));
                return result.Cards;
            }
        }
    }
}

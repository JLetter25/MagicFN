using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Tools
{
    /// <summary>
    /// Commands for checking the engine with real cards. They need the internet the first time, for the official card data.
    /// <code>
    /// dotnet run -c Release --project DotNet/Commander.Tools -- coverage 1050 2000 3500
    /// dotnet run -c Release --project DotNet/Commander.Tools -- lines 3500 [out.txt]
    /// dotnet run -c Release --project DotNet/Commander.Tools -- why 3500 [out.txt]
    /// dotnet run -c Release --project DotNet/Commander.Tools -- ignored [cards] [out.txt]
    /// dotnet run -c Release --project DotNet/Commander.Tools -- explain [cards] [skip] [names]
    /// dotnet run -c Release --project DotNet/Commander.Tools -- watch [cards] [skip] [names], watch more [cards] [skip] [names], or watch decks
    /// dotnet run -c Release --project DotNet/Commander.Tools -- play [games] [first seed] [cards] [file with names]
    /// dotnet run -c Release --project DotNet/Commander.Tools -- bots [games] [first seed]
    /// </code>
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var rest = args.Skip(1).ToList();
            int Number(int index, int otherwise) => index < rest.Count ? int.Parse(rest[index]) : otherwise;
            switch (args.FirstOrDefault())
            {
                case "coverage": return Coverage.Print(rest.Count == 0 ? new List<int> { 1050, 2000, 3500 } : rest.Select(int.Parse).ToList());
                case "lines": return Coverage.WriteLines(Number(0, 3500), rest.ElementAtOrDefault(1));
                case "why": return Why.Write(Number(0, 3500), rest.ElementAtOrDefault(1));
                case "ignored": return IgnoredWords.Print(Number(0, 1050), rest.ElementAtOrDefault(1));
                case "explain": return IgnoredWords.Explain(Number(0, 3500), Number(1, 0), rest.Skip(2).ToList());
                case "watch" when rest.FirstOrDefault() == "decks": return Watch.PrintDecks();
                case "watch" when rest.FirstOrDefault() == "more": return Watch.PrintMore(Number(1, 3500), Number(2, 0), rest.Skip(3).ToList());
                case "watch": return Watch.Print(Number(0, 3500), Number(1, 0), rest.Skip(2).ToList());
                case "play": return RandomGames.Play(Number(0, 200), Number(1, 1), Number(2, 3500), rest.ElementAtOrDefault(3));
                case "bots": return BotGames.Play(Number(0, 100), Number(1, 1));
                default:
                    Console.WriteLine("Use: coverage [numbers of cards] | lines [cards] [file] | why [cards] [file] | ignored [cards] [file] | explain [cards] [skip] [names] | watch [cards] [skip] [names] | watch more [cards] [skip] [names] | watch decks | play [games] [first seed] [cards] [file with names] | bots [games] [first seed]");
                    return 2;
            }
        }
    }
}

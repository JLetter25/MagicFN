using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Commander.Core.Models;
using Commander.Services;
using Newtonsoft.Json.Linq;

namespace Commander.Tools
{
    /// <summary>The most played Commander cards, in the order of EDHREC, from Scryfall. They are kept in a folder that is not in Git.</summary>
    internal static class PopularCards
    {
        public const int PageSize = 175;

        public static readonly string Folder = FindFolder();

        /// <summary>Delete the folder "data" to fetch the list again.</summary>
        public static List<CardDefinition> Get(int count)
        {
            var cards = new List<CardDefinition>();
            using (var http = ServiceHttp.CreateClient())
            {
                for (var page = 1; cards.Count < count; page++)
                {
                    var data = JObject.Parse(GetPage(http, page));
                    cards.AddRange(data["data"].OfType<JObject>().Select(ScryfallCardParser.Parse));
                    if (!data.Value<bool>("has_more")) break;
                }
            }
            return cards.Take(count).ToList();
        }

        private static string GetPage(HttpClient http, int page)
        {
            var path = Path.Combine(Folder, $"popular-{page}.json");
            if (File.Exists(path)) return File.ReadAllText(path);
            Directory.CreateDirectory(Folder);
            Console.Error.WriteLine($"Fetching page {page} from Scryfall...");
            var url = $"{ScryfallClient.BaseUrl}/cards/search?q=format%3Acommander&order=edhrec&page={page}";
            var text = RequestRateLimiter.Scryfall.RunAsync(async () =>
            {
                using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, url, "application/json"))
                using (var response = await ServiceHttp.SendAsync(http, request, CancellationToken.None))
                {
                    response.EnsureSuccessStatusCode();
                    return (await response.Content.ReadAsStringAsync(), TimeSpan.Zero);
                }
            }, null, CancellationToken.None).GetAwaiter().GetResult();
            File.WriteAllText(path, text);
            return text;
        }

        private static string FindFolder()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "Commander.Tools.csproj"))) folder = folder.Parent;
            return Path.Combine(folder?.FullName ?? Directory.GetCurrentDirectory(), "data");
        }
    }
}

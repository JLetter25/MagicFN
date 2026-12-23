using System;
using System.IO;
using System.Net.Http;
using Commander.Services;
using UnityEngine;

namespace Commander.Client
{
    /// <summary>The deck and card services with their caches in Unity's data folder.</summary>
    internal sealed class DeckServices : IDisposable
    {
        private readonly HttpClient _http = ServiceHttp.CreateClient();

        public DeckServices()
        {
            var cards = new ScryfallDiskCache(Path.Combine(Application.persistentDataPath, "ScryfallCache"));
            var decks = new DeckDiskCache(Path.Combine(Application.persistentDataPath, "DeckCache"));
            Importer = new ArchidektImporter(_http, decks, Debug.LogWarning);
            Scryfall = new ScryfallClient(_http, cards, log: Debug.LogWarning);
        }

        public ArchidektImporter Importer { get; }
        public ScryfallClient Scryfall { get; }

        public void Dispose() => _http.Dispose();
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Commander.Services
{
    /// <summary>What came back from looking up a deck's cards.</summary>
    public sealed class CardResolveResult
    {
        /// <summary>Found cards, keyed by <see cref="CardEntry.LookupKey"/>.</summary>
        public Dictionary<string, CardDefinition> Cards { get; } = new Dictionary<string, CardDefinition>();

        public List<CardEntry> Unresolved { get; } = new List<CardEntry>();
        public List<string> Warnings { get; } = new List<string>();
        public int FromCache { get; internal set; }
        public int FromNetwork { get; internal set; }
    }

    /// <summary>Looks up card data and card images on Scryfall, keeping both in a disk cache.</summary>
    public sealed class ScryfallClient
    {
        public const string BaseUrl = "https://api.scryfall.com";
        public const int MaxIdentifiersPerRequest = 75;

        private const string AcceptHeader = "application/json;q=0.9,*/*;q=0.8";
        private const int MaxRetriesAfterLockout = 1;
        private static readonly TimeSpan RateLimitLockout = TimeSpan.FromSeconds(30);

        private readonly HttpClient _http;
        private readonly ScryfallDiskCache _cache;
        private readonly RequestRateLimiter _limiter;
        private readonly Action<string> _log;

        /// <param name="http">Shared HTTP client. The caller owns and disposes it.</param>
        /// <param name="cache">Where card data and images are kept.</param>
        /// <param name="limiter">Leave out to use the shared limiter; tests pass their own.</param>
        /// <param name="log">Receives diagnostic messages, possibly on a background thread.</param>
        public ScryfallClient(HttpClient http, ScryfallDiskCache cache, RequestRateLimiter limiter = null,
            Action<string> log = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _limiter = limiter ?? RequestRateLimiter.Scryfall;
            _log = log ?? (_ => { });
        }

        /// <summary>Looks up every entry, using the cache first and then as few requests as possible.</summary>
        /// <remarks>
        /// If Scryfall cannot be reached, expired cache entries are used and a warning is added.
        /// </remarks>
        /// <exception cref="ServiceException">Scryfall failed and not a single card could be resolved.</exception>
        public Task<CardResolveResult> ResolveAsync(IEnumerable<CardEntry> entries, IProgress<string> progress = null,
            CancellationToken cancellationToken = default)
        {
            var snapshot = entries.ToList();
            // Reading a hundred cache files would stutter if it ran on Unity's main thread.
            return Task.Run(() => ResolveCoreAsync(snapshot, progress, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Looks up the tokens that these cards can make, using the cache first. What cannot be found is left out, because a game
        /// can be played without pictures of its tokens.
        /// </summary>
        public Task<IReadOnlyList<CardDefinition>> ResolveTokensAsync(IEnumerable<CardDefinition> cards, CancellationToken cancellationToken = default)
        {
            var ids = cards.SelectMany(c => c.TokenIds).Distinct().ToList();
            return Task.Run(() => ResolveTokensCoreAsync(ids, cancellationToken), cancellationToken);
        }

        private async Task<IReadOnlyList<CardDefinition>> ResolveTokensCoreAsync(List<string> ids, CancellationToken cancellationToken)
        {
            var tokens = new Dictionary<string, CardDefinition>();
            var pending = new List<string>();
            foreach (var id in ids)
            {
                var isFresh = false;
                if (_cache.TryReadCard(TokenKey(id), out var json, out isFresh)) tokens[id] = ScryfallCardParser.Parse(json);
                if (!isFresh) pending.Add(id);
            }
            try
            {
                for (var start = 0; start < pending.Count; start += MaxIdentifiersPerRequest)
                {
                    var identifiers = pending.Skip(start).Take(MaxIdentifiersPerRequest).Select(id => new JObject { ["id"] = id });
                    var body = new JObject { ["identifiers"] = new JArray(identifiers) }.ToString(Formatting.None);
                    var response = await PostAsync("/cards/collection", body, null, cancellationToken).ConfigureAwait(false);
                    foreach (var json in (response["data"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    {
                        var token = ScryfallCardParser.Parse(json);
                        tokens[token.Id] = token;
                        TryCache(TokenKey(token.Id), json);
                    }
                }
            }
            catch (ServiceException e)
            {
                _log("The tokens could not be looked up: " + e.Message);
            }
            return tokens.Values.ToList();
        }

        private static string TokenKey(string id) => "token:" + id;

        /// <summary>
        /// Downloads the full image of one side of a card, unless it is already on disk.
        /// The image is stored exactly as Scryfall serves it, artist and copyright line included.
        /// </summary>
        /// <returns>The path of the PNG or JPG file, or null when Scryfall has no image for that side.</returns>
        public Task<string> GetCardImageAsync(CardDefinition card, int faceIndex = 0, CancellationToken cancellationToken = default) =>
            DownloadImageAsync(card.GetImageUris(faceIndex)?.BestFullCard, card, cancellationToken);

        /// <summary>
        /// Downloads the art of a card without its frame, unless it is already on disk. Whoever shows it must name the artist,
        /// see <see cref="CardDefinition.Artist"/>, or show the full card as well.
        /// </summary>
        public Task<string> GetArtAsync(CardDefinition card, CancellationToken cancellationToken = default) =>
            DownloadImageAsync(card.GetImageUris()?.ArtCrop, card, cancellationToken);

        private async Task<string> DownloadImageAsync(string url, CardDefinition card, CancellationToken cancellationToken)
        {
            if (url == null) return null;

            var uri = new Uri(url);
            if (uri.Scheme != Uri.UriSchemeHttps || !uri.Host.EndsWith(".scryfall.io", StringComparison.OrdinalIgnoreCase))
            {
                throw new ServiceException($"Refusing to download a card image from an unexpected address: {uri.Host}");
            }

            var path = _cache.ImagePath(uri);
            if (File.Exists(path)) return path;

            // Scryfall's image servers have no rate limit, so this does not go through the limiter.
            try
            {
                using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, url, "image/png,image/jpeg,*/*;q=0.8"))
                using (var response = await ServiceHttp.SendAsync(_http, request, cancellationToken).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new ServiceException($"Could not download the image of {card.Name} (HTTP {(int)response.StatusCode}).");
                    }

                    var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (!IsPngOrJpeg(bytes)) throw new ServiceException($"The image of {card.Name} is not a PNG or JPG file.");

                    _cache.WriteImage(path, bytes);
                    return path;
                }
            }
            catch (Exception e) when (IsNetworkFailure(e, cancellationToken))
            {
                throw new ServiceException($"Could not download the image of {card.Name}: {e.Message}", e);
            }
        }

        private async Task<CardResolveResult> ResolveCoreAsync(List<CardEntry> entries, IProgress<string> progress,
            CancellationToken cancellationToken)
        {
            var result = new CardResolveResult();
            var expired = new Dictionary<string, CardDefinition>();
            var pending = new List<CardEntry>();

            foreach (var entry in entries.GroupBy(e => e.LookupKey).Select(g => g.First()))
            {
                if (_cache.TryReadCard(entry.LookupKey, out var json, out var isFresh))
                {
                    var card = ScryfallCardParser.Parse(json);
                    if (isFresh)
                    {
                        result.Cards[entry.LookupKey] = card;
                        result.FromCache++;
                        continue;
                    }
                    expired[entry.LookupKey] = card;
                }
                pending.Add(entry);
            }

            ServiceException failure = null;
            try
            {
                var missed = await FetchAsync(pending, PreferredIdentifier, result, progress, cancellationToken)
                    .ConfigureAwait(false);

                // Entries without a printing were already looked up by name, so asking again is pointless.
                var retryByName = missed.Where(e => e.HasPrinting && !string.IsNullOrWhiteSpace(e.Name)).ToList();
                if (retryByName.Count > 0)
                {
                    _log("Printing not found on Scryfall, trying by name: " +
                         string.Join(", ", retryByName.Select(e => $"{e.Name} [{e.SetCode} {e.CollectorNumber}]")));
                    await FetchAsync(retryByName, NameIdentifier, result, progress, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (ServiceException e)
            {
                failure = e;
                result.Warnings.Add(e.Message);
            }

            var reused = 0;
            foreach (var entry in pending.Where(e => !result.Cards.ContainsKey(e.LookupKey)))
            {
                if (expired.TryGetValue(entry.LookupKey, out var card))
                {
                    result.Cards[entry.LookupKey] = card;
                    result.FromCache++;
                    reused++;
                }
                else
                {
                    result.Unresolved.Add(entry);
                }
            }

            if (reused > 0) result.Warnings.Add($"Used saved data that is over a day old for {reused} card(s).");
            if (failure != null && result.Cards.Count == 0) throw failure;
            return result;
        }

        /// <summary>Requests cards in batches, adds what it finds to the result, and returns the rest.</summary>
        private async Task<List<CardEntry>> FetchAsync(List<CardEntry> entries, Func<CardEntry, JObject> toIdentifier,
            CardResolveResult result, IProgress<string> progress, CancellationToken cancellationToken)
        {
            var missed = new List<CardEntry>();
            for (var start = 0; start < entries.Count; start += MaxIdentifiersPerRequest)
            {
                var batch = entries.Skip(start).Take(MaxIdentifiersPerRequest).ToList();
                progress?.Report($"Asking Scryfall for cards {start + 1}-{start + batch.Count} of {entries.Count}...");

                var identifiers = batch.Select(toIdentifier).GroupBy(id => id.ToString(Formatting.None)).Select(g => g.First());
                var body = new JObject { ["identifiers"] = new JArray(identifiers) }.ToString(Formatting.None);
                var response = await PostAsync("/cards/collection", body, progress, cancellationToken).ConfigureAwait(false);

                if (!(response["data"] is JArray data))
                {
                    throw new ServiceException("Scryfall sent an unexpected reply without a card list.");
                }

                var found = data.OfType<JObject>().Select(json => (Json: json, Card: ScryfallCardParser.Parse(json))).ToList();
                foreach (var entry in batch)
                {
                    // Matched by identity, never by position: Scryfall leaves missing cards out of the list.
                    var match = found.FirstOrDefault(f => IsSamePrinting(entry, f.Card) && IsSameCard(entry, f.Card));
                    if (match.Card == null) match = found.FirstOrDefault(f => IsSameCard(entry, f.Card));
                    if (match.Card == null)
                    {
                        missed.Add(entry);
                        continue;
                    }

                    result.Cards[entry.LookupKey] = match.Card;
                    result.FromNetwork++;
                    TryCache(entry.LookupKey, match.Json);
                }
            }
            return missed;
        }

        private async Task<JObject> PostAsync(string path, string body, IProgress<string> progress,
            CancellationToken cancellationToken)
        {
            void ReportLongWait(TimeSpan wait)
            {
                if (wait > TimeSpan.FromSeconds(2))
                {
                    progress?.Report($"Scryfall asked us to slow down. Waiting {Math.Ceiling(wait.TotalSeconds)} seconds...");
                }
            }

            for (var attempt = 0; attempt <= MaxRetriesAfterLockout; attempt++)
            {
                try
                {
                    var reply = await _limiter.RunAsync(() => SendOnceAsync(path, body, cancellationToken),
                        ReportLongWait, cancellationToken).ConfigureAwait(false);
                    if (reply != null) return reply;
                }
                catch (Exception e) when (IsNetworkFailure(e, cancellationToken))
                {
                    throw new ServiceException($"Could not reach Scryfall: {e.Message}", e);
                }
                catch (JsonException e)
                {
                    throw new ServiceException("Scryfall sent a reply that is not valid JSON.", e);
                }

                _log("Scryfall returned HTTP 429; all requests are paused for the lockout period.");
            }
            throw new ServiceException("Scryfall is limiting our requests. Try again in a minute.");
        }

        /// <summary>Sends one request. A null result means HTTP 429, and comes with the lockout to respect.</summary>
        private async Task<(JObject Result, TimeSpan Lockout)> SendOnceAsync(string path, string body,
            CancellationToken cancellationToken)
        {
            using (var request = ServiceHttp.CreateRequest(HttpMethod.Post, BaseUrl + path, AcceptHeader))
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using (var response = await ServiceHttp.SendAsync(_http, request, cancellationToken).ConfigureAwait(false))
                {
                    if (response.StatusCode == (HttpStatusCode)429)
                    {
                        var requested = response.Headers.RetryAfter?.Delta ?? TimeSpan.Zero;
                        return (null, requested > RateLimitLockout ? requested : RateLimitLockout);
                    }

                    var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        _log($"Scryfall HTTP {(int)response.StatusCode} for {path}: {text}");
                        throw new ServiceException($"Scryfall returned an error (HTTP {(int)response.StatusCode}).");
                    }
                    return (JObject.Parse(text), TimeSpan.Zero);
                }
            }
        }

        private void TryCache(string key, JObject card)
        {
            try
            {
                _cache.WriteCard(key, card);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _log($"Could not save {key} to the card cache: {e.Message}");
            }
        }

        private static JObject PreferredIdentifier(CardEntry entry) => entry.HasPrinting
            ? new JObject { ["set"] = entry.SetCode.ToLowerInvariant(), ["collector_number"] = entry.CollectorNumber }
            : NameIdentifier(entry);

        /// <summary>This endpoint does not accept "Fire // Ice", only the front face name "Fire".</summary>
        private static JObject NameIdentifier(CardEntry entry)
        {
            var separator = entry.Name.IndexOf("//", StringComparison.Ordinal);
            return new JObject { ["name"] = (separator < 0 ? entry.Name : entry.Name.Substring(0, separator)).Trim() };
        }

        private static bool IsSamePrinting(CardEntry entry, CardDefinition card) =>
            string.Equals(entry.SetCode, card.SetCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(entry.CollectorNumber, card.CollectorNumber, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Guards against a deck site and Scryfall numbering a set differently, which would silently swap
        /// one card for another.
        /// </summary>
        private static bool IsSameCard(CardEntry entry, CardDefinition card)
        {
            if (!string.IsNullOrEmpty(entry.OracleId) && entry.OracleId == card.OracleId) return true;
            if (card.HasName(entry.Name)) return true;
            var separator = entry.Name.IndexOf("//", StringComparison.Ordinal);
            return separator > 0 && card.HasName(entry.Name.Substring(0, separator));
        }

        /// <summary>HttpClient reports a timeout as a cancellation, so the caller's own token tells them apart.</summary>
        private static bool IsNetworkFailure(Exception e, CancellationToken cancellationToken) =>
            e is HttpRequestException || e is IOException ||
            (e is OperationCanceledException && !cancellationToken.IsCancellationRequested);

        private static bool IsPngOrJpeg(byte[] bytes) =>
            bytes.Length > 8 &&
            ((bytes[0] == 0x89 && bytes[1] == 'P' && bytes[2] == 'N' && bytes[3] == 'G') ||
             (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF));
    }
}

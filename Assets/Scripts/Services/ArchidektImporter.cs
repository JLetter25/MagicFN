using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Commander.Services
{
    public sealed class ArchidektImportOptions
    {
        /// <summary>
        /// Treat cards in the Sideboard category as part of the deck. Off by default. It is for decks whose
        /// owner keeps real deck cards there.
        /// </summary>
        public bool IncludeSideboard { get; set; }

        /// <summary>Open the copy saved on disk without asking Archidekt.</summary>
        public bool UseSavedCopy { get; set; }
    }

    /// <summary>Imports public decks from archidekt.com.</summary>
    public sealed class ArchidektImporter
    {
        private const string ApiUrl = "https://archidekt.com/api/decks/{0}/";
        private const string CommanderCategory = "Commander";
        private const string SideboardCategory = "Sideboard";

        private static readonly Regex DeckReference = new Regex(
            @"^\s*(?:(?:https?://)?(?:www\.)?archidekt\.com/(?:api/)?decks/)?(?<id>\d+)(?:[/?#].*)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// Not part of the deck, even when the owner left "included in deck" on, which is common for
        /// sideboards. Other categories are not matched by name: many owners have a "Tokens" category for
        /// real cards that make tokens.
        /// </summary>
        private const string CompanionReason = "Companion";
        private static readonly string[] AlwaysExcludedCategories = { "Maybeboard", SideboardCategory };

        private static readonly string[] NonDeckTypes =
        {
            "Token", "Emblem", "Attraction", "Sticker", "Stickers", "Dungeon", "Conspiracy", "Phenomenon",
            "Plane", "Scheme", "Vanguard"
        };

        private static readonly string[] NonDeckLayouts =
        {
            "token", "double_faced_token", "emblem", "art_series", "planar", "scheme", "vanguard"
        };

        private readonly HttpClient _http;
        private readonly DeckDiskCache _cache;
        private readonly Action<string> _log;

        /// <param name="http">Shared HTTP client. The caller owns and disposes it.</param>
        /// <param name="cache">Where downloaded decks are saved. Without it, decks only load online.</param>
        /// <param name="log">Receives diagnostic messages, possibly on a background thread.</param>
        public ArchidektImporter(HttpClient http, DeckDiskCache cache = null, Action<string> log = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _cache = cache;
            _log = log ?? (_ => { });
        }

        /// <summary>Reads the deck ID from a deck link or a bare number.</summary>
        public static bool TryParseDeckId(string input, out string deckId)
        {
            var match = DeckReference.Match(input ?? "");
            deckId = match.Success ? match.Groups["id"].Value : null;
            return match.Success;
        }

        /// <summary>
        /// Downloads a deck and saves a copy. When Archidekt cannot be reached, the saved copy is used and a
        /// warning is added.
        /// </summary>
        /// <exception cref="ServiceException">The link is not usable, or the deck could not be loaded.</exception>
        public async Task<DeckList> ImportAsync(string urlOrId, ArchidektImportOptions options = null,
            CancellationToken cancellationToken = default)
        {
            options = options ?? new ArchidektImportOptions();
            if (!TryParseDeckId(urlOrId, out var deckId))
            {
                throw new ServiceException("Enter an Archidekt deck link such as https://archidekt.com/decks/123456, or just its number.");
            }

            if (options.UseSavedCopy)
            {
                return ReadSavedCopy(deckId, options) ??
                       throw new ServiceException($"There is no saved copy of deck {deckId}. Load it online once first.");
            }

            string text;
            try
            {
                text = await DownloadAsync(deckId, cancellationToken).ConfigureAwait(false);
            }
            catch (UnreachableException e)
            {
                var saved = ReadSavedCopy(deckId, options);
                if (saved == null) throw;
                saved.ImportWarnings.Insert(0, $"{e.Message} Showing the copy saved on {saved.SavedAt:g}.");
                return saved;
            }

            var deck = ParseDeck(text, deckId, options);
            SaveCopy(deckId, text);
            return deck;
        }

        /// <summary>
        /// The decks that were loaded before, the last one first. Nothing is downloaded. A saved copy that cannot be
        /// read is logged and left out.
        /// </summary>
        public IReadOnlyList<DeckList> GetSavedDecks()
        {
            var decks = new List<DeckList>();
            foreach (var deckId in _cache?.GetDeckIds() ?? Array.Empty<string>())
            {
                try
                {
                    var deck = ReadSavedCopy(deckId, new ArchidektImportOptions());
                    if (deck != null) decks.Add(deck);
                }
                catch (ServiceException e)
                {
                    _log($"The saved copy of deck {deckId} cannot be used: {e.Message}");
                }
            }
            return decks;
        }

        /// <returns>False when there is no copy or its file cannot be deleted.</returns>
        public bool RemoveSavedCopy(string deckId) => _cache?.Remove(deckId) == true;

        private async Task<string> DownloadAsync(string deckId, CancellationToken cancellationToken)
        {
            try
            {
                using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, string.Format(ApiUrl, deckId), "application/json"))
                using (var response = await ServiceHttp.SendAsync(_http, request, cancellationToken).ConfigureAwait(false))
                {
                    var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        throw new ServiceException($"Archidekt has no public deck with ID {deckId}. It may be private or deleted.");
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        _log($"Archidekt HTTP {(int)response.StatusCode} for deck {deckId}: {Shorten(text)}");
                        var message = $"Archidekt returned an error (HTTP {(int)response.StatusCode}).";
                        throw (int)response.StatusCode >= 500 ? new UnreachableException(message) : new ServiceException(message);
                    }
                    return text;
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is IOException ||
                                      (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                throw new UnreachableException($"Could not reach Archidekt: {e.Message}", e);
            }
        }

        private DeckList ReadSavedCopy(string deckId, ArchidektImportOptions options)
        {
            if (_cache == null || !_cache.TryRead(deckId, out var text, out var savedAt)) return null;
            var deck = ParseDeck(text, deckId, options);
            deck.SavedAt = savedAt;
            return deck;
        }

        private void SaveCopy(string deckId, string text)
        {
            try
            {
                _cache?.Write(deckId, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                _log($"Could not save a copy of deck {deckId}: {e.Message}");
            }
        }

        private DeckList ParseDeck(string text, string deckId, ArchidektImportOptions options)
        {
            try
            {
                return ParseDeck(JObject.Parse(text), deckId, options.IncludeSideboard);
            }
            catch (JsonException e)
            {
                _log($"Archidekt deck {deckId} is not valid JSON: {Shorten(text)}");
                throw new ServiceException("Archidekt sent a reply that could not be read.", e);
            }
        }

        /// <summary>Converts Archidekt's deck JSON. Public so that tests can use saved replies.</summary>
        public DeckList ParseDeck(JObject json, string deckId, bool includeSideboard = false)
        {
            if (!(json["cards"] is JArray cards))
            {
                _log($"Archidekt deck {deckId} has no 'cards' list. {Describe(json)}");
                throw new ServiceException("Archidekt's deck format has changed: the card list is missing. See the log for details.");
            }

            var deck = new DeckList
            {
                SourceId = deckId,
                SourceUrl = "https://archidekt.com/decks/" + deckId,
                Name = Text(json["name"]) ?? "Archidekt deck " + deckId
            };

            var premierCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { CommanderCategory };
            var excludedCategories = new HashSet<string>(AlwaysExcludedCategories, StringComparer.OrdinalIgnoreCase);
            if (json["categories"] is JArray categories)
            {
                foreach (var category in categories.OfType<JObject>())
                {
                    var name = Text(category["name"]);
                    if (name == null) continue;
                    if (IsFlag(category["isPremier"], true)) premierCategories.Add(name);
                    if (IsFlag(category["includedInDeck"], false)) excludedCategories.Add(name);
                }
            }
            else
            {
                _log($"Archidekt deck {deckId} has no 'categories' list, so only standard category names are recognised. {Describe(json)}");
            }

            if (includeSideboard) excludedCategories.Remove(SideboardCategory);

            // Empty unless the owner left "included in deck" on for a category that is left out by name.
            var countedByArchidekt = (json["categories"] as JArray)?.OfType<JObject>()
                .Where(c => IsFlag(c["includedInDeck"], true)).Select(c => Text(c["name"]))
                .Where(name => AlwaysExcludedCategories.Contains(name, StringComparer.OrdinalIgnoreCase)).ToList()
                ?? new List<string>();

            var unreadable = 0;
            foreach (var item in cards)
            {
                var entry = ParseEntry(item as JObject);
                if (entry == null)
                {
                    // One full sample is enough to see what changed.
                    if (unreadable++ == 0) _log($"Archidekt card without a name or quantity in deck {deckId}. {Describe(json, item)}");
                    continue;
                }

                var reason = GetExclusionReason((JObject)item, entry, excludedCategories);
                if (reason != null) deck.Excluded.Add(new ExcludedCard(entry, reason));
                if (reason == CompanionReason) deck.Companion = deck.Companion ?? new CardEntry { Name = entry.Name, SetCode = entry.SetCode, CollectorNumber = entry.CollectorNumber, OracleId = entry.OracleId };
                if (reason != null) continue;
                if (entry.Categories.Any(premierCategories.Contains)) deck.Commanders.Add(entry);
                else deck.Mainboard.Add(entry);
            }

            foreach (var category in AlwaysExcludedCategories)
            {
                var isSideboard = category == SideboardCategory;
                var isCounted = countedByArchidekt.Contains(category, StringComparer.OrdinalIgnoreCase);
                var isShort = deck.TotalCards < CommanderValidator.RequiredDeckSize;
                var count = deck.Excluded.Where(x => string.Equals(x.Reason, category, StringComparison.OrdinalIgnoreCase))
                    .Sum(x => x.Entry.Quantity);
                if (count == 0 || !(isCounted || (isSideboard && isShort))) continue;

                deck.ImportWarnings.Add($"{count} {category} card(s) were left out" +
                    (isCounted ? ", although Archidekt counts them as part of this deck." : ", and the deck is short of 100 cards.") +
                    (isSideboard ? " Turn on \"Include sideboard\" and load the deck again to add them." : ""));
            }
            if (unreadable > 0) deck.ImportWarnings.Add($"{unreadable} card(s) could not be read and were skipped.");
            if (json["customCards"] is JArray custom && custom.Count > 0)
            {
                deck.ImportWarnings.Add($"{custom.Count} custom card(s) were skipped because they are not real Magic cards.");
            }
            return deck;
        }

        /// <summary>Archidekt is down or there is no connection, so a saved copy is a fair substitute.</summary>
        private sealed class UnreachableException : ServiceException
        {
            public UnreachableException(string message, Exception inner = null) : base(message, inner) { }
        }

        private static CardEntry ParseEntry(JObject item)
        {
            var card = item?["card"] as JObject;
            var name = Text((card?["oracleCard"] as JObject)?["name"]);
            if (string.IsNullOrWhiteSpace(name) || !(item["quantity"] is JValue quantity) || quantity.Type != JTokenType.Integer)
            {
                return null;
            }

            var entry = new CardEntry
            {
                Name = name,
                Quantity = quantity.Value<int>(),
                SetCode = Text((card["edition"] as JObject)?["editioncode"]) ?? "",
                CollectorNumber = Text(card["collectorNumber"]) ?? "",
                OracleId = Text(card["oracleCard"]["uid"]) ?? ""
            };
            entry.Categories.AddRange(Strings(item["categories"]));
            return entry;
        }

        /// <summary>Says why a card is not part of the 100-card deck, or returns null when it is.</summary>
        private static string GetExclusionReason(JObject item, CardEntry entry, HashSet<string> excludedCategories)
        {
            // A companion starts outside the game, though Archidekt may count it towards the deck size.
            if (IsFlag(item["companion"], true)) return CompanionReason;

            // Only the primary category decides, which is how Archidekt itself counts deck size.
            var primary = entry.Categories.FirstOrDefault();
            if (primary != null && excludedCategories.Contains(primary)) return primary;

            var oracleCard = item["card"]["oracleCard"];
            var type = new[] { "superTypes", "types", "subTypes" }
                .SelectMany(field => Strings(oracleCard[field]))
                .FirstOrDefault(t => NonDeckTypes.Contains(t, StringComparer.OrdinalIgnoreCase));
            if (type != null) return type;

            var layout = Text(oracleCard["layout"]);
            return layout != null && NonDeckLayouts.Contains(layout, StringComparer.OrdinalIgnoreCase) ? layout : null;
        }

        private static string Describe(JObject root, JToken sampleCard = null)
        {
            var keys = string.Join(", ", root.Properties().Select(p => $"{p.Name} ({p.Value.Type})"));
            var sample = sampleCard ?? (root["cards"] as JArray)?.FirstOrDefault();
            return $"Top-level keys: {keys}. Sample card: {(sample == null ? "none" : Shorten(sample.ToString(Formatting.Indented)))}";
        }

        private static string Shorten(string text) => text.Length <= 4000 ? text : text.Substring(0, 4000) + "...";

        private static string Text(JToken token) => token is JValue value ? value.Value?.ToString() : null;

        private static IEnumerable<string> Strings(JToken token) =>
            (token as JArray)?.Select(Text).Where(s => !string.IsNullOrEmpty(s)) ?? Enumerable.Empty<string>();

        private static bool IsFlag(JToken token, bool expected) =>
            token != null && token.Type == JTokenType.Boolean && token.Value<bool>() == expected;
    }
}

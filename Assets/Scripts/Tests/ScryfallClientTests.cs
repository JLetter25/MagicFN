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
using Commander.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Runs the client against a fake Scryfall and a fake clock, so nothing here goes online or waits.</summary>
    public sealed class ScryfallClientTests
    {
        private string _folder;
        private FakeScryfall _server;
        private HttpClient _http;
        private DateTimeOffset _now;
        private TimeSpan _clock;
        private List<TimeSpan> _waits;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "CommanderTests-" + Guid.NewGuid().ToString("N"));
            _server = new FakeScryfall();
            _http = new HttpClient(_server);
            _now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            _clock = TimeSpan.Zero;
            _waits = new List<TimeSpan>();
        }

        [TearDown]
        public void TearDown()
        {
            _http.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        [Test]
        public void HundredCardsTakeTwoSpacedRequestsWithTheRequiredHeaders()
        {
            var entries = Enumerable.Range(1, 100).Select(i => _server.AddCard("Card " + i, "tst", i.ToString())).ToList();
            var result = Resolve(entries);

            Assert.That(result.Cards, Has.Count.EqualTo(100));
            Assert.That(entries.All(e => result.Cards[e.LookupKey].Name == e.Name), Is.True);
            Assert.That(_server.Requests.Select(r => r.Identifiers.Count), Is.EqualTo(new[] { 75, 25 }));
            Assert.That(_waits, Is.EqualTo(new[] { TimeSpan.FromMilliseconds(500) }));
            foreach (var request in _server.Requests)
            {
                Assert.That(request.Url, Is.EqualTo("https://api.scryfall.com/cards/collection"));
                Assert.That(request.UserAgent, Is.EqualTo(ServiceHttp.UserAgent));
                Assert.That(request.Accept.Replace(" ", ""), Is.EqualTo("application/json;q=0.9,*/*;q=0.8"));
                Assert.That(request.ContentType, Is.EqualTo("application/json"));
            }
        }

        /// <summary>201.3: two names of one card. Scryfall lists both printings under one of them, and writes the other one into printed_name.</summary>
        [Test]
        public void CardsWithInterchangeableNamesAreTheSameCard()
        {
            CardDefinition Printing(string id, string printed) => ScryfallCardParser.Parse(JObject.Parse(
                $"{{'id':'{id}','oracle_id':'e84e4b2c','name':'Greymond, Avacyn\\u0027s Stalwart',{printed}'type_line':'Legendary Creature — Human Soldier','color_identity':['W'],'legalities':{{'commander':'legal'}}}}"));
            var (old, late) = (Printing("a", "'printed_name':'Rick, Steadfast Leader',"), Printing("b", ""));
            Assert.That((old.Name, old.OracleId), Is.EqualTo((late.Name, late.OracleId)));

            var deck = new DeckList();
            deck.Commanders.Add(new CardEntry { Name = "Rick, Steadfast Leader", SetCode = "sld", CollectorNumber = "143" });
            deck.Mainboard.Add(new CardEntry { Name = "Greymond, Avacyn's Stalwart", SetCode = "slx", CollectorNumber = "1" });
            var report = CommanderValidator.Validate(deck, new Dictionary<string, CardDefinition> { [deck.Commanders[0].LookupKey] = old, [deck.Mainboard[0].LookupKey] = late });
            Assert.That(report.Issues.Count(i => i.Rule == ValidationRule.Singleton), Is.EqualTo(1));
        }

        [Test]
        public void TokensAreLookedUpOnceAndWorkWithoutAConnection()
        {
            _server.AddCard("Spider", "ttst", "1");
            var maker = ScryfallCardParser.Parse(Newtonsoft.Json.Linq.JObject.Parse(
                "{'name':'Twin-Silk Spider','all_parts':[{'component':'combo_piece','id':'x'},{'component':'token','id':'Spider'},{'component':'token','id':'gone'}]}"));
            Assert.That(maker.TokenIds, Is.EqualTo(new[] { "Spider", "gone" }));

            Assert.That(ScryfallCardParser.Parse(Newtonsoft.Json.Linq.JObject.Parse("{'name':'Garth One-Eye'}")).TokenIds.Count, Is.EqualTo(6), "The cards that it copies.");

            var client = CreateClient();
            IReadOnlyList<CardDefinition> Find() => Task.Run(() => client.ResolveTokensAsync(new[] { maker, maker })).GetAwaiter().GetResult();
            Assert.That(Find().Select(t => t.Name), Is.EqualTo(new[] { "Spider" }));
            Assert.That(_server.Requests.Single().Identifiers, Has.Count.EqualTo(2));
            _server.IsOffline = true;
            Assert.That(Find().Select(t => t.Name), Is.EqualTo(new[] { "Spider" }));
        }

        [Test]
        public void UnknownPrintingFallsBackToTheFrontFaceName()
        {
            _server.AddCard("Fire // Ice", "dmr", "215");
            var entry = new CardEntry { Name = "Fire // Ice", SetCode = "xxx", CollectorNumber = "1" };
            var result = Resolve(new[] { entry });

            Assert.That(result.Cards[entry.LookupKey].Name, Is.EqualTo("Fire // Ice"));
            Assert.That(_server.Requests[1].Identifiers.Single().ToString(Newtonsoft.Json.Formatting.None),
                Is.EqualTo("{\"name\":\"Fire\"}"));

            Resolve(new[] { entry });
            Assert.That(_server.Requests, Has.Count.EqualTo(2), "The second load should come from the cache.");
        }

        [Test]
        public void ADifferentCardUnderTheSamePrintingIsNotAccepted()
        {
            _server.AddCard("Wrong Card", "tst", "7");
            _server.AddCard("Right Card", "abc", "1");
            var entry = new CardEntry { Name = "Right Card", SetCode = "tst", CollectorNumber = "7" };
            Assert.That(Resolve(new[] { entry }).Cards[entry.LookupKey].Name, Is.EqualTo("Right Card"));
        }

        [Test]
        public void MissingCardIsReportedAndTheRestStillResolves()
        {
            var known = _server.AddCard("Sol Ring", "tst", "1");
            var unknown = new CardEntry { Name = "Not A Card" };
            var result = Resolve(new[] { unknown, known });

            Assert.That(result.Unresolved.Single(), Is.SameAs(unknown));
            Assert.That(result.Cards[known.LookupKey].Name, Is.EqualTo("Sol Ring"));
            Assert.That(_server.Requests, Has.Count.EqualTo(1), "A name that failed once should not be asked for again.");
        }

        [Test]
        public void CacheIsUsedUntilItExpires()
        {
            var entry = _server.AddCard("Sol Ring", "con", "12★");
            Resolve(new[] { entry });

            _now += TimeSpan.FromHours(23);
            Assert.That(Resolve(new[] { entry }).FromCache, Is.EqualTo(1));
            Assert.That(_server.Requests, Has.Count.EqualTo(1));

            _now += TimeSpan.FromHours(2);
            Assert.That(Resolve(new[] { entry }).FromNetwork, Is.EqualTo(1));
            Assert.That(_server.Requests, Has.Count.EqualTo(2));
        }

        [Test]
        public void ExpiredCacheIsUsedWhenOffline()
        {
            var entry = _server.AddCard("Sol Ring", "tst", "1");
            Resolve(new[] { entry });

            _now += TimeSpan.FromDays(10);
            _server.IsOffline = true;
            var result = Resolve(new[] { entry });

            Assert.That(result.Cards, Has.Count.EqualTo(1));
            Assert.That(result.Warnings, Has.Count.EqualTo(2));
        }

        [Test]
        public void OfflineWithoutACacheIsAnError()
        {
            _server.IsOffline = true;
            Assert.That(() => Resolve(new[] { new CardEntry { Name = "Sol Ring" } }), Throws.TypeOf<ServiceException>());
        }

        [Test]
        public void DamagedCacheFileIsDownloadedAgain()
        {
            var entry = _server.AddCard("Sol Ring", "tst", "1");
            Resolve(new[] { entry });
            File.WriteAllText(Directory.GetFiles(Path.Combine(_folder, "cards")).Single(), "{ \"cached_at\": ");

            Assert.That(Resolve(new[] { entry }).FromNetwork, Is.EqualTo(1));
            Assert.That(Resolve(new[] { entry }).FromCache, Is.EqualTo(1));
        }

        [Test]
        public void TooManyRequestsWaitsThirtySecondsBeforeOneRetry()
        {
            var entry = _server.AddCard("Sol Ring", "tst", "1");
            _server.TooManyRequestsReplies = 1;

            Assert.That(Resolve(new[] { entry }).Cards, Has.Count.EqualTo(1));
            Assert.That(_waits, Is.EqualTo(new[] { TimeSpan.FromSeconds(30) }));
        }

        [Test]
        public void RepeatedTooManyRequestsGivesUp()
        {
            _server.TooManyRequestsReplies = 99;
            Assert.That(() => Resolve(new[] { new CardEntry { Name = "Sol Ring" } }), Throws.TypeOf<ServiceException>());
            Assert.That(_server.Requests, Has.Count.EqualTo(2));
        }

        [Test]
        public void ImageIsDownloadedOnceAndStoredUnchanged()
        {
            var card = new CardDefinition
            {
                Name = "Sol Ring",
                ImageUris = new CardImageUris { Png = "https://cards.scryfall.io/png/front/a/b/ab.png?123" }
            };
            var path = Run(() => CreateClient().GetCardImageAsync(card));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(FakeScryfall.ImageBytes));
            Assert.That(path, Does.EndWith(".png"));

            Assert.That(Run(() => CreateClient().GetCardImageAsync(card)), Is.EqualTo(path));
            Assert.That(_server.ImageRequests, Is.EqualTo(1));
        }

        [Test]
        public void ArtComesWithItsArtist()
        {
            var card = ScryfallCardParser.Parse(Newtonsoft.Json.Linq.JObject.Parse(@"{ ""name"": ""Sol Ring"", ""artist"": ""Mike Bierek"",
                ""image_uris"": { ""png"": ""https://cards.scryfall.io/png/front/a/b/ab.png?1"", ""art_crop"": ""https://cards.scryfall.io/art_crop/front/a/b/ab.jpg?1"" } }"));
            Assert.That(card.Artist, Is.EqualTo("Mike Bierek"));
            var art = Run(() => CreateClient().GetArtAsync(card));
            Assert.That(art, Does.EndWith(".jpg").And.Not.EqualTo(Run(() => CreateClient().GetCardImageAsync(card))));
            Assert.That(Run(() => CreateClient().GetArtAsync(new CardDefinition())), Is.Null);
        }

        [TestCase("https://example.com/card.png")]
        [TestCase("http://cards.scryfall.io/card.png")]
        [TestCase("https://evilscryfall.io/card.png")]
        public void ImagesFromOtherAddressesAreRefused(string url)
        {
            var card = new CardDefinition { ImageUris = new CardImageUris { Png = url } };
            Assert.That(() => Run(() => CreateClient().GetCardImageAsync(card)), Throws.TypeOf<ServiceException>());
        }

        [Test]
        public void ParserFillsRootGapsFromTheFrontFace()
        {
            var card = ScryfallCardParser.Parse(JObject.Parse(@"{
                'id': 'x', 'name': 'Delver // Aberration', 'layout': 'transform', 'color_identity': ['U'],
                'legalities': { 'commander': 'legal' },
                'card_faces': [
                    { 'name': 'Delver', 'oracle_id': 'o', 'cmc': 1.0, 'mana_cost': '{U}', 'type_line': 'Creature — Human',
                      'oracle_text': 'Front', 'colors': ['U'], 'power': '1', 'toughness': '1', 'image_uris': { 'png': 'front.png' } },
                    { 'name': 'Aberration', 'mana_cost': '', 'type_line': 'Creature — Insect',
                      'oracle_text': 'Back', 'colors': ['U'], 'power': '3', 'toughness': '2', 'image_uris': { 'png': 'back.png' } }
                ] }"));

            Assert.That(card.OracleId, Is.EqualTo("o"));
            Assert.That(card.Cmc, Is.EqualTo(1));
            Assert.That(card.ManaCost, Is.EqualTo("{U}"));
            Assert.That(card.Colors, Is.EqualTo(new[] { "U" }));
            Assert.That(card.Power, Is.EqualTo("1"));
            Assert.That(card.OracleText, Is.EqualTo("Front\n//\nBack"));
            Assert.That(card.ImageCount, Is.EqualTo(2));
            Assert.That(card.GetImageUris(1).BestFullCard, Is.EqualTo("back.png"));
            Assert.That(card.IsCommanderLegal, Is.True);
        }

        private CardResolveResult Resolve(IEnumerable<CardEntry> entries) =>
            Run(() => CreateClient().ResolveAsync(entries));

        private ScryfallClient CreateClient()
        {
            var limiter = new RequestRateLimiter(TimeSpan.FromMilliseconds(500), () => _clock, (wait, _) =>
            {
                _waits.Add(wait);
                _clock += wait;
                return Task.CompletedTask;
            });
            return new ScryfallClient(_http, new ScryfallDiskCache(_folder, utcNow: () => _now), limiter);
        }

        /// <summary>Blocks on a thread pool thread, because blocking on Unity's main thread could deadlock.</summary>
        private static T Run<T>(Func<Task<T>> action) => Task.Run(action).GetAwaiter().GetResult();

        private sealed class FakeScryfall : HttpMessageHandler
        {
            public static readonly byte[] ImageBytes = { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1, 2, 3 };

            private readonly List<JObject> _cards = new List<JObject>();

            public List<Request> Requests { get; } = new List<Request>();
            public int ImageRequests { get; private set; }
            public int TooManyRequestsReplies { get; set; }
            public bool IsOffline { get; set; }

            public CardEntry AddCard(string name, string set, string number)
            {
                var faces = name.Split(new[] { " // " }, StringSplitOptions.None);
                var card = new JObject { ["id"] = name, ["name"] = name, ["set"] = set, ["collector_number"] = number };
                if (faces.Length > 1)
                {
                    card["card_faces"] = new JArray(faces.Select(f => (object)new JObject { ["name"] = f }).ToArray());
                }
                _cards.Add(card);
                return new CardEntry { Name = name, SetCode = set, CollectorNumber = number };
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
            {
                if (IsOffline) throw new HttpRequestException("No connection.");
                if (message.Method == HttpMethod.Get)
                {
                    ImageRequests++;
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(ImageBytes) };
                }

                var body = JObject.Parse(await message.Content.ReadAsStringAsync());
                var identifiers = body["identifiers"].Cast<JObject>().ToList();
                Requests.Add(new Request
                {
                    Url = message.RequestUri.ToString(),
                    UserAgent = message.Headers.UserAgent.ToString(),
                    Accept = string.Join(",", message.Headers.GetValues("Accept")),
                    ContentType = message.Content.Headers.ContentType.MediaType,
                    Identifiers = identifiers
                });
                if (TooManyRequestsReplies > 0)
                {
                    TooManyRequestsReplies--;
                    return new HttpResponseMessage((HttpStatusCode)429) { Content = new StringContent("") };
                }

                // Reversed, so that a client relying on the order of the reply would fail.
                var found = identifiers.Select(Find).Where(c => c != null).Reverse().Cast<object>().ToArray();
                var reply = new JObject { ["data"] = new JArray(found), ["not_found"] = new JArray() };
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(reply.ToString(), Encoding.UTF8, "application/json")
                };
            }

            /// <summary>Like Scryfall, this knows "Fire" but not "Fire // Ice".</summary>
            private JObject Find(JObject id)
            {
                if (id["id"] != null) return _cards.FirstOrDefault(c => (string)c["id"] == (string)id["id"]);
                var name = (string)id["name"];
                return _cards.FirstOrDefault(c => name != null
                    ? ((string)c["name"]).Split(new[] { " // " }, StringSplitOptions.None)[0] == name
                    : (string)c["set"] == (string)id["set"] && (string)c["collector_number"] == (string)id["collector_number"]);
            }

            public sealed class Request
            {
                public string Url;
                public string UserAgent;
                public string Accept;
                public string ContentType;
                public List<JObject> Identifiers;
            }
        }
    }
}

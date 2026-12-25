using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Commander.Services;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class ArchidektImporterTests
    {
        private readonly List<string> _log = new List<string>();
        private string _folder;
        private StubHandler _server;
        private HttpClient _http;
        private ArchidektImporter _importer;

        [SetUp]
        public void SetUp()
        {
            _log.Clear();
            _folder = Path.Combine(Path.GetTempPath(), "CommanderTests-" + Guid.NewGuid().ToString("N"));
            _server = new StubHandler();
            _http = new HttpClient(_server);
            _importer = new ArchidektImporter(_http, new DeckDiskCache(_folder), _log.Add);
        }

        [TearDown]
        public void TearDown()
        {
            _http.Dispose();
            Directory.Delete(_folder, true);
        }

        [TestCase("19540935", "19540935")]
        [TestCase("  19540935  ", "19540935")]
        [TestCase("https://archidekt.com/decks/19540935/commander_2026_meta_template", "19540935")]
        [TestCase("https://www.archidekt.com/decks/19540935", "19540935")]
        [TestCase("archidekt.com/decks/19540935?sort=name#top", "19540935")]
        [TestCase("https://archidekt.com/api/decks/19540935/", "19540935")]
        public void DeckIdIsReadFromLinksAndNumbers(string input, string expected)
        {
            Assert.That(ArchidektImporter.TryParseDeckId(input, out var id), Is.True);
            Assert.That(id, Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("not a deck")]
        [TestCase("https://archidekt.com/folders/123")]
        [TestCase("https://example.com/decks/123")]
        [TestCase("https://archidekt.com/decks/abc")]
        public void OtherInputIsRejected(string input)
        {
            Assert.That(ArchidektImporter.TryParseDeckId(input, out _), Is.False);
        }

        [Test]
        public void CardsAreSortedIntoCommandersMainboardAndExcluded()
        {
            var deck = _importer.ParseDeck(Deck(
                Card("Atraxa", new[] { "Creature", "Commander" }),
                Card("Sol Ring", new[] { "Ramp" }),
                Card("Forest", new[] { "Land" }, quantity: 12),
                Card("Maybe Card", new[] { "Maybeboard" }),
                Card("Side Card", new[] { "Sideboard" }),
                Card("Cut Card", new[] { "Cuts" })), "1");

            Assert.That(deck.Commanders.Select(c => c.Name), Is.EqualTo(new[] { "Atraxa" }));
            Assert.That(deck.Mainboard.Select(c => c.Name), Is.EqualTo(new[] { "Sol Ring", "Forest" }));
            Assert.That(deck.Excluded.Select(c => c.Reason), Is.EqualTo(new[] { "Maybeboard", "Sideboard", "Cuts" }));
            Assert.That(deck.TotalCards, Is.EqualTo(14));
            Assert.That(deck.ImportWarnings.Single(), Does.StartWith("1 Sideboard card(s) were left out"),
                "The test deck's sideboard is marked as included, unlike its maybeboard.");
        }

        [Test]
        public void OnlyThePrimaryCategoryCanExcludeACard()
        {
            var deck = _importer.ParseDeck(Deck(Card("Sol Ring", new[] { "Ramp", "Maybeboard" })), "1");
            Assert.That(deck.Mainboard.Single().Name, Is.EqualTo("Sol Ring"));
        }

        [Test]
        public void TokensAreRecognisedByTypeAndNotByCategoryName()
        {
            var deck = _importer.ParseDeck(Deck(
                Card("Doubling Season", new[] { "Tokens" }),
                Card("Treasure", new[] { "Tokens" }, layout: "token"),
                Card("Ferris Wheel", new[] { "Fun" }, subType: "Attraction"),
                Card("Ancestral Hot Dog Minotaur", new[] { "Fun" }, type: "Stickers")), "1");

            Assert.That(deck.Mainboard.Single().Name, Is.EqualTo("Doubling Season"));
            Assert.That(deck.Excluded.Select(c => c.Reason), Is.EqualTo(new[] { "token", "Attraction", "Stickers" }));
        }

        [Test]
        public void CompanionIsNotPartOfTheHundredCards()
        {
            var card = Card("Umori", new[] { "Sideboard", "Commander" });
            card["companion"] = true;
            var deck = _importer.ParseDeck(Deck(card), "1");

            Assert.That(deck.Commanders, Is.Empty);
            Assert.That(deck.Excluded.Single().Reason, Is.EqualTo("Companion"));
            Assert.That((deck.Companion.Name, deck.TotalCards, deck.AllEntries.Last().Name), Is.EqualTo(("Umori", 0, "Umori")), "but its card is needed");
        }

        [Test]
        public void EntryKeepsPrintingAndTags()
        {
            var entry = _importer.ParseDeck(Deck(Card("Ancient Tomb", new[] { "Land", "Ramp" })), "1").Mainboard.Single();
            Assert.That(entry.LookupKey, Is.EqualTo("set:plst/TMP-315"));
            Assert.That(entry.Categories, Is.EqualTo(new[] { "Land", "Ramp" }));
            Assert.That(entry.OracleId, Is.EqualTo("oracle-Ancient Tomb"));
        }

        [Test]
        public void MissingCardListIsLoggedAndReported()
        {
            Assert.That(() => _importer.ParseDeck(new JObject { ["name"] = "X", ["items"] = new JArray() }, "1"),
                Throws.TypeOf<ServiceException>());
            Assert.That(_log.Single(), Does.Contain("name (String), items (Array)"));
        }

        [Test]
        public void UnreadableCardIsSkippedWithAWarningAndALoggedSample()
        {
            var broken = new JObject { ["quantity"] = 1, ["card"] = new JObject { ["newShape"] = true } };
            var deck = _importer.ParseDeck(Deck(Card("Sol Ring", new[] { "Ramp" }), broken), "1");

            Assert.That(deck.Mainboard, Has.Count.EqualTo(1));
            Assert.That(deck.ImportWarnings.Single(), Does.Contain("1 card(s)"));
            Assert.That(_log.Single(), Does.Contain("newShape"));
        }

        [Test]
        public void SideboardIsAddedOnlyWhenAskedFor()
        {
            var json = Deck(Card("Sol Ring", new[] { "Ramp" }), Card("Swamp", new[] { "Sideboard" }, quantity: 24),
                Card("Maybe Card", new[] { "Maybeboard" }));

            Assert.That(_importer.ParseDeck(json, "1").TotalCards, Is.EqualTo(1));

            var withSideboard = _importer.ParseDeck(json, "1", includeSideboard: true);
            Assert.That(withSideboard.TotalCards, Is.EqualTo(25));
            Assert.That(withSideboard.Excluded.Single().Reason, Is.EqualTo("Maybeboard"));
            Assert.That(withSideboard.ImportWarnings, Is.Empty);
        }

        [TestCase(100, false, false)]
        [TestCase(99, false, true)]
        [TestCase(100, true, true)]
        public void SideboardWarningNeedsAShortDeckOrACountedSideboard(int deckSize, bool isCounted, bool expectWarning)
        {
            var json = Deck(Card("Forest", new[] { "Land" }, quantity: deckSize), Card("Swamp", new[] { "Sideboard" }));
            json["categories"] = new JArray(Category("Sideboard", premier: false, included: isCounted));
            Assert.That(_importer.ParseDeck(json, "1").ImportWarnings.Any(w => w.Contains("Include sideboard")),
                Is.EqualTo(expectWarning));
        }

        [Test]
        public void NormalLoadingAlwaysFetchesTheCurrentDeck()
        {
            _server.Reply = Deck(Card("Old Card", new[] { "Ramp" })).ToString();
            Import("7");
            _server.Reply = Deck(Card("New Card", new[] { "Ramp" })).ToString();

            var deck = Import("7");
            Assert.That(deck.Mainboard.Single().Name, Is.EqualTo("New Card"));
            Assert.That(deck.SavedAt, Is.Null);
        }

        [TestCase(null)]
        [TestCase(HttpStatusCode.BadGateway)]
        public void SavedCopyIsUsedWhenArchidektIsUnreachable(HttpStatusCode? failure)
        {
            _server.Reply = Deck(Card("Sol Ring", new[] { "Ramp" })).ToString();
            Import("7");
            _server.Fail(failure);

            var deck = Import("7");
            Assert.That(deck.Mainboard.Single().Name, Is.EqualTo("Sol Ring"));
            Assert.That(deck.SavedAt, Is.Not.Null);
            Assert.That(deck.ImportWarnings.First(), Does.Contain("Showing the copy saved on"));
        }

        [Test]
        public void DeckThatWasDeletedOrMadePrivateIsNotReplacedByTheSavedCopy()
        {
            _server.Reply = Deck(Card("Sol Ring", new[] { "Ramp" })).ToString();
            Import("7");
            _server.Fail(HttpStatusCode.NotFound);
            Assert.That(() => Import("7"), Throws.InstanceOf<ServiceException>());
        }

        [Test]
        public void SavedCopyCanBeOpenedWithoutAnyRequest()
        {
            var useSaved = new ArchidektImportOptions { UseSavedCopy = true, IncludeSideboard = true };
            Assert.That(() => Import("7", useSaved), Throws.InstanceOf<ServiceException>());

            _server.Reply = Deck(Card("Swamp", new[] { "Sideboard" })).ToString();
            Import("7");
            Assert.That(Import("7", useSaved).TotalCards, Is.EqualTo(1));
            Assert.That(_server.Requests, Is.EqualTo(1));
        }

        [Test]
        public void SavedDecksAreListedWithoutAnyRequest()
        {
            Assert.That(_importer.GetSavedDecks(), Is.Empty);
            _server.Reply = Deck(Card("Krenko, Mob Boss", new[] { "Commander" }), Card("Mountain", new[] { "Land" }, 2)).ToString();
            Import("7");
            Import("8");
            File.SetLastWriteTimeUtc(Path.Combine(_folder, "7.json"), DateTime.UtcNow.AddMinutes(1));

            var decks = _importer.GetSavedDecks();
            Assert.That(decks.Select(d => d.SourceId), Is.EqualTo(new[] { "7", "8" }), "The last one saved comes first.");
            Assert.That(decks[0].Commanders.Single().Name, Is.EqualTo("Krenko, Mob Boss"));
            Assert.That(decks[0].TotalCards, Is.EqualTo(3));
            Assert.That(decks[0].SavedAt, Is.Not.Null);
            Assert.That(_server.Requests, Is.EqualTo(2));
        }

        [Test]
        public void ASavedDeckCanBeRemoved()
        {
            _server.Reply = Deck(Card("Sol Ring", new[] { "Ramp" })).ToString();
            Import("7");
            Import("8");
            Assert.That(_importer.RemoveSavedCopy("7"), Is.True);
            Assert.That(_importer.RemoveSavedCopy("7"), Is.False);
            Assert.That(_importer.GetSavedDecks().Select(d => d.SourceId), Is.EqualTo(new[] { "8" }));
        }

        [Test]
        public void ADamagedSavedDeckIsLeftOutOfTheListAndLogged()
        {
            _server.Reply = Deck(Card("Sol Ring", new[] { "Ramp" })).ToString();
            Import("7");
            File.WriteAllText(Path.Combine(_folder, "8.json"), "{ \"name\": ");
            File.WriteAllText(Path.Combine(_folder, "9.json"), "{}");

            Assert.That(_importer.GetSavedDecks().Select(d => d.SourceId), Is.EqualTo(new[] { "7" }));
            Assert.That(_log, Has.Some.Contains("deck 8 cannot be used").And.Some.Contains("deck 9 cannot be used"));
        }

        private DeckList Import(string id, ArchidektImportOptions options = null) =>
            Task.Run(() => _importer.ImportAsync(id, options)).GetAwaiter().GetResult();

        private sealed class StubHandler : HttpMessageHandler
        {
            private bool _isFailing;
            private HttpStatusCode? _failure;

            public string Reply { get; set; } = "";
            public int Requests { get; private set; }

            /// <summary>Fails from now on. Null means that there is no connection at all.</summary>
            public void Fail(HttpStatusCode? status)
            {
                _isFailing = true;
                _failure = status;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Requests++;
                if (_isFailing && _failure == null) throw new HttpRequestException("No connection.");
                return Task.FromResult(new HttpResponseMessage(_isFailing ? _failure.Value : HttpStatusCode.OK)
                {
                    Content = new StringContent(_isFailing ? "" : Reply)
                });
            }
        }

        private static JObject Deck(params JObject[] cards) => new JObject
        {
            ["name"] = "Test",
            ["categories"] = new JArray(
                Category("Commander", premier: true, included: true),
                Category("Sideboard", premier: false, included: true),
                Category("Tokens", premier: false, included: true),
                Category("Maybeboard", premier: false, included: false),
                Category("Cuts", premier: false, included: false)),
            ["cards"] = new JArray(cards.Cast<object>().ToArray())
        };

        private static JObject Category(string name, bool premier, bool included) =>
            new JObject { ["name"] = name, ["isPremier"] = premier, ["includedInDeck"] = included };

        private static JObject Card(string name, string[] categories, int quantity = 1, string layout = "normal",
            string type = "Artifact", string subType = null) => new JObject
        {
            ["quantity"] = quantity,
            ["companion"] = false,
            ["categories"] = new JArray(categories.Cast<object>().ToArray()),
            ["card"] = new JObject
            {
                ["collectorNumber"] = "TMP-315",
                ["edition"] = new JObject { ["editioncode"] = "plst" },
                ["oracleCard"] = new JObject
                {
                    ["name"] = name,
                    ["uid"] = "oracle-" + name,
                    ["layout"] = layout,
                    ["superTypes"] = new JArray(),
                    ["types"] = new JArray(type),
                    ["subTypes"] = subType == null ? new JArray() : new JArray(subType)
                }
            }
        };
    }
}

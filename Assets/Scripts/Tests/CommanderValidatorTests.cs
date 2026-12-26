using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class CommanderValidatorTests
    {
        private DeckList _deck;
        private Dictionary<string, CardDefinition> _cards;

        /// <summary>A legal mono-green deck: one commander and 99 Forests.</summary>
        [SetUp]
        public void CreateLegalDeck()
        {
            _deck = new DeckList();
            _cards = new Dictionary<string, CardDefinition>();
            AddCommander("Marwyn", "Legendary Creature — Elf Druid", "G");
            AddCard("Forest", 99, "Basic Land — Forest", "G");
        }

        [Test]
        public void LegalDeckPassesWithoutIssues()
        {
            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Issues, Is.Empty);
        }

        [TestCase(98, "1 short")]
        [TestCase(100, "1 over")]
        public void WrongDeckSizeIsAnError(int forests, string expected)
        {
            _deck.Mainboard[0].Quantity = forests;
            AssertSingleError(ValidationRule.DeckSize, expected);
        }

        [Test]
        public void MissingCommanderIsAnError()
        {
            _deck.Commanders.Clear();
            _deck.Mainboard[0].Quantity = 100;
            AssertSingleError(ValidationRule.CommanderCount, "no commander");
        }

        [Test]
        public void DuplicatesAreCountedAcrossPrintings()
        {
            Swap("Llanowar Elves", 1, "Creature — Elf Druid", "G", printing: "1");
            Swap("Llanowar Elves", 1, "Creature — Elf Druid", "G", printing: "2");
            AssertSingleError(ValidationRule.Singleton, "Llanowar Elves appears 2 times");
        }

        [Test]
        public void ACopyOfTheCommanderInTheMainboardIsAnError()
        {
            Swap("Marwyn", 1, "Legendary Creature — Elf Druid", "G", printing: "other");
            AssertSingleError(ValidationRule.Singleton, "Marwyn appears 2 times");
        }

        [TestCase("A deck can have any number of cards named Hare Apparent.", 40, true)]
        [TestCase("A deck can have up to seven cards named Seven Dwarves.", 7, true)]
        [TestCase("A deck can have up to seven cards named Seven Dwarves.", 8, false)]
        [TestCase("A deck can have up to nine cards named Nazgûl.", 9, true)]
        [TestCase("A deck can have up to nine cards named Nazgûl.", 10, false)]
        [TestCase("Trample", 2, false)]
        public void OracleTextCanRaiseTheCopyLimit(string oracleText, int copies, bool isValid)
        {
            Swap("Test Card", copies, "Creature — Test", "G", oracleText);
            Assert.That(Validate().IsValid, Is.EqualTo(isValid));
        }

        [TestCase("Basic Snow Land — Forest")]
        [TestCase("Basic Land")]
        public void AnyBasicLandCanRepeat(string typeLine)
        {
            Swap("Some Basic", 30, typeLine, "");
            Assert.That(Validate().IsValid, Is.True);
        }

        [Test]
        public void OffColorCardIsAnError()
        {
            Swap("Lightning Helix", 1, "Instant", "RW");
            AssertSingleError(ValidationRule.ColorIdentity, "color identity WR, outside the commander's G");
        }

        [Test]
        public void PartnersCombineTheirColorIdentities()
        {
            _cards.Values.First().OracleText = "Flying\nPartner (You can have two commanders if both have partner.)";
            AddCommander("Second", "Legendary Creature — Human", "R", "Partner (Reminder.)");
            _deck.Mainboard[0].Quantity = 98;
            Swap("Lightning Bolt", 1, "Instant", "R");
            Assert.That(Validate().Issues, Is.Empty);
        }

        [TestCase("Partner", "Partner", true)]
        [TestCase("Partner", "", false)]
        [TestCase("Partner with Second (Reminder.)", "Partner with Marwyn (Reminder.)", true)]
        [TestCase("Partner with Somebody Else (Reminder.)", "Partner with Marwyn (Reminder.)", false)]
        [TestCase("Partner—Friends forever (Reminder.)", "Partner—Friends forever (Reminder.)", true)]
        [TestCase("Partner—Friends forever (Reminder.)", "Partner—Survivors (Reminder.)", false)]
        [TestCase("Partner—Survivors (Reminder.)", "Partner (Reminder.)", false)]
        public void UnrelatedCommandersGetAPairingWarning(string firstText, string secondText, bool canPair)
        {
            _cards.Values.First().OracleText = firstText;
            AddCommander("Second", "Legendary Creature — Human", "G", secondText);
            _deck.Mainboard[0].Quantity = 98;

            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Warnings.Any(w => w.Rule == ValidationRule.CommanderPairing), Is.EqualTo(!canPair));
        }

        [Test]
        public void BackgroundPairsWithChooseABackground()
        {
            _cards.Values.First().OracleText = "Choose a Background (Reminder.)";
            AddCommander("Raised by Giants", "Legendary Enchantment — Background", "G");
            _deck.Mainboard[0].Quantity = 98;
            Assert.That(Validate().Issues, Is.Empty);
        }

        [TestCase("Legendary Planeswalker — Teferi", "Teferi can be your commander.", null, true)]
        [TestCase("Legendary Artifact — Vehicle", "Crew 2", "4", true)]
        [TestCase("Legendary Planeswalker — Grist",
            "As long as Grist isn't on the battlefield, it's a 1/1 Insect creature in addition to its other types.", null, true)]
        [TestCase("Artifact", "{T}: Add {C}{C}.", null, false)]
        [TestCase("Creature — Elf Druid", "", "1", false)]
        [TestCase("Legendary Land // Legendary Creature — Demon", "", null, false)]
        public void IneligibleCommanderGetsAWarning(string typeLine, string oracleText, string power, bool isEligible)
        {
            var commander = _cards.Values.First();
            commander.TypeLine = typeLine;
            commander.OracleText = oracleText;
            commander.Power = power;

            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Warnings.Any(w => w.Rule == ValidationRule.CommanderEligibility), Is.EqualTo(!isEligible));
        }

        // 903.11: a Commander game has no cards outside the game.
        [TestCase("You may reveal a sorcery card you own from outside the game and put it into your hand. Exile Burning Wish.", true)]
        [TestCase("Learn. (You may reveal a Lesson card you own from outside the game and put it into your hand, or discard a card to draw a card.)", false)]
        [TestCase("Draw a card.", false)]
        public void CardsThatLookOutsideTheGameGetAWarning(string oracleText, bool isWarned)
        {
            Swap("Test Card", 1, "Sorcery", "G", oracleText);
            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Warnings.Any(w => w.Rule == ValidationRule.OutsideTheGame && w.CardName == "Test Card"), Is.EqualTo(isWarned));
        }

        [TestCase("banned", "is banned")]
        [TestCase("not_legal", "is not legal")]
        public void IllegalCardIsAnError(string status, string expected)
        {
            Swap("Mana Crypt", 1, "Artifact", "").Legalities = Legality(status);
            AssertSingleError(ValidationRule.FormatLegality, expected);
        }

        [Test]
        public void UnresolvedCardIsAnError()
        {
            Swap("Mystery Card", 1, "Artifact", "");
            _cards.Remove(_deck.Mainboard.Last().LookupKey);
            AssertSingleError(ValidationRule.UnresolvedCard, "Mystery Card could not be found");
        }

        [TestCase("If you have a cat.", "cannot be a companion")]
        [TestCase("Companion — Each permanent card in your starting deck has mana value 2 or less.", "Colossus")]
        public void ACompanionThatDoesNotFitIsAWarning(string text, string expected)
        {
            Swap("Colossus", 1, "Artifact Creature — Golem", "").Cmc = 6;
            var lurrus = new CardEntry { Name = "Lurrus", Quantity = 1, SetCode = "tst", CollectorNumber = "lurrus" };
            _cards[lurrus.LookupKey] = new CardDefinition { Name = "Lurrus", TypeLine = "Legendary Creature — Cat", OracleText = text, ColorIdentity = new string[0], Legalities = Legality("legal") };
            _deck.Companion = lurrus;
            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Issues.Single().Rule, Is.EqualTo(ValidationRule.Companion));
            Assert.That(report.Issues.Single().Message, Does.Contain(expected));
        }

        [Test]
        public void ColorChoosingCommanderAllowsOneExtraColor()
        {
            _cards.Values.First().OracleText = "If Marwyn is your commander, choose a color before the game begins.";
            Swap("Shock", 1, "Instant", "R");
            Assert.That(Validate().IsValid, Is.True);

            Swap("Opt", 1, "Instant", "U");
            Assert.That(Validate().IsValid, Is.False);
        }

        // ---------------------------------------------------------------- Rulebreaker

        /// <summary>Makes this card of the official texts the commander of the deck, with its own colors.</summary>
        private void LeadWith(string name, string identity)
        {
            var commander = _cards.Values.First();
            // The rest of her text is not understood yet, so she is not among the finished cards.
            var text = name == "The Unluckiest Planeswalker" ? "Rulebreaker — A deck with this commander can have Aura cards of any color identity and any basic land cards." : RealCards.Real(name).OracleText;
            (commander.OracleText, commander.ColorIdentity) = (text, identity.Select(c => c.ToString()).ToArray());
            _deck.Mainboard[0].Quantity = 99;
        }

        /// <summary>The cards of the deck that are not allowed.</summary>
        private string FindErrors()
        {
            var report = Validate();
            Assert.That(report.Warnings, Is.Empty);
            Assert.That(report.Errors.All(e => e.Rule == ValidationRule.ColorIdentity), Is.True);
            return string.Join(", ", report.Errors.Select(e => e.CardName).OrderBy(n => n));
        }

        [Test]
        public void SelumaAllowsAngelsAndBasicLandsOfAllColors()
        {
            // The example of 903.5e. "It can't include any nonbasic land cards with blue, black, red, and/or green in their color identity or with the Island, Swamp, Mountain, and/or Forest types."
            LeadWith("Seluma, Light of Aysen", "W");
            Swap("Akroma, Angel of Fury", 1, "Legendary Creature — Angel", "R");
            Swap("Island", 3, "Basic Land — Island", "U");
            Swap("Swords to Plowshares", 1, "Instant", "W");
            Swap("Sol Ring", 1, "Artifact", "");
            Assert.That(FindErrors(), Is.EqualTo(""));

            Swap("Steam Vents", 1, "Land — Island Mountain", "UR");
            Swap("Shock", 1, "Instant", "R");
            Swap("Angelic Purge", 1, "Sorcery", "B");
            Assert.That(FindErrors(), Is.EqualTo("Angelic Purge, Shock, Steam Vents"));
            Assert.That(Validate().Errors.First().Message, Does.Contain("Rulebreaker ability doesn't allow it either"));
        }

        [Test]
        public void AChangelingIsAnAngelToo()
        {
            // 702.73a: "This ability works everywhere, even outside the game."
            LeadWith("Seluma, Light of Aysen", "W");
            Swap("Woodland Changeling", 1, "Creature — Shapeshifter", "G", "Changeling (This card is every creature type.)");
            Assert.That(FindErrors(), Is.EqualTo(""));
        }

        [Test]
        public void OnlyTheFrontOfACardCountsForItsType()
        {
            // 712.8a: outside the game a double-faced card has only the characteristics of its front face, except for its color identity.
            LeadWith("Seluma, Light of Aysen", "W");
            Swap("Late Angel", 1, "Creature — Human // Creature — Angel", "B");
            Assert.That(FindErrors(), Is.EqualTo("Late Angel"));
        }

        [Test]
        public void MaularAllowsOnlyLargeCreatures()
        {
            LeadWith("Maular, the Next Evolution", "G");
            Swap("Kraken", 1, "Creature — Kraken", "U").Cmc = 7;
            Swap("Lesser Kraken", 1, "Creature — Kraken", "U").Cmc = 6;
            Swap("Large Spell", 1, "Sorcery", "U").Cmc = 9;
            Assert.That(FindErrors(), Is.EqualTo("Large Spell, Lesser Kraken"));
        }

        [Test]
        public void TheEverforgerAllowsTwoKindsOfCards()
        {
            LeadWith("The Everforger", "");
            Swap("Golem", 1, "Artifact Creature — Golem", "R");
            Swap("Sword", 1, "Artifact — Equipment", "W");
            Swap("Bear", 1, "Creature — Bear", "G");
            Swap("Vehicle", 1, "Artifact — Vehicle", "B");
            Assert.That(FindErrors(), Is.EqualTo("Bear, Vehicle"));
        }

        [Test]
        public void GrizzlegomAllowsEveryLand()
        {
            LeadWith("Grizzlegom, Hurloon Hero", "RW");
            Swap("Steam Vents", 1, "Land — Island Mountain", "UR");
            Swap("Dryad Arbor", 1, "Land Creature — Forest Dryad", "G");
            Swap("Growth Spiral", 1, "Instant", "GU");
            Swap("Half a Land", 1, "Instant // Land", "U");
            Assert.That(FindErrors(), Is.EqualTo("Growth Spiral, Half a Land"));
        }

        [TestCase("The Unluckiest Planeswalker", "Enchantment — Aura", "Enchantment")]
        [TestCase("Valko Indorian", "Creature — Phyrexian Human", "Creature — Human")]
        public void OtherRulebreakersAllowOneKindOfCard(string name, string allowed, string forbidden)
        {
            LeadWith(name, "");
            Swap("Allowed", 1, allowed, "GU");
            Swap("Forbidden", 1, forbidden, "GU");
            Assert.That(FindErrors(), Is.EqualTo("Forbidden"));
        }

        [Test]
        public void TolabowAllowsOneMoreColorForInstantsAndSorceries()
        {
            LeadWith("Tolabow, Loch Rascal", "UR");
            Swap("Growth Spiral", 1, "Instant", "GU");
            Swap("Regrowth", 1, "Sorcery", "G");
            Swap("Llanowar Elves", 1, "Creature — Elf Druid", "G");
            Assert.That(FindErrors(), Is.EqualTo("Llanowar Elves"));
            // The color is the same for all of them, and a card can't have two such colors.
            Swap("Duress", 1, "Sorcery", "B");
            Swap("Assassin's Trophy", 1, "Instant", "BG");
            Assert.That(FindErrors(), Is.EqualTo("Assassin's Trophy, Duress, Llanowar Elves"));
        }

        [Test]
        public void AnUnknownRulebreakerIsLeftToThePlayers()
        {
            _cards.Values.First().OracleText = "Rulebreaker — A deck with this commander can have some cards of any color identity.";
            Swap("Serra Angel", 1, "Creature — Angel", "W");

            var report = Validate();
            Assert.That(report.IsValid, Is.True);
            Assert.That(report.Warnings.Single().Rule, Is.EqualTo(ValidationRule.ColorIdentity));
        }

        [Test]
        public void NoMaximumDeckSizeOnlyLiftsTheUpperLimit()
        {
            _cards.Values.First().OracleText = "Rulebreaker — A deck with this commander has no maximum deck size.";
            _deck.Mainboard[0].Quantity = 250;
            Assert.That(Validate().IsValid, Is.True);

            _deck.Mainboard[0].Quantity = 50;
            Assert.That(Validate().IsValid, Is.False);
        }

        private ValidationReport Validate() => CommanderValidator.Validate(_deck, _cards);

        private void AssertSingleError(ValidationRule rule, string expectedText)
        {
            var report = Validate();
            Assert.That(report.IsValid, Is.False);
            var error = report.Errors.Single();
            Assert.That(error.Rule, Is.EqualTo(rule));
            Assert.That(error.Message, Does.Contain(expectedText));
        }

        private void AddCommander(string name, string typeLine, string identity, string oracleText = "") =>
            Add(_deck.Commanders, name, 1, typeLine, identity, oracleText, "commander");

        private CardDefinition AddCard(string name, int quantity, string typeLine, string identity,
            string oracleText = "", string printing = "1") =>
            Add(_deck.Mainboard, name, quantity, typeLine, identity, oracleText, printing);

        /// <summary>Adds cards and removes as many Forests, so that the deck stays at 100.</summary>
        private CardDefinition Swap(string name, int quantity, string typeLine, string identity,
            string oracleText = "", string printing = "1")
        {
            _deck.Mainboard[0].Quantity -= quantity;
            return AddCard(name, quantity, typeLine, identity, oracleText, printing);
        }

        private CardDefinition Add(List<CardEntry> list, string name, int quantity, string typeLine, string identity,
            string oracleText, string printing)
        {
            var entry = new CardEntry
            {
                Name = name, Quantity = quantity, SetCode = "tst", CollectorNumber = name + printing
            };
            var card = new CardDefinition
            {
                Name = name,
                OracleId = "oracle-" + name,
                TypeLine = typeLine,
                OracleText = oracleText,
                ColorIdentity = identity.Select(c => c.ToString()).ToArray(),
                Legalities = Legality("legal")
            };
            list.Add(entry);
            _cards[entry.LookupKey] = card;
            return card;
        }

        private static Dictionary<string, string> Legality(string status) =>
            new Dictionary<string, string> { ["commander"] = status };
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>"Choose a creature type", changeling, and the cards that depend on them.</summary>
    public sealed class CreatureTypeTests
    {
        private const string ChooseType = "As this artifact enters, choose a creature type.\n";
        private const string Everywhere = " The same is true for creature spells you control and creature cards you own that aren't on the battlefield.";

        private static CardDefinition Artifact(string name, string cost, string text) => MockDecks.Card(name, cost, "Artifact", text);
        private static CardDefinition Elf => MockDecks.Creature("Plain Elf", "{1}{G}", "Elf Warrior", 1, 1);
        private static CardDefinition Goblin => MockDecks.Creature("Plain Goblin", "{1}{R}", "Goblin", 1, 1);
        private static CardDefinition Changeling => MockDecks.Creature("Woodland Changeling", "{1}{G}", "Shapeshifter", 2, 2, "Changeling (This card is every creature type.)");

        internal static CardDefinition Banner => Artifact("Vanquisher's Banner", "{5}", ChooseType +
            "Creatures you control of the chosen type get +1/+1.\nWhenever you cast a creature spell of the chosen type, draw a card.");
        internal static CardDefinition HeraldsHorn => Artifact("Herald's Horn", "{3}", ChooseType + "Creature spells you cast of the chosen type cost {1} less to cast.\n" +
            "At the beginning of your upkeep, look at the top card of your library. If it's a creature card of the chosen type, you may reveal it and put it into your hand.");
        internal static CardDefinition BannerOfKinship => Artifact("Banner of Kinship", "{5}",
            "As this artifact enters, choose a creature type. This artifact enters with a fellowship counter on it for each creature you control of the chosen type.\n" +
            "Creatures you control of the chosen type get +1/+1 for each fellowship counter on this artifact.");
        internal static CardDefinition CavernOfSouls => MockDecks.Card("Cavern of Souls", "", "Land", "As this land enters, choose a creature type.\n{T}: Add {C}.\n" +
            "{T}: Add one mana of any color. Spend this mana only to cast a creature spell of the chosen type, and that spell can't be countered.");
        internal static CardDefinition SecludedCourtyard => MockDecks.Card("Secluded Courtyard", "", "Land", "As this land enters, choose a creature type.\n{T}: Add {C}.\n" +
            "{T}: Add one mana of any color. Spend this mana only to cast a creature spell of the chosen type or activate an ability of a creature source of the chosen type.");
        internal static CardDefinition ThreeTreeCity => MockDecks.Card("Three Tree City", "", "Legendary Land", "As Three Tree City enters, choose a creature type.\n{T}: Add {C}.\n" +
            "{2}, {T}: Choose a color. Add an amount of mana of that color equal to the number of creatures you control of the chosen type.");
        internal static CardDefinition MetallicMimic => MockDecks.Card("Metallic Mimic", "{2}", "Artifact Creature — Shapeshifter", "As this creature enters, choose a creature type.\n" +
            "This creature is the chosen type in addition to its other types.\nEach other creature you control of the chosen type enters with an additional +1/+1 counter on it.", 2, 1);
        internal static CardDefinition RoamingThrone => MockDecks.Card("Roaming Throne", "{4}", "Artifact Creature — Golem", "Ward {2}\nAs this creature enters, choose a creature type.\n" +
            "This creature is the chosen type in addition to its other types.\nIf a triggered ability of another creature you control of the chosen type triggers, it triggers an additional time.", 4, 4);
        internal static CardDefinition Morophon => MockDecks.Card("Morophon, the Boundless", "{7}", "Legendary Creature — Shapeshifter", "Changeling (This card is every creature type.)\n" +
            "As Morophon enters, choose a creature type.\nSpells of the chosen type you cast cost {W}{U}{B}{R}{G} less to cast. This effect reduces only the amount of colored mana you pay.\n" +
            "Other creatures you control of the chosen type get +1/+1.", 6, 6);
        private static CardDefinition ArcaneAdaptation => MockDecks.Card("Arcane Adaptation", "{2}{U}", "Enchantment", "As this enchantment enters, choose a creature type.\n" +
            "Creatures you control are the chosen type in addition to their other types." + Everywhere);
        private static CardDefinition Conspiracy => MockDecks.Card("Conspiracy", "{3}{B}{B}", "Enchantment", "As this enchantment enters, choose a creature type.\n" +
            "Creatures you control are the chosen type." + Everywhere);
        internal static CardDefinition MaskwoodNexus => Artifact("Maskwood Nexus", "{4}", "Creatures you control are every creature type." + Everywhere +
            "\n{3}, {T}: Create a 2/2 blue Shapeshifter creature token with changeling. (It is every creature type.)");
        internal static CardDefinition KindredDominance => MockDecks.Card("Kindred Dominance", "{5}{B}{B}", "Sorcery", "Choose a creature type. Destroy all creatures that aren't of the chosen type.");
        internal static CardDefinition DistantMelody => MockDecks.Card("Distant Melody", "{3}{U}", "Sorcery", "Choose a creature type. Draw a card for each permanent you control of that type.");
        internal static CardDefinition PactOfTheSerpent => MockDecks.Card("Pact of the Serpent", "{1}{B}{B}", "Sorcery",
            "Choose a creature type. Target player draws X cards and loses X life, where X is the number of creatures they control of the chosen type.");
        internal static CardDefinition KindredSummons => MockDecks.Card("Kindred Summons", "{5}{G}{G}", "Instant", "Choose a creature type. Reveal cards from the top of your library until you " +
            "reveal X creature cards of the chosen type, where X is the number of creatures you control of that type. Put those cards onto the battlefield, then shuffle the rest of the revealed cards into your library.");
        internal static CardDefinition ForTheAncestors => MockDecks.Card("For the Ancestors", "{3}{G}", "Sorcery", "Choose a creature type. Look at the top six cards of your library. " +
            "You may reveal any number of cards of the chosen type from among them and put the revealed cards into your hand. Put the rest on the bottom of your library in a random order.");
        internal static CardDefinition BrassHerald => MockDecks.Card("Brass Herald", "{6}", "Artifact Creature — Golem", "As this creature enters, choose a creature type.\n" +
            "When this creature enters, reveal the top four cards of your library. Put all creature cards of the chosen type revealed this way into your hand and the rest on the bottom of your library in any order.\n" +
            "Creatures of the chosen type get +1/+1.", 2, 2);
        internal static CardDefinition MirrorEntity => MockDecks.Creature("Mirror Entity", "{2}{W}", "Shapeshifter", 1, 1, "Changeling\n" +
            "{X}: Until end of turn, creatures you control have base power and toughness X/X and gain all creature types.");
        internal static CardDefinition KindredDiscovery => MockDecks.Card("Kindred Discovery", "{3}{U}{U}", "Enchantment",
            "As this enchantment enters, choose a creature type.\nWhenever a creature you control of the chosen type enters or attacks, draw a card.");
        private static CardDefinition DoomCannon => Artifact("Doom Cannon", "{6}", ChooseType + "{3}, {T}, Sacrifice a creature of the chosen type: This artifact deals 3 damage to any target.");
        private static CardDefinition Boon => MockDecks.Card("Kindred Boon", "{2}{W}{W}", "Enchantment", "As this enchantment enters, choose a creature type.\n" +
            "{1}{W}: Put a divinity counter on target creature you control of the chosen type.\nEach creature you control with a divinity counter on it has indestructible.");
        private static CardDefinition Halfling => MockDecks.Creature("Delighted Halfling", "{G}", "Halfling Citizen", 1, 2,
            "{T}: Add {C}.\n{T}: Add one mana of any color. Spend this mana only to cast a legendary spell, and that spell can't be countered.");

        /// <summary>Everything here that is not a legend or a land, for the games that bots play with them.</summary>
        internal static IReadOnlyList<CardDefinition> Deck => new[]
        {
            Banner, HeraldsHorn, BannerOfKinship, MetallicMimic, RoamingThrone, ArcaneAdaptation, Conspiracy, MaskwoodNexus, KindredDominance, DistantMelody, PactOfTheSerpent,
            KindredSummons, ForTheAncestors, BrassHerald, MirrorEntity, KindredDiscovery, DoomCannon, Boon, Halfling, Changeling, Elf, Goblin
        };

        private static List<string> Missing(CardDefinition card) => DeckCoverageReport.Create("One card", new[] { card }).Cards.Single().UnimplementedLines.ToList();

        /// <summary>Casts something and answers its question.</summary>
        private static CardInstance Resolve(TestGame game, CardDefinition card, string mana, string type, params GameTarget[] targets)
        {
            var instance = game.Resolve(0, card, mana, targets);
            game.Choose(ChoiceType.CreatureType, type, 0);
            return instance;
        }

        /// <summary>Moves cards of player 0's library to the top, in this order.</summary>
        private static void PutOnTop(TestGame game, params CardInstance[] cards)
        {
            var library = game.Player(0).MutableZone(ZoneType.Library);
            library.RemoveAll(cards.Contains);
            library.InsertRange(0, cards);
        }

        // ---------------------------------------------------------------- What is understood

        [Test]
        public void TheseCardsWorkCompletely()
        {
            foreach (var card in Deck.Concat(new[] { CavernOfSouls, SecludedCourtyard, ThreeTreeCity, Morophon })) Assert.That(Missing(card), Is.Empty, card.Name);
        }

        [TestCase("Creature", "As this creature enters, choose a basic land type.\nLands you control are the chosen type in addition to their other types.")]
        [TestCase("Artifact", "As this artifact enters, choose a color and a creature type.\nCreatures of the chosen type get +1/+1.")]
        [TestCase("Creature", "As this creature enters, an opponent chooses a creature type.\nCreatures of the chosen type get +1/+1.")]
        [TestCase("Enchantment", "As this enchantment enters, choose Island or Swamp.\nWhenever a land of the chosen type enters, you gain 1 life.")]
        public void OtherChoicesAreReportedWithEverythingThatNeedsThem(string typeLine, string text)
        {
            Assert.That(Missing(MockDecks.Card("Test Card", "{G}", typeLine, text, 2, 2)), Is.EqualTo(text.Split('\n')));
        }

        [Test]
        public void ACardNameIsNotACreatureType()
        {
            var card = MockDecks.Card("Test Card", "{G}", "Artifact", "As this artifact enters, choose a nonland card name.\nSpells of the chosen type cost {1} less to cast.");
            Assert.That(Missing(card), Is.EqualTo(new[] { "Spells of the chosen type cost {1} less to cast." }));
        }

        [TestCase("Artifact", "Creatures you control of the chosen type get +1/+1.")]
        [TestCase("Sorcery", "Destroy all creatures of that type.")]
        [TestCase("Sorcery", "Choose a creature type.")]
        [TestCase("Sorcery", "Choose a creature type. Destroy target creature of the chosen type.")]
        [TestCase("Creature", "Creatures of the creature type of your choice get +1/+1.")]
        [TestCase("Creature", "Creatures you control have flying. The same is true for creature spells you control and creature cards you own that aren't on the battlefield.")]
        [TestCase("Creature", "When this creature enters, create a token named Volo with \"As this creature enters, choose a creature type.\"")]
        [TestCase("Creature", "Other creatures you control that share a creature type with this creature get +1/+1.")]
        public void WordingsThatChooseNothingAreReported(string typeLine, string text)
        {
            Assert.That(Missing(MockDecks.Card("Test Card", "{G}", typeLine, text, 2, 2)), Is.EqualTo(new[] { text }));
        }

        // ---------------------------------------------------------------- Choosing

        [Test]
        public void EveryCreatureTypeIsOfferedAndTheLikelyOnesComeFirst()
        {
            var game = new TestGame().Main();
            game.Put(0, Goblin, ZoneType.Library);
            game.Put(0, Elf, ZoneType.Hand);
            game.Put(0, MockDecks.Creature("Other Elf", "{G}", "Elf", 1, 1), ZoneType.Graveyard);
            game.Put(1, MockDecks.Creature("Zombie", "{B}", "Zombie", 1, 1));
            game.Put(1, MockDecks.Creature("Hidden Dragon", "{R}", "Dragon", 1, 1), ZoneType.Hand);
            game.Resolve(0, Banner, "CCCCC");

            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CreatureType));
            Assert.That(game.Options.Take(6), Is.EqualTo(new[] { "Elf", "Goblin", "Warrior", "Zombie", "Advisor", "Aenar" }), "An opponent's hand must not show.");
            Assert.That(game.Options.Count, Is.EqualTo(377).And.EqualTo(game.Options.Distinct().Count()));
            Assert.That(game.Options, Has.Member("Time Lord").And.Member("Assembly-Worker").And.No.Member("Equipment").And.No.Member("Forest"));
        }

        [Test]
        public void TheChoiceStaysUntilThePermanentLeaves()
        {
            var game = new TestGame().Main();
            var banner = Resolve(game, Banner, "CCCCC", "Elf");
            Assert.That(banner.ChosenType, Is.EqualTo("Elf"));
            Assert.That(game.Engine.Log, Has.Some.Contains("chooses Elf for Vanquisher's Banner"));
            Assert.That(CardNotes.Get(game.State, banner, TableGame.You), Has.Member("chose Elf"), "Players can see it at the table.");
            game.Resolve(0, TestCards.ChaosWarp, "RRR", TestGame.On(banner));
            Assert.That(banner.ChosenType, Is.Null);
        }

        [Test]
        public void SomeCardsOfferOnlyAFewTypes()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Artifact("Pennant", "{1}", "As this artifact enters, choose Elemental, Elf, or Treefolk.\nWhenever a permanent you control of the chosen type enters, you gain 1 life."), "C");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Elemental", "Elf", "Treefolk" }));
            game.Choose(ChoiceType.CreatureType, "Elf");
            game.Resolve(0, Elf, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void ACopyChoosesItsOwnType()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Elf);
            var goblin = game.Put(0, Goblin);
            Resolve(game, Artifact("Coat", "{1}", ChooseType + "Creatures you control of the chosen type get +1/+1."), "C", "Elf");
            game.Resolve(0, MockDecks.Card("Copy Artifact", "{1}{U}", "Enchantment", "You may have this enchantment enter as a copy of any artifact on the battlefield."), "UU");
            game.Choose(ChoiceType.Card, "Copy Coat", 0);
            game.Choose(ChoiceType.CreatureType, "Goblin", 0);
            Assert.That((elf.Power, goblin.Power), Is.EqualTo((2, 2)));
        }

        // ---------------------------------------------------------------- Permanents with a chosen type

        [Test]
        public void VanquishersBannerHelpsOnlyTheChosenType()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Elf);
            var goblin = game.Put(0, Goblin);
            var changeling = game.Put(0, Changeling);
            var enemy = game.Put(1, Elf);
            Resolve(game, Banner, "CCCCC", "Elf");
            Assert.That((elf.Power, goblin.Power, changeling.Power, enemy.Power), Is.EqualTo((2, 1, 3, 1)));

            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Goblin, "RR");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            game.Cast(0, Changeling, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1), "A changeling spell is an Elf spell.");
        }

        [Test]
        public void ChosenTypesWorkForMinusesAndForOpponents()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Elf);
            var enemy = game.Put(1, Elf);
            Resolve(game, MockDecks.Creature("Plague Engineer", "{2}{B}", "Phyrexian Carrier", 2, 2, "As this creature enters, choose a creature type.\n" +
                "Creatures of the chosen type your opponents control get -1/-1."), "BBB", "Elf");
            Assert.That((elf.Zone, enemy.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void BannerOfKinshipCountsWhileItEnters()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Elf);
            game.Put(0, Changeling);
            game.Put(0, Goblin);
            game.Put(1, Elf);
            var banner = Resolve(game, BannerOfKinship, "CCCCC", "Elf");
            Assert.That(banner.GetCounters("fellowship"), Is.EqualTo(2));
            Assert.That(elf.Power, Is.EqualTo(3));
        }

        [Test]
        public void HeraldsHornMakesSpellsCheaperAndShowsTheTopCard()
        {
            var game = new TestGame().Main();
            Resolve(game, HeraldsHorn, "CCC", "Elf");
            game.Resolve(0, Elf, "G");
            var goblin = game.Put(0, Goblin, ZoneType.Hand);
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, goblin.InstanceId), "not enough mana");

            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("Forest is on top"));
            Assert.That(game.Options, Is.EqualTo(new[] { "Leave it on top" }), "The player sees the card even though it cannot be taken.");
            game.Choose(0);

            game.AdvanceTo(TurnStep.EndStep, 3);
            var elf = game.Put(0, Elf, ZoneType.Library);
            PutOnTop(game, elf);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            game.Choose(ChoiceType.YesOrNo, "Reveal it", 0);
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void MorophonReducesOnlyColoredMana()
        {
            var game = new TestGame().Main();
            Resolve(game, Morophon, "CCCCCCC", "Elf");
            CardInstance Cast(string cost, string mana) => game.Resolve(0, MockDecks.Creature("Elf " + cost, cost, "Elf", 1, 1), mana);
            Assert.That(Cast("{W}{U}{B}{R}{G}", "").Power, Is.EqualTo(2));
            Assert.That(Cast("{3}{G}{G}", "CCCG").Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Cast("{G/W}{G}{U}", "").Zone, Is.EqualTo(ZoneType.Battlefield));

            var expensive = game.Put(0, MockDecks.Creature("Big Elf", "{3}{G}", "Elf", 1, 1), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.AssertRejected(new CastSpell(0, expensive.InstanceId), "not enough mana");
        }

        [Test]
        public void MetallicMimicGivesCountersToSpellsAndTokens()
        {
            var game = new TestGame().Main();
            var mimic = Resolve(game, MetallicMimic, "CC", "Soldier");
            Assert.That(mimic.Effective.HasType("Soldier") && mimic.Effective.HasType("Shapeshifter"), Is.True);
            Assert.That(mimic.GetCounters(CounterType.PlusOnePlusOne), Is.Zero);
            game.Resolve(0, TestCards.RaiseTheAlarm, "WW");
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Power), Is.EqualTo(new[] { 2, 2 }));
            Assert.That(game.Resolve(0, Goblin, "RR").Power, Is.EqualTo(1));
            Assert.That(game.Resolve(0, Changeling, "GG").Power, Is.EqualTo(3));
            Assert.That(game.Player(0).Battlefield.Count(c => c.GetCounters(CounterType.PlusOnePlusOne) > 0), Is.EqualTo(3));
        }

        [Test]
        public void MimicsThatEnterTogetherDoNotHelpEachOther()
        {
            var game = new TestGame().Main();
            Resolve(game, MetallicMimic, "CC", "Golem");
            var mimic = game.Player(0).Battlefield.Single();
            game.Resolve(0, TestCards.Sorcery("Create two tokens that are copies of target creature."), "G", TestGame.On(mimic));
            game.Choose(ChoiceType.CreatureType, "Shapeshifter", 0);
            game.Choose(ChoiceType.CreatureType, "Shapeshifter", 0);
            Assert.That(game.Player(0).Battlefield.Select(c => c.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(new[] { 0, 0, 0 }));
        }

        [Test]
        public void RoamingThroneDoublesTriggers()
        {
            var game = new TestGame().Main();
            var visionary = MockDecks.Creature("Elvish Visionary", "{1}{G}", "Elf Shaman", 1, 1, "When this creature enters, you gain 1 life.");
            Resolve(game, RoamingThrone, "CCCC", "Elf");
            game.Resolve(0, visionary, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));

            Resolve(game, RoamingThrone, "CCCC", "Elf");
            game.Resolve(0, visionary, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45), "Two of them make it trigger three times.");

            game.Resolve(0, MockDecks.Creature("Goblin Medic", "{R}", "Goblin", 1, 1, "When this creature enters, you gain 1 life."), "R");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            game.Resolve(0, MockDecks.Creature("Careful Elf", "{G}", "Elf", 1, 1, "Whenever another creature you control enters, you gain 1 life. This ability triggers only once each turn."), "G");
            game.Resolve(0, Goblin, "RR");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(47), "Once each turn stays once each turn.");
        }

        [Test]
        public void KindredDiscoveryAndCostsLookAtTheChosenType()
        {
            var game = new TestGame().Main();
            Resolve(game, KindredDiscovery, "UUUUU", "Elf");
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Elf, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));

            var cannon = Resolve(game, DoomCannon, "CCCCCC", "Goblin");
            game.GiveMana(0, "CCC");
            game.AssertRejected(new ActivateAbility(0, cannon.InstanceId, 0, new[] { GameTarget.Player(1) }), "nothing you could sacrifice");
            var goblin = game.Put(0, Goblin);
            game.Submit(new ActivateAbility(0, cannon.InstanceId, 0, new[] { GameTarget.Player(1) }));
            Assert.That(game.Options, Is.EqualTo(new[] { "Sacrifice Plain Goblin", "Cancel" }), "The Elf is safe.");
            game.Choose(0);
            game.PassAround();
            Assert.That((goblin.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 37)));
        }

        [Test]
        public void AnAbilityRemembersTheTypeAfterItsSourceHasLeft()
        {
            var game = new TestGame().Main();
            var elf = game.Put(0, Elf);
            var boon = Resolve(game, Boon, "WWWW", "Elf");
            game.GiveMana(0, "WW");
            game.Submit(new ActivateAbility(0, boon.InstanceId, 0, new[] { TestGame.On(elf) }));
            game.Resolve(0, TestCards.Instant("Destroy target enchantment."), "G", TestGame.On(boon));
            Assert.That(boon.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(elf.GetCounters("divinity"), Is.EqualTo(1), "The Elf is still a legal target.");
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void CavernOfSoulsPaysForTheChosenTypeAndProtectsIt()
        {
            var game = new TestGame().Main();
            var cavern = game.Put(0, CavernOfSouls, ZoneType.Hand);
            game.Submit(new PlayLand(0, cavern.InstanceId));
            game.Choose(ChoiceType.CreatureType, "Elf", 0);
            var green = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == cavern.InstanceId && a.Describe(game.State).Contains("{G}"));
            Assert.That(green.Describe(game.State), Does.Contain("type Elf"));
            game.Submit(green);

            var goblin = game.Put(0, MockDecks.Creature("Green Goblin", "{G}", "Goblin", 1, 1), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, goblin.InstanceId), "not enough mana");
            var elf = game.Cast(0, MockDecks.Creature("Elf", "{G}", "Elf", 1, 1), "");
            var counter = game.Put(1, TestCards.Counterspell, ZoneType.Hand);
            game.Pass();
            game.GiveMana(1, "UU");
            game.Submit(new CastSpell(1, counter.InstanceId, targets: new[] { TestGame.On(elf) }));
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void OtherManaDoesNotProtectTheSpell()
        {
            var game = new TestGame().Main();
            var elf = game.Cast(0, Elf, "GG");
            game.Pass();
            game.Cast(1, TestCards.Counterspell, "UU", TestGame.On(elf));
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SecludedCourtyardPaysForAbilitiesOfTheChosenType()
        {
            var game = new TestGame().Main();
            var courtyard = game.Put(0, SecludedCourtyard, ZoneType.Hand);
            game.Submit(new PlayLand(0, courtyard.InstanceId));
            game.Choose(ChoiceType.CreatureType, "Elf", 0);
            const string pump = "{G}: This creature gets +1/+1 until end of turn.";
            var elf = game.Put(0, MockDecks.Creature("Pumping Elf", "{G}", "Elf", 1, 1, pump));
            var goblin = game.Put(0, MockDecks.Creature("Pumping Goblin", "{G}", "Goblin", 1, 1, pump));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == courtyard.InstanceId && a.Describe(game.State).Contains("{G}")));
            game.AssertRejected(new ActivateAbility(0, goblin.InstanceId, 0), "not enough mana");
            game.Submit(new ActivateAbility(0, elf.InstanceId, 0));
            game.PassAround();
            Assert.That(elf.Power, Is.EqualTo(2));
        }

        [Test]
        public void ThreeTreeCityMakesOneManaPerCreature()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(0, Elf);
            game.Put(0, Goblin);
            var city = game.Put(0, ThreeTreeCity, ZoneType.Hand);
            game.Submit(new PlayLand(0, city.InstanceId));
            game.Choose(ChoiceType.CreatureType, "Elf", 0);
            game.GiveMana(0, "CC");
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == city.InstanceId).ToList();
            Assert.That(ways.Count, Is.EqualTo(6), "Colorless, or one of five colors.");
            game.Submit(ways.Single(a => a.Describe(game.State).Contains("{B}")));
            Assert.That((game.Player(0).ManaPool[ManaType.B], game.Player(0).ManaPool.Total), Is.EqualTo((3, 3)));
        }

        // ---------------------------------------------------------------- Changeling and changed types

        [Test]
        public void AChangelingIsEveryCreatureTypeInEveryZone()
        {
            var game = new TestGame().Main();
            foreach (var zone in new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Library, ZoneType.Graveyard, ZoneType.Exile })
            {
                var looks = game.Put(0, Changeling, zone).Effective;
                Assert.That(new[] { "Elf", "Goblin", "Time Lord", "Shapeshifter", "Creature" }.All(looks.HasType), Is.True, zone.ToString());
                Assert.That(new[] { "Equipment", "Forest", "Artifact", "Aura" }.Any(looks.HasType), Is.False, zone.ToString());
            }
        }

        [Test]
        public void LordsThatNameATypeHelpChangelings()
        {
            var game = new TestGame().Main();
            var changeling = game.Put(0, Changeling);
            game.Put(0, MockDecks.Creature("Goblin Chieftain", "{1}{R}{R}", "Goblin", 2, 2, "Haste\nOther Goblin creatures you control get +1/+1 and have haste."));
            Assert.That((changeling.Power, changeling.HasKeyword(Keyword.Haste)), Is.EqualTo((3, true)));
        }

        [Test]
        public void AChangelingKeepsItsTypesWithoutItsAbilities()
        {
            var game = new TestGame().Main();
            var changeling = game.Put(0, Changeling);
            game.Put(0, TestCards.Enchantment("All creatures lose all abilities."));
            Assert.That(changeling.HasKeyword(Keyword.Changeling), Is.False);
            Assert.That(changeling.Effective.HasType("Elf"), Is.True, "Types are decided before abilities are lost.");
        }

        [Test]
        public void ArcaneAdaptationWorksInAllZonesForItsControllerOnly()
        {
            var game = new TestGame().Main();
            Resolve(game, ArcaneAdaptation, "UUU", "Elf");
            foreach (var zone in new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Library, ZoneType.Graveyard })
            {
                var looks = game.Put(0, Goblin, zone).Effective;
                Assert.That(looks.HasType("Elf") && looks.HasType("Goblin"), Is.True, zone.ToString());
                Assert.That(game.Put(1, Goblin, zone).Effective.HasType("Elf"), Is.False, zone.ToString());
            }
            Assert.That(game.Put(0, TestCards.LightningBolt, ZoneType.Hand).Effective.HasType("Elf"), Is.False);

            Resolve(game, Banner, "CCCCC", "Elf");
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Goblin, "RR");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1), "The Goblin spell is an Elf spell, too.");
        }

        [Test]
        public void ConspiracyReplacesCreatureTypes()
        {
            var game = new TestGame().Main();
            var changeling = game.Put(0, Changeling);
            var construct = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            Resolve(game, Conspiracy, "BBBBB", "Elf");
            Assert.That(changeling.Effective.HasType("Elf") && !changeling.Effective.HasType("Goblin"), Is.True);
            Assert.That(construct.Effective.Types, Is.EquivalentTo(new[] { "Artifact", "Creature", "Elf" }));
            Assert.That(game.Put(0, Goblin, ZoneType.Hand).Effective.HasType("Goblin"), Is.False);
        }

        [Test]
        public void MaskwoodNexusMakesEverythingEveryType()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Goblin);
            var nexus = game.Put(0, MaskwoodNexus);
            Assert.That(goblin.Effective.HasType("Elf") && game.Put(0, Goblin, ZoneType.Graveyard).Effective.HasType("Elf"), Is.True);
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, nexus.InstanceId, 0));
            game.PassAround();
            game.Resolve(0, TestCards.Instant("Destroy target artifact."), "G", TestGame.On(nexus));
            Assert.That(goblin.Effective.HasType("Elf"), Is.False);
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).Effective.HasType("Elf"), Is.True, "The token has changeling itself.");
        }

        [Test]
        public void TypesCanChangeUntilEndOfTurn()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Goblin);
            var entity = game.Put(0, MirrorEntity);
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, entity.InstanceId, 0, x: 3));
            game.PassAround();
            Assert.That((goblin.Power, goblin.Toughness, goblin.Effective.HasType("Elf")), Is.EqualTo((3, 3, true)));

            game.Resolve(0, TestCards.Instant("Target creature gets +3/-1 and loses all creature types until end of turn."), "G", TestGame.On(goblin));
            Assert.That((goblin.Power, goblin.Toughness, goblin.Effective.HasType("Goblin")), Is.EqualTo((6, 2, false)));
            game.Resolve(0, TestCards.Instant("Target creature becomes the creature type of your choice until end of turn."), "G", TestGame.On(entity));
            game.Choose(ChoiceType.CreatureType, "Wall", 0);
            Assert.That(entity.Effective.Types, Is.EquivalentTo(new[] { "Creature", "Wall" }));

            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((goblin.Power, goblin.Effective.HasType("Elf"), goblin.Effective.HasType("Goblin"), entity.Effective.HasType("Elf")), Is.EqualTo((1, false, true, true)));
        }

        [Test]
        public void EquipmentCanMakeSomethingEveryType()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(0, Goblin);
            var stalactite = game.Put(0, MockDecks.Card("Runed Stalactite", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+1 and is every creature type.\nEquip {2}"));
            Assert.That(Missing(stalactite.Definition), Is.Empty);
            stalactite.AttachedToId = goblin.InstanceId;
            Assert.That((goblin.Power, goblin.Effective.HasType("Elf")), Is.EqualTo((2, true)));
        }

        [Test]
        public void AnnieDoublesTriggersOfLegends()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.Enchantment("If a triggered ability of a legendary creature you control triggers, that ability triggers an additional time."));
            game.Resolve(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "When Boss enters, you gain 2 life.", 1, 1), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }

        // ---------------------------------------------------------------- Spells that ask for a type

        [Test]
        public void KindredDominanceSparesTheChosenType()
        {
            var game = new TestGame().Main();
            var cards = new[] { game.Put(0, Elf), game.Put(1, Elf), game.Put(1, Changeling), game.Put(0, Goblin), game.Put(1, Goblin) };
            Resolve(game, KindredDominance, "BBBBBBB", "Elf");
            Assert.That(cards.Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { true, true, true, false, false }));
        }

        [Test]
        public void SpellsCanCountTheChosenType()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Elf);
            for (var i = 0; i < 3; i++) game.Put(1, Elf);
            game.Put(1, Goblin);
            var hand = game.Player(0).Hand.Count;
            Resolve(game, DistantMelody, "UUUU", "Elf");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 2));

            hand = game.Player(1).Hand.Count;
            Resolve(game, PactOfTheSerpent, "BBB", "Elf", GameTarget.Player(1));
            Assert.That((game.Player(1).Hand.Count - hand, game.Player(1).Life), Is.EqualTo((3, 37)), "It counts the creatures of the target.");
        }

        [Test]
        public void KindredSummonsFindsAsManyAsThePlayerHas()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Elf);
            for (var i = 0; i < 3; i++) game.Put(0, Elf, ZoneType.Library);
            var library = game.Player(0).Library.Count;
            Resolve(game, KindredSummons, "GGGGGGG", "Elf");
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsCreature), Is.EqualTo(4));
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(library - 2));
        }

        [Test]
        public void ForTheAncestorsTakesAnyNumber()
        {
            var game = new TestGame().Main();
            var top = new[] { game.Put(0, Elf, ZoneType.Library), game.Put(0, Changeling, ZoneType.Library), game.Put(0, Goblin, ZoneType.Library) };
            PutOnTop(game, top);
            Resolve(game, ForTheAncestors, "GGGG", "Elf");
            Assert.That(game.Options, Is.EqualTo(new[] { "Take Plain Elf", "Take Woodland Changeling", "Take nothing" }));
            game.Choose(ChoiceType.Card, "Plain Elf", 0);
            game.Choose(ChoiceType.Card, "Woodland Changeling", 0);
            Assert.That(top.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Hand, ZoneType.Library }));
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 4), Has.Member(top[2]), "The rest is on the bottom.");
        }

        [Test]
        public void BrassHeraldTakesAllOfThemWithoutAsking()
        {
            var game = new TestGame().Main();
            var top = new[] { game.Put(0, Elf, ZoneType.Library), game.Put(0, Goblin, ZoneType.Library), game.Put(0, Changeling, ZoneType.Library) };
            PutOnTop(game, top);
            Resolve(game, BrassHerald, "CCCCCC", "Elf");
            game.ResolveStack();
            Assert.That(top.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Library, ZoneType.Hand }));
        }
    }
}

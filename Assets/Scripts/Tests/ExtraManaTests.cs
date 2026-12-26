using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// What other cards do to the mana of a permanent that is tapped for it (106.12, 605.4), with the official text and rulings: which type they
    /// add, what the automatic payment knows about them, and in which order they apply (616.1).
    /// </summary>
    public sealed class ExtraManaTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Forest => TestGame.Forest;
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        /// <summary>A spell with this cost that does nothing much.</summary>
        private static CardDefinition Gift(string cost) => MockDecks.Card("Gift for " + cost, cost, "Sorcery", "You gain 1 life.");

        private static TestGame Start(params string[] permanents)
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            foreach (var name in permanents) game.Put(0, Real(name));
            return game;
        }

        private static CardInstance Enchant(TestGame game, CardInstance land, params string[] auras)
        {
            foreach (var aura in auras) Effects(game).Attach(game.Put(0, Real(aura)).InstanceId, land.InstanceId);
            return land;
        }

        /// <summary>The mana in the pool, in the order in which it was made.</summary>
        private static string Pool(TestGame game, int player = 0) => string.Concat(game.Player(player).ManaPool.Units.Select(u => u.Type));

        private static void Tap(TestGame game, CardInstance card, int option = 0) => game.Submit(new TapForMana(0, card.InstanceId, option));

        /// <summary>Whether the game offers to cast this spell and to tap what it takes. If it does, it is cast.</summary>
        private static bool Pays(TestGame game, string cost)
        {
            var spell = game.Put(0, Gift(cost), ZoneType.Hand);
            var action = LegalActionGenerator.GetPlays(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == spell.InstanceId);
            if (action == null) return false;
            game.Submit(action);
            Assert.That(game.State.PendingChoice, Is.Null, "Nobody has to choose what the payment needs.");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
            return true;
        }

        // ---------------------------------------------------------------- Any type that land produced

        // Mirari's Wake: "If tapping a land produces more than one type of mana, you choose one type that was produced and add one mana of that type."
        [TestCase("{U}")]
        [TestCase("{R}")]
        public void MirarisWakeAsksWhichTypeOfABounceLand(string type)
        {
            var game = Start("Mirari's Wake", "Izzet Boilerworks");
            Tap(game, game.Named(0, "Izzet Boilerworks").Single());
            Assert.That(Pool(game), Is.EqualTo("UR"));
            Assert.That(game.Options, Is.EqualTo(new[] { "{U}", "{R}" }));
            game.Say(type);
            Assert.That(Pool(game), Is.EqualTo("UR" + type.Trim('{', '}')));
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [TestCase("{U}{U}{R}", true)]
        [TestCase("{U}{R}{R}", true)]
        [TestCase("{1}{R}{R}", true)]
        [TestCase("{R}{R}{R}", false)]
        [TestCase("{G}{U}{R}", false)]
        [TestCase("{2}{U}{R}", false)]
        public void ThePaymentChoosesTheTypeByItself(string cost, bool isPaid)
        {
            Assert.That(Pays(Start("Mirari's Wake", "Izzet Boilerworks"), cost), Is.EqualTo(isPaid));
        }

        [Test]
        public void TwoSuchCardsChooseSeparately()
        {
            var game = Start("Mirari's Wake", "Zendikar Resurgent", "Izzet Boilerworks");
            Tap(game, game.Named(0, "Izzet Boilerworks").Single());
            game.Say("{R}", "{U}");
            Assert.That(Pool(game), Is.EqualTo("URRU"));
            Assert.That(Pays(Start("Mirari's Wake", "Zendikar Resurgent", "Izzet Boilerworks"), "{U}{R}{R}{R}"), Is.True);
        }

        [Test]
        public void OnlyWhatTheLandMadeCounts()
        {
            // The {G} of Wild Growth is not produced by the land, so Mirari's Wake can only add {U}.
            var game = Start("Mirari's Wake");
            var island = Enchant(game, game.Put(0, MockDecks.BasicLand('U')), "Wild Growth");
            Tap(game, island);
            Assert.That((game.State.PendingChoice, string.Concat(Pool(game).OrderBy(c => c))), Is.EqualTo(((PendingChoice)null, "GUU")));
        }

        [Test]
        public void KinnanAddsManaWithoutTheLimitsOfThePermanent()
        {
            // "The additional mana Kinnan produces won't have any restrictions or riders."
            var game = Start("Kinnan, Bonder Prodigy");
            var stone = game.Put(0, MockDecks.Card("Stone", "{2}", "Artifact", "{T}: Add {C}{C}. Spend this mana only to cast artifact spells."));
            Tap(game, stone);
            Assert.That((Pool(game), game.Player(0).ManaPool.Units.Count(u => u.Restriction == null)), Is.EqualTo(("CCC", 1)));
            Assert.That(Pays(game, "{1}"), Is.True);
        }

        [Test]
        public void RoamingThroneMakesKinnanAddManaTwice()
        {
            // "Whenever you tap a nonland permanent for mana, ..." is a triggered ability of another creature of the chosen type.
            var game = Start("Kinnan, Bonder Prodigy", "Nyxbloom Ancient");
            game.Resolve(0, Real("Roaming Throne"), "CCCC");
            game.Say("Human");
            Tap(game, game.Put(0, MockDecks.Card("Stone", "{2}", "Artifact", "{T}: Add {G}{U}.")));
            // "It produces three times as much" does not trigger, and stays the same.
            game.Say("{G}", "{U}");
            Assert.That((Pool(game), game.State.PendingChoice), Is.EqualTo(("GUGUGUGU", (PendingChoice)null)));
        }

        [Test]
        public void GroundchuckAndDirtbagPayForSpells()
        {
            // Their ability is a mana ability (605.1b), so it does not wait for the stack.
            var game = Start("Groundchuck & Dirtbag");
            game.Put(0, MockDecks.BasicLand('U'));
            Assert.That(Pays(game, "{G}{U}"), Is.True);
        }

        // ---------------------------------------------------------------- One mana of any color

        [Test]
        public void FertileGroundAsksForAColor()
        {
            var game = Start();
            Tap(game, Enchant(game, game.Put(0, Forest), "Fertile Ground"));
            Assert.That((game.State.PendingChoice.Prompt, game.Options.Count), Is.EqualTo(("Fertile Ground: choose a color of mana.", 5)));
            game.Say("{B}");
            Assert.That((Pool(game), game.Engine.Log.Last()), Is.EqualTo(("GB", "Fertile Ground adds {B}.")));
        }

        [TestCase("{G}{U}", true)]
        [TestCase("{1}{W}", true)]
        [TestCase("{2}", true)]
        [TestCase("{U}{U}", false)]
        [TestCase("{C}{G}", false, TestName = "FertileGroundNeverMakesColorless")]
        [TestCase("{2}{G}", false)]
        public void ThePaymentCountsManaOfAnyColor(string cost, bool isPaid)
        {
            var game = Start();
            Enchant(game, game.Put(0, Forest), "Fertile Ground");
            Assert.That(Pays(game, cost), Is.EqualTo(isPaid));
        }

        [Test]
        public void SeveralManaOfAnyColorPayForThreeColors()
        {
            var game = Start();
            Enchant(game, game.Put(0, Forest), "Fertile Ground", "Dawn's Reflection");
            Assert.That(Pays(game, "{W}{U}{B}{G}"), Is.True);
        }

        [Test]
        public void ThePaymentLeavesWhatIsNotNeededInThePool()
        {
            var game = Start();
            Enchant(game, game.Put(0, Forest), "Fertile Ground");
            Assert.That((Pays(game, "{R}"), Pool(game)), Is.EqualTo((true, "G")));
        }

        [Test]
        public void RegalBehemothHelpsOnlyTheMonarch()
        {
            var game = Start("Regal Behemoth");
            game.Put(0, Forest);
            Assert.That(Pays(game, "{G}{U}"), Is.False);
            Effects(game).BecomeMonarch(0);
            Assert.That(Pays(game, "{G}{U}"), Is.True);
        }

        [Test]
        public void ManaOfAnyColorPaysForAFilterLand()
        {
            // The Forest pays {G}. What Fertile Ground adds has to be white or blue, because Mystic Gate needs that for its own ability.
            var game = Start("Mystic Gate");
            Enchant(game, game.Put(0, Forest), "Fertile Ground");
            Assert.That(Pays(game, "{G}{U}{U}"), Is.True);
        }

        [Test]
        public void XCountsTheManaOfAnyColor()
        {
            var game = Start();
            Enchant(game, game.Put(0, Forest), "Fertile Ground");
            var blast = game.Put(0, MockDecks.Card("Blast", "{X}{R}", "Sorcery", "You gain X life."), ZoneType.Hand);
            game.Submit(new CastSpell(0, blast.InstanceId) { TapsForMana = true });
            Assert.That(game.Options, Is.EqualTo(new[] { "X = 0", "X = 1", "Cancel" }));
            game.Say("X = 1");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        // ---------------------------------------------------------------- Mana abilities with X

        [Test]
        public void NyxbloomTriplesTheManaOfAStorageLand()
        {
            var game = Start("Nyxbloom Ancient", "Forsaken Monument", "Mage-Ring Network");
            var network = game.Named(0, "Mage-Ring Network").Single();
            Effects(game).AddCounters(network.InstanceId, "storage", 4);
            game.Use(0, network, "Remove any number");
            game.Say("2");
            // Three times two, and one more {C} from the monument.
            Assert.That((Pool(game), network.GetCounters("storage"), network.IsTapped), Is.EqualTo(("CCCCCCC", 2, true)));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Engine.Log, Does.Contain("P0 taps Mage-Ring Network for {C}{C}{C}{C}{C}{C}{C}."));
        }

        [Test]
        public void MirarisWakeAddsToTheManaForDragons()
        {
            var game = Start("Mirari's Wake", "Crucible of the Spirit Dragon");
            var crucible = game.Named(0, "Crucible of the Spirit Dragon").Single();
            Effects(game).AddCounters(crucible.InstanceId, "storage", 2);
            game.Use(0, crucible, "Remove X");
            game.Say("2", "{R}", "{G}");
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Mirari's Wake: choose a color of mana."));
            Assert.That(game.Options, Is.EqualTo(new[] { "{R}", "{G}" }));
            game.Say("{G}");
            Assert.That((Pool(game), game.Player(0).ManaPool.Units.Count(u => u.Restriction == null)), Is.EqualTo(("RGG", 1)));
        }

        [Test]
        public void RocketsAreTappedForManaAlthoughTheyAreSacrificed()
        {
            // "You must choose the colors of mana Wizard's Rockets produces before its last ability has you draw a card."
            var game = Start("Kinnan, Bonder Prodigy", "Wizard's Rockets");
            var rockets = game.Named(0, "Wizard's Rockets").Single();
            rockets.IsTapped = false;
            game.GiveMana(0, "CC");
            game.Use(0, rockets, "{X}");
            game.Say("2", "{U}", "{B}", "{U}");
            Assert.That((Pool(game), rockets.Zone, game.Player(0).Hand.Count), Is.EqualTo(("UBU", ZoneType.Graveyard, 0)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheDiamondIsNotTapped()
        {
            var game = Start("Nyxbloom Ancient", "Kinnan, Bonder Prodigy", "Lion's Eye Diamond");
            game.Use(0, game.Named(0, "Lion's Eye Diamond").Single(), "Add three mana");
            game.Say("{R}");
            Assert.That((Pool(game), game.State.PendingChoice, game.Engine.Log.Last()), Is.EqualTo(("RRR", (PendingChoice)null, "P0 uses Lion's Eye Diamond for {R}{R}{R}.")));
        }

        [TestCase("{U}", "UUU")]
        [TestCase("{B}", "BB")]
        public void CagedSunAlsoCountsAbilitiesWithoutATapSymbol(string color, string mana)
        {
            // "Whenever a land's ability causes you to add one or more mana of the chosen color". Dreadship Reef is not tapped for this mana.
            var game = Start("Dreadship Reef");
            game.Resolve(0, Real("Caged Sun"), "CCCCCC");
            game.Say("Blue");
            var reef = game.Named(0, "Dreadship Reef").Single();
            Effects(game).AddCounters(reef.InstanceId, "storage", 2);
            game.GiveMana(0, "C");
            game.Use(0, reef, "Remove X");
            game.Say("2", color, color);
            Assert.That((Pool(game), reef.IsTapped), Is.EqualTo((mana, false)));
        }

        // ---------------------------------------------------------------- When it happens

        [Test]
        public void WhatIsSacrificedForTheManaAddsNothing()
        {
            // 106.12a: it triggers when the mana ability resolves, and Vorinclex has been sacrificed by then.
            var game = Start("Vorinclex, Voice of Hunger", "Phyrexian Tower");
            var tower = game.Named(0, "Phyrexian Tower").Single();
            Tap(game, tower, 1);
            Assert.That((Pool(game), game.Named(0, "Vorinclex, Voice of Hunger").Count), Is.EqualTo(("BB", 0)));
        }

        [TestCase("Overabundance")]
        [TestCase("Barbflare Gremlin")]
        public void TheDamageIsAPartOfTheManaAbility(string name)
        {
            // "This card's ability is a mana ability. There is no chance to respond to it in order to prevent the damage."
            var game = Start(name);
            game.Named(0, name).Single().IsTapped = true;
            Tap(game, game.Put(0, Forest));
            Assert.That((Pool(game), game.Player(0).Life, game.State.Stack.Count), Is.EqualTo(("GG", 39, 0)));
        }

        [Test]
        public void ThePaymentDoesNotKillYouWithOverabundance()
        {
            var game = Start("Overabundance");
            for (var i = 0; i < 3; i++) game.Put(0, Forest);
            game.Player(0).Life = 3;
            Assert.That(Pays(game, "{5}"), Is.False);
            Assert.That((Pays(game, "{4}"), game.Player(0).Life), Is.EqualTo((true, 1)));
        }

        // ---------------------------------------------------------------- Which effect applies first

        // 616.1: whoever taps the land applies one effect after the other, and each that applies to what it has become has to be used. Ruling for
        // Damping Sphere: "choose one to apply. After that, determine if any others are applicable."
        [TestCase("Damping Sphere", "Mana Reflection", "{T}: Add {G}.", "C")]
        [TestCase("Damping Sphere", "Mana Reflection", "{T}: Add {G}{G}.", "CC")]
        [TestCase("Damping Sphere", "Nyxbloom Ancient", "{T}: Add {G}.", "C")]
        [TestCase("Damping Sphere", "Nyxbloom Ancient", "{T}: Add {G}{G}.", "CCC")]
        [TestCase("Contamination", "Mana Reflection", "{T}: Add {G}{G}{G}.", "BB")]
        [TestCase("Contamination", "Nyxbloom Ancient", "{T}: Add {G}.", "BBB")]
        [TestCase("Damping Sphere", "Contamination", "{T}: Add {G}{G}.", "B")]
        [TestCase("Contamination", "Damping Sphere", "{T}: Add {G}{G}.", "B")]
        [TestCase("Damping Sphere", "Damping Sphere", "{T}: Add {G}{G}.", "C")]
        public void LandsGiveAsMuchManaAsTheOrderAllows(string first, string second, string text, string mana)
        {
            var game = Start(first, second);
            Tap(game, game.Put(0, Permanent("Land", text, "")));
            Assert.That(Pool(game), Is.EqualTo(mana));
        }

        [Test]
        public void TwoReflectionsAndTheSphereLeaveTwo()
        {
            // The first makes two of one, the sphere one of two, and then the second makes two of that.
            var game = Start("Damping Sphere", "Mana Reflection", "Mana Reflection");
            Tap(game, game.Put(0, Forest));
            Assert.That(Pool(game), Is.EqualTo("CC"));
        }

        [Test]
        public void WhatOthersAddIsNotMultiplied()
        {
            // "If an ability triggers "whenever you tap" something for mana and produces mana, that triggered mana ability won't be affected by Mana Reflection."
            var game = Start("Mana Reflection", "Mirari's Wake");
            Tap(game, Enchant(game, game.Put(0, Forest), "Wild Growth"));
            Assert.That(Pool(game), Is.EqualTo("GGGG"));
        }

        [Test]
        public void ManyMultipliersDoNotFillTheMemory()
        {
            var game = Start(Enumerable.Repeat("Nyxbloom Ancient", 12).ToArray());
            Tap(game, game.Put(0, Forest));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(10_000));
        }

        // ---------------------------------------------------------------- What a land could produce (106.7)

        [Test]
        public void ContaminationCountsForFellwarStone()
        {
            // "take into account any applicable replacement effects that would apply to those lands' mana abilities (such as Contamination's effect, for example)"
            string Colors(TestGame game) => string.Concat(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Select(a => game.State.GetCard(a.CardId)).Where(c => c.Name == "Fellwar Stone")
                .SelectMany(c => c.Effective.ManaOptions.Where(o => ActionRules.GetManaError(game.State, game.Player(0), c, o) == null).SelectMany(o => o.Produces)).Distinct());
            var game = Start("Fellwar Stone");
            game.Put(1, Forest);
            Assert.That(Colors(game), Is.EqualTo("G"));
            game.Put(2, Real("Contamination"));
            Assert.That(Colors(game), Is.EqualTo("B"));
        }

        [Test]
        public void AnAbilityThatMakesNothingNowCouldProduceNothing()
        {
            // 106.7: what the ability "would produce if the ability were to resolve at that time".
            var game = Start("Gaea's Cradle", "Reflecting Pool");
            var pool = game.Named(0, "Reflecting Pool").Single();
            bool CanUse() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == pool.InstanceId);
            Assert.That(CanUse(), Is.False);
            game.Put(0, TestGame.Bear);
            Assert.That(CanUse(), Is.True);
        }

        // ---------------------------------------------------------------- Found by random games

        [Test]
        public void GaddockTeegAllowsToSuspendACardWithoutAManaCost()
        {
            var game = Start();
            game.Put(1, Real("Gaddock Teeg"));
            var vision = game.Put(0, Real("Ancestral Vision"), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.Use(0, vision, "Suspend");
            Assert.That((vision.Zone, vision.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 4)));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>Effects that change what is written on a card (612), with the official text and rulings of the cards that do it.</summary>
    public sealed class TextChangeTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, string text, string type = "Bear") => MockDecks.Card(name, cost, "Creature — " + type, text, 2, 2);
        private static CardDefinition Knight => Creature("Black Knight", "{B}", "Protection from white\nWhenever a black creature enters, you gain 1 life.", "Knight");

        /// <summary>Casts a spell that changes the text of something, and answers its questions.</summary>
        private static void Rewrite(TestGame game, string spell, string mana, CardInstance target, params string[] answers)
        {
            game.Cast(0, Real(spell), mana, On(target));
            game.ResolveStack(answers);
        }

        // ---------------------------------------------------------------- Words

        [TestCase("Destroy target nonblack creature.", "Destroy target nongreen creature.")]
        [TestCase("Blacker deals 1 damage to each Black creature that has protection from black.", "Blacker deals 1 damage to each Green creature that has protection from green.")]
        [TestCase("Create two 2/2 black Zombie creature tokens. Add {B}.", "Create two 2/2 green Zombie creature tokens. Add {B}.")]
        [TestCase("Search your library for a card named Black Lotus or a black card.", "Search your library for a card named Black Lotus or a green card.")]
        public void AColorChangesWhereItStandsForAColor(string text, string expected) =>
            Assert.That(OracleParser.ReplaceWord(WordKind.Color, text, "Blacker", "black", "green"), Is.EqualTo(expected));

        [TestCase("Island", "Forest", "Islandwalk, islandcycling {2}", "Forestwalk, forestcycling {2}")]
        [TestCase("Island", "Forest", "Sacrifice an Island. It gets +1/+1 for each Island and for all Islands.", "Sacrifice a Forest. It gets +1/+1 for each Forest and for all Forests.")]
        [TestCase("Forest", "Island", "Enchant a Forest or a non-Forest land.", "Enchant an Island or a non-Island land.")]
        [TestCase("Plains", "Swamp", "Plains you control and a Plains. Search for a basic Plains card. Plainswalk.", "Swamps you control and a Swamp. Search for a basic Swamp card. Swampwalk.")]
        [TestCase("Swamp", "Plains", "Swamps you control and a Swamp. Swampwalk.", "Plains you control and a Plains. Plainswalk.")]
        [TestCase("Island", "Swamp", "When you control no Islands, sacrifice Island Fish Jasconius.", "When you control no Swamps, sacrifice Island Fish Jasconius.")]
        public void ALandTypeChangesAlsoInOtherWords(string from, string to, string text, string expected) =>
            Assert.That(OracleParser.ReplaceWord(WordKind.BasicLandType, text, "Island Fish Jasconius", from, to), Is.EqualTo(expected));

        // ---------------------------------------------------------------- Permanents

        [Test]
        public void MindBendChangesAColorEverywhereButInTheName()
        {
            var game = new TestGame().Main();
            var knight = game.Put(1, Knight);
            Rewrite(game, "Mind Bend", "U", knight, "black becomes red");
            Assert.That((knight.Name, knight.Face.OracleText), Is.EqualTo(("Black Knight", "Protection from white\nWhenever a red creature enters, you gain 1 life.")));
            game.Resolve(0, Creature("Imp", "{B}", ""), "B");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.Resolve(0, Creature("Goblin", "{R}", ""), "R");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
            // Both words are in it, so either could have been chosen, but no word can become itself.
            Rewrite(game, "Mind Bend", "U", knight, "white becomes blue");
            Assert.That((knight.HasKeyword("Protection from blue"), knight.HasKeyword("Protection from white")), Is.EqualTo((true, false)));
        }

        [Test]
        public void ALandOfAnotherTypeMakesOtherMana()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, MockDecks.BasicLand('G'));
            Rewrite(game, "Magical Hack", "U", forest, "Forest becomes Island");
            Assert.That((forest.Name, forest.Effective.HasType("Island"), forest.Effective.HasType("Forest")), Is.EqualTo(("Forest", true, false)));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Is.EqualTo("{U}"));
        }

        [Test]
        public void WhimOfVolrathIsOverAtTheEndOfTheTurn()
        {
            var game = new TestGame().Main();
            var wurm = game.Put(0, Creature("Wurm", "{G}", "Forestwalk"));
            Rewrite(game, "Whim of Volrath", "U", wurm, "Forest becomes Swamp");
            Assert.That((wurm.HasKeyword("Swampwalk"), wurm.HasKeyword("Forestwalk")), Is.EqualTo((true, false)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((wurm.HasKeyword("Swampwalk"), wurm.HasKeyword("Forestwalk")), Is.EqualTo((false, true)));
        }

        /// <summary>"It will not change any effects that are on the permanent."</summary>
        [Test]
        public void WhatOthersGiveStaysAsItIs()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature("Bear", "{G}", "Protection from red"));
            game.Put(0, MockDecks.Card("Ward", "{W}", "Enchantment", "Creatures you control have protection from red."));
            Rewrite(game, "Sleight of Mind", "U", bear, "red becomes black");
            Assert.That((bear.HasKeyword("Protection from red"), bear.HasKeyword("Protection from black")), Is.EqualTo((true, true)));
        }

        /// <summary>"Can target a card with no appropriate words on it, or even one with no words at all."</summary>
        [Test]
        public void ATextWithoutTheWordsStaysAsItIs()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var cards = game.Player(0).Hand.Count;
            Rewrite(game, "Crystal Spray", "UCC", bear);
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, cards + 1)), "It draws a card anyway.");
        }

        [Test]
        public void TraitDoctoringChangesColorsAndLandTypes()
        {
            var game = new TestGame().Main();
            var drake = game.Put(0, Creature("Drake", "{U}", "Islandwalk, protection from green"));
            game.Cast(0, Real("Trait Doctoring"), "U", On(drake));
            game.PassAround();
            Assert.That(game.Options.Count(), Is.EqualTo(8), "Each word can become four others.");
            game.Say("Island becomes Mountain");
            Assert.That((drake.HasKeyword("Mountainwalk"), drake.HasKeyword("Protection from green")), Is.EqualTo((true, true)));
        }

        // ---------------------------------------------------------------- Creature types

        [Test]
        public void ArtificialEvolutionChangesATypeForGood()
        {
            var game = new TestGame().Main();
            var lord = game.Put(0, Creature("Lord", "{G}", "Other Elf creatures you control get +1/+1.\n{T}: Create a 1/1 green Elf Warrior creature token.", "Elf Druid"));
            var goblin = game.Put(0, Creature("Raider", "{R}", "", "Goblin"));
            game.Cast(0, Real("Artificial Evolution"), "U", On(lord));
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "Druid", "Elf", "Warrior" }));
            game.Say("Elf");
            Assert.That((game.Options.First(), game.Options.Contains("Wall"), game.Options.Contains("Elf")), Is.EqualTo(("Druid", false, false)), "Types that are on the table come first.");
            game.Say("Goblin");
            Assert.That((goblin.Power, lord.Effective.HasType("Goblin"), lord.Effective.HasType("Elf")), Is.EqualTo((3, true, false)));
            // 612.2a: the name of a token is made from the same words.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, lord, "Create");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.Name == "Goblin Warrior" && c.Power == 2), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Spells

        /// <summary>"Changing the text of a spell will not allow you to change the targets. The text change will (probably) cause it to be countered since the targets will be illegal."</summary>
        [Test]
        public void ASpellWithOtherWordsCanLoseItsTarget()
        {
            var game = new TestGame().Main();
            var goblin = game.Put(1, MockDecks.Creature("Goblin", "{R}", "Goblin", 1, 1));
            var blade = game.Cast(0, MockDecks.Card("Blade", "{B}", "Instant", "Destroy target nonblack creature."), "B", On(goblin));
            Rewrite(game, "Glamerdye", "UC", blade, "black becomes red");
            Assert.That((goblin.Zone, blade.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            Assert.That(blade.Face.OracleText, Does.Contain("nonblack"), "In the graveyard it is what is printed on it.");
        }

        [Test]
        public void ASpellDoesWhatIsWrittenOnItWhenItResolves()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, MockDecks.Card("Rally", "{W}", "Sorcery", "Create two 1/1 white Soldier creature tokens."), "W");
            Rewrite(game, "Alter Reality", "UC", spell, "white becomes blue");
            Assert.That(game.Named(0, "Soldier").Select(s => s.Effective.Colors.Single()), Is.EqualTo(new[] { ManaType.U, ManaType.U }));
        }

        /// <summary>"If you change the text of a spell which is to become a permanent, the permanent will retain the text change until the effect wears off."</summary>
        [Test]
        public void APermanentSpellKeepsItsNewText()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, Creature("Bear", "{G}", "Protection from red"), "G");
            Rewrite(game, "Crystal Spray", "UCC", bear, "red becomes white");
            Assert.That((bear.Zone, bear.HasKeyword("Protection from white"), bear.HasKeyword("Protection from red")), Is.EqualTo((ZoneType.Battlefield, true, false)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((bear.HasKeyword("Protection from white"), bear.HasKeyword("Protection from red")), Is.EqualTo((false, true)));
        }

        [Test]
        public void AnAuraSpellNeedsTheOtherLand()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, MockDecks.BasicLand('G'));
            var aura = game.Cast(0, MockDecks.Card("Growth", "{G}", "Enchantment — Aura", "Enchant Forest\nWhenever enchanted Forest is tapped for mana, you gain 1 life."), "G", On(forest));
            Rewrite(game, "Magical Hack", "U", aura, "Forest becomes Plains");
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Whole text boxes (612.5)

        [Test]
        public void ExchangeOfWordsLastsAsLongAsItStays()
        {
            var game = new TestGame().Main();
            var angel = game.Put(1, Creature("Angel", "{W}", "Flying", "Angel"));
            var ape = game.Put(0, Creature("Ape", "{G}", "Trample", "Ape"));
            var words = game.Cast(0, Real("Exchange of Words"), "UUC");
            game.ResolveStack("Angel");
            Assert.That((angel.HasKeyword(Keyword.Flying), angel.HasKeyword(Keyword.Trample), ape.HasKeyword(Keyword.Flying), ape.HasKeyword(Keyword.Trample)), Is.EqualTo((false, true, true, false)));
            Assert.That((angel.Name, angel.Effective.HasType("Angel")), Is.EqualTo(("Angel", true)));
            // What changes later belongs to the new text box, and is still there when both have their own again.
            game.Resolve(0, Instant("Destroy target permanent."), "G", On(words));
            Assert.That((angel.HasKeyword(Keyword.Flying), angel.HasKeyword(Keyword.Trample), ape.HasKeyword(Keyword.Flying), ape.HasKeyword(Keyword.Trample)), Is.EqualTo((true, false, false, true)));
        }

        [Test]
        public void WordsThatChangedBeforeGoAlongWithTheTextBox()
        {
            var game = new TestGame().Main();
            var angel = game.Put(1, Creature("Angel", "{W}", "Protection from red", "Angel"));
            var ape = game.Put(0, Creature("Ape", "{G}", "Protection from green", "Ape"));
            Rewrite(game, "Mind Bend", "U", angel, "red becomes black");
            Rewrite(game, "Mind Bend", "U", ape, "green becomes white");
            game.Cast(0, Real("Exchange of Words"), "UUC");
            game.ResolveStack("Angel");
            Assert.That((angel.Face.OracleText, ape.Face.OracleText), Is.EqualTo(("Protection from white", "Protection from black")));
        }

        /// <summary>"Once the exchange has happened, either of the two creatures leaving the battlefield has no effect on the other creature's text box."</summary>
        [Test]
        public void OneOfTheTwoMayLeave()
        {
            var game = new TestGame().Main();
            var angel = game.Put(1, Creature("Angel", "{W}", "Flying", "Angel"));
            var ape = game.Put(0, Creature("Ape", "{G}", "Trample", "Ape"));
            game.Cast(0, Real("Exchange of Words"), "UUC");
            game.ResolveStack("Angel");
            game.Resolve(0, Instant("Return target creature to its owner's hand."), "G", On(angel));
            Assert.That((ape.HasKeyword(Keyword.Flying), ape.HasKeyword(Keyword.Trample)), Is.EqualTo((true, false)));
            Assert.That(angel.Face.OracleText, Is.EqualTo("Flying"));
        }

        /// <summary>
        /// "If Exchange of Words leaves the battlefield before its enters-the-battlefield ability resolves, the text boxes are never exchanged. ... The same is true if either of the two
        /// creatures becomes an illegal target."
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void NothingIsExchangedWhenItIsTooLate(bool creatureLeaves)
        {
            var game = new TestGame().Main();
            var angel = game.Put(1, Creature("Angel", "{W}", "Flying", "Angel"));
            var ape = game.Put(0, Creature("Ape", "{G}", "Trample", "Ape"));
            var words = game.Cast(0, Real("Exchange of Words"), "UUC");
            game.PassAround();
            game.Say("Angel");
            game.Resolve(0, Instant("Return target permanent to its owner's hand."), "G", On(creatureLeaves ? angel : words));
            game.ResolveStack();
            Assert.That((ape.HasKeyword(Keyword.Flying), ape.HasKeyword(Keyword.Trample)), Is.EqualTo((false, true)));
        }

        [Test]
        public void SpectralShiftWithEntwineChangesTwoThings()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature("Bear", "{G}", "Protection from red, forestwalk"));
            game.GiveMana(0, "UCCC");
            var shift = game.Put(0, Real("Spectral Shift"), ZoneType.Hand);
            game.Submit(new CastSpell(0, shift.InstanceId));
            while (game.State.PendingChoice != null) game.Say(game.Options.First(o => o.Contains("ntwine") || o.Contains("Bear")));
            game.PassAround();
            game.Say("Forest becomes Island");
            game.Say("red becomes green");
            Assert.That(bear.Face.OracleText, Is.EqualTo("Protection from green, islandwalk"));
        }

        /// <summary>What a text says now is not what is copied (707.2).</summary>
        [Test]
        public void ACopyHasThePrintedText()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature("Bear", "{G}", "Protection from red"));
            Rewrite(game, "Mind Bend", "U", bear, "red becomes white");
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(bear));
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(token.HasKeyword("Protection from red"), Is.True);
        }
    }
}

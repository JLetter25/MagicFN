using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Often played cards with costs and rules of their own: cards that are revealed as a cost, attacks and blocks that have to be paid for,
    /// playing from the graveyard or the top of the library, exchanged control, and modes for different players. With the official text.
    /// </summary>
    public sealed class LastStaplesTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Golem => MockDecks.Card("Golem", "{5}", "Artifact Creature — Golem", "", 5, 5);
        private static CardDefinition Relic => MockDecks.Card("Relic", "{2}", "Artifact", "");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Plus(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static string FindError(TestGame game, int player, CardInstance spell, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, targets: targets));

        private static IEnumerable<CastSpell> Casts(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId);

        private static bool CanUse(TestGame game, int player, CardInstance card, string text)
        {
            var abilities = card.Effective.Activated.ToList();
            return LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && abilities[a.AbilityIndex].Text.Contains(text));
        }

        /// <summary>Takes the first answer to every question about a cost.</summary>
        private static void PayCosts(TestGame game)
        {
            while (game.State.PendingChoice != null) game.Choose(0);
        }

        // ---------------------------------------------------------------- Costs

        [Test]
        public void TitansPresenceNeedsAColorlessCreatureInHand()
        {
            var game = Start();
            var (small, large) = (game.Put(1, Creature("Small", "{G}", 5, 5)), game.Put(1, Creature("Large", "{G}", 6, 6)));
            var spell = game.Put(0, Real("Titan's Presence"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            Assert.That(FindError(game, 0, spell, On(small)), Is.Not.Null);
            var golem = game.Put(0, Golem, ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(small) }));
            PayCosts(game);
            game.PassAround();
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Hand));
            game.Cast(0, Real("Titan's Presence"), "CCC", On(large));
            PayCosts(game);
            game.PassAround();
            Assert.That(large.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CalamityOfTheTitansComparesManaValues()
        {
            var game = Start();
            game.Put(0, Golem, ZoneType.Hand);
            var (four, five) = (game.Put(1, Creature("Four", "{3}{G}", 1, 1)), game.Put(1, Creature("Five", "{4}{G}", 1, 1)));
            game.Cast(0, Real("Calamity of the Titans"), "CCCCCC");
            PayCosts(game);
            game.PassAround();
            Assert.That(four.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(five.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ThunderherdMigrationIsCheaperWithADinosaur(bool hasDinosaur)
        {
            var game = Start();
            if (hasDinosaur) game.Put(0, Creature("Rex", "{G}", 1, 1, "Dinosaur"), ZoneType.Hand);
            var spell = game.Put(0, Real("Thunderherd Migration"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            Assert.That(FindError(game, 0, spell) == null, Is.EqualTo(hasDinosaur));
        }

        [Test]
        public void JaradComesBackForASwampAndAForest()
        {
            var game = Start();
            var jarad = game.Put(0, Real("Jarad, Golgari Lich Lord"), ZoneType.Graveyard);
            game.Put(0, MockDecks.BasicLand('G'));
            Assert.That(CanUse(game, 0, jarad, "Sacrifice a Swamp"), Is.False);
            game.Put(0, MockDecks.BasicLand('B'));
            game.Use(0, jarad, "Sacrifice a Swamp");
            PayCosts(game);
            game.PassAround();
            Assert.That(jarad.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Player(0).Battlefield, Is.Empty);
        }

        [Test]
        public void JaradNeedsTwoLandsEvenWithOneThatIsBoth()
        {
            var game = Start();
            var jarad = game.Put(0, Real("Jarad, Golgari Lich Lord"), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Tomb", "", "Land — Swamp Forest", ""));
            Assert.That(CanUse(game, 0, jarad, "Sacrifice a Swamp"), Is.False);
        }

        [Test]
        public void KozilekCountersOnlyWithTheSameManaValue()
        {
            var game = Start();
            var kozilek = game.Put(0, Real("Kozilek, the Great Distortion"));
            var (one, three) = (game.Put(0, Bolt, ZoneType.Hand), game.Put(0, Creature("Three", "{2}{G}", 1, 1), ZoneType.Hand));
            var spell = game.Cast(0, Creature("Trio", "{3}", 3, 3), "CCC");
            var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == kozilek.InstanceId);
            game.Submit(ability);
            PayCosts(game);
            game.PassAround();
            Assert.That(three.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(one.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void KozilekFillsTheHandWhenItIsCast()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(0, Relic, ZoneType.Hand);
            game.Cast(0, Real("Kozilek, the Great Distortion"), "CCCCCCCCCC");
            game.PassAround();
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(7));
        }

        [Test]
        public void SunforgerFindsAndCastsForFree()
        {
            var game = Start();
            var (bear, forger, spell) = (game.Put(0, Bear), game.Put(0, Real("Sunforger")), game.Put(0, Bolt, ZoneType.Library));
            game.GiveMana(0, "CCC");
            game.Use(0, forger, "Equip", On(bear));
            game.PassAround();
            Assert.That(bear.Power, Is.EqualTo(6));
            game.GiveMana(0, "RW");
            game.Use(0, forger, "Unattach");
            Assert.That(bear.Power, Is.EqualTo(2));
            game.ResolveStack("Bolt", "Cast Bolt", "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(CanUse(game, 0, forger, "Unattach"), Is.False);
        }

        [Test]
        public void TransmutationFontWantsThreeDifferentTokens()
        {
            var game = Start();
            var font = game.Put(0, Real("Transmutation Font"));
            var relic = game.Put(0, Relic, ZoneType.Library);
            game.Resolve(0, TestCards.Sorcery("Create a Blood token. Create a Clue token. Create two Food tokens."), "G");
            game.Engine.MoveCard(game.Named(0, "Clue").Single(), ZoneType.Exile);
            game.GiveMana(0, "CCC");
            Assert.That(CanUse(game, 0, font, "Sacrifice three"), Is.False);
            game.Resolve(0, TestCards.Sorcery("Create a Clue token."), "G");
            game.Use(0, font, "Sacrifice three");
            PayCosts(game);
            game.ResolveStack("Relic");
            Assert.That(relic.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void DesperatePleaComparesWithTheSacrificedCreature()
        {
            var game = Start();
            game.Put(0, Creature("Fodder", "{G}", 2, 2));
            var (small, large, enemy) = (game.Put(0, Creature("Low", "{G}", 2, 2), ZoneType.Graveyard), game.Put(0, Creature("High", "{G}", 3, 3), ZoneType.Graveyard), game.Put(1, Bear));
            foreach (var card in new[] { small, large })
            {
                var spell = game.Put(0, Real("Desperate Plea"), ZoneType.Hand);
                game.GiveMana(0, "CB");
                game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(card) }, modes: new[] { 0 }));
                game.Choose(ChoiceType.Card, "Fodder", 0);
                game.PassAround();
                game.Put(0, Creature("Fodder", "{G}", 2, 2));
            }
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(large.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(enemy.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void FoodChainGivesOneMoreThanTheManaValue()
        {
            var game = Start();
            var (chain, bear) = (game.Put(0, Real("Food Chain")), game.Put(0, Bear));
            game.Use(0, chain, "Exile a creature");
            PayCosts(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            var (creature, relic) = (game.Put(0, Golem, ZoneType.Hand), game.Put(0, Relic, ZoneType.Hand));
            Assert.That(FindError(game, 0, relic), Is.Not.Null);
            Assert.That(FindError(game, 0, creature), Is.Not.Null);
            Assert.That(FindError(game, 0, game.Put(0, Creature("Trio", "{3}", 3, 3), ZoneType.Hand)), Is.Null);
        }

        [Test]
        public void QuilledGreatwurmReturnsForSixCounters()
        {
            var game = Start();
            var wurm = game.Put(0, Real("Quilled Greatwurm"), ZoneType.Graveyard);
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            ((IGameEffects)game.Engine).AddCounters(one.InstanceId, CounterType.PlusOnePlusOne, 4);
            ((IGameEffects)game.Engine).AddCounters(two.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "CCCCGG");
            Assert.That(Casts(game, 0, wurm), Is.Empty);
            ((IGameEffects)game.Engine).AddCounters(two.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Submit(Casts(game, 0, wurm).First());
            PayCosts(game);
            game.ResolveStack();
            Assert.That(wurm.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Plus(one) + Plus(two), Is.Zero);
        }

        [Test]
        public void QuilledGreatwurmGrowsWhatHits()
        {
            var game = Start();
            game.Put(0, Real("Quilled Greatwurm"));
            var bear = game.Put(0, Bear);
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Plus(bear), Is.EqualTo(2));
        }

        [Test]
        public void WrensRunHydraReinforcesByX()
        {
            var game = Start();
            var (hydra, bear) = (game.Put(0, Real("Wren's Run Hydra"), ZoneType.Hand), game.Put(0, Bear));
            game.GiveMana(0, "CCCGG");
            var ability = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == hydra.InstanceId);
            game.Submit(new ActivateAbility(0, hydra.InstanceId, ability.AbilityIndex, new[] { On(bear) }, x: 3));
            game.ResolveStack();
            Assert.That(Plus(bear), Is.EqualTo(3));
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void BrighthearthBanneretHelpsElementalsAndWarriors()
        {
            var game = Start();
            game.Put(0, Real("Brighthearth Banneret"));
            var (warrior, both, bear) = (game.Put(0, Creature("Warrior One", "{2}", 1, 1, "Warrior"), ZoneType.Hand), game.Put(0, Creature("Both", "{2}", 1, 1, "Elemental Warrior"), ZoneType.Hand),
                game.Put(0, Creature("Other", "{2}", 1, 1), ZoneType.Hand));
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, warrior), Is.Null);
            Assert.That(FindError(game, 0, both), Is.Null);
            Assert.That(FindError(game, 0, bear), Is.Not.Null);
        }

        // ---------------------------------------------------------------- Attacks and blocks that cost something

        [Test]
        public void ArchangelOfTithesTaxesAttacksWhileUntapped()
        {
            var game = Start();
            var angel = game.Put(1, Real("Archangel of Tithes"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { new AttackDeclaration(one.InstanceId, At(1)) })), Is.Not.Null);
            game.GiveMana(0, "CC");
            game.Attack((one, At(1)), (two, At(1)));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
            Assert.That(angel.IsTapped, Is.False);
        }

        [Test]
        public void ArchangelOfTithesTaxesBlocksWhileAttacking()
        {
            var game = Start();
            var (angel, bear) = (game.Put(0, Real("Archangel of Tithes")), game.Put(0, Bear));
            var blocker = game.Put(1, Bear);
            game.Attack((angel, At(1)), (bear, At(1)));
            game.ResolveStack();
            while (game.State.Decision == DecisionType.Priority) game.Pass();
            var block = new DeclareBlockers(1, new[] { new BlockDeclaration(blocker.InstanceId, bear.InstanceId) });
            Assert.That(ActionRules.GetError(game.State, block), Is.Not.Null);
            game.GiveMana(1, "C");
            game.Submit(block);
            Assert.That(game.Player(1).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void NornsAnnexCanBePaidWithLife()
        {
            var game = Start();
            game.Put(1, Real("Norn's Annex"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("life")) is var i && i >= 0 ? i : 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
            Assert.That(game.State.Combat.Attackers.Count(), Is.EqualTo(1));
        }

        [Test]
        public void WeatheredSentinelsOnlyAttackWhoAttackedYou()
        {
            var game = Start();
            var sentinels = game.Put(0, Real("Weathered Sentinels"));
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((bear, At(0)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { new AttackDeclaration(sentinels.InstanceId, At(2)) })), Is.Not.Null);
            game.Attack((sentinels, At(1)));
            game.ResolveStack();
            Assert.That(sentinels.Power, Is.EqualTo(5));
            Assert.That(sentinels.HasKeyword(Keyword.Indestructible), Is.True);
        }

        // ---------------------------------------------------------------- Rules for everything

        [Test]
        public void MycosynthLatticeMakesEverythingAColorlessArtifact()
        {
            var game = Start();
            var (land, bear, card) = (game.Put(0, Forest), game.Put(1, Bear), game.Put(0, Bolt, ZoneType.Hand));
            game.Put(0, Real("Mycosynth Lattice"));
            Assert.That(land.Effective.HasType("Artifact"), Is.True);
            Assert.That(bear.Effective.HasType("Artifact"), Is.True);
            Assert.That(bear.Effective.Colors, Is.Empty);
            Assert.That(card.Effective.Colors, Is.Empty);
            // Green mana for a red spell.
            game.GiveMana(0, "G");
            Assert.That(FindError(game, 0, card, At(1)), Is.Null);
        }

        [Test]
        public void TekuthalProliferatesTwice()
        {
            var game = Start();
            game.Put(0, Real("Tekuthal, Inquiry Dominus"));
            var bear = game.Put(0, Bear);
            ((IGameEffects)game.Engine).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, TestCards.Sorcery("Proliferate."), "G");
            PayCosts(game);
            Assert.That(Plus(bear), Is.EqualTo(3));
        }

        [Test]
        public void TheChainVeilLetsPlaneswalkersActAgain()
        {
            var game = Start();
            var (veil, walker) = (game.Put(0, Real("The Chain Veil")), game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", "+1: You gain 1 life.")));
            ((IGameEffects)game.Engine).AddCounters(walker.InstanceId, CounterType.Loyalty, 3);
            game.Use(0, walker, "gain 1");
            game.PassAround();
            Assert.That(CanUse(game, 0, walker, "gain 1"), Is.False);
            game.GiveMana(0, "CCCC");
            game.Use(0, veil, "For each planeswalker");
            game.PassAround();
            game.Use(0, walker, "gain 1");
            game.PassAround();
            Assert.That(CanUse(game, 0, walker, "gain 1"), Is.False);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void TheChainVeilHurtsWhoUsesNoPlaneswalker()
        {
            var game = Start();
            game.Put(0, Real("The Chain Veil"));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void GristIsACreatureCardEverywhereElse()
        {
            var game = Start();
            var grist = game.Put(0, Real("Grist, the Hunger Tide"), ZoneType.Graveyard);
            Assert.That(grist.Effective.HasType("Creature"), Is.True);
            Assert.That(grist.Effective.HasType("Insect"), Is.True);
            game.Engine.MoveCard(grist, ZoneType.Battlefield);
            Assert.That(grist.Effective.HasType("Creature"), Is.False);
        }

        [Test]
        public void GristGoesOnWhileItMillsInsects()
        {
            var game = Start();
            var grist = game.Resolve(0, Real("Grist, the Hunger Tide"), "CBG");
            game.PutOnTop(0, Bear);
            game.PutOnTop(0, Creature("Bug", "{G}", 1, 1, "Insect"));
            game.Use(0, grist, "Create a 1/1");
            game.PassAround();
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(2));
            Assert.That(grist.GetCounters(CounterType.Loyalty), Is.EqualTo(5));
        }

        [Test]
        public void ConspicuousSnoopCastsAndBorrowsFromTheTop()
        {
            var game = Start();
            var snoop = game.Put(0, Real("Conspicuous Snoop"));
            var goblin = game.PutOnTop(0, MockDecks.Card("Raider", "{R}", "Creature — Goblin", "{R}: This creature deals 1 damage to any target.", 1, 1));
            game.GiveMana(0, "RR");
            game.Use(0, snoop, "deals 1 damage", At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.Submit(Casts(game, 0, goblin).First());
            game.PassAround();
            Assert.That(goblin.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(CanUse(game, 0, snoop, "deals 1 damage"), Is.False);
            Assert.That(snoop.Effective.Activated.Count(), Is.Zero);
        }
    }
}

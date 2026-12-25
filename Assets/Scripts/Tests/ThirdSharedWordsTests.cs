using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// More wordings that less often played cards share: spells that were cast from somewhere else than the hand, creatures that fight after
    /// something else, detained permanents, protection that keeps what is attached, Equipment that takes its creature with it, upkeep costs that
    /// are something to do, one die more, and mana for X counters. With the official text of real cards.
    /// </summary>
    public sealed class ThirdSharedWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition WhiteBolt => MockDecks.Card("White Bolt", "{W}", "Instant", "White Bolt deals 3 damage to any target.");
        private static CardDefinition BlackBolt => MockDecks.Card("Black Bolt", "{B}", "Instant", "Black Bolt deals 3 damage to any target.");
        private static CardDefinition Cancel => MockDecks.Card("Cancel", "{U}", "Instant", "Counter target spell.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Tutor => MockDecks.Card("Tutor", "{B}", "Sorcery", "Search your library for a card, put it into your hand, then shuffle.");
        private static CardDefinition Memory => MockDecks.Card("Memory", "{3}", "Enchantment", "Each instant and sorcery card in your graveyard has flashback. The flashback cost is equal to that card's mana cost.");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        /// <summary>Casts it from the graveyard, for "if it was cast from anywhere other than your hand".</summary>
        private static CardInstance FromGraveyard(TestGame game, CardDefinition card, string mana, params GameTarget[] targets)
        {
            if (game.Named(0, "Memory").Count == 0) game.Put(0, Memory);
            var spell = game.Put(0, card, ZoneType.Graveyard);
            game.GiveMana(0, mana);
            var option = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId).Option;
            game.Submit(new CastSpell(0, spell.InstanceId, option: option, targets: targets));
            return spell;
        }

        private static string FindError(TestGame game, int player, CardInstance spell, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, targets: targets));

        private static bool CanUse(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId);

        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        // ---------------------------------------------------------------- Cast from somewhere else

        [TestCase(true)]
        [TestCase(false)]
        public void OtterballAnticsGrowsWhenItWasNotCastFromTheHand(bool isFlashback)
        {
            var game = Start();
            if (isFlashback)
            {
                var spell = game.Put(0, Real("Otterball Antics"), ZoneType.Graveyard);
                game.GiveMana(0, "CCCU");
                game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
                game.PassAround();
            }
            else game.Resolve(0, Real("Otterball Antics"), "CU");
            Assert.That(Counters(game.Named(0, "Otter").Single()), Is.EqualTo(isFlashback ? 1 : 0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SeeTheTruthGivesAllThreeCardsFromTheGraveyard(bool isElsewhere)
        {
            var game = Start();
            if (isElsewhere) FromGraveyard(game, Real("See the Truth"), "CU");
            else game.Cast(0, Real("See the Truth"), "CU");
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(isElsewhere ? 3 : 1));
        }

        [Test]
        public void SurgeOfBrillianceCountsOnlySpellsFromElsewhere()
        {
            var game = Start();
            game.Resolve(0, Bolt, "R", At(1));
            FromGraveyard(game, Bolt, "R", At(1));
            game.PassAround();
            FromGraveyard(game, Bolt, "R", At(1));
            game.PassAround();
            game.Resolve(0, Real("Surge of Brilliance"), "CU");
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(2));
        }

        [Test]
        public void ImpendingFluxCountsItselfWhenItComesFromElsewhere()
        {
            var game = Start();
            var elf = game.Put(1, Creature("Tall", "{G}", 1, 9));
            var own = game.Put(0, Creature("Own", "{G}", 1, 9));
            FromGraveyard(game, Real("Impending Flux"), "CCR");
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That(game.Player(3).Life, Is.EqualTo(38));
            Assert.That(elf.DamageMarked, Is.EqualTo(2));
            Assert.That(own.DamageMarked, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HolyPreventsDamageOnlyWhenCastFromExile(bool isFromExile)
        {
            var game = Start();
            var spell = game.Put(0, Real("Ultimate Magic: Holy"), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear);
            if (isFromExile)
            {
                game.GiveMana(0, "CC");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == spell.InstanceId));
                game.Main(1);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }
            game.GiveMana(0, "CCW");
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId);
            game.Submit(cast);
            game.PassAround();
            Assert.That(bear.HasKeyword(Keyword.Indestructible), Is.True);
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(isFromExile ? 40 : 37));
        }

        // ---------------------------------------------------------------- Fights and damage by creatures

        [TestCase(true)]
        [TestCase(false)]
        public void TailSwipeIsStrongerInYourMainPhase(bool isMain)
        {
            var game = Start();
            var mine = game.Put(0, Creature("Mine", "{G}", 2, 5));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            if (!isMain) game.AdvanceTo(TurnStep.EndStep);
            game.Resolve(0, Real("Tail Swipe"), "G", TestGame.On(mine), TestGame.On(theirs));
            Assert.That(theirs.DamageMarked, Is.EqualTo(isMain ? 3 : 2));
            Assert.That(mine.DamageMarked, Is.EqualTo(1));
        }

        [TestCase(3)]
        [TestCase(2)]
        public void BlizzardBrawlNeedsThreeSnowPermanents(int snow)
        {
            var game = Start();
            for (var i = 0; i < snow; i++) game.Put(0, MockDecks.Card("Snowy", "", "Snow Land", "{T}: Add {G}."));
            var mine = game.Put(0, Creature("Mine", "{G}", 2, 2));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 4, 9));
            game.Resolve(0, Real("Blizzard Brawl"), "G", TestGame.On(mine), TestGame.On(theirs));
            Assert.That(theirs.DamageMarked, Is.EqualTo(snow == 3 ? 3 : 2));
            Assert.That(mine.Zone, Is.EqualTo(snow == 3 ? ZoneType.Battlefield : ZoneType.Graveyard));
        }

        [Test]
        public void MoonlightHuntUsesOnlyWolvesAndWerewolves()
        {
            var game = Start();
            game.Put(0, Creature("Wolf", "{G}", 2, 2, "Wolf"));
            game.Put(0, Creature("Werewolf", "{G}", 3, 3, "Human Werewolf"));
            game.Put(0, Creature("Other", "{G}", 4, 4));
            game.Put(1, Creature("Their Wolf", "{G}", 4, 4, "Wolf"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            game.Resolve(0, Real("Moonlight Hunt"), "CG", TestGame.On(theirs));
            Assert.That(theirs.DamageMarked, Is.EqualTo(5));
        }

        [Test]
        public void SignatureSlamCountsTheNewCounterAndOtherModifiedCreatures()
        {
            var game = Start();
            var mine = game.Put(0, Creature("Mine", "{G}", 2, 2));
            var other = game.Put(0, Creature("Counted", "{G}", 1, 1));
            ((IGameEffects)game.Engine).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Put(0, Creature("Plain", "{G}", 4, 4));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            game.Resolve(0, Real("Signature Slam"), "CCG", TestGame.On(mine), TestGame.On(theirs));
            Assert.That(theirs.DamageMarked, Is.EqualTo(5), "3 and 2");
        }

        [Test]
        public void BartzAndBokoLetOtherBirdsDealDamage()
        {
            var game = Start();
            game.Put(0, Creature("Bird", "{W}", 2, 2, "Bird"));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 9));
            game.Resolve(0, Real("Bartz and Boko"), "CCGG");
            game.ResolveStack();
            Assert.That(theirs.DamageMarked, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Detained and switched off

        private static CardDefinition Pinger => MockDecks.Card("Pinger", "{R}", "Creature — Wizard", "{T}: Pinger deals 1 damage to any target.", 1, 1);

        [Test]
        public void LaviniaDetainsUntilYourNextTurnAlsoWhenSheLeaves()
        {
            var game = Start();
            var pinger = game.Put(1, Pinger);
            var rock = game.Put(1, MockDecks.Card("Rock", "{2}", "Artifact", "{T}: Add {C}."));
            var big = game.Put(1, MockDecks.Card("Big Pinger", "{4}{R}", "Creature — Wizard", "{T}: Big Pinger deals 1 damage to any target.", 1, 1));
            var own = game.Put(0, Pinger);
            var lavinia = game.Resolve(0, Real("Lavinia of the Tenth"), "CCCWU");
            game.ResolveStack();
            game.Engine.MoveCard(lavinia, ZoneType.Graveyard);
            var later = game.Put(1, Pinger);
            game.Main(1);
            Assert.That(CanUse(game, 1, pinger), Is.False);
            Assert.That(rock.HasKeyword(Keyword.CannotAttack), Is.True);
            Assert.That(CanUse(game, 1, big), Is.True, "its mana value is 5");
            Assert.That(CanUse(game, 1, later), Is.True, "it was not there");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, 0, own), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanUse(game, 1, pinger), Is.True);
            Assert.That(pinger.HasKeyword(Keyword.CannotBlock), Is.False);
        }

        [Test]
        public void TaxCollectorMakesSpellsOfOpponentsCostMore()
        {
            var game = Start();
            game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Tax Collector"), "CW");
            game.ResolveStack("Tax");
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            var own = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(FindError(game, 0, own, At(1)), Is.Null);
            game.Main(1);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, At(0)), Is.Not.Null);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, At(0)), Is.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, At(0)), Is.Null, "it was only until that player's next turn");
        }

        [TestCase("Petrify")]
        [TestCase("Planar Disruption")]
        public void PetrifiedPermanentsDoNothing(string name)
        {
            var game = Start();
            var pinger = game.Put(1, Pinger);
            var other = game.Put(1, Pinger);
            game.Resolve(0, Real(name), "CW", TestGame.On(pinger));
            game.Main(1);
            Assert.That(CanUse(game, 1, pinger), Is.False);
            Assert.That(CanUse(game, 1, other), Is.True);
            Assert.That(pinger.HasKeyword(Keyword.CannotAttack) && pinger.HasKeyword(Keyword.CannotBlock), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LinvalaNeedsAFullParty(bool isFull)
        {
            var game = Start();
            var pinger = game.Put(1, Pinger);
            game.Put(0, Real("Linvala, Shield of Sea Gate"));
            game.Put(0, Creature("Cleric", "{W}", 1, 1, "Cleric"));
            game.Put(0, Creature("Rogue", "{W}", 1, 1, "Rogue"));
            if (isFull) game.Put(0, Creature("Warrior", "{W}", 1, 1, "Warrior"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            game.Main(1);
            Assert.That(CanUse(game, 1, pinger), Is.EqualTo(!isFull));
        }

        // ---------------------------------------------------------------- Protection that keeps what is attached

        [Test]
        public void FlickeringWardStaysWithProtectionFromWhite()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var ward = game.Cast(0, Real("Flickering Ward"), "W", TestGame.On(bear));
            game.ResolveStack("White");
            Assert.That(ward.Zone, Is.EqualTo(ZoneType.Battlefield));
            var bolt = game.Put(1, WhiteBolt, ZoneType.Hand);
            game.GiveMana(1, "W");
            Assert.That(FindError(game, 0, game.Put(0, Glow, ZoneType.Hand)), Is.Not.Null);
            game.Pass();
            Assert.That(FindError(game, 1, bolt, TestGame.On(bear)), Does.Contain("protection"));
        }

        [Test]
        public void FlickeringWardStillRemovesOtherWhiteAuras()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var petrify = game.Resolve(0, Real("Petrify"), "CW", TestGame.On(bear));
            Assert.That(petrify.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Cast(0, Real("Flickering Ward"), "W", TestGame.On(bear));
            game.ResolveStack("White");
            Assert.That(petrify.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void BenevolentBlessingKeepsOnlyYourAuras()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var own = game.Resolve(0, Real("Flickering Ward"), "W", TestGame.On(bear));
            game.ResolveStack("Black");
            game.Main(1);
            var theirs = game.Resolve(1, Real("Petrify"), "CW", TestGame.On(bear));
            game.GiveMana(0, "CW");
            var blessing = game.Put(0, Real("Benevolent Blessing"), ZoneType.Hand);
            game.Pass();
            Assert.That(game.State.DecisionPlayerId, Is.Not.EqualTo(1));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Submit(new CastSpell(0, blessing.InstanceId, targets: new[] { TestGame.On(bear) }));
            game.ResolveStack("White");
            Assert.That(blessing.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(own.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SpectraWardKeepsAurasButNoColoredEquipment()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, Real("Petrify"), "CW", TestGame.On(bear));
            var sword = game.Put(0, MockDecks.Card("Red Sword", "{R}", "Artifact — Equipment", "Equipped creature gets +1/+0.\nEquip {0}"));
            game.Use(0, sword, "Equip", TestGame.On(bear));
            game.PassAround();
            Assert.That(sword.AttachedToId, Is.EqualTo(bear.InstanceId));
            game.Resolve(0, Real("Spectra Ward"), "CCCWW", TestGame.On(bear));
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(sword.AttachedToId, Is.Null);
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.State.GetCard(bear.InstanceId).Power, Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- Equipment that takes its creature with it

        [Test]
        public void GraftedWargearSacrificesTheCreatureItComesOff()
        {
            var game = Start();
            var first = game.Put(0, TestGame.Bear);
            var second = game.Put(0, TestGame.Bear);
            var gear = game.Put(0, Real("Grafted Wargear"));
            game.Use(0, gear, "Equip", TestGame.On(first));
            game.ResolveStack();
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Use(0, gear, "Equip", TestGame.On(second));
            game.ResolveStack();
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(gear.AttachedToId, Is.EqualTo(second.InstanceId));
        }

        [Test]
        public void GraftedExoskeletonAlsoDoesThatWhenItIsDestroyed()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var gear = game.Put(0, Real("Grafted Exoskeleton"));
            game.GiveMana(0, "CC");
            game.Use(0, gear, "Equip", TestGame.On(bear));
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Shatter", "{R}", "Instant", "Destroy target artifact."), "R", TestGame.On(gear));
            Assert.That(gear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Upkeep costs that are something to do

        [TestCase(true)]
        [TestCase(false)]
        public void BraidOfFireGivesOneManaMoreEachTurn(bool pays)
        {
            var game = Start();
            var braid = game.Put(0, Real("Braid of Fire"));
            ((IGameEffects)game.Engine).AddCounters(braid.InstanceId, "age", 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack(pays ? "Pay" : "Sacrifice");
            Assert.That(braid.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(pays ? 2 : 0));
        }

        [Test]
        public void PhyrexianSoulgorgerEatsAsManyCreaturesAsItHasAge()
        {
            var game = Start();
            var gorger = game.Put(0, Real("Phyrexian Soulgorger"));
            ((IGameEffects)game.Engine).AddCounters(gorger.InstanceId, "age", 1);
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Sacrifice", "Bear", "Bear");
            Assert.That(gorger.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(bears.Count(b => b.Zone == ZoneType.Graveyard), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Dice

        [Test]
        public void WyllIgnoresTheLowestDie()
        {
            // The same seed gives the same dice, so two single rolls show what the double roll has.
            var roll = MockDecks.Card("Toss", "{R}", "Sorcery", "Roll a d20. You gain life equal to the result.");
            var usual = Start();
            usual.State.Random.Next(20);
            usual.Resolve(0, roll, "R");
            var first = usual.Player(0).Life - 40;
            usual.Resolve(0, roll, "R");
            var second = usual.Player(0).Life - 40 - first;

            var game = Start();
            game.State.Random.Next(20);
            var wyll = game.Put(0, Real("Wyll, Blade of Frontiers"));
            game.Resolve(0, roll, "R");
            game.ResolveStack();
            Assert.That(first, Is.Not.EqualTo(second), "the seed has to give two different results");
            Assert.That(game.Player(0).Life - 40, Is.EqualTo(first > second ? first : second));
            Assert.That(Counters(wyll), Is.EqualTo(1), "both dice are one roll");
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void MoltenSlagheapTurnsCountersIntoManaWithoutTheStack()
        {
            var game = Start();
            var heap = game.Put(0, Real("Molten Slagheap"));
            ((IGameEffects)game.Engine).AddCounters(heap.InstanceId, "storage", 3);
            game.GiveMana(0, "C");
            var index = heap.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Remove X"));
            game.Submit(new ActivateAbility(0, heap.InstanceId, index, x: 3));
            Assert.That(game.State.Stack.Count, Is.Zero);
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Say("{B}", "{R}", "{R}");
            Assert.That(heap.GetCounters("storage"), Is.Zero);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.AssertRejected(new ActivateAbility(0, heap.InstanceId, index, x: 1), "");
        }

        [Test]
        public void HazelTapsTokensForAnyColors()
        {
            var game = Start();
            game.Resolve(0, MockDecks.Card("Trio", "{G}", "Sorcery", "Create three 1/1 green Squirrel creature tokens."), "G");
            var hazel = game.Put(0, Real("Hazel of the Rootbloom"));
            hazel.SummoningSickness = false;
            var index = hazel.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Tap X"));
            game.Submit(new ActivateAbility(0, hazel.InstanceId, index, x: 2));
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
            Assert.That(game.Named(0, "Squirrel").Count(t => t.IsTapped), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Copies, costs and choices

        [Test]
        public void ReinforceXPutsXCountersFromTheHand()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var hydra = game.Put(0, Real("Wren's Run Hydra"), ZoneType.Hand);
            game.GiveMana(0, "CCCGG");
            var index = hydra.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Discard"));
            game.Submit(new ActivateAbility(0, hydra.InstanceId, index, new[] { TestGame.On(bear) }, x: 3));
            game.ResolveStack();
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(Counters(bear), Is.EqualTo(3));
        }

        [Test]
        public void SeeDoubleCannotBeCopied()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var fork = MockDecks.Card("Fork", "{R}{R}", "Instant", "Copy target instant or sorcery spell. You may choose new targets for the copy.");
            var see = game.Put(0, Real("See Double"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, see.InstanceId, modes: new[] { 1 }, targets: new[] { TestGame.On(bear) }));
            game.Resolve(0, fork, "RR", TestGame.On(see));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
        }

        [Test]
        public void SeeDoubleMayDoBothAgainstAFullGraveyard()
        {
            var game = Start();
            for (var i = 0; i < 8; i++) game.Put(1, Bolt, ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear);
            var bolt = game.Cast(0, Bolt, "R", At(1));
            var see = game.Put(0, Real("See Double"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, see.InstanceId, modes: new[] { 0, 1 }, targets: new[] { TestGame.On(bolt), TestGame.On(bear) }));
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(154));
        }

        [TestCase("Unbury")]
        [TestCase("Raise the Draugr")]
        public void UnburyReturnsTwoCreaturesOfOneType(string name)
        {
            var game = Start();
            var first = game.Put(0, Creature("First", "{G}", 1, 1, "Elf Druid"), ZoneType.Graveyard);
            var second = game.Put(0, Creature("Second", "{G}", 1, 1, "Human Druid"), ZoneType.Graveyard);
            var third = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var spell = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, "CB");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { TestGame.On(first), TestGame.On(third) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { TestGame.On(first), TestGame.On(second) }));
            game.PassAround();
            Assert.That(first.Zone == ZoneType.Hand && second.Zone == ZoneType.Hand && third.Zone == ZoneType.Graveyard, Is.True);
        }

        [Test]
        public void DocAurlockMakesPlottingCheaper()
        {
            var game = Start();
            var plotted = game.Put(0, MockDecks.Card("Plotted", "{4}{R}", "Sorcery", "Draw a card.\nPlot {3}{R}"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            Assert.That(CanUse(game, 0, plotted), Is.False);
            game.Put(0, Real("Doc Aurlock, Grizzled Genius"));
            Assert.That(CanUse(game, 0, plotted), Is.True);
        }

        [Test]
        public void InquisitiveGlimmerMakesUnlockingCheaper()
        {
            var game = Start();
            var room = game.Put(0, RealTwoFacedCards.Real("Dazzling Theater"));
            Assert.That(room.IsRoom, Is.True);
            game.GiveMana(0, "CW");
            Assert.That(CanUse(game, 0, room), Is.False);
            game.Put(0, Real("Inquisitive Glimmer"));
            Assert.That(CanUse(game, 0, room), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BarrowgoyfMayMillAndTakeACreature(bool mills)
        {
            var game = Start();
            var goyf = game.Put(0, Real("Barrowgoyf"));
            goyf.SummoningSickness = false;
            game.Put(0, Bolt, ZoneType.Graveyard);
            game.PutOnTop(0, TestGame.Bear);
            var before = game.Player(0).Library.Count();
            game.Fight(goyf, At(1));
            game.PassAround();
            game.ResolveStack(mills ? "Yes" : "No");
            if (mills) game.ResolveStack("Bear");
            Assert.That(before - game.Player(0).Library.Count(), Is.EqualTo(mills ? 1 : 0));
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Bear"), Is.EqualTo(mills ? 1 : 0));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void EntwineOfRudeAwakeningDoesBoth()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            land.IsTapped = true;
            var spell = game.Put(0, Real("Rude Awakening"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCGG");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Entwine"));
            game.PassAround();
            Assert.That(land.IsTapped, Is.False);
            Assert.That(game.State.GetCard(land.InstanceId).IsCreature && land.Effective.HasType("Land"), Is.True);
            Assert.That(land.Power, Is.EqualTo(2));
        }

        [Test]
        public void JourneyOfDiscoveryAllowsTwoMoreLands()
        {
            var game = Start();
            var spell = game.Put(0, Real("Journey of Discovery"), ZoneType.Hand);
            game.GiveMana(0, "CCG");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }));
            game.PassAround();
            Assert.That(game.Player(0).LandPlaysRemaining, Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- Rules for a while

        [Test]
        public void AshiokStopsOpponentsFromSearchingTheirOwnLibrary()
        {
            var game = Start();
            game.Put(0, Real("Ashiok, Dream Render"));
            game.PutOnTop(0, TestGame.Bear);
            game.Resolve(0, Tutor, "B");
            Assert.That(game.State.PendingChoice, Is.Not.Null, "your own spells still search");
            game.Choose(0);
            game.Main(1);
            var hand = game.Player(1).Hand.Count();
            game.Resolve(1, Tutor, "B");
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(1).Hand.Count(), Is.EqualTo(hand));
        }

        [Test]
        public void AutumnsVeilStopsOnlyBlueAndBlackSpells()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Autumn's Veil"), "G");
            var spell = game.Cast(0, Glow, "CW");
            game.Pass();
            var black = game.Put(1, BlackBolt, ZoneType.Hand);
            var red = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "BR");
            Assert.That(FindError(game, 1, black, TestGame.On(bear)), Is.Not.Null);
            Assert.That(FindError(game, 1, red, TestGame.On(bear)), Is.Null);
            game.Cast(1, Cancel, "U", TestGame.On(spell));
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void MirriLetsEachOpponentBlockWithOneCreature()
        {
            var game = Start();
            var mirri = game.Put(0, Real("Mirri, Weatherlight Duelist"));
            var bear = game.Put(0, TestGame.Bear);
            foreach (var card in new[] { mirri, bear }) card.SummoningSickness = false;
            var (one, two) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Attack((mirri, At(1)), (bear, At(1)));
            game.ResolveStack();
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(one.InstanceId, mirri.InstanceId), new BlockDeclaration(two.InstanceId, bear.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(one.InstanceId, mirri.InstanceId)));
        }

        [Test]
        public void HopeOfGhirapurSilencesThePlayerItHit()
        {
            var game = Start();
            var hope = game.Put(0, Real("Hope of Ghirapur"));
            hope.SummoningSickness = false;
            game.Fight(hope, At(1));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.Use(0, hope, "Sacrifice", At(1));
            game.ResolveStack();
            game.Main(1);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(1, "RCG");
            Assert.That(FindError(game, 1, bolt, At(0)), Is.Not.Null);
            Assert.That(FindError(game, 1, bear), Is.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, At(0)), Is.Null);
        }

        [Test]
        public void WorldAtWarGivesACombatAfterTheSecondMainPhase()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            bear.SummoningSickness = false;
            game.Resolve(0, Real("World at War"), "CCCRR");
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(bear.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.Zero);
            Assert.That(bear.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.ActivePlayerId, Is.Zero);
        }

        // ---------------------------------------------------------------- Amounts

        [TestCase(true)]
        [TestCase(false)]
        public void AncientCellarspawnTakesTheDifference(bool isFree)
        {
            var game = Start();
            game.Put(0, Real("Ancient Cellarspawn"));
            if (isFree) game.Put(0, MockDecks.Card("Cheap", "{2}", "Artifact", "Creature spells you cast cost {2} less to cast."));
            game.Cast(0, Creature("Giant", "{4}{G}", 5, 5), isFree ? "CCG" : "CCCCG");
            if (isFree) game.Say("P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(isFree ? 38 : 40));
        }

        [Test]
        public void CallForthTheTempestCountsTheOtherSpells()
        {
            var game = Start();
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 30));
            game.Resolve(0, Creature("Giant", "{4}{G}", 5, 5), "CCCCG");
            game.Cast(0, Real("Call Forth the Tempest"), "CCCCCRRR");
            var cast = 5;
            for (var i = 0; i < 60 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.Options.Any(o => o.Contains("nothing"))) game.Choose(game.Options.FindIndex(o => o.Contains("nothing")));
                else game.Choose(0);
            }
            Assert.That(theirs.DamageMarked, Is.EqualTo(cast));
        }

        [Test]
        public void FrayingSanityMillsAsManyAsWentThereThisTurn()
        {
            var game = Start();
            game.Resolve(0, Real("Fraying Sanity"), "CCU", At(1));
            for (var i = 0; i < 3; i++) game.Engine.MoveCard(game.Put(1, TestGame.Bear), ZoneType.Graveyard);
            var before = game.Player(1).Library.Count();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(before - game.Player(1).Library.Count(), Is.EqualTo(3));
        }

        [TestCase(2, true)]
        [TestCase(1, false)]
        public void GenesisHydraTakesOnlyWhatXAllows(int x, bool finds)
        {
            var game = Start();
            var bear = game.PutOnTop(0, TestGame.Bear);
            var hydra = game.Put(0, Real("Genesis Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GG" + new string('C', x));
            game.Submit(new CastSpell(0, hydra.InstanceId, x: x));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack(finds ? "Bear" : "nothing");
            Assert.That(bear.Zone, Is.EqualTo(finds ? ZoneType.Battlefield : ZoneType.Library));
            Assert.That(Counters(hydra), Is.EqualTo(x));
        }

        [Test]
        public void OldStickfingersBuriesXCreatures()
        {
            var game = Start();
            game.PutOnTop(0, TestGame.Bear);
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, TestGame.Bear);
            var stick = game.Put(0, Real("Old Stickfingers"), ZoneType.Hand);
            game.GiveMana(0, "CCBG");
            game.Submit(new CastSpell(0, stick.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard.Count(), Is.EqualTo(2));
            Assert.That(game.State.GetCard(stick.InstanceId).Power, Is.EqualTo(2));
        }

        [Test]
        public void PlumbTheForbiddenIsCopiedForEachCreature()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear);
            var plumb = game.Put(0, Real("Plumb the Forbidden"), ZoneType.Hand);
            game.GiveMana(0, "CB");
            game.Submit(new CastSpell(0, plumb.InstanceId));
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.IndexOf("X = 2")));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(3));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BontuGoesThirdFromTheTop(bool goes)
        {
            var game = Start();
            var bontu = game.Put(0, Real("God-Eternal Bontu"));
            game.Resolve(0, MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature."), "B", TestGame.On(bontu));
            game.ResolveStack(goes ? "Yes" : "No");
            Assert.That(bontu.Zone, Is.EqualTo(goes ? ZoneType.Library : ZoneType.Graveyard));
            if (goes) Assert.That(game.Player(0).Library.ToList().IndexOf(bontu), Is.EqualTo(2).Or.EqualTo(game.Player(0).Library.Count() - 3));
        }

        [Test]
        public void ThousandFacedShadowCopiesAnotherAttackerAfterNinjutsu()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var giant = game.Put(0, Creature("Giant", "{4}{G}", 5, 5));
            foreach (var card in new[] { bear, giant }) card.SummoningSickness = false;
            var shadow = game.Put(0, Real("Thousand-Faced Shadow"), ZoneType.Hand);
            game.Attack((bear, At(1)), (giant, At(1)));
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
            game.GiveMana(0, "CCUU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == shadow.InstanceId));
            game.Say("Bear");
            game.ResolveStack("P1");
            var token = game.Named(0, "Giant").Single(c => c.IsToken);
            Assert.That(token.IsTapped, Is.True);
            Assert.That(game.State.Combat.Attackers.Any(a => a.CardId == token.InstanceId), Is.True);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 11));
        }

        [Test]
        public void RoxannesMeteoriteDealsDamageAndGivesTwoMana()
        {
            var game = Start();
            game.Resolve(0, Real("Roxanne, Starfall Savant"), "CCCRG");
            game.ResolveStack();
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That(game.Named(0, "Meteorite").Single().IsTapped, Is.True);
        }
    }
}

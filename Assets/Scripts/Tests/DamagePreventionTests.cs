using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>Damage that is prevented, wholly or in part, what else happens then, and damage that can't be prevented (615).</summary>
    public sealed class DamagePreventionTests
    {
        private static readonly GameTarget Me = GameTarget.Player(0);

        private static TestGame Game() => new TestGame(2).Main();

        /// <summary>Player 1 casts something, also in the turn of player 0.</summary>
        private static void Theirs(TestGame game, CardDefinition card, string mana, params GameTarget[] targets)
        {
            if (game.State.DecisionPlayerId != 1) game.Pass();
            game.Resolve(1, card, mana, targets);
        }

        private static void Bolt(TestGame game, GameTarget target) => Theirs(game, Real("Lightning Bolt"), "R", target);

        private static void Shock(TestGame game, CardInstance card) => Theirs(game, Instant("This spell deals 2 damage to target creature."), "G", TestGame.On(card));

        private static int Plus(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void Settle(TestGame game)
        {
            for (var i = 0; i < 100 && !game.State.IsGameOver && (game.State.Stack.Count > 0 || game.State.Decision == DecisionType.Choice); i++)
            {
                if (game.State.Decision == DecisionType.Choice) game.Choose(0);
                else game.Pass();
            }
        }

        // ---------------------------------------------------------------- All of it, or a part

        [Test]
        public void SafePassageProtectsYouAndYourCreaturesOnly()
        {
            var game = Game();
            var mine = game.Put(0, Real("Grizzly Bears"));
            var theirs = game.Put(1, Real("Grizzly Bears"));
            game.Resolve(0, Real("Safe Passage"), "WWW");
            Bolt(game, Me);
            Bolt(game, TestGame.On(mine));
            Bolt(game, TestGame.On(theirs));

            Assert.That((game.Player(0).Life, mine.Zone, theirs.Zone), Is.EqualTo((40, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void HealingSalveIsUsedUpByTheDamageItPrevents()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var item = game.Put(0, Real("Healing Salve"), ZoneType.Hand);
            game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, item.InstanceId, targets: new[] { TestGame.On(bears) }, modes: new[] { 1 }));
            game.PassAround();

            Shock(game, bears);
            Assert.That(bears.DamageMarked, Is.Zero);
            Shock(game, bears);
            Assert.That((bears.DamageMarked, bears.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void TempleAltisaurLeavesOneDamageForOtherDinosaurs()
        {
            var game = Game();
            var altisaur = game.Put(0, Real("Temple Altisaur"));
            var other = game.Put(0, MockDecks.Creature("Small Dinosaur", "{G}", "Dinosaur", 2, 2));
            Bolt(game, TestGame.On(other));
            Bolt(game, TestGame.On(altisaur));

            Assert.That((other.DamageMarked, altisaur.DamageMarked), Is.EqualTo((1, 3)));
        }

        [Test]
        public void GiselaHalvesDamageToYouAndDoublesDamageToOpponents()
        {
            var game = Game();
            game.Put(0, Real("Gisela, Blade of Goldnight"));
            Bolt(game, Me);
            Bolt(game, GameTarget.Player(1));

            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((39, 34)));
        }

        /// <summary>616.1: 3 damage is 1 after halving and then 2, but 6 after doubling and then 3.</summary>
        [Test]
        public void WhoeverIsDealtTheDamageGetsTheBetterOrder()
        {
            var game = Game();
            game.Put(1, Real("Gisela, Blade of Goldnight"));
            game.Put(0, Real("Gisela, Blade of Goldnight"));
            Bolt(game, Me);

            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [Test]
        public void FogBankNeitherDealsNorGetsCombatDamage()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var wall = game.Put(1, Real("Fog Bank"));
            game.Fight(bears, GameTarget.Player(1), wall);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((wall.DamageMarked, bears.DamageMarked, wall.Zone), Is.EqualTo((0, 0, ZoneType.Battlefield)));

            Bolt(game, TestGame.On(wall));
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void DovinStopsAPermanentUntilYourNextTurn()
        {
            var game = Game();
            var bears = game.Put(1, Real("Grizzly Bears"));
            var dovin = game.Put(0, Real("Dovin, Hand of Control"));
            game.Submit(new ActivateAbility(0, dovin.InstanceId, 0, new[] { TestGame.On(bears) }));
            game.PassAround();
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(bears));
            Assert.That(bears.DamageMarked, Is.Zero);

            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bears, Me));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Real("Lightning Bolt"), "R", TestGame.On(bears));
            Assert.That(bears.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- The next time

        [Test]
        public void ACircleOfProtectionStopsOneRedSourceOnce()
        {
            var game = Game();
            var circle = game.Put(0, Real("Circle of Protection: Red"));
            game.Put(1, Real("Grizzly Bears"));
            game.Put(1, MockDecks.Creature("Red Goblin", "{R}", "Goblin", 1, 1));
            game.Pass();
            var bolt = game.Cast(1, Real("Lightning Bolt"), "R", Me);
            game.Pass();
            game.GiveMana(0, "C");
            game.Use(0, circle, "red source");
            game.PassAround();
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Choose Lightning Bolt", "Choose Red Goblin" }));
            game.Choose(game.Options.IndexOf("Choose Lightning Bolt"));
            Settle(game);
            Assert.That((bolt.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));

            Bolt(game, Me);
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        // ---------------------------------------------------------------- What happens because of it

        [Test]
        public void SelflessSquireGrowsByWhatItPrevented()
        {
            var game = Game();
            var squire = game.Resolve(0, Real("Selfless Squire"), "WWWW");
            Settle(game);
            Bolt(game, Me);
            Settle(game);

            Assert.That((game.Player(0).Life, Plus(squire)), Is.EqualTo((40, 3)));
        }

        [Test]
        public void SelflessSquireAlsoSeesWhatOtherCardsPrevent()
        {
            var game = Game();
            var squire = game.Put(0, Real("Selfless Squire"));
            game.Put(0, Real("Gisela, Blade of Goldnight"));
            Bolt(game, Me);
            Settle(game);

            Assert.That((game.Player(0).Life, Plus(squire)), Is.EqualTo((39, 2)));
        }

        [Test]
        public void NineLivesCountsEverySourceAndThenItIsOver()
        {
            var game = Game();
            var lives = game.Put(1, Real("Nine Lives"));
            game.Attack((game.Put(0, Real("Grizzly Bears")), GameTarget.Player(1)), (game.Put(0, Real("Grizzly Bears")), GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, lives.GetCounters("incarnation")), Is.EqualTo((40, 2)));

            Effects(game).AddCounters(lives.InstanceId, "incarnation", 6);
            game.Resolve(0, Real("Lightning Bolt"), "R", GameTarget.Player(1));
            Settle(game);
            Assert.That((lives.Zone, game.Player(1).HasLost), Is.EqualTo((ZoneType.Exile, true)));
        }

        /// <summary>Damage from several creatures at the same time takes only one counter away.</summary>
        [Test]
        public void UndergrowthChampionLosesOneCounterForAllDamageAtOnce()
        {
            var game = Game();
            var champion = game.Put(0, Real("Undergrowth Champion"));
            Effects(game).AddCounters(champion.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Fight(champion, GameTarget.Player(1), game.Put(1, Real("Grizzly Bears")), game.Put(1, Real("Grizzly Bears")));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((champion.DamageMarked, Plus(champion)), Is.EqualTo((0, 1)));

            Bolt(game, TestGame.On(champion));
            Assert.That((champion.DamageMarked, Plus(champion)), Is.EqualTo((0, 0)));
            Shock(game, champion);
            Assert.That(champion.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ProteanHydraLosesAHeadForEachDamageAndGrowsTwo()
        {
            var game = Game();
            var hydra = Hydra(game);
            Shock(game, hydra);
            Assert.That((hydra.DamageMarked, Plus(hydra)), Is.EqualTo((0, 2)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(Plus(hydra), Is.EqualTo(6));
        }

        /// <summary>615.12: the damage is dealt, and the counters are removed all the same.</summary>
        [Test]
        public void ProteanHydraLosesItsHeadsAlsoWhenDamageCannotBePrevented()
        {
            var game = Game();
            var hydra = Hydra(game);
            game.Put(1, Real("Leyline of Punishment"));
            Shock(game, hydra);

            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        private static CardInstance Hydra(TestGame game)
        {
            var hydra = game.Put(0, Real("Protean Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGGGG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 4));
            game.PassAround();
            Assert.That(Plus(hydra), Is.EqualTo(4));
            return hydra;
        }

        [Test]
        public void AngelOfSufferingTurnsDamageIntoMilling()
        {
            var game = Game();
            game.Put(0, Real("Angel of Suffering"));
            Bolt(game, Me);

            Assert.That((game.Player(0).Life, game.Player(0).Graveyard.Count), Is.EqualTo((40, 6)));
        }

        [Test]
        public void PantherHabitStrengthensWhoeverWearsIt()
        {
            var game = Game();
            var bears = game.Put(0, Real("Grizzly Bears"));
            var habit = game.Put(0, Real("Panther Habit"));
            habit.AttachedToId = bears.InstanceId;
            game.State.Touch();
            Bolt(game, TestGame.On(bears));

            Assert.That((bears.DamageMarked, Plus(bears), Plus(habit)), Is.EqualTo((0, 3, 0)));
        }

        // ---------------------------------------------------------------- Damage that can't be prevented

        [Test]
        public void SkullcrackGoesThroughSafePassage()
        {
            var game = Game();
            game.Resolve(0, Real("Safe Passage"), "WWW");
            Theirs(game, Real("Skullcrack"), "RR", Me);

            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        [Test]
        public void QuestingBeastMakesOnlyYourCombatDamageCertain()
        {
            var game = Game();
            var beast = game.Put(0, Real("Questing Beast"));
            game.Put(1, Real("Fog Bank"));
            Theirs(game, Real("Safe Passage"), "WWW");
            game.Resolve(0, Real("Lightning Bolt"), "R", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));

            game.Fight(beast, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        /// <summary>702.16e: protection prevents damage, so it does not help against damage that can't be prevented.</summary>
        [TestCase(false, 0)]
        [TestCase(true, 1)]
        public void ProtectionPreventsDamageUnlessThatIsImpossible(bool isCertain, int damage)
        {
            var game = Game();
            var knight = game.Put(0, TestCards.WithStats(MockDecks.Card("Knight", "{W}", "Creature — Knight", "Protection from red"), "2", "4"));
            if (isCertain) game.Put(1, Real("Leyline of Punishment"));
            Theirs(game, MockDecks.Card("Small Fire", "{R}", "Instant", "This spell deals 1 damage to each creature."), "R");

            Assert.That(knight.DamageMarked, Is.EqualTo(damage));
        }

        // ---------------------------------------------------------------- Damage of another kind, and life below 0

        [Test]
        public void EverlastingTormentTurnsDamageIntoCounters()
        {
            var game = Game();
            game.Put(0, Real("Everlasting Torment"));
            var altisaur = game.Put(0, Real("Temple Altisaur"));
            game.Resolve(0, Real("Safe Passage"), "WWW");
            Bolt(game, TestGame.On(altisaur));
            Bolt(game, Me);

            Assert.That((altisaur.GetCounters(CounterType.MinusOneMinusOne), altisaur.DamageMarked, game.Player(0).Life), Is.EqualTo((3, 0, 37)));
        }

        [Test]
        public void PhyrexianUnlifeTurnsDamageIntoPoisonOnceLifeIsGone()
        {
            var game = Game();
            var unlife = game.Put(0, Real("Phyrexian Unlife"));
            Effects(game).ChangeLife(0, -38);
            Bolt(game, Me);
            Assert.That((game.Player(0).Life, game.Player(0).PoisonCounters, game.Player(0).HasLost), Is.EqualTo((-1, 0, false)));

            Bolt(game, Me);
            Assert.That((game.Player(0).Life, game.Player(0).PoisonCounters), Is.EqualTo((-1, 3)));

            game.Engine.MoveCard(unlife, ZoneType.Graveyard);
            game.Pass();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        // ---------------------------------------------------------------- Triggers about something that is so (603.8)

        [Test]
        public void EndrekSahrIsSacrificedForTheSeventhThrull()
        {
            var game = Game();
            var endrek = game.Put(0, Real("Endrek Sahr, Master Breeder"));
            game.Resolve(0, MockDecks.Creature("Big Bear", "{5}{G}", "Bear", 6, 6), "GGGGGG");
            Settle(game);
            Assert.That(endrek.Zone, Is.EqualTo(ZoneType.Battlefield));

            game.Resolve(0, MockDecks.Creature("Tiny Bear", "{G}", "Bear", 1, 1), "G");
            Settle(game);
            Assert.That((endrek.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Graveyard, 7)));
        }
    }
}

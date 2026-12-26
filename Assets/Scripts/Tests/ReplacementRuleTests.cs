using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>What 614 says about replacement effects in general, and about things that cannot happen.</summary>
    public sealed class ReplacementRuleTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        // ---------------------------------------------------------------- An event that never happens (614.7, 614.17c)

        /// <summary>614.7a: a source that would deal 0 damage deals none at all, so there is nothing to add to.</summary>
        [Test]
        public void NothingIsAddedToNoDamage()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Torbran, Thane of Red Fell"));
            var (none, one) = (game.Put(0, MockDecks.Creature("Weak", "{R}", "Goblin", 0, 1)), game.Put(0, MockDecks.Creature("Strong", "{R}", "Goblin", 1, 1)));
            game.Attack((none, GameTarget.Player(1)), (one, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 3));
            Assert.That(game.State.History.Count(e => e.Type == Core.Cards.TriggerType.DealsDamage && e.Card == none), Is.EqualTo(0));
        }

        /// <summary>614.17c: life that cannot be gained is not lost instead.</summary>
        [Test]
        public void WhatCannotHappenIsNotReplaced()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Tainted Remedy"));
            game.Resolve(0, Instant("Target opponent gains 4 life."), "G", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            game.Put(0, Real("Leyline of Punishment"));
            game.Resolve(0, Instant("Target opponent gains 4 life."), "G", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        /// <summary>614.17b and the ruling: "If an effect says that an opponent can't gain life, you can't have that player gain life to pay Invigorate's alternative cost."</summary>
        [Test]
        public void ACostThatCannotHappenCannotBeChosen()
        {
            var game = new TestGame(2).Main();
            game.Put(0, MockDecks.BasicLand('G'));
            var bear = game.Put(0, Bear);
            var first = game.Put(0, Real("Invigorate"), ZoneType.Hand);
            bool IsOffered(CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);
            Assert.That(IsOffered(first), Is.True);
            game.Put(1, Real("Leyline of Punishment"));
            Assert.That(IsOffered(first), Is.False);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, first.InstanceId, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(1).Life), Is.EqualTo((6, 40)));
        }

        /// <summary>"If an effect instead replaces life gain, such as that of Sulfuric Vortex, you may choose to pay the cost even though the cost's action is replaced with nothing."</summary>
        [Test]
        public void ACostThatIsReplacedWithNothingCanBePaid()
        {
            var game = new TestGame(2).Main();
            game.Put(0, MockDecks.BasicLand('G'));
            game.Put(1, Real("Sulfuric Vortex"));
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Invigorate"), ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId));
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(1).Life), Is.EqualTo((6, 40)));
        }

        // ---------------------------------------------------------------- Skipping (614.10)

        /// <summary>614.10a, and the ruling: "Skipping one combat phase won't satisfy all of the effects."</summary>
        [Test]
        public void TwoEffectsSkipTwoCombatPhases()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(1, Bear);
            for (var i = 0; i < 2; i++)
            {
                game.Cast(0, Real("Stonehorn Dignitary"), "WCCC");
                game.ResolveStack();
            }
            for (var turn = 1; turn <= 3; turn++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var next = game.State.Players[1].Life;
                var mine = game.Player(0).Life;
                game.AdvanceTo(TurnStep.EndStep, 1);
                var combats = game.State.History.Count(e => e.Type == Core.Cards.TriggerType.BeginningOfCombat);
                Assert.That(combats, Is.EqualTo(turn < 3 ? 0 : 1), "turn " + turn);
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((mine, next)));
            }
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        /// <summary>"Once a combat phase starts, it can't be skipped." The effect waits for the next one.</summary>
        [Test]
        public void ACombatPhaseThatHasBegunIsNotSkipped()
        {
            var game = new TestGame(2);
            var bear = game.Put(1, Bear);
            var dignitary = game.Put(0, Real("Stonehorn Dignitary"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            game.Pass();
            game.Resolve(0, Instant("Return target creature card from your graveyard to the battlefield."), "G", On(dignitary));
            game.ResolveStack();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.BeginningOfCombat));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, GameTarget.Player(0)));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.History.Any(e => e.Type == Core.Cards.TriggerType.BeginningOfCombat), Is.False);
        }

        /// <summary>614.10a: what waits for the next upkeep waits for the first one that is not skipped.</summary>
        [Test]
        public void WhatIsForASkippedTurnWaitsForTheNextOne()
        {
            var game = new TestGame(2).Main();
            game.Resolve(0, Instant("You gain 1 life. At the beginning of your next upkeep, you lose 5 life."), "G");
            game.Resolve(0, Real("Meditate"), "UCC");
            game.Resolve(0, Real("Meditate"), "UCC");
            var turns = 0;
            while (game.Player(0).Life == 41)
            {
                game.AdvanceTo(TurnStep.EndStep);
                if (game.State.ActivePlayerId == 1) turns++;
                game.AdvanceTo(TurnStep.PrecombatMain);
            }
            Assert.That((turns, game.State.ActivePlayerId, game.Player(0).Life), Is.EqualTo((3, 0, 36)));
        }

        // ---------------------------------------------------------------- Draws (614.11)

        /// <summary>614.11b: what would be done with the drawn card is not done with one that dredge has returned.</summary>
        [Test]
        public void AReplacedDrawLeavesNothingToLookAt()
        {
            var game = new TestGame().Main();
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            var cards = game.Player(0).Hand.Count;
            var seer = game.Put(0, Real("Fa'adiyah Seer"));
            game.Use(0, seer, "Draw a card");
            game.ResolveStack("Dredge");
            Assert.That((imp.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, cards + 1)));
        }

        // ---------------------------------------------------------------- Entering the battlefield (614.12, 614.13)

        /// <summary>614.12b: nobody can promise more than they are able to pay for all lands together.</summary>
        [TestCase(5, 2)]
        [TestCase(4, 2)]
        [TestCase(3, 1)]
        [TestCase(1, 0)]
        public void ShockLandsThatEnterTogetherArePaidTogether(int life, int untapped)
        {
            var game = new TestGame().Main();
            var lands = new[] { game.Put(0, Real("Stomping Ground"), ZoneType.Graveyard), game.Put(0, Real("Stomping Ground"), ZoneType.Graveyard) };
            game.Resolve(0, Instant($"You lose {40 - life} life."), "G");
            game.Cast(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            game.PassAround();
            while (game.State.PendingChoice != null) game.Say(game.Options.First(o => o.Contains("ay")));
            Assert.That((lands.Count(l => l.Zone == ZoneType.Battlefield), lands.Count(l => !l.IsTapped), game.Player(0).Life), Is.EqualTo((2, untapped, life - 2 * untapped)));
        }

        /// <summary>614.13a, and the ruling: "You may sacrifice only creatures that are already on the battlefield."</summary>
        [Test]
        public void DevourTakesNothingThatEntersAtTheSameTime()
        {
            var game = new TestGame().Main();
            var (mycoloth, other) = (game.Put(0, Real("Mycoloth"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            var old = game.Put(0, MockDecks.Creature("Old", "{G}", "Elf", 1, 1));
            game.Cast(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Old")), Is.True);
            Assert.That(game.Options.Any(o => o.Contains("Bear") || o.Contains("Mycoloth")), Is.False);
            game.Say("Old");
            game.ResolveStack();
            Assert.That((mycoloth.Zone, other.Zone, old.Zone, mycoloth.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, 2)));
        }

        /// <summary>614.17d: creatures from graveyards cannot enter, and stay where they are.</summary>
        [Test]
        public void WhatCannotEnterStaysWhereItIs()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Grafdigger's Cage"));
            var (bear, land) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, MockDecks.BasicLand('G'), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield."), "G");
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }
    }
}

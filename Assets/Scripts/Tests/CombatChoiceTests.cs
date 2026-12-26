using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// What a player decides while attackers are declared and combat damage is dealt: exert and enlist, which are optional costs to attack
    /// (508.1g, 701.43, 702.154), and how damage is divided (510.1c to 510.1e, 702.19).
    /// </summary>
    public sealed class CombatChoiceTests
    {
        private static GameTarget At(int player) => GameTarget.Player(player);

        /// <summary>Answers questions with the first of these words that an answer contains, or else with the first answer.</summary>
        private static void Finish(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(wanted.Select(w => game.Options.FindIndex(o => o.Contains(w))).Where(n => n >= 0).DefaultIfEmpty(0).First());
            }
        }

        private static bool Asks(TestGame game, string words) => game.State.PendingChoice?.Prompt.Contains(words) == true;

        // ---------------------------------------------------------------- Exert

        [Test]
        public void ExertIsDecidedWhileAttackersAreDeclared()
        {
            var game = new TestGame().Main();
            var brawler = game.Put(0, Real("Hooded Brawler"));
            var other = game.Put(0, Creature(1, 1, "Whenever this creature attacks, you gain 1 life."));
            game.Attack((other, At(1)), (brawler, At(1)));
            Assert.That((Asks(game, "Exert Hooded Brawler"), game.State.Stack.Count), Is.EqualTo((true, 0)), "It is a cost to attack, and nothing has triggered yet.");
            game.Say("Yes");
            if (game.State.PendingChoice != null) game.Choose(0); // In which order the two abilities go on the stack.
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "\"When you do\" goes on the stack together with abilities that trigger on attacks.");
            Finish(game);
            Assert.That((brawler.Power, brawler.Toughness, game.Player(0).Life), Is.EqualTo((5, 4, 41)));
        }

        [Test]
        public void WithoutExertNothingHappensAndItUntaps()
        {
            var game = new TestGame().Main();
            var brawler = game.Put(0, Real("Hooded Brawler"));
            game.Attack((brawler, At(1)));
            Finish(game, "No");
            Assert.That(brawler.Power, Is.EqualTo(3));
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.False);
        }

        [Test]
        public void AnExertedCreatureStaysTappedInOneUntapStepOfItsController()
        {
            var game = new TestGame().Main();
            var brawler = game.Put(0, Real("Hooded Brawler"));
            game.Attack((brawler, At(1)));
            Finish(game, "Yes");
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.True);
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.False);
        }

        [Test]
        public void ACreatureThatWasBorrowedAndExertedUntapsForItsOwner()
        {
            var game = new TestGame().Main();
            var brawler = game.Put(1, Real("Hooded Brawler"));
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn."), "G", On(brawler));
            game.Attack((brawler, At(2)));
            Finish(game, "Yes");
            Assert.That((brawler.IsTapped, brawler.Power), Is.EqualTo((true, 5)));
            game.Main(1);
            Assert.That((brawler.ControllerId, brawler.IsTapped), Is.EqualTo((1, false)), "It was exerted for the next untap step of player 0, and not of player 1.");
        }

        [Test]
        public void ExertIsOverAfterTheNextUntapStepAlsoForAnUntappedCreature()
        {
            var game = new TestGame().Main();
            var naga = game.Put(0, Creature(2, 2, "Vigilance\nYou may exert this creature as it attacks. When you do, draw a card."));
            game.Attack((naga, At(1)));
            Finish(game, "Yes");
            Assert.That(naga.IsTapped, Is.False);
            game.Main(1);
            game.Main(0);
            Effects(game).SetTapped(naga.InstanceId, true);
            game.Main(1);
            game.Main(0);
            Assert.That(naga.IsTapped, Is.False);
        }

        [Test]
        public void ACreatureCanBeExertedInEachCombatOfATurn()
        {
            var game = new TestGame().Main();
            var (celebrant, brawler) = (game.Put(0, Real("Combat Celebrant")), game.Put(0, Real("Hooded Brawler")));
            game.Attack((celebrant, At(1)), (brawler, At(1)));
            Finish(game, "Yes");
            Assert.That((brawler.Power, brawler.IsTapped, celebrant.IsTapped), Is.EqualTo((5, false, true)));
            Effects(game).SetTapped(celebrant.InstanceId, false);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((celebrant, At(1)), (brawler, At(1)));
            Assert.That(Asks(game, "Exert Hooded Brawler"), Is.True, "Combat Celebrant may not be exerted twice in a turn, but others may.");
            Finish(game, "Yes");
            Assert.That(brawler.Power, Is.EqualTo(7));
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.True);
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.False, "Both times are over in the same untap step.");
        }

        [Test]
        public void EveryWayToExertCountsForWheneverYouExertACreature()
        {
            var game = new TestGame().Main();
            var survivors = game.Put(0, Real("Resolute Survivors"));
            var (sovereign, theirs) = (game.Put(0, Real("Pride Sovereign")), game.Put(1, Real("Pride Sovereign")));
            game.GiveMana(0, "W");
            game.Use(0, sovereign, "Exert");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(3).Life), Is.EqualTo((41, 39, 39)));
            game.Attack((survivors, At(1)));
            Finish(game, "Yes");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 38)));
            game.Main(1);
            game.GiveMana(1, "W");
            game.Use(1, theirs, "Exert");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42), "Only when you exert it.");
        }

        [Test]
        public void ViziersAndScavengersTriggerForEachExertedCreature()
        {
            var game = new TestGame().Main();
            var (vizier, scavenger) = (game.Put(0, Real("Vizier of the True")), game.Put(0, Real("Battlefield Scavenger")));
            var bear = game.Put(1, Bear);
            game.Attack((vizier, At(1)), (scavenger, At(1)));
            Finish(game, "Exert", "Yes", "Bear", "Discard");
            Assert.That((bear.IsTapped, game.Player(0).Graveyard.Count, vizier.IsTapped), Is.EqualTo((true, 2, true)), "Two creatures were exerted, so two cards were discarded.");
        }

        [Test]
        public void ACreatureThatEntersAttackingCannotBeExerted()
        {
            var game = new TestGame().Main();
            var bringer = game.Put(0, Creature(1, 1, "Whenever this creature attacks, you may put a creature card from your hand onto the battlefield tapped and attacking."));
            var brawler = game.Put(0, Real("Hooded Brawler"), ZoneType.Hand);
            game.Attack((bringer, At(1)));
            Finish(game, "Yes", "Hooded");
            Assert.That((brawler.Zone, brawler.Power, brawler.IsTapped), Is.EqualTo((ZoneType.Battlefield, 3, true)));
            game.Main(1);
            game.Main(0);
            Assert.That(brawler.IsTapped, Is.False);
        }

        [Test]
        public void TheTargetOfWhenYouDoIsChosenAfterTheAttackAndSeesTheBoard()
        {
            var game = new TestGame().Main();
            var (trainer, giant) = (game.Put(0, Real("Hydra Trainer")), game.Put(0, Creature(1, 1)));
            Effects(game).AddCounters(giant.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Attack((trainer, At(1)));
            Finish(game, "Yes", "Hydra Trainer");
            Assert.That(trainer.Power, Is.EqualTo(trainer.Face.Power + 3));
        }

        [Test]
        public void StalwartCannotBeBlockedByLittleCreatures()
        {
            var game = new TestGame().Main();
            var (stalwart, bear, giant) = (game.Put(0, Real("Rhonas's Stalwart")), game.Put(1, Bear), game.Put(1, Creature(3, 3)));
            game.Attack((stalwart, At(1)));
            Finish(game, "Yes");
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, stalwart.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(giant.InstanceId, stalwart.InstanceId)));
            Assert.That(stalwart.Power, Is.EqualTo(stalwart.Face.Power + 1));
        }

        [Test]
        public void ThemberchaudFliesAsHeAttacks()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Themberchaud"));
            game.Attack((dragon, At(1)));
            Finish(game, "Yes");
            Assert.That(dragon.HasKeyword(Keyword.Flying), Is.True);
        }

        // ---------------------------------------------------------------- Enlist

        [Test]
        public void OnlyACreatureThatCouldAttackButDoesNotCanBeEnlisted()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Real("Coalition Skyknight"));
            var guard = game.Put(0, Creature(4, 4, "Vigilance"));
            var ready = game.Put(0, Creature(3, 3));
            var tapped = game.Put(0, Creature(5, 5));
            Effects(game).SetTapped(tapped.InstanceId, true);
            game.Resolve(0, MockDecks.Creature("Novice", "{G}", "Human", 6, 6), "G");
            game.Resolve(0, MockDecks.Creature("Sprinter", "{G}", "Human", 2, 2, "Haste"), "G");
            game.Attack((knight, At(1)), (guard, At(1)));
            Assert.That((Asks(game, "tap"), game.State.Stack.Count), Is.EqualTo((true, 0)));
            game.Choose(game.Options.FindIndex(o => o.Contains("Tap") || o.Contains("Yes")));
            Assert.That(string.Join(" | ", game.Options), Does.Contain("3/3").And.Contain("Sprinter").And.Not.Contain("4/4").And.Not.Contain("5/5").And.Not.Contain("Novice"));
            Finish(game, "3/3");
            Assert.That((ready.IsTapped, knight.Power), Is.EqualTo((true, 2 + 3)));
        }

        [Test]
        public void OneCreatureCannotBeEnlistedTwice()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.Put(0, Real("Coalition Skyknight")), game.Put(0, Real("Coalition Skyknight")));
            var giant = game.Put(0, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Attack((one, At(1)), (two, At(1)));
            Finish(game, "Giant", "Tap", "Yes");
            Assert.That((giant.IsTapped, one.Power, two.Power), Is.EqualTo((true, 7, 2)));
        }

        [Test]
        public void EnlistCountsThePowerThatTheCreatureLastHad()
        {
            var game = new TestGame().Main();
            var knight = game.Put(0, Real("Coalition Skyknight"));
            var giant = game.Put(0, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Attack((knight, At(1)));
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Tap") || o.Contains("Giant"))));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Cast(0, Instant("Destroy target creature."), "G", On(giant));
            game.Cast(0, Instant("Target creature gets +2/+0 until end of turn."), "G", On(giant));
            game.ResolveStack();
            Assert.That((giant.Zone, knight.Power), Is.EqualTo((ZoneType.Graveyard, 2 + 7)));
        }

        [Test]
        public void GuardianScriesWhenItEnlists()
        {
            var game = new TestGame().Main();
            var guardian = game.Put(0, Real("Guardian of New Benalia"));
            int Scries() => game.Events.Count(e => e.Text?.Contains("scry 2. resolves") == true);
            game.Attack((guardian, At(1)));
            Finish(game);
            Assert.That(Scries(), Is.EqualTo(0), "There is nobody to enlist.");
            game.Main(1);
            game.Main(0);
            game.Put(0, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Attack((guardian, At(1)));
            Finish(game, "Tap", "Giant");
            Assert.That((Scries(), guardian.Power), Is.EqualTo((1, 2 + 5)));
        }

        [Test]
        public void AradeshHelpsOnlyThoseThatEnlisted()
        {
            var game = new TestGame().Main();
            var (aradesh, knight, bear) = (game.Put(0, Real("Aradesh, the Founder")), game.Put(0, Real("Coalition Skyknight")), game.Put(0, Bear));
            game.Put(0, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            var cards = game.Player(0).Hand.Count;
            game.Attack((knight, At(1)), (bear, At(1)));
            Finish(game, "Tap 1", "Giant", "Aradesh"); // Hers goes on the stack first, so the power is there when it resolves.
            Assert.That((knight.Power, knight.HasKeyword(Keyword.DoubleStrike), bear.HasKeyword(Keyword.DoubleStrike), game.Player(0).Hand.Count - cards), Is.EqualTo((7, true, false, 1)));
            Assert.That(aradesh.IsTapped, Is.False);
        }

        // ---------------------------------------------------------------- Combat damage

        private static TestGame StartToDivide() => new TestGame(options: new GameOptions { AutoAssignDamage = false }).Main();
        private static CardDefinition Named(string name, int power, int toughness, string text = "") => MockDecks.Creature(name, "{G}", "Beast", power, toughness, text);
        private static List<AssignDamage> Offers(TestGame game) => LegalActionGenerator.GetLegalActions(game.State, game.State.DecisionPlayerId).OfType<AssignDamage>().ToList();
        private static void DivideByHand(TestGame game) => game.Submit(Offers(game).Single(a => a.Parts.Count == 0));

        [Test]
        public void WithTrampleTheOnlyBlockerCanGetMoreThanItNeeds()
        {
            var game = StartToDivide();
            var (rhino, wall) = (game.Put(0, Named("Rhino", 6, 6, "Trample")), game.Put(1, Named("Wall", 0, 4)));
            game.Fight(rhino, At(1), wall);
            game.PassAround();
            Assert.That(Offers(game).Select(o => string.Join("+", o.Parts.Select(p => p.Amount))), Is.EqualTo(new[] { "4+2", "6", "" }), "The usual way, all to the blocker, or as you like.");
            DivideByHand(game);
            Assert.That((game.State.PendingChoice.Prompt, string.Join(", ", game.Options)), Is.EqualTo(("Rhino: how much of the 6 damage goes on to P1?", "0 for P1, 1 for P1, 2 for P1, Cancel")));
            game.Say("1 for P1");
            Assert.That((game.Player(1).Life, wall.DamageMarked, wall.Zone), Is.EqualTo((39, 0, ZoneType.Graveyard)));
            Assert.That(game.Events.OfType<DamageDealt>().Any(d => d.Amount == 5), Is.True);
        }

        /// <summary>This happens when the time of a player runs out in the middle of it.</summary>
        [Test]
        public void ABotThatTakesOverDividesInTheUsualWay()
        {
            var game = StartToDivide();
            var (rhino, wall) = (game.Put(0, Named("Rhino", 6, 6, "Trample")), game.Put(1, Named("Wall", 0, 4)));
            game.Fight(rhino, At(1), wall);
            game.PassAround();
            DivideByHand(game);
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CombatDamage));
            for (var i = 0; i < 3 && wall.Zone == ZoneType.Battlefield; i++) game.Submit(new BasicBot(0).Choose(game.State));
            Assert.That((game.Player(1).Life, wall.Zone), Is.EqualTo((38, ZoneType.Graveyard)));
        }

        [Test]
        public void ABlockerThatNeedsEverythingLeavesNothingToChoose()
        {
            var game = StartToDivide();
            var (rhino, wall) = (game.Put(0, Named("Rhino", 4, 6, "Trample")), game.Put(1, Named("Wall", 0, 4)));
            game.Fight(rhino, At(1), wall);
            game.PassAround();
            Assert.That((game.State.Decision == DecisionType.AssignDamage, wall.Zone, game.Player(1).Life), Is.EqualTo((false, ZoneType.Graveyard, 40)));
        }

        [Test]
        public void WhatGoesOnToThePlayerLeavesEnoughForEveryBlocker()
        {
            var game = StartToDivide();
            var rhino = game.Put(0, Named("Rhino", 9, 9, "Trample"));
            var (wall, bear) = (game.Put(1, Named("Wall", 0, 4)), game.Put(1, Named("Bear", 2, 2)));
            game.Fight(rhino, At(1), wall, bear);
            game.PassAround();
            DivideByHand(game);
            Assert.That(game.Options.Take(4), Is.EqualTo(new[] { "0 for P1", "1 for P1", "2 for P1", "3 for P1" }));
            game.Say("1 for P1");
            Assert.That(game.Options, Is.EqualTo(new[] { "4 for Wall (lethal)", "5 for Wall", "6 for Wall", "Cancel" }), "The bear needs 2 of the other 8.");
            game.Say("5 for Wall");
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            Assert.That(game.Events.OfType<DamageDealt>().Select(d => d.Amount).OrderBy(n => n), Is.EqualTo(new[] { 1, 2, 3, 5 }), "5 to the wall, 3 to the bear, 1 to the player, and 2 from the bear.");
        }

        [Test]
        public void WithoutTrampleTheBlockersCanGetAnyPart()
        {
            var game = StartToDivide();
            var giant = game.Put(0, Named("Giant", 3, 9));
            var blockers = new[] { game.Put(1, Named("Ant", 0, 4)), game.Put(1, Named("Bee", 0, 4)), game.Put(1, Named("Cat", 0, 4)) };
            game.Fight(giant, At(1), blockers);
            game.PassAround();
            DivideByHand(game);
            Assert.That(game.Options.Count, Is.EqualTo(5), "0 to 3, and Cancel.");
            game.Say("1 for Ant");
            game.Say("1 for Bee");
            Assert.That(blockers.Select(b => b.DamageMarked), Is.EqualTo(new[] { 1, 1, 1 }));
        }

        [Test]
        public void CancelLeadsBackToTheUsualDivisions()
        {
            var game = StartToDivide();
            var (rhino, wall) = (game.Put(0, Named("Rhino", 6, 6, "Trample")), game.Put(1, Named("Wall", 0, 4)));
            game.Fight(rhino, At(1), wall);
            game.PassAround();
            DivideByHand(game);
            game.Say("Cancel");
            Assert.That((game.State.Decision, game.State.AssigningCardId), Is.EqualTo((DecisionType.AssignDamage, (int?)rhino.InstanceId)));
            game.Submit(Offers(game)[0]);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void ABlockerDividesAmongTheAttackersThatItBlocks()
        {
            var game = StartToDivide();
            var guard = game.Put(1, Creature(4, 9, "This creature can block an additional creature each combat."));
            var (ant, bee) = (game.Put(0, Named("Ant", 1, 4)), game.Put(0, Named("Bee", 1, 4)));
            game.Attack((ant, At(1)), (bee, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(guard.InstanceId, ant.InstanceId), new BlockDeclaration(guard.InstanceId, bee.InstanceId)));
            game.PassAround();
            Assert.That((game.State.Decision, game.State.DecisionPlayerId), Is.EqualTo((DecisionType.AssignDamage, 1)));
            DivideByHand(game);
            game.Say("3 for Ant");
            Assert.That((ant.DamageMarked, bee.DamageMarked), Is.EqualTo((3, 1)));
        }

        [Test]
        public void DeathtouchNeedsOneForEachBlocker()
        {
            var game = StartToDivide();
            var snake = game.Put(0, Named("Snake", 5, 5, "Trample, deathtouch"));
            var (wall, tower) = (game.Put(1, Named("Wall", 0, 4)), game.Put(1, Named("Tower", 0, 8)));
            game.Fight(snake, At(1), wall, tower);
            game.PassAround();
            DivideByHand(game);
            Assert.That(game.Options[3], Is.EqualTo("3 for P1"));
            game.Say("3 for P1");
            Assert.That((game.Player(1).Life, wall.Zone, tower.Zone), Is.EqualTo((37, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void TheTableAsksAboutPlainTrampleOnlyWhenYouStopEverywhere()
        {
            foreach (var stops in new[] { false, true })
            {
                var test = new TestGame(2, options: new GameOptions { AutoAssignDamage = false }).Main();
                var (rhino, wall) = (test.Put(0, Named("Rhino", 6, 6, "Trample")), test.Put(1, Named("Wall", 0, 4)));
                test.Fight(rhino, At(1), wall);
                var game = new TableGame(test.Engine, pace: new TablePace { StopsEverywhere = stops });
                for (var i = 0; i < 2000 && game.YourDecision != DecisionType.AssignDamage && test.Player(1).Life == 40; i++)
                {
                    if (game.IsWaitingForYou || game.IsResponding) game.MainButton?.Press();
                    game.Tick(0.1f);
                }
                Assert.That((game.YourDecision == DecisionType.AssignDamage, test.Player(1).Life), Is.EqualTo((stops, stops ? 40 : 38)));
                if (!stops) continue;
                Assert.That((game.Prompt, game.Explanation.Contains("the rest goes on")), Is.EqualTo(("Rhino tramples over its blocker. Who gets its 6 damage?", true)));
                Assert.That(game.GetActions().Select(a => a.Text), Is.EqualTo(new[] { "Rhino deals 6 to Wall", "Divide It Yourself" }));
            }
        }

        [TestCase("", "Deal Damage gives each creature enough to die, one after the other.", 40)]
        [TestCase("Trample", "Deal Damage gives each blocker enough to die, and the rest goes on to whom it attacks.", 38)]
        public void TheTableTellsWhatDealDamageDoesWithSeveralBlockers(string text, string expected, int life)
        {
            var test = new TestGame(2, options: new GameOptions { AutoAssignDamage = false }).Main();
            var (rhino, wall, fence) = (test.Put(0, Named("Rhino", 6, 6, text)), test.Put(1, Named("Wall", 0, 3)), test.Put(1, Named("Fence", 0, 1)));
            test.Fight(rhino, At(1), wall, fence);
            var game = new TableGame(test.Engine);
            for (var i = 0; i < 2000 && game.YourDecision != DecisionType.AssignDamage; i++) game.Tick(0.1f);
            Assert.That((game.MainButton.Text, game.Explanation), Is.EqualTo(("Deal Damage", expected)));
            game.MainButton.Press();
            Assert.That((test.Player(1).Life, wall.Zone, fence.Zone), Is.EqualTo((life, ZoneType.Graveyard, ZoneType.Graveyard)));
        }
    }
}

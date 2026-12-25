using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>What less common cards do, with their official text.</summary>
    public sealed class RealEffectTests
    {
        private static CardDefinition Legend => MockDecks.Card("Boss", "{4}{R}", "Legendary Creature — Ogre", "", 4, 4);
        private static CardDefinition Scholar => MockDecks.Creature("Scholar", "{G}", "Human", 1, 2, "When this creature enters, draw a card.");

        // ---------------------------------------------------------------- Mana

        [Test]
        public void MirarisWakeAddsManaOfTheSameType()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mirari's Wake"));
            var forest = game.Put(0, Forest);
            var rock = game.Put(0, TestCards.MindStone);
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.G], game.Player(0).ManaPool.Total), Is.EqualTo((2, 2)));
            game.Submit(new TapForMana(0, rock.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3), "An artifact is not a land.");
        }

        [Test]
        public void WildGrowthCountsWhenPayingAutomatically()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, Forest);
            game.Cast(0, Real("Wild Growth"), "G", On(forest));
            game.PassAround();
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.Submit(new CastSpell(0, bear.InstanceId) { TapsForMana = true });
            Assert.That((bear.Zone, forest.IsTapped), Is.EqualTo((ZoneType.Stack, true)));
        }

        [Test]
        public void NyxbloomAncientTriplesMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Nyxbloom Ancient"));
            game.Submit(new TapForMana(0, game.Put(0, Forest).InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void ManaDrainGivesManaInTheNextMainPhase()
        {
            var game = new TestGame().Main(3);
            var spell = game.Cast(3, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4), "CCCC");
            game.Pass();
            game.Cast(0, Real("Mana Drain"), "UU", On(spell));
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool[ManaType.C], Is.EqualTo(4));
        }

        // ---------------------------------------------------------------- Phasing and becoming a copy

        [Test]
        public void TeferisProtectionPhasesOutUntilTheNextTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            bear.AddCounters(CounterType.PlusOnePlusOne, 1);
            var other = game.Put(1, Bear);
            var protection = game.Resolve(0, Real("Teferi's Protection"), "WCC");
            Assert.That((bear.Zone, other.Zone, protection.Zone), Is.EqualTo((ZoneType.PhasedOut, ZoneType.Battlefield, ZoneType.Exile)));
            game.Resolve(0, TestCards.Sorcery("Each player loses 3 life."), "G");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37, 37 }));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(other.InstanceId, GameTarget.Player(0))));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((bear.Zone, bear.Power), Is.EqualTo((ZoneType.Battlefield, 3)), "It keeps its counters.");
            game.Main(1);
            game.Resolve(1, TestCards.Sorcery("Each player loses 3 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "The protection is over.");
        }

        [Test]
        public void PhasingOutDoesNotTriggerAnything()
        {
            var game = new TestGame().Main();
            var scholar = game.Put(0, Scholar);
            var clamp = game.Put(0, TestCards.Skullclamp);
            game.GiveMana(0, "C");
            game.Use(0, clamp, "Equip", On(scholar));
            game.ResolveStack();
            var library = game.Player(0).Library.Count;
            game.Cast(0, Real("Clever Concealment"), "WWCC", On(scholar));
            while (game.State.PendingChoice != null) game.Say("Tap nothing more");
            game.ResolveStack();
            Assert.That((scholar.Zone, clamp.Zone), Is.EqualTo((ZoneType.PhasedOut, ZoneType.PhasedOut)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((scholar.Zone, clamp.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)scholar.InstanceId)));
            Assert.That(game.Player(0).Library, Has.Count.EqualTo(library), "It did not enter, and nothing died.");
        }

        [Test]
        public void ThespiansStageStaysACopyAndMirageMirrorDoesNot()
        {
            var game = new TestGame().Main();
            var stage = game.Put(0, Real("Thespian's Stage"));
            var mirror = game.Put(0, Real("Mirage Mirror"));
            var forest = game.Put(1, Forest);
            var bear = game.Put(1, Bear);
            game.GiveMana(0, "CCCC");
            game.Use(0, stage, "becomes a copy", On(forest));
            game.Use(0, mirror, "becomes a copy", On(bear));
            game.ResolveStack();
            Assert.That((stage.Name, stage.Effective.Activated.Any(a => a.Text.Contains("becomes a copy"))), Is.EqualTo(("Forest", true)));
            Assert.That((mirror.Name, mirror.Power), Is.EqualTo(("Bear", 2)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((stage.Name, mirror.Name), Is.EqualTo(("Forest", "Mirage Mirror")));
        }

        // ---------------------------------------------------------------- Changing what happens

        [Test]
        public void PanharmoniconDoublesEntering()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Panharmonicon"));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Scholar, "G");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 2));
        }

        [Test]
        public void TeysaDoublesDying()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Teysa Karlov"));
            game.Put(0, Real("Grave Pact"));
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(1, Bear);
            game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            game.ResolveStack("Sacrifice Bear", "Sacrifice Bear");
            Assert.That(game.Named(1, "Bear"), Has.Count.EqualTo(1));
        }

        [Test]
        public void DoublingSeasonDoublesTokensAndCounters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Doubling Season"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, TestCards.RaiseTheAlarm, "WC");
            Assert.That(game.Named(0, "Soldier"), Has.Count.EqualTo(4));
            game.Resolve(0, TestCards.Sorcery("Put a +1/+1 counter on target creature."), "G", On(bear));
            Assert.That(bear.Power, Is.EqualTo(4));
        }

        [Test]
        public void AcademyManufactorMakesOneOfEach()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Academy Manufactor"));
            game.Resolve(0, TestCards.Sorcery("Create a Treasure token."), "G");
            Assert.That(new[] { "Clue", "Food", "Treasure" }.Select(n => game.Named(0, n).Count), Is.All.EqualTo(1));
        }

        [Test]
        public void RestInPeaceExilesInsteadOfDying()
        {
            var game = new TestGame().Main();
            var old = game.Put(1, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Rest in Peace"), "WC");
            game.ResolveStack();
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Exile));
            game.Put(0, Real("Grave Pact"));
            var bear = game.Put(0, Bear);
            game.Put(1, Bear);
            var bolt = game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            Assert.That((bear.Zone, bolt.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 0)), "It did not die.");
        }

        [Test]
        public void DamageIsRaisedByTheRightSources()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Torbran, Thane of Red Fell"));
            game.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(0));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((37, 35)));
            game.Put(0, Real("Fiery Emancipation"));
            game.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(28));
        }

        [Test]
        public void LaboratoryManiacWinsOnAnEmptyLibrary()
        {
            var game = new TestGame(librarySize: 8).Main();
            game.Put(0, Real("Laboratory Maniac"));
            while (!game.State.IsGameOver && game.Player(0).Library.Count > 0) game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Assert.That(game.State.IsGameOver, Is.False);
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Assert.That(game.State.WinnerId, Is.EqualTo(0));
        }

        [Test]
        public void ThassasOracleNeedsEnoughDevotion()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Thassa's Oracle"), "UU");
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.State.IsGameOver, Is.False);
            var small = new TestGame(librarySize: 9).Main();
            Assert.That(small.Player(0).Library, Has.Count.LessThanOrEqualTo(2));
            small.Resolve(0, Real("Thassa's Oracle"), "UU");
            small.ResolveStack();
            while (small.State.PendingChoice != null) small.Choose(0);
            Assert.That(small.State.WinnerId, Is.EqualTo(0));
        }

        [Test]
        public void ApproachOfTheSecondSunWinsTheSecondTime()
        {
            var game = new TestGame().Main();
            var approach = game.Resolve(0, Real("Approach of the Second Sun"), "WCCCCCC");
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
            Assert.That(game.Player(0).Library[6], Is.SameAs(approach));
            game.Engine.MoveCard(approach, ZoneType.Hand);
            game.GiveMana(0, "WCCCCCC");
            game.Submit(new CastSpell(0, approach.InstanceId));
            game.PassAround();
            Assert.That(game.State.WinnerId, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- What players may do

        [Test]
        public void GrandAbolisherAndSilenceStopSpells()
        {
            var game = new TestGame().Main();
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.Put(0, Real("Grand Abolisher"));
            game.Pass();
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { GameTarget.Player(0) }), "");
            game.Main(1);
            game.GiveMana(1, "R");
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { GameTarget.Player(0) }));
        }

        [Test]
        public void DrannithMagistrateStopsCommanders()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Drannith Magistrate"));
            var commander = game.Put(0, Legend, ZoneType.Command, isCommander: true);
            game.GiveMana(0, "RCCCC");
            game.AssertRejected(new CastSpell(0, commander.InstanceId), "");
            Engine(game).MoveCard(commander, ZoneType.Hand);
            game.Submit(new CastSpell(0, commander.InstanceId));
        }

        private static GameEngine Engine(TestGame game) => game.Engine;

        [Test]
        public void SeedbornMuseUntapsInEveryUntapStep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Seedborn Muse"));
            var forest = game.Put(0, Forest);
            var theirs = game.Put(2, Forest);
            forest.IsTapped = theirs.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((forest.IsTapped, theirs.IsTapped), Is.EqualTo((false, true)));
        }

        [Test]
        public void MazeOfIthTakesACreatureOutOfTheFight()
        {
            var game = new TestGame().Main();
            var maze = game.Put(1, Real("Maze of Ith"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, GameTarget.Player(1)));
            game.Pass();
            game.Use(1, maze, "Untap target", On(bear));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((bear.IsTapped, game.Player(1).Life), Is.EqualTo((false, 40)));
        }

        [Test]
        public void AggravatedAssaultAddsACombat()
        {
            var game = new TestGame().Main();
            var assault = game.Put(0, Real("Aggravated Assault"));
            var bear = game.Put(0, Bear);
            game.Fight(bear, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "RRCCC");
            game.Use(0, assault, "Untap all");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Fight(bear, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        // ---------------------------------------------------------------- Cards that move many cards

        [Test]
        public void LivingDeathSwapsBattlefieldAndGraveyards()
        {
            var game = new TestGame().Main();
            var alive = new[] { game.Put(0, Bear), game.Put(1, Bear) };
            var dead = new[] { game.Put(0, Legend, ZoneType.Graveyard), game.Put(2, Bear, ZoneType.Graveyard) };
            game.Resolve(0, Real("Living Death"), "BBCCC");
            Assert.That(alive.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            Assert.That(dead.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void FactOrFictionLetsAnOpponentSplit()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var top = game.Player(0).Library.Take(5).ToList();
            game.Resolve(0, Real("Fact or Fiction"), "UCCC");
            if (game.State.PendingChoice.Type == ChoiceType.Player) game.Say("P2");
            for (var i = 0; i < 5; i++)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.Not.Zero);
                game.Say(i < 2 ? "first pile" : "second pile");
            }
            Assert.That(game.State.PendingChoice.PlayerId, Is.Zero);
            game.Choose(1);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 3));
            Assert.That(top.Take(2).Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WindfallDrawsTheGreatestNumber()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 3; i++) game.Put(2, Forest, ZoneType.Hand);
            var most = game.State.Players.Max(p => p.Hand.Count);
            game.Resolve(0, Real("Windfall"), "UCC");
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.All.EqualTo(most));
        }

        [Test]
        public void VictimizeNeedsASacrifice()
        {
            var game = new TestGame().Main();
            var dead = new[] { game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Legend, ZoneType.Graveyard) };
            var fodder = game.Put(0, Scholar);
            game.Resolve(0, Real("Victimize"), "BCC", On(dead[0]), On(dead[1]));
            if (game.State.PendingChoice != null) game.Say("Scholar");
            Assert.That(fodder.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(dead.All(c => c.Zone == ZoneType.Battlefield && c.IsTapped), Is.True);
        }

        [Test]
        public void SawInHalfMakesTwoHalvesRoundedUp()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 5, 4));
            game.Resolve(0, Real("Saw in Half"), "BCC", On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Named(1, "Giant").Select(g => (g.Power, g.Toughness)), Is.EqualTo(new[] { (3, 2), (3, 2) }));
        }

        [Test]
        public void DarksteelMutationTakesEverythingAway()
        {
            var game = new TestGame().Main();
            var flyer = game.Put(1, MockDecks.Creature("Flyer", "{4}", "Bird", 4, 4, "Flying"));
            game.Resolve(0, Real("Darksteel Mutation"), "WC", On(flyer));
            Assert.That((flyer.Power, flyer.Toughness, flyer.HasKeyword(Keyword.Flying), flyer.HasKeyword(Keyword.Indestructible)), Is.EqualTo((0, 1, false, true)));
            Assert.That((flyer.Effective.HasType("Insect"), flyer.Effective.HasType("Artifact"), flyer.Effective.HasType("Bird")), Is.EqualTo((true, true, false)));
        }

        [Test]
        public void TormentOfHailfireRepeats()
        {
            var game = new TestGame(players: 2).Main();
            var bear = game.Put(1, Bear);
            var torment = game.Put(0, Real("Torment of Hailfire"), ZoneType.Hand);
            var hand = game.Player(1).Hand.Count;
            game.GiveMana(0, "BBCCC");
            game.Submit(new CastSpell(0, torment.InstanceId, x: 3));
            game.PassAround();
            var asked = 0;
            while (game.State.PendingChoice != null && asked++ < 9)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
                game.Choose(0);
            }
            var paid = (bear.Zone == ZoneType.Graveyard ? 1 : 0) + hand - game.Player(1).Hand.Count;
            Assert.That(paid + (40 - game.Player(1).Life) / 3, Is.EqualTo(3), "Three times something bad.");
        }

        [Test]
        public void SpellskiteTakesTheSpell()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var spellskite = game.Put(1, Real("Spellskite"));
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", On(bear));
            game.Pass();
            game.GiveMana(1, "U");
            game.Use(1, spellskite, "Change a target", On(bolt));
            if (game.State.PendingChoice != null) game.Say("mana");
            game.ResolveStack();
            Assert.That((bear.DamageMarked, bear.Zone, spellskite.DamageMarked), Is.EqualTo((0, ZoneType.Battlefield, 3)));
        }

        [Test]
        public void ErtaiCountersAnAbilityAndItsControllerDraws()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(1, MockDecks.Creature("Pinger", "{R}", "Goblin", 1, 1, "{T}: This creature deals 1 damage to any target."));
            game.Pass();
            var hand = game.Player(1).Hand.Count;
            game.Use(1, pinger, "deals 1 damage", GameTarget.Player(0));
            game.State.Players[0].HasPassedPriority = false;
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Cast(0, Real("Ertai Resurrected"), "UBCC");
            game.PassAround();
            game.Say("Counter target");
            if (game.State.PendingChoice != null) game.Say("Pinger");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Hand.Count), Is.EqualTo((40, hand + 1)));
        }

        [Test]
        public void TheMeritOfTheOneRingIsProtection()
        {
            var game = new TestGame().Main();
            var ring = game.Resolve(0, Real("The One Ring"), "CCCC");
            game.ResolveStack();
            var bolt = game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.Pass();
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { GameTarget.Player(0) }), "protection");
            game.Main(0);
            var hand = game.Player(0).Hand.Count;
            game.Use(0, ring, "burden");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void ASkippedDrawStepDrawsNothing()
        {
            var game = new TestGame().Main(3);
            game.Put(0, MockDecks.Card("Fast", "{B}", "Enchantment", "Skip your draw step."));
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
        }

        [Test]
        public void ExtraLandTypesAlsoMakeMana()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, TestGame.Forest);
            game.Put(0, MockDecks.Card("Tomb", "{B}", "Enchantment", "Each land is a Swamp in addition to its other land types."));
            Assert.That(game.CountActions<TapForMana>(0), Is.EqualTo(2));
            Assert.That(forest.Effective.HasType("Swamp") && forest.Effective.HasType("Forest"));
        }

        [Test]
        public void AnEmblemKeepsWorking()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, MockDecks.Card("Leader", "{4}", "Legendary Planeswalker — Leader", "−1: You get an emblem with \"Creatures you control get +2/+2.\""));
            walker.AddCounters(CounterType.Loyalty, 1);
            var bear = game.Put(0, Bear);
            var theirs = game.Put(1, Bear);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single());
            game.ResolveStack();
            Assert.That((walker.Zone, bear.Power, theirs.Power), Is.EqualTo((ZoneType.Graveyard, 4, 2)));
        }

        [Test]
        public void DistributedCountersGoWhereThePlayerWants()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
            game.Cast(0, MockDecks.Card("Spread", "{G}", "Sorcery", "Distribute three +1/+1 counters among one, two, or three target creatures."), "G", On(bears[0]), On(bears[1]));
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(bears.Sum(b => b.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo(3));
            Assert.That(bears.All(b => b.GetCounters(CounterType.PlusOnePlusOne) > 0), "Every target gets at least one.");
        }

        [Test]
        public void WhenYouDoOnlyTriggersAfterPaying()
        {
            foreach (var pays in new[] { true, false })
            {
                var game = new TestGame().Main();
                var bear = game.Put(1, Bear);
                game.Put(0, TestGame.Forest);
                game.Cast(0, MockDecks.Creature("Envoy", "{G}", "Elf", 1, 1, "When this creature enters, you may pay {G}. When you do, destroy target creature an opponent controls."), "GG");
                game.ResolveStack();
                game.Say(game.Options.First(o => (o.StartsWith("Don't") || o == "No") != pays));
                game.ResolveStack();
                Assert.That(bear.Zone, Is.EqualTo(pays ? ZoneType.Graveyard : ZoneType.Battlefield));
            }
        }

        [Test]
        public void OneOrMoreTriggersOnceForEachPlayer()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            game.Put(0, MockDecks.Card("Toll", "{G}", "Enchantment", "Whenever one or more creatures you control deal combat damage to a player, you gain 1 life."));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bears[0], GameTarget.Player(1)), (bears[1], GameTarget.Player(1)), (bears[2], GameTarget.Player(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void ExaltedOnlyCountsALoneAttacker()
        {
            foreach (var count in new[] { 1, 2 })
            {
                var game = new TestGame().Main();
                var bears = new[] { game.Put(0, Bear), game.Put(0, Bear) };
                game.Put(0, MockDecks.Card("Banner", "{G}", "Artifact", "Exalted"));
                game.AdvanceTo(TurnStep.DeclareAttackers);
                game.Attack(bears.Take(count).Select(b => (b, GameTarget.Player(1))).ToArray());
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That(game.Player(1).Life, Is.EqualTo(count == 1 ? 37 : 36));
            }
        }

        [Test]
        public void NobodyGainsLifeWhenTheyCannot()
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Curse", "{B}", "Enchantment", "Your opponents can't gain life."));
            game.Resolve(0, MockDecks.Card("Salve", "{W}", "Sorcery", "You gain 3 life."), "W");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void PreventedCombatDamageNeverHappens()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bear, GameTarget.Player(1)));
            game.Resolve(0, MockDecks.Card("Fog", "{G}", "Instant", "Prevent all combat damage that would be dealt this turn."), "G");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void ALeylineStartsOnTheBattlefield()
        {
            var leyline = MockDecks.Card("Leyline", "{2}{G}{G}", "Enchantment", "If this card is in your opening hand, you may begin the game with it on the battlefield.");
            var seats = Enumerable.Range(0, 2).Select(i => new PlayerSeat($"Player {i}", new CardDefinition[0], Enumerable.Repeat(i == 0 ? leyline : TestGame.Forest, 60).ToList())).ToList();
            var engine = new GameEngine(5, seats, new GameOptions { StartingPlayerId = 0 });
            engine.Start();
            void Choose(int option) => Assert.That(engine.SubmitAction(new ResolveChoice(engine.State.DecisionPlayerId, engine.State.PendingChoice.Id, option)).IsAccepted);
            // Both keep their hands. Then the first card begins on the battlefield, and the other six do not.
            for (var i = 0; i < 3; i++) Choose(0);
            for (var i = 0; i < 6; i++) Choose(1);
            var player = engine.State.GetPlayer(0);
            Assert.That((player.Battlefield.Count, player.Hand.Count, engine.State.TurnNumber), Is.EqualTo((1, 6, 1)));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed partial class NewSetsTests
    {
        private static CardDefinition Prayer => Card("Prayer", "{4}{W}", "Sorcery", "You gain 7 life.");
        private static CardDefinition Raise => Card("Raise", "{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield.");

        // ---------------------------------------------------------------- 76 to 100

        [Test]
        public void UldarosCopiesOneCardOfEachType()
        {
            var game = Start(2);
            var graves = new[] { Bolt, Prayer, TestGame.Bear, Rock, Land() }.Select(c => game.Put(0, c, ZoneType.Graveyard)).ToList();
            var uldaros = game.Resolve(0, Real("Uldaros Theorix"), "CCCUBB");
            for (var i = 0; i < 9 && game.State.PendingChoice?.Type == ChoiceType.Target; i++)
            {
                Assert.That(game.Options.Any(o => o.Contains("Meadow")), Is.False, "a nonland card");
                game.Choose(0);
            }
            game.PassAround();
            Assert.That(graves.Select(c => c.Zone == ZoneType.Exile), Is.EqualTo(new[] { true, true, true, true, false }));
            TestContext.WriteLine(string.Join(" | ", game.Options));
            game.Say("Prayer");
            Assert.That((game.Options.Any(o => o.Contains("Bolt")), game.Options.Any(o => o.Contains("Bear") || o.Contains("Rock"))), Is.EqualTo((true, false)), "with total mana value 6 or less");
            game.Say("Bolt");
            Finish(game);
            Assert.That((game.Player(0).Life - 40) + (40 - game.Player(1).Life), Is.EqualTo(10).Or.EqualTo(4));
            Assert.That(graves.Take(4).All(c => c.Zone == ZoneType.Exile), Is.True, "only the copies are cast");
            Assert.That(uldaros.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void UldarosHasToBeCast()
        {
            var game = Start(2);
            game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Raise, "B", On(game.Put(0, Real("Uldaros Theorix"), ZoneType.Graveyard)));
            Assert.That((game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((0, (PendingChoice)null)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FightForTheThroneCrownsYouLaterInTheTurn(bool withCommander)
        {
            var game = Start(2);
            var (bear, ogre) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Ogre", "{R}", 1, 5, "Ogre")));
            if (withCommander) game.Put(0, Creature("Chief", "{G}", 1, 1, "Elf"), isCommander: true);
            game.Resolve(0, Real("Fight for the Throne"), "CG", On(bear), On(ogre));
            Assert.That((Counters(bear), bear.DamageMarked, ogre.DamageMarked, game.State.MonarchId), Is.EqualTo((1, 1, 3, (int?)null)));
            game.Resolve(0, Bolt, "R", On(ogre));
            game.ResolveStack();
            Assert.That((ogre.Zone, game.State.MonarchId == 0), Is.EqualTo((ZoneType.Graveyard, withCommander)));
        }

        [Test]
        public void ZukoChangesSidesInTheEnd()
        {
            var game = Start(3);
            var zuko = game.Put(0, Real("Zuko, Conflicted"));
            for (var turn = 0; turn < 3; turn++)
            {
                game.Main(1).AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That(game.Options.Count, Is.EqualTo(4 - turn), "one that has not been chosen");
                var before = Hand(game, 0);
                game.Choose(0);
                game.ResolveStack();
                Assert.That(game.Player(0).Life, Is.EqualTo(38 - 2 * turn));
                Assert.That((Hand(game, 0) - before, Counters(zuko), game.Player(0).ManaPool[ManaType.R]), Is.EqualTo((turn == 0 ? 1 : 0, turn == 0 ? 0 : 1, turn == 2 ? 1 : 0)));
            }
            game.Main(1).AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PassAround();
            game.Say("P2");
            game.ResolveStack();
            Assert.That((zuko.Zone, zuko.ControllerId, zuko.OwnerId, Counters(zuko), game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 2, 0, 0, 32)));
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That((game.State.DecisionPlayerId, game.Options.Count), Is.EqualTo((2, 4)), "he has forgotten everything");
            game.Say("counter");
            game.ResolveStack();
            Assert.That((Counters(zuko), game.Player(2).Life), Is.EqualTo((1, 38)));
        }

        [Test]
        public void LeatherheadLosesHerHexproofToDestroySomething()
        {
            var game = Start(3);
            var leatherhead = game.Resolve(0, Real("Leatherhead, Swamp Stalker"), "CCGG");
            Assert.That((leatherhead.GetCounters("hexproof"), leatherhead.HasKeyword(Keyword.Hexproof)), Is.EqualTo((1, true)));
            leatherhead.SummoningSickness = false;
            var (rock, other, mine) = (game.Put(1, Rock), game.Put(2, Rock), game.Put(0, Glow));
            game.Fight(leatherhead, At(1));
            game.PassAround();
            game.PassAround();
            game.Choose(0);
            if (game.State.PendingChoice != null) game.Say("Rock");
            Assert.That((leatherhead.HasKeyword(Keyword.Hexproof), rock.Zone), Is.EqualTo((false, ZoneType.Battlefield)), "it can still be answered");
            Assert.That(game.State.Stack.Last().Targets.Select(t => t.CardId), Is.EqualTo(new int?[] { rock.InstanceId }));
            game.PassAround();
            Assert.That((rock.Zone, other.Zone, mine.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void OkoGivesAllCreatureTypesForGood()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var oko = game.Resolve(0, Faces("Oko, Lorwyn Liege"), "CCU");
            game.Use(0, oko, "all creature types", On(bear));
            game.ResolveStack();
            Assert.That((oko.GetCounters(CounterType.Loyalty), bear.Effective.HasType("Elf"), bear.Effective.HasType("Sphinx")), Is.EqualTo((5, true, true)));
            game.Main(1);
            game.GiveMana(0, "G");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            game.PassAround();
            game.Choose(0);
            game.ResolveStack();
            Assert.That((oko.Name, oko.GetCounters(CounterType.Loyalty), bear.Effective.HasType("Elf")), Is.EqualTo(("Oko, Shadowmoor Scion", 5, true)));
            Add(game, oko, CounterType.Loyalty, 3);
            game.Use(0, oko, "emblem");
            game.PassAround();
            game.Say("Elf");
            game.ResolveStack();
            var elf = game.Put(0, Creature("Archer", "{G}", 1, 1, "Elf"));
            var human = game.Put(0, Creature("Smith", "{G}", 1, 1, "Human"));
            Assert.That((bear.Power, elf.Power, human.Power, elf.HasKeyword(Keyword.Vigilance), elf.HasKeyword(Keyword.Hexproof)), Is.EqualTo((5, 4, 1, true, true)));
            game.Resolve(0, Murder, "B", On(human));
            Assert.That(oko.GetCounters(CounterType.Loyalty), Is.EqualTo(2));
        }

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void KindleTheInnerFlameBeholdsElementals(int inHand, bool isPossible)
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Creature("Spark", "{R}", 1, 1, "Elemental"));
            Put(game, 0, inHand, i => Creature($"Flame {i}", "{R}", 1, 1, "Elemental"), ZoneType.Hand);
            var kindle = game.Put(0, Real("Kindle the Inner Flame"), ZoneType.Graveyard);
            game.GiveMana(0, "CR");
            Assert.That(FindError(game, 0, kindle, "Flashback", On(bear)) == null, Is.EqualTo(isPossible));
            if (!isPossible) return;
            game.Submit(new CastSpell(0, kindle.InstanceId, option: "Flashback", targets: new[] { On(bear) }));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.PassAround();
            var token = game.Named(0, "Bear").Single(c => c.IsToken);
            Assert.That((token.HasKeyword(Keyword.Haste), kindle.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((true, ZoneType.Exile, 0)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear"), Is.EqualTo(new[] { bear }));
        }

        [Test]
        public void SuperAdaptoidLearnsFromOthers()
        {
            var game = Start(2);
            var dragon = game.Put(1, Creature("Dragon", "{R}", 4, 4, "Dragon", "Flying, trample, lifelink, ward {2}"));
            game.Put(0, Card("King", "{W}", "Legendary Creature — Human", ""));
            var adaptoid = game.Cast(0, Real("Super-Adaptoid"), "CC");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Dragon");
            game.GiveMana(0, "CC");
            Finish(game);
            var learned = new[] { "flying", "trample", "lifelink", "ward", "haste", "vigilance" }.Select(k => adaptoid.GetCounters(k)).ToArray();
            Assert.That(learned, Is.EqualTo(new[] { 1, 1, 1, 0, 0, 0 }));
            Assert.That((adaptoid.HasKeyword(Keyword.Flying), adaptoid.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, true)));
            adaptoid.SummoningSickness = false;
            var hound = game.Put(1, Creature("Hound", "{R}", 1, 1, "Dog", "Flying, haste"));
            game.Attack((adaptoid, At(1)));
            game.Say("Hound");
            Finish(game);
            Assert.That((adaptoid.GetCounters("flying"), adaptoid.GetCounters("haste"), hound.Zone), Is.EqualTo((1, 1, ZoneType.Battlefield)));
        }

        [Test]
        public void LwaxanaTroiDoublesTriggersWhileSheIsTapped()
        {
            var game = Start(2);
            var (lwaxana, priest) = (game.Put(0, Real("Lwaxana Troi, Charming Guest")), game.Put(0, Creature("Priest", "{W}", 1, 1, "Cleric", "Whenever you cast a spell, you gain 1 life.")));
            var other = game.Put(0, Creature("Monk", "{W}", 1, 1, "Monk", "Whenever you cast a spell, you gain 10 life."));
            game.GiveMana(0, "CC");
            game.Use(0, lwaxana, "additional time", On(priest));
            game.ResolveStack();
            game.Cast(0, Card("Nothing", "{0}", "Sorcery", "Scry 0."), "");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(52));
            Effects(game).SetTapped(lwaxana.InstanceId, false);
            game.Cast(0, Card("Nothing", "{0}", "Sorcery", "Scry 0."), "");
            Finish(game);
            Assert.That((game.Player(0).Life, other.Zone), Is.EqualTo((63, ZoneType.Battlefield)), "she is not tapped any more");
            Effects(game).SetTapped(lwaxana.InstanceId, true);
            game.Cast(0, Card("Nothing", "{0}", "Sorcery", "Scry 0."), "");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(74), "it has ended for good");
        }

        [Test]
        public void LwaxanaTroiMayStayTapped([Values] bool stays)
        {
            var game = Start(2);
            var lwaxana = game.Put(0, Real("Lwaxana Troi, Charming Guest"));
            Effects(game).SetTapped(lwaxana.InstanceId, true);
            game.Main(1);
            for (var i = 0; i < 40 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
            game.Say(game.Options.First(o => o.Contains(stays ? "apped" : "Untap")));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(lwaxana.IsTapped, Is.EqualTo(stays));
        }

        [TestCase("Creature — Bear", 1)]
        [TestCase("Sorcery — Lesson", 1)]
        [TestCase("Sorcery", 0)]
        public void LeavesFromTheVineRemembersTheDead(string type, int cards)
        {
            var game = Start(2);
            var saga = game.Put(0, Real("Leaves from the Vine"));
            game.Put(0, Card("Memory", "{G}", type, ""), ZoneType.Graveyard);
            var before = Hand(game, 0);
            Add(game, saga, CounterType.Lore, 3);
            game.Notice();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            game.PassAround();
            Assert.That(Hand(game, 0) - before, Is.EqualTo(cards), "the last chapter resolves first here");
        }

        [Test]
        public void UnexpectedRequestLendsAnEquipment()
        {
            var game = Start(2);
            var (bear, sword) = (game.Put(1, TestGame.Bear), game.Put(0, Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {5}")));
            Effects(game).SetTapped(bear.InstanceId, true);
            game.Resolve(0, Real("Unexpected Request"), "CCR", On(bear));
            game.Choose(0);
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((bear.ControllerId, bear.IsTapped, bear.HasKeyword(Keyword.Haste), sword.AttachedToId, bear.Power), Is.EqualTo((0, false, true, (int?)bear.InstanceId, 4)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(sword.AttachedToId, Is.EqualTo((int?)bear.InstanceId));
            game.ResolveStack();
            Assert.That((sword.AttachedToId, bear.ControllerId), Is.EqualTo(((int?)null, 0)));
            game.Main(1);
            Assert.That(bear.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void DonatelloBuildsRobots()
        {
            var game = Start(2);
            var (donatello, bear) = (game.Put(0, Real("Donatello, Mutant Mechanic")), game.Put(0, TestGame.Bear));
            var sword = game.Put(0, Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {5}"));
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Use(0, donatello, "Robot", On(sword));
            game.ResolveStack();
            Assert.That((sword.Power, sword.Toughness, sword.Effective.HasType("Robot"), sword.Effective.HasType("Equipment"), sword.AttachedToId, bear.Power), Is.EqualTo((3, 3, true, true, (int?)null, 2)));
            Add(game, sword, CounterType.Charge, 2);
            game.Resolve(0, Murder, "B", On(sword));
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((Counters(bear), bear.GetCounters(CounterType.Charge)), Is.EqualTo((3, 2)));
            var rock = game.Put(0, Rock);
            game.Resolve(0, Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", On(rock));
            Assert.That((game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((0, (PendingChoice)null)), "it had no counters");
        }

        [Test]
        public void DonatellosVehicleStaysSmall()
        {
            var game = Start(2);
            var (donatello, bear) = (game.Put(0, Real("Donatello, Mutant Mechanic")), game.Put(0, TestGame.Bear));
            var cart = game.Put(0, TestCards.WithStats(Card("Cart", "{2}", "Artifact — Vehicle", "Crew 1"), "5", "5"));
            game.Use(0, donatello, "Robot", On(cart));
            game.ResolveStack();
            Assert.That((cart.Power, cart.Toughness, cart.IsCreature), Is.EqualTo((3, 3, true)));
            game.Use(0, cart, "Crew");
            Finish(game);
            Assert.That((cart.Power, cart.Toughness, bear.IsTapped), Is.EqualTo((3, 3, true)));
        }

        [Test]
        public void CheeringCrowdGivesManaToEverybody()
        {
            var game = Start(3);
            var crowd = game.Put(0, Real("Cheering Crowd"));
            Add(game, crowd, CounterType.Stun, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Choose(0);
            Assert.That((Counters(crowd), game.Player(1).ManaPool[ManaType.C], game.Player(0).ManaPool.Total), Is.EqualTo((1, 2, 0)), "each counter counts");
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.PassAround();
            game.Choose(1);
            Assert.That((Counters(crowd), game.Player(2).ManaPool.Total), Is.EqualTo((1, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FaceYourselfCopiesAllCreaturesAtOnce(bool withPlaneswalker)
        {
            var game = Start(2);
            game.Put(1, Creature("Herald", "{W}", 1, 1, "Human", "Whenever another creature enters, you gain 1 life."));
            game.Put(1, Creature("Herald", "{W}", 1, 1, "Human", "Whenever another creature enters, you gain 1 life."));
            if (withPlaneswalker) Add(game, game.Put(0, Card("Jace", "{U}", "Legendary Planeswalker — Jace", "+1: You gain 1 life.")), CounterType.Loyalty, 3);
            game.Resolve(0, Real("Face Yourself"), "CCCCCRR", At(1));
            Finish(game);
            var tokens = game.Named(0, "Herald");
            Assert.That((tokens.Count, tokens.All(t => t.HasKeyword(Keyword.Haste)), game.Player(0).Life, game.Player(1).Life), Is.EqualTo((2, true, 42, 44)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Herald").Count, Is.EqualTo(withPlaneswalker ? 2 : 0));
        }

        [Test]
        public void LastLightOfDurinsDayFindsADragon()
        {
            var game = Start(2);
            var light = game.Put(0, Real("Last Light of Durin's Day"));
            Add(game, light, "quest", 4);
            var (inHand, inLibrary) = (game.Put(0, Creature("Smaug", "{R}", 6, 6, "Dragon"), ZoneType.Hand), Stack(game, 0, Growth, Creature("Whelp", "{R}", 1, 1, "Dragon"))[1]);
            CardDefinition mountain = MockDecks.BasicLand('R');
            var ramp = Card("Ramp", "{G}", "Sorcery", "Search your library for a Mountain card, put it onto the battlefield, then shuffle.");
            game.Submit(new PlayLand(0, game.Put(0, MockDecks.BasicLand('G'), ZoneType.Hand).InstanceId));
            Assert.That(game.State.Stack, Is.Empty, "a Forest");
            game.PutOnTop(0, mountain);
            game.Resolve(0, ramp, "G");
            Finish(game);
            Assert.That((light.GetCounters("quest"), light.Zone), Is.EqualTo((5, ZoneType.Battlefield)));
            game.PutOnTop(0, mountain);
            game.Cast(0, ramp, "G");
            game.PassAround();
            for (var i = 0; i < 4 && light.Zone == ZoneType.Battlefield; i++) if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround();
            Assert.That(light.Zone, Is.EqualTo(ZoneType.Graveyard));
            TestContext.WriteLine(string.Join(" | ", game.Options));
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(game.Options.FirstOrDefault(o => o.Contains("Smaug")) ?? game.Options[0]);
            Assert.That((inHand.Zone, inLibrary.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void FrozenInIceStopsEverything()
        {
            var game = Start(2);
            var elf = game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf", "Flying\n{T}: Add {G}."));
            game.Resolve(0, Real("Frozen in Ice"), "CCU", On(elf));
            game.ResolveStack();
            Assert.That((elf.IsTapped, elf.HasKeyword(Keyword.Flying), elf.Effective.ManaOptions.Count), Is.EqualTo((true, false, 0)));
            game.Resolve(0, Card("Wake", "{G}", "Instant", "Untap target creature."), "G", On(elf));
            Assert.That(elf.IsTapped, Is.True);
            game.Main(1);
            Assert.That(elf.IsTapped, Is.True);
            game.Main(0);
            game.Resolve(0, Card("Clean", "{W}", "Instant", "Destroy target enchantment."), "W", On(game.Named(0, "Frozen in Ice").Single()));
            game.Main(1);
            Assert.That(elf.IsTapped, Is.False);
        }

        [Test]
        public void EnnisGrowsWhenCardsWereExiled()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var ennis = game.Cast(0, Real("Ennis, Debate Moderator"), "CW");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((bear.Zone, Counters(ennis)), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Main(1).Main(0);
            var banish = Card("Banish", "{W}", "Instant", "Exile target creature.");
            game.Resolve(0, banish, "W", On(PutToken(game, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(Counters(ennis), Is.EqualTo(1), "a token is not a card");
            game.Main(1).Main(0);
            game.Resolve(0, banish, "W", On(game.Put(1, TestGame.Bear)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(Counters(ennis), Is.EqualTo(2));
        }

        [Test]
        public void HomerMillsForSeaAnimals()
        {
            var game = Start(3);
            game.Put(0, Real("Homer, the Hermit"));
            game.Put(0, Creature("Star", "{U}", 1, 1, "Starfish"));
            game.Put(0, Creature("Pincher", "{U}", 1, 1, "Crab Lobster"));
            game.Put(1, Creature("Star", "{U}", 1, 1, "Starfish"));
            game.Submit(new PlayLand(0, game.Put(0, Land(), ZoneType.Hand).InstanceId));
            game.Say("P1");
            game.Say("P2");
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(ChoiceType.Target, game.Options.Last());
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Graveyard.Count), Is.EqualTo(new[] { 0, 6, 6 }));
        }

        [TestCase(4)]
        [TestCase(3)]
        public void TurtlesForeverNeedsFourOfThem(int turtles)
        {
            var game = Start(2);
            Stack(game, 0, Enumerable.Range(0, turtles).Select(i => Card($"Turtle {i}", "{G}", "Legendary Creature — Turtle", "")).Append(Card("Turtle 0", "{G}", "Legendary Creature — Turtle", "")).ToArray());
            game.Resolve(0, Real("Turtles Forever"), "CCCW");
            for (var i = 0; i < 6 && game.State.PendingChoice != null && game.State.DecisionPlayerId == 0; i++) game.Choose(0);
            if (turtles == 4)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                game.Say("Turtle 1");
                game.Say("Turtle 2");
            }
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(turtles == 4 ? new[] { "Turtle 1", "Turtle 2" } : new string[0]));
            Assert.That(game.Player(0).Library.Count(c => c.Name.StartsWith("Turtle")), Is.EqualTo(turtles == 4 ? 3 : 4));
        }

        [Test]
        public void BomburSleepsWithoutAStory()
        {
            var game = Start(2);
            var bombur = game.Put(0, Real("Bombur, Gentle Dreamer"));
            Effects(game).SetTapped(bombur.InstanceId, true);
            game.Main(1).Main(0);
            Assert.That(bombur.IsTapped, Is.True);
            var (rock, king) = (game.Put(0, Rock), game.Put(0, Card("King", "{W}", "Legendary Artifact — Equipment", "")));
            game.Notice();
            foreach (var card in new[] { rock, king }) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Main(1).Main(0);
            Assert.That(bombur.IsTapped, Is.False, "an artifact and two legendary permanents once in the game");
        }

        [Test]
        public void CoinOfFateLetsAnOpponentChoose()
        {
            var game = Start(2);
            var (coin, bear, elf) = (game.Put(0, Real("Coin of Fate")), game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Graveyard));
            game.GiveMana(0, "CCCW");
            game.Use(0, coin, "An opponent chooses");
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((coin.Zone, bear.Zone, elf.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile)));
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Say("Elf");
            game.ResolveStack();
            Assert.That((elf.Zone, bear.Zone, bear.IsTapped, game.State.MonarchId), Is.EqualTo((ZoneType.Library, ZoneType.Battlefield, true, (int?)0)));
            Assert.That(game.Player(0).Library.Last(), Is.EqualTo(elf));
        }

        [Test]
        public void TooEvilToStayDeadNeedsATeamForLargeCreatures()
        {
            var game = Start(2);
            var (large, small) = (game.Put(0, Creature("Demon", "{4}{B}", 5, 5, "Demon"), ZoneType.Graveyard), game.Put(0, Creature("Imp", "{3}{B}", 2, 2, "Imp"), ZoneType.Graveyard));
            var spell = game.Put(0, Real("Too Evil to Stay Dead"), ZoneType.Hand);
            game.GiveMana(0, "CCB");
            Assert.That((FindError(game, 0, spell, null, On(large)) == null, FindError(game, 0, spell, null, On(small)) == null), Is.EqualTo((false, true)));
            Put(game, 0, 2, _ => TestGame.Bear);
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Teamwork", targets: new[] { On(large) }));
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.PassAround();
            Assert.That((large.Zone, small.Zone, game.Named(0, "Bear").All(b => b.IsTapped)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, true)));
        }

        [Test]
        public void QueensDiamondPaysOnlyForYourCommander()
        {
            var game = Start(2);
            var diamond = game.Put(0, Real("Queen's Diamond"));
            Add(game, diamond, CounterType.Charge, 3);
            var chief = game.Put(0, Creature("Chief", "{2}{G}", 3, 3, "Elf"), ZoneType.Command, true);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            TakeMana(game, 0, diamond, true);
            Assert.That((diamond.IsTapped, game.Player(0).ManaPool[ManaType.G]), Is.EqualTo((true, 3)));
            Assert.That((CanPlay(game, 0, chief), CanPlay(game, 0, bear)), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, chief.InstanceId));
            game.PassAround();
            Assert.That((chief.Zone, game.Player(0).ManaPool.Total, diamond.IsCreature), Is.EqualTo((ZoneType.Battlefield, 0, false)));
            Add(game, diamond, CounterType.Charge, 5);
            Assert.That((diamond.IsCreature, diamond.Power, diamond.HasKeyword(Keyword.Flying), diamond.HasKeyword(Keyword.Haste)), Is.EqualTo((true, 5, true, true)));
        }

        [Test]
        public void RiseOfTheDeathbringerCountsTheCardsDrawn()
        {
            var game = Start(2);
            game.Put(0, Creature("Ogre", "{R}", 4, 4, "Ogre"));
            game.Put(1, Creature("Giant", "{R}", 9, 9, "Giant"));
            while (game.Player(0).Library.Count > 3) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
            var rise = game.Put(0, Real("Rise of the Deathbringer"), ZoneType.Hand);
            game.GiveMana(0, "CCCCB");
            game.Submit(new CastSpell(0, rise.InstanceId, modes: new[] { 0 }));
            foreach (var _ in game.State.Players) game.Submit(new PassPriority(game.State.PriorityPlayerId.Value));
            Assert.That(game.State.Players[0].Life, Is.EqualTo(37), "three cards were there");
        }

        [Test]
        public void RiseOfTheDeathbringerWeakensEverybody()
        {
            var game = Start(2);
            var (ogre, bear) = (game.Put(0, Creature("Ogre", "{R}", 4, 4, "Ogre")), game.Put(1, TestGame.Bear));
            var rise = game.Put(0, Real("Rise of the Deathbringer"), ZoneType.Hand);
            game.GiveMana(0, "CCCCB");
            game.Submit(new CastSpell(0, rise.InstanceId, modes: new[] { 1 }));
            game.PassAround();
            Assert.That((ogre.Power, ogre.Toughness, bear.Zone), Is.EqualTo((1, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void ZimonesExperimentSortsWhatItReveals()
        {
            var game = Start(2);
            var top = Stack(game, 0, Growth, Land(), TestGame.Bear, Bolt, Land("Swamp"));
            game.Resolve(0, Real("Zimone's Experiment"), "CCCG");
            TestContext.WriteLine(string.Join(" | ", game.Options));
            Assert.That(game.Options.Any(o => o.Contains("Bolt") || o.Contains("Growth")), Is.False);
            game.Say("Meadow");
            game.Say("Bear");
            for (var i = 0; i < 2 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((top[1].Zone, top[1].IsTapped, top[2].Zone, top[4].Zone), Is.EqualTo((ZoneType.Battlefield, true, ZoneType.Hand, ZoneType.Library)));
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 3), Is.EquivalentTo(new[] { top[0], top[3], top[4] }));
        }

        [Test]
        public void StormOfMemoriesCastsAgainAndAgain()
        {
            var game = Start(2);
            var graves = new[] { Growth, Growth, Growth, Prayer }.Select(c => game.Put(0, c, ZoneType.Graveyard)).ToList();
            game.Resolve(0, Bolt, "R", At(1));
            var bolt = game.Player(0).Graveyard.Last();
            game.Engine.MoveCard(bolt, ZoneType.Exile);
            var storm = game.Cast(0, Real("Storm of Memories"), "CCRRR");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "one copy for the spell before it");
            game.PassAround();
            game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "it goes on the stack above the other Storm of Memories");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.PassAround();
            game.Choose(0);
            game.PassAround();
            Assert.That((game.Player(0).Life, graves.Count(c => c.Zone == ZoneType.Exile), graves[3].Zone, storm.Zone), Is.EqualTo((42, 2, ZoneType.Graveyard, ZoneType.Graveyard)));
        }
    }
}

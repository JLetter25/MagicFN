using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Rules that only some cards need, with the official text of such cards. RULES.md lists which rule each test is for.
    /// </summary>
    public sealed class RulesGapTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);

        // ---------------------------------------------------------------- Searching (701.23)

        [Test]
        public void SearchingForAnyCardHasToFindOne()
        {
            foreach (var (what, canFindNothing) in new[] { ("a card", false), ("two cards", false), ("up to two cards", true), ("a creature card", true) })
            {
                var game = new TestGame().Main();
                for (var i = 0; i < 3; i++) game.PutOnTop(0, MockDecks.Creature("Beast " + i, "{G}", "Beast", 2, 2));
                game.Resolve(0, Sorcery($"Search your library for {what}, put {(what.StartsWith("a ") ? "it" : "them")} into your hand, then shuffle."), "G");
                Assert.That(game.Options.Contains("Find nothing"), Is.EqualTo(canFindNothing), what);
            }
        }

        // ---------------------------------------------------------------- Dividing damage and counters (601.2d)

        [Test]
        public void DamageIsDividedWhileTheSpellIsCast()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)) };
            game.Cast(0, Real("Fire Covenant"), "BCR");
            game.Say("4", bears[0].Name, bears[1].Name);
            Assert.That(game.Options.Take(3), Is.EqualTo(new[] { 1, 2, 3 }.Select(n => $"{n} for {bears[0].Name}")), "The other one needs at least 1.");
            game.Say("3 for " + bears[0].Name);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.ResolveStack();
            Assert.That((bears[0].Zone, bears[1].DamageMarked), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ATargetThatIsGoneTakesItsShareWithIt()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Creature(3, 3)), game.Put(1, Creature(4, 4)) };
            game.Resolve(0, Real("Inferno Titan"), "CCCCRR");
            game.Say(bears[0].Name, bears[1].Name, "No target", "2 for " + bears[0].Name);
            game.Engine.MoveCard(bears[0], ZoneType.Hand);
            game.ResolveStack();
            Assert.That(bears[1].DamageMarked, Is.EqualTo(1), "The 2 for the other one are lost.");
        }

        [Test]
        public void ACopyKeepsTheDivision()
        {
            var game = new TestGame().Main();
            var walls = new[] { game.Put(1, Creature(0, 8)), game.Put(1, Creature(0, 9)) };
            var spell = game.Cast(0, Real("Fire Covenant"), "BCR");
            game.Say("4", walls[0].Name, walls[1].Name, "3 for " + walls[0].Name);
            game.Cast(0, Real("Reverberate"), "RR", On(spell));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(walls.Select(w => w.DamageMarked), Is.EqualTo(new[] { 6, 2 }));
        }

        [Test]
        public void ASingleTargetGetsEverythingWithoutAQuestion()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Electrolyze"), "CUR", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        // ---------------------------------------------------------------- Suspend and vanishing (702.62, 702.63)

        private const string Time = CounterType.Time;

        private static CardInstance Suspended(TestGame game, int player, CardDefinition card, int counters)
        {
            var exiled = game.Put(player, card, ZoneType.Exile);
            Effects(game).AddCounters(exiled.InstanceId, Time, counters);
            return exiled;
        }

        [Test]
        public void TheLastTimeCounterMayBeRemovedByAnything()
        {
            var game = new TestGame().Main();
            var vision = Suspended(game, 1, Real("Ancestral Vision"), 1);
            game.Cast(0, Real("Clockspinning"), "UC", On(vision));
            game.PassAround();
            game.Choose(ChoiceType.Mode, "Remove a time counter");
            Assert.That(game.State.Stack, Has.Count.EqualTo(1), "Playing it is an ability of its own, which others can respond to.");
            Assert.That(vision.Zone, Is.EqualTo(ZoneType.Exile));
            game.PassAround();
            game.Choose(ChoiceType.Card, "Cast Ancestral Vision", player: 1);
            game.Say("P1");
            var before = game.Player(1).Hand.Count;
            game.ResolveStack();
            Assert.That((game.Player(1).Hand.Count, vision.Zone), Is.EqualTo((before + 3, ZoneType.Graveyard)));
        }

        [Test]
        public void ASuspendedCardThatIsNotPlayedStaysInExile()
        {
            var game = new TestGame().Main();
            var vision = Suspended(game, 0, Real("Ancestral Vision"), 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Cast nothing");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((vision.Zone, vision.IsSuspended, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, false, 0)));
        }

        [Test]
        public void ACreatureThatGainsSuspendComesBackWithHaste()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Real("Suspend"), "U", On(bear));
            Assert.That((bear.Zone, bear.GetCounters(Time), bear.IsSuspended), Is.EqualTo((ZoneType.Exile, 2, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(bear.GetCounters(Time), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack("Cast Bear");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 1, true)));
            game.Main(0);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(bear));
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((0, false)), "It has haste until its controller loses it.");
        }

        [Test]
        public void DelaySuspendsTheCounteredSpell()
        {
            var game = new TestGame().Main(1);
            var bear = game.Cast(1, Bear, "GG");
            game.Pass();
            game.Pass();
            game.Pass();
            game.Cast(0, Real("Delay"), "UC", On(bear));
            game.PassAround();
            Assert.That((bear.Zone, bear.GetCounters(Time), bear.IsSuspended), Is.EqualTo((ZoneType.Exile, 3, true)));
        }

        [Test]
        public void DelayDoesNothingToACommanderThatGoesToTheCommandZone()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, MockDecks.Creature("Queen", "{G}", "Bear", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(1, "G");
            game.Submit(new CastSpell(1, bear.InstanceId));
            for (var i = 0; i < 3; i++) game.Pass();
            game.Cast(0, Real("Delay"), "UC", On(bear));
            game.PassAround();
            game.Say("command zone");
            Assert.That((bear.Zone, bear.GetCounters(Time), bear.IsSuspended), Is.EqualTo((ZoneType.Command, 0, false)));
        }

        [Test]
        public void TaigamCopiesTheSpellAndSuspendsIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Taigam, Master Opportunist"));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            var second = game.Cast(0, Instant("You gain 3 life."), "G");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, second.Zone, second.GetCounters(Time)), Is.EqualTo((44, ZoneType.Exile, 4)));
        }

        [Test]
        public void JhoiraSuspendsACardFromTheHand()
        {
            var game = new TestGame().Main();
            var jhoira = game.Put(0, Real("Jhoira of the Ghitu"));
            var bear = game.Put(0, Bear, ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, jhoira, "Exile a nonland card");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.GetCounters(Time), bear.IsSuspended), Is.EqualTo((ZoneType.Exile, 4, true)));
        }

        [Test]
        public void ThePartingOfTheWaysSuspendsByManaValue()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(0, Bear);
            game.Resolve(0, Real("The Parting of the Ways"), "CCCCRR");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.GetCounters(Time), bear.IsSuspended), Is.EqualTo((ZoneType.Exile, 2, true)));
            Assert.That(game.Player(0).Exile.Count(c => c.Name == "Forest" && c.GetCounters(Time) == 0), Is.EqualTo(4));
        }

        [Test]
        public void AbilitiesOfASuspendedCardWorkInExile()
        {
            var game = new TestGame().Main();
            var gargadon = Suspended(game, 0, Real("Greater Gargadon"), 2);
            var kraken = Suspended(game, 0, Real("Deep-Sea Kraken"), 5);
            var dinosaurs = Suspended(game, 0, Real("Dinosaurs on a Spaceship"), 3);
            game.Put(0, Bear);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == gargadon.InstanceId));
            game.Use(0, gargadon, "Remove a time counter");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((gargadon.GetCounters(Time), game.Named(0, "Bear").Count), Is.EqualTo((1, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Main(1);
            game.Resolve(1, Instant("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(kraken.GetCounters(Time), Is.EqualTo(4));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            for (var i = 0; i < 20 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.Options.IndexOf("Cast nothing")));
            }
            Assert.That((dinosaurs.GetCounters(Time), game.Player(0).Battlefield.Count(c => c.IsToken && c.HasKeyword(Keyword.Flying))), Is.EqualTo((2, 1)));
        }

        [Test]
        public void VanishingEndsWithTheLastCounterHoweverItIsRemoved()
        {
            var game = new TestGame().Main();
            var hermit = game.Resolve(0, Real("Deep Forest Hermit"), "CCCGG");
            game.ResolveStack();
            Assert.That(hermit.GetCounters(Time), Is.EqualTo(3));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(hermit.GetCounters(Time), Is.EqualTo(2));
            game.Main(0);
            foreach (var left in new[] { 1, 0 })
            {
                game.Cast(0, Real("Clockspinning"), "UC", On(hermit));
                game.PassAround();
                game.Choose(ChoiceType.Mode, "Remove a time counter");
                Assert.That((hermit.GetCounters(Time), hermit.Zone), Is.EqualTo((left, ZoneType.Battlefield)));
            }
            game.ResolveStack();
            Assert.That(hermit.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase("Bear", true)]
        [TestCase("Deep Forest Hermit", false)]
        public void FleshDuplicateOnlyGainsVanishingWhenTheOriginalHasNone(string name, bool gains)
        {
            var game = new TestGame().Main();
            game.Put(1, name == "Bear" ? Bear : Real(name));
            var copy = game.Resolve(0, Real("Flesh Duplicate"), "UU");
            game.Say(name);
            game.ResolveStack();
            Assert.That((copy.GetCounters(Time), copy.Effective.Triggers.Count(t => t.When.Type == TriggerType.BeginningOfUpkeep)), Is.EqualTo((3, 1)), gains ? "It is only on the copy." : "It is there once.");
        }

        // ---------------------------------------------------------------- Miracle (702.94)

        [Test]
        public void ACardWithMiracleCanStayHidden()
        {
            var game = new TestGame().Main(1);
            var card = game.PutOnTop(0, Real("Reforge the Soul"));
            game.AdvanceTo(TurnStep.Draw, 0);
            var told = game.Events.Count;
            game.Choose(ChoiceType.Miracle, "Keep it hidden", player: 0);
            Assert.That((card.Zone, game.State.Stack.Count, game.State.PendingChoice), Is.EqualTo((ZoneType.Hand, 0, (PendingChoice)null)));
            Assert.That(game.Events.Skip(told).OfType<AbilityTriggered>(), Is.Empty);
        }

        [Test]
        public void MiracleIsAskedInTheMiddleOfASpellThatDrawsMore()
        {
            var game = new TestGame().Main();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.PutOnTop(0, Bear);
            var card = game.PutOnTop(0, Real("Reforge the Soul"));
            game.Pass();
            game.Pass();
            game.Pass();
            game.Cast(0, Instant("Draw two cards. You gain 2 life."), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Miracle));
            game.Say("Reveal it");
            Assert.That((game.Player(0).Life, card.Zone, game.State.Stack.Count), Is.EqualTo((42, ZoneType.Hand, 1)));
        }

        // ---------------------------------------------------------------- Sieges (310.12b)

        private static TestGame DefeatSegovia(out CardInstance siege)
        {
            var game = new TestGame().Main();
            siege = game.Resolve(0, RealTwoFacedCards.Real("Invasion of Segovia"), "CCU");
            game.Choose(ChoiceType.Player, "P2", 0);
            game.ResolveStack();
            game.Put(0, Enchantment("Whenever you cast a creature spell, you gain 5 life."));
            game.Resolve(0, Real("Lightning Bolt"), "R", On(siege));
            Assert.That((siege.Zone, siege.Defense), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Resolve(0, Real("Lightning Bolt"), "R", On(siege));
            return game;
        }

        [Test]
        public void ADefeatedSiegeIsCastWithItsOtherSideUp()
        {
            var game = DefeatSegovia(out var siege);
            game.PassAround();
            game.Say("Cast Caetus, Sea Tyrant of Segovia");
            Assert.That((siege.Zone, siege.ManaValue), Is.EqualTo((ZoneType.Stack, 3)), "The back has the mana value of the front.");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, siege.Zone, siege.Name, siege.IsBattle), Is.EqualTo((45, ZoneType.Battlefield, "Caetus, Sea Tyrant of Segovia", false)));
        }

        [Test]
        public void TheOtherSideOfASiegeCanBeCountered()
        {
            var game = DefeatSegovia(out var siege);
            game.PassAround();
            game.Say("Cast Caetus, Sea Tyrant of Segovia");
            game.PassAround(); // The life comes first.
            game.Pass();
            game.Cast(1, TestCards.Counterspell, "UU", On(siege));
            game.ResolveStack();
            Assert.That((siege.Zone, siege.Name), Is.EqualTo((ZoneType.Graveyard, "Invasion of Segovia")));
        }

        [Test]
        public void ADefeatedSiegeThatIsNotCastStaysInExile()
        {
            var game = DefeatSegovia(out var siege);
            game.ResolveStack("Cast nothing");
            Assert.That((siege.Zone, siege.Name), Is.EqualTo((ZoneType.Exile, "Invasion of Segovia")));
        }

        // ---------------------------------------------------------------- Entering the battlefield blocking (506.3e, 509.4)

        [Test]
        public void BrimazBringsASecondBlocker()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 4));
            var brimaz = game.Put(1, Real("Brimaz, King of Oreskos"));
            game.Fight(attacker, At(1), brimaz);
            game.ResolveStack();
            var token = game.Player(1).Battlefield.Single(c => c.IsToken);
            Assert.That(game.State.Combat.Attackers.Single().BlockerIds, Is.EqualTo(new[] { brimaz.InstanceId, token.InstanceId }));
            Assert.That(token.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard), "3 and 1 damage");
        }

        [Test]
        public void ACreatureThatEntersBlockingNeverBlocked()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 9, "Whenever this creature becomes blocked by a creature, you gain 1 life.\nWhenever this creature becomes blocked, you gain 10 life."));
            game.Put(1, Enchantment("Whenever a creature you control blocks, you gain 100 life."));
            game.Fight(attacker, At(1));
            game.Pass();
            game.Cast(1, Instant("Create a 1/1 green Saproling creature token that's blocking target creature attacking you."), "G", On(attacker));
            game.ResolveStack();
            game.Choose(0); // Which of the two comes first.
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((51, 40)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "It is blocked now.");
        }

        [Test]
        public void ATokenDoesNotBlockWhatIsGone()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(2, 4));
            game.Fight(attacker, At(1), game.Put(1, Real("Brimaz, King of Oreskos")));
            game.Engine.MoveCard(attacker, ZoneType.Hand);
            game.ResolveStack();
            Assert.That(game.Player(1).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            Assert.That(game.State.Combat.Attackers, Is.Empty);
        }

        // ---------------------------------------------------------------- Damage that goes elsewhere (614.9)

        [TestCase("Gandalf's Sanction", "URC", 2)]
        [TestCase("Ravenous Tyrannosaurus", "GRCCCC", 1)]
        public void ExcessDamageGoesToTheController(string name, string mana, int excess)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2));
            if (name == "Gandalf's Sanction")
            {
                for (var i = 0; i < 4; i++) game.Put(0, TestCards.LightningBolt, ZoneType.Graveyard);
                game.Resolve(0, Real(name), mana, On(bear));
            }
            else
            {
                var dino = game.Put(0, Real(name));
                game.Attack((dino, At(2)));
                game.Say(bear.Name);
                game.ResolveStack();
                excess = dino.Power - 2;
            }
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40 - excess)));
        }

        [Test]
        public void ExcessDamageIsDealtAtTheSameTime()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Creature(2, 2));
            game.Put(0, Creature(5, 5, "Trample\nWhenever this creature deals damage, draw a card."));
            var strong = game.Player(0).Battlefield.Single();
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Ram Through"), "GC", On(strong), On(bear));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Hand.Count), Is.EqualTo((37, cards + 1)));
        }

        [Test]
        public void SavingGraceTakesAllDamageOfTheTurn()
        {
            var game = new TestGame().Main();
            var (wall, bear) = (game.Put(0, Creature(0, 5)), game.Put(0, Creature(2, 2)));
            game.Resolve(0, Real("Saving Grace"), "CW", On(wall));
            game.ResolveStack();
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            Assert.That((game.Player(0).Life, bear.Zone, wall.DamageMarked), Is.EqualTo((40, ZoneType.Battlefield, 6)));
            game.Main(0);
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "Only that turn.");
        }

        [Test]
        public void GideonsSacrificeEndsWhenThePermanentLeaves()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2));
            game.Cast(0, Real("Gideon's Sacrifice"), "W");
            game.ResolveStack();
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            Assert.That((game.Player(0).Life, bear.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
        }

        // ---------------------------------------------------------------- Hone counters (122.1j) and flip cards (710)

        [Test]
        public void HoneCountersMakeTheEquippedCreatureStronger()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2));
            game.Put(1, Creature(1, 1));
            game.Put(1, Creature(1, 1));
            var sting = game.Cast(0, Real("Sting, Bilbo's Sword"), "CC");
            game.PassAround();
            game.Say("P1", bear.Name);
            game.ResolveStack();
            Assert.That((sting.GetCounters("hone"), sting.AttachedToId, bear.Power, bear.Toughness), Is.EqualTo((2, (int?)bear.InstanceId, 4, 2)));
            Assert.That(CardReasons.Get(game.State, bear, 0), Has.Some.Contains("+2/+0 from hone counters on Sting, Bilbo's Sword"));
            game.Resolve(0, Real("Dwalin, Weaponmaster"), "RC");
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(5));
        }

        [Test]
        public void RuneTailIsFlippedForGood()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2));
            game.Resolve(0, RealTwoFacedCards.Real("Rune-Tail, Kitsune Ascendant"), "CCW");
            var fox = game.Player(0).Battlefield.Single(c => c.ManaValue == 3);
            game.ResolveStack();
            Assert.That((fox.Name, fox.IsCreature, fox.ManaValue, fox.Effective.Colors.Single()), Is.EqualTo(("Rune-Tail's Essence", false, 3, ManaType.W)));
            game.Resolve(0, TestCards.LightningBolt, "R", On(bear));
            Assert.That(bear.DamageMarked, Is.EqualTo(0));
            game.Engine.MoveCard(fox, ZoneType.Hand);
            Assert.That(fox.Name, Is.EqualTo("Rune-Tail, Kitsune Ascendant"));
        }

        [Test]
        public void TheOtherSideOfASiegeCanBeASorcery()
        {
            var front = MockDecks.Card("Siege of Tests", "{G}", "Battle — Siege", "When this Siege enters, you gain 2 life.");
            front.Defense = "1";
            var game = new TestGame().Main();
            var siege = game.Resolve(0, TestCards.TwoFaced("transform", front, MockDecks.Card("Tested Song", "", "Sorcery", "You gain 7 life.")), "G");
            game.Say("P2");
            game.ResolveStack();
            game.Resolve(0, Real("Lightning Bolt"), "R", On(siege));
            game.ResolveStack("Cast Tested Song");
            Assert.That((game.Player(0).Life, siege.Zone, siege.Name), Is.EqualTo((49, ZoneType.Graveyard, "Siege of Tests")));
        }
    }
}

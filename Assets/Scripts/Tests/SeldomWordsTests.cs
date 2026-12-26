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
    /// Wordings of cards that are seldom played, which are only looked for when nothing else explains a line: clashes, foraging, the end of
    /// combat, cards that are revealed from an opening hand, lands that make other mana, abilities that remember what they exiled or chose, and
    /// permanents that come back later. With the official text of real cards, and what their rulings say.
    /// </summary>
    public sealed class SeldomWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition TwoFaced(string name) => RealTwoFacedCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Tale => MockDecks.Card("Tale", "{B}", "Sorcery", "Each opponent loses 1 life.");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Cancel => MockDecks.Card("Cancel", "{U}", "Instant", "Counter target spell.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{3}", "Artifact", "{T}: Add {C}.");
        private static CardDefinition Food => MockDecks.Card("Bread", "{1}", "Artifact — Food", "{2}, {T}, Sacrifice this artifact: You gain 3 life.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget At(CardInstance card) => TestGame.On(card);

        /// <summary>The first main phase of the first player, with empty hands.</summary>
        private static TestGame Start(int players = 4)
        {
            var game = new TestGame(players).Main();
            EmptyHands(game);
            return game;
        }

        private static void EmptyHands(TestGame game)
        {
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
        }

        private static bool IsLegal(TestGame game, int player, CardInstance spell, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, targets: targets)) == null;

        private static bool CanUse(TestGame game, int player, CardInstance card, string text = "") =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>()
                .Any(a => a.CardId == card.InstanceId && card.Effective.Activated.ElementAt(a.AbilityIndex).Text.Contains(text));

        private static void AddCounters(TestGame game, CardInstance card, string type, int amount) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, type, amount);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 60 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }
        }

        // ---------------------------------------------------------------- Dying, and coming back

        [Test]
        public void SaffiEriksdotterReturnsTheCreatureThatDiesThisTurn()
        {
            var game = Start();
            var saffi = game.Put(0, Real("Saffi Eriksdotter"));
            var bear = game.Put(0, TestGame.Bear);
            game.Use(0, saffi, "Sacrifice", At(bear));
            game.ResolveStack();
            game.Resolve(0, Murder, "B", At(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
            Assert.That(saffi.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SaffiEriksdotterDoesNotReturnACreatureOfSomebodyElse()
        {
            var game = Start();
            var saffi = game.Put(0, Real("Saffi Eriksdotter"));
            var bear = game.Put(1, TestGame.Bear);
            game.Use(0, saffi, "Sacrifice", At(bear));
            game.ResolveStack();
            game.Resolve(0, Murder, "B", At(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GoldenGuardianComesBackAsALandAfterItsFight()
        {
            var game = Start();
            var guardian = game.Put(0, TwoFaced("Golden Guardian"));
            var giant = game.Put(0, Creature("Giant", "{4}", 5, 5));
            game.GiveMana(0, "CC");
            game.Use(0, guardian, "fights", At(giant));
            game.ResolveStack();
            var land = game.Named(0, "Gold-Forge Garrison").Single();
            Assert.That(land.Effective.HasType("Land"), Is.True);
            Assert.That(giant.DamageMarked, Is.EqualTo(4));
        }

        [Test]
        public void PhytotitanReturnsTappedInTheNextUpkeep()
        {
            var game = Start();
            var titan = game.Put(0, Real("Phytotitan"));
            game.Resolve(0, Murder, "B", At(titan));
            game.ResolveStack();
            Assert.That(titan.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(titan.Zone, Is.EqualTo(ZoneType.Graveyard), "It waits for the upkeep of its owner.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Phytotitan").Single().IsTapped, Is.True);
        }

        [Test]
        public void PlagueReaverGoesToTheChosenOpponentInTheirUpkeep()
        {
            var game = Start();
            var reaver = game.Put(0, Real("Plague Reaver"));
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Use(0, reaver, "Discard two cards", At(2));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.Zero);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(game.Named(2, "Plague Reaver"), Is.Empty);
            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.ResolveStack();
            Assert.That(game.Named(2, "Plague Reaver"), Has.Count.EqualTo(1));
        }

        [Test]
        public void SecondSunriseReturnsOnlyWhatDiedThisTurn()
        {
            var game = Start();
            var old = game.Put(0, Creature("Old", "{G}", 1, 1), ZoneType.Graveyard);
            var own = game.Put(0, TestGame.Bear);
            var other = game.Put(1, Creature("Other", "{G}", 1, 1));
            game.Resolve(0, Murder, "B", At(own));
            game.Resolve(0, Murder, "B", At(other));
            game.Resolve(0, Real("Second Sunrise"), "CWW");
            Finish(game);
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
            Assert.That(game.Named(1, "Other"), Has.Count.EqualTo(1));
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ThrillingEncoreTakesTheCreaturesOfEverybody()
        {
            var game = Start();
            var own = game.Put(0, TestGame.Bear);
            var other = game.Put(1, Creature("Other", "{G}", 1, 1));
            var old = game.Put(2, Creature("Old", "{G}", 1, 1), ZoneType.Graveyard);
            game.Resolve(0, Murder, "B", At(own));
            game.Resolve(0, Murder, "B", At(other));
            game.Resolve(0, Real("Thrilling Encore"), "CCCCB");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "Bear", "Other" }));
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RecommissionGivesACounterOnlyToCreatures(bool isCreature)
        {
            var game = Start();
            var card = game.Put(0, isCreature ? TestGame.Bear : Rock, ZoneType.Graveyard);
            game.Resolve(0, Real("Recommission"), "CW", At(card));
            Finish(game);
            Assert.That(Counters(game.Named(0, card.Name).Single()), Is.EqualTo(isCreature ? 1 : 0));
        }

        [Test]
        public void EdgarBecomesHisCoffinAndComesBackAfterThreeUpkeeps()
        {
            var game = Start();
            var edgar = game.Put(0, TwoFaced("Edgar, Charmed Groom"));
            game.Resolve(0, Murder, "B", At(edgar));
            game.ResolveStack();
            Assert.That(game.Named(0, "Edgar Markov's Coffin"), Has.Count.EqualTo(1));
            for (var turn = 1; turn <= 3; turn++)
            {
                Assert.That(game.Named(0, "Edgar, Charmed Groom"), Is.Empty);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Finish(game);
                Assert.That(game.Named(0, "Vampire"), Has.Count.EqualTo(turn));
            }
            Assert.That(game.Named(0, "Edgar, Charmed Groom"), Has.Count.EqualTo(1));
        }

        [Test]
        public void DisaTheRestlessCatchesALhurgoyfThatIsMilledButNotOneThatDied()
        {
            var game = Start();
            game.Put(0, Real("Disa the Restless"));
            game.PutOnTop(0, Creature("Goyf", "{G}", 2, 2, "Lhurgoyf"));
            game.Resolve(0, TestCards.Sorcery("Mill a card.", "{G}"), "G");
            Finish(game);
            var goyf = game.Named(0, "Goyf").Single();
            game.Resolve(0, Murder, "B", At(goyf));
            Finish(game);
            Assert.That(game.Named(0, "Goyf"), Is.Empty);
        }

        [Test]
        public void SlimefootAndSqueeReturnWithACompanionOnlyFromTheGraveyard()
        {
            var game = Start();
            var pair = game.Put(0, Real("Slimefoot and Squee"));
            game.Put(0, Creature("Sprout", "{G}", 1, 1, "Saproling"));
            game.Put(0, Creature("Sprout", "{G}", 1, 1, "Saproling"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.GiveMana(0, "CBRG");
            Assert.That(CanUse(game, 0, pair), Is.False);
            game.Engine.MoveCard(pair, ZoneType.Graveyard);
            game.Use(0, pair, "Sacrifice a Saproling", At(bear));
            Finish(game);
            Assert.That(game.Named(0, "Slimefoot and Squee"), Has.Count.EqualTo(1));
            Assert.That(game.Named(0, "Bear"), Has.Count.EqualTo(1));
            Assert.That(game.Named(0, "Sprout"), Has.Count.EqualTo(1));
        }

        [Test]
        public void DarettiReturnsTheChosenArtifactAndNotTheSacrificedOne()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            var chosen = game.Put(0, MockDecks.Card("Engine", "{5}", "Artifact", ""), ZoneType.Graveyard);
            game.Resolve(0, Real("Daretti, Rocketeer Engineer"), "CCCCR");
            if (game.State.PendingChoice?.Type == ChoiceType.Target) game.Say("Engine");
            Finish(game);
            Assert.That(game.Named(0, "Engine"), Has.Count.EqualTo(1));
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Named(0, "Daretti, Rocketeer Engineer").Single().Effective.Power, Is.EqualTo(5));
        }

        [Test]
        public void TheSwordOfKaldraExilesWhatItsBearerHurts()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 20));
            var sword = game.Put(0, Real("Sword of Kaldra"));
            game.GiveMana(0, "CCCC");
            game.Use(0, sword, "Equip", At(bear));
            game.ResolveStack();
            Assert.That((bear.Effective.Power, bear.Effective.Toughness), Is.EqualTo((7, 7)));
            game.Resolve(0, MockDecks.Card("Duel", "{G}", "Sorcery", "Target creature you control fights target creature you don't control."), "G", At(bear), At(wall));
            game.ResolveStack();
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Mana and costs

        [Test]
        public void ContaminationMakesEveryLandGiveOneBlackMana()
        {
            var game = Start();
            game.Put(0, Real("Contamination"));
            var forest = game.Put(0, TestGame.Forest);
            var rich = game.Put(0, MockDecks.Card("Rich Land", "", "Land", "{T}: Add {G}{G}{G}."));
            var rock = game.Put(0, Rock);
            foreach (var card in new[] { forest, rich, rock }) game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).Single(a => (a as TapForMana)?.CardId == card.InstanceId || (a as ActivateAbility)?.CardId == card.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.B], game.Player(0).ManaPool[ManaType.C]), Is.EqualTo((2, 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ContaminationStaysOnlyForACreature(bool hasCreature)
        {
            var game = Start();
            var card = game.Put(0, Real("Contamination"));
            if (hasCreature) game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That(card.Zone, Is.EqualTo(hasCreature ? ZoneType.Battlefield : ZoneType.Graveyard));
            Assert.That(game.Named(0, "Bear"), Is.Empty);
        }

        [Test]
        public void DocSamsonAddsOneToEachKindOfCounterOnYourPermanents()
        {
            var game = Start();
            game.Put(0, Real("Doc Samson, Super Psychiatrist"));
            var bear = game.Put(0, TestGame.Bear);
            var other = game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Put two +1/+1 counters and a flying counter on target creature."), "G", At(bear));
            Finish(game);
            Assert.That((Counters(bear), bear.GetCounters("flying")), Is.EqualTo((3, 2)));
            game.Resolve(0, TestCards.Sorcery("Put two +1/+1 counters on target creature."), "G", At(other));
            Finish(game);
            Assert.That(Counters(other), Is.EqualTo(2));
        }

        [TestCase(3, 0, 40)]
        [TestCase(4, 2, 40)]
        [TestCase(8, 2, 32)]
        public void TellahCountsTheManaThatWasSpent(int mana, int drawn, int life)
        {
            var game = Start();
            var tellah = game.Put(0, Real("Tellah, Great Sage"));
            game.Resolve(0, MockDecks.Card("Big", "{" + mana + "}", "Artifact", ""), new string('C', mana));
            Finish(game);
            Assert.That(game.Named(0, "Hero"), Has.Count.EqualTo(1));
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(drawn));
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
            Assert.That(tellah.Zone, Is.EqualTo(mana == 8 ? ZoneType.Graveyard : ZoneType.Battlefield));
        }

        [Test]
        public void AlurenIsForEverybodyAndOnlyForSmallCreatures()
        {
            var game = Start();
            game.Put(0, Real("Aluren"));
            var bear = game.Put(1, TestGame.Bear, ZoneType.Hand);
            var giant = game.Put(1, Creature("Giant", "{3}{G}", 4, 4), ZoneType.Hand);
            game.Pass();
            Assert.That(IsLegal(game, 1, giant), Is.False);
            var cast = LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(a => a.CardId == bear.InstanceId);
            game.Submit(cast);
            Finish(game);
            Assert.That(game.Named(1, "Bear"), Has.Count.EqualTo(1));
        }

        [Test]
        public void HinataMakesTargetsCheaperForYouAndDearerForOthers()
        {
            var game = Start();
            game.Put(0, Real("Hinata, Dawn-Crowned"));
            var (one, two) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            var twin = MockDecks.Card("Twin Bolt", "{4}", "Instant", "Up to two target creatures get -1/-1 until end of turn.");
            var mine = game.Put(0, twin, ZoneType.Hand);
            game.GiveMana(0, "CC");
            Assert.That(IsLegal(game, 0, mine, At(one), GameTarget.None), Is.False);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, mine.InstanceId, targets: new[] { At(one), At(two) })), Is.Null);
            var theirs = game.Put(1, twin, ZoneType.Hand);
            game.Pass();
            game.GiveMana(1, "CCCCC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, theirs.InstanceId, targets: new[] { At(one) })), Is.Null);
            Assert.That(IsLegal(game, 1, theirs, At(one), At(two)), Is.False);
        }

        [Test]
        public void PowerArtifactLeavesAtLeastOneMana()
        {
            var game = Start();
            var machine = game.Put(0, MockDecks.Card("Machine", "{3}", "Artifact", "{2}: You gain 1 life.\n{5}: Draw a card."));
            game.Resolve(0, Real("Power Artifact"), "UU", At(machine));
            Assert.That(CanUse(game, 0, machine), Is.False);
            game.GiveMana(0, "C");
            Assert.That((CanUse(game, 0, machine, "gain"), CanUse(game, 0, machine, "Draw")), Is.EqualTo((true, false)));
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, 0, machine, "Draw"), Is.True);
        }

        [Test]
        public void TitheTakerTaxesOnlyInYourTurn()
        {
            var game = Start();
            game.Put(0, Real("Tithe Taker"));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            var machine = game.Put(1, MockDecks.Card("Machine", "{3}", "Artifact", "{1}: You gain 1 life."));
            game.Pass();
            game.GiveMana(1, "R");
            Assert.That((IsLegal(game, 1, bolt, At(0)), CanUse(game, 1, machine)), Is.EqualTo((false, false)));
            game.GiveMana(1, "C");
            Assert.That((IsLegal(game, 1, bolt, At(0)), CanUse(game, 1, machine)), Is.EqualTo((true, true)));
            game.Main(1);
            game.GiveMana(1, "R");
            Assert.That((IsLegal(game, 1, bolt, At(0)), CanUse(game, 1, machine)), Is.EqualTo((true, true)));
        }

        [Test]
        public void TheScourgeOfNelTothCostsTwoCreaturesFromTheGraveyard()
        {
            var game = Start();
            var scourge = game.Put(0, Real("Scourge of Nel Toth"), ZoneType.Graveyard);
            game.GiveMana(0, "BB");
            game.Put(0, TestGame.Bear);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == scourge.InstanceId), Is.False);
            game.Put(0, TestGame.Bear);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == scourge.InstanceId));
            Finish(game);
            Assert.That(game.Named(0, "Scourge of Nel Toth"), Has.Count.EqualTo(1));
            Assert.That(game.Named(0, "Bear"), Is.Empty);
        }

        [TestCase("G", true, false)]
        [TestCase("CU", false, true)]
        [TestCase("GCU", true, true)]
        public void WastescapeBattlemageAnswersForEachKickerThatWasPaid(string kicker, bool exiles, bool returns)
        {
            var game = Start();
            var rock = game.Put(1, Rock);
            var bear = game.Put(1, TestGame.Bear);
            var mage = game.Put(0, Real("Wastescape Battlemage"), ZoneType.Hand);
            game.GiveMana(0, "CC" + kicker);
            game.Submit(new CastSpell(0, mage.InstanceId, option: exiles && returns ? "Kicker {G} + Kicker {1}{U}" : exiles ? "Kicker {G}" : "Kicker {1}{U}"));
            Finish(game);
            Assert.That(rock.Zone, Is.EqualTo(exiles ? ZoneType.Exile : ZoneType.Battlefield));
            Assert.That(bear.Zone, Is.EqualTo(returns ? ZoneType.Hand : ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Fights and the end of combat

        [Test]
        public void MandateOfPeaceEndsTheCombatPhase()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var mandate = game.Put(0, Real("Mandate of Peace"), ZoneType.Hand);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(0, "CW");
            Assert.That(IsLegal(game, 0, mandate), Is.False, "Only during combat.");
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((bear, At(0)));
            game.Pass();
            game.GiveMana(1, "R");
            game.GiveMana(0, "CW");
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Submit(new CastSpell(0, mandate.InstanceId));
            game.PassAround();
            Assert.That(game.State.Step, Is.EqualTo(TurnStep.PostcombatMain));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Assert.That(game.State.Combat, Is.Null);
            Assert.That(mandate.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(1, "R");
            Assert.That(IsLegal(game, 1, bolt, At(0)), Is.False);
        }

        [Test]
        public void ZilorthaMeasuresDamageByPower()
        {
            var game = Start();
            game.Put(0, Real("Zilortha, Strength Incarnate"));
            var small = game.Put(0, Creature("Small", "{G}", 4, 1));
            var wall = game.Put(0, Creature("Wall", "{G}", 1, 9));
            game.Resolve(0, Bolt, "R", At(small));
            game.Resolve(0, Bolt, "R", At(wall));
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ArchelosDecidesHowOtherPermanentsEnter()
        {
            var game = Start();
            var archelos = game.Put(0, Real("Archelos, Lagoon Mystic"));
            game.Resolve(0, MockDecks.Card("Slow Rock", "{1}", "Artifact", "This artifact enters tapped."), "C");
            Assert.That(game.Named(0, "Slow Rock").Single().IsTapped, Is.False);
            archelos.IsTapped = true;
            game.Resolve(0, Rock, "CCC");
            Assert.That(game.Named(0, "Rock").Single().IsTapped, Is.True);
        }

        [Test]
        public void GrothamaFightsWhoeverWantsToAndPaysForItInCards()
        {
            var game = Start();
            var grothama = game.Put(0, Real("Grothama, All-Devouring"));
            var giant = game.Put(1, Creature("Giant", "{4}", 5, 20));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            EmptyHands(game);
            game.Attack((giant, At(2)));
            game.ResolveStack("Yes");
            Assert.That((grothama.DamageMarked, giant.DamageMarked), Is.EqualTo((5, 10)));
            game.Resolve(1, Bolt, "R", At(grothama));
            Assert.That(grothama.Zone, Is.EqualTo(ZoneType.Graveyard));
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Hand.Count()), Is.EqualTo(new[] { 0, 8, 0, 0 }));
        }

        [TestCase("Island")]
        [TestCase("Forest")]
        public void AdrestiaDrawsForAnAssassinInTheCrew(string land)
        {
            var game = Start();
            var ship = game.Put(0, Real("Adrestia"));
            var assassin = game.Put(0, Creature("Killer", "{B}", 1, 1, land == "Island" ? "Assassin" : "Bear"));
            game.Put(1, MockDecks.BasicLand(land == "Island" ? 'U' : 'G'));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            EmptyHands(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == ship.InstanceId));
            Finish(game);
            Assert.That(assassin.IsTapped, Is.True);
            game.Attack((ship, At(1)));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(land == "Island" ? 1 : 0));
            Assert.That(ship.Effective.HasType("Assassin"), Is.EqualTo(land == "Island"));
        }

        [Test]
        public void PartyDudeHelpsAnAttackerOnTheThirdLevel()
        {
            var game = Start();
            var dude = game.Put(0, Real("Party Dude"));
            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CGCCCCG");
            game.Use(0, dude, "Level 2");
            game.ResolveStack();
            game.Use(0, dude, "Level 3");
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Shatter", "{R}", "Instant", "Destroy target artifact."), "R", At(game.Put(1, Rock)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var cards = game.Player(0).Hand.Count();
            game.Attack((bear, At(2)));
            game.ResolveStack("Bear");
            Assert.That(bear.Effective.Power, Is.EqualTo(2 + cards));
        }

        // ---------------------------------------------------------------- What enters, grows and turns

        [Test]
        public void PawpatchRecruitHelpsAnotherCreature()
        {
            var game = Start();
            game.Put(0, Real("Pawpatch Recruit"));
            var bear = game.Put(0, TestGame.Bear);
            game.Main(1);
            game.Cast(1, Bolt, "R", At(bear));
            Assert.That(game.State.PendingChoice?.Type ?? ChoiceType.Target, Is.EqualTo(ChoiceType.Target));
            if (game.State.PendingChoice != null)
            {
                Assert.That(string.Join("|", game.Options), Does.Not.Contain("Bear"));
                game.Say("Pawpatch");
            }
            Finish(game);
            Assert.That(Counters(game.Named(0, "Pawpatch Recruit").Single()), Is.EqualTo(1));
        }

        [Test]
        public void ExperimentTwelveDoublesWhatIsTurnedFaceUp()
        {
            var game = Start();
            var card = game.Put(0, Real("Experiment Twelve"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: card.PlayableFaces.Last()));
            Finish(game);
            Assert.That(card.IsFaceDown, Is.True);
            game.GiveMana(0, "CCCCG");
            game.Use(0, card, "disguise cost");
            Finish(game);
            Assert.That((card.Effective.Power, Counters(card)), Is.EqualTo((8, 4)));
        }

        [Test]
        public void NornsInquisitorStrengthensAPhyrexianThatTransforms()
        {
            var game = Start();
            game.Resolve(0, Real("Norn's Inquisitor"), "CW");
            Finish(game);
            var incubator = game.Named(0, "Incubator").Single();
            Assert.That(Counters(incubator), Is.EqualTo(2));
            game.GiveMana(0, "CC");
            game.Use(0, incubator, "Transform");
            Finish(game);
            Assert.That(Counters(incubator), Is.EqualTo(3));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JasonBrightDrawsForAZombieWithAnotherPower(bool isChanged)
        {
            var game = Start();
            game.Put(0, Real("Jason Bright, Glowing Prophet"));
            var zombie = game.Put(0, Creature("Ghoul", "{B}", 2, 2, "Zombie"));
            if (isChanged) AddCounters(game, zombie, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Murder, "B", At(zombie));
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(isChanged ? 1 : 0));
        }

        [Test]
        public void ShangChiDrawsFiveForTheTenthCounter()
        {
            var game = Start();
            var master = game.Put(0, Real("Shang-Chi and the Ten Rings"));
            AddCounters(game, master, CounterType.PlusOnePlusOne, 8);
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Finish(game);
            Assert.That((Counters(master), game.Player(0).Life), Is.EqualTo((9, 40)));
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count(), game.Player(0).Life, Counters(master)), Is.EqualTo((7, 45, 15)));
        }

        [Test]
        public void AvenCourierCopiesAKindOfCounterOnlyWhereItIsMissing()
        {
            var game = Start();
            var bird = game.Put(0, Real("Aven Courier"));
            var (one, two) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Elf", "{G}", 1, 1)));
            AddCounters(game, one, CounterType.Stun, 1);
            game.Attack((bird, At(1)));
            game.Say("Elf");
            Finish(game);
            Assert.That(two.GetCounters(CounterType.Stun), Is.EqualTo(1));
        }

        [Test]
        public void PhyrexianProcessorRemembersTheLifeThatWasPaid()
        {
            var game = Start();
            game.Cast(0, Real("Phyrexian Processor"), "CCCC");
            game.PassAround();
            game.Choose(game.State.PendingChoice.Type, "7");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(33));
            var processor = game.Named(0, "Phyrexian Processor").Single();
            game.GiveMana(0, "CCCC");
            game.Use(0, processor, "Create");
            Finish(game);
            Assert.That(game.Named(0, "Phyrexian Minion").Single().Effective.Power, Is.EqualTo(7));
        }

        [Test]
        public void IndoraptorAsksForACreatureOrDealsDamage()
        {
            var game = Start(2);
            game.Resolve(0, Bolt, "R", At(1));
            game.Resolve(0, Real("Indoraptor, the Perfect Hybrid"), "CBR");
            var hybrid = game.Named(0, "Indoraptor, the Perfect Hybrid").Single();
            Assert.That(Counters(hybrid), Is.EqualTo(3));
            game.Resolve(0, Bolt, "R", At(hybrid));
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(game.Options.Count - 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 3 - 6));
        }

        // ---------------------------------------------------------------- What was exiled, chosen or paid

        [Test]
        public void SmirkingSpelljackerCastsTheSpellThatItTook()
        {
            var game = Start();
            game.Main(1);
            game.GiveMana(1, "R");
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var djinn = game.Cast(0, Real("Smirking Spelljacker"), "CCCCU");
            game.PassAround();
            if (game.State.PendingChoice != null) game.Say("Bolt");
            game.ResolveStack();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((djinn, At(1)));
            game.ResolveStack("Cast Bolt", "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void CemeteryGatekeeperHurtsWhoeverPlaysTheKindItExiled()
        {
            var game = Start();
            var land = game.Put(1, TestGame.Forest, ZoneType.Graveyard);
            game.Resolve(0, Real("Cemetery Gatekeeper"), "CR");
            Finish(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            game.Resolve(0, Tale, "B");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            var own = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, own.InstanceId));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(38));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LobeliaTakesOnlyACreatureThatDiedThisTurn(bool hasDied)
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{4}", 4, 4), hasDied ? ZoneType.Battlefield : ZoneType.Graveyard);
            if (hasDied) game.Resolve(0, Murder, "B", At(giant));
            game.Resolve(0, Real("Lobelia Sackville-Baggins"), "CCB");
            Finish(game);
            Assert.That(giant.Zone, Is.EqualTo(hasDied ? ZoneType.Exile : ZoneType.Graveyard));
            Assert.That(game.Named(0, "Treasure"), Has.Count.EqualTo(hasDied ? 4 : 0));
        }

        [Test]
        public void InvasionOfTarkirCountsRevealedDragons()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(0, Creature("Drake " + i, "{R}", 1, 1, "Dragon"), ZoneType.Hand);
            game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Hand);
            game.Cast(0, TwoFaced("Invasion of Tarkir"), "CR");
            game.PassAround();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindIndex(o => o.Contains("Drake") || o == "P2");
                game.Choose(index < 0 ? 0 : index);
                game.ResolveStack();
            }
            Assert.That(game.Player(2).Life, Is.EqualTo(36));
        }

        [Test]
        public void ConnectingTheDotsHidesWhatItExilesAndGivesItBack()
        {
            var game = Start();
            var dots = game.Put(0, Real("Connecting the Dots"));
            var (one, two) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Attack((one, At(1)), (two, At(1)));
            Finish(game);
            var exiled = game.Player(0).Exile.Where(c => c.IsHidden).ToList();
            Assert.That(exiled, Has.Count.EqualTo(2));
            EmptyHands(game);
            game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.Use(0, dots, "Discard your hand");
            Finish(game);
            Assert.That(game.Player(0).Hand.Select(c => c.InstanceId), Is.EquivalentTo(exiled.Select(c => c.InstanceId)));
        }

        [Test]
        public void RexHasTheAbilitiesOfTheCardsWithBrainCounters()
        {
            var game = Start();
            var rex = game.Put(0, Real("Rex, Cyber-Hound"));
            var healer = game.Put(1, MockDecks.Card("Healer", "{W}", "Creature — Cleric", "{1}: You gain 2 life."), ZoneType.Graveyard);
            game.Player(0).ChangeCounters(CounterType.Energy, 2);
            game.Use(0, rex, "brain counter", At(healer));
            Finish(game);
            Assert.That((healer.Zone, healer.GetCounters("brain")), Is.EqualTo((ZoneType.Exile, 1)));
            game.GiveMana(0, "C");
            game.Use(0, rex, "gain 2 life");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [TestCase(1)]
        [TestCase(5)]
        public void BehemothOfVaultZeroPaysForWhatItDestroys(int cost)
        {
            var game = Start();
            game.Resolve(0, Real("Behemoth of Vault 0"), "CCCCCC");
            Finish(game);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(4));
            var target = game.Put(1, MockDecks.Card("Gem", "{" + cost + "}", "Artifact", ""));
            game.Resolve(0, Murder, "B", At(game.Named(0, "Behemoth of Vault 0").Single()));
            for (var i = 0; i < 9 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Gem"))));
            }
            Assert.That(target.Zone, Is.EqualTo(cost <= 4 ? ZoneType.Graveyard : ZoneType.Battlefield));
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(cost <= 4 ? 4 - cost : 4));
        }

        [Test]
        public void QuestForPureFlameDoublesTheDamageOfThisTurn()
        {
            var game = Start();
            var quest = game.Put(0, Real("Quest for Pure Flame"));
            for (var i = 0; i < 4; i++)
            {
                game.Resolve(0, Bolt, "R", At(1));
                game.ResolveStack("Yes");
            }
            Assert.That(quest.GetCounters("quest"), Is.EqualTo(4));
            game.Use(0, quest, "Remove four");
            Finish(game);
            game.Resolve(0, Bolt, "R", At(2));
            Finish(game);
            game.Pass();
            game.Resolve(1, Bolt, "R", At(3));
            Assert.That((game.Player(2).Life, game.Player(3).Life), Is.EqualTo((34, 37)));
        }

        // ---------------------------------------------------------------- Drawing, discarding and libraries

        [Test]
        public void AnjeFalkenrathUntapsOnlyForMadness()
        {
            var game = Start();
            var anje = game.Put(0, Real("Anje Falkenrath"));
            var plain = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Use(0, anje, "Draw a card");
            Finish(game);
            Assert.That((plain.Zone, anje.IsTapped), Is.EqualTo((ZoneType.Graveyard, true)));
            EmptyHands(game);
            anje.IsTapped = false;
            game.Put(0, MockDecks.Card("Fit", "{5}", "Sorcery", "Draw a card.\nMadness {4}"), ZoneType.Hand);
            game.Use(0, anje, "Draw a card");
            Finish(game);
            Assert.That(anje.IsTapped, Is.False);
        }

        [Test]
        public void QuantumRiddlerDrawsOneMoreWithAnEmptyHand()
        {
            var game = Start();
            game.Cast(0, Real("Quantum Riddler"), "CCCUU");
            game.Choose(ChoiceType.CastingOption, "{3}{U}{U}");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(2));
            game.Resolve(0, TestCards.Sorcery("Draw two cards."), "G");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(4), "Two cards in hand are too many for another one.");
        }

        [Test]
        public void NeerdivLikesTheGraveyard()
        {
            var game = Start();
            var neerdiv = game.Put(0, Real("Neerdiv, Devious Diver"));
            var spell = game.Put(0, MockDecks.Card("Echo", "{G}", "Sorcery", "You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
            Finish(game);
            var ghoul = game.Put(0, MockDecks.Card("Crawler", "{B}", "Creature — Zombie", "{1}, Exile this card from your graveyard: You gain 1 life."), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            game.Use(0, ghoul, "Crawler from your graveyard");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count(), Counters(neerdiv)), Is.EqualTo((2, 2)));
        }

        [TestCase(4, 1)]
        [TestCase(5, 2)]
        public void TaintedIndulgenceLooksForFiveManaValues(int values, int kept)
        {
            var game = Start();
            for (var i = 1; i <= values; i++) game.Put(0, MockDecks.Card("Value " + i, "{" + i + "}", "Artifact", ""), ZoneType.Graveyard);
            game.PutOnTop(0, MockDecks.Card("Two", "{2}", "Artifact", ""));
            game.PutOnTop(0, MockDecks.Card("Two", "{2}", "Artifact", ""));
            game.Resolve(0, Real("Tainted Indulgence"), "UB");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(kept));
        }

        [Test]
        public void TheAncientOneMillsByTheDiscardedCard()
        {
            var game = Start();
            var god = game.Put(0, Real("The Ancient One"));
            game.PutOnTop(0, MockDecks.Card("Five", "{5}", "Artifact", ""));
            game.GiveMana(0, "CCUB");
            game.Use(0, god, "Draw a card");
            game.ResolveStack();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++)
            {
                game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o == "P2")));
                game.ResolveStack();
            }
            Assert.That(game.Player(2).Graveyard.Count(), Is.EqualTo(5));
        }

        [Test]
        public void IllTimedExplosionUsesTheGreatestManaValueOfTheDiscardedCards()
        {
            var game = Start();
            var wall = game.Put(1, Creature("Wall", "{G}", 0, 9));
            game.PutOnTop(0, MockDecks.Card("Four", "{4}", "Artifact", ""));
            game.PutOnTop(0, MockDecks.Card("Two", "{2}", "Artifact", ""));
            game.Resolve(0, Real("Ill-Timed Explosion"), "CCUR");
            Finish(game);
            Assert.That(wall.DamageMarked, Is.EqualTo(4));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SwallowedByLeviathanSurveilsAlsoWhenTheOtherPlayerPays(bool pays)
        {
            var game = Start();
            game.Main(1);
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            game.GiveMana(1, "RCCCC");
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Cast(0, Real("Swallowed by Leviathan"), "CCU", At(bolt));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(game.State.PendingChoice.PlayerId == 0 || pays ? 0 : game.Options.Count - 1);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(pays ? 37 : 40));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SinProdderGivesTheCardUnlessAnOpponentTakesTheDamage(bool takesDamage)
        {
            var game = Start();
            game.Put(0, Real("Sin Prodder"));
            game.AdvanceTo(TurnStep.EndStep, 3);
            EmptyHands(game);
            game.PutOnTop(0, MockDecks.Card("Five", "{5}", "Artifact", ""));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Say(takesDamage && game.State.PendingChoice.PlayerId == 2 ? "Yes" : "No");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(takesDamage ? new[] { 40, 40, 35, 40 } : new[] { 40, 40, 40, 40 }));
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Five"), Is.EqualTo(takesDamage ? 0 : 1));
        }

        [Test]
        public void NashiTakesLegendaryCardsAndEnchantments()
        {
            var game = Start();
            var nashi = game.Put(0, Real("Nashi, Searcher in the Dark"));
            game.Attack((nashi, At(1)));
            EmptyHands(game);
            game.PutOnTop(0, Glow);
            game.PutOnTop(0, MockDecks.Card("Crown", "{3}", "Legendary Artifact", ""));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Glow", "Crown" }));
            Assert.That(Counters(nashi), Is.Zero);
        }

        // ---------------------------------------------------------------- Clashes, foraging and what several players decide

        [TestCase("{5}", "{2}", 1)]
        [TestCase("{2}", "{5}", 0)]
        [TestCase("{3}", "{3}", 0)]
        public void MarvoDrawsWhenHisCardIsWorthMore(string own, string theirs, int drawn)
        {
            var game = Start();
            var marvo = game.Put(0, Real("Marvo, Deep Operative"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            EmptyHands(game);
            game.PutOnTop(0, MockDecks.Card("Own", own, "Artifact", ""));
            game.PutOnTop(2, MockDecks.Card("Theirs", theirs, "Artifact", ""));
            game.Attack((marvo, At(2)));
            for (var i = 0; i < 20 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("bottom") || o.Contains("Cast nothing"))));
            }
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(drawn));
            Assert.That((game.Player(0).Library.Last().Name, game.Player(2).Library.Last().Name), Is.EqualTo(("Own", "Theirs")).Or.EqualTo(("Forest", "Forest")));
            Assert.That(game.Player(0).Library.Concat(game.Player(2).Library).Count(c => c.Name == "Own" || c.Name == "Theirs"), Is.EqualTo(2));
        }

        [Test]
        public void HoardersGreedGoesOnWhileYouWin()
        {
            var game = Start(2);
            game.PutOnTop(1, TestGame.Forest);
            foreach (var cost in new[] { "", "", "{4}", "", "", "" }.Reverse()) game.PutOnTop(0, cost == "" ? TestGame.Forest : MockDecks.Card("Gem", cost, "Artifact", ""));
            game.Resolve(0, Real("Hoarder's Greed"), "CCCB");
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("bottom"))));
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count()), Is.EqualTo((36, 4)));
        }

        [TestCase("Food")]
        [TestCase("Graveyard")]
        [TestCase("Mana")]
        public void FeedTheCycleCanBePaidInThreeWays(string way)
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var bread = way == "Food" ? game.Put(0, Food) : null;
            var exiled = game.Player(0).Exile.Count(c => c.Name == "Forest");
            for (var i = 0; i < 3 && way == "Graveyard"; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var spell = game.Put(0, Real("Feed the Cycle"), ZoneType.Hand);
            game.GiveMana(0, "CB");
            if (way == "Mana")
            {
                Assert.That(IsLegal(game, 0, spell, At(bear)), Is.False);
                game.GiveMana(0, "B");
            }
            var options = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == spell.InstanceId).ToList();
            Assert.That(options, Has.Count.EqualTo(1));
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(bear) }));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(bread?.Zone ?? ZoneType.Graveyard, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Exile.Count(c => c.Name == "Forest"), Is.EqualTo(exiled + (way == "Graveyard" ? 3 : 0)));
        }

        [Test]
        public void TheValeyardMakesOpponentsChooseTwice()
        {
            var game = Start(2);
            game.Put(0, Real("The Valeyard"));
            game.Put(0, Real("The Dalek Emperor"));
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That(2 - game.Named(1, "Bear").Count + game.Named(0, "Dalek").Count, Is.EqualTo(2), "Two choices were made.");
        }

        [Test]
        public void HiveMindCopiesForEverybodyElse()
        {
            var game = Start();
            game.Put(0, Real("Hive Mind"));
            game.Resolve(0, Tale, "B");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 37, 37, 37, 37 }));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OsseousSticktwisterSparesWhoGivesSomethingUp(bool givesUp)
        {
            var game = Start(2);
            game.Put(0, Real("Osseous Sticktwister"));
            foreach (var card in new[] { TestGame.Forest, TestGame.Bear, Rock, Bolt }) game.Put(0, card, ZoneType.Graveyard);
            var rock = game.Put(1, Rock);
            game.AdvanceTo(TurnStep.EndStep, 0);
            EmptyHands(game);
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(givesUp ? 0 : game.Options.Count - 1);
            Assert.That(rock.Zone, Is.EqualTo(givesUp ? ZoneType.Graveyard : ZoneType.Battlefield));
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo(givesUp ? (40, 40) : (42, 38)));
        }

        [Test]
        public void PoxTakesAThirdRoundedUp()
        {
            var game = Start(2);
            for (var i = 0; i < 4; i++)
            {
                game.Put(1, TestGame.Forest, ZoneType.Hand);
                game.Put(1, TestGame.Bear);
                game.Put(1, TestGame.Forest);
            }
            game.Resolve(0, Real("Pox"), "BBB");
            Finish(game);
            var player = game.Player(1);
            Assert.That((player.Life, player.Hand.Count(), game.Named(1, "Bear").Count, game.Named(1, "Forest").Count), Is.EqualTo((26, 2, 2, 2)));
        }

        [Test]
        public void HarshMercySparesTheChosenTypes()
        {
            var game = Start(2);
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            var orc = game.Put(1, Creature("Orc", "{R}", 1, 1, "Orc"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Harsh Mercy"), "CCW");
            game.Say("Elf", "Orc");
            Assert.That((elf.Zone, orc.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void StickTogetherLeavesAParty()
        {
            var game = Start(2);
            foreach (var type in new[] { "Cleric", "Rogue", "Rogue", "Warrior", "Bear" }) game.Put(1, Creature("The " + type, "{G}", 1, 1, type));
            game.Resolve(0, Real("Stick Together"), "CCCWW");
            Finish(game);
            Assert.That(game.Player(1).Battlefield.Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "The Cleric", "The Rogue", "The Warrior" }));
        }

        [Test]
        public void ContractualSafeguardGivesTheShieldOnlyInTheMainPhase()
        {
            var game = Start();
            var (one, two) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Elf", "{G}", 1, 1)));
            game.Cast(0, Real("Contractual Safeguard"), "CCW");
            Finish(game);
            Assert.That((one.GetCounters("shield"), two.GetCounters("shield")), Is.EqualTo((1, 1)));
        }

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void BrowbeatDrawsWhenNobodyTakesTheDamage(int answer, bool draws)
        {
            var game = Start(2);
            game.Resolve(0, Real("Browbeat"), "CCR", At(0));
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Say(answer == 1 && game.State.PendingChoice.PlayerId == 1 ? "Yes" : "No");
            Assert.That((game.Player(0).Hand.Count(), game.Player(1).Life), Is.EqualTo(draws ? (3, 40) : (0, 35)));
        }

        // ---------------------------------------------------------------- Winning, losing and numbers

        [TestCase(true)]
        [TestCase(false)]
        public void CoalitionVictoryNeedsAllLandTypesAndColors(bool isComplete)
        {
            var game = Start(2);
            foreach (var type in new[] { 'W', 'U', 'B', 'R', 'G' }) game.Put(0, MockDecks.BasicLand(type));
            game.Put(0, Creature("Angel", "{W}{U}{B}", 1, 1));
            game.Put(0, Creature("Orc", isComplete ? "{R}{G}" : "{R}", 1, 1));
            game.Resolve(0, Real("Coalition Victory"), "CCCWUBRG");
            Assert.That(game.State.IsGameOver, Is.EqualTo(isComplete));
            if (isComplete) Assert.That(game.State.LivingPlayers.Single().PlayerId, Is.EqualTo(0));
        }

        [TestCase(6)]
        [TestCase(5)]
        public void AtemsisWinsWithSixManaValues(int values)
        {
            var game = Start(2);
            var sphinx = game.Put(0, Real("Atemsis, All-Seeing"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            EmptyHands(game);
            for (var i = 0; i < values; i++) game.Put(0, MockDecks.Card("Value " + i, i == 0 ? "" : "{" + i + "}", "Artifact", ""), ZoneType.Hand);
            game.Attack((sphinx, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(game.State.IsGameOver, Is.EqualTo(values == 6));
        }

        [Test]
        public void EternityVesselRemembersYourLife()
        {
            var game = Start();
            game.Resolve(0, Real("Eternity Vessel"), "CCCCCC");
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37));
            game.Submit(new PlayLand(0, game.Put(0, TestGame.Forest, ZoneType.Hand).InstanceId));
            game.ResolveStack("Yes");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void LichsMasteryAsksForSomethingForEachLostLife()
        {
            var game = Start();
            var mastery = game.Put(0, Real("Lich's Mastery"));
            for (var i = 0; i < 4; i++) game.Put(0, TestGame.Forest);
            game.Resolve(0, Bolt, "R", At(0));
            for (var i = 0; i < 9 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            }
            Assert.That((game.Named(0, "Forest").Count, mastery.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void AnimalFriendDoesNotCountItself()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Animal Friend"), "CG", At(bear));
            game.Resolve(0, MockDecks.Card("Cape", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +0/+1."), "W", At(bear));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That(Counters(game.Named(0, "Squirrel").Single()), Is.EqualTo(1));
        }

        [Test]
        public void RelentlessDeadReturnsAZombieForItsManaValue()
        {
            var game = Start();
            var dead = game.Put(0, Real("Relentless Dead"));
            var ghoul = game.Put(0, Creature("Ghoul", "{1}{B}", 2, 2, "Zombie"), ZoneType.Graveyard);
            game.GiveMana(0, "BBB");
            game.Resolve(0, Murder, "B", At(dead));
            for (var i = 0; i < 12 && (game.State.Stack.Count > 0 || game.State.PendingChoice != null); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Ghoul"))));
            }
            Assert.That((dead.Zone, ghoul.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- The first cards of a game

        /// <summary>A game in which the first player has only this card, and has just kept a hand of seven.</summary>
        private static TestGame StartWith(string name) =>
            new TestGame(new[] { Enumerable.Repeat(Real(name), 60), Enumerable.Repeat(TestGame.Forest, 60) });

        /// <summary>Reveals some of the seven cards.</summary>
        private static void Reveal(TestGame game, int count)
        {
            for (var i = 0; i < 7; i++) game.Say(i < count ? "Reveal" : "No");
        }

        [Test]
        public void SphinxOfForesightScriesInTheFirstUpkeepOnly()
        {
            var game = StartWith("Sphinx of Foresight");
            Reveal(game, 1);
            Assert.That((game.State.Step, game.State.Stack.Count), Is.EqualTo((TurnStep.Upkeep, 1)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            Finish(game);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.Zero);
        }

        [Test]
        public void DevourerOfDestinyKeepsOneOfFourCards()
        {
            var game = StartWith("Devourer of Destiny");
            Reveal(game, 1);
            game.ResolveStack();
            var before = game.Player(0).Library.Count;
            Finish(game);
            Assert.That((before - game.Player(0).Library.Count, game.Player(0).Exile.Count), Is.EqualTo((3, 3)));
        }

        [Test]
        public void ChancellorOfTheAnnexTaxesTheFirstSpellOfAnOpponent()
        {
            var game = StartWith("Chancellor of the Annex");
            Reveal(game, 1);
            game.Main(1);
            game.Cast(1, Tale, "B");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "They could not pay {1}, so the spell is countered.");
            game.Cast(1, Tale, "B");
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }
    }
}

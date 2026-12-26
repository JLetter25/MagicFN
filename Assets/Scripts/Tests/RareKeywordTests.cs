using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Keywords of the official rules that only few and old cards have, with those cards: unleash, tribute, amplify, landwalk of all kinds, rampage, provoke, soulshift, ingest, surge, conspire,
    /// transfigure, absorb, frenzy and recruit.
    /// </summary>
    public sealed class RareKeywordTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") => MockDecks.Card(name, cost, "Creature — " + type, text, power, toughness);
        private static CardDefinition Ogre => Creature("Ogre", "{2}{R}", 3, 3, "Ogre");
        private static CardDefinition Land(string name, string type) => MockDecks.Card(name, "", type, "");

        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static void Add(TestGame game, CardInstance card, int count) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, count);

        /// <summary>A game in which nobody has a hand.</summary>
        private static TestGame EmptyHands(int players = 4)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static string BlockError(TestGame game, CardInstance blocker, CardInstance attacker) =>
            ActionRules.GetBlockerError(game.State, blocker.ControllerId, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));

        // ---------------------------------------------------------------- Unleash (702.98)

        [Test]
        public void UnleashIsAChoiceAsItEnters()
        {
            var game = new TestGame(2).Main();
            var (first, second) = (game.Resolve(0, Real("Rakdos Cackler"), "B"), (CardInstance)null);
            game.Say("Enter with a");
            second = game.Resolve(0, Real("Rakdos Cackler"), "R");
            game.Say("Enter without");
            Assert.That((first.Power, first.Toughness, second.Power, second.Toughness), Is.EqualTo((2, 2, 1, 1)));

            game.Main(1);
            var bear = game.Put(1, Bear);
            game.Attack((bear, GameTarget.Player(0)));
            game.PassAround();
            Assert.That(BlockError(game, first, bear), Does.Contain("unleashed"));
            Assert.That(BlockError(game, second, bear), Is.Null);
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(second.InstanceId, bear.InstanceId)));
            // "Putting a +1/+1 counter on a creature with unleash that's already blocking won't remove it from combat. It will continue to block."
            Add(game, second, 1);
            Assert.That(game.State.Combat.Attackers.Single().BlockerIds, Is.EqualTo(new[] { second.InstanceId }));
            Assert.That(BlockError(game, second, bear), Is.Not.Null, "It can't block with any +1/+1 counter on it, not just one from unleash.");
        }

        [Test]
        public void UnleashWorksWhereverItEntersFrom()
        {
            var game = new TestGame(2).Main();
            var cackler = game.Put(0, Real("Rakdos Cackler"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(cackler));
            game.Say("Enter with a");
            Assert.That((cackler.Zone, Counters(cackler)), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void ExavaGivesHasteToWhatIsUnleashed()
        {
            var game = new TestGame(2).Main();
            var exava = game.Resolve(0, Real("Exava, Rakdos Blood Witch"), "BRCC");
            game.Say("Enter with a");
            var cackler = game.Resolve(0, Real("Rakdos Cackler"), "B");
            game.Say("Enter with a");
            var other = game.Resolve(0, Real("Rakdos Cackler"), "B");
            game.Say("Enter without");
            Assert.That((exava.Power, cackler.HasKeyword(Keyword.Haste), other.HasKeyword(Keyword.Haste)), Is.EqualTo((4, true, false)));
        }

        // ---------------------------------------------------------------- Tribute (702.104)

        [TestCase(true)]
        [TestCase(false)]
        public void AnOpponentDecidesAboutTribute(bool isPaid)
        {
            var game = new TestGame().Main();
            var watcher = game.Put(2, Enchantment("Whenever you put one or more +1/+1 counters on a creature, you gain 1 life."));
            var fanatic = game.Resolve(0, Real("Fanatic of Xenagos"), "RGC");
            Assert.That((game.State.DecisionPlayerId, game.Options.Count), Is.EqualTo((0, 3)), "Its controller chooses one opponent.");
            game.Say(game.Player(2).Name);
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.Say(isPaid ? "Pay tribute" : "Don't pay");
            // "The player chosen to pay tribute puts those counters on it, not the creature's controller."
            Assert.That(game.State.Stack.Any(i => i.SourceCardId == watcher.InstanceId), Is.EqualTo(isPaid));
            Assert.That(game.State.Stack.Any(i => i.SourceCardId == fanatic.InstanceId), Is.EqualTo(!isPaid));
            Assert.That(Counters(fanatic), Is.EqualTo(isPaid ? 1 : 0));
            game.ResolveStack();
            Assert.That((fanatic.Power, fanatic.HasKeyword(Keyword.Haste), game.Player(2).Life), Is.EqualTo((4, !isPaid, isPaid ? 41 : 40)));
            game.Main(1);
            Assert.That((fanatic.Power, fanatic.HasKeyword(Keyword.Haste)), Is.EqualTo((isPaid ? 4 : 3, false)));
        }

        [Test]
        public void TributeWasNotPaidAlsoWhenTheCreatureIsGone()
        {
            // "The triggered ability will resolve even if the creature with tribute isn't on the battlefield at that time."
            var game = new TestGame(2).Main();
            var spell = game.Put(0, Sorcery("You gain 7 life.", "{5}{G}"), ZoneType.Hand);
            var oracle = game.Resolve(0, Real("Oracle of Bones"), "RRCC");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "There is only one opponent.");
            game.Say("Don't pay");
            game.Resolve(0, LightningBolt, "R", On(oracle));
            Assert.That(oracle.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            game.Say("Sorcery");
            game.ResolveStack();
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 47)));
        }

        [Test]
        public void ACreatureThatFightsForUnpaidTribute()
        {
            var game = new TestGame(2).Main();
            var ogre = game.Put(1, Ogre);
            var hydra = game.Resolve(0, Real("Nessian Wilds Ravager"), "GGCCCC");
            game.Say("Don't pay");
            game.ResolveStack("Yes");
            Assert.That((ogre.Zone, hydra.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 3)));
        }

        // ---------------------------------------------------------------- Amplify (702.38)

        [Test]
        public void AmplifyCountsTheCardsThatAreRevealed()
        {
            var game = EmptyHands();
            game.Put(0, Creature("Red Dragon", "{4}{R}", 4, 4, "Dragon"), ZoneType.Hand);
            game.Put(0, Creature("Blue Dragon", "{4}{U}", 4, 4, "Dragon Wizard"), ZoneType.Hand);
            game.Put(0, Creature("Shifter", "{2}", 1, 1, "Shapeshifter", "Changeling"), ZoneType.Hand);
            game.Put(0, Bear, ZoneType.Hand);
            var dragon = game.Resolve(0, Real("Kilnmouth Dragon"), "RRCCCCC");
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
            Assert.That(game.Options.Count(o => o.Contains("Dragon") || o.Contains("Shifter")), Is.EqualTo(3), string.Join(" | ", game.Options));
            game.Say("Red Dragon", "Shifter");
            game.Choose(game.Options.Count - 1);
            Assert.That((Counters(dragon), dragon.Power), Is.EqualTo((6, 11)), "Three for each of two cards.");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(4), "The cards are only revealed.");
            dragon.SummoningSickness = false;
            game.Use(0, dragon, "deals damage", GameTarget.Player(3));
            game.ResolveStack();
            Assert.That(game.Player(3).Life, Is.EqualTo(34));
        }

        [Test]
        public void AmplifyDoesNotRevealWhatEntersWithIt()
        {
            // "You can't reveal this card or any other cards that are entering the battlefield at the same time as this card."
            var game = EmptyHands();
            var dragons = new[] { game.Put(0, Real("Kilnmouth Dragon"), ZoneType.Hand), game.Put(0, Real("Kilnmouth Dragon"), ZoneType.Hand) };
            game.Cast(0, Sorcery("Put all creature cards from your hand onto the battlefield."), "G");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(dragons.All(d => d.Zone == ZoneType.Battlefield && Counters(d) == 0), Is.True);
        }

        // ---------------------------------------------------------------- Landwalk (702.14)

        [TestCase("Zombie Musher", "Snow Land", true)]
        [TestCase("Zombie Musher", "Basic Land — Island", false)]
        [TestCase("Rime Dryad", "Snow Land — Forest", true)]
        [TestCase("Rime Dryad", "Snow Land — Island", false)]
        [TestCase("Rime Dryad", "Basic Land — Forest", false)]
        [TestCase("Livonya Silone", "Legendary Land", true)]
        [TestCase("Livonya Silone", "Land", false)]
        public void LandwalkLooksAtTheLandsOfTheDefendingPlayer(string name, string land, bool isUnblockable)
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Real(name));
            var bear = game.Put(1, Bear);
            game.Put(1, Land("Place", land));
            // One of the other lands never matters, and neither does what others control.
            game.Put(0, Land("Home", "Legendary Snow Land — Forest"));
            game.Put(2, Land("Elsewhere", "Legendary Snow Land — Forest"));
            game.Attack((walker, GameTarget.Player(1)));
            Assert.That(BlockError(game, bear, walker) != null, Is.EqualTo(isUnblockable));
        }

        [Test]
        public void SeveralLandwalksCountOneByOne()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Creature("Walker", "{G}", 2, 2, "Dryad", "Forestwalk, nonbasic landwalk, desertwalk"));
            var bears = Enumerable.Range(1, 3).Select(p => game.Put(p, Bear)).ToList();
            game.Put(1, Land("Oasis", "Land — Desert"));
            game.Put(2, Land("Woods", "Basic Land — Forest"));
            game.Put(3, Land("Sea", "Basic Land — Island"));
            foreach (var bear in bears)
            {
                game.Main(0);
                game.Attack((walker, GameTarget.Player(bear.ControllerId)));
                Assert.That(BlockError(game, bear, walker) == null, Is.EqualTo(bear.ControllerId == 3), "Player " + bear.ControllerId);
            }
        }

        [Test]
        public void SomeCardsLetLandwalkersBeBlocked()
        {
            var game = new TestGame().Main();
            var mountain = game.Put(0, Creature("Mountaineer", "{R}", 2, 2, "Goblin", "Mountainwalk"));
            var plains = game.Put(0, Creature("Nomad", "{W}", 2, 2, "Nomad", "Plainswalk"));
            var musher = game.Put(0, Real("Zombie Musher"));
            var bear = game.Put(1, Bear);
            game.Put(1, Land("Peak", "Snow Land — Mountain Plains"));
            var attackers = new[] { mountain, plains, musher };
            game.Attack(attackers.Select(a => (a, GameTarget.Player(1))).ToArray());
            bool[] CanBlock() => attackers.Select(a => BlockError(game, bear, a) == null).ToArray();
            Assert.That(CanBlock(), Is.EqualTo(new[] { false, false, false }));
            game.Put(2, Real("Crevasse"));
            Assert.That(CanBlock(), Is.EqualTo(new[] { true, false, false }));
            game.Put(0, Real("Great Wall"));
            Assert.That(CanBlock(), Is.EqualTo(new[] { true, true, false }));
            game.Put(3, Real("Staff of the Ages"));
            Assert.That(CanBlock(), Is.EqualTo(new[] { true, true, true }));
        }

        // ---------------------------------------------------------------- Rampage (702.23)

        [Test]
        public void RampageIsCountedOnceAsItResolves()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Real("Craw Giant"));
            var walls = Enumerable.Range(0, 4).Select(_ => game.Put(1, Creature("Wall", "{W}", 0, 4, "Wall"))).ToArray();
            game.Fight(giant, GameTarget.Player(1), walls);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            // One of the four is gone before it resolves.
            game.Engine.MoveCard(walls[3], ZoneType.Exile);
            game.PassAround();
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((10, 8)));
            // "Adding or removing blockers later in combat won't change the bonus."
            game.Engine.MoveCard(walls[2], ZoneType.Exile);
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((10, 8)));
        }

        [Test]
        public void RampageDoesNothingForOneBlocker()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, Real("Craw Giant"));
            game.Fight(giant, GameTarget.Player(1), game.Put(1, Bear));
            game.ResolveStack();
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((6, 4)));
        }

        // ---------------------------------------------------------------- Provoke (702.39)

        [TestCase(true)]
        [TestCase(false)]
        public void ProvokeUntapsACreatureThatThenHasToBlock(bool isUsed)
        {
            var game = new TestGame().Main();
            var elite = game.Put(0, Real("Deftblade Elite"));
            var (ogre, bear) = (game.Put(1, Ogre), game.Put(1, Bear));
            game.Put(2, Ogre);
            ((IGameEffects)game.Engine).SetTapped(ogre.InstanceId, true);
            game.Attack((elite, GameTarget.Player(1)));
            Assert.That(game.Options.Count(o => o.Contains("Ogre")), Is.EqualTo(1), "Only creatures of the defending player.");
            game.Say("Ogre");
            game.ResolveStack(isUsed ? "Yes" : "No");
            Assert.That(ogre.IsTapped, Is.EqualTo(!isUsed));
            if (game.State.Step == TurnStep.DeclareAttackers) game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            if (isUsed)
            {
                game.AssertRejected(new DeclareBlockers(1), "");
                game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, elite.InstanceId)), "");
                game.Submit(new DeclareBlockers(1, new BlockDeclaration(ogre.InstanceId, elite.InstanceId)));
            }
            else game.Submit(new DeclareBlockers(1));
        }

        [Test]
        public void HunterSliverGivesProvokeToAllSlivers()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Hunter Sliver"));
            var other = game.Put(1, Creature("Other Sliver", "{1}", 2, 2, "Sliver"));
            var ogre = game.Put(2, Ogre);
            game.Attack((other, GameTarget.Player(2)));
            // Its controller decides, not the one of Hunter Sliver.
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.Type, game.State.DecisionPlayerId), Is.EqualTo((ChoiceType.YesOrNo, 1)));
            game.Say("Yes");
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(2)), Is.Not.Null);
            Assert.That(ogre.IsTapped, Is.False);
        }

        // ---------------------------------------------------------------- Soulshift (702.46)

        [Test]
        public void SoulshiftReturnsACheapSpirit()
        {
            var game = new TestGame().Main();
            var thief = game.Put(0, Real("Thief of Hope"));
            var (cheap, dear, bear) = (game.Put(0, Creature("Cheap Spirit", "{1}{W}", 1, 1, "Spirit"), ZoneType.Graveyard), game.Put(0, Creature("Dear Spirit", "{2}{W}", 1, 1, "Spirit"), ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            game.Put(1, Creature("Other Spirit", "{W}", 1, 1, "Spirit"), ZoneType.Graveyard);
            game.Resolve(0, LightningBolt, "R", On(thief));
            // Only one card fits. Thief of Hope itself costs 3.
            game.ResolveStack("Yes");
            Assert.That((cheap.Zone, dear.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void EachSoulshiftReturnsOneCard()
        {
            // "Forked-Branch Garami is special in that it has two soulshift abilities. When it is put into a graveyard from the battlefield, both soulshift abilities trigger."
            var game = new TestGame().Main();
            var garami = game.Put(0, Real("Forked-Branch Garami"));
            var spirits = new[] { "A", "B", "C" }.Select(n => game.Put(0, Creature("Spirit " + n, "{3}{W}", 1, 1, "Spirit"), ZoneType.Graveyard)).ToList();
            game.Resolve(0, Instant("Destroy target creature."), "G", On(garami));
            while (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            game.Say("Spirit A", "Spirit C");
            game.ResolveStack("Yes", "Yes");
            Assert.That(spirits.Select(s => s.Zone == ZoneType.Hand), Is.EqualTo(new[] { true, false, true }));
        }

        [Test]
        public void SoulshiftWorksOnCardsThatAreNoSpirits()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Real("Promised Kannushi"));
            var spirit = game.Put(0, Creature("Great Spirit", "{6}{W}", 6, 6, "Spirit"), ZoneType.Graveyard);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(druid));
            game.ResolveStack("No");
            Assert.That(spirit.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Ingest (702.115)

        [Test]
        public void IngestExilesTheTopCardFaceUp()
        {
            var game = new TestGame(2).Main();
            var drone = game.Put(0, Real("Mist Intruder"));
            var top = game.PutOnTop(1, Ogre);
            game.Fight(drone, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((top.Zone, top.IsFaceDown, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, false, 39)));
        }

        [Test]
        public void IngestDoesNothingWithAnEmptyLibrary()
        {
            var game = new TestGame(2).Main();
            var drone = game.Put(0, Real("Mist Intruder"));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Fight(drone, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.State.IsGameOver, game.Player(1).HasLost), Is.EqualTo((false, false)), "Nobody has drawn a card.");
        }

        [Test]
        public void FathomFeederCanExileCardsByItself()
        {
            var game = new TestGame().Main();
            var feeder = game.Put(0, Real("Fathom Feeder"));
            Assert.That(feeder.Effective.Colors, Is.Empty);
            var tops = Enumerable.Range(1, 3).Select(p => game.PutOnTop(p, Ogre)).ToList();
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "UBCCC");
            game.Use(0, feeder, "Draw a card");
            game.ResolveStack();
            Assert.That((tops.All(t => t.Zone == ZoneType.Exile), game.Player(0).Hand.Count - hand), Is.EqualTo((true, 1)));
        }

        // ---------------------------------------------------------------- Surge (702.117)

        [Test]
        public void SurgeNeedsAnotherSpell()
        {
            var game = new TestGame().Main();
            var ogre = game.Put(0, Ogre);
            var goblin = game.Put(0, Real("Reckless Bushwhacker"), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.AssertRejected(new CastSpell(0, goblin.InstanceId), "");
            // "The other spell that you or a teammate cast can be one that's resolved, one that was countered, or (for instants with surge) one that's still on the stack."
            var spell = game.Cast(0, Sorcery("You gain 1 life."), "G");
            game.Pass();
            game.Resolve(1, Counterspell, "UU", On(spell));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Submit(new CastSpell(0, goblin.InstanceId));
            game.ResolveStack();
            Assert.That((goblin.Power, ogre.Power, ogre.HasKeyword(Keyword.Haste)), Is.EqualTo((2, 4, true)));
            game.Main(1);
            Assert.That((ogre.Power, ogre.HasKeyword(Keyword.Haste)), Is.EqualTo((3, false)));
        }

        [Test]
        public void WithoutSurgeNothingElseHappens()
        {
            var game = new TestGame().Main();
            var ogre = game.Put(0, Ogre);
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            var goblin = game.Put(0, Real("Reckless Bushwhacker"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, goblin.InstanceId));
            game.Choose(ChoiceType.CastingOption, "Normally");
            game.ResolveStack();
            Assert.That((goblin.Zone, ogre.Power), Is.EqualTo((ZoneType.Battlefield, 3)));
        }

        [Test]
        public void SurgeCanHaveAnXOfItsOwn()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            var titans = game.Put(0, Real("Fall of the Titans"), ZoneType.Hand);
            game.GiveMana(0, "RCCCC");
            game.Submit(new CastSpell(0, titans.InstanceId, option: "Surge", x: 4));
            game.Say(game.Player(1).Name, game.Player(2).Name);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life, game.Player(0).ManaPool.Total), Is.EqualTo((36, 36, 0)));
        }

        [Test]
        public void ACopyHadItsSurgeCostPaid()
        {
            // "If an instant or sorcery spell cast for its surge cost is copied, the copy is also considered to have had its surge cost paid."
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            var crush = game.Put(0, Real("Crush of Tentacles"), ZoneType.Hand);
            game.GiveMana(0, "UUCCC");
            game.Submit(new CastSpell(0, crush.InstanceId));
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", On(crush));
            game.PassAround();
            Assert.That((bear.Zone, game.Named(0, "Octopus").Count), Is.EqualTo((ZoneType.Hand, 1)));
            game.PassAround();
            Assert.That(game.Named(0, "Octopus").Count, Is.EqualTo(1), "The first one is gone again.");
        }

        // ---------------------------------------------------------------- Conspire (702.78)

        [Test]
        public void ConspireTapsTwoCreaturesThatShareAColor()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Ogre), game.Put(0, Ogre));
            game.Put(0, Bear);
            first.SummoningSickness = true;
            var trail = game.Put(0, Real("Burn Trail"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, trail.InstanceId));
            game.Say("Conspire", game.Player(1).Name);
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False, "It is green.");
                game.Say("Ogre");
            }
            Assert.That((first.IsTapped, second.IsTapped), Is.EqualTo((true, true)), "Summoning sickness does not matter, because this is no {T}.");
            game.ResolveStack(game.Player(2).Name);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
        }

        [Test]
        public void ConspireNeedsTwoUntappedCreatures()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Ogre);
            var second = game.Put(0, Ogre);
            ((IGameEffects)game.Engine).SetTapped(second.InstanceId, true);
            var trail = game.Put(0, Real("Burn Trail"), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.AssertRejected(new CastSpell(0, trail.InstanceId, option: "Conspire"), "");
            game.Submit(new CastSpell(0, trail.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That((first.IsTapped, game.Player(1).Life), Is.EqualTo((false, 37)));
        }

        [Test]
        public void EachCreatureSharesAColorWithAMulticoloredSpell()
        {
            var game = new TestGame().Main();
            var (bear, drake, ogre) = (game.Put(0, Bear), game.Put(0, Creature("Drake", "{2}{U}", 2, 2, "Drake")), game.Put(0, Ogre));
            var rally = game.Put(0, Real("Rally the Galadhrim"), ZoneType.Hand);
            game.GiveMana(0, "GUCC");
            game.Submit(new CastSpell(0, rally.InstanceId));
            game.Say("Conspire", "Ogre");
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Ogre")), Is.False);
                game.Choose(0);
            }
            Assert.That((bear.IsTapped, drake.IsTapped, ogre.IsTapped), Is.EqualTo((true, true, false)));
            game.ResolveStack("Drake");
            Assert.That((game.Named(0, "Ogre").Count, game.Named(0, "Drake").Count), Is.EqualTo((2, 2)));
        }

        // ---------------------------------------------------------------- Transfigure (702.71)

        [Test]
        public void TransfigureFindsACreatureWithTheSameManaValue()
        {
            var game = new TestGame().Main();
            var horror = game.Put(0, Real("Fleshwrither"));
            var (four, three) = (game.PutOnTop(0, Creature("Four", "{3}{W}", 4, 4)), game.PutOnTop(0, Creature("Three", "{2}{W}", 3, 3)));
            game.GiveMana(0, "BBC");
            game.Use(0, horror, "Transfigure");
            Assert.That(horror.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Three")), Is.False);
            game.Say("Four");
            Assert.That((four.Zone, three.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Library)));
        }

        [Test]
        public void TransfigureIsOnlyForTheMainPhase()
        {
            var game = new TestGame().Main(1);
            var horror = game.Put(0, Real("Fleshwrither"));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "BBC");
            game.AssertRejected(new ActivateAbility(0, horror.InstanceId, 0), "main phase");
        }

        // ---------------------------------------------------------------- Absorb (702.64)

        [Test]
        public void AbsorbTakesOneFromEverySource()
        {
            var game = new TestGame(2).Main();
            var sliver = game.Put(0, Real("Lymph Sliver"));
            var other = game.Put(0, Creature("Other Sliver", "{1}", 0, 9, "Sliver"));
            var (first, second) = (game.Put(1, Ogre), game.Put(1, Bear));
            game.Main(1);
            game.Attack((first, GameTarget.Player(0)), (second, GameTarget.Player(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(other.InstanceId, first.InstanceId), new BlockDeclaration(sliver.InstanceId, second.InstanceId)));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That((other.DamageMarked, sliver.DamageMarked), Is.EqualTo((2, 1)));

            // Two of these abilities take one each.
            game.Put(0, Real("Lymph Sliver"));
            game.Resolve(1, LightningBolt, "R", On(other));
            Assert.That(other.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void AbsorbTakesOneFromEachOfTwoBlockers()
        {
            // "If multiple sources would deal damage to a Sliver at once, prevent 1 damage from each of those sources."
            var game = new TestGame(2).Main();
            game.Put(0, Real("Lymph Sliver"));
            var other = game.Put(0, Creature("Other Sliver", "{1}", 1, 9, "Sliver"));
            game.Fight(other, GameTarget.Player(1), game.Put(1, Ogre), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(other.DamageMarked, Is.EqualTo(3), "2 from the Ogre and 1 from the Bear.");
        }

        // ---------------------------------------------------------------- Frenzy (702.68)

        [Test]
        public void FrenzyIsForAttackersThatAreNotBlocked()
        {
            var game = new TestGame().Main();
            var (first, second) = (game.Put(0, Real("Frenzy Sliver")), game.Put(0, Real("Frenzy Sliver")));
            var bear = game.Put(1, Bear);
            game.Attack((first, GameTarget.Player(1)), (second, GameTarget.Player(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, second.InstanceId)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((first.Power, second.Power), Is.EqualTo((3, 1)), "Each of the two abilities gives +1/+0.");
        }

        // ---------------------------------------------------------------- Recruit (701.70)

        [TestCase(true)]
        [TestCase(false)]
        public void RecruitMakesASoldierForANonlandCard(bool isLand)
        {
            var game = EmptyHands();
            game.PutOnTop(0, isLand ? Forest : Bear);
            var scout = game.Put(0, Real("Lake-town Lookout"));
            game.Resolve(0, LightningBolt, "R", On(scout));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.Choose(0);
            var soldiers = game.Named(0, "Human Soldier");
            Assert.That((game.Player(0).Hand.Count, soldiers.Count), Is.EqualTo((0, isLand ? 0 : 1)));
            if (!isLand) Assert.That((soldiers[0].Power, soldiers[0].Effective.Colors.Single(), soldiers[0].Effective.HasType("Human")), Is.EqualTo((1, ManaType.W, true)));
        }

        [Test]
        public void EsgarothGarrisonCountsItsSoldier()
        {
            var game = EmptyHands();
            game.PutOnTop(0, Bear);
            var garrison = game.Resolve(0, Real("Esgaroth Garrison"), "WCCCC");
            Assert.That(garrison.Power, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That((garrison.Power, garrison.Toughness), Is.EqualTo((2, 5)));
        }
    }
}

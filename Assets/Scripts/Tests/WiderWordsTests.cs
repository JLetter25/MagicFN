using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Families of sentences about several players or things at once, with the official text of real cards.
    /// </summary>
    public sealed class WiderWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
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

        /// <summary>Puts cards on top of a library, the first one on top.</summary>
        private static CardInstance[] Stack(TestGame game, int player, params CardDefinition[] cards) => cards.Reverse().Select(c => game.PutOnTop(player, c)).Reverse().ToArray();
        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();

        private static CastSpell FindCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId);
        private static bool CanCast(TestGame game, int player, CardInstance card) => FindCast(game, player, card) != null;
        private static bool CanPlayLand(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);

        private static void SetLoyalty(TestGame game, CardInstance card, int loyalty) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "loyalty", loyalty);

        [Test]
        public void EachOpponentLosesOnePermanentAndNobodyTwo()
        {
            var game = new TestGame(2).Main();
            game.Put(1, Rock);
            game.Put(1, Glow);
            var card = game.Put(0, Real("Blatant Thievery"), ZoneType.Hand);
            game.GiveMana(0, "CCCCUUU");
            var two = game.Player(1).Battlefield.Select(TestGame.On).ToArray();
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: new[] { two[0], two[1], GameTarget.None })), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: new[] { GameTarget.None, GameTarget.None, GameTarget.None })), Is.Not.Null, "It is not \"up to\" one.");
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { two[0], GameTarget.None, GameTarget.None }));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.OwnerId == 1), Is.EqualTo(1));
        }

        [Test]
        public void DemonicJunkerGrowsWhenItDestroysYourOwnCreature()
        {
            var game = Start();
            var own = game.Put(0, TestGame.Bear);
            var other = game.Put(2, TestGame.Bear);
            game.Cast(0, Real("Demonic Junker"), "CCCCCCB");
            game.ResolveStack("Bear", "Bear");
            Assert.That(Zones(own, other), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
            Assert.That(game.Named(0, "Demonic Junker").Single().GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(2));
        }

        [Test]
        public void MaelstromPulseDestroysEverythingWithTheSameName()
        {
            var game = Start();
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            var rock = game.Put(1, Rock);
            game.Cast(0, Real("Maelstrom Pulse"), "CBG", TestGame.On(bears[1]));
            game.ResolveStack();
            Assert.That(Zones(bears), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard }));
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LegionsToAshesTakesOnlyTokensOfThatPlayer()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var second = game.Put(1, TestGame.Bear);
            var twin = MockDecks.Card("Twin", "{U}", "Sorcery", "Create a token that's a copy of target creature.");
            game.Resolve(0, twin, "U", TestGame.On(bear));
            game.Resolve(0, MockDecks.Card("Gift", "{U}", "Sorcery", "Target opponent creates a token that's a copy of target creature."), "U", At(1), TestGame.On(bear));
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(3), "The test needs a token of player 1.");
            game.Cast(0, Real("Legions to Ashes"), "CWB", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Single()), Is.EqualTo((1, second)));
        }

        [Test]
        public void WhoFacesAVillainousChoiceDecides()
        {
            var game = Start();
            for (var i = 0; i < 4; i++) game.Put(1, Rock, ZoneType.Hand);
            game.Cast(0, Real("Great Intelligence's Plan"), "CCCCUB", At(1));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.ResolveStack("discard three");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void ASuspectedCreatureHasMenaceAndCannotBlock()
        {
            var game = Start();
            var servitor = game.Resolve(0, Real("Barbed Servitor"), "CCCB");
            game.ResolveStack();
            Assert.That((servitor.IsSuspected, servitor.HasKeyword(Keyword.Menace), servitor.HasKeyword(Keyword.CannotBlock)), Is.EqualTo((true, true, true)));
            game.Engine.MoveCard(servitor, ZoneType.Hand);
            Assert.That((servitor.IsSuspected, servitor.HasKeyword(Keyword.Menace)), Is.EqualTo((false, false)));
        }

        [Test]
        public void TheCaseIsSolvedWithoutASuspectedSkeleton()
        {
            var game = Start();
            var card = game.Resolve(0, Real("Case of the Stashed Skeleton"), "CB");
            game.ResolveStack();
            var skeleton = game.Named(0, "Skeleton").Single();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(card.IsSolved, Is.False);
            game.Main();
            game.Cast(0, Kill, "B", TestGame.On(skeleton));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(card.IsSolved, Is.True);
        }

        [Test]
        public void ExhumeLetsEveryPlayerChooseBeforeAnythingEnters()
        {
            var game = Start();
            var mine = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var theirs = new[] { game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, Creature("Ox", "{4}", 4, 4), ZoneType.Graveyard) };
            game.Cast(0, Real("Exhume"), "CB");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, mine.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
            game.ResolveStack("Ox");
            Assert.That((mine.Zone, mine.ControllerId, theirs[1].Zone, theirs[1].ControllerId, theirs[0].Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void ShowAndTellIsOptionalForEachPlayer()
        {
            var game = Start();
            var rock = game.Put(1, Rock, ZoneType.Hand);
            var bolt = game.Put(2, Bolt, ZoneType.Hand);
            game.Cast(0, Real("Show and Tell"), "CCU");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Options.Any(o => o.Contains("Nothing")), Is.True);
            game.ResolveStack("Rock");
            Assert.That(Zones(rock, bolt), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand }));
        }

        [Test]
        public void TheDoomsdayExcruciatorLeavesTheBottomSixCards()
        {
            var game = Start();
            var last = game.Player(1).Library.Skip(game.Player(1).Library.Count - 6).ToList();
            game.Cast(0, Real("Doomsday Excruciator"), "BBBBBB");
            game.ResolveStack();
            Assert.That(game.Player(1).Library.ToList(), Is.EqualTo(last));
            Assert.That(game.Player(1).Exile.Skip(game.Player(1).Exile.Count - 5).All(c => c.IsHidden), Is.True);
        }

        [Test]
        public void ACopyKeepsItsNameAndItsAbility()
        {
            var game = Start();
            var ox = game.Put(0, Creature("Ox", "{4}", 4, 4));
            var irma = game.Put(0, Real("Irma, Part-Time Mutant"));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack("Ox");
            Assert.That((irma.Name, irma.Power, irma.Effective.Triggers.Count()), Is.EqualTo(("Irma, Part-Time Mutant", 5, 1)));
            Assert.That(ox.Name, Is.EqualTo("Ox"));
        }

        [Test]
        public void TheEffigyIsNoCreature()
        {
            var game = Start();
            game.Put(1, Creature("Ox", "{4}", 4, 4));
            var effigy = game.Resolve(0, Real("Machine God's Effigy"), "CCCC");
            game.ResolveStack("Ox");
            Assert.That((effigy.Name, effigy.IsCreature, effigy.Effective.HasType("Artifact"), effigy.Effective.HasType("Bear")), Is.EqualTo(("Ox", false, true, false)), "Without the card type it loses the creature types too (205.1a).");
            game.Submit(new TapForMana(0, effigy.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.U], Is.EqualTo(1));
        }

        [Test]
        public void MirrorformChangesYourPermanentsForGood()
        {
            var game = Start();
            var ox = game.Put(1, Creature("Ox", "{4}", 4, 4));
            var (rock, bear) = (game.Put(0, Rock), game.Put(0, TestGame.Bear));
            game.Cast(0, Real("Mirrorform"), "CCCCUU", TestGame.On(ox));
            game.ResolveStack();
            game.Main(1);
            Assert.That((rock.Name, bear.Name, rock.Power), Is.EqualTo(("Ox", "Ox", 4)));
        }

        [Test]
        public void ThePoolsMakeACopyOfThatSpell()
        {
            var game = Start();
            var well = game.Put(0, Two("The Everflowing Well"));
            ((IGameEffects)game.Engine).Transform(well.InstanceId);
            var rock = game.Put(0, Rock);
            var ox = game.Put(0, Creature("Ox", "{U}", 4, 4), ZoneType.Hand);
            game.Submit(new TapForMana(0, well.InstanceId));
            game.Submit(new CastSpell(0, ox.InstanceId));
            game.ResolveStack("Rock");
            Assert.That((rock.Name, rock.Power, ox.Zone), Is.EqualTo(("Ox", 4, ZoneType.Battlefield)));
            game.Main(1);
            Assert.That(rock.Name, Is.EqualTo("Rock"));
        }

        [Test]
        public void NotOutlawsAndNotCommanders()
        {
            var game = Start();
            var pirate = game.Put(1, Creature("Hook", "{2}", 2, 2, "Human Pirate"));
            var ox = game.Put(1, Creature("Ox", "{4}", 4, 4));
            var boss = game.Put(1, Creature("Boss", "{4}", 4, 4), isCommander: true);
            var card = game.Put(0, Real("Shoot the Sheriff"), ZoneType.Hand);
            game.GiveMana(0, "CB");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: new[] { TestGame.On(pirate) })), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: new[] { TestGame.On(ox) })), Is.Null);
            game.Cast(0, Real("Slash the Ranks"), "CCCWW");
            game.ResolveStack();
            Assert.That(Zones(pirate, ox, boss), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void ItsCountersGoToAnotherCreature()
        {
            var game = Start();
            var bat = game.Put(0, Real("Essence Channeler"));
            var bear = game.Put(0, TestGame.Bear);
            ((IGameEffects)game.Engine).AddCounters(bat.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Cast(0, Kill, "B", TestGame.On(bat));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("Bear");
            Assert.That(bear.Power, Is.EqualTo(5));
        }

        [Test]
        public void OnlyTheExcessDamageMakesOrcs()
        {
            var game = Start();
            game.Put(0, Real("Fall of Cair Andros"));
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Bolt, "R", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsCreature).Power, Is.EqualTo(1));
        }

        [Test]
        public void TheBeastNeedsCompany()
        {
            var game = Start();
            game.Resolve(0, Real("Toby, Beastie Befriender"), "CCW");
            game.ResolveStack();
            var beast = game.Named(0, "Beast").Single();
            var bear = game.Put(0, TestGame.Bear);
            var attacker = game.Put(1, Creature("Ox", "{4}", 4, 4));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1, new[] { new AttackDeclaration(attacker.InstanceId, At(0)) }));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            BlockDeclaration On(CardInstance card) => new BlockDeclaration(card.InstanceId, attacker.InstanceId);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(0, new[] { On(beast) })), Does.Contain("alone"));
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(0, new[] { On(beast), On(bear) })), Is.Null);
            game.Submit(new DeclareBlockers(0, new BlockDeclaration[0]));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            var (one, two) = (new AttackDeclaration(beast.InstanceId, At(1)), new AttackDeclaration(bear.InstanceId, At(2)));
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { one })), Does.Contain("alone"));
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, new[] { one, two })), Is.Null);
        }

        [Test]
        public void WindsOfAbandonGivesLandsForWhatItTakes()
        {
            var game = Start();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            game.PutOnTop(1, TestGame.Forest);
            game.PutOnTop(1, TestGame.Forest);
            game.PutOnTop(2, TestGame.Forest);
            var card = game.Put(0, Real("Winds of Abandon"), ZoneType.Hand);
            game.GiveMana(0, "CCCCWW");
            game.Submit(new CastSpell(0, card.InstanceId, option: "Overload"));
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Say("Forest"); game.ResolveStack(); }
            Assert.That(Zones(bears), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, ZoneType.Exile }));
            Assert.That((game.Named(1, "Forest").Count(c => c.IsTapped), game.Named(2, "Forest").Count(c => c.IsTapped), game.Named(3, "Forest").Count), Is.EqualTo((2, 1, 0)));
        }

        [Test]
        public void CounterfluxCountersOnlyTheSpellsOfOthers()
        {
            var game = Start();
            var own = game.Cast(0, Bolt, "R", At(1));
            game.Pass();
            var theirs = game.Cast(1, Bolt, "R", At(0));
            game.Pass();
            game.Pass();
            game.Pass();
            var card = game.Put(0, Real("Counterflux"), ZoneType.Hand);
            game.GiveMana(0, "CUUR");
            game.Submit(new CastSpell(0, card.InstanceId, option: "Overload"));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40, 37)));
            Assert.That(Zones(own, theirs), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard }));
        }

        [Test]
        public void TheTotalManaValueLimitsTheTargets()
        {
            var game = Start();
            var rocks = new[] { game.Put(1, Rock), game.Put(1, Rock) };
            game.GiveMana(0, "CCCGGG");
            var card = game.Put(0, Real("Rampaging Yao Guai"), ZoneType.Hand);
            game.Submit(new CastSpell(0, card.InstanceId, x: 3));
            game.ResolveStack("Rock");
            Assert.That(rocks.Count(r => r.Zone == ZoneType.Graveyard), Is.EqualTo(1));
            Assert.That(game.State.PendingChoice, Is.Null, "The second one would make it 4.");
        }

        [Test]
        public void TheBrassDragonReturnsWhatTheDieAllows()
        {
            var game = Start();
            var dragon = game.Put(0, Real("Ancient Brass Dragon"));
            var cheap = game.Put(1, Creature("Mouse", "{G}", 1, 1), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((dragon, At(1)));
            while (game.State.PendingChoice == null) game.Pass();
            game.ResolveStack("Mouse");
            Assert.That((cheap.Zone, cheap.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void TheHothouseOpensTheLibraryWhenItIsSolved()
        {
            var game = Start();
            var card = game.Put(0, Real("Case of the Locked Hothouse"));
            var top = game.PutOnTop(0, TestGame.Forest);
            Assert.That(CanPlayLand(game, 0, top), Is.False);
            for (var i = 0; i < 7; i++) game.Put(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(card.IsSolved, Is.True);
            game.Main();
            top = game.PutOnTop(0, TestGame.Forest);
            Assert.That(CanPlayLand(game, 0, top), Is.True);
            game.GiveMana(0, "GG");
            Assert.That((CanCast(game, 0, game.PutOnTop(0, TestGame.Bear)), CanCast(game, 0, game.PutOnTop(0, Rock))), Is.EqualTo((true, false)));
        }

        [Test]
        public void TitaniaPlaysOnlyForestsFromTheGraveyard()
        {
            var game = Start();
            game.Put(0, Real("Titania, Nature's Force"));
            var forest = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var island = game.Put(0, MockDecks.BasicLand('U'), ZoneType.Graveyard);
            Assert.That((CanPlayLand(game, 0, forest), CanPlayLand(game, 0, island)), Is.EqualTo((true, false)));
        }

        [Test]
        public void HexMagicLetsYouPlayTheOldHand()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Resolve(0, Real("Hex Magic"), "CCR");
            Assert.That((bear.Zone, land.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 2)));
            game.GiveMana(0, "CG");
            Assert.That((CanCast(game, 0, bear), CanPlayLand(game, 0, land)), Is.EqualTo((true, true)));
        }

        [Test]
        public void GraftMovesACounterToANewCreature()
        {
            var game = Start();
            var frog = game.Resolve(0, Real("Plaxcaster Frogling"), "CGU");
            var bear = game.Resolve(0, TestGame.Bear, "CG");
            game.ResolveStack("Yes");
            Assert.That((frog.Power, bear.Power), Is.EqualTo((2, 3)));
        }

        [Test]
        public void LandsCanBeDevouredWhereItSaysSo()
        {
            var game = Start();
            var lands = new[] { game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest) };
            var bear = game.Put(0, TestGame.Bear);
            var eater = game.Cast(0, MockDecks.Card("Eater", "{G}", "Creature — Worm", "Devour land 3", 1, 1), "G");
            game.ResolveStack("Forest", "nothing more");
            Assert.That((eater.Power, bear.Zone, lands.Count(l => l.Zone == ZoneType.Graveyard)), Is.EqualTo((4, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void EachCreatureHurtsItself()
        {
            var game = Start();
            var (bear, wall) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Wall", "{3}", 1, 4)));
            game.Cast(0, Real("Wave of Reckoning"), "CCCCW");
            game.ResolveStack();
            Assert.That((bear.Zone, wall.Zone, wall.DamageMarked), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void TalesEndCountersAnAbilityOrALegendarySpell()
        {
            var game = Start();
            var bear = game.Cast(0, TestGame.Bear, "CG");
            var card = game.Put(0, Real("Tale's End"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            Assert.That(CanCast(game, 0, card), Is.False);
            game.ResolveStack();
            var irma = game.Cast(0, Real("Irma, Part-Time Mutant"), "CCU");
            Assert.That(CanCast(game, 0, card), Is.True);
            game.Submit(new CastSpell(0, card.InstanceId, targets: new[] { TestGame.On(irma) }));
            game.ResolveStack();
            Assert.That(Zones(bear, irma), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>"Assimilate" (701.72), with the official texts and rulings of October 7, 2026.</summary>
    public sealed class AssimilationTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Elf => MockDecks.Creature("Old Elf", "{2}{G}", "Elf Warrior", 3, 3, "Vigilance");

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static string Asked(TestGame game) => string.Join(" | ", game.State.PendingChoice.Options.Select(o => o.Label));

        /// <summary>Whose it is, its size, and its types in the order of the alphabet.</summary>
        private static string Describe(CardInstance card) => $"P{card.ControllerId} {card.Power}/{card.Toughness} {string.Join(" ", card.Effective.Types.OrderBy(t => t))}";

        // ---------------------------------------------------------------- Cards from elsewhere

        [Test]
        public void ACardFromAGraveyardEntersAsABorg()
        {
            var game = EmptyHands();
            game.Put(0, Real("Death Is Irrelevant"));
            var elf = game.Put(1, Elf, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((elf.Zone, elf.OwnerId, Describe(elf)), Is.EqualTo((ZoneType.Battlefield, 1, "P0 4/4 Artifact Borg Creature")));
            // It keeps its abilities, and is an artifact creature for the other ability of the enchantment.
            Assert.That((elf.HasKeyword(Keyword.Vigilance), elf.HasKeyword(Keyword.Indestructible), elf.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((true, true, 1)));
        }

        [Test]
        public void ItIsAnArtifactAsItEnters()
        {
            var game = EmptyHands();
            game.Put(0, Real("Death Is Irrelevant"));
            game.Put(0, Enchantment("Whenever an artifact you control enters, you gain 1 life.\nWhenever an Elf you control enters, you gain 10 life."));
            game.Put(1, Elf, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void ItKeepsWhateverIsNoCreatureType()
        {
            // "If a Dryad Arbor (a Land Creature – Forest Dryad) is assimilated, it will be an Artifact Land Creature – Forest Borg."
            var game = EmptyHands();
            game.Put(0, Real("Death Is Irrelevant"));
            var arbor = game.Put(1, Real("Dryad Arbor"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(Describe(arbor), Is.EqualTo("P0 2/2 Artifact Borg Creature Forest Land"));
            arbor.SummoningSickness = false;
            game.Submit(new TapForMana(0, arbor.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void TheBorgQueenTakesTheFirstCreatureCard()
        {
            var game = EmptyHands(3);
            game.PutOnTop(1, Bear);
            var elf = game.PutOnTop(1, Elf);
            var land = game.PutOnTop(1, Forest);
            var (before, exiled) = (game.Player(1).Library.Count, game.Player(1).Exile.Count);
            game.Resolve(0, Real("The Borg Queen"), "CCCCWUB");
            game.Choose(ChoiceType.Target, "P1", 0);
            game.ResolveStack();
            // "Artifact creatures you control get +2/+2."
            Assert.That(Describe(elf), Is.EqualTo("P0 6/6 Artifact Borg Creature"));
            Assert.That((game.Player(1).Library.Count, game.Player(1).Library.Last(), game.Player(1).Exile.Count), Is.EqualTo((before - 1, land, exiled)));
        }

        [Test]
        public void TheBorgQueenOfPerfectionTakesFromAnOpponentsGraveyard()
        {
            var game = EmptyHands();
            var elf = game.Put(1, Elf, ZoneType.Graveyard);
            game.Put(1, Real("Dryad Arbor"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Borg Queen, Perfection Manifest"), "CCCCBB");
            Assert.That(Asked(game), Does.Contain("Old Elf").And.Not.Contain("Bear"));
            game.Say("Old Elf");
            game.ResolveStack();
            Assert.That(Describe(elf), Is.EqualTo("P0 6/4 Artifact Borg Creature"));
        }

        [Test]
        public void TheAssessorTakesACreatureOfThePlayerItHasRobbed()
        {
            var game = EmptyHands();
            var (elf, bear, land) = (game.Put(1, Elf, ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard), game.Put(1, Forest, ZoneType.Graveyard));
            var assessor = game.Resolve(0, Real("Assimilation Assessor"), "CCCCB");
            game.ResolveStack();
            Assert.That(new[] { elf, bear, land }.All(c => c.Zone == ZoneType.Exile), Is.True);
            assessor.SummoningSickness = false;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((assessor, GameTarget.Player(1)));
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, Asked(game).Contains("Forest")), Is.EqualTo((0, false)));
            game.Say("Old Elf");
            Assert.That((Describe(elf), bear.Zone), Is.EqualTo(("P0 4/4 Artifact Borg Creature", ZoneType.Exile)));
        }

        [Test]
        public void AssimilateTheWoundedTakesOnlyWhatDiedThisTurn()
        {
            var game = EmptyHands(4);
            var earlier = game.Put(1, Real("Dryad Arbor"), ZoneType.Graveyard);
            var (one, two, mine) = (game.Put(1, Bear), game.Put(2, Elf), game.Put(0, Bear));
            ((IGameEffects)game.Engine).Destroy(new[] { one.InstanceId, two.InstanceId, mine.InstanceId });
            game.Notice();
            game.Cast(0, Real("Assimilate the Wounded"), "CCB");
            Assert.That(Asked(game), Does.Contain("Bear").And.Not.Contain("Dryad Arbor").And.Not.Contain("(P0)"));
            game.Say("Bear", "Old Elf");
            game.ResolveStack();
            Assert.That((Describe(one), Describe(two), earlier.Zone, mine.Zone), Is.EqualTo(("P0 3/3 Artifact Borg Creature", "P0 4/4 Artifact Borg Creature", ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GiftOfPerfectionTakesOneOfTheRevealedCreatures()
        {
            var game = EmptyHands(3);
            var bear = game.PutOnTop(1, Bear);
            var elf = game.PutOnTop(2, Elf);
            var land = game.PutOnTop(2, Forest);
            var mine = game.PutOnTop(0, Bear);
            game.Cast(0, Real("Gift of Perfection"), "CCCCU");
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, game.State.PendingChoice.Options.Count), Is.EqualTo((0, 2)));
            game.Say("Old Elf");
            Assert.That((Describe(elf), bear.Zone, land.Zone, mine), Is.EqualTo(("P0 4/4 Artifact Borg Creature", ZoneType.Library, ZoneType.Library, game.Player(0).Library[0])));
            Assert.That((game.Player(1).Library.Last(), game.Player(2).Library.Last()), Is.EqualTo((bear, land)));
        }

        // ---------------------------------------------------------------- Borg Cube

        [Test]
        public void TheCubeExilesFirstAndAssimilatesLater()
        {
            var game = EmptyHands();
            var (elf, bear) = (game.Put(1, Elf), game.Put(1, Bear));
            var cube = game.Resolve(0, Real("Borg Cube"), "CCCCCWB");
            game.Choose(ChoiceType.Target, "Old Elf", 0);
            game.ResolveStack();
            // There is no card exiled with it yet, so it exiles one.
            Assert.That((elf.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));

            ((IGameEffects)game.Engine).AddCounters(cube.InstanceId, "charge", 12);
            cube.SummoningSickness = false;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((cube, GameTarget.Player(1)));
            game.Choose(ChoiceType.Target, "Bear", 0);
            game.PassAround();
            // Now it can assimilate one, so it doesn't exile the target.
            Assert.That((Describe(elf), bear.Zone), Is.EqualTo(("P0 4/4 Artifact Borg Creature", ZoneType.Battlefield)));
            // "Artifact creatures you control have flying."
            Assert.That((elf.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((true, false)));
        }

        [Test]
        public void TheCubeNeedNotExileAnything()
        {
            var game = EmptyHands();
            var elf = game.Put(1, Elf);
            game.Resolve(0, Real("Borg Cube"), "CCCCCWB");
            game.Choose(game.State.PendingChoice.Options.Count - 1);
            game.ResolveStack();
            Assert.That(elf.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Permanents

        /// <summary>The Saga in its first chapter, which has assimilated a creature of P1.</summary>
        private static (TestGame Game, CardInstance Saga, CardInstance Creature) WithSaga(int players = 2)
        {
            var game = EmptyHands(players);
            var elf = game.Put(1, Elf);
            var saga = game.Resolve(0, Real("The Best of Both Worlds"), "CCCCWU");
            game.ResolveStack();
            return (game, saga, elf);
        }

        private static void GoToChapter(TestGame game, int chapter, CardInstance saga)
        {
            while (saga.GetCounters("lore") < chapter)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }
        }

        [Test]
        public void APermanentBecomesABorgUnderYourControl()
        {
            var game = EmptyHands();
            var (elf, golem) = (game.Put(1, Elf), game.Put(1, MockDecks.Card("Old Golem", "{3}", "Artifact Creature — Golem", "", 3, 3)));
            game.Put(1, Bear);
            game.Resolve(0, Real("The Best of Both Worlds"), "CCCCWU");
            // "Target nonartifact creature an opponent controls."
            Assert.That(Asked(game), Does.Contain("Old Elf").And.Not.Contain("Old Golem"));
            game.Say("Old Elf");
            game.ResolveStack();
            Assert.That((Describe(elf), golem.ControllerId), Is.EqualTo(("P0 4/4 Artifact Borg Creature", 1)));
        }

        [Test]
        public void TheThirdChapterGivesItBack()
        {
            var (game, saga, elf) = WithSaga();
            GoToChapter(game, 2, saga);
            game.ResolveStack();
            Assert.That((elf.Power, elf.ControllerId), Is.EqualTo((6, 0)));
            GoToChapter(game, 3, saga);
            game.ResolveStack();
            Assert.That((Describe(elf), elf.GetCounters(CounterType.PlusOnePlusOne), saga.Zone), Is.EqualTo(("P1 3/3 Creature Elf Warrior", 0, ZoneType.Graveyard)));
        }

        [Test]
        public void TheThirdChapterFindsItWhateverItHasBecome()
        {
            // "The third chapter ability will exile the permanent assimilated by the first chapter ability, even if it's no longer a Borg, no longer a creature, or no longer under your control."
            var (game, saga, elf) = WithSaga(3);
            var other = game.Put(1, MockDecks.Creature("Lone Borg", "{3}", "Borg", 1, 1));
            GoToChapter(game, 2, saga);
            game.ResolveStack();
            game.Resolve(0, Sorcery("Target player gains control of target creature you control."), "G", GameTarget.Player(2), On(elf));
            Assert.That(elf.ControllerId, Is.EqualTo(2));
            GoToChapter(game, 3, saga);
            game.ResolveStack();
            Assert.That((Describe(elf), other.ZoneChangeCount), Is.EqualTo(("P1 3/3 Creature Elf Warrior", other.ZoneChangeCount)));
        }

        [Test]
        public void TheSagaForgetsWhatHasLeftInTheMeantime()
        {
            // It is another object after that (400.7).
            var (game, saga, elf) = WithSaga();
            game.Engine.MoveCard(elf, ZoneType.Exile);
            game.Notice();
            foreach (var request in ((IGameEffects)game.Engine).PutOntoBattlefield(elf.InstanceId, 0, false)) Assert.Fail(request.Prompt);
            GoToChapter(game, 3, saga);
            game.ResolveStack();
            Assert.That((elf.Zone, elf.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void AllThatWereAssimilatedComeBackTogether()
        {
            // "If The Best of Both Worlds's first chapter ability assimilated more than one creature (usually because the ability was copied), its third chapter ability will exile all of the assimilated Borg."
            var game = EmptyHands();
            var (elf, bear) = (game.Put(1, Elf), game.Put(1, Bear));
            var saga = game.Resolve(0, Real("The Best of Both Worlds"), "CCCCWU");
            game.Choose(ChoiceType.Target, "Old Elf", 0);
            game.Cast(0, Instant("Copy target activated or triggered ability you control. You may choose new targets for the copy."), "G", GameTarget.Ability(game.State.Stack.First().Id));
            game.PassAround();
            game.Say("Bear (P1)");
            game.ResolveStack();
            Assert.That((Describe(elf), Describe(bear)), Is.EqualTo(("P0 4/4 Artifact Borg Creature", "P0 3/3 Artifact Borg Creature")));
            GoToChapter(game, 3, saga);
            game.ResolveStack();
            Assert.That((elf.ControllerId, elf.Power, bear.ControllerId, bear.Power), Is.EqualTo((1, 3, 1, 2)));
        }
    }
}

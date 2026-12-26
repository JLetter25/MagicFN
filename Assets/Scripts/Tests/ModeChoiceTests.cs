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
    /// <summary>
    /// Who chooses the modes of a spell, and how often (700.2). "An opponent chooses one" gives the choice to somebody else (700.2e), and
    /// Riku of Many Paths counts the choices.
    /// </summary>
    public sealed class ModeChoiceTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static string Asked(TestGame game) => string.Join(" | ", game.State.PendingChoice.Options.Select(o => o.Label));
        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        // ---------------------------------------------------------------- An opponent chooses

        [Test]
        public void AnOpponentChoosesWhatTheSpellDoes()
        {
            // 700.2e: the other player chooses when the controller normally would do so, which is while it is cast.
            var game = EmptyHands();
            var bear = game.PutOnTop(0, Bear);
            var spell = game.Cast(0, Real("Library of Lat-Nam"), "CCCCU");
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Mode, 1)));
            // They cannot take back what somebody else is doing, and have to know who "you" is.
            Assert.That(Asked(game), Is.EqualTo("You draw three cards at the beginning of the next turn's upkeep. | You search your library for a card, put that card into your hand, then shuffle."));
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("P0"));
            game.Choose(1);
            Assert.That((spell.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Stack, 1)));
            game.PassAround();
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Card, 0)));
            game.Say("Find Bear");
            Assert.That((bear.Zone, game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Hand, 1, 0)));
        }

        [Test]
        public void TheCardsOfLibraryOfLatNamAreDrawnInTheNextTurn()
        {
            var game = EmptyHands();
            game.Cast(0, Real("Library of Lat-Nam"), "CCCCU");
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((3, 0)));
        }

        [Test]
        public void WhoeverCastsItDecidesWhichOpponentChooses()
        {
            // 700.2e: "If there is more than one other player who could make such a choice, the spell or ability's controller decides which of those players will make the choice."
            var game = EmptyHands(4);
            var (first, second) = (game.Put(1, Bear), game.Put(2, Bear));
            var mine = game.Put(0, Bear);
            game.Cast(0, Real("Misfortune"), "CBRG");
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Player, 0)));
            Assert.That(Asked(game), Is.EqualTo("P1 | P2 | P3 | Cancel"));
            game.Say("P2");
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Mode, 2)));
            game.Choose(1);
            game.ResolveStack();
            // "That player" is the one who has chosen.
            Assert.That(string.Join(" ", new[] { mine, first, second }.Select(c => $"{c.Power}/{c.Toughness}")), Is.EqualTo("2/2 2/2 1/1"));
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Life)), Is.EqualTo("40 40 36 40"));
        }

        [Test]
        public void TheOtherModeOfMisfortuneHelpsWhoeverCastIt()
        {
            var game = EmptyHands();
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Misfortune"), "CBRG");
            game.Choose(0);
            game.ResolveStack();
            Assert.That((mine.Power, theirs.Power, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((3, 2, 44, 40)));
        }

        [Test]
        public void CastingItCanBeTakenBackBeforeAnOpponentChooses()
        {
            var game = EmptyHands(4);
            var spell = game.Cast(0, Real("Misfortune"), "CBRG");
            game.Say("Cancel");
            Assert.That((spell.Zone, game.State.PendingChoice, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, (PendingChoice)null, 4)));
        }

        [Test]
        public void TheCasterChoosesTheTargetsAfterwards()
        {
            // "The opponent chooses which option they want (this is a mode choice). If they choose the "destroy" option, you choose the zero, one, or two targets after that."
            var game = EmptyHands(3);
            var (one, two, three, other) = (game.Put(1, Bear), game.Put(1, Bear), game.Put(1, Bear), game.Put(2, Bear));
            for (var i = 0; i < 5; i++) game.PutOnTop(1, Forest);
            var mine = game.Put(0, Bear);
            var spell = game.Cast(0, Real("Fatal Lore"), "CCBB");
            game.Say("P1");
            game.Choose(1);
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Target, 0)));
            var offered = game.State.PendingChoice.Options.Where(o => o.CardId != null).Select(o => o.CardId.Value).ToList();
            Assert.That(offered, Is.EquivalentTo(new[] { one.InstanceId, two.InstanceId, three.InstanceId }));
            game.Choose(offered.IndexOf(one.InstanceId));
            game.Choose(ChoiceType.Target, "", 0);
            game.PassAround();
            // "That player draws up to three cards."
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("2");
            Assert.That((one.Zone, other.Zone, mine.Zone, spell.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("0 2 0"));
        }

        [Test]
        public void FatalLoreMayHaveNoTargetsAndStillLetsThemDraw()
        {
            var game = EmptyHands();
            game.Cast(0, Real("Fatal Lore"), "CCBB");
            game.Choose(1);
            game.ResolveStack();
            game.Say("3");
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((0, 3)));
        }

        [Test]
        public void WhatFatalLoreDestroysCannotBeRegenerated()
        {
            var game = EmptyHands();
            var troll = game.Put(1, MockDecks.Creature("Mean Troll", "{1}{G}", "Troll", 2, 2, "{G}: Regenerate this creature."));
            PassTo(game, 1);
            game.GiveMana(1, "G");
            game.Submit(new ActivateAbility(1, troll.InstanceId, 0));
            game.ResolveStack();
            PassTo(game, 0);
            game.Cast(0, Real("Fatal Lore"), "CCBB");
            game.Choose(1);
            game.Say("Mean Troll");
            game.ResolveStack();
            game.Say("0");
            Assert.That(troll.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACopyKeepsWhatTheOpponentHasChosen()
        {
            // 700.2g: a copy has the modes that were chosen for the original, and its controller can't choose others.
            var game = EmptyHands(3);
            var spell = game.Cast(0, Real("Misfortune"), "CBRG");
            game.Say("P1");
            game.Choose(1);
            PassTo(game, 2);
            game.Cast(2, Real("Twincast"), "UU", On(spell));
            game.ResolveStack();
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Life)), Is.EqualTo("40 32 40"));
        }

        [Test]
        public void WhoeverChoosesTheModeFacesTheDilemma()
        {
            // 700.17: "A player faces a dilemma when they choose one or more modes for a spell or ability."
            var game = EmptyHands();
            var (mine, theirs) = (game.Put(0, Real("Melkotian Adjudicator")), game.Put(1, Real("Melkotian Adjudicator")));
            game.Cast(0, Real("Library of Lat-Nam"), "CCCCU");
            game.Choose(0);
            game.ResolveStack();
            Assert.That((mine.Power, theirs.Power), Is.EqualTo((2, 3)));
        }

        [Test]
        public void NobodyIsAskedForACardThatCannotBeCast()
        {
            // The offers of the game know that the choice is somebody else's.
            var game = EmptyHands();
            var spell = game.Put(0, Real("Library of Lat-Nam"), ZoneType.Hand);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId), Is.False);
            game.GiveMana(0, "CCCCU");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == spell.InstanceId).ToList();
            Assert.That(offers.Count, Is.EqualTo(1));
            // An action that names a mode does not take the choice away from the opponent.
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }));
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Mode, 1)));
        }

        // ---------------------------------------------------------------- Riku of Many Paths

        [Test]
        public void RikuMayDoAsManyThingsAsModesWereChosen()
        {
            var game = EmptyHands();
            var riku = game.Put(0, Real("Riku of Many Paths"));
            game.PutOnTop(0, Forest);
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Cryptic Command"), "CUUU");
            game.Say("Return target permanent to its owner's hand", "Tap all creatures your opponents control");
            game.Say("Bear (P1)");
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId), Is.EqualTo((ChoiceType.Mode, 0)));
            game.Say("Put a +1/+1 counter on Riku", "Create a 1/1 blue Bird");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((riku.Power, riku.HasKeyword(Keyword.Trample), game.Player(0).Battlefield.Count, bear.Zone), Is.EqualTo((4, true, 2, ZoneType.Battlefield)));
        }

        [Test]
        public void OneModeGivesRikuOnePath()
        {
            var game = EmptyHands();
            var riku = game.Put(0, Real("Riku of Many Paths"));
            var land = game.PutOnTop(0, Forest);
            game.Cast(0, Real("Boros Charm"), "RW");
            game.Say("Permanents you control gain indestructible");
            game.Say("Exile the top card of your library");
            game.PassAround();
            Assert.That((riku.Power, land.Zone, game.State.Stack.Count), Is.EqualTo((3, ZoneType.Exile, 1)));
            game.ResolveStack();
            // "Until the end of your next turn, you may play it."
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheSameModeChosenThreeTimesCountsThreeTimes()
        {
            // "If you cast a modal spell that allows you to choose the same mode more than once and you choose the same mode three times, X is three."
            var game = EmptyHands();
            var riku = game.Put(0, Real("Riku of Many Paths"));
            game.Cast(0, Real("Mystic Confluence"), "CCCUU");
            game.Say("Draw a card", "Draw a card", "Draw a card");
            game.Say("Exile the top card", "Put a +1/+1 counter", "Create a 1/1 blue Bird");
            game.ResolveStack();
            Assert.That((riku.Power, game.Player(0).Battlefield.Count, game.Player(0).Hand.Count), Is.EqualTo((4, 2, 3)));
        }

        [Test]
        public void RikuDoesNotCareAboutSpellsWithoutModes()
        {
            var game = EmptyHands();
            game.Put(0, Real("Riku of Many Paths"));
            game.Cast(0, LightningBolt, "R", GameTarget.Player(1));
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 1)));
        }

        [Test]
        public void WhatAnOpponentHasChosenGivesRikuNothing()
        {
            // X is the number of times "you" chose a mode.
            var game = EmptyHands();
            var riku = game.Put(0, Real("Riku of Many Paths"));
            game.Cast(0, Real("Library of Lat-Nam"), "CCCCU");
            game.Choose(0);
            game.ResolveStack();
            Assert.That((riku.Power, game.Player(0).Battlefield.Count), Is.EqualTo((3, 1)));
        }
    }
}

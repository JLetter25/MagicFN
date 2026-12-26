using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last cards that say something no other card says in the same way, continued from SeldomSentencesTests.OddLast.cs.
    public sealed partial class SeldomSentencesTests
    {
        // ---------------------------------------------------------------- Omen Machine: whoever would draw has to play the top card

        [Test]
        public void OmenMachinePutsLandsOntoTheBattlefieldAndNobodyDraws()
        {
            var game = Start();
            game.Put(0, Real("Omen Machine"));
            var land = game.PutOnTop(1, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((land.Zone, land.ControllerId, land.IsTapped, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 1, false, 0)));
            Assert.That(game.Player(1).LandPlaysRemaining, Is.EqualTo(1), "The land was not played.");

            var beast = game.PutOnTop(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.Draw, 2);
            game.PassAround();
            Assert.That((beast.Zone, game.State.Stack.Count, game.State.Stack[0].ControllerId, game.State.PendingChoice == null), Is.EqualTo((ZoneType.Stack, 1, 2, true)), "Nobody asks whether.");
            game.ResolveStack();
            Assert.That((beast.Zone, game.Player(2).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void OmenMachineLeavesNoWayOutUnlessItCostsSomething()
        {
            var game = Start();
            game.Put(0, Real("Omen Machine"));
            var bolt = game.PutOnTop(1, Bolt);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, string.Join("|", game.Options)), Is.EqualTo((1, "P1|P2|P0")), "There is no Cancel.");
            game.Say("P2");
            game.ResolveStack();
            Assert.That((game.Player(2).Life, bolt.Zone), Is.EqualTo((37, ZoneType.Graveyard)));

            // Without a target it cannot be cast, so it stays where it is.
            var murder = game.PutOnTop(2, Murder);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(murder.Zone, Is.EqualTo(ZoneType.Exile));

            // Another cost has to be paid as well, even if it hurts.
            var altar = game.PutOnTop(0, MockDecks.Card("Offering", "{B}", "Sorcery", "As an additional cost to cast this spell, sacrifice a creature.\nDraw a card."));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((altar.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));

            // But nobody has to tap lands for it, or to show which cards they have.
            game.Put(0, MockDecks.Card("Tax", "{W}", "Enchantment", "Noncreature spells cost {1} more to cast."));
            var hymn = game.PutOnTop(1, Hymn);
            game.Put(1, TestGame.Forest);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            Assert.That(string.Join("|", game.Options), Is.EqualTo("Cast Hymn|Don't cast it"));
            game.Say("Don't");
            Assert.That(hymn.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void NobodyHasToShowAHiddenCardToCastWhatOmenMachineExiles()
        {
            var game = Start();
            game.Put(0, Real("Omen Machine"));
            var (dig, any) = (MockDecks.Card("Dig", "{R}", "Sorcery", "As an additional cost to cast this spell, discard a land card.\nYou gain 5 life."), MockDecks.Card("Toss", "{R}", "Sorcery", "As an additional cost to cast this spell, discard a card.\nYou gain 5 life."));
            var first = game.PutOnTop(1, dig);
            var land = game.Put(1, TestGame.Forest, ZoneType.Hand);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            Assert.That(game.Options.Last(), Is.EqualTo("Don't cast it"), "Only this player knows about the land card (118.8c).");
            game.Say("Don't");
            Assert.That((first.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Hand)));

            var second = game.PutOnTop(1, any);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((second.Zone, land.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 45)), "Any card can be discarded, so there is nothing to show.");
        }

        // ---------------------------------------------------------------- Monk Class

        [Test]
        public void MonkClassLetsYouCastWhatItExilesAfterAnotherSpell()
        {
            var game = Start();
            var monk = game.Put(0, Real("Monk Class"));
            foreach (var (mana, level) in new[] { ("WU", "Level 2"), ("WUC", "Level 3") })
            {
                game.GiveMana(0, mana);
                game.Use(0, monk, level);
                Finish(game, "No target");
            }
            game.AdvanceTo(TurnStep.EndStep, 2);
            var bear = game.PutOnTop(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "GGCC");
            Assert.That(CanCast(game, 0, bear), Is.False, "It would be the first spell of the turn.");
            game.Engine.MoveCard(monk, ZoneType.Graveyard);
            game.Resolve(0, Hymn, "W");
            Assert.That((CanCast(game, 0, bear), CanCast(game, 1, bear)), Is.EqualTo((true, false)), "The card has the ability, so the Class is not needed any more.");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.GiveMana(0, "GGCC");
            Assert.That(CanCast(game, 0, bear), Is.False, "It is still a creature spell.");

            // It lasts, but every turn anew.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GGCC");
            Assert.That(CanCast(game, 0, bear), Is.False);
            game.Resolve(0, Hymn, "W");
            CastIt(game, 0, bear);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ALandThatMonkClassExilesStaysThere()
        {
            var game = Start();
            var monk = game.Put(0, Real("Monk Class"));
            foreach (var (mana, level) in new[] { ("WU", "Level 2"), ("WUC", "Level 3") })
            {
                game.GiveMana(0, mana);
                game.Use(0, monk, level);
                Finish(game, "No target");
            }
            game.AdvanceTo(TurnStep.EndStep, 2);
            var land = game.PutOnTop(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Hymn, "W");
            Assert.That((land.Zone, CanPlay(game, 0, land)), Is.EqualTo((ZoneType.Exile, false)), "It says cast and not play.");
        }

        // ---------------------------------------------------------------- Scion of Halaster: the first draw of each turn

        [Test]
        public void ScionOfHalasterLetsYouChooseBeforeTheFirstDrawOfATurn()
        {
            var game = Start();
            game.Put(0, Real("Scion of Halaster"));
            game.Put(0, TestGame.Bear, isCommander: true);
            game.Put(1, TestGame.Bear, isCommander: true);
            game.AdvanceTo(TurnStep.EndStep, 2);
            EmptyHands(game);
            var (third, second, first) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Hymn), game.PutOnTop(0, Murder));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(string.Join("|", game.Options), Does.Contain("Murder").And.Contain("Hymn").And.Not.Contain("Bolt"));
            game.Say("Murder");
            Assert.That((first.Zone, second.Zone, third.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, ZoneType.Library, 1)));

            // The second draw of a turn is an ordinary one.
            var draw = MockDecks.Card("Read", "{U}", "Instant", "Draw a card.");
            game.Resolve(0, draw, "U");
            Assert.That((third.Zone, game.State.PendingChoice == null), Is.EqualTo((ZoneType.Hand, true)));

            // It works in every turn, also with the first of two cards.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var (c, b, a) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Hymn), game.PutOnTop(0, Murder));
            game.PutOnTop(0, Rock);
            PassTo(game, 0);
            game.Resolve(0, MockDecks.Card("Read", "{U}", "Instant", "Draw two cards."), "U");
            game.Say("Rock");
            Assert.That((a.Zone, b.Zone, c.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Library)));
        }

        [Test]
        public void ACommanderThatComesLaterMissesTheFirstDrawAndTwoOfThemBothCount()
        {
            var game = Start();
            game.Put(0, Real("Scion of Halaster"));
            var draw = MockDecks.Card("Read", "{U}", "Instant", "Draw a card.");
            game.Resolve(0, draw, "U");
            game.Put(0, TestGame.Bear, isCommander: true);
            game.Resolve(0, draw, "U");
            Assert.That(game.State.PendingChoice, Is.Null, "They have drawn already.");

            // Each of two commanders has the ability.
            game.Put(0, Creature("Ox", "{G}", 5, 5), isCommander: true);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var (c, b, a) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Hymn), game.PutOnTop(0, Murder));
            PassTo(game, 0);
            game.Resolve(0, draw, "U");
            Finish(game, "Use Ox", "Murder", "Hymn");
            Assert.That((a.Zone, b.Zone, c.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Hand)));
        }

        // ---------------------------------------------------------------- What happens instead of a draw, also in the middle of an effect

        private static CardDefinition Imp => MockDecks.Card("Imp", "{B}", "Creature — Imp", "Dredge 2", 1, 1);

        [Test]
        public void DredgeWorksWithDrawsInTheMiddleOfAnEffect()
        {
            // Sylvan Library asks what was drawn this turn, which a dredged card was not.
            var game = Start();
            game.Put(0, Real("Sylvan Library"));
            var imp = game.Put(0, Imp, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 2);
            EmptyHands(game);
            game.AdvanceTo(TurnStep.Draw, 0);
            game.Say("Draw a card");
            game.ResolveStack();
            game.Say("Draw two cards", "Dredge Imp");
            Assert.That((imp.Zone, game.Player(0).Hand.Count, game.State.PendingChoice.Prompt.Contains("pay 4 life")), Is.EqualTo((ZoneType.Hand, 3, true)));
            Finish(game, "Put it on top of your library");
            Assert.That(game.Player(0).Hand, Is.EqualTo(new[] { imp }), "the two cards that were drawn go back");

            // Kwain gives life only for cards that were really drawn.
            game = Start();
            var kwain = game.Put(0, Real("Kwain, Itinerant Meddler"));
            imp = game.Put(1, Imp, ZoneType.Graveyard);
            game.Use(0, kwain, "may draw a card");
            game.ResolveStack();
            game.Say("Draw a card", "Draw a card", "Don't draw", "Dredge Imp");
            Assert.That((imp.Zone, game.Player(0).Life, game.Player(1).Life, game.Player(2).Life, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, 41, 40, 40, 1)));
        }

        [Test]
        public void ConnivingWithADredgedCardCanDiscardIt()
        {
            var game = Start();
            var spy = game.Put(0, MockDecks.Card("Spy", "{U}", "Creature — Human Rogue", "{0}: This creature connives.", 1, 1));
            var imp = game.Put(0, Imp, ZoneType.Graveyard);
            game.Use(0, spy, "connives");
            game.ResolveStack();
            game.Say("Dredge Imp");
            Finish(game, "Imp");
            Assert.That((imp.Zone, Counters(spy), game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Graveyard, 1, 0, 3)));
        }

        [Test]
        public void WhoTakesADrawWithNotionThiefCanDredgeInstead()
        {
            var game = Start();
            game.Put(0, Real("Notion Thief"));
            var imp = game.Put(0, Imp, ZoneType.Graveyard);
            PassTo(game, 1);
            game.Resolve(1, MockDecks.Card("Read", "{U}", "Instant", "Draw two cards."), "U");
            Assert.That((game.State.PendingChoice.PlayerId, string.Join("|", game.Options)), Is.EqualTo((0, "Dredge Imp|Draw a card")));
            game.Say("Dredge Imp");
            Assert.That((imp.Zone, game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Hand, 2, 0)));
        }

        // ---------------------------------------------------------------- The Dominion Bracelet

        [Test]
        public void TheDominionBraceletCostsLessForAStrongCreatureAndIsExiled()
        {
            var game = Start();
            var (bracelet, bear) = (game.Put(0, Real("The Dominion Bracelet")), game.Put(0, TestGame.Bear));
            game.GiveMana(0, "C");
            game.Use(0, bracelet, "Equip", At(bear));
            game.ResolveStack();
            Assert.That(bear.Effective.Power, Is.EqualTo(3));
            game.GiveMana(0, "CCCCCCCCCCC");
            Assert.That(CanUse(game, 0, bear, "You control target opponent"), Is.False, "It costs 12 with 3 power.");
            game.GiveMana(0, "C");
            game.Use(0, bear, "You control target opponent", At(2));
            Assert.That((bracelet.Zone, game.Player(0).ManaPool.Total, bear.Effective.Power), Is.EqualTo((ZoneType.Exile, 0, 2)));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).ControlledById, Is.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That((game.Player(2).ControlledById, game.State.ActivePlayerId), Is.EqualTo(((int?)0, 2)));
        }

        [Test]
        public void TheDominionBraceletIsUsedOnlyLikeASorceryAndOnlyWhileItIsThere()
        {
            var game = Start();
            var (bracelet, bear) = (game.Put(0, Real("The Dominion Bracelet")), game.Put(0, Creature("Titan", "{G}", 20, 20)));
            game.GiveMana(0, "C");
            game.Use(0, bracelet, "Equip", At(bear));
            game.ResolveStack();
            Assert.That(CanUse(game, 0, bear, "You control target opponent"), Is.True, "It costs nothing with 21 power.");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Assert.That(CanUse(game, 0, bear, "You control target opponent"), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Engine.MoveCard(bracelet, ZoneType.Hand);
            Assert.That(bear.Effective.Activated.Any(), Is.False);
        }

        // ---------------------------------------------------------------- Symbiote Spider-Man

        [Test]
        public void SymbioteSpiderManHandsOnItsOtherAbility()
        {
            var game = Start();
            var symbiote = game.Put(0, Real("Symbiote Spider-Man"), ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear);
            game.GiveMana(0, "BCC");
            Assert.That(symbiote.Effective.Activated.Count, Is.EqualTo(1));
            game.Use(0, symbiote, "Put a +1/+1 counter", At(bear));
            Assert.That(symbiote.Zone, Is.EqualTo(ZoneType.Exile));
            game.ResolveStack();
            Assert.That((Counters(bear), bear.Effective.Triggers.Count, bear.Effective.Activated.Count), Is.EqualTo((1, 1, 0)), "All but the one that was used.");

            // It keeps that. Three damage shows three cards.
            game.AdvanceTo(TurnStep.EndStep, 2);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            EmptyHands(game);
            game.PutOnTop(0, Hymn);
            var (c, b, a) = (game.PutOnTop(0, Bolt), game.PutOnTop(0, Rock), game.PutOnTop(0, Murder));
            var before = game.Player(0).Graveyard.Count;
            game.Fight(bear, At(1));
            game.PassAround();
            game.ResolveStack();
            Assert.That(game.Options.Count(o => o.Contains("Bolt") || o.Contains("Rock") || o.Contains("Murder")), Is.EqualTo(3));
            game.Say("Rock");
            Assert.That((a.Zone, b.Zone, c.Zone, game.Player(0).Graveyard.Count - before), Is.EqualTo((ZoneType.Graveyard, ZoneType.Hand, ZoneType.Graveyard, 2)));
        }
    }
}

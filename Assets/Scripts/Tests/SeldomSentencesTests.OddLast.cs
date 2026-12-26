using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last cards that say something no other card says in the same way, continued from SeldomSentencesTests.OddTurns.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Steal => MockDecks.Card("Steal", "{U}", "Sorcery", "Gain control of target creature.");

        [Test]
        public void BronzehideLionReturnsAsAnAuraForWhoeverControlledIt()
        {
            var game = Start();
            var lion = game.Put(1, Real("Bronzehide Lion"));
            game.Resolve(0, Steal, "U", At(lion));
            var (bear, ox) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{G}", 5, 5)));
            var theirs = game.Put(1, Creature("Elk", "{G}", 4, 4));
            game.Resolve(0, Murder, "B", At(lion));
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Any(o => o.Contains("Bear")), game.Options.Any(o => o.Contains("Ox")), game.Options.Any(o => o.Contains("Elk"))), Is.EqualTo((0, true, true, false)));
            game.Say("Ox");
            Assert.That((lion.Zone, lion.ControllerId, lion.AttachedToId, lion.IsCreature, lion.Effective.HasType("Aura"), lion.Effective.HasType("Cat")), Is.EqualTo((ZoneType.Battlefield, 0, (int?)ox.InstanceId, false, true, false)));
            Assert.That(lion.Effective.Colors.Count, Is.EqualTo(2), "It keeps its colors.");

            game.GiveMana(0, "GW");
            game.Use(0, lion, "Enchanted creature gains indestructible");
            game.ResolveStack();
            game.Resolve(0, Murder, "B", At(ox));
            Assert.That((ox.Zone, bear.HasKeyword(Keyword.Indestructible), theirs.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Battlefield, false, false)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Murder, "B", At(ox));
            game.ResolveStack();
            Assert.That((ox.Zone, lion.Zone, lion.OwnerId), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)), "It has no ability any more that brings it back.");
        }

        [Test]
        public void ALionThatIsATokenOrHasNothingToEnchantStaysAway()
        {
            var game = Start();
            var lion = game.Put(0, Real("Bronzehide Lion"));
            game.Put(1, TestGame.Bear);
            game.Resolve(0, Murder, "B", At(lion));
            game.ResolveStack();
            Assert.That(lion.Zone, Is.EqualTo(ZoneType.Graveyard));

            game.Put(0, TestGame.Bear);
            game.Engine.MoveCard(lion, ZoneType.Battlefield);
            Assert.That((lion.IsCreature, lion.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)), "It is an ordinary Cat again.");
            game.Resolve(0, MockDecks.Card("Twin", "{U}", "Sorcery", "Create a token that's a copy of target creature."), "U", At(lion));
            var token = game.Named(0, "Bronzehide Lion").Single(c => c.IsToken);
            game.Resolve(0, Murder, "B", At(token));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bronzehide Lion").Single(), Is.SameAs(lion));
        }

        [Test]
        public void ACopyOfTheLionReturnsUnderItsOwnNameAndCopiesNothing()
        {
            var game = Start();
            var lion = game.Put(1, Real("Bronzehide Lion"));
            var mirror = game.Cast(0, Mirror, "UCCC");
            Finish(game, "Yes", "Bronzehide Lion");
            Assert.That(mirror.Name, Is.EqualTo("Bronzehide Lion"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", At(mirror));
            game.ResolveStack();
            Assert.That((mirror.Zone, mirror.Name, mirror.AttachedToId, mirror.IsCreature), Is.EqualTo((ZoneType.Battlefield, "Mirror", (int?)bear.InstanceId, false)));
            Assert.That((mirror.Effective.Colors.Single(), mirror.Effective.Activated.Count, mirror.Effective.Triggers.Count), Is.EqualTo((ManaType.U, 1, 0)));
            game.GiveMana(0, "GW");
            game.Use(0, mirror, "Enchanted creature gains indestructible");
            game.ResolveStack();
            Assert.That((bear.HasKeyword(Keyword.Indestructible), lion.HasKeyword(Keyword.Indestructible)), Is.EqualTo((true, false)));
        }

        [Test]
        public void HaroldAndBobReturnOnAForestThatMakesThreeMana()
        {
            var game = Start();
            var both = game.Put(0, Real("Harold and Bob, First Numens"));
            var forest = game.Put(0, TestGame.Forest);
            game.Put(0, Island);
            game.Put(1, TestGame.Forest);
            game.Resolve(0, Murder, "B", At(both));
            game.ResolveStack();
            Assert.That((both.Zone, both.AttachedToId, both.IsCreature, both.HasKeyword(Keyword.Reach), both.Effective.HasType("Legendary")), Is.EqualTo((ZoneType.Battlefield, (int?)forest.InstanceId, false, false, true)));
            Assert.That(both.Effective.HasType("Treefolk"), Is.False);

            var blue = forest.Effective.ManaOptions.ToList().FindIndex(o => new TapForMana(0, forest.InstanceId, forest.Effective.ManaOptions.ToList().IndexOf(o)).Describe(game.State).Contains("{U}{U}{U}"));
            game.Submit(new TapForMana(0, forest.InstanceId, blue));
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool[ManaType.U], game.Player(0).GetCounters("rad"), forest.IsTapped), Is.EqualTo((3, 3, 2, true)));
            Assert.That(game.State.Stack, Is.Empty, "It is a mana ability.");

            // As an Aura it is no creature any more, and it goes when the Forest does.
            game.Engine.MoveCard(forest, ZoneType.Graveyard);
            game.ResolveStack();
            game.Pass();
            Assert.That(both.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EtrataCloaksAndTurnsUpOrCastsWhatIsUnderneath()
        {
            var game = Start();
            var etrata = game.Put(0, Real("Etrata, Deadly Fugitive"));
            var knife = game.Put(0, Creature("Knife", "{B}", 1, 1, "Assassin"));
            var bear = game.Put(0, TestGame.Bear);
            var (second, first) = (game.PutOnTop(1, Hymn), game.PutOnTop(1, TestGame.Bear));
            var (left, right) = (game.PutOnTop(2, TestGame.Forest), game.PutOnTop(2, TestGame.Forest));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((etrata, At(1)), (knife, At(1)), (bear, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Finish(game);
            Assert.That((first.Zone, second.Zone, left.Zone, right.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Library, ZoneType.Library)), "The Bear is no Assassin.");
            Assert.That((first.ControllerId, first.IsFaceDown, first.Power, second.IsFaceDown), Is.EqualTo((0, true, 2, true)));

            game.GiveMana(0, "UBCC");
            game.Use(0, first, "face up. If you can't");
            Finish(game);
            Assert.That((first.Zone, first.IsFaceDown, first.Name, first.ControllerId), Is.EqualTo((ZoneType.Battlefield, false, "Bear", 0)));

            // An instant cannot be turned face up, so it is exiled and may be cast.
            game.GiveMana(0, "UBCC");
            game.Use(0, second, "face up. If you can't");
            game.ResolveStack();
            Assert.That((second.Zone, game.State.PendingChoice?.PlayerId), Is.EqualTo((ZoneType.Exile, (int?)0)));
            Finish(game, "Cast", "Yes");
            Assert.That((second.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 43, 38)), "The two Assassins dealt 2 damage.");
        }

        [Test]
        public void WhatEtrataExilesStaysThereWhenItIsNotCast()
        {
            var game = Start();
            var etrata = game.Put(0, Real("Etrata, Deadly Fugitive"));
            var hymn = game.PutOnTop(1, Hymn);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((etrata, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Finish(game);
            Assert.That(hymn.IsFaceDown, Is.True);
            // Without Etrata the ability is not there.
            Assert.That(CanUse(game, 0, hymn, "face up. If you can't"), Is.False);
            game.GiveMana(0, "UBCC");
            Assert.That(CanUse(game, 0, hymn, "face up. If you can't"), Is.True);
            game.Use(0, hymn, "face up. If you can't");
            game.ResolveStack();
            Finish(game, "Cast nothing");
            Assert.That((hymn.Zone, hymn.IsFaceDown, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, false, 40)));
        }

        [Test]
        public void MarketGnomeIsPaidForWhenItDiesOrIsUsedForCraft()
        {
            var game = Start();
            var (blade, gnome) = (game.Put(0, TwoFaced("Tithing Blade")), game.Put(0, Real("Market Gnome")));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "BCCCC");
            game.Use(0, blade, "Craft");
            if (game.State.PendingChoice != null) game.Say("Market Gnome");
            Assert.That((blade.Zone, gnome.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 2)));
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand, blade.Zone), Is.EqualTo((41, 1, ZoneType.Exile)), "It comes before the craft ability.");
            game.ResolveStack();
            Assert.That(blade.Name, Is.EqualTo("Consuming Sepulcher"));

            // Exiled in another way it does nothing.
            var second = game.Put(0, Real("Market Gnome"));
            game.Resolve(0, MockDecks.Card("Banish", "{W}", "Instant", "Exile target creature."), "W", At(second));
            game.ResolveStack();
            Assert.That((second.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 41)));
            var third = game.Put(0, Real("Market Gnome"));
            game.Resolve(0, Murder, "B", At(third));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count - hand), Is.EqualTo((42, 2)));
        }

        [Test]
        public void CapricopianIsSentOnByWhoeverItAttacks()
        {
            var game = Start(4);
            var goat = game.Cast(0, Real("Capricopian"), "GCC");
            game.Say("2");
            game.ResolveStack();
            Assert.That(Counters(goat), Is.EqualTo(2));
            goat.SummoningSickness = false;
            game.Put(0, MockDecks.Card("Horn", "{1}", "Enchantment", "Whenever a creature you control attacks, you gain 1 life."));
            for (var i = 0; i < 4; i++) game.GiveMana(i, "CC");
            Assert.That(CanUse(game, 0, goat, "reselect"), Is.False);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((goat, At(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            for (var i = 0; i < 4; i++) game.GiveMana(i, "CCCC");
            Assert.That(CanUse(game, 0, goat, "reselect"), Is.False, "Not its controller.");
            PassTo(game, 1);
            Assert.That((CanUse(game, 1, goat, "reselect"), CanUse(game, 2, goat, "reselect"), CanUse(game, 3, goat, "reselect")), Is.EqualTo((true, false, false)));
            game.Use(1, goat, "reselect");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, string.Join("|", game.Options)), Is.EqualTo((1, "Attack P2|Attack P3|Change nothing")));
            game.Say("Attack P2");
            Assert.That((goat.AttackTarget.PlayerId, Counters(goat), game.Player(0).Life), Is.EqualTo(((int?)2, 3, 41)), "Nothing triggers because of an attack.");

            // The one it attacks now may send it back.
            PassTo(game, 2);
            Assert.That((CanUse(game, 1, goat, "reselect"), CanUse(game, 2, goat, "reselect")), Is.EqualTo((false, true)));
            game.Use(2, goat, "reselect");
            game.ResolveStack();
            game.Say("Attack P1");
            Assert.That((goat.AttackTarget.PlayerId, Counters(goat)), Is.EqualTo(((int?)1, 4)));
            game.AdvanceTo(TurnStep.DeclareBlockers, 0);
            game.GiveMana(1, "CC");
            PassTo(game, 1);
            Assert.That(CanUse(game, 1, goat, "reselect"), Is.False, "Only in the declare attackers step.");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((36, 40)));
        }

        [Test]
        public void NobodySendsCapricopianOnFromAPlaneswalkerOrWhenItIsNotInTheFightAnyMore()
        {
            var game = Start();
            var goat = game.Put(0, Real("Capricopian"));
            AddCounters(game, goat, CounterType.PlusOnePlusOne, 3);
            var walker = game.Put(1, Walker());
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((goat, At(walker)));
            game.GiveMana(1, "CC");
            PassTo(game, 1);
            Assert.That(CanUse(game, 1, goat, "reselect"), Is.False);

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((goat, At(1)));
            game.GiveMana(1, "CC");
            PassTo(game, 1);
            game.Use(1, goat, "reselect");
            game.Cast(1, MockDecks.Card("Leave", "{W}", "Instant", "Remove target attacking creature from combat."), "W", At(goat));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, Counters(goat)), Is.EqualTo(((PendingChoice)null, 4)), "The counter still comes.");
        }

        [Test]
        public void ThePersonAtTheTableIsAskedWhenCapricopianAttacksThem()
        {
            var test = Start();
            EmptyHands(test);
            var goat = test.Put(1, Real("Capricopian"));
            AddCounters(test, goat, CounterType.PlusOnePlusOne, 4);
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Forest);
            ChangeLife(test, 2, -30);
            test.AdvanceTo(TurnStep.PrecombatMain, 1);
            EmptyHands(test);
            var game = new TableGame(test.Engine);
            for (var i = 0; i < 2000 && !game.IsWaitingForYou && !game.IsResponding && !game.IsOver; i++) game.Tick(0.1f);
            Assert.That((test.State.Step, game.IsResponding, goat.AttackTarget.PlayerId), Is.EqualTo((TurnStep.DeclareAttackers, true, (int?)0)), game.Prompt);
        }

        [Test]
        public void AnAbilityWithTwoLimitsNeedsBoth()
        {
            var game = Start();
            var anchor = game.Put(0, Real("Essence Anchor"));
            var (first, second) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            Assert.That(CanUse(game, 0, anchor, "Zombie Druid"), Is.False, "No card has left the graveyard.");
            game.Engine.MoveCard(first, ZoneType.Exile);
            Assert.That(CanUse(game, 0, anchor, "Zombie Druid"), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Engine.MoveCard(second, ZoneType.Exile);
            PassTo(game, 0);
            Assert.That(CanUse(game, 0, anchor, "Zombie Druid"), Is.False, "It is not your turn.");
        }

        // ---------------------------------------------------------------- Sen Triplets: somebody else's hand

        [Test]
        public void SenTripletsSilencesAnOpponentAndOpensTheirHand()
        {
            var game = Start();
            game.Put(0, Real("Sen Triplets"));
            game.Put(1, MockDecks.Card("Bell", "{1}", "Enchantment", "Whenever a player casts a spell, you gain 1 life."));
            var rock = game.Put(1, Rock);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            EmptyHands(game);
            var (bolt, wheel, theirs) = (game.Put(1, Bolt, ZoneType.Hand), game.Put(1, MockDecks.Card("Wheel", "{5}", "Sorcery", "Draw a card.\nCycling {1}"), ZoneType.Hand), game.Put(2, Bolt, ZoneType.Hand));
            Assert.That(string.Join("|", game.Options.Take(2)), Is.EqualTo("P1|P2"));
            game.Say("P1");
            for (var i = 0; i < 3; i++) game.GiveMana(i, "RCCCCC");
            PassTo(game, 1);
            bool HasManaAbility(int player) => LegalActionGenerator.GetLegalActions(game.State, player).OfType<TapForMana>().Any();
            Assert.That((CanCast(game, 1, bolt), HasManaAbility(1)), Is.EqualTo((true, true)), "It only counts once it has resolved.");
            game.ResolveStack();
            for (var i = 0; i < 3; i++) game.GiveMana(i, "RCCCCC");
            Assert.That((game.State.IsHandRevealed(0), game.State.IsHandRevealed(1), game.State.IsHandRevealed(2)), Is.EqualTo((false, true, false)));

            // Your turn changes nothing about when a spell may be cast, and nobody may use abilities of cards in that hand.
            Assert.That((CanCast(game, 0, bolt), CanCast(game, 0, wheel), CanCast(game, 0, theirs), CanUse(game, 0, wheel, "Draw")), Is.EqualTo((true, false, false, false)));
            CastIt(game, 0, bolt, At(2));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(1).Life, bolt.Zone, game.Player(1).Graveyard.Contains(bolt)), Is.EqualTo((37, 41, ZoneType.Graveyard, true)), "Triggered abilities still work.");

            PassTo(game, 1);
            Assert.That((CanCast(game, 1, wheel), CanUse(game, 1, wheel, "Draw"), HasManaAbility(1)), Is.EqualTo((false, false, false)), "Mana abilities are activated abilities.");
            game.AssertRejected(new TapForMana(1, rock.InstanceId, 0), "can't");
            PassTo(game, 2);
            Assert.That(CanCast(game, 2, theirs), Is.True, "The other opponent is not chosen.");
        }

        [Test]
        public void SenTripletsLetsYouPlayALandAndLaterCardsFromThatHand()
        {
            var game = Start();
            game.Put(0, Real("Sen Triplets"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            EmptyHands(game);
            var (land, second, beast) = (game.Put(1, TestGame.Forest, ZoneType.Hand), game.Put(1, TestGame.Forest, ZoneType.Hand), game.Put(1, TestGame.Bear, ZoneType.Hand));
            game.Say("P1");
            game.ResolveStack();
            Assert.That(CanPlay(game, 0, land), Is.False, "Lands wait for a main phase.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var mine = game.Put(0, TestGame.Forest, ZoneType.Hand);
            Assert.That((CanPlay(game, 0, land), CanPlay(game, 0, mine), CanPlay(game, 1, land)), Is.EqualTo((true, true, false)));
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That((land.Zone, land.ControllerId, land.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
            Assert.That((CanPlay(game, 0, second), CanPlay(game, 0, mine)), Is.EqualTo((false, false)), "It was the land of this turn.");

            game.GiveMana(0, "GC");
            CastIt(game, 0, beast);
            game.ResolveStack();
            Assert.That((beast.Zone, beast.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));

            // Also what comes there later, but only until the turn ends.
            var late = game.PutOnTop(1, Bolt);
            game.Resolve(0, MockDecks.Card("Gift", "{U}", "Sorcery", "Target player draws two cards."), "U", At(1));
            game.GiveMana(0, "R");
            Assert.That((late.Zone, CanCast(game, 0, late)), Is.EqualTo((ZoneType.Hand, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            for (var i = 0; i < 2; i++) game.GiveMana(i, "R");
            Assert.That((game.State.IsHandRevealed(1), CanCast(game, 1, late), CanPlay(game, 1, second)), Is.EqualTo((false, true, true)));
            PassTo(game, 0);
            Assert.That(CanCast(game, 0, late), Is.False);
        }

        [Test]
        public void ASpellFromTheHandOfAnotherPlayerIsNotFromYourHand()
        {
            var game = Start();
            game.Put(0, Real("Sen Triplets"));
            game.Put(0, MockDecks.Card("Watcher", "{1}", "Enchantment", "Whenever you cast a spell from anywhere other than your hand, you gain 5 life."));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            EmptyHands(game);
            var (echo, wear) = (game.Put(1, MockDecks.Card("Echo", "{W}", "Sorcery", "You gain 1 life.\nRebound"), ZoneType.Hand), game.Put(1, TwoFaced("Wear"), ZoneType.Hand));
            var (fight, wash) = (game.Put(1, Rock), game.Put(2, Real("Wash Away"), ZoneType.Hand));
            game.Say("P1");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "W");
            CastIt(game, 0, echo);
            game.GiveMana(2, "U");
            PassTo(game, 2);
            Assert.That(CanCast(game, 2, wash), Is.False, "It was cast from its owner's hand.");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, echo.Zone, echo.OwnerId), Is.EqualTo((46, ZoneType.Graveyard, 1)), "Rebound asks for your hand.");

            game.GiveMana(0, "WWRRCCC");
            var ways = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == wear.InstanceId).Select(a => a.FaceIndex).Distinct().ToList();
            Assert.That((ways.Contains(0), ways.Contains(2)), Is.EqualTo((true, false)), "Fuse needs your hand too.");
            game.Submit(new CastSpell(0, wear.InstanceId, 0, new[] { At(fight) }));
            game.ResolveStack();
            Assert.That((fight.Zone, wear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 51)));
        }

        // ---------------------------------------------------------------- Thrasta: trample over planeswalkers

        private static TestGame StartToDivide(int players = 3)
        {
            var game = new TestGame(players, options: new GameOptions()).Main();
            EmptyHands(game);
            return game;
        }

        private static AssignDamage Give(CardInstance attacker, params (GameTarget Target, int Amount)[] parts) =>
            new AssignDamage(attacker.ControllerId, attacker.InstanceId, parts.Select(p => new DamageAssignment(p.Target, p.Amount)).ToArray());

        private static string Offers(TestGame game) => string.Join(" or ", LegalActionGenerator.GetLegalActions(game.State, game.State.DecisionPlayerId).OfType<AssignDamage>().Where(a => a.Parts.Count > 0)
            .Select(a => string.Join("+", a.Parts.Where(p => p.Amount > 0).Select(p => $"{p.Amount} {game.State.NameOf(p.Target)}"))).Distinct());

        [Test]
        public void ThrastaDealsWhatThePlaneswalkerDoesNotNeedToItsController()
        {
            var game = StartToDivide();
            var thrasta = game.Put(0, Real("Thrasta, Tempest's Roar"));
            var walker = game.Put(1, Walker());
            game.Fight(thrasta, At(walker));
            game.PassAround();
            Assert.That((game.State.Decision, Offers(game)), Is.EqualTo((DecisionType.AssignDamage, "4 Walker+3 P1 or 7 Walker")));
            game.AssertRejected(Give(thrasta, (At(walker), 3), (At(1), 4)), "needs 4 damage");
            game.AssertRejected(Give(thrasta, (At(walker), 4), (At(2), 3)), "");
            game.Submit(Give(thrasta, (At(walker), 5), (At(1), 2)));
            Assert.That((walker.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));

            // Plain trample does not do that.
            var (other, beast) = (game.Put(1, Walker("Chandra")), game.Put(0, MockDecks.Card("Beast", "{G}", "Creature — Beast", "Trample", 9, 9)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Fight(beast, At(other));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((other.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void ThrastaCountsWhatOthersDealToThePlaneswalker()
        {
            var game = StartToDivide();
            var (thrasta, cub, quick) = (game.Put(0, Real("Thrasta, Tempest's Roar")), game.Put(0, TestGame.Bear), game.Put(0, MockDecks.Card("Scout", "{W}", "Creature — Scout", "First strike", 1, 1)));
            var walker = game.Put(1, Walker());
            AddCounters(game, walker, CounterType.Loyalty, 4);
            game.Attack((cub, At(walker)), (thrasta, At(walker)), (quick, At(walker)));
            game.AdvanceTo(TurnStep.FirstStrikeDamage, 0);
            Assert.That(walker.GetCounters(CounterType.Loyalty), Is.EqualTo(7), "The scout has dealt 1.");
            game.PassAround();
            Assert.That(Offers(game), Is.EqualTo("5 Walker+2 P1 or 7 Walker"));
            game.AssertRejected(Give(thrasta, (At(walker), 4), (At(1), 3)), "needs 5 damage");
            game.Submit(Give(thrasta, (At(walker), 5), (At(1), 2)));
            Assert.That((walker.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void ThrastaTramplesOverABlockerAndThePlaneswalker()
        {
            var game = StartToDivide();
            var (thrasta, walker, wall) = (game.Put(0, Real("Thrasta, Tempest's Roar")), game.Put(1, Walker()), game.Put(1, Creature("Wall", "{G}", 3, 3)));
            AddCounters(game, walker, CounterType.Loyalty, -2);
            game.Fight(thrasta, At(walker), wall);
            game.PassAround();
            Assert.That(Offers(game), Is.EqualTo("3 Wall+2 Walker+2 P1 or 3 Wall+4 Walker or 7 Wall"));
            game.AssertRejected(Give(thrasta, (At(wall), 2), (At(walker), 2), (At(1), 3)), "lethal damage");
            game.AssertRejected(Give(thrasta, (At(wall), 3), (At(walker), 1), (At(1), 3)), "needs 2 damage");
            game.Submit(Give(thrasta, (At(wall), 3), (At(walker), 2), (At(1), 2)));
            Assert.That((wall.Zone, walker.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 38)));
        }

        [Test]
        public void ThrastaHitsThePlayerWhenThePlaneswalkerIsGone()
        {
            var game = StartToDivide();
            var thrasta = game.Put(0, Real("Thrasta, Tempest's Roar"));
            var beast = game.Put(0, MockDecks.Card("Beast", "{G}", "Creature — Beast", "Trample", 9, 9));
            var walker = game.Put(1, Walker());
            game.Attack((thrasta, At(walker)), (beast, At(walker)));
            game.Engine.MoveCard(walker, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(33), "Only Thrasta goes on to the player.");

            // Twice for double strike: what is left for the second time goes to the player as well.
            var (other, fang) = (game.Put(1, Walker("Chandra")), MockDecks.Card("Fang", "{1}", "Artifact — Equipment", "Equipped creature has double strike.\nEquip {0}"));
            var sword = game.Put(0, fang);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, sword, "Equip", At(thrasta));
            game.ResolveStack();
            game.Fight(thrasta, At(other));
            game.PassAround();
            Assert.That(Offers(game), Is.EqualTo("4 Walker+3 P1 or 7 Walker"));
            game.Submit(Give(thrasta, (At(other), 4), (At(1), 3)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(33 - 3 - 7));
        }

        [Test]
        public void ThrastaCountsTheLoyaltyOfAPlaneswalkerThatIsACreature()
        {
            var game = StartToDivide();
            var (thrasta, walker) = (game.Put(0, Real("Thrasta, Tempest's Roar")), game.Put(1, Walker()));
            game.Put(1, MockDecks.Card("March", "{U}", "Enchantment", "Planeswalkers you control are 2/6 creatures in addition to their other types."));
            Assert.That((walker.IsCreature, walker.Effective.Toughness), Is.EqualTo((true, 6)), "This test needs a planeswalker that fights.");
            game.Fight(thrasta, At(walker));
            game.PassAround();
            Assert.That(Offers(game), Is.EqualTo("4 Walker+3 P1 or 7 Walker"));
            game.Submit(Give(thrasta, (At(walker), 4), (At(1), 3)));
            Assert.That((walker.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 37)));

            // It blocks what attacks it: the greater of toughness and loyalty counts.
            var second = game.Put(1, Walker("Chandra"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Fight(thrasta, At(second), second);
            game.PassAround();
            Assert.That(Offers(game), Is.EqualTo("6 Walker+1 P1 or 7 Walker"));
            game.AssertRejected(Give(thrasta, (At(second), 5), (At(1), 2)), "lethal damage");
            AddCounters(game, second, CounterType.Loyalty, 3);
            Assert.That(Offers(game), Is.EqualTo("7 Walker"));
        }

        [Test]
        public void ThrastaCostsLessForEverySpellOfTheTurnAndHasHexproofWhileItIsNew()
        {
            var game = Start();
            var thrasta = game.Put(0, Real("Thrasta, Tempest's Roar"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCCCCC");
            Assert.That(CanCast(game, 0, thrasta), Is.False, "It costs {10}{G}{G}.");
            game.Resolve(0, Hymn, "W");
            Assert.That(CanCast(game, 0, thrasta), Is.True);
            PassTo(game, 1);
            game.Cast(1, Bolt, "R", At(2));
            game.ResolveStack();
            game.Resolve(0, Hymn, "W");
            CastIt(game, 0, thrasta);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(9 - 3), "Three other spells, also those of opponents.");
            game.ResolveStack();
            Assert.That((thrasta.HasKeyword(Keyword.Hexproof), thrasta.HasKeyword(Keyword.Haste)), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(thrasta.HasKeyword(Keyword.Hexproof), Is.False);
        }

        [Test]
        public void TheTableSaysThatDamageCanGoOnToThePlayer()
        {
            var test = StartToDivide(2);
            var (thrasta, walker) = (test.Put(0, Real("Thrasta, Tempest's Roar")), test.Put(1, Walker()));
            test.Fight(thrasta, At(walker));
            var game = new TableGame(test.Engine);
            for (var i = 0; i < 2000 && game.YourDecision != DecisionType.AssignDamage && !game.IsOver; i++) game.Tick(0.1f);
            Assert.That((game.YourDecision, game.Prompt.Contains("tramples over a planeswalker"), game.Explanation.Contains("the planeswalker as much as its loyalty")), Is.EqualTo((DecisionType.AssignDamage, true, true)));
        }

        // ---------------------------------------------------------------- Enduring Angel: not dead yet

        private static CardDefinition Drain(int life) => MockDecks.Card("Drain", "{B}", "Instant", $"Target player loses {life} life.");

        [Test]
        public void EnduringAngelTurnsOverInsteadOfLettingYouDie()
        {
            var game = Start();
            var angel = game.Put(0, TwoFaced("Enduring Angel"));
            ChangeLife(game, 0, -38);
            Assert.That((game.Player(0).Life, angel.CurrentFaceIndex), Is.EqualTo((2, 0)));
            game.Put(1, MockDecks.Card("Bell", "{1}", "Enchantment", "Whenever an opponent loses life, you gain that much life."));
            game.Resolve(0, Drain(9), "B", At(0));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).HasLost, angel.CurrentFaceIndex, angel.Name, game.Player(1).Life), Is.EqualTo((3, false, 1, "Angelic Enforcer", 40)), "The life total goes up by one.");
            Assert.That((angel.Effective.Power, angel.Effective.Toughness), Is.EqualTo((3, 3)));

            // The other side does not do that again.
            game.Resolve(0, Drain(3), "B", At(0));
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void DamageAtTheSameTimeIsOneLossForEnduringAngel()
        {
            var game = Start();
            var angel = game.Put(0, TwoFaced("Enduring Angel"));
            ChangeLife(game, 0, -34);
            game.Put(1, MockDecks.Card("Bell", "{1}", "Enchantment", "Whenever an opponent loses life, you gain that much life."));
            var (one, two, three) = (game.Put(1, Creature("One", "{G}", 4, 4)), game.Put(1, MockDecks.Card("Two", "{W}", "Creature — Cat", "Lifelink", 4, 4)), game.Put(1, Creature("Three", "{G}", 4, 4)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((one, At(0)), (two, At(0)), (three, At(0)));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            Assert.That((game.Player(0).Life, game.Player(0).HasLost, angel.CurrentFaceIndex), Is.EqualTo((3, false, 1)));
            Assert.That(game.Player(1).Life, Is.EqualTo(40 + 4 + 3), "All the damage is dealt, and the life total went from 6 to 3.");
            game.Resolve(1, MockDecks.Card("Quake", "{R}", "Sorcery", "Quake deals 3 damage to each opponent."), "R");
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void EnduringAngelAlsoHelpsWhenYouPayWithYourLastLife()
        {
            var game = Start();
            var angel = game.Put(0, TwoFaced("Enduring Angel"));
            var well = game.Put(0, MockDecks.Card("Well", "{1}", "Artifact", "Pay 5 life: Draw a card."));
            ChangeLife(game, 0, -35);
            game.Use(0, well, "Draw a card");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).HasLost, angel.CurrentFaceIndex, game.Player(0).Hand.Count), Is.EqualTo((3, false, 1, 1)));

            // Life that cannot be gained stays as it is, but the creature turns over all the same.
            game = Start();
            angel = game.Put(0, TwoFaced("Enduring Angel"));
            ChangeLife(game, 0, -39);
            game.Put(1, MockDecks.Card("Curse", "{1}", "Enchantment", "Players can't gain life."));
            game.Resolve(0, Drain(1), "B", At(0));
            Assert.That((game.Player(0).Life, game.Player(0).HasLost, angel.CurrentFaceIndex), Is.EqualTo((1, false, 1)));
        }

        [Test]
        public void ACopyOfEnduringAngelOnlySavesYouWhenItHasAnotherSide()
        {
            // A card with one side cannot turn over.
            var game = Start();
            var angel = game.Put(1, TwoFaced("Enduring Angel"));
            var mirror = game.Resolve(0, Mirror, "UCCC");
            game.Say("Enduring Angel");
            Assert.That(mirror.Name, Is.EqualTo("Enduring Angel"));
            ChangeLife(game, 0, -39);
            game.Resolve(0, Drain(1), "B", At(0));
            Assert.That((game.Player(0).HasLost, game.Player(0).Life), Is.EqualTo((true, 3)));

            // A double-faced card turns over and goes on being a copy of the Angel, so it helps again.
            game = Start();
            angel = game.Put(1, TwoFaced("Enduring Angel"));
            var wolf = game.Put(0, TwoFaced("Duskwatch Recruiter"));
            game.Resolve(0, MockDecks.Card("Change", "{U}", "Sorcery", "Target creature you control becomes a copy of target creature an opponent controls."), "U", At(wolf), At(angel));
            Assert.That(wolf.Name, Is.EqualTo("Enduring Angel"));
            ChangeLife(game, 0, -39);
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Drain(5), "B", At(0));
                Assert.That((game.Player(0).HasLost, game.Player(0).Life, wolf.Name, wolf.CurrentFaceIndex), Is.EqualTo((false, 3, "Enduring Angel", 1 - i)));
            }

            // A token has both sides of what it copies.
            game = Start();
            angel = game.Put(0, TwoFaced("Enduring Angel"));
            game.Resolve(0, MockDecks.Card("Twin", "{U}", "Sorcery", "Create a token that's a copy of target creature."), "U", At(angel));
            var token = game.Named(0, "Enduring Angel").Single(c => c.IsToken);
            game.Engine.MoveCard(angel, ZoneType.Exile);
            ChangeLife(game, 0, -39);
            game.Resolve(0, Drain(5), "B", At(0));
            Assert.That((game.Player(0).HasLost, game.Player(0).Life, token.Name), Is.EqualTo((false, 3, "Angelic Enforcer")));
        }
    }
}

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
            Assert.That((goat.AttackTarget.PlayerId, Counters(goat), game.Player(0).Life), Is.EqualTo((2, 3, 41)), "Nothing triggers because of an attack.");

            // The one it attacks now may send it back.
            PassTo(game, 2);
            Assert.That((CanUse(game, 1, goat, "reselect"), CanUse(game, 2, goat, "reselect")), Is.EqualTo((false, true)));
            game.Use(2, goat, "reselect");
            game.ResolveStack();
            game.Say("Attack P1");
            Assert.That((goat.AttackTarget.PlayerId, Counters(goat)), Is.EqualTo((1, 4)));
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
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// The keywords of 701 and 702 that no other class is about, each with a real card and what its official rulings say. The sentences in quotation
    /// marks are from the rules and rulings. This file has those that bring a card back from the graveyard.
    /// </summary>
    public sealed partial class KeywordTests
    {
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "", string type = "Beast", string cost = "{G}") => MockDecks.Creature(name, cost, type, power, toughness, text);
        private static TestGame Start(int players = 4) => new TestGame(players).Main();
        private static IGameEffects Effects(TestGame game) => game.Engine;

        /// <summary>A permanent that its player has controlled since the turn before.</summary>
        private static CardInstance PutReady(TestGame game, int player, CardDefinition card)
        {
            var instance = game.Put(player, card);
            instance.SummoningSickness = false;
            return instance;
        }

        private static void Destroy(TestGame game, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            game.Notice();
        }

        private static bool CanDo(TestGame game, GameAction action) => ActionRules.GetError(game.State, action) == null;

        /// <summary>Everybody passes until it is this player's turn to act.</summary>
        private static void PassTo(TestGame game, int player)
        {
            for (var i = 0; i < 8 && game.State.PriorityPlayerId != player; i++) game.Pass();
        }

        // ---------------------------------------------------------------- Persist and undying (702.79, 702.93)

        [Test]
        public void PersistReturnsACreatureOnceUnderItsOwnersControl()
        {
            var game = Start();
            var goblin = game.Put(1, Real("Putrid Goblin"));
            game.Resolve(0, TestCards.Sorcery("Gain control of target creature."), "G", On(goblin));
            Assert.That(goblin.ControllerId, Is.EqualTo(0));
            Destroy(game, goblin);
            Assert.That(game.State.Stack.Last().ControllerId, Is.EqualTo(0), "Whoever controlled it last controls the ability.");
            game.ResolveStack();
            Assert.That((goblin.Zone, goblin.ControllerId, goblin.Power, goblin.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Battlefield, 1, 1, 1)));
            Destroy(game, goblin);
            Assert.That((game.State.Stack.Count, goblin.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
        }

        [Test]
        public void PersistWorksAgainWhenTheCountersHaveTakenEachOtherAway()
        {
            // "If a creature has +1/+1 counters and -1/-1 counters on it, state-based actions remove the same number of each ... Putrid Goblin's
            // persist ability can bring it back again if its -1/-1 counters are removed this way."
            var game = Start();
            var goblin = game.Put(0, Real("Putrid Goblin"));
            Destroy(game, goblin);
            game.ResolveStack();
            Effects(game).AddCounters(goblin.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Notice();
            Destroy(game, goblin);
            game.ResolveStack();
            Assert.That(goblin.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void PersistLooksAtTheCountersThatItDiedWith()
        {
            // "If a creature with persist that has +1/+1 counters on it receives enough -1/-1 counters to cause it to be ... put into its owner's
            // graveyard for having 0 or less toughness, persist won't trigger ... it still had -1/-1 counters on it at that point."
            var game = Start();
            var goblin = game.Put(0, Real("Putrid Goblin"));
            Effects(game).AddCounters(goblin.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(goblin.InstanceId, CounterType.MinusOneMinusOne, 3);
            game.Notice();
            Assert.That((goblin.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void PersistDoesNothingWhenTheCardIsNoLongerInTheGraveyard()
        {
            // "If a card with persist is removed from the graveyard after it dies but before the ability trigger resolves, it won't be returned to
            // the battlefield."
            var game = Start();
            var goblin = game.Put(0, Real("Putrid Goblin"));
            Destroy(game, goblin);
            game.Engine.MoveCard(goblin, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(goblin.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ATokenWithPersistIsGone()
        {
            var game = Start();
            var goblin = game.Put(0, Real("Putrid Goblin"));
            game.Resolve(0, TestCards.Sorcery("Create a token that's a copy of target creature you control."), "G", On(goblin));
            var token = game.Named(0, "Putrid Goblin").Single(c => c.IsToken);
            Destroy(game, token);
            game.ResolveStack();
            Assert.That(game.Named(0, "Putrid Goblin").Count, Is.EqualTo(1));
        }

        [Test]
        public void UndyingReturnsACreatureWithoutPlusCounters()
        {
            var game = Start();
            var (wolf, other) = (game.Put(0, Real("Young Wolf")), game.Put(0, Real("Young Wolf")));
            Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 1);
            Destroy(game, wolf, other);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That((wolf.Zone, wolf.Power, wolf.GetCounters(CounterType.PlusOnePlusOne), other.Zone), Is.EqualTo((ZoneType.Battlefield, 2, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void ACreatureWithUndyingAndAMinusCounterComesBack()
        {
            var game = Start();
            var wolf = game.Put(0, Real("Young Wolf"));
            Effects(game).AddCounters(wolf.InstanceId, CounterType.MinusOneMinusOne, 1);
            game.Notice();
            game.ResolveStack();
            Assert.That((wolf.Zone, wolf.Power), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        // ---------------------------------------------------------------- Unearth (702.84)

        [Test]
        public void UnearthBringsBackForOneTurn()
        {
            var game = Start();
            var gatekeeper = game.Put(0, Real("Molten Gatekeeper"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.Use(0, gatekeeper, "Unearth");
            Assert.That(gatekeeper.Zone, Is.EqualTo(ZoneType.Graveyard), "The card itself is not put on the stack.");
            game.ResolveStack();
            Assert.That((gatekeeper.Zone, gatekeeper.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Attack((gatekeeper, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(gatekeeper.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void UnearthIsOnlyForYourMainPhase()
        {
            var game = Start();
            var gatekeeper = game.Put(0, Real("Molten Gatekeeper"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.Cast(0, TestCards.Instant("You gain 1 life."), "G");
            Assert.That(CanDo(game, new ActivateAbility(0, gatekeeper.InstanceId, 0)), Is.False);
            game.ResolveStack();
            Assert.That(CanDo(game, new ActivateAbility(0, gatekeeper.InstanceId, 0)), Is.True);
        }

        [Test]
        public void WhatWasUnearthedIsExiledInsteadOfGoingAnywhereElse()
        {
            // "If a permanent returned to the battlefield with unearth would leave the battlefield for any reason, it's exiled instead".
            foreach (var zone in new[] { ZoneType.Hand, ZoneType.Graveyard, ZoneType.Library })
            {
                var game = Start();
                var gatekeeper = Unearth(game);
                Effects(game).MoveCards(new[] { gatekeeper.InstanceId }, zone);
                Assert.That(gatekeeper.Zone, Is.EqualTo(ZoneType.Exile), zone.ToString());
            }
        }

        [Test]
        public void WhatWasUnearthedStaysWhenTheAbilityIsCountered()
        {
            // "If the ability is countered, the permanent will stay on the battlefield and the delayed triggered ability won't trigger again. However,
            // the replacement effect will still exile the permanent if it eventually leaves the battlefield."
            var game = Start();
            var gatekeeper = Unearth(game);
            game.AdvanceTo(TurnStep.EndStep);
            var ability = game.State.Stack.Single();
            game.Resolve(0, TestCards.Instant("Counter target triggered ability."), "G", GameTarget.Ability(ability.Id));
            game.ResolveStack();
            game.Main(1);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((gatekeeper.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 0)));
            Destroy(game, gatekeeper);
            Assert.That(gatekeeper.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void WhatIsExiledAndReturnedAfterUnearthIsNew()
        {
            // "If that spell or ability later returns the card to the battlefield ..., the permanent card will return to the battlefield as a new
            // object with no relation to its previous existence."
            var game = Start();
            var gatekeeper = Unearth(game);
            game.Resolve(0, TestCards.Instant("Exile target creature you control, then return it to the battlefield under its owner's control."), "G", On(gatekeeper));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((gatekeeper.Zone, gatekeeper.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void UnearthDoesNothingForACardThatIsGone()
        {
            var game = Start();
            var gatekeeper = game.Put(0, Real("Molten Gatekeeper"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.Use(0, gatekeeper, "Unearth");
            game.Engine.MoveCard(gatekeeper, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(gatekeeper.Zone, Is.EqualTo(ZoneType.Exile));
        }

        private static CardInstance Unearth(TestGame game)
        {
            var gatekeeper = game.Put(0, Real("Molten Gatekeeper"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.Use(0, gatekeeper, "Unearth");
            game.ResolveStack();
            return gatekeeper;
        }

        // ---------------------------------------------------------------- Embalm and eternalize (702.128, 702.129)

        [Test]
        public void AnEmbalmedPriestIsAWhiteZombieWithoutAManaCost()
        {
            // "If Anointer Priest is a token, most likely because it's embalmed, it will cause its own ability to trigger when it enters the battlefield."
            var game = Start();
            var priest = game.Put(0, Real("Anointer Priest"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCW");
            game.Use(0, priest, "Embalm");
            Assert.That(priest.Zone, Is.EqualTo(ZoneType.Exile), "\"Once you've activated an embalm ability, the card is immediately exiled.\"");
            game.ResolveStack();
            var token = game.Named(0, "Anointer Priest").Single();
            Assert.That((token.IsToken, token.Effective.HasType("Zombie"), token.Effective.HasType("Cleric"), token.ManaValue, token.Power, token.Toughness), Is.EqualTo((true, true, true, 0, 1, 3)));
            Assert.That((string.Join("", token.Effective.Colors), game.Player(0).Life), Is.EqualTo(("W", 41)));
        }

        [Test]
        public void AnEternalizedPouncerIsBlackAndLarge()
        {
            // "The token is a Zombie in addition to its other types and is black instead of its other colors. Its base power and toughness are 4/4."
            var game = Start();
            var pouncer = game.Put(0, Real("Adorned Pouncer"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCWW");
            game.Use(0, pouncer, "Eternalize");
            game.ResolveStack();
            var token = game.Named(0, "Adorned Pouncer").Single();
            Assert.That((token.Power, token.Toughness, string.Join("", token.Effective.Colors), token.HasKeyword(Keyword.DoubleStrike), token.Effective.HasType("Zombie"), token.Effective.HasType("Cat")),
                Is.EqualTo((4, 4, "B", true, true, true)));
            Assert.That((pouncer.Zone, token.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Exile, false)));
        }

        [Test]
        public void EmbalmIsOnlyForYourMainPhase()
        {
            var game = Start();
            var priest = game.Put(0, Real("Anointer Priest"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "CCCW");
            Assert.That(CanDo(game, new ActivateAbility(0, priest.InstanceId, 0)), Is.False);
        }

        // ---------------------------------------------------------------- Modular (702.43)

        [Test]
        public void ModularGivesItsCountersToAnotherArtifactCreature()
        {
            var game = Start();
            var reclaimer = game.Resolve(0, Real("Arcbound Reclaimer"), "CCCC");
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            Assert.That((reclaimer.Power, reclaimer.Toughness), Is.EqualTo((2, 2)));
            Effects(game).AddCounters(reclaimer.InstanceId, CounterType.PlusOnePlusOne, 1);
            Destroy(game, reclaimer);
            if (game.State.PendingChoice?.Type == ChoiceType.Target) game.Choose(ChoiceType.Target, "Golem");
            game.ResolveStack("Yes");
            Assert.That(golem.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(3));
        }

        [Test]
        public void ModularCountsWhatWasThereWithMinusCounters()
        {
            // "If this creature gets enough -1/-1 counters put on it to cause its toughness to be 0 or less ..., modular will put a number of +1/+1
            // counters on the target artifact creature equal to the number of +1/+1 counters on this creature before it left the battlefield."
            var game = Start();
            var reclaimer = game.Resolve(0, Real("Arcbound Reclaimer"), "CCCC");
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            Effects(game).AddCounters(reclaimer.InstanceId, CounterType.MinusOneMinusOne, 2);
            game.Notice();
            if (game.State.PendingChoice?.Type == ChoiceType.Target) game.Choose(ChoiceType.Target, "Golem");
            game.ResolveStack("Yes");
            Assert.That(golem.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Compleated (702.150)

        [TestCase("BB", 0, 40, 6)]
        [TestCase("BB", 1, 38, 4)]
        [TestCase("B", 0, 38, 4)]
        public void CompleatedCostsTwoLoyaltyForEachSymbolPaidWithLife(string black, int answer, int life, int loyalty)
        {
            var game = Start();
            var vraska = game.Put(0, Real("Vraska, Betrayal's Sting"), ZoneType.Hand);
            game.GiveMana(0, "CCCC" + black);
            game.Submit(new CastSpell(0, vraska.InstanceId));
            if (game.State.PendingChoice != null) game.Choose(answer); // "Pay all of it with mana" or "Pay 2 life for 1 symbol".
            game.ResolveStack();
            Assert.That((game.Player(0).Life, vraska.Loyalty, vraska.ManaValue), Is.EqualTo((life, loyalty, 6)), "\"A Phyrexian mana symbol contributes 1 toward the mana value of a card, even if life is paid for it.\"");
        }
    }
}

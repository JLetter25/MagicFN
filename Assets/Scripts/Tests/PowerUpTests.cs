using System;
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
    /// <summary>
    /// "Power-up — [Cost]: [Effect]" means "[Cost]: [Effect]. If this permanent entered this turn, this ability's cost is reduced by this permanent's mana cost. Activate this ability only
    /// once." (702.193a). Also what happens in "that turn", after an effect that gives an extra one.
    /// </summary>
    public sealed class PowerUpTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string cost, string type, int power = 2, int toughness = 2, string text = "") => MockDecks.Creature(type.Split(' ').Last(), cost, type, power, toughness, text);
        private static string Sizes(params CardInstance[] cards) => string.Join(" ", cards.Select(c => $"{c.Power}/{c.Toughness}"));
        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        /// <summary>Lets a permanent enter without being cast, so that the test does not need mana for it.</summary>
        private static CardInstance Enter(TestGame game, CardDefinition card, int player = 0)
        {
            var instance = game.Put(player, card, ZoneType.Graveyard);
            game.Engine.Run(() =>
            {
                foreach (var _ in ((IGameEffects)game.Engine).PutOntoBattlefield(instance.InstanceId, player, false)) { }
                game.State.Decision = DecisionType.None;
            });
            return instance;
        }

        /// <summary>The next turn of the first player, without anything that happens in between.</summary>
        private static void NextTurn(TestGame game)
        {
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
        }

        private static ActivateAbility PowerUp(CardInstance card, int? x = null, int player = 0, params GameTarget[] targets) =>
            new ActivateAbility(player, card.InstanceId, card.Effective.Activated.ToList().FindIndex(a => a.IsPowerUp), targets, x: x);

        private static bool CanUse(TestGame game, CardInstance card, string mana, int? x = null, int player = 0)
        {
            game.Player(player).ManaPool.Clear();
            game.GiveMana(player, mana);
            var error = ActionRules.GetError(game.State, PowerUp(card, x, player));
            game.Player(player).ManaPool.Clear();
            return error == null;
        }

        /// <summary>The ability can be paid with this mana, but not when any one of it is missing.</summary>
        private static void AssertCosts(TestGame game, CardInstance card, string mana, int? x = null)
        {
            Assert.That(CanUse(game, card, mana, x), Is.True, $"{card.Name} for {mana}");
            for (var i = 0; i < mana.Length; i++) Assert.That(CanUse(game, card, mana.Remove(i, 1), x), Is.False, $"{card.Name} for {mana.Remove(i, 1)}");
        }

        private static void Pay(TestGame game, CardInstance card, string mana, params GameTarget[] targets)
        {
            game.GiveMana(0, mana);
            game.Submit(PowerUp(card, targets: targets));
            game.ResolveStack();
        }

        // ---------------------------------------------------------------- The cost

        [TestCase("Human Torch, Johnny Storm", "CCCC", "RCCCCCC")]
        [TestCase("Ultron Drone", "CCC", "CCCCCC")]
        [TestCase("Quicksilver, Brash Blur", "CCCC", "RCCCC")]
        [TestCase("Thanos, the Mad Titan", "CUG", "CWUBRG")]
        [TestCase("Kang the Conqueror", "UCCC", "UUUCCCCC")]
        [TestCase("Wonder Man, Hollywood Hero", "CC", "RRCCCCC")]
        [TestCase("Hulk, Gamma Goliath", "CCC", "RGCCCCCC")]
        public void ItCostsLessInTheTurnInWhichThePermanentEntered(string name, string first, string later)
        {
            var game = EmptyHands();
            var card = Enter(game, Real(name));
            game.ResolveStack();
            AssertCosts(game, card, first);
            NextTurn(game);
            AssertCosts(game, card, later);
        }

        [Test]
        public void HybridManaIsTakenOffByEitherHalf()
        {
            // 118.7e: a cost that is reduced by a hybrid symbol is reduced by one of its halves, as its player chooses.
            var game = EmptyHands();
            var abomination = Enter(game, Real("Abomination, Terrifying Titan"));
            // {5}{R/G}{R/G} less {3}{R/G}
            AssertCosts(game, abomination, "CCR");
            AssertCosts(game, abomination, "CCG");
            Assert.That(CanUse(game, abomination, "CCC"), Is.False);
            var brawn = Enter(game, Real("Brawn, Amadeus Cho"));
            game.ResolveStack();
            AssertCosts(game, brawn, "CCC");
            var hulk = Enter(game, Real("She-Hulk, Attorney-at-Law"));
            AssertCosts(game, hulk, "CCCC");
            NextTurn(game);
            AssertCosts(game, abomination, "CCCCCRG");
            AssertCosts(game, brawn, "CCCCU");
            AssertCosts(game, brawn, "CCCCG");
            AssertCosts(game, hulk, "CCCCCCW");
        }

        [Test]
        public void ColorsThatAreNotInTheCostTakeOffGenericMana()
        {
            // 118.7c: "If a cost is reduced by an amount of colored mana, but the cost doesn't require that much mana of that color, the cost is reduced by that amount of generic mana."
            var game = EmptyHands();
            var card = Enter(game, MockDecks.Creature("Mage", "{1}{U}{B}", "Creature — Human", 2, 2, "Power-up — {4}{U}: Put a +1/+1 counter on this creature."));
            AssertCosts(game, card, "CC");
        }

        [Test]
        public void ACopyTakesOffTheManaCostThatItHasCopied()
        {
            var game = EmptyHands();
            game.Put(1, Real("Human Torch, Johnny Storm"));
            var clone = game.Resolve(0, MockDecks.Creature("Clone", "{3}{U}", "Creature — Shapeshifter", 0, 0, "You may have this creature enter as a copy of any creature on the battlefield."), "UCCC");
            game.Say("Human Torch");
            game.ResolveStack();
            Assert.That(clone.Name, Is.EqualTo("Human Torch, Johnny Storm"));
            AssertCosts(game, clone, "CCCC");

            // A token that is no copy of a card has no mana cost.
            game = EmptyHands();
            game.Resolve(0, Sorcery("Create a 1/1 red Hero creature token with \"Power-up — {2}{R}: Put a +1/+1 counter on this creature.\""), "G");
            AssertCosts(game, game.Named(0, "Hero").Single(), "RCC");
        }

        [Test]
        public void SomethingThatPhasesInHasNotEntered()
        {
            var game = EmptyHands();
            var torch = game.Put(0, Real("Human Torch, Johnny Storm"));
            ((IGameEffects)game.Engine).PhaseOut(new[] { torch.InstanceId });
            Assert.That(torch.Zone, Is.EqualTo(ZoneType.PhasedOut));
            NextTurn(game);
            Assert.That(torch.Zone, Is.EqualTo(ZoneType.Battlefield));
            AssertCosts(game, torch, "RCCCCCC");
        }

        [Test]
        public void StaturePaysForHerSize()
        {
            var game = EmptyHands();
            var stature = Enter(game, Real("Stature, Size Shifter"));
            // {X}{U}{U} less {U}
            AssertCosts(game, stature, "UCCC", x: 3);
            Assert.That(CanUse(game, stature, "UCCC", x: 4), Is.False);
            game.GiveMana(0, "UCCC");
            game.Submit(PowerUp(stature, x: 3));
            game.ResolveStack();
            Assert.That(Sizes(stature), Is.EqualTo("4/4"));
        }

        // ---------------------------------------------------------------- Only once

        [Test]
        public void EveryAbilityWorksOnlyOnce()
        {
            var game = EmptyHands();
            var torch = Enter(game, Real("Human Torch, Johnny Storm"));
            Pay(game, torch, "CCCC");
            Assert.That((Sizes(torch), CanUse(game, torch, "RRCCCCCCCC")), Is.EqualTo(("5/5", false)));
            NextTurn(game);
            Assert.That(CanUse(game, torch, "RRCCCCCCCC"), Is.False, "It never works again.");

            // It is a new object after it has left, and knows nothing of that (400.7).
            game.Engine.MoveCard(torch, ZoneType.Exile);
            torch = Enter(game, Real("Human Torch, Johnny Storm"));
            AssertCosts(game, torch, "CCCC");
        }

        [Test]
        public void ItCountsAlsoWhenTheAbilityWasCounteredOrAnotherPlayerUsedIt()
        {
            var game = EmptyHands();
            var torch = Enter(game, Real("Human Torch, Johnny Storm"));
            game.GiveMana(0, "CCCC");
            game.Submit(PowerUp(torch));
            var ability = game.State.Stack.Single();
            PassTo(game, 1);
            game.Resolve(1, Instant("Counter target activated ability."), "G", GameTarget.Ability(ability.Id));
            game.ResolveStack();
            Assert.That((Sizes(torch), CanUse(game, torch, "RCCCCCC")), Is.EqualTo(("2/2", false)));

            PassTo(game, 1);
            game.Resolve(1, Instant("Gain control of target creature until end of turn."), "G", On(torch));
            PassTo(game, 1);
            Assert.That((torch.ControllerId, CanUse(game, torch, "RCCCCCC", player: 1)), Is.EqualTo((1, false)), "It is still the same creature.");
        }

        [Test]
        public void WonderManLetsEachOfThemWorkTwice()
        {
            var game = EmptyHands();
            var (wonder, torch, theirs) = (Enter(game, Real("Wonder Man, Hollywood Hero")), Enter(game, Real("Human Torch, Johnny Storm")), Enter(game, Real("Quicksilver, Brash Blur"), 1));
            Pay(game, torch, "CCCC");
            Pay(game, torch, "CCCC");
            Assert.That((Sizes(torch), CanUse(game, torch, "RCCCCCC")), Is.EqualTo(("8/8", false)));
            Pay(game, wonder, "CC");
            Pay(game, wonder, "CC");
            Assert.That((Sizes(wonder), CanUse(game, wonder, "RRCCCCC")), Is.EqualTo(("8/8", false)));
            PassTo(game, 1);
            game.GiveMana(1, "CCCC");
            game.Submit(PowerUp(theirs, player: 1));
            game.ResolveStack();
            PassTo(game, 1);
            Assert.That(CanUse(game, theirs, "RCCCC", player: 1), Is.False, "Only your own permanents.");
        }

        [Test]
        public void WithoutWonderManTheSecondTimeIsGone()
        {
            var game = EmptyHands();
            var (wonder, torch, quicksilver) = (game.Put(0, Real("Wonder Man, Hollywood Hero")), Enter(game, Real("Human Torch, Johnny Storm")), Enter(game, Real("Quicksilver, Brash Blur")));
            Pay(game, torch, "CCCC");
            Assert.That(CanUse(game, torch, "CCCC"), Is.True);
            game.Engine.MoveCard(wonder, ZoneType.Graveyard);
            Assert.That((CanUse(game, torch, "CCCC"), CanUse(game, quicksilver, "CCCC")), Is.EqualTo((false, true)));
        }

        // ---------------------------------------------------------------- Cards about power-up abilities

        [Test]
        public void HulkHelpsTheOthers()
        {
            var game = EmptyHands();
            var (hulk, torch, quicksilver, theirs) = (game.Put(0, Real("Hulk, Gamma Goliath")), game.Put(0, Real("Human Torch, Johnny Storm")), Enter(game, Real("Quicksilver, Brash Blur")), game.Put(1, Real("Human Torch, Johnny Storm")));
            AssertCosts(game, torch, "RCCC");
            AssertCosts(game, hulk, "RGCCCCCC");
            // {4}{R} less {R} and {3}
            AssertCosts(game, quicksilver, "C");
            PassTo(game, 1);
            Assert.That((CanUse(game, theirs, "RCCC", player: 1), CanUse(game, theirs, "RCCCCCC", player: 1)), Is.EqualTo((false, true)));
        }

        [Test]
        public void HulkTakesOnlyGenericManaOff()
        {
            // {C}{W}{U}{B}{R}{G} has no generic mana.
            var game = EmptyHands();
            game.Put(0, Real("Hulk, Gamma Goliath"));
            AssertCosts(game, game.Put(0, Real("Thanos, the Mad Titan")), "CWUBRG");
        }

        [Test]
        public void AdvancingTheSpiritMakesTheFirstOneFree()
        {
            var game = EmptyHands();
            game.Resolve(0, Real("Advancing the Spirit"), "GCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            var (torch, quicksilver) = (game.Put(0, Real("Human Torch, Johnny Storm")), game.Put(0, Real("Quicksilver, Brash Blur")));
            Assert.That((CanUse(game, torch, ""), CanUse(game, quicksilver, "")), Is.EqualTo((true, true)));
            game.Submit(PowerUp(torch));
            game.ResolveStack();
            Assert.That((Sizes(torch), CanUse(game, quicksilver, ""), CanUse(game, quicksilver, "RCCCC")), Is.EqualTo(("5/5", false, true)));

            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            Assert.That(CanUse(game, quicksilver, ""), Is.False, "Only during your own turns.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, quicksilver, ""), Is.True);
        }

        [Test]
        public void AdvancingTheSpiritCountsWhatWasPaidBefore()
        {
            var game = EmptyHands();
            var (torch, quicksilver) = (game.Put(0, Real("Human Torch, Johnny Storm")), game.Put(0, Real("Quicksilver, Brash Blur")));
            Pay(game, torch, "RCCCCCC");
            game.Put(0, Real("Advancing the Spirit"));
            Assert.That(CanUse(game, quicksilver, ""), Is.False, "It would not be the first one of this turn.");
        }

        [Test]
        public void QuinjetTechnicianPaysOnlyForPowerUps()
        {
            var game = EmptyHands();
            var (technician, torch, bear) = (game.Put(0, Real("Quinjet Technician")), Enter(game, Real("Human Torch, Johnny Storm")), InHand(game, Creature("{R}", "Bear")));
            game.Submit(new TapForMana(0, technician.InstanceId, 1));
            Assert.That((game.Player(0).ManaPool.Total, ActionRules.GetError(game.State, new CastSpell(0, bear.InstanceId)) == null), Is.EqualTo((2, false)));
            game.GiveMana(0, "CC");
            game.Submit(PowerUp(torch));
            game.ResolveStack();
            Assert.That((Sizes(torch), game.Player(0).ManaPool.Total), Is.EqualTo(("5/5", 0)));

            technician.IsTapped = false;
            game.Submit(new TapForMana(0, technician.InstanceId, 0));
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, bear.InstanceId)), Is.Null);
        }

        [Test]
        public void QuinjetTechnicianIsTappedForPowerUpsByItself()
        {
            var game = EmptyHands();
            var (technician, quicksilver) = (game.Put(0, Real("Quinjet Technician")), Enter(game, Real("Quicksilver, Brash Blur")));
            game.GiveMana(0, "CC");
            var powerUp = PowerUp(quicksilver);
            powerUp.TapsForMana = true;
            game.Submit(powerUp);
            game.ResolveStack();
            Assert.That((technician.IsTapped, Sizes(quicksilver), quicksilver.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, "2/2", true)));
        }

        [Test]
        public void MarvelBoyGrowsWithEveryPowerUp()
        {
            var game = EmptyHands();
            var (boy, torch) = (game.Put(0, Real("Marvel Boy, Noh-Varr")), game.Put(0, Real("Human Torch, Johnny Storm")));
            game.GiveMana(0, "RCCCCCC");
            game.Submit(PowerUp(torch));
            game.PassAround();
            Assert.That((Sizes(boy), Sizes(torch)), Is.EqualTo(("2/2", "2/2")), "The trigger resolves first.");
            game.ResolveStack();
            Enter(game, Bear);
            game.ResolveStack();
            Enter(game, Bear, 1);
            game.ResolveStack();
            Assert.That((Sizes(boy), Sizes(torch)), Is.EqualTo(("3/3", "5/5")));
        }

        // ---------------------------------------------------------------- What some of them do

        [Test]
        public void ThanosChoosesOddOrEven()
        {
            foreach (var isOdd in new[] { true, false })
            {
                var game = EmptyHands();
                var thanos = Enter(game, Real("Thanos, the Mad Titan"));
                // 0, 1, 2 and 3. Thanos has 3 himself.
                var others = new[] { game.Put(0, Creature("", "Rat")), game.Put(1, Creature("{G}", "Elf")), game.Put(0, Creature("{1}{G}", "Bear")), game.Put(1, Creature("{2}{G}", "Wolf")) };
                game.GiveMana(0, "CUG");
                game.Submit(PowerUp(thanos));
                game.ResolveStack(isOdd ? "Odd" : "Even");
                Assert.That(string.Join(" ", others.Select(c => c.Zone == ZoneType.Battlefield)), Is.EqualTo(isOdd ? "True False True False" : "False True False True"));
                Assert.That(Sizes(thanos), Is.EqualTo("6/6"));
            }
        }

        [Test]
        public void AbominationFightsOrDoesNot()
        {
            var game = EmptyHands();
            var (abomination, victim) = (Enter(game, Real("Abomination, Terrifying Titan")), game.Put(1, Creature("{G}", "Ogre", 3, 5)));
            Pay(game, abomination, "CCG", On(victim));
            Assert.That((Sizes(abomination), abomination.DamageMarked, victim.Zone), Is.EqualTo(("5/5", 3, ZoneType.Graveyard)));

            game = EmptyHands();
            abomination = Enter(game, Real("Abomination, Terrifying Titan"));
            game.GiveMana(0, "CCG");
            game.Submit(PowerUp(abomination));
            game.ResolveStack();
            Assert.That((Sizes(abomination), abomination.DamageMarked), Is.EqualTo(("5/5", 0)));
        }

        [Test]
        public void SheHulkDoublesTheCounters()
        {
            var game = EmptyHands();
            var (hulk, bear, theirs) = (Enter(game, Real("She-Hulk, Attorney-at-Law")), game.Put(0, Bear), game.Put(1, Bear));
            foreach (var card in new[] { bear, theirs }) ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "+1/+1", 2);
            Pay(game, hulk, "CCCC");
            Assert.That(Sizes(hulk, bear, theirs), Is.EqualTo("5/5 6/6 4/4"));
        }

        [Test]
        public void DonaldBlakeBecomesSomebodyElse()
        {
            var game = EmptyHands();
            var blake = Enter(game, Real("Donald Blake, Guise of Thor"));
            // {4}{W}{W} less {1}{W}
            AssertCosts(game, blake, "WCCC");
            Pay(game, blake, "WCCC");
            Assert.That((Sizes(blake), blake.HasKeyword(Keyword.Flying), blake.HasKeyword(Keyword.Lifelink)), Is.EqualTo(("3/5", true, true)));
            Assert.That(string.Join(" ", new[] { "God", "Warrior", "Hero", "Human", "Doctor", "Legendary", "Creature" }.Select(blake.Effective.HasType)), Is.EqualTo("True True True False False True True"));
            NextTurn(game);
            Assert.That((blake.Effective.HasType("God"), blake.Effective.HasType("Doctor")), Is.EqualTo((true, false)), "It stays that way.");
        }

        [Test]
        public void ImADoctorNotAWarrior()
        {
            var game = EmptyHands();
            var warrior = game.Put(0, Creature("{G}", "Human Warrior"));
            warrior.IsTapped = true;
            game.Resolve(0, Real("I'm a Doctor, Not a . . ."), "G", On(warrior));
            Assert.That((Sizes(warrior), warrior.IsTapped), Is.EqualTo(("4/4", false)));
            Assert.That(string.Join(" ", new[] { "Doctor", "Human", "Warrior", "Creature" }.Select(warrior.Effective.HasType)), Is.EqualTo("True False False True"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((Sizes(warrior), warrior.Effective.HasType("Warrior"), warrior.Effective.HasType("Doctor")), Is.EqualTo(("3/3", true, false)));
        }

        [Test]
        public void NickFuryFindsSomebodyWithTwoFaces()
        {
            var game = EmptyHands();
            var fury = Enter(game, Real("Nick Fury, Agent of S.H.I.E.L.D."));
            var hero = game.PutOnTop(0, TwoFaced("transform", Creature("{1}", "Human Hero", 1, 1), Creature("", "Gamma Hero", 5, 5)));
            var plain = game.PutOnTop(0, Creature("{1}", "Elf Hero", 2, 2));
            AssertCosts(game, fury, "UBRG");
            game.GiveMana(0, "UBRG");
            game.Submit(PowerUp(fury));
            game.ResolveStack();
            game.Say("Hero");
            Assert.That(plain.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.State.PendingChoice, Is.Null, "A card with one face cannot transform.");
            Assert.That((Sizes(fury), hero.Zone), Is.EqualTo(("4/3", ZoneType.Library)));

            game = EmptyHands();
            fury = Enter(game, Real("Nick Fury, Agent of S.H.I.E.L.D."));
            hero = game.PutOnTop(0, TwoFaced("transform", Creature("{1}", "Human Hero", 1, 1), Creature("", "Gamma Hero", 5, 5)));
            game.GiveMana(0, "UBRG");
            game.Submit(PowerUp(fury));
            game.ResolveStack();
            game.Say("Hero", "Yes");
            Assert.That((hero.Zone, Sizes(hero)), Is.EqualTo((ZoneType.Battlefield, "5/5")));
        }

        [Test]
        public void LokiCopiesWhatIsSmallEnough()
        {
            var game = EmptyHands();
            var loki = game.Put(0, Real("Loki Laufeyson"));
            var large = Sorcery("You gain 1 life.", "{2}{G}");
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, loki.InstanceId, 0));
            game.ResolveStack();
            // His power is 2.
            game.Cast(0, large, "GCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.Cast(0, LightningBolt, "R", GameTarget.Player(1));
            game.ResolveStack();
            while (game.State.PendingChoice != null) { game.Choose(0); game.ResolveStack(); }
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            game.Cast(0, LightningBolt, "R", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(31), "Only the next one.");
        }

        [Test]
        public void LokiIsMeasuredAsTheSpellIsCast()
        {
            foreach (var grows in new[] { false, true })
            {
                var game = EmptyHands();
                var loki = Enter(game, Real("Loki Laufeyson"));
                loki.SummoningSickness = false;
                game.GiveMana(0, "C");
                game.Submit(new ActivateAbility(0, loki.InstanceId, 0));
                game.ResolveStack();
                // {4}{R} less {1}{R}
                if (grows) Pay(game, loki, "CCC");
                game.Cast(0, Sorcery("You gain 1 life.", "{2}{G}"), "GCC");
                game.ResolveStack();
                Assert.That(game.Player(0).Life, Is.EqualTo(grows ? 42 : 41));
            }
        }

        // ---------------------------------------------------------------- "That turn"

        /// <summary>The players of the next turns, after what the first player has done in the current one.</summary>
        private static string FindTurns(TestGame game, int count)
        {
            var players = new List<string>();
            var last = game.State.TurnNumber;
            for (var i = 0; i < count; i++)
            {
                while (game.State.TurnNumber == last)
                {
                    if (game.State.PendingChoice != null) game.Choose(0);
                    else if (game.State.Decision == DecisionType.DeclareAttackers) game.Submit(new DeclareAttackers(game.State.ActivePlayerId));
                    else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                    else game.Pass();
                }
                last = game.State.TurnNumber;
                players.Add("P" + game.State.ActivePlayerId);
            }
            return string.Join(" ", players);
        }

        [Test]
        public void KangAllowsNoPowerUpInTheTurnThatHeGives()
        {
            var game = EmptyHands();
            var (kang, torch) = (Enter(game, Real("Kang the Conqueror")), game.Put(0, Real("Human Torch, Johnny Storm")));
            Pay(game, kang, "UCCC");
            Assert.That((Sizes(kang), CanUse(game, torch, "RCCCCCC")), Is.EqualTo(("5/6", true)), "Not yet.");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            Assert.That(CanUse(game, torch, "RCCCCCC"), Is.False);
            game.AssertRejected(PowerUp(torch), "");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P1"));
            PassTo(game, 0);
            Assert.That(CanUse(game, torch, "RCCCCCC"), Is.True);
        }

        [Test]
        public void KangsTurnIsThatOneAndNoOther()
        {
            // The extra turn that was created last is taken first.
            var game = EmptyHands();
            var (kang, torch) = (Enter(game, Real("Kang the Conqueror")), game.Put(0, Real("Human Torch, Johnny Storm")));
            Pay(game, kang, "UCCC");
            game.Resolve(0, Sorcery("Take an extra turn after this one."), "G");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, torch, "RCCCCCC"), Is.True, "This is the turn of the sorcery.");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, torch, "RCCCCCC"), Is.False, "This is the one that Kang gave.");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P1"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AlchemistsGambitLosesUnlessItIsCleaved(bool isCleaved)
        {
            var game = EmptyHands(3);
            var gambit = InHand(game, Real("Alchemist's Gambit"));
            game.GiveMana(0, isCleaved ? "UURCCCC" : "RRC");
            game.Submit(new CastSpell(0, gambit.InstanceId, isCleaved ? gambit.PlayableFaces.Last() : 0));
            game.ResolveStack();
            Assert.That(gambit.Zone, Is.EqualTo(ZoneType.Exile));

            var fog = Instant("Prevent all damage that would be dealt to target player this turn.");
            game.Resolve(0, fog, "G", GameTarget.Player(1));
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "Damage is prevented in the turn before.");

            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, fog, "G", GameTarget.Player(1));
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).HasLost, Is.EqualTo(!isCleaved));
        }

        [TestCase("Last Chance")]
        [TestCase("Final Fortune")]
        public void TheEndOfThatTurnIsTheEnd(string name)
        {
            var game = EmptyHands(3);
            game.Resolve(0, Real(name), "RR");
            game.Resolve(0, Sorcery("Take an extra turn after this one."), "G");
            Assert.That(FindTurns(game, 2), Is.EqualTo("P0 P0"), "The end step of the first extra turn, which came from the sorcery, changes nothing.");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.Player(0).HasLost, Is.False);
            game.ResolveStack();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void FinalFortuneInTheTurnOfAnotherPlayer()
        {
            var game = EmptyHands(3);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.Resolve(0, Real("Final Fortune"), "RR");
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            Assert.That(game.Player(0).HasLost, Is.False);
            Assert.That(FindTurns(game, 1), Is.EqualTo("P2"));
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void ASkippedTurnHasNoEnd()
        {
            // "If you end up skipping the extra turn that is gained, you do not lose the game."
            var game = EmptyHands();
            game.Put(1, Real("Stranglehold"));
            game.Resolve(0, Real("Last Chance"), "RR");
            Assert.That(FindTurns(game, 3), Is.EqualTo("P1 P0 P1"));
            Assert.That(game.Player(0).HasLost, Is.False);
        }

        [Test]
        public void SavorTheMomentLeavesEverythingTapped()
        {
            var game = EmptyHands();
            var land = game.Put(0, Forest);
            game.Resolve(0, Real("Savor the Moment"), "UUC");
            game.Resolve(0, Sorcery("Take an extra turn after this one."), "G");
            land.IsTapped = true;
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(land.IsTapped, Is.False, "The turn of the sorcery is a normal one.");
            land.IsTapped = true;
            Assert.That(FindTurns(game, 1), Is.EqualTo("P0"));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(land.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(land.IsTapped, Is.False);
        }
    }
}

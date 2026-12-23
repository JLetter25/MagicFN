using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Triggered, activated and loyalty abilities, targets, and turns.</summary>
    public sealed class TriggerTests
    {
        private static CardDefinition Creature(int power, int toughness, string text = "") =>
            MockDecks.Creature($"{power}/{toughness} {text}", "{G}", "Beast", power, toughness, text);

        // ---------------------------------------------------------------- What triggers

        private static IEnumerable<TestCaseData> Triggers()
        {
            TestCaseData Case(string when, Action<TestGame, CardInstance> cause) => new TestCaseData(when, cause).SetName("{m}(\"" + when + "\")");

            yield return Case("When this creature enters", (g, c) => g.Resolve(0, c.Definition, "G"));
            yield return Case("Whenever another creature you control enters", (g, c) => g.Resolve(0, TestGame.Bear, "GG"));
            yield return Case("Whenever a land you control enters", (g, c) => g.Submit(new PlayLand(0, g.Player(0).Hand.First().InstanceId)));
            yield return Case("When this creature leaves the battlefield", (g, c) => g.Resolve(0, TestCards.Instant("Return target creature to its owner's hand."), "G", TestGame.On(c)));
            yield return Case("When this creature dies", (g, c) => g.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(c)));
            yield return Case("Whenever you cast a spell", (g, c) => g.Cast(0, TestGame.Bear, "GG"));
            yield return Case("Whenever an opponent casts a spell", (g, c) =>
            {
                g.Pass();
                g.Cast(1, TestCards.LightningBolt, "R", GameTarget.Player(2));
            });
            yield return Case("Whenever this creature attacks", (g, c) => g.Attack((c, GameTarget.Player(1))));
            yield return Case("Whenever you attack", (g, c) => g.Attack((c, GameTarget.Player(1))));
            yield return Case("Whenever this creature becomes blocked", (g, c) => g.Fight(c, GameTarget.Player(1), g.Put(1, TestGame.Bear)));
            yield return Case("Whenever this creature deals combat damage to a player", (g, c) =>
            {
                g.Fight(c, GameTarget.Player(1));
                g.PassAround();
            });
            yield return Case("At the beginning of your upkeep", (g, c) => g.AdvanceTo(TurnStep.Upkeep, 0));
            yield return Case("At the beginning of your draw step", (g, c) => g.AdvanceTo(TurnStep.Draw, 0));
            yield return Case("At the beginning of your end step", (g, c) => g.AdvanceTo(TurnStep.EndStep));
            yield return Case("Whenever you lose life", (g, c) => g.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(0)));
            yield return Case("Whenever an opponent loses life", (g, c) => g.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(2)));
            yield return Case("Whenever you draw a card", (g, c) => g.Resolve(0, TestCards.Instant("Draw a card."), "G"));
            yield return Case("Whenever one or more +1/+1 counters are put on this creature", (g, c) =>
                g.Resolve(0, TestCards.Instant("Put a +1/+1 counter on target creature."), "G", TestGame.On(c)));
        }

        [TestCaseSource(nameof(Triggers))]
        public void AbilitiesTriggerExactlyOnce(string when, Action<TestGame, CardInstance> cause)
        {
            var game = new TestGame().Main();
            var creature = game.Put(0, Creature(2, 2, when + ", you gain 1 life."));
            Assert.That(creature.Effective.Triggers, Has.Count.EqualTo(1), "The text was not understood.");
            game.Events.Clear();
            cause(game, creature);
            game.ResolveStack();
            Assert.That(game.Events.OfType<AbilityTriggered>().Count(), Is.EqualTo(1));
            Assert.That(game.Events.OfType<LifeChanged>().Count(e => e.PlayerId == 0 && e.Change == 1), Is.EqualTo(1));
        }

        [Test]
        public void GainingLifeTriggers()
        {
            var game = new TestGame().Main();
            var mate = game.Put(0, Creature(2, 2, "Whenever you gain life, put a +1/+1 counter on this creature."));
            game.Resolve(0, TestCards.Instant("You gain 3 life."), "G");
            game.ResolveStack();
            Assert.That(mate.Power, Is.EqualTo(3), "Once, however much life it was.");
        }

        [Test]
        public void BlockingTriggers()
        {
            var game = new TestGame().Main();
            var blocker = game.Put(1, Creature(1, 4, "Whenever this creature blocks, you gain 1 life."));
            game.Fight(game.Put(0, TestGame.Bear), GameTarget.Player(1), blocker);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
        }

        // ---------------------------------------------------------------- Order

        [Test]
        public void SimultaneousTriggersGoOnTheStackInTurnOrder()
        {
            var game = new TestGame();
            game.AdvanceTo(TurnStep.PrecombatMain, 2); // The order starts with the active player, not with player 0.
            foreach (var player in game.State.Players) game.Put(player.PlayerId, TestCards.Enchantment("Whenever a creature dies, you gain 1 life."));
            var bear = game.Put(2, TestGame.Bear);
            game.Resolve(2, TestCards.LightningBolt, "R", TestGame.On(bear));
            Assert.That(game.State.Stack.Select(i => i.ControllerId), Is.EqualTo(new[] { 2, 3, 0, 1 }));

            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(41), "The last one on the stack resolves first.");
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void PlayersOrderTheirOwnTriggers()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Feast", "{G}", "Enchantment", "Whenever a creature dies, you gain 1 life."));
            game.Put(0, MockDecks.Card("Famine", "{G}", "Enchantment", "Whenever a creature dies, you lose 2 life."));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.Choose(ChoiceType.TriggerOrder, "Famine", 0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "Famine went on the stack first, so Feast resolves first.");
        }

        [Test]
        public void AConditionIsCheckedTwice()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.Enchantment("At the beginning of your end step, if you control a creature, you gain 5 life."));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack, Is.Empty, "Without a creature it does not trigger.");

            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.Engine.MoveCard(bear, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void CreaturesThatDieTogetherSeeEachOther()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, "Whenever this creature or another creature dies, you gain 1 life."));
            game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(46), "Two of them see three deaths each.");
        }

        // ---------------------------------------------------------------- Targets

        [Test]
        public void ASpellWithoutLegalTargetsDoesNothing()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            var drain = game.Cast(0, TestCards.Instant("Destroy target creature. You gain 4 life."), "G", TestGame.On(bear));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.PassAround();
            Assert.That(drain.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void ASpellStillAffectsItsOtherLegalTargets()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            game.Cast(0, TestCards.Instant("Destroy two target creatures."), "G", bears.Select(TestGame.On).ToArray());
            game.Resolve(0, TestCards.Instant("Return target creature to its owner's hand."), "G", TestGame.On(bears[0]));
            game.PassAround();
            Assert.That(bears.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Graveyard }));
        }

        [Test]
        public void ACreatureThatLeftAndCameBackIsANewTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.Engine.MoveCard(bear, ZoneType.Exile);
            game.Engine.MoveCard(bear, ZoneType.Battlefield);
            game.PassAround();
            Assert.That((bear.Zone, bear.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [TestCase("Destroy target artifact or enchantment.", "Artifact")]
        [TestCase("Destroy target creature an opponent controls.", "Foreign Bear")]
        [TestCase("Destroy target creature you control.", "Own Bear")]
        [TestCase("Destroy target nonland permanent.", "Artifact,Foreign Bear,Own Bear")]
        [TestCase("Destroy target land.", "Island")]
        [TestCase("Destroy target green creature.", "Foreign Bear")]
        [TestCase("Destroy target creature with power 3 or greater.", "Own Bear")]
        [TestCase("Return target creature card from your graveyard to your hand.", "Dead Bear")]
        public void OnlyWhatTheTextAllowsCanBeTargeted(string text, string expected)
        {
            var game = new TestGame().Main();
            game.Put(1, MockDecks.Card("Artifact", "{2}", "Artifact"));
            game.Put(1, MockDecks.Creature("Foreign Bear", "{G}", "Bear", 2, 2));
            game.Put(0, MockDecks.Creature("Own Bear", "{R}", "Bear", 3, 2));
            game.Put(2, MockDecks.BasicLand('U'));
            game.Put(0, MockDecks.Creature("Dead Bear", "{G}", "Bear", 2, 2), ZoneType.Graveyard);
            game.Put(1, MockDecks.Creature("Dead Foreigner", "{G}", "Bear", 2, 2), ZoneType.Graveyard);
            game.Cast(0, TestCards.Instant(text), "G");

            var names = expected.Split(',');
            if (game.State.PendingChoice == null)
            {
                Assert.That(names, Is.EqualTo(new[] { game.State.GetCard(game.State.Stack.Single().Targets[0].CardId.Value).Name }));
                return;
            }
            var offered = game.State.PendingChoice.Options.Where(o => !o.IsCancel).Select(o => game.State.GetCard(o.CardId.Value).Name);
            Assert.That(offered, Is.EquivalentTo(names));
        }

        // ---------------------------------------------------------------- Activated abilities

        [Test]
        public void ActivatedAbilitiesPayTheirCosts()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(0, Creature(1, 1, "{1}, {T}, Pay 2 life: This creature deals 1 damage to any target."));
            var action = new ActivateAbility(0, pinger.InstanceId, 0, new[] { GameTarget.Player(1) });
            game.AssertRejected(action, "mana");
            game.GiveMana(0, "GG");
            game.Submit(action);
            Assert.That((pinger.IsTapped, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((true, 38, 1)));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.AssertRejected(action, "tapped");
        }

        [Test]
        public void AnAbilityResolvesAlthoughItsSourceIsGone()
        {
            var game = new TestGame().Main();
            var bomb = game.Put(0, MockDecks.Card("Bomb", "{1}", "Artifact", "Sacrifice this artifact: It deals 2 damage to any target."));
            game.Submit(new ActivateAbility(0, bomb.InstanceId, 0, new[] { GameTarget.Player(3) }));
            Assert.That(bomb.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Player(3).Life, Is.EqualTo(38));
        }

        [Test]
        public void PlaneswalkersActOncePerTurnAtSorcerySpeed()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test",
                "+1: You gain 1 life.\n−3: Draw three cards.\n−7: Target player takes an extra turn after this one.", loyalty: 4));
            Assert.That(walker.Loyalty, Is.EqualTo(4));
            game.AssertRejected(new ActivateAbility(0, walker.InstanceId, 2), "loyalty");
            game.Submit(new ActivateAbility(0, walker.InstanceId, 0));
            Assert.That(walker.Loyalty, Is.EqualTo(5), "Loyalty is a cost.");
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.AssertRejected(new ActivateAbility(0, walker.InstanceId, 1), "once each turn");

            game.AdvanceTo(TurnStep.EndStep, 0);
            game.AssertRejected(new ActivateAbility(0, walker.InstanceId, 1), "main phase");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(new ActivateAbility(0, walker.InstanceId, 1));
            Assert.That(walker.Loyalty, Is.EqualTo(2));
        }

        [Test]
        public void CyclingWorksFromTheHand()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Creature(5, 5, "Cycling {2} ({2}, Discard this card: Draw a card.)"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "GG");
            game.Submit(new ActivateAbility(0, card.InstanceId));
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand));
        }

        // ---------------------------------------------------------------- Choices

        [TestCase("Choose one —\n• You gain 3 life.\n• Draw a card.", 1)]
        [TestCase("Choose two —\n• You gain 3 life.\n• Draw a card.\n• You lose 1 life.", 2)]
        public void ModesAreChosenWhileCasting(string text, int count)
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, TestCards.Instant(text), "G");
            game.Choose(ChoiceType.Mode, "Draw a card");
            if (count == 2) game.Choose(ChoiceType.Mode, "gain 3 life");
            Assert.That(game.State.Stack.Single().Modes, Is.EqualTo(count == 1 ? new[] { 1 } : new[] { 0, 1 }));
            game.PassAround();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
            Assert.That(game.Player(0).Life, Is.EqualTo(count == 1 ? 40 : 43));
        }

        [Test]
        public void ModesWithoutATargetAreNotOffered()
        {
            var game = new TestGame().Main();
            game.Cast(0, TestCards.Instant("Choose one —\n• Destroy target artifact.\n• You gain 3 life.\n• Draw a card."), "G");
            Assert.That(game.Options, Is.EqualTo(new[] { "You gain 3 life.", "Draw a card.", "Cancel" }));
        }

        [TestCase("Yes", 1)]
        [TestCase("No", 0)]
        public void MayMeansThatThePlayerDecides(string answer, int cards)
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(1, 1, "When this creature dies, you may draw a card."));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, answer, 0);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + cards));
        }

        // ---------------------------------------------------------------- Turns

        [Test]
        public void ExtraTurnsAreTakenLastInFirstOut()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.TimeWarp, "UUUUU", GameTarget.Player(2));
            game.Resolve(0, TestCards.TimeWarp, "UUUUU", GameTarget.Player(3));
            Assert.That(game.State.ExtraTurns, Has.Count.EqualTo(2));

            var order = new List<int>();
            for (var i = 0; i < 5; i++)
            {
                game.AdvanceTo(TurnStep.Upkeep);
                order.Add(game.State.ActivePlayerId);
            }
            Assert.That(order, Is.EqualTo(new[] { 3, 2, 1, 2, 3 }), "Afterwards it goes on as if nothing had happened.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheHandSizeCanBeUnlimited(bool hasTower)
        {
            var game = new TestGame().Main();
            if (hasTower) game.Put(0, TestCards.ReliquaryTower);
            for (var i = 0; i < 4; i++) game.Put(0, TestGame.Bear, ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Type == ChoiceType.DiscardToHandSize, Is.EqualTo(!hasTower));
            if (!hasTower) game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hasTower ? hand : PlayerState.MaximumHandSize));
        }
    }
}

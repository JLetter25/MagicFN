using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;

namespace Commander.Tests
{
    /// <summary>
    /// Priority, casting, triggers and resolving (115 to 118, 601 to 608). RULES.md lists which rule each test is for.
    /// </summary>
    public sealed class RulesSpellTests
    {
        [Test]
        public void TheActivePlayerGetsPriorityAfterEachResolution()
        {
            var game = new TestGame().Main();
            game.Pass();
            game.Cast(1, Instant("You gain 1 life."), "G");
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1), "Whoever casts a spell keeps priority.");
            game.PassAround();
            Assert.That(game.State.PriorityPlayerId, Is.Zero);
        }

        [Test]
        public void ACastTriggerResolvesBeforeTheSpell()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("Whenever an opponent casts a spell, you gain 1 life."));
            var spell = game.Cast(0, TestGame.Bear, "GG");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Stack));
        }

        [Test]
        public void ACastTriggerHappensEvenIfTheSpellIsCountered()
        {
            var game = new TestGame().Main();
            game.Put(1, Enchantment("Whenever an opponent casts a spell, you gain 1 life."));
            var spell = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(spell));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(41));
        }

        [Test]
        public void ManaAbilitiesDoNotUseTheStack()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, TestGame.Forest);
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.State.PriorityPlayerId, Is.Zero);
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(1));
        }

        [Test]
        public void PlayingALandDoesNotUseTheStack()
        {
            var game = new TestGame().Main();
            var forest = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, forest.InstanceId));
            Assert.That(forest.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.State.PriorityPlayerId, Is.Zero);
        }

        [Test]
        public void AnExtraLandDropAddsToTheNormalOne()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("You may play an additional land on each of your turns."));
            var lands = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Forest, ZoneType.Hand)).ToList();
            game.Submit(new PlayLand(0, lands[0].InstanceId));
            game.Submit(new PlayLand(0, lands[1].InstanceId));
            game.AssertRejected(new PlayLand(0, lands[2].InstanceId), "already played a land");
        }

        [Test]
        public void ALegendarySorceryNeedsALegendaryCreatureOrPlaneswalker()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, MockDecks.Card("Legendary Spell", "{G}", "Legendary Sorcery", "You gain 5 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "legendary");
            game.Put(0, MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "", 2, 2));
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void ASpellThatCannotBeCounteredStillResolves()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Creature(2, 2, "This spell can't be countered."), "G");
            game.Pass();
            var counter = game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(spell));
            Assert.That(counter.Zone, Is.EqualTo(ZoneType.Graveyard), "It is a legal target all the same.");
            game.PassAround();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TwoTargetsHaveToBeDifferent()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            game.Put(1, Creature(2, 2));
            var spell = game.Put(0, Instant("Destroy two target creatures."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(beast), TestGame.On(beast) }), "different");
        }

        [Test]
        public void ATargetThatGainsHexproofIsIllegalWhenTheSpellResolves()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            game.Pass();
            game.Resolve(1, Instant("Target creature gains hexproof until end of turn."), "G", TestGame.On(beast));
            game.PassAround();
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(beast.DamageMarked, Is.Zero);
        }

        [Test]
        public void NoPartOfASpellWithoutLegalTargetsHappens()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            game.Cast(0, Instant("Destroy target creature. You gain 5 life."), "G", TestGame.On(beast));
            game.Engine.MoveCard(beast, ZoneType.Hand);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void ASpellUsesWhatItsTargetLastLookedLike()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2));
            Effects(game).AddCounters(beast.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Resolve(0, TestCards.SwordsToPlowshares, "W", TestGame.On(beast));
            Assert.That(game.Player(1).Life, Is.EqualTo(45));
        }

        [Test]
        public void ATriggeredAbilityBelongsToWhoeverControlledItsSource()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2, "When this creature dies, you gain 3 life."));
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn."), "G", TestGame.On(beast));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((43, 40)));
            Assert.That(game.Player(1).Graveyard, Has.Member(beast), "The card still goes to its owner's graveyard.");
        }

        [Test]
        public void ATriggerWithoutALegalTargetIsRemoved()
        {
            var game = new TestGame().Main();
            var beast = game.Resolve(0, Creature(2, 2, "When this creature enters, destroy target artifact."), "G");
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void AnAbilityStaysOnTheStackWhenItsSourceIsDestroyed()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(0, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            game.Submit(new ActivateAbility(0, pinger.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(pinger));
            Assert.That(pinger.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        [Test]
        public void PermanentsThatEnterTogetherAllSeeEachOther()
        {
            var game = new TestGame().Main();
            var cards = Enumerable.Range(0, 3).Select(_ =>
                game.Put(0, Creature(1, 1, "Whenever another creature enters, you gain 1 life."), ZoneType.Graveyard)).ToList();
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Battlefield));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(46), "Each of the three sees two others.");
        }

        [Test]
        public void APermanentSeesItselfAndOthersEnter()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Creature(1, 1, "Whenever a creature you control enters, you gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
        }

        [Test]
        public void EquipOnlyWorksOnYourOwnCreaturesAtSorcerySpeed()
        {
            var game = new TestGame().Main();
            var own = game.Put(0, Creature(2, 2));
            var foreign = game.Put(1, Creature(2, 2));
            var sword = game.Put(0, Equipment("Equipped creature gets +1/+1.\nEquip {0}"));
            game.AssertRejected(new ActivateAbility(0, sword.InstanceId, targets: new[] { TestGame.On(foreign) }), "is not");
            game.Submit(new ActivateAbility(0, sword.InstanceId, targets: new[] { TestGame.On(own) }));
            game.AssertRejected(new ActivateAbility(0, sword.InstanceId, targets: new[] { TestGame.On(own) }), "main phase");
            game.PassAround();
            Assert.That(Stats(own), Is.EqualTo((3, 3)));
        }

        [Test]
        public void SummoningSicknessStopsTapAbilitiesButNotOthers()
        {
            var game = new TestGame().Main();
            var tapper = game.Resolve(0, Creature(1, 1, "{T}: You gain 1 life."), "G");
            var other = game.Resolve(0, Creature(1, 1, "{G}: You gain 1 life."), "G");
            game.GiveMana(0, "G");
            game.AssertRejected(new ActivateAbility(0, tapper.InstanceId), "summoning sickness");
            game.Submit(new ActivateAbility(0, other.InstanceId));
        }

        [Test]
        public void SacrificesOfAllPlayersHappenTogether()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 1, 2 }) game.Put(player, Creature(1, 1, "Whenever another creature dies, you gain 1 life."));
            game.Resolve(0, Sorcery("Each opponent sacrifices a creature."), "G");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((41, 41)));
        }

        [Test]
        public void EachInstanceOfWardTriggers()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, Creature(2, 2, "Ward {1}\nWard—Pay 2 life."));
            game.Cast(0, TestCards.LightningBolt, "R", TestGame.On(beast));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(3));
        }

        [Test]
        public void CostsArePaidBeforeAnyoneCanRespond()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(2, 2, "Sacrifice this creature: You gain 2 life."));
            game.Submit(new ActivateAbility(0, beast.InstanceId));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
        }

        [Test]
        public void LifeCanBePaidDownToZeroAndThenYouLose()
        {
            var game = new TestGame().Main();
            var source = game.Put(0, Enchantment("Pay 5 life: Draw a card."));
            game.Player(0).Life = 5;
            game.Submit(new ActivateAbility(0, source.InstanceId));
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void YouCannotPayMoreLifeThanYouHave()
        {
            var game = new TestGame().Main();
            var source = game.Put(0, Enchantment("Pay 5 life: Draw a card."));
            game.Player(0).Life = 4;
            game.AssertRejected(new ActivateAbility(0, source.InstanceId), "enough life");
        }

        [Test]
        public void EachCardOfADrawIsDrawnByItself()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you draw a card, you gain 1 life."));
            game.Resolve(0, Sorcery("Draw three cards."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ACounteredPermanentSpellNeverEnters()
        {
            var game = new TestGame().Main();
            var beast = game.Cast(0, Creature(2, 2, "When this creature enters, you gain 1 life."), "G");
            game.Pass();
            game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(beast));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.Stack, Is.Empty);
        }
    }
}

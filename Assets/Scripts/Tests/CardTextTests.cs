using System;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Cards that counted as Full and did something else than their text says. Each test plays the official text. They were
    /// found by comparing cards with what happens in a game, see "watch" in DotNet/Commander.Tools.
    /// </summary>
    public sealed class CardTextTests
    {
        private static CardDefinition Card(string name, string cost, string type, string text, string power = null, string toughness = null) =>
            power == null ? MockDecks.Card(name, cost, type, text) : TestCards.WithStats(MockDecks.Card(name, cost, type, text), power, toughness);
        private static CardDefinition Murder => Card("Murder", "{1}{B}{B}", "Instant", "Destroy target creature.");
        private static GameTarget At(int player) => GameTarget.Player(player);

        // ---------------------------------------------------------------- Auras that come back

        private static CardDefinition AngelicDestiny => Card("Angelic Destiny", "{2}{W}{W}", "Enchantment — Aura",
            "Enchant creature\nEnchanted creature gets +4/+4, has flying and first strike, and is an Angel in addition to its other types.\n" +
            "When enchanted creature dies, return this card to its owner's hand.");
        private static CardDefinition GhoulishImpetus => Card("Ghoulish Impetus", "{2}{B}", "Enchantment — Aura",
            "Enchant creature\nEnchanted creature gets +1/+1, has deathtouch, and is goaded.\n" +
            "When enchanted creature dies, return this card to the battlefield at the beginning of the next end step.");

        [Test]
        public void AnAuraReturnsToTheHandWhenItsCreatureDies()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, AngelicDestiny, "WWCC", TestGame.On(bear));
            game.Resolve(0, Murder, "BBC", TestGame.On(bear));
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void AnAuraThatWasDestroyedWithItsCreatureReturnsToo()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, AngelicDestiny, "WWCC", TestGame.On(bear));
            game.Resolve(0, Card("Sweep", "{W}", "Sorcery", "Destroy all nonland permanents."), "W");
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void AnAuraThatWasExiledFromTheGraveyardStaysThere()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, AngelicDestiny, "WWCC", TestGame.On(bear));
            game.Resolve(0, Murder, "BBC", TestGame.On(bear));
            game.Resolve(0, Card("Purge", "{B}", "Instant", "Exile target card from a graveyard."), "B", TestGame.On(aura));
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void AnAuraReturnsAtTheNextEndStepAndItsControllerChoosesACreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var other = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            var aura = game.Resolve(0, GhoulishImpetus, "BCC", TestGame.On(bear));
            game.Resolve(0, Murder, "BBC", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice?.PlayerId, Is.EqualTo(0));
            game.Choose(0);
            game.ResolveStack();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(aura.AttachedToId, Is.EqualTo(other.InstanceId));
        }

        // ---------------------------------------------------------------- "Its"

        [Test]
        public void GleefulArsonistDealsItsOwnPower()
        {
            var game = new TestGame().Main(1);
            var arsonist = game.Put(0, Card("Gleeful Arsonist", "{2}{R}", "Creature — Human Wizard",
                "Whenever an opponent casts a noncreature spell, this creature deals damage equal to its power to that player.\nUndying", "1", "2"));
            var life = game.Player(1).Life;
            game.Resolve(1, Card("Ring", "{1}", "Artifact", ""), "C");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(life - arsonist.Power));
            Assert.That(arsonist.DamageMarked, Is.Zero);
        }

        // ---------------------------------------------------------------- Numbers

        [Test]
        public void CountersAreCountedBeforeAnyIsPut()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, TestGame.Bear);
            var source = game.Put(0, Card("Ouroboroid", "{2}{G}{G}", "Creature — Plant Wurm",
                "At the beginning of combat on your turn, put X +1/+1 counters on each creature you control, where X is this creature's power.", "1", "3"));
            var last = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack();
            Assert.That(new[] { first, source, last }.Select(c => c.Counters[CounterType.PlusOnePlusOne]), Is.All.EqualTo(1));
        }

        [Test]
        public void SharkTyphoonCountsTheManaValueOfTheSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Shark Typhoon", "{5}{U}", "Enchantment",
                "Whenever you cast a noncreature spell, create an X/X blue Shark creature token with flying, where X is that spell's mana value."));
            game.Resolve(0, Murder, "BBC", TestGame.On(game.Put(1, TestGame.Bear)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Shark").Select(c => c.Power), Is.EqualTo(new[] { 3 }));
        }

        [TestCase("Whenever you cast a noncreature spell, create X 1/1 black Thrull creature tokens, where X is that spell's mana value.")]
        [TestCase("Whenever you cast a noncreature spell, create X 1/1 black Thrull creature tokens, where X is its mana value.")]
        public void TokensAreCountedByTheSpellThatWasCast(string text)
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Breeder", "{B}", "Enchantment", text));
            game.Resolve(0, Murder, "BBC", TestGame.On(game.Put(1, TestGame.Bear)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Thrull"), Has.Count.EqualTo(3));
        }

        [Test]
        public void TokensAreCountedByTheDestroyedTarget()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Card("Aura Mutation", "{G}{W}", "Instant",
                "Destroy target enchantment. Create X 1/1 green Saproling creature tokens, where X is that enchantment's mana value."), "GW",
                TestGame.On(game.Put(1, Card("Shrine", "{3}{W}", "Enchantment", ""))));
            Assert.That(game.Named(0, "Saproling"), Has.Count.EqualTo(4));
        }

        [TestCase(ZoneType.Hand, "Cycling {2}", "Cycling", 40)]
        [TestCase(ZoneType.Battlefield, "{2}, Sacrifice this creature: Draw a card.", "Draw a card", 38)]
        public void HarshMentorOnlyLooksAtTheBattlefield(ZoneType zone, string ability, string use, int life)
        {
            var game = new TestGame().Main();
            game.Put(1, Card("Harsh Mentor", "{1}{R}", "Creature — Human Cleric",
                "Whenever an opponent activates an ability of an artifact, creature, or land on the battlefield, if it isn't a mana ability, this creature deals 2 damage to that player.", "2", "2"));
            var card = game.Put(0, Card("Runner", "{1}{G}", "Creature — Elf", ability, "1", "1"), zone);
            game.GiveMana(0, "GG");
            game.Use(0, card, use);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [TestCase("Each player sacrifices a creature of their choice.", "a creature.")]
        [TestCase("Each player sacrifices two creatures of their choice.", "a creature (1 of 2).")]
        [TestCase("Each player sacrifices an artifact or enchantment of their choice.", "an artifact or enchantment.")]
        public void PlayersReadWhatTheyHaveToSacrifice(string text, string asked)
        {
            var game = new TestGame().Main();
            foreach (var name in new[] { "Ape", "Cat", "Dog" }) game.Put(0, MockDecks.Creature(name, "{1}{G}", name, 2, 2));
            foreach (var name in new[] { "Rock", "Stone" }) game.Put(0, MockDecks.Card(name, "{2}", "Artifact"));
            game.Resolve(0, Card("Edict", "{B}", "Sorcery", text), "B");
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Edict: sacrifice " + asked));
        }

        // ---------------------------------------------------------------- Cards from your hand

        [TestCase("You may put up to two creature cards from your hand onto the battlefield.")]
        [TestCase("Discard up to two cards, then draw that many cards.")]
        [TestCase("Discard any number of cards, then draw that many cards plus one.")]
        public void OnlyYourOwnHandIsOffered(string text)
        {
            var game = new TestGame().Main();
            var own = game.Put(0, MockDecks.Creature("Own Cat", "{1}{G}", "Cat", 2, 2), ZoneType.Hand);
            var other = game.Put(1, MockDecks.Creature("Hidden Ape", "{1}{G}", "Ape", 2, 2), ZoneType.Hand);
            game.Resolve(0, Card("Trick", "{G}", "Sorcery", text), "G");
            while (game.State.PendingChoice != null)
            {
                var options = game.State.PendingChoice.Options.ToList();
                Assert.That(options.Count(o => o.CardId == other.InstanceId), Is.Zero);
                game.Choose(Math.Max(0, options.FindIndex(o => o.CardId == own.InstanceId)));
            }
            Assert.That(own.Zone, Is.Not.EqualTo(ZoneType.Hand));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void ASpellFromAmongThoseCardsIsNotTheCardThatSaysSo()
        {
            var game = new TestGame().Main();
            var oni = game.Put(0, Card("Oni", "{3}{U}{B}", "Creature — Demon Ninja",
                "Whenever this creature deals combat damage to a player, look at that player's hand. You may cast a spell from among those cards without paying its mana cost.", "6", "5"));
            game.Put(0, MockDecks.Creature("Own Cat", "{1}{G}", "Cat", 2, 2), ZoneType.Hand);
            var ape = game.Put(1, MockDecks.Creature("Hidden Ape", "{4}{G}", "Ape", 5, 5), ZoneType.Hand);
            game.Attack((oni, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Options.Count(o => o.Label.Contains("Own Cat") || o.Label.Contains("Oni")), Is.Zero);
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == ape.InstanceId));
            game.ResolveStack();
            Assert.That(ape.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(ape.ControllerId, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- Names

        [Test]
        public void WhatATokenCanDoIsNotToldAsIfTheCardDidIt()
        {
            var wail = Card("Wail", "{1}{G}", "Sorcery", "Create a 1/1 colorless Eldrazi Scion creature token with \"Sacrifice this token: Add {C}.\"");
            Assert.That(CardCharacteristics.Of(wail, 0).Behavior.Spell.Text, Does.Contain("\"Sacrifice this token: Add {C}.\""));
        }

        [Test]
        public void ATokenIsNamedAsTheCardSays()
        {
            var game = new TestGame().Main();
            game.Put(0, Card("Koma, Cosmos Serpent", "{3}{G}{G}{U}{U}", "Legendary Creature — Serpent",
                "This spell can't be countered.\nAt the beginning of each upkeep, create a 3/3 blue Serpent creature token named Koma's Coil.", "6", "6"));
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            Assert.That(game.Named(0, "Koma's Coil"), Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- Divided damage

        [Test]
        public void ThereCannotBeMoreTargetsThanDividedDamage()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 5).Select(_ => game.Put(1, TestGame.Bear)).ToList();
            game.Cast(0, Card("Fury", "{3}{R}{R}", "Creature — Elemental Incarnation",
                "Double strike\nWhen this creature enters, it deals 4 damage divided as you choose among any number of target creatures and/or planeswalkers.\nEvoke—Exile a red card from your hand.", "3", "3"), "RRCCC");
            game.ResolveStack();
            for (var i = 0; i < 4; i++) game.Say("Bear (");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(bears.Count(b => b.DamageMarked == 1), Is.EqualTo(4));
        }

        [Test]
        public void DividedXDamageAllowsAtMostXTargets()
        {
            var game = new TestGame().Main();
            var bears = Enumerable.Range(0, 3).Select(_ => TestGame.On(game.Put(1, TestGame.Bear))).ToArray();
            var spell = game.Put(0, Card("Fire Covenant", "{1}{B}{R}", "Instant",
                "As an additional cost to cast this spell, pay X life.\nFire Covenant deals X damage divided as you choose among any number of target creatures."), ZoneType.Hand);
            game.GiveMana(0, "BRC");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, x: 2, targets: bears), "X is 2");
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2, targets: bears.Take(2).ToArray()));
            game.ResolveStack();
            Assert.That(game.Player(1).Battlefield.Count(b => b.DamageMarked == 1), Is.EqualTo(2));
        }
    }
}

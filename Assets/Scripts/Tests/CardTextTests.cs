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

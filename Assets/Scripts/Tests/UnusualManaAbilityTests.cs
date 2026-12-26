using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Mana abilities that do more than add a fixed amount of mana to the pool of whoever uses them. They do not use the stack either
    /// (605.3b), and whatever is said about "abilities that aren't mana abilities" does not count for them.
    /// </summary>
    public sealed class UnusualManaAbilityTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        private static string Pool(TestGame game, int player = 0) => string.Concat(game.Player(player).ManaPool.Units.Select(u => u.Type));

        /// <summary>Which ability of the card has this text.</summary>
        private static int Find(CardInstance card, string text) => card.Effective.Activated.ToList().FindIndex(a => a.Text.Contains(text));

        private static string Error(TestGame game, CardInstance card, string text, int player = 0, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new ActivateAbility(player, card.InstanceId, Find(card, text), targets));

        // 702.177a: "Activate only once." The first of the three is a mana ability, and Rangers' Refueler sees it like any other.
        [Test]
        public void AnExhaustAbilityForManaDoesNotUseTheStack()
        {
            var game = new TestGame().Main();
            var loot = game.Put(0, Real("Loot, the Pathfinder"));
            game.Put(0, Real("Rangers' Refueler"));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "GGU");

            game.Use(0, loot, "Add three mana");
            game.Say("{R}");

            Assert.That(Pool(game), Is.EqualTo("GURRR"));
            Assert.That(game.State.Stack.Select(i => i.Name), Is.EqualTo(new[] { "Rangers' Refueler" }), "Only \"whenever you activate an exhaust ability\" waits there.");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));

            Effects(game).SetTapped(loot.InstanceId, false);
            game.GiveMana(0, "G");
            Assert.That(Error(game, loot, "Add three mana"), Is.EqualTo("Each exhaust ability can only be used once."));
            Assert.That(Error(game, loot, "Draw three cards"), Is.Null, "Each of them can be used once.");
        }

        // 702.61b: with split second on the stack only mana abilities and special actions are possible.
        [Test]
        public void SplitSecondLeavesThem()
        {
            var game = new TestGame().Main();
            var loot = game.Put(0, Real("Loot, the Pathfinder"));
            var ring = game.Put(1, Real("Sol Ring"));
            game.GiveMana(0, "GU");
            game.Cast(0, Real("Krosan Grip"), "CCG", TestGame.On(ring));

            Assert.That(Error(game, loot, "Draw three cards"), Does.StartWith("Nobody can cast spells or use abilities"));
            game.Use(0, loot, "Add three mana");
            game.Say("{U}");
            Assert.That(Pool(game), Is.EqualTo("UUUU"));
        }

        // "Activated abilities of sources with the chosen name can't be activated unless they're mana abilities."
        [Test]
        public void PithingNeedleLeavesThem()
        {
            var game = new TestGame().Main();
            var loot = game.Put(0, Real("Loot, the Pathfinder"));
            game.Resolve(0, Real("Pithing Needle"), "C");
            game.Say("Loot, the Pathfinder");
            game.GiveMana(0, "GU");

            Assert.That(Error(game, loot, "Draw three cards"), Is.EqualTo("Abilities of Loot, the Pathfinder can't be activated."));
            Assert.That(Error(game, loot, "Add three mana"), Is.Null);
        }

        // "Activated abilities of creatures can't be activated." That says nothing about mana abilities, so it stops them as well.
        [Test]
        public void CursedTotemStopsThem()
        {
            var game = new TestGame().Main();
            var loot = game.Put(0, Real("Loot, the Pathfinder"));
            game.Put(1, Real("Cursed Totem"));
            game.GiveMana(0, "G");
            Assert.That(Error(game, loot, "Add three mana"), Is.EqualTo("Abilities of Loot, the Pathfinder can't be activated."));
        }

        // "Each player adds {B}{R}{G}" is a mana ability of Yurlok's controller, and all of them have the mana at once.
        [Test]
        public void YurlokGivesManaToEverybodyAtOnce()
        {
            var game = new TestGame().Main();
            var yurlok = game.Put(0, Real("Yurlok of Scorch Thrash"));
            game.GiveMana(0, "C");
            game.Use(0, yurlok, "Each player adds");

            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(Enumerable.Range(0, 4).Select(p => Pool(game, p)), Is.All.EqualTo("BRG"));

            // "A player losing unspent mana causes that player to lose that much life."
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.Players.Select(p => p.Life), Is.All.EqualTo(37));
        }

        // Tithe Taker: "During your turn ... abilities your opponents activate cost {1} more to activate unless they're mana abilities."
        [Test]
        public void TheyCostNoMoreBecauseOfTitheTaker()
        {
            var game = new TestGame().Main();
            var yurlok = game.Put(1, Real("Yurlok of Scorch Thrash"));
            var loot = game.Put(1, Real("Loot, the Pathfinder"));
            game.Put(0, Real("Tithe Taker"));
            game.GiveMana(1, "U");
            game.Pass();

            Assert.That(Error(game, loot, "Draw three cards", 1), Does.StartWith("There is not enough mana"), "{U} and {1} more.");
            Assert.That(Error(game, yurlok, "Each player adds", 1), Is.Null);
        }

        // Official ruling: "Empowered Autogenerator's activated ability is a mana ability. It doesn't use the stack and can't be responded to."
        [Test]
        public void EmpoweredAutogeneratorCountsTheCounterThatItGets()
        {
            var game = new TestGame().Main();
            var generator = game.Put(0, Real("Empowered Autogenerator"));
            generator.IsTapped = false;
            Effects(game).AddCounters(generator.InstanceId, "charge", 2);
            var green = new TapForMana(0, generator.InstanceId, 4);
            Assert.That(green.Describe(game.State), Is.EqualTo("Tap Empowered Autogenerator for {G}{G}{G}"));
            game.Submit(green);

            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(Pool(game), Is.EqualTo("GGG"));
            Assert.That(generator.GetCounters("charge"), Is.EqualTo(3));
        }

        // Official rulings: "A triggered mana ability is a triggered ability that could produce mana as it resolves, triggers on the resolution
        // of an activated mana ability or on mana being added, and doesn't require a target."
        [TestCase("Loot, the Pathfinder", true)]
        [TestCase("Llanowar Elves", true)]
        [TestCase("Crypt Ghast", true)]
        [TestCase("Zirda, the Dawnwaker", false)]
        // It mills a card, so it is no mana ability (605.1a, since 2026).
        [TestCase("Millikin", false)]
        public void RaggadraggaKnowsWhichCreaturesHaveOne(string name, bool hasOne)
        {
            var game = new TestGame().Main();
            var creature = game.Put(0, Real(name));
            var power = creature.Power;
            game.Put(0, Real("Raggadragga, Goreguts Boss"));
            Assert.That(creature.Power, Is.EqualTo(hasOne ? power + 2 : power));
        }

        // Official ruling: "Some artifacts, such as Gauntlet of Power, have triggered mana abilities."
        [Test]
        public void MoonsilverKeyFindsThem()
        {
            var game = new TestGame().Main();
            var key = game.Put(0, Real("Moonsilver Key"));
            foreach (var name in new[] { "Gauntlet of Power", "Pithing Needle", "Empowered Autogenerator" }) game.PutOnTop(0, Real(name));
            game.GiveMana(0, "C");
            game.Use(0, key, "Search your library");
            game.ResolveStack();

            var offered = string.Join(", ", game.Options);
            Assert.That(offered, Does.Contain("Gauntlet of Power"));
            Assert.That(offered, Does.Contain("Empowered Autogenerator"));
            Assert.That(offered, Does.Not.Contain("Pithing Needle"));
        }

        private static IGameEffects Effects(TestGame game) => game.Engine;
    }
}

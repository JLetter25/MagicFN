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
    /// Ability words that a dozen cards or fewer have: kinship and radiance here, chroma, grandeur and federation in the other parts. The cards
    /// have their official text, and what is expected follows their rulings.
    /// </summary>
    public sealed partial class AbilityWordTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string cost, string type = "Beast", int power = 2, int toughness = 2) => MockDecks.Creature(type, cost, type, power, toughness);
        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static CardInstance InGraveyard(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Graveyard);
        private static string Zones(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone));
        private static string Sizes(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone == ZoneType.Battlefield ? $"{c.Power}/{c.Toughness}" : "-"));

        /// <summary>A game in which nobody has a hand.</summary>
        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        // ---------------------------------------------------------------- Kinship

        /// <summary>The upkeep of the second player, who has this creature on the battlefield and this card on top of their library.</summary>
        private static (TestGame Game, CardInstance Creature, CardInstance Top) Upkeep(string name, CardDefinition top, Action<TestGame> prepare = null, int players = 2)
        {
            var game = EmptyHands(players);
            prepare?.Invoke(game);
            var (creature, card) = (game.Put(1, Real(name)), game.PutOnTop(1, top));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            return (game, creature, card);
        }

        [Test]
        public void KinshipShowsTheCardAndItStaysOnTop()
        {
            var (game, _, elf) = Upkeep("Wolf-Skull Shaman", Creature("{G}", "Elf"));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("Reveal it | Don't reveal it"));
            game.Say("Reveal it");
            Assert.That((game.Named(1, "Wolf").Count, game.Player(1).Library[0]), Is.EqualTo((1, elf)));
        }

        [Test]
        public void KinshipNeverHasToRevealTheCard()
        {
            // "You don't have to reveal the top card of your library, even if it shares a creature type with the creature that has the kinship ability."
            var (game, _, elf) = Upkeep("Wolf-Skull Shaman", Creature("{G}", "Elf"));
            game.Say("Don't reveal it");
            Assert.That((game.Named(1, "Wolf").Count, game.Player(1).Library[0]), Is.EqualTo((0, elf)));
        }

        [Test]
        public void KinshipNeedsACreatureTypeInCommon()
        {
            var (game, _, bear) = Upkeep("Wolf-Skull Shaman", Bear);
            Assert.That(string.Join(" | ", game.Options), Is.EqualTo("OK"), "The player still looks at the card.");
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("Bear"));
            game.Say("OK");
            Assert.That((game.Named(1, "Wolf").Count, game.Player(1).Library[0]), Is.EqualTo((0, bear)));
        }

        [Test]
        public void KinshipCountsChangelingsAndKindredCards()
        {
            var changeling = MockDecks.Card("Shape", "{3}", "Creature — Shapeshifter", "Changeling", 1, 1);
            var (game, _, _) = Upkeep("Wolf-Skull Shaman", changeling);
            game.Say("Reveal it");
            Assert.That(game.Named(1, "Wolf").Count, Is.EqualTo(1));

            var kindred = MockDecks.Card("Elf Song", "{G}", "Kindred Instant — Elf", "You gain 1 life.");
            (game, _, _) = Upkeep("Wolf-Skull Shaman", kindred);
            game.Say("Reveal it");
            Assert.That(game.Named(1, "Wolf").Count, Is.EqualTo(1));
        }

        [Test]
        public void KinshipOfACreatureThatIsGoneUsesWhatItWas()
        {
            var game = EmptyHands();
            var shaman = game.Put(1, Real("Wolf-Skull Shaman"));
            game.PutOnTop(1, Creature("{G}", "Elf"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Engine.MoveCard(shaman, ZoneType.Graveyard);
            game.ResolveStack("Reveal it");
            Assert.That(game.Named(1, "Wolf").Count, Is.EqualTo(1));
        }

        [Test]
        public void TheCardOfKinshipIsShownNextToTheQuestion()
        {
            foreach (var type in new[] { "Elf", "Bear" })
            {
                var (game, _, top) = Upkeep("Wolf-Skull Shaman", Creature("{G}", type));
                Assert.That(game.State.PendingChoice.Shown.Select(s => s.CardId).ToArray(), Is.EqualTo(new[] { top.InstanceId }), type);
            }
        }

        [Test]
        public void LeafCrownedElderPlaysTheCardFromTheLibrary()
        {
            var (game, _, sapling) = Upkeep("Leaf-Crowned Elder", Creature("{2}{G}", "Treefolk"));
            game.Say("Reveal it");
            game.Say("Cast Treefolk");
            Assert.That(sapling.Zone, Is.EqualTo(ZoneType.Stack), "In the upkeep, although it is a creature.");
            game.ResolveStack();
            Assert.That((sapling.Zone, sapling.CastFrom), Is.EqualTo((ZoneType.Battlefield, (ZoneType?)ZoneType.Library)));
        }

        [Test]
        public void LeafCrownedElderMayLeaveTheCardAndChoosesZeroForX()
        {
            var (game, _, sapling) = Upkeep("Leaf-Crowned Elder", Creature("{2}{G}", "Treefolk"));
            game.Say("Reveal it", "Cast nothing");
            Assert.That(game.Player(1).Library[0], Is.EqualTo(sapling));

            // "Any X in the mana cost will be 0. Alternative costs can't be paid."
            var hydra = MockDecks.Card("Old Oak", "{X}{G}", "Creature — Treefolk", "Old Oak enters with X +1/+1 counters on it.", 1, 1);
            (game, _, sapling) = Upkeep("Leaf-Crowned Elder", hydra);
            game.Say("Reveal it", "Cast Old Oak");
            Finish(game);
            Assert.That((sapling.Zone, sapling.Power), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void SensationGorgerGivesEveryoneFourNewCards()
        {
            var (game, _, _) = Upkeep("Sensation Gorger", Creature("{R}", "Goblin"), g =>
            {
                for (var i = 0; i < 3; i++) InHand(g, Bear);
                InHand(g, Bear, 1);
            }, 3);
            game.Say("Reveal it");
            Finish(game);
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("4 4 4"));
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Graveyard.Count)), Is.EqualTo("3 1 0"));
        }

        [Test]
        public void KinshipOfTheOtherCards()
        {
            var (game, creature, _) = Upkeep("Wandering Graybeard", Creature("{W}", "Giant"));
            game.Say("Reveal it");
            Assert.That(game.Player(1).Life, Is.EqualTo(44));

            (game, creature, _) = Upkeep("Mudbutton Clanger", Creature("{R}", "Goblin"));
            game.Say("Reveal it");
            Assert.That(Sizes(creature), Is.EqualTo("2/2"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(Sizes(creature), Is.EqualTo("1/1"), "Only until the end of the turn.");

            (game, creature, _) = Upkeep("Kithkin Zephyrnaut", Creature("{W}", "Kithkin"));
            game.Say("Reveal it");
            Assert.That((Sizes(creature), creature.HasKeyword("Flying"), creature.HasKeyword("Vigilance")), Is.EqualTo(("4/4", true, true)));

            (game, creature, _) = Upkeep("Winnower Patrol", Creature("{G}", "Warrior"));
            game.Say("Reveal it");
            Assert.That(creature.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
        }

        [Test]
        public void KinshipThatIsAboutTheOpponents()
        {
            var (game, _, _) = Upkeep("Nightshade Schemers", Creature("{B}", "Faerie"), null, 3);
            game.Say("Reveal it");
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Life)), Is.EqualTo("38 40 38"));

            (game, _, _) = Upkeep("Ink Dissolver", Creature("{U}", "Merfolk"), null, 3);
            game.Say("Reveal it");
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Graveyard.Count)), Is.EqualTo("3 0 3"));

            CardInstance mine = null;
            (game, _, _) = Upkeep("Squeaking Pie Grubfellows", Creature("{B}", "Goblin"), g =>
            {
                for (var player = 0; player < 3; player++) mine = InHand(g, Bear, player);
            }, 3);
            game.Say("Reveal it");
            Finish(game);
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Hand.Count)), Is.EqualTo("0 1 0"));
        }

        [Test]
        public void KinshipThatIsAboutManyCreatures()
        {
            CardInstance mine = null, theirs = null;
            void Prepare(TestGame g) => (mine, theirs) = (g.Put(1, Bear), g.Put(0, Bear));
            var (game, weavers, _) = Upkeep("Waterspout Weavers", Creature("{U}", "Wizard"), Prepare);
            game.Say("Reveal it");
            Assert.That((weavers.HasKeyword("Flying"), mine.HasKeyword("Flying"), theirs.HasKeyword("Flying")), Is.EqualTo((true, true, false)));

            CardInstance consul;
            (game, consul, _) = Upkeep("Pyroclast Consul", Creature("{R}", "Elemental"), Prepare);
            game.Say("Reveal it");
            Assert.That(Zones(consul, mine, theirs), Is.EqualTo("Battlefield Graveyard Graveyard"));
            Assert.That(consul.DamageMarked, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Radiance

        /// <summary>Green, green, green and white, red, and colorless. The second and the fourth are an opponent's.</summary>
        private static CardInstance[] Colors(TestGame game, int toughness = 3) => new[]
        {
            game.Put(0, Creature("{G}", "Beast", 2, toughness)), game.Put(1, Creature("{1}{G}", "Bear", 2, toughness)), game.Put(0, Creature("{G}{W}", "Elf", 2, toughness)),
            game.Put(1, Creature("{R}", "Goblin", 2, toughness)), game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 2, toughness))
        };

        private static string Damage(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone == ZoneType.Battlefield ? c.DamageMarked.ToString() : "x"));

        [Test]
        public void RadianceReachesEveryCreatureThatSharesAColor()
        {
            var game = EmptyHands();
            var embermage = game.Put(0, Real("Wojek Embermage"));
            var all = Colors(game);
            // "All creatures that share a color are affected, even your own."
            game.Use(0, embermage, "damage", On(all[0]));
            game.ResolveStack();
            Assert.That((Damage(all), Damage(embermage)), Is.EqualTo(("1 1 1 0 0", "0")));

            // "A green-white creature shares a color with creatures that are green, white, green-white, red-white, black-green, and so on."
            var knight = game.Put(1, Creature("{R}{W}", "Knight", 2, 3));
            embermage.IsTapped = false;
            game.Use(0, embermage, "damage", On(all[2]));
            game.ResolveStack();
            Assert.That((Damage(all), Damage(knight)), Is.EqualTo(("2 2 2 0 0", "1")));
        }

        [Test]
        public void RadianceOfAColorlessCreatureIsOnlyAboutItself()
        {
            // "A colorless creature shares a color with nothing, not even other colorless creatures."
            var game = EmptyHands();
            var all = Colors(game);
            var other = game.Put(1, MockDecks.Card("Construct", "{3}", "Artifact Creature — Construct", "", 2, 3));
            game.Resolve(0, Real("Cleansing Beam"), "RRRRR", On(all[4]));
            Assert.That((Damage(all), Damage(other)), Is.EqualTo(("0 0 0 0 2", "0")));
        }

        [Test]
        public void RadianceLooksAtTheColorsWhenItResolves()
        {
            // "You check which creatures share a color with the target when the spell resolves."
            var game = EmptyHands();
            var all = Colors(game);
            game.Cast(0, Real("Cleansing Beam"), "RRRRR", On(all[0]));
            var late = game.Put(1, Creature("{G}", "Snake", 1, 3));
            game.Cast(0, Instant("Target creature becomes blue until end of turn."), "G", On(all[1]));
            game.ResolveStack();
            Assert.That((Damage(all), Damage(late)), Is.EqualTo(("2 0 2 0 0", "2")));
        }

        [Test]
        public void RadianceHasOnlyOneTarget()
        {
            // "If that creature leaves the battlefield or otherwise becomes an illegal target, the entire spell doesn't resolve."
            var game = EmptyHands();
            var all = Colors(game);
            game.Cast(0, Real("Cleansing Beam"), "RRRRR", On(all[0]));
            game.Engine.MoveCard(all[0], ZoneType.Hand);
            game.ResolveStack();
            Assert.That(Damage(all), Is.EqualTo("x 0 0 0 0"));

            // Another creature that cannot be targeted is affected all the same.
            var shy = game.Put(1, MockDecks.Creature("Shy One", "{G}", "Elf", 1, 3, "Hexproof"));
            game.Resolve(0, Real("Cleansing Beam"), "RRRRR", On(all[1]));
            Assert.That((Damage(all), Damage(shy)), Is.EqualTo(("x 2 2 0 0", "2")));
        }

        [Test]
        public void BrightflameGainsLifeForTheDamageThatWasDealt()
        {
            var game = EmptyHands();
            var all = Colors(game, 4);
            game.Put(1, MockDecks.Creature("Guarded", "{G}", "Elf", 1, 4, "Protection from red"));
            var brightflame = InHand(game, Real("Brightflame"));
            game.GiveMana(0, "RRRWWCC");
            // "You don't gain life for any damage that was prevented."
            game.Submit(new CastSpell(0, brightflame.InstanceId, targets: new[] { On(all[0]) }, x: 3));
            game.ResolveStack();
            Assert.That((Damage(all), game.Player(0).Life), Is.EqualTo(("3 3 3 0 0", 49)));
        }

        [Test]
        public void BathInLightChoosesTheColorAsItResolves()
        {
            // "The color you choose as the spell resolves has nothing to do with the color or colors shared by the affected creatures."
            var game = EmptyHands();
            var all = Colors(game);
            game.Cast(0, Real("Bathe in Light"), "WW", On(all[0]));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.ResolveStack("red");
            game.AssertRejected(new CastSpell(0, InHand(game, LightningBolt).InstanceId, targets: new[] { On(all[1]) }), "");
            game.GiveMana(0, "RR");
            foreach (var card in new[] { all[0], all[1], all[2] }) Assert.That(Targeting.GetLegalTargets(TargetSpec.AnyTarget, new EffectContext(game.State, InHand(game, LightningBolt), 0)).Contains(On(card)), Is.False, card.Name);
            game.Resolve(0, LightningBolt, "R", On(all[3]));
            Assert.That(all[3].Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void RadianceThatHelpsOrHinders()
        {
            var game = EmptyHands();
            var all = Colors(game);
            foreach (var card in all) card.IsTapped = true;
            game.Resolve(0, Real("Rally the Righteous"), "RWC", On(all[2]));
            Assert.That((string.Join(" ", all.Select(c => c.IsTapped)), Sizes(all)), Is.EqualTo(("False False False True True", "4/3 4/3 4/3 2/3 2/3")));

            game.Resolve(0, Real("Wojek Siren"), "W", On(all[3]));
            Assert.That(Sizes(all), Is.EqualTo("4/3 4/3 4/3 3/4 2/3"));

            foreach (var card in all) card.SummoningSickness = true;
            game.Resolve(0, Real("Surge of Zeal"), "R", On(all[1]));
            Assert.That(string.Join(" ", all.Select(c => c.HasKeyword("Haste"))), Is.EqualTo("True True True False False"));
        }

        [Test]
        public void InciteHysteriaKeepsThoseThatWereMeant()
        {
            // "It doesn't matter if those creatures change colors before blockers are declared."
            var game = EmptyHands();
            var all = Colors(game);
            game.Resolve(0, Real("Incite Hysteria"), "RCC", On(all[1]));
            game.Resolve(0, Instant("Target creature becomes blue until end of turn."), "G", On(all[1]));
            var late = game.Put(1, Creature("{G}", "Snake", 1, 3));
            game.Attack((all[0], GameTarget.Player(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(all[1].InstanceId, all[0].InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(late.InstanceId, all[0].InstanceId), new BlockDeclaration(all[3].InstanceId, all[0].InstanceId)));
        }

        [Test]
        public void WojekApothecaryShieldsEachOfThem()
        {
            var game = EmptyHands();
            var apothecary = game.Put(0, Real("Wojek Apothecary"));
            var all = Colors(game);
            game.Use(0, apothecary, "Prevent", On(all[0]));
            game.ResolveStack();
            game.Resolve(0, Real("Cleansing Beam"), "RRRRR", On(all[0]));
            Assert.That(Damage(all), Is.EqualTo("1 1 1 0 0"), "One of the two damage is prevented for each.");
            game.Resolve(0, Real("Cleansing Beam"), "RRRRR", On(all[0]));
            Assert.That(Damage(all), Is.EqualTo("x x x 0 0"));
        }

        [Test]
        public void LeaveNoTraceIsAboutEnchantments()
        {
            var game = EmptyHands();
            CardInstance Put(int player, string cost, string type = "Enchantment") => game.Put(player, MockDecks.Card("Thing", cost, type, ""));
            var things = new[] { Put(1, "{G}"), Put(0, "{G}{U}"), Put(1, "{U}"), Put(0, "{G}", "Artifact"), Put(1, "{2}") };
            game.AssertRejected(new CastSpell(0, InHand(game, Real("Leave No Trace")).InstanceId, targets: new[] { On(things[3]) }), "");
            game.Resolve(0, Real("Leave No Trace"), "WW", On(things[0]));
            Assert.That(Zones(things), Is.EqualTo("Graveyard Graveyard Battlefield Battlefield Battlefield"));
        }
    }
}

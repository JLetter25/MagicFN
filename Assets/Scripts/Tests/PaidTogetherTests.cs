using System.Linq;
using Commander.Core.Cards;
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
    /// Any number of additional costs can be paid for one spell, but no more than one cost that takes the place of its mana cost (118.9a, 601.2b): kicker with casualty, flashback with kicker,
    /// squad with miracle, and a replicate cost of the spell with one that another card gives to it.
    /// </summary>
    public sealed class PaidTogetherTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") => MockDecks.Card(name, cost, "Creature — " + type, text, power, toughness);
        private static CardDefinition Ogre => Creature("Ogre", "{2}{R}", 3, 3, "Ogre");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");

        /// <summary>Starts to cast a card and tells the ways that are offered.</summary>
        private static string[] Begin(TestGame game, CardInstance card, string mana)
        {
            game.GiveMana(card.OwnerId, mana);
            game.Submit(new CastSpell(card.OwnerId, card.InstanceId));
            Assert.That(game.State.PendingChoice?.Type, Is.EqualTo(ChoiceType.CastingOption));
            return game.Options.Where(o => o != "Cancel").ToArray();
        }

        private static string[] Begin(TestGame game, string name, string mana) => Begin(game, game.Put(0, Real(name), ZoneType.Hand), mana);

        private static int[] Life(TestGame game) => game.State.Players.Select(p => p.Life).ToArray();

        // ---------------------------------------------------------------- Kicker with casualty

        [Test]
        public void ASpellCanBeKickedAndCopiedByCasualty()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            var ogre = game.Put(0, Ogre);
            var ways = Begin(game, "Burst Lightning", "RCCCC");
            Assert.That(ways, Is.EqualTo(new[]
            {
                "Normally for {R}", "Kicker ({4} more)", "Casualty (sacrifice a creature with power 2 or greater)", "Kicker ({4} more) + Casualty (sacrifice a creature with power 2 or greater)"
            }));
            game.Choose(ChoiceType.CastingOption, "Kicker ({4} more) + Casualty");
            game.Say(game.Player(1).Name, "Sacrifice Ogre");
            Assert.That((ogre.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 0)));

            // The copy is kicked as well, and it resolves first.
            game.ResolveStack(game.Player(2).Name);
            Assert.That(Life(game), Is.EqualTo(new[] { 40, 36, 36, 40 }));
        }

        [Test]
        public void KickerAloneIsNoCasualty()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            var ogre = game.Put(0, Ogre);
            Begin(game, "Burst Lightning", "RCCCC");
            game.Choose(1);
            game.Choose(ChoiceType.Target, game.Player(1).Name);
            game.ResolveStack();
            Assert.That(Life(game), Is.EqualTo(new[] { 40, 36, 40, 40 }));
            Assert.That(ogre.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ASpellThatWasKickedTogetherWithSomethingElseWasKicked()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            game.Put(0, Ogre);
            var hallar = game.Put(0, Real("Hallar, the Firefletcher"));
            var gecko = game.Put(0, Real("Vine Gecko"));
            // Vine Gecko makes the first kicked spell of a turn cheaper.
            Begin(game, "Burst Lightning", "RCCC");
            game.Choose(3);
            game.Say(game.Player(1).Name, "Sacrifice Ogre");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            while (game.State.PendingChoice?.Type == ChoiceType.TriggerOrder) game.Choose(0);
            game.ResolveStack(game.Player(1).Name);
            // Hallar gets one counter and deals 1 damage to each opponent. The copy was not cast.
            Assert.That((hallar.GetCounters(CounterType.PlusOnePlusOne), gecko.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((1, 1)));
            Assert.That(Life(game), Is.EqualTo(new[] { 40, 31, 39, 39 }));
        }

        [Test]
        public void EachCostNeedsACreatureOfItsOwn()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            var (first, second) = (game.Put(0, Ogre), game.Put(0, Ogre));
            var hand = game.Player(0).Hand.Count;
            Assert.That(Begin(game, "Deadly Dispute", "BC"), Is.EqualTo(new[] { "Normally for {1}{B}", "Casualty (sacrifice a creature with power 2 or greater)" }));
            game.Choose(ChoiceType.CastingOption, "Casualty");
            game.Say("Sacrifice Ogre", "Sacrifice Ogre");
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            game.ResolveStack();
            Assert.That((game.Named(0, "Treasure").Count, game.Player(0).Hand.Count - hand), Is.EqualTo((2, 4)));
        }

        [Test]
        public void WhatIsSacrificedForTheSpellCannotPayForCasualty()
        {
            var game = new TestGame().Main();
            var anhelo = game.Put(0, Real("Anhelo, the Painter"));
            var ogre = game.Put(0, Ogre);
            Begin(game, "Deadly Dispute", "BC");
            game.Choose(ChoiceType.CastingOption, "Casualty");
            // Anhelo has power 1, so the Ogre is needed for casualty and Anhelo for the other cost.
            game.Say("Sacrifice Anhelo");
            Assert.That(game.Options.Count(o => o.StartsWith("Sacrifice")), Is.EqualTo(1));
            game.Say("Sacrifice Ogre");
            game.ResolveStack();
            // Without Anhelo the spell has no casualty as it becomes cast.
            Assert.That((anhelo.Zone, ogre.Zone, game.Named(0, "Treasure").Count), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void OneOfTwoCostsHasToBePaidWithEverythingElse()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            var (first, second) = (game.Put(0, Ogre), game.Put(0, Ogre));
            var (bear, other) = (game.Put(1, Bear), game.Put(1, Bear));
            var ways = Begin(game, "Bone Shards", "B");
            Assert.That(ways.Length, Is.EqualTo(4), string.Join(" | ", ways));
            Assert.That(ways.Any(w => w.StartsWith("Normally")), Is.False);
            game.Choose(ChoiceType.CastingOption, ways.Single(w => w.Contains("Casualty") && !w.ToLowerInvariant().Contains("discard")));
            game.Say("Bear", "Sacrifice Ogre", "Sacrifice Ogre");
            game.ResolveStack("Bear");
            Assert.That(new[] { first, second, bear, other }.Count(c => c.Zone == ZoneType.Graveyard), Is.EqualTo(3), "The copy may keep its target.");
        }

        // ---------------------------------------------------------------- One cost that takes the place of the mana cost

        [Test]
        public void AnOverloadedSpellCanHaveCasualty()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Anhelo, the Painter"));
            game.Put(0, Ogre);
            var bears = Enumerable.Range(1, 3).Select(p => game.Put(p, Bear)).ToList();
            var ways = Begin(game, "Cyclonic Rift", "UCCCCCC");
            Assert.That(ways, Is.EqualTo(new[]
            {
                "Normally for {1}{U}", "Overload {6}{U}", "Casualty (sacrifice a creature with power 2 or greater)", "Overload {6}{U} + Casualty (sacrifice a creature with power 2 or greater)"
            }));
            game.Choose(3);
            // It has no targets.
            game.Say("Sacrifice Ogre");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The spell and its copy.");
            game.PassAround();
            Assert.That(bears.All(b => b.Zone == ZoneType.Hand), Is.True, "The copy is overloaded, too.");
        }

        [Test]
        public void AFreeSpellCanHaveCasualty()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Anhelo, the Painter"), isCommander: true);
            game.Put(0, Ogre);
            game.Cast(1, Sorcery("You gain 3 life.", "{R}"), "R");
            game.Cast(1, Instant("You gain 5 life.", "{R}"), "R");
            var guard = game.Put(0, Real("Fierce Guardianship"), ZoneType.Hand);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Submit(new CastSpell(0, guard.InstanceId));
            game.Choose(ChoiceType.CastingOption, "Without paying its mana cost + Casualty");
            game.Say("5 life", "Sacrifice Ogre");
            game.ResolveStack("3 life");
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "The spell and its copy counter one each.");
        }

        [Test]
        public void MiracleAndSquadGoTogether()
        {
            // "If you cast Zephyrim for its miracle cost, you may also choose to pay its squad cost one or more times."
            var game = new TestGame().Main(1);
            game.PutOnTop(0, Real("Zephyrim"));
            game.GiveMana(0, "WCCCCC");
            ((IGameEffects)game.Engine).DrawCards(0, 1);
            game.Notice();
            game.Say("Reveal it");
            game.ResolveStack();
            game.Say("Cast", "Squad", "2");
            game.ResolveStack();
            Assert.That((game.Named(0, "Zephyrim").Count, game.Player(0).ManaPool.Total), Is.EqualTo((3, 0)));
        }

        [TestCase("Past in Flames")]
        [TestCase("Snapcaster Mage")]
        [TestCase("Lier, Disciple of the Drowned")]
        [TestCase("Underworld Breach")]
        public void OnlyOneCostTakesThePlaceOfTheManaCost(string from)
        {
            // "If you cast a spell with flashback, you can't pay any alternative costs such as overload costs. You can pay additional costs such as kicker costs."
            var game = new TestGame().Main();
            var isEscape = from == "Underworld Breach";
            var rift = game.Put(0, Real("Cyclonic Rift"), ZoneType.Graveyard);
            var burst = game.Put(0, Real("Burst Lightning"), ZoneType.Graveyard);
            for (var i = 0; i < 6; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(1, Bear);
            if (from == "Past in Flames") game.Resolve(0, Real(from), "RCCC");
            else game.Put(0, Real(from));
            CardInstance[] flashed = { rift, burst };
            foreach (var card in flashed)
            {
                if (from == "Snapcaster Mage")
                {
                    game.Resolve(0, Real(from), "UC");
                    if (game.State.PendingChoice != null) game.Say(card.Name);
                    game.ResolveStack();
                }
                game.GiveMana(0, "UUURRRRCCCCCCCC");
                game.Submit(new CastSpell(0, card.InstanceId));
                if (card == burst)
                {
                    Assert.That(game.Options.Where(o => o != "Cancel"), Is.EqualTo(isEscape
                        ? new[] { "Escape for {R}, exile three other cards from your graveyard", "Escape + Kicker for {4}{R}, exile three other cards from your graveyard" }
                        : from.StartsWith("Lier") ? new[] { "Flashback {R}", "Kicker ({4} more) + Flashback {R}" }
                        : new[] { "Flashback for {R}", "Flashback + Kicker for {4}{R}" }));
                    game.Choose(ChoiceType.CastingOption, "Kicker");
                }
                game.Say(card == burst ? game.Player(1).Name : "Bear");
                if (isEscape) game.Say("Bear", "Bear", "Bear");
                game.ResolveStack();
                Assert.That(card.Zone, Is.EqualTo(isEscape ? ZoneType.Graveyard : ZoneType.Exile), card.Name);
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void AFreeSpellCanBeKicked()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Omniscience"));
            var bear = game.Put(1, Bear);
            var hand = game.Player(0).Hand.Count;
            var roil = game.Put(0, Real("Into the Roil"), ZoneType.Hand);
            var ways = Begin(game, roil, "UC");
            Assert.That(ways.Length, Is.EqualTo(3), string.Join(" | ", ways));
            game.Choose(ChoiceType.CastingOption, "Kicker for {1}{U}");
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Hand.Count - hand, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Hand, 1, 0)));
        }

        [TestCase("Laughing Mad", "RCCC")]
        [TestCase("Rite of Oblivion", "WBCC")]
        public void FlashbackStillNeedsTheOtherCosts(string name, string mana)
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real(name), ZoneType.Graveyard);
            foreach (var other in game.Player(0).Hand.ToList()) game.Engine.MoveCard(other, ZoneType.Exile);
            game.Put(1, Rock);
            game.GiveMana(0, mana);
            game.AssertRejected(new CastSpell(0, card.InstanceId), "");
            var paid = name == "Laughing Mad" ? game.Put(0, Rock, ZoneType.Hand) : game.Put(0, Rock);
            game.Submit(new CastSpell(0, card.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(ChoiceType.Target == game.State.PendingChoice.Type ? game.Options.FindIndex(o => o.Contains(game.Player(1).Name)) : 0);
            Assert.That(paid.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Costs that are paid several times

        [Test]
        public void TwoReplicateAbilitiesCountTogether()
        {
            // "You may use either ability, or both abilities, to replicate the spell."
            var game = new TestGame().Main();
            game.Put(0, Real("Djinn Illuminatus"));
            var rocks = Enumerable.Range(1, 5).Select(n => game.Put(1, MockDecks.Card("Rock " + n, "{2}", "Artifact", ""))).ToList();
            var ways = Begin(game, "Shattering Spree", "RRRR");
            Assert.That(ways, Is.EqualTo(new[] { "Normally for {R}", "Replicate ({R} more)", "Replicate ({R} more) + Replicate ({R} more)" }));
            game.Choose(2);
            // One of them once and the other one twice.
            game.Say("1", "2", "Rock 1");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            game.PassAround();
            game.Say("Rock 2", "Rock 3", "Rock 4");
            game.ResolveStack();
            Assert.That(rocks.Select(r => r.Zone == ZoneType.Graveyard), Is.EqualTo(new[] { true, true, true, true, false }));
        }

        [Test]
        public void EveryCostHasANumberOfItsOwn()
        {
            // Multikicker twice and replicate once: "the value of X in the spell's replicate cost will be the same as the value of X you chose for its mana cost."
            var game = new TestGame().Main();
            game.Put(0, Real("Djinn Illuminatus"));
            var ways = Begin(game, "Comet Storm", "RRRRCCCCCC");
            Assert.That(ways, Is.EqualTo(new[] { "Normally for {X}{R}{R}", "Kicker ({1} more)", "Replicate ({X}{R}{R} more)", "Kicker ({1} more) + Replicate ({X}{R}{R} more)" }));
            game.Choose(3);
            // The mana is enough to replicate it once.
            game.Say("X = 1", "2");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(10), "Mana is only spent at the end.");
            game.Say(game.Player(1).Name, game.Player(2).Name, game.Player(3).Name);
            // {X}{R}{R}, twice {1}, and once {X}{R}{R}.
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.ResolveStack("Keep P1", "Keep P2", "Keep P3");
            Assert.That(Life(game), Is.EqualTo(new[] { 40, 38, 38, 38 }));
        }

        // ---------------------------------------------------------------- What asks how a spell was cast

        [Test]
        public void VerazolCopiesAKickedSpell()
        {
            var game = new TestGame().Main();
            var verazol = game.Put(0, Real("Verazol, the Split Current"), ZoneType.Hand);
            game.GiveMana(0, "GUCCC");
            game.Submit(new CastSpell(0, verazol.InstanceId, x: 3));
            game.ResolveStack();
            Assert.That(verazol.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(5), "One for each mana that was spent.");
            var (first, second) = (game.Put(1, Bear), game.Put(2, Ogre));
            game.Cast(0, Real("Into the Roil"), "UC", On(first));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "It was not kicked.");
            game.ResolveStack();
            game.Engine.MoveCard(first, ZoneType.Battlefield);
            var hand = game.Player(0).Hand.Count;
            Begin(game, "Into the Roil", "UUCC");
            game.Say("Kicker", "Bear");
            game.ResolveStack("Yes", "Ogre");
            Assert.That((first.Zone, second.Zone, verazol.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, 3)));
            Assert.That(game.Player(0).Hand.Count - hand, Is.EqualTo(2), "The copy is kicked as well.");
        }

        [Test]
        public void SomeManaIsOnlyForKickedSpells()
        {
            var game = new TestGame().Main();
            var druid = game.Put(0, Real("Elfhame Druid"));
            var option = druid.Effective.ManaOptions.ToList().FindIndex(o => o.Produces.Count == 2);
            game.Submit(new TapForMana(0, druid.InstanceId, option));
            game.Put(1, Bear);
            // Two green mana for a kicked spell, and one blue mana.
            game.GiveMana(0, "U");
            var roil = game.Put(0, TestCards.Instant("Kicker {2}\nReturn target nonland permanent to its owner's hand. If this spell was kicked, draw a card.", "{U}"), ZoneType.Hand);
            var plain = game.Put(0, TestCards.Instant("Return target nonland permanent to its owner's hand.", "{1}{U}"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, plain.InstanceId), "mana");
            game.Submit(new CastSpell(0, roil.InstanceId, option: "Kicker"));
            game.Say("Bear");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void FlashbackIsCheaperWithCatalystStone()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Catalyst Stone"));
            var (mad, burst) = (game.Put(0, Real("Laughing Mad"), ZoneType.Graveyard), game.Put(0, Real("Burst Lightning"), ZoneType.Graveyard));
            game.Put(0, Rock, ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, mad.InstanceId));
            game.Say("Rock");
            game.ResolveStack();
            Assert.That((mad.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 0)));
            // Also for flashback that another card gives, together with kicker.
            game.Put(0, Real("Lier, Disciple of the Drowned"));
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, burst.InstanceId, option: "Kicker + Flashback"));
            game.Say(game.Player(1).Name);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total), Is.EqualTo((36, 0)));

            // Opponents pay more.
            var other = game.Put(1, Real("Laughing Mad"), ZoneType.Graveyard);
            while (game.State.PriorityPlayerId != 1) game.Pass();
            game.GiveMana(1, "RCCCC");
            game.AssertRejected(new CastSpell(1, other.InstanceId), "mana");
            game.GiveMana(1, "C");
            game.Submit(new CastSpell(1, other.InstanceId));
        }
    }
}

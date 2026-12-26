using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Real cards with lists such as "a creature or basic land card", in which each part has words of its own. The land has to be basic, and the
    /// creature does not.
    /// </summary>
    public sealed class NounListTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Card(string name, string cost, string typeLine) => MockDecks.Card(name, cost, typeLine, typeLine == "Land" ? "{T}: Add {C}." : "");
        private static CardDefinition Beast(string name, string typeLine, int power, int toughness, string text = "") => MockDecks.Card(name, "{1}{R}", typeLine, text, power, toughness);

        private static void PlayersPassUntil(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static bool CanCast(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        /// <summary>The names of the cards that the open question offers, in the order of the alphabet.</summary>
        private static string Offered(TestGame game) =>
            string.Join(", ", game.State.PendingChoice.Options.Select(o => o.CardId ?? (o.Target.IsNone ? null : o.Target.CardId)).Where(id => id != null).Select(id => game.State.GetCard(id.Value).Name).Distinct().OrderBy(n => n));

        // ---- Spells ----

        [Test]
        public void MysticForgeOffersColoredArtifactsAndColorlessCreatures()
        {
            var game = new TestGame().Main(0);
            game.Put(0, Real("Mystic Forge"));
            game.GiveMana(0, "WWWWCCCC");

            Assert.That(CanCast(game, game.PutOnTop(0, Card("White Relic", "{W}", "Artifact"))), Is.True, "a white artifact");
            Assert.That(CanCast(game, game.PutOnTop(0, Card("Plain Relic", "{2}", "Artifact"))), Is.True, "a colorless artifact");
            Assert.That(CanCast(game, game.PutOnTop(0, MockDecks.Card("Drone", "{3}", "Creature — Eldrazi", "", 3, 3))), Is.True, "a colorless creature");
            Assert.That(CanCast(game, game.PutOnTop(0, MockDecks.Card("Knight", "{W}", "Creature — Knight", "", 2, 2))), Is.False, "a white creature");
        }

        [TestCase("Gandalf the White", true, false)]
        [TestCase("Liberator, Urza's Battlethopter", false, true)]
        public void TheseSpellsCanBeCastInTheTurnOfSomebodyElse(string name, bool aLegend, bool aColorlessCreature)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real(name));
            PlayersPassUntil(game, 0);
            game.GiveMana(0, "WWWWCCCC");

            Assert.That(CanCast(game, game.Put(0, Card("White Relic", "{W}", "Artifact"), ZoneType.Hand)), Is.True, "an artifact that is neither legendary nor colorless");
            Assert.That(CanCast(game, game.Put(0, MockDecks.Card("Hero", "{W}", "Legendary Creature — Human", "", 2, 2), ZoneType.Hand)), Is.EqualTo(aLegend), "a legendary creature");
            Assert.That(CanCast(game, game.Put(0, MockDecks.Card("Drone", "{3}", "Creature — Eldrazi", "", 3, 3), ZoneType.Hand)), Is.EqualTo(aColorlessCreature), "a colorless creature");
            Assert.That(CanCast(game, game.Put(0, MockDecks.Card("Knight", "{W}", "Creature — Knight", "", 2, 2), ZoneType.Hand)), Is.False, "any other creature");
        }

        // ---- Searching ----

        /// <summary>A library with one of everything that these cards look for, and with some cards that they must not offer.</summary>
        private static TestGame WithLibrary()
        {
            var game = new TestGame().Main(0);
            Effects(game).MoveCards(game.Player(0).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            foreach (var card in new[]
            {
                MockDecks.BasicLand('W'), Card("Tower", "", "Land"), Card("Gate", "", "Land — Gate"), Card("Cave", "", "Land — Cave"),
                MockDecks.Creature("Bird", "{W}", "Bird", 1, 1), MockDecks.Creature("Ox", "{W}", "Ox", 2, 2),
            }) game.PutOnTop(0, card);
            return game;
        }

        /// <summary>Goes on to the first question that offers cards.</summary>
        private static string FirstOffer(TestGame game)
        {
            for (var i = 0; i < 20 && game.State.PendingChoice?.Type != ChoiceType.Card; i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }
            return Offered(game);
        }

        [TestCase("Circuitous Route", "3G", "Gate, Plains")]
        [TestCase("Explore the Underdark", "4G", "Gate, Plains")]
        [TestCase("Open the Gates", "G", "Gate, Plains")]
        [TestCase("Scampering Surveyor", "4", "Cave, Plains")]
        [TestCase("Sazh Katzroy", "3G", "Bird, Plains")]
        public void OnlyTheLandHasToBeBasic(string name, string mana, string offer)
        {
            var game = WithLibrary();
            game.Cast(0, Real(name), mana.Replace("3", "CCC").Replace("4", "CCCC"));

            Assert.That(FirstOffer(game), Is.EqualTo(offer));
        }

        [Test]
        public void NavigationOrbFindsAGateAndABasicLand()
        {
            var game = WithLibrary();
            var orb = game.Put(0, Real("Navigation Orb"));
            game.GiveMana(0, "CC");
            game.Use(0, orb, "Search");
            game.ResolveStack("Gate", "Plains");

            Assert.That((game.Named(0, "Gate").Count + game.Named(0, "Plains").Count, game.Player(0).Hand.Count(c => c.Name == "Gate" || c.Name == "Plains")), Is.EqualTo((1, 1)));
        }

        [Test]
        public void TheHuntsmansRedemptionFindsAnyCreature()
        {
            var game = WithLibrary();
            var saga = game.Put(0, Real("The Huntsman's Redemption"));
            game.Put(0, Bear);
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            game.Notice();
            game.ResolveStack();
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            game.Notice();
            game.ResolveStack("Sacrifice", "Beast");

            Assert.That(Offered(game), Is.EqualTo("Bird, Ox, Plains"));
        }

        [Test]
        public void AcclaimedContenderFindsAnyKnightAuraOrEquipmentButOnlyLegendaryArtifacts()
        {
            var game = new TestGame().Main(0);
            game.Put(0, MockDecks.Creature("Knight Friend", "{W}", "Knight", 2, 2));
            foreach (var card in new[]
            {
                MockDecks.Creature("Knight", "{W}", "Knight", 2, 2), Card("Sword", "{1}", "Artifact — Equipment"), Card("Relic", "{1}", "Artifact"), Card("Crown", "{1}", "Legendary Artifact"),
                MockDecks.Card("Blessing", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1."),
            }) game.PutOnTop(0, card);
            game.Cast(0, Real("Acclaimed Contender"), "WCC");

            Assert.That(FirstOffer(game), Is.EqualTo("Blessing, Crown, Knight, Sword"));
        }

        [Test]
        public void KamahlsDruidicVowPutsAnyLandAndOnlyLegendaryPermanentsOntoTheBattlefield()
        {
            var game = new TestGame().Main(0);
            game.Put(0, MockDecks.Card("Legend", "{G}", "Legendary Creature — Elf", "", 1, 1));
            foreach (var card in new[]
            {
                Card("Tower", "", "Land"), MockDecks.Creature("Ox", "{W}", "Ox", 2, 2), MockDecks.Card("Hero", "{W}{W}", "Legendary Creature — Human", "", 2, 2),
                MockDecks.Card("Tale", "{W}", "Legendary Sorcery", "Draw a card."), MockDecks.Card("Giant Hero", "{5}{W}", "Legendary Creature — Giant", "", 5, 5),
            }) game.PutOnTop(0, card);
            var vow = game.Put(0, Real("Kamahl's Druidic Vow"), ZoneType.Hand);
            game.GiveMana(0, "GGCCCCC");
            game.Submit(new CastSpell(0, vow.InstanceId, x: 5));

            Assert.That(FirstOffer(game), Is.EqualTo("Hero, Tower"), "The giant costs more than five, and a sorcery is not a permanent.");
        }

        // ---- Targets ----

        /// <summary>A board of the opponent with permanents of all kinds.</summary>
        private static TestGame WithBoard(out List<CardInstance> tapped)
        {
            var game = new TestGame().Main(0);
            game.Put(1, Card("Relic", "{1}", "Artifact"));
            game.Put(1, MockDecks.Card("Law", "{1}{W}", "Enchantment", "Players can't gain life."));
            game.Put(1, Beast("Flyer", "Creature — Drake", 2, 2, "Flying"));
            game.Put(1, Beast("Walker", "Creature — Ox", 2, 2));
            game.Put(1, Beast("Giant", "Creature — Giant", 5, 5));
            tapped = new List<CardInstance> { game.Put(1, Card("Used Relic", "{1}", "Artifact")), game.Put(1, Beast("Tired Ox", "Creature — Ox", 2, 2)) };
            foreach (var card in tapped) Effects(game).SetTapped(card.InstanceId, true);
            return game;
        }

        [TestCase("Broken Wings", "GCC", "Flyer, Law, Relic, Used Relic")]
        [TestCase("Atraxa's Fall", "GC", "Flyer, Law, Relic, Used Relic")]
        [TestCase("Spider Food", "GCC", "Flyer, Law, Relic, Used Relic")]
        [TestCase("Exorcise", "WC", "Giant, Law, Relic, Used Relic")]
        public void OnlyTheCreatureNeedsWhatFollows(string name, string mana, string offer)
        {
            var game = WithBoard(out _);
            game.Cast(0, Real(name), mana);

            Assert.That(Offered(game), Is.EqualTo(offer));
        }

        [TestCase("Vivien Reid", 1, "Flyer, Law, Relic, Used Relic")]
        [TestCase("Nahiri, the Harbinger", 1, "Law, Tired Ox, Used Relic")]
        public void ThePlaneswalkersFindTheSameTargets(string name, int ability, string offer)
        {
            var game = WithBoard(out _);
            var walker = game.Put(0, Real(name));
            Effects(game).AddCounters(walker.InstanceId, CounterType.Loyalty, 5);
            game.Submit(new ActivateAbility(0, walker.InstanceId, ability));

            Assert.That(Offered(game), Is.EqualTo(offer));
        }

        [Test]
        public void YojimboExilesArtifactsAndEnchantmentsThatAreNotTapped()
        {
            var game = WithBoard(out _);
            game.Cast(0, Real("Summon: Yojimbo"), "WCCC");
            game.ResolveStack();

            Assert.That(Offered(game), Is.EqualTo("Law, Relic, Tired Ox, Used Relic"));
        }

        [Test]
        public void SatsukiReturnsASagaThatIsNoCreature()
        {
            var game = new TestGame().Main(0);
            game.Put(0, MockDecks.Card("Story", "{G}", "Enchantment — Saga", "(As this Saga enters and after your draw step, add a lore counter.)\nI, II, III — You gain 1 life."));
            game.Put(0, MockDecks.Card("Nymph", "{G}", "Enchantment Creature — Nymph", "", 2, 2));
            game.Put(0, MockDecks.Card("Law", "{1}{W}", "Enchantment", "Players can't gain life."));
            game.Put(0, Bear);
            var satsuki = game.Put(0, Real("Satsuki, the Living Lore"));
            Effects(game).Destroy(new List<int> { satsuki.InstanceId });
            game.Notice();
            for (var i = 0; i < 5 && game.State.PendingChoice.Type != ChoiceType.Target; i++) game.Choose(0);

            Assert.That(Offered(game), Is.EqualTo("Nymph, Story"));
        }

        [Test]
        public void SorinDestroysCreaturesOfHisOwnSideAndOtherPlaneswalkers()
        {
            var game = WithBoard(out _);
            game.Put(1, MockDecks.Card("Rival", "{3}", "Legendary Planeswalker — Rival", "+1: You gain 1 life."));
            var sorin = game.Put(0, Real("Sorin, Lord of Innistrad"));
            Effects(game).AddCounters(sorin.InstanceId, CounterType.Loyalty, 5);
            Effects(game).AddCounters(game.Named(1, "Rival").Single().InstanceId, CounterType.Loyalty, 3);
            game.Submit(new ActivateAbility(0, sorin.InstanceId, 2));

            Assert.That(Offered(game), Is.EqualTo("Flyer, Giant, Rival, Tired Ox, Walker"));
        }

        /// <summary>"If it's an enchanted creature or enchantment creature": the word "enchanted" belongs only to the first.</summary>
        [TestCase("an ordinary creature", false)]
        [TestCase("an enchanted creature", true)]
        [TestCase("an enchantment creature", true)]
        public void KarametrasBlessing(string what, bool isProtected)
        {
            var game = new TestGame().Main(0);
            var creature = game.Put(0, what == "an enchantment creature" ? MockDecks.Card("Nymph", "{G}", "Enchantment Creature — Nymph", "", 2, 2) : Bear);
            if (what == "an enchanted creature") Effects(game).Attach(game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1.")).InstanceId, creature.InstanceId);
            game.Resolve(0, Real("Karametra's Blessing"), "W", On(creature));

            Assert.That((creature.Effective.HasKeyword(Keyword.Hexproof), creature.Effective.HasKeyword(Keyword.Indestructible)), Is.EqualTo((isProtected, isProtected)));
        }

        // ---- "When you do" ----

        [Test]
        public void RiveteersOverlookFindsNothingWhenItIsGoneBefore()
        {
            var game = new TestGame().Main(0);
            var land = game.Put(0, Real("Riveteers Overlook"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Effects(game).MoveCards(new List<int> { land.InstanceId }, ZoneType.Exile);
            var life = game.Player(0).Life;
            game.Notice();
            game.ResolveStack();

            Assert.That((game.State.PendingChoice == null, game.Player(0).Life), Is.EqualTo((true, life)), "It was not sacrificed, so there is no search and no life.");
        }

        [Test]
        public void MinscAndBooDealNoDamageWithoutACreature()
        {
            var game = new TestGame().Main(0);
            var minsc = game.Put(0, Real("Minsc & Boo, Timeless Heroes"));
            Effects(game).AddCounters(minsc.InstanceId, CounterType.Loyalty, 3);
            game.Submit(new ActivateAbility(0, minsc.InstanceId, 1));
            game.ResolveStack();

            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 0)));
        }

        [Test]
        public void KappaTechWreckerExilesOnlyWhenItRemovesACounter()
        {
            var game = new TestGame().Main(0);
            game.Put(1, Card("Relic", "{1}", "Artifact"));
            var kappa = game.Put(0, Real("Kappa Tech-Wrecker"));
            game.Fight(kappa, GameTarget.Player(1));
            game.PassAround();
            for (var i = 0; i < 5 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.ResolveStack();
            }

            Assert.That((kappa.GetCounters("deathtouch"), game.Named(1, "Relic").Count), Is.EqualTo((0, 1)), "It was put here without its counter.");
        }

        // ---- All creature types ----

        /// <summary>Changeling is a keyword, and "all creature types" is not.</summary>
        [Test]
        public void SoulstoneSanctuaryIsAllCreatureTypesWithoutChangeling()
        {
            var game = new TestGame().Main(0);
            var land = game.Put(0, Real("Soulstone Sanctuary"));
            game.GiveMana(0, "CCCC");
            game.Use(0, land, "all creature types");
            game.ResolveStack();

            Assert.That((land.Effective.HasType("Goblin"), land.Effective.HasType("Land"), land.Effective.HasKeyword(Keyword.Vigilance), land.Effective.HasKeyword("Changeling")), Is.EqualTo((true, true, true, false)));
        }
    }
}

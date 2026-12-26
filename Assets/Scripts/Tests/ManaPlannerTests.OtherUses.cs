using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Mana from cards that are neither tapped nor sacrificed for it, and from those that do something else besides.
    public sealed partial class ManaPlannerTests
    {
        private const string Vivi = "Vivi Ornitier";

        /// <summary>Puts Vivi Ornitier in front of the player, whose power is the number of +1/+1 counters.</summary>
        private CardInstance PutVivi(int power)
        {
            var vivi = _game.Put(0, Find(Vivi));
            vivi.AddCounters(CounterType.PlusOnePlusOne, power);
            _game.State.Touch();
            return vivi;
        }

        // "{0}: Add X mana in any combination of {U} and/or {R}, where X is Vivi Ornitier's power. Activate only during your turn and only once each turn."
        [TestCase(3, "{U}{R}{R}", "")]
        [TestCase(3, "{2}{U}", "")]
        [TestCase(2, "{U}{R}{R}", null)]
        [TestCase(3, "{G}", null)]
        [TestCase(0, "{U}", null)]
        public void ViviMakesManaWithoutBeingTapped(int power, string cost, string used)
        {
            var vivi = PutVivi(power);
            vivi.SummoningSickness = true;
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(vivi.IsTapped, Is.False);
            _game.ResolveStack();
            if (used != null) Assert.That(Pay("{U}"), Is.Null, "Only once each turn.");
        }

        // "Whenever you cast a noncreature spell, put a +1/+1 counter on Vivi Ornitier": so it pays to wait with this mana.
        [Test]
        public void ViviWaitsUntilTheLandsAreNotEnough()
        {
            PutVivi(1);
            PutCards("Island; Mountain; Birds of Paradise");
            Assert.That(Pay(Spell("{U}{R}", "Sorcery")), Is.EqualTo("Island, Mountain"));
            _game.ResolveStack();
            Assert.That(Pay(Spell("{G}", "Sorcery")), Is.EqualTo("Birds of Paradise"));
            _game.ResolveStack();
            Assert.That(Mine(Vivi).Power, Is.EqualTo(3));
            Assert.That(Pay(Spell("{1}{U}{R}", "Sorcery")), Is.Empty);
        }

        [Test]
        public void ViviMakesNoManaInTheTurnOfAnotherPlayer()
        {
            PutVivi(3);
            _game.Main(1);
            Assert.That(ManaPlanner.CountAvailable(_game.State, _game.Player(0)), Is.Zero);
            _game.Main();
            Assert.That(ManaPlanner.CountAvailable(_game.State, _game.Player(0)), Is.EqualTo(3));
        }

        // Cryptolith Rite: "Creatures you control have "{T}: Add one mana of any color.""
        [Test]
        public void ViviCanBeTappedForManaBesides()
        {
            PutVivi(2);
            PutCards("Cryptolith Rite");
            Assert.That(Pay("{U}{R}{G}{G}"), Is.Null);
            Assert.That(Pay("{U}{R}{G}"), Is.EqualTo(Vivi));
        }

        // Convoke: "Your creatures can help cast this spell." Vivi is tapped for one mana and makes two.
        [Test]
        public void ViviCanHelpWithConvokeBesides()
        {
            PutVivi(2);
            Assert.That(Pay(MockDecks.Card("Test Convoke", "{2}{U}", "Sorcery", "Convoke\nYou gain 1 life.")), Is.EqualTo(Vivi));
            Assert.That(_game.Player(0).ManaPool.Total, Is.Zero);
        }

        // Propaganda: "Creatures can't attack you unless their controller pays {2} for each creature they control that's attacking you."
        [Test]
        public void ViviPaysForTheOwnAttack()
        {
            var vivi = PutVivi(2);
            PutCards("Propaganda", 1);
            _game.Attack((vivi, GameTarget.Player(1)));
            Assert.That((vivi.IsTapped, _game.State.Combat.Attackers.Count, _game.Player(0).ManaPool.Total), Is.EqualTo((true, 1, 0)));
        }

        // Rhystic Study: "Whenever an opponent casts a spell, you may draw a card unless that player pays {1}."
        [Test]
        public void ViviPaysForRhysticStudy()
        {
            PutVivi(1);
            PutCards("Rhystic Study", 1);
            _game.Resolve(0, Spell("{G}"), "G");
            Assert.That(_game.State.PendingChoice.PlayerId, Is.Zero);
            _game.Choose(ChoiceType.Payment, "Pay {1}");
            Assert.That(_game.State.PendingChoice, Is.Null);
            Assert.That(_game.Player(0).ManaPool.Total, Is.Zero);
        }

        // Pentad Prism: "Remove a charge counter from this artifact: Add one mana of any color." Druids' Repository has the same ability, and Mana Bloom adds
        // "Activate only once each turn."
        [TestCase("Pentad Prism", 2, "{W}{U}", 0)]
        [TestCase("Pentad Prism", 2, "{W}{U}{B}", null)]
        [TestCase("Pentad Prism; Swamp", 2, "{W}{B}", 1)]
        [TestCase("Pentad Prism; Swamp", 2, "{B}", 2)]
        [TestCase("Pentad Prism; Treasure", 1, "{G}", 0)]
        [TestCase("Druids' Repository", 5, "{W}{U}{B}{R}{G}", 0)]
        [TestCase("Mana Bloom", 5, "{G}", 4)]
        [TestCase("Mana Bloom", 5, "{G}{G}", null)]
        public void CountersAreTakenOffOneByOne(string cards, int before, string cost, int? after)
        {
            PutCards(cards);
            var source = Mine(cards.Split(';')[0]);
            // The Prism enters with a counter for each color that was paid.
            source.AddCounters("charge", before - source.GetCounters("charge"));
            Assert.That(Pay(cost) != null, Is.EqualTo(after != null));
            Assert.That(source.GetCounters("charge"), Is.EqualTo(after ?? before));
            Assert.That(_game.Named(0, "Treasure").Count, Is.EqualTo(cards.Contains("Treasure") ? 1 : 0), "A counter is worth less than a Treasure.");
        }

        // "{1}: Add one mana of any color. Activate only once each turn."
        [TestCase("Three Tree Mascot; 2 Swamp", "{B}{B}", "Swamp, Swamp")]
        [TestCase("Three Tree Mascot; 2 Swamp", "{W}", "Swamp")]
        [TestCase("Three Tree Mascot; 2 Swamp", "{W}{B}", "Swamp, Swamp")]
        [TestCase("Three Tree Mascot; 2 Swamp", "{W}{U}", null)]
        [TestCase("2 Three Tree Mascot; 2 Swamp", "{W}{U}", "Swamp, Swamp")]
        [TestCase("Three Tree Mascot", "{W}", null)]
        public void ThreeTreeMascotChangesOneManaEachTurn(string cards, string cost, string used)
        {
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
        }

        // Energy Refractor and Prismite: "{2}: Add one mana of any color." Orochi Leafcaller: "{G}: Add one mana of any color." Skyshroud Elf: "{T}: Add {G}. {1}: Add {R}
        // or {W}." Nothing is tapped for these, so they work as often as there is mana for them.
        [TestCase("Energy Refractor; 3 Swamp", "{B}", "Swamp")]
        [TestCase("Energy Refractor; 3 Swamp", "{U}", "Swamp, Swamp")]
        [TestCase("Energy Refractor; 3 Swamp", "{U}{B}", "Swamp, Swamp, Swamp")]
        [TestCase("Energy Refractor; 3 Swamp", "{U}{U}", null)]
        [TestCase("Energy Refractor; 4 Swamp", "{U}{W}", "Swamp, Swamp, Swamp, Swamp")]
        [TestCase("Energy Refractor; Prismite; 5 Swamp", "{G}{B}{W}", "Swamp, Swamp, Swamp, Swamp, Swamp")]
        [TestCase("Orochi Leafcaller; 3 Forest", "{W}{U}{B}", "Forest, Forest, Forest")]
        [TestCase("Orochi Leafcaller; 2 Forest; Swamp", "{W}{U}{B}", "Forest, Forest, Swamp")]
        [TestCase("Orochi Leafcaller; 2 Swamp", "{W}", null)]
        [TestCase("Energy Refractor; Orochi Leafcaller; 2 Swamp", "{W}", "Swamp, Swamp")]
        [TestCase("Skyshroud Elf; Swamp", "{R}{W}", "Skyshroud Elf, Swamp")]
        [TestCase("Skyshroud Elf; Swamp", "{U}", null)]
        public void ManaIsChangedAsOftenAsNeeded(string cards, string cost, string used)
        {
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(_game.Player(0).ManaPool.Total, Is.Zero);
        }

        // Blood Celebrant: "{B}, Pay 1 life: Add one mana of any color."
        [TestCase("Blood Celebrant; 2 Swamp", "{B}{B}", "Swamp, Swamp", 40)]
        [TestCase("Blood Celebrant; 2 Swamp", "{W}{B}", "Swamp, Swamp", 39)]
        [TestCase("Blood Celebrant; 2 Swamp", "{W}{U}", "Swamp, Swamp", 38)]
        [TestCase("Blood Celebrant; Swamp; Plains", "{W}{B}", "Plains, Swamp", 40)]
        [TestCase("Blood Celebrant; Energy Refractor; 2 Swamp", "{W}", "Swamp, Swamp", 40)]
        [TestCase("Blood Celebrant; Energy Refractor; 2 Swamp", "{W}{B}", "Swamp, Swamp", 39)]
        public void LifeForAnotherColorIsOnlyPaidWhenItIsNeeded(string cards, string cost, string used, int life)
        {
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(_game.Player(0).Life, Is.EqualTo(life));
        }

        // Ramos, Dragon Engine: "Remove five +1/+1 counters from Ramos: Add {W}{W}{U}{U}{B}{B}{R}{R}{G}{G}. Activate only once each turn." That makes it smaller, so only the player decides it.
        [Test]
        public void CountersThatMakeACreatureLargerAreNotGivenUp()
        {
            PutCards("Ramos, Dragon Engine");
            Mine("Ramos, Dragon Engine").AddCounters(CounterType.PlusOnePlusOne, 5);
            Assert.That(Pay("{W}"), Is.Null);
        }

        // "{T}: Put a charge counter on this artifact. Add X mana of any one color, where X is the number of charge counters on this artifact."
        [TestCase("Empowered Autogenerator", 2, "{G}{G}{G}", 3)]
        [TestCase("Empowered Autogenerator", 2, "{G}{G}{G}{G}", null)]
        [TestCase("Empowered Autogenerator", 2, "{G}{G}{R}", null)]
        [TestCase("Empowered Autogenerator", 0, "{R}", 1)]
        // "If an effect would put one or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead."
        [TestCase("Empowered Autogenerator; Doubling Season", 2, "{G}{G}{G}{G}", 4)]
        // "Counters can't be put on artifacts, creatures, enchantments, or lands."
        [TestCase("Empowered Autogenerator; Solemnity", 2, "{G}{G}", 2)]
        [TestCase("Empowered Autogenerator; Solemnity", 2, "{G}{G}{G}", null)]
        [TestCase("Empowered Autogenerator; Solemnity", 0, "{G}", null)]
        public void EmpoweredAutogeneratorCountsTheNewCounter(string cards, int before, string cost, int? after)
        {
            PutCards(cards);
            var generator = Mine("Empowered Autogenerator");
            generator.IsTapped = false;
            generator.AddCounters("charge", before);
            _game.State.Touch();
            Assert.That(Pay(cost) != null, Is.EqualTo(after != null));
            Assert.That((generator.IsTapped, generator.GetCounters("charge")), Is.EqualTo((after != null, after ?? before)));
        }

        // Grove of the Burnwillows: "{T}: Add {C}. {T}: Add {R} or {G}. Each opponent gains 1 life."
        [TestCase("Grove of the Burnwillows; Forest", "{G}", "Forest", 40)]
        [TestCase("Grove of the Burnwillows; Forest", "{1}{G}", "Forest, Grove of the Burnwillows", 40)]
        [TestCase("Grove of the Burnwillows; Llanowar Elves", "{G}", "Llanowar Elves", 40)]
        [TestCase("Grove of the Burnwillows; Treasure", "{G}", "Grove of the Burnwillows", 41)]
        [TestCase("Grove of the Burnwillows; Shivan Reef", "{R}", "Grove of the Burnwillows", 41)]
        [TestCase("Grove of the Burnwillows; Plains", "{R}{G}", null, 40)]
        public void GroveOfTheBurnwillowsComesLateBecauseItHelpsOpponents(string cards, string cost, string used, int life)
        {
            PutCards(cards);
            Assert.That(Pay(cost), Is.EqualTo(used));
            Assert.That(_game.Player(1).Life, Is.EqualTo(life));
        }

        // Harold and Bob, First Numens: "Enchanted Forest has '{T}: Add three mana of any one color. You get two rad counters.'"
        [TestCase("{G}", 0)]
        [TestCase("{1}{G}", 0)]
        [TestCase("{R}{R}{R}", 2)]
        public void RadiationIsTheLastWayToMakeMana(string cost, int rad)
        {
            PutCards("Forest; Harold and Bob, First Numens");
            var treefolk = Mine("Harold and Bob, First Numens");
            _game.Resolve(0, MockDecks.Card("Test Murder", "{B}", "Instant", "Destroy target creature."), "B", GameTarget.Card(treefolk.InstanceId));
            _game.ResolveStack();
            Assert.That(treefolk.AttachedToId, Is.Not.Null);
            PutCards("Forest");
            Assert.That(Pay(cost), Is.EqualTo(cost == "{1}{G}" ? "Forest, Forest" : "Forest"));
            Assert.That(_game.Player(0).GetCounters("rad"), Is.EqualTo(rad));
        }

        // Cryptolith Fragment: "{T}: Add one mana of any color. Each player loses 1 life."
        [TestCase(2, "Cryptolith Fragment", 1)]
        [TestCase(1, null, 1)]
        public void NobodyDiesOfTheManaOfCryptolithFragment(int life, string used, int after)
        {
            _game.Put(0, RealTwoFacedCards.Real("Cryptolith Fragment")).IsTapped = false;
            _game.Player(0).Life = life;
            _game.State.Touch();
            Assert.That(Pay("{W}"), Is.EqualTo(used));
            Assert.That(_game.Player(0).Life, Is.EqualTo(after));
        }

        // Yuna, Grand Summoner: "{T}: Add one mana of any color. When you next cast a creature spell this turn, that creature enters with two additional +1/+1 counters on it."
        [Test]
        public void YunaHelpsTheCreatureThatHerManaPaysFor()
        {
            PutCards("Yuna, Grand Summoner");
            var creature = _game.Put(0, TestGame.Bear, ZoneType.Hand);
            _game.GiveMana(0, "C");
            Assert.That(CanCast(creature), Is.True);
            _game.Submit(new CastSpell(0, creature.InstanceId) { TapsForMana = true });
            _game.ResolveStack();
            Assert.That(creature.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(2));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Permanents that the game taps by itself, so that players see what they can afford.</summary>
    public sealed partial class ManaPlannerTests
    {
        private static readonly CardDefinition SolRing = MockDecks.Card("Sol Ring", "{1}", "Artifact", "{T}: Add {C}{C}.");
        private static readonly CardDefinition Signet = MockDecks.Card("Izzet Signet", "{2}", "Artifact", "{1}, {T}: Add {U}{R}.");
        private static readonly CardDefinition Dual = MockDecks.Card("Volcanic Island", "", "Land — Island Mountain", "({T}: Add {U} or {R}.)");
        private static readonly CardDefinition PainLand = MockDecks.Card("Shivan Reef", "", "Land", "{T}: Add {C}.\n{T}: Add {U} or {R}. This land deals 1 damage to you.");
        private static readonly CardDefinition Treasure = MockDecks.Card("Treasure", "", "Artifact — Treasure", "{T}, Sacrifice this artifact: Add one mana of any color.");
        private static readonly CardDefinition Elves = MockDecks.Creature("Llanowar Elves", "{G}", "Elf Druid", 1, 1, "{T}: Add {G}.");
        private static readonly CardDefinition Fireball = MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target.");

        private readonly Dictionary<string, CardInstance> _cards = new Dictionary<string, CardInstance>();
        private TestGame _game;

        [SetUp]
        public void SetUp()
        {
            _game = new TestGame(2);
            _game.Main();
        }

        private void PutLands(string colors)
        {
            foreach (var color in colors) _game.Put(0, MockDecks.BasicLand(color));
        }

        private static CardDefinition Spell(string cost, string type = "Creature — Test") => MockDecks.Card("Test Spell " + cost, cost, type, "", 1, 1);

        private bool CanCast(CardInstance card) => LegalActionGenerator.GetPlays(_game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        private List<string> CastAndListTapped(CardInstance card)
        {
            Assert.That(CanCast(card), Is.True);
            _game.Submit(new CastSpell(0, card.InstanceId) { TapsForMana = true });
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Stack));
            return _game.Player(0).Battlefield.Where(c => c.IsTapped).Select(c => c.Name).OrderBy(n => n).ToList();
        }

        [Test]
        public void ACardIsAPlayWhenTheLandsCanPayForIt()
        {
            var card = _game.Put(0, Spell("{1}{U}{U}"), ZoneType.Hand);
            PutLands("UG");
            Assert.That(CanCast(card), Is.False, "Two lands are not enough.");
            PutLands("G");
            Assert.That(CanCast(card), Is.False, "There is only one blue mana.");
            PutLands("U");
            Assert.That(CanCast(card), Is.True);
            Assert.That(_game.CountActions<CastSpell>(0), Is.Zero, "Without tapping for it, the pool is still empty.");
            _game.AssertRejected(new CastSpell(0, card.InstanceId), "not enough mana");
        }

        [Test]
        public void OnlyWhatIsNeededIsTapped()
        {
            PutLands("UUGGG");
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{1}{U}"), ZoneType.Hand)), Is.EqualTo(new[] { "Forest", "Island" }));
            Assert.That(_game.Player(0).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void ADualLandIsKeptForTheColorThatNeedsIt()
        {
            _game.Put(0, Dual);
            PutLands("U");
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{U}{R}"), ZoneType.Hand)), Is.EqualTo(new[] { "Island", "Volcanic Island" }));
        }

        [Test]
        public void ColorlessManaPaysTheGenericPartFirst()
        {
            _game.Put(0, SolRing);
            PutLands("RRR");
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{2}{R}"), ZoneType.Hand)), Is.EqualTo(new[] { "Mountain", "Sol Ring" }));
        }

        [Test]
        public void ManaInThePoolIsUsedFirst()
        {
            _game.GiveMana(0, "R");
            PutLands("RR");
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{1}{R}"), ZoneType.Hand)), Has.Count.EqualTo(1));
        }

        [Test]
        public void ASignetIsPaidWithOtherMana()
        {
            _game.Put(0, Signet);
            var card = _game.Put(0, Spell("{U}{R}"), ZoneType.Hand);
            Assert.That(CanCast(card), Is.False, "Nothing pays for the Signet.");
            PutLands("G");
            Assert.That(CastAndListTapped(card), Is.EqualTo(new[] { "Forest", "Izzet Signet" }));
        }

        [Test]
        public void PainAndSacrificeAreTheLastResort()
        {
            _game.Put(0, PainLand);
            _game.Put(0, Treasure);
            PutLands("RR");
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{1}{R}"), ZoneType.Hand)), Is.EqualTo(new[] { "Mountain", "Mountain" }));

            _game.ResolveStack();
            Assert.That(CastAndListTapped(_game.Put(0, Spell("{U}"), ZoneType.Hand)), Has.Member("Shivan Reef"));
            Assert.That(_game.Player(0).Life, Is.EqualTo(39));
            _game.ResolveStack();
            CastAndListTapped(_game.Put(0, Spell("{G}"), ZoneType.Hand));
            Assert.That(_game.Player(0).Battlefield.Any(c => c.Name == "Treasure"), Is.False);
        }

        [Test]
        public void CreaturesAreTappedAfterLandsAndNotWhileTheyAreNew()
        {
            var elves = _game.Put(0, Elves);
            PutLands("GG");
            Assert.That(CastAndListTapped(_game.Put(0, TestGame.Bear, ZoneType.Hand)), Is.EqualTo(new[] { "Forest", "Forest" }));
            _game.ResolveStack();
            var another = _game.Put(0, Spell("{G}"), ZoneType.Hand);
            Assert.That(CanCast(another), Is.True);
            elves.SummoningSickness = true;
            _game.State.Touch();
            Assert.That(CanCast(another), Is.False);
        }

        [Test]
        public void TakingASpellBackLeavesTheLandsAlone()
        {
            PutLands("R");
            var bolt = _game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            _game.Submit(new CastSpell(0, bolt.InstanceId) { TapsForMana = true });
            _game.Choose(ChoiceType.Target, "Cancel", 0);
            Assert.That(_game.Player(0).Battlefield.Any(c => c.IsTapped), Is.False);
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Hand));

            _game.Submit(new CastSpell(0, bolt.InstanceId) { TapsForMana = true });
            _game.Choose(ChoiceType.Target, "P1", 0);
            Assert.That(_game.Player(0).Battlefield.Single().IsTapped, Is.True);
            _game.ResolveStack();
            Assert.That(_game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void XGoesAsHighAsTheLandsAllow()
        {
            PutLands("RRGG");
            var spell = _game.Put(0, Fireball, ZoneType.Hand);
            _game.Submit(new CastSpell(0, spell.InstanceId) { TapsForMana = true });
            Assert.That(_game.Options, Is.EqualTo(new[] { "X = 0", "X = 1", "X = 2", "X = 3", "Cancel" }));
            _game.Choose(ChoiceType.X, "X = 2");
            _game.Choose(ChoiceType.Target, "P1");
            Assert.That(_game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(3));
        }

        [Test]
        public void AnAbilityDoesNotTapItsOwnSourceForMana()
        {
            var rock = _game.Put(0, MockDecks.Card("Test Rock", "{2}", "Artifact", "{T}: Add {C}.\n{1}, {T}: Draw a card."));
            bool CanDraw() => LegalActionGenerator.GetPlays(_game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == rock.InstanceId);
            Assert.That(CanDraw(), Is.False);
            PutLands("G");
            Assert.That(CanDraw(), Is.True);
            _game.Submit(LegalActionGenerator.GetPlays(_game.State, 0).OfType<ActivateAbility>().Single());
            Assert.That(_game.Player(0).Battlefield.All(c => c.IsTapped), Is.True);
        }

        [Test]
        public void ATaxCanBePaidWithoutTappingByHand()
        {
            var payment = _game.Put(1, TestCards.RhysticStudy);
            Assert.That(payment.Zone, Is.EqualTo(ZoneType.Battlefield));
            PutLands("GGG");
            _game.Submit(new CastSpell(0, _game.Put(0, TestGame.Bear, ZoneType.Hand).InstanceId) { TapsForMana = true });
            _game.PassAround();
            _game.Choose(ChoiceType.Payment, "Pay {1}", 0);
            Assert.That(_game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(3));
        }

        [Test]
        public void ManyDifferentSourcesDoNotTakeLong()
        {
            for (var i = 0; i < 12; i++) _game.Put(0, i % 3 == 0 ? Dual : i % 3 == 1 ? Signet : PainLand);
            var card = _game.Put(0, Spell("{W}{U}{B}{R}{G}{C}{C}"), ZoneType.Hand);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.That(CanCast(card), Is.False);
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(2000));
        }
    }
}

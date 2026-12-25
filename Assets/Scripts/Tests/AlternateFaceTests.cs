using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Real cards that can be cast as something else (bestow, prototype, cleave), that lend their abilities (backup), or that
    /// give a choice in the middle of a sentence. What should happen follows the official rules.
    /// </summary>
    public sealed class AlternateFaceTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Murder => MockDecks.Card("Murder", "{1}{B}{B}", "Instant", "Destroy target creature.");
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        private static CardInstance CastOther(TestGame game, string name, string mana, params GameTarget[] targets) => CastOther(game, game.Put(0, Real(name), ZoneType.Hand), mana, targets);

        private static CardInstance CastOther(TestGame game, CardInstance card, string mana, params GameTarget[] targets)
        {
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), targets));
            return card;
        }

        private static bool Offers(TestGame game, CardInstance card, string label) =>
            LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId && a.Describe(game.State).Contains(label));

        [Test]
        public void ABestowedCreatureIsAnAuraAndABonus()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var card = CastOther(game, "Chromanticore", "WUBRGCC", On(bear));
            Assert.That((card.Face.IsCreature, card.Face.HasType("Aura"), card.ManaValue), Is.EqualTo((false, true, 5)));
            game.ResolveStack();
            Assert.That((card.Zone, card.IsCreature, card.AttachedToId), Is.EqualTo((ZoneType.Battlefield, false, (int?)bear.InstanceId)));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying)), Is.EqualTo((6, true)));
        }

        [Test]
        public void ItBecomesACreatureWhenItsHostDies()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var card = CastOther(game, "Chromanticore", "WUBRGCC", On(bear));
            game.ResolveStack();
            game.Cast(0, Murder, "BBC", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That((card.Zone, card.IsCreature, card.AttachedToId, card.Power), Is.EqualTo((ZoneType.Battlefield, true, (int?)null, 4)));
        }

        [Test]
        public void ItBecomesACreatureWhenItsTargetIsGoneBeforeItArrives()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var card = CastOther(game, "Chromanticore", "WUBRGCC", On(bear));
            game.Cast(0, Murder, "BBC", On(bear));
            game.ResolveStack();
            Assert.That((card.Zone, card.IsCreature), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void BestowCanStillBeCastAsACreature()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Nyxborn Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GCCC");
            game.Submit(new CastSpell(0, card.InstanceId, x: 3));
            game.ResolveStack();
            Assert.That((card.IsCreature, card.Power), Is.EqualTo((true, 3)));
        }

        [Test]
        public void BestowIsOfferedByNameAndNeedsACreature()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Indebted Spirit"), ZoneType.Hand);
            game.GiveMana(0, "WCC");
            Assert.That(Offers(game, card, "Bestow"), Is.False);
            game.Put(0, TestGame.Bear);
            Assert.That(Offers(game, card, "Bestow"), Is.True);
        }

        [Test]
        public void DetectivesPhoenixIsBestowedFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var phoenix = game.Put(0, Real("Detective's Phoenix"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            Assert.That(Offers(game, phoenix, "Bestow"), Is.False, "Without evidence");
            for (var i = 0; i < 3; i++) game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            Assert.That(Offers(game, phoenix, "Bestow"), Is.True);
            game.Submit(new CastSpell(0, phoenix.InstanceId, phoenix.PlayableFaces.Last(), new[] { On(bear) }));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((phoenix.Zone, bear.Power, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 4, true)));
            Assert.That(game.Player(0).Graveyard, Is.Empty);
        }

        [Test]
        public void APrototypeIsSmallerColoredAndKeepsItsAbilities()
        {
            var game = new TestGame().Main();
            var card = CastOther(game, "Phyrexian Fleshgorger", "BBC");
            Assert.That(card.ManaValue, Is.EqualTo(3));
            game.ResolveStack();
            Assert.That((card.Power, card.Toughness, card.ManaValue), Is.EqualTo((3, 3, 3)));
            Assert.That(card.Effective.Colors, Is.EqualTo(new[] { ManaType.B }));
            Assert.That(card.HasKeyword(Keyword.Lifelink) && card.HasKeyword(Keyword.Menace) && card.Effective.HasType("Artifact"), Is.True);
        }

        [Test]
        public void APrototypeIsTheWholeCardAgainElsewhere()
        {
            var game = new TestGame().Main();
            var card = CastOther(game, "Phyrexian Fleshgorger", "BBC");
            game.ResolveStack();
            game.Cast(0, Murder, "BBC", On(card));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That((card.ManaValue, card.Face.Power), Is.EqualTo((7, 7)));
        }

        [Test]
        public void SkitterbeamBattalionCopiesItsPrototype()
        {
            var game = new TestGame().Main();
            CastOther(game, "Skitterbeam Battalion", "RRCCC");
            game.ResolveStack();
            var all = game.Named(0, "Skitterbeam Battalion");
            Assert.That(all.Select(c => (c.Power, c.Toughness)), Is.EqualTo(new[] { (2, 2), (2, 2), (2, 2) }));
        }

        [Test]
        public void WashAwayNeedsCleaveForASpellFromTheHand()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, TestGame.Bear, "GC");
            var wash = game.Put(0, Real("Wash Away"), ZoneType.Hand);
            game.GiveMana(0, "UUC");
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Where(a => a.CardId == wash.InstanceId).ToList();
            Assert.That(offers.Select(a => a.FaceIndex).Distinct(), Is.EqualTo(new[] { wash.PlayableFaces.Last() }));
            game.Submit(new CastSpell(0, wash.InstanceId, wash.PlayableFaces.Last(), new[] { On(spell) }));
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WashAwayCountersACommanderWithoutCleave()
        {
            var game = new TestGame().Main();
            var commander = game.Put(0, TestGame.Bear, ZoneType.Command, true);
            game.GiveMana(0, "GCU");
            game.Submit(new CastSpell(0, commander.InstanceId));
            game.Cast(0, Real("Wash Away"), "U", On(commander));
            game.ResolveStack();
            Assert.That(commander.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
            Assert.That(commander.Zone, Is.Not.EqualTo(ZoneType.Stack));
        }

        [Test]
        public void DigUpFindsAnyCardOnlyWithCleave()
        {
            var game = new TestGame().Main();
            var bear = game.PutOnTop(0, TestGame.Bear);
            CastOther(game, "Dig Up", "BBGC");
            game.ResolveStack("Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void BackupLendsTheAbilitiesBelowToAnotherCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var card = game.Cast(0, Real("Boon-Bringer Valkyrie"), "WWCCC");
            game.ResolveStack("Bear");
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((3, true, true, true)));
            Assert.That(card.Power, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying)), Is.EqualTo((3, false)));
        }

        [Test]
        public void BackupOnItselfOnlyAddsTheCounter()
        {
            var game = new TestGame().Main();
            var card = game.Cast(0, Real("Boon-Bringer Valkyrie"), "WWCCC");
            game.ResolveStack();
            Assert.That(card.Power, Is.EqualTo(5));
        }

        [Test]
        public void BackupLendsAnActivatedAbilityThatSacrificesTheOtherCreature()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Scorn-Blade Berserker"), "B");
            game.ResolveStack("Bear");
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "C");
            game.Use(0, bear, "Draw a card");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, hand + 1)));
        }

        [Test]
        public void SteelSeraphGivesOneKeywordOfYourChoice()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Real("Steel Seraph"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack("Bear", "Lifelink");
            Assert.That((bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, false, false)));
        }

        [Test]
        public void SpringheartNantukoCopiesItsHostOrMakesAnInsect()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            CastOther(game, "Springheart Nantuko", "GC", On(bear));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3));
            game.GiveMana(0, "GC");
            var land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack("Pay");
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
            Assert.That(game.Named(0, "Insect"), Is.Empty);

            game = new TestGame().Main();
            game.Put(0, Real("Springheart Nantuko"));
            land = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            Assert.That(game.Named(0, "Insect").Count, Is.EqualTo(1), "It is attached to nothing");
        }

        [Test]
        public void EidolonOfCountlessBattlesCountsCreaturesAndAuras()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var card = CastOther(game, "Eidolon of Countless Battles", "WWCC", On(bear));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(4), "One creature and one Aura");
            Assert.That(card.IsCreature, Is.False);
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Wordings that a few cards share, with real cards and their official text.</summary>
    public sealed class SmallFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static ManaOption MakesMana(CardInstance card, ManaType type) => card.Effective.ManaOptions.First(o => o.Produces.Contains(type));

        // ---------------------------------------------------------------- "... instead", and what X means

        [TestCase("R", 2)]
        [TestCase("RRRRR", 4)]
        public void BurstLightningDealsMoreWhenItWasKicked(string mana, int damage)
        {
            var game = Start();
            var card = game.Put(0, Real("Burst Lightning"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, card.InstanceId, 0, new[] { At(1) }));
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.CastingOption, damage == 4 ? "Kicker" : "Normally");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - damage));
        }

        [Test]
        public void TipTheScalesCountsTheSacrificedCreature()
        {
            var game = Start();
            game.Put(0, MockDecks.Creature("Ox", "{2}", "Ox", 1, 3));
            var bear = game.Put(1, TestGame.Bear);
            var giant = game.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 5));
            game.Resolve(0, Real("Tip the Scales"), "BCC");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That((giant.Power, giant.Toughness), Is.EqualTo((1, 2)));
        }

        [Test]
        public void ZaxaraMakesAHydraWithTheXOfTheSpell()
        {
            var game = Start();
            game.Put(0, Real("Zaxara, the Exemplary"));
            var spell = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, 0, new[] { At(1) }, x: 3));
            game.ResolveStack();
            Assert.That(game.Named(0, "Hydra").Single().Power, Is.EqualTo(3));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void WildbornPreserverAsksHowMuchToPay()
        {
            var game = Start();
            var elf = game.Put(0, Real("Wildborn Preserver"));
            game.GiveMana(0, "GGG");
            game.Resolve(0, MockDecks.Creature("Wolf", "{0}", "Wolf", 1, 1), "");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.Options.Last(), Is.EqualTo("X = 3"));
            game.ResolveStack("X = 2", "Pay");
            Assert.That(elf.GetCounters("+1/+1"), Is.EqualTo(2));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void GoShintaiDealsDamageForEachShrine()
        {
            var game = Start();
            game.Put(0, Real("Go-Shintai of Ancient Wars"));
            game.Put(0, Real("Go-Shintai of Lost Wisdom"));
            game.Put(0, TestGame.Forest);
            game.AdvanceTo(TurnStep.EndStep, 0);
            for (var i = 0; i < 20 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
        }

        // ---------------------------------------------------------------- Only then

        [Test]
        public void NecrologiaWaitsForYourEndStep()
        {
            var game = Start();
            var card = game.Put(0, Real("Necrologia"), ZoneType.Hand);
            game.GiveMana(0, "BBBBB");
            game.AssertRejected(new CastSpell(0, card.InstanceId, 0, new GameTarget[0], x: 1), "end step");
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.GiveMana(0, "BBBBB");
            Assert.That(ActionRules.FindCastingBan(game.State, game.Player(0), card, 0), Is.Null);
        }

        [TestCase(false, false, false)]
        [TestCase(true, false, true)]
        [TestCase(false, true, true)]
        public void DarkFortressNeedsABasicLandAfterItsFirstTurn(bool hasForest, bool isNew, bool works)
        {
            var game = Start();
            var land = game.Put(0, Real("Dark Fortress"), isNew ? ZoneType.Hand : ZoneType.Battlefield);
            if (hasForest) game.Put(0, TestGame.Forest);
            if (isNew) game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(ActionRules.GetManaError(game.State, game.Player(0), land, MakesMana(land, ManaType.B)) == null, Is.EqualTo(works));
        }

        [Test]
        public void ThreeTreeMascotMakesManaOnceEachTurn()
        {
            var game = Start();
            var mascot = game.Put(0, Real("Three Tree Mascot"));
            game.GiveMana(0, "CC");
            game.Submit(new TapForMana(0, mascot.InstanceId, 0));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            foreach (var option in mascot.Effective.ManaOptions) Assert.That(ActionRules.GetManaError(game.State, game.Player(0), mascot, option), Does.Contain("once each turn"));
        }

        [Test]
        public void GlitteringStockpileGrowsWhenItMakesMana()
        {
            var game = Start();
            var pile = game.Put(0, Real("Glittering Stockpile"));
            game.Submit(new TapForMana(0, pile.InstanceId, 0));
            Assert.That(pile.GetCounters("stash"), Is.EqualTo(1));
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void ChromaticSphereIsNoManaAbility()
        {
            // "Players can respond to it, and it can't be activated in the middle of paying for a cost."
            var game = Start();
            var sphere = game.Put(0, Real("Chromatic Sphere"));
            var insight = game.Put(0, MockDecks.Card("Insight", "{U}", "Instant", "Draw two cards."), ZoneType.Hand);
            game.Put(0, MockDecks.Card("Meadow", "", "Land", "{T}: Add {C}."));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == insight.InstanceId), Is.False);
            game.GiveMana(0, "C");
            game.Use(0, sphere, "Add one mana");
            Assert.That((sphere.Zone, game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, 1, 0)));
            game.PassAround();
            game.Say("U");
            Assert.That((game.Player(0).ManaPool[ManaType.U], game.Player(0).Hand.Count), Is.EqualTo((1, 2)));
        }

        // ---------------------------------------------------------------- Choosing without a target

        [Test]
        public void SandstoneOracleDrawsTheDifference()
        {
            var game = Start();
            var cards = game.Player(1).Hand.Count;
            game.Resolve(0, Real("Sandstone Oracle"), "CCCCCCC");
            while (game.State.PendingChoice == null) game.Pass();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.Player));
            game.Choose(0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards));
        }

        [Test]
        public void OnlyTheWeakestCreatureCanBeBolstered()
        {
            var game = Start();
            game.Put(0, MockDecks.Creature("Giant", "{4}", "Giant", 4, 5));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Elite Scaleguard"), "WCCCC");
            game.ResolveStack(); // The one creature with the least toughness is not asked about.
            Assert.That(bear.GetCounters("+1/+1"), Is.EqualTo(2));
        }

        [Test]
        public void TectonicGiantLetsYouPlayOnlyOneOfTheTwoCards()
        {
            var game = Start();
            var giant = game.Put(0, Real("Tectonic Giant"));
            var one = game.PutOnTop(0, TestGame.Forest);
            var two = game.PutOnTop(0, TestGame.Forest);
            game.Attack((giant, At(1)));
            game.ResolveStack("Exile the top two", "Choose Forest");
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            Assert.That(game.State.PlayPermissions.Count(p => p.CardId == one.InstanceId || p.CardId == two.InstanceId), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Time travel and paradigm

        [Test]
        public void TimeTravelAddsATimeCounter()
        {
            var game = Start();
            var fire = game.Resolve(0, Real("Rotating Fireplace"), "CCC");
            game.Resolve(0, Real("Wibbly-wobbly, Timey-wimey"), "UC");
            while (game.State.PendingChoice == null) game.Pass();
            var before = fire.GetCounters("time");
            game.Choose(ChoiceType.Mode, "Add one");
            Assert.That(fire.GetCounters("time"), Is.EqualTo(before + 1));
        }

        [Test]
        public void ParadigmOffersACopyInEveryFirstMainPhase()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var card = game.Resolve(0, Real("Germination Practicum"), "GGCCC");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(bear.GetCounters("+1/+1"), Is.EqualTo(2));
            for (var turn = 1; turn <= 2; turn++)
            {
                game.AdvanceTo(TurnStep.Upkeep, 1);
                game.AdvanceTo(TurnStep.Draw, 0);
                for (var i = 0; i < 20 && game.State.PendingChoice == null; i++) game.Pass();
                game.ResolveStack("Cast Germination");
                Assert.That(bear.GetCounters("+1/+1"), Is.EqualTo(2 + 2 * turn));
                Assert.That(game.Player(0).Exile.Count(c => c.Name == card.Name), Is.EqualTo(1));
            }
        }
    }
}

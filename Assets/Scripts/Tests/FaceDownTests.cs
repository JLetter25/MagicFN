using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Face-down spells and permanents (rule 708) with real cards: morph, megamorph, disguise, manifest and cloak. What should
    /// happen follows the official rules.
    /// </summary>
    public sealed class FaceDownTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        /// <summary>Casts a card of player 0 face down for {3}.</summary>
        private static CardInstance CastFaceDown(TestGame game, string name)
        {
            var card = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: card.PlayableFaces.Last()));
            return card;
        }

        [Test]
        public void AMorphIsCastFaceDownAsATwoTwoWithoutAnything()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Akroma, Angel of Fury");
            Assert.That((card.Zone, card.IsFaceDown, card.ManaValue), Is.EqualTo((ZoneType.Stack, true, 0)));
            game.ResolveStack();
            Assert.That((card.Zone, card.Power, card.Toughness, card.ManaValue), Is.EqualTo((ZoneType.Battlefield, 2, 2, 0)));
            Assert.That(card.Effective.Colors, Is.Empty);
            Assert.That(card.HasKeyword(Keyword.Flying) || card.Effective.HasType("Legendary") || card.Effective.HasType("Angel"), Is.False);
        }

        [Test]
        public void TurningItFaceUpUsesNoStackAndTriggers()
        {
            var game = new TestGame().Main();
            var artifact = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var card = CastFaceDown(game, "Nantuko Vigilante");
            game.ResolveStack();
            game.GiveMana(0, "GC");
            game.Use(0, card, "morph cost");
            Assert.That(card.IsFaceDown, Is.False);
            Assert.That(card.Name, Is.EqualTo("Nantuko Vigilante"));
            Assert.That((card.Power, card.Toughness), Is.EqualTo((3, 2)));
            game.ResolveStack();
            Assert.That(artifact.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SpecialActionsAreNoAbilities()
        {
            // 116.2b and 116.2h: neither a discount nor mana for activated abilities counts for them.
            var game = new TestGame().Main();
            game.Put(0, Real("Training Grounds"));
            var fate = game.Put(0, MockDecks.Card("Fate", "{4}", "Sorcery", "You gain 1 life.\nForetell {W}"), ZoneType.Hand);
            var card = CastFaceDown(game, "Nantuko Vigilante");
            game.ResolveStack();
            bool CanUse(CardInstance one) => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == one.InstanceId);
            game.GiveMana(0, "G");
            Assert.That(CanUse(card), Is.False, "Training Grounds does not count");
            var battery = game.Put(0, MockDecks.Card("Battery", "{1}", "Artifact", "{T}: Add {C}{C}. Spend this mana only to activate abilities."));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == battery.InstanceId));
            Assert.That((game.Player(0).ManaPool.Total, CanUse(card), CanUse(fate)), Is.EqualTo((3, false, false)));
            game.GiveMana(0, "C");
            Assert.That((CanUse(card), CanUse(fate)), Is.EqualTo((true, true)));
        }

        [Test]
        public void MegamorphAddsACounter()
        {
            var game = new TestGame().Main();
            var back = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var card = CastFaceDown(game, "Den Protector");
            game.ResolveStack();
            game.GiveMana(0, "GC");
            game.Use(0, card, "megamorph cost");
            Assert.That(card.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(back.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void HoodedHydraGetsItsCountersWhenTurnedUp()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Hooded Hydra");
            game.ResolveStack();
            game.GiveMana(0, "GGCCC");
            game.Use(0, card, "morph cost");
            Assert.That((card.Power, card.Toughness), Is.EqualTo((5, 5)));
        }

        [Test]
        public void ADisguisedCreatureHasWardUntilItIsTurned()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Bayek of Siwa");
            game.ResolveStack();
            Assert.That(card.Effective.Keywords, Is.EqualTo(new[] { "Ward {2}" }));
            game.GiveMana(0, "RWC");
            game.Use(0, card, "disguise cost");
            Assert.That(card.HasKeyword(Keyword.Ward), Is.False);
            Assert.That(card.HasKeyword(Keyword.DoubleStrike), Is.True);
        }

        [Test]
        public void AManifestedCreatureCanBeTurnedUpForItsManaCostAndALandCannot()
        {
            var game = new TestGame().Main();
            var top = game.Put(1, MockDecks.Creature("Ox", "{G}", "Ox", 4, 4), ZoneType.Library);
            game.Player(1).MutableZone(ZoneType.Library).Remove(top);
            game.Player(1).MutableZone(ZoneType.Library).Insert(0, top);
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Reality Shift"), "UC", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That((top.Zone, top.IsFaceDown, top.ControllerId, top.Power), Is.EqualTo((ZoneType.Battlefield, true, 1, 2)));
            game.Submit(new PassPriority(0));
            game.GiveMana(1, "G");
            game.Use(1, top, "mana cost");
            Assert.That((top.Name, top.Power), Is.EqualTo(("Ox", 4)));

            var land = game.Put(1, MockDecks.BasicLand('G'), ZoneType.Library);
            Assert.That(land.GetFace(SpecialFace.FaceDown).Behavior.Activated, Is.Empty);
        }

        [Test]
        public void AFaceDownCreatureThatDiesIsShownAndItsOwnAbilityDoesNothing()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Hooded Hydra");
            game.ResolveStack();
            game.Cast(0, MockDecks.Card("Murder", "{1}{B}{B}", "Instant", "Destroy target creature."), "BBC", On(card));
            game.ResolveStack();
            Assert.That((card.Zone, card.IsFaceDown, card.Name), Is.EqualTo((ZoneType.Graveyard, false, "Hooded Hydra")));
            Assert.That(game.Engine.Log.Any(l => l.Contains("The face-down card was Hooded Hydra")), Is.True);
        }

        [Test]
        public void OnlyItsControllerSeesWhichCardItIs()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Nantuko Vigilante");
            var others = new TableView(game.State, 1).Stack.Single();
            Assert.That((others.Name, others.Definition.Name), Is.EqualTo(("Face-down creature", "Face-down creature")));
            game.ResolveStack();
            var (own, other) = (new TableView(game.State, 0).Seats[0].FrontRow.Single(), new TableView(game.State, 1).Seats[0].FrontRow.Single());
            Assert.That(own.Definition, Is.SameAs(card.Definition));
            Assert.That(own.Name, Does.Contain("Nantuko Vigilante"));
            Assert.That(own.Stats, Is.EqualTo("2/2"));
            foreach (var text in new[] { other.Name, other.Text, other.TypeLine, other.ManaCost, other.Definition.Id, other.Definition.Name, string.Join(" ", other.Notes), string.Join(" ", other.Reasons) })
            {
                Assert.That(text, Does.Not.Contain("Nantuko").And.Not.Contain("morph").And.Not.Contain(card.Definition.Id));
            }
            Assert.That(game.Engine.Log.Any(l => l.Contains("Nantuko")), Is.False);
        }

        [Test]
        public void ManifestDreadPutsOneCardDownAndTheOtherIntoTheGraveyard()
        {
            var game = new TestGame().Main();
            var library = game.Player(0).Library.Take(2).ToList();
            game.Cast(0, Real("Threats Around Every Corner"), "GCCC");
            game.ResolveStack(library[1].Name);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(1));
            Assert.That(game.Player(0).Graveyard.Count(c => library.Contains(c)), Is.EqualTo(1));
        }

        [Test]
        public void SecretPlansHelpsFaceDownCreaturesAndDrawsWhenTheyAreTurned()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Secret Plans"));
            var card = CastFaceDown(game, "Akroma, Angel of Fury");
            game.ResolveStack();
            Assert.That((card.Power, card.Toughness), Is.EqualTo((2, 3)));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "RRRCCC");
            game.Use(0, card, "morph cost");
            game.ResolveStack();
            Assert.That((card.Power, card.Toughness), Is.EqualTo((6, 6)));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void ItHasNoMorphCostWhenItWouldLoseItsAbilitiesFaceUp()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Akroma, Angel of Fury");
            game.ResolveStack();
            var humility = game.Put(1, MockDecks.Card("Humility", "{2}{W}{W}", "Enchantment", "All creatures lose all abilities and have base power and toughness 1/1."));
            Assert.That((card.Power, card.Toughness), Is.EqualTo((1, 1)));
            game.GiveMana(0, "RRRCCC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId), Is.False);
            game.AssertRejected(new ActivateAbility(0, card.InstanceId, 0), "");
            Assert.That((card.IsFaceDown, card.Power), Is.EqualTo((true, 1)));

            RulesText.Effects(game).Destroy(new[] { humility.InstanceId });
            game.Use(0, card, "morph cost");
            Assert.That((card.Name, card.HasKeyword(Keyword.Flying)), Is.EqualTo(("Akroma, Angel of Fury", true)));
        }

        [Test]
        public void AManifestedCreatureCanBeTurnedUpWithoutItsAbilities()
        {
            var game = new TestGame().Main();
            var top = game.PutOnTop(1, MockDecks.Creature("Ox", "{G}", "Ox", 4, 4));
            game.Resolve(0, Real("Reality Shift"), "UC", On(game.Put(1, TestGame.Bear)));
            game.Put(0, MockDecks.Card("Humility", "{2}{W}{W}", "Enchantment", "All creatures lose all abilities and have base power and toughness 1/1."));
            game.Pass();
            game.GiveMana(1, "G");
            game.Use(1, top, "mana cost");
            Assert.That((top.Name, top.Power), Is.EqualTo(("Ox", 1)));
        }

        [Test]
        public void ALandWithMorphIsACreatureOnlyWhileItIsFaceDown()
        {
            var game = new TestGame().Main();
            var card = CastFaceDown(game, "Zoetic Cavern");
            game.ResolveStack();
            Assert.That((card.IsCreature, card.Effective.HasType("Land")), Is.EqualTo((true, false)));
            game.GiveMana(0, "CC");
            game.Use(0, card, "morph cost");
            Assert.That((card.IsCreature, card.Effective.HasType("Land")), Is.EqualTo((false, true)));
        }
    }
}

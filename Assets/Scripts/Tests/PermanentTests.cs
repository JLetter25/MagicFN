using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Counters, continuous effects, tokens, and permanents that are attached to others.</summary>
    public sealed class PermanentTests
    {
        private static CardDefinition Creature(int power, int toughness, string text = "") =>
            MockDecks.Creature($"{power}/{toughness} {text}", "{G}", "Beast", power, toughness, text);

        private static CardDefinition Aura(string text) => MockDecks.Card("Aura: " + text, "{G}", "Enchantment — Aura", text);

        private static (int, int) Stats(CardInstance card) => (card.Power, card.Toughness);

        // ---------------------------------------------------------------- Counters and layers

        [Test]
        public void OppositeCountersCancelInPairs()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            ((IGameEffects)game.Engine).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 3);
            ((IGameEffects)game.Engine).AddCounters(bear.InstanceId, CounterType.MinusOneMinusOne, 2);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            game.Pass();
            Assert.That(bear.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(1));
            Assert.That(bear.GetCounters(CounterType.MinusOneMinusOne), Is.Zero);
            Assert.That(Stats(bear), Is.EqualTo((3, 3)));
            Assert.That(game.Events.OfType<SbaTriggered>().Select(e => e.Action), Does.Contain(StateBasedAction.CounterCancellation));
        }

        [Test]
        public void AStarCreatureLivesAsLongAsItsCountIsHighEnough()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(0, TestCards.Tarmogoyf, ZoneType.Hand);
            Assert.That(Stats(goyf), Is.EqualTo((0, 1)), "It counts in every zone.");
            game.Engine.MoveCard(goyf, ZoneType.Battlefield);
            game.Pass();
            Assert.That(goyf.Zone, Is.EqualTo(ZoneType.Battlefield), "0/1 is alive.");

            game.Put(1, TestCards.LightningBolt, ZoneType.Graveyard);
            game.Put(2, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3), ZoneType.Graveyard);
            Assert.That(Stats(goyf), Is.EqualTo((3, 4)));
        }

        [Test]
        public void AStarCreatureDiesWhenItsCountReallyIsZero()
        {
            var game = new TestGame().Main();
            var maro = game.Put(0, TestCards.WithStats(Creature(0, 0, "This creature's power and toughness are each equal to the number of cards in your hand."), "*", "*"));
            game.Pass();
            Assert.That(maro.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(maro.Power, Is.EqualTo(game.Player(0).Hand.Count).And.GreaterThan(0));
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.Pass();
            Assert.That(maro.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AStarThatTheEngineDoesNotUnderstandDoesNotKillTheCreature()
        {
            var game = new TestGame().Main();
            var odd = game.Put(0, TestCards.WithStats(Creature(0, 0, "This creature's power and toughness are each equal to your shoe size."), "*", "*"));
            game.Pass();
            Assert.That(odd.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void StaticBonusesEndWithTheirSource()
        {
            var game = new TestGame().Main();
            var lord = game.Put(0, Creature(2, 2, "Other Beasts you control get +1/+1 and have trample."));
            var beast = game.Put(0, Creature(1, 1));
            var foreign = game.Put(1, Creature(1, 1));
            Assert.That((Stats(lord), Stats(beast), Stats(foreign)), Is.EqualTo(((2, 2), (2, 2), (1, 1))));
            Assert.That(beast.HasKeyword(Keyword.Trample), Is.True);

            game.Engine.MoveCard(lord, ZoneType.Exile);
            Assert.That(Stats(beast), Is.EqualTo((1, 1)));
        }

        [Test]
        public void ABonusThatEndsCanKill()
        {
            var game = new TestGame().Main();
            var lord = game.Put(0, Creature(2, 2, "Other Beasts you control get +1/+1."));
            var beast = game.Put(0, Creature(1, 1));
            beast.DamageMarked = 1;
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(lord));
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void EffectsUntilEndOfTurnWearOff()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.Instant("Target creature gets +3/+3 and gains flying until end of turn."), "G", TestGame.On(bear));
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
            Assert.That(bear.HasKeyword(Keyword.Flying), Is.True);
            bear.DamageMarked = 4;
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
            Assert.That(bear.HasKeyword(Keyword.Flying), Is.False);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield), "Damage and bonuses end at the same time.");
        }

        [Test]
        public void ControlChangesHandsUntilEndOfTurn()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            bear.IsTapped = true;
            game.Resolve(0, TestCards.Sorcery("Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn."), "G", TestGame.On(bear));
            Assert.That((bear.ControllerId, bear.OwnerId, bear.IsTapped), Is.EqualTo((0, 1, false)));
            Assert.That(game.Player(0).Battlefield, Has.Member(bear));
            game.Attack((bear, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(bear.ControllerId, Is.EqualTo(1));
            Assert.That(game.Player(1).Battlefield, Has.Member(bear));
        }

        [Test]
        public void ReplacementEffectsChangeWhatHappens()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.Enchantment("If you would gain life, you gain twice that much life instead."));
            game.Resolve(0, TestCards.Instant("You gain 3 life."), "G");
            Assert.That(game.Player(0).Life, Is.EqualTo(46));

            game.Put(0, TestCards.Enchantment("If you would draw a card, draw two cards instead."));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.Instant("Draw a card."), "G");
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 2));
        }

        [Test]
        public void CardsCanBeExiledInsteadOfGoingToTheGraveyard()
        {
            var game = new TestGame().Main();
            game.Put(1, TestCards.Enchantment("If a card or token would be put into a graveyard from anywhere, exile it instead."));
            var bear = game.Put(0, Creature(2, 2, "When this creature dies, you gain 5 life."));
            var bolt = game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            Assert.That((bear.Zone, bolt.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "It did not die.");
        }

        // ---------------------------------------------------------------- Auras and Equipment

        [Test]
        public void AnAuraEntersAttachedToItsTarget()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, Aura("Enchant creature\nEnchanted creature gets +2/+2 and has flying."), "G", TestGame.On(bear));
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(aura.AttachedToId, Is.EqualTo(bear.InstanceId));
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));

            game.Engine.MoveCard(bear, ZoneType.Hand);
            game.Pass();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AnAuraWithoutItsTargetNeverEnters()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Cast(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), "G", TestGame.On(bear));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.PassAround();
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Events.OfType<CardMoved>().Any(m => m.CardId == aura.InstanceId && m.To == ZoneType.Battlefield), Is.False);
        }

        [Test]
        public void ProtectionMakesAnAuraFallOff()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var aura = game.Resolve(0, Aura("Enchant creature\nEnchanted creature gets +2/+2."), "G", TestGame.On(bear));
            game.Resolve(0, TestCards.Instant("Target creature gains protection from green until end of turn.", "{W}"), "W", TestGame.On(bear));
            Assert.That(aura.Zone, Is.EqualTo(ZoneType.Graveyard), "Its color comes from its mana cost.");
        }

        [Test]
        public void EquipmentStaysWhenItsCreatureLeaves()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            var foreign = game.Put(1, TestGame.Bear);
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}"));

            ActivateAbility Equip(CardInstance to) => new ActivateAbility(0, sword.InstanceId, 0, new[] { TestGame.On(to) });
            game.GiveMana(0, "GGG");
            game.AssertRejected(Equip(foreign), "target");
            game.Submit(Equip(bears[0]));
            game.PassAround();
            Assert.That((bears[0].Power, bears[1].Power), Is.EqualTo((4, 2)));
            game.Submit(Equip(bears[1]));
            game.PassAround();
            Assert.That((bears[0].Power, bears[1].Power), Is.EqualTo((2, 4)));

            game.Engine.MoveCard(bears[1], ZoneType.Graveyard);
            game.Pass();
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(sword.AttachedToId, Is.Null);
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "G");
            game.AssertRejected(Equip(bears[0]), "main phase");
        }

        // ---------------------------------------------------------------- Tokens

        [Test]
        public void TokensHaveAllCharacteristics()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.Sorcery("Create a tapped 3/2 red and white Spirit Warrior creature token with flying and haste."), "G");
            var token = game.Player(0).Battlefield.Single();
            Assert.That(token.IsToken, Is.True);
            Assert.That(token.IsTapped, Is.True);
            Assert.That(token.Name, Is.EqualTo("Spirit Warrior"));
            Assert.That(Stats(token), Is.EqualTo((3, 2)));
            Assert.That(token.Effective.Types, Is.EquivalentTo(new[] { "Creature", "Spirit", "Warrior" }));
            Assert.That(token.Effective.Colors, Is.EquivalentTo(new[] { ManaType.R, ManaType.W }));
            Assert.That(token.Effective.Keywords, Is.EquivalentTo(new[] { "Flying", "Haste" }).IgnoreCase);
        }

        [TestCase(ZoneType.Graveyard, 1)]
        [TestCase(ZoneType.Hand, 0)]
        [TestCase(ZoneType.Exile, 0)]
        public void TokensCeaseToExistOutsideTheBattlefield(ZoneType zone, int deaths)
        {
            var game = new TestGame().Main();
            game.Put(1, TestCards.Enchantment("Whenever a creature dies, you gain 1 life."));
            game.Resolve(0, TestCards.RaiseTheAlarm, "WW");
            var token = game.Player(0).Battlefield.First();
            game.Engine.MoveCard(token, zone);
            Assert.That((token.Zone, token.HasLeftGame), Is.EqualTo((zone, false)), "It arrives there first (111.7).");
            Assert.That(game.Player(0).GetZone(zone), Has.No.Member(token), "A token is no card, so nothing finds it among the cards there (108.2b).");
            game.Pass();
            Assert.That(token.HasLeftGame, Is.True);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 + deaths));
        }

        [Test]
        public void AnExiledTokenDoesNotComeBack()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.RaiseTheAlarm, "WW");
            var token = game.Player(0).Battlefield.First();
            var bear = game.Put(0, TestGame.Bear);
            var flicker = TestCards.Instant("Exile target creature you control, then return that card to the battlefield under your control.");
            game.Resolve(0, flicker, "G", TestGame.On(token));
            Assert.That(token.HasLeftGame, Is.True);
            bear.IsTapped = true;
            game.Resolve(0, flicker, "G", TestGame.On(bear));
            Assert.That((bear.Zone, bear.IsTapped, bear.SummoningSickness), Is.EqualTo((ZoneType.Battlefield, false, true)));
        }

        // ---------------------------------------------------------------- Special kinds of cards

        [Test]
        public void ASagaTellsItsChaptersAndEnds()
        {
            var game = new TestGame().Main();
            var saga = game.Resolve(0, MockDecks.Card("Tale", "{G}", "Enchantment — Saga",
                "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after II.)\nI — You gain 1 life.\nII — You gain 10 life."), "G");
            Assert.That(saga.GetCounters(CounterType.Lore), Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(saga.Zone, Is.EqualTo(ZoneType.Battlefield), "The last chapter is still on the stack.");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(51));
            Assert.That(saga.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ABattleCanBeAttackedAndDefeated()
        {
            var front = MockDecks.Card("Siege of Tests", "{G}", "Battle — Siege",
                "(As a Siege enters, choose an opponent to protect it. You and others can attack it. When it's defeated, exile it, then cast it transformed.)\nWhen this Siege enters, you gain 2 life.");
            front.Defense = "3";
            var siege = TestCards.TwoFaced("transform", front, MockDecks.Creature("Tested Hero", "", "Hero", 4, 4));
            var game = new TestGame().Main();
            var battle = game.Resolve(0, siege, "G");
            game.Choose(ChoiceType.Player, "P2", 0);
            game.ResolveStack();
            Assert.That((battle.Defense, game.Player(0).Life), Is.EqualTo((3, 42)));
            Assert.That(battle.ProtectorId, Is.EqualTo(2));

            game.Fight(game.Put(0, Creature(3, 3)), TestGame.On(battle));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(battle.Zone, Is.EqualTo(ZoneType.Exile));
            game.ResolveStack("Cast Tested Hero");
            Assert.That(battle.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(battle.Name, Is.EqualTo("Tested Hero"));
            Assert.That(Stats(battle), Is.EqualTo((4, 4)));
        }

        [Test]
        public void AnAdventurerGoesOnAnAdventureFirst()
        {
            var card = TestCards.TwoFaced("adventure", MockDecks.Creature("Hero", "{1}{G}", "Human", 3, 3),
                MockDecks.Card("Hero's Trip", "{G}", "Sorcery — Adventure", "You gain 2 life. (Then exile this card. You may cast the creature later from exile.)"));
            var game = new TestGame().Main();
            var hero = game.Put(0, card, ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, hero.InstanceId, 1));
            game.PassAround();
            Assert.That((game.Player(0).Life, hero.Zone), Is.EqualTo((42, ZoneType.Exile)));
            game.Submit(new CastSpell(0, hero.InstanceId, 0));
            game.PassAround();
            Assert.That((hero.Zone, hero.Name, hero.Power), Is.EqualTo((ZoneType.Battlefield, "Hero", 3)));
        }

        [Test]
        public void SplitCardsWithFuseCanDoBoth()
        {
            var card = TestCards.TwoFaced("split", MockDecks.Card("Give", "{G}", "Sorcery", "You gain 2 life.\nFuse (You may cast one or both halves of this card from your hand.)"),
                MockDecks.Card("Take", "{B}", "Sorcery", "Target player loses 3 life.\nFuse (You may cast one or both halves of this card from your hand.)"));
            var game = new TestGame().Main();
            var both = game.Put(0, card, ZoneType.Hand);
            Assert.That(both.PlayableFaces.Count(), Is.EqualTo(3));
            game.GiveMana(0, "GB");
            game.Submit(new CastSpell(0, both.InstanceId, 2, new[] { GameTarget.Player(1) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.Zero);
            game.PassAround();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((42, 37)));
        }

        [Test]
        public void DoubleFacedCardsTransform()
        {
            var card = TestCards.TwoFaced("transform", MockDecks.Creature("Villager", "{G}", "Human", 1, 1, "{2}: Transform this creature."),
                MockDecks.Creature("Beast Form", "", "Werewolf", 4, 4, "Trample"));
            var game = new TestGame().Main();
            var villager = game.Resolve(0, card, "G");
            Assert.That(villager.PlayableFaces, Is.EqualTo(new[] { 0 }));
            game.GiveMana(0, "GG");
            game.Submit(new ActivateAbility(0, villager.InstanceId));
            game.PassAround();
            Assert.That((villager.Name, villager.Power), Is.EqualTo(("Beast Form", 4)));
            Assert.That(villager.HasKeyword(Keyword.Trample), Is.True);
            game.Engine.MoveCard(villager, ZoneType.Hand);
            Assert.That(villager.Name, Is.EqualTo("Villager"));
        }

        [Test]
        public void EnteringWithCountersHappensBeforeAnythingElse()
        {
            var game = new TestGame().Main();
            var hydra = game.Cast(0, TestCards.WithStats(MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "This creature enters with X +1/+1 counters on it."), "0", "0"), "GGGG");
            game.Choose(ChoiceType.X, "X = 3");
            game.PassAround();
            Assert.That(hydra.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Stats(hydra), Is.EqualTo((3, 3)));
        }

        [Test]
        public void TokenDefinitionsAreComplete()
        {
            Assert.That(Tokens.FindArtifact("Treasure"), Is.Not.Null);
            Assert.That(Tokens.FindArtifact("Spaceship"), Is.Null);
        }

        [Test]
        public void ProliferateAddsOneCounterOfEachKind()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, TestGame.Bear);
            mine.AddCounters(CounterType.PlusOnePlusOne, 2);
            mine.AddCounters("charge", 1);
            var theirs = game.Put(1, TestGame.Bear);
            theirs.AddCounters(CounterType.PlusOnePlusOne, 1);
            game.Put(0, TestGame.Bear);
            game.Player(2).PoisonCounters = 3;
            game.Resolve(0, TestCards.Sorcery("Proliferate."), "G");
            Assert.That(game.Options, Is.EqualTo(new[] { "Bear (P0)", "Bear (P1)", "P2", "Nothing more" }));
            game.Choose(ChoiceType.Card, "Bear (P0)", 0);
            game.Choose(ChoiceType.Card, "P2", 0);
            game.Choose(ChoiceType.Card, "Nothing more", 0);
            Assert.That((mine.GetCounters(CounterType.PlusOnePlusOne), mine.GetCounters("charge")), Is.EqualTo((3, 2)));
            Assert.That((theirs.GetCounters(CounterType.PlusOnePlusOne), game.Player(2).PoisonCounters), Is.EqualTo((1, 4)));
        }

        [TestCase('B', "Reveal", false)]
        [TestCase('B', "Let it enter tapped", true)]
        [TestCase('R', null, true)]
        public void SomeLandsAskForACardInHand(char basic, string answer, bool entersTapped)
        {
            var game = new TestGame().Main();
            var card = MockDecks.Card("Choked Estuary", "", "Land",
                "As this land enters, you may reveal an Island or Swamp card from your hand. If you don't, this land enters tapped.\n{T}: Add {U} or {B}.");
            var land = game.Put(0, card, ZoneType.Hand);
            game.Put(0, MockDecks.BasicLand(basic), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            if (answer != null) game.Choose(ChoiceType.Card, answer, 0);
            Assert.That((land.Zone, land.IsTapped), Is.EqualTo((ZoneType.Battlefield, entersTapped)));
        }
    }
}

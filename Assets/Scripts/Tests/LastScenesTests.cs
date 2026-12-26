using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Often played cards with a wording of their own: casting from other places, notes about how something was cast or paid, permanents that
    /// become something else, and numbers that depend on a whole scene. With the official text and rulings.
    /// </summary>
    public sealed class LastScenesTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Relic => MockDecks.Card("Relic", "{2}", "Artifact", "");
        private static CardDefinition Murder => MockDecks.Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Plus(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static IGameEffects Do(TestGame game) => game.Engine;

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static IEnumerable<CastSpell> Casts(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Where(a => a.CardId == card.InstanceId);

        private static bool CanUse(TestGame game, int player, CardInstance card, string text)
        {
            var abilities = card.Effective.Activated.ToList();
            return LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && abilities[a.AbilityIndex].Text.Contains(text));
        }

        private static CardInstance[] Fill(TestGame game, int player, int number, ZoneType zone = ZoneType.Hand) => Enumerable.Range(0, number).Select(_ => game.Put(player, Relic, zone)).ToArray();

        /// <summary>Answers every open question with the first of these texts that is offered, or else with the first answer.</summary>
        private static void Settle(TestGame game, params string[] wanted)
        {
            for (var i = 0; i < 100; i++)
            {
                game.ResolveStack();
                if (game.State.PendingChoice == null) return;
                var options = game.Options;
                game.Choose(wanted.Select(w => options.FindIndex(o => o.Contains(w))).Where(n => n >= 0).DefaultIfEmpty(0).First());
            }
            Assert.Fail("There is no end of questions.");
        }

        // ---------------------------------------------------------------- Casting from other places

        [Test]
        public void EmetSelchCastsWhenAnOpponentLosesLife()
        {
            var game = Start();
            game.Put(0, Real("Emet-Selch of the Third Seat"));
            var (first, second) = (game.Put(0, Bolt, ZoneType.Graveyard), game.Put(0, Bolt, ZoneType.Graveyard));
            game.GiveMana(0, "RR");
            game.Resolve(0, TestCards.Sorcery("Each opponent loses 1 life."), "G");
            Settle(game, "Cast", "P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            Assert.That(new[] { first.Zone, second.Zone }, Is.EquivalentTo(new[] { ZoneType.Exile, ZoneType.Graveyard }));
        }

        [Test]
        public void AminatousAuguryCastsOneSpellOfEachType()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.PutOnTop(0, Relic);
            var land = game.PutOnTop(0, Forest);
            var creatures = new[] { game.PutOnTop(0, Bear), game.PutOnTop(0, Bear) };
            var spells = new[] { game.PutOnTop(0, Bolt), game.PutOnTop(0, MockDecks.Card("Gain", "{4}", "Sorcery", "You gain 4 life.")) };
            game.Cast(0, Real("Aminatou's Augury"), "CCCCCCUU");
            Settle(game, "Forest");
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Submit(Casts(game, 0, creatures[0]).First());
            Settle(game);
            Assert.That(Casts(game, 0, creatures[1]), Is.Empty);
            game.Submit(Casts(game, 0, spells[1]).First());
            Settle(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
            Assert.That(Casts(game, 0, spells[0]), Is.Not.Empty);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(Casts(game, 0, spells[0]), Is.Empty);
        }

        [Test]
        public void OneWithTheMultiverseCastsOneSpellForFree()
        {
            var game = Start();
            game.Put(0, Real("One with the Multiverse"));
            var (hand, top) = (game.Put(0, Creature("Titan", "{9}{G}", 9, 9), ZoneType.Hand), game.PutOnTop(0, Creature("Colossus", "{9}{G}", 9, 9)));
            Assert.That(Casts(game, 0, top), Is.Not.Empty);
            game.Submit(Casts(game, 0, hand).First());
            Settle(game);
            Assert.That(hand.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(Casts(game, 0, top), Is.Empty);
        }

        [Test]
        public void ThundermaneDragonGivesHaste()
        {
            var game = Start();
            game.Put(0, Real("Thundermane Dragon"));
            var small = game.PutOnTop(0, Bear);
            game.GiveMana(0, "CG");
            Assert.That(Casts(game, 0, small), Is.Empty);
            var large = game.PutOnTop(0, Creature("Large", "{G}", 4, 4));
            game.Submit(Casts(game, 0, large).First());
            Settle(game);
            Assert.That(large.HasKeyword(Keyword.Haste), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(large.HasKeyword(Keyword.Haste), Is.False);
        }

        [Test]
        public void SerraParagonGivesTheCardItsLastAbility()
        {
            var game = Start();
            game.Put(0, Real("Serra Paragon"));
            var (bear, relic) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Relic, ZoneType.Graveyard));
            game.GiveMana(0, "CGCC");
            game.Submit(Casts(game, 0, bear).First());
            Settle(game);
            Assert.That(Casts(game, 0, relic), Is.Empty);
            game.Resolve(0, Murder, "B", On(bear));
            Settle(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void TinybonesStealsWhatIsDiscarded()
        {
            var game = Start();
            var tiny = game.Put(0, Real("Tinybones, Bauble Burglar"));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(0, "CCCB");
            game.Use(0, tiny, "Each opponent discards");
            Settle(game);
            Assert.That((bolt.Zone, bolt.GetCounters("stash")), Is.EqualTo((ZoneType.Exile, 1)));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            Settle(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GontiGivesTreasuresForForeignSpells()
        {
            var game = Start();
            game.Put(0, Real("Gonti, Night Minister"));
            var (bear, top) = (game.Put(0, Bear), game.PutOnTop(1, Bolt));
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((top.Zone, top.IsKnownTo(0), top.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false)));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, top.InstanceId, targets: new[] { At(2) }));
            Settle(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void GontiLetsOtherPlayersPlayWhatTheirCreaturesFind()
        {
            var game = Start();
            game.Put(0, Real("Gonti, Night Minister"));
            var theirs = game.Put(2, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            var top = game.PutOnTop(1, Bolt);
            game.Fight(theirs, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((top.Zone, top.IsKnownTo(2), top.IsKnownTo(0), top.IsKnownTo(1)), Is.EqualTo((ZoneType.Exile, true, false, false)));
            game.GiveMana(2, "G");
            game.Submit(new CastSpell(2, top.InstanceId, targets: new[] { At(3) }));
            Settle(game);
            Assert.That((game.Player(3).Life, game.Named(2, "Treasure").Count, game.Named(0, "Treasure").Count), Is.EqualTo((37, 1, 0)));

            // Creatures that hit you find nothing, because you are not one of your opponents.
            var other = game.Put(3, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
            var mine = game.PutOnTop(0, Bolt);
            game.Fight(other, At(0));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void OscorpIndustriesIsPlayedAfterItWasDiscarded()
        {
            var game = Start();
            var land = game.Put(0, Real("Oscorp Industries"), ZoneType.Graveyard);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>(), Is.Empty);
            game.Engine.MoveCard(land, ZoneType.Hand);
            game.Resolve(0, TestCards.Sorcery("Discard a card."), "G");
            Settle(game);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>().Single());
            Settle(game);
            Assert.That((land.Zone, land.IsTapped, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, true, 38)));
            game.Engine.MoveCard(land, ZoneType.Graveyard);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<PlayLand>(), Is.Empty);
        }

        [Test]
        public void PlanetariumCastsAfterScryOnceATurn()
        {
            var game = Start();
            var planetarium = game.Put(0, Real("Planetarium of Wan Shi Tong"));
            var bear = game.PutOnTop(0, Bear);
            game.GiveMana(0, "C");
            game.Use(0, planetarium, "Scry 2");
            Settle(game, "Leave it on top", "Cast");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            var other = game.PutOnTop(0, Bear);
            game.Resolve(0, TestCards.Sorcery("Scry 1."), "G");
            Settle(game, "Leave it on top", "Cast");
            Assert.That(other.Zone, Is.Not.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RainOfRichesCascadesForTreasure()
        {
            var game = Start();
            game.Resolve(0, Real("Rain of Riches"), "CCCRR");
            Settle(game);
            var cheap = game.PutOnTop(0, Creature("Cheap", "{G}", 1, 1));
            var plain = game.Resolve(0, Bear, "CG");
            Settle(game, "Cast");
            Assert.That(plain.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(cheap.Zone, Is.EqualTo(ZoneType.Library));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PutOnTop(0, Creature("Cheaper", "{G}", 1, 1));
            var paid = game.Put(0, Bear, ZoneType.Hand);
            foreach (var treasure in game.Named(0, "Treasure")) { game.Submit(new TapForMana(0, treasure.InstanceId, 4)); }
            game.Submit(new CastSpell(0, paid.InstanceId));
            Settle(game, "Cast");
            Assert.That(game.Named(0, "Cheaper").Count, Is.EqualTo(1));
        }

        [Test]
        public void EnsnaredByTheMaraOffersABadChoice()
        {
            var game = Start();
            foreach (var player in new[] { 1, 2, 3 }) { for (var i = 0; i < 4; i++) game.PutOnTop(player, Bear); }
            game.Cast(0, Real("Ensnared by the Mara"), "CCRR");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(1);
            Settle(game, "Cast");
            Assert.That(game.Player(1).Life, Is.EqualTo(32));
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(2));
        }

        [Test]
        public void WandOfWonderCastsWhatOthersExile()
        {
            var game = Start();
            var wand = game.Put(0, Real("Wand of Wonder"));
            foreach (var player in new[] { 1, 2, 3 }) game.PutOnTop(player, Bolt);
            game.GiveMana(0, "CCCC");
            game.Use(0, wand, "Roll a d20");
            Settle(game, "Cast", "P1");
            Assert.That(game.Player(1).Life, Is.LessThanOrEqualTo(37));
            Assert.That(game.State.Players.Sum(p => p.Exile.Count(c => c.Name == "Bolt")) + (40 - game.Player(1).Life) / 3, Is.EqualTo(3));
        }

        [Test]
        public void WanderingArchaicCopiesUnpaidSpells()
        {
            var game = Start();
            game.Put(1, Two("Wandering Archaic"));
            game.Cast(0, Bolt, "R", At(2));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Null.Or.Property("PlayerId").Not.EqualTo(2));
            Settle(game, "Don't", "Yes", "P0");
            Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(154));
        }

        [Test]
        public void CharredFoyerLetsYouPlayACardEachTurn()
        {
            var game = Start();
            var room = game.Resolve(0, Two("Charred Foyer"), "CCCR");
            Settle(game);
            game.AdvanceTo(TurnStep.EndStep, 3);
            var top = game.PutOnTop(0, Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(Casts(game, 0, top), Is.Empty);
            game.GiveMana(0, "CCCCRR");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == room.InstanceId));
            Settle(game);
            game.Submit(Casts(game, 0, top).First());
            Settle(game);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- How it was cast or paid

        [Test]
        public void SatoruDrawsForFreeCreatures()
        {
            var game = Start();
            game.Put(0, Real("Satoru, the Infiltrator"));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, TestCards.Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(bear));
            Settle(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(1));
            game.Resolve(0, Bear, "CG");
            Settle(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(1));
            game.Resolve(0, Creature("Free", "{0}", 1, 1), "");
            Settle(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(2));
        }

        [Test]
        public void JeweledAmuletRemembersTheMana()
        {
            var game = Start();
            var amulet = game.Put(0, Real("Jeweled Amulet"));
            game.GiveMana(0, "U");
            game.Use(0, amulet, "Note the type");
            game.PassAround();
            Assert.That(amulet.GetCounters("charge"), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == amulet.InstanceId));
            Settle(game);
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("{U}"));
            Assert.That(amulet.GetCounters("charge"), Is.Zero);
        }

        [Test]
        public void StudyHallScriesForTheCommander()
        {
            var game = Start();
            var hall = game.Put(0, Real("Study Hall"));
            var commander = game.Put(0, MockDecks.Card("Leader", "{G}", "Legendary Creature — Elf", "", 2, 2), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "C");
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().FirstOrDefault(a => a.CardId == hall.InstanceId);
            if (way != null) game.Submit(way); else game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Last(a => a.CardId == hall.InstanceId));
            if (game.State.PendingChoice != null) game.Say("G");
            game.Submit(Casts(game, 0, commander).First());
            game.PassAround();
            Assert.That(game.State.PendingChoice?.Prompt, Does.Contain("cry").Or.Contain("bottom"));
        }

        [Test]
        public void YunaAddsCountersToTheNextCreature()
        {
            var game = Start();
            var yuna = game.Put(0, Real("Yuna, Grand Summoner"));
            var way = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().FirstOrDefault(a => a.CardId == yuna.InstanceId);
            if (way != null) game.Submit(way); else game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == yuna.InstanceId));
            Settle(game);
            var one = game.Resolve(0, Bear, "CG");
            Settle(game);
            var two = game.Resolve(0, Bear, "CG");
            Assert.That(new[] { Plus(one), Plus(two) }, Is.EqualTo(new[] { 2, 0 }));
            game.Resolve(0, Murder, "B", On(one));
            Settle(game, "Bear (P0)", "Yes");
            Assert.That(Plus(two), Is.EqualTo(2));
        }

        [Test]
        public void LifestreamsBlessingGainsLifeFromExile()
        {
            var game = Start();
            game.Put(0, Creature("Giant", "{G}", 4, 4));
            var blessing = game.Put(0, Real("Lifestream's Blessing"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == blessing.InstanceId));
            Settle(game);
            Assert.That(blessing.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var cards = game.Player(0).Hand.Count();
            game.GiveMana(0, "CCCCG");
            game.Submit(Casts(game, 0, blessing).First());
            Settle(game);
            Assert.That((game.Player(0).Hand.Count() - cards, game.Player(0).Life), Is.EqualTo((4, 48)));
        }

        [Test]
        public void ManaSculptGivesManaLater()
        {
            var game = Start();
            game.Put(0, Creature("Sage", "{U}", 1, 1, "Wizard"));
            var spell = game.Cast(0, Creature("Titan", "{4}{G}", 5, 5), "CCCCG");
            game.Resolve(0, Real("Mana Sculpt"), "CUU", On(spell));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Settle(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(5));
        }

        [Test]
        public void ThievingSkydiverTakesUpToX()
        {
            var game = Start();
            var (sword, relic) = (game.Put(1, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {2}")), game.Put(1, Relic));
            var diver = game.Put(0, Real("Thieving Skydiver"), ZoneType.Hand);
            game.GiveMana(0, "CCU");
            game.Submit(new CastSpell(0, diver.InstanceId, option: "Kicker", x: 1));
            Settle(game);
            Assert.That(new[] { sword.ControllerId, relic.ControllerId }, Is.EqualTo(new[] { 0, 1 }));
            Assert.That(diver.Power, Is.EqualTo(4));
        }

        [Test]
        public void PerchProtectionGivesATurnAway()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Perch Protection"), ZoneType.Hand);
            game.GiveMana(0, "CCCCWW");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Gift an extra turn"));
            Settle(game, "P2");
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.PhasedOut));
            game.Resolve(0, Bolt, "R", At(1));
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Becoming something else

        [Test]
        public void DuplicantTakesWhatItExiled()
        {
            var game = Start();
            var giant = game.Put(1, Creature("Giant", "{G}", 7, 6, "Giant Warrior"));
            var duplicant = game.Cast(0, Real("Duplicant"), "CCCCCC");
            Settle(game, "Giant", "Yes");
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That((duplicant.Power, duplicant.Toughness), Is.EqualTo((7, 6)));
            Assert.That(new[] { "Giant", "Warrior", "Shapeshifter" }.All(t => duplicant.Effective.HasType(t)), Is.True);
        }

        [Test]
        public void YedoraPlantsForests()
        {
            var game = Start();
            game.Put(0, Real("Yedora, Grave Gardener"));
            var bear = game.Put(0, Creature("Runner", "{G}", 2, 2));
            game.Resolve(0, Murder, "B", On(bear));
            Settle(game, "Yes");
            Assert.That((bear.Zone, bear.IsFaceDown, bear.IsCreature), Is.EqualTo((ZoneType.Battlefield, true, false)));
            Assert.That(bear.Effective.HasType("Forest"), Is.True);
            Assert.That(bear.Name, Does.Not.Contain("Runner"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(a => a.CardId == bear.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("{G}"));
            Assert.That(CanUse(game, 0, bear, "up"), Is.False);
        }

        [Test]
        public void WitnessProtectionHidesEverything()
        {
            var game = Start();
            var angel = game.Put(1, MockDecks.Card("Seraph", "{W}", "Legendary Artifact Creature — Angel", "Flying", 4, 4));
            game.Resolve(0, Real("Witness Protection"), "U", On(angel));
            Assert.That((angel.Name, angel.Power, angel.Toughness), Is.EqualTo(("Legitimate Businessperson", 1, 1)));
            Assert.That(angel.HasKeyword(Keyword.Flying), Is.False);
            Assert.That(angel.Effective.HasType("Citizen") && !angel.Effective.HasType("Angel") && !angel.Effective.HasType("Artifact"), Is.True);
            Assert.That(angel.Effective.Colors, Is.EquivalentTo(new[] { ManaType.G, ManaType.W }));
        }

        [Test]
        public void MutableExplorerBringsAMutavault()
        {
            var game = Start();
            game.Resolve(0, Real("Mutable Explorer"), "CCG");
            Settle(game);
            var vault = game.Named(0, "Mutavault").Single();
            Assert.That((vault.IsTapped, vault.IsToken, vault.IsCreature), Is.EqualTo((true, true, false)));
            game.GiveMana(0, "C");
            game.Use(0, vault, "becomes a 2/2");
            game.PassAround();
            Assert.That((vault.Power, vault.IsCreature, vault.Effective.HasType("Goblin")), Is.EqualTo((2, true, true)));
        }

        [Test]
        public void UltimaTurnsALandIntoAColorlessOne()
        {
            var game = Start();
            var ultima = game.Put(0, Real("Ultima, Origin of Oblivion"));
            var land = game.Put(0, Forest);
            game.Attack((ultima, At(1)));
            Settle(game, "Forest");
            Assert.That(land.Effective.HasType("Forest"), Is.False);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == land.InstanceId));
            Settle(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
        }

        [Test]
        public void TidebinderCountersAndSilences()
        {
            var game = Start();
            var pinger = game.Put(0, MockDecks.Card("Pinger", "{R}", "Creature — Goblin", "{T}: This creature deals 1 damage to target player.", 1, 1));
            game.Use(0, pinger, "deals 1", At(1));
            game.Pass();
            var tide = game.Cast(1, Real("Tishana's Tidebinder"), "CCU");
            Settle(game, "Pinger");
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(pinger.Effective.Activated.Count(), Is.Zero);
            game.Resolve(0, Murder, "B", On(tide));
            Assert.That(pinger.Effective.Activated.Count(), Is.EqualTo(1));
        }

        [Test]
        public void DruidClassMakesALandAsLargeAsYourLands()
        {
            var game = Start();
            var druid = game.Put(0, Real("Druid Class"));
            var lands = new[] { game.Put(0, Forest), game.Put(0, Forest), game.Put(0, Forest) };
            game.GiveMana(0, "CCGCCCCG");
            game.Use(0, druid, "Level 2");
            game.PassAround();
            game.Use(0, druid, "Level 3");
            Settle(game, "Forest");
            var creature = lands.Single(l => l.IsCreature);
            Assert.That((creature.Power, creature.Toughness, creature.HasKeyword(Keyword.Haste)), Is.EqualTo((3, 3, true)));
            game.Put(0, Forest);
            Assert.That(creature.Power, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(creature.IsCreature, Is.True);
        }

        [Test]
        public void GoblinWelderSwapsArtifacts()
        {
            var game = Start();
            var welder = game.Put(0, Real("Goblin Welder"));
            var (old, better) = (game.Put(1, Relic), game.Put(1, MockDecks.Card("Engine", "{7}", "Artifact", ""), ZoneType.Graveyard));
            game.Use(0, welder, "Choose target artifact", On(old), On(better));
            Settle(game);
            Assert.That(new[] { old.Zone, better.Zone }, Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
            Assert.That(better.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void MasterBiomancerMakesMutants()
        {
            var game = Start();
            var biomancer = game.Put(0, Real("Master Biomancer"));
            Do(game).AddCounters(biomancer.InstanceId, CounterType.PlusOnePlusOne, 1);
            var bear = game.Resolve(0, Bear, "CG");
            Assert.That((Plus(bear), bear.Effective.HasType("Mutant"), bear.Effective.HasType("Bear")), Is.EqualTo((3, true, true)));
        }

        // ---------------------------------------------------------------- Later

        [Test]
        public void GiftOfImmortalityComesBackToTheCreature()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            var gift = game.Resolve(0, Real("Gift of Immortality"), "CCW", On(bear));
            game.Resolve(0, Murder, "B", On(bear));
            Settle(game);
            Assert.That(new[] { bear.Zone, gift.Zone }, Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
            game.AdvanceTo(TurnStep.EndStep);
            Settle(game);
            Assert.That((gift.Zone, gift.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)bear.InstanceId)));
        }

        [Test]
        public void GiftOfImmortalityStaysWithoutTheCreature()
        {
            var game = Start();
            var bear = game.Put(0, Bear);
            var gift = game.Resolve(0, Real("Gift of Immortality"), "CCW", On(bear));
            game.Resolve(0, Murder, "B", On(bear));
            Settle(game);
            game.Resolve(0, Murder, "B", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            Settle(game);
            Assert.That(gift.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void LibraryOfLengKeepsDiscardedCards()
        {
            var game = Start();
            game.Put(1, Real("Library of Leng"));
            var card = game.Put(1, Bolt, ZoneType.Hand);
            game.Resolve(0, TestCards.Sorcery("Target player discards a card."), "G", At(1));
            Settle(game, "op of", "Yes");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Library));
            Assert.That(game.Player(1).Library.First(), Is.EqualTo(card));
        }

        [Test]
        public void OutOfTheTombsReplacesTheLastDraw()
        {
            var game = Start();
            game.Put(0, Real("Out of the Tombs"));
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Settle(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(0).HasLost, Is.False);
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Settle(game);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void WheelOfMisfortuneComparesSecretNumbers()
        {
            var game = Start();
            foreach (var player in game.State.Players) Fill(game, player.PlayerId, 1);
            game.Cast(0, Real("Wheel of Misfortune"), "CCR");
            game.ResolveStack();
            foreach (var number in new[] { "5", "0", "3", "5" })
            {
                Assert.That(game.State.PendingChoice, Is.Not.Null);
                game.Choose(game.Options.FindIndex(o => o == number));
            }
            Settle(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 35, 40, 40, 35 }));
            Assert.That(game.State.Players.Select(p => p.Hand.Count()), Is.EqualTo(new[] { 7, 1, 7, 7 }));
        }

        [Test]
        public void HourglassReturnsEverythingWithX()
        {
            var game = Start();
            var hourglass = game.Put(0, Real("Hourglass of the Lost"));
            Do(game).AddCounters(hourglass.InstanceId, "time", 3);
            var (bear, relic, large) = (game.Put(0, Bear, ZoneType.Graveyard), game.Put(0, Relic, ZoneType.Graveyard), game.Put(0, Creature("Large", "{5}", 5, 5), ZoneType.Graveyard));
            var index = hourglass.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Return each"));
            game.Submit(new ActivateAbility(0, hourglass.InstanceId, index, x: 2));
            Settle(game);
            Assert.That(new[] { bear.Zone, relic.Zone, large.Zone, hourglass.Zone }, Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Exile }));
        }

        [Test]
        public void ZackFairHandsEverythingOver()
        {
            var game = Start();
            var (zack, bear, sword) = (game.Resolve(0, Real("Zack Fair"), "W"), game.Put(0, Bear), game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}")));
            game.GiveMana(0, "CC");
            game.Use(0, sword, "quip", On(zack));
            game.PassAround();
            game.Use(0, zack, "Sacrifice", On(bear));
            Settle(game);
            Assert.That((Plus(bear), bear.Power, bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((1, 5, true)));
        }

        [Test]
        public void ClockspinningMovesCountersOnSuspendedCards()
        {
            var game = Start();
            var kraken = game.Put(0, Real("Deep-Sea Kraken"), ZoneType.Hand);
            game.GiveMana(0, "CCU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == kraken.InstanceId));
            Settle(game);
            Assert.That(kraken.GetCounters("time"), Is.EqualTo(9));
            game.Resolve(0, Real("Clockspinning"), "U", On(kraken));
            Settle(game, "emove");
            Assert.That(kraken.GetCounters("time"), Is.EqualTo(8));
            game.GiveMana(0, "CR");
            game.Submit(new CastSpell(0, game.Put(0, Real("Fury Charm"), ZoneType.Hand).InstanceId, targets: new[] { On(kraken) }, modes: new[] { 2 }));
            Settle(game);
            Assert.That(kraken.GetCounters("time"), Is.EqualTo(6));
        }

        [Test]
        public void TheAethersparkGrowsWithItsCreature()
        {
            var game = Start();
            var (spark, bear) = (game.Resolve(0, Real("The Aetherspark"), "CCCC"), game.Put(0, Bear));
            var loyalty = spark.GetCounters(CounterType.Loyalty);
            game.Use(0, spark, "Attach", On(bear));
            game.PassAround();
            Assert.That((spark.AttachedToId, bear.Power), Is.EqualTo(((int?)bear.InstanceId, 3)));
            game.Fight(bear, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(spark.GetCounters(CounterType.Loyalty), Is.EqualTo(loyalty + 1 + 3));
            var enemy = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new[] { new AttackDeclaration(enemy.InstanceId, On(spark)) })), Is.Not.Null);
        }

        [Test]
        public void OdricChoosesTheBlocks()
        {
            var game = Start();
            var odric = game.Put(0, Real("Odric, Master Tactician"));
            var bears = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            game.Put(1, Creature("Wall", "{G}", 0, 9));
            game.Attack((odric, At(1)), (bears[0], At(1)), (bears[1], At(1)), (bears[2], At(1)));
            game.ResolveStack();
            while (game.State.Decision == DecisionType.Priority) game.Pass();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Block Bear");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(33));
        }

        [Test]
        public void NotOfThisWorldIsFreeForLargeCreatures()
        {
            var game = Start();
            var (small, large) = (game.Put(1, Bear), game.Put(1, Creature("Giant", "{G}", 7, 7)));
            var counter = game.Put(1, Real("Not of This World"), ZoneType.Hand);
            var first = game.Cast(0, Murder, "B", On(small));
            game.Pass();
            Assert.That(Casts(game, 1, counter), Is.Empty);
            while (game.State.Stack.Count > 0) game.Pass();
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
            var second = game.Cast(0, Murder, "B", On(large));
            game.Pass();
            game.Submit(new CastSpell(1, counter.InstanceId, targets: new[] { On(second) }));
            Settle(game);
            Assert.That(large.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void RavenousTyrannosaurusTramplesOverCreatures()
        {
            var game = Start();
            var (rex, bear) = (game.Put(0, Real("Ravenous Tyrannosaurus")), game.Put(2, Bear));
            game.Attack((rex, At(1)));
            Settle(game, "Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(2).Life, Is.EqualTo(36));
        }

        [Test]
        public void MariTurnsHitCountersIntoTreasures()
        {
            var game = Start();
            var mari = game.Put(0, Real("Mari, the Killing Quill"));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Murder, "B", On(bear));
            Settle(game);
            Assert.That((bear.Zone, bear.GetCounters("hit")), Is.EqualTo((ZoneType.Exile, 1)));
            game.Fight(mari, At(1));
            while (game.State.Step != TurnStep.PostcombatMain) { if (game.State.PendingChoice != null) game.Choose(0); else game.Pass(); }
            Assert.That(bear.GetCounters("hit"), Is.Zero);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(2));
        }

        [Test]
        public void ShadrixGivesToDifferentPlayers()
        {
            var game = Start();
            game.Put(0, Real("Shadrix Silverquill"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice != null && game.State.PendingChoice.Type != ChoiceType.Target) game.Say(game.Options.FirstOrDefault(o => o.Contains("Inkling")) ?? game.Options.First(o => o.Contains("draws a card") || o.StartsWith("Yes")));
            game.Say("P0");
            if (game.State.PendingChoice != null) { Assert.That(game.Options, Has.None.EqualTo("P0")); game.Say("P1"); }
            Settle(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        [Test]
        public void KozilekManifestsFromHands()
        {
            var game = Start();
            Fill(game, 1, 3);
            var kozilek = game.Cast(0, Real("Kozilek, the Broken Reality"), "CCCCCCCCC");
            while (game.State.PendingChoice != null) game.Say(game.Options.FirstOrDefault(o => o == "P1") ?? game.Options.First(o => o.Contains("No ")));
            Settle(game);
            Assert.That(game.Player(1).Battlefield.Count(c => c.IsFaceDown), Is.EqualTo(2));
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(2));
            Assert.That(kozilek.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ReckonerBankbusterEndsWithAPilot()
        {
            var game = Start();
            var vehicle = game.Resolve(0, Real("Reckoner Bankbuster"), "CC");
            Assert.That(vehicle.GetCounters("charge"), Is.EqualTo(3));
            Do(game).AddCounters(vehicle.InstanceId, "charge", -2);
            game.GiveMana(0, "CC");
            game.Use(0, vehicle, "Draw a card");
            game.PassAround();
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Name), Is.EquivalentTo(new[] { "Treasure", "Pilot" }));
        }

        [Test]
        public void CliveDrawsForDevotionAndBecomesIfrit()
        {
            var game = Start();
            Fill(game, 0, 3);
            var clive = game.Cast(0, Two("Clive, Ifrit's Dominant"), "CCCCRR");
            Settle(game, "Yes");
            var red = clive.Face.ManaCost.Text.Split('R').Length - 1;
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(red));
            clive.SummoningSickness = false;
            game.GiveMana(0, "CCCCRR");
            game.Use(0, clive, "transformed");
            Settle(game, "No ");
            Assert.That(clive.Name, Is.EqualTo("Ifrit, Warden of Inferno"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Settle(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(4));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Settle(game, "Leave", "No");
            Assert.That(clive.Name, Is.EqualTo("Clive, Ifrit's Dominant"));
        }

        // ---------------------------------------------------------------- Numbers

        [Test]
        public void CometStormHitsOneMoreForEachKick()
        {
            var game = Start();
            var storm = game.Put(0, Real("Comet Storm"), ZoneType.Hand);
            game.GiveMana(0, "CCCCRR");
            game.Submit(new CastSpell(0, storm.InstanceId, option: "Kicker", x: 2));
            var next = 1;
            while (game.State.PendingChoice != null)
            {
                var options = game.Options;
                var target = options.FindIndex(o => o == "P" + next);
                if (target >= 0) next++;
                game.Choose(target >= 0 ? target : options.FindIndex(o => o.Contains("2")) is var two && two >= 0 ? two : 0);
            }
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38, 38 }));
        }

        [Test]
        public void DivinersPortentCountsTheHand()
        {
            var game = Start();
            Fill(game, 0, 15);
            var portent = game.Put(0, Real("Diviner's Portent"), ZoneType.Hand);
            game.GiveMana(0, "CCUUU");
            game.Submit(new CastSpell(0, portent.InstanceId, x: 2));
            game.ResolveStack();
            // With 15 cards every roll is high enough to scry first.
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("scry"));
            Settle(game);
            Assert.That(game.Player(0).Hand.Count(), Is.EqualTo(17));
        }

        [Test]
        public void ElugeFloodsLandsForCheaperSpells()
        {
            var game = Start();
            game.Put(0, Forest);
            game.Put(0, MockDecks.BasicLand('U'));
            var eluge = game.Cast(0, Real("Eluge, the Shoreless Sea"), "CUUU");
            Settle(game, "Forest");
            Assert.That((eluge.Power, eluge.Toughness), Is.EqualTo((2, 2)));
            var (one, two) = (game.Put(0, MockDecks.Card("Insight", "{U}", "Sorcery", "You gain 1 life."), ZoneType.Hand), game.Put(0, MockDecks.Card("Second", "{U}", "Sorcery", "You gain 1 life."), ZoneType.Hand));
            game.Submit(Casts(game, 0, one).First());
            Settle(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, two.InstanceId)), Is.Not.Null);
        }

        [Test]
        public void FighterClassHelpsWithEquipment()
        {
            var game = Start();
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {3}"), ZoneType.Library);
            var fighter = game.Cast(0, Real("Fighter Class"), "RW");
            Settle(game, "Sword");
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Hand));
            game.Engine.MoveCard(sword, ZoneType.Battlefield);
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Creature("Wall", "{G}", 0, 9)));
            game.GiveMana(0, "CRWCCCRWC");
            game.Use(0, fighter, "Level 2");
            game.PassAround();
            game.Use(0, sword, "quip", On(bear));
            game.PassAround();
            Assert.That(bear.Power, Is.EqualTo(4));
            game.Use(0, fighter, "Level 3");
            game.PassAround();
            game.Attack((bear, At(1)));
            Settle(game, "Wall");
            while (game.State.Decision == DecisionType.Priority) game.Pass();
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1)), Is.Not.Null);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(wall.InstanceId, bear.InstanceId) }));
        }

        [Test]
        public void IchormoonGauntletGivesPlaneswalkersMore()
        {
            var game = Start();
            game.Put(0, Real("Ichormoon Gauntlet"));
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", "+1: You gain 1 life."));
            Do(game).AddCounters(walker.InstanceId, CounterType.Loyalty, 12);
            game.Cast(0, TestCards.Sorcery("You gain 1 life."), "G");
            Settle(game, "Walker");
            Assert.That(walker.GetCounters(CounterType.Loyalty), Is.EqualTo(13));
            game.Use(0, walker, "extra turn");
            game.PassAround();
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void LaezelsAcrobaticsBringsEverybodyBack()
        {
            var game = Start();
            var (bear, token) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Cast(0, Real("Lae'zel's Acrobatics"), "CCCW");
            Settle(game);
            Assert.That(new[] { bear.Zone, token.Zone }, Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Battlefield }));
            game.AdvanceTo(TurnStep.EndStep);
            Settle(game);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TophGivesLessonsOneMoreCounter()
        {
            var game = Start();
            game.Put(0, Real("Toph, Hardheaded Teacher"));
            var land = game.Put(0, Forest);
            game.Cast(0, TestCards.Sorcery("You gain 1 life."), "G");
            Settle(game, "Forest");
            Assert.That(Plus(land), Is.EqualTo(1));
            game.Cast(0, MockDecks.Card("Lecture", "{G}", "Sorcery — Lesson", "You gain 1 life."), "G");
            Settle(game, "Forest");
            Assert.That(Plus(land), Is.EqualTo(3));
        }

        [Test]
        public void WayOfThePyromancerBringsAJace()
        {
            var game = Start();
            game.Cast(0, Real("Way of the Pyromancer"), "CR");
            Settle(game);
            var jace = game.Player(0).Battlefield.Single(c => c.IsPlaneswalker);
            Assert.That((jace.GetCounters(CounterType.Loyalty), jace.IsToken), Is.EqualTo((2, true)));
            game.Use(0, jace, "Add {R}");
            Settle(game);
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("{R}"));
            Assert.That(CanUse(game, 0, jace, "Surveil"), Is.False);
        }

        [Test]
        public void TempleOfTheDragonQueenWantsADragon([Values(true, false)] bool hasDragon)
        {
            var game = Start();
            if (hasDragon) game.Put(0, Creature("Drake", "{R}", 1, 1, "Dragon"), ZoneType.Hand);
            var temple = game.Put(0, Real("Temple of the Dragon Queen"), ZoneType.Hand);
            game.Submit(new PlayLand(0, temple.InstanceId));
            while (game.State.PendingChoice != null) game.Say(game.Options.FirstOrDefault(o => o.Contains("Drake") || o == "Black") ?? game.Options[0]);
            Assert.That(temple.IsTapped, Is.Not.EqualTo(hasDragon));
            if (!hasDragon) return;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == temple.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("{B}"));
        }

        [Test]
        public void BiomancersFamiliarMakesAbilitiesCheaper()
        {
            var game = Start();
            var familiar = game.Put(0, Real("Biomancer's Familiar"));
            var mutant = game.Put(0, MockDecks.Card("Grower", "{G}", "Creature — Mutant", "{3}{G}: Adapt 1.", 1, 1));
            game.GiveMana(0, "CGCG");
            game.Use(0, mutant, "dapt");
            Settle(game);
            Assert.That(Plus(mutant), Is.EqualTo(1));
            game.Use(0, familiar, "The next time", On(mutant));
            game.PassAround();
            game.Use(0, mutant, "dapt");
            Settle(game);
            Assert.That(Plus(mutant), Is.EqualTo(2));
        }
    }
}

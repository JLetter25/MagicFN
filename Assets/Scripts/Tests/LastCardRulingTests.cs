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
    /// <summary>What the official rulings say about cards that were finished last among the 3,500 most played ones.</summary>
    public sealed class LastCardRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static CardDefinition Named(string name, int power, int toughness, string subtype = "Beast") => MockDecks.Creature(name, "{G}", subtype, power, toughness);
        private static CardDefinition Artifact(string name, int cost = 1) => MockDecks.Card(name, "{" + cost + "}", "Artifact", "");

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static void EmptyHand(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Library);

        // ---------------------------------------------------------------- What changes the whole table

        [Test]
        public void MycosynthLatticeTakesColorsEverywhereAndLetsYouSpendAnyMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mycosynth Lattice"));
            var (bear, land) = (game.Put(1, Bear), game.Put(1, Forest));
            var hand = game.Put(0, Bear, ZoneType.Hand);
            Assert.That((bear.Effective.HasType("Artifact"), land.Effective.HasType("Artifact"), hand.Effective.HasType("Artifact")), Is.EqualTo((true, true, false)));
            Assert.That((bear.Effective.Colors.Count, hand.Effective.Colors.Count), Is.EqualTo((0, 0)));
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, hand.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void GristIsACreatureOutsideTheBattlefield()
        {
            var game = new TestGame().Main();
            var grist = game.Put(0, Real("Grist, the Hunger Tide"), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(grist));
            Assert.That((grist.Zone, grist.IsCreature, grist.Loyalty), Is.EqualTo((ZoneType.Battlefield, false, 3)));
            game.PutOnTop(0, Bear);
            game.PutOnTop(0, Creature(1, 1, subtype: "Insect"));
            game.Use(0, grist, "Insect");
            Effects(game).Destroy(new[] { grist.InstanceId });
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(2), "It goes on although Grist is gone.");
            Assert.That(grist.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void OneWithTheMultiverseIsFreeOnceOnEachOfYourTurns()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("One with the Multiverse"));
            var (first, second) = (game.Put(0, Named("Boar", 2, 2), ZoneType.Hand), game.PutOnTop(0, Named("Elk", 2, 2)));
            game.Submit(new CastSpell(0, second.InstanceId));
            game.ResolveStack();
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AssertRejected(new CastSpell(0, first.InstanceId), "");
        }

        [Test]
        public void VolatileStormdrakeIsPaidForWithItsEnergy()
        {
            foreach (var cost in new[] { 4, 5 })
            {
                var game = new TestGame().Main();
                var giant = game.Put(1, MockDecks.Creature("Giant", "{" + cost + "}", "Giant", 5, 5));
                var drake = game.Cast(0, Real("Volatile Stormdrake"), "UC");
                AnswerAll(game);
                Assert.That((drake.ControllerId, giant.Zone), Is.EqualTo((1, cost == 4 ? ZoneType.Battlefield : ZoneType.Graveyard)));
                Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(cost == 4 ? 0 : 4));
            }
        }



        [Test]
        public void MycosynthLatticeKeepsTheLimitsOfMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mycosynth Lattice"));
            var land = game.Put(0, MockDecks.Card("Village", "", "Land", "{T}: Add {W}. Spend this mana only to cast a creature spell."));
            game.Submit(new TapForMana(0, land.InstanceId));
            var (gift, elf) = (game.Put(0, Sorcery("You gain 1 life."), ZoneType.Hand), game.Put(0, Named("Elf", 1, 1), ZoneType.Hand));
            game.AssertRejected(new CastSpell(0, gift.InstanceId), "");
            game.Submit(new CastSpell(0, elf.InstanceId));
        }

        [Test]
        public void GoblinWelderDoesAllOrNothing()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var welder = game.Put(0, Real("Goblin Welder"));
                var (old, better) = (game.Put(1, Artifact("Old")), game.Put(1, Artifact("Engine", 7), ZoneType.Graveyard));
                game.Use(0, welder, "Choose target artifact", On(old), On(better));
                if (isGone) game.Resolve(0, Instant("Exile target card from a graveyard."), "G", On(better));
                game.ResolveStack();
                Assert.That((old.Zone, better.Zone), Is.EqualTo(isGone ? (ZoneType.Battlefield, ZoneType.Exile) : (ZoneType.Graveyard, ZoneType.Battlefield)));
            }
        }

        [Test]
        public void GiftOfImmortalityIsLostWithAToken()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("Create a 1/1 green Elf creature token."), "G");
            var elf = game.Named(0, "Elf").Single();
            var gift = game.Cast(0, Real("Gift of Immortality"), "WCC", On(elf));
            game.ResolveStack();
            game.Cast(0, Instant("Destroy target creature."), "G", On(elf));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            Assert.That((game.Named(0, "Elf").Count, gift.Zone), Is.EqualTo((0, ZoneType.Graveyard)));
        }

        [Test]
        public void WitnessProtectionLeavesCountersAndChanges()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Creature(7, 7, "Flying"));
            Effects(game).AddCounters(giant.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Instant("Target creature gets +3/+3 until end of turn."), "G", On(giant));
            game.Cast(0, Real("Witness Protection"), "U", On(giant));
            game.ResolveStack();
            Assert.That((Stats(giant), giant.HasKeyword(Keyword.Flying), giant.Effective.HasType("Citizen"), giant.Effective.Colors.Count), Is.EqualTo(((5, 5), false, true, 2)));
        }

        [Test]
        public void VolatileStormdrakeMustStillBeThere()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, Creature(5, 5));
            var drake = game.Cast(0, Real("Volatile Stormdrake"), "UC");
            while (game.State.PendingChoice == null && game.State.Stack.All(i => i.Kind == StackItemKind.Spell)) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(0);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(drake));
            AnswerAll(game);
            Assert.That((giant.ControllerId, giant.Zone, game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo((1, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void NotOfThisWorldLooksAtThePowerOfNow()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature(6, 6));
            var murder = game.Cast(0, Instant("Destroy target creature."), "G", On(ox));
            var free = game.Put(0, Real("Not of This World"), ZoneType.Hand);
            game.AssertRejected(new CastSpell(0, free.InstanceId, targets: new[] { On(murder) }), "");
            game.Resolve(0, Instant("Target creature gets +1/+1 until end of turn."), "G", On(ox));
            game.Submit(new CastSpell(0, free.InstanceId, targets: new[] { On(murder) }));
            game.ResolveStack();
            Assert.That((ox.Zone, murder.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void NotOfThisWorldNeedsAPermanentOfYours()
        {
            var game = new TestGame().Main();
            game.Put(0, Creature(8, 8));
            var spell = game.Cast(0, Instant("~ deals 1 damage to target player."), "G", At(0));
            var free = game.Put(0, Real("Not of This World"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCC");
            game.AssertRejected(new CastSpell(0, free.InstanceId, targets: new[] { On(spell) }), "");
        }

        [Test]
        public void EmrakulTakesCreaturesEvenWhenItIsCountered()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var emrakul = game.Cast(0, Real("Emrakul, the World Anew"), "CCCCCCCCCCCC");
            while (game.State.PendingChoice != null) game.Say("P1");
            game.Resolve(0, Instant("Counter target spell."), "G", On(emrakul));
            game.ResolveStack();
            Assert.That((emrakul.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Graveyard, 0)));
            game.Main(1);
            Assert.That(bear.ControllerId, Is.Zero, "It does not wear off.");
        }

        [Test]
        public void EmrakulIsCastForSixColorlessWhenItIsDiscarded()
        {
            var game = new TestGame().Main();
            var emrakul = game.Put(0, Real("Emrakul, the World Anew"), ZoneType.Hand);
            foreach (var card in game.Player(0).Hand.Where(c => c != emrakul).ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            game.Cast(0, Sorcery("Discard a card."), "G");
            while (game.State.Stack.Any(i => i.Kind == StackItemKind.Spell)) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(emrakul.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "CCCCCC");
            AnswerAll(game);
            Assert.That((emrakul.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void PerchProtectionStopsLifeFromBeingPaid()
        {
            var game = new TestGame(2).Main();
            var perch = game.Put(0, Real("Perch Protection"), ZoneType.Hand);
            var bear = game.Put(0, Bear);
            game.GiveMana(0, "WWCCCC");
            game.Submit(new CastSpell(0, perch.InstanceId, option: "Gift an extra turn"));
            AnswerAll(game);
            Assert.That((perch.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.PhasedOut)));
            var bat = game.Put(0, Creature(1, 1, "Pay 1 life: You draw a card."));
            game.AssertRejected(new ActivateAbility(0, bat.InstanceId), "");
            Effects(game).ChangeLife(0, 5);
            Effects(game).ChangeLife(0, -9);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
            game.AssertRejected(new CastSpell(1, game.Put(1, Instant("~ deals 1 damage to target player."), ZoneType.Hand).InstanceId, targets: new[] { At(0) }), "");
        }

        [Test]
        public void KozilekManifestsASingleCardToo()
        {
            var game = new TestGame().Main();
            EmptyHand(game, 0);
            var kozilek = game.Put(0, Real("Kozilek, the Broken Reality"), ZoneType.Hand);
            EmptyHand(game, 1);
            game.Put(1, Bear, ZoneType.Hand);
            game.GiveMana(0, "CCCCCCCCC");
            game.Submit(new CastSpell(0, kozilek.InstanceId));
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Value == 1 && o.CardId == null)));
            }
            Assert.That((game.Player(1).Battlefield.Count, game.Player(1).Hand.Count, game.Player(0).Hand.Count), Is.EqualTo((1, 0, 1)));
            Assert.That(Stats(game.Player(1).Battlefield.Single()), Is.EqualTo((2, 2)));
        }

        // ---------------------------------------------------------------- What a card does with others

        [Test]
        public void ThievingSkydiverCanTakeYourOwnEquipment()
        {
            var game = new TestGame().Main();
            var (sword, bear) = (game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {0}")), game.Put(0, Bear));
            game.Use(0, sword, "Equip {0}", On(bear));
            game.ResolveStack();
            var diver = game.Put(0, Real("Thieving Skydiver"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            game.Submit(new CastSpell(0, diver.InstanceId, option: "Kicker", x: 1));
            AnswerAll(game);
            Assert.That((sword.AttachedToId == diver.InstanceId, Stats(diver), Stats(bear)), Is.EqualTo((true, (4, 3), (2, 2))));
        }

        [Test]
        public void TheChainVeilRemembersAPlaneswalkerThatIsGone()
        {
            foreach (var uses in new[] { false, true })
            {
                var game = new TestGame().Main();
                game.Put(0, Real("The Chain Veil"));
                var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Planeswalker — Test", "-3: You draw a card.", 0, 0, 3));
                if (uses) game.Use(0, walker, "draw");
                game.ResolveStack();
                Assert.That(walker.Zone, Is.EqualTo(uses ? ZoneType.Graveyard : ZoneType.Battlefield));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(uses ? 40 : 38));
            }
        }

        [Test]
        public void InscriptionOfAbundanceGivesNoLifeForNegativePower()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 5));
            game.Resolve(0, Instant("Target creature gets -5/-0 until end of turn."), "G", On(bear));
            var spell = game.Put(0, Real("Inscription of Abundance"), ZoneType.Hand);
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { At(0) }));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void MimicVatAlsoWorksEmptyAndInTheEndStep()
        {
            var game = new TestGame().Main();
            var vat = game.Put(0, Real("Mimic Vat"));
            game.GiveMana(0, "CCC");
            game.Use(0, vat, "Create a token");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(1));
            var golem = game.Put(1, MockDecks.Card("Golem", "{X}{G}", "Artifact Creature — Golem", "When Golem enters, you gain 1 life.", 1, 1));
            game.Cast(0, Instant("Destroy target creature."), "G", On(golem));
            AnswerAll(game);
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Exile));
            vat.IsTapped = false;
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "CCC");
            game.Use(0, vat, "Create a token");
            AnswerAll(game);
            Assert.That((game.Named(0, "Golem").Count, game.Player(0).Life), Is.EqualTo((1, 41)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Named(0, "Golem").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep, 1);
            AnswerAll(game);
            Assert.That(game.Named(0, "Golem").Count, Is.Zero);
        }

        [Test]
        public void ZackFairPutsCountersAndMovesNone()
        {
            var game = new TestGame().Main();
            var zack = game.Put(0, Real("Zack Fair"));
            Effects(game).AddCounters(zack.InstanceId, CounterType.PlusOnePlusOne, 2 - Counters(zack));
            Effects(game).AddCounters(zack.InstanceId, "charge", 1);
            var bear = game.Put(0, Bear);
            game.Put(0, Enchantment("If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it instead."));
            game.GiveMana(0, "C");
            game.Use(0, zack, "Sacrifice", On(bear));
            AnswerAll(game);
            Assert.That((Counters(bear), bear.GetCounters("charge"), bear.HasKeyword(Keyword.Indestructible)), Is.EqualTo((3, 1, true)));
        }

        [Test]
        public void TwoUnboundFlourishingsMakeFourTimesX()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 2; i++) game.Put(0, Real("Unbound Flourishing"));
            var hydra = game.Put(0, MockDecks.Card("Hydra", "{X}{G}", "Creature — Hydra", "Hydra enters with X +1/+1 counters on it.", 0, 1), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            AnswerAll(game);
            Assert.That(Counters(hydra), Is.EqualTo(8));
            var lamp = game.Put(0, MockDecks.Card("Lamp", "{1}", "Artifact", "{X}, {T}: You gain X life."));
            game.GiveMana(0, "CCC");
            game.Submit(new ActivateAbility(0, lamp.InstanceId, 0, x: 3));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(49));
        }

        [Test]
        public void LifestreamsBlessingCountsAsItIsCast()
        {
            var game = new TestGame().Main();
            var ox = game.Put(0, Creature(4, 4));
            game.Cast(0, Real("Lifestream's Blessing"), "GGCCCC");
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Instant("Destroy target creature."), "G", On(ox));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count - hand, game.Player(0).Life), Is.EqualTo((4, 40)));
        }

        [Test]
        public void UltimaLeavesTheOtherTypesOfALand()
        {
            var game = new TestGame().Main();
            var ultima = game.Put(0, Real("Ultima, Origin of Oblivion"));
            var land = game.Put(0, MockDecks.Card("Foundry", "", "Basic Artifact Land — Forest", ""));
            game.Attack((ultima, At(1)));
            AnswerAll(game);
            Assert.That((land.Effective.HasType("Forest"), land.Effective.HasType("Artifact"), land.Effective.HasType("Basic"), land.Effective.HasType("Land")), Is.EqualTo((false, true, true, true)));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Single(a => a.CardId == land.InstanceId));
            Assert.That((game.Player(0).ManaPool[ManaType.C], game.Player(0).ManaPool.Total), Is.EqualTo((2, 2)));
        }

        [Test]
        public void TidebinderThatLeavesFirstOnlyCounters()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(1, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            HandOver(game, 1);
            game.Use(1, pinger, "damage", At(0));
            HandOver(game, 0);
            var tide = game.Cast(0, Real("Tishana's Tidebinder"), "UCC");
            while (tide.Zone == ZoneType.Stack) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(0);
            HandOver(game, 0);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(tide));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, pinger.Effective.Activated.Count()), Is.EqualTo((40, 1)));
        }

        [Test]
        public void TidebinderDoesNotTakeWhatIsGainedLater()
        {
            var game = new TestGame().Main();
            var pinger = game.Put(1, Creature(1, 1, "{T}: This creature deals 1 damage to any target."));
            HandOver(game, 1);
            game.Use(1, pinger, "damage", At(0));
            HandOver(game, 0);
            game.Cast(0, Real("Tishana's Tidebinder"), "UCC");
            AnswerAll(game);
            Assert.That((game.Player(0).Life, pinger.Effective.Activated.Count()), Is.EqualTo((40, 0)));
            game.Resolve(0, Instant("Target creature gains flying until end of turn."), "G", On(pinger));
            Assert.That(pinger.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void DuplicantTakesAPowerThatChanges()
        {
            var game = new TestGame().Main();
            var goyf = game.Put(1, MockDecks.Card("Goyf", "{G}", "Creature — Lhurgoyf", "Goyf's power and toughness are each equal to the number of creature cards in all graveyards.", 0, 0));
            for (var i = 0; i < 3; i++) game.Put(1, Bear, ZoneType.Graveyard);
            var duplicant = game.Cast(0, Real("Duplicant"), "CCCCCC");
            for (var i = 0; i < 6 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == goyf.InstanceId)));
            }
            Effects(game).AddCounters(duplicant.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That((goyf.Zone, Stats(duplicant), duplicant.Effective.HasType("Lhurgoyf"), duplicant.Effective.HasType("Shapeshifter")), Is.EqualTo((ZoneType.Exile, (4, 4), true, true)));
            game.Put(1, Bear, ZoneType.Graveyard);
            game.State.Touch();
            Assert.That(Stats(duplicant), Is.EqualTo((5, 5)));
        }

        [Test]
        public void LibraryOfLengDoesNotHelpWithCosts()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Library of Leng"));
            EmptyHand(game, 0);
            var (first, second, third) = (game.Put(0, Named("One", 1, 1), ZoneType.Hand), game.Put(0, Named("Two", 1, 1), ZoneType.Hand), game.Put(0, Named("Three", 1, 1), ZoneType.Hand));
            var altar = game.Put(0, MockDecks.Card("Altar", "{1}", "Artifact", "Discard a card: You gain 1 life."));
            game.Use(0, altar, "gain");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            var paid = new[] { first, second, third }.Single(c => c.Zone != ZoneType.Hand);
            Assert.That((paid.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 41)));
            game.Cast(0, Sorcery("Discard your hand."), "G");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "Each card may go to the library.");
        }

        [Test]
        public void BiomancersFamiliarLeavesOneMana()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Biomancer's Familiar"));
            var (cheap, lamp) = (game.Put(0, Creature(1, 1, "{1}{G}: You gain 1 life.")), game.Put(0, MockDecks.Card("Lamp", "{1}", "Artifact", "{2}: You gain 1 life.")));
            game.GiveMana(0, "G");
            game.Use(0, cheap, "gain");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            game.GiveMana(0, "C");
            game.AssertRejected(new ActivateAbility(0, lamp.InstanceId), "");
        }

        [Test]
        public void ASignpostDoesNotMakeItAttackAgain()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "Whenever this creature attacks, you gain 1 life."));
            game.Put(2, Enchantment("Creatures can't attack you."));
            game.Attack((bear, At(1)));
            game.ResolveStack();
            HandOver(game, 1);
            game.Cast(1, Real("Misleading Signpost"), "UCC");
            for (var i = 0; i < 10 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.Value == 2 && o.CardId == null)));
            }
            Assert.That((bear.AttackTarget.PlayerId, game.Player(0).Life), Is.EqualTo(((int?)2, 41)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
        }

        [Test]
        public void TheMasamuneTriggersTwiceForItsOwnCreature()
        {
            var game = new TestGame().Main();
            var (sword, bear) = (game.Put(0, Real("The Masamune")), game.Put(0, Creature(2, 2, "When this creature dies, you gain 1 life.\nWhen this creature leaves the battlefield, you gain 10 life.")));
            game.GiveMana(0, "CC");
            game.Use(0, sword, "Equip {2}", On(bear));
            game.ResolveStack();
            game.Cast(0, Instant("Destroy target creature."), "G", On(bear));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(62));
        }

        [Test]
        public void KozilekTheDistortionNeedsRoomInTheHand()
        {
            foreach (var cards in new[] { 4, 7 })
            {
                var game = new TestGame().Main();
                var kozilek = game.Put(0, Real("Kozilek, the Great Distortion"), ZoneType.Hand);
                foreach (var card in game.Player(0).Hand.Where(c => c != kozilek).ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
                for (var i = 0; i < cards; i++) game.Put(0, Forest, ZoneType.Hand);
                game.GiveMana(0, "CCCCCCCCCC");
                game.Submit(new CastSpell(0, kozilek.InstanceId));
                Assert.That(game.State.Stack.Count, Is.EqualTo(cards == 7 ? 1 : 2));
                game.ResolveStack();
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(7));
            }
        }

        [Test]
        public void JaradUsesThePowerItHadLast()
        {
            var game = new TestGame(3).Main();
            var jarad = game.Put(0, Real("Jarad, Golgari Lich Lord"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.GiveMana(0, "CBG");
            game.Use(0, jarad, "Each opponent loses");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life, Stats(jarad)), Is.EqualTo((35, 35, (3, 3))));
        }

        [Test]
        public void OjerAxonilWorksOnDividedDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, RealTwoFacedCards.Real("Ojer Axonil, Deepest Might"));
            var ox = game.Put(1, Creature(1, 5));
            game.Resolve(0, MockDecks.Card("Forks", "{R}", "Sorcery", "Forks deals 1 damage to each of up to two targets."), "R", At(1), On(ox));
            Assert.That((game.Player(1).Life, ox.DamageMarked), Is.EqualTo((36, 1)));
        }

        [Test]
        public void CometStormStillHitsTheOthers()
        {
            var game = new TestGame().Main();
            var (bear, elf) = (game.Put(1, Creature(3, 3)), game.Put(1, Creature(3, 3)));
            var storm = game.Put(0, Real("Comet Storm"), ZoneType.Hand);
            game.GiveMana(0, "RRCCC");
            game.Submit(new CastSpell(0, storm.InstanceId, option: "Kicker", x: 2));
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++)
            {
                var options = game.State.PendingChoice.Options.ToList();
                var at = options.FindIndex(o => o.CardId == bear.InstanceId);
                game.Choose(at >= 0 && i < 2 ? at : System.Math.Max(0, options.FindIndex(o => o.CardId == elf.InstanceId)));
            }
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            game.ResolveStack();
            Assert.That(elf.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void MasterBiomancerUsesThePowerOfThatMoment()
        {
            var game = new TestGame().Main();
            var biomancer = game.Put(0, Real("Master Biomancer"));
            game.Resolve(0, Instant("Target creature gets +2/+0 until end of turn."), "G", On(biomancer));
            var elf = game.Cast(0, Named("Elf", 1, 1), "G");
            game.ResolveStack();
            Assert.That((Counters(elf), elf.Effective.HasType("Mutant")), Is.EqualTo((4, true)));
        }

        [Test]
        public void StruggleCountsTheAttackersThatWereDeclared()
        {
            var game = new TestGame().Main(1);
            var struggle = game.Cast(1, Artifact("Filler"), "C");
            game.ResolveStack();
            Assert.That(struggle.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Main(0);
            var purity = game.Cast(0, Real("Struggle for Project Purity"), "UCCC");
            game.ResolveStack();
            game.Choose(game.Options.FindIndex(o => o.Contains("Enclave")));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, Bear)).ToList();
            game.Attack((bears[0], At(0)), (bears[1], At(0)), (bears[2], At(2)));
            game.Resolve(1, Instant("Destroy target creature."), "G", On(bears[0]));
            AnswerAll(game);
            Assert.That((purity.Zone, game.Player(1).GetCounters("rad")), Is.EqualTo((ZoneType.Battlefield, 4)));
        }

        [Test]
        public void AminatousAuguryTakesALandAndOneSpellOfEachType()
        {
            var game = new TestGame().Main();
            foreach (var card in new[] { Named("A", 1, 1), Named("B", 1, 1), Artifact("C"), MockDecks.Card("D", "{1}", "Artifact Creature — Golem", "", 1, 1), Sorcery("You gain 1 life."), Forest, Forest, Artifact("E") }) game.PutOnTop(0, card);
            game.Cast(0, Real("Aminatou's Augury"), "UUCCCCCC");
            AnswerAll(game);
            foreach (var card in game.Player(0).Exile.ToList())
            {
                if (LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId) is CastSpell cast)
                {
                    game.Submit(cast);
                    AnswerAll(game);
                }
            }
            var field = game.Player(0).Battlefield;
            Assert.That((field.Count(c => c.Effective.HasType("Land")), game.Player(0).Life, field.Count(c => !c.Effective.HasType("Land"))), Is.EqualTo((1, 41, 2)).Or.EqualTo((1, 41, 3)));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // More cards that say something no other card says in the same way, continued from SeldomSentencesTests.Own.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Angel => MockDecks.Card("Angel", "{3}{W}", "Creature — Angel", "Flying", 5, 5);
        private static CardDefinition SnowForest => MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", "");
        private static void ChangeLife(TestGame game, int player, int amount) => ((IGameEffects)game.Engine).ChangeLife(player, amount);

        private static void AttackAlone(TestGame game, CardInstance attacker, int player)
        {
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((attacker, At(player)));
        }

        [Test]
        public void GalactusAttacksWhoeverHasTheMostLife()
        {
            var game = Start(4);
            var bear = game.Put(1, TestGame.Bear);
            var galactus = game.Cast(0, Real("Galactus, Devourer of Worlds"), "CCCCCCCCCC", null);
            Finish(game, "Bear");
            Assert.That((galactus.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
            ChangeLife(game, 0, 20);
            ChangeLife(game, 2, 5);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((CanAttack(game, galactus, 1), CanAttack(game, galactus, 2), CanAttack(game, galactus, 3)), Is.EqualTo((false, true, false)));
            game.AssertRejected(new DeclareAttackers(0), "has to attack");
            // Two of them have the most life, so either of them can be attacked.
            ChangeLife(game, 3, 5);
            Assert.That((CanAttack(game, galactus, 1), CanAttack(game, galactus, 2), CanAttack(game, galactus, 3)), Is.EqualTo((false, true, true)));

            var herald = game.Put(0, Creature("Silver Surfer, Galactus's Herald", "{3}", 4, 4));
            Assert.That((CanAttack(game, galactus, 1), CanAttack(game, galactus, 2)), Is.EqualTo((true, true)));
            game.Submit(new DeclareAttackers(0));
            Assert.That(herald.IsTapped, Is.False);
        }

        [Test]
        public void RoshanMakesCreaturesAssassinsEverywhere()
        {
            var game = Start();
            var roshan = game.Put(0, Real("Roshan, Hidden Magister"));
            var (bear, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            var (inHand, bolt, inGraveyard, inLibrary) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, Bolt, ZoneType.Hand), game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.PutOnTop(0, TestGame.Bear));
            foreach (var card in new[] { bear, inHand, inGraveyard, inLibrary }) Assert.That((card.Effective.HasType("Assassin"), card.Effective.HasType("Bear")), Is.EqualTo((true, true)), card.Zone.ToString());
            foreach (var card in new[] { theirs, bolt }) Assert.That(card.Effective.HasType("Assassin"), Is.False);
            Assert.That(bear.HasKeyword(Keyword.Menace), Is.False);

            var hidden = game.Put(0, MockDecks.Card("Spy", "{4}", "Creature — Human", "Morph {G}", 3, 3), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, hidden.InstanceId, faceIndex: SpecialFace.FaceDown));
            Finish(game);
            Assert.That((hidden.IsFaceDown, hidden.HasKeyword(Keyword.Menace), hidden.Effective.HasType("Assassin")), Is.EqualTo((true, true, true)));
            var (life, cards) = (game.Player(0).Life, game.Player(0).Hand.Count);
            game.GiveMana(0, "G");
            game.Use(0, hidden, "for its morph cost");
            Finish(game);
            Assert.That((hidden.IsFaceDown, hidden.HasKeyword(Keyword.Menace), game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((false, false, life - 1, cards + 1)));

            game.Resolve(0, Murder, "B", At(roshan));
            Assert.That(new[] { bear, inHand, inGraveyard, inLibrary }.Any(c => c.Effective.HasType("Assassin")), Is.False);
        }

        [Test]
        public void NarsetGivesReboundToTheNextSpellFromTheHand()
        {
            var game = Start();
            var narset = game.Put(0, Real("Narset Transcendent"));
            var old = game.Put(0, MockDecks.Card("Echo", "{W}", "Sorcery", "You gain 1 life.\nFlashback {W}"), ZoneType.Graveyard);
            game.Use(0, narset, "gains rebound");
            Finish(game);
            game.GiveMana(0, "W");
            CastIt(game, 0, old);
            Finish(game);
            var hymn = game.Resolve(0, Hymn, "W");
            Finish(game);
            var second = game.Resolve(0, Hymn, "W");
            Finish(game);
            Assert.That((hymn.Zone, second.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 47)), "The one from the graveyard does not count, and only one gets it.");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes", "Cast");
            Assert.That((hymn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 50)));
        }

        [Test]
        public void NarsetDoesNotReboundASpellThatExilesItself()
        {
            var game = Start();
            game.Use(0, game.Put(0, Real("Narset Transcendent")), "gains rebound");
            Finish(game);
            var final = game.Resolve(0, MockDecks.Card("Finale", "{W}", "Sorcery", "You gain 1 life. Exile Finale."), "W");
            Finish(game);
            Assert.That(final.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((final.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 41)));
        }

        [Test]
        public void ArchmageAscensionSearchesInsteadOfEachDraw()
        {
            var game = Start();
            var ascension = game.Put(0, Real("Archmage Ascension"));
            var draw = MockDecks.Card("Study", "{U}", "Instant", "Draw two cards.");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "Only the card of the draw step.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            PassTo(game, 0);
            game.Resolve(0, draw, "U");
            game.AdvanceTo(TurnStep.EndStep, 1);
            Finish(game, "Yes");
            Assert.That(ascension.GetCounters("quest"), Is.EqualTo(1), "At each end step, not only yours.");

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, ascension, "quest", 4);
            var (bear, angel) = (game.Put(0, TestGame.Bear, ZoneType.Library), game.Put(0, Angel, ZoneType.Library));
            game.Resolve(0, draw, "U");
            Assert.That((game.State.PendingChoice, bear.Zone), Is.EqualTo(((PendingChoice)null, ZoneType.Library)), "Five counters are not enough.");
            AddCounters(game, ascension, "quest", 1);
            var top = game.PutOnTop(0, TestGame.Forest);
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, draw, "U");
            Finish(game, "Use", "Angel", "Bear");
            Assert.That((angel.Zone, top.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, ZoneType.Library, hand + 2)));
        }

        [Test]
        public void BloodOnTheSnowCountsSnowMana()
        {
            var game = Start();
            for (var i = 0; i < 6; i++) game.Put(0, MockDecks.Card("Swamp", "", "Basic Land — Swamp", ""));
            for (var i = 0; i < 2; i++) game.Put(0, SnowForest);
            var (bear, giant, theirs) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Giant", "{3}", 3, 3)), game.Put(1, TestGame.Bear));
            var walker = game.Put(1, Walker());
            var snow = game.Put(0, Real("Blood on the Snow"), ZoneType.Hand);
            game.Submit(new CastSpell(0, snow.InstanceId, modes: new[] { 0 }) { TapsForMana = true });
            Assert.That(game.State.Stack.Last().Payment.Count(u => u.IsSnow), Is.EqualTo(2), "The lands that count for it are tapped first.");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice == null || game.Options.All(o => !o.Contains("Giant")), Is.True, "Three is too much.");
            Finish(game);
            Assert.That((bear.Zone, giant.Zone, theirs.Zone, walker.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)), "What was just destroyed can come back.");
        }

        [Test]
        public void BloodOnTheSnowReturnsNothingWithoutSnowOrAsACopy()
        {
            var game = Start();
            var (bear, free) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Creature("Egg", "{0}", 0, 1), ZoneType.Graveyard));
            var walker = game.Put(1, Walker());
            game.Cast(0, Real("Blood on the Snow"), "CCCCBB");
            Finish(game, "Destroy all planeswalkers");
            Assert.That((walker.Zone, bear.Zone, free.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield)));

            for (var i = 0; i < 6; i++) game.Put(0, MockDecks.Card("Snow-Covered Swamp", "", "Basic Snow Land — Swamp", ""));
            var snow = game.Put(0, Real("Blood on the Snow"), ZoneType.Hand);
            game.Submit(new CastSpell(0, snow.InstanceId, modes: new[] { 1 }) { TapsForMana = true });
            game.Cast(0, MockDecks.Card("Fork", "{R}", "Instant", "Copy target instant or sorcery spell you control."), "R", At(snow));
            game.PassAround();
            game.PassAround();
            Finish(game, "None");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield), "Only the copy counts as paid without snow.");
        }

        [Test]
        public void BlasterHulkCostsLessForLostEnergy()
        {
            var game = Start();
            game.Resolve(0, MockDecks.Card("Battery", "{0}", "Sorcery", "You get {E}{E}{E}{E}{E}{E}{E}{E}{E}."), "");
            game.Use(0, game.Put(0, MockDecks.Card("Lamp", "{1}", "Artifact", "Pay {E}{E}{E}: You gain 1 life.")), "gain 1 life");
            Finish(game);
            var hulk = game.Put(0, Real("Blaster Hulk"), ZoneType.Hand);
            game.GiveMana(0, "CCRR");
            Assert.That(CanCast(game, 0, hulk), Is.False);
            game.GiveMana(0, "C");
            CastIt(game, 0, hulk);
            Finish(game);
            Assert.That((hulk.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));

            var (bear, angel) = (game.Put(1, TestGame.Bear), game.Put(2, Angel));
            AttackAlone(game, hulk, 1);
            game.ResolveStack();
            game.Say("Pay 8 energy");
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(0), "Six are left, two more come, and eight are paid.");
            game.Say("Bear", "Angel", "P1", "No target");
            game.Say("2 for Bear", "4 for Angel");
            game.ResolveStack();
            Assert.That((bear.Zone, angel.DamageMarked, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 4, 40 - 2)));

            var other = game.Put(0, Real("Blaster Hulk"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCRR");
            Assert.That(CanCast(game, 0, other), Is.False, "Only what was lost this turn counts.");
        }

        [Test]
        public void RatchetConvertsOnceWhenArtifactsAreDestroyed()
        {
            var game = Start();
            var ratchet = game.Put(0, TwoFaced("Ratchet, Field Medic"));
            game.Resolve(0, MockDecks.Card("Turn", "{0}", "Sorcery", "Transform target creature you control."), "", At(ratchet));
            Assert.That((ratchet.Name, ratchet.IsCreature), Is.EqualTo(("Ratchet, Rescue Racer", true)));
            var shatter = MockDecks.Card("Shatter", "{R}", "Instant", "Destroy target artifact.");
            game.Resolve(0, MockDecks.Card("Cache", "{0}", "Sorcery", "Create a Treasure token."), "");
            game.Resolve(0, shatter, "R", At(game.Named(0, "Treasure")[0]));
            Assert.That(ratchet.Name, Is.EqualTo("Ratchet, Rescue Racer"), "Tokens do not count.");
            var (one, two, three) = (game.Put(0, Rock), game.Put(0, Rock), game.Put(0, Rock));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy two target artifacts."), "R", At(one), At(two));
            game.ResolveStack();
            Assert.That(ratchet.Name, Is.EqualTo("Ratchet, Field Medic"));
            game.Resolve(0, MockDecks.Card("Turn", "{0}", "Sorcery", "Transform target creature you control."), "", At(ratchet));
            game.Resolve(0, shatter, "R", At(three));
            Assert.That(ratchet.Name, Is.EqualTo("Ratchet, Rescue Racer"), "Only once each turn.");
        }

        [Test]
        public void TeferisTalentLetsPlaneswalkersActInEveryTurn()
        {
            var game = Start();
            var walker = game.Put(0, Walker());
            game.Resolve(0, Real("Teferi's Talent"), "CCCUU", At(walker));
            game.Resolve(0, MockDecks.Card("Study", "{U}", "Instant", "Draw two cards."), "U");
            Finish(game);
            Assert.That(walker.Loyalty, Is.EqualTo(6));
            AddCounters(game, walker, CounterType.Loyalty, 7);
            game.Use(0, walker, "You get an emblem");
            Finish(game);
            Assert.That((walker.Loyalty, CanUse(game, 0, walker, "gain 1 life")), Is.EqualTo((1, false)), "One loyalty ability each turn.");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.Use(0, walker, "gain 1 life");
            Finish(game);
            Assert.That((walker.Loyalty, game.Player(0).Life, CanUse(game, 0, walker, "gain 1 life")), Is.EqualTo((2, 41, false)));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            PassTo(game, 0);
            Assert.That(CanUse(game, 0, walker, "gain 1 life"), Is.True);
        }

        [Test]
        public void OutlawsMerrimentChoosesByChanceBeforeAnybodyResponds()
        {
            var game = Start(2);
            game.Put(0, Real("Outlaws' Merriment"));
            var seen = new HashSet<string>();
            for (var turn = 0; turn < 12; turn++)
            {
                game.AdvanceTo(TurnStep.Upkeep, 0);
                Assert.That((game.State.PendingChoice, game.State.Stack.Last().Modes.Count), Is.EqualTo(((PendingChoice)null, 1)));
                var (mode, before) = (game.State.Stack.Last().Modes[0], game.Player(0).Battlefield.ToList());
                Finish(game, "P1");
                var token = game.Player(0).Battlefield.Except(before).Single();
                Assert.That(token.Effective.Colors, Is.EquivalentTo(new[] { ManaType.R, ManaType.W }));
                Assert.That((token.Power, token.Toughness, token.HasKeyword(Keyword.Haste), token.Effective.HasType("Human")), Is.EqualTo((new[] { 3, 2, 1 }[mode], new[] { 1, 1, 2 }[mode], true, true)));
                Assert.That((token.Effective.HasType("Warrior"), token.HasKeyword(Keyword.Trample)), Is.EqualTo((mode == 0, mode == 0)));
                Assert.That((token.Effective.HasType("Cleric"), token.HasKeyword(Keyword.Lifelink)), Is.EqualTo((mode == 1, mode == 1)));
                Assert.That(token.Effective.HasType("Rogue"), Is.EqualTo(mode == 2));
                seen.Add(token.Name);
                Assert.That(game.Player(1).Life, Is.EqualTo(40 - game.Named(0, "Human Rogue").Count));
            }
            Assert.That(seen.Count, Is.EqualTo(3));
        }

        [Test]
        public void YidaroComesOutTheFourthTime()
        {
            var game = Start();
            CardInstance Cycle(bool isTakenAway = false)
            {
                var yidaro = game.Put(0, Real("Yidaro, Wandering Monster"), ZoneType.Hand);
                game.GiveMana(0, "CR");
                game.Use(0, yidaro, "Cycling");
                if (isTakenAway) game.Engine.MoveCard(yidaro, ZoneType.Exile);
                game.PassAround();
                Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The card is drawn afterwards.");
                return yidaro;
            }

            var first = Cycle();
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Library));
            Finish(game);
            Assert.That(Cycle(isTakenAway: true).Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game);
            Cycle();
            Finish(game);
            var fourth = Cycle();
            Assert.That(fourth.Zone, Is.EqualTo(ZoneType.Battlefield), "Any cards with that name count.");
            Finish(game);
            var fifth = Cycle();
            // It is legendary, and one of them has to go.
            Finish(game);
            Assert.That(fifth.Zone == ZoneType.Battlefield != (fourth.Zone == ZoneType.Battlefield), Is.True);
        }

        [Test]
        public void AuroraShifterKeepsBothAbilities()
        {
            var game = Start();
            var shifter = game.Put(0, Real("Aurora Shifter"));
            var (angel, giant) = (game.Put(0, Angel), game.Put(0, Creature("Giant", "{3}", 6, 6)));
            AttackAlone(game, shifter, 1);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(1));
            game.Resolve(0, MockDecks.Card("Battery", "{0}", "Sorcery", "You get {E}{E}{E}."), "");
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Yes", "Angel");
            Assert.That((shifter.Name, shifter.Power, shifter.HasKeyword(Keyword.Flying), game.Player(0).GetCounters(CounterType.Energy)), Is.EqualTo(("Angel", 5, true, 2)));
            AttackAlone(game, shifter, 1);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(7));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Finish(game, "Yes", "Giant");
            Assert.That((shifter.Name, shifter.Power, shifter.HasKeyword(Keyword.Flying), shifter.Effective.Triggers.Count), Is.EqualTo(("Giant", 6, false, 2)));
            Assert.That((angel.Name, giant.Effective.Triggers.Count), Is.EqualTo(("Angel", 0)));
        }

        [Test]
        public void JayasPhoenixCopiesTheNextLoyaltyAbility()
        {
            var game = Start();
            var phoenix = game.Put(0, Real("Jaya's Phoenix"));
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Planeswalker — Jaya", "+1: You gain 1 life.\n−X: Walker deals X damage to any target.", loyalty: 6));
            var other = game.Put(0, Walker());
            AttackAlone(game, phoenix, 1);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Submit(new ActivateAbility(0, walker.InstanceId, 1, targets: new[] { At(1) }, x: 2));
            Finish(game, "P2");
            Assert.That((game.Player(1).Life, game.Player(2).Life, walker.Loyalty), Is.EqualTo((40 - 3 - 2, 38, 4)));
            game.Use(0, other, "gain 1 life");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "Only the next one is copied.");

            game.Resolve(0, Murder, "B", At(phoenix));
            game.Cast(0, Walker("Teferi"), "CCC");
            Finish(game, "Yes");
            Assert.That(phoenix.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheWarDoctorCountsWhatPhasesOutOrIsExiled()
        {
            var game = Start();
            var doctor = game.Put(0, Real("The War Doctor"));
            var (one, two, three) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            void PhaseOut(params CardInstance[] cards) => game.Resolve(0, MockDecks.Card("Blink", "{U}", "Instant", "Two target creatures phase out."), "U", cards.Select(At).ToArray());
            PhaseOut(one, two);
            game.ResolveStack();
            Assert.That(doctor.GetCounters("time"), Is.EqualTo(1), "Once for all that phase out together.");
            game.Resolve(0, MockDecks.Card("Oust", "{W}", "Sorcery", "Exile two target creatures."), "W", At(three), At(game.Put(2, TestGame.Bear)));
            game.ResolveStack();
            Assert.That((three.Zone, doctor.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 2)));
            game.Resolve(0, MockDecks.Card("Cache", "{0}", "Sorcery", "Create a Treasure token."), "");
            ((IGameEffects)game.Engine).MoveCards(new[] { game.Named(0, "Treasure")[0].InstanceId }, ZoneType.Exile);
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "A token is not a card.");

            var (bear, giant) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Giant", "{3}", 6, 6)));
            AttackAlone(game, doctor, 2);
            Finish(game, "Bear");
            Assert.That((bear.Zone, doctor.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 3)), "The creature is exiled instead of dying, and that counts again.");
            PhaseOut(doctor, giant);
            Assert.That(doctor.GetCounters("time"), Is.EqualTo(3), "Not when it phases out together with something else.");
        }

        [Test]
        public void JacobFryeCastsACopyOfAnAssassinCard()
        {
            var game = Start();
            var jacob = game.Put(0, Real("Jacob Frye"));
            var other = game.Put(0, Creature("Killer", "{B}", 1, 1, "Assassin"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var assassin = game.Put(0, Creature("Shade", "{1}{B}", 2, 2, "Assassin"), ZoneType.Graveyard);
            var trick = game.Put(0, MockDecks.Card("Trick", "{4}{B}", "Sorcery", "You gain 7 life.\nFreerunning {B}"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((jacob, At(1)), (other, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
            game.Say("Trick");
            game.GiveMana(0, "B");
            game.ResolveStack();
            Assert.That(trick.Zone, Is.EqualTo(ZoneType.Exile));
            Finish(game, "Cast");
            Assert.That((game.Player(0).Life, trick.Zone, assassin.Zone, bear.Zone), Is.EqualTo((47, ZoneType.Exile, ZoneType.Graveyard, ZoneType.Graveyard)), "The copy costs what the card would, also with freerunning.");

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((jacob, At(1)), (other, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Finish(game, "Shade", "Cast");
            Assert.That((assassin.Zone, game.Named(0, "Shade").Count), Is.EqualTo((ZoneType.Exile, 0)), "Without mana the copy can't be cast.");
        }

        [Test]
        public void FreerunningNeedsDamageByAnAssassinOrACommander()
        {
            foreach (var (type, isCommander) in new[] { ("Assassin", false), ("Bear", true), ("Bear", false) })
            {
                var game = Start();
                var (attacker, bear) = (game.Put(0, Creature("Runner", "{B}", 1, 1, type), isCommander: isCommander), game.Put(0, TestGame.Bear));
                var vision = game.Put(0, Real("Eagle Vision"), ZoneType.Hand);
                game.GiveMana(0, "CU");
                Assert.That(CanCast(game, 0, vision), Is.False);
                game.AdvanceTo(TurnStep.DeclareAttackers, 0);
                game.Attack((attacker, At(1)), (bear, At(2)));
                game.AdvanceTo(TurnStep.PostcombatMain, 0);
                game.GiveMana(0, "CU");
                Assert.That(CanCast(game, 0, vision), Is.EqualTo(type == "Assassin" || isCommander), $"{type}, commander: {isCommander}");
                PassTo(game, 0);
                if (!CanCast(game, 0, vision)) continue;
                var cards = game.Player(0).Hand.Count;
                CastIt(game, 0, vision);
                Finish(game, "Freerunning");
                Assert.That((game.Player(0).Hand.Count, game.Player(0).ManaPool.Total), Is.EqualTo((cards - 1 + 3, 0)));
            }
        }

        [Test]
        public void HulkingMetamorphKeepsItsOwnSize()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            game.Put(1, Angel);
            var whole = game.Cast(0, Real("Hulking Metamorph"), "CCCCCCCCC");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Angel")), Is.False, "Only what you control.");
            Finish(game, "Copy Rock");
            Assert.That((whole.Name, whole.Power, whole.Toughness, whole.IsCreature, whole.Effective.HasType("Artifact"), whole.Effective.ManaOptions.Count), Is.EqualTo(("Rock", 7, 7, true, true, 1)));
            Assert.That((rock.IsCreature, whole.ManaValue), Is.EqualTo((false, 3)));

            var angel = game.Put(0, Angel);
            var small = game.Put(0, Real("Hulking Metamorph"), ZoneType.Hand);
            game.GiveMana(0, "CCUU");
            game.Submit(new CastSpell(0, small.InstanceId, faceIndex: SpecialFace.Alternate));
            Finish(game, "Copy Angel");
            Assert.That((small.Name, small.Power, small.Toughness, small.HasKeyword(Keyword.Flying), small.Effective.HasType("Artifact"), angel.Power), Is.EqualTo(("Angel", 3, 3, true, true, 5)));
            Assert.That(small.Effective.Colors, Is.EquivalentTo(new[] { ManaType.W }));

            var clone = game.Cast(0, MockDecks.Card("Clone", "{3}{U}", "Creature — Shapeshifter", "You may have Clone enter as a copy of any creature on the battlefield.", 0, 0), "CCCU");
            game.ResolveStack();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == small.InstanceId));
            Finish(game);
            Assert.That((clone.Name, clone.Power, clone.Effective.HasType("Artifact")), Is.EqualTo(("Angel", 3, true)), "The size is part of what is copied.");
        }
    }
}

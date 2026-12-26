using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last cards that say something no other card says in the same way, continued from SeldomSentencesTests.Odd.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition No => MockDecks.Card("No", "{U}", "Instant", "Counter target spell.");

        [Test]
        public void AttackingWhoeverHasSivitriCostsLifeUntilTheNextTurn()
        {
            var game = Start();
            var sivitri = game.Put(0, Real("Sivitri, Dragon Master"));
            game.Use(0, sivitri, "creatures can't attack you");
            game.ResolveStack();
            var (one, two, three) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 1);
            game.Attack((one, At(0)), (two, At(sivitri)), (three, At(2)));
            Assert.That(game.Player(1).Life, Is.EqualTo(36), "2 life for each of the two that attack the player or the planeswalker.");

            // Nobody can pay more life than there is.
            var last = game.Put(2, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            ChangeLife(game, 2, 1 - game.Player(2).Life);
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.AssertRejected(new DeclareAttackers(2, new AttackDeclaration(last.InstanceId, At(0))), "You cannot pay 2 life");
            game.Attack((last, At(1)));
            Assert.That(game.Player(2).Life, Is.EqualTo(1));

            // It is over with the next turn of the planeswalker's controller.
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((one, At(0)));
            Assert.That(game.Player(1).Life, Is.EqualTo(34), "Only the Bear of the other player has hurt them.");
        }

        [Test]
        public void ACreatureThatMustAttackNeedNotPayLifeForSivitri()
        {
            var game = Start(2);
            game.Use(0, game.Put(0, Real("Sivitri, Dragon Master")), "creatures can't attack you");
            game.ResolveStack();
            var wild = game.Put(1, MockDecks.Card("Wild", "{R}", "Creature — Goblin", "This creature attacks each combat if able.", 1, 1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Submit(new DeclareAttackers(1));
            Assert.That((game.Player(1).Life, wild.IsTapped), Is.EqualTo((40, false)));
        }

        [Test]
        public void ArlinnGivesFlashAndCountersUntilTheNextTurn()
        {
            var game = Start();
            var call = MockDecks.Card("Call", "{G}", "Instant", "Create a 2/2 green Wolf creature token.");
            var arlinn = game.Resolve(0, TwoFaced("Arlinn, the Pack's Hope"), "RGCC");
            game.Use(0, arlinn, "as though they had flash");
            Finish(game);
            var first = game.Resolve(0, TestGame.Bear, "GC");
            game.Resolve(0, call, "G");
            Assert.That((Counters(first), Counters(game.Named(0, "Wolf").Single())), Is.EqualTo((1, 1)), "A token enters as well.");

            var (own, sorcery) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(0, Tale, ZoneType.Hand));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "GCB");
            Assert.That((CanCast(game, 0, own), CanCast(game, 0, sorcery)), Is.EqualTo((true, false)));
            CastIt(game, 0, own);
            Finish(game);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var theirs = game.Resolve(1, TestGame.Bear, "GC");
            Assert.That((own.Zone, Counters(own), Counters(theirs)), Is.EqualTo((ZoneType.Battlefield, 1, 0)));

            // Both are over with the next turn.
            var late = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "GC");
            Assert.That(CanCast(game, 0, late), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GC");
            CastIt(game, 0, late);
            Finish(game);
            Assert.That((late.Zone, Counters(late)), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void ArlinnTurnsAroundAtNightAndBecomesAWerewolf()
        {
            var game = Start();
            var arlinn = game.Resolve(0, TwoFaced("Arlinn, the Pack's Hope"), "RGCC");
            // The second player casts nothing in their own turn.
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((game.State.IsNight, arlinn.Name), Is.EqualTo(((bool?)true, "Arlinn, the Moon's Fury")));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, arlinn, "becomes a 5/5 Werewolf");
            game.ResolveStack();
            Assert.That((arlinn.Power, arlinn.Toughness, arlinn.IsCreature, arlinn.HasKeyword(Keyword.Trample), arlinn.HasKeyword(Keyword.Haste)), Is.EqualTo((5, 5, true, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(arlinn.IsCreature, Is.False);
            game.Use(0, arlinn, "Add {R}{G}");
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool.Total, arlinn.GetCounters(CounterType.Loyalty)), Is.EqualTo((2, 6)));
        }

        [Test]
        public void TabletOfTheGuildsCountsTheChosenColorsOfYourSpells()
        {
            var game = Start();
            game.Resolve(0, Real("Tablet of the Guilds"), "CC");
            Assert.That((game.Options.Count, game.Options.Contains("Blue and Blue")), Is.EqualTo((10, false)), "Two different colors.");
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("choose two colors"));
            game.Say("Blue and Red");
            game.ResolveStack();

            game.Resolve(0, MockDecks.Card("Both", "{U}{R}", "Sorcery", "You gain 10 life."), "UR");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(52));
            game.Resolve(0, MockDecks.Card("One", "{R}{G}", "Sorcery", "You gain 10 life."), "RG");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(63));
            game.Cast(0, TestGame.Bear, "GC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "It does not trigger for a green spell.");
            game.ResolveStack();
            PassTo(game, 1);
            game.Resolve(1, Bolt, "R", At(2));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(63), "Only your own spells count.");
        }

        [Test]
        public void MarinaTakesEnchantmentsAndTurnsKeys()
        {
            var game = Start();
            var deep = game.PutOnTop(0, Glow);
            var seven = Enumerable.Range(0, 5).Select(i => game.PutOnTop(0, i == 2 ? Glow : TestGame.Bear)).ToList();
            var room = game.PutOnTop(0, TwoFaced("Bottomless Pool"));
            var forest = game.PutOnTop(0, TestGame.Forest);
            var marina = game.Resolve(0, Real("Marina Vendrell"), "WUBRG");
            Finish(game);
            Assert.That(game.Player(0).Hand, Is.EquivalentTo(new[] { seven[2], room }));
            Assert.That(game.Player(0).Library[0], Is.EqualTo(deep), "The eighth card is not looked at.");
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 5), Is.EquivalentTo(seven.Where(c => c != seven[2]).Append(forest)));

            var bear = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, room.InstanceId));
            game.ResolveStack("No target");
            marina.SummoningSickness = false;
            game.Use(0, marina, "Lock or unlock", At(room));
            game.ResolveStack("Unlock Locker Room");
            Assert.That(room.ManaValue, Is.EqualTo(6), "Both doors are open.");

            ((IGameEffects)game.Engine).SetTapped(marina.InstanceId, false);
            game.Use(0, marina, "Lock or unlock", At(room));
            game.ResolveStack("Lock Bottomless Pool");
            Assert.That((room.Name, room.ManaValue, game.State.Stack.Count), Is.EqualTo(("Locker Room", 5, 0)), "Locking triggers nothing.");
            Assert.That(room.Effective.Activated.Any(a => a.Text.Contains("Unlock Bottomless Pool")), Is.True);

            ((IGameEffects)game.Engine).SetTapped(marina.InstanceId, false);
            game.Use(0, marina, "Lock or unlock", At(room));
            game.ResolveStack("Unlock Bottomless Pool", "Bear");
            Assert.That((bear.Zone, room.ManaValue), Is.EqualTo((ZoneType.Hand, 6)), "Unlocking it again triggers it again.");

            // Both doors can be locked. It is still a Room, and paying opens a door again.
            foreach (var door in new[] { "Lock Bottomless Pool", "Lock Locker Room" })
            {
                ((IGameEffects)game.Engine).SetTapped(marina.InstanceId, false);
                game.Use(0, marina, "Lock or unlock", At(room));
                game.ResolveStack(door);
            }
            Assert.That((room.Zone, room.IsRoom, room.ManaValue, room.Name), Is.EqualTo((ZoneType.Battlefield, true, 0, "Bottomless Pool // Locker Room (locked)")));
            game.GiveMana(0, "U");
            game.Use(0, room, "Unlock Bottomless Pool");
            game.ResolveStack("No target");
            Assert.That(room.Name, Is.EqualTo("Bottomless Pool"));

            ((IGameEffects)game.Engine).SetTapped(marina.InstanceId, false);
            Assert.That(CanUse(game, 0, marina, "Lock or unlock"), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(CanUse(game, 0, marina, "Lock or unlock"), Is.False, "Only as a sorcery.");
        }

        [Test]
        public void ScholarOfTheLostTroveCastsACardFromTheGraveyardAtOnce()
        {
            var game = Start();
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Scholar of the Lost Trove"), "UUCCCCC");
            Finish(game, "Cast Bolt", "P1");
            Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((37, ZoneType.Exile)));

            // An artifact is not exiled.
            var rock = game.Put(0, Rock, ZoneType.Graveyard);
            game.Resolve(0, Real("Scholar of the Lost Trove"), "UUCCCCC");
            Finish(game, "Cast Rock", "Rock");
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(rock));
            Assert.That(rock.Zone, Is.EqualTo(ZoneType.Graveyard));

            // A card that is not cast stays there, and cannot be cast later.
            game.Resolve(0, Real("Scholar of the Lost Trove"), "UUCCCCC");
            Finish(game, "Cast nothing", "Rock");
            game.GiveMana(0, "CCC");
            Assert.That((rock.Zone, CanCast(game, 0, rock)), Is.EqualTo((ZoneType.Graveyard, false)));
        }

        [Test]
        public void WhatScholarCastsIsAlsoExiledWhenItIsCountered()
        {
            var game = Start();
            var (hymn, rock) = (game.Put(0, Hymn, ZoneType.Graveyard), game.Put(0, Rock, ZoneType.Graveyard));
            foreach (var (card, zone) in new[] { (hymn, ZoneType.Exile), (rock, ZoneType.Graveyard) })
            {
                game.Resolve(0, Real("Scholar of the Lost Trove"), "UUCCCCC");
                if (game.State.PendingChoice != null) game.Say(card.Name);
                game.PassAround();
                game.Say("Cast " + card.Name);
                PassTo(game, 1);
                game.Cast(1, No, "U", At(card));
                game.ResolveStack();
                Assert.That((card.Zone, game.Player(0).Life), Is.EqualTo((zone, 40)), card.Name);
            }
        }

        [Test]
        public void GoliathDaydreamerKeepsSpellsFromTheHandAndCastsThemLater()
        {
            var game = Start();
            var goliath = game.Put(0, Real("Goliath Daydreamer"));
            var hymn = game.Resolve(0, Hymn, "W");
            game.ResolveStack();
            hymn = game.State.GetCard(hymn.InstanceId);
            Assert.That((hymn.Zone, hymn.GetCounters("dream"), game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 1, 43)));

            // Not when it is countered, and not a spell from somewhere else.
            var countered = game.Cast(0, Hymn, "W");
            PassTo(game, 1);
            game.Resolve(1, No, "U", At(countered));
            game.ResolveStack();
            Assert.That(countered.Zone, Is.EqualTo(ZoneType.Graveyard));
            var old = game.Put(0, MockDecks.Card("Echo", "{W}", "Sorcery", "You gain 1 life.\nFlashback {W}"), ZoneType.Graveyard);
            game.GiveMana(0, "W");
            CastIt(game, 0, old);
            game.ResolveStack();
            Assert.That((old.Zone, old.GetCounters("dream"), game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 0, 44)));

            // Another player's card with such a counter is not one that you own.
            var theirs = game.Put(1, Bolt, ZoneType.Exile);
            AddCounters(game, theirs, "dream", 1);
            game.Attack((goliath, At(1)));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Bolt")), Is.False, string.Join(" | ", game.Options));
            Finish(game, "Hymn", "Yes");
            Assert.That((hymn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 47)), "It was not cast from the hand this time.");
        }

        [Test]
        public void ForgersFoundryExilesSpellsAsTheyResolveAndCastsThemLater()
        {
            var game = Start();
            var foundry = game.Put(0, Real("Forger's Foundry"));
            void Untap() => ((IGameEffects)game.Engine).SetTapped(foundry.InstanceId, false);
            CardInstance CastWith(CardDefinition card, string mana = "", int? x = null)
            {
                Untap();
                var spell = game.Put(0, card, ZoneType.Hand);
                game.Submit(new TapForMana(0, foundry.InstanceId));
                game.GiveMana(0, mana);
                game.Submit(new CastSpell(0, spell.InstanceId, x: x));
                return spell;
            }

            var gain = MockDecks.Card("Gain", "{U}", "Instant", "You gain 3 life.");
            var first = CastWith(gain);
            game.ResolveStack("Exile");
            var second = CastWith(gain);
            game.ResolveStack("graveyard");
            Assert.That((first.Zone, second.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 46)));

            // X counts, and creatures can be cast with this mana too.
            var flood = MockDecks.Card("Flood", "{X}{U}", "Instant", "You gain X life.");
            var small = CastWith(flood, "CC", 2);
            game.ResolveStack("Exile");
            var large = CastWith(flood, "CCC", 3);
            game.ResolveStack();
            var fish = CastWith(Creature("Fish", "{U}", 1, 1, "Fish"));
            game.ResolveStack();
            Assert.That((small.Zone, large.Zone, fish.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Battlefield, 51)));

            // A spell that is countered goes to the graveyard.
            var countered = CastWith(gain);
            PassTo(game, 1);
            game.Resolve(1, No, "U", At(countered));
            Finish(game, "Exile");
            Assert.That((countered.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 51)));

            // All of them at once, without paying. X is 0 then.
            Untap();
            game.GiveMana(0, "UUCCC");
            game.Use(0, foundry, "any number of spells");
            game.PassAround();
            Assert.That(game.Options.Count(o => o.StartsWith("Cast ") && o != "Cast nothing"), Is.EqualTo(2), string.Join(" | ", game.Options));
            game.Say("Cast Gain", "Cast Flood");
            game.ResolveStack();
            Assert.That((first.Zone, small.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 54)));
        }

        [Test]
        public void ForgersFoundryStillExilesTheSpellAfterItHasLeft()
        {
            var game = Start();
            var foundry = game.Put(0, Real("Forger's Foundry"));
            game.Submit(new TapForMana(0, foundry.InstanceId));
            game.Resolve(0, MockDecks.Card("Smash", "{R}", "Instant", "Destroy target artifact."), "R", At(foundry));
            var hymn = game.Resolve(0, MockDecks.Card("Gain", "{U}", "Instant", "You gain 3 life."), "");
            Finish(game, "Exile");
            Assert.That((foundry.Zone, hymn.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, 43)));
        }

        [Test]
        public void NerivCountsTokenNamesAndWantsACommanderToAttack()
        {
            var game = Start();
            var neriv = game.Put(0, Real("Neriv, Crackling Vanguard"), ZoneType.Hand, isCommander: true);
            game.GiveMana(0, "RWBCC");
            CastIt(game, 0, neriv);
            Finish(game);
            Assert.That(game.Named(0, "Goblin").Count, Is.EqualTo(2));
            game.Resolve(0, MockDecks.Card("Gold", "{R}", "Sorcery", "Create two Treasure tokens."), "R");
            game.Put(0, TestGame.Bear);
            var cards = new[] { TestGame.Forest, Bolt, TestGame.Bear }.Reverse().Select(c => game.PutOnTop(0, c)).Reverse().ToList();
            neriv.SummoningSickness = false;
            game.Attack((neriv, At(1)));
            game.ResolveStack();
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, ZoneType.Library }), "Goblins and Treasures are two names.");
            game.GiveMana(0, "R");
            Assert.That((CanPlay(game, 0, cards[0]), CanPlay(game, 0, cards[1])), Is.EqualTo((false, true)), "No land during combat.");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(CanPlay(game, 0, cards[0]), Is.True);
            game.Submit(new PlayLand(0, cards[0].InstanceId));

            // In a later turn it works only after a commander has attacked again.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, cards[1]), Is.False);
            game.Attack((game.Named(0, "Bear").Single(), At(1)));
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, cards[1]), Is.False, "A Bear is no commander.");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((neriv, At(1)));
            game.ResolveStack();
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, cards[1]), Is.True);
        }

        [Test]
        public void LastNightTogetherAddsACombatForTwoCreatures()
        {
            var game = Start();
            var (one, two, three) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            ((IGameEffects)game.Engine).SetTapped(one.InstanceId, true);
            one.SummoningSickness = true;
            game.Resolve(0, Real("Last Night Together"), "RGCCC", At(one), At(two));
            Assert.That(new[] { one, two, three }.Select(c => (c.IsTapped, c.Power, c.HasKeyword(Keyword.Vigilance), c.HasKeyword(Keyword.Indestructible), c.HasKeyword(Keyword.Haste))),
                Is.EqualTo(new[] { (false, 4, true, true, true), (false, 4, true, true, true), (false, 2, false, false, false) }));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((CanAttack(game, one, 1), CanAttack(game, two, 1), CanAttack(game, three, 1)), Is.EqualTo((true, true, false)));
            game.Attack((one, At(1)), (two, At(1)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((game.Player(1).Life, CanAttack(game, one, 1), CanAttack(game, three, 1)), Is.EqualTo((32, true, true)), "The usual combat comes after it.");
            game.Attack((one, At(1)), (two, At(1)), (three, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(22));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((one.Power, one.HasKeyword(Keyword.Indestructible)), Is.EqualTo((4, false)));
        }

        [Test]
        public void LastNightTogetherAfterCombatGivesOnlyOneMoreCombat()
        {
            var game = Start();
            var (one, two, three) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.Resolve(0, Real("Last Night Together"), "RGCCC", At(one), At(two));
            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            Assert.That((CanAttack(game, one, 1), CanAttack(game, three, 1)), Is.EqualTo((true, false)));
            game.Attack((one, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 36)));
        }

        [Test]
        public void TheTemporalAnchorExilesWhatScryingPutsUnderTheLibrary()
        {
            var game = Start();
            game.Put(0, Real("The Temporal Anchor"));
            var (hymn, bolt, forest) = (game.PutOnTop(0, Hymn), game.PutOnTop(0, Bolt), game.PutOnTop(0, TestGame.Forest));
            game.Resolve(0, Scry(2), "U");
            // The Forest and the Bolt are looked at, and both go to the bottom.
            Finish(game, "bottom");
            Assert.That((bolt.Zone, forest.Zone, hymn.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Library)));
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 0, forest)), Is.EqualTo((false, true)), "Spells still cost mana.");
            game.Submit(new PlayLand(0, forest.InstanceId));

            // Only the one that goes there counts.
            var last = game.Player(0).Library.Last();
            game.Resolve(0, Scry(2), "U");
            Finish(game, "Leave it", "Leave", "Done");
            Assert.That((hymn.Zone, last.Zone), Is.EqualTo((ZoneType.Library, ZoneType.Library)));
            game.Resolve(0, Scry(1), "U");
            Finish(game, "bottom");
            Assert.That((hymn.Zone, last.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Library)));

            // Only in the own turn, although both are instants.
            game.GiveMana(0, "RW");
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 0, hymn)), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "RW");
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 0, hymn)), Is.EqualTo((false, false)));

            game.AdvanceTo(TurnStep.Upkeep, 0);
            var top = game.Player(0).Library[0];
            Finish(game, "bottom");
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile), "The Anchor scries by itself.");
        }

        [Test]
        public void SpinerockTyrantCopiesASpellAndBothWither()
        {
            var game = Start();
            game.Put(0, Real("Spinerock Tyrant"));
            var (ox, elk) = (game.Put(1, Creature("Ox", "{G}", 5, 5)), game.Put(1, Creature("Elk", "{G}", 5, 5)));
            game.Cast(0, Bolt, "R", At(ox));
            Finish(game, "Yes", "Copy", "Elk");
            Assert.That((ox.Power, ox.DamageMarked, elk.Power, elk.DamageMarked), Is.EqualTo((2, 0, 2, 0)), "Both deal it as counters.");

            // Without the copy there is no wither.
            game.Cast(0, Bolt, "R", At(1));
            Finish(game, "Yes", "Copy", "P2");
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((37, 37)));
            var yak = game.Put(1, Creature("Yak", "{G}", 5, 5));
            game.Cast(0, Bolt, "R", At(yak));
            Finish(game, "No", "Don't");
            Assert.That((yak.Power, yak.DamageMarked), Is.EqualTo((5, 3)));

            // Two targets are too many, and so is none.
            game.Cast(0, MockDecks.Card("Fork", "{R}", "Instant", "Fork deals 1 damage to each of two target creatures."), "R", At(yak), At(ox));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Cast(0, Hymn, "W");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void OptimusPrimeBolstersAndComesBackConverted()
        {
            var game = Start();
            var optimus = game.Put(0, TwoFaced("Optimus Prime, Hero"));
            var (small, large) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{G}", 9, 20)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That((Counters(small), Counters(large), Counters(optimus)), Is.EqualTo((2, 0, 0)), "At each end step, on the least toughness.");

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Murder, "B", At(optimus));
            game.ResolveStack();
            optimus = game.Named(0, "Optimus Prime, Autobot Leader").Single();
            Assert.That((optimus.CurrentFaceIndex, optimus.IsCreature, optimus.ManaValue), Is.EqualTo((1, true, 6)), "A creature in the own turn.");

            // Somebody else attacks, and the smallest creature gets the counters.
            game.Attack((large, At(1)));
            Finish(game);
            Assert.That((Counters(small), small.HasKeyword(Keyword.Trample), large.HasKeyword(Keyword.Trample)), Is.EqualTo((5, true, false)), "Three end steps, and 2 more.");
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, optimus.CurrentFaceIndex), Is.EqualTo((31, 1)), "Another creature has dealt the damage.");

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(small.HasKeyword(Keyword.Trample), Is.False);
            game.Attack((small, At(1)), (large, At(2)));
            Finish(game);
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, game.Player(2).Life, Counters(small), optimus.CurrentFaceIndex), Is.EqualTo((22, 31, 7, 0)), "The chosen one has dealt combat damage to a player.");
            Assert.That((optimus.Name, optimus.IsCreature), Is.EqualTo(("Optimus Prime, Hero", true)));
        }

        [Test]
        public void OptimusPrimeCanBeCastConverted()
        {
            var game = Start();
            var optimus = game.Put(0, TwoFaced("Optimus Prime, Hero"), ZoneType.Hand);
            game.GiveMana(0, "URWCC");
            game.Submit(new CastSpell(0, optimus.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Assert.That((optimus.Zone, optimus.Name, optimus.IsCreature), Is.EqualTo((ZoneType.Battlefield, "Optimus Prime, Autobot Leader", true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(optimus.IsCreature, Is.False, "Only in the own turn.");
        }

        [Test]
        public void ModelOfUnityLetsThoseScryWhoVotedAlike()
        {
            var game = Start(4);
            game.Put(0, Real("Model of Unity"));
            game.Cast(0, Real("Plea for Power"), "UCCC");
            game.ResolveStack();
            game.Say("Knowledge", "Time", "Knowledge");
            var tops = game.State.Players.Select(p => p.Library[0]).ToList();
            game.Say("Knowledge");
            // Three cards are drawn first.
            var asked = new System.Collections.Generic.List<int>();
            for (var i = 0; i < 40 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) { game.ResolveStack(); continue; }
                asked.Add(game.State.PendingChoice.PlayerId);
                game.Choose(0);
            }
            Assert.That(asked.Distinct(), Is.EqualTo(new[] { 0, 2, 3 }), "The one who voted for time does not scry, and it goes in turn order.");
        }

        [Test]
        public void ChannelTurnsLifeIntoManaUntilTheEndOfTheTurn()
        {
            var game = Start();
            var bloomsage = game.Put(0, TwoFaced("Yavimaya Bloomsage"));
            var ox = game.Put(0, Creature("Ox", "{G}", 5, 5));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Ox");
            Assert.That((ox.Power, game.Player(0).Exile.Count(c => c.Name == "Channel")), Is.EqualTo((6, 0)), "7 power is needed.");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Ox");
            var channel = game.Player(0).Exile.Single(c => c.Name == "Channel");
            Assert.That(ox.Power, Is.EqualTo(7));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var wurm = game.Put(0, Creature("Wurm", "{8}", 8, 8), ZoneType.Hand);
            Assert.That(CanCast(game, 0, wurm), Is.False);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, channel.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Assert.That((game.Player(0).Exile.Any(c => c.Name == "Channel"), game.Player(0).Graveyard.Count), Is.EqualTo((false, 0)));
            var emblem = game.State.Cards.Single(c => c.Zone == ZoneType.Command && c.Name == "Channel");
            for (var i = 0; i < 8; i++) game.Submit(new TapForMana(0, emblem.InstanceId));
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((32, 8)));
            CastIt(game, 0, wurm);
            game.ResolveStack();
            Assert.That(wurm.Zone, Is.EqualTo(ZoneType.Battlefield));

            // Nobody can pay more life than there is.
            ChangeLife(game, 0, 1 - game.Player(0).Life);
            game.Submit(new TapForMana(0, emblem.InstanceId));
            Assert.That(game.Player(0).HasLost, Is.True, "0 life is paid like any other, and then the game is lost.");
        }

        [Test]
        public void ChannelIsOverWithTheTurn()
        {
            var game = Start();
            game.Put(0, TwoFaced("Yavimaya Bloomsage"));
            game.Put(0, Creature("Ox", "{G}", 7, 7));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Ox");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, game.Player(0).Exile.Single(c => c.Name == "Channel").InstanceId, faceIndex: 1));
            game.ResolveStack();
            bool HasChannel() => game.Player(0).CommandZone.Any(c => c.Name == "Channel");
            Assert.That(HasChannel(), Is.True);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(HasChannel(), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(HasChannel(), Is.False);
        }

        [Test]
        public void TimotharTurnsDeadVampiresIntoBatsThatBringThemBack()
        {
            var game = Start();
            var timothar = game.Put(0, Real("Timothar, Baron of Bats"));
            var vampire = game.Put(0, Creature("Fang", "{B}", 3, 3, "Vampire"));
            game.Resolve(0, Murder, "B", At(vampire));
            game.GiveMana(0, "C");
            Finish(game, "Pay");
            var bat = game.Named(0, "Bat").Single();
            Assert.That((vampire.Zone, bat.Power, bat.HasKeyword(Keyword.Flying), bat.Effective.Triggers.Count()), Is.EqualTo((ZoneType.Exile, 1, true, 1)));

            // A copy of the Bat does not have the ability.
            var clone = game.Put(0, Mirror, ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            CastIt(game, 0, clone);
            Finish(game, "Copy Bat");
            Assert.That((clone.Name, clone.Effective.Triggers.Count()), Is.EqualTo(("Bat", 0)));

            bat.SummoningSickness = false;
            game.Attack((bat, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Named(0, "Bat").Count, vampire.Zone, vampire.IsTapped, vampire.ControllerId), Is.EqualTo((1, ZoneType.Battlefield, true, 0)));

            // Not without paying, and not for a token.
            game.Resolve(0, Murder, "B", At(vampire));
            game.GiveMana(0, "C");
            Finish(game, "Don't");
            Assert.That((vampire.Zone, game.Named(0, "Bat").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.Resolve(0, MockDecks.Card("Brood", "{B}", "Sorcery", "Create a 2/2 black Vampire creature token."), "B");
            game.Resolve(0, Murder, "B", At(game.Named(0, "Vampire").Single()));
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            Assert.That(timothar.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TimotharTakesTheVampiresOfOthersThatYouControl()
        {
            var game = Start();
            game.Put(0, Real("Timothar, Baron of Bats"));
            var vampire = game.Put(1, Creature("Fang", "{B}", 3, 3, "Vampire"));
            game.Resolve(0, MockDecks.Card("Theft", "{R}", "Sorcery", "Gain control of target creature."), "R", At(vampire));
            game.Resolve(0, Murder, "B", At(vampire));
            game.GiveMana(0, "C");
            Finish(game, "Pay");
            Assert.That((vampire.Zone, vampire.OwnerId), Is.EqualTo((ZoneType.Exile, 1)));
            var bat = game.Named(0, "Bat").Single();
            bat.SummoningSickness = false;
            game.Attack((bat, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((vampire.Zone, vampire.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)), "Whoever controls the Bat's ability gets it.");
        }

        [Test]
        public void TheBatIsSacrificedAlsoWhenTheCardIsGone()
        {
            var game = Start();
            game.Put(0, Real("Timothar, Baron of Bats"));
            var vampire = game.Put(0, Creature("Fang", "{B}", 3, 3, "Vampire"));
            game.Resolve(0, Murder, "B", At(vampire));
            // The card has left the graveyard before the ability resolves: nothing is paid, and there is no Bat.
            game.Engine.MoveCard(vampire, ZoneType.Hand);
            game.GiveMana(0, "C");
            Finish(game, "Pay");
            Assert.That((game.Named(0, "Bat").Count, game.Player(0).ManaPool.Total), Is.EqualTo((0, 1)));

            var second = game.Put(0, Creature("Tooth", "{B}", 3, 3, "Vampire"));
            game.Resolve(0, Murder, "B", At(second));
            Finish(game, "Pay");
            var bat = game.Named(0, "Bat").Single();
            game.Engine.MoveCard(second, ZoneType.Hand);
            bat.SummoningSickness = false;
            game.Attack((bat, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Named(0, "Bat").Count, second.Zone), Is.EqualTo((0, ZoneType.Hand)));
        }

        [Test]
        public void TheForetoldSoldierIsForetoldWhenItDealsDamage()
        {
            var game = Start();
            var soldier = game.Put(0, Real("The Foretold Soldier"));
            game.Attack((soldier, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(1).Life, soldier.Zone, soldier.IsHidden), Is.EqualTo((34, ZoneType.Exile, true)));
            game.GiveMana(0, "GC");
            Assert.That(CanCast(game, 0, soldier), Is.False, "Not in the turn in which it was foretold.");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GC");
            Assert.That(CanCast(game, 1, soldier), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "G");
            Assert.That(CanCast(game, 0, soldier), Is.False);
            game.GiveMana(0, "C");
            CastIt(game, 0, soldier);
            game.ResolveStack();
            Assert.That((soldier.Zone, soldier.Name, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, "The Foretold Soldier", 0)));
        }

        [Test]
        public void OnlyTheOwnerCastsTheForetoldSoldier()
        {
            var game = Start();
            var soldier = game.Put(1, Real("The Foretold Soldier"));
            game.Resolve(0, MockDecks.Card("Theft", "{R}", "Sorcery", "Gain control of target creature."), "R", At(soldier));
            soldier.SummoningSickness = false;
            game.Attack((soldier, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((soldier.Zone, soldier.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "GC");
            Assert.That(CanCast(game, 1, soldier), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GC");
            Assert.That(CanCast(game, 0, soldier), Is.False);
        }

        [Test]
        public void ACopyOfTheForetoldSoldierIsExiledButCannotBeCast()
        {
            var game = Start();
            game.Put(1, Real("The Foretold Soldier"));
            var clone = game.Put(0, Mirror, ZoneType.Hand);
            game.GiveMana(0, "UCCC");
            CastIt(game, 0, clone);
            Finish(game, "Copy");
            clone.SummoningSickness = false;
            game.Attack((clone, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(2).Life, clone.Zone, clone.IsHidden), Is.EqualTo((34, ZoneType.Exile, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GGUUCCCC");
            Assert.That(CanCast(game, 0, clone), Is.False, "It has no foretell cost of its own.");
        }

        [Test]
        public void TheAnimusLendsALegendWhatLiesInExile()
        {
            var game = Start();
            var animus = game.Put(0, Real("The Animus"));
            var king = game.Put(0, MockDecks.Card("King", "{G}", "Legendary Creature — Human", "", 2, 2));
            var (bear, sage) = (game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, MockDecks.Card("Sage", "{4}{U}", "Legendary Creature — Wizard", "Flying", 4, 6), ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Sage");
            Assert.That((sage.Zone, sage.GetCounters("memory"), bear.Zone), Is.EqualTo((ZoneType.Exile, 1, ZoneType.Graveyard)));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            AddCounters(game, king, CounterType.PlusOnePlusOne, 1);
            game.Use(0, animus, "becomes a copy", At(king), At(sage));
            game.ResolveStack();
            Assert.That((king.Name, king.Power, king.Toughness, king.HasKeyword(Keyword.Flying), king.GetCounters("memory")), Is.EqualTo(("Sage", 5, 7, true, 0)));
            game.AdvanceTo(TurnStep.EndStep, 2);
            Assert.That(king.Name, Is.EqualTo("Sage"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((king.Name, king.Power), Is.EqualTo(("King", 3)));
            Assert.That(CanUse(game, 0, animus, "becomes a copy"), Is.False, "Only as a sorcery.");

            // Without one of the two targets nothing happens.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, animus, "becomes a copy", At(king), At(sage));
            game.Engine.MoveCard(sage, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(king.Name, Is.EqualTo("King"));
        }

        [Test]
        public void HavengulLaboratoryTurnsAroundAfterThreeCluesAndBack()
        {
            var game = Start();
            var land = game.Put(0, TwoFaced("Havengul Laboratory"));
            var ox = game.Put(0, Creature("Ox", "{G}", 5, 5), ZoneType.Graveyard);
            var clue = MockDecks.Card("Look Around", "{U}", "Instant", "Investigate. Investigate. Investigate.");
            void Crack(int count)
            {
                foreach (var one in game.Named(0, "Clue").Take(count).ToList())
                {
                    game.GiveMana(0, "CC");
                    game.Use(0, one, "Draw a card");
                    game.ResolveStack();
                }
            }

            game.Resolve(0, clue, "U");
            Crack(2);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(land.Name, Is.EqualTo("Havengul Laboratory"), "Two are not enough.");

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, clue, "U");
            Crack(3);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Ox");
            Assert.That((land.Name, ox.Zone), Is.EqualTo(("Havengul Mystery", ZoneType.Battlefield)));
            game.Submit(new TapForMana(0, land.InstanceId));
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool[ManaType.B]), Is.EqualTo((39, 1)));

            // It turns back when that creature leaves, and not when another one does.
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Murder, "B", At(bear));
            game.ResolveStack();
            Assert.That(land.Name, Is.EqualTo("Havengul Mystery"));
            game.Resolve(0, Murder, "B", At(ox));
            game.ResolveStack();
            Assert.That(land.Name, Is.EqualTo("Havengul Laboratory"));
        }
    }
}

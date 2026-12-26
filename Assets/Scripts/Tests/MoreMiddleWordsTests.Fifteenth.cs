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
    // Mistakes in cards that worked before, found with the cards of the file before: who cast a spell, new targets, and copies.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Swat => MockDecks.Card("Swat", "{R}", "Instant", "You may choose new targets for target spell or ability.");
        private static CardDefinition Warded(string name) => MockDecks.Card(name, "{G}", "Creature — Bear", "Ward {2}", 2, 2);

        /// <summary>The first player takes control of a spell.</summary>
        private static void TakeSpell(TestGame game, CardInstance spell)
        {
            game.Resolve(0, Real("Commandeer"), "UUCCCCC", On(spell));
            Assert.That(game.State.Stack.Single(i => i.SourceCardId == spell.InstanceId && i.Kind == StackItemKind.Spell).ControllerId, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- New targets

        [Test]
        public void OnlyANewTargetBecomesATarget()
        {
            var game = Start(2);
            var (first, second, bear) = (game.Put(1, Warded("First")), game.Put(1, Warded("Second")), game.Put(1, TestGame.Bear));
            var twin = game.Cast(0, MockDecks.Card("Twin Doom", "{B}", "Instant", "Destroy up to two target creatures."), "B", On(first), On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "ward of the first one");
            game.GiveMana(0, "CC");
            game.PassAround();
            game.Say("Pay");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            // The first target stays the same, so its ward does not trigger again (115.7d).
            game.Cast(0, Swat, "R", On(twin));
            game.PassAround();
            game.Say("Keep First");
            game.Say("Second");
            Assert.That(game.State.Stack.Select(i => game.State.GetCard(i.SourceCardId).Name), Is.EqualTo(new[] { "Twin Doom", "Second" }));
            game.GiveMana(0, "CC");
            game.PassAround();
            game.Say("Pay");
            game.ResolveStack();
            Assert.That(new[] { first, second, bear }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void TwoTargetsCanChangePlaces()
        {
            // As in the example of rule 115.7e: only the targets in the end have to be legal.
            var game = Start(2);
            var (large, elf) = (game.Put(1, Creature("Large", "{G}", 3, 3)), game.Put(1, Creature("Elf", "{G}", 1, 1)));
            game.Pass();
            var trade = game.Cast(1, MockDecks.Card("Trade", "{R}", "Instant", "Target creature gets +2/+2 until end of turn. Another target creature gets -1/-1 until end of turn."), "R", On(elf), On(large));
            game.Pass();
            game.Cast(0, Swat, "R", On(trade));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Large");
            Assert.That(game.State.PendingChoice, Is.Null, "nothing else is left for the second target");
            Assert.That(Aims(game.State.Stack.Single()).Select(t => t.CardId.Value), Is.EqualTo(new[] { large.InstanceId, elf.InstanceId }));
            game.ResolveStack();
            Assert.That((elf.Zone, large.Power), Is.EqualTo((ZoneType.Graveyard, 5)));
        }

        // ---------------------------------------------------------------- Who has cast it

        [Test]
        public void WhoeverTakesTheOneRingHasNotCastIt()
        {
            foreach (var isTaken in new[] { false, true })
            {
                var game = Start(2);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var ring = game.Cast(1, Real("The One Ring"), "CCCC");
                if (isTaken)
                {
                    game.Pass();
                    TakeSpell(game, ring);
                }
                game.ResolveStack();
                Assert.That((ring.Zone, ring.ControllerId), Is.EqualTo((ZoneType.Battlefield, isTaken ? 0 : 1)));
                game.AdvanceTo(TurnStep.EndStep, 1);
                var bolt = game.Put(1, Bolt, ZoneType.Hand);
                game.GiveMana(1, "R");
                Assert.That(FindError(game, 1, bolt, null, At(1)) == null, Is.EqualTo(isTaken), "protection from everything");
                Assert.That(FindError(game, 1, bolt, null, At(0)), Is.Null);
            }
        }

        [Test]
        public void ApproachOfTheSecondSunThatIsTakenIsNotCastFromYourHand()
        {
            var game = Start(2);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Real("Approach of the Second Sun"), "WCCCCCC");
            Assert.That(game.Player(1).Life, Is.EqualTo(47));
            var second = game.Cast(1, Real("Approach of the Second Sun"), "WCCCCCC");
            game.Pass();
            TakeSpell(game, second);
            game.ResolveStack();
            Assert.That((game.State.IsGameOver, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((false, 47, 47)));
            Assert.That(game.Player(1).Library.ToList().IndexOf(second), Is.EqualTo(6), "into its owner's library");
            // Both were cast by the other player, so the third one wins for them.
            game.Resolve(1, Real("Approach of the Second Sun"), "WCCCCCC");
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo((true, (int?)1)));
        }

        [Test]
        public void ApexOfPowerThatIsTakenAddsNoMana()
        {
            var game = Start(2);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var apex = game.Cast(1, Real("Apex of Power"), "RRRCCCCCCC");
            game.Pass();
            TakeSpell(game, apex);
            game.ResolveStack();
            Assert.That((game.Player(0).Exile.Count(c => c.IsFaceDown == false && c.OwnerId == 0) >= 7, game.Player(0).ManaPool.Total, game.Player(1).ManaPool.Total), Is.EqualTo((true, 0, 0)));
        }

        [Test]
        public void ReboundIsOnlyForWhoeverHasCastTheSpell()
        {
            var echo = MockDecks.Card("Echo", "{W}", "Instant", "You gain 1 life.\nRebound");
            foreach (var isTaken in new[] { false, true })
            {
                var game = Start(2);
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var spell = game.Cast(1, echo, "W");
                if (isTaken)
                {
                    game.Pass();
                    TakeSpell(game, spell);
                }
                game.ResolveStack();
                Assert.That((spell.Zone, game.Player(isTaken ? 0 : 1).Life), Is.EqualTo((isTaken ? ZoneType.Graveyard : ZoneType.Exile, 41)));
            }
        }

        [Test]
        public void ACopyWithAddendumWasNotCast()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var formation = game.Cast(0, Real("Unbreakable Formation"), "WCC");
            game.Resolve(0, Fork, "R", On(formation));
            game.PassAround();
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Indestructible), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((0, true, false)), "the copy");
            game.ResolveStack();
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((1, true)));
        }

        [Test]
        public void StormBelongsToWhoeverCastTheSpellThatWasTaken()
        {
            // The ruling on Commandeer.
            var game = Start(2);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Growth, "G");
            var drizzle = game.Cast(1, MockDecks.Card("Drizzle", "{U}", "Sorcery", "You gain 10 life.\nStorm (When you cast this spell, copy it for each spell cast before it this turn.)"), "U");
            game.Pass();
            TakeSpell(game, drizzle);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 50, 51 }));
        }

        // ---------------------------------------------------------------- Copies

        [Test]
        public void ACopyOfASpellThatHasLeftTheStackHasTheSameSide()
        {
            var game = Start(2);
            TakeFromPalace(game);
            var halves = game.Put(0, Halves, ZoneType.Hand);
            game.GiveMana(0, "CC");
            var hand = game.Player(0).Hand.Count;
            game.Submit(new CastSpell(0, halves.InstanceId, faceIndex: 1));
            game.Pass();
            game.Cast(1, Denial, "U", On(halves));
            game.ResolveStack();
            Assert.That((halves.Zone, game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, hand, 40)), "the copy of the right half draws a card");
        }

        [Test]
        public void ZadaCopiesForEachCreatureThatTheSpellCouldTarget()
        {
            var game = Start(2);
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            var (one, two) = (game.Put(0, Creature("One", "{G}", 1, 1)), game.Put(0, Creature("Two", "{G}", 1, 1)));
            var hidden = game.Put(0, MockDecks.Card("Hidden", "{G}", "Creature — Bear", "Shroud", 1, 1));
            var other = game.Put(1, Creature("Other", "{G}", 1, 1));
            // All targets of the spell are Zada, and so each copy has one creature for all of them.
            game.Cast(0, MockDecks.Card("Twice", "{R}", "Instant", "Target creature gets +1/+0 until end of turn. Target creature gets +0/+2 until end of turn."), "R", On(zada), On(zada));
            game.PassAround();
            Assert.That(game.State.Stack.Where(i => i.IsCopy).Select(i => string.Join(",", Aims(i).Select(t => t.CardId.Value))),
                Is.EquivalentTo(new[] { $"{one.InstanceId},{one.InstanceId}", $"{two.InstanceId},{two.InstanceId}" }));
            game.ResolveStack();
            Assert.That(new[] { zada, one, two, hidden, other }.Select(c => (c.Power, c.Toughness)), Is.EqualTo(new[] { (4, 5), (2, 3), (2, 3), (1, 1), (1, 1) }));
        }

        [Test]
        public void TwinningStaffAddsOneCopyThatMayHaveAnyTarget()
        {
            var game = Start(2);
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            game.Put(0, Real("Twinning Staff"));
            var (one, two) = (game.Put(0, Creature("One", "{G}", 1, 1)), game.Put(0, Creature("Two", "{G}", 1, 1)));
            var other = game.Put(1, Creature("Other", "{G}", 1, 1));
            game.Cast(0, MockDecks.Card("Grow", "{R}", "Instant", "Target creature gets +2/+2 until end of turn."), "R", On(zada));
            Answer(game, "Other");
            Assert.That(new[] { zada, one, two, other }.Select(c => c.Power), Is.EqualTo(new[] { 5, 3, 3, 3 }));
        }

        [Test]
        public void MirrorwingDragonCopiesForWhoeverCastTheSpell()
        {
            var game = Start(2);
            var dragon = game.Put(1, Real("Mirrorwing Dragon"));
            var (mine, theirs) = (game.Put(0, Creature("Mine", "{G}", 1, 1)), game.Put(1, Creature("Theirs", "{G}", 1, 1)));
            game.Cast(0, MockDecks.Card("Grow", "{R}", "Instant", "Target creature gets +2/+2 until end of turn."), "R", On(dragon));
            game.ResolveStack();
            Assert.That(new[] { dragon, mine, theirs }.Select(c => c.Power), Is.EqualTo(new[] { 6, 3, 1 }));
        }

        [Test]
        public void IvyGetsNoCopyThatCannotTargetHer()
        {
            var game = Start(2);
            var ivy = game.Put(0, Real("Ivy, Gleeful Spellthief"));
            var bear = game.Put(1, TestGame.Bear);
            var before = ivy.Power;
            game.Cast(0, MockDecks.Card("Grow", "{R}", "Instant", "Target creature gets +2/+2 until end of turn."), "R", On(bear));
            Answer(game, "Yes");
            Assert.That((bear.Power, ivy.Power), Is.EqualTo((4, before + 2)));
            // The bear is green, and Ivy is green and blue: she is no legal target for this one.
            game.Cast(0, MockDecks.Card("Narrow", "{R}", "Instant", "Target Bear gets +2/+2 until end of turn."), "R", On(bear));
            Answer(game, "Yes");
            Assert.That((bear.Power, ivy.Power), Is.EqualTo((6, before + 2)));
        }

        [Test]
        public void FrontlineHeroismCopiesForItsNewSoldier()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, Real("Frontline Heroism"));
            game.Cast(0, MockDecks.Card("Grow", "{R}", "Instant", "Target creature gets +2/+2 until end of turn."), "R", On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, game.Named(0, "Soldier").Single().Power), Is.EqualTo((4, 3)));
        }

        // ---------------------------------------------------------------- Exchanges

        [Test]
        public void PerplexingChimeraIsExchangedByWhoeverControlsItByThen()
        {
            // Its last ruling: the ability can still exchange both, and its controller chooses the new targets.
            var game = Start(3);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var chimera = game.Put(0, Real("Perplexing Chimera"));
            var bolt = game.Cast(1, Bolt, "R", At(0));
            game.Pass();
            game.Cast(2, MockDecks.Card("Quick Theft", "{U}", "Instant", "Gain control of target creature."), "U", On(chimera));
            Assert.That(game.State.Stack.Count(i => i.SourceCardId == chimera.InstanceId), Is.EqualTo(2), "each spell of an opponent triggers it");
            // The one for the theft is declined, and then the theft resolves.
            game.PassAround();
            game.Say("Don't");
            game.PassAround();
            Assert.That(chimera.ControllerId, Is.EqualTo(2));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Exchange");
            Assert.That((game.State.PendingChoice.PlayerId, game.State.Stack.First().ControllerId, chimera.ControllerId), Is.EqualTo((0, 2, 1)));
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 40 }));
        }

        [Test]
        public void ASpellAndACreatureChangeHandsWithoutNewTargets()
        {
            var game = Start(2);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Put(0, TestGame.Bear);
            var gift = game.Cast(1, MockDecks.Card("Gift", "{W}", "Sorcery", "You gain 5 life."), "W");
            game.Pass();
            game.Resolve(0, MockDecks.Card("Trade", "{U}", "Instant", "Exchange control of target noncreature spell and target creature."), "U", On(gift), On(bear));
            Assert.That((bear.ControllerId, game.State.Stack.Single().ControllerId), Is.EqualTo((1, 0)));
            game.ResolveStack();
            Assert.That((game.State.Players.Select(p => p.Life).ToArray(), gift.OwnerId, gift.Zone), Is.EqualTo((new[] { 45, 40 }, 1, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void ManaThatGivesSomethingToASpellPaysForEverythingElseToo()
        {
            var game = Start(2);
            var hall = game.Put(0, Real("Hall of the Bandit Lord"));
            var growth = game.Cast(0, Growth, "G");
            game.Pass();
            game.Cast(1, MockDecks.Card("Toll", "{U}", "Instant", "Counter target spell unless its controller pays {1}."), "U", On(growth));
            game.Pass();
            TakeMana(game, 0, hall);
            game.PassAround();
            game.Say("Pay");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((38, 0)), "3 life for the mana and 1 from the spell");
        }

        // ---------------------------------------------------------------- Tokens

        [Test]
        public void OnlyTheRoleIsAttachedAndNotTheFoodThatComesWithIt()
        {
            var game = Start(2);
            var took = game.Put(0, Real("Peregrin Took"));
            game.Resolve(0, MockDecks.Card("Rage", "{R}", "Instant", "Create a Monster Role token attached to target creature you control. (Enchanted creature gets +1/+1 and has trample.)"), "R", On(took));
            game.ResolveStack();
            Assert.That((game.Named(0, "Food").Single().AttachedToId, game.Named(0, "Monster").Single().AttachedToId.Value, took.Power), Is.EqualTo(((int?)null, took.InstanceId, 3)));
        }

        [Test]
        public void ATokenIsNoCardInALibrary()
        {
            // 108.2b and 111.8: it is there for a moment, but it is not found among the cards.
            var game = Start(2);
            game.Resolve(0, MockDecks.Card("Hatch", "{G}", "Sorcery", "Create a 1/1 green Snake creature token."), "G");
            var token = game.Named(0, "Snake").Single();
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var warp = game.Resolve(0, Real("Chaos Warp"), "RCC", On(token));
            Assert.That((game.Named(0, "Snake").Count, game.Player(0).Library.Count, warp.Zone), Is.EqualTo((0, 0, ZoneType.Graveyard)));
        }
    }
}

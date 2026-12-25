using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Passages in which several sentences only mean something together: votes for a kind, piles, duels, spells that change hands, cards
    /// that are found for somebody else. With the official text of real cards.
    /// </summary>
    public sealed class WholeSceneTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Blade => MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +1/+0.\nEquip {1}");
        private static CardDefinition Cloak => MockDecks.Card("Cloak", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
        private static CardDefinition Plains => MockDecks.BasicLand('W');
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static IGameEffects Effects(TestGame game) => game.Engine;

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static int[] Lives(TestGame game) => game.State.Players.Select(p => p.Life).ToArray();
        private static int Mana(TestGame game, int player = 0) => game.Player(player).ManaPool.Total;
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static bool CanCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        /// <summary>Answers everything with its first answer until nothing is left.</summary>
        private static void Finish(TestGame game)
        {
            game.ResolveStack();
            for (var i = 0; i < 40 && game.State.PendingChoice != null; i++)
            {
                game.Choose(0);
                game.ResolveStack();
            }
        }

        private static CardInstance Walker(TestGame game, string name, int loyalty)
        {
            var walker = game.Put(0, Real(name));
            Effects(game).AddCounters(walker.InstanceId, CounterType.Loyalty, loyalty - walker.Loyalty);
            return walker;
        }

        // ---------------------------------------------------------------- Spells

        [Test]
        public void AvenInterrupterPlotsASpellForItsOwner()
        {
            var game = Start();
            var spell = game.Cast(0, Rock, "CC");
            game.Pass();
            game.Cast(1, Real("Aven Interrupter"), "WWW");
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(CanCast(game, 0, spell), Is.False, "only on a later turn");
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanCast(game, 0, spell), Is.False, "from exile it costs {2} more");
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, spell), Is.True);
        }

        [Test]
        public void CommitPutsASpellSecondFromTheTop()
        {
            var game = Start();
            var spell = game.Cast(0, Rock, "CC");
            game.Pass();
            game.Cast(1, Two("Commit"), "UUUU", TestGame.On(spell));
            game.ResolveStack();
            Assert.That(game.Player(0).Library.ToList().IndexOf(spell), Is.EqualTo(1));
        }

        [TestCase("{1}{G}", ZoneType.Graveyard)]
        [TestCase("{2}{G}", ZoneType.Battlefield)]
        public void CounterbalanceNeedsTheSameManaValue(string cost, ZoneType expected)
        {
            var game = Start();
            game.Put(0, Real("Counterbalance"));
            game.PutOnTop(0, Rock);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Cast(1, Creature("Test", cost, 2, 2), "GGG");
            game.ResolveStack("Reveal it");
            Assert.That(bear.Zone, Is.EqualTo(expected));
        }

        [Test]
        public void PowerbalanceCastsTheRevealedCard()
        {
            var game = Start();
            game.Put(0, Real("Powerbalance"));
            game.PutOnTop(0, Rock);
            game.Pass();
            game.Cast(1, MockDecks.Card("Two", "{1}{R}", "Instant", "Two deals 1 damage to any target."), "RR", At(2));
            Finish(game);
            Assert.That(game.Named(0, "Rock").Count, Is.EqualTo(1));
        }

        [Test]
        public void RepulsiveMutationGrowsBeforeItCounts()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var spell = game.Cast(0, Rock, "CC");
            game.GiveMana(0, "CCCC");
            game.Pass();
            var mutation = game.Put(1, Real("Repulsive Mutation"), ZoneType.Hand);
            game.GiveMana(1, "GUCCC");
            game.Submit(new CastSpell(1, mutation.InstanceId, targets: new[] { TestGame.On(bear), TestGame.On(spell) }, x: 3));
            game.ResolveStack();
            Assert.That((bear.Power, spell.Zone, game.State.PendingChoice), Is.EqualTo((5, ZoneType.Graveyard, (PendingChoice)null)), "five is more than four");
        }

        [Test]
        public void ChainOfSmogMayBeCopiedByItsTarget()
        {
            var game = Start();
            foreach (var id in new[] { 1, 1, 2, 2 }) game.Put(id, Rock, ZoneType.Hand);
            game.Cast(0, Real("Chain of Smog"), "BB", At(1));
            game.ResolveStack();
            for (var i = 0; i < 9 && game.State.PendingChoice != null; i++)
            {
                var second = game.Options.FindIndex(o => o == "P2" || o == "Yes");
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1).Or.EqualTo(2));
                if (game.Player(2).Hand.Count == 0) game.Choose(game.Options.Count - 1);
                else game.Choose(second < 0 ? 0 : second);
                game.ResolveStack();
            }
            Assert.That((game.Player(1).Hand.Count, game.Player(2).Hand.Count), Is.EqualTo((0, 0)));
        }

        [Test]
        public void ZadaCopiesForEachOtherCreature()
        {
            var game = Start();
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            var (a, b, theirs) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Cast(0, TestCards.Instant("Put a +1/+1 counter on target creature."), "G", TestGame.On(zada));
            Finish(game);
            Assert.That(new[] { zada, a, b, theirs }.Select(Counters), Is.EqualTo(new[] { 1, 1, 1, 0 }));
        }

        [Test]
        public void ArcaneBombardmentKeepsCopyingWhatItExiled()
        {
            var game = Start();
            game.Put(0, Real("Arcane Bombardment"));
            var old = game.Put(0, MockDecks.Card("Old", "{R}", "Sorcery", "Each opponent loses 2 life."), ZoneType.Graveyard);
            game.Cast(0, Bolt, "R", At(1));
            game.PassAround();
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Exile));
            game.ResolveStack("Old");
            Finish(game);
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 35, 38, 38 }));
        }

        [Test]
        public void UrabraskWritesTheGreatWork()
        {
            var game = Start();
            var urabrask = game.Put(0, Two("Urabrask"));
            var spell = game.Put(1, Bolt, ZoneType.Graveyard);
            for (var i = 0; i < 3; i++)
            {
                game.Cast(0, Bolt, "R", At(3));
                game.ResolveStack("P1");
                game.ResolveStack();
            }
            Assert.That((game.Player(1).Life, game.Player(3).Life, Mana(game)), Is.EqualTo((37, 31, 3)));
            game.Use(0, urabrask, "Exile");
            game.ResolveStack("P1");
            Assert.That((urabrask.Name, game.Player(1).Life), Is.EqualTo(("The Great Work", 34)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(urabrask.Name, Is.EqualTo("Urabrask"));
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, 0, spell), Is.True, "from any graveyard");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { At(1) }));
            Finish(game);
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
        }

        // ---------------------------------------------------------------- Auras, Equipment and tokens

        [Test]
        public void MantleBringsBackWhatCanBeAttached()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var (blade, cloak) = (game.Put(0, Blade, ZoneType.Graveyard), game.Put(0, Cloak, ZoneType.Graveyard));
            var land = game.Put(0, MockDecks.Card("Growth", "{G}", "Enchantment — Aura", "Enchant land\nWhenever enchanted land is tapped for mana, its controller adds an additional {G}."), ZoneType.Graveyard);
            game.Cast(0, Real("Mantle of the Ancients"), "WWWWW", TestGame.On(bear));
            game.ResolveStack();
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindIndex(o => o.Contains("Blade") || o.Contains("Cloak"));
                game.Choose(index >= 0 ? index : game.Options.Count - 1);
                game.ResolveStack();
            }
            Assert.That((blade.AttachedToId, cloak.AttachedToId, land.Zone), Is.EqualTo(((int?)bear.InstanceId, (int?)bear.InstanceId, ZoneType.Graveyard)));
            Assert.That(bear.Power, Is.EqualTo(2 + 3 + 1 + 1));
        }

        [Test]
        public void LightPawsFindsOnlyAnotherAuraThatCostsNoMore()
        {
            var game = Start();
            var fox = game.Put(0, Real("Light-Paws, Emperor's Voice"));
            game.PutOnTop(0, MockDecks.Card("Dear", "{4}{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +5/+5."));
            game.PutOnTop(0, MockDecks.Card("Scarf", "{W}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +2/+2."));
            game.PutOnTop(0, Cloak);
            game.Cast(0, Cloak, "W", TestGame.On(fox));
            game.ResolveStack();
            if (game.Options.Contains("Search")) game.Say("Search");
            Assert.That(game.Options.Any(o => o.Contains("Dear") || o.Contains("Cloak")), Is.False, string.Join(", ", game.Options));
            game.Say("Scarf");
            game.ResolveStack();
            Assert.That(fox.Power, Is.EqualTo(5));
        }

        [Test]
        public void HalvarMovesEquipmentAtTheBeginningOfCombat()
        {
            var game = Start();
            var halvar = game.Put(0, Two("Halvar, God of Battle"));
            var (a, b, blade) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, Blade));
            game.GiveMana(0, "C");
            game.Use(0, blade, "Equip", TestGame.On(a));
            game.ResolveStack();
            Assert.That((a.HasKeyword(Keyword.DoubleStrike), b.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, false)));
            while (game.State.Step != TurnStep.BeginningOfCombat && game.State.PendingChoice == null) game.Pass();
            for (var i = 0; i < 5 && blade.AttachedToId != b.InstanceId; i++)
            {
                if (game.State.PendingChoice == null) game.PassAround();
                else game.Choose(Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == b.InstanceId)));
            }
            Assert.That((blade.AttachedToId, b.HasKeyword(Keyword.DoubleStrike), a.HasKeyword(Keyword.DoubleStrike), halvar.Zone), Is.EqualTo(((int?)b.InstanceId, true, false, ZoneType.Battlefield)));
        }

        [Test]
        public void YennaUntapsAfterCopyingAnAura()
        {
            var game = Start();
            var yenna = game.Put(0, Real("Yenna, Redtooth Regent"));
            var cloak = game.Cast(0, Cloak, "W", TestGame.On(yenna));
            game.ResolveStack();
            game.GiveMana(0, "CC");
            game.Use(0, yenna, "Choose target", TestGame.On(cloak));
            Finish(game);
            Assert.That((game.Named(0, "Cloak").Count, yenna.IsTapped), Is.EqualTo((2, false)));
        }

        [Test]
        public void SpawnbedProtectorCallsHelpersWithMana()
        {
            var game = Start();
            game.Put(0, Real("Spawnbed Protector"));
            var eldrazi = game.Put(0, Creature("Old One", "{7}", 7, 7, "Eldrazi"), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(eldrazi.Zone, Is.EqualTo(ZoneType.Hand));
            var scions = game.Named(0, "Eldrazi Scion");
            Assert.That((scions.Count, game.CountActions<TapForMana>(0)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void RiteOfTheRagingStormSparesItsPlayer()
        {
            var game = Start();
            game.Put(0, Real("Rite of the Raging Storm"));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            var rager = game.Named(1, "Lightning Rager").Single();
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(rager.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(rager.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.Upkeep, 2);
            Assert.That((rager.HasLeftGame || rager.Zone != ZoneType.Battlefield, game.Player(2).Life), Is.EqualTo((true, 35)));
        }

        // ---------------------------------------------------------------- Steps and turns

        [Test]
        public void ParadoxHazeGivesOneMoreUpkeep()
        {
            var game = Start();
            game.Put(0, TestCards.Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.Cast(0, Real("Paradox Haze"), "UUU", At(0));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void BerserkDestroysOnlyWhatAttacked()
        {
            var game = Start();
            var (attacker, home) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Attack((attacker, At(1)));
            game.Resolve(0, Real("Berserk"), "G", TestGame.On(attacker));
            game.Resolve(0, Real("Berserk"), "G", TestGame.On(home));
            Assert.That((attacker.Power, home.Power), Is.EqualTo((4, 4)));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((attacker.Zone, home.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 36)));
        }

        [Test]
        public void BerserkComesTooLateAfterTheDamage()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.PostcombatMain);
            var berserk = game.Put(0, Real("Berserk"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, berserk.InstanceId, targets: new[] { TestGame.On(bear) }), "");
        }

        [Test]
        public void TheEternalWandererWaitsForTheOwnersEndStep()
        {
            var game = Start();
            var walker = Walker(game, "The Eternal Wanderer", 5);
            var bear = game.Put(1, TestGame.Bear);
            game.Use(0, walker, "Exile up to one", TestGame.On(bear));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile), "not at the end of your own turn");
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheEternalWandererIsAttackedByOnlyOne()
        {
            var game = Start();
            var walker = Walker(game, "The Eternal Wanderer", 5);
            var (a, b) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(a.InstanceId, TestGame.On(walker)), new AttackDeclaration(b.InstanceId, TestGame.On(walker))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(a.InstanceId, TestGame.On(walker)), new AttackDeclaration(b.InstanceId, At(0))));
        }

        [Test]
        public void OrzhovAdvokistPaysForPeace()
        {
            var game = Start();
            game.Put(0, Real("Orzhov Advokist"));
            var (one, two) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            for (var i = 0; i < 12 && game.State.PendingChoice != null; i++)
            {
                var takes = game.State.PendingChoice.PlayerId == 1;
                game.Choose(takes ? 0 : game.Options.Count - 1);
                game.ResolveStack();
            }
            Assert.That((Counters(one), Counters(two)), Is.EqualTo((2, 0)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.AssertRejected(new DeclareAttackers(1, new AttackDeclaration(one.InstanceId, At(0))), "");
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(one.InstanceId, At(3))));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            game.Submit(new DeclareAttackers(2, new AttackDeclaration(two.InstanceId, At(0))));
        }

        // ---------------------------------------------------------------- Damage and life

        [Test]
        public void TamiyoDrawsForBothCreatures()
        {
            var game = Start();
            var tamiyo = Walker(game, "Tamiyo, Field Researcher", 4);
            var (a, b) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Use(0, tamiyo, "Choose up to two", TestGame.On(a), TestGame.On(b));
            game.ResolveStack();
            game.Attack((a, At(1)), (b, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).Hand.Count, tamiyo.Loyalty), Is.EqualTo((2, 5)));
        }

        [Test]
        public void TheLastAgniKaiTurnsExcessDamageIntoMana()
        {
            var game = Start();
            var (giant, bear) = (game.Put(0, Creature("Giant", "{G}", 7, 7)), game.Put(1, TestGame.Bear));
            game.Resolve(0, Real("The Last Agni Kai"), "RR", TestGame.On(giant), TestGame.On(bear));
            Assert.That((bear.Zone, Mana(game)), Is.EqualTo((ZoneType.Graveyard, 5)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Mana(game), Is.EqualTo(5), "red mana stays this turn");
        }

        [Test]
        public void AjaniNeedsFifteenLifeMore()
        {
            var game = Start();
            var ajani = Walker(game, "Ajani, Strength of the Pride", 5);
            var (theirs, own) = (game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            Effects(game).ChangeLife(0, 14);
            game.Use(0, ajani, "15 life more");
            game.ResolveStack();
            Assert.That((ajani.Zone, theirs.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
            Effects(game).ChangeLife(0, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, ajani, "15 life more");
            game.ResolveStack();
            Assert.That((ajani.Zone, theirs.Zone, own.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
        }

        [Test]
        public void KeenDuelistTradesTheManaValues()
        {
            var game = Start();
            game.Put(0, Real("Keen Duelist"));
            game.AdvanceTo(TurnStep.EndStep, 3);
            game.PutOnTop(0, Rock);
            game.PutOnTop(1, MockDecks.Card("Huge", "{7}", "Artifact", ""));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var before = Lives(game);
            game.ResolveStack("P1");
            Assert.That((before[0] - game.Player(0).Life, before[1] - game.Player(1).Life), Is.EqualTo((7, 2)));
        }

        // ---------------------------------------------------------------- Cards from other places

        [Test]
        public void NeoformFindsExactlyOneMore()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.PutOnTop(0, Creature("Three", "{2}{G}", 3, 3));
            game.PutOnTop(0, Creature("Four", "{3}{G}", 4, 4));
            game.Cast(0, Real("Neoform"), "GU");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Four")), Is.False);
            game.ResolveStack("Three");
            Assert.That(Counters(game.Named(0, "Three").Single()), Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScholarOfNewHorizonsHelpsWhoeverIsBehind(bool isBehind)
        {
            var game = Start();
            var scholar = game.Put(0, Real("Scholar of New Horizons"));
            if (scholar.GetCounters(CounterType.PlusOnePlusOne) == 0) Effects(game).AddCounters(scholar.InstanceId, CounterType.PlusOnePlusOne, 1);
            if (isBehind) game.Put(1, TestGame.Forest);
            game.PutOnTop(0, Plains);
            game.Use(0, scholar, "Search");
            Finish(game);
            Assert.That((game.Named(0, "Plains").Count, game.Player(0).Hand.Count(c => c.Name == "Plains")), Is.EqualTo(isBehind ? (1, 0) : (0, 1)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmeriaShepherdPrefersPlains(bool isPlains)
        {
            var game = Start();
            game.Put(0, Real("Emeria Shepherd"));
            var rock = game.Put(0, Rock, ZoneType.Graveyard);
            var land = game.Put(0, isPlains ? Plains : TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Finish(game);
            Assert.That(rock.Zone, Is.EqualTo(isPlains ? ZoneType.Battlefield : ZoneType.Hand));
        }

        [Test]
        public void TheKeyToTheVaultCastsWhatItFinds()
        {
            var game = Start();
            var (key, bear) = (game.Put(0, Real("The Key to the Vault")), game.Put(0, TestGame.Bear));
            game.PutOnTop(0, MockDecks.Card("Huge", "{7}", "Artifact", ""));
            game.GiveMana(0, "UUU");
            game.Use(0, key, "Equip", TestGame.On(bear));
            game.ResolveStack();
            game.Fight(bear, At(1));
            game.PassAround();
            Finish(game);
            Assert.That(game.Named(0, "Huge").Count, Is.EqualTo(1));
        }

        [Test]
        public void DragonhawkCountsOnlyCardsThatWereNotPlayed()
        {
            var game = Start();
            game.PutOnTop(0, Rock);
            game.PutOnTop(0, Rock);
            game.Put(0, Creature("Giant", "{G}", 5, 5));
            game.Cast(0, Real("Dragonhawk, Fate's Tempest"), "RRRRR");
            game.ResolveStack();
            var exiled = game.Player(0).Exile.Where(c => c.Name == "Rock").ToList();
            Assert.That(exiled.Count, Is.EqualTo(2));
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, exiled[0].InstanceId));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 38, 38, 38 }), "for the one card that is left");
        }

        [Test]
        public void TheGreatSynthesisAppearsWithSevenCards()
        {
            var game = Start();
            var jin = game.Put(0, Two("Jin-Gitaxias"));
            for (var i = 0; i < 6; i++) game.Put(0, Rock, ZoneType.Hand);
            game.GiveMana(0, "UUUU");
            Assert.That(game.CountActions<ActivateAbility>(0), Is.EqualTo(0));
            game.Put(0, Rock, ZoneType.Hand);
            game.Use(0, jin, "Exile");
            Finish(game);
            Assert.That((jin.Name, game.Player(0).Hand.Count), Is.EqualTo(("The Great Synthesis", 14)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(14), "no maximum hand size");
        }

        [TestCase("Sultai")]
        [TestCase("Abzan")]
        public void HollowmurkSiegeDoesWhatWasChosen(string clan)
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Hollowmurk Siege"), "BG");
            game.ResolveStack(clan);
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Menace)), Is.EqualTo(clan == "Abzan" ? (1, true) : (0, false)));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Finish(game);
            game.PassAround();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(clan == "Sultai" ? 1 : 0));
        }

        [TestCase(true, 10)]
        [TestCase(false, 2)]
        public void CourtOfCunningMillsMoreForTheMonarch(bool isMonarch, int count)
        {
            var game = Start();
            game.Put(0, Real("Court of Cunning"));
            Effects(game).BecomeMonarch(isMonarch ? 0 : 3);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            var before = game.State.Players.Select(p => p.Graveyard.Count).ToList();
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++)
            {
                var index = game.Options.FindIndex(o => o == "P1");
                game.Choose(index >= 0 && i == 0 ? index : game.Options.Count - 1);
            }
            game.ResolveStack();
            Assert.That(game.State.Players.Select((p, i) => p.Graveyard.Count - before[i]), Is.EqualTo(new[] { 0, count, 0, 0 }));
        }

        [Test]
        public void SovereignOkinecDoublesWhatIsAboveTheBasePower()
        {
            var game = Start();
            var (ahau, bear, plain) = (game.Put(0, Real("Sovereign Okinec Ahau")), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Attack((ahau, At(1)));
            game.ResolveStack();
            Assert.That((Counters(bear), Counters(plain), Counters(ahau)), Is.EqualTo((6, 0, 0)));
        }

        // ---------------------------------------------------------------- Choices of everybody

        [Test]
        public void TragicArroganceKeepsOneOfEachForEveryPlayer()
        {
            var game = Start();
            var (a, b, rock, land) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, Rock), game.Put(1, TestGame.Forest));
            var own = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("Tragic Arrogance"), "WWWWW");
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0), "you choose for all");
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(new[] { a, b }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
            Assert.That((rock.Zone, land.Zone, own.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void LilianaLetsThePlayerChooseThePile()
        {
            var game = Start();
            var liliana = Walker(game, "Liliana of the Veil", 6);
            var (rock, bear) = (game.Put(1, Rock), game.Put(1, TestGame.Bear));
            game.Use(0, liliana, "Separate", At(1));
            game.ResolveStack();
            var asked = new List<int>();
            while (game.State.PendingChoice != null)
            {
                asked.Add(game.State.PendingChoice.PlayerId);
                var index = game.Options.FindIndex(o => o.Contains("Rock"));
                game.Choose(index >= 0 && asked.Count == 1 ? index : game.Options.Count - 1);
                game.ResolveStack();
            }
            Assert.That((asked.First(), asked.Last()), Is.EqualTo((0, 1)));
            Assert.That(new[] { rock, bear }.Count(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(1));
        }

        [Test]
        public void MasterOfCeremoniesSharesWhatIsChosen()
        {
            var game = Start();
            game.Put(0, Real("Master of Ceremonies"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.ResolveStack("oney", "riends", "ecrets");
            Assert.That((game.Named(0, "Treasure").Count, game.Named(1, "Treasure").Count, game.Named(2, "Treasure").Count), Is.EqualTo((1, 1, 0)));
            Assert.That((game.Named(0, "Citizen").Count, game.Named(2, "Citizen").Count), Is.EqualTo((1, 1)));
            Assert.That((game.Player(0).Hand.Count - hands[0], game.Player(3).Hand.Count - hands[3]), Is.EqualTo((1, 1)));
        }

        [Test]
        public void SelectiveObliterationSparesTheChosenColorOnly()
        {
            var game = Start();
            var (green, white, both, rock) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("White", "{W}", 1, 1)), game.Put(1, Creature("Both", "{G}{W}", 1, 1)), game.Put(1, Rock));
            game.Cast(0, Real("Selective Obliteration"), "CCCCC");
            game.ResolveStack("Green", "Green", "Green", "Green");
            Assert.That(new[] { green, white, both, rock }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield }));
        }

        [Test]
        public void EowynExilesOnlyWhatIsStronger()
        {
            var game = Start();
            var (giant, weak) = (game.Put(1, Creature("Giant", "{G}", 6, 6)), game.Put(1, TestGame.Bear));
            var eowyn = game.Cast(0, Real("Éowyn, Fearless Knight"), "RWWW");
            game.ResolveStack();
            if (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
                game.ResolveStack("Giant");
            }
            Assert.That((giant.Zone, weak.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            var green = game.Put(1, TestCards.Instant("Destroy target creature."), ZoneType.Hand);
            game.Pass();
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, green.InstanceId, targets: new[] { TestGame.On(eowyn) }), "");
        }

        [Test]
        public void MnemonicBetrayalReturnsWhatWasNotCast()
        {
            var game = Start();
            var (rock, bear) = (game.Put(1, Rock, ZoneType.Graveyard), game.Put(2, TestGame.Bear, ZoneType.Graveyard));
            var betrayal = game.Resolve(0, Real("Mnemonic Betrayal"), "BUC");
            Assert.That((rock.Zone, bear.Zone, betrayal.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Exile)));
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)), "with red mana");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((rock.Zone, rock.OwnerId), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void DragonBroodmothersTokenDevours()
        {
            var game = Start();
            game.Put(0, Real("Dragon Broodmother"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack("Bear", "nothing more");
            var token = game.Named(0, "Dragon").Single();
            Assert.That((bear.Zone, token.Power), Is.EqualTo((ZoneType.Graveyard, 3)));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards 51 to 75 of the list.
    public sealed partial class NewSetsTests
    {
        private static CardDefinition Lesson => Card("A Lesson", "{G}", "Sorcery — Lesson", "You gain 1 life.");

        [Test]
        public void HeroicSacrificeProtectsYouAndYourCreatures()
        {
            var game = Start(2);
            var (hero, friend) = (game.Put(0, Creature("Hero", "{W}", 2, 7, "Hero")), game.Put(0, TestGame.Bear));
            Add(game, hero, CounterType.PlusOnePlusOne, 1);
            Add(game, hero, "charge", 2);
            game.Cast(0, Real("Heroic Sacrifice"), "CW");
            game.Say("Hero");
            game.PassAround();
            game.Resolve(0, Bolt, "R", At(0));
            game.Resolve(0, Bolt, "R", On(friend));
            Assert.That((game.Player(0).Life, friend.DamageMarked, hero.DamageMarked), Is.EqualTo((40, 0, 6)));
            var late = game.Resolve(0, TestGame.Bear, "CG");
            game.Resolve(0, Bolt, "R", On(late));
            Assert.That((late.DamageMarked, hero.Zone), Is.EqualTo((0, ZoneType.Graveyard)), "creatures that you control at that time");
            game.Say("Bear");
            game.ResolveStack();
            Assert.That((game.Player(0).Battlefield.Sum(c => Counters(c)), game.Player(0).Battlefield.Sum(c => Counters(c, "charge")), Hand(game, 0)), Is.EqualTo((1, 2, 1)));
            game.Resolve(0, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(37), "only while the creature is there");
        }

        [Test]
        public void HeideggerRecruitsForEveryOpponentWithMoreCreatures()
        {
            var game = Start();
            var heidegger = game.Put(0, Real("Heidegger, Shinra Executive"));
            var soldier = game.Put(0, Creature("Soldier", "{W}", 1, 1, "Soldier"));
            Put(game, 1, 3, _ => TestGame.Bear);
            Put(game, 2, 2, _ => TestGame.Bear);
            Put(game, 3, 5, _ => TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.Say("Soldier");
            game.ResolveStack();
            Assert.That((soldier.Power, soldier.Toughness), Is.EqualTo((3, 1)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((heidegger.Zone, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void GrubsCommandDoesTwoThings()
        {
            var game = Start(2);
            var goblin = game.Put(0, Creature("Goblin", "{R}", 2, 1, "Goblin"));
            Add(game, goblin, CounterType.PlusOnePlusOne, 1);
            Stack(game, 0, Creature("Goblin A", "{R}", 1, 1, "Goblin"), Growth, Creature("Goblin B", "{R}", 1, 1, "Goblin"), Card("Goblin Party", "{R}", "Kindred Sorcery — Goblin", ""), Growth, Creature("Goblin C", "{R}", 1, 1, "Goblin"));
            var command = game.Put(0, Real("Grub's Command"), ZoneType.Hand);
            game.GiveMana(0, "CCCBR");
            game.Submit(new CastSpell(0, command.InstanceId, modes: new[] { 0, 3 }, targets: new[] { On(goblin), At(0) }));
            game.PassAround();
            Finish(game);
            var token = game.Named(0, "Goblin").Single(c => c.IsToken);
            Assert.That((token.Power, token.Toughness), Is.EqualTo((2, 1)));
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EquivalentTo(new[] { "Goblin A", "Goblin B", "Goblin Party" }));
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(3));
        }

        [Test]
        public void GrubsCommandPumpsAndDestroys()
        {
            var game = Start(2);
            var (goblin, rock) = (game.Put(0, Creature("Goblin", "{R}", 2, 1, "Goblin")), game.Put(1, Rock));
            goblin.SummoningSickness = true;
            var command = game.Put(0, Real("Grub's Command"), ZoneType.Hand);
            game.GiveMana(0, "CCCBR");
            game.Submit(new CastSpell(0, command.InstanceId, modes: new[] { 1, 2 }, targets: new[] { At(0), On(rock) }));
            game.PassAround();
            Assert.That((goblin.Power, goblin.Toughness, goblin.HasKeyword(Keyword.Haste), rock.Zone), Is.EqualTo((3, 2, true, ZoneType.Graveyard)));
        }

        [Test]
        public void RootManipulationGivesAnAbilityToAllCreatures()
        {
            var game = Start(2);
            var bears = Put(game, 0, 2, i => Creature("Bear " + i, "{G}", 2, 2));
            game.Resolve(0, Real("Root Manipulation"), "CCCBG");
            Assert.That(bears.All(b => b.Power == 4 && b.HasKeyword(Keyword.Menace)), Is.True);
            game.Attack((bears[0], At(1)), (bears[1], At(1)));
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Main(1);
            Assert.That((bears[0].Power, bears[0].HasKeyword(Keyword.Menace), bears[0].Effective.Triggers.Count), Is.EqualTo((2, false, 0)));
        }

        [Test]
        public void DrMBengaDoublesEachKindOfCounter()
        {
            var game = Start(2);
            var (doctor, bear, enemy) = (game.Put(0, Real("Dr. Joseph M'Benga")), game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Resolve(0, Card("Gift", "{G}", "Sorcery", "Put a +1/+1 counter and two charge counters on target creature."), "G", On(bear));
            Assert.That((Counters(bear), Counters(bear, "charge"), bear.HasKeyword(Keyword.Hexproof), doctor.HasKeyword(Keyword.Hexproof)), Is.EqualTo((2, 4, true, false)));
            var spell = Card("Praise", "{G}", "Instant", "Put a +1/+1 counter on target creature.");
            game.Resolve(0, spell, "G", On(enemy));
            Assert.That(Counters(enemy), Is.EqualTo(1), "a creature you control");
            game.Resolve(0, spell, "G", On(doctor));
            Assert.That((Counters(doctor), doctor.HasKeyword(Keyword.Hexproof)), Is.EqualTo((2, false)), "other creatures");
            game.Pass();
            var other = game.Put(0, Creature("Ox", "{G}", 2, 2, "Ox"));
            game.Resolve(1, spell, "G", On(other));
            Assert.That(Counters(other), Is.EqualTo(1), "only when you put them");
        }

        [Test]
        public void KrangAndShredderCastAnExiledCardAfterSomethingLeft()
        {
            var game = Start(3);
            Stack(game, 1, Land("Cave"), Card("Theft of Dreams", "{X}{U}", "Sorcery", "Draw X cards. You gain 7 life."));
            Stack(game, 2, Creature("Dino", "{G}", 5, 5, "Dinosaur"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Krang & Shredder"), "CCCCUB");
            game.ResolveStack();
            Assert.That(game.Player(1).Exile.Count - 7, Is.EqualTo(2));
            game.Resolve(0, Murder, "B", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Cave")), Is.False, "a land is not cast");
            game.Say("Theft");
            Finish(game);
            Assert.That((game.Player(0).Life, Hand(game, 0)), Is.EqualTo((47, 0)));
            game.Main(1).AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack, Is.Empty, "nothing left the battlefield this turn");
        }

        [Test]
        public void CaptainMarvelGetsTheSameCounters()
        {
            var game = Start(2);
            var (carol, bear, kree) = (game.Put(0, Real("Captain Marvel, Apex Avenger")), game.Put(0, TestGame.Bear), game.Put(0, Creature("Ronan", "{G}", 2, 2, "Kree")));
            game.Resolve(0, Card("Gift", "{G}", "Sorcery", "Put three charge counters on target creature."), "G", On(bear));
            game.PassAround();
            game.Choose(0);
            Assert.That((Counters(carol, "charge"), Counters(bear, "charge")), Is.EqualTo((3, 3)));
            var spell = Card("Praise", "{G}", "Instant", "Put a +1/+1 counter on target creature.");
            game.Resolve(0, spell, "G", On(kree));
            Assert.That(game.State.Stack, Is.Empty, "a Kree");
            game.Resolve(0, spell, "G", On(carol));
            Assert.That(game.State.Stack, Is.Empty, "another creature");
        }

        [Test]
        public void LootTheNexusMakesManaForDifferentPowers()
        {
            var game = Start(2);
            var loot = game.Put(0, Real("Loot, the Nexus"));
            Put(game, 0, 3, _ => TestGame.Bear);
            game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"));
            game.Put(0, Creature("Wall", "{G}", 0, 4, "Wall"));
            game.Put(1, Creature("Ogre", "{R}", 3, 3, "Ogre"));
            TakeMana(game, 0, loot);
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3), "0, 1 and 2");
            Assert.That(Enum.GetValues(typeof(ManaType)).Cast<ManaType>().Count(t => game.Player(0).ManaPool[t] > 0), Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JocastaComesBackIntoTheAttackOfYourCommander(bool withCommander)
        {
            var game = Start(2);
            var (captain, bear) = (game.Put(0, Creature("Captain", "{W}", 2, 2), isCommander: true), game.Put(0, TestGame.Bear));
            var jocasta = game.Put(0, Real("Jocasta, Automaton Avenger"), ZoneType.Graveyard);
            game.Attack((withCommander ? captain : bear, At(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(withCommander ? 1 : 0));
            if (!withCommander) return;
            game.PassAround();
            game.Choose(0);
            Assert.That((jocasta.Zone, jocasta.IsTapped, IsAttacking(game, jocasta)), Is.EqualTo((ZoneType.Battlefield, true, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, Counters(jocasta)), Is.EqualTo((36, 1)));
        }

        [Test]
        public void StableWormholeFindsNewPlanets()
        {
            var game = Start(2);
            game.Put(0, Real("Stable Wormhole"));
            var bears = Put(game, 0, 2, _ => TestGame.Bear);
            game.Attack((bears[0], At(1)), (bears[1], At(1)));
            game.ResolveStack();
            var planet = game.Named(0, "New Planet").Single();
            Assert.That((planet.IsTapped, planet.Effective.HasType("Land"), planet.Effective.HasType("Planet"), planet.IsToken), Is.EqualTo((true, true, true, true)));
            game.Main(1).Main(0);
            TakeMana(game, 0, planet, isLast: true);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void RecklessBlazeGivesManaForYourCreatures()
        {
            var game = Start(2);
            var (first, second, big, enemy) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, Creature("Hydra", "{G}", 9, 9, "Hydra")), game.Put(1, TestGame.Bear));
            game.Resolve(0, Real("Reckless Blaze"), "CCCRR");
            Finish(game);
            Assert.That((first.Zone, second.Zone, enemy.Zone, game.Player(0).ManaPool[ManaType.R], game.Player(1).ManaPool.Total), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, 2, 0)));
            game.Resolve(0, Murder, "B", On(big));
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(3), "later this turn");
        }

        [Test]
        public void FireNationCadetsLearnFromALesson()
        {
            var game = Start(2);
            var cadets = game.Put(0, Real("Fire Nation Cadets"));
            game.Attack((cadets, At(1)));
            Assert.That(game.State.Stack, Is.Empty);
            game.Main(1).Main(0);
            game.Put(0, Lesson, ZoneType.Graveyard);
            game.Attack((cadets, At(1)));
            game.PassAround();
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(2));
            game.Use(0, cadets, "+1/+0");
            game.PassAround();
            Assert.That(cadets.Power, Is.EqualTo(2));
        }

        [Test]
        public void LysAlanaDignitaryBeholdsOrPays()
        {
            var game = Start(2);
            var dignitary = game.Put(0, Real("Lys Alana Dignitary"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            Assert.That(CanPlay(game, 0, dignitary), Is.False);
            game.GiveMana(0, "CC");
            Assert.That(CanPlay(game, 0, dignitary), Is.True);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == dignitary.InstanceId));
            game.ResolveStack();
            Assert.That((dignitary.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            dignitary.SummoningSickness = false;
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>(), Is.Empty, "no Elf card in the graveyard");
            game.Put(0, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Graveyard);
            TakeMana(game, 0, dignitary);
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(2));

            var second = game.Put(0, Real("Lys Alana Dignitary"), ZoneType.Hand);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == second.InstanceId));
            Finish(game);
            Assert.That((second.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)), "the Elf on the battlefield is beheld");
        }

        [Test]
        public void PrincessYueBecomesTheMoon()
        {
            var game = Start(2);
            var yue = game.Put(0, Real("Princess Yue"));
            game.Resolve(0, Murder, "B", On(yue));
            game.ResolveStack();
            Assert.That((yue.Name, yue.IsTapped, yue.IsCreature, yue.Effective.HasType("Land"), yue.Effective.HasType("Legendary"), yue.Effective.HasType("Human")),
                Is.EqualTo(("Moon", true, false, true, true, false)));
            Assert.That(yue.Effective.ManaOptions.Count, Is.EqualTo(1));
            var other = game.Resolve(0, Real("Princess Yue"), "CCU");
            Assert.That((yue.Zone, other.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)), "different names");
            game.Resolve(0, Card("Quake", "{R}", "Sorcery", "Destroy target land."), "R", On(yue));
            Assert.That((yue.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 0)), "she was a land");
            game.Main(1).Main(0);
            Assert.That(CanUse(game, 0, other, "Scry"), Is.True);
        }

        [Test]
        public void SpiritOfResilienceCopiesOneOfTheCards()
        {
            var game = Start(2);
            var spirit = game.Put(0, Real("Spirit of Resilience"));
            game.Put(0, Creature("Angel", "{W}", 4, 4, "Angel", "Flying"), ZoneType.Graveyard);
            game.Put(0, Growth, ZoneType.Graveyard);
            game.Put(0, Rock, ZoneType.Graveyard);
            game.Resolve(0, Card("Sweep", "{B}", "Sorcery", "Exile all graveyards."), "B");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "only once for several cards");
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Growth")), Is.False, "an artifact or creature card");
            game.Say("Angel");
            Assert.That((spirit.Name, spirit.Power, spirit.HasKeyword(Keyword.Flying), Counters(spirit)), Is.EqualTo(("Angel", 5, true, 1)));
            game.Main(1);
            Assert.That((spirit.Name, spirit.Power), Is.EqualTo(("Spirit of Resilience", 3)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BlackWidowGrowsOrSteals(bool grows)
        {
            var game = Start(2);
            var widow = game.Put(0, Real("Black Widow, Super Spy"));
            var cards = Stack(game, 1, Land(), Card("Prayer", "{W}", "Sorcery", "You gain 7 life."));
            game.Fight(widow, At(1));
            game.PassAround();
            game.PassAround();
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile), Is.True);
            game.Choose(grows ? 0 : 1);
            Assert.That(Counters(widow), Is.EqualTo(grows ? 1 : 0));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, cards[1]), Is.EqualTo(!grows));
            if (grows) return;
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(47), "with mana of any type");
        }

        [Test]
        public void ScarletSpiderDiscardsForACounter()
        {
            var game = Start(2);
            var second = game.Put(0, Real("Scarlet Spider, Kaine"), ZoneType.Hand);
            var spider = game.Resolve(0, Real("Scarlet Spider, Kaine"), "BR");
            game.PassAround();
            game.Choose(0);
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((Counters(spider), second.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
            game.Resolve(0, Murder, "B", On(spider));
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, second.InstanceId, option: "Mayhem"));
            game.PassAround();
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.ResolveStack();
            Assert.That((Counters(second), game.State.PendingChoice), Is.EqualTo((0, (PendingChoice)null)), "there is nothing to discard");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WalltopSentriesNeedALesson(bool hasLesson)
        {
            var game = Start(2);
            var sentries = game.Put(0, Real("Walltop Sentries"));
            if (hasLesson) game.Put(0, Lesson, ZoneType.Graveyard);
            game.Resolve(0, Murder, "B", On(sentries));
            Assert.That(game.State.Stack.Count, Is.EqualTo(hasLesson ? 1 : 0));
            if (hasLesson) game.Resolve(0, Card("Sweep", "{B}", "Instant", "Exile all graveyards."), "B");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "it is checked again");
        }

        [Test]
        public void DuelistsFlameCastsWhatItFinds()
        {
            var game = Start(2);
            var (duelist, blocker, other) = (game.Put(0, Creature("Duelist", "{W}", 2, 2, "Human")), game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            var top = Stack(game, 0, Growth, Land(), Card("Prayer", "{4}{W}", "Sorcery", "You gain 7 life."), Growth, Growth);
            game.Fight(duelist, At(1), blocker);
            var flame = game.Put(0, Real("Duelist's Flame"), ZoneType.Hand);
            game.GiveMana(0, "CCCRR");
            Assert.That(FindError(game, 0, flame, null, On(other)), Is.Not.Null, "a blocked creature");
            game.Submit(new CastSpell(0, flame.InstanceId, targets: new[] { On(duelist) }, x: 3));
            game.PassAround();
            Assert.That((duelist.Power, duelist.HasKeyword(Keyword.Trample)), Is.EqualTo((5, true)));
            game.PassAround();
            for (var i = 0; i < 6 && game.State.Step != TurnStep.CombatDamage; i++) game.Choose(0);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.PassAround();
            Assert.That(game.Options.Any(o => o.Contains("Meadow")), Is.False, "a nonland card");
            Assert.That(game.State.PendingChoice.Shown.Count, Is.EqualTo(3), "that many cards");
            game.Say("Prayer");
            game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
            Assert.That(game.Player(0).Library.Skip(game.Player(0).Library.Count - 2), Is.EquivalentTo(top.Take(2)));
        }

        [Test]
        public void SupperForSpidersMakesFood()
        {
            var game = Start(3);
            var old = game.Put(1, Creature("Ghost", "{B}", 1, 1, "Spirit"), ZoneType.Graveyard);
            var (elf, boss, mine) = (game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf", "{T}: Add {G}.")), game.Put(2, Card("Boss", "{B}", "Legendary Artifact Creature — Golem", "Flying")), game.Put(0, TestGame.Bear));
            foreach (var card in new[] { elf, mine }) game.Resolve(0, Murder, "B", On(card));
            Assert.That(boss.Zone, Is.EqualTo(ZoneType.Graveyard), "0/0");
            game.Resolve(0, Real("Supper for Spiders"), "CB");
            Finish(game);
            Assert.That((elf.ControllerId, elf.Zone, boss.ControllerId, boss.Zone, mine.Zone, old.Zone),
                Is.EqualTo((0, ZoneType.Battlefield, 0, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(elf.Effective.Types, Is.EquivalentTo(new[] { "Artifact", "Food" }));
            Assert.That((boss.Effective.HasType("Legendary"), boss.IsCreature, boss.HasKeyword(Keyword.Flying), elf.Effective.ManaOptions.Count), Is.EqualTo((true, false, true, 1)));
            game.Main(1).Main(0);
            game.GiveMana(0, "CC");
            game.Use(0, elf, "gain 3 life");
            Finish(game);
            Assert.That((game.Player(0).Life, elf.Zone, elf.OwnerId), Is.EqualTo((43, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void ForumFilibusterEquipsTheInkling()
        {
            var game = Start(2);
            game.Put(0, Real("Forum Filibuster"));
            var sword = game.Put(0, Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {5}"), ZoneType.Graveyard);
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            var inkling = game.Named(0, "Inkling").Single();
            Assert.That((inkling.Power, inkling.Toughness, inkling.HasKeyword(Keyword.Flying), inkling.Effective.Colors.Count), Is.EqualTo((2, 1, true, 2)));
            game.Say("Sword");
            game.PassAround();
            Assert.That((sword.Zone, sword.AttachedToId, inkling.Power), Is.EqualTo((ZoneType.Battlefield, inkling.InstanceId, 4)));
        }

        [Test]
        public void KangDynastyGoadsAndDraws()
        {
            var game = Start(3);
            var (first, second) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            var saga = game.Resolve(0, Real("Kang Dynasty"), "CCCU");
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(ChoiceType.Target, "Bear");
            game.ResolveStack();
            Assert.That((first.IsTapped, second.IsTapped), Is.EqualTo((true, true)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, first, At(0)), CanAttack(game, first, At(2)), ActionRules.GetError(game.State, new DeclareAttackers(1)) != null), Is.EqualTo((false, true, true)));
            var before = Hand(game, 0);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(2))));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(Hand(game, 0) - before, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.DeclareAttackers, 2);
            Assert.That((CanAttack(game, second, At(0)), CanAttack(game, second, At(1))), Is.EqualTo((false, true)));
            game.Submit(new DeclareAttackers(2, new AttackDeclaration(second.InstanceId, At(1))));
            game.Main(0);
            game.ResolveStack();
            Assert.That(Counters(saga, CounterType.Lore), Is.EqualTo(2));
        }

        [Test]
        public void KangDynastyEndsWithAStrongAttacker()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var saga = game.Put(0, Real("Kang Dynasty"));
            Add(game, saga, CounterType.Lore, 2);
            game.Notice();
            Finish(game);
            Put(game, 0, 2, _ => Growth, ZoneType.Hand);
            game.Main(1).AdvanceTo(TurnStep.PrecombatMain, 0);
            for (var i = 0; i < 4 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Power, saga.Zone, bear.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((5, ZoneType.Graveyard, true)), "two cards and the one of the draw step");
        }

        [Test]
        public void SidequestHuntTheMarkCountsTreasures()
        {
            var game = Start(2);
            var bear = game.Put(1, TestGame.Bear);
            var quest = game.Resolve(0, Faces("Sidequest: Hunt the Mark"), "CCCBB");
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Named(0, "Treasure").Count, quest.Name), Is.EqualTo((1, "Sidequest: Hunt the Mark")));
            game.Main(1).AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.State.Stack, Is.Empty);
            game.Main(1).Main(0);
            Effects(game).CreateTokens(0, Card("Treasure", "", "Artifact — Treasure", ""), 1, false);
            game.Resolve(0, Murder, "B", On(game.Put(0, TestGame.Bear)));
            game.Resolve(0, Murder, "B", On(game.Put(1, TestGame.Bear)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((quest.Name, quest.Power), Is.EqualTo(("Yiazmat, Ultimate Mark", 5)));
            game.GiveMana(0, "CB");
            game.Use(0, quest, "indestructible");
            Finish(game);
            Assert.That((quest.HasKeyword(Keyword.Indestructible), quest.IsTapped), Is.EqualTo((true, true)));
        }

        [TestCase(40, false)]
        [TestCase(200, true)]
        public void WhtzIsFreeWithAHugeDeck(int size, bool isFree)
        {
            var game = new TestGame(2, librarySize: size).Main();
            var whtz = game.Put(0, Real("Whtz, the Bibliophile"));
            Assert.That(CanUse(game, 0, whtz), Is.EqualTo(isFree));
            game.GiveMana(0, "CCC");
            var before = Hand(game, 0);
            game.Use(0, whtz, "draw a card");
            Finish(game);
            Assert.That((Hand(game, 0) - before, game.Player(0).Life, game.Player(0).ManaPool.Total), Is.EqualTo((1, 41, isFree ? 3 : 0)));
        }

        [Test]
        public void RubbleRouserPingsAfterTheSpell()
        {
            var game = Start(3);
            var rouser = game.Put(0, Real("Rubble Rouser"));
            game.Put(0, Growth, ZoneType.Graveyard);
            TakeMana(game, 0, rouser);
            Finish(game);
            Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).Graveyard.Count, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((1, 0, 39, 39)));
            Assert.That(rouser.IsTapped, Is.True);
        }
    }
}

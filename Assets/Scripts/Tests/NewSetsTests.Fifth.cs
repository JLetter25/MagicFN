using System;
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
    public sealed partial class NewSetsTests
    {
        /// <summary>A sorcery that does nothing.</summary>
        private static CardDefinition Nothing(string cost = "{0}") => Card("Nothing", cost, "Sorcery", "Scry 0.");
        private static CardDefinition Elf(string cost = "{G}") => Creature("Elf", cost, 1, 1, "Elf");
        private static bool IsCopy(CardInstance card) => card.IsToken;

        // ---------------------------------------------------------------- 101 to 126

        [Test]
        public void GarrukCountsWhoKeepsNonlandCards()
        {
            var game = Start();
            var garruk = game.Resolve(0, Real("Garruk, Veiled Butcher"), "CCCCBB");
            foreach (var card in new[] { Land(), Bolt, Bolt }) game.Put(1, card, ZoneType.Hand);
            foreach (var card in new[] { Growth, Bolt }) game.Put(2, card, ZoneType.Hand);
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.Use(0, garruk, "discards two cards");
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Say("Meadow");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 2, 1, 0, 0 }), "for the land and for the empty hand");
        }

        [Test]
        public void AzulaLearnsFromEveryoneWhoDiscards()
        {
            var game = Start(3);
            var azula = game.Put(0, Real("Azula, Ruthless Firebender"));
            foreach (var player in new[] { 0, 1, 1 }) game.Put(player, Growth, ZoneType.Hand);
            game.Resolve(0, Card("Rack", "{B}", "Sorcery", "Target player discards a card."), "B", At(1));
            Finish(game);
            game.Attack((azula, At(2)));
            for (var i = 0; i < 9 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++) if (game.State.PendingChoice != null) game.Choose(0); else game.PassAround();
            Assert.That((game.Player(0).GetCounters("experience"), Hand(game, 0), Hand(game, 1)), Is.EqualTo((2, 0, 1)));
            game.GiveMana(0, "CCB");
            game.Use(0, azula, "Until end of turn");
            game.ResolveStack();
            Assert.That((azula.Power, azula.Toughness, azula.HasKeyword(Keyword.Menace)), Is.EqualTo((5, 5, true)));
        }

        [Test]
        public void BoilingRockRioterCastsAllies()
        {
            var game = Start(2);
            var rioter = game.Put(0, Real("Boiling Rock Rioter"));
            var ally = Creature("Friend", "{R}", 1, 1, "Human Ally");
            var (mine, theirs, bear) = (game.Put(0, ally, ZoneType.Graveyard), game.Put(1, ally, ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            var helpers = Put(game, 0, 3, _ => ally);
            foreach (var card in new[] { mine, theirs, bear })
            {
                game.Use(0, rioter, "Exile target card", On(card));
                for (var i = 0; i < 2 && game.State.PendingChoice != null; i++) game.Say("Friend");
                game.ResolveStack();
            }
            Assert.That((helpers.Count(h => h.IsTapped), new[] { mine, theirs, bear }.Count(c => c.Zone == ZoneType.Exile)), Is.EqualTo((3, 3)));
            game.Attack((rioter, At(1)));
            game.Say("cast an Ally");
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone, bear.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile, ZoneType.Exile, 0)), "with the mana of firebending");
        }

        [Test]
        public void StormWindriderRulesTheSky()
        {
            var game = Start(3);
            game.Put(0, Real("Storm, Windrider"));
            var (bird, bear, mine) = (game.Put(1, Creature("Bird", "{U}", 1, 1, "Bird", "Flying")), game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            var grow = Card("Grow", "{G}", "Instant", "Target creature gets +1/+1 until end of turn.");
            game.Resolve(0, grow, "G", On(mine));
            game.ResolveStack();
            Assert.That(mine.HasKeyword(Keyword.Flying), Is.True);
            game.Attack((mine, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(bird.InstanceId, mine.InstanceId))), Is.Not.Null);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, bird, At(0)), CanAttack(game, bird, At(2)), CanAttack(game, bear, At(0))), Is.EqualTo((false, true, true)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LockjawTakesSomebodyAlong(bool afterASpell)
        {
            var game = Start(2);
            var (lockjaw, bear) = (game.Put(0, Real("Lockjaw, Slobbering Teleporter")), game.Put(0, TestGame.Bear));
            game.Cast(0, afterASpell ? Nothing() : Elf("{0}"), "");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.Stack.Count, Is.EqualTo(afterASpell ? 1 : 0));
            if (!afterASpell) return;
            game.PassAround();
            Assert.That((Counters(lockjaw), lockjaw.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((1, false)));
            game.Say("Bear");
            game.PassAround();
            Assert.That((lockjaw.HasKeyword(Keyword.CannotBeBlocked), bear.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((true, true)));
        }

        [Test]
        public void GollumHasThreeRiddles()
        {
            var game = Start(2);
            var gollum = game.Cast(0, Real("Gollum, Riddle Master"), "CB");
            game.PassAround();
            game.Say("Even");
            game.Main(1);
            game.Cast(1, Bolt, "R", At(0));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "one is odd");
            game.ResolveStack();
            game.Cast(1, Nothing(), "");
            game.Say("loses 2 life");
            game.ResolveStack();
            Assert.That(Lives(game), Is.EqualTo(new[] { 39, 38 }), "zero is even");
            foreach (var mode in new[] { "counter", null })
            {
                game.Cast(1, Nothing("{1}{G}"), "CG");
                if (mode != null) game.Say(mode);
                game.ResolveStack();
            }
            Assert.That((Counters(gollum), Hand(game, 0)), Is.EqualTo((1, 1)));
            game.Cast(1, Nothing(), "");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "nothing is left to choose");
            game.ResolveStack();
            Assert.That(gollum.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ExtractionIntegrantHurtsBlockers()
        {
            var game = Start(2);
            var (integrant, bear) = (game.Put(0, Real("Extraction Integrant")), game.Put(0, TestGame.Bear));
            var blockers = Put(game, 1, 2, i => Creature($"Guard {i}", "{W}", 1, 3, "Human"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That((integrant.HasKeyword(Keyword.Menace), bear.HasKeyword(Keyword.Menace)), Is.EqualTo((true, false)));
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(integrant.InstanceId, At(1))));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(blockers[0].InstanceId, integrant.InstanceId))), Is.Not.Null);
            game.Submit(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, integrant.InstanceId)).ToArray()));
            Finish(game);
            Assert.That(blockers.Select(b => (b.Power, b.Toughness)), Is.EqualTo(new[] { (0, 2), (0, 2) }));
        }

        [Test]
        public void ProctorOfPotentialComesBackOnce()
        {
            var game = Start(2);
            var proctor = game.Put(0, Real("Proctor of Potential"), ZoneType.Graveyard);
            game.GiveMana(0, "WU");
            Assert.That(CanUse(game, 0, proctor, "finality"), Is.False);
            game.Resolve(0, Card("Look", "{G}", "Sorcery", "Scry 1."), "G");
            Finish(game);
            game.GiveMana(0, "WU");
            game.Use(0, proctor, "finality");
            game.PassAround();
            Assert.That((proctor.Zone, proctor.GetCounters("finality"), game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, 1, 1)));
            Finish(game);
            game.Resolve(0, Murder, "B", On(proctor));
            Assert.That(proctor.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void LeonardoCallsSmallCreaturesBack()
        {
            var game = Start(2);
            var leonardo = game.Put(0, Real("Leonardo, Sewer Samurai"));
            var thin = game.Put(0, Creature("Thin", "{B}", 5, 1, "Rat", "Flash"), ZoneType.Graveyard);
            var (weak, bear, spell) = (game.Put(0, Creature("Weak", "{B}", 0, 5, "Wall"), ZoneType.Graveyard), game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Growth, ZoneType.Graveyard));
            Rich(game, 0);
            Assert.That(new[] { thin, weak, bear, spell }.Select(c => CanPlay(game, 0, c)), Is.EqualTo(new[] { true, true, false, false }));
            game.Submit(new CastSpell(0, weak.InstanceId));
            game.PassAround();
            Assert.That((weak.Zone, weak.GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Main(1);
            game.Submit(new PassPriority(1));
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, thin), Is.False, "only during your turn");
            Assert.That(leonardo.HasKeyword(Keyword.DoubleStrike), Is.True);
        }

        [Test]
        public void GraspingTentaclesTakesAnyArtifactCard()
        {
            var game = Start(3);
            var (old, other) = (game.Put(1, Card("Relic", "{9}", "Artifact"), ZoneType.Graveyard), game.Put(2, Rock, ZoneType.Graveyard));
            game.Resolve(0, Real("Grasping Tentacles"), "CUB", At(1));
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(9));
            Assert.That(game.Options.Any(o => o.Contains("Rock")), Is.False);
            game.Choose(0);
            game.ResolveStack();
            Assert.That((old.Zone, old.ControllerId, old.OwnerId, other.Zone), Is.EqualTo((ZoneType.Battlefield, 0, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void OmnipresenceLooksAtYourCreatures()
        {
            var game = Start(2);
            game.Put(0, Real("Omnipresence"));
            Put(game, 0, 2, _ => TestGame.Bear);
            var (small, large, sorcery) = (game.Put(0, Nothing("{1}{R}"), ZoneType.Hand), game.Put(0, Nothing("{1}{R}{R}"), ZoneType.Hand), game.Put(0, Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand));
            Assert.That((CanPlay(game, 0, small), CanPlay(game, 0, large), CanPlay(game, 0, sorcery)), Is.EqualTo((true, false, true)));
            game.Submit(new CastSpell(0, small.InstanceId));
            game.PassAround();
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, sorcery.InstanceId, targets: new[] { At(1) }, x: 1)), Is.Not.Null);
            var inGrave = game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie"), ZoneType.Graveyard);
            Assert.That(CanPlay(game, 0, inGrave), Is.False, "from your hand");
            game.Main(1);
            game.Submit(new PassPriority(1));
            Assert.That(CanPlay(game, 0, sorcery), Is.False, "at the normal time");
        }

        [Test]
        public void DrBeverlyCrusherDoublesWhatLifeSetsOff()
        {
            var game = Start(2);
            var crusher = game.Put(0, Real("Dr. Beverly Crusher"));
            game.Put(0, Creature("Bishop", "{W}", 1, 1, "Cleric", "Whenever you gain life, each opponent loses 1 life.\nWhenever another creature enters, each opponent loses 5 life."));
            game.Cast(0, Growth, "G");
            Finish(game);
            Assert.That((Counters(crusher), game.Player(1).Life), Is.EqualTo((2, 38)));
            game.Cast(0, Elf(), "G");
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(33), "nothing else is doubled");
            Put(game, 0, 2, i => Creature($"Angel {i}", "{W}", 1, 1, "Angel", "Lifelink")).ForEach(c => c.SummoningSickness = false);
            game.Attack(game.State.Players[0].Battlefield.Where(c => c.Name.StartsWith("Angel")).Select(c => (c, At(1))).ToArray());
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game);
            Assert.That(Counters(crusher), Is.EqualTo(6), "each creature with lifelink is an event of its own");
        }

        [Test]
        public void EkthiGivesEveryEquipmentALivingWeapon()
        {
            var game = Start(2);
            game.Put(0, Real("Ekthi, Contaminator Priest"));
            var sword = game.Resolve(0, Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+2.\nEquip {5}"), "C");
            game.ResolveStack();
            var germ = game.Named(0, "Phyrexian Germ").Single();
            Assert.That((sword.AttachedToId, germ.Power, germ.Toughness), Is.EqualTo(((int?)germ.InstanceId, 3, 3)));
            game.Resolve(0, Rock, "CC");
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void CruelCalculationsCountsMilledCards()
        {
            var game = Start(2);
            game.Put(1, Growth, ZoneType.Graveyard);
            game.Resolve(0, Card("Mill", "{U}", "Sorcery", "Target player mills three cards."), "U", At(1));
            game.Resolve(0, Murder, "B", On(game.Put(1, TestGame.Bear)));
            game.Resolve(0, Real("Cruel Calculations"), "CCU", At(1));
            Assert.That(Hand(game, 0), Is.EqualTo(3), "only what came from the library in this turn");
        }

        [Test]
        public void DanithaDrawsOnceEachTurn()
        {
            var game = Start(2);
            game.Put(0, Real("Danitha, Sword of Hope"));
            var (mine, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            var grow = Card("Grow", "{G}", "Instant", "Target creature gets +1/+1 until end of turn.");
            game.Cast(0, grow, "G", On(theirs));
            game.ResolveStack();
            Assert.That(Hand(game, 0), Is.Zero);
            game.Cast(0, grow, "G", On(mine));
            game.ResolveStack();
            game.Cast(0, Card("Sword", "{1}", "Artifact — Equipment", "Equip {5}"), "C");
            game.ResolveStack();
            Assert.That(Hand(game, 0), Is.EqualTo(1));
            game.Main(1).Main(0);
            var before = Hand(game, 0);
            game.Cast(0, Card("Sword", "{1}", "Artifact — Equipment", "Equip {5}"), "C");
            game.ResolveStack();
            Assert.That(Hand(game, 0) - before, Is.EqualTo(1));
        }

        [Test]
        public void MsMarvelGrowsWithYourHand()
        {
            var game = Start(2);
            var marvel = game.Put(0, Real("Ms. Marvel, Kamala Khan"));
            Put(game, 0, 3, _ => Growth, ZoneType.Hand);
            game.Cast(0, Card("Grow", "{G}", "Instant", "Target creature gets +1/+1 until end of turn."), "G", On(marvel));
            game.PassAround();
            Assert.That((marvel.Power, marvel.Toughness), Is.EqualTo((4, 4)));
            game.ResolveStack();
            Assert.That((marvel.Power, marvel.Toughness), Is.EqualTo((5, 5)));
            game.Put(0, Growth, ZoneType.Hand);
            Assert.That(marvel.Power, Is.EqualTo(6));
            game.Main(1);
            Assert.That(marvel.Power, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DawnhandEulogistRemembersElves(bool withElf)
        {
            var game = Start(3);
            Stack(game, 0, withElf ? Card("Song", "{G}", "Kindred Sorcery — Elf", "You gain 1 life.") : Growth);
            game.Resolve(0, Real("Dawnhand Eulogist"), "CCCB");
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, string.Join(" ", Lives(game))), Is.EqualTo((3, withElf ? "42 38 38" : "40 40 40")));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AncestralCommunionIsCopiedNextToYourCommander(bool withCommander)
        {
            var game = Start(2);
            if (withCommander) game.Put(0, Creature("Chief", "{G}", 1, 1, "Elf"), isCommander: true);
            var (bear, land, bolt) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Land(), ZoneType.Graveyard), game.Put(0, Bolt, ZoneType.Graveyard));
            var spell = game.Put(0, Real("Ancestral Communion"), ZoneType.Hand);
            game.GiveMana(0, "CG");
            Assert.That(FindError(game, 0, spell, null, On(bolt)), Is.Not.Null);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            if (withCommander) game.Say("Meadow");
            game.ResolveStack();
            Assert.That((bear.Zone, land.Zone), Is.EqualTo((ZoneType.Hand, withCommander ? ZoneType.Hand : ZoneType.Graveyard)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BebopAndRocksteadyBreakThings(bool discards)
        {
            var game = Start(2);
            var pair = game.Put(0, Real("Bebop & Rocksteady"));
            var (rock, growth) = (game.Put(0, Rock), game.Put(0, Growth, ZoneType.Hand));
            var ogre = game.Put(1, Creature("Ogre", "{R}", 3, 3, "Ogre"));
            game.Attack((pair, At(1)));
            game.PassAround();
            game.Choose(discards ? 0 : 1);
            if (game.State.PendingChoice != null) game.Say(discards ? "Growth" : "Sacrifice Rock");
            Assert.That((growth.Zone, rock.Zone), Is.EqualTo((discards ? ZoneType.Graveyard : ZoneType.Hand, discards ? ZoneType.Battlefield : ZoneType.Graveyard)));
            game.Main(1);
            Effects(game).SetTapped(pair.InstanceId, false);
            game.Fight(ogre, At(0), pair);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "also when they block");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DragonflySwarmLeavesALesson(bool hasLesson)
        {
            var game = Start(2);
            var swarm = game.Put(0, Real("Dragonfly Swarm"));
            foreach (var card in new[] { TestGame.Bear, Land(), Growth, Rock }) game.Put(0, card, ZoneType.Graveyard);
            if (hasLesson) game.Put(0, Lesson, ZoneType.Graveyard);
            Assert.That((swarm.Power, swarm.Toughness), Is.EqualTo((hasLesson ? 3 : 2, 3)));
            game.Resolve(0, Bolt, "R", On(swarm));
            game.ResolveStack();
            Assert.That((swarm.Zone, Hand(game, 0)), Is.EqualTo((ZoneType.Graveyard, hasLesson ? 1 : 0)));
        }

        [Test]
        public void UugguuSplitsOozes()
        {
            var game = Start(2);
            game.Put(0, Real("Uugguu, the Omniplasm"));
            var slime = game.Put(0, Card("Slime King", "{G}", "Legendary Creature — Ooze", "Trample"));
            Add(game, slime, CounterType.PlusOnePlusOne, 2);
            game.Resolve(0, Murder, "B", On(slime));
            game.ResolveStack();
            var tokens = game.Named(0, "Slime King");
            Assert.That(tokens.Select(t => (t.IsToken, t.Power, t.Toughness, t.Effective.HasType("Legendary"), t.HasKeyword(Keyword.Trample))), Is.EqualTo(new[] { (true, 2, 2, false, true), (true, 2, 2, false, true) }));
            game.Resolve(0, Murder, "B", On(tokens[0]));
            Assert.That(game.State.Stack, Is.Empty, "a nontoken creature");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void WanShiTongFillsLibraries(bool onTop)
        {
            var game = Start(3);
            var bear = game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Wan Shi Tong, All-Knowing"), "CCCUU");
            game.PassAround();
            game.Choose(ChoiceType.Target, "Bear");
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "the owner decides");
            game.Choose(onTop ? 0 : 1);
            Assert.That(game.Player(1).Library.ToList().IndexOf(bear), Is.EqualTo(onTop ? 1 : game.Player(1).Library.Count - 1));
            game.ResolveStack();
            var spirits = game.Named(0, "Spirit");
            Assert.That((spirits.Count, spirits[0].Power, spirits[0].Effective.Colors.Count), Is.EqualTo((2, 1, 0)));
            game.Cast(0, Card("Look", "{G}", "Sorcery", "Scry 2."), "G");
            Finish(game);
            game.Cast(0, Card("Seek", "{G}", "Sorcery", "Search your library for a creature card, reveal it, put it into your hand, then shuffle."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(2), "nothing came from anywhere else");
            game.Cast(0, Card("Flood", "{G}", "Sorcery", "Each player shuffles their graveyard into their library."), "G");
            Finish(game);
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(4), "once for all of them");
            spirits[0].SummoningSickness = false;
            var (guard, ghost) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ghost", "{W}", 1, 1, "Spirit")));
            game.Attack((spirits[0], At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(new[] { guard, ghost }.Select(b => ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(b.InstanceId, spirits[0].InstanceId))) == null), Is.EqualTo(new[] { false, true }));
        }

        [TestCase("{3}{R}", null, "CCCR", 0)]
        [TestCase("{3}{R}", "Overload", "R", 1)]
        public void UnravelCountsTheManaThatWasSpent(string cost, string option, string mana, int cards)
        {
            var game = Start(2);
            var other = game.Put(1, Card("Trick", cost, "Instant", "Tap target creature.\nOverload {R}"), ZoneType.Hand);
            game.Put(0, TestGame.Bear);
            game.GiveMana(1, mana);
            game.Submit(new PassPriority(0));
            game.Submit(new CastSpell(1, other.InstanceId, option: option, targets: option == null ? new[] { On(game.Named(0, "Bear").Single()) } : null));
            game.Submit(new PassPriority(1));
            game.Resolve(0, Real("Unravel"), "CUU", On(other));
            Assert.That((other.Zone, Hand(game, 0)), Is.EqualTo((ZoneType.Graveyard, cards)));
        }

        [Test]
        public void FatefulTempestLetsEverybodyVote()
        {
            var game = Start(3);
            Stack(game, 0, Nothing("{2}{R}"), Nothing("{X}{R}"), Land());
            var third = game.Player(0).Library[2];
            game.Resolve(0, Real("Fateful Tempest"), "CCR");
            foreach (var (player, vote) in new[] { (0, "ast"), (1, "ast"), (2, "resent") })
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(player));
                game.Say(vote);
            }
            game.ResolveStack();
            Assert.That((string.Join(" ", Lives(game)), third.Zone, game.Player(0).Graveyard.Count), Is.EqualTo(("40 36 36", ZoneType.Exile, 3)), "three and one, and X is 0");
            Assert.That(CanPlay(game, 0, third), Is.True);
            game.Main(1).Main(0);
            Assert.That(CanPlay(game, 0, third), Is.True, "until the end of your next turn");
            game.Main(1).Main(0);
            Assert.That(CanPlay(game, 0, third), Is.False);
        }

        [Test]
        public void BlossombindStopsCountersAndUntapping()
        {
            var game = Start(2);
            var ogre = game.Put(1, Creature("Ogre", "{R}", 3, 3, "Ogre"));
            Add(game, ogre, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Real("Blossombind"), "CU", On(ogre));
            game.ResolveStack();
            Add(game, ogre, CounterType.PlusOnePlusOne, 2);
            Assert.That((ogre.IsTapped, Counters(ogre)), Is.EqualTo((true, 1)), "what was there stays");
            game.Resolve(0, Card("Rot", "{B}", "Instant", "Target player gains 1 life.\nInfect"), "B", At(0));
            var snake = game.Put(0, Creature("Snake", "{G}", 2, 2, "Snake", "Infect, lifelink"));
            game.Resolve(0, Card("Bite", "{G}", "Sorcery", "Target creature you control deals damage equal to its power to target creature an opponent controls."), "G", On(snake), On(ogre));
            Assert.That((ogre.GetCounters(CounterType.MinusOneMinusOne), ogre.DamageMarked, game.Player(0).Life), Is.EqualTo((0, 0, 43)));
            game.Main(1);
            Assert.That(ogre.IsTapped, Is.True);
        }

        [Test]
        public void RoadsGoEverEverOnBringsPlains()
        {
            var game = Start(2);
            var plains = Stack(game, 0, MockDecks.BasicLand('W'), MockDecks.BasicLand('W'), MockDecks.BasicLand('W'));
            var saga = game.Resolve(0, Real("Roads Go Ever, Ever On"), "CW");
            game.PassAround();
            for (var i = 0; i < 3 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((plains.Count(c => c.Zone == ZoneType.Exile), game.Player(0).Life), Is.EqualTo((2, 42)));
            for (var chapter = 2; chapter <= 3; chapter++)
            {
                game.Main(1).AdvanceTo(TurnStep.PrecombatMain, 0);
                Finish(game);
                Assert.That(plains.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(3 - chapter));
            }
            var bear = game.Put(0, TestGame.Bear);
            Put(game, 0, 3, _ => MockDecks.BasicLand('W'));
            game.Main(1).AdvanceTo(TurnStep.PrecombatMain, 0);
            Finish(game);
            Assert.That(saga.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((5, 5)));
        }
    }
}

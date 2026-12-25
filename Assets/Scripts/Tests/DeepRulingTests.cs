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
    /// <summary>The same as <see cref="FurtherRulingTests"/>, for more of the same cards.</summary>
    public sealed class DeepRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Artifact(int cost) => MockDecks.Card("Artifact " + cost, "{" + cost + "}", "Artifact");
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 60 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>What triggered by a direct change waits for the next time that somebody may act.</summary>
        private static void Settle(TestGame game)
        {
            game.Resolve(game.State.ActivePlayerId, Instant("You gain 1 life."), "G");
            AnswerAll(game);
        }

        // ---------------------------------------------------------------- Combat

        [TestCase(true)]
        [TestCase(false)]
        public void KarlachUntapsAttackersOnceEachTurn(bool isThere)
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            if (isThere) game.Put(0, Real("Karlach, Fury of Avernus"));
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That((bear.IsTapped, bear.HasKeyword(Keyword.FirstStrike)), Is.EqualTo((!isThere, isThere)));
            if (!isThere) return;
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((bear, At(1)));
            AnswerAll(game);
            Assert.That(bear.IsTapped, Is.True);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 36)));
        }

        [Test]
        public void ScourgeOfTheThroneLooksAgain()
        {
            var game = new TestGame().Main();
            var scourge = game.Put(0, Real("Scourge of the Throne"));
            Effects(game).ChangeLife(1, 5);
            game.Attack((scourge, At(1)));
            Effects(game).ChangeLife(1, -10);
            AnswerAll(game);
            Assert.That((scourge.IsTapped, Counters(scourge)), Is.EqualTo((true, 1)));
        }

        [Test]
        public void FullThrottleUntapsWhatAttackedBefore()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, Real("Full Throttle"), "RRCCCC");
            for (var i = 0; i < 2; i++)
            {
                game.AdvanceTo(TurnStep.DeclareAttackers);
                Assert.That((game.State.ActivePlayerId, bear.IsTapped), Is.EqualTo((0, false)));
                game.Attack((bear, At(1)));
                game.AdvanceTo(TurnStep.EndOfCombat);
            }
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 34)));
        }

        [Test]
        public void IroasPreventsAllDamageToAttackers()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Iroas, God of Victory"));
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.Resolve(0, Instant("This spell deals 5 damage to each creature."), "G");
            Assert.That((bear.Zone, bear.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, Instant("This spell deals 5 damage to each creature."), "G");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ApexAltisaurFightsAsLongAsItIsHurt()
        {
            var game = new TestGame().Main();
            var enemies = Enumerable.Range(1, 3).Select(i => game.Put(1, Creature(1, i))).ToList();
            game.Resolve(0, Real("Apex Altisaur"), "GGCCCCCCC");
            AnswerAll(game);
            Assert.That(enemies.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void HeroOfBladeholdHelpsHerSoldiersInTheRightOrder()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Hero of Bladehold"));
            game.Attack((hero, At(1)));
            if (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("create two")));
            AnswerAll(game);
            var strong = game.Named(0, "Soldier").Sum(c => c.Power);
            Assert.That(strong, Is.EqualTo(4).Or.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 3 - strong));
        }

        [Test]
        public void CrawlspaceIsOnlyAboutThePlayer()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Crawlspace"));
            var walker = game.Put(1, Planeswalker(9));
            var bears = Enumerable.Range(0, 4).Select(_ => game.Put(0, Bear)).ToList();
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, bears.Select(b => new AttackDeclaration(b.InstanceId, At(1))).ToArray())), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, bears.Select((b, i) => new AttackDeclaration(b.InstanceId, i < 2 ? At(1) : On(walker))).ToArray())), Is.Null);
        }

        [TestCase(0, 1)]
        [TestCase(3, 0)]
        public void KazuulMakesAnOgreThatCanBlock(int mana, int ogres)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Kazuul, Tyrant of the Cliffs"));
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            for (var i = 0; i < mana; i++) game.Put(1, Forest);
            game.Attack((one, At(0)), (two, At(2)));
            for (var i = 0; i < 5 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Say("Pay {3}"); else game.PassAround();
            }
            Assert.That((game.Named(0, "Ogre").Count, game.Player(1).Battlefield.Count(c => c.Effective.HasType("Land") && c.IsTapped)), Is.EqualTo((ogres, mana)));
        }

        [Test]
        public void BreenaRewardsTheAttacker()
        {
            var game = new TestGame().Main(1);
            var breena = game.Put(0, Real("Breena, the Demagogue"));
            var bear = game.Put(1, Bear);
            Effects(game).ChangeLife(2, 5);
            var cards = game.Player(1).Hand.Count;
            game.Attack((bear, At(2)));
            AnswerAll(game);
            Assert.That((game.Player(1).Hand.Count, Counters(breena)), Is.EqualTo((cards + 1, 2)));
            game.Main(2);
            var wolf = game.Put(2, Bear);
            game.Attack((wolf, At(1)));
            AnswerAll(game);
            Assert.That(Counters(breena), Is.EqualTo(2), "Player 1 has no more life than player 3.");
        }

        [Test]
        public void EmbercleaveNeverCostsLessThanItsColors()
        {
            var game = new TestGame().Main();
            var attackers = Enumerable.Range(0, 6).Select(_ => game.Put(0, Bear)).ToList();
            game.Attack(attackers.Select(c => (c, At(1))).ToArray());
            game.Resolve(0, Real("Embercleave"), "RR");
            AnswerAll(game);
            Assert.That(attackers.Count(c => c.Power == 3 && c.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Copies and tokens

        [Test]
        public void TwinflameExilesEveryTokenAlsoWhenThereAreMore()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Twinflame"), "RC", On(bear));
            Assert.That(game.Named(0, "Bear").Count(c => c.IsToken && c.HasKeyword(Keyword.Haste)), Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void KikiJikiSacrificesEveryTokenThatItMade()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("If one or more tokens would be created under your control, twice that many of those tokens are created instead."));
            var (kiki, bear) = (game.Put(0, Real("Kiki-Jiki, Mirror Breaker")), game.Put(0, Bear));
            game.Submit(new ActivateAbility(0, kiki.InstanceId, 0, new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Single(), Is.EqualTo(bear));
        }

        [Test]
        public void StridehangarAddsOneThopterForSeveralTokens()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Stridehangar Automaton"));
            game.Resolve(0, Sorcery("Create three Treasure tokens."), "G");
            game.Resolve(0, Sorcery("Create a 1/1 white Soldier creature token."), "G");
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Thopter").Select(c => c.Power).SingleOrDefault(), game.Named(0, "Soldier").Count), Is.EqualTo((3, 2, 1)));
        }

        [Test]
        public void HomunculusHordeCopiesItselfWhenItIsGone()
        {
            var game = new TestGame().Main();
            var horde = game.Put(0, Real("Homunculus Horde"));
            game.Cast(0, Sorcery("Draw a card."), "G");
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.Engine.MoveCard(horde, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(game.Named(0, "Homunculus Horde").Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void VaultbornTyrantComesBackOnceAsAnArtifact()
        {
            var game = new TestGame().Main();
            var tyrant = game.Put(0, Real("Vaultborn Tyrant"));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            var token = game.Named(0, "Vaultborn Tyrant").Single();
            Assert.That((token.IsToken, token.Effective.HasType("Artifact"), game.Player(0).Life, tyrant.Zone), Is.EqualTo((true, true, 43, ZoneType.Graveyard)));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            AnswerAll(game);
            Assert.That(game.Named(0, "Vaultborn Tyrant"), Is.Empty);
        }

        [Test]
        public void PhantasmalImageCanBeCopiedWithWhatItAdds()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            game.Cast(0, Real("Phantasmal Image"), "UC");
            game.PassAround();
            game.Choose(0);
            AnswerAll(game);
            var image = game.Named(0, "Bear").Single();
            Assert.That((image.Effective.HasType("Illusion"), image.Effective.HasType("Bear")), Is.EqualTo((true, true)));
            game.Resolve(0, Sorcery("For each creature you control, create a token that's a copy of that creature."), "G");
            var token = game.Named(0, "Bear").Single(c => c.IsToken);
            Assert.That((token.Effective.HasType("Illusion"), bear.Zone), Is.EqualTo((true, ZoneType.Battlefield)));
            game.Resolve(0, Sorcery("Untap target creature."), "G", On(token));
            AnswerAll(game);
            Assert.That(game.Named(0, "Bear").Single(), Is.EqualTo(image));
        }

        [Test]
        public void TwinningStaffAddsOneCopy()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Twinning Staff"));
            game.Cast(0, Instant("You gain 1 life."), "G");
            game.Resolve(0, Instant("Copy target instant or sorcery spell. You may choose new targets for the copy."), "G", On(game.State.GetCard(game.State.Stack.Last().SourceCardId)));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void EchoesOfEternityIsAboutColorlessThings()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Echoes of Eternity"));
            game.Resolve(0, RealCards.Card("Golem", "{3}", "Artifact Creature — Golem", "When this creature enters, you gain 1 life.", "3", "3"), "CCC");
            AnswerAll(game);
            Assert.That((game.Named(0, "Golem").Count, game.Player(0).Life), Is.EqualTo((2, 44)), "A copy of the spell becomes a token, and each of both triggers twice.");
            game.Resolve(0, RealCards.Card("Elf", "{G}", "Creature — Elf", "When this creature enters, you gain 1 life.", "1", "1"), "G");
            AnswerAll(game);
            Assert.That((game.Named(0, "Elf").Count, game.Player(0).Life), Is.EqualTo((1, 45)));
        }

        [Test]
        public void TheScarabGodMakesAZombieThatKeepsItsAbilities()
        {
            var game = new TestGame().Main();
            var god = game.Put(0, Real("The Scarab God"));
            var elf = game.Put(1, RealCards.Card("Old Elf", "{G}", "Creature — Elf Druid", "When this creature enters, you gain 3 life.", "1", "1"), ZoneType.Graveyard);
            game.GiveMana(0, "UBCC");
            game.Submit(new ActivateAbility(0, god.InstanceId, 0, new[] { On(elf) }));
            game.ResolveStack();
            var token = game.Named(0, "Old Elf").Single();
            Assert.That((token.Power, token.Effective.HasType("Zombie"), token.Effective.HasType("Elf"), string.Join("", token.Effective.Colors), game.Player(0).Life, elf.Zone),
                Is.EqualTo((4, true, false, "B", 43, ZoneType.Exile)));
        }

        [Test]
        public void TheScarabGodStaysWhereItWentAfterItDied()
        {
            var game = new TestGame().Main();
            var god = game.Put(0, Real("The Scarab God"));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            game.Engine.MoveCard(god, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(god.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void MirageMirrorBecomesUnattachedAgain()
        {
            var game = new TestGame().Main();
            var mirror = game.Put(0, Real("Mirage Mirror"));
            var (sword, bear) = (game.Put(1, Equipment("Equipped creature gets +3/+0.\nEquip {1}")), game.Put(0, Bear));
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, mirror.InstanceId, 0, new[] { On(sword) }));
            game.ResolveStack();
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, mirror.InstanceId, 0, new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(5));
            game.Main(1);
            Assert.That((mirror.Name, mirror.AttachedToId == null, bear.Power), Is.EqualTo(("Mirage Mirror", true, 2)));
        }

        [Test]
        public void MarvinHasNoAbilitiesOfItsNamesake()
        {
            var game = new TestGame().Main();
            var marvin = game.Put(0, Real("Marvin, Murderous Mimic"));
            var source = game.Put(0, Creature(1, 1, "Sacrifice this creature: You gain 1 life."));
            Assert.That(marvin.Effective.Activated.Count, Is.EqualTo(1));
            game.Submit(new ActivateAbility(0, marvin.InstanceId));
            Assert.That((marvin.Zone, source.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- The stack

        [Test]
        public void CommandeerKeepsTheOwnerOfTheCard()
        {
            var game = new TestGame().Main(1);
            game.PassAround();
            game.Main(1);
            var artifact = game.Put(1, Artifact(2), ZoneType.Hand);
            game.GiveMana(1, "CC");
            game.Submit(new CastSpell(1, artifact.InstanceId));
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "UUCCCCC");
            var commandeer = game.Put(0, Real("Commandeer"), ZoneType.Hand);
            game.Submit(new CastSpell(0, commandeer.InstanceId, targets: new[] { On(artifact) }));
            if (game.State.PendingChoice != null) game.Choose(0);
            AnswerAll(game);
            Assert.That((artifact.Zone, artifact.ControllerId, artifact.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void RingsOfBrighthearthAreNotThereWhenTheyWereSacrificed()
        {
            var game = new TestGame().Main();
            var rings = game.Put(0, Real("Rings of Brighthearth"));
            var altar = game.Put(0, Enchantment("Sacrifice an artifact: You gain 1 life."));
            var other = game.Put(0, Artifact(1));
            game.GiveMana(0, "CCCC");
            game.Submit(new ActivateAbility(0, altar.InstanceId));
            game.Say("Artifact 1");
            game.ResolveStack("Pay {2}");
            Assert.That((game.Player(0).Life, other.Zone), Is.EqualTo((42, ZoneType.Graveyard)));
            game.Submit(new ActivateAbility(0, altar.InstanceId));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, rings.Zone), Is.EqualTo((43, ZoneType.Graveyard)));
        }

        [Test]
        public void LithoformEngineCopiesAPermanentSpell()
        {
            var game = new TestGame().Main();
            var engine = game.Put(0, Real("Lithoform Engine"));
            var hero = game.Cast(0, Bear, "GG");
            game.GiveMana(0, "CCCC");
            game.Submit(new ActivateAbility(0, engine.InstanceId, 2, new[] { On(hero) }));
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Select(c => c.IsToken), Is.EquivalentTo(new[] { true, false }));
        }

        [Test]
        public void TeferiLeavesOpponentsOnlyTheirMainPhase()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Teferi, Time Raveler"));
            game.GiveMana(1, "GG");
            var spell = game.Put(1, Instant("Draw a card."), ZoneType.Hand);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, spell.InstanceId)), Is.Null);
            game.Cast(1, Instant("You gain 1 life."), "G");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, spell.InstanceId)), Is.Not.Null, "The stack is not empty.");
        }

        [Test]
        public void AsForetoldFreesOneSpellEachTurn()
        {
            var game = new TestGame().Main();
            var foretold = game.Put(0, Real("As Foretold"));
            Effects(game).AddCounters(foretold.InstanceId, "time", 2);
            var spells = Enumerable.Range(1, 3).Select(i => game.Put(0, Artifact(i), ZoneType.Hand)).ToList();
            Assert.That(spells.Select(c => ActionRules.GetError(game.State, new CastSpell(0, c.InstanceId)) == null), Is.EqualTo(new[] { true, true, false }));
            game.Submit(new CastSpell(0, spells[1].InstanceId));
            AnswerAll(game);
            Assert.That((spells[1].Zone, ActionRules.GetError(game.State, new CastSpell(0, spells[0].InstanceId)) == null), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [TestCase(0, "GCCC")]
        [TestCase(1, "G")]
        public void DefenseGridSparesTheTurnOfTheController(int active, string mana)
        {
            var game = new TestGame().Main(active);
            game.Put(0, Real("Defense Grid"));
            if (active == 0) game.Pass();
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
            var spell = game.Put(1, Instant("Draw a card."), ZoneType.Hand);
            game.GiveMana(1, mana.Substring(1) + "G");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(1, spell.InstanceId)), Is.Null);
            game.Submit(new CastSpell(1, spell.InstanceId));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void TheEternalWandererReturnsInTheTurnOfTheOwner()
        {
            var game = new TestGame().Main();
            var (wanderer, bear) = (game.Put(0, Real("The Eternal Wanderer")), game.Put(2, Bear));
            game.Use(0, wanderer, "Exile up to one", On(bear));
            game.ResolveStack();
            game.Engine.MoveCard(wanderer, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep, 2);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        // ---------------------------------------------------------------- Cards

        [Test]
        public void ScrollRackTakesAsManyAsThereAre()
        {
            var game = new TestGame().Main();
            var rack = game.Put(0, Real("Scroll Rack"));
            while (game.Player(0).Library.Count > 1) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
            var last = game.Player(0).Library[0];
            while (game.Player(0).Hand.Count > 3) game.Engine.MoveCard(game.Player(0).Hand[0], ZoneType.Exile);
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, rack.InstanceId));
            AnswerAll(game);
            Assert.That((game.Player(0).HasLost, last.Zone, game.Player(0).Hand.Count, game.Player(0).Library.Count), Is.EqualTo((false, ZoneType.Hand, 1, 3)));
        }

        [Test]
        public void GenesisWavePutsEverythingThereTogether()
        {
            var game = new TestGame().Main();
            game.PutOnTop(0, Artifact(3));
            game.PutOnTop(0, Forest);
            game.PutOnTop(0, Creature(1, 1, "Whenever another permanent you control enters, you gain 1 life."));
            game.GiveMana(0, "GGGCCC");
            var wave = game.Put(0, Real("Genesis Wave"), ZoneType.Hand);
            game.Submit(new CastSpell(0, wave.InstanceId, x: 3));
            AnswerAll(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(0).Life), Is.EqualTo((3, 42)));
        }

        [Test]
        public void GiftsUngivenForTwoCardsPutsBothIntoTheGraveyard()
        {
            var game = new TestGame().Main();
            var (one, two) = (game.PutOnTop(0, Bear), game.PutOnTop(0, Artifact(3)));
            game.Cast(0, Real("Gifts Ungiven"), "UCCC", At(1));
            game.PassAround();
            game.Say("Bear", "Artifact 3");
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(game.Options.Count - 1);
            Assert.That((one.Zone, two.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void DarkDealGivesNothingForOneCard()
        {
            var game = new TestGame().Main();
            while (game.Player(1).Hand.Count > 1) game.Engine.MoveCard(game.Player(1).Hand[0], ZoneType.Exile);
            game.Resolve(0, Real("Dark Deal"), "BCC");
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Graveyard.Count, game.Player(2).Hand.Count), Is.EqualTo((0, 1, 6)));
        }

        [Test]
        public void MagusOfTheWheelCanEndInADraw()
        {
            var game = new TestGame(2, librarySize: 14).Main(1);
            var magus = game.Put(0, Real("Magus of the Wheel"));
            game.Main(0);
            foreach (var player in new[] { 0, 1 }) while (game.Player(player).Library.Count > 3) game.Engine.MoveCard(game.Player(player).Library[0], ZoneType.Exile);
            game.GiveMana(0, "RC");
            game.Submit(new ActivateAbility(0, magus.InstanceId));
            game.PassAround();
            Assert.That((game.State.IsGameOver, game.State.WinnerId == null), Is.EqualTo((true, true)));
        }

        [Test]
        public void AbundanceSavesFromAnEmptyLibrary()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Abundance"));
            while (game.Player(0).Library.Count > 0) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
            game.Resolve(0, Sorcery("Draw two cards."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).HasLost, Is.False);
        }

        [Test]
        public void TergridTakesWhatWasSacrificedAndDiscarded()
        {
            var game = new TestGame().Main(1);
            game.Put(0, RealTwoFacedCards.Real("Tergrid, God of Fright"));
            var (bear, land) = (game.Put(1, Bear), game.Put(1, Forest, ZoneType.Hand));
            while (game.Player(1).Hand.Count > 1) game.Engine.MoveCard(game.Player(1).Hand[0], ZoneType.Exile);
            land = game.Player(1).Hand.Single();
            game.Resolve(1, Sorcery("Sacrifice a creature. Discard a card."), "G");
            for (var i = 0; i < 10 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.PassAround(); else game.Choose(0);
            }
            Assert.That((bear.ControllerId, bear.Zone, land.Zone), Is.EqualTo((0, ZoneType.Battlefield, land.Face.IsPermanent ? ZoneType.Battlefield : ZoneType.Graveyard)));
        }

        [Test]
        public void SneakAttackLosesACreatureThatCameBack()
        {
            var game = new TestGame().Main();
            var sneak = game.Put(0, Real("Sneak Attack"));
            var bear = game.Put(0, Bear, ZoneType.Hand);
            while (game.Player(0).Hand.Count > 1) game.Engine.MoveCard(game.Player(0).Hand.First(c => c != bear), ZoneType.Exile);
            game.GiveMana(0, "R");
            game.Submit(new ActivateAbility(0, sneak.InstanceId));
            AnswerAll(game);
            Assert.That(bear.HasKeyword(Keyword.Haste), Is.True);
            game.Resolve(0, Sorcery("Exile target creature, then return it to the battlefield under its owner's control."), "G", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void InsurrectionBorrowsEverything()
        {
            var game = new TestGame().Main();
            var bears = new[] { game.Put(1, Bear), game.Put(2, Bear) };
            foreach (var bear in bears) Effects(game).SetTapped(bear.InstanceId, true);
            game.Resolve(0, Real("Insurrection"), "RRRCCCCC");
            Assert.That(bears.All(c => c.ControllerId == 0 && !c.IsTapped && c.HasKeyword(Keyword.Haste)), Is.True);
            game.Main(1);
            Assert.That(bears.Select(c => c.ControllerId), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void HomewardPathGivesTokensToWhoeverMadeThem()
        {
            var game = new TestGame().Main();
            var path = game.Put(1, Real("Homeward Path"));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(bear));
            Assert.That(bear.ControllerId, Is.EqualTo(0));
            game.Main(1);
            game.Submit(new ActivateAbility(1, path.InstanceId));
            game.ResolveStack();
            Assert.That(bear.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void SavageVentmawKeepsItsManaForTheTurn()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Savage Ventmaw"));
            game.Attack((dragon, At(1)));
            game.ResolveStack();
            game.GiveMana(0, "U");
            game.Engine.MoveCard(dragon, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(0).ManaPool[ManaType.R], game.Player(0).ManaPool[ManaType.G], game.Player(0).ManaPool[ManaType.U]), Is.EqualTo((3, 3, 0)));
            game.Main(1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void EnduringCourageIsNoCreatureTheSecondTime()
        {
            var game = new TestGame().Main();
            var courage = game.Put(0, Real("Enduring Courage"));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((courage.Zone, courage.IsCreature, courage.Effective.HasType("Enchantment"), courage.Effective.HasType("Dog")), Is.EqualTo((ZoneType.Battlefield, false, true, false)));
            game.Resolve(0, Sorcery("Destroy target enchantment."), "G", On(courage));
            game.ResolveStack();
            Assert.That(courage.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SupernaturalStaminaWorksOnce()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Supernatural Stamina"), "B", On(bear));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.Power, bear.IsTapped), Is.EqualTo((ZoneType.Battlefield, 2, true)));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void SlipOutTheBackDoesNotTriggerLeaving()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(2, 2, "When this creature leaves the battlefield, you gain 5 life.\nWhen this creature enters, you gain 7 life."));
            game.Resolve(0, Real("Slip Out the Back"), "U", On(bear));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(0));
            game.Main(1);
            game.Main(0);
            Assert.That((game.Player(0).Battlefield.Count, Counters(bear), game.Player(0).Life), Is.EqualTo((1, 1, 40)));
        }

        // ---------------------------------------------------------------- What is always true

        [Test]
        public void CrystalBarricadeStopsOnlyOtherDamage()
        {
            var game = new TestGame().Main();
            var (wall, bear) = (game.Put(0, Real("Crystal Barricade")), game.Put(0, Bear));
            game.Resolve(0, Sorcery("This spell deals 4 damage to each creature."), "G");
            Assert.That((wall.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void AngelOfVitalityAddsOneForEachEvent()
        {
            var game = new TestGame().Main();
            var angel = game.Put(0, Real("Angel of Vitality"));
            Effects(game).ChangeLife(0, -20);
            Assert.That(angel.Power, Is.EqualTo(2));
            game.Resolve(0, Sorcery("You gain 4 life."), "G");
            Assert.That((game.Player(0).Life, angel.Power), Is.EqualTo((25, 4)));
        }

        [Test]
        public void ArwenGivesHerToughnessInCounters()
        {
            var game = new TestGame().Main();
            var arwen = game.Put(0, Real("Arwen, Weaver of Hope"));
            Effects(game).AddCounters(arwen.InstanceId, CounterType.PlusOnePlusOne, 2);
            var bear = game.Resolve(0, Bear, "GG");
            var second = game.Resolve(0, Creature(0, 0), "G");
            Assert.That((Counters(bear), second.Zone, Counters(second)), Is.EqualTo((3, ZoneType.Battlefield, 3)));
        }

        [Test]
        public void SepharasFriendsMayBeNew()
        {
            var game = new TestGame().Main();
            var birds = Enumerable.Range(0, 4).Select(_ => game.Put(0, Creature(1, 1, "Flying"))).ToList();
            game.GiveMana(0, "W");
            var sephara = game.Put(0, Real("Sephara, Sky's Blade"), ZoneType.Hand);
            game.Submit(new CastSpell(0, sephara.InstanceId));
            AnswerAll(game);
            Assert.That((sephara.Zone, birds.All(b => b.IsTapped && b.HasKeyword(Keyword.Indestructible)), sephara.HasKeyword(Keyword.Indestructible)), Is.EqualTo((ZoneType.Battlefield, true, false)));
        }

        [Test]
        public void ArchetypeOfImaginationStopsFlyingThatComesLater()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Archetype of Imagination"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Creature(1, 1, "Flying")));
            game.Resolve(0, Sorcery("Target creature gains flying until end of turn."), "G", On(theirs));
            Assert.That((mine.HasKeyword(Keyword.Flying), theirs.HasKeyword(Keyword.Flying)), Is.EqualTo((true, false)));
        }

        [Test]
        public void NissaMakesACreatureOfALandForGood()
        {
            var game = new TestGame().Main();
            var (nissa, land) = (game.Put(0, Real("Nissa, Who Shakes the World")), game.Put(0, Forest));
            game.Submit(new TapForMana(0, land.InstanceId));
            Assert.That(game.Player(0).ManaPool[ManaType.G], Is.EqualTo(2));
            game.Use(0, nissa, "Put three", On(land));
            game.ResolveStack();
            game.Main(1);
            Assert.That((land.IsCreature, land.Effective.HasType("Land"), land.Power, land.IsTapped, land.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true, 3, false, true)));
        }

        [Test]
        public void BaneOfProgressCountsOnlyWhatWasDestroyed()
        {
            var game = new TestGame().Main();
            game.Put(1, Artifact(1));
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.Put(2, RealCards.Card("Safe", "{1}", "Artifact", "Indestructible", null, null));
            var bane = game.Resolve(0, Real("Bane of Progress"), "GGCCCC");
            game.ResolveStack();
            Assert.That(Counters(bane), Is.EqualTo(2));
        }

        [Test]
        public void VengefulBloodwitchSeesEverythingThatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vengeful Bloodwitch"));
            for (var i = 0; i < 2; i++) game.Put(0, Bear);
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void IntruderAlarmKeepsCreaturesTappedUntilOneEnters()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Intruder Alarm"));
            var bear = game.Put(1, Bear);
            Effects(game).SetTapped(bear.InstanceId, true);
            game.Main(1);
            Assert.That(bear.IsTapped, Is.True);
            game.Resolve(1, Bear, "GG");
            game.ResolveStack();
            Assert.That(bear.IsTapped, Is.False);
        }

        [Test]
        public void ValakutExplorationBuriesWhatWasNotPlayed()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Valakut Exploration"));
            var exiled = game.PutOnTop(0, Artifact(9));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            Assert.That(exiled.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((exiled.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
        }

        [Test]
        public void OversoldCemeteryLooksAtTheUpkeep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Oversold Cemetery"));
            var bears = Enumerable.Range(0, 4).Select(_ => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Choose(0);
            game.Engine.MoveCard(bears.Last(), ZoneType.Exile);
            AnswerAll(game);
            Assert.That(bears.Count(c => c.Zone == ZoneType.Hand), Is.EqualTo(0), "There are only three creature cards when it resolves.");
        }

        [Test]
        public void FeldonGivesHasteAndTakesTheTokenBack()
        {
            var game = new TestGame().Main(3);
            var (feldon, bear) = (game.Put(0, Real("Feldon of the Third Path")), game.Put(0, Bear, ZoneType.Graveyard));
            game.Main(0);
            game.GiveMana(0, "RCC");
            game.Submit(new ActivateAbility(0, feldon.InstanceId, 0, new[] { On(bear) }));
            game.ResolveStack();
            var token = game.Named(0, "Bear").Single();
            Assert.That((token.Effective.HasType("Artifact"), token.HasKeyword(Keyword.Haste), bear.Zone), Is.EqualTo((true, true, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear"), Is.Empty);
        }

        [Test]
        public void TrainingLooksOnlyWhenItAttacks()
        {
            var game = new TestGame().Main();
            var (student, teacher) = (game.Put(0, Creature(1, 1, "Training")), game.Put(0, Creature(3, 3)));
            game.Attack((student, At(1)), (teacher, At(1)));
            game.Engine.MoveCard(teacher, ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That(Counters(student), Is.EqualTo(1));
        }
    }
}

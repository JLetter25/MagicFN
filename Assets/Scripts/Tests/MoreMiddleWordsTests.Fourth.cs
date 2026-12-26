using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The other cards from Mirror Shield to Kagha, Shadow Archdruid.
    public sealed partial class MoreMiddleWordsTests
    {
        // ---------------------------------------------------------------- Abilities that others have

        [Test]
        public void MirrorShieldDestroysDeathtouchers()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var shield = game.Put(0, Real("Mirror Shield"));
            game.GiveMana(0, "CC");
            game.Use(0, shield, "Equip", On(bear));
            game.ResolveStack();
            var viper = game.Put(1, MockDecks.Creature("Viper", "{G}", "Snake", 1, 1, "Deathtouch"));
            game.Fight(bear, At(1), viper);
            game.ResolveStack();
            Assert.That((viper.Zone, bear.Zone, bear.Toughness), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 4)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "it stays blocked");
        }

        [Test]
        public void NexosPaysForCostsWithX()
        {
            var game = Start();
            game.Put(0, Real("Nexos"));
            var forest = game.Put(0, TestGame.Forest);
            var hydra = game.Put(0, Real("Vastwood Hydra"), ZoneType.Hand);
            var rock = game.Put(0, Rock, ZoneType.Hand);
            TakeMana(game, 0, forest, isLast: true);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(FindError(game, 0, rock), Is.Not.Null);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            Finish(game);
            Assert.That(Counters(hydra), Is.EqualTo(2));
        }

        [Test]
        public void VastwoodHydraLeavesItsCounters()
        {
            var game = Start();
            var hydra = game.Put(0, Real("Vastwood Hydra"), ZoneType.Hand);
            var heir = game.Put(0, Creature("Heir", "{G}", 1, 1));
            game.GiveMana(0, "GGCCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 3));
            game.ResolveStack();
            game.Resolve(0, Doom, "B", On(hydra));
            Finish(game);
            Assert.That(Counters(heir), Is.EqualTo(3));
        }

        [Test]
        public void TaleOfKataraAndTophCountsTheFirstTap()
        {
            var game = Start();
            game.Put(0, Real("Tale of Katara and Toph"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            void Tap()
            {
                Effects(game).SetTapped(bear.InstanceId, true);
                game.Resolve(0, Healing, "W");
                Finish(game);
                Effects(game).SetTapped(bear.InstanceId, false);
            }
            Tap();
            Tap();
            Assert.That(Counters(bear), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Effects(game).SetTapped(bear.InstanceId, true);
            game.Pass();
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(1), "only during your turns");
        }

        [Test]
        public void ReefWormGrowsWithEveryDeath()
        {
            var game = Start();
            var worm = game.Put(0, Real("Reef Worm"));
            foreach (var (size, type) in new[] { (3, "Fish"), (6, "Whale"), (9, "Kraken") })
            {
                game.Resolve(0, Doom, "B", On(worm));
                game.ResolveStack();
                worm = game.Player(0).Battlefield.Single(c => c.IsToken);
                Assert.That((worm.Power, worm.Toughness, worm.Effective.HasType(type)), Is.EqualTo((size, size, true)));
            }
            game.Resolve(0, Doom, "B", On(worm));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Any(c => c.IsToken), Is.False);
        }

        // ---------------------------------------------------------------- Copies

        [Test]
        public void OrvarCopiesWhatYouAimAt()
        {
            var game = Start();
            var orvar = game.Put(0, Real("Orvar, the All-Form"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 5));
            game.Cast(0, MockDecks.Card("Touch", "{G}", "Instant", "Target creature gets +1/+1 until end of turn."), "G", On(orvar));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "not for Orvar itself");
            game.ResolveStack();
            game.Cast(0, Bolt, "R", On(bear));
            Finish(game);
            Assert.That(game.Named(0, "Grizzly").Count, Is.EqualTo(2));
        }

        [Test]
        public void OrvarInTheHandAnswersDiscards()
        {
            var game = Start();
            var orvar = game.Put(1, Real("Orvar, the All-Form"), ZoneType.Hand);
            game.Put(0, Creature("Grizzly", "{G}", 2, 5));
            game.Resolve(0, MockDecks.Card("Mind Rot", "{B}", "Sorcery", "Target player discards two cards."), "B", At(1));
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.Contains("Grizzly"))));
            }
            Assert.That((orvar.Zone, game.Named(1, "Grizzly").Count), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [TestCase(5, false)]
        [TestCase(6, true)]
        public void ScouringSwarmNeedsSevenLands(int buried, bool isCopy)
        {
            var game = Start();
            var swarm = game.Put(0, Real("Scouring Swarm"));
            Add(game, swarm, CounterType.PlusOnePlusOne, 1);
            for (var i = 0; i < buried; i++) game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var land = game.Put(0, TestGame.Forest);
            Effects(game).Sacrifice(new[] { land.InstanceId });
            game.Pass();
            Finish(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name == "Scouring Swarm", token.IsTapped, token.Power, token.HasKeyword(Keyword.Flying)), Is.EqualTo((isCopy, true, 1, true)));
        }

        [Test]
        public void GruffTripletsComeAsThree()
        {
            var game = Start();
            var first = game.Resolve(0, Real("Gruff Triplets"), "CCCGGG");
            game.ResolveStack();
            Assert.That(game.Named(0, "Gruff Triplets").Count, Is.EqualTo(3));
            Add(game, first, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Doom, "B", On(first));
            game.ResolveStack();
            Assert.That(game.Named(0, "Gruff Triplets").Select(c => c.Power), Is.EqualTo(new[] { 7, 7 }));
        }

        [Test]
        public void ProgenitorMimicMakesOnlyTokensThatStopThere()
        {
            var game = Start();
            game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, Real("Progenitor Mimic"), "CCCCGU");
            Finish(game);
            Assert.That(game.Named(0, "Grizzly").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Grizzly").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Named(0, "Grizzly").Count, Is.EqualTo(3), "the token does not multiply itself");
        }

        [Test]
        public void NarsetCastsACopyFromAGraveyard()
        {
            var game = Start();
            var narset = game.Put(0, Real("Narset, Enlightened Exile"));
            var spell = game.Put(1, MockDecks.Card("Gift", "{1}{W}", "Sorcery", "You gain 5 life."), ZoneType.Graveyard);
            var large = game.Put(1, MockDecks.Card("Large", "{2}{W}", "Sorcery", "You gain 9 life."), ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(narset.InstanceId, At(1))));
            Finish(game);
            Assert.That((spell.Zone, large.Zone, game.Player(0).Life, narset.Power), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 45, 4)));
        }

        [Test]
        public void ChainLightningCanComeBack()
        {
            var game = Start();
            game.Resolve(0, Real("Chain Lightning"), "R", At(1));
            Assert.That(game.State.PendingChoice, Is.Null, "nobody can pay");
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 9));
            game.GiveMana(1, "RR");
            game.Resolve(0, Real("Chain Lightning"), "R", On(bear));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Choose(0);
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice == null) { game.Pass(); continue; }
                var index = game.Options.FindIndex(o => o.Contains("Player 1") || o.Contains("P0"));
                game.Choose(index < 0 ? 0 : index);
            }
            Assert.That((game.Player(1).Life, bear.DamageMarked, game.Player(0).Life), Is.EqualTo((37, 3, 37)));
        }

        // ---------------------------------------------------------------- Combat

        [Test]
        public void ArcbondSpreadsTheDamage()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var other = game.Put(1, Creature("Other", "{G}", 2, 9));
            game.Resolve(0, Real("Arcbond"), "CCR", On(bear));
            game.Resolve(0, Bolt, "R", On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, other.DamageMarked), Is.EqualTo((ZoneType.Graveyard, 3)));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 37, 37, 37, 37 }));
        }

        [Test]
        public void RampantFrogantuaGrowsWithEveryLoss()
        {
            var game = Start();
            var frog = game.Put(0, Real("Rampant Frogantua"));
            game.Submit(new Concede(3));
            Assert.That(frog.Power, Is.EqualTo(13));
            game.Fight(frog, At(1));
            var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
            while (game.State.PendingChoice == null) game.Pass();
            game.Choose(0);
            for (var i = 0; i < 4; i++) game.Choose(0);
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(13));
            Finish(game);
            var found = game.Player(0).Battlefield.Where(c => c.Effective.HasType("Land")).ToList();
            Assert.That(found.Count - lands, Is.Positive);
            Assert.That(found.All(c => c.IsTapped), Is.True);
        }

        [Test]
        public void NajeelaRecruitsForEveryWarrior()
        {
            var game = Start();
            var najeela = game.Put(0, Real("Najeela, the Blade-Blossom"));
            game.GiveMana(0, "WUBRG");
            game.Pass();
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(najeela.InstanceId, At(1))));
            Finish(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.IsTapped, game.State.Combat.Attackers.Count), Is.EqualTo((true, 2)));
            game.GiveMana(0, "WUBRG");
            game.Use(0, najeela, "Untap all attacking creatures");
            game.ResolveStack();
            Assert.That((najeela.IsTapped, token.IsTapped, token.HasKeyword(Keyword.Lifelink)), Is.EqualTo((false, false, true)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
        }

        [Test]
        public void NajeelaRecruitsForOtherPlayersToo()
        {
            var game = Start();
            game.Put(0, Real("Najeela, the Blade-Blossom"));
            var theirs = game.Put(1, Creature("Theirs", "{R}", 1, 1, "Warrior"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((theirs, At(2)));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            Finish(game);
            Assert.That(game.Player(1).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void PactWeaponKeepsYouAlive()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var weapon = game.Put(0, Real("Pact Weapon"));
            game.Put(0, Bolt, ZoneType.Hand);
            game.Use(0, weapon, "Equip", On(bear));
            Finish(game);
            Effects(game).ChangeLife(0, -40);
            game.PassAround();
            Assert.That(game.Player(0).HasLost, Is.False);
            game.PutOnTop(0, Creature("Four", "{3}{G}", 4, 4));
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(0).Life), Is.EqualTo((6, -4)));
            Effects(game).Unattach(weapon.InstanceId);
            game.Pass();
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void TheInfamousCruelclawPaysWithACard()
        {
            var game = Start();
            var cruelclaw = game.Put(0, Real("The Infamous Cruelclaw"));
            var dragon = game.PutOnTop(0, Creature("Dragon", "{8}", 8, 8));
            game.PutOnTop(0, TestGame.Forest);
            var card = game.Put(0, Bolt, ZoneType.Hand);
            game.Fight(cruelclaw, At(1));
            while (game.State.PendingChoice == null) game.Pass();
            Finish(game);
            Assert.That((dragon.Zone, card.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void RoarOfResistanceHelpsWhoeverAttacksYourOpponents()
        {
            var game = Start();
            game.Put(0, Real("Roar of Resistance"));
            var (first, second) = (game.Put(1, Creature("First", "{G}", 2, 2)), game.Put(1, Creature("Second", "{G}", 2, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(1, new AttackDeclaration(first.InstanceId, At(2)), new AttackDeclaration(second.InstanceId, At(0))));
            game.GiveMana(0, "CR");
            Finish(game);
            Assert.That((first.Power, second.Power), Is.EqualTo((4, 2)));
        }

        [Test]
        public void StrengthTestingHammerDrawsForTheStrongest()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 9, 2));
            var hammer = game.Put(0, Real("Strength-Testing Hammer"));
            game.GiveMana(0, "CCC");
            game.Use(0, hammer, "Equip", On(bear));
            game.ResolveStack();
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That(bear.Power, Is.InRange(10, 15));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void PersistentMarshstalkerJoinsTheOtherRats()
        {
            var game = Start();
            var rat = game.Put(0, Creature("Rat", "{B}", 1, 1, "Rat"));
            var stalker = game.Put(0, Real("Persistent Marshstalker"), ZoneType.Graveyard);
            for (var i = 0; i < 6; i++) game.Put(0, Bolt, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Submit(new DeclareAttackers(0, new AttackDeclaration(rat.InstanceId, At(1))));
            game.GiveMana(0, "CCB");
            Finish(game);
            Assert.That((stalker.Zone, stalker.IsTapped, stalker.Power, game.State.Combat.Attackers.Count), Is.EqualTo((ZoneType.Battlefield, true, 4, 2)));
        }

        [Test]
        public void KratosPunishesIdleCreatures()
        {
            var game = Start();
            var kratos = game.Put(0, Real("Kratos, God of War"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Put(0, Creature("Idle", "{G}", 2, 2));
            game.Put(1, Creature("Hers", "{G}", 2, 2));
            bear.SummoningSickness = true;
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "Kratos and the idle one");
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "two by the attack and one by Kratos");
            Assert.That(kratos.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void VarinaCountsTheZombiesThatAttacked()
        {
            var game = Start();
            var varina = game.Put(0, Real("Varina, Lich Queen"));
            var zombie = game.Put(0, Creature("Zed", "{B}", 1, 1, "Zombie"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 1, 1));
            game.Attack((varina, At(1)), (zombie, At(1)), (bear, At(1)));
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Graveyard.Count, game.Player(0).Hand.Count), Is.EqualTo((42, 2, 0)));
            game.GiveMana(0, "CC");
            game.Use(0, varina, "Exile two cards");
            Finish(game);
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Battlefield.Single(c => c.IsToken).IsTapped), Is.EqualTo((0, true)));
        }

        [Test]
        public void YuffieKeepsTheArtifactWhileSheStays()
        {
            var game = Start();
            var sword = game.Put(1, Sword);
            var yuffie = game.Resolve(0, Real("Yuffie, Materia Hunter"), "CCR");
            Finish(game);
            Assert.That((sword.ControllerId, sword.AttachedToId), Is.EqualTo((0, (int?)yuffie.InstanceId)));
            game.Resolve(0, Doom, "B", On(yuffie));
            Assert.That(sword.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void NahiriPlaysTheTopCardAndGivesEquipmentAway()
        {
            var game = Start();
            game.Put(0, Real("Nahiri, Forged in Fury"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            var sword = game.Put(0, Sword);
            Effects(game).Attach(sword.InstanceId, bear.InstanceId);
            var next = game.PutOnTop(0, MockDecks.Card("Axe", "{5}", "Artifact — Equipment", "Equip {1}"));
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That(next.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(CanPlay(game, 0, next), Is.True, "without paying");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(game, 0, next), Is.False);
        }

        [Test]
        public void GoldenArgosyTakesItsCrewAlong()
        {
            var game = Start();
            var argosy = game.Put(0, Real("Golden Argosy"));
            var sailor = game.Put(0, Creature("Sailor", "{U}", 1, 1));
            var other = game.Put(0, Creature("Other", "{U}", 1, 1));
            other.IsTapped = true;
            game.Use(0, argosy, "Crew");
            Finish(game);
            Assert.That((argosy.IsCreature, sailor.IsTapped), Is.EqualTo((true, true)));
            game.Attack((argosy, At(1)));
            game.ResolveStack();
            Assert.That((sailor.Zone, other.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((sailor.Zone, sailor.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void VarchildGivesAwaySurvivorsAndTakesThemBack()
        {
            var game = Start();
            var varchild = game.Put(0, Real("Varchild, Betrayer of Kjeldor"));
            game.Fight(varchild, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Named(1, "Survivor").Count, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            foreach (var one in game.Named(1, "Survivor")) one.SummoningSickness = false;
            var survivor = game.Named(1, "Survivor")[0].InstanceId;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(survivor, At(0)))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(survivor, At(2)))), Is.Null);
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(1, Doom, "B", On(varchild));
            game.ResolveStack();
            Assert.That(game.Named(0, "Survivor").Count, Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- What happened this turn

        [Test]
        public void VampireSocialiteAsksWhoLostLife()
        {
            var game = Start();
            var elder = game.Put(0, Creature("Elder", "{B}", 1, 1, "Vampire"));
            Effects(game).ChangeLife(1, -1);
            Effects(game).ChangeLife(1, 2);
            game.Resolve(0, Real("Vampire Socialite"), "BR");
            game.ResolveStack();
            var next = game.Resolve(0, Creature("Next", "{B}", 1, 1, "Vampire"), "B");
            var bear = game.Resolve(0, Creature("Grizzly", "{G}", 2, 2), "G");
            Assert.That((Counters(elder), Counters(next), Counters(bear)), Is.EqualTo((1, 1, 0)));
        }

        [Test]
        public void MagebaneLizardCountsAllNoncreatureSpells()
        {
            var game = Start();
            game.Resolve(0, Healing, "W");
            game.Put(0, Real("Magebane Lizard"));
            game.Cast(0, Healing, "W");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(44), "six life gained, and two damage for two spells");
        }

        [Test]
        public void VialSmasherHitsAnOpponentAtRandom()
        {
            var game = Start();
            game.Put(0, Real("Vial Smasher the Fierce"));
            game.Resolve(0, Creature("Large", "{4}{G}", 5, 5), "CCCCG");
            Finish(game);
            game.Resolve(0, Creature("Second", "{G}", 1, 1), "G");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life).OrderBy(l => l), Is.EqualTo(new[] { 35, 40, 40, 40 }));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void GrahaTiaTurnsLifeIntoAHeroOnceEachTurn()
        {
            var game = Start();
            game.Put(0, Real("G'raha Tia, Scion Reborn"));
            game.Cast(0, MockDecks.Card("Three", "{2}{W}", "Sorcery", "You gain 1 life."), "CCW");
            Finish(game);
            var hero = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((game.Player(0).Life, hero.Power), Is.EqualTo((38, 4)));
            game.Cast(0, Healing, "W");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void VrenCountsWhatWasExiled()
        {
            var game = Start();
            game.Put(0, Real("Vren, the Relentless"));
            var (first, second, mine) = (game.Put(1, Creature("First", "{G}", 1, 1)), game.Put(2, Creature("Second", "{G}", 1, 1)), game.Put(0, Creature("Mine", "{G}", 1, 1)));
            foreach (var card in new[] { first, second, mine }) game.Resolve(0, Doom, "B", On(card));
            Assert.That((first.Zone, mine.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Rat").Select(c => c.Power), Is.EqualTo(new[] { 3, 3 }), "each other Rat: the second one and Vren");
        }

        [Test]
        public void TheMycotyrantCountsHowOftenYouDescended()
        {
            var game = Start();
            var tyrant = game.Put(0, Real("The Mycotyrant"));
            Assert.That(tyrant.Power, Is.EqualTo(1));
            game.PutOnTop(0, Creature("One", "{G}", 1, 1));
            game.PutOnTop(0, TestGame.Forest);
            game.PutOnTop(0, Bolt);
            Mill(game, 0, 3);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Named(0, "Fungus").Count, tyrant.Power), Is.EqualTo((2, 3)));
        }

        [Test]
        public void TangledColonyCountsItsDamage()
        {
            var game = Start();
            var colony = game.Put(0, Real("Tangled Colony"));
            game.Resolve(0, Bolt, "R", On(colony));
            game.ResolveStack();
            Assert.That(game.Named(0, "Rat").Count, Is.EqualTo(3));
        }

        [Test]
        public void EdwardKenwayCountsEachTappedOneOnce()
        {
            var game = Start();
            var edward = game.Put(0, Real("Edward Kenway"));
            edward.IsTapped = true;
            game.Put(0, Creature("Idle", "{B}", 1, 1, "Pirate"));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1), "both an Assassin and a Pirate, but one creature");
        }

        // ---------------------------------------------------------------- Planeswalkers

        [Test]
        public void ElspethChoosesTheCounter()
        {
            var game = Start();
            var elspeth = game.Put(0, Real("Elspeth Resplendent"));
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Loyalty(game, elspeth, 0, On(bear));
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(4));
            var lifelink = game.Options.FindIndex(o => o.ToLowerInvariant().Contains("lifelink"));
            game.Choose(lifelink);
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((1, true)));
        }

        [Test]
        public void ElspethFindsAPermanentWithAShield()
        {
            var game = Start();
            var elspeth = game.Put(0, Real("Elspeth Resplendent"));
            var bear = game.PutOnTop(0, Creature("Grizzly", "{2}{G}", 2, 2));
            game.PutOnTop(0, Creature("Large", "{3}{G}", 2, 2));
            Loyalty(game, elspeth, 1);
            game.ResolveStack();
            game.Say("Yes");
            Assert.That(game.Options.Any(o => o.Contains("Large")), Is.False);
            game.Say("Grizzly");
            Finish(game);
            Assert.That((bear.Zone, bear.GetCounters("shield")), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [TestCase(16, 1)]
        [TestCase(17, 3)]
        public void JaceLooksForAGraveyardWithTwenty(int buried, int drawn)
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace, the Perfected Mind"));
            for (var i = 0; i < buried; i++) game.Put(1, Bolt, ZoneType.Graveyard);
            Loyalty(game, jace, 1, At(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(drawn));
        }

        [Test]
        public void RalZarekTapsAndUntaps()
        {
            var game = Start();
            var ral = game.Put(0, Real("Ral Zarek"));
            var (mine, theirs) = (game.Put(0, Rock), game.Put(1, Rock));
            mine.IsTapped = true;
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, ral.InstanceId, 0, new[] { On(mine), On(mine) })), Is.Not.Null, "another target");
            Loyalty(game, ral, 0, On(theirs), On(mine));
            game.ResolveStack();
            Assert.That((mine.IsTapped, theirs.IsTapped), Is.EqualTo((false, true)));
        }

        [Test]
        public void NissaWakesALandAndCountsLandfall()
        {
            var game = Start();
            var nissa = game.Put(0, Real("Nissa of Shadowed Boughs"));
            var forest = game.Put(0, TestGame.Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, forest.InstanceId));
            game.ResolveStack();
            Assert.That(nissa.Loyalty, Is.EqualTo(5));
            forest.IsTapped = true;
            Loyalty(game, nissa, 0, On(forest));
            Finish(game);
            Assert.That((forest.IsTapped, forest.Power, forest.HasKeyword(Keyword.Menace), forest.Effective.HasType("Land")), Is.EqualTo((false, 3, true, true)));
        }

        [Test]
        public void NissaBringsASmallCreature()
        {
            var game = Start();
            var nissa = game.Put(0, Real("Nissa of Shadowed Boughs"));
            Add(game, nissa, CounterType.Loyalty, 1);
            game.Put(0, TestGame.Forest);
            game.Put(0, TestGame.Forest);
            var small = game.Put(0, Creature("Small", "{1}{G}", 2, 2), ZoneType.Graveyard);
            game.Put(0, Creature("Large", "{2}{G}", 2, 2), ZoneType.Hand);
            Loyalty(game, nissa, 1);
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Large")), Is.False);
            Finish(game);
            Assert.That((small.Zone, Counters(small)), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void ChandraCountsPlaneswalkers()
        {
            var game = Start();
            var chandra = game.Put(0, Real("Chandra, Legacy of Fire"));
            game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 3));
            Loyalty(game, chandra, 0);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 38, 38 }));
        }

        [Test]
        public void ChandraBurnsLoyaltyForCards()
        {
            var game = Start();
            var chandra = game.Put(0, Real("Chandra, Legacy of Fire"));
            var walker = game.Put(0, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 3));
            Loyalty(game, chandra, 1);
            Finish(game);
            Assert.That((chandra.Loyalty, walker.Loyalty, game.Player(0).Exile.Count(c => c.Name == "Forest" && CanPlay(game, 0, c))), Is.EqualTo((2, 2, 2)));
        }

        // ---------------------------------------------------------------- Rules for everybody

        [Test]
        public void TamGivesHexproofFromTheirColors()
        {
            var game = Start();
            var tam = game.Put(1, Real("Tam, Mindful First-Year"));
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            var green = game.Put(0, MockDecks.Card("Green", "{G}", "Instant", "Destroy target creature."), ZoneType.Hand);
            var black = game.Put(0, Doom, ZoneType.Hand);
            game.GiveMana(0, "GB");
            Assert.That((FindError(game, 0, green, null, On(bear)) == null, FindError(game, 0, black, null, On(bear)) == null, FindError(game, 0, green, null, On(tam)) == null),
                Is.EqualTo((false, true, true)));
            game.Pass();
            game.Submit(new ActivateAbility(1, tam.InstanceId, 0, new[] { On(bear) }));
            game.ResolveStack();
            Assert.That(FindError(game, 0, black, null, On(bear)), Is.Not.Null);
        }

        [Test]
        public void ShadowGivesSplitSecondForArtifactMana()
        {
            var game = Start();
            game.Put(0, Real("Shadow the Hedgehog"));
            var rock = game.Put(0, Rock);
            game.GiveMana(1, "RR");
            var answer = game.Put(1, Bolt, ZoneType.Hand);
            game.Cast(0, Healing, "W");
            game.Pass();
            Assert.That(FindError(game, 1, answer, null, At(0)), Is.Null);
            game.ResolveStack();
            var spell = game.Put(0, MockDecks.Card("Tonic", "{1}", "Artifact", ""), ZoneType.Hand);
            TakeMana(game, 0, rock);
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Pass();
            game.GiveMana(1, "RR");
            Assert.That(FindError(game, 1, answer, null, At(0)), Is.Not.Null);
        }

        [Test]
        public void ShadowDrawsForFastCreatures()
        {
            var game = Start();
            game.Put(0, Real("Shadow the Hedgehog"));
            var fast = game.Put(0, MockDecks.Creature("Fast", "{R}", "Bear", 1, 1, "Haste"));
            var slow = game.Put(0, Creature("Slow", "{R}", 1, 1));
            game.Resolve(0, Doom, "B", On(slow));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.Zero);
            game.Resolve(0, Doom, "B", On(fast));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void EnhancedSurveillanceLooksAtTwoMore()
        {
            var game = Start();
            var enchantment = game.Put(0, Real("Enhanced Surveillance"));
            game.Resolve(0, MockDecks.Card("Peek", "{U}", "Instant", "Surveil 1."), "U");
            var asked = 0;
            for (; game.State.PendingChoice != null; asked++) game.Choose(game.Options.FindIndex(o => o.Contains("raveyard")) is int i && i >= 0 ? i : 0);
            Assert.That(game.Player(0).Graveyard.Count(c => c.Name == "Forest"), Is.EqualTo(3), $"after {asked} questions");
            game.Use(0, enchantment, "Shuffle your graveyard");
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, enchantment.Zone), Is.EqualTo((0, ZoneType.Exile)));
        }

        [Test]
        public void StaticOrbLetsTwoPermanentsUntap()
        {
            var game = Start();
            var orb = game.Put(0, Real("Static Orb"));
            var lands = Enumerable.Range(0, 4).Select(_ => game.Put(1, TestGame.Forest)).ToList();
            foreach (var land in lands) land.IsTapped = true;
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(lands.Count(l => !l.IsTapped), Is.EqualTo(2));
            orb.IsTapped = true;
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.AdvanceTo(TurnStep.PrecombatMain, 3);
        }

        [Test]
        public void SigardaForbidsForcedSacrifices()
        {
            var game = Start();
            game.Put(1, Real("Sigarda, Host of Herons"));
            var edict = MockDecks.Card("Edict", "{B}", "Sorcery", "Each player sacrifices a creature.");
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1));
            var theirs = game.Put(1, Creature("Theirs", "{G}", 1, 1));
            game.Resolve(0, edict, "B");
            Finish(game);
            Assert.That((mine.Zone, theirs.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void RadiantDestinyGivesVigilanceWithTheBlessing()
        {
            var game = Start();
            game.Resolve(0, Real("Radiant Destiny"), "CCW");
            game.Choose(ChoiceType.CreatureType, "Bear");
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((3, false)));
            for (var i = 0; i < 9; i++) game.Put(0, TestGame.Forest);
            game.PassAround();
            Assert.That(bear.HasKeyword(Keyword.Vigilance), Is.True);
        }

        [Test]
        public void NivMizzetPaysTheSameLife()
        {
            var game = Start();
            var niv = game.Put(0, Real("Niv-Mizzet, Ghost Counsel"));
            game.Resolve(0, Healing, "W");
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((40, 3)));
            Assert.That(niv.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void BlinkmothUrnGivesManaToEveryPlayerInTheirTurn()
        {
            var game = Start();
            var urn = game.Put(0, Real("Blinkmoth Urn"));
            game.Put(1, Rock);
            game.Put(1, Rock);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.ResolveStack();
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(2));
            urn.IsTapped = true;
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            game.ResolveStack();
            Assert.That(game.Player(2).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void SerrasWingsMakesItLegendary()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Grizzly", "{G}", 2, 2));
            game.Resolve(0, Real("On Serra's Wings"), "CCCW", On(bear));
            Assert.That((bear.Effective.HasType("Legendary"), bear.Power, bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((true, 3, true)));
        }

        [Test]
        public void HordeOfNotionsPlaysAnElementalForFree()
        {
            var game = Start();
            var horde = game.Put(0, Real("Horde of Notions"));
            var elemental = game.Put(0, Creature("Spark", "{9}", 9, 9, "Elemental"), ZoneType.Graveyard);
            game.GiveMana(0, "WUBRG");
            game.Use(0, horde, "target Elemental", On(elemental));
            Finish(game);
            Assert.That(elemental.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void GreatUncleanOneDrainsAndComparesLife()
        {
            var game = Start();
            game.Put(0, Real("Great Unclean One"));
            Effects(game).ChangeLife(1, 10);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 48, 38, 38 }));
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens[0].Name, tokens[0].Toughness), Is.EqualTo((2, "Plaguebearer of Nurgle", 3)));
        }

        [Test]
        public void CataclysmicGearhulkLeavesOneOfEach()
        {
            var game = Start(2);
            var forest = game.Put(1, TestGame.Forest);
            var (first, second) = (game.Put(1, Creature("First", "{G}", 1, 1)), game.Put(1, Creature("Second", "{G}", 1, 1)));
            var (rock, other) = (game.Put(1, Rock), game.Put(1, Rock));
            game.Resolve(0, Real("Cataclysmic Gearhulk"), "CCCWW");
            Finish(game);
            Assert.That((forest.Zone, new[] { first, second }.Count(c => c.Zone == ZoneType.Battlefield), new[] { rock, other }.Count(c => c.Zone == ZoneType.Battlefield)),
                Is.EqualTo((ZoneType.Battlefield, 1, 1)));
            Assert.That(game.Named(0, "Cataclysmic Gearhulk").Count, Is.EqualTo(1));
        }

        [Test]
        public void SadisticShellGameStartsWithTheNextOpponent()
        {
            var game = Start(3);
            var mine = game.Put(0, Creature("Mine", "{G}", 1, 1));
            var victims = Enumerable.Range(0, 4).Select(i => game.Put(1 + i % 2, Creature("Victim" + i, "{G}", 1, 1))).ToList();
            game.Resolve(0, Real("Sadistic Shell Game"), "CCCCB");
            var players = new System.Collections.Generic.List<int>();
            while (game.State.PendingChoice != null)
            {
                players.Add(game.State.PendingChoice.PlayerId);
                Assert.That(game.Options.Any(o => o.Contains("Mine")), Is.False);
                game.Choose(ChoiceType.Card, "Victim" + players.Count);
            }
            Assert.That(players, Is.EqualTo(new[] { 1, 2, 0 }));
            Assert.That((mine.Zone, victims.Count(v => v.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Battlefield, 3)));
        }

        [Test]
        public void GreenSlimeDestroysTheSourceOfTheAbility()
        {
            var game = Start();
            var drill = game.Put(1, Drill);
            var bear = game.Put(1, Creature("Grizzly", "{G}", 2, 2));
            game.Pass();
            game.Use(1, drill, "+1/+0", On(bear));
            game.Pass();
            game.Pass();
            game.Pass();
            game.Cast(0, Real("Green Slime"), "CCG");
            Finish(game);
            Assert.That((drill.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void LanternOfInsightShowsAllLibraries()
        {
            var game = Start();
            var lantern = game.Put(0, Real("Lantern of Insight"));
            Assert.That(game.State.TopCardViews, Is.EquivalentTo(game.State.Players.Select(p => (p.PlayerId, (int?)null))));
            game.Submit(new ActivateAbility(0, lantern.InstanceId, 0, new[] { At(1) }));
            Assert.That((lantern.Zone, game.State.TopCardViews.Any()), Is.EqualTo((ZoneType.Graveyard, false)));
            game.ResolveStack();
        }

        [Test]
        public void ChandraSparkHunterWakesAVehicle()
        {
            var game = Start();
            var chandra = game.Put(0, Real("Chandra, Spark Hunter"));
            Loyalty(game, chandra, 1);
            game.ResolveStack();
            var vehicle = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((vehicle.IsCreature, vehicle.Effective.HasType("Vehicle")), Is.EqualTo((false, true)));
            while (game.State.Step != TurnStep.BeginningOfCombat) game.Pass();
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Target, vehicle.Name);
            Finish(game);
            Assert.That((vehicle.IsCreature, vehicle.Power, vehicle.HasKeyword(Keyword.Haste)), Is.EqualTo((true, 3, true)));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Families of wordings that the parser puts together from parts, played with real cards and their official text.</summary>
    public sealed class WordingFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Beast(int power, int toughness, string name = "Beast") => MockDecks.Creature(name, "{2}{G}", "Beast", power, toughness);
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static void Discard(TestGame game, params CardDefinition[] cards)
        {
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            foreach (var card in cards) game.Put(0, card, ZoneType.Hand);
            game.Resolve(0, TestCards.Sorcery("Discard your hand."), "G");
            game.ResolveStack();
        }

        // ---------------------------------------------------------------- When something happens

        [Test]
        public void BoneMiserAsksWhatKindOfCardWasDiscarded()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bone Miser"));
            Discard(game, TestGame.Bear, TestGame.Forest, TestCards.LightningBolt);
            // Three abilities at once: their controller puts them in order.
            while (game.State.PendingChoice != null)
            {
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(1));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void RielleDrawsAsManyAsWereDiscardedTheFirstTime()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rielle, the Everwise"));
            Discard(game, TestGame.Bear, TestGame.Bear, TestGame.Bear);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
            game.Resolve(0, TestCards.Sorcery("Discard your hand."), "G");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Is.Empty);
        }

        [Test]
        public void DreadhoundSeesMilledCreaturesAndDeaths()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dreadhound"));
            var bear = game.Put(1, TestGame.Bear);
            game.PutOnTop(0, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Mill two cards."), "G");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
        }

        [Test]
        public void BattalionNeedsTwoOtherAttackers()
        {
            var game = new TestGame().Main();
            var medic = game.Put(0, Real("Frontline Medic"));
            var (first, second) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Attack((medic, At(1)), (first, At(2)));
            game.ResolveStack();
            Assert.That(first.HasKeyword("Indestructible"), Is.False);
            game.Main(0);
            game.Attack((medic, At(1)), (first, At(2)), (second, At(3)));
            game.ResolveStack();
            Assert.That(first.HasKeyword("Indestructible"), Is.True);
        }

        [Test]
        public void HissingMiasmaOnlyHurtsWhoeverAttacksItsController()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Hissing Miasma"));
            var (first, second) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Attack((first, At(1)), (second, At(2)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(39));
        }

        [Test]
        public void BrinebornCutthroatGrowsOnlyInTheTurnsOfOthers()
        {
            var game = new TestGame().Main();
            var pirate = game.Put(0, Real("Brineborn Cutthroat"));
            game.Resolve(0, TestCards.LightningBolt, "R", At(1));
            game.ResolveStack();
            Assert.That(pirate.Power, Is.EqualTo(2));
            game.Main(1);
            game.Pass();
            Assume.That(game.State.DecisionPlayerId, Is.Not.EqualTo(0));
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.ResolveStack();
            Assert.That(pirate.Power, Is.EqualTo(3));
        }

        [Test]
        public void DarienMakesAsManySoldiersAsThereWasDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Darien, King of Kjeldor"));
            game.Resolve(0, TestCards.LightningBolt, "R", At(0));
            game.ResolveStack("Yes");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(3));
        }

        [Test]
        public void CarrotCakeWorksWhenItEntersAndWhenYouSacrificeIt()
        {
            var game = new TestGame().Main();
            var cake = game.Resolve(0, Real("Carrot Cake"), "WC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Named(0, "Rabbit").Count, Is.EqualTo(1));
            game.GiveMana(0, "CC");
            game.Use(0, cake, "gain 3 life");
            game.ResolveStack();
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(game.Named(0, "Rabbit").Count, Is.EqualTo(2));
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void BarrowBladeTakesTheAbilitiesOfWhoeverFightsItsBearer()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, TestGame.Bear);
            var blade = game.Put(0, Real("Barrow-Blade"));
            game.GiveMana(0, "C");
            game.Use(0, blade, "Equip", TestGame.On(bear));
            game.ResolveStack();
            var flyer = game.Put(1, MockDecks.Creature("Bird", "{W}", "Bird", 1, 5, "Flying"));
            game.Fight(bear, At(1), flyer);
            game.ResolveStack();
            Assert.That(flyer.HasKeyword("Flying"), Is.False);
            Assert.That(bear.Power, Is.EqualTo(3));
        }

        [Test]
        public void VoiceOfResurgenceSeesSpellsInItsControllersTurn()
        {
            var game = new TestGame().Main();
            var voice = game.Put(0, Real("Voice of Resurgence"));
            game.Pass();
            Assume.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Cast(1, TestCards.LightningBolt, "R", TestGame.On(voice));
            game.ResolveStack();
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(2));
            Assert.That(game.Named(0, "Elemental")[0].Power, Is.EqualTo(2));
        }

        [Test]
        public void HeroOfIroasGrowsWhenYourSpellAimsAtIt()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Hero of Iroas"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.Instant("Target creature gains flying until end of turn."), "G", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(hero.Power, Is.EqualTo(2));
            game.Resolve(0, TestCards.Instant("Target creature gains flying until end of turn."), "G", TestGame.On(hero));
            game.ResolveStack();
            Assert.That(hero.Power, Is.EqualTo(3));
        }

        [Test]
        public void NorinRunsAwayFromAnySpell()
        {
            var game = new TestGame().Main();
            var norin = game.Put(0, Real("Norin the Wary"));
            game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.ResolveStack();
            Assert.That(norin.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(norin.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ViridianRevelIgnoresYourOwnArtifacts()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Viridian Revel"));
            var (mine, theirs) = (game.Put(0, TestCards.MindStone), game.Put(1, TestCards.MindStone));
            game.Resolve(0, TestCards.Instant("Destroy target artifact."), "G", TestGame.On(mine));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.Instant("Destroy target artifact."), "G", TestGame.On(theirs));
            game.ResolveStack("Yes");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void EdricLetsWhoeverHitsAnOpponentDraw()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Edric, Spymaster of Trest"));
            var bear = game.Put(1, TestGame.Bear);
            game.Main(1);
            var hand = game.Player(1).Hand.Count;
            game.Fight(bear, At(2));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack("Yes");
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(hand + 1));
        }

        [Test]
        public void EdricDoesNotCareAboutDamageToItsController()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Edric, Spymaster of Trest"));
            var bear = game.Put(1, TestGame.Bear);
            game.Main(1);
            game.Fight(bear, At(0));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void DesertWereWormCountsThePowerOfAllAttackers()
        {
            var game = new TestGame().Main();
            var worm = game.Put(0, Real("Desert Were-Worm"));
            var big = game.Put(0, Beast(12, 12));
            game.Attack((worm, At(1)));
            game.ResolveStack();
            Assert.That(worm.IsTapped, Is.True);
            game.Main(0);
            game.Attack((worm, At(1)), (big, At(1)));
            game.ResolveStack();
            Assert.That(big.IsTapped, Is.False);
        }

        // ---------------------------------------------------------------- What is always true

        [Test]
        public void DoranDealsDamageByToughness()
        {
            var game = new TestGame().Main();
            var doran = game.Put(0, Real("Doran, the Siege Tower"));
            game.Fight(doran, At(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
        }

        [Test]
        public void HighAlertLetsWallsAttack()
        {
            var game = new TestGame().Main();
            var wall = game.Put(0, MockDecks.Creature("Wall", "{W}", "Wall", 0, 4, "Defender"));
            game.Put(0, Real("High Alert"));
            game.Fight(wall, At(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void SilentArbiterAllowsOneAttackerAndOneBlocker()
        {
            var game = new TestGame().Main();
            game.Put(3, Real("Silent Arbiter"));
            var (first, second) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            var blockers = new[] { game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear) };
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(first.InstanceId, At(1)), new AttackDeclaration(second.InstanceId, At(1))), "");
            game.Attack((first, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, first.InstanceId)).ToArray()), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blockers[0].InstanceId, first.InstanceId)));
        }

        [Test]
        public void TrollOfKhazadDumNeedsThreeBlockers()
        {
            var game = new TestGame().Main();
            var troll = game.Put(0, Real("Troll of Khazad-dûm"));
            var blockers = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Bear)).ToArray();
            game.Attack((troll, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, blockers.Take(2).Select(b => new BlockDeclaration(b.InstanceId, troll.InstanceId)).ToArray()), "");
            game.Submit(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, troll.InstanceId)).ToArray()));
        }

        [Test]
        public void HungeringHydraTakesOnlyOneBlocker()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Hungering Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            game.PassAround();
            Assert.That(hydra.Power, Is.EqualTo(2));
            hydra.SummoningSickness = false;
            var blockers = Enumerable.Range(0, 2).Select(_ => game.Put(1, TestGame.Bear)).ToArray();
            game.Attack((hydra, At(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, hydra.InstanceId)).ToArray()), "");
        }

        [Test]
        public void TorporOrbStopsOnlyWhatCreaturesCause()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Torpor Orb"));
            game.Resolve(0, Real("Dreadhound"), "BBCCCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard, Is.Empty);
        }

        [Test]
        public void HushbringerAlsoStopsDeaths()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Dreadhound"));
            game.Put(1, Real("Hushbringer"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void PrimalVigorHelpsEverybody()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Primal Vigor"));
            game.Resolve(0, TestCards.RaiseTheAlarm, "WC");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(4));
            var soldier = game.Named(0, "Soldier")[0];
            game.Resolve(0, TestCards.Sorcery("Put a +1/+1 counter on target creature."), "G", TestGame.On(soldier));
            Assert.That(soldier.Power, Is.EqualTo(3));
        }

        [Test]
        public void MirrorGalleryKeepsTwoOfTheSameLegend()
        {
            var game = new TestGame().Main();
            var gallery = game.Put(1, Real("Mirror Gallery"));
            game.Put(0, Real("Norin the Wary"));
            game.Put(0, Real("Norin the Wary"));
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Named(0, "Norin the Wary").Count, Is.EqualTo(2));
            game.Engine.MoveCard(gallery, ZoneType.Graveyard);
            game.Pass();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
        }

        [Test]
        public void HorizonStoneKeepsManaAsColorless()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Horizon Stone"));
            game.GiveMana(0, "GG");
            game.GiveMana(1, "G");
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            Assert.That(game.Player(0).ManaPool[ManaType.C], Is.EqualTo(2));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void SamutGivesSplitSecond()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Samut, Tyrant of Naktamun"));
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.Pass();
            Assert.That(game.CountActions<CastSpell>(1), Is.EqualTo(0));
        }

        [Test]
        public void DosanStopsInstantsInTheTurnsOfOthers()
        {
            var game = new TestGame().Main();
            var dosan = game.Put(0, Real("Dosan the Falling Leaf"));
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.Pass();
            Assert.That(game.CountActions<CastSpell>(1), Is.EqualTo(0));
            game.Engine.MoveCard(dosan, ZoneType.Graveyard);
            Assert.That(game.CountActions<CastSpell>(1), Is.GreaterThan(0));
        }

        [Test]
        public void MuragandaPetroglyphsLooksForCreaturesWithoutAbilities()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Muraganda Petroglyphs"));
            var plain = game.Put(1, TestGame.Bear);
            var flyer = game.Put(1, MockDecks.Creature("Bird", "{W}", "Bird", 1, 1, "Flying"));
            Assert.That(plain.Power, Is.EqualTo(4));
            Assert.That(flyer.Power, Is.EqualTo(1));
        }

        [Test]
        public void QuestingBeastGoesThroughPrevention()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Real("Questing Beast"));
            var bear = game.Put(1, TestGame.Bear);
            game.Attack((beast, At(1)));
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers)
            {
                game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, beast.InstanceId)), "");
                game.Submit(new DeclareBlockers(1));
            }
            game.Cast(0, TestCards.Instant("Prevent all combat damage that would be dealt this turn."), "G");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void VividCragEntersTappedAndWithCounters()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Vivid Crag"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.True);
            Assert.That(land.GetCounters("charge"), Is.EqualTo(2));
        }

        [Test]
        public void CrossroadsVillageEntersTappedAndAsksForAColor()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Crossroads Village"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.Say("Blue");
            Assert.That(land.IsTapped, Is.True);
            game.Engine.State.GetCard(land.InstanceId).IsTapped = false;
            game.Submit(new TapForMana(0, land.InstanceId, 1));
            Assert.That(game.Player(0).ManaPool[ManaType.U], Is.EqualTo(1));
        }

        [Test]
        public void GloomshriekerIsExiledInsteadOfDying()
        {
            var game = new TestGame().Main();
            var cat = game.Put(0, Real("Gloomshrieker"));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(cat));
            Assert.That(cat.Zone, Is.EqualTo(ZoneType.Exile));
            var other = game.Put(0, Real("Gloomshrieker"), ZoneType.Hand);
            Discard(game, Real("Gloomshrieker"));
            Assert.That(game.Player(0).Graveyard.Any(c => c.Name == "Gloomshrieker"), Is.True, other.Name);
        }

        [Test]
        public void SageOfTheBeyondMakesOnlyOtherZonesCheaper()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Sage of the Beyond"));
            var commander = game.Put(0, MockDecks.Creature("Boss", "{2}{G}", "Bear", 2, 2), ZoneType.Command, isCommander: true);
            var card = game.Put(0, MockDecks.Creature("Giant", "{2}{G}", "Giant", 2, 2), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, card.InstanceId), "");
            game.Submit(new CastSpell(0, commander.InstanceId));
        }

        [Test]
        public void UthrosPsionicistHelpsOnlyTheSecondSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Uthros Psionicist"));
            var cards = Enumerable.Range(0, 3).Select(_ => game.Put(0, Beast(3, 3), ZoneType.Hand)).ToArray();
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.PassAround();
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            game.PassAround();
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, cards[2].InstanceId), "");
        }

        [Test]
        public void BruenorEquipsForFreeOnce()
        {
            var game = new TestGame().Main();
            var bruenor = game.Put(0, Real("Bruenor Battlehammer"));
            var (first, second) = (game.Put(0, Real("Barrow-Blade")), game.Put(0, Real("Barrow-Blade")));
            game.Use(0, first, "Equip", TestGame.On(bruenor));
            game.ResolveStack();
            Assert.That(bruenor.Power, Is.EqualTo(8));
            var index = second.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("Equip"));
            game.AssertRejected(new ActivateAbility(0, second.InstanceId, index, new[] { TestGame.On(bruenor) }), "");
        }

        [Test]
        public void HorizonExplorerLetsLandsEnterUntapped()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Horizon Explorer"));
            var land = game.Put(0, Real("Vivid Crag"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.False);
        }

        [Test]
        public void PhialOfGaladrielHelpsWithAnEmptyHand()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Phial of Galadriel"));
            Discard(game);
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
            game.Resolve(0, TestCards.Sorcery("Draw a card."), "G");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
        }

        [Test]
        public void MaelstromNexusGivesCascadeToTheFirstSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Maelstrom Nexus"));
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Beast(3, 3), "GCC");
            game.ResolveStack("Bear");
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
            game.PutOnTop(0, TestGame.Bear);
            game.Cast(0, Beast(3, 3), "GCC");
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void MycosynthGolemGivesAffinity()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mycosynth Golem"));
            game.Put(0, TestCards.MindStone);
            var golem = game.Put(0, TestCards.SolemnSimulacrum, ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, golem.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void MarisiStopsSpellsDuringCombat()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Marisi, Breaker of the Coil"));
            game.Put(1, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That(game.CountActions<CastSpell>(1), Is.EqualTo(0));
            game.Pass();
            Assert.That(game.CountActions<CastSpell>(1), Is.GreaterThan(0));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.GiveMana(1, "R");
            game.Pass();
            Assert.That(game.CountActions<CastSpell>(1), Is.EqualTo(0));
        }

        [Test]
        public void QueenAllenalAddsASoldier()
        {
            var game = new TestGame().Main();
            var queen = game.Put(0, Real("Queen Allenal of Ruadach"));
            game.Resolve(0, TestCards.RaiseTheAlarm, "WC");
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(3));
            Assert.That(queen.Power, Is.EqualTo(4));
        }

        [Test]
        public void CaveOfTheFrostDragonAsksForOtherLands()
        {
            var game = new TestGame().Main();
            var first = game.Put(0, Real("Cave of the Frost Dragon"), ZoneType.Hand);
            game.Submit(new PlayLand(0, first.InstanceId));
            Assert.That(first.IsTapped, Is.False);
            game.Put(0, TestGame.Forest);
            game.Main(0);
            var second = game.Put(0, Real("Cave of the Frost Dragon"), ZoneType.Hand);
            game.Submit(new PlayLand(0, second.InstanceId));
            Assert.That(second.IsTapped, Is.True);
        }

        [Test]
        public void NerivDoublesTheDamageOfNewCreatures()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neriv, Heart of the Storm"));
            var old = game.Put(0, TestGame.Bear);
            game.Main(0);
            var young = game.Resolve(0, MockDecks.Creature("Hound", "{R}", "Dog", 3, 1, "Haste"), "R");
            game.Attack((old, At(1)), (young, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(38));
            Assert.That(game.Player(2).Life, Is.EqualTo(34));
        }

        [Test]
        public void SandwurmConvergenceKeepsFlyersAway()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Sandwurm Convergence"));
            var bird = game.Put(0, MockDecks.Creature("Bird", "{W}", "Bird", 1, 1, "Flying"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(bird.InstanceId, At(1))), "");
            game.Attack((bird, At(2)));
        }

        [Test]
        public void TraxosStaysTappedUntilAHistoricSpell()
        {
            var game = new TestGame().Main();
            var traxos = game.Resolve(0, Real("Traxos, Scourge of Kroog"), "CCCC");
            Assert.That(traxos.IsTapped, Is.True);
            game.Main(0);
            Assert.That(traxos.IsTapped, Is.True);
            game.Cast(0, TestCards.MindStone, "CC");
            game.ResolveStack();
            Assert.That(traxos.IsTapped, Is.False);
        }
    }
}

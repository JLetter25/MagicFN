using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Soulbond, strive, Cases, Seasons, tables of die rolls and more kinds of sentences, with the official text of cards that have them.</summary>
    public sealed class LateFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static bool CanCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        private static CardInstance CastWith(TestGame game, CardDefinition card, string mana, string option, int[] modes = null, params GameTarget[] targets)
        {
            var instance = game.Put(0, card, ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, instance.InstanceId, targets: targets, modes: modes, option: option));
            return instance;
        }

        /// <summary>The others let it be until this player may do something.</summary>
        private static void PassTo(TestGame game, int player)
        {
            while (game.State.DecisionPlayerId != player) game.Pass();
        }

        private static void PassUntilAsked(TestGame game)
        {
            for (var i = 0; i < 60 && game.State.PendingChoice == null; i++) game.Pass();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
        }

        // ---------------------------------------------------------------- Soulbond

        [Test]
        public void SoulbondPairsTwoCreaturesUntilOneLeaves()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var paladin = game.Resolve(0, Real("Silverblade Paladin"), "CWW");
            game.ResolveStack("Pair with Bear");
            Assert.That((bear.HasKeyword(Keyword.DoubleStrike), paladin.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true)));
            Assert.That(CardNotes.Get(game.State, bear, TableGame.You), Has.Member("paired with Silverblade Paladin"));
            game.Resolve(0, Kill, "B", TestGame.On(bear));
            Assert.That(paladin.HasKeyword(Keyword.DoubleStrike), Is.False);
            // The next creature may take its place.
            game.Resolve(0, Creature("Ox", "{2}", 2, 4), "CC");
            game.ResolveStack("Pair them");
            Assert.That((paladin.HasKeyword(Keyword.DoubleStrike), game.Named(0, "Ox").Single().HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((true, true)));
        }

        [Test]
        public void APairedCreatureCannotBePairedAgain()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Wingcrafter"), "U");
            game.ResolveStack("Pair with Bear");
            game.Resolve(0, Creature("Ox", "{2}", 2, 4), "CC");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Named(0, "Ox").Single().HasKeyword(Keyword.Flying), Is.False);
        }

        [Test]
        public void APairEndsWhenAnotherPlayerTakesOneOfThem()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var crafter = game.Resolve(0, Real("Wingcrafter"), "U");
            game.ResolveStack("Pair with Bear");
            PassTo(game, 1);
            game.Cast(1, MockDecks.Card("Take", "{U}", "Instant", "Gain control of target creature."), "U", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((bear.ControllerId, bear.HasKeyword(Keyword.Flying), crafter.HasKeyword(Keyword.Flying)), Is.EqualTo((1, false, false)));
        }

        [Test]
        public void DeadeyeNavigatorBlinksThePairedCreature()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Deadeye Navigator"), "CCCCUU");
            game.ResolveStack("Pair with Bear");
            game.GiveMana(0, "CU");
            var before = bear.ZoneChangeCount;
            game.Use(0, bear, "Exile");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ZoneChangeCount > before), Is.EqualTo((ZoneType.Battlefield, true)));
            game.Say("Pair them");
        }

        // ---------------------------------------------------------------- Costs and ways to cast

        [Test]
        public void StriveCostsMoreForEveryTargetAfterTheFirst()
        {
            var game = Start();
            var (bear, ox) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ox", "{2}", 2, 4)));
            var flame = game.Put(0, Real("Twinflame"), ZoneType.Hand);
            game.GiveMana(0, "CR");
            game.AssertRejected(new CastSpell(0, flame.InstanceId, targets: new[] { TestGame.On(bear), TestGame.On(ox) }), "mana");
            game.GiveMana(0, "CCR");
            game.Submit(new CastSpell(0, flame.InstanceId, targets: new[] { TestGame.On(bear), TestGame.On(ox) }));
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Ox").Count, game.Player(0).ManaPool.Total), Is.EqualTo((2, 2, 0)));
        }

        [Test]
        public void AnOptionalAdditionalCostChangesTheSpell()
        {
            var game = Start();
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            CastWith(game, Real("Spirit Water Revival"), "CUU", CastSpell.Normally);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((2, 1)));
            CastWith(game, Real("Spirit Water Revival"), "CUUCCCCCC", "Additional cost");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((9, 0)));
        }

        [Test]
        public void TwoMoreManaGivesASorceryFlash()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var rout = game.Put(0, Real("Rout"), ZoneType.Hand);
            PassTo(game, 0);
            game.GiveMana(0, "CCCWW");
            Assert.That(CanCast(game, 0, rout), Is.False);
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, rout), Is.True);
        }

        [Test]
        public void AngelsGraceKeepsYouInTheGameThisTurn()
        {
            var game = Start();
            game.Resolve(0, Real("Angel's Grace"), "W");
            game.Player(0).Life = 2;
            game.Resolve(0, Bolt, "R", GameTarget.Player(0));
            Assert.That((game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((1, false)));
        }

        // ---------------------------------------------------------------- Modes

        [Test]
        public void AModeThatWasChosenIsGoneForGood()
        {
            var game = Start();
            var hallcreeper = game.Put(0, Real("Silent Hallcreeper"));
            hallcreeper.SummoningSickness = false;
            game.Put(0, TestGame.Bear);
            game.Fight(hallcreeper, GameTarget.Player(1));
            PassUntilAsked(game);
            game.Say("Draw a card");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Fight(hallcreeper, GameTarget.Player(1));
            PassUntilAsked(game);
            Assert.That(game.Options.Any(o => o.StartsWith("Draw")), Is.False);
        }

        [Test]
        public void ASeasonHasFivePawprints()
        {
            var game = Start();
            var season = game.Put(0, Real("Season of the Burrow"), ZoneType.Hand);
            var rock = game.Put(1, Rock);
            game.GiveMana(0, "CCCWW");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, season.InstanceId, modes: new[] { 1, 2, 0 }, targets: new[] { TestGame.On(rock), GameTarget.None })), Is.Not.Null);
            game.Submit(new CastSpell(0, season.InstanceId, modes: new[] { 0, 0, 0, 1 }, targets: new[] { TestGame.On(rock) }));
            game.ResolveStack();
            Assert.That((game.Named(0, "Rabbit").Count, rock.Zone, game.Player(1).Hand.Count), Is.EqualTo((3, ZoneType.Exile, 1)));
        }

        [Test]
        public void ACaseIsSolvedAtTheEndOfYourTurnAndStaysSolved()
        {
            var game = Start();
            var lab = game.Put(0, Real("Case of the Ransacked Lab"));
            for (var i = 0; i < 4; i++) game.Resolve(0, Bolt, "R", GameTarget.Player(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
            Assert.That(CardNotes.Get(game.State, lab, TableGame.You), Has.No.Member("solved"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CardNotes.Get(game.State, lab, TableGame.You), Has.Member("solved"));
            game.Cast(1, TestGame.Bear, "CG");
            PassTo(game, 0);
            var before = game.Player(0).Hand.Count;
            game.Cast(0, Bolt, "R", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(before + 1));
        }

        [Test]
        public void OneRowOfADieTableHappens()
        {
            var results = Enumerable.Range(0, 12).Select(skipped =>
            {
                var game = Start();
                for (var i = 0; i < skipped; i++) game.State.Random.Next(20);
                game.Resolve(0, Real("Swarming Goblins"), "CCCCR");
                game.ResolveStack();
                return game.Named(0, "Goblin").Count;
            }).ToList();
            Assert.That(results, Is.All.InRange(1, 3));
            Assert.That(results.Distinct().Count(), Is.GreaterThan(1));
        }

        // ---------------------------------------------------------------- Chosen players, numbers and types

        [Test]
        public void StuffyDollHurtsTheChosenPlayer()
        {
            var game = Start();
            var doll = game.Resolve(0, Real("Stuffy Doll"), "CCCCC");
            game.Say(game.Player(2).Name);
            game.ResolveStack();
            game.Resolve(0, Bolt, "R", TestGame.On(doll));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(1).Life, doll.Zone), Is.EqualTo((37, 40, ZoneType.Battlefield)));
        }

        [Test]
        public void TalionWatchesForTheChosenNumber()
        {
            var game = Start();
            game.Resolve(0, Real("Talion, the Kindly Lord"), "CCUB");
            game.Say("2");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var life = game.Player(1).Life;
            game.Resolve(1, Creature("Ox", "{3}", 3, 3), "CCC");
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
            game.Resolve(1, Creature("Giant", "{5}", 5, 2), "CCCCC");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(life - 2));
        }

        [Test]
        public void MultiversalPassageIsTheChosenLandType()
        {
            var game = Start();
            var land = game.Put(0, Real("Multiversal Passage"), ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(game.Options.Count, Is.EqualTo(5));
            game.Say("Forest", "Pay 2 life");
            Assert.That((land.Effective.HasType("Forest"), land.IsTapped, game.Player(0).Life), Is.EqualTo((true, false, 38)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Any(a => a.CardId == land.InstanceId), Is.True);
        }

        [Test]
        public void LandsBecomeTheChosenBasicTypeToo()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, TestGame.Forest), game.Put(1, TestGame.Forest));
            game.Resolve(0, MockDecks.Card("Painter", "{G}", "Creature — Bear", "As this creature enters, choose a basic land type.\nLands you control are the chosen type in addition to their other types.", 2, 2), "G");
            game.Say("Island");
            Assert.That((mine.Effective.HasType("Island"), mine.Effective.HasType("Forest"), theirs.Effective.HasType("Island")), Is.EqualTo((true, true, false)));
            var made = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == mine.InstanceId).Select(a => a.Describe(game.State)).ToList();
            Assert.That(string.Join(" ", made), Does.Contain("{U}").And.Contain("{G}"));
        }

        // ---------------------------------------------------------------- Rules that are always true

        [Test]
        public void VoidWinnowerStopsEvenSpellsAndBlockers()
        {
            var game = Start();
            var winnower = game.Put(0, Real("Void Winnower"));
            winnower.SummoningSickness = false;
            var (bear, ox) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ox", "{3}", 3, 3)));
            game.Attack((winnower, GameTarget.Player(1)));
            game.PassAround();
            Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, new BlockDeclaration(bear.InstanceId, winnower.InstanceId))), Is.Not.Null);
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(ox.InstanceId, winnower.InstanceId)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var (even, odd) = (game.Put(1, TestGame.Bear, ZoneType.Hand), game.Put(1, Creature("Elk", "{3}", 3, 3), ZoneType.Hand));
            game.GiveMana(1, "GGGG");
            Assert.That((CanCast(game, 1, even), CanCast(game, 1, odd)), Is.EqualTo((false, true)));
        }

        [Test]
        public void SmokeUntapsOneCreature()
        {
            var game = Start();
            game.Put(0, Real("Smoke"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Bear)).ToList();
            foreach (var bear in bears) bear.IsTapped = true;
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(bears.Count(b => !b.IsTapped), Is.EqualTo(1));
        }

        [Test]
        public void WinterOrbOnlyWorksWhileItIsUntapped()
        {
            foreach (var isTapped in new[] { false, true })
            {
                var game = Start();
                var orb = game.Put(0, Real("Winter Orb"));
                orb.IsTapped = isTapped;
                var lands = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Forest)).ToList();
                foreach (var land in lands) land.IsTapped = true;
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(lands.Count(b => !b.IsTapped), Is.EqualTo(isTapped ? 3 : 1));
            }
        }

        [Test]
        public void TeferiWorksOnTheTurnsOfOthers()
        {
            var game = Start();
            var teferi = game.Put(0, Real("Teferi, Master of Time"));
            ((IGameEffects)game.Engine).AddCounters(teferi.InstanceId, CounterType.Loyalty, 3);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Put(1, TestGame.Bear);
            PassTo(game, 0);
            game.Use(0, teferi, "-3", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(game.Player(1).Battlefield.Contains(bear), Is.False);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == teferi.InstanceId), Is.False);
        }

        [Test]
        public void EquipAtAnyTimeWithLeoninShikari()
        {
            foreach (var hasShikari in new[] { false, true })
            {
                var game = Start();
                var bear = game.Put(0, TestGame.Bear);
                game.Put(0, MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {1}"));
                if (hasShikari) game.Put(0, Real("Leonin Shikari"));
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                PassTo(game, 0);
                game.GiveMana(0, "C");
                Assert.That(game.CountActions<ActivateAbility>(0) > 0, Is.EqualTo(hasShikari));
                Assert.That(bear.Power, Is.EqualTo(2));
            }
        }

        [Test]
        public void LaviniaCountersWhatWasFree()
        {
            var game = Start();
            game.Put(0, Real("Lavinia, Azorius Renegade"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var free = game.Cast(1, Creature("Moth", "{0}", 1, 1), "");
            game.ResolveStack();
            Assert.That(free.Zone, Is.EqualTo(ZoneType.Graveyard));
            var rock = game.Put(1, MockDecks.Card("Monolith", "{4}", "Artifact", ""), ZoneType.Hand);
            game.GiveMana(1, "CCCC");
            Assert.That(CanCast(game, 1, rock), Is.False);
            for (var i = 0; i < 4; i++) game.Put(1, TestGame.Forest);
            Assert.That(CanCast(game, 1, rock), Is.True);
        }

        [Test]
        public void AlexiosNeverAttacksItsOwner()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.EndStep);
            var alexios = game.Put(0, Real("Alexios, Deimos of Kosmos"));
            game.AdvanceTo(TurnStep.Draw, 1);
            Assert.That((alexios.ControllerId, alexios.Power, alexios.HasKeyword(Keyword.Haste)), Is.EqualTo((1, 5, true)));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(alexios.InstanceId, GameTarget.Player(0)))), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(1, new AttackDeclaration(alexios.InstanceId, GameTarget.Player(2)))), Is.Null);
        }

        // ---------------------------------------------------------------- Spells of others

        [Test]
        public void CommandeerTakesASpellWithNewTargets()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Cast(1, Bolt, "R", GameTarget.Player(0));
            PassTo(game, 0);
            game.Cast(0, Real("Commandeer"), "CCCCCUU", TestGame.On(bolt));
            game.PassAround();
            game.Say(game.Player(1).Name);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, bolt.OwnerId, bolt.Zone), Is.EqualTo((40, 37, 1, ZoneType.Graveyard)));
        }

        [Test]
        public void ATakenPermanentSpellEntersUnderYourControl()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var rock = game.Cast(1, Rock, "CC");
            PassTo(game, 0);
            game.Cast(0, Real("Commandeer"), "CCCCCUU", TestGame.On(rock));
            game.ResolveStack();
            Assert.That((rock.Zone, rock.ControllerId, rock.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void SyncopateExilesWhatIsNotPaidFor()
        {
            foreach (var pays in new[] { false, true })
            {
                var game = Start();
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                var bear = game.Cast(1, TestGame.Bear, pays ? "CGCC" : "CGC");
                PassTo(game, 0);
                var syncopate = game.Put(0, Real("Syncopate"), ZoneType.Hand);
                game.GiveMana(0, "CCU");
                game.Submit(new CastSpell(0, syncopate.InstanceId, targets: new[] { TestGame.On(bear) }, x: 2));
                game.ResolveStack();
                if (pays) game.ResolveStack("Pay");
                Assert.That(bear.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Exile));
            }
        }

        [Test]
        public void SurveilOnlyWhenTheyPay()
        {
            var game = Start();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bear = game.Cast(1, TestGame.Bear, "CGCC");
            PassTo(game, 0);
            game.Cast(0, Real("Don't Make a Sound"), "CU", TestGame.On(bear));
            game.PassAround();
            game.Say("Pay", "graveyard", "graveyard");
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(3));
        }

        [Test]
        public void TheOwnerMayCastWhatTheExtortionistExiled()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Aerial Extortionist"), "CCCWW");
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CG");
            Assert.That(CanCast(game, 1, bear), Is.True);
            var hand = game.Player(0).Hand.Count;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(a => a.CardId == bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 1, hand + 1)));
        }

        // ---------------------------------------------------------------- What the sentence before did

        [Test]
        public void AngerOfTheGodsExilesWhoeverItHurt()
        {
            var game = Start();
            var ox = game.Put(1, Creature("Ox", "{3}", 3, 5));
            game.Resolve(0, Real("Anger of the Gods"), "CRR");
            var late = game.Put(1, TestGame.Bear);
            game.Resolve(0, Kill, "B", TestGame.On(ox));
            game.Resolve(0, Kill, "B", TestGame.On(late));
            Assert.That((ox.Zone, late.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void TheExileOnlyLastsThisTurn()
        {
            var game = Start();
            var ox = game.Put(1, Creature("Ox", "{3}", 3, 5));
            game.Resolve(0, Real("Combustion Technique"), "CR", TestGame.On(ox));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Kill, "B", TestGame.On(ox));
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACardOnlyForAPermanentOfYourOwn()
        {
            var game = Start();
            var (mine, theirs) = (game.Put(0, Rock), game.Put(1, Rock));
            game.Resolve(0, Real("Geistwave"), "CU", TestGame.On(theirs));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
            game.Resolve(0, Real("Geistwave"), "CU", TestGame.On(mine));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void GleefulDemolitionPaysForYourOwnArtifact()
        {
            var game = Start();
            game.Resolve(0, Real("Gleeful Demolition"), "R", TestGame.On(game.Put(1, Rock)));
            Assert.That(game.Named(0, "Phyrexian Goblin").Count, Is.EqualTo(0));
            game.Resolve(0, Real("Gleeful Demolition"), "R", TestGame.On(game.Put(0, Rock)));
            Assert.That(game.Named(0, "Phyrexian Goblin").Count, Is.EqualTo(3));
        }

        [Test]
        public void GrindstoneRepeatsForCardsThatShareAColor()
        {
            var game = Start();
            var stone = game.Put(0, Real("Grindstone"));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.PutOnTop(1, TestGame.Forest);
            game.PutOnTop(1, TestGame.Forest);
            game.PutOnTop(1, TestGame.Forest);
            for (var i = 0; i < 5; i++) game.PutOnTop(1, TestGame.Bear);
            game.GiveMana(0, "CCC");
            game.Use(0, stone, "mills", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((game.Player(1).Graveyard.Count, game.Player(1).Library.Count), Is.EqualTo((6, 2)));
        }

        [Test]
        public void EmpowerMakesAJaceAndThenStrengthensIt()
        {
            var game = Start();
            game.Resolve(0, Real("Way of the Necromancer"), "CB");
            game.ResolveStack();
            var jace = game.Named(0, "Jace").Single();
            Assert.That((jace.IsPlaneswalker, jace.Loyalty), Is.EqualTo((true, 2)));
            game.Resolve(0, Real("Way of the Paradox"), "CCG");
            game.ResolveStack();
            Assert.That((game.Named(0, "Jace").Count, jace.Loyalty), Is.EqualTo((1, 7)));
            game.Use(0, jace, "-3");
            game.ResolveStack();
            Assert.That((jace.Loyalty, game.Player(0).Hand.Count), Is.EqualTo((4, 1)));
        }

        [Test]
        public void TheControllerMaySacrificeTheChosenPermanent()
        {
            foreach (var sacrifices in new[] { false, true })
            {
                var game = Start();
                var (athlete, rock) = (game.Put(0, Real("Star Athlete")), game.Put(1, Rock));
                athlete.SummoningSickness = false;
                game.Attack((athlete, GameTarget.Player(1)));
                game.Say("Rock");
                game.ResolveStack();
                Assert.That((game.State.DecisionPlayerId, game.State.PendingChoice.Prompt.Contains("Rock")), Is.EqualTo((1, true)));
                game.ResolveStack(sacrifices ? "Yes" : "No");
                Assert.That((rock.Zone, athlete.Zone, game.Player(1).Life), Is.EqualTo((sacrifices ? ZoneType.Graveyard : ZoneType.Battlefield, ZoneType.Battlefield, sacrifices ? 40 : 35)));
            }
        }

        // ---------------------------------------------------------------- More sentences

        [Test]
        public void ValakutExplorationEmptiesItselfAtTheEndOfYourTurn()
        {
            var game = Start();
            game.Put(0, Real("Valakut Exploration"));
            for (var i = 0; i < 2; i++) game.Engine.MoveCard(game.Put(0, TestGame.Forest, ZoneType.Hand), ZoneType.Battlefield);
            game.Resolve(0, Rock, "CC");
            game.ResolveStack();
            var exiled = game.Player(0).Exile.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(exiled - game.Player(0).Exile.Count, Is.EqualTo(40 - game.Player(1).Life));
        }

        [Test]
        public void KlothysAsksWhatWasExiled()
        {
            var game = Start();
            game.Put(0, Real("Klothys, God of Destiny"));
            var forest = game.Put(1, TestGame.Forest, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            PassUntilAsked(game);
            game.ResolveStack("Add {G}");
            Assert.That((forest.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 40)));
        }

        [Test]
        public void MeathookMassacreLetsTheirControllerPay()
        {
            foreach (var pays in new[] { false, true })
            {
                var game = Start();
                game.Put(0, Real("Meathook Massacre II"));
                var bear = game.Put(1, TestGame.Bear);
                game.Resolve(0, Kill, "B", TestGame.On(bear));
                game.ResolveStack();
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                game.ResolveStack(pays ? "Pay 3 life" : "Don't");
                Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo(pays ? (ZoneType.Graveyard, 37) : (ZoneType.Battlefield, 40)));
                if (!pays) Assert.That((bear.ControllerId, bear.GetCounters(CounterType.Finality)), Is.EqualTo((0, 1)));
            }
        }

        [Test]
        public void FatalPushDependsOnRevolt()
        {
            var game = Start();
            var ox = game.Put(1, Creature("Ox", "{4}", 4, 4));
            game.Resolve(0, Real("Fatal Push"), "B", TestGame.On(ox));
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(game.Put(0, Rock), ZoneType.Graveyard);
            game.Resolve(0, Real("Fatal Push"), "B", TestGame.On(ox));
            Assert.That(ox.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TreeOfRedemptionSwapsLifeAndToughness()
        {
            var game = Start();
            var tree = game.Put(0, Real("Tree of Redemption"));
            tree.SummoningSickness = false;
            game.Player(0).Life = 4;
            game.Use(0, tree, "Exchange");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, tree.Toughness), Is.EqualTo((13, 4)));
        }

        [Test]
        public void OthersKeepTheirEmblem()
        {
            var game = Start();
            var nixilis = game.Put(0, Real("Ob Nixilis Reignited"));
            ((IGameEffects)game.Engine).AddCounters(nixilis.InstanceId, CounterType.Loyalty, 8);
            game.Use(0, nixilis, "-8", GameTarget.Player(1));
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Look", "{U}", "Sorcery", "Draw two cards."), "U");
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((36, 40)));
        }

        [Test]
        public void ExtractFromDarknessTakesFromAnyGraveyard()
        {
            var game = Start();
            var ox = game.Put(2, Creature("Ox", "{3}", 3, 3), ZoneType.Graveyard);
            game.Resolve(0, Real("Extract from Darkness"), "CCCUB");
            game.ResolveStack();
            Assert.That((ox.Zone, ox.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        [Test]
        public void RiverOfTearsLooksForTheLandOfThisTurn()
        {
            var game = Start();
            game.Put(0, Real("River of Tears"));
            string Made() => string.Join("", LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Select(a => a.Describe(game.State)));
            Assert.That(Made(), Does.Contain("{U}").And.Not.Contain("{B}"));
            game.Submit(new PlayLand(0, game.Put(0, TestGame.Forest, ZoneType.Hand).InstanceId));
            Assert.That(Made(), Does.Contain("{B}").And.Not.Contain("{U}"));
        }

        [Test]
        public void PuzzleBoxGivesANewHand()
        {
            var game = Start();
            game.Put(0, Real("Teferi's Puzzle Box"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(1, TestGame.Bear, ZoneType.Hand)).ToList();
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Library));
            Assert.That(game.Player(1).Hand.Count, Is.EqualTo(4));
        }

        [Test]
        public void BaneOfBalaGedMakesThemExile()
        {
            var game = Start();
            var bane = game.Put(0, Real("Bane of Bala Ged"));
            bane.SummoningSickness = false;
            var mine = Enumerable.Range(0, 3).Select(_ => game.Put(1, Rock)).ToList();
            game.Attack((bane, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.ResolveStack("Rock", "Rock");
            Assert.That(mine.Count(o => o.Zone == ZoneType.Exile), Is.EqualTo(2));
        }
    }
}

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
    /// Cards whose sentences stood alone until now: mana that depends on a choice, tokens of opponents, spells that are copied while they are
    /// on the stack, second end steps and creatures that borrow abilities. With the official text of real cards.
    /// </summary>
    public sealed class RemainingWordsTests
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

        // ---------------------------------------------------------------- Mana and lands

        [Test]
        public void ExtraplanarLensDoublesLandsWithTheName()
        {
            var game = Start();
            var (exiled, forest, theirs, plains) = (game.Put(0, TestGame.Forest), game.Put(0, TestGame.Forest), game.Put(1, TestGame.Forest), game.Put(0, Plains));
            game.Cast(0, Real("Extraplanar Lens"), "CCC");
            game.ResolveStack("Forest", "Yes");
            Assert.That(exiled.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(Mana(game), Is.EqualTo(2));
            game.Submit(new TapForMana(0, plains.InstanceId));
            Assert.That(Mana(game), Is.EqualTo(3), "another name");
            game.Pass();
            game.Submit(new TapForMana(1, theirs.InstanceId));
            Assert.That(Mana(game, 1), Is.EqualTo(2), "whoever controls the land");
        }

        [Test]
        public void GauntletOfPowerCountsOnlyTheChosenColor()
        {
            var game = Start();
            var (forest, plains, bear) = (game.Put(0, TestGame.Forest), game.Put(0, Plains), game.Put(1, TestGame.Bear));
            var white = game.Put(0, Creature("White", "{W}", 1, 1));
            game.Cast(0, Real("Gauntlet of Power"), "CCCCC");
            game.ResolveStack("Green");
            Assert.That((bear.Power, white.Power), Is.EqualTo((3, 1)));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(Mana(game), Is.EqualTo(2));
            game.Submit(new TapForMana(0, plains.InstanceId));
            Assert.That(Mana(game), Is.EqualTo(3));
        }

        [Test]
        public void VirtueOfStrengthTriplesOwnBasicLands()
        {
            var game = Start();
            game.Put(0, Two("Virtue of Strength"));
            var (forest, theirs) = (game.Put(0, TestGame.Forest), game.Put(1, TestGame.Forest));
            game.Submit(new TapForMana(0, forest.InstanceId));
            Assert.That(Mana(game), Is.EqualTo(3));
            game.Pass();
            game.Submit(new TapForMana(1, theirs.InstanceId));
            Assert.That(Mana(game, 1), Is.EqualTo(1));
        }

        [Test]
        public void OpenTheWayIsLimitedByTheNumberOfPlayers()
        {
            var game = Start();
            var card = game.Put(0, Real("Open the Way"), ZoneType.Hand);
            game.GiveMana(0, "GGGGGGGGGG");
            game.AssertRejected(new CastSpell(0, card.InstanceId, x: 5), "");
            var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
            game.Submit(new CastSpell(0, card.InstanceId, x: 4));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands, Is.EqualTo(4));
        }

        [Test]
        public void TheBlackGateStopsBlocksOfThePlayerWithTheMostLife()
        {
            var game = Start();
            var gate = game.Put(0, Real("The Black Gate"));
            var attacker = game.Put(0, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            Effects(game).ChangeLife(2, 5);
            game.GiveMana(0, "BB");
            game.Use(0, gate, "most life", TestGame.On(attacker));
            game.ResolveStack();
            if (game.State.PendingChoice != null) game.ResolveStack("P2");
            game.Fight(attacker, At(2));
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority), "nobody can block");
            game.PassAround();
            Assert.That(game.Player(2).Life, Is.EqualTo(43));
        }

        [Test]
        public void TinderWallHurtsOnlyWhatItBlocks()
        {
            var game = Start();
            var (attacker, other, wall) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(1, Real("Tinder Wall")));
            game.Fight(attacker, At(1), wall);
            game.Pass();
            game.GiveMana(1, "R");
            game.Use(1, wall, "2 damage", TestGame.On(attacker));
            game.ResolveStack();
            Assert.That((attacker.Zone, other.Zone, wall.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Tokens and copies

        [Test]
        public void KambalCopiesTokensOfOpponentsOncePerTurn()
        {
            var game = Start();
            game.Put(0, Real("Kambal, Profiteering Mayor"));
            game.Pass();
            game.Cast(1, TestCards.RaiseTheAlarm, "WW");
            game.ResolveStack();
            Assert.That((game.Named(0, "Soldier").Count, game.Named(0, "Soldier").All(c => c.IsTapped)), Is.EqualTo((2, true)));
            Assert.That(Lives(game), Is.EqualTo(new[] { 41, 39, 39, 39 }));
            game.Pass();
            game.Cast(1, TestCards.RaiseTheAlarm, "WW");
            game.ResolveStack();
            Assert.That(game.Named(0, "Soldier").Count, Is.EqualTo(2), "only once each turn");
        }

        [Test]
        public void DoubleMajorCopiesACreatureSpellThatIsNotLegendary()
        {
            var game = Start();
            var spell = game.Cast(0, TestCards.WithStats(MockDecks.Card("Boss", "{G}", "Legendary Creature — Bear", "Trample"), "2", "2"), "G");
            game.Cast(0, Real("Double Major"), "GU", TestGame.On(spell));
            game.ResolveStack();
            var both = game.Named(0, "Boss");
            Assert.That((both.Count, both.Count(c => c.IsToken), both.Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo((2, 1, 1)));
        }

        [Test]
        public void TwinningStaffMakesOneMoreCopy()
        {
            var game = Start();
            var staff = game.Put(0, Real("Twinning Staff"));
            var spell = game.Cast(0, Bolt, "R", At(1));
            game.GiveMana(0, "CCCCCCC");
            game.Use(0, staff, "Copy target", TestGame.On(spell));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(31), "the spell and two copies");
        }

        [Test]
        public void MuddleBecomesACopyWithMyriad()
        {
            var game = Start();
            var muddle = game.Put(0, Real("Muddle, the Ever-Changing"));
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Bolt, "R", At(1));
            game.ResolveStack("Bear");
            Assert.That(muddle.Name, Is.EqualTo("Bear"));
            game.Attack((muddle, At(1)));
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(game.Named(0, "Bear").Count(c => c.IsToken), Is.EqualTo(2), "one for each other opponent");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Named(0, "Bear").Single(c => c != muddle), Is.EqualTo(bear));
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(muddle.Name, Does.StartWith("Muddle"));
        }

        [Test]
        public void MalcolmFindsATreasureForEachOpponentHurt()
        {
            var game = Start();
            var malcolm = game.Put(0, Real("Malcolm, Keen-Eyed Navigator"));
            var pirates = Enumerable.Range(0, 2).Select(i => game.Put(0, Creature("Mate", "{U}", 1, 1, "Pirate"))).ToList();
            game.Attack((malcolm, At(1)), (pirates[0], At(1)), (pirates[1], At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Dying, returning, end steps

        [Test]
        public void NineLivesFamiliarReturnsWithOneCounterFewer()
        {
            var game = Start();
            var cat = game.Cast(0, Real("Nine-Lives Familiar"), "BBB");
            game.ResolveStack();
            Assert.That(cat.GetCounters("revival"), Is.EqualTo(8));
            game.Resolve(0, Kill, "B", TestGame.On(cat));
            game.ResolveStack();
            Assert.That(cat.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((cat.Zone, cat.GetCounters("revival")), Is.EqualTo((ZoneType.Battlefield, 7)));
        }

        [Test]
        public void YshtolaRhulAddsOnlyOneEndStep()
        {
            var game = Start();
            game.Put(0, Real("Y'shtola Rhul"));
            var bear = game.Put(0, TestGame.Bear);
            var returns = 0;
            var turn = game.State.TurnNumber;
            for (var i = 0; i < 200 && game.State.TurnNumber == turn; i++)
            {
                var before = bear.ZoneChangeCount;
                if (game.State.PendingChoice != null) game.Choose(game.State.PendingChoice.Type, game.State.Step == TurnStep.EndStep ? "Bear" : "");
                else if (game.State.Decision == DecisionType.DeclareAttackers) game.Submit(new DeclareAttackers(0));
                else game.Pass();
                if (bear.ZoneChangeCount > before) returns++;
            }
            Assert.That((returns, bear.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
        }

        [Test]
        public void SemestersEndReturnsEverythingWithACounter()
        {
            var game = Start();
            var (a, b, theirs) = (game.Put(0, TestGame.Bear), game.Put(0, Real("Teferi, Temporal Pilgrim")), game.Put(1, TestGame.Bear));
            game.Cast(0, Real("Semester's End"), "WWWW", TestGame.On(a), TestGame.On(b));
            game.ResolveStack();
            Assert.That((a.Zone, b.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((a.Zone, Counters(a), b.Loyalty), Is.EqualTo((ZoneType.Battlefield, 1, 5)));
        }

        [Test]
        public void TeferisTimeTwistReturnsACreatureLarger()
        {
            var game = Start();
            var (bear, rock) = (game.Put(0, TestGame.Bear), game.Put(0, Rock));
            game.Resolve(0, Real("Teferi's Time Twist"), "UU", TestGame.On(bear));
            game.Resolve(0, Real("Teferi's Time Twist"), "UU", TestGame.On(rock));
            Assert.That((bear.Zone, rock.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.AdvanceTo(TurnStep.EndStep);
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Zone, Counters(bear), rock.Zone, Counters(rock)), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Battlefield, 0)));
        }

        [Test]
        public void SephirothTransformsAtTheFourthDeathOfATurn()
        {
            var game = Start();
            var hero = game.Put(0, Two("Sephiroth, Fabled SOLDIER"));
            for (var i = 0; i < 4; i++)
            {
                Assert.That(hero.Name, Does.Contain("Fabled"));
                var bear = game.Put(1, TestGame.Bear);
                game.Resolve(0, Kill, "B", TestGame.On(bear));
                game.ResolveStack("P1");
            }
            Assert.That((hero.Name, game.Player(1).Life, game.Player(0).Life), Is.EqualTo(("Sephiroth, One-Winged Angel", 36, 44)));
            game.Resolve(0, Kill, "B", TestGame.On(hero));
            game.ResolveStack("P1");
            Assert.That(game.Player(1).Life, Is.EqualTo(35), "the emblem stays");
        }

        // ---------------------------------------------------------------- Targets, protection and borrowed abilities

        [Test]
        public void NowhereToRunSwitchesHexproofAndWardOff()
        {
            var game = Start();
            game.Put(0, Real("Nowhere to Run"));
            var safe = game.Put(1, TestCards.WithStats(MockDecks.Card("Safe", "{G}", "Creature — Bear", "Hexproof"), "2", "2"));
            var warded = game.Put(1, TestCards.WithStats(MockDecks.Card("Warded", "{G}", "Creature — Bear", "Ward {3}"), "2", "2"));
            game.Resolve(0, Kill, "B", TestGame.On(safe));
            game.Cast(0, Kill, "B", TestGame.On(warded));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "ward does not trigger");
            game.ResolveStack();
            Assert.That((safe.Zone, warded.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void SerrasEmissaryProtectsThePlayerToo()
        {
            var game = Start();
            game.Cast(0, Real("Serra's Emissary"), "WWWWWWW");
            game.ResolveStack("Instant");
            var bear = game.Put(0, TestGame.Bear);
            game.Pass();
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }), "");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { TestGame.On(bear) }), "");
            game.Submit(new CastSpell(1, bolt.InstanceId, targets: new[] { At(2) }));
        }

        [Test]
        public void DranaAndLinvalaTakeAbilitiesOfOpponents()
        {
            var game = Start();
            var pair = game.Put(0, Real("Drana and Linvala"));
            var pinger = game.Put(1, TestCards.WithStats(MockDecks.Card("Pinger", "{R}", "Creature — Wizard", "{T}: Pinger deals 1 damage to any target."), "2", "2"));
            Assert.That(pair.Effective.Activated.Count, Is.EqualTo(1));
            game.Use(0, pair, "1 damage", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.Pass();
            Assert.That(game.CountActions<ActivateAbility>(1), Is.EqualTo(0), "theirs cannot be activated");
        }

        [Test]
        public void DereviComesFromTheCommandZone()
        {
            var game = Start();
            var derevi = game.Put(0, Real("Derevi, Empyrial Tactician"), ZoneType.Command, true);
            var land = game.Put(1, TestGame.Forest);
            game.GiveMana(0, "GWUG");
            game.Use(0, derevi, "command zone");
            game.ResolveStack();
            Assert.That(derevi.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Say("Forest (P1)");
            game.ResolveStack("Yes", "Tap");
            Assert.That(land.IsTapped, Is.True);
        }

        [Test]
        public void ZhulodokCascadesTwiceForLargeColorlessSpells()
        {
            var game = Start();
            game.Put(0, Real("Zhulodok, Void Gorger"));
            game.PutOnTop(0, Rock);
            game.PutOnTop(0, Rock);
            var large = game.Cast(0, MockDecks.Card("Huge", "{7}", "Artifact", ""), "CCCCCCC");
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.TriggerOrder), "two of them");
            game.Choose(0);
            game.ResolveStack("Cast", "Cast");
            Assert.That((game.Named(0, "Rock").Count, large.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
        }

        [Test]
        public void LethalSchemeLetsTheHelpersConnive()
        {
            var game = Start();
            var helper = game.Put(0, Creature("Helper", "{B}", 1, 1));
            var victim = game.Put(1, TestGame.Bear);
            game.PutOnTop(0, Rock);
            var scheme = game.Put(0, Real("Lethal Scheme"), ZoneType.Hand);
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, scheme.InstanceId, targets: new[] { TestGame.On(victim) }));
            if (game.State.PendingChoice != null) game.Say("Helper");
            Assert.That(helper.IsTapped, Is.True);
            game.ResolveStack();
            Assert.That((victim.Zone, Counters(helper), game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1, 0)));
        }

        [Test]
        public void GreatTrainHeistPaysForDamageToTheChosenOpponent()
        {
            var game = Start();
            var (a, b) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            var heist = game.Put(0, Real("Great Train Heist"), ZoneType.Hand);
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, heist.InstanceId, modes: new[] { 2 }, targets: new[] { At(1) }));
            game.ResolveStack();
            game.Attack((a, At(1)), (b, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Treasure").All(c => c.IsTapped)), Is.EqualTo((1, true)));
        }

        [Test]
        public void GreatTrainHeistUntapsForASecondCombat()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((bear, At(1)));
            var heist = game.Put(0, Real("Great Train Heist"), ZoneType.Hand);
            game.GiveMana(0, "RRRR");
            game.Submit(new CastSpell(0, heist.InstanceId, modes: new[] { 0 }));
            game.ResolveStack();
            Assert.That(bear.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.EndOfCombat);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        // ---------------------------------------------------------------- Choices

        [Test]
        public void KefkaCountsTheTypesThatEverybodyDiscarded()
        {
            var game = Start();
            game.Put(1, Rock, ZoneType.Hand);
            game.Put(2, TestGame.Forest, ZoneType.Hand);
            game.Put(3, Rock, ZoneType.Hand);
            game.Cast(0, Two("Kefka, Court Mage"), "UBRCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 2, 0, 0, 0 }), "an artifact and a land");
        }

        [Test]
        public void VraskaFillsPoisonUpToNine()
        {
            var game = Start();
            var vraska = game.Put(0, Real("Vraska, Betrayal's Sting"));
            Effects(game).AddCounters(vraska.InstanceId, CounterType.Loyalty, 3);
            Effects(game).AddPoison(1, 4);
            game.Use(0, vraska, "nine poison", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).PoisonCounters, Is.EqualTo(9));
        }

        [Test]
        public void ValgavothLetsItsPlayerPlayWhatItExiled()
        {
            var game = Start();
            game.Put(0, Real("Valgavoth, Terror Eater"));
            var (bear, own) = (game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Resolve(0, Kill, "B", TestGame.On(bear));
            game.Resolve(0, Kill, "B", TestGame.On(own));
            Assert.That((bear.Zone, own.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard)));
            var life = game.Player(0).Life;
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(c => c.CardId == bear.InstanceId));
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, life - game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 0, 2)));
        }

        [Test]
        public void EverybodyLivesKeepsEveryoneInTheGame()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Everybody Lives!"), "WW");
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            Effects(game).ChangeLife(1, -50);
            Assert.That((bear.Zone, game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((ZoneType.Battlefield, 40, false)));
        }
    }
}

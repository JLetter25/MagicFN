using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Wordings that are close to ones that were read before, and small sentences that many cards share, with the official text of real cards.
    /// </summary>
    public sealed class NearWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();

        private static CastSpell FindCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId);
        private static bool CanCast(TestGame game, int player, CardInstance card) => FindCast(game, player, card) != null;

        private static void SetLoyalty(TestGame game, CardInstance card, int loyalty) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "loyalty", loyalty);

        /// <summary>Everybody passes until it is this player's turn to act.</summary>
        private static void PassTo(TestGame game, int player)
        {
            while (game.State.DecisionPlayerId != player) game.Pass();
        }

        // Every one of these players decides or does something alone

        [Test]
        public void EachOpponentOfTheCasterMayDrawByThemselves()
        {
            var game = Start();
            game.Main(1);
            game.Put(0, Real("Heartwood Storyteller"));
            var before = game.State.Players.Select(p => p.Library.Count).ToArray();
            game.Resolve(1, Rock, "CC");
            game.ResolveStack();
            // In turn order, so P0 comes last.
            game.Say("No", "Yes", "Yes");
            game.ResolveStack();
            var drawn = game.State.Players.Select((p, i) => before[i] - p.Library.Count).ToArray();
            Assert.That(drawn, Is.EqualTo(new[] { 1, 0, 0, 1 }));
        }

        [Test]
        public void HalfTheCreaturesAreSacrificed()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            for (var i = 0; i < 10; i++) game.Put(0, TestGame.Forest);
            game.Cast(0, Real("Vona's Hunger"), "CCB");
            game.ResolveStack("Bear", "Bear");
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(1));
        }

        [Test]
        public void WithoutTheBlessingEachOpponentSacrificesOne()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            game.Cast(0, Real("Vona's Hunger"), "CCB");
            game.ResolveStack("Bear");
            Assert.That(game.Named(1, "Bear").Count, Is.EqualTo(2));
        }

        [Test]
        public void ZodiarkTakesHalfOfWhatIsNoGodAndGrows()
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Bear);
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            var god = game.Cast(0, Real("Zodiark, Umbral God"), "BBBBB");
            game.ResolveStack("Bear", "Bear");
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Count, god.Power), Is.EqualTo((1, 2, 7)));
        }

        [Test]
        public void WhoCannotSacrificeDiscards()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            var cards = new[] { game.Put(1, Rock, ZoneType.Hand), game.Put(2, Rock, ZoneType.Hand) };
            game.Cast(0, Real("Momentum Breaker"), "CB");
            game.ResolveStack();
            Assert.That(Zones(bear, cards[0], cards[1]), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Hand, ZoneType.Graveyard }));
        }

        [Test]
        public void TheLeastPowerIsSacrificed()
        {
            var game = Start();
            var king = game.Put(0, Real("Witch-king, Bringer of Ruin"));
            var (small, large) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ogre", "{3}", 4, 4)));
            game.Attack((king, At(1)));
            game.ResolveStack();
            Assert.That(Zones(small, large), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void PapalymoHurtsEverybodyButOnlyTheHurtSacrifice()
        {
            var game = Start();
            var elf = game.Put(0, Real("Papalymo Totolymo"));
            game.Cast(0, Rock, "CC");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((41, 39, 39)));
            game.Main(1);
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            game.Resolve(1, Bolt, "R", At(1));
            PassTo(game, 0);
            game.GiveMana(0, "CCCC");
            game.Use(0, elf, "Sacrifice");
            game.ResolveStack();
            Assert.That(Zones(bears), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        // Life totals

        [Test]
        public void EverybodyGetsTheLowestLifeTotal()
        {
            var game = Start();
            game.Player(2).Life = 7;
            game.Resolve(0, Real("Repay in Kind"), "CCCCCBB");
            Assert.That(game.State.Players.Select(p => p.Life), Is.All.EqualTo(7));
        }

        [Test]
        public void RevengeDoublesAndHalves()
        {
            var game = Start();
            game.Player(1).Life = 15;
            var card = game.Put(0, Two("Revival"), ZoneType.Hand);
            game.GiveMana(0, "CCCCWB");
            game.Submit(new CastSpell(0, card.InstanceId, card.PlayableFaces.Last(), new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((80, 7)));
        }

        [Test]
        public void TwoPlayersExchangeTheirLife()
        {
            foreach (var isAllowed in new[] { true, false })
            {
                var game = Start();
                game.Player(0).Life = 5;
                if (!isAllowed) game.Put(1, MockDecks.Card("Curse", "{R}", "Enchantment", "Players can't gain life."));
                game.Resolve(0, MockDecks.Card("Swap", "{B}", "Sorcery", "Exchange life totals with target opponent."), "B", At(1));
                Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo(isAllowed ? (40, 5) : (5, 40)));
            }
        }

        [Test]
        public void TheTaskmasterBorrowsFromEveryOpponent()
        {
            var game = Start();
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            bears[0].IsTapped = true;
            game.Cast(0, Real("Hideous Taskmaster"), "CCCCCCR");
            game.ResolveStack("Bear", "Bear");
            Assert.That(bears.All(b => b.ControllerId == 0 && !b.IsTapped && b.HasKeyword(Keyword.Haste) && b.HasKeyword(Keyword.Trample)), Is.True);
        }

        [Test]
        public void MalignusLooksAtTheHighestLifeOfAnOpponent()
        {
            var game = Start();
            game.Player(0).Life = 60;
            game.Player(1).Life = 31;
            game.Player(2).Life = 5;
            game.Player(3).Life = 6;
            Assert.That(game.Put(0, Real("Malignus")).Power, Is.EqualTo(16));
        }

        [Test]
        public void TheMasterMillsWhatWasLost()
        {
            var game = Start();
            var master = game.Put(0, Real("The Master of Lake-town"));
            game.Resolve(0, Bolt, "R", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(3));
            for (var i = 0; i < 4; i++) game.Put(1, Rock, ZoneType.Graveyard);
            var before = game.Player(0).Library.Count;
            game.Resolve(0, Kill, "B", TestGame.On(master));
            game.ResolveStack();
            Assert.That(before - game.Player(0).Library.Count, Is.EqualTo(1));
        }

        // What dies, and what is smaller

        [Test]
        public void ColfenorReturnsLesserToughness()
        {
            var game = Start();
            game.Put(0, Real("Colfenor, the Last Yew"));
            var ogre = game.Put(0, Creature("Ogre", "{3}", 1, 3));
            var (bear, wall) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Creature("Wall", "{1}", 0, 3), ZoneType.Graveyard));
            game.Resolve(0, Kill, "B", TestGame.On(ogre));
            Assert.That(game.Options.Any(o => o.Contains("Wall")), Is.False);
            game.ResolveStack("Bear");
            Assert.That(Zones(bear, wall), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Graveyard }));
        }

        [Test]
        public void VivienFindsACheaperCreature()
        {
            var game = Start();
            var vivien = game.Put(0, Real("Vivien, Monsters' Advocate"));
            SetLoyalty(game, vivien, 5);
            game.PutOnTop(0, Creature("Ogre", "{4}", 4, 4));
            game.PutOnTop(0, Creature("Elf", "{G}", 1, 1));
            game.Use(0, vivien, "search");
            game.ResolveStack();
            game.Cast(0, TestGame.Bear, "CG");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Ogre")), Is.False);
            game.ResolveStack("Elf");
            Assert.That(game.Named(0, "Elf").Count, Is.EqualTo(1));
        }

        [Test]
        public void MinnUsesThePowerOfWhatDied()
        {
            var game = Start();
            game.Put(0, Real("Minn, Wily Illusionist"));
            var illusion = game.Put(0, Creature("Mirage", "{U}", 2, 1, "Illusion"));
            var (rock, ogre) = (game.Put(0, Rock, ZoneType.Hand), game.Put(0, Creature("Ogre", "{3}", 4, 4), ZoneType.Hand));
            game.Resolve(0, Kill, "B", TestGame.On(illusion));
            game.ResolveStack("Yes");
            Assert.That(Zones(rock, ogre), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand }));
        }

        [Test]
        public void HammerheadComparesWithTheSpell()
        {
            var game = Start();
            game.Put(0, Real("Hammerhead Tyrant"));
            var (bear, ogre) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ogre", "{3}", 4, 4)));
            game.Cast(0, Rock, "CC");
            Assert.That(game.Options.Any(o => o.Contains("Ogre")), Is.False);
            game.ResolveStack("Bear");
            Assert.That(Zones(bear, ogre), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Battlefield }));
        }

        [Test]
        public void TheRoleModelHandsOnItsCounters()
        {
            var game = Start();
            var model = game.Put(0, Real("Reluctant Role Model"));
            var bear = game.Put(0, TestGame.Bear);
            model.IsTapped = true;
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack("flying");
            Assert.That(model.HasKeyword(Keyword.Flying), Is.True);
            ((IGameEffects)game.Engine).AddCounters(model.InstanceId, "+1/+1", 2);
            game.Resolve(0, Kill, "B", TestGame.On(model));
            game.ResolveStack("Bear");
            Assert.That((bear.HasKeyword(Keyword.Flying), bear.Power), Is.EqualTo((true, 4)));
        }

        [Test]
        public void TheSelectionReturnsOneOfTheDead()
        {
            var game = Start();
            var (old, ogre) = (game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, Creature("Ogre", "{3}", 4, 4)));
            game.Put(0, Creature("Elf", "{G}", 1, 1));
            var card = game.Cast(0, Real("Necromantic Selection"), "CCCCBBB");
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False);
            game.ResolveStack("Ogre");
            Assert.That((ogre.Zone, ogre.ControllerId, ogre.Effective.HasType("Zombie"), card.Zone, old.Zone),
                Is.EqualTo((ZoneType.Battlefield, 0, true, ZoneType.Exile, ZoneType.Graveyard)));
        }

        [Test]
        public void TheAngelGivesBackAllThatItExiled()
        {
            var game = Start();
            var angel = game.Put(0, Real("Admonition Angel"));
            var (bear, rock) = (game.Put(1, TestGame.Bear), game.Put(2, Rock));
            game.Put(0, MockDecks.Card("Explorer", "{G}", "Enchantment", "You may play an additional land on each of your turns."));
            foreach (var name in new[] { "Bear", "Rock" })
            {
                game.Submit(new PlayLand(0, game.Put(0, TestGame.Forest, ZoneType.Hand).InstanceId));
                game.ResolveStack(name, "Yes");
            }
            Assert.That(Zones(bear, rock), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile }));
            game.Resolve(0, Kill, "B", TestGame.On(angel));
            game.ResolveStack();
            Assert.That((bear.Zone, rock.Zone, bear.ControllerId, rock.ControllerId), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 1, 2)));
        }

        [Test]
        public void SwordOfTheMeekComesBackOnlyForASmallOne()
        {
            var game = Start();
            var sword = game.Put(0, Real("Sword of the Meek"), ZoneType.Graveyard);
            game.Resolve(0, TestGame.Bear, "CG");
            game.ResolveStack();
            Assert.That(sword.Zone, Is.EqualTo(ZoneType.Graveyard));
            var elf = game.Resolve(0, Creature("Elf", "{G}", 1, 1), "G");
            game.ResolveStack("Yes");
            Assert.That((sword.Zone, elf.Power, elf.Toughness), Is.EqualTo((ZoneType.Battlefield, 2, 3)));
        }

        [Test]
        public void SpitFlameReturnsToTheHandForADragon()
        {
            var game = Start();
            var card = game.Put(0, Real("Spit Flame"), ZoneType.Graveyard);
            game.Resolve(0, Creature("Drake", "{G}", 1, 1, "Dragon"), "GR");
            game.ResolveStack("Pay");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // Counters and entering

        [Test]
        public void GevCountsOpponentsWhoLostLife()
        {
            var game = Start();
            game.Put(0, Real("Gev, Scaled Scorch"));
            for (var i = 1; i < 3; i++) game.Resolve(0, Bolt, "R", At(i));
            Assert.That(game.Resolve(0, TestGame.Bear, "CG").Power, Is.EqualTo(4));
        }

        [Test]
        public void GormaCountsWhatDied()
        {
            var game = Start();
            var gorma = game.Put(0, Real("Gorma, the Gullet"));
            game.Resolve(0, Kill, "B", TestGame.On(game.Put(0, TestGame.Bear)));
            game.ResolveStack();
            Assert.That((gorma.Power, game.Resolve(0, TestGame.Bear, "CG").Power), Is.EqualTo((2, 3)));
        }

        [Test]
        public void TheHordeCountsZombiesAndLosesACounterWhenHurt()
        {
            var game = Start();
            game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie"), ZoneType.Graveyard);
            var horde = game.Resolve(0, Real("Unbreathing Horde"), "CCB");
            Assert.That(horde.Power, Is.EqualTo(3));
            game.Resolve(0, Bolt, "R", TestGame.On(horde));
            Assert.That((horde.Power, horde.DamageMarked), Is.EqualTo((2, 0)));
        }

        [Test]
        public void ContainmentPriestExilesWhatWasNotCast()
        {
            var game = Start();
            game.Main(1);
            game.Put(0, Real("Containment Priest"));
            var bear = game.Resolve(1, TestGame.Bear, "CG");
            var dead = game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            game.Resolve(1, MockDecks.Card("Wake", "{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield."), "B", TestGame.On(dead));
            Assert.That(Zones(bear, dead), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Exile }));
        }

        [Test]
        public void TheThirdChapterCountsLandTypes()
        {
            var game = Start();
            foreach (var color in "GGUR") game.Put(0, MockDecks.BasicLand(color));
            var bear = game.Put(0, TestGame.Bear);
            game.Cast(0, Real("The Weatherseed Treaty"), "CCG");
            game.ResolveStack("3");
            Assert.That(bear.Power, Is.EqualTo(5));
        }

        // Turns, attacks and untapping

        [Test]
        public void MedomaiStaysHomeInTheExtraTurn()
        {
            var game = Start();
            var sphinx = game.Put(0, Real("Medomai the Ageless"));
            game.Attack((sphinx, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            Assert.That(sphinx.HasKeyword(Keyword.Flying), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            Assert.That(sphinx.IsTapped, Is.False);
        }

        [Test]
        public void TheKrakenKeepsTheirThingsTapped()
        {
            var game = Start();
            var things = new[] { game.Put(1, TestGame.Bear), game.Put(1, Rock), game.Put(1, TestGame.Forest), game.Put(2, TestGame.Bear) };
            foreach (var card in things) card.IsTapped = true;
            game.Cast(0, Real("Icebreaker Kraken"), "CCCCCCCCCCUU");
            game.ResolveStack("P1");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 2);
            Assert.That(things.Select(c => c.IsTapped), Is.EqualTo(new[] { true, true, false, false }));
        }

        [Test]
        public void TangleKeepsAttackersTapped()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((bear, At(1)));
            PassTo(game, 1);
            game.Resolve(1, Real("Tangle"), "CG");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(bear.IsTapped, Is.True);
        }

        [Test]
        public void WithinRangeCountsWhoAttacksWhom()
        {
            var game = Start();
            game.Put(0, Real("Within Range"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Bear)).ToArray();
            game.Attack((bears[0], At(1)), (bears[1], At(1)), (bears[2], At(2)));
            game.ResolveStack();
            Assert.That(game.State.Players.Skip(1).Select(p => p.Life), Is.EqualTo(new[] { 38, 39, 40 }));
        }

        [Test]
        public void TheBirdSendsALightAlong()
        {
            var game = Start();
            game.Put(0, Real("Soaring Lightbringer"));
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            game.Attack((bears[0], At(1)), (bears[1], At(2)));
            game.ResolveStack();
            var lights = game.Named(0, "Glimmer");
            Assert.That(lights.Count, Is.EqualTo(2));
            Assert.That(lights.All(l => l.IsTapped && l.HasKeyword(Keyword.Flying)), Is.True);
        }

        [Test]
        public void RaggadraggaHelpsManaCreatures()
        {
            var game = Start();
            game.Put(0, Real("Raggadragga, Goreguts Boss"));
            var elf = game.Put(0, MockDecks.Card("Elf", "{G}", "Creature — Elf", "{T}: Add {G}.", 1, 1));
            var bear = game.Put(0, TestGame.Bear);
            Assert.That((elf.Power, bear.Power), Is.EqualTo((3, 2)));
            game.Attack((elf, At(1)), (bear, At(1)));
            game.ResolveStack();
            Assert.That((elf.IsTapped, bear.IsTapped), Is.EqualTo((false, true)));
        }

        [Test]
        public void BaldinCountsTheHand()
        {
            var game = Start();
            var baldin = game.Put(0, Real("Baldin, Century Herdmaster"));
            var bear = game.Put(0, Creature("Wall", "{3}", 1, 4));
            for (var i = 0; i < 2; i++) game.Put(0, Rock, ZoneType.Hand);
            game.Attack((baldin, At(1)), (bear, At(2)));
            game.ResolveStack("Wall", "No target");
            Assert.That(bear.Toughness, Is.EqualTo(6));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((33, 34)));
        }

        // Abilities that trigger once more

        [Test]
        public void FelixDoublesWhatDamageCauses()
        {
            var game = Start();
            game.Put(0, Real("Felix Five-Boots"));
            var thief = game.Put(0, MockDecks.Card("Thief", "{U}", "Creature — Rogue", "Whenever this creature deals combat damage to a player, draw a card.\nWhenever this creature attacks, you gain 1 life.", 1, 1));
            var before = game.Player(0).Library.Count;
            game.Attack((thief, At(1)));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That((before - game.Player(0).Library.Count, game.Player(0).Life), Is.EqualTo((2, 41)));
        }

        [Test]
        public void KrangGrowsTwice()
        {
            var game = Start();
            var krang = game.Put(0, Real("Krang, the All-Powerful"));
            PassTo(game, 1);
            game.Resolve(1, MockDecks.Card("Look", "{U}", "Instant", "Draw two cards."), "U");
            game.ResolveStack();
            Assert.That(krang.Power, Is.EqualTo(5));
        }

        [Test]
        public void CloudNeedsAnEquipment()
        {
            var game = Start();
            var cloud = game.Put(0, Real("Cloud, Midgar Mercenary"));
            var sword = game.Put(0, MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Whenever equipped creature attacks, you gain 1 life.\nEquip {1}"));
            game.GiveMana(0, "C");
            game.Use(0, sword, "Equip", TestGame.On(cloud));
            game.ResolveStack();
            game.Attack((cloud, At(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void EchoesCopyColorlessSpells()
        {
            var game = Start();
            game.Put(0, Real("Echoes of Eternity"));
            game.Cast(0, Rock, "CC");
            game.ResolveStack();
            Assert.That(game.Named(0, "Rock").Count, Is.EqualTo(2));
            game.Cast(0, TestGame.Bear, "CG");
            game.ResolveStack();
            Assert.That(game.Named(0, "Bear").Count, Is.EqualTo(1));
        }

        // Tokens that carry something

        [Test]
        public void TheAxeIsAnEquipment()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var dain = game.Cast(0, Real("Dáin Ironfoot"), "CCR");
            game.ResolveStack("Dáin Ironfoot");
            Assert.That(dain.Power, Is.EqualTo(2));
            game.GiveMana(0, "CC");
            game.Use(0, game.Named(0, "Axe").Single(), "Equip", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((dain.Power, bear.Power), Is.EqualTo((1, 3)));
        }

        [Test]
        public void ARockIsThrown()
        {
            var game = Start();
            game.Put(0, Real("Toggo, Goblin Weaponsmith"));
            var bear = game.Put(0, TestGame.Bear);
            game.Submit(new PlayLand(0, game.Put(0, TestGame.Forest, ZoneType.Hand).InstanceId));
            game.ResolveStack();
            var rock = game.Named(0, "Rock").Single();
            game.GiveMana(0, "CC");
            game.Use(0, rock, "Equip", TestGame.On(bear));
            game.ResolveStack();
            game.Use(0, bear, "2 damage", At(1));
            game.ResolveStack("Rock");
            Assert.That((game.Player(1).Life, bear.Zone, bear.IsTapped, game.Named(0, "Rock").Count), Is.EqualTo((38, ZoneType.Battlefield, true, 0)));
        }

        [Test]
        public void TheSlimeSplitsTwice()
        {
            var game = Start();
            game.Resolve(0, Kill, "B", TestGame.On(game.Put(0, Real("Mitotic Slime"))));
            game.ResolveStack();
            var ooze = game.Named(0, "Ooze");
            Assert.That(ooze.Select(o => o.Power), Is.EqualTo(new[] { 2, 2 }));
            game.Resolve(0, Kill, "B", TestGame.On(ooze[0]));
            game.ResolveStack();
            Assert.That(game.Named(0, "Ooze").Select(o => o.Power).OrderBy(p => p), Is.EqualTo(new[] { 1, 1, 2 }));
        }

        // Mana

        [Test]
        public void GilanraDrawsForABigSpell()
        {
            foreach (var (cost, mana, drawn) in new[] { ("{6}", "CCCCC", 1), ("{5}", "CCCC", 0) })
            {
                var game = Start();
                var elf = game.Put(0, Real("Gilanra, Caller of Wirewood"));
                game.Submit(new TapForMana(0, elf.InstanceId));
                var before = game.Player(0).Library.Count;
                game.Cast(0, MockDecks.Card("Block", cost, "Artifact", ""), mana);
                game.ResolveStack();
                Assert.That(before - game.Player(0).Library.Count, Is.EqualTo(drawn), cost);
            }
        }

        [Test]
        public void TheBeaconGivesTwoColorsForPlaneswalkersOnly()
        {
            var game = Start();
            var land = game.Put(0, Real("Interplanar Beacon"));
            var (walker, wrong) = (game.Put(0, MockDecks.Card("Mage", "{U}{R}", "Planeswalker — Jace", "+1: Draw a card."), ZoneType.Hand), game.Put(0, MockDecks.Card("Trick", "{U}{R}", "Artifact", ""), ZoneType.Hand));
            game.GiveMana(0, "C");
            var all = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == land.InstanceId).ToList();
            var pair = land.Effective.ManaOptions.ToList().FindIndex(o => string.Join("", o.Produces) == "UR");
            game.Submit(all.Single(a => a.OptionIndex == pair));
            Assert.That((CanCast(game, 0, walker), CanCast(game, 0, wrong)), Is.EqualTo((true, false)));
        }

        [Test]
        public void ThePitRemembersColors()
        {
            var game = Start();
            var dead = new[] { game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(2, Bolt, ZoneType.Graveyard) };
            var pit = game.Put(0, Real("Pit of Offerings"), ZoneType.Hand);
            game.Submit(new PlayLand(0, pit.InstanceId));
            game.Say("Bear", "Bolt");
            game.ResolveStack();
            Assert.That((dead[0].Zone, dead[1].Zone, pit.IsTapped), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, true)));
            pit.IsTapped = false;
            var all = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == pit.InstanceId);
            Assert.That(all, Is.EqualTo(3), "Colorless, red and green.");
        }

        // Other sentences

        [Test]
        public void SubtletyPutsASpellIntoTheLibrary()
        {
            foreach (var (answer, place) in new[] { ("top", 0), ("bottom", -1) })
            {
                var game = Start();
                game.Main(1);
                var bear = game.Cast(1, TestGame.Bear, "CG");
                PassTo(game, 0);
                game.Cast(0, Real("Subtlety"), "CCUU");
                game.ResolveStack("Bear", answer);
                var library = game.Player(1).Library;
                Assert.That(bear.Zone, Is.EqualTo(ZoneType.Library), answer);
                Assert.That(library[place < 0 ? library.Count - 1 : 0], Is.SameAs(bear), answer);
            }
        }

        [Test]
        public void ThePassageLooksForAnElf()
        {
            foreach (var has in new[] { true, false })
            {
                var game = Start();
                if (has) game.Put(0, Creature("Scout", "{G}", 1, 1, "Elf"));
                var land = game.Put(0, Real("Elven Passage"));
                game.PutOnTop(0, TestGame.Forest);
                game.Use(0, land, "Search");
                if (has) game.ResolveStack("Forest", "Behold");
                else game.ResolveStack("Forest");
                Assert.That(game.Named(0, "Forest").Single().IsTapped, Is.EqualTo(!has));
            }
        }

        [Test]
        public void AllBasicLandTypes()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            game.Resolve(0, Real("Energybending"), "CC");
            Assert.That(new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" }.All(t => land.Effective.HasType(t)), Is.True);
        }

        [Test]
        public void SlinnVodaLeavesTheSea()
        {
            var game = Start();
            var (bear, fish) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Diver", "{U}", 1, 1, "Merfolk")));
            var card = game.Put(0, Real("Slinn Voda, the Rising Deep"), ZoneType.Hand);
            game.GiveMana(0, "CCCCCCCUUU");
            game.Submit(new CastSpell(0, card.InstanceId, option: "Kicker"));
            game.ResolveStack();
            Assert.That(Zones(bear, fish, card), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield }));
        }

        [Test]
        public void SpotlightIgnoresHexproof()
        {
            foreach (var has in new[] { true, false })
            {
                var game = Start();
                if (has) game.Put(0, Real("Glaring Spotlight"));
                game.Put(1, MockDecks.Card("Slug", "{G}", "Creature — Slug", "Hexproof", 1, 1));
                game.GiveMana(0, "B");
                Assert.That(CanCast(game, 0, game.Put(0, Kill, ZoneType.Hand)), Is.EqualTo(has));
            }
        }

        [Test]
        public void TheTowerIgnoresHexproofForATurn()
        {
            var game = Start();
            var tower = game.Put(0, Real("Detection Tower"));
            game.Put(1, MockDecks.Card("Slug", "{G}", "Creature — Slug", "Hexproof", 1, 1));
            var kill = game.Put(0, Kill, ZoneType.Hand);
            game.GiveMana(0, "BC");
            game.Use(0, tower, "Until end of turn");
            game.ResolveStack();
            Assert.That(CanCast(game, 0, kill), Is.True);
        }

        [Test]
        public void BurakosHasAPartyOfHisOwn()
        {
            var game = Start();
            var burakos = game.Put(0, Real("Burakos, Party Leader"));
            game.Put(0, Creature("Mage", "{U}", 1, 1, "Wizard"));
            Assert.That(burakos.Effective.HasType("Cleric"), Is.True);
            game.Attack((burakos, At(1)));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Named(0, "Treasure").Count), Is.EqualTo((38, 2)));
        }

        [Test]
        public void TheCommanderCallsThePersistence()
        {
            var game = Start();
            var card = game.Put(0, Real("Vivi's Persistence"), ZoneType.Graveyard);
            var leader = game.Put(0, TestGame.Bear, isCommander: true);
            game.GiveMana(0, "CC");
            game.Attack((leader, At(1)));
            game.GiveMana(0, "CC");
            game.ResolveStack("Pay");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void TheCommandersInsigniaCountsCasts()
        {
            var game = Start();
            game.Put(0, Real("Commander's Insignia"));
            var bear = game.Put(0, TestGame.Bear);
            var leader = game.Put(0, TestGame.Bear, ZoneType.Command, true);
            Assert.That(bear.Power, Is.EqualTo(2));
            game.GiveMana(0, "CG");
            game.Submit(FindCast(game, 0, leader));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3));
        }

        [Test]
        public void TheEternalSanctumTakesACommanderHome()
        {
            var game = Start();
            var land = game.Put(0, Real("Sanctum of Eternity"));
            var leader = game.Put(0, TestGame.Bear, isCommander: true);
            game.GiveMana(0, "CC");
            game.Use(0, land, "commander", TestGame.On(leader));
            game.ResolveStack("hand");
            Assert.That(leader.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void TheConduitLetsYouCastForFree()
        {
            var game = Start();
            var conduit = game.Put(0, Real("Aetherflux Conduit"));
            game.Cast(0, Rock, "CC");
            game.ResolveStack();
            Assert.That(game.Player(0).GetCounters("energy"), Is.EqualTo(2));
            game.Player(0).ChangeCounters("energy", 48);
            for (var i = 0; i < 7; i++) game.PutOnTop(0, i < 2 ? TestGame.Bear : TestGame.Forest);
            game.Use(0, conduit, "Pay");
            game.ResolveStack("Bear", "Bear");
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Player(0).Hand.Count), Is.EqualTo((2, 5)));
        }

        [Test]
        public void AltairCallsRememberedAssassins()
        {
            var game = Start();
            var altair = game.Put(0, Real("Altaïr Ibn-La'Ahad"));
            var dead = game.Put(0, Creature("Killer", "{B}", 3, 1, "Assassin"), ZoneType.Graveyard);
            game.Attack((altair, At(1)));
            game.ResolveStack("Killer");
            Assert.That((dead.Zone, dead.GetCounters("memory"), game.Named(0, "Killer").Count), Is.EqualTo((ZoneType.Exile, 1, 1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Named(0, "Killer").Count), Is.EqualTo((34, 0)));
        }

        [Test]
        public void TheSwarmlordCountsPoison()
        {
            var game = Start();
            game.Put(0, Real("Phyrexian Swarmlord"));
            game.Player(1).PoisonCounters = 2;
            game.Player(2).PoisonCounters = 1;
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.Draw, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(3));
        }

        [Test]
        public void TitanReturnsEveryLand()
        {
            var game = Start();
            game.Cast(0, Real("Summon: Titan"), "CCCGG");
            game.ResolveStack();
            foreach (var card in game.Player(0).Graveyard.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var lands = new[] { game.Put(0, TestGame.Forest, ZoneType.Graveyard), game.Put(0, TestGame.Forest, ZoneType.Graveyard) };
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That(lands.All(l => l.Zone == ZoneType.Battlefield && l.IsTapped), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var expected = 2 + game.Player(0).Battlefield.Count(c => c.Name == "Forest");
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(expected));
        }

        [Test]
        public void TheSkirmisherGivesOneOfThree()
        {
            var game = Start();
            game.Put(0, Real("Angelic Skirmisher"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.ResolveStack("Lifelink");
            Assert.That((bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, false)));
        }

        [Test]
        public void TheVanguardReturnsFromTheGraveyardOnly()
        {
            var game = Start();
            var knight = game.Put(0, Real("Vanguard of the Restless"), ZoneType.Graveyard);
            game.Resolve(0, Creature("Ghost", "{W}", 1, 1, "Spirit"), "WCCW");
            game.ResolveStack("Pay");
            Assert.That(knight.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void EomerCrownsAndHurts()
        {
            var game = Start();
            game.Put(0, Creature("Rider", "{W}", 1, 1, "Human"));
            game.Cast(0, Real("Éomer, King of Rohan"), "CCCRW");
            game.ResolveStack("P0", "P1");
            Assert.That((game.State.MonarchId, game.Player(1).Life), Is.EqualTo(((int?)0, 37)));
        }

        [Test]
        public void TheMeekLandHelpsOnlySmallOnes()
        {
            var game = Start();
            var land = game.Put(0, Real("Pendelhaven"));
            var elf = game.Put(0, Creature("Elf", "{G}", 1, 1));
            game.Put(0, TestGame.Bear);
            game.Use(0, land, "Target", TestGame.On(elf));
            game.ResolveStack();
            Assert.That((elf.Power, elf.Toughness), Is.EqualTo((2, 3)));
        }

        [Test]
        public void BanditsAcceptANonlandCard()
        {
            var game = Start();
            var (rock, a, b) = (game.Put(1, Rock, ZoneType.Hand), game.Put(1, TestGame.Forest, ZoneType.Hand), game.Put(1, TestGame.Forest, ZoneType.Hand));
            game.Cast(0, Real("Bandit's Talent"), "CB");
            game.ResolveStack();
            game.ResolveStack("nonland");
            Assert.That(Zones(rock, a, b), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Hand, ZoneType.Hand }));
        }

        [Test]
        public void TheAdherentsCountBoth()
        {
            var game = Start();
            var elf = game.Put(0, Real("Moon-Vigil Adherents"));
            game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            Assert.That(elf.Power, Is.EqualTo(3));
        }

        [Test]
        public void TheOfferingHelpsTwoPlayers()
        {
            var game = Start();
            var (mine, theirs, other) = (game.Put(0, TestGame.Bear), game.Put(2, TestGame.Bear), game.Put(3, TestGame.Bear));
            foreach (var card in new[] { mine, theirs, other }) card.IsTapped = true;
            game.Cast(0, Real("Intellectual Offering"), "CCCCU");
            game.ResolveStack("P1", "P2");
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count, game.Player(2).Hand.Count), Is.EqualTo((3, 3, 0)));
            Assert.That((mine.IsTapped, theirs.IsTapped, other.IsTapped), Is.EqualTo((false, false, true)));
        }

        [Test]
        public void TheOverlordTakesASliver()
        {
            var game = Start();
            var overlord = game.Put(0, Real("Sliver Overlord"));
            var theirs = game.Put(1, Creature("Muscle", "{G}", 1, 1, "Sliver"));
            game.GiveMana(0, "CCC");
            game.Use(0, overlord, "Gain control", TestGame.On(theirs));
            game.ResolveStack();
            Assert.That(theirs.ControllerId, Is.EqualTo(0));
        }

        [Test]
        public void TheOrdersSplitTwoCreatures()
        {
            var game = Start();
            var (bear, ogre) = (game.PutOnTop(0, TestGame.Bear), game.PutOnTop(0, Creature("Ogre", "{3}", 4, 4)));
            game.Cast(0, Real("Jarad's Orders"), "CCBG");
            game.ResolveStack("Bear", "Ogre");
            Assert.That(Zones(bear, ogre), Is.EqualTo(new[] { ZoneType.Hand, ZoneType.Graveyard }));
        }

        [Test]
        public void TheParasiteTakesACounter()
        {
            var game = Start();
            var thrull = game.Put(0, Real("Thrull Parasite"));
            var bear = game.Put(1, TestGame.Bear);
            ((IGameEffects)game.Engine).AddCounters(bear.InstanceId, "+1/+1", 2);
            game.Use(0, thrull, "Remove", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((bear.Power, game.Player(0).Life), Is.EqualTo((3, 38)));
        }

        [Test]
        public void StrefanFeedsAVampire()
        {
            var game = Start();
            var strefan = game.Put(0, Real("Strefan, Maurer Progenitor"));
            var vampire = game.Put(0, Creature("Count", "{5}{B}", 4, 4, "Vampire"), ZoneType.Hand);
            for (var i = 0; i < 2; i++) game.Resolve(0, MockDecks.Card("Cut", "{R}", "Sorcery", "Create a Blood token."), "R");
            game.Attack((strefan, At(1)));
            game.ResolveStack("Sacrifice", "Blood", "Yes", "P2");
            Assert.That((vampire.Zone, vampire.IsTapped, vampire.HasKeyword(Keyword.Indestructible), game.Named(0, "Blood").Count), Is.EqualTo((ZoneType.Battlefield, true, true, 0)));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Sentences that cards of many years use for things the engine could already do: "if you don't", "discard a card or sacrifice a land",
    /// "whichever is greater", odd and even numbers, coins, exchanges and additional upkeep steps. With the official text of real cards.
    /// </summary>
    public sealed class PlainWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Two(string frontName) => RealTwoFacedCards.Real(frontName);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Kill => MockDecks.Card("Kill", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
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
        private static void Destroy(TestGame game, CardInstance card) => game.Resolve(0, Kill, "B", TestGame.On(card));

        private static bool CanCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        // ---------------------------------------------------------------- When you do, choose

        [Test]
        public void CaesarSacrificesAndThenChoosesTwo()
        {
            var game = Start();
            var caesar = game.Put(0, Real("Caesar, Legion's Emperor"));
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((caesar, At(1)));
            game.ResolveStack("Sacrifice", "Create two", "deals damage", "P1", "P1", "P1");
            Assert.That((bear.Zone, game.Named(0, "Soldier").Count), Is.EqualTo((ZoneType.Graveyard, 2)));
            Assert.That(game.Player(1).Life, Is.EqualTo(38), "one for each token");
        }

        [Test]
        public void GorbagSacrificesTheCreatureThatDealtTheDamage()
        {
            var game = Start();
            var gorbag = game.Put(0, Real("Gorbag of Minas Morgul"));
            var goblin = game.Put(0, Creature("Raider", "{R}", 2, 2, "Goblin"));
            game.Fight(goblin, At(1));
            game.PassAround();
            game.ResolveStack("Yes", "Treasure");
            Assert.That(Zones(gorbag, goblin), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard }));
            Assert.That(game.Named(0, "Treasure").Count, Is.EqualTo(1));
        }

        [Test]
        public void HyldaTriggersOnlyForUntappedCreaturesOfOpponents()
        {
            var game = Start();
            game.Put(0, Real("Hylda of the Icy Crown"));
            var (bear, own) = (game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            var tap = MockDecks.Card("Sleepy", "{U}", "Instant", "Tap target creature.");
            game.GiveMana(0, "C");
            game.Cast(0, tap, "U", TestGame.On(bear));
            game.ResolveStack("Pay", "4/4");
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(1));
            game.GiveMana(0, "C");
            game.Cast(0, tap, "U", TestGame.On(bear));
            game.ResolveStack();
            game.Cast(0, tap, "U", TestGame.On(own));
            game.ResolveStack();
            Assert.That(game.Named(0, "Elemental").Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- If you don't, or one of two costs

        [Test]
        public void HakbalPutsALandOntoTheBattlefieldOrDraws()
        {
            foreach (var hasLand in new[] { true, false })
            {
                var game = Start();
                var hakbal = game.Put(0, Real("Hakbal of the Surging Soul"));
                var land = game.Put(0, TestGame.Forest, hasLand ? ZoneType.Hand : ZoneType.Exile);
                game.PutOnTop(0, Rock);
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                game.ResolveStack("Leave");
                var (hand, library) = (game.Player(0).Hand.Count, game.Player(0).Library.Count);
                game.Attack((hakbal, At(1)));
                game.ResolveStack(hasLand ? new[] { "Yes" } : new string[0]);
                if (hasLand) Assert.That((land.Zone, game.Player(0).Library.Count), Is.EqualTo((ZoneType.Battlefield, library)));
                else Assert.That((game.Player(0).Hand.Count, game.Player(0).Library.Count), Is.EqualTo((hand + 1, library - 1)));
            }
        }

        [Test]
        public void HighwayRobberyTakesACardOrALand()
        {
            var game = Start();
            var land = game.Put(0, TestGame.Forest);
            game.Cast(0, Real("Highway Robbery"), "CR");
            game.ResolveStack("Sacrifice", "Sacrifice");
            Assert.That((land.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void ShadowOfTheGoblinDrawsOnlyAfterDiscarding()
        {
            foreach (var hasCard in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Shadow of the Goblin"));
                if (hasCard) game.Put(0, Rock, ZoneType.Hand);
                game.Main(1);
                var library = game.Player(0).Library.Count;
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.ResolveStack(hasCard ? new[] { "Rock" } : new string[0]);
                Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(2), "one for the turn and one for the discarded card");
            }
        }

        [Test]
        public void ShadowOfTheGoblinHurtsForSpellsFromElsewhere()
        {
            var game = Start();
            game.Put(0, Real("Shadow of the Goblin"));
            game.Resolve(0, Bolt, "R", At(1));
            Assert.That(game.Player(2).Life, Is.EqualTo(40));
            var robbery = game.Put(0, MockDecks.Card("Again", "{R}", "Sorcery", "You gain 1 life.\nFlashback {R}"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == robbery.InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((36, 39)));
        }

        // ---------------------------------------------------------------- What it is about

        [Test]
        public void DeathsPresenceCountsThePowerOfWhatDied()
        {
            var game = Start();
            game.Put(0, Real("Death's Presence"));
            var (small, large) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ogre", "{3}", 5, 5)));
            game.Cast(0, Kill, "B", TestGame.On(small));
            game.ResolveStack();
            Assert.That(large.Power, Is.EqualTo(7));
        }

        [Test]
        public void SerumSnareProliferatesForCheapPermanents()
        {
            foreach (var isCheap in new[] { true, false })
            {
                var game = Start();
                var counted = game.Put(0, TestGame.Bear);
                ((IGameEffects)game.Engine).AddCounters(counted.InstanceId, "+1/+1", 1);
                var target = game.Put(1, Creature("Ogre", isCheap ? "{3}" : "{4}", 4, 4));
                game.Cast(0, Real("Serum Snare"), "CU", TestGame.On(target));
                game.ResolveStack(isCheap ? new[] { "Bear" } : new string[0]);
                if (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
                Assert.That((target.Zone, counted.GetCounters("+1/+1")), Is.EqualTo((ZoneType.Hand, isCheap ? 2 : 1)));
            }
        }

        [Test]
        public void MandateOfAbaddonLeavesWhatIsAsStrong()
        {
            var game = Start();
            var (own, weak, same) = (game.Put(0, Creature("Ogre", "{3}", 3, 3)), game.Put(1, TestGame.Bear), game.Put(1, Creature("Troll", "{3}", 3, 1)));
            game.Resolve(0, Real("Mandate of Abaddon"), "CCCB", TestGame.On(own));
            Assert.That(Zones(own, weak, same), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void DeadlyTempestCountsForEachPlayer()
        {
            var game = Start();
            game.Put(0, TestGame.Bear);
            for (var i = 0; i < 3; i++) game.Put(1, TestGame.Bear);
            game.Put(2, MockDecks.Card("Wall", "{3}", "Creature — Wall", "Indestructible", 0, 4));
            game.Resolve(0, Real("Deadly Tempest"), "CCCCBB");
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 39, 37, 40, 40 }));
        }

        [Test]
        public void ProphetOfTheScarabUsesTheGreaterNumber()
        {
            var game = Start();
            for (var i = 0; i < 3; i++) game.Put(0, Creature("Ghoul", "{B}", 1, 1, "Zombie"), ZoneType.Graveyard);
            game.Resolve(0, Real("Prophet of the Scarab"), "CCCCU");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
        }

        [Test]
        public void CryptIncursionGainsLifeForEachExiledCreature()
        {
            var game = Start();
            var cards = new[] { game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, TestGame.Bear, ZoneType.Graveyard), game.Put(1, Rock, ZoneType.Graveyard) };
            game.Resolve(0, Real("Crypt Incursion"), "CCB", At(1));
            Assert.That((game.Player(0).Life, cards[2].Zone), Is.EqualTo((46, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Exiled instead of dying

        [Test]
        public void TheDarknessCrystalKeepsWhatItExiled()
        {
            var game = Start();
            var crystal = game.Put(0, Real("The Darkness Crystal"));
            var (theirs, own) = (game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            Destroy(game, theirs);
            Destroy(game, own);
            Assert.That(Zones(theirs, own), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Graveyard }));
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.GiveMana(0, "CCCCBB");
            game.Use(0, crystal, "Put target", TestGame.On(theirs));
            game.ResolveStack();
            Assert.That((theirs.Zone, theirs.ControllerId, theirs.Power, theirs.IsTapped), Is.EqualTo((ZoneType.Battlefield, 0, 4, true)));
        }

        [Test]
        public void NemataMakesASaprolingWhenItExiles()
        {
            var game = Start();
            game.Put(0, Real("Nemata, Primeval Warden"));
            var theirs = game.Put(1, TestGame.Bear);
            game.Cast(0, Kill, "B", TestGame.On(theirs));
            game.ResolveStack();
            Assert.That((theirs.Zone, game.Named(0, "Saproling").Count), Is.EqualTo((ZoneType.Exile, 1)));
        }

        // ---------------------------------------------------------------- Transformed when it returns

        [Test]
        public void EdgarComesBackAsHisCoffin()
        {
            var game = Start();
            var edgar = game.Put(0, Two("Edgar, Charmed Groom"));
            Destroy(game, edgar);
            game.ResolveStack();
            Assert.That((edgar.Zone, edgar.Name), Is.EqualTo((ZoneType.Battlefield, "Edgar Markov's Coffin")));
        }

        [Test]
        public void EdgarStaysAwayWhenHisCardIsGone()
        {
            var game = Start();
            var edgar = game.Put(0, Two("Edgar, Charmed Groom"));
            Destroy(game, edgar);
            game.Engine.MoveCard(edgar, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(edgar.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void JechtReturnsAsTheFinalAeon()
        {
            var game = Start();
            var jecht = game.Put(0, Two("Jecht, Reluctant Guardian"));
            game.Fight(jecht, At(1));
            game.PassAround();
            game.ResolveStack("Yes");
            Assert.That((jecht.Zone, jecht.Name), Is.EqualTo((ZoneType.Battlefield, "Braska's Final Aeon")));
        }

        [Test]
        public void TamiyoTransformsWithTheThirdCard()
        {
            var game = Start();
            var tamiyo = game.Put(0, Two("Tamiyo, Inquisitive Student"));
            var draw = MockDecks.Card("Think", "{U}", "Instant", "Draw a card.");
            var already = game.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == 0);
            for (var i = already; i < 2; i++) game.Resolve(0, draw, "U");
            Assert.That(tamiyo.Name, Is.EqualTo("Tamiyo, Inquisitive Student"));
            game.Resolve(0, draw, "U");
            game.ResolveStack();
            Assert.That((tamiyo.Zone, tamiyo.Name, tamiyo.Loyalty), Is.EqualTo((ZoneType.Battlefield, "Tamiyo, Seasoned Scholar", 2)));
        }

        // ---------------------------------------------------------------- Mana and counters

        [Test]
        public void OmnathGrowsWithGreenManaAndKeepsIt()
        {
            var game = Start();
            var omnath = game.Put(0, Real("Omnath, Locus of Mana"));
            game.GiveMana(0, "GGR");
            Assert.That(omnath.Power, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(omnath.Power, Is.EqualTo(3));
        }

        [Test]
        public void WallOfRootsShrinksForManaOnceEachTurn()
        {
            var game = Start();
            var wall = game.Put(0, Real("Wall of Roots"));
            game.Submit(new TapForMana(0, wall.InstanceId, 0));
            Assert.That((wall.Power, wall.Toughness, game.Player(0).ManaPool.Total), Is.EqualTo((0, 4, 1)));
            game.AssertRejected(new TapForMana(0, wall.InstanceId, 0), "");
        }

        [Test]
        public void KalainMakesCreaturesLargerForTreasureMana()
        {
            var game = Start();
            game.Resolve(0, Real("Kalain, Reclusive Painter"), "BR");
            game.ResolveStack();
            var treasure = game.Named(0, "Treasure").Single();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.GiveMana(0, "C");
            game.Submit(new TapForMana(0, treasure.InstanceId, 4));
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.Power), Is.EqualTo((ZoneType.Battlefield, 3)));
            Assert.That(game.Resolve(0, TestGame.Bear, "CG").Power, Is.EqualTo(2));
        }

        [Test]
        public void FiveManaMakesTheOpusLarger()
        {
            var game = Start();
            game.Put(0, Real("Thunderdrum Soloist"));
            game.Resolve(0, MockDecks.Card("Small", "{3}{R}", "Sorcery", "You gain 1 life."), "CCCR");
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Large", "{4}{R}", "Sorcery", "You gain 1 life."), "CCCCR");
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void FiveManaGivesManaBack()
        {
            var game = Start();
            var maestro = game.Put(0, Real("Molten-Core Maestro"));
            game.Resolve(0, MockDecks.Card("Small", "{3}{R}", "Sorcery", "You gain 1 life."), "CCCR");
            Assert.That((maestro.Power, game.Player(0).ManaPool.Total), Is.EqualTo((3, 0)));
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Large", "{4}{R}", "Sorcery", "You gain 1 life."), "CCCCR");
            Assert.That((maestro.Power, game.Player(0).ManaPool.Total), Is.EqualTo((4, 4)));
        }

        // ---------------------------------------------------------------- Several at once

        [Test]
        public void DeeprootPilgrimageTriggersOnceForSeveralMerfolk()
        {
            var game = Start();
            game.Put(0, Real("Deeproot Pilgrimage"));
            var fish = Enumerable.Range(0, 3).Select(_ => game.Put(0, Creature("Swimmer", "{U}", 1, 1, "Merfolk"))).ToArray();
            game.Attack(fish.Select(f => (f, At(1))).ToArray());
            game.ResolveStack();
            Assert.That(game.Named(0, "Merfolk").Count, Is.EqualTo(1));
        }

        [Test]
        public void KroxaHurtsWhoDiscardsALandOrNothing()
        {
            var game = Start();
            var kroxa = game.Put(0, Real("Kroxa, Titan of Death's Hunger"));
            game.Put(1, Rock, ZoneType.Hand);
            game.Put(2, TestGame.Forest, ZoneType.Hand);
            game.Attack((kroxa, At(3)));
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40, 37, 37 }));
        }

        [Test]
        public void CloneLegionCopiesTheCreaturesOfOnePlayer()
        {
            var game = Start();
            game.Put(1, TestGame.Bear);
            game.Put(1, Creature("Ogre", "{3}", 4, 4));
            game.Put(1, Rock);
            game.Put(2, Creature("Troll", "{3}", 4, 4));
            game.Resolve(0, Real("Clone Legion"), "CCCCCCCUU", At(1));
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Name).OrderBy(n => n), Is.EqualTo(new[] { "Bear", "Ogre" }));
        }

        // ---------------------------------------------------------------- Odd and even

        [Test]
        public void ExtinctionEventExilesOddOrEven()
        {
            foreach (var isOdd in new[] { true, false })
            {
                var game = Start();
                var (even, odd) = (game.Put(1, TestGame.Bear), game.Put(1, Creature("Ogre", "{3}", 4, 4)));
                var token = game.Put(2, Creature("Goblin", "", 1, 1));
                game.Cast(0, Real("Extinction Event"), "CCCB");
                game.ResolveStack(isOdd ? "Odd" : "Even");
                Assert.That(Zones(even, odd, token), Is.EqualTo(isOdd ? new[] { ZoneType.Battlefield, ZoneType.Exile, ZoneType.Battlefield } : new[] { ZoneType.Exile, ZoneType.Battlefield, ZoneType.Exile }), "zero is even");
            }
        }

        // ---------------------------------------------------------------- Exchanges

        [Test]
        public void ModifyMemoryNeedsTwoPlayersAndDrawsForTheThird()
        {
            var game = Start();
            var (one, other, two) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(2, Creature("Ogre", "{3}", 4, 4)));
            var spell = game.Put(0, Real("Modify Memory"), ZoneType.Hand);
            game.GiveMana(0, "CCCCU");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(one), TestGame.On(other) }), "different players");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(one), TestGame.On(two) }));
            game.ResolveStack();
            Assert.That((one.ControllerId, two.ControllerId, game.Player(0).Hand.Count), Is.EqualTo((2, 1, 3)));
        }

        [Test]
        public void ModifyMemoryDrawsNothingWhenYouTakePart()
        {
            var game = Start();
            var (own, theirs) = (game.Put(0, TestGame.Bear), game.Put(1, Creature("Ogre", "{3}", 4, 4)));
            game.Resolve(0, Real("Modify Memory"), "CCCCU", TestGame.On(own), TestGame.On(theirs));
            Assert.That((own.ControllerId, theirs.ControllerId, game.Player(0).Hand.Count), Is.EqualTo((1, 0, 0)));
        }

        [Test]
        public void RoleReversalNeedsASharedType()
        {
            var game = Start();
            var (rock, bear) = (game.Put(0, Rock), game.Put(1, TestGame.Bear));
            var golem = game.Put(1, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            var spell = game.Put(0, Real("Role Reversal"), ZoneType.Hand);
            game.GiveMana(0, "UUR");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(rock), TestGame.On(bear) }), "share a type");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(rock), TestGame.On(golem) }));
            game.ResolveStack();
            Assert.That((rock.ControllerId, golem.ControllerId), Is.EqualTo((1, 0)));
        }

        // ---------------------------------------------------------------- Coins

        [Test]
        public void KrarksThumbWinsMoreFlips()
        {
            int Wins(bool hasThumb)
            {
                var game = Start();
                if (hasThumb) game.Put(0, Real("Krark's Thumb"));
                for (var i = 0; i < 40; i++)
                {
                    game.Resolve(0, MockDecks.Card("Gamble", "{R}", "Sorcery", "Flip a coin. If you win the flip, you gain 1 life."), "R");
                    // One coin came up each way, and one of them is ignored.
                    if (game.State.PendingChoice != null) game.Say("The one that wins");
                }
                return game.Player(0).Life - 40;
            }
            // About 20 and 30 of 40. The shuffle is the same in every run.
            Assert.That((Wins(false) < 26, Wins(true) > 25), Is.EqualTo((true, true)));
        }

        [Test]
        public void PlanarChaosAsksTheCoinOfWhoeverCasts()
        {
            var game = Start();
            game.Put(1, Real("Planar Chaos"));
            game.Put(0, Real("Okaun, Eye of Chaos"));
            for (var i = 0; i < 6; i++)
            {
                var flips = game.State.History.Count(e => e.Type == TriggerType.FlipsCoin);
                var rock = game.Cast(0, Rock, "CC");
                game.ResolveStack();
                var flip = game.State.History.Where(e => e.Type == TriggerType.FlipsCoin).Skip(flips).Single();
                Assert.That((flip.PlayerId.Value, rock.Zone), Is.EqualTo((0, flip.Amount == 1 ? ZoneType.Battlefield : ZoneType.Graveyard)));
            }
        }

        // ---------------------------------------------------------------- Additional upkeep steps

        [Test]
        public void ObekaAddsUpkeepStepsAfterCombat()
        {
            var game = Start();
            var obeka = game.Put(0, Real("Obeka, Splitter of Seconds"));
            game.Put(0, MockDecks.Card("Spring", "{G}", "Enchantment", "At the beginning of your upkeep, you gain 1 life."));
            game.Attack((obeka, At(1)));
            game.ResolveStack();
            var library = game.Player(0).Library.Count;
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That((game.Player(0).Life, game.Player(0).Library.Count, game.State.TurnNumber), Is.EqualTo((42, library, game.State.TurnNumber)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
        }

        [Test]
        public void TheNinthDoctorAddsOneUpkeepStepBeforeTheDraw()
        {
            var game = Start();
            var doctor = game.Put(0, Real("The Ninth Doctor"));
            game.Put(0, MockDecks.Card("Spring", "{G}", "Enchantment", "At the beginning of your upkeep, you gain 1 life."));
            doctor.IsTapped = true;
            game.Main(1);
            var library = game.Player(0).Library.Count;
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).Life, library - game.Player(0).Library.Count), Is.EqualTo((42, 1)));
        }

        // ---------------------------------------------------------------- Rules for whoever did something

        [Test]
        public void AngelicArbiterAllowsAttacksOrSpells()
        {
            var game = Start();
            game.Put(0, Real("Angelic Arbiter"));
            var (bear, rock) = (game.Put(1, TestGame.Bear), game.Put(1, Rock, ZoneType.Hand));
            game.Main(1);
            game.GiveMana(1, "CC");
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), CanCast(game, 1, rock)), Is.EqualTo((false, true)));
            game.Attack((bear, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            game.GiveMana(1, "CC");
            Assert.That(CanCast(game, 1, rock), Is.False);
            var other = game.Put(2, TestGame.Bear);
            game.Main(2);
            game.Resolve(2, Rock, "CC");
            Assert.That(other.HasKeyword(Keyword.CannotAttack), Is.True);
        }

        [Test]
        public void TeferiGivesCreaturesFlashAndTakesInstantsFromOthers()
        {
            var game = Start();
            game.Put(0, Real("Teferi, Mage of Zhalfir"));
            var (bear, bolt) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(1, Bolt, ZoneType.Hand));
            game.GiveMana(1, "R");
            game.Pass();
            Assert.That((game.State.PriorityPlayerId.Value, CanCast(game, 1, bolt)), Is.EqualTo((1, false)));
            game.Main(1);
            game.GiveMana(0, "CG");
            while (game.State.PriorityPlayerId != 0) game.Pass();
            Assert.That((game.State.ActivePlayerId, CanCast(game, 0, bear)), Is.EqualTo((1, true)));
        }

        // ---------------------------------------------------------------- Gifts of permanents

        [Test]
        public void ScrapshooterDestroysOnlyWithTheGift()
        {
            foreach (var isGift in new[] { true, false })
            {
                var game = Start();
                var rock = game.Put(1, Rock);
                game.Cast(0, Real("Scrapshooter"), "CGG");
                if (game.State.PendingChoice != null) game.Say(isGift ? "Gift" : "Normally");
                if (isGift) game.Say("P2");
                game.ResolveStack(isGift ? new[] { "destroy" } : new string[0]);
                Assert.That((rock.Zone, game.Player(2).Hand.Count), Is.EqualTo(isGift ? (ZoneType.Graveyard, 1) : (ZoneType.Battlefield, 0)));
            }
        }

        // ---------------------------------------------------------------- Searches and libraries

        [Test]
        public void AnOpponentChoosesWhatTheSearchLoses()
        {
            var game = Start();
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            var lands = new[] { "One", "Two", "Three", "Four" }.Select(n => game.PutOnTop(0, MockDecks.Card(n, "", "Land", ""))).ToArray();
            game.Cast(0, Real("Elemental Teachings"), "CCCCG");
            game.ResolveStack("One", "Two", "Three", "Four", "P1", "Two", "Four");
            Assert.That(Zones(lands), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard }));
            Assert.That((lands[0].IsTapped, lands[2].IsTapped), Is.EqualTo((true, true)));
        }

        [Test]
        public void LongTermPlansPutsTheCardThirdFromTheTop()
        {
            var game = Start();
            var rock = game.PutOnTop(0, Rock);
            game.Cast(0, Real("Long-Term Plans"), "CCU");
            game.ResolveStack("Rock");
            Assert.That(game.Player(0).Library[2], Is.EqualTo(rock));
        }

        [Test]
        public void DeadbridgeChantSortsByWhatTheCardIs()
        {
            foreach (var isCreature in new[] { true, false })
            {
                var game = Start();
                game.Put(0, Real("Deadbridge Chant"));
                game.Main(1);
                foreach (var each in game.Player(0).Graveyard.ToList()) game.Engine.MoveCard(each, ZoneType.Exile);
                var card = game.Put(0, isCreature ? TestGame.Bear : Rock, ZoneType.Graveyard);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                Assert.That(card.Zone, Is.EqualTo(isCreature ? ZoneType.Battlefield : ZoneType.Hand));
            }
        }

        [Test]
        public void QuistisCastsWithManaOfAnyKindAndExiles()
        {
            var game = Start();
            var bolt = game.Put(1, Bolt, ZoneType.Graveyard);
            game.GiveMana(0, "G");
            game.Cast(0, Real("Quistis Trepe"), "CCU");
            game.ResolveStack("Cast Bolt", "P1");
            Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((37, ZoneType.Exile)));
        }

        // ---------------------------------------------------------------- Groups

        [Test]
        public void VehiclesGetTheirCrewFromKotori()
        {
            var game = Start();
            game.Put(0, Real("Kotori, Pilot Prodigy"));
            var car = game.Put(0, MockDecks.Card("Wagon", "{2}", "Artifact — Vehicle", "Crew 5", 4, 4));
            game.Put(0, TestGame.Bear);
            game.Use(0, car, "crew 2");
            game.Say("Bear");
            game.ResolveStack();
            Assert.That(car.IsCreature, Is.True);
        }

        [Test]
        public void CaythGivesFabricateToOthers()
        {
            var game = Start();
            game.Put(0, Real("Cayth, Famed Mechanist"));
            game.Cast(0, TestGame.Bear, "CG");
            game.ResolveStack("Servo");
            Assert.That(game.Named(0, "Servo").Count, Is.EqualTo(1));
        }

        [Test]
        public void CloudDrawsForEquippedAttackersAndFindsTreasuresWhenStrong()
        {
            var game = Start();
            var cloud = game.Put(0, Real("Cloud, Ex-SOLDIER"));
            var sword = game.Put(0, MockDecks.Card("Sword", "{1}", "Artifact — Equipment", "Equipped creature gets +3/+3.\nEquip {1}"));
            ((IGameEffects)game.Engine).Attach(sword.InstanceId, cloud.InstanceId);
            game.Attack((cloud, At(1)));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Named(0, "Treasure").Count), Is.EqualTo((1, 2)));
        }

        [Test]
        public void SongOfFreyaliseGivesCreaturesMana()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Song of Freyalise"), "CG");
            game.ResolveStack();
            game.Submit(new TapForMana(0, bear.InstanceId, 0));
            Assert.That((bear.IsTapped, game.Player(0).ManaPool.Total), Is.EqualTo((true, 1)));
        }

        [Test]
        public void BroughtBackFindsOnlyWhatDiedThisTurn()
        {
            var game = Start();
            var (old, fresh) = (game.Put(0, Creature("Old", "{1}", 1, 1), ZoneType.Graveyard), game.Put(0, TestGame.Bear));
            Destroy(game, fresh);
            var spell = game.Put(0, Real("Brought Back"), ZoneType.Hand);
            game.GiveMana(0, "WW");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(old), GameTarget.None }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { TestGame.On(fresh), GameTarget.None }));
            game.ResolveStack();
            Assert.That((old.Zone, fresh.Zone, fresh.IsTapped), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, true)));
        }
    }
}

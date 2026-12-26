using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Conditions of which no test had seen both answers, yes and no.
    public sealed partial class QuietPartTests
    {
        // ------------------------------------------------------------ What happened this turn, and to whom

        /// <summary>How many cards a player has drawn, milled or otherwise lost from a library while this happened.</summary>
        private static int Drawn(TestGame game, int player, System.Action act)
        {
            var before = game.Player(player).Library.Count;
            act();
            return before - game.Player(player).Library.Count;
        }

        /// <summary>Goes on to the upkeep of the next player.</summary>
        private static void EndTurn(TestGame game) => GoTo(game, TurnStep.Upkeep, (game.State.ActivePlayerId + 1) % game.State.Players.Count);

        /// <summary>A player plays this land from a hand or from exile.</summary>
        private static void PlayLand(TestGame game, CardInstance land)
        {
            game.Submit(new PlayLand(land.OwnerId, land.InstanceId));
            Finish(game);
        }

        [Test]
        public void WakkaSharesHisCountersOnlyWhenHeGotOne()
        {
            foreach (var isWakka in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (wakka, bear) = (game.Put(0, Real("Wakka, Devoted Guardian")), game.Put(0, Bear));
                Effects(game).AddCounters((isWakka ? wakka : bear).InstanceId, CounterType.PlusOnePlusOne, 1);
                EndTurn(game);
                Assert.That((Counters(wakka), Counters(bear)), Is.EqualTo((isWakka ? 1 : 0, 1)));
            }
        }

        /// <summary>One player has to lose all of it, but not at once.</summary>
        [Test]
        public void FourLifeInOneTurnCount()
        {
            foreach (var (first, second) in new[] { (1, 1), (1, 0), (0, 0) })
            {
                var game = new TestGame(3).Main();
                var knight = game.Put(0, Real("Knight of the Ebon Legion"));
                game.Put(0, Real("Y'shtola, Night's Blessed"));
                Effects(game).ChangeLife(first, -2);
                Effects(game).ChangeLife(second, -2);
                var drawn = Drawn(game, 0, () => EndTurn(game));
                Assert.That((Counters(knight), drawn), Is.EqualTo(first == second ? (1, 1) : (0, 0)));
            }
        }

        [Test]
        public void LostMonarchOfIfnirNeedsAZombieThatHitAPlayer()
        {
            foreach (var type in new[] { "Zombie", "Beast" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Lost Monarch of Ifnir"));
                var runner = game.Put(0, Named("Runner", 2, 2, type));
                Assert.That(Drawn(game, 0, () =>
                {
                    Strike(game, runner, 1);
                    GoTo(game, TurnStep.PostcombatMain, 0);
                }), Is.EqualTo(type == "Zombie" ? 3 : 0));
            }
        }

        /// <summary>"A creature card was put into your graveyard from anywhere": not into somebody else's, and a token is no card.</summary>
        [TestCase("hand", 1)]
        [TestCase("library", 1)]
        [TestCase("theirs", 0)]
        [TestCase("stolen", 0)]
        [TestCase("token", 0)]
        [TestCase("land", 0)]
        public void CreatureCardsInYourGraveyardCount(string what, int expected)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Raphael, Fiendish Savior"));
            game.Put(0, Real("Cloakwood Hermit"));
            game.Put(0, Legend("Boss"), isCommander: true);
            CardInstance card;
            switch (what)
            {
                case "hand": card = game.Put(0, Bear, ZoneType.Hand); break;
                case "library": card = game.PutOnTop(0, Bear); break;
                case "land": card = game.Put(0, Forest, ZoneType.Hand); break;
                case "theirs": card = game.Put(1, Bear); break;
                case "stolen":
                    card = game.Put(1, Bear);
                    Take(game, 0, card);
                    break;
                default:
                    Effects(game).CreateTokens(0, Bear, 1, false);
                    card = game.Named(0, "Bear")[0];
                    break;
            }
            Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Graveyard);
            Finish(game);
            EndTurn(game);
            Assert.That((Tokens(game, 0, "Devil"), Tokens(game, 0, "Squirrel")), Is.EqualTo((expected, 2 * expected)));
        }

        [Test]
        public void CardsThatLeaveAnotherGraveyardDoNotCount()
        {
            foreach (var owner in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Gau, Feral Youth"));
                var anchor = game.Put(0, Real("Essence Anchor"));
                var card = game.Put(owner, Bear, ZoneType.Graveyard);
                Assert.That(CanUse(game, anchor), Is.False);
                Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
                Assert.That(CanUse(game, anchor), Is.EqualTo(owner == 0));
                EndTurn(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(owner == 0 ? 38 : 40));
            }
        }

        [Test]
        public void PackTacticsNeedsSixPower()
        {
            foreach (var power in new[] { 3, 4 })
            {
                var game = new TestGame(2).Main();
                var (goblin, friend) = (game.Put(0, Real("Battle Cry Goblin")), game.Put(0, Named("Friend", power, 3)));
                game.Attack((goblin, At(1)), (friend, At(1)));
                Finish(game);
                Assert.That(Tokens(game, 0, "Goblin"), Is.EqualTo(power == 4 ? 1 : 0));
            }
        }

        [Test]
        public void TheGliderAttachesItselfOnlyFromTheGraveyard()
        {
            foreach (var isMad in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var bear = game.Put(0, Bear);
                var glider = game.Put(0, Real("Rocket-Powered Goblin Glider"), ZoneType.Hand);
                if (isMad) Effects(game).Discard(0, new[] { glider.InstanceId });
                Play(game, 0, glider, isMad ? "CC" : "CCC", isMad ? "Mayhem" : null);
                Finish(game);
                Assert.That((glider.Zone, glider.AttachedToId == bear.InstanceId), Is.EqualTo((ZoneType.Battlefield, isMad)));
            }
        }

        [Test]
        public void HolyMagicPreventsDamageOnlyFromExile()
        {
            foreach (var isForetold in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var magic = game.Put(0, Real("Ultimate Magic: Holy"), ZoneType.Hand);
                if (isForetold)
                {
                    game.GiveMana(0, "CC");
                    game.Use(0, magic, "Foretell");
                    GoTo(game, TurnStep.PrecombatMain, 1);
                    GoTo(game, TurnStep.PrecombatMain, 0);
                }
                Play(game, 0, magic, "CCW", isForetold ? "Foretell" : null);
                Finish(game);
                game.Resolve(0, Instant("Target opponent gains 1 life.", "{0}"), "", At(1));
                Effects(game).DealDamage(new[] { (game.Put(1, Bear).InstanceId, At(0), 2) });
                Assert.That(game.Player(0).Life, Is.EqualTo(isForetold ? 40 : 38));
            }
        }

        [Test]
        public void BarrinWantsAPermanentInYourHand()
        {
            foreach (var owner in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Barrin, Tolarian Archmage"));
                Effects(game).MoveCards(new[] { game.Put(owner, Bear).InstanceId }, ZoneType.Hand);
                Assert.That(Drawn(game, 0, () => EndTurn(game)), Is.EqualTo(owner == 0 ? 1 : 0));
            }
        }

        /// <summary>Playing the exiled card is playing a card from exile, whether it is a land or a spell. One from the hand is not.</summary>
        [TestCase("land", 0)]
        [TestCase("spell", 0)]
        [TestCase("other land", 1)]
        [TestCase("nothing", 1)]
        public void VisionsOfPhyrexiaLookAtWhatYouPlayed(string what, int expected)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Visions of Phyrexia"));
            GoTo(game, TurnStep.PrecombatMain, 1);
            var tokens = Tokens(game, 0);
            var top = game.PutOnTop(0, what == "spell" ? Instant("You gain 1 life.", "{0}") : Forest);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(top.Zone, Is.EqualTo(ZoneType.Exile));
            if (what == "land") PlayLand(game, top);
            else if (what == "other land") PlayLand(game, game.Put(0, Forest, ZoneType.Hand));
            else if (what == "spell") Play(game, 0, top, "");
            EndTurn(game);
            Assert.That(Tokens(game, 0) - tokens, Is.EqualTo(expected));
        }

        [Test]
        public void NornsDecreeRewardsAttacksOnThePoisoned()
        {
            foreach (var isPoisoned in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                game.Put(2, Real("Norn's Decree"));
                Effects(game).AddPoison(isPoisoned ? 1 : 0, 1);
                var bear = game.Put(0, Bear);
                Assert.That(Drawn(game, 0, () =>
                {
                    game.Attack((bear, At(1)));
                    Finish(game);
                }), Is.EqualTo(isPoisoned ? 1 : 0));
            }
        }

        [Test]
        public void ConfoundingConundrumCountsLandsThatEnterTogether()
        {
            foreach (var count in new[] { 1, 2 })
            {
                var game = new TestGame(2).Main(1);
                game.Put(0, Real("Confounding Conundrum"));
                var lands = Enumerable.Range(0, count).Select(_ => game.Put(1, Forest, ZoneType.Hand)).ToList();
                foreach (var _ in Effects(game).PutOntoBattlefieldTogether(lands.Select(l => l.InstanceId).ToList(), _ => 1, false)) { }
                Finish(game);
                // Each of them sees the other one enter.
                Assert.That(game.Player(1).Battlefield.Count(c => c.Name == "Forest"), Is.EqualTo(count == 1 ? 1 : 0));
            }
        }

        [Test]
        public void EpharaDoesNotCountHerself()
        {
            foreach (var isAlone in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                Play(game, 0, Real("Ephara, God of the Polis"), "CCWU");
                Finish(game);
                if (!isAlone) game.Resolve(0, Bear, "CG");
                Assert.That(Drawn(game, 0, () => GoTo(game, TurnStep.PrecombatMain, 1)), Is.EqualTo(isAlone ? 0 : 1));
            }
        }

        [Test]
        public void SamutLooksWhenTheCreatureEntered()
        {
            var game = new TestGame(2).Main();
            var samut = Play(game, 0, Real("Samut, Vizier of Naktamun"), "CRG");
            Finish(game);
            Assert.That(Drawn(game, 0, () => Strike(game, samut, 1)), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(Drawn(game, 0, () => Strike(game, samut, 1)), Is.EqualTo(0));
        }

        [Test]
        public void OKagachiRemembersTheirLastTurn()
        {
            foreach (var target in new[] { 0, 2 })
            {
                var game = new TestGame(3).Main(1);
                var (kami, ring) = (game.Put(0, Real("O-Kagachi, Vengeful Kami")), game.Put(1, Artifact("Ring")));
                Strike(game, game.Put(1, Bear), target);
                Finish(game);
                GoTo(game, TurnStep.PrecombatMain, 0);
                Strike(game, kami, 1);
                Finish(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(34));
                Assert.That(ring.Zone == ZoneType.Exile || game.Player(1).Exile.Any(), Is.EqualTo(target == 0));
            }
        }

        /// <summary>"Since your last turn" ends when your turn begins, so what a player did in the turn before counts, and only combat damage does.</summary>
        [Test]
        public void MarchesaDrawsUnlessYouWereHitInCombat()
        {
            foreach (var isCombat in new[] { true, false })
            {
                var game = new TestGame(2).Main(1);
                Turned(game, 0, Two("Invasion of Fiora"));
                var bear = game.Put(1, Bear);
                if (isCombat) Strike(game, bear, 0);
                else Effects(game).DealDamage(new[] { (bear.InstanceId, At(0), 2) });
                Finish(game);
                Assert.That(game.Player(0).Life, Is.EqualTo(38));
                GoTo(game, TurnStep.Draw, 0);
                Assert.That(game.Player(0).Life, Is.EqualTo(isCombat ? 38 : 37));
            }
        }
        // ------------------------------------------------------------ Which spells and creatures are meant

        private static CardDefinition Kindred(string type) => MockDecks.Card("Tale", "{G}", "Kindred Instant \u2014 " + type, "You gain 1 life.");

        /// <summary>"A noncreature or Dragon spell": one is enough, and a spell that is both still triggers only once.</summary>
        [TestCase("Beast", 0)]
        [TestCase("Dragon", 1)]
        [TestCase("noncreature", 1)]
        [TestCase("both", 1)]
        public void NoncreatureOrDragonSpells(string kind, int times)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Firespitter Whelp"));
            var brood = game.Put(0, Two("Runescale Stormbrood"));
            game.Cast(0, kind == "both" ? Kindred("Dragon") : kind == "noncreature" ? Instant("You gain 1 life.") : Named("New", 2, 2, kind), "G");
            Finish(game);
            Assert.That((game.Player(1).Life, brood.Power), Is.EqualTo((40 - times, 2 + 2 * times)));
        }

        [Test]
        public void HarnesserOfStormsWantsOttersOrNoCreatures()
        {
            foreach (var (type, times) in new[] { ("Beast", 0), ("Otter", 1) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Harnesser of Storms"));
                game.Cast(0, Named("New", 2, 2, type), "G");
                Finish(game);
                Assert.That(game.Player(0).Exile.Count, Is.EqualTo(times));
            }
        }

        [Test]
        public void WojekInvestigatorCountsEachOpponentWithMoreCards()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Wojek Investigator"));
            foreach (var (player, cards) in new[] { (0, 3), (1, 4), (2, 3), (3, 7) }) FillHand(game, player, cards);
            GoTo(game, TurnStep.Draw, 0);
            Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(2));
        }

        [Test]
        public void TheNotaryHobbitsAreThreeAndNotMore()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, Real("The Notary Hobbits"), "CCCGG");
            Finish(game);
            var all = game.Named(0, "The Notary Hobbits");
            Assert.That((all.Count, all.Count(c => c.Effective.HasType("Legendary"))), Is.EqualTo((3, 1)));
        }

        [Test]
        public void SowingMycospawnExilesALandOnlyWhenKicked()
        {
            foreach (var isKicked in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var land = game.Put(1, Forest);
                Play(game, 0, game.Put(0, Real("Sowing Mycospawn"), ZoneType.Hand), isKicked ? "CCCCCG" : "CCCG", isKicked ? "Kicker" : null);
                Finish(game, "Forest");
                Assert.That((land.Zone, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"))), Is.EqualTo((isKicked ? ZoneType.Exile : ZoneType.Battlefield, 1)));
            }
        }

        /// <summary>The Horror costs {1} less, and that difference is what the opponent loses.</summary>
        [Test]
        public void AncientCellarspawnCountsTheManaThatWasNotSpent()
        {
            foreach (var (type, mana, lost) in new[] { ("Horror", "BB", 1), ("Beast", "CBB", 0) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Ancient Cellarspawn"));
                game.Cast(0, MockDecks.Creature("New", "{1}{B}{B}", type, 2, 2), mana);
                Finish(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(40 - lost));
            }
        }

        [Test]
        public void GameOverIsCheaperWhenAPlayerHasHalfTheirLife()
        {
            foreach (var life in new[] { 20, 21 })
            {
                var game = new TestGame(2).Main();
                Effects(game).ChangeLife(1, life - 40);
                var over = game.Put(0, Real("Game Over"), ZoneType.Hand);
                game.GiveMana(0, "CBB");
                Assert.That(CanCast(game, over), Is.EqualTo(life == 20));
            }
        }

        [Test]
        public void SwordOfTheSqueakCountsBasePowerOrToughnessOne()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Sword of the Squeak"), bear);
            Assert.That(Stats(bear), Is.EqualTo((2, 2)));
            game.Put(0, Named("Flat", 1, 3));
            game.Put(0, Named("Thin", 3, 1));
            game.Put(0, Named("Tiny", 1, 1));
            game.Put(1, Named("Theirs", 1, 1));
            var grown = game.Put(0, Named("Grown", 0, 2));
            Effects(game).AddCounters(grown.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(Stats(bear), Is.EqualTo((5, 5)), "The base power of the last one is 0.");
        }

        [Test]
        public void RunadiGivesHasteForThreeCounters()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Runadi, Behemoth Caller"));
            var giant = game.Cast(0, MockDecks.Creature("Giant", "{5}{G}", "Giant", 6, 6), "CCCCCG");
            Finish(game);
            Assert.That((Counters(giant), giant.HasKeyword(Keyword.Haste)), Is.EqualTo((2, false)));
            Effects(game).AddCounters(giant.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(giant.HasKeyword(Keyword.Haste), Is.True);
        }

        [Test]
        public void TectonicGiantOnlyMindsSpells()
        {
            foreach (var isSpell in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var giant = game.Put(0, Real("Tectonic Giant"));
                HandOver(game, 1);
                if (isSpell) game.Cast(1, Instant("Tap target creature.", "{0}"), "", On(giant));
                else game.Use(1, game.Put(1, Permanent("Artifact", "{0}: Tap target creature.")), "Tap", On(giant));
                Finish(game, "3 damage");
                Assert.That((giant.IsTapped, game.Player(1).Life), Is.EqualTo((true, isSpell ? 37 : 40)));
            }
        }

        /// <summary>A spell without mana from a Treasure is not the first one of that kind.</summary>
        [Test]
        public void RainOfRichesCountsSpellsThatTreasuresPaidFor()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Rain of Riches"));
            var maker = game.Put(0, Permanent("Artifact", "{0}: Create a Treasure token."));
            var log = new List<string>();
            foreach (var isRich in new[] { false, true, true })
            {
                var spell = game.Put(0, Named("Thing", 1, 1), ZoneType.Hand);
                if (isRich)
                {
                    game.Use(0, maker, "Treasure");
                    Finish(game);
                    game.Submit(new TapForMana(0, game.Named(0, "Treasure").Last().InstanceId, 4));
                    Finish(game);
                }
                Play(game, 0, spell, isRich ? "" : "G");
                game.Notice();
                log.Add($"{game.State.Stack.Count}");
                Finish(game);
            }
            Assert.That(string.Join(",", log), Is.EqualTo("1,2,1"));
        }

        /// <summary>Lets the first of these creatures crew or saddle, one after the other, and stops then.</summary>
        private static void Crew(TestGame game, CardInstance vehicle, params CardInstance[] crew)
        {
            game.Use(0, vehicle, vehicle.Effective.HasType("Mount") ? "Saddle" : "Crew");
            foreach (var one in crew) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == one.InstanceId));
            Finish(game, "That is enough");
        }

        /// <summary>"For the first time each turn, if it was crewed by exactly two creatures".</summary>
        [TestCase(1, false)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        public void MightyServantWantsTwoInItsCrew(int pilots, bool gains)
        {
            var game = new TestGame(2).Main();
            var servant = game.Put(0, Real("Mighty Servant of Leuk-o"));
            var crew = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Pilot" + i, 4, 4))).ToArray();
            Crew(game, servant, crew.Take(pilots).ToArray());
            Assert.That((servant.IsCreature, crew.Count(c => c.IsTapped)), Is.EqualTo((true, pilots)));
            Assert.That(Drawn(game, 0, () => Strike(game, servant, 1)), Is.EqualTo(gains ? 2 : 0));
        }

        /// <summary>702.122a: any number of creatures crews, as long as they have enough power together, also those without any power.</summary>
        [Test]
        public void MoreCreaturesThanNecessaryMayCrew()
        {
            var game = new TestGame(2).Main();
            var (argosy, train) = (game.Put(0, Real("Golden Argosy")), game.Put(0, Real("Luxurious Locomotive")));
            var (ann, bob, wall) = (game.Put(0, Named("Ann", 2, 2)), game.Put(0, Named("Bob", 3, 3)), game.Put(0, Named("Wall", 0, 4)));
            game.Use(0, argosy, "Crew");
            Assert.That(game.Options, Has.None.Contains("Wall"), "It has no power, and some is needed.");
            game.Say("Tap Ann");
            Assert.That(game.State.PendingChoice.Prompt, Is.EqualTo("Golden Argosy: choose who else crews it (there is enough power)."));
            Assert.That(game.Options, Is.EqualTo(new[] { "That is enough", "Tap Bob (3 power)", "Tap Wall (0 power)", "Cancel" }));
            game.Say("Tap Wall");
            game.Say("That is enough");
            Finish(game);
            var others = Enumerable.Range(0, 3).Select(i => game.Put(0, Named("Guest" + i, 1, 1))).ToArray();
            Crew(game, train, others);
            game.Attack((argosy, At(1)), (train, At(1)));
            Finish(game);
            Assert.That((ann.Zone, wall.Zone, bob.IsTapped, Tokens(game, 0, "Treasure")), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, false, 3)));
        }

        [Test]
        public void MoreCreaturesThanNecessaryMaySaddle()
        {
            var game = new TestGame(2).Main();
            var calamity = game.Put(0, Real("Calamity, Galloping Inferno"));
            var (ann, bob) = (game.Put(0, Named("Ann", 2, 2)), game.Put(0, Named("Bob", 3, 3)));
            Crew(game, calamity, ann, bob);
            game.Attack((calamity, At(1)));
            game.PassAround();
            foreach (var name in new[] { "Ann", "Bob" })
            {
                while (game.State.PendingChoice == null) game.PassAround();
                game.Say(name);
            }
            Finish(game);
            Assert.That((Tokens(game, 0, "Ann"), Tokens(game, 0, "Bob")), Is.EqualTo((1, 1)));
        }

        /// <summary>Nobody is asked about more creatures when nothing looks at them.</summary>
        [TestCase(null, false)]
        [TestCase("Gran-Gran", true)]
        [TestCase("Throne of the God-Pharaoh", true)]
        [TestCase("City of Brass", false)]
        [TestCase("Hotshot Mechanic", false)]
        [TestCase("Saryth, the Viper's Fang", true)]
        public void WhoElseCrewsIsOnlyAskedWhereItMatters(string other, bool isAsked)
        {
            var game = new TestGame(2).Main();
            var copter = game.Put(0, Real("Smuggler's Copter"));
            if (other != null) game.Put(0, Real(other));
            game.Put(0, Named("Ann", 2, 2));
            game.Put(0, Named("Bob", 2, 2));
            game.Use(0, copter, "Crew");
            game.Say("Tap Ann");
            Assert.That(game.State.PendingChoice?.Prompt.Contains("who else crews it") ?? false, Is.EqualTo(isAsked));
            Finish(game);
            Assert.That(copter.IsCreature, Is.True);
        }

        [Test]
        public void ArcboundTrackerIgnoresTheFirstSpell()
        {
            var game = new TestGame(2).Main();
            var tracker = game.Put(0, Real("Arcbound Tracker"));
            Effects(game).AddCounters(tracker.InstanceId, CounterType.PlusOnePlusOne, 2);
            for (var i = 0; i < 3; i++)
            {
                CastFree(game, 0);
                Finish(game);
                Assert.That(Counters(tracker), Is.EqualTo(2 + i));
            }
        }

        /// <summary>From a hand, or from somewhere else.</summary>
        [Test]
        public void SpellsAndLandsFromElsewhere()
        {
            foreach (var isExiled in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Shadow of the Goblin"));
                game.Put(0, Real("Pia Nalaar, Consul of Revival"));
                game.Put(1, Real("Aerial Extortionist"));
                CardInstance Get(CardDefinition definition) => isExiled ? game.PutOnTop(0, definition) : game.Put(0, definition, ZoneType.Hand);
                var (land, spell) = (Get(Forest), Get(Artifact("Ring", 0)));
                if (isExiled)
                {
                    game.Resolve(0, Sorcery("Exile the top two cards of your library. You may play those cards this turn.", "{0}"), "");
                    Assert.That(game.Player(0).Exile, Does.Contain(land));
                }
                var life = game.Player(1).Life;
                PlayLand(game, land);
                Assert.That((life - game.Player(1).Life, Tokens(game, 0, "Thopter")), Is.EqualTo(isExiled ? (1, 1) : (0, 0)));
                Assert.That(Drawn(game, 1, () =>
                {
                    Play(game, 0, spell, "");
                    Finish(game);
                }), Is.EqualTo(isExiled ? 1 : 0));
                Assert.That((life - game.Player(1).Life, Tokens(game, 0, "Thopter")), Is.EqualTo(isExiled ? (2, 2) : (0, 0)));
            }
        }

        [Test]
        public void ThousandFacedShadowHasToComeFromTheHandIntoTheAttack()
        {
            foreach (var isNinja in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var (bear, shadow) = (game.Put(0, Bear), game.Put(0, Real("Thousand-Faced Shadow"), ZoneType.Hand));
                var wolf = game.Put(0, Named("Wolf", 3, 3));
                if (isNinja)
                {
                    game.Fight(bear, At(1));
                    Effects(game).PutIntoAttack(wolf.InstanceId, At(1));
                    game.GiveMana(0, "CCUU");
                    game.Use(0, shadow, "Ninjutsu");
                }
                else Play(game, 0, shadow, "U");
                Finish(game, "Return Bear", "Wolf");
                Assert.That((shadow.Zone, Tokens(game, 0, "Wolf")), Is.EqualTo((ZoneType.Battlefield, isNinja ? 1 : 0)));
            }
        }

        [Test]
        public void NicolBolasSparesWhoeverHasALegend()
        {
            var game = new TestGame().Main();
            var bolas = game.Put(0, Real("Nicol Bolas, Dragon-God"));
            Effects(game).AddCounters(bolas.InstanceId, "loyalty", 9);
            game.Put(1, Legend("Hero"));
            game.Put(2, Walker("Jace"));
            game.Put(3, Bear);
            game.Put(3, MockDecks.Card("Relic", "{1}", "Legendary Artifact", ""));
            game.Use(0, bolas, "-8");
            Finish(game);
            Assert.That(string.Join(",", game.State.Players.Where(p => p.HasLost).Select(p => p.PlayerId)), Is.EqualTo("3"));
        }

        [Test]
        public void OnlyTheFirstTimeEachTurnCounts()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Captain America, Living Legend"));
            var brawler = game.Put(0, Real("Botanical Brawler"));
            Effects(game).AddCounters(brawler.InstanceId, CounterType.PlusOnePlusOne, 2);
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 2; i++)
            {
                Effects(game).SetTapped(bear.InstanceId, true);
                Finish(game);
                Assert.That(bear.IsTapped, Is.EqualTo(i == 1));
                Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
                Finish(game);
                Assert.That(Counters(brawler), Is.EqualTo(3));
            }
        }

        [Test]
        public void LuxArtilleryCountsAllCountersOnArtifactsAndCreatures()
        {
            foreach (var more in new[] { 0, 1 })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Lux Artillery"));
                var (ring, bear, charm, theirs) = (game.Put(0, Artifact("Ring")), game.Put(0, Bear), game.Put(0, Spell("enchantment")), game.Put(1, Bear));
                Effects(game).AddCounters(ring.InstanceId, "charge", 15);
                Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 14 + more);
                Effects(game).AddCounters(charm.InstanceId, "charge", 5);
                Effects(game).AddCounters(theirs.InstanceId, CounterType.PlusOnePlusOne, 5);
                EndTurn(game);
                Assert.That(game.Player(1).Life, Is.EqualTo(more == 1 ? 30 : 40));
            }
        }
        // ------------------------------------------------------------ Often played cards that only watched games had tried

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void EldraziMonumentWantsACreature(bool hasCreature, bool isKept)
        {
            var game = new TestGame(2).Main();
            var monument = game.Put(0, Real("Eldrazi Monument"));
            var bear = hasCreature ? game.Put(0, Bear) : null;
            if (hasCreature) Assert.That((Stats(bear), bear.HasKeyword("Flying"), bear.HasKeyword("Indestructible")), Is.EqualTo(((3, 3), true, true)));
            if (isKept) game.Put(0, Enchantment("Creatures you control can't be sacrificed."));
            GoTo(game, TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((monument.Zone, bear?.Zone), Is.EqualTo(hasCreature && !isKept ? (ZoneType.Battlefield, (ZoneType?)ZoneType.Graveyard) : (ZoneType.Graveyard, hasCreature ? ZoneType.Battlefield : (ZoneType?)null)));
        }

        [Test]
        public void WaveGoodbyeSparesCreaturesWithACounter()
        {
            var game = new TestGame(2).Main();
            var creatures = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear), game.Put(1, Bear) };
            var ring = game.Put(1, Artifact("Ring", 1));
            Effects(game).AddCounters(creatures[0].InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).AddCounters(creatures[2].InstanceId, CounterType.MinusOneMinusOne, 1);
            game.Resolve(0, Real("Wave Goodbye"), "UUUU");
            Finish(game);
            Assert.That(creatures.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand, ZoneType.Hand }));
            Assert.That(ring.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void OblivionStoneSparesWhatHasAFateCounter()
        {
            var game = new TestGame(2).Main();
            var stone = game.Put(0, Real("Oblivion Stone"));
            var (kept, lost, land, other) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Forest), game.Put(1, Artifact("Ring", 1)));
            Spend(game, stone, "Put a fate counter", "CCCC", On(kept));
            Assert.That(kept.GetCounters("fate"), Is.EqualTo(1));
            Effects(game).SetTapped(stone.InstanceId, false);
            Effects(game).AddCounters(land.InstanceId, "fate", 1);
            Spend(game, stone, "Destroy each", "CCCCC", null);
            Assert.That((kept.Zone, lost.Zone, land.Zone, other.Zone, stone.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That((kept.GetCounters("fate"), land.GetCounters("fate")), Is.EqualTo((0, 0)));
        }

        [TestCase("Desynchronization", "CCUU", ZoneType.Hand)]
        [TestCase("Urza's Ruinous Blast", "CCCCW", ZoneType.Exile)]
        public void HistoricAndLegendaryPermanentsStay(string name, string mana, ZoneType destination)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Legend("Captain"));
            var isHistoric = name == "Desynchronization";
            var (legend, artifact, saga, plain, land) = (game.Put(1, Legend("Hero")), game.Put(1, Artifact("Ring", 1)), game.Put(1, MockDecks.Card("Tale", "{G}", "Enchantment \u2014 Saga", "I, II, III \u2014 You gain 1 life.")), game.Put(1, Bear), game.Put(1, Forest));
            Effects(game).AddCounters(saga.InstanceId, "lore", 1);
            game.Resolve(0, Real(name), mana);
            Finish(game);
            var other = isHistoric ? ZoneType.Battlefield : destination;
            Assert.That((legend.Zone, artifact.Zone, saga.Zone, plain.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, other, other, destination, ZoneType.Battlefield)));
        }

        /// <summary>The counters come first, so the creatures that get them are modified then.</summary>
        [Test]
        public void SilkguardProtectsWhatIsModified()
        {
            var game = new TestGame(2).Main();
            var (counted, equipped, plain, theirs) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear), game.Put(1, Bear));
            var sword = Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}"), equipped);
            Effects(game).AddCounters(theirs.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.GiveMana(0, "GG");
            Play(game, 0, game.Put(0, Real("Silkguard"), ZoneType.Hand), "", null, 1, On(counted));
            Finish(game);
            Assert.That((counted.HasKeyword("Hexproof"), equipped.HasKeyword("Hexproof"), sword.HasKeyword("Hexproof"), plain.HasKeyword("Hexproof"), theirs.HasKeyword("Hexproof")), Is.EqualTo((true, true, true, false, false)));
        }

        [Test]
        public void LongLostLancesHelpEverybodyWithEquipmentInYourTurn()
        {
            var game = new TestGame(2).Main();
            var (rider, other, plain) = (game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear));
            Equip(game, 0, Real("Long-Lost Lances"), rider);
            Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature gets +1/+0.\nEquip {1}"), other);
            Assert.That(new[] { rider, other, plain }.Select(c => (c.Power, c.HasKeyword("First strike"), c.HasKeyword("Vigilance"))), Is.EqualTo(new[] { (4, true, true), (3, true, true), (2, false, false) }));
            EndTurn(game);
            Assert.That(new[] { rider, other, plain }.Select(c => (c.Power, c.HasKeyword("First strike"), c.HasKeyword("Vigilance"))), Is.EqualTo(new[] { (4, false, false), (3, false, false), (2, false, false) }));
        }

        [Test]
        public void JadarStopsWhileSomethingIsDecayed()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Jadar, Ghoulcaller of Nephalia"));
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(1));
            EndTurn(game);
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(1));
            EndTurn(game);
            game.Put(0, Bear);
            Effects(game).Destroy(game.Named(0, "Zombie").Select(c => c.InstanceId).ToList());
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(Tokens(game, 0, "Zombie"), Is.EqualTo(1));
        }

        [TestCase(12, false)]
        [TestCase(13, true)]
        [TestCase(14, false)]
        public void TriskaidekaphileWantsExactlyThirteen(int cards, bool wins)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Triskaidekaphile"));
            EmptyHand(game, 0);
            for (var i = 0; i < cards; i++) game.Put(0, Bear, ZoneType.Hand);
            GoTo(game, TurnStep.Upkeep, 1);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards), "No maximum hand size.");
            GoTo(game, TurnStep.Upkeep, 0);
            Finish(game);
            Assert.That((game.State.IsGameOver, game.State.WinnerId), Is.EqualTo(wins ? (true, (int?)0) : (false, null)));
        }

        [Test]
        public void LiberatorCountsTheManaThatWasSpent()
        {
            var game = new TestGame(2).Main();
            var liberator = game.Put(0, Real("Liberator, Urza's Battlethopter"));
            void CastFor(string mana) { game.Cast(0, Sorcery("You gain 1 life.", mana == "" ? "{0}" : "{" + mana.Length + "}"), mana); Finish(game); }
            CastFor("C");
            Assert.That(Counters(liberator), Is.EqualTo(0));
            CastFor("CC");
            Assert.That(Counters(liberator), Is.EqualTo(1));
            CastFor("CC");
            Assert.That(Counters(liberator), Is.EqualTo(1));
            CastFor("CCC");
            Assert.That(Counters(liberator), Is.EqualTo(2));
            EndTurn(game);
            game.Put(0, Forest);
            HandOver(game, 0);
            var (ring, elf) = (game.Put(0, Artifact("Ring", 1), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
            game.GiveMana(0, "GGGG");
            Assert.That((CanCast(game, ring), CanCast(game, elf)), Is.EqualTo((true, false)), "Only colorless spells and artifacts have flash.");
        }

        [Test]
        public void ShalaiProtectsEverybodyButHerself()
        {
            var game = new TestGame(2).Main();
            var (shalai, bear, walker, ring) = (game.Put(0, Real("Shalai, Voice of Plenty")), game.Put(0, Bear), game.Put(0, Walker("Jace")), game.Put(0, Artifact("Ring", 1)));
            var theirs = game.Put(1, Bear);
            HandOver(game, 1);
            bool CanAim(string text, GameTarget target)
            {
                var spell = game.Put(1, Instant(text, "{0}"), ZoneType.Hand);
                return Targeting.GetError(spell.Face.Behavior.Spell.Modes[0].Targets[0], target, new EffectContext(game.State, spell, 1)) == null;
            }
            Assert.That(new[] { shalai, bear, walker, ring, theirs }.Select(c => CanAim("Destroy target permanent.", On(c))), Is.EqualTo(new[] { true, false, false, true, true }));
            Assert.That(new[] { 0, 1 }.Select(p => CanAim("Target player loses 1 life.", At(p))), Is.EqualTo(new[] { false, true }));
            game.Put(0, Forest);
            HandOver(game, 0);
            Spend(game, shalai, "Put a +1/+1 counter", "CCCCGG", null);
            Assert.That((Counters(shalai), Counters(bear), Counters(theirs)), Is.EqualTo((1, 1, 0)));
        }

        /// <summary>It has to attack the player with the most life when it attacks and when its ability resolves. What is gone by then attacked whom it attacked last (608.2h).</summary>
        [TestCase("nothing", true)]
        [TestCase("gains", false)]
        [TestCase("dies", true)]
        public void ScourgeOfTheThroneLooksAtLifeTwice(string happens, bool isAgain)
        {
            var game = new TestGame(3).Main();
            var (scourge, bear) = (game.Put(0, Real("Scourge of the Throne")), game.Put(0, Bear));
            game.Attack((scourge, At(1)), (bear, At(2)));
            if (happens == "gains") Effects(game).ChangeLife(0, 5);
            if (happens == "dies") Effects(game).Destroy(new[] { scourge.InstanceId });
            Finish(game);
            Assert.That((bear.IsTapped, game.State.ExtraPhases.Count), Is.EqualTo((!isAgain, isAgain ? 1 : 0)));
        }

        [Test]
        public void ConsumingTideCountsHandsAfterwards()
        {
            var game = new TestGame(4).Main();
            foreach (var player in Enumerable.Range(0, 4)) EmptyHand(game, player);
            game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(1, Named("Theirs" + i, 1, 1));
            game.Put(2, Bear);
            for (var i = 0; i < 2; i++) game.Put(3, Artifact("Ring" + i, 1), i == 0 ? ZoneType.Battlefield : ZoneType.Hand);
            Assert.That(Drawn(game, 0, () => { game.Resolve(0, Real("Consuming Tide"), "UUUU"); Finish(game); }), Is.EqualTo(2));
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(new[] { 2, 2, 0, 1 }));
        }

        /// <summary>113.7a: an artifact that was sacrificed for its ability is still an artifact source, and what has become an artifact since is one, too.</summary>
        [Test]
        public void GreenSlimeKnowsTheSource()
        {
            foreach (var kind in new[] { "Food", "animated", "Bear" })
            {
                var game = new TestGame(2).Main();
                var source = game.Put(1, kind == "Food" ? MockDecks.Card("Snack", "{1}", "Artifact", "{T}, Sacrifice this artifact: You gain 3 life.") : Creature(2, 2, "{T}: You gain 3 life."));
                HandOver(game, 1);
                game.Use(1, source, "gain 3 life");
                HandOver(game, 0);
                if (kind == "animated") game.Resolve(0, Instant("Target creature becomes an artifact in addition to its other types until end of turn.", "{0}"), "", On(source));
                game.GiveMana(0, "CCG");
                Play(game, 0, game.Put(0, Real("Green Slime"), ZoneType.Hand), "");
                Finish(game);
                Assert.That((game.Player(1).Life, source.Zone), Is.EqualTo(kind == "Bear" ? (43, ZoneType.Battlefield) : (40, ZoneType.Graveyard)), kind);
            }
        }
        private static CardDefinition Costing(string name, int cost, string typeLine = "Creature \u2014 Beast") =>
            typeLine.Contains("Creature") ? MockDecks.Creature(name, "{" + cost + "}", typeLine.Split('\u2014')[1].Trim(), 3, 3) : MockDecks.Card(name, "{" + cost + "}", typeLine);

        /// <summary>Whether an ability or a spell can take each of these cards as its target.</summary>
        private static string Allowed(TestGame game, Ability ability, CardInstance source, params CardInstance[] cards) =>
            string.Join(", ", cards.Where(c => ability.Modes[0].Targets[0].Cards.Matches(c, new EffectContext(game.State, source, source.ControllerId))).Select(c => c.Name));

        [Test]
        public void LootCountsLands()
        {
            foreach (var wanted in new[] { "Four", "Three" })
            {
                var game = new TestGame(2).Main();
                var loot = game.Put(0, Real("Loot, Exuberant Explorer"));
                for (var i = 0; i < 3; i++) game.Put(0, Forest);
                var cards = new[] { Costing("Four", 4), Costing("Three", 3), Forest, Artifact("Ring", 1), Bear, Forest }.Select(c => game.PutOnTop(0, c)).ToList();
                Spend(game, loot, "Look at the top six", "CCCCGG", null, wanted);
                // Four is more than the three lands, so another one is taken.
                Assert.That((cards[0].Zone, cards.Count(c => c.Zone == ZoneType.Library)), Is.EqualTo((ZoneType.Library, 5)));
                if (wanted == "Three") Assert.That(cards[1].Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void TezzeretsEmblemWakesArtifactsOnlyOnce()
        {
            var game = new TestGame(2).Main();
            var (tezzeret, ring, golem) = (game.Put(0, Real("Tezzeret, Cruel Captain")), game.Put(0, Artifact("Ring", 1)), game.Put(0, ArtifactCreature("Golem", 1, 1)));
            Effects(game).AddCounters(tezzeret.InstanceId, "loyalty", 4);
            game.Use(0, tezzeret, "You get an emblem");
            Finish(game);
            foreach (var (target, sizes) in new[] { ("Ring", ((3, 3), (1, 1))), ("Ring", ((6, 6), (1, 1))), ("Golem", ((6, 6), (4, 4))) })
            {
                if (ring.IsCreature) GoTo(game, TurnStep.PostcombatMain, 1);
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                Finish(game, target);
                Assert.That((ring.IsCreature, ring.Effective.HasType("Robot"), golem.Effective.HasType("Robot"), (Stats(ring), Stats(golem))), Is.EqualTo((true, true, false, sizes)));
            }
        }

        [Test]
        public void HavenFindsDragonsAndUgin()
        {
            var game = new TestGame(2).Main();
            var haven = game.Put(0, Real("Haven of the Spirit Dragon"));
            var cards = new[] { Named("Dragon", 4, 4, "Dragon"), MockDecks.Creature("Shifter", "{1}", "Shapeshifter", 1, 1, "Changeling"), Bear, Kindred("Dragon"), Costing("Ugin", 8, "Legendary Planeswalker \u2014 Ugin"), Costing("Jace", 4, "Legendary Planeswalker \u2014 Jace") }
                .Select(c => game.Put(0, c, ZoneType.Graveyard)).ToArray();
            Assert.That(Allowed(game, haven.Effective.Activated.Single(a => a.Text.Contains("Return target")), haven, cards), Is.EqualTo("Dragon, Shifter, Ugin"));
            Spend(game, haven, "Return target", "CC", On(cards[4]));
            Assert.That((cards[4].Zone, haven.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
        }

        [TestCase(false, 2)]
        [TestCase(true, 5)]
        public void DelayedBlastFireballBurnsMoreFromExile(bool isExiled, int damage)
        {
            var game = new TestGame(3).Main();
            var fireball = isExiled ? game.PutOnTop(0, Real("Delayed Blast Fireball")) : game.Put(0, Real("Delayed Blast Fireball"), ZoneType.Hand);
            if (isExiled) game.Resolve(0, Sorcery("Exile the top card of your library. You may play it this turn.", "{0}"), "");
            var creatures = new[] { game.Put(0, Bear), game.Put(1, Bear), game.Put(2, Named("Giant", 4, 4)), game.Put(2, Named("Titan", 6, 6)) };
            Play(game, 0, fireball, "CRR");
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40 - damage, 40 - damage }));
            Assert.That(creatures.Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { true, false, !isExiled, true }));
        }

        [TestCase(2, ZoneType.Hand)]
        [TestCase(3, ZoneType.Battlefield)]
        [TestCase(4, ZoneType.Battlefield)]
        public void MerenComparesExperience(int experience, ZoneType zone)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Meren of Clan Nel Toth"));
            Effects(game).AddPlayerCounters(0, "experience", experience);
            var beast = game.Put(0, Costing("Three", 3), ZoneType.Graveyard);
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game);
            Assert.That(beast.Zone, Is.EqualTo(zone));
        }

        [Test]
        public void FellTheMightySparesTheTargetAndItsEquals()
        {
            var game = new TestGame(2).Main();
            var creatures = new[] { 1, 2, 2, 3, 5 }.Select((power, i) => game.Put(i % 2, Named("Creature" + i, power, 9))).ToList();
            game.Resolve(0, Real("Fell the Mighty"), "CCCCW", On(creatures[1]));
            Finish(game);
            Assert.That(creatures.Select(c => c.Zone == ZoneType.Battlefield), Is.EqualTo(new[] { true, true, true, false, false }));
        }

        [TestCase("Scourge of Fleets", "CCCCCUU")]
        [TestCase("Spectral Deluge", "CCCCUU")]
        public void IslandsWashCreaturesAway(string name, string mana)
        {
            var game = new TestGame(3).Main();
            foreach (var land in new[] { "Basic Land \u2014 Island", "Basic Land \u2014 Island", "Land \u2014 Island Swamp", "Basic Land \u2014 Forest" }) game.Put(0, MockDecks.Card("Place", "", land));
            game.Put(1, MockDecks.Card("Theirs", "", "Basic Land \u2014 Island"));
            var creatures = new[] { game.Put(0, Named("Mine", 1, 1)), game.Put(1, Named("Small", 5, 3)), game.Put(2, Named("Tiny", 1, 1)), game.Put(2, Named("Tough", 1, 4)) };
            game.Resolve(0, Real(name), mana);
            Finish(game);
            Assert.That(creatures.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand, ZoneType.Battlefield }));
        }

        [Test]
        public void SwarmyardMassacreCountsTheVermin()
        {
            var game = new TestGame(2).Main();
            var (rat, bear, giant, spider) = (game.Put(0, Named("Rat", 1, 1, "Rat")), game.Put(0, Named("Cub", 3, 3, "Bear")), game.Put(1, Named("Giant", 5, 5, "Giant")), game.Put(1, Named("Spider", 2, 2, "Spider")));
            game.Resolve(0, Real("Swarmyard Massacre"), "CCCBB");
            Finish(game);
            Assert.That((Tokens(game, 0, "Squirrel"), Stats(rat), bear.Zone, Stats(giant), Stats(spider)), Is.EqualTo((2, (1, 1), ZoneType.Graveyard, (2, 2), (2, 2))));
        }

        [TestCase(5, ZoneType.Hand)]
        [TestCase(6, ZoneType.Battlefield)]
        public void StitchTogetherWithThreshold(int others, ZoneType zone)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            for (var i = 0; i < others; i++) game.Put(0, Forest, ZoneType.Graveyard);
            game.Resolve(0, Real("Stitch Together"), "BB", On(bear));
            Finish(game);
            Assert.That(bear.Zone, Is.EqualTo(zone));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AleshaReturnsWhatHerPowerAllows(bool attacks)
        {
            var game = new TestGame(2).Main();
            var alesha = game.Put(0, Real("Alesha, Who Laughs at Fate"));
            var (three, four) = (game.Put(0, Costing("Three", 3), ZoneType.Graveyard), game.Put(0, Costing("Four", 4), ZoneType.Graveyard));
            if (attacks) game.Attack((alesha, At(1)));
            Finish(game);
            GoTo(game, TurnStep.EndStep, 0);
            Finish(game, "Four", "Three");
            Assert.That((alesha.Power, three.Zone, four.Zone), Is.EqualTo(attacks ? (3, ZoneType.Battlefield, ZoneType.Graveyard) : (2, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void AnticausalVestigeBringsWhatTheLandsAllow()
        {
            foreach (var wanted in new[] { "Three", "Bear" })
            {
                var game = new TestGame(2).Main();
                var vestige = game.Put(0, Real("Anticausal Vestige"));
                game.Put(0, Forest);
                game.Put(0, Forest);
                EmptyHand(game, 0);
                var (three, bear) = (game.Put(0, Costing("Three", 3), ZoneType.Hand), game.Put(0, Bear, ZoneType.Hand));
                Effects(game).Destroy(new[] { vestige.InstanceId });
                game.PutOnTop(0, Forest);
                Finish(game, wanted, "Yes");
                Assert.That((three.Zone, bear.Zone, bear.Zone == ZoneType.Battlefield && bear.IsTapped), Is.EqualTo((ZoneType.Hand, wanted == "Bear" ? ZoneType.Battlefield : bear.Zone, wanted == "Bear" || bear.Zone == ZoneType.Battlefield)));
            }
        }

        [Test]
        public void HydroidKrasisRoundsDown()
        {
            var game = new TestGame(2).Main();
            var krasis = game.Put(0, Real("Hydroid Krasis"), ZoneType.Hand);
            Assert.That(Drawn(game, 0, () =>
            {
                Play(game, 0, krasis, "CCCCCGU", null, 5);
                Finish(game);
            }), Is.EqualTo(2));
            Assert.That((game.Player(0).Life, Stats(krasis)), Is.EqualTo((42, (5, 5))));
        }

        [Test]
        public void GreyHavensLookAtLegendaryCreatureCards()
        {
            var game = new TestGame(2).Main();
            var havens = game.Put(0, Real("The Grey Havens"));
            Assert.That(ManaOffered(game, havens), Is.EqualTo("{C}"));
            game.Put(0, MockDecks.Card("Hero", "{W}{U}", "Legendary Creature \u2014 Elf", "", 1, 1), ZoneType.Graveyard);
            game.Put(0, MockDecks.Card("Relic", "{B}", "Legendary Enchantment"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.Put(1, MockDecks.Card("Villain", "{R}", "Legendary Creature \u2014 Orc", "", 1, 1), ZoneType.Graveyard);
            Assert.That(ManaOffered(game, havens), Is.EqualTo("{C} {W} {U}"));
        }

        [Test]
        public void MultaniLivesOnLands()
        {
            var game = new TestGame(2).Main();
            var lands = new[] { game.Put(0, Forest), game.Put(0, Forest), game.Put(0, Forest) };
            game.Put(0, Forest, ZoneType.Graveyard);
            game.Put(1, Forest);
            var multani = game.Put(0, Real("Multani, Yavimaya's Avatar"));
            Assert.That(Stats(multani), Is.EqualTo((4, 4)));
            Effects(game).Destroy(new[] { multani.InstanceId });
            Finish(game);
            Spend(game, multani, "Return Multani", "CG", null);
            Assert.That((multani.Zone, lands.Count(l => l.Zone == ZoneType.Hand)), Is.EqualTo((ZoneType.Hand, 2)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConquerorsFlailSilencesOpponentsWhileItIsHeld(bool isHeld)
        {
            var game = new TestGame(2).Main();
            var flail = game.Put(0, Real("Conqueror's Flail"));
            var bear = game.Put(0, Bear);
            game.Put(0, Colored("WU"));
            var spell = game.Put(1, Instant("You gain 1 life.", "{0}"), ZoneType.Hand);
            bool IsSilenced() => !LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => a.CardId == spell.InstanceId);
            if (isHeld) Spend(game, flail, "Equip", "CC", On(bear));
            Assert.That(Stats(bear), Is.EqualTo(isHeld ? (5, 5) : (2, 2)), "Green, white and blue.");
            HandOver(game, 1);
            Assert.That(IsSilenced(), Is.EqualTo(isHeld));
            EndTurn(game);
            HandOver(game, 1);
            Assert.That(IsSilenced(), Is.False);
        }

        [Test]
        public void ThranPowerSuitCountsWhatIsAttached()
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Equip(game, 0, Real("Thran Power Suit"), bear);
            Assert.That((Stats(bear), bear.Effective.Keywords.Any(k => k.StartsWith("Ward"))), Is.EqualTo(((3, 3), true)));
            Equip(game, 0, MockDecks.Card("Sword", "{1}", "Artifact \u2014 Equipment", "Equipped creature has flying.\nEquip {1}"), bear);
            HandOver(game, 0);
            game.Resolve(0, Aura("Enchant creature\nEnchanted creature has reach."), "G", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((5, 5)));
        }

        [Test]
        public void GreaterAuramancyShroudsTheOthers()
        {
            var game = new TestGame(2).Main();
            var (auramancy, other, theirs, bear, plain) = (game.Put(0, Real("Greater Auramancy")), game.Put(0, Enchantment("You have hexproof.")), game.Put(1, Enchantment("You have hexproof.")), game.Put(0, Bear), game.Put(0, Bear));
            var aura = game.Resolve(0, Aura("Enchant creature\nEnchanted creature has reach."), "G", On(bear));
            Assert.That(new[] { auramancy, other, theirs, bear, plain, aura }.Select(c => c.HasKeyword("Shroud")), Is.EqualTo(new[] { false, true, false, true, false, true }));
        }
        // ------------------------------------------------------------ Amounts and conditions that no test had used

        /// <summary>How much life each player has lost since the start.</summary>
        private static string Lost(TestGame game) => string.Join(" ", game.State.Players.Select(p => 40 - p.Life));

        [Test]
        public void ManaCannonsCountTheColorsOfTheSpell()
        {
            foreach (var (colors, damage) in new[] { ("G", 0), ("WU", 2), ("WUBRG", 5) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Mana Cannons"));
                Play(game, 0, Colored(colors), colors);
                Finish(game, "Player 2", "P1");
                Assert.That(Lost(game), Is.EqualTo("0 " + damage).Or.EqualTo(damage + " 0"));
                Assert.That(game.State.Players.Sum(p => p.Life), Is.EqualTo(80 - damage));
            }
        }

        [Test]
        public void CrystalCountsTheColorsOfNoncreatureSpells()
        {
            foreach (var (card, mana, damage) in new[] { (Artifact("Ring"), "C", 0), (Colored("WU"), "WU", 0), (Instant("You gain 1 life.", "{R}{G}{W}"), "RGW", 3) })
            {
                var game = new TestGame(3).Main();
                game.Put(0, Real("Crystal, Inhuman Princess"));
                var life = game.Player(0).Life;
                Play(game, 0, card, mana);
                Finish(game);
                Assert.That(game.State.Players.Skip(1).Select(p => 40 - p.Life), Is.EqualTo(new[] { damage, damage }), card.Name);
            }
        }

        [Test]
        public void RugOfSmotheringCountsTheSpellsOfEachPlayer()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Rug of Smothering"));
            for (var i = 0; i < 3; i++) Finish(CastFreely(game, 0));
            Finish(CastFreely(game, 1));
            Assert.That(Lost(game), Is.EqualTo("6 1"));
        }

        /// <summary>A player casts a free instant that does nothing to life totals.</summary>
        private static TestGame CastFreely(TestGame game, int player)
        {
            HandOver(game, player);
            game.Cast(player, Instant("Scry 1.", "{0}"), "");
            return game;
        }

        [Test]
        public void ApothecaryWhiteCountsPlayersAndNoPlaneswalkers()
        {
            var game = new TestGame(4).Main();
            var white = game.Put(0, Real("Apothecary White"));
            var others = new[] { game.Put(0, Bear), game.Put(0, Bear), game.Put(0, Bear) };
            var walker = game.Put(3, Walker("Jace"));
            game.Attack((white, At(1)), (others[0], At(1)), (others[1], At(2)), (others[2], On(walker)));
            Finish(game);
            Assert.That(Tokens(game, 0, "Food"), Is.EqualTo(2));
        }

        [Test]
        public void BirthOfTheImperiumDrawsForSmallerArmies()
        {
            var game = new TestGame(4).Main();
            var saga = game.Resolve(0, Real("Birth of the Imperium"), "CCWUB");
            Finish(game);
            Assert.That(Tokens(game, 0), Is.EqualTo(3), "One for each opponent.");
            for (var i = 0; i < 6; i++) game.Put(1, Bear);
            for (var i = 0; i < 4; i++) game.Put(2, Bear);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            // Player 2 has five creatures left, and player 3 as many as you.
            Assert.That(Enumerable.Range(1, 3).Select(p => game.Player(p).Battlefield.Count(c => c.IsCreature)), Is.EqualTo(new[] { 5, 3, 0 }));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Drawn(game, 0, () => GoTo(game, TurnStep.PrecombatMain, 0)), Is.EqualTo(3), "The card of the turn, and two for player 4.");
        }

        [Test]
        public void BountyBoardRewardsAllOpponentsOfTheController()
        {
            var game = new TestGame(3).Main();
            var board = game.Put(0, Real("Bounty Board"));
            var (bear, other) = (game.Put(1, Bear), game.Put(1, Bear));
            Spend(game, board, "bounty counter", "C", On(bear));
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            Kill(game, other);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 40, 40 }));
            Kill(game, bear);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 42, 40, 42 }));
            Assert.That(game.State.Players.Select((p, i) => p.Hand.Count - hands[i]), Is.EqualTo(new[] { 1, 0, 1 }));
        }

        [Test]
        public void SubjugateTheHobbitsLeavesCommanders()
        {
            var game = new TestGame(2).Main();
            var commander = game.Put(1, Legend("Boss"), ZoneType.Battlefield, isCommander: true);
            var cards = new[] { commander, game.Put(1, Costing("Three", 3)), game.Put(1, Costing("Four", 4)), game.Put(0, Bear), game.Put(1, Artifact("Ring", 1)) };
            game.Resolve(0, Real("Subjugate the Hobbits"), "CCCCCUU");
            Finish(game);
            Assert.That(string.Join(" ", cards.Select(c => c.ControllerId)), Is.EqualTo("1 0 1 0 1"));
        }

        [TestCase(0, true)]
        [TestCase(1, false)]
        public void SoulSnareAlsoProtectsYourPlaneswalkers(int owner, bool isOffered)
        {
            var game = new TestGame(3).Main(2);
            var snare = game.Put(0, Real("Soul Snare"));
            var walker = game.Put(owner, Walker("Jace"));
            var bear = game.Put(2, Bear);
            game.Attack((bear, On(walker)));
            game.GiveMana(0, "W");
            HandOver(game, 0);
            Assert.That(CanUse(game, snare), Is.EqualTo(isOffered));
        }

        [Test]
        public void ClamavusDoublesWhatCountersGive()
        {
            var game = new TestGame(2).Main();
            var (clamavus, bear, theirs, plain) = (game.Put(0, Real("Clamavus")), game.Put(0, Bear), game.Put(1, Bear), game.Put(0, Bear));
            foreach (var card in new[] { bear, theirs }) Effects(game).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 2);
            Effects(game).AddCounters(plain.InstanceId, "charge", 2);
            Assert.That((Stats(bear), Stats(theirs), Stats(plain), Stats(clamavus)), Is.EqualTo(((6, 6), (4, 4), (2, 2), (3, 3))));
        }

        /// <summary>"Spells you don't own" are cards of others that you may cast, wherever they are.</summary>
        [Test]
        public void ThievingVarmintPaysOnlyForStolenSpells()
        {
            foreach (var isStolen in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Thieving Varmint"));
                var card = game.PutOnTop(isStolen ? 1 : 0, Colored("RR"));
                game.Resolve(0, Sorcery(isStolen ? "Exile the top card of target opponent's library. You may cast it this turn." : "Exile the top card of your library. You may cast it this turn.", "{0}"), "", isStolen ? new[] { At(1) } : new GameTarget[0]);
                Finish(game);
                Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
                Assert.That(Affords(game, card), Is.EqualTo(isStolen));
                if (!isStolen) continue;
                game.Submit(new CastSpell(0, card.InstanceId) { TapsForMana = true });
                Finish(game);
                Assert.That((card.Zone, card.ControllerId, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 0, 39)));
            }
        }

        [Test]
        public void FreyaPaysForEquipmentAndForEquipping()
        {
            var game = new TestGame(2).Main();
            var freya = game.Put(0, Real("Freya Crescent"));
            freya.SummoningSickness = false;
            var club = MockDecks.Card("Club", "{1}", "Artifact \u2014 Equipment", "Equip {1}\n{1}: You gain 1 life.");
            var (own, spell, ring) = (game.Put(0, club), game.Put(0, club, ZoneType.Hand), game.Put(0, Artifact("Ring", 1), ZoneType.Hand));
            Assert.That((Affords(game, spell), Affords(game, ring)), Is.EqualTo((true, false)));
            var uses = LegalActionGenerator.GetPlays(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == own.InstanceId).Select(a => own.Effective.Activated[a.AbilityIndex].Text);
            Assert.That(string.Join(", ", uses), Is.EqualTo("Equip {1}"));
        }

        [Test]
        public void SagesReverieCountsYourAurasOnCreatures()
        {
            var game = new TestGame(2).Main();
            var (bear, land, theirs) = (game.Put(0, Bear), game.Put(0, Forest), game.Put(1, Bear));
            CardInstance Attach(int player, string kind, CardInstance host)
            {
                var aura = game.Put(player, Aura($"Enchant {kind}"));
                Effects(game).Attach(aura.InstanceId, host.InstanceId);
                return aura;
            }
            Attach(0, "creature", theirs);
            Attach(0, "land", land);
            Attach(1, "creature", bear);
            Assert.That(Drawn(game, 0, () =>
            {
                game.Resolve(0, Real("Sage's Reverie"), "CCCW", On(bear));
                Finish(game);
            }), Is.EqualTo(2));
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
        }

        [TestCase("Goblin", true)]
        [TestCase("Orc", true)]
        [TestCase("Elf", false)]
        public void StingShinesNearOrcs(string type, bool isFirst)
        {
            foreach (var attacks in new[] { true, false })
            {
                var game = new TestGame(2).Main(attacks ? 0 : 1);
                var (frodo, foe) = (game.Put(0, Bear), game.Put(1, Named("Foe", 2, 2, type)));
                Equip(game, 0, Real("Sting, the Glinting Dagger"), frodo);
                if (attacks) game.Attack((frodo, At(1)));
                else game.Attack((foe, At(0)));
                Assert.That(frodo.HasKeyword(Keyword.FirstStrike), Is.False);
                game.AdvanceTo(TurnStep.DeclareBlockers);
                game.Submit(attacks ? new DeclareBlockers(1, new BlockDeclaration(foe.InstanceId, frodo.InstanceId)) : new DeclareBlockers(0, new BlockDeclaration(frodo.InstanceId, foe.InstanceId)));
                Assert.That(frodo.HasKeyword(Keyword.FirstStrike), Is.EqualTo(isFirst));
            }
        }

        [Test]
        public void UlamogTheDefilerGrowsByWhatIsExiled()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Costing("Seven", 7), ZoneType.Exile);
            var half = (game.Player(1).Library.Count + 1) / 2;
            game.PutOnTop(1, Costing("Nine", 9));
            half = (game.Player(1).Library.Count + 1) / 2;
            var ulamog = game.Put(0, Real("Ulamog, the Defiler"), ZoneType.Hand);
            var left = Drawn(game, 1, () =>
            {
                Play(game, 0, ulamog, "CCCCCCCCCC");
                Finish(game);
            });
            Assert.That((left, Counters(ulamog), Stats(ulamog)), Is.EqualTo((half, 9, (16, 16))));
            for (var i = 0; i < 12; i++) game.Put(1, Forest);
            ulamog.SummoningSickness = false;
            game.Attack((ulamog, At(1)));
            Finish(game);
            Assert.That(game.Player(1).Battlefield.Count, Is.EqualTo(3), "Annihilator 9.");
        }

        /// <summary>Without its mana cost, but the commander tax is an additional cost and has to be paid.</summary>
        [Test]
        public void GeodeGolemAsksForTheCommanderTax()
        {
            foreach (var (timesCast, lands) in new[] { (0, 0), (1, 0), (1, 2) })
            {
                var game = new TestGame(2).Main();
                var golem = game.Put(0, Real("Geode Golem"));
                var commander = game.Put(0, MockDecks.Card("Boss", "{7}", "Legendary Creature \u2014 Giant", "", 7, 7), ZoneType.Command, isCommander: true);
                for (var i = 0; i < timesCast; i++)
                {
                    game.GiveMana(0, "CCCCCCC");
                    game.Submit(new CastSpell(0, commander.InstanceId, 0));
                    Finish(game);
                    Effects(game).MoveCards(new[] { commander.InstanceId }, ZoneType.Command);
                }
                for (var i = 0; i < lands; i++) game.Put(0, Forest);
                Strike(game, golem, 1);
                Finish(game, "Cast", "Yes");
                Assert.That((commander.Zone, game.Player(0).Battlefield.Count(c => c.IsTapped && c.Effective.HasType("Land"))), Is.EqualTo((timesCast * 2 <= lands ? ZoneType.Battlefield : ZoneType.Command, timesCast * 2 <= lands ? timesCast * 2 : 0)));
            }
        }

        [Test]
        public void WeddingRingsCountForTheOther()
        {
            var game = new TestGame(3).Main();
            var ring = game.Resolve(0, Real("Wedding Ring"), "CCWW", new GameTarget[0]);
            Finish(game, "Player 2");
            Assert.That(Enumerable.Range(0, 3).Select(p => game.Named(p, "Wedding Ring").Count), Is.EqualTo(new[] { 1, 1, 0 }));
            // In your own turn, what you draw and gain is shared with whoever has the other one.
            var before = game.Player(1).Library.Count;
            Effects(game).DrawCards(0, 2);
            Effects(game).ChangeLife(0, 3);
            Effects(game).ChangeLife(2, 5);
            Finish(game);
            Assert.That((before - game.Player(1).Library.Count, game.Player(1).Life), Is.EqualTo((2, 43)));
            // In the turn of somebody else, nothing.
            EndTurn(game);
            EndTurn(game);
            before = game.Player(1).Library.Count;
            Effects(game).DrawCards(0, 1);
            Effects(game).ChangeLife(0, 3);
            Finish(game);
            Assert.That((before - game.Player(1).Library.Count, game.Player(1).Life), Is.EqualTo((0, 43)));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(false, false)]
        public void AinokStrikeLeaderAttacksWithTheCommander(bool isLeader, bool isCommander)
        {
            var game = new TestGame(4).Main();
            var (leader, commander, bear) = (game.Put(0, Real("Ainok Strike Leader")), game.Put(0, Legend("Boss"), ZoneType.Battlefield, isCommander: true), game.Put(0, Bear));
            commander.SummoningSickness = false;
            var attackers = new[] { (leader, isLeader), (commander, isCommander), (bear, true) }.Where(a => a.Item2).Select(a => (a.Item1, At(1))).ToArray();
            game.Attack(attackers);
            Finish(game);
            var goblins = game.State.Combat.Attackers.Where(a => game.State.GetCard(a.CardId).IsToken).Select(a => a.Target.PlayerId.Value).OrderBy(p => p);
            Assert.That(string.Join(" ", goblins), Is.EqualTo(isLeader || isCommander ? "1 2 3" : ""));
        }

        /// <summary>Also when the same creature is chosen again, and not when nothing can be chosen.</summary>
        [Test]
        public void CallOfTheRingDrawsForEachChoice()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Call of the Ring"));
            Assert.That(Drawn(game, 0, () => { game.Resolve(0, Sorcery("The Ring tempts you."), "G"); Finish(game, "Yes", "Pay"); }), Is.EqualTo(0));
            game.Put(0, Bear);
            for (var i = 0; i < 2; i++) Assert.That(Drawn(game, 0, () => { game.Resolve(0, Sorcery("The Ring tempts you."), "G"); Finish(game, "Pay", "Yes", "Bear"); }), Is.EqualTo(1));
            Assert.That(game.Player(0).Life, Is.EqualTo(36));
        }

        private static void EmptyLibrary(TestGame game, int player) =>
            Effects(game).MoveCards(game.Player(player).Library.Select(c => c.InstanceId).ToList(), ZoneType.Exile);

        [Test]
        public void ReachTheHorizonFindsTownsWithOtherNames()
        {
            var game = new TestGame(2).Main();
            EmptyLibrary(game, 0);
            CardDefinition Town(string name) => MockDecks.Card(name, "", "Land \u2014 Town", "{T}: Add {C}.");
            var cards = new[] { Forest, Forest, MockDecks.Card("Dual", "", "Land \u2014 Forest Island"), Town("Zanarkand"), Bear }.Select(c => game.PutOnTop(0, c)).ToList();
            Play(game, 0, Real("Reach the Horizon"), "CCCG");
            game.PassAround();
            var first = game.Options;
            game.Choose(first.FindIndex(o => o.Contains("Forest")));
            var second = game.Options;
            Finish(game, "Zanarkand");
            Assert.That((first.Count(o => o.Contains("Forest")), first.Any(o => o.Contains("Zanarkand")), first.Any(o => o.Contains("Dual") || o.Contains("Bear"))), Is.EqualTo((1, true, false)).Or.EqualTo((2, true, false)));
            Assert.That(second.Any(o => o.Contains("Forest")), Is.False, "They need different names.");
            Assert.That((game.Named(0, "Forest").Count(c => c.IsTapped), cards[3].Zone, cards[3].IsTapped), Is.EqualTo((1, ZoneType.Battlefield, true)));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ExpandTheSphereProliferatesForMissingLands(int lands)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            for (var i = 0; i < 6; i++) game.PutOnTop(0, i < lands ? Forest : Bear);
            Play(game, 0, Real("Expand the Sphere"), "CCCG");
            Finish(game, "Forest", "Bear");
            Assert.That((game.Named(0, "Forest").Count(c => c.IsTapped), Counters(bear)), Is.EqualTo((lands, 3 - lands)));
        }

        [TestCase(false, 3)]
        [TestCase(true, 6)]
        public void ChocoboKickHitsTwiceAsHard(bool isKicked, int damage)
        {
            var game = new TestGame(2).Main();
            var (bird, wall, land) = (game.Put(0, Named("Bird", 3, 3)), game.Put(1, Named("Wall", 0, 9)), game.Put(0, Forest));
            Play(game, 0, game.Put(0, Real("Chocobo Kick"), ZoneType.Hand), "CG", isKicked ? "Kicker" : null, null, On(bird), On(wall));
            Finish(game);
            Assert.That((wall.DamageMarked, land.Zone), Is.EqualTo((damage, isKicked ? ZoneType.Hand : ZoneType.Battlefield)));
        }
        [Test]
        public void AvatarKuruksSpiritsMeetOnlySpirits()
        {
            var game = new TestGame(2).Main();
            var kuruk = Turned(game, 0, Two("The Legend of Kuruk"));
            Assert.That(kuruk.Name, Is.EqualTo("Avatar Kuruk"));
            CastFreely(game, 0);
            Finish(game);
            CastFreely(game, 1);
            Finish(game);
            var spirit = game.Player(0).Battlefield.Single(c => c.IsToken);
            var (bear, ghost) = (game.Put(1, Bear), game.Put(1, Named("Ghost", 1, 1, "Spirit")));
            foreach (var player in new[] { 1, 0 })
            {
                GoTo(game, TurnStep.PrecombatMain, player);
                spirit.SummoningSickness = spirit.IsTapped = ghost.IsTapped = bear.IsTapped = false;
                if (player == 0) game.Attack((spirit, At(1)));
                else game.Attack((bear, At(0)), (ghost, At(0)));
                game.AdvanceTo(TurnStep.DeclareBlockers, player);
                var blocks = LegalActionGenerator.GetPossibleBlocks(game.State, 1 - player).Select(b => game.State.GetCard(b.BlockerId).Name + "-" + game.State.GetCard(b.AttackerId).Name).Where(b => b.Contains(spirit.Name));
                Assert.That(string.Join(" ", blocks), Is.EqualTo(player == 0 ? "Ghost-Spirit" : "Spirit-Ghost"));
            }
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        public void ObsessivePursuitCountsWhatYouSacrificed(int sacrificed)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Obsessive Pursuit"));
            var bear = game.Put(0, Bear);
            Effects(game).Sacrifice(Enumerable.Range(0, sacrificed).Select(_ => game.Put(0, Artifact("Clue")).InstanceId).ToList());
            Effects(game).Sacrifice(new[] { game.Put(1, Artifact("Clue")).InstanceId });
            game.Attack((bear, At(1)));
            Finish(game);
            Assert.That((Counters(bear), bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((sacrificed, sacrificed == 3)));
        }

        /// <summary>The spell itself is not in the graveyard yet.</summary>
        [TestCase(false, false, 1)]
        [TestCase(true, false, 1)]
        [TestCase(true, true, 2)]
        public void FlowStateNeedsBothKinds(bool hasInstant, bool hasSorcery, int cards)
        {
            var game = new TestGame(2).Main();
            if (hasInstant) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            if (hasSorcery) game.Put(0, Sorcery("You gain 1 life."), ZoneType.Graveyard);
            var state = game.Put(0, Real("Flow State"), ZoneType.Hand);
            var hand = game.Player(0).Hand.Count;
            Play(game, 0, state, "CU");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand - 1 + cards));
        }

        [TestCase(false, "Squirrel", 1)]
        [TestCase(false, "Bear", 0)]
        [TestCase(true, "Bear", 1)]
        public void CacheGrabLikesSquirrels(bool hasSquirrel, string taken, int food)
        {
            var game = new TestGame(2).Main();
            if (hasSquirrel) game.Put(0, Named("Pet", 1, 1, "Squirrel"));
            foreach (var card in new[] { Forest, Bear, Instant("You gain 1 life."), Named("Squirrel", 1, 1, "Squirrel") }) game.PutOnTop(0, card);
            Play(game, 0, Real("Cache Grab"), "CG");
            Finish(game, taken);
            Assert.That((game.Player(0).Hand.Count(c => c.Name == taken), Tokens(game, 0, "Food")), Is.EqualTo((1, food)));
        }

        [Test]
        public void AstarionsThirstCountsThePowerOfWhatIsExiled()
        {
            var game = new TestGame(2).Main();
            var (commander, victim, bear) = (game.Put(0, Legend("Boss"), ZoneType.Battlefield, isCommander: true), game.Put(1, Named("Giant", 3, 5)), game.Put(0, Bear));
            Effects(game).AddCounters(victim.InstanceId, CounterType.PlusOnePlusOne, 1);
            Play(game, 0, Real("Astarion's Thirst"), "CCCB", On(victim));
            Finish(game);
            Assert.That((victim.Zone, Counters(commander), Counters(bear)), Is.EqualTo((ZoneType.Exile, 4, 0)));
        }

        [Test]
        public void RuinousIntrusionCountsTheManaValue()
        {
            var game = new TestGame(2).Main();
            var (bear, ring) = (game.Put(0, Bear), game.Put(1, Artifact("Ring", 5)));
            Play(game, 0, Real("Ruinous Intrusion"), "CCCG", On(ring), On(bear));
            Finish(game);
            Assert.That((ring.Zone, Counters(bear)), Is.EqualTo((ZoneType.Exile, 5)));
        }

        [TestCase(4, 1)]
        [TestCase(5, 1)]
        [TestCase(6, 0)]
        public void PadeemComparesTheGreatestArtifacts(int others, int cards)
        {
            var game = new TestGame(2).Main(1);
            game.Put(0, Real("Padeem, Consul of Innovation"));
            game.Put(0, Artifact("Ring", 5));
            game.Put(1, Artifact("Orb", others));
            game.Put(1, Costing("Beast", 9));
            Assert.That(Drawn(game, 0, () => GoTo(game, TurnStep.Draw, 0)), Is.EqualTo(1 + cards));
        }

        [TestCase(2, 1)]
        [TestCase(3, 1)]
        [TestCase(4, 0)]
        public void FenrirComparesTheGreatestCreatures(int others, int cards)
        {
            var game = new TestGame(2).Main();
            game.Put(1, Named("Foe", others, 9));
            var saga = game.Resolve(0, Real("Summon: Fenrir"), "CCG");
            Finish(game);
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsTapped), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var bear = game.Resolve(0, Bear, "CG");
            Finish(game);
            Assert.That(Counters(bear), Is.EqualTo(1));
            Effects(game).Destroy(new[] { bear.InstanceId });
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(Drawn(game, 0, () => GoTo(game, TurnStep.PrecombatMain, 0)), Is.EqualTo(1 + cards));
        }

        [Test]
        public void MirkwoodBatsCountTokensOnly()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Mirkwood Bats"));
            game.Resolve(0, Sorcery("Create two Food tokens."), "G");
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 2 2"));
            Effects(game).Sacrifice(new[] { game.Put(0, Artifact("Ring")).InstanceId, game.Named(0, "Food")[0].InstanceId });
            Finish(game);
            Assert.That(Lost(game), Is.EqualTo("0 3 3"));
        }

        [Test]
        public void MatzalantliCountsPermanentTypes()
        {
            var game = new TestGame(2).Main();
            var door = game.Put(0, Two("Matzalantli, the Great Door"));
            game.GiveMana(0, "CCCC");
            foreach (var card in new[] { Forest, MockDecks.Card("Golem", "{1}", "Artifact Creature \u2014 Golem", "", 1, 1), Instant("You gain 1 life."), Sorcery("You gain 1 life.") }) game.Put(0, card, ZoneType.Graveyard);
            Assert.That(CanUse(game, door, "Transform"), Is.False, "A land, an artifact and a creature.");
            game.Put(0, Enchantment("You have hexproof."), ZoneType.Graveyard);
            Assert.That(CanUse(game, door, "Transform"), Is.True);
            game.Use(0, door, "Transform");
            Finish(game);
            door.IsTapped = false;
            Assert.That((door.Name, GetMana(game, door, "{U}{U}{U}")), Is.EqualTo(("The Core", "UUU")));
        }

        [Test]
        public void CrownOfGondorIsCheapForTheMonarch()
        {
            var game = new TestGame(2).Main();
            var (crown, bear) = (game.Put(0, Real("Crown of Gondor")), game.Put(0, Bear));
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, crown, "Equip"), Is.False);
            game.Resolve(0, Legend("Eowyn"), "G");
            Finish(game);
            Assert.That((game.State.MonarchId == 0, CanUse(game, crown, "Equip")), Is.EqualTo((true, true)));
            Spend(game, crown, "Equip", "", On(bear));
            Assert.That(Stats(bear), Is.EqualTo((4, 4)));
            // There is a monarch already.
            Effects(game).BecomeMonarch(1);
            game.Resolve(0, Legend("Faramir"), "G");
            Finish(game);
            Assert.That(game.State.MonarchId == 1, Is.True);
        }

        [Test]
        public void CaptainNghathrodTakesWhatWasMilledThisTurn()
        {
            var game = new TestGame(3).Main();
            var captain = game.Put(0, Real("Captain N'ghathrod"));
            var old = game.Put(1, Named("Old", 9, 9), ZoneType.Graveyard);
            var milled = new[] { Named("New", 5, 5), Artifact("Ring"), Forest }.Select(c => game.PutOnTop(1, c)).ToList();
            var discarded = game.Put(1, Named("Hand", 7, 7), ZoneType.Hand);
            Effects(game).Discard(1, new[] { discarded.InstanceId });
            Strike(game, captain, 1);
            Finish(game);
            Assert.That(milled.All(c => c.Zone == ZoneType.Graveyard), Is.True);
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.Notice();
            var targets = game.Options;
            Finish(game, "New");
            Assert.That(string.Join(", ", targets), Does.Contain("New").And.Contain("Ring").And.Not.Contain("Old").And.Not.Contain("Hand").And.Not.Contain("Forest"));
            Assert.That((milled[0].Zone, milled[0].ControllerId, old.Zone), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Graveyard)));
        }

        [Test]
        public void ShadowgrangeArchfiendTakesTheStrongest()
        {
            var game = new TestGame(3).Main();
            var cards = new[] { game.Put(1, Named("Big", 5, 1)), game.Put(1, Named("Small", 1, 9)), game.Put(2, Named("One", 3, 3)), game.Put(2, Named("Two", 3, 1)), game.Put(0, Named("Own", 7, 7)) };
            game.Resolve(0, Real("Shadowgrange Archfiend"), "CCCCCCB");
            Finish(game, "Two");
            Assert.That(string.Join(" ", cards.Where(c => c.Zone == ZoneType.Graveyard).Select(c => c.Name)), Is.EqualTo("Big Two"));
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        /// <summary>With yourself as the target the dead Augur counts too.</summary>
        [TestCase(0, 2)]
        [TestCase(1, 3)]
        public void CorpseAugurCountsAGraveyard(int target, int cards)
        {
            var game = new TestGame(2).Main();
            var augur = game.Put(0, Real("Corpse Augur"));
            game.Put(0, Bear, ZoneType.Graveyard);
            for (var i = 0; i < 3; i++) game.Put(1, Bear, ZoneType.Graveyard);
            game.Put(1, Forest, ZoneType.Graveyard);
            Assert.That(Drawn(game, 0, () =>
            {
                Effects(game).Destroy(new[] { augur.InstanceId });
                Finish(game, game.Player(target).Name);
            }), Is.EqualTo(cards));
            Assert.That(Lost(game), Is.EqualTo(cards + " 0"));
        }

        [Test]
        public void SmallAndLargeCreaturesAsTargets()
        {
            var game = new TestGame(2).Main();
            var cards = new[] { (4, 1), (1, 4), (3, 3), (2, 3), (3, 2), (0, 5), (6, 0) }.Select(s => game.Put(1, Named($"{s.Item1}/{s.Item2 + (s.Item2 == 0 ? 1 : 0)}", s.Item1, s.Item2 + (s.Item2 == 0 ? 1 : 0)))).ToArray();
            string Targets(CardDefinition spell)
            {
                var card = game.Put(0, spell, ZoneType.Hand);
                return string.Join(" ", cards.Where(c => Targeting.GetError(card.Face.Behavior.Spell.Modes[0].Targets[0], On(c), new EffectContext(game.State, card, 0)) == null).Select(c => c.Name));
            }
            Assert.That((Targets(Real("Repel Calamity")), Targets(Real("Cut Down"))), Is.EqualTo(("4/1 1/4 0/5 6/1", "4/1 1/4 2/3 3/2 0/5")));
        }

        [Test]
        public void JoinedResearchersPrepareWhenAnOpponentHasMoreCards()
        {
            foreach (var cards in new[] { 2, 3 })
            {
                var game = new TestGame(3).Main();
                var joined = game.Put(0, Two("Joined Researchers"));
                for (var i = 0; i < 3; i++) FillHand(game, i, i == 2 ? cards : 2);
                GoTo(game, TurnStep.EndStep, 0);
                Finish(game);
                Assert.That(FindPrepared(game, joined) != null, Is.EqualTo(cards == 3));
            }
        }

        [Test]
        public void OneRingToRuleThemAllMillsByTheBearersPower()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Named("Frodo", 3, 3));
            var saga = game.Put(0, Real("One Ring to Rule Them All"), ZoneType.Hand);
            Assert.That(Drawn(game, 1, () =>
            {
                Play(game, 0, saga, "CCBB");
                Finish(game);
            }), Is.EqualTo(3));
            var legend = game.Put(1, Legend("Aragorn"));
            var bear = game.Put(1, Bear);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That((legend.Zone, bear.Zone, game.Named(0, "Frodo").Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 1)), "The bearer is legendary.");
            for (var i = 0; i < 3; i++) game.Put(1, Bear, ZoneType.Graveyard);
            var creatures = game.Player(1).Graveyard.Count(c => c.Face.IsCreature);
            var life = game.Player(1).Life;
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Assert.That(life - game.Player(1).Life, Is.EqualTo(creatures));
        }

        [Test]
        public void PollywogProdigyComparesManaValueWithPower()
        {
            var game = new TestGame(2).Main();
            var frog = game.Put(0, Real("Pollywog Prodigy"));
            Effects(game).AddCounters(frog.InstanceId, CounterType.PlusOnePlusOne, 1);
            int Draws(CardDefinition spell, string mana, int player = 1) => Drawn(game, 0, () => { Play(game, player, spell, mana); Finish(game); });
            Assert.That((Draws(Instant("Scry 1.", "{1}"), "C"), Draws(Instant("Scry 1.", "{2}"), "CC"), Draws(WithFlash("Relic"), "G"), Draws(Instant("Scry 1.", "{0}"), "", 0)), Is.EqualTo((1, 0, 1, 0)));
        }

        [Test]
        public void SisayFindsLegendsSmallerThanHerPower()
        {
            var game = new TestGame(2).Main();
            var sisay = game.Put(0, Real("Sisay, Weatherlight Captain"));
            sisay.SummoningSickness = false;
            game.Put(0, MockDecks.Card("Friend", "{W}{U}", "Legendary Creature \u2014 Human", "", 1, 1));
            game.Put(0, MockDecks.Card("Friend Two", "{U}{B}", "Legendary Enchantment"));
            Assert.That(Stats(sisay), Is.EqualTo((5, 5)));
            EmptyLibrary(game, 0);
            foreach (var card in new[] { Costing("Four", 4, "Legendary Artifact"), Costing("Five", 5, "Legendary Creature \u2014 Elf"), Costing("Plain", 1, "Artifact"), MockDecks.Card("Saying", "{1}", "Legendary Sorcery") }) game.PutOnTop(0, card);
            game.GiveMana(0, "WUBRG");
            game.Use(0, sisay, "Search");
            game.PassAround();
            Assert.That(string.Join(" ", game.Options.Where(o => new[] { "Four", "Five", "Plain", "Saying" }.Any(o.Contains))), Does.Contain("Four").And.Not.Contain("Five").And.Not.Contain("Plain").And.Not.Contain("Saying"));
            Finish(game, "Four");
            Assert.That(game.Named(0, "Four").Count, Is.EqualTo(1));
        }

        [Test]
        public void ArchivistOfGondorServesTheMonarch()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Archivist of Gondor"));
            var commander = game.Put(0, Legend("Boss"), ZoneType.Battlefield, isCommander: true);
            Strike(game, game.Put(0, Bear), 1);
            Finish(game);
            Assert.That(game.State.MonarchId, Is.Null);
            GoTo(game, TurnStep.PrecombatMain, 1);
            GoTo(game, TurnStep.PrecombatMain, 0);
            Strike(game, commander, 1);
            Finish(game);
            Assert.That(game.State.MonarchId == 0, Is.True);
            // One card for being the monarch, and one from the Archivist.
            Assert.That(Drawn(game, 0, () => GoTo(game, TurnStep.Upkeep, 1)), Is.EqualTo(2));
            Effects(game).BecomeMonarch(1);
            Assert.That(Drawn(game, 1, () => GoTo(game, TurnStep.Upkeep, 0)), Is.EqualTo(3), "Also the card of the turn.");
        }

        [TestCase("Sleep", "CCUU")]
        [TestCase("Kiora Bests the Sea God", null)]
        public void WhatIsTappedStaysTappedForATurn(string name, string mana)
        {
            var game = new TestGame(2).Main();
            var (bear, ring, land) = (game.Put(1, Bear), game.Put(1, Artifact("Ring")), game.Put(1, Forest));
            if (mana != null)
            {
                Play(game, 0, Real(name), mana, At(1));
                Finish(game);
            }
            else GoToChapter(game, game.Resolve(0, Real(name), "CCCCCUU"), 2);
            var hasMore = mana == null;
            Assert.That((bear.IsTapped, ring.IsTapped, land.IsTapped), Is.EqualTo((true, hasMore, false)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.IsTapped, ring.IsTapped), Is.EqualTo((true, hasMore)));
            GoTo(game, TurnStep.PrecombatMain, 0);
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That((bear.IsTapped, ring.IsTapped), Is.EqualTo((false, false)));
        }
        [Test]
        public void CavernHoardDragonCountsTheRichestOpponent()
        {
            var game = new TestGame(3).Main();
            var dragon = game.Put(0, Real("Cavern-Hoard Dragon"), ZoneType.Hand);
            for (var i = 0; i < 3; i++) game.Put(1, Artifact("Ring"));
            for (var i = 0; i < 2; i++) game.Put(2, Artifact("Ring"));
            for (var i = 0; i < 6; i++) game.Put(0, Artifact("Ring"));
            game.GiveMana(0, "CCCR");
            Assert.That(CanCast(game, dragon), Is.False);
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, dragon), Is.False);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, dragon.InstanceId));
            Finish(game);
            Assert.That((dragon.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            Strike(game, dragon, 2);
            Finish(game);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(2));
        }

        [Test]
        public void UnstoppableSlasherComesBackOnce()
        {
            var game = new TestGame(2).Main();
            var slasher = game.Put(0, Real("Unstoppable Slasher"));
            Effects(game).ChangeLife(1, -5);
            Strike(game, slasher, 1);
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(16), "35 less 2 is 33, and half of it 17.");
            Kill(game, slasher);
            Assert.That((slasher.Zone, slasher.IsTapped, slasher.GetCounters("stun")), Is.EqualTo((ZoneType.Battlefield, true, 2)));
            Kill(game, slasher);
            Assert.That(slasher.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        /// <summary>Counters bring the toughness down to 0. Whatever else kills a creature leaves it as it is.</summary>
        [Test]
        public void MassacreGirlDrawsForWitheredCreatures()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Massacre Girl, Known Killer"));
            var (small, large, own, attacker) = (game.Put(1, Named("Small", 0, 2)), game.Put(1, Named("Large", 0, 5)), game.Put(0, Named("Own", 1, 1)), game.Put(0, Named("Biter", 2, 9)));
            int Draws(System.Action act) => Drawn(game, 0, act);
            Assert.That(Draws(() => { game.Fight(attacker, At(1), small); game.AdvanceTo(TurnStep.EndOfCombat); Finish(game); }), Is.EqualTo(1));
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(Draws(() => Kill(game, large, own)), Is.EqualTo(0));
            var last = game.Put(1, Named("Last", 1, 1));
            Assert.That(Draws(() => { game.Resolve(0, Instant("Target creature gets -1/-1 until end of turn."), "G", On(last)); Finish(game); }), Is.EqualTo(1));
        }

        [TestCase("Grab the Prize")]
        [TestCase("Moria Scavenger")]
        public void WhatIsDiscardedAsACostCounts(string name)
        {
            foreach (var isCreature in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                EmptyHand(game, 0);
                var card = game.Put(0, isCreature ? Bear : Forest, ZoneType.Hand);
                var isSpell = name == "Grab the Prize";
                if (isSpell)
                {
                    Play(game, 0, game.Put(0, Real(name), ZoneType.Hand), "CR");
                    Finish(game);
                }
                else Spend(game, game.Put(0, Real(name)), "Discard a card", "");
                Assert.That((card.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, isSpell ? 2 : 1)));
                Assert.That((Lost(game), Tokens(game, 0)), Is.EqualTo((isSpell && isCreature ? "0 2 2" : "0 0 0", !isSpell && isCreature ? 1 : 0)));
            }
        }

        [Test]
        public void TurbulentLandsCountTheLandsOfAllOpponents()
        {
            foreach (var (first, second, isTapped) in new[] { (4, 3, true), (4, 4, false), (0, 8, false) })
            {
                var game = new TestGame(3).Main();
                for (var i = 0; i < 9; i++) game.Put(0, Forest);
                for (var i = 0; i < first; i++) game.Put(1, Forest);
                for (var i = 0; i < second; i++) game.Put(2, Forest);
                var springs = game.Put(0, Real("Turbulent Springs"), ZoneType.Hand);
                PlayLand(game, springs);
                Assert.That(springs.IsTapped, Is.EqualTo(isTapped));
            }
        }

        /// <summary>The creature deals the damage, also for the player who has goaded it.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void VengefulAncestorHurtsWhoeverAttacksWithAGoadedCreature(bool isLinked)
        {
            var game = new TestGame(3).Main();
            var (bear, other) = (game.Put(1, MockDecks.Creature("Linked", "{G}", "Bear", 2, 2, "Lifelink")), game.Put(1, Bear));
            game.Resolve(0, Real("Vengeful Ancestor"), "CCRR");
            Finish(game, isLinked ? "Linked" : "Bear");
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((bear, At(2)), (other, At(2)));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(isLinked ? 40 : 39));
        }

        [Test]
        public void OverlordOfTheBalemurkLeavesAvatars()
        {
            var game = new TestGame(2).Main();
            foreach (var card in new[] { Named("Chosen", 3, 3, "Avatar"), Bear, Walker("Jace"), Instant("You gain 1 life."), Forest }) game.Put(0, card, ZoneType.Graveyard);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Forest);
            Play(game, 0, game.Put(0, Real("Overlord of the Balemurk"), ZoneType.Hand), "CCCBB", "Normally");
            while (game.State.PendingChoice == null) game.PassAround();
            Assert.That(string.Join(", ", game.Options), Is.EqualTo("Choose Bear, Choose Jace, Nothing more"));
            Finish(game, "Jace");
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Jace"), Is.EqualTo(1));
        }

        [Test]
        public void SemblanceAnvilMakesTheSameTypeCheaper()
        {
            var game = new TestGame(2).Main();
            EmptyHand(game, 0);
            game.Put(0, MockDecks.Card("Golem", "{1}", "Artifact Creature \u2014 Golem", "", 1, 1), ZoneType.Hand);
            game.Resolve(0, Real("Semblance Anvil"), "CCC");
            Finish(game, "Golem", "Yes");
            Assert.That(game.State.Cards.Count(c => c.Name == "Golem" && c.Zone == ZoneType.Exile), Is.EqualTo(1));
            string Price(CardDefinition card) => Generic(game, game.Put(0, card, ZoneType.Hand)).ToString();
            Assert.That(Price(Artifact("Ring", 5)) + Price(Costing("Beast", 5)) + Price(MockDecks.Card("Charm", "{5}", "Enchantment")) + Price(Sorcery("You gain 1 life.", "{5}")), Is.EqualTo("3355"));
        }

        /// <summary>Also for the last counter, and not on the battlefield.</summary>
        [Test]
        public void WatcherOfHoursSurveilsWhileItIsSuspended()
        {
            var game = new TestGame(2).Main();
            var watcher = game.Put(0, Real("Watcher of Hours"), ZoneType.Hand);
            game.GiveMana(0, "CU");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Single(a => a.CardId == watcher.InstanceId));
            Finish(game);
            Assert.That((watcher.Zone, watcher.GetCounters("time")), Is.EqualTo((ZoneType.Exile, 6)));
            int Surveils() => Asked(game).Count(p => p.StartsWith("Watcher of Hours") && p.Contains("urveil"));
            for (var i = 1; i <= 6; i++)
            {
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
                Assert.That(Surveils(), Is.EqualTo(i));
            }
            Assert.That(watcher.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheRedTerrorCountsRedSources()
        {
            var game = new TestGame(3).Main();
            var terror = game.Put(0, Real("The Red Terror"));
            var (red, green, theirs) = (game.Put(0, MockDecks.Creature("Imp", "{R}", "Imp", 2, 2)), game.Put(0, Bear), game.Put(1, MockDecks.Creature("Imp", "{R}", "Imp", 2, 2)));
            void Burn(CardInstance source, params GameTarget[] targets) => Effects(game).DealDamage(source.InstanceId, targets, 1);
            Burn(red, At(1), At(2), On(terror));
            Finish(game);
            Assert.That(Counters(terror), Is.EqualTo(1), "Once for all of it.");
            Burn(green, At(1));
            Burn(theirs, At(0));
            Finish(game);
            Assert.That(Counters(terror), Is.EqualTo(1));
            Burn(terror, At(1));
            Finish(game);
            Assert.That(Counters(terror), Is.EqualTo(2));
        }

        [Test]
        public void SilverfurPartisanWatchesWolvesAndWerewolves()
        {
            var game = new TestGame(2).Main();
            var partisan = game.Put(0, Real("Silverfur Partisan"));
            var (werewolf, bear, theirs) = (game.Put(0, Named("Howler", 2, 2, "Werewolf")), game.Put(0, Bear), game.Put(1, Named("Wolf", 2, 2, "Wolf")));
            var tapper = game.Put(0, Creature(1, 1, "{0}: Tap target creature."));
            foreach (var (player, target) in new[] { (0, partisan), (1, werewolf), (0, bear), (0, theirs) })
            {
                Play(game, player, Instant("Untap target creature.", "{0}"), "", On(target));
                Finish(game);
            }
            Spend(game, tapper, "Tap target", "", On(werewolf));
            Assert.That(Tokens(game, 0, "Wolf"), Is.EqualTo(2));
        }

        /// <summary>Volo is a Human Wizard himself. The spell that is cast does not count, and a changeling is everything.</summary>
        [Test]
        public void VoloCopiesNewKindsOfCreatures()
        {
            foreach (var (type, copies) in new[] { ("Elf", 1), ("Wizard Goblin", 0), ("Bear", 0), ("Squid", 0), ("Beast", 1) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Volo, Guide to Monsters"));
                game.Put(0, Bear);
                game.Put(0, Named("Kraken", 5, 5, "Squid"), ZoneType.Graveyard);
                game.Put(1, Named("Theirs", 2, 2, "Elf"));
                game.Put(0, Kindred("Elf"), ZoneType.Graveyard);
                Play(game, 0, Named("Newcomer", 1, 1, type), "G");
                Finish(game);
                Assert.That(game.Named(0, "Newcomer").Count, Is.EqualTo(1 + copies), type);
            }
        }

        [Test]
        public void MagmaticGalleonCountsWhatIsTooMuch()
        {
            foreach (var (toughness, treasures) in new[] { (4, 1), (5, 0) })
            {
                var game = new TestGame(2).Main();
                var foe = game.Put(1, Named("Foe", 0, toughness));
                game.Resolve(0, Real("Magmatic Galleon"), "CCCRR", new GameTarget[0]);
                Finish(game, "Foe");
                Assert.That((foe.Zone, Tokens(game, 0, "Treasure")), Is.EqualTo((ZoneType.Graveyard, treasures)));
                // Damage in combat does not count.
                var (bear, small) = (game.Put(0, Named("Giant", 9, 9)), game.Put(1, Named("Small", 1, 1)));
                game.Fight(bear, At(1), small);
                game.AdvanceTo(TurnStep.EndOfCombat);
                Finish(game);
                Assert.That((small.Zone, Tokens(game, 0, "Treasure")), Is.EqualTo((ZoneType.Graveyard, treasures)));
            }
        }

        [Test]
        public void LokiMakesCopiesUntilTheEndOfTheTurn()
        {
            var game = new TestGame(2).Main();
            var loki = game.Put(0, Real("Loki, Lord of Misrule"));
            loki.SummoningSickness = false;
            var (hero, bear, theirs) = (game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature \u2014 Human", "Trample", 6, 6)), game.Put(0, Bear), game.Put(1, Bear));
            Spend(game, loki, "Choose target creature", "U", On(hero));
            Assert.That((bear.Name, Stats(bear), bear.Effective.HasType("Legendary"), loki.Name, hero.Effective.HasType("Legendary"), theirs.Name), Is.EqualTo(("Hero", (6, 6), false, "Hero", true, "Bear")));
            EndTurn(game);
            Assert.That((bear.Name, loki.Name), Is.EqualTo(("Bear", "Loki, Lord of Misrule")));
        }

        /// <summary>A creature that has died still counts for whom it attacked, and one that is only out of combat does not.</summary>
        [Test]
        public void MangaraRemembersWhomDeadCreaturesAttacked()
        {
            foreach (var how in new[] { "stay", "die", "leave combat", "other player", "battle" })
            {
                var game = new TestGame(3).Main(1);
                game.Put(0, Real("Mangara, the Diplomat"));
                var walker = game.Put(0, Walker("Jace"));
                var (first, second) = (game.Put(1, Bear), game.Put(1, Bear));
                Assert.That(Drawn(game, 0, () =>
                {
                    game.Attack((first, how == "other player" ? At(2) : how == "battle" ? On(Siege(game, 0, 2)) : At(0)), (second, On(walker)));
                    if (how == "die") Kill(game, first, second);
                    if (how == "leave combat") Effects(game).RemoveFromCombat(first.InstanceId);
                    Finish(game);
                }), Is.EqualTo(how == "stay" || how == "die" ? 1 : 0), how);
            }
        }

        /// <summary>The defending player of a planeswalker is its controller, and that of a battle its protector (508.5).</summary>
        [TestCase("player")]
        [TestCase("walker")]
        [TestCase("battle")]
        public void NightkinAmbusherLooksAtTheDefendingPlayer(string kind)
        {
            foreach (var isRadiated in new[] { true, false })
            {
                var game = new TestGame(3).Main();
                var ambusher = game.Put(0, Real("Nightkin Ambusher"));
                var target = kind == "player" ? At(1) : kind == "walker" ? On(game.Put(1, Walker("Jace"))) : On(Siege(game, 2, 1));
                var bear = game.Put(1, Bear);
                Effects(game).AddPlayerCounters(isRadiated ? 1 : 2, "rad", 1);
                game.Attack((ambusher, target));
                game.AdvanceTo(TurnStep.DeclareBlockers);
                Assert.That(game.State.Decision == DecisionType.DeclareBlockers && CanBlock(game, bear, ambusher), Is.EqualTo(!isRadiated));
            }
        }

        [Test]
        public void WelcomeTheDeadCountsCardsFromHandAndLibrary()
        {
            var game = new TestGame(2).Main();
            FillHand(game, 0, 3);
            Effects(game).Discard(0, new[] { game.Player(0).Hand[0].InstanceId });
            Effects(game).Mill(game.Player(0).Library.Take(2).Select(c => c.InstanceId).ToList());
            Kill(game, game.Put(0, Bear));
            Effects(game).Mill(game.Player(1).Library.Take(4).Select(c => c.InstanceId).ToList());
            Play(game, 0, Real("Welcome the Dead"), "CCCB");
            Finish(game);
            Assert.That((Tokens(game, 0), game.Player(0).Battlefield.Where(c => c.IsToken).All(c => c.IsTapped), game.Player(0).Life), Is.EqualTo((4, true, 38)));
        }

        [Test]
        public void LaviniaHelpsInTheTurnOfOthers()
        {
            var game = new TestGame(3).Main();
            var lavinia = game.Put(0, Real("Lavinia, Foil to Conspiracy"));
            lavinia.SummoningSickness = false;
            CastFreely(game, 0);
            Finish(game);
            Assert.That((Tokens(game, 0, "Clue"), ManaOffered(game, lavinia)), Is.EqualTo((0, "")));
            CastFreely(game, 0);
            CastFreely(game, 0);
            Finish(game);
            Assert.That(Tokens(game, 0, "Clue"), Is.EqualTo(1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(ManaOffered(game, lavinia), Is.EqualTo("{C}{C}"));
        }

        [Test]
        public void KozileksUnsealingRewardsLargeCreatures()
        {
            foreach (var (cost, spawn, cards) in new[] { (3, 0, 0), (4, 2, 0), (6, 2, 0), (7, 0, 3) })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Kozilek's Unsealing"));
                Assert.That(Drawn(game, 0, () =>
                {
                    Play(game, 0, Costing("Beast", cost), new string('C', cost));
                    Finish(game);
                    Play(game, 0, Artifact("Ring", cost), new string('C', cost));
                    Finish(game);
                }), Is.EqualTo(cards));
                Assert.That(Tokens(game, 0), Is.EqualTo(spawn));
            }
        }

        [Test]
        public void TransitMageFindsTwoSizesOfArtifacts()
        {
            var game = new TestGame(2).Main();
            EmptyLibrary(game, 0);
            for (var i = 3; i <= 6; i++) game.PutOnTop(0, Artifact("Ring" + i, i));
            game.PutOnTop(0, Costing("Beast4", 4));
            game.Resolve(0, Real("Transit Mage"), "CCU");
            game.PassAround();
            if (game.State.PendingChoice != null && !game.Options.Any(o => o.Contains("Ring"))) game.Choose(0);
            Assert.That(string.Join(" ", game.Options), Does.Contain("Ring4").And.Contain("Ring5").And.Not.Contain("Ring3").And.Not.Contain("Ring6").And.Not.Contain("Beast4"));
            Finish(game, "Ring5");
            Assert.That(game.Player(0).Hand.Count(c => c.Name == "Ring5"), Is.EqualTo(1));
        }

        [TestCase(4, 6)]
        [TestCase(10, 0)]
        public void HitTheMotherLodePaysTheDifference(int cost, int treasures)
        {
            var game = new TestGame(2).Main();
            game.PutOnTop(0, Costing("Find", cost));
            game.PutOnTop(0, Costing("Huge", 11));
            game.PutOnTop(0, Forest);
            Play(game, 0, Real("Hit the Mother Lode"), "CCCCRRR");
            Finish(game, "Cast");
            Assert.That((game.Named(0, "Find").Count, Tokens(game, 0, "Treasure"), game.Named(0, "Treasure").All(c => c.IsTapped)), Is.EqualTo((1, treasures, true)));
        }

        [Test]
        public void KodamaLooksAtModifiedCreatures()
        {
            foreach (var kind in new[] { "nothing", "counter", "equipment", "own aura", "their aura" })
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Kodama of the West Tree"));
                var bear = game.Put(0, Named("Runner", 2, 2));
                if (kind == "counter") Effects(game).AddCounters(bear.InstanceId, "shield", 1);
                if (kind == "equipment") Equip(game, 0, MockDecks.Card("Club", "{1}", "Artifact \u2014 Equipment", "Equip {1}"), bear);
                if (kind.EndsWith("aura")) Effects(game).Attach(game.Put(kind == "own aura" ? 0 : 1, Aura("Enchant creature")).InstanceId, bear.InstanceId);
                var isModified = kind != "nothing" && kind != "their aura";
                Assert.That(bear.HasKeyword(Keyword.Trample), Is.EqualTo(isModified), kind);
                var lands = game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land"));
                Strike(game, bear, 1);
                Finish(game);
                Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Land")) - lands, Is.EqualTo(isModified ? 1 : 0), kind);
            }
        }

        [Test]
        public void ClaimJumperCatchesUpWithPlains()
        {
            foreach (var (lands, found) in new[] { (0, 0), (1, 1), (2, 2), (5, 2) })
            {
                var game = new TestGame(3).Main();
                for (var i = 0; i < lands; i++) game.Put(2, Forest);
                for (var i = 0; i < 4; i++) game.PutOnTop(0, MockDecks.BasicLand('W'));
                game.Resolve(0, Real("Claim Jumper"), "CCW");
                Finish(game, "Plains", "Yes");
                Assert.That(game.Player(0).Battlefield.Count(c => c.Effective.HasType("Plains") && c.IsTapped), Is.EqualTo(found));
            }
        }

        [Test]
        public void SummonYojimboCountsOpponentsWithStrongCreatures()
        {
            var game = new TestGame(4).Main();
            var saga = game.Resolve(0, Real("Summon: Yojimbo"), "CCCW");
            Finish(game);
            game.Put(1, Named("Strong", 4, 4));
            game.Put(1, Named("Stronger", 5, 4));
            game.Put(2, Named("Weak", 3, 9));
            game.Put(3, Named("Strong", 9, 1));
            game.Put(0, Named("Own", 9, 9));
            GoToChapter(game, saga, 4);
            Assert.That(Tokens(game, 0, "Treasure"), Is.EqualTo(2));
        }
        [Test]
        public void MarkovEnforcerFightsAndBleeds()
        {
            var game = new TestGame(2).Main();
            var (small, large) = (game.Put(1, Named("Small", 1, 3)), game.Put(1, Named("Large", 1, 12)));
            var enforcer = game.Resolve(0, Real("Markov Enforcer"), "CCCCRR");
            Finish(game, "Large");
            Assert.That((large.DamageMarked, Tokens(game, 0, "Blood")), Is.EqualTo((6, 0)));
            game.Resolve(0, Named("Bat", 1, 1, "Vampire"), "G");
            Finish(game, "Small");
            Assert.That((small.Zone, enforcer.DamageMarked, Tokens(game, 0, "Blood")), Is.EqualTo((ZoneType.Graveyard, 2, 1)), "The Enforcer fights, not the other Vampire.");
            var other = game.Put(1, Named("Other", 1, 1));
            Kill(game, other);
            Assert.That(Tokens(game, 0, "Blood"), Is.EqualTo(1), "It was never hurt.");
            Kill(game, large);
            Assert.That(Tokens(game, 0, "Blood"), Is.EqualTo(2), "Whatever kills it.");
        }

        [Test]
        public void MarkovEnforcerForgetsWhomItHurtLastTurn()
        {
            var game = new TestGame(2).Main();
            var large = game.Put(1, Named("Large", 1, 12));
            game.Resolve(0, Real("Markov Enforcer"), "CCCCRR");
            Finish(game, "Large");
            EndTurn(game);
            Kill(game, large);
            Assert.That(Tokens(game, 0, "Blood"), Is.EqualTo(0));
        }

        [Test]
        public void TheNotaryHobbitsAreThree()
        {
            var game = new TestGame(2).Main();
            var hobbits = game.Resolve(0, Real("The Notary Hobbits"), "CCCGG");
            Finish(game);
            var all = game.Named(0, "The Notary Hobbits");
            Assert.That((all.Count, all.Count(c => c.IsToken), all.Count(c => c.Effective.HasType("Legendary")), hobbits.Zone), Is.EqualTo((3, 2, 1, ZoneType.Battlefield)));
            foreach (var one in all) one.SummoningSickness = false;
            Assert.That(ManaOffered(game, all.First(c => c.IsToken)), Is.EqualTo("{C}{C}{C}"));
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(all.First(c => c.IsToken)));
            Finish(game);
            Assert.That(game.Named(0, "The Notary Hobbits").Count, Is.EqualTo(4));
        }

        [Test]
        public void WitchKingBringerOfRuinTakesTheWeakest()
        {
            var game = new TestGame(3).Main();
            var king = game.Put(0, Real("Witch-king, Bringer of Ruin"));
            var (weak, strong, other) = (game.Put(1, Named("Weak", 1, 9)), game.Put(1, Named("Strong", 5, 1)), game.Put(2, Named("Other", 0, 1)));
            game.Attack((king, At(1)));
            Finish(game);
            Assert.That((weak.Zone, strong.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InventiveIterationFindsAnArtifactOrDraws(bool hasArtifact)
        {
            var game = new TestGame(3).Main();
            var saga = game.Put(0, Two("Inventive Iteration"));
            var card = game.Put(0, hasArtifact ? Artifact("Ring") : Bear, ZoneType.Graveyard);
            GoToChapter(game, saga, 1);
            Assert.That(Drawn(game, 0, () => GoToChapter(game, saga, 2)), Is.EqualTo(hasArtifact ? 0 : 1));
            Assert.That(card.Zone, Is.EqualTo(hasArtifact ? ZoneType.Hand : ZoneType.Graveyard));
            GoToChapter(game, saga, 3);
            Assert.That((saga.Name, saga.Zone), Is.EqualTo(("Living Breakthrough", ZoneType.Battlefield)));
            Play(game, 0, Artifact("Three", 3), "CCC");
            Finish(game);
            var (three, two, own) = (game.Put(1, Artifact("Three", 3), ZoneType.Hand), game.Put(1, Artifact("Two", 2), ZoneType.Hand), game.Put(0, Artifact("Three", 3), ZoneType.Hand));
            game.GiveMana(0, "CCC");
            Assert.That(CanCast(game, own), Is.True);
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CCC");
            game.AssertRejected(new CastSpell(1, three.InstanceId), "");
            game.Submit(new CastSpell(1, two.InstanceId));
            Finish(game);
            GoTo(game, TurnStep.PrecombatMain, 0);
            var instant = game.Put(1, Instant("You gain 1 life.", "{3}"), ZoneType.Hand);
            game.GiveMana(1, "CCC");
            HandOver(game, 1);
            game.Submit(new CastSpell(1, instant.InstanceId));
            Finish(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(41), "Only until the next turn of its controller.");
        }

        [Test]
        public void RavagerOfTheFellsHurtsAPlayerAndTheirCreature()
        {
            foreach (var isWalker in new[] { false, true })
            {
                var game = new TestGame(3).Main();
                var (first, second) = (game.Put(1, Named("First", 1, 5)), game.Put(2, Named("Second", 1, 5)));
                var walker = game.Put(1, Walker("Jace"));
                Effects(game).AddCounters(walker.InstanceId, "loyalty", 3);
                var loyalty = walker.GetCounters("loyalty");
                var wolf = game.Put(0, Two("Huntmaster of the Fells"));
                Effects(game).Transform(wolf.InstanceId);
                game.Notice();
                Assert.That(string.Join(" ", game.Options), Does.Contain("P1").And.Contain("P2").And.Contain("Jace").And.Not.Contain("P0"));
                game.Say(game.Options.Single(o => isWalker ? o.Contains("Jace") : o.Contains("P1") && !o.Contains("Jace")));
                Assert.That(string.Join(" ", game.Options), Does.Contain("First").And.Not.Contain("Second"));
                Finish(game, "First");
                Assert.That((wolf.Name, first.DamageMarked, second.DamageMarked, game.Player(1).Life, loyalty - walker.GetCounters("loyalty")),
                    Is.EqualTo(("Ravager of the Fells", 2, 0, isWalker ? 40 : 38, isWalker ? 2 : 0)));
            }
        }

        [Test]
        public void SweepersLeaveWhatIsHistoricOrLegendary()
        {
            foreach (var name in new[] { "Desynchronization", "Urza's Ruinous Blast" })
            {
                var game = new TestGame(2).Main();
                var cards = new[] { Bear, Artifact("Ring"), Legend("Boss"), MockDecks.Card("Tale", "{G}", "Enchantment \u2014 Saga", "I, II, III \u2014 You gain 1 life."), MockDecks.Card("Charm", "{G}", "Enchantment"), Forest, Walker("Jace") }
                    .Select((c, i) => game.Put(i % 2, c)).ToList();
                if (name == "Urza's Ruinous Blast") Assert.That(Affords(game, game.Put(1, Real(name), ZoneType.Hand)), Is.False);
                Play(game, 0, Real(name), "CCUU" + "W");
                Finish(game);
                Assert.That(string.Join(" ", cards.Where(c => c.Zone != ZoneType.Battlefield).Select(c => c.Name)), Is.EqualTo(name == "Desynchronization" ? "Bear Charm" : "Bear Ring Tale Charm"));
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AcererakStaysOnceTheTombIsDone(bool isDone)
        {
            var game = new TestGame(2).Main();
            if (isDone) game.Player(0).CompletedDungeons.Add("Tomb of Annihilation");
            else game.Player(0).CompletedDungeons.Add("Lost Mine of Phandelver");
            var lich = game.Resolve(0, Real("Acererak the Archlich"), "CCB");
            Finish(game);
            Assert.That(lich.Zone, Is.EqualTo(isDone ? ZoneType.Battlefield : ZoneType.Hand));
        }

        [Test]
        public void BrotherhoodHeadquartersHelpsAssassins()
        {
            var game = new TestGame(2).Main();
            var land = game.Put(0, Real("Brotherhood Headquarters"));
            var ability = "{1}: You gain 1 life.";
            var (assassin, bear) = (game.Put(0, MockDecks.Creature("Blade", "{G}", "Assassin", 1, 1, ability)), game.Put(0, MockDecks.Creature("Bear", "{G}", "Bear", 1, 1, ability)));
            GetMana(game, land, "{B}");
            Assert.That((CanUse(game, assassin, "You gain"), CanUse(game, bear, "You gain")), Is.EqualTo((true, false)));
        }

        /// <summary>Only creatures that have dealt combat damage to you this turn can be chosen, and each opponent has some of their own.</summary>
        [Test]
        public void WitchKingOfAngmarPunishesThoseWhoHurtYou()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Witch-king of Angmar"));
            var (first, second, idle, other) = (game.Put(1, Named("First", 1, 1)), game.Put(1, Named("Second", 2, 1)), game.Put(1, Named("Idle", 1, 1)), game.Put(2, Named("Other", 1, 1)));
            GoTo(game, TurnStep.PrecombatMain, 1);
            game.Attack((first, At(0)), (second, At(0)), (idle, At(2)));
            game.AdvanceTo(TurnStep.CombatDamage);
            while (game.State.PendingChoice == null) game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, string.Join(" ", game.Options)), Is.EqualTo((1, "Sacrifice First Sacrifice Second")));
            Finish(game, "Second");
            Assert.That((first.Zone, second.Zone, idle.Zone, other.Zone, game.Player(0).TimesTempted), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void KarnFetchesHisOwnArtifactsFromExile()
        {
            var game = new TestGame(2).Main();
            var karn = game.Put(0, Real("Karn, the Great Creator"));
            Effects(game).AddCounters(karn.InstanceId, "loyalty", 5);
            var (ring, bear, theirs) = (game.Put(0, Artifact("Ring"), ZoneType.Exile), game.Put(0, Bear, ZoneType.Exile), game.Put(1, Artifact("Club"), ZoneType.Exile));
            Spend(game, karn, "You may reveal", "", null, "Ring", "Yes");
            Assert.That((ring.Zone, bear.Zone, theirs.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Exile, ZoneType.Exile)));
        }

        [TestCase(0)]
        [TestCase(1)]
        public void TenuousTruceEndsWithAnAttackOnAPlaneswalker(int attacker)
        {
            foreach (var kind in new[] { "walker", "battle", "third" })
            {
                var game = new TestGame(3).Main();
                var truce = game.Resolve(0, Real("Tenuous Truce"), "CW", At(1));
                var target = kind == "third" ? At(2) : kind == "walker" ? On(game.Put(1 - attacker, Walker("Jace"))) : On(Siege(game, 2, 1 - attacker));
                var bear = game.Put(attacker, Bear);
                if (attacker == 1) GoTo(game, TurnStep.PrecombatMain, 1);
                game.Attack((bear, target));
                Finish(game);
                Assert.That(truce.Zone, Is.EqualTo(kind == "walker" ? ZoneType.Graveyard : ZoneType.Battlefield), kind);
            }
        }

        [Test]
        public void WyllsReversalAlsoTurnsAbilitiesAround()
        {
            var game = new TestGame(3).Main(1);
            var (pinger, plain) = (game.Put(1, Artifact("Wand")), game.Put(1, MockDecks.Card("Cup", "{1}", "Artifact", "{0}: You gain 1 life.")));
            pinger = game.Put(1, MockDecks.Card("Wand", "{1}", "Artifact", "{0}: Wand deals 1 damage to target player."));
            game.Use(1, plain, "You gain");
            var gain = game.State.Stack[^1];
            HandOver(game, 1);
            game.Use(1, pinger, "damage", At(0));
            var ping = game.State.Stack[^1];
            var reversal = game.Put(0, Real("Wyll's Reversal"), ZoneType.Hand);
            game.GiveMana(0, "CCR");
            HandOver(game, 0);
            game.AssertRejected(new CastSpell(0, reversal.InstanceId, targets: new[] { GameTarget.Ability(gain.Id) }), "");
            game.LoadDice(20, 3);
            game.Submit(new CastSpell(0, reversal.InstanceId, targets: new[] { GameTarget.Ability(ping.Id) }));
            Finish(game, "P1", "Yes");
            Assert.That(Lost(game), Is.EqualTo("0 0 0"), "One damage and one life for the same player.");
        }

        [Test]
        public void ElesheNornTaxesTheSourcesOfOpponents()
        {
            var game = new TestGame(3).Main();
            var norn = game.Put(0, Two("Elesh Norn"));
            var (own, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            void Burn(CardInstance source, GameTarget target)
            {
                Effects(game).DealDamage(source.InstanceId, target, 1);
                Finish(game, "No", "Don't");
            }
            Burn(theirs, At(0));
            Assert.That(Lost(game), Is.EqualTo("1 2 0"));
            Burn(theirs, On(norn));
            Assert.That(Lost(game), Is.EqualTo("1 4 0"));
            Burn(theirs, At(2));
            Burn(own, At(0));
            Burn(own, On(norn));
            Assert.That(Lost(game), Is.EqualTo("2 4 1"));
        }

        /// <summary>A card counts by who controlled it last, or by its owner in a hand, a library or a graveyard.</summary>
        [Test]
        public void ValgavothTakesWhatYouDidNotControl()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Valgavoth, Terror Eater"));
            var (theirs, stolen, card) = (game.Put(1, Named("Theirs", 1, 1)), game.Put(1, Named("Stolen", 1, 1)), game.Put(1, Forest, ZoneType.Hand));
            var (own, lent) = (game.Put(0, Named("Own", 1, 1)), game.Put(0, Named("Lent", 1, 1)));
            Take(game, 0, stolen);
            Take(game, 1, lent);
            var top = game.PutOnTop(1, Forest);
            Kill(game, theirs, stolen, own, lent);
            Effects(game).Discard(1, new[] { card.InstanceId });
            Effects(game).Mill(new[] { top.InstanceId });
            var spell = Play(game, 1, Instant("You gain 1 life."), "G");
            Finish(game);
            Assert.That((theirs.Zone, stolen.Zone, own.Zone, lent.Zone, card.Zone, top.Zone, spell.Zone),
                Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile, ZoneType.Exile)));
            var life = game.Player(0).Life;
            game.Submit(new PlayLand(0, card.InstanceId));
            var again = LegalActionGenerator.GetPlays(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spell.InstanceId);
            game.Submit(again);
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(life - 1 + 1));
            GoTo(game, TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).Battlefield.Contains(card), Is.True);
        }

        [Test]
        public void GenesisOfTheDaleksMayDestroyTheDaleks()
        {
            var game = new TestGame(3).Main();
            var saga = game.Put(0, Real("Genesis of the Daleks"));
            GoToChapter(game, saga, 3);
            var daleks = game.Named(0, "Dalek");
            Effects(game).AddCounters(daleks[0].InstanceId, CounterType.PlusOnePlusOne, 4);
            var expected = daleks.Sum(d => d.Power);
            var bear = game.Put(1, Bear);
            GoToChapter(game, saga, 4, "P1", "Destroy all Dalek");
            Assert.That((game.Named(0, "Dalek").Count, bear.Zone, Lost(game)), Is.EqualTo((0, ZoneType.Battlefield, $"0 {expected} {expected}")));
        }

        [Test]
        public void ImodaneIgnoresSeveralTargetsAndPermanents()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("Imodane, the Pyrohammer"));
            var (giant, other) = (game.Put(1, Named("Giant", 9, 99)), game.Put(1, Named("Other", 9, 99)));
            void Burn(string text, params GameTarget[] targets) { Play(game, 0, Sorcery(text, "{0}"), "", targets); Finish(game); }
            Burn("~ deals 3 damage to target creature.", On(giant));
            Assert.That(Lost(game), Is.EqualTo("0 3 3"));
            Burn("~ deals 2 damage to each of two target creatures.", On(giant), On(other));
            Assert.That(Lost(game), Is.EqualTo("0 3 3"));
            var pinger = game.Put(0, Creature(1, 1, "{0}: ~ deals 1 damage to target creature."));
            Spend(game, pinger, "damage", "", On(giant));
            Assert.That(Lost(game), Is.EqualTo("0 3 3"));
            Burn("~ deals 1 damage to each creature.");
            Assert.That(Lost(game), Is.EqualTo("0 3 3"));
        }

        [Test]
        public void NeerdivLikesTheGraveyard()
        {
            var game = new TestGame(2).Main();
            var diver = game.Put(0, Real("Neerdiv, Devious Diver"));
            var recall = game.Put(0, Sorcery("You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
            var ghost = game.Put(0, Creature(1, 1, "{G}, Exile this card from your graveyard: You gain 1 life."), ZoneType.Graveyard);
            var body = game.Put(0, Creature(1, 1, "{G}: You gain 1 life."));
            Assert.That(Drawn(game, 0, () => { game.GiveMana(0, "G"); game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == recall.InstanceId)); Finish(game); }), Is.EqualTo(1));
            Assert.That(Drawn(game, 0, () => Spend(game, ghost, "You gain", "G")), Is.EqualTo(1));
            Assert.That(Drawn(game, 0, () => Spend(game, body, "You gain", "G")), Is.EqualTo(0));
            Assert.That((Counters(diver), game.Player(0).Life), Is.EqualTo((2, 43)));
        }

        [TestCase("hand", 0)]
        [TestCase("exile", 2)]
        [TestCase("graveyard", 2)]
        [TestCase("spell", 2)]
        public void SpiderMan2099CountsLandsAndSpellsFromElsewhere(string from, int damage)
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Spider-Man 2099"));
            var land = from == "exile" ? game.PutOnTop(0, Forest) : game.Put(0, Forest, from == "graveyard" ? ZoneType.Graveyard : ZoneType.Hand);
            if (from == "graveyard") game.Put(0, Enchantment("You may play lands from your graveyard."));
            if (from == "exile") game.Resolve(0, Sorcery("Exile the top card of your library. You may play that card this turn."), "G");
            Finish(game);
            if (from != "spell") PlayLand(game, land);
            else
            {
                var recall = game.Put(0, Sorcery("You gain 1 life.\nFlashback {G}"), ZoneType.Graveyard);
                game.GiveMana(0, "G");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == recall.InstanceId));
                Finish(game);
            }
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game, "P1");
            Assert.That(40 - game.Player(1).Life, Is.EqualTo(damage));
        }

        [Test]
        public void SpiderMan2099ComesLate()
        {
            var game = new TestGame(2).Main();
            var spider = game.Put(0, Real("Spider-Man 2099"), ZoneType.Hand);
            for (var turn = 1; turn <= 4; turn++)
            {
                game.GiveMana(0, "UR");
                Assert.That(CanCast(game, spider), Is.EqualTo(turn == 4), "Turn " + turn);
                GoTo(game, TurnStep.PrecombatMain, 1);
                GoTo(game, TurnStep.PrecombatMain, 0);
            }
        }

        [Test]
        public void AgathasSoulCauldronLendsAbilities()
        {
            foreach (var isCreature in new[] { true, false })
            {
                var game = new TestGame(2).Main();
                var cauldron = game.Put(0, Real("Agatha's Soul Cauldron"));
                var (bear, plain) = (game.Put(0, Bear), game.Put(0, Named("Plain", 1, 1)));
                var card = game.Put(1, isCreature ? Creature(1, 1, "{U}: You gain 5 life.") : MockDecks.Card("Stone", "{1}", "Artifact", "{U}: You gain 5 life."), ZoneType.Graveyard);
                Spend(game, cauldron, "Exile target card", "", On(card), "Bear");
                Assert.That((card.Zone, Counters(bear)), Is.EqualTo((ZoneType.Exile, isCreature ? 1 : 0)));
                game.GiveMana(0, "R");
                Assert.That((CanUse(game, bear, "You gain 5"), CanUse(game, plain, "You gain 5")), Is.EqualTo((isCreature, false)));
            }
        }

        [Test]
        public void CompanionsLookAtTheWholeDeck()
        {
            CardDefinition In(CardDefinition card, string colors)
            {
                card.ColorIdentity = colors.Select(c => c.ToString()).ToArray();
                return card;
            }
            string Problem(string companion, string colors, params CardDefinition[] deck) => Companions.FindProblem(In(Real(companion), colors), new[] { In(Costing("Boss", 2), "WUBRG") }, deck);
            Assert.That(Problem("Jegantha, the Wellspring", "RG", Costing("Fine", 3), MockDecks.Card("Mixed", "{W}{U}", "Instant")), Is.Null);
            Assert.That(Problem("Jegantha, the Wellspring", "RG", MockDecks.Card("Double", "{1}{W}{W}", "Instant"), MockDecks.Card("Mixed", "{W}{U}", "Instant")), Does.Contain("Double").And.Not.Contain("Mixed"));
            Assert.That(Problem("Yorion, Sky Nomad", "WU", Enumerable.Repeat(Bear, 99).ToArray()), Is.Not.Null);
        }
        // ------------------------------------------------------------ Counters that are put somewhere together

        /// <summary>How many damage All Will Be One of the first player deals, trigger by trigger.</summary>
        private static string PutCounters(System.Action<TestGame, CardInstance> act, System.Action<TestGame, CardInstance> prepare = null)
        {
            var game = new TestGame(2).Main();
            var bear = game.Put(0, Named("Bear", 9, 9, "Bear"));
            prepare?.Invoke(game, bear);
            game.Put(0, Real("All Will Be One"));
            act(game, bear);
            Finish(game, "P1", "Bear", "P0");
            return string.Join(" ", game.Engine.Log.Select(l => System.Text.RegularExpressions.Regex.Match(l.ToString(), "^All Will Be One deals ([0-9]+) damage to P1")).Where(m => m.Success).Select(m => m.Groups[1].Value));
        }

        [Test]
        public void CountersOfSeveralKindsAreOneEvent()
        {
            void Prepare(TestGame game, CardInstance bear)
            {
                Effects(game).AddCounters(bear.InstanceId, "charge", 1);
                Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 2);
            }
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Proliferate."), "G"), Prepare), Is.EqualTo("2"), "One of each kind.");
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Real("Gift of the Viper"), "G", On(bear))), Is.EqualTo("3"));
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Double the number of each kind of counter on target creature."), "G", On(bear)), Prepare), Is.EqualTo("3"));
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Put a +1/+1 counter on target creature. Put a flying counter on that creature."), "G", On(bear))), Is.EqualTo("1 1"), "One after the other.");
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Real("Agent's Toolkit"), "CGU")), Is.EqualTo("4"));
        }

        [Test]
        public void CountersOnSeveralPermanentsAreSeveralEvents()
        {
            void Prepare(TestGame game, CardInstance bear)
            {
                var other = game.Put(0, Named("Second Bear", 9, 9));
                foreach (var card in new[] { bear, other }) Effects(game).AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 1);
                Effects(game).AddPoison(0, 1);
                Effects(game).AddPlayerCounters(0, "experience", 3);
            }
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Proliferate."), "G"), Prepare), Is.EqualTo("2 1 1").Or.EqualTo("1 1 2").Or.EqualTo("1 2 1"));
        }

        /// <summary>The official ruling: "If more than one creature with toxic deals combat damage to a player at the same time, those counters are placed as a single event."</summary>
        [Test]
        public void ToxicCreaturesPutTheirCountersTogether()
        {
            var game = new TestGame(3).Main();
            game.Put(0, Real("All Will Be One"));
            var team = Enumerable.Range(1, 2).Select(n => game.Put(0, MockDecks.Creature("Mite", "{G}", "Mite", 1, 1, "Toxic " + n))).ToList();
            game.Attack((team[0], At(1)), (team[1], At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Finish(game, "P2");
            Assert.That((game.Player(1).PoisonCounters, Lost(game)), Is.EqualTo((3, "0 2 3")));
        }

        [Test]
        public void WitherOfSeveralCreaturesCountsOnce()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Hapatra, Vizier of Poisons"));
            game.Put(0, Real("Nest of Scarabs"));
            var team = Enumerable.Range(1, 2).Select(n => game.Put(0, MockDecks.Creature("Imp", "{B}", "Imp", n, 9, "Wither"))).ToList();
            var wall = game.Put(1, Named("Wall", 0, 9));
            foreach (var one in team) one.SummoningSickness = false;
            game.Resolve(0, Sorcery("Target creature blocks this turn if able."), "G", On(wall));
            wall.IsTapped = false;
            // Both of them hurt the wall at the same moment.
            Effects(game).DealDamage(team.Select(o => (o.InstanceId, On(wall), o.Power)).ToList());
            Finish(game);
            Assert.That((wall.GetCounters(CounterType.MinusOneMinusOne), Tokens(game, 0, "Snake"), Tokens(game, 0, "Insect")), Is.EqualTo((3, 1, 3)));
        }

        [Test]
        public void GenerousPatronDrawsOnceForEachCreature()
        {
            var game = new TestGame(2).Main();
            game.Put(0, Real("Generous Patron"));
            var (theirs, own) = (game.Put(1, Bear), game.Put(0, Bear));
            Assert.That(Drawn(game, 0, () => { game.Resolve(0, Real("Gift of the Viper"), "G", On(theirs)); Finish(game); }), Is.EqualTo(1));
            Assert.That(Drawn(game, 0, () => { game.Resolve(0, Real("Gift of the Viper"), "G", On(own)); Finish(game); }), Is.EqualTo(0));
        }

        [Test]
        public void CountersThatMoveArriveTogether()
        {
            void Prepare(TestGame game, CardInstance bear)
            {
                var other = game.Put(0, Named("Giver", 9, 9));
                Effects(game).AddCounters(other.InstanceId, "charge", 1);
                Effects(game).AddCounters(other.InstanceId, "oil", 1);
                Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 2);
            }
            CardInstance Giver(TestGame game) => game.Named(0, "Giver").Single();
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Move all counters from target creature onto another target creature."), "G", On(Giver(game)), On(bear)), Prepare), Is.EqualTo("4"));
            Assert.That(PutCounters((game, bear) =>
            {
                game.Put(0, Real("The Ozolith"));
                Kill(game, Giver(game));
            }, Prepare), Is.EqualTo("4"));
        }
        // ------------------------------------------------------------ What the decisions of single cards had not shown yet

        [Test]
        public void CountersThatAreChosenOneByOneArriveTogether()
        {
            Assert.That(PutCounters((game, bear) =>
            {
                Kill(game, game.Named(0, "Vastwood Hydra").Single());
                Finish(game, "Bear", "2");
            }, (game, bear) => Effects(game).AddCounters(game.Put(0, Real("Vastwood Hydra")).InstanceId, CounterType.PlusOnePlusOne, 3)), Is.EqualTo("3"), "Two and then one more for the same creature.");
            Assert.That(PutCounters((game, bear) => { game.AdvanceTo(TurnStep.Upkeep, 0); Finish(game, "Rainbow"); }, (game, bear) =>
            {
                game.Put(0, Real("Call the Spirit Dragons"));
                game.Put(0, MockDecks.Creature("Rainbow", "{W}{U}{B}{R}{G}", "Dragon", 4, 4));
            }), Is.EqualTo("5"));
            Assert.That(PutCounters((game, bear) => game.Resolve(0, Sorcery("Choose up to one target creature. Put a +1/+1 counter and a counter from among flying, first strike, lifelink, or vigilance on it."), "G", On(bear))), Is.EqualTo("2"));
        }

        /// <summary>The official ruling: "If a player sacrifices a land token, you won't draw a card for it."</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void EumidianWastewakerCountsOnlyCards(bool isToken)
        {
            var game = new TestGame(2).Main();
            var insect = game.Put(0, Real("Eumidian Wastewaker"));
            foreach (var player in new[] { 0, 1 }) EmptyHand(game, player);
            var meadow = MockDecks.Card("Meadow", "", "Land", "");
            if (isToken) Effects(game).CreateTokens(0, meadow, 1, false); else game.Put(0, meadow);
            game.Put(1, Bear);
            insect.SummoningSickness = false;
            Assert.That(Drawn(game, 0, () => { game.Attack((insect, At(1))); Finish(game, "Meadow", "Bear"); }), Is.EqualTo(isToken ? 0 : 1));
            Assert.That(game.Named(0, "Meadow").Count(o => o.Zone == ZoneType.Battlefield), Is.EqualTo(0));
        }

        // ------------------------------------------------------------ What really happened, and not what was meant to

        /// <summary>The official ruling for Gray Merchant of Asphodel: "The amount of life you gain is the total amount of life lost, not simply the value of X."</summary>
        [TestCase("Bloodletter of Aclazotz", 0, 5 * 2 * 3)]
        [TestCase("Platinum Emperion", 1, 2 * 2)]
        [TestCase("Bear", 0, 2 * 3)]
        public void GrayMerchantGainsWhatWasReallyLost(string other, int player, int gained)
        {
            var game = new TestGame().Main();
            game.Put(player, other == "Bear" ? Bear : Real(other));
            Play(game, 0, Real("Gray Merchant of Asphodel"), "BBBBB");
            Finish(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + gained), "The devotion is two, and five together with Bloodletter of Aclazotz.");
        }

        [Test]
        public void ExtortAndDebtToTheDeathlessGainWhatWasReallyLost()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Bloodletter of Aclazotz"));
            Play(game, 0, game.Put(0, Real("Debt to the Deathless"), ZoneType.Hand), "WWBBGG", x: 2);
            Finish(game);
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((40 + 3 * 8, 40 - 8)));
            game.Put(0, Real("Blind Obedience"));
            Play(game, 0, Bear, "GG");
            game.GiveMana(0, "W");
            Finish(game, "Yes", "Pay");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((64 + 3 * 2, 32 - 2)));
        }

        [Test]
        public void MyriadLandscapeFindsTwoLandsOfOneType()
        {
            var game = new TestGame(2).Main();
            EmptyLibrary(game, 0);
            foreach (var land in new[] { Forest, MockDecks.BasicLand('U'), Forest, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", "") }) game.Put(0, land, ZoneType.Library);
            var landscape = game.Put(0, Real("Myriad Landscape"));
            game.GiveMana(0, "GG");
            game.Use(0, landscape, "Search");
            game.PassAround();
            Assert.That(Offered(game, "Forest", "Island", "Snow-Covered Forest"), Is.EqualTo("Forest,Island,Snow-Covered Forest"));
            game.Say("Snow-Covered Forest");
            Assert.That(Offered(game, "Forest", "Island"), Is.EqualTo("Forest"), "The second one has to share a type with the first.");
            Finish(game, "Forest");
            Assert.That(string.Join(",", game.Player(0).Battlefield.Select(o => $"{o.Name} {o.IsTapped}").OrderBy(o => o)), Is.EqualTo("Forest True,Snow-Covered Forest True"));
        }

        /// <summary>Rule 121.3: who can only draw one card this turn cannot choose to draw two.</summary>
        [TestCase("1", 3)]
        [TestCase("2", 0)]
        public void WheelOfPotentialAsksOnlyWhoCanDrawThatMany(string paid, int asked)
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Players can't draw more than one card each turn."));
            Effects(game).DrawCards(0, 1);
            Play(game, 0, Real("Wheel of Potential"), "RRR");
            game.PassAround();
            game.Say($"Pay {paid} energy");
            var questions = 0;
            for (; game.State.PendingChoice != null; questions++) game.Say("Keep my hand");
            Assert.That(questions, Is.EqualTo(asked), "The first player has drawn a card already.");
        }

        /// <summary>What the spell was is still known after somebody has countered it (608.2h).</summary>
        [Test]
        public void CascadeKnowsAnXSpellThatIsGone()
        {
            var game = new TestGame(2).Main();
            EmptyLibrary(game, 0);
            var land = game.Put(0, Forest);
            Effects(game).Attach(game.Put(0, Real("Bigger on the Inside")).InstanceId, land.InstanceId);
            game.PutOnTop(0, Costing("Medium", 3, "Artifact"));
            Spend(game, land, "Target player", "", At(0), "Green");
            var spell = Play(game, 0, game.Put(0, MockDecks.Card("Large", "{X}{G}", "Sorcery", ""), ZoneType.Hand), "GGGGG", x: 4);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).CounterSpell(spell.InstanceId);
            Finish(game, "Cast", "Yes");
            Assert.That(game.Named(0, "Medium").Single().Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        /// <summary>Life that somebody pays in the middle of an effect is paid like life for a cost (119.4).</summary>
        [Test]
        public void FontOfAgoniesSeesLifePaidInTheMiddleOfAnEffect()
        {
            {
                var game = new TestGame(2).Main();
                game.Put(0, Real("Sylvan Library"));
                var font = game.Put(0, Real("Font of Agonies"));
                GoTo(game, TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Draw, 0);
                Finish(game, "Draw two cards", "Pay 4 life");
                Assert.That((game.Player(0).Life, font.GetCounters("blood")), Is.EqualTo((32, 8)));
            }
            {
                var game = new TestGame(2).Main();
                var font = game.Put(0, Real("Font of Agonies"));
                var bears = new[] { game.Put(0, Bear), game.Put(1, Bear) };
                Play(game, 0, game.Put(0, Real("Killing Wave"), ZoneType.Hand), "BBB", x: 2);
                Finish(game, "Pay");
                Assert.That((game.Player(0).Life, game.Player(1).Life, font.GetCounters("blood")), Is.EqualTo((38, 38, 2)), "What an opponent pays does not count.");
                Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Battlefield));
            }
            {
                var game = new TestGame(2).Main();
                var font = game.Put(0, Real("Font of Agonies"));
                Play(game, 0, Real("Lim-Dûl's Vault"), "UB");
                game.PassAround();
                game.Say("Pay 1 life");
                game.Say("Pay 1 life");
                Finish(game, "Keep", "Stop", "No");
                Assert.That((game.Player(0).Life, font.GetCounters("blood")), Is.EqualTo((38, 2)));
            }
        }

        /// <summary>The copies are created by one instruction, so each of them sees the others enter.</summary>
        [Test]
        public void RenewedSolidarityCreatesItsCopiesTogether()
        {
            var game = new TestGame(2).Main();
            Play(game, 0, Real("Renewed Solidarity"), "WCC");
            Finish(game, "Goblin");
            Play(game, 0, Sorcery("Create two 1/1 red Goblin creature tokens with \"Whenever another creature you control enters, you gain 1 life.\""), "G");
            Finish(game);
            var life = game.Player(0).Life;
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That((Tokens(game, 0, "Goblin"), game.Player(0).Life - life), Is.EqualTo((4, 2 * 2 + 2 * 1)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JaceArchitectOfThoughtPutsTheOtherPileOnTheBottom(bool isFirst)
        {
            var game = new TestGame(2).Main();
            var jace = game.Put(0, Real("Jace, Architect of Thought"));
            var cards = new[] { "Cee", "Bee", "Ann" }.Select(n => game.PutOnTop(0, Named(n, 1, 1))).Reverse().ToList();
            game.Use(0, jace, "Reveal the top three");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Into the first pile");
            game.Say("Into the second pile");
            game.Say("Into the second pile");
            Assert.That((game.State.PendingChoice.PlayerId, string.Join(" / ", game.Options)), Is.EqualTo((0, "Ann / Bee, Cee")));
            game.Say(isFirst ? "Ann" : "Bee, Cee");
            Finish(game, "Bee");
            Assert.That(string.Join(",", cards.Where(c => c.Zone == ZoneType.Hand).Select(c => c.Name)), Is.EqualTo(isFirst ? "Ann" : "Bee,Cee"));
            var library = game.Player(0).Library.Select(c => c.Name).ToList();
            Assert.That(string.Join(",", library.Skip(library.Count - (isFirst ? 2 : 1)).OrderBy(n => n)), Is.EqualTo(isFirst ? "Bee,Cee" : "Ann"));
        }

        [Test]
        public void SmugglersShareDrawsForWhoeverDrewTwoCards()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Smuggler's Share"));
            Effects(game).DrawCards(2, 2);
            Effects(game).DrawCards(3, 1);
            var hand = game.Player(0).Hand.Count;
            GoTo(game, TurnStep.EndStep, 1);
            Finish(game);
            Assert.That((game.Player(0).Hand.Count - hand, Tokens(game, 0, "Treasure")), Is.EqualTo((1, 0)));
        }
        /// <summary>A token that enters attacking may attack a battle that a defending player protects, also one of its own controller (508.4).</summary>
        [Test]
        public void TokensEnterAttackingABattle()
        {
            var game = new TestGame().Main();
            var hero = game.Put(0, Real("Hero of Bladehold"));
            var (own, protectedByYou, walker) = (Siege(game, 0, 2), Siege(game, 1, 0), game.Put(3, Walker("Walker")));
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 5);
            var (life, defense, loyalty) = (game.Player(1).Life, own.GetCounters("defense"), walker.GetCounters("loyalty"));
            game.Attack((hero, At(1)));
            // The tokens are there before battle cry resolves.
            game.Say("each other attacking creature");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Options.Select(o => o.CardId).Where(id => id != null).Select(id => id.Value), Is.EquivalentTo(new[] { own.InstanceId, walker.InstanceId }), "Nobody attacks what they protect themselves.");
            Assert.That(protectedByYou.ProtectorId, Is.EqualTo(0));
            game.Say(own.Name);
            game.Say(walker.Name);
            var attackers = game.State.Combat.Attackers.ToDictionary(a => a.Target, a => a.DefendingPlayerId);
            Assert.That((attackers[On(own)], attackers[On(walker)], attackers[At(1)]), Is.EqualTo((2, 3, 1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That((defense - own.GetCounters("defense"), loyalty - walker.GetCounters("loyalty"), life - game.Player(1).Life), Is.EqualTo((2, 2, 3)));
        }

        /// <summary>A permanent that has left and come back is a new one, so its ability has not resolved yet this turn (400.7). What the old one has left on the stack still counts for that one.</summary>
        [Test]
        public void OmnathCountsAgainAfterItHasComeBack()
        {
            var game = new TestGame(2).Main();
            var omnath = game.Put(0, Real("Omnath, Locus of Creation"));
            void Land(string note, int life, int mana, int damage)
            {
                var before = (game.Player(0).Life, game.Player(1).Life);
                Effects(game).MoveCards(new[] { game.PutOnTop(0, Forest).InstanceId }, ZoneType.Battlefield);
                Finish(game);
                Assert.That((game.Player(0).Life - before.Item1, game.Player(0).ManaPool.Total, before.Item2 - game.Player(1).Life), Is.EqualTo((life, mana, damage)), note);
            }
            Land("The first time.", 4, 0, 0);
            Land("The second time.", 0, 4, 0);
            Effects(game).MoveCards(new[] { omnath.InstanceId }, ZoneType.Exile);
            Effects(game).MoveCards(new[] { omnath.InstanceId }, ZoneType.Battlefield);
            Finish(game);
            GoTo(game, TurnStep.PostcombatMain, 0);
            Land("The first time for the new one.", 4, 0, 0);
            Land("Its second time.", 0, 4, 0);
            Land("Its third time.", 0, 4, 4);
        }
    }
}

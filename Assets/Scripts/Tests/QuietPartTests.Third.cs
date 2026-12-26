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

        /// <summary>"For the first time each turn, if it was crewed by exactly two creatures".</summary>
        /// <summary>Lets the first of these creatures crew or saddle, one after the other, and stops then.</summary>
        private static void Crew(TestGame game, CardInstance vehicle, params CardInstance[] crew)
        {
            game.Use(0, vehicle, vehicle.Effective.HasType("Mount") ? "Saddle" : "Crew");
            foreach (var one in crew) game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == one.InstanceId));
            Finish(game, "That is enough");
        }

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
    }
}

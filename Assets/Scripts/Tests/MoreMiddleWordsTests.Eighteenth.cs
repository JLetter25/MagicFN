using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last two cards: abilities that wait for bending (701.65 to 701.67, 702.189), costs that are reduced by colored mana (118.7), and a
    // search in three zones at once.
    public sealed partial class MoreMiddleWordsTests
    {
        private static bool IsMaster(CardInstance aang) => aang.Name == "Aang, Master of Elements";

        private static CardInstance PutMaster(TestGame game)
        {
            var aang = game.Put(0, Faces("Avatar Aang"));
            Effects(game).Transform(aang.InstanceId);
            Assert.That(IsMaster(aang), Is.True);
            return aang;
        }

        /// <summary>Attacks somebody with a creature that has firebending, and goes on to the second main phase.</summary>
        private static void Firebend(TestGame game, CardInstance creature)
        {
            game.Fight(creature, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
        }

        /// <summary>"Waterbend {6}: Draw a card.", paid with mana alone.</summary>
        private static void Waterbend(TestGame game, CardInstance katara)
        {
            game.GiveMana(katara.ControllerId, "CCCCCC");
            game.Use(katara.ControllerId, katara, "Waterbend");
            if (game.State.PendingChoice != null) game.Say("Tap nothing more");
        }

        // ---------------------------------------------------------------- Avatar Aang

        [Test]
        public void AvatarAangDrawsForEachWayToBend()
        {
            var game = Start(2);
            var aang = game.Put(0, Faces("Avatar Aang"));
            var (land, bear, katara) = (game.Put(0, Land()), game.Put(1, TestGame.Bear), game.Put(0, Real("Katara, Bending Prodigy")));

            // Each time one card for Aang, and one for the lesson and for Katara's own ability.
            game.Resolve(0, Real("Airbending Lesson"), "CCW", On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 2)));
            game.Resolve(0, Real("Earthbending Lesson"), "CCCG", On(land));
            game.ResolveStack();
            Assert.That((land.Power, game.Player(0).Hand.Count), Is.EqualTo((4, 3)));
            Waterbend(game, katara);
            // It triggers because the cost was paid, and so it resolves before the ability that was paid for.
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count, game.State.Stack.Count), Is.EqualTo((4, 1)));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, IsMaster(aang)), Is.EqualTo((5, false)));

            Firebend(game, aang);
            Assert.That((game.Player(0).Hand.Count, IsMaster(aang), aang.Power), Is.EqualTo((6, true, 6)));
        }

        [Test]
        public void AvatarAangLooksAtTheWholeTurn()
        {
            var game = Start(2);
            var (land, bear, katara, student) = (game.Put(0, Land()), game.Put(1, TestGame.Bear), game.Put(0, Real("Katara, Bending Prodigy")), game.Put(0, Real("Firebending Student")));
            game.Resolve(0, Real("Airbending Lesson"), "CCW", On(bear));
            game.ResolveStack();
            game.Resolve(0, Real("Earthbending Lesson"), "CCCG", On(land));
            Waterbend(game, katara);
            game.ResolveStack();
            // "Say you airbend, waterbend, and earthbend, then play Avatar Aang. If you firebend later in the turn, ... he'll transform."
            var aang = game.Resolve(0, Faces("Avatar Aang"), "RGWU");
            Assert.That(IsMaster(aang), Is.False);
            var before = game.Player(0).Hand.Count;
            game.Attack((student, At(1)));
            Assert.That((game.State.Stack.Count, IsMaster(aang)), Is.EqualTo((1, false)), "firebending uses the stack");
            game.PassAround();
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool[ManaType.R] > 0, IsMaster(aang)), Is.EqualTo((1, true, false)));
            game.ResolveStack();
            Assert.That((IsMaster(aang), game.Player(0).Hand.Count - before), Is.EqualTo((true, 1)));
        }

        [Test]
        public void AvatarAangForgetsWhatWasBentInOtherTurns()
        {
            var game = Start(2);
            var aang = game.Put(0, Faces("Avatar Aang"));
            var (land, bear) = (game.Put(0, Land()), game.Put(1, TestGame.Bear));
            game.Resolve(0, Real("Airbending Lesson"), "CCW", On(bear));
            game.ResolveStack();
            game.Resolve(0, Real("Earthbending Lesson"), "CCCG", On(land));
            game.ResolveStack();
            Firebend(game, aang);
            game.Main(1).Main(0);
            var katara = game.Put(0, Real("Katara, Bending Prodigy"));
            Waterbend(game, katara);
            game.ResolveStack();
            Assert.That(IsMaster(aang), Is.False);
        }

        [Test]
        public void AvatarAangTransformsOnlyOnceForTwoTriggers()
        {
            var game = Start(2);
            var aang = game.Put(0, Faces("Avatar Aang"));
            var (land, bear, katara) = (game.Put(0, Land()), game.Put(1, TestGame.Bear), game.Put(0, Real("Katara, Bending Prodigy")));
            game.Resolve(0, Real("Airbending Lesson"), "CCW", On(bear));
            game.ResolveStack();
            game.Resolve(0, Real("Earthbending Lesson"), "CCCG", On(land));
            game.ResolveStack();
            Firebend(game, aang);
            var before = game.Player(0).Hand.Count;
            Waterbend(game, katara);
            Waterbend(game, katara);
            Assert.That(game.State.Stack.Count, Is.EqualTo(4));
            game.ResolveStack();
            // Both draw a card, but the second one finds that he has transformed since it was put on the stack (701.27g).
            Assert.That((IsMaster(aang), game.Player(0).Hand.Count - before), Is.EqualTo((true, 4)));
        }

        [Test]
        public void OnlyYourOwnBendingCountsForAvatarAang()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var bear = game.Put(0, TestGame.Bear);
            var katara = game.Put(1, Real("Katara, Bending Prodigy"));
            game.Main(1);
            var before = game.Player(0).Hand.Count;
            game.Resolve(1, Real("Airbending Lesson"), "CCW", On(bear));
            Waterbend(game, katara);
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(1).Hand.Count > 1, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, true, before)));
        }

        [Test]
        public void NothingIsBentWithoutAnObject()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var bear = game.Put(1, TestGame.Bear);
            // "Up to one target creature", and none is chosen (701.65b).
            game.Resolve(0, Real("Airbender Ascension"), "CW");
            Answer(game, "No target", "None");
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 0)));

            // A token is exiled as well, although nobody can cast it.
            Effects(game).CreateTokens(1, Creature("Goat", "", 0, 1), 1, false);
            game.Resolve(0, Real("Airbending Lesson"), "CCW", On(game.Named(1, "Goat").Single()));
            game.ResolveStack();
            Assert.That((game.Named(1, "Goat").Count, game.Player(0).Hand.Count), Is.EqualTo((0, 2)));
        }

        [Test]
        public void SeveralAirbentTogetherAreOneTime()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var bears = Put(game, 0, 3, i => Creature("Bear " + i, "{G}", 2, 2));
            game.Resolve(0, Real("Appa, Steadfast Guardian"), "CCWW");
            Answer(game, "Bear 0", "Bear 1", "Bear 2");
            Assert.That((bears.Count(b => b.Zone == ZoneType.Exile), game.Player(0).Hand.Count), Is.EqualTo((3, 1)));
        }

        [Test]
        public void ALandThatIsGoneIsNotEarthbent()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var (first, second, third) = (game.Put(0, Land("First")), game.Put(0, Land("Second")), game.Put(0, Land("Third")));
            game.Resolve(0, Real("Cracked Earth Technique"), "CCCCG", On(first), On(second));
            game.ResolveStack();
            Assert.That((first.Power, second.Power, game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((3, 3, 43, 2)));

            // With one land less it happens once, and the rest of the spell too.
            game.Cast(0, Real("Cracked Earth Technique"), "CCCCG", On(second), On(third));
            game.Resolve(0, Doom, "B", On(third));
            while (game.State.Stack.Count > 0) game.PassAround();
            Assert.That((third.Zone, Counters(second), game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 6, 46, 3)));

            // Without any it does not resolve.
            game.Cast(0, Real("Earthbending Lesson"), "CCCG", On(first));
            game.Resolve(0, Doom, "B", On(first));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, first.IsTapped, first.Zone), Is.EqualTo((3, true, ZoneType.Battlefield)), "it came back for the first technique");
        }

        [Test]
        public void EveryWaterbendCostIsWaterbending()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var unagi = game.Put(1, Real("The Unagi of Kyoshi Island"));

            // The opponent's ward is a waterbend cost, and you are the one who pays it.
            game.Cast(0, Murder, "B", On(unagi));
            game.GiveMana(0, "CCCC");
            game.PassAround();
            game.Say("Waterbend {4}", "Tap nothing more");
            game.ResolveStack();
            Assert.That((unagi.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, 1)));

            // "Discard a card unless you waterbend {2}": three cards, and one for Aang when it is paid.
            game.Cast(0, Real("Waterbending Lesson"), "CCCU");
            game.GiveMana(0, "CC");
            game.PassAround();
            Answer(game, "aterbend {2}", "Tap nothing more");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo((5, 2)));

            // An additional cost of a spell counts when it is paid, and not when it is not.
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Real("Spirit Water Revival"), "CUU");
            game.ResolveStack();
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(2));
        }

        [Test]
        public void HelpersOfWaterbendingDoNotChangeThatItIsWaterbending()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var katara = game.Put(0, Real("Katara, Bending Prodigy"));
            Put(game, 0, 4, i => Creature("Helper " + i, "{G}", 1, 1));
            // Aang, Katara and the four of them pay for all of it.
            game.Use(0, katara, "Waterbend");
            Finish(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo((2, 6)));
        }

        [Test]
        public void FirebendingWithoutManaIsStillFirebending()
        {
            var game = Start(2);
            game.Put(0, Faces("Avatar Aang"));
            var zuko = game.Put(0, Real("Zuko, Firebending Master"));
            // X is the number of experience counters, which is 0.
            Firebend(game, zuko);
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).Hand.Count), Is.EqualTo((0, 1)));
        }

        // ---------------------------------------------------------------- Aang, Master of Elements

        [Test]
        public void TheMasterMayTurnBackInAnyUpkeep()
        {
            var game = Start(3);
            var aang = PutMaster(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            game.Say("No");
            Assert.That((IsMaster(aang), Lives(game).SequenceEqual(new[] { 40, 40, 40 })), Is.EqualTo((true, true)));

            game.AdvanceTo(TurnStep.Upkeep, 2);
            game.ResolveStack();
            game.Say("Yes");
            game.ResolveStack();
            Assert.That((IsMaster(aang), Counters(aang), aang.Power, game.Player(0).Hand.Count), Is.EqualTo((false, 4, 8, 4)));
            Assert.That(Lives(game), Is.EqualTo(new[] { 44, 36, 36 }));

            // The front has no such ability.
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack, Is.Empty);
        }

        [Test]
        public void TheMasterGivesNothingWhenHeIsGone()
        {
            var game = Start(2);
            var aang = PutMaster(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.Resolve(1, Unsummon, "U", On(aang));
            Finish(game);
            Assert.That((aang.Zone, Lives(game).SequenceEqual(new[] { 40, 40 }), game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, true, 1)));
        }

        // What is left of a cost after {W}{U}{B}{R}{G} less. Colors that it does not have take off generic mana (118.7b, 118.7c).
        [TestCase("{4}{R}{W}{W}", "{1}{W}")]
        [TestCase("{7}", "{2}")]
        [TestCase("{2}{W}{W}{W}", "{W}{W}")]
        [TestCase("{R}{R}{R}{R}", "{R}{R}{R}")]
        [TestCase("{1}{W/U}{W/U}{W/U}", "{W/U}")]
        [TestCase("{W}{W/U}", "")]
        [TestCase("{6}{2/W}{2/U}", "{3}")]
        [TestCase("{3}{G/P}{C}", "{C}")]
        public void TheMasterTakesOffColoredManaFirst(string cost, string left)
        {
            var game = Start(2);
            PutMaster(game);
            var spell = game.Put(0, MockDecks.Card("Spell", cost, "Sorcery", "You gain 1 life."), ZoneType.Hand);
            var a = Announcement.ForSpell(game.State, game.Player(0), spell, 0, null, false);
            var expected = ManaCost.Parse(left.Length == 0 ? "{0}" : left);
            Assert.That((a.GenericMana, string.Concat(a.Mana.Symbols.Select(s => string.Join("/", s.Types)))), Is.EqualTo((expected.Generic, string.Concat(expected.Symbols.Select(s => string.Join("/", s.Types))))));
        }

        [Test]
        public void TheMasterAlsoReducesCommanderTaxAndX()
        {
            var game = Start(2);
            PutMaster(game);
            var commander = game.Put(0, Creature("Captain", "{2}{R}", 2, 2), ZoneType.Command, true);
            for (var i = 0; i < 2; i++)
            {
                game.Submit(new CastSpell(0, commander.InstanceId));
                game.ResolveStack();
                Assert.That(commander.Zone, Is.EqualTo(ZoneType.Battlefield));
                game.Engine.MoveCard(commander, ZoneType.Command);
            }
            // Now {2}{R} and a tax of {4}: red takes off {R}, and the four other colors four of the six.
            Assert.That(FindError(game, 0, commander), Is.Not.Null);
            game.GiveMana(0, "C");
            Assert.That(FindError(game, 0, commander), Is.Not.Null);
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, commander.InstanceId));
            game.ResolveStack();

            // {X}{R} with X = 4 costs nothing, and with X = 6 it costs {2}.
            var blaze = game.Put(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."), ZoneType.Hand);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, blaze.InstanceId, x: 5, targets: new[] { At(1) })), Is.Not.Null);
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, blaze.InstanceId, x: 4, targets: new[] { At(1) })), Is.Null);
            game.GiveMana(0, "CC");
            game.Submit(new CastSpell(0, blaze.InstanceId, x: 6, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).ManaPool.Total), Is.EqualTo((34, 0)));
        }

        [Test]
        public void TwoMastersTakeOffTwoOfEachColor()
        {
            var game = Start(2);
            PutMaster(game);
            game.Put(0, Real("Mirror Gallery"));
            PutMaster(game);
            var spell = game.Put(0, MockDecks.Card("Spell", "{9}{W}{W}{W}", "Sorcery", "You gain 1 life."), ZoneType.Hand);
            var a = Announcement.ForSpell(game.State, game.Player(0), spell, 0, null, false);
            // Ten less: two of the three {W}, and eight of the nine.
            Assert.That((a.GenericMana, a.Mana.Symbols.Count), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- One half of a hybrid symbol

        // "If a spell of the chosen type costs {2}{W/U}{W/U}, you may choose for the cost to be {2}{W}{U} and then reduce it to {2}."
        [TestCase("{2}{W/U}{W/U}", 2, 0)]
        [TestCase("{2}{W/U}{W/U}{W/U}", 2, 1)]
        [TestCase("{W}{W/U}{U/R}{R/G}{G/B}", 0, 0)]
        [TestCase("{U}{W/U}{W}", 0, 1)]
        [TestCase("{5}{2/G}", 5, 0)]
        public void MorophonTakesOffHybridSymbolsByTheirBestHalf(string cost, int generic, int symbols)
        {
            var game = Start(2);
            game.Resolve(0, Real("Morophon, the Boundless"), "CCCCCCC");
            game.Say("Elf");
            var elf = game.Put(0, Creature("Large Elf", cost, 3, 3, "Elf"), ZoneType.Hand);
            var a = Announcement.ForSpell(game.State, game.Player(0), elf, 0, null, false);
            Assert.That((a.GenericMana, a.Mana.Symbols.Count), Is.EqualTo((generic, symbols)));
        }

        // "If a cost contains a mana symbol that may be paid in multiple ways, such as {B/R}, {B/P}, or {2/B}, you choose how you'll pay it before you do so."
        [TestCase("{B/R}{B/R}", 2, "", 36)]
        [TestCase("{B/R}{B/R}", 1, "R", 38)]
        [TestCase("{B/R}{B/R}", 0, "RB", 40)]
        [TestCase("{2/B}{2/B}{2/B}", 3, "", 34)]
        [TestCase("{2/B}{2/B}{2/B}", 1, "WWG", 38)]
        [TestCase("{2/B}{2/B}{2/B}", 1, "BB", 38)]
        public void KrrikPaysLifeForTheBlackHalfOfASymbol(string cost, int paid, string mana, int life)
        {
            var game = Start(2);
            game.Put(0, Real("K'rrik, Son of Yawgmoth"));
            var spell = game.Put(0, MockDecks.Card("Spell", cost, "Sorcery", "Draw a card."), ZoneType.Hand);
            game.GiveMana(0, mana);
            var hasTooLittle = mana.Contains("W");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, spell.InstanceId, phyrexianPaidWithLife: paid)), hasTooLittle ? Is.Not.Null : Is.Null);
            if (hasTooLittle) game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, spell.InstanceId, phyrexianPaidWithLife: paid));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).ManaPool.Total, game.Player(0).Hand.Count), Is.EqualTo((life, 0, 1)));
        }

        [TestCase("{1}{B/R}", "C", true)]
        [TestCase("{1}{B/R}{R}", "CB", true)]
        [TestCase("{1}{B/R}{R}", "CR", true)]
        [TestCase("{1}{R/G}{R}", "CC", false)]
        [TestCase("{1}{B/G}", "C", false)]
        public void ADefilerPaysLifeForOneSymbolOfItsColor(string cost, string mana, bool isEnough)
        {
            var game = Start(2);
            game.Put(0, Real("Defiler of Instinct"));
            var creature = game.Put(0, Creature("Devil", cost, 1, 1, "Devil"), ZoneType.Hand);
            game.GiveMana(0, mana);
            var cast = new CastSpell(0, creature.InstanceId, phyrexianPaidWithLife: 1);
            Assert.That(ActionRules.GetError(game.State, cast) == null, Is.EqualTo(isEnough));
        }

        // ---------------------------------------------------------------- The Rise of Sozin

        /// <summary>The Saga with its first chapter behind it, and an opponent with one Fire in the graveyard, one in the hand, three in the library and one on the battlefield.</summary>
        private static CardInstance PutSozin(TestGame game)
        {
            var saga = game.Resolve(0, Faces("The Rise of Sozin"), "CCCCBB");
            game.ResolveStack();
            foreach (var zone in new[] { ZoneType.Graveyard, ZoneType.Hand, ZoneType.Battlefield }) game.Put(1, MockDecks.Card("Fire", "{R}", "Artifact", ""), zone);
            for (var i = 0; i < 3; i++) game.PutOnTop(1, MockDecks.Card("Fire", "{R}", "Artifact", ""));
            // These are drawn first.
            for (var i = 0; i < 2; i++) game.PutOnTop(1, TestGame.Bear);
            return saga;
        }

        private static int CountFire(TestGame game, ZoneType zone) => game.State.Cards.Count(c => c.Name == "Fire" && c.Zone == zone);

        [Test]
        public void SozinDestroysAllCreaturesFirst()
        {
            var game = Start(3);
            var creatures = Enumerable.Range(0, 3).Select(i => game.Put(i, TestGame.Bear)).ToList();
            game.Resolve(0, Faces("The Rise of Sozin"), "CCCCBB");
            game.ResolveStack();
            Assert.That(creatures.All(c => c.Zone == ZoneType.Graveyard), Is.True);
        }

        [Test]
        public void SozinTakesUpToFourOfOneNameFromThreeZones()
        {
            var game = Start(3);
            PutSozin(game);
            game.Main(1).Main(2);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            // The opponent is chosen first, and the name only as the ability resolves.
            Assert.That(game.State.PendingChoice.Prompt, Does.Not.Contain("name"));
            game.Say("P1");
            Assert.That((game.State.Stack.Count, game.State.PendingChoice == null), Is.EqualTo((1, true)));
            game.PassAround();
            game.Say("Fire");
            game.Say("from the graveyard", "from the hand", "from the library", "from the library");
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 0)));
            Assert.That(new[] { ZoneType.Exile, ZoneType.Graveyard, ZoneType.Hand, ZoneType.Library, ZoneType.Battlefield }.Select(z => CountFire(game, z)), Is.EqualTo(new[] { 4, 0, 0, 1, 1 }));
        }

        [Test]
        public void SozinMayLeaveCardsWhereTheyAre()
        {
            var game = Start(2);
            var saga = PutSozin(game);
            game.Main(1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PassAround();
            game.Say("Fire", "from the hand", "nothing more");
            Assert.That(new[] { ZoneType.Exile, ZoneType.Graveyard, ZoneType.Library }.Select(z => CountFire(game, z)), Is.EqualTo(new[] { 1, 1, 3 }));

            // The third chapter turns the Saga over.
            game.Main(1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.ResolveStack();
            Assert.That((saga.Name, saga.Zone, saga.Power, saga.HasKeyword(Keyword.Menace)), Is.EqualTo(("Fire Lord Sozin", ZoneType.Battlefield, 5, true)));
        }

        [Test]
        public void SozinFindsNothingInALibraryThatHeCannotSearch()
        {
            var game = Start(2);
            PutSozin(game);
            game.Put(1, Real("Stranglehold"));
            game.Main(1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PassAround();
            game.Say("Fire");
            Assert.That(game.Options.Any(o => o.Contains("library")), Is.False);
            game.Say("from the graveyard", "from the hand");
            Assert.That((game.State.PendingChoice == null, CountFire(game, ZoneType.Exile), CountFire(game, ZoneType.Library)), Is.EqualTo((true, 2, 3)));
        }

        [Test]
        public void FireLordSozinTakesCreaturesFromTheGraveyard()
        {
            var game = Start(3);
            var sozin = game.Put(0, Faces("The Rise of Sozin"));
            Effects(game).Transform(sozin.InstanceId);
            Assert.That(sozin.Name, Is.EqualTo("Fire Lord Sozin"));
            var dead = new[] { 0, 0, 1, 2, 4 }.Select((value, i) => game.Put(1, Creature($"Dead {i}", $"{{{value}}}", 1, 1), ZoneType.Graveyard)).ToList();
            var other = game.Put(2, Creature("Other", "{0}", 1, 1), ZoneType.Graveyard);
            // Firebending pays for it: three mana that stay until the end of combat.
            game.Fight(sozin, At(1));
            game.PassAround();
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.X));
            Assert.That(game.Options.Last(), Does.Contain("3"));
            game.Say("X = 3", "Pay {3}");
            Assert.That(game.Options.Any(o => o.Contains("Dead 4") || o.Contains("Other")), Is.False);
            game.Say("Dead 3", "Dead 2");
            // No mana value is left, and those with 0 can still be chosen.
            Assert.That(game.Options.Count(o => o.Contains("Dead")), Is.EqualTo(2));
            game.Say("Dead 0", "Dead 1");
            Finish(game);
            Assert.That(dead.Take(4).All(c => c.Zone == ZoneType.Battlefield && c.ControllerId == 0 && c.OwnerId == 1), Is.True);
            Assert.That((dead[4].Zone, other.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 35)));
        }

        // ---------------------------------------------------------------- Outside the game

        // 903.11: "traditional cards from outside the game cannot be brought into a Commander game."

        [Test]
        public void KarnTakesAnArtifactFromExile()
        {
            var game = Start(2);
            var karn = game.Put(0, Real("Karn, the Great Creator"));
            var mine = game.Put(0, MockDecks.Card("Mine", "{1}", "Artifact", ""), ZoneType.Exile);
            game.Put(0, TestGame.Bear, ZoneType.Exile);
            game.Put(1, MockDecks.Card("Theirs", "{1}", "Artifact", ""), ZoneType.Exile);
            // "Karn's last ability can't get a face-down card in exile, even if you know it's an artifact card."
            var hidden = game.PutOnTop(0, MockDecks.Card("Hidden", "{1}", "Artifact", ""));
            game.Use(0, game.Put(0, Real("Necropotence")), "Pay 1 life");
            game.ResolveStack();
            Assert.That(hidden.Zone, Is.EqualTo(ZoneType.Exile));
            game.Use(0, karn, "choose a face-up artifact");
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Take Mine", "None" }));
            game.Say("Take");
            Assert.That((mine.Zone, karn.GetCounters("loyalty")), Is.EqualTo((ZoneType.Hand, 3)));
        }

        [Test]
        public void KarnAsksNobodyWithoutAnArtifactInExile()
        {
            var game = Start(2);
            var karn = game.Put(0, Real("Karn, the Great Creator"));
            game.Use(0, karn, "choose a face-up artifact");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, karn.GetCounters("loyalty")), Is.EqualTo(((PendingChoice)null, 3)));
        }

        [Test]
        public void MastermindsAcquisitionSearchesTheLibrary()
        {
            var game = Start(2);
            var wanted = game.PutOnTop(0, Creature("Wanted", "{1}", 1, 1));
            var spell = game.Put(0, Real("Mastermind's Acquisition"), ZoneType.Hand);
            game.GiveMana(0, "BBBB");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(game.Options.Take(2), Is.EqualTo(new[] { "Search your library for a card, put it into your hand, then shuffle.", "Put a card you own from outside the game into your hand. (A Commander game has no cards outside the game.)" }));
            game.Say("Search");
            game.ResolveStack();
            game.Say("Wanted");
            Assert.That(wanted.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [TestCase("You may reveal a sorcery card you own from outside the game and put it into your hand. Exile ~.")]
        [TestCase("You may reveal a creature or land card you own from outside the game and put it into your hand. Exile ~.")]
        [TestCase("You may put a card you own from outside the game into your hand. You lose half your life, rounded up. Exile ~.", 20)]
        public void WishesFindNothing(string text, int life = 40)
        {
            var game = Start(2);
            var hand = game.Player(0).Hand.Count;
            var wish = game.Resolve(0, MockDecks.Card("Wish", "{R}", "Sorcery", text.Replace("~", "Wish")), "R");
            Assert.That((game.State.PendingChoice, game.Player(0).Hand.Count, wish.Zone, game.Player(0).Life), Is.EqualTo(((PendingChoice)null, hand, ZoneType.Exile, life)));
        }

        [TestCase("Sorcery", "You may play a card you own from outside the game this turn.")]
        [TestCase("Sorcery", "You may reveal exactly two cards you own with different names from outside the game. An opponent chooses one of them. You put that card into your hand.")]
        [TestCase("Instant", "Shuffle up to four cards you own from outside the game into your library.")]
        [TestCase("Creature", "{20}: Cast any number of Eldrazi spells from among cards you own outside the game without paying their mana costs.")]
        [TestCase("Creature", "When this creature enters, if you cast it, you may put a card you own from outside the game into your hand.")]
        [TestCase("Creature", "When this creature enters, you may reveal a card you own named Legion Angel from outside the game and put it into your hand.")]
        [TestCase("Legendary Planeswalker", "\u22125: You may reveal a creature card you own from outside the game and put it into your hand.")]
        public void WhateverElseLooksOutsideTheGameIsUnderstood(string type, string text)
        {
            Assert.That(DeckCoverageReport.Create("One card", new[] { MockDecks.Card("Other", "{1}", type, text, 1, 1, 5) }).Cards.Single().UnimplementedLines, Is.Empty);
        }

        [Test]
        public void OtherPlacesBesidesOutsideTheGameCount()
        {
            // Like Invasion of Arcavios.
            var game = Start(2);
            var old = game.Put(0, MockDecks.Card("Old", "{U}", "Instant", "You gain 1 life."), ZoneType.Graveyard);
            game.Resolve(0, MockDecks.Card("Scholar", "{U}", "Creature", "When this creature enters, search your library, graveyard, and/or outside the game for an instant or sorcery card you own, reveal it, and put it into your hand. If you search your library this way, shuffle.", 1, 1), "U");
            game.ResolveStack();
            game.Say("Only graveyard", "Old");
            Finish(game);
            Assert.That(old.Zone, Is.EqualTo(ZoneType.Hand));
        }
    }
}

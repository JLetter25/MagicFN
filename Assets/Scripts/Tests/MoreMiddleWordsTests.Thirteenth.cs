using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Cards that are cast from unusual places, and what follows from it.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Raise => MockDecks.Card("Raise", "{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield.");
        private static CardDefinition Recall => MockDecks.Card("Recall", "{U}", "Instant", "Return target card from your graveyard to your hand.");
        private static CardDefinition Unsummon => MockDecks.Card("Unsummon", "{U}", "Instant", "Return target creature to its owner's hand.");
        private static CardDefinition Remand => MockDecks.Card("Remand", "{U}", "Instant", "Return target spell to its owner's hand.");
        private static CardDefinition Denial => MockDecks.Card("Denial", "{U}", "Instant", "Counter target spell.");

        /// <summary>A sorcery with two halves that cost three mana each.</summary>
        private static CardDefinition Halves => TestCards.TwoFaced("split", MockDecks.Card("Left", "{2}{G}", "Sorcery", "You gain 5 life."), MockDecks.Card("Right", "{2}{U}", "Sorcery", "Draw a card."));

        private static CardInstance CastFrom(TestGame game, int player, CardInstance card, string mana, params GameTarget[] targets)
        {
            game.GiveMana(player, mana);
            game.Submit(new CastSpell(player, card.InstanceId, targets: targets));
            return card;
        }

        // ---------------------------------------------------------------- Share the Spoils

        [Test]
        public void ShareTheSpoilsGivesEverybodyOneCardInTheirOwnTurn()
        {
            var game = Start(3);
            var (bolt, meadow, bear) = (game.PutOnTop(0, Bolt), game.PutOnTop(1, Land()), game.PutOnTop(2, TestGame.Bear));
            game.Resolve(0, Real("Share the Spoils"), "RC");
            game.ResolveStack();
            Assert.That(new[] { bolt, meadow, bear }.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            // One land or one spell, and not one of each. Any mana pays for the spell.
            var next = game.PutOnTop(0, Glow);
            game.GiveMana(0, "BB");
            Assert.That((CanPlay(game, 0, meadow), CanPlay(game, 0, bear), CanPlay(game, 0, bolt)), Is.EqualTo((true, true, true)));
            game.Submit(new CastSpell(0, bear.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "the next card is exiled before the spell resolves");
            game.PassAround();
            Assert.That((next.Zone, bear.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Stack)));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.GiveMana(0, "RRR");
            Assert.That((CanPlay(game, 0, meadow), CanPlay(game, 0, bolt), CanPlay(game, 0, next)), Is.EqualTo((false, false, false)));
            // In the next turn it is another player's.
            var top = game.PutOnTop(1, TestGame.Bear);
            var second = game.PutOnTop(1, Bolt);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Hand));
            game.GiveMana(0, "RRR");
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 1, meadow)), Is.EqualTo((false, true)));
            game.Submit(new PlayLand(1, meadow.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That((meadow.Zone, meadow.ControllerId, top.Zone), Is.EqualTo((ZoneType.Battlefield, 1, ZoneType.Exile)), "from the library of whoever played the card");
        }

        [Test]
        public void ShareTheSpoilsIsOverWhenItLeaves()
        {
            var game = Start(3);
            var bolt = game.PutOnTop(0, Bolt);
            var spoils = game.Resolve(0, Real("Share the Spoils"), "RC");
            game.ResolveStack();
            game.GiveMana(0, "R");
            Assert.That(CanPlay(game, 0, bolt), Is.True);
            game.Resolve(0, Doom, "B", On(spoils));
            game.GiveMana(0, "R");
            Assert.That((spoils.Zone, CanPlay(game, 0, bolt)), Is.EqualTo((ZoneType.Graveyard, false)));
            // A new one knows nothing about the cards of the old one.
            game.Resolve(0, MockDecks.Card("Mending", "{W}", "Sorcery", "Return target enchantment card from your graveyard to the battlefield."), "W", On(spoils));
            game.ResolveStack();
            game.GiveMana(0, "R");
            Assert.That((spoils.Zone, CanPlay(game, 0, bolt)), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void ShareTheSpoilsTriggersWhenAnOpponentLoses()
        {
            var game = Start(4);
            var spoils = game.Resolve(0, Real("Share the Spoils"), "RC");
            game.ResolveStack();
            var before = game.Player(0).Library.Count;
            game.Player(1).Life = 0;
            game.Pass();
            game.ResolveStack();
            Assert.That(game.Player(0).Library.Count, Is.EqualTo(before - 1));
            // It leaves the game together with its owner, so nothing triggers then.
            game.Resolve(0, MockDecks.Card("Annex", "{U}", "Sorcery", "Gain control of target enchantment."), "U", On(game.Put(2, Real("Share the Spoils"))));
            game.Resolve(0, Doom, "B", On(spoils));
            before = game.Player(0).Library.Count;
            game.Player(2).Life = 0;
            game.Pass();
            game.ResolveStack();
            Assert.That((game.Player(0).Library.Count, game.State.LivingPlayers.Count()), Is.EqualTo((before, 2)));
        }

        // ---------------------------------------------------------------- Fblthp

        [Test]
        public void FblthpPlotsTheTopCardForItsManaCost()
        {
            var game = Start();
            var next = game.PutOnTop(0, Land());
            var bolt = game.PutOnTop(0, Bolt);
            game.Put(0, Real("Fblthp, Lost on the Range"));
            Assert.That(CanUse(game, 0, bolt, "Plot"), Is.False, "it has to be paid");
            game.GiveMana(0, "R");
            Assert.That(CanUse(game, 0, bolt, "Plot"), Is.True);
            game.Use(0, bolt, "Plot");
            Assert.That((bolt.Zone, game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 0, 0)));
            game.GiveMana(0, "RR");
            Assert.That((CanPlay(game, 0, bolt), CanUse(game, 0, next)), Is.EqualTo((false, false)), "not in the same turn, and lands cannot be plotted");
            // Only as a sorcery, although it is an instant.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            Assert.That(CanPlay(game, 0, bolt), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanPlay(game, 0, bolt), Is.True);
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, bolt.Zone), Is.EqualTo((37, ZoneType.Graveyard)));
        }

        [Test]
        public void FblthpPlotsOnlyAtTheTimeForASorcery()
        {
            var game = Start();
            var bolt = game.PutOnTop(0, Bolt);
            var fblthp = game.Put(0, Real("Fblthp, Lost on the Range"));
            game.Put(1, Drill);
            game.GiveMana(0, "RR");
            game.Cast(0, Insight, "U");
            Assert.That(CanUse(game, 0, bolt), Is.False, "something is on the stack");
            game.Resolve(0, Murder, "B", On(fblthp));
            game.GiveMana(0, "RRR");
            Assert.That(CanUse(game, 0, bolt), Is.False, "Fblthp is gone");
        }

        [Test]
        public void FblthpLeavesTheChoiceOfTwoPlotCosts()
        {
            var game = Start();
            var highway = game.PutOnTop(0, Real("Highway Robbery"));
            game.Put(0, Real("Fblthp, Lost on the Range"));
            game.GiveMana(0, "RC");
            // It costs {1}{R} itself, and so does its own plot ability.
            Assert.That(highway.Effective.Activated.Count(a => a.Text.StartsWith("Plot")), Is.EqualTo(2));
            Assert.That(CanUse(game, 0, highway, "Plot"), Is.True);
        }

        [Test]
        public void FblthpCountsXAsZeroAndBothHalves()
        {
            var game = Start();
            var blaze = game.PutOnTop(0, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target."));
            game.Put(0, Real("Fblthp, Lost on the Range"));
            game.GiveMana(0, "R");
            game.Use(0, blaze, "Plot");
            Assert.That(blaze.Zone, Is.EqualTo(ZoneType.Exile));
            var halves = game.PutOnTop(0, Halves);
            game.GiveMana(0, "CCCCG");
            Assert.That(CanUse(game, 0, halves), Is.False);
            game.GiveMana(0, "U");
            game.Use(0, halves, "Plot");
            Assert.That((halves.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Exile, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Submit(new CastSpell(0, halves.InstanceId, faceIndex: 0));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45), "either half, for nothing");
        }

        [Test]
        public void DocAurlockMakesOnlyPlottingFromTheHandCheaper()
        {
            var game = Start();
            game.Put(0, Real("Doc Aurlock, Grizzled Genius"));
            game.Put(0, Real("Fblthp, Lost on the Range"));
            var (held, top) = (game.Put(0, Real("Highway Robbery"), ZoneType.Hand), game.PutOnTop(0, Real("Highway Robbery")));
            game.GiveMana(0, "R");
            Assert.That((CanUse(game, 0, held, "Plot"), CanUse(game, 0, top, "Plot")), Is.EqualTo((true, false)));
        }

        // ---------------------------------------------------------------- Maralen

        [Test]
        public void MaralenCastsACheapEnoughSpellOfThisTurn()
        {
            var game = Start(3);
            var (bear, bolt) = (game.PutOnTop(1, TestGame.Bear), game.PutOnTop(1, Bolt));
            var maralen = game.Resolve(0, Real("Maralen, Fae Ascendant"), "BGUCC");
            game.ResolveStack("P1");
            Assert.That((bear.Zone, bolt.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            // Maralen is an Elf and a Faerie, but only one creature.
            Assert.That((CanPlay(game, 0, bolt), CanPlay(game, 0, bear)), Is.EqualTo((true, false)));
            var elf = game.Put(0, Creature("Guide", "{G}", 1, 1, "Elf"));
            Assert.That(CanPlay(game, 0, bear), Is.True);
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.ControllerId, CanPlay(game, 0, bolt)), Is.EqualTo((ZoneType.Battlefield, 0, false)), "once each turn");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((maralen.Zone, elf.Zone, bolt.Zone, CanPlay(game, 0, bolt)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Exile, false)), "only cards of this turn");
        }

        [Test]
        public void MaralenTriggersForEachElfAndFaerieThatEntersWithHer()
        {
            var game = Start(2);
            var before = game.Player(1).Library.Count;
            var cards = new[] { game.Put(0, Real("Maralen, Fae Ascendant"), ZoneType.Graveyard), game.Put(0, Creature("Guide", "{G}", 1, 1, "Elf"), ZoneType.Graveyard), game.Put(0, Creature("Imp", "{U}", 1, 1, "Faerie"), ZoneType.Graveyard) };
            game.Resolve(0, MockDecks.Card("Rise", "{B}", "Sorcery", "Return all creature cards from your graveyard to the battlefield."), "B");
            Finish(game);
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Battlefield));
            Assert.That(game.Player(1).Library.Count, Is.EqualTo(before - 6));
        }

        [Test]
        public void MaralenJudgesTheHalfThatIsCast()
        {
            var game = Start(2);
            Put(game, 0, 2, i => Creature("Guide" + i, "{G}", 1, 1, "Elf"));
            var (halves, blaze) = (game.PutOnTop(1, Halves), game.PutOnTop(1, MockDecks.Card("Blaze", "{X}{R}", "Sorcery", "Blaze deals X damage to any target.")));
            game.Resolve(0, Real("Maralen, Fae Ascendant"), "BGUCC");
            game.ResolveStack();
            Assert.That(halves.ManaValue, Is.EqualTo(6));
            Assert.That(CanPlay(game, 0, halves), Is.True, "each half has mana value 3, as many as there are Elves and Faeries");
            game.Submit(new CastSpell(0, blaze.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, blaze.Zone), Is.EqualTo((40, ZoneType.Graveyard)), "X is 0");
        }

        // ---------------------------------------------------------------- Havengul Lich

        [Test]
        public void HavengulLichCastsFromAnyGraveyardAndLearnsAbilities()
        {
            var game = Start();
            var lich = game.Put(0, Real("Havengul Lich"));
            var elf = game.Put(1, MockDecks.Card("Tapper", "{G}", "Creature — Elf", "{T}: Add {G}.\n{2}: Draw a card.\nWhenever Tapper attacks, you gain 1 life.", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            game.Use(0, lich, "You may cast", On(elf));
            game.ResolveStack();
            Assert.That(lich.Effective.Activated.Count, Is.EqualTo(1), "nothing until it is cast");
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, elf.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((elf.Zone, lich.Effective.Activated.Count, ManaActions(game, 0, lich).Count), Is.EqualTo((ZoneType.Stack, 2, 1)), "the ability resolves before the spell");
            game.ResolveStack();
            Assert.That((elf.Zone, elf.ControllerId, elf.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
            game.GiveMana(0, "CC");
            game.Use(0, lich, "Draw a card");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((lich.Effective.Activated.Count, ManaActions(game, 0, lich).Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void HavengulLichLearnsAlsoFromACounteredSpell()
        {
            var game = Start();
            var lich = game.Put(0, Real("Havengul Lich"));
            var tapper = game.Put(0, MockDecks.Card("Drawer", "{G}", "Creature — Elf", "{2}: Draw a card.", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            game.Use(0, lich, "You may cast", On(tapper));
            game.ResolveStack();
            CastFrom(game, 0, tapper, "G");
            game.Resolve(0, Denial, "U", On(tapper));
            Assert.That((tapper.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack();
            Assert.That(lich.Effective.Activated.Count, Is.EqualTo(2));
            // It is a new card now, so it cannot be cast once more.
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, tapper), Is.False);
        }

        [Test]
        public void HavengulLichFollowsTheUsualTimesAndTheSameCard()
        {
            var game = Start();
            var lich = game.Put(0, Real("Havengul Lich"));
            var tapper = game.Put(0, MockDecks.Card("Drawer", "{G}", "Creature — Elf", "{2}: Draw a card.", 1, 1), ZoneType.Graveyard);
            game.GiveMana(0, "C");
            game.Use(0, lich, "You may cast", On(tapper));
            game.ResolveStack();
            game.Cast(0, Insight, "U");
            game.GiveMana(0, "G");
            Assert.That(CanPlay(game, 0, tapper), Is.False, "not while something is on the stack");
            game.ResolveStack();
            Assert.That(CanPlay(game, 0, tapper), Is.True);
            // From the hand it is not "it" any more.
            game.Resolve(0, Recall, "U", On(tapper));
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, tapper.InstanceId));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(lich.Effective.Activated.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- The Tomb of Aclazotz

        private static CardInstance PutTomb(TestGame game)
        {
            var journal = game.Put(0, Faces("Tarrian's Journal"));
            game.GiveMana(0, "CC");
            game.Use(0, journal, "Transform");
            game.ResolveStack();
            Assert.That(journal.Name, Is.EqualTo("The Tomb of Aclazotz"));
            journal.IsTapped = false;
            return journal;
        }

        [Test]
        public void TheTombOfAclazotzMakesVampiresThatDoNotComeBack()
        {
            var game = Start();
            var tomb = PutTomb(game);
            var (bear, other) = (game.Put(0, TestGame.Bear, ZoneType.Graveyard), game.Put(0, Creature("Farmer", "{W}", 1, 1, "Human"), ZoneType.Graveyard));
            game.Use(0, tomb, "You may cast");
            game.ResolveStack();
            game.GiveMana(0, "GCW");
            Assert.That((CanPlay(game, 0, bear), CanPlay(game, 0, other)), Is.EqualTo((true, true)), "it is chosen when it is cast");
            game.Submit(new CastSpell(0, bear.InstanceId));
            Assert.That((bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear")), Is.EqualTo((true, true)), "the spell is one already");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.GetCounters("finality"), bear.Effective.HasType("Vampire"), bear.Effective.HasType("Bear")), Is.EqualTo((ZoneType.Battlefield, 1, true, true)));
            Assert.That(CanPlay(game, 0, other), Is.False, "one creature spell for each time");
            game.Resolve(0, Murder, "B", On(bear));
            Assert.That((bear.Zone, bear.Effective.HasType("Vampire")), Is.EqualTo((ZoneType.Exile, false)));
        }

        [Test]
        public void TheTombOfAclazotzCanBeUsedTwice()
        {
            var game = Start();
            var tomb = PutTomb(game);
            var bears = Put(game, 0, 3, i => Creature("Friend" + i, "{G}", 1, 1), ZoneType.Graveyard);
            game.Use(0, tomb, "You may cast");
            game.ResolveStack();
            tomb.IsTapped = false;
            game.Use(0, tomb, "You may cast");
            game.ResolveStack();
            game.GiveMana(0, "GGG");
            foreach (var bear in bears.Take(2))
            {
                Assert.That(CanPlay(game, 0, bear), Is.True, bear.Name);
                game.Submit(new CastSpell(0, bear.InstanceId));
                game.ResolveStack();
                Assert.That((bear.Zone, bear.GetCounters("finality")), Is.EqualTo((ZoneType.Battlefield, 1)));
            }
            Assert.That(CanPlay(game, 0, bears[2]), Is.False);
        }

        [Test]
        public void TheTombOfAclazotzStandsBesideOtherPermissions()
        {
            var game = Start();
            var (tomb, chainer) = (PutTomb(game), game.Put(0, Real("Chainer, Nightmare Adept")));
            var bears = Put(game, 0, 3, i => Creature("Friend" + i, "{G}", 1, 1), ZoneType.Graveyard);
            game.Put(0, Glow, ZoneType.Hand);
            game.Use(0, tomb, "You may cast");
            game.ResolveStack();
            game.Use(0, chainer, "You may cast");
            Finish(game);
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, bears[0].InstanceId));
            Assert.That(game.Options, Has.Some.Contains("The Tomb of Aclazotz").And.Some.Contains("Chainer, Nightmare Adept"));
            game.Say("Chainer");
            game.ResolveStack();
            Assert.That((bears[0].Zone, bears[0].GetCounters("finality"), bears[0].HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Battlefield, 0, true)));
            game.Submit(new CastSpell(0, bears[1].InstanceId));
            game.ResolveStack();
            Assert.That((bears[1].Zone, bears[1].GetCounters("finality"), CanPlay(game, 0, bears[2])), Is.EqualTo((ZoneType.Battlefield, 1, false)));
        }

        [Test]
        public void ChainerCastsOneCreatureEachTime()
        {
            var game = Start();
            var chainer = game.Put(0, Real("Chainer, Nightmare Adept"));
            var bears = Put(game, 0, 2, i => Creature("Friend" + i, "{G}", 1, 1), ZoneType.Graveyard);
            game.Put(0, Glow, ZoneType.Hand);
            game.Use(0, chainer, "You may cast");
            Finish(game);
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, bears[0].InstanceId));
            game.ResolveStack();
            Assert.That((bears[0].Zone, CanPlay(game, 0, bears[1])), Is.EqualTo((ZoneType.Battlefield, false)));
        }

        [Test]
        public void CourtOfLocthwainGivesOneFreeSpellToTheMonarch()
        {
            var game = Start(2);
            game.Resolve(0, Real("Court of Locthwain"), "BBCC");
            game.ResolveStack();
            var cards = new List<CardInstance>();
            for (var i = 0; i < 2; i++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                cards.Add(game.PutOnTop(1, Growth));
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
            }
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, CanPlay(game, 0, cards[1])), Is.EqualTo((41, false)), "the other one has to be paid");
            game.GiveMana(0, "B");
            Assert.That(CanPlay(game, 0, cards[1]), Is.True, "with any mana");
        }

        // ---------------------------------------------------------------- Gale

        [Test]
        public void GaleCastsTheOtherKindFromTheGraveyard()
        {
            var game = Start();
            game.Put(0, Real("Gale, Waterdeep Prodigy"));
            var (growth, insight) = (game.Put(0, Growth, ZoneType.Graveyard), game.Put(0, Insight, ZoneType.Graveyard));
            game.Put(1, Growth, ZoneType.Graveyard);
            var bolt = game.Cast(0, Bolt, "R", At(1));
            Assert.That(game.Options.Count(o => o.Contains("Growth")), Is.EqualTo(1), "a sorcery card of your own");
            Assert.That(game.Options.Any(o => o.Contains("Insight")), Is.False, "Bolt is an instant itself");
            game.Say("Growth");
            game.GiveMana(0, "G");
            game.PassAround();
            game.Say("Cast Growth");
            // It is cast in the middle of the ability, although it is a sorcery, and has to be paid.
            Assert.That((growth.Zone, bolt.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Stack, ZoneType.Stack, 0)));
            Assert.That(game.State.PendingChoice, Is.Null, "it was not cast from the hand");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, growth.Zone, bolt.Zone, insight.Zone), Is.EqualTo((41, ZoneType.Exile, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void GaleExilesOnlyWhatWouldGoToTheGraveyard()
        {
            var game = Start();
            game.Put(0, Real("Gale, Waterdeep Prodigy"));
            var (first, second) = (game.Put(0, Growth, ZoneType.Graveyard), game.Put(0, MockDecks.Card("Bloom", "{G}", "Sorcery", "You gain 2 life."), ZoneType.Graveyard));
            foreach (var (card, answer, zone) in new[] { (first, Denial, ZoneType.Exile), (second, Remand, ZoneType.Hand) })
            {
                game.Cast(0, Bolt, "R", At(1));
                game.Say(card.Name);
                game.GiveMana(0, "G");
                game.PassAround();
                game.Say("Cast " + card.Name);
                var response = game.Put(1, answer, ZoneType.Hand);
                game.GiveMana(1, "U");
                game.Pass();
                game.Submit(new CastSpell(1, response.InstanceId, targets: new[] { On(card) }));
                game.ResolveStack();
                Assert.That(card.Zone, Is.EqualTo(zone), answer.Name);
            }
        }

        [Test]
        public void GaleNeedsASpellFromTheHand()
        {
            var game = Start();
            game.Put(0, Real("Gale, Waterdeep Prodigy"));
            game.Put(0, Growth, ZoneType.Graveyard);
            var again = game.Put(0, MockDecks.Card("Echo", "{R}", "Instant", "Echo deals 1 damage to any target.\nFlashback {R}"), ZoneType.Graveyard);
            CastFrom(game, 0, again, "R", At(1));
            Assert.That((game.State.PendingChoice == null, game.State.Stack.Count), Is.EqualTo((true, 1)));
            game.ResolveStack();
            // Nothing has to be chosen.
            game.Cast(0, Bolt, "R", At(1));
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Choose(1);
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        // ---------------------------------------------------------------- Surge to Victory

        [Test]
        public void SurgeToVictoryCastsACopyForEachCreatureThatHits()
        {
            var game = Start(3);
            var bears = Put(game, 0, 2, i => Creature("Friend" + i, "{G}", 1, 1));
            game.Put(0, MockDecks.Card("Archmage", "{U}", "Creature — Wizard", "Whenever you cast or copy an instant or sorcery spell, you gain 1 life.", 0, 4));
            var bolt = game.Put(0, MockDecks.Card("Big Bolt", "{2}{R}", "Instant", "Big Bolt deals 3 damage to any target."), ZoneType.Graveyard);
            game.Resolve(0, Real("Surge to Victory"), "RRCCCC", On(bolt));
            game.ResolveStack();
            Assert.That((bolt.Zone, bears[0].Power, bears[0].Toughness), Is.EqualTo((ZoneType.Exile, 4, 1)));
            var life = game.Player(0).Life;
            Assert.That(game.Player(1).Life, Is.EqualTo(40), "nothing is cast yet");
            game.Attack((bears[0], At(1)), (bears[1], At(2)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            Answer(game, "Cast", "P1");
            // 4 damage each, and twice 3 more. Making the copies is no copying of spells, only casting them counts.
            Assert.That((game.Player(1).Life + game.Player(2).Life, game.Player(0).Life, bolt.Zone), Is.EqualTo((80 - 8 - 6, life + 2, ZoneType.Exile)));
            Assert.That(game.State.Players.Sum(p => p.Graveyard.Concat(p.Exile).Concat(p.Hand).Count(c => c.Name == "Big Bolt")), Is.EqualTo(1), "the copies are gone");
        }

        [Test]
        public void SurgeToVictoryNeedsTheExiledCard()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var growth = game.Put(0, Growth, ZoneType.Graveyard);
            game.Resolve(0, Real("Surge to Victory"), "RRCCCC", On(growth));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3));
            game.Engine.MoveCard(growth, ZoneType.Graveyard);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life, game.State.PendingChoice == null), Is.EqualTo((37, 40, true)));
        }

        // ---------------------------------------------------------------- Triple Triad

        [Test]
        public void TripleTriadGivesYourCardAndThoseBelowIt()
        {
            var game = Start(4);
            game.Put(0, Real("Triple Triad"));
            game.AdvanceTo(TurnStep.EndStep, 3);
            var cards = new[] { game.PutOnTop(0, Creature("Three", "{2}{G}", 3, 3)), game.PutOnTop(1, Creature("Two", "{1}{G}", 2, 2)), game.PutOnTop(2, Creature("Also Three", "{2}{G}", 3, 3)), game.PutOnTop(3, Land()) };
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            Assert.That(cards.Select(c => CanPlay(game, 0, c)), Is.EqualTo(new[] { true, true, false, true }));
            game.Submit(new PlayLand(0, cards[3].InstanceId));
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.ResolveStack();
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            game.ResolveStack();
            Assert.That(new[] { cards[0], cards[1], cards[3] }.Select(c => (c.Zone, c.ControllerId)), Is.All.EqualTo((ZoneType.Battlefield, 0)));
            var land = game.Put(0, Land(), ZoneType.Hand);
            Assert.That(CanPlay(game, 0, land), Is.False, "it was the land for the turn");
        }

        [Test]
        public void TripleTriadEndsWithTheTurnAndKeepsTheUsualTimes()
        {
            var game = Start(2);
            game.Put(0, Real("Triple Triad"));
            game.AdvanceTo(TurnStep.EndStep, 1);
            var (mine, bolt, blaze) = (game.PutOnTop(0, Creature("Three", "{2}{G}", 3, 3)), game.PutOnTop(1, Bolt), (CardInstance)null);
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((CanPlay(game, 0, mine), CanPlay(game, 0, bolt)), Is.EqualTo((false, true)), "only the instant");
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That((CanPlay(game, 0, mine), CanPlay(game, 0, bolt)), Is.EqualTo((false, false)));
            // X is 0 for the mana value, so it is less than 1 but not less than a land's 0.
            blaze = game.PutOnTop(1, MockDecks.Card("Blaze", "{X}{X}", "Instant", "Blaze deals X damage to any target."));
            var land = game.PutOnTop(0, Land());
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((CanPlay(game, 0, land), CanPlay(game, 0, blaze)), Is.EqualTo((true, false)));
        }

        // ---------------------------------------------------------------- The Omenkeel

        [Test]
        public void TheOmenkeelTakesLandsFromALibrary()
        {
            var game = Start(2);
            var ship = game.Put(0, MockDecks.Card("Skiff", "{2}", "Artifact — Vehicle", "Crew 1", 3, 3));
            var driver = game.Put(0, Creature("Driver", "{W}", 1, 1, "Human"));
            var omen = game.Put(0, MockDecks.Card("Raft", "{2}", "Artifact", "Whenever a Vehicle you control deals combat damage to a player, that player exiles that many cards from the top of their library. " +
                "You may play lands from among those cards for as long as they remain exiled."));
            Assert.That(omen.Face.Behavior.UnimplementedLines, Is.Empty);
            var cards = new[] { game.PutOnTop(1, Land("Third")), game.PutOnTop(1, Growth), game.PutOnTop(1, Land("First")) };
            var next = game.PutOnTop(1, Land("Fourth"));
            game.Engine.MoveCard(next, ZoneType.Graveyard);
            game.Use(0, ship, "Crew");
            Answer(game, "Driver");
            game.ResolveStack();
            game.Attack((ship, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(cards.Select(c => c.Zone), Is.All.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "GGG");
            Assert.That(cards.Select(c => CanPlay(game, 0, c)), Is.EqualTo(new[] { true, false, true }));
            game.Submit(new PlayLand(0, cards[2].InstanceId));
            Assert.That(CanPlay(game, 0, cards[0]), Is.False, "no additional land");
            // Also without it, for as long as the cards are there.
            game.Engine.MoveCard(omen, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanPlay(game, 1, cards[0]), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((driver.Zone, CanPlay(game, 0, cards[0]), CanPlay(game, 0, cards[1])), Is.EqualTo((ZoneType.Battlefield, true, false)));
        }

        // ---------------------------------------------------------------- Emrakul

        [Test]
        public void EmrakulLendsALandItsManaUntilItIsCast()
        {
            var game = Start();
            var (land, emrakul) = (game.Put(1, Land()), game.Put(0, Real("Emrakul, the Exigent Doom"), ZoneType.Hand));
            var mine = game.Put(0, Land("Mine"));
            game.GiveMana(0, "CCC");
            game.Use(0, emrakul, "Target land gains", On(mine));
            game.ResolveStack();
            Assert.That((emrakul.Zone, ManaActions(game, 0, mine).Count), Is.EqualTo((ZoneType.Exile, 2)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(ManaActions(game, 0, mine).Count, Is.EqualTo(2), "in later turns as well");
            // The land can still help to cast it.
            Assert.That(emrakul.Face.ManaCost.ManaValue, Is.GreaterThan(2));
            game.GiveMana(0, new string('C', emrakul.Face.ManaCost.ManaValue - 2));
            Assert.That(CanPlay(game, 0, emrakul), Is.False);
            TakeMana(game, 0, mine, isLast: true);
            game.Submit(new CastSpell(0, emrakul.InstanceId));
            Assert.That(ManaActions(game, 0, mine).Count, Is.EqualTo(0), "it is tapped");
            game.ResolveStack();
            Assert.That((emrakul.Zone, mine.IsTapped, ManaActions(game, 0, mine).Count, land.Zone), Is.EqualTo((ZoneType.Battlefield, false, 1, ZoneType.Battlefield)), "casting it untaps the lands");
        }

        [Test]
        public void EmrakulLeavesTheManaWhenItIsNotCast()
        {
            var game = Start();
            var (land, emrakul) = (game.Put(0, Land()), game.Put(0, Real("Emrakul, the Exigent Doom"), ZoneType.Hand));
            game.GiveMana(0, "CCC");
            game.Use(0, emrakul, "Target land gains", On(land));
            game.ResolveStack();
            game.Engine.MoveCard(emrakul, ZoneType.Hand);
            game.GiveMana(0, new string('C', emrakul.Face.ManaCost.ManaValue));
            game.Submit(new CastSpell(0, emrakul.InstanceId));
            game.ResolveStack();
            Assert.That((emrakul.Zone, ManaActions(game, 0, land).Count), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        // ---------------------------------------------------------------- Special actions

        [Test]
        public void SuspendingNeedsTheTimeAndTheRightToCast()
        {
            var game = Start(2);
            var refrain = game.Put(0, Real("Rousing Refrain"), ZoneType.Hand);
            game.GiveMana(0, "RCCCCC");
            Assert.That(CanUse(game, 0, refrain, "Suspend"), Is.True);
            game.Cast(0, Insight, "U");
            Assert.That(CanUse(game, 0, refrain, "Suspend"), Is.False, "a sorcery cannot be cast now");
            game.Put(0, MockDecks.Card("Haste Now", "{U}", "Enchantment", "You may cast spells as though they had flash."));
            Assert.That(CanUse(game, 0, refrain, "Suspend"), Is.True);
            game.ResolveStack();
            game.Put(1, MockDecks.Card("Silence All", "{W}", "Enchantment", "Your opponents can't cast sorcery spells."));
            Assert.That(CanUse(game, 0, refrain, "Suspend"), Is.False);
        }

        [Test]
        public void SplitSecondAllowsSpecialActions()
        {
            var game = Start(2);
            var (rock, plan) = (game.Put(0, Rock), game.Put(0, MockDecks.Card("Plan", "{3}{U}", "Instant", "Draw two cards.\nForetell {1}{U}"), ZoneType.Hand));
            var grip = game.Put(1, Real("Krosan Grip"), ZoneType.Hand);
            game.GiveMana(1, "GCC");
            game.Pass();
            game.Submit(new CastSpell(1, grip.InstanceId, targets: new[] { On(rock) }));
            game.Pass();
            game.GiveMana(0, "CCUUUU");
            Assert.That((CanPlay(game, 0, plan), CanUse(game, 0, plan, "Foretell")), Is.EqualTo((false, true)));
            game.Use(0, plan, "Foretell");
            Assert.That((plan.Zone, plan.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
        }

        // ---------------------------------------------------------------- "That card" is not the creature that grows

        [Test]
        public void CaitSithCountsTheExiledCard()
        {
            var game = Start(2);
            game.Put(0, Real("Cait Sith, Fortune Teller"));
            var bear = game.Put(0, TestGame.Bear);
            game.PutOnTop(0, MockDecks.Card("Big", "{4}{G}", "Sorcery", "You gain 1 life."));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            Answer(game, "Keep", "on top", "Bear");
            Assert.That(bear.Power, Is.EqualTo(7));
        }

        [Test]
        public void TavernBrawlerCountsTheExiledCard()
        {
            var game = Start(2);
            game.Put(0, Real("Tavern Brawler"));
            var hero = game.Put(0, Creature("Hero", "{1}{G}", 2, 2), isCommander: true);
            game.AdvanceTo(TurnStep.EndStep, 1);
            var card = game.PutOnTop(0, MockDecks.Card("Big", "{4}{G}", "Sorcery", "You gain 1 life."));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "GCCCC");
            Assert.That((card.Zone, hero.Power, CanPlay(game, 0, card)), Is.EqualTo((ZoneType.Exile, 7, true)));
        }
    }
}

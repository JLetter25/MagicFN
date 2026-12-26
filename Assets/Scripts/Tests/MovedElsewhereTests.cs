using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Cards that were milled, discarded, destroyed or sacrificed, but went somewhere else than usual, because of Rest in Peace and the like
    /// (400.7j, 701.9c, 701.17c). The texts are the official ones.
    /// </summary>
    public sealed class MovedElsewhereTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);
        private static IGameEffects Effects(TestGame game) => game.Engine;
        private static int Counters(CardInstance card, string type = CounterType.PlusOnePlusOne) => card.GetCounters(type);
        private static CardDefinition Meadow => MockDecks.Card("Meadow", "", "Land", "{T}: Add {C}.");
        private static CardDefinition Beetle => MockDecks.Creature("Beetle", "{G}", "Insect", 1, 1);
        private static CardDefinition Healing => MockDecks.Card("Healing", "{W}", "Instant", "You gain 3 life.");
        private static CardDefinition Wild => MockDecks.Card("Wild", "{4}{R}", "Instant", "You gain 5 life.\nMadness {R}");

        private static TestGame Start(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        /// <summary>Answers each question with the first of these texts that is possible, and with the last option otherwise.</summary>
        private static void Answer(TestGame game, params string[] texts)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null)
                {
                    game.Pass();
                    continue;
                }
                var fitting = texts.Select(t => game.Options.ToList().FindIndex(o => o.Contains(t))).Where(n => n >= 0).ToList();
                game.Choose(fitting.Count > 0 ? fitting[0] : game.Options.Count - 1);
            }
        }

        // ---------------------------------------------------------------- Milled

        [TestCase("Rest in Peace")]
        [TestCase("Dauthi Voidwalker")]
        [TestCase(null)]
        public void AMilledLandIsTakenFromWhereverItWent(string exiler)
        {
            var game = Start();
            var six = game.Put(0, Real("Six"));
            if (exiler != null) game.Put(1, Real(exiler));
            var (land, bear) = (game.PutOnTop(0, Meadow), game.PutOnTop(0, TestGame.Bear));
            game.Attack((six, At(1)));
            game.ResolveStack();
            Assert.That(land.Zone, Is.EqualTo(exiler == null ? ZoneType.Graveyard : ZoneType.Exile));
            game.Say("Meadow");
            Assert.That((land.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, exiler == null ? ZoneType.Graveyard : ZoneType.Exile)));
        }

        [Test]
        public void ACardThatIsShuffledBackCannotBeFound()
        {
            var game = Start();
            // The total mana value of those cards: 2 for the Bear, and nothing for the Colossus, which nobody can see any more.
            var orb = game.Put(0, Real("Palantír of Orthanc"));
            Effects(game).AddCounters(orb.InstanceId, "influence", 1);
            var (colossus, bear) = (game.PutOnTop(0, Real("Blightsteel Colossus")), game.PutOnTop(0, TestGame.Bear));
            game.AdvanceTo(TurnStep.EndStep);
            Answer(game, "on top", "Keep", "Let them mill");
            Assert.That((colossus.Zone, bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Library, ZoneType.Graveyard, 38)));
        }

        [Test]
        public void GristCountsAnInsectThatIsExiled()
        {
            var game = Start();
            var grist = game.Put(0, Real("Grist, the Hunger Tide"));
            game.Put(1, Real("Leyline of the Void"));
            game.PutOnTop(0, TestGame.Bear);
            var beetles = Enumerable.Range(0, 2).Select(_ => game.PutOnTop(0, Beetle)).ToList();
            var before = Counters(grist, CounterType.Loyalty);
            game.Submit(new ActivateAbility(0, grist.InstanceId, 0));
            game.ResolveStack();
            // Three times, and a counter for each of the two Insects besides the one for the ability itself.
            Assert.That((beetles.All(b => b.Zone == ZoneType.Exile), game.Named(0, "Insect").Count, Counters(grist, CounterType.Loyalty) - before), Is.EqualTo((true, 3, 3)));
        }

        [Test]
        public void GrindstoneGoesOnForCardsThatAreExiled()
        {
            var game = Start();
            var stone = game.Put(0, Real("Grindstone"));
            game.Put(0, Real("Rest in Peace"));
            game.PutOnTop(1, Meadow);
            game.PutOnTop(1, Meadow);
            for (var i = 0; i < 4; i++) game.PutOnTop(1, TestGame.Bear);
            var before = game.Player(1).Library.Count;
            game.GiveMana(0, "CCC");
            game.Use(0, stone, "mills", At(1));
            game.ResolveStack();
            Assert.That(before - game.Player(1).Library.Count, Is.EqualTo(6));
        }

        [Test]
        public void TabletOfDiscoveryLetsYouPlayWhatWasExiled()
        {
            var game = Start();
            game.Put(0, Real("Rest in Peace"));
            game.Put(1, Real("Bruvac the Grandiloquent"));
            // "If more than one card is milled ... you may play any of the milled cards that turn."
            var (land, healing) = (game.PutOnTop(0, Meadow), game.PutOnTop(0, Healing));
            game.Resolve(0, Real("Tablet of Discovery"), "CCR");
            game.ResolveStack();
            Assert.That((healing.Zone, land.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile)));
            game.Submit(new PlayLand(0, land.InstanceId));
            game.GiveMana(0, "W");
            game.Submit(new CastSpell(0, healing.InstanceId));
            game.ResolveStack();
            Assert.That((land.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, 43)));
        }

        [Test]
        public void ManyWaysToTakeMilledCardsFindThemInExile()
        {
            // Smuggler's Surprise takes up to two, and Zoological Study has to take a creature.
            var game = Start();
            game.Put(1, Real("Rest in Peace"));
            var (land, bear, healing) = (game.PutOnTop(0, Meadow), game.PutOnTop(0, TestGame.Bear), game.PutOnTop(0, Healing));
            var surprise = game.Put(0, Real("Smuggler's Surprise"), ZoneType.Hand);
            game.GiveMana(0, "GCC");
            game.Submit(new CastSpell(0, surprise.InstanceId, modes: new[] { 0 }));
            game.ResolveStack();
            game.Say("Meadow", "Bear");
            Assert.That((land.Zone, bear.Zone, healing.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, ZoneType.Exile)));

            var beetle = game.PutOnTop(0, Beetle);
            var study = game.Put(0, RealTwoFacedCards.Real("Monster Manual"), ZoneType.Hand);
            game.GiveMana(0, "CCG");
            game.Submit(new CastSpell(0, study.InstanceId, faceIndex: 1));
            game.ResolveStack();
            Finish(game);
            Assert.That(beetle.Zone, Is.EqualTo(ZoneType.Hand));

            // Gyruda takes from everybody.
            var whale = game.PutOnTop(1, MockDecks.Creature("Whale", "{4}{U}{U}", "Whale", 6, 6));
            game.Resolve(0, Real("Gyruda, Doom of Depths"), "CCCCUU");
            Answer(game, "Whale");
            Assert.That((whale.Zone, whale.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0)));
        }

        // ---------------------------------------------------------------- Milled to pay for something, or instead of damage

        [Test]
        public void MillingAsACostIsMillingToo()
        {
            var game = Start();
            var mothman = game.Put(0, Real("The Wise Mothman"));
            game.Put(0, Real("The Water Crystal"));
            var millikin = game.Put(1, Real("Millikin"));
            for (var i = 0; i < 5; i++) game.PutOnTop(1, Healing);
            game.Main(1);
            // One for the draw step.
            var before = game.Player(1).Library.Count;
            game.Use(1, millikin, "Mill");
            // One card and four more. "Millikin's ability is not a mana ability. Players can respond to it."
            Assert.That((before - game.Player(1).Library.Count, game.State.Stack.Count, game.Player(1).ManaPool.Total), Is.EqualTo((5, 1, 0)));
            Answer(game, "Mothman");
            Assert.That((Counters(mothman), game.Player(1).ManaPool.Total), Is.EqualTo((1, 1)));
        }

        [Test]
        public void AngelOfSufferingMills()
        {
            var game = Start();
            var (angel, mothman) = (game.Put(0, Real("Angel of Suffering")), game.Put(0, Real("The Wise Mothman")));
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Healing);
            game.Main(1);
            game.Resolve(1, MockDecks.Card("Jolt", "{R}", "Instant", "Jolt deals 2 damage to any target."), "R", At(0));
            Answer(game, "Mothman");
            Assert.That((game.Player(0).Life, game.Player(0).Graveyard.Count, Counters(mothman), Counters(angel)), Is.EqualTo((40, 4, 1, 0)));
        }

        // ---------------------------------------------------------------- Discarded

        [TestCase("Leyline of the Void")]
        [TestCase(null)]
        public void ADiscardedCardCountsWhereverItWent(string exiler)
        {
            var game = Start(3);
            if (exiler != null) game.Put(0, Real(exiler));
            for (var i = 1; i < 3; i++) game.Put(i, TestGame.Bear, ZoneType.Hand);
            game.Resolve(0, Real("Syphon Mind"), "CCCB");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void WhatADiscardedCardWasIsKnownInExile()
        {
            var game = Start();
            game.Put(1, Real("Rest in Peace"));
            var windgrace = game.Put(0, Real("Lord Windgrace"));
            game.Put(0, Meadow, ZoneType.Hand);
            game.Submit(new ActivateAbility(0, windgrace.InstanceId, 0));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2), "a land card, so two cards");

            // A card with madness goes into exile as it is discarded.
            var vohar = game.Put(0, Real("Vohar, Vodalian Desecrator"));
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Put(0, Wild, ZoneType.Hand);
            game.Use(0, vohar, "Draw a card");
            game.PassAround();
            game.Say("Wild");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((41, 39)));
        }

        [Test]
        public void NobodyKnowsWhatWasPutOnTopOfALibrary()
        {
            var game = Start(3);
            game.Put(0, Real("Library of Leng"));
            var windgrace = game.Put(0, Real("Lord Windgrace"));
            var land = game.Put(0, Meadow, ZoneType.Hand);
            game.Submit(new ActivateAbility(0, windgrace.InstanceId, 0));
            game.ResolveStack();
            game.Say("top");
            game.ResolveStack();
            // It is drawn again, but not another card for a land (701.9c).
            Assert.That((land.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, 1)));

            // That a card was discarded is known all the same.
            game.Put(1, TestGame.Bear, ZoneType.Hand);
            game.Put(2, TestGame.Bear, ZoneType.Hand);
            game.Put(1, Real("Library of Leng"));
            var before = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Syphon Mind"), "CCCB");
            game.Say("top");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count - before, Is.EqualTo(2));
        }

        [TestCase("Malcolm, Alluring Scoundrel", "Rest in Peace", true)]
        [TestCase("Malcolm, Alluring Scoundrel", null, true)]
        [TestCase("Malcolm, Alluring Scoundrel", "Library of Leng", false)]
        public void MalcolmCastsTheDiscardedCardIfItCanBeFound(string name, string other, bool isCast)
        {
            var game = Start();
            var malcolm = game.Put(0, Real(name));
            Effects(game).AddCounters(malcolm.InstanceId, "chorus", 3);
            if (other != null) game.Put(0, Real(other));
            game.Put(0, Healing, ZoneType.Hand);
            game.Fight(malcolm, At(1));
            game.PassAround();
            Answer(game, "Healing", "on top");
            Assert.That(game.Player(0).Life, Is.EqualTo(isCast ? 43 : 40));
        }

        /// <summary>One of the triggers of a discarded card with madness is put on the stack last, so that it resolves first.</summary>
        /// <param name="first">What resolves first.</param>
        /// <param name="casts">Whether the card is cast for its madness cost.</param>
        [TestCase("Necropotence", true, ZoneType.Graveyard, 45)]
        [TestCase("Madness", true, ZoneType.Graveyard, 45)]
        [TestCase("Necropotence", false, ZoneType.Graveyard, 40)]
        [TestCase("Madness", false, ZoneType.Exile, 40)]
        public void NecropotenceExilesACardWithMadnessOnlyFromTheGraveyard(string first, bool casts, ZoneType zone, int life)
        {
            // "If you discard a card with madness and wish to cast it, Necropotence's ability won't exile that card. If you don't wish to cast it, you
            // choose whether it ends up exiled or in your graveyard."
            var game = Start();
            game.Put(0, Real("Necropotence"));
            var wild = game.Put(0, Wild, ZoneType.Hand);
            game.Resolve(0, MockDecks.Card("Toss", "{0}", "Sorcery", "Discard a card."), "");
            game.GiveMana(0, "R");
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.State.PendingChoice.Type == ChoiceType.TriggerOrder) game.Say(first == "Necropotence" ? "adness" : "Necropotence");
                else game.Say(casts ? "Cast Wild" : "Put it into your graveyard");
            }
            Assert.That((wild.Zone, game.Player(0).Life), Is.EqualTo((zone, life)));
        }

        [TestCase(false, ZoneType.Exile, ZoneType.Exile)]
        [TestCase(true, ZoneType.Library, ZoneType.Library)]
        public void WhatIsPutOnTopOfALibraryIsNotExiledFromTheGraveyard(bool hasLibrary, ZoneType first, ZoneType second)
        {
            // "If a discarded card isn't put into your graveyard ... it won't be exiled."
            var game = Start();
            if (hasLibrary) foreach (var player in new[] { 0, 1 }) game.Put(player, Real("Library of Leng"));
            game.Put(0, Real("Necropotence"));
            game.Put(0, Real("Tinybones, Bauble Burglar"));
            var (own, other) = (game.Put(0, TestGame.Bear, ZoneType.Hand), game.Put(1, Healing, ZoneType.Hand));
            game.Resolve(0, MockDecks.Card("Toss", "{0}", "Sorcery", "Each player discards a card."), "");
            Answer(game, "on top");
            Assert.That((own.Zone, other.Zone, other.GetCounters("stash")), Is.EqualTo((first, second, hasLibrary ? 0 : 1)));
        }

        [TestCase("Containment Construct")]
        [TestCase("Moonstone, Harsh Mistress")]
        [TestCase("Currency Converter")]
        [TestCase("Bag of Holding")]
        [TestCase("Tinybones, Bauble Burglar")]
        public void WhatWasNeverInAGraveyardIsNotExiledFromThere(string name)
        {
            var game = Start();
            var card = game.Put(0, Real(name));
            game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(name.StartsWith("Tinybones") ? 1 : 0, TestGame.Bear, ZoneType.Hand);
            game.Resolve(0, MockDecks.Card("Toss", "{0}", "Sorcery", "Each player discards a card."), "");
            game.PassAround();
            Assert.That((game.State.PendingChoice, bear.Zone, bear.GetCounters("stash")), Is.EqualTo(((PendingChoice)null, ZoneType.Exile, 0)));
            // It is not exiled with the card either, so none of these can do anything with it.
            game.GiveMana(0, "CCGG");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == bear.InstanceId), Is.False);
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ConspiracyTheoristFindsWhatWasNotCastForMadness()
        {
            var game = Start();
            game.Put(0, Real("Conspiracy Theorist"));
            var wild = game.Put(0, Wild, ZoneType.Hand);
            game.Resolve(0, MockDecks.Card("Toss", "{0}", "Sorcery", "Discard a card."), "");
            for (var i = 0; i < 12 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.Pass();
                else if (game.State.PendingChoice.Type == ChoiceType.TriggerOrder) game.Say("Conspiracy");
                else game.Say(game.Options.Any(o => o.StartsWith("Exile Wild")) ? "Exile Wild" : "Put it into your graveyard");
            }
            game.GiveMana(0, "CCCCR");
            Assert.That(wild.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(new CastSpell(0, wild.InstanceId));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
        }

        [Test]
        public void NothingIsKnownOfACardThatNobodyHasSeen()
        {
            var game = Start();
            var land = MockDecks.Card("Meadow", "", "Land", "{T}: Add {C}.");
            game.Put(0, Real("Bone Miser"));
            game.Put(0, Real("Library of Leng"));
            foreach (var card in new[] { land, TestGame.Bear, Healing }) game.Put(0, card, ZoneType.Hand);
            game.Resolve(0, MockDecks.Card("Toss", "{0}", "Sorcery", "Discard your hand."), "");
            game.Say("Healing");
            game.Say("Bear");
            game.Say("graveyard");
            // Bone Miser sees only the land. The other two are on top of the library, and the log does not say which ones they are.
            Assert.That((game.State.Stack.Count, string.Join(" ", game.Player(0).Library.Take(2).Select(c => c.Name))), Is.EqualTo((1, "Bear Healing")));
            game.ResolveStack();
            Assert.That((game.Player(0).ManaPool[ManaType.B], game.Named(0, "Zombie").Count, game.Player(0).Hand.Count), Is.EqualTo((2, 0, 0)));
            var log = game.Engine.Log.Single(l => l.Contains("discards"));
            Assert.That((log.Contains("Meadow"), log.Contains("Bear"), log.Contains("Healing")), Is.EqualTo((true, false, false)));
        }

        // ---------------------------------------------------------------- Dredge

        [TestCase(false, 5, 1)]
        [TestCase(true, 10, 1)]
        public void DredgingIsMilling(bool isDoubled, int milled, int counters)
        {
            // "You may instead mill N cards and return this card from your graveyard to your hand." (702.52a)
            var game = Start();
            var mothman = game.Put(1, Real("The Wise Mothman"));
            if (isDoubled) game.Put(1, Real("Bruvac the Grandiloquent"));
            var imp = game.Put(0, Real("Stinkweed Imp"), ZoneType.Graveyard);
            for (var i = 0; i < 12; i++) game.PutOnTop(0, Healing);
            game.Resolve(0, MockDecks.Card("Peek", "{0}", "Sorcery", "Draw a card."), "");
            Answer(game, "Dredge", "Mothman");
            Assert.That((imp.Zone, game.Player(0).Graveyard.Count(c => c.Name == "Healing"), Counters(mothman)), Is.EqualTo((ZoneType.Hand, milled, counters)));
        }

        // ---------------------------------------------------------------- Destroyed and sacrificed

        [TestCase("Rest in Peace")]
        [TestCase("Pulmonic Sliver")]
        [TestCase(null)]
        public void ADestroyedCreatureCountsWhereverItWent(string other)
        {
            var game = Start();
            var sliver = MockDecks.Creature("Sliver", "{G}", "Sliver", 1, 1);
            var creatures = new[] { game.Put(0, sliver), game.Put(1, sliver), game.Put(1, TestGame.Bear) };
            if (other != null) game.Put(1, Real(other));
            game.Resolve(0, Real("Fumigate"), "CCCWW");
            for (var i = 0; i < 8 && game.State.PendingChoice != null; i++) game.Say("on top");
            Finish(game);
            Assert.That((creatures.All(c => c.Zone != ZoneType.Battlefield), game.Player(0).Life), Is.EqualTo((true, other == "Pulmonic Sliver" ? 44 : 43)));
        }

        [Test]
        public void ASacrificedCreatureCountsWhereverItWent()
        {
            var game = Start(3);
            var (colossus, bear) = (game.Put(1, Real("Blightsteel Colossus")), game.Put(2, TestGame.Bear));
            game.Resolve(0, Real("Syphon Flesh"), "CCCCB");
            Finish(game);
            // The Colossus is shuffled into the library, and was sacrificed all the same.
            Assert.That((colossus.Zone, bear.Zone, game.Named(0, "Zombie").Count), Is.EqualTo((ZoneType.Library, ZoneType.Graveyard, 2)));
        }
    }
}

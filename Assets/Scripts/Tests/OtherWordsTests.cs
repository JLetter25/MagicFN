using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Drawing something else, casting from exile, borrowed abilities, what mana was spent, control given away, and more, with the official text of cards.</summary>
    public sealed class OtherWordsTests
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

        /// <summary>Puts cards on top of a library, the first one on top.</summary>
        private static CardInstance[] Stack(TestGame game, int player, params CardDefinition[] cards) => cards.Reverse().Select(c => game.PutOnTop(player, c)).Reverse().ToArray();
        private static ZoneType[] Zones(params CardInstance[] cards) => cards.Select(c => c.Zone).ToArray();

        private static CastSpell FindCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().FirstOrDefault(a => a.CardId == card.InstanceId);
        private static bool CanCast(TestGame game, int player, CardInstance card) => FindCast(game, player, card) != null;
        private static bool CanPlayLand(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<PlayLand>().Any(a => a.CardId == card.InstanceId);

        private static void SetLoyalty(TestGame game, CardInstance card, int loyalty) => ((IGameEffects)game.Engine).AddCounters(card.InstanceId, "loyalty", loyalty - card.Loyalty);

        private static CardDefinition Divination => MockDecks.Card("Divination", "{2}{U}", "Sorcery", "Draw two cards.");

        // ---------------------------------------------------------------- Instead of drawing

        [Test]
        public void UnderrealmLichReplacesEachDrawAlone()
        {
            var game = Start();
            game.Put(0, Real("Underrealm Lich"));
            Stack(game, 0, Bolt, Rock, Glow, Kill, TestGame.Forest, Creature("Ox", "{2}", 2, 4));
            var drawn = game.State.History.Count(e => e.Type == TriggerType.DrawsCard);
            game.Resolve(0, Divination, "CCU");
            game.ResolveStack("Rock", "Ox");
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Rock", "Ox" }));
            Assert.That(game.Player(0).Graveyard.Select(c => c.Name), Is.EquivalentTo(new[] { "Bolt", "Glow", "Kill", "Forest", "Divination" }));
            Assert.That(game.State.History.Count(e => e.Type == TriggerType.DrawsCard), Is.EqualTo(drawn), "Nothing was drawn.");
        }

        [Test]
        public void AbundanceAsksForEachDraw()
        {
            var game = Start();
            game.Put(0, Real("Abundance"));
            Stack(game, 0, Bolt, TestGame.Forest, Rock);
            game.Resolve(0, Divination, "CCU");
            game.ResolveStack("Use Abundance", "Land", "Draw a card");
            while (game.State.PendingChoice != null) game.Choose(0); // The order of what goes to the bottom.
            Assert.That(game.Player(0).Hand.Select(c => c.Name), Is.EqualTo(new[] { "Forest", "Rock" }));
        }

        [Test]
        public void EruthExilesTwoCardsForEachDraw()
        {
            var game = Start();
            game.Put(0, Real("Eruth, Tormented Prophet"));
            var cards = Stack(game, 0, Bolt, Bolt, TestGame.Forest, Bolt, Rock);
            game.Resolve(0, Divination, "CCU");
            game.ResolveStack();
            Assert.That(Zones(cards), Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, ZoneType.Exile, ZoneType.Library }));
            game.GiveMana(0, "R");
            Assert.That((CanCast(game, 0, cards[0]), CanCast(game, 0, cards[3]), CanPlayLand(game, 0, cards[2])), Is.EqualTo((true, true, true)));
            Assert.That(game.Player(0).Hand, Is.Empty);
        }

        [Test]
        public void ReplacedDrawsDoNotLoseTheGameWithAnEmptyLibrary()
        {
            var game = Start();
            game.Put(0, Real("Underrealm Lich"));
            foreach (var card in game.Player(0).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.Resolve(0, Divination, "CCU");
            game.ResolveStack();
            Assert.That(game.Player(0).HasLost, Is.False);
        }

        // ---------------------------------------------------------------- Cast from elsewhere

        [Test]
        public void SomeCardsCanBeCastFromExile()
        {
            foreach (var (name, mana, fromGraveyard) in new[] { ("Eternal Scourge", "CCC", false), ("Misthollow Griffin", "CCUU", false), ("Squee, the Immortal", "CRR", true) })
            {
                var game = Start();
                var exiled = game.Put(0, Real(name), ZoneType.Exile);
                var dead = game.Put(0, Real(name), ZoneType.Graveyard);
                Assert.That(CanCast(game, 0, exiled), Is.False, "Not without mana.");
                game.GiveMana(0, mana);
                Assert.That((CanCast(game, 0, exiled), CanCast(game, 0, dead), CanCast(game, 1, exiled)), Is.EqualTo((true, fromGraveyard, false)), name);
                game.Submit(FindCast(game, 0, exiled));
                game.ResolveStack();
                Assert.That(exiled.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void EternalScourgeIsExiledByAnOpponentsSpellOnly()
        {
            var game = Start();
            var scourge = game.Put(0, Real("Eternal Scourge"));
            game.Resolve(0, Bolt, "R", At(1));
            game.Cast(0, MockDecks.Card("Growth", "{G}", "Instant", "Target creature gets +3/+3 until end of turn."), "G", TestGame.On(scourge));
            game.ResolveStack();
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Battlefield));
            while (game.State.DecisionPlayerId != 1) game.Pass();
            game.Cast(1, Bolt, "R", TestGame.On(scourge));
            game.ResolveStack();
            Assert.That(scourge.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void YawgmothsWillExilesWhatWouldGoToYourGraveyard()
        {
            var game = Start();
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            var land = game.Put(0, TestGame.Forest, ZoneType.Graveyard);
            var theirs = game.Put(1, Bolt, ZoneType.Graveyard);
            var will = game.Resolve(0, Real("Yawgmoth's Will"), "CCB");
            Assert.That(will.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "R");
            Assert.That((CanCast(game, 0, bolt), CanPlayLand(game, 0, land), CanCast(game, 0, theirs)), Is.EqualTo((true, true, false)));
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 37)));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Kill, "B", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard), "Only your graveyard.");
        }

        [Test]
        public void VoharLetsYouCastTheTargetThisTurnAndExilesItAfterThat()
        {
            var game = Start();
            var vohar = game.Put(0, Real("Vohar, Vodalian Desecrator"));
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            var other = game.Put(0, Bolt, ZoneType.Graveyard);
            game.GiveMana(0, "CC");
            game.Use(0, vohar, "You may cast", TestGame.On(bolt));
            game.ResolveStack();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard), "It is cast when you want.");
            Assert.That(CanCast(game, 0, bolt), Is.False, "It costs mana.");
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, 0, other), Is.False);
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.ResolveStack();
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 37)));
        }

        [Test]
        public void GoblinDarkDwellersCastsForFreeAndExilesTheCard()
        {
            var game = Start();
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            game.Resolve(0, Real("Goblin Dark-Dwellers"), "CCCRR");
            game.ResolveStack("Cast Bolt", game.Player(1).Name);
            Assert.That((bolt.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 37)));
        }

        [Test]
        public void FistOfSunsPaysForYourCommanderToo()
        {
            var game = Start();
            var commander = game.Put(0, Creature("Titan", "{9}", 9, 9), ZoneType.Command, isCommander: true);
            game.GiveMana(0, "WUBRG");
            Assert.That(CanCast(game, 0, commander), Is.False);
            game.Put(0, Real("Fist of Suns"));
            Assert.That(CanCast(game, 0, commander), Is.True);
            game.Submit(FindCast(game, 0, commander));
            game.ResolveStack();
            Assert.That((commander.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 0)));
            game.Engine.MoveCard(commander, ZoneType.Command);
            game.GiveMana(0, "WUBRG");
            Assert.That(CanCast(game, 0, commander), Is.False, "The second time it costs two more.");
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, commander), Is.True);
        }

        [Test]
        public void AssembleThePlayersCastsOneSmallCreatureEachTurn()
        {
            var game = Start();
            game.Put(0, Real("Assemble the Players"));
            var cards = Stack(game, 0, TestGame.Bear, TestGame.Bear);
            game.GiveMana(0, "CCGG");
            game.Submit(FindCast(game, 0, cards[0]));
            game.ResolveStack();
            Assert.That((cards[0].Zone, CanCast(game, 0, cards[1])), Is.EqualTo((ZoneType.Battlefield, false)));

            game = Start();
            game.Put(0, Real("Assemble the Players"));
            var large = game.PutOnTop(0, Creature("Ogre", "{2}", 3, 1));
            game.GiveMana(0, "CC");
            Assert.That(CanCast(game, 0, large), Is.False);
        }

        [Test]
        public void NightveilSpecterPlaysOnlyWhatItHasExiled()
        {
            var game = Start();
            var specter = game.Put(0, Real("Nightveil Specter"));
            var other = game.Put(1, Rock, ZoneType.Exile);
            var card = game.PutOnTop(1, Rock);
            game.Attack((specter, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.GiveMana(0, "CC");
            Assert.That((CanCast(game, 0, card), CanCast(game, 0, other)), Is.EqualTo((true, false)));
            game.Engine.MoveCard(specter, ZoneType.Graveyard);
            Assert.That(CanCast(game, 0, card), Is.False);
        }

        // ---------------------------------------------------------------- Borrowed abilities

        [Test]
        public void NecroticOozeUsesTheAbilitiesOfDeadCreatures()
        {
            var game = Start();
            var ooze = game.Put(0, Real("Necrotic Ooze"));
            game.Put(1, MockDecks.Creature("Pinger", "{R}", "Goblin", 1, 1, "{T}: This creature deals 1 damage to any target.\nFlying"), ZoneType.Graveyard);
            game.Put(1, MockDecks.Card("Wand", "{R}", "Artifact", "{T}: You gain 5 life."), ZoneType.Graveyard);
            Assert.That((ooze.Effective.Activated.Count(), ooze.HasKeyword(Keyword.Flying)), Is.EqualTo((1, false)));
            game.Use(0, ooze, "1 damage", At(2));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, ooze.IsTapped), Is.EqualTo((39, true)));
        }

        [Test]
        public void MarvinHasTheAbilitiesOfYourOtherCreatures()
        {
            var game = Start();
            var marvin = game.Put(0, Real("Marvin, Murderous Mimic"));
            var pinger = game.Put(0, MockDecks.Creature("Pinger", "{R}", "Goblin", 1, 1, "{T}: This creature deals 1 damage to any target."));
            game.Put(1, MockDecks.Creature("Healer", "{W}", "Cleric", 1, 1, "{T}: You gain 1 life."));
            Assert.That(marvin.Effective.Activated.Count(), Is.EqualTo(1));
            game.Engine.MoveCard(pinger, ZoneType.Graveyard);
            Assert.That(marvin.Effective.Activated, Is.Empty);
        }

        [Test]
        public void TwoCreaturesThatBorrowFromEachOtherDoNotGoOnForever()
        {
            var game = Start();
            var marvin = game.Put(0, Real("Marvin, Murderous Mimic"));
            var ooze = game.Put(0, Real("Necrotic Ooze"));
            game.Put(1, MockDecks.Creature("Pinger", "{R}", "Goblin", 1, 1, "{T}: This creature deals 1 damage to any target."), ZoneType.Graveyard);
            Assert.That(ooze.Effective.Activated.Count(), Is.EqualTo(1));
            Assert.That(marvin.Effective.Activated.Count(), Is.LessThanOrEqualTo(1));
        }

        [Test]
        public void NicolBolasHasTheLoyaltyAbilitiesOfOtherPlaneswalkers()
        {
            var game = Start();
            var bolas = game.Put(0, Real("Nicol Bolas, Dragon-God"));
            var sorin = game.Put(1, Real("Sorin the Mirthless"));
            SetLoyalty(game, bolas, 8);
            SetLoyalty(game, sorin, 4);
            game.Use(0, bolas, "13 damage", At(2));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(0).Life, bolas.GetCounters("loyalty")), Is.EqualTo((27, 53, 1)));
        }

        [Test]
        public void FoodsHaveTheAbilitiesOfCreaturesThatTheBrewmasterExiled()
        {
            var game = Start();
            var pinger = game.Put(1, MockDecks.Creature("Pinger", "{R}", "Goblin", 1, 1, "{T}: This creature deals 1 damage to any target."), ZoneType.Graveyard);
            game.Resolve(0, Real("Hazel's Brewmaster"), "CCCB");
            game.ResolveStack("Pinger");
            Assert.That(pinger.Zone, Is.EqualTo(ZoneType.Exile));
            var food = game.Named(0, "Food").Single();
            game.Use(0, food, "1 damage", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
        }

        // ---------------------------------------------------------------- What the mana came from

        [Test]
        public void IngaDrawsForThreeManaFromCreatures()
        {
            var game = Start();
            game.Put(0, Real("Inga and Esika"));
            var bears = Enumerable.Range(0, 3).Select(_ => game.Put(0, TestGame.Bear)).ToList();
            var ox = game.Put(0, Creature("Ox", "{3}", 3, 3), ZoneType.Hand);
            foreach (var bear in bears)
            {
                game.Submit(new TapForMana(0, bear.InstanceId));
                if (game.State.PendingChoice != null) game.Choose(0);
            }
            game.Submit(FindCast(game, 0, ox));
            game.ResolveStack();
            Assert.That((ox.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Battlefield, 1)));

            game.Resolve(0, Creature("Elk", "{3}", 3, 3), "CCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1), "This mana was from nowhere.");
        }

        [Test]
        public void TheBarracksTriggerOnlyForTheirOwnMana()
        {
            var game = Start();
            var barracks = game.Put(0, Two("Thousand Moons Smithy"));
            ((IGameEffects)game.Engine).Transform(barracks.InstanceId);
            game.Resolve(0, Creature("Ox", "{1}", 1, 3), "W");
            game.ResolveStack();
            var before = game.Player(0).Battlefield.Count;
            var elk = game.Put(0, Creature("Elk", "{1}", 1, 1), ZoneType.Hand);
            game.Submit(new TapForMana(0, barracks.InstanceId));
            game.Submit(FindCast(game, 0, elk));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(before + 2), "The Elk and a token.");
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(1));
        }

        [Test]
        public void DoublingCubeDoublesEachTypeOfMana()
        {
            var game = Start();
            var cube = game.Put(0, Real("Doubling Cube"));
            game.GiveMana(0, "CCCGGR");
            game.Use(0, cube, "Double");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            // Which mana pays the three is up to the game, so three are left and doubled.
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(6));
        }

        // ---------------------------------------------------------------- Giving and taking

        [Test]
        public void HarmlessOfferingGivesAPermanentAwayForGood()
        {
            var game = Start();
            var rock = game.Put(0, Rock);
            game.Resolve(0, Real("Harmless Offering"), "CCR", At(1), TestGame.On(rock));
            Assert.That((rock.ControllerId, rock.OwnerId), Is.EqualTo((1, 0)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(rock.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void ZedruuCountsWhatOthersControlOfYours()
        {
            var game = Start();
            game.Put(0, Real("Zedruu the Greathearted"));
            var (rock, glow) = (game.Put(0, Rock), game.Put(0, Glow));
            game.Put(1, Rock);
            game.Resolve(0, Real("Harmless Offering"), "CCR", At(1), TestGame.On(rock));
            game.Resolve(0, Real("Harmless Offering"), "CCR", At(2), TestGame.On(glow));
            var (life, hand) = (game.Player(0).Life, game.Player(0).Hand.Count);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Hand.Count), Is.EqualTo((life + 2, hand + 2)));
        }

        [Test]
        public void RaidBombardmentHurtsThePlayerOrThePlaneswalkerThatIsAttacked()
        {
            var game = Start();
            game.Put(0, Real("Raid Bombardment"));
            var (one, two, large) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, Creature("Ogre", "{3}", 3, 3)));
            var walker = game.Put(1, Real("Sorin the Mirthless"));
            SetLoyalty(game, walker, 9);
            game.Attack((one, At(2)), (two, TestGame.On(walker)), (large, At(3)));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, game.Player(1).Life, walker.GetCounters("loyalty"), game.Player(3).Life), Is.EqualTo((39, 40, 8, 40)));
        }

        // ---------------------------------------------------------------- For some time

        [Test]
        public void DontMoveEndsAtYourNextTurn()
        {
            var game = Start();
            var (tapped, untapped) = (game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            var mine = game.Put(0, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Chill", "{U}", "Instant", "Tap target creature."), "U", TestGame.On(tapped));
            game.Resolve(0, Real("Don't Move"), "CCCWW");
            Assert.That(Zones(tapped, untapped), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Battlefield }));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Attack((untapped, At(2)));
            game.ResolveStack();
            Assert.That(untapped.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Attack((mine, At(1)));
            game.ResolveStack();
            Assert.That(mine.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AllOutAssaultUntapsYourCreaturesWithTheNextAttack()
        {
            var game = Start();
            var (one, two) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Resolve(0, MockDecks.Card("Chill", "{U}", "Instant", "Tap target creature."), "U", TestGame.On(two));
            game.Resolve(0, Real("All-Out Assault"), "CCRWB");
            game.ResolveStack();
            game.Attack((one, At(1)));
            game.ResolveStack();
            Assert.That((one.IsTapped, two.IsTapped), Is.EqualTo((false, false)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.ActivePlayerId, Is.Zero, "There is another combat in this turn.");
        }

        [Test]
        public void ReturnToActionBringsTheCreatureBackOnce()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Return to Action"), "CB", TestGame.On(bear));
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Lifelink)), Is.EqualTo((3, true)));
            game.Resolve(0, Kill, "B", TestGame.On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, bear.IsTapped, bear.Power), Is.EqualTo((ZoneType.Battlefield, true, 2)));
            game.Resolve(0, Kill, "B", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ArlinnsEmblemHasTwoAbilities()
        {
            var game = Start();
            var arlinn = game.Put(0, Two("Arlinn Kord"));
            SetLoyalty(game, arlinn, 9);
            game.Use(0, arlinn, "Wolf");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, arlinn, "emblem");
            game.ResolveStack();
            var ox = game.Put(0, Creature("Ox", "{4}", 4, 4));
            Assert.That(ox.HasKeyword(Keyword.Haste), Is.True);
            game.Use(0, ox, "damage", At(1));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }

        [Test]
        public void NobodyIsAskedToChooseAnOpponentWhenAnyPlayerWillDo()
        {
            var game = Start();
            var chimes = game.Put(0, Real("Victory Chimes"));
            game.Use(0, chimes, "adds");
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("choose a player"));
            game.Say(game.Player(2).Name);
            Assert.That(game.Player(2).ManaPool.Total, Is.EqualTo(1));
        }
    }
}

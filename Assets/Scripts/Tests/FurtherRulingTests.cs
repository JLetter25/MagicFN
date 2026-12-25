using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>The same as <see cref="RulingTests"/>, for the cards from place 1,051 to 2,000 of the most played ones.</summary>
    public sealed class FurtherRulingTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Artifact(int cost) => MockDecks.Card("Artifact " + cost, "{" + cost + "}", "Artifact");

        private static bool Attacks(TestGame game, CardInstance card) => game.State.Combat.Attackers.Any(a => a.CardId == card.InstanceId);

        /// <summary>What triggered by a direct change waits for the next time that somebody may act.</summary>
        private static void Settle(TestGame game)
        {
            game.Resolve(game.State.ActivePlayerId, Instant("You gain 1 life."), "G");
            AnswerAll(game);
        }

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 50 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        [Test]
        public void CharismaticConquerorMakesAVampireWhenItIsTappedAlready()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Charismatic Conqueror"));
            var bear = game.Resolve(0, Bear, "GG");
            Effects(game).SetTapped(bear.InstanceId, true);
            AnswerAll(game);
            Assert.That(game.Named(1, "Vampire").Count, Is.EqualTo(1));
        }

        [TestCase(8, 2)]
        [TestCase(9, 4)]
        public void OcelotPrideGetsTheBlessingFromItsOwnCat(int permanents, int tokens)
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Ocelot Pride"));
            Effects(game).CreateTokens(0, Bear, 1, false);
            for (var i = 2; i < permanents; i++) game.Put(0, Artifact(1));
            Effects(game).ChangeLife(0, 1);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken), Is.EqualTo(tokens));
        }

        [Test]
        public void JaceMillsBeforeTheDraw()
        {
            var game = new TestGame().Main();
            var jace = game.Put(0, Real("Jace, Wielder of Mysteries"));
            while (game.Player(0).Library.Count > 2) game.Engine.MoveCard(game.Player(0).Library[0], ZoneType.Exile);
            game.Use(0, jace, "mills two cards", At(0));
            game.ResolveStack();
            Assert.That((game.State.IsGameOver, game.State.WinnerId.Value), Is.EqualTo((true, 0)));
        }

        [Test]
        public void MuldrothaTakesOneCardOfEachType()
        {
            var game = new TestGame().Main();
            var muldrotha = game.Put(0, Real("Muldrotha, the Gravetide"));
            var golems = Enumerable.Range(0, 3).Select(i => game.Put(0, RealCards.Card("Golem " + i, "{1}", "Artifact Creature — Golem", "", "2", "2"), ZoneType.Graveyard)).ToArray();
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "C");
                game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == golems[i].InstanceId));
                if (i == 0) game.Say("Normally as a creature spell for {1}");
                game.ResolveStack();
            }
            game.GiveMana(0, "C");
            Assert.That(golems.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard }));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == golems[2].InstanceId), Is.False);
            game.Engine.MoveCard(muldrotha, ZoneType.Exile);
            game.Put(0, Real("Muldrotha, the Gravetide"));
            game.GiveMana(0, "C");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == golems[2].InstanceId), Is.True, "A new Muldrotha has not been used.");
        }

        [Test]
        public void MesmericOrbSeesTheUntapStep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mesmeric Orb"));
            for (var i = 0; i < 3; i++) Effects(game).SetTapped(game.Put(1, Forest).InstanceId, true);
            game.Put(1, Forest);
            game.Main(1);
            Assert.That(game.Player(1).Graveyard.Count, Is.EqualTo(3));
        }

        [Test]
        public void CityOfTraitorsStaysWhenALandIsNotPlayed()
        {
            var game = new TestGame().Main();
            var city = game.Put(0, Real("City of Traitors"));
            game.PutOnTop(0, Forest);
            game.Resolve(0, Sorcery("Search your library for a basic land card, put it onto the battlefield, then shuffle."), "G");
            AnswerAll(game);
            Assert.That(city.Zone, Is.EqualTo(ZoneType.Battlefield));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            Assert.That(city.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void TheSpiritOfUginGivesTheCardBackWithoutUgin()
        {
            var game = new TestGame().Main();
            var ugin = game.Put(0, Real("Ugin, the Ineffable"));
            var card = game.PutOnTop(0, Bear);
            game.Use(0, ugin, "face down");
            game.ResolveStack();
            Assert.That((card.Zone, card.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            game.Engine.MoveCard(ugin, ZoneType.Graveyard);
            game.Engine.MoveCard(game.Named(0, "Spirit").Single(), ZoneType.Graveyard);
            Settle(game);
            Assert.That((card.Zone, card.IsHidden), Is.EqualTo((ZoneType.Hand, false)));
        }

        [Test]
        public void NotDeadAfterAllGivesTheRoleToWhatCameBack()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Not Dead After All"), "B", On(bear));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.IsTapped, bear.Power, game.Named(0, "Wicked").Count), Is.EqualTo((ZoneType.Battlefield, true, 3, 1)));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 39)));
        }

        [Test]
        public void VilisDrawsForLifeThatIsPaid()
        {
            var game = new TestGame().Main();
            var vilis = game.Put(0, Real("Vilis, Broker of Blood"));
            var bear = game.Put(1, Bear);
            var cards = game.Player(0).Hand.Count;
            game.GiveMana(0, "B");
            game.Use(0, vilis, "-1/-1", On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2), "The cards come before the ability resolves.");
            game.PassAround();
            Assert.That((game.Player(0).Hand.Count, bear.Power), Is.EqualTo((cards + 2, 2)));
        }

        [Test]
        public void DrakusethMayChooseFewerTargetsButNotOneTwice()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Drakuseth, Maw of Flames"));
            var walker = game.Put(1, Planeswalker(4));
            game.Attack((dragon, On(walker)));
            game.Say(walker.Name);
            Assert.That(game.Options, Has.None.EqualTo(walker.Name));
            game.Say(game.Player(1).Name);
            if (game.State.PendingChoice != null) game.Say(game.Player(2).Name);
            game.ResolveStack();
            Assert.That((walker.Zone, game.Player(1).Life, game.Player(2).Life, Attacks(game, dragon)), Is.EqualTo((ZoneType.Graveyard, 37, 37, true)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [Test]
        public void AnimPakalIsRememberedWithItsCounters()
        {
            var game = new TestGame().Main();
            var anim = game.Put(0, Real("Anim Pakal, Thousandth Moon"));
            Effects(game).AddCounters(anim.InstanceId, CounterType.PlusOnePlusOne, 2);
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            game.Engine.MoveCard(anim, ZoneType.Graveyard);
            AnswerAll(game);
            Assert.That(game.Named(0, "Gnome").Count(c => c.IsTapped && Attacks(game, c)), Is.EqualTo(2));
        }

        [Test]
        public void BroodmothSeesWhatDiesWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Luminous Broodmoth"));
            var bear = game.Put(0, Bear);
            var token = Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Select(c => (c, c.HasKeyword(Keyword.Flying))), Is.EqualTo(new[] { (bear, true) }), token + " was a token.");
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GraspOfFateTakesNothingWhenItIsGoneAlready()
        {
            var game = new TestGame().Main();
            var targets = new[] { game.Put(1, Bear), game.Put(2, Bear) };
            var grasp = game.Resolve(0, Real("Grasp of Fate"), "WWC");
            for (var i = 0; i < 6 && game.State.PendingChoice != null; i++) game.Choose(0);
            game.Engine.MoveCard(grasp, ZoneType.Graveyard);
            game.ResolveStack();
            Assert.That(targets.All(c => c.Zone == ZoneType.Battlefield), Is.True);
        }

        [Test]
        public void GraspOfFateTakesOneOfEachOpponentAndGivesThemBack()
        {
            var game = new TestGame().Main();
            var targets = new[] { game.Put(1, Bear), game.Put(2, Bear), game.Put(3, Bear) };
            var grasp = game.Resolve(0, Real("Grasp of Fate"), "WWC");
            AnswerAll(game);
            Assert.That(targets.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(3));
            game.Engine.MoveCard(grasp, ZoneType.Graveyard);
            Settle(game);
            Assert.That(targets.All(c => c.Zone == ZoneType.Battlefield), Is.True);
        }

        [Test]
        public void NehebCountsAPlayerWhoHasLostTheGame()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Neheb, the Eternal"));
            Effects(game).ChangeLife(1, -2);
            Effects(game).ChangeLife(1, 5);
            Effects(game).ChangeLife(2, -40);
            game.Pass();
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(42));
        }

        [Test]
        public void SteelHellkiteDestroysWhatThePlayerControlsNow()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Steel Hellkite"));
            var (safe, old) = (game.Put(2, Bear), game.Put(1, Bear));
            game.Attack((dragon, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var late = game.Put(1, Bear);
            var land = game.Put(1, Forest);
            game.GiveMana(0, "CC");
            game.Submit(new ActivateAbility(0, dragon.InstanceId, 1, x: 2));
            game.ResolveStack();
            Assert.That(new[] { safe, old, late, land }.Select(c => c.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield }));
        }

        [Test]
        public void NotionThiefLeavesTheDiscard()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Notion Thief"));
            var (mine, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.Resolve(1, Sorcery("Draw two cards, then discard a card."), "G");
            AnswerAll(game);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((mine + 2, theirs - 1)));
        }

        [Test]
        public void NotionThiefLeavesTheFirstCardOfTheDrawStep()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Notion Thief"));
            game.Put(2, Enchantment("At the beginning of each player's draw step, that player draws an additional card."));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            var (mine, theirs) = (game.Player(0).Hand.Count, game.Player(1).Hand.Count);
            game.AdvanceTo(TurnStep.PrecombatMain);
            Assert.That((game.Player(0).Hand.Count, game.Player(1).Hand.Count), Is.EqualTo((mine + 1, theirs + 1)));
        }

        [Test]
        public void SkyclaveApparitionGivesAnIllusionOfThatSize()
        {
            var game = new TestGame().Main();
            var beast = game.Put(1, MockDecks.Creature("Four", "{3}{G}", "Beast", 1, 1));
            var spirit = game.Resolve(0, Real("Skyclave Apparition"), "WWC");
            AnswerAll(game);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Exile));
            game.Engine.MoveCard(spirit, ZoneType.Hand);
            Settle(game);
            Assert.That((game.Named(1, "Illusion").Single().Power, beast.Zone), Is.EqualTo((4, ZoneType.Exile)));
        }

        [Test]
        public void ValakutCountsMountainsThatEnterTogether()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Valakut, the Molten Pinnacle"));
            for (var i = 0; i < 6; i++) game.Put(0, MockDecks.BasicLand('R'), ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return all land cards from your graveyard to the battlefield."), "G");
            for (var i = 0; i < 30 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice == null) game.ResolveStack();
                else if (game.Options.Contains(game.Player(1).Name)) game.Say(game.Player(1).Name);
                else game.Choose(0);
            }
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 18));
        }

        [Test]
        public void VorinclexHalvesWhatOpponentsPutAndDoublesYours()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vorinclex, Monstrous Raider"));
            Assert.That(game.Resolve(0, Planeswalker(3), "G").GetCounters(CounterType.Loyalty), Is.EqualTo(6));
            game.Main(1);
            Assert.That(game.Resolve(1, Planeswalker(3), "G").GetCounters(CounterType.Loyalty), Is.EqualTo(1));
            var wall = game.Put(1, Creature(0, 9));
            game.Put(0, Enchantment("At the beginning of each end step, put a +1/+1 counter on each creature."));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(wall.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(2));
        }

        [Test]
        public void PeerIntoTheAbyssRoundsTheLossUp()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(1, -33);
            game.Resolve(0, Real("Peer into the Abyss"), "BBBBBBB", At(1));
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count - 7), Is.EqualTo((3, game.Player(1).Library.Count)).Or.EqualTo((3, game.Player(1).Library.Count + 1)));
        }

        [Test]
        public void AvenMindcensorShowsFourCards()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Aven Mindcensor"));
            var deep = game.PutOnTop(1, MockDecks.Creature("Deep", "{G}", "Bear", 1, 1));
            for (var i = 0; i < 3; i++) game.PutOnTop(1, MockDecks.Creature("Near " + i, "{G}", "Bear", 1, 1));
            game.PutOnTop(1, Forest);
            game.Resolve(1, Sorcery("Search your library for a creature card, reveal it, put it into your hand, then shuffle."), "G");
            Assert.That(game.Options.Count(o => o.StartsWith("Find Near")), Is.EqualTo(3));
            Assert.That(game.Options, Has.None.EqualTo("Find Deep"));
            Assert.That(deep.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void VigorTurnsDamageIntoCounters()
        {
            var game = new TestGame().Main();
            var vigor = game.Put(0, Real("Vigor"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("This spell deals 5 damage to each creature."), "G");
            Assert.That((bear.GetCounters(CounterType.PlusOnePlusOne), bear.DamageMarked, vigor.DamageMarked), Is.EqualTo((5, 0, 5)));
            game.Engine.MoveCard(vigor, ZoneType.Graveyard);
            Settle(game);
            Assert.That(vigor.Zone, Is.EqualTo(ZoneType.Library));
        }

        [Test]
        public void AlexiosGoesAroundAndCannotBeSacrificed()
        {
            var game = new TestGame().Main();
            game.AdvanceTo(TurnStep.EndStep);
            var alexios = game.Put(0, Real("Alexios, Deimos of Kosmos"));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That((alexios.ControllerId, alexios.Power), Is.EqualTo((1, 5)));
            game.AdvanceTo(TurnStep.PrecombatMain);
            game.Resolve(1, Sorcery("Each player sacrifices a creature."), "G");
            Assert.That(alexios.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void ElendaCountsHerPowerAndNotWhoDiesWithHer()
        {
            var game = new TestGame().Main();
            var elenda = game.Put(0, Real("Elenda, the Dusk Rose"));
            Effects(game).AddCounters(elenda.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.Put(1, Bear);
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            AnswerAll(game);
            Assert.That(game.Named(0, "Vampire").Count, Is.EqualTo(3));
        }

        [Test]
        public void MikaeusBringsBackWhatDiesWithHim()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Mikaeus, the Unhallowed"));
            var bear = game.Put(0, Bear);
            var human = game.Put(0, MockDecks.Creature("Human", "{W}", "Human", 1, 1));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((bear.Zone, bear.Power, human.Zone), Is.EqualTo((ZoneType.Battlefield, 3, ZoneType.Graveyard)));
        }

        [Test]
        public void SimicAscendancyCountsCountersOfACreatureThatEnters()
        {
            var game = new TestGame().Main();
            var ascendancy = game.Put(0, Real("Simic Ascendancy"));
            game.Resolve(0, Creature(0, 0, "This creature enters with three +1/+1 counters on it."), "G");
            game.ResolveStack();
            Assert.That(ascendancy.GetCounters("growth"), Is.EqualTo(3));
        }

        [Test]
        public void AdNauseamGoesOnBelowZero()
        {
            var game = new TestGame().Main();
            Effects(game).ChangeLife(0, -38);
            for (var i = 0; i < 4; i++) game.PutOnTop(0, Artifact(2));
            var cards = game.Player(0).Hand.Count;
            game.Cast(0, Real("Ad Nauseam"), "BBCCC");
            game.PassAround();
            for (var i = 0; i < 3; i++) game.Choose(0);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life, game.Player(0).HasLost), Is.EqualTo((cards + 4, -6, false)));
            game.Choose(1);
            Assert.That(game.Player(0).HasLost, Is.True);
        }

        [Test]
        public void EachBeastOfThePredationFightsAnother()
        {
            var game = new TestGame().Main();
            var enemies = new[] { game.Put(1, Creature(1, 5)), game.Put(1, Creature(5, 5)), game.Put(2, Creature(2, 3)) };
            game.Resolve(0, Real("Ezuri's Predation"), "GGGGGGGG");
            AnswerAll(game);
            Assert.That(enemies.Select(c => (c.Zone, c.DamageMarked)), Is.EqualTo(new[] { (ZoneType.Battlefield, 4), (ZoneType.Battlefield, 4), (ZoneType.Graveyard, 0) }));
            Assert.That(game.Named(0, "Phyrexian Beast").Count, Is.EqualTo(2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CovetedJewelIsTakenOnlyThroughThePlayer(bool atPlayer)
        {
            var game = new TestGame().Main(1);
            var jewel = game.Put(0, Real("Coveted Jewel"));
            Effects(game).SetTapped(jewel.InstanceId, true);
            var walker = game.Put(0, Planeswalker(5));
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            var cards = game.Player(1).Hand.Count;
            game.Attack((one, atPlayer ? At(0) : On(walker)), (two, atPlayer ? At(0) : On(walker)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((jewel.ControllerId, jewel.IsTapped, game.Player(1).Hand.Count), Is.EqualTo(atPlayer ? (1, false, cards + 3) : (0, true, cards)));
        }

        [Test]
        public void RosieCottonTriggersForEveryToken()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Rosie Cotton of South Lane"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create two Treasure tokens."), "G");
            AnswerAll(game);
            Assert.That(bear.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(2));
        }

        [Test]
        public void ThassaKeepsWhatWasBorrowed()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thassa, Deep-Dwelling"));
            var bear = game.Put(1, Bear);
            game.Resolve(0, Sorcery("Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn."), "G", On(bear));
            game.AdvanceTo(TurnStep.EndStep);
            AnswerAll(game);
            game.Main(1);
            Assert.That((bear.Zone, bear.ControllerId, bear.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void ChatterfangAddsSquirrelsThatShareWhatWasSaid()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Chatterfang, Squirrel General"));
            game.Resolve(0, Sorcery("Create two tapped Treasure tokens."), "G");
            Assert.That((game.Named(0, "Treasure").Count, game.Named(0, "Squirrel").Count(c => c.IsTapped)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ChatterfangsSquirrelsPayForItsAbility()
        {
            var game = new TestGame().Main();
            var general = game.Put(0, Real("Chatterfang, Squirrel General"));
            Effects(game).CreateTokens(0, Creature(1, 1), 1, false);
            Assert.That(game.Named(0, "Squirrel").Count, Is.EqualTo(1));
            var beast = game.Put(1, Creature(3, 2));
            game.GiveMana(0, "B");
            game.Submit(new ActivateAbility(0, general.InstanceId, 0, new[] { On(beast) }, x: 2));
            AnswerAll(game);
            Assert.That((beast.Zone, game.Player(0).Battlefield.Count(c => c.Effective.HasType("Squirrel"))), Is.EqualTo((ZoneType.Graveyard, 0)));
        }

        [Test]
        public void GiselaPreventsMoreThanHalfOfAnOddNumber()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Gisela, Blade of Goldnight"));
            game.Resolve(0, Sorcery("This spell deals 3 damage to each player."), "G");
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((39, 34)));
        }

        [Test]
        public void TheDarknessCrystalLetsTokensDie()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("The Darkness Crystal"));
            game.Put(1, Enchantment("Whenever a creature you control dies, draw a card."));
            var cards = game.Player(1).Hand.Count;
            var bear = game.Put(1, Bear);
            Effects(game).CreateTokens(1, Creature(1, 1), 1, false);
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life, game.Player(1).Hand.Count), Is.EqualTo((ZoneType.Exile, 42, cards + 1)));
        }

        [Test]
        public void HedgeShredderTakesLandsThatAnOpponentMills()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Hedge Shredder"));
            var lands = new[] { game.PutOnTop(0, Forest), game.PutOnTop(0, Forest) };
            game.PutOnTop(0, Bear);
            game.Main(1);
            game.PutOnTop(0, Bear);
            game.Resolve(1, Sorcery("Each player mills four cards."), "G");
            game.ResolveStack();
            Assert.That(lands.All(c => c.Zone == ZoneType.Battlefield && c.IsTapped), Is.True);
        }

        [Test]
        public void WanderingArchaicCopiesUnlessTheyPay()
        {
            var game = new TestGame().Main(1);
            game.Put(0, RealCards.Card("Wandering Archaic", "{5}", "Creature — Avatar",
                "Whenever an opponent casts an instant or sorcery spell, they may pay {2}. If they don't, you may copy that spell. You may choose new targets for the copy.", "4", "4"));
            var cards = game.Player(0).Hand.Count;
            game.Cast(1, Instant("Draw a card."), "G");
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0), "There is no mana to pay with.");
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void MagdaSeesDwarvesBecomeTapped()
        {
            var game = new TestGame().Main();
            var magda = game.Put(0, Real("Magda, Brazen Outlaw"));
            var dwarf = game.Put(0, MockDecks.Creature("Dwarf", "{R}", "Dwarf", 1, 1));
            Effects(game).SetTapped(dwarf.InstanceId, true);
            Settle(game);
            Effects(game).SetTapped(dwarf.InstanceId, true);
            Settle(game);
            Assert.That((game.Named(0, "Treasure").Count, dwarf.Power, magda.Power), Is.EqualTo((1, 2, 2)));
        }

        [Test]
        public void SoulShatterTakesTheGreatestOfEachPlayer()
        {
            var game = new TestGame().Main();
            var (small, large) = (game.Put(1, Bear), game.Put(1, MockDecks.Creature("Large", "{5}", "Beast", 1, 1)));
            var (one, two) = (game.Put(2, Bear), game.Put(2, Bear));
            game.Resolve(0, Real("Soul Shatter"), "BCC");
            AnswerAll(game);
            Assert.That((small.Zone, large.Zone, new[] { one, two }.Count(c => c.Zone == ZoneType.Graveyard)), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard, 1)));
        }

        [Test]
        public void NezahalIsAwayOverTheCleanup()
        {
            var game = new TestGame().Main();
            var nezahal = game.Put(0, Real("Nezahal, Primal Tide"));
            game.Use(0, nezahal, "Exile Nezahal");
            AnswerAll(game);
            Assert.That(nezahal.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((nezahal.Zone, nezahal.IsTapped), Is.EqualTo((ZoneType.Battlefield, true)));
        }

        [Test]
        public void DefenseOfTheHeartFindsTwoCreaturesWithoutItself()
        {
            var game = new TestGame().Main();
            var defense = game.Put(0, Real("Defense of the Heart"));
            for (var i = 0; i < 3; i++) game.Put(2, Bear);
            var found = new[] { game.PutOnTop(0, MockDecks.Creature("One", "{9}", "Bear", 1, 1)), game.PutOnTop(0, MockDecks.Creature("Two", "{9}", "Bear", 1, 1)) };
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.Engine.MoveCard(defense, ZoneType.Graveyard);
            game.PassAround();
            game.Say("One", "Two");
            Assert.That(found.All(c => c.Zone == ZoneType.Battlefield), Is.True);
        }

        [TestCase("Bear", true)]
        [TestCase("Elf", false)]
        public void SecretTunnelRemembersTheOtherCreature(string type, bool legal)
        {
            var game = new TestGame().Main();
            var tunnel = game.Put(0, Real("Secret Tunnel"));
            var (one, two) = (game.Put(0, Bear), game.Put(0, MockDecks.Creature("Friend", "{G}", type, 1, 1)));
            game.GiveMana(0, "CCCC");
            var actions = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Where(a => a.CardId == tunnel.InstanceId).ToList();
            Assert.That(actions.Any(), Is.EqualTo(legal));
            if (!legal) return;
            var alone = game.Put(0, MockDecks.Creature("Loner", "{G}", "Crab", 1, 1));
            game.Submit(new ActivateAbility(0, tunnel.InstanceId, actions[0].AbilityIndex, new[] { On(one), On(two) }));
            Assert.That(alone.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.Engine.MoveCard(two, ZoneType.Graveyard);
            game.ResolveStack();
            var wall = game.Put(1, Bear);
            game.Attack((one, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            Assert.That(LegalActionGenerator.GetPossibleBlocks(game.State, 1).Any(b => b.BlockerId == wall.InstanceId), Is.False);
        }

        [Test]
        public void KeyToTheCityAsksInTheUntapStep()
        {
            var game = new TestGame().Main();
            var key = game.Put(0, Real("Key to the City"));
            Effects(game).SetTapped(key.InstanceId, true);
            var lands = new[] { game.Put(0, Forest), game.Put(0, Forest) };
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var cards = game.Player(0).Hand.Count;
            game.ResolveStack("Pay {2}");
            Assert.That((game.Player(0).Hand.Count, lands.All(c => c.IsTapped)), Is.EqualTo((cards + 1, true)));
        }

        [Test]
        public void ALonelyCreatureIsNotOfferedForAPair()
        {
            var game = new TestGame().Main();
            var tunnel = game.Put(0, Real("Secret Tunnel"));
            foreach (var type in new[] { "Bear", "Elf", "Bear" }) game.Put(0, MockDecks.Creature("One " + type, "{G}", type, 1, 1));
            game.GiveMana(0, "CCCC");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().First(a => a.CardId == tunnel.InstanceId));
            Assert.That(game.Options, Has.None.EqualTo("One Elf"));
        }

        [Test]
        public void CopiedTokensBringSquirrelsToo()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Chatterfang, Squirrel General"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create two tokens that are copies of target creature you control. They gain haste. Exile them at the beginning of the next end step."), "G", On(bear));
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Squirrel").Count(c => c.HasKeyword(Keyword.Haste))), Is.EqualTo((3, 2)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Squirrel").Count), Is.EqualTo((1, 0)));
        }

        [Test]
        public void CopiedCreatureTokensBecomeAngels()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Divine Visitation"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(bear));
            Assert.That((game.Named(0, "Bear").Count, game.Named(0, "Angel").Count), Is.EqualTo((1, 1)));
        }
    }
}

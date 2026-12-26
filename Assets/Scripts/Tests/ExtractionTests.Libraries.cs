using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Cards that take any cards out of a library, searches by all players, and cards that count what lies in exile.
    public sealed partial class ExtractionTests
    {
        private static CardDefinition Flash(string name) => MockDecks.Card(name, "{1}{R}", "Sorcery", "You gain 1 life.\nFlashback {R}");

        /// <summary>Leaves only these in the library of a player. The first one is on top.</summary>
        private static CardInstance[] Library(TestGame game, int player, params CardDefinition[] cards)
        {
            foreach (var card in game.Player(player).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return cards.Reverse().Select(c => game.PutOnTop(player, c)).ToArray().Reverse().ToArray();
        }

        private static void Tap(TestGame game, CardInstance card, string ability, string mana, params GameTarget[] targets)
        {
            game.GiveMana(0, mana);
            game.Use(0, card, ability, targets);
        }

        // ---------------------------------------------------------------- Any cards of a library

        [Test]
        public void JestersCapHasToFindThree()
        {
            // "As long as there are three or more cards in that library, you must find three cards and exile them. If there are fewer than three cards in the player's library, you exile all of them."
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock, Bear);
            Tap(game, game.Put(0, Real("Jester's Cap")), "Search", "CC", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Find Ogre", "Find Lightning Bolt", "Find Rock", "Find Bear" }));
            game.Say("Ogre", "Rock", "Bear");
            Assert.That((Zones(cards), game.State.PendingChoice), Is.EqualTo(("Exile Library Exile Exile", (PendingChoice)null)));

            cards = Library(game, 1, Ogre, LightningBolt);
            Tap(game, game.Put(0, Real("Jester's Cap")), "Search", "CC", GameTarget.Player(1));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(Zones(cards), Is.EqualTo("Exile Exile"));
        }

        [Test]
        public void GrinningTotemPlaysACardOfAnOpponent()
        {
            // "You may choose to find any kind of card, including a land. You must exile a card (unless the opponent's library is empty); you can't fail to find anything."
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt);
            Tap(game, game.Put(0, Real("Grinning Totem")), "Search", "CC", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Find Ogre", "Find Lightning Bolt" }));
            game.Say("Lightning Bolt");
            Assert.That(cards[1].Zone, Is.EqualTo(ZoneType.Exile));
            // "You'll have to pay its mana cost. The only thing that's different is you're casting it from the Exile zone."
            game.AssertRejected(new CastSpell(0, cards[1].InstanceId, targets: new[] { GameTarget.Player(1) }), "mana");
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, cards[1].InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, cards[1].Zone), Is.EqualTo((37, ZoneType.Graveyard)));
            game.Player(1).Life = 40;
            game.Main(1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(cards[1].Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void WhatTheTotemFoundGoesToTheGraveyardInTheEnd()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Bear, Bear, Bear, Bear);
            Tap(game, game.Put(0, Real("Grinning Totem")), "Search", "CC", GameTarget.Player(1));
            game.ResolveStack("Lightning Bolt");
            // "Your last chance to play the card is usually the End step of the player who immediately precedes you."
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.GiveMana(0, "R");
            PassTo(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == cards[1].InstanceId), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.GiveMana(0, "R");
            PassTo(game, 0);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => a.CardId == cards[1].InstanceId), Is.False);
            game.ResolveStack();
            Assert.That((cards[1].Zone, cards[1].OwnerId), Is.EqualTo((ZoneType.Graveyard, 1)));
        }

        [Test]
        public void SeekGainsTheManaValue()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt);
            var seek = InHand(game, RealTwoFacedCards.Real("Hide"));
            game.GiveMana(0, "WB");
            game.Submit(new CastSpell(0, seek.InstanceId, faceIndex: 1, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack("Ogre");
            Assert.That((cards[0].Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 43)));
        }

        [Test]
        public void SadisticSacramentTakesMoreWhenItIsKicked()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock, Bear, Forest);
            var plain = InHand(game, Real("Sadistic Sacrament"));
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, plain.InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack("Ogre", "Rock", "Bear");
            Assert.That((Zones(cards), game.State.PendingChoice), Is.EqualTo(("Exile Library Exile Exile Library", (PendingChoice)null)));

            cards = Library(game, 1, Ogre, LightningBolt, Rock, Bear, Forest);
            var kicked = InHand(game, Real("Sadistic Sacrament"));
            game.GiveMana(0, "BBBBBBBBBB");
            game.Submit(new CastSpell(0, kicked.InstanceId, targets: new[] { GameTarget.Player(1) }, option: "Kicker"));
            game.ResolveStack("Ogre", "Rock", "Bear", "Lightning Bolt", "Find nothing more");
            Assert.That(Zones(cards), Is.EqualTo("Exile Exile Exile Exile Library"));
        }

        [Test]
        public void EarwigSquadSearchesAfterProwl()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock);
            game.Resolve(0, Real("Earwig Squad"), "BBBBB");
            game.ResolveStack();
            Assert.That((Zones(cards), game.State.PendingChoice), Is.EqualTo(("Library Library Library", (PendingChoice)null)));
            var rogue = game.Put(0, MockDecks.Creature("Thief", "{B}", "Rogue", 1, 1));
            game.Fight(rogue, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            var squad = InHand(game, Real("Earwig Squad"));
            game.GiveMana(0, "BBB");
            game.Submit(new CastSpell(0, squad.InstanceId, option: "Prowl"));
            Finish(game);
            Assert.That(Zones(cards), Is.EqualTo("Exile Exile Exile"));
        }

        [Test]
        public void BitterOrdealCountsWhatWentToAGraveyard()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock, Forest);
            ((IGameEffects)game.Engine).Destroy(new[] { game.Put(0, Bear), game.Put(1, Ogre) }.Select(c => c.InstanceId).ToList());
            game.Cast(0, Real("Bitter Ordeal"), "BBB", GameTarget.Player(1));
            Finish(game);
            Assert.That(cards.Count(c => c.Zone == ZoneType.Exile), Is.EqualTo(3), "The spell and two copies.");
        }

        [Test]
        public void NightmareIncursionCountsYourSwamps()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock);
            game.Put(0, MockDecks.BasicLand('B'));
            game.Put(0, MockDecks.BasicLand('B'));
            game.Put(1, MockDecks.BasicLand('B'));
            game.Cast(0, Real("Nightmare Incursion"), "BBBBBB", GameTarget.Player(1));
            game.ResolveStack("Ogre", "Rock");
            Assert.That((Zones(cards), game.State.PendingChoice), Is.EqualTo(("Exile Library Exile", (PendingChoice)null)));
        }

        [Test]
        public void OtherCardsThatTakeSomething()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, Rock);
            game.Cast(0, Real("Extract"), "U", GameTarget.Player(1));
            game.ResolveStack("Rock");
            Assert.That(Zones(cards), Is.EqualTo("Library Library Exile"));
            game.Cast(0, Real("Denying Wind"), "UUUUUUUUU", GameTarget.Player(1));
            game.ResolveStack("Find nothing");
            Assert.That(Zones(cards), Is.EqualTo("Library Library Exile"), "Up to seven can be none.");

            // "You may tap any untapped permanents you control with the appropriate creature type ... including creatures that haven't been under your control continuously."
            var inquisitor = game.Put(0, Real("Supreme Inquisitor"));
            for (var i = 0; i < 4; i++) game.Put(0, MockDecks.Creature("Sage", "{U}", "Wizard", 1, 1)).SummoningSickness = true;
            inquisitor.SummoningSickness = true;
            game.Use(0, inquisitor, "Search", GameTarget.Player(1));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack("Ogre", "Lightning Bolt");
            Assert.That((Zones(cards), game.Player(0).Battlefield.Count(c => c.IsTapped)), Is.EqualTo(("Exile Exile Exile", 5)));
        }

        [Test]
        public void RootwaterThiefPaysForIt()
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt);
            var thief = game.Put(0, Real("Rootwater Thief"));
            game.Fight(thief, GameTarget.Player(1));
            while (game.State.PendingChoice == null)
            {
                game.Player(0).ManaPool.Clear();
                game.GiveMana(0, "CC");
                game.Pass();
            }
            game.Say("Pay", "Ogre");
            Assert.That(Zones(cards), Is.EqualTo("Exile Library"));
        }

        [Test]
        public void LifesFinaleFillsAGraveyard()
        {
            var game = EmptyHands();
            var (cards, bear) = (Library(game, 1, Ogre, LightningBolt, Bear), game.Put(0, Bear));
            game.Cast(0, Real("Life's Finale"), "BBBBBB", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Lightning Bolt")), Is.False);
            game.Say("Ogre", "Find nothing more");
            Assert.That((Zones(cards), bear.Zone), Is.EqualTo(("Graveyard Library Library", ZoneType.Graveyard)));
        }

        [Test]
        public void QuietSpeculationFindsFlashback()
        {
            var game = EmptyHands();
            var cards = Library(game, 0, Flash("Echo"), LightningBolt, Flash("Reprise"), Flash("Encore"));
            game.Cast(0, Real("Quiet Speculation"), "UU", GameTarget.Player(0));
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Find Echo", "Find Reprise", "Find Encore", "Find nothing" }));
            game.Say("Echo", "Encore", "Find nothing more");
            Assert.That(Zones(cards), Is.EqualTo("Graveyard Library Library Graveyard"));
        }

        [Test]
        public void PhantomCarriageFindsDisturbToo()
        {
            var game = EmptyHands();
            var ghost = TwoFaced("transform", MockDecks.Card("Old Man", "{W}", "Creature — Human", "Disturb {1}{U}", 1, 1), MockDecks.Card("Old Ghost", "", "Creature — Spirit", "Flying", 1, 1));
            var cards = Library(game, 0, Flash("Echo"), ghost, LightningBolt);
            game.Cast(0, Real("Phantom Carriage"), "UUUUUU");
            game.ResolveStack("Yes");
            Assert.That(game.Options.Count, Is.EqualTo(3), string.Join(" | ", game.Options));
            game.Say("Old Man");
            Assert.That(Zones(cards), Is.EqualTo("Library Graveyard Library"));
        }

        [TestCase("Head Games")]
        [TestCase("Jester's Mask")]
        public void AHandIsChosenAnew(string name)
        {
            var game = EmptyHands();
            var cards = Library(game, 1, Forest, Forest, Rock);
            var hand = new[] { InHand(game, Ogre, 1), InHand(game, LightningBolt, 1) };
            if (name == "Head Games") game.Cast(0, Real(name), "BBBBB", GameTarget.Player(1));
            else
            {
                Assert.That(game.Resolve(0, Real(name), "CCCCC").IsTapped, Is.True);
                Tap(game, game.Put(0, Real(name)), "Target opponent", "C", GameTarget.Player(1));
            }
            game.ResolveStack();
            Assert.That(game.Options.Count, Is.EqualTo(4), "The cards from the hand are in the library now: " + string.Join(" | ", game.Options));
            game.Say("Forest", "Rock");
            Assert.That((game.Player(1).Hand.Count, cards[2].Zone, Zones(hand), game.Player(1).Library.Count), Is.EqualTo((2, ZoneType.Hand, "Library Library", 3)));
        }

        [Test]
        public void KnowledgeExploitationCastsFromALibrary()
        {
            // "You cast the instant or sorcery card as part of the resolution of this spell. It's cast from your opponent's library, not your hand."
            var game = EmptyHands();
            var cards = Library(game, 1, Ogre, LightningBolt, MockDecks.Card("Big Blast", "{X}{R}", "Sorcery", "Big Blast deals X damage to any target."));
            game.Cast(0, Real("Knowledge Exploitation"), "UUUUUUU", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Ogre")), Is.False);
            game.Say("Lightning Bolt");
            while (game.State.PendingChoice != null) game.Say(game.Options.Any(o => o.Contains(game.Player(1).Name)) ? game.Player(1).Name : game.Options[0]);
            Assert.That(cards[1].Zone, Is.EqualTo(ZoneType.Stack));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, cards[1].Zone, game.Player(1).Graveyard.Count), Is.EqualTo((37, ZoneType.Graveyard, 1)));

            // "If you can't find an instant or sorcery card that can be legally cast, or choose not to find one, skip that part of the effect."
            game.Cast(0, Real("Knowledge Exploitation"), "UUUUUUU", GameTarget.Player(1));
            game.ResolveStack("Find nothing");
            Assert.That((game.State.PendingChoice, game.State.Stack.Count, game.Player(1).Library.Count), Is.EqualTo(((PendingChoice)null, 0, 2)));
        }

        // ---------------------------------------------------------------- Everybody searches

        [Test]
        public void NewFrontiersGivesLandsToEverybody()
        {
            var game = EmptyHands(3);
            var frontiers = InHand(game, Real("New Frontiers"));
            game.GiveMana(0, "GGG");
            game.Submit(new CastSpell(0, frontiers.InstanceId, x: 2));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            // One after the other is asked, and one of them does not want to.
            while (game.State.PendingChoice != null) game.Choose(game.State.DecisionPlayerId == 1 ? game.Options.Count - 1 : 0);
            Assert.That(new[] { 0, 1, 2 }.Select(p => game.Player(p).Battlefield.Count(c => c.Name == "Forest" && c.IsTapped)), Is.EqualTo(new[] { 2, 0, 2 }));
        }

        [Test]
        public void WeirdHarvestFindsCreatures()
        {
            var game = EmptyHands();
            var (mine, theirs) = (Library(game, 0, Ogre, Bear, Rock), Library(game, 1, Bear, LightningBolt));
            var harvest = InHand(game, Real("Weird Harvest"));
            game.GiveMana(0, "GGGG");
            game.Submit(new CastSpell(0, harvest.InstanceId, x: 2));
            Finish(game);
            Assert.That((Zones(mine), Zones(theirs)), Is.EqualTo(("Hand Hand Library", "Hand Library")));
        }

        [Test]
        public void NobleBenefactorHelpsEverybody()
        {
            // "The player whose turn it is searches their library (or chooses not to), then each other player in turn order does the same."
            var game = EmptyHands();
            var (mine, theirs) = (Library(game, 0, Ogre, Bear), Library(game, 1, Rock, LightningBolt));
            var benefactor = game.Put(0, Real("Noble Benefactor"));
            ((IGameEffects)game.Engine).Destroy(new[] { benefactor.InstanceId });
            game.Notice();
            game.ResolveStack("Yes", "Bear");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("No");
            Assert.That((Zones(mine), Zones(theirs)), Is.EqualTo(("Library Hand", "Library Library")));
        }

        [Test]
        public void FromTheAshesGivesBasicLandsBack()
        {
            var game = EmptyHands();
            var tower = MockDecks.Card("Tower", "", "Land", "{T}: Add {C}.");
            foreach (var player in new[] { 0, 1, 1 }) game.Put(player, tower);
            game.Put(0, Forest);
            game.Cast(0, Real("From the Ashes"), "RRRR");
            Finish(game);
            Assert.That(new[] { 0, 1 }.Select(p => (game.Player(p).Battlefield.Count(c => c.Name == "Tower"), game.Player(p).Battlefield.Count(c => c.Name == "Forest"))), Is.EqualTo(new[] { (0, 2), (0, 2) }));
        }

        [Test]
        public void GiantsThatHelpTheOthers()
        {
            // "A player who doesn't want to shuffle their library may choose not to search for a creature card."
            var game = EmptyHands(3);
            var (mine, second, third) = (Library(game, 0, Ogre), Library(game, 1, Bear, Rock), Library(game, 2, Ogre));
            game.Cast(0, Real("Boldwyr Heavyweights"), "RRRR");
            game.ResolveStack("Yes", "Bear");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(2));
            game.Say("No");
            Assert.That((Zones(mine), Zones(second), Zones(third), second[0].ControllerId), Is.EqualTo(("Library", "Battlefield Library", "Library", 1)));

            game.ResolveStack();
            (mine, second, third) = (Library(game, 0, Forest), Library(game, 1, Forest, Rock), Library(game, 2, Forest));
            game.Cast(0, Real("Hired Giant"), "RRRR");
            Finish(game);
            Assert.That((Zones(mine), Zones(second), Zones(third)), Is.EqualTo(("Library", "Battlefield Library", "Battlefield")));
        }

        // ---------------------------------------------------------------- Who may search

        [Test]
        public void WhoeverCannotSearchLibrariesStillTakesTheRest()
        {
            // "If an effect says 'Search your library ... then shuffle your library,' your opponents shuffle their libraries even though they can't search." (Stranglehold)
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            game.Put(1, Real("Stranglehold"));
            game.Cast(0, Real("Extirpate"), "B", On(bolts[0]));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("library")), Is.False);
            game.Choose(0);
            Assert.That(Zones(bolts), Is.EqualTo("Exile Exile Library"));
            game.Cast(0, Real("Extract"), "U", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, bolts[2].Zone), Is.EqualTo(((PendingChoice)null, ZoneType.Library)));
        }

        [Test]
        public void AshiokOnlyProtectsFromSearchingYourOwnLibrary()
        {
            // "Spells and abilities your opponents control may cause other players to search their libraries." What they cannot do is cause their controller to search their own.
            var game = EmptyHands();
            game.Put(1, Real("Ashiok, Dream Render"));
            var (theirs, mine) = (Library(game, 1, Ogre, LightningBolt), Library(game, 0, Ogre, LightningBolt));
            game.Cast(0, Real("Extract"), "U", GameTarget.Player(1));
            game.ResolveStack("Ogre");
            Assert.That(Zones(theirs), Is.EqualTo("Exile Library"));
            game.Cast(0, Real("Extract"), "U", GameTarget.Player(0));
            game.ResolveStack();
            Assert.That((Zones(mine), game.State.PendingChoice), Is.EqualTo(("Library Library", (PendingChoice)null)));
        }

        [Test]
        public void OppositionAgentCaresOnlyAboutTheirOwnLibraries()
        {
            // "You control your opponents while they're searching their libraries."
            var game = EmptyHands();
            game.Put(1, Real("Opposition Agent"));
            var bolts = Spread(game, LightningBolt);
            game.Cast(0, Real("Extirpate"), "B", On(bolts[0]));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Exile all 2");
            game.GiveMana(1, "R");
            PassTo(game, 1);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().Any(a => bolts.Any(b => b.InstanceId == a.CardId)), Is.False);
        }

        // ---------------------------------------------------------------- Cards in exile that count

        [Test]
        public void BeaconBoltDoesNotCountItself()
        {
            // "Beacon Bolt is still on the stack while you count your instant and sorcery cards in your graveyard and in exile. It doesn't count itself."
            var game = EmptyHands();
            foreach (var card in game.Player(0).Exile.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.Put(0, LightningBolt, ZoneType.Exile);
            InGraveyard(game, LightningBolt);
            InGraveyard(game, Bear);
            game.Put(1, LightningBolt, ZoneType.Exile);
            var wall = game.Put(1, MockDecks.Creature("Wall", "{W}", "Wall", 0, 9));
            var beacon = game.Resolve(0, Real("Beacon Bolt"), "UUR", On(wall));
            Assert.That(wall.DamageMarked, Is.EqualTo(2));
            InHand(game, Forest);
            game.GiveMana(0, "UUR");
            game.Submit(new CastSpell(0, beacon.InstanceId, targets: new[] { On(wall) }, option: "Jump-start"));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((wall.DamageMarked, beacon.Zone), Is.EqualTo((4, ZoneType.Exile)));
        }

        [Test]
        public void CracklingDrakeCountsInAllZones()
        {
            // "The ability that defines Crackling Drake's power works in all zones."
            var game = EmptyHands();
            foreach (var card in game.Player(0).Exile.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            var drake = InHand(game, Real("Crackling Drake"));
            game.Put(0, LightningBolt, ZoneType.Exile);
            InGraveyard(game, LightningBolt);
            game.Notice();
            Assert.That(drake.Power, Is.EqualTo(2));
            // "If any exiled cards you own are face down, they have no characteristics."
            var hidden = InGraveyard(game, LightningBolt);
            Assert.That(drake.Power, Is.EqualTo(3));
            ((IGameEffects)game.Engine).ExileFaceDown(new[] { hidden.InstanceId }, 0);
            game.Notice();
            Assert.That(drake.Power, Is.EqualTo(2));
        }

        [Test]
        public void SerpentineCurveAndRalCountToo()
        {
            // "Serpentine Curve itself is not yet in your graveyard when you determine the value of X."
            var game = EmptyHands();
            foreach (var card in game.Player(0).Exile.ToList()) game.Engine.MoveCard(card, ZoneType.Library);
            game.Put(0, LightningBolt, ZoneType.Exile);
            InGraveyard(game, LightningBolt);
            game.Resolve(0, Real("Serpentine Curve"), "UUUU");
            Assert.That(game.Named(0, "Fractal").Single().Power, Is.EqualTo(3));
            var (ral, wall) = (game.Put(0, Real("Ral, Izzet Viceroy")), game.Put(1, MockDecks.Creature("Wall", "{W}", "Wall", 0, 9)));
            ((IGameEffects)game.Engine).AddCounters(ral.InstanceId, CounterType.Loyalty, 5);
            game.Use(0, ral, "deals damage", On(wall));
            game.ResolveStack();
            Assert.That(wall.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void SeizeTheStormChangesWithTheZones()
        {
            // "If you cast Seize the Storm with no instant or sorcery cards in your graveyard and no cards with flashback in exile, the Elemental will start as a 0/0 creature.
            // However, state-based actions won't be checked until after Seize the Storm has finished resolving. The Elemental will then be a 1/1 creature and survive."
            var game = EmptyHands();
            var storm = game.Resolve(0, Real("Seize the Storm"), "RRRRR");
            Assert.That(game.Named(0, "Elemental").Single().Power, Is.EqualTo(1));
            // "... the 1/1 Elemental in the above scenario will become 0/0 and die if you cast Seize the Storm from your graveyard using flashback."
            game.GiveMana(0, "RRRRRRR");
            game.Submit(new CastSpell(0, storm.InstanceId, option: "Flashback"));
            Assert.That(game.Named(0, "Elemental"), Is.Empty);
            game.ResolveStack();
            Assert.That((game.Named(0, "Elemental").Single().Power, storm.Zone), Is.EqualTo((1, ZoneType.Exile)));
        }

        [Test]
        public void RunicRepetitionFindsNaturalFlashback()
        {
            // "The card could have been exiled for any reason, not just because it was cast using flashback."
            var game = EmptyHands();
            var (echo, bolt, theirs) = (game.Put(0, Flash("Echo"), ZoneType.Exile), game.Put(0, LightningBolt, ZoneType.Exile), game.Put(1, Flash("Reprise"), ZoneType.Exile));
            var repetition = InHand(game, Real("Runic Repetition"));
            game.GiveMana(0, "UUU");
            game.AssertRejected(new CastSpell(0, repetition.InstanceId, targets: new[] { On(bolt) }), "target");
            game.AssertRejected(new CastSpell(0, repetition.InstanceId, targets: new[] { On(theirs) }), "target");
            game.Submit(new CastSpell(0, repetition.InstanceId, targets: new[] { On(echo) }));
            game.ResolveStack();
            Assert.That(echo.Zone, Is.EqualTo(ZoneType.Hand));

            // "A card that's exiled face down doesn't have any characteristics or abilities, so it can't be the target of Runic Repetition."
            ((IGameEffects)game.Engine).ExileFaceDown(new[] { echo.InstanceId }, 0);
            var other = InHand(game, Real("Runic Repetition"));
            game.GiveMana(0, "UUU");
            game.AssertRejected(new CastSpell(0, other.InstanceId, targets: new[] { On(echo) }), "target");
        }

        [Test]
        public void RootcoilCreeperReturnsACardWithFlashback()
        {
            var game = EmptyHands();
            var (echo, creeper) = (game.Put(0, Flash("Echo"), ZoneType.Exile), game.Put(0, Real("Rootcoil Creeper")));
            game.GiveMana(0, "GU");
            game.Use(0, creeper, "Return target card", On(echo));
            game.ResolveStack();
            Assert.That((echo.Zone, creeper.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Exile)));
        }

        [Test]
        public void SentinelOfLostLoreKnowsAdventures()
        {
            // "The first and second modes of Sentinel of Lost Lore's ability can target any face-up exiled card that has an Adventure as long as it's owned by an appropriate player."
            var game = EmptyHands();
            var giant = TwoFaced("adventure", MockDecks.Creature("Tall Giant", "{2}{R}", "Giant", 4, 3), MockDecks.Card("Stomp Hard", "{1}{R}", "Instant — Adventure", "Stomp Hard deals 2 damage to any target."));
            var (mine, theirs, bolt) = (game.Put(0, giant, ZoneType.Exile), game.Put(1, giant, ZoneType.Exile), InGraveyard(game, LightningBolt, 1));
            game.Cast(0, Real("Sentinel of Lost Lore"), "GGG");
            game.PassAround();
            while (game.State.PendingChoice != null)
            {
                var all = game.Options.FindIndex(o => o.Contains("Return") && o.Contains("Put") && o.Contains("Exile"));
                var theirName = game.Options.FindIndex(o => o.Contains(game.Player(1).Name));
                game.Choose(all >= 0 ? all : theirName >= 0 ? theirName : 0);
            }
            game.ResolveStack();
            Assert.That((mine.Zone, theirs.Zone, bolt.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Library, ZoneType.Exile)));
        }
    }
}

using System.Collections.Generic;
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
    /// <summary>Cards that search somebody's graveyard, hand and library for all cards with one name, and those that take any cards out of a library (701.23), with their official texts and rulings.</summary>
    public sealed partial class ExtractionTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Ogre => MockDecks.Creature("Ogre", "{2}{R}", "Ogre", 3, 3);
        private static CardDefinition Rock => MockDecks.Card("Rock", "{2}", "Artifact", "");

        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static CardInstance InGraveyard(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Graveyard);
        private static string Zones(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone));

        /// <summary>A game in which nobody has a hand.</summary>
        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        /// <summary>One in the graveyard, one in the hand and one in the library.</summary>
        private static CardInstance[] Spread(TestGame game, CardDefinition card, int player = 1) =>
            new[] { game.Put(player, card, ZoneType.Graveyard), game.Put(player, card, ZoneType.Hand), game.PutOnTop(player, card) };

        /// <summary>Four card types in a graveyard, for delirium.</summary>
        private static void FillGraveyard(TestGame game, int player = 0)
        {
            foreach (var card in new[] { Bear, Rock, Forest, Enchantment("You have hexproof.") }) game.Put(player, card, ZoneType.Graveyard);
        }

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        // ---------------------------------------------------------------- All cards with one name

        [Test]
        public void CounterboreHasToTakeWhatEverybodySees()
        {
            // "The cards you're searching for must be found if they're in the graveyard, because that's a zone everyone can see. Finding those cards in the hand and library is optional, though."
            var game = EmptyHands();
            game.Main(1);
            var others = Spread(game, LightningBolt);
            var onBattlefield = game.Put(1, MockDecks.Card("Lightning Bolt", "{1}", "Artifact", ""));
            var bolt = game.Cast(1, LightningBolt, "R", GameTarget.Player(0));
            game.Pass();
            game.Cast(0, Real("Counterbore"), "UUUUU", GameTarget.Card(bolt.InstanceId));
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "Exile all 2 of them (1 from the hand, 1 from the library)", "Exile Lightning Bolt from the hand", "Exile Lightning Bolt from the library", "Exile nothing more" }));
            game.Say("Exile nothing more");
            // "In most cases, Counterbore will exile the targeted spell. Its first sentence counters the spell, which puts it into its owner's graveyard."
            Assert.That(Zones(bolt, others[0], others[1], others[2], onBattlefield), Is.EqualTo("Exile Exile Hand Library Battlefield"));
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void CounterboreSearchesEvenWhenTheSpellCannotBeCountered()
        {
            // "If the targeted spell can't be countered (it's Vexing Shusher, for example), that spell will remain on the stack ... You still get to search for and exile all other cards with that name."
            var game = EmptyHands();
            game.Main(1);
            var others = Spread(game, Real("Vexing Shusher"));
            var shusher = game.Cast(1, Real("Vexing Shusher"), "RR");
            game.Pass();
            game.Cast(0, Real("Counterbore"), "UUUUU", GameTarget.Card(shusher.InstanceId));
            game.PassAround();
            game.Say("Exile all 2");
            Assert.That(Zones(others), Is.EqualTo("Exile Exile Exile"));
            Assert.That(shusher.Zone, Is.EqualTo(ZoneType.Stack));
            game.ResolveStack();
            Assert.That(shusher.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TheControllerOfTheSpellIsSearchedAndNotItsOwner()
        {
            // "Quash can exile cards even if the spell countered was a copy of a spell."
            var game = EmptyHands(3);
            game.Main(2);
            var (first, second) = (Spread(game, LightningBolt, 1), Spread(game, LightningBolt, 2));
            var bolt = game.Cast(2, LightningBolt, "R", GameTarget.Player(0));
            PassTo(game, 1);
            game.Cast(1, Instant("Copy target instant or sorcery spell.", "{U}"), "U", GameTarget.Card(bolt.InstanceId));
            game.PassAround();
            var copy = game.State.Stack.Last();
            Assert.That(copy.ControllerId, Is.EqualTo(1));
            PassTo(game, 0);
            game.Cast(0, Real("Quash"), "UUUU", GameTarget.Card(copy.SourceCardId));
            game.PassAround();
            game.Say("Exile all 2");
            Assert.That((Zones(first), Zones(second), bolt.Zone), Is.EqualTo(("Exile Exile Exile", "Graveyard Hand Library", ZoneType.Stack)));
        }

        [Test]
        public void SurgicalExtractionLeavesWhatYouLike()
        {
            // "'Any number of cards' means just that. If you wish, you can choose to leave some or all of the cards with the same name as the targeted card, including that card, in the zone they're in."
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            var forest = InGraveyard(game, Forest, 1);
            var extraction = InHand(game, Real("Surgical Extraction"));
            game.AssertRejected(new CastSpell(0, extraction.InstanceId, targets: new[] { On(forest) }), "target");
            game.Submit(new CastSpell(0, extraction.InstanceId, targets: new[] { On(bolts[0]) }));
            Assert.That(game.Player(0).Life, Is.EqualTo(38), "Two life instead of {B}.");
            game.PassAround();
            Assert.That(game.Options.Count, Is.EqualTo(5), string.Join(" | ", game.Options));
            game.Say("Exile Lightning Bolt from the hand", "Exile nothing more");
            Assert.That(Zones(bolts), Is.EqualTo("Graveyard Exile Library"));

            var other = InHand(game, Real("Surgical Extraction"));
            game.Submit(new CastSpell(0, other.InstanceId, targets: new[] { On(bolts[0]) }));
            game.PassAround();
            game.Say("Exile all 2");
            Assert.That(Zones(bolts), Is.EqualTo("Exile Exile Exile"));
        }

        [Test]
        public void ExtirpateHasToTakeTheGraveyard()
        {
            // "You don't have to find and exile cards with the same name as the target card in its owner's hand or library if you don't want to, but you do have to exile the cards from the player's graveyard."
            var game = EmptyHands();
            var (bolts, more) = (Spread(game, LightningBolt), InGraveyard(game, LightningBolt, 1));
            game.Cast(0, Real("Extirpate"), "B", On(more));
            var counter = InHand(game, Counterspell, 1);
            game.GiveMana(1, "UU");
            game.Pass();
            Assert.That(game.CountActions<CastSpell>(1), Is.EqualTo(0), "Split second.");
            game.Pass();
            game.Say("Exile nothing more");
            Assert.That((Zones(bolts), more.Zone, counter.Zone), Is.EqualTo(("Exile Hand Library", ZoneType.Exile, ZoneType.Hand)));
        }

        [Test]
        public void TestOfTalentsPaysForTheCardsFromTheHand()
        {
            // "Countering a spell normally puts that card into the graveyard, so that card will be there to find and exile."
            var game = EmptyHands();
            game.Main(1);
            var others = Spread(game, LightningBolt);
            InHand(game, LightningBolt, 1);
            var bolt = game.Cast(1, LightningBolt, "R", GameTarget.Player(0));
            game.Pass();
            var hand = game.Player(1).Hand.Count;
            game.Cast(0, Real("Test of Talents"), "UU", GameTarget.Card(bolt.InstanceId));
            game.ResolveStack("Exile all 5 of them (2 from the graveyard, 2 from the hand, 1 from the library)");
            Assert.That((bolt.Zone, Zones(others), game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile", 0)), "Two cards are gone, and two are drawn.");
            Assert.That(game.Player(1).Hand.Any(c => c.Name == "Lightning Bolt"), Is.False);
        }

        [Test]
        public void TheEndCostsLessForWhoeverIsNearTheirs()
        {
            // "The cost-reduction ability of The End doesn't change its mana cost or mana value, only the total cost you pay."
            var game = EmptyHands();
            var ogre = game.Put(1, Ogre);
            var others = Spread(game, Ogre);
            var end = InHand(game, Real("The End"));
            game.GiveMana(0, "BB");
            game.Player(0).Life = 6;
            game.AssertRejected(new CastSpell(0, end.InstanceId, targets: new[] { On(ogre) }), "mana");
            game.Player(0).Life = 5;
            game.Submit(new CastSpell(0, end.InstanceId, targets: new[] { On(ogre) }));
            Assert.That(end.ManaValue, Is.EqualTo(4));
            var hand = game.Player(1).Hand.Count;
            game.ResolveStack("Exile all 3");
            Assert.That((ogre.Zone, Zones(others), game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile", 0)));
        }

        [Test]
        public void ABackFaceHasNoOtherCardsWithItsName()
        {
            // "If the permanent that's exiled was the back face of a double-faced card, you will not be able to exile any additional cards, because those cards have only their front-face characteristics."
            var game = EmptyHands();
            var card = TwoFaced("transform", MockDecks.Creature("Day Man", "{U}", "Human", 1, 1), MockDecks.Creature("Night Fly", "", "Insect", 3, 2));
            var (front, others) = (game.Put(1, card), Spread(game, card));
            game.Resolve(0, Instant("Transform target creature."), "G", On(front));
            Assume.That(front.Name, Is.EqualTo("Night Fly"));
            game.Cast(0, Real("The End"), "BBBB", On(front));
            game.ResolveStack();
            Assert.That((front.Zone, Zones(others), game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, "Graveyard Hand Library", (PendingChoice)null)));
        }

        [Test]
        public void DeicideKnowsAGodInExile()
        {
            // "Deicide looks at the card in exile, not the permanent that was exiled, to determine if it is a God. ... it won't matter what your devotion to its color(s) was."
            var game = EmptyHands();
            var god = MockDecks.Card("Quiet God", "{2}{W}", "Legendary Enchantment Creature — God", "As long as your devotion to white is less than five, Quiet God isn't a creature.", 5, 6);
            var (there, others) = (game.Put(1, god), Spread(game, god));
            Assume.That(there.IsCreature, Is.False);
            game.Cast(0, Real("Deicide"), "WW", On(there));
            game.ResolveStack("Exile all 3");
            Assert.That((there.Zone, Zones(others)), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile")));

            var moon = Enchantment("You have hexproof.");
            var (plain, more) = (game.Put(0, moon), Spread(game, moon, 0));
            game.Cast(0, Real("Deicide"), "WW", On(plain));
            game.ResolveStack();
            Assert.That((plain.Zone, Zones(more), game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, "Graveyard Hand Library", (PendingChoice)null)), "It is no God card.");
        }

        [Test]
        public void DeadlyCoverUpMayTakeABasicLand()
        {
            // "Unlike many other effects of this kind, Deadly Cover-Up allows its controller to exile a basic land."
            var game = EmptyHands();
            foreach (var card in game.Player(1).Library.Where(c => c.Name == "Forest").ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            foreach (var _ in new int[3]) InGraveyard(game, Bear);
            game.PutOnTop(1, Ogre);
            var (forests, bear) = (Spread(game, Forest), game.Put(1, Bear));
            var cover = InHand(game, Real("Deadly Cover-Up"));
            game.GiveMana(0, "BBBBB");
            game.Submit(new CastSpell(0, cover.InstanceId));
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Say(game.Options.First(o => o.ToLowerInvariant().Contains("evidence")));
            while (game.State.PendingChoice != null) game.Choose(0);
            var hand = game.Player(1).Hand.Count;
            game.ResolveStack("Exile Forest");
            Assert.That(game.Options[0], Does.Contain("Exile all 2 of them"));
            game.Choose(0);
            Assert.That((bear.Zone, Zones(forests), game.Player(1).Hand.Count - hand), Is.EqualTo((ZoneType.Graveyard, "Exile Exile Exile", 0)), "One left the hand, and one was drawn for it.");
        }

        [Test]
        public void DeadlyCoverUpWithoutEvidenceOnlyDestroys()
        {
            var game = EmptyHands();
            var (bolts, bear) = (Spread(game, LightningBolt), game.Put(1, Bear));
            game.Cast(0, Real("Deadly Cover-Up"), "BBBBB");
            game.ResolveStack();
            Assert.That((bear.Zone, Zones(bolts), game.State.PendingChoice), Is.EqualTo((ZoneType.Graveyard, "Graveyard Hand Library", (PendingChoice)null)));
        }

        [Test]
        public void KotoseMayPlayOneOfThem()
        {
            // "You may play exactly one of the exiled cards. Once you play one of them, the others will remain in exile."
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            var kotose = game.Cast(0, Real("Kotose, the Silent Spider"), "UUBBB");
            game.ResolveStack("Exile all 2");
            Assert.That((kotose.Zone, Zones(bolts)), Is.EqualTo((ZoneType.Battlefield, "Exile Exile Exile")));
            game.GiveMana(0, "GG");
            game.Submit(new CastSpell(0, bolts[1].InstanceId, targets: new[] { GameTarget.Player(1) }));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "Mana of any color.");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => bolts.Any(b => b.InstanceId == a.CardId)), Is.False);
        }

        [Test]
        public void KotoseInOtherHandsEndsIt()
        {
            // "If another player gains control of Kotose, the Silent Spider, you won't be able to play any of the exiled cards, even if you later regain control of it."
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            var kotose = game.Cast(0, Real("Kotose, the Silent Spider"), "UUBBB");
            game.ResolveStack("Exile all 2");
            game.GiveMana(0, "R");
            bool CanPlay() => LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Any(a => bolts.Any(b => b.InstanceId == a.CardId));
            Assert.That(CanPlay(), Is.True);
            game.Pass();
            game.Cast(1, Instant("Gain control of target creature until end of turn."), "G", On(kotose));
            game.ResolveStack();
            PassTo(game, 0);
            Assert.That((kotose.ControllerId, CanPlay()), Is.EqualTo((1, false)));
            game.Main(1);
            game.Main(0);
            game.GiveMana(0, "R");
            Assert.That((kotose.ControllerId, CanPlay()), Is.EqualTo((0, false)));
        }

        [Test]
        public void ThoughtHemorrhageIsOneInstanceOfDamage()
        {
            // "If the targeted player has multiple cards with the chosen name in their hand, the damage dealt by Thought Hemorrhage is all considered to be the same instance of damage."
            var game = EmptyHands();
            var (bolts, more) = (Spread(game, LightningBolt), InHand(game, LightningBolt, 1));
            game.Put(1, MockDecks.Card("Tally", "{G}", "Enchantment", "Whenever you're dealt damage, put a charge counter on this enchantment."));
            game.Cast(0, Real("Thought Hemorrhage"), "RRBB", GameTarget.Player(1));
            game.PassAround();
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.CardName));
            Assert.That(game.Options.Any(o => o == "Forest"), Is.False, "A nonland card name.");
            game.Say("Lightning Bolt");
            Assert.That(game.Player(1).Life, Is.EqualTo(34));
            game.Say("Exile nothing more");
            game.ResolveStack();
            Assert.That((Zones(bolts), more.Zone, game.Named(1, "Tally").Single().GetCounters("charge")), Is.EqualTo(("Exile Hand Library", ZoneType.Hand, 1)));
        }

        [Test]
        public void LobotomyWithoutACardStillSearches()
        {
            // "If the player has no cards in their hand, you still get to look through their deck, but you do not get to exile any cards."
            var game = EmptyHands();
            game.Cast(0, Real("Lobotomy"), "UUBB", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)));

            InHand(game, Forest, 1);
            var bolts = Spread(game, LightningBolt);
            game.Cast(0, Real("Lobotomy"), "UUBB", GameTarget.Player(1));
            game.ResolveStack();
            // There is only one card to choose, because a Forest is a basic land card.
            if (game.Options[0].StartsWith("Choose")) game.Choose(0);
            game.Say("Exile all 2");
            Assert.That(Zones(bolts), Is.EqualTo("Exile Exile Exile"));
        }

        [Test]
        public void ReapIntellectSearchesForEveryName()
        {
            // "You can choose to leave cards with those names in the zone they are in. You don't have to exile them."
            var game = EmptyHands();
            var (bolts, ogres) = (Spread(game, LightningBolt), Spread(game, Ogre));
            var reap = InHand(game, Real("Reap Intellect"));
            game.GiveMana(0, "UUBBBB");
            game.Submit(new CastSpell(0, reap.InstanceId, targets: new[] { GameTarget.Player(1) }, x: 2));
            game.ResolveStack("Exile Lightning Bolt", "Exile Ogre");
            Assert.That(game.Options.Count(o => o.StartsWith("Exile Lightning Bolt") || o.StartsWith("Exile Ogre")), Is.EqualTo(4));
            game.Say("Exile Lightning Bolt from the library", "Exile Ogre from the graveyard", "Exile nothing more");
            Assert.That((Zones(bolts), Zones(ogres)), Is.EqualTo(("Graveyard Exile Exile", "Exile Exile Library")));
        }

        [Test]
        public void ReapIntellectWithoutACardSearchesNothing()
        {
            // "If you don't exile any cards from the player's hand, you don't search that player's library."
            var game = EmptyHands();
            Spread(game, LightningBolt);
            var reap = InHand(game, Real("Reap Intellect"));
            game.GiveMana(0, "UUBBBB");
            game.Submit(new CastSpell(0, reap.InstanceId, targets: new[] { GameTarget.Player(1) }, x: 2));
            game.ResolveStack("None");
            Assert.That((game.State.PendingChoice, game.State.Stack.Count, game.Player(1).Exile.Count(c => c.Name == "Lightning Bolt")), Is.EqualTo(((PendingChoice)null, 0, 0)));
        }

        [Test]
        public void PickTheBrainNeedsDeliriumToSearch()
        {
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            game.Cast(0, Real("Pick the Brain"), "BBB", GameTarget.Player(1));
            game.ResolveStack();
            Finish(game);
            Assert.That(Zones(bolts), Is.EqualTo("Graveyard Exile Library"));

            FillGraveyard(game);
            var more = InHand(game, LightningBolt, 1);
            game.Cast(0, Real("Pick the Brain"), "BBB", GameTarget.Player(1));
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((Zones(bolts), more.Zone), Is.EqualTo(("Exile Exile Exile", ZoneType.Exile)));

            // "If there is no nonland card to choose, and you have four or more card types among cards in your graveyard, you'll search that player's library even though you won't be able to find any cards."
            InHand(game, Forest, 1);
            game.Cast(0, Real("Pick the Brain"), "BBB", GameTarget.Player(1));
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)));
        }

        [Test]
        public void InvasiveSurgeryLooksAfterCountering()
        {
            // "Invasive Surgery's delirium ability isn't checked until after the sorcery spell has been countered. If that spell is put into your graveyard, it will be counted."
            var game = EmptyHands();
            foreach (var card in new[] { Bear, Rock, Forest }) InGraveyard(game, card);
            var drill = Sorcery("You gain 1 life.");
            var others = Spread(game, drill, 0);
            game.Engine.MoveCard(others[0], ZoneType.Hand);
            var spell = game.Cast(0, drill, "G");
            game.Cast(0, Real("Invasive Surgery"), "U", GameTarget.Card(spell.InstanceId));
            game.ResolveStack();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "Creature, artifact, land, and now a sorcery.");
            game.Say("Exile all 4");
            Assert.That((spell.Zone, Zones(others)), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile")));
        }

        [Test]
        public void NecromentiaGivesZombiesToTheOtherPlayer()
        {
            var game = EmptyHands();
            var (bolts, more) = (Spread(game, LightningBolt), InHand(game, LightningBolt, 1));
            game.Cast(0, Real("Necromentia"), "BBB", GameTarget.Player(1));
            game.PassAround();
            Assert.That(game.Options.Any(o => o == "Forest"), Is.False, "No basic land card name.");
            game.Say("Lightning Bolt", "Exile all 4");
            Assert.That((Zones(bolts), more.Zone, game.Named(1, "Zombie").Count, game.Named(0, "Zombie").Count), Is.EqualTo(("Exile Exile Exile", ZoneType.Exile, 2, 0)));
        }

        [Test]
        public void LostLegacyDrawsForTheHand()
        {
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            InGraveyard(game, Rock, 1);
            game.Cast(0, Real("Lost Legacy"), "BBB", GameTarget.Player(1));
            game.PassAround();
            Assert.That(game.Options.Any(o => o == "Forest" || o == "Rock"), Is.False, "A nonartifact, nonland card name.");
            game.Say("Lightning Bolt", "Exile all 3");
            Assert.That((Zones(bolts), game.Player(1).Hand.Count), Is.EqualTo(("Exile Exile Exile", 1)));
        }

        [Test]
        public void UnmooredEgoFindsUpToFour()
        {
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt).Concat(Enumerable.Range(0, 3).Select(_ => InGraveyard(game, LightningBolt, 1))).ToArray();
            game.Cast(0, Real("Unmoored Ego"), "UBB", GameTarget.Player(1));
            game.ResolveStack("Lightning Bolt");
            Assert.That(game.Options.Any(o => o.StartsWith("Exile all")), Is.False, "Six are more than four.");
            game.Say("from the graveyard", "from the graveyard", "from the graveyard", "from the hand");
            Assert.That((bolts.Count(b => b.Zone == ZoneType.Exile), game.State.PendingChoice, game.Player(1).Hand.Count), Is.EqualTo((4, (PendingChoice)null, 1)));
        }

        [Test]
        public void TheStoneBrainMayNameABasicLand()
        {
            // "Unlike most effects of this kind, The Stone Brain's ability allows its controller to choose the name of a basic land."
            var game = EmptyHands();
            var brain = game.Put(0, Real("The Stone Brain"));
            InGraveyard(game, Forest, 1);
            game.GiveMana(0, "CC");
            var library = game.Player(1).Library.Count;
            game.Use(0, brain, "Choose a card name", GameTarget.Player(1));
            game.ResolveStack("Forest");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((brain.Zone, game.Player(1).Library.Count), Is.EqualTo((ZoneType.Exile, library - 3)), "One from the graveyard and three from the library.");
        }

        [Test]
        public void DispossessNamesAnArtifact()
        {
            var game = EmptyHands();
            var rocks = Spread(game, Rock);
            game.Cast(0, Real("Dispossess"), "BBB", GameTarget.Player(1));
            game.PassAround();
            // There is only one artifact whose name you know, so nobody is asked about the name.
            game.Say("Exile all 3");
            Assert.That(Zones(rocks), Is.EqualTo("Exile Exile Exile"));
        }

        [Test]
        public void CranialExtractionTakesTheGraveyard()
        {
            var game = EmptyHands();
            var bolts = Spread(game, LightningBolt);
            game.Cast(0, Real("Cranial Extraction"), "BBBB", GameTarget.Player(1));
            game.ResolveStack("Lightning Bolt", "Exile Lightning Bolt from the library", "Exile nothing more");
            Assert.That(Zones(bolts), Is.EqualTo("Exile Hand Exile"));
        }

        [Test]
        public void EradicateUsesTheNameOnTheBattlefield()
        {
            // "If a copy card is targeted by this effect, you get to look for another copy of the card it is copying."
            var game = EmptyHands();
            var ogres = Spread(game, Ogre);
            game.Put(0, Ogre);
            game.Main(1);
            var clone = game.Cast(1, MockDecks.Card("Mirror Man", "{U}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0), "U");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say("Ogre");
            Assert.That(clone.Name, Is.EqualTo("Ogre"));
            game.Main(0);
            game.Cast(0, Real("Eradicate"), "BBBB", On(clone));
            game.ResolveStack("Exile all 2");
            Assert.That((clone.Zone, Zones(ogres)), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile")));
        }

        [Test]
        public void AFaceDownCreatureHasNoName()
        {
            // "A face-down creature has no name, so no card can possibly share a name with it (not even other cards with no name)."
            var game = EmptyHands();
            var bears = Spread(game, Bear, 0);
            game.PutOnTop(0, Bear);
            game.Resolve(0, Sorcery("Manifest the top card of your library."), "G");
            var hidden = game.Player(0).Battlefield.Single();
            game.Cast(0, Real("Eradicate"), "BBBB", On(hidden));
            game.ResolveStack();
            Assert.That((hidden.Zone, Zones(bears), game.State.PendingChoice), Is.EqualTo((ZoneType.Exile, "Graveyard Hand Library", (PendingChoice)null)));
        }

        [Test]
        public void SplinterFindsCardsByNameAndNotByType()
        {
            // "Splinter can target and exile cards that aren't always artifacts, but are artifacts when Splinter is cast and resolves ... Splinter's exile effect only looks for cards by name, not type."
            var game = EmptyHands();
            var (bear, other, bears) = (game.Put(1, Bear), game.Put(1, Bear), Spread(game, Bear));
            game.Resolve(0, Instant("Target creature becomes an artifact in addition to its other types until end of turn."), "G", On(bear));
            game.Cast(0, Real("Splinter"), "GGGG", On(bear));
            game.ResolveStack("Exile all 2");
            // "Does not exile other cards of the same name that are on the battlefield."
            Assert.That((bear.Zone, other.Zone, Zones(bears)), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, "Exile Exile Exile")));
        }

        [TestCase("Scour", "WWWW", "Enchantment", false)]
        [TestCase("Sowing Salt", "RRRR", "Land", false)]
        [TestCase("Crumble to Dust", "RRRR", "Land", true)]
        public void ExiledPermanentsTakeTheOthersWithThem(string name, string mana, string type, bool isAnyNumber)
        {
            var game = EmptyHands();
            var card = MockDecks.Card("Lone Place", "", type, "");
            var (there, others) = (game.Put(1, card), Spread(game, card));
            game.Cast(0, Real(name), mana, On(there));
            game.ResolveStack(isAnyNumber ? "Exile all 3" : "Exile all 2");
            Assert.That((there.Zone, Zones(others)), Is.EqualTo((ZoneType.Exile, "Exile Exile Exile")));
        }

        [Test]
        public void HauntingEchoesTakesEveryNameOfAGraveyard()
        {
            // "While you're searching the player's library, you don't have to find all the cards with the same name as an exiled card if you don't want to."
            var game = EmptyHands();
            var (bolts, ogres, forest) = (Spread(game, LightningBolt), Spread(game, Ogre), InGraveyard(game, Forest, 1));
            game.Cast(0, Real("Haunting Echoes"), "BBBBB", GameTarget.Player(1));
            game.ResolveStack("Exile Lightning Bolt from the library", "Exile nothing more");
            Assert.That((Zones(bolts), Zones(ogres), forest.Zone), Is.EqualTo(("Exile Hand Exile", "Exile Hand Library", ZoneType.Graveyard)), "Neither a basic land nor the hand.");
        }

        [Test]
        public void ShimianSpecterTakesWhatItSees()
        {
            // "Finding those cards in the hand and library is optional, because those zones are hidden (even if the hand is temporarily revealed)."
            var game = EmptyHands();
            var (bolts, specter) = (Spread(game, LightningBolt), game.Put(0, Real("Shimian Specter")));
            game.Fight(specter, GameTarget.Player(1));
            while (game.State.PendingChoice == null) game.Pass();
            if (game.Options[0].StartsWith("Choose")) game.Choose(0);
            game.Say("Exile nothing more");
            Assert.That(Zones(bolts), Is.EqualTo("Exile Hand Library"));
        }

        [Test]
        public void MimeofactureTakesAnotherOne()
        {
            var game = EmptyHands();
            var (rock, others) = (game.Put(1, Rock), Spread(game, Rock));
            game.Cast(0, Real("Mimeofacture"), "UUUU", On(rock));
            game.ResolveStack("Rock");
            Assert.That((others[2].Zone, others[2].ControllerId, rock.ControllerId, Zones(others[0], others[1])), Is.EqualTo((ZoneType.Battlefield, 0, 1, "Graveyard Hand")));
        }
    }
}

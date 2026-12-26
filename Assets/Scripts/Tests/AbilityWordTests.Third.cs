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
    // Other cards that were read together with those for ability words: numbers "for every three", the top card of the library, exploring, and what is checked as something resolves.
    public sealed partial class AbilityWordTests
    {
        private static readonly CardDefinition Bird = MockDecks.Creature("Bird", "{1}", "Bird", 1, 1);
        private static readonly CardDefinition Life = Instant("You gain 1 life.");

        // ---------------------------------------------------------------- Djinn of Wishes

        /// <summary>A Djinn with its counters that has just used one of them on this card.</summary>
        private static (TestGame Game, CardInstance Djinn, CardInstance Top) Wish(CardDefinition top, int turnOf = 0)
        {
            var game = EmptyHands();
            var djinn = game.Resolve(0, Real("Djinn of Wishes"), "UUCCC");
            Assert.That(djinn.GetCounters("wish"), Is.EqualTo(3));
            if (turnOf == 1)
            {
                game.AdvanceTo(TurnStep.Upkeep, 1);
                PassTo(game, 0);
            }
            var card = game.PutOnTop(0, top);
            game.GiveMana(0, "UUCC");
            game.Use(0, djinn, "Reveal the top card");
            Assert.That(djinn.GetCounters("wish"), Is.EqualTo(2), "The counter is a part of the cost.");
            game.PassAround();
            return (game, djinn, card);
        }

        [Test]
        public void TheDjinnGivesASpellForFree()
        {
            var (game, _, bear) = Wish(Bear);
            game.Say("Cast Bear");
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Stack));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AWishThatIsNotUsedIsExiled()
        {
            var (game, _, bear) = Wish(Bear);
            game.Choose(game.Options.Count - 1);
            Assert.That((bear.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Exile, 0)));
        }

        [Test]
        public void AWishWorksInTheTurnOfAnotherPlayer()
        {
            // "A spell cast this way may be cast at a time you normally wouldn't be able to cast a spell of that type."
            var (game, _, bear) = Wish(Bear, turnOf: 1);
            game.Say("Cast Bear");
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AWishForALandUsesUpTheLandOfTheTurn()
        {
            // "If the revealed card is a land, you can play it only if it's your turn and you haven't yet played a land this turn."
            var (game, djinn, land) = Wish(Forest);
            game.Say("Forest");
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));

            var second = game.PutOnTop(0, Forest);
            game.GiveMana(0, "UUCC");
            game.Use(0, djinn, "Reveal the top card");
            game.ResolveStack();
            Assert.That((second.Zone, djinn.GetCounters("wish")), Is.EqualTo((ZoneType.Exile, 1)));

            (game, _, land) = Wish(Forest, turnOf: 1);
            Assert.That((game.State.PendingChoice == null, land.Zone), Is.EqualTo((true, ZoneType.Exile)));
        }

        [Test]
        public void TheDjinnHasThreeWishes()
        {
            var game = EmptyHands();
            var djinn = game.Resolve(0, Real("Djinn of Wishes"), "UUCCC");
            for (var i = 0; i < 3; i++)
            {
                game.PutOnTop(0, Life);
                game.GiveMana(0, "UUCC");
                game.Use(0, djinn, "Reveal the top card");
                game.ResolveStack();
                game.Choose(0);
                game.ResolveStack();
            }
            game.GiveMana(0, "UUCC");
            game.AssertRejected(new ActivateAbility(0, djinn.InstanceId, 0), "");
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        // ---------------------------------------------------------------- Numbers

        [TestCase("WUBRGCC", 5)]
        [TestCase("UUUUUUR", 2)]
        [TestCase("CCCCCCC", 0)]
        public void TranscendentArchaicDrawsForItsColors(string mana, int cards)
        {
            var game = EmptyHands();
            game.Resolve(0, Real("Transcendent Archaic"), mana);
            game.PassAround();
            if (cards > 0) game.Say("Yes");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count), Is.EqualTo(cards > 0 ? (cards - 2, 2) : (0, 0)));
        }

        [Test]
        public void TranscendentArchaicDiscardsNothingWithoutADraw()
        {
            // Without a card that was drawn there is nothing to discard for, whether the player did not want any or could not draw.
            var game = EmptyHands();
            var other = InHand(game, Forest);
            game.Resolve(0, Real("Transcendent Archaic"), "WUBRGCC");
            game.PassAround();
            game.Say("No");
            Assert.That((other.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, 1)));

            game = EmptyHands();
            other = InHand(game, Forest);
            game.Put(1, Enchantment("Players can't draw cards."));
            game.Resolve(0, Real("Transcendent Archaic"), "WUBRGCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Say("Yes");
            Assert.That((other.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void DarkMatterManipulatorCountsInSevens()
        {
            var game = EmptyHands();
            for (var i = 0; i < 3; i++) InGraveyard(game, Forest);
            var manipulator = game.Resolve(0, Real("Dark Matter Manipulator"), "B");
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, Sizes(manipulator)), Is.EqualTo((6, "1/2")));
            InGraveyard(game, Forest);
            Assert.That(Sizes(manipulator), Is.EqualTo("3/2"));
            for (var i = 0; i < 6; i++) InGraveyard(game, Forest);
            for (var i = 0; i < 9; i++) InGraveyard(game, Forest, 1);
            Assert.That(Sizes(manipulator), Is.EqualTo("3/2"));
            InGraveyard(game, Forest);
            Assert.That(Sizes(manipulator), Is.EqualTo("5/2"));
        }

        [TestCase(5, "3/3 3/3")]
        [TestCase(6, "4/4 4/4")]
        [TestCase(2, "2/2 2/2")]
        public void RecursiveRecruitmentCountsWhatIsLeftInTheGraveyard(int others, string sizes)
        {
            var game = EmptyHands();
            var recruitment = InGraveyard(game, Real("Recursive Recruitment"));
            for (var i = 0; i < others; i++) InGraveyard(game, Forest);
            game.GiveMana(0, "UBCCCCCC");
            game.Submit(new CastSpell(0, recruitment.InstanceId, option: "Flashback"));
            game.ResolveStack();
            Assert.That((Sizes(game.Named(0, "Cadet").ToArray()), recruitment.Zone), Is.EqualTo((sizes, ZoneType.Exile)));
        }

        [Test]
        public void RecursiveRecruitmentFromTheHandGivesNoCounters()
        {
            var game = EmptyHands();
            for (var i = 0; i < 9; i++) InGraveyard(game, Forest);
            game.Resolve(0, Real("Recursive Recruitment"), "UBCC");
            var cadets = game.Named(0, "Cadet").ToArray();
            Assert.That(Sizes(cadets), Is.EqualTo("2/2 2/2"));
            Assert.That(cadets.All(c => c.Effective.HasType("Wizard") && c.Effective.HasType("Soldier") && c.Effective.Colors.Count == 0), Is.True);
        }

        // ---------------------------------------------------------------- Exploring

        [Test]
        public void JanewayLetsEverybodyExplore()
        {
            var game = EmptyHands();
            var land = game.PutOnTop(0, Forest);
            var janeway = game.Resolve(0, Real("Captain Kathryn Janeway"), "GCCC");
            game.ResolveStack();
            Assert.That((land.Zone, Sizes(janeway)), Is.EqualTo((ZoneType.Hand, "2/3")));

            var spell = game.PutOnTop(0, Life);
            var bear = game.Resolve(0, Bear, "GC");
            game.ResolveStack("graveyard");
            Assert.That((spell.Zone, Sizes(bear, janeway)), Is.EqualTo((ZoneType.Graveyard, "3/3 2/3")));

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            spell = game.PutOnTop(1, Life);
            game.Resolve(1, Bear, "GC");
            game.ResolveStack();
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Library), "Only creatures that you control.");
        }

        [Test]
        public void ACreatureThatIsGoneStillExplores()
        {
            // "If you reveal a nonland card this way, you won't put a +1/+1 counter on anything, but you may put the revealed card into your graveyard."
            var game = EmptyHands();
            var janeway = game.Put(0, Real("Captain Kathryn Janeway"));
            var spell = game.PutOnTop(0, Life);
            var bear = game.Resolve(0, Bear, "GC");
            game.Resolve(0, LightningBolt, "R", On(bear));
            Assert.That((bear.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack("graveyard");
            Assert.That((spell.Zone, Sizes(janeway), bear.GetCounters("+1/+1")), Is.EqualTo((ZoneType.Graveyard, "2/3", 0)));

            game = EmptyHands();
            game.Put(0, Real("Captain Kathryn Janeway"));
            var land = game.PutOnTop(0, Forest);
            bear = game.Resolve(0, Bear, "GC");
            game.Resolve(0, LightningBolt, "R", On(bear));
            game.ResolveStack();
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void JanewayPlaysOneMoreLand()
        {
            // "If you control both Captain Janeway and Exploration [...], you'll be able to play three lands during each of your turns."
            var game = EmptyHands();
            game.Put(0, Real("Captain Kathryn Janeway"));
            game.Put(0, Enchantment("You may play an additional land on each of your turns."));
            var lands = Enumerable.Range(0, 4).Select(_ => InHand(game, Forest)).ToList();
            foreach (var land in lands.Take(3)) game.Submit(new PlayLand(0, land.InstanceId));
            game.AssertRejected(new PlayLand(0, lands[3].InstanceId), "");
        }

        [Test]
        public void SuluExploresWheneverHeIsTapped()
        {
            var game = EmptyHands();
            var sulu = game.Put(0, Real("Lieutenant Hikaru Sulu"));
            var wall = game.Put(1, Creature("{1}", "Wall", 0, 5));
            game.PutOnTop(0, Life);
            game.GiveMana(0, "UCC");
            game.Submit(new ActivateAbility(0, sulu.InstanceId, 0, new[] { On(sulu) }));
            game.ResolveStack();
            Assert.That((sulu.HasKeyword(Keyword.CannotBeBlocked), wall.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo((true, false)));
            game.Attack((sulu, GameTarget.Player(1)));
            game.ResolveStack("Leave");
            Assert.That(Sizes(sulu), Is.EqualTo("4/4"));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));

            // Something else taps him.
            sulu.IsTapped = false;
            game.PutOnTop(0, Life);
            game.Resolve(0, Instant("Tap target creature."), "G", On(sulu));
            game.ResolveStack("Leave");
            Assert.That(Sizes(sulu), Is.EqualTo("5/5"));
        }

        // ---------------------------------------------------------------- Officers

        [Test]
        public void HarryKimLooksUpToLargerCreatures()
        {
            // "If a creature you control with power less than or equal to Ensign Kim's power enters, Ensign Kim's first ability doesn't trigger at all."
            var game = EmptyHands();
            var kim = game.Put(0, Real("Ensign Harry Kim, Operations"));
            game.Resolve(0, Bird, "C");
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
            game.Resolve(0, Bear, "GC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(Sizes(kim), Is.EqualTo("2/3"));
            game.Resolve(0, Bear, "GC");
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));

            // "It'll check to see if the power of the creature that entered is still greater than Ensign Kim's power."
            game.Resolve(0, Creature("{3}", "Ogre", 3, 3), "CCC");
            ((IGameEffects)game.Engine).AddCounters(kim.InstanceId, "+1/+1", 1);
            game.ResolveStack();
            Assert.That(Sizes(kim), Is.EqualTo("3/4"));

            // "If the entering creature leaves the battlefield while Ensign Kim's first ability is still on the stack, use its power as it last existed on the battlefield."
            var giant = game.Resolve(0, Creature("{5}", "Giant", 5, 3), "CCCCC");
            game.Resolve(0, LightningBolt, "R", On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(Sizes(kim), Is.EqualTo("4/5"));
        }

        [Test]
        public void HarryKimPaysWithCountersOfDifferentCreatures()
        {
            var game = EmptyHands();
            var (kim, bear, theirs) = (game.Put(0, Real("Ensign Harry Kim, Operations")), game.Put(0, Bear), game.Put(1, Bear));
            var effects = (IGameEffects)game.Engine;
            effects.AddCounters(theirs.InstanceId, "+1/+1", 5);
            effects.AddCounters(kim.InstanceId, "+1/+1", 1);
            game.GiveMana(0, "CC");
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, kim.InstanceId, 0)), Is.Not.Null, "Only one counter is on your own creatures.");
            effects.AddCounters(bear.InstanceId, "+1/+1", 1);
            game.Submit(new ActivateAbility(0, kim.InstanceId, 0));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((Sizes(kim, bear, theirs), game.Player(0).Hand.Count), Is.EqualTo(("1/2 2/2 7/7", 1)));
        }

        [Test]
        public void BurnhamGrowsTheSecondTime()
        {
            var game = EmptyHands(3);
            var burnham = game.Put(0, Real("Captain Michael Burnham"));
            game.Put(0, Enchantment("You may play three additional lands on each of your turns."));
            foreach (var size in new[] { "3/3", "4/4", "4/4" })
            {
                game.Submit(new PlayLand(0, InHand(game, Forest).InstanceId));
                game.ResolveStack();
                Assert.That(Sizes(burnham), Is.EqualTo(size));
            }
            Assert.That(string.Join(" ", game.State.Players.Select(p => p.Life)), Is.EqualTo("40 37 37"));

            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            foreach (var size in new[] { "4/4", "5/5" })
            {
                game.Submit(new PlayLand(0, InHand(game, Forest).InstanceId));
                game.ResolveStack();
                Assert.That(Sizes(burnham), Is.EqualTo(size));
            }
        }

        [Test]
        public void VivVisionDrawsWhenSheIsLarge()
        {
            var game = EmptyHands();
            var viv = game.Resolve(0, Real("Viv Vision, Teen Synthezoid"), "CCC");
            game.GiveMana(0, "CCC");
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, viv.InstanceId, 0)), Is.Not.Null);
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, viv.InstanceId, 0));
            game.ResolveStack();
            Assert.That(Sizes(viv), Is.EqualTo("4/4"));
            viv.SummoningSickness = false;
            game.Attack((viv, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));

            game = EmptyHands();
            viv = game.Put(0, Real("Viv Vision, Teen Synthezoid"));
            game.Attack((viv, GameTarget.Player(1)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "The \"if\" comes at the end, so it only counts as the ability resolves.");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
        }

        [TestCase("Fish")]
        [TestCase("Octopus")]
        [TestCase("Otter")]
        [TestCase("Seal")]
        [TestCase("Serpent")]
        [TestCase("Whale")]
        [TestCase("Shark", 0)]
        public void UnagisSprayLikesCreaturesOfTheSea(string type, int cards = 1)
        {
            // "Unagi's Spray checks if you control a Fish, Octopus, Otter, Seal, Serpent, or Whale when it resolves, not when it is cast."
            var game = EmptyHands();
            var ogre = game.Put(1, Creature("{4}", "Ogre", 5, 5));
            game.Put(1, Creature("{U}", "Fish"));
            game.Cast(0, Real("Unagi's Spray"), "U", On(ogre));
            game.Put(0, Creature("{U}", type));
            game.ResolveStack();
            Assert.That((Sizes(ogre), game.Player(0).Hand.Count), Is.EqualTo(("1/5", cards)));
        }

        [Test]
        public void UnagisSprayDrawsNothingWithoutItsTarget()
        {
            var game = EmptyHands();
            var ogre = game.Put(1, Creature("{4}", "Ogre", 5, 5));
            game.Put(0, Creature("{U}", "Fish"));
            game.Cast(0, Real("Unagi's Spray"), "U", On(ogre));
            game.Engine.MoveCard(ogre, ZoneType.Exile);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(0));
        }
    }
}

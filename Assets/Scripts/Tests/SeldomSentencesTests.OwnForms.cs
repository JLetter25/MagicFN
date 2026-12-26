using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // More cards that say something no other card says in the same way, continued from SeldomSentencesTests.OwnTurns.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Mirror => MockDecks.Card("Mirror", "{3}{U}", "Creature — Shapeshifter", "You may have this creature enter as a copy of any creature on the battlefield.", 0, 0);
        private static CardDefinition Island => MockDecks.BasicLand('U');

        [Test]
        public void VesuvanShapeshifterIsACopyUntilItIsTurnedFaceDown()
        {
            var game = Start();
            var spy = game.Put(1, MockDecks.Card("Scout", "{2}{G}", "Creature — Elf", "When this creature enters, you gain 1 life.\nWhen this creature is turned face up, you gain 5 life.", 3, 1));
            game.Put(1, Angel);
            var card = game.Resolve(0, Real("Vesuvan Shapeshifter"), "UUCCC");
            game.Say("Copy Scout");
            game.ResolveStack();
            Assert.That((card.Name, card.Power, card.Toughness, game.Player(0).Life), Is.EqualTo(("Scout", 3, 1, 41)));

            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Yes");
            Assert.That((card.IsFaceDown, card.Power, card.Toughness, game.Player(0).Life), Is.EqualTo((true, 2, 2, 41)));
            game.Main();
            game.GiveMana(0, "UC");
            game.Use(0, card, "Turn Vesuvan Shapeshifter face up for its morph cost");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Say("Copy Scout");
            Assert.That((card.IsFaceDown, card.Name, card.Power), Is.EqualTo((false, "Scout", 3)));
            game.ResolveStack();
            // It did not enter this time, but it was turned face up.
            Assert.That(game.Player(0).Life, Is.EqualTo(46));

            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Yes");
            game.Main();
            game.GiveMana(0, "UC");
            game.Use(0, card, "morph cost");
            game.Say("Copy Angel");
            Assert.That((card.Name, card.Power, card.HasKeyword(Keyword.Flying), spy.Zone), Is.EqualTo(("Angel", 5, true, ZoneType.Battlefield)));
        }

        [Test]
        public void VesuvanShapeshifterCanStayItselfAndIsNothingOnItsOwn()
        {
            var game = Start();
            game.Put(1, TestGame.Bear);
            var first = game.Resolve(0, Real("Vesuvan Shapeshifter"), "UUCCC");
            game.Say("Copy nothing");
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));

            // Cast face down there is nothing to choose, until it is turned up.
            var card = game.Put(0, Real("Vesuvan Shapeshifter"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: SpecialFace.FaceDown));
            game.PassAround();
            Assert.That((game.State.PendingChoice, card.IsFaceDown), Is.EqualTo(((PendingChoice)null, true)));
            game.GiveMana(0, "UC");
            game.Use(0, card, "morph cost");
            game.Say("Copy Bear");
            Assert.That((card.Name, card.Power, card.Zone), Is.EqualTo(("Bear", 2, ZoneType.Battlefield)));
        }

        [Test]
        public void ACopyOfVesuvanShapeshifterHasNoMorphOnceItIsFaceDown()
        {
            var game = Start();
            game.Put(1, Angel);
            game.Resolve(0, Real("Vesuvan Shapeshifter"), "UUCCC");
            game.Say("Copy Angel");
            var copy = game.Resolve(0, Mirror, "UCCC");
            var original = game.Named(0, "Angel").Single();
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == original.InstanceId));
            Assert.That((copy.Name, copy.Power), Is.EqualTo(("Angel", 5)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes");
            Assert.That((copy.IsFaceDown, original.IsFaceDown), Is.EqualTo((true, true)));
            game.Main();
            game.GiveMana(0, "UUCC");
            Assert.That((CanUse(game, 0, copy, "face up"), CanUse(game, 0, original, "face up")), Is.EqualTo((false, true)));
        }

        [Test]
        public void ACopyOfAPlainVesuvanShapeshifterChoosesForItself()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Banner", "{3}", "Artifact", "Creatures you control get +1/+1."));
            game.Put(1, Angel);
            var plain = game.Resolve(0, Real("Vesuvan Shapeshifter"), "UUCCC");
            game.Say("Copy nothing");
            Assert.That((plain.Name, plain.Power), Is.EqualTo(("Vesuvan Shapeshifter", 1)));
            var copy = game.Resolve(0, Mirror, "UCCC");
            game.Say("Copy Vesuvan Shapeshifter", "Copy Angel");
            Assert.That((copy.Name, copy.Power), Is.EqualTo(("Angel", 6)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Yes");
            game.Main();
            game.GiveMana(0, "UC");
            // Face down it is a copy of Vesuvan Shapeshifter again, which has morph.
            game.Use(0, copy, "Turn Vesuvan Shapeshifter face up");
            game.Say("Copy nothing");
            Assert.That((copy.Name, copy.Power), Is.EqualTo(("Vesuvan Shapeshifter", 1)));
        }

        [Test]
        public void VesuvanShapeshifterCopiesNothingWithoutItsAbilities()
        {
            var game = Start();
            var card = game.Put(0, Real("Vesuvan Shapeshifter"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: SpecialFace.FaceDown));
            game.PassAround();
            game.Put(1, MockDecks.Card("Calm", "{4}", "Enchantment", "All creatures lose all abilities and have base power and toughness 1/1."));
            game.GiveMana(0, "UC");
            var morph = card.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("morph cost"));
            game.AssertRejected(new ActivateAbility(0, card.InstanceId, morph), "face up"); // Face up it would have no morph cost (702.37e).
            game.Cast(0, MockDecks.Card("Light", "{U}", "Instant", "Turn target face-down creature face up."), "U", At(card));
            game.PassAround();
            Assert.That((game.State.PendingChoice, card.IsFaceDown, card.Name, card.Power), Is.EqualTo(((PendingChoice)null, false, "Vesuvan Shapeshifter", 1)));
        }

        [Test]
        public void ObNixilisTheAdversaryIsCopiedWithTheLoyaltyThatWasChosen()
        {
            var game = Start();
            var (small, big) = (game.Put(0, TestGame.Bear), game.Put(0, Creature("Ogre", "{4}", 4, 4)));
            var card = game.Put(0, Real("Ob Nixilis, the Adversary"), ZoneType.Hand);
            game.GiveMana(0, "BRC");
            game.AssertRejected(new CastSpell(0, card.InstanceId, option: "Casualty", x: 5), "X");
            game.Submit(new CastSpell(0, card.InstanceId, option: "Casualty", x: 4));
            Finish(game);
            Assert.That((small.Zone, big.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Graveyard)));
            var both = game.Named(0, "Ob Nixilis, the Adversary");
            var copy = both.Single(c => c != card);
            Assert.That((copy.IsToken, copy.Loyalty, copy.Effective.HasType("Legendary")), Is.EqualTo((true, 4, false)));
            Assert.That((card.Loyalty, card.Effective.HasType("Legendary")), Is.EqualTo((3, true)));

            var alone = game.Put(1, Real("Ob Nixilis, the Adversary"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "BRC");
            game.Submit(new CastSpell(1, alone.InstanceId));
            Finish(game);
            Assert.That(game.Named(1, "Ob Nixilis, the Adversary").Select(c => c.Loyalty), Is.EqualTo(new[] { 3 }));
        }

        [Test]
        public void ObNixilisTheAdversaryLetsYouChooseLessThanThePower()
        {
            var game = Start();
            game.Put(0, Creature("Ogre", "{4}", 4, 4));
            game.Put(0, TestGame.Bear);
            var card = game.Put(0, Real("Ob Nixilis, the Adversary"), ZoneType.Hand);
            game.GiveMana(0, "BRC");
            game.Submit(new CastSpell(0, card.InstanceId, option: "Casualty", x: 2));
            // Both have at least 2 power.
            Assert.That(game.Options.Count(o => o.StartsWith("Sacrifice")), Is.EqualTo(2));
            game.Say("Sacrifice Ogre");
            Finish(game);
            Assert.That(game.Named(0, "Ob Nixilis, the Adversary").Select(c => c.Loyalty).OrderBy(n => n), Is.EqualTo(new[] { 2, 3 }));
        }

        [Test]
        public void CelestialReunionPutsTheChosenTypeOntoTheBattlefield()
        {
            CardInstance Cast(TestGame game, bool isPaid, string type, string find)
            {
                foreach (var one in new[] { Creature("Archer", "{1}{G}", 2, 1, "Elf Archer"), Creature("Cub", "{1}{G}", 2, 2) }) game.PutOnTop(0, one);
                var spell = game.Put(0, Real("Celestial Reunion"), ZoneType.Hand);
                game.GiveMana(0, "GCC");
                game.Submit(new CastSpell(0, spell.InstanceId, option: isPaid ? "Additional cost" : CastSpell.Normally, x: 2));
                Finish(game, type, "to put " + find, find);
                return game.State.Cards.Single(c => c.Name == find && !c.HasLeftGame);
            }

            var first = Start();
            first.Put(0, Creature("Druid", "{G}", 1, 1, "Elf Druid"));
            var card = first.Put(0, Real("Celestial Reunion"), ZoneType.Hand);
            first.GiveMana(0, "GCC");
            // An Elf and a Bear have no type in common, and neither do a kindred card and an Elf.
            first.Put(0, TestGame.Bear, ZoneType.Hand);
            first.Put(0, MockDecks.Card("Song", "{G}", "Kindred Sorcery — Elf", "You gain 1 life."), ZoneType.Hand);
            first.AssertRejected(new CastSpell(0, card.InstanceId, option: "Additional cost", x: 2), "reveal");
            first.Put(0, Creature("Warrior", "{G}", 1, 1, "Elf Warrior"), ZoneType.Hand);
            first.Submit(new CastSpell(0, card.InstanceId, option: "Additional cost", x: 2));
            Assert.That(first.Options, Is.EquivalentTo(new[] { "Reveal Druid", "Reveal Warrior", "Cancel" }));

            foreach (var (isPaid, find, zone) in new[] { (true, "Archer", ZoneType.Battlefield), (true, "Cub", ZoneType.Hand), (false, "Archer", ZoneType.Hand) })
            {
                var game = Start();
                game.Put(0, Creature("Druid", "{G}", 1, 1, "Elf Druid"));
                game.Put(0, Creature("Other Druid", "{G}", 1, 1, "Elf Druid"), ZoneType.Hand);
                Assert.That(Cast(game, isPaid, "Elf", find).Zone, Is.EqualTo(zone), find);
            }
        }

        [Test]
        public void CelestialReunionAsksWhichOfSeveralTypes()
        {
            var game = Start();
            game.Put(0, Creature("Druid", "{G}", 1, 1, "Elf Druid"));
            game.Put(0, Creature("Other Druid", "{G}", 1, 1, "Elf Druid"));
            var spell = game.Put(0, Real("Celestial Reunion"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Additional cost", x: 0));
            game.Say("Reveal Druid", "Reveal Other Druid");
            Assert.That(game.Options, Is.EquivalentTo(new[] { "Druid", "Elf" }));
            game.Say("Elf");
            Assert.That(spell.ChosenType, Is.EqualTo("Elf"));
        }

        [Test]
        public void CorruptedShapeshifterIsWhatYouChooseAndCopiesChooseAgain()
        {
            var game = Start();
            var card = game.Put(0, Real("Corrupted Shapeshifter"), ZoneType.Hand);
            Assert.That((card.Power, card.Toughness, card.Effective.Colors.Count), Is.EqualTo((0, 0, 0)));
            game.GiveMana(0, "UCCC");
            game.Submit(new CastSpell(0, card.InstanceId));
            game.PassAround();
            Assert.That(game.Options, Is.EqualTo(new[] { "A 3/3 creature with flying", "A 2/5 creature with vigilance", "A 0/12 creature with defender" }));
            game.Say("A 0/12");
            Assert.That((card.Power, card.Toughness, card.HasKeyword(Keyword.Defender), card.HasKeyword(Keyword.Flying)), Is.EqualTo((0, 12, true, false)));
            Assert.That(CardReasons.Get(game.State, card, 0).Any(l => l.Contains("a 0/12 creature with defender")), Is.True);

            // It has what was chosen for the first one and for itself, and the size is the last one.
            var copy = game.Resolve(0, Mirror, "UCCC");
            game.Say("Copy Corrupted Shapeshifter", "A 3/3");
            Assert.That((copy.Name, copy.Power, copy.Toughness), Is.EqualTo(("Corrupted Shapeshifter", 3, 3)));
            Assert.That((copy.HasKeyword(Keyword.Defender), copy.HasKeyword(Keyword.Flying), copy.HasKeyword(Keyword.Vigilance)), Is.EqualTo((true, true, false)));

            // Something that becomes a copy later does not choose.
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, MockDecks.Card("Turn", "{U}", "Sorcery", "Target creature you control becomes a copy of another target creature you control."), "U", At(bear), At(card));
            Assert.That((game.State.PendingChoice, bear.Power, bear.Toughness, bear.HasKeyword(Keyword.Defender)), Is.EqualTo(((PendingChoice)null, 0, 12, true)));

            game.Resolve(0, Murder, "B", At(card));
            Assert.That((card.Zone, card.Power, card.Toughness), Is.EqualTo((ZoneType.Graveyard, 0, 0)));
        }

        [Test]
        public void KefnetCopiesTheFirstInstantOrSorceryYouDrawEachTurn()
        {
            var game = Start();
            game.Put(0, Real("God-Eternal Kefnet"));
            game.PutOnTop(0, MockDecks.Card("Read", "{U}", "Instant", "Draw a card."));
            var blast = game.PutOnTop(0, MockDecks.Card("Blast", "{2}{R}", "Sorcery", "Blast deals 4 damage to any target."));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((game.State.PendingChoice.Type, game.State.PendingChoice.PlayerId, blast.Zone), Is.EqualTo((ChoiceType.Miracle, 0, ZoneType.Hand)));
            Assert.That(game.State.PendingChoice.Prompt, Does.Contain("God-Eternal Kefnet"));
            game.Say("Reveal it");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            // The copy costs {2} less, and is cast at once although it is a sorcery.
            game.GiveMana(0, "R");
            game.ResolveStack();
            game.Say("Cast Blast");
            game.Say("P1");
            Finish(game);
            Assert.That((game.Player(1).Life, blast.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((36, ZoneType.Hand, 0)));
            Assert.That(game.Player(0).Hand, Is.EqualTo(new[] { blast }));
        }

        [Test]
        public void KefnetWorksInTheTurnsOfOthersButOnlyForTheFirstCard()
        {
            var game = Start();
            game.Put(0, Real("God-Eternal Kefnet"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.PutOnTop(0, Bolt);
            var bolt = game.PutOnTop(0, Bolt);
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.Resolve(0, MockDecks.Card("Read", "{U}", "Instant", "Draw two cards."), "U");
            game.Say("Reveal it");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            // The card can leave the hand before the ability resolves. What it was is still known.
            game.Engine.MoveCard(bolt, ZoneType.Graveyard);
            game.GiveMana(0, "R");
            game.ResolveStack();
            game.Say("Cast Bolt");
            game.Say("P2");
            Finish(game);
            Assert.That(game.Player(2).Life, Is.EqualTo(37));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));

            // A card that is no instant or sorcery is not asked about, and a hidden one does nothing.
            game.PutOnTop(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((game.State.PendingChoice, game.State.Stack.Count), Is.EqualTo(((PendingChoice)null, 0)));
        }

        [Test]
        public void ACopyFromKefnetThatIsNotCastIsGone()
        {
            var game = Start();
            game.Put(0, Real("God-Eternal Kefnet"));
            game.PutOnTop(0, Bolt);
            game.AdvanceTo(TurnStep.Draw, 0);
            game.Say("Reveal it");
            game.GiveMana(0, "R");
            game.ResolveStack();
            game.Say("Cast nothing");
            Finish(game);
            Assert.That(game.Player(0).Hand.Count(c => !c.HasLeftGame), Is.EqualTo(1));
        }

        [Test]
        public void JaceRealitySculptorEmpowersAndEmptiesLibraries()
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace, Reality Sculptor"));
            for (var i = 0; i < 3; i++) game.Put(0, Island);
            game.Use(0, jace, "Empower");
            Finish(game);
            var token = game.Named(0, "Jace").Single();
            var before = jace.Loyalty;
            Assert.That((token.Loyalty, token.IsToken, token.IsPlaneswalker), Is.EqualTo((3, true, true)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Use(0, jace, "Empower");
            Finish(game);
            Assert.That((game.Named(0, "Jace").Count, token.Loyalty, jace.Loyalty), Is.EqualTo((1, 6, before + 1)));

            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(CanUse(game, 0, jace, "bottom card"), Is.False);
            AddCounters(game, token, CounterType.Loyalty, 24 - token.Loyalty - jace.Loyalty);
            Assert.That(CanUse(game, 0, jace, "bottom card"), Is.False);
            AddCounters(game, token, CounterType.Loyalty, 1);
            var bottom = game.Player(1).Library.Last();
            game.Use(0, jace, "bottom card");
            Finish(game);
            Assert.That(game.Player(1).Library, Is.EqualTo(new[] { bottom }));
            Assert.That((game.Player(2).Library.Count, game.Player(0).Library.Count > 1), Is.EqualTo((1, true)));
        }

        [Test]
        public void JaceRealitySculptorWeakensAttackersUntilYourNextTurn()
        {
            var game = Start();
            var jace = game.Put(0, Real("Jace, Reality Sculptor"));
            var ogre = game.Put(1, Creature("Ogre", "{4}", 6, 6));
            game.Use(0, jace, "whenever a creature attacks");
            Finish(game);
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            game.Attack((ogre, At(0)));
            game.ResolveStack();
            Assert.That((ogre.Power, ogre.Toughness), Is.EqualTo((1, 6)));
        }
    }
}

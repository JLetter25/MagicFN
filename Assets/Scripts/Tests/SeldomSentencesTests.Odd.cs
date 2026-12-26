using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The last cards that say something no other card says in the same way, continued from SeldomSentencesTests.OwnForms.cs.
    public sealed partial class SeldomSentencesTests
    {
        private static CardDefinition Mourner => MockDecks.Card("Mourner", "{B}", "Enchantment", "Whenever a creature dies, you gain 1 life.");

        [Test]
        public void BlitzwingGainsOneOfTwoAbilitiesAtRandomAndTurnsAround()
        {
            var game = Start();
            var card = game.Put(0, TwoFaced("Blitzwing, Cruel Tormentor"), ZoneType.Hand);
            game.GiveMana(0, "BCCC");
            game.Submit(new CastSpell(0, card.InstanceId, faceIndex: 1));
            game.PassAround();
            Assert.That((card.CurrentFaceIndex, card.IsCreature), Is.EqualTo((1, true)));

            var seen = new System.Collections.Generic.HashSet<bool>();
            for (var turn = 0; turn < 12; turn++)
            {
                game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
                game.ResolveStack();
                Assert.That(card.HasKeyword(Keyword.Flying), Is.Not.EqualTo(card.HasKeyword(Keyword.Indestructible)), "It has one of them, and not both.");
                seen.Add(card.HasKeyword(Keyword.Flying));
                game.AdvanceTo(TurnStep.Upkeep, 1);
                Assert.That((card.HasKeyword(Keyword.Flying), card.HasKeyword(Keyword.Indestructible), card.IsCreature), Is.EqualTo((false, false, false)));
            }
            Assert.That(seen.Count, Is.EqualTo(2), "Both happen.");

            // It turns around in the fight, and its other side counts the same life once more.
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.ResolveStack();
            var power = card.Power;
            game.Attack((card, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain, 0);
            game.ResolveStack();
            Assert.That((card.CurrentFaceIndex, game.Player(1).Life), Is.EqualTo((0, 40 - power)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Player 2");
            Assert.That((card.CurrentFaceIndex, game.Player(1).Life), Is.EqualTo((0, 40 - 2 * power)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Player 2");
            Assert.That((card.CurrentFaceIndex, game.Player(1).Life), Is.EqualTo((1, 40 - 2 * power)), "No life was lost.");
        }

        [Test]
        public void PulmonicSliverPutsSliversOnTopOfTheLibraryInstead()
        {
            var game = Start();
            var pulmonic = game.Put(0, Real("Pulmonic Sliver"));
            var shard = game.Put(0, Creature("Shard", "{G}", 1, 1, "Sliver"));
            var bear = game.Put(0, TestGame.Bear);
            var theirs = game.Put(1, Creature("Splinter", "{G}", 1, 1, "Sliver"));
            game.Put(2, Mourner);
            Assert.That((theirs.HasKeyword(Keyword.Flying), bear.HasKeyword(Keyword.Flying)), Is.EqualTo((true, false)));

            // It never was in the graveyard, so it did not die.
            game.Resolve(0, Murder, "B", At(shard));
            Assert.That((game.State.PendingChoice.PlayerId, shard.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
            game.Say("on top of your library");
            game.ResolveStack();
            Assert.That((game.Player(0).Library[0], game.Player(2).Life), Is.EqualTo((shard, 40)));

            // Whoever controls it decides, and damage is no different.
            game.Resolve(0, Bolt, "R", At(theirs));
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("graveyard");
            game.ResolveStack();
            Assert.That((theirs.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, 41)));

            // Nothing is asked about a creature that is no Sliver.
            game.Resolve(0, Murder, "B", At(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, pulmonic.Zone, game.Player(2).Life), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 42)));
        }

        [Test]
        public void PulmonicSliverWorksForSliversThatLeaveTogetherWithIt()
        {
            var game = Start();
            var pulmonic = game.Put(0, Real("Pulmonic Sliver"));
            var one = game.Put(0, Creature("Shard", "{G}", 1, 1, "Sliver"));
            var two = game.Put(0, Creature("Splinter", "{G}", 1, 1, "Sliver"));
            var bear = game.Put(1, TestGame.Bear);
            game.Put(2, Mourner);
            game.Resolve(0, MockDecks.Card("Wrath", "{W}", "Sorcery", "Destroy all creatures. You gain 1 life for each creature card in your graveyard."), "W");
            // The last one that is chosen ends up on top.
            game.Say("Put Shard", "Put Pulmonic Sliver", "Let the rest");
            game.ResolveStack();
            Assert.That((game.Player(0).Library[0], game.Player(0).Library[1]), Is.EqualTo((pulmonic, one)));
            Assert.That((two.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
            Assert.That(game.Player(0).Life, Is.EqualTo(41), "The next sentence looks at the graveyard after the decision.");
            Assert.That(game.Player(2).Life, Is.EqualTo(42), "Two creatures died.");
        }

        [Test]
        public void ASliverThatIsSacrificedAsACostCanBeDrawnAgain()
        {
            var game = Start();
            game.Put(0, Real("Pulmonic Sliver"));
            var shard = game.Put(0, Creature("Shard", "{G}", 1, 1, "Sliver"));
            var altar = game.Put(0, MockDecks.Card("Altar", "{2}", "Artifact", "Sacrifice a Sliver: Draw a card."));
            game.Use(0, altar, "Draw a card");
            game.Say("Shard");
            game.Say("on top of your library");
            Assert.That((shard.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Library, 1)));
            game.ResolveStack();
            Assert.That(shard.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void QuintoriusCastsWhatItExiledAndPutsItUnderTheLibrary()
        {
            var game = Start();
            var card = game.Put(0, Real("Quintorius, Loremaster"));
            var hymn = game.Put(0, Hymn, ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var other = game.Put(0, Bolt, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Hymn");
            Assert.That((hymn.Zone, bear.Zone, game.Named(0, "Spirit").Single().Power), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, 3)));

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(0, "CRW");
            PassTo(game, 0);
            game.Use(0, card, "Choose target card", At(hymn));
            Finish(game);
            Assert.That(game.Named(0, "Spirit"), Is.Empty);
            PassTo(game, 0);
            Assert.That((CanCast(game, 0, hymn), CanCast(game, 0, other)), Is.EqualTo((true, false)));
            CastIt(game, 0, hymn);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(0).Library.Last()), Is.EqualTo((43, hymn)));
        }

        [Test]
        public void QuintoriusOnlyAllowsItForThisTurnAndACounteredSpellGoesUnderTheLibraryToo()
        {
            var game = Start();
            var card = game.Put(0, Real("Quintorius, Loremaster"));
            var hymn = game.Put(0, Hymn, ZoneType.Graveyard);
            var tale = game.Put(0, Tale, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Tale");
            game.AdvanceTo(TurnStep.EndStep, 0);
            Finish(game, "Hymn");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            PassTo(game, 0);
            game.GiveMana(0, "CRW");
            game.Use(0, card, "Choose target card", At(tale));
            Finish(game);
            PassTo(game, 0);
            Assert.That(CanCast(game, 0, tale), Is.False, "A sorcery still needs its time.");
            game.Main();
            Assert.That(CanCast(game, 0, tale), Is.False, "That was another turn.");
            game.GiveMana(0, "CRW");
            game.Use(0, card, "Choose target card", At(tale));
            Finish(game);
            CastIt(game, 0, tale);
            PassTo(game, 1);
            game.Resolve(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), "U", At(tale));
            Assert.That((game.Player(0).Library.Last(), game.Player(1).Life), Is.EqualTo((tale, 40)));
        }

        [Test]
        public void TheEaglesAreComingReturnsOneOrAsManyAsYouLikeWhenKicked()
        {
            var game = Start();
            var (bear, angel) = (game.Put(0, TestGame.Bear), game.Put(0, Angel));
            var stolen = game.Put(0, Creature("Shard", "{G}", 1, 1));
            var theirs = game.Put(1, TestGame.Bear);
            PassTo(game, 1);
            game.Resolve(1, MockDecks.Card("Theft", "{U}", "Instant", "Gain control of target creature."), "U", At(stolen));
            game.Resolve(0, MockDecks.Card("Call", "{G}", "Sorcery", "Create a 1/1 green Elf creature token."), "G");
            var elf = game.Named(0, "Elf").Single();
            Assert.That(stolen.ControllerId, Is.EqualTo(1));

            var eagles = game.Put(0, Real("The Eagles Are Coming!"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            game.AssertRejected(new CastSpell(0, eagles.InstanceId, targets: new[] { At(theirs) }), "is not target creature you own");
            game.AssertRejected(new CastSpell(0, eagles.InstanceId, targets: new[] { At(bear), At(angel) }), "not that many targets");
            CastIt(game, 0, eagles, At(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, angel.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Battlefield)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bird Soldier").Select(o => (o.Power, o.HasKeyword(Keyword.Flying))), Is.EqualTo(new[] { (4, true) }));

            game.Main();
            eagles = game.Put(0, Real("The Eagles Are Coming!"), ZoneType.Hand);
            game.GiveMana(0, "WCWWCC");
            game.Submit(new CastSpell(0, eagles.InstanceId, option: "Kicker"));
            game.Say("Angel", "Shard", "Elf", "No target");
            game.ResolveStack();
            Assert.That((angel.Zone, stolen.Zone, elf.Zone != ZoneType.Battlefield), Is.EqualTo((ZoneType.Hand, ZoneType.Hand, true)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That(game.Named(0, "Bird Soldier").Count, Is.EqualTo(4), "The token counts as well.");
        }

        [Test]
        public void TheEaglesAreComingDoesNotCountACommanderInTheCommandZone()
        {
            var game = Start();
            var boss = game.Put(0, Creature("Boss", "{G}", 3, 3), isCommander: true);
            game.Resolve(0, Real("The Eagles Are Coming!"), "WC", At(boss));
            game.Say("command zone");
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That((boss.Zone, game.Named(0, "Bird Soldier").Count), Is.EqualTo((ZoneType.Command, 0)));
        }

        [Test]
        public void StragoAndRelmCastFromAnOpponentsLibrary()
        {
            var game = Start();
            var card = game.Put(0, Real("Strago and Relm"));
            var bear = game.PutOnTop(1, TestGame.Bear);
            var island = game.PutOnTop(1, Island);
            card.SummoningSickness = false;
            game.GiveMana(0, "RCC");
            game.Use(0, card, "Target opponent exiles", At(1));
            game.PassAround();
            game.Say("Cast Bear");
            game.ResolveStack();
            Assert.That((island.Zone, bear.Zone, bear.ControllerId, bear.HasKeyword(Keyword.Haste)), Is.EqualTo((ZoneType.Exile, ZoneType.Battlefield, 0, true)));
            Assert.That(CanAttack(game, bear, 2), Is.True);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((bear.Zone, bear.OwnerId), Is.EqualTo((ZoneType.Graveyard, 1)));

            // An instant gets nothing, and only a sorcery's time will do.
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "RCC");
            Assert.That(CanUse(game, 0, card, "Target opponent exiles"), Is.False);
            game.Main();
            var hymn = game.PutOnTop(1, Hymn);
            game.GiveMana(0, "RCC");
            game.Use(0, card, "Target opponent exiles", At(1));
            game.PassAround();
            game.Say("Cast Hymn");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, hymn.Zone), Is.EqualTo((43, ZoneType.Graveyard)));
        }

        [Test]
        public void CampsiteCuisineFeedsAsManyAttackersAsFoods()
        {
            var game = Start();
            var card = game.Resolve(0, Real("Campsite Cuisine"), "GC");
            game.ResolveStack();
            game.Put(0, MockDecks.Card("Hero", "{G}", "Legendary Creature — Elf", "", 1, 1));
            game.Resolve(0, MockDecks.Card("Boss", "{G}", "Legendary Creature — Elf", "", 1, 1), "G");
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Meal", "{G}", "Sorcery", "Create a Food token."), "G");
            Assert.That(game.Named(0, "Food").Count, Is.EqualTo(3));
            var bears = new[] { game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear) };
            var home = game.Put(0, TestGame.Bear);

            game.Attack((bears[0], At(1)), (bears[1], At(1)), (bears[2], At(2)));
            game.PassAround();
            game.Say("Sacrifice Food", "Sacrifice Food", "No more");
            Assert.That(game.Options.Count(o => o.Contains("Bear")), Is.EqualTo(3), "Only attackers.");
            game.Say("Bear", "Bear");
            game.ResolveStack();
            Assert.That(bears.Concat(new[] { home }).Select(b => (b.Power, b.HasKeyword(Keyword.Trample) && b.HasKeyword(Keyword.Indestructible))).OrderByDescending(b => b.Power),
                Is.EqualTo(new[] { (5, true), (5, true), (2, false), (2, false) }));
            Assert.That((game.Named(0, "Food").Count, card.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void CampsiteCuisineDoesNothingWithoutAFood()
        {
            var game = Start();
            game.Resolve(0, Real("Campsite Cuisine"), "GC");
            game.ResolveStack();
            var bear = game.Put(0, TestGame.Bear);
            game.Attack((bear, At(1)));
            game.PassAround();
            game.Say("Sacrifice nothing");
            game.ResolveStack();
            Assert.That((bear.Power, game.Named(0, "Food").Count), Is.EqualTo((2, 1)));
        }

        [Test]
        public void GraveEndeavorUsesBothResults()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            game.Put(1, Angel, ZoneType.Graveyard);
            game.Resolve(0, Real("Grave Endeavor"), "BBCCCCC");
            var (counters, x) = (0, 0);
            if (game.State.PendingChoice?.Prompt.Contains("result") == true)
            {
                (counters, x) = (int.Parse(game.Options[1]), int.Parse(game.Options[0]));
                game.Choose(1);
            }
            Finish(game);
            if (counters == 0) counters = x = Counters(bear);
            Assert.That((bear.Zone, Counters(bear)), Is.EqualTo((ZoneType.Battlefield, counters)));
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40 + x, 40 - x, 40 - x)));
            Assert.That(x, Is.InRange(1, 10));
        }

        [Test]
        public void GrellPhilosopherLendsTheAbilitiesOfAnArtifactAndBlueManaPaysForThem()
        {
            var game = Start();
            var rod = game.Put(1, MockDecks.Card("Rod", "{2}", "Artifact", "{1}{R}, {T}: Rod deals 2 damage to any target.\nWhenever a creature dies, you gain 1 life."));
            var horror = game.Put(0, MockDecks.Card("Eye", "{B}", "Creature — Horror", "{R}: This creature gets +1/+0 until end of turn.", 1, 1));
            var grell = game.Put(0, Real("Grell Philosopher"), ZoneType.Hand);
            game.GiveMana(0, "UCC");
            CastIt(game, 0, grell);
            Finish(game, "Rod");
            horror.SummoningSickness = false;
            Assert.That(horror.Effective.Triggers, Is.Empty, "Only activated abilities.");

            game.GiveMana(0, "UU");
            Assert.That((CanUse(game, 0, horror, "deals 2 damage"), CanUse(game, 0, horror, "gets +1/+0"), CanUse(game, 0, grell, "deals 2 damage")), Is.EqualTo((true, false, false)),
                "Blue mana only pays for what was lent, and the Philosopher has just come.");
            game.Use(0, horror, "deals 2 damage", At(1));
            game.ResolveStack();
            Assert.That((game.Player(1).Life, horror.IsTapped, rod.IsTapped), Is.EqualTo((38, true, false)));

            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(horror.Effective.Activated.Any(a => a.Text.Contains("deals 2 damage")), Is.False);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Finish(game, "Rod");
            Assert.That(grell.Effective.Activated.Any(a => a.Text.Contains("deals 2 damage")), Is.True);
        }
    }
}

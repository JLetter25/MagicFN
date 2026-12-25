using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What cards react to: more events, put together from parts. With real cards and their official text.</summary>
    public sealed class EventFamilyTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string type, int power = 2, int toughness = 2) => MockDecks.Creature(type, "{2}", type, power, toughness);
        private static CardDefinition Aura => MockDecks.Card("Test Aura", "{1}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
        private static CardDefinition Destroy => TestCards.Sorcery("Destroy target creature.");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start()
        {
            var game = new TestGame().Main();
            foreach (var card in game.Player(0).Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static int CountTokens(TestGame game, int player = 0) => game.Player(player).Battlefield.Count(c => c.IsToken);

        // ---------------------------------------------------------------- Countering, conniving, exiling

        [Test]
        public void LullmageMentorSeesASpellThatYouCounter()
        {
            var game = Start();
            game.Put(0, Real("Lullmage Mentor"));
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", At(1));
            game.Resolve(0, TestCards.Counterspell, "UU", TestGame.On(bolt));
            game.ResolveStack("Yes");
            Assert.That(game.Named(0, "Merfolk").Count, Is.EqualTo(1));
        }

        [Test]
        public void ASpellThatCannotBeCounteredDoesNotCount()
        {
            var game = Start();
            game.Put(0, Real("Lullmage Mentor"));
            var stubborn = game.Cast(0, MockDecks.Card("Stubborn", "{R}", "Instant", "This spell can't be countered.\nStubborn deals 3 damage to any target."), "R", At(1));
            game.Resolve(0, TestCards.Counterspell, "UU", TestGame.On(stubborn));
            game.ResolveStack();
            Assert.That(CountTokens(game), Is.Zero);
        }

        [Test]
        public void IronMongerSeesAnyOfYourCreaturesConnive()
        {
            var game = Start();
            var monger = game.Put(0, Real("Iron Monger, Sadistic Tycoon"));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Target creature you control connives."), "G", TestGame.On(bear));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(monger.GetCounters("+1/+1"), Is.EqualTo(1));
        }

        [Test]
        public void LaeliaGrowsOnceForCardsExiledTogether()
        {
            var game = Start();
            var laelia = game.Put(0, Real("Laelia, the Blade Reforged"));
            game.Resolve(0, TestCards.Sorcery("Exile the top three cards of your library."), "G");
            game.ResolveStack();
            Assert.That(laelia.GetCounters("+1/+1"), Is.EqualTo(1));
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, TestCards.Sorcery("Exile target creature."), "G", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(laelia.GetCounters("+1/+1"), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Enchanted and equipped

        [TestCase(true)]
        [TestCase(false)]
        public void CalixLooksForAnEnchantedCreature(bool isEnchanted)
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            if (isEnchanted) game.Resolve(0, Aura, "C", TestGame.On(bear));
            game.Put(0, Real("Calix, Guided by Fate"));
            game.Fight(bear, At(1));
            game.PassAround();
            game.ResolveStack();
            Assert.That(game.State.PendingChoice != null, Is.EqualTo(isEnchanted));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReyavGivesDoubleStrikeToADressedCreature(bool isEnchanted)
        {
            var game = Start();
            game.Put(0, Real("Reyav, Master Smith"));
            var bear = game.Put(0, TestGame.Bear);
            if (isEnchanted) game.Resolve(0, Aura, "C", TestGame.On(bear));
            game.Attack((bear, At(1)));
            game.ResolveStack();
            Assert.That(bear.HasKeyword(Keyword.DoubleStrike), Is.EqualTo(isEnchanted));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KollReturnsACreatureThatWasEnchanted(bool isEnchanted)
        {
            var game = Start();
            game.Put(0, Real("Koll, the Forgemaster"));
            var bear = game.Put(0, TestGame.Bear);
            if (isEnchanted) game.Resolve(0, Aura, "C", TestGame.On(bear));
            game.Resolve(0, Destroy, "G", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(isEnchanted ? ZoneType.Hand : ZoneType.Graveyard));
        }

        // ---------------------------------------------------------------- Leaving the battlefield

        [Test]
        public void ThreeTreeScribeSeesCreaturesThatLeaveAlive()
        {
            var game = Start();
            var scribe = game.Put(0, Real("Three Tree Scribe"));
            game.Resolve(0, Destroy, "G", TestGame.On(game.Put(0, TestGame.Bear)));
            Assert.That(game.State.PendingChoice, Is.Null);
            game.Resolve(0, TestCards.Sorcery("Return target creature to its owner's hand."), "G", TestGame.On(game.Put(0, TestGame.Bear)));
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(scribe.GetCounters("+1/+1"), Is.EqualTo(1));
        }

        [TestCase("Destroy target artifact.")]
        [TestCase("Exile target artifact.")]
        public void SlagstoneRefinerySeesArtifactsGoEitherWay(string text)
        {
            var game = Start();
            game.Put(0, Real("Slagstone Refinery"));
            game.Resolve(0, TestCards.Sorcery(text), "G", TestGame.On(game.Put(0, TestCards.MindStone)));
            game.ResolveStack();
            Assert.That(game.Named(0, "Powerstone").Count, Is.EqualTo(1));
            // The Powerstone is a token.
            game.Resolve(0, TestCards.Sorcery(text), "G", TestGame.On(game.Named(0, "Powerstone").Single()));
            game.ResolveStack();
            Assert.That(CountTokens(game), Is.Zero);
        }

        [TestCase(0, 40)]
        [TestCase(1, 39)]
        public void KothophedSeesPermanentsOfOtherOwners(int owner, int life)
        {
            var game = Start();
            game.Put(0, Real("Kothophed, Soul Hoarder"));
            game.Resolve(0, Destroy, "G", TestGame.On(game.Put(owner, TestGame.Bear)));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
        }

        [Test]
        public void DeathTyrantSeesYourAttackersAndTheirBlockers()
        {
            var game = Start();
            game.Put(0, Real("Death Tyrant"));
            var (attacker, blocker) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            game.Fight(attacker, At(1), blocker);
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Zombie").Count, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Spells

        [Test]
        public void GeralfLeavesOutTheFirstSpell()
        {
            var game = Start();
            game.Put(0, Real("Geralf, the Fleshwright"));
            game.Resolve(0, TestCards.Sorcery("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(CountTokens(game), Is.Zero);
            game.Resolve(0, TestCards.Sorcery("You gain 1 life."), "G");
            game.ResolveStack();
            Assert.That(CountTokens(game), Is.EqualTo(1));
        }

        [TestCase("Bear", 40)]
        [TestCase("Elf", 30)]
        public void KolaghanPunishesTheSameName(string buried, int life)
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Dragonlord Kolaghan"));
            game.Put(1, Creature(buried), ZoneType.Graveyard);
            game.Resolve(1, Creature("Elf"), "CC");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        // ---------------------------------------------------------------- Life and counters

        [TestCase(0, 39)]
        [TestCase(5, 40)]
        public void PreacherOfTheSchismAsksWhoHasTheMostLife(int theirBonus, int life)
        {
            var game = Start();
            var preacher = game.Put(0, Real("Preacher of the Schism"));
            if (theirBonus > 0) game.Resolve(0, TestCards.Sorcery($"Target player gains {theirBonus} life."), "G", At(2));
            game.Attack((preacher, At(1)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(life));
            Assert.That(CountTokens(game), Is.EqualTo(theirBonus > 0 ? 0 : 1));
        }

        [Test]
        public void ChevillPutsOneBountyAtATime()
        {
            var game = Start();
            game.Put(0, Real("Chevill, Bane of Monsters"));
            var bears = new[] { game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear) };
            for (var turn = 0; turn < 2; turn++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                if (game.State.PendingChoice != null) game.Choose(0);
                game.ResolveStack();
            }
            Assert.That(bears.Sum(b => b.GetCounters("bounty")), Is.EqualTo(1));
        }
    }
}

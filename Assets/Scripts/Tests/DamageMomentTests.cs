using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Damage of one moment: everything about it is decided before any of it is dealt (120.4), what deals it is looked at as it is or last was,
    /// and some damage can't be prevented (615.12).
    /// </summary>
    public sealed class DamageMomentTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "", string cost = "{G}") => MockDecks.Creature(name, cost, "Beast", power, toughness, text);
        private static CardDefinition HurtAll => Sorcery("~ deals 3 damage to each creature and each player.");
        private static CardDefinition DestroyIt => Instant("Destroy target permanent.");

        private static TestGame For(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
            return game;
        }

        // ---------------------------------------------------------------- Who decides, and in which order

        [Test]
        public void TheActivePlayerDecidesFirst()
        {
            // 101.4: several players have to decide something about the same damage.
            var game = new TestGame().Main(1);
            foreach (var player in new[] { 0, 1 })
            {
                game.Put(player, Real("Pariah")).AttachedToId = game.Put(player, Named("One", 1, 20)).InstanceId;
                game.Put(player, Real("Pariah")).AttachedToId = game.Put(player, Named("Two", 1, 20)).InstanceId;
            }
            game.Cast(1, HurtAll, "G");
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(2).Life), Is.EqualTo((1, 40)), "Nobody has been dealt anything yet.");
            game.Choose(0);
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(2).Life), Is.EqualTo((0, 40)));
            game.Choose(1);
            Assert.That((game.Player(0).Life, game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 40, 37)));
            Assert.That(game.State.Battlefield.Where(c => c.IsCreature).Select(c => c.DamageMarked), Is.EquivalentTo(new[] { 3, 3, 6, 6 }));
        }

        [Test]
        public void WhoeverIsDealtTheDamageInTheEndGoesOnWithIt()
        {
            // 616.1f: after one effect the rest are looked at again, now by whoever controls what would be dealt the damage.
            var game = new TestGame().Main();
            var theirs = game.Put(1, Named("Theirs", 1, 20));
            game.Put(1, Real("Vigor"));
            For(game, 0).GiveMana(0, "CCRW");
            var spell = game.Put(0, Real("Captain's Maneuver"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId, x: 2, targets: new[] { At(0), On(theirs) }));
            game.PassAround();
            For(game, 1).Resolve(1, TestCards.LightningBolt, "R", At(0));
            Assert.That((game.Player(0).Life, theirs.DamageMarked, theirs.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((39, 0, 2)));
        }

        [Test]
        public void ThreePlayersAtOneMoment()
        {
            // The damage of all attackers is decided before any of it is dealt, so lifelink cannot come too late for anybody.
            var game = new TestGame().Main();
            game.Player(1).Life = 3;
            game.Put(2, Real("Pariah")).AttachedToId = game.Put(2, Named("One", 1, 9)).InstanceId;
            game.Put(2, Real("Pariah")).AttachedToId = game.Put(2, Named("Two", 1, 9)).InstanceId;
            var (a, b) = (game.Put(0, Named("A", 3, 3)), game.Put(0, Named("B", 3, 3)));
            game.Attack((a, At(1)), (b, At(2)));
            game.PassAround();
            while (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
            game.PassAround();
            Assert.That((game.State.PendingChoice.PlayerId, game.Player(1).Life), Is.EqualTo((2, 3)));
            game.Choose(0);
            Assert.That((game.Player(1).HasLost, game.Player(2).Life), Is.EqualTo((true, 40)));
        }

        // ---------------------------------------------------------------- What deals the damage

        [Test]
        public void ACreatureThatFightsItselfIsDealtTwiceItsPower()
        {
            // 701.14c
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(3, 20, "{0}: This creature fights target creature."));
            game.Use(0, beast, "fights", On(beast));
            game.ResolveStack();
            Assert.That(beast.DamageMarked, Is.EqualTo(6));
        }

        [Test]
        public void BothSidesOfAFightAreDecidedTogether()
        {
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 4, 9)), game.Put(1, Named("Theirs", 5, 9)));
            Effects(game).AddCounters(theirs.InstanceId, "shield", 1);
            game.Resolve(0, Sorcery("Target creature you control fights target creature you don't control."), "G", On(mine), On(theirs));
            Assert.That((mine.DamageMarked, theirs.DamageMarked, theirs.GetCounters("shield")), Is.EqualTo((5, 0, 0)));
        }

        [Test]
        public void SelfDestructWithoutTheOtherTarget()
        {
            // Self-Destruct: "If the creature you control is a legal target but the other target isn't, your creature will still deal damage to itself."
            var game = new TestGame().Main();
            var (mine, theirs) = (game.Put(0, Named("Mine", 4, 9)), game.Put(1, Bear));
            game.Cast(0, Real("Self-Destruct"), "CR", On(mine), On(theirs));
            For(game, 1).Cast(1, DestroyIt, "G", On(theirs));
            game.ResolveStack();
            Assert.That(mine.DamageMarked, Is.EqualTo(4));
        }

        [TestCase("{R}", 36)]
        [TestCase("{G}", 38)]
        public void ACreatureThatIsGoneDealsDamageAsItLastWas(string cost, int life)
        {
            // 608.2h and Torbran: "a red source you control". The creature was stolen, so whoever had it last controls the source.
            var game = new TestGame().Main();
            game.Put(0, Real("Torbran, Thane of Red Fell"));
            var bomb = game.Put(1, Named("Bomb", 2, 2, "When this creature dies, it deals 2 damage to each opponent.", cost));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(bomb));
            game.Resolve(0, DestroyIt, "G", On(bomb));
            game.ResolveStack();
            Assert.That((bomb.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 40, life)));
        }

        [Test]
        public void ProtectionLooksAtTheLastColor()
        {
            var game = new TestGame().Main();
            var bomb = game.Put(1, Named("Bomb", 2, 2, "When this creature dies, it deals 3 damage to each creature.", "{R}"));
            var (safe, other) = (game.Put(0, Named("Safe", 1, 9, "Protection from red")), game.Put(0, Named("Other", 1, 9)));
            game.Resolve(0, DestroyIt, "G", On(bomb));
            game.ResolveStack();
            Assert.That((safe.DamageMarked, other.DamageMarked), Is.EqualTo((0, 3)));
        }

        // ---------------------------------------------------------------- Damage that can't be prevented

        [Test]
        public void CombustCannotBePreventedButOtherDamageCan()
        {
            // "This spell can't be countered. Combust deals 5 damage to target white or blue creature. The damage can't be prevented."
            var game = new TestGame().Main();
            var knight = game.Put(1, Named("Knight", 2, 9, "Protection from red\nPrevent all damage that would be dealt to this creature.", "{W}"));
            game.Resolve(0, Sorcery("~ deals 3 damage to each creature."), "G");
            Assert.That(knight.DamageMarked, Is.EqualTo(0));
            var elf = game.Put(1, Named("Elf", 2, 9, "Prevent all damage that would be dealt to this creature.", "{W}"));
            game.Resolve(0, Real("Combust"), "CR", On(elf));
            Assert.That(elf.DamageMarked, Is.EqualTo(5));
        }

        [TestCase("Kicker", 30)]
        [TestCase("", 40)]
        public void UrzasRageIsOnlySureWithTheKicker(string option, int life)
        {
            // "If this spell was kicked, instead it deals 10 damage to that permanent or player and the damage can't be prevented."
            var game = new TestGame().Main();
            game.Put(1, Enchantment("Prevent all damage that would be dealt to you."));
            game.GiveMana(0, "CCCCCCCCCCRR");
            var rage = game.Put(0, Real("Urza's Rage"), ZoneType.Hand);
            game.Submit(new CastSpell(0, rage.InstanceId, option: option.Length > 0 ? option : null, targets: new[] { At(1) }));
            if (game.State.PendingChoice != null) game.Choose(option.Length > 0 ? 1 : 0);
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        [TestCase(0, true)]
        [TestCase(1, false)]
        public void DemonfireNeedsAnEmptyHand(int cards, bool isSure)
        {
            // "Hellbent — If you have no cards in hand, this spell can't be countered and the damage can't be prevented."
            var game = new TestGame().Main();
            Effects(game).MoveCards(game.Player(0).Hand.Select(c => c.InstanceId).ToList(), ZoneType.Exile);
            for (var i = 0; i < cards; i++) game.Put(0, Forest, ZoneType.Hand);
            game.Put(1, Enchantment("Prevent all damage that would be dealt to you."));
            game.GiveMana(0, "CCCCR");
            var fire = game.Put(0, Real("Demonfire"), ZoneType.Hand);
            game.Submit(new CastSpell(0, fire.InstanceId, x: 4, targets: new[] { At(1) }));
            For(game, 2).Resolve(2, TestCards.Counterspell, "UU", On(fire));
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(isSure ? 36 : 40));
        }

        [Test]
        public void DamageThatCannotBePreventedCanStillBeRedirected()
        {
            // 615.12 is only about prevention effects.
            var game = new TestGame().Main();
            var wall = game.Put(0, Named("Wall", 0, 9));
            game.Put(0, Real("Pariah")).AttachedToId = wall.InstanceId;
            game.Put(1, Real("Leyline of Punishment"));
            For(game, 1).Resolve(1, TestCards.LightningBolt, "R", At(0));
            Assert.That((game.Player(0).Life, wall.DamageMarked), Is.EqualTo((40, 3)));
        }
    }
}

using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class CombatTests
    {
        private static CardDefinition Creature(int power, int toughness, string text = "") =>
            MockDecks.Creature($"Creature {power}/{toughness} {text}", "{G}", "Beast", power, toughness, text);

        [Test]
        public void UnblockedAttackersDamageThePlayersTheyAttack()
        {
            var game = new TestGame();
            var first = game.Put(0, Creature(2, 2));
            var second = game.Put(0, Creature(3, 3, "Vigilance"));
            game.Attack((first, GameTarget.Player(1)), (second, GameTarget.Player(3)));
            Assert.That(first.IsTapped, Is.True);
            Assert.That(second.IsTapped, Is.False);

            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 38, 40, 37 }));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.State.Combat, Is.Null);
        }

        [Test]
        public void OnlySuitableCreaturesCanAttack()
        {
            var game = new TestGame();
            var ready = game.Put(0, Creature(1, 1));
            var sick = game.Put(0, Creature(1, 2));
            var hasty = game.Put(0, Creature(1, 3, "Haste"));
            var wall = game.Put(0, Creature(0, 4, "Defender"));
            var tapped = game.Put(0, Creature(1, 5));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            sick.SummoningSickness = hasty.SummoningSickness = tapped.IsTapped = true;
            game.PassAround();

            var attackers = LegalActionGenerator.GetPossibleAttacks(game.State, 0).Select(a => a.AttackerId).Distinct();
            Assert.That(attackers, Is.EqualTo(new[] { ready.InstanceId, hasty.InstanceId }));
            game.AssertRejected(Attack(sick, 1), "summoning sickness");
            game.AssertRejected(Attack(wall, 1), "defender");
            game.AssertRejected(Attack(tapped, 1), "tapped");
            game.AssertRejected(Attack(ready, 0), "Only an opponent");
            game.AssertRejected(new DeclareAttackers(0, new AttackDeclaration(ready.InstanceId, GameTarget.Player(1)),
                new AttackDeclaration(ready.InstanceId, GameTarget.Player(2))), "only attack once");
        }

        [Test]
        public void ABlockedAttackerFightsItsBlockerInstead()
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(3, 3));
            var blocker = game.Put(1, Creature(2, 2));
            game.Attack((attacker, GameTarget.Player(1)));
            game.PassAround();
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.DeclareBlockers));
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)));
            game.PassAround();

            Assert.That(game.Player(1).Life, Is.EqualTo(40));
            Assert.That(blocker.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(attacker.DamageMarked, Is.EqualTo(2));
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void AnAttackerStaysBlockedWhenItsBlockerIsGone()
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(3, 3));
            var blocker = game.Put(1, Creature(2, 2));
            game.Attack((attacker, GameTarget.Player(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)));
            game.Engine.MoveCard(blocker, ZoneType.Exile);
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(40));
        }

        [Test]
        public void DamageIsSplitAmongSeveralBlockers()
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(5, 5));
            var blockers = new[] { game.Put(1, Creature(1, 2)), game.Put(1, Creature(1, 2)), game.Put(1, Creature(1, 2)) };
            game.Attack((attacker, GameTarget.Player(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, blockers.Select(b => new BlockDeclaration(b.InstanceId, attacker.InstanceId)).ToArray()));
            game.PassAround();

            Assert.That(blockers.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield }));
            Assert.That(blockers[2].DamageMarked, Is.EqualTo(1));
            Assert.That(attacker.DamageMarked, Is.EqualTo(3));
        }

        [Test]
        public void EachAttackedPlayerDeclaresTheirOwnBlocksInTurnOrder()
        {
            var game = new TestGame();
            var atThree = game.Put(0, Creature(2, 2));
            var atOne = game.Put(0, Creature(2, 3));
            var blockerOne = game.Put(1, Creature(1, 1));
            game.Put(2, Creature(1, 1));
            var blockerThree = game.Put(3, Creature(1, 1));
            game.Attack((atThree, GameTarget.Player(3)), (atOne, GameTarget.Player(1)));
            game.PassAround();

            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(blockerOne.InstanceId, atThree.InstanceId)), "not attacking you");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blockerOne.InstanceId, atOne.InstanceId)));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(3), "P2 is not attacked and is not asked.");
            game.Submit(new DeclareBlockers(3, new BlockDeclaration(blockerThree.InstanceId, atThree.InstanceId)));
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(0));
        }

        [Test]
        public void FlyingAndMenaceRestrictBlocks()
        {
            var game = new TestGame();
            var flyer = game.Put(0, Creature(2, 2, "Flying"));
            var brute = game.Put(0, Creature(3, 2, "Menace"));
            var ground = game.Put(1, Creature(1, 1));
            var spider = game.Put(1, Creature(1, 3, "Reach"));
            game.Attack((flyer, GameTarget.Player(1)), (brute, GameTarget.Player(1)));
            game.PassAround();

            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(ground.InstanceId, flyer.InstanceId)), "flying");
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(ground.InstanceId, brute.InstanceId)), "menace");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<DeclareBlockers>().Count(), Is.EqualTo(2),
                "Block nothing, or block the flyer with the spider.");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(ground.InstanceId, brute.InstanceId),
                new BlockDeclaration(spider.InstanceId, brute.InstanceId)));
        }

        [Test]
        public void DamageToAPlaneswalkerRemovesLoyalty()
        {
            var game = new TestGame();
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Test", loyalty: 5));
            var attacker = game.Put(0, Creature(3, 3));
            var second = game.Put(0, Creature(2, 2));
            game.Attack((attacker, GameTarget.Card(walker.InstanceId)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(walker.Loyalty, Is.EqualTo(2));
            Assert.That(game.Player(1).Life, Is.EqualTo(40));

            game.AdvanceTo(TurnStep.DeclareAttackers, 0);
            game.Attack((second, GameTarget.Card(walker.InstanceId)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AttackersOfAPlayerWhoLeavesDealNoDamage()
        {
            var game = new TestGame();
            var attacker = game.Put(0, Creature(3, 3));
            game.Attack((attacker, GameTarget.Player(1)));
            game.Submit(new Concede(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Events.OfType<DamageDealt>(), Is.Empty);
        }

        private static DeclareAttackers Attack(CardInstance card, int player) =>
            new DeclareAttackers(0, new AttackDeclaration(card.InstanceId, GameTarget.Player(player)));
    }
}

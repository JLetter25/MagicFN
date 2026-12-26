using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Keywords of creatures that attack and block.
    public sealed partial class KeywordTests
    {
        private static CardDefinition Walker => MockDecks.Card("Walker", "{3}", "Planeswalker — Jace", "+1: You gain 1 life.");

        /// <summary>A planeswalker with this much loyalty.</summary>
        private static CardInstance PutWalker(TestGame game, int player, int loyalty = 4)
        {
            var walker = game.Put(player, Walker);
            walker.AddCounters(CounterType.Loyalty, loyalty);
            return walker;
        }

        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        /// <summary>Resolves only the top of the stack.</summary>
        private static void ResolveOne(TestGame game)
        {
            var count = game.State.Stack.Count;
            for (var i = 0; i < 8 && game.State.PendingChoice == null && game.State.Stack.Count >= count; i++) game.Pass();
        }

        // ---------------------------------------------------------------- Battle cry (702.91)

        [Test]
        public void BattleCryHelpsEveryOtherAttacker()
        {
            // 702.91a: "Whenever this creature attacks, each other attacking creature gets +1/+0 until end of turn."
            var game = Start();
            var (first, second) = (PutReady(game, 0, Real("Goblin Wardriver")), PutReady(game, 0, Real("Goblin Wardriver")));
            var (bear, home) = (PutReady(game, 0, Bear), PutReady(game, 0, Bear));
            game.Attack((first, At(1)), (second, At(2)), (bear, At(3)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(new[] { first, second, bear, home }.Select(c => c.Power), Is.EqualTo(new[] { 3, 3, 4, 2 }), "Each instance counts, and whom they attack does not matter.");
            Assert.That(bear.Toughness, Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Dethrone (702.105)

        [TestCase(40, 40, true)]
        [TestCase(40, 41, false)]
        [TestCase(39, 38, false, TestName = "DethroneCountsYourOwnLifeToo")]
        public void DethroneNeedsThePlayerWithTheMostLife(int attacked, int other, bool isTriggered)
        {
            // "or tied for most life", also with you.
            var game = Start();
            var ogre = PutReady(game, 0, Real("Treasonous Ogre"));
            game.Player(1).Life = attacked;
            game.Player(2).Life = other;
            game.Attack((ogre, At(1)));
            // "Once dethrone triggers, it doesn't matter what happens to the players' life totals before the ability resolves."
            Effects(game).ChangeLife(1, -5);
            game.ResolveStack();
            Assert.That(Counters(ogre), Is.EqualTo(isTriggered ? 1 : 0));
        }

        [Test]
        public void DethroneIsNotForPlaneswalkers()
        {
            // "Dethrone doesn't trigger if the creature attacks a planeswalker, even if its controller has the most life."
            var game = Start();
            var ogre = PutReady(game, 0, Real("Treasonous Ogre"));
            var walker = PutWalker(game, 1);
            game.Player(1).Life = 60;
            game.Attack((ogre, On(walker)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(0));
        }

        [Test]
        public void EachDethroneTriggersSeparately()
        {
            var game = Start();
            PutReady(game, 0, Real("Marchesa, the Black Rose"));
            var ogre = PutReady(game, 0, Real("Treasonous Ogre"));
            game.Attack((ogre, At(1)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(Counters(ogre), Is.EqualTo(2), "Its own, and the one from Marchesa.");
        }

        // ---------------------------------------------------------------- Melee (702.121)

        [Test]
        public void MeleeCountsOpponentsWhoWereAttacked()
        {
            // "It doesn't matter if the attacking creatures are still attacking or even if they are still on the battlefield." And "the effect counts
            // only opponents (and not planeswalkers) that you attacked".
            var game = Start();
            var adriana = PutReady(game, 0, Real("Adriana, Captain of the Guard"));
            var (bear, elf) = (PutReady(game, 0, Bear), PutReady(game, 0, Named("Elf", 1, 1)));
            var walker = PutWalker(game, 3);
            adriana.IsTapped = false;
            game.Attack((adriana, At(1)), (bear, At(2)), (elf, On(walker)));
            while (game.State.PendingChoice != null) game.Choose(0);
            Destroy(game, bear);
            game.ResolveStack();
            Assert.That((adriana.Power, adriana.Toughness), Is.EqualTo((6, 6)));
            Assert.That(elf.Power, Is.EqualTo(3), "It attacks a planeswalker, and gets melee from Adriana.");
        }

        [Test]
        public void MeleeAlsoCountsAnOpponentWhoHasLeft()
        {
            // "It also doesn't matter if the opponent you attacked is still in the game."
            var game = Start();
            var adriana = PutReady(game, 0, Real("Adriana, Captain of the Guard"));
            var bear = PutReady(game, 0, Bear);
            game.Attack((adriana, At(1)), (bear, At(2)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.Submit(new Concede(2));
            game.ResolveStack();
            Assert.That(adriana.Power, Is.EqualTo(6));
        }

        [Test]
        public void MeleeDoesNotCountCreaturesThatEnterAttacking()
        {
            // "Creatures that enter the battlefield attacking were never declared as attackers, so they won't count toward melee's effect."
            var game = Start();
            var adriana = PutReady(game, 0, Real("Adriana, Captain of the Guard"));
            game.Attack((adriana, At(1)));
            game.GiveMana(0, "G");
            game.Cast(0, TestCards.Instant("Create a 1/1 green Elf creature token that's tapped and attacking."), "");
            game.ResolveStack("P2");
            var elf = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(game.State.Combat.Attackers.Single(a => a.CardId == elf.InstanceId).Target.PlayerId, Is.EqualTo(2));
            Assert.That((adriana.Power, elf.Power), Is.EqualTo((5, 1)), "And the token has melee from Adriana, but it did not trigger.");
        }

        // ---------------------------------------------------------------- Mentor (702.134)

        [Test]
        public void MentorComparesPowerTwice()
        {
            // "if two 3/3 creatures with mentor attack and both mentor triggers target the same 2/2 creature, the first to resolve puts a +1/+1 counter
            // on it and the second does nothing."
            var game = Start();
            var (first, second) = (PutReady(game, 0, Named("First", 3, 3, "Mentor")), PutReady(game, 0, Named("Second", 3, 3, "Mentor")));
            var (bear, home) = (PutReady(game, 0, Bear), PutReady(game, 0, Named("Elf", 1, 1)));
            game.Attack((first, At(1)), (second, At(1)), (bear, At(1)));
            while (game.State.PendingChoice != null)
            {
                Assert.That(game.Options.Any(o => o.Contains("Elf")), Is.False, "Only a creature that attacks.");
                game.Choose(0);
            }
            game.ResolveStack();
            Assert.That((Counters(bear), Counters(first), Counters(second), Counters(home)), Is.EqualTo((1, 0, 0, 0)));
        }

        [TestCase(0, 1)]
        [TestCase(-2, 0)]
        public void MentorRemembersThePowerOfWhoeverIsGone(int change, int counters)
        {
            // "If the creature with mentor leaves the battlefield with mentor on the stack, use its power as that creature last existed on the
            // battlefield to determine whether the target creature has less power."
            var game = Start();
            var mentor = PutReady(game, 0, Named("Teacher", 3, 3, "Mentor"));
            var bear = PutReady(game, 0, Bear);
            game.Attack((mentor, At(1)), (bear, At(1)));
            while (game.State.PendingChoice != null) game.Choose(0);
            if (change != 0) Effects(game).AddCounters(mentor.InstanceId, "-1/-1", -change);
            Assert.That(mentor.Power, Is.EqualTo(3 + change));
            Destroy(game, mentor);
            game.ResolveStack();
            Assert.That(Counters(bear), Is.EqualTo(counters));
        }

        [Test]
        public void AegisOfTheLegionSeesWhoIsMentored()
        {
            // 702.134c: it triggers "whenever a mentor ability whose source is the first creature and whose target is the second creature resolves."
            var game = Start();
            var teacher = PutReady(game, 0, Named("Teacher", 2, 2));
            var elf = PutReady(game, 0, Named("Elf", 1, 1));
            var aegis = game.Put(0, Real("Aegis of the Legion"));
            Effects(game).Attach(aegis.InstanceId, teacher.InstanceId);
            game.Attack((teacher, At(1)), (elf, At(1)));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((Counters(elf), elf.GetCounters("shield"), teacher.GetCounters("shield")), Is.EqualTo((1, 1, 0)));
        }

        // ---------------------------------------------------------------- Training (702.149)

        [TestCase(1, false)]
        [TestCase(2, true)]
        public void TrainingNeedsAnAttackerWithGreaterPower(int power, bool isTriggered)
        {
            // "Increasing a creature's power after attackers are declared won't cause a training ability to trigger." And "Once a creature's training
            // ability has triggered, destroying the other attacking creature or reducing its power won't stop" it.
            var game = Start();
            var initiate = PutReady(game, 0, Real("Hopeful Initiate"));
            var other = PutReady(game, 0, Named("Other", power, 3));
            game.Attack((initiate, At(1)), (other, At(2)));
            if (isTriggered) Destroy(game, other);
            else Effects(game).AddCounters(other.InstanceId, CounterType.PlusOnePlusOne, 3);
            game.Notice();
            game.ResolveStack();
            Assert.That(Counters(initiate), Is.EqualTo(isTriggered ? 1 : 0));
        }

        [Test]
        public void SaviorOfOllenbockExilesWhenItTrains()
        {
            // "A creature “trains” when a +1/+1 counter is put onto it at as a result of its training ability resolving."
            var game = Start();
            var savior = PutReady(game, 0, Real("Savior of Ollenbock"));
            var bear = PutReady(game, 0, Bear);
            var (theirs, dead) = (game.Put(1, Named("Ox", 4, 4)), game.Put(2, Named("Ghost", 1, 1), ZoneType.Graveyard));
            Effects(game).AddCounters(savior.InstanceId, CounterType.PlusOnePlusOne, 0);
            game.Attack((savior, At(1)), (bear, At(1)));
            ResolveOne(game);
            game.Choose(ChoiceType.Target, game.Options.Single(o => o.Contains("Ghost")));
            game.ResolveStack();
            Assert.That((Counters(savior), dead.Zone, theirs.Zone), Is.EqualTo((1, ZoneType.Exile, ZoneType.Battlefield)));
            Destroy(game, savior);
            game.ResolveStack();
            Assert.That((dead.Zone, dead.ControllerId), Is.EqualTo((ZoneType.Battlefield, 2)), "It never was there before.");
        }

        [Test]
        public void ACounterFromSomethingElseIsNoTraining()
        {
            var game = Start();
            var savior = PutReady(game, 0, Real("Savior of Ollenbock"));
            game.Put(1, Bear);
            Effects(game).AddCounters(savior.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Notice();
            Assert.That((Counters(savior), game.State.Stack.Count, game.State.PendingChoice == null), Is.EqualTo((1, 0, true)));
            // And without a counter there is no training either.
            var other = Start();
            other.Put(1, Real("Solemnity"));
            var second = PutReady(other, 0, Real("Savior of Ollenbock"));
            var bear = PutReady(other, 0, Bear);
            other.Attack((second, At(1)), (bear, At(1)));
            other.ResolveStack();
            Assert.That((Counters(second), other.State.PendingChoice == null, bear.Zone), Is.EqualTo((0, true, ZoneType.Battlefield)));
        }

        // ---------------------------------------------------------------- Mobilize (702.181)

        [Test]
        public void MobilizedWarriorsAttackWhomYouChoose()
        {
            // "You choose the player, planeswalker, or battle each Warrior token is attacking. They don't all have to attack the same one, and they
            // don't have to attack the same player, planeswalker, or battle as the creature with mobilize."
            var game = Start();
            var voice = PutReady(game, 0, Real("Voice of Victory"));
            var walker = PutWalker(game, 3);
            game.Attack((voice, At(1)));
            game.ResolveStack("P2", "Walker");
            var warriors = game.Named(0, "Warrior");
            Assert.That(warriors.Select(w => (w.Power, w.Toughness, w.IsTapped)), Is.EqualTo(new[] { (1, 1, true), (1, 1, true) }));
            var targets = warriors.Select(w => game.State.Combat.Attackers.Single(a => a.CardId == w.InstanceId).Target).ToList();
            Assert.That((targets[0].PlayerId.Value, targets[1].CardId.Value), Is.EqualTo((2, walker.InstanceId)));
        }

        [Test]
        public void AWarriorThatChangedHandsIsNotSacrificed()
        {
            // 702.181a: "Sacrifice them at the beginning of the next end step." Nobody can sacrifice what they do not control (701.21a).
            var game = Start();
            var voice = PutReady(game, 0, Real("Voice of Victory"));
            game.Attack((voice, At(1)));
            game.ResolveStack("P1", "P1");
            var warriors = game.Named(0, "Warrior");
            game.AdvanceTo(TurnStep.PostcombatMain);
            game.Resolve(0, TestCards.Sorcery("Target opponent gains control of target creature you control."), "G", At(2), On(warriors[0]));
            Assert.That(warriors[0].ControllerId, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Named(0, "Warrior").Count, game.Named(2, "Warrior").Count), Is.EqualTo((0, 1)));
        }

        // ---------------------------------------------------------------- Afflict (702.130)

        [Test]
        public void AfflictTriggersOnceAndIsNoDamage()
        {
            // "If multiple creatures block a creature with afflict, afflict triggers only once." "Afflict causes the defending player to lose life; it's
            // not damage or combat damage." "If a creature is attacking a planeswalker, that planeswalker's controller is the defending player."
            var game = Start();
            var neheb = PutReady(game, 0, Real("Neheb, the Eternal"));
            var walker = PutWalker(game, 2);
            var (a, b) = (game.Put(2, Bear), game.Put(2, Bear));
            game.Fight(neheb, On(walker), a, b);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That((game.Player(2).Life, walker.Loyalty), Is.EqualTo((37, 4)));
            Assert.That(game.State.History.Any(e => e.Type == Core.Cards.TriggerType.PlayerIsDealtDamage), Is.False);
        }

        [Test]
        public void AfflictBeatsLifelink()
        {
            // "Afflict resolves before combat damage is dealt. If this loss of life brings a player to 0 life or less, that player loses the game
            // immediately. A blocking creature with lifelink won't deal combat damage in time to save that player."
            var game = Start();
            var neheb = PutReady(game, 0, Real("Neheb, the Eternal"));
            var cat = game.Put(1, Named("Cat", 5, 5, "Lifelink"));
            game.Player(1).Life = 3;
            game.Fight(neheb, At(1), cat);
            game.ResolveStack();
            Assert.That(game.Player(1).HasLost, Is.True);
        }

        // ---------------------------------------------------------------- Bushido (702.45)

        [Test]
        public void BushidoWorksOnBothSidesAndOncePerFight()
        {
            // 702.45a: "Whenever this creature blocks or becomes blocked, it gets +N/+N until end of turn."
            var game = Start();
            var avenger = PutReady(game, 0, Real("Jade Avenger"));
            var (toshiro, bear) = (game.Put(1, Real("Toshiro Umezawa")), game.Put(1, Bear));
            game.Fight(avenger, At(1), toshiro, bear);
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((avenger.Power, avenger.Toughness, toshiro.Power, toshiro.Toughness), Is.EqualTo((4, 4, 3, 3)));
        }

        [Test]
        public void ASecondBushidoTriggersOnItsOwn()
        {
            // 702.45b, and "the training counter just marks which creatures have been changed".
            var game = Start();
            var sensei = PutReady(game, 0, Real("Sensei Golden-Tail"));
            var (avenger, bear) = (PutReady(game, 0, Real("Jade Avenger")), PutReady(game, 0, Bear));
            game.GiveMana(0, "CW");
            game.Use(0, sensei, "training counter", On(avenger));
            game.ResolveStack();
            sensei.IsTapped = false;
            game.GiveMana(0, "CW");
            game.Use(0, sensei, "training counter", On(bear));
            game.ResolveStack();
            Assert.That((bear.Effective.HasType("Samurai"), bear.Effective.HasType("Bear"), bear.GetCounters("training")), Is.EqualTo((true, true, 1)));
            Effects(game).AddCounters(bear.InstanceId, "training", -1);
            var (x, y) = (game.Put(1, Named("X", 1, 9)), game.Put(1, Named("Y", 1, 9)));
            game.Attack((avenger, At(1)), (bear, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(x.InstanceId, avenger.InstanceId), new BlockDeclaration(y.InstanceId, bear.InstanceId)));
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            game.ResolveStack();
            Assert.That((avenger.Power, bear.Power), Is.EqualTo((5, 3)));
        }

        // ---------------------------------------------------------------- Boast (702.142)

        [Test]
        public void ACreatureBoastsOnceAfterItHasAttacked()
        {
            // "A boast ability can be activated at any point after the creature with that ability has been declared as an attacker ... during the
            // postcombat main phase, during the end step".
            var game = Start();
            var berserker = PutReady(game, 0, Real("Dragonkin Berserker"));
            var raider = game.Put(0, Real("Frenzied Raider"));
            game.GiveMana(0, "CCCCR");
            Assert.That(CanDo(game, new ActivateAbility(0, berserker.InstanceId, 0)), Is.False);
            game.Attack((berserker, At(1)));
            game.AdvanceTo(TurnStep.EndStep);
            game.GiveMana(0, "CCCCRCCCCR");
            game.Use(0, berserker, "5/5");
            game.ResolveStack();
            Assert.That((game.Named(0, "Dragon").Count, Counters(raider)), Is.EqualTo((1, 1)));
            Assert.That(CanDo(game, new ActivateAbility(0, berserker.InstanceId, 0)), Is.False, "Only once each turn.");
        }

        [Test]
        public void DragonkinBerserkerPaysLessForItsBoast()
        {
            var game = Start();
            var berserker = PutReady(game, 0, Real("Dragonkin Berserker"));
            for (var i = 0; i < 3; i++) game.Put(0, Named("Dragon", 1, 1, "", "Dragon"));
            game.Attack((berserker, At(1)));
            game.GiveMana(0, "CR");
            game.Use(0, berserker, "5/5");
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0), "{4}{R} less three.");
        }

        [Test]
        public void ACreatureThatEntersAttackingCannotBoast()
        {
            // "If a creature with a boast ability is put onto the battlefield attacking, it was never declared as an attacker. Its boast ability can't be
            // activated that turn."
            var game = Start();
            var bear = PutReady(game, 0, Bear);
            var berserker = game.Put(0, Real("Dragonkin Berserker"), ZoneType.Hand);
            game.Attack((bear, At(1)));
            game.GiveMana(0, "G");
            game.Cast(0, TestCards.Instant("Put a creature card from your hand onto the battlefield tapped and attacking."), "");
            game.ResolveStack();
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Combat.Attackers.Any(a => a.CardId == berserker.InstanceId), Is.True);
            game.GiveMana(0, "CCCCR");
            Assert.That(CanDo(game, new ActivateAbility(0, berserker.InstanceId, 0)), Is.False);
        }

        [Test]
        public void WhoeverTakesACreatureThatAttackedCanLetItBoast()
        {
            // "If it's not your turn and you gain control of a creature with a boast ability after that creature attacked, you can activate that
            // creature's boast ability if it hasn't been activated yet that turn."
            var game = Start();
            var berserker = PutReady(game, 0, Real("Dragonkin Berserker"));
            game.Attack((berserker, At(1)));
            PassTo(game, 2);
            game.Resolve(2, TestCards.Instant("Gain control of target creature."), "G", On(berserker));
            PassTo(game, 2);
            game.GiveMana(2, "CCCCR");
            game.Use(2, berserker, "5/5");
            game.ResolveStack();
            Assert.That(game.Named(2, "Dragon").Count, Is.EqualTo(1));
        }
    }
}

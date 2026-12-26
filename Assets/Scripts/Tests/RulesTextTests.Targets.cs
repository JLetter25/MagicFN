using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // The second half of chapter 1: targets, costs, life, damage and counters.
    public sealed partial class RulesTextTests
    {
        private static CardInstance Ready(TestGame game, int player, CardDefinition card)
        {
            var instance = game.Put(player, card);
            instance.SummoningSickness = false;
            return instance;
        }

        /// <summary>Everybody passes until it is this player's turn to act.</summary>
        private static void PassTo(TestGame game, int player)
        {
            for (var i = 0; i < 8 && game.State.PriorityPlayerId != player; i++) game.Pass();
        }

        private static CardInstance CastFrom(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets)
        {
            var spell = game.Put(player, card, ZoneType.Hand);
            game.GiveMana(player, mana);
            game.Submit(new CastSpell(player, spell.InstanceId, targets: targets));
            return spell;
        }

        // ---------------------------------------------------------------- 115. Targets

        [Test]
        public void EachWordTargetMayMeanTheSameCreature()
        {
            // 115.3: "If the spell or ability uses the word 'target' in multiple places, the same object or player can be chosen once for each instance."
            var game = Start();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Seeds of Strength"), "GW", On(bear), On(bear), On(bear));
            Assert.That(Stats(bear), Is.EqualTo(((int?)5, (int?)5)));
            var two = game.Put(0, TestCards.Instant("Two target creatures each get +1/+1 until end of turn."), ZoneType.Hand);
            Assert.That(CanDo(game, new CastSpell(0, two.InstanceId, targets: new[] { On(bear), On(bear) }) { TapsForMana = true }), Is.False);
        }

        [Test]
        public void AnyTargetIsACreatureAPlayerAPlaneswalkerOrABattle()
        {
            // 115.4: "These targets may be creatures, players, planeswalkers, or battles. Other game objects, such as noncreature artifacts or spells, can't
            // be chosen."
            var game = Start();
            var (bear, relic) = (game.Put(1, Bear), game.Put(1, Artifact("Relic")));
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Ajani", "+1: You gain 1 life."));
            Effects(game).AddCounters(walker.InstanceId, CounterType.Loyalty, 5);
            var siege = game.Put(1, MockDecks.Card("Invasion", "{3}", "Battle — Siege", ""));
            siege.ProtectorId = 2;
            Effects(game).AddCounters(siege.InstanceId, CounterType.Defense, 5);
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            bool CanHit(GameTarget target) => CanDo(game, new CastSpell(0, bolt.InstanceId, targets: new[] { target }));
            Assert.That((CanHit(On(bear)), CanHit(On(walker)), CanHit(On(siege)), CanHit(At(1)), CanHit(On(relic))), Is.EqualTo((true, true, true, true, false)));
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { On(siege) }));
            game.ResolveStack();
            Assert.That(siege.GetCounters(CounterType.Defense), Is.EqualTo(2));
        }

        [Test]
        public void ADivisionStaysWhenTheTargetsChange()
        {
            // 115.7f: "When changing targets or choosing new targets for that spell or ability, the original division can't be changed."
            var game = Start();
            var (one, two, other) = (game.Put(1, Named("One", 9, 9)), game.Put(1, Named("Two", 9, 9)), game.Put(1, Named("Other", 9, 9)));
            var lightning = game.Cast(0, Real("Arc Lightning"), "RCC", On(one), On(two));
            while (game.State.PendingChoice != null) game.Say("2");
            CastFrom(game, 0, Real("Redirect"), "UU", On(lightning));
            game.PassAround();
            while (game.State.PendingChoice != null) game.Choose(game.Options.FindIndex(o => o.Contains("Other")) is var i && i >= 0 && other.DamageMarked == 0 ? i : 0);
            game.ResolveStack();
            Assert.That((one.DamageMarked, two.DamageMarked, other.DamageMarked), Is.EqualTo((0, 1, 2)));
        }

        [Test]
        public void ThreeTimesTheSameTargetAreThreeTargets()
        {
            // 115.9a: "If the same object or player became a target more than once, each of those instances is counted separately."
            var game = Start();
            var bear = game.Put(0, Bear);
            var seeds = game.Cast(0, Real("Seeds of Strength"), "GW", On(bear), On(bear), On(bear));
            var misdirection = game.Put(1, Real("Misdirection"), ZoneType.Hand);
            game.GiveMana(1, "UUCCC");
            PassTo(game, 1);
            Assert.That(CanDo(game, new CastSpell(1, misdirection.InstanceId, targets: new[] { On(seeds) })), Is.False);
        }

        [Test]
        public void ATargetThatIsGoneIsStillCounted()
        {
            // 115.9a: "checks the number of times any object or player was chosen as the target ... not the number of its targets that are currently legal."
            var game = Start();
            var (one, two) = (game.Put(1, Bear), game.Put(1, Bear));
            var spell = game.Cast(0, TestCards.Instant("Two target creatures each get -1/-1 until end of turn."), "G", On(one), On(two));
            Destroy(game, one);
            var misdirection = game.Put(1, Real("Misdirection"), ZoneType.Hand);
            game.GiveMana(1, "UUCCC");
            PassTo(game, 1);
            Assert.That(CanDo(game, new CastSpell(1, misdirection.InstanceId, targets: new[] { On(spell) })), Is.False);
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ASpellThatTargetsSomethingOfYoursIsAskedNow(bool isGone, bool canCounter)
        {
            // 115.9b: "If an object it targets is no longer in the zone it's expected to be in ..., that target is ignored; its last known information is
            // not used."
            var game = Start();
            var bear = game.Put(1, Bear);
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", On(bear));
            if (isGone) Destroy(game, bear);
            var rebuff = game.Put(1, Real("Rebuff the Wicked"), ZoneType.Hand);
            game.GiveMana(1, "W");
            PassTo(game, 1);
            Assert.That(CanDo(game, new CastSpell(1, rebuff.InstanceId, targets: new[] { On(bolt) })), Is.EqualTo(canCounter));
        }

        [Test]
        public void ASpellThatTargetsOneCreatureThreeTimesTargetsOnlyThat()
        {
            // 115.9c: "If that number is one (even if the spell or ability targets that object or player multiple times), the current state of that spell or
            // ability's target is checked".
            var game = Start();
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            var bear = game.Put(0, Bear);
            game.Cast(0, Real("Seeds of Strength"), "GW", On(zada), On(zada), On(zada));
            game.ResolveStack();
            Assert.That((Stats(zada), Stats(bear)), Is.EqualTo((((int?)6, (int?)6), ((int?)5, (int?)5))));
        }

        [Test]
        public void SeveralDifferentTargetsAreNotOnlyOne()
        {
            var game = Start();
            var zada = game.Put(0, Real("Zada, Hedron Grinder"));
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Bear));
            game.Cast(0, Real("Seeds of Strength"), "GW", On(zada), On(zada), On(bear));
            game.ResolveStack();
            Assert.That((Stats(zada), Stats(bear), Stats(other)), Is.EqualTo((((int?)5, (int?)5), ((int?)3, (int?)3), ((int?)2, (int?)2))));
        }

        // ---------------------------------------------------------------- 118. Costs

        [Test]
        public void ACardWithoutAManaCostNeedsAnotherCost()
        {
            // 118.6a: "If an unpayable cost is increased by an effect ..., the cost is still unpayable. If an alternative cost is applied to an unpayable
            // cost ..., the alternative cost may be paid."
            var game = Start();
            game.Put(0, TestCards.Enchantment("Spells you cast cost {1} more to cast."));
            var vision = game.Put(0, Real("Ancestral Vision"), ZoneType.Hand);
            game.GiveMana(0, "WUBRGCCC");
            Assert.That(CanDo(game, new CastSpell(0, vision.InstanceId, targets: new[] { At(0) })), Is.False);
            game.Put(0, Real("Fist of Suns"));
            game.Submit(new CastSpell(0, vision.InstanceId, targets: new[] { At(0) }));
            Assert.That((vision.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Stack, 2)), "Five colors and one more.");
        }

        [Test]
        public void ACostThatIsReplacedWasStillPaid()
        {
            // 118.11: "Even if they are, meaning the actions that are performed don't match the actions that are called for, the cost has still been paid."
            var game = Start();
            game.Put(1, Real("Rest in Peace"));
            var bear = game.Put(0, Bear);
            var altar = game.Put(0, Artifact("Altar", "Sacrifice a creature: You gain 2 life."));
            game.Use(0, altar, "gain 2 life");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Exile, 42)));
        }

        [Test]
        public void NobodyDrawsForAStandstillThatIsGone()
        {
            // 118.12: "Then an ability is activated that exiles Standstill. When Standstill's ability resolves, you're unable to pay the 'sacrifice this
            // enchantment' cost. No player will draw cards."
            var game = Start();
            var standstill = game.Put(0, Real("Standstill"));
            game.Cast(0, TestCards.Instant("You gain 1 life."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            Effects(game).MoveCards(new[] { standstill.InstanceId }, ZoneType.Exile);
            var hands = game.State.Players.Select(p => p.Hand.Count).ToList();
            game.ResolveStack();
            Assert.That(game.State.Players.Select(p => p.Hand.Count), Is.EqualTo(hands));
        }

        [TestCase(true, 3)]
        [TestCase(false, 0)]
        public void SearchingCountsAlsoWhenNothingIsFound(bool searches, int life)
        {
            // 118.12b: "This clause checks whether the player chose to search, not whether the player took any of the additional actions."
            var game = Start();
            game.Cast(0, TestCards.Sorcery("You may search your library for an artifact card, reveal it, put it into your hand, then shuffle. If you do, you gain 3 life."), "G");
            game.PassAround();
            game.Say(searches ? "Yes" : "No");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.Player(0).Life, Is.EqualTo(40 + life));
        }

        // ---------------------------------------------------------------- 119. Life

        [TestCase("Yasharn, Implacable Earth")]
        [TestCase("Platinum Emperion")]
        public void ZeroLifeCanAlwaysBePaid(string name)
        {
            // 119.4b: "Players can always pay 0 life, no matter what their ... life total is, and even if an effect says players can't pay life."
            var game = Start();
            game.Put(0, Real(name));
            var deluge = game.Put(0, Real("Toxic Deluge"), ZoneType.Hand);
            game.GiveMana(0, "BCC");
            Assert.That(CanDo(game, new CastSpell(0, deluge.InstanceId, x: 1)), Is.False);
            game.Submit(new CastSpell(0, deluge.InstanceId, x: 0));
            game.ResolveStack();
            Assert.That((deluge.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
        }

        [Test]
        public void NothingIsAddedToAGainOfNoLife()
        {
            // 119.10: "If a player gains 0 life, no life gain event would occur, and these effects won't apply."
            var game = Start();
            game.Put(0, Real("Angel of Vitality"));
            game.Put(0, TestCards.Enchantment("Whenever you gain life, draw a card."));
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.Instant("You gain 1 life for each artifact you control."), "G");
            Assert.That((game.Player(0).Life, game.State.Stack.Count, game.Player(0).Hand.Count), Is.EqualTo((40, 0, hand)));
            game.Resolve(0, TestCards.Instant("You gain 1 life."), "G");
            Assert.That((game.Player(0).Life, game.State.Stack.Count), Is.EqualTo((42, 1)));
        }

        // ---------------------------------------------------------------- 120. Damage

        [Test]
        public void WitherLifelinkAndBoonReflectionCountWhatIsNotPrevented()
        {
            // The first example of 120.4d: "one -1/-1 counter is put on the 2/2 creature, the active player gains 2 life, 2 damage is marked on the 3/3
            // creature."
            var game = Start();
            game.Put(0, Real("Boon Reflection"));
            var attacker = Ready(game, 0, Named("Withered", 3, 3, "Wither, lifelink"));
            var blocker = game.Put(1, Bear);
            game.Fight(attacker, At(1), blocker);
            game.Resolve(0, TestCards.Instant("Prevent the next 2 damage that would be dealt to target creature this turn."), "G", On(blocker));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((blocker.GetCounters(CounterType.MinusOneMinusOne), blocker.DamageMarked, game.Player(0).Life, attacker.DamageMarked), Is.EqualTo((1, 0, 42, 2)));
        }

        [Test]
        public void WorshipSeesTheLifeThatAweStrikeGivesAtTheSameTime()
        {
            // The second example of 120.4d: the player at 2 life loses 5 and gains 5 at the same time. "Worship's effect sees that the damage event would not
            // reduce the player's life total to less than 1, so Worship's effect is not applied."
            var game = Start(2);
            game.Put(1, Real("Worship"));
            game.Put(1, Bear);
            Effects(game).ChangeLife(1, 2 - game.Player(1).Life);
            var (one, two) = (Ready(game, 0, Named("One", 5, 5)), Ready(game, 0, Named("Two", 5, 5)));
            game.Attack((one, At(1)), (two, At(1)));
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(1));
            PassTo(game, 1);
            CastFrom(game, 1, Real("Awe Strike"), "W", On(one));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(2));
        }

        [TestCase("Angel's Grace", 3, 1)]
        [TestCase("Elderscale Wurm", 8, 7)]
        public void LifeOfALifelinkerCountsBeforeSomeLifeIsKept(string name, int before, int after)
        {
            // 120.4c: damage "is processed into its results, as modified by replacement effects that interact with those results". The life that a blocker
            // with lifelink gives at the same time is one of them, so it is not added to the life that is kept.
            var game = Start(2);
            var blocker = game.Put(1, Named("Healer", 2, 9, "Lifelink"));
            if (name == "Elderscale Wurm") game.Put(1, Real(name));
            Effects(game).ChangeLife(1, before - game.Player(1).Life);
            var (one, two) = (Ready(game, 0, Named("One", 9, 9)), Ready(game, 0, Named("Two", 9, 9)));
            game.Attack((one, At(1)), (two, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(blocker.InstanceId, one.InstanceId)));
            PassTo(game, 1);
            if (name == "Angel's Grace") CastFrom(game, 1, Real(name), "W");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((after, false)));
        }

        [Test]
        public void TheLossIsDoubledBeforeSomeLifeIsKept()
        {
            // 616.1: whoever loses the life applies Bloodletter of Aclazotz first, and then keeps 1 life.
            var game = Start(2);
            Effects(game).ChangeLife(1, 3 - game.Player(1).Life);
            game.Put(0, Real("Bloodletter of Aclazotz"));
            game.Put(1, Real("Worship"));
            game.Put(1, Bear);
            game.Resolve(0, TestCards.Instant("This spell deals 2 damage to target player."), "G", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(1));
        }

        [TestCase(true, 1)]
        [TestCase(false, -3)]
        public void WorshipNeedsACreature(bool hasCreature, int life)
        {
            var game = Start(3);
            game.Put(1, Real("Worship"));
            if (hasCreature) game.Put(1, Bear);
            Effects(game).ChangeLife(1, 2 - game.Player(1).Life);
            game.Resolve(0, TestCards.Instant("This spell deals 5 damage to target player."), "G", At(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
            if (hasCreature) game.Resolve(0, TestCards.Instant("Target player loses 1 life."), "G", At(1));
            Assert.That((game.Player(1).Life, game.Player(1).HasLost), Is.EqualTo((hasCreature ? 0 : life, true)), "It is only about damage.");
        }

        [Test]
        public void DamageStaysOnWhatIsNoCreatureForAWhile()
        {
            // 120.6: "Damage marked on a creature remains until the cleanup step, even if that permanent stops being a creature."
            var game = Start();
            var golem = game.Put(0, MockDecks.Creature("Golem", "{4}", "Golem", 4, 5));
            game.Resolve(0, TestCards.Instant("This spell deals 3 damage to target creature."), "G", On(golem));
            var song = game.Resolve(0, Real("Song of the Dryads"), "GCC", On(golem));
            Assert.That((golem.IsCreature, golem.DamageMarked), Is.EqualTo((false, 3)));
            Destroy(game, song);
            Assert.That((golem.IsCreature, golem.DamageMarked, golem.Zone), Is.EqualTo((true, 3, ZoneType.Battlefield)));
            game.Resolve(0, TestCards.Instant("Target creature gets -0/-2 until end of turn."), "G", On(golem));
            Assert.That(golem.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void NoDamageTriggersNothing()
        {
            // 120.8: "If a source would deal 0 damage, it does not deal damage at all. That means abilities that trigger on damage being dealt won't trigger."
            var game = Start();
            var bear = game.Put(1, Named("Bear", 2, 9, "Whenever this creature is dealt damage, you gain 1 life."));
            game.Put(0, TestCards.Enchantment("If a source you control would deal damage, it deals that much damage plus 2 instead."));
            game.Resolve(0, TestCards.Instant("This spell deals damage to target creature equal to the number of artifacts you control."), "G", On(bear));
            Assert.That((bear.DamageMarked, game.State.Stack.Count), Is.EqualTo((0, 0)));
            game.Put(0, Artifact("Relic"));
            game.Resolve(0, TestCards.Instant("This spell deals damage to target creature equal to the number of artifacts you control."), "G", On(bear));
            Assert.That((bear.DamageMarked, game.State.Stack.Count), Is.EqualTo((3, 1)));
        }

        [Test]
        public void ATriggerCountsOnlyTheDamageOfItsSources()
        {
            // 120.9: "it refers only to the damage dealt by the specified sources and not to any damage dealt at the same time by other sources."
            var game = Start(2);
            game.Put(0, TestCards.Enchantment("Whenever one or more Goblins you control deal combat damage to a player, you gain that much life."));
            var (goblin, beast) = (Ready(game, 0, Named("Goblin", 2, 2, "", "Goblin")), Ready(game, 0, Named("Large", 5, 5)));
            game.Attack((goblin, At(1)), (beast, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That((game.Player(1).Life, game.Player(0).Life), Is.EqualTo((33, 42)));
        }

        [Test]
        public void ExcessDamageIsCountedForAllSourcesTogether()
        {
            // 120.10: "If those sources together dealt an amount of damage to a creature greater than lethal damage, excess damage equal to the difference was
            // dealt to that creature."
            var game = Start(2);
            game.Put(0, Real("Fall of Cair Andros"));
            game.Put(0, Named("One", 3, 3));
            game.Put(0, Named("Two", 3, 3));
            var large = game.Put(1, Named("Large", 4, 4));
            game.Resolve(0, TestCards.Sorcery("Each creature you control deals damage equal to its power to target creature."), "G", On(large));
            Assert.That((large.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Single(c => c.IsToken).Power, Is.EqualTo(2), "An Army with one +1/+1 counter for each damage of the excess.");
        }

        // ---------------------------------------------------------------- 122. Counters

        [Test]
        public void SkullbriarsCountersCountInTheGraveyard()
        {
            // 122.1a: "A +X/+Y counter on a creature or on a creature card in a zone other than the battlefield ... adds X to that object's power and Y to
            // that object's toughness."
            var game = Start();
            var skullbriar = game.Put(0, Real("Skullbriar, the Walking Grave"));
            Effects(game).AddCounters(skullbriar.InstanceId, CounterType.PlusOnePlusOne, 3);
            Destroy(game, skullbriar);
            Assert.That((skullbriar.Zone, Stats(skullbriar)), Is.EqualTo((ZoneType.Graveyard, ((int?)4, (int?)4))));
            game.Resolve(0, TestCards.Sorcery("You gain life equal to the power of target creature card in your graveyard."), "G", On(skullbriar));
            Assert.That(game.Player(0).Life, Is.EqualTo(44));
        }
    }
}

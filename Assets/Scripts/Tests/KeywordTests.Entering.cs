using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // Keywords of permanents that enter, or that watch others enter, and what permanents can or cannot do.
    public sealed partial class KeywordTests
    {
        private static CardDefinition Artifact(string name, string text = "") => MockDecks.Card(name, "{1}", "Artifact", text);

        /// <summary>Casts a permanent and stops as soon as it has entered, with what triggered then still on the stack.</summary>
        private static CardInstance Enter(TestGame game, int player, CardDefinition card, string mana, params GameTarget[] targets)
        {
            var permanent = game.Cast(player, card, mana, targets);
            for (var i = 0; i < 8 && permanent.Zone == ZoneType.Stack && game.State.PendingChoice == null; i++) game.Pass();
            return permanent;
        }

        private static CardInstance Only(TestGame game, int player, string name) => game.Named(player, name).Single();

        // ---------------------------------------------------------------- Living weapon, For Mirrodin! and job select (702.92, 702.163, 702.182)

        [TestCase("Kaldra Compleat", "Phyrexian Germ", 5, "B")]
        [TestCase("Hexplate Wallbreaker", "Rebel", 4, "R")]
        [TestCase("Dancer's Chakrams", "Hero", 3, "")]
        public void ACreatureComesWithItsEquipment(string equipment, string creature, int power, string color)
        {
            // "The Phyrexian Germ token enters the battlefield as a 0/0 creature and the Equipment becomes attached to it before state-based actions would
            // cause the token to die. Abilities that trigger as the token enters the battlefield see that a 0/0 creature entered the battlefield."
            var game = Start();
            game.Put(0, Real("Mentor of the Meek"));
            var weapon = Enter(game, 0, Real(equipment), "RRWWCCCCCCC");
            ResolveOne(game);
            var token = Only(game, 0, creature);
            Assert.That((weapon.AttachedToId, token.Power, token.Toughness), Is.EqualTo(((int?)token.InstanceId, power, power)));
            Assert.That(string.Join("", token.Effective.Colors), Is.EqualTo(color));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "Mentor of the Meek saw a creature with power 2 or less.");
        }

        [Test]
        public void OnlyOneOfTwoGermsGetsTheWeapon()
        {
            // "If the living weapon trigger causes two Phyrexian Germs to be created ..., the Equipment becomes attached to one of them. The other will be
            // put into your graveyard and subsequently cease to exist"
            var game = Start();
            game.Put(0, Real("Doubling Season"));
            var kite = Enter(game, 0, Real("Kaldra Compleat"), "CCCCCCC");
            game.ResolveStack();
            Assert.That(Only(game, 0, "Phyrexian Germ").InstanceId, Is.EqualTo(kite.AttachedToId));
            Assert.That(game.Events.OfType<CardMoved>().Count(e => e.To == ZoneType.Graveyard), Is.EqualTo(1));
        }

        [Test]
        public void OnlyOneOfTwoRebelsGetsTheLens()
        {
            // "the Equipment becomes attached to only one of them."
            var game = Start();
            game.Put(0, Real("Doubling Season"));
            var lens = Enter(game, 0, Real("Hexplate Wallbreaker"), "RRCCC");
            game.ResolveStack();
            Assert.That(game.Named(0, "Rebel").Select(c => c.Power).OrderBy(p => p), Is.EqualTo(new[] { 2, 4 }));
            Assert.That(game.State.GetCard(lens.AttachedToId.Value).Power, Is.EqualTo(4));
        }

        [Test]
        public void AGermDiesWhenItsWeaponGoesToAnotherCreature()
        {
            // "Once the Phyrexian Germ token is no longer equipped, it will be put into your graveyard and subsequently cease to exist"
            var game = Start();
            var bear = PutReady(game, 0, Bear);
            var cyst = Enter(game, 0, Real("Nettlecyst"), "CCC");
            game.ResolveStack();
            Assert.That(Only(game, 0, "Phyrexian Germ").Power, Is.EqualTo(1));
            game.GiveMana(0, "CC");
            game.Use(0, cyst, "Equip", On(bear));
            game.ResolveStack();
            Assert.That((game.Named(0, "Phyrexian Germ").Count, cyst.AttachedToId, bear.Power), Is.EqualTo((0, (int?)bear.InstanceId, 3)));
        }

        [Test]
        public void AGermWithoutItsWeaponDiesAtOnce()
        {
            var game = Start();
            game.Put(0, TestCards.Enchantment("Whenever a creature you control enters, you gain 1 life."));
            var cyst = Enter(game, 0, Real("Nettlecyst"), "CCC");
            Destroy(game, cyst);
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Named(0, "Phyrexian Germ").Count), Is.EqualTo((41, 0)));
        }

        [Test]
        public void AWeaponThatIsACreatureCannotBeCarried()
        {
            // 301.5c: "An Equipment that's also a creature can't equip a creature unless that Equipment has reconfigure."
            var game = Start();
            game.Put(0, Real("March of the Machines"));
            var cyst = Enter(game, 0, Real("Nettlecyst"), "CCC");
            game.ResolveStack();
            Assert.That((cyst.IsCreature, cyst.Power, cyst.AttachedToId, game.Named(0, "Phyrexian Germ").Count), Is.EqualTo((true, 3, (int?)null, 0)));
        }

        // ---------------------------------------------------------------- Fabricate (702.123)

        [Test]
        public void FabricateIsDecidedWhenItResolves()
        {
            // "Weaponcraft Enthusiast will enter the battlefield as a 0/1 creature, then its fabricate ability goes on the stack. ... You choose whether
            // to put +1/+1 counters on the creature or create Servo tokens as the fabricate ability is resolving."
            var game = Start();
            var master = Enter(game, 0, Real("Marionette Master"), "BBCCCC");
            Assert.That((game.State.Stack.Count, master.Power, game.State.PendingChoice == null), Is.EqualTo((1, 1, true)));
            game.ResolveStack("Put 3");
            Assert.That((master.Power, master.Toughness, game.Named(0, "Servo").Count), Is.EqualTo((4, 6, 0)));
        }

        [Test]
        public void ServosAreArtifactsWhoseDeathMarionetteMasterSees()
        {
            var game = Start();
            var master = Enter(game, 0, Real("Marionette Master"), "BBCCCC");
            game.ResolveStack("Create 3");
            var servos = game.Named(0, "Servo");
            Assert.That((servos.Count, servos[0].Power, servos[0].Toughness, servos[0].Effective.HasType("Artifact"), servos[0].Effective.Colors.Count(c => c != ManaType.C)), Is.EqualTo((3, 1, 1, true, 0)));
            Destroy(game, servos[0], master);
            // "If Marionette Master and an artifact you control are put into a graveyard at the same time, Marionette Master's ability triggers."
            game.Choose(ChoiceType.Target, "P2");
            game.ResolveStack();
            Assert.That(game.Player(2).Life, Is.EqualTo(39));
        }

        [Test]
        public void FabricateMakesServosWhenCountersAreImpossible()
        {
            // "If you can't put +1/+1 counters on the creature for any reason as fabricate resolves ..., you just create Servo tokens."
            var game = Start();
            game.Put(1, Real("Solemnity"));
            Enter(game, 0, Real("Marionette Master"), "BBCCCC");
            ResolveOne(game);
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Servo").Count), Is.EqualTo((true, 3)));
        }

        [Test]
        public void EachFabricateIsItsOwnChoice()
        {
            // 702.123b: "If a permanent has multiple instances of fabricate, each triggers separately."
            var game = Start();
            game.Put(0, Real("Cayth, Famed Mechanist"));
            var apprentice = Enter(game, 0, Real("Marionette Apprentice"), "BC");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.ResolveStack("Put 1", "Create 1");
            Assert.That((Counters(apprentice), game.Named(0, "Servo").Count), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- Riot (702.136)

        [Test]
        public void RiotIsDecidedBeforeAnybodyCanRespond()
        {
            // "Riot is a replacement effect. Players can't respond to your choice of a +1/+1 counter or haste."
            var game = Start();
            var goblin = Enter(game, 0, Real("Zhur-Taa Goblin"), "RG");
            Assert.That((goblin.Zone, game.Options.Count, game.State.PendingChoice.PlayerId), Is.EqualTo((ZoneType.Battlefield, 2, 0)));
            game.Say("With haste");
            Assert.That((game.State.Stack.Count, goblin.Power, goblin.HasKeyword(Keyword.Haste)), Is.EqualTo((0, 2, true)));
            Assert.That(CanDo(game, new TapForMana(0, goblin.InstanceId, 0)), Is.False);
            // "It doesn't lose it as the turn ends or if another player gains control of it."
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, TestCards.Sorcery("Gain control of target creature."), "G", On(goblin));
            game.Attack((goblin, At(2)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
        }

        [Test]
        public void RiotGivesHasteWhenCountersAreImpossible()
        {
            // "If a creature entering the battlefield has riot but can't have +1/+1 counters put on it, it gains haste."
            var game = Start();
            game.Put(1, Real("Solemnity"));
            var goblin = Enter(game, 0, Real("Zhur-Taa Goblin"), "RG");
            Assert.That((game.State.PendingChoice == null, goblin.Zone, goblin.HasKeyword(Keyword.Haste)), Is.EqualTo((true, ZoneType.Battlefield, true)));
        }

        [Test]
        public void HasteFromRiotStaysWithoutRiot()
        {
            // "Once a creature with riot has entered the battlefield, it keeps its +1/+1 counter or haste even if it loses riot."
            var game = Start();
            var rhythm = game.Put(0, Real("Rhythm of the Wild"));
            var bear = Enter(game, 0, Bear, "GG");
            game.Say("With haste");
            Destroy(game, rhythm);
            Assert.That((bear.HasKeyword(Keyword.Riot), bear.HasKeyword(Keyword.Haste)), Is.EqualTo((false, true)));
        }

        [Test]
        public void AGodThatIsNoCreatureHasNoRiot()
        {
            // "a creature card entering the battlefield as a noncreature permanent won't have riot (for example, Thassa, God of the Sea while your other
            // permanents contribute only four to your devotion to blue)."
            var game = Start();
            game.Put(0, Real("Rhythm of the Wild"));
            var thassa = Enter(game, 0, Real("Thassa, God of the Sea"), "UCC");
            Assert.That((game.State.PendingChoice == null, thassa.Zone, thassa.IsCreature), Is.EqualTo((true, ZoneType.Battlefield, false)));
            foreach (var i in Enumerable.Range(0, 2)) game.Put(0, MockDecks.Creature("Seer " + i, "{U}{U}", "Seer", 1, 1));
            game.Notice();
            // "it will have riot but it will be too late for the replacement effect to have any effect."
            Assert.That((thassa.IsCreature, thassa.HasKeyword(Keyword.Riot), game.State.PendingChoice == null, Counters(thassa), thassa.HasKeyword(Keyword.Haste)), Is.EqualTo((true, true, true, 0, false)));
        }

        // ---------------------------------------------------------------- Evolve (702.100)

        [TestCase(1, 2, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(2, 1, 1)]
        [TestCase(0, 3, 1)]
        public void EvolveComparesPowerWithPowerAndToughnessWithToughness(int power, int toughness, int counters)
        {
            // "When comparing the stats of the two creatures for evolve, you always compare power to power and toughness to toughness."
            var game = Start();
            var sage = game.Put(0, Real("Gyre Sage"));
            Enter(game, 0, Named("New", power, toughness), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(counters), "If neither stat of the new creature is greater, evolve won't trigger at all.");
            game.ResolveStack();
            Assert.That(Counters(sage), Is.EqualTo(counters));
        }

        [Test]
        public void EvolveCountsTheCountersThatACreatureEntersWith()
        {
            // "a 1/1 creature that enters the battlefield with two +1/+1 counters on it will cause the evolve ability of a 2/2 creature to trigger."
            var game = Start();
            var sage = game.Put(0, Real("Gyre Sage"));
            Effects(game).AddCounters(sage.InstanceId, CounterType.PlusOnePlusOne, 1);
            Enter(game, 0, Named("Grower", 1, 1, "This creature enters with two +1/+1 counters on it."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(Counters(sage), Is.EqualTo(2));
        }

        [Test]
        public void EvolveComparesAgainForTheSecondOfTwoCreatures()
        {
            // "if you control a 2/2 creature with evolve and two 3/3 creatures enter the battlefield, evolve will trigger twice. The first ability will
            // resolve and put a +1/+1 counter on the creature with evolve. When the second ability tries to resolve, neither the power nor the toughness
            // of the new creature is greater"
            var game = Start();
            var elk = game.Put(0, Named("Evolver", 2, 2, "Evolve"));
            game.Resolve(0, TestCards.Sorcery("Create two 3/3 green Beast creature tokens."), "G");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.ResolveStack();
            Assert.That(Counters(elk), Is.EqualTo(1));
        }

        [Test]
        public void EvolveMayLookAtTheOtherNumberInTheEnd()
        {
            // "if you control a 2/2 creature with evolve and a 1/3 creature enters the battlefield under your control, its toughness is greater so evolve
            // will trigger. In response, the 1/3 creature gets +2/-2. When the evolve trigger tries to resolve, its power is greater. You'll put a +1/+1
            // counter on the creature with evolve."
            var game = Start();
            var elk = game.Put(0, Named("Evolver", 2, 2, "Evolve"));
            var other = Enter(game, 0, Named("Other", 1, 3), "G");
            game.Cast(0, TestCards.Instant("Target creature gets +2/-2 until end of turn."), "G", On(other));
            game.ResolveStack();
            Assert.That(Counters(elk), Is.EqualTo(1));
        }

        [Test]
        public void OnlyACreatureEvolves()
        {
            // 702.100c: "A creature can't have a greater power or toughness than a noncreature permanent."
            var game = Start();
            var thing = game.Put(0, TestCards.Enchantment("Evolve"));
            Enter(game, 0, Bear, "GG");
            Assert.That((game.State.Stack.Count, Counters(thing)), Is.EqualTo((0, 0)));
        }

        [Test]
        public void EachEvolveTriggers()
        {
            // 702.100d: "If a creature has multiple instances of evolve, each triggers separately."
            var game = Start();
            var elk = game.Put(0, Named("Evolver", 1, 1, "Evolve\nEvolve"));
            Enter(game, 0, Named("Giant", 9, 9), "G");
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(Counters(elk), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Fading (702.32)

        [Test]
        public void FadingLastsOneUpkeepLongerThanItsCounters()
        {
            // 702.32a: "At the beginning of your upkeep, remove a fade counter from this permanent. If you can't, sacrifice the permanent."
            var game = Start(2);
            var beast = Enter(game, 0, Real("Blastoderm"), "GGCC");
            Assert.That(beast.GetCounters("fade"), Is.EqualTo(3));
            for (var left = 2; left >= 0; left--)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                Assert.That(beast.GetCounters("fade"), Is.EqualTo(left + 1), "Not in the upkeep of somebody else.");
                game.Main(0);
                Assert.That((beast.Zone, beast.GetCounters("fade")), Is.EqualTo((ZoneType.Battlefield, left)));
            }
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Main(0);
            Assert.That(beast.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ParallaxWaveReturnsWhatItHasExiled()
        {
            var game = Start();
            var wave = Enter(game, 0, Real("Parallax Wave"), "WWCC");
            var (mine, stolen, token) = (game.Put(0, Bear), game.Put(2, Named("Stolen", 1, 1)), Create(game, 1));
            game.Resolve(0, TestCards.Sorcery("Gain control of target creature."), "G", On(stolen));
            foreach (var card in new[] { mine, stolen, token })
            {
                game.Use(0, wave, "Remove a fade counter", On(card));
                game.ResolveStack();
            }
            Assert.That((mine.Zone, stolen.Zone, wave.GetCounters("fade")), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, 2)));
            Destroy(game, wave);
            game.ResolveStack();
            Assert.That((mine.ControllerId, stolen.ControllerId, mine.Zone, stolen.Zone), Is.EqualTo((0, 2, ZoneType.Battlefield, ZoneType.Battlefield)), "Each player returns the cards that they own.");
            Assert.That(game.Player(1).Battlefield, Is.Empty, "A token does not come back.");
        }

        [Test]
        public void WhatParallaxWaveExilesTooLateStaysInExile()
        {
            // The enchantment leaves while its first ability is still on the stack, so that its last one resolves before.
            var game = Start();
            var wave = Enter(game, 0, Real("Parallax Wave"), "WWCC");
            var victim = game.Put(1, Bear);
            game.Use(0, wave, "Remove a fade counter", On(victim));
            Destroy(game, wave);
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.ResolveStack();
            Assert.That(victim.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void ParallaxNexusReturnsCardsToTheirOwnersHands()
        {
            // "The target opponent chooses which card to exile."
            var game = Start();
            var nexus = Enter(game, 0, Real("Parallax Nexus"), "BCC");
            var card = game.Put(1, Named("Chosen", 1, 1), ZoneType.Hand);
            game.Use(0, nexus, "Remove a fade counter", At(1));
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            game.Say("Chosen");
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Exile));
            Destroy(game, nexus);
            game.ResolveStack();
            Assert.That(card.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void EachSaprolingKnowsItsBurst()
        {
            // "Each token knows which Saproling Burst it came from."
            var game = Start();
            var first = Enter(game, 0, Real("Saproling Burst"), "GCCCC");
            var second = Enter(game, 0, Real("Saproling Burst"), "GCCCC");
            game.Use(0, first, "Remove a fade counter");
            game.ResolveStack();
            game.Use(0, second, "Remove a fade counter");
            game.ResolveStack();
            game.Use(0, second, "Remove a fade counter");
            game.ResolveStack();
            Assert.That(game.Named(0, "Saproling").Select(c => c.Power), Is.EqualTo(new[] { 6, 5, 5 }));
            game.Resolve(0, TestCards.Sorcery("Destroy all creatures you control with power 6."), "G");
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(2));
            // Without their Burst they are 0/0, so nothing is left for the ability that would destroy them.
            Destroy(game, second);
            Assert.That(game.Named(0, "Saproling").Count, Is.EqualTo(0));
            game.ResolveStack();
            Assert.That((first.Zone, first.GetCounters("fade")), Is.EqualTo((ZoneType.Battlefield, 6)));
        }

        [Test]
        public void ParallaxTideGivesTheLandsBack()
        {
            var game = Start();
            var tide = Enter(game, 0, Real("Parallax Tide"), "UUCC");
            var (mine, theirs) = (game.Put(0, Forest), game.Put(1, Forest));
            foreach (var land in new[] { mine, theirs })
            {
                game.Use(0, tide, "Remove a fade counter", On(land));
                game.ResolveStack();
                Assert.That(land.Zone, Is.EqualTo(ZoneType.Exile));
            }
            Destroy(game, tide);
            game.ResolveStack();
            Assert.That((mine.Zone, mine.ControllerId, theirs.Zone, theirs.ControllerId), Is.EqualTo((ZoneType.Battlefield, 0, ZoneType.Battlefield, 1)));
        }

        [Test]
        public void TidewalkerIsAsLargeAsItsTimeCounters()
        {
            // "If you don't control any Islands when Tidewalker enters ... it will be 0/0 and will be put into its owner's graveyard unless something is
            // boosting its toughness."
            var game = Start(2);
            Assert.That(game.Resolve(0, Real("Tidewalker"), "UCC").Zone, Is.EqualTo(ZoneType.Graveyard));
            for (var i = 0; i < 2; i++) game.Put(0, MockDecks.BasicLand('U'));
            var walker = game.Resolve(0, Real("Tidewalker"), "UCC");
            Assert.That((walker.Power, walker.Toughness, walker.GetCounters("time")), Is.EqualTo((2, 2, 2)));
            game.Put(0, TestCards.Enchantment("Whenever you sacrifice a permanent, you gain 1 life."));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Main(0);
            Assert.That((walker.Power, walker.Toughness), Is.EqualTo((1, 1)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            ResolveOne(game);
            // "when the last time counter is removed, it will be put into the graveyard as a state-based action for having 0 toughness before it can be
            // sacrificed as the result of vanishing."
            Assert.That(walker.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(Life(game, 0), Is.EqualTo(40), "It was not sacrificed.");
        }

        [Test]
        public void MwonvuliOozeGrowsWithItsUpkeep()
        {
            var game = Start(2);
            var ooze = game.Resolve(0, Real("Mwonvuli Ooze"), "G");
            Assert.That((ooze.Power, ooze.Toughness), Is.EqualTo((1, 1)));
            for (var age = 1; age <= 2; age++)
            {
                game.AdvanceTo(TurnStep.PrecombatMain, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
                game.GiveMana(0, new string('C', 2 * age));
                // "Its power/toughness changes when the cumulative upkeep resolves, not when it triggers."
                Assert.That(ooze.Power, Is.EqualTo(2 * age - 1));
                ResolveOne(game);
                Assert.That(ooze.Power, Is.EqualTo(2 * age + 1));
                game.Choose(ChoiceType.Payment, "Pay", 0);
                Assert.That((ooze.Zone, ooze.Power, ooze.Toughness), Is.EqualTo((ZoneType.Battlefield, 2 * age + 1, 2 * age + 1)));
            }
        }

        [Test]
        public void EachOozeCountsTheSlimeOfItsGutterGrime()
        {
            // "If you control more than one Gutter Grime, each Ooze token remembers which one created it."
            var game = Start();
            var grimes = new[] { game.Put(0, Real("Gutter Grime")), game.Put(0, Real("Gutter Grime")) };
            Destroy(game, game.Put(0, Bear));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That(game.Named(0, "Ooze").Select(c => c.Power), Is.EqualTo(new[] { 1, 1 }));
            Effects(game).AddCounters(grimes[1].InstanceId, "slime", 3);
            Assert.That(game.Named(0, "Ooze").Select(c => c.Power).OrderBy(n => n), Is.EqualTo(new[] { 1, 4 }));
            // "If Gutter Grime leaves the battlefield, the power and toughness of each Ooze token it created will become 0."
            Destroy(game, grimes[1]);
            Assert.That(game.Named(0, "Ooze").Select(c => c.Toughness), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void ACopyOfAnOozeCountsTheSameSlime()
        {
            // 201.5a: "A copy of that token would also have an ability that referred only to the Gutter Grime that created the original token."
            var game = Start(2);
            var grimes = new[] { game.Put(0, Real("Gutter Grime")), game.Put(0, Real("Gutter Grime")) };
            Destroy(game, game.Put(0, Bear));
            while (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Effects(game).AddCounters(grimes[1].InstanceId, "slime", 3);
            var large = game.Named(0, "Ooze").Single(o => o.Power == 4);
            game.Resolve(0, TestCards.Instant("Create a token that's a copy of target creature you control."), "G", On(large));
            game.Cast(0, MockDecks.Creature("Clone", "{3}{U}", "Shapeshifter", 0, 0, "You may have this creature enter as a copy of any creature on the battlefield."), "CCCU");
            game.PassAround();
            game.Choose(0);
            Assert.That(game.Named(0, "Ooze").Select(c => c.Power).OrderBy(n => n), Is.EqualTo(new[] { 1, 4, 4, 4 }));
            Destroy(game, grimes[1]);
            Assert.That(game.Named(0, "Ooze").Select(c => c.Power), Is.EqualTo(new[] { 1 }), "No other Gutter Grime takes its place.");
        }

        [Test]
        public void EachArcheryTrainingCountsItsOwnArrows()
        {
            // "If there is more than one Archery Training on a creature, each granted ability counts the counters on the Archery Training that granted that
            // ability." "You do not remove counters when using the ability."
            var game = Start(2);
            var archer = game.Put(0, Bear);
            var auras = new[] { game.Resolve(0, Real("Archery Training"), "W", On(archer)), game.Resolve(0, Real("Archery Training"), "W", On(archer)) };
            Effects(game).AddCounters(auras[0].InstanceId, "arrow", 1);
            Effects(game).AddCounters(auras[1].InstanceId, "arrow", 4);
            var giant = PutReady(game, 1, Named("Giant", 5, 9));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Fight(giant, GameTarget.Player(0));
            PassTo(game, 0);
            foreach (var (index, damage) in new[] { (1, 4), (0, 5) })
            {
                game.Submit(new ActivateAbility(0, archer.InstanceId, index, new[] { On(giant) }));
                game.ResolveStack();
                Assert.That(giant.DamageMarked, Is.EqualTo(damage));
                Effects(game).SetTapped(archer.InstanceId, false);
                PassTo(game, 0);
            }
            Assert.That(auras.Select(a => a.GetCounters("arrow")), Is.EqualTo(new[] { 1, 4 }));
        }

        [Test]
        public void RustingGolemShrinks()
        {
            var game = Start(2);
            var golem = Enter(game, 0, Real("Rusting Golem"), "CCCC");
            Assert.That((golem.Power, golem.Toughness), Is.EqualTo((5, 5)));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Main(0);
            Assert.That((golem.Power, golem.Toughness), Is.EqualTo((4, 4)));
        }

        [Test]
        public void BottledCloisterKeepsAHandAwayFromOpponents()
        {
            // "only the cards you own go into your hand, so if you somehow gain control of the Cloister, your opponent's cards won't go to your hand."
            var game = Start(2);
            var cloister = game.Put(0, Real("Bottled Cloister"));
            var card = game.Put(0, Bear, ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((game.Player(0).Hand.Count, card.Zone, card.IsHidden), Is.EqualTo((0, ZoneType.Exile, true)));
            game.Main(0);
            Assert.That((card.Zone, game.Player(0).Hand.Count(c => c == card), cloister.Zone), Is.EqualTo((ZoneType.Hand, 1, ZoneType.Battlefield)));
        }

        private static CardInstance Create(TestGame game, int player)
        {
            Effects(game).CreateTokens(player, Named("Token", 1, 1), 1, false);
            return Only(game, player, "Token");
        }

        // ---------------------------------------------------------------- Outlast (702.107)

        [Test]
        public void OutlastTakesATurnAndACounterGivesFlying()
        {
            // "The cost to activate a creature's outlast ability includes the tap symbol ({T}). A creature's outlast ability can't be activated unless
            // that creature has been under your control continuously since the beginning of your turn."
            var game = Start();
            var falcon = game.Put(0, Real("Abzan Falconer"));
            falcon.SummoningSickness = true;
            game.GiveMana(0, "W");
            Assert.That(CanDo(game, new ActivateAbility(0, falcon.InstanceId, 0)), Is.False);
            falcon.SummoningSickness = false;
            game.Cast(0, TestCards.Instant("You gain 1 life."), "G");
            Assert.That(CanDo(game, new ActivateAbility(0, falcon.InstanceId, 0)), Is.False, "Only as a sorcery.");
            game.ResolveStack();
            game.Use(0, falcon, "Outlast");
            Assert.That(falcon.IsTapped, Is.True);
            game.ResolveStack();
            Assert.That((falcon.Power, falcon.Toughness, falcon.HasKeyword(Keyword.Flying)), Is.EqualTo((3, 4, true)));
        }

        // ---------------------------------------------------------------- Increment (702.191)

        [Test]
        public void OnlyACreatureHasAnIncrement()
        {
            // "An increment ability will only trigger if the permanent it's on is a creature."
            var game = Start();
            var thing = game.Put(0, TestCards.Enchantment("Increment"));
            game.Cast(0, Bear, "GG");
            Assert.That((game.State.Stack.Count, Counters(thing)), Is.EqualTo((1, 0)));
        }

        [Test]
        public void EachIncrementTriggers()
        {
            // 702.191b: "If a creature has multiple instances of increment, each one triggers separately."
            var game = Start();
            var frog = game.Put(0, Named("Frog", 1, 1, "Increment\nIncrement"));
            game.Cast(0, Named("Large", 1, 1, cost: "{2}{G}"), "GCC");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            game.ResolveStack();
            Assert.That(Counters(frog), Is.EqualTo(2));
        }

        [Test]
        public void IncrementDoesNotNeedTheSpell()
        {
            // "The increment ability resolves before the spell that caused it to trigger. It resolves even if that spell is countered"
            var game = Start();
            var frog = game.Put(0, Named("Frog", 1, 1, "Increment"));
            var spell = game.Cast(0, Named("Large", 1, 1, cost: "{2}{G}"), "GCC");
            PassTo(game, 1);
            game.Cast(1, TestCards.Counterspell, "UU", On(spell));
            ResolveOne(game);
            Assert.That((spell.Zone, Counters(frog)), Is.EqualTo((ZoneType.Graveyard, 0)));
            game.ResolveStack();
            Assert.That(Counters(frog), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Storied (702.195)

        [Test]
        public void AStoryBeginsBeforeTheLegendRule()
        {
            // "If your third legendary, Saga, or artifact permanent enters the battlefield and then one of those permanents leaves the battlefield
            // immediately afterwards (most likely due to the 'legend rule' ...), you get an enduring story before it leaves the battlefield."
            var game = Start();
            game.Put(0, Real("Thorin Oakenshield"));
            var relic = game.Put(0, Artifact("Relic"));
            game.Notice();
            Assert.That(game.Player(0).HasEnduringStory, Is.False);
            Enter(game, 0, Real("Thorin Oakenshield"), "RW");
            while (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((game.Named(0, "Thorin Oakenshield").Count, game.Player(0).HasEnduringStory), Is.EqualTo((1, true)));
            Assert.That(relic.Effective.Keywords.Any(k => k.StartsWith("Ward")), Is.True);
        }

        [Test]
        public void ALegendaryArtifactCountsOnceForAStory()
        {
            // "A single permanent can only count once toward the three legendary, Saga, and/or artifact permanents needed to get an enduring story, even if
            // it has more than one of those qualities."
            var game = Start();
            game.Put(0, Real("Thorin Oakenshield"));
            game.Put(0, MockDecks.Card("Crown", "{1}", "Legendary Artifact", ""));
            game.Notice();
            Assert.That(game.Player(0).HasEnduringStory, Is.False);
            game.Put(0, MockDecks.Card("Hall", "", "Legendary Land", "{T}: Add {C}."));
            game.Notice();
            Assert.That(game.Player(0).HasEnduringStory, Is.True, "Lands are permanents, too.");
        }

        // ---------------------------------------------------------------- Harness and ∞ (701.64, 702.186)

        [Test]
        public void ACopyOfAHarnessedStoneIsNotHarnessed()
        {
            // "Being harnessed isn't copiable. If something else becomes a copy of The Soul Stone, it must be harnessed separately."
            var game = Start();
            var stone = PutReady(game, 0, Real("The Mind Stone"));
            game.GiveMana(0, "WCCCCC");
            game.Use(0, stone, "Harness");
            game.ResolveStack();
            var steel = Enter(game, 0, Real("Sculpting Steel"), "CCC");
            while (game.State.PendingChoice?.Type != null && !game.Options.Any(o => o.StartsWith("Keep"))) game.Say(game.Options.First(o => o.Contains("Mind Stone") || o == "Yes"));
            game.Say(game.Options.First(o => o.StartsWith("Keep")));
            Assert.That(steel.Zone == ZoneType.Battlefield ^ stone.Zone == ZoneType.Battlefield, Is.True, "The legend rule leaves one of them.");
            var left = steel.Zone == ZoneType.Battlefield ? steel : stone;
            game.Put(0, Bear);
            game.AdvanceTo(TurnStep.EndStep);
            Assert.That(game.State.Stack.Count + (game.State.PendingChoice == null ? 0 : 1) > 0, Is.EqualTo(left == stone));
        }

        // ---------------------------------------------------------------- Enchant (702.5)

        [Test]
        public void AnAuraFallsOffWhatItCanNoLongerEnchant()
        {
            // 702.5a: "The enchant ability restricts what an Aura spell can target and what an Aura can enchant."
            var game = Start();
            var (forest, island) = (game.Put(0, Forest), game.Put(0, MockDecks.BasicLand('U')));
            var sprawl = game.Put(0, Real("Utopia Sprawl"), ZoneType.Hand);
            game.GiveMana(0, "G");
            Assert.That((CanDo(game, new CastSpell(0, sprawl.InstanceId, targets: new[] { On(forest) })), CanDo(game, new CastSpell(0, sprawl.InstanceId, targets: new[] { On(island) }))), Is.EqualTo((true, false)));
            game.Submit(new CastSpell(0, sprawl.InstanceId, targets: new[] { On(forest) }));
            game.ResolveStack("Blue");
            Assert.That((sprawl.Zone, sprawl.AttachedToId), Is.EqualTo((ZoneType.Battlefield, (int?)forest.InstanceId)));
            game.Resolve(0, Real("Spreading Seas"), "UU", On(forest));
            Assert.That((forest.Effective.HasType("Forest"), sprawl.Zone), Is.EqualTo((false, ZoneType.Graveyard)));
        }

        [Test]
        public void AnAuraForYourOwnCreatureFallsOffWhenSomebodyTakesIt()
        {
            // 704.5m: "If an Aura is attached to an illegal object or player, or is not attached to an object or player, that Aura is put into its owner's
            // graveyard."
            var game = Start();
            var bear = game.Put(0, Bear);
            var pain = game.Put(0, Real("Pain for All"));
            Effects(game).Attach(pain.InstanceId, bear.InstanceId);
            game.Notice();
            Assert.That(pain.Zone, Is.EqualTo(ZoneType.Battlefield));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, TestCards.Sorcery("Gain control of target creature."), "G", On(bear));
            Assert.That((bear.ControllerId, pain.Zone), Is.EqualTo((1, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Haste and defender (702.10, 702.3)

        [Test]
        public void HasteLetsANewCreatureAttackAndUseItsTapSymbol()
        {
            // 702.10b and 702.10c
            var game = Start();
            var bridge = PutReady(game, 0, Real("Crashing Drawbridge"));
            var elf = Enter(game, 0, Named("Elf", 1, 1, "{T}: You gain 1 life."), "G");
            Assert.That(CanDo(game, new ActivateAbility(0, elf.InstanceId, 0)), Is.False);
            game.Use(0, bridge, "haste");
            game.ResolveStack();
            Assert.That(CanDo(game, new ActivateAbility(0, elf.InstanceId, 0)), Is.True);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That((CanDo(game, new DeclareAttackers(0, new AttackDeclaration(elf.InstanceId, At(1)))), CanDo(game, new DeclareAttackers(0, new AttackDeclaration(bridge.InstanceId, At(1))))), Is.EqualTo((true, false)));
        }

        [Test]
        public void DefendersAttackWithArcades()
        {
            // 702.3b: "A creature with defender can't attack."
            var game = Start();
            var wall = PutReady(game, 0, Real("Wall of Omens"));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(CanDo(game, new DeclareAttackers(0, new AttackDeclaration(wall.InstanceId, At(1)))), Is.False);
            game = Start();
            game.Put(0, Real("Arcades, the Strategist"));
            wall = PutReady(game, 0, Real("Wall of Omens"));
            game.Attack((wall, At(1)));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
        }
    }
}

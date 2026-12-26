using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    // What spells and abilities tell players to do (701).
    public sealed partial class KeywordTests
    {
        /// <summary>An instant that everybody can cast for {G}.</summary>
        private static CardDefinition Do(string text) => TestCards.Instant(text);

        private static int Life(TestGame game, int player) => game.Player(player).Life;

        // ---------------------------------------------------------------- Double and triple (701.10, 701.11)

        [Test]
        public void TwoGrowthsMakeABearAnEightEight()
        {
            // "if you control two copies of Unnatural Growth, a 2/2 Bear Cub becomes a 4/4 creature when the first ability resolves and then becomes an
            // 8/8 creature when the second one resolves."
            var game = Start();
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 2; i++) game.Put(0, Real("Unnatural Growth"));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            while (game.State.PendingChoice != null) game.Choose(0);
            ResolveOne(game);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((4, 4)));
            ResolveOne(game);
            Assert.That((bear.Power, bear.Toughness), Is.EqualTo((8, 8)));
        }

        [TestCase("Meteor Strikes", "GCC", -4, 10)]
        [TestCase("Final Heaven", "GGCCCCCC", -6, 15)]
        public void ANegativePowerGetsMoreNegative(string mode, string mana, int power, int toughness)
        {
            // 701.10c: "If a creature's power is less than 0 when it's doubled, doubling that creature's power instead means that the creature gets -X/-0,
            // where X is the difference between 0 and its power."
            var game = Start();
            var thing = game.Put(0, Named("Thing", 1, 5));
            game.Resolve(0, Do("Target creature gets -3/-0 until end of turn."), "G", On(thing));
            var limit = game.Put(0, Real("Tifa's Limit Break"), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, limit.InstanceId, targets: new[] { On(thing) }, modes: new[] { mode == "Final Heaven" ? 2 : 1 }));
            game.ResolveStack();
            Assert.That((thing.Power, thing.Toughness), Is.EqualTo((power, toughness)));
            // 701.10a: It "doesn't set those characteristics to a specific value", so later changes count only once.
            Effects(game).AddCounters(thing.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That((thing.Power, thing.Toughness), Is.EqualTo((power + 1, toughness + 1)));
        }

        [Test]
        public void DoublingALifeTotalGainsOrLosesLife()
        {
            // "Beacon of Immortality's effect counts as life gain (or life loss, if the life total was negative) for effects that trigger on or replace life
            // gain (or life loss). If you double a negative life total, you do the real math. A life total of -10 becomes -20."
            var game = Start();
            var cub = game.Put(0, Named("Cub", 1, 1, "Whenever you gain life, put a +1/+1 counter on this creature."));
            var beacon = game.Resolve(0, Real("Beacon of Immortality"), "WCCCCC", At(0));
            game.ResolveStack();
            Assert.That((Life(game, 0), Counters(cub), beacon.Zone), Is.EqualTo((80, 1, ZoneType.Library)));
            game.Put(0, Real("Platinum Angel"));
            Effects(game).ChangeLife(0, -90);
            game.Notice();
            game.Resolve(0, Real("Beacon of Immortality"), "WCCCCC", At(0));
            Assert.That((Life(game, 0), Counters(cub)), Is.EqualTo((-20, 1)));
        }

        [Test]
        public void VorelDoublesEachKindOfCounter()
        {
            // "if a creature has three +1/+1 counters and a divinity counter on it before the ability resolves, it will have six +1/+1 counters and two
            // divinity counters on it after the ability resolves."
            var game = Start();
            var vorel = PutReady(game, 0, Real("Vorel of the Hull Clade"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 3);
            Effects(game).AddCounters(bear.InstanceId, "divinity", 1);
            game.GiveMana(0, "GU");
            game.Use(0, vorel, "Double", On(bear));
            game.ResolveStack();
            Assert.That((Counters(bear), bear.GetCounters("divinity")), Is.EqualTo((6, 2)));
        }

        // ---------------------------------------------------------------- Investigate (701.16)

        [Test]
        public void InvestigatingMakesAClueThatDrawsACard()
        {
            // 701.16a: "'Investigate' means 'Create a Clue token.'"
            var game = Start();
            var tracker = game.Put(0, Real("Tireless Tracker"));
            var land = game.Put(0, Forest, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            game.ResolveStack();
            var clue = Only(game, 0, "Clue");
            Assert.That((clue.Effective.HasType("Artifact"), clue.Effective.HasType("Clue"), clue.IsToken, clue.Effective.Colors.Any(c => c != ManaType.C)), Is.EqualTo((true, true, true, false)));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "CC");
            game.Use(0, clue, "Draw a card");
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count - hand, Counters(tracker)), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- Tap and untap (701.26)

        [Test]
        public void OnlyWhatIsUntappedBecomesTapped()
        {
            // 701.26a: "Only untapped permanents can be tapped."
            var game = Start();
            var emmara = game.Put(0, Real("Emmara, Soul of the Accord"));
            for (var i = 0; i < 2; i++) game.Resolve(0, Do("Tap target creature."), "G", On(emmara));
            game.ResolveStack();
            Assert.That((emmara.IsTapped, game.Named(0, "Soldier").Count), Is.EqualTo((true, 1)));
            // 701.26b: "Only tapped permanents can be untapped."
            game.Put(1, Real("Mesmeric Orb"));
            var library = game.Player(0).Library.Count;
            for (var i = 0; i < 2; i++) game.Resolve(0, Do("Untap target creature."), "G", On(emmara));
            game.ResolveStack();
            Assert.That(library - game.Player(0).Library.Count, Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Convert (701.28)

        [Test]
        public void ConvertingCountsAsTransforming()
        {
            // "Any triggered ability of another card that triggers whenever a permanent transforms will also trigger whenever a permanent converts. Similarly,
            // an ability of another card that instructs you to 'transform' one of these cards will cause you to convert it"
            var game = Start();
            game.Put(0, TestCards.Enchantment("Whenever a permanent you control transforms, you gain 3 life."));
            var slicer = game.Put(0, RealTwoFacedCards.Real("Slicer, Hired Muscle"));
            Effects(game).AddCounters(slicer.InstanceId, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Do("Transform target artifact."), "G", On(slicer));
            game.ResolveStack();
            Assert.That((slicer.Name, Life(game, 0)), Is.EqualTo(("Slicer, High-Speed Antagonist", 43)));
            // "any counters on the permanent will remain on that permanent after it converts", and "The mana value of a converted permanent on the battlefield
            // is equal to the mana value of the card's front face"
            Assert.That((Counters(slicer), slicer.Power, slicer.ManaValue), Is.EqualTo((1, 4, 5)));
            game.Resolve(0, Do("Convert target artifact."), "G", On(slicer));
            game.ResolveStack();
            Assert.That((slicer.Name, Life(game, 0)), Is.EqualTo(("Slicer, Hired Muscle", 46)));
        }

        [Test]
        public void ConvertingSomethingWithOneFaceDoesNothing()
        {
            // 701.28d: "If a spell or ability instructs a player to convert a permanent that isn't represented by a double-faced token or a double-faced card,
            // nothing happens."
            var game = Start();
            game.Put(0, TestCards.Enchantment("Whenever a permanent you control transforms, you gain 3 life."));
            var relic = game.Put(0, Artifact("Relic"));
            game.Resolve(0, Do("Convert target artifact."), "G", On(relic));
            game.ResolveStack();
            Assert.That((relic.Name, Life(game, 0)), Is.EqualTo(("Relic", 40)));
        }

        // ---------------------------------------------------------------- Support (701.41)

        [Test]
        public void ASpellSupportsAnyCreatures()
        {
            // "You can't put more than one +1/+1 counter on any one target using the support action. Support can target a creature you don't control."
            var game = Start();
            var (mine, other) = (game.Put(0, Bear), game.Put(1, Bear));
            var spell = game.Put(0, Real("Lead by Example"), ZoneType.Hand);
            game.GiveMana(0, "GC");
            Assert.That(CanDo(game, new CastSpell(0, spell.InstanceId, targets: new[] { On(mine), On(mine) })), Is.False);
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(mine), On(other) }));
            game.ResolveStack();
            Assert.That((Counters(mine), Counters(other)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void APermanentSupportsOthers()
        {
            // 701.41a: "'Support N' on a permanent means 'Put a +1/+1 counter on each of up to N other target creatures.'"
            var game = Start();
            var bear = game.Put(0, Bear);
            var patron = Enter(game, 0, Real("Generous Patron"), "GCC");
            Assert.That(game.State.PendingChoice.Options.Any(o => o.CardId == patron.InstanceId), Is.False);
            game.Say("Bear");
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That((Counters(bear), Counters(patron)), Is.EqualTo((1, 0)));
        }

        // ---------------------------------------------------------------- Adapt (701.46)

        [Test]
        public void ACreatureAdaptsAgainWithoutItsCounters()
        {
            // "You can always activate an ability that will cause a creature to adapt. As that ability resolves, if the creature has a +1/+1 counter on it for
            // any reason, you simply won't put any +1/+1 counters on it. If a creature somehow loses all of its +1/+1 counters, it can adapt again"
            var game = Start();
            var druid = game.Put(0, Real("Incubation Druid"));
            void Adapt()
            {
                game.GiveMana(0, "GGCCC");
                game.Use(0, druid, "Adapt");
                game.ResolveStack();
            }
            Adapt();
            Assert.That(Counters(druid), Is.EqualTo(3));
            Adapt();
            Assert.That(Counters(druid), Is.EqualTo(3));
            Effects(game).AddCounters(druid.InstanceId, CounterType.MinusOneMinusOne, 3);
            game.Notice();
            Assert.That((druid.Zone, Counters(druid)), Is.EqualTo((ZoneType.Battlefield, 0)));
            Adapt();
            Assert.That(Counters(druid), Is.EqualTo(3));
        }

        // ---------------------------------------------------------------- Amass (701.47)

        [Test]
        public void AnArmyCanBeOfOrcsAndZombies()
        {
            // "By combining cards with amass Orcs and amass Zombies, you can end up with an Orc Zombie Army."
            var game = Start();
            game.Put(0, Real("Mentor of the Meek"));
            game.Resolve(0, Do("Amass Orcs 3."), "G");
            // "Any abilities that trigger when a creature with a certain power enters the battlefield, such as that of Mentor of the Meek, will see the token
            // enter as a 0/0 creature before it gets +1/+1 counters."
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            game.Resolve(0, Do("Amass Zombies 1."), "G");
            game.ResolveStack();
            var army = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Counters(army), army.Power, army.Effective.HasType("Orc"), army.Effective.HasType("Zombie"), army.Effective.HasType("Army")), Is.EqualTo((4, 4, true, true, true)));
            Assert.That(string.Join("", army.Effective.Colors), Is.EqualTo("B"));
        }

        [Test]
        public void SomebodyWithTwoArmiesChoosesOne()
        {
            // "In the rare case that you control multiple Army creatures (perhaps because you played a creature with changeling) while you amass Orcs, you choose
            // which of your Army creatures to put the +1/+1 counters on."
            var game = Start();
            var automaton = game.Put(0, Real("Universal Automaton"));
            game.Resolve(0, Do("Amass Orcs 1."), "G");
            Assert.That((Counters(automaton), game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((1, 0)), "It is an Army already, so there is no token.");
            var second = game.Put(0, Real("Universal Automaton"));
            game.Cast(0, Do("Amass Orcs 1."), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice.Options.Count, Is.EqualTo(2));
            game.Choose(game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == second.InstanceId));
            Assert.That((Counters(automaton), Counters(second)), Is.EqualTo((1, 1)));
        }

        [Test]
        public void AnArmyWithoutCountersDies()
        {
            var game = Start();
            game.Put(1, Real("Solemnity"));
            game.Put(0, TestCards.Enchantment("Whenever a creature you control dies, you gain 1 life."));
            game.Resolve(0, Do("Amass Orcs 2."), "G");
            game.ResolveStack();
            Assert.That((game.Player(0).Battlefield.Any(c => c.IsToken), Life(game, 0)), Is.EqualTo((false, 41)));
        }

        // ---------------------------------------------------------------- Learn (701.48)

        [TestCase(true)]
        [TestCase(false)]
        public void LearningMayDiscardACardToDrawOne(bool discards)
        {
            // "If instructed to learn, you may do nothing. Discarding a card and putting a Lesson card into your hand are both optional."
            var game = Start();
            var bat = game.Put(0, Real("Eyetwitch"));
            var card = game.Put(0, Named("Spare", 1, 1), ZoneType.Hand);
            var (hand, library) = (game.Player(0).Hand.Count, game.Player(0).Library.Count);
            Destroy(game, bat);
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            if (discards) game.Say("Discard a card", "Spare");
            else game.Choose(game.Options.Count - 1);
            while (game.State.PendingChoice != null) game.Choose(game.Options.Count - 1);
            Assert.That((card.Zone, game.Player(0).Hand.Count - hand, library - game.Player(0).Library.Count), Is.EqualTo(discards ? (ZoneType.Graveyard, 0, 1) : (ZoneType.Hand, 0, 0)));
        }

        // ---------------------------------------------------------------- Connive (701.50)

        [TestCase("Forest", 0)]
        [TestCase("Spare", 1)]
        public void ConnivingWithANonlandCardGivesACounter(string discarded, int counters)
        {
            // 701.50a: "that permanent's controller draws a card, then discards a card. If a nonland card is discarded this way, that player puts a +1/+1
            // counter on the conniving permanent."
            var game = Start();
            var shredder = game.Put(0, Real("Ledger Shredder"));
            game.Put(0, Forest, ZoneType.Hand);
            game.Put(0, Named("Spare", 1, 1), ZoneType.Hand);
            // "Whenever a player casts their second spell each turn": also an opponent.
            game.Resolve(0, Do("You gain 1 life."), "G");
            PassTo(game, 1);
            game.Cast(1, Do("You gain 1 life."), "G");
            PassTo(game, 1);
            game.Cast(1, Do("You gain 1 life."), "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            var hand = game.Player(0).Hand.Count;
            ResolveOne(game);
            game.Say(discarded);
            Assert.That((game.Player(0).Hand.Count - hand, Counters(shredder)), Is.EqualTo((0, counters)));
        }

        [Test]
        public void ACreatureThatIsGoneStillConnives()
        {
            // "If a resolving spell or ability instructs a specific creature to connive but that creature has left the battlefield, the creature still connives.
            // If you discard a nonland card this way, you won't put a +1/+1 counter on anything. Abilities that trigger 'when [that creature] connives' will
            // trigger."
            var game = Start();
            var monger = game.Put(0, Real("Iron Monger, Sadistic Tycoon"));
            var bear = game.Put(0, Named("Schemer", 2, 2, "{0}: This creature connives."));
            game.Put(0, Named("Spare", 1, 1), ZoneType.Hand);
            game.Use(0, bear, "connives");
            Destroy(game, bear);
            var library = game.Player(0).Library.Count;
            game.PassAround();
            game.Say("Spare");
            Assert.That((library - game.Player(0).Library.Count, bear.Zone, Counters(bear)), Is.EqualTo((1, ZoneType.Graveyard, 0)));
            game.ResolveStack();
            Assert.That(Counters(monger), Is.EqualTo(1));
        }

        [Test]
        public void ConniveXDrawsAndDiscardsThatMany()
        {
            // "If a creature connives X, its controller will draw X cards, discard X cards, then put a number of +1/+1 counters on the conniving permanent equal
            // to the number of nonland cards discarded this way."
            var game = Start();
            var vault = game.Put(0, Real("Spymaster's Vault"));
            var bear = game.Put(0, Bear);
            for (var i = 0; i < 3; i++) game.Put(0, i == 0 ? Forest : Named("Spare " + i, 1, 1), ZoneType.Hand);
            Destroy(game, game.Put(1, Bear), game.Put(1, Bear), game.Put(2, Bear));
            var library = game.Player(0).Library.Count;
            game.GiveMana(0, "B");
            game.Use(0, vault, "connives", On(bear));
            game.PassAround();
            game.Say("Forest", "Spare 1", "Spare 2");
            Assert.That((library - game.Player(0).Library.Count, Counters(bear)), Is.EqualTo((3, 2)));
        }

        [Test]
        public void SeveralCreaturesConniveOneAfterTheOther()
        {
            // 701.50c: "the first player in APNAP order who controls ... one or more of those permanents chooses one of them and it connives. Then this process is
            // repeated for each remaining instruction to connive."
            var game = Start();
            var (first, second) = (game.Put(0, Named("First", 2, 2)), game.Put(0, Named("Second", 2, 2)));
            var other = game.Put(1, Named("Other", 2, 2));
            game.Put(0, Forest, ZoneType.Hand);
            game.Put(0, Named("Spare", 1, 1), ZoneType.Hand);
            game.Cast(0, Do("Up to three target creatures connive."), "G", On(other), On(first), On(second));
            game.PassAround();
            game.Say("Second", "Discard Forest", "Discard Spare");
            Assert.That((game.State.PendingChoice.PlayerId, Counters(first), Counters(second), Counters(other)), Is.EqualTo((1, 1, 0, 0)));
        }

        [Test]
        public void ConniveZeroIsNoConniving()
        {
            // 701.50e: "If a permanent would connive 0, no connive event occurs. Abilities that trigger whenever a permanent connives won't trigger."
            var game = Start();
            var monger = game.Put(0, Real("Iron Monger, Sadistic Tycoon"));
            var vault = game.Put(0, Real("Spymaster's Vault"));
            game.GiveMana(0, "B");
            game.Use(0, vault, "connives", On(monger));
            game.ResolveStack();
            Assert.That((Counters(monger), game.State.Stack.Count), Is.EqualTo((0, 0)));
        }

        // ---------------------------------------------------------------- Discover (701.57)

        private static (CardInstance Hit, CardInstance[] Others) PrepareDiscovery(TestGame game, CardDefinition hit)
        {
            var others = new[] { game.PutOnTop(0, Named("Below", 1, 1)), null, null, null };
            var found = game.PutOnTop(0, hit);
            others[1] = game.PutOnTop(0, Named("Large", 6, 6, cost: "{5}{G}"));
            others[2] = game.PutOnTop(0, Forest);
            others[3] = game.PutOnTop(0, Forest);
            return (found, others);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ADiscoveredCardIsCastOrTaken(bool isCast)
        {
            // 701.57a: "Exile cards from the top of your library until you exile a nonland card with mana value N or less. You may cast that card without
            // paying its mana cost ... If you don't cast it, put that card into your hand. Put the remaining exiled cards on the bottom of your library"
            var game = Start();
            var (hit, others) = PrepareDiscovery(game, Named("Medium", 4, 4, cost: "{4}{G}"));
            Enter(game, 0, Real("Trumpeting Carnosaur"), "RRCCCC");
            game.PassAround();
            if (isCast) game.Say("Cast");
            else game.Choose(game.Options.Count - 1);
            game.ResolveStack();
            Assert.That(hit.Zone, Is.EqualTo(isCast ? ZoneType.Battlefield : ZoneType.Hand));
            var library = game.Player(0).Library.ToList();
            Assert.That(others.Select(c => c.Zone).Distinct(), Is.EqualTo(new[] { ZoneType.Library }));
            Assert.That(others.Skip(1).All(c => library.IndexOf(c) >= library.Count - 3) || others.Skip(1).All(c => library.IndexOf(c) < 3), Is.True, "They are all at the bottom.");
        }

        [Test]
        public void ADiscoveredCardThatCannotBeCastGoesToTheHand()
        {
            // "If you can't cast the discovered card (perhaps because there are no legal targets for the spell), you'll put it into your hand."
            var game = Start();
            var (hit, _) = PrepareDiscovery(game, MockDecks.Card("Naturalize", "{1}{G}", "Instant", "Destroy target enchantment."));
            game.Resolve(0, Do("Discover 5."), "G");
            Assert.That((game.State.PendingChoice == null, hit.Zone), Is.EqualTo((true, ZoneType.Hand)));
        }

        [Test]
        public void XIsZeroForADiscoveredCard()
        {
            // "If the discovered card has {X} in its mana cost, you must choose 0 as the value of X when casting it without paying its mana cost."
            var game = Start();
            var (hit, _) = PrepareDiscovery(game, MockDecks.Card("Growth", "{X}{G}", "Sorcery", "You gain X life. You gain 1 life."));
            game.Cast(0, Do("Discover 5."), "G");
            game.PassAround();
            game.Say("Cast");
            game.ResolveStack();
            Assert.That((hit.Zone, Life(game, 0)), Is.EqualTo((ZoneType.Graveyard, 41)));
        }

        // ---------------------------------------------------------------- Collect evidence (701.59)

        [Test]
        public void EvidenceNeedsEnoughManaValue()
        {
            // "If you can't exile enough cards to meet or exceed the required mana value, you can't choose to collect evidence at all."
            var game = Start();
            var researcher = PutReady(game, 0, Real("Forensic Researcher"));
            var target = game.Put(1, Bear);
            var (land, two) = (game.Put(0, Forest, ZoneType.Graveyard), game.Put(0, Bear, ZoneType.Graveyard));
            var action = new ActivateAbility(0, researcher.InstanceId, 1, new[] { On(target) });
            Assert.That(CanDo(game, action), Is.False);
            var six = game.Put(0, Named("Six", 6, 6, cost: "{5}{G}"), ZoneType.Graveyard);
            Assert.That(CanDo(game, action), Is.True);
            game.Use(0, researcher, "Collect evidence", On(target));
            // 701.59a: "exile any number of cards from your graveyard with total mana value N or greater", so one that is worth six will do.
            while (game.State.PendingChoice != null) game.Choose(System.Math.Max(0, game.State.PendingChoice.Options.ToList().FindIndex(o => o.CardId == six.InstanceId)));
            game.ResolveStack();
            Assert.That((six.Zone, two.Zone, land.Zone, target.IsTapped), Is.EqualTo((ZoneType.Exile, ZoneType.Graveyard, ZoneType.Graveyard, true)));
        }

        // ---------------------------------------------------------------- Blight (701.68)

        [Test]
        public void EachOpponentBlightsACreatureOfTheirOwn()
        {
            // "The creature you choose to put -1/-1 counters on doesn't have to have enough toughness to survive the process."
            var game = Start();
            game.Put(0, Real("High Perfect Morcant"));
            var (small, large) = (game.Put(1, Named("Small", 1, 1)), game.Put(1, Named("Large", 5, 5)));
            var only = game.Put(2, Bear);
            Enter(game, 0, Named("Elf", 1, 1, type: "Elf"), "G");
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1), "The others have no choice.");
            game.Say("Small");
            Assert.That((small.Zone, large.GetCounters(CounterType.MinusOneMinusOne), only.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Graveyard, 0, 1)));
        }

        [Test]
        public void NobodyMayBlightWithoutPuttingCounters()
        {
            // 701.68b: "If a player is given the choice to blight but is unable to put N -1/-1 counters on a creature they control ..., they can't choose to
            // blight."
            var game = Start(2);
            var scrounger = game.Put(0, Real("Scuzzback Scrounger"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Say("Yes");
            Assert.That((game.Named(0, "Treasure").Count, scrounger.Power), Is.EqualTo((1, 2)));
            game.Put(1, Real("Solemnity"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.PassAround();
            Assert.That((game.State.PendingChoice == null, game.Named(0, "Treasure").Count), Is.EqualTo((true, 1)));
        }

        // ---------------------------------------------------------------- Assemble (701.45)

        [Test]
        public void SteamfloggerBossHelpsOtherRiggers()
        {
            // 701.45 has no action for it: Contraptions are not part of these rules, so the last line of the only card that names them never does anything.
            var game = Start();
            var (boss, rigger, goblin) = (game.Put(0, Real("Steamflogger Boss")), game.Put(0, Named("Rigger", 1, 1, type: "Rigger")), game.Put(0, Named("Goblin", 1, 1, type: "Goblin")));
            game.Notice();
            Assert.That((boss.Power, rigger.Power, goblin.Power, rigger.HasKeyword(Keyword.Haste), boss.HasKeyword(Keyword.Haste)), Is.EqualTo((3, 2, 1, true, false)));
        }

        // ---------------------------------------------------------------- Heal (701.69)

        [Test]
        public void WolverineHealsAsHeIsHurtAgain()
        {
            // 701.69a: "To heal damage already dealt to a permanent, remove that marked damage from that permanent."
            var game = Start();
            var wolverine = game.Put(0, Real("Wolverine, Fierce Fighter"));
            for (var i = 0; i < 3; i++)
            {
                game.Resolve(0, Do("This spell deals 4 damage to target creature."), "G", On(wolverine));
                Assert.That((wolverine.Zone, wolverine.DamageMarked), Is.EqualTo((ZoneType.Battlefield, 4)));
            }
            game.Resolve(0, Do("Prevent all damage that would be dealt to target creature this turn."), "G", On(wolverine));
            game.Resolve(0, Do("This spell deals 1 damage to target creature."), "G", On(wolverine));
            Assert.That(wolverine.DamageMarked, Is.EqualTo(4), "Nothing is dealt, so nothing is healed.");
        }

        [Test]
        public void WolverineDoesNotHealWhatIsDealtAtTheSameTime()
        {
            var game = Start();
            var wolverine = game.Put(1, Real("Wolverine, Fierce Fighter"));
            game.Resolve(0, Do("This spell deals 4 damage to target creature."), "G", On(wolverine));
            var (first, second) = (PutReady(game, 0, Named("First", 3, 3)), PutReady(game, 0, Named("Second", 2, 2)));
            game.Resolve(0, Do("Each creature you control deals damage equal to its power to target creature."), "G", On(wolverine));
            Assert.That(wolverine.Zone, Is.EqualTo(ZoneType.Graveyard), "Three and two are dealt together.");
            Assert.That((first.Zone, second.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield)));
        }
    }
}

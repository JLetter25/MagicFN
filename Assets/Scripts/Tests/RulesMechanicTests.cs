using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RealCards;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// What players can have besides cards and life (the monarch, the city's blessing, energy, the Ring, speed), and keywords with
    /// rules of their own, mostly on cards with their official text.
    /// </summary>
    public sealed class RulesMechanicTests
    {
        private static readonly ZoneType Field = ZoneType.Battlefield;

        private static CardInstance CastAs(TestGame game, CardInstance card, string option, string mana, params GameTarget[] targets)
        {
            game.GiveMana(card.OwnerId, mana);
            game.Submit(new CastSpell(card.OwnerId, card.InstanceId, targets: targets, option: option));
            return card;
        }

        private static bool CanUse(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, card.OwnerId).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId);

        private static bool CanCast(TestGame game, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, card.OwnerId).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        // ---------------------------------------------------------------- The monarch

        [Test]
        public void TheMonarchDrawsACardInTheirEndStep()
        {
            var game = new TestGame().Main();
            Effects(game).BecomeMonarch(0);
            var before = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(before + 1));
            game.AdvanceTo(TurnStep.EndStep, 1);
            Assert.That(game.State.Stack, Is.Empty, "Only the monarch's own end step counts.");
        }

        [Test]
        public void CombatDamageToTheMonarchTakesTheCrown()
        {
            var game = new TestGame().Main();
            Effects(game).BecomeMonarch(1);
            var attacker = game.Put(0, Creature(2, 2));
            game.Fight(attacker, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.State.MonarchId, Is.EqualTo(0));
            Assert.That(game.Player(1).CommandZone.Any(c => c.Name == Designations.Monarch), Is.False);
            Assert.That(game.Player(0).CommandZone.Count(c => c.Name == Designations.Monarch), Is.EqualTo(1));
        }

        [Test]
        public void OtherDamageDoesNotTakeTheCrown()
        {
            var game = new TestGame().Main();
            Effects(game).BecomeMonarch(1);
            game.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
            Assert.That(game.State.MonarchId, Is.EqualTo(1));
        }

        [Test]
        public void TheActivePlayerIsTheMonarchWhenTheMonarchLeaves()
        {
            var game = new TestGame().Main();
            Effects(game).BecomeMonarch(2);
            game.Submit(new Concede(2));
            Assert.That(game.State.MonarchId, Is.EqualTo(0));
        }

        [Test]
        public void TheNextPlayerIsTheMonarchWhenTheActiveMonarchLeaves()
        {
            var game = new TestGame().Main();
            Effects(game).BecomeMonarch(0);
            game.Submit(new Concede(0));
            Assert.That(game.State.MonarchId, Is.EqualTo(1));
        }

        [Test]
        public void QueenMarchesaMakesAssassinsWhenAnOpponentIsTheMonarch()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Queen Marchesa"), "CRWB");
            game.ResolveStack();
            Assert.That(game.State.MonarchId, Is.EqualTo(0));
            game.Main(0);
            Assert.That(game.Named(0, "Assassin"), Is.Empty);
            Effects(game).BecomeMonarch(1);
            game.Main(0);
            Assert.That(game.Named(0, "Assassin"), Has.Count.EqualTo(1));
        }

        [Test]
        public void CourtOfGraceMakesAnAngelInsteadForTheMonarch()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Court of Grace"), "CCWW");
            game.ResolveStack();
            game.Main(0);
            Assert.That((game.Named(0, "Angel").Count, game.Named(0, "Spirit").Count), Is.EqualTo((1, 0)));
            Effects(game).BecomeMonarch(2);
            game.Main(0);
            Assert.That((game.Named(0, "Angel").Count, game.Named(0, "Spirit").Count), Is.EqualTo((1, 1)));
        }

        // ---------------------------------------------------------------- The city's blessing

        [Test]
        public void TheCitysBlessingComesWithTenPermanentsAndStays()
        {
            var game = new TestGame().Main();
            var arch = game.Put(0, Real("Arch of Orazca"));
            var sword = game.Put(0, Real("Wayward Swordtooth"));
            for (var i = 0; i < 7; i++) game.Put(0, Forest);
            game.Pass();
            Assert.That(game.Player(0).HasCitysBlessing, Is.False);
            game.Main(1).Main(0);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            Assert.That(game.State.Decision, Is.Not.EqualTo(DecisionType.DeclareAttackers), "It cannot attack.");
            game.Main(1).Main(0);
            game.Put(0, Forest);
            game.Pass();
            Assert.That(game.Player(0).HasCitysBlessing, Is.True);
            foreach (var forest in game.Named(0, "Forest").Take(5)) game.Engine.MoveCard(forest, ZoneType.Graveyard);
            Assert.That(game.Player(0).HasCitysBlessing, Is.True);
            game.Main(1).Main(0);
            game.GiveMana(0, "CCCCC");
            Assert.That(CanUse(game, arch), Is.True);
            Assert.That(ActionRules.GetAttackerError(game.State, 0, new AttackDeclaration(sword.InstanceId, GameTarget.Player(1))), Is.Null);
            game.Attack((sword, GameTarget.Player(1)));
        }

        [Test]
        public void TheCitysBlessingNeedsAPermanentWithAscend()
        {
            var game = new TestGame().Main();
            for (var i = 0; i < 12; i++) game.Put(0, Forest);
            game.Pass();
            Assert.That(game.Player(0).HasCitysBlessing, Is.False);
        }

        // ---------------------------------------------------------------- Energy

        [Test]
        public void EnergyIsKeptAndPaid()
        {
            var game = new TestGame().Main();
            var machine = game.Put(0, Permanent("Artifact", "{T}: You get {E}{E}.\nPay {E}{E}{E}: Draw a card."));
            game.Use(0, machine, "You get");
            game.ResolveStack();
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(2));
            Assert.That(CanUse(game, machine), Is.False);
            Effects(game).AddPlayerCounters(0, CounterType.Energy, 2);
            var before = game.Player(0).Hand.Count;
            game.Use(0, machine, "Draw");
            Assert.That(game.Player(0).GetCounters(CounterType.Energy), Is.EqualTo(1), "It is paid at once.");
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(before + 1));
        }

        // ---------------------------------------------------------------- The Ring

        private static CardInstance Tempt(TestGame game, int times)
        {
            var bearer = game.Put(0, Creature(2, 2));
            for (var i = 0; i < times; i++)
            {
                game.Resolve(0, Sorcery("The Ring tempts you."), "G");
                // Without a choice, nobody is asked.
                if (game.State.PendingChoice != null) game.Choose(0);
            }
            return bearer;
        }

        [Test]
        public void TheRingBearerIsLegendaryAndHardToBlock()
        {
            var game = new TestGame().Main();
            var bearer = Tempt(game, 1);
            Assert.That(game.Player(0).RingBearer, Is.SameAs(bearer));
            Assert.That(bearer.Effective.HasType("Legendary"), Is.True);
            var big = game.Put(1, Creature(3, 3));
            var small = game.Put(1, Creature(2, 2));
            game.Attack((bearer, GameTarget.Player(1)));
            game.PassAround();
            game.AssertRejected(new DeclareBlockers(1, new BlockDeclaration(big.InstanceId, bearer.InstanceId)), "");
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(small.InstanceId, bearer.InstanceId)));
        }

        [Test]
        public void TheRingGetsBetterEachTime()
        {
            var game = new TestGame().Main();
            var bearer = Tempt(game, 4);
            game.Attack((bearer, GameTarget.Player(1)));
            Assert.That(game.State.Stack, Has.Count.EqualTo(1), "Draw a card, then discard a card.");
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Enumerable.Range(1, 3).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 35, 37, 37 }));
        }

        [Test]
        public void WhoeverBlocksTheRingBearerIsSacrificedAtEndOfCombat()
        {
            var game = new TestGame().Main();
            var bearer = Tempt(game, 3);
            var wall = game.Put(1, Creature(0, 9));
            game.Attack((bearer, GameTarget.Player(1)));
            game.ResolveStack(game.Player(0).Hand[0].Name);
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bearer.InstanceId)));
            Assert.That(wall.Zone, Is.EqualTo(Field));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(wall.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ACreatureThatChangesControllerNoLongerCarriesTheRing()
        {
            var game = new TestGame().Main();
            var bearer = Tempt(game, 1);
            game.Pass();
            game.Resolve(1, Instant("Gain control of target creature until end of turn."), "G", On(bearer));
            Assert.That(game.Player(0).RingBearer, Is.Null);
        }

        [Test]
        public void TheRingTemptsYouEvenWithoutCreatures()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("The Ring tempts you."), "G");
            Assert.That(game.Player(0).TimesTempted, Is.EqualTo(1));
            Assert.That(game.Player(0).RingBearer, Is.Null);
        }

        // ---------------------------------------------------------------- Speed

        [Test]
        public void SpeedGoesUpOncePerTurnOfYourOwn()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Real("Muraganda Raceway"));
            game.Pass();
            Assert.That(game.Player(0).Speed, Is.EqualTo(1));
            game.Main(1);
            Effects(game).ChangeLife(1, -1);
            game.ResolveStack();
            Assert.That(game.Player(0).Speed, Is.EqualTo(1), "Not in the turn of somebody else.");
            for (var speed = 2; speed <= 4; speed++)
            {
                game.Main(0);
                Assert.That(game.CountActions<TapForMana>(0), Is.EqualTo(1), "Not at maximum speed yet.");
                Effects(game).ChangeLife(1, -1);
                Effects(game).ChangeLife(2, -1);
                game.PassAround();
                Assert.That(game.Player(0).Speed, Is.EqualTo(speed));
            }
            Assert.That(land.IsTapped, Is.False);
            Assert.That(game.CountActions<TapForMana>(0), Is.EqualTo(2));
        }

        // ---------------------------------------------------------------- Station

        [Test]
        public void StationMakesASpacecraftACreature()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("The Seriema"));
            var giant = game.Put(0, Creature(7, 7));
            Assert.That((ship.IsCreature, ship.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false)));
            game.Use(0, ship, "Station");
            game.Say(giant.Name);
            game.ResolveStack();
            Assert.That(ship.GetCounters(CounterType.Charge), Is.EqualTo(7));
            Assert.That((ship.IsCreature, ship.HasKeyword(Keyword.Flying), ship.Power), Is.EqualTo((true, true, 5)));
        }

        [Test]
        public void LinesBelowAStationSymbolBelongToIt()
        {
            var game = new TestGame().Main();
            var ship = game.Put(0, Real("The Seriema"));
            var legend = game.Put(0, Permanent("Legendary Artifact Creature — Golem"));
            legend.IsTapped = true;
            game.State.Touch();
            Assert.That(legend.HasKeyword(Keyword.Indestructible), Is.False);
            Effects(game).AddCounters(ship.InstanceId, CounterType.Charge, 7);
            Assert.That(legend.HasKeyword(Keyword.Indestructible), Is.True);
        }

        [TestCase("Romulan Bird-of-Prey", 8, 4)]
        [TestCase("U.S.S. Discovery, at Black Alert", 6, 5)]
        public void ASpacecraftIsACreatureWithoutAReminderTextThatSaysSo(string name, int counters, int power)
        {
            // 722.2b: the size is printed next to the last station symbol. Cards with a long text don't explain that.
            var game = new TestGame().Main();
            var ship = game.Put(0, Real(name));
            Effects(game).AddCounters(ship.InstanceId, CounterType.Charge, counters - 1);
            Assert.That((ship.IsCreature, ship.HasKeyword(Keyword.Flying)), Is.EqualTo((false, false)));
            Effects(game).AddCounters(ship.InstanceId, CounterType.Charge, 1);
            Assert.That((ship.IsCreature, ship.HasKeyword(Keyword.Flying), ship.Power, ship.Effective.HasType("Artifact")), Is.EqualTo((true, true, power, true)));
        }

        [Test]
        public void ItIsTheCardThatTheConditionHasAskedAbout()
        {
            // "Whenever you cast a noncreature spell, if this Spacecraft isn't a creature, put two charge counters on it."
            var game = new TestGame().Main();
            var (bird, sarcophagus) = (game.Put(0, Real("Romulan Bird-of-Prey")), game.Put(0, Real("Sarcophagus, Ship of the Dead")));
            var victim = game.Put(1, Creature(2, 2));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(victim));
            game.ResolveStack();
            Assert.That((bird.GetCounters(CounterType.Charge), sarcophagus.GetCounters(CounterType.Charge)), Is.EqualTo((2, 1)));
            // As a creature it gets no more of them.
            Effects(game).AddCounters(bird.InstanceId, CounterType.Charge, 6);
            game.Resolve(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            Assert.That((bird.IsCreature, bird.GetCounters(CounterType.Charge)), Is.EqualTo((true, 8)));
        }

        [Test]
        public void WhatIsNotPreparedBecomesPreparedInTheUpkeep()
        {
            var game = new TestGame().Main();
            var prodigy = game.Put(0, RealTwoFacedCards.Real("Woodwork Prodigy"));
            Assert.That(prodigy.IsPrepared, Is.False);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(prodigy.IsPrepared, Is.True);
        }

        // ---------------------------------------------------------------- Ninjutsu

        [Test]
        public void ANinjaTakesThePlaceOfAnUnblockedAttacker()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 1));
            var ninja = game.Put(0, Real("Ingenious Infiltrator"), ZoneType.Hand);
            game.GiveMana(0, "UB");
            Assert.That(CanUse(game, ninja), Is.False);
            game.Fight(attacker, GameTarget.Player(2));
            game.GiveMana(0, "UB");
            game.Use(0, ninja, "Ninjutsu");
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((attacker.Zone, ninja.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Hand)));
            game.ResolveStack();
            Assert.That((ninja.Zone, ninja.IsTapped), Is.EqualTo((Field, true)));
            var before = game.Player(0).Hand.Count;
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(2).Life, Is.EqualTo(38));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(before + 1));
        }

        [Test]
        public void ABlockedAttackerCannotBeReturnedForNinjutsu()
        {
            var game = new TestGame().Main();
            var attacker = game.Put(0, Creature(1, 1));
            var blocker = game.Put(1, Creature(1, 1));
            var ninja = game.Put(0, Real("Ingenious Infiltrator"), ZoneType.Hand);
            game.Fight(attacker, GameTarget.Player(1), blocker);
            game.GiveMana(0, "UB");
            Assert.That(CanUse(game, ninja), Is.False);
        }

        // ---------------------------------------------------------------- Suspend, foretell, plot, miracle, impending, encore

        [Test]
        public void ASuspendedSpellIsCastWhenTheLastCounterIsGone()
        {
            var game = new TestGame().Main();
            var vision = game.Put(0, Real("Ancestral Vision"), ZoneType.Hand);
            game.GiveMana(0, "U");
            Assert.That(CanCast(game, vision), Is.False, "It has no mana cost.");
            game.Use(0, vision, "Suspend");
            Assert.That(game.State.Stack, Is.Empty, "This does not use the stack.");
            Assert.That((vision.Zone, vision.GetCounters(CounterType.Time)), Is.EqualTo((ZoneType.Exile, 4)));
            for (var turn = 3; turn >= 1; turn--)
            {
                game.Main(0);
                Assert.That(vision.GetCounters(CounterType.Time), Is.EqualTo(turn));
            }
            game.AdvanceTo(TurnStep.Upkeep, 0);
            var before = game.Player(0).Hand.Count;
            game.ResolveStack("Cast");
            if (game.State.PendingChoice != null) game.Say(game.Player(0).Name);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(before + 3));
            Assert.That(vision.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void ASuspendedCreatureHasHaste()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Creature(3, 3, "Suspend 1—{G}"), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Use(0, beast, "Suspend");
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack("Cast");
            game.ResolveStack();
            Assert.That((beast.Zone, beast.HasKeyword(Keyword.Haste)), Is.EqualTo((Field, true)));
        }

        [Test]
        public void AForetoldCardIsHiddenAndCastOnALaterTurn()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Saw It Coming"), ZoneType.Hand);
            game.GiveMana(0, "CC");
            game.Use(0, card, "Foretell");
            Assert.That((card.Zone, card.IsHidden), Is.EqualTo((ZoneType.Exile, true)));
            var spell = game.Put(0, Creature(2, 2), ZoneType.Hand);
            game.GiveMana(0, "GUUU");
            game.Submit(new CastSpell(0, spell.InstanceId));
            Assert.That(CanCast(game, card), Is.False, "Only on a later turn.");
            game.Main(1);
            game.Cast(1, Creature(2, 2), "G");
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "UC");
            Assert.That(CanCast(game, card), Is.True);
        }

        [Test]
        public void ForetellIsOnlyPossibleInYourOwnTurn()
        {
            var game = new TestGame().Main(1);
            var card = game.Put(0, Real("Saw It Coming"), ZoneType.Hand);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, card), Is.False);
        }

        [Test]
        public void APlottedCardIsFreeOnALaterTurn()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Real("Outcaster Trailblazer"), ZoneType.Hand);
            game.GiveMana(0, "CCG");
            game.Use(0, card, "Plot");
            Assert.That((card.Zone, card.IsHidden), Is.EqualTo((ZoneType.Exile, false)));
            Assert.That(CanCast(game, card), Is.False);
            game.Main(0);
            Assert.That(CanCast(game, card), Is.True);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == card.InstanceId));
            game.PassAround();
            Assert.That(card.Zone, Is.EqualTo(Field));
        }

        [Test]
        public void MiracleWorksForTheFirstCardOfATurnOnly()
        {
            var game = new TestGame().Main(1);
            var second = game.PutOnTop(0, Real("Reforge the Soul"));
            var first = game.PutOnTop(0, Real("Reforge the Soul"));
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That((first.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Hand, 0)));
            game.Choose(ChoiceType.Miracle, "Reveal it", player: 0);
            Assert.That(game.State.Stack, Has.Count.EqualTo(1));
            game.GiveMana(0, "CR");
            game.ResolveStack("Cast");
            Assert.That(first.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(1).Hand, Has.Count.EqualTo(7));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            Assert.That((second.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Hand, 0)), "The other one is not the first card.");
        }

        [Test]
        public void AnImpendingCreatureWaitsForItsCounters()
        {
            var game = new TestGame().Main();
            var card = game.Put(0, Creature(5, 5, "Impending 2—{G}\nWhenever this creature enters or attacks, you gain 1 life."), ZoneType.Hand);
            CastAs(game, card, "Impending", "G");
            game.ResolveStack();
            Assert.That((card.Zone, card.IsCreature, card.GetCounters(CounterType.Time), game.Player(0).Life), Is.EqualTo((Field, false, 2, 41)));
            game.Main(1);
            Assert.That((card.IsCreature, card.GetCounters(CounterType.Time)), Is.EqualTo((false, 1)));
            game.Main(0).Main(1);
            Assert.That(card.IsCreature, Is.True);
        }

        [Test]
        public void EncoreAttacksEachOpponentOnce()
        {
            var game = new TestGame().Main();
            var pilferer = game.Put(0, Real("Impulsive Pilferer"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCR");
            game.Use(0, pilferer, "Encore");
            game.ResolveStack();
            Assert.That(pilferer.Zone, Is.EqualTo(ZoneType.Exile));
            var tokens = game.Named(0, "Impulsive Pilferer");
            Assert.That(tokens, Has.Count.EqualTo(3));
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(0), "");
            game.Attack(tokens.Select((t, i) => (t, GameTarget.Player(i + 1))).ToArray());
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Impulsive Pilferer"), Is.Empty);
            Assert.That(Enumerable.Range(1, 3).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 39, 39, 39 }));
        }

        // ---------------------------------------------------------------- Modes with a price, or more than once

        [Test]
        public void EachSpreeModeCostsItsOwnMana()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Insatiable Avarice"), ZoneType.Hand);
            game.GiveMana(0, "B");
            Assert.That(CanCast(game, spell), Is.False, "At least one mode has to be paid for.");
            game.GiveMana(0, "BB");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, modes: new[] { 0, 1 }, targets: new[] { GameTarget.Player(1) }), "");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { GameTarget.Player(1) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
            var before = game.Player(1).Hand.Count;
            game.ResolveStack();
            Assert.That((game.Player(1).Hand.Count, game.Player(1).Life), Is.EqualTo((before + 3, 37)));
        }

        [Test]
        public void EscalateCostsMoreForEachFurtherMode()
        {
            var game = new TestGame().Main();
            var artifact = game.Put(1, Permanent("Artifact"));
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Collective Resistance"), ZoneType.Hand);
            var both = new CastSpell(0, spell.InstanceId, modes: new[] { 0, 2 }, targets: new[] { On(artifact), On(bear) });
            game.GiveMana(0, "GG");
            game.AssertRejected(both, "");
            game.GiveMana(0, "G");
            game.Submit(both);
            game.ResolveStack();
            Assert.That((artifact.Zone, bear.HasKeyword(Keyword.Hexproof)), Is.EqualTo((ZoneType.Graveyard, true)));
        }

        [Test]
        public void AConfluenceCanUseOneModeThreeTimes()
        {
            var game = new TestGame().Main();
            var spell = game.Put(0, Real("Fiery Confluence"), ZoneType.Hand);
            game.GiveMana(0, "CCRR");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1, 1, 1 }));
            game.ResolveStack();
            Assert.That(Enumerable.Range(1, 3).Select(i => game.Player(i).Life), Is.EqualTo(new[] { 34, 34, 34 }));
        }

        [Test]
        public void TieredChoosesExactlyOneCost()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var spell = game.Put(0, Real("Restoration Magic"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: new[] { On(bear) }));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, bear.HasKeyword(Keyword.Hexproof)), Is.EqualTo((43, true)));
        }

        // ---------------------------------------------------------------- Gifts

        [Test]
        public void APromisedGiftChangesTheSpellAndGoesToAnOpponent()
        {
            var game = new TestGame().Main();
            var artifact = game.Put(1, Permanent("Artifact"));
            var spell = game.Put(0, Real("Into the Flood Maw"), ZoneType.Hand);
            game.GiveMana(0, "U");
            game.AssertRejected(new CastSpell(0, spell.InstanceId, targets: new[] { On(artifact) }, option: CastSpell.Normally), "");
            var option = spell.Face.Behavior.CastingOptions.Single().Name;
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(artifact) }, option: option));
            Assert.That(game.State.Stack, Is.Empty, "Who gets the gift is a part of casting the spell.");
            game.Say(game.Player(2).Name);
            Assert.That(game.State.Stack.Single().GiftedPlayerId.Value, Is.EqualTo(2));
            game.ResolveStack();
            Assert.That(artifact.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(game.Named(2, "Fish").Single().IsTapped, Is.True);
        }

        [Test]
        public void WithoutAPromiseNobodyGetsAGift()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var spell = game.Put(0, Real("Into the Flood Maw"), ZoneType.Hand);
            CastAs(game, spell, CastSpell.Normally, "U", On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            Assert.That(Enumerable.Range(0, 4).SelectMany(i => game.Named(i, "Fish")), Is.Empty);
        }

        // ---------------------------------------------------------------- Bending

        [Test]
        public void AnEarthbentLandComesBackWhenItDies()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest);
            game.Resolve(0, Real("Badgermole Cub"), "CG");
            if (game.State.PendingChoice != null) game.Choose(0);
            game.ResolveStack();
            Assert.That((land.IsCreature, land.Effective.HasType("Land"), land.Power, land.HasKeyword(Keyword.Haste)), Is.EqualTo((true, true, 1, true)));
            Effects(game).Destroy(new[] { land.InstanceId });
            game.ResolveStack();
            game.PassAround();
            Assert.That((land.Zone, land.IsTapped, land.IsCreature), Is.EqualTo((Field, true, false)));
        }

        [Test]
        public void AnAirbentCardCanBeCastForTwo()
        {
            var game = new TestGame().Main();
            var giant = game.Put(0, MockDecks.Creature("Giant", "{6}{G}{G}", "Giant", 8, 8));
            game.Resolve(0, Sorcery("Airbend target nonland permanent."), "G", On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            game.GiveMana(0, "C");
            Assert.That(CanCast(game, giant), Is.False);
            game.GiveMana(0, "C");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().Single(a => a.CardId == giant.InstanceId));
            game.PassAround();
            Assert.That(giant.Zone, Is.EqualTo(Field));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void FirebendingManaLastsUntilEndOfCombat()
        {
            var game = new TestGame().Main();
            var bender = game.Put(0, Creature(2, 2, "Firebending 2"));
            game.Attack((bender, GameTarget.Player(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- Roles, reconfigure, decayed

        [Test]
        public void ANewerRoleReplacesTheOlderOne()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Resolve(0, Real("Monstrous Rage"), "R", On(bear));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(((5, 3), true)));
            game.Resolve(0, Real("Royal Treatment"), "G", On(bear));
            game.Pass();
            Assert.That(game.Player(0).Battlefield.Where(c => c.IsToken).Select(c => c.Name), Is.EqualTo(new[] { "Royal" }));
            Assert.That((Stats(bear), bear.HasKeyword(Keyword.Trample)), Is.EqualTo(((5, 3), false)));
        }

        [Test]
        public void AReconfiguredEquipmentIsNoCreatureWhileAttached()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            var sash = game.Put(0, Real("Lion Sash"));
            Effects(game).AddCounters(sash.InstanceId, CounterType.PlusOnePlusOne, 2);
            game.GiveMana(0, "CCCC");
            game.Use(0, sash, "Reconfigure", On(bear));
            game.ResolveStack();
            Assert.That((sash.IsCreature, sash.AttachedToId, Stats(bear)), Is.EqualTo((false, (int?)bear.InstanceId, (4, 4))));
            Effects(game).Unattach(sash.InstanceId);
            Assert.That((sash.IsCreature, Stats(bear)), Is.EqualTo((true, (2, 2))));
        }

        [Test]
        public void ADecayedCreatureCannotBlockAndIsSacrificedAfterAttacking()
        {
            var game = new TestGame().Main();
            var zombie = game.Put(0, Creature(2, 2, "Decayed", "Zombie"));
            var theirs = game.Put(1, Creature(2, 2, "Decayed", "Zombie"));
            game.Attack((zombie, GameTarget.Player(1)));
            game.PassAround();
            Assert.That(game.State.Decision, Is.Not.EqualTo(DecisionType.DeclareBlockers), $"{theirs.Name} cannot block.");
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((zombie.Zone, theirs.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, Field, 38)));
        }
    }
}

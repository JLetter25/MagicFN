using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Small gaps in wordings: Auras with a condition, mana spent as something else, costs that depend on targets, Seasons, and
    // cards that enter face down.
    public sealed partial class MoreMiddleWordsTests
    {
        private static CardDefinition Ribbon => MockDecks.Card("Ribbon", "{G}", "Enchantment — Aura", "Enchant creature\nEnchanted creature gets +1/+1.");
        private static CardDefinition Mirror => MockDecks.Card("Mirror", "{U}", "Instant", "Create a token that's a copy of target creature.");

        // ---------------------------------------------------------------- Auras

        [Test]
        public void DaybreakCoronetNeedsAnotherAura()
        {
            var game = Start();
            var (bear, other) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear));
            var ribbon = game.Resolve(0, Ribbon, "G", On(bear));
            var coronet = game.Put(0, Real("Daybreak Coronet"), ZoneType.Hand);
            game.GiveMana(0, "WW");
            Assert.That(FindError(game, 0, coronet, null, On(other)), Is.Not.Null);
            game.Submit(new CastSpell(0, coronet.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            Assert.That((bear.Power, bear.HasKeyword(Keyword.FirstStrike), bear.HasKeyword(Keyword.Lifelink), bear.HasKeyword(Keyword.Vigilance)), Is.EqualTo((6, true, true, true)));
            // It does not count for itself, so without the other Aura it goes.
            game.Resolve(0, Doom, "B", On(ribbon));
            Assert.That((coronet.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, 2)));
        }

        [Test]
        public void DaybreakCoronetCannotWaitForAnAuraThatEntersWithIt()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var (coronet, ribbon) = (game.Put(0, Real("Daybreak Coronet"), ZoneType.Graveyard), game.Put(0, Ribbon, ZoneType.Graveyard));
            game.Resolve(0, Real("Replenish"), "WCCC");
            Finish(game);
            Assert.That((ribbon.AttachedToId, coronet.Zone), Is.EqualTo(((int?)bear.InstanceId, ZoneType.Graveyard)));
            // The other way around in the graveyard, and with an Aura that was there before.
            game.Resolve(0, Real("Replenish"), "WCCC");
            Finish(game);
            Assert.That((coronet.Zone, bear.Power), Is.EqualTo((ZoneType.Battlefield, 6)));
        }

        [Test]
        public void UnableToScreamMakesAToyThatStaysFaceDown()
        {
            var game = Start();
            var drake = game.Put(1, MockDecks.Card("Drake", "{2}{U}", "Legendary Creature — Drake", "Flying, trample\n{1}: This creature gets +1/+0 until end of turn.", 3, 3));
            game.Resolve(0, Real("Unable to Scream"), "U", On(drake));
            Assert.That((drake.Power, drake.Toughness, drake.HasKeyword(Keyword.Flying), drake.HasKeyword(Keyword.Trample)), Is.EqualTo((0, 2, false, false)));
            Assert.That(new[] { "Artifact", "Creature", "Toy", "Drake", "Legendary" }.All(drake.Effective.HasType), Is.True);
            Assert.That(drake.Effective.Activated, Is.Empty);
            // Counters and what makes it larger still count.
            Add(game, drake, CounterType.PlusOnePlusOne, 2);
            Assert.That((drake.Power, drake.Toughness), Is.EqualTo((2, 4)));

            var hidden = game.Put(0, Real("Akroma, Angel of Fury"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, hidden.InstanceId, faceIndex: hidden.PlayableFaces.Last()));
            game.ResolveStack();
            game.Resolve(0, Real("Unable to Scream"), "U", On(hidden));
            Rich(game, 0);
            Assert.That((hidden.IsFaceDown, hidden.Power, hidden.Toughness, CanUse(game, 0, hidden)), Is.EqualTo((true, 0, 2, false)));
            // Other effects cannot turn it up either.
            Effects(game).TurnFaceUp(hidden.InstanceId);
            Assert.That(hidden.IsFaceDown, Is.True);
        }

        // ---------------------------------------------------------------- Mana spent as something else

        [Test]
        public void AbstruseAppropriationSpendsOnlyColorlessManaAsAnyColor()
        {
            var game = Start();
            var angel = game.Put(1, Creature("Angel", "{1}{W}{W}", 4, 4, "Angel"));
            var spell = game.Resolve(0, Real("Abstruse Appropriation"), "WBCC", On(angel));
            Assert.That((angel.Zone, spell.Effective.Colors.Count()), Is.EqualTo((ZoneType.Exile, 0)));
            game.GiveMana(0, "RRC");
            Assert.That(FindError(game, 0, angel), Is.Not.Null, "red mana does not count as white");
            game.GiveMana(0, "C");
            Assert.That((FindError(game, 0, angel), CanPlay(game, 1, angel)), Is.EqualTo(((string)null, false)));
            var other = game.Put(0, Creature("Knight", "{W}", 1, 1), ZoneType.Hand);
            Assert.That(FindError(game, 0, other), Is.Not.Null, "only for that spell");
            // It does not change when a creature can be cast.
            game.AdvanceTo(TurnStep.Upkeep, 1);
            while (game.State.DecisionPlayerId != 0) game.Pass();
            game.GiveMana(0, "CCC");
            Assert.That(CanPlay(game, 0, angel), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, angel.InstanceId));
            game.PassAround();
            Assert.That((angel.Zone, angel.ControllerId, angel.OwnerId), Is.EqualTo((ZoneType.Battlefield, 0, 1)));
        }

        [Test]
        public void AbstruseAppropriationTakesATokenForGood()
        {
            var game = Start();
            game.Resolve(0, Hoard, "R");
            var token = game.Named(0, "Treasure").First();
            game.Resolve(0, Real("Abstruse Appropriation"), "WBCC", On(token));
            Assert.That((game.Named(0, "Treasure").Count, game.State.Players.Sum(p => p.Exile.Count(o => o.IsToken))), Is.EqualTo((1, 0)));
            var land = game.Put(0, Land());
            var next = game.Put(0, Real("Abstruse Appropriation"), ZoneType.Hand);
            game.GiveMana(0, "WBCC");
            Assert.That(FindError(game, 0, next, null, On(land)), Is.Not.Null);
        }

        [Test]
        public void ManaOfAnyTypePaysForColorlessSymbolsAndAnyColorDoesNot()
        {
            var game = Start();
            var eldrazi = Creature("Eldrazi", "{C}{C}", 3, 3, "Eldrazi");
            var (first, second) = (game.Put(1, eldrazi), game.Put(1, eldrazi));
            game.Resolve(0, Real("Hostage Taker"), "UBCC");
            game.Choose(ChoiceType.Target, "Eldrazi");
            game.ResolveStack();
            var taken = new[] { first, second }.Single(o => o.Zone == ZoneType.Exile);
            game.GiveMana(0, "UU");
            Assert.That(FindError(game, 0, taken), Is.Null, "mana of any type");
            var left = first == taken ? second : first;
            game.Resolve(0, MockDecks.Card("Theft", "{G}", "Instant", "Exile target creature. You may cast that card for as long as it remains exiled, and you may spend mana as though it were mana of any color to cast that spell."), "G", On(left));
            Assert.That((left.Zone, FindError(game, 0, left) == null), Is.EqualTo((ZoneType.Exile, false)), "colorless is not a color (609.4b)");
            game.GiveMana(0, "CC");
            Assert.That(FindError(game, 0, left), Is.Null);
        }

        [Test]
        public void ChromaticOrreryCountsForAbilitiesAndPaymentsToo()
        {
            var game = Start();
            game.Put(0, Real("Chromatic Orrery"));
            var lamp = game.Put(0, MockDecks.Card("Lamp", "{0}", "Artifact", "{W}: You gain 1 life."));
            var wastes = game.Put(0, MockDecks.Card("Scale", "{0}", "Artifact", "{C}: You gain 2 life."));
            game.GiveMana(0, "R");
            Assert.That((CanUse(game, 0, lamp), CanUse(game, 0, wastes)), Is.EqualTo((true, false)));
            game.Use(0, lamp, "gain 1 life");
            game.ResolveStack();
            game.Resolve(0, MockDecks.Card("Toll", "{G}", "Instant", "You may pay {W}. If you do, draw a card."), "UB");
            Assert.That(game.State.PendingChoice, Is.Not.Null);
        }

        // ---------------------------------------------------------------- Costs that depend on targets

        [Test]
        public void MonasterySiegeOfTheKhansDrawsAndThenDiscards()
        {
            var game = Start();
            game.Resolve(0, Real("Monastery Siege"), "UCC");
            game.Say("Khans");
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1), "the card of the turn comes first");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count), Is.EqualTo((0, 2)));
            game.Choose(0);
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Graveyard.Count, game.State.Stack.Count), Is.EqualTo((1, 1, 0)));
            // Nothing about the Dragons.
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That(FindError(game, 1, bolt, null, At(0)), Is.Null);
        }

        [Test]
        public void MonasterySiegeOfTheDragonsTaxesASpellOnceAndNoAbility()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Monastery Siege"), "UCC");
            game.Say("Dragons");
            var own = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That(FindError(game, 0, own, null, On(bear)), Is.Null, "its controller pays nothing more");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.State.Stack.Count, Is.Zero);
            var (theirs, drill) = (game.Put(1, TestGame.Bear), game.Put(1, Drill));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.GiveMana(1, "R");
            Assert.That((FindError(game, 1, bolt, null, At(0)) == null, FindError(game, 1, bolt, null, On(bear)) == null, FindError(game, 1, bolt, null, On(theirs)) == null, FindError(game, 1, bolt, null, At(2)) == null),
                Is.EqualTo((false, false, true, true)));
            game.Use(1, drill, "+1/+0", On(bear));
            game.ResolveStack();
            Assert.That(bear.Power, Is.EqualTo(3), "abilities cost the same");
            game.GiveMana(1, "CC");
            Assert.That((FindError(game, 1, bolt, null, At(0)), FindError(game, 1, bolt, null, On(bear))), Is.EqualTo(((string)null, (string)null)));
            // It is {2} for the spell and not for each target.
            var twice = game.Put(1, MockDecks.Card("Fork", "{R}", "Instant", "Fork deals 1 damage to each of two targets."), ZoneType.Hand);
            Assert.That(FindError(game, 1, twice, null, At(0), On(bear)), Is.Null);
            game.Submit(new CastSpell(1, twice.InstanceId, targets: new[] { At(0), On(bear) }));
            Assert.That(game.Player(1).ManaPool.Total, Is.Zero);
        }

        [Test]
        public void ACopyOfMonasterySiegeIsChosenAnew()
        {
            var game = Start();
            var siege = game.Resolve(0, Real("Monastery Siege"), "UCC");
            game.Say("Khans");
            game.Resolve(0, Real("Copy Enchantment"), "UCC");
            game.Say("Monastery Siege");
            game.Say("Dragons");
            var copy = game.Named(0, "Monastery Siege").Single(o => o != siege);
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "only the first one is about the Khans");
            Assert.That(copy.Name, Is.EqualTo("Monastery Siege"));
        }

        [Test]
        public void KillianOnlyCountsCreaturesOnTheBattlefield()
        {
            var game = Start();
            game.Put(0, Real("Killian, Ink Duelist"));
            var (bear, buried) = (game.Put(0, TestGame.Bear), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            var raise = game.Put(0, MockDecks.Card("Raise", "{3}{B}", "Sorcery", "Return target creature card from your graveyard to the battlefield."), ZoneType.Hand);
            var growth = game.Put(0, MockDecks.Card("Bulk", "{3}{G}", "Sorcery", "Put a +1/+1 counter on target creature."), ZoneType.Hand);
            game.GiveMana(0, "BGC");
            Assert.That((FindError(game, 0, raise, null, On(buried)) == null, FindError(game, 0, growth, null, On(bear)) == null), Is.EqualTo((false, true)), "a creature card is not a creature (109.2)");
        }

        // ---------------------------------------------------------------- Creatures of the same kind, and what was exiled

        [Test]
        public void PyreOfHeroesFindsTheNextCreatureOfItsKind()
        {
            var game = Start();
            var pyre = game.Put(0, Real("Pyre of Heroes"));
            game.Put(0, Creature("Scout", "{G}", 1, 1, "Elf Scout"));
            game.PutOnTop(0, Creature("Lord", "{1}{G}", 2, 2, "Elf Warrior"));
            game.PutOnTop(0, Creature("Hydra", "{X}{G}{G}", 1, 1, "Elf Hydra"));
            game.PutOnTop(0, Creature("Watcher", "{2}", 1, 1, "Human Scout"));
            game.PutOnTop(0, Creature("Giant", "{2}{G}", 5, 5, "Elf Giant"));
            game.PutOnTop(0, Creature("Turtle", "{1}{G}", 1, 5, "Turtle"));
            game.GiveMana(0, "CC");
            game.Use(0, pyre, "Search your library");
            game.Say("Scout");
            Assert.That(game.Named(0, "Scout"), Is.Empty, "it is a cost");
            game.ResolveStack();
            Assert.That(game.Options.Take(3).Select(o => o.Split(' ').Last()).OrderBy(o => o), Is.EqualTo(new[] { "Hydra", "Lord", "Watcher" }), "X is 0, and one shared type is enough");
            Assert.That(game.Options.Count, Is.EqualTo(4));
            game.Say("Lord");
            Assert.That(game.Named(0, "Lord").Count, Is.EqualTo(1));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.GiveMana(0, "CC");
            Assert.That(CanUse(game, 0, pyre), Is.False, "only as a sorcery");
        }

        [Test]
        public void ShelobKeepsWhatOpponentsLoseAndUsesIt()
        {
            var game = Start();
            var shelob = game.Put(0, Real("Shelob, Dread Weaver"));
            var (bear, giant, own) = (game.Put(1, TestGame.Bear), game.Put(2, Creature("Giant", "{3}{R}", 5, 5, "Giant")), game.Put(0, TestGame.Bear));
            foreach (var victim in new[] { bear, giant, own })
            {
                game.Resolve(0, Murder, "B", On(victim));
                game.ResolveStack();
            }
            Assert.That((bear.Zone, giant.Zone, own.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Graveyard)));
            game.GiveMana(0, "CCB");
            game.Use(0, shelob, "Put two +1/+1 counters");
            Assert.That((game.State.PendingChoice.PlayerId, game.Options.Count(o => o.StartsWith("Put "))), Is.EqualTo((0, 2)));
            game.Say("Bear");
            Assert.That((bear.Zone, game.Player(1).Graveyard.Contains(bear)), Is.EqualTo((ZoneType.Graveyard, true)), "it is a cost");
            game.ResolveStack();
            Assert.That((Counters(shelob), game.Player(0).Hand.Count), Is.EqualTo((2, 1)));
            // {X} is the mana value.
            var index = shelob.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("mana value X"));
            game.GiveMana(0, "CCCCB");
            Assert.That(ActionRules.GetError(game.State, new ActivateAbility(0, shelob.InstanceId, index, new[] { On(giant) }, x: 3)), Is.Not.Null);
            game.GiveMana(0, "C");
            game.Submit(new ActivateAbility(0, shelob.InstanceId, index, new[] { On(giant) }, x: 4));
            game.ResolveStack();
            Assert.That((giant.Zone, giant.ControllerId, giant.IsTapped), Is.EqualTo((ZoneType.Battlefield, 0, true)));
            game.GiveMana(0, "CCB");
            Assert.That(CanUse(game, 0, shelob, "Put two +1/+1 counters"), Is.False, "nothing is left");
        }

        [Test]
        public void ShelobLosesWhatIsExiledAgainAndSeesWhatDiesWithIt()
        {
            var game = Start();
            var shelob = game.Put(0, Real("Shelob, Dread Weaver"));
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack();
            game.Put(0, Real("Leyline of the Void"));
            game.GiveMana(0, "CCBCCB");
            game.Use(0, shelob, "Put two +1/+1 counters");
            if (game.State.PendingChoice != null) game.Say("Bear");
            game.ResolveStack();
            Assert.That((bear.Zone, Counters(shelob), CanUse(game, 0, shelob, "Put two +1/+1 counters")), Is.EqualTo((ZoneType.Exile, 2, false)), "it is a new object");

            var next = Start();
            var (weaver, victim, token) = (next.Put(0, Real("Shelob, Dread Weaver")), next.Put(1, TestGame.Bear), next.Put(1, TestGame.Bear));
            next.Resolve(0, MockDecks.Card("Wrath", "{W}", "Sorcery", "Destroy all creatures."), "W");
            next.ResolveStack();
            Assert.That((weaver.Zone, victim.Zone, token.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Exile, ZoneType.Exile)));
        }

        [Test]
        public void SorceresssSchemesTakesYourSpellsFromTwoPlaces()
        {
            var game = Start();
            var schemes = game.Put(0, Real("Sorceress's Schemes"), ZoneType.Hand);
            var bolt = game.Put(0, Bolt, ZoneType.Graveyard);
            var looting = MockDecks.Card("Looting", "{R}", "Sorcery", "Draw a card.\nFlashback {2}{R}");
            var (exiled, plain, theirs) = (game.Put(0, looting, ZoneType.Exile), game.Put(0, Bolt, ZoneType.Exile), game.Put(1, looting, ZoneType.Exile));
            var (hidden, creature) = (game.Put(0, looting, ZoneType.Exile), game.Put(0, TestGame.Bear, ZoneType.Graveyard));
            hidden.IsHidden = true;
            game.GiveMana(0, "RCCC");
            Assert.That(new[] { bolt, exiled, plain, theirs, hidden, creature }.Select(o => FindError(game, 0, schemes, null, On(o)) == null), Is.EqualTo(new[] { true, true, false, false, false, false }));
            game.Submit(new CastSpell(0, schemes.InstanceId, targets: new[] { On(exiled) }));
            game.PassAround();
            Assert.That((exiled.Zone, game.Player(0).ManaPool.Total, schemes.Zone), Is.EqualTo((ZoneType.Hand, 1, ZoneType.Graveyard)));
            game.GiveMana(0, "RCCC");
            game.Submit(new CastSpell(0, schemes.InstanceId, option: "Flashback", targets: new[] { On(bolt) }));
            game.PassAround();
            Assert.That((bolt.Zone, schemes.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Exile)));
        }

        // ---------------------------------------------------------------- Modes

        [Test]
        public void SeasonOfLossRepeatsItsModesInOrder()
        {
            var game = Start(3);
            Put(game, 0, 3, i => Creature("Own" + i, "{B}", 1, 1));
            Put(game, 1, 3, i => Creature("Theirs" + i, "{B}", 1, 1));
            game.Put(2, TestGame.Bear);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var season = game.Put(0, Real("Season of Loss"), ZoneType.Hand);
            game.GiveMana(0, "BBCCC");
            Assert.That(ActionRules.GetError(game.State, new CastSpell(0, season.InstanceId, modes: new[] { 0, 2, 1 })), Is.Not.Null, "six pawprints");
            game.Submit(new CastSpell(0, season.InstanceId, modes: new[] { 0, 0, 2 }));
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(1).Battlefield.Count, game.Player(2).Battlefield.Count), Is.EqualTo((1, 1, 0)));
            Assert.That(game.State.Players.Select(p => p.Life), Is.EqualTo(new[] { 40, 37, 37 }), "three creature cards in your graveyard");
            // What died under your control this turn, also before the spell.
            var next = game.Put(0, Real("Season of Loss"), ZoneType.Hand);
            game.GiveMana(0, "BBCCC");
            game.Submit(new CastSpell(0, next.InstanceId, modes: new[] { 0, 1, 1 }));
            Finish(game);
            Assert.That((game.Player(0).Battlefield.Count, game.Player(0).Hand.Count), Is.EqualTo((0, 6)));
        }

        [Test]
        public void SeasonOfTheBoldLastsUntilTheEndOfYourNextTurn()
        {
            var game = Start();
            var (land, bolt) = (game.PutOnTop(0, Land()), game.PutOnTop(0, Bolt));
            var season = game.Put(0, Real("Season of the Bold"), ZoneType.Hand);
            game.GiveMana(0, "RRCCC");
            game.Submit(new CastSpell(0, season.InstanceId, modes: new[] { 1, 2 }));
            game.ResolveStack();
            Assert.That((land.Zone, bolt.Zone, CanPlay(game, 0, land)), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, true)));
            var bear = game.Put(1, TestGame.Bear);
            // Whenever you cast a spell, on top of that spell, and also without a target.
            game.Cast(0, Healing, "W");
            game.Say("Bear");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That((bear.Zone, game.Player(0).Life, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 40, 1)));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            // Still in the next turn of its controller, with a card that was exiled, and not later.
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var giant = game.Put(1, Creature("Giant", "{R}", 5, 5));
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.Say("Giant");
            game.ResolveStack();
            Assert.That((giant.DamageMarked, game.Player(1).Life), Is.EqualTo((2, 37)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((CanPlay(game, 0, land), game.State.DelayedTriggers.Count), Is.EqualTo((false, 0)));
        }

        [Test]
        public void MagusSistersChooseAtRandomAmongWhatIsPossible()
        {
            var seen = new int[3];
            for (var skipped = 0; skipped < 14; skipped++)
            {
                var game = Start(2);
                for (var i = 0; i < skipped; i++) game.State.Random.Next(3);
                var giant = game.Put(1, Creature("Giant", "{R}", 9, 9));
                var sisters = game.Resolve(0, Real("Summon: Magus Sisters"), "GCCCC");
                Assert.That(sisters.HasKeyword(Keyword.Haste), Is.True);
                Assert.That(game.State.PendingChoice == null || game.State.PendingChoice.Type == ChoiceType.Target, Is.True, "nobody chooses the mode");
                var life = game.Player(0).Life;
                while (game.State.PendingChoice != null) game.Say(game.Options.Any(o => o.Contains("Giant")) && game.Options.All(o => !o.Contains("Magus")) ? "Giant" : "Magus");
                game.ResolveStack();
                if (Counters(sisters) == 3) seen[0]++;
                else if (sisters.GetCounters("shield") == 1 && game.Player(0).Life == life + 3) seen[1]++;
                else if (giant.DamageMarked == 5 && sisters.Zone == ZoneType.Graveyard) seen[2]++;
                else Assert.Fail("Nothing happened after " + skipped);
            }
            Assert.That(seen.All(n => n > 0), Is.True, string.Join(" ", seen));
        }

        // ---------------------------------------------------------------- From libraries

        private static CardInstance PutTerraOnHerBack(TestGame game)
        {
            var terra = game.Put(0, Faces("Terra, Magical Adept"));
            game.GiveMana(0, "RGCCCC");
            game.Use(0, terra, "Exile Terra");
            return terra;
        }

        [Test]
        public void TerraTakesUpToOneEnchantmentThatWasMilled()
        {
            var game = Start();
            var (glow, second, bear) = (game.PutOnTop(0, Glow), game.PutOnTop(0, Creature("Omen", "{G}", 1, 1)), game.PutOnTop(0, TestGame.Bear));
            var older = game.Put(0, Glow, ZoneType.Graveyard);
            game.Resolve(0, Faces("Terra, Magical Adept"), "RGC");
            game.ResolveStack();
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(6));
            Assert.That(game.Options.Count, Is.EqualTo(2), "one that was milled, or none");
            game.Say("Glow");
            Assert.That((glow.Zone, older.Zone, second.Zone, bear.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void EsperTerraCopiesAnEnchantmentUntilTheNextEndStep()
        {
            var game = Start();
            var glow = game.Put(0, Glow);
            game.Put(0, MockDecks.Card("Legend", "{W}", "Legendary Enchantment", ""));
            var terra = PutTerraOnHerBack(game);
            game.ResolveStack();
            Assert.That((terra.Name, terra.Zone, terra.ControllerId), Is.EqualTo(("Esper Terra", ZoneType.Battlefield, 0)));
            var copy = game.Named(0, "Glow").Single(o => o != glow);
            Assert.That((copy.IsToken, copy.HasKeyword(Keyword.Haste), copy.ManaValue), Is.EqualTo((true, true, 2)));
            game.AdvanceTo(TurnStep.EndStep, 0);
            game.ResolveStack();
            Assert.That((game.Named(0, "Glow").Count, glow.Zone), Is.EqualTo((1, ZoneType.Battlefield)));
        }

        [Test]
        public void EsperTerraPutsLoreCountersOnACopiedSaga()
        {
            var game = Start();
            game.Put(0, MockDecks.Card("Tale", "{W}", "Enchantment — Saga", "(As this Saga enters and after your draw step, add a lore counter. Sacrifice after III.)\nI — You gain 1 life.\nII — You gain 10 life.\nIII — You gain 100 life."));
            PutTerraOnHerBack(game);
            game.ResolveStack();
            Assert.That(game.Options, Is.EqualTo(new[] { "0", "1", "2", "3" }));
            game.Say("2");
            var copy = game.Named(0, "Tale").Single(o => o.IsToken);
            Assert.That(copy.GetCounters("lore"), Is.EqualTo(3), "one as it entered and two more");
            Finish(game);
            Assert.That((game.Player(0).Life, copy.Zone == ZoneType.Battlefield), Is.EqualTo((151, false)));
        }

        [Test]
        public void EsperTerraPaysTenManaAndTurnsBack()
        {
            var game = Start();
            game.Put(0, Glow);
            var ink = game.Put(0, MockDecks.Card("Ink", "{0}", "Artifact", "{0}: Put a lore counter on target Saga."));
            var terra = PutTerraOnHerBack(game);
            game.ResolveStack();
            for (var chapter = 2; chapter <= 3; chapter++)
            {
                game.Use(0, ink, "lore counter", On(terra));
                Finish(game);
                Assert.That((terra.Name, terra.GetCounters("lore"), game.Named(0, "Glow").Count), Is.EqualTo(("Esper Terra", chapter, chapter + 1)));
            }
            game.Use(0, ink, "lore counter", On(terra));
            game.PassAround();
            Assert.That((game.State.Stack.Count, game.Player(0).ManaPool.Total), Is.EqualTo((1, 0)), "it is no mana ability");
            game.PassAround();
            Assert.That((terra.Name, terra.Zone, terra.GetCounters("lore")), Is.EqualTo(("Terra, Magical Adept", ZoneType.Battlefield, 0)));
            Assert.That(new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.All(m => game.Player(0).ManaPool[m] == 2), Is.True);
        }

        [Test]
        public void CybershipTakesTheTopCardsFaceDown()
        {
            var game = Start();
            var ship = game.Put(0, Real("Cybership"));
            Put(game, 0, 2, i => Creature("Pilot" + i, "{W}", 3, 3));
            var (morph, land) = (game.PutOnTop(1, Real("Nantuko Vigilante")), game.PutOnTop(1, TestGame.Forest));
            game.Use(0, ship, "Crew");
            game.ResolveStack();
            game.Fight(ship, At(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            foreach (var card in new[] { morph, land })
            {
                Assert.That((card.Zone, card.ControllerId, card.IsFaceDown, card.Power, card.Toughness), Is.EqualTo((ZoneType.Battlefield, 0, true, 2, 2)));
                Assert.That(card.Effective.HasType("Artifact") && card.Effective.HasType("Creature") && card.Effective.HasType("Cyberman") && !card.Effective.HasType("Land"), Is.True);
                Assert.That((card.Effective.Colors.Any(), card.IsKnownTo(0), card.IsKnownTo(1)), Is.EqualTo((false, true, false)), "only its controller may look at it");
            }
            // Morph works as always, and then it is no Cyberman any more.
            game.GiveMana(0, "GC");
            game.Use(0, morph, "morph cost");
            game.ResolveStack("Cybership");
            Assert.That((morph.Name, morph.Effective.HasType("Cyberman"), morph.Effective.HasType("Artifact"), morph.Power), Is.EqualTo(("Nantuko Vigilante", false, false, 3)));
            Assert.That(CanUse(game, 0, land), Is.False);
            // A copy has the same characteristics (707.2).
            game.Resolve(0, Mirror, "U", On(land));
            Finish(game);
            var copy = game.Player(0).Battlefield.Single(o => o.IsToken);
            Assert.That((copy.Power, copy.Effective.HasType("Cyberman"), copy.Effective.HasType("Artifact"), copy.IsFaceDown), Is.EqualTo((2, true, true, false)));
        }

        [Test]
        public void GilgameshAttachesOneOfTheNewEquipment()
        {
            var game = Start();
            var samurai = game.Put(0, Creature("Ronin", "{W}", 2, 2, "Human Samurai"));
            game.Put(0, Creature("Farmer", "{W}", 1, 1, "Human"));
            var fine = MockDecks.Card("Blade", "{1}", "Artifact — Equipment", "Equipped creature gets +2/+0.\nEquip {3}");
            var (blade, sword, bear) = (game.PutOnTop(0, fine), game.PutOnTop(0, Sword), game.PutOnTop(0, TestGame.Bear));
            var hero = game.Resolve(0, Real("Gilgamesh, Master-at-Arms"), "RRCCCC");
            game.ResolveStack("Blade", "Sword");
            Assert.That((blade.Zone, sword.Zone, bear.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Library)));
            Assert.That(game.Options.Count, Is.EqualTo(3), "one of the two, or none");
            game.Say("Blade");
            Assert.That(game.Options.Count, Is.EqualTo(2), "two Samurai, and not the farmer");
            game.Say("Ronin");
            Assert.That((blade.AttachedToId, sword.AttachedToId, samurai.Power, hero.Power), Is.EqualTo(((int?)samurai.InstanceId, (int?)null, 4, 6)));
        }

        [Test]
        public void GilgameshDoesNothingMoreWithoutEquipment()
        {
            var game = Start();
            var blade = game.Put(0, Sword);
            game.Resolve(0, Real("Gilgamesh, Master-at-Arms"), "RRCCCC");
            game.ResolveStack("OK");
            Assert.That((game.State.PendingChoice == null, blade.AttachedToId), Is.EqualTo((true, (int?)null)));
        }
    }
}

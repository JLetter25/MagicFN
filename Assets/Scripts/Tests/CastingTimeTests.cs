using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.TestCards;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>
    /// Spells and abilities that are only for certain moments (506.8), only under a condition, or that a condition makes as fast as an instant.
    /// The tests follow the official texts and rulings.
    /// </summary>
    public sealed class CastingTimeTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string cost, string type, int power = 2, int toughness = 2, string text = "") => MockDecks.Creature(type.Split(' ').Last(), cost, type, power, toughness, text);
        private static string Zones(params CardInstance[] cards) => string.Join(" ", cards.Select(c => c.Zone));
        private static string Sizes(params CardInstance[] cards) => string.Join(" ", cards.Select(c => $"{c.Power}/{c.Toughness}"));
        private static CardInstance InHand(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Hand);
        private static CardInstance InGraveyard(TestGame game, CardDefinition card, int player = 0) => game.Put(player, card, ZoneType.Graveyard);
        private static readonly CardDefinition Life = Instant("You gain 1 life.");

        private static TestGame EmptyHands(int players = 2)
        {
            var game = new TestGame(players).Main();
            foreach (var card in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            return game;
        }

        private static void PassTo(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        private static string WhyNot(TestGame game, CardInstance card, params GameTarget[] targets) => ActionRules.GetError(game.State, new CastSpell(0, card.InstanceId, targets: targets));
        private static bool CanCast(TestGame game, CardInstance card, params GameTarget[] targets) => WhyNot(game, card, targets) == null;

        private static bool CanUse(TestGame game, CardInstance card, params GameTarget[] targets) => ActionRules.GetError(game.State, new ActivateAbility(0, card.InstanceId, 0, targets)) == null;

        // ---------------------------------------------------------------- Before, during and after

        /// <summary>
        /// Goes through the turn of a player and notes the steps in which a card of the first player can be cast. One creature of that player
        /// attacks, and it is blocked.
        /// </summary>
        private static string FindTimes(CardDefinition card, string mana, int turnOf, bool needsTarget = true)
        {
            var game = EmptyHands();
            var attacker = game.Put(turnOf, Creature("{1}", "Giant", 1, 9));
            var blocker = game.Put(1 - turnOf, Creature("{1}", "Wall", 0, 9));
            var land = game.Put(0, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", ""));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            if (turnOf == 1) game.AdvanceTo(TurnStep.Upkeep, 1);
            else
            {
                game.AdvanceTo(TurnStep.Upkeep, 1);
                game.AdvanceTo(TurnStep.Upkeep, 0);
            }
            var spell = InHand(game, card);
            var steps = new List<string>();
            for (var i = 0; i < 60 && !(game.State.ActivePlayerId == 1 - turnOf); i++)
            {
                if (game.State.Decision == DecisionType.DeclareAttackers)
                {
                    game.Submit(new DeclareAttackers(turnOf, new AttackDeclaration(attacker.InstanceId, GameTarget.Player(1 - turnOf))));
                    continue;
                }
                if (game.State.Decision == DecisionType.DeclareBlockers)
                {
                    game.Submit(new DeclareBlockers(1 - turnOf, new BlockDeclaration(blocker.InstanceId, attacker.InstanceId)));
                    continue;
                }
                if (game.State.Decision != DecisionType.Priority) break;
                if (game.State.PriorityPlayerId == 0)
                {
                    game.GiveMana(0, mana);
                    if (needsTarget ? CanCast(game, spell, On(attacker)) : CanCast(game, spell)) steps.Add(game.State.Step.ToString());
                }
                game.Pass();
            }
            return string.Join(" ", steps.Distinct());
        }

        [TestCase("Reset", "UU", 1, false, "Draw PrecombatMain BeginningOfCombat DeclareAttackers DeclareBlockers CombatDamage EndOfCombat PostcombatMain EndStep")]
        [TestCase("Reset", "UU", 0, false, "")]
        [TestCase("Chaotic Strike", "RC", 1, true, "DeclareBlockers CombatDamage EndOfCombat")]
        [TestCase("Chaotic Strike", "RC", 0, true, "DeclareBlockers CombatDamage EndOfCombat")]
        [TestCase("Aleatory", "RC", 1, true, "DeclareBlockers CombatDamage EndOfCombat")]
        [TestCase("Panic", "R", 1, true, "BeginningOfCombat DeclareAttackers")]
        [TestCase("Gorilla War Cry", "RC", 0, false, "BeginningOfCombat DeclareAttackers")]
        [TestCase("Flash Foliage", "GCC", 1, true, "DeclareBlockers CombatDamage EndOfCombat")]
        [TestCase("Flash Foliage", "GCC", 0, true, "")]
        [TestCase("Disharmony", "RCC", 1, true, "DeclareAttackers")]
        [TestCase("Assassin's Blade", "BC", 1, true, "DeclareAttackers")]
        [TestCase("Assassin's Blade", "BC", 0, true, "")]
        [TestCase("Heavy Fog", "GC", 1, false, "DeclareAttackers")]
        [TestCase("Deep Wood", "GC", 1, false, "DeclareAttackers")]
        [TestCase("Rally the Troops", "W", 1, false, "DeclareAttackers")]
        [TestCase("Command of Unsummoning", "UCC", 1, true, "DeclareAttackers")]
        [TestCase("Champion's Victory", "U", 1, true, "DeclareAttackers")]
        [TestCase("Remove", "U", 1, true, "DeclareAttackers")]
        [TestCase("Scorching Winds", "R", 1, false, "DeclareAttackers")]
        [TestCase("Eightfold Maze", "WCC", 1, true, "DeclareAttackers")]
        [TestCase("Warrior's Stand", "WC", 1, false, "DeclareAttackers")]
        [TestCase("Defiant Stand", "WC", 1, true, "DeclareAttackers")]
        [TestCase("Just Fate", "WCC", 1, true, "DeclareAttackers")]
        [TestCase("Treetop Defense", "GC", 1, false, "DeclareAttackers")]
        [TestCase("Festival", "W", 1, false, "Upkeep")]
        [TestCase("Festival", "W", 0, false, "")]
        public void SomeSpellsHaveTheirMoment(string name, string mana, int turnOf, bool needsTarget, string steps)
        {
            Assert.That(FindTimes(Real(name), mana, turnOf, needsTarget), Is.EqualTo(steps));
        }

        [Test]
        public void SomebodyWhoIsNotAttackedCannotAnswer()
        {
            // "If all the attacking creatures attack your planeswalkers, you can't cast Heavy Fog. To cast it, a creature needs to have attacked you."
            var game = EmptyHands(3);
            var attacker = game.Put(1, Creature("{1}", "Giant", 3, 3));
            var oko = game.Put(0, Real("Oko, the Ringleader"));
            var (fog, contraptions) = (InHand(game, Real("Heavy Fog")), game.Put(0, Real("Kongming's Contraptions")));
            game.Main(1);
            game.Attack((attacker, On(oko)));
            PassTo(game, 0);
            game.GiveMana(0, "GC");
            Assert.That((CanCast(game, fog), CanUse(game, contraptions, On(attacker))), Is.EqualTo((false, false)));

            game = EmptyHands(3);
            attacker = game.Put(1, Creature("{1}", "Giant", 3, 3));
            (fog, contraptions) = (InHand(game, Real("Heavy Fog")), game.Put(0, Real("Kongming's Contraptions")));
            game.Main(1);
            game.Attack((attacker, GameTarget.Player(2)));
            PassTo(game, 0);
            game.GiveMana(0, "GC");
            Assert.That((CanCast(game, fog), CanUse(game, contraptions, On(attacker))), Is.EqualTo((false, false)));
        }

        /// <summary>A creature of the second player attacks the first one, who may respond.</summary>
        private static (TestGame Game, CardInstance Attacker) Attacked(int power = 3, int toughness = 3, string cost = "{1}")
        {
            var game = EmptyHands();
            var attacker = game.Put(1, Creature(cost, "Giant", power, toughness));
            game.Main(1);
            game.Attack((attacker, GameTarget.Player(0)));
            PassTo(game, 0);
            return (game, attacker);
        }

        [Test]
        public void AnswersToAnAttack()
        {
            var (game, attacker) = Attacked();
            game.Resolve(0, Real("Heavy Fog"), "GC");
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));

            (game, attacker) = Attacked();
            game.Resolve(0, Real("Deep Wood"), "GC");
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));

            (game, attacker) = Attacked();
            game.Resolve(0, Real("Assassin's Blade"), "BC", On(attacker));
            Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard));

            foreach (var (name, mana) in new[] { ("Eightfold Maze", "WCC"), ("Just Fate", "WCC") })
            {
                (game, attacker) = Attacked();
                game.Resolve(0, Real(name), mana, On(attacker));
                Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Graveyard), name);
            }
            foreach (var (name, mana) in new[] { ("Champion's Victory", "U"), ("Remove", "U"), ("Command of Unsummoning", "UCC") })
            {
                (game, attacker) = Attacked();
                game.Resolve(0, Real(name), mana, On(attacker));
                Assert.That(attacker.Zone, Is.EqualTo(ZoneType.Hand), name);
            }

            (game, attacker) = Attacked(cost: "{B}");
            var blade = InHand(game, Real("Assassin's Blade"));
            game.GiveMana(0, "BC");
            Assert.That(CanCast(game, blade, On(attacker)), Is.False, "It is black.");

            (game, attacker) = Attacked();
            var (bear, other) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Resolve(0, Real("Scorching Winds"), "R");
            Assert.That((attacker.DamageMarked, bear.DamageMarked, other.DamageMarked), Is.EqualTo((1, 0, 0)));

            (game, attacker) = Attacked();
            bear = game.Put(0, Bear);
            other = game.Put(0, Bear);
            bear.IsTapped = true;
            game.Resolve(0, Real("Defiant Stand"), "WC", On(bear));
            Assert.That((Sizes(bear), bear.IsTapped), Is.EqualTo(("3/5", false)));
            PassTo(game, 0);
            game.Resolve(0, Real("Warrior's Stand"), "WC");
            Assert.That(Sizes(bear, other, attacker), Is.EqualTo("5/7 4/4 3/3"));
            bear.IsTapped = other.IsTapped = true;
            PassTo(game, 0);
            game.Resolve(0, Real("Rally the Troops"), "W");
            Assert.That((bear.IsTapped, other.IsTapped, attacker.IsTapped), Is.EqualTo((false, false, true)));
            PassTo(game, 0);
            game.Resolve(0, Real("Treetop Defense"), "GC");
            Assert.That((bear.HasKeyword(Keyword.Reach), attacker.HasKeyword(Keyword.Reach)), Is.EqualTo((true, false)));

            PassTo(game, 0);
            var contraptions = game.Put(0, Real("Kongming's Contraptions"));
            game.Use(0, contraptions, "2 damage", On(attacker));
            game.ResolveStack();
            Assert.That(attacker.DamageMarked, Is.EqualTo(2));
        }

        [Test]
        public void ResetGivesTheLandsBackForTheOpponentsTurn()
        {
            var game = EmptyHands();
            var lands = new[] { game.Put(0, MockDecks.BasicLand('U')), game.Put(0, MockDecks.BasicLand('U')), game.Put(1, Forest) };
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            PassTo(game, 0);
            foreach (var land in lands) land.IsTapped = true;
            game.Resolve(0, Real("Reset"), "UU");
            Assert.That(string.Join(" ", lands.Select(l => l.IsTapped)), Is.EqualTo("False False True"));
        }

        [Test]
        public void PanicKeepsACreatureFromBlockingAndDrawsLater()
        {
            var game = EmptyHands();
            var (bear, wall) = (game.Put(0, Bear), game.Put(1, Creature("{1}", "Wall", 0, 9)));
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.Resolve(0, Real("Panic"), "R", On(wall));
            Assert.That((wall.HasKeyword(Keyword.CannotBlock), game.Player(0).Hand.Count), Is.EqualTo((true, 0)));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, bear.Zone), Is.EqualTo((1, ZoneType.Battlefield)), "At the beginning of the next turn's upkeep, whoever's turn it is.");
        }

        [Test]
        public void GorillaWarCryGivesMenaceToEverybody()
        {
            var game = EmptyHands();
            var bears = new[] { game.Put(0, Bear), game.Put(1, Bear) };
            game.AdvanceTo(TurnStep.BeginningOfCombat, 0);
            game.Resolve(0, Real("Gorilla War Cry"), "RC");
            Assert.That(bears.All(b => b.HasKeyword(Keyword.Menace)), Is.True);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, bears.Any(b => b.HasKeyword(Keyword.Menace))), Is.EqualTo((1, false)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ChaoticStrikeAndAleatoryFlipACoin(bool wins)
        {
            var (game, attacker) = Attacked();
            game.PassAround();
            if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
            foreach (var (name, cards) in new[] { ("Chaotic Strike", 1), ("Aleatory", 1) })
            {
                PassTo(game, 0);
                var size = attacker.Power;
                game.Cast(0, Real(name), "RC", On(attacker));
                game.LoadDice(2, wins ? 2 : 1);
                game.PassAround();
                while (game.State.PendingChoice != null) game.Choose(0);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards), name);
                Assert.That(attacker.Power - size, Is.InRange(0, 1));
            }
            Assert.That(game.State.PendingChoice, Is.Null);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(2));
        }

        [Test]
        public void FlashFoliageBlocksEvenAFlier()
        {
            // "The Saproling token is blocking the attacking creature, even if the block couldn't legally be declared."
            var game = EmptyHands();
            var flier = game.Put(1, Creature("{1}", "Bird", 3, 3, "Flying"));
            game.Main(1);
            game.Attack((flier, GameTarget.Player(0)));
            while (game.State.Step != TurnStep.DeclareBlockers || game.State.Decision != DecisionType.Priority)
            {
                if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
                else game.Pass();
            }
            PassTo(game, 0);
            game.Resolve(0, Real("Flash Foliage"), "GCC", On(flier));
            Assert.That((game.Named(0, "Saproling").Count, game.Player(0).Hand.Count), Is.EqualTo((1, 1)));
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That((game.Player(0).Life, flier.DamageMarked, game.Named(0, "Saproling").Count), Is.EqualTo((40, 1, 0)));
        }

        [Test]
        public void DisharmonyTurnsAnAttackerIntoABlocker()
        {
            // "If you cast Disharmony during an opponent's turn, you may then block with the creature you gain control of."
            var game = EmptyHands();
            var (giant, bear) = (game.Put(1, Creature("{1}", "Giant", 5, 5)), game.Put(1, Bear));
            game.Main(1);
            game.Attack((giant, GameTarget.Player(0)), (bear, GameTarget.Player(0)));
            PassTo(game, 0);
            game.Resolve(0, Real("Disharmony"), "RCC", On(giant));
            Assert.That((giant.ControllerId, giant.IsTapped, game.State.Combat.Attackers.Count), Is.EqualTo((0, false, 1)));
            while (game.State.Decision != DecisionType.DeclareBlockers) game.Pass();
            game.Submit(new DeclareBlockers(0, new BlockDeclaration(giant.InstanceId, bear.InstanceId)));
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That((bear.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 40)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(giant.ControllerId, Is.EqualTo(1));
        }

        [Test]
        public void FestivalKeepsEverybodyFromAttacking()
        {
            var game = EmptyHands();
            var bear = game.Put(1, Bear);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.Resolve(0, Real("Festival"), "W");
            var late = game.Put(1, Bear);
            Assert.That((bear.HasKeyword(Keyword.CannotAttack), late.HasKeyword(Keyword.CannotAttack)), Is.EqualTo((true, true)));
        }

        // ---------------------------------------------------------------- Abilities

        [Test]
        public void AngusMackenzieIsTooLateAfterTheDamage()
        {
            var game = EmptyHands();
            var (angus, attacker) = (game.Put(0, Real("Angus Mackenzie")), game.Put(1, Creature("{1}", "Giant", 3, 3)));
            var steps = new List<string>();
            game.AdvanceTo(TurnStep.Upkeep, 1);
            for (var i = 0; i < 60 && game.State.ActivePlayerId == 1; i++)
            {
                if (game.State.Decision == DecisionType.DeclareAttackers) game.Submit(new DeclareAttackers(1, new AttackDeclaration(attacker.InstanceId, GameTarget.Player(0))));
                else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(0));
                else if (game.State.Decision != DecisionType.Priority) break;
                else
                {
                    if (game.State.PriorityPlayerId == 0)
                    {
                        game.GiveMana(0, "GWU");
                        if (CanUse(game, angus)) steps.Add(game.State.Step.ToString());
                    }
                    game.Pass();
                }
            }
            Assert.That(string.Join(" ", steps.Distinct()), Is.EqualTo("Upkeep Draw PrecombatMain BeginningOfCombat DeclareAttackers DeclareBlockers"));

            game = EmptyHands();
            (angus, attacker) = (game.Put(0, Real("Angus Mackenzie")), game.Put(1, Creature("{1}", "Giant", 3, 3)));
            game.Main(1);
            game.Attack((attacker, GameTarget.Player(0)));
            PassTo(game, 0);
            game.GiveMana(0, "GWU");
            game.Use(0, angus, "Prevent all combat damage");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndOfCombat, 1);
            Assert.That(game.Player(0).Life, Is.EqualTo(40));
        }

        [Test]
        public void DwarvenArmoryAndTradeCaravanKeepTheirUpkeep()
        {
            var game = EmptyHands();
            var (armory, caravan) = (game.Put(0, Real("Dwarven Armory")), game.Put(0, Real("Trade Caravan")));
            var (land, bear) = (game.Put(0, Forest), game.Put(0, Bear));
            ((IGameEffects)game.Engine).AddCounters(caravan.InstanceId, "currency", 3);
            game.GiveMana(0, "CC");
            Assert.That((CanUse(game, armory, On(bear)), CanUse(game, caravan, On(land))), Is.EqualTo((false, false)));

            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "CC");
            land.IsTapped = true;
            Assert.That((CanUse(game, armory, On(bear)), CanUse(game, caravan, On(land))), Is.EqualTo((true, true)));
            game.Submit(new ActivateAbility(0, caravan.InstanceId, 0, new[] { On(land) }));
            game.PassAround();
            Assert.That((land.IsTapped, caravan.GetCounters("currency")), Is.EqualTo((false, 1)));
            PassTo(game, 0);
            game.Submit(new ActivateAbility(0, armory.InstanceId, 0, new[] { On(bear) }));
            if (game.State.PendingChoice != null) game.Say("Forest");
            game.ResolveStack();
            Assert.That((Sizes(bear), land.Zone), Is.EqualTo(("4/4", ZoneType.Graveyard)));

            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            game.GiveMana(0, "CC");
            var other = game.Put(0, Forest);
            Assert.That((caravan.GetCounters("currency"), CanUse(game, armory, On(bear)), CanUse(game, caravan, On(other))), Is.EqualTo((2, true, false)), "The caravan waits for an opponent's upkeep.");
        }

        // ---------------------------------------------------------------- Only if

        [Test]
        public void BlizzardNeedsASnowLand()
        {
            var game = EmptyHands();
            var blizzard = InHand(game, Real("Blizzard"));
            game.Put(0, Forest);
            game.GiveMana(0, "GG");
            Assert.That(CanCast(game, blizzard), Is.False);
            game.Put(0, MockDecks.Card("Snow-Covered Forest", "", "Basic Snow Land — Forest", ""));
            game.Submit(new CastSpell(0, blizzard.InstanceId));
            game.ResolveStack();
            var birds = new[] { game.Put(1, Creature("{1}", "Bird", 1, 1, "Flying")), game.Put(1, Bear) };
            foreach (var bird in birds) bird.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((birds[0].IsTapped, birds[1].IsTapped), Is.EqualTo((true, false)));
        }

        [Test]
        public void LureOfPreyAnswersACreatureSpell()
        {
            var game = EmptyHands();
            var (lure, elf, knight) = (InHand(game, Real("Lure of Prey")), InHand(game, Creature("{G}", "Elf")), InHand(game, Creature("{W}", "Knight")));
            game.Main(1);
            PassTo(game, 0);
            game.GiveMana(0, "GGCC");
            Assert.That(CanCast(game, lure), Is.False);
            game.AdvanceTo(TurnStep.PostcombatMain, 1);
            game.Cast(1, Bear, "GC");
            PassTo(game, 0);
            game.GiveMana(0, "GGCC");
            game.Submit(new CastSpell(0, lure.InstanceId));
            game.PassAround();
            game.Say("Yes");
            if (game.State.PendingChoice != null) game.Say("Elf");
            Assert.That(Zones(elf, knight), Is.EqualTo("Battlefield Hand"));
        }

        [Test]
        public void FeastOfBloodCountsItsVampiresOnlyAsItIsCast()
        {
            // "It doesn't matter whether you still control two or more Vampires as you finish casting Feast of Blood [...] or as Feast of Blood resolves."
            var game = EmptyHands();
            var (feast, victim) = (InHand(game, Real("Feast of Blood")), game.Put(1, Bear));
            var vampires = new List<CardInstance> { game.Put(0, Creature("{B}", "Vampire")) };
            game.Put(1, Creature("{B}", "Vampire"));
            game.GiveMana(0, "BC");
            Assert.That(CanCast(game, feast, On(victim)), Is.False);
            vampires.Add(game.Put(0, Creature("{B}", "Vampire")));
            game.Submit(new CastSpell(0, feast.InstanceId, targets: new[] { On(victim) }));
            foreach (var vampire in vampires) game.Engine.MoveCard(vampire, ZoneType.Exile);
            game.ResolveStack();
            Assert.That((victim.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 44)));
        }

        [Test]
        public void GrimWandererNeedsADeath()
        {
            // "Grim Wanderer's ability doesn't care who controlled the creature that died."
            var game = EmptyHands();
            var (wanderer, theirs) = (InHand(game, Real("Grim Wanderer")), game.Put(1, Bear));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, "BC");
            Assert.That(CanCast(game, wanderer), Is.False);
            game.Resolve(0, LightningBolt, "R", On(theirs));
            Assert.That(theirs.Zone, Is.EqualTo(ZoneType.Graveyard));
            PassTo(game, 0);
            game.Submit(new CastSpell(0, wanderer.InstanceId));
            game.PassAround();
            Assert.That(wanderer.Zone, Is.EqualTo(ZoneType.Battlefield), "With flash in somebody else's turn.");
        }

        [TestCase("Illusory Angel", "UCC")]
        [TestCase("Hewed Stone Retainers", "CCC")]
        [TestCase("Skyshroud Condor", "UC")]
        public void SomeCreaturesComeOnlyAfterAnotherSpell(string name, string mana)
        {
            // "It doesn't matter whether the other spell resolved. It could have been countered [...]."
            var game = EmptyHands();
            var card = InHand(game, Real(name));
            game.GiveMana(0, mana);
            Assert.That(CanCast(game, card), Is.False);
            PassTo(game, 1);
            game.Resolve(1, Life, "G");
            PassTo(game, 0);
            game.GiveMana(0, mana);
            Assert.That(CanCast(game, card), Is.False, "A spell of an opponent is not enough.");

            game = EmptyHands();
            card = InHand(game, Real(name));
            var spell = game.Cast(0, Life, "G");
            PassTo(game, 1);
            game.Cast(1, Counterspell, "UU", On(spell));
            game.ResolveStack();
            game.GiveMana(0, mana);
            Assert.That((spell.Zone, CanCast(game, card)), Is.EqualTo((ZoneType.Graveyard, true)));
        }

        [Test]
        public void TalarasBattalionWantsAGreenSpell()
        {
            var game = EmptyHands();
            var battalion = InHand(game, Real("Talara's Battalion"));
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            game.GiveMana(0, "GC");
            Assert.That(CanCast(game, battalion), Is.False);
            game.Resolve(0, Life, "G");
            Assert.That(CanCast(game, battalion), Is.True);
        }

        [Test]
        public void TwiceUponATimeNeedsTwoDoctorsButItsAdventureDoesNot()
        {
            var game = EmptyHands();
            var twice = InHand(game, RealTwoFacedCards.Real("Twice Upon a Time"));
            game.PutOnTop(0, Creature("{1}", "Time Lord Doctor"));
            game.GiveMana(0, "UCC");
            game.Submit(new CastSpell(0, twice.InstanceId, faceIndex: 1));
            game.ResolveStack();
            game.Say("Find Doctor");
            Assert.That((twice.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Exile, 1)));

            game.GiveMana(0, "UUCCCC");
            game.Put(0, Creature("{1}", "Time Lord Doctor"));
            Assert.That(CanCast(game, twice), Is.False);
            game.Put(0, Creature("{1}", "Human Doctor"));
            game.Submit(new CastSpell(0, twice.InstanceId));
            game.ResolveStack();
            Assert.That(twice.Zone, Is.EqualTo(ZoneType.Exile));
            var turn = game.State.TurnNumber;
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That((game.State.ActivePlayerId, game.State.TurnNumber), Is.EqualTo((0, turn + 1)));
            Assert.That(CanCast(game, twice), Is.False, "It was exiled by itself, and not as an Adventure.");
        }

        // ---------------------------------------------------------------- As fast as an instant

        /// <summary>The first player has priority in the upkeep of the other one, with a card in the hand and the mana for it.</summary>
        private static (TestGame Game, CardInstance Card) InTheirUpkeep(string name, string mana, Action<TestGame> prepare = null)
        {
            var game = EmptyHands();
            var card = InHand(game, Real(name));
            prepare?.Invoke(game);
            game.AdvanceTo(TurnStep.Upkeep, 1);
            PassTo(game, 0);
            game.GiveMana(0, mana);
            return (game, card);
        }

        [Test]
        public void SerpentOfThePassLearnsFromLessons()
        {
            var lesson = MockDecks.Card("Homework", "{1}", "Sorcery — Lesson", "You gain 1 life.");
            var (game, serpent) = InTheirUpkeep("Serpent of the Pass", "UUCC");
            for (var i = 0; i < 2; i++) InGraveyard(game, lesson);
            Assert.That(CanCast(game, serpent), Is.False);
            InGraveyard(game, lesson);
            Assert.That(CanCast(game, serpent), Is.True, "{5} less three.");
            for (var i = 0; i < 5; i++) InGraveyard(game, lesson);
            game.Submit(new CastSpell(0, serpent.InstanceId));
            game.PassAround();
            // "Serpent of the Pass's second ability cannot reduce the {U}{U} in its cost."
            Assert.That((serpent.Zone, game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 2)));
        }

        [Test]
        public void GraveyardShiftCountsManaValues()
        {
            var (game, shift) = InTheirUpkeep("Graveyard Shift", "BCCCC");
            var bear = InGraveyard(game, Bear);
            InGraveyard(game, Creature("{1}{B}", "Rat"));
            InGraveyard(game, Forest);
            // "X is 0 when determining the mana value of a card in your graveyard."
            InGraveyard(game, MockDecks.Card("Fireball", "{X}{R}", "Sorcery", "Fireball deals X damage to any target."));
            InGraveyard(game, Creature("{4}", "Ogre"));
            Assert.That(CanCast(game, shift, On(bear)), Is.False, "2, 0, 1 and 4.");
            InGraveyard(game, Creature("{5}", "Giant"));
            game.Submit(new CastSpell(0, shift.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void CrashingTideNeedsAMerfolk()
        {
            var (game, tide) = InTheirUpkeep("Crashing Tide", "UCC");
            var bear = game.Put(1, Bear);
            game.Put(1, Creature("{U}", "Merfolk"));
            Assert.That(CanCast(game, tide, On(bear)), Is.False);
            var merfolk = game.Put(0, Creature("{U}", "Merfolk"));
            game.Submit(new CastSpell(0, tide.InstanceId, targets: new[] { On(bear) }));
            game.Engine.MoveCard(merfolk, ZoneType.Exile);
            game.PassAround();
            Assert.That((bear.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Hand, 1)));
        }

        [Test]
        public void MutualDestructionMaySacrificeItsOnlyHelp()
        {
            // "If you sacrifice a creature with flash to cast Mutual Destruction and then have no other permanents with flash, you'll legally finish casting."
            var (game, destruction) = InTheirUpkeep("Mutual Destruction", "B");
            var bear = game.Put(1, Bear);
            var plain = game.Put(0, Bear);
            Assert.That(CanCast(game, destruction, On(bear)), Is.False);
            game.Engine.MoveCard(plain, ZoneType.Exile);
            var quick = game.Put(0, Creature("{U}", "Faerie", 1, 1, "Flash"));
            game.Submit(new CastSpell(0, destruction.InstanceId, targets: new[] { On(bear) }));
            if (game.State.PendingChoice != null) game.Say("Faerie");
            game.PassAround();
            Assert.That(Zones(quick, bear), Is.EqualTo("Graveyard Graveyard"));
        }

        [Test]
        public void DragonGripComesInCombatWithAFerociousCreature()
        {
            var (game, grip) = InTheirUpkeep("Dragon Grip", "RCC");
            var bear = game.Put(0, Bear);
            Assert.That(CanCast(game, grip, On(bear)), Is.False);
            var ogre = game.Put(0, Creature("{4}", "Ogre", 4, 4));
            game.Submit(new CastSpell(0, grip.InstanceId, targets: new[] { On(bear) }));
            game.Engine.MoveCard(ogre, ZoneType.Exile);
            game.PassAround();
            Assert.That((Sizes(bear), bear.HasKeyword(Keyword.FirstStrike)), Is.EqualTo(("4/2", true)));
        }

        [Test]
        public void SwiftReckoningNeedsTwoOthers()
        {
            var (game, reckoning) = InTheirUpkeep("Swift Reckoning", "WC");
            var (tapped, untapped) = (game.Put(1, Bear), game.Put(1, Bear));
            tapped.IsTapped = true;
            InGraveyard(game, LightningBolt);
            Assert.That(CanCast(game, reckoning, On(tapped)), Is.False);
            InGraveyard(game, Life);
            Assert.That((CanCast(game, reckoning, On(untapped)), CanCast(game, reckoning, On(tapped))), Is.EqualTo((false, true)));

            // "If an effect allows you to cast Swift Reckoning from your graveyard, you need two other instant and/or sorcery cards in your graveyard."
            game.Engine.MoveCard(reckoning, ZoneType.Graveyard);
            game.Resolve(0, Instant("Target instant or sorcery card in your graveyard gains flashback until end of turn. The flashback cost is equal to its mana cost."), "G", On(reckoning));
            PassTo(game, 0);
            game.Engine.MoveCard(game.Player(0).Graveyard.First(c => c.Name.StartsWith("Instant")), ZoneType.Exile);
            game.Engine.MoveCard(game.Player(0).Graveyard.First(c => c.Name == "Lightning Bolt"), ZoneType.Exile);
            Assert.That(game.Player(0).Graveyard.Count(c => c != reckoning && (c.Face.HasType("Instant") || c.Face.HasType("Sorcery"))), Is.EqualTo(1));
            Assert.That(CanCast(game, reckoning, On(tapped)), Is.False);
            InGraveyard(game, LightningBolt);
            Assert.That(WhyNot(game, reckoning, On(tapped)), Is.Null);
        }

        [Test]
        public void HungeringYetiLikesGreenAndBlue()
        {
            var (game, yeti) = InTheirUpkeep("Hungering Yeti", "RCCCC");
            game.Put(0, Creature("{R}", "Goblin"));
            Assert.That(CanCast(game, yeti), Is.False);
            game.Put(0, Creature("{U}", "Bird"));
            Assert.That(CanCast(game, yeti), Is.True);
        }

        // ---------------------------------------------------------------- Unblockable as long as

        [Test]
        public void StatureIsHardToHitWhileSheIsSmall()
        {
            var game = EmptyHands();
            var stature = game.Resolve(0, Real("Stature, Size Shifter"), "U");
            Assert.That(stature.HasKeyword(Keyword.CannotBeBlocked), Is.True);
            // {X}{U}{U} less her mana cost, because she has entered this turn.
            game.GiveMana(0, "UCC");
            game.Submit(new ActivateAbility(0, stature.InstanceId, 0, x: 2));
            game.ResolveStack();
            Assert.That((Sizes(stature), stature.HasKeyword(Keyword.CannotBeBlocked)), Is.EqualTo(("3/3", false)));
            game.GiveMana(0, "UUCC");
            game.AssertRejected(new ActivateAbility(0, stature.InstanceId, 0, x: 1), "");
        }

        [Test]
        public void IllvoiInfiltratorCountsItself()
        {
            // "Illvoi Infiltrator's first ability will count any spells you've cast this turn, which may include Illvoi Infiltrator itself."
            var game = EmptyHands();
            var infiltrator = game.Resolve(0, Real("Illvoi Infiltrator"), "UCC");
            Assert.That(infiltrator.HasKeyword(Keyword.CannotBeBlocked), Is.False);
            game.Cast(0, Life, "G");
            Assert.That(infiltrator.HasKeyword(Keyword.CannotBeBlocked), Is.True);
        }

        [Test]
        public void GeordiFollowsASpacecraft()
        {
            var game = EmptyHands();
            var geordi = game.Put(0, Real("Geordi La Forge, Innovator"));
            game.Put(1, MockDecks.Card("Ship", "{2}", "Artifact — Spacecraft", ""));
            Assert.That(geordi.HasKeyword(Keyword.CannotBeBlocked), Is.False);
            game.Put(0, MockDecks.Card("Ship", "{2}", "Artifact — Spacecraft", ""));
            Assert.That(geordi.HasKeyword(Keyword.CannotBeBlocked), Is.True);
            game.Attack((geordi, GameTarget.Player(1)));
            game.AdvanceTo(TurnStep.CombatDamage, 0);
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(1));
        }

        [Test]
        public void RelicRunnerNeedsAHistoricSpell()
        {
            var game = EmptyHands();
            var runner = game.Put(0, Real("Relic Runner"));
            game.Resolve(0, Bear, "GC");
            Assert.That(runner.HasKeyword(Keyword.CannotBeBlocked), Is.False);
            game.Cast(0, MockDecks.Card("Rock", "{1}", "Artifact", ""), "C");
            Assert.That(runner.HasKeyword(Keyword.CannotBeBlocked), Is.True);
        }
    }
}

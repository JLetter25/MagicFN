using System.Collections.Generic;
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
    /// <summary>
    /// What the official rules say and no other class checks, in the order of the rules. The sentences in quotation marks are from the rules. This file
    /// has the first half of chapter 1: the golden rules, mana, numbers, tokens, spells and abilities.
    /// </summary>
    public sealed partial class RulesTextTests
    {
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static CardDefinition Named(string name, int power, int toughness, string text = "", string type = "Beast", string cost = "{G}") => MockDecks.Creature(name, cost, type, power, toughness, text);
        private static CardDefinition Artifact(string name, string text = "") => MockDecks.Card(name, "{2}", "Artifact", text);
        private static TestGame Start(int players = 4) => new TestGame(players).Main();
        private static IGameEffects Effects(TestGame game) => game.Engine;
        private static string Pool(TestGame game, int player = 0) => string.Concat(game.Player(player).ManaPool.Units.Select(u => u.Type));
        private static (int?, int?) Stats(CardInstance card) => (card.Power, card.Toughness);

        private static void Destroy(TestGame game, params CardInstance[] cards)
        {
            Effects(game).Destroy(cards.Select(c => c.InstanceId).ToList());
            game.Notice();
        }

        private static bool CanDo(TestGame game, GameAction action) => ActionRules.GetError(game.State, action) == null;

        // ---------------------------------------------------------------- 101. The golden rules

        [Test]
        public void EverybodyKnowsWhatThePlayersBeforeHaveChosen()
        {
            // 101.4b: "A player knows the choices made by the previous players when making their choice."
            var game = Start();
            for (var player = 0; player < 2; player++)
            {
                game.Put(player, Named("Early " + player, 1, 1));
                game.Put(player, Named("Late " + player, 1, 1));
            }
            game.Cast(0, TestCards.Sorcery("Each player sacrifices a creature."), "G");
            game.PassAround();
            game.Say("Late 0");
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(1));
            Assert.That(game.Engine.Log.Last(), Does.Contain("P0 chooses Late 0"));
            Assert.That(game.Named(0, "Late 0").Count, Is.EqualTo(1), "The creatures are sacrificed together.");
            game.Say("Early 1");
            Assert.That((game.Named(0, "Late 0").Count, game.Named(1, "Early 1").Count), Is.EqualTo((0, 0)));
        }

        // ---------------------------------------------------------------- 103. Starting the game

        [Test]
        public void ARandomPlayerTakesTheFirstTurn()
        {
            // 103.1: the players use "any mutually agreeable method (flipping a coin, rolling dice, etc.)".
            var first = new HashSet<int>();
            for (var seed = 1; seed < 40; seed++)
            {
                var engine = new GameEngine(seed, Enumerable.Range(0, 4).Select(i => new PlayerSeat("P" + i, new CardDefinition[0], Enumerable.Repeat(Forest, 10))).ToList());
                engine.Start();
                first.Add(engine.State.StartingPlayerId);
            }
            Assert.That(first.OrderBy(id => id), Is.EqualTo(new[] { 0, 1, 2, 3 }));
        }

        // ---------------------------------------------------------------- 106. Mana

        [Test]
        public void EachManaOfPyromancersGogglesCopiesTheSpell()
        {
            // 106.6a: "If the spell or ability creates a delayed triggered ability that triggers when the mana is spent, a separate delayed triggered
            // ability is created for each mana produced."
            var game = Start();
            game.Put(0, Real("Mana Reflection"));
            var goggles = game.Put(0, Real("Pyromancer's Goggles"));
            game.Submit(new TapForMana(0, goggles.InstanceId, 0));
            Assert.That(Pool(game), Is.EqualTo("RR"));
            game.Cast(0, TestCards.Sorcery("Each opponent loses 1 life.", "{R}{R}"), "");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 3));
        }

        [Test]
        public void WhatIsAddedToTheManaOfCavernOfSoulsIsJustAsLimited()
        {
            // 106.6a: "any restrictions or additional effects created by the spell or ability will apply to all mana produced."
            var game = Start();
            game.Put(0, Real("Mana Reflection"));
            var cavern = game.Put(0, Real("Cavern of Souls"));
            cavern.ChosenType = "Beast";
            game.Submit(new TapForMana(0, cavern.InstanceId, 1));
            Assert.That((game.Player(0).ManaPool.Total, game.Player(0).ManaPool.Units.Count(u => u.Restriction != null)), Is.EqualTo((2, 2)));
        }

        // ---------------------------------------------------------------- 107. Numbers and symbols

        [Test]
        public void APowerBelowZeroIsKeptAndCountsAsZeroForEffects()
        {
            // 107.1b: "If a 3/4 creature gets -5/-0, it's a -2/4 creature. It doesn't assign damage in combat. Its total power and toughness is 2.
            // Giving it +3/+0 would raise its power to 1."
            var game = Start();
            var beast = game.Put(0, Named("Beast", 3, 4));
            game.Resolve(0, TestCards.Instant("Target creature gets -5/-0 until end of turn."), "G", On(beast));
            Assert.That(Stats(beast), Is.EqualTo(((int?)-2, (int?)4)));
            game.Resolve(0, TestCards.Instant("You gain X life, where X is the total power and toughness of target creature."), "G", On(beast));
            game.Resolve(0, TestCards.Instant("Target creature gets +3/+0 until end of turn."), "G", On(beast));
            Assert.That(beast.Power, Is.EqualTo(1));
        }

        [Test]
        public void ViridianJoinerWithNegativePowerAddsNothing()
        {
            // 107.1b: "An effect gives it -2/-0, then its ability is activated. The ability adds no mana to your mana pool."
            var game = Start();
            var joiner = game.Put(0, Real("Viridian Joiner"));
            joiner.SummoningSickness = false;
            game.Resolve(0, TestCards.Instant("Target creature gets -2/-0 until end of turn."), "G", On(joiner));
            Assert.That(joiner.Power, Is.EqualTo(-1));
            if (CanDo(game, new TapForMana(0, joiner.InstanceId, 0))) game.Submit(new TapForMana(0, joiner.InstanceId, 0));
            Assert.That(Pool(game), Is.Empty);
        }

        [Test]
        public void ChameleonColossusWithNegativePowerStaysAsItIs()
        {
            // 107.1b: "An effect gives it -6/-0, then its ability is activated. It remains a -2/4 creature. It doesn't become -4/2."
            var game = Start();
            var colossus = game.Put(0, Real("Chameleon Colossus"));
            game.Resolve(0, TestCards.Instant("Target creature gets -6/-0 until end of turn."), "G", On(colossus));
            game.GiveMana(0, "GGGG");
            game.Use(0, colossus, "X/+X");
            game.ResolveStack();
            Assert.That(Stats(colossus), Is.EqualTo(((int?)-2, (int?)4)));
        }

        [Test]
        public void XInAMorphCostIsChosenAsTheCreatureIsTurnedFaceUp()
        {
            // 107.3d: "the value of X is chosen by the player taking the special action immediately before they pay that cost."
            var game = Start();
            var bane = game.Put(0, Real("Bane of the Living"), ZoneType.Hand);
            game.GiveMana(0, "CCC");
            game.Submit(new CastSpell(0, bane.InstanceId, faceIndex: bane.PlayableFaces.Last()));
            game.ResolveStack();
            var (small, large) = (game.Put(1, Named("Small", 2, 2)), game.Put(1, Named("Large", 5, 5)));
            game.GiveMana(0, "BBCC");
            game.Submit(new ActivateAbility(0, bane.InstanceId, bane.Effective.Activated.ToList().FindIndex(a => a.Text.Contains("morph") || a.Text.Contains("Morph")), x: 2));
            Assert.That((bane.Name, game.State.Stack.Count), Is.EqualTo(("Bane of the Living", 1)));
            game.ResolveStack();
            Assert.That((small.Zone, large.Power, bane.Toughness), Is.EqualTo((ZoneType.Graveyard, (int?)3, (int?)1)));
        }

        [Test]
        public void XIsZeroForACardThatIsNoSpell()
        {
            // 107.3g: "If a card in any zone other than the stack has an {X} in its mana cost, the value of {X} is treated as 0."
            var game = Start();
            var study = game.PutOnTop(0, MockDecks.Card("Long Study", "{X}{U}{U}", "Instant", "Draw X cards."));
            game.Resolve(0, TestCards.Sorcery("Search your library for an instant card with mana value 2 or less, reveal it, put it into your hand, then shuffle."), "G");
            game.Say("Long Study");
            Assert.That(study.Zone, Is.EqualTo(ZoneType.Hand));
            game.GiveMana(0, "UUCCC");
            game.Submit(new CastSpell(0, study.InstanceId, x: 3));
            Assert.That(study.ManaValue, Is.EqualTo(5));
        }

        [TestCase("Mockingbird", "UCC", 0)]
        [TestCase("Altered Ego", "GUCCCC", 2)]
        public void ACopyOfWalkingBallistaHasNoX(string name, string mana, int counters)
        {
            // 107.3j: "If an object gains an ability, the value of X within that ability is the value defined by that ability, or 0 ... This may occur
            // with ... copy effects." The ruling on Altered Ego: "If the chosen creature has {X} in its mana cost, that X is considered to be 0. The
            // value of X in Altered Ego's last ability will be whatever value was chosen for X while casting Altered Ego."
            var game = Start();
            var ballista = game.Put(1, Real("Walking Ballista"));
            Effects(game).AddCounters(ballista.InstanceId, CounterType.PlusOnePlusOne, 2);
            var copy = game.Put(0, Real(name), ZoneType.Hand);
            game.GiveMana(0, mana);
            game.Submit(new CastSpell(0, copy.InstanceId, x: 2));
            game.PassAround();
            game.Say("Walking Ballista");
            Assert.That((copy.Zone, copy.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((counters == 0 ? ZoneType.Graveyard : ZoneType.Battlefield, counters)));
        }

        [Test]
        public void EachActivationHasItsOwnX()
        {
            // 107.3k: "the value of X for that ability is independent of any other values of X chosen for that object or for other instances of
            // abilities of that object."
            var game = Start();
            var hydra = game.Put(0, Named("Hydra", 1, 1, "{X}{G}: This creature gets +X/+0 until end of turn.", "Hydra", "{X}{G}"));
            game.GiveMana(0, "GGCCC");
            game.Submit(new ActivateAbility(0, hydra.InstanceId, 0, x: 2));
            game.Submit(new ActivateAbility(0, hydra.InstanceId, 0, x: 1));
            game.PassAround();
            Assert.That(hydra.Power, Is.EqualTo(2));
            game.PassAround();
            Assert.That((hydra.Power, hydra.ManaValue), Is.EqualTo(((int?)4, 1)));
        }

        [Test]
        public void XOfASpellCountsForItsLaterTrigger()
        {
            // 107.3n: "the value of X for the triggered ability is the same as the value of X for the spell or ability that created it."
            var game = Start();
            var thunder = game.Put(0, Real("Storm King's Thunder"), ZoneType.Hand);
            game.GiveMana(0, "RRRCC");
            game.Submit(new CastSpell(0, thunder.InstanceId, x: 2));
            game.ResolveStack();
            game.Cast(0, TestCards.Sorcery("Each opponent loses 1 life."), "G");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - 3));
        }

        // ---------------------------------------------------------------- 110. Permanents

        [Test]
        public void AFlippedPermanentStaysFlippedWhileItIsSomethingElse()
        {
            // 110.5c: "A permanent retains its status until a spell, ability, or turn-based action changes it, even if that status is not relevant to it."
            var game = Start();
            var doppelganger = game.Put(0, Real("Dimir Doppelganger"));
            var apprentice = game.Put(1, RealTwoFacedCards.Real("Jushi Apprentice"), ZoneType.Graveyard);
            void Become(CardInstance card)
            {
                game.GiveMana(0, "UBC");
                game.Use(0, doppelganger, "becomes a copy", On(card));
                game.ResolveStack();
            }

            Become(apprentice);
            Assert.That((doppelganger.Name, Stats(doppelganger)), Is.EqualTo(("Jushi Apprentice", ((int?)1, (int?)2))));
            for (var i = 0; i < 4; i++) game.Put(0, Forest, ZoneType.Hand);
            doppelganger.SummoningSickness = false;
            game.GiveMana(0, "UCC");
            game.Use(0, doppelganger, "Draw a card");
            game.ResolveStack();
            Assert.That((doppelganger.Name, Stats(doppelganger)), Is.EqualTo(("Tomoya the Revealer", ((int?)2, (int?)3))));
            Become(game.Put(1, Named("Runeclaw Bear", 2, 2, "", "Bear"), ZoneType.Graveyard));
            Assert.That((doppelganger.Name, Stats(doppelganger)), Is.EqualTo(("Runeclaw Bear", ((int?)2, (int?)2))));
            var again = game.Put(2, RealTwoFacedCards.Real("Jushi Apprentice"), ZoneType.Graveyard);
            Become(again);
            Assert.That((doppelganger.Name, Stats(doppelganger)), Is.EqualTo(("Tomoya the Revealer", ((int?)2, (int?)3))), "It is still flipped.");
            Assert.That(doppelganger.Effective.Activated.Any(a => a.Text.Contains("becomes a copy")), Is.True);
        }

        // ---------------------------------------------------------------- 111. Tokens

        [TestCase("Treasure", "Artifact", "", "{T}, Sacrifice this token: Add one mana of any color.")]
        [TestCase("Food", "Artifact", "", "{2}, {T}, Sacrifice this token: You gain 3 life.")]
        [TestCase("Gold", "Artifact", "", "Sacrifice this token: Add one mana of any color.")]
        [TestCase("Shard", "Enchantment", "", "{2}, Sacrifice this token: Scry 1, then draw a card.")]
        [TestCase("Clue", "Artifact", "", "{2}, Sacrifice this token: Draw a card.")]
        [TestCase("Blood", "Artifact", "", "{1}, {T}, Discard a card, Sacrifice this token: Draw a card.")]
        [TestCase("Powerstone", "Artifact", "", "{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.")]
        [TestCase("Map", "Artifact", "", "{1}, {T}, Sacrifice this token: Target creature you control explores. Activate only as a sorcery.")]
        [TestCase("Junk", "Artifact", "", "{T}, Sacrifice this token: Exile the top card of your library. You may play that card this turn. Activate only as a sorcery.")]
        [TestCase("Lander", "Artifact", "", "{2}, {T}, Sacrifice this token: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.")]
        [TestCase("Mutagen", "Artifact", "", "{1}, {T}, Sacrifice this token: Put a +1/+1 counter on target creature. Activate only as a sorcery.")]
        [TestCase("Vibranium", "Artifact", "", "Indestructible\n{T}: Add {C}. This mana can't be spent to cast a nonartifact spell.")]
        [TestCase("Heartwood", "Artifact", "GR", "{T}: Add {R} or {G}.")]
        [TestCase("Walker", "Creature", "B", "")]
        public void PredefinedTokensAreAsTheRulesSay(string name, string type, string colors, string text)
        {
            // 111.10: "Some effects instruct a player to create a predefined token."
            var game = Start();
            game.Resolve(0, TestCards.Sorcery($"Create a {name} token."), "G");
            var token = game.Named(0, name).Single();
            var words = token.Face.OracleText ?? "";
            Assert.That(words.Replace("this artifact", "this token").Replace("this enchantment", "this token"), Is.EqualTo(text));
            Assert.That((token.IsToken, token.Effective.HasType(type), string.Concat(token.Effective.Colors.Select(c => c.ToString()).OrderBy(c => c)), token.ManaValue), Is.EqualTo((true, true, colors, 0)));
            if (name != "Walker") Assert.That(token.Effective.HasType(name), Is.True);
            else Assert.That((token.Power, token.Toughness, token.Effective.HasType("Zombie"), token.Effective.HasType("Walker")), Is.EqualTo(((int?)2, (int?)2, true, false)));
        }

        [TestCase("Create a token that's a copy of target instant or sorcery card in your graveyard.")]
        [TestCase("Create a token that's a copy of target card in your graveyard.")]
        public void NoTokenIsMadeOfAnInstantCard(string text)
        {
            // 111.5: "if an effect would create a token that is a copy of an instant or sorcery card, no token is created."
            var game = Start();
            game.Put(0, TestCards.Enchantment("Whenever you create a token, you gain 1 life."));
            var bolt = game.Put(0, TestCards.LightningBolt, ZoneType.Graveyard);
            game.Resolve(0, TestCards.Sorcery(text), "G", On(bolt));
            game.ResolveStack();
            Assert.That((game.State.Battlefield.Count(c => c.IsToken), game.Player(0).Life), Is.EqualTo((0, 40)));
        }

        // ---------------------------------------------------------------- 112, 113. Spells and abilities

        [Test]
        public void ASpellThatBecameWhiteStaysWhiteAsAPermanent()
        {
            // 112.4: "If an effect changes a black creature spell to white, the creature is white when it enters the battlefield and remains white for the
            // duration of the effect changing its color."
            var game = Start();
            var spell = game.Cast(0, Named("Rat", 1, 1, "", "Rat", "{B}"), "B");
            Assert.That(string.Concat(spell.Effective.Colors), Is.EqualTo("B"));
            game.Resolve(0, TestCards.Instant("Target spell or permanent becomes white until end of turn."), "G", On(spell));
            Assert.That(string.Concat(spell.Effective.Colors), Is.EqualTo("W"));
            game.ResolveStack();
            Assert.That((spell.Zone, string.Concat(spell.Effective.Colors)), Is.EqualTo((ZoneType.Battlefield, "W")));
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That(string.Concat(spell.Effective.Colors), Is.EqualTo("B"));
        }

        [Test]
        public void MelirasKeepersEntersWithoutCounters()
        {
            // 113.6i: "An object's ability that states counters can't be put on that object functions as that object is entering the battlefield in addition
            // to functioning while that object is on the battlefield."
            var game = Start();
            game.Put(0, TestCards.Enchantment("Each other creature you control enters with an additional +1/+1 counter on it."));
            var bear = game.Resolve(0, Bear, "GG");
            var keepers = game.Resolve(0, Real("Melira's Keepers"), "GGGGG");
            Assert.That((bear.GetCounters(CounterType.PlusOnePlusOne), keepers.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((1, 0)));
            Effects(game).AddCounters(keepers.InstanceId, CounterType.PlusOnePlusOne, 1);
            Assert.That(keepers.GetCounters(CounterType.PlusOnePlusOne), Is.EqualTo(0));
        }

        [Test]
        public void AnAbilityStaysWithWhoeverControlledItsSource()
        {
            // 113.8: "The controller of a triggered ability on the stack ... is the player who controlled the ability's source when it triggered."
            var game = Start();
            var warden = game.Put(0, Named("Warden", 1, 1, "Whenever another creature enters, you gain 1 life."));
            game.Resolve(0, Bear, "GG");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.GiveMana(1, "G");
            game.Pass();
            game.Submit(new CastSpell(1, game.Put(1, TestCards.Instant("Gain control of target creature until end of turn."), ZoneType.Hand).InstanceId, targets: new[] { On(warden) }));
            game.ResolveStack();
            Assert.That((warden.ControllerId, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((1, 41, 40)));
        }

        [Test]
        public void LosingAnAbilityTakesAllOfItsInstancesAndTheLastEffectCounts()
        {
            // 113.10b: "Effects that remove an ability remove all instances of it." 113.10c: "If two or more effects add and remove the same ability, in
            // general the most recent one prevails."
            var game = Start();
            var bird = game.Put(0, Named("Bird", 1, 1, "Flying", "Bird"));
            game.Resolve(0, TestCards.Instant("Target creature gains flying until end of turn."), "G", On(bird));
            game.Resolve(0, TestCards.Instant("Target creature loses flying until end of turn."), "G", On(bird));
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.False);
            game.Resolve(0, TestCards.Instant("Target creature gains flying until end of turn."), "G", On(bird));
            Assert.That(bird.HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void WhatCannotHaveFlyingStillGetsTheRestOfTheEffect()
        {
            // 113.11: "that part of that continuous effect does not apply; however, other parts of that continuous effect will still apply".
            var game = Start();
            var bear = game.Put(1, Bear);
            var archetype = game.Put(0, Real("Archetype of Imagination"));
            game.Resolve(0, TestCards.Instant("Target creature gets +2/+2 and gains flying until end of turn."), "G", On(bear));
            Effects(game).AddCounters(bear.InstanceId, "flying", 1);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying)), Is.EqualTo(((int?)4, false)));
            Effects(game).AddCounters(bear.InstanceId, "flying", -1);
            Destroy(game, archetype);
            Assert.That((bear.Power, bear.HasKeyword(Keyword.Flying)), Is.EqualTo(((int?)4, false)), "The spell has never given it flying.");
        }

        [TestCase("Enchanted creature has flying.", 2)]
        [TestCase("Enchanted creature is red.", 4)]
        [TestCase("Enchanted creature can't be blocked.", 4)]
        public void AQualityIsNoAbility(string text, int power)
        {
            // 113.12: "A Runeclaw Bear enchanted by an Aura that says 'Enchanted creature is red' or 'Enchanted creature can't be blocked' would get +2/+2."
            var game = Start();
            game.Put(0, Real("Muraganda Petroglyphs"));
            var bear = game.Put(0, Bear);
            game.Resolve(0, MockDecks.Card("Aura", "{G}", "Enchantment — Aura", "Enchant creature\n" + text), "G", On(bear));
            Assert.That(bear.Power, Is.EqualTo(power));
        }
    }
}

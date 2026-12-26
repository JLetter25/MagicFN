using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// Cards of the sets since the summer of 2025, each with its official text and rulings. Friends who play every week have them, and they are too new to be
    /// high in any list of popular cards.
    /// </summary>
    public sealed partial class NewSetsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Faces(string name) => RealTwoFacedCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear", string text = "") =>
            MockDecks.Creature(name, cost, type, power, toughness, text);
        private static CardDefinition Card(string name, string cost, string type, string text = "") => MockDecks.Card(name, cost, type, text);
        private static CardDefinition Bolt => Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition Murder => Card("Murder", "{B}", "Instant", "Destroy target creature.");
        private static CardDefinition Counter => Card("Denial", "{U}", "Instant", "Counter target spell.");
        private static CardDefinition Growth => Card("Growth", "{G}", "Sorcery", "You gain 1 life.");
        private static CardDefinition Rock => Card("Rock", "{2}", "Artifact", "{T}: Add {C}.");
        private static CardDefinition Glow => Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Land(string name = "Meadow") => Card(name, "", "Land", "{T}: Add {C}.");
        /// <summary>"Discard a card" as often as wanted.</summary>
        private static CardDefinition Furnace => Card("Furnace", "{0}", "Artifact", "Discard a card: You gain 0 life.");
        private static CardDefinition Theft => Card("Theft", "{U}", "Sorcery", "Gain control of target creature.");
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static GameTarget On(CardInstance card) => TestGame.On(card);

        /// <summary>The first main phase of the first turn, with empty hands.</summary>
        private static TestGame Start(int players = 4)
        {
            var game = new TestGame(players).Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static IGameEffects Effects(TestGame game) => game.Engine;
        private static void Rich(TestGame game, int player) => game.GiveMana(player, "WWWWWUUUUUBBBBBRRRRRGGGGG");
        private static int Counters(CardInstance card, string type = CounterType.PlusOnePlusOne) => card.GetCounters(type);
        private static void Add(TestGame game, CardInstance card, string counter, int count) => Effects(game).AddCounters(card.InstanceId, counter, count);
        private static int Hand(TestGame game, int player) => game.Player(player).Hand.Count;
        private static int[] Lives(TestGame game) => game.State.Players.Select(p => p.Life).ToArray();
        private static bool IsAttacking(TestGame game, CardInstance card) => game.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true;

        private static List<CardInstance> Put(TestGame game, int player, int count, Func<int, CardDefinition> card, ZoneType zone = ZoneType.Battlefield) =>
            Enumerable.Range(0, count).Select(i => game.Put(player, card(i), zone)).ToList();

        /// <summary>Puts cards on top of a library. The first one is the top one afterwards.</summary>
        private static List<CardInstance> Stack(TestGame game, int player, params CardDefinition[] cards) =>
            cards.Reverse().Select(c => game.PutOnTop(player, c)).Reverse().ToList();

        /// <summary>A creature token that is ready to attack.</summary>
        private static CardInstance PutToken(TestGame game, int player, string type = "Bear")
        {
            var token = game.State.GetCard(Effects(game).CreateTokens(player, Creature(type, "", 2, 2, type), 1, false).Single());
            token.SummoningSickness = false;
            return token;
        }

        private static string FindError(TestGame game, int player, CardInstance spell, string option = null, params GameTarget[] targets) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, option: option, targets: targets));

        private static bool CanPlay(TestGame game, int player, CardInstance card) => LegalActionGenerator.GetLegalActions(game.State, player).Any(a =>
            a is CastSpell spell && spell.CardId == card.InstanceId || a is PlayLand land && land.CardId == card.InstanceId);

        private static bool CanUse(TestGame game, int player, CardInstance card, string text = "") =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<ActivateAbility>().Any(a => a.CardId == card.InstanceId && card.Effective.Activated.ElementAt(a.AbilityIndex).Text.Contains(text));

        private static bool CanAttack(TestGame game, CardInstance card, GameTarget whom) =>
            ActionRules.GetError(game.State, new DeclareAttackers(game.State.ActivePlayerId, new AttackDeclaration(card.InstanceId, whom))) == null;

        /// <summary>Lets everything resolve, with the first answer to each question.</summary>
        private static void Finish(TestGame game)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(0); else game.Pass();
            }
        }

        // ---------------------------------------------------------------- 1 to 25

        [Test]
        public void WillieLumpkinIsLeftAloneByWhoeverDraws([Values] bool draws)
        {
            var game = Start();
            var (willie, bear, other) = (game.Put(0, Real("Willie Lumpkin, Postman")), game.Put(1, TestGame.Bear), game.Put(0, TestGame.Bear));
            game.Fight(willie, At(1));
            game.PassAround();
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "the player who was hit is asked");
            game.Choose(draws ? 0 : 1);
            game.ResolveStack();
            Assert.That((Hand(game, 0), Hand(game, 1)), Is.EqualTo((1, draws ? 1 : 0)));

            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That((CanAttack(game, bear, At(0)), CanAttack(game, bear, At(2))), Is.EqualTo((!draws, true)));
            game.AdvanceTo(TurnStep.DeclareAttackers, 1);
            Assert.That(CanAttack(game, bear, At(0)), Is.True, "only during their next turn");
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void WillieLumpkinDrawsWhenTheOtherOneCannot()
        {
            var game = Start(2);
            var willie = game.Put(0, Real("Willie Lumpkin, Postman"));
            game.Fight(willie, At(1));
            foreach (var card in game.Player(1).Library.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            game.PassAround();
            Finish(game);
            Assert.That(Hand(game, 0), Is.EqualTo(1));
        }

        [Test]
        public void FromFatherToSonPutsTheVehicleOntoTheBattlefieldFromTheGraveyard()
        {
            var game = Start(2);
            var vehicles = Stack(game, 0, Card("Cart", "{1}", "Artifact — Vehicle", "Crew 1"), Card("Boat", "{1}", "Artifact — Vehicle", "Crew 1"));
            var spell = game.Resolve(0, Real("From Father to Son"), "CW");
            Assert.That(game.Options, Has.None.Contains("Test"));
            game.Say("Cart");
            Assert.That((vehicles[0].Zone, spell.Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard)));
            game.GiveMana(0, "CCCCWWW");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Flashback"));
            game.PassAround();
            game.Say("Boat");
            Assert.That((vehicles[1].Zone, spell.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void NexusMentalityDoesBothWithACommander()
        {
            var game = Start(2);
            var (first, second) = (game.Put(0, TestGame.Bear), game.Put(0, Rock));
            Add(game, first, CounterType.PlusOnePlusOne, 2);
            Add(game, first, "charge", 1);
            var spell = game.Put(0, Real("Nexus Mentality"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            var both = new CastSpell(0, spell.InstanceId, targets: new[] { On(first), On(second), On(second) }, modes: new[] { 0, 1 });
            game.AssertRejected(both, "");
            // "The commander you control doesn't have to be your commander."
            game.Resolve(0, Theft, "U", On(game.Put(1, Creature("Captain", "{W}", 1, 1), isCommander: true)));
            game.Submit(both);
            game.PassAround();
            Assert.That((Counters(first), Counters(second), Counters(second, "charge"), Hand(game, 0)), Is.EqualTo((0, 0, 0, 3)));
        }

        [Test]
        public void NexusMentalityDrawsForEachCounterItRemoves()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            Add(game, bear, CounterType.PlusOnePlusOne, 2);
            var spell = game.Put(0, Real("Nexus Mentality"), ZoneType.Hand);
            game.GiveMana(0, "CCCU");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bear) }, modes: new[] { 1 }));
            game.PassAround();
            Assert.That((Counters(bear), Hand(game, 0)), Is.EqualTo((0, 2)));
        }

        [TestCase(true, 5, ZoneType.Graveyard)]
        [TestCase(false, 0, ZoneType.Battlefield)]
        public void TheSerpentSocietyIsWardedWithPoison(bool pays, int poison, ZoneType zone)
        {
            var game = Start(2);
            var society = game.Put(0, Real("The Serpent Society"));
            var viper = game.Put(0, Creature("Viper", "{B}", 1, 1, "Snake", "Deathtouch"));
            var (bear, token) = (game.Put(1, TestGame.Bear), PutToken(game, 1));
            game.Pass();
            game.Cast(1, Murder, "B", On(society));
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Choose(pays ? 0 : 1);
            game.ResolveStack();
            Assert.That((game.Player(1).PoisonCounters, society.Zone), Is.EqualTo((poison, zone)));
            if (pays) return;

            game.Main(1).Main(0);
            game.Resolve(0, Murder, "B", On(viper));
            game.ResolveStack();
            Assert.That((bear.Zone, token.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)), "a nontoken creature");
        }

        [Test]
        public void LivingLaserIsCopiedForEachDiscardedCard()
        {
            var game = Start();
            var (laser, furnace) = (game.Put(0, Real("Living Laser")), game.Put(0, Furnace));
            Put(game, 0, 2, _ => Growth, ZoneType.Hand);
            for (var i = 0; i < 2; i++)
            {
                game.Use(0, furnace, "Discard");
                Finish(game);
            }
            game.Attack((laser, At(1)));
            Finish(game);
            var lasers = game.Named(0, "Living Laser");
            Assert.That(lasers.Count, Is.EqualTo(3), "legendary only once");
            Assert.That(lasers.All(l => l.IsTapped && IsAttacking(game, l)), Is.True);
            Assert.That(lasers.Count(l => l.Effective.HasType("Legendary")), Is.EqualTo(1));
            game.AdvanceTo(TurnStep.EndStep);
            Finish(game);
            Assert.That(game.Named(0, "Living Laser"), Is.EqualTo(new[] { laser }));
        }

        [Test]
        public void WoodworkProdigyIsPreparedAgainInEachUpkeep()
        {
            var game = Start(2);
            var prodigy = game.Put(0, Faces("Woodwork Prodigy"));
            Assert.That(prodigy.IsPrepared, Is.False);
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(prodigy.IsPrepared, Is.True);
            game.Main(0);
            var copy = game.State.GetCard(prodigy.PreparedCopyId.Value);
            game.GiveMana(0, "CCR");
            game.Submit(new CastSpell(0, copy.InstanceId, faceIndex: 1));
            Assert.That(prodigy.IsPrepared, Is.False, "as it is cast");
            game.PassAround();
            var heartwood = game.Named(0, "Heartwood").Single();
            Assert.That((heartwood.IsToken, heartwood.Effective.Colors.Count, heartwood.Effective.HasType("Heartwood")), Is.EqualTo((true, 2, true)));
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Count(a => a.CardId == heartwood.InstanceId), Is.EqualTo(2), "red or green");
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(prodigy.IsPrepared, Is.True);
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.Stack, Is.Empty, "it is prepared already");
        }

        [Test]
        public void StuckInSummonersSanctumStopsAPermanent()
        {
            var game = Start(2);
            var elf = game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf", "{T}: Add {G}.\n{0}: You gain 1 life."));
            game.Resolve(0, Real("Stuck in Summoner's Sanctum"), "CCU", On(elf));
            game.ResolveStack();
            Assert.That(elf.IsTapped, Is.True);
            game.Main(1);
            Assert.That((elf.IsTapped, CanUse(game, 1, elf)), Is.EqualTo((true, false)));
            Effects(game).SetTapped(elf.InstanceId, false);
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<TapForMana>().Any(a => a.CardId == elf.InstanceId), Is.False, "mana abilities are activated, too");
        }

        [Test]
        public void TheLunarWhalePlaysTheTopCardAfterAnAttack()
        {
            var game = Start(2);
            var (whale, pilot) = (game.Put(0, Real("The Lunar Whale")), game.Put(0, Creature("Pilot", "{W}", 1, 1)));
            var cards = Stack(game, 0, Land(), TestGame.Bear);
            game.GiveMana(0, "CG");
            Assert.That(CanPlay(game, 0, cards[0]), Is.False);
            game.Use(0, whale, "Crew");
            Finish(game);
            game.Fight(whale, At(1));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(pilot.IsTapped, Is.True);
            game.Submit(new PlayLand(0, cards[0].InstanceId));
            game.GiveMana(0, "CG");
            Assert.That(CanPlay(game, 0, cards[1]), Is.True);
            game.Main(1).Main(0);
            Assert.That(CanPlay(game, 0, game.Player(0).Library[0]), Is.False, "only this turn");
        }

        [Test]
        public void WayOfTheMindSculptorDrawsForTwoOrMoreCounters()
        {
            var game = Start(2);
            game.Resolve(0, Real("Way of the Mind Sculptor"), "CCCCU");
            game.ResolveStack();
            var jace = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((Counters(jace, CounterType.Loyalty), jace.Effective.HasType("Jace")), Is.EqualTo((5, true)));
            game.Use(0, jace, "Surveil");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "only one counter was removed");
            Finish(game);
            Assert.That(Hand(game, 0), Is.EqualTo(0));
            game.Main(1).Main(0);
            var before = Hand(game, 0);
            game.Use(0, jace, "Draw a card");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.PassAround();
            Assert.That(Hand(game, 0) - before, Is.EqualTo(1), "\"You will draw the card before the loyalty ability that you activated resolves.\"");
            game.ResolveStack();
            Assert.That((Hand(game, 0) - before, Counters(jace, CounterType.Loyalty)), Is.EqualTo((2, 1)));
        }

        [Test]
        public void BaronHelmutZemoCopiesBlackCards()
        {
            var game = Start(2);
            var zemo = game.Put(0, Real("Baron Helmut Zemo"));
            var cards = Put(game, 0, 4, i => Card("Curse " + i, "{B}{B}{B}", "Sorcery", "Each opponent loses 1 life."), ZoneType.Graveyard);
            game.Put(0, Card("Hybrid", "{B/R}{B/R}", "Sorcery", "Each opponent loses 10 life."), ZoneType.Graveyard);
            game.Attack((zemo, At(1)));
            Assert.That(CanUse(game, 0, zemo, "Exile any number"), Is.False, "14 symbols are not enough");
            game.Put(0, Card("Swamp Thing", "{3}{B}", "Creature — Horror", ""), ZoneType.Graveyard);
            game.Use(0, zemo, "Exile any number");
            for (var i = 0; i < 6; i++) game.Choose(0);
            Assert.That(cards.All(c => c.Zone == ZoneType.Exile), Is.True, "all of them are needed for 15");
            Finish(game);
            Assert.That((game.Player(1).Life, game.Player(0).Graveyard.Count, game.Player(0).Exile.Count - 7), Is.EqualTo((37, 0, 6)), "three copies, and the others are gone");
        }

        [TestCase("second", 1)]
        [TestCase("bottom", 0)]
        public void LostDaysLetsTheOwnerChooseThePlace(string answer, int fromTop)
        {
            var game = Start(2);
            var glow = game.Put(1, Glow);
            game.Resolve(0, Real("Lost Days"), "CCCCU", On(glow));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Choose(game.Options.FindIndex(o => o.IndexOf(answer, StringComparison.OrdinalIgnoreCase) >= 0));
            var library = game.Player(1).Library;
            Assert.That(library[answer == "bottom" ? library.Count - 1 : fromTop], Is.EqualTo(glow));
            Assert.That(game.Named(0, "Clue").Count, Is.EqualTo(1));
        }

        [Test]
        public void InvisibleWomanCreatesOneWallForAllCountersOfAMoment()
        {
            var game = Start(2);
            var (sue, heroes) = (game.Put(0, Real("Invisible Woman, Sue Storm")), Put(game, 0, 2, i => Creature("Hero " + i, "{W}", 2, 2, "Hero")));
            game.Resolve(0, Card("Rally", "{W}", "Instant", "Put a +1/+1 counter on each creature you control."), "W");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1), "one or more counters on one or more Heroes are one event");
            game.ResolveStack();
            game.Choose(0);
            game.ResolveStack();
            var wall = game.Named(0, "Wall").Single();
            Assert.That((wall.Power, wall.Toughness, wall.Effective.Colors.Count, wall.HasKeyword(Keyword.Defender)), Is.EqualTo((0, 4, 0, true)));
            Assert.That(heroes.All(h => Counters(h) == 1) && Counters(sue) == 1, Is.True);

            var pump = Card("Praise", "{W}", "Instant", "Put a +1/+1 counter on target creature.");
            game.Resolve(0, pump, "W", On(sue));
            Assert.That(game.State.Stack, Is.Empty, "other Heroes");
            game.Resolve(0, pump, "W", On(game.Put(0, TestGame.Bear)));
            Assert.That(game.State.Stack, Is.Empty, "a Bear is no Hero");
            game.Pass();
            game.Resolve(1, pump, "W", On(heroes[0]));
            Assert.That(game.State.Stack, Is.Empty, "you have to put them");
        }

        [Test]
        public void ChoraleOfTheVoidPutsACreatureIntoTheAttack()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            var dead = game.Put(1, Creature("Knight", "{W}", 3, 3, "Knight", "Whenever this creature attacks, you gain 5 life."), ZoneType.Graveyard);
            var other = game.Put(2, Creature("Elf", "{G}", 1, 1, "Elf"), ZoneType.Graveyard);
            var chorale = game.Resolve(0, Real("Chorale of the Void"), "CCCB", On(bear));
            game.Attack((bear, At(1)));
            Assert.That(game.State.Stack.Single().Targets, Is.EqualTo(new[] { On(dead) }), "from the defending player's graveyard");
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null, "you choose whom it attacks");
            Assert.That(game.Options.Count, Is.EqualTo(3));
            game.Choose(2);
            game.ResolveStack();
            Assert.That((dead.ControllerId, dead.IsTapped, IsAttacking(game, dead), game.Player(0).Life), Is.EqualTo((0, true, true, 40)), "it was never declared as an attacker");
            Assert.That(game.State.Combat.Attackers.Single(a => a.CardId == dead.InstanceId).Target, Is.EqualTo(At(3)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((chorale.Zone, other.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        [Test]
        public void ChoraleOfTheVoidStaysWhenANonlandPermanentLeft()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            var chorale = game.Resolve(0, Real("Chorale of the Void"), "CCCB", On(bear));
            game.Resolve(0, Murder, "B", On(game.Put(1, TestGame.Bear)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(chorale.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void TyphoidMaryIsOnlyCalmAfterADiscard()
        {
            var found = new HashSet<string>();
            for (var seed = 0; seed < 12; seed++)
            {
                var game = Start(2);
                var mary = game.Put(0, Real("Typhoid Mary, Fractured"));
                for (var i = 0; i < seed; i++) game.State.Random.Next(3);
                game.Attack((mary, At(1)));
                Assert.That(game.State.PendingChoice, Is.Null, "nobody chooses");
                game.ResolveStack();
                found.Add(game.Named(0, "Treasure").Count == 1 ? "Treasure" : Hand(game, 0) == 1 ? "card" : (game.Player(1).Life, game.Player(0).Life) == (38, 42) ? "life" : "nothing");
            }
            Assert.That(found.OrderBy(f => f), Is.EqualTo(new[] { "card", "life", "Treasure" }));

            var calm = Start(2);
            var (second, furnace) = (calm.Put(0, Real("Typhoid Mary, Fractured")), calm.Put(0, Furnace));
            calm.Put(0, Growth, ZoneType.Hand);
            calm.Use(0, furnace, "Discard");
            Finish(calm);
            calm.Attack((second, At(1)));
            Assert.That(calm.Options.Count, Is.EqualTo(3));
            calm.Choose(2);
            calm.ResolveStack();
            Assert.That(Lives(calm), Is.EqualTo(new[] { 42, 38 }));
        }

        [Test]
        public void FangComesBackOnceAsASpirit()
        {
            var game = Start(2);
            var (fang, roku) = (game.Put(0, Real("Fang, Roku's Companion")), game.Put(0, Card("Roku", "{R}", "Legendary Creature — Human Avatar")));
            Assert.That(game.State.PendingChoice, Is.Null);
            fang = game.Named(0, "Fang, Roku's Companion").Single();
            game.Resolve(0, Murder, "B", On(fang));
            game.ResolveStack();
            Assert.That((fang.Zone, fang.Effective.HasType("Spirit"), fang.Effective.HasType("Dragon")), Is.EqualTo((ZoneType.Battlefield, true, true)));
            game.Resolve(0, Murder, "B", On(fang));
            game.ResolveStack();
            Assert.That(fang.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(roku.Zone, Is.EqualTo(ZoneType.Graveyard), "0/0");
        }

        [Test]
        public void FangHelpsAnotherLegendaryCreature()
        {
            var game = Start(2);
            var fang = game.Put(0, Real("Fang, Roku's Companion"));
            var roku = game.Put(0, TestCards.WithStats(Card("Roku", "{R}", "Legendary Creature — Human Avatar"), "2", "2"));
            game.Put(0, TestGame.Bear);
            Add(game, fang, CounterType.PlusOnePlusOne, 1);
            game.Attack((fang, At(1)));
            if (game.State.PendingChoice != null) game.Say("Roku");
            game.ResolveStack();
            Assert.That((roku.Power, roku.Toughness), Is.EqualTo((7, 2)));
        }

        [Test]
        public void ArachneMakesATypeMoreExpensive()
        {
            var game = Start(2);
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Resolve(0, Real("Arachne, Psionic Weaver"), "CCW");
            Assert.That(game.Options.Any(o => o == "Creature"), Is.False, "a card type other than creature");
            foreach (var type in new[] { "Artifact", "Battle", "Enchantment", "Instant", "Planeswalker", "Sorcery" }) Assert.That(game.Options, Has.Some.EqualTo(type));
            Assert.That(game.State.PendingChoice.Shown.Select(s => s.CardId), Has.Some.EqualTo(bolt.InstanceId), "you see the hand as you choose");
            game.Say("Instant");
            game.GiveMana(0, "RG");
            var (own, growth) = (game.Put(0, Bolt, ZoneType.Hand), game.Put(0, Growth, ZoneType.Hand));
            Assert.That(FindError(game, 0, own, null, At(1)), Is.Null);
            game.Submit(new CastSpell(0, own.InstanceId, targets: new[] { At(1) }));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0), "{1}{R}");
            game.PassAround();
            game.GiveMana(0, "G");
            Assert.That(FindError(game, 0, growth), Is.Null, "a sorcery costs the same as before");
        }

        [Test]
        public void BrushOffIsCheaperAgainstInstantsAndSorceries()
        {
            var game = Start(2);
            var brush = game.Put(1, Real("Brush Off"), ZoneType.Hand);
            var growth = game.Cast(0, Growth, "G");
            game.Pass();
            game.GiveMana(1, "CU");
            Assert.That(FindError(game, 1, brush, null, On(growth)), Is.Null);
            game.Submit(new CastSpell(1, brush.InstanceId, targets: new[] { On(growth) }));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, growth.Zone), Is.EqualTo((40, ZoneType.Graveyard)));

            game = Start(2);
            brush = game.Put(1, Real("Brush Off"), ZoneType.Hand);
            var bear = game.Cast(0, TestGame.Bear, "CG");
            game.Pass();
            game.GiveMana(1, "CCU");
            Assert.That(FindError(game, 1, brush, null, On(bear)), Is.Not.Null, "{2}{U}{U}");
            game.GiveMana(1, "U");
            Assert.That(FindError(game, 1, brush, null, On(bear)), Is.Null);
        }

        [Test]
        public void AugustaExilesACardFromEachGraveyard()
        {
            var game = Start();
            var augusta = game.Put(0, Real("Augusta, Order Returned"));
            Put(game, 0, 2, _ => Growth, ZoneType.Graveyard);
            game.Put(1, Land(), ZoneType.Graveyard);
            var bear = game.Put(2, TestGame.Bear, ZoneType.Graveyard);
            game.Attack((augusta, At(1)));
            game.PassAround();
            game.Choose(0);
            Finish(game);
            Assert.That(game.State.Players.Select(p => p.Graveyard.Count), Is.EqualTo(new[] { 1, 0, 0, 0 }));
            Assert.That((bear.Zone, Counters(augusta)), Is.EqualTo((ZoneType.Exile, 2)), "two nonland cards");
        }

        [Test]
        public void PlanForAllOutcomesLetsTheOwnerChoose()
        {
            var game = Start(2);
            var rock = game.Put(1, Rock);
            game.Resolve(0, Real("Plan for All Outcomes"), "CCCU");
            game.Say("Rock");
            Assert.That(game.State.PendingChoice, Is.Null);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Choose(game.Options.FindIndex(o => o.IndexOf("bottom", StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.That(game.Player(1).Library.Last(), Is.EqualTo(rock));
            game.Resolve(0, Growth, "G");
            Assert.That(game.Player(0).Battlefield.Any(c => c.IsToken), Is.False, "it was not the first noncreature spell this turn");
            game.Main(1).Main(0);
            game.Resolve(0, TestGame.Bear, "CG");
            Assert.That(game.State.Stack, Is.Empty);
            game.Cast(0, Growth, "G");
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            game.ResolveStack();
            Assert.That(Counters(game.Player(0).Battlefield.Single(c => c.IsToken), CounterType.Loyalty), Is.EqualTo(1));
        }

        [Test]
        public void MikeyAndDonPlayTheTopOfTheLibrary()
        {
            var game = Start(2);
            game.Put(0, Real("Mikey & Don, Party Planners"));
            var cards = Stack(game, 0, Creature("Turtle", "{G}", 1, 1, "Turtle"), Card("Shuriken", "{G}", "Kindred Sorcery — Ninja", "You gain 2 life."), Land(), TestGame.Bear);
            Rich(game, 0);
            game.Submit(new CastSpell(0, cards[0].InstanceId));
            game.PassAround();
            Assert.That((cards[0].Zone, Counters(cards[0])), Is.EqualTo((ZoneType.Battlefield, 1)));
            game.Submit(new CastSpell(0, cards[1].InstanceId));
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(42));
            game.Submit(new PlayLand(0, cards[2].InstanceId));
            Assert.That(CanPlay(game, 0, cards[3]), Is.False, "a Bear");
            var hand = game.Resolve(0, Creature("Mutant", "{G}", 1, 1, "Mutant"), "G");
            Assert.That(Counters(hand), Is.EqualTo(0), "only when it is cast this way");
        }

        [Test]
        public void MomentOfReckoningUsesAModeSeveralTimes()
        {
            var game = Start(2);
            var bears = Put(game, 1, 2, i => Creature("Bear " + i, "{G}", 2, 2));
            var (angel, rock) = (game.Put(0, Creature("Angel", "{W}", 4, 4, "Angel"), ZoneType.Graveyard), game.Put(0, Rock, ZoneType.Graveyard));
            var spell = game.Put(0, Real("Moment of Reckoning"), ZoneType.Hand);
            game.GiveMana(0, "CCCWWBB");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(bears[0]), On(bears[1]), On(angel), On(rock) }, modes: new[] { 0, 0, 1, 1 }));
            game.PassAround();
            Assert.That(bears.Select(b => b.Zone).Concat(new[] { angel.Zone, rock.Zone }), Is.EqualTo(new[] { ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Battlefield }));
        }

        [Test]
        public void MentalModulationIsCheaperInYourTurn()
        {
            var game = Start(2);
            var (mine, yours, bear) = (game.Put(0, Real("Mental Modulation"), ZoneType.Hand), game.Put(1, Real("Mental Modulation"), ZoneType.Hand), game.Put(1, TestGame.Bear));
            game.GiveMana(0, "U");
            game.GiveMana(1, "U");
            Assert.That(FindError(game, 0, mine, null, On(bear)), Is.Null);
            game.Submit(new CastSpell(0, mine.InstanceId, targets: new[] { On(bear) }));
            game.PassAround();
            Assert.That((bear.IsTapped, Hand(game, 0)), Is.EqualTo((true, 1)));
            game.Pass();
            Assert.That(FindError(game, 1, yours, null, On(bear)), Is.Not.Null);
            game.GiveMana(1, "C");
            Assert.That(FindError(game, 1, yours, null, On(bear)), Is.Null);
        }

        [Test]
        public void AvatarDestinyMillsForThePowerItHad()
        {
            var game = Start(2);
            var bear = game.Put(0, TestGame.Bear);
            game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var destiny = game.Resolve(0, Real("Avatar Destiny"), "CCGG", On(bear));
            Assert.That((bear.Power, bear.Effective.HasType("Avatar"), bear.Effective.HasType("Bear")), Is.EqualTo((3, true, true)));
            var top = Stack(game, 0, Growth, Creature("Angel", "{W}", 4, 4, "Angel"), Growth, Creature("Demon", "{B}", 5, 5, "Demon"));
            game.Resolve(0, Murder, "B", On(bear));
            game.ResolveStack();
            Assert.That(game.Options.Any(o => o.Contains("Demon")), Is.False, "three cards were milled");
            game.Say("Angel");
            game.ResolveStack();
            Assert.That((destiny.Zone, top[0].Zone, top[1].Zone, top[2].Zone, top[3].Zone), Is.EqualTo((ZoneType.Hand, ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard, ZoneType.Library)));
        }

        [TestCase(6, true)]
        [TestCase(5, false)]
        public void SidequestPlayBlitzballCountsTheCombatDamageOfOnePlayer(int power, bool isWon)
        {
            var game = Start();
            var quest = game.Put(0, Faces("Sidequest: Play Blitzball"));
            var (player, other) = (game.Put(0, Creature("Tidus", "{W}", power - 2, 5, "Human")), game.Put(0, Creature("Wakka", "{W}", 1, 5, "Human")));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.Say("Tidus");
            game.ResolveStack();
            Assert.That(player.Power, Is.EqualTo(power));
            game.Attack((player, At(1)), (other, At(2)));
            for (var i = 0; i < 30 && game.State.Step != TurnStep.PostcombatMain; i++)
            {
                if (game.State.PendingChoice != null) game.Say("Tidus");
                else if (game.State.Decision == DecisionType.DeclareBlockers) game.Submit(new DeclareBlockers(game.State.DecisionPlayerId));
                else game.Pass();
            }
            Assert.That(quest.Name, Is.EqualTo(isWon ? "World Champion, Celestial Weapon" : "Sidequest: Play Blitzball"));
            Assert.That((quest.AttachedToId, player.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((isWon ? player.InstanceId : (int?)null, isWon)));
        }

        [TestCase(0, 1)]
        [TestCase(1, 0)]
        public void TheGhoulGivesRadCounters(int whom, int treasures)
        {
            var game = Start(2);
            var (ghoul, zombie) = (game.Put(0, Real("The Ghoul, Gunslinger")), game.Put(0, Creature("Zombie", "{B}", 2, 2, "Zombie")));
            foreach (var card in new[] { PutToken(game, 0, "Zombie"), game.Put(0, TestGame.Bear), game.Put(1, Creature("Mutant", "{B}", 1, 1, "Mutant")) })
            {
                game.Resolve(0, Murder, "B", On(card));
                Assert.That(game.State.PendingChoice, Is.Null, card.Name);
                Assert.That(game.State.Stack, Is.Empty, card.Name);
            }
            foreach (var card in new[] { zombie, ghoul })
            {
                game.Resolve(0, Murder, "B", On(card));
                game.Choose(ChoiceType.Target, game.Player(whom).Name);
                game.ResolveStack();
            }
            Assert.That((game.Player(whom).GetCounters(CounterType.Rad), game.Named(0, "Treasure").Count), Is.EqualTo((4, 2 * treasures)));
        }
    }
}

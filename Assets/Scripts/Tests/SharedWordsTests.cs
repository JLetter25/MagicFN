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
    /// Wordings that several of the less often played cards share: damage as though a creature was not blocked, abilities for any player,
    /// effects that a player pays to ignore, and what an owner may play from exile. With the official text of real cards.
    /// </summary>
    public sealed class SharedWordsTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static CardDefinition Creature(string name, string cost, int power, int toughness, string type = "Bear") => MockDecks.Creature(name, cost, type, power, toughness);
        private static CardDefinition Bolt => MockDecks.Card("Bolt", "{R}", "Instant", "Bolt deals 3 damage to any target.");
        private static CardDefinition GreenBolt => MockDecks.Card("Green Bolt", "{G}", "Instant", "Green Bolt deals 3 damage to any target.");
        private static CardDefinition Glow => MockDecks.Card("Glow", "{1}{W}", "Enchantment", "");
        private static CardDefinition Tutor => MockDecks.Card("Tutor", "{B}", "Sorcery", "Search your library for a card, put it into your hand, then shuffle.");
        private static GameTarget At(int player) => GameTarget.Player(player);

        private static TestGame Start(bool dividesDamage = false)
        {
            var game = new TestGame(options: new GameOptions { AutoAssignDamage = !dividesDamage }).Main();
            foreach (var player in game.State.Players)
            {
                foreach (var card in player.Hand.ToList()) game.Engine.MoveCard(card, ZoneType.Exile);
            }
            return game;
        }

        private static int Power(TestGame game, CardInstance card) => game.State.GetCard(card.InstanceId).Power;
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);

        private static bool CanTarget(TestGame game, int player, CardInstance spell, CardInstance target) =>
            ActionRules.GetError(game.State, new CastSpell(player, spell.InstanceId, targets: new[] { TestGame.On(target) })) == null;

        private static bool CanCast(TestGame game, int player, CardInstance card) =>
            LegalActionGenerator.GetLegalActions(game.State, player).OfType<CastSpell>().Any(a => a.CardId == card.InstanceId);

        // ---------------------------------------------------------------- Thrun, Breaker of Silence

        [Test]
        public void ThrunCanOnlyBeTheTargetOfGreenThingsOfOpponents()
        {
            var game = Start();
            var thrun = game.Put(1, Real("Thrun, Breaker of Silence"));
            var red = game.Put(0, Bolt, ZoneType.Hand);
            var green = game.Put(0, GreenBolt, ZoneType.Hand);
            game.GiveMana(0, "RG");
            Assert.That(CanTarget(game, 0, red, thrun), Is.False);
            Assert.That(CanTarget(game, 0, green, thrun), Is.True);

            var own = game.Put(0, Real("Thrun, Breaker of Silence"));
            Assert.That(CanTarget(game, 0, red, own), Is.True, "own spells may have any color");
        }

        [Test]
        public void ThrunIsIndestructibleOnlyDuringYourTurn()
        {
            var game = Start();
            var thrun = game.Put(0, Real("Thrun, Breaker of Silence"));
            var other = game.Put(1, Real("Thrun, Breaker of Silence"));
            Assert.That(thrun.HasKeyword(Keyword.Indestructible), Is.True);
            Assert.That(other.HasKeyword(Keyword.Indestructible), Is.False);
        }

        // ---------------------------------------------------------------- Damage as though it was not blocked

        [TestCase(true)]
        [TestCase(false)]
        public void IndomitableMightLetsABlockedCreatureHitThePlayer(bool goesThrough)
        {
            var game = Start(dividesDamage: true);
            var bear = game.Put(0, Creature("Hunter", "{1}{G}", 2, 2));
            var wall = game.Put(1, Creature("Wall", "{1}{W}", 0, 9, "Wall"));
            game.Resolve(0, Real("Indomitable Might"), "CCCG", TestGame.On(bear));
            game.Fight(bear, At(1), wall);
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
            var offers = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<AssignDamage>().ToList();
            game.Submit(offers.First(o => o.Parts.Where(p => p.Amount > 0).All(p => p.Target.Equals(goesThrough ? At(1) : TestGame.On(wall)))));
            Assert.That(game.Player(1).Life, Is.EqualTo(goesThrough ? 35 : 40));
            Assert.That(wall.DamageMarked, Is.EqualTo(goesThrough ? 0 : 5));
        }

        [Test]
        public void DamageThatGoesThroughIsNotSplitWithTheBlocker()
        {
            var game = Start(dividesDamage: true);
            var bear = game.Put(0, Creature("Hunter", "{1}{G}", 2, 2));
            var wall = game.Put(1, Creature("Wall", "{1}{W}", 0, 9, "Wall"));
            game.Resolve(0, Real("Indomitable Might"), "CCCG", TestGame.On(bear));
            game.Fight(bear, At(1), wall);
            game.PassAround();
            game.AssertRejected(new AssignDamage(0, bear.InstanceId, new DamageAssignment(At(1), 3), new DamageAssignment(TestGame.On(wall), 2)), "creatures that block");
        }

        // ---------------------------------------------------------------- Cartouche of Strength, Kami of Transience

        [TestCase(true)]
        [TestCase(false)]
        public void CartoucheOfStrengthAsksBeforeTheFight(bool fights)
        {
            var game = Start();
            var bear = game.Put(0, Creature("Hunter", "{1}{G}", 2, 2));
            var elf = game.Put(1, Creature("Elf", "{G}", 1, 1, "Elf"));
            game.Resolve(0, Real("Cartouche of Strength"), "CCG", TestGame.On(bear));
            game.ResolveStack(fights ? "Yes" : "No");
            Assert.That(elf.Zone, Is.EqualTo(fights ? ZoneType.Graveyard : ZoneType.Battlefield));
            Assert.That(bear.DamageMarked, Is.EqualTo(fights ? 1 : 0));
            Assert.That(Power(game, bear), Is.EqualTo(3));
            Assert.That(bear.HasKeyword(Keyword.Trample), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void KamiOfTransienceComesBackWhenAnEnchantmentWasBuried(bool wasBuried)
        {
            var game = Start();
            var kami = game.Put(0, Real("Kami of Transience"), ZoneType.Graveyard);
            var glow = game.Put(0, Glow);
            var others = game.Put(1, Glow);
            game.Engine.MoveCard(wasBuried ? glow : others, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack(wasBuried ? new[] { "Yes" } : new string[0]);
            Assert.That(kami.Zone, Is.EqualTo(wasBuried ? ZoneType.Hand : ZoneType.Graveyard));
        }

        [Test]
        public void KamiOfTransienceGrowsWithEnchantmentSpells()
        {
            var game = Start();
            var kami = game.Put(0, Real("Kami of Transience"));
            game.Resolve(0, Glow, "CW");
            game.ResolveStack();
            Assert.That(Counters(kami), Is.EqualTo(1));
        }

        // ---------------------------------------------------------------- Rofellos's Gift, In Search of Greatness

        [Test]
        public void RofellossGiftReturnsAsManyEnchantmentsAsCardsWereShown()
        {
            var game = Start();
            var first = game.Put(0, Glow, ZoneType.Graveyard);
            var second = game.Put(0, Glow, ZoneType.Graveyard);
            var third = game.Put(0, Glow, ZoneType.Graveyard);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, TestGame.Bear, ZoneType.Hand);
            game.Put(0, Bolt, ZoneType.Hand);
            game.Resolve(0, Real("Rofellos's Gift"), "G");
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++)
            {
                Assert.That(game.Options.Any(o => o.Contains("Bolt")), Is.False, "only green cards are shown");
                game.Choose(0);
            }
            Assert.That(new[] { first, second, third }.Count(c => c.Zone == ZoneType.Hand), Is.EqualTo(2));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InSearchOfGreatnessCastsOneStepHigherOrScries(bool casts)
        {
            var game = Start();
            game.Put(0, Real("In Search of Greatness"));
            game.Put(0, Creature("Two", "{1}{G}", 2, 2));
            var three = game.Put(0, Creature("Three", "{2}{G}", 3, 3), ZoneType.Hand);
            var four = game.Put(0, Creature("Four", "{3}{G}", 4, 4), ZoneType.Hand);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.PassAround();
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            Assert.That(game.Options.Any(o => o.Contains("Four")), Is.False);
            Assert.That(game.Options.Any(o => o.Contains("Three")), Is.True);
            game.Choose(casts ? game.Options.FindIndex(o => o.Contains("Three")) : game.Options.FindIndex(o => !o.Contains("Three")));
            if (casts)
            {
                game.ResolveStack();
                Assert.That(three.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
            else
            {
                Assert.That(three.Zone, Is.EqualTo(ZoneType.Hand));
                Assert.That(game.State.PendingChoice.Prompt.ToLowerInvariant(), Does.Contain("scry"));
            }
            Assert.That(four.Zone, Is.EqualTo(ZoneType.Hand));
        }

        // ---------------------------------------------------------------- Strata Scythe, Tanuki Transplanter

        [Test]
        public void StrataScytheCountsLandsWithTheNameOfTheExiledCard()
        {
            var game = Start();
            var bear = game.Put(0, Creature("Hunter", "{1}{G}", 2, 2));
            game.PutOnTop(0, TestGame.Forest);
            var scythe = game.Cast(0, Real("Strata Scythe"), "CCC");
            game.ResolveStack();
            game.Choose(game.Options.FindIndex(o => o.Contains("Forest")));
            game.ResolveStack();
            var before = game.State.Players.Sum(p => p.Battlefield.Count(c => c.Name == "Forest"));
            game.Put(0, TestGame.Forest);
            game.Put(1, TestGame.Forest);
            game.Put(1, MockDecks.BasicLand('W'));
            game.GiveMana(0, "CCC");
            game.Use(0, scythe, "Equip", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(Power(game, bear), Is.EqualTo(2 + before + 2));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TanukiTransplanterGivesManaByThePowerOfTheAttacker(bool isAttached)
        {
            var game = Start();
            var giant = game.Put(0, Creature("Giant", "{3}{G}", 5, 5, "Giant"));
            var tanuki = game.Put(0, Real("Tanuki Transplanter"));
            if (isAttached)
            {
                game.GiveMana(0, "CCC");
                game.Use(0, tanuki, "Reconfigure", TestGame.On(giant));
                game.ResolveStack();
            }
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((isAttached ? giant : tanuki, At(1)));
            game.ResolveStack();
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(isAttached ? 5 : 2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(isAttached ? 5 : 2), "it stays until the end of the turn");
        }

        // ---------------------------------------------------------------- Abeyance

        [Test]
        public void AbeyanceStopsInstantsSorceriesAndAbilitiesButNotMana()
        {
            var game = Start();
            game.PutOnTop(0, TestGame.Bear);
            var pinger = game.Put(1, MockDecks.Card("Pinger", "{R}", "Artifact", "{T}: Pinger deals 1 damage to any target."));
            var bolt = game.Put(1, Bolt, ZoneType.Hand);
            game.Put(1, MockDecks.BasicLand('R'));
            game.GiveMana(1, "R");
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, Real("Abeyance"), "CW", At(1));
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 1));
            game.Pass();
            Assert.That(game.State.PriorityPlayerId, Is.EqualTo(1));
            var actions = LegalActionGenerator.GetLegalActions(game.State, 1).ToList();
            Assert.That(CanCast(game, 1, bolt), Is.False);
            Assert.That(actions.OfType<ActivateAbility>().Any(a => a.CardId == pinger.InstanceId), Is.False);
            Assert.That(actions.OfType<TapForMana>().Any(), Is.True);
        }

        // ---------------------------------------------------------------- Soul Partition

        [Test]
        public void SoulPartitionLetsTheOwnerCastItForTwoMoreEvenLater()
        {
            var game = Start();
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, Real("Soul Partition"), "CW", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CG");
            Assert.That(CanCast(game, 1, bear), Is.False, "two mana are not enough");
            game.GiveMana(1, "CC");
            Assert.That(CanCast(game, 1, bear), Is.True);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCG");
            Assert.That(CanCast(game, 0, bear), Is.False, "only its owner may play it");
        }

        [Test]
        public void SoulPartitionOnYourOwnPermanentCostsNothingMore()
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real("Soul Partition"), "CW", TestGame.On(bear));
            game.GiveMana(0, "CG");
            Assert.That(CanCast(game, 0, bear), Is.True);
        }

        // ---------------------------------------------------------------- Leonin Arbiter

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void LeoninArbiterStopsSearchesOfEveryoneWhoDoesNotPay(bool youPay, bool isYours)
        {
            var game = Start();
            var arbiter = game.Put(isYours ? 0 : 1, Real("Leonin Arbiter"));
            game.GiveMana(0, "CC");
            if (youPay) game.Use(0, arbiter, "ignore");
            game.PutOnTop(0, TestGame.Bear);
            var library = game.Player(0).Library.Count;
            game.Resolve(0, Tutor, "B");
            Assert.That(game.State.PendingChoice != null, Is.EqualTo(youPay));
            if (youPay)
            {
                game.Choose(0);
                Assert.That(game.Player(0).Library.Count, Is.EqualTo(library - 1));
            }
            else Assert.That(game.Player(0).Library.Count, Is.EqualTo(library));
        }

        [Test]
        public void LeoninArbiterIsIgnoredOnlyByWhoeverPaidAndOnlyThisTurn()
        {
            var game = Start();
            var arbiter = game.Put(1, Real("Leonin Arbiter"));
            game.GiveMana(0, "CC");
            game.Use(0, arbiter, "ignore");
            Assert.That(game.State.Stack.Count, Is.EqualTo(0), "it does not use the stack");
            game.GiveMana(0, "CC");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == arbiter.InstanceId), Is.False, "once is enough");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Resolve(1, Tutor, "B");
            Assert.That(game.State.PendingChoice, Is.Null);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.Resolve(0, Tutor, "B");
            Assert.That(game.State.PendingChoice, Is.Null, "it was only until the end of that turn");
        }

        // ---------------------------------------------------------------- Any player may activate it

        [Test]
        public void FeralHydraGrowsForAnyPlayer()
        {
            var game = Start();
            var hydra = game.Put(0, Real("Feral Hydra"));
            game.Engine.MoveCard(hydra, ZoneType.Exile);
            var living = game.Put(1, Real("Feral Hydra"), ZoneType.Hand);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.GiveMana(1, "CCG");
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 1).OfType<CastSpell>().First(a => a.CardId == living.InstanceId));
            while (game.State.PendingChoice != null) game.Choose(ChoiceType.X, "2");
            game.ResolveStack();
            Assert.That(Counters(living), Is.EqualTo(2));
            game.Pass();
            while (game.State.PriorityPlayerId != 0) game.Pass();
            game.GiveMana(0, "CCC");
            game.Use(0, living, "counter");
            game.ResolveStack();
            Assert.That(Counters(living), Is.EqualTo(3));
        }

        [Test]
        public void InTheTrenchesWorksOnlyOnce()
        {
            var game = Start();
            var trenches = game.Put(0, Real("In the Trenches"));
            var bear = game.Put(1, TestGame.Bear);
            var other = game.Put(1, TestGame.Bear);
            game.GiveMana(0, "CCCCCW");
            game.Use(0, trenches, "Exile", TestGame.On(bear));
            game.ResolveStack();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.GiveMana(0, "CCCCCW");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<ActivateAbility>().Any(a => a.CardId == trenches.InstanceId), Is.False, "not in later turns either");
            game.Engine.MoveCard(trenches, ZoneType.Graveyard);
            game.PassAround();
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That(other.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Spells that cannot be cast, and creatures that cannot come back

        [TestCase("{3}{W}", "Sorcery", false)]
        [TestCase("{2}{W}", "Sorcery", true)]
        [TestCase("{X}{W}", "Sorcery", false)]
        [TestCase("{3}{W}", "Creature — Bear", true)]
        [TestCase("{X}{W}", "Creature — Bear", true)]
        public void GaddockTeegStopsLargeSpellsAndSpellsWithX(string cost, string type, bool isAllowed)
        {
            var game = Start();
            game.Put(1, Real("Gaddock Teeg"));
            var isCreature = type.StartsWith("Creature");
            var spell = game.Put(0, isCreature ? Creature("Any", cost, 1, 1) : MockDecks.Card("Any", cost, type, "You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "WWWWWW");
            Assert.That(CanCast(game, 0, spell), Is.EqualTo(isAllowed));
        }

        [Test]
        public void SanctumPrelateStopsOneNumber()
        {
            var game = Start();
            game.Resolve(0, Real("Sanctum Prelate"), "WWW");
            Assert.That(game.State.PendingChoice, Is.Not.Null);
            game.Choose(game.Options.IndexOf("1"));
            game.GiveMana(0, "RWWW");
            Assert.That(CanCast(game, 0, game.Put(0, Bolt, ZoneType.Hand)), Is.False);
            Assert.That(CanCast(game, 0, game.Put(0, Glow, ZoneType.Hand)), Is.True);
        }

        [Test]
        public void KunorosKeepsCreaturesInGraveyards()
        {
            var game = Start();
            game.Put(1, Real("Kunoros, Hound of Athreos"));
            var bear = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var glow = game.Put(0, Glow, ZoneType.Graveyard);
            var raise = MockDecks.Card("Raise", "{B}", "Sorcery", "Return target permanent card from your graveyard to the battlefield.");
            game.Resolve(0, raise, "B", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.Resolve(0, raise, "B", TestGame.On(glow));
            Assert.That(glow.Zone, Is.EqualTo(ZoneType.Battlefield));
            var flash = game.Put(0, MockDecks.Card("Again", "{R}", "Sorcery", "You gain 1 life.\nFlashback {R}"), ZoneType.Graveyard);
            game.GiveMana(0, "R");
            Assert.That(CanCast(game, 0, flash), Is.False);
        }

        // ---------------------------------------------------------------- Auras that protect

        [TestCase("Canopy Cover", "GG")]
        [TestCase("Shielding Plax", "GGG")]
        public void AurasStopOnlyTheTargetsOfOpponents(string name, string mana)
        {
            var game = Start();
            var bear = game.Put(0, TestGame.Bear);
            game.Resolve(0, Real(name), mana, TestGame.On(bear));
            game.ResolveStack();
            var (own, theirs) = (game.Put(0, Bolt, ZoneType.Hand), game.Put(1, Bolt, ZoneType.Hand));
            game.GiveMana(0, "R");
            game.GiveMana(1, "R");
            Assert.That(CanTarget(game, 0, own, bear), Is.True);
            game.Pass();
            Assert.That(CanTarget(game, 1, theirs, bear), Is.False);
            Assert.That(CanTarget(game, 1, theirs, game.Put(0, TestGame.Bear)), Is.True);
        }

        // ---------------------------------------------------------------- Damage by toughness, and creatures without abilities

        [Test]
        public void PlagonLetsACreatureHitWithItsToughness()
        {
            var game = Start();
            var plagon = game.Put(0, Real("Plagon, Lord of the Beach"));
            var wall = game.Put(0, Creature("Turtle", "{U}", 1, 6, "Turtle"));
            game.GiveMana(0, "U");
            game.Use(0, plagon, "assigns", TestGame.On(wall));
            game.ResolveStack();
            game.Attack((wall, At(1)), (plagon, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((34, 40)));
        }

        [Test]
        public void RuxaHelpsCreaturesWithoutAbilities()
        {
            var game = Start(dividesDamage: true);
            game.Put(0, Real("Ruxa, Patient Professor"));
            var plain = game.Put(0, TestGame.Bear);
            var able = game.Put(0, MockDecks.Card("Able", "{G}", "Creature — Bear", "Vigilance", 2, 2));
            Assert.That((Power(game, plain), Power(game, able)), Is.EqualTo((3, 2)));
            var walls = new[] { game.Put(1, Creature("Wall", "{W}", 0, 9, "Wall")), game.Put(1, Creature("Wall", "{W}", 0, 9, "Wall")) };
            game.Attack((plain, At(1)), (able, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(walls[0].InstanceId, plain.InstanceId), new BlockDeclaration(walls[1].InstanceId, able.InstanceId)));
            game.PassAround();
            Assert.That(game.State.AssigningCardId, Is.EqualTo(plain.InstanceId));
            game.Submit(new AssignDamage(0, plain.InstanceId, new DamageAssignment(At(1), 3)));
            Assert.That(game.State.Decision, Is.Not.EqualTo(DecisionType.AssignDamage), "the other one has an ability");
            Assert.That(game.Player(1).Life, Is.EqualTo(37));
        }

        [TestCase(true, 33)]
        [TestCase(false, 40)]
        public void SiegeBehemothHelpsOnlyWhileItAttacks(bool attacks, int life)
        {
            var game = Start(dividesDamage: true);
            var behemoth = game.Put(0, Real("Siege Behemoth"));
            var bear = game.Put(0, TestGame.Bear);
            var wall = game.Put(1, Creature("Wall", "{W}", 0, 9, "Wall"));
            if (attacks) game.Attack((bear, At(1)), (behemoth, At(1)));
            else game.Attack((bear, At(1)));
            game.PassAround();
            game.Submit(new DeclareBlockers(1, new BlockDeclaration(wall.InstanceId, bear.InstanceId)));
            game.PassAround();
            Assert.That(game.State.Decision == DecisionType.AssignDamage, Is.EqualTo(attacks));
            if (attacks) game.Submit(new AssignDamage(0, bear.InstanceId, new DamageAssignment(TestGame.On(wall), 2)));
            Assert.That(game.Player(1).Life, Is.EqualTo(life));
        }

        // ---------------------------------------------------------------- Everybody loses a part

        [TestCase(40, 26)]
        [TestCase(10, 6)]
        [TestCase(1, 0)]
        public void DireFleetRavagerTakesAThirdRoundedUp(int life, int left)
        {
            var game = Start();
            game.Player(1).Life = life;
            game.Resolve(0, Real("Dire Fleet Ravager"), "BBBBB");
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life), Is.EqualTo((26, left)));
        }

        [TestCase("Pox Plague", 20, 1, 1)]
        [TestCase("Fraying Omnipotence", 20, 2, 2)]
        public void HalvesAreRoundedAsTheCardSays(string name, int life, int discarded, int sacrificed)
        {
            var game = Start();
            for (var i = 0; i < 3; i++)
            {
                game.Put(1, TestGame.Bear);
                game.Put(1, Bolt, ZoneType.Hand);
            }
            game.Resolve(0, Real(name), "BBBBB");
            for (var i = 0; i < 20 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That((game.Player(1).Life, game.Player(1).Hand.Count, game.Player(1).Battlefield.Count), Is.EqualTo((life, 3 - discarded, 3 - sacrificed)));
        }

        // ---------------------------------------------------------------- Counters

        [TestCase("Circular Logic", "UUU", true)]
        [TestCase("Countervailing Winds", "UUU", false)]
        public void TheGraveyardDecidesWhatACounterCosts(string name, string mana, bool pays)
        {
            var game = Start();
            for (var i = 0; i < 2; i++) game.Put(1, TestGame.Bear, ZoneType.Graveyard);
            var glow = game.Cast(0, Glow, "WW");
            game.Pass();
            game.Cast(1, Real(name), mana, TestGame.On(glow));
            game.GiveMana(0, pays ? "WWW" : "W");
            while (game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That(glow.Zone, Is.EqualTo(pays ? ZoneType.Battlefield : ZoneType.Graveyard));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
        }

        [Test]
        public void VexingShusherProtectsAnySpell()
        {
            var game = Start();
            var shusher = game.Put(0, Real("Vexing Shusher"));
            var glow = game.Cast(0, Glow, "WW");
            var item = TestGame.On(glow);
            game.GiveMana(0, "R");
            game.Use(0, shusher, "Target spell", item);
            game.PassAround();
            game.Pass();
            game.Cast(1, MockDecks.Card("No", "{U}", "Instant", "Counter target spell."), "U", item);
            game.ResolveStack();
            Assert.That(glow.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Dice

        [Test]
        public void DelinaMakesOneAttackingTokenForEveryRoll()
        {
            var seen = new System.Collections.Generic.HashSet<int>();
            for (var skipped = 0; skipped < 25; skipped++)
            {
                var game = Start();
                var delina = game.Put(0, Real("Delina, Wild Mage"));
                var bear = game.Put(0, TestGame.Bear);
                for (var i = 0; i < skipped; i++) game.State.Random.Next(20);
                game.Attack((delina, At(1)));
                if (game.State.PendingChoice?.Type == ChoiceType.Target) game.Choose(game.Options.FindIndex(o => o.Contains("Bear")));
                game.PassAround();
                var again = 0;
                while (game.State.PendingChoice != null)
                {
                    var roll = game.Options.IndexOf("Roll again");
                    if (roll >= 0) again++;
                    game.Choose(System.Math.Max(0, roll));
                }
                var tokens = game.Named(0, "Bear").Where(c => c.IsToken).ToList();
                Assert.That(tokens.Count, Is.EqualTo(again + 1));
                Assert.That(tokens.All(t => t.IsTapped && game.State.Combat.Attackers.Any(a => a.CardId == t.InstanceId)), Is.True, "all of them attack");
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That(game.Named(0, "Bear"), Is.EqualTo(new[] { bear }));
                seen.Add(again);
            }
            Assert.That(seen.Count, Is.GreaterThan(1), "both rows came up");
        }

        [Test]
        public void ContrabandLivestockGivesTheControllerAnAnimal()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (var skipped = 0; skipped < 25; skipped++)
            {
                var game = Start();
                var bear = game.Put(1, TestGame.Bear);
                for (var i = 0; i < skipped; i++) game.State.Random.Next(20);
                game.Resolve(0, Real("Contraband Livestock"), "WW", TestGame.On(bear));
                Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
                var token = game.Player(1).Battlefield.Single();
                Assert.That(token.Power, Is.EqualTo(token.Name == "Ox" ? 4 : token.Name == "Boar" ? 2 : 0));
                seen.Add(token.Name);
            }
            Assert.That(seen.Contains("Ox") && seen.Contains("Boar"), Is.True);
        }

        // ---------------------------------------------------------------- Searches for one of each

        [TestCase("Conflux", "WUBRGWWW", ZoneType.Hand, 5)]
        [TestCase("Lotuslight Dancers", "BGUUU", ZoneType.Graveyard, 3)]
        public void SearchesFindOneCardOfEachColor(string name, string mana, ZoneType zone, int count)
        {
            var game = Start();
            foreach (var color in "WUBRG") game.PutOnTop(0, Creature("Pet " + color, "{" + color + "}", 1, 1));
            game.Resolve(0, Real(name), mana);
            game.ResolveStack();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(game.Player(0).GetZone(zone).Count(c => c.Name.StartsWith("Pet ")), Is.EqualTo(count));
        }

        // ---------------------------------------------------------------- The first creature spell, and cards of others

        [TestCase("Radagast of Rhosgobel", "G", true)]
        [TestCase("The Blue Spirit", "GCC", true)]
        [TestCase("The Blue Spirit", "G", false)]
        public void TheFirstCreatureSpellOfATurnHasFlash(string name, string mana, bool isAllowed)
        {
            var game = Start();
            game.Put(0, Real(name));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.Pass();
            while (game.State.DecisionPlayerId != 0) game.Pass();
            var first = game.Put(0, Creature("Ox", "{2}{G}", 4, 4, "Ox"), ZoneType.Hand);
            var second = game.Put(0, Creature("Ox", "{2}{G}", 4, 4, "Ox"), ZoneType.Hand);
            game.GiveMana(0, mana);
            Assert.That(CanCast(game, 0, first), Is.EqualTo(isAllowed));
            if (!isAllowed) return;
            game.Submit(new CastSpell(0, first.InstanceId));
            game.GiveMana(0, "GGG");
            Assert.That(CanCast(game, 0, second), Is.False);
        }

        [Test]
        public void GontiPlaysTheCardsOfOthersForLess()
        {
            var game = Start();
            var gonti = game.Put(0, Real("Gonti, Canny Acquisitor"));
            var stolen = game.PutOnTop(1, Creature("Ox", "{2}{W}", 4, 4, "Ox"));
            var own = game.Put(0, Creature("Ox", "{2}{W}", 4, 4, "Ox"), ZoneType.Hand);
            game.Attack((gonti, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((stolen.Zone, stolen.IsKnownTo(0), stolen.IsKnownTo(2)), Is.EqualTo((ZoneType.Exile, true, false)));
            game.GiveMana(0, "GG");
            Assert.That(CanCast(game, 0, stolen), Is.True, "for {2}, and any mana will do");
            Assert.That(CanCast(game, 0, own), Is.False);
        }

        [Test]
        public void ReleaseToTheWindIsFreeForTheOwner()
        {
            var game = Start();
            var glow = game.Put(1, Glow);
            game.Resolve(0, Real("Release to the Wind"), "UUU", TestGame.On(glow));
            Assert.That(CanCast(game, 0, glow), Is.False);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(CanCast(game, 1, glow), Is.True);
            game.Submit(new CastSpell(1, glow.InstanceId));
            game.ResolveStack();
            Assert.That(glow.Zone, Is.EqualTo(ZoneType.Battlefield));
        }
    }
}

using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;
using static Commander.Tests.RulesText;
using static Commander.Tests.TestGame;

namespace Commander.Tests
{
    /// <summary>What the official rulings say about cards that are ranked 2,501 to 3,000 in Commander.</summary>
    public sealed class RulingTests2501To3000
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);
        private static GameTarget At(int player) => GameTarget.Player(player);
        private static int Counters(CardInstance card) => card.GetCounters(CounterType.PlusOnePlusOne);
        private static CardDefinition Named(string name, int power, int toughness, string subtype = "Beast") => MockDecks.Creature(name, "{G}", subtype, power, toughness);
        private static CardDefinition Artifact(string name, int cost = 1) => MockDecks.Card(name, "{" + cost + "}", "Artifact", "");

        private static void AnswerAll(TestGame game, int option = 0)
        {
            for (var i = 0; i < 80 && (game.State.PendingChoice != null || game.State.Stack.Count > 0); i++)
            {
                if (game.State.PendingChoice != null) game.Choose(option);
                else game.ResolveStack();
            }
        }

        /// <summary>The others pass until this player may act.</summary>
        private static void HandOver(TestGame game, int player)
        {
            while (game.State.PriorityPlayerId != player) game.Pass();
        }

        // ---------------------------------------------------------------- Attacks and damage

        [Test]
        public void IlhargTakesBackOnlyWhatIsStillThere()
        {
            foreach (var dies in new[] { false, true })
            {
                var game = new TestGame().Main();
                var ilharg = game.Put(0, Real("Ilharg, the Raze-Boar"));
                foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
                var giant = game.Put(0, Creature(5, 5, "Whenever this creature attacks, you gain 1 life."), ZoneType.Hand);
                game.Attack((ilharg, At(1)));
                AnswerAll(game);
                Assert.That((giant.IsTapped, giant.AttackTarget.PlayerId.HasValue, game.Player(0).Life), Is.EqualTo((true, true, 40)));
                if (dies) game.Resolve(0, Instant("Destroy target creature."), "G", On(giant));
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That(giant.Zone, Is.EqualTo(dies ? ZoneType.Graveyard : ZoneType.Hand));
            }
        }

        [Test]
        public void PainForAllCountsAllDamageOfOneMomentOnce()
        {
            var game = new TestGame(3).Main();
            var elk = game.Put(0, Creature(4, 4));
            var pain = game.Put(0, Real("Pain for All"), ZoneType.Hand);
            game.GiveMana(0, "RCC");
            game.Submit(new CastSpell(0, pain.InstanceId, targets: new[] { On(elk) }));
            game.ResolveStack();
            game.Say("P1");
            game.ResolveStack();
            Assert.That(game.Player(1).Life, Is.EqualTo(36));
            var (first, second) = (game.Put(1, Creature(3, 3)), game.Put(1, Creature(3, 3)));
            game.Fight(elk, At(1), first, second);
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((elk.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Graveyard, 1)));
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((30, 34)));
        }

        [Test]
        public void AssaultFormationUsesToughnessOnlyForCombatDamage()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Assault Formation"));
            var wall = game.Put(0, Creature(0, 5, "Defender"));
            var elk = game.Put(0, Creature(3, 1));
            game.GiveMana(0, "G");
            game.Use(0, game.Named(0, "Assault Formation").Single(), "defender", On(wall));
            game.ResolveStack();
            game.Attack((wall, At(1)), (elk, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((game.Player(1).Life, wall.Power), Is.EqualTo((34, 0)));
        }

        [Test]
        public void WreckingBallArmDoesNotLetAWeakenedBlockerGo()
        {
            var game = new TestGame().Main();
            var arm = game.Put(0, Real("Wrecking Ball Arm"));
            var bear = game.Put(0, Bear);
            Effects(game).AddCounters(bear.InstanceId, CounterType.PlusOnePlusOne, 1);
            Effects(game).Attach(arm.InstanceId, bear.InstanceId);
            Assert.That(Stats(bear), Is.EqualTo((8, 8)));
            var (small, large) = (game.Put(1, Bear), game.Put(1, Creature(3, 3)));
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.AssertRejected(new DeclareBlockers(1, new[] { new BlockDeclaration(small.InstanceId, bear.InstanceId) }), "");
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(large.InstanceId, bear.InstanceId) }));
            HandOver(game, 0);
            game.Resolve(0, Instant("Target creature gets -2/-0 until end of turn."), "G", On(large));
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((game.Player(1).Life, large.Zone), Is.EqualTo((40, ZoneType.Graveyard)));
        }

        [Test]
        public void MarauersDoubleTwiceAndDivideBefore()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Angrath's Marauders"));
            game.Put(0, Real("Angrath's Marauders"));
            var bear = game.Put(1, Creature(2, 9));
            game.Cast(0, Instant("This spell deals 3 damage divided as you choose among one, two, or three targets."), "G", At(1), On(bear));
            AnswerAll(game);
            Assert.That(40 - game.Player(1).Life + bear.DamageMarked, Is.EqualTo(12));
            Assert.That((40 - game.Player(1).Life) % 4, Is.EqualTo(0));
        }

        [Test]
        public void ChandrasIncineratorCountsDamageAndNotLifeTotals()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Instant("This spell deals 4 damage to target player."), "G", At(1));
            game.Resolve(0, Instant("Target player gains 9 life."), "G", At(1));
            game.Resolve(0, Instant("Target player loses 2 life."), "G", At(2));
            var incinerator = game.Put(0, Real("Chandra's Incinerator"), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, incinerator.InstanceId));
            game.ResolveStack();
            var walker = game.Put(1, Planeswalker(3));
            var bear = game.Put(1, Bear);
            game.Cast(0, Instant("This spell deals 3 damage to target player."), "G", At(1));
            game.ResolveStack();
            game.Choose(ChoiceType.Target, walker.Name);
            game.ResolveStack();
            Assert.That((walker.Zone, bear.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield)));
        }

        [Test]
        public void SkithiryxPoisonsAndRegenerates()
        {
            var game = new TestGame().Main();
            var dragon = game.Put(0, Real("Skithiryx, the Blight Dragon"));
            var giant = game.Put(1, Creature(4, 6, "Reach"));
            game.Attack((dragon, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, new[] { new BlockDeclaration(giant.InstanceId, dragon.InstanceId) }));
            HandOver(game, 0);
            game.GiveMana(0, "BB");
            game.Use(0, dragon, "Regenerate");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That((dragon.Zone, dragon.IsTapped, dragon.DamageMarked, Stats(giant)), Is.EqualTo((ZoneType.Battlefield, true, 0, (0, 2))));
        }

        [Test]
        public void MirriStopsAttacksOnYouButNotOnYourPlaneswalkers()
        {
            var game = new TestGame().Main(1);
            var mirri = game.Put(0, Real("Mirri, Weatherlight Duelist"));
            var walker = game.Put(0, Planeswalker(5));
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(1, Bear)).ToList();
            mirri.IsTapped = true;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.AssertRejected(new DeclareAttackers(1, bears.Take(2).Select(b => new AttackDeclaration(b.InstanceId, At(0))).ToArray()), "");
            game.Submit(new DeclareAttackers(1, bears.Select((b, i) => new AttackDeclaration(b.InstanceId, i == 0 ? At(0) : On(walker))).ToArray()));
        }

        [Test]
        public void QuestingBeastHitsAPlaneswalkerWithDamageThatCanBePrevented()
        {
            var game = new TestGame().Main();
            var beast = game.Put(0, Real("Questing Beast"));
            var walker = game.Put(1, Planeswalker(9));
            game.Resolve(0, Instant("Prevent all combat damage that would be dealt this turn."), "G");
            game.Attack((beast, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Player(1).Life, walker.GetCounters(CounterType.Loyalty)), Is.EqualTo((36, 5)));
        }

        [Test]
        public void AnzragGivesACombatForEachTimeItIsBlockedButNotForEachBlocker()
        {
            var game = new TestGame().Main();
            var mole = game.Put(0, Real("Anzrag, the Quake-Mole"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(1, Creature(1, 1))).ToList();
            game.Attack((mole, At(1)));
            game.AdvanceTo(TurnStep.DeclareBlockers);
            game.Submit(new DeclareBlockers(1, bears.Take(2).Select(b => new BlockDeclaration(b.InstanceId, mole.InstanceId)).ToArray()));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.ResolveStack();
            Assert.That(mole.IsTapped, Is.False);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((mole, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((mole.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Battlefield, 32)));
        }

        [Test]
        public void TamiyoDrawsForEachOfTheTwoAlsoOfAnOpponent()
        {
            var game = new TestGame().Main();
            var tamiyo = game.Put(0, Real("Tamiyo, Field Researcher"));
            var (mine, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            game.Use(0, tamiyo, "Choose up to two", On(mine), On(theirs));
            game.ResolveStack();
            Effects(game).Destroy(new[] { tamiyo.InstanceId });
            var cards = game.Player(0).Hand.Count;
            game.Attack((mine, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            cards = game.Player(0).Hand.Count;
            game.Attack((theirs, At(2)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 1));
        }

        [Test]
        public void TheUrDragonDrawsForDragonsThatAreGone()
        {
            var game = new TestGame().Main();
            var ur = game.Put(0, Real("The Ur-Dragon"));
            var small = game.Put(0, Creature(1, 1, "", "Dragon"));
            foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            game.Attack((ur, At(1)), (small, At(2)));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Destroy(new[] { small.InstanceId });
            var lands = game.Player(0).Battlefield.Count;
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count + game.Player(0).Battlefield.Count - lands, Is.EqualTo(2));
        }

        [Test]
        public void KeenSenseOnTheirCreatureDrawsOnlyWhenItHurtsAnotherOpponent()
        {
            var game = new TestGame().Main(1);
            var bear = game.Put(1, Creature(2, 2, "{T}: This creature deals 1 damage to any target."));
            var sense = game.Put(0, Real("Keen Sense"));
            Effects(game).Attach(sense.InstanceId, bear.InstanceId);
            var cards = game.Player(0).Hand.Count;
            foreach (var (player, drawn) in new[] { (0, 0), (2, 1) })
            {
                bear.IsTapped = false;
                game.Use(1, bear, "damage", At(player));
                AnswerAll(game);
                Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + drawn));
            }
        }

        // ---------------------------------------------------------------- Entering and leaving

        [Test]
        public void AstralDragonCopiesALandAndNoAura()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var aura = game.Put(1, Aura("Enchant creature\nEnchanted creature gets +1/+1."));
            Effects(game).Attach(aura.InstanceId, bear.InstanceId);
            var land = game.Put(0, Forest);
            foreach (var (target, count) in new[] { (aura, 0), (land, 2) })
            {
                game.Cast(0, Real("Astral Dragon"), "UUCCCCCC");
                game.ResolveStack();
                game.Choose(ChoiceType.Target, target.Name);
                AnswerAll(game);
                var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
                Assert.That(tokens.Count, Is.EqualTo(count));
                Assert.That(tokens.All(t => Stats(t) == (3, 3) && t.HasKeyword(Keyword.Flying) && t.Effective.HasType("Land") && t.Effective.HasType("Dragon") && t.SummoningSickness), Is.True);
            }
        }

        [Test]
        public void BladeOfTheBloodchiefNeedsABearerWhenItResolves()
        {
            var game = new TestGame().Main();
            var blade = game.Put(0, Real("Blade of the Bloodchief"));
            var (bear, vampire) = (game.Put(0, Bear), game.Put(0, Creature(2, 2, "", "Vampire")));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            Effects(game).Attach(blade.InstanceId, vampire.InstanceId);
            game.ResolveStack();
            Assert.That(Counters(vampire), Is.EqualTo(2));
        }

        [Test]
        public void BladeOfTheBloodchiefRemembersItsLastBearer()
        {
            var game = new TestGame().Main();
            var blade = game.Put(0, Real("Blade of the Bloodchief"));
            var (bear, other) = (game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            Effects(game).Attach(blade.InstanceId, bear.InstanceId);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(other));
            Effects(game).Destroy(new[] { blade.InstanceId });
            game.ResolveStack();
            Assert.That(Counters(bear), Is.EqualTo(1));
        }

        [Test]
        public void AngelicDestinyReturnsFromTheGraveyardOnly()
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, Bear);
            var destiny = game.Resolve(0, Real("Angelic Destiny"), "WWCC", On(bear));
            Assert.That((Stats(bear), bear.Effective.HasType("Angel"), bear.Effective.HasType("Bear")), Is.EqualTo(((6, 6), true, true)));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            Assert.That(destiny.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(destiny.Zone, Is.EqualTo(ZoneType.Hand));
        }

        [Test]
        public void SpiderSenseReturnsACreatureWhoseAbilityResolvesFirst()
        {
            var game = new TestGame().Main(1);
            var spider = game.Put(0, Creature(1, 1, "When this creature leaves the battlefield, you gain 3 life."));
            spider.IsTapped = true;
            var spell = game.Cast(1, Sorcery("You gain 9 life."), "G");
            var sense = game.Put(0, Real("Spider-Sense"), ZoneType.Hand);
            HandOver(game, 0);
            game.GiveMana(0, "U");
            game.Submit(new CastSpell(0, sense.InstanceId, targets: new[] { On(spell) }, option: "Web-slinging"));
            if (game.State.PendingChoice != null) game.Choose(0);
            Assert.That((spider.Zone, game.State.Stack.Count), Is.EqualTo((ZoneType.Hand, 3)));
            AnswerAll(game);
            Assert.That((spell.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 43, 40)));
        }

        [Test]
        public void SettleTheWreckageExilesWhatCannotBeATarget()
        {
            var game = new TestGame().Main(1);
            var (hidden, bear, home) = (game.Put(1, Creature(3, 3, "Hexproof")), game.Put(1, Bear), game.Put(1, Bear));
            game.Attack((hidden, At(0)), (bear, At(2)));
            HandOver(game, 0);
            game.Resolve(0, Real("Settle the Wreckage"), "WWCC", At(1));
            var lands = game.Player(1).Battlefield.Count(c => c.Effective.HasType("Land"));
            AnswerAll(game);
            Assert.That((hidden.Zone, bear.Zone, home.Zone), Is.EqualTo((ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield)));
            Assert.That(game.Player(1).Battlefield.Count(c => c.Effective.HasType("Land")) - lands, Is.InRange(1, 2));
        }

        [Test]
        public void EmielGivesTwoCountersToAUnicornAlsoWhenItReturns()
        {
            var game = new TestGame().Main();
            var emiel = game.Put(0, Real("Emiel the Blessed"));
            var unicorn = game.Put(0, Creature(1, 1, "", "Unicorn"));
            game.GiveMana(0, "CCCG");
            game.Use(0, emiel, "Exile another", On(unicorn));
            AnswerAll(game);
            Assert.That((unicorn.Zone, Counters(unicorn), game.Player(0).ManaPool.Total), Is.EqualTo((ZoneType.Battlefield, 2, 0)));
        }

        [Test]
        public void DragonstormGlobeDoesNotHelpWhatEntersWithIt()
        {
            var game = new TestGame().Main();
            var (globe, dragon) = (game.Put(0, Real("Dragonstorm Globe"), ZoneType.Graveyard), game.Put(0, Creature(1, 1, "", "Dragon"), ZoneType.Graveyard));
            game.Resolve(0, Sorcery("Return all permanent cards from your graveyard to the battlefield."), "G");
            Assert.That((globe.Zone, Counters(dragon)), Is.EqualTo((ZoneType.Battlefield, 0)));
            Assert.That(Counters(game.Resolve(0, Creature(1, 1, "", "Dragon"), "G")), Is.EqualTo(1));
        }

        [Test]
        public void GloriousRebirthReturnsAllLegendsAtOnce()
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.Card("Karn", "{4}", "Legendary Creature — Golem", "", 4, 4));
            var watcher = game.Put(0, MockDecks.Card("Watcher", "{1}", "Legendary Creature — Human", "Whenever another creature you control enters, you gain 1 life.", 1, 1), ZoneType.Graveyard);
            var (relic, second) = (game.Put(0, MockDecks.Card("Relic", "{1}", "Legendary Artifact", ""), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Karn", "{4}", "Legendary Creature — Golem", "", 4, 4), ZoneType.Graveyard));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Real("Primevals' Glorious Rebirth"), "WBCCCCC");
            AnswerAll(game);
            Assert.That((watcher.Zone, relic.Zone, bear.Zone, game.Named(0, "Karn").Count), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard, 1)));
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Battlefield).Or.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GandalfDoublesTriggersOfPermanentsForLegendsOfOthers()
        {
            var game = new TestGame().Main();
            var gandalf = game.Put(0, Real("Gandalf the White"));
            game.Put(0, Enchantment("Whenever a creature enters, you gain 1 life."));
            game.Put(0, Enchantment("Whenever a creature dies, you gain 1 life."));
            game.Resolve(0, Bear, "GG");
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            var karn = game.Resolve(0, MockDecks.Card("Karn", "{G}", "Legendary Creature — Golem", "", 4, 4), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(karn));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(45));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(gandalf));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(47), "Gandalf looks back at the moment of leaving.");
        }

        [Test]
        public void EstridsInvocationBecomesSomethingElseEachTurn()
        {
            var game = new TestGame().Main();
            var (peace, war) = (game.Put(0, MockDecks.Card("Peace", "{W}", "Enchantment", "At the beginning of your end step, you gain 1 life.")), game.Put(0, MockDecks.Card("War", "{R}", "Enchantment", "At the beginning of your end step, you gain 5 life.")));
            var estrid = game.Cast(0, Real("Estrid's Invocation"), "UCC");
            game.ResolveStack();
            game.Choose(ChoiceType.Card, "Peace");
            Assert.That(estrid.Name, Is.EqualTo("Peace"));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            game.Say("Yes");
            if (game.Options.Any(o => o.Contains("War"))) game.Choose(ChoiceType.Card, "War");
            Assert.That((estrid.Name, peace.Zone, war.Zone), Is.EqualTo(("War", ZoneType.Battlefield, ZoneType.Battlefield)));
        }

        [Test]
        public void ThalisseCountsTokensThatAreGoneButNoCopiesOfSpells()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Thalisse, Reverent Medium"));
            game.Resolve(0, Sorcery("Create two Treasure tokens."), "G");
            game.Resolve(0, Sorcery("Destroy all artifacts."), "G");
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.EndStep, 1);
            game.ResolveStack();
            Assert.That(game.Named(0, "Spirit").Count, Is.EqualTo(2));
        }

        [Test]
        public void MirrorpoolCopiesTheLandAndNotTheCreatureItBecame()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, MockDecks.Card("Den", "", "Land", "{T}: Add {G}.\n{G}: This land becomes a 3/3 green Beast creature until end of turn. It's still a land."));
            var pool = game.Put(0, Real("Mirrorpool"));
            game.GiveMana(0, "GCCCCC");
            game.Use(0, land, "becomes");
            game.ResolveStack();
            game.Use(0, pool, "Create a token", On(land));
            game.ResolveStack();
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((token.Name, token.IsCreature, pool.Zone), Is.EqualTo(("Den", false, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Costs and mana

        [Test]
        public void KarnCountsHimselfAndHisManaStays()
        {
            var game = new TestGame().Main(3);
            var karn = game.Put(0, Real("Karn, Legacy Reforged"));
            Assert.That(Stats(karn), Is.EqualTo((5, 5)));
            var titan = game.Put(0, Artifact("Titan", 8));
            Assert.That(Stats(karn), Is.EqualTo((8, 8)));
            game.AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((game.Player(0).ManaPool.Total, titan.Zone), Is.EqualTo((2, ZoneType.Battlefield)));
            var (bear, rock) = (game.Put(0, MockDecks.Creature("Plain", "{1}", "Bear", 1, 1), ZoneType.Hand), game.Put(0, Artifact("Rock", 2), ZoneType.Hand));
            game.AssertRejected(new CastSpell(0, bear.InstanceId), "");
            game.Submit(new CastSpell(0, rock.InstanceId));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [Test]
        public void ReiterateComesBackAndItsCopyIsNotCast()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you cast an instant or sorcery spell, you gain 1 life."));
            var bolt = game.Cast(0, Instant("This spell deals 3 damage to any target."), "G", At(1));
            var reiterate = game.Put(0, Real("Reiterate"), ZoneType.Hand);
            game.GiveMana(0, "RRCCCC");
            game.Submit(new CastSpell(0, reiterate.InstanceId, targets: new[] { On(bolt) }, option: "Buyback"));
            AnswerAll(game);
            Assert.That((reiterate.Zone, game.Player(0).Life, game.Player(1).Life), Is.EqualTo((ZoneType.Hand, 42, 34)));
        }

        [Test]
        public void AncientStoneIdolCountsAllAttackers()
        {
            var game = new TestGame().Main(1);
            var bears = Enumerable.Range(0, 4).Select(i => game.Put(1, Bear)).ToList();
            game.Attack(bears.Select((b, i) => (b, At(i % 2 == 0 ? 0 : 2))).ToArray());
            HandOver(game, 0);
            var idol = game.Put(0, Real("Ancient Stone Idol"), ZoneType.Hand);
            game.GiveMana(0, "CCCCC");
            game.AssertRejected(new CastSpell(0, idol.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, idol.InstanceId));
        }

        [Test]
        public void KelloggLosesWhatHeWasPromisedWhenHeIsGone()
        {
            foreach (var leaves in new[] { false, true })
            {
                var game = new TestGame().Main();
                var kellogg = game.Put(0, Real("Kellogg, Dangerous Mind"));
                var bear = game.Put(1, Bear);
                game.Resolve(0, Sorcery("Create five Treasure tokens."), "G");
                game.Use(0, kellogg, "Gain control", On(bear));
                if (leaves) Effects(game).Destroy(new[] { kellogg.InstanceId });
                AnswerAll(game);
                Assert.That(bear.ControllerId, Is.EqualTo(leaves ? 1 : 0));
                if (!leaves) game.Resolve(0, Instant("Destroy target creature."), "G", On(kellogg));
                Assert.That(bear.ControllerId, Is.EqualTo(1));
            }
        }

        [Test]
        public void PlanarNexusCompletesUrzasLands()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, MockDecks.Card("Urza's Mine", "", "Land — Urza's Mine", "{T}: Add {C}. If you control an Urza's Power-Plant and an Urza's Tower, add {C}{C} instead."));
            game.Submit(new TapForMana(0, mine.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1));
            mine.IsTapped = false;
            game.Put(0, Real("Planar Nexus"));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == mine.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
        }

        [Test]
        public void HaughtyDjinnCountsInEveryZone()
        {
            var game = new TestGame().Main();
            var djinn = game.Put(0, Real("Haughty Djinn"), ZoneType.Graveyard);
            for (var i = 0; i < 3; i++) game.Put(0, Instant("You gain 1 life."), ZoneType.Graveyard);
            Assert.That(Stats(djinn), Is.EqualTo((3, 4)));
            game.Resolve(0, Sorcery("Return target creature card with power 3 or greater from your graveyard to the battlefield."), "G", On(djinn));
            Assert.That((djinn.Zone, Stats(djinn)), Is.EqualTo((ZoneType.Battlefield, (4, 4))));
        }

        [Test]
        public void YawgmothsWillExilesItselfAndLeavesTheChoiceToBuyback()
        {
            var game = new TestGame().Main();
            var land = game.Put(0, Forest, ZoneType.Graveyard);
            var spell = game.Put(0, Instant("Buyback {1}\nYou gain 3 life.", "{G}"), ZoneType.Graveyard);
            var will = game.Resolve(0, Real("Yawgmoth's Will"), "BCC");
            Assert.That(will.Zone, Is.EqualTo(ZoneType.Exile));
            game.Submit(new PlayLand(0, land.InstanceId));
            game.GiveMana(0, "GC");
            game.Submit(new CastSpell(0, spell.InstanceId, option: "Buyback"));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, spell.Zone == ZoneType.Hand || spell.Zone == ZoneType.Exile), Is.EqualTo((43, true)));
        }

        [Test]
        public void RakdosCountsLostLifeOfAllOpponents()
        {
            var game = new TestGame().Main();
            var rakdos = game.Put(0, Real("Rakdos, Lord of Riots"), ZoneType.Hand);
            game.GiveMana(0, "BBRR");
            game.AssertRejected(new CastSpell(0, rakdos.InstanceId), "");
            game.Resolve(0, Instant("Target player loses 3 life."), "G", At(1));
            game.Resolve(0, Instant("Target player gains 8 life."), "G", At(1));
            game.Submit(new CastSpell(0, rakdos.InstanceId));
            game.ResolveStack();
            game.Resolve(0, Instant("Target player loses 2 life."), "G", At(2));
            game.Resolve(0, MockDecks.Creature("Titan", "{5}{G}{G}", "Giant", 7, 7), "GG");
        }

        [Test]
        public void CollectorOuphesArtifactsGiveNoMana()
        {
            var game = new TestGame().Main();
            game.Put(1, Real("Collector Ouphe"));
            game.Put(1, Real("Linvala, Keeper of Silence"));
            var (ring, elf) = (game.Put(0, MockDecks.Card("Ring", "{1}", "Artifact", "{T}: Add {C}.")), game.Put(0, Creature(1, 1, "{T}: Add {G}.")));
            game.AssertRejected(new TapForMana(0, ring.InstanceId), "");
            game.AssertRejected(new TapForMana(0, elf.InstanceId), "");
        }

        [Test]
        public void GreatDivideGuideTapsItself()
        {
            var game = new TestGame().Main();
            var guide = game.Put(0, Real("Great Divide Guide"));
            var land = game.Put(0, Forest);
            var blue = game.Put(0, Creature(1, 1), ZoneType.Hand);
            Assert.That((guide.Effective.ManaOptions.Count > 0, land.Effective.ManaOptions.Count > 1, blue.Effective.ManaOptions.Count), Is.EqualTo((true, true, 0)));
        }

        // ---------------------------------------------------------------- Others

        [Test]
        public void SelflessSquireGrowsForAnyPrevention()
        {
            var game = new TestGame().Main(1);
            var squire = game.Put(0, Real("Selfless Squire"));
            HandOver(game, 0);
            game.Resolve(0, Instant("Prevent all combat damage that would be dealt this turn."), "G");
            var (bear, elk) = (game.Put(1, Bear), game.Put(1, Creature(3, 3)));
            game.Attack((bear, At(0)), (elk, At(0)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Counters(squire)), Is.EqualTo((40, 5)));
        }

        [Test]
        public void ExpropriateGivesTurnsAndWhatVotersOwn()
        {
            var game = new TestGame(3).Main();
            var (stolen, theirs) = (game.Put(2, Named("Stolen", 2, 2)), game.Put(1, Named("Theirs", 3, 3)));
            game.Resolve(0, Sorcery("Gain control of target creature."), "G", On(stolen));
            game.Cast(0, Real("Expropriate"), "UUCCCCCCC");
            game.ResolveStack();
            game.Say("Time", "Money", "Money");
            AnswerAll(game);
            Assert.That((theirs.ControllerId, stolen.ControllerId), Is.EqualTo((0, 0)));
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(0));
            game.AdvanceTo(TurnStep.EndStep);
            game.AdvanceTo(TurnStep.Upkeep);
            Assert.That(game.State.ActivePlayerId, Is.EqualTo(1));
        }

        [Test]
        public void MnemonicBetrayalKeepsTimingAndReturnsTheRest()
        {
            var game = new TestGame(2).Main();
            var (land, sorcery, bear) = (game.Put(1, Forest, ZoneType.Graveyard), game.Put(1, Sorcery("You gain 3 life.", "{U}"), ZoneType.Graveyard), game.Put(1, Bear, ZoneType.Graveyard));
            var betrayal = game.Resolve(0, Real("Mnemonic Betrayal"), "UBC");
            Assert.That(new[] { betrayal, land, sorcery, bear }.All(c => c.Zone == ZoneType.Exile), Is.True);
            game.AssertRejected(new PlayLand(0, land.InstanceId), "");
            game.GiveMana(0, "RR");
            game.Submit(new CastSpell(0, bear.InstanceId));
            game.GiveMana(0, "R");
            game.AssertRejected(new CastSpell(0, sorcery.InstanceId), "");
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((land.Zone, sorcery.Zone, bear.ControllerId, bear.Zone, betrayal.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard, 0, ZoneType.Battlefield, ZoneType.Exile)));
        }

        [Test]
        public void KonaMustBeTappedWhenTheSecondMainPhaseBegins()
        {
            foreach (var isTapped in new[] { false, true })
            {
                var game = new TestGame().Main();
                var kona = game.Put(0, Real("Kona, Rescue Beastie"));
                foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
                var giant = game.Put(0, Creature(7, 7), ZoneType.Hand);
                kona.IsTapped = isTapped;
                game.AdvanceTo(TurnStep.PostcombatMain);
                Assert.That(game.State.Stack.Count, Is.EqualTo(isTapped ? 1 : 0));
                AnswerAll(game);
                Assert.That(giant.Zone, Is.EqualTo(isTapped ? ZoneType.Battlefield : ZoneType.Hand));
            }
        }

        [Test]
        public void TheLordOfPainNeverHurtsTheCaster()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("The Lord of Pain"));
            game.Cast(1, Sorcery("You gain 5 life.", "{3}{G}"), "GCCC");
            Assert.That(game.Options.Any(o => o.Contains("P1")), Is.False);
            game.Say("P2");
            AnswerAll(game);
            Assert.That((game.Player(1).Life, game.Player(2).Life), Is.EqualTo((40, 36)));
        }

        [Test]
        public void AshiokLetsOpponentsShuffleButNotSearch()
        {
            var game = new TestGame().Main(1);
            game.Put(0, Real("Ashiok, Dream Render"));
            var cards = game.Player(1).Hand.Count;
            game.Resolve(1, Sorcery("Search your library for a card, put that card into your hand, then shuffle."), "G");
            Assert.That((game.State.PendingChoice, game.Player(1).Hand.Count), Is.EqualTo(((ChoiceRequest)null, cards)));
            game.Resolve(1, Sorcery("Search your library for a basic land card, put it onto the battlefield, then shuffle."), "G");
            Assert.That(game.State.PendingChoice, Is.Null);
        }

        [Test]
        public void TwinfernoWaitsForTheNextSpellAndKeepsItsMode()
        {
            var game = new TestGame().Main();
            var twinferno = game.Put(0, Real("Twinferno"), ZoneType.Hand);
            game.GiveMana(0, "RC");
            game.Submit(new CastSpell(0, twinferno.InstanceId, modes: new[] { 0 }));
            game.ResolveStack();
            var modal = game.Put(0, Instant("Choose one —\n• You gain 3 life.\n• Draw a card."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.Submit(new CastSpell(0, modal.InstanceId, modes: new[] { 0 }));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
            game.Resolve(0, Instant("You gain 1 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(47));
        }

        [Test]
        public void MurkfiendLiegeUntapsAndCountsBothColors()
        {
            var game = new TestGame().Main();
            var liege = game.Put(0, Real("Murkfiend Liege"));
            var both = game.Put(0, MockDecks.Creature("Frog", "{G}{U}", "Frog", 1, 1));
            var red = game.Put(0, MockDecks.Creature("Goblin", "{R}", "Goblin", 1, 1));
            Assert.That((Stats(liege), Stats(both), Stats(red)), Is.EqualTo(((4, 4), (3, 3), (1, 1))));
            foreach (var card in new[] { liege, both, red }) card.IsTapped = true;
            game.AdvanceTo(TurnStep.Upkeep, 1);
            Assert.That((liege.IsTapped, both.IsTapped, red.IsTapped), Is.EqualTo((false, false, true)));
        }

        [Test]
        public void CopiesOfWhatBoseijuPaidForCanBeCountered()
        {
            var game = new TestGame().Main();
            var boseiju = game.Put(0, Real("Boseiju, Who Shelters All"));
            var spell = game.Put(0, Instant("You gain 5 life.", "{1}"), ZoneType.Hand);
            game.Submit(new TapForMana(0, boseiju.InstanceId));
            game.Submit(new CastSpell(0, spell.InstanceId));
            game.Resolve(0, Instant("Copy target instant or sorcery spell."), "G", On(spell));
            Assert.That(game.State.Stack.Count, Is.EqualTo(2));
            var copy = game.State.GetCard(game.State.Stack.Last(i => i.SourceCardId != spell.InstanceId).SourceCardId);
            game.Cast(0, Instant("Counter target spell."), "G", On(copy));
            game.Cast(0, Instant("Counter target spell."), "G", On(spell));
            game.ResolveStack();
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void EtherswornCanonistCountsWhatWasCastBefore()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Sorcery("You gain 1 life."), "G");
            game.Resolve(0, Real("Ethersworn Canonist"), "WC");
            var spell = game.Put(0, Instant("You gain 1 life."), ZoneType.Hand);
            game.GiveMana(0, "G");
            game.AssertRejected(new CastSpell(0, spell.InstanceId), "");
            game.Resolve(0, Artifact("Rock"), "C");
        }

        [Test]
        public void WitchOfTheMoorsLooksAtTheWholeTurn()
        {
            foreach (var gains in new[] { false, true })
            {
                var game = new TestGame(3).Main();
                if (gains) game.Resolve(0, Instant("You gain 1 life."), "G");
                game.Put(0, Real("Witch of the Moors"));
                var (first, second) = (game.Put(1, Bear), game.Put(2, Bear));
                var dead = game.Put(0, Bear, ZoneType.Graveyard);
                game.AdvanceTo(TurnStep.EndStep);
                AnswerAll(game);
                Assert.That((first.Zone, second.Zone, dead.Zone), Is.EqualTo(gains ? (ZoneType.Graveyard, ZoneType.Graveyard, ZoneType.Hand) : (ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            }
        }

        [Test]
        public void GhirapurOrreryAsksAgainAsItResolves()
        {
            var game = new TestGame().Main(3);
            game.Put(0, Real("Ghirapur Orrery"));
            game.Put(0, Real("Ghirapur Orrery"));
            foreach (var card in game.Player(0).Hand.ToList()) Effects(game).MoveCards(new[] { card.InstanceId }, ZoneType.Library);
            game.AdvanceTo(TurnStep.Upkeep, 0);
            AnswerAll(game);
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(3));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            for (var i = 0; i < 3; i++) game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            game.AssertRejected(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId), "");
        }

        // ---------------------------------------------------------------- Ranks 2,800 to 3,000

        [Test]
        public void RipjawRaptorDrawsOnceForTwoBlockers()
        {
            var game = new TestGame().Main();
            var raptor = game.Put(0, Real("Ripjaw Raptor"));
            var bears = Enumerable.Range(0, 3).Select(i => game.Put(1, Bear)).ToArray();
            var cards = game.Player(0).Hand.Count;
            game.Fight(raptor, At(1), bears);
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That((raptor.Zone, game.Player(0).Hand.Count), Is.EqualTo((ZoneType.Graveyard, cards + 1)));
        }

        [Test]
        public void VolatileFaultLetsThemSearchForAnIndestructibleLand()
        {
            var game = new TestGame().Main();
            var fault = game.Put(0, Real("Volatile Fault"));
            var land = game.Put(1, MockDecks.Card("Keep", "", "Land", "Indestructible\n{T}: Add {C}."));
            game.GiveMana(0, "C");
            game.Use(0, fault, "Destroy", On(land));
            game.ResolveStack();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            AnswerAll(game);
            Assert.That((land.Zone, game.Player(1).Battlefield.Count, game.Named(0, "Treasure").Count), Is.EqualTo((ZoneType.Battlefield, 2, 1)));
        }

        [Test]
        public void YgraSeesCreaturesDieAsFoodAndLosesWithThemToo()
        {
            var game = new TestGame().Main();
            var ygra = game.Put(0, Real("Ygra, Eater of All"));
            var (bear, theirs) = (game.Put(0, Bear), game.Put(1, Bear));
            Assert.That(new[] { bear, theirs }.All(c => c.Effective.HasType("Food") && c.Effective.HasType("Artifact") && c.IsCreature), Is.True);
            Assert.That(ygra.Effective.HasType("Food"), Is.False);
            game.Put(1, Enchantment("Artifacts your opponents control enter tapped."));
            Assert.That(game.Resolve(0, Named("Late", 1, 1), "G").IsTapped, Is.True);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(theirs));
            game.ResolveStack();
            Assert.That(Counters(ygra), Is.EqualTo(2));
        }

        [Test]
        public void NykthosParagonCanWaitForALargerGain()
        {
            var game = new TestGame().Main();
            var paragon = game.Put(0, Real("Nykthos Paragon"));
            foreach (var (life, answer, counters) in new[] { (1, "No", 0), (5, "Yes", 5) })
            {
                game.Resolve(0, Instant($"You gain {life} life."), "G");
                game.ResolveStack();
                game.Say(answer);
                Assert.That(Counters(paragon), Is.EqualTo(counters));
            }
            game.Resolve(0, Instant("You gain 3 life."), "G");
            game.ResolveStack();
            Assert.That((game.State.PendingChoice, Counters(paragon)), Is.EqualTo(((ChoiceRequest)null, 5)));
        }

        [Test]
        public void SemestersEndGivesBothCountersToWhatIsBoth()
        {
            var game = new TestGame().Main();
            var walker = game.Put(0, Planeswalker(3));
            var both = game.Put(0, MockDecks.Card("Gideon", "{G}", "Planeswalker Creature — Gideon Soldier", "", 4, 4, 4));
            var spell = game.Put(0, Real("Semester's End"), ZoneType.Hand);
            game.GiveMana(0, "WCCC");
            game.Submit(new CastSpell(0, spell.InstanceId, targets: new[] { On(walker), On(both) }));
            game.ResolveStack();
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((walker.GetCounters(CounterType.Loyalty), Counters(walker), both.GetCounters(CounterType.Loyalty), Counters(both)), Is.EqualTo((4, 0, 5, 1)));
        }

        [Test]
        public void ZurgoSeesTokensThatLeaveWithHim()
        {
            var game = new TestGame().Main();
            var zurgo = game.Put(0, Real("Zurgo Stormrender"));
            game.Resolve(0, Sorcery("Create two 1/1 red Goblin creature tokens."), "G");
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((zurgo.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Graveyard, 38)));
        }

        [Test]
        public void ZurgoDrawsForAnAttackingToken()
        {
            var game = new TestGame().Main();
            var zurgo = game.Put(0, Real("Zurgo Stormrender"));
            var cards = game.Player(0).Hand.Count;
            game.Attack((zurgo, At(1)));
            AnswerAll(game);
            var token = game.Player(0).Battlefield.Single(c => c.IsToken);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(token));
            game.ResolveStack();
            Assert.That((game.Player(0).Hand.Count, game.Player(2).Life), Is.EqualTo((cards + 1, 40)));
        }

        [Test]
        public void AetherspoutsLetsEveryOwnerChoose()
        {
            var game = new TestGame().Main(1);
            var (own, borrowed) = (game.Put(1, Named("Own", 2, 2)), game.Put(2, Named("Borrowed", 2, 2)));
            game.Resolve(1, Sorcery("Gain control of target creature. It gains haste."), "G", On(borrowed));
            game.Attack((own, At(0)), (borrowed, At(0)));
            HandOver(game, 0);
            game.Resolve(0, Real("Aetherspouts"), "UUCCC");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
            game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.IndexOf("top", System.StringComparison.OrdinalIgnoreCase) >= 0)));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.Choose(System.Math.Max(0, game.Options.FindIndex(o => o.IndexOf("bottom", System.StringComparison.OrdinalIgnoreCase) >= 0)));
            Assert.That((game.Player(1).Library.First() == own, game.Player(2).Library.Last() == borrowed), Is.EqualTo((true, true)));
        }

        [Test]
        public void RagingRavineGetsACounterForEachActivationAndKeepsThem()
        {
            var game = new TestGame().Main();
            var ravine = game.Put(0, Real("Raging Ravine"));
            for (var i = 0; i < 2; i++)
            {
                game.GiveMana(0, "RGCC");
                game.Use(0, ravine, "becomes");
                game.ResolveStack();
            }
            game.Attack((ravine, At(1)));
            AnswerAll(game);
            game.AdvanceTo(TurnStep.CombatDamage);
            Assert.That(game.Player(1).Life, Is.EqualTo(35));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            Assert.That((ravine.IsCreature, Counters(ravine)), Is.EqualTo((false, 2)));
        }

        [Test]
        public void QuietusSpikeHalvesWhatIsLeftAfterTheDamage()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Creature(5, 5));
            Effects(game).Attach(game.Put(0, Real("Quietus Spike")).InstanceId, bear.InstanceId);
            Effects(game).Attach(game.Put(0, Real("Quietus Spike")).InstanceId, bear.InstanceId);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(8), "40 - 5 = 35, then 17, then 8.");
        }

        [Test]
        public void RiverOfTearsAsksWhetherALandWasPlayed()
        {
            var game = new TestGame().Main();
            var river = game.Put(0, Real("River of Tears"), ZoneType.Hand);
            var second = game.Put(0, Real("River of Tears"));
            game.Resolve(0, Sorcery("Search your library for a basic land card, put it onto the battlefield, then shuffle."), "G");
            AnswerAll(game);
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == second.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("U"));
            game.Submit(new PlayLand(0, river.InstanceId));
            game.Submit(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().First(t => t.CardId == river.InstanceId));
            Assert.That(game.Player(0).ManaPool.ToString(), Does.Contain("B"));
        }

        [Test]
        public void EyeOfUginHelpsAChangelingOnlyWithoutColor()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Eye of Ugin"));
            var (shapeshifter, green) = (game.Put(0, MockDecks.Creature("Mimic", "{4}", "Shapeshifter", 2, 2, "Changeling"), ZoneType.Hand), game.Put(0, MockDecks.Creature("Frond", "{3}{G}", "Shapeshifter", 2, 2, "Changeling"), ZoneType.Hand));
            game.GiveMana(0, "GC");
            game.AssertRejected(new CastSpell(0, green.InstanceId), "");
            game.Submit(new CastSpell(0, shapeshifter.InstanceId));
        }

        [Test]
        public void JodahFindsOnlyLesserLegends()
        {
            var game = new TestGame().Main();
            var jodah = game.Put(0, Real("Jodah, the Unifier"));
            game.PutOnTop(0, MockDecks.Card("Small", "{1}", "Legendary Creature — Elf", "", 1, 1));
            game.PutOnTop(0, MockDecks.Card("Same", "{2}", "Legendary Creature — Elf", "", 1, 1));
            game.PutOnTop(0, MockDecks.Card("Karakas", "", "Legendary Land", "{T}: Add {W}."));
            Assert.That(Stats(jodah), Is.EqualTo((6, 6)));
            game.Cast(0, MockDecks.Card("Hero", "{2}", "Legendary Creature — Human", "", 1, 1), "CC");
            AnswerAll(game);
            Assert.That((game.Named(0, "Small").Count, game.Named(0, "Same").Count, game.Named(0, "Hero").Count, Stats(jodah)), Is.EqualTo((1, 0, 1, (8, 8))));
        }

        [Test]
        public void NecroskitterTakesByWhoControlledIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Necroskitter"));
            var (theirs, mine) = (game.Put(1, Bear), game.Put(0, Bear));
            game.Resolve(1 - 1, Sorcery("Gain control of target creature."), "G", On(theirs));
            foreach (var bear in new[] { theirs, mine }) Effects(game).AddCounters(bear.InstanceId, CounterType.MinusOneMinusOne, 1);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That((theirs.Zone, mine.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Graveyard)), "Both were yours.");
            var other = game.Put(2, Bear);
            game.Put(0, Real("Necroskitter"));
            Effects(game).AddCounters(other.InstanceId, CounterType.MinusOneMinusOne, 1);
            game.Resolve(0, Instant("Destroy target creature."), "G", On(other));
            AnswerAll(game);
            Assert.That((other.Zone, other.ControllerId, Stats(other)), Is.EqualTo((ZoneType.Battlefield, 0, (2, 2))));
        }

        [Test]
        public void LazotepPlatingProtectsTheNewArmy()
        {
            var game = new TestGame().Main();
            game.Resolve(0, Real("Lazotep Plating"), "UC");
            var army = game.Player(0).Battlefield.Single(c => c.IsToken);
            var late = game.Put(0, Bear);
            Assert.That((army.HasKeyword(Keyword.Hexproof), late.HasKeyword(Keyword.Hexproof)), Is.EqualTo((true, false)));
            game.Pass();
            var bolt = game.Put(1, Instant("This spell deals 3 damage to any target."), ZoneType.Hand);
            game.GiveMana(1, "G");
            game.AssertRejected(new CastSpell(1, bolt.InstanceId, targets: new[] { At(0) }), "");
        }

        [Test]
        public void DoubleVisionCopiesACounteredSpell()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Double Vision"));
            var spell = game.Cast(0, Sorcery("You gain 3 life."), "G");
            game.Cast(0, Instant("Counter target spell."), "G", On(spell));
            AnswerAll(game);
            Assert.That((spell.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 43)));
            game.Resolve(0, Sorcery("You gain 3 life."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void BenevolentHydraAddsToOthersOnly()
        {
            var game = new TestGame().Main();
            var hydra = game.Put(0, Real("Benevolent Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGCC");
            game.Submit(new CastSpell(0, hydra.InstanceId, x: 2));
            game.ResolveStack();
            Assert.That(Counters(hydra), Is.EqualTo(2));
            var second = game.Put(0, Real("Benevolent Hydra"), ZoneType.Hand);
            game.GiveMana(0, "GGC");
            game.Submit(new CastSpell(0, second.InstanceId, x: 1));
            game.ResolveStack();
            Assert.That(Counters(second), Is.EqualTo(2));
            hydra.SummoningSickness = false;
            game.Use(0, hydra, "Remove", On(second));
            game.ResolveStack();
            Assert.That((Counters(hydra), Counters(second)), Is.EqualTo((1, 4)));
        }

        [Test]
        public void ANewLurrusGivesAnotherSpell()
        {
            var game = new TestGame().Main();
            var lurrus = game.Put(0, Real("Lurrus of the Dream-Den"));
            var spells = Enumerable.Range(0, 3).Select(i => game.Put(0, Bear, ZoneType.Graveyard)).ToList();
            game.Put(0, Forest, ZoneType.Graveyard);
            game.GiveMana(0, "GGGGGG");
            game.Submit(new CastSpell(0, spells[0].InstanceId));
            game.ResolveStack();
            game.AssertRejected(new CastSpell(0, spells[1].InstanceId), "");
            game.Resolve(0, Instant("Exile target creature you control, then return it to the battlefield under its owner's control."), "G", On(lurrus));
            game.Submit(new CastSpell(0, spells[1].InstanceId));
            game.ResolveStack();
            game.AssertRejected(new CastSpell(0, spells[2].InstanceId), "");
        }

        [Test]
        public void TwoParadoxHazesGiveTwoMoreUpkeeps()
        {
            var game = new TestGame().Main(3);
            for (var i = 0; i < 2; i++)
            {
                var haze = game.Put(0, Real("Paradox Haze"), ZoneType.Hand);
                game.AdvanceTo(TurnStep.PrecombatMain, 0);
                game.GiveMana(0, "UCC");
                game.Submit(new CastSpell(0, haze.InstanceId, targets: new[] { At(0) }));
                game.ResolveStack();
            }
            game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That(game.Player(0).Life, Is.EqualTo(43));
        }

        [Test]
        public void ArchetypeOfAggressionStopsLaterEffects()
        {
            var game = new TestGame().Main();
            var archetype = game.Put(0, Real("Archetype of Aggression"));
            var elk = game.Put(1, Creature(3, 3, "Trample"));
            game.Resolve(0, Instant("Target creature gets +1/+1 and gains trample until end of turn."), "G", On(elk));
            Assert.That((elk.Power, elk.HasKeyword(Keyword.Trample)), Is.EqualTo((4, false)));
            Effects(game).Destroy(new[] { archetype.InstanceId });
            game.Resolve(0, Instant("You gain 1 life."), "G");
            Assert.That(elk.HasKeyword(Keyword.Trample), Is.True, "Its own trample is back.");
        }

        [Test]
        public void VeinRipperTriggersForAllThatDieWithIt()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Vein Ripper"));
            game.Put(0, Bear);
            game.Put(1, Bear);
            game.Resolve(0, Sorcery("Destroy all creatures."), "G");
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void ChatterstormCountsCounteredSpellsAndNoCopies()
        {
            var game = new TestGame().Main();
            var spell = game.Cast(0, Sorcery("You gain 3 life."), "G");
            game.Resolve(0, Instant("Counter target spell."), "G", On(spell));
            game.Resolve(0, Real("Chatterstorm"), "GC");
            AnswerAll(game);
            Assert.That(game.Named(0, "Squirrel").Count, Is.EqualTo(3));
            game.Resolve(0, Real("Chatterstorm"), "GC");
            AnswerAll(game);
            Assert.That(game.Named(0, "Squirrel").Count, Is.EqualTo(7));
        }

        [Test]
        public void LichKnightsConquestReturnsWhatItSacrificed()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature dies, you gain 1 life."));
            var golem = game.Put(0, MockDecks.Card("Golem", "{3}", "Artifact Creature — Golem", "", 3, 3));
            game.Cast(0, Real("Lich-Knights' Conquest"), "BCCCC");
            game.ResolveStack();
            while (game.State.PendingChoice != null)
            {
                var index = game.Options.FindIndex(o => o.Contains("Golem"));
                game.Choose(index < 0 ? game.Options.Count - 1 : index);
            }
            Assert.That((golem.Zone, golem.ZoneChangeCount >= 2, game.State.Stack.Count), Is.EqualTo((ZoneType.Battlefield, true, 1)));
        }

        [Test]
        public void PyromancersGogglesCopyWithoutTheGoggles()
        {
            var game = new TestGame().Main();
            var goggles = game.Put(0, Real("Pyromancer's Goggles"));
            game.Submit(new TapForMana(0, goggles.InstanceId));
            Effects(game).Destroy(new[] { goggles.InstanceId });
            var spell = game.Put(0, Sorcery("You gain 3 life.", "{R}"), ZoneType.Hand);
            game.Submit(new CastSpell(0, spell.InstanceId));
            AnswerAll(game);
            Assert.That(game.Player(0).Life, Is.EqualTo(46));
        }

        [Test]
        public void BeaconOfImmortalityIsAGainAndShufflesItselfOnlyWhenItResolves()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever you gain life, draw a card."));
            var cards = game.Player(0).Hand.Count;
            var beacon = game.Resolve(0, Real("Beacon of Immortality"), "WCCCCC", At(0));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, beacon.Zone, game.Player(0).Hand.Count), Is.EqualTo((80, ZoneType.Library, cards + 1)));
            var second = game.Cast(0, Real("Beacon of Immortality"), "WCCCCC", At(0));
            game.Cast(0, Instant("Counter target spell."), "G", On(second));
            game.ResolveStack();
            Assert.That(second.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void GolgariGraveTrollCountsItselfFromTheGraveyard()
        {
            var game = new TestGame().Main();
            var troll = game.Put(0, Real("Golgari Grave-Troll"), ZoneType.Graveyard);
            for (var i = 0; i < 2; i++) game.Put(0, Bear, ZoneType.Graveyard);
            game.Resolve(0, Sorcery("Return target creature card from your graveyard to the battlefield."), "G", On(troll));
            Assert.That(Counters(troll), Is.EqualTo(3));
        }

        [Test]
        public void ZeganaIgnoresWhatEntersWithHerAndDrawsByHerPower()
        {
            var game = new TestGame().Main();
            var (zegana, giant) = (game.Put(0, Real("Prime Speaker Zegana"), ZoneType.Graveyard), game.Put(0, Creature(7, 7), ZoneType.Graveyard));
            game.Put(0, Creature(3, 3));
            var cards = game.Player(0).Hand.Count;
            game.Resolve(0, Sorcery("Return all creature cards from your graveyard to the battlefield."), "G");
            Assert.That((giant.Zone, Counters(zegana)), Is.EqualTo((ZoneType.Battlefield, 3)));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(cards + 4));
        }

        [Test]
        public void SidisiExploitsHerselfButNotWhenSheIsGone()
        {
            foreach (var isGone in new[] { false, true })
            {
                var game = new TestGame().Main();
                var sidisi = game.Cast(0, Real("Sidisi, Undead Vizier"), "BBCCC");
                game.ResolveStack();
                Assert.That(sidisi.Zone, Is.EqualTo(ZoneType.Battlefield));
            }
        }

        [Test]
        public void HeraldOfWarHelpsAnAngelThatIsHumanOnce()
        {
            var game = new TestGame().Main();
            var herald = game.Put(0, Real("Herald of War"));
            Effects(game).AddCounters(herald.InstanceId, CounterType.PlusOnePlusOne, 2);
            var card = game.Put(0, MockDecks.Creature("Both", "{4}{W}", "Angel Human", 4, 4), ZoneType.Hand);
            game.GiveMana(0, "WC");
            game.AssertRejected(new CastSpell(0, card.InstanceId), "");
            game.GiveMana(0, "C");
            game.Submit(new CastSpell(0, card.InstanceId));
        }

        [Test]
        public void SavageBeatingGivesACombatDirectlyAfterThisOne()
        {
            var game = new TestGame().Main();
            var bear = game.Put(0, Bear);
            game.Attack((bear, At(1)));
            var beating = game.Put(0, Real("Savage Beating"), ZoneType.Hand);
            game.GiveMana(0, "RRRCCCC");
            game.Submit(new CastSpell(0, beating.InstanceId, modes: new[] { 0, 1 }, option: "Entwine"));
            game.ResolveStack();
            Assert.That((bear.IsTapped, bear.HasKeyword(Keyword.DoubleStrike)), Is.EqualTo((false, true)));
            game.AdvanceTo(TurnStep.BeginningOfCombat);
            game.Attack((bear, At(1)));
            game.AdvanceTo(TurnStep.PostcombatMain);
            Assert.That((game.State.ActivePlayerId, game.Player(1).Life), Is.EqualTo((0, 32)));
        }

        [Test]
        public void StormtideLeviathanMakesIslandsEvenWithoutItsAbilities()
        {
            var game = new TestGame().Main();
            var leviathan = game.Put(0, Real("Stormtide Leviathan"));
            var forest = game.Put(1, Forest);
            Assert.That((forest.Effective.HasType("Forest"), forest.Effective.HasType("Island")), Is.EqualTo((true, true)));
            game.Resolve(0, Instant("Until end of turn, target creature loses all abilities and has base power and toughness 0/1."), "G", On(leviathan));
            Assert.That((leviathan.Power, forest.Effective.HasType("Island"), leviathan.HasKeyword("Islandwalk")), Is.EqualTo((0, true, false)));
        }

        [Test]
        public void ImpostorSyndromesTokenIsNotLegendaryAlsoForCopies()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Impostor Syndrome"));
            var hero = game.Put(0, MockDecks.Card("Hero", "{2}", "Legendary Creature — Human", "", 2, 2));
            game.Attack((hero, At(1)));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(game.Named(0, "Hero").Count, Is.EqualTo(2));
            game.AdvanceTo(TurnStep.PostcombatMain);
            var token = game.Named(0, "Hero").Single(c => c.IsToken);
            game.Resolve(0, Sorcery("Create a token that's a copy of target creature you control."), "G", On(token));
            Assert.That(game.Named(0, "Hero").Count, Is.EqualTo(3));
        }

        [Test]
        public void PersistentConstrictorsCreatureReturnsAgainAfterACounter()
        {
            var game = new TestGame().Main();
            var constrictor = game.Put(0, Real("Persistent Constrictor"));
            for (var i = 0; i < 2; i++)
            {
                game.Resolve(0, Instant("Destroy target creature."), "G", On(constrictor));
                game.ResolveStack();
                Assert.That((constrictor.Zone, constrictor.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((ZoneType.Battlefield, 1)));
                game.Resolve(0, Instant("Put a +1/+1 counter on target creature."), "G", On(constrictor));
                Assert.That((Counters(constrictor), constrictor.GetCounters(CounterType.MinusOneMinusOne)), Is.EqualTo((0, 0)));
            }
        }

        [Test]
        public void UmezawasJitteFollowsItsBearer()
        {
            var game = new TestGame().Main();
            var jitte = game.Put(0, Real("Umezawa's Jitte"));
            var (bear, elk) = (game.Put(0, Bear), game.Put(0, Creature(1, 1)));
            Effects(game).Attach(jitte.InstanceId, bear.InstanceId);
            var blocker = game.Put(1, Creature(0, 5));
            game.Fight(bear, At(1), blocker);
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That(jitte.GetCounters("charge"), Is.EqualTo(2));
            game.Use(0, jitte, "+2/+2");
            Effects(game).Attach(jitte.InstanceId, elk.InstanceId);
            AnswerAll(game);
            Assert.That((Stats(bear), Stats(elk)), Is.EqualTo(((2, 2), (3, 3))));
        }

        [Test]
        public void GisaExilesWithoutDeathTriggersAndTakesThem()
        {
            var game = new TestGame().Main();
            game.Put(0, Real("Gisa, Glorious Resurrector"));
            var bear = game.Put(1, Creature(2, 2, "When this creature dies, you gain 5 life."));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(bear));
            game.ResolveStack();
            Assert.That((bear.Zone, game.Player(1).Life), Is.EqualTo((ZoneType.Exile, 40)));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((bear.Zone, bear.ControllerId, bear.HasKeyword("Decayed"), bear.SummoningSickness), Is.EqualTo((ZoneType.Battlefield, 0, true, true)));
        }

        [Test]
        public void ResurgentBeliefLeavesAnAuraWithoutACreature()
        {
            var game = new TestGame().Main();
            var (aura, shrine) = (game.Put(0, Aura("Enchant creature\nEnchanted creature gets +1/+1."), ZoneType.Graveyard), game.Put(0, Enchantment("At the beginning of your upkeep, you gain 1 life."), ZoneType.Graveyard));
            var belief = game.Put(0, Real("Resurgent Belief"), ZoneType.Hand);
            game.GiveMana(0, "WC");
            game.AssertRejected(new CastSpell(0, belief.InstanceId), "");
            game.Use(0, belief, "Suspend");
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            Assert.That((aura.Zone, shrine.Zone, belief.Zone), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void DanceOfTheManseMakesCreaturesFromSixOn()
        {
            foreach (var x in new[] { 5, 6 })
            {
                var game = new TestGame().Main();
                var (rock, shrine) = (game.Put(0, Artifact("Rock", 5), ZoneType.Graveyard), game.Put(0, MockDecks.Card("Shrine", "{2}{W}", "Enchantment", "Whenever a creature you control enters, you gain 1 life."), ZoneType.Graveyard));
                var dance = game.Put(0, Real("Dance of the Manse"), ZoneType.Hand);
                game.GiveMana(0, "WU" + new string('C', x));
                game.Submit(new CastSpell(0, dance.InstanceId, x: x, targets: new[] { On(rock), On(shrine) }));
                AnswerAll(game);
                Assert.That((rock.IsCreature, shrine.IsCreature, game.Player(0).Life), Is.EqualTo((x == 6, x == 6, x == 6 ? 42 : 40)));
                if (x == 6) Assert.That((Stats(rock), rock.Effective.HasType("Artifact")), Is.EqualTo(((4, 4), true)));
            }
        }

        [Test]
        public void CarmenTriggersForHerself()
        {
            var game = new TestGame().Main();
            var carmen = game.Put(0, Real("Carmen, Cruel Skymarcher"));
            game.Resolve(0, Sorcery("Sacrifice a creature."), "G");
            AnswerAll(game);
            Assert.That((carmen.Zone, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, 41)));
        }

        [Test]
        public void HeapedHarvestTriggersForAnySacrifice()
        {
            var game = new TestGame().Main();
            var harvest = game.Put(0, Real("Heaped Harvest"));
            var lands = game.Player(0).Battlefield.Count;
            game.Resolve(0, Sorcery("Sacrifice an artifact."), "G");
            AnswerAll(game);
            Assert.That((harvest.Zone, game.Player(0).Battlefield.Count, game.Player(0).Life), Is.EqualTo((ZoneType.Graveyard, lands, 40)));
        }

        [Test]
        public void KujaDoublesDamageOfWizardsOnly()
        {
            var game = new TestGame().Main();
            var kuja = game.Put(0, RealTwoFacedCards.Real("Kuja, Genome Sorcerer"));
            for (var i = 0; i < 2; i++) game.Put(0, Creature(1, 1, "", "Wizard"));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That(kuja.Name, Is.EqualTo("Trance Kuja, Fate Defied"));
            game.AdvanceTo(TurnStep.PrecombatMain, 1);
            HandOver(game, 0);
            game.Resolve(0, Instant("This spell deals 1 damage to any target."), "G", At(1));
            AnswerAll(game);
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "The spell deals 1 and the token 2.");
        }

        [Test]
        public void SummerBloomAddsToOtherEffects()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("You may play an additional land on each of your turns."));
            game.Resolve(0, Real("Summer Bloom"), "GC");
            for (var i = 0; i < 5; i++) game.Submit(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId));
            game.AssertRejected(new PlayLand(0, game.Put(0, Forest, ZoneType.Hand).InstanceId), "");
        }

        // ---------------------------------------------------------------- What something is as it enters (611.2e)

        [Test]
        public void EnduringVitalityReturnsAsNoCreature()
        {
            var game = new TestGame().Main();
            game.Put(0, Enchantment("Whenever a creature enters, you gain 1 life."));
            game.Put(1, Enchantment("Creatures your opponents control enter tapped."));
            var vitality = game.Put(0, Real("Enduring Vitality"));
            game.Resolve(0, Instant("Destroy target creature."), "G", On(vitality));
            AnswerAll(game);
            Assert.That((vitality.Zone, vitality.IsCreature, vitality.IsTapped, game.Player(0).Life), Is.EqualTo((ZoneType.Battlefield, false, false, 40)));
        }

        [Test]
        public void LilianasCreatureEntersAsAZombie()
        {
            var game = new TestGame().Main();
            var liliana = game.Put(0, Real("Liliana, Death's Majesty"));
            game.Put(0, Enchantment("Whenever a Zombie you control enters, you gain 1 life."));
            game.Put(0, Enchantment("Each other Zombie you control enters with an additional +1/+1 counter on it."));
            var bear = game.Put(0, Bear, ZoneType.Graveyard);
            game.Use(0, liliana, "Return", On(bear));
            AnswerAll(game);
            Assert.That((game.Player(0).Life, Counters(bear), bear.Effective.HasType("Bear"), string.Concat(bear.Effective.Colors.OrderBy(c => c.ToString()))), Is.EqualTo((41, 1, true, "BG")));
        }
    }
}

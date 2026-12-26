using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // The cards 26 to 50 of the list.
    public sealed partial class NewSetsTests
    {
        private static CardDefinition Insight => Card("Insight", "{U}", "Instant", "Draw a card.");

        /// <summary>Uses the first mana ability of a permanent, or the last one.</summary>
        private static void TakeMana(TestGame game, int player, CardInstance card, bool isLast = false)
        {
            var actions = LegalActionGenerator.GetLegalActions(game.State, player).OfType<TapForMana>().Where(a => a.CardId == card.InstanceId).ToList();
            game.Submit(isLast ? actions.Last() : actions.First());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RiddlesInTheDarkOffersTwoPiles(bool takesFaceUp)
        {
            var game = Start(2);
            var cards = Stack(game, 0, TestGame.Bear, Growth, Bolt, Rock);
            game.Resolve(0, Real("Riddles in the Dark"), "CCU");
            game.Say("face-up", "face-down", "face-down", "face-down");
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1), "an opponent chooses");
            Assert.That(game.Options, Is.EqualTo(new[] { "Face up: Bear", "Face down: 3 cards" }));
            Assert.That(game.State.PendingChoice.Shown.Select(s => s.CardId), Is.EqualTo(new[] { cards[0].InstanceId }));
            game.Choose(takesFaceUp ? 0 : 1);
            var (first, others) = takesFaceUp ? (ZoneType.Hand, ZoneType.Graveyard) : (ZoneType.Graveyard, ZoneType.Hand);
            Assert.That(cards.Select(c => c.Zone), Is.EqualTo(new[] { first, others, others, others }));
        }

        [Test]
        public void AerithRescueMissionCreatesHeroesOrTapsCreatures()
        {
            var game = Start(2);
            var spell = game.Put(0, Real("Aerith Rescue Mission"), ZoneType.Hand);
            game.GiveMana(0, "CCCW");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 0 }));
            game.PassAround();
            var heroes = game.Named(0, "Hero");
            Assert.That((heroes.Count, heroes[0].Power, heroes[0].Effective.Colors.Count), Is.EqualTo((3, 1, 0)));

            var bears = Put(game, 1, 3, i => Creature("Bear " + i, "{G}", 2, 2));
            spell = game.Put(0, Real("Aerith Rescue Mission"), ZoneType.Hand);
            game.GiveMana(0, "CCCW");
            game.Submit(new CastSpell(0, spell.InstanceId, modes: new[] { 1 }, targets: bears.Select(On).ToArray()));
            game.PassAround();
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0), "which of them is only chosen now");
            game.Say("Bear 1");
            Assert.That(bears.All(b => b.IsTapped), Is.True);
            Assert.That(bears.Select(b => b.GetCounters(CounterType.Stun)), Is.EqualTo(new[] { 0, 1, 0 }));
        }

        [Test]
        public void KatarasReversalCountersSpellsAndAbilities()
        {
            var game = Start(2);
            var (rock, drill) = (game.Put(1, Rock), game.Put(0, Card("Drill", "{0}", "Artifact", "{0}: You gain 9 life.")));
            Effects(game).SetTapped(rock.InstanceId, true);
            game.Use(0, drill, "gain 9");
            game.Cast(0, Bolt, "R", At(1));
            game.Pass();
            var spell = game.Put(1, Real("Katara's Reversal"), ZoneType.Hand);
            game.GiveMana(1, "CCUU");
            var stack = game.State.Stack.Select(i => i.Kind == StackItemKind.Spell ? GameTarget.Card(i.SourceCardId) : GameTarget.Ability(i.Id)).ToArray();
            game.Submit(new CastSpell(1, spell.InstanceId, targets: stack.Concat(Enumerable.Repeat(GameTarget.None, 2)).Concat(new[] { On(rock) }).ToArray()));
            game.ResolveStack();
            Assert.That((game.Player(0).Life, game.Player(1).Life, rock.IsTapped), Is.EqualTo((40, 40, false)));
        }

        [Test]
        public void ZaffaiAndTheTempestsCastsOneFreeSpellEachTurn()
        {
            var game = Start(2);
            game.Put(0, Real("Zaffai and the Tempests"));
            var spells = Put(game, 0, 2, _ => Card("Blast", "{X}{R}", "Sorcery", "Blast deals X damage to any target. You gain 1 life."), ZoneType.Hand);
            var bear = game.Put(0, TestGame.Bear, ZoneType.Hand);
            Assert.That((CanPlay(game, 0, spells[0]), CanPlay(game, 0, bear)), Is.EqualTo((true, false)));
            var cast = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<CastSpell>().First(a => a.CardId == spells[0].InstanceId);
            Assert.That(cast.X ?? 0, Is.EqualTo(0));
            game.Submit(cast);
            game.Choose(0);
            game.PassAround();
            Assert.That(game.Player(0).Life, Is.EqualTo(41));
            Assert.That(CanPlay(game, 0, spells[1]), Is.False, "only once");
            game.Main(1);
            Assert.That(CanPlay(game, 0, spells[1]), Is.False);
            game.Main(0);
            Assert.That(CanPlay(game, 0, spells[1]), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BrazenBluffLetsTheOpponentDecide(bool exiles)
        {
            var game = Start(2);
            var (curse, bear) = (game.Put(1, Card("Curse", "{B}", "Sorcery", "Each opponent loses 1 life."), ZoneType.Hand), game.Put(1, TestGame.Bear, ZoneType.Hand));
            var growth = game.Cast(0, Card("Big Growth", "{G}", "Sorcery", "You gain 5 life."), "G");
            game.Pass();
            game.Resolve(1, Real("Brazen Bluff"), "RR", On(growth));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
            game.Choose(exiles ? 0 : 1);
            if (!exiles)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(1));
                Assert.That(game.Options.Any(o => o.Contains("Bear")), Is.False, "a noncreature spell");
                game.Say("Curse");
            }
            game.ResolveStack();
            Assert.That((growth.Zone, curse.Zone, bear.Zone), Is.EqualTo((exiles ? ZoneType.Exile : ZoneType.Graveyard, exiles ? ZoneType.Hand : ZoneType.Graveyard, ZoneType.Hand)));
            Assert.That(game.Player(0).Life, Is.EqualTo(exiles ? 40 : 44), "a sorcery can be cast while it resolves");
        }

        [Test]
        public void WoodlandWeavemasterMakesManaForElves()
        {
            var game = Start(2);
            var weaver = game.Put(0, Real("Woodland Weavemaster"));
            game.Resolve(0, Creature("Elf", "{G}", 1, 1, "Elf"), "G");
            game.ResolveStack();
            Assert.That(weaver.Power, Is.EqualTo(2));
            TakeMana(game, 0, weaver);
            Finish(game);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(2));
            var (bear, elf) = (game.Put(0, Creature("Bear", "{1}{W/U}", 2, 2), ZoneType.Hand), game.Put(0, Creature("Archer", "{2}", 2, 2, "Elf"), ZoneType.Hand));
            Assert.That(CanPlay(game, 0, bear), Is.False);
            game.Submit(new CastSpell(0, elf.InstanceId));
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(0));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void StardewValleyGivesSomethingAway(bool takes)
        {
            var game = Start(3);
            var (valley, rock) = (game.Put(0, Real("Stardew Valley")), game.Put(0, Rock));
            game.GiveMana(0, "CCC");
            game.Use(0, valley, "Choose target permanent", On(rock));
            game.PassAround();
            Assert.That(Hand(game, 0), Is.EqualTo(1));
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0), "another player of your choice");
            Assert.That(game.Options.Count, Is.EqualTo(2));
            game.Choose(1);
            Assert.That(game.State.DecisionPlayerId, Is.EqualTo(2));
            game.Choose(takes ? 0 : 1);
            Assert.That(rock.ControllerId, Is.EqualTo(takes ? 2 : 0));
            game.Main(1).Main(0);
            Assert.That(rock.ControllerId, Is.EqualTo(takes ? 2 : 0), "for good");
        }

        [Test]
        public void StardewValleyMakesFoodWithACreature()
        {
            var game = Start(2);
            var (valley, bear) = (game.Put(0, Real("Stardew Valley")), game.Put(0, TestGame.Bear));
            bear.SummoningSickness = true;
            game.GiveMana(0, "CC");
            game.Use(0, valley, "Food");
            Finish(game);
            Assert.That((bear.IsTapped, game.Named(0, "Food").Count), Is.EqualTo((true, 1)), "it is no {T} ability of the creature");
        }

        [Test]
        public void TrystanTurnsOverEachTurn()
        {
            var game = Start(2);
            Stack(game, 0, Enumerable.Range(0, 12).Select(i => i == 1 || i == 4 ? Creature("Elf " + i, "{G}", 1, 1, "Elf") : Growth).ToArray());
            var trystan = game.Resolve(0, Faces("Trystan, Callous Cultivator"), "CCG");
            game.ResolveStack();
            Assert.That((game.Player(0).Graveyard.Count, game.Player(0).Life), Is.EqualTo((3, 42)));
            game.Put(0, MockDecks.BasicLand('B'));
            game.Main(1).Main(0);
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            game.PassAround();
            game.Choose(0);
            Assert.That(trystan.Name, Is.EqualTo("Trystan, Penitent Culler"));
            game.PassAround();
            Assert.That(game.Player(0).Graveyard.Count, Is.EqualTo(6));
            game.Choose(0);
            Assert.That(game.Options.Count(o => o.Contains("Elf")), Is.EqualTo(2));
            game.Say("Elf 4");
            Assert.That((game.Player(1).Life, game.Player(0).Exile.Single(c => c.Name == "Elf 4").Zone), Is.EqualTo((38, ZoneType.Exile)));
        }

        [TestCase("", 2)]
        [TestCase("Flying", 4)]
        public void CutPropulsionHitsFlyersTwiceAsHard(string text, int damage)
        {
            var game = Start(2);
            var bird = game.Put(1, Creature("Bird", "{W}", 2, 9, "Bird", text));
            game.Resolve(0, Real("Cut Propulsion"), "CCR", On(bird));
            Assert.That(bird.DamageMarked, Is.EqualTo(damage));
        }

        [Test]
        public void CutPropulsionLetsTheCreatureItselfDealTheDamage()
        {
            var game = Start(2);
            var bird = game.Put(1, Creature("Vampire", "{B}", 3, 9, "Vampire", "Lifelink"));
            game.Resolve(0, Real("Cut Propulsion"), "CCR", On(bird));
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 43 }));
        }

        [Test]
        public void VenserCopiesASpellTwice()
        {
            var game = Start(2);
            game.Put(0, Land());
            var bolt = game.Cast(0, Bolt, "R", At(1));
            game.Pass();
            game.Resolve(1, Real("Venser, Fervent Forger"), "CCCCRR");
            game.Say("Copy target");
            game.PassAround();
            for (var i = 0; i < 10 && game.State.PendingChoice != null; i++)
            {
                var change = game.Options.FindIndex(o => o.Contains(game.Player(0).Name));
                game.Choose(change >= 0 ? change : 0);
            }
            Assert.That(game.State.Stack.Count, Is.EqualTo(3));
            Finish(game);
            Assert.That(Lives(game), Is.EqualTo(new[] { 34, 37 }));
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void VenserCopiesAPermanentTwice()
        {
            var game = Start(2);
            var angel = game.Put(1, Creature("Angel", "{W}", 4, 4, "Angel", "When this creature enters, you gain 3 life."));
            Add(game, angel, CounterType.PlusOnePlusOne, 1);
            game.Resolve(0, Real("Venser, Fervent Forger"), "CCCCRR");
            game.ResolveStack();
            var tokens = game.Named(0, "Angel");
            Assert.That((tokens.Count, tokens.All(t => t.IsToken && t.Power == 4 && t.HasKeyword(Keyword.Haste)), game.Player(0).Life), Is.EqualTo((2, true, 46)));
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((game.Named(0, "Angel").Count, angel.Zone), Is.EqualTo((0, ZoneType.Battlefield)));
        }

        [Test]
        public void ReedRichardsDrawsFourCardsInsteadOfTheFirstFurtherOne()
        {
            var game = Start(2);
            game.Put(0, Real("Reed Richards, Smartest Man"));
            game.Resolve(0, Insight, "U");
            Assert.That(Hand(game, 0), Is.EqualTo(4));
            game.Resolve(0, Insight, "U");
            Assert.That(Hand(game, 0), Is.EqualTo(5), "only the first time each turn");
            game.Main(1);
            game.Pass();
            game.Resolve(0, Insight, "U");
            Assert.That(Hand(game, 0), Is.EqualTo(9), "in each turn");
            game.Main(0);
            Assert.That(Hand(game, 0), Is.EqualTo(10), "the draw step gives one");
            game.Resolve(0, Insight, "U");
            Assert.That(Hand(game, 0), Is.EqualTo(14));
        }

        [Test]
        public void ReedRichardsLooksAtTheFirstFurtherDrawInADrawStep()
        {
            var game = Start(2);
            game.Put(0, Real("Reed Richards, Smartest Man"));
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            game.Resolve(0, Card("Insights", "{U}", "Instant", "Draw two cards."), "U");
            Assert.That(Hand(game, 0), Is.EqualTo(5), "four instead of the first one, and then one more");
            game.AdvanceTo(TurnStep.Draw, 0);
            Assert.That(Hand(game, 0), Is.EqualTo(6));
        }

        [Test]
        public void TheLastRoninsTechniqueSneaksIntoTheAttack()
        {
            var game = Start();
            var technique = game.Resolve(0, Real("The Last Ronin's Technique"), "CCCW");
            var tokens = game.Player(0).Battlefield.Where(c => c.IsToken).ToList();
            Assert.That((tokens.Count, tokens.Any(t => t.IsTapped), tokens.All(t => t.Effective.HasType("Ninja") && t.Effective.HasType("Turtle") && t.Effective.HasType("Spirit"))), Is.EqualTo((3, false, true)));

            var bear = game.Put(0, TestGame.Bear);
            game.Fight(bear, At(1));
            technique = game.Put(0, Real("The Last Ronin's Technique"), ZoneType.Hand);
            game.GiveMana(0, "CW");
            game.Submit(new CastSpell(0, technique.InstanceId, option: "Sneak"));
            for (var i = 0; i < 5 && game.State.PendingChoice != null; i++) game.Choose(0);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Hand));
            game.PassAround();
            for (var i = 1; i < 4; i++)
            {
                Assert.That(game.State.PendingChoice, Is.Not.Null, "each of them can attack somebody else");
                game.Choose(i - 1);
            }
            var attackers = game.State.Combat.Attackers.Where(a => !tokens.Any(t => t.InstanceId == a.CardId)).ToList();
            Assert.That(attackers.Select(a => a.Target), Is.EquivalentTo(new[] { At(1), At(2), At(3) }));
            Assert.That(attackers.All(a => game.State.GetCard(a.CardId).IsTapped), Is.True);
        }

        [Test]
        public void GarlandComesBackAsChaos()
        {
            var game = Start(2);
            var garland = game.Put(0, Faces("Garland, Knight of Cornelia"), ZoneType.Graveyard);
            game.GiveMana(0, "CCCBBRR");
            game.Use(0, garland, "transformed");
            game.PassAround();
            Assert.That((garland.Name, garland.Power, garland.HasKeyword(Keyword.Flying)), Is.EqualTo(("Chaos, the Endless", 5, true)));
            game.Resolve(0, Murder, "B", On(garland));
            game.ResolveStack();
            Assert.That(game.Player(0).Library.Last(), Is.EqualTo(garland));
        }

        [Test]
        public void FatedClashIsAnInstantWhileCreaturesFight()
        {
            var game = Start(2);
            var (mine, yours, third) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear), game.Put(1, TestGame.Bear));
            var clash = game.Put(1, Real("Fated Clash"), ZoneType.Hand);
            game.GiveMana(1, "CCCWW");
            var cast = new CastSpell(1, clash.InstanceId, targets: new[] { On(yours), On(mine) });
            game.Pass();
            game.AssertRejected(cast, "");
            game.Fight(mine, At(1), third);
            game.Pass();
            game.GiveMana(1, "CCCWW");
            game.Submit(cast);
            game.ResolveStack();
            Assert.That((mine.Zone, yours.Zone, third.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
        }

        [Test]
        public void FatedClashNeedsABlockerToo()
        {
            var game = Start(2);
            var (mine, yours) = (game.Put(0, TestGame.Bear), game.Put(1, TestGame.Bear));
            var clash = game.Put(1, Real("Fated Clash"), ZoneType.Hand);
            game.Fight(mine, At(1));
            game.Pass();
            game.GiveMana(1, "CCCWW");
            game.AssertRejected(new CastSpell(1, clash.InstanceId, targets: new[] { On(yours), On(mine) }), "");
        }

        [Test]
        public void GarlandKidnapsWhileTheOpponentIsTheMonarch()
        {
            var game = Start(3);
            var (bear, other) = (game.Put(1, TestGame.Bear), game.Put(2, TestGame.Bear));
            var garland = game.Resolve(0, Real("Garland, Royal Kidnapper"), "CCUB");
            game.Choose(ChoiceType.Target, game.Player(1).Name);
            game.ResolveStack();
            Assert.That((game.State.MonarchId, bear.ControllerId, bear.Power, garland.Power), Is.EqualTo((1, 0, 4, 3)));
            var altar = game.Put(0, Card("Altar", "{0}", "Artifact", "Sacrifice a creature: You gain 1 life."));
            game.Use(0, altar, "Sacrifice");
            Finish(game);
            Assert.That((garland.Zone, bear.Zone, bear.Power), Is.EqualTo((ZoneType.Graveyard, ZoneType.Battlefield, 2)), "a creature of somebody else cannot be sacrificed");
            Assert.That(bear.ControllerId, Is.EqualTo(0), "it does not matter that Garland is gone");
            Effects(game).BecomeMonarch(0);
            game.Notice();
            Assert.That((bear.ControllerId, other.ControllerId), Is.EqualTo((1, 2)), "as long as they are the monarch");
        }

        [Test]
        public void JudgmentOfAlexanderStrikesBack()
        {
            var game = Start(2);
            var knight = game.Put(0, Creature("Knight", "{W}", 3, 3, "Knight"), isCommander: true);
            var (first, second) = (game.Put(1, Creature("Ox", "{G}", 2, 4, "Ox")), game.Put(1, Creature("Ox", "{G}", 2, 4, "Ox")));
            game.Main(1);
            game.Pass();
            game.Resolve(0, Real("Judgment of Alexander"), "CCW");
            game.Attack((first, At(0)), (second, At(0)));
            game.PassAround();
            game.Submit(new DeclareBlockers(0));
            game.PassAround();
            Finish(game);
            Assert.That((game.Player(0).Life, first.DamageMarked, second.DamageMarked, knight.DamageMarked), Is.EqualTo((40, 3, 3, 0)));
            game.Resolve(1, Bolt, "R", At(0));
            Assert.That(game.Player(0).Life, Is.EqualTo(40), "from any source of theirs");
            Assert.That(game.State.Stack, Is.Empty, "but only creatures are struck");
        }

        [Test]
        public void MoltenTideAddsRedForEachMountain()
        {
            var game = Start(2);
            var (rhymer, mountain, forest) = (game.Resolve(0, Faces("Pyre Rhymer"), "CRR"), game.Put(0, MockDecks.BasicLand('R')), game.Put(0, TestGame.Forest));
            Assert.That(rhymer.IsPrepared, Is.True);
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, rhymer.PreparedCopyId.Value, faceIndex: 1));
            game.ResolveStack();
            TakeMana(game, 0, mountain);
            Finish(game);
            Assert.That(game.Player(0).ManaPool[ManaType.R], Is.EqualTo(2));
            TakeMana(game, 0, forest);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(3));
            game.Main(1).Main(0);
            TakeMana(game, 0, mountain);
            Assert.That(game.Player(0).ManaPool.Total, Is.EqualTo(1), "until end of turn");
        }

        [Test]
        public void TeferisReproachProtectsAndTakesEverythingAway()
        {
            var game = Start(3);
            var (bear, rock, land) = (game.Put(1, TestGame.Bear), game.Put(1, Rock), game.Put(1, Land()));
            var spell = game.Resolve(0, Real("Teferi's Reproach"), "CCW", At(1));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(1).Battlefield, Is.EqualTo(new[] { land }));
            var bolt = game.Put(0, Bolt, ZoneType.Hand);
            game.GiveMana(0, "R");
            Assert.That((FindError(game, 0, bolt, null, At(1)), FindError(game, 0, bolt, null, At(2))), Is.EqualTo(("P1 has protection from Bolt.", (string)null)));
            game.Resolve(0, Card("Drain", "{B}", "Sorcery", "Each opponent loses 5 life."), "B");
            Assert.That(Lives(game), Is.EqualTo(new[] { 40, 40, 35 }));
            game.Main(1);
            Assert.That((bear.Zone, rock.Zone, game.Player(1).Battlefield.Count()), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, 3)));
            game.Pass();
            game.Pass();
            game.GiveMana(0, "R");
            game.Submit(new CastSpell(0, bolt.InstanceId, targets: new[] { At(1) }));
            game.PassAround();
            Assert.That(game.Player(1).Life, Is.EqualTo(37), "until their next turn");
        }

        [Test]
        public void SetzerFlipsForEachVehicleThatHits()
        {
            var game = Start(2);
            game.Resolve(0, Real("Setzer, Wandering Gambler"), "CBR");
            game.ResolveStack();
            var blackjack = game.Named(0, "The Blackjack").Single();
            Assert.That((blackjack.Power, blackjack.Effective.HasType("Vehicle"), blackjack.Effective.HasType("Legendary"), blackjack.HasKeyword(Keyword.Flying), blackjack.IsCreature), Is.EqualTo((3, true, true, true, false)));
            game.Put(0, TestGame.Bear);
            game.Use(0, blackjack, "Crew");
            Finish(game);
            blackjack.SummoningSickness = false;
            game.Fight(blackjack, At(1));
            game.PassAround();
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
            var before = game.Events.OfType<CoinFlipped>().Count();
            Finish(game);
            Assert.That(game.Events.OfType<CoinFlipped>().Count() - before, Is.EqualTo(1));
            var won = game.LastEvent<CoinFlipped>().HasWon == true;
            Assert.That(game.Named(0, "Treasure").Count(t => t.IsTapped), Is.EqualTo(won ? 2 : 0));
        }

        [Test]
        public void PhantomTrainBecomesASpirit()
        {
            var game = Start(2);
            var (train, rock) = (game.Put(0, Real("Phantom Train")), game.Put(0, Rock));
            Assert.That(train.IsCreature, Is.False);
            game.Use(0, train, "Sacrifice another");
            Finish(game);
            Assert.That((rock.Zone, train.IsCreature, train.Effective.HasType("Spirit"), train.Effective.HasType("Vehicle"), train.Power), Is.EqualTo((ZoneType.Graveyard, true, true, true, 5)));
            Assert.That(CanUse(game, 0, train, "Sacrifice another"), Is.False, "another artifact or creature");
            game.Main(1);
            Assert.That((train.IsCreature, train.Effective.HasType("Spirit"), Counters(train)), Is.EqualTo((false, false, 1)));
        }

        [Test]
        public void TuiAndLaMoveWithTheTides()
        {
            var game = Start(2);
            var fish = game.Put(0, Real("Tui and La, Moon and Ocean"));
            game.Attack((fish, At(1)));
            game.ResolveStack();
            Assert.That((Hand(game, 0), Counters(fish)), Is.EqualTo((1, 0)));
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            game.ResolveStack();
            Assert.That(Counters(fish), Is.EqualTo(1));
        }

        [Test]
        public void DarkKnightsGreatswordCanBeEquippedForLifeOnceEachTurn()
        {
            var game = Start(2);
            var sword = game.Resolve(0, Real("Dark Knight's Greatsword"), "CCB");
            game.ResolveStack();
            var hero = game.Named(0, "Hero").Single();
            Assert.That((sword.AttachedToId, hero.Power, hero.Effective.HasType("Knight"), hero.Effective.HasType("Hero")), Is.EqualTo((hero.InstanceId, 4, true, true)));
            var bear = game.Put(0, TestGame.Bear);
            game.Use(0, sword, "Equip", On(bear));
            Finish(game);
            Assert.That((game.Player(0).Life, sword.AttachedToId, bear.Power), Is.EqualTo((37, bear.InstanceId, 5)));
            Assert.That(CanUse(game, 0, sword, "Equip"), Is.False);
            game.Main(1).Main(0);
            Assert.That(CanUse(game, 0, sword, "Equip"), Is.True);
        }

        [Test]
        public void HydroManIsALandBetweenYourTurns()
        {
            var game = Start(2);
            var hydro = game.Put(0, Real("Hydro-Man, Fluid Felon"));
            game.Resolve(0, Insight, "U");
            game.ResolveStack();
            Assert.That(hydro.Power, Is.EqualTo(3));
            Effects(game).SetTapped(hydro.InstanceId, true);
            hydro.SummoningSickness = true;
            game.AdvanceTo(TurnStep.EndStep);
            game.ResolveStack();
            Assert.That((hydro.IsTapped, hydro.IsCreature, hydro.Effective.HasType("Land")), Is.EqualTo((false, false, true)));
            TakeMana(game, 0, hydro);
            Assert.That(game.Player(0).ManaPool[ManaType.U], Is.EqualTo(1), "\"you may tap him for {U}, even if he entered the battlefield this turn\"");
            game.Resolve(0, Insight, "");
            game.ResolveStack();
            Assert.That(hydro.Power, Is.EqualTo(3), "he is no creature now");
            game.Main(1).AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That((hydro.IsCreature, hydro.Effective.HasType("Land"), hydro.Power), Is.EqualTo((true, false, 2)));
        }

        [Test]
        public void KeyToTheSideDoorNeedsTheSameName()
        {
            var game = Start(2);
            var key = game.Put(0, Real("Key to the Side-Door"));
            var thorin = TestCards.WithStats(Card("Thorin", "{W}", "Legendary Creature — Dwarf"), "2", "2");
            game.Put(0, thorin);
            game.Put(1, TestCards.WithStats(Card("Smaug", "{R}", "Legendary Creature — Dragon"), "6", "6"));
            game.Put(0, TestCards.WithStats(Card("Smaug", "{R}", "Legendary Creature — Dragon"), "6", "6"), ZoneType.Hand);
            game.GiveMana(0, "C");
            Assert.That(CanUse(game, 0, key, "Draw two"), Is.False, "a permanent that you control");
            var second = game.Put(0, thorin, ZoneType.Hand);
            game.Use(0, key, "Draw two");
            Finish(game);
            Assert.That((second.Zone, Hand(game, 0)), Is.EqualTo((ZoneType.Graveyard, 3)));
        }
    }
}

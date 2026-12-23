using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>The cards that are written down in <see cref="CardRegistry"/>, played in a game.</summary>
    public sealed class StapleCardTests
    {
        private static CardInstance[] PutBears(TestGame game) => Enumerable.Range(0, 4).Select(i => game.Put(i, TestGame.Bear)).ToArray();

        [Test]
        public void EveryRegisteredNameHasABehavior()
        {
            Assert.That(CardRegistry.Names, Is.Unique);
            foreach (var name in CardRegistry.Names)
            {
                var card = MockDecks.Card(name, "{1}", "Artifact", "Some text.");
                var coverage = DeckCoverageReport.Create("One card", new[] { card }).Cards.Single();
                Assert.That(coverage.IsRegistered, Is.True, name);
                Assert.That(coverage.Level, Is.EqualTo(CoverageLevel.Full), name);
            }
        }

        [Test]
        public void MockDecksWorkCompletely()
        {
            foreach (var seat in MockDecks.CreateSeats(4))
            {
                var report = DeckCoverageReport.Create(seat.Name, seat.Commanders.Concat(seat.Library));
                Assert.That(report.Summary, Is.EqualTo("100/100 Full, 0 Partial, 0 Unimplemented"));
            }
        }

        // ---------------------------------------------------------------- Answers

        [Test]
        public void SwordsToPlowsharesGivesLifeToTheController()
        {
            var game = new TestGame().Main();
            var giant = game.Put(1, MockDecks.Creature("Giant", "{G}", "Giant", 5, 5));
            game.Resolve(0, TestCards.SwordsToPlowshares, "W", TestGame.On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(1).Life, Is.EqualTo(45));
        }

        [TestCase("Yes", 1)]
        [TestCase("No", 0)]
        public void PathToExileLetsTheControllerSearch(string answer, int lands)
        {
            var game = new TestGame().Main();
            var bear = game.Put(1, TestGame.Bear);
            game.Resolve(0, TestCards.PathToExile, "W", TestGame.On(bear));
            game.Choose(ChoiceType.YesOrNo, answer, 1);
            if (game.State.PendingChoice != null) game.Choose(ChoiceType.Card, "Forest", 1);
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Exile));
            Assert.That(game.Player(1).Battlefield.Count(c => c.IsTapped), Is.EqualTo(lands));
        }

        [Test]
        public void BeastWithinDestroysAnythingAndLeavesABeast()
        {
            var game = new TestGame().Main();
            var land = game.Put(2, TestGame.Forest);
            game.Resolve(0, TestCards.BeastWithin, "GGG", TestGame.On(land));
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Graveyard));
            var beast = game.Player(2).Battlefield.Single();
            Assert.That((beast.Name, beast.Power, beast.IsToken), Is.EqualTo(("Beast", 3, true)));
        }

        [Test]
        public void ChaosWarpReplacesAPermanentWithTheTopCard()
        {
            var game = new TestGame().Main();
            var relic = game.Put(1, MockDecks.Card("Relic", "{2}", "Artifact"));
            game.Resolve(0, TestCards.ChaosWarp, "RRR", TestGame.On(relic));
            Assert.That(game.Player(1).Battlefield, Has.Count.EqualTo(1), "Every card of the library is a permanent.");
            Assert.That(game.Player(1).Library, Has.Count.EqualTo(60 - 7));
        }

        [Test]
        public void CounterspellStopsASpell()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            game.Pass();
            game.Resolve(1, TestCards.Counterspell, "UU", TestGame.On(bear));
            Assert.That(bear.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.State.Stack, Is.Empty);
            Assert.That(game.Events.OfType<StackItemRemoved>().Single().IsCountered, Is.True);
        }

        [Test]
        public void SwanSongOnlyCountersSomeSpellsAndLeavesABird()
        {
            var game = new TestGame().Main();
            var bear = game.Cast(0, TestGame.Bear, "GG");
            var bolt = game.Cast(0, TestCards.LightningBolt, "R", GameTarget.Player(1));
            game.Pass();
            var song = game.Put(1, TestCards.SwanSong, ZoneType.Hand);
            game.GiveMana(1, "U");
            game.AssertRejected(new CastSpell(1, song.InstanceId, targets: new[] { TestGame.On(bear) }), "target");
            game.Submit(new CastSpell(1, song.InstanceId, targets: new[] { TestGame.On(bolt) }));
            game.PassAround();
            Assert.That(bolt.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Battlefield.Single().HasKeyword(Keyword.Flying), Is.True);
        }

        [Test]
        public void CyclonicRiftReturnsOnePermanent()
        {
            var game = new TestGame().Main();
            var bears = PutBears(game);
            var rift = game.Put(0, TestCards.CyclonicRift, ZoneType.Hand);
            game.GiveMana(0, "UU");
            game.AssertRejected(new CastSpell(0, rift.InstanceId, targets: new[] { TestGame.On(bears[0]) }), "target");
            game.Submit(new CastSpell(0, rift.InstanceId, targets: new[] { TestGame.On(bears[1]) }));
            game.PassAround();
            Assert.That(bears.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Battlefield, ZoneType.Battlefield }));
        }

        [Test]
        public void OverloadedCyclonicRiftReturnsEverythingOfTheOthers()
        {
            var game = new TestGame().Main();
            var bears = PutBears(game);
            var shrouded = game.Put(1, MockDecks.Creature("Ghost", "{G}", "Spirit", 1, 1, "Hexproof"));
            var land = game.Put(1, TestGame.Forest);
            var rift = game.Put(0, TestCards.CyclonicRift, ZoneType.Hand);
            game.GiveMana(0, "UUUUUUU");
            game.Submit(new CastSpell(0, rift.InstanceId, option: "Overload"));
            Assert.That(game.State.Stack.Single().Targets, Is.Empty);
            game.PassAround();
            Assert.That(bears.Select(b => b.Zone), Is.EqualTo(new[] { ZoneType.Battlefield, ZoneType.Hand, ZoneType.Hand, ZoneType.Hand }));
            Assert.That(shrouded.Zone, Is.EqualTo(ZoneType.Hand), "Overload does not target.");
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void WrathOfGodSparesOnlyTheIndestructible()
        {
            var game = new TestGame().Main();
            var bears = PutBears(game);
            var myr = game.Put(1, MockDecks.Card("Darksteel Myr", "{3}", "Artifact Creature — Myr", "Indestructible", 0, 1));
            game.Resolve(0, TestCards.WrathOfGod, "WWWW");
            Assert.That(bears.Select(b => b.Zone), Is.All.EqualTo(ZoneType.Graveyard));
            Assert.That(myr.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        // ---------------------------------------------------------------- Mana and lands

        [Test]
        public void CultivateFindsTwoLandsAndShuffles()
        {
            var game = new TestGame().Main();
            var order = game.Player(0).Library.Select(c => c.InstanceId).ToList();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.Cultivate, "GGG");
            game.Choose(ChoiceType.Card, "Forest", 0);
            game.Choose(ChoiceType.Card, "Forest", 0);
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Battlefield.Single().IsTapped, Is.True);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
            var after = game.Player(0).Library.Select(c => c.InstanceId).ToList();
            Assert.That(after, Has.Count.EqualTo(order.Count - 2));
            Assert.That(after, Is.Not.EqualTo(order.Where(after.Contains)), "The library is shuffled.");
        }

        [Test]
        public void SearchingMayFindNothing()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.NaturesLore, "GG");
            game.Choose(game.State.PendingChoice.Options.Count - 1);
            Assert.That(game.Player(0).Battlefield, Is.Empty);
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority));
        }

        [Test]
        public void EvolvingWildsTurnsIntoATappedBasicLand()
        {
            var game = new TestGame().Main();
            var wilds = game.Put(0, TestCards.EvolvingWilds);
            game.Submit(new ActivateAbility(0, wilds.InstanceId));
            Assert.That(wilds.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.PassAround();
            game.Choose(ChoiceType.Card, "Forest", 0);
            Assert.That(game.Player(0).Battlefield.Single().IsTapped, Is.True);
        }

        [TestCase(true, 38)]
        [TestCase(false, 40)]
        public void ShockLandsAskForLife(bool pays, int life)
        {
            var game = new TestGame().Main();
            var land = game.Put(0, TestCards.StompingGround, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(game.State.PendingChoice.Type, Is.EqualTo(ChoiceType.YesOrNo));
            game.Choose(pays ? 0 : 1);
            Assert.That(land.Zone, Is.EqualTo(ZoneType.Battlefield));
            Assert.That((land.IsTapped, game.Player(0).Life), Is.EqualTo((!pays, life)));
        }

        [TestCase('U', false)]
        [TestCase('G', true)]
        public void CheckLandsLookForAType(char basic, bool entersTapped)
        {
            var game = new TestGame().Main();
            game.Put(0, MockDecks.BasicLand(basic));
            var land = game.Put(0, TestCards.GlacialFortress, ZoneType.Hand);
            game.Submit(new PlayLand(0, land.InstanceId));
            Assert.That(land.IsTapped, Is.EqualTo(entersTapped));
        }

        [Test]
        public void TemplesEnterTappedAndScry()
        {
            var game = new TestGame().Main();
            var temple = game.Put(0, TestCards.TempleOfMystery, ZoneType.Hand);
            var top = game.Player(0).Library[0];
            game.Submit(new PlayLand(0, temple.InstanceId));
            Assert.That(temple.IsTapped, Is.True);
            game.PassAround();
            Assert.That(game.State.PendingChoice.PlayerId, Is.EqualTo(0));
            game.Choose(game.Options.FindIndex(o => o.Contains("bottom")));
            Assert.That(game.Player(0).Library.Last(), Is.SameAs(top));
        }

        // ---------------------------------------------------------------- Cards

        [Test]
        public void MindStoneCanBeCashedIn()
        {
            var game = new TestGame().Main();
            var stone = game.Put(0, TestCards.MindStone);
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            game.Submit(new ActivateAbility(0, stone.InstanceId));
            game.PassAround();
            Assert.That(stone.Zone, Is.EqualTo(ZoneType.Graveyard));
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
        }

        [Test]
        public void NightsWhisperCostsLife()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Resolve(0, TestCards.NightsWhisper, "BB");
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life), Is.EqualTo((hand + 2, 38)));
        }

        [Test]
        public void RaiseTheAlarmCreatesTwoSoldiers()
        {
            var game = new TestGame().Main();
            game.Resolve(0, TestCards.RaiseTheAlarm, "WW");
            var tokens = game.Player(0).Battlefield;
            Assert.That(tokens, Has.Count.EqualTo(2));
            Assert.That(tokens.All(t => t.IsToken && t.Name == "Soldier" && t.Power == 1 && t.Toughness == 1), Is.True);
            Assert.That(game.Events.OfType<TokenCreated>().Count(), Is.EqualTo(2));
        }

        [TestCase(false, true, 1)] // The opponent does not pay, and the owner draws.
        [TestCase(false, false, 0)] // The owner may also decline.
        [TestCase(true, false, 0)]
        public void RhysticStudyAsksTheOpponentFirst(bool pays, bool draws, int cards)
        {
            var game = new TestGame().Main(1);
            game.Put(0, TestCards.RhysticStudy);
            var hand = game.Player(0).Hand.Count;
            game.Cast(1, TestGame.Bear, "GGG");
            Assert.That(game.State.Stack, Has.Count.EqualTo(2), "It triggers on casting, above the spell.");
            game.PassAround();
            game.Choose(ChoiceType.Payment, pays ? "Pay {1}" : "Don't pay", 1);
            if (!pays) game.Choose(ChoiceType.YesOrNo, draws ? "Yes" : "No", 0);
            Assert.That(game.State.PendingChoice, Is.Null);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + cards));
            Assert.That(game.Player(1).ManaPool.Total, Is.EqualTo(pays ? 0 : 1));
        }

        [Test]
        public void PlayersCanTapLandsToPayForRhysticStudy()
        {
            var game = new TestGame().Main(1);
            game.Put(0, TestCards.RhysticStudy);
            var forest = game.Put(1, TestGame.Forest);
            game.Cast(1, TestGame.Bear, "GG");
            game.PassAround();
            game.Choose(ChoiceType.Payment, "Tap Forest", 1);
            game.Choose(ChoiceType.Payment, "Pay {1}", 1);
            Assert.That(forest.IsTapped, Is.True);
            Assert.That(game.State.Decision, Is.EqualTo(DecisionType.Priority));
        }

        [Test]
        public void SmotheringTitheMakesTreasuresThatMakeMana()
        {
            var game = new TestGame().Main();
            game.Put(0, TestCards.SmotheringTithe);
            game.AdvanceTo(TurnStep.Draw, 1);
            game.ResolveStack();
            var treasure = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That(treasure.Name, Is.EqualTo("Treasure"));
            game.AdvanceTo(TurnStep.PrecombatMain, 0);
            var tap = LegalActionGenerator.GetLegalActions(game.State, 0).OfType<TapForMana>().Where(a => a.CardId == treasure.InstanceId).ToList();
            Assert.That(tap, Has.Count.EqualTo(5));
            game.Submit(tap[2]);
            Assert.That(game.Player(0).ManaPool.ToString(), Is.EqualTo("{B}"));
            Assert.That(treasure.HasLeftGame, Is.True);
        }

        [Test]
        public void SkullclampDrawsWhenItKills()
        {
            var game = new TestGame().Main();
            var clamp = game.Put(0, TestCards.Skullclamp);
            var small = game.Put(0, MockDecks.Creature("Small", "{G}", "Rat", 1, 1));
            var hand = game.Player(0).Hand.Count;
            game.GiveMana(0, "G");
            game.Submit(new ActivateAbility(0, clamp.InstanceId, 0, new[] { TestGame.On(small) }));
            game.PassAround();
            Assert.That(small.Zone, Is.EqualTo(ZoneType.Graveyard));
            game.ResolveStack();
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 2));
            Assert.That(clamp.Zone, Is.EqualTo(ZoneType.Battlefield));
        }

        [Test]
        public void LightningGreavesGiveHasteAndShroud()
        {
            var game = new TestGame().Main();
            var greaves = game.Put(0, TestCards.LightningGreaves);
            var bear = game.Put(0, TestGame.Bear);
            bear.SummoningSickness = true;
            game.Submit(new ActivateAbility(0, greaves.InstanceId, 0, new[] { TestGame.On(bear) }));
            game.PassAround();
            Assert.That(bear.IsHeldBySummoningSickness, Is.False);
            game.AssertRejected(new ActivateAbility(0, greaves.InstanceId, 0, new[] { TestGame.On(bear) }), "target");
        }

        [Test]
        public void SolemnSimulacrumIsGoodTwice()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            var robot = game.Resolve(0, TestCards.SolemnSimulacrum, "GGGG");
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, "Yes", 0);
            game.Choose(ChoiceType.Card, "Forest", 0);
            Assert.That(game.Player(0).Battlefield, Has.Count.EqualTo(2));
            game.Resolve(0, TestCards.LightningBolt, "R", TestGame.On(robot));
            game.ResolveStack();
            game.Choose(ChoiceType.YesOrNo, "Yes", 0);
            Assert.That(game.Player(0).Hand, Has.Count.EqualTo(hand + 1));
        }
    }
}

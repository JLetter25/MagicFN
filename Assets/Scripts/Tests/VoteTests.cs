using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>Votes with real cards. What should happen follows rule 701.38.</summary>
    public sealed class VoteTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        [Test]
        public void EverybodyVotesInTurnOrderFromTheController()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Plea for Power"), "UCCC");
            game.PassAround();
            foreach (var player in new[] { 0, 1, 2, 3 })
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(player));
                Assert.That(game.Options, Is.EqualTo(new[] { "Time", "Knowledge" }));
                game.Choose(1);
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 3));
        }

        [Test]
        public void ATieGoesToTheSecondChoice()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Plea for Power"), "UCCC");
            game.ResolveStack("Time", "Time", "Knowledge", "Knowledge");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 3));
        }

        [Test]
        public void TimeGivesAnExtraTurn()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Plea for Power"), "UCCC");
            game.ResolveStack("Time", "Time", "Time", "Knowledge");
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand));
            var turn = game.State.TurnNumber;
            game.AdvanceTo(TurnStep.Upkeep, 0);
            Assert.That(game.State.TurnNumber, Is.EqualTo(turn + 1));
        }

        [Test]
        public void TivitVotesTwiceAndEachVoteCounts()
        {
            var game = new TestGame().Main();
            game.Cast(0, Real("Tivit, Seller of Secrets"), "WUBCCC");
            game.PassAround();
            game.PassAround();
            game.Say("Evidence");
            Assert.That(game.Options.Last(), Is.EqualTo("Don't vote again"));
            game.Say("Evidence", "Bribery", "Bribery", "Evidence");
            game.ResolveStack();
            Assert.That((game.Named(0, "Clue").Count, game.Named(0, "Treasure").Count), Is.EqualTo((3, 2)));
        }

        [Test]
        public void IllusionOfChoiceVotesForEverybody()
        {
            var game = new TestGame().Main();
            var hand = game.Player(0).Hand.Count;
            game.Cast(0, Real("Illusion of Choice"), "U");
            game.ResolveStack();
            game.Cast(0, Real("Plea for Power"), "UCCC");
            game.PassAround();
            for (var i = 0; i < 4; i++)
            {
                Assert.That(game.State.DecisionPlayerId, Is.EqualTo(0));
                game.Choose(1);
            }
            Assert.That(game.Player(0).Hand.Count, Is.EqualTo(hand + 4), "One from the Illusion and three from the vote");
        }

        [Test]
        public void ExpropriateTakesAPermanentOfTheVoter()
        {
            var game = new TestGame().Main();
            var theirs = game.Put(1, TestGame.Bear);
            game.Put(2, TestGame.Bear);
            var spell = game.Cast(0, Real("Expropriate"), "UUCCCCCCC");
            game.ResolveStack("Time", "Money", "Time", "Time");
            Assert.That(theirs.ControllerId, Is.EqualTo(0));
            Assert.That(game.Player(0).Battlefield.Count, Is.EqualTo(1));
            Assert.That(spell.Zone, Is.EqualTo(ZoneType.Exile));
        }

        [Test]
        public void CouncilsJudgmentExilesEverythingTiedForTheMost()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, TestGame.Bear);
            var one = game.Put(1, MockDecks.Card("Relic", "{1}", "Artifact", ""));
            var two = game.Put(2, MockDecks.Card("Statue", "{1}", "Artifact", ""));
            var three = game.Put(3, MockDecks.Card("Idol", "{1}", "Artifact", ""));
            game.Cast(0, Real("Council's Judgment"), "WWC");
            game.ResolveStack("Relic", "Statue", "Relic", "Statue");
            Assert.That(new[] { one.Zone, two.Zone, three.Zone, mine.Zone }, Is.EqualTo(new[] { ZoneType.Exile, ZoneType.Exile, ZoneType.Battlefield, ZoneType.Battlefield }));
        }

        [Test]
        public void EmissaryGreenCountsTheVotes()
        {
            var game = new TestGame().Main();
            var green = game.Put(0, Real("Emissary Green"));
            var bear = game.Put(0, TestGame.Bear);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((green, GameTarget.Player(1)));
            game.ResolveStack("Profit", "Security", "Security", "Security");
            Assert.That((game.Named(0, "Treasure").Count, bear.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((2, 3)));
        }

        [Test]
        public void MagisterOfWorthReturnsCreaturesToTheirOwners()
        {
            var game = new TestGame().Main();
            var mine = game.Put(0, TestGame.Bear, ZoneType.Graveyard);
            var theirs = game.Put(2, TestGame.Bear, ZoneType.Graveyard);
            var land = game.Put(1, TestGame.Forest, ZoneType.Graveyard);
            game.Cast(0, Real("Magister of Worth"), "WBCCCC");
            game.ResolveStack("Grace", "Grace", "Grace", "Condemnation");
            Assert.That((mine.Zone, theirs.Zone, land.Zone), Is.EqualTo((ZoneType.Battlefield, ZoneType.Battlefield, ZoneType.Graveyard)));
            Assert.That((mine.ControllerId, theirs.ControllerId), Is.EqualTo((0, 2)));
        }

        [Test]
        public void CapitalPunishmentCountsBothKindsOfVotes()
        {
            var game = new TestGame().Main();
            foreach (var player in new[] { 0, 1, 1, 1 }) game.Put(player, TestGame.Bear);
            var hand = game.Player(1).Hand.Count;
            game.Cast(0, Real("Capital Punishment"), "BBCCCC");
            game.ResolveStack("Death", "Death", "Taxes", "Taxes");
            while (game.State.PendingChoice != null || game.State.Stack.Count > 0)
            {
                if (game.State.PendingChoice != null) game.Choose(0);
                else game.Pass();
            }
            Assert.That((game.Named(0, "Bear").Count, game.Named(1, "Bear").Count, game.Player(1).Hand.Count), Is.EqualTo((1, 1, hand - 2)));
        }
    }
}

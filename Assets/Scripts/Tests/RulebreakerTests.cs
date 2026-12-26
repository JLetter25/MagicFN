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
    /// <summary>What the commanders with a "Rulebreaker" ability do in a game. What they allow in a deck is in <see cref="CommanderValidatorTests"/>.</summary>
    public sealed class RulebreakerTests
    {
        private static CardDefinition Real(string name) => RealCards.Real(name);

        /// <summary>P0 has the card on the battlefield and can attack with it, and nobody has any cards in hand.</summary>
        private static (TestGame Game, CardInstance Card) With(string name)
        {
            var game = new TestGame(2).Main();
            foreach (var hand in game.State.Players.SelectMany(p => p.Hand).ToList()) game.Engine.MoveCard(hand, ZoneType.Exile);
            var card = game.Put(0, Real(name));
            card.SummoningSickness = false;
            return (game, card);
        }

        [Test]
        public void MaularDoublesOnlyLargeCreatures()
        {
            var (game, maular) = With("Maular, the Next Evolution");
            var (large, small) = (game.Put(0, MockDecks.Creature("Kraken", "{6}{U}", "Kraken", 5, 6)), game.Put(0, Bear));
            large.SummoningSickness = small.SummoningSickness = false;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((large, GameTarget.Player(1)), (small, GameTarget.Player(1)));
            game.PassAround();
            Assert.That((large.Power, large.Toughness, small.Power, small.Toughness), Is.EqualTo((10, 12, 2, 2)));
        }

        [Test]
        public void TheEverforgerCopiesOneArtifactCreatureEachTurn()
        {
            var (game, _) = With("The Everforger");
            var golem = MockDecks.Card("Old Golem", "{3}", "Artifact Creature — Golem", "", 3, 3);
            game.Cast(0, golem, "CCC");
            game.PassAround();
            game.Say("Yes");
            game.ResolveStack();
            // "The copy becomes a token."
            Assert.That(string.Join(" ", game.Player(0).Battlefield.Where(c => c.Name == "Old Golem").Select(c => c.IsToken).OrderBy(t => t)), Is.EqualTo("False True"));
            game.Resolve(0, golem, "CCC");
            game.ResolveStack();
            Assert.That(game.Player(0).Battlefield.Count(c => c.Name == "Old Golem"), Is.EqualTo(3));
        }

        [Test]
        public void TheEverforgerDoesNotCareAboutOtherArtifacts()
        {
            var (game, _) = With("The Everforger");
            game.Cast(0, MockDecks.Card("Plain Rock", "{1}", "Artifact", ""), "C");
            Assert.That(game.State.Stack.Count, Is.EqualTo(1));
        }

        [Test]
        public void GrizzlegomCountsEachKindOfLand()
        {
            var (game, grizzlegom) = With("Grizzlegom, Hurloon Hero");
            foreach (var land in "WWUUUBRRRRG") game.Put(0, MockDecks.BasicLand(land));
            var power = grizzlegom.Power;
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Attack((grizzlegom, GameTarget.Player(1)));
            game.ResolveStack();
            // Two Plains, three Islands, one Swamp, four Mountains and one Forest.
            Assert.That(game.Player(0).Battlefield.Count(c => c.IsToken && c.Effective.HasType("Soldier")), Is.EqualTo(2));
            Assert.That((game.Player(0).Hand.Count, game.Player(0).Life, grizzlegom.GetCounters(CounterType.PlusOnePlusOne)), Is.EqualTo((3, 41, 4)));
            Assert.That(game.Player(1).Life, Is.EqualTo(39));
            Assert.That(grizzlegom.Power, Is.EqualTo(power + 4));
        }

        [Test]
        public void SelumaBringsAnAngelBack()
        {
            var (game, seluma) = With("Seluma, Light of Aysen");
            var angel = game.Put(0, MockDecks.Creature("Old Angel", "{3}{W}{W}", "Angel", 4, 4, "Flying"), ZoneType.Graveyard);
            game.Put(0, Bear, ZoneType.Graveyard);
            game.AdvanceTo(TurnStep.DeclareAttackers);
            game.Fight(seluma, GameTarget.Player(1));
            game.AdvanceTo(TurnStep.CombatDamage);
            game.ResolveStack();
            Assert.That((angel.Zone, game.Player(0).Graveyard.Count), Is.EqualTo((ZoneType.Battlefield, 1)));
        }

        [Test]
        public void TolabowMakesOttersWithProwess()
        {
            var (game, _) = With("Tolabow, Loch Rascal");
            game.Resolve(0, LightningBolt, "R", GameTarget.Player(1));
            game.ResolveStack();
            var otter = game.Player(0).Battlefield.Single(c => c.IsToken);
            Assert.That((otter.Power, string.Join("", otter.Effective.Colors.OrderBy(c => c))), Is.EqualTo((1, "UR")));
            // Prowess and Tolabow's ability trigger together, in any order.
            game.Cast(0, LightningBolt, "R", GameTarget.Player(1));
            game.Choose(0);
            game.ResolveStack();
            Assert.That((otter.Power, game.Player(0).Battlefield.Count(c => c.IsToken)), Is.EqualTo((2, 2)));
        }

        [Test]
        public void ValkoHelpsPhyrexians()
        {
            var (game, _) = With("Valko Indorian");
            var (one, other) = (game.Put(0, MockDecks.Creature("Phyrexian", "{B}", "Phyrexian Rat", 1, 1)), game.Put(0, Bear));
            Assert.That((one.HasKeyword(Keyword.Menace), one.HasKeyword(Keyword.Lifelink), other.HasKeyword(Keyword.Menace)), Is.EqualTo((true, true, false)));
        }
    }
}

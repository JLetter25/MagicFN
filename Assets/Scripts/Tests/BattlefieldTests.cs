using System;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using Commander.Table3D;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>What makes the battlefield easy to read: numbers with damage, symbols, places for each kind of card, stacks and mana.</summary>
    public sealed class BattlefieldTests
    {
        private static SeatView Look(TestGame test, int seat = 0, int viewer = 0) => new TableView(test.State, viewer).Seats[seat];

        private static CardInstance PutToken(TestGame test, int player, CardDefinition card)
        {
            var token = test.Engine.CreateCard(player, card, ZoneType.Battlefield, isToken: true);
            token.SummoningSickness = false;
            return token;
        }

        private static CardDefinition Soldier => MockDecks.Creature("Soldier", "", "Soldier", 1, 1);

        private static CardInstance Attach(CardInstance card, CardInstance host)
        {
            card.AttachedToId = host.InstanceId;
            return card;
        }

        // ---------------------------------------------------------------- Damage

        [Test]
        public void DamageComesOffTheToughnessUntilTheTurnEnds()
        {
            var test = new TestGame(2).Main();
            var giant = test.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4));
            giant.DamageMarked = 1;
            var shown = Look(test, 1).FrontRow.Single();
            Assert.That((shown.Stats, shown.StatsTrend), Is.EqualTo(("4/3", -1)));
            Assert.That(shown.Notes, Is.Empty);
            Assert.That(shown.Reasons.Single(), Does.StartWith("1 damage this turn, so 3 of its 4 toughness is left."));

            test.AdvanceTo(TurnStep.Upkeep, 1);
            shown = Look(test, 1).FrontRow.Single();
            Assert.That((shown.Stats, shown.StatsTrend, shown.Reasons.Count), Is.EqualTo(("4/4", 0, 0)));
        }

        [Test]
        public void ThreeMoreDamageKillsACreatureThatIsShownWithThree()
        {
            var test = new TestGame(2).Main();
            var giant = test.Put(1, MockDecks.Creature("Giant", "{4}", "Giant", 4, 4));
            giant.DamageMarked = 1;
            Assert.That(Look(test, 1).FrontRow.Single().Stats, Is.EqualTo("4/3"));
            test.Resolve(0, RealCards.Real("Lightning Bolt"), "R", TestGame.On(giant));
            Assert.That(giant.Zone, Is.EqualTo(ZoneType.Graveyard));
        }

        [Test]
        public void AnIndestructibleCreatureHasNoLessThanNothingLeft()
        {
            var test = new TestGame(2).Main();
            var golem = test.Put(0, MockDecks.Creature("Golem", "{4}", "Golem", 3, 3, "Indestructible"));
            golem.DamageMarked = 7;
            Assert.That(Look(test).FrontRow.Single().Stats, Is.EqualTo("3/0"));
        }

        // ---------------------------------------------------------------- Symbols

        [Test]
        public void AbilitiesHaveSymbolsAlsoWhenAnotherCardGivesThem()
        {
            var test = new TestGame(2).Main();
            var bird = test.Put(0, MockDecks.Creature("Bird", "{W}", "Bird", 1, 1, "Flying, vigilance"));
            string Marks() => string.Join(", ", Look(test).FrontRow.Single(c => c.Name == "Bird").Marks.Select(m => m.Symbol.Name + (m.IsGiven ? "+" : "")));
            Assert.That(Marks(), Is.EqualTo("Flying, Vigilance"));

            Attach(test.Put(0, MockDecks.Card("Boots", "{2}", "Artifact — Equipment", "Equipped creature has hexproof and haste.\nEquip {1}")), bird);
            Assert.That(Marks(), Is.EqualTo("Flying, Vigilance, Haste+, Hexproof+"));
            var help = WordHelp.Explain(Look(test).FrontRow.Single(c => c.Name == "Bird"), 9);
            Assert.That(help, Has.Member("Hexproof: Opponents cannot target it."), "It is not written on the card.");
            Assert.That(help.Count(l => l.StartsWith("Flying")), Is.EqualTo(1));
        }

        [TestCase("Double strike, first strike", "Double strike")]
        [TestCase("Protection from red", "Protection")]
        [TestCase("Ward {2}", "Ward")]
        [TestCase("Toxic 1", "Toxic")]
        [TestCase("Forestwalk", "Landwalk")]
        [TestCase("~ can't be blocked.", "Can't be blocked")]
        [TestCase("~ attacks each combat if able.", "Has to attack")]
        [TestCase("~ can't block.", "Can't block")]
        [TestCase("Defender, reach", "Reach, Defender")]
        public void EachKeywordHasItsSymbol(string text, string symbols)
        {
            var test = new TestGame(2).Main();
            test.Put(0, MockDecks.Creature("Beast", "{G}", "Beast", 1, 1, text.Replace("~", "Beast")));
            Assert.That(string.Join(", ", Look(test).FrontRow.Single().Marks.Select(m => m.Symbol.Name)), Is.EqualTo(symbols));
        }

        [Test]
        public void EverySymbolCanBeDrawnAndSaysWhatItMeans()
        {
            foreach (var symbol in AbilitySymbols.All)
            {
                Assert.That(symbol.Meaning, Is.Not.Null.And.Not.Empty, symbol.Name);
                var steps = symbol.Fill.Concat(symbol.Line).ToList();
                Assert.That(steps, Is.Not.Empty, symbol.Name);
                Assert.That(steps[0].Kind, Is.EqualTo('M'), symbol.Name);
                foreach (var number in steps.SelectMany(s => s.Numbers)) Assert.That(number, Is.InRange(0, SymbolPath.Size), symbol.Name);
                foreach (var step in steps) Assert.That(step.Numbers.Count, Is.EqualTo(step.Kind == 'Z' ? 0 : step.Kind == 'C' ? 6 : 2), symbol.Name);
            }
            Assert.That(AbilitySymbols.All.Select(s => s.Name), Is.Unique);
        }

        // ---------------------------------------------------------------- Places

        [Test]
        public void ArtifactsAndEnchantmentsHaveAPlaceOfTheirOwn()
        {
            var test = new TestGame(2).Main();
            foreach (var player in new[] { 0, 1 })
            {
                test.Put(player, TestGame.Bear);
                test.Put(player, TestGame.Forest);
                test.Put(player, RealCards.Real("Sol Ring"));
                test.Put(player, MockDecks.Card("Shrine", "{2}", "Enchantment", ""));
                test.Put(player, MockDecks.Card("Robot", "{2}", "Artifact Creature — Robot", "", 1, 1));
            }
            var view = new TableView(test.State, 0);
            foreach (var seat in view.Seats)
            {
                Assert.That(seat.FrontRow.Select(c => c.Name), Is.EqualTo(new[] { "Bear", "Robot" }));
                Assert.That(seat.SideRow.Select(c => c.Name), Is.EqualTo(new[] { "Sol Ring", "Shrine" }));
                Assert.That(seat.BackRow.Select(c => c.Name), Is.EqualTo(new[] { "Forest" }));
            }
            foreach (var close in new int?[] { null, 0, 1 })
            {
                var layout = new TableLayout(view, 16, close);
                foreach (var area in layout.Areas.Where(a => a.Area == MatArea.Support))
                {
                    var inside = layout.Cards.Where(c => c.Card.SeatId == area.PlayerId && c.X > area.Left && c.X < area.Right && c.Z > area.Bottom && c.Z < area.Top).Select(c => c.Card.Name);
                    Assert.That(inside, Is.EquivalentTo(new[] { "Sol Ring", "Shrine" }));
                }
                Assert.That(layout.Areas.Count(a => a.Area == MatArea.Support), Is.EqualTo(close == null ? 2 : 1));
            }
        }

        [Test]
        public void ManyLandsAndArtifactsStayInTheirPlaces([Values(2, 4)] int players, [Values(0, 3, 14)] int lands, [Values(0, 3, 14)] int artifacts, [Values(0, 1)] int look)
        {
            var test = new TestGame(players).Main();
            for (var player = 0; player < players; player++)
            {
                for (var i = 0; i < lands; i++) test.Put(player, MockDecks.Card("Land " + i, "", "Land", ""));
                for (var i = 0; i < artifacts; i++) test.Put(player, MockDecks.Card("Artifact " + i, "{1}", "Artifact", ""));
                for (var i = 0; i < 6; i++) test.Put(player, MockDecks.Creature("Creature " + i, "{1}", "Bear", 2, 2));
            }
            foreach (var close in new int?[] { null, look })
            {
                var layout = new TableLayout(new TableView(test.State, 0), 14.3f, close);
                foreach (var card in layout.Cards)
                {
                    Assert.That(Math.Abs(card.X) + card.Width / 2, Is.LessThanOrEqualTo(layout.Width / 2 + 0.001f), card.Card.Name);
                    foreach (var other in layout.Cards.Where(o => o.Z != card.Z))
                    {
                        var isApart = Math.Abs(card.X - other.X) >= (card.Width + other.Width) / 2 - 0.001f || Math.Abs(card.Z - other.Z) >= (card.Depth + other.Depth) / 2 - 0.001f;
                        if (!isApart) Assert.Fail($"{card.Card.Name} covers {other.Card.Name}.");
                    }
                }
                var yours = layout.Cards.Where(c => c.Card.SeatId == 0 && c.Card.Name.StartsWith("Land")).ToList();
                var others = layout.Cards.Where(c => c.Card.SeatId == 0 && c.Card.Name.StartsWith("Artifact")).ToList();
                if (yours.Count > 0 && others.Count > 0) Assert.That(yours.Max(c => c.X + c.Width / 2), Is.LessThan(others.Min(c => c.X - c.Width / 2)));
            }
        }

        // ---------------------------------------------------------------- What is attached

        [Test]
        public void AnAuraLiesWithItsLandAndOneOnAnOpponentsCreatureLiesThere()
        {
            var test = new TestGame(2).Main();
            for (var i = 0; i < 3; i++) test.Put(0, TestGame.Forest);
            var land = test.Put(0, TestGame.Forest);
            Attach(test.Put(0, RealCards.Real("Wild Growth")), land);
            var bear = test.Put(1, TestGame.Bear);
            var chains = Attach(test.Put(0, MockDecks.Card("Chains", "{1}", "Enchantment — Aura", "Enchant creature\nEnchanted creature can't attack or block.")), bear);
            var boots = Attach(test.Put(1, MockDecks.Card("Boots", "{2}", "Artifact — Equipment", "Equipped creature has haste.\nEquip {1}")), bear);
            Attach(test.Put(1, MockDecks.Card("Rust", "{2}", "Enchantment — Aura", "Enchant artifact")), boots);

            var yours = Look(test);
            Assert.That(yours.BackRow.Select(c => (c.Name, c.Count, c.IsTucked)), Is.EqualTo(new[] { ("Forest", 3, false), ("Wild Growth", 1, true), ("Forest", 1, false) }));
            Assert.That(yours.SideRow, Is.Empty);
            var theirs = Look(test, 1);
            Assert.That(theirs.FrontRow.Select(c => c.Name), Is.EqualTo(new[] { "Chains", "Rust", "Boots", "Bear" }));
            Assert.That(theirs.FrontRow.Single(c => c.CardIds.Contains(chains.InstanceId)).Notes, Is.EqualTo(new[] { "on Bear", "yours" }));
            Assert.That(Look(test, 1, 1).FrontRow[0].Notes, Is.EqualTo(new[] { "on Bear", "from P0" }));
            Assert.That(theirs.FrontRow.Last().Marks.Where(m => m.Symbol.IsLimit).Select(m => m.Symbol.Name), Is.EqualTo(new[] { "Can't attack or block" }));

            var layout = new TableLayout(new TableView(test.State, 0), 16);
            var (aura, host) = (layout.Cards.Single(c => c.Card.Name == "Wild Growth"), layout.Cards.Last(c => c.Card.Name == "Forest" && c.Card.Zone == ZoneType.Battlefield));
            Assert.That(aura.VisibleWidth, Is.LessThan(aura.Width / 2));
            Assert.That(aura.X, Is.LessThan(host.X));
            Assert.That(host.X - aura.X, Is.LessThan(aura.Width), "It lies partly under the land.");
        }

        // ---------------------------------------------------------------- Stacks

        [Test]
        public void TokensThatAreTheSameShareAPlace()
        {
            var test = new TestGame(2).Main();
            var soldiers = Enumerable.Range(0, 5).Select(_ => PutToken(test, 0, Soldier)).ToList();
            PutToken(test, 0, MockDecks.Creature("Soldier", "", "Soldier", 1, 1, "Lifelink"));
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Bear);
            Assert.That(Look(test).FrontRow.Select(c => (c.Name, c.Count)), Is.EqualTo(new[] { ("Soldier", 5), ("Soldier", 1), ("Bear", 1), ("Bear", 1) }));

            soldiers[1].IsTapped = true;
            soldiers[2].AddCounters("+1/+1", 1);
            soldiers[3].SummoningSickness = true;
            Assert.That(Look(test).FrontRow.Where(c => c.Name == "Soldier").Select(c => c.Count), Is.EqualTo(new[] { 2, 1, 1, 1, 1 }));
        }

        [Test]
        public void EachClickOnAStackSendsOneMoreTokenToAttack()
        {
            var test = new TestGame(3).Main();
            for (var i = 0; i < 4; i++) PutToken(test, 0, Soldier);
            test.AdvanceTo(TurnStep.DeclareAttackers);
            var game = new TableGame(test.Engine);
            string Shown() => string.Join(", ", game.GetView().Seats[0].FrontRow.Select(c => $"{c.Count} {game.DescribePick(c) ?? "idle"}"));
            TableCard Idle() => game.GetView().Seats[0].FrontRow.First(c => game.DescribePick(c) == null);

            game.Picks.Choose(GameTarget.Player(1));
            game.Pick(Idle());
            game.Pick(Idle());
            Assert.That(Shown(), Is.EqualTo("2 attacks P1, 2 idle"));
            game.Picks.Choose(GameTarget.Player(2));
            game.Pick(Idle());
            Assert.That(Shown(), Is.EqualTo("2 attacks P1, 1 attacks P2, 1 idle"));
            game.Picks.Choose(GameTarget.Player(1));
            game.Pick(game.GetView().Seats[0].FrontRow[0]);
            Assert.That(Shown(), Is.EqualTo("1 idle, 1 attacks P1, 1 attacks P2, 1 idle").Or.EqualTo("2 idle, 1 attacks P1, 1 attacks P2"));
            Assert.That(game.MainButton.Press().Error, Is.Null);
            Assert.That(test.State.Combat.Attackers.Select(a => a.Target.PlayerId.Value).OrderBy(p => p), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void EachTokenOfAnAttackingStackCanBeBlockedByAnother()
        {
            var test = new TestGame(2).Main(1);
            var attackers = Enumerable.Range(0, 3).Select(_ => PutToken(test, 1, Soldier)).ToList();
            for (var i = 0; i < 2; i++) test.Put(0, TestGame.Bear);
            test.Attack(attackers.Select(a => (a, GameTarget.Player(0))).ToArray());
            test.AdvanceTo(TurnStep.DeclareBlockers);
            var game = new TableGame(test.Engine);
            Assert.That(game.GetView().Seats[1].FrontRow.Select(c => c.Count), Is.EqualTo(new[] { 3 }));
            for (var i = 0; i < 2; i++)
            {
                game.Pick(game.GetView().Seats[0].FrontRow[i]);
                var stack = game.GetView().Seats[1].FrontRow.OrderByDescending(c => c.Count).First();
                Assert.That(game.Picks.Choose(game.FindCombatTarget(stack).Value), Is.True);
            }
            Assert.That(game.GetView().Seats[1].FrontRow.Select(c => c.Count), Is.EqualTo(new[] { 1, 1, 1 }));
            Assert.That(game.MainButton.Press().Error, Is.Null);
            Assert.That(test.State.Combat.Attackers.Select(a => a.BlockerIds.Count).OrderBy(c => c), Is.EqualTo(new[] { 0, 1, 1 }));
        }

        // ---------------------------------------------------------------- Mana

        [Test]
        public void ManaThatWasNotSpentIsShown()
        {
            var test = new TestGame(2).Main();
            Assert.That(Look(test).Mana, Is.Empty);
            test.GiveMana(0, "GGRC");
            Assert.That(Look(test).Mana.Select(m => (m.Type, m.Count)), Is.EqualTo(new[] { (ManaType.R, 1), (ManaType.G, 2), (ManaType.C, 1) }));
            Assert.That(Look(test, 0, 1).Mana.Count, Is.EqualTo(3), "Everybody may see it.");
            Assert.That(Look(test).Details, Is.Empty);
            test.AdvanceTo(TurnStep.EndOfCombat);
            Assert.That(Look(test).Mana, Is.Empty);
        }
    }
}

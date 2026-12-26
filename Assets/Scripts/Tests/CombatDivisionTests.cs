using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    /// <summary>
    /// 510.1e: "the total damage assignment (not solely the damage assignment of any individual attacking or blocking creature) is checked to see if
    /// it complies with the above rules." So creatures with trample that share a blocker can give it lethal damage together.
    /// </summary>
    public sealed class CombatDivisionTests
    {
        private const string BlocksMany = "This creature can block any number of creatures.";
        private static GameTarget Defender => GameTarget.Player(1);
        private static GameTarget On(CardInstance card) => TestGame.On(card);
        private static CardDefinition Named(string name, int power, int toughness, string text = "") => MockDecks.Creature(name, "{G}", "Beast", power, toughness, text);
        private static TestGame Start() => new TestGame(2, options: new GameOptions()).Main();

        private static void Fight(TestGame game, IReadOnlyList<CardInstance> attackers, params (CardInstance Blocker, CardInstance Attacker)[] blocks)
        {
            game.Attack(attackers.Select(a => (a, Defender)).ToArray());
            game.PassAround();
            game.Submit(new DeclareBlockers(1, blocks.Select(b => new BlockDeclaration(b.Blocker.InstanceId, b.Attacker.InstanceId)).ToArray()));
            game.PassAround();
        }

        private static AssignDamage Give(CardInstance creature, params (GameTarget Target, int Amount)[] parts) =>
            new AssignDamage(0, creature.InstanceId, parts.Select(p => new DamageAssignment(p.Target, p.Amount)).ToArray());

        private static void DivideByHand(TestGame game) => game.Submit(new AssignDamage(0, game.State.AssigningCardId.Value));

        [Test]
        public void OneAttackerCanLeaveTheSharedBlockerToTheOther()
        {
            var game = Start();
            var wall = game.Put(1, Named("Wall", 0, 4, BlocksMany));
            var (rhino, ox) = (game.Put(0, Named("Rhino", 5, 5, "Trample")), game.Put(0, Named("Ox", 5, 5, "Trample")));
            Fight(game, new[] { rhino, ox }, (wall, rhino), (wall, ox));

            game.Submit(Give(rhino, (Defender, 5)));
            Assert.That(game.State.AssigningCardId, Is.EqualTo(ox.InstanceId));
            game.AssertRejected(Give(ox, (On(wall), 3), (Defender, 2)), "lethal");
            game.Submit(Give(ox, (On(wall), 4), (Defender, 1)));
            Assert.That((game.Player(1).Life, wall.Zone), Is.EqualTo((34, ZoneType.Graveyard)));
        }

        [Test]
        public void EachCanGiveAPartOfWhatIsLethal()
        {
            var game = Start();
            var wall = game.Put(1, Named("Wall", 0, 4, BlocksMany));
            var (rhino, ox) = (game.Put(0, Named("Rhino", 5, 5, "Trample")), game.Put(0, Named("Ox", 3, 5, "Trample")));
            Fight(game, new[] { rhino, ox }, (wall, rhino), (wall, ox));

            DivideByHand(game);
            Assert.That(game.Options, Is.EqualTo(new[] { "0 for P1", "1 for P1", "2 for P1", "3 for P1", "4 for P1", "Cancel" }), "The ox has only 3 of the 4.");
            game.Say("3 for P1");
            DivideByHand(game);
            Assert.That(game.Options, Is.EqualTo(new[] { "0 for P1", "1 for P1", "Cancel" }), "The wall needs 2 more.");
            game.Say("1 for P1");
            Assert.That((game.Player(1).Life, wall.Zone), Is.EqualTo((36, ZoneType.Graveyard)));
        }

        [Test]
        public void ACreatureWithoutTrampleGivesWhatAnotherReliedOn()
        {
            var game = Start();
            var (wall, bear) = (game.Put(1, Named("Wall", 0, 4, BlocksMany)), game.Put(1, Named("Bear", 2, 2)));
            var (rhino, ox) = (game.Put(0, Named("Rhino", 5, 5, "Trample")), game.Put(0, Named("Ox", 5, 5)));
            Fight(game, new[] { rhino, ox }, (wall, rhino), (wall, ox), (bear, ox));

            game.Submit(Give(rhino, (On(wall), 1), (Defender, 4)));
            Assert.That(game.State.AssigningCardId, Is.EqualTo(ox.InstanceId));
            game.AssertRejected(Give(ox, (On(bear), 5)), "needs lethal damage");
            Assert.That(LegalActionGenerator.GetLegalActions(game.State, 0).OfType<AssignDamage>().All(a => a.Parts.Count == 0 || a.Parts.Where(p => p.Target == On(wall)).Sum(p => p.Amount) >= 3), Is.True);
            DivideByHand(game);
            Assert.That(game.Options, Is.EqualTo(new[] { "3 for Wall (lethal)", "4 for Wall", "5 for Wall", "Cancel" }));
            game.Say("3 for Wall");
            Assert.That((game.Player(1).Life, wall.Zone, bear.Zone), Is.EqualTo((36, ZoneType.Graveyard, ZoneType.Graveyard)));
        }

        // 702.19c: the same for the loyalty of a planeswalker.
        [Test]
        public void TwoThatTrampleOverPlaneswalkersCountTogether()
        {
            var game = Start();
            var walker = game.Put(1, MockDecks.Card("Walker", "{3}", "Legendary Planeswalker — Jace", "+1: Draw a card."));
            ((IGameEffects)game.Engine).AddCounters(walker.InstanceId, "loyalty", 4);
            var (rhino, ox) = (game.Put(0, Named("Rhino", 5, 5, "Trample over planeswalkers")), game.Put(0, Named("Ox", 5, 5, "Trample over planeswalkers")));
            game.Attack((rhino, On(walker)), (ox, On(walker)));
            game.PassAround();
            while (game.State.Decision == DecisionType.Priority) game.Pass();

            game.Submit(Give(rhino, (Defender, 5)));
            game.AssertRejected(Give(ox, (On(walker), 3), (Defender, 2)), "4 damage");
            game.Submit(Give(ox, (On(walker), 4), (Defender, 1)));
            Assert.That((game.Player(1).Life, walker.Zone), Is.EqualTo((34, ZoneType.Graveyard)));
        }

        /// <summary>One attacker of the fights below: what it has, and who gets its damage.</summary>
        private sealed class Fighter
        {
            public CardInstance Card;
            public int Power;
            public bool Tramples;
            public bool IsDeadly;
            public List<CardInstance> Blockers = new List<CardInstance>();

            /// <summary>What each blocker gets, and as the last number the player. Null while that is open.</summary>
            public int[] Given;

            public IEnumerable<int[]> FindAll()
            {
                if (Blockers.Count == 0) return new[] { new[] { Power } };
                return Divide(Power, Blockers.Count + (Tramples ? 1 : 0)).Select(d => Tramples ? d : d.Append(0).ToArray());
            }

            private static IEnumerable<int[]> Divide(int amount, int parts) => parts == 1 ? new[] { new[] { amount } }
                : Enumerable.Range(0, amount + 1).SelectMany(n => Divide(amount - n, parts - 1).Select(rest => new[] { n }.Concat(rest).ToArray()));
        }

        /// <summary>The rule itself, for the damage of all attackers together.</summary>
        private static bool IsLegal(IReadOnlyList<(Fighter Fighter, int[] Given)> all) => all.All(a => a.Fighter.Blockers.Count == 0 || a.Given.Last() == 0 || a.Fighter.Blockers.All(b =>
        {
            var hits = all.Select(o => (o.Fighter.IsDeadly, Amount: o.Fighter.Blockers.IndexOf(b) is var i && i >= 0 ? o.Given[i] : 0)).ToList();
            return hits.Any(h => h.IsDeadly && h.Amount > 0) || hits.Sum(h => h.Amount) >= b.Toughness;
        }));

        private static IEnumerable<List<(Fighter, int[])>> Combine(IReadOnlyList<Fighter> fighters)
        {
            IEnumerable<List<(Fighter, int[])>> all = new[] { new List<(Fighter, int[])>() };
            foreach (var fighter in fighters)
            {
                all = all.SelectMany(before => (fighter.Given == null ? fighter.FindAll() : new[] { fighter.Given }).Select(g => before.Append((fighter, g)).ToList()));
            }
            return all;
        }

        // Every division of small fights is tried out: the game allows one exactly if the damage of the others can make all of it legal.
        [Test]
        public void TheGameAllowsExactlyWhatCanBecomeLegalAsAWhole([Range(1, 40)] int seed)
        {
            var random = new Random(seed);
            var game = Start();
            var blockers = Enumerable.Range(1, random.Next(1, 4)).Select(i => game.Put(1, Named("Wall " + i, 0, random.Next(1, 6), BlocksMany))).ToList();
            var fighters = Enumerable.Range(1, random.Next(2, 4)).Select(i =>
            {
                var fighter = new Fighter { Power = random.Next(1, 5), Tramples = random.Next(3) > 0, IsDeadly = random.Next(4) == 0 };
                fighter.Card = game.Put(0, Named("Beast " + i, fighter.Power, 9, string.Join(", ", new[] { fighter.Tramples ? "Trample" : null, fighter.IsDeadly ? "deathtouch" : null }.Where(t => t != null))));
                fighter.Blockers = blockers.Where(_ => random.Next(3) > 0).ToList();
                return fighter;
            }).ToList();
            Fight(game, fighters.Select(f => f.Card).ToList(), fighters.SelectMany(f => f.Blockers.Select(b => (b, f.Card))).ToArray());

            while (game.State.Decision == DecisionType.AssignDamage)
            {
                var now = fighters.Single(f => f.Card.InstanceId == game.State.AssigningCardId);
                AssignDamage As(int[] given) => Give(now.Card, now.Blockers.Select((b, i) => (On(b), given[i])).Append((Defender, given.Last())).Where(p => p.Item2 > 0).ToArray());
                var possible = Combine(fighters).Where(IsLegal).Select(all => string.Join("+", all.Single(a => a.Item1 == now).Item2)).ToList();
                var allowed = now.FindAll().Where(g => ActionRules.GetError(game.State, As(g)) == null).ToList();
                Assert.That(allowed.Select(g => string.Join("+", g)), Is.EquivalentTo(possible.Distinct()), now.Card.Name);

                // The usual division is one of them.
                var usual = LegalActionGenerator.GetDefaultAssignment(game.State, now.Card.InstanceId);
                Assert.That(ActionRules.GetError(game.State, new AssignDamage(0, now.Card.InstanceId, usual.ToArray())), Is.Null);

                // When the game asks for one amount after the other, each of them is offered.
                var wanted = allowed[random.Next(allowed.Count)];
                DivideByHand(game);
                while (game.State.PendingChoice != null)
                {
                    var asked = game.State.PendingChoice.Prompt;
                    var place = now.Blockers.FindIndex(b => asked.EndsWith($"for {b.Name}?", StringComparison.Ordinal));
                    game.Say($"{(place < 0 ? wanted.Last() : wanted[place])} for ");
                }
                now.Given = wanted;
            }
            foreach (var fighter in fighters.Where(f => f.Given == null)) fighter.Given = fighter.FindAll().Count() == 1 ? fighter.FindAll().Single() : null;
            if (fighters.Any(f => f.Given == null)) return; // Nothing could be chosen there, so the game did it.
            Assert.That(game.Player(1).Life, Is.EqualTo(40 - fighters.Sum(f => f.Given.Last())));
        }
    }
}

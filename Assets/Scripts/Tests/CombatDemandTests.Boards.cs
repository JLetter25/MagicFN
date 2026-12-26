using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;
using NUnit.Framework;

namespace Commander.Tests
{
    // Boards that were drawn at random. Every attack and every block on them is compared with the rules, worked out here in the plainest way: count for
    // all of them how many demands they meet.
    public sealed partial class CombatDemandTests
    {
        private const int Boards = 25;

        private static T Pick<T>(Random random, params T[] from) => from[random.Next(from.Length)];

        /// <summary>Every way to give each of so many creatures one of these things to do.</summary>
        private static IEnumerable<T[]> FindAll<T>(int creatures, IReadOnlyList<T> choices)
        {
            for (var code = 0; code < Math.Pow(choices.Count, creatures); code++)
            {
                var (rest, result) = (code, new T[creatures]);
                for (var i = 0; i < creatures; i++) (result[i], rest) = (choices[rest % choices.Count], rest / choices.Count);
                yield return result;
            }
        }

        [Test]
        public void NoAttackMeetsMoreDemandsThanTheGameAsksFor([Range(1, Boards)] int seed)
        {
            var random = new Random(seed);
            var game = new TestGame(3);
            for (var i = 0; i < 8; i++) game.Put(0, TestGame.Forest);
            // How many can attack each player and a planeswalker of player 2, with 9 for any number, and what each of them costs.
            var (most, costs) = (new[] { 9, 9, 1, 2 }.OrderBy(_ => random.Next()).ToArray(), new[] { 0, 0, 0, 1, 2 }.OrderBy(_ => random.Next()).ToArray());
            var walker = game.Put(2, MockDecks.Card("Walker", "{3}", "Planeswalker — Walker", most[2] == 1 ? "No more than one creature can attack Walker each combat." : "", loyalty: 4));
            if (most[2] != 1) most[2] = 9;
            Effects(game).AddCounters(walker.InstanceId, "loyalty", 4);
            for (var player = 1; player <= 2; player++)
            {
                if (most[player - 1] < 9) game.Put(player, Enchantment($"No more than {Name(most[player - 1])} can attack you each combat."));
                if (costs[player - 1] > 0) game.Put(player, Enchantment($"Creatures can't attack you unless their controller pays {{{costs[player - 1]}}} for each creature they control that's attacking you."));
            }
            costs[2] = 0;
            var targets = new[] { At(1), At(2), On(walker) };
            var all = Pick(random, 9, 9, 9, 1, 2);
            if (all < 9) game.Put(1, Enchantment($"No more than {Name(all)} can attack each combat."));
            var isTogether = random.Next(6) == 0;
            if (isTogether) game.Put(1, Enchantment("If a creature an opponent controls attacks, all creatures that opponent controls attack if able."));

            var creatures = new List<(CardInstance Card, int Has, int[] Goaders, bool IsNeverAlone, bool IsOnlyAlone)>();
            for (var i = 0; i < 4; i++)
            {
                var (has, goaders, kind) = (Pick(random, 0, 0, 1, 2), new[] { 1, 2 }.Where(_ => random.Next(3) == 0).ToArray(), random.Next(8));
                var text = Enumerable.Repeat(HasToAttack, has).ToList();
                if (kind == 0) text.Add("This creature can't attack alone.");
                if (kind == 1) text.Add("This creature can only attack alone.");
                var card = game.Put(0, Creature("Creature" + i, text.ToArray()));
                foreach (var player in goaders) Goad(game, card, player);
                creatures.Add((card, has, goaders, kind == 0, kind == 1));
            }
            Attacking(game);

            // From here on -1 is a creature that stays at home, and any other number is one of the targets.
            int Count(int i, int target, bool isAny) => target < 0 ? 0 : creatures[i].Has + (isTogether && isAny ? 1 : 0) + creatures[i].Goaders.Sum(g => targets[target].PlayerId is int p && p != g ? 2 : 1);
            int CountAll(int[] plan, bool isAny) => plan.Select((t, i) => Count(i, t, isAny)).Sum();
            int CostOf(int target) => target < 0 ? 0 : costs[target];
            bool IsAllowed(int[] plan)
            {
                var attacking = Enumerable.Range(0, plan.Length).Where(i => plan[i] >= 0).ToList();
                if (attacking.Count > all || attacking.GroupBy(i => plan[i]).Any(g => g.Count() > most[g.Key])) return false;
                return attacking.All(i => attacking.Count > 1 ? !creatures[i].IsOnlyAlone : !creatures[i].IsNeverAlone);
            }
            string Describe(int[] plan) => string.Join(", ", plan.Select((t, i) => $"{(t < 0 ? "nobody" : game.State.NameOf(targets[t]))} by {creatures[i].Has}/{string.Join("+", creatures[i].Goaders)}{(creatures[i].IsNeverAlone ? " never alone" : creatures[i].IsOnlyAlone ? " only alone" : "")}")) +
                $" with {string.Join(" ", most.Zip(costs, (m, c) => $"{m}/{c}"))} all:{all} together:{isTogether}";

            var plans = FindAll(4, new[] { -1, 0, 1, 2 }).ToList();
            var allowed = plans.Where(IsAllowed).ToList();
            foreach (var plan in plans)
            {
                var attacks = Enumerable.Range(0, 4).Where(i => plan[i] >= 0).Select(i => new AttackDeclaration(creatures[i].Card.InstanceId, targets[plan[i]])).ToArray();
                // Nobody has to pay, but a creature for which the player pays does as much as possible for that price.
                var best = allowed.Where(p => p.Select((t, i) => CostOf(t) == 0 || CostOf(t) == CostOf(plan[i])).All(isFree => isFree)).Max(p => CountAll(p, attacks.Length > 0));
                var isLegal = IsAllowed(plan) && CountAll(plan, attacks.Length > 0) == best;
                var error = ActionRules.GetError(game.State, new DeclareAttackers(0, attacks));
                Assert.That(error == null, Is.EqualTo(isLegal), () => $"{Describe(plan)}: {error}");
                if (!IsAllowed(plan) || isTogether) continue;

                // What the game makes of it is legal, and as many attacks as possible stay as they were.
                var whole = ActionRules.CompleteAttacks(game.State, 0, attacks);
                Assert.That(ActionRules.GetError(game.State, new DeclareAttackers(0, whole)), Is.Null, () => Describe(plan));
                var kept = allowed.Where(p => p.Select((t, i) => CostOf(t) == 0 || CostOf(t) == CostOf(plan[i])).All(isFree => isFree) && CountAll(p, true) == best).Max(p => p.Where((t, i) => t >= 0 && t == plan[i]).Count());
                Assert.That(whole.Count(attacks.Contains), Is.EqualTo(kept), () => Describe(plan));
            }
            foreach (var offer in LegalActionGenerator.GetLegalActions(game.State, 0).OfType<DeclareAttackers>()) Assert.That(ActionRules.GetError(game.State, offer), Is.Null);
            game.Submit(new BasicBot(0).Choose(game.State));
        }

        private static string Name(int number) => number == 1 ? "one creature" : "two creatures";

        [Test]
        public void NoBlockMeetsMoreDemandsThanTheGameAsksFor([Range(1, Boards)] int seed)
        {
            var random = new Random(seed);
            var game = new TestGame(3).Main();
            for (var i = 0; i < 4; i++) game.Put(1, TestGame.Forest);

            var attackers = new List<(CardInstance Card, int Least, int Most, int Wanted, int ByAll, bool Flies)>();
            for (var i = 0; i < 3; i++)
            {
                var (least, most, wanted, byAll, flies) = (Pick(random, 1, 1, 1, 2, 2, 3, 4), Pick(random, 9, 9, 9, 1), Pick(random, 0, 0, 1, 2), Pick(random, 0, 0, 0, 1, 2), random.Next(3) == 0);
                var text = Enumerable.Repeat(MustBeBlocked, wanted).Concat(Enumerable.Repeat(Lure, byAll)).ToList();
                if (least == 2) text.Add("Menace");
                if (least == 3) text.Add("This creature can't be blocked except by three or more creatures.");
                if (least == 4) text.Add("This creature can't be blocked unless all creatures defending player controls block it.");
                if (most == 1) text.Add("This creature can't be blocked by more than one creature.");
                if (flies) text.Add("Flying");
                attackers.Add((game.Put(0, Creature("Attacker" + i, text.ToArray())), least, most, wanted, byAll, flies));
            }
            var blockers = new List<(CardInstance Card, int Eager, int Most, bool IsNeverAlone, bool Reaches)>();
            for (var i = 0; i < 4; i++)
            {
                var (eager, most, isNeverAlone, reaches) = (Pick(random, 0, 0, 0, 1, 2), Pick(random, 1, 1, 1, 2, 9), random.Next(6) == 0, random.Next(2) == 0);
                var text = Enumerable.Repeat(HasToBlock, eager).ToList();
                if (most == 2) text.Add("This creature can block an additional creature each combat.");
                if (most == 9) text.Add("This creature can block any number of creatures.");
                if (isNeverAlone) text.Add(NotAlone);
                if (reaches) text.Add("Reach");
                blockers.Add((game.Put(1, Creature("Blocker" + i, text.ToArray())), eager, most, isNeverAlone, reaches));
            }
            var all = Pick(random, 9, 9, 9, 1, 2);
            if (all < 9) game.Put(2, Enchantment($"No more than {Name(all)} can block each combat."));
            var isTaxed = random.Next(6) == 0;
            if (isTaxed) game.Put(0, Enchantment("Creatures can't block unless their controller pays {1} for each of those creatures."));
            game.Attack(attackers.Select(a => (a.Card, At(1))).ToArray());
            game.PassAround();
            // "Target creature blocks this creature this turn if able."
            var asked = Enumerable.Range(0, 12).Where(_ => random.Next(8) == 0).Select(i => (Blocker: i / 3, Attacker: i % 3)).ToList();
            foreach (var (blocker, attacker) in asked) game.State.Combat.RequiredBlocks.Add(new BlockDeclaration(blockers[blocker].Card.InstanceId, attackers[attacker].Card.InstanceId));

            // Which attackers a creature blocks is one number, with one bit for each of them.
            bool Blocks(int set, int attacker) => (set >> attacker & 1) > 0;
            int Size(int set) => Enumerable.Range(0, 3).Count(a => Blocks(set, a));
            int CountAll(int[] plan) => plan.Select((set, b) => (set > 0 ? blockers[b].Eager : 0) + Enumerable.Range(0, 3).Where(a => Blocks(set, a)).Sum(a => attackers[a].ByAll)).Sum() +
                Enumerable.Range(0, 3).Where(a => plan.Any(set => Blocks(set, a))).Sum(a => attackers[a].Wanted) + asked.Count(a => Blocks(plan[a.Blocker], a.Attacker));
            bool IsAllowed(int[] plan)
            {
                var blocking = Enumerable.Range(0, 4).Where(b => plan[b] > 0).ToList();
                if (blocking.Count > all || (blocking.Count == 1 && blockers[blocking[0]].IsNeverAlone)) return false;
                if (blocking.Any(b => Size(plan[b]) > blockers[b].Most || Enumerable.Range(0, 3).Any(a => Blocks(plan[b], a) && attackers[a].Flies && !blockers[b].Reaches))) return false;
                return Enumerable.Range(0, 3).Select(a => (Count: plan.Count(set => Blocks(set, a)), Attacker: attackers[a])).All(a => a.Count == 0 || (a.Count >= a.Attacker.Least && a.Count <= a.Attacker.Most));
            }
            string Describe(int[] plan) => string.Join(", ", plan.Select((set, b) => $"{blockers[b].Eager}/{blockers[b].Most}{(blockers[b].IsNeverAlone ? "/never alone" : "")}{(blockers[b].Reaches ? "/reach" : "")} blocks {string.Join("+", Enumerable.Range(0, 3).Where(a => Blocks(set, a)))}")) +
                " with " + string.Join(" ", attackers.Select(a => $"{a.Least}-{a.Most}/{a.Wanted}/{a.ByAll}{(a.Flies ? "/flies" : "")}")) + $" all:{all} taxed:{isTaxed} asked:{string.Join(" ", asked)}";

            var plans = FindAll(4, Enumerable.Range(0, 8).ToList()).ToList();
            var allowed = plans.Where(IsAllowed).ToList();
            foreach (var plan in plans.Where(p => IsAllowed(p) || random.Next(10) == 0))
            {
                var blocks = Enumerable.Range(0, 4).SelectMany(b => Enumerable.Range(0, 3).Where(a => Blocks(plan[b], a)).Select(a => new BlockDeclaration(blockers[b].Card.InstanceId, attackers[a].Card.InstanceId))).ToArray();
                // Nobody has to pay, but a creature for which the player pays does as much as possible for that price.
                var free = isTaxed ? allowed.Where(p => p.Select((set, b) => set == 0 || plan[b] > 0).All(isFree => isFree)).ToList() : allowed;
                var best = free.Max(CountAll);
                var error = ActionRules.GetError(game.State, new DeclareBlockers(1, blocks));
                Assert.That(error == null, Is.EqualTo(IsAllowed(plan) && CountAll(plan) == best), () => $"{Describe(plan)}: {error}");
                if (!IsAllowed(plan)) continue;

                // What the game makes of it is legal, and as many blocks as possible stay as they were.
                var whole = ActionRules.CompleteBlocks(game.State, 1, blocks);
                Assert.That(ActionRules.GetError(game.State, new DeclareBlockers(1, whole)), Is.Null, () => Describe(plan));
                var kept = free.Where(p => CountAll(p) == best).Max(p => p.Select((set, b) => Size(set & plan[b])).Sum());
                Assert.That(whole.Count(blocks.Contains), Is.EqualTo(kept), () => Describe(plan));
            }
            game.Submit(new BasicBot(1).Choose(game.State));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Which creatures have to block, and what. As many demands as possible have to be met without breaking a restriction, and nobody has to pay for
    /// that (509.1c). Like <see cref="AttackDemands"/>, but one attacker may take several blockers, and one blocker may stop several attackers.
    /// </summary>
    internal sealed class BlockDemands
    {
        // What the rules need, such as a second blocker for menace, counts more than all demands, a demand more than all that a player has chosen, and
        // that more than what the game would add by itself. The steps are large enough for some thousand creatures.
        private const long ForRule = 10_000_000_000_000;
        private const long ForDemand = 100_000_000;
        private const long ForChoice = 10_000;
        private const long ForHelper = -1;

        /// <summary>So many combinations of attackers with menace are tried. Only a large board where nearly all of them are different has more.</summary>
        private const int MostTries = 2_000;

        private readonly GameState _state;
        private readonly IReadOnlyList<BlockDeclaration> _chosen;
        private readonly List<Attacker> _attackers;
        private readonly List<Blocker> _blockers = new List<Blocker>();
        private readonly Dictionary<(int BlockerId, int AttackerId), bool> _known;
        private readonly bool _isFree;
        private readonly int _limit;

        /// <param name="chosen">The blocks that the player has chosen. Each of them has to be possible by itself.</param>
        /// <param name="known">Which blocks are possible, as far as that was found out at this moment of the game.</param>
        public BlockDemands(GameState state, int playerId, IReadOnlyList<BlockDeclaration> chosen, Dictionary<(int BlockerId, int AttackerId), bool> known = null)
        {
            (_state, _chosen, _known, _limit) = (state, chosen, known ?? new Dictionary<(int BlockerId, int AttackerId), bool>(), ActionRules.GetBlockLimit(state, playerId));
            _attackers = state.Combat.Attackers.Where(a => a.DefendingPlayerId == playerId).Select(a => new Attacker(state, state.GetCard(a.CardId), playerId)).ToList();
            var mine = state.GetPlayer(playerId).Battlefield.Where(c => c.IsCreature).ToList();
            if (_attackers.All(a => a.Wanted + a.WantedByAll == 0) && state.Combat.RequiredBlocks.Count == 0 && mine.All(c => !c.Effective.Keywords.Any(IsDemand))) return;

            _isFree = ActionRules.GetBlockTax(state, new[] { default(BlockDeclaration) }) == null;
            _blockers.AddRange(mine.Select(card => new Blocker(this, card, chosen.Where(b => b.BlockerId == card.InstanceId).Select(b => b.AttackerId).ToList())));
        }

        private static bool IsDemand(string keyword) => Keyword.Is(keyword, Keyword.MustBlock) || keyword.StartsWith(Keyword.MustBlockCard, StringComparison.Ordinal);

        /// <summary>
        /// Blocks that meet more demands than those that were chosen, or null when there are none. Of the chosen ones as many stay as possible.
        /// </summary>
        public IReadOnlyList<BlockDeclaration> FindBetter()
        {
            // There cannot be more than if every block was possible, or if nothing was in the way of anything else.
            int CountMost(Blocker blocker, IEnumerable<int> met) => blocker.Eager + met.Where(m => m > 0).OrderByDescending(m => m).Take(blocker.Most).Sum();
            var now = CountMet(_chosen);
            if (now >= _blockers.Sum(b => CountMost(b, b.Demands)) + _attackers.Sum(a => a.Wanted)) return null;
            _blockers.RemoveAll(b => b.Met.All(m => m < 0));
            var most = _blockers.Sum(b => CountMost(b, b.Met)) + _attackers.Where((a, i) => _blockers.Any(b => b.Met[i] >= 0)).Sum(a => a.Wanted);
            if (now >= most) return null;

            var best = Solve(_blockers, Array.Empty<Blocker>(), most);
            if (IsLonely(best))
            {
                // Another creature blocks as well, whether or not it has to. Otherwise this one does not block.
                IEnumerable<Blocker> OneOfEach(IEnumerable<Blocker> blockers) => blockers.GroupBy(b => b.GetKey()).Select(g => g.First());
                var tries = OneOfEach(_blockers.Where(b => b.IsLonely)).SelectMany(lonely => OneOfEach(_blockers.Where(b => b != lonely)).Select(other => Solve(_blockers, new[] { lonely, other }, most)));
                best = tries.Append(Solve(_blockers.Where(b => !b.IsLonely).ToList(), Array.Empty<Blocker>(), most)).Where(b => b != null && !IsLonely(b)).OrderByDescending(GetGain).FirstOrDefault();
            }
            return best != null && CountMet(best) > now ? best : null;
        }

        /// <summary>What has to be done differently, for the first creature that is about.</summary>
        /// <param name="better">What <see cref="FindBetter"/> has found.</param>
        public string Explain(IReadOnlyList<BlockDeclaration> better)
        {
            var missing = better.Where(b => !_chosen.Contains(b)).OrderByDescending(CountMet).ThenBy(b => _chosen.Any(c => c.BlockerId == b.BlockerId) ? 0 : 1).First();
            var (blocker, attacker) = (_state.GetCard(missing.BlockerId), _state.GetCard(missing.AttackerId));
            var home = _chosen.Where(c => better.All(b => b.BlockerId != c.BlockerId)).Select(c => " instead of " + _state.GetCard(c.BlockerId).Name).FirstOrDefault();
            if (CountMet(missing) > 0) return $"{blocker.Name} has to block {attacker.Name}{home}.";
            // Which of several creatures does it is up to the player.
            var wanted = _attackers.FirstOrDefault(a => a.Wanted > 0 && better.Any(b => b.AttackerId == a.Card.InstanceId) && _chosen.All(c => c.AttackerId != a.Card.InstanceId));
            if (wanted != null) return $"{wanted.Card.Name} has to be blocked.";
            var eager = _blockers.First(b => b.Eager > 0 && better.Any(o => o.BlockerId == b.Card.InstanceId) && _chosen.All(c => c.BlockerId != b.Card.InstanceId));
            return $"{eager.Card.Name} has to block{home}.";
        }

        /// <summary>The demands that are about this blocker and this attacker.</summary>
        private int CountMet(BlockDeclaration block) => _blockers.Where(b => b.Card.InstanceId == block.BlockerId).Sum(b => b.Demands[_attackers.FindIndex(a => a.Card.InstanceId == block.AttackerId)]);

        private int CountMet(IReadOnlyList<BlockDeclaration> blocks) => blocks.Sum(CountMet) +
            _blockers.Where(b => blocks.Any(o => o.BlockerId == b.Card.InstanceId)).Sum(b => b.Eager) + _attackers.Where(a => blocks.Any(o => o.AttackerId == a.Card.InstanceId)).Sum(a => a.Wanted);

        private long GetGain(IReadOnlyList<BlockDeclaration> blocks) => blocks == null ? long.MinValue : CountMet(blocks) * ForDemand + blocks.Sum(b => _chosen.Contains(b) ? ForChoice : CountMet(b) == 0 ? ForHelper : 0);

        /// <summary>Only the blocks of this player count, and not those of others who are attacked (802.4b).</summary>
        private bool IsLonely(IReadOnlyList<BlockDeclaration> blocks) => blocks != null && blocks.Select(b => b.BlockerId).Distinct().Count() == 1 && _state.GetCard(blocks[0].BlockerId).HasKeyword(Keyword.CannotBlockAlone);

        /// <summary>The best that some of the creatures can do together.</summary>
        /// <param name="needed">Creatures that have to block something, whether or not that meets a demand.</param>
        /// <param name="most">The largest number of demands that can be met. There is no need to look for more.</param>
        private List<BlockDeclaration> Solve(IReadOnlyList<Blocker> blockers, IReadOnlyCollection<Blocker> needed, int most)
        {
            // An attacker that takes several blockers is either blocked by enough of them or by none, so both have to be tried.
            bool IsChosen(Attacker attacker) => _chosen.Any(c => c.AttackerId == attacker.Card.InstanceId);
            var groups = _attackers.Where((a, i) => a.Least > 1 && a.Least <= a.Most && blockers.Any(b => b.Met[i] >= 0 && (needed.Count > 0 || a.Wanted + b.Eager + b.Met[i] > 0 || IsChosen(a))))
                .GroupBy(a => a.GetKey(blockers, _attackers.IndexOf(a), _chosen)).Select(g => g.ToList()).ToList();
            var places = blockers.Select(b => (long)b.Most).OrderByDescending(m => m).Take(_limit).Sum();
            var start = groups.Select(g => IsChosen(g[0]) ? g.Count : 0).ToArray();
            int GetDistance(int[] counts) => counts.Zip(start, (n, s) => Math.Abs(n - s)).Sum();
            // What is closest to the choice of the player comes first, because it is often enough.
            var all = FindCounts(groups.Select(g => (g.Count, g[0].Least)).ToList(), places).Take(MostTries + 1).OrderBy(GetDistance).ToList();

            var best = (List<BlockDeclaration>)null;
            foreach (var sharing in FindSharing(blockers))
            {
                bool Try(int[] counts)
                {
                    var found = Solve(blockers, needed, sharing, groups.SelectMany((g, i) => g.Take(counts[i])).ToList());
                    if (GetGain(found) <= GetGain(best)) return false;
                    best = found;
                    return true;
                }

                bool IsEnough() => best != null && CountMet(best) >= most && _chosen.All(best.Contains);
                if (all.Count <= MostTries)
                {
                    foreach (var counts in all)
                    {
                        if (Try(counts) && IsEnough()) return best;
                    }
                    continue;
                }
                // Too many to try all of them, so this goes on from the best so far, with one attacker more, less, or instead of another.
                var now = Try(start) ? start : new int[groups.Count];
                Try(now);
                var left = MostTries;
                for (var next = now; next != null && !IsEnough();)
                {
                    now = next;
                    var steps = Enumerable.Range(0, groups.Count).SelectMany(i => new[] { (Plus: i, Minus: -1), (Plus: -1, Minus: i) })
                        .Concat(Enumerable.Range(0, groups.Count).SelectMany(i => Enumerable.Range(0, groups.Count).Where(k => k != i).Select(k => (Plus: i, Minus: k))));
                    next = steps.Select(step => now.Select((n, i) => n + (i == step.Plus ? 1 : 0) - (i == step.Minus ? 1 : 0)).ToArray())
                        .Where(n => n.Select((count, i) => count >= 0 && count <= groups[i].Count).All(isPossible => isPossible)).TakeWhile(_ => left-- > 0).FirstOrDefault(Try);
                }
            }
            return best;
        }

        /// <summary>
        /// Those that block several attackers while only so many creatures can block at all. Such a creature takes one of these places, however
        /// many it blocks, so each choice of them has to be tried.
        /// </summary>
        private IEnumerable<List<Blocker>> FindSharing(IReadOnlyList<Blocker> blockers)
        {
            if (_limit >= blockers.Count) return new[] { new List<Blocker>() };
            var groups = blockers.Where(b => b.Most > 1).GroupBy(b => b.GetKey()).Select(g => g.ToList()).ToList();
            return FindCounts(groups.Select(g => (g.Count, 1)).ToList(), _limit).Select(counts => groups.SelectMany((g, i) => g.Take(counts[i])).ToList());
        }

        /// <summary>Every number of things from each of these groups for which there is enough room.</summary>
        private static IEnumerable<int[]> FindCounts(IReadOnlyList<(int Count, int Size)> groups, long room, int from = 0)
        {
            if (from == groups.Count)
            {
                yield return new int[groups.Count];
                yield break;
            }
            for (var i = 0; i <= groups[from].Count && (long)i * groups[from].Size <= room; i++)
            {
                foreach (var counts in FindCounts(groups, room - (long)i * groups[from].Size, from + 1))
                {
                    counts[from] = i;
                    yield return counts;
                }
            }
        }

        /// <param name="open">Of the attackers that take several blockers, those that are blocked.</param>
        /// <returns>Null when there are not enough blockers for that.</returns>
        private List<BlockDeclaration> Solve(IReadOnlyList<Blocker> blockers, IReadOnlyCollection<Blocker> needed, List<Blocker> sharing, IReadOnlyCollection<Attacker> open)
        {
            var network = new GainNetwork();
            var isLimited = _limit < blockers.Count;
            var gate = network.AddPoint();
            if (isLimited) network.AddWay(GainNetwork.Start, gate, _limit - sharing.Count);
            var certain = new List<(int Least, Func<int> Count)>();
            var ends = _attackers.Select(attacker =>
            {
                var point = network.AddPoint();
                if (attacker.Least <= 1)
                {
                    network.AddWay(point, GainNetwork.End, 1, attacker.Wanted * ForDemand);
                    network.AddWay(point, GainNetwork.End, attacker.Most - 1);
                }
                else if (open.Contains(attacker))
                {
                    certain.Add((attacker.Least, network.AddWay(point, GainNetwork.End, attacker.Least, ForRule)));
                    network.AddWay(point, GainNetwork.End, attacker.Most - attacker.Least);
                }
                return point;
            }).ToList();

            // Creatures that can do the same go together, because there may be hundreds of tokens.
            var groups = new List<(List<Blocker> Alike, List<(Attacker Attacker, Func<int> Count)> Ways)>();
            foreach (var alike in blockers.Where(b => !isLimited || b.Most == 1 || sharing.Contains(b)).GroupBy(b => needed.Contains(b) || sharing.Contains(b) ? b.Card.InstanceId.ToString() : b.GetKey()).Select(g => g.ToList()))
            {
                var (one, point) = (alike[0], network.AddPoint());
                var from = isLimited && !sharing.Contains(one) ? gate : GainNetwork.Start;
                var first = network.AddWay(from, point, alike.Count, one.Eager * ForDemand + (needed.Contains(one) ? ForRule : 0));
                if (needed.Contains(one)) certain.Add((1, first));
                if (one.Most > 1) network.AddWay(from, point, alike.Count * (one.Most - 1));
                groups.Add((alike, _attackers.Select((attacker, i) => (attacker, Index: i)).Where(a => one.Met[a.Index] >= 0)
                    .Select(a => (a.attacker, network.AddWay(point, ends[a.Index], alike.Count, GetGain(one, a.Index)))).ToList()));
            }
            network.Solve();
            if (certain.Any(c => c.Count() < c.Least)) return null;

            var blocks = new List<BlockDeclaration>();
            foreach (var (alike, ways) in groups)
            {
                // In turn, so that nobody gets an attacker twice, or more than the others.
                var next = 0;
                foreach (var way in ways)
                {
                    for (var left = way.Count(); left > 0; left--) blocks.Add(new BlockDeclaration(alike[next++ % alike.Count].Card.InstanceId, way.Attacker.Card.InstanceId));
                }
            }
            return blocks;
        }

        private long GetGain(Blocker blocker, int index) => blocker.Met[index] * ForDemand + (blocker.Choices.Contains(_attackers[index].Card.InstanceId) ? ForChoice : blocker.Met[index] == 0 ? ForHelper : 0);

        private sealed class Attacker
        {
            public Attacker(GameState state, CardInstance card, int playerId)
            {
                Card = card;
                Least = card.HasKeyword(Keyword.NeedsThreeBlockers) ? 3 : card.HasKeyword(Keyword.Menace) ? 2 : 1;
                if (card.HasKeyword(Keyword.NeedsAllBlockers)) Least = Math.Max(Least, state.GetPlayer(playerId).Battlefield.Count(c => c.IsCreature));
                Most = card.HasKeyword(Keyword.OnlyOneBlocker) ? 1 : int.MaxValue;
                Wanted = card.Effective.Keywords.Count(k => Keyword.Is(k, Keyword.MustBeBlocked));
                WantedByAll = card.Effective.Keywords.Count(k => Keyword.Is(k, Keyword.MustBeBlockedByAll));
            }

            public CardInstance Card { get; }

            /// <summary>How many creatures it takes to block it.</summary>
            public int Least { get; }

            /// <summary>How many creatures can block it.</summary>
            public int Most { get; }

            /// <summary>How many effects say that something has to block it.</summary>
            public int Wanted { get; }

            /// <summary>How many effects say that everything has to block it that can.</summary>
            public int WantedByAll { get; }

            /// <summary>The same for attackers that are alike in everything that matters for blocks.</summary>
            public string GetKey(IEnumerable<Blocker> blockers, int index, IEnumerable<BlockDeclaration> chosen) =>
                $"{Least} {Most} {Wanted} {string.Join(",", blockers.Select(b => b.Met[index]))} {string.Join(",", chosen.Where(c => c.AttackerId == Card.InstanceId).Select(c => c.BlockerId))}";
        }

        private bool CanBlock(CardInstance blocker, Attacker attacker)
        {
            var (blockerId, attackerId) = (blocker.InstanceId, attacker.Card.InstanceId);
            if (!_known.TryGetValue((blockerId, attackerId), out var isPossible))
            {
                _known[(blockerId, attackerId)] = isPossible = ActionRules.GetBlockerError(_state, blocker.ControllerId, new BlockDeclaration(blockerId, attackerId)) == null;
            }
            return isPossible;
        }

        private sealed class Blocker
        {
            private readonly BlockDemands _all;
            private List<int> _met;

            public Blocker(BlockDemands all, CardInstance card, List<int> choices)
            {
                (_all, Card, Choices) = (all, card, choices);
                Most = Math.Min(all._attackers.Count, ActionRules.GetMostBlocks(card));
                Eager = card.Effective.Keywords.Count(k => Keyword.Is(k, Keyword.MustBlock));
                IsLonely = card.HasKeyword(Keyword.CannotBlockAlone);
                Demands = all._attackers.Select(a => a.WantedByAll + card.Effective.Keywords.Count(k => k == Keyword.MustBlockCard + a.Card.InstanceId) +
                    all._state.Combat.RequiredBlocks.Count(b => b.BlockerId == card.InstanceId && b.AttackerId == a.Card.InstanceId)).ToList();
            }

            public CardInstance Card { get; }

            /// <summary>The attackers that the player wants it to block.</summary>
            public List<int> Choices { get; }

            /// <summary>How many attackers it can block.</summary>
            public int Most { get; }

            /// <summary>How many effects say that it has to block, whatever that is.</summary>
            public int Eager { get; }

            /// <summary>Whether it can't block alone.</summary>
            public bool IsLonely { get; }

            /// <summary>For each attacker how many demands are about the two, whether or not it can block that.</summary>
            public List<int> Demands { get; }

            /// <summary>
            /// The same, but -1 when it cannot block that, or only for a price. Nobody has to pay, but a creature for which the player pays anyway
            /// has to do as much as possible for that.
            /// </summary>
            public List<int> Met => _met = _met ?? _all._attackers.Select((a, i) =>
                Choices.Contains(a.Card.InstanceId) || ((_all._isFree || Choices.Count > 0) && _all.CanBlock(Card, a)) ? Demands[i] : -1).ToList();

            /// <summary>The same for blockers that are alike in everything that matters for blocks.</summary>
            public string GetKey() => $"{Most} {Eager} {string.Join(",", Met)} {string.Join(",", Choices)}";
        }
    }
}

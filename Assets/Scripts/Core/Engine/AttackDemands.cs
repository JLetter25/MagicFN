using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>
    /// Which creatures have to attack, and whom. As many demands as possible have to be met without breaking a restriction, and nobody has to pay for
    /// that (508.1c, 508.1d). It is decided for all attackers together: when only two creatures can attack somebody, it is enough that two do, but it
    /// has to be two for which that counts most.
    /// </summary>
    internal sealed class AttackDemands
    {
        // A demand counts more than all that a player has chosen, and that more than what the game would add by itself. The steps are large enough for
        // some thousand creatures.
        private const long ForDemand = 100_000_000;
        private const long ForChoice = 10_000;
        private const long ForPlayer = 1;
        private const long ForHelper = -2;

        private readonly GameState _state;
        private readonly IReadOnlyList<AttackDeclaration> _chosen;
        private readonly List<GameTarget> _targets;
        private readonly Dictionary<(int AttackerId, GameTarget Target), bool> _known;
        private readonly List<Creature> _creatures;
        private readonly Dictionary<int, Creature> _byCard;

        /// <param name="chosen">The attacks that the player has chosen. Each of them has to be possible by itself.</param>
        /// <param name="isAttacking">Whether anything attacks, for "If a creature an opponent controls attacks, all creatures that opponent controls attack if able."</param>
        /// <param name="known">Which attacks are possible for nothing, as far as that was found out at this moment of the game.</param>
        public AttackDemands(GameState state, int playerId, IReadOnlyList<AttackDeclaration> chosen, bool isAttacking, Dictionary<(int AttackerId, GameTarget Target), bool> known = null)
        {
            (_state, _chosen, _targets, _known) = (state, chosen, ActionRules.FindAttackTargets(state, playerId), known ?? new Dictionary<(int AttackerId, GameTarget Target), bool>());
            var player = state.GetPlayer(playerId);
            var together = isAttacking ? state.FindRules(RuleType.AttacksTogether, player).Count() : 0;
            var choices = chosen.ToDictionary(a => a.AttackerId, a => a.Target);
            _creatures = player.Battlefield.Where(c => c.IsCreature)
                .Select(c => new Creature(this, c, ActionRules.FindAttackDuties(c, together), choices.TryGetValue(c.InstanceId, out var choice) ? choice : (GameTarget?)null)).ToList();
            _byCard = _creatures.ToDictionary(c => c.Card.InstanceId);
        }

        /// <summary>
        /// Attacks that meet more demands than those that were chosen, or null when there are none. Of the chosen ones as many stay as possible.
        /// </summary>
        public IReadOnlyList<AttackDeclaration> FindBetter()
        {
            var active = _creatures.Where(c => c.Duties.Count > 0 || c.Choice != null).ToList();
            var met = CountMet(_chosen);
            // There cannot be more than if every attack was possible, or if nobody was in the way of anybody else.
            if (met >= active.Sum(c => c.Duties.Count == 0 ? 0 : _targets.Select(c.CountMet).DefaultIfEmpty(0).Max()) || met >= active.Sum(c => c.Met.DefaultIfEmpty(0).Max(m => Math.Max(0, m)))) return null;

            var companions = active.Where(c => !c.Has(Keyword.OnlyAttacksAlone)).ToList();
            var best = Solve(companions);
            if (best.Attacks.Count == 1 && _state.GetCard(best.Attacks[0].AttackerId).HasKeyword(Keyword.CannotAttackAlone))
            {
                // Somebody else goes with it, also one that does not have to attack. Otherwise it stays at home.
                var pair = Solve(_creatures.Where(c => !c.Has(Keyword.OnlyAttacksAlone)), atLeast: 2);
                best = Solve(companions.Where(c => !c.Has(Keyword.CannotAttackAlone)));
                if (pair.Attacks.Count > 1 && pair.Gain > best.Gain) best = pair;
            }
            foreach (var creature in active.Where(c => c.Has(Keyword.OnlyAttacksAlone) && !c.Has(Keyword.CannotAttackAlone)))
            {
                var alone = Solve(new[] { creature });
                if (alone.Gain > best.Gain) best = alone;
            }
            return CountMet(best.Attacks) > met ? best.Attacks : null;
        }

        /// <summary>What has to be done differently, for the first creature that is about.</summary>
        /// <param name="better">What <see cref="FindBetter"/> has found.</param>
        public string Explain(IReadOnlyList<AttackDeclaration> better)
        {
            // First those that attack somebody else, because they may be in the way of others.
            var missing = better.Where(b => !_chosen.Contains(b) && CountMet(new[] { b }) > 0).OrderBy(b => _chosen.Any(c => c.AttackerId == b.AttackerId) ? 0 : 1)
                .ThenByDescending(b => CountMet(new[] { b })).First();
            var creature = _byCard[missing.AttackerId];
            var met = creature.Met[_targets.IndexOf(missing.Target)];
            bool HasPlace(GameTarget target) => target == missing.Target || better.Count(b => b.Target == target) < ActionRules.GetAttackLimit(_state, target);
            var isAboutWhom = creature.Choice != null || creature.Met.Any(m => m >= 0 && m != met);
            var whom = isAboutWhom ? " " + string.Join(" or ", _targets.Where((t, i) => creature.Met[i] == met && HasPlace(t)).Select(_state.NameOf)) : "";
            var home = _chosen.Where(c => better.All(b => b.AttackerId != c.AttackerId)).Select(c => " instead of " + _state.GetCard(c.AttackerId).Name).FirstOrDefault();
            return $"{creature.Card.Name} has to attack{whom}{home}{(ActionRules.IsGoaded(creature.Card) ? ", because it is goaded" : "")}.";
        }

        private int CountMet(IEnumerable<AttackDeclaration> attacks) => attacks.Sum(a => _byCard[a.AttackerId].CountMet(a.Target));

        /// <summary>The best that some of the creatures can do together.</summary>
        /// <param name="atLeast">How many of them have to attack, whether or not they meet a demand.</param>
        private (long Gain, List<AttackDeclaration> Attacks) Solve(IEnumerable<Creature> creatures, int atLeast = 0)
        {
            var network = new GainNetwork();
            var gate = network.AddPoint();
            network.AddWay(GainNetwork.Start, gate, ActionRules.GetCombatLimit(_state, "attack"));
            var ends = _targets.Select(target =>
            {
                var point = network.AddPoint();
                network.AddWay(point, GainNetwork.End, ActionRules.GetAttackLimit(_state, target));
                return point;
            }).ToList();

            // Creatures that can do the same go together, because there may be hundreds of tokens.
            var groups = new List<(Queue<Creature> Alike, List<(GameTarget Target, long Gain, Func<int> Count)> Ways)>();
            foreach (var alike in creatures.GroupBy(c => string.Join(",", c.Met.Select((_, i) => GetGain(c, i)))).Select(g => new Queue<Creature>(g)))
            {
                var point = network.AddPoint();
                network.AddWay(gate, point, alike.Count);
                groups.Add((alike, _targets.Select((target, i) => (target, Gain: GetGain(alike.Peek(), i), Index: i)).Where(t => t.Gain != null)
                    .Select(t => (t.target, t.Gain.Value, network.AddWay(point, ends[t.Index], alike.Count, t.Gain.Value))).ToList()));
            }
            network.Solve(atLeast);

            var (gain, attacks) = (0L, new List<AttackDeclaration>());
            foreach (var (alike, ways) in groups)
            {
                foreach (var way in ways)
                {
                    gain += way.Gain * way.Count();
                    for (var left = way.Count(); left > 0; left--) attacks.Add(new AttackDeclaration(alike.Dequeue().Card.InstanceId, way.Target));
                }
            }
            return (gain, attacks);
        }

        private long? GetGain(Creature creature, int index)
        {
            var met = creature.Met[index];
            if (met < 0) return null;
            return met * ForDemand + (_targets[index] == creature.Choice ? ForChoice : met == 0 ? ForHelper : 0) + (_targets[index].PlayerId != null ? ForPlayer : 0);
        }

        private bool IsFree(AttackDeclaration attack)
        {
            var key = (attack.AttackerId, attack.Target);
            if (!_known.TryGetValue(key, out var isFree)) _known[key] = isFree = ActionRules.CanBeRequired(_state, _state.GetCard(attack.AttackerId).ControllerId, attack, null);
            return isFree;
        }

        private sealed class Creature
        {
            private readonly AttackDemands _all;
            private List<int> _met;

            public Creature(AttackDemands all, CardInstance card, List<Func<GameTarget, bool>> duties, GameTarget? choice) => (_all, Card, Duties, Choice) = (all, card, duties, choice);

            public CardInstance Card { get; }
            public List<Func<GameTarget, bool>> Duties { get; }

            /// <summary>Whom the player wants it to attack.</summary>
            public GameTarget? Choice { get; }

            /// <summary>How many demands it meets by attacking each target, or -1 when it cannot attack that, or only for a price that nobody has to pay.</summary>
            public List<int> Met => _met = _met ?? FindMet();

            public bool Has(string keyword) => Card.HasKeyword(keyword);

            public int CountMet(GameTarget target) => Duties.Count(d => d(target));

            private List<int> FindMet()
            {
                AttackDeclaration At(GameTarget target) => new AttackDeclaration(Card.InstanceId, target);
                var paid = Choice is GameTarget choice ? ActionRules.GetAttackTax(_all._state, new[] { At(choice) })?.Text : null;
                return _all._targets.Select(t => t == Choice || _all.IsFree(At(t)) || (paid != null && ActionRules.CanBeRequired(_all._state, Card.ControllerId, At(t), paid)) ? CountMet(t) : -1).ToList();
            }
        }
    }
}

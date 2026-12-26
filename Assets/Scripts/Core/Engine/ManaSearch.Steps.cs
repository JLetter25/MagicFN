using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    internal sealed partial class ManaSearch
    {
        /// <summary>What is used later counts so much less, because it may never happen.</summary>
        private const long LessLater = 1_000_000;

        // These depend on what is searched for.
        private readonly List<Limit> _watched = new List<Limit>();
        private long _forWish;

        /// <summary>The cards that the player only wants to use, and those that are only used if need be, without a price. Those in a group do exactly the same.</summary>
        private readonly List<List<Source>> _wanted = new List<List<Source>>();
        private readonly List<List<Source>> _groups = new List<List<Source>>();

        /// <summary>The cards that have an ability with a price, or that are wanted for one thing and can do another. The search has to remember which of them are used.</summary>
        private readonly List<Source> _tracked = new List<Source>();

        /// <summary>One more use of a card, and what is needed after it. The first step is what the cost asks for.</summary>
        private sealed class Step
        {
            public Step Before;
            public Use Use;

            /// <summary>What was needed after its mana was spent, and before its price was added.</summary>
            public long Covered;

            /// <summary>What has been added: the cost, or the price of the use. Null for one without a price.</summary>
            public Demand Added;
            public long State;
            public long Weight;

            /// <summary>The most mana that the cards which have been used could have made.</summary>
            public int Spent;
        }

        /// <summary>Whether the cost can be paid at all.</summary>
        public bool IsPossible()
        {
            if (_ways.Count == 0) return false;
            // The less life it takes the better, and any way that the player survives is good enough.
            Prepare((source, use) => use.Life, 0, false);
            return Find(_life.Amount) is Step last && last.Weight <= _life.Amount;
        }

        /// <summary>Finds the way to pay that loses the least.</summary>
        /// <param name="weigh">What it means to the player to use a card in this way. Less than zero for what should be used if possible.</param>
        /// <param name="forWish">What it is worth to fulfill a wish of the spell.</param>
        /// <returns>Null when the cost cannot be paid.</returns>
        public ManaPlan FindBest(Func<ManaSource, CardUse, long> weigh, long forWish)
        {
            if (_ways.Count == 0) return null;
            Prepare(weigh, forWish, true);
            return Find(long.MinValue) is Step last ? CreatePlan(last) : null;
        }

        /// <summary>Leaves out what does the same as something else, and puts cards that do the same into groups.</summary>
        private void Prepare(Func<ManaSource, CardUse, long> weigh, long forWish, bool watchesLife)
        {
            _watched.Clear();
            if (_energy.CanRunOut) _watched.Add(_energy);
            if (_life.CanRunOut && watchesLife) _watched.Add(_life);
            _watched.AddRange(_spare);
            _forWish = forWish;
            _wanted.Clear();
            _groups.Clear();
            _tracked.Clear();
            var tracked = new List<List<Source>>();
            foreach (var source in _sources)
            {
                source.Sort(use => weigh(source.Of, use.Of) / (use.IsLater ? LessLater : 1));
                Join(source.Priced.Count > 0 || (source.Wanted.Count > 0 && source.Free.Count > 0) ? tracked : source.Wanted.Count > 0 ? _wanted : _groups, source);
            }
            foreach (var source in tracked.SelectMany(g => g.Select((s, i) => (Source: s, IsAnother: i > 0))))
            {
                // One bit stands for each of them. It takes very many to get past that.
                if (_tracked.Count == 64)
                {
                    source.Source.Priced.Clear();
                    source.Source.Wanted.Clear();
                    if (source.Source.Free.Count > 0) Join(_groups, source.Source);
                    continue;
                }
                source.Source.IsAnother = source.IsAnother;
                _tracked.Add(source.Source);
            }

            void Join(List<List<Source>> groups, Source source)
            {
                var group = groups.Find(g => g[0].IsAsGoodAs(source));
                if (group == null) groups.Add(new List<Source> { source });
                else group.Add(source);
            }
        }

        /// <param name="enough">The search ends as soon as a way weighs no more than this.</param>
        private Step Find(long enough)
        {
            var level = Begin();
            var best = Finish(level, enough);

            // Each round uses one more ability that costs mana.
            var (most, states) = (_pool.Mana.Sum(m => m.Count) + _sources.Sum(s => s.Most), 0);
            while (level.Count > 0 && states < MostStates && !(best?.Weight <= enough))
            {
                var next = new Dictionary<(ulong Used, long State), Step>();
                foreach (var entry in level)
                {
                    var (used, step) = (entry.Key.Used, entry.Value);
                    if (next.Count >= MostStates) break;
                    if (step.Weight >= best?.Weight) continue;
                    for (var i = 0; i < _tracked.Count; i++)
                    {
                        if (!CanUse(used, i)) continue;
                        foreach (var after in Apply(step, _tracked[i], _tracked[i].Priced))
                        {
                            // The other cards have to be able to make so much mana.
                            if (CountOpen(after.State) <= most - after.Spent) Keep(next, (used | 1UL << i, after.State), after);
                        }
                    }
                }
                if (Finish(next, enough) is Step found && !(best?.Weight <= found.Weight)) best = found;
                states += next.Count;
                level = next;
            }
            return best;
        }

        /// <summary>
        /// The first steps: what the cost asks for, and what the player wants to use for it. That comes before everything else, because otherwise
        /// other mana could take its place. It never pays for a price, so nothing is missed.
        /// </summary>
        private Dictionary<(ulong Used, long State), Step> Begin()
        {
            var begun = new Dictionary<long, Step>();
            var all = _watched.Sum(w => w.Amount * w.Place);
            foreach (var way in _ways) Keep(begun, way.State + all, new Step { State = way.State + all, Added = way, Weight = -_forWish * way.Granted });
            foreach (var group in _wanted) UseGroup(begun, group, s => s.Wanted, long.MinValue);

            var level = begun.ToDictionary(s => (0UL, s.Key), s => s.Value);
            for (var i = 0; i < _tracked.Count; i++)
            {
                if (_tracked[i].Wanted.Count == 0) continue;
                foreach (var entry in level.ToList())
                {
                    var (used, step) = (entry.Key.Item1, entry.Value);
                    if (CanUse(used, i)) foreach (var after in Apply(step, _tracked[i], _tracked[i].Wanted)) Keep(level, (used | 1UL << i, after.State), after);
                }
            }
            return level;
        }

        private bool CanUse(ulong used, int index) => (used >> index & 1) == 0 && !(_tracked[index].IsAnother && (used >> (index - 1) & 1) == 0);

        private static void Keep<TKey>(Dictionary<TKey, Step> best, TKey key, Step step)
        {
            if (!best.TryGetValue(key, out var old) || step.Weight < old.Weight) best[key] = step;
        }

        /// <summary>Pays for all that is left with the pool and with uses that cost no mana.</summary>
        /// <returns>The cheapest way, or null when it is not enough.</returns>
        private Step Finish(Dictionary<(ulong Used, long State), Step> begun, long enough)
        {
            // Some of those that are tracked can be used without a price, but only once.
            var open = begun;
            var both = 0UL;
            for (var i = 0; i < _tracked.Count; i++) if (_tracked[i].Free.Count > 0) both |= 1UL << i;
            for (var i = 0; both != 0; i++)
            {
                var bit = 1UL << i;
                if ((both & bit) == 0) continue;
                both &= ~bit;
                var next = new Dictionary<(ulong, long), Step>();
                foreach (var entry in open)
                {
                    var (used, step) = (entry.Key.Used, entry.Value);
                    Keep(next, (used & both, step.State), step);
                    if ((used & bit) == 0) foreach (var after in Apply(step, _tracked[i], _tracked[i].Free)) Keep(next, (used & both, after.State), after);
                }
                open = next;
            }
            var best = new Dictionary<long, Step>();
            foreach (var step in open.Values) Keep(best, step.State, step);

            // All of the pool comes before the rest.
            var spent = new Dictionary<long, Step>();
            foreach (var step in best.Values)
            {
                foreach (var covered in Cover(step.State, _pool)) Keep(spent, covered, new Step { Before = step, Use = _pool, Covered = covered, State = covered, Weight = step.Weight, Spent = step.Spent });
            }
            if (FindEnd(spent, enough) is Step early) return early;
            foreach (var group in _groups)
            {
                if (UseGroup(spent, group, s => s.Free, enough) is Step end) return end;
            }
            return FindEnd(spent, long.MaxValue);
        }

        /// <summary>The cheapest step after which nothing is needed any more, if it weighs little enough.</summary>
        private Step FindEnd(Dictionary<long, Step> steps, long enough)
        {
            Step best = null;
            foreach (var step in steps.Values)
            {
                if (step.State % _end == 0 && step.Weight <= enough && !(best?.Weight <= step.Weight)) best = step;
            }
            return best;
        }

        /// <summary>Tries to use one card after the other that all do the same.</summary>
        private Step UseGroup(Dictionary<long, Step> best, List<Source> group, Func<Source, List<Use>> usesOf, long enough)
        {
            var from = best.Values.ToList();
            foreach (var source in group)
            {
                var found = new Dictionary<long, Step>();
                foreach (var step in from)
                {
                    foreach (var after in Apply(step, source, usesOf(source)))
                    {
                        if (!best.TryGetValue(after.State, out var old) || after.Weight < old.Weight) Keep(found, after.State, after);
                    }
                }
                if (found.Count == 0) return null;
                foreach (var after in found) best[after.Key] = after.Value;
                if (FindEnd(found, enough) is Step end) return end;
                // Only from there another one of them can still change something.
                from = found.Values.ToList();
            }
            return null;
        }

        /// <summary>Lists what can come after a step, when a card is used in one of these ways.</summary>
        private IEnumerable<Step> Apply(Step step, Source source, List<Use> uses)
        {
            foreach (var use in uses)
            {
                foreach (var covered in Cover(step.State, use))
                {
                    foreach (var price in use.Prices ?? _noPrice)
                    {
                        yield return new Step { Before = step, Use = use, Covered = covered, Added = price, State = covered + (price?.State ?? 0), Weight = step.Weight + use.Weight, Spent = step.Spent + source.Most };
                    }
                }
            }
        }

        private readonly Demand[] _noPrice = { null };

        // ---------------------------------------------------------------- Spending the mana of one use

        private int CountOpen(long state, int need) => (int)(state / _places[need] % _sizes[need]);

        private int CountOpen(long state)
        {
            var count = 0;
            for (var need = 0; need < _sizes.Length; need++) count += CountOpen(state, need);
            return count;
        }

        /// <summary>
        /// Lists what can be needed after this mana has been spent. All of it is spent that pays for something, because fewer needs are never worse.
        /// It is empty when nothing can be spent, except for the pool.
        /// </summary>
        private List<long> Cover(long state, Use use)
        {
            var results = new List<long>();
            if (use != _pool)
            {
                foreach (var limit in _watched)
                {
                    var takes = limit.Takes(use.Of);
                    if (state / limit.Place % limit.Size < takes) return results;
                    state -= takes * limit.Place;
                }
            }
            Spend(state, use.Mana, 0, 0, use.Mana.Length == 0 ? 0 : use.Mana[0].Count, results);
            if (use != _pool) results.Remove(state);
            return results;
        }

        /// <param name="state">What is needed.</param>
        /// <param name="mana">All the mana.</param>
        /// <param name="index">The part of it that is spent now.</param>
        /// <param name="need">The first kind of need that it has not been offered to.</param>
        /// <param name="left">How much there is of it.</param>
        /// <param name="results">Gets what is needed in the end.</param>
        private void Spend(long state, (ulong Needs, int Count)[] mana, int index, int need, int left, List<long> results)
        {
            if (index == mana.Length)
            {
                if (!results.Contains(state)) results.Add(state);
                return;
            }
            var needs = mana[index].Needs;
            while (left > 0 && need < _sizes.Length && ((needs >> need & 1) == 0 || CountOpen(state, need) == 0)) need++;
            if (left == 0 || need == _sizes.Length)
            {
                Spend(state, mana, index + 1, 0, index + 1 < mana.Length ? mana[index + 1].Count : 0, results);
                return;
            }
            var (most, later) = (Math.Min(left, CountOpen(state, need)), 0);
            for (var other = need + 1; other < _sizes.Length; other++) if ((needs >> other & 1) != 0) later += CountOpen(state, other);
            // The needs that come after this one can only take so much of it.
            for (var count = most; count >= Math.Max(0, Math.Min(most, left - later)); count--)
            {
                Spend(state - count * _places[need], mana, index, need + 1, left - count, results);
            }
        }

        /// <summary>Finds out for what the mana of a use was spent.</summary>
        /// <returns>How much of which part of the mana went to which kind of need.</returns>
        private List<(int Index, int Need, int Count)> Trace(long state, long covered, (ulong Needs, int Count)[] mana)
        {
            var spent = new List<(int, int, int)>();
            return Try(state, 0, 0, mana.Length == 0 ? 0 : mana[0].Count) ? spent : throw new InvalidOperationException("The mana was not spent like this.");

            bool Try(long now, int index, int need, int left)
            {
                if (index == mana.Length) return now == covered;
                if (left == 0 || need == _sizes.Length) return Try(now, index + 1, 0, index + 1 < mana.Length ? mana[index + 1].Count : 0);
                var most = (mana[index].Needs >> need & 1) == 0 ? 0 : Math.Min(left, CountOpen(now, need) - CountOpen(covered, need));
                for (var count = most; count >= 0; count--)
                {
                    if (count > 0) spent.Add((index, need, count));
                    if (Try(now - count * _places[need], index, need + 1, left - count)) return true;
                    if (count > 0) spent.RemoveAt(spent.Count - 1);
                }
                return false;
            }
        }

        // ---------------------------------------------------------------- What comes out of it

        /// <summary>Mana from one use that is all the same, and what it is spent as.</summary>
        private sealed class Portion
        {
            public Portion(ComingMana mana)
            {
                Mana = mana;
            }

            public ComingMana Mana { get; }

            /// <summary>The type of each that is needed, and whether that is only later.</summary>
            public List<(ManaType Type, bool IsLater)> Spent { get; } = new List<(ManaType, bool)>();
            private IEnumerable<ManaType> Rest => Enumerable.Repeat(Mana.Types[0], Mana.Count - Spent.Count);
            public IEnumerable<ManaType> Types => Spent.Select(s => s.Type).Concat(Rest);

            /// <summary>What stays in the pool.</summary>
            public IEnumerable<ManaUnit> Left => Spent.Where(s => s.IsLater).Select(s => s.Type).Concat(Rest).Select(Mana.As);
        }

        /// <summary>Goes through the steps from the beginning and decides which mana pays for what.</summary>
        private ManaPlan CreatePlan(Step last)
        {
            var steps = new List<Step>();
            for (var step = last; step != null; step = step.Before) steps.Add(step);
            steps.Reverse();

            // What is still open of each kind, and which step asked for it: the first is the cost itself.
            var open = _sizes.Select(_ => new Stack<(int By, Need Need)>()).ToList();
            var paid = steps.Select(_ => new List<ManaUnit>()).ToList();
            var paysPrice = new bool[steps.Count];
            var portions = steps.Select(s => (s.Use == null ? Array.Empty<ComingMana>() : s.Use.Of?.Mana ?? _supply.Pool).Select(m => new Portion(m)).ToList()).ToList();
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                if (step.Use != null)
                {
                    foreach (var (index, need, count) in Trace(step.Before.State % _end, step.Covered % _end, step.Use.Mana))
                    {
                        for (var n = 0; n < count; n++)
                        {
                            var portion = portions[i].First(p => p.Spent.Count < p.Mana.Count && FindNeeds(p.Mana, step.Use.IsLater) == step.Use.Mana[index].Needs);
                            var (by, exact) = open[need].Pop();
                            var type = exact.FindType(portion.Mana).Value;
                            portion.Spent.Add((type, exact.IsLater));
                            if (by > 0 || !exact.IsLater) paid[by].Add(portion.Mana.As(type));
                            paysPrice[i] |= by > 0;
                        }
                    }
                }
                if (step.Added == null) continue;
                foreach (var (need, count) in step.Added.Parts) for (var n = 0; n < count; n++) open[need.Kind].Push((i, need));
            }

            var uses = new List<(int Order, CardUse Use, ManaOption Option)>();
            var left = new List<ManaUnit>();
            for (var i = 1; i < steps.Count; i++)
            {
                if (steps[i].Use.IsLater) continue;
                left.AddRange(portions[i].SelectMany(p => p.Left));
                if (!(steps[i].Use.Of is CardUse use)) continue;
                // Abilities with a price were found backwards. What leaves the battlefield comes as late as possible, because the others can count it.
                // What only helps to pay is no mana ability, so it comes last.
                var order = use.Option.Help != null ? steps.Count + 1 : steps[i].Added != null ? steps.Count - i : use.IsFirst ? -2 : !use.Leaves ? -1 : paysPrice[i] ? 0 : steps.Count;
                uses.Add((order, use, Decide(use, portions[i], paid[i])));
            }
            return new ManaPlan(uses.OrderBy(t => t.Order).Select(t => (t.Use, t.Option)).ToList(), paid[0], left, last.Weight);
        }

        /// <summary>The same mana ability, with everything that would be asked while it is used.</summary>
        private static ManaOption Decide(CardUse use, List<Portion> portions, List<ManaUnit> price)
        {
            var types = use.Chosen.Concat(portions.Where(p => p.Mana.Types.Count > 1).SelectMany(p => p.Types)).ToList();
            return use.Price == null && types.Count == 0 ? use.Option : use.Option.With(new ManaChoices(price, use.Price?.Terms.PhyrexianPaidWithLife ?? 0, types));
        }
    }
}

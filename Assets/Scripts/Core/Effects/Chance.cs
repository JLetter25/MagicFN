using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>"Flip a coin. If you win the flip, ... If you lose the flip, ..." (705)</summary>
    /// <remarks>Calling heads or tails makes no difference to the odds, so nobody is asked.</remarks>
    internal sealed class FlipCoin : Effect
    {
        private readonly Effect _win;
        private readonly Effect _lose;

        public FlipCoin(Effect win, Effect lose)
        {
            _win = win;
            _lose = lose;
        }

        /// <summary>For "that player flips a coin". What follows is still about the controller of the effect.</summary>
        public PlayerSet Who { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var hasWon = Flip(context, Who?.Find(context).FirstOrDefault());
            return (hasWon ? _win : _lose)?.Run(context) ?? Enumerable.Empty<ChoiceRequest>();
        }

        internal static bool Flip(EffectContext context, PlayerState player = null)
        {
            player = player ?? context.Controller;
            // Each effect that adds a coin doubles them. All but one are ignored, and nobody would keep one that loses.
            var coins = 1 << System.Math.Min(10, context.State.FindRules(RuleType.FlipsTwoCoins, player).Count());
            var hasWon = context.State.FindRules(RuleType.WinsFirstFlips, player).Any() && !context.State.History.Any(e => e.Type == TriggerType.FlipsCoin && e.PlayerId == player.PlayerId);
            for (var i = 0; i < coins; i++) hasWon |= context.State.Random.Next(2) == 0;
            context.Game.Write($"{player.Name} flips {(coins == 1 ? "a coin" : $"{coins} coins, ignores all but one,")} and {(hasWon ? "wins" : "loses")} the flip.");
            context.Game.Report(new TriggerEvent(TriggerType.FlipsCoin) { PlayerId = player.PlayerId, Amount = hasWon ? 1 : 0 });
            return hasWon;
        }
    }

    /// <summary>"Flip three coins. For each flip you win, ... For each flip you lose, ..."</summary>
    internal sealed class FlipCoins : Effect
    {
        /// <summary>Enough for any card, and an end for "until you lose a flip".</summary>
        private const int Maximum = 100;
        private readonly Amount _count;
        private readonly Effect _win;
        private readonly Effect _lose;

        /// <param name="count">How many, or null for "until you lose a flip".</param>
        /// <param name="win">What each won flip does, or null.</param>
        /// <param name="lose">What each lost flip does, or null.</param>
        public FlipCoins(Amount count, Effect win, Effect lose)
        {
            _count = count;
            _win = win;
            _lose = lose;
        }

        /// <summary>How many flips were won or lost. An effect that uses this is not repeated for each of them, but does everything at once (608.2f).</summary>
        internal static Amount CountOf(bool areWon) => new Amount(areWon ? "flips won" : "flips lost", c => c.Flips.Count(f => f == areWon));

        /// <summary>Whether what won flips do uses <see cref="CountOf"/>.</summary>
        internal bool WinsTogether { get; set; }

        /// <summary>The same for lost flips.</summary>
        internal bool LosesTogether { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var results = new List<bool>();
            context.Flips = results;
            var count = _count?.Evaluate(context) ?? Maximum;
            while (results.Count < count && results.Count < Maximum && (_count != null || results.Count == 0 || results[results.Count - 1])) results.Add(FlipCoin.Flip(context));
            foreach (var areWon in new[] { true, false })
            {
                var effect = areWon ? _win : _lose;
                var times = effect == null ? 0 : results.Count(r => r == areWon);
                if (areWon ? WinsTogether : LosesTogether) times = System.Math.Min(1, times);
                for (; times > 0; times--)
                {
                    foreach (var request in effect.Run(context)) yield return request;
                }
            }
        }
    }

    /// <summary>"Roll a d20.", and "Roll two d10" with their total. "The result" is <see cref="EffectContext.DieResult"/>. (706)</summary>
    internal sealed class RollDice : Effect
    {
        private readonly Amount _count;
        private readonly int _sides;

        public RollDice(Amount count, int sides)
        {
            _count = count;
            _sides = sides;
        }

        /// <summary>For "ignore the lower roll".</summary>
        internal bool OnlyHighest { get; set; }

        /// <summary>For "and add the number of cards in your hand", which belongs to the result. Below zero for "and subtract".</summary>
        internal Amount Plus { get; set; } = 0;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context) => Roll(context, _count.Evaluate(context), _sides, null, OnlyHighest, Plus.Evaluate(context));

        /// <param name="context">Gets the results.</param>
        /// <param name="wanted">How many dice.</param>
        /// <param name="sides">What kind of dice.</param>
        /// <param name="player">Who rolls them. Null for the player whose effect it is.</param>
        /// <param name="onlyHighest">All other rolls are ignored, as if they had never happened.</param>
        /// <param name="plus">What the instruction adds to the number on the die.</param>
        internal static IEnumerable<ChoiceRequest> Roll(EffectContext context, int wanted, int sides, PlayerState player = null, bool onlyHighest = false, int plus = 0)
        {
            player = player ?? context.Controller;
            var count = System.Math.Min(100, System.Math.Max(0, wanted));
            var more = count == 0 ? 0 : System.Math.Min(100, context.State.FindRules(RuleType.RollsOneMore, player).Count());
            var naturals = Enumerable.Range(0, count + more).Select(_ => context.State.Random.Next(sides) + 1).ToList();
            context.DieResults = System.Array.Empty<int>();
            if (count == 0) yield break;
            for (; more > 0; more--)
            {
                var lowest = naturals.Min();
                context.Game.Write($"{player.Name} rolls one die more and ignores a {lowest}.");
                naturals.Remove(lowest);
            }
            while (onlyHighest && naturals.Count > 1)
            {
                var lowest = naturals.Min();
                context.Game.Write($"{player.Name} ignores a {lowest}.");
                naturals.Remove(lowest);
            }
            context.Game.Write($"{player.Name} rolls {string.Join(", ", naturals)} on a die with {sides} sides.");
            var results = naturals.ToList();
            results[0] += plus;
            if (plus != 0) context.Game.Write($"With {System.Math.Abs(plus)} {(plus > 0 ? "added" : "subtracted")}, the result is {results[0]}.");
            foreach (var request in Shift(context, player, results)) yield return request;
            context.DieResults = results;
            context.Game.Report(new TriggerEvent(TriggerType.RollsDice) { PlayerId = player.PlayerId, Amount = results.Sum() });
            // "Whenever you roll a 6" looks at each die by itself.
            for (var i = 0; i < results.Count; i++)
            {
                context.Game.Report(new TriggerEvent(TriggerType.RollsDie) { PlayerId = player.PlayerId, Amount = results[i], Die = new DieRoll(naturals[i], results[i], sides) });
            }
        }

        /// <summary>"After you roll a die, you may pay 1 life. If you do, increase or decrease the result by 1." By then the player has seen all results (706.2a).</summary>
        private static IEnumerable<ChoiceRequest> Shift(EffectContext context, PlayerState player, List<int> results)
        {
            foreach (var rule in context.State.FindRules(RuleType.ShiftsDie, player).Where(r => !r.Source.WasUsedThisTurn(r.Ability)).ToList())
            {
                var (source, life, payment) = (rule.Source, rule.Ability.Rule.Number, new Outcome());
                var question = $"you rolled {string.Join(", ", results)}. Pay {life} life to increase or decrease {(results.Count == 1 ? "that" : "one result")} by 1?";
                foreach (var request in context.Game.Pay(player.PlayerId, new Cost { Life = life }, question, source, payment)) yield return request;
                if (!payment.IsSuccess) continue;
                source.UseOncePerTurn(rule.Ability);
                var changes = results.Distinct().OrderByDescending(r => r).SelectMany(r => new[] { (From: r, To: r + 1), (From: r, To: r - 1) }).ToList();
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{source.Name}: how do you change the result?", changes.Select((o, i) => new ChoiceOption($"{o.From} becomes {o.To}", value: i)), source.InstanceId);
                yield return ask;
                var (from, to) = changes[ask.Value];
                results[results.IndexOf(from)] = to;
                context.Game.Write($"{player.Name} changes the {from} to {to}.");
            }
        }
    }

    /// <summary>One die that somebody rolled (706.2).</summary>
    internal sealed class DieRoll
    {
        public DieRoll(int natural, int result, int sides) => (Natural, Result, Sides) = (natural, result, sides);

        /// <summary>What the die showed.</summary>
        public int Natural { get; }

        /// <summary>What that became after everything that was added or changed.</summary>
        public int Result { get; }
        public int Sides { get; }
    }

    /// <summary>The table of results below "Roll a d20": "1—9 | Draw a card."</summary>
    internal sealed class DieTable : Effect
    {
        private readonly IReadOnlyList<(int From, int To, Effect Effect)> _rows;

        public DieTable(IReadOnlyList<(int From, int To, Effect Effect)> rows) => _rows = rows;

        /// <summary>The same table with one more row, such as for "if the result is 0 or less".</summary>
        public DieTable With(int from, int to, Effect effect) => new DieTable(_rows.Append((from, to, effect)).ToList());

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            if (context.DieResults.Count == 0) return Enumerable.Empty<ChoiceRequest>();
            var result = context.DieResult;
            return _rows.FirstOrDefault(r => result >= r.From && result <= r.To).Effect?.Run(context) ?? Enumerable.Empty<ChoiceRequest>();
        }
    }

    /// <summary>"For each even result, ..." and "for each odd result, ...".</summary>
    internal sealed class ForEachResult : Effect
    {
        private readonly Amount _count;
        private readonly Effect _effect;

        public ForEachResult(Amount count, Effect effect)
        {
            _count = count;
            _effect = effect;
        }

        /// <summary>Whether the effect uses the count itself, and does everything at once.</summary>
        internal bool IsTogether { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var times = _count.Evaluate(context);
            for (var i = 0; i < (IsTogether ? System.Math.Min(1, times) : times); i++)
            {
                foreach (var request in _effect.Run(context)) yield return request;
            }
        }
    }
}

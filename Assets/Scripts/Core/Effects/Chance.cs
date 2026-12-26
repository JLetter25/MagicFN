using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>One coin that somebody flips. (705)</summary>
    /// <remarks>Calling heads or tails makes no difference to the odds, so nobody is asked.</remarks>
    internal sealed class Coin
    {
        /// <param name="player">Who flips it.</param>
        /// <param name="about">What it is for, such as the name of a creature. Null when only the number of coins matters.</param>
        public Coin(PlayerState player, string about = null)
        {
            Player = player;
            About = about;
        }

        public PlayerState Player { get; }
        public string About { get; }

        /// <summary>Whether the player has won the flip, or the coin came up heads when nobody can win it.</summary>
        public bool IsGood { get; private set; }

        /// <summary>Coins that are flipped at the same time belong together, because some cards count once for all of them.</summary>
        /// <param name="context">What makes them flip.</param>
        /// <param name="coins">They get their results.</param>
        /// <param name="areCalled">False for effects that only ask for heads or tails. Nobody wins or loses such a flip (705.2).</param>
        internal static IEnumerable<ChoiceRequest> Flip(EffectContext context, IReadOnlyList<Coin> coins, bool areCalled = true)
        {
            var state = context.State;
            bool IsSure(PlayerState player) => state.FindRules(RuleType.WinsFirstFlips, player).Any() && !state.History.Any(e => e.Type == TriggerType.FlipsCoin && e.PlayerId == player.PlayerId);
            var sure = coins.Select(o => o.Player).Distinct().Where(IsSure).ToList();
            var (open, numbers) = (new List<Coin>(), new Dictionary<Coin, int>());
            foreach (var coin in coins)
            {
                // Each effect that adds a coin doubles them, and all but one are ignored.
                var number = numbers[coin] = 1 << System.Math.Min(10, state.FindRules(RuleType.FlipsTwoCoins, coin.Player).Count());
                var good = 0;
                for (var i = 0; i < number; i++) if (state.Random.Next(2) == 0) good++;
                coin.IsGood = good > 0 || sure.Contains(coin.Player);
                if (good > 0 && good < number && !sure.Contains(coin.Player)) open.Add(coin);
            }
            // Which ones are ignored is chosen when all results are known.
            foreach (var player in state.TurnOrderFrom(state.ActivePlayerId))
            {
                foreach (var request in Keep(context, player, coins, open.Where(o => o.Player == player).ToList(), areCalled)) yield return request;
            }
            foreach (var coin in coins)
            {
                var isWinnable = areCalled || sure.Contains(coin.Player);
                var number = numbers[coin];
                context.Game.Write($"{coin.Player.Name} flips {(number == 1 ? "a coin" : $"{number} coins")}{(coin.About == null ? "" : $" for {coin.About}")}{(number == 1 ? "" : ", ignores all but one,")} and " +
                    (areCalled ? $"{(coin.IsGood ? "wins" : "loses")} the flip." : $"gets {(coin.IsGood ? "heads" : "tails")}."));
                context.Game.Report(new TriggerEvent(TriggerType.FlipsCoin) { PlayerId = coin.Player.PlayerId, Amount = !isWinnable ? NobodyWins : coin.IsGood ? 1 : 0 });
            }
        }

        /// <summary>The amount of the event when a flip had no winner and no loser. It is 1 for a flip that was won, and 0 for one that was lost.</summary>
        internal const int NobodyWins = -1;

        /// <param name="context">What makes them flip.</param>
        /// <param name="player">Who keeps one of several coins each time.</param>
        /// <param name="all">All coins of this time.</param>
        /// <param name="open">Those of them for which the player got both results.</param>
        /// <param name="areCalled">Whether it is about winning.</param>
        private static IEnumerable<ChoiceRequest> Keep(EffectContext context, PlayerState player, IReadOnlyList<Coin> all, IReadOnlyList<Coin> open, bool areCalled)
        {
            if (open.Count == 0) yield break;
            var (name, thumb) = (context.Source.Name, context.State.FindRules(RuleType.FlipsTwoCoins, player).First().Source.Name);
            var (good, bad) = areCalled ? ("wins", "loses") : ("heads", "tails");
            if (all.Count(o => o.Player == player) > 1 && open[0].About == null)
            {
                // Only the number counts, so one question is enough.
                var certain = all.Count(o => o.Player == player && o.IsGood && !open.Contains(o));
                var options = Enumerable.Range(0, open.Count + 1).Select(i => certain + open.Count - i).Select(n => new ChoiceOption(areCalled ? $"Win {n}" : $"{n} heads", value: n - certain));
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{name}: {thumb} lets you choose. How many of the {all.Count(o => o.Player == player)} {(areCalled ? "flips do you win" : "coins are heads")}?", options, context.Source.InstanceId);
                yield return ask;
                for (var i = ask.Value; i < open.Count; i++) open[i].IsGood = false;
                yield break;
            }
            foreach (var coin in open)
            {
                var what = areCalled ? "one coin that wins and one that loses" : "one coin with heads and one with tails";
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{name}: {thumb} gives you {what}{(coin.About == null ? "" : $" for {coin.About}")}. Which one counts?",
                    new[] { new ChoiceOption(areCalled ? "The one that wins" : "Heads", value: 1), new ChoiceOption(areCalled ? "The one that loses" : "Tails", value: 0) }, context.Source.InstanceId);
                yield return ask;
                coin.IsGood = ask.Value == 1;
            }
        }
    }

    /// <summary>"Flip a coin. If you win the flip, ... If you lose the flip, ..."</summary>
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
            var coin = new Coin(Who?.Find(context).FirstOrDefault() ?? context.Controller);
            foreach (var request in Coin.Flip(context, new[] { coin })) yield return request;
            var then = coin.IsGood ? _win : _lose;
            if (then != null) foreach (var request in then.Run(context)) yield return request;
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

        /// <summary>False for "each coin that comes up heads".</summary>
        internal bool AreCalled { get; set; } = true;

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var results = new List<bool>();
            var count = _count == null ? 1 : System.Math.Min(Maximum, _count.Evaluate(context));
            do
            {
                // A certain number of coins is flipped at the same time, and "until you lose" one after the other.
                var coins = Enumerable.Range(0, System.Math.Max(0, count)).Select(_ => new Coin(context.Controller)).ToList();
                foreach (var request in Coin.Flip(context, coins, AreCalled)) yield return request;
                results.AddRange(coins.Select(o => o.IsGood));
            }
            while (_count == null && results[results.Count - 1] && results.Count < Maximum);
            context.Flips = results;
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

    /// <summary>"Flip a coin for each opponent you have. For each flip you win, ... For each flip you lose, ... that player."</summary>
    internal sealed class FlipForPlayers : Effect
    {
        private readonly PlayerSet _who;
        private readonly Effect _win;
        private readonly Effect _lose;

        /// <param name="who">Everybody for whom there is a coin.</param>
        /// <param name="win">What each won flip does.</param>
        /// <param name="lose">What is done to the players whose flips were lost.</param>
        public FlipForPlayers(PlayerSet who, Effect win, Effect lose)
        {
            _who = who;
            _win = win;
            _lose = lose;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var flips = _who.Find(context).Select(p => (Player: p, Coin: new Coin(context.Controller, p.Name))).ToList();
            foreach (var request in Coin.Flip(context, flips.Select(f => f.Coin).ToList())) yield return request;
            for (var wins = flips.Count(f => f.Coin.IsGood); wins > 0; wins--)
            {
                foreach (var request in _win.Run(context)) yield return request;
            }
            var losers = flips.Where(f => !f.Coin.IsGood).Select(f => f.Player).ToList();
            foreach (var request in new ForEachPlayer(new PlayerSet("the players whose flips were lost", _ => losers), _lose).Run(context)) yield return request;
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

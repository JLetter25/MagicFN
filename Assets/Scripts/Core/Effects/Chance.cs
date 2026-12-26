using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>One coin that somebody flips. (705)</summary>
    internal sealed class Coin
    {
        /// <param name="player">Who flips it.</param>
        /// <param name="isFor">The card or player that it is for, when an instruction is about several. None when only the number of coins matters.</param>
        public Coin(PlayerState player, GameTarget isFor = default)
        {
            Player = player;
            For = isFor;
        }

        public PlayerState Player { get; }
        public GameTarget For { get; }

        /// <summary>Whether the player has won the flip, or the coin came up heads when nobody can win it.</summary>
        public bool IsGood { get; internal set; }

        /// <summary>True for heads. An effect can make it more than one coin, and then all but one of them are ignored.</summary>
        internal List<bool> Sides { get; set; }
    }

    /// <summary>
    /// The coins that a player flips for one instruction. The player calls heads or tails first and wins a flip that comes up like that, unless the
    /// card only asks for heads or tails: then nobody wins or loses (705.2).
    /// </summary>
    internal sealed class CoinFlips
    {
        private readonly EffectContext _context;
        private readonly PlayerState _player;
        private readonly bool _isCalled;
        private bool _callsHeads = true;

        /// <param name="context">The effect that says so.</param>
        /// <param name="player">Who calls. Null for the player whose effect it is.</param>
        /// <param name="isCalled">False for a card that only asks for heads or tails.</param>
        public CoinFlips(EffectContext context, PlayerState player = null, bool isCalled = true)
        {
            (_context, _player, _isCalled) = (context, player ?? context.Controller, isCalled);
        }

        /// <summary>The amount of a flip without a call. It is 1 for one that was won and 0 for one that was lost.</summary>
        internal const int NobodyWins = -1;

        /// <summary>Whether an effect says how the next coins of a player come up, so that a call would change nothing (705.3).</summary>
        private bool IsDecided(PlayerState player) =>
            _context.State.FindRules(RuleType.WinsFirstFlips, player).Any() && !_context.State.History.Any(e => e.Type == TriggerType.FlipsCoin && e.PlayerId == player.PlayerId);

        /// <summary>Asks for the call, which counts for all coins of the instruction. Has to be run before the first of them, also when nobody calls.</summary>
        /// <param name="coins">How many are flipped at once, or null for one after the other.</param>
        public IEnumerable<ChoiceRequest> Call(int? coins = 1)
        {
            if (!_isCalled || coins == 0 || (coins != null && IsDecided(_player))) yield break;
            var about = ChanceSubject.Find(_context, _player);
            var what = coins == 1 ? "the coin" : "the coins";
            var question = $"{_context.Source.Name}: heads or tails? Call {what}{(about.IsNone ? "" : $" for {_context.State.NameOf(about)}")}.";
            var ask = new ChoiceRequest(ChoiceType.CoinCall, _player.PlayerId, question, new[] { new ChoiceOption("Heads", value: 1), new ChoiceOption("Tails") }, _context.Source.InstanceId);
            yield return ask;
            _callsHeads = ask.Value == 1;
        }

        public IEnumerable<ChoiceRequest> Flip(Coin coin) => Flip(new[] { coin });

        /// <summary>Coins that are flipped at the same time belong together: some cards count once for all of them, and nothing happens before all of them lie there.</summary>
        /// <param name="coins">They get their results.</param>
        public IEnumerable<ChoiceRequest> Flip(IReadOnlyList<Coin> coins)
        {
            var (state, wanted) = (_context.State, !_isCalled || _callsHeads);
            var decided = coins.Select(o => o.Player).Distinct().Where(IsDecided).ToList();
            foreach (var coin in coins)
            {
                // Each effect that adds a coin doubles them, and all but one are ignored.
                var number = 1 << System.Math.Min(10, state.FindRules(RuleType.FlipsTwoCoins, coin.Player).Count());
                coin.Sides = Enumerable.Range(0, number).Select(_ => state.Random.Next(2) == 0).ToList();
                // The effect decides about it, whatever it really shows, and the player wins with it, also when nobody else would (ruling of Edgar, King of Figaro).
                if (decided.Contains(coin.Player)) coin.Sides[0] = true;
                coin.IsGood = decided.Contains(coin.Player) || coin.Sides.Contains(wanted);
            }
            // Which ones are ignored is chosen when all results are known.
            foreach (var player in state.TurnOrderFrom(state.ActivePlayerId).Where(o => !decided.Contains(o)))
            {
                foreach (var request in Keep(player, coins, coins.Where(o => o.Player == player && o.Sides.Distinct().Count() > 1).ToList())) yield return request;
            }
            foreach (var coin in coins)
            {
                var isDecided = decided.Contains(coin.Player);
                var kept = isDecided ? 0 : coin.Sides.IndexOf(coin.IsGood == wanted);
                var subject = ChanceSubject.Find(_context, coin.Player, coin.For);
                var happened = new CoinFlipped(coin.Player.PlayerId, _context.Source.InstanceId, subject, coin.Sides.Select((s, i) => new CoinResult(s, i != kept)).ToList(),
                    _isCalled && !isDecided ? _callsHeads : (bool?)null, _isCalled || isDecided ? coin.IsGood : (bool?)null);
                _context.Game.Show(happened, Describe(coin.Player, happened));
                _context.Game.Report(new TriggerEvent(TriggerType.FlipsCoin) { PlayerId = coin.Player.PlayerId, Amount = happened.HasWon is bool hasWon ? hasWon ? 1 : 0 : NobodyWins });
            }
        }

        /// <param name="player">Who keeps one of several coins each time.</param>
        /// <param name="all">All coins of this time.</param>
        /// <param name="open">Those of them for which the player got both results.</param>
        private IEnumerable<ChoiceRequest> Keep(PlayerState player, IReadOnlyList<Coin> all, IReadOnlyList<Coin> open)
        {
            if (open.Count == 0) yield break;
            var (name, thumb) = (_context.Source.Name, _context.State.FindRules(RuleType.FlipsTwoCoins, player).First().Source.Name);
            if (all.Count(o => o.Player == player) > 1 && open[0].For.IsNone)
            {
                // Only the number counts, so one question is enough.
                var certain = all.Count(o => o.Player == player && o.IsGood && !open.Contains(o));
                var options = Enumerable.Range(0, open.Count + 1).Select(i => certain + open.Count - i).Select(n => new ChoiceOption(_isCalled ? $"Win {n}" : $"{n} heads", value: n - certain));
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{name}: {thumb} lets you choose. How many of the {all.Count(o => o.Player == player)} {(_isCalled ? "flips do you win" : "coins are heads")}?", options, _context.Source.InstanceId);
                yield return ask;
                for (var i = ask.Value; i < open.Count; i++) open[i].IsGood = false;
                yield break;
            }
            foreach (var coin in open)
            {
                var what = _isCalled ? "one coin that wins and one that loses" : "one coin with heads and one with tails";
                var about = ChanceSubject.Find(_context, player, coin.For);
                var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, $"{name}: {thumb} gives you {what}{(about.IsNone ? "" : $" for {_context.State.NameOf(about)}")}. Which one counts?",
                    new[] { new ChoiceOption(_isCalled ? "The one that wins" : "Heads", value: 1), new ChoiceOption(_isCalled ? "The one that loses" : "Tails", value: 0) }, _context.Source.InstanceId);
                yield return ask;
                coin.IsGood = ask.Value == 1;
            }
        }

        private string Describe(PlayerState player, CoinFlipped flip)
        {
            string Side(bool isHeads) => isHeads ? "heads" : "tails";
            var about = $"{_context.Source.Name}{(flip.Subject.IsNone ? "" : $" ({_context.State.NameOf(flip.Subject)})")}";
            var result = Side(flip.Coins.First(c => !c.IsIgnored).IsHeads);
            var shown = flip.Coins.Count == 1 ? result : $"{string.Join(", ", flip.Coins.Select(c => Side(c.IsHeads)))}, and ignores all but one: {result}";
            return $"{player.Name} {(flip.CalledHeads is bool call ? $"calls {Side(call)} and flips" : "flips")} {(flip.Coins.Count == 1 ? "a coin" : $"{flip.Coins.Count} coins")} for {about}: {shown}." +
                   (flip.HasWon is bool hasWon ? $" {player.Name} {(hasWon ? "wins" : "loses")} the flip." : "");
        }
    }

    /// <summary>Finds what a coin or a die is for, so that everybody can see it.</summary>
    internal static class ChanceSubject
    {
        /// <param name="context">The effect.</param>
        /// <param name="player">Who flips or rolls.</param>
        /// <param name="isFor">What it is for, if the effect knows.</param>
        /// <returns>None when it is for nothing in particular, or for a card that not everybody may know.</returns>
        public static GameTarget Find(EffectContext context, PlayerState player, GameTarget isFor = default)
        {
            if (isFor.PlayerId != null) return isFor;
            var card = isFor.CardId is int cardId && context.State.TryGetCard(cardId, out var known) ? known : context.Trigger?.Card;
            if (IsOpen(context, card)) return GameTarget.Card(card.InstanceId);
            return context.Targets.FirstOrDefault(t => t.PlayerId is int id ? id != player.PlayerId : t.CardId is int target && context.State.TryGetCard(target, out var found) && IsOpen(context, found));
        }

        private static bool IsOpen(EffectContext context, CardInstance card) => card != null && card != context.Source && !card.HasLeftGame && (card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Stack);
    }

    /// <summary>"Flip a coin. If you win the flip, ... If you lose the flip, ..." (705)</summary>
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
            var player = Who?.Find(context).FirstOrDefault() ?? context.Controller;
            var (flips, coin) = (new CoinFlips(context, player), new Coin(player));
            foreach (var request in flips.Call().Concat(flips.Flip(coin))) yield return request;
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

        /// <summary>For "each coin that comes up heads". Heads is what counts as won then.</summary>
        public bool OnlyShowsSides { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var results = new List<bool>();
            var count = _count == null ? 1 : System.Math.Min(Maximum, System.Math.Max(0, _count.Evaluate(context)));
            var flips = new CoinFlips(context, isCalled: !OnlyShowsSides);
            foreach (var request in flips.Call(_count == null ? (int?)null : count)) yield return request;
            do
            {
                // A certain number of coins is flipped at the same time, and "until you lose" one after the other.
                var coins = Enumerable.Range(0, count).Select(_ => new Coin(context.Controller)).ToList();
                foreach (var request in flips.Flip(coins)) yield return request;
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
            var coins = _who.Find(context).Select(p => new Coin(context.Controller, GameTarget.Player(p.PlayerId))).ToList();
            var flips = new CoinFlips(context);
            foreach (var request in flips.Call(coins.Count).Concat(flips.Flip(coins))) yield return request;
            for (var wins = coins.Count(o => o.IsGood); wins > 0; wins--)
            {
                foreach (var request in _win.Run(context)) yield return request;
            }
            var losers = coins.Where(o => !o.IsGood).Select(o => context.State.GetPlayer(o.For.PlayerId.Value)).ToList();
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
            var rolls = naturals.Select(n => new DieResult(n, false)).ToList();
            // The one that counts does not matter when two show the same.
            void Ignore(int number) => rolls[rolls.FindIndex(r => r.Number == number && !r.IsIgnored)] = new DieResult(number, true);
            for (; more > 0; more--)
            {
                var lowest = naturals.Min();
                context.Game.Write($"{player.Name} rolls one die more and ignores a {lowest}.");
                naturals.Remove(lowest);
                Ignore(lowest);
            }
            while (onlyHighest && naturals.Count > 1)
            {
                var lowest = naturals.Min();
                context.Game.Write($"{player.Name} ignores a {lowest}.");
                naturals.Remove(lowest);
                Ignore(lowest);
            }
            var results = naturals.ToList();
            results[0] += plus;
            var subject = ChanceSubject.Find(context, player);
            var about = $"{context.Source.Name}{(subject.IsNone ? "" : $" ({context.State.NameOf(subject)})")}";
            context.Game.Show(new DiceRolled(player.PlayerId, context.Source.InstanceId, subject, sides, rolls, results.ToList(), isChange: false),
                $"{player.Name} rolls {string.Join(", ", naturals)} on a die with {sides} sides for {about}.");
            if (plus != 0) context.Game.Write($"With {System.Math.Abs(plus)} {(plus > 0 ? "added" : "subtracted")}, the result is {results[0]}.");
            foreach (var request in Shift(context, player, results, sides)) yield return request;
            context.DieResults = results;
            context.Game.Report(new TriggerEvent(TriggerType.RollsDice) { PlayerId = player.PlayerId, Amount = results.Sum() });
            // "Whenever you roll a 6" looks at each die by itself.
            for (var i = 0; i < results.Count; i++)
            {
                context.Game.Report(new TriggerEvent(TriggerType.RollsDie) { PlayerId = player.PlayerId, Amount = results[i], Die = new DieRoll(naturals[i], results[i], sides) });
            }
        }

        /// <summary>"After you roll a die, you may pay 1 life. If you do, increase or decrease the result by 1." By then the player has seen all results (706.2a).</summary>
        private static IEnumerable<ChoiceRequest> Shift(EffectContext context, PlayerState player, List<int> results, int sides)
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
                context.Game.Show(new DiceRolled(player.PlayerId, source.InstanceId, GameTarget.None, sides, results.Select(r => new DieResult(r, false)).ToList(), results.ToList(), isChange: true),
                    $"{player.Name} changes the {from} to {to}.");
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

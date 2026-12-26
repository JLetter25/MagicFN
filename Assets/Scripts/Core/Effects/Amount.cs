using System;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>A number in an effect: fixed, chosen as {X}, or counted when it is needed.</summary>
    public sealed class Amount
    {
        private readonly Func<EffectContext, int> _evaluate;

        public Amount(string text, Func<EffectContext, int> evaluate)
        {
            Text = text;
            _evaluate = evaluate;
        }

        public string Text { get; }

        public static Amount X => new Amount("X", c => c.X);

        /// <summary>What the effect before this one did, as in "Draw that many cards."</summary>
        public static Amount ThatMany => new Amount("that many", c => c.LastAmount) { IsOfLastEffect = true };

        internal static Amount OfPrevented => new Amount("the damage prevented this way", c => c.PreventedAmount);

        /// <summary>It is <see cref="ThatMany"/>, and changes with every effect.</summary>
        internal bool IsOfLastEffect { get; private set; }

        /// <summary>For "each player discards their hand, then draws that many cards": what the effect before did to this player.</summary>
        internal static Amount ThatManyOfPlayer => new Amount("that many",
            c => c.CurrentPlayerId is int id && c.AmountByPlayer.TryGetValue(id, out var n) ? n : 0);
        internal static Amount GreatestOfPlayers => new Amount("the greatest number", c => c.AmountByPlayer.Values.DefaultIfEmpty(0).Max());

        /// <summary>The number in the event that set off the trigger, such as the damage dealt.</summary>
        public static Amount FromTrigger => new Amount("that much", c => c.Trigger?.Amount ?? 0);

        public static implicit operator Amount(int number) => new Amount(number.ToString(), _ => number);

        public int Evaluate(EffectContext context) => Numbers.Limit(_evaluate(context));

        public static Amount CountOf(CardFilter filter, ZoneType zone = ZoneType.Battlefield) =>
            new Amount("the number of " + filter.Text, c => filter.FindIn(zone, c).Count());

        public static Amount PowerOf(CardSet cards) =>
            new Amount("power of " + cards.Text, c => cards.Recall(c).Select(card => Math.Max(0, c.Remember(card).Power)).DefaultIfEmpty(0).Sum());

        public static Amount ToughnessOf(CardSet cards) =>
            new Amount("toughness of " + cards.Text, c => cards.Recall(c).Select(card => Math.Max(0, c.Remember(card).Toughness)).DefaultIfEmpty(0).Sum());

        public static Amount CountersOn(CardSet cards, string type) =>
            new Amount($"{type} counters on {cards.Text}", c => cards.Recall(c).Sum(card => c.Remember(card).Counters.TryGetValue(type, out var n) ? n : 0));

        /// <summary>How many mana symbols of these colors there are in the mana costs of the player's permanents. Hybrid symbols count once.</summary>
        internal static Amount Devotion(params ManaType[] colors) => new Amount("your devotion to " + string.Join(" and ", colors),
            c => c.Controller.Battlefield.Sum(card => card.Face.ManaCost?.Symbols.Count(s => s.Types.Any(colors.Contains)) ?? 0) + c.State.FindRules(RuleType.MoreDevotion, c.Controller).Sum(r => r.Ability.Rule.Number));

        public static Amount CardsInHand(PlayerSet players) =>
            new Amount("cards in hand of " + players.Text, c => players.Find(c).Sum(p => p.Hand.Count));

        public static Amount ManaValueOf(CardSet cards) =>
            new Amount("mana value of " + cards.Text, c => cards.Recall(c).Sum(card => c.Remember(card).ManaValue));

        /// <summary>For "that card's mana value" after it was put onto the battlefield: that of the card where it came from (608.2h).</summary>
        internal static Amount ManaValueOfCardsPut => new Amount("mana value of the cards before that", c => c.CardsPut.Sum(card => card.ManaValue));

        public static Amount GreatestPowerOf(CardFilter filter) =>
            new Amount("the greatest power among " + filter.Text, c => filter.FindIn(ZoneType.Battlefield, c).Select(card => card.Power).DefaultIfEmpty(0).Max());

        public Amount Times(int factor) => new Amount($"{factor} x {Text}", c => Numbers.Multiply(_evaluate(c), factor));
        public Amount Times(Amount factor) => new Amount($"{Text} x {factor.Text}", c => Numbers.Multiply(_evaluate(c), factor.Evaluate(c)));

        /// <summary>For "it gets +1/+1 for each other creature": other than what gets it, and not than the source of the ability.</summary>
        internal Amount OtherThanReceiver() => new Amount(Text, c =>
        {
            var before = c.OtherThan;
            c.OtherThan = c.Receiver ?? before;
            var number = _evaluate(c);
            c.OtherThan = before;
            return number;
        });
        /// <summary>For an X that counts twice, although what it is about changes in between: the first time decides (608.2h).</summary>
        internal Amount Once() => new Amount(Text, c => c.Settled.TryGetValue(this, out var number) ? number : c.Settled[this] = _evaluate(c));
        internal Amount NotNegative() => new Amount(Text, c => Math.Max(0, _evaluate(c)));
        public Amount Negate() => new Amount("-" + Text, c => -_evaluate(c));
        internal Amount Half(bool roundsUp) => new Amount("half " + Text, c => (Math.Max(0, _evaluate(c)) + (roundsUp ? 1 : 0)) / 2);
        public Amount Plus(int number) => new Amount($"{Text} + {number}", c => Numbers.Add(_evaluate(c), number));

        public override string ToString() => Text;
    }

    /// <summary>A yes-or-no question about the game, as in "if you control a Plains".</summary>
    public sealed class Condition
    {
        private readonly Func<EffectContext, bool> _isMet;

        public Condition(string text, Func<EffectContext, bool> isMet)
        {
            Text = text;
            _isMet = isMet;
        }

        public string Text { get; }

        public bool IsMet(EffectContext context) => _isMet(context);

        public static Condition AtLeast(int number, CardFilter filter, ZoneType zone = ZoneType.Battlefield) =>
            new Condition($"{number} or more {filter.Text}", c => filter.FindIn(zone, c).Take(number).Count() == number);

        public static Condition AtMost(int number, CardFilter filter) =>
            new Condition($"{number} or fewer {filter.Text}", c => filter.FindIn(ZoneType.Battlefield, c).Take(number + 1).Count() <= number);

        /// <summary>The spell was cast with this <see cref="Cards.CastingOption"/>. For the spell itself while it resolves, and for abilities of the permanent it has become.</summary>
        public static Condition CastWith(string option) => OfPayment("cast with " + option, paid => Cards.CastingOption.Includes(paid, option));

        /// <param name="text">What it asks.</param>
        /// <param name="fits">Gets what was paid for the spell, or null.</param>
        internal static Condition OfPayment(string text, Func<string, bool> fits) => new Condition(text, c => fits(FindOption(c))) { IsAboutPayment = true };

        /// <summary>It only asks which costs were chosen for a spell, and that is known before the targets are chosen (601.2b, 601.2c).</summary>
        internal bool IsAboutPayment { get; private set; }

        /// <summary>Nobody has put the counters of tribute on it, also when it is gone by now (702.104b).</summary>
        internal static readonly Condition TributeWasNotPaid = new Condition("tribute wasn't paid", c => !(c.IsSourceStillThere ? c.Source.IsTributePaid : c.Remember(c.Source).IsTributePaid));

        /// <summary>Also for a card with two kickers, whichever of them was paid.</summary>
        internal static Condition WasKicked => OfPayment("it was kicked", IsKicked);

        /// <param name="options">What was paid for a spell, or null.</param>
        internal static bool IsKicked(string options) =>
            Cards.CastingOption.Split(options).Any(o => o == Keyword.Kicker || o.StartsWith(Cards.OracleParser.KickedWith, System.StringComparison.Ordinal));

        /// <summary>"It was kicked with its {G} kicker."</summary>
        internal static Condition WasKickedWith(string mana) => OfPayment($"it was kicked with its {mana} kicker",
            paid => Cards.CastingOption.Includes(paid, Cards.OracleParser.KickedWith + mana));

        /// <summary>The card itself only knows it once it is a permanent. "When you cast this spell" happens before that.</summary>
        internal static string FindOption(EffectContext c) => c.Item?.Kind == StackItemKind.Spell ? c.Item.CastingOption : c.AnnouncedOption != null ? c.AnnouncedOption() :
            c.Trigger?.Type == Cards.TriggerType.CastSpell && c.Trigger.Card == c.Source ? c.Trigger.Item?.CastingOption : c.Remember(c.Source).CastingOption;

        public static Condition YourTurn => new Condition("it is your turn", c => c.State.ActivePlayerId == c.ControllerId);

        public Condition Not => new Condition("not: " + Text, c => !_isMet(c)) { IsAboutPayment = IsAboutPayment };

        public override string ToString() => Text;
    }
}

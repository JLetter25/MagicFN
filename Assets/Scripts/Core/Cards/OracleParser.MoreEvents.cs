using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Events and conditions around coins, dice, energy, casting and combat, and what a copy keeps.
    internal sealed partial class OracleParser
    {
        private static readonly Regex GetsEnergy = new Regex(@"^you get one or more \{E\}(?<own> during your turn)?$", Options);
        private static readonly Regex RollsOrFlips = new Regex("^you (?:(?<roll>roll (?:one or more dice|a die))|(?<how>win|lose) a coin flip|(?<flip>flip a coin))$", Options);
        private static readonly Regex CastsWith = new Regex("^(?<cast>you cast .*?spell) (?<with>with (?:cascade|one or more targets|a single target)|other than (?:your|the) first spell (?:you cast )?(?:each|that) turn)$", Options);
        private static readonly Regex TapsTheirs = new Regex("^you tap (?:(?<group>one or more)|an?) untapped creatures? (?:your opponents control|an opponent controls)$", Options);
        private static readonly Regex BigDamage = new Regex(@"^(?<rest>.+? deals?) (?<exactly>exactly )?(?<n>\d+)(?: or more)? damage(?<to> to .+)?$", Options);
        private static readonly Regex Crewed = new Regex("^~ becomes crewed(?<first> for the first time each turn)?$", Options);

        private List<TriggerCondition> ParseThirdEvent(string text)
        {
            var match = GetsEnergy.Match(text);
            if (match.Success)
            {
                var isOwn = match.Groups["own"].Success;
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.GetsCounters) { Player = Side.You, Fits = (e, c) => e.CounterType == CounterType.Energy && (!isOwn || c.State.ActivePlayerId == c.ControllerId) });
            }
            match = RollsOrFlips.Match(text);
            if (match.Success)
            {
                if (match.Groups["roll"].Success) _scope.ThatMuch = Amount.FromTrigger;
                if (match.Groups["roll"].Success) return One(new TriggerCondition(TriggerType.RollsDice) { Player = Side.You });
                var how = match.Groups["how"].Value.ToLowerInvariant();
                return One(new TriggerCondition(TriggerType.FlipsCoin) { Player = Side.You, Fits = (e, _) => how.Length == 0 || e.Amount == (how == "win" ? 1 : 0) });
            }
            match = CastsWith.Match(text);
            if (match.Success)
            {
                var with = match.Groups["with"].Value.ToLowerInvariant();
                var found = ParseEvent(match.Groups["cast"].Value);
                if (found == null) return null;
                // Other cards that give it cascade have done so by triggering, before anything in a graveyard is asked.
                if (with.EndsWith("cascade", StringComparison.Ordinal)) return Demand(found, (e, c) => e.Card.HasKeyword("Cascade") || e.Card.Face.Behavior.ImplementedLines.Any(l => l.StartsWith("Cascade", StringComparison.OrdinalIgnoreCase)) ||
                    c.State.PendingTriggers.Any(t => t.Event == e && t.Ability.Modes.Any(m => m.Effect is DigForSpell dig && dig.IsCascade)));
                if (with.StartsWith("other", StringComparison.Ordinal)) return Demand(found, (e, c) => c.State.History.Count(o => o.Type == TriggerType.CastSpell && o.PlayerId == e.PlayerId) > 1);
                if (with.Contains("one or more")) _scope.ThatMuch = new Amount("its targets", c => c.Trigger?.Item?.Targets.Where(t => !t.IsNone).Distinct().Count() ?? 0);
                return Demand(found, (e, _) => e.Item != null && e.Item.Targets.Where(t => !t.IsNone).Distinct().Count() is int n && (with.Contains("single") ? n == 1 : n > 0));
            }
            match = TapsTheirs.Match(text);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.BecomesTapped, TriggerSubject.Matching, new CardFilter("creature an opponent controls", "Creature") { Side = Side.Opponent })
                {
                    IsOncePerMoment = match.Groups["group"].Success, Fits = (e, c) => e.DoneBy == c.ControllerId
                });
            }
            match = BigDamage.Match(text);
            if (match.Success)
            {
                var (least, isExact) = (int.Parse(match.Groups["n"].Value), match.Groups["exactly"].Success);
                if (!isExact && !text.Contains(" or more ")) return null;
                var found = ParseEvent($"{match.Groups["rest"].Value} damage{match.Groups["to"].Value}");
                return found == null || found.Any(f => f.Type != TriggerType.DealsDamage && f.Type != TriggerType.DealsCombatDamage) ? null : Demand(found, (e, _) => isExact ? e.Amount == least : e.Amount >= least);
            }
            match = Crewed.Match(text);
            if (match.Success)
            {
                _scope.Mention(CardSet.Source);
                var isFirst = match.Groups["first"].Success;
                return One(new TriggerCondition(TriggerType.ActivatesAbility, TriggerSubject.Source)
                {
                    Fits = (e, c) => IsCrew(e) && (!isFirst || c.State.History.Count(o => IsCrew(o) && o.IsAboutSame(e)) <= 1)
                });
                bool IsCrew(TriggerEvent e) => e.Type == TriggerType.ActivatesAbility && e.Item?.Ability is ActivatedAbility used && used.Cost.TapPower > 0;
            }
            return null;
        }

        private static readonly Regex InTheirGraveyard = new Regex("^(?<who>an opponent has|there are) (?<n>[a-z]+) or more (?<what>[a-z ]*?cards?) in (?<whose>their|your|all|a single) graveyards?$", Options);

        private Condition ParseThirdCondition(string text)
        {
            var match = InTheirGraveyard.Match(text);
            if (match.Success && match.Groups["whose"].Value.Equals("their", StringComparison.OrdinalIgnoreCase) == match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase))
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var noun = ParseNoun(match.Groups["what"].Value);
                if (n < 1 || noun == null || !noun.IsCard || noun.HasZone) return null;
                var whose = match.Groups["whose"].Value.ToLowerInvariant();
                int Count(PlayerState p, EffectContext c) => p.Graveyard.Count(o => noun.Filter.Matches(o, c));
                switch (whose)
                {
                    case "their": return new Condition(text, c => c.State.LivingPlayers.Any(p => p.PlayerId != c.ControllerId && Count(p, c) >= n));
                    case "your": return new Condition(text, c => Count(c.Controller, c) >= n);
                    case "all": return new Condition(text, c => c.State.LivingPlayers.Sum(p => Count(p, c)) >= n);
                    default: return new Condition(text, c => c.State.LivingPlayers.Any(p => Count(p, c) >= n));
                }
            }
            switch (text.ToLowerInvariant())
            {
                case "~ is in the command zone": return new Condition(text, c => c.Source.Zone == ZoneType.Command);
                case "~ is in your graveyard": return new Condition(text, c => c.Source.Zone == ZoneType.Graveyard);
                case "they're not a token": return !(_scope.It is CardSet they) ? null : new Condition(text, c => they.Recall(c).All(o => !o.IsToken));
                case "it's attacking": return OfThatCard(text, (o, c) => c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true);
                case "that creature entered this turn":
                case "that permanent entered this turn": return OfThatCard(text, (o, c) => c.State.History.Any(e => e.Type == TriggerType.EntersBattlefield && c.HappenedTo(o, e)));
                case "it dealt combat damage to a player this turn": return OfThatCard(text, (o, c) => c.State.History.Any(e => e.Type == TriggerType.DealsCombatDamage && e.PlayerId != null && c.HappenedTo(o, e)));
                case "it had a counter on it": return new Condition(text, c => c.Trigger?.Snapshot != null && c.Trigger.Snapshot.Counters.Values.Sum() > 0);
                case "that spell was kicked" when _scope.It?.Text == CardSet.TriggerCard.Text:
                case "it was kicked" when _scope.It?.Text == CardSet.TriggerCard.Text: return new Condition(text, c => Condition.IsKicked(c.Trigger?.Item?.CastingOption));
                case "the amount of mana spent to cast it was less than its mana value": return new Condition(text, c => c.Trigger?.Card is CardInstance card && (c.Trigger.Item?.ManaSpent ?? card.ManaSpent ?? Array.Empty<ManaType>()).Count < card.ManaValue);
                case "a player's life total is less than or equal to half their starting life total": return new Condition(text, c => c.State.LivingPlayers.Any(p => p.Life * 2 <= c.State.Rules.StartingLife));
                case "you haven't been dealt combat damage since your last turn": return null;
                default: return null;
            }
        }

        private Condition OfThatCard(string text, Func<CardInstance, EffectContext, bool> fits)
        {
            var it = _scope.It;
            return it == null ? null : new Condition(text, c => it.Find(c).Any(o => fits(o, c)));
        }

        // ---------------------------------------------------------------- What a copy keeps

        /// <summary>One more thing after "a copy of ..., except". False if it is unknown.</summary>
        private static bool ParseMoreCopyChange(string part, CopyChanges changes)
        {
            var match = Regex.Match(part, "^(?:its|his|her) name is ~$", Options);
            if (match.Success) return changes.KeepsName = true;
            if (ParseWiderCopyChange(part, changes) || ParseMiddleCopyChange(part, changes)) return true;
            match = Regex.Match(part, @"^it has vanishing (?<n>\d+) if that creature doesn't have vanishing$", Options);
            if (match.Success) return (changes.VanishingIfMissing = int.Parse(match.Groups["n"].Value)) > 0;
            match = Regex.Match(part, "^it's (?<legend>legendary(?: and snow)?) in addition to its other types$", Options);
            if (match.Success)
            {
                changes.AddTypes.Add("Legendary");
                if (match.Groups["legend"].Value.EndsWith("snow", StringComparison.OrdinalIgnoreCase)) changes.AddTypes.Add("Snow");
                return true;
            }
            match = Regex.Match(part, @"^it enters with (?<n>X|[a-z]+) additional (?<counter>[+-]1/[+-]1|[a-z]+) counters? on it$", Options);
            if (!match.Success) return false;
            if (match.Groups["n"].Value == "X") changes.CountersOfX = match.Groups["counter"].Value;
            else
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (n < 1) return false;
                for (var i = 0; i < n; i++) changes.Counters.Add((match.Groups["counter"].Value, null));
            }
            return true;
        }
    }
}

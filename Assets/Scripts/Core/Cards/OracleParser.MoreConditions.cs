using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // More families of conditions: what happened this turn and last turn, how a card came onto the battlefield, and who is attacked.
    internal sealed partial class OracleParser
    {
        private static readonly Regex HadKeyword = new Regex("^(?<what>it|that creature) (?<not>didn't have|doesn't have|had|has) (?<keyword>decayed|undying|persist|flying|trample|haste|deathtouch|menace|vigilance|lifelink|defender)$", Options);
        private static readonly Regex NotControlled = new Regex("^you don't control (?<what>.+)$", Options);
        private static readonly Regex CountersAmong = new Regex("^there are (?<n>[a-z]+) or more (?:(?<type>[+-]1/[+-]1) )?counters among (?<what>.+)$", Options);
        private static readonly Regex WasInGraveyard = new Regex(@"^(?<what>it|they|one or more of them) entered(?:(?: from (?<own>your|a) graveyard)? or (?:you cast (?:it|them)|(?:was|were) cast) from (?<own2>your|a) graveyard)$", Options);
        private static readonly Regex FirstTimeForIt = new Regex(@"^it's the first time (?:that creature has become (?<tapped>tapped)|\+1/\+1 counters have been put on that (?:permanent|creature)) this turn$", Options);
        private static readonly Regex DamagedBy = new Regex("^a player was dealt combat damage by an? (?<who>.+) this turn$", Options);
        private static readonly Regex EnteredLastTurn = new Regex("^you had (?<another>another|an?) (?<what>.+) enter under your control last turn$", Options);

        /// <summary>The trigger also works while its card is in the command zone, for eminence and Oloro.</summary>
        private static readonly Regex AlsoInCommandZone = new Regex("^~ is in the command zone(?: or on the battlefield)?$", Options);
        private static readonly Regex OnlyInExile = new Regex("^~ is (?:exiled|suspended)$", Options);
        private static readonly Regex OnlyInGraveyard = new Regex("^~ is in your graveyard(?: and .+)?$", Options);

        private Condition ParseFourthCondition(string text)
        {
            Condition Happened(Func<TriggerEvent, EffectContext, bool> what) => new Condition(text, c => c.State.History.Any(e => what(e, c)));
            var thatPlayer = _scope.ThatPlayer;
            switch (text.ToLowerInvariant())
            {
                case "~ is in the command zone or on the battlefield": return new Condition(text, c => c.Source.Zone == ZoneType.Command || c.Source.Zone == ZoneType.Battlefield);
                case "~ is exiled": return new Condition(text, c => c.Source.Zone == ZoneType.Exile);
                case "a permanent was put into your hand from the battlefield this turn":
                    return Happened((e, c) => e.Type == TriggerType.LeavesBattlefield && e.MovesTo == ZoneType.Hand && e.Card.OwnerId == c.ControllerId);
                case "a nonland permanent left the battlefield this turn or a spell was warped this turn":
                    return Happened((e, _) => (e.Type == TriggerType.LeavesBattlefield && !e.Snapshot.Looks.HasType("Land")) || (e.Type == TriggerType.CastSpell && CastingOption.Includes(e.Item?.CastingOption, "Warp")));
                case "you didn't activate a loyalty ability of a planeswalker this turn":
                    return Happened((e, c) => e.Type == TriggerType.ActivatesAbility && e.PlayerId == c.ControllerId && e.Item?.Ability is ActivatedAbility used && used.IsLoyalty).Not;
                case "you didn't play a card from exile this turn":
                    return Happened((e, c) => e.PlayerId == c.ControllerId && ((e.Type == TriggerType.PlaysLand && e.CameFrom == ZoneType.Exile) || (e.Type == TriggerType.CastSpell && e.Item?.CastFrom == ZoneType.Exile))).Not;
                case "~ dealt damage to another creature this turn":
                    return Happened((e, c) => e.Type == TriggerType.IsDealtDamage && c.WasDoneBySource(e) && e.Card != c.Source && e.Snapshot.Looks.HasType("Creature"));
                case "one or more players being attacked are poisoned":
                    return new Condition(text, c => c.State.Combat?.Attackers.Any(a => a.Target.PlayerId is int id && c.State.GetPlayer(id).PoisonCounters > 0) == true);
                case "no other creatures are attacking that player":
                    return thatPlayer == null ? null : new Condition(text, c => thatPlayer.Find(c).Any(p => c.State.Combat?.Attackers.Any(a => a.Target.PlayerId == p.PlayerId && a.CardId != c.Trigger?.Card?.InstanceId) != true));
                case "that opponent has more life than another of your opponents":
                    return thatPlayer == null ? null : new Condition(text, c => thatPlayer.Find(c).Any(p => c.State.LivingPlayers.Any(o => o.PlayerId != c.ControllerId && o != p && o.Life < p.Life)));
                case "that player had another land enter under their control this turn":
                    // Also one that enters at the same time, which this ability has not been told about yet.
                    return thatPlayer == null ? null : new Condition(text, c => thatPlayer.Find(c).Any(p =>
                        c.State.History.Any(e => e.Type == TriggerType.EntersBattlefield && e.PlayerId == p.PlayerId && e.Snapshot.Looks.HasType("Land") && e != c.Trigger) ||
                        (c.Trigger?.Moment is IEnumerable<CardInstance> together && together.Any(o => o != c.Trigger.Card && o.ControllerId == p.PlayerId && o.Effective.HasType("Land")))));
                case "that player attacked you during their last turn":
                    return thatPlayer == null ? null : new Condition(text, c => thatPlayer.Find(c).Any(p => c.State.PastTurns.LastOrDefault(t => t.PlayerId == p.PlayerId).Events?.Any(e =>
                        e.Type == TriggerType.Attacks && e.Card != null && e.Snapshot.Attacks.PlayerId == c.ControllerId) == true));
                case "you haven't been dealt combat damage since your last turn":
                    return new Condition(text, c => !c.State.PastTurns.Skip(c.State.PastTurns.FindLastIndex(t => t.PlayerId == c.ControllerId) + 1).SelectMany(t => t.Events).Concat(c.State.History)
                        .Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.IsCombatDamage && e.PlayerId == c.ControllerId));
                case "you chose a creature other than ~ as your ring-bearer": return new Condition(text, c => c.Trigger?.Card != null && c.Trigger.Card != c.Source);
                case "mana from a treasure was spent to cast it": return ParseTreasureCondition(text);
            }

            var match = HadKeyword.Match(text);
            if (match.Success)
            {
                var cards = match.Groups["what"].Value.Equals("it", StringComparison.OrdinalIgnoreCase) ? _scope.It : _scope.That;
                var keyword = match.Groups["keyword"].Value;
                var found = cards == null ? null : new Condition(text, c => cards.Recall(c).Select(c.Remember).Any(s => s.Keywords.Any(k => Keyword.Is(k, keyword))));
                return match.Groups["not"].Value.EndsWith("n't have", StringComparison.OrdinalIgnoreCase) ? found?.Not : found;
            }
            match = NotControlled.Match(text);
            if (match.Success) return Regex.IsMatch(match.Groups["what"].Value, " (?:or|and) ", Options) ? null : ParseCondition("you control " + match.Groups["what"].Value)?.Not;
            match = CountersAmong.Match(text);
            if (match.Success)
            {
                var (n, filter, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value), match.Groups["type"].Value);
                return n < 1 || filter == null ? null : new Condition(text, c => filter.FindIn(ZoneType.Battlefield, c).Sum(o => type.Length == 0 ? o.Counters.Values.Sum() : o.GetCounters(type)) >= n);
            }
            match = WasInGraveyard.Match(text);
            if (match.Success)
            {
                var cards = _scope.Those ?? _scope.It;
                if (cards == null) return null;
                var isOwn = match.Groups["own2"].Value.Equals("your", StringComparison.OrdinalIgnoreCase);
                var isByYou = match.Value.IndexOf("you cast", StringComparison.OrdinalIgnoreCase) >= 0;
                // The card remembers both as long as it stays on the battlefield.
                return new Condition(text, c => cards.Recall(c).Any(o => (o.CameFrom == ZoneType.Graveyard || ((isByYou ? o.CastById == c.ControllerId : o.WasCast) && o.CastFrom == ZoneType.Graveyard)) && (!isOwn || o.OwnerId == c.ControllerId)));
            }
            match = FirstTimeForIt.Match(text);
            if (match.Success)
            {
                var type = match.Groups["tapped"].Success ? TriggerType.BecomesTapped : TriggerType.CounterPlaced;
                return new Condition(text, c => c.Trigger?.Card != null && c.State.History.Count(e => e.Type == type && e.Card == c.Trigger.Card && e.Snapshot.ZoneChangeCount == c.Trigger.Snapshot.ZoneChangeCount &&
                    (type == TriggerType.BecomesTapped || e.CounterType == CounterType.PlusOnePlusOne)) == 1);
            }
            match = DamagedBy.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["who"].Value);
                return filter == null ? null : Happened((e, c) => e.Type == TriggerType.DealsCombatDamage && e.PlayerId != null && filter.MatchesSnapshot(e.Snapshot, c));
            }
            match = EnteredLastTurn.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                var isAnother = match.Groups["another"].Value.Equals("another", StringComparison.OrdinalIgnoreCase);
                return filter == null ? null : new Condition(text, c => c.State.PastTurns.LastOrDefault().Events?.Any(e => e.Type == TriggerType.EntersBattlefield && e.PlayerId == c.ControllerId &&
                    filter.MatchesSnapshot(e.Snapshot, c) && !(isAnother && e.Card == c.Source)) == true);
            }
            return null;
        }

        /// <summary>For the card itself, or for the spell that an ability triggered on.</summary>
        private Condition ParseTreasureCondition(string text)
        {
            var isAboutThis = _isSpell || _scope.It?.Text == CardSet.Source.Text;
            if (!isAboutThis && _scope.It?.Text != CardSet.TriggerCard.Text) return null;
            return new Condition(text, c => (isAboutThis ? c.Source : c.Trigger?.Card)?.TreasureMana > 0);
        }
    }
}

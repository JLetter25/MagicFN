using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // "At the beginning of the next end step" and "if a creature died this turn".
    internal sealed partial class OracleParser
    {
        private const string LaterStep = "the next end step|your next end step|the next turn's upkeep|your next upkeep|your next main phase|your next first main phase|end of combat";
        private static readonly Regex LaterFirst = new Regex($@"^At (?:the beginning of )?(?<when>{LaterStep}), (?<rest>.+)$", Options);
        private static readonly Regex LaterLast = new Regex($@"^(?<rest>.+?) at (?:the beginning of )?(?<when>{LaterStep})(?: if (?<if>[^,.]+))?$", Options);

        /// <summary>A sentence that happens later. The ability it sets up knows what "it" was.</summary>
        private Effect ParseLater(string text)
        {
            var match = LaterFirst.Match(text);
            var isFirst = match.Success;
            if (!isFirst) match = LaterLast.Match(text);
            var rest = match.Groups["rest"].Value;
            // In "do this and do that at the beginning of the next end step" it is not clear how much of it is later.
            if (!match.Success || (!isFirst && Regex.IsMatch(rest, ", then |, and |\\.", Options))) return null;
            // "If this is so, do that at the beginning of the next end step" asks now, and only what it does is later.
            if (!isFirst && Regex.IsMatch(rest, "^If ", Options)) return null;
            return Try(() =>
            {
                var targets = _scope.Targets.Count;
                var effect = ParseClause(rest);
                if (effect == null || _scope.Targets.Count != targets) return null;
                if (match.Groups["if"].Success)
                {
                    // "If it has mana value 3 or less" is asked then, and not now.
                    var condition = ParseCondition(match.Groups["if"].Value);
                    if (condition == null) return null;
                    effect = new Conditional(condition, effect);
                }
                if (!isFirst && effect is Sequence several && several.Steps.Count > 1 && rest.Contains(" and ")) return null;
                return new SetUpTrigger(Capitalize(rest.Substring(0, 1)) + rest.Substring(1), ParseLaterStep(match.Groups["when"].Value), effect);
            });
        }

        private static TriggerCondition ParseLaterStep(string when)
        {
            when = when.ToLowerInvariant();
            var type = when.Contains("end step") ? TriggerType.EndStep : when.Contains("upkeep") ? TriggerType.BeginningOfUpkeep
                : when.Contains("first main") ? TriggerType.PrecombatMain : when.Contains("main") ? TriggerType.MainPhase : TriggerType.EndOfCombat;
            return new TriggerCondition(type) { Player = when.StartsWith("your", StringComparison.Ordinal) ? Side.You : Side.Any };
        }

        private static readonly Regex HappenedToCards = new Regex(@"^(?<noun>.+?)(?: that)? (?<what>died|dies|was put into a graveyard from the battlefield|left the battlefield|entered the battlefield|entered)(?: under your control)? this turn$", Options);
        private static readonly Regex DoneByPlayer = new Regex(@"^(?:the number of |the amount of )?(?:(?<noun>[a-z0-9+/, \-]+?)(?: that)? )?(?<who>you've|you have|you|an opponent has|an opponent|your opponents have|your opponents|that player has|that player) (?<what>cast|gained|lost|drawn|drew|discarded|sacrificed|created)(?: (?<object>.+?))? this turn$", Options);

        /// <summary>Counts what has happened this turn. Null when the phrase is not understood.</summary>
        /// <param name="text">For example "creatures that died this turn" or "you've cast this turn".</param>
        /// <param name="perPlayer">For "an opponent": the most that one player did, and not all of them together.</param>
        private Amount ParseHistory(string text, bool perPlayer = false)
        {
            var match = HappenedToCards.Match(text);
            if (match.Success)
            {
                var isYours = Regex.IsMatch(text, "under your control|you controlled", Options);
                var filter = ParsePermanents(Regex.Replace(match.Groups["noun"].Value, "^(?:an?|one or more) | you controlled$", "", Options));
                if (filter == null) return null;
                if (isYours) filter.Side = Side.You;
                var type = match.Groups["what"].Value.StartsWith("entered", StringComparison.OrdinalIgnoreCase) ? TriggerType.EntersBattlefield
                    : match.Groups["what"].Value.StartsWith("left", StringComparison.OrdinalIgnoreCase) ? TriggerType.LeavesBattlefield : TriggerType.Dies;
                // "Destroy target creature. If another creature died this turn" does not mean the target.
                var except = Regex.IsMatch(match.Groups["noun"].Value, "^(?:an)?other ", Options) ? _scope.That ?? _scope.It : null;
                // "Whenever a Zombie you control enters, ... for each other Zombie that entered": other than that one, and not than this card.
                if (except != null && except != _scope.This) filter.ExcludesSource = false;
                return new Amount(text, c =>
                {
                    var mentioned = except?.Recall(c).Select(c.Remember).ToList();
                    // One that left and came back is another object.
                    return c.State.History.Count(e => e.Type == type && filter.MatchesSnapshot(e.Snapshot, c) &&
                        mentioned?.Any(o => o.CardId == e.Card.InstanceId && (type != TriggerType.EntersBattlefield || o.ZoneChangeCount == e.Snapshot.ZoneChangeCount)) != true);
                });
            }
            match = DoneByPlayer.Match(text);
            // What was done stands before or after the verb. With both, the part before it says something else, as in "three or more cards left your graveyard this turn or if you've sacrificed a Food this turn".
            if (!match.Success || (match.Groups["noun"].Success && match.Groups["object"].Success)) return null;

            var what = match.Groups["what"].Value.ToLowerInvariant();
            var noun = Regex.Replace(match.Groups["object"].Success ? match.Groups["object"].Value : match.Groups["noun"].Value, "^(?:an?|another) ", "", Options);
            var who = match.Groups["who"].Value.ToLowerInvariant();
            TriggerType kind;
            CardFilter cards = null;
            var sums = false;
            switch (what)
            {
                case "gained":
                case "lost":
                    if (noun != "life") return null;
                    kind = what == "gained" ? TriggerType.GainLife : TriggerType.LoseLife;
                    sums = true;
                    break;
                case "drawn":
                case "drew":
                    if (!Regex.IsMatch(noun, "^cards?$", Options)) return null;
                    kind = TriggerType.DrawsCard;
                    break;
                case "discarded":
                    if (!Regex.IsMatch(noun, "^cards?$", Options)) return null;
                    kind = TriggerType.Discards;
                    break;
                case "created":
                    if (!Regex.IsMatch(noun, "^tokens?$", Options)) return null;
                    kind = TriggerType.TokenCreated;
                    break;
                case "sacrificed":
                    kind = TriggerType.Sacrificed;
                    if ((cards = ParsePermanents(noun)) == null) return null;
                    break;
                default:
                    kind = TriggerType.CastSpell;
                    var spell = ParseNoun(noun);
                    if (spell == null || !spell.IsSpell || spell.Filter.Side != Side.Any) return null;
                    cards = spell.Filter;
                    break;
            }
            var thatPlayer = _scope.ThatPlayer;
            if (who.StartsWith("that", StringComparison.Ordinal) && thatPlayer == null) return null;
            // "Another spell" does not count the one that asks.
            var isAnother = Regex.IsMatch(text, @"\banother\b", Options);
            return new Amount(text, c =>
            {
                var players = who.StartsWith("you", StringComparison.Ordinal) && !who.StartsWith("your", StringComparison.Ordinal) ? new[] { c.ControllerId }
                    : who.StartsWith("that", StringComparison.Ordinal) ? thatPlayer.Find(c).Select(p => p.PlayerId).ToArray()
                    : c.State.Players.Select(p => p.PlayerId).Where(id => id != c.ControllerId).ToArray();
                var counts = players.Select(id => c.State.History.Where(e => e.Type == kind && e.PlayerId == id && (cards == null || cards.MatchesSnapshot(e.Snapshot, c)) &&
                    !(isAnother && e.Card == c.Source)).Sum(e => sums ? e.Amount : 1)).DefaultIfEmpty(0);
                return perPlayer ? counts.Max() : counts.Sum();
            });
        }

        /// <summary>For "if you've cast two or more spells this turn" and "if a creature died this turn".</summary>
        private Condition ParseHistoryCondition(string text)
        {
            if (Regex.IsMatch(text, "^you attacked this turn$", Options)) return CountAttackers(1);
            var match = Regex.Match(text, @"^you attacked with an? (?<what>[a-z -]+) this turn$", Options);
            if (match.Success && ParsePermanents(match.Groups["what"].Value) is CardFilter kind)
            {
                return new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card != null && e.Snapshot.ControllerId == c.ControllerId && kind.MatchesSnapshot(e.Snapshot, c)));
            }
            match = Regex.Match(text, @"^you attacked with (?<n>\w+) or more creatures this turn$", Options);
            if (match.Success) return ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is var number && number > 0 ? CountAttackers(number) : null;
            if (Regex.IsMatch(text, "^you haven't cast (?:a|another) spell this turn$", Options)) return ParseHistoryCondition(text.Replace("haven't cast", "have cast"))?.Not;
            if (Regex.IsMatch(text, "^it's the first combat phase of the turn$", Options)) return new Condition(text, c => c.State.CombatsThisTurn <= 1);
            if (Regex.IsMatch(text, "^it enlisted a creature this combat$", Options) && _scope.It is CardSet enlisting)
            {
                return new Condition(text, c => enlisting.Recall(c).Any(card => c.State.History.Any(e => e.Type == TriggerType.Enlists && e.Amount == c.State.CombatsThisTurn && e.Card == card)));
            }
            if (!text.EndsWith(" this turn", StringComparison.OrdinalIgnoreCase)) return null;

            // "Two or more" says how much is enough. Without it, once is.
            var minimum = 1;
            match = Regex.Match(text, @"\b(?<n>\w+) or more ", Options);
            if (match.Success)
            {
                minimum = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (minimum < 1) return null;
                text = text.Remove(match.Index, match.Length);
            }
            var amount = ParseHistory(text, perPlayer: true);
            return amount == null ? null : new Condition(text, c => amount.Evaluate(c) >= minimum);
        }

        private static Condition CountAttackers(int minimum) => new Condition($"you attacked with {minimum} or more creatures this turn", c =>
            c.State.ActivePlayerId == c.ControllerId && c.State.History.Where(e => e.Type == TriggerType.Attacks && e.Card != null).Select(e => e.Card.InstanceId).Distinct().Count() >= minimum);

        private static readonly Regex AboutIt = new Regex(@"^(?<what>it|~|that (?:creature|card|permanent|spell|token|land|artifact)|he|she)(?:'s| is| was) (?<not>not |n't )?(?:an? )?(?<noun>.+)$", Options);
        private static readonly Regex StatOfIt = new Regex(@"^(?<what>its|~'s|that (?:creature|card|permanent|spell)'s) (?<stat>power|toughness|mana value) (?:is|was) (?<n>\d+|\w+)(?<limit> or greater| or less|)$", Options);

        /// <summary>
        /// What "that spell" means. After "whenever you cast a spell, put a counter on target land" it is still the one that was cast, unless
        /// another spell was targeted since.
        /// </summary>
        private CardSet ThatSpell => !_scope.IsAboutCastSpell || _scope.Targets.Where((t, i) => t.Zone == ZoneType.Stack && _scope.That?.Text == CardSet.Target(i).Text).Any() ? _scope.That : CardSet.TriggerCard;

        /// <summary>For "whenever you cast a spell, copy it": whether these words mean that spell.</summary>
        private bool IsSpellThatWasCast(string what) =>
            _scope.IsAboutCastSpell && (what.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? ThatSpell : _scope.It)?.Text == CardSet.TriggerCard.Text;

        /// <summary>Questions about a card that was mentioned, which look at how it was if it has moved on.</summary>
        private Condition ParseConditionAboutIt(string text)
        {
            text = Regex.Replace(text, "^(it|he|she|that [a-z]+) (?:isn't|wasn't) ", "$1 is not ", Options);
            CardSet Find(string what)
            {
                what = what.ToLowerInvariant();
                return what[0] == '~' ? _scope.This : what == "that spell" || what == "that spell's" ? ThatSpell : what.StartsWith("that", StringComparison.Ordinal) ? _scope.That : _scope.It;
            }

            var match = StatOfIt.Match(text);
            if (match.Success)
            {
                var cards = Find(match.Groups["what"].Value);
                var number = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (cards == null || number < 0) return null;
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                var limit = match.Groups["limit"].Value;
                return new Condition(text, c => cards.Recall(c).Select(c.Remember).Any(s =>
                {
                    var value = stat == "power" ? s.Power : stat == "toughness" ? s.Toughness : s.ManaValue;
                    return limit == " or greater" ? value >= number : limit == " or less" ? value <= number : value == number;
                }));
            }
            match = Regex.Match(text, @"^(?<what>it|~|that creature) (?:had|has) (?:(?<any>one or more counters|counters)|an? (?<type>[+-]1/[+-]1|[a-z]+) counter|(?<no>no) (?<type>[+-]1/[+-]1|[a-z]+) counters) on it$", Options);
            if (match.Success)
            {
                var cards = Find(match.Groups["what"].Value);
                if (cards == null) return null;
                var type = match.Groups["type"].Value;
                var isNone = match.Groups["no"].Success;
                return new Condition(text, c => cards.Recall(c).Select(c.Remember).Any(s => type.Length == 0 ? s.Counters.Values.Sum() > 0 : (s.Counters.TryGetValue(type, out var n) && n > 0) != isNone));
            }
            if (Regex.IsMatch(text, "^(?:you cast it|it was cast|~ was cast|you cast ~)$", Options))
            {
                // Only for the card itself, because only that has to remember it.
                if (_scope.It?.Text != CardSet.Source.Text && !text.Contains("~")) return null;
                return text.StartsWith("you", StringComparison.OrdinalIgnoreCase) ? new Condition(text, c => c.Item?.Kind == StackItemKind.Spell ? c.Item.IsCastBy(c.ControllerId) : c.Remember(c.Source).CastById == c.ControllerId)
                    : new Condition(text, c => c.Item?.Kind == StackItemKind.Spell ? !c.Item.IsCopy : c.Remember(c.Source).WasCast);
            }
            match = Regex.Match(text, "^(?<what>it|that creature) has greater power(?<or> or toughness)? than ~$", Options);
            if (match.Success)
            {
                var other = Find(match.Groups["what"].Value);
                var orToughness = match.Groups["or"].Success;
                // No creature has a greater power or toughness than something that is no creature (702.100c).
                return other == null ? null : new Condition(text, c => c.Remember(c.Source) is var self && self.Looks.HasType("Creature") &&
                    other.Recall(c).Select(c.Remember).Any(s => s.Power > self.Power || (orToughness && s.Toughness > self.Toughness)));
            }
            match = AboutIt.Match(text);
            if (!match.Success) return null;
            var about = Find(match.Groups["what"].Value);
            var noun = about == null ? null : ParseNounOrAdjective(match.Groups["noun"].Value);
            if (noun == null || noun.HasZone || noun.Filter.IsTapped != null || noun.Filter.IsAttacking != null) return null;
            var filter = noun.Filter;
            var isNot = match.Groups["not"].Success;
            return new Condition(text, c => about.Recall(c).Any(card => filter.MatchesSnapshot(c.Remember(card), c) != isNot));
        }

        /// <summary>"It's red" and "it's legendary" have no noun, so one that fits everything is added.</summary>
        private Noun ParseNounOrAdjective(string text) => ParseNoun(text) ?? (Regex.IsMatch(text, "^[a-z ,]+$", Options) ? ParseNoun(text + " permanent") : null);
    }
}

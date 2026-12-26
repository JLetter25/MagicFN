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
    // What a spell or ability has done so far: "for each creature exiled this way", "if you sacrificed a permanent this way".
    // Also card names that a player chooses, and sentences that say the same as others in other words.
    internal sealed partial class OracleParser
    {
        private const string Done = "(?<how>exiled|destroyed|sacrificed|milled|discarded|returned(?: to (?:your|their owners?'|its owner's) hands?)?|put into (?:a|your|their owners?') graveyards?|put onto the battlefield)";
        private static readonly Regex MovedThisWay = new Regex($"^(?<what>[A-Za-z, -]+?)(?<own> you controlled)?(?: that (?:was|were))? {Done} this way$", Options);
        private static readonly Regex IfMoved = new Regex($"^(?:(?<n>[a-z]+) or more|an?|one) (?<what>[A-Za-z, -]+?)(?<own> you controlled)? (?:was|were|is|are) {Done} this way$", Options);
        private static readonly Regex IfYouDid = new Regex("^you (?<how>sacrificed?|discarded?|exiled?|returned?|destroyed?|milled?) (?:(?<n>[a-z]+) or more|an?) (?<what>[A-Za-z, -]+?)(?<own> you controlled?)? this way$", Options);
        private static readonly Regex StatThisWay = new Regex($"^the (?<how2>greatest|total) (?<stat>power|toughness|mana value) (?:among|of) (?<what>[A-Za-z, -]+?) {Done} this way$", Options);
        private static readonly Regex HurtThisWay = new Regex("^an? (?<what>[A-Za-z, -]+?) is dealt damage this way$", Options);

        private static Func<EffectContext, IEnumerable<CardSnapshot>> FindMoved(string how, CardFilter filter, bool isOwn)
        {
            how = how.ToLowerInvariant();
            // Something may exile what would go to a graveyard. It was destroyed, sacrificed, milled or discarded all the same.
            bool Fits(CardSnapshot card, ZoneType to)
            {
                switch (how.Substring(0, 4))
                {
                    case "exil": return to == ZoneType.Exile;
                    case "dest": return card.Cause == MoveCause.Destroyed;
                    case "sacr": return card.Cause == MoveCause.Sacrificed;
                    // As long as everybody can still see it (701.17c).
                    case "mill": return card.Cause == MoveCause.Milled && EffectContext.IsPublic(to);
                    // Of a card that nobody has seen, only that it was one is known (701.9c).
                    case "disc": return card.Cause == MoveCause.Discarded || (card.Cause == MoveCause.DiscardedUnseen && filter.Text == "card");
                    case "retu": return to == ZoneType.Hand;
                    default: return to == (how.Contains("graveyard") ? ZoneType.Graveyard : ZoneType.Battlefield);
                }
            }
            bool IsPaid(CostKind kind) => how.StartsWith("exil", StringComparison.Ordinal) ? kind == CostKind.Exile || kind == CostKind.ExileFromGraveyard || kind == CostKind.ExilePermanent
                : how.StartsWith("sacr", StringComparison.Ordinal) ? kind == CostKind.Sacrifice : how.StartsWith("disc", StringComparison.Ordinal) && kind == CostKind.Discard;
            // What was paid for it was done "this way" as well.
            return c => c.MovedCards.Where(m => Fits(m.Card, m.To)).Select(m => m.Card).Concat((c.Item?.PaidCards ?? Array.Empty<(CostKind, CardSnapshot)>()).Where(p => IsPaid(p.Kind)).Select(p => p.Card))
                .Where(s => (!how.Contains("your hand") || s.OwnerId == c.ControllerId) && (!isOwn || s.ControllerId == c.ControllerId) && filter.MatchesSnapshot(s, c));
        }

        /// <summary>"Creature", "artifact or land card" and "nontoken permanents", of cards that have moved already.</summary>
        private CardFilter ParseMoved(string text)
        {
            var noun = ParseNoun(Regex.Replace(text.Trim(), "^cards$", "card", Options));
            if (noun == null || noun.HasZone || noun.IsSpell || noun.HasOpenLimit || noun.Filter.Side != Side.Any) return null;
            // A token is never a card, wherever it went.
            if (Regex.IsMatch(text, "\\bcards?$", Options)) (noun.Filter.IsToken, noun.Filter.IsAboutCard) = (false, true);
            return noun.Filter;
        }

        private Amount ParseThisWayAmount(string text)
        {
            var match = MovedThisWay.Match(text);
            if (match.Success)
            {
                var filter = ParseMoved(match.Groups["what"].Value);
                if (filter == null) return null;
                var moved = FindMoved(match.Groups["how"].Value, filter, match.Groups["own"].Success);
                return new Amount(text, c => moved(c).Count());
            }
            match = StatThisWay.Match(text);
            if (match.Success)
            {
                var filter = ParseMoved(match.Groups["what"].Value);
                if (filter == null) return null;
                var moved = FindMoved(match.Groups["how"].Value, filter, false);
                var (stat, isTotal) = (match.Groups["stat"].Value.ToLowerInvariant(), match.Groups["how2"].Value.Equals("total", StringComparison.OrdinalIgnoreCase));
                return new Amount(text, c =>
                {
                    var values = moved(c).Select(s => stat == "power" ? s.Power : stat == "toughness" ? s.Toughness : s.ManaValue).DefaultIfEmpty(0).ToList();
                    return isTotal ? values.Sum() : values.Max();
                });
            }
            return null;
        }

        private Condition ParseThisWayCondition(string text)
        {
            if (ParseAfterThatCondition(text) is Condition after) return after;
            var match = IfMoved.Match(text);
            var isYou = !match.Success;
            if (isYou) match = IfYouDid.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                var filter = ParseMoved(match.Groups["what"].Value);
                if (n < 1 || filter == null) return null;
                // Only a sacrifice says whose it was. What you exile or return may have been anybody's.
                var isOwn = match.Groups["own"].Success || (isYou && Regex.IsMatch(match.Groups["how"].Value, "^(?:sacr|disc)", Options));
                var moved = FindMoved(match.Groups["how"].Value, filter, isOwn);
                // "If you sacrificed an Angel this way, ... equal to its toughness."
                if (isYou && n == 1 && _scope.Sacrificed != null && match.Groups["how"].Value.StartsWith("sacr", StringComparison.OrdinalIgnoreCase)) _scope.It = _scope.Sacrificed;
                // "... you may return another permanent card from your graveyard": none of those.
                if (isYou) _scope.MovedByYou = moved;
                return new Condition(text, c => moved(c).Count() >= n);
            }
            match = HurtThisWay.Match(text);
            if (match.Success && ParsePermanents(match.Groups["what"].Value) is CardFilter hurt)
            {
                return new Condition(text, c => c.State.History.Skip(c.EventsBefore).Any(e => e.Type == TriggerType.IsDealtDamage && e.Source == c.Source && hurt.MatchesSnapshot(e.Snapshot, c)));
            }
            return null;
        }

        // ---------------------------------------------------------------- The number of times

        private static readonly Rule[] ThisWayPassages =
        {
            // "You gain 1 life if this is the first time this ability has resolved this turn. If it's the second time, draw a card."
            new Rule(@"(?:(?<first>.+?) if this is the first time this ability has resolved this turn|(?<any>.+?)\. If this is the second time this ability has resolved this turn, (?<second>[^.]+))\." +
                @"(?: If it's the second time, (?<second>[^.]+)\.)?(?: If it's the third time, (?<third>[^.]+)\.)?", (p, m) =>
            {
                Effect Only(string group, int number)
                {
                    if (!m.Groups[group].Success) return new Nothing();
                    var step = p.ParseEffect(m.Groups[group].Value + ".");
                    return step == null ? null : new Conditional(new Condition($"it is time {number}", c => c.Item?.Ability != null && c.Source.GetResolutions(c.Item.Ability) == number), step);
                }
                var any = m.Groups["any"].Success ? p.ParseEffect(m.Groups["any"].Value + ".") : new Nothing();
                var steps = new[] { any, Only("first", 1), Only("second", 2), Only("third", 3) };
                return steps.Contains(null) ? null : new Sequence(steps);
            }),
            new Rule(@"Search target opponent's library for (?<n>an?) (?<what>[^.]+? card) and put that card onto the battlefield under your control\. Then that player shuffles\.(?<rest>.*)", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                var whose = p.AddPlayerTarget(TargetSpec.Opponent);
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new SearchLibrary(noun.Filter, ZoneType.Battlefield) { Who = whose, IsByYou = true });
            }),
            new Rule(@"Look at the top card of your library\. You may cast (?:that card|it) without paying its mana cost\.(?<rest>.*)", (p, m) =>
                p._isSpell ? null : p.Then(m, new Sequence(new LookAtCards(PlayerSet.You, x => x.Library.Take(1)), new CastNow(new CardSet("the top card", c => c.Controller.Library.Take(1).ToList())))))
        };

        // ---------------------------------------------------------------- Other words for the same

        private static readonly (Regex From, string To)[] SameMeaning = new[]
        {
            ("^(each opponent|each player|each other player|target opponent|target player|that player) also (.+)$", "$1 $2"),
            ("^(.*?)gain life and draw cards equal to (.+)$", "$1gain life equal to $2 and draw cards equal to $2"),
            ("^players gain (hexproof|shroud) until end of turn$", "each player gains $1 until end of turn"),
            ("^add an additional (one|two|three) mana (.+)$", "add $1 mana $2"),
            ("^you may (.+?) if you control (.+)$", "if you control $2, you may $1"),
            ("^(put|distribute) a number of (.+?) counters on (.+?) equal to (.+)$", "put X $2 counters on $3, where X is $4"),
            ("^(create) a number of (.+?tokens?.*?) equal to (.+)$", "create X $2, where X is $3"),
            ("^(each opponent|each player|that player|target player|target opponent) gets a number of rad counters equal to (.+)$", "$1 gets X rad counters, where X is $2"),
            // The type of the counters was just named, so "those" can be written out.
            ("^((?:then )?if there are [a-z]+ or more )([a-z]+) counters on (?:it|~), ((?:you may )?remove )those counters(.*)$", "$1$2 counters on ~, $3all $2 counters from ~$4"),
            ("^investigate once for each (.+)$", "investigate X times, where X is the number of $1"),
            ("^put a (\\S+) counter on (each .+?) and a (\\S+) counter on (each .+)$", "put a $1 counter on $2. Put a $3 counter on $4"),
            ("^(.+?) and (each creature .+?|creatures .+?) (gains?|gets?) (.+)$", "$1. $2 $3 $4")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>For a sentence that nothing else understands: the same thing as other cards say it.</summary>
        private Effect ParseSameMeaning(string text)
        {
            foreach (var (from, to) in SameMeaning.Concat(TailMeanings).Concat(TailWordingMeanings).Concat(LateMeanings).Concat(LateMechanicMeanings).Concat(OtherMeanings).Concat(WiderMeanings).Concat(NearMeanings).Concat(SentenceMeanings).Concat(PlainMeanings))
            {
                if (!from.IsMatch(text)) continue;
                var other = from.Replace(text, to);
                if (Try(() => other.Contains(". ") ? ParseEffect(other + ".") : ParseSentence(other)) is Effect effect) return effect;
            }
            return null;
        }

        // ---------------------------------------------------------------- Card names

        private bool _choosesName;
        private static readonly Regex ChoosesName = new Regex("^As ~ enters, choose a (?<kind>nonland |land |creature )?card name\\.$", Options);
        private static readonly Regex WithChosenName = new Regex("^(?<rest>.+) with the chosen name$", Options);

        private bool TryChooseName(string line)
        {
            var match = ChoosesName.Match(line);
            if (!match.Success || _behavior.ChoosesTypeFrom != null) return false;
            _behavior.ChoosesTypeFrom = new[] { ChooseCardName.Prefix + match.Groups["kind"].Value.Trim().ToLowerInvariant() };
            return _choosesName = true;
        }

        private static readonly StaticRule NameStaticRule = new StaticRule("Activated abilities of sources with the chosen name can't be activated(?<mana> unless they're mana abilities)?", (p, m) =>
            !p._choosesName ? null : Only(m, new RuleChange(RuleType.CannotActivate) { Cards = HasChosenName, AllowsMana = m.Groups["mana"].Success }));

        private static CardFilter HasChosenName => new CardFilter("sources with the chosen name") { Where = (card, c) => card.IsNamed(c.ChosenType) };
    }
}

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
    // Sentences that are the sum of others: two things that share one verb, "instead" with another number, "whenever ... this turn",
    // everybody keeping one thing, and keywords with an X.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SumPassages =
        {
            // "It deals 2 damage to target creature. If ~ was kicked, it deals 4 damage instead."
            new Rule(@"(?<who>~|it) deals (?<n>\d+) damage to (?<to>[^.]+)\. (?:If (?<if>[^.,]+), (?:~|it) deals (?<m>\d+) damage instead|~ deals (?<m>\d+) damage instead if (?<if>[^.,]+))\.(?<rest>.*)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                if (condition == null) return null;
                var (less, more) = (int.Parse(m.Groups["n"].Value), int.Parse(m.Groups["m"].Value));
                var usesX = p._scope.UsesX;
                p._scope.X = new Amount($"{less} or {more}", c => condition.IsMet(c) ? more : less);
                var harm = p.ParseSentence($"{m.Groups["who"].Value} deals X damage to {m.Groups["to"].Value}");
                (p._scope.X, p._scope.UsesX) = (null, usesX);
                return harm == null ? null : p.Then(m, harm);
            }),
            new Rule(@"(?<first>Counter target [^.]+)\. If that spell is countered this way, put it (?<to>into its owner's hand|on top of its owner's library) instead of into that player's graveyard\.(?<rest>.*)", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is CounterSpell counter)) return null;
                counter.PutsInto = m.Groups["to"].Value.Contains("hand") ? ZoneType.Hand : ZoneType.Library;
                return p.Then(m, counter);
            }),
            // "Each player chooses a creature they control. Destroy the rest."
            new Rule(@"Each player chooses (?<n>#) (?<what>[^.]+?) they control(?:\. (?<do>Destroy|Exile) the rest|, then (?<do>sacrifice)s the rest)\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var count = p.ParseNumber(m.Groups["n"].Value);
                if (filter == null || count == null || Regex.IsMatch(m.Groups["what"].Value, ",| and ", Options)) return null;
                var verb = m.Groups["do"].Value.ToLowerInvariant();
                return p.Then(m, new KeepChosen(filter, count, verb));
            }),
            // "Whenever you gain life this turn, ..." and "Whenever a creature you control enters this turn, ..."
            new Rule(@"Whenever (?<event>[^.""]+?) this turn, (?<rest2>.+)", (p, m) =>
            {
                var (before, targets) = (p._scope, p._scope.Targets.Count);
                p._scope = before.Copy();
                var when = p.ParseEvent(m.Groups["event"].Value);
                var effect = when == null ? null : p.ParseEffect(m.Groups["rest2"].Value);
                var isUsable = effect != null && p._scope.Targets.Count == targets;
                p._scope = before;
                return !isUsable ? null : new Sequence(when.Select(w => (Effect)new SetUpTrigger(m.Value, w, effect) { IsRepeated = true, IsOnlyThisTurn = true }).ToArray());
            })
        };

        // ---------------------------------------------------------------- One clause

        private static readonly Regex BothSubjects = new Regex(@"^(?<one>~|it|that creature|you|target opponent|that player) and (?<two>(?!that|~|it\b|target)[^,.""]+? you control|~|the attacking player|that player|target opponent) (?<verb>each |both )?(?<does>(?:gains?|gets?|draws?|loses?|creates?|mills?|discards?|scry|sacrifices?|has|have) .+)$", Options);
        private static readonly Regex MassCopy = new Regex(@"^each other (?<cards>[^,.""]+?) becomes a copy of (?<of>that [a-z]+|it|~)(?: until end of turn)?(?:, except (?<except>.+))?$", Options);
        private static readonly Regex KeywordAction = new Regex(@"^(?:(?<support>support)|(?<cards>it|~|that creature|target [^,.""]+?) (?<verb>endures|connives)|(?<self>incubate|earthbend|amass [A-Z][a-z]+|bolster|surveil|scry|mill|blight)) (?<n>X|\d+)(?:, where X is (?<x>[^.""]+))?$", Options);
        private static readonly Regex CannotCast = new Regex(@"^(?<who>target player|target opponent|its controller|that player|your opponents|each opponent|that creature's controller) can't cast (?<what>(?:[a-z]+ )*spells) this turn$", Options);

        private Effect ParseSum(string text)
        {
            var match = KeywordAction.Match(text);
            if (match.Success && (match.Groups["support"].Success || match.Groups["x"].Success))
            {
                if ((match.Groups["n"].Value == "X") != match.Groups["x"].Success) return null;
                var before = _scope.X;
                if (match.Groups["x"].Success && (_scope.X = ParseExpression(match.Groups["x"].Value)) == null)
                {
                    _scope.X = before;
                    return null;
                }
                var found = match.Groups["support"].Success ? ParseClause($"put a +1/+1 counter on each of up to {Wording.Number(int.Parse(match.Groups["n"].Value))} {(_isSpell ? "" : "other ")}target creatures")
                    : ParseClause(text.Substring(0, match.Groups["x"].Index - ", where X is ".Length));
                _scope.X = before;
                return found;
            }
            match = MassCopy.Match(text);
            if (match.Success)
            {
                var cards = ParsePermanents(match.Groups["cards"].Value);
                var original = cards == null ? null : ParseCards(match.Groups["of"].Value);
                var changes = match.Groups["except"].Success ? ParseCopyChanges(Regex.Replace(match.Groups["except"].Value, " until end of turn$", "", Options)) : null;
                if (original == null || (match.Groups["except"].Success && changes == null)) return null;
                return new BecomeCopy(new CardSet("the others", c => cards.FindIn(ZoneType.Battlefield, c).Except(original.Find(c))), original, changes, text.IndexOf("until end of turn", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            match = CannotCast.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var spells = ParseSpells(match.Groups["what"].Value);
                return who == null || spells == null ? null : new ForbidSpells(who, spells.Value.Filter);
            }
            match = BothSubjects.Match(text);
            if (!match.Success || text.IndexOf(" and target", StringComparison.OrdinalIgnoreCase) > 0) return null;
            // Both do the same, one after the other. What they are is worked out for each of them.
            var (one, two, does) = (match.Groups["one"].Value, match.Groups["two"].Value, match.Groups["does"].Value);
            if (Regex.IsMatch(does, "\\btarget\\b|where X", Options)) return null;
            var isPlayers = Regex.IsMatch(one, "^(?:you|target opponent|that player)$", Options);
            if (isPlayers)
            {
                var (first, second) = (ParsePlayers(one), ParsePlayers(two));
                return first == null || second == null || ToBaseVerb(does) == null ? null : ParsePredicate(first.And(second), ToBaseVerb(does));
            }
            var (it, that) = (_scope.It, _scope.That);
            var third = Regex.Replace(does, "^(?:gains?|gets?|has|have)", w => w.Value.StartsWith("ga", StringComparison.OrdinalIgnoreCase) ? "gains" : w.Value.StartsWith("ge", StringComparison.OrdinalIgnoreCase) ? "gets" : "has", Options);
            if (!Regex.IsMatch(third, "^(?:gains|gets|has) ", Options)) return null;
            var a = ParseClause($"{one} {third}");
            (_scope.It, _scope.That) = (it, that);
            var b = a == null ? null : ParseClause($"{(two == "~" ? "~" : "other " + two)} {(two == "~" ? third : Regex.Replace(third, "^(gain|get)s", "$1", Options))}");
            return b == null ? null : new Sequence(a, b);
        }

        // ---------------------------------------------------------------- What mana does for the spell it pays for

        private static readonly Regex ManaGives = new Regex(@"^(?:If (?:that|this) mana is (?:spent on|spent to cast)|When you spend this mana to cast|If any of that mana is spent on) (?:an? )?(?<spells>.+?), (?:(?<haste>it gains haste(?<eot> until end of turn)?)|(?<sure>that spell can't be countered|it can't be countered)|(?:that creature|it) enters with an additional (?<counter>[+-]1/[+-]1|[a-z]+) counter on it)\.?$", Options);

        private static readonly Regex GivesForEachCast = new Regex(@"^If you spend this mana to cast your commander, it enters with a number of additional \+1/\+1 counters on it equal to the number of times it's been cast from the command zone this game\.?$", Options);

        /// <summary>"If that mana is spent on a Dragon creature spell, it gains haste until end of turn."</summary>
        private ManaRestriction ParseManaGift(string sentence)
        {
            if (GivesForEachCast.IsMatch(sentence))
            {
                return new ManaRestriction("and it gives counters to your commander", _ => true)
                {
                    AllowsOtherCosts = true,
                    Gift = new ManaGift { Spells = Such("your commander", (card, c) => card.IsCommander && card.OwnerId == c.ControllerId), Counter = CounterType.PlusOnePlusOne, IsForEachCast = true }
                };
            }
            var match = ManaGives.Match(sentence);
            if (!match.Success) return null;
            var noun = ParseNoun(match.Groups["spells"].Value);
            if (noun == null || !noun.IsSpell) return null;
            return new ManaRestriction("and " + (match.Groups["haste"].Success ? "it gives haste to " : match.Groups["sure"].Success ? "it protects " : "it gives a counter to ") + match.Groups["spells"].Value, _ => true)
            {
                AllowsOtherCosts = true,
                Gift = new ManaGift
                {
                    Spells = noun.Filter, GivesHaste = match.Groups["haste"].Success, IsOnlyThisTurn = match.Groups["eot"].Success, CannotBeCountered = match.Groups["sure"].Success,
                    Counter = match.Groups["counter"].Success ? match.Groups["counter"].Value : null
                }
            };
        }

        // ---------------------------------------------------------------- Conditions and amounts

        private static readonly Regex CardsInHand = new Regex(@"^you have (?<n>[a-z]+) or (?<more>more|fewer) cards in (?:your )?hand$", Options);
        private static readonly Regex PermanentTypes = new Regex(@"^there are (?<n>[a-z]+) or more permanent types among cards in your graveyard$", Options);

        private Condition ParseSumCondition(string text)
        {
            var match = CardsInHand.Match(text);
            if (match.Success && ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is int n && n >= 0)
            {
                return match.Groups["more"].Value.Equals("more", StringComparison.OrdinalIgnoreCase) ? new Condition(text, c => c.Controller.Hand.Count >= n) : new Condition(text, c => c.Controller.Hand.Count <= n);
            }
            match = PermanentTypes.Match(text);
            if (match.Success && ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is int types && types > 0)
            {
                return new Condition(text, c => new[] { "Artifact", "Battle", "Creature", "Enchantment", "Land", "Planeswalker" }.Count(t => c.Controller.Graveyard.Any(o => o.Face.HasType(t))) >= types);
            }
            return null;
        }

        /// <summary>"The amount of life you gained this turn", "the amount of mana spent to cast that spell" and "the difference between its power and toughness".</summary>
        private Amount ParseSumAmount(string text)
        {
            var match = Regex.Match(text, "^(?:the amount of |the total amount of )?life (?<who>you|your opponents) (?:have |'ve )?(?<how>gained|lost) this turn$|^the life you've (?<how>gained|lost) this turn$", Options);
            if (match.Success)
            {
                var type = match.Groups["how"].Value.Equals("gained", StringComparison.OrdinalIgnoreCase) ? TriggerType.GainLife : TriggerType.LoseLife;
                var isYou = !match.Groups["who"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c => c.State.History.Where(e => e.Type == type && (e.PlayerId == c.ControllerId) == isYou).Sum(e => e.Amount));
            }
            match = Regex.Match(text, "^(?:the amount of )?mana spent to cast (?:that spell|it|her|him|~)$", Options);
            if (match.Success)
            {
                // Of a spell that was countered or copied by this very effect, nobody remembers it.
                var which = Regex.IsMatch(text, "that spell$", Options) ? _scope.That ?? _scope.It : _scope.It ?? CardSet.Source;
                // Tokens that were just created are not cast, so then "it" is the card itself.
                var isSource = which?.Text == CardSet.Source.Text || (!text.EndsWith("spell", StringComparison.OrdinalIgnoreCase) && which?.Text == CardSet.Selected.Text) || Regex.IsMatch(text, " (?:her|him)$", Options) || text.EndsWith("~", StringComparison.Ordinal);
                // "Counter target spell": what was spent for it is still known.
                if (!isSource && text.EndsWith("that spell", StringComparison.OrdinalIgnoreCase) && _scope.Targets.Count > 0 && which?.Text == CardSet.Target(_scope.Targets.Count - 1).Text)
                {
                    return new Amount(text, c => which.Recall(c).Sum(c.CountManaSpent));
                }
                if (!isSource && which?.Text != CardSet.TriggerCard.Text) return null;
                return new Amount(text, c => ((isSource ? c.Source.ManaSpent : c.Trigger?.Item?.ManaSpent ?? c.Trigger?.Card?.ManaSpent) ?? Array.Empty<ManaType>()).Count);
            }
            match = Regex.Match(text, "^the difference between (?:its|that creature's) power and (?:its )?toughness$", Options);
            if (match.Success && (_scope.That ?? _scope.It) is CardSet it) return new Amount(text, c => it.Recall(c).Select(o => Math.Abs(o.Power - o.Toughness)).FirstOrDefault());
            match = Regex.Match(text, "^one plus (?<rest>.+)$", Options);
            return match.Success ? ParseExpression(match.Groups["rest"].Value)?.Plus(1) : null;
        }

        // ---------------------------------------------------------------- What is always true

        private static readonly StaticRule[] SumStaticRules =
        {
            new StaticRule(@"(?<rest>(?:the first )?[^"".]*?spells? you cast[^"".]*? costs? \{\d+\} less to cast) and (?:(?<flash>can be cast as though (?:it|they) had flash)|(?<sure>can't be countered))", (p, m) =>
            {
                var cheaper = p.ParseStaticRules(m.Groups["rest"].Value);
                if (cheaper == null || m.Groups["flash"].Success || cheaper.Count != 1 || cheaper[0].CostChange?.Applies != null) return null;
                return cheaper.Concat(new[] { new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.SpellsCannotBeCountered) { Player = Side.You, Cards = cheaper[0].CostChange.Spells } } }).ToList();
            }),
            new StaticRule(@"(?<who>~|vehicles you control|creatures you control) crews vehicles as though its power were (?<n>\d+) greater|~ saddles mounts and crews vehicles as though its power were (?<n>\d+) greater", (p, m) =>
                Only(m, new RuleChange(RuleType.CrewsWithMorePower) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value), Cards = new CardFilter("this") { Where = (card, c) => card == c.Source } }))
        };

        /// <summary>"As long as you control your commander, ~ gets +2/+2 and other creatures you control have trample": two abilities with one condition.</summary>
        private bool TryStaticPair(string line)
        {
            var match = Regex.Match(line, @"^(?<when>(?:As long as [^,""]+|During your turn), )?(?<one>~ (?:gets?|has|have) [^""]+?) and (?<two>(?:other )?[^"",]+? (?:you control|your opponents control)(?: with [a-z]+)? (?:gets?|get|have|can't) [^""]+)\.$", Options);
            if (!match.Success) return false;
            var (statics, scope) = (_behavior.Statics.Count, _scope.Copy());
            if (TryStatic($"{match.Groups["when"].Value}{match.Groups["one"].Value}."))
            {
                _scope = scope.Copy();
                if (TryStatic($"{match.Groups["when"].Value}{match.Groups["two"].Value}.")) return true;
            }
            _behavior.Statics.RemoveRange(statics, _behavior.Statics.Count - statics);
            _scope = scope;
            return false;
        }

        /// <summary>"During your turn, ~ and other Knights you control have flying": the same for both.</summary>
        private bool TryStaticForBoth(string line)
        {
            var match = Regex.Match(line, @"^(?<when>(?:As long as [^,""]+|During your turn), )?~ and (?<two>(?:other )?[^"",]+? you control) (?<does>(?:get|have) [^""]+)\.$", Options);
            if (!match.Success) return false;
            var other = match.Groups["two"].Value.StartsWith("other ", StringComparison.OrdinalIgnoreCase) ? match.Groups["two"].Value : "other " + match.Groups["two"].Value;
            var (statics, scope) = (_behavior.Statics.Count, _scope.Copy());
            var single = Regex.Replace(match.Groups["does"].Value, "^(get|have)", w => w.Value.Equals("get", StringComparison.OrdinalIgnoreCase) ? "gets" : "has", Options);
            if (TryStatic($"{match.Groups["when"].Value}~ {single}."))
            {
                _scope = scope.Copy();
                if (TryStatic($"{match.Groups["when"].Value}{other} {match.Groups["does"].Value}.")) return true;
            }
            _behavior.Statics.RemoveRange(statics, _behavior.Statics.Count - statics);
            _scope = scope;
            return false;
        }
    }
}

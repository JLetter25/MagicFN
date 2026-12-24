using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Unity warns about static fields that could keep something from the last time Play was pressed. The tables of
// wordings in this file are built once and never change. Unity's attribute for saying so is not available here,
// because Core does not depend on Unity.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // What spells and abilities do when they resolve.
    internal sealed partial class OracleParser
    {
        /// <summary>A wording and what it means. "#" in a pattern stands for a number.</summary>
        private sealed class Rule
        {
            private readonly Regex _pattern;
            private readonly Func<OracleParser, Match, Effect> _build;

            public Rule(string pattern, Func<OracleParser, Match, Effect> build)
            {
                _pattern = new Regex("^(?:" + pattern.Replace("#", Number).Replace("MANA", Mana) + ")$", Options);
                _build = build;
            }

            public Effect Apply(OracleParser parser, string text)
            {
                var match = _pattern.Match(text);
                return match.Success ? _build(parser, match) : null;
            }
        }

        // ---------------------------------------------------------------- Several sentences

        /// <summary>Wordings that reach over several sentences. They are tried at the beginning of the text.</summary>
        private static readonly Rule[] Passages =
        {
            new Rule(@"Choose a creature type(?: other than (?<except>[A-Z][a-z]+))?\.(?<rest> .+)", (p, m) =>
            {
                p._scope.ChoosesType = true;
                return p.Then(m, new ChooseCreatureType { Except = m.Groups["except"].Success ? m.Groups["except"].Value : null });
            }),
            new Rule(@"You may (?<cost>(?:pay|sacrifice|discard) [^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) => p.Then(m, p.Paid(PlayerSet.You, m))),
            new Rule(@"You may (?!pay |sacrifice |discard )(?<first>[^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new OptionalMay(m.Groups["first"].Value + "?", new Sequence(first, then)));
            }),
            new Rule(@"(?<who>that player|its controller) may pay (?<cost>[^.]+)\. If (?:the player|that player|they) (?:doesn't|don't), (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = p.ParseCost("pay " + m.Groups["cost"].Value);
                var then = who == null || cost == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new UnlessPays(who, cost, then));
            }),
            new Rule(@"(?<first>[^.]+)\. If (?<condition>[^.,]+), (?:instead (?<then>[^.]+)|(?<then>[^.]+) instead)\.(?<rest>.*)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["condition"].Value);
                var first = condition == null ? null : p.ParseSentence(m.Groups["first"].Value);
                var targets = p._scope.Targets.Count;
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                // A second set of targets would have to be chosen before anyone knows which half happens.
                return then == null || p._scope.Targets.Count != targets ? null : p.Then(m, new Conditional(condition, then, first));
            }),
            new Rule(@"(?:Look at|Reveal) the top (?<count>#) cards of your library\. (?<may>You may )?(?:reveal |put )(?<what>[^.]+?) from among them (?:and put (?:it|that card|them|the revealed cards) )?(?<to>into your hand|onto the battlefield(?: tapped)?)\. (?:Then )?put the rest (?<rest1>on the bottom of your library in (?:any|a random) order|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, m.Groups["what"].Value)),
            new Rule(@"(?:Look at|Reveal) the top (?<count>#) cards of your library(?:\. Put|, then put) (?<what>one|two|three) of them (?<to>into your hand) and the (?:rest|others?) (?<rest1>on the bottom of your library(?: in (?:any|a random) order)?|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, m.Groups["what"].Value + " card")),
            new Rule(@"Reveal the top (?<count>#) cards of your library\. Put all (?<what>[^.]*?cards[^.]*?) revealed this way (?<to>into your hand) and the rest (?<rest1>on the bottom of your library in (?:any|a random) order|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, "any number of " + m.Groups["what"].Value, takesAll: true)),
            new Rule(@"Look at the top card of your library\. If it's an? (?<what>[^,.]+), you may reveal it and put it into your hand\.(?<rest>.*)", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                return noun == null || !noun.IsCard || noun.HasZone ? null : p.Then(m, new TakeTopCard(noun.Filter));
            }),
            new Rule(@"Reveal cards from the top of your library until you reveal (?<count>an?|X) (?<what>[^,.]+)(?:, where X is (?<x>[^.]+))?\. Put (?:that card|those cards) (?<to>into your hand|onto the battlefield)" +
                @"(?:(?:,| and|, then) shuffle the rest(?: of the revealed cards)? into your library|(?<bottom> and the rest on the bottom of your library in a random order))\.(?<rest>.*)", (p, m) =>
            {
                if (m.Groups["x"].Success != (m.Groups["count"].Value == "X")) return null;
                var noun = p.ParseNoun(m.Groups["what"].Value);
                var count = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : 1;
                if (noun == null || !noun.IsCard || noun.HasZone || count == null) return null;
                return p.Then(m, new RevealUntil(noun.Filter, count)
                {
                    Destination = m.Groups["to"].Value.Contains("hand") ? ZoneType.Hand : ZoneType.Battlefield,
                    PutsRestOnBottom = m.Groups["bottom"].Success
                });
            })
        };

        private Effect Paid(PlayerSet who, Match m)
        {
            var cost = ParseCost(m.Groups["cost"].Value);
            // "That creature" would now be the one that was sacrificed, which nothing keeps track of.
            if (cost?.Sacrifice != null || cost?.Discard != null) _scope.Mention(null);
            var then = cost == null ? null : ParseSentence(m.Groups["then"].Value);
            return then == null ? null : new OptionalMay(Capitalize(m.Groups["cost"].Value) + "?", then) { Who = who, Cost = cost };
        }

        private Effect TakeFromTop(Match m, string what, bool takesAll = false)
        {
            var match = Regex.Match(what, $@"^(?:(?<any>any number of)|(?<upto>up to )?(?<count>{Number})) (?<noun>.+)$", Options);
            var noun = match.Success ? ParseNoun(match.Groups["noun"].Value) : null;
            var count = ParseNumber(m.Groups["count"].Value);
            if (noun == null || !noun.IsCard || noun.HasZone || count == null) return null;
            return Then(m, new TakeFromTop(count, noun.Filter, match.Groups["any"].Success ? int.MaxValue : ParseWord(match.Groups["count"].Value.ToLowerInvariant()))
            {
                IsOptional = m.Groups["may"].Success || match.Groups["upto"].Success || match.Groups["any"].Success,
                TakesAll = takesAll,
                Destination = m.Groups["to"].Value.Contains("hand") ? ZoneType.Hand : ZoneType.Battlefield,
                IsTapped = m.Groups["to"].Value.EndsWith("tapped", StringComparison.Ordinal),
                Rest = m.Groups["rest1"].Value.Contains("graveyard") ? ZoneType.Graveyard : ZoneType.Library
            });
        }

        /// <summary>Goes on with whatever text comes after a passage.</summary>
        private Effect Then(Match m, Effect effect)
        {
            var rest = m.Groups["rest"].Value.Trim();
            if (effect == null || rest.Length == 0) return effect;
            var next = ParseEffect(rest);
            return next == null ? null : new Sequence(effect, next);
        }

        /// <summary>The whole text of an ability, or null if any part of it is not understood.</summary>
        private Effect ParseEffect(string text)
        {
            text = text.Trim();
            foreach (var passage in Passages)
            {
                if (Try(() => passage.Apply(this, text)) is Effect effect) return effect;
            }

            var steps = new List<Effect>();
            foreach (var sentence in SplitSentences(text))
            {
                var step = ParseSentence(sentence);
                if (step == null) return null;
                steps.Add(step);
            }
            return steps.Count == 0 ? null : steps.Count == 1 ? steps[0] : new Sequence(steps.ToArray());
        }

        private static IEnumerable<string> SplitSentences(string text) =>
            Regex.Split(text, @"(?<=\.""?) ").Select(s => s.Trim()).Where(s => s.Length > 0);

        /// <summary>Undoes everything that a failed attempt has noted down.</summary>
        private Effect Try(Func<Effect> parse)
        {
            var before = _scope;
            _scope = before.Copy();
            var effect = parse();
            if (effect == null) _scope = before;
            return effect;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex Where = new Regex(@"^(?<rest>.+), where X is (?<what>[^,]+)$", Options);
        private static readonly Regex UntilFirst = new Regex(@"^Until end of turn, (?<rest>.+)$", Options);

        private Effect ParseSentence(string sentence)
        {
            sentence = sentence.Trim().TrimEnd('.');
            if (Regex.IsMatch(sentence, "^(?:it|they|that creature|those creatures|an? [a-z]+ destroyed this way|[a-z]+ destroyed this way) can't be regenerated$", Options)) return new Sequence(); // Nothing regenerates here.
            var until = UntilFirst.Match(sentence);
            if (until.Success) sentence = until.Groups["rest"].Value + " until end of turn";

            var where = Where.Match(sentence);
            if (!where.Success) return ParseClause(sentence);
            return Try(() =>
            {
                // "That creature's power" often means the target, so the main part is read first.
                Amount x = null;
                _scope.X = new Amount("X, " + where.Groups["what"].Value, c => x.Evaluate(c));
                var before = _scope.It;
                var effect = ParseClause(where.Groups["rest"].Value);
                if (effect == null || !_scope.UsesX) return null;
                // "Its power" after another creature was mentioned could be about either.
                if (before != null && _scope.It != before && where.Groups["what"].Value.StartsWith("its ", StringComparison.OrdinalIgnoreCase)) return null;
                x = ParseExpression(where.Groups["what"].Value);
                return x == null ? null : effect;
            });
        }

        private static readonly Regex Condition1 = new Regex(@"^(?:then )?if (?<condition>[^,]+), (?<rest>.+)$", Options);
        private static readonly Regex Condition2 = new Regex(@"^(?<rest>.+) if (?<condition>[^,]+)$", Options);
        private static readonly Regex Unless = new Regex(@"^(?<rest>.+) unless (?<who>its controller|that player|they|you) pays? (?<cost>[^,]+)$", Options);
        private static readonly Regex ForEach = new Regex(@"^(?:for each (?<noun>[^,]+), (?<rest>.+)|(?<rest>.+) for each (?<noun>[^,]+?)(?<tail> until end of turn)?)$", Options);
        private static readonly Regex May = new Regex(@"^(?<who>.+?) may (?<rest>.+)$", Options);
        private static readonly Regex Subject = new Regex(@"^(?<who>you|target player|target opponent|each player|each opponent|each other player|that player|they|its controller|its owner|" +
            @"that (?:creature|permanent|spell|land)'s controller|defending player|the player|that opponent) (?<rest>[a-z]+(?: .+)?)$", Options);

        /// <summary>A sentence or a part of one. Longer ones are taken apart until every part is known.</summary>
        private Effect ParseClause(string text)
        {
            text = Regex.Replace(text.Trim(), "^(?:then|also) ", "", Options);

            var match = Unless.Match(text);
            if (match.Success && Try(() =>
            {
                var rest = ParseClause(match.Groups["rest"].Value);
                var who = rest == null ? null : ParsePlayers(match.Groups["who"].Value);
                var cost = who == null ? null : ParseCost("pay " + match.Groups["cost"].Value);
                return cost == null ? null : new UnlessPays(who, cost, rest);
            }) is Effect unless) return unless;

            match = May.Match(text);
            if (match.Success && Try(() => ParseMay(match)) is Effect may) return may;

            if (Try(() => ParseSimple(text)) is Effect simple) return simple;

            match = Condition1.Match(text);
            if (!match.Success) match = Condition2.Match(text);
            if (match.Success && Try(() =>
            {
                var condition = ParseCondition(match.Groups["condition"].Value);
                var rest = condition == null ? null : ParseClause(match.Groups["rest"].Value);
                return rest == null ? null : new Conditional(condition, rest);
            }) is Effect conditional) return conditional;

            match = ForEach.Match(text);
            if (match.Success && _scope.Factor == null && Try(() =>
            {
                _scope.Factor = ParseCount(match.Groups["noun"].Value);
                var rest = _scope.Factor == null ? null : ParseSimple(match.Groups["rest"].Value + match.Groups["tail"].Value);
                var isUsed = _scope.UsesFactor;
                _scope.Factor = null;
                _scope.UsesFactor = false;
                return isUsed ? rest : null;
            }) is Effect forEach) return forEach;

            // "Draw two cards, then discard a card" and "you gain 2 life and draw a card".
            foreach (Match split in Regex.Matches(text, @", then |, and | and |, ", Options))
            {
                var both = Try(() =>
                {
                    var first = ParseClause(text.Substring(0, split.Index));
                    var second = first == null ? null : ParseClause(text.Substring(split.Index + split.Length));
                    return second == null ? null : new Sequence(first, second);
                });
                if (both != null) return both;
            }
            return null;
        }

        private Effect ParseMay(Match match)
        {
            var who = match.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase) ? PlayerSet.You : ParsePlayers(match.Groups["who"].Value);
            if (who == null) return null;
            var rest = match.Groups["rest"].Value;
            var isYou = who.Text == PlayerSet.You.Text;
            // The player who may do it is also the one who does it. With "each player may", everyone decides separately.
            var actor = isYou ? who : PlayerSet.Deciding;
            _scope.Subject = actor;
            var effect = ParsePredicate(actor, rest) ?? (isYou ? ParseClause(rest) : null);
            return effect == null ? null : new OptionalMay(Capitalize(rest.Substring(0, 1)) + rest.Substring(1) + "?", effect) { Who = who };
        }

        private Effect ParseSimple(string text)
        {
            _scope.CanAsk = true;
            var effect = ParseSimpleParts(text);
            _scope.CanAsk = false;
            if (effect == null || _scope.Before.Count == 0) return effect;
            var steps = _scope.Before.Concat(new[] { effect }).ToArray();
            _scope.Before.Clear();
            return new Sequence(steps);
        }

        private Effect ParseSimpleParts(string text)
        {
            var subject = Subject.Match(text);
            if (subject.Success)
            {
                var players = ParsePlayers(subject.Groups["who"].Value);
                if (players == null) return null;
                _scope.Subject = players;
                return ParsePredicate(players, ToBaseVerb(subject.Groups["rest"].Value) ?? subject.Groups["rest"].Value);
            }
            var predicate = ToBaseVerb(text);
            if (predicate != null) return ParsePredicate(_scope.Subject, predicate);
            return ParsePredicate(PlayerSet.You, text) ?? Apply(CardRules, text);
        }

        private Effect ParsePredicate(PlayerSet who, string text)
        {
            var before = _who;
            _who = who;
            var effect = Apply(PlayerRules, text);
            _who = before;
            return effect;
        }

        /// <summary>The player that the current rule in PlayerRules is about.</summary>
        private PlayerSet _who = PlayerSet.You;

        private Effect Apply(Rule[] rules, string text)
        {
            foreach (var rule in rules)
            {
                if (Try(() => rule.Apply(this, text)) is Effect effect) return effect;
            }
            return null;
        }

        /// <summary>"loses 2 life" to "lose 2 life", or null when it does not begin with such a verb.</summary>
        private static string ToBaseVerb(string text)
        {
            var match = Regex.Match(text, "^(?<verb>draw|lose|gain|discard|mill|sacrifice|create|shuffle|reveal|put|add|get|take|exile|return)s (?<rest>.+)$", Options);
            if (match.Success) return match.Groups["verb"].Value.ToLowerInvariant() + " " + match.Groups["rest"].Value;
            return text.StartsWith("searches ", StringComparison.OrdinalIgnoreCase) ? "search " + text.Substring(9) : null;
        }

        // ---------------------------------------------------------------- What players do

        private static readonly Rule[] PlayerRules =
        {
            new Rule("draw (?<n>#)(?: additional)? cards?", (p, m) => p.With(m, n => new DrawCards(p._who, n))),
            new Rule("draw cards equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => new DrawCards(p._who, n))),
            new Rule("gain (?<n>#) life", (p, m) => p.With(m, n => new GainLife(p._who, n))),
            new Rule("gain life equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => new GainLife(p._who, n))),
            new Rule("lose (?<n>#) life", (p, m) => p.With(m, n => p.Remembering(new LoseLife(p._who, n)))),
            new Rule("lose life equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => p.Remembering(new LoseLife(p._who, n)))),
            new Rule("discard (?<n>#) cards?", (p, m) => p.With(m, n => p.Remembering(new DiscardCards(p._who, n)))),
            new Rule("discard (?:your|their) hand", (p, m) => p.Remembering(new DiscardCards(p._who, null))),
            new Rule("mill (?<n>#) cards?", (p, m) => p.With(m, n => new Mill(p._who, n))),
            new Rule("put the top (?<n>#) cards of (?:your|their) library into (?:your|their) graveyard", (p, m) => p.With(m, n => new Mill(p._who, n))),
            new Rule("scry (?<n>#)", (p, m) => p.IsYou ? p.With(m, n => new Scry(n)) : null),
            new Rule("surveil (?<n>#)", (p, m) => p.IsYou ? p.With(m, n => new Scry(n, isSurveil: true)) : null),
            new Rule("investigate", (p, m) => p.IsYou ? new CreateToken(Tokens.FindArtifact("Clue"), 1) : null),
            new Rule("shuffle|shuffle (?:your|their) library", (p, m) => new ShuffleLibrary(p._who)),
            new Rule("take an extra turn after this one", (p, m) => new AddExtraTurn(p._who)),
            new Rule("sacrifice (?<n>#|another) (?<what>.+?)(?: of (?:their|your) choice)?", (p, m) =>
            {
                var isOther = m.Groups["n"].Value == "another";
                var filter = p.ParsePermanents((isOther ? "another " : "") + m.Groups["what"].Value);
                var count = isOther ? 1 : p.ParseNumber(m.Groups["n"].Value);
                // Nothing keeps track of what was sacrificed, so "that creature" would be understood wrongly.
                p._scope.Mention(null);
                return filter == null || count == null ? null : new Sacrifice(p._who, count, filter);
            }),
            new Rule("look at the top (?<n>#) cards of your library, then put them back in any order", (p, m) => p.IsYou ? p.With(m, n => new ArrangeTop(n)) : null),
            new Rule("proliferate", (p, m) => p.IsYou ? new Proliferate() : null),
            new Rule("populate", (p, m) => p.ParseTokenCopy("a token that's a copy of a creature token you control")),
            new Rule("create (?<what>.+)", (p, m) => p.ParseToken(m.Groups["what"].Value)),
            new Rule("search (?:your|their) library for (?<what>[^,]+|an? (?:[A-Z][a-z]+, )+or [A-Z][a-z]+ card), (?:(?:reveal|reveals) (?:it|that card|those cards|them), )?put (?:it|that card|them|those cards) (?<to>into (?:your|their) hand|onto the battlefield|into (?:your|their) graveyard)(?<tapped> tapped)?, then shuffle",
                (p, m) => p.ParseSearch(m)),
            new Rule("search (?:your|their) library for (?<what>[^,]+), (?:reveal (?:it|that card), )?then shuffle and put (?:it|that card) on top(?: of (?:your|their) library)?", (p, m) => p.ParseSearch(m)),
            new Rule("search (?:your|their) library for (?<what>up to two [^,]+), reveal those cards, put one (?<to>onto the battlefield)(?<tapped> tapped)? and the other into (?:your|their) hand, then shuffle",
                (p, m) => p.ParseSearch(m, ZoneType.Hand)),
            new Rule("add (?<mana>MANA)", (p, m) =>
            {
                var mana = ParseMana(m.Groups["mana"].Value);
                return p.IsYou && mana != null ? new AddMana(mana) : null;
            }),
            new Rule("add (?<n>one|two|three|four|five) mana (?:of any color|in any combination of colors)", (p, m) =>
                p.IsYou ? new AddMana(ParseWord(m.Groups["n"].Value.ToLowerInvariant())) : null)
        };

        private bool IsYou => _who.Text == PlayerSet.You.Text;

        private Effect With(Match m, Func<Amount, Effect> build)
        {
            var number = ParseNumber(m.Groups["n"].Value);
            return number == null ? null : build(number);
        }

        private Effect WithExpression(Match m, Func<Amount, Effect> build)
        {
            var number = ParseExpression(m.Groups["what"].Value);
            return number == null ? null : build(number);
        }

        /// <summary>"That much" in the next sentence means the result of this effect.</summary>
        private Effect Remembering(Effect effect)
        {
            _scope.ThatMuch = Amount.ThatMany;
            return effect;
        }

        private static ManaType[] ParseMana(string text)
        {
            var mana = new List<ManaType>();
            foreach (Match symbol in Regex.Matches(text, @"\{([^}]+)\}", Options))
            {
                if (!ManaCost.TryParseType(symbol.Groups[1].Value, out var type)) return null;
                mana.Add(type);
            }
            return mana.ToArray();
        }

        private Effect ParseSearch(Match m, ZoneType? second = null)
        {
            var what = Regex.Match(m.Groups["what"].Value, $@"^(?:up to )?(?<n>{Number}) (?<noun>.+)$", Options);
            if (!what.Success) return null;
            var alternatives = Regex.Split(what.Groups["noun"].Value, " or an? ", Options).Select(ParseNoun).ToList();
            var count = ParseWord(what.Groups["n"].Value.ToLowerInvariant());
            if (alternatives.Any(n => n == null || !n.IsCard || n.HasZone) || count < 1) return null;

            var filter = alternatives[0].Filter;
            if (alternatives.Count > 1) filter = new CardFilter(what.Groups["noun"].Value) { Where = (card, context) => alternatives.Any(a => a.Filter.Matches(card, context)) };
            var to = m.Groups["to"].Value;
            var zone = to.Contains("hand") ? ZoneType.Hand : to.Contains("battlefield") ? ZoneType.Battlefield : to.Contains("graveyard") ? ZoneType.Graveyard : ZoneType.Library;
            var destinations = second == null ? Enumerable.Repeat(zone, count).ToArray() : new[] { zone, second.Value };
            _scope.Mention(CardSet.Selected);
            return new SearchLibrary(filter, destinations) { Who = _who, IsTapped = m.Groups["tapped"].Success };
        }

        private static readonly Regex TokenText = new Regex($@"^(?<tapped>tapped )?(?<power>\d+|X)/(?<toughness>\d+|X) (?<colors>(?:white|blue|black|red|green|colorless)(?:(?:,| and|, and) (?:white|blue|black|red|green))*) " +
            @"(?<types>[A-Z][A-Za-z' ]*?(?:artifact |enchantment )?)(?<creature>creature )tokens?(?: with (?<keywords>[^""]+))?$", RegexOptions.CultureInvariant);

        /// <summary>"A token that's a copy of target creature" and, after that, "five of those tokens".</summary>
        private Effect ParseTokenCopy(string text)
        {
            var more = Regex.Match(text, $"^(?<n>{Number}) of those tokens$", Options);
            if (more.Success)
            {
                var number = _scope.ThoseTokens == null ? null : ParseNumber(more.Groups["n"].Value);
                return number == null ? null : _scope.ThoseTokens(number);
            }
            var match = Regex.Match(text, $"^(?<n>{Number}) (?<tapped>tapped )?tokens? (?:that's a copy|that are copies) of (?<cards>.+?)(?:, except (?<except>.+))?$", Options);
            if (!match.Success) return null;
            var count = ParseNumber(match.Groups["n"].Value);
            var changes = match.Groups["except"].Success ? ParseCopyChanges(match.Groups["except"].Value) : null;
            var cards = count == null || (match.Groups["except"].Success && changes == null) ? null : ParseCards(match.Groups["cards"].Value);
            if (cards == null) return null;
            var who = _who;
            _scope.ThoseTokens = n => new CreateTokenCopy(cards, n, who, changes) { IsTapped = match.Groups["tapped"].Success };
            _scope.Mention(CardSet.Selected);
            return _scope.ThoseTokens(count);
        }

        private Effect ParseToken(string text)
        {
            if (ParseTokenCopy(text) is Effect copy) return copy;
            var match = Regex.Match(text, $@"^(?<n>{Number}) (?<what>.+?)(?<attack> that's tapped and attacking| that are tapped and attacking)?$", Options);
            if (!match.Success || match.Groups["attack"].Success) return null;
            var count = ParseNumber(match.Groups["n"].Value);
            if (count == null) return null;
            var what = match.Groups["what"].Value;
            _scope.Mention(CardSet.Selected);

            var simple = Regex.Match(what, "^(?<tapped>tapped )?(?<name>Treasure|Food|Clue) tokens?$", RegexOptions.CultureInvariant);
            if (simple.Success) return new CreateToken(Tokens.FindArtifact(simple.Groups["name"].Value), count, _who) { IsTapped = simple.Groups["tapped"].Success };

            var token = TokenText.Match(what);
            // A size of X would need a new kind of token for each number.
            if (!token.Success || token.Groups["power"].Value == "X" || token.Groups["toughness"].Value == "X") return null;
            var keywords = token.Groups["keywords"].Success ? ParseKeywords(token.Groups["keywords"].Value) : new string[0];
            if (keywords == null) return null;
            var types = token.Groups["types"].Value.Trim().Split(' ');
            var subtypes = types.Where(t => char.IsUpper(t[0])).ToList();
            var others = types.Where(t => char.IsLower(t[0])).Select(Capitalize).ToList();
            var colors = Regex.Matches(token.Groups["colors"].Value, "white|blue|black|red|green", Options).Cast<Match>()
                .Select(c => "WUBRG"[(int)ParseColor(c.Value).Value].ToString()).ToArray();
            var definition = Tokens.Creature(string.Join(" ", subtypes), int.Parse(token.Groups["power"].Value), int.Parse(token.Groups["toughness"].Value),
                colors, string.Join(", ", keywords), others);
            return new CreateToken(definition, count, _who) { IsTapped = token.Groups["tapped"].Success };
        }

        // ---------------------------------------------------------------- What happens to cards

        private const string UntilEot = " until end of turn";

        private static readonly Rule[] CardRules =
        {
            new Rule("destroy (?<cards>.+)", (p, m) => p.On(m, c => new DestroyPermanent(c))),
            new Rule("exile (?:target player's|(?<all>all)) graveyards?", (p, m) =>
            {
                var player = m.Groups["all"].Success ? PlayerSet.Everyone : p.AddPlayerTarget(TargetSpec.Player);
                return new ExilePermanent(new CardSet("the graveyard", c => player.Find(c).SelectMany(o => o.Graveyard)));
            }),
            new Rule("exile ~, then return (?:it|him|her|them) to the battlefield transformed under (?:your|its owner's|his owner's|her owner's|their owner's) control", (p, m) => new ExileAndReturnTransformed(p._scope.This)),
            new Rule("exile ~", (p, m) =>
            {
                // It is a new object now, so "it" has to be what was really exiled.
                p._scope.It = CardSet.Selected;
                return new ExilePermanent(p._scope.This) { SelectsCards = true };
            }),
            new Rule("exile (?<cards>.+) until ~ leaves the battlefield", (p, m) => p._isSpell ? null : p.On(m, c => new ExilePermanent(c) { UntilSourceLeaves = true })),
            new Rule("exile (?<cards>.+)", (p, m) => p.On(m, c => new ExilePermanent(c))),
            new Rule("return (?<cards>.+) to (?:its owner's hand|their owner's hand|their owners' hands|your hand|its owner's hands)", (p, m) => p.On(m, c => new ReturnToHand(c))),
            new Rule("return (?<cards>.+) to the battlefield(?<tapped> tapped)?(?: under (?:(?<your>your)|its owner's|their owners') control)?(?<tapped2> tapped)?", (p, m) => p.On(m, c =>
                new MoveToZone(c, ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success || m.Groups["tapped2"].Success, UnderYourControl = m.Groups["your"].Success })),
            new Rule("put (?<cards>.+) onto the battlefield(?<tapped> tapped)?(?: under (?<your>your) control)?", (p, m) => p.On(m, c =>
                new MoveToZone(c, ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success, UnderYourControl = m.Groups["your"].Success })),
            new Rule("put (?<cards>.+) (?:on (?:the )?(?<side>top|bottom) of (?:its owner's|your|their owners') (?:library|libraries)(?: in any order)?|into (?:your|its owner's) (?<hand>hand))", (p, m) => p.On(m, c =>
                m.Groups["hand"].Success ? (Effect)new ReturnToHand(c) : new MoveToZone(c, ZoneType.Library) { ToLibraryBottom = m.Groups["side"].Value == "bottom" })),
            new Rule("shuffle (?<cards>.+) into (?:its owner's|your|their owners') (?:library|libraries)", (p, m) => p.On(m, c => new ShuffleIntoLibrary(c))),
            new Rule("counter (?<cards>target .*spell.*|that spell|it)", (p, m) => p.On(m, c => new CounterSpell(c))),
            new Rule("tap (?<cards>.+)", (p, m) => p.On(m, c => new TapPermanent(c))),
            new Rule("untap (?<cards>.+)", (p, m) => p.On(m, c => new UntapPermanent(c))),
            new Rule("transform (?<cards>~|it)|(?<cards>~|it) transforms", (p, m) => p.On(m, c => new Transform(c))),
            new Rule("sacrifice (?<cards>~|it)", (p, m) => p.On(m, c => new Sacrifice(c))),
            new Rule("attach (?<what>~|it) to (?<cards>.+)", (p, m) =>
            {
                // In "attach ~ to it", "it" is still what was mentioned before.
                var what = m.Groups["what"].Value == "~" ? p._scope.This : p.ParseCards("it");
                return what == null ? null : p.On(m, c => new AttachTo(what, c));
            }),
            new Rule("gain control of (?<cards>.+?)(?<eot> until end of turn)?", (p, m) =>
                p.On(m, c => new GainControl(c, m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent))),
            new Rule(@"put (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? on (?<cards>.+)", (p, m) =>
                p.On(m, c => p.With(m, n => new AddCounters(c, m.Groups["type"].Value, n)))),
            new Rule(@"remove (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? from (?<cards>.+)", (p, m) =>
                p.On(m, c => p.With(m, n => new RemoveCounters(c, m.Groups["type"].Value, n)))),

            // Damage. The source is the card itself unless a creature is named.
            new Rule("(?<from>~|it) deals (?<n>#) damage to (?<to>.+)", (p, m) => p.FromSource(m, () => p.With(m, n => p.ParseDamage(n, m.Groups["to"].Value)))),
            new Rule("(?<from>~|it) deals damage equal to (?<what>.+?) to (?<to>.+)", (p, m) => p.FromSource(m, () => p.WithExpression(m, n => p.ParseDamage(n, m.Groups["to"].Value)))),
            new Rule("(?<from>~|it) deals damage to (?<to>.+?) equal to (?<what>.+)", (p, m) => p.FromSource(m, () =>
            {
                // What it counts may be about the target, so the target comes first.
                var targets = p._scope.Targets.Count;
                var effect = p.ParseDamage(0, m.Groups["to"].Value);
                if (effect == null || p._scope.Targets.Count != targets + 1) return null;
                return p.WithExpression(m, n => new DealDamage(n, targets));
            })),
            new Rule("(?<cards>target .+?) deals damage equal to its power to (?<to>target .+)", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["cards"].Value);
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new DealDamage(Amount.PowerOf(from), to) { From = from };
            }),
            new Rule("(?<cards>.+?) fights (?<to>.+)", (p, m) =>
            {
                var first = p.ParseCards(m.Groups["cards"].Value);
                var second = first == null ? null : p.ParseCards(m.Groups["to"].Value);
                return second == null ? null : new Fight(first, second);
            }),

            // Until end of turn.
            new Rule(@"(?<cards>.+?) gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X))(?: and gains? (?<keywords>.+?))? until end of turn", (p, m) =>
            {
                var keywords = m.Groups["keywords"].Success ? ParseKeywords(m.Groups["keywords"].Value) : new string[0];
                return keywords == null ? null : p.On(m, c => new ModifyStatsUntilEot(c, p.ParseBonus(m.Groups["p"].Value), p.ParseBonus(m.Groups["t"].Value), keywords), allowGroups: true);
            }),
            new Rule("(?<cards>.+?) gains? (?<keywords>.+?) until end of turn", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => new GrantKeywordUntilEot(c, keywords), allowGroups: true);
            }),
            new Rule(@"(?<cards>.+?)(?: each)? (?:gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X)) and )?(?:(?<gain>gains?)|loses?) all creature types until end of turn", (p, m) => p.On(m, c =>
            {
                var power = m.Groups["p"].Success ? p.ParseBonus(m.Groups["p"].Value) : null;
                var toughness = m.Groups["t"].Success ? p.ParseBonus(m.Groups["t"].Value) : null;
                var gains = m.Groups["gain"].Success;
                return new ChangeUntilEot(c, x => new Modification
                {
                    Power = power?.Evaluate(x), Toughness = toughness?.Evaluate(x), AddsEveryCreatureType = gains, RemovesCreatureTypes = !gains
                });
            }, allowGroups: true)),
            new Rule(@"(?<cards>.+?) (?:has|have) base power and toughness (?<p>\d+|X)/(?<t>\d+|X)(?<more>(?:(?:,|,? and) gains? [a-z ]+?)*) until end of turn", (p, m) => p.On(m, c =>
            {
                var (power, toughness) = (p.ParseNumber(m.Groups["p"].Value), p.ParseNumber(m.Groups["t"].Value));
                var gained = Regex.Split(m.Groups["more"].Value, "(?:,|,? and) gains? ", Options).Where(g => g.Length > 0).ToList();
                var gainsTypes = gained.RemoveAll(g => g == "all creature types") > 0;
                var keywords = gained.Select(ParseKeywords).ToList();
                if (keywords.Contains(null)) return null;
                return new ChangeUntilEot(c, x => new Modification
                {
                    SetPower = power.Evaluate(x), SetToughness = toughness.Evaluate(x), AddsEveryCreatureType = gainsTypes, Keywords = keywords.SelectMany(k => k).ToArray()
                });
            }, allowGroups: true)),
            new Rule("(?<cards>.+?) becomes? (?<type>the creature type of your choice|that type|the chosen type)(?<also> in addition to its other(?: creature)? types)? until end of turn", (p, m) =>
                !p.FindChosenType(m.Groups["type"].Value.ToLowerInvariant()) ? null : p.On(m, c => new ChangeUntilEot(c, x => new Modification
                {
                    AddTypes = new[] { x.ChosenType }, RemovesCreatureTypes = !m.Groups["also"].Success
                }), allowGroups: true)),
            new Rule("(?<cards>.+?) can't (?<what>be blocked|block) this turn", (p, m) => p.On(m, c =>
                new GrantKeywordUntilEot(c, m.Groups["what"].Value == "block" ? Keyword.CannotBlock : Keyword.CannotBeBlocked), allowGroups: true))
        };

        /// <summary>Builds an effect on the cards in the match, if they can be found.</summary>
        /// <param name="m">Has a group "cards".</param>
        /// <param name="build">Gets the cards.</param>
        /// <param name="allowGroups">Whether "creatures you control" without "all" is meant as a group.</param>
        private Effect On(Match m, Func<CardSet, Effect> build, bool allowGroups = false)
        {
            var text = m.Groups["cards"].Value;
            var cards = ParseCards(text);
            if (cards == null && allowGroups && Regex.IsMatch(text, @"\w+s\b", Options))
            {
                var filter = ParsePermanents(text);
                if (filter != null) cards = _scope.Mention(CardSet.All(filter));
            }
            return cards == null ? null : build(cards);
        }

        /// <summary>For "it deals damage": lifelink, deathtouch and protection look at that card, not at the one with the ability.</summary>
        private Effect FromSource(Match m, Func<Effect> parse)
        {
            var from = m.Groups["from"].Value == "~" ? null : _scope.It;
            if (from == null && m.Groups["from"].Value != "~") return null;
            var effect = parse();
            if (effect is DealDamage damage && from != null && from.Text != CardSet.Source.Text) damage.From = from;
            return effect;
        }

        /// <summary>"+2", "-X" and so on, multiplied by "for each" if there is one.</summary>
        private Amount ParseBonus(string text)
        {
            var number = ParseNumber(text.Substring(1));
            return text[0] == '-' ? number.Negate() : number;
        }

        private Effect ParseDamage(Amount amount, string to)
        {
            to = to.Trim();
            var target = _scope.Targets.Count;
            switch (to.ToLowerInvariant())
            {
                case "any target":
                    return Aim(TargetSpec.AnyTarget);
                case "target player or planeswalker":
                    return Aim(new TargetSpec(to, new CardFilter(to, "Planeswalker")) { Players = Side.Any });
                case "target opponent or planeswalker":
                    return Aim(new TargetSpec(to, new CardFilter(to, "Planeswalker")) { Players = Side.Opponent });
                case "you": return new DealDamage(amount, null, PlayerSet.You);
                case "each creature and each player": return new DealDamage(amount, CardSet.All(CardFilter.Creature), PlayerSet.Everyone);
            }
            var players = ParsePlayers(to);
            if (players != null) return new DealDamage(amount, null, players);
            var cards = ParseCards(to);
            return cards == null ? null : new DealDamage(amount, cards);

            Effect Aim(TargetSpec spec)
            {
                _scope.Targets.Add(spec);
                return new DealDamage(amount, target);
            }
        }
    }
}

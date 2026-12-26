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

            /// <returns>Null when the text means something else, or a part of it is not understood. Then nothing of the attempt is left.</returns>
            public Effect Apply(OracleParser parser, string text)
            {
                // Nearly all rules fail here, before anything has to be written down for them.
                var match = _pattern.Match(text);
                return match.Success ? Build(parser, match) : null;
            }

            private Effect Build(OracleParser parser, Match match) => parser.Try(() => _build(parser, match));
        }

        // ---------------------------------------------------------------- Several sentences

        /// <summary>Wordings that reach over several sentences. They are tried at the beginning of the text.</summary>
        private static readonly Rule[] Passages =
        {
            // All that may happen to the card is one question, so this comes before single sentences.
            new Rule(@"(?<how>Reveal|Look at|You may look at) the top card of your library\. (?<cases>If it's .+)", (p, m) => p.ParseSortTopCard(m)),
            new Rule(@"Choose a creature type(?: other than (?<except>[A-Z][a-z]+))?\.(?<rest> .+)", (p, m) =>
            {
                p._scope.ChoosesType = true;
                return p.Then(m, new ChooseCreatureType { Except = m.Groups["except"].Success ? m.Groups["except"].Value : null });
            }),
            new Rule($@"You may (?<cost>(?:(?:pay|sacrifice|discard) |{TakesCounter})[^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) => p.Then(m, p.Paid(PlayerSet.You, m))),
            new Rule($@"You may (?!pay |sacrifice |discard |{TakesCounter})(?<first>[^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var have = Regex.Match(m.Groups["first"].Value, "^have (?<who>that player|target opponent|target player|each opponent) lose (?<rest>.+)$", Options);
                var question = p.AskWhether(PlayerSet.You, m.Groups["first"].Value);
                var first = p.ParseSentence(have.Success ? $"{have.Groups["who"].Value} loses {have.Groups["rest"].Value}" : m.Groups["first"].Value);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new OptionalMay(question, new IfYouDo(first, then)));
            }),
            new Rule(@"(?<who>that player|its controller) may pay (?<cost>[^.]+)\. If (?:the player|that player|they) (?:doesn't|don't), (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = p.ParseCost("pay " + m.Groups["cost"].Value);
                var then = who == null || cost == null || cost.HasX ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new UnlessPays(who, cost, then));
            }),
            new Rule(@"(?<first>[^.]+)\. If (?<condition>[^.,]+), (?:instead (?<then>[^.]+)|(?<then>[^.]+) instead)\.(?<rest>.*)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["condition"].Value);
                var (it, that) = (p._scope.It, p._scope.That);
                var first = condition == null ? null : p.ParseSentence(m.Groups["first"].Value);
                var targets = p._scope.Targets.Count;
                // When the second half happens, the token of the first one was never created, so "it" is not that token.
                if (it != null && m.Groups["first"].Value.StartsWith("create ", StringComparison.OrdinalIgnoreCase)) (p._scope.It, p._scope.That) = (it, that);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                // A second set of targets would have to be chosen before anyone knows which half happens.
                return then == null || p._scope.Targets.Count != targets ? null : p.Then(m, Instead(condition, then, first));
            }),
            new Rule(@"(?<first>[^.]+)\. (?<then>[^.]+) instead if (?<condition>[^.,]+)\.(?<rest>.*)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["condition"].Value);
                var first = condition == null ? null : p.ParseSentence(m.Groups["first"].Value);
                var targets = p._scope.Targets.Count;
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count != targets ? null : p.Then(m, Instead(condition, then, first));
            }),
            new Rule(@"(?<first>[^.]+)\. If (?<condition>[^.,]+), (?<then>[^.]+)\. Otherwise, (?<else>[^.]+)\.(?<rest>.*)", (p, m) => p.Then(m, p.ParseEither(m))),
            new Rule(@"If (?<condition>[^.,]+), (?<then>[^.]+)\. Otherwise, (?<else>[^.]+)\.(?<rest>.*)", (p, m) => p.Then(m, p.ParseEither(m))),
            new Rule(@"(?<then>[^.]+) if (?<condition>[^.,]+)\. Otherwise, (?<else>[^.]+)\.(?<rest>.*)", (p, m) => p.Then(m, p.ParseEither(m))),
            new Rule(@"At the beginning of your next upkeep, pay (?<cost>MANA)\. If you don't, you lose the game\.", (p, m) =>
                new SetUpTrigger(m.Value, new TriggerCondition(TriggerType.BeginningOfUpkeep) { Player = Side.You },
                    new UnlessPays(PlayerSet.You, p.ParseCost("pay " + m.Groups["cost"].Value), new EndGame(PlayerSet.You, wins: false)))),
            new Rule(@"(?:Until end of turn, whenever|Whenever) (?<cards>that creature|it) deals combat damage to a player(?: this (?:turn|(?<combat>combat)))?, (?<rest2>.+)", (p, m) => p.WatchFor(m, TriggerType.DealsCombatDamage, isRepeated: true)),
            new Rule(@"When (?<cards>that creature|it) dies(?<turn> this turn)?, (?<rest2>.+)", (p, m) => p.WatchFor(m, TriggerType.Dies, isRepeated: false)),
            new Rule(@"When (?<cards>that (?:creature|token|permanent)|it) leaves the battlefield(?<turn> this turn)?, (?<rest2>.+)", (p, m) => p.WatchFor(m, TriggerType.LeavesBattlefield, isRepeated: false)),
            new Rule(@"(?:Look at|Reveal) the top (?<count>#) cards of your library\. (?<may>You may )?(?:reveal |put )(?<what>[^.]+?) from among them (?:and put (?:it|that card|them|the revealed cards) )?(?<to>into your hand|onto the battlefield(?: tapped)?)\. (?:Then )?put the rest (?<rest1>on the bottom of your library in (?:any|a random) order|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, m.Groups["what"].Value)),
            new Rule(@"(?:Look at|Reveal) the top (?<count>#) cards of your library(?:\. Put|, then put) (?<what>one|two|three) of them (?<to>into your hand) and the (?:rest|others?) (?<rest1>on the bottom of your library(?: in (?:any|a random) order)?|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, m.Groups["what"].Value + " card")),
            new Rule(@"Reveal the top (?<count>#) cards of your library\. Put all (?<what>[^.]*?cards[^.]*?) revealed this way (?<to>into your hand) and the rest (?<rest1>on the bottom of your library in (?:any|a random) order|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, "any number of " + m.Groups["what"].Value, takesAll: true)),
            new Rule(@"Look at the top card of your library\. If it's an? (?<what>[^,.]+), you may reveal it and put it into your hand\.(?<rest>.*)", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                // "If you don't put the card into your hand" is about the card that was looked at.
                if (Regex.IsMatch(m.Groups["rest"].Value, "^ ?(?:If you don't|Otherwise)", Options)) p._scope.It = CardSet.Selected;
                return p.Then(m, new TakeTopCard(noun.Filter));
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

        /// <summary>"Draw a card. If you control a Wizard, draw two cards instead." What had to be paid for the first has to be paid for the second as well.</summary>
        private static Effect Instead(Condition condition, Effect then, Effect first) =>
            first is OptionalMay may && may.Cost != null && !(then is OptionalMay) ? may.With(condition, then) : (Effect)new Conditional(condition, then, first);

        /// <summary>"If it's a land, do this. Otherwise, do that." with an optional sentence in front.</summary>
        private Effect ParseEither(Match m)
        {
            var first = m.Groups["first"].Success ? ParseSentence(m.Groups["first"].Value) : new Nothing();
            var condition = first == null ? null : ParseCondition(m.Groups["condition"].Value);
            var targets = _scope.Targets.Count;
            var (it, that) = (_scope.It, _scope.That);
            var then = condition == null ? null : ParseSentence(m.Groups["then"].Value);
            (_scope.It, _scope.That) = (it, that);
            // "You lose life equal to its mana value if ... Otherwise, each opponent loses that much life": nothing has been lost then.
            var amount = Regex.Match(m.Groups["then"].Value, @"\blife equal to (?<n>[^.]+)$", Options);
            var last = m.Groups["else"].Value;
            if (amount.Success) last = Regex.Replace(last, @"\bthat much life$", amount.Value, Options);
            var otherwise = then == null ? null : ParseSentence(last);
            if (otherwise == null || _scope.Targets.Count != targets) return null;
            _scope.Mention(null);
            // "You may put it onto the battlefield if ... Otherwise, put it into your hand" is also for who does not want to or cannot.
            if (then is OptionalMay may && Regex.IsMatch(m.Groups["then"].Value, "^you may (?:put|return|exile|sacrifice|discard) ", Options)) then = new Script(c => PlainScripts.OrElse(c, may, otherwise));
            return new Sequence(first, new Conditional(condition, then, otherwise));
        }

        /// <summary>"When that creature dies this turn, ...", which is set up while the effect happens. Without "this turn" it waits as long as it takes.</summary>
        private Effect WatchFor(Match m, TriggerType type, bool isRepeated)
        {
            var cards = ParseCards(m.Groups["cards"].Value.ToLowerInvariant());
            if (cards == null) return null;
            var (before, targets) = (_scope, _scope.Targets.Count);
            _scope = before.Copy();
            _scope.Mention(CardSet.TriggerCard);
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            _scope.ThatMuch = type == TriggerType.Dies ? null : Amount.FromTrigger;
            var effect = ParseEffect(m.Groups["rest2"].Value);
            var isUsable = effect != null && _scope.Targets.Count == targets;
            _scope = before;
            return !isUsable ? null : new SetUpTrigger(m.Value, new TriggerCondition(type) { OnlyToPlayers = type == TriggerType.DealsCombatDamage }, effect)
            {
                Cards = cards, IsRepeated = isRepeated, IsOnlyThisTurn = type == TriggerType.DealsCombatDamage || m.Groups["turn"].Success, IsOnlyThisCombat = m.Groups["combat"].Success
            };
        }

        private Effect Paid(PlayerSet who, Match m)
        {
            var cost = ParseCost(m.Groups["cost"].Value);
            // An X that is chosen while paying is a question of its own. See PayAnyX.
            if (cost?.HasX == true) return null;
            var question = AskWhether(who, m.Groups["cost"].Value);
            // "That creature" is now the one that was sacrificed.
            if (cost?.Sacrifice != null) _scope.Mention(cost.SacrificeCount == 1 ? _scope.Sacrificed = CardSet.Sacrificed : null);
            else if (cost?.Discard != null) _scope.Mention(null);
            var then = cost == null ? null : ParseSentence(m.Groups["then"].Value);
            return then == null ? null : new OptionalMay(question, then) { Who = who, Cost = cost };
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
                IsRevealed = m.Value.StartsWith("Reveal", StringComparison.OrdinalIgnoreCase),
                Destination = m.Groups["to"].Value.Contains("hand") ? ZoneType.Hand : ZoneType.Battlefield,
                IsTapped = m.Groups["to"].Value.EndsWith("tapped", StringComparison.Ordinal),
                Rest = m.Groups["rest1"].Value.Contains("graveyard") ? ZoneType.Graveyard : ZoneType.Library,
                IsRandom = m.Groups["rest1"].Value.Contains("random")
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
            if (SingleTexts.TryGetValue(text, out var single) && Try(() => single(this)) is Effect whole) return whole;
            if (ParsePassage(text) is Effect passage) return passage;
            var sentences = SplitSentences(text).ToList();
            return sentences.Count == 0 ? null : ParseSteps(sentences, 0);
        }

        /// <summary>"Remove a counter from a creature you control", which only works when there is one, so it is like a cost.</summary>
        private const string TakesCounter = "remove an? (?:[a-z0-9/+-]+ )?counter from an? (?=[^.]+ you control\\b)";

        private static readonly Regex Enters = new Regex("\\b(?:return|put) .+ (?:to|onto) the battlefield\\b", Options);

        /// <summary>What "becomes" something or "gains" something does so only after it has entered (611.2e).</summary>
        private static readonly Regex IsSo = new Regex("^(?:If X is [^,]+, )?(?:(?:It|They) (?:is|are|has|have)|It's|They're|(?:That|This|Those) [a-z]+ (?:is|are|has|have)) (?!goaded)", Options);

        /// <summary>"If it's a land card, create a Treasure token. If it's a nonland card, ...": both ask about the same card, and the token is none.</summary>
        private static readonly Regex IfItIsCard = new Regex(@"^If it's an? [^,.]*\bcard\b[^,.]*, ", Options);

        /// <summary>
        /// "Each of them enters with an additional -1/-1 counter on it." The sentence before it puts them onto the battlefield, but they have the counter from
        /// the start (122.6a).
        /// </summary>
        private static readonly Regex EntersWithCounters = new Regex($@"^(?:If (?:it enters as an? (?<kind>[a-z]+)|an? (?<kind>[a-z ]+?) enters this way|(?:that card|it) has mana value (?<most>\d+) or less), )?" +
            $@"(?:it|they|the token|each of them) enters? with (?<n>an|X|{Number}) (?:additional )?(?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|them)(?: if it's an? (?<kind>[a-z]+))?(?:, where X is (?<x>[^.]+))?\.$", Options);

        private static readonly Regex Creates = new Regex("\\bcreates? .+ tokens?\\b", Options);

        /// <summary>One sentence after the other. When that does not work, the rest may be a passage of its own.</summary>
        private static readonly Regex MayPutCounter = new Regex(@"^You may put [^.]+? counters? on ", Options);

        private Effect ParseSteps(IReadOnlyList<string> sentences, int start) => Try(() =>
        {
            var (it, that) = (_scope.It, _scope.That);
            // "You may put a +1/+1 counter on ~. If you don't, ...": what became of the cards that were exiled before does not tell whether you did.
            if (_scope.HasPile && start > 0 && start + 1 < sentences.Count && MayPutCounter.IsMatch(sentences[start]) && sentences[start + 1].StartsWith("If you don't, ", StringComparison.OrdinalIgnoreCase)) return null;
            var step = ParseSentence(sentences[start]);
            var (last, enters) = (start, Enters.IsMatch(sentences[start]));
            if (step != null && start + 1 < sentences.Count && (enters || Creates.IsMatch(sentences[start])) && ParseEnteringCounters(step, sentences[start + 1]) is Effect grown) (step, last) = (grown, start + 1);
            if (step == null || last == sentences.Count - 1) return step;
            var isAboutTheSame = IfItIsCard.IsMatch(sentences[last]) && IfItIsCard.IsMatch(sentences[last + 1]);
            if (isAboutTheSame) (_scope.It, _scope.That) = (it, that);
            var rest = ParseSteps(sentences, last + 1);
            if (rest == null) return null;
            if (isAboutTheSame) return new AboutTheSame(step, rest);
            if (!enters || !IsSo.IsMatch(sentences[last + 1])) return new Sequence(step, rest) { IsBySentence = true };
            if (last + 1 == sentences.Count - 1) return EnterAs.Create(step, rest);
            return rest is Sequence both && both.IsBySentence ? new Sequence(EnterAs.Create(step, both.Steps[0]), both.Steps[1]) { IsBySentence = true } : new Sequence(step, rest);
        }) ?? (start == 0 ? null : ParsePassage(string.Join(" ", sentences.Skip(start))));

        private Effect ParseEnteringCounters(Effect enter, string sentence)
        {
            var match = EntersWithCounters.Match(sentence);
            if (!match.Success) return null;
            // They are counted before the token is there, so "other creatures" than the token are all.
            var count = match.Groups["x"].Success ? ParseExpression(Regex.Replace(match.Groups["x"].Value, "^the number of other ", "the number of ", Options)) : match.Groups["n"].Value == "an" ? 1 : ParseNumber(match.Groups["n"].Value);
            var filter = match.Groups["kind"].Success ? ParsePermanents(match.Groups["kind"].Value) : null;
            if (count == null || (match.Groups["kind"].Success && filter == null)) return null;
            if (match.Groups["most"].Success) filter = new CardFilter($"card with mana value {match.Groups["most"].Value} or less") { Where = (card, _) => card.ManaValue <= int.Parse(match.Groups["most"].Value) };
            return EnterWith.Create(enter, match.Groups["type"].Value.ToLowerInvariant(), count, filter);
        }

        private Effect ParsePassage(string text)
        {
            foreach (var passage in (_isLast ? NewSetPassages.Concat(MoreNewSetPassages) : Array.Empty<Rule>()).Concat(Passages).Concat(ThisWayPassages).Concat(SmallPassages).Concat(StaplePassages).Concat(TailPassages).Concat(TailWordingPassages).Concat(LatePassages).Concat(LateMechanicPassages).Concat(AfterThatPassages).Concat(RarePassages).Concat(MorePassages).Concat(PopularPassages).Concat(InteractionPassages).Concat(EnchantedPlayerPassages).Concat(PlaytestPassages).Concat(FamilyPassages).Concat(HandPassages).Concat(PilePassages).Concat(LibraryPassages).Concat(OtherPassages).Concat(SumPassages).Concat(WiderPassages).Concat(NearPassages).Concat(PlainPassages).Concat(PlainFamilyPassages).Concat(BroadPassages).Concat(RemainingPassages).Concat(ScenePassages).Concat(SharedPassages).Concat(GapPassages).Concat(MiddlePassages).Concat(LastPassages).Concat(LastWordPassages).Concat(LastTextPassages).Concat(LateMiddlePassages).Concat(_isSeldom ? MoreMiddlePassages.Concat(LastMiddlePassages).Concat(RareRulePassages).Concat(RareKeywordPassages).Concat(GivenKeywordPassages).Concat(LastMiddleCastingPassages).Concat(LastMiddleStackPassages).Concat(LastMiddleSinglePassages).Concat(SeldomPassages).Concat(SeldomStories).Concat(SeldomDeedPassages).Concat(SeldomTwistPassages).Concat(SeldomStepPassages).Concat(SeldomLinePassages).Concat(SeldomOfferPassages).Concat(SeldomRestPassages).Concat(SeldomEndPassages).Concat(OwnPassages).Concat(OddPassages).Concat(ExtractionPassages).Concat(AbilityWordPassages).Concat(AssimilationPassages).Concat(BandPassages) : Array.Empty<Rule>()))
            {
                if (passage.Apply(this, text) is Effect effect) return effect;
            }
            return null;
        }

        private static IEnumerable<string> SplitSentences(string text) =>
            Regex.Split(text, @"(?<=\.""?) (?=(?:[^""]*""[^""]*"")*[^""]*$)").Select(s => s.Trim()).Where(s => s.Length > 0);

        /// <summary>Adds a sentence about "that turn" to the extra turn before it. It does nothing by itself. Null without an extra turn.</summary>
        private Effect SayAboutTurn(string sentence, Action<EffectContext, ExtraTurn> asItBegins)
        {
            if (_scope.ExtraTurn == null) return null;
            _scope.ExtraTurn.AsItBegins[sentence] = asItBegins;
            return new Sequence();
        }

        /// <summary>Undoes everything that a failed attempt has noted down.</summary>
        private Effect Try(Func<Effect> parse)
        {
            var before = _scope;
            _scope = before.Copy();
            var effect = parse();
            // A step that was not understood must never hide inside a whole that looks understood.
            if (effect is Sequence all && all.Steps.Contains(null)) effect = null;
            if (effect == null) _scope = before;
            return effect;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex Where = new Regex(@"^(?<rest>(?:[^""]|""[^""]*"")+?), where X is (?<what>[^,]+|[^,]+, rounded (?:up|down)|(?:twice )?the number of [^.""]+?,? (?:and|or|and/or) [^,]+)$", Options);
        private static readonly Regex UntilFirst = new Regex(@"^Until (?<when>end of turn|your next turn), (?<rest>.+)$", Options);

        private Effect ParseSentence(string sentence)
        {
            sentence = sentence.Trim().TrimEnd('.');
            // "~ deals damage equal to the number of +1/+1 counters on it to any target": nothing else was mentioned yet.
            if (_isSeldom && _scope.It == null && Regex.IsMatch(sentence, "^(?:you may have )?~ .*\\bcounters? on it\\b", Options)) _scope.It = _scope.This;
            if (Regex.IsMatch(sentence, "^(?:it|they|that creature|those creatures|an? [a-z]+ destroyed this way|[a-z]+ destroyed this way) can't be regenerated$", Options))
            {
                if (_scope.Destroyed == null) return null;
                _scope.Destroyed.CannotRegenerate = true;
                return new Sequence();
            }
            var until = UntilFirst.Match(sentence);
            var countedLast = until.Success ? Where.Match(until.Groups["rest"].Value) : Match.Empty;
            if (countedLast.Success)
            {
                sentence = $"{countedLast.Groups["rest"].Value} until {until.Groups["when"].Value.ToLowerInvariant()}, where X is {countedLast.Groups["what"].Value}";
            }
            else if (until.Success)
            {
                if (Regex.IsMatch(sentence, "^until your next turn, when(?:ever)? ", Options)) return Try(() => ParseOtherClause(sentence)) ?? ParseNewSetSentence(sentence);
                if (_isLast && Regex.IsMatch(sentence, "^until end of turn, when(?:ever)? ", Options) && ParseNewSetSentence(sentence) is Effect watch) return watch;
                var time = " until " + until.Groups["when"].Value.ToLowerInvariant();
                if (Try(() => ParseTemporaryRule(until.Groups["rest"].Value + time) ?? ParsePermission(sentence)) is Effect rule) return rule;
                // "Until your next turn, your life total can't change and you gain protection from everything."
                foreach (Match split in Regex.Matches(until.Groups["rest"].Value, ", and | and ", Options))
                {
                    var both = Try(() =>
                    {
                        var first = ParseClause(until.Groups["rest"].Value.Substring(0, split.Index) + time);
                        var second = first == null ? null : ParseClause(until.Groups["rest"].Value.Substring(split.Index + split.Length) + time);
                        return second == null ? null : new Sequence(first, second);
                    });
                    if (both != null) return both;
                }
                sentence = until.Groups["rest"].Value + time;
            }

            var where = Where.Match(sentence);
            if (!where.Success) return ParseClause(sentence);
            return Try(() =>
            {
                // "That creature's power" often means the target, so the main part is read first.
                Amount x = null;
                _scope.TargetsNeedX = false;
                _scope.X = new Amount("X, " + where.Groups["what"].Value, c => x.Evaluate(c));
                var (before, that) = (_scope.It, _scope.That);
                var effect = ParseClause(where.Groups["rest"].Value);
                if (effect == null || !_scope.UsesX) return null;
                var (after, those) = (_scope.It, _scope.That);
                if (Regex.IsMatch(where.Groups["rest"].Value, "^(?:(?:you )?create |(?:look at|reveal|exile) the top X cards of your library$|earthbend X$|return ~ to the battlefield with X )", Options)) (_scope.It, _scope.That) = (before, that);
                // "Target creature gets +X/+0, where X is that card's mana value": a permanent would not be called a card.
                if (before != null && where.Groups["what"].Value.StartsWith("that card's ", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(where.Groups["rest"].Value, @"\b(?:gets?|gain|gains) [+-]|\bcounters? on\b", Options)) (_scope.It, _scope.That) = (before, that);
                // "Its power" after another creature was mentioned could be about either. A new token has none before X is known.
                if (before != null && _scope.It != before && where.Groups["what"].Value.StartsWith("its ", StringComparison.OrdinalIgnoreCase)) return null;
                if (_scope.TargetsNeedX && !IsKnownBeforeTargets(where.Groups["what"].Value)) return null;
                var named = _scope.Those;
                x = ParseExpression(where.Groups["what"].Value);
                // "Return ~ to the battlefield with X +1/+1 counters on it and draw X cards": both are about ~ as it was before. What is drawn first can change the second X.
                if (Regex.IsMatch(where.Groups["rest"].Value, "^(?:return ~ to the battlefield with X |draw X cards, then you may put up to X )", Options)) x = x?.Once();
                // "Look at the top X cards, where X is the number of lands you control": "those cards" are not the lands.
                (_scope.It, _scope.That, _scope.Those) = (after, those, named);
                return x == null ? null : effect;
            });
        }

        /// <summary>
        /// Targets are chosen before anything happens, so their number and limit cannot depend on what the effect itself does.
        /// </summary>
        private bool IsKnownBeforeTargets(string what) => IsAboutEvent(what) || (_isSeldom && KnownFromEvent.IsMatch(what)) ||
            (!_isSpell && what.Equals("the number of nonland cards milled this way", StringComparison.OrdinalIgnoreCase)) ||
            Regex.IsMatch(what, "^(?:twice |half |one plus |\\w+ plus )?(?:the number of |your |~'s |the greatest |the amount of (?:life|mana) |the highest |the total )", Options) &&
            !Regex.IsMatch(what, @"this way|sacrificed|discarded|\b(?:that|those|its|it|them|target)\b", Options);

        private static readonly Regex Condition1 = new Regex(@"^(?:then )?if (?<condition>[^,]+), (?<rest>.+)$", Options);
        private static readonly Regex DependsOnFirst = new Regex(@"^(?:then )?(?:if [^,]+, |(?:you|that player|they|its controller|each [a-z]+|target [a-z]+) may ).+$", Options);
        private static readonly Regex AsksAboutTarget = new Regex("^(?<rest>(?:(?! if ).)*\\btarget\\b(?:(?! if ).)*) if (?<condition>(?:it|its|it's) [^,]+)$", Options);

        private static readonly Regex Condition2 = new Regex(@"^(?<rest>.+) if (?<condition>[^,]+)$", Options);
        private static readonly Regex Unless = new Regex(@"^(?<rest>(?!.*, then ).+) unless (?<who>its controller|that creature's controller|that player|target opponent|they|you) pays? (?<cost>[^,]+)$", Options);
        private static readonly Regex UnlessOther = new Regex(@"^(?<rest>.+) unless you (?<cost>(?:sacrifice|discard|return|exile|tap) [^,]+)$", Options);
        private static readonly Regex ForEach = new Regex(@"^(?:for each (?<noun>[^,]+), (?<rest>.+)|(?<rest>.+) for each (?<noun>[^,]+?)(?<tail> until end of turn)?)$", Options);
        private static readonly Regex May = new Regex(@"^(?<who>.+?) may (?<rest>.+)$", Options);
        private static readonly Regex Subject = new Regex(@"^(?<who>you and target opponent|you and that player|you|target player|target opponent|each player|each opponent|each other player|that player|they|its controller|its owner|" +
            @"that (?:creature|permanent|spell|land|source)'s controller|that (?:creature|card|permanent)'s owner|the exiled card's owner|each other opponent|the attacking player|that attacking player|defending player|the player|that opponent|enchanted player|each of its controller's opponents|the (?:other )?chosen player) (?<rest>[a-z]+(?: .+)?)$", Options);

        /// <summary>
        /// How many parts of the current line have been tried. A long list of conditions can be taken apart in millions of ways, which
        /// would keep a deck from loading. No line that is understood needs more than a small part of the maximum.
        /// </summary>
        private int _clauses;
        private const int MaximumClauses = 1000;

        /// <summary>A sentence or a part of one. Longer ones are taken apart until every part is known.</summary>
        private Effect ParseClause(string text) => AfterChoices(ParseWithoutChoices(text), text);

        private Effect ParseWithoutChoices(string text)
        {
            if (++_clauses > MaximumClauses) return null;
            text = Regex.Replace(text.Trim(), "^(?:then|also) ", "", Options);
            text = Regex.Replace(text, "^(it|that creature|they|those creatures) also (gets?|gains?|has|have) ", "$1 $2 ", Options);
            text = Regex.Replace(text, "^draw another card\\b", "draw a card", Options);

            if (ParseLater(text) is Effect later) return later;
            if (Try(() => ParseForEachOpponentUnless(text) ?? ParseVote(text)) is Effect together) return together;
            if (text.IndexOf("your choice of ", StringComparison.OrdinalIgnoreCase) >= 0 && ParseYourChoice(text) is Effect chosen) return chosen;
            if (Try(() => ParsePreventedThisWay(text) ?? ParseSureDamage(text) ?? ParseTemporaryRule(text) ?? ParsePermission(text) ?? ParseFreeCast(text) ?? Apply(StackRules, text)) is Effect rule) return rule;

            // "Draw a card, then sacrifice ~ unless you pay {2}": only the last part depends on it.
            var match = Unless.Match(text);
            if (match.Success && !Regex.IsMatch(match.Groups["rest"].Value, ", then [^\"]*$", Options) && Try(() =>
            {
                var rest = ParseClause(match.Groups["rest"].Value);
                var who = rest == null ? null : ParsePlayers(match.Groups["who"].Value);
                if (who != null && match.Groups["cost"].Value == "{X}")
                {
                    var x = _scope.X ?? Amount.X;
                    _scope.UsesX = true;
                    return new UnlessPays(who, c => Cost.OfMana("{" + Math.Max(0, x.Evaluate(c)) + "}"), rest);
                }
                var cost = who == null ? null : ParseCost("pay " + match.Groups["cost"].Value);
                return cost == null || cost.HasX ? null : new UnlessPays(who, cost, rest);
            }) is Effect unless) return unless;

            // "Sacrifice ~ unless you sacrifice a land"
            match = UnlessOther.Match(text);
            if (match.Success && Try(() =>
            {
                var rest = ParseClause(match.Groups["rest"].Value);
                var cost = rest == null ? null : ParseCost(match.Groups["cost"].Value);
                return cost == null ? null : new UnlessPays(PlayerSet.You, cost, rest);
            }) is Effect other) return other;

            if (Try(() => ParseMoreClause(text)) is Effect more) return more;

            if (Regex.IsMatch(text, "^you may play the exiled card without paying its mana cost$", Options))
                return _isSpell ? null : new CastNow(CardSet.ExiledWithSource) { IncludesLands = true };

            // "You may play the exiled card without paying its mana cost if you attacked with three or more creatures this turn"
            match = Condition2.Match(text);
            if (match.Success && Regex.IsMatch(match.Groups["rest"].Value, "^you may (?:play|cast) ", Options) && Try(() =>
            {
                var condition = ParseCondition(match.Groups["condition"].Value);
                var rest = condition == null ? null : ParseClause(match.Groups["rest"].Value);
                return rest == null ? null : new Conditional(condition, rest);
            }) is Effect mayIf) return mayIf;

            match = May.Match(text);
            if (match.Success && Try(() => ParseMay(match)) is Effect may) return may;

            if (Try(() => ParseSimple(text)) is Effect simple) return simple;

            match = Condition1.Match(text);
            if (!match.Success) match = Condition2.Match(text);
            // "Destroy target creature if its power is ..." asks about the target, which has to be read first.
            var aboutTarget = AsksAboutTarget.Match(text);
            if (match.Success && !aboutTarget.Success && Try(() =>
            {
                var condition = ParseCondition(match.Groups["condition"].Value);
                var targets = _scope.Targets.Count;
                var rest = condition == null ? null : ParseClause(match.Groups["rest"].Value);
                if (rest == null) return null;
                foreach (var target in _scope.Targets.Skip(targets).Where(_ => condition.IsAboutPayment)) target.OnlyIf = condition;
                return new Conditional(condition, rest);
            }) is Effect conditional) return conditional;
            // "Counter target spell if it's blue": the condition is about what comes before it.
            match = aboutTarget.Success ? aboutTarget : Condition2.Match(text);
            if (match.Success && match.Groups["condition"].Value.StartsWith("it", StringComparison.OrdinalIgnoreCase) && Try(() =>
            {
                _scope.Mention(null);
                var targets = _scope.Targets.Count;
                var rest = ParseClause(match.Groups["rest"].Value);
                // The target itself, and not what was returned or created, because the question comes first.
                if (aboutTarget.Success && _scope.Targets.Count == targets + 1) _scope.Mention(CardSet.Target(targets));
                var condition = rest == null || _scope.It == null ? null : ParseCondition(match.Groups["condition"].Value);
                return condition == null ? null : new Conditional(condition, rest);
            }) is Effect about) return about;

            match = ForEach.Match(text);
            if (match.Success && _scope.Factor == null && Try(() =>
            {
                // What is counted comes last in the sentence. "It" and "them" before that are something else, and only the next sentence can be about what was counted.
                var before = (_scope.It, _scope.That, _scope.Those);
                _scope.Factor = ParseCount(match.Groups["noun"].Value);
                var counted = (_scope.It, _scope.That, _scope.Those);
                (_scope.It, _scope.That, _scope.Those) = before;
                if (match.Groups["noun"].Value.StartsWith("other ", StringComparison.OrdinalIgnoreCase)) _scope.Factor = _scope.Factor?.OtherThanReceiver();
                var rest = _scope.Factor == null ? null : ParseSimple(match.Groups["rest"].Value + match.Groups["tail"].Value);
                if ((_scope.It, _scope.That, _scope.Those) == before) (_scope.It, _scope.That, _scope.Those) = counted;
                var isUsed = _scope.UsesFactor;
                _scope.Factor = null;
                _scope.UsesFactor = false;
                return isUsed ? rest : null;
            }) is Effect forEach) return forEach;

            if (Try(() => ParseFamilyClause(text)) is Effect family) return family;

            // "Draw two cards, then discard a card" and "you gain 2 life and draw a card".
            // What follows "if ..., " or "you may ..." all depends on it, so such a text is never cut into a part with and a part without that.
            foreach (Match split in Regex.Matches(DependsOnFirst.IsMatch(text) ? "" : text, @", then |, and | and |, ", Options))
            {
                if (text.Take(split.Index).Count(c => c == '"') % 2 != 0) continue; // Inside of a quoted ability.
                var both = Try(() =>
                {
                    var first = ParseClause(text.Substring(0, split.Index));
                    var second = first == null ? null : ParseClause(text.Substring(split.Index + split.Length));
                    if (first is CreateToken one && second is CreateToken more && !split.Value.Contains("then")) return one.And(more);
                    return second == null ? null : new Sequence(first, second);
                });
                if (both != null) return both;
            }
            return ParseSameMeaning(text);
        }

        /// <summary>"Each player may discard their hand and draw seven cards": whoever does it does all of it.</summary>
        private Effect ParseParts(PlayerSet actor, string text)
        {
            var parts = Regex.Split(text, ", then |, and | and |, ", Options);
            if (parts.Length < 2 || text.Contains('"')) return null;
            var steps = parts.Select(part => ParsePredicate(actor, part)).TakeWhile(step => step != null).ToArray();
            return steps.Length < parts.Length ? null : new Sequence(steps);
        }

        private static readonly Regex OneFromAmong = new Regex(@"^put an? (?<what>(?:(?!\band\b)[^.])+? from among .+)$", Options);

        private Effect ParseMay(Match match)
        {
            var who = match.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase) ? PlayerSet.You : ParsePlayers(match.Groups["who"].Value);
            if (who == null) return null;
            var rest = match.Groups["rest"].Value;
            var isYou = who.Text == PlayerSet.You.Text;
            // The player who may do it is also the one who does it. With "each player may", everyone decides separately.
            var actor = isYou ? who : PlayerSet.Deciding;
            _scope.Subject = actor;
            _scope.EachActed = !isYou;
            var question = AskWhether(who, rest);
            // "You may have that player lose 2 life"
            var have = Regex.Match(rest, "^have (?<other>(?:that player|target opponent|target player|each opponent|it|~) (?<verb>[a-z]+) .+)$", Options);
            if (isYou && Regex.IsMatch(rest, "^have that player shuffle$", Options)) return _scope.ThatPlayer == null ? null : new OptionalMay(question, new ShuffleLibrary(_scope.ThatPlayer));
            if (isYou && have.Success)
            {
                var plural = have.Groups["verb"].Value == "lose" ? "loses" : have.Groups["verb"].Value + "s";
                var made = ParseClause(have.Groups["other"].Value.Replace(" " + have.Groups["verb"].Value + " ", " " + plural + " "));
                return made == null ? null : new OptionalMay(question, made) { Who = who };
            }
            // Whether a card is taken, and which one, is a single question.
            if (isYou && OneFromAmong.Match(rest) is var one && one.Success && ParseClause("put up to one " + one.Groups["what"].Value) is Effect take) return take;
            var effect = AfterChoices(ParsePredicate(actor, rest), rest) ?? (isYou ? ParseClause(rest) : ParseParts(actor, rest));
            if (isYou && effect is CopyOnStack copy) return MayCopy(copy);
            return effect == null ? null : new OptionalMay(question, effect) { Who = who };
        }

        private Effect ParseSimple(string text)
        {
            _scope.CanAsk = true;
            var effect = ParseSimpleParts(text);
            _scope.CanAsk = false;
            return AfterChoices(effect, text);
        }

        /// <summary>What was asked for by "a creature you control" is chosen first.</summary>
        private Effect AfterChoices(Effect effect, string text)
        {
            if (effect == null || _scope.Before.Count == 0) return effect;
            foreach (var choice in _scope.Before.OfType<ChooseCards>()) choice.Sentence ??= text;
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
                // "They gain haste" is about cards when no player was mentioned.
                if (players == null && subject.Groups["who"].Value.Equals("they", StringComparison.OrdinalIgnoreCase)) return Apply(CardRules, text);
                if (players == null) return null;
                _scope.Subject = players;
                var does = ToBaseVerb(subject.Groups["rest"].Value) ?? subject.Groups["rest"].Value;
                // "... and you untap all lands you control"
                if (players.Text != PlayerSet.You.Text && Regex.IsMatch(does, "^(?:discard|sacrifice) ", Options)) _scope.EachActed = true;
                return ParsePredicate(players, does) ?? (players.Text == PlayerSet.You.Text ? Apply(CardRules, does) : null);
            }
            var predicate = ToBaseVerb(text);
            if (predicate != null) return ParsePredicate(_scope.Subject, predicate);
            return ParsePredicate(PlayerSet.You, text) ?? Apply(CardRules, text) ?? Apply(RareCardRules, text) ?? Apply(MoreCardRules, text) ?? Apply(PopularCardRules, text) ?? Apply(InteractionCardRules, text) ?? Apply(DesignationRules, text) ?? Apply(TurningRules, text) ?? Apply(PlaytestCardRules, text);
        }

        private Effect ParsePredicate(PlayerSet who, string text)
        {
            var before = _who;
            _who = who;
            var effect = Apply(PlayerRules, text) ?? Apply(RarePlayerRules, text) ?? Apply(MorePlayerRules, text) ?? Apply(MechanicPlayerRules, text) ?? Apply(PopularPlayerRules, text) ?? Apply(InteractionPlayerRules, text) ?? Apply(FaceDownRules, text) ?? Apply(DungeonPlayerRules, text) ?? Apply(GraveyardPlayerRules, text) ?? Apply(PileRules, text) ?? Apply(WiderPlayerRules, text) ?? Apply(NearPlayerRules, text) ?? Apply(SentencePlayerRules, text) ??
                (_isLast ? Apply(NewSetPlayerRules, text) : null);
            _who = before;
            return effect;
        }

        /// <summary>The player that the current rule in PlayerRules is about.</summary>
        private PlayerSet _who = PlayerSet.You;

        private Effect Apply(Rule[] rules, string text)
        {
            foreach (var rule in rules)
            {
                if (rule.Apply(this, text) is Effect effect) return effect;
            }
            return null;
        }

        /// <summary>"loses 2 life" to "lose 2 life", or null when it does not begin with such a verb.</summary>
        private static string ToBaseVerb(string text)
        {
            var match = Regex.Match(text, "^(?<verb>draw|lose|gain|discard|mill|sacrifice|create|shuffle|reveal|put|add|get|take|exile|return|manifest|cloak|surveil)s (?<rest>.+)$", Options);
            if (match.Success) return match.Groups["verb"].Value.ToLowerInvariant() + " " + match.Groups["rest"].Value;
            if (text.StartsWith("scries ", StringComparison.OrdinalIgnoreCase)) return "scry " + text.Substring(7);
            if (!text.StartsWith("searches ", StringComparison.OrdinalIgnoreCase)) return null;
            return "search " + Regex.Replace(Regex.Replace(text.Substring(9), "(, |then | and )(put|shuffle|reveal)s\\b", "$1$2", Options), "their library", "your library", Options);
        }

        // ---------------------------------------------------------------- What players do

        private static readonly Rule[] PlayerRules =
        {
            new Rule("draw (?<n>#)(?: additional)? cards?", (p, m) => p.With(m, n => new DrawCards(p._who, n))),
            new Rule("draw cards equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => new DrawCards(p._who, n))),
            new Rule("draw that many cards (?<how>plus|minus) one", (p, m) => p._scope.ThatMuch == null ? null
                : new DrawCards(p._who, p.OfEachPlayer(p._scope.ThatMuch).Plus(m.Groups["how"].Value == "plus" ? 1 : -1))),
            new Rule("discard(?:s)? all the cards in (?:your|their) hand", (p, m) => p.Remembering(new DiscardCards(p._who, null))),
            new Rule("each draw (?<n>#) cards?", (p, m) => p.With(m, n => new DrawCards(p._who, n))),
            new Rule("(?<what>lose|win) the game", (p, m) => new EndGame(p._who, m.Groups["what"].Value == "win")),
            new Rule("amass (?<type>[A-Z][a-z]+s) (?<n>#)", (p, m) =>
            {
                var type = Subtypes.Find(m.Groups["type"].Value);
                p._scope.Mention(CardSet.Selected);
                return !p.IsYou || type == null ? null : p.With(m, n => new Amass(type, n));
            }),
            new Rule("gain (?<n>#) life", (p, m) => p.With(m, n => new GainLife(p._who, n))),
            new Rule("gain life equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => new GainLife(p._who, n))),
            new Rule("lose (?<n>#) life", (p, m) => p.With(m, n => p.Remembering(new LoseLife(p._who, n)))),
            new Rule("lose life equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => p.Remembering(new LoseLife(p._who, n)))),
            new Rule("discard (?<n>#) cards?", (p, m) => p.With(m, n =>
            {
                var before = p._scope.ThatMuch;
                var effect = p.Remembering(new DiscardCards(p._who, n));
                // "Draw that many cards, then discard that many cards. You gain that much life": the same number, whatever happens.
                if (m.Groups["n"].Value.Equals("that many", StringComparison.OrdinalIgnoreCase) && before?.IsOfLastEffect == false) p._scope.ThatMuch = before;
                return effect;
            })),
            new Rule("discard (?:your|their) hand", (p, m) => p.Remembering(new DiscardCards(p._who, null))),
            new Rule("mill (?<n>#) cards?", (p, m) => { p._scope.HasMilled = true; return p.With(m, n => (p._scope.Milled = (new Mill(p._who, n), p._scope.It)).Mill); }),
            new Rule("put the top (?<n>#) cards of (?:your|their) library into (?:your|their) graveyard", (p, m) => p.With(m, n => new Mill(p._who, n))),
            new Rule("scry (?<n>#)", (p, m) => p.With(m, n => new Scry(n) { Who = p._who })),
            new Rule("surveil (?<n>#)", (p, m) => p.With(m, n => new Scry(n, isSurveil: true) { Who = p._who })),
            new Rule("investigate", (p, m) => p.IsYou ? new Sequence(new CreateToken(Tokens.FindArtifact("Clue"), 1), new Act(c => c.Game.Report(new TriggerEvent(TriggerType.Investigates) { PlayerId = c.ControllerId }))) : null),
            new Rule("shuffle|shuffle (?:your|their) library", (p, m) => new ShuffleLibrary(p._who)),
            new Rule("take an extra turn after this one", (p, m) => p._scope.ExtraTurn = new AddExtraTurn(p._who)),
            new Rule("at the beginning of that turn's end step, you lose the game", (p, m) => p.SayAboutTurn(m.Value, (c, _) =>
                new SetUpTrigger("You lose the game.", new TriggerCondition(TriggerType.EndStep), new EndGame(PlayerSet.You, wins: false)) { IsOnlyThisTurn = true }.Run(c).ToList())),
            new Rule("skip the untap step of that turn", (p, m) => p.SayAboutTurn(m.Value, (_, turn) => turn.SkipsUntapStep = true)),
            new Rule(@"during that turn, (?<rule>[^.""]+)", (p, m) =>
            {
                var rules = p._scope.ExtraTurn == null ? null : p.ParseStaticRules(m.Groups["rule"].Value);
                return rules == null || rules.Any(r => r.Rule == null) ? null : p.SayAboutTurn(m.Value, (c, _) => rules.ForEach(r => c.Game.AddRule(c.Source, c.ControllerId, r, Duration.EndOfTurn)));
            }),
            new Rule("sacrifice (?<n>#|another) (?<what>.+?)(?: of (?:their|your) choice)?", (p, m) =>
            {
                var isOther = m.Groups["n"].Value == "another";
                var filter = p.ParsePermanents((isOther ? "another " : "") + m.Groups["what"].Value);
                var count = isOther ? 1 : p.ParseNumber(m.Groups["n"].Value);
                // "That creature" is only clear when one player sacrifices one.
                p._scope.Mention(null);
                var isOne = isOther || Regex.IsMatch(m.Groups["n"].Value, "^(?:an?|one)$", Options);
                if (isOne && !p._who.Text.StartsWith("each ", StringComparison.Ordinal) && p._scope.Sacrificed == null) p._scope.Sacrificed = p._scope.Mention(CardSet.Sacrificed);
                return filter == null || count == null ? null : new Sacrifice(p._who, count, filter);
            }),
            new Rule("look at the top (?<n>#) cards of your library, then put them back in any order", (p, m) => p.IsYou ? p.With(m, n => new ArrangeTop(n)) : null),
            new Rule("proliferate", (p, m) => p.IsYou ? new Proliferate() : null),
            new Rule("populate", (p, m) => p.ParseTokenCopy("a token that's a copy of a creature token you control")),
            new Rule("create (?<what>.+)", (p, m) => p.ParseToken(m.Groups["what"].Value)),
            new Rule("search (?:your|their) library for (?<what>[^,]+|an? (?:[A-Z][a-z]+, )+or [A-Z][a-z]+ card), (?:(?:reveal|reveals) (?:it|that card|those cards|them), )?put (?:it|that card|them|those cards) (?<to>into (?:your|their) hand|onto the battlefield|into (?:your|their) graveyard)(?<tapped> tapped)?, then shuffle",
                (p, m) => p.ParseSearch(m)),
            new Rule("search (?:your|their) library for (?<what>[^,]+), (?:reveal (?:it|that card), )?then shuffle and put (?:it|that card|the card) on top(?: of (?:your|their) library)?", (p, m) => p.ParseSearch(m)),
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
            _scope.DiscardedBy = effect is DiscardCards ? _who : null;
            return effect;
        }

        /// <summary>
        /// "Each player discards all the cards in their hand, then draws that many cards" or "then creates that many tokens": every one of
        /// them gets as many as they discarded themselves, not as many as everybody did together.
        /// </summary>
        private Amount OfEachPlayer(Amount thatMany) => _scope.DiscardedBy != null && _scope.DiscardedBy.Text == _who.Text ? Amount.ThatManyOfPlayer : thatMany;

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
            return new SearchLibrary(filter, destinations)
            {
                Who = _who, IsTapped = m.Groups["tapped"].Success, IsUpTo = m.Groups["what"].Value.StartsWith("up to", StringComparison.OrdinalIgnoreCase)
            };
        }

        private static readonly Regex TokenText = new Regex($@"^(?<tapped>tapped )?(?<power>\d+|X)/(?<toughness>\d+|X) (?<colors>(?:white|blue|black|red|green|colorless)(?:(?:,| and|, and) (?:white|blue|black|red|green))*) " +
            @"(?<types>[A-Z][A-Za-z' \-]*?(?:artifact |enchantment )*)(?<creature>creature )tokens?(?: with (?<keywords>[^""]+))?$", RegexOptions.CultureInvariant);

        /// <summary>"A token that's a copy of target creature" and, after that, "five of those tokens".</summary>
        private Effect ParseTokenCopy(string text)
        {
            var more = Regex.Match(text, $"^(?<n>{Number}) of those tokens$", Options);
            if (more.Success)
            {
                var number = _scope.ThoseTokens == null ? null : ParseNumber(more.Groups["n"].Value);
                return number == null ? null : _scope.ThoseTokens(number);
            }
            var match = Regex.Match(text, $"^(?<n>{Number}) (?<tapped>tapped )?(?<attacking>(?:tapped )?and attacking )?tokens? (?:that's|that are)(?: (?<attacking>tapped and attacking) and)? (?:a copy|copies) of (?<cards>.+?)(?:, except (?<except>.+))?$", Options);
            if (!match.Success) return null;
            var count = ParseNumber(match.Groups["n"].Value);
            var changes = match.Groups["except"].Success ? ParseCopyChanges(match.Groups["except"].Value) : null;
            var cards = count == null || (match.Groups["except"].Success && changes == null) ? null : ParseCards(match.Groups["cards"].Value);
            if (cards == null) return null;
            var who = _who;
            var isAttacking = match.Groups["attacking"].Success;
            if (isAttacking && !IsYou) return null;
            var whom = _scope.AttacksWhom;
            Effect Attacking(Effect made) => isAttacking ? new Sequence(made, new JoinAttack(CardSet.Selected) { Whom = whom }) : made;
            _scope.ThoseTokens = n => Attacking(new CreateTokenCopy(cards, n, who, changes) { IsTapped = match.Groups["tapped"].Success || isAttacking });
            _scope.Mention(CardSet.Selected);
            if (cards.Text != CardSet.Selected.Text) _scope.Original = cards;
            return _scope.ThoseTokens(count);
        }

        private Effect ParseToken(string text)
        {
            if (ParseTokenCopy(text) is Effect copy) return copy;

            // "Create Voja, a legendary 2/2 green and white Wolf creature token."
            var title = Regex.Match(text, "^(?<name>[A-Z~][A-Za-z', \\-]*), a (?<rest>legendary [^\"]*?tokens?)(?<more> with .+)?$", RegexOptions.CultureInvariant);
            if (title.Success)
            {
                return ParseToken($"a {title.Groups["rest"].Value} named {title.Groups["name"].Value.Replace("~", _nameInTokens)}{title.Groups["more"].Value}");
            }

            // "A Food token or a Treasure token" and "a 3/3 token with deathtouch and a 3/3 token with lifelink"
            foreach (Match split in Regex.Matches(text, "(?:,? (?<how>or|and) |, )(?=an? |one |two |three |four |X |that many |\\d)", Options))
            {
                if (text.Take(split.Index).Count(c => c == '"') % 2 != 0) continue;
                var both = Try(() =>
                {
                    var (left, right) = (text.Substring(0, split.Index), text.Substring(split.Index + split.Length));
                    var first = ParseToken(left);
                    var second = first == null ? null : ParseToken(right);
                    if (!(second is CreateToken more)) return null;
                    if (split.Groups["how"].Value == "or") return new ModalChoice(PlayerSet.You, ("Create " + left, first), ("Create " + right, second));
                    if (first is CreateToken one) return one.And(more);
                    more.IsInAddition = true;
                    return new Sequence(first, second);
                });
                if (both != null) return both;
            }

            var counted = Regex.Match(text, "^a number of (?<what>.+?) equal to (?<n>.+)$", Options);
            var match = counted.Success ? counted : Regex.Match(text, $@"^(?<n>{Number}) (?<what>.+)$", Options);
            if (!match.Success) return null;
            var count = counted.Success ? ParseExpression(match.Groups["n"].Value) : ParseNumber(match.Groups["n"].Value);
            var attacks = Regex.Match(match.Groups["what"].Value, "^(?<what>.+?) (?:that's|that are) tapped and attacking$", Options);
            var what = attacks.Success ? attacks.Groups["what"].Value : match.Groups["what"].Value;
            var isTapped = attacks.Success;
            if (what.StartsWith("tapped and attacking ", StringComparison.OrdinalIgnoreCase))
            {
                what = what.Substring("tapped and attacking ".Length);
                isTapped = true;
            }
            else if (what.StartsWith("tapped ", StringComparison.OrdinalIgnoreCase))
            {
                what = what.Substring("tapped ".Length);
                isTapped = true;
            }
            var isAttacking = attacks.Success || match.Groups["what"].Value.StartsWith("tapped and attacking ", StringComparison.OrdinalIgnoreCase);
            var who = _who;
            var token = count == null || (isAttacking && !IsYou) ? null : ParseTokenDefinition(what);
            if (token == null) return null;
            _scope.Mention(CardSet.Selected);
            var whom = _scope.AttacksWhom;
            _scope.ThoseTokens = n => isAttacking
                ? new Sequence(new CreateToken(token, n, who) { IsTapped = isTapped }, new JoinAttack(CardSet.Selected) { Whom = whom })
                : (Effect)new CreateToken(token, n, who) { IsTapped = isTapped };
            return _scope.ThoseTokens(count);
        }

        /// <summary>What a token looks like: "Treasure token" or "1/1 red Goblin creature token with haste". Null if any part is unknown.</summary>
        private Func<EffectContext, CardDefinition> ParseTokenDefinition(string what)
        {
            var simple = Regex.Match(what, "^(?<name>[A-Z][a-z]+) tokens?$", RegexOptions.CultureInvariant);
            if (simple.Success)
            {
                var artifact = Tokens.FindArtifact(simple.Groups["name"].Value) ?? Tokens.FindNamedCard(simple.Groups["name"].Value);
                return artifact == null ? null : new Func<EffectContext, CardDefinition>(_ => artifact);
            }
            // "Create a Baneslayer Angel token": it is what that card is (111.11).
            if (Tokens.FindNamedCard(Regex.Replace(what, " tokens?$", "").Replace("~", _nameInTokens)) is CardDefinition known) return _ => known;

            // "With "{T}: Add {G}" and "{2}: Draw a card."": both are abilities of the token.
            what = Regex.Replace(what, "( with \"[^\"]+)\" and \"([^\"]+\")$", "$1\n$2", RegexOptions.CultureInvariant);
            // "Volo's Journal", which the ability of the token also calls by its name.
            var own = Regex.Match(what, "(?<= named )~'s [A-Z][A-Za-z' ]*?(?= with )", RegexOptions.CultureInvariant);
            if (own.Success) what = what.Replace(own.Value, _nameInTokens + own.Value.Substring(1));
            if (ParseOtherToken(what) is Func<EffectContext, CardDefinition> other) return other;
            var quoted = Regex.Match(what, "^(?<rest>[^\"]+?),? (?:with|and) \"(?<quote>[^\"]+)\"$", RegexOptions.CultureInvariant);
            if (quoted.Success) what = quoted.Groups["rest"].Value;
            what = Regex.Replace(what, "(?<= named [^\"]*)~'s", _nameInTokens + "'s");
            what = Regex.Replace(what, "(?<= named [^\"]*)~", _name);
            var named = Regex.Match(what, @"^(?<rest>.+?) named (?<name>[A-Z][A-Za-z', \-]*?)(?<with> with .+)?$", RegexOptions.CultureInvariant);
            if (named.Success) what = named.Groups["rest"].Value + named.Groups["with"].Value;
            var isLegendary = what.StartsWith("legendary ", StringComparison.Ordinal);
            if (isLegendary) what = what.Substring("legendary ".Length);

            var token = TokenText.Match(what);
            if (!token.Success) return null;
            // Abilities such as prowess are no plain keywords, but the token understands them itself. Behaves makes sure of that.
            var keywords = token.Groups["keywords"].Success ? ParseKeywords(token.Groups["keywords"].Value) ?? Regex.Split(token.Groups["keywords"].Value, ",? and |, ").ToArray() : new string[0];
            if (keywords == null) return null;
            var types = token.Groups["types"].Value.Trim().Split(' ');
            var subtypes = string.Join(" ", types.Where(t => t.Length > 0 && char.IsUpper(t[0])));
            var others = types.Where(t => t.Length > 0 && char.IsLower(t[0])).Select(Capitalize).ToList();
            if (isLegendary) others.Insert(0, "Legendary");
            if (subtypes.Length == 0 || subtypes.Split(' ').Any(t => ParseType(t) == null && t != "Lord" && t != "Time")) return null;
            var colors = Regex.Matches(token.Groups["colors"].Value, "white|blue|black|red|green", Options).Cast<Match>()
                .Select(c => "WUBRG"[(int)ParseColor(c.Value).Value].ToString()).ToArray();
            var text = string.Join("\n", new[] { string.Join(", ", keywords), quoted.Groups["quote"].Value }.Where(t => t.Length > 0));
            CardDefinition Create(int power, int toughness)
            {
                var definition = Tokens.Creature(subtypes, power, toughness, colors, text, others);
                if (named.Success) definition.Name = named.Groups["name"].Value;
                return definition;
            }

            if (token.Groups["power"].Value != "X" && token.Groups["toughness"].Value != "X")
            {
                var definition = Create(int.Parse(token.Groups["power"].Value), int.Parse(token.Groups["toughness"].Value));
                // A token whose own ability does nothing must not make the card that creates it look complete.
                return Behaves(definition) ? _ => definition : (Func<EffectContext, CardDefinition>)null;
            }
            var (x, y) = (ParseNumber(token.Groups["power"].Value), ParseNumber(token.Groups["toughness"].Value));
            if (x == null || y == null || !Behaves(Create(1, 1))) return null;
            return c => Create(Math.Max(0, x.Evaluate(c)), Math.Max(0, y.Evaluate(c)));

            bool Behaves(CardDefinition definition) => CardCharacteristics.Of(definition, 0).Behavior.UnimplementedLines.Count == 0;
        }

        // ---------------------------------------------------------------- What happens to cards

        private const string UntilEot = " until end of turn";

        private static readonly Rule[] CardRules =
        {
            new Rule("destroy (?<cards>.+)", (p, m) => p.On(m, c => p._scope.Destroyed = new DestroyPermanent(c))),
            new Rule("regenerate (?<cards>.+)", (p, m) => p.On(m, c => new Regenerate(c))),
            new Rule("goad (?<cards>.+)", (p, m) => p.On(m, c => new Goad(c))),
            new Rule("(?<cards>it|that creature|~|target (?:[a-z]+ )?creature(?: you control)?|target [a-z]+ you control) connives(?: (?<n>#))?", (p, m) => p.On(m, c => m.Groups["n"].Success ? p.With(m, n => new Connive(c, n)) : new Connive(c, 1))),
            new Rule("adapt (?<n>#)", (p, m) => p.With(m, n => new Conditional(new Condition("it has no +1/+1 counters", c => c.Source.TakeNote(AdaptsFreely) || c.Source.GetCounters(CounterType.PlusOnePlusOne) == 0), new AddCounters(p._scope.This, CounterType.PlusOnePlusOne, n)))),
            new Rule("discover (?<n>#)", (p, m) => p.With(m, n => new DigForSpell(n, isDiscover: true))),
            new Rule("if (?<cards>it|that creature|~) would leave the battlefield, exile it instead of putting it anywhere else", (p, m) => p.On(m, c => new ExileWhenLeaving(c))),
            new Rule("exile (?:target player's|(?<all>all)) graveyards?", (p, m) =>
            {
                var player = m.Groups["all"].Success ? PlayerSet.Everyone : p.AddPlayerTarget(TargetSpec.Player);
                return new ExilePermanent(new CardSet("the graveyard", c => player.Find(c).SelectMany(o => o.Graveyard)));
            }),
            new Rule("exile ~, then return (?:it|him|her|them) to the battlefield transformed under (?:(?<your>your)|(?:its|his|her|their) owner's) control", (p, m) =>
                new ExileAndReturnTransformed(p._scope.This) { UnderYourControl = m.Groups["your"].Success }),
            new Rule("exile ~", (p, m) =>
            {
                // It is a new object now, so "it" has to be what was really exiled.
                p._scope.It = CardSet.Selected;
                return new ExilePermanent(p._scope.This) { SelectsCards = true };
            }),
            new Rule("exile (?<cards>.+) until ~ leaves the battlefield", (p, m) => p._isSpell ? null : p.On(m, c => new ExilePermanent(c) { UntilSourceLeaves = true })),
            new Rule("exile (?<cards>.+)", (p, m) => p.On(m, c =>
            {
                if (!c.Text.StartsWith("all ", StringComparison.Ordinal)) return new ExilePermanent(c);
                // "Exile all creatures you control. Return those cards ...": what was exiled, and not what is there by then.
                p._scope.Mention(CardSet.Selected);
                return new ExilePermanent(c) { SelectsCards = true };
            })),
            new Rule("return (?<cards>.+) to (?:its owner's hand|their owner's hand|their owners' hands|your hand|its owner's hands)", (p, m) => p.On(m, c => new ReturnToHand(c))),
            new Rule("return (?<cards>.+) to the battlefield(?<tapped> tapped)?(?: under (?:(?<your>your)|its owner's|their owner's|their owners') control)?(?<tapped2> tapped)?", (p, m) => p.OntoBattlefield(m)),
            new Rule("put (?<cards>.+) onto the battlefield(?<tapped> tapped)?(?: under (?<your>your) control)?", (p, m) => p.OntoBattlefield(m)),
            new Rule("put (?<cards>.+) (?:on (?:the )?(?<side>top|bottom) of (?:its owner's|your|their owners') (?:library|libraries)(?: in any order)?|into (?:your|its owner's) (?<hand>hand))", (p, m) => p.On(m, c =>
                m.Groups["hand"].Success ? (Effect)new ReturnToHand(c) : new MoveToZone(c, ZoneType.Library) { ToLibraryBottom = m.Groups["side"].Value == "bottom" })),
            new Rule("shuffle (?<cards>.+) into (?:its owner's|your|their owners') (?:library|libraries)", (p, m) => p.On(m, c => new ShuffleIntoLibrary(c))),
            new Rule("counter (?<cards>target .*spell.*|that spell|it)", (p, m) => p.On(m, c => new CounterSpell(c))),
            new Rule("tap (?<cards>.+)", (p, m) => p.On(m, c => new TapPermanent(c))),
            new Rule("untap (?<cards>.+)", (p, m) => p.On(m, c => new UntapPermanent(c))),
            new Rule("transform (?<cards>~|it)|(?<cards>~|it) transforms", (p, m) => p.On(m, c => new Transform(c))),
            new Rule("sacrifice (?<cards>~|it|them|that token|those tokens|that creature|that permanent)", (p, m) => p.On(m, c => new Sacrifice(c))),
            new Rule("attach (?<what>~|it|the permanent named .+?) to (?<cards>.+)", (p, m) =>
            {
                // In "attach ~ to it", "it" is still what was mentioned before.
                var what = m.Groups["what"].Value == "~" ? p._scope.This : GiverByName.Match(m.Groups["what"].Value) is var giver && giver.Success ? ParseGiver(giver.Groups["name"].Value) : p.ParseCards("it");
                // "Return ~ to the battlefield, then attach it to that creature": what entered or attacked, and not the card that came back.
                if (p._scope.EventCard?.Text == CardSet.TriggerCard.Text && what?.Text == CardSet.Selected.Text && m.Groups["cards"].Value.Equals("that creature", StringComparison.OrdinalIgnoreCase))
                    return new AttachTo(what, CardSet.TriggerCard);
                // "Create a token. When you do, return target Equipment card to the battlefield, then attach it to that token."
                if (what?.Text == CardSet.Selected.Text && m.Groups["cards"].Value.Equals("that token", StringComparison.OrdinalIgnoreCase))
                    return new AttachTo(what, new CardSet("that token", c => c.Item.Memory?.FindTokens(c) ?? Enumerable.Empty<CardInstance>()));
                return what == null ? null : p.On(m, c => new AttachTo(what, c));
            }),
            new Rule("gain control of (?<cards>.+?)(?<eot> until end of turn)?", (p, m) =>
                p.On(m, c => new GainControl(c, m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent))),
            new Rule(@"put (?<n>#) (?<type>[+-][012]/[+-][012]|first strike|double strike|[a-z]+) counters? on (?<cards>.+)", (p, m) =>
                p.On(m, c => p.With(m, n => new AddCounters(c, m.Groups["type"].Value, n)))),
            new Rule(@"remove (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? from (?<cards>.+)", (p, m) =>
                p.On(m, c => p.With(m, n => new RemoveCounters(c, m.Groups["type"].Value, n)))),

            // Damage. The source is the card itself unless a creature is named.
            new Rule("(?<from>~|it) deals (?<n>#) damage to (?<to>.+)", (p, m) => p.FromSource(m, () => p.With(m, n => p.ParseDamage(n, m.Groups["to"].Value)))),
            // "Its" is about this creature here, and not about the spell in "whenever an opponent casts a spell".
            new Rule("~ deals damage equal to its (?<stat>power|toughness) to (?<to>.+)", (p, m) =>
                p.ParseDamage(m.Groups["stat"].Value == "power" ? Amount.PowerOf(CardSet.Source) : Amount.ToughnessOf(CardSet.Source), m.Groups["to"].Value)),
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
            new Rule(@"(?<cards>.+?) gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X))(?: and gains? (?<keywords>.+?))? until (?<when>end of turn|your next turn)", (p, m) =>
            {
                var keywords = m.Groups["keywords"].Success ? ParseKeywords(m.Groups["keywords"].Value) : new string[0];
                if (keywords != null && m.Groups["when"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase))
                {
                    var (power, toughness) = (p.ParseBonus(m.Groups["p"].Value), p.ParseBonus(m.Groups["t"].Value));
                    return p.On(m, c => new ChangeUntilEot(c, x => new Modification { Power = power.Evaluate(x), Toughness = toughness.Evaluate(x), Keywords = keywords }) { Duration = Duration.UntilYourNextTurn }, allowGroups: true);
                }
                return keywords == null ? null : p.On(m, c => new ModifyStatsUntilEot(c, p.ParseBonus(m.Groups["p"].Value), p.ParseBonus(m.Groups["t"].Value), keywords), allowGroups: true);
            }),
            new Rule("choose (?<cards>(?:up to )?(?:one |two |three )?target .+)", (p, m) => p.On(m, _ => new Nothing())),
            new Rule("(?<verb>untap|tap) up to (?<n>#) (?<what>[a-z ]+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                return p.With(m, n => new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Battlefield, n) { IsUpTo = true },
                    m.Groups["verb"].Value.Equals("tap", StringComparison.OrdinalIgnoreCase) ? (Effect)new TapPermanent(CardSet.Selected) : new UntapPermanent(CardSet.Selected)));
            }),
            new Rule("(?<cards>it|that creature|that token|those tokens|those creatures|they|~) (?:gains?|has|have) (?<keywords>[a-z, ]+)", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = keywords }) { Duration = Duration.Permanent });
            }),
            new Rule("(?<cards>.+?)(?: gets? (?<p>[+-](?:\\d+|X))/(?<t>[+-](?:\\d+|X)) and)? gains? \"(?<quoted>[^\"]+)\" until end of turn", (p, m) =>
            {
                var abilities = ParseQuoted(m.Groups["quoted"].Value);
                if (abilities == null) return null;
                var pile = Regex.Match(m.Groups["cards"].Value, "^each (?<what>[a-z ]+? card) in your graveyard$", Options);
                if (pile.Success) return !m.Groups["p"].Success && p.ParsePileCards(pile.Groups["what"].Value) is CardFilter filter ? GiveInGraveyard(m.Value, filter, abilities) : null;
                return p.On(m, c =>
                {
                    var (power, toughness) = m.Groups["p"].Success ? (p.ParseBonus(m.Groups["p"].Value), p.ParseBonus(m.Groups["t"].Value)) : (null, null);
                    return new ChangeUntilEot(c, x => new Modification { Abilities = abilities, Power = power?.Evaluate(x), Toughness = toughness?.Evaluate(x) });
                }, allowGroups: true);
            }),
            new Rule(@"(?<cards>.+?) gains? (?<keywords>[a-z, ]+?) and gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X)) until end of turn", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => new ModifyStatsUntilEot(c, p.ParseBonus(m.Groups["p"].Value), p.ParseBonus(m.Groups["t"].Value), keywords), allowGroups: true);
            }),
            new Rule("(?<cards>.+?) gains? (?<keywords>.+?) until (?<when>end of turn|your next turn)", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => m.Groups["when"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase)
                    ? (Effect)new ChangeUntilEot(c, _ => new Modification { Keywords = keywords }) { Duration = Duration.UntilYourNextTurn }
                    : new GrantKeywordUntilEot(c, keywords), allowGroups: true);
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

        private Effect OntoBattlefield(Match m) => On(m, c =>
        {
            // They are new objects now, so "they gain haste" has to be about what really entered.
            _scope.Mention(CardSet.Selected);
            _scope.HasPut = true;
            return new MoveToZone(c, ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success || m.Groups["tapped2"].Success, UnderYourControl = m.Groups["your"].Success || m.Value.IndexOf("owner", StringComparison.OrdinalIgnoreCase) < 0, SelectsCards = true };
        });

        /// <summary>For "it deals damage": lifelink, deathtouch and protection look at that card, not at the one with the ability.</summary>
        private Effect FromSource(Match m, Func<Effect> parse)
        {
            var from = m.Groups["from"].Value == "~" ? null : _scope.It;
            if (from == null && m.Groups["from"].Value != "~") return null;
            var effect = parse();
            if (effect is DealDamage damage && from != null && from.Text != CardSet.Source.Text) damage.From = from;
            return effect;
        }

        /// <summary>Damage divided among the targets from this one on.</summary>
        private Effect Divide(Amount amount, int first)
        {
            ShareOut(amount, "damage", first);
            return new DivideDamage(amount, first, _scope.Targets.Count - first);
        }

        /// <summary>
        /// A number is divided among the targets from this one on. Each of them gets at least 1, so there cannot be more targets than that.
        /// </summary>
        private void ShareOut(Amount amount, string what, int first)
        {
            var targets = _scope.Targets;
            if (int.TryParse(amount.Text, out var number))
            {
                if (targets.Count - first > number) targets.RemoveRange(first + number, targets.Count - first - number);
            }
            else
            {
                // X can be 0, and then there is no target.
                for (var i = first; i < targets.Count; i++) (targets[i].NeedsX, targets[i].Number, targets[i].IsOptional) = (i - first + 1, amount, true);
            }
            ShareAmongTargets(first, new Division(amount, what));
        }

        private void ShareAmongTargets(int first, Division division)
        {
            foreach (var target in _scope.Targets.Skip(first)) target.Division = division;
        }

        /// <summary>"+2", "-X" and so on, multiplied by "for each" if there is one.</summary>
        private Amount ParseBonus(string text)
        {
            var number = ParseNumber(text.Substring(1));
            // A negative X counts as 0 (107.1b).
            if (!int.TryParse(text.Substring(1), out _)) number = number.NotNegative();
            return text[0] == '-' ? number.Negate() : number;
        }

        private Effect ParseDamage(Amount amount, string to)
        {
            to = to.Trim();
            var target = _scope.Targets.Count;
            if ((ParseMoreDamage(amount, to) ?? ParseDamageToAttacked(amount, to)) is Effect more) return more;
            switch (to.ToLowerInvariant())
            {
                case "target opponent, creature an opponent controls, or planeswalker an opponent controls":
                    return Aim(new TargetSpec(to, new CardFilter(to) { AnyOf = new[] { "Creature", "Planeswalker" }, Side = Side.Opponent }) { Players = Side.Opponent });
                case "any target":
                    return Aim(TargetSpec.AnyTarget);
                case "any target that isn't a commander":
                    return Aim(new TargetSpec(to, new CardFilter(to, "Creature", "Planeswalker", "Battle") { Where = (card, _) => !card.IsCommander }) { Players = Side.Any });
                case "target player or planeswalker":
                    return Aim(new TargetSpec(to, new CardFilter(to, "Planeswalker")) { Players = Side.Any });
                case "target opponent or planeswalker":
                    return Aim(new TargetSpec(to, new CardFilter(to, "Planeswalker")) { Players = Side.Opponent });
                case "you": return new DealDamage(amount, null, PlayerSet.You);
                case "each creature and each player": return new DealDamage(amount, CardSet.All(CardFilter.Creature), PlayerSet.Everyone);
            }
            var players = ParseThemAsPlayer(to) ?? ParsePlayers(to);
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

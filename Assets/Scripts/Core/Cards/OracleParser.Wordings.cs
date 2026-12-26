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
    // More wordings, found by looking at which lines keep the most played cards from being complete.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Other words for the same thing

        private static readonly Regex TokenWithQuote = new Regex(@"(?<create>\bcreates? [^.""]*?\btokens?)(?<with> with [a-z ,]+)?\. (?:It has|They have|Those tokens have|That token has) (?="")", Options);

        /// <summary>"If this spell was kicked, it deals 2 damage to another target creature": the spell deals it, and not the creature that the sentence before is about.</summary>
        private static readonly Regex KickedSpellDeals = new Regex(@"\b(?<if>if (?:~(?:'s [^,.]+?)? was [^,.]+|it was (?:kicked|bargained)[^,.]*), (?:instead )?)it (?:also )?deals\b", Options);

        /// <summary>Writes some rare wordings the way that most cards do.</summary>
        private static string Reword(string line)
        {
            line = TokenWithQuote.Replace(line, m => m.Groups["create"].Value + m.Groups["with"].Value + (m.Groups["with"].Success ? " and " : " with "));
            // Newer legends are "he" and "she".
            line = Regex.Replace(line, @"\b(?:his|her) owner's\b", "its owner's", Options);
            line = Regex.Replace(line, @"\b(on|from|of|to|with|sacrifice|exile|return|transform|untap|tap|flip) (?:him|her)\b", "$1 it", Options);
            line = JoinFaceDown(JoinCopySentences(line));
            return RewordNear(RewordLate(RewordTail(line.Replace(" entering the battlefield causes ", " entering causes "))));
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] MorePassages =
        {
            new Rule(@"Reveal the top card of your library(?: and put (?:that card|it) into your hand|\. Put (?:that card|it) into your hand)\. (?<lose>You lose life equal to its mana value)\.(?<again> You may repeat this process any number of times\.)?", (p, m) =>
            {
                var once = new Act(c =>
                {
                    var card = c.Controller.Library.FirstOrDefault();
                    if (card == null) return;
                    c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                    var lost = card.ManaValue;
                    c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                    if (lost > 0) c.Game.ChangeLife(c.ControllerId, -lost);
                });
                return m.Groups["again"].Success ? new RepeatWhileWanted(once) : (Effect)once;
            }),
            new Rule(@"(?<may>You may )?sacrifice any number of (?<what>[^.,]+?)\. (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null || m.Groups["may"].Success) return null;
                p._scope.ThatMuch = Amount.ThatMany;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new SacrificeAnyNumber(filter), then);
            }),
            new Rule(@"Search your library for up to (?<n>that many|X) (?<what>[^.,]+?)(?<x>, where X is [^.,]+)?, (?:reveal (?:them|those cards), )?put (?:them|those cards) (?<to>onto the battlefield|into your hand)(?<tapped> tapped)?, then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (m.Groups["x"].Success) p._scope.X = p.ParseExpression(m.Groups["x"].Value.Substring(", where X is ".Length));
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit || (m.Groups["x"].Success && p._scope.X == null)) return null;
                var count = p.ParseNumber(m.Groups["n"].Value);
                p._scope.Mention(CardSet.Selected);
                return count == null ? null : p.Then(m, new SearchForAmount(noun.Filter, count, m.Groups["to"].Value.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand, m.Groups["tapped"].Success));
            }),
            new Rule(@"Search your library for (?<first>an? [^.,]+?) card(?:, (?<middle>an? [^.,]+?) card,)? and (?<last>an? [^.,]+?) card, (?:reveal (?:them|those cards), )?put (?:them|those cards) (?<to>onto the battlefield|into your hand)(?<tapped> tapped)?, then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var nouns = new[] { "first", "middle", "last" }.Where(g => m.Groups[g].Success).Select(g => p.ParseNoun(Regex.Replace(m.Groups[g].Value, "^an? ", "", Options) + " card")).ToList();
                if (nouns.Any(n => n == null || !n.IsCard || n.HasZone || n.HasOpenLimit)) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new SearchForEach(nouns.Select(n => n.Filter).ToArray(), m.Groups["to"].Value.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand, m.Groups["tapped"].Success));
            }),
            new Rule(@"Target player draws cards equal to half the number of cards in their library and loses half their life\. Round up each time\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Sequence(new ForEachOwnAmount(who, (o, _) => (o.Library.Count + 1) / 2, (o, n) => new DrawCards(o, n)), new ForEachOwnAmount(who, (o, _) => (Math.Max(0, o.Life) + 1) / 2, (o, n) => new LoseLife(o, n)));
            }),
            new Rule(@"Roll a d(?<n>\d+)\. (?<then>[^.]+? equal to the result)\.(?<rest>.*)", (p, m) =>
            {
                p._scope.ThatMuch = Amount.ThatMany;
                var then = p.ParseSentence(m.Groups["then"].Value.Replace("the result", "that damage"));
                return then == null ? null : p.Then(m, new Sequence(new RollDie(int.Parse(m.Groups["n"].Value)), then));
            }),
            new Rule(@"Exile the top (?<n>#) cards of your library\. (?<play>(?:Until [a-z ]+, )?You may play (?:them|those cards|cards exiled this way)[^.]*\.)(?<then>(?: If you exiled an? [a-z]+ card this way, [^.]+\.)+)", (p, m) =>
            {
                var exile = p.ParseEffect($"Exile the top {m.Groups["n"].Value} cards of your library. {m.Groups["play"].Value}");
                if (exile == null) return null;
                var steps = new List<Effect> { exile };
                foreach (Match one in Regex.Matches(m.Groups["then"].Value, @"If you exiled an? (?<what>[a-z]+) card this way, (?<do>[^.]+)\.", Options))
                {
                    var noun = p.ParseNoun(one.Groups["what"].Value + " card");
                    var then = noun == null ? null : p.ParseSentence(one.Groups["do"].Value);
                    if (then == null) return null;
                    steps.Add(new Conditional(new Condition(one.Value, c => c.Recalled("exiled").Any(id => noun.Filter.Matches(c.State.GetCard(id), c))), then));
                }
                steps.Insert(1, new Act(c => c.RememberAs("exiled", c.Selected)));
                return new Sequence(steps.ToArray());
            }),
            new Rule(@"~ deals (?<first>#) damage to (?<to>any target|target [^.]+?) and (?<second>#) damage to each of up to two other targets\.", (p, m) =>
            {
                var (first, second) = (p.ParseNumber(m.Groups["first"].Value), p.ParseNumber(m.Groups["second"].Value));
                var one = p.ParseDamage(first, m.Groups["to"].Value);
                if (one == null) return null;
                var start = p._scope.Targets.Count;
                for (var i = 0; i < 2; i++) p._scope.Targets.Add(Optional(TargetSpec.AnyTarget));
                return new Sequence(one, new DealDamage(second, start), new DealDamage(second, start + 1));
            }),
            new Rule(@"(?<effect>.+)\. Do this only once each turn\.", (p, m) =>
                p.ParseEffect(m.Groups["effect"].Value + ".") is OptionalMay may ? p.DoOnce(may) : null),
            new Rule(@"You gain half X life and draw half X cards\. Round down each time\.", (p, m) =>
            {
                p._scope.UsesX = true;
                return new Sequence(new GainLife(PlayerSet.You, Amount.X.Half(false)), new DrawCards(PlayerSet.You, Amount.X.Half(false)));
            }),
            new Rule(@"Sacrifice (?<what>an? [^.]+)\. If you can't, (?<then>[^.]+)\.", (p, m) =>
            {
                var filter = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var then = filter == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Sacrifice(PlayerSet.You, 1, filter), new Conditional(new Condition("you could not", c => c.LastAmount == 0), then));
            }),
            new Rule(@"You may discard up to (?<n>#) cards\. If you do, draw that many cards\.", (p, m) => new Sequence(
                new ChooseCards(PlayerSet.You, new CardFilter("card"), ZoneType.Hand, ParseWord(m.Groups["n"].Value.ToLowerInvariant())) { IsUpTo = true }, new DiscardSelectedAndDraw(0))),
            new Rule(@"Discard (?:any number of|up to (?<n>#)) cards, then draw that many cards(?<more> plus one)?\.", (p, m) => new Sequence(
                new ChooseCards(PlayerSet.You, new CardFilter("card"), ZoneType.Hand, m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : int.MaxValue) { IsUpTo = true }, new DiscardSelectedAndDraw(m.Groups["more"].Success ? 1 : 0))),
            new Rule(@"(?<who>Target opponent|Target player|That player) may have you (?<do>[^.]+)\. If (?:that player|the player|they) (?:doesn't|don't), (?<else>.+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                if (who == null) return null;
                var question = p.AskWhether(who, "have you " + m.Groups["do"].Value);
                var first = p.ParsePredicate(PlayerSet.You, m.Groups["do"].Value);
                var then = first == null ? null : p.ParseEffect(m.Groups["else"].Value);
                return then == null ? null : new AskPlayer(who, question, first, then);
            }),
            new Rule(@"(?<who>Target opponent|Target player|That player) may (?<cost>(?:sacrifice|discard|pay) [^.]+?)(?: of their choice)?\. If (?:that player|the player|they) (?:doesn't|don't), (?<else>.+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = who == null ? null : p.ParseCost(m.Groups["cost"].Value);
                var then = cost == null || cost.HasX ? null : p.ParseEffect(m.Groups["else"].Value);
                return then == null ? null : new UnlessPays(who, cost, then);
            }),
            new Rule(@"(?<who>Each opponent|Each player|Each other player) may (?<cost>(?:sacrifice|discard|pay) [^.]+?)(?: of their choice)?\. (?:Each (?:opponent|player) who (?:doesn't|didn't|does not)|For each (?:opponent|player) who (?:doesn't|didn't), that player) (?<else>[^.]+)\.", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = who == null ? null : p.ParseCost(m.Groups["cost"].Value);
                var text = m.Groups["else"].Value;
                var then = cost == null ? null : p.ParsePredicate(PlayerSet.Deciding, ToBaseVerb(text) ?? text);
                return then == null ? null : new EachUnless(who, new[] { (Capitalize(m.Groups["cost"].Value.Substring(0, 1)) + m.Groups["cost"].Value.Substring(1), cost) }, then);
            }),
            new Rule(@"(?<who>That player|Each opponent|Each player) chooses (?<upto>up to )?(?<n>#) (?<what>[^.]+?) they control(?:,? then|, and|\. Then they| and) sacrifices? (?:the rest|all other (?<same>[^.]+?) they control)\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var who = filter == null ? null : p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : p.With(m, n => new KeepSome(who, n, filter) { IsUpTo = m.Groups["upto"].Success });
            }),
            new Rule(@"When you next cast an? (?<what>[^.]*?spell) this turn, copy (?:that spell|it)(?: and you may choose new targets for the copy)?\.(?: You may choose new targets for the copy\.)?", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                return noun == null || !noun.IsSpell ? null : new SetUpTrigger("Copy that spell.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, noun.Filter) { Player = Side.You },
                    new CopyOnStack(c => c.Trigger?.Item) { MayChooseTargets = m.Value.Contains("new targets") }) { IsOnlyThisTurn = true };
            }),
            new Rule(@"Look at the top (?<n>#) cards of your library\. You may put an? (?<what>[^.]+?) card from among them onto the battlefield(?<tapped> tapped)?\. If you don't, put a card from among them into your hand\. Put the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value + " card");
                return noun == null || !noun.IsCard || noun.HasZone ? null : p.With(m, n => new BattlefieldOrHand(n, noun.Filter, m.Groups["tapped"].Success));
            }),
            new Rule(@"(?<cards>[^.]+?) gains? (?<first>[a-z ]+?) until end of turn if (?<from>[^.]+?) has (?<if>[a-z ]+)\. The same is true for (?<more>[^.]+)\.", (p, m) =>
            {
                var (filter, find) = (p.ParsePermanents(m.Groups["cards"].Value), p.ParseKeywordSource(m.Groups["from"].Value));
                var names = ParseSharedKeywords(m.Groups["first"].Value + ", " + m.Groups["more"].Value);
                if (filter == null || find == null || names == null || !m.Groups["first"].Value.Equals(m.Groups["if"].Value, StringComparison.OrdinalIgnoreCase)) return null;
                return new Act(c =>
                {
                    var had = find(c).SelectMany(o => MeldScripts.FindKeywords(o, names)).Distinct().ToArray();
                    if (had.Length > 0) new GrantKeywordUntilEot(CardSet.All(filter), had).Run(c).ToList();
                });
            }),
            new Rule(@"Exile (?<cards>target [^.]+?)\. (?<then>Create a (?:tapped )?token that's a copy of (?:it|that card), except [^.]+)\.(?<rest>.*)", (p, m) => p.On(m, c =>
            {
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Sequence(new ExilePermanent(c) { SelectsCards = true }, then));
            })),
            new Rule(@"Search your library for up to (?<n>#) (?<what>[^.,]+? cards?)(?<x>, where X is [^.]+)?\. Put those cards onto the battlefield(?<tapped> tapped)?, then shuffle\.(?<rest>.*)", (p, m) =>
                p.Then(m, p.ParseEffect($"Search your library for up to {m.Groups["n"].Value} {m.Groups["what"].Value}{m.Groups["x"].Value}, put them onto the battlefield{m.Groups["tapped"].Value}, then shuffle."))),
            new Rule(@"Search your library for two cards\. Put one into your hand and the other into your graveyard\. Then shuffle\.", (p, m) => new SearchLibrary(new CardFilter("card"), ZoneType.Hand, ZoneType.Graveyard)),
            new Rule(@"Reveal cards from the top of your library until you reveal an? (?<what>[^.]+? card)\. Put (?:that card|it) (?<to>into your hand|onto the battlefield)(?<tapped> tapped)? and (?:the rest|all other cards revealed this way) (?<rest1>on the bottom of your library in (?:a random|any) order|into your graveyard)\.(?<rest>.*)", (p, m) =>
            {
                var parts = Regex.Split(m.Groups["what"].Value, " or (?=an? )", Options).Select(w => p.ParseNoun(Regex.Replace(w, "^an? ", "", Options))).ToList();
                if (parts.Any(n => n == null || !n.IsCard || n.HasZone || n.HasOpenLimit)) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new DigFor(parts.Count == 1 ? parts[0].Filter : new CardFilter(m.Groups["what"].Value) { Where = (card, c) => parts.Any(f => f.Filter.Matches(card, c)) },
                    m.Groups["to"].Value.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand, m.Groups["tapped"].Success, m.Groups["rest1"].Value.StartsWith("into", StringComparison.OrdinalIgnoreCase) ? ZoneType.Graveyard : ZoneType.Library));
            })
        };

        private static TargetSpec Optional(TargetSpec spec)
        {
            spec.IsOptional = spec.CanStop = spec.IsDistinct = true;
            return spec;
        }

        /// <summary>"Look at the top card of your library. If it's a land card, you may put it onto the battlefield. Otherwise, put it into your hand."</summary>
        private Effect ParseSortTopCard(Match m)
        {
            var cases = new List<(CardFilter, TopCardWay)>();
            TopCardWay otherwise = null;
            TopCardWay Way(Match match, Effect then) => new TopCardWay(UpperFirst(match.Groups["reveal"].Value + match.Groups["then"].Value), then, match.Groups["may"].Success);
            foreach (var sentence in SplitSentences(m.Groups["cases"].Value))
            {
                var match = Regex.Match(sentence, @"^If it's (?:an? )?(?<what>(?:[a-z]+, )+or [^,]+? card|[^,]+?), (?<may>you may )?(?<reveal>reveal it and )?(?<then>[^.]+)\.$", Options);
                var last = Regex.Match(sentence, @"^(?:Otherwise|If you don't(?: put (?:it|the card|that card) (?:onto the battlefield|into your hand))?|If you didn't put it onto the battlefield), (?<may>you may )?(?<then>[^.]+)\.$", Options);
                if (otherwise != null || (!match.Success && !last.Success)) return null;
                _scope.Mention(CardSet.Selected);
                Effect ParseThen(string text) => Regex.IsMatch(text, "^put (?:it|that card) into your graveyard$", Options) ? new MoveToZone(CardSet.Selected, ZoneType.Graveyard) : ParseSentence(text);
                if (match.Success)
                {
                    var alternatives = Regex.Split(match.Groups["what"].Value, " or an? ", Options).Select(ParseNoun).ToList();
                    if (alternatives.Any(n => n == null || !n.IsCard || n.HasZone || n.HasOpenLimit)) return null;
                    var then = ParseThen(match.Groups["then"].Value);
                    if (then == null) return null;
                    var filter = alternatives.Count == 1 ? alternatives[0].Filter : new CardFilter(match.Groups["what"].Value) { Where = (card, c) => alternatives.Any(a => a.Filter.Matches(card, c)) };
                    if (match.Groups["reveal"].Success) then = new Sequence(new Act(c => c.Game.Write($"{c.Controller.Name} reveals {c.State.GetCard(c.Selected.First()).Name}.")), then);
                    cases.Add((filter, Way(match, then)));
                }
                else
                {
                    var then = ParseThen(last.Groups["then"].Value);
                    if (then == null) return null;
                    otherwise = Way(last, then);
                }
            }
            return cases.Count == 0 ? null : new SortTopCard(m.Groups["how"].Value.Equals("Reveal", StringComparison.OrdinalIgnoreCase)) { Cases = cases.ToArray(), Otherwise = otherwise };
        }

        // ---------------------------------------------------------------- One sentence

        /// <summary>"... unless they discard a card", "... unless that player sacrifices a creature or pays 3 life".</summary>
        private static readonly Regex UnlessThey = new Regex(@"^(?<rest>.+?) unless (?:they|that player|he or she) (?<cost>(?:discard|sacrifice|pay)s? [^,]+)$", Options);
        private static readonly Regex HurtsPlayer = new Regex(@"^~ deals (?<n>#) damage to (?<who>that player|each opponent|each player|target player|target opponent)$".Replace("#", Number), Options);

        private Effect ParseMoreClause(string text)
        {
            if ((ParseGapClause(text) ?? ParseSmallClause(text) ?? ParseStapleClause(text) ?? ParseTailClause(text) ?? ParseTailWording(text) ?? ParseLateClause(text) ?? ParseLateMechanic(text) ?? ParseAfterThat(text) ?? ParseOtherClause(text) ?? ParsePileClause(text) ?? ParseWiderClause(text) ?? ParseNearClause(text)) is Effect small) return small;
            if (Try(() => ParsePopularClause(text)) is Effect popular) return popular;
            if (Apply(MechanicRules, text) is Effect mechanic) return mechanic;
            var unless = UnlessThey.Match(text);
            if (unless.Success)
            {
                var ways = new List<(string, Cost)>();
                foreach (var part in Regex.Split(unless.Groups["cost"].Value, " or (?=discards? |sacrifices? |pays? )", Options))
                {
                    var plain = Regex.Replace(Regex.Replace(part, "^(discard|sacrifice|pay)s ", "$1 ", Options), " of their choice$", "", Options);
                    var cost = ParseCost(plain);
                    if (cost == null) return null;
                    ways.Add((Capitalize(plain.Substring(0, 1)) + plain.Substring(1), cost));
                }
                var hurt = HurtsPlayer.Match(unless.Groups["rest"].Value);
                if (hurt.Success)
                {
                    var players = ParsePlayers(hurt.Groups["who"].Value);
                    var number = players == null ? null : ParseNumber(hurt.Groups["n"].Value);
                    return number == null ? null : new EachUnless(players, ways.ToArray(), new DealDamage(number, null, PlayerSet.Deciding));
                }
                var subject = Subject.Match(unless.Groups["rest"].Value);
                var who = subject.Success ? ParsePlayers(subject.Groups["who"].Value) : null;
                if (who == null || who.Text == PlayerSet.You.Text) return null;
                var effect = ParsePredicate(PlayerSet.Deciding, ToBaseVerb(subject.Groups["rest"].Value) ?? subject.Groups["rest"].Value);
                return effect == null ? null : new EachUnless(who, ways.ToArray(), effect);
            }

            var unlessIf = Regex.Match(text, @"^(?<rest>.+?) unless (?<if>you (?:attacked|control|cast|have|gained|lost) .+)$", Options);
            if (unlessIf.Success)
            {
                var condition = ParseCondition(unlessIf.Groups["if"].Value);
                var rest = condition == null ? null : ParseClause(unlessIf.Groups["rest"].Value);
                return rest == null ? null : new Conditional(condition.Not, rest);
            }

            // "You may have target attacking creature gain double strike until end of turn", "you may have it deal 3 damage to any target"
            var have = Regex.Match(text, @"^you may have (?<cards>target [^,]+?|that (?:creature|permanent)|~|it) (?<verb>gain|get|deal|fight|become)(?<rest> .+)$", Options);
            if (have.Success)
            {
                var plain = $"{have.Groups["cards"].Value} {have.Groups["verb"].Value}s{have.Groups["rest"].Value}";
                var question = AskWhether(PlayerSet.You, text.Substring("you may ".Length));
                var effect = ParseClause(plain);
                return effect == null ? null : new OptionalMay(question, effect);
            }

            // "Any number of target players each lose 2 life", "two target players each draw a card"
            var several = Regex.Match(text, @"^(?<n>any number of|one or two|two|up to (?<upto>one|two|three)) target (?<kind>players?|opponents?) (?:each )?(?<rest>[a-z]+ .+)$", Options);
            if (several.Success)
            {
                var number = several.Groups["n"].Value.ToLowerInvariant();
                var count = several.Groups["upto"].Success ? ParseWord(several.Groups["upto"].Value.ToLowerInvariant()) : number == "any number of" ? 5 : 2;
                var start = _scope.Targets.Count;
                for (var i = 0; i < count; i++)
                {
                    var spec = several.Groups["kind"].Value.StartsWith("player", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Player : TargetSpec.Opponent;
                    spec.IsDistinct = count > 1;
                    spec.IsOptional = spec.CanStop = number != "two" && !(number == "one or two" && i == 0);
                    _scope.Targets.Add(spec);
                }
                var who = new PlayerSet("the target players", c => Enumerable.Range(start, count).SelectMany(i => PlayerSet.Target(i).Find(c)).Distinct());
                return HasOwnNumber(several.Groups["rest"].Value) ? ParseWithOwnNumber(who, several.Groups["rest"].Value) : ParseForPlayers(who, several.Groups["rest"].Value);
            }
            // "Each opponent mills cards equal to the number of cards in their hand": every one of them has a number of their own.
            var own = Regex.Match(text, @"^(?<who>each opponent|each player|each other player) (?<rest>(?:loses?|gains?|draws?|mills?|discards?|creates?|sacrifices?) .+)$", Options);
            if (own.Success && HasOwnNumber(own.Groups["rest"].Value)) return ParseWithOwnNumber(ParsePlayers(own.Groups["who"].Value), own.Groups["rest"].Value);

            // "Sacrifice it unless it escaped"
            var ifNot = Regex.Match(text, @"^(?<rest>.+?) unless (?<if>it escaped|it's your turn|it's a [^,]+|there are .+)$", Options);
            if (ifNot.Success)
            {
                var condition = ParseCondition(ifNot.Groups["if"].Value);
                var rest = condition == null ? null : ParseClause(ifNot.Groups["rest"].Value);
                return rest == null ? null : new Conditional(condition.Not, rest);
            }
            return null;
        }

        /// <summary>"Lose 2 life and sacrifice a creature", where every part is about the same players.</summary>
        private Effect ParseForPlayers(PlayerSet who, string text)
        {
            var steps = new List<Effect>();
            foreach (var part in Regex.Split(text, ", then | and (?!graveyard|hand)", Options))
            {
                _scope.ThatPlayer = _scope.Subject = who;
                var step = ParsePredicate(who, ToBaseVerb(part) ?? part);
                if (step == null) return null;
                steps.Add(step);
            }
            return steps.Count == 1 ? steps[0] : new Sequence(steps.ToArray());
        }

        // ---------------------------------------------------------------- What players do

        private static readonly Rule[] MorePlayerRules =
        {
            new Rule("sacrifice an? (?<what>[^,]+?) with the greatest (?<stat>mana value|power) among (?<same>[^,]+?)(?: they control| you control)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return filter == null ? null : new SacrificeGreatest(p._who, filter, c => isPower ? c.Power : c.ManaValue);
            }),
            new Rule("(?<verb>lose|gain) half (?:your|their) life, rounded (?<how>up|down)", (p, m) =>
            {
                var more = m.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                var loses = m.Groups["verb"].Value.Equals("lose", StringComparison.OrdinalIgnoreCase);
                return p.Remembering(new ForEachOwnAmount(p._who, (o, _) => (Math.Max(0, o.Life) + more) / 2, (o, n) => loses ? new LoseLife(o, n) : (Effect)new GainLife(o, n)));
            }),
            new Rule("mill half (?:your|their) library, rounded (?<how>up|down)", (p, m) =>
            {
                var more = m.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                return new ForEachOwnAmount(p._who, (o, _) => (o.Library.Count + more) / 2, (o, n) => new Mill(o, n));
            }),
            new Rule("lose life equal to the (?:amount of )?life (?:they|that player|you)(?:'ve)? lost this turn", (p, m) =>
                p.Remembering(new ForEachOwnAmount(p._who, (o, c) => c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId == o.PlayerId).Sum(e => e.Amount), (o, n) => new LoseLife(o, n)))),
            new Rule("exile the top (?:(?<n>#) cards|(?<one>card)) of (?:your|their) library(?<hidden> face down)?", (p, m) => p.IsYou ? null : m.Groups["one"].Success ? p.OfPile(new ExileTop(p._who, 1) { IsHidden = m.Groups["hidden"].Success }) : p.With(m, n => p.OfPile(new ExileTop(p._who, n) { IsHidden = m.Groups["hidden"].Success }))),
            new Rule("(?:exile|put) all (?:the )?cards from (?:your|their) graveyard on the bottom of (?:your|their) library in a random order", (p, m) =>
            {
                var who = p._who;
                return new Act(c =>
                {
                    foreach (var player in who.Find(c)) CardOrders.PutOnBottomAtRandom(c, player.Graveyard);
                });
            }),
            new Rule("exile (?:your|their) graveyard", (p, m) =>
            {
                var who = p._who;
                return new ExilePermanent(new CardSet("the graveyard", c => who.Find(c).SelectMany(o => o.Graveyard)));
            }),
            new Rule("exile (?:your|their) hand", (p, m) =>
            {
                var who = p._who;
                return new ExilePermanent(new CardSet("the hand", c => who.Find(c).SelectMany(o => o.Hand)) { IsWhole = true });
            }),
            new Rule("gain control of all (?<what>[^,]+?) (?:they|you) own", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null || p._who.Text != PlayerSet.Everyone.Text ? null : new Sequence(p.OwnersTakeBack(filter));
            }),
            new Rule("take two extra turns after this one", (p, m) => new Sequence(new AddExtraTurn(p._who), new AddExtraTurn(p._who))),
            new Rule("get (?<n>#) poison counters?", (p, m) =>
            {
                var who = p._who;
                return p.With(m, n => new Act(c =>
                {
                    foreach (var player in who.Find(c)) c.Game.AddPoison(player.PlayerId, n.Evaluate(c));
                }));
            }),
            new Rule("create (?<n>#) (?<what>[A-Z][a-z]+) tokens? and (?<m>#) (?<other>[A-Z][a-z]+) tokens?", (p, m) =>
            {
                var (first, second) = (p.ParseToken(m.Groups["n"].Value + " " + m.Groups["what"].Value + " token"), p.ParseToken(m.Groups["m"].Value + " " + m.Groups["other"].Value + " token"));
                return first is CreateToken one && second is CreateToken more ? one.And(more) : null;
            }),
            new Rule("draw half X cards, rounded (?<how>up|down)", (p, m) =>
            {
                p._scope.UsesX = true;
                return new DrawCards(p._who, (p._scope.X ?? Amount.X).Half(m.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase)));
            }),
            new Rule("reveal cards from the top of (?:your|their) library until (?:you|they) reveal (?<n>#) (?<what>[^,]+?) cards?, then puts? (?:those cards|all cards revealed this way|them) into (?:your|their) graveyard", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value + " card");
                var who = p._who;
                return noun == null || noun.HasZone ? null : p.With(m, n => new Act(c =>
                {
                    foreach (var player in who.Find(c))
                    {
                        var (left, cards) = (n.Evaluate(c), new List<int>());
                        foreach (var card in player.Library.ToList())
                        {
                            if (left <= 0) break;
                            cards.Add(card.InstanceId);
                            if (noun.Filter.Matches(card, c)) left--;
                        }
                        c.Game.MoveCards(cards, ZoneType.Graveyard);
                    }
                }));
            }),
            new Rule("put (?:the cards in )?(?:your|their) hand on the bottom of (?:your|their) library in any order, then draw that many cards", (p, m) =>
            {
                var who = p._who;
                return new Script(c => LateScripts.HandToBottom(c, who));
            }),
            new Rule("shuffle (?:the cards from )?(?:your|their) hand into (?:your|their) library, then draw that many cards", (p, m) =>
            {
                var who = p._who;
                return new Script(c => Draws.ShuffleHandsAndDraw(c, who));
            })
        };

        private Effect[] OwnersTakeBack(CardFilter filter) => new Effect[]
        {
            new Script(c => new[] { 0 }.SelectMany(_ => c.State.LivingPlayers.ToList()).SelectMany(owner =>
                new GiveControl(new CardSet("their own", x => filter.FindIn(ZoneType.Battlefield, x).Where(card => card.OwnerId == owner.PlayerId && card.ControllerId != owner.PlayerId).ToList()), new PlayerSet(owner.Name, _ => new[] { owner })).Run(c)))
        };

        // ---------------------------------------------------------------- What happens to cards

        private static readonly Rule[] MoreCardRules =
        {
            new Rule("(?:it's|they're|that's|that are) still (?:an? )?[a-z]+", (p, m) => new Nothing()),
            new Rule(@"(?<enter>(?:return|put) .+? (?:to|onto) the battlefield(?: tapped)?(?: under (?:your|their|its owner's|their owner's|their owners') control)?(?: tapped)?) with (?<n>#) (?:additional )?(?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|them)", (p, m) =>
                p.ParseSentence(m.Groups["enter"].Value) is Effect enter ? p.With(m, n => EnterWith.Create(enter, m.Groups["type"].Value.ToLowerInvariant(), n)) : null),
            new Rule("exile each opponent's graveyard", (p, m) => new ExilePermanent(new CardSet("the graveyards", c => PlayerSet.Opponents.Find(c).SelectMany(o => o.Graveyard)))),
            new Rule("shuffle (?:~|it) and your graveyard into (?:their owner's|your) library", (p, m) =>
                new ShuffleIntoLibrary(new CardSet("this and your graveyard", c => c.Controller.Graveyard.Concat(CardSet.Source.Find(c)).Distinct())) { AlsoShuffles = PlayerSet.You }),
            new Rule("its owner shuffles (?:their graveyard|it) into their library", (p, m) =>
            {
                if (!m.Value.Contains("graveyard")) return p._scope.It == null ? null : new ShuffleIntoLibrary(p._scope.It);
                var owner = PlayerSet.OwnerOf(p._scope.It ?? CardSet.Source);
                return new ShuffleIntoLibrary(new CardSet("the graveyard", c => owner.Find(c).SelectMany(o => o.Graveyard))) { AlsoShuffles = owner };
            }),
            new Rule("destroy (?<cards>target .+?) and (?<other>target .+)", (p, m) =>
            {
                var (first, second) = (p.ParseCards(m.Groups["cards"].Value), p.ParseCards(m.Groups["other"].Value));
                if (first == null || second == null) return null;
                p._scope.Mention(null);
                return new DestroyPermanent(new CardSet("the targets", c => first.Find(c).Concat(second.Find(c)).Distinct()));
            }),
            new Rule("(?<how>destroy|exile) (?<cards>all .+?)(?:,| and|, and) (?<other>all .+)", (p, m) =>
            {
                var (first, second) = (p.ParseCards(m.Groups["cards"].Value), p.ParseCards(m.Groups["other"].Value));
                if (first == null || second == null) return null;
                var both = p._scope.Mention(new CardSet("all of them", c => first.Find(c).Concat(second.Find(c)).Distinct()));
                return m.Groups["how"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase) ? new ExilePermanent(both) : (Effect)(p._scope.Destroyed = new DestroyPermanent(both));
            }),
            new Rule("(?<cards>.+?) can't attack until your next turn", (p, m) => p.On(m, c =>
                new ChangeUntilEot(c, _ => new Modification { Keywords = new[] { Keyword.CannotAttack } }) { Duration = Duration.UntilYourNextTurn }, allowGroups: true)),
            new Rule("(?<cards>.+?) can't attack or block (?:this turn|until your next turn)", (p, m) => p.On(m, c =>
                new ChangeUntilEot(c, _ => new Modification { Keywords = new[] { Keyword.CannotAttack, Keyword.CannotBlock } }) { Duration = m.Value.EndsWith("next turn", StringComparison.OrdinalIgnoreCase) ? Duration.UntilYourNextTurn : Duration.EndOfTurn }, allowGroups: true)),
            new Rule("(?<cards>.+?) gains? protection from colorless or from the color of your choice until end of turn", (p, m) => p.On(m, c => new Script(x => ProtectFrom(x, c)))),
            new Rule("sacrifice the (?:creature|artifact|permanent|token|land|enchantment)", (p, m) => p._scope.That == null ? null : new Sacrifice(p._scope.That)),
            new Rule("counter that (?:spell|ability|spell or ability)", (p, m) =>
            {
                if (p._scope.It != null && !m.Value.Contains("ability")) return null;
                // "Unless its controller pays {1}" is about the spell, and not about the permanent that it targets.
                p._scope.ControllerOnStack = new PlayerSet("its controller", c => c.Trigger?.Item is StackItem item ? new[] { c.State.GetPlayer(item.ControllerId) } : Array.Empty<PlayerState>());
                return new Act(c =>
                {
                    if (c.Trigger?.Item is StackItem item && c.State.Stack.Any(i => i.Id == item.Id)) c.Game.CounterStackItem(item.Id);
                });
            }),
            new Rule("(?<may>you may )?copy (?:that|this) ability(?<new>(?:\\.| and) you may choose new targets for the copy)?", (p, m) =>
            {
                p._scope.Copied = new CopyOnStack(c => c.Trigger?.Item, 1) { MayChooseTargets = m.Groups["new"].Success };
                return m.Groups["may"].Success ? MayCopy(p._scope.Copied) : p._scope.Copied;
            }),
            new Rule("remove all (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters from (?<cards>.+)", (p, m) => p.On(m, c => new Act(x =>
            {
                x.LastAmount = 0;
                foreach (var card in c.Find(x))
                {
                    foreach (var counter in card.Counters.Where(o => o.Value > 0 && (!m.Groups["type"].Success || o.Key == m.Groups["type"].Value)).ToList())
                    {
                        x.Game.AddCounters(card.InstanceId, counter.Key, -counter.Value);
                        x.LastAmount += counter.Value;
                    }
                }
            }) { Needs = c.IsThere }, allowGroups: true)),
            new Rule("(?<cards>target .+?|that creature|it) becomes? (?<colors>white|blue|black|red|green|colorless)(?<eot> until end of turn)?", (p, m) =>
            {
                var colors = ParseColor(m.Groups["colors"].Value) is ManaType color ? new[] { color } : new ManaType[0];
                return p.On(m, c => new ChangeUntilEot(c, _ => new Modification { SetColors = colors }) { Duration = m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent });
            }),
            new Rule("(?<cards>.+?) explores?", (p, m) => p.On(m, c => new Explore(c))),
            new Rule("tap or untap (?<cards>.+)", (p, m) => p.On(m, c => new ModalChoice(PlayerSet.You, ("Tap it", new TapPermanent(c)), ("Untap it", new UntapPermanent(c))))),
            new Rule("goad (?<cards>all .+|each .+)", (p, m) => p.On(m, c => new Goad(c), allowGroups: true)),
            new Rule("(?<cards>.+?) can't block (?<when>this turn|until your next turn)", (p, m) => p.On(m, c =>
                new ChangeUntilEot(c, _ => new Modification { Keywords = new[] { Keyword.CannotBlock } }) { Duration = m.Groups["when"].Value.StartsWith("until", StringComparison.OrdinalIgnoreCase) ? Duration.UntilYourNextTurn : Duration.EndOfTurn }, allowGroups: true)),
            new Rule("(?<cards>.+?) gains? (?<keywords>[a-z ,]+?) until your next turn", (p, m) => ParseKeywords(m.Groups["keywords"].Value) is string[] gained
                ? p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = gained }) { Duration = Duration.UntilYourNextTurn }, allowGroups: true) : null),
            new Rule("return (?<what>target spell or (?:nonland )?permanent)(?<side> an opponent controls| you don't control)? to its owner's hand", (p, m) =>
            {
                var filter = new CardFilter("permanent") { Side = m.Groups["side"].Success ? Side.Opponent : Side.Any, NoneOf = m.Value.Contains("nonland") ? new[] { "Land" } : new string[0] };
                p._scope.Targets.Add(new TargetSpec(m.Groups["what"].Value + m.Groups["side"].Value, filter) { AlsoSpells = new CardFilter("spell") { Side = filter.Side } });
                return new ReturnSpellOrPermanent(p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1)), ZoneType.Hand);
            }),
            new Rule("(?<cards>target .+?|enchanted creature|equipped creature|that creature|it) deals damage equal to (?<stat>its power|twice its power) to (?<to>.+)", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["cards"].Value);
                var power = from == null ? null : Amount.PowerOf(from);
                if (from == null || !(p.ParseDamage(m.Groups["stat"].Value.StartsWith("twice", StringComparison.OrdinalIgnoreCase) ? power.Times(2) : power, m.Groups["to"].Value) is DealDamage damage)) return null;
                damage.From = from;
                return damage;
            }),
            new Rule("(?<from>~|it) deals damage to (?<to>each player|each opponent|that player|defending player) equal to (?<what>.+)", (p, m) => p.FromSource(m, () =>
            {
                var who = p.ParsePlayers(m.Groups["to"].Value);
                if (who == null) return null;
                p._scope.ThatPlayer = PlayerSet.Deciding;
                var amount = p.ParseExpression(m.Groups["what"].Value);
                if (amount == null) return null;
                // The same amount for everybody is dealt to all of them at once.
                return Regex.IsMatch(m.Groups["what"].Value, @"\b(?:that (?:player|opponent)|they|their)\b", Options) ? new ForEachPlayer(who, new DealDamage(amount, null, PlayerSet.Deciding)) : new DealDamage(amount, null, who);
            })),
            new Rule("(?<from>~|it) deals (?<n>#) damage divided as you choose among (?<cards>(?:any number of|one or two|one, two, or three|up to (?<most>two|three|four|five|six|seven|eight|nine|ten)) (?:other )?target.*)", (p, m) =>
            {
                var number = p.ParseNumber(m.Groups["n"].Value);
                var text = m.Groups["cards"].Value;
                if (number == null) return null;
                if (Regex.IsMatch(text, " targets?$", Options))
                {
                    // Any targets, which may be players.
                    var count = m.Groups["most"].Success ? WordIn(m, "most") : text.Contains("three") ? 3 : text.Contains("two") ? 2 : MaximumTargets;
                    var start = p._scope.Targets.Count;
                    p.AddAnyTargets(count, text.StartsWith("up", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
                    return p.Divide(number, start);
                }
                var first = p._scope.Targets.Count;
                return p.On(m, c => p.Divide(number, first));
            }),
            new Rule("put a number of (?<type>[+-]1/[+-]1|[a-z]+) counters on (?<cards>.+?) equal to (?<what>the number of .+)", (p, m) =>
                p.On(m, c => p.WithExpression(m, n => new AddCounters(c, m.Groups["type"].Value, n)), allowGroups: true)),
            new Rule("put a number of (?<type>[+-]1/[+-]1|[a-z]+) counters on (?<cards>.+?) equal to (?:that creature's|its) (?<stat>power|toughness)", (p, m) => p.On(m, c => new Act(x =>
            {
                foreach (var (card, count) in c.Find(x).Select(o => (o, m.Groups["stat"].Value == "power" ? o.Power : o.Toughness)).ToList()) if (count > 0) x.Game.AddCounters(card.InstanceId, m.Groups["type"].Value, count);
            }), allowGroups: true)),
            new Rule("exile any number of target players' graveyards", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                for (var i = 0; i < 5; i++) p._scope.Targets.Add(Optional(TargetSpec.Player));
                return new ExilePermanent(new CardSet("the graveyards", c => Enumerable.Range(start, 5).SelectMany(i => PlayerSet.Target(i).Find(c)).Distinct().SelectMany(o => o.Graveyard)));
            }),
            new Rule("put (?<cards>target .+?) onto the battlefield under its owner's control", (p, m) => p.On(m, c =>
            {
                p._scope.Mention(CardSet.Selected);
                return new MoveToZone(c, ZoneType.Battlefield) { SelectsCards = true };
            })),
            new Rule("(?<cards>.+?) becomes? (?<color>white|blue|black|red|green|colorless) and gains? (?<keywords>[a-z ,]+?) until end of turn", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                var colors = ParseColor(m.Groups["color"].Value) is ManaType color ? new[] { color } : new ManaType[0];
                return keywords == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { SetColors = colors, Keywords = keywords }), allowGroups: true);
            }),
            new Rule("remove up to (?<n>#) counters from (?<cards>.+)", (p, m) => p.On(m, c => p.With(m, n => new RemoveUpTo(c, n)))),
            new Rule("double target player's life total", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Act(c =>
                {
                    foreach (var player in who.Find(c)) if (player.Life != 0) c.Game.ChangeLife(player.PlayerId, player.Life);
                });
            }),
            new Rule("look at the top card of (?<who>target player|target opponent|that player)'s library", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new LookAtCards(who, o => o.Library.Take(1));
            })
        };

        private static IEnumerable<ChoiceRequest> ProtectFrom(EffectContext context, CardSet cards)
        {
            var names = new[] { "white", "blue", "black", "red", "green", "colorless" };
            var ask = new ChoiceRequest(ChoiceType.Mode, context.ControllerId, $"{context.Source.Name}: protection from what?", names.Select((n, i) => new ChoiceOption(Capitalize(n), value: i)), context.Source.InstanceId);
            yield return ask;
            foreach (var request in new GrantKeywordUntilEot(cards, Keyword.ProtectionFrom + names[ask.Value]).Run(context)) yield return request;
        }

        // ---------------------------------------------------------------- Phrases

        private CardSet ParseMoreCards(string text)
        {
            if ((ParsePopularCards(text) ?? ParseGapCards(text)) is CardSet popular) return popular;
            if (Regex.IsMatch(text, "^your Ring-bearer$", Options)) return RingBearer;
            if (Regex.IsMatch(text, "^each (?:of )?(?:them|those creatures|those permanents)$", Options)) return _scope.Those ?? _scope.That;
            var lower = text.ToLowerInvariant();
            if (Regex.IsMatch(lower, "^(?:the token|the tokens|those tokens|the copy)$")) return _scope.That;
            if (Regex.IsMatch(lower, "^(?:him|her)$")) return _scope.It;
            return null;
        }

        private PlayerSet ParseMorePlayers(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "that card's owner":
                case "that creature's owner":
                case "that permanent's owner": return _scope.That == null ? null : PlayerSet.OwnerOf(_scope.That);
                case "the attacking player":
                case "that attacking player": return new PlayerSet("the attacking player", c => new[] { c.State.GetPlayer(c.State.ActivePlayerId) });
                case "the other chosen player": return !_choosesPlayer ? null : new PlayerSet("the other chosen player", c => c.State.LivingPlayers.Where(p => p.PlayerId != c.Trigger?.PlayerId && c.Remember(c.Source).ChosenPlayerIds.Contains(p.PlayerId)));
                case "the chosen player": return _choosesPlayer ? new PlayerSet("the chosen player", c => c.State.LivingPlayers.Where(p => c.Remember(c.Source).ChosenPlayerIds.Contains(p.PlayerId))) : null;
                case "each other opponent" when _scope.ThatPlayer is PlayerSet but && _scope.Targets.Count == 0: return new PlayerSet(text, c => PlayerSet.Opponents.Find(c).Except(but.Find(c)));
                default: return ParsePlayersWho(text) ?? ParseBroadPlayers(text) ?? (_isSeldom ? ParseLinePlayers(text) : null);
            }
        }

        private static readonly Regex MoreQualifier = new Regex(@"^(?<rest>.+?),? (?:" +
            @"without (?<without>an?) (?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|them)|" +
            @"with mana value (?<equal>equal to) (?<amount>[^,]+)|" +
            @"with (?:(?<lesser>equal or lesser) (?<lessof>mana value|power|toughness)|(?<lesser>lesser) (?<lessof>mana value|toughness))|" +
            @"that(?: isn't| aren't|'s not) (?<not>(?:an? )?[A-Za-z]+)|" +
            @"with mana value (?<upto>less than or equal to) (?<most>(?:(?! from (?:your|an?|their) )[^,])+)|" +
            @"that(?:'s| is| are) (?<is>enchanted|equipped|modified|legendary|historic|tapped|untapped)|" +
            @"that(?:'s| is| are) (?<colored>one or more colors)|" +
            @"with power or toughness (?<small>\d+) or less|" +
            @"with (?<high>toughness greater than its power|power greater than its toughness)|" +
            @"(?<xcost>with \{X\} in (?:its|their) mana costs?|with a mana cost that contains \{X\})|" +
            @"(?<notowned>(?:you control )?but don't own|you control but don't own|(?:you|they) don't own)|" +
            @"with (?<either>[a-z ]+ or (?!less|greater|lesser|more )[a-z ]+)|" +
            @"with (?<any>flying|defender|decayed|toxic|a counter|counters))$", Options);

        private bool AddMoreQualifiers(ref string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = MoreQualifier.Match(text);
            if (!match.Success) return AddFamilyQualifiers(ref text, noun, conditions) || AddMoreQualifiers(ref text, conditions) || AddOtherQualifier(ref text, conditions) || AddWiderQualifier(ref text, conditions) || AddNearQualifier(ref text, noun, conditions);
            if (match.Groups["without"].Success)
            {
                var type = match.Groups["type"].Value;
                conditions.Add((card, _) => card.GetCounters(type) == 0);
            }
            else if (match.Groups["lesser"].Success)
            {
                if (!AddLesser(match, noun, conditions)) return false;
            }
            else if (match.Groups["equal"].Success)
            {
                var amount = ParseExpression(match.Groups["amount"].Value);
                if (amount == null) return false;
                noun.HasOpenLimit = true;
                conditions.Add((card, c) => card.ManaValue == amount.Evaluate(c));
            }
            else if (match.Groups["upto"].Success)
            {
                var most = match.Groups["most"].Value;
                noun.HasOpenLimit = true;
                noun.IsLimitKnownEarly = Regex.IsMatch(most, "^(?:~'s |the number of |your )", Options) && !most.Contains("this way") && !most.Contains("its controller") || IsAboutEvent(most);
                if (Regex.IsMatch(most, "^the number of cards in its controller's graveyard$", Options))
                {
                    conditions.Add((card, c) => card.ManaValue <= c.State.GetPlayer(card.ControllerId).Graveyard.Count);
                }
                else
                {
                    var amount = most.Equals("X", StringComparison.Ordinal) ? null : ParseExpression(most);
                    if (amount == null) return false;
                    conditions.Add((card, c) => card.ManaValue <= amount.Evaluate(c));
                }
            }
            else if (match.Groups["not"].Success)
            {
                var word = Regex.Replace(match.Groups["not"].Value, "^an? ", "", Options);
                if (IsState(word) is Func<CardInstance, bool> state) conditions.Add((card, _) => !state(card));
                else if (ParseColor(word) is ManaType color) conditions.Add((card, _) => !card.Effective.Colors.Contains(color));
                else if (ParseType(word) is string type) conditions.Add((card, _) => !card.Effective.HasType(type));
                else return false;
            }
            else if (match.Groups["is"].Success)
            {
                var state = IsState(match.Groups["is"].Value);
                conditions.Add((card, _) => state(card));
            }
            else if (match.Groups["colored"].Success)
            {
                conditions.Add((card, _) => card.Effective.Colors.Any(c => c != ManaType.C));
            }
            else if (match.Groups["small"].Success)
            {
                var limit = int.Parse(match.Groups["small"].Value);
                conditions.Add((card, _) => card.Power <= limit || card.Toughness <= limit);
            }
            else if (match.Groups["high"].Success)
            {
                var isTough = match.Groups["high"].Value.StartsWith("t", StringComparison.OrdinalIgnoreCase);
                conditions.Add((card, _) => isTough ? card.Toughness > card.Power : card.Power > card.Toughness);
            }
            else if (match.Groups["xcost"].Success)
            {
                conditions.Add((card, _) => card.Face.ManaCost?.XCount > 0);
            }
            else if (match.Groups["notowned"].Success)
            {
                if (match.Groups["notowned"].Value.Contains("you control")) noun.Filter.Side = Side.You;
                conditions.Add((card, _) => card.OwnerId != card.ControllerId);
            }
            else if (match.Groups["either"].Success)
            {
                var either = Regex.Split(match.Groups["either"].Value, " or ", Options).Select(ParseKeywords).ToList();
                if (either.Any(k => k == null || k.Length != 1)) return false;
                conditions.Add((card, _) => either.Any(k => card.HasKeyword(k[0])));
            }
            else if (match.Groups["any"].Value.Contains("counter"))
            {
                conditions.Add((card, _) => card.Counters.Values.Any(n => n > 0));
            }
            else if (match.Groups["any"].Value.Equals("decayed", StringComparison.OrdinalIgnoreCase))
            {
                conditions.Add((card, _) => card.HasKeyword("Decayed"));
            }
            else if (match.Groups["any"].Value.Equals("toxic", StringComparison.OrdinalIgnoreCase))
            {
                // The keyword is kept together with its number.
                conditions.Add((card, _) => card.Effective.Keywords.Any(k => k.StartsWith(Keyword.Toxic + " ", StringComparison.OrdinalIgnoreCase)));
            }
            else
            {
                return false;
            }
            text = match.Groups["rest"].Value;
            return true;
        }

        /// <summary>Words for what a permanent is at the moment.</summary>
        private static Func<CardInstance, bool> IsState(string word)
        {
            bool Has(CardInstance card, string type) => card.FindAttachments().Any(o => o.Type == type);
            switch (word.ToLowerInvariant())
            {
                case "enchanted": return card => Has(card, "Aura");
                case "equipped": return card => Has(card, "Equipment");
                case "modified": return card => (card.Zone == ZoneType.Battlefield ? card.Counters : card.LastKnown?.Counters)?.Values.Any(n => n > 0) == true || card.FindAttachments().Any(o => o.Type == "Equipment" || o.ControllerId == card.ControllerId);
                case "historic": return card => new[] { "Legendary", "Artifact", "Saga" }.Any(card.Effective.HasType);
                case "legendary": return card => card.Effective.HasType("Legendary");
                case "goaded": return card => card.Effective.Keywords.Any(k => k.StartsWith(Keyword.GoadedBy, StringComparison.Ordinal));
                case "tapped": return card => card.IsTapped;
                case "untapped": return card => !card.IsTapped;
                default: return null;
            }
        }

        private Amount ParseMoreExpression(string text)
        {
            if ((ParsePopularExpression(text) ?? ParseSumAmount(text) ?? ParsePlaytestExpression(text) ?? ParseThisWayAmount(text) ?? ParseTailExpression(text) ?? ParseLateAmount(text) ?? ParseOtherAmount(text) ?? ParseWiderAmount(text) ?? ParseNearAmount(text) ?? ParsePileAmount(text)) is Amount popular) return popular;
            if (Regex.IsMatch(text, "^(?:the amount of )?excess damage dealt (?:to (?:that creature|it) )?this way$", Options)) return Excess;
            if (_scope.HasRolled && Regex.IsMatch(text, "^the (?:total |)result(?:s)?$", Options)) return new Amount(text, c => c.DieResult);
            var match = Regex.Match(text, "^(?<rest>1|one) plus (?<what>.+)$", Options);
            if (match.Success) return ParseExpression(match.Groups["what"].Value)?.Plus(1);
            match = Regex.Match(text, "^the sacrificed (?:creature|permanent|artifact)'s mana value$", Options);
            if (match.Success) return _scope.Sacrificed == null ? null : Amount.ManaValueOf(_scope.Sacrificed);
            match = Regex.Match(text, "^the (?:total mana value|total power) of (?:those cards|those creatures)$", Options);
            if (match.Success)
            {
                var those = _scope.That;
                if ((those == null || those.Text == CardSet.Source.Text) && _scope.HasMilled && text.Contains("cards")) return new Amount(text, c => c.Milled.Sum(o => o.ManaValue));
                return those == null ? null : text.Contains("power") ? Amount.PowerOf(those) : Amount.ManaValueOf(those);
            }
            return null;
        }

        private Amount ParseMoreCount(string text)
        {
            if ((ReadLast(NewSetAmounts, "the number of " + text) ?? ReadLast(MoreNewSetAmounts, "the number of " + text) ?? ParsePopularCount(text) ?? ParseThisWayAmount(text) ?? ParseTailCount(text) ?? ReadFrom(MoreMiddleAmounts, "the number of " + text) ?? ReadFrom(LateMiddleAmounts, "the number of " + text) ?? ParseLateAmount("the number of " + text) ?? ParsePileAmount(text) ?? ParseTurnCount(text) ?? ParseWiderCount(text) ?? ParseNearCount(text) ?? (_isSeldom ? ReadFrom(LastMiddleAmounts, "the number of " + text) ?? ParseStoryAmount(text) ?? ParseDeedAmount(text) ?? ParseStepAmount(text) ?? ParseLineAmount(text) ?? ParseOfferAmount(text) ?? ParseRestAmount("the number of " + text) ?? ReadFrom(OwnAmounts, "the number of " + text) ?? ReadFrom(AbilityWordAmounts, "the number of " + text) : null)) is Amount popular) return popular;
            var own = Regex.Match(text, @"^(?<type>experience|energy) counters? you have$|^(?<e>\{E\}) you have$", Options);
            if (own.Success)
            {
                var type = own.Groups["e"].Success ? CounterType.Energy : own.Groups["type"].Value.ToLowerInvariant();
                return new Amount(text, c => c.Controller.GetCounters(type));
            }
            var match = Regex.Match(text, "^(?<kinds>Auras?(?: and Equipment)?|Equipment) attached to (?<what>it|~|that creature)$", Options);
            if (match.Success)
            {
                var kinds = new[] { "Aura", "Equipment" }.Where(match.Groups["kinds"].Value.Contains).ToArray();
                var cards = match.Groups["what"].Value == "~" ? _scope.This : _scope.It;
                if (cards == null) return null;
                // What was attached to a permanent that is gone, as it left the battlefield (608.2h).
                return new Amount(text, c =>
                {
                    var there = cards.Find(c);
                    return cards.Recall(c).Sum(x => there.Contains(x) ? c.State.Battlefield.Count(o => o.AttachedToId == x.InstanceId && kinds.Any(o.Effective.HasType))
                        : c.Remember(x).Attachments.Count(a => kinds.Contains(a.Type)));
                });
            }
            match = Regex.Match(text, "^creatures? attacking you$", Options);
            if (match.Success) return new Amount(text, c => c.State.Combat?.Attackers.Count(a => a.Target.PlayerId == c.ControllerId) ?? 0);
            match = Regex.Match(text, "^attacking creatures?$", Options);
            return match.Success ? new Amount(text, c => c.State.Combat?.Attackers.Count ?? 0) : null;
        }

        // ---------------------------------------------------------------- Conditions

        private Condition ParseMoreCondition(string text)
        {
            if (ParsePopularCondition(text) is Condition popular) return popular;
            if ((ParseMechanicCondition(text) ?? ParseDungeonCondition(text) ?? ParseVoteCondition(text)) is Condition mechanic) return mechanic;
            var match = Regex.Match(text, "^~ is attached to a creature$", Options);
            if (match.Success) return new Condition(text, c => CardSet.Attached.Find(c).Any(o => o.IsCreature));
            match = Regex.Match(text, "^you have exactly (?<n>[a-z]+) cards? in your hand$", Options);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 0 ? null : new Condition(text, c => c.Controller.Hand.Count == n);
            }
            match = Regex.Match(text, "^you control at least (?<n>[a-z]+) (?<what>.+)$", Options);
            if (match.Success) return ParseCondition($"you control {match.Groups["n"].Value} or more {match.Groups["what"].Value}");
            match = Regex.Match(text, "^you control (?<n>[a-z]+) or more (?<what>.+?) with the same name(?: as one another)?$", Options);
            if (match.Success)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value));
                return n < 1 || filter == null ? null : new Condition(text, c => CardNames.Group(c.Controller.Battlefield.Where(o => filter.Matches(o, c))).Any(g => g.Count() >= n));
            }
            match = Regex.Match(text, "^you control (?<n>[a-z]+) or more creatures with different powers$", Options);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => c.Controller.Battlefield.Where(o => o.IsCreature).Select(o => o.Power).Distinct().Count() >= n);
            }
            match = Regex.Match(text, "^(?<who>an opponent|a player|that player) has (?<n>[a-z]+) or more poison counters$", Options);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var who = match.Groups["who"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? _scope.ThatPlayer : match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : PlayerSet.Everyone;
                return n < 1 || who == null ? null : new Condition(text, c => who.Find(c).Any(o => o.PoisonCounters >= n));
            }
            match = Regex.Match(text, "^your library has no cards in it|there are no cards in your library$", Options);
            if (match.Success) return new Condition(text, c => c.Controller.Library.Count == 0);
            if (Regex.IsMatch(text, "^(?:no mana was spent to cast it|no mana was spent to cast that spell)$", Options)) return new Condition(text, c => c.Trigger?.Item != null && c.Trigger.Item.ManaSpent.Count == 0);
            if (Regex.IsMatch(text, "^it isn't a mana ability$", Options)) return new Condition(text, c => c.Trigger?.Type != TriggerType.ActivatesManaAbility);
            if (Regex.IsMatch(text, "^the amount of mana spent to cast (?:it|that spell) (?:is|was) greater than ~'s power$", Options)) return new Condition(text, c => (c.Trigger?.Item?.ManaSpent.Count ?? 0) > c.Remember(c.Source).Power);
            if (Regex.IsMatch(text, "^(?:it's|~ is|that creature is) attacking the player with the most life or tied for most life$", Options))
                return new Condition(text, c => FindAttackedPlayer(c) is int id && c.State.GetPlayer(id).Life >= c.State.LivingPlayers.Max(o => o.Life));
            return null;
        }

        /// <summary>The player whom the creature attacks, or attacked last when it is gone (608.2h).</summary>
        private static int? FindAttackedPlayer(EffectContext c)
        {
            var attacker = c.Trigger?.Card ?? c.Source;
            var attack = c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == attacker.InstanceId);
            return attack != null ? attack.Target.PlayerId : c.Trigger?.Type == TriggerType.Attacks && !c.Trigger.IsCardStillThere ? c.Trigger.DoneTo : null;
        }

        // ---------------------------------------------------------------- Events

        private List<TriggerCondition> ParseMoreEvent(string text)
        {
            if (ParsePopularEvent(text) is List<TriggerCondition> popular) return popular;
            if (ParseThirdEvent(text) is List<TriggerCondition> third) return third;
            if ((ParseMechanicEvent(text) ?? ParseDungeonEvent(text)) is List<TriggerCondition> mechanic) return mechanic;
            var match = Regex.Match(text, "^you cycle ~$", Options);
            if (match.Success)
            {
                _scope.X = Amount.FromTrigger;
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Cycles, TriggerSubject.Source));
            }
            match = Regex.Match(text, "^you cycle(?<discard> or discard)? (?<what>a|another) card$", Options);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                var isOther = match.Groups["what"].Value.Equals("another", StringComparison.OrdinalIgnoreCase);
                // Cycling a card discards it, so "cycle or discard" is every discard.
                return One(new TriggerCondition(match.Groups["discard"].Success ? TriggerType.Discards : TriggerType.Cycles) { Player = Side.You, Fits = isOther ? (e, c) => e.Card != c.Source : (Func<TriggerEvent, EffectContext, bool>)null });
            }
            match = Regex.Match(text, "^(?<who>.+?) becomes untapped$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.BecomesUntapped, subject, cards));
            }
            match = Regex.Match(text, "^(?<who>.+?) enters tapped$", Options);
            if (match.Success && ParseEvent(match.Groups["who"].Value + " enters") is List<TriggerCondition> tapped)
            {
                foreach (var one in tapped)
                {
                    if (one.Type != TriggerType.EntersBattlefield) return null;
                    one.Fits = (e, _) => e.Card.IsTapped;
                }
                return tapped;
            }
            if (Regex.IsMatch(text, "^you play (?:a|another) land$", Options))
            {
                _scope.Mention(CardSet.TriggerCard);
                var isOther = text.Contains("another");
                return ParseRareEventOnce("you play a land", isOther);
            }
            match = Regex.Match(text, "^(?<who>you|an opponent|a player) activates? an ability(?: of (?<what>.+?))?(?<nomana> that isn't a mana ability|, if it isn't a mana ability)?$", Options);
            if (match.Success)
            {
                var filter = match.Groups["what"].Success ? ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options)) : null;
                if (match.Groups["what"].Success && filter == null) return null;
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                // Mana abilities count too, unless the card leaves them out.
                return new[] { TriggerType.ActivatesAbility, TriggerType.ActivatesManaAbility }.Take(match.Groups["nomana"].Success ? 1 : 2)
                    .Select(type => new TriggerCondition(type, filter == null ? TriggerSubject.Anything : TriggerSubject.Matching, filter)
                    {
                        Player = ParseSide(match.Groups["who"].Value),
                        // "A creature" is one on the battlefield, so cycling a creature card does not count.
                        Fits = filter == null ? (Func<TriggerEvent, EffectContext, bool>)null : (e, c) => e.IsFromBattlefield
                    }).ToList();
            }
            if (Regex.IsMatch(text, "^you commit a crime$", Options)) return One(new TriggerCondition(TriggerType.CommitsCrime) { Player = Side.You });
            match = Regex.Match(text, @"^you put one or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters on (?<who>.+)$", Options);
            if (match.Success)
            {
                var (on, permanents) = ParseSubject(match.Groups["who"].Value);
                if (on == TriggerSubject.Anything) return null;
                _scope.Mention(on == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                var type = match.Groups["type"].Success ? match.Groups["type"].Value : null;
                _scope.ThatMuch = CountersPlaced(type);
                return One(new TriggerCondition(TriggerType.CounterPlaced, on, permanents) { CounterType = type, IsOncePerMoment = true, Fits = (e, c) => e.DoneBy == c.ControllerId });
            }
            match = Regex.Match(text, "^(?<who>.+?) deals (?<kind>combat |noncombat )?damage to (?<whom>you|an opponent|a player)$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything && !match.Groups["who"].Value.StartsWith("a source", StringComparison.OrdinalIgnoreCase)) return null;
                if (match.Groups["who"].Value.StartsWith("a source", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(match.Groups["who"].Value, "^a source(?: you control| an opponent controls)?$", Options)) return null;
                var side = match.Groups["who"].Value.Contains("you control") ? Side.You : match.Groups["who"].Value.Contains("opponent controls") ? Side.Opponent : Side.Any;
                var isSource = subject == TriggerSubject.Anything;
                var isCombat = match.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase);
                var isOther = match.Groups["kind"].Value.StartsWith("non", StringComparison.OrdinalIgnoreCase);
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                // "A source an opponent controls deals damage to you, that player ...": the opponent.
                _scope.ThatPlayer = match.Groups["whom"].Value == "you" ? PlayerSet.ControllerOf(CardSet.TriggerCard) : PlayerSet.TriggerPlayer;
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(isCombat ? TriggerType.DealsCombatDamage : TriggerType.DealsDamage, subject, cards)
                {
                    OnlyToPlayers = true, Player = match.Groups["whom"].Value == "you" ? Side.You : match.Groups["whom"].Value == "an opponent" ? Side.Opponent : Side.Any,
                    Fits = (e, c) => !(isOther && e.IsCombatDamage) && (!isSource || side == Side.Any || (e.Snapshot.ControllerId == c.ControllerId) == (side == Side.You))
                });
            }
            match = Regex.Match(text, "^(?<who>.+?) (?:dies or is put into exile(?: from the battlefield)?|is put into a graveyard or exile from the battlefield)$", Options);
            if (match.Success) return ParseLeavingFor(match.Groups["who"].Value, z => z == ZoneType.Graveyard || z == ZoneType.Exile);
            match = Regex.Match(text, "^(?<who>.+?) is (?:put into exile|exiled) from the battlefield$", Options);
            if (match.Success) return ParseLeavingFor(match.Groups["who"].Value, z => z == ZoneType.Exile);
            match = Regex.Match(text, "^(?<who>you|an opponent|a player) casts? (?<what>an? .*?spells?) from (?<zone>exile|(?:your|their) graveyard|anywhere other than (?:your|their) hand)$", Options);
            if (match.Success && ParseEvent($"{match.Groups["who"].Value} cast{(match.Groups["who"].Value == "you" ? "" : "s")} {match.Groups["what"].Value}") is List<TriggerCondition> casts)
            {
                var zone = match.Groups["zone"].Value.ToLowerInvariant();
                foreach (var one in casts)
                {
                    if (one.Fits != null) return null;
                    one.Fits = (e, _) => e.Item != null && (zone == "exile" ? e.Item.CastFrom == ZoneType.Exile : zone.EndsWith("graveyard", StringComparison.Ordinal) ? e.Item.CastFrom == ZoneType.Graveyard : e.Item.CastFrom != ZoneType.Hand);
                }
                return casts;
            }
            match = Regex.Match(text, "^one or more (?<what>.*?creatures) attack$", Options);
            if (match.Success) return null;
            match = Regex.Match(text, "^~ is put into a graveyard from anywhere$", Options);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.PutIntoGraveyard, TriggerSubject.Source));
            }
            return null;
        }

        private List<TriggerCondition> ParseRareEventOnce(string text, bool isOther)
        {
            if (!isOther) return null;
            var found = ParseEvent(text);
            if (found == null) return null;
            foreach (var one in found) one.Fits = (e, c) => e.Card != c.Source;
            return found;
        }

        private List<TriggerCondition> ParseLeavingFor(string who, Func<ZoneType?, bool> fits)
        {
            var (subject, cards) = ParseSubject(who);
            if (subject == TriggerSubject.Anything) return null;
            _scope.Mention(CardSet.TriggerCard);
            if (subject == TriggerSubject.Source) _scope.This = CardSet.TriggerCard;
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            return One(new TriggerCondition(TriggerType.LeavesBattlefield, subject, cards) { Fits = (e, _) => fits(e.MovesTo) });
        }

        // ---------------------------------------------------------------- Rules and looks

        private static readonly StaticRule[] MoreStaticRules =
        {
            new StaticRule("each opponent can cast spells only any time they could cast a sorcery", (p, m) => Only(m, new RuleChange(RuleType.OnlySorceryTiming) { Player = Side.Opponent })),
            new StaticRule("players can cast spells only any time they could cast a sorcery|each player can cast spells only any time they could cast a sorcery", (p, m) => Only(m, new RuleChange(RuleType.OnlySorceryTiming))),
            new StaticRule("you, planeswalkers you control, and other creatures you control have hexproof", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = Keyword.Hexproof } },
                new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Matching, Change = new Modification { Keywords = new[] { Keyword.Hexproof } },
                    Cards = new CardFilter("planeswalkers and other creatures you control") { Side = Side.You, Where = (card, c) => card.IsPlaneswalker || (card.IsCreature && card != c.Source) }
                }
            }),
            new StaticRule("your maximum hand size is increased by (?<n>#)", (p, m) => new[] { new StaticAbility(m.Value) { MaximumHandSize = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) } }),
            new StaticRule("(?<who>each opponent|your)(?:'s)? maximum hand size is reduced by (?<n>#)", (p, m) => new[]
            {
                new StaticAbility(m.Value) { MaximumHandSize = -ParseWord(m.Groups["n"].Value.ToLowerInvariant()), HandSizeOf = m.Groups["who"].Value.StartsWith("each", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.You }
            }),
            new StaticRule("if an opponent would mill one or more cards, they mill (?:that many cards plus (?<n>#)|(?<twice>twice that many cards)) instead", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    Replacement = new ReplacementEffect(ReplacementType.Mill) { Player = Side.Opponent, Times = m.Groups["twice"].Success ? 2 : 1, Plus = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 0 }
                }
            }),
            new StaticRule(@"if you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on that permanent or player instead", (p, m) => ChangeCounters(m, Side.You, 2, 0)),
            new StaticRule(@"if you would put one or more counters on a creature or planeswalker you control or on yourself, put that many plus one of each of those kinds of counters on that permanent or player instead", (p, m) =>
            {
                var rules = ChangeCounters(m, Side.You, 1, 1);
                rules[0].Replacement.Cards = new CardFilter("creature or planeswalker you control", "Creature", "Planeswalker") { Side = Side.You };
                return rules;
            }),
            new StaticRule(@"if an opponent would put one or more counters on a permanent or player, they put half that many of each of those kinds of counters on that permanent or player instead, rounded down", (p, m) =>
            {
                var rules = ChangeCounters(m, Side.Opponent, 1, 0);
                rules[0].Replacement.IsHalved = true;
                return rules;
            }),
            new StaticRule("if a triggered ability of (?:an? )?(?<what>[^,.]+?) triggers, (?:it|that ability) triggers an additional time", (p, m) =>
            {
                var filter = p.ParseRuleCards(m.Groups["what"].Value);
                return filter == null ? null : new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = filter } } };
            }),
            new StaticRule("(?<what>nonbasic lands|enchanted land|enchanted permanent) (?:are|is) (?:an? )?(?<colorless>colorless )?(?<type>Plains|Islands?|Swamps?|Mountains?|Forests?)(?<land> land)?", (p, m) =>
            {
                var type = ParseType(m.Groups["type"].Value);
                var (subject, cards) = p.ParseSubject(m.Groups["what"].Value);
                if (type == null || subject == TriggerSubject.Anything || m.Groups["what"].Value.Contains("permanent") != m.Groups["land"].Success) return null;
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = subject, Cards = cards, Change = new Modification
                        {
                            SetsLandTypes = true, ReplacesTypes = m.Groups["land"].Success,
                            AddTypes = m.Groups["land"].Success ? new[] { "Land", type } : new[] { type }, SetColors = m.Groups["colorless"].Success ? new ManaType[0] : null
                        }
                    }
                };
            }),
            new StaticRule("(?:each )?(?<what>.+?) (?:is|are) (?<how>all colors|colorless)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["what"].Value);
                return subject == TriggerSubject.Anything ? null : new[]
                {
                    new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { SetColors = m.Groups["how"].Value.StartsWith("all", StringComparison.OrdinalIgnoreCase) ? new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G } : new ManaType[0] } }
                };
            }),
            new StaticRule("(?<what>.+?) (?:has|have) base (?<stat>power|toughness) (?<n>\\d+)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["what"].Value);
                var n = int.Parse(m.Groups["n"].Value);
                return subject == TriggerSubject.Anything ? null : new[]
                {
                    new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = m.Groups["stat"].Value == "power" ? new Modification { SetPower = n } : new Modification { SetToughness = n } }
                };
            }),
            new StaticRule("each spell costs (?<cost>MANA) more to cast except during its controller's turn", (p, m) => new[]
            {
                new StaticAbility(m.Value) { CostChange = new CostChange(new CardFilter("spells"), Side.Any, null, ManaCost.Parse(m.Groups["cost"].Value)) { Applies = (c, player, _) => c.State.ActivePlayerId != player.PlayerId } }
            }),
            new StaticRule("the first (?<what>[^,]*?spell(?: with [a-z]+)?) you cast (?<when>each turn|during each of your turns) costs (?<cost>MANA) less to cast", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                var cost = ManaCost.Parse(m.Groups["cost"].Value);
                if (noun == null || !noun.IsSpell || !cost.IsSupported || cost.XCount > 0) return null;
                var onlyOwn = m.Groups["when"].Value.StartsWith("during", StringComparison.OrdinalIgnoreCase);
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        CostChange = new CostChange(noun.Filter, Side.You, cost, null)
                        {
                            Applies = (c, player, _) => (!onlyOwn || c.State.ActivePlayerId == player.PlayerId) && !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == player.PlayerId && noun.Filter.MatchesSnapshot(e.Snapshot, c))
                        }
                    }
                };
            }),
            new StaticRule("(?<what>.+?)(?<who> you cast| your opponents cast|) costs? (?<cost>MANA) (?<how>less|more) to cast for each (?<each>.+)", (p, m) =>
            {
                var cost = ManaCost.Parse(m.Groups["cost"].Value);
                // "Angel spells and Human spells you cast"
                var nouns = p.ParseSpellNouns(m.Groups["what"].Value, "");
                var times = p.ParseCount(m.Groups["each"].Value);
                if (nouns.Any(n => n == null || !n.IsSpell) || times == null || !cost.IsSupported || cost.XCount > 0 || m.Groups["what"].Value == "~") return null;
                var spells = nouns.Count == 1 ? nouns[0].Filter : new CardFilter(m.Groups["what"].Value) { Where = (card, c) => nouns.Any(n => n.Filter.Matches(card, c)) };
                var isLess = m.Groups["how"].Value == "less";
                var who = m.Groups["who"].Value.Contains("you cast") ? Side.You : m.Groups["who"].Length > 0 ? Side.Opponent : Side.Any;
                return new[] { new StaticAbility(m.Value) { CostChange = new CostChange(spells, who, isLess ? cost : null, isLess ? null : cost) { Times = times } } };
            }),
            new StaticRule("(?:each )?(?<what>.+?) enters? with (?:a number of additional|an additional) (?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|them) (?:equal to (?<x>.+?)|for each (?<each>.+?))(?: and as an? (?<also>[A-Z][a-z]+) in addition to its other types)?", (p, m) =>
            {
                var filter = m.Groups["what"].Value == "~" ? null : p.ParsePermanents(m.Groups["what"].Value);
                // What enters at the same moment is never counted, with or without the word "already" (614.12).
                var amount = filter == null ? null : m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : p.ParseCount(m.Groups["each"].Value.Replace(" you already control", " you control"));
                if (amount == null) return null;
                var also = m.Groups["also"].Success ? ParseType(m.Groups["also"].Value) : null;
                if (m.Groups["also"].Success && also == null) return null;
                return new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = filter, CounterType = m.Groups["type"].Value, Amount = amount, AddsTypes = also == null ? null : new[] { also } } } };
            }),
            new StaticRule("if one or more (?<what>(?:[a-z]+ )?creature|artifact) tokens would be created under your control, (?:that many (?<instead>.+? tokens?(?: with [a-z ]+)?) are created instead|those tokens plus an additional (?<extra>.+? tokens?(?: with [a-z ]+)?) are created instead)", (p, m) =>
            {
                var text = m.Groups["instead"].Success ? m.Groups["instead"].Value : m.Groups["extra"].Value;
                var token = p.ParseTokenDefinition(text);
                if (token == null || (m.Groups["instead"].Success && m.Groups["what"].Value != "creature") || (m.Groups["extra"].Success && m.Groups["what"].Value != "artifact")) return null;
                var replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You };
                if (m.Groups["instead"].Success) replacement.InsteadToken = token(null);
                else (replacement.ExtraToken, replacement.OnlyWithTokensOf) = (token(null), "Artifact");
                return new[] { new StaticAbility(m.Value) { Replacement = replacement } };
            }),
            new StaticRule("if an? (?<what>.+?) entering or leaving(?: the battlefield)? causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time", (p, m) =>
            {
                var kinds = Regex.Split(m.Groups["what"].Value, " or an? ", Options).Select(p.ParsePermanents).ToList();
                if (kinds.Contains(null)) return null;
                var by = new CardFilter(m.Groups["what"].Value) { Where = (card, c) => kinds.Any(k => k.Matches(card, c)) };
                return new[] { TriggerType.EntersBattlefield, TriggerType.LeavesBattlefield }.Select(cause => new StaticAbility(m.Value)
                {
                    Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = new CardFilter("permanents you control") { Side = Side.You }, Cause = cause, CausedBy = by }
                }).ToArray();
            }),
            new StaticRule("if a player would gain life, that player gains no life instead", (p, m) => Only(m, new RuleChange(RuleType.CannotGainLife) { IsInstead = true }))
        };

        private static StaticAbility[] ChangeCounters(Match m, Side who, int times, int plus) => new[]
        {
            new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Player = who, Times = times, Plus = plus, IsAboutWhoPuts = true, IncludesPlayers = true } }
        };

        private StaticAbility ParseMoreModification(string text, string line)
        {
            if (ParseIsCreature(text, line) is StaticAbility creature) return creature;
            var match = Regex.Match(text, "^(?<rest>.+?),? and is goaded$|^(?<who>[^,]+?) (?:is|are) goaded$", Options);
            if (match.Success)
            {
                var ability = match.Groups["rest"].Success ? ParseModification(match.Groups["rest"].Value.Replace(", has ", " and has "), line) : new StaticAbility(line) { Change = new Modification() };
                if (ability == null) return null;
                if (match.Groups["who"].Success)
                {
                    (ability.AppliesTo, ability.Cards) = ParseSubject(match.Groups["who"].Value);
                    if (ability.AppliesTo == TriggerSubject.Anything) return null;
                }
                ability.Change.Goads = true;
                return ability;
            }
            match = Regex.Match(text, "^(?<what>.+? can't (?:attack or block|attack|block)) unless (?<if>.+)$", Options);
            if (match.Success)
            {
                var ability = ParseOneModification(match.Groups["what"].Value, line);
                var condition = ability == null || ability.Condition != null || Regex.IsMatch(match.Groups["if"].Value, "defending player|pays", Options) ? null : ParseCondition(match.Groups["if"].Value);
                if (condition == null) return null;
                ability.Condition = condition.Not;
                return ability;
            }
            if (ParseFamilyModification(text, line) is StaticAbility family) return family;
            match = Regex.Match(text, "^(?<who>[^,.]+?) loses? (?<keywords>[a-z ]+?) and can't have or gain (?<same>[a-z ]+)$", Options);
            if (match.Success && match.Groups["keywords"].Value == match.Groups["same"].Value && ParseKeywords(match.Groups["keywords"].Value) is string[] lost)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                return subject == TriggerSubject.Anything ? null : new StaticAbility(line) { AppliesTo = subject, Cards = cards, Change = new Modification { RemoveKeywords = lost, RemovesForGood = true } };
            }
            return null;
        }

        private bool TryMoreLines(string line)
        {
            if (TryCastOnly(line) || TryMechanicLines(line) || TryPopularLines(line) || TryExhaust(line) || TryDesignationLine(line) || TryFaceDownLine(line) || TryAlternateLine(line) || TryFamilyLine(line) || TryStapleLine(line) || TryTailLine(line) || TryLateLine(line) || TryLateMechanicLine(line) || TryOtherLine(line) || TryWiderLine(line) || TryNearLine(line)) return true;
            // Spells whose text has "the sacrificed creature" for what they cost.
            if (_isSpell && _behavior.AdditionalCost?.Sacrifice != null && _behavior.AdditionalCost.SacrificeCount == 1) _scope.Sacrificed = CardSet.Sacrificed;
            return false;
        }
    }
}

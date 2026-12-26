using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Wordings that a few cards share: when something may be done, an opponent that is chosen without a target, an
    // amount of mana that is chosen while an ability resolves, bolster and time travel.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Only then

        private static readonly Regex OnlyThen = new Regex(@" Activate only (?:during (?<when>[^.]+)|(?<when>(?:before|after) [^.]+))\.", Options);
        private static readonly Regex CastOnly = new Regex(@"^Cast ~ only (?:during )?(?<when>[^.]+)\.$", Options);

        private static Condition SorceryTime => new Condition("it is a time to cast a sorcery", c => ActionRules.IsSorceryTime(c.State, c.Controller));

        /// <summary>What follows "only during", with an optional "and only if ...". Null if it is not understood.</summary>
        private Condition ParseTiming(string text)
        {
            var more = Regex.Match(text, "^(?<when>.+?) and only if (?<if>.+)$", Options);
            if (more.Success)
            {
                var time = ParseTiming(more.Groups["when"].Value);
                var condition = time == null ? null : ParseCondition(more.Groups["if"].Value);
                return condition == null ? null : And(time, condition);
            }
            Condition When(Func<GameState, bool, bool> isThen) => new Condition((text.StartsWith("before", StringComparison.OrdinalIgnoreCase) ? "it is " : "it is during ") + text, c => isThen(c.State, c.State.ActivePlayerId == c.ControllerId));
            switch (text.ToLowerInvariant())
            {
                case "your turn": return When((s, isYours) => isYours);
                case "an opponent's turn": return When((s, isYours) => !isYours);
                case "your upkeep": return When((s, isYours) => isYours && s.Step == TurnStep.Upkeep);
                case "your end step": return When((s, isYours) => isYours && s.Step == TurnStep.EndStep);
                case "combat": return When((s, isYours) => s.Step.IsCombat());
                case "combat on your turn": return When((s, isYours) => isYours && s.Step.IsCombat());
                case "combat on an opponent's turn": return When((s, isYours) => !isYours && s.Step.IsCombat());
                case "the declare attackers step": return When((s, _) => s.Step == TurnStep.DeclareAttackers);
                case "the declare blockers step on an opponent's turn": return When((s, isYours) => !isYours && s.Step == TurnStep.DeclareBlockers);
                case "the end of combat step": return When((s, isYours) => s.Step == TurnStep.EndOfCombat);
                case "your turn, before attackers are declared": return When((s, isYours) => isYours && IsStillBefore(s, TurnStep.DeclareAttackers));
                case "before attackers are declared": return When((s, isYours) => IsStillBefore(s, TurnStep.DeclareAttackers));
                case "before the combat damage step": return When((s, isYours) => IsStillBefore(s, TurnStep.FirstStrikeDamage));
                case "before combat or during combat before blockers are declared": return When((s, isYours) => IsStillBefore(s, TurnStep.DeclareBlockers));
                default: return FindTime(text) is Func<GameState, bool, bool> isThen ? When(isThen) : null;
            }
        }

        private static readonly Regex TimeInParts = new Regex("^(?:(?<what>combat|the declare attackers step|the declare blockers step|the end of combat step|any upkeep step|(?<whose>your|an opponent's) (?<part>turn|upkeep|end step|declare attackers step))" +
            "(?: on (?<turn>your|an opponent's) turn)?)?(?:,? ?(?<how>before|after) (?<point>attackers are declared|blockers are declared|combat|the combat damage step|their upkeep step))?$", Options);

        /// <summary>"Combat on your turn before blockers are declared", put together from its parts (506.8). Null if it is something else.</summary>
        private static Func<GameState, bool, bool> FindTime(string text)
        {
            var match = TimeInParts.Match(text);
            if (!match.Success || text.Length == 0) return null;
            bool Says(string group, string words) => match.Groups[group].Value.Equals(words, StringComparison.OrdinalIgnoreCase);
            var whose = match.Groups["whose"].Success ? "whose" : "turn";
            var isYours = match.Groups[whose].Success ? Says(whose, "your") : (bool?)null;
            var isCombat = Says("what", "combat");
            var step = Says("what", "the declare attackers step") || Says("part", "declare attackers step") ? TurnStep.DeclareAttackers : Says("what", "the declare blockers step") ? TurnStep.DeclareBlockers
                : Says("what", "the end of combat step") ? TurnStep.EndOfCombat : Says("what", "any upkeep step") || Says("part", "upkeep") ? TurnStep.Upkeep : Says("part", "end step") ? TurnStep.EndStep : (TurnStep?)null;
            var limit = match.Groups["how"].Success ? FindTimeLimit(Says("how", "before"), match.Groups["point"].Value.ToLowerInvariant(), isCombat) : (_ => true);
            return limit == null ? null : (Func<GameState, bool, bool>)((s, isYourTurn) => (isYours == null || isYours == isYourTurn) && (!isCombat || s.Step.IsCombat()) && (step == null || s.Step == step) && limit(s));
        }

        /// <param name="isBefore">False for "after".</param>
        /// <param name="point">What happens then, such as "blockers are declared".</param>
        /// <param name="isInCombat">For "during combat before ...": it can be any combat phase of the turn (506.8c).</param>
        private static Func<GameState, bool> FindTimeLimit(bool isBefore, string point, bool isInCombat)
        {
            if (point == "their upkeep step") return isBefore ? (Func<GameState, bool>)null : s => s.Step > TurnStep.Upkeep;
            var step = point.StartsWith("attackers", StringComparison.Ordinal) ? TurnStep.DeclareAttackers : point.StartsWith("blockers", StringComparison.Ordinal) ? TurnStep.DeclareBlockers
                : point == "combat" ? TurnStep.BeginningOfCombat : TurnStep.FirstStrikeDamage;
            if (isBefore) return isInCombat ? (Func<GameState, bool>)(s => s.Step < step) : s => IsStillBefore(s, step);
            // Without attackers there is no moment at which blockers are declared (506.8f).
            if (isInCombat) return point.EndsWith("declared", StringComparison.Ordinal) ? s => s.Step >= step && (step == TurnStep.DeclareAttackers || s.Combat != null) : (Func<GameState, bool>)null;
            return point == "combat" ? s => s.CombatsThisTurn > 1 || (s.CombatsThisTurn == 1 && s.Step > TurnStep.EndOfCombat) : (Func<GameState, bool>)null;
        }

        /// <summary>Only the first combat phase of a turn counts (506.8d).</summary>
        private static bool IsStillBefore(GameState state, TurnStep step) => state.Step < step && (state.CombatsThisTurn == 0 || (state.CombatsThisTurn == 1 && state.Step.IsCombat()));

        private bool TryCastOnly(string line)
        {
            var match = CastOnly.Match(line);
            var text = match.Groups["when"].Value;
            var when = !match.Success ? null : text.StartsWith("if ", StringComparison.OrdinalIgnoreCase) ? ParseCondition(text.Substring(3)) : ParseTiming(text);
            if (when == null) return false;
            _behavior.CastOnlyIf = And(_behavior.CastOnlyIf, when);
            return true;
        }

        // ---------------------------------------------------------------- After mana

        private static readonly Regex CounterAfterMana = new Regex(@"^Put an? (?<type>[a-z]+) counter on (?:~|it)\.$", Options);
        private static readonly Regex CounterBeforeMana = new Regex(@"^(?<put>Put an? (?<type>[a-z]+) counter on ~\.) (?<add>Add X mana [^.]+, where X is the number of \k<type> counters on ~)\.$", Options);
        private static readonly Regex OtherAfterMana = new Regex(@"^(?:Draw a card|You get (?:an?|one|two|three) rad counters?|Roll a d\d+|Each player loses \d+ life|Each opponent gains \d+ life|If you control [^.]+, you gain \d+ life|When you next cast an? [^,.]+? spell this turn, that [a-z]+ enters with [^.]+)\.$", Options);

        /// <summary>
        /// "{T}: Put a charge counter on this artifact. Add X mana of any one color, where X is the number of charge counters on this artifact." The new
        /// counter counts already, so this is the same as if it was put there after the mana, and X was as much more.
        /// </summary>
        private bool TryManaAfterCounter(Cost cost, string costText, string text, Condition condition)
        {
            var match = CounterBeforeMana.Match(text);
            if (!match.Success) return false;
            var (start, type) = (_behavior.ManaOptions.Count, match.Groups["type"].Value.ToLowerInvariant());
            if (!TryManaAbility(cost, costText, $"{match.Groups["add"].Value}. {match.Groups["put"].Value}", condition)) return false;
            foreach (var option in _behavior.ManaOptions.Skip(start))
            {
                option.CountOf = new Amount($"the {type} counters on ~ and the new one", c => c.Source.GetCounters(type) + GameEngine.CountNewCounters(c.State, c.Source, type, 1, c.ControllerId));
            }
            return true;
        }

        /// <summary>What a mana ability does besides making mana. Only things for which nobody has to be asked.</summary>
        private static readonly Regex AfterMakingMana = new Regex("^When you do, (?<then>.+)$", Options);

        private Effect ParseAfterMana(string sentence)
        {
            if (_isSeldom && Regex.IsMatch(sentence, "^When you next cast ", Options)) return ParseSentence(sentence);
            // The ability that this sets off uses the stack, even though the mana does not (603.12).
            if (_isSeldom && AfterMakingMana.Match(sentence) is { Success: true } done) return ParseWhenYouDo(Wording.Capitalize(done.Groups["then"].Value));
            if (_isLast && Regex.IsMatch(sentence, @"^~ becomes that color until end of turn\.$", Options)) return new ChangeUntilEot(CardSet.Source, c => new Modification { SetColors = c.ManaMade.Where(t => t != ManaType.C).Distinct().ToArray() });
            if (!CounterAfterMana.IsMatch(sentence) && !OtherAfterMana.IsMatch(sentence) && !(_isSeldom && LateAfterMana.IsMatch(sentence))) return null;
            _scope.It = CardSet.Source;
            return ParseSentence(sentence);
        }

        // ---------------------------------------------------------------- X of the spell, and X that is paid

        private static readonly Regex SpellWithX = new Regex(@"^Whenever you cast [^,.]*\bspell with \{X\} in its mana cost\b", Options);

        /// <summary>For "whenever you cast a spell with {X} in its mana cost": the X that was chosen for that spell.</summary>
        private static Amount XOfTheSpell => new Amount("X of that spell", c => c.Trigger?.Item?.X ?? 0);

        /// <summary>"... When you do, ..."</summary>
        private static Effect WhenDone(Effect first, WhenYouDo then) => first is AddCounters counters ? new WhenCountersArePut(counters, then) : (Effect)new IfYouDo(first, then);

        /// <summary>What follows "when you do": an ability of its own, which chooses its targets then.</summary>
        /// <param name="kept">What "that creature" still means, if the first part has targets.</param>
        private WhenYouDo ParseWhenYouDo(string text, CardSet kept = null)
        {
            var outer = _scope;
            _scope = outer.Copy();
            _scope.Targets.Clear();
            _scope.IsAfterDoing = true;
            // Targets of the first part cannot be mentioned by number any more.
            if (outer.Targets.Count > 0) _scope.Mention(kept);
            var onlyIf = OnlyIfSo.Match(text);
            var condition = onlyIf.Success ? ParseCondition(onlyIf.Groups["if"].Value) : null;
            var then = onlyIf.Success && condition == null ? null : ParseEffect(onlyIf.Success ? onlyIf.Groups["then"].Value : text);
            var targets = _scope.Targets.ToArray();
            // An X that the second part explains itself is no question for the first one.
            var usesX = _scope.UsesX && _scope.X == outer.X;
            // "Except it has this ability" is about the whole ability, and not only about what follows "when you do".
            outer.KeepsThisAbility = outer.KeepsThisAbility ?? _scope.KeepsThisAbility;
            _scope = outer;
            _scope.UsesX |= usesX;
            return then == null ? null : new WhenYouDo("When you do, " + text, new Mode(text, then, targets)) { Condition = condition };
        }

        /// <summary>"When you do, if it has four or more quest counters on it, ...": the "if" is about all that follows (603.4).</summary>
        private static readonly Regex OnlyIfSo = new Regex("^if (?<if>[^,.]+), (?<then>.+)$", Options | RegexOptions.Singleline);

        private static readonly Rule[] SmallPassages =
        {
            // X is chosen together with the target, so it is what the target is worth.
            new Rule(@"You may pay \{X\}\. If you do, (?<then>[^.]*\btarget [^.]*?) with mana value X(?<rest>[^.]*)\.", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                var then = p.ParseSentence(m.Groups["then"].Value + m.Groups["rest"].Value);
                return then == null || p._scope.Targets.Count != index + 1 ? null : new Script(c => SeldomPlays.PayWhatItIsWorth(c, CardSet.Target(index), then));
            }),
            new Rule(@"You may pay (?<cost>\{X\}(?:\{[WUBRGC\d]\})*)\. (?<how>If|When) you do, (?<then>.+)", (p, m) =>
            {
                var before = (p._scope.X, p._scope.UsesX);
                p._scope.X = Amount.X;
                var isWhen = m.Groups["how"].Value.Equals("When", StringComparison.OrdinalIgnoreCase);
                var then = isWhen ? p.ParseWhenYouDo(m.Groups["then"].Value) : p.ParseEffect(m.Groups["then"].Value);
                var usesX = p._scope.UsesX || (!isWhen && Regex.IsMatch(m.Groups["then"].Value, @"\bX\b"));
                (p._scope.X, p._scope.UsesX) = before;
                return then == null || !usesX ? null : new PayAnyX(m.Groups["cost"].Value, then) { AllowsZero = Regex.IsMatch(m.Groups["then"].Value, @"\bmana value X\b") };
            }),
            new Rule(@"Scry X, where X is (?<x>[^.,]+), then (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var scry = p.ParseSentence($"scry X, where X is {m.Groups["x"].Value}");
                var then = scry == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Sequence(scry, then));
            }),
            new Rule(@"Choose an opponent(?<random> at random)?(?: who (?<who>[^.]+))?\. (?<then>.+)", (p, m) =>
            {
                var before = p._scope.ThatPlayer;
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                var who = m.Groups["who"].Success ? p.ParsePlayersWho("each opponent who " + m.Groups["who"].Value) : PlayerSet.Opponents;
                var then = who == null ? null : p.ParseEffect(m.Groups["then"].Value);
                p._scope.ThatPlayer = before;
                return then == null ? null : new Sequence(new ChooseOpponent(who, m.Groups["random"].Success), then);
            }),
            new Rule(@"If (?:that|the) (?:player|opponent) has more cards in hand than you, draw cards equal to the difference\.", (p, m) =>
            {
                var who = p.ParsePlayers("that player");
                return who == null ? null : new DrawCards(PlayerSet.You, new Amount("the difference", c => Math.Max(0, who.Find(c).Sum(o => o.Hand.Count) - c.Controller.Hand.Count)));
            }),
            new Rule(@"Choose one of them\. (?<then>.+)", (p, m) =>
            {
                if (p._scope.It?.Text != CardSet.Selected.Text) return null;
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ChooseCards(PlayerSet.You, new CardFilter("card"), ZoneType.Exile, 1) { IsFromSelected = true }, then);
            })
        };

        // ---------------------------------------------------------------- Keyword actions

        private static readonly Regex Bolster = new Regex(@"^bolster (?<n>X|\d+)$", Options);
        private static readonly Regex TimeTravels = new Regex(@"^time travel(?<more>, then time travel| twice| three times)?$", Options);

        private Effect ParseSmallClause(string text)
        {
            var match = Bolster.Match(text);
            if (match.Success)
            {
                var count = ParseNumber(match.Groups["n"].Value);
                _scope.Mention(CardSet.Selected);
                return count == null ? null : new Sequence(new ChooseWeakest(), new AddCounters(CardSet.Selected, CounterType.PlusOnePlusOne, count));
            }
            match = TimeTravels.Match(text);
            if (match.Success)
            {
                var times = !match.Groups["more"].Success ? 1 : match.Groups["more"].Value.Contains("three") ? 3 : 2;
                return new Sequence(Enumerable.Range(0, times).Select(_ => (Effect)new TimeTravel()).ToArray());
            }
            return null;
        }
    }
}

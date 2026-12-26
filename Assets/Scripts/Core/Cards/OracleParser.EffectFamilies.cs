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
    // Whole families of effects: coins and dice, what something becomes, and copies of the next spell.
    internal sealed partial class OracleParser
    {
        // A sentence, in which a quoted ability may have full stops of its own.
        private const string Whole = @"(?:[^.""]|""[^""]*"")+";
        private const string End = @"(?:\.|(?<=\.""))";

        /// <summary>The results of a die are lines of their own, but belong to the roll before them: "1—9 | ...", "15+ | ...", "2 — ..." and "1 or 2 — ...".</summary>
        private static readonly Regex DieRow = new Regex(@"^(?<from>\d+)(?:(?:[—–-]| or )(?<to>\d+)|(?<more>\+))? (?:\||—) (?<text>.+)$", Options);

        private static readonly Regex OneMoreCopy = new Regex(@"(?<copy>\bcopy (?:that spell|that ability|that spell or ability|it)\b[^."",]*)\. You may choose (?:a )?new targets? for (?<which>the cop(?:y|ies)|that copy)\.", Options);

        /// <summary>"Copy that spell. You may choose new targets for the copy." in one sentence.</summary>
        private static string JoinCopySentences(string line) => OneMoreCopy.Replace(line, m => $"{m.Groups["copy"].Value} and you may choose new targets for {m.Groups["which"].Value}.");

        private static readonly Rule[] FamilyPassages =
        {
            new Rule($@"Flip a coin\. If you win the flip, (?<win>{Whole}){End}(?: (?:If you lose the flip|Otherwise), (?<lose>{Whole}){End})?(?<rest>.*)", (p, m) => p.ParseFlip(m, "win", "lose")),
            new Rule($@"Flip a coin\. If you lose the flip, (?<lose>{Whole}){End}(?: (?:If you win the flip|Otherwise), (?<win>{Whole}){End})?(?<rest>.*)", (p, m) => p.ParseFlip(m, "win", "lose")),
            new Rule($@"Flip (?<how>#) coins\. For each flip you (?<first>win|lose), (?<one>{Whole}){End}(?: For each flip you (?<second>win|lose), (?<two>{Whole}){End})?(?<rest>.*)", (p, m) => p.ParseFlips(m, p.ParseNumber(m.Groups["how"].Value))),
            new Rule($@"Flip a coin until you lose a flip\. For each flip you (?<first>win|won), (?<one>{Whole}){End}(?<rest>.*)", (p, m) => p.ParseFlips(m, null)),
            new Rule(@"Roll (?<n>an?|#) (?:d(?<sides>\d+)|(?<six>six-sided (?:die|dice)))\.(?<table>\n[\s\S]+)", (p, m) =>
            {
                var roll = p.ParseRoll(m);
                var table = roll == null ? null : p.ParseDieTable(m.Groups["table"].Value);
                return table == null ? null : new Sequence(roll, table);
            }),
            new Rule(@"Roll (?<n>an?|#)(?<x>) (?:d(?<sides>\d+)|(?<six>six-sided (?:die|dice)))(?:, where X is (?<what>[^.]+))?(?:\.| and)(?<rest> .+)", (p, m) => p.Then(m, p.ParseRoll(m))),
            new Rule($@"For each (?<kind>even|odd|different) result, (?<then>{Whole}){End}(?<rest>.*)", (p, m) =>
            {
                if (!p._scope.HasRolled) return null;
                var kind = m.Groups["kind"].Value.ToLowerInvariant();
                var count = new Amount($"{kind} results", c => kind == "different" ? c.DieResults.Distinct().Count() : c.DieResults.Count(n => n % 2 == (kind == "odd" ? 1 : 0)));
                var (then, isTogether) = p.ParseForEach(() => p.ParseSentence(m.Groups["then"].Value), count);
                return then == null ? null : p.Then(m, new ForEachResult(count, then) { IsTogether = isTogether });
            }),
            // "Until end of turn, ~ becomes a 3/2 Goblin creature with "...". It's still a land."
            new Rule($@"(?<first>{Whole}?\b(?:becomes?|is|are)\b{Whole}){End} (?:It's|They're) still (?:an? )?(?<type>land|artifact|enchantment)s?\.(?<rest>.*)", (p, m) =>
            {
                p._scope.StaysWhatItWas = true;
                var first = p.ParseSentence(m.Groups["first"].Value);
                p._scope.StaysWhatItWas = false;
                return p.Then(m, first);
            }),
            new Rule($@"If you don't put (?:the|that) card into your hand, you may put it into your graveyard\.(?<rest>.*)", (p, m) =>
                p._scope.It == null ? null : p.Then(m, p.MayPutIntoGraveyard(p._scope.It))),
            new Rule($@"Otherwise, you may put it into your graveyard\.(?<rest>.*)", (p, m) =>
                p._scope.It == null ? null : p.Then(m, p.MayPutIntoGraveyard(p._scope.It)))
        };

        /// <summary>Only a card that is still where it was looked at.</summary>
        private Effect MayPutIntoGraveyard(CardSet card)
        {
            var onTop = new CardSet("that card", c => card.Find(c).Where(o => o.Zone == ZoneType.Library));
            return new Conditional(new Condition("it is still on top", c => onTop.Find(c).Any()), new OptionalMay("Put it into your graveyard?", new MoveToZone(onTop, ZoneType.Graveyard)));
        }

        // ---------------------------------------------------------------- Coins and dice

        private Effect ParseFlip(Match m, string win, string lose)
        {
            var (it, that) = (_scope.It, _scope.That);
            Effect Read(string group)
            {
                (_scope.It, _scope.That) = (it, that);
                return m.Groups[group].Success ? ParseEffect(m.Groups[group].Value + ".") : null;
            }
            var (won, lost) = (Read(win), Read(lose));
            if ((m.Groups[win].Success && won == null) || (m.Groups[lose].Success && lost == null)) return null;
            return Then(m, new FlipCoin(won, lost));
        }

        private Effect ParseFlips(Match m, Amount count)
        {
            if (m.Groups["how"].Success && count == null) return null;
            var isWinFirst = m.Groups["first"].Value.StartsWith("w", StringComparison.OrdinalIgnoreCase);
            if (m.Groups["two"].Success && isWinFirst == m.Groups["second"].Value.StartsWith("w", StringComparison.OrdinalIgnoreCase)) return null;
            var targets = _scope.Targets.Count;
            var one = ParseForEach(() => ParseSentence(m.Groups["one"].Value), FlipCoins.CountOf(isWinFirst));
            var two = m.Groups["two"].Success ? ParseForEach(() => ParseSentence(m.Groups["two"].Value), FlipCoins.CountOf(!isWinFirst)) : (null, false);
            // "Target creature" once for each flip would need as many targets.
            if (one.Effect == null || (m.Groups["two"].Success && two.Effect == null) || _scope.Targets.Count != targets) return null;
            var (win, lose) = isWinFirst ? (one, two) : (two, one);
            return Then(m, new FlipCoins(count, win.Effect, lose.Effect) { WinsTogether = win.IsTogether, LosesTogether = lose.IsTogether });
        }

        /// <summary>
        /// Reads what happens for each flip, result or vote. "Create a token" for each of them creates all of these tokens at once (608.2f), so its
        /// numbers are multiplied by the count. What has no number, such as "investigate", is done once for each.
        /// </summary>
        private (Effect Effect, bool IsTogether) ParseForEach(Func<Effect> parse, Amount count)
        {
            (_scope.Factor, _scope.UsesFactor) = (count, false);
            var all = Try(() => parse() is Effect effect && _scope.UsesFactor ? effect : null);
            (_scope.Factor, _scope.UsesFactor) = (null, false);
            return all != null ? (all, true) : (parse(), false);
        }

        private Effect ParseRoll(Match m)
        {
            var count = m.Groups["what"].Success ? ParseExpression(m.Groups["what"].Value) : m.Groups["n"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase) ? 1 : ParseNumber(m.Groups["n"].Value);
            if (count == null) return null;
            _scope.HasRolled = true;
            return new RollDice(count, m.Groups["six"].Success ? 6 : int.Parse(m.Groups["sides"].Value));
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex CopyNext = new Regex($@"^when you (?:next cast|cast your next) (?:an? )?(?<what>[^.""]*?spells?(?: with [^.""]+?)?) this turn, copy (?:that spell|it)(?<times> twice| X times| {Number} times| for each time you've cast your commander from the command zone this game)?(?<choose> and you may choose new targets for the cop(?:y|ies))?$", Options);
        private static readonly Regex MorePhases = new Regex("^there is an additional combat phase after this(?<what> main| combat)? phase(?<main>,? followed by an additional main phase)?$", Options);

        private Effect ParseFamilyClause(string text)
        {
            var match = CopyNext.Match(text);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                // How large ~ is matters when the spell is cast, and is then still known.
                if (noun == null || !noun.IsSpell || (noun.HasOpenLimit && !match.Groups["what"].Value.EndsWith(" ~'s power", StringComparison.OrdinalIgnoreCase))) return null;
                var times = match.Groups["times"].Value.Trim().ToLowerInvariant();
                Amount count = 1;
                if (times == "twice") count = 2;
                else if (times.StartsWith("for each", StringComparison.Ordinal)) count = new Amount("the casts of your commander", c => c.Controller.CommanderTaxByCardId.Values.Sum() / GameEngine.CommanderTaxStep);
                else if (times.Length > 0) count = ParseNumber(match.Groups["times"].Value.Trim().Split(' ')[0]);
                if (count == null) return null;
                return new SetUpTrigger("Copy that spell.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, noun.Filter) { Player = Side.You },
                    new CopyOnStack(c => c.Trigger?.Item, count) { MayChooseTargets = match.Groups["choose"].Success }) { IsOnlyThisTurn = true };
            }
            match = MorePhases.Match(text);
            if (match.Success) return match.Groups["main"].Success ? new AddPhases(match.Groups["what"].Value, TurnStep.BeginningOfCombat, TurnStep.PostcombatMain) : new AddPhases(match.Groups["what"].Value, TurnStep.BeginningOfCombat);
            return ParseSecondFamily(text) ?? ParseSum(text) ?? ParseBecoming(text);
        }

        private Condition ParsePhaseCondition(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "it's your main phase": return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && (c.State.Step == TurnStep.PrecombatMain || c.State.Step == TurnStep.PostcombatMain));
                case "it's your combat phase": return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && c.State.Step.IsCombat());
                case "it's the first combat phase of your turn": return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && c.State.CombatsThisTurn <= 1);
                default: return null;
            }
        }

        // ---------------------------------------------------------------- "Becomes", "loses all abilities" and "gains" in one sentence

        private const string LookVerb = "(?:becomes?|loses?|gains?|gets?|has|have|is|are)";
        private static readonly Regex Becoming = new Regex($"^(?<cards>[^\"]+?) (?<what>{LookVerb} .+?)(?<time> until end of turn| until your next turn)?$", Options);
        private static readonly Regex NextLook = new Regex($",? and (?={LookVerb}\\b)|, (?={LookVerb}\\b)", Options);
        private static readonly Regex OneLook = new Regex(@"^(?:becomes?|is|are) (?:an? )?(?:(?<p>\d+|X)/(?<t>\d+|X) )?(?<words>[A-Za-z' ,\-]+?)(?: with base power and toughness (?<p>\d+|X)/(?<t>\d+|X))?" +
            @"(?: with (?<keywords>[^""]+?))?(?:(?: with|,? and) ""(?<quoted>[^""]+)"")?(?<keeps> in addition to (?:its|their) other (?<which>(?:colors and )?(?:creature )?types))?$", Options);
        private static readonly Regex OneGain = new Regex(@"^(?:gains?|has|have) (?<keywords>[^""]+?)?(?:(?:^|,? and |(?<=(?:gains?|has|have) ))""(?<quoted>[^""]+)"")?$", Options);

        /// <summary>
        /// "Until end of turn, target creature loses all abilities and becomes a blue Frog with base power and toughness 1/1." Every
        /// part of it is read by itself, and together they are one change.
        /// </summary>
        private Effect ParseBecoming(string text)
        {
            var match = Becoming.Match(text);
            if (!match.Success || Regex.IsMatch(Regex.Replace(match.Groups["what"].Value, "\"[^\"]*\"", ""), @"\bcopy of\b|\bfor each\b|\bof your choice\b", Options)) return null;
            // Quoted abilities contain the same words.
            var quotes = new List<string>();
            var what = Regex.Replace(match.Groups["what"].Value, "\"[^\"]*\"", q => { quotes.Add(q.Value); return $"\u0001{quotes.Count - 1}\u0002"; });
            var parts = NextLook.Split(what).Select(p => Regex.Replace(p, "\u0001(\\d+)\u0002", q => quotes[int.Parse(q.Groups[1].Value)])).ToList();
            var who = match.Groups["cards"].Value;
            var changes = new List<Action<EffectContext, CardInstance, Modification>>();
            var hasStats = parts.Any(p => Regex.IsMatch(p, @"\b(?:\d+|X)/(?:\d+|X)\b"));
            // The main point has to be something that no other rule knows.
            if (!parts.Any(p => OneLook.IsMatch(p) || Regex.IsMatch(p, "^(?:loses|has base|have base)|^gains? \"", Options))) return null;
            foreach (var part in parts)
            {
                if (!AddLook(part, who, hasStats, changes)) return null;
            }
            var time = match.Groups["time"].Value;
            var duration = time.EndsWith("end of turn", StringComparison.OrdinalIgnoreCase) ? Duration.EndOfTurn : time.Length > 0 ? Duration.UntilYourNextTurn : Duration.Permanent;
            return On(match, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())
                {
                    var change = new Modification();
                    foreach (var add in changes) add(c, card, change);
                    c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, change, duration, c.ControllerId));
                }
            }), allowGroups: true);
        }

        private bool AddLook(string part, string who, bool hasStats, List<Action<EffectContext, CardInstance, Modification>> changes)
        {
            if (Regex.IsMatch(part, "^loses? all abilities$", Options))
            {
                changes.Add((c, card, change) => change.RemovesAbilities = true);
                return true;
            }
            var match = Regex.Match(part, @"^(?:has|have) base power and toughness (?<p>\d+|X)/(?<t>\d+|X)$", Options);
            if (match.Success) return AddStats(match, changes);
            match = Regex.Match(part, @"^(?:has|have) base power and base toughness each equal to its mana value$", Options);
            if (match.Success)
            {
                changes.Add((c, card, change) => change.SetPower = change.SetToughness = card.ManaValue);
                return true;
            }
            match = Regex.Match(part, @"^gets? (?<p>[+-]\d+)/(?<t>[+-]\d+)$", Options);
            if (match.Success)
            {
                var (power, toughness) = (int.Parse(match.Groups["p"].Value), int.Parse(match.Groups["t"].Value));
                changes.Add((c, card, change) => (change.Power, change.Toughness) = (power, toughness));
                return true;
            }
            match = OneGain.Match(part);
            if (match.Success) return AddAbilities(match, changes);

            match = OneLook.Match(part);
            if (!match.Success) return false;
            var (types, colors, isColorless) = (new List<string>(), new List<ManaType>(), false);
            foreach (var word in match.Groups["words"].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and"))
            {
                if (ParseColor(word) is ManaType color) colors.Add(color);
                else if (word.Equals("colorless", StringComparison.OrdinalIgnoreCase)) isColorless = true;
                else if (ParseType(word) is string type && (type == "Creature" || type == "Artifact" || type == "Enchantment" || type == "Vehicle" || (_isSeldom && type == "Legendary") || Subtypes.IsCreatureType(type))) types.Add(type);
                else return false;
            }
            var addsCreature = types.Contains("Creature");
            var hasCreatureType = types.Any(Subtypes.IsCreatureType);
            if (types.Count == 0 && colors.Count == 0 && !isColorless) return false;
            var isCreature = Regex.IsMatch(who, @"\bcreatures?\b", Options) || (who == "~" && _typeLine.Contains("Creature")) || (_scope.StaysWhatItWas && !addsCreature) || IsItACreature(who);
            var isVehicle = Regex.IsMatch(who, @"\bvehicles?\b", Options) || (who == "~" && _typeLine.Contains("Vehicle"));
            // A creature needs a size, and only Vehicles have one of their own.
            if (addsCreature && !isCreature && !isVehicle && !hasStats) return false;
            // Without one of these it stops being what it was, and only for creatures is it clear what that means (205.1).
            var saysKeeps = match.Groups["keeps"].Success || _scope.StaysWhatItWas;
            var keeps = saysKeeps || (types.Contains("Artifact") && (addsCreature || hasCreatureType));
            // An enchantment that "becomes a 4/4 Ape creature" is no enchantment any more.
            var isNew = _isSeldom && addsCreature && hasCreatureType && hasStats;
            if (types.Count > 0 && !keeps && !isNew && (!isCreature || types.Any(t => t != "Creature" && !Subtypes.IsCreatureType(t)))) return false;
            if (hasCreatureType && !addsCreature && !isCreature && !Regex.IsMatch(who, "^(?:it|that token|those tokens|they|that creature)$", Options)) return false;
            var keepsColors = match.Groups["which"].Value.StartsWith("colors", StringComparison.OrdinalIgnoreCase);
            changes.Add((c, card, change) =>
            {
                change.AddTypes = change.AddTypes.Concat(types).ToList();
                // "A green Elk creature" is nothing else any more, and "a Frog artifact creature" keeps all but its creature types (205.1a, 205.1b).
                if (addsCreature && hasCreatureType && !saysKeeps && !types.Contains("Artifact")) change.ReplacesTypes = true;
                else if (hasCreatureType && !saysKeeps) change.RemovesCreatureTypes = true;
                if (keepsColors) change.SetColors = card.Effective.Colors.Where(o => o != ManaType.C).Concat(colors).Distinct().ToArray();
                else if (colors.Count > 0 || isColorless) change.SetColors = colors;
            });
            return (!match.Groups["p"].Success || AddStats(match, changes)) &&
                (!(match.Groups["keywords"].Success || match.Groups["quoted"].Success) || AddAbilities(match, changes));
        }

        /// <summary>Whether "it" can only be a creature: this creature itself, or a target that has to be one.</summary>
        private bool IsItACreature(string who)
        {
            if (!who.Equals("it", StringComparison.OrdinalIgnoreCase) || _scope.It == null) return false;
            if (_scope.It.Text == CardSet.Source.Text) return _typeLine.Contains("Creature");
            var target = _scope.Targets.FindIndex(t => _scope.It.Text == CardSet.Target(_scope.Targets.IndexOf(t)).Text);
            return target >= 0 && _scope.Targets[target].Cards?.AllOf.Contains("Creature") == true;
        }

        private bool AddStats(Match match, List<Action<EffectContext, CardInstance, Modification>> changes)
        {
            var (power, toughness) = (ParseNumber(match.Groups["p"].Value), ParseNumber(match.Groups["t"].Value));
            if (power == null || toughness == null) return false;
            changes.Add((c, card, change) => (change.SetPower, change.SetToughness) = (power.Evaluate(c), toughness.Evaluate(c)));
            return true;
        }

        private bool AddAbilities(Match match, List<Action<EffectContext, CardInstance, Modification>> changes)
        {
            var isEveryType = TakeAllCreatureTypes(match.Groups["keywords"].Value, out var with);
            var keywords = with.Length > 0 ? ParseKeywords(with) : new string[0];
            CardBehavior more = null;
            // Ward, prowess and the like are abilities and no plain keywords.
            if (keywords == null)
            {
                keywords = new string[0];
                more = new CardBehavior();
                foreach (var one in Regex.Split(with, ",? and |, "))
                {
                    if (ParseKeywords(one) is string[] plain) keywords = keywords.Concat(plain).ToArray();
                    else if (ParseQuoted(Capitalize(one)) is CardBehavior ability) more.Include(ability);
                    else return false;
                }
            }
            if (match.Groups["quoted"].Success)
            {
                var quoted = ParseQuoted(match.Groups["quoted"].Value);
                if (quoted == null) return false;
                more = more ?? new CardBehavior();
                more.Include(quoted);
            }
            changes.Add((c, card, change) =>
            {
                change.Keywords = change.Keywords.Concat(keywords).ToList();
                if (isEveryType) change.AddsEveryCreatureType = true;
                if (more == null) return;
                if (change.Abilities == null) change.Abilities = more;
                else change.Abilities = new[] { change.Abilities, more }.Aggregate(new CardBehavior(), (all, one) => { all.Include(one); return all; });
            });
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Wordings about how cards and the parts of a turn act on each other: forced blocks, damage that goes elsewhere, skipped
    // steps and turns, the end of the turn, and power that changes places with toughness.
    internal sealed partial class OracleParser
    {
        private const string StepNames = "(?<step>untap|upkeep|draw)";

        private static TurnStep ParseStepName(string name) => (TurnStep)Enum.Parse(typeof(TurnStep), name, ignoreCase: true);

        private const string MoreAttackers = "an additional (?:creature|(?<more>two|three|four|five|six|seven|eight|nine|ten|ninety-nine) creatures)";

        /// <summary>For "can block an additional seven creatures".</summary>
        private static string NameMoreAttackers(Match m) => Keyword.BlocksMore +  (m.Groups["more"].Success ? ParseWord(m.Groups["more"].Value) : 1);

        private static readonly StaticRule[] InteractionStaticRules =
        {
            // Blocks that have to be made.
            new StaticRule(@"All creatures able to block (?<who>.+?) do so", (p, m) => p.GiveKeyword(m, Keyword.MustBeBlockedByAll)),
            new StaticRule(@"(?<who>.+?) must be blocked if able", (p, m) => p.GiveKeyword(m, Keyword.MustBeBlocked)),
            new StaticRule(@"(?<who>.+?) blocks? each combat if able", (p, m) => p.GiveKeyword(m, Keyword.MustBlock)),
            new StaticRule(@"(?<who>.+?) attacks? or blocks? each combat if able", (p, m) => p.GiveKeyword(m, Keyword.MustAttack, Keyword.MustBlock)),

            // Blocking more than one attacker.
            new StaticRule($"(?<who>.+?) can block {MoreAttackers} each combat", (p, m) => p.GiveKeyword(m, NameMoreAttackers(m))),
            new StaticRule("(?<who>.+?) can block any number of creatures(?: each combat)?", (p, m) => p.GiveKeyword(m, Keyword.BlocksAnyNumber)),

            new StaticRule(@"(?<who>.+?) can attack as though (?:it|they) didn't have defender", (p, m) => p.GiveKeyword(m, Keyword.AttacksDespiteDefender)),

            // Damage.
            new StaticRule(@"All damage that would be dealt to you(?<others> and other permanents you control)? is dealt to (?<who>~|this creature|enchanted creature|equipped creature) instead", (p, m) =>
                Only(m, new RuleChange(RuleType.Damage)
                {
                    Harmed = Side.You, OnlyToPlayers = !m.Groups["others"].Success,
                    RedirectsTo = Regex.IsMatch(m.Groups["who"].Value, "^(?:enchanted|equipped)", Options) ? CardSet.Attached : CardSet.Source
                })),
            new StaticRule(@"(?<who>.+?) assigns? combat damage equal to its toughness rather than its power", (p, m) =>
            {
                var who = Regex.Replace(m.Groups["who"].Value, " with toughness greater than its power$", "", Options);
                var cards = p.ParseRuleCards(who);
                if (cards == null) return null;
                var isTougher = who.Length < m.Groups["who"].Length;
                return Only(m, new RuleChange(RuleType.DamageByToughness)
                {
                    Cards = !isTougher ? cards : new CardFilter(m.Groups["who"].Value) { Where = (card, c) => card.Toughness > card.Power && cards.Matches(card, c) }
                });
            }),

            // Counters.
            new StaticRule("Players can't get counters", (p, m) => Only(m, new RuleChange(RuleType.CannotGetCounters))),
            new StaticRule("You can't get (?<type>[a-z]+) counters", (p, m) => Only(m, new RuleChange(RuleType.CannotGetCounters) { Player = Side.You, CounterType = m.Groups["type"].Value })),
            new StaticRule("Counters can't be put on (?<what>[^.]+)", (p, m) =>
            {
                var kinds = Regex.Split(m.Groups["what"].Value, ", (?:and |or )?| or | and ").Select(p.ParsePermanents).ToList();
                return kinds.Contains(null) ? null
                    : Only(m, new RuleChange(RuleType.CannotGetCounters) { Cards = new CardFilter(m.Groups["what"].Value) { Where = (card, c) => kinds.Any(k => k.Matches(card, c)) } });
            }),
            new StaticRule(@"(?<what>.+?) can't have (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters put on (?:them|it)", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.CannotGetCounters) { Cards = cards, CounterType = m.Groups["type"].Success ? m.Groups["type"].Value : null });
            }),
            new StaticRule("If one or more counters would be put on an? (?<what>.+?), that many plus one of each of those kinds of counters are put on that permanent instead", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                return cards == null ? null : new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Cards = cards, Plus = 1 } } };
            }),
            new StaticRule("If you would get one or more counters, you get that many plus one of each of those kinds of counters instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Player = Side.You, Plus = 1, IncludesPlayers = true, OnlyPlayers = true } }
            }),
            new StaticRule("You may choose not to untap ~ during your untap step", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { Keywords = new[] { Keyword.MayStayTapped } } }
            }),

            // Parts of a turn that are left out.
            new StaticRule($"(?<who>Players|Each player|Your opponents|Each opponent) skips? their {StepNames} steps?", (p, m) =>
                Only(m, new RuleChange(RuleType.SkipsStep) { Player = ParseSide(m.Groups["who"].Value), Step = ParseStepName(m.Groups["step"].Value) })),
            new StaticRule($"Skip your {StepNames} step", (p, m) => Only(m, new RuleChange(RuleType.SkipsStep) { Player = Side.You, Step = ParseStepName(m.Groups["step"].Value) })),
            new StaticRule("If (?<who>an opponent|a player) would begin an extra turn, that player skips that turn instead", (p, m) =>
                Only(m, new RuleChange(RuleType.SkipsExtraTurns) { Player = ParseSide(m.Groups["who"].Value) }))
        };

        private static readonly Rule[] InteractionCardRules =
        {
            new Rule("switch (?<cards>.+?)'s power and toughness until end of turn", (p, m) => p.On(m, c => new ChangeUntilEot(c, _ => new Modification { SwitchesStats = true }))),
            new Rule("switch the power and toughness of (?<cards>.+?) until end of turn", (p, m) => p.On(m, c => new ChangeUntilEot(c, _ => new Modification { SwitchesStats = true }), allowGroups: true)),
            new Rule("all creatures able to block (?<cards>.+?) this turn do so", (p, m) => p.On(m, c => Give(c, Keyword.MustBeBlockedByAll))),
            new Rule("(?<cards>.+?) must be blocked this (?:turn|combat) if able", (p, m) => p.On(m, c => Give(c, Keyword.MustBeBlocked))),
            new Rule("(?<cards>.+?) blocks? this (?:turn|combat) if able", (p, m) => p.On(m, c => Give(c, Keyword.MustBlock), allowGroups: true)),
            new Rule($"(?<cards>.+?) can block {MoreAttackers} this (?:turn|combat)", (p, m) => p.On(m, c => Give(c, NameMoreAttackers(m)), allowGroups: true)),
            new Rule("(?<cards>.+?) can block any number of creatures this (?:turn|combat)", (p, m) => p.On(m, c => Give(c, Keyword.BlocksAnyNumber), allowGroups: true)),
            new Rule("(?<cards>.+?) can attack this turn as though (?:it|they) didn't have defender", (p, m) => p.On(m, c => Give(c, Keyword.AttacksDespiteDefender), allowGroups: true)),
            new Rule("(?<rest>.+?) for as long as (?<while>you control ~|~ remains on the battlefield|(?:you control ~ and (?:~|it) remains|~ remains) tapped)", (p, m) =>
            {
                var rest = m.Groups["rest"].Value;
                var effect = p.Try(() => p.ParseSentence(rest + ".")) ?? p.Try(() => p.ParseSentence(rest + " until end of turn.")) ?? p.ParseSentence(rest + " this turn.");
                var time = m.Groups["while"].Value;
                return effect == null ? null : new ForAsLongAs(effect, (card, controllerId) =>
                    (card.IsTapped || !time.EndsWith("tapped", StringComparison.Ordinal)) && (card.ControllerId == controllerId || !time.StartsWith("you", StringComparison.OrdinalIgnoreCase)));
            }),
            new Rule("end the turn", (p, m) => new EndTheTurn(null))
        };

        private static readonly Rule[] InteractionPassages =
        {
            new Rule(@"the player whose turn it is may end the turn\.", (p, m) => new EndTheTurn("End the turn?")),
            new Rule(@"(?<first>(?<cards>.+?) (?:gets|gains|get|gain) [^.]+? until end of turn) and must be blocked this turn if able\.", (p, m) =>
                p.ParseEffect(m.Groups["first"].Value + ".") is Effect first && p._scope.It is CardSet cards ? new Sequence(first, Give(cards, Keyword.MustBeBlocked)) : null)
        };

        private static readonly Rule[] InteractionPlayerRules =
        {
            new Rule("skips? (?:your|their) next (?<what>turn|(?:untap|upkeep|draw) step|combat phase)", (p, m) => new SkipNext(p._who, ParseSkipped(m.Groups["what"].Value))),
            new Rule("skips? (?:your|their) next (?<n>two|three) (?<what>turns|(?:untap|upkeep|draw) steps|combat phases)", (p, m) =>
                new SkipNext(p._who, ParseSkipped(m.Groups["what"].Value)) { Count = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) })
        };

        /// <summary>Null for a whole turn.</summary>
        private static TurnStep? ParseSkipped(string what) =>
            what.StartsWith("turn", StringComparison.OrdinalIgnoreCase) ? (TurnStep?)null
            : what.StartsWith("combat", StringComparison.OrdinalIgnoreCase) ? TurnStep.BeginningOfCombat : ParseStepName(what.Split(' ')[0]);

        private static Effect Give(CardSet cards, string keyword) => new ChangeUntilEot(cards, _ => new Modification { Keywords = new[] { keyword } });

        private IEnumerable<StaticAbility> GiveKeyword(Match m, params string[] keywords)
        {
            var (subject, cards) = ParseSubject(m.Groups["who"].Value);
            return subject == TriggerSubject.Anything ? null
                : new[] { new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { Keywords = keywords } } };
        }
    }
}

#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords that something gives to only some of the spells you cast: "The first nonartifact spell you cast each turn has improvise" and "the next creature
    // spell you cast this turn has cascade".
    internal sealed partial class OracleParser
    {
        private static readonly Reading<object>[] GivenKeywordLines =
        {
            new Reading<object>(@"The first (?<what>[A-Za-z ,-]*?)spell you cast(?<from> from [^.]+?)? (?:each turn|(?<yours>during each of your turns)) has (?<has>[^.""]+)\.", (p, m) =>
                p.TryFirstSpells(m.Groups["what"].Value, m.Groups["from"].Value, m.Groups["yours"].Success, m.Groups["has"].Value) ? (object)true : null),
            new Reading<object>(@"(?<first>The first (?<what>[A-Za-z ,-]*?)spell you cast (?<when>each turn|during each of your turns) has [^.""]+\.) When you cast that spell, (?<then>.+)", (p, m) =>
                p.TryBoth(m.Groups["first"].Value, $"Whenever you cast your first {m.Groups["what"].Value}spell {m.Groups["when"].Value}, {m.Groups["then"].Value}") ? (object)true : null),
            new Reading<object>(@"(?<one>[A-Za-z ]+ you control) and (?<two>[A-Za-z ]*?spells you control) (?<have>have [a-z ,]+)\.", (p, m) =>
                p.TryBoth($"{m.Groups["one"].Value} {m.Groups["have"].Value}.", $"{Wording.Capitalize(m.Groups["two"].Value)} {m.Groups["have"].Value}.") ? (object)true : null),
        };

        /// <summary>The same as for all such spells, and then limited to the first of them.</summary>
        private bool TryFirstSpells(string what, string from, bool onlyYourTurn, string has)
        {
            var spells = ParseSpells(what + "spell");
            var isFrom = from.Length > 0 ? ParseCastFrom(from) : null;
            if (spells == null || (from.Length > 0 && isFrom == null)) return false;
            var (statics, triggers) = (_behavior.Statics.Count, _behavior.Triggers.Count);
            if (!TryLine($"{Wording.Capitalize(what + "spells")} you cast{from} have {has}.")) return false;

            var all = spells.Value.Filter ?? new CardFilter("spells");
            bool IsRightTurn(EffectContext c) => !onlyYourTurn || c.State.ActivePlayerId == c.ControllerId;
            bool IsFirst(EffectContext c) => IsRightTurn(c) && !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && all.MatchesSnapshot(e.Snapshot, c) &&
                (isFrom == null || (e.Item?.CastFrom is ZoneType zone && isFrom(zone))));
            var isLimited = true;
            foreach (var added in _behavior.Statics.Skip(statics))
            {
                if (added.Rule?.Type == RuleType.SpellsHaveAbilities || added.Rule?.Type == RuleType.SpellsHaveKeyword)
                {
                    var fits = added.Rule.Cards ?? all;
                    added.Rule.Cards = new CardFilter("the first " + fits.Text) { Where = (card, c) => fits.Matches(card, c) && IsFirst(c) };
                }
                else if (added.CostChange != null)
                {
                    var applies = added.CostChange.Applies;
                    added.CostChange.Applies = (c, player, card) => applies?.Invoke(c, player, card) != false && IsFirst(c);
                }
                else isLimited = false;
            }
            foreach (var added in _behavior.Triggers.Skip(triggers))
            {
                if (added.When.Type != TriggerType.CastSpell) isLimited = false;
                var fits = added.When.Fits;
                added.When.IsFirstOfItsKind = true;
                added.When.Fits = (e, c) => fits?.Invoke(e, c) != false && IsRightTurn(c);
            }
            if (isLimited) return true;
            _behavior.Statics.RemoveRange(statics, _behavior.Statics.Count - statics);
            _behavior.Triggers.RemoveRange(triggers, _behavior.Triggers.Count - triggers);
            return false;
        }

        private static readonly Rule[] GivenKeywordSentences =
        {
            new Rule(@"the next (?<one>[a-z -]*?)spell(?: and the next (?<two>[a-z -]*?)spell)? you cast this turn (?:each )?(?:has|have) (?<keyword>cascade|undaunted|affinity for (?<for>[a-z ]+))", (p, m) =>
            {
                var each = m.Groups["for"].Success ? p.ParseCount(m.Groups["for"].Value + " you control") : p.ParseCount("opponent");
                if (each == null) return null;
                var steps = new List<Effect>();
                foreach (var what in new[] { m.Groups["one"], m.Groups["two"] }.Where(g => g.Success))
                {
                    var spells = p.ParseSpells(what.Value + "spell");
                    if (spells == null) return null;
                    var filter = spells.Value.Filter ?? new CardFilter("spells");
                    steps.Add(m.Groups["keyword"].Value.Equals("cascade", StringComparison.OrdinalIgnoreCase)
                        ? new SetUpTrigger("Cascade.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, filter) { Player = Side.You }, new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false)) { IsOnlyThisTurn = true }
                        : (Effect)new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                        {
                            CostChange = new CostChange(filter, Side.You, ManaCost.Parse("{1}")) { IsOnlyNext = true, Times = each }
                        }, Duration.EndOfTurn)));
                }
                return steps.Count == 1 ? steps[0] : new Sequence(steps.ToArray());
            }),
            new Rule(@"The next time you cast an? (?<what>[a-z ]*?spell)(?<hand> from your hand)? this turn, put that card into your hand instead of into your graveyard as it resolves", (p, m) => p.ParseSpells(m.Groups["what"].Value) is var spells && spells == null ? null
                : new ChangeRules(new[] { new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.SpellsGetMore)
                {
                    Player = Side.You, Cards = spells.Value.Filter, IsOnlyNext = true, EndsIn = ZoneType.Hand, IsFrom = m.Groups["hand"].Success ? zone => zone == ZoneType.Hand : (Func<ZoneType, bool>)null
                } } }, Duration.EndOfTurn)),
        };

        private static readonly Rule[] GivenKeywordPassages =
        {
            new Rule(@"(?<may>You may cast that card for as long as it remains exiled)\. That spell has undaunted\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["may"].Value) is AllowPlaying allowed)) return null;
                allowed.CostsLess = p.ParseCount("opponent");
                return allowed;
            }),
        };

        private static readonly StaticRule[] GivenKeywordStatics =
        {
            new StaticRule("(?<what>[A-Za-z ]*?spells) you control have rebound", (p, m) => p.ParseSpells(m.Groups["what"].Value) is var spells && spells == null ? null
                : Only(m, new RuleChange(RuleType.SpellsHaveKeyword) { Player = Side.You, Cards = spells.Value.Filter, Keyword = Keyword.Rebound })),
        };
    }
}

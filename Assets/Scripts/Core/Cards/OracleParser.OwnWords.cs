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
    // Words of cards that need a mechanic of their own. Like those in OracleParser.LateMiddleWords.cs they only count in lines that nothing else
    // explains. The sentences are in OracleParser.OwnSentences.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] OwnRewords = new (string, string)[]
        {
            (@"\bPut up to one ([a-z, ]+ card) milled this way into your hand\b", "You may put a $1 from among them into your hand"),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] OwnLines =
        {
            new Reading<object>(@"As long as enchanted creature is face down, it can't be turned face up\.", (p, m) =>
            {
                p.Always(m.Value, new RuleChange(RuleType.CannotTurnFaceUp) { Player = Side.Any, Cards = new CardFilter("the enchanted creature") { Where = (card, c) => card.InstanceId == c.Source.AttachedToId } });
                return true;
            }),
        };

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] OwnStaticRules =
        {
            // Other tokens, if the player wants them
            new StaticRule("if you would create one or more tokens, you may instead create that many (?<one>.+? tokens with [a-z ]+?) or that many (?<two>.+? tokens with [a-z ]+)", (p, m) =>
            {
                var tokens = new[] { "one", "two" }.Select(g => p.ParseTokenDefinition(m.Groups[g].Value)).ToList();
                return tokens.Contains(null) ? null : Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, MayBecome = tokens.Select(t => t(null)).ToList() });
            }),
            new StaticRule("the first time you would create one or more tokens (?:each turn|(?<own>during each of your turns)), you may instead (?:choose an? (?<what>[^,.]+?) and create that many tokens that are copies of that creature|create that many tokens that are copies of (?:enchanted permanent|equipped creature))", (p, m) =>
            {
                var filter = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : null;
                if (m.Groups["what"].Success && filter == null) return null;
                return Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, OnlyFirstEachTurn = true, MayCopy = filter == null ? CardSet.Attached : CardSet.All(filter) },
                    m.Groups["own"].Success ? Condition.YourTurn : null);
            }),
            new StaticRule("if one or more artifact tokens would be created under your control, that many (?<instead>.+? tokens?(?: with [a-z ]+)?) are created instead", (p, m) =>
                p.ParseTokenDefinition(m.Groups["instead"].Value) is Func<EffectContext, CardDefinition> token
                    ? Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, InsteadToken = token(null), OnlyWithTokensOf = "Artifact" }) : null),
        };

        // ---------------------------------------------------------------- Cards, conditions, amounts and events

        private static readonly Reading<CardSet>[] OwnCards =
        {
            new Reading<CardSet>("target (?<what>[a-z ]+? card from your graveyard) or exiled card with flashback you own", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || noun.Zone != ZoneType.Graveyard) return null;
                p._scope.Targets.Add(new TargetSpec(m.Value, noun.Filter, noun.Zone)
                {
                    AlsoInExile = new CardFilter("exiled card with flashback you own") { Side = Side.You, Where = (card, _) => !card.IsHidden && card.Face.Behavior.CastingOptions.Any(o => o.Name == Keyword.Flashback) }
                });
                return p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
            })
        };

        private static readonly Reading<Condition>[] OwnConditions =
        {
        };

        private static readonly Reading<Amount>[] OwnAmounts =
        {
        };

        private static readonly Reading<List<TriggerCondition>>[] OwnEvents =
        {
        };

        // ---------------------------------------------------------------- Costs

        /// <summary>Null when it is not one of these.</summary>
        private bool? AddOwnCost(Cost cost, string part)
        {
            if (!_isSeldom) return null;
            var match = BuriesExiled.Match(part);
            if (match.Success && cost.FromExile == null)
            {
                var kind = ParsePileCards(match.Groups["what"].Value);
                if (kind == null) return false;
                cost.FromExile = new CardFilter($"{match.Groups["what"].Value} exiled with it") { Where = (card, c) => FindExiledWith(c.State, c.Source).Contains(card) && !card.IsHidden && kind.Matches(card, c) };
                return (cost.FromExileCount = 1) == 1;
            }
            return null;
        }

        private static readonly Regex BuriesExiled = new Regex("^put an? (?<what>[a-z ]*?card) exiled with ~ into its owner's graveyard$", Options);
    }
}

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
    // What the cards in OracleParser.SeldomRare.cs do, in one sentence or in several.
    internal sealed partial class OracleParser
    {
        /// <summary>Reads a part in which X stands for something that is said here, so that nobody is asked for it.</summary>
        private T WithX<T>(Amount x, Func<T> read)
        {
            var before = (_scope.X, _scope.UsesX);
            _scope.X = x;
            var result = read();
            (_scope.X, _scope.UsesX) = before;
            return result;
        }

        private static readonly Rule[] OddSentences =
        {
            new Rule(@"~ gains your choice of (?<one>[a-z ]+?) or (?<two>[a-z ]+?) at random until end of turn", (p, m) =>
            {
                var keywords = new[] { "one", "two" }.Select(g => ParseKeywords(m.Groups[g].Value)).ToList();
                if (keywords.Any(k => k == null || k.Length != 1)) return null;
                return new Script(c => new GrantKeywordUntilEot(CardSet.Source, keywords[c.State.Random.Next(2)][0]).Run(c));
            }),
            new Rule("if that spell would be put into a graveyard, put it on the bottom of its owner's library instead", (p, m) =>
            {
                if (p._scope.Permission != null) p._scope.Permission.GoesUnderLibrary = true;
                else if (p._scope.FreeCast != null) p._scope.FreeCast.GoesUnderLibrary = true;
                else return null;
                return new Nothing();
            })
        };

        private static readonly Rule[] OddPassages =
        {
            new Rule(@"Choose target (?<what>[^.,]+?) you own\. If ~ was kicked, instead choose any number of target [^.,]+? you own\. Return each chosen [a-z]+ to your hand\. (?<when>At the beginning of [^,.]+), create an? (?<token>[^.]+? token)(?<with> with [^.]+?)? for each [a-z]+ returned to your hand this way\.", (p, m) =>
            {
                var (noun, same) = (p.ParsePermanents(m.Groups["what"].Value + " you own"), p.ParsePermanents(m.Groups["what"].Value + " you own"));
                if (noun == null) return null;
                // One target, or as many as the player wants. How it was cast decides which of them there are.
                p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value} you own", noun) { IsOptional = true, NeedsX = 1, Number = new Amount("one", c => Condition.WasKicked.IsMet(c) ? 0 : 1) });
                // They have a filter of their own, because the first target is none of them.
                for (var i = 0; i < MaximumTargets; i++)
                {
                    p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value} you own", same)
                    {
                        IsOptional = true, IsDistinct = true, DistinctFrom = 1, CanStop = true, NeedsX = i + 1, Number = new Amount("any number", c => Condition.WasKicked.IsMet(c) ? MaximumTargets : 0)
                    });
                }
                var targets = p._scope.Targets.Count;
                var later = p.WithX(new Amount("the number of cards returned this way", c => c.ChosenNumber),
                    () => p.ParseSentence($"{m.Groups["when"].Value}, create X {m.Groups["token"].Value}s{m.Groups["with"].Value}"));
                return later == null || p._scope.Targets.Count != targets ? null : new Script(c => SeldomRare.ReturnAndCount(c, TargetRange(0, targets), later));
            }),
            new Rule(@"Target opponent exiles cards from the top of their library until they exile an? (?<what>[^.]+? card)\. You may cast that card without paying its mana cost\. If you cast an? (?<kind>[a-z]+) spell this way, it gains (?<keyword>[a-z]+) and ""(?<quote>[^""]+)""", (p, m) =>
            {
                var (wanted, kind) = (p.ParsePileCards(m.Groups["what"].Value), p.ParsePileCards(m.Groups["kind"].Value + " card"));
                var (keywords, given) = (ParseKeywords(m.Groups["keyword"].Value), ParseQuoted(m.Groups["quote"].Value));
                if (wanted == null || kind == null || keywords == null || given == null) return null;
                p._scope.Targets.Add(new TargetSpec("target opponent", null) { Players = Side.Opponent });
                var gift = new ManaGift { Spells = kind, Change = new Modification { Keywords = keywords, Abilities = given } };
                return new Script(c => SeldomRare.CastFromTheirs(c, wanted, gift));
            }),
            new Rule(@"You may choose X and sacrifice X (?<what>[A-Z][a-z]+)s\. When you do, (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value + " you control");
                var then = filter == null ? null : p.WithX(Amount.ThatMany, () => p.ParseWhenYouDo(m.Groups["then"].Value));
                return then == null ? null : new Script(c => SeldomRare.SacrificeX(c, filter, then));
            }),
            new Rule(@"(?<first>Each [^.]+? you control gains all activated abilities of (?<of>target [^.]+?) until end of turn)\. You may spend (?<color>white|blue|black|red|green) mana as though it were mana of any color to activate those abilities\.", (p, m) =>
            {
                var target = p._scope.Targets.Count;
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (first == null || p._scope.Targets.Count != target + 1) return null;
                var color = ParseColor(m.Groups["color"].Value).Value;
                return new Sequence(first, new Act(c =>
                {
                    var abilities = CardSet.Target(target).Find(c).SelectMany(o => o.Effective.Activated).ToList();
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = Side.You, ForAbilities = true, SpendsOnly = color, OnlyAbilities = abilities.Contains }
                    }, Duration.EndOfTurn);
                }));
            })
        };
    }
}

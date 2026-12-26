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
    // Several sentences of the newest sets that only mean something together. See OracleParser.NewSets.cs.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] NewSetPassages =
        {
            new Rule(@"Remove all counters from (?<cards>[^.]+)\. (?<then>[^.]*\bcounters? removed this way\.)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                var then = cards == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Act(c => NewSetScripts.RemoveAll(c, cards)), then);
            }),
            // Everybody chooses first, and then all of the cards are exiled. The target is chosen after that, in an ability of its own (603.12).
            new Rule(@"(?<first>[^.]+)\. When one or more (?<what>(?:non)?[a-z]+ cards) are exiled this way, (?<then>[^.]+\.)", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var count = first == null ? null : p.ParseThisWayAmount(m.Groups["what"].Value + " exiled this way");
                if (count == null) return null;
                p._scope.ThatMuch = count;
                var then = p.ParseWhenYouDo(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Conditional(new Condition(m.Groups["what"].Value + " were exiled", c => count.Evaluate(c) > 0), then));
            }),
            new Rule(@"Copy those exiled cards\. You may cast up to (?<n>#) of the copies without paying their mana costs\.", (p, m) =>
                p.ParseCards("the exiled cards") is CardSet cards ? new Script(c => NewSetScripts.CastSomeCopies(c, cards, WordIn(m, "n"))) : null),
            new Rule(@"Choose (?<what>target [^.]*?\bspell[^.]*)\. That player may exile it\. If they don't, (?<then>[^.]+\.)", (p, m) =>
            {
                var exile = p.ParseSentence("Exile " + m.Groups["what"].Value);
                var (target, spell) = (p._scope.Targets.Count - 1, p._scope.It);
                var then = exile == null || target < 0 ? null : p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value));
                return then == null ? null : new AskPlayer(PlayerSet.ControllerOf(CardSet.Target(target)), "Exile {0}?", exile, then) { About = CardSet.Target(target), Answers = ("Exile it", "Keep it") };
            }),
            new Rule(@"Target (?<what>creature[^.]*?) deals damage to itself equal to its power\.(?: If that creature has (?<if>[a-z ]+), it deals twice that much damage to itself instead\.)?", (p, m) =>
            {
                var keywords = m.Groups["if"].Success ? ParseKeywords(m.Groups["if"].Value) : Array.Empty<string>();
                if (keywords == null || p.ParseCards("target " + m.Groups["what"].Value) is not CardSet cards) return null;
                return new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) c.Game.DealDamage(card.InstanceId, GameTarget.Card(card.InstanceId), card.Power * (keywords.Length > 0 && keywords.All(card.HasKeyword) ? 2 : 1));
                });
            }),
        };
    }
}

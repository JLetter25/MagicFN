#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // "Assimilate" (701.72): the wordings of the cards about the Borg.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] AssimilationSentences =
        {
            // A card that is somewhere else enters the battlefield.
            new Rule(@"assimilate (?<what>[^.]*?\bcards?\b[^.]*)", (p, m) =>
            {
                var what = Regex.Replace(m.Groups["what"].Value, @"\bexiled with it$", "exiled with ~", Options);
                return p.ParseSentence($"put {what} onto the battlefield under your control") is Effect enter ? Assimilation.Entering(enter) : null;
            }),
            new Rule(@"for each opponent, assimilate up to one (?<what>target [^.]*?\bcard) from that player's graveyard(?<when> that was put there from the battlefield this turn)?", (p, m) =>
            {
                var noun = p.ParseNoun($"{m.Groups["what"].Value.Substring("target ".Length)} from a graveyard{m.Groups["when"].Value}");
                if (noun == null || !noun.IsCard || noun.HasOpenLimit) return null;
                return Assimilation.Entering(new MoveToZone(p.AimAtEachGraveyard(m.Groups["what"].Value, noun.Filter), ZoneType.Battlefield) { UnderYourControl = true, SelectsCards = true });
            }),
            new Rule(@"assimilate (?<cards>(?![^.]*\bcards?\b)[^.]+)", (p, m) => p.On(m, Assimilation.OfPermanents))
        };

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] AssimilationPassages =
        {
            // The target of the second sentence is chosen in any case.
            new Rule(@"(?<first>assimilate [^.]+)\. If you can't, (?<then>[^.]+)\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Conditional(new Condition("you couldn't", c => !Assimilation.HasHappened(c)), then));
            })
        };

        // ---------------------------------------------------------------- What is meant

        private static readonly Reading<CardSet>[] AssimilationCards =
        {
            new Reading<CardSet>("the Borg assimilated with ~", (p, m) => p._scope.Mention(Assimilation.WithSource(m.Value)))
        };
    }
}

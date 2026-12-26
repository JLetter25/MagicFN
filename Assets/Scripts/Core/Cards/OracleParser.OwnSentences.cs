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
    // Sentences with the words of OracleParser.OwnWords.cs. What they do is in Effects/OwnEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] OwnSentences =
        {
            new Rule("put up to (?<n>#) (?<type>[a-z]+) counters on (?<cards>.+)", (p, m) =>
                p.On(m, cards => ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is var most && most > 0 ? new Script(c => OwnScripts.PutUpTo(c, cards, m.Groups["type"].Value.ToLowerInvariant(), most)) : null)),
            new Rule(@"add (?<first>(?:\{[WUBRGC]\})+)(?<more>(?:, (?:\{[WUBRGC]\})+)+),? and (?<last>(?:\{[WUBRGC]\})+)", (p, m) =>
                p.ParseSentence("add " + m.Groups["first"].Value + m.Groups["more"].Value.Replace(", ", "") + m.Groups["last"].Value)),
            new Rule("until the end of your next turn, whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value, Duration.UntilEndOfYourNextTurn)),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] OwnPassages =
        {
            new Rule(@"Put the top (?<n>[a-z]+) cards of (?<whose>that player|target player|target opponent)'s library onto the battlefield face down under your control\. They're (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creatures)\.", (p, m) =>
                ParseWord(m.Groups["n"].Value) is var count && count > 0 && p.ParsePlayers(m.Groups["whose"].Value) is PlayerSet who && FaceDown.FindFace(m.Groups["look"].Value) is int face
                    ? new Script(c => SeldomLine.EnterAsStrangers(c, who.Find(c).SelectMany(o => o.Library.Take(count)).ToList(), face, false)) : null),
            new Rule(@"(?<first>Look at the top .+?)\. When you put one or more (?<what>[A-Za-z]+) onto the battlefield this way, you may attach one of them to (?<to>an? [^.,]+)\.", (p, m) =>
            {
                var (first, what, to) = (p.ParseEffect(m.Groups["first"].Value + "."), p.ParsePermanents(m.Groups["what"].Value), p.ParsePermanents(Regex.Replace(m.Groups["to"].Value, "^an? ", "")));
                if (first == null || what == null || to == null) return null;
                var text = $"You may attach one of them to {m.Groups["to"].Value}.";
                return new Sequence(first, new Conditional(new Condition($"{m.Groups["what"].Value} entered this way", c => OwnScripts.FindEntered(c, what).Any()), new WhenYouDo(text, new Mode(text, new Script(c => OwnScripts.AttachOneOfThem(c, what, to))))));
            }),
        };
    }
}

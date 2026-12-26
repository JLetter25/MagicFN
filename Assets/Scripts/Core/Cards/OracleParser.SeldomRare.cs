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
    /// <summary>
    /// The last of the seldom played cards that need a rule of their own: whole lines, conditions, events and rules that are always true.
    /// Only used for lines that nothing else explains. OracleParser.SeldomRareScenes.cs has their sentences, and <see cref="SeldomRare"/>
    /// what the longer ones do.
    /// </summary>
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] OddRewords = new[]
        {
            // The next one is this turn's only until this turn's upkeep has begun, when nobody can do anything yet.
            (@"\bat the beginning of the next upkeep\b", "at the beginning of the next turn's upkeep"),
            // The number is what is sacrificed, and nobody is asked for it before that.
            (@"\byou may sacrifice X ([A-Z][a-z]+s)\. When you do, ", "you may choose X and sacrifice X $1. When you do, ")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] OddLines =
        {
        };

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] OddStatics =
        {
            new StaticRule("if (?:~|this permanent) would be put into a graveyard, you may put it on top of its owner's library instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.MayGoToLibrary) }
            })
        };
    }
}

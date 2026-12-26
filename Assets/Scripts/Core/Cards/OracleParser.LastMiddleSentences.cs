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
    // Sentences with the words of OracleParser.LastMiddleWords.cs. What they do is in Effects/LastMiddleEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] LastMiddleSentences =
        {
            new Rule("put up to (?<n>#) (?<type>[a-z]+) counters on (?<cards>.+)", (p, m) =>
                p.On(m, cards => ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is var most && most > 0 ? new Script(c => LastMiddleScripts.PutUpTo(c, cards, m.Groups["type"].Value.ToLowerInvariant(), most)) : null)),
            new Rule(@"add (?<first>(?:\{[WUBRGC]\})+)(?<more>(?:, (?:\{[WUBRGC]\})+)+),? and (?<last>(?:\{[WUBRGC]\})+)", (p, m) =>
                p.ParseSentence("add " + m.Groups["first"].Value + m.Groups["more"].Value.Replace(", ", "") + m.Groups["last"].Value)),
            new Rule("change the text of (?<cards>that creature|target creature) by replacing all instances of one creature type with (?<to>[A-Z][a-z]+)", (p, m) =>
                p.On(m, cards => ParseType(m.Groups["to"].Value) is string to ? new Script(c => LastMiddleScripts.ReplaceType(c, cards, to)) : null)),
            new Rule("remove all counters from any number of (?<what>[a-z, ]+)", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? new Script(c => LastMiddleScripts.RemoveAllCounters(c, filter)) : null),
            new Rule("until the end of your next turn, whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value, Duration.UntilEndOfYourNextTurn)),
            new Rule(@"(?:you may )?(?:reveal an? [^.""]*?cards? you own(?: [^.""]*?)? from outside the game and put it into your hand|put a card you own from outside the game (?:into your hand|on top of your library)|" +
                @"play a card you own from outside the game this turn|shuffle up to [a-z]+ cards you own from outside the game into your library|" +
                @"cast any number of [^.""]*?spells from among cards you own outside the game without paying their mana costs)", (p, m) => new OutsideTheGame()),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastMiddlePassages =
        {
            new Rule(@"You may reveal exactly [a-z]+ cards you own with different names from outside the game\. An opponent chooses one of them\. You put that card into your hand\.", (p, m) => new OutsideTheGame()),
            new Rule(@"You may choose an? face-up (?<what>[^.""]*?card) you own in exile\. Put that card into your hand\.", (p, m) =>
                p.ParseCardFilter(m.Groups["what"].Value) is CardFilter filter ? new Script(c => LastMiddleScripts.TakeFromExile(c, filter)) { Needs = c => LastMiddleScripts.FindOwnInExile(c, filter).Any() } : null),
            new Rule(@"You may have ~ become an? (?<look>[A-Za-z ]+) named (?<name>[^.""]+)\. If you do, (?:it|~) gains (?<all>.+) and loses all other abilities\.", (p, m) =>
            {
                var types = m.Groups["look"].Value.Split(' ').Select(ParseType).ToArray();
                if (types.Contains(null) || ParseAbilityList(m.Groups["all"].Value) is not CardBehavior abilities) return null;
                var change = new Modification { Name = m.Groups["name"].Value, ReplacesTypes = true, AddTypes = types, RemovesAbilities = true, Abilities = abilities };
                return new OptionalMay($"Have it become {m.Groups["name"].Value}?", new Act(c =>
                {
                    if (c.IsSourceStillThere) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, change, Duration.Permanent, c.ControllerId));
                }) { Needs = c => c.IsSourceStillThere });
            }),
            new Rule(@"Choose an? (?<what>[^.""]*?\bcreature\b[^.""]*)\. (?<rest>[^""]*\bthe chosen creature\b[^""]*)", (p, m) =>
            {
                if (p._isSpell || p.ParsePermanents(m.Groups["what"].Value) is not CardFilter filter) return null;
                p._notesCreature = true;
                var rest = p.ParseEffect(m.Groups["rest"].Value);
                return rest == null ? null : new Sequence(new Script(c => LastMiddleScripts.NoteCreature(c, filter)), rest);
            }),
            new Rule(@"Put the top (?<n>[a-z]+) cards of (?<whose>that player|target player|target opponent)'s library onto the battlefield face down under your control\. They're (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creatures)\.", (p, m) =>
                ParseWord(m.Groups["n"].Value) is var count && count > 0 && p.ParsePlayers(m.Groups["whose"].Value) is PlayerSet who && FaceDown.FindFace(m.Groups["look"].Value) is int face
                    ? new Script(c => SeldomLine.EnterAsStrangers(c, who.Find(c).SelectMany(o => o.Library.Take(count)).ToList(), face, false)) : null),
            new Rule(@"(?<first>Look at the top .+?)\. When you put one or more (?<what>[A-Za-z]+) onto the battlefield this way, you may attach one of them to (?<to>an? [^.,]+)\.", (p, m) =>
            {
                var (first, what, to) = (p.ParseEffect(m.Groups["first"].Value + "."), p.ParsePermanents(m.Groups["what"].Value), p.ParsePermanents(Regex.Replace(m.Groups["to"].Value, "^an? ", "")));
                if (first == null || what == null || to == null) return null;
                var text = $"You may attach one of them to {m.Groups["to"].Value}.";
                return new Sequence(first, new Conditional(new Condition($"{m.Groups["what"].Value} entered this way", c => LastMiddleScripts.FindEntered(c, what).Any()), new WhenYouDo(text, new Mode(text, new Script(c => LastMiddleScripts.AttachOneOfThem(c, what, to))))));
            }),
        };
    }
}

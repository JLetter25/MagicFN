using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

// Patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // What players are asked in the words of the card: "You may exile it" becomes "Exile Grizzly Bears?".
    internal sealed partial class OracleParser
    {
        private const string CountersOf = @"(?:an?|one|two|three|four|X|all|that many) (?:[^ ,]+ )?counters? (?:(?:from|on|onto) ~ )?(?:from|on|onto) ";

        /// <summary>What is counted: " cards" or " 1/1 white Soldier creature tokens".</summary>
        private const string Things = @"(?<things> (?:(?!to |from |of |on |with )[^ ,?]+ ){0,5}?(?:card|token|counter|land)s)?";

        /// <summary>"that creature" or "that player", which may mean something from before the question.</summary>
        private static readonly Regex ThatOne = new Regex(
            @"^(?<before>.*?)\b(?<words>that (?<noun>player|opponent|creature|card|permanent|land|artifact|enchantment|token|spell|planeswalker|commander|aura|equipment|vehicle))\b", Options);

        /// <summary>
        /// "it" or "its", where nothing in the question comes before that it could mean instead, as in "search for a card, reveal it". "Shares a creature type with it" and "that saddled it" are always about something else.
        /// </summary>
        private static readonly Regex JustIt = new Regex(
            $@"^(?<before>(?:(?!\b(?:an?|another|target|the|one|two|up|each|all|any|then|and|those|that)\b|,).)*?(?:\b(?:{CountersOf}|(?:an? (?:tapped )?token that's )?a copy of ))?|.*\b(?:shares? an? [a-z ]*type with|that (?:saddled|crewed)) )\b(?<words>its?)\b(?!')", Options);

        /// <summary>"that many cards" or "that much life", where nothing in the question comes before that it could count.</summary>
        private static readonly Regex ThatMany = new Regex($@"^(?<before>(?:(?!\b(?:any|each|all|then|and|target)\b|,).)*)\b(?<words>that (?:many|much|damage)\b{Things})", Options);

        /// <summary>The X that "where X is" explains, or that was paid.</summary>
        private static readonly Regex Variable = new Regex($@"(?<!\{{)\bX\b(?!\}}){Things}", RegexOptions.CultureInvariant);

        /// <summary>Several targets, which are described together. One alone gets its name in <see cref="EffectContext.FillIn"/>.</summary>
        private static readonly Regex SeveralTargets = new Regex(@"\bup to (?:two|three|four|five) (?:other )?target [^,?]+", Options);

        /// <summary>The question whether somebody does something. "It", "that creature", "that player" and "that many" are what they mean at this point of the text.</summary>
        private Question AskWhether(PlayerSet who, string does) => WithNames(PutAsQuestion(who, does));

        /// <summary>Lets a question name what "it", "that creature" and "that player" mean at this point of the text, and how many "that many" are.</summary>
        private Question WithNames(string question)
        {
            var names = new List<(string, Func<EffectContext, PlayerState, string>)>();
            void Mark(Group words, Func<EffectContext, PlayerState, string> find)
            {
                question = question.Substring(0, words.Index) + $"<{names.Count}>" + question.Substring(words.Index + words.Length);
                names.Add((words.Value, find));
            }
            var x = _scope.X ?? (_hasX || _scope.IsXInCost ? Amount.X : null);
            // "Draw X cards, where X is the number of Shrines you control": how many it is says more than why.
            var where = Where.Match(question.TrimEnd('?'));
            if (where.Success)
            {
                var before = _scope;
                _scope = before.Copy();
                x = ParseExpression(where.Groups["what"].Value);
                _scope = before;
                if (x != null) question = where.Groups["rest"].Value + "?";
            }
            var isAlreadyNamed = false;
            // "Put that card on the bottom of that player's library" has two of them.
            for (var that = ThatOne.Match(question); that.Success; that = ThatOne.Match(question))
            {
                var noun = that.Groups["noun"].Value.ToLowerInvariant();
                var isPlayer = noun == "player" || noun == "opponent";
                // After the same word, as in "search for a card, reveal that card", or in what is targeted, it means something else.
                if (Regex.IsMatch(that.Groups["before"].Value, $@"\b(?:target|{noun})\b", Options) || (isPlayer ? _scope.ThatPlayer == null : _scope.That == null)) break;
                var (players, cards) = (_scope.ThatPlayer, _scope.That);
                if (isPlayer) Mark(that.Groups["words"], (c, _) => NameOne(players, c));
                else Mark(that.Groups["words"], (c, asked) => NameOne(cards, c, asked));
                isAlreadyNamed |= !isPlayer;
            }
            var many = ThatMany.Match(question);
            if (many.Success && _scope.ThatMuch is Amount amount) Mark(many.Groups["words"], (c, _) => CountOut(amount.Evaluate(c), many.Groups["things"].Value));
            for (var one = Variable.Match(question); x != null && one.Success; one = Variable.Match(question))
            {
                var things = one.Groups["things"].Value;
                Mark(one, (c, _) => CountOut(x.Evaluate(c), things));
            }
            var several = SeveralTargets.Match(question);
            if (several.Success) Mark(several, (c, _) => c.Targets.Where(t => !t.IsNone).Select(c.State.NameOf).ToList() is { Count: > 0 } chosen ? string.Join(" and ", chosen) : null);
            var it = JustIt.Match(question);
            // "Return ~ to its owner's hand" is about the card itself, too.
            isAlreadyNamed |= it.Groups["before"].Value.Contains("~") && _scope.It?.Text == CardSet.Source.Text;
            if (it.Success && !isAlreadyNamed && _scope.It is CardSet card)
            {
                var isOwner = it.Groups["words"].Length > 2;
                Mark(it.Groups["words"], (c, asked) => NameOne(card, c, asked) is string name ? name + (isOwner ? "'s" : "") : null);
            }
            return new Question(question, names.ToArray());
        }

        /// <param name="things">In the plural, as " cards", or nothing.</param>
        private static string CountOut(int n, string things) => n + (n == 1 && things.Length > 0 ? things.Substring(0, things.Length - 1) : things);

        /// <returns>Null when it is not a single card, or one that this player may not know.</returns>
        private static string NameOne(CardSet cards, EffectContext c, PlayerState asked)
        {
            var found = cards.Find(c);
            if (found.Count == 0) found = cards.Recall(c);
            return found.Count == 1 && found[0].IsKnownTo(asked.PlayerId) ? found[0].Name : null;
        }

        /// <returns>Null when there are none.</returns>
        private static string NameAll(CardSet cards, EffectContext c) => cards.Find(c) is { Count: > 0 } found ? string.Join(" and ", found.Select(o => o.Name)) : null;

        private static string NameOne(PlayerSet players, EffectContext c) => players.Find(c).ToList() is { Count: 1 } found ? found[0].Name : null;

        /// <summary>"you may copy it", with the name of the spell or ability.</summary>
        private static Effect MayCopy(CopyOnStack copy) => new OptionalMay(new Question("Copy <0>?", ("it", (c, _) => copy.Describe(c))), copy);

        /// <summary>
        /// "discard their hand and draw seven cards" to "Discard your hand and draw seven cards?", for the player who is asked whether to do it. "You"
        /// in the text is the player whose card it is, whom <see cref="EffectContext.FillIn"/> calls by name.
        /// </summary>
        private static string PutAsQuestion(PlayerSet who, string does)
        {
            if (who.Text != PlayerSet.You.Text)
            {
                does = Regex.Replace(does, @"\byour\b", EffectContext.ControllerMark + "'s", Options);
                does = Regex.Replace(does, @"\byou\b", EffectContext.ControllerMark, Options);
                does = Regex.Replace(does, @"\btheir\b(?! (?:owner|controller)s?\b)", "your", Options);
                does = Regex.Replace(does, @" of your choice\b", "", Options);
            }
            // Whoever copies something is asked about its targets then.
            does = Regex.Replace(does, @",? and you may choose new targets for the cop(?:y|ies)$", "", Options);
            return Wording.Capitalize(does) + "?";
        }

        /// <summary>"sacrifices a creature of their choice" to "Sacrifice a creature", for the player who is asked whether to do it.</summary>
        private static string AskedOf(string text) =>
            Wording.Capitalize(Regex.Replace(ToBaseVerb(text) ?? Regex.Replace(Regex.Replace(text, "^has ", "have ", Options), "^pays ", "pay ", Options), " of their choice\\b", "", Options));
    }
}

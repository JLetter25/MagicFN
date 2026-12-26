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

        /// <summary>"that creature" or "that player", which may mean something from before the question.</summary>
        private static readonly Regex ThatOne = new Regex(
            @"^(?<before>.*?)\b(?<words>that (?<noun>player|opponent|creature|card|permanent|land|artifact|enchantment|token|spell|planeswalker|commander|aura|equipment|vehicle))\b", Options);

        /// <summary>"it" or "its", where nothing in the question comes before that it could mean instead, as in "search for a card, reveal it".</summary>
        private static readonly Regex JustIt = new Regex(
            $@"^(?<before>(?:(?!\b(?:an?|another|target|the|one|two|up|each|all|any|then|and|those|that)\b|,).)*(?:\b(?:{CountersOf}|a copy of ))?)\b(?<words>its?)\b(?!')", Options);

        /// <summary>"that many cards" or "that much life", where nothing in the question comes before that it could count.</summary>
        private static readonly Regex ThatMany = new Regex(@"^(?<before>(?:(?!\b(?:any|each|all|then|and)\b|,).)*)\b(?<words>that (?:many(?<things> (?:[^ ,?]+ ){0,3}?(?:card|token|counter|land)s)|many|much))\b", Options);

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
            var that = ThatOne.Match(question);
            var noun = that.Groups["noun"].Value.ToLowerInvariant();
            // After the same word, as in "search for a card, reveal that card", or in what is targeted, it means something else.
            if (that.Success && !Regex.IsMatch(that.Groups["before"].Value, $@"\b(?:target|{noun})\b", Options))
            {
                var isPlayer = noun == "player" || noun == "opponent";
                if (isPlayer && _scope.ThatPlayer is PlayerSet players) Mark(that.Groups["words"], (c, _) => NameOne(players, c));
                else if (!isPlayer && _scope.That is CardSet cards) Mark(that.Groups["words"], (c, asked) => NameOne(cards, c, asked));
            }
            var many = ThatMany.Match(question);
            if (many.Success && _scope.ThatMuch is Amount amount)
            {
                var things = many.Groups["things"].Value;
                Mark(many.Groups["words"], (c, _) => amount.Evaluate(c) is var n && n == 1 && things.Length > 0 ? n + things.Substring(0, things.Length - 1) : n + things);
            }
            var it = JustIt.Match(question);
            if (it.Success && _scope.It is CardSet card)
            {
                var isOwner = it.Groups["words"].Length > 2;
                Mark(it.Groups["words"], (c, asked) => NameOne(card, c, asked) is string name ? name + (isOwner ? "'s" : "") : null);
            }
            return new Question(question, names.ToArray());
        }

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

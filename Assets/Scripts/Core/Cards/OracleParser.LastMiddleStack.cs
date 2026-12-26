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
    // Spells and abilities that change hands or are copied, and cards that are exiled with something. Like OracleParser.LastMiddleWords.cs only for lines that
    // nothing else explains.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] LastMiddleStackLines =
        {
            // The emblem is about this one planeswalker, also after it has left.
            new Reading<object>(@"As ~ enters, you get an emblem with ""(?<text>[^""]+)""", (p, m) =>
            {
                if (p._isSpell || !(CreateEmblemOf(m.Groups["text"].Value, p._name) is CardDefinition emblem)) return null;
                p._behavior.Enters = p._behavior.Enters ?? new EntersRule();
                p._behavior.Enters.Does += (game, card) => game.CreateEmblem(card.ControllerId, emblem, of: card);
                return true;
            }),
        };

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] LastMiddleStackSentences =
        {
            // For "When you spend this mana to cast a spell or activate an ability".
            new Rule("copy that spell or ability", (p, m) => p._scope.IsAboutCastSpell ? p._scope.Copied = new CopyOnStack(StackTargets.OfTrigger) : null),
            new Rule(@"(?:that creature|it) enters with (?<n>an|one|two|three) additional (?<type>[+-]1/[+-]1|[a-z]+) counters? on it and gains (?<keywords>[a-z, ]+?) until (?<until>your next turn|end of turn)", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keywords"].Value);
                if (!p._scope.IsAboutCastSpell || keywords == null) return null;
                var (count, type) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), m.Groups["type"].Value.ToLowerInvariant());
                var lasts = m.Groups["until"].Value.StartsWith("y", StringComparison.OrdinalIgnoreCase) ? Duration.UntilYourNextTurn : Duration.EndOfTurn;
                return new Act(c =>
                {
                    LateScripts.AddGift(c, new ManaGift { Counter = type }, count);
                    LateScripts.AddGift(c, new ManaGift { Change = new Modification { Keywords = keywords }, Lasts = lasts, PlayerId = c.ControllerId }, 1);
                });
            }),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastMiddleStackPassages =
        {
            new Rule(@"Each opponent reveals their hand\. For each opponent, exile an? (?<what>[^."",]+? card) they revealed this way until ~ leaves the battlefield\.", (p, m) =>
                !(p.ParsePileCards(m.Groups["what"].Value) is CardFilter cards) ? null : new Sequence(new ShowHand(PlayerSet.Opponents), new Script(c => LastMiddleStack.PickOneOfEachHand(c, PlayerSet.Opponents, cards)),
                    new ExilePermanent(CardSet.Selected) { UntilSourceLeaves = true })),
            new Rule(@"Choose an? (?<what>[^."",]+? card) exiled with ~ with mana value X\. ~ becomes a copy of that card\.", (p, m) =>
            {
                if (!(p.ParsePileCards(m.Groups["what"].Value) is CardFilter cards)) return null;
                p._scope.UsesX = true;
                return new Sequence(new Script(c => LastMiddleStack.PickExiledWithIt(c, card => card.ManaValue == c.X && cards.Matches(card, c))), new BecomeCopy(CardSet.Source, CardSet.Selected, null, false));
            }),
            new Rule(@"Gain control of target spell that targets only a single permanent or player\. Copy it, then reselect the targets at random for the spell and the copy\. The new targets can't be you or a permanent you control\.", (p, m) =>
            {
                var target = p.AddStackTarget("target spell");
                if (target < 0) return null;
                p._scope.Targets[target] = p._scope.Targets[target].Narrow(new CardFilter("spell that targets only a single permanent or player") { Where = (card, c) => LastMiddleStack.FindOnlyTarget(c.State, card) != null });
                return new Script(c => LastMiddleStack.TurnAround(c, target));
            }),
            new Rule(@"Exchange control of (?<spell>target [^."",]*?spell) and (?<card>target [^."",]+)\. Then the spell's controller may choose new targets for it\.", (p, m) =>
            {
                var spell = p.AddStackTarget(m.Groups["spell"].Value);
                if (spell < 0 || p.ParseCards(m.Groups["card"].Value) == null || p._scope.Targets.Count != spell + 2) return null;
                return new Script(c => LastMiddleStack.TradeForSpell(c, spell, CardSet.Target(spell + 1), true));
            }),
            // "Those permanents" are the targets of the sentence before, one of each player.
            new Rule(@"Those permanents' owners shuffle them into their libraries\. Each player who controlled one of those permanents exiles cards from the top of their library until they exile an? (?<what>[^."",]+? card), then puts the rest on the bottom of their library in a random order\. Each player may cast the \k<what> they exiled without paying its mana cost\.", (p, m) =>
            {
                var (cards, until) = (p._scope.Those, p.ParsePileCards(m.Groups["what"].Value));
                return cards == null || until == null ? null : new Script(c => LastMiddleStack.RewriteHistory(c, cards, until));
            }),
        };
    }
}

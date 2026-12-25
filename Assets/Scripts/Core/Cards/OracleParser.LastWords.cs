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
    // Passages of often played cards that mean something as a whole: what happens for as long as a counter lies on a land, what a copy
    // of a permanent spell gets, who chooses the blocks.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] LastWordRewords = new[]
        {
            // "Additional" only says that earthbend has put some there before.
            (@"\b(earthbend \d+\. .*?)put an additional (\+1/\+1 counter on that land)\b", "$1put a $2"),
            (@"\badd (an amount of \{C\} equal to the amount of mana spent to cast that spell) at the beginning of your next main phase\.", "at the beginning of your next main phase, add $1."),
            (@"^(Whenever (?:one or more|another) other creatures? you control enters?), if (?:it|they) entered or (?:was|were) cast from a graveyard,", "$1 from a graveyard,"),
            (@"^(Whenever another creature you control enters), if it entered or was cast from a graveyard,", "$1 from a graveyard,")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Lines

        private static readonly Regex RevealsOrControls = new Regex(@"^As ~ enters, you may reveal an? (?<cards>[^.]+ from your hand)\. ~ enters tapped unless you revealed an? [^.]+? this way or (?<or>you control an? [^.]+)\.$", Options);

        private bool TryLastWordLine(string line)
        {
            var match = RevealsOrControls.Match(line);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["cards"].Value);
                var condition = ParseCondition(match.Groups["or"].Value);
                if (_behavior.Enters != null || condition == null || noun == null || !noun.IsCard || noun.Zone != ZoneType.Hand) return false;
                _behavior.Enters = new EntersRule { IsTapped = true, UntappedIf = condition, RevealToEnterUntapped = noun.Filter };
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Copies

        private static readonly Regex MissingVanishing = new Regex(@"^it has vanishing (?<n>\d+) if that creature doesn't have vanishing$", Options);

        private static bool ParseLastCopyChange(string part, CopyChanges changes)
        {
            var match = MissingVanishing.Match(part);
            if (!match.Success) return false;
            var parser = new OracleParser("", "", "Creature");
            parser.ParseLine("Vanishing " + match.Groups["n"].Value);
            if (parser._behavior.UnimplementedLines.Count > 0) return false;
            changes.IfMissing = new MissingKeyword("Vanishing", parser._behavior, CounterType.Time, int.Parse(match.Groups["n"].Value));
            return true;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastWordPassages =
        {
            new Rule(@"Copy it(?:\. You| and you) may choose new targets for the copy\. If it's a permanent spell, the copy gains (?<what>[^.""]+ and ""[^""]+"")", (p, m) =>
            {
                var changes = p._scope.IsAboutCastSpell ? ParseCopyChanges("it has " + m.Groups["what"].Value) : null;
                return changes == null ? null : new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true, Changes = changes, OnlyPermanentsChange = true };
            }),
            new Rule(@"Counter (?<upto>up to one )?(?<what>target activated or triggered ability)\. If an ability of an artifact, creature, or planeswalker is countered this way, that permanent loses all abilities for as long as ~ remains on the battlefield\.", (p, m) =>
            {
                var index = p.AddStackTarget(m.Groups["what"].Value);
                if (index < 0) return null;
                if (m.Groups["upto"].Success) Optional(p._scope.Targets[index]);
                return new Act(c => LastWordScripts.CounterAndSilence(c, index));
            }),
            new Rule(@"(?<first>.+\.) For as long as that land has an? (?<type>[a-z]+) counter on it, it loses all land types and abilities and has ""(?<what>[^""]+)""", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                var cards = p._scope.That ?? p._scope.It;
                var abilities = ParseQuoted(m.Groups["what"].Value);
                if (first == null || cards == null || abilities == null) return null;
                var change = new Modification { RemoveTypes = Subtypes.LandTypes, RemovesAbilities = true, Abilities = abilities };
                return new Sequence(first, new WhileItHasCounter(new ChangeUntilEot(cards, _ => change), cards, m.Groups["type"].Value.ToLowerInvariant()));
            }),
            new Rule(@"You may remove an? (?<type>[a-z]+) counter from a card that player owns in exile\. If you do, (?<then>.+)", (p, m) =>
            {
                var (who, type) = (p.ParsePlayers("that player"), m.Groups["type"].Value.ToLowerInvariant());
                var then = who == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Script(c => LastWordScripts.TakeCounterInExile(c, who, type, then));
            }),
            new Rule($@"(?:(?<upto>Up to two) target players each manifest|(?<one>Target player) manifests) (?<n>{Number}) cards? from their hands?\.(?<draw> For each card manifested this way, you draw a card\.)?", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                for (var i = 0; i < (m.Groups["one"].Success ? 1 : 2); i++) p._scope.Targets.Add(m.Groups["one"].Success ? TargetSpec.Player : Optional(TargetSpec.Player));
                var number = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                var who = new PlayerSet("those players", c => Enumerable.Range(start, 2).SelectMany(i => PlayerSet.Target(i).Find(c)).Distinct());
                if (number < 1) return null;
                return new Sequence(new Manifest(who, number) { IsFromHand = true }, m.Groups["draw"].Success ? new Act(c => c.Game.DrawCards(c.ControllerId, c.Selected.Count)) : (Effect)new Nothing());
            }),
            new Rule(@"Create a token that's a copy of one of them\.", (p, m) =>
            {
                var cards = p._scope.Those;
                if (cards == null) return null;
                p._scope.Mention(CardSet.Selected);
                return new Script(c => LastWordScripts.CopyOneOf(c, cards));
            }),
            new Rule(@"(?<effect>.+)\. Do this only once each turn\.", (p, m) =>
            {
                // For what is no "you may ... If you do", such as casting a card.
                var effect = p.ParseEffect(m.Groups["effect"].Value + ".");
                var casts = (effect as Sequence)?.Steps.OfType<CastNow>().Any() ?? effect is CastNow;
                return casts ? new OnceEachTurn(effect) : null;
            }),
            new Rule(@"You choose which creatures block this combat and how those creatures block\.", (p, m) => new Act(c =>
            {
                if (c.State.Combat != null) c.State.Combat.BlocksChosenBy = c.ControllerId;
            }))
        };
    }
}

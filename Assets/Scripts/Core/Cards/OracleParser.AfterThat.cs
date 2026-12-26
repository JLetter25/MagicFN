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
    // Sentences that change or add to what the one before them did: "if that creature would die this turn, exile it instead",
    // "if that spell is countered this way, exile it", "if you controlled that permanent, draw a card", "repeat this process".
    // Also the keyword action empower.
    internal sealed partial class OracleParser
    {
        private static readonly Regex WouldDie = new Regex(@"^if (?:(?<hurt>a (?<what>creature|permanent|creature or planeswalker) dealt damage this way)|that (?:creature|permanent|planeswalker|creature or planeswalker)|it) would die this turn, exile it instead$", Options);
        private static readonly Regex YouControlled = new Regex(@"^you controlled (?:it|that (?:permanent|creature|artifact|enchantment|land|token|planeswalker))$", Options);
        private static readonly Regex Empowers = new Regex(@"^empower (?:Jace|~) (?<n>X|\d+|that many)$", Options);

        private Effect ParseAfterThat(string text)
        {
            var match = WouldDie.Match(text);
            if (match.Success)
            {
                if (match.Groups["hurt"].Success)
                {
                    var filter = ParsePermanents(match.Groups["what"].Value);
                    return filter == null ? null : new Act(c =>
                    {
                        foreach (var hurt in c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.IsDealtDamage && e.Source == c.Source && e.Snapshot != null && filter.MatchesSnapshot(e.Snapshot, c)).ToList())
                        {
                            var card = c.State.GetCard(hurt.Snapshot.CardId);
                            if (card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == hurt.Snapshot.ZoneChangeCount) card.IsExiledIfDying = true;
                        }
                    });
                }
                var cards = _scope.That ?? _scope.It;
                return cards == null ? null : new Act(c =>
                {
                    foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield)) card.IsExiledIfDying = true;
                });
            }
            match = Empowers.Match(text);
            if (match.Success && IsYou)
            {
                var n = match.Groups["n"].Value;
                var count = n.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? _scope.ThatMuch : ParseNumber(n);
                return count == null ? null : new Script(c => AfterThatScripts.EmpowerJace(c, count));
            }
            return null;
        }

        private Condition ParseAfterThatCondition(string text)
        {
            if (!YouControlled.IsMatch(text)) return null;
            var cards = _scope.That ?? _scope.It;
            // It may still be there, because it cannot be destroyed. A target that left before does not count.
            return cards == null ? null : new Condition(text, c => cards.Find(c).Any(o => (o.Zone == ZoneType.Battlefield ? o.ControllerId : o.LastKnown?.ControllerId) == c.ControllerId));
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] AfterThatPassages =
        {
            new Rule(@"(?<first>Counter target [^.]+? unless its controller pays [^.]+)\. If that spell is countered this way, exile it instead of putting it into its owner's graveyard\.(?<rest>.*)", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is UnlessPays unless) || !(unless.Otherwise is CounterSpell counter)) return null;
                counter.Exiles = true;
                return p.Then(m, unless);
            }),
            new Rule(@"(?<first>Counter target [^.]+? unless its controller pays [^.]+)\. If they do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is UnlessPays unless)) return null;
                var then = p.ParseSentence(m.Groups["then"].Value);
                if (then == null) return null;
                unless.IfPaid = then;
                return p.Then(m, unless);
            }),
            new Rule(@"(?<first>Target (?:player|opponent) mills two cards)\. If two (?<land>nonland )?cards that share a color were milled this way, repeat this process\.", (p, m) =>
            {
                var mill = p.ParseSentence(m.Groups["first"].Value);
                return mill == null ? null : new Script(c => AfterThatScripts.RepeatForColors(c, mill, m.Groups["land"].Success));
            }),
            // "Copy that spell. If you've completed a dungeon, copy that spell twice instead." New targets are for a single copy too.
            new Rule(@"(?<copy>Copy (?:it|that spell|target instant or sorcery spell(?: you control)?))\. If (?<if>[^.,]+), copy that spell twice instead and you may choose new targets for the copies\.(?<rest>.*)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var copy = condition == null ? null : p.ParseEffect(m.Groups["copy"].Value + ". You may choose new targets for the copy.");
                return copy == null ? null : p.Then(m, new Conditional(condition, new Sequence(copy, copy), copy));
            })
        };
    }
}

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
    // Sentences of the newest sets. See OracleParser.NewSetsMore.cs. What they do is in Effects/MoreNewSetEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] MoreNewSetSentences =
        {
            // ---------------------------------------------------------------- Two things in one sentence

            new Rule(@"(?<who>~|it|that creature) has base power (?<n>\d+) and (?<more>gains [^.]+?) until end of turn", (p, m) =>
                p.ParseClause($"{m.Groups["who"].Value} has base power {m.Groups["n"].Value} until end of turn") is Effect first && p.ParseClause($"{m.Groups["who"].Value} {m.Groups["more"].Value} until end of turn") is Effect second
                    ? new Sequence(first, second) : null),
            new Rule(@"(?<deals>~ deals # damage to [^.,]+?) and (?<more>gains [a-z ]+ until end of turn)", (p, m) =>
                p.ParseSentence(m.Groups["deals"].Value) is Effect first && p.ParseClause("~ " + m.Groups["more"].Value) is Effect second ? new Sequence(first, second) : null),
            new Rule("if (?<if>[^,]+), (?<then>whenever .+? this turn, .+)", (p, m) =>
                p.ParseCondition(m.Groups["if"].Value) is Condition condition && p.ParseSentence(m.Groups["then"].Value) is Effect then ? new Conditional(condition, then) : null),
            // Both are gone at the same moment.
            new Rule("(?:it|~) and (?<cards>(?:up to one )?(?:other )?target [^.,]+?) phase out", (p, m) => p._isSpell ? null : p.On(m, cards =>
                new PhaseOut(new CardSet("both of them", c => CardSet.Source.Find(c).Concat(cards.Find(c)).Distinct().ToList())))),
            new Rule(@"(?<who>it|that permanent|that creature|~) gains (?<keywords>[a-z ]+), ""(?<one>[^""]+?),?"",? and ""(?<two>[^""]+)""", (p, m) =>
            {
                var who = Regex.Replace(m.Groups["who"].Value, "^that permanent$", "it", Options);
                var steps = new[] { m.Groups["keywords"].Value, $"\"{m.Groups["one"].Value.TrimEnd('.')}.\"", $"\"{m.Groups["two"].Value.TrimEnd('.')}.\"" }.Select(has => p.ParseClause($"{who} gains {has}")).ToArray();
                return steps.Contains(null) ? null : new Sequence(steps);
            }),

            // ---------------------------------------------------------------- For a while

            new Rule("gain control of (?<cards>target .+?) until the end of your next turn", (p, m) => p.On(m, cards => new GainControl(cards, Duration.UntilEndOfYourNextTurn))),
            new Rule(@"(?<cards>it|that creature|that permanent|~) gains ""(?<gained>[^""]+)"" until the end of your next turn", (p, m) =>
                ParseQuoted(m.Groups["gained"].Value) is CardBehavior gained ? p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Abilities = gained }) { Duration = Duration.UntilEndOfYourNextTurn }) : null),
            new Rule("until the end of your next turn, (?<cards>target creature(?: [^.,]+)?) attacks that player each combat if able", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? p.On(m, cards => new ChangeUntilEot(cards, c => new Modification { Keywords = who.Find(c).Take(1).Select(player => Keyword.MustAttackPlayer + player.PlayerId).ToArray() })
                {
                    Duration = Duration.UntilEndOfYourNextTurn
                }) : null),
            new Rule("whenever (?<cards>that creature|it) attacks (?<whom>a player|the monarch) this turn, (?<then>.+)", (p, m) => p.WatchWithTargets(m.Value, p.FindMeant(m.Groups["cards"].Value), TriggerType.Attacks,
                m.Groups["then"].Value, Duration.EndOfTurn, true, (e, c) => e.DoneTo is int player && (m.Groups["whom"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase) || c.State.MonarchId == player))),

            new Rule("(?:until end of turn, )?whenever (?<all>.+)", (p, m) => p.ParseWheneverThisTurn(m.Groups["all"].Value, m.Value)),

            // ---------------------------------------------------------------- Cards that go somewhere

            // Names with a comma.
            new Rule(@"you may search your library for a card named (?<name>[A-Z][^.,]+, [^.,]+), reveal it, put it into your hand, then shuffle", (p, m) =>
            {
                var name = m.Groups["name"].Value;
                return new OptionalMay($"Search your library for {name}?", new SearchLibrary(new CardFilter("card named " + name) { Where = (card, _) => card.IsNamed(name) }, ZoneType.Hand));
            }),
            // What is attached is chosen now and not targeted, so an attached card with hexproof can be chosen as well.
            new Rule("destroy up to one (?<what>Equipment|Aura) attached to (?<to>that creature|it)", (p, m) =>
            {
                var (host, what) = (p.FindMeant(m.Groups["to"].Value), p.ParsePermanents(m.Groups["what"].Value));
                if (host == null || what == null) return null;
                var attached = new CardFilter(m.Groups["what"].Value + " attached to it") { Where = (card, c) => what.Matches(card, c) && host.Find(c).Any(o => card.AttachedToId == o.InstanceId) };
                return new Sequence(new ChooseCards(PlayerSet.You, attached, ZoneType.Battlefield, 1) { IsUpTo = true, Sentence = m.Value }, new DestroyPermanent(CardSet.Selected));
            }),
        };
    }
}

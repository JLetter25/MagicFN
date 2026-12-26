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
    // Sentences of the newest sets. See OracleParser.NewSets.cs. What they do is in Effects/NewSetEffects.cs when it takes more than a few lines.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] NewSetSentences =
        {
            // ---------------------------------------------------------------- What players do, and what can happen to them

            new Rule("(?:that player|that opponent|they) can't attack you(?<all> or permanents you control)? during (?:their|that player's) next turn", (p, m) =>
            {
                var (who, onlyYou) = (p._scope.ThatPlayer, !m.Groups["all"].Success);
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) MiddleScripts.KeepAway(c, player.PlayerId, onlyYou);
                });
            }),
            new Rule("until (?:that player's|their) next turn, they (?<one>gain [^,]+?) and their (?<two>life total can't change)", (p, m) =>
            {
                var rules = new[] { "You " + m.Groups["one"].Value, "Your " + m.Groups["two"].Value }.Select(p.ParseStaticRules).ToList();
                var who = p._scope.ThatPlayer;
                return who == null || rules.Contains(null) ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) foreach (var rule in rules.SelectMany(r => r)) c.Game.AddRule(c.Source, player.PlayerId, rule, Duration.UntilYourNextTurn);
                });
            }),
            new Rule("another player of your choice (?<does>may .+)", (p, m) =>
            {
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                return p.ParseSentence("that player " + m.Groups["does"].Value) is Effect does ? new Sequence(new ChooseOpponent(PlayerSet.Opponents, false), does) : null;
            }),
            new Rule("gain control of (?<cards>.+) for as long as (?:they're|that player is) the monarch", (p, m) =>
            {
                var who = p._scope.ThatPlayer;
                return who == null ? null : p.On(m, cards => new WhileSo(new GainControl(cards, Duration.Permanent), c =>
                {
                    var monarch = who.Find(c).FirstOrDefault();
                    return () => monarch != null && c.State.MonarchId == monarch.PlayerId;
                }));
            }),

            // ---------------------------------------------------------------- Spells

            new Rule("counter up to (?<n>#) target (?<what>spells(?: and/or abilities)?)", (p, m) =>
            {
                var steps = new List<Effect>();
                for (var i = 0; i < WordIn(m, "n"); i++)
                {
                    var one = p.ParseClause(m.Groups["what"].Value.Contains("abilities") ? "counter target spell, activated ability, or triggered ability" : "counter target spell");
                    if (one == null) return null;
                    steps.Add(one);
                    var spec = p._scope.Targets[p._scope.Targets.Count - 1];
                    spec.IsOptional = spec.CanStop = spec.IsDistinct = true;
                }
                return steps.Count < 2 ? null : new Sequence(steps.ToArray());
            }),
            new Rule("copy (?<what>target [a-z ]*?spell (?:an opponent controls|you don't control))(?<twice> twice)?", (p, m) =>
            {
                var index = p.AddStackTarget(m.Groups["what"].Value.Replace("an opponent controls", "you don't control"));
                return index < 0 ? null : p._scope.Copied = new CopyOnStack(c => StackTargets.Find(c, index), m.Groups["twice"].Success ? 2 : 1);
            }),

            // ---------------------------------------------------------------- Cards that go somewhere

            new Rule("its owner puts it into their library (?<place>second|third) from the top or on the bottom", (p, m) =>
            {
                if (p._scope.It is not CardSet it) return null;
                var (n, place) = (m.Groups["place"].Value.ToLowerInvariant() == "second" ? 2 : 3, m.Groups["place"].Value.ToLowerInvariant());
                return p.ParseClause("put it on the bottom of its owner's library") is Effect bottom
                    ? new AskPlayer(PlayerSet.OwnerOf(it), "Where in the library does it go?", new PutIntoLibraryAt(it, n), bottom) { Answers = (Wording.Capitalize(place) + " from the top", "On the bottom") } : null;
            }),
            new Rule("put (?<what>(?:up to one )?target [a-z ]*?card from defending player's graveyard) onto the battlefield under your control tapped and attacking", (p, m) =>
                p.ParseClause($"put {m.Groups["what"].Value} onto the battlefield tapped under your control") is Effect put ? new Sequence(put, new JoinAttack(CardSet.Selected)) : null),

            new Rule("return ~ to its owner's hand and up to one (?<what>[a-z ]*?card) milled this way to the battlefield under your control", (p, m) =>
            {
                var (back, what) = (p.ParseClause("return ~ to its owner's hand"), p.ParsePileCards(m.Groups["what"].Value));
                return back == null || what == null ? null : new Sequence(back, new Script(c => SeldomDeed.TakeBuried(c, what, 1, isUpTo: true, toHand: false, isTapped: false)));
            }),
            new Rule("return ~ from your graveyard to the battlefield (?<tapped>tapped and )?transformed", (p, m) =>
                new Script(c => PlainScripts.ReturnTransformed(c, CardSet.Source, isYours: true, isTapped: m.Groups["tapped"].Success))),

            // ---------------------------------------------------------------- What cards become

            // It is no creature during that time, because it loses its other card types (205.1a).
            new Rule(@"(?<cards>it|~) becomes an? (?<type>land|artifact|enchantment) and gains ""(?<gained>[^""]+)"" until your next turn", (p, m) =>
                ParseQuoted(m.Groups["gained"].Value) is CardBehavior gained ? p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { ReplacesTypes = true, AddTypes = new[] { Wording.Capitalize(m.Groups["type"].Value.ToLowerInvariant()) }, Abilities = gained })
                {
                    Duration = Duration.UntilYourNextTurn
                }) : null),

            // ---------------------------------------------------------------- Counters

            new Rule("put an? (?<type>[^ ]+) counter on one of them", (p, m) =>
                p._scope.It is CardSet them ? new Script(c => NewSetScripts.PutOnOne(c, them, m.Groups["type"].Value.ToLowerInvariant())) : null),

            // ---------------------------------------------------------------- Damage

            new Rule("each (?<who>[^,.]+? you control) deals damage equal to its power to (?<to>that creature)", (p, m) =>
            {
                var (from, to) = (p.ParsePermanents(m.Groups["who"].Value), p.ParseCards(m.Groups["to"].Value));
                return from == null || to == null ? null : new Act(c =>
                    c.Game.DealDamage(to.Find(c).SelectMany(hurt => from.FindIn(ZoneType.Battlefield, c).Select(card => (card.InstanceId, GameTarget.Card(hurt.InstanceId), card.Power))).ToList()));
            }),

            new Rule("whenever damage from an? (?<from>[a-z]+) is prevented this way, (?<then>.+)", (p, m) =>
            {
                var (shield, from) = (p._scope.Shield, p.ParsePermanents(m.Groups["from"].Value));
                if (shield == null || from == null) return null;
                p._scope.ThatMuch = Amount.OfPrevented;
                p._scope.Mention(NewSetScripts.PreventedSource);
                if (p.ParseWhenYouDo(Wording.Capitalize(m.Groups["then"].Value) + ".", NewSetScripts.PreventedSource) is not Effect then) return null;
                (shield.Then, shield.ThenOnlyFrom, shield.IsForEachSource) = (then, from, true);
                p._scope.Shield = null;
                return new Sequence();
            }),
        };
    }
}

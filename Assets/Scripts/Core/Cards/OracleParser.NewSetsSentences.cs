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

            // The opponent is chosen by you, and it returns with nothing of what was on it.
            new Rule("exile ~, then return (?:it|~) to the battlefield under an opponent's control", (p, m) =>
                p._isSpell ? null : new Sequence(new ChooseOpponent(PlayerSet.Opponents, false), new Script(c => NewSetScripts.GoTo(c, ChooseOpponent.Chosen)))),

            new Rule("~ and (?<others>(?:up to one )?(?:other )?target [^.,]+?) can't be blocked this turn", (p, m) =>
                p.ParseClause("~ can't be blocked this turn") is Effect own && p.ParseClause(m.Groups["others"].Value + " can't be blocked this turn") is Effect others ? new Sequence(own, others) : null),

            // ---------------------------------------------------------------- Later

            new Rule("when (?<cards>that creature|it) (?<what>dies|leaves the battlefield)(?<turn> this turn)?, (?<then>.+)", (p, m) => p.WatchWithTargets(m.Value, p.FindMeant(m.Groups["cards"].Value),
                m.Groups["what"].Value.StartsWith("d", StringComparison.OrdinalIgnoreCase) ? TriggerType.Dies : TriggerType.LeavesBattlefield, m.Groups["then"].Value, m.Groups["turn"].Success ? Duration.EndOfTurn : Duration.Permanent, false)),
            new Rule("until (?:(?<turn>end of turn)|your next turn), whenever (?:any|one) of those creatures (?<what>deals combat damage to a player|attacks|dies), (?<then>.+)", (p, m) =>
            {
                var what = m.Groups["what"].Value.ToLowerInvariant();
                return p.WatchWithTargets(m.Value, p._scope.Those ?? p._scope.It, what[0] == 'a' ? TriggerType.Attacks : what == "dies" ? TriggerType.Dies : TriggerType.DealsCombatDamage, m.Groups["then"].Value,
                    m.Groups["turn"].Success ? Duration.EndOfTurn : Duration.UntilYourNextTurn, true);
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

            // It is cast now, for its normal cost (608.2g).
            new Rule("you may cast (?<what>an? [^.,]*?spell) from among (?:(?:the )?cards (?<own>you own )?(?<with>exiled with ~)|those cards|them)", (p, m) =>
            {
                p.MentionMilled();
                var (isWith, isOwn, spells) = (m.Groups["with"].Success, m.Groups["own"].Success, p.ParseSpells(m.Groups["what"].Value));
                var cards = isWith ? new CardSet("the exiled cards", c => FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && (!isOwn || o.OwnerId == c.ControllerId))) : p._scope.Those ?? p.OtherCards() ?? p._scope.That;
                return spells == null || cards == null ? null : new CastNow(cards, spells.Value.Filter) { IsFree = false };
            }),

            // ---------------------------------------------------------------- Cards that go somewhere

            new Rule("you may put an? (?<what>[^.,]+? card) from that player's graveyard onto the battlefield(?<tapped> tapped)? under your control", (p, m) =>
            {
                var (who, what) = (p._scope.ThatPlayer, p.ParsePileCards(m.Groups["what"].Value));
                if (who == null || what == null) return null;
                var filter = new CardFilter(what.Text + " in that player's graveyard") { Where = (card, c) => what.Matches(card, c) && who.Find(c).Any(o => o.PlayerId == card.OwnerId) };
                return new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Graveyard, 1) { IsUpTo = true, Sentence = m.Value },
                    new MoveToZone(CardSet.Selected, ZoneType.Battlefield) { UnderYourControl = true, IsTapped = m.Groups["tapped"].Success, SelectsCards = true });
            }),
            new Rule("(?<search>search your library for an? [^.,]+? card, put it onto the battlefield(?: tapped)?) with (?<n>#) (?<type>[^ ]+) counters? on it, then shuffle", (p, m) =>
                p.ParseSentence(m.Groups["search"].Value + ", then shuffle") is Effect search && WordIn(m, "n") > 0 ? EnterWith.Create(search, m.Groups["type"].Value.ToLowerInvariant(), WordIn(m, "n")) : null),
            new Rule("search your library for up to (?<n>#) (?<what>[^.,]+? cards), exile them, then shuffle", (p, m) => p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "s$", "")) is CardFilter what && WordIn(m, "n") > 0
                ? new Script(c => LateMiddleScripts.SearchToExile(c, what, WordIn(m, "n"), false)) : null),
            // What is asked already names the cards, so there is one question and not two.
            new Rule("you may return one of them to the battlefield(?<tapped> tapped)? under its owner's control with (?<n>#) (?<type>[^ ]+) counters? on it", (p, m) => (p._scope.Those ?? p._scope.It) is CardSet cards && WordIn(m, "n") > 0
                ? new ReturnOne(cards) { IsTapped = m.Groups["tapped"].Success, Counters = (m.Groups["type"].Value.ToLowerInvariant(), WordIn(m, "n")) } : null),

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

            new Rule("(?<mill>[^,]+? mills? (?:a card|# cards)), then puts? (?:each|all) (?<what>[^,.]+?) cards? milled this way into (?:your|their) hand", (p, m) =>
            {
                var mill = p.ParseClause(m.Groups["mill"].Value);
                var what = mill == null ? null : p.ParsePileCards(m.Groups["what"].Value + " card");
                return what == null ? null : new Sequence(mill, new Act(c => c.Game.MoveCards(c.FindMilled().Where(o => what.Matches(o, c)).Select(o => o.InstanceId).ToList(), ZoneType.Hand)));
            }),
            new Rule("(?:return|put) (?<cards>(?:up to one )?(?:other )?target (?:Aura or Equipment|Aura|Equipment) card(?: with [^.]+?)? from your graveyard) (?:to|onto) the battlefield attached to (?<to>that token|that creature|it|~|target creature you control)", (p, m) =>
            {
                var to = m.Groups["to"].Value.StartsWith("target", StringComparison.OrdinalIgnoreCase) ? null : p.FindMeant(m.Groups["to"].Value);
                return p.On(m, cards => (to ?? p.ParseCards(m.Groups["to"].Value)) is CardSet host ? new Script(c => SceneScripts.PutAttached(c, cards.Find(c).ToList(), host)) : null);
            }),
            new Rule(@"search your hand and/or library for an? (?<what>[^.,]+? card), put it onto the battlefield, and if you search your library this way, shuffle", (p, m) =>
            {
                if (p.ParsePileCards(m.Groups["what"].Value) is not CardFilter filter) return null;
                p._scope.Mention(CardSet.Selected);
                return new SearchLibraryAndGraveyard(new CardFilter(filter.Text) { Where = (card, c) => filter.Matches(card, c) && card.Face.IsPermanent }, ZoneType.Battlefield) { InHand = true };
            }),

            // ---------------------------------------------------------------- What cards become

            // It keeps its supertypes and its other abilities (205.1b), so a legend stays one, with another name.
            new Rule("it's an? (?<type>land|artifact|enchantment) named (?<name>[A-Z][A-Za-z' -]+)", (p, m) => p._scope.It is CardSet it ? new ChangeUntilEot(it, _ => new Modification
            {
                ReplacesTypes = true, AddTypes = new[] { Wording.Capitalize(m.Groups["type"].Value.ToLowerInvariant()) }, Name = m.Groups["name"].Value
            }) { Duration = Duration.Permanent } : null),
            new Rule(@"(?:they're|it's an?) (?<type>[A-Z][a-z]+) (?<kind>artifact|enchantment|land)s? with ""(?<has>[^""]+)""", (p, m) =>
            {
                var (cards, type, has) = (p._scope.It ?? p._scope.Those, ParseType(m.Groups["type"].Value), ParseQuoted(m.Groups["has"].Value));
                return cards == null || type == null || has == null ? null : new ChangeUntilEot(cards, _ => new Modification
                {
                    ReplacesTypes = true, AddTypes = new[] { Wording.Capitalize(m.Groups["kind"].Value.ToLowerInvariant()), type }, Abilities = has
                }) { Duration = Duration.Permanent };
            }),
            new Rule("(?<cards>(?:up to one )?(?:other )?target creature(?: you control)?|that creature|it|~) gains all creature types", (p, m) =>
                p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { AddsEveryCreatureType = true }) { Duration = Duration.Permanent })),
            new Rule("you may have ~ become a copy of an? (?<what>[^.]+? card) from among those cards until end of turn", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter what ? new Script(c => NewSetScripts.CopyOneThatLeft(c, what)) : null),
            // It is no creature during that time, because it loses its other card types (205.1a).
            new Rule(@"(?<cards>it|~) becomes an? (?<type>land|artifact|enchantment) and gains ""(?<gained>[^""]+)"" until your next turn", (p, m) =>
                ParseQuoted(m.Groups["gained"].Value) is CardBehavior gained ? p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { ReplacesTypes = true, AddTypes = new[] { Wording.Capitalize(m.Groups["type"].Value.ToLowerInvariant()) }, Abilities = gained })
                {
                    Duration = Duration.UntilYourNextTurn
                }) : null),

            // ---------------------------------------------------------------- Counters

            new Rule("put an? (?<type>[^ ]+) counter on one of them", (p, m) =>
                p._scope.It is CardSet them ? new Script(c => NewSetScripts.PutOnOne(c, them, m.Groups["type"].Value.ToLowerInvariant())) : null),

            new Rule("put the same number and kind of counters on (?<cards>~|it)", (p, m) => p.On(m, cards => new Act(c =>
            {
                if (c.Trigger?.CounterType is string type) foreach (var card in cards.Find(c).ToList()) c.Game.AddCounters(card.InstanceId, type, c.Trigger.Amount);
            }))),

            // ---------------------------------------------------------------- Damage

            // All of it is dealt at the same moment. "That creature's controller" is who controls it then.
            new Rule(@"(?<from>~|it) deals (?<one>#) damage to (?<a>[^.,]+?) and (?<two>#) damage to (?<b>[^.,]+)", (p, m) =>
            {
                if (!(p.ParseSentence($"{m.Groups["from"].Value} deals {m.Groups["one"].Value} damage to {m.Groups["a"].Value}") is DealDamage first)) return null;
                if (!(p.ParseSentence($"{m.Groups["from"].Value} deals {m.Groups["two"].Value} damage to {m.Groups["b"].Value}") is DealDamage second)) return null;
                first.Together = second;
                return first;
            }),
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

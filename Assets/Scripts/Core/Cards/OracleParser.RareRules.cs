#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Rules that hardly any card needs, such as changing the text of another card (612). They are only used for lines that nothing else explains.
    internal sealed partial class OracleParser
    {
        private const string WordKinds = "color word|basic land type|creature type";

        private static readonly Rule[] RareRuleSentences =
        {
            new Rule($@"change the text of (?<cards>.+?) by replacing all instances of one (?<what>{WordKinds}) with (?<to>another|[A-Z][a-z]+)(?: or one (?<or>{WordKinds}) with another)?(?<until> until end of turn)?", (p, m) =>
                p.ParseTextChange(m, null)),
            new Rule(@"(?<what>put (?:an?|[a-z]+) \+1/\+1 counters? on each creature|destroy all creatures) in the sector of your choice", (p, m) =>
            {
                var number = Regex.Match(m.Groups["what"].Value, "^put ([a-z]+) ", Options);
                Effect effect = number.Success ? new AddCounters(CardSet.Selected, CounterType.PlusOnePlusOne, Math.Max(1, ParseWord(number.Groups[1].Value))) : new DestroyPermanent(CardSet.Selected);
                return new Script(c => SectorScripts.ForOne(c, effect));
            }),
            new Rule("creatures in each sector can be blocked this turn only by creatures in the same sector", (p, m) => new Act(c => SectorScripts.Separate(c, m.Value))),
            new Rule("(?<verb>exile|destroy) (?<one>target [^,]+?) and all other (?<two>[^,]+? with the same name as that [a-z]+)(?<from>)(?<after> until ~ leaves the battlefield)?", (p, m) => p.ParseWithSameName(m)),
            new Rule("(?<verb>)(?<one>target creature) and all other (?<two>[^,]+? with the same name as that creature)(?<from>)(?<after> gets? .+)", (p, m) => p.ParseWithSameName(m)),
            new Rule("discard (?<cards>it|that card)", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var hand in cards.Find(c).Where(o => o.Zone == ZoneType.Hand).GroupBy(o => o.OwnerId)) c.Game.Discard(hand.Key, hand.Select(o => o.InstanceId).ToList());
            }))),
            // Each of them is a source of its own, and all of it is dealt at the same time.
            new Rule("(?<cards>.+?) each deal damage equal to their power to (?<to>(?:another )?target .+)", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["cards"].Value);
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new Act(c => c.Game.DealDamage(from.Find(c).SelectMany(source => to.Find(c).Select(hurt => (source.InstanceId, GameTarget.Card(hurt.InstanceId), source.Power))).ToList()));
            }),
            // Nobody has teammates here (102.4).
            new Rule("each of your teammates creates .+", (p, m) => new Nothing()),
            // It loses its other card types (205.1a).
            new Rule("(?<cards>it|~) becomes an enchantment", (p, m) => p.On(m, cards =>
                new ChangeUntilEot(cards, _ => new Modification { ReplacesTypes = true, AddTypes = new[] { "Enchantment" } }) { Duration = Duration.Permanent })),
        };

        private static readonly Rule[] RareRulePassages =
        {
            new Rule($@"Change the text of (?<cards>[^.""]+?) by replacing all instances of one (?<what>creature type) with (?<to>another)\. The new creature type can't be (?<not>[A-Z][a-z]+)\.", (p, m) =>
                ParseType(m.Groups["not"].Value) is string not ? p.ParseTextChange(m, not) : null),
            new Rule(@"(?<change>Change the text of target (?<what>[a-z ]+?) you control) that doesn't have cumulative upkeep(?<how> by replacing all instances of one color word with another\.) That enchantment gains ""(?<gained>Cumulative upkeep [^""]+)""", (p, m) =>
            {
                var (first, gained) = (p.ParseEffect(m.Groups["change"].Value + m.Groups["how"].Value), ParseQuoted(m.Groups["gained"].Value));
                if (first == null || gained == null) return null;
                var cards = p._scope.Targets.Last().Cards;
                var before = cards.Where;
                cards.Where = (card, c) => before?.Invoke(card, c) != false && !card.Effective.Triggers.Any(t => t.Text.StartsWith("Cumulative upkeep", StringComparison.OrdinalIgnoreCase));
                return new Sequence(first, new ChangeUntilEot(CardSet.Target(p._scope.Targets.Count - 1), _ => new Modification { Abilities = gained }) { Duration = Duration.Permanent });
            }),
            new Rule(@"Choose (?<cards>two target creatures)\. For as long as ~ remains on the battlefield, exchange the text boxes of those creatures\.", (p, m) =>
                p.On(m, cards => new Act(c => TextScripts.ExchangeBoxes(c, cards)))),
        };

        private static readonly Reading<object>[] UnusualLines =
        {
            // A keyword in quotation marks has the full stop of its sentence: gains "Cumulative upkeep {1}."
            new Reading<object>("(?<keyword>[A-Z][a-z]+(?: [a-z]+)? MANA)\\.", (p, m) => p.TryAddKeyword(m.Groups["keyword"].Value) ? (object)true : null),
            // 612.6
            new Reading<object>("As long as the top card of your graveyard is a creature card, ~ has the full text of that card and has the text \"(?<more>[^\"]+)\"\\.?", (p, m) =>
            {
                var more = ParseQuoted(m.Groups["more"].Value);
                if (more == null) return null;
                p._behavior.FullTextOfTopCard = new CopyChanges { MoreText = m.Groups["more"].Value };
                p._behavior.FullTextOfTopCard.Abilities.Include(more);
                return true;
            }),
            // 612.7
            new Reading<object>("(?<first>Equipped creature gets [^.]+?) and has all names of nonlegendary creature cards in addition to its name\\.", (p, m) =>
                p.TryLine(m.Groups["first"].Value + ".") ? (object)(p._behavior.GivesCreatureNames = true) : null),
        };

        private static readonly Reading<CardSet>[] UnusualCards =
        {
            new Reading<CardSet>("(?<one>(?:[a-z ]+ )?target .+?) and (?<two>(?:up to one )?(?:other|another) target .+)", (p, m) =>
            {
                var one = p.ParseCards(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseCards(m.Groups["two"].Value);
                return two == null ? null : p._scope.Mention(new CardSet("the targets", c => one.Find(c).Concat(two.Find(c)), c => one.Recall(c).Concat(two.Recall(c))));
            }),
        };

        private static readonly StaticRule[] UnusualStatics =
        {
            // Whether it can attack depends on whom (508.1c).
            new StaticRule("~ can't attack unless (?:defending player (?<limit>.+)|you control more (?<more>.+) than defending player)", (p, m) =>
            {
                var more = m.Groups["more"].Success ? p.ParsePermanents(m.Groups["more"].Value) : null;
                var limit = more == null ? p.ParseDefenderLimit(m.Groups["limit"].Value) : (who, c) => c.Controller.Battlefield.Count(o => more.Matches(o, c)) > who.Battlefield.Count(o => more.Matches(o, c));
                return limit == null ? null : Only(m, new RuleChange(RuleType.AttackBan)
                {
                    Cards = p.ParseRuleCards("~"), Forbids = (state, card, _, defenderId) => !limit(state.GetPlayer(defenderId), new EffectContext(state, card, card.ControllerId))
                });
            }),
            // 704.5r: the ones that are too many are removed as soon as there is time for it.
            new StaticRule("~ can't have more than (?<n>[a-z]+) (?<type>[a-z]+) counters on it", (p, m) => ParseWord(m.Groups["n"].Value) is int n && n > 0
                ? Only(m, new RuleChange(RuleType.CounterLimit) { Number = n, CounterType = m.Groups["type"].Value }) : null),
        };

        private static readonly Reading<Condition>[] UnusualConditions =
        {
            new Reading<Condition>("there is an? (?<what>.+) on the battlefield", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? new Condition(m.Value, c => c.State.Battlefield.Any(o => filter.Matches(o, c))) : null),
            new Reading<Condition>("you control more (?<what>.+) than attacking player", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter && filter.Side == Side.Any
                    ? new Condition(m.Value, c => c.Controller.Battlefield.Count(o => filter.Matches(o, c)) > c.State.GetPlayer(c.State.ActivePlayerId).Battlefield.Count(o => filter.Matches(o, c))) : null),
            new Reading<Condition>("~ started the turn untapped", (p, m) => p.AboutThis(new Condition(m.Value, c => c.IsSourceStillThere && c.Source.StartedTurnUntapped))),
            new Reading<Condition>("an opponent has been dealt damage this turn", (p, m) =>
                new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId != c.ControllerId))),
            new Reading<Condition>("~'s (?<what>power|toughness) is (?<n>\\d+) or (?<limit>greater|less)", (p, m) =>
            {
                var (n, isPower, isMinimum) = (int.Parse(m.Groups["n"].Value), m.Groups["what"].Value == "power", m.Groups["limit"].Value == "greater");
                int Value(EffectContext c) => isPower ? c.Remember(c.Source).Power : c.Remember(c.Source).Toughness;
                return p.AboutThis(new Condition(m.Value, c => isMinimum ? Value(c) >= n : Value(c) <= n));
            }),
            new Reading<Condition>("~ has (?<keyword>[a-z ]+)", (p, m) => ParseKeywords(m.Groups["keyword"].Value) is string[] keywords && keywords.Length == 1
                ? p.AboutThis(new Condition(m.Value, c => c.Source.HasKeyword(keywords[0]))) : null),
        };

        /// <summary>"If ~ started the turn untapped, put a counter on it": it is ~.</summary>
        private Condition AboutThis(Condition condition)
        {
            _scope.Mention(CardSet.Source);
            return condition;
        }

        /// <summary>"Controls an Island", "is poisoned": what has to be so for the player who is attacked.</summary>
        private Func<PlayerState, EffectContext, bool> ParseDefenderLimit(string text)
        {
            switch (text)
            {
                case "is poisoned": return (who, _) => who.PoisonCounters > 0;
                case "is the monarch": return (who, c) => c.State.MonarchId == who.PlayerId;
                case "controls an enchantment or an enchanted permanent":
                    return (who, c) => who.Battlefield.Any(o => o.Effective.HasType("Enchantment") || c.State.Battlefield.Any(aura => aura.AttachedToId == o.InstanceId && aura.Effective.HasType("Aura")));
                case "has seven or more cards in their graveyard": return (who, _) => who.Graveyard.Count(o => !o.IsToken) >= 7;
                default: return ParsePlayerLimit("who " + text);
            }
        }

        // ---------------------------------------------------------------- What is so (603.8)

        private static readonly Regex HoldsNow = new Regex(@"^(?:there (?:is|are) .+|no .+ (?:is|are) on the battlefield|(?:you|a player|an opponent) (?:have|has|controls?) .+|~ (?:has|is) .+|~'s (?:power|toughness) is .+)$", Options);

        /// <summary>"When a player has no cards in hand": something that is so, and not something that happens. Any condition can be one.</summary>
        private List<TriggerCondition> ParseRareState(string text)
        {
            var condition = HoldsNow.IsMatch(text) ? ParseCondition(text) : null;
            if (condition == null) return null;
            ForgetEvent();
            _scope.Mention(CardSet.Source);
            return One(new TriggerCondition(TriggerType.StateHolds) { Fits = (_, c) => condition.IsMet(c) });
        }

        // ---------------------------------------------------------------- Changing a text (612)

        private static WordKind ParseWordKind(string text) => text == "color word" ? WordKind.Color : text == "creature type" ? WordKind.CreatureType : WordKind.BasicLandType;

        /// <param name="m">The match with "cards", "what", "to", "or" and "until".</param>
        /// <param name="not">What the new word can't be. Null for no limit.</param>
        private Effect ParseTextChange(Match m, string not)
        {
            var kinds = new[] { m.Groups["what"], m.Groups["or"] }.Where(g => g.Success).Select(g => ParseWordKind(g.Value)).ToList();
            var to = m.Groups["to"].Value == "another" ? null : ParseType(m.Groups["to"].Value);
            if (to == null && m.Groups["to"].Value != "another") return null;
            var lasts = m.Groups["until"].Success ? Duration.EndOfTurn : Duration.Permanent;
            Effect Change(CardSet cards) => new Script(c => TextScripts.ReplaceWords(c, cards, kinds, to, not, lasts));

            if (m.Groups["cards"].Value != "target spell or permanent") return On(m, Change);
            _scope.Targets.Add(new TargetSpec("target spell or permanent", new CardFilter("permanent")) { AlsoSpells = new CardFilter("spell") });
            return Change(CardSet.Target(_scope.Targets.Count - 1));
        }
    }
}

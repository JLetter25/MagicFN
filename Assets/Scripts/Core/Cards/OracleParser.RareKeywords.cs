#pragma warning disable UAL0010, UAL0013 // The tables of what the text reader understands never change.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords that only a few cards have. Most stand for sentences, which are written here as in the official rules.
    internal sealed partial class OracleParser
    {
        private bool TryRareKeyword(Match match, string text)
        {
            var name = match.Groups["name"].Value.ToLowerInvariant();
            if (match.Groups["cost"].Success) return TryRareCostKeyword(name, match.Groups["cost"].Value, text);
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
            if (number == 0 ? TryOldKeyword(name, text) : TryOldNumberKeyword(name, number, text)) return true;
            if (_isSpell)
            {
                if (name != "conspire" || number > 0) return false;
                AddConspire(text);
                return true;
            }
            if (number == 0)
            {
                switch (name)
                {
                    case "provoke": return Expand("Whenever ~ attacks, you may have target creature defending player controls block ~ this combat if able. If you do, untap that creature.");
                    case "ingest": return Expand("Whenever ~ deals combat damage to a player, that player exiles the top card of their library.");
                    case "conspire":
                        AddConspire(text);
                        return true;
                }
                return false;
            }
            switch (name)
            {
                case "rampage": return Expand($"Whenever ~ becomes blocked, it gets +{number}/+{number} until end of turn for each creature blocking it beyond the first.");
                case "soulshift": return Expand($"When ~ is put into a graveyard from the battlefield, you may return target Spirit card with mana value {number} or less from your graveyard to your hand.");
                case "absorb": return Expand($"If a source would deal damage to ~, prevent {number} of that damage.");
                case "frenzy": return Expand($"Whenever ~ attacks and isn't blocked, it gets +{number}/+0 until end of turn.");
                case "tribute":
                    _behavior.Enters = _behavior.Enters ?? new EntersRule();
                    _behavior.Enters.Tribute = number;
                    return true;
                case "amplify":
                    _behavior.Enters = _behavior.Enters ?? new EntersRule();
                    _behavior.Enters.Amplifies.Add(number);
                    return true;
            }
            return false;
        }

        private bool TryRareCostKeyword(string name, string costText, string text)
        {
            var cost = ParseCost(costText);
            if (cost == null || cost.TapsSource || cost.SacrificesSource || cost.RemovesCounterType != null) return false;
            if (TryOldCostKeyword(name, cost, costText, text)) return true;
            switch (name)
            {
                case "surge":
                    // Nobody has teammates here (102.4).
                    AddAlternative("Surge", cost, new Condition("you have cast another spell this turn", c => c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId)));
                    return true;

                case "transfigure":
                    if (_isSpell || cost.HasX) return false;
                    cost.SacrificesSource = true;
                    _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new SearchLibrary(new CardFilter("creature card with the same mana value", "Creature")
                    {
                        Where = (card, c) => card.ManaValue == c.Remember(c.Source).ManaValue
                    }, ZoneType.Battlefield))) { IsSorcerySpeed = true });
                    return true;
            }
            return false;
        }

        /// <summary>Two creatures that each share a color with the spell are tapped for a copy of it. Several of these are paid one by one (702.78b).</summary>
        private void AddConspire(string text)
        {
            var helpers = new CardFilter("untapped creatures you control that share a color with it", "Creature")
            {
                Side = Side.You, Where = (card, c) => c.SpellColors.Intersect(card.Effective.Colors).Any()
            };
            _behavior.CastingOptions.Add(new CastingOption("Conspire") { Extra = new Cost { TapCount = 2, Tap = helpers } });
            AddTrigger(text, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new CopyOnStack(StackTargets.OfTrigger) { MayChooseTargets = true }, WasPaid("Conspire"));
        }

        // ---------------------------------------------------------------- Sentences

        private static readonly Rule[] RareKeywordSentences =
        {
            new Rule("recruit", (p, m) => p.ParseEffect("Draw a card, then discard a card. If you discarded a nonland card this way, create a 1/1 white Human Soldier creature token.")),
            new Rule(@"(?<cards>it|~|that creature|that token|they|those creatures|those tokens) gains? (?<keywords>[a-z, ]+?),? and ""(?<quoted>[^""]+)""", (p, m) =>
            {
                var (keywords, abilities) = (ParseKeywords(m.Groups["keywords"].Value), ParseQuoted(m.Groups["quoted"].Value));
                return keywords == null || abilities == null ? null
                    : p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Keywords = keywords, Abilities = abilities }) { Duration = Duration.Permanent });
            }),
        };

        private static readonly Rule[] RareKeywordPassages =
        {
            new Rule(@"You may have (?<cards>target creature[^.""]*?) block (?<whom>it|~) this combat if able\. If you do, untap (?:that creature|it)\.", (p, m) =>
            {
                var whom = m.Groups["whom"].Value == "~" ? CardSet.Source : p._scope.It;
                var cards = whom == null ? null : p.ParseCards(m.Groups["cards"].Value);
                return cards == null ? null : new OptionalMay("Untap the target and let it block this creature if it can?", new Act(c =>
                {
                    foreach (var blocker in cards.Find(c))
                    {
                        foreach (var attacker in whom.Find(c)) c.State.Combat?.RequiredBlocks.Add(new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));
                        c.Game.SetTapped(blocker.InstanceId, false);
                    }
                }) { Needs = c => cards.Find(c).Any() });
            }),
        };

        // ---------------------------------------------------------------- Lines

        private static readonly Reading<object>[] RareKeywordLines =
        {
            new Reading<object>(@"You may cast ~ as though it had flash if (?<if>[^.]+)\.", (p, m) =>
            {
                var text = m.Groups["if"].Value;
                // A way to cast it that is there already, and is then allowed at any time.
                var used = Regex.Match(text, "^it's cast using (?<name>[a-z]+)$", Options);
                if (used.Success)
                {
                    var way = p._behavior.CastingOptions.FirstOrDefault(o => o.Name.Equals(used.Groups["name"].Value, StringComparison.OrdinalIgnoreCase));
                    if (way != null) way.IsAnyTime = true;
                    return way == null ? null : (object)true;
                }
                var more = Regex.Match(text, "^you (?<cost>.+) as an additional cost to cast it$", Options);
                if (more.Success)
                {
                    var cost = p.ParseCost(more.Groups["cost"].Value);
                    if (cost == null || cost.HasX) return null;
                    p._behavior.CastingOptions.Add(new CastingOption("With flash") { Extra = cost, IsAnyTime = true });
                    return true;
                }
                var condition = p.ParseCondition(text);
                if (condition == null) return null;
                p._behavior.CastingOptions.Add(new CastingOption("As though it had flash")
                {
                    IsAnyTime = true, Condition = new Condition(text, c => !ActionRules.IsSorceryTime(c.State, c.Controller) && condition.IsMet(c))
                });
                return true;
            }),
        };

        private static readonly Reading<Condition>[] RareKeywordConditions =
        {
            new Reading<Condition>("tribute wasn't paid", (p, m) => Condition.TributeWasNotPaid),
            new Reading<Condition>("another player spent mana to cast it", (p, m) =>
            {
                p._scope.ThatPlayer = PlayerSet.Assistant;
                return new Condition(m.Value, c => c.Trigger?.Item?.AssistantId != null);
            }),
        };

        // ---------------------------------------------------------------- Landwalk

        private static readonly StaticRule[] RareKeywordStatics =
        {
            new StaticRule(@"Creatures with (?<walk>[a-z ]*?walk)(?<all> abilities)? can be blocked as though they didn't have (?:\k<walk>|those abilities)", (p, m) =>
            {
                var walk = m.Groups["all"].Success ? null : Keyword.Landwalks.FirstOrDefault(k => Keyword.Is(k, m.Groups["walk"].Value));
                return walk == null && !(m.Groups["all"].Success && m.Groups["walk"].Value == "landwalk") ? null : Only(m, new RuleChange(RuleType.BlocksDespiteLandwalk) { Keyword = walk });
            }),
            new StaticRule(@"(?<name>Flashback|Dash|Kicker|Overload|Escape|Evoke|Madness) costs (?<who>you|your opponents) pay cost \{(?<n>\d+)\} (?<how>less|more)(?: \(as long as ~ is on the battlefield\))?", (p, m) =>
            {
                var number = int.Parse(m.Groups["n"].Value) * (m.Groups["how"].Value == "less" ? 1 : -1);
                return Only(m, new RuleChange(RuleType.OptionCostsLess) { Player = m.Groups["who"].Value == "you" ? Side.You : Side.Opponent, Keyword = Wording.Capitalize(m.Groups["name"].Value.ToLowerInvariant()), Amount = number });
            }),
            new StaticRule(@"Equip costs you pay (?<rest>cost \{\d+\} less)", (p, m) => p.ParseStaticRules($"Equip abilities you activate {m.Groups["rest"].Value} to activate")?.ToArray()),
        };
    }
}

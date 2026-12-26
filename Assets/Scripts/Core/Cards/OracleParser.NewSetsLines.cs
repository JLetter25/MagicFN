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
    // Whole lines of the newest sets, and what is always true. See OracleParser.NewSets.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        /// <summary>These begin like a keyword, but have more to say, so they are read before all keywords.</summary>
        private static readonly Regex NewSetKeyword = new Regex(@"^Equip\b.+ Activate only once each turn\.$", Options);

        /// <summary>The result is false when the line cannot do what it says.</summary>
        private static readonly Reading<object>[] NewSetLines =
        {
            // Two things about the same permanent are two abilities.
            new Reading<object>(@"(?<who>Enchanted [a-z]+)(?<one> doesn't untap during its controller's untap step) and its (?<two>activated abilities can't be activated)\.", (p, m) =>
                p.TryLine(m.Groups["who"].Value + m.Groups["one"].Value + ".") && p.TryLine($"{m.Groups["who"].Value}'s {m.Groups["two"].Value}.")),
            new Reading<object>(@"As ~ enters, look at an opponent's hand, then (?<then>choose an? [^.]+)\.", (p, m) =>
            {
                if (!p.TryLine($"As ~ enters, {m.Groups["then"].Value}.")) return null;
                (p._behavior.Enters ??= new EntersRule()).BeforeChoosing = new Script(NewSetScripts.LookAtHand);
                return true;
            }),
            new Reading<object>(@"(?<equip>Equip(?:—| ).+?\.?) Activate only once each turn\.", (p, m) =>
            {
                var count = p._behavior.Activated.Count;
                var equip = m.Groups["equip"].Value;
                if (!p.TryAddKeyword(equip.TrimEnd('.'))) return false;
                foreach (var ability in p._behavior.Activated.Skip(count)) ability.IsOncePerTurn = true;
                return p._behavior.Activated.Count > count;
            }),
            new Reading<object>(@"(?<who>Creatures[^.,]*?) can't attack you or block creatures you control\.", (p, m) =>
                p.TryLine(m.Groups["who"].Value + " can't attack you.") && p.TryLine(m.Groups["who"].Value + " can't block creatures you control.")),
            new Reading<object>(@"As ~ enters, choose odd or even\.", (p, m) =>
            {
                if (p._behavior.ChoosesTypeFrom != null) return null;
                p._behavior.ChoosesTypeFrom = OddAndEven;
                return true;
            }),
            new Reading<object>(@"(?<may>You may spend mana as though it were mana of any color to )(?<one>cast spells you don't own) or to (?<two>activate abilities of permanents you control but don't own)\.", (p, m) =>
                p.TryLine(m.Groups["may"].Value + m.Groups["one"].Value + ".") && p.TryLine(m.Groups["may"].Value + m.Groups["two"].Value + ".")),
            // The first draw of a turn that is not the one of the player's own draw step.
            new Reading<object>(@"The first time you would draw a card each turn except the first card you draw during each of your draw steps, (?<does>[^.]+ instead)\.", (p, m) =>
            {
                var count = p._behavior.Statics.Count;
                if (!p.TryLine($"The first time you would draw a card each turn, {m.Groups["does"].Value}.") || p._behavior.Statics.Count != count + 1) return false;
                return p._behavior.Statics[count].Rule.ExceptFirstInDrawStep = true;
            }),
            // The color of the reduction counts as well, so it is more than a number (118.7).
            new Reading<object>(@"(?:This spell|~) costs (?<less>(?:\{\d+\})?(?:\{[WUBRG]\})+) less to cast if it targets (?<what>an? [^.]+? spell)\.", (p, m) =>
            {
                if (!p._isSpell || p.ParseSpells(m.Groups["what"].Value)?.Filter is not CardFilter spells) return false;
                p._behavior.ColoredCostsLessForSpell = (ManaCost.Parse(m.Groups["less"].Value), spells);
                return true;
            }),
        };

        private static readonly string[] OddAndEven = { "Odd", "Even" };

        // ---------------------------------------------------------------- What is always true

        private const string EntersThisWay = @"(?:\. If you (?:cast an? (?:(?<kind>[a-z]+) )?spell this way|do), (?:that [a-z ]+|it) enters with an? (?:additional )?(?<counter>[^ ]+) counter on it)?";

        private static readonly StaticRule[] NewSetStatics =
        {
            new StaticRule("during combat, players can't cast spells or activate abilities that aren't mana abilities", (p, m) =>
                new[] { new RuleChange(RuleType.CannotCast) { Player = Side.Any }, new RuleChange(RuleType.CannotActivate) { Player = Side.Any, AllowsMana = true } }
                    .Select(rule => new StaticAbility(m.Value) { Rule = rule, Condition = new Condition("it is combat", c => c.State.Step.IsCombat()) }).ToArray()),
            new StaticRule("if you gaining life causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = new CardFilter("permanents you control") { Side = Side.You }, Cause = TriggerType.GainLife })),
            new StaticRule("(?<who>~|enchanted creature|equipped creature)'s base power is equal to (?<what>.+)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                var amount = subject == TriggerSubject.Anything ? null : p.ParseExpression(m.Groups["what"].Value);
                return amount == null ? null : new[] { new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { SetPower = amount } } };
            }),
            // Nothing else can take the place of the mana cost then, but additional costs are possible (118.9a).
            new StaticRule("the first spell each player casts during each of their turns may be cast without paying its mana cost", (p, m) =>
            {
                var given = new CardBehavior();
                given.CastingOptions.Add(new CastingOption("Without paying its mana cost")
                {
                    IsWithoutMana = true, Condition = new Condition("it is the first spell of that player's own turn", c => c.State.ActivePlayerId == c.ControllerId && !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId))
                });
                return Only(m, new RuleChange(RuleType.SpellsHaveAbilities) { Player = Side.Any, Cards = new CardFilter("spells"), Gives = card => given });
            }),
            new StaticRule("if damage would be dealt to ~, instead that damage is dealt, but all other damage already dealt to it is healed", (p, m) =>
                Only(m, new RuleChange(RuleType.DamageHeals) { Cards = new CardFilter("it") { Where = (card, c) => card == c.Source } })),
            new StaticRule("if you would put one or more counters on (?<what>an? [^,.]+?), put twice that many of each of those kinds of counters on that (?:creature|permanent) instead", (p, m) =>
                p.ParseRuleCards(m.Groups["what"].Value) is CardFilter cards ? Replace(m, new ReplacementEffect(ReplacementType.PlaceCounters) { Player = Side.You, Cards = cards, Times = 2, IsAboutWhoPuts = true }) : null),
            new StaticRule("(?:enchanted|equipped) (?:permanent|creature|artifact|land)'s activated abilities can't be activated(?<mana> unless they're mana abilities)?", (p, m) => Only(m, new RuleChange(RuleType.CannotActivate)
            {
                Player = Side.Any, AllowsMana = m.Groups["mana"].Success, Cards = new CardFilter("the enchanted permanent") { Where = (card, c) => c.Source.AttachedToId == card.InstanceId }
            })),
            // "Once during each of your turns, you may cast an instant or sorcery spell from your hand without paying its mana cost."
            new StaticRule(@"(?:(?<when>once during each of your turns|once each turn|during your turn), )?you may cast (?<what>[^.]*?spells?(?: with [^.]+?)?) from your (?<zone>hand|graveyard)(?<free> without paying (?:its|their) mana costs?)?" + EntersThisWay, (p, m) =>
            {
                var when = m.Groups["when"].Value.ToLowerInvariant();
                if (p._isSpell || p.ParseSpells(m.Groups["what"].Value)?.Filter is not CardFilter spells) return null;
                return Once(m, when.EndsWith("your turns", StringComparison.Ordinal) || when.EndsWith("your turn", StringComparison.Ordinal) ? Condition.YourTurn : null, when.StartsWith("once", StringComparison.Ordinal), new RuleChange(RuleType.PlayFromZone)
                {
                    Zone = m.Groups["zone"].Value.Equals("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard, ForSpells = true, IsFree = m.Groups["free"].Success, Cards = spells, Gift = FindGift(m)
                });
            }),
            new StaticRule(@"(?<rule>you may (?:play lands and )?cast [^.]+? spells from the top of your library)" + EntersThisWay, (p, m) =>
            {
                var rules = FindGift(m) is ManaGift ? p.ParseStaticRules(m.Groups["rule"].Value) : null;
                if (rules == null || rules.Any(r => r.Rule?.Type != RuleType.PlayFromZone)) return null;
                foreach (var rule in rules.Where(r => r.Rule.ForSpells)) rule.Rule.Gift = FindGift(m);
                return rules;
            }),
        };

        /// <summary>For "If you cast a creature spell this way, that creature enters with an additional +1/+1 counter on it". Null when nothing like that is said.</summary>
        private static ManaGift FindGift(Match match)
        {
            if (!match.Groups["counter"].Success) return null;
            var kind = match.Groups["kind"].Success ? Wording.Capitalize(match.Groups["kind"].Value.ToLowerInvariant()) : null;
            return new ManaGift { Counter = match.Groups["counter"].Value.ToLowerInvariant(), Spells = kind == null ? null : new CardFilter(kind.ToLowerInvariant() + " spells", kind) };
        }
    }
}

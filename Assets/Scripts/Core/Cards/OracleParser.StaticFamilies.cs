using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Whole families of rules that are simply true: what spells cost, how permanents enter and fight, and what happens instead.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Lines

        /// <summary>Lines that say two things at once, or that belong to the card itself.</summary>
        private bool TryFamilyLine(string line)
        {
            var exiled = Regex.Match(line, @"^If ~ would (?:be put into a graveyard(?: from anywhere)?|(?<dies>die)), exile it instead\.$", Options);
            if (exiled.Success) return exiled.Groups["dies"].Success ? _behavior.ExiledInsteadOfDying = true : _behavior.ExiledInsteadOfGraveyard = true;
            if (Regex.IsMatch(line, @"^(?:A deck can have (?:any number of|up to [a-z]+) cards named ~|Compleated)\.?$", Options) || (_isSeldom && Rulebreakers.IsUnderstood(line))) return true;

            // "~ enters tapped with two charge counters on it", "~ enters tapped. As it enters, choose a color."
            var match = Regex.Match(line, @"^~ enters tapped (?:and )?(?<with>with .+ counters? on it.*)$", Options);
            if (match.Success) return TryBoth("~ enters tapped.", "~ enters " + match.Groups["with"].Value);
            match = Regex.Match(line, @"^~ enters tapped\. As (?:it|~) enters, (?<rest>.+)$", Options);
            if (match.Success) return TryBoth("~ enters tapped.", "As ~ enters, " + match.Groups["rest"].Value);
            match = Regex.Match(line, @"^~ enters tapped and (?<rest>doesn't untap .+)$", Options);
            if (match.Success) return TryBoth("~ enters tapped.", "~ " + match.Groups["rest"].Value);
            match = Regex.Match(line, @"^If (?<if>[^,.]+), ~ enters tapped\.$", Options);
            if (match.Success && _behavior.Enters == null && ParseCondition(match.Groups["if"].Value) is Condition condition)
            {
                _behavior.Enters = new EntersRule { IsTapped = true, UntappedIf = condition.Not };
                return true;
            }
            return TryGrantedCastTrigger(line);
        }

        /// <summary>Two lines in one. When only the first of them is understood, it does not stay.</summary>
        private bool TryBoth(string first, string second)
        {
            var enters = _behavior.Enters;
            if (!TryLine(first)) return false;
            _scope = new Scope();
            if (TryLine(second)) return true;
            _behavior.Enters = enters;
            return false;
        }

        /// <summary>"Sliver spells you cast have cascade": the permanent does it whenever such a spell is cast.</summary>
        private bool TryGrantedCastTrigger(string line)
        {
            var match = Regex.Match(line, @"^(?:(?<first>The first )|Each )?(?<what>.*?spells?) you cast(?<from> from [^.]+?)?(?<of> with [^.]+?)?(?<each> each turn)?(?<treasure> that mana from a Treasure was spent to cast)? (?:have|has) (?<keyword>cascade|storm)\.$", Options);
            if (!match.Success || match.Groups["first"].Success != match.Groups["each"].Success) return false;
            var spells = ParseSpells(match.Groups["what"].Value + match.Groups["of"].Value);
            var isFrom = match.Groups["from"].Success ? ParseCastFrom(match.Groups["from"].Value) : null;
            if (spells == null || (match.Groups["from"].Success && isFrom == null)) return false;
            var isFirst = match.Groups["first"].Success;
            var filter = spells.Value.Filter;
            var when = new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, filter ?? new CardFilter("spells")) { Player = Side.You, IsFirstOfItsKind = isFirst };
            if (isFrom != null) when.Fits = (e, _) => e.Item?.CastFrom != null && isFrom(e.Item.CastFrom.Value);
            if (match.Groups["treasure"].Success) when.Fits = (e, _) => e.Item?.TreasureMana > 0 && (isFrom == null || (e.Item.CastFrom is ZoneType zone && isFrom(zone)));
            Effect effect = match.Groups["keyword"].Value.Equals("cascade", StringComparison.OrdinalIgnoreCase)
                ? new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false)
                : (Effect)new CopyOnStack(StackTargets.OfTrigger, SpellsBefore) { MayChooseTargets = true };
            _behavior.Triggers.Add(new TriggeredAbility(line, when, new Mode(line, effect)));
            return true;
        }

        /// <summary>"From your graveyard or from exile". Null when the place is not known.</summary>
        private static Func<ZoneType, bool> ParseCastFrom(string text)
        {
            text = Regex.Replace(text.Trim().ToLowerInvariant(), "^from ", "");
            if (text == "anywhere other than your hand" || text == "anywhere other than their hands") return zone => zone != ZoneType.Hand;
            var zones = new List<ZoneType>();
            foreach (var part in Regex.Split(text, ",? or (?:from )?|, (?:from )?"))
            {
                switch (part)
                {
                    case "your hand": zones.Add(ZoneType.Hand); break;
                    case "your graveyard":
                    case "a graveyard":
                    case "graveyards": zones.Add(ZoneType.Graveyard); break;
                    case "exile": zones.Add(ZoneType.Exile); break;
                    case "your library":
                    case "the top of your library":
                    case "libraries": zones.Add(ZoneType.Library); break;
                    case "the command zone": zones.Add(ZoneType.Command); break;
                    default: return null;
                }
            }
            return zone => zones.Contains(zone);
        }

        // ---------------------------------------------------------------- What permanents can and can't do

        private static readonly (Regex Pattern, string Keyword)[] SaidAboutCreatures =
        {
            (new Regex("^can't be blocked by more than one creature$", Options), Keyword.OnlyOneBlocker),
            (new Regex("^can't be blocked except by three or more creatures$", Options), Keyword.NeedsThreeBlockers),
            (new Regex("^can block only creatures with flying$", Options), Keyword.BlocksOnlyFlying),
            (new Regex("^can attack as though (?:it|they) didn't have defender$", Options), Keyword.AttacksDespiteDefender),
            (new Regex("^assigns? combat damage equal to (?:its|their) toughness rather than (?:its|their) power$", Options), Keyword.DamageByToughness),
            (new Regex("^can't be sacrificed$", Options), Keyword.CannotBeSacrificed)
        };

        /// <summary>"Creatures you control can attack as though they didn't have defender" and the like.</summary>
        private StaticAbility ParseFamilyModification(string text, string line)
        {
            foreach (var verb in Regex.Matches(text, " (?=(?:can't|can|assigns?) )", Options).Cast<Match>())
            {
                var what = text.Substring(verb.Index + 1);
                var found = SaidAboutCreatures.FirstOrDefault(s => s.Pattern.IsMatch(what));
                if (found.Keyword == null) continue;
                var (subject, cards) = ParseSubject(text.Substring(0, verb.Index));
                return subject == TriggerSubject.Anything ? null : new StaticAbility(line) { AppliesTo = subject, Cards = cards, Change = new Modification { Keywords = new[] { found.Keyword } } };
            }
            var match = Regex.Match(text, "^(?<rest>.+? (?:has|have|gets?|isn't|aren't) .+?) unless (?<if>[^,]+)$", Options);
            if (!match.Success) return null;
            var ability = ParseModification(match.Groups["rest"].Value, line);
            if (ability == null || ability.Condition != null) return null;
            _scope.It = ability.AppliesTo == TriggerSubject.Attached ? CardSet.Attached : ability.AppliesTo == TriggerSubject.Source ? CardSet.Source : null;
            var condition = ParseCondition(match.Groups["if"].Value);
            if (condition == null) return null;
            ability.Condition = condition.Not;
            return ability;
        }

        // ---------------------------------------------------------------- Costs

        /// <summary>"Instant and sorcery spells" is one kind, and "Angel spells and Human spells" are two.</summary>
        private List<Noun> ParseSpellNouns(string text, string qualifier)
        {
            var parts = Regex.Split(text, " and (?=[A-Za-z ]+ spells$)", Options).Select(t => ParseNoun(t + qualifier)).ToList();
            return parts.Count > 1 && parts.Any(n => n == null || !n.IsSpell) ? new List<Noun> { ParseNoun(text + qualifier) } : parts;
        }

        private StaticAbility ParseSpellCosts(Match m)
        {
            var text = m.Groups["what"].Value;
            // "Spells with flying you cast" and "spells you cast with flying"
            var nouns = ParseSpellNouns(text, m.Groups["of"].Value);
            if (text == "~" || nouns.Any(n => n == null || !n.IsSpell)) return null;
            var spells = nouns.Count == 1 ? nouns[0].Filter : new CardFilter(text) { Where = (card, c) => nouns.Any(n => n.Filter.Matches(card, c)) };
            var from = m.Groups["from"].Success ? ParseCastFrom(m.Groups["from"].Value) : null;
            if (m.Groups["from"].Success && from == null) return null;

            Amount times = null;
            var cost = ManaCost.Parse(m.Groups["cost"].Value);
            if (m.Groups["x"].Success)
            {
                if (m.Groups["cost"].Value != "{X}" || (times = ParseExpression(m.Groups["x"].Value)) == null) return null;
                cost = ManaCost.Parse("{1}");
            }
            else if (m.Groups["each"].Success && (times = ParseCount(m.Groups["each"].Value)) == null) return null;
            if (!cost.IsSupported || cost.XCount > 0 || (times != null && cost.Colors.Any())) return null;

            var isLess = m.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase);
            var who = m.Groups["who"].Value.ToLowerInvariant();
            var onlyYourTurn = m.Groups["turn"].Success;
            var number = m.Groups["nth"].Success ? Array.IndexOf(new[] { "", "first", "second", "third" }, m.Groups["nth"].Value.ToLowerInvariant()) : 0;
            var change = new CostChange(spells, who.Contains("you cast") ? Side.You : who.Contains("opponents") ? Side.Opponent : Side.Any, isLess ? cost : null, isLess ? null : cost) { Times = times };
            if (from != null || onlyYourTurn || number > 0)
            {
                change.Applies = (c, player, card) => (from == null || from(card.Zone)) && (!onlyYourTurn || c.State.ActivePlayerId == c.ControllerId) &&
                    (number == 0 || c.State.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == player.PlayerId && spells.MatchesSnapshot(e.Snapshot, c)) == number - 1);
            }
            return new StaticAbility(m.Value) { CostChange = change };
        }

        // ---------------------------------------------------------------- Damage

        /// <summary>What deals damage: "a red source you control", "equipped creature" or "~". Null when it is not known.</summary>
        private CardFilter ParseDamageSource(string text)
        {
            if (ParseSubject(text).Subject is TriggerSubject subject && (subject == TriggerSubject.Source || subject == TriggerSubject.Attached)) return ParseRuleCards(text);
            var noun = ParseNoun(Regex.Replace(Regex.Replace(text, "^an? ", "", Options), @"\bsources?\b", "card", Options));
            return noun == null || noun.HasZone ? null : noun.Filter;
        }

        private RuleChange ParseMoreDamage(Match m)
        {
            var from = ParseDamageSource(m.Groups["source"].Value);
            if (from == null) return null;
            var rule = new RuleChange(RuleType.Damage)
            {
                Cards = from, Times = !m.Groups["times"].Success ? 1 : Regex.IsMatch(m.Groups["times"].Value, "^(?:double|twice)", Options) ? 2 : 3,
                OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase),
                OnlyNoncombat = m.Groups["kind"].Value.StartsWith("noncombat", StringComparison.OrdinalIgnoreCase)
            };
            if (m.Groups["plus"].Success) rule.Number = int.Parse(m.Groups["plus"].Value);
            if (m.Groups["amount"].Success && (rule.Amount = ParseExpression(m.Groups["amount"].Value)) == null) return null;
            if (!m.Groups["to"].Success) return rule;
            switch (m.Groups["to"].Value.ToLowerInvariant())
            {
                case "a permanent or player":
                case "a player or permanent": return rule;
                case "an opponent or a permanent an opponent controls": rule.Harmed = Side.Opponent; return rule;
                case "you or a permanent you control": rule.Harmed = Side.You; return rule;
                case "a player":
                case "an opponent":
                case "you":
                    rule.Harmed = ParseSide(m.Groups["to"].Value.Replace("a player", "each player"));
                    rule.OnlyToPlayers = true;
                    return rule;
                default:
                    rule.HarmedCards = ParseRuleCards(m.Groups["to"].Value);
                    return rule.HarmedCards == null ? null : rule;
            }
        }

        // ---------------------------------------------------------------- Rules

        private static StaticAbility[] Replace(Match m, ReplacementEffect replacement, Condition condition = null) => new[] { new StaticAbility(m.Value) { Replacement = replacement, Condition = condition } };

        private const string DamageFrom = @"if (?<source>.+?) would deal (?<kind>combat damage|noncombat damage|damage)(?: to (?<to>.+?))?, ";

        private static readonly StaticRule[] FamilyStaticRules =
        {
            // Mana.
            new StaticRule("if you would lose unspent mana, that mana becomes (?<color>[a-z]+) instead", (p, m) =>
            {
                var color = m.Groups["color"].Value.Equals("colorless", StringComparison.OrdinalIgnoreCase) ? ManaType.C : ParseColor(m.Groups["color"].Value);
                return color == null ? null : Only(m, new RuleChange(RuleType.KeepsMana) { Player = Side.You, BecomesMana = color });
            }),
            new StaticRule("(?<who>you|players) don't lose unspent (?:(?<color>[a-z]+) )?mana as steps and phases end", (p, m) =>
            {
                var color = m.Groups["color"].Success ? ParseColor(m.Groups["color"].Value) : null;
                return m.Groups["color"].Success && color == null ? null : Only(m, new RuleChange(RuleType.KeepsMana) { Player = ParseSide(m.Groups["who"].Value), OnlyFor = color });
            }),
            new StaticRule("you may spend mana as though it were mana of any (?:color|type) to cast (?<what>.+)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = Side.You, Cards = spells.Value.Filter, ForSpells = true, Spends = FindManaUse(m.Value) });
            }),
            new StaticRule("you may spend mana as though it were mana of any (?:color|type) to activate abilities of (?<what>.+)", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["what"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = Side.You, Cards = cards, ForAbilities = true, Spends = FindManaUse(m.Value) });
            }),

            // Casting.
            new StaticRule(@"(?:each |the (?<nth>first|second|third) )?(?<what>(?:.+? )?spells?(?: with [a-z ]+?)?)(?<who> you cast| your opponents cast| a player casts)?(?<from> from [^.]+?)?(?<of> of the chosen (?:type|color)| with [^.]+?| that(?:'s| is| are) [^.]+?)?(?<turn> during your turn)?(?(nth) each turn)" +
                @" costs? (?<cost>MANA) (?<how>less|more) to cast(?:, where X is (?<x>.+)| for each (?<each>.+))?", (p, m) => new[] { p.ParseSpellCosts(m) }),
            new StaticRule("(?<what>.*?spells) you cast(?<from> from [^.]+?)? have affinity for (?<for>.+)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var each = p.ParseCount(m.Groups["for"].Value + " you control");
                var from = m.Groups["from"].Success ? ParseCastFrom(m.Groups["from"].Value) : null;
                if (spells == null || each == null || (m.Groups["from"].Success && from == null)) return null;
                var change = new CostChange(spells.Value.Filter ?? new CardFilter("spells"), Side.You, ManaCost.Parse("{1}")) { Times = each };
                if (from != null) change.Applies = (c, _, card) => from(card.Zone);
                return new[] { new StaticAbility(m.Value) { CostChange = change } };
            }),
            new StaticRule("(?<what>.*?spells) you (?:cast|control)(?<from> from [^.]+?)? have (?<keyword>convoke|improvise|delve|assist|split second)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var from = m.Groups["from"].Success ? ParseCastFrom(m.Groups["from"].Value) : null;
                return spells == null || (m.Groups["from"].Success && from == null) ? null : Only(m, new RuleChange(RuleType.SpellsHaveKeyword)
                {
                    Player = Side.You, Cards = spells.Value.Filter, Keyword = Capitalize(m.Groups["keyword"].Value), IsFrom = from
                });
            }),
            new StaticRule("(?<who>players|your opponents|each opponent) can(?:'t cast spells except during| cast spells only during) their own turns?", (p, m) =>
                Only(m, new RuleChange(RuleType.OnlyOwnTurn) { Player = ParseSide(m.Groups["who"].Value) })),
            new StaticRule(@"(?<who>players|your opponents|each opponent) can't cast (?<what>.*?spells?) from (?<from>graveyards|exile|graveyards,? or exile|graveyards, libraries, or exile)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var from = m.Groups["from"].Value.ToLowerInvariant();
                return spells == null ? null : Only(m, new RuleChange(RuleType.CannotCast)
                {
                    Player = ParseSide(m.Groups["who"].Value), Cards = spells.Value.Filter,
                    NotFrom = new[] { (ZoneType.Graveyard, "graveyards"), (ZoneType.Library, "libraries"), (ZoneType.Exile, "exile") }.Where(z => from.Contains(z.Item2)).Select(z => z.Item1).ToArray()
                });
            }),
            new StaticRule("(?<rest>.+ can't (?:cast|activate) .+) during combat", (p, m) =>
            {
                var rules = p.ParseStaticRules(m.Groups["rest"].Value);
                if (rules == null) return null;
                foreach (var rule in rules) rule.Condition = And(rule.Condition, new Condition("it is combat", c => c.State.Step.IsCombat()));
                return rules;
            }),

            // Abilities.
            new StaticRule(@"equip abilities you activate(?: of (?<other>other) equipment)? cost (?<cost>\{\d+\}) less to activate", (p, m) => Only(m, new RuleChange(RuleType.AbilitiesCostLess)
            {
                Player = Side.You, OnlyEquip = true, Amount = ManaCost.Parse(m.Groups["cost"].Value).Generic, Cards = new CardFilter("Equipment") { ExcludesSource = m.Groups["other"].Success }
            })),
            new StaticRule(@"you may pay \{0\} rather than pay the equip cost of the first equip ability you activate (?<when>each turn|during each of your turns)", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    Condition = m.Groups["when"].Value.Equals("each turn", StringComparison.OrdinalIgnoreCase) ? null : Condition.YourTurn,
                    Rule = new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, OnlyEquip = true, IsFree = true, IsOncePerTurn = true, Cards = new CardFilter("Equipment"), Amount = 0 }
                }
            }),
            new StaticRule(@"activated abilities of (?<who>.+?) cost \{X\} less to activate, where X is (?<x>.+?)(?<limit>\. This effect can't reduce the mana in that cost to less than one mana)?", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["who"].Value);
                var amount = p.ParseExpression(m.Groups["x"].Value);
                return cards == null || amount == null ? null : Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Any, Cards = cards, Amount = amount, LeavesOneMana = m.Groups["limit"].Success });
            }),
            new StaticRule(@"abilities you activate that aren't mana abilities cost \{(?<n>\d+)\} less to activate(?<limit>\. This effect can't reduce the mana in that cost to less than one mana)?", (p, m) =>
                Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), LeavesOneMana = m.Groups["limit"].Success, OnlyAbilities = a => !a.IsSpecialAction })),

            // Fighting.
            new StaticRule("(?<who>~|equipped creature|enchanted creature) can't be blocked by creatures with (?<how>greater|less) power", (p, m) =>
            {
                var attacker = p.ParseRuleCards(m.Groups["who"].Value);
                var isGreater = m.Groups["how"].Value == "greater";
                var isAttached = m.Groups["who"].Value != "~";
                return Only(m, new RuleChange(RuleType.BlockRestriction)
                {
                    Cards = attacker, OtherCards = new CardFilter("creatures with another power")
                    {
                        Where = (card, c) =>
                        {
                            var one = isAttached ? c.Source.AttachedToId is int id && c.State.TryGetCard(id, out var found) ? found : null : c.Source;
                            return one == null || (isGreater ? card.Power <= one.Power : card.Power >= one.Power);
                        }
                    }
                });
            }),
            new StaticRule("creatures with power less than ~'s power can't block it", (p, m) => Only(m, new RuleChange(RuleType.BlockRestriction)
            {
                Cards = p.ParseRuleCards("~"), OtherCards = new CardFilter("creatures with enough power") { Where = (card, c) => card.Power >= c.Source.Power }
            })),
            new StaticRule("(?<blockers>creatures .+?|[A-Z][a-z]+) can't block (?<attackers>creatures .+|[A-Z][a-z]+)", (p, m) =>
            {
                var (blockers, attackers) = (p.ParsePermanents(m.Groups["blockers"].Value), p.ParsePermanents(m.Groups["attackers"].Value));
                return blockers == null || attackers == null ? null : Only(m, new RuleChange(RuleType.BlockRestriction)
                {
                    Cards = attackers, OtherCards = new CardFilter("other creatures") { Where = (card, c) => !blockers.Matches(card, c) }
                });
            }),
            new StaticRule("(?<who>.+?) can't attack you or planeswalkers you control", (p, m) =>
            {
                var cards = p.ParseRuleCards(Regex.Replace(m.Groups["who"].Value, "^each ", "", Options));
                return cards == null ? null : Only(m, new RuleChange(RuleType.AttackLimit) { Player = Side.You, Cards = cards, IncludesPlaneswalkers = true });
            }),
            new StaticRule("no more than (?<n>one|two) creatures? can (?<what>attack|block) each combat", (p, m) => Only(m, new RuleChange(RuleType.CombatLimit)
            {
                Number = ParseWord(m.Groups["n"].Value.ToLowerInvariant()), Keyword = m.Groups["what"].Value.ToLowerInvariant()
            })),
            new StaticRule("(?<first>~) and (?<second>enchanted creature|equipped creature) (?:each (?:get|gain|have)|have) (?<rest>.+)", (p, m) =>
            {
                var verb = Regex.IsMatch(m.Groups["rest"].Value, "^[+-]", Options) ? "gets" : "has";
                return new[] { "first", "second" }.Select(g => p.ParseModification($"{m.Groups[g].Value} {verb} {m.Groups["rest"].Value}", m.Value)).ToList();
            }),
            new StaticRule(@"the ""legend rule"" doesn't apply(?: to (?<what>.+))?", (p, m) =>
            {
                var cards = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : new CardFilter("permanents");
                return cards == null ? null : Only(m, new RuleChange(RuleType.IgnoresLegendRule) { Player = cards.Side == Side.You ? Side.You : Side.Any, Cards = cards });
            }),

            // Players.
            new StaticRule("your maximum hand size is (?<n>[a-z]+)", (p, m) =>
            {
                var number = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return number < 0 ? null : new[] { new StaticAbility(m.Value) { SetsHandSize = number } };
            }),
            new StaticRule("players play with the top cards? of their libraries revealed", (p, m) => Only(m, new RuleChange(RuleType.SeesTopOfLibrary) { IsRevealed = true })),

            // Entering.
            new StaticRule("(?<what>.+?) enter untapped", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                return cards == null ? null : Replace(m, new ReplacementEffect(ReplacementType.EntersUntapped) { Cards = cards });
            }),
            new StaticRule("(?<what>creatures|artifacts and creatures|permanents) entering(?<dying> or dying)? don't cause abilities to trigger", (p, m) =>
                (m.Groups["dying"].Success ? new[] { TriggerType.EntersBattlefield, TriggerType.Dies } : new[] { TriggerType.EntersBattlefield }).Select(cause => new StaticAbility(m.Value)
                {
                    Replacement = new ReplacementEffect(ReplacementType.DoesNotTrigger) { Cause = cause, CausedBy = p.ParsePermanents(m.Groups["what"].Value) }
                })),

            // Instead.
            new StaticRule("if (?<what>an? .+?|equipped creature|enchanted creature) would die, (?:exile (?:it|that card) instead|instead exile it)", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["what"].Value);
                return cards == null ? null : Replace(m, new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = cards, OnlyFromBattlefield = true });
            }),
            new StaticRule(@"if one or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters would be put on (?:an? )?(?<what>.+?), (?:(?<twice>twice that many)|that many plus (?<n>one|two)) (?:of each of those kinds of |(?<same>[+-]1/[+-]1|[a-z]+) |of those )?counters are put on (?:it|that [a-z]+) instead", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                if (cards == null || (m.Groups["same"].Success && m.Groups["same"].Value != m.Groups["type"].Value)) return null;
                return Replace(m, new ReplacementEffect(ReplacementType.PlaceCounters)
                {
                    Cards = cards, CounterType = m.Groups["type"].Success ? m.Groups["type"].Value : null,
                    Times = m.Groups["twice"].Success ? 2 : 1, Plus = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 0
                });
            }),
            new StaticRule(@"if you would get one or more \{E\}, you get (?:(?<twice>twice that many)|that many plus one) \{E\} instead", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.GetEnergy) { Player = Side.You, Times = m.Groups["twice"].Success ? 2 : 1, Plus = m.Groups["twice"].Success ? 0 : 1 })),
            new StaticRule("if you would proliferate, proliferate twice instead", (p, m) => Replace(m, new ReplacementEffect(ReplacementType.Proliferate) { Player = Side.You, Times = 2 })),
            new StaticRule("if one or more tokens would be created, twice that many of those tokens are created instead", (p, m) => Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Times = 2 })),
            new StaticRule("if (?:one or more (?<kind>artifact |creature |)tokens would be created under your control, |you would create one or more (?<kind>artifact |creature |)tokens, instead create )those tokens plus an? (?:additional )?(?<what>.+? tokens?(?: with [a-z ]+)?)(?: (?:is|are) created instead)?", (p, m) =>
            {
                var token = p.ParseTokenDefinition(m.Groups["what"].Value);
                if (token == null || m.Groups["what"].Value.Contains("that many")) return null;
                return Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, ExtraToken = token(null), OnlyWithTokensOf = m.Groups["kind"].Length > 0 ? Capitalize(m.Groups["kind"].Value.Trim()) : null });
            }),
            new StaticRule("if you would draw a card while you have no cards in hand, draw two cards instead", (p, m) =>
                new[] { new StaticAbility(m.Value) { Condition = p.ParseCondition("you have no cards in hand"), Rule = new RuleChange(RuleType.DrawsOtherwise) { Player = Side.You, Instead = new DrawCards(PlayerSet.You, 2) } } }),
            new StaticRule("if you would gain life while you have (?<n>\\d+) or less life, you gain twice that much life instead", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.GainLife) { Player = Side.You, Times = 2 }, p.ParseCondition($"you have {m.Groups["n"].Value} or less life"))),

            // Damage.
            new StaticRule(DamageFrom + @"(?:it|that source|that creature|he|she) deals (?:(?<times>double|triple|twice|three times) that (?:much )?damage|that much damage plus (?:(?<plus>\d+)|an amount of damage equal to (?<amount>.+?)))(?: to (?:that|equipped|enchanted) [a-z ]+)? instead", (p, m) => new[] { Rules(m, p.ParseMoreDamage(m)) }),
            new StaticRule("(?<times>double) all (?<kind>combat damage|noncombat damage|damage) (?:that )?(?<source>.+?) would deal", (p, m) => new[] { Rules(m, p.ParseMoreDamage(m)) })
        };

        // ---------------------------------------------------------------- Nouns

        private static readonly Regex FamilyQualifier = new Regex(@"^(?<rest>.+?),? (?:" +
            @"that(?:'s| is| are) (?<kinds>(?:an? )?[A-Z][A-Za-z-]+(?:(?:, or |, and/or |, and |, | and/or | or )(?:an? )?[A-Za-z-]+)+)|" +
            @"with (?<parity>even|odd) mana values?|" +
            @"with (?<plain>no abilities)|" +
            @"with (?<weaker>lesser|greater) power|" +
            @"with base power (?:and toughness (?<bp>\d+)/(?<bt>\d+)|or toughness (?<one>\d+))|" +
            @"with (?<many>\w+) or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters on (?:it|them)|" +
            @"(?<attached>(?<! with an(?:other)? [a-z]+ )attached to (?:it|~|equipped creature|enchanted creature))|" +
            @"(?<exiled>exiled with ~)|" +
            @"attacking (?<whom>your opponents|one of your opponents|you))$", Options);

        private bool AddFamilyQualifiers(ref string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = WithChosenName.Match(text);
            if (match.Success && _choosesName)
            {
                conditions.Add((card, c) => card.IsNamed(c.ChosenType));
                text = match.Groups["rest"].Value;
                return true;
            }
            if (_isSeldom && AddExileZone(ref text, noun, conditions)) return true;
            match = FamilyQualifier.Match(text);
            if (!match.Success) return false;
            if (match.Groups["kinds"].Success)
            {
                var words = Regex.Split(match.Groups["kinds"].Value, "(?:, or |, and/or |, and |, | and/or | or )(?:an? )?", Options).Select(w => Regex.Replace(w, "^an? ", "", Options)).ToList();
                var types = words.Select(ParseType).ToList();
                var tokens = words.Any(w => Regex.IsMatch(w, "^tokens?$", Options));
                if (words.Where((w, i) => types[i] == null).Any(w => !Regex.IsMatch(w, "^tokens?$", Options))) return false;
                conditions.Add((card, _) => (tokens && card.IsToken) || types.Any(t => t != null && card.Effective.HasType(t)));
            }
            else if (match.Groups["parity"].Success)
            {
                var rest = match.Groups["parity"].Value.Equals("odd", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                conditions.Add((card, _) => card.ManaValue % 2 == rest);
            }
            else if (match.Groups["plain"].Success) conditions.Add((card, _) => HasNoAbilities(card));
            else if (match.Groups["weaker"].Success)
            {
                var isLess = match.Groups["weaker"].Value.Equals("lesser", StringComparison.OrdinalIgnoreCase);
                conditions.Add((card, c) => isLess ? card.Power < c.Remember(c.Source).Power : card.Power > c.Remember(c.Source).Power);
            }
            else if (match.Groups["bp"].Success)
            {
                var (power, toughness) = (int.Parse(match.Groups["bp"].Value), int.Parse(match.Groups["bt"].Value));
                conditions.Add((card, _) => card.Effective.BasePower == power && card.Effective.BaseToughness == toughness);
            }
            else if (match.Groups["one"].Success)
            {
                var number = int.Parse(match.Groups["one"].Value);
                conditions.Add((card, _) => card.Effective.BasePower == number || card.Effective.BaseToughness == number);
            }
            else if (match.Groups["many"].Success)
            {
                var number = ParseWord(match.Groups["many"].Value.ToLowerInvariant());
                var type = match.Groups["type"].Value;
                if (number < 2) return false;
                conditions.Add((card, _) => (type.Length == 0 ? card.Counters.Values.Sum() : card.GetCounters(type)) >= number);
            }
            else if (match.Groups["attached"].Success)
            {
                var what = match.Groups["attached"].Value;
                if (what.EndsWith("creature", StringComparison.OrdinalIgnoreCase)) conditions.Add((card, c) => card.AttachedToId != null && card.AttachedToId == c.Source.AttachedToId);
                // "Equipped creature gets +1/+1 for each Equipment attached to it"
                else if (what.EndsWith("it", StringComparison.OrdinalIgnoreCase)) conditions.Add((card, c) => card.AttachedToId != null && card.AttachedToId == (c.Affected ?? c.Source).InstanceId);
                else conditions.Add((card, c) => card.AttachedToId == c.Source.InstanceId);
            }
            else if (match.Groups["exiled"].Success)
            {
                if (_isSpell) return false;
                noun.HasZone = true;
                noun.Zone = ZoneType.Exile;
                conditions.Add((card, c) => FindExiledWith(c).Contains(card));
            }
            else
            {
                var isYou = match.Groups["whom"].Value.Equals("you", StringComparison.OrdinalIgnoreCase);
                conditions.Add((card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId && a.Target.PlayerId is int id && (id == c.ControllerId) == isYou) == true);
            }
            text = match.Groups["rest"].Value;
            return true;
        }

        private static bool HasNoAbilities(CardInstance card)
        {
            var looks = card.Effective;
            return !looks.Keywords.Any(k => !Keyword.IsRestriction(k)) && looks.Activated.Count == 0 && looks.ManaOptions.Count == 0 && looks.Triggers.Count == 0 && looks.Statics.Count == 0;
        }
    }
}

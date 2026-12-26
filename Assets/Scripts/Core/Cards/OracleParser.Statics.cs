using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords, static abilities, how permanents enter, what spells cost, and mana abilities.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Keyword lines

        /// <summary>
        /// A line that is a list of keywords. If the engine knows only some of them, it uses those and reports the
        /// others.
        /// </summary>
        private bool TryKeywordLine(string line, string original)
        {
            if (TryCraft(line) || TryGiftOfPermanent(line) || TryVanishing(line) || TryChampion(line))
            {
                _behavior.ImplementedLines.Add(original);
                return true;
            }
            if (Regex.IsMatch(line, @"^(?:Prototype [^.]+|Partner with [^.]+|Equip (?:\{[^}]+\})+\. .+)$", Options))
            {
                if (!TryAddKeyword(line)) return false;
                _behavior.ImplementedLines.Add(original);
                return true;
            }
            // A cost after a dash can be a list itself, as in "Flashback—{1}{U}, Pay 3 life".
            // "Enchant creature, land, or planeswalker" is one ability.
            var parts = Regex.IsMatch(line, "^(?:partner with |enchant [a-z ,]+, or )|^(?:flashback|evoke|escape|embalm|eternalize|unearth|buyback|spectacle|dash|blitz|warp|cumulative upkeep|crew|outlast|offspring|ninjutsu|encore|reconfigure|ward|madness|morph|megamorph|disguise|bestow|equip|sneak|squad|entwine|recover|beam me up|suspend \\d+|impending \\d+)—", Options) ? new[] { line } : Regex.Split(line, @"[,;] (?!and from|from)", Options);
            // Everything else has a sentence in it. Costs after a dash may end with a full stop, though.
            if (parts.Any(p => !Regex.IsMatch(p, @"^[A-Za-z][A-Za-z' -]*?(?: (?:\d+|MANA|from [^.]+))?$|^[A-Z][a-z]+(?: [a-z]+)?(?: \d+)?—.+$|^(?:Start your engines|For Mirrodin)!$|^Enchant [a-z ,]+$".Replace("MANA", Mana), Options)) || (line.EndsWith(".", StringComparison.Ordinal) && !line.Contains("—"))) return false;

            var unknown = parts.Where(part => !TryAddKeyword(part.Trim())).ToList();
            if (unknown.Count == 0) _behavior.ImplementedLines.Add(original);
            else if (unknown.Count == parts.Length) _behavior.UnimplementedLines.Add(original);
            else
            {
                _behavior.ImplementedLines.Add(string.Join(", ", parts.Except(unknown)));
                _behavior.UnimplementedLines.Add(string.Join(", ", unknown));
            }
            return true;
        }

        private bool TryAddKeyword(string text)
        {
            var keywords = ParseKeyword(text);
            if (keywords != null)
            {
                _behavior.Keywords.AddRange(keywords);
                return true;
            }
            // These only matter when a deck is built, or are handled elsewhere.
            if (Regex.IsMatch(text, "^(?:partner|friends forever|choose a background|doctor's companion|devoid|fuse)$", Options))
            {
                if (Keyword.Is(text, "devoid")) _behavior.Keywords.Add("Devoid");
                return true;
            }

            if (TryDevourKind(text) || TrySplice(text) || TryMechanicKeyword(text) || TryMiddleKeyword(text) || TryAwaken(text)) return true;

            if (TryEnchantPlayer(text)) return true;
            var match = Regex.Match(text, "^enchant (?<what>.+)$", Options);
            if (match.Success)
            {
                // Animate Dead enchants a card that is not on the battlefield yet.
                var card = Regex.IsMatch(match.Groups["what"].Value, " card in a graveyard$", Options) ? ParseNoun(match.Groups["what"].Value) : null;
                var filter = card?.IsCard == true ? card.Filter : ParsePermanents(match.Groups["what"].Value);
                if (filter != null) _behavior.Enchant = new TargetSpec("something to enchant", filter, card == null ? ZoneType.Battlefield : ZoneType.Graveyard);
                return filter != null;
            }
            match = Regex.Match(text, $"^equip(?: (?<cost>{Mana})|—(?<cost>.+?)\\.?)$", Options);
            if (match.Success) return TryEquip(match.Groups["cost"].Value, TargetSpec.YourCreature, text);
            match = Regex.Match(text, $"^equip (?<what>[a-z ]+?) (?<cost>{Mana})$", Options);
            if (match.Success)
            {
                var filter = match.Groups["what"].Value.Equals("worthy", StringComparison.OrdinalIgnoreCase) ? WorthyCreature : ParsePermanents(match.Groups["what"].Value);
                if (filter == null) return false;
                filter.Side = Side.You;
                return TryEquip(match.Groups["cost"].Value, new TargetSpec($"target {match.Groups["what"].Value} you control", filter), text);
            }
            match = Regex.Match(text, $"^(?<what>[a-z ]*?)cycling(?: (?<cost>{Mana})|—(?<cost>.+?)\\.?)$", Options);
            if (match.Success) return TryCycling(match.Groups["what"].Value, match.Groups["cost"].Value, text);
            match = Regex.Match(text, $"^kicker(?: (?<cost>{Mana})|—(?<cost>.+?)\\.?)$", Options);
            if (match.Success)
            {
                var cost = ParseCost(match.Groups["cost"].Value);
                if (cost == null || (cost.HasX && !WithoutManaIsEmpty(cost))) return false;
                _hasX |= cost.HasX;
                _behavior.CastingOptions.Add(new CastingOption(Keyword.Kicker) { Extra = cost });
                return true;
            }
            match = Regex.Match(text, $"^overload (?<cost>{Mana})$", Options);
            if (match.Success) return TryOverload(match.Groups["cost"].Value);
            match = Regex.Match(text, $"^(?<name>flashback|evoke)(?: (?<cost>{Mana})|—(?<cost>.+?)\\.?)$", Options);
            if (match.Success) return TryAlternativeCost(match.Groups["name"].Value, match.Groups["cost"].Value);
            return TryTriggeredKeyword(text) || TryCastingKeyword(text) || TryLongKeyword(text);
        }

        /// <summary>Flashback and evoke: another cost with a consequence.</summary>
        private bool TryAlternativeCost(string name, string costText)
        {
            var isFlashback = Keyword.Is(name, Keyword.Flashback);
            var cost = ParseCost(costText);
            if (cost == null || isFlashback != _isSpell) return false;
            // These need a permanent, which the card is not at that time.
            if (cost.TapsSource || cost.SacrificesSource || cost.RemovesCounterType != null) return false;
            _behavior.CastingOptions.Add(new CastingOption(isFlashback ? Keyword.Flashback : Keyword.Evoke)
            {
                InsteadOfMana = cost.Mana,
                IsWithoutMana = cost.Mana == null,
                Extra = WithoutMana(cost),
                IsFromGraveyard = isFlashback
            });
            if (isFlashback) return true;

            const string sacrifice = "When ~ enters, if its evoke cost was paid, sacrifice it.";
            _behavior.Triggers.Add(new TriggeredAbility(sacrifice, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source),
                new Mode(sacrifice, new Sacrifice(CardSet.Source))) { Condition = Condition.CastWith(Keyword.Evoke) });
            return true;
        }

        private bool TryEquip(string costText, TargetSpec target, string text)
        {
            var cost = ParseCost(costText);
            if (cost == null) return false;
            _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, new AttachTo(CardSet.Source, CardSet.Target()), target)) { IsSorcerySpeed = true, IsEquip = true });
            return true;
        }

        private bool TryCycling(string what, string costText, string text)
        {
            var cost = ParseCost(costText);
            if (cost == null) return false;
            cost.DiscardsSource = true;
            Effect effect = new DrawCards(PlayerSet.You, 1);
            if (what.Length > 0)
            {
                // "Forestcycling" is written as one word, "Basic landcycling" as two.
                var noun = ParseNoun(Regex.Replace(what.Trim(), "^Basic ", "basic ") + " card");
                if (noun == null) return false;
                effect = new SearchLibrary(noun.Filter, ZoneType.Hand);
            }
            _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode(text, effect)) { Zone = ZoneType.Hand, IsCycling = true });
            return true;
        }

        /// <summary>Overload replaces "target" with "each". It comes after the line it changes.</summary>
        private bool TryOverload(string cost)
        {
            if (_spellModes.Count != 1) return false;
            _scope = new Scope();
            var text = Regex.Replace(_spellModes[0].Text, @"\btarget\b", "each", Options);
            var effect = ParseEffect(text);
            if (effect == null || _scope.Targets.Count > 0) return false;
            _behavior.CastingOptions.Add(new CastingOption("Overload") { InsteadOfMana = ManaCost.Parse(cost), Ability = new SpellAbility(text, new Mode(text, effect)) });
            return true;
        }

        /// <summary>Keywords that are short for a triggered ability.</summary>
        private bool TryTriggeredKeyword(string text)
        {
            var match = Regex.Match(text, @"^(?<name>prowess|extort|afterlife|annihilator|affinity for artifacts|undaunted)(?: (?<n>\d+))?$", Options);
            if (!match.Success) return false;
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 1;
            void Add(TriggerCondition when, Effect effect) => _behavior.Triggers.Add(new TriggeredAbility(text, when, new Mode(text, effect)));
            switch (match.Groups["name"].Value.ToLowerInvariant())
            {
                case "prowess":
                    Add(new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("noncreature spell") { NoneOf = new[] { "Creature" } }) { Player = Side.You },
                        new ModifyStatsUntilEot(CardSet.Source, 1, 1));
                    return true;
                case "extort":
                    Add(new TriggerCondition(TriggerType.CastSpell) { Player = Side.You }, new OptionalMay("Pay {W/B}?",
                        new Sequence(new LoseLife(PlayerSet.Opponents, 1), new GainLife(PlayerSet.You, Amount.ThatMany))) { Cost = Cost.OfMana("{W/B}") });
                    return true;
                case "afterlife":
                    Add(new TriggerCondition(TriggerType.Dies, TriggerSubject.Source), new CreateToken(Tokens.Creature("Spirit", 1, 1, new[] { "W", "B" }, "Flying"), number));
                    return true;
                case "annihilator":
                    Add(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source), new Sacrifice(PlayerSet.TriggerPlayer, number, new CardFilter("permanent")));
                    return true;
                case "affinity for artifacts":
                    AddDiscount(text, Amount.CountOf(new CardFilter("artifacts you control", "Artifact") { Side = Side.You }));
                    return true;
                default:
                    AddDiscount(text, ParseCount("opponent"));
                    return true;
            }
        }

        // ---------------------------------------------------------------- Casting

        /// <summary>Lines that change how or for how much the card itself is cast.</summary>
        private bool TryCastingLine(string line)
        {
            if (Regex.IsMatch(line, @"^~ can't be countered(?: by spells or abilities)?\.$", Options))
            {
                _behavior.Keywords.Add(Keyword.CannotBeCountered);
                return true;
            }
            if (TryUnusualCost(line)) return true;
            if (Regex.IsMatch(line, @"^~ can be your commander\.$", Options)) return true;

            var match = Regex.Match(line, @"^As an additional cost to cast ~, (?<cost>[^.]+)\.$", Options);
            if (match.Success)
            {
                if (_behavior.AdditionalCost != null || _behavior.NeedsOption) return false;
                var cost = ParseCost(match.Groups["cost"].Value);
                if (cost != null)
                {
                    _behavior.AdditionalCost = cost;
                    _hasX |= cost.HasX;
                    return true;
                }
                var either = ParseEitherCost(match.Groups["cost"].Value);
                if (either == null) return false;
                _behavior.NeedsOption = true;
                _behavior.CastingOptions.AddRange(either.Select(c => new CastingOption(Capitalize(c.Text.Substring(0, 1)) + c.Text.Substring(1)) { Extra = c, IsOneOf = true }));
                return true;
            }
            match = Regex.Match(line, @"^~ costs \{(?<n>\d+|X)\} less to cast(?: for each (?<each>[^.,]+)|, where X is (?<x>[^.]+)| (?:if|as long as) (?<if>[^.]+))\.$", Options);
            if (match.Success)
            {
                Amount less = null;
                if (match.Groups["each"].Success && match.Groups["n"].Value != "X") less = ParseCount(match.Groups["each"].Value)?.Times(int.Parse(match.Groups["n"].Value));
                else if (match.Groups["x"].Success) less = ParseExpression(match.Groups["x"].Value);
                else if (match.Groups["if"].Success && match.Groups["n"].Value != "X" && ParseCondition(match.Groups["if"].Value) is Condition condition)
                {
                    var number = int.Parse(match.Groups["n"].Value);
                    less = new Amount(line, c => condition.IsMet(c) ? number : 0);
                }
                if (less == null) return false;
                var before = _behavior.CostsLess;
                _behavior.CostsLess = before == null ? less : new Amount(line, c => before.Evaluate(c) + less.Evaluate(c));
                return true;
            }
            match = Regex.Match(line, @"^(?:If (?<if>[^,]+), )?you may (?<cost>.+?) rather than pay ~'s mana cost(?: if (?<if>[^,.]+))?\.$", Options);
            if (match.Success)
            {
                var isFree = match.Groups["cost"].Value == "cast ~ without paying its mana cost";
                var condition = match.Groups["if"].Success ? ParseCondition(match.Groups["if"].Value) : null;
                var cost = isFree ? new Cost() : ParseCost(match.Groups["cost"].Value);
                if (cost == null || (match.Groups["if"].Success && condition == null)) return false;
                _behavior.CastingOptions.Add(new CastingOption("Alternative cost") { InsteadOfMana = cost.Mana, IsWithoutMana = cost.Mana == null, Extra = WithoutMana(cost), Condition = condition });
                return true;
            }
            match = Regex.Match(line, @"^If (?<if>[^,]+), you may cast ~ without paying its mana cost\.$", Options);
            if (match.Success && ParseCondition(match.Groups["if"].Value) is Condition free)
            {
                _behavior.CastingOptions.Add(new CastingOption("Without paying its mana cost") { IsWithoutMana = true, Condition = free });
                return true;
            }
            return false;
        }

        /// <summary>A cost on its own, for ward.</summary>
        internal static Cost ParseCostText(string text, bool isSeldom = false, bool isLast = false)
        {
            var parser = new OracleParser("", "", "Creature") { _scope = new Scope(), _isSeldom = isSeldom, _isLast = isLast };
            return parser.ParseCost(parser.Normalize(text));
        }

        private static Cost WithoutMana(Cost cost)
        {
            cost.Mana = null;
            return cost.Text.Length == 0 ? null : cost;
        }

        // ---------------------------------------------------------------- Entering

        /// <summary>"You may have ~ enter as a copy of any creature on the battlefield, except ..."</summary>
        private bool TryEntersAsCopy(string line)
        {
            var match = Regex.Match(line, @"^You may have ~ enter(?<tapped> tapped)? as a copy of (?:any|an?) (?<cards>[^,.]+?)(?:, except (?<except>.+?))?(?:\.|(?<=""))$", Options);
            if (!match.Success || _behavior.EntersAsCopy != null) return false;
            // "Any creature card in a graveyard" is no permanent.
            var card = Regex.IsMatch(match.Groups["cards"].Value, @"\bcard in a graveyard\b", Options) ? ParseNoun(match.Groups["cards"].Value) : null;
            var filter = card?.IsCard == true && card.Zone == ZoneType.Graveyard ? card.Filter : ParsePermanents(match.Groups["cards"].Value);
            var changes = match.Groups["except"].Success ? ParseCopyChanges(match.Groups["except"].Value) : null;
            if (filter == null || (match.Groups["except"].Success && changes == null)) return false;
            _behavior.EntersAsCopy = new CopyRule(filter, changes) { Zone = card == null ? ZoneType.Battlefield : ZoneType.Graveyard, IsTapped = match.Groups["tapped"].Success };
            return true;
        }

        /// <summary>What follows "a copy of ..., except". Null if any part of it is unknown.</summary>
        private static CopyChanges ParseCopyChanges(string text)
        {
            var changes = new CopyChanges();
            // Only outside of quotation marks.
            const string outside = "(?=[^\"]*(?:\"[^\"]*\"[^\"]*)*$)";
            text = Regex.Replace(text.Trim(), "\\b(?:they're|he's|she's|the token is|the token's)\\b", "it's", Options);
            text = Regex.Replace(text, "\\b(?:his|her) name\\b", "its name", Options);
            text = Regex.Replace(text, "(?<comma>, | and |, and )(?<verb>is|has|loses) " + outside, m => m.Groups["comma"].Value + (m.Groups["verb"].Value.Equals("is", StringComparison.OrdinalIgnoreCase) ? "it's " : $"it {m.Groups["verb"].Value.ToLowerInvariant()} "), Options);
            foreach (var part in Regex.Split(text, @",? and (?=(?:it|its|his|her|the token)\b)" + outside + @"|, (?=(?:it|its|his|her|the token)\b)" + outside, Options))
            {
                if (Regex.IsMatch(part, "^(?:it isn't|it's not|the token isn't|the token's not|they aren't|the tokens aren't) legendary$", Options))
                {
                    changes.IsNotLegendary = true;
                    continue;
                }
                var match = Regex.Match(part, "^(?:it's|the token's|the token is) an? (?<types>[a-z ]+) in addition to its other (?:creature )?types$", Options);
                if (match.Success)
                {
                    var types = match.Groups["types"].Value.Split(' ').Select(ParseType).ToList();
                    if (types.Contains(null)) return null;
                    changes.AddTypes.AddRange(types);
                    continue;
                }
                if (Regex.IsMatch(part, "^its power and toughness are equal to ~'s power and toughness$", Options))
                {
                    changes.KeepsSize = true;
                    continue;
                }
                if (Regex.IsMatch(part, "^(?:it|the token) loses soulbond$", Options))
                {
                    changes.LosesSoulbond = true;
                    continue;
                }
                if (ParseNewSelf(part, changes) || ParseMoreCopyChange(part, changes)) continue;
                match = Regex.Match(part, @"^its starting loyalty is (?<n>\d+)$", Options);
                if (match.Success)
                {
                    changes.Loyalty = int.Parse(match.Groups["n"].Value);
                    continue;
                }
                match = Regex.Match(part, @"^(?:it|the token) enters with an additional (?<counter>[+-]1/[+-]1|[a-z]+) counter on it(?: if it's an? (?<type>[a-z]+))?$", Options);
                if (match.Success)
                {
                    var type = match.Groups["type"].Success ? ParseType(match.Groups["type"].Value) : null;
                    if (match.Groups["type"].Success && type == null) return null;
                    changes.Counters.Add((match.Groups["counter"].Value, type));
                    continue;
                }
                match = Regex.Match(part, @"^(?<it>it|the token) has (?<keywords>[^""]+?),? and ""(?<quoted>[^""]+)""$", Options);
                if (match.Success)
                {
                    var both = ParseCopyChanges($"it has {match.Groups["keywords"].Value}");
                    var abilitiesToo = ParseQuoted(match.Groups["quoted"].Value);
                    if (both == null || abilitiesToo == null) return null;
                    changes.Abilities.Keywords.AddRange(both.Abilities.Keywords);
                    changes.Abilities.Include(abilitiesToo);
                    continue;
                }
                match = Regex.Match(part, @"^(?:it|the token) has (?:""(?<quoted>[^""]+)""|(?<keywords>[^""]+))$", Options);
                if (!match.Success) return null;
                if (match.Groups["quoted"].Success)
                {
                    var abilities = ParseQuoted(match.Groups["quoted"].Value);
                    if (abilities == null) return null;
                    changes.Abilities.Include(abilities);
                    continue;
                }
                var keywords = ParseKeywords(match.Groups["keywords"].Value);
                if (keywords == null)
                {
                    // Myriad and the like are abilities and no keywords of the engine.
                    var abilities = Grantable.IsMatch(match.Groups["keywords"].Value) ? ParseQuoted(Capitalize(match.Groups["keywords"].Value)) : null;
                    if (abilities == null) return null;
                    changes.Abilities.Include(abilities);
                    continue;
                }
                changes.Abilities.Keywords.AddRange(keywords);
            }
            return changes;
        }

        /// <summary>
        /// "As ~ enters, choose a creature type", or one of several. The same words are used for colors, card types and
        /// land types, which are not supported.
        /// </summary>
        private bool TryChooseType(string line)
        {
            var match = Regex.Match(line, @"^As ~ enters, choose (?<what>[^.]+)\.(?: (?<rest>.+))?$", Options);
            if (!match.Success || _behavior.ChoosesTypeFrom != null) return false;
            var what = match.Groups["what"].Value;
            var color = Regex.Match(what, "^a color(?: other than (?<except>[a-z]+))?$", Options);
            IReadOnlyList<string> types;
            if (color.Success)
            {
                var except = color.Groups["except"].Success ? Capitalize(color.Groups["except"].Value) : null;
                types = new[] { "White", "Blue", "Black", "Red", "Green" }.Where(c => c != except).ToArray();
            }
            else
            {
                types = what == "a creature type" ? Subtypes.CreatureTypes : Regex.Split(what, ",? or |, ").Select(Capitalize).ToArray();
                if (types.Count < 2 || !(types.All(Subtypes.IsCreatureType) || types.All(CardTypes.Contains))) return false;
            }

            _behavior.ChoosesTypeFrom = types;
            _choosesColor = color.Success;
            if (!match.Groups["rest"].Success || TryEntersLine(match.Groups["rest"].Value)) return true;
            _behavior.ChoosesTypeFrom = null;
            _choosesColor = false;
            return false;
        }

        private bool TryEntersLine(string line)
        {
            if (TryRareEntersLine(line) || TryEntersAsCopy(line) || TryChooseType(line) || TryChooseName(line)) return true;
            var match = Regex.Match(line, @"^~ enters tapped(?: unless (?<unless>[^.]+))?\.$", Options);
            if (match.Success)
            {
                var condition = match.Groups["unless"].Success ? ParseCondition(match.Groups["unless"].Value) : null;
                if (_behavior.Enters != null || (match.Groups["unless"].Success && condition == null)) return false;
                _behavior.Enters = new EntersRule { IsTapped = true, UntappedIf = condition };
                return true;
            }
            match = Regex.Match(line, @"^As ~ enters, you may pay (?<life>\d+) life\. If you don't, it enters tapped\.$", Options);
            if (match.Success)
            {
                if (_behavior.Enters != null) return false;
                _behavior.Enters = new EntersRule { IsTapped = true, LifeToEnterUntapped = int.Parse(match.Groups["life"].Value) };
                return true;
            }
            match = Regex.Match(line, @"^As ~ enters, you may reveal an? (?<cards>[^.]+ from your hand)\. If you don't, (?:it|~) enters tapped\.$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["cards"].Value);
                if (_behavior.Enters != null || noun == null || !noun.IsCard || noun.Zone != ZoneType.Hand) return false;
                _behavior.Enters = new EntersRule { IsTapped = true, RevealToEnterUntapped = noun.Filter };
                return true;
            }
            match = Regex.Match(line, $@"^~ enters with (?<n>{Number}) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it(?: for each (?<each>[^.]+)|, where X is (?<x>[^.]+))?\.$", Options);
            if (!match.Success) return TryEntersWithIf(line);
            if (_behavior.Enters?.CounterType != null) return false;
            if (match.Groups["x"].Success) _scope.X = ParseExpression(match.Groups["x"].Value);
            if (match.Groups["each"].Success) _scope.Factor = ParseCount(match.Groups["each"].Value);
            if ((match.Groups["x"].Success && _scope.X == null) || (match.Groups["each"].Success && _scope.Factor == null)) return false;
            var count = ParseNumber(match.Groups["n"].Value);
            if (count == null || (_scope.UsesX && _scope.X == null && !_hasX)) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            _behavior.Enters.CounterType = match.Groups["type"].Value;
            _behavior.Enters.CounterCount = count;
            return true;
        }

        /// <summary>"If ~ was kicked, it enters with two +1/+1 counters on it."</summary>
        private bool TryEntersWithIf(string line)
        {
            var match = Regex.Match(line, $@"^If (?<if>[^,]+), (?:~|it|he|she|they) enters? with (?<n>{Number}) (?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|him|her|them)(?:, where X is (?<x>[^.]+))?\.$", Options);
            if (!match.Success) match = Regex.Match(line, $@"^~ enters with (?<n>{Number}) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it if (?<if>[^.]+)\.$", Options);
            if (!match.Success) return false;
            _scope.It = CardSet.Source;
            var condition = ParseCondition(match.Groups["if"].Value);
            if (match.Groups["x"].Success) _scope.X = ParseExpression(match.Groups["x"].Value);
            var count = ParseNumber(match.Groups["n"].Value);
            if (condition == null || count == null || (match.Groups["x"].Success && _scope.X == null) || (_scope.UsesX && _scope.X == null && !_hasX)) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            _behavior.Enters.MoreCounters.Add((match.Groups["type"].Value, new Amount(line, c => condition.IsMet(c) ? count.Evaluate(c) : 0)));
            return true;
        }

        // ---------------------------------------------------------------- Static abilities

        private static readonly Regex AsLongAs1 = new Regex(@"^As long as (?<if>[^,]+), (?<rest>.+)$", Options);
        private static readonly Regex AsLongAs2 = new Regex(@"^(?<rest>[^""]+) as long as (?<if>[^,""]+)\.$", Options);
        /// <summary>"As long as you control another Cleric, Rogue, Warrior, or Wizard." Only a condition that is understood as a whole counts.</summary>
        private static readonly Regex AsLongAsList = new Regex(@"^(?<rest>[^,.""]+) as long as (?<if>[^.""]+, or [^,.""]+)\.$", Options);

        private bool TryStatic(string line)
        {
            var match = AsLongAs1.Match(line);
            if (!match.Success) match = AsLongAs2.Match(line);
            if (!match.Success && _isSeldom) match = AsLongAsList.Match(line);
            Condition condition = null;
            var text = line;
            // "As long as this card is in your graveyard and you control a Mountain, ..."
            var buried = Regex.Match(line, "^As long as ~ is in your graveyard(?: and (?<if>[^,]+))?, (?<rest>.+)\\.$", Options);
            if (buried.Success)
            {
                if (buried.Groups["if"].Success && (condition = ParseCondition(buried.Groups["if"].Value)) == null) return false;
                var granted = ParseModification(buried.Groups["rest"].Value, line);
                if (granted == null || granted.AppliesTo != TriggerSubject.Matching) return false;
                (granted.Condition, granted.WorksInGraveyard) = (condition, true);
                _behavior.Statics.Add(granted);
                return true;
            }
            if (match.Success)
            {
                // "It" is what the sentence is about.
                if (!_isSpell) _scope.It = Regex.IsMatch(match.Groups["rest"].Value, "^(?:equipped|enchanted) (?:creature|permanent) ", Options) ? CardSet.Attached : CardSet.Source;
                condition = ParseCondition(match.Groups["if"].Value);
                if (condition == null) return false;
                text = match.Groups["rest"].Value.TrimEnd('.') + ".";
                // "As long as equipped creature is legendary, it has hexproof"
                var about = Regex.Match(match.Groups["if"].Value, "^(?:equipped|enchanted) (?:creature|permanent)", Options);
                text = Regex.Replace(text, "^it ", (about.Success ? Capitalize(about.Value) : "~") + " ", Options);
            }
            if (condition == null && (TryRuleChange(line) || TryEnchantedPlayerRule(line))) return true;
            var isEminence = condition != null && AlsoInCommandZone.IsMatch(match.Groups["if"].Value);
            // What changes cards is worked out from the battlefield alone.
            bool WorksWithEminence(StaticAbility one) => !isEminence || (one.IsAlsoInCommandZone = one.Change == null && one.Replacement == null);
            var during = Regex.Match(text, "^(?:During your turn, (?<rest>.+)|(?<rest>.+ (?:can't|has|have|gets?) .+) during your turn\\.)$", Options);
            if (during.Success && condition == null) (condition, text) = (Condition.YourTurn, during.Groups["rest"].Value.TrimEnd('.') + ".");
            condition = condition ?? ParseMoment(ref text);
            if (ParseStaticRules(text) is List<StaticAbility> rules)
            {
                foreach (var rule in rules)
                {
                    if ((condition != null && rule.Condition != null) || !WorksWithEminence(rule)) return false;
                    rule.Condition = rule.Condition ?? condition;
                }
                _behavior.Statics.AddRange(rules);
                return true;
            }
            if (_scope.Targets.Count == 0 && (TryStaticForBoth(line) || TryStaticPair(line))) return true;
            if (Regex.IsMatch(line, @"^~ is every creature type\.$", Options))
            {
                // That is what changeling means.
                _behavior.Keywords.Add(Keyword.Changeling);
                return true;
            }

            var everywhere = Regex.Match(text, @"^(?<rest>Creatures you control are [^.]+)\. The same is true for creature spells you control and creature cards you own that aren't on the battlefield\.$", Options);
            if (everywhere.Success) text = everywhere.Groups["rest"].Value;
            var ability = ParseModification(text.TrimEnd('.'), line);
            if (ability == null || !WorksWithEminence(ability)) return false;
            if (everywhere.Success && (condition != null || !(ability.Change.AddsChosenType || ability.Change.AddsEveryCreatureType))) return false;
            ability.AppliesInAllZones = everywhere.Success;
            ability.Condition = And(condition, ability.Condition);
            _behavior.Statics.Add(ability);
            return true;
        }

        private const string Predicate = "gets?|has|have|is|are|isn't|can't|can|assigns?|loses?|doesn't|don't|attacks?";
        private static readonly Regex NextPredicate = new Regex($@"(?:, and |,? and |, )(?:it )?(?=(?:{Predicate}) )", Options);

        /// <summary>"Creatures you control get +1/+1 and have flying" and the like.</summary>
        private StaticAbility ParseModification(string text, string line)
        {
            if (Attempt(() => ParseOneModification(text, line)) is StaticAbility single) return single;
            // "Equipped creature can't be blocked, has shroud, and is an Assassin in addition to its other types"
            var starts = NextPredicate.Matches(text).Cast<Match>().Where(m => text.Take(m.Index).Count(c => c == '"') % 2 == 0).ToList();
            if (starts.Count == 0) return null;
            var whole = ParseOneModification(text.Substring(0, starts[0].Index), line);
            if (whole == null) return null;
            for (var i = 0; i < starts.Count; i++)
            {
                var start = starts[i].Index + starts[i].Length;
                var part = ParseOneModification("~ " + text.Substring(start, (i + 1 < starts.Count ? starts[i + 1].Index : text.Length) - start), line);
                if (part == null) return null;
                whole.Change = Combine(whole.Change, part.Change);
                if (whole.Change == null) return null;
            }
            return whole;
        }

        private StaticAbility Attempt(Func<StaticAbility> parse)
        {
            var before = _scope;
            _scope = before.Copy();
            var ability = parse();
            if (ability == null) _scope = before;
            return ability;
        }

        /// <summary>Two changes to the same permanents as one, or null when both say something about the same thing.</summary>
        private static Modification Combine(Modification a, Modification b)
        {
            if ((a.Power != null && b.Power != null) || (a.SetPower != null && b.SetPower != null) || (a.SetColors != null && b.SetColors != null)) return null;
            if (a.Abilities != null) a.Abilities.Include(b.Abilities ?? new CardBehavior());
            return new Modification
            {
                Power = a.Power ?? b.Power,
                Toughness = a.Toughness ?? b.Toughness,
                SetPower = a.SetPower ?? b.SetPower,
                SetToughness = a.SetToughness ?? b.SetToughness,
                SwitchesStats = a.SwitchesStats || b.SwitchesStats,
                Keywords = a.Keywords.Concat(b.Keywords).ToList(),
                KeywordsOf = a.KeywordsOf ?? b.KeywordsOf,
                Goads = a.Goads || b.Goads,
                RemovesAbilities = a.RemovesAbilities || b.RemovesAbilities,
                AddTypes = a.AddTypes.Concat(b.AddTypes).ToList(),
                AddsChosenType = a.AddsChosenType || b.AddsChosenType,
                TypesOf = a.TypesOf ?? b.TypesOf,
                AddsEveryCreatureType = a.AddsEveryCreatureType || b.AddsEveryCreatureType,
                RemovesCreatureTypes = a.RemovesCreatureTypes || b.RemovesCreatureTypes,
                RemoveTypes = a.RemoveTypes.Concat(b.RemoveTypes).ToList(),
                ReplacesTypes = a.ReplacesTypes || b.ReplacesTypes,
                SetsLandTypes = a.SetsLandTypes || b.SetsLandTypes,
                RemoveKeywords = a.RemoveKeywords.Concat(b.RemoveKeywords).ToList(),
                RemovesForGood = a.RemovesForGood || b.RemovesForGood,
                SetColors = a.SetColors ?? b.SetColors,
                SetsChosenColor = a.SetsChosenColor || b.SetsChosenColor,
                Abilities = a.Abilities ?? b.Abilities,
                ActivatedOf = a.ActivatedOf ?? b.ActivatedOf,
                OnceEachOf = a.OnceEachOf || b.OnceEachOf,
                OnlyLoyaltyOf = a.OnlyLoyaltyOf || b.OnlyLoyaltyOf,
                Name = a.Name ?? b.Name,
                LifeForMana = a.LifeForMana + b.LifeForMana
            };
        }

        /// <summary>"An Insect artifact creature with base power and toughness 0/1", which replaces what the card was. Null if unknown.</summary>
        private static Modification ParseNewLook(string text)
        {
            var match = Regex.Match(text, @"^(?:an? )?(?<words>[A-Za-z' \-]+?) with base power and toughness (?<p>\d+)/(?<t>\d+)$", Options);
            if (!match.Success) return null;
            var types = new List<string>();
            var colors = new List<ManaType>();
            var isColorless = false;
            foreach (var word in match.Groups["words"].Value.Split(' ').Where(w => w != "and"))
            {
                if (ParseColor(word) is ManaType color) colors.Add(color);
                else if (word == "colorless") isColorless = true;
                else if (ParseType(word) is string type) types.Add(type);
                else return null;
            }
            // "Is a blue Frog" without the word creature only takes the place of the creature types.
            var isWhole = types.Contains("Creature");
            if (types.Any(t => !Subtypes.IsCreatureType(t) && t != "Artifact" && t != "Creature") || (!isWhole && types.Contains("Artifact"))) return null;
            return new Modification
            {
                ReplacesTypes = isWhole, RemovesCreatureTypes = !isWhole, AddTypes = types, SetColors = colors.Count > 0 || isColorless ? colors : null,
                SetPower = int.Parse(match.Groups["p"].Value), SetToughness = int.Parse(match.Groups["t"].Value)
            };
        }

        private StaticAbility ParseOneModification(string text, string line)
        {
            var ability = new StaticAbility(line);
            var change = new Modification();
            bool SetSubject(string who)
            {
                var (subject, cards) = ParseSubject(who);
                (ability.AppliesTo, ability.Cards, ability.Change) = (subject, cards, change);
                return subject != TriggerSubject.Anything;
            }

            if (ParseMoreModification(text, line) is StaticAbility more) return more;

            // "... gets +1/+1 and is every creature type", "... gets +2/+2, has reach, and is every creature type"
            var match = Regex.Match(text, @"^(?<rest>[^.]+?),? and is (?:every creature type|all creature types)$", Options);
            if (match.Success)
            {
                ability = ParseModification(Regex.Replace(match.Groups["rest"].Value, ", (?=(?:has|have) )", " and ", Options), line);
                if (ability != null) ability.Change.AddsEveryCreatureType = true;
                return ability;
            }
            match = Regex.Match(text, @"^(?<who>[^,.]+?) (?<verb>is|are) (?<look>.+? with base power and toughness \d+/\d+)(?:,? and (?:has (?<keywords>[a-z ,]+?),? and )?it loses all other (?<all>abilities, )?card types,? and creature types)?$", Options);
            if (match.Success && ParseNewLook(match.Groups["look"].Value) is Modification look)
            {
                change = look;
                if (match.Groups["keywords"].Success && (change.Keywords = ParseKeywords(match.Groups["keywords"].Value)) == null) return null;
                // The other abilities go first, so that those from this effect stay.
                change.RemovesAbilities = match.Groups["all"].Success;
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }
            match = Regex.Match(text, @"^(?<who>[^,.]+?) (?:is|are) (?:an? )?(?<types>every (?:basic )?land type|[A-Za-z ,\-]+?) in addition to (?:its|their) other (?:[a-z]+ )?types$", Options);
            if (match.Success && !match.Groups["types"].Value.StartsWith("the chosen", StringComparison.OrdinalIgnoreCase) && !match.Groups["types"].Value.EndsWith("every creature type", StringComparison.OrdinalIgnoreCase))
            {
                var types = match.Groups["types"].Value.StartsWith("every", StringComparison.OrdinalIgnoreCase)
                    ? match.Groups["types"].Value.Contains("basic") ? BasicLandTypes : Subtypes.LandTypes.ToArray()
                    : match.Groups["types"].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and").Select(ParseType).ToArray();
                // A new creature would need power and toughness, which this does not say.
                if (types.Contains(null) || types.Contains("Creature")) return null;
                change.AddTypes = types;
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }
            match = Regex.Match(text, @"^(?<who>[^,.]+?) (?:isn't|aren't) (?:a )?creatures?$", Options);
            if (match.Success)
            {
                change.RemoveTypes = new[] { "Creature" };
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }
            match = Regex.Match(text, @"^(?<who>[^,.]+?) loses? (?<keywords>(?!all )[a-z ,]+)$", Options);
            if (match.Success)
            {
                change.RemoveKeywords = ParseKeywords(match.Groups["keywords"].Value);
                return change.RemoveKeywords != null && SetSubject(match.Groups["who"].Value) ? ability : null;
            }
            match = Regex.Match(text, @"^(?<who>[^,.]+?) (?:is|are) (?:(?<every>every creature type|all creature types)|the chosen (?:creature )?type(?<also> in addition to (?:its|their) other (?:creature )?types)?)$", Options);
            if (match.Success)
            {
                change.AddsEveryCreatureType = match.Groups["every"].Success;
                change.AddsChosenType = !change.AddsEveryCreatureType;
                change.RemovesCreatureTypes = change.AddsChosenType && !match.Groups["also"].Success;
                if (change.AddsChosenType && !ChoosesType) return null;
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            match = Regex.Match(text, @"^(?<who>.+?) gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X))(?: for each (?<each>[^,.]+?)|, where X is (?<x>[^,.]+))?(?: and (?:has|have) (?<keywords>[^""]+))?$", Options);
            if (match.Success)
            {
                if (match.Groups["each"].Success && (_scope.Factor = ParseCount(match.Groups["each"].Value)) == null) return null;
                if (match.Groups["x"].Success && (_scope.X = ParseExpression(match.Groups["x"].Value)) == null) return null;
                change.Power = ParseBonus(match.Groups["p"].Value);
                change.Toughness = ParseBonus(match.Groups["t"].Value);
                if (_scope.UsesX && _scope.X == null) return null;
                if (match.Groups["keywords"].Success)
                {
                    if (!GrantKeywords(match.Groups["keywords"].Value, change)) return null;
                }
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            match = Regex.Match(text, @"^(?<who>.+?) (?:has|have) base power and toughness (?<p>\d+)/(?<t>\d+)$", Options);
            if (match.Success)
            {
                change.SetPower = int.Parse(match.Groups["p"].Value);
                change.SetToughness = int.Parse(match.Groups["t"].Value);
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            // "Gets +1/+1 and has trample and "Whenever ..."": the same change with one more ability.
            match = Regex.Match(text, @"^(?<rest>.+? (?:has|have) [^""]+?),? and ""(?<quoted>[^""]+)""$", Options);
            if (match.Success)
            {
                var most = ParseOneModification(match.Groups["rest"].Value, line);
                var quoted = most?.Change == null ? null : ParseQuoted(match.Groups["quoted"].Value);
                if (quoted == null) return null;
                most.Change.Abilities = most.Change.Abilities ?? new CardBehavior();
                most.Change.Abilities.Include(quoted);
                return most;
            }

            match = Regex.Match(text, @"^(?<who>[^""]+?) (?:has|have) ""(?<one>[^""]+)"" and ""(?<two>[^""]+)""$", Options);
            if (match.Success)
            {
                var (one, two) = (ParseQuoted(match.Groups["one"].Value), ParseQuoted(match.Groups["two"].Value));
                if (one == null || two == null) return null;
                change.Abilities = new CardBehavior();
                change.Abilities.Include(one);
                change.Abilities.Include(two);
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            match = Regex.Match(text, @"^(?<who>.+?) (?:has|have) ""(?<quoted>.+)""$", Options);
            if (match.Success)
            {
                change.Abilities = ParseQuoted(match.Groups["quoted"].Value);
                return change.Abilities != null && SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            match = Regex.Match(text, @"^(?<who>.+?) (?:has|have) (?<keywords>[^""]+)$", Options);
            if (match.Success)
            {
                if (Regex.IsMatch(match.Groups["keywords"].Value, @"^equip \{\d+\}$", Options))
                {
                    // Only Equipment has a use for it.
                    if (!Regex.IsMatch(match.Groups["who"].Value, "^(?:Equipment|~)", Options)) return null;
                    change.Abilities = ParseQuoted(Capitalize(match.Groups["keywords"].Value));
                    return change.Abilities != null && SetSubject(match.Groups["who"].Value) ? ability : null;
                }
                if (!GrantKeywords(match.Groups["keywords"].Value, change)) return null;
                return SetSubject(match.Groups["who"].Value) ? ability : null;
            }

            match = Regex.Match(text, @"^(?<who>.+?) (?<what>can't attack or block alone|can't attack alone|can't block alone|can only attack alone|can't attack or block|can't attack|can't block and can't be blocked|can't block|can't be blocked|attacks? each combat if able|loses? all abilities|can't become untapped|(?:doesn't|don't) untap during (?:your|its controller's|their controllers') untap steps?)$", Options);
            if (!match.Success) return null;
            switch (Regex.Replace(match.Groups["what"].Value.ToLowerInvariant(), "^(?:attacks|loses|doesn't|don't) ", ""))
            {
                case "can't attack or block": change.Keywords = new[] { Keyword.CannotAttack, Keyword.CannotBlock }; break;
                case "can't attack or block alone": change.Keywords = new[] { Keyword.CannotAttackAlone, Keyword.CannotBlockAlone }; break;
                case "can't attack alone": change.Keywords = new[] { Keyword.CannotAttackAlone }; break;
                case "can't block alone": change.Keywords = new[] { Keyword.CannotBlockAlone }; break;
                case "can only attack alone": change.Keywords = new[] { Keyword.OnlyAttacksAlone }; break;
                case "can't attack": change.Keywords = new[] { Keyword.CannotAttack }; break;
                case "can't block and can't be blocked": change.Keywords = new[] { Keyword.CannotBlock, Keyword.CannotBeBlocked }; break;
                case "can't block": change.Keywords = new[] { Keyword.CannotBlock }; break;
                case "can't be blocked": change.Keywords = new[] { Keyword.CannotBeBlocked }; break;
                case "can't become untapped": change.Keywords = new[] { Keyword.CannotBecomeUntapped }; break;
                case "each combat if able":
                case "attack each combat if able": change.Keywords = new[] { Keyword.MustAttack }; break;
                case "all abilities":
                case "lose all abilities": change.RemovesAbilities = true; break;
                default: change.Keywords = new[] { Keyword.DoesNotUntap }; break;
            }
            return SetSubject(match.Groups["who"].Value) ? ability : null;
        }

        /// <summary>Static abilities that change the rules or costs, and not what permanents look like.</summary>
        private bool TryRuleChange(string line)
        {
            bool Add(StaticAbility ability)
            {
                _behavior.Statics.Add(ability);
                return true;
            }

            if (Regex.IsMatch(line, @"^You have no maximum hand size\.$", Options)) return Add(new StaticAbility(line) { RemovesMaximumHandSize = true });
            if (Regex.IsMatch(line, @"^You control enchanted (?:creature|permanent|enchantment|artifact|land)\.$", Options)) return Add(new StaticAbility(line) { GrantsControl = true });

            var match = Regex.Match(line, @"^Each land is an? (?<type>Plains|Island|Swamp|Mountain|Forest) in addition to its other land types\.$", Options);
            if (match.Success)
            {
                var type = match.Groups["type"].Value;
                return Add(new StaticAbility(line)
                {
                    AppliesTo = TriggerSubject.Matching,
                    Cards = new CardFilter("lands", "Land"),
                    Change = new Modification { AddTypes = new[] { type } }
                });
            }

            match = Regex.Match(line, @"^You may play (?<n>an|two) additional lands? on each of your turns\.$", Options);
            if (match.Success) return Add(new StaticAbility(line) { ExtraLandPlays = ParseWord(match.Groups["n"].Value.ToLowerInvariant()) });

            match = Regex.Match(line, @"^~'s (?:(?<both>power and toughness are each)|power is) equal to (?<what>[^.]+?)(?<more> and its toughness is equal to that number plus (?<plus>\d+))?\.$", Options);
            if (match.Success)
            {
                // "The number of fade counters on it": nothing but the creature itself can be meant.
                var amount = ParseExpression(Regex.Replace(match.Groups["what"].Value, "(?<= counters on )it$", "~", Options));
                if (amount == null) return false;
                _behavior.Power = amount;
                if (match.Groups["both"].Success) _behavior.Toughness = amount;
                if (match.Groups["more"].Success) _behavior.Toughness = amount.Plus(int.Parse(match.Groups["plus"].Value));
                return true;
            }

            match = Regex.Match(line, $@"^(?:Each )?(?<spells>.+?)(?<who> you cast| your opponents cast|)(?<of> of the chosen (?:type|color)| with [^.]+?| that(?:'s| are) [^.]+?)? costs? (?<cost>{Mana}) (?<how>less|more) to cast\.(?<colored> This effect reduces only the amount of colored mana you pay\.)?$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["spells"].Value + match.Groups["of"].Value);
                var cost = ManaCost.Parse(match.Groups["cost"].Value);
                if (noun == null || !noun.IsSpell || !cost.IsSupported || cost.XCount > 0) return false;
                var caster = match.Groups["who"].Value.Contains("you cast") ? Side.You : match.Groups["who"].Length > 0 ? Side.Opponent : Side.Any;
                var isLess = match.Groups["how"].Value == "less";
                if (match.Groups["colored"].Success && !isLess) return false;
                return Add(new StaticAbility(line)
                {
                    CostChange = new CostChange(noun.Filter, caster, isLess ? cost : null, isLess ? null : cost) { ReducesOnlyColored = match.Groups["colored"].Success }
                });
            }

            match = Regex.Match(line, @"^(?<cards>.+?) enter tapped\.$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                return filter != null && Add(new StaticAbility(line) { Replacement = new ReplacementEffect(ReplacementType.EntersTapped) { Cards = filter } });
            }
            var replacement = ParseReplacement(line);
            return replacement != null && Add(new StaticAbility(line) { Replacement = replacement });
        }

        private ReplacementEffect ParseReplacement(string line)
        {
            if (Regex.IsMatch(line, @"^If you would gain life, you gain twice that much life instead\.$", Options)) return new ReplacementEffect(ReplacementType.GainLife) { Player = Side.You, Times = 2 };
            var match = Regex.Match(line, @"^If you would gain life, you gain that much life plus (?<n>\d+) instead\.$", Options);
            if (match.Success) return new ReplacementEffect(ReplacementType.GainLife) { Player = Side.You, Plus = int.Parse(match.Groups["n"].Value) };
            if (Regex.IsMatch(line, @"^If (?:an effect would create one or more tokens under your control, it creates twice that many of those tokens instead|one or more tokens would be created under your control, twice that many of those tokens are created instead)\.$", Options))
            {
                return new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, Times = 2 };
            }
            match = Regex.Match(line, @"^If one or more \+1/\+1 counters would be put on (?<what>.+? you control), (?:(?<twice>twice that many)|that many plus one) \+1/\+1 counters are put on (?:it|that creature|that permanent) instead\.$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options));
                return filter == null ? null : new ReplacementEffect(ReplacementType.PlaceCounters)
                {
                    Cards = filter, CounterType = CounterType.PlusOnePlusOne, Times = match.Groups["twice"].Success ? 2 : 1, Plus = match.Groups["twice"].Success ? 0 : 1
                };
            }
            match = Regex.Match(line, @"^(?:Each )?(?<what>.+?) enters? with (?<n>an|two|three|four) additional (?<type>[+-]1/[+-]1|[a-z]+) counters? on (?:it|them)\.$", Options);
            if (match.Success)
            {
                var filter = match.Groups["what"].Value == "~" ? null : ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = filter, CounterType = match.Groups["type"].Value, Plus = ParseWord(match.Groups["n"].Value.ToLowerInvariant()) };
            }
            match = Regex.Match(line, @"^If a triggered ability of (?:an? )?(?<what>[^,.]+?) triggers, (?:it|that ability) triggers an additional time\.$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = filter };
            }
            match = Regex.Match(line, @"^If a card (?<token>or token )?would be put into (?<whose>a|an opponent's|your) graveyard from anywhere, exile (?:it|that card) instead\.$", Options);
            if (!match.Success) return null;
            var whose = match.Groups["whose"].Value.ToLowerInvariant();
            return new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Player = whose == "a" ? Side.Any : whose == "your" ? Side.You : Side.Opponent, OnlyCards = !match.Groups["token"].Success };
        }
    }
}

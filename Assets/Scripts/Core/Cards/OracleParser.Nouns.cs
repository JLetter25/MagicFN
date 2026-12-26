using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Noun phrases, numbers, conditions, keywords and costs.
    internal sealed partial class OracleParser
    {
        private const string Number = @"(?:an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|twenty|thirty|forty|fifty|X|\d+|that many|that much|twice X)";
        private const string Mana = @"(?:\{[^}]+\})+";

        // ---------------------------------------------------------------- Cards

        /// <summary>A description of cards together with the zone they are in.</summary>
        private sealed class Noun
        {
            public CardFilter Filter;
            public ZoneType Zone = ZoneType.Battlefield;

            /// <summary>False when the text did not say where the cards are.</summary>
            public bool HasZone;
            public bool IsCard;
            public bool IsSpell;

            /// <summary>For "that's red or green".</summary>
            public List<ManaType> OfColors;

            /// <summary>A limit such as X, which is not known when targets are first looked for.</summary>
            public bool HasOpenLimit;

            /// <summary>True when that limit is known, or announced as X, before targets are chosen.</summary>
            public bool IsLimitKnownEarly;

            /// <summary>For "mana value X or less", with the X that is chosen for the cost.</summary>
            public bool LimitIsX;

            /// <summary>For "that player controls" after "target player": which one of the targets that is.</summary>
            public int? OfTarget;
        }

        private static readonly Regex Qualifier = new Regex(@"^(?<rest>.+?),? (?:" +
            @"(?<you>(?:that )?you control)|(?<own>(?:that )?you own)|(?<notyou>you don't control|(?:that )?an opponent controls|(?:that )?your opponents control|you do not control|opponents control)|" +
            @"(?<cursed>enchanted (?:player|opponent) controls|attacking enchanted (?:player|opponent))|(?<player>that (?:player|opponent) controls|defending player controls|they control)|(?<nothing>on the battlefield)|(?<other>other than ~)|(?:other than the permanent named (?<giver>.+)$)|" +
            @"(?<chosencolor>of the chosen color|that(?:'s| is| are) the chosen color)|of (?<chosen>the chosen (?:creature )?type|that type|the creature type of your choice)|that (?:isn't|aren't) of (?<notchosen>the chosen (?:creature )?type|that type)|" +
            @"(?:each )?with power (?<above>greater than its base power)|" +
            @"with (?<basic>a basic land type)|" +
            @"with (?<stat>power|toughness|mana value) (?<number>\d+|X)(?<limit> or less| or greater|)|" +
            @"with (?<stat>power|toughness|mana value) (?<limit>less|greater) than(?<orequal> or equal to)? (?<than>(?!X from )[^,]+)|" +
            @"with (?<counter>(?:an? |one or more |(?<nocounter>no ))?(?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters?) on (?:it|them)|with (?<keyword>(?!(?:power|toughness|mana value) |[a-z ]*? (?:from|in) )[a-z ]+)|without (?<without>[a-z ]+)|" +
            @"that(?:'s| is| are) (?<colors>(?:white|blue|black|red|green|colorless|multicolored)(?:(?:, or |, | or )(?:white|blue|black|red|green|colorless|multicolored))*)|" +
            @"that (?<did>was dealt damage|were dealt damage|entered(?: the battlefield)?(?: under your control)?|attacked) this turn|named (?<name>~(?:'s [A-Z][A-Za-z ]*)?|[A-Z][^ ,]*(?: (?!in |from |you |with |that )[^ ,]+)*)|" +
            @"(?:in|from) (?<zone>(?<theirs>that player's|defending player's|their) graveyard|your graveyard|a graveyard|graveyards|all graveyards|each graveyard|your hand|an opponent's graveyard|a single graveyard|your opponents' graveyards))$", Options);

        private static string Capitalize(string word) => word.Substring(0, 1).ToUpperInvariant() + word.Substring(1).ToLowerInvariant();

        /// <summary>"creatures" to "Creature", "Elves" to "Elf". Null for words that are not types.</summary>
        private static string ParseType(string word)
        {
            switch (word.ToLowerInvariant())
            {
                case "creature": case "creatures": return "Creature";
                case "artifact": case "artifacts": return "Artifact";
                case "enchantment": case "enchantments": return "Enchantment";
                case "land": case "lands": return "Land";
                case "planeswalker": case "planeswalkers": return "Planeswalker";
                case "battle": case "battles": return "Battle";
                case "instant": case "instants": return "Instant";
                case "sorcery": case "sorceries": return "Sorcery";
                case "basic": return "Basic";
                case "snow": return "Snow";
                case "legendary": return "Legendary";
                case "time-lord": case "time-lords": return Subtypes.TimeLord;
            }
            return Subtypes.Find(word);
        }

        private static ManaType? ParseColor(string word)
        {
            var index = Array.IndexOf(new[] { "white", "blue", "black", "red", "green" }, word.ToLowerInvariant());
            return index < 0 ? (ManaType?)null : (ManaType)index;
        }

        /// <summary>Parses phrases such as "other nontoken Elf creatures you control with power 2 or less".</summary>
        private Noun ParseNoun(string text)
        {
            var noun = new Noun { Filter = new CardFilter(text.Trim()) };
            var filter = noun.Filter;
            var conditions = new List<Func<CardInstance, EffectContext, bool>>();
            text = text.Trim();

            // From the end to the beginning, until only words such as "nontoken creature" are left.
            while (!OnlyCreatureHas.IsMatch(text))
            {
                if (AddMoreQualifiers(ref text, noun, conditions)) continue;
                var match = Qualifier.Match(text);
                if (!match.Success) break;
                if (!AddQualifier(match, noun, conditions)) return null;
                text = match.Groups["rest"].Value;
            }
            if (!(FindKinds(text) is List<string> kinds ? AddKinds(kinds, noun) : AddWords(text, noun, conditions))) return null;
            if (noun.OfColors != null)
            {
                if (filter.Colors.Count > 0) return null;
                filter.Colors = noun.OfColors;
            }
            if (conditions.Count > 0) filter.Where = (card, context) => conditions.All(c => c(card, context));
            if (noun.IsSpell) noun.Zone = ZoneType.Stack;
            // "Cards" are never on the battlefield, so without a zone the phrase only makes sense to the caller.
            return noun;
        }

        /// <summary>
        /// "Artifact, enchantment, or creature with flying": only creatures have power, toughness and such keywords, so these words say nothing
        /// about the others.
        /// </summary>
        private static readonly Regex OnlyCreatureHas = new Regex(@"^(?<others>(?:(?:artifact|battle|enchantment|land|planeswalker)s?(?:,? (?:and/or|and|or)|,) )+)" +
            @"(?<creature>(?:[a-z-]+ )*creatures? with(?:out)? (?!mana value |counters?\b|(?:an?|one|two|three|no) ).+)$", Options);

        private static readonly Regex Separator = new Regex(",? (?:and/or|and|or) |, ", Options);
        private static readonly Regex SharedNoun = new Regex("^(?:cards?|spells?)$", Options);

        /// <summary>
        /// The parts of "creature or basic land card", "legendary spells and artifact spells" and "Knight, Aura, or legendary artifact card", in which
        /// each has words of its own. Null when the words belong to all of them, as in "nontoken artifact or creature" and "Elf or Warrior creature".
        /// </summary>
        private static List<string> FindKinds(string text)
        {
            var creature = OnlyCreatureHas.Match(text);
            if (creature.Success) return Separator.Split(creature.Groups["others"].Value.TrimEnd()  + " ").Where(p => p.Trim().Length > 0).Append(creature.Groups["creature"].Value).ToList();

            // "An Island card and another card" are two things, and no kind of card.
            if (Regex.IsMatch(text, " and another ", Options)) return null;
            var parts = Separator.Split(text).Select(p => p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).ToList();
            if (parts.Count < 2 || parts.Any(p => p.Length == 0)) return null;
            var last = parts[parts.Count - 1];
            var shared = SharedNoun.IsMatch(last[last.Length - 1]) ? last[last.Length - 1] : null;
            // "White spells and black spells" only have different colors.
            var areRepeated = shared != null && parts.Take(parts.Count - 1).Any(p => p.Length > 1 && SharedNoun.IsMatch(p[p.Length - 1])) && !parts.All(p => p.Length == 2 && ParseColor(p[0]) != null);
            var haveOwnWords = Enumerable.Range(1, parts.Count - 1).Any(i => parts[i].Any(w => !IsThing(w)) && parts.Take(i).All(p => p.Any(IsThing)));
            // A Gate is never basic, and a Saga is not a kind of creature.
            var types = parts.Select(p => p.Select(ParseType).Where(t => t != null).ToList()).ToList();
            var isOnlyFirstBasic = types[0].Contains("Basic") && types.Skip(1).Any(p => p.Any(t => t != "Land" && !Subtypes.BasicLandTypes.Contains(t)));
            var isOnlyLastCreature = types[types.Count - 1].Count > 1 && types[types.Count - 1].Last() == "Creature" && types.Take(types.Count - 1).Any(p => p.Any(t => Subtypes.FindCardType(t) != t && Subtypes.FindCardType(t) != "Creature"));
            // "Enchanted creature or enchantment creature": what is said twice has words of its own each time.
            var isSameTwice = parts.Select(p => ParseType(p[p.Length - 1])).Where(t => t != null).GroupBy(t => t).Any(g => g.Count() > 1);
            if (!areRepeated && !haveOwnWords && !isOnlyFirstBasic && !isOnlyLastCreature && !isSameTwice) return null;
            return parts.Select(p => string.Join(" ", p) + (shared == null || SharedNoun.IsMatch(p[p.Length - 1]) ? "" : " " + shared)).ToList();
        }

        /// <summary>Whether a word names something, and does not only describe it.</summary>
        private static bool IsThing(string word) => Regex.IsMatch(word, "^(?:cards?|spells?|permanents?|tokens?|commanders?|outlaws?)$", Options) || (ParseType(word) is string type && type != "Basic" && type != "Snow" && type != "Legendary");

        private bool AddKinds(List<string> kinds, Noun noun)
        {
            if (Regex.Match(kinds[0], "^(?:another|other) ", Options) is var other && other.Success)
            {
                noun.Filter.ExcludesSource = true;
                kinds[0] = kinds[0].Substring(other.Length);
            }
            var nouns = kinds.Select(ParseNoun).ToList();
            if (nouns.Any(n => n == null || n.HasZone || n.IsCard != nouns[0].IsCard || n.IsSpell != nouns[0].IsSpell)) return false;
            if (nouns.SingleOrDefault(n => n.HasOpenLimit) is Noun open) (noun.HasOpenLimit, noun.IsLimitKnownEarly, noun.LimitIsX) = (true, open.IsLimitKnownEarly, open.LimitIsX);
            (noun.IsCard, noun.IsSpell) = (nouns[0].IsCard, nouns[0].IsSpell);
            noun.Filter.Kinds = nouns.Select(n => n.Filter).ToList();
            return true;
        }

        private bool AddQualifier(Match match, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var filter = noun.Filter;
            if (match.Groups["you"].Success) filter.Side = Side.You;
            else if (match.Groups["own"].Success) conditions.Add((card, context) => card.OwnerId == context.ControllerId);
            else if (match.Groups["above"].Success) conditions.Add((card, _) => card.Power > card.Effective.BasePower);
            else if (match.Groups["basic"].Success) conditions.Add((card, _) => BasicLandTypes.Any(card.Effective.HasType));
            else if (match.Groups["notyou"].Success) filter.Side = Side.Opponent;
            else if (match.Groups["cursed"].Success)
            {
                var isAttacking = match.Groups["cursed"].Value.StartsWith("attacking", StringComparison.OrdinalIgnoreCase);
                conditions.Add((card, context) => IsEnchanted(context, isAttacking ? context.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == card.InstanceId)?.Target.PlayerId : card.ControllerId));
            }
            else if (match.Groups["player"].Success)
            {
                var players = _scope.ThatPlayer;
                if (players == null) return false;
                noun.OfTarget = players.TargetIndex;
                // While targets are still chosen, TargetSpec.FitsAfter decides which ones go together.
                conditions.Add((card, context) => (players.TargetIndex is int index && context.Item == null && context.Targets.Count <= index) || players.Find(context).Any(p => p.PlayerId == card.ControllerId));
            }
            else if (match.Groups["other"].Success) filter.ExcludesSource = true;
            else if (match.Groups["giver"].Success)
            {
                var giver = match.Groups["giver"].Value;
                conditions.Add((card, context) => card != FindGiver(giver, context));
            }
            else if (match.Groups["chosencolor"].Success)
            {
                if (!_choosesColor) return false;
                conditions.Add((card, context) => ManaCost.TryParseColor(context.ChosenType, out var color) && card.Effective.Colors.Contains(color));
            }
            else if (match.Groups["chosen"].Success || match.Groups["notchosen"].Success)
            {
                var type = (match.Groups["chosen"].Success ? match.Groups["chosen"] : match.Groups["notchosen"]).Value.ToLowerInvariant();
                if (filter.IsOfChosenType != null || !FindChosenType(type)) return false;
                filter.IsOfChosenType = match.Groups["chosen"].Success;
            }
            else if (match.Groups["stat"].Success)
            {
                if (match.Groups["than"].Success || match.Groups["number"].Value == "X") return AddLimit(match, noun, conditions);
                var number = int.Parse(match.Groups["number"].Value);
                var isMaximum = match.Groups["limit"].Value != " or greater";
                var isMinimum = match.Groups["limit"].Value != " or less";
                switch (match.Groups["stat"].Value.ToLowerInvariant())
                {
                    case "power":
                        if (isMaximum) filter.MaxPower = number;
                        if (isMinimum) filter.MinPower = number;
                        break;
                    case "toughness":
                        if (isMaximum) filter.MaxToughness = number;
                        if (isMinimum) conditions.Add((card, _) => card.Toughness >= number);
                        break;
                    default:
                        if (isMaximum) filter.MaxManaValue = number;
                        if (isMinimum) filter.MinManaValue = number;
                        break;
                }
            }
            else if (match.Groups["counter"].Success)
            {
                var type = match.Groups["type"].Value;
                var isNone = match.Groups["nocounter"].Success;
                conditions.Add((card, _) => (type.Length == 0 ? card.Counters.Values.Any(n => n > 0) : card.GetCounters(type) > 0) != isNone);
            }
            else if (match.Groups["colors"].Success)
            {
                var wanted = Regex.Split(match.Groups["colors"].Value, ", or |, | or ", Options);
                var colors = wanted.Select(ParseColor).Where(c => c != null).Select(c => c.Value).ToList();
                var (colorless, several) = (wanted.Contains("colorless"), wanted.Contains("multicolored"));
                if (colors.Count == wanted.Length && filter.Colors.Count == 0) noun.OfColors = colors;
                else conditions.Add((card, _) => card.Effective.Colors.Any(colors.Contains) || (colorless && card.Effective.Colors.Count == 0) || (several && card.Effective.Colors.Count > 1));
            }
            else if (match.Groups["did"].Success)
            {
                var did = match.Groups["did"].Value.ToLowerInvariant();
                var type = did.StartsWith("entered", StringComparison.Ordinal) ? TriggerType.EntersBattlefield : did == "attacked" ? TriggerType.Attacks : TriggerType.IsDealtDamage;
                conditions.Add((card, context) => context.State.History.Any(e => e.Type == type && e.Card == card && e.Snapshot.ZoneChangeCount == card.ZoneChangeCount));
            }
            else if (match.Groups["name"].Success)
            {
                var name = match.Groups["name"].Value;
                // "Volo's Journal" of Volo, Itinerant Scholar.
                name = name == "~" ? _name : name.StartsWith("~", StringComparison.Ordinal) ? _nameInTokens + name.Substring(1) : name;
                if (name.Length == 0) return false;
                conditions.Add((card, _) => card.IsNamed(name));
            }
            else if (match.Groups["keyword"].Success || match.Groups["without"].Success)
            {
                var keywords = Keyword.Is(match.Groups["keyword"].Value, AlternateFace.Mutate) ? new[] { AlternateFace.Mutate } : ParseKeywords(match.Groups["keyword"].Success ? match.Groups["keyword"].Value : match.Groups["without"].Value);
                if (keywords == null || keywords.Length != 1) return false;
                if (match.Groups["keyword"].Success) filter.WithKeyword = keywords[0];
                else filter.WithoutKeyword = keywords[0];
            }
            else if (match.Groups["zone"].Success)
            {
                var zone = match.Groups["zone"].Value.ToLowerInvariant();
                noun.HasZone = true;
                if (match.Groups["theirs"].Success)
                {
                    var players = _scope.ThatPlayer;
                    if (players == null) return false;
                    conditions.Add((card, context) => players.Find(context).Any(p => p.PlayerId == card.OwnerId));
                }
                noun.Zone = zone.Contains("hand") ? ZoneType.Hand : ZoneType.Graveyard;
                if (zone.Contains("your ") && !zone.Contains("opponents")) filter.Side = Side.You;
                else if (zone.Contains("opponent")) filter.Side = Side.Opponent;
            }
            return true;
        }

        /// <summary>"With mana value X or less" and "with power less than or equal to ~'s power".</summary>
        private bool AddLimit(Match match, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            Amount limit;
            if (match.Groups["than"].Success && match.Groups["than"].Value != "X")
            {
                limit = Regex.IsMatch(match.Groups["than"].Value, "^(?:~'s|the|your|that (?:creature|land|permanent|artifact|card|token)'s) ", Options) || IsAboutEvent(match.Groups["than"].Value) ? ParseExpression(match.Groups["than"].Value) : null;
                // What the limit is about has to be the same for every card, wherever the phrase is used.
                noun.HasOpenLimit = true;
                noun.IsLimitKnownEarly = Regex.IsMatch(match.Groups["than"].Value, "^(?:~'s |the number of |your |the amount of life you lost this turn$)", Options) && !match.Groups["than"].Value.Contains("this way") || IsAboutEvent(match.Groups["than"].Value) ||
                    (_scope.IsAfterDoing && match.Groups["than"].Value.Equals("the amassed Army's power", StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                noun.LimitIsX = _scope.X == null;
                _scope.UsesX = true;
                limit = _scope.X ?? Amount.X;
                noun.HasOpenLimit = noun.IsLimitKnownEarly = true;
            }
            if (limit == null) return false;
            var isAnnounced = noun.LimitIsX;
            var stat = match.Groups["stat"].Value.ToLowerInvariant();
            var how = match.Groups["limit"].Value.Trim();
            var allowsEqual = !match.Groups["than"].Success || match.Groups["orequal"].Success;
            var (allowsLess, allowsMore) = (how == "or less" || how == "less", how == "or greater" || how == "greater");
            conditions.Add((card, context) =>
            {
                if (isAnnounced && context.IsXOpen) return true; // Some X will fit.
                var value = stat == "power" ? card.Power : stat == "toughness" ? card.Toughness : card.ManaValue;
                var difference = value.CompareTo(limit.Evaluate(context));
                return difference == 0 ? allowsEqual : difference < 0 ? allowsLess : allowsMore;
            });
            return true;
        }

        /// <summary>
        /// Whether something chooses the creature type that a phrase refers to. The text may also be about a color or
        /// a card type that was chosen, which the engine does not know.
        /// </summary>
        private bool FindChosenType(string phrase)
        {
            if (phrase != "the creature type of your choice") return _scope.ChoosesType || (phrase != "that type" && ChoosesType);
            if (!_scope.CanAsk || _scope.ChoosesType) return false;
            _scope.Before.Add(new ChooseCreatureType());
            return _scope.ChoosesType = true;
        }

        /// <summary>"A black or artifact creature", "a red or artifact source": one of both is enough.</summary>
        private static readonly Regex ColorOrType = new Regex(@"\b(?<color>white|blue|black|red|green) or (?<type>artifact|enchantment|legendary|snow)(?= )", Options);

        private static bool AddWords(string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var filter = noun.Filter;
            // One entry for each part of "artifact, noncreature enchantment or land".
            var alternatives = new List<(List<string> Types, List<string> NoneOf)> { (new List<string>(), new List<string>()) };
            var allOf = new List<string>();
            var lastWord = "";
            var colors = new List<ManaType>();
            var notColors = new List<ManaType>();
            var hasNoun = false;
            var isOnlyForSpells = false;

            // Here "legendary" is one of two kinds, and in "legendary creature" something that has to be true as well.
            text = Regex.Replace(text, "\\blegendary (?=and/or |or )", "either-legendary ", Options);
            var colorOrType = ColorOrType.Match(text);
            if (colorOrType.Success)
            {
                var (oneColor, orType) = (ParseColor(colorOrType.Groups["color"].Value).Value, Capitalize(colorOrType.Groups["type"].Value));
                conditions.Add((card, _) => card.Effective.Colors.Contains(oneColor) || card.Effective.HasType(orType));
                text = text.Remove(colorOrType.Index, colorOrType.Length);
            }
            foreach (var word in Regex.Replace(text.Replace("Time Lord", "Time-Lord"), "\\b(enchanted|equipped) or (?:enchanted|equipped)\\b", "enchanted-or-equipped", Options).Replace(",", " ,").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                lastWord = word.ToLowerInvariant();
                switch (lastWord)
                {
                    case ",":
                    case "or":
                    case "and":
                    case "and/or":
                        // "Nonland, nontoken permanent" is a list of adjectives, but "noncreature or Dragon" are two kinds.
                        var part = alternatives[alternatives.Count - 1];
                        if (part.Types.Count > 0 || (part.NoneOf.Count > 0 && word != ",")) alternatives.Add((new List<string>(), new List<string>()));
                        continue;
                    case "other":
                    case "another":
                        // "An Island card and another card" are two things, not one.
                        if (hasNoun) return false;
                        filter.ExcludesSource = true;
                        continue;
                    case "tapped": filter.IsTapped = true; continue;
                    case "untapped": filter.IsTapped = false; continue;
                    case "attacking": filter.IsAttacking = true; continue;
                    case "blocking": filter.IsBlocking = true; continue;
                    case "face-down": filter.IsFaceDown = true; continue;
                    case "face-up": filter.IsFaceDown = false; continue;
                    case "nontoken": filter.IsToken = false; continue;
                    case "token":
                    case "tokens": filter.IsToken = true; hasNoun = true; continue;
                    case "permanent":
                    case "permanents": filter.IsPermanentCard = true; hasNoun = true; continue;
                    case "card":
                    case "cards": noun.IsCard = true; hasNoun = true; continue;
                    case "commander":
                    case "commanders":
                        conditions.Add((card, _) => card.IsCommander);
                        hasNoun = true;
                        continue;
                    case "spell":
                    case "spells": noun.IsSpell = true; hasNoun = true; continue;
                    case "kicked":
                        isOnlyForSpells = true;
                        conditions.Add((card, _) => Condition.IsKicked(card.OptionAsSpell));
                        continue;
                    case "colorless": conditions.Add((card, _) => card.Effective.Colors.Count == 0); continue;
                    case "multicolored": conditions.Add((card, _) => card.Effective.Colors.Count > 1); continue;
                    case "monocolored": conditions.Add((card, _) => card.Effective.Colors.Count == 1); continue;
                    case "historic":
                        conditions.Add((card, _) => new[] { "Legendary", "Artifact", "Saga" }.Any(card.Effective.HasType));
                        continue;
                    case "enchanted-or-equipped": conditions.Add((card, _) => card.FindAttachments().Any()); continue;
                    case "modified":
                    case "enchanted":
                    case "equipped":
                    case "goaded":
                        var state = IsState(lastWord);
                        conditions.Add((card, _) => state(card));
                        continue;
                    case "suspected": conditions.Add((card, _) => card.IsSuspected); continue;
                    case "non-outlaw":
                        conditions.Add((card, _) => !new[] { "Assassin", "Mercenary", "Pirate", "Rogue", "Warlock" }.Any(card.Effective.HasType));
                        continue;
                    case "outlaw":
                    case "outlaws":
                        conditions.Add((card, _) => new[] { "Assassin", "Mercenary", "Pirate", "Rogue", "Warlock" }.Any(card.Effective.HasType));
                        hasNoun = true;
                        continue;
                    case "either-legendary": alternatives[alternatives.Count - 1].Types.Add("Legendary"); continue;
                    case "basic":
                    case "snow":
                    case "legendary": allOf.Add(Capitalize(word)); continue;
                }
                if (ParseColor(word) is ManaType color)
                {
                    colors.Add(color);
                }
                else if (word.StartsWith("non", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = word.Substring(3).TrimStart('-');
                    if (ParseColor(rest) is ManaType not) notColors.Add(not);
                    else if (ParseType(rest) is string type) alternatives[alternatives.Count - 1].NoneOf.Add(type);
                    else return false;
                }
                else if (ParseType(word) is string type)
                {
                    alternatives[alternatives.Count - 1].Types.Add(type);
                    hasNoun = true;
                }
                else
                {
                    return false;
                }
            }

            alternatives.RemoveAll(a => a.Types.Count == 0 && a.NoneOf.Count == 0);
            if (!hasNoun || (isOnlyForSpells && !noun.IsSpell)) return false;
            // "Target spell or nonland permanent" is in two zones at once.
            if (noun.IsSpell && !lastWord.StartsWith("spell", StringComparison.Ordinal)) return false;
            if (noun.IsCard && !lastWord.StartsWith("card", StringComparison.Ordinal)) return false;
            if (alternatives.Count == 1)
            {
                allOf.AddRange(alternatives[0].Types);
                filter.NoneOf = alternatives[0].NoneOf;
            }
            else if (alternatives.Count > 1)
            {
                // "Elf or Warrior creature": what only the last one has belongs to all of them.
                var last = alternatives[alternatives.Count - 1];
                var others = alternatives.Take(alternatives.Count - 1).ToList();
                if (last.Types.Count > 2) return false;
                if (others.Any(a => a.Types.Count > 1))
                {
                    // "Artifact creature or Vehicle": each kind has all of its own words, as long as the last one is a single word.
                    if (last.Types.Count != 1 || alternatives.Any(a => a.NoneOf.Count > 0 || a.Types.Count == 0)) return false;
                    conditions.Add((card, _) => alternatives.Any(a => a.Types.All(card.Effective.HasType)));
                    (filter.AllOf, filter.Colors, filter.NotColors) = (allOf, colors, notColors);
                    return true;
                }
                if (last.Types.Count == 2) allOf.Add(last.Types[1]);
                if (alternatives.All(a => a.NoneOf.Count == 0))
                {
                    filter.AnyOf = alternatives.Select(a => a.Types[0]).ToArray();
                }
                else
                {
                    // In "nonblack artifact or creature" it is not clear what the first word belongs to.
                    if (others.Any(a => a.Types.Count > 0 && a.NoneOf.Count > 0) && last.NoneOf.Count == 0) return false;
                    conditions.Add((card, _) => alternatives.Any(a => a.Types.Take(1).All(card.Effective.HasType) && !a.NoneOf.Any(card.Effective.HasType)));
                }
            }
            filter.AllOf = allOf;
            filter.Colors = colors;
            filter.NotColors = notColors;
            return true;
        }

        /// <summary>A noun for permanents on the battlefield.</summary>
        private CardFilter ParsePermanents(string text)
        {
            var noun = ParseNoun(text);
            return noun == null || noun.IsCard || noun.IsSpell || noun.HasZone ? null : noun.Filter;
        }

        private static readonly Regex TargetText = new Regex(@"^(?<upto>up to )?(?:(?<count>one or two|one, two, or three|one|two|three|four|five|six|seven|eight|nine|ten|X|any number of|that many) )?(?<other>another |other )?target (?<noun>.+)$", Options);

        /// <summary>
        /// "Whenever an enchantment you control enters, create a Cat token. If that enchantment ..." is not about the token. Null when it could
        /// also mean a target.
        /// </summary>
        private CardSet FindEventCard(string type) =>
            _scope.EventTypes.Contains(Capitalize(type)) && !_scope.Targets.Any(t => t.Text.IndexOf(type, StringComparison.OrdinalIgnoreCase) >= 0) ? _scope.EventCard : null;

        /// <summary>
        /// The cards a phrase stands for. "Target" phrases add a target, and "a land you control" adds a choice
        /// before the effect.
        /// </summary>
        private CardSet ParseCards(string text) => ReadLast(NewSetCards, text.Trim()) ?? ParseKnownCards(text.Trim()) ?? ReadFrom(LastMiddleCards, text.Trim()) ?? ReadFrom(UnusualCards, text.Trim()) ?? ReadFrom(AbilityWordCards, text.Trim()) ?? ReadFrom(BandCards, text.Trim()) ?? ReadFrom(AssimilationCards, text.Trim());

        private static readonly Regex BuriedCard = new Regex("^(?:it|that card) from (?:your|their|that player's|its owner's|a) graveyard$", Options);

        /// <summary>"That card from your graveyard" is nothing when it is somewhere else, such as a discarded card that went into exile or on top of a library.</summary>
        private static CardSet InGraveyard(CardSet cards) => new CardSet(cards.Text + " in a graveyard", c => cards.Find(c).Where(o => o.Zone == ZoneType.Graveyard), cards.Recall);

        private CardSet ParseKnownCards(string text)
        {
            var lower = text.ToLowerInvariant();
            if (ParseMoreCards(text) is CardSet more) return more;
            if (text == "~") return _scope.It = _scope.This;
            if (lower == "it" || lower == "them" || lower == "they") return _scope.It;
            if (lower == "that spell") return _scope.It = ThatSpell;
            if (BuriedCard.IsMatch(lower)) return (lower.StartsWith("it ", StringComparison.Ordinal) ? _scope.It : _scope.It = _scope.That) is CardSet buried ? InGraveyard(buried) : null;
            if (Regex.IsMatch(lower, "^the chosen (?:cards?|creatures?|permanents?)$")) return _scope.Chosen == null ? null : _scope.Mention(_scope.Chosen);
            if ((lower == "that land" || lower == "that enchantment") && FindEventCard(lower.Substring(5)) is CardSet ofEvent) return _scope.It = ofEvent;
            if (_scope.Original != null && Regex.IsMatch(lower, "^that (?:creature|permanent|card|land|artifact|enchantment|planeswalker)$")) return _scope.It = _scope.Original;
            if (Regex.IsMatch(lower, @"^(?:that (?:creature|permanent|card|land|artifact|enchantment|token|planeswalker|spell)|those (?:creatures|permanents|cards|lands|tokens))$")) return _scope.It = (lower.StartsWith("those", StringComparison.Ordinal) ? _scope.Those : null) ?? _scope.That;
            if (AttachedOne.IsMatch(text)) return _scope.Mention(CardSet.Attached);

            // Only abilities of permanents keep track of what they have exiled.
            if (Regex.IsMatch(lower, "^the exiled cards?$")) return _isSpell ? null : _scope.Mention(CardSet.ExiledWithSource);

            var target = TargetText.Match(text);
            if (target.Success) return AddCardTargets(target);

            var all = Regex.Match(text, @"^(?:all|each) (?<noun>.+)$", Options);
            if (all.Success)
            {
                var noun = ParseNoun(all.Groups["noun"].Value);
                if (noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone)) return null;
                // "Create a token ... Then exile all other tokens": other than the new one. A spell is not on the battlefield, so there it is
                // always other than what the text has just told about.
                var except = !noun.Filter.ExcludesSource || (!_isSpell && noun.Filter.IsToken != true) ? null
                    : _scope.ThoseTokens != null ? CardSet.Selected : _isSpell && noun.Zone == ZoneType.Battlefield ? _scope.That ?? _scope.It : null;
                if (except != null)
                {
                    noun.Filter.ExcludesSource = false;
                    return _scope.Mention(new CardSet($"all {noun.Filter.Text} than {except.Text}", c => noun.Filter.FindIn(noun.Zone, c).Except(except.Recall(c))));
                }
                return _scope.Mention(CardSet.All(noun.Filter, noun.Zone));
            }

            if (Regex.IsMatch(lower, "^the sacrificed (?:creature|permanent|artifact|land|enchantment)$")) return _scope.Sacrificed;

            var several = Regex.Match(text, $@"^(?:(?<any>any number of)|up to (?<count>{Number})) (?<noun>.+)$", Options);
            if (several.Success)
            {
                var noun = ParseNoun(several.Groups["noun"].Value);
                if (noun == null || noun.IsSpell || noun.Filter.Side != Side.You || (noun.IsCard && !noun.HasZone)) return null;
                var count = several.Groups["any"].Success ? int.MaxValue : ParseNumber(several.Groups["count"].Value);
                if (count == null) return null;
                _scope.Before.Add(new ChooseCards(PlayerSet.You, noun.Filter, noun.Zone, count) { IsUpTo = true });
                return _scope.Mention(CardSet.Selected);
            }

            var chosen = Regex.Match(text, $@"^(?<count>{Number}|another) (?<noun>.+)$", Options);
            if (chosen.Success)
            {
                var other = chosen.Groups["count"].Value.Equals("another", StringComparison.OrdinalIgnoreCase);
                var noun = ParseNoun((other ? "another " : "") + chosen.Groups["noun"].Value);
                // Only one's own cards can be picked without targeting.
                if (noun == null || noun.IsSpell || noun.Filter.Side != Side.You || (noun.IsCard && !noun.HasZone)) return null;
                var count = other ? 1 : ParseNumber(chosen.Groups["count"].Value);
                if (count == null) return null;
                if (other && _isSpell && _scope.MovedByYou is Func<EffectContext, IEnumerable<CardSnapshot>> moved)
                {
                    var before = noun.Filter.Where;
                    noun.Filter.Where = (card, c) => before?.Invoke(card, c) != false && moved(c).All(m => m.CardId != card.InstanceId);
                }
                _scope.Before.Add(new ChooseCards(PlayerSet.You, noun.Filter, noun.Zone, count));
                return _scope.Mention(CardSet.Selected);
            }
            return _isSeldom || GiverByName.IsMatch(text) ? ParseSeldomCards(text) : null;
        }

        /// <summary>
        /// For "any number of target creatures" and "X target creatures". There is no such number in the rules, but nobody chooses
        /// more than this one by one: it is enough for a whole graveyard or for the tokens of a large board.
        /// </summary>
        private const int MaximumTargets = 200;

        /// <summary>Whether "another" can be said of the second with the first in mind: of a creature after a Dinosaur, but not after an Equipment.</summary>
        private static bool MayMeanTheSame(CardFilter first, CardFilter second)
        {
            var (one, other) = (first.Types.Select(Subtypes.FindCardType).ToList(), second.Types.Select(Subtypes.FindCardType).ToList());
            return one.Count == 0 || other.Count == 0 || one.Intersect(other).Any();
        }

        private CardSet AddCardTargets(Match target)
        {
            var total = Regex.Match(target.Groups["noun"].Value, @"^(?<what>.+?) with total (?<stat>power|mana value) (?<n>X|\d+) or less(?<rest>.*)$", Options);
            if (total.Success && !target.Groups["count"].Success) return null;
            var noun = ParseNoun(total.Success ? total.Groups["what"].Value + total.Groups["rest"].Value : target.Groups["noun"].Value);
            if (noun == null || (noun.IsCard && !noun.HasZone) || (noun.HasOpenLimit && !noun.IsLimitKnownEarly)) return null;
            if (noun.HasOpenLimit && !noun.LimitIsX) _scope.TargetsNeedX = true;
            // Targets are chosen before the spell or ability asks for a type.
            if (_scope.ChoosesType && noun.Filter.IsOfChosenType != null) return null;
            // "Target creature you control fights another target creature": other than the first target, so it may be this card itself.
            if (target.Groups["other"].Success)
            {
                var alike = _scope.Targets.Where(t => t.Cards != null && MayMeanTheSame(t.Cards, noun.Filter)).ToList();
                noun.Filter.ExcludesSource = alike.Count == 0 || alike.Any(t => t.Cards.ExcludesSource);
            }

            var number = target.Groups["count"].Value;
            var isX = number == "X";
            if (isX) _scope.UsesX = true;
            if (isX && _scope.X != null) _scope.TargetsNeedX = true;
            // "Up to that many target creatures": how many that is has to be known when the targets are chosen.
            var isThatMany = number.Equals("that many", StringComparison.OrdinalIgnoreCase);
            var thatMany = !isThatMany ? null : _scope.IsAfterDoing ? Amount.ThatMany : _scope.ThatMuch?.Text == Amount.FromTrigger.Text ? _scope.ThatMuch : null;
            if (isThatMany && (thatMany == null || !target.Groups["upto"].Success)) return null;
            var isAnyNumber = number.Equals("any number of", StringComparison.OrdinalIgnoreCase);
            var isSome = number.StartsWith("one or", StringComparison.OrdinalIgnoreCase) || number.StartsWith("one,", StringComparison.OrdinalIgnoreCase);
            var count = isX || isAnyNumber || isThatMany ? MaximumTargets : isSome ? number.EndsWith("two", StringComparison.OrdinalIgnoreCase) ? 2 : 3 : target.Groups["count"].Success ? ParseWord(number.ToLowerInvariant()) : 1;
            var first = _scope.Targets.Count;
            if (total.Success && total.Groups["n"].Value == "X" && _scope.X != null) _scope.TargetsNeedX = true;
            var limit = !total.Success ? null : new TargetTotal(first, ParseNumber(total.Groups["n"].Value), total.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase));
            for (var i = 0; i < count; i++)
            {
                _scope.Targets.Add(new TargetSpec("target " + target.Groups["noun"].Value, noun.Filter, noun.Zone)
                {
                    IsOptional = target.Groups["upto"].Success || isX || isAnyNumber || (isSome && i > 0),
                    NeedsX = isX || isThatMany ? i + 1 : 0,
                    Number = isX ? _scope.X : thatMany,
                    DependsOnX = noun.LimitIsX || target.Groups["noun"].Value.Contains("mana value X plus ") || (total.Success && total.Groups["n"].Value == "X"),
                    Total = limit,
                    CanStop = target.Groups["upto"].Success || isAnyNumber || (isSome && i > 0),
                    IsDistinct = count > 1 || (target.Groups["other"].Success && first > 0),
                    DistinctFrom = count > 1 && !target.Groups["other"].Success ? first : 0,
                    FitsAfter = noun.OfTarget is int whose && whose < first ? BelongsTo(whose) : null
                });
            }
            // In "destroy target land an opponent controls. That player ...", that is its controller.
            _scope.ControlledTarget = count == 1 && noun.Filter.Side == Side.Opponent && noun.Zone == ZoneType.Battlefield ? CardSet.Target(first) : null;
            // "Exile target card from an opponent's graveyard. That player ..." is about the owner of the card.
            if (_isSeldom && _scope.ThatPlayer == null && count == 1 && noun.IsCard && noun.Zone == ZoneType.Graveyard && noun.Filter.Side == Side.Opponent) _scope.ThatPlayer = PlayerSet.OwnerOf(CardSet.Target(first));
            return _scope.Mention(count == 1 ? CardSet.Target(first) : TargetRange(first, count));
        }

        /// <summary>For "target permanents that player controls" and "target cards from their graveyard", where "that player" is an earlier target.</summary>
        private static Func<GameTarget, IReadOnlyList<GameTarget>, GameState, bool> BelongsTo(int index) => (target, before, state) =>
            target.CardId is int id && before.Count > index && before[index].PlayerId is int whose && (state.GetCard(id) is var card && card.Zone == ZoneType.Battlefield ? card.ControllerId : card.OwnerId) == whose;

        private static CardSet TargetRange(int first, int count) =>
            new CardSet("the targets", c => Enumerable.Range(first, count).SelectMany(i => CardSet.Target(i).Find(c)));

        // ---------------------------------------------------------------- Players

        private PlayerSet ParsePlayers(string text)
        {
            switch (text.Trim().ToLowerInvariant())
            {
                case "you": return PlayerSet.You;
                case "you and target opponent": return PlayerSet.You.And(AddPlayerTarget(TargetSpec.Opponent));
                case "you and that player": return _scope.ThatPlayer == null ? null : PlayerSet.You.And(_scope.ThatPlayer);
                case "each player": return PlayerSet.Everyone;
                case "each opponent": return PlayerSet.Opponents;
                // "Whenever a player casts ..., each other player ..." is about everybody but that player, whoever controls this.
                case "each other player": return _scope.ThatPlayer?.Text == PlayerSet.TriggerPlayer.Text ? OthersThan(_scope.ThatPlayer) : PlayerSet.Opponents;
                case "that player":
                case "they":
                case "the player":
                case "defending player":
                case "that opponent": return _scope.ThatPlayer ?? (_scope.ControlledTarget == null ? null : PlayerSet.ControllerOf(_scope.ControlledTarget));
                case "its controller" when _scope.ControllerOnStack != null: return _scope.ControllerOnStack;
                case "its controller": return _scope.It == null ? null : PlayerSet.ControllerOf(_scope.It);
                case "that creature's controller":
                case "that permanent's controller":
                case "that spell's controller":
                case "that land's controller": return _scope.That == null ? null : PlayerSet.ControllerOf(_scope.That);
                case "that source's controller" when _scope.Shield != null:
                case "the source's controller" when _scope.Shield != null: return PlayerSet.ControllerOfPreventedSource;
                case "its owner": return _scope.It == null ? null : PlayerSet.OwnerOf(_scope.It);
                case "target player": return AddPlayerTarget(TargetSpec.Player);
                case "target opponent": return AddPlayerTarget(TargetSpec.Opponent);
                case "enchanted player":
                case "enchanted opponent": return _scope.ThatPlayer = PlayerSet.Enchanted;
                default: return ParseMorePlayers(text.Trim());
            }
        }

        private static PlayerSet OthersThan(PlayerSet who) => new PlayerSet("each other player", c =>
        {
            var ids = who.Find(c).Select(o => o.PlayerId).ToList();
            return PlayerSet.Everyone.Find(c).Where(o => !ids.Contains(o.PlayerId)).ToList();
        });

        private PlayerSet AddPlayerTarget(TargetSpec spec)
        {
            _scope.Targets.Add(spec);
            return _scope.ThatPlayer = PlayerSet.Target(_scope.Targets.Count - 1);
        }

        // ---------------------------------------------------------------- Numbers

        private static int ParseWord(string text)
        {
            var words = new[] { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen" };
            if (text == "thirty" || text == "forty" || text == "fifty") return text == "thirty" ? 30 : text == "forty" ? 40 : 50;
            if (int.TryParse(text, out var number)) return number;
            if (text == "a" || text == "an") return 1;
            return text == "twenty" ? 20 : text == "twenty-five" ? 25 : text == "ninety-nine" ? 99 : Array.IndexOf(words, text);
        }

        private Amount ParseNumber(string text)
        {
            text = text.Trim();
            Amount amount;
            if (text == "X" || text == "twice X")
            {
                _scope.UsesX = true;
                amount = _scope.X ?? Amount.X;
                if (text != "X") amount = amount.Times(2);
            }
            else if (text.Equals("that many", StringComparison.OrdinalIgnoreCase) || text.Equals("that much", StringComparison.OrdinalIgnoreCase))
            {
                amount = OfEachPlayer(_scope.ThatMuch);
            }
            else
            {
                var number = ParseWord(text.ToLowerInvariant());
                if (number < 0) return null;
                amount = number;
            }
            if (amount == null || _scope.Factor == null) return amount;
            _scope.UsesFactor = true;
            return amount.Times(_scope.Factor);
        }

        /// <summary>What follows "equal to" and "where X is".</summary>
        private Amount ParseExpression(string text)
        {
            text = text.Trim();
            if (Regex.Match(text, "^half (?<what>.+?)(?:, rounded (?<how>up|down))?$", Options) is var half && half.Success)
            {
                // Without a word about it, the text leaves out something the player has to know.
                return half.Groups["how"].Success ? ParseExpression(half.Groups["what"].Value)?.Half(half.Groups["how"].Value == "up") : null;
            }
            if (ParseMoreExpression(text) is Amount more) return more;
            if (text.EndsWith(" this turn", StringComparison.OrdinalIgnoreCase) && ParseHistory(text) is Amount past) return past;
            var plus = Regex.Match(text, "^(?<rest>the number of .+) plus (?<number>one|two|three)$", Options);
            if (plus.Success) return ParseExpression(plus.Groups["rest"].Value)?.Plus(ParseWord(plus.Groups["number"].Value.ToLowerInvariant()));
            var match = Regex.Match(text, @"^(?<twice>twice )?the number of (?<noun>.+)$", Options);
            if (match.Success && !text.StartsWith("the number of colors in your commander", StringComparison.OrdinalIgnoreCase))
            {
                var count = ParseCount(match.Groups["noun"].Value);
                return count != null && match.Groups["twice"].Success ? count.Times(2) : count;
            }
            match = Regex.Match(text, @"^(?<number>\d+) plus (?<rest>.+)$", Options);
            if (match.Success) return ParseExpression(match.Groups["rest"].Value)?.Plus(int.Parse(match.Groups["number"].Value));
            match = Regex.Match(text, @"^(?<rest>.+) (?<how>plus|minus) (?<number>one|two|three|\d+)$", Options);
            if (match.Success) return ParseExpression(match.Groups["rest"].Value)?.Plus(ParseWord(match.Groups["number"].Value.ToLowerInvariant()) * (match.Groups["how"].Value == "plus" ? 1 : -1));
            match = Regex.Match(text, @"^the (?<how>greatest|highest|total) (?<stat>power|toughness|mana value) (?:among|of) (?<noun>.+)$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(Regex.Replace(match.Groups["noun"].Value, "^all ", "", Options));
                if (noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone)) return null;
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                var isTotal = match.Groups["how"].Value.Equals("total", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c =>
                {
                    var values = noun.Filter.FindIn(noun.Zone, c).Select(card => stat == "power" ? card.Power : stat == "toughness" ? card.Toughness : card.ManaValue).ToList();
                    return Math.Max(0, isTotal ? values.Sum() : values.DefaultIfEmpty(0).Max());
                });
            }
            match = Regex.Match(text, "^your devotion to (?<first>[a-z]+)(?: and (?:to )?(?<second>[a-z]+))?$", Options);
            if (match.Success)
            {
                var colors = new[] { "first", "second" }.Where(g => match.Groups[g].Success).Select(g => ParseColor(match.Groups[g].Value)).ToList();
                return colors.Contains(null) ? null : Amount.Devotion(colors.Select(c => c.Value).ToArray());
            }
            match = Regex.Match(text, @"^(?<what>its|~'s|that creature's|that card's|that permanent's|that spell's|that artifact's|that enchantment's|that land's|that token's|the (?:sacrificed|chosen) (?:creature|permanent|artifact)'s|the chosen card's) (?<stat>power|toughness|mana value)$", Options);
            if (match.Success)
            {
                var what = match.Groups["what"].Value.ToLowerInvariant();
                var cards = what.StartsWith("the sacrificed", StringComparison.Ordinal) ? _scope.Sacrificed : what.StartsWith("the chosen", StringComparison.Ordinal) ? _scope.Chosen : what == "~'s" ? _scope.This : what == "its" ? _scope.It : what == "that spell's" ? ThatSpell : _scope.That;
                if (cards == null) return null;
                if (_scope.HasPut && match.Groups["stat"].Value == "mana value" && (what == "its" || what == "that card's")) return Amount.ManaValueOfCardsPut;
                return match.Groups["stat"].Value == "power" ? Amount.PowerOf(cards)
                    : match.Groups["stat"].Value == "toughness" ? Amount.ToughnessOf(cards) : Amount.ManaValueOf(cards);
            }
            switch (text.ToLowerInvariant())
            {
                case "the life lost this way":
                case "the amount of life lost this way":
                case "the total life lost this way":
                case "the damage dealt this way": return Amount.ThatMany;
                case "the greatest number of cards a player discarded this way": return _scope.DiscardedBy == null ? null : Amount.GreatestOfPlayers;
                case "the number of colors in your commander's color identity":
                case "the number of colors in your commanders' color identity": return new Amount(text, c => c.Controller.CommanderColorIdentity.Count);
                case "your life total": return new Amount("your life total", c => c.Controller.Life);
                case "that damage":
                case "the damage dealt": return _scope.ThatMuch;
                default: return null;
            }
        }

        /// <summary>What follows "for each" and "the number of".</summary>
        private Amount ParseCount(string text)
        {
            if (Regex.IsMatch(text, "^times? (?:it|~|this spell) was kicked$", Options)) return TimesPaid(Keyword.Kicker);
            if (ParseVoteCount(text) is Amount votes) return votes;
            text = text.Trim();
            switch (text.ToLowerInvariant())
            {
                case "card in your hand":
                case "cards in your hand": return Amount.CardsInHand(PlayerSet.You);
                case "card in that player's hand":
                case "cards in that player's hand":
                case "cards in defending player's hand":
                case "cards in their hand": return _scope.ThatPlayer == null ? null : Amount.CardsInHand(_scope.ThatPlayer);
                case "opponent who can't":
                case "opponent who doesn't":
                case "opponent who didn't":
                case "opponent who does":
                    return ParsePlayersWho("each " + text) is PlayerSet some ? new Amount(text, c => some.Find(c).Count()) : null;
                case "opponent":
                case "opponents you have":
                case "opponent you have": return new Amount("your opponents", c => c.State.LivingPlayers.Count(p => p.PlayerId != c.ControllerId));
                case "creature in your party":
                case "creatures in your party": return new Amount("creatures in your party", c => CountParty(c.Controller));
                case "card in target opponent's hand":
                case "cards in target opponent's hand": return Amount.CardsInHand(AddPlayerTarget(TargetSpec.Opponent));
                case "card in target player's hand":
                case "cards in target player's hand": return Amount.CardsInHand(AddPlayerTarget(TargetSpec.Player));
                case "basic land type among lands you control":
                case "basic land types among lands you control":
                    return new Amount(text, c => BasicLandTypes.Count(type => c.Controller.Battlefield.Any(card => card.Effective.HasType("Land") && card.Effective.HasType(type))));
                case "card discarded this way":
                // Other cards may have been drawn since, so this is not always "that many".
                case "cards discarded this way": return _scope.DiscardedBy == null && _scope.DiscardedTogether != null ? _scope.DiscardedTogether : ParseThisWayAmount(text);
                case "life lost this way": return Amount.ThatMany;
                // What really was drawn: a draw can be replaced, and a library can be empty.
                case "card drawn this way": return new Amount(text, c => DrawnThisWay(c).Count());
                case "opponent who drew a card this way": return new Amount(text, c => DrawnThisWay(c).Where(e => e.PlayerId != c.ControllerId).Select(e => e.PlayerId).Distinct().Count());
                case "player": return new Amount("players", c => c.State.LivingPlayers.Count());
            }
            if (ParseMoreCount(text) is Amount more) return more;
            // "For each creature destroyed this way"
            if (Regex.IsMatch(text, "^(?:creature|permanent|artifact|enchantment|land|planeswalker)s? destroyed this way$", Options))
            {
                if (_scope.Destroyed == null) return null;
                _scope.Destroyed.SelectsCards = true;
                return new Amount(text, c => c.Selected.Count);
            }
            var shares = Regex.Match(text, "^(?<other>other .+) that shares (?:a|at least one) creature type with (?:it|that creature)$", Options);
            if (shares.Success)
            {
                var (others, it) = (ParseNoun(Regex.Replace(shares.Groups["other"].Value, "^other ", "", Options)), _scope.It);
                if (others == null || it == null || others.IsCard || others.IsSpell) return null;
                return new Amount(text, c =>
                {
                    var one = it.Recall(c).FirstOrDefault();
                    return one == null ? 0 : others.Filter.FindIn(ZoneType.Battlefield, c).Count(card => card != one && Subtypes.ShareCreatureType(c.Remember(one).Looks, card.Effective));
                });
            }
            var among = Regex.Match(text, "^(?<what>colors?|card types?) among (?<cards>.+)$", Options);
            if (among.Success)
            {
                var cards = ParseNoun(among.Groups["cards"].Value);
                if (cards == null || cards.IsSpell || (cards.IsCard && !cards.HasZone)) return null;
                var isColor = among.Groups["what"].Value.StartsWith("color", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c =>
                {
                    var found = cards.Filter.FindIn(cards.Zone, c).ToList();
                    return isColor ? found.SelectMany(card => card.Effective.Colors).Where(m => m != ManaType.C).Distinct().Count() : CardTypes.Count(type => found.Any(card => card.Effective.HasType(type)));
                });
            }
            var named = Regex.Match(text, "^(?<noun>.+?) with different names(?<more> you control)?$|^differently named (?<noun>.+)$", Options);
            if (named.Success)
            {
                var cards = ParseNoun(named.Groups["noun"].Value + named.Groups["more"].Value);
                if (cards == null || cards.IsSpell || (cards.IsCard && !cards.HasZone)) return null;
                return new Amount(text, c => CardNames.CountDifferent(cards.Filter.FindIn(cards.Zone, c)));
            }
            var counters = Regex.Match(text, @"^(?<type>[+-]1/[+-]1|[a-z]+) counters? on (?<what>~|it|the permanent named (?<name>.+))$", Options);
            if (counters.Success)
            {
                var cards = counters.Groups["name"].Success ? ParseGiver(counters.Groups["name"].Value) : counters.Groups["what"].Value == "~" ? _scope.This : _scope.It;
                return cards == null ? null : Amount.CountersOn(cards, counters.Groups["type"].Value);
            }
            if (ParseHistory(text) is Amount past) return past;
            var noun = ParseNoun(text);
            if (noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone)) return null;
            _scope.Those = CardSet.All(noun.Filter, noun.Zone);
            return Amount.CountOf(noun.Filter, noun.Zone);
        }

        // ---------------------------------------------------------------- Conditions

        /// <summary>What follows "if", "as long as" and "unless".</summary>
        private Condition ParseCondition(string text)
        {
            text = text.Trim();
            // The first half of "if it's a creature or if ...".
            if (text.EndsWith(" or", StringComparison.OrdinalIgnoreCase)) return null;
            if (TooFew.IsMatch(text)) return ParseTailCondition(text);
            if (ParseKnownCondition(text) is Condition known) return known;
            return ParseFamilyCondition(text);
        }

        private Condition ParseKnownCondition(string text)
        {
            if (ParseRareCondition(text) is Condition rare) return rare;
            switch (text.ToLowerInvariant())
            {
                case "it's your turn": return Condition.YourTurn;
                case "it's not your turn": return Condition.YourTurn.Not;
                case "~ was kicked": return Condition.WasKicked;
                case "it was kicked":
                case "he was kicked":
                case "she was kicked": return _isSpell || _scope.It?.Text == CardSet.Source.Text ? Condition.WasKicked : null;
                case "this spell was bargained":
                case "~ was bargained":
                case "it was bargained": return _isSpell || text.StartsWith("~") || _scope.It?.Text == CardSet.Source.Text ? Condition.CastWith("Bargain") : null;
                case "you have no cards in hand": return new Condition(text, c => c.Controller.Hand.Count == 0);
                case "you control your commander":
                case "you control a commander":
                    return new Condition(text, c => c.Controller.Battlefield.Any(card => card.IsCommander && (text.Contains("a commander") || card.OwnerId == c.ControllerId)));
            }

            var option = Regex.Match(text, "^(?:its|this creature's|~'s) (?<name>[a-z]+) cost was paid$", Options);
            if (option.Success && _behavior.CastingOptions.Any(o => Keyword.Is(o.Name, option.Groups["name"].Value))) return Condition.CastWith(Capitalize(option.Groups["name"].Value));
            if ((ParseHistoryCondition(text) ?? ParseConditionAboutIt(text) ?? ParseCountCondition(text)) is Condition special) return special;
            foreach (Match split in Regex.Matches(text, " and (?=(?:you|~|it|that|an opponent|there) )", Options))
            {
                var first = ParseCondition(text.Substring(0, split.Index));
                var second = first == null ? null : ParseCondition(text.Substring(split.Index + split.Length));
                if (second != null) return And(first, second);
            }
            var match = Regex.Match(text, @"^X is (?<n>\d+)(?<limit> or more| or greater| or less|)$", Options);
            if (match.Success)
            {
                if (_scope.X == null && !_hasX) return null;
                var x = _scope.X ?? Amount.X;
                var number = int.Parse(match.Groups["n"].Value);
                var limit = match.Groups["limit"].Value;
                return new Condition(text, c => limit == " or less" ? x.Evaluate(c) <= number : limit.Length == 0 ? x.Evaluate(c) == number : x.Evaluate(c) >= number);
            }
            match = Regex.Match(text, "^(?<who>an opponent|that player) controls more (?<noun>.+) than you$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["noun"].Value);
                var who = match.Groups["who"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? _scope.ThatPlayer : PlayerSet.Opponents;
                if (filter == null || who == null) return null;
                return new Condition(text, c => who.Find(c).Any(p => p.Battlefield.Count(card => filter.Matches(card, c)) > c.Controller.Battlefield.Count(card => filter.Matches(card, c))));
            }
            match = Regex.Match(text, @"^~ is (?<what>untapped|tapped|equipped|enchanted|attacking)$", Options);
            if (match.Success)
            {
                switch (match.Groups["what"].Value.ToLowerInvariant())
                {
                    case "untapped": return new Condition(text, c => !c.IsSourceTapped);
                    case "tapped": return new Condition(text, c => c.IsSourceTapped);
                    case "equipped": return new Condition(text, c => c.HasSource("Equipment"));
                    case "enchanted": return new Condition(text, c => c.HasSource("Aura"));
                    default: return new Condition(text, c => c.IsSourceAttacking);
                }
            }
            match = Regex.Match(text, @"^(?<who>you have|an opponent has|a player has) (?<number>\w+) or (?<limit>more|less|fewer) (?<what>life|cards in hand|opponents)$", Options);
            if (match.Success)
            {
                var number = ParseWord(match.Groups["number"].Value.ToLowerInvariant());
                if (number < 0) return null;
                var isMinimum = match.Groups["limit"].Value == "more";
                var what = match.Groups["what"].Value;
                var who = match.Groups["who"].Value.ToLowerInvariant();
                int Count(PlayerState p) => what == "life" ? p.Life : what == "cards in hand" ? p.Hand.Count : p.Game.LivingPlayers.Count() - 1;
                return new Condition(text, c => c.State.LivingPlayers
                    .Where(p => who == "a player has" || (p.PlayerId == c.ControllerId) == (who == "you have"))
                    .Any(p => isMinimum ? Count(p) >= number : Count(p) <= number));
            }
            match = Regex.Match(text, @"^(?<who>you control|an opponent controls|there are) (?:(?<no>no)|(?<number>\w+) or (?<limit>more|fewer)|an?|(?<other>another)) (?<noun>.+)$", Options);
            if (!match.Success) return null;

            var side = match.Groups["who"].Value.ToLowerInvariant();
            var alternatives = Regex.Split(match.Groups["noun"].Value, " or an? ", Options);
            var filters = alternatives.Select(a => ParseNoun((match.Groups["other"].Success ? "another " : "") + a)).ToList();
            if (filters.Any(f => f == null || f.IsSpell || (f.IsCard && !f.HasZone))) return null;
            if (side != "there are")
            {
                foreach (var filter in filters) filter.Filter.Side = side == "you control" ? Side.You : Side.Opponent;
            }
            if (match.Groups["no"].Success || match.Groups["number"].Success)
            {
                var number = match.Groups["no"].Success ? 0 : ParseWord(match.Groups["number"].Value.ToLowerInvariant());
                var isMinimum = match.Groups["limit"].Value == "more";
                if (number < 0 || filters.Count > 1) return null;
                var (filter, zone) = (filters[0].Filter, filters[0].Zone);
                if (side != "an opponent controls") return isMinimum ? Condition.AtLeast(number, filter, zone) : Condition.AtMost(number, filter);
                // One opponent must have that many, not all of them together.
                return new Condition(text, c => c.State.LivingPlayers.Where(p => p.PlayerId != c.ControllerId).Any(p =>
                {
                    var count = filter.FindIn(zone, c).Count(card => card.ControllerId == p.PlayerId);
                    return isMinimum ? count >= number : count <= number;
                }));
            }
            var any = filters.Select(f => Condition.AtLeast(1, f.Filter, f.Zone)).ToList();
            return any.Count == 1 ? any[0] : new Condition(text, c => any.Any(a => a.IsMet(c)));
        }

        internal static readonly string[] CardTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };

        /// <summary>Conditions that compare something that is counted with a number.</summary>
        private Condition ParseCountCondition(string text)
        {
            Condition Compare(Amount amount, string number, string limit)
            {
                var n = ParseWord(number.ToLowerInvariant());
                if (amount == null || n < 0) return null;
                switch (limit)
                {
                    case "less than": return new Condition(text, c => amount.Evaluate(c) < n);
                    case "or less":
                    case "or fewer": return new Condition(text, c => amount.Evaluate(c) <= n);
                    case "": return new Condition(text, c => amount.Evaluate(c) == n);
                    default: return new Condition(text, c => amount.Evaluate(c) >= n);
                }
            }

            var match = Regex.Match(text, @"^(?<what>your devotion to .+?|.+? (?:power|toughness|mana value) (?:among|of) .+?|X) is (?<than>less than )?(?<number>[a-z]+|\d+)(?: (?<limit>or greater|or more|or less))?$", Options);
            if (match.Success && match.Groups["what"].Value != "X") return Compare(ParseExpression(match.Groups["what"].Value), match.Groups["number"].Value, match.Groups["than"].Success ? "less than" : match.Groups["limit"].Value);
            match = Regex.Match(text, @"^(?<who>creatures you control) have total power (?<number>\d+) or greater$", Options);
            if (match.Success) return Compare(ParseExpression("the total power of creatures you control"), match.Groups["number"].Value, "or greater");
            match = Regex.Match(text, @"^~ has (?:(?<number>\w+) or (?<limit>more|fewer)|an?) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it$", Options);
            if (match.Success) return Compare(Amount.CountersOn(_scope.This, match.Groups["type"].Value), match.Groups["number"].Success ? match.Groups["number"].Value : "one", "or " + (match.Groups["limit"].Success ? match.Groups["limit"].Value : "more"));
            match = Regex.Match(text, @"^there are (?<number>\w+) or (?<limit>more|fewer) (?<what>(?:card types|colors) among .+|[a-z ]+ with different names.*|basic land types among lands you control|[+-]1/[+-]1 counters on ~|[a-z]+ counters on ~)$", Options);
            if (!match.Success) match = Regex.Match(text, @"^you control (?<number>\w+) or (?<limit>more|fewer) (?<what>[a-z ]+ with different names)$", Options);
            if (match.Success) return Compare(ParseCount(match.Groups["what"].Value + (text.StartsWith("you", StringComparison.OrdinalIgnoreCase) ? " you control" : "")), match.Groups["number"].Value, "or " + match.Groups["limit"].Value);
            if (Regex.IsMatch(text, "^it's your first, second, or third turn of the game$", Options)) return new Condition(text, c => c.State.ActivePlayerId == c.ControllerId && c.Controller.TurnsTaken <= 3);
            match = Regex.Match(text, "^(?<who>an opponent has|you have) more (?<what>life|cards in hand) than (?<than>you|an opponent|each opponent|each other player)$", Options);
            if (!match.Success) return null;
            var isLife = match.Groups["what"].Value.Equals("life", StringComparison.OrdinalIgnoreCase);
            int Count(PlayerState p) => isLife ? p.Life : p.Hand.Count;
            var isYou = match.Groups["who"].Value.StartsWith("you", StringComparison.OrdinalIgnoreCase);
            if (isYou == match.Groups["than"].Value.Equals("you", StringComparison.OrdinalIgnoreCase)) return null;
            var isAll = match.Groups["than"].Value.StartsWith("each", StringComparison.OrdinalIgnoreCase);
            return new Condition(text, c =>
            {
                var others = c.State.LivingPlayers.Where(p => p != c.Controller).ToList();
                return !isYou ? others.Any(p => Count(p) > Count(c.Controller)) : isAll ? others.All(p => Count(p) < Count(c.Controller)) : others.Any(p => Count(p) < Count(c.Controller));
            });
        }

        // ---------------------------------------------------------------- Keywords

        /// <summary>A list such as "flying, vigilance, and protection from red". Null if any of them is unknown.</summary>
        private static string[] ParseKeywords(string text)
        {
            var keywords = new List<string>();
            foreach (var part in Regex.Split(text.Trim(), @", and |, | and (?!from)", Options))
            {
                var found = ParseKeyword(part);
                if (found == null) return null;
                keywords.AddRange(found);
            }
            return keywords.ToArray();
        }

        private static IReadOnlyList<string> ParseKeyword(string text)
        {
            text = text.Trim();
            var simple = (Keyword.IsLandwalk(text) ? Keyword.Landwalks : Keyword.Simple).FirstOrDefault(k => Keyword.Is(k, text));
            if (simple != null) return new[] { simple };

            if (text.Equals("protection from each color", StringComparison.OrdinalIgnoreCase)) return new[] { "white", "blue", "black", "red", "green" }.Select(c => Keyword.ProtectionFrom + c).ToArray();
            var match = Regex.Match(text, @"^(?<which>protection|hexproof) from (?<what>.+)$", Options);
            if (match.Success)
            {
                var prefix = Keyword.Is(match.Groups["which"].Value, "protection") ? Keyword.ProtectionFrom : Keyword.HexproofFrom;
                var qualities = Regex.Split(match.Groups["what"].Value, @",? and from |, from ", Options);
                return qualities.All(Quality.IsSupported) ? qualities.Select(q => prefix + q).ToArray() : null;
            }
            match = Regex.Match(text, $@"^ward(?: (?<mana>{Mana})|—Pay (?<life>\d+) life\.?|—(?<discard>Discard a card)\.?)$", Options);
            if (match.Success)
            {
                return new[]
                {
                    match.Groups["mana"].Success ? $"{Keyword.Ward} {match.Groups["mana"].Value}"
                    : match.Groups["life"].Success ? $"{Keyword.Ward} {match.Groups["life"].Value} life" : Keyword.Ward + " discard"
                };
            }
            match = Regex.Match(text, @"^bands with other (?<others>legendary creatures|creatures named .+?)\.?$", Options);
            if (match.Success) return new[] { Keyword.BandsWithOther + match.Groups["others"].Value };
            match = Regex.Match(text, @"^toxic (?<number>\d+)$", Options);
            return match.Success ? new[] { $"{Keyword.Toxic} {match.Groups["number"].Value}" } : null;
        }
    }
}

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
        private const string Number = @"(?:an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fifteen|twenty|X|\d+|that many|that much|twice X)";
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
        }

        private static readonly Regex Qualifier = new Regex(@"^(?<rest>.+?),? (?:" +
            @"(?<you>(?:that )?you control)|(?<you>you own)|(?<notyou>you don't control|(?:that )?an opponent controls|(?:that )?your opponents control|you do not control|opponents control)|" +
            @"(?<player>that player controls|defending player controls|they control)|(?<nothing>on the battlefield)|(?<other>other than ~)|" +
            @"of (?<chosen>the chosen (?:creature )?type|that type|the creature type of your choice)|that (?:isn't|aren't) of (?<notchosen>the chosen (?:creature )?type|that type)|" +
            @"with (?<stat>power|toughness|mana value) (?<number>\d+)(?<limit> or less| or greater|)|" +
            @"(?<counter>with a (?<type>[+-]1/[+-]1|[a-z]+) counter on (?:it|them))|with (?<keyword>[a-z ]+)|without (?<without>[a-z ]+)|" +
            @"(?:in|from) (?<zone>your graveyard|a graveyard|graveyards|all graveyards|your hand|an opponent's graveyard|a single graveyard|your opponents' graveyards))$", Options);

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

            for (var match = Qualifier.Match(text); match.Success; match = Qualifier.Match(text))
            {
                if (!AddQualifier(match, noun, conditions)) return null;
                text = match.Groups["rest"].Value;
            }
            if (!AddWords(text, noun, conditions)) return null;
            if (conditions.Count > 0) filter.Where = (card, context) => conditions.All(c => c(card, context));
            if (noun.IsSpell) noun.Zone = ZoneType.Stack;
            // "Cards" are never on the battlefield, so without a zone the phrase only makes sense to the caller.
            return noun;
        }

        private bool AddQualifier(Match match, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var filter = noun.Filter;
            if (match.Groups["you"].Success) filter.Side = Side.You;
            else if (match.Groups["notyou"].Success) filter.Side = Side.Opponent;
            else if (match.Groups["player"].Success)
            {
                var players = _scope.ThatPlayer;
                if (players == null) return false;
                conditions.Add((card, context) => players.Find(context).Any(p => p.PlayerId == card.ControllerId));
            }
            else if (match.Groups["other"].Success) filter.ExcludesSource = true;
            else if (match.Groups["chosen"].Success || match.Groups["notchosen"].Success)
            {
                var type = (match.Groups["chosen"].Success ? match.Groups["chosen"] : match.Groups["notchosen"]).Value.ToLowerInvariant();
                if (filter.IsOfChosenType != null || !FindChosenType(type)) return false;
                filter.IsOfChosenType = match.Groups["chosen"].Success;
            }
            else if (match.Groups["stat"].Success)
            {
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
                conditions.Add((card, _) => card.GetCounters(type) > 0);
            }
            else if (match.Groups["keyword"].Success || match.Groups["without"].Success)
            {
                var keywords = ParseKeywords(match.Groups["keyword"].Success ? match.Groups["keyword"].Value : match.Groups["without"].Value);
                if (keywords == null || keywords.Length != 1) return false;
                if (match.Groups["keyword"].Success) filter.WithKeyword = keywords[0];
                else filter.WithoutKeyword = keywords[0];
            }
            else if (match.Groups["zone"].Success)
            {
                var zone = match.Groups["zone"].Value.ToLowerInvariant();
                noun.HasZone = true;
                noun.Zone = zone.Contains("hand") ? ZoneType.Hand : ZoneType.Graveyard;
                if (zone.Contains("your ") && !zone.Contains("opponents")) filter.Side = Side.You;
                else if (zone.Contains("opponent")) filter.Side = Side.Opponent;
            }
            return true;
        }

        /// <summary>
        /// Whether something chooses the creature type that a phrase refers to. The text may also be about a color or
        /// a card type that was chosen, which the engine does not know.
        /// </summary>
        private bool FindChosenType(string phrase)
        {
            if (phrase != "the creature type of your choice") return _scope.ChoosesType || (phrase != "that type" && _behavior.ChoosesTypeFrom != null);
            if (!_scope.CanAsk || _scope.ChoosesType) return false;
            _scope.Before.Add(new ChooseCreatureType());
            return _scope.ChoosesType = true;
        }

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

            foreach (var word in text.Replace(",", " ,").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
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
                    case "nontoken": filter.IsToken = false; continue;
                    case "token":
                    case "tokens": filter.IsToken = true; hasNoun = true; continue;
                    case "permanent":
                    case "permanents": filter.IsPermanentCard = true; hasNoun = true; continue;
                    case "card":
                    case "cards": noun.IsCard = true; hasNoun = true; continue;
                    case "spell":
                    case "spells": noun.IsSpell = true; hasNoun = true; continue;
                    case "colorless": conditions.Add((card, _) => card.Effective.Colors.Count == 0); continue;
                    case "multicolored": conditions.Add((card, _) => card.Effective.Colors.Count > 1); continue;
                    case "monocolored": conditions.Add((card, _) => card.Effective.Colors.Count == 1); continue;
                    case "historic":
                        conditions.Add((card, _) => new[] { "Legendary", "Artifact", "Saga" }.Any(card.Effective.HasType));
                        continue;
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
            if (!hasNoun) return false;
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
                if (others.Any(a => a.Types.Count > 1) || last.Types.Count > 2) return false;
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

        private static readonly Regex TargetText = new Regex(@"^(?<upto>up to )?(?:(?<count>one|two|three|four|five|six|X|any number of) )?(?<other>another |other )?target (?<noun>.+)$", Options);

        /// <summary>
        /// The cards a phrase stands for. "Target" phrases add a target, and "a land you control" adds a choice
        /// before the effect.
        /// </summary>
        private CardSet ParseCards(string text)
        {
            text = text.Trim();
            var lower = text.ToLowerInvariant();
            if (text == "~") return _scope.It = _scope.This;
            if (lower == "it" || lower == "them") return _scope.It;
            if (Regex.IsMatch(lower, @"^(?:that (?:creature|permanent|card|land|artifact|enchantment|token|planeswalker|spell)|those (?:creatures|permanents|cards|lands|tokens))$")) return _scope.It = (lower.StartsWith("those", StringComparison.Ordinal) ? _scope.Those : null) ?? _scope.That;
            if (Regex.IsMatch(lower, @"^(?:equipped creature|enchanted (?:creature|permanent|land|artifact))$")) return CardSet.Attached;

            // Only abilities of permanents keep track of what they have exiled.
            if (Regex.IsMatch(lower, "^the exiled cards?$")) return _isSpell ? null : _scope.Mention(CardSet.ExiledWithSource);

            var target = TargetText.Match(text);
            if (target.Success) return AddCardTargets(target);

            var all = Regex.Match(text, @"^(?:all|each) (?<noun>.+)$", Options);
            if (all.Success)
            {
                var noun = ParseNoun(all.Groups["noun"].Value);
                if (noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone)) return null;
                return _scope.Mention(CardSet.All(noun.Filter, noun.Zone));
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
                _scope.Before.Add(new ChooseCards(PlayerSet.You, noun.Filter, noun.Zone, count));
                return _scope.Mention(CardSet.Selected);
            }
            return null;
        }

        /// <summary>For "any number of target creatures". More than this is never needed in practice.</summary>
        private const int MaximumTargets = 20;

        private CardSet AddCardTargets(Match target)
        {
            var noun = ParseNoun(target.Groups["noun"].Value);
            if (noun == null || (noun.IsCard && !noun.HasZone)) return null;
            // Targets are chosen before the spell or ability asks for a type.
            if (_scope.ChoosesType && noun.Filter.IsOfChosenType != null) return null;
            if (target.Groups["other"].Success) noun.Filter.ExcludesSource = true;

            var number = target.Groups["count"].Value;
            var isX = number == "X";
            if (isX && _scope.X != null) return null; // Targets are chosen before anything is counted.
            if (isX) _scope.UsesX = true;
            var isAnyNumber = number.Equals("any number of", StringComparison.OrdinalIgnoreCase);
            var count = isX || isAnyNumber ? MaximumTargets : target.Groups["count"].Success ? ParseWord(number.ToLowerInvariant()) : 1;
            var first = _scope.Targets.Count;
            for (var i = 0; i < count; i++)
            {
                _scope.Targets.Add(new TargetSpec("target " + target.Groups["noun"].Value, noun.Filter, noun.Zone)
                {
                    IsOptional = target.Groups["upto"].Success || isX || isAnyNumber,
                    NeedsX = isX ? i + 1 : 0,
                    CanStop = target.Groups["upto"].Success || isAnyNumber,
                    IsDistinct = count > 1 || (target.Groups["other"].Success && first > 0)
                });
            }
            return _scope.Mention(count == 1 ? CardSet.Target(first) : TargetRange(first, count));
        }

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
                case "each other player": return PlayerSet.Opponents;
                case "that player":
                case "they":
                case "the player":
                case "defending player":
                case "that opponent": return _scope.ThatPlayer;
                case "its controller": return _scope.It == null ? null : PlayerSet.ControllerOf(_scope.It);
                case "that creature's controller":
                case "that permanent's controller":
                case "that spell's controller":
                case "that land's controller": return _scope.That == null ? null : PlayerSet.ControllerOf(_scope.That);
                case "its owner": return _scope.It == null ? null : PlayerSet.OwnerOf(_scope.It);
                case "target player": return AddPlayerTarget(TargetSpec.Player);
                case "target opponent": return AddPlayerTarget(TargetSpec.Opponent);
                default: return null;
            }
        }

        private PlayerSet AddPlayerTarget(TargetSpec spec)
        {
            _scope.Targets.Add(spec);
            return _scope.ThatPlayer = PlayerSet.Target(_scope.Targets.Count - 1);
        }

        // ---------------------------------------------------------------- Numbers

        private static int ParseWord(string text)
        {
            var words = new[] { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen" };
            if (int.TryParse(text, out var number)) return number;
            if (text == "a" || text == "an") return 1;
            return text == "twenty" ? 20 : Array.IndexOf(words, text);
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
                amount = _scope.ThatMuch;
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
            if (text.EndsWith(" this turn", StringComparison.OrdinalIgnoreCase) && ParseHistory(text) is Amount past) return past;
            var match = Regex.Match(text, @"^(?<twice>twice )?the number of (?<noun>.+)$", Options);
            if (match.Success)
            {
                var count = ParseCount(match.Groups["noun"].Value);
                return count != null && match.Groups["twice"].Success ? count.Times(2) : count;
            }
            match = Regex.Match(text, @"^(?<number>\d+) plus (?<rest>.+)$", Options);
            if (match.Success) return ParseExpression(match.Groups["rest"].Value)?.Plus(int.Parse(match.Groups["number"].Value));
            match = Regex.Match(text, @"^the greatest power among (?<noun>.+)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["noun"].Value);
                return filter == null ? null : Amount.GreatestPowerOf(filter);
            }
            match = Regex.Match(text, @"^(?<what>its|~'s|that creature's|that card's|that permanent's|that spell's|the sacrificed creature's) (?<stat>power|toughness|mana value)$", Options);
            if (match.Success)
            {
                var what = match.Groups["what"].Value.ToLowerInvariant();
                var cards = what == "~'s" ? _scope.This : what == "its" ? _scope.It : _scope.That;
                if (cards == null || match.Groups["what"].Value.StartsWith("the sacrificed", StringComparison.Ordinal)) return null;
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
                case "your life total": return new Amount("your life total", c => c.Controller.Life);
                case "that damage":
                case "the damage dealt": return _scope.ThatMuch;
                default: return null;
            }
        }

        /// <summary>What follows "for each" and "the number of".</summary>
        private Amount ParseCount(string text)
        {
            text = text.Trim();
            switch (text.ToLowerInvariant())
            {
                case "card in your hand":
                case "cards in your hand": return Amount.CardsInHand(PlayerSet.You);
                case "card in that player's hand":
                case "cards in that player's hand":
                case "cards in their hand": return _scope.ThatPlayer == null ? null : Amount.CardsInHand(_scope.ThatPlayer);
                case "opponent":
                case "opponents you have":
                case "opponent you have": return new Amount("your opponents", c => c.State.LivingPlayers.Count(p => p.PlayerId != c.ControllerId));
                case "creature in your party": return null;
                case "card discarded this way":
                case "card drawn this way":
                case "cards discarded this way":
                case "life lost this way": return Amount.ThatMany;
                case "player": return new Amount("players", c => c.State.LivingPlayers.Count());
            }
            var counters = Regex.Match(text, @"^(?<type>[+-]1/[+-]1|[a-z]+) counters? on (?<what>~|it)$", Options);
            if (counters.Success)
            {
                var cards = counters.Groups["what"].Value == "~" ? _scope.This : _scope.It;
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
            switch (text.ToLowerInvariant())
            {
                case "it's your turn": return Condition.YourTurn;
                case "it's not your turn": return Condition.YourTurn.Not;
                case "~ was kicked": return Condition.CastWith(Keyword.Kicker);
                case "it was kicked":
                case "he was kicked":
                case "she was kicked": return _isSpell || _scope.It?.Text == CardSet.Source.Text ? Condition.CastWith(Keyword.Kicker) : null;
                case "you have no cards in hand": return new Condition(text, c => c.Controller.Hand.Count == 0);
                case "you control your commander":
                case "you control a commander":
                    return new Condition(text, c => c.Controller.Battlefield.Any(card => card.IsCommander && (text.Contains("a commander") || card.OwnerId == c.ControllerId)));
            }

            if ((ParseHistoryCondition(text) ?? ParseConditionAboutIt(text)) is Condition special) return special;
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
                    case "untapped": return new Condition(text, c => !c.Source.IsTapped);
                    case "tapped": return new Condition(text, c => c.Source.IsTapped);
                    case "equipped": return new Condition(text, c => c.State.Battlefield.Any(e => e.AttachedToId == c.Source.InstanceId && e.Face.HasType("Equipment")));
                    case "enchanted": return new Condition(text, c => c.State.Battlefield.Any(e => e.AttachedToId == c.Source.InstanceId && e.Face.HasType("Aura")));
                    default: return new Condition(text, c => c.State.Combat?.Attackers.Any(a => a.CardId == c.Source.InstanceId) == true);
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
            var simple = Keyword.Simple.FirstOrDefault(k => Keyword.Is(k, text));
            if (simple != null) return new[] { simple };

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
            match = Regex.Match(text, @"^toxic (?<number>\d+)$", Options);
            return match.Success ? new[] { $"{Keyword.Toxic} {match.Groups["number"].Value}" } : null;
        }

        // ---------------------------------------------------------------- Costs

        /// <summary>A list such as "{2}, {T}, Sacrifice a creature". Null if any part is unknown.</summary>
        private Cost ParseCost(string text)
        {
            var cost = new Cost();
            foreach (var part in Regex.Split(text.Trim(), @", and |, | and (?=pay |sacrifice |discard |exile )", Options).Select(p => p.Trim()))
            {
                if (Regex.IsMatch(part, $"^(?:pay )?{Mana}$", Options) && !part.Contains("{T}"))
                {
                    var mana = Regex.Replace(part, "^pay ", "", Options);
                    if (cost.Mana != null || !ManaCost.Parse(mana).IsSupported) return null;
                    cost.Mana = ManaCost.Parse(mana);
                    continue;
                }
                if (part == "{T}")
                {
                    cost.TapsSource = true;
                    continue;
                }
                var match = Regex.Match(part, @"^pay (?<life>\d+) life$", Options);
                if (match.Success)
                {
                    cost.Life = int.Parse(match.Groups["life"].Value);
                    continue;
                }
                if (Regex.IsMatch(part, "^sacrifice ~$", Options))
                {
                    cost.SacrificesSource = true;
                    continue;
                }
                match = Regex.Match(part, $@"^sacrifice (?<count>another|{Number}) (?<noun>.+)$", Options);
                if (match.Success && cost.Sacrifice == null)
                {
                    var isOther = match.Groups["count"].Value == "another";
                    var number = isOther ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                    cost.Sacrifice = ParsePermanents((isOther ? "another " : "") + match.Groups["noun"].Value);
                    cost.SacrificeCount = number;
                    if (cost.Sacrifice == null || number < 1) return null;
                    continue;
                }
                match = Regex.Match(part, $@"^discard (?<count>{Number}) (?<noun>.+)$", Options);
                if (match.Success)
                {
                    var noun = ParseNoun(match.Groups["noun"].Value);
                    cost.DiscardCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                    if (noun == null || !noun.IsCard || noun.HasZone || cost.DiscardCount < 1) return null;
                    cost.Discard = noun.Filter;
                    continue;
                }
                match = Regex.Match(part, $@"^exile (?<count>{Number}) (?<noun>.+ from your hand)$", Options);
                if (match.Success && cost.Exile == null)
                {
                    var noun = ParseNoun(match.Groups["noun"].Value);
                    cost.ExileCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                    if (noun == null || !noun.IsCard || noun.Zone != ZoneType.Hand || cost.ExileCount < 1) return null;
                    cost.Exile = noun.Filter;
                    continue;
                }
                match = Regex.Match(part, $@"^remove (?<count>{Number}) (?<type>[+-]1/[+-]1|[a-z]+) counters? from ~$", Options);
                if (match.Success)
                {
                    cost.RemovesCounterType = match.Groups["type"].Value;
                    cost.RemovesCounterCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                    if (cost.RemovesCounterCount < 1) return null;
                    continue;
                }
                return null;
            }
            return cost;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Costs, and mana abilities.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Costs

        /// <summary>A list such as "{2}, {T}, Sacrifice a creature". Null if any part is unknown.</summary>
        private Cost ParseCost(string text)
        {
            var cost = new Cost();
            // "From among other artifacts, creatures, and planeswalkers you control" is one part.
            text = Regex.Replace(text.Trim(), "\\bfrom among (?:other )?[a-z]+(?:, [a-z]+)*,? and [a-z]+ you control", list => list.Value.Replace(", ", "\u0002"), Options);
            text = Regex.Replace(text, "\\b(?:pay )?half your life, rounded (up|down)", "pay life equal to half your life total\u0002rounded $1", Options);
            foreach (var part in Regex.Split(text, @", and |, | and (?=pay |sacrifice |discard |exile |tap |return |mill |remove |\d+ life)", Options).Select(p => p.Trim().Replace("\u0002", ", ")))
            {
                if (!AddCost(cost, part)) return null;
            }
            return cost;
        }

        private bool AddCost(Cost cost, string part)
        {
            var energy = Regex.Match(part, $@"^(?:pay )?(?:(?<e>{Energy})|(?<n>{Number}) \{{E\}})$", Options);
            if (energy.Success)
            {
                cost.IsEnergyX = energy.Groups["n"].Value == "X";
                cost.Energy = energy.Groups["e"].Success ? energy.Groups["e"].Length / 3 : Math.Max(0, ParseWord(energy.Groups["n"].Value.ToLowerInvariant()));
                return cost.IsEnergyX || cost.Energy > 0;
            }
            if (Regex.IsMatch(part, $"^(?:pay )?{Mana}$", Options) && !part.Contains("{T}") && !part.Contains("{Q}"))
            {
                var mana = Regex.Replace(part, "^pay ", "", Options);
                if (cost.Mana != null || !ManaCost.Parse(mana).IsSupported) return false;
                cost.Mana = ManaCost.Parse(mana);
                return true;
            }
            if ((AddNewSetCost(cost, part) ?? AddLateMiddleCost(cost, part) ?? AddLastMiddleCost(cost, part) ?? AddLastCost(cost, part) ?? AddRareCost(cost, part) ?? AddTailCost(cost, part) ?? (AddEndCost(cost, part) || AddOwnCost(cost, part) || AddGrandeurCost(cost, part) ? true : (bool?)null)) is bool isKnown) return isKnown;
            switch (part.ToLowerInvariant())
            {
                case "{t}": return cost.TapsSource = true;
                case "sacrifice ~":
                case "sacrifice it": return cost.SacrificesSource = true;
                case "discard ~": return cost.DiscardsSource = true;
                case "exile ~":
                case "exile ~ from your graveyard":
                case "exile ~ from your hand": return cost.ExilesSource = true;
                case "exert ~": return cost.ExertsSource = true;
                case "discard your hand": return cost.DiscardsHand = true;
                case "pay x life": return cost.IsLifeX = true;
            }

            var match = Regex.Match(part, @"^(?:pay )?(?<life>\d+) life$", Options);
            if (match.Success)
            {
                cost.Life = int.Parse(match.Groups["life"].Value);
                return true;
            }
            match = Regex.Match(part, "^pay (?:an amount of )?life equal to (?<what>.+)$", Options);
            if (match.Success) return (cost.LifeAmount = ParseExpression(match.Groups["what"].Value)) != null;

            match = Regex.Match(part, $@"^mill (?<count>{Number}) cards?$", Options);
            if (match.Success) return (cost.MillCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant())) > 0;

            match = Regex.Match(part, "^sacrifice the permanent named (?<name>.+)$", Options);
            if (match.Success)
            {
                if (cost.Sacrifice != null) return false;
                var name = match.Groups["name"].Value;
                cost.IsNamed = true;
                cost.Sacrifice = new CardFilter(name)
                {
                    Side = Side.You,
                    Where = (card, context) => context.Giver is (int, int) giver ? card.InstanceId == giver.CardId && card.ZoneChangeCount == giver.ZoneChanges
                        : card.IsNamed(name) && card.AttachedToId == context.Source?.InstanceId
                };
                return true;
            }

            match = Regex.Match(part, $@"^sacrifice (?<count>another|{Number}) (?<noun>.+)$", Options);
            if (match.Success)
            {
                if (cost.Sacrifice != null) return false;
                var isOther = match.Groups["count"].Value == "another";
                cost.Sacrifice = ParseThings((isOther ? "another " : "") + match.Groups["noun"].Value);
                cost.IsSacrificeX = match.Groups["count"].Value == "X";
                cost.SacrificeCount = isOther || cost.IsSacrificeX ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.Sacrifice != null && cost.SacrificeCount > 0;
            }
            match = Regex.Match(part, $@"^discard (?<count>{Number}) (?<noun>.+)$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["noun"].Value);
                cost.DiscardCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                if (noun == null || !noun.IsCard || noun.HasZone || cost.DiscardCount < 1) return false;
                cost.Discard = noun.Filter;
                return true;
            }
            match = Regex.Match(part, $@"^exile (?<count>another|{Number}) (?<noun>.+? from your (?<zone>hand|graveyard))$", Options);
            if (match.Success)
            {
                var isOther = match.Groups["count"].Value == "another";
                var noun = ParseNoun((isOther ? "another " : "") + match.Groups["noun"].Value);
                var count = isOther ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                if (noun == null || !noun.IsCard || count < 1) return false;
                noun.Filter.ExcludesSource = false; // The card itself can never pay for this.
                if (match.Groups["zone"].Value.Equals("hand", StringComparison.OrdinalIgnoreCase))
                {
                    if (cost.Exile != null) return false;
                    (cost.Exile, cost.ExileCount) = (noun.Filter, count);
                    // The card decides which X there can be.
                    cost.IsOfValueX = noun.LimitIsX && Regex.IsMatch(match.Groups["noun"].Value, " with mana value X from your hand$", Options);
                }
                else
                {
                    if (cost.GraveyardExile != null) return false;
                    (cost.GraveyardExile, cost.GraveyardExileCount) = (noun.Filter, count);
                }
                return true;
            }
            match = Regex.Match(part, $@"^tap (?<count>another|{Number}) (?<other>other )?untapped (?<noun>.+)$", Options);
            if (match.Success)
            {
                if (cost.Tap != null) return false;
                var isOther = match.Groups["count"].Value == "another";
                cost.Tap = ParsePermanents((isOther || match.Groups["other"].Success ? "other " : "") + match.Groups["noun"].Value);
                cost.TapCount = isOther ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.Tap != null && cost.TapCount > 0;
            }
            match = Regex.Match(part, $@"^return (?<count>another|{Number}) (?<noun>.+?) to (?:its owner's|their owner's|their owners'|your) hands?$", Options);
            if (match.Success)
            {
                if (cost.Return != null) return false;
                var isOther = match.Groups["count"].Value == "another";
                cost.Return = ParsePermanents((isOther ? "other " : "") + match.Groups["noun"].Value);
                cost.ReturnCount = isOther ? 1 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.Return != null && cost.ReturnCount > 0;
            }
            match = Regex.Match(part, $@"^remove (?<count>{Number}) (?<type>[+-]1/[+-]1|[a-z]+) counters? from ~$", Options);
            if (match.Success)
            {
                if (cost.RemovesCounterType != null) return false;
                cost.RemovesCounterType = match.Groups["type"].Value;
                cost.RemovesCounterX = match.Groups["count"].Value == "X";
                cost.RemovesCounterCount = cost.RemovesCounterX ? 0 : ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.RemovesCounterX || cost.RemovesCounterCount > 0;
            }
            match = Regex.Match(part, $@"^put (?<count>{Number}) (?<type>[+-][012]/[+-][012]|[a-z]+) counters? on ~$", Options);
            if (match.Success)
            {
                cost.AddsCounterType = match.Groups["type"].Value;
                cost.AddsCounterCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                return cost.AddsCounterCount > 0;
            }
            return false;
        }

        /// <summary>"Sacrifice an artifact or discard a card": two costs of which the player pays one. Null if it is not such a list.</summary>
        private List<Cost> ParseEitherCost(string text)
        {
            // "Exile three cards from your graveyard, sacrifice a Food, or pay {B}": with a comma before "or", the commas stand for "or" too.
            var list = Regex.Match(text, @"^(?<first>[^,]+(?:, [^,]+)+), or (?<last>(?:pay|sacrifice|discard|exile|tap|return) [^,]+)$", Options);
            if (list.Success)
            {
                var ways = list.Groups["first"].Value.Split(new[] { ", " }, StringSplitOptions.None).Append(list.Groups["last"].Value).Select(ParseCost).ToList();
                return ways.All(w => w != null && !w.HasX) ? ways : null;
            }
            foreach (Match split in Regex.Matches(text, @",? or (?=(?:pay|sacrifice|discard|exile|tap|return) )", Options))
            {
                var first = ParseCost(text.Substring(0, split.Index));
                var second = first == null ? null : ParseCost(text.Substring(split.Index + split.Length));
                if (second != null) return first.HasX || second.HasX ? null : new List<Cost> { first, second };
            }
            return null;
        }

        /// <summary>"Return ~ from your graveyard to the battlefield" can only be used while it is there. Null when the text says nothing about it.</summary>
        private static ZoneType? FindZoneOfEffect(string text)
        {
            var match = Regex.Match(text, "\\b(?:return|put) ~ (?:and [^.]+? )?from your (?<zone>graveyard|hand) ", Options);
            return !match.Success ? (ZoneType?)null : match.Groups["zone"].Value.Equals("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard;
        }

        /// <summary>Where a card has to be to use an ability with this cost.</summary>
        private static ZoneType FindZone(Cost cost, string text) => cost.DiscardsSource || Regex.IsMatch(text, "exile ~ from your hand", Options) ? ZoneType.Hand
            : Regex.IsMatch(text, "exile ~ from your graveyard", Options) ? ZoneType.Graveyard : ZoneType.Battlefield;

        // ---------------------------------------------------------------- Mana abilities

        private static readonly ManaType[] Colors = { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
        private static readonly Regex DamageAfterMana = new Regex(@"^(?:~|It) deals (?<n>\d+) damage to you\.$", Options);
        private static readonly Regex LifeAfterMana = new Regex(@"^You gain (?<n>\d+) life\.$", Options);
        private static readonly Regex NotForSpells = new Regex(@"^This mana can't be spent to cast (?:a )?non(?<type>[a-z]+) spells?\.$", Options);
        private static readonly Regex Spend = new Regex(@"^Spend this mana only (?<what>(?:to|on) .+)\.$", Options);
        private static readonly Regex WhenSpent = new Regex(@"^When(?:ever)? (?:(?:that|this) mana is spent|you spend (?:that|this) mana) to cast (?:an? )?(?<spells>.+?)(?<also> or activate an ability)?, (?<effect>.+)$", Options);
        private static readonly Regex TargetsOfCopy = new Regex(@"^You may choose (?:a )?new targets? for the cop(?:y|ies)\.$", Options);
        private static readonly Regex InsteadIf = new Regex(@"^If (?<condition>[^,.]+), (?:instead )?(?<add>add .+?)(?: instead)?\.$", Options);
        private static readonly Regex AddFor = new Regex(@"^Add (?<mana>\{[WUBRGC]\}) for each (?<each>.+)$", Options);
        private static readonly Regex AddOneColorEqual = new Regex(@"^Choose a color\. Add an amount of mana of that color equal to (?<what>[^.]+)\.(?: |$)", Options);
        private static readonly Regex AddEqual = new Regex(@"^Add an amount of (?<mana>\{[WUBRGC]\}) equal to (?<what>.+)$", Options);
        private static readonly Regex AddXOfOneColor = new Regex(@"^Add X mana of any one color, where X is (?<what>.+)$", Options);
        private static readonly Regex AddXOfAll = new Regex(@"^Add X mana in any combination of (?<colors>.+?), where X is (?<what>.+)$", Options);
        private static readonly Regex SacrificedWhenEmpty = new Regex(@"^If there are no (?<type>[a-z]+) counters on ~, sacrifice it\.$", Options);
        private static readonly Regex StartsWithMana = new Regex("^(?:Add |For each color among )", Options);
        private static readonly Regex DrawsAfterMana = new Regex(@"\. Draw (?:a|two|three) cards?\.$", Options);

        /// <summary>
        /// Abilities that move a card to or from a library are no mana abilities, even if they make mana (605.1a, since 2026). They use the stack, and cannot
        /// be used while something is paid.
        /// </summary>
        private static bool MovesCardOfLibrary(Cost cost, string text) => cost.MillCount > 0 || cost.PutsSourceOnBottom || DrawsAfterMana.IsMatch(text);

        // What "at the beginning of your next main phase" adds comes later, and that uses the stack.
        private static readonly Regex AddsManaNow = new Regex(@"^(?!At |When |Whenever )[^.]*?\badds? [^.]*?(?:\bmana\b|\{[WUBRGC]\})", Options);
        private static readonly Regex UsesLibrary = new Regex(@"\b(?:draws?|mills?|librar(?:y|ies)|surveils?|explores?|connives?|learns?|manifests?|cloaks?|discovers?)\b", Options);
        private static readonly Regex InQuotes = new Regex("\"[^\"]*\"", Options);

        /// <summary>
        /// Whether this is a mana ability although it does more than <see cref="TryManaAbility"/> knows: it could add mana as it resolves, is no loyalty
        /// ability, and moves no card to or from a library (605.1a). That it has no target has to be looked at as well.
        /// </summary>
        private static bool IsUnusualManaAbility(Cost cost, string effect)
        {
            var text = InQuotes.Replace(effect, "");
            return !cost.IsLoyalty && !MovesCardOfLibrary(cost, text) && !UsesLibrary.IsMatch(text) && text.Split('.', '\n').Any(s => AddsManaNow.IsMatch(s.TrimStart(' ', '•')));
        }

        private bool TryManaAbility(Cost cost, string costText, string text, Condition condition)
        {
            if (cost.HasX || cost.Loyalty != null || cost.IsWaterbend || cost.Also != null || cost.Reveal != null || cost.UnattachesSource || cost.UsesGiver != null || cost.HasDifferentNames) return false;

            var ofOneColor = AddOneColorEqual.Match(text);
            var sentences = SplitSentences(text).ToList();
            var options = ofOneColor.Success ? ParseManaOfOneColor(ofOneColor.Groups["what"].Value) : ParseManaChoices(sentences[0].TrimEnd('.'));
            if (options == null) return false;
            if (ofOneColor.Success) sentences.RemoveAt(1);
            // "When you spend this mana to cast a spell, copy that spell. You may choose new targets for the copy." is one ability.
            var copies = sentences.FindIndex(s => TargetsOfCopy.IsMatch(s));
            if (copies > 0 && WhenSpent.IsMatch(sentences[copies - 1]))
            {
                sentences[copies - 1] += " " + sentences[copies];
                sentences.RemoveAt(copies);
            }

            var (damage, life) = (0, 0);
            ManaRestriction restriction = null;
            string needsCounter = null;
            Effect after = null;
            foreach (var sentence in sentences.Skip(1))
            {
                var harm = DamageAfterMana.Match(sentence);
                var gain = LifeAfterMana.Match(sentence);
                var spend = Spend.Match(sentence);
                var spent = WhenSpent.Match(sentence);
                var instead = InsteadIf.Match(sentence);
                var empty = SacrificedWhenEmpty.Match(sentence);
                if (empty.Success) needsCounter = empty.Groups["type"].Value.ToLowerInvariant();
                else if (harm.Success) damage = int.Parse(harm.Groups["n"].Value);
                else if (gain.Success) life = int.Parse(gain.Groups["n"].Value);
                else if (spend.Success)
                {
                    if (restriction != null || (restriction = ParseRestriction(spend.Groups["what"].Value)) == null) return false;
                }
                else if (NotForSpells.Match(sentence) is Match never && never.Success)
                {
                    if (restriction != null || ParseType(never.Groups["type"].Value) is not string type) return false;
                    restriction = new ManaRestriction($"not to cast non{type.ToLowerInvariant()} spells", p => p.Spell == null || p.IsSpellOf(type)) { AllowsOtherCosts = true };
                }
                else if (Regex.IsMatch(sentence, @"^This mana can't be spent to pay generic mana costs\.$", Options))
                {
                    if (restriction != null) return false;
                    restriction = new ManaRestriction("not for generic mana costs", _ => true) { AllowsOtherCosts = true, IsNotForGeneric = true };
                }
                else if (spent.Success && ParseManaGift(sentence) == null)
                {
                    if (restriction != null || (restriction = ParseWhenSpent(spent, sentence)) == null) return false;
                }
                else if (ParseManaGift(sentence) is ManaRestriction gift)
                {
                    if (restriction != null) return false;
                    restriction = gift;
                }
                else if (instead.Success)
                {
                    var better = ParseCondition(instead.Groups["condition"].Value);
                    var more = better == null ? null : ParseManaChoices(instead.Groups["add"].Value);
                    if (more == null) return false;
                    foreach (var option in options) option.Condition = And(option.Condition, better.Not);
                    foreach (var option in more) option.Condition = And(option.Condition, better);
                    options.AddRange(more);
                }
                else if (after != null || (after = ParseAfterMana(sentence)) == null) return false;
            }

            var extra = new Cost
            {
                Sacrifice = cost.Sacrifice, SacrificeCount = cost.SacrificeCount, DiscardCount = cost.DiscardCount, Discard = cost.Discard, ExileCount = cost.ExileCount, Exile = cost.Exile,
                GraveyardExile = cost.GraveyardExile, GraveyardExileCount = cost.GraveyardExileCount, Tap = cost.Tap, TapCount = cost.TapCount, Return = cost.Return, ReturnCount = cost.ReturnCount,
                DiscardsHand = cost.DiscardsHand, ExilesSource = cost.ExilesSource, AddsCounterType = cost.AddsCounterType, AddsCounterCount = cost.AddsCounterCount, ExertsSource = cost.ExertsSource,
                DiscardsSource = cost.DiscardsSource, RemovesCounterType = cost.RemovesCounterType, RemovesCounterCount = cost.RemovesCounterCount, MillCount = cost.MillCount, LifeAmount = cost.LifeAmount,
                PermanentExile = cost.PermanentExile, PermanentExileCount = cost.PermanentExileCount, Untap = cost.Untap, UntapCount = cost.UntapCount, UntapsSource = cost.UntapsSource,
                ReturnsSource = cost.ReturnsSource, Blight = cost.Blight, Evidence = cost.Evidence, Energy = cost.Energy, Poison = cost.Poison, PutsSourceOnBottom = cost.PutsSourceOnBottom,
                TakesCountersFrom = cost.TakesCountersFrom, TakesCountersFromOne = cost.TakesCountersFromOne, TakesCounterCount = cost.TakesCounterCount, TakesCounterType = cost.TakesCounterType
            };
            // A single sacrifice has its own place, because what it makes can depend on it.
            var isPlainSacrifice = extra.Text.Length > 0 && cost.Sacrifice != null && cost.SacrificeCount == 1 && extra.Text == new Cost { Sacrifice = cost.Sacrifice }.Text;
            foreach (var option in options)
            {
                option.Cost = cost.Mana;
                option.TapsSource = cost.TapsSource;
                option.LifeCost = cost.Life;
                option.SacrificesSource = cost.SacrificesSource;
                option.Sacrifice = isPlainSacrifice ? cost.Sacrifice : null;
                option.Extra = extra.Text.Length == 0 || isPlainSacrifice ? null : extra;
                option.DamageToController = damage;
                option.LifeGain = life;
                option.After = after;
                option.DoesMore = after != null && !sentences.Any(s => CounterAfterMana.IsMatch(s));
                option.SacrificedWithout = needsCounter;
                option.Restriction = restriction;
                option.Condition = And(option.Condition, condition);
                option.Zone = FindZone(cost, costText);
            }
            _behavior.ManaOptions.AddRange(options);
            return true;
        }

        private static Condition And(Condition first, Condition second) => first == null ? second : second == null ? first
            : new Condition($"{first.Text} and {second.Text}", c => first.IsMet(c) && second.IsMet(c));

        private List<ManaOption> ParseManaOfOneColor(string amount)
        {
            _scope.Mention(CardSet.Source);
            if (amount.Equals("your devotion to that color", StringComparison.OrdinalIgnoreCase)) return Colors.Select(c => new ManaOption(c) { CountOf = Amount.Devotion(c) }).ToList();
            var count = ParseExpression(amount);
            return count == null ? null : Colors.Select(c => new ManaOption(c) { CountOf = count }).ToList();
        }

        private List<ManaOption> ParseManaChoices(string text)
        {
            // Nobody looks through a longer list of colors, so then they are chosen one after the other. Two of any colors are 15.
            const int MostListed = 15;
            const string color = "add one mana of any color";
            switch (text.ToLowerInvariant())
            {
                case color: return Colors.Select(c => new ManaOption(c)).ToList();
                case color + " in your commander's color identity": return Colors.Select(c => new ManaOption(c) { NeedsCommanderColor = true }).ToList();
                case color + " that a land an opponent controls could produce": return Colors.Select(c => new ManaOption(c) { NeedsOpponentLandColor = true }).ToList();
                case color + " that a land you control could produce": return Colors.Select(c => new ManaOption(c) { NeedsOwnLandColor = true }).ToList();
                case "add one mana of any type that a land you control could produce": return Colors.Concat(new[] { ManaType.C }).Select(c => new ManaOption(c) { NeedsOwnLandColor = true }).ToList();
                case "add one mana of any of the exiled card's colors": return OfColors("a color of the exiled card", c => FindExiledWith(c));
                // A land that could produce nothing can be sacrificed too, for no mana.
                case "add one mana of any type the sacrificed land could produce":
                    return Colors.Append(ManaType.C).Select(c => new ManaOption(c) { IsOfSacrificed = true }).Append(new ManaOption { IsOfSacrificed = true }).ToList();
                case "add one mana of the chosen color":
                    return !_choosesColor ? null : Colors.Select(c => new ManaOption(c) { Condition = new Condition("the chosen color", x => IsChosen(x, c)), IsColorCondition = true }).ToList();
            }

            if (ParseNotedMana(text) is List<ManaOption> noted) return noted;
            if (ParseLateMana(text) is List<ManaOption> late) return late;
            if (DifferentColors.IsMatch(text)) return ManaOption.FindCombinations(Colors, 2).Where(c => c[0] != c[1]).Select(c => new ManaOption(c)).ToList();
            var own = Regex.Match(text, "^add one mana of any (?<how>color|type) that an? (?<what>[a-z ]+?) you control could produce$", Options);
            if (own.Success)
            {
                var lands = ParsePermanents(own.Groups["what"].Value);
                return lands == null ? null : (own.Groups["how"].Value.Equals("type", StringComparison.OrdinalIgnoreCase) ? Colors.Append(ManaType.C) : Colors).Select(c => new ManaOption(c) { NeedsOwnLandColor = true, OwnLands = lands }).ToList();
            }
            var match = Regex.Match(text, "^add (?<n>two|three|four|five) mana of the chosen color$", Options);
            if (match.Success)
            {
                var number = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return !_choosesColor ? null : Colors.Select(c => new ManaOption(Enumerable.Repeat(c, number).ToArray()) { Condition = new Condition("the chosen color", x => IsChosen(x, c)), IsColorCondition = true }).ToList();
            }
            match = Regex.Match(text, @"^add one mana of any (?:color|type) among (?<cards>.+)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                return filter == null ? null : OfColors("a color among " + filter.Text, c => filter.FindIn(ZoneType.Battlefield, c));
            }
            match = Regex.Match(text, "^For each color among (?<cards>.+), add one mana of that color$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                return filter == null ? null : new List<ManaOption>
                {
                    new ManaOption(Colors) { ProducesNow = c => filter.FindIn(ZoneType.Battlefield, c).SelectMany(card => card.Effective.Colors).Where(m => m != ManaType.C).Distinct().OrderBy(m => m).ToList() }
                };
            }
            match = Regex.Match(text, $"^add (?<n>two|three|four|five) mana of any one color$", Options);
            if (match.Success) return Colors.Select(c => new ManaOption(Enumerable.Repeat(c, ParseWord(match.Groups["n"].Value.ToLowerInvariant())).ToArray())).ToList();
            match = Regex.Match(text, $"^add (?<n>two|three|four|five|six) mana in any combination of (?<colors>colors|{Mana}(?:(?: and/or |, and/or |, ){Mana})+)$", Options);
            if (match.Success)
            {
                var from = match.Groups["colors"].Value.Equals("colors", StringComparison.OrdinalIgnoreCase) ? Colors : ParseMana(match.Groups["colors"].Value);
                if (from == null) return null;
                var number = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var all = ManaOption.FindCombinations(from, number).ToList();
                return all.Count > MostListed ? new List<ManaOption> { new ManaOption(Enumerable.Repeat(from[0], number).ToArray()) { AnyCombinationOf = from } } : all.Select(c => new ManaOption(c)).ToList();
            }
            match = AddXOfOneColor.Match(text);
            if (match.Success) return ParseManaOfOneColor(match.Groups["what"].Value);
            match = AddXOfAll.Match(text);
            if (match.Success)
            {
                var from = match.Groups["colors"].Value.Equals("colors", StringComparison.OrdinalIgnoreCase) ? Colors : ParseMana(match.Groups["colors"].Value);
                _scope.Mention(CardSet.Source);
                var number = ParseExpression(match.Groups["what"].Value);
                return from == null || from.Length == 0 || number == null ? null : new List<ManaOption> { new ManaOption(from[0]) { AnyCombinationOf = from, CountOf = number } };
            }

            var each = AddFor.Match(text);
            var equal = AddEqual.Match(text);
            if (each.Success || equal.Success)
            {
                _scope.Mention(CardSet.Source);
                var count = each.Success ? ParseCount(each.Groups["each"].Value) : ParseExpression(equal.Groups["what"].Value);
                return count == null ? null : new List<ManaOption> { new ManaOption(ParseMana((each.Success ? each : equal).Groups["mana"].Value)) { CountOf = count } };
            }
            match = Regex.Match(text, "^(?<first>add .+?),? or one mana of the chosen color$", Options);
            if (match.Success)
            {
                var first = ParseManaChoices(match.Groups["first"].Value);
                var chosen = first == null ? null : ParseManaChoices("add one mana of the chosen color");
                return chosen == null ? null : first.Concat(chosen).ToList();
            }
            var many = Regex.Match(text, @"^Add (?<n>four|five|six|seven|eight|nine|ten) (?<mana>\{[WUBRGC]\})$", Options);
            if (many.Success) return new List<ManaOption> { new ManaOption(Enumerable.Repeat(ParseMana(many.Groups["mana"].Value)[0], ParseWord(many.Groups["n"].Value.ToLowerInvariant())).ToArray()) };
            if (!Regex.IsMatch(text, $@"^Add {Mana}(?:(?:,| or|, or) {Mana})*$", Options)) return null;
            var options = Regex.Matches(text, Mana, Options).Cast<Match>().Select(m => ParseMana(m.Value)).ToList();
            return options.Any(o => o == null) ? null : options.Select(o => new ManaOption(o)).ToList();
        }

        private static bool IsChosen(EffectContext context, ManaType color) => ManaCost.TryParseColor(context.ChosenType, out var chosen) && chosen == color;

        private static List<ManaOption> OfColors(string text, Func<EffectContext, IEnumerable<CardInstance>> find) =>
            Colors.Select(color => new ManaOption(color) { Condition = new Condition(text, c => find(c).Any(card => card.Effective.Colors.Contains(color))), IsColorCondition = true }).ToList();

        internal static IEnumerable<CardInstance> FindExiledWith(GameState state, CardInstance source) => source.EmblemOf is (int cardId, int zoneChanges)
            ? FindExiledWith(state, cardId, zoneChanges) : FindExiledWith(state, source.InstanceId, source.ZoneChangeCount);

        /// <summary>An ability on the stack is still about the permanent that it came from, even when that has left.</summary>
        internal static IEnumerable<CardInstance> FindExiledWith(EffectContext context) => context.Item?.SourceSnapshot is CardSnapshot source
            ? FindExiledWith(context.State, source.CardId, source.ZoneChangeCount, context.Origin) : FindExiledWith(context.State, context.Source.InstanceId, context.Source.ZoneChangeCount, context.Origin);

        /// <param name="origin">For an ability that the permanent only has because of another card. It means what abilities from that card have exiled, and no others.</param>
        private static IEnumerable<CardInstance> FindExiledWith(GameState state, int sourceId, int zoneChanges, (int, int)? origin = null) => state.LinkedExiles
            .Where(l => l.SourceId == sourceId && l.SourceZoneChanges == zoneChanges && l.Origin.Equals(origin) && !l.IsForToken).Select(l => l.Find(state)).Where(card => card != null);

        /// <summary>"When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1."</summary>
        private ManaRestriction ParseWhenSpent(Match match, string sentence)
        {
            var text = match.Groups["spells"].Value;
            var shares = Regex.Match(text, "^(?<rest>.+ spell) that shares a creature type with your commander$", Options);
            var isCommander = text.Equals("your commander", StringComparison.OrdinalIgnoreCase);
            var noun = ParseNoun(shares.Success ? shares.Groups["rest"].Value : isCommander ? "spell" : text);
            if (noun == null || !noun.IsSpell) return null;
            _scope = new Scope { IsAboutCastSpell = true };
            _scope.Mention(CardSet.TriggerCard);
            var effect = ParseEffect(match.Groups["effect"].Value);
            if (effect == null || _scope.Targets.Count > 0 || (_scope.UsesX && _scope.X == null)) return null;
            var spells = noun.Filter;
            var filter = isCommander ? new CardFilter(text) { Where = (card, context) => card.IsCommander && card.OwnerId == context.ControllerId } : !shares.Success ? spells : new CardFilter(text)
            {
                Where = (card, context) => spells.Matches(card, context) && context.State.Cards.Any(c => c.IsCommander && c.OwnerId == context.ControllerId && card.SharesCreatureType(c))
            };
            return new ManaRestriction("and then: " + match.Groups["effect"].Value, _ => true)
            {
                AllowsOtherCosts = true, SpentOnAbilities = match.Groups["also"].Success,
                WhenSpent = (filter, new TriggeredAbility(sentence, new TriggerCondition(TriggerType.CastSpell), new Mode(sentence, effect)))
            };
        }

        /// <summary>"Abilities of creatures" are those of permanents. Only "abilities of creature sources" can also be those of cards elsewhere.</summary>
        private static bool IsAboutSources(string text) => Regex.IsMatch(text, @"\bsources?$", Options);

        /// <summary>For "to cast creature spells", "on costs that contain {X}" and "to cast artifact spells or activate abilities of artifacts".</summary>
        private ManaRestriction ParseRestriction(string text)
        {
            const string never = ", and that spell can't be countered";
            if (text.EndsWith(never, StringComparison.Ordinal))
            {
                var limit = ParseRestriction(text.Substring(0, text.Length - never.Length));
                return limit == null ? null : new ManaRestriction(limit.Text + never, (p, type) => limit.Allows(p, type)) { MakesUncounterable = true };
            }

            var ofType = Regex.Match(text, @"^to cast an? (?:(?<spell>[a-z]+) )?spell of the chosen type(?:(?<legend> or a legendary creature spell)| or activate an ability of an? (?:(?<source>[a-z]+) )?(?<ability>source) of the chosen type)?$", Options);
            if (ofType.Success)
            {
                var spell = ofType.Groups["spell"].Success ? ParseType(ofType.Groups["spell"].Value) : null;
                var from = ofType.Groups["source"].Success ? ParseType(ofType.Groups["source"].Value) : null;
                if (!ChoosesType || (ofType.Groups["spell"].Success && spell == null) || (ofType.Groups["source"].Success && from == null)) return null;
                var isForLegends = ofType.Groups["legend"].Success;
                var isForAbilities = ofType.Groups["ability"].Success;
                return new ManaRestriction("only " + text, (p, type) =>
                    (p.IsSpellOf(type) && (spell == null || p.IsSpellOf(spell))) || (isForLegends && p.IsSpellOf("Legendary") && p.IsSpellOf("Creature")) ||
                    (isForAbilities && p.IsAbilityOf(type) && (from == null || p.IsAbilityOf(from))));
            }

            if (_choosesColor && text.Equals("to cast monocolored spells of that color", StringComparison.OrdinalIgnoreCase))
            {
                return new ManaRestriction("only to cast monocolored spells of " + ManaRestriction.ChosenColor, (p, color) => ManaCost.TryParseColor(color, out var chosen) && p.IsSpellOfOnly(chosen));
            }
            if (text.Equals("to activate abilities", StringComparison.OrdinalIgnoreCase)) return new ManaRestriction("only to activate abilities", p => p.AbilitySource != null);
            var match = Regex.Match(text, @"^to (?:cast (?<spells>[a-z ,]*?spells?)(?: or (?:to )?activate (?:an )?abilit(?:y|ies)(?: of (?<source>[a-z ]+))?)?|activate (?:an )?abilit(?:y|ies) of (?<source>[a-z ]+?)(?: or cast (?<spells>[a-z ,]*?spells?))?)$", Options);
            if (!match.Success) return ParsePurposes(text);
            var spells = match.Groups["spells"].Success ? ParseSpells(match.Groups["spells"].Value) : null;
            if (match.Groups["spells"].Success && spells == null) return ParsePurposes(text);
            var hasAbilities = text.Contains("activate");
            var isAnySource = !match.Groups["source"].Success;
            var sources = isAnySource ? null : ParsePermanents(Regex.Replace(Regex.Replace(match.Groups["source"].Value, "^an? ", "", Options), @"\bsources?$", "permanents", Options));
            if (!isAnySource && sources == null) return ParsePurposes(text);
            var isInAnyZone = isAnySource || IsAboutSources(match.Groups["source"].Value);
            return new ManaRestriction("only " + text, p =>
                (spells != null && p.Spell != null && (spells.Value.Filter == null || p.IsSpellThat(spells.Value.Filter))) ||
                (hasAbilities && p.AbilitySource != null && (isInAnyZone || p.IsAbilityOfPermanent) && (sources == null || p.IsAbilityOf(sources))));
        }
    }
}

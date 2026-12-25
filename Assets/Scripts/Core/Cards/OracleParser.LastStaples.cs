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
    // What the last of the often played cards say: costs of two parts or with a value of X, cards that are revealed as a cost,
    // loyalty abilities that planeswalkers get, and what happens to a permanent because of how it was played.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Costs

        private static readonly Regex OfValueX = new Regex("^(?<verb>discard|sacrifice) (?<what>an? [a-z ]+?) with mana value X$", Options);
        private static readonly Regex RevealsCard = new Regex($"^reveal (?<count>{Number}) (?<what>[^.,]+? cards?) from your hand$", Options);
        private static readonly Regex OfDifferentNames = new Regex("^(?<what>sacrifice [a-z]+ [^.,]+?) with different names$", Options);
        private static readonly Regex TwoSacrifices = new Regex("^sacrifice (?<one>an? [a-z ]+?) and (?<two>an? [a-z ]+)$", Options);

        /// <summary>Null when it is no cost of these kinds, and otherwise whether it was understood.</summary>
        private bool? AddLastCost(Cost cost, string part)
        {
            if (part.Equals("unattach ~", StringComparison.OrdinalIgnoreCase)) return cost.UnattachesSource = true;
            var match = OfValueX.Match(part);
            if (match.Success) return AddCost(cost, $"{match.Groups["verb"].Value} {match.Groups["what"].Value}") && (cost.IsOfValueX = true);
            match = OfDifferentNames.Match(part);
            if (match.Success) return AddCost(cost, match.Groups["what"].Value) && cost.Sacrifice != null && (cost.HasDifferentNames = true);
            match = RevealsCard.Match(part);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                cost.RevealCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                if (noun == null || !noun.IsCard || noun.HasZone || cost.RevealCount < 1 || cost.Reveal != null) return false;
                cost.Reveal = noun.Filter;
                return true;
            }
            match = TwoSacrifices.Match(part);
            if (!match.Success || cost.Sacrifice != null) return null;
            cost.Also = new Cost();
            return AddCost(cost, "sacrifice " + match.Groups["one"].Value) && AddCost(cost.Also, "sacrifice " + match.Groups["two"].Value);
        }

        /// <summary>What was revealed to pay for this. It is still in the hand, so its numbers are those of the card.</summary>
        private static CardSet RevealedCard => new CardSet("the revealed card", c => c.Paid.Where(p => p.Kind == CostKind.Reveal).Select(p => c.State.GetCard(p.Card.CardId)));

        private static readonly Regex OfRevealed = new Regex("^the revealed card's (?<stat>power|toughness|mana value)$", Options);

        private Amount ParseLastAmount(string text)
        {
            var match = OfRevealed.Match(text);
            if (match.Success && _behavior.AdditionalCost?.Reveal != null)
            {
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                return stat == "power" ? Amount.PowerOf(RevealedCard) : stat == "toughness" ? Amount.ToughnessOf(RevealedCard) : Amount.ManaValueOf(RevealedCard);
            }
            return null;
        }

        private static readonly Regex AtMostRevealed = new Regex("^its (?<stat>power|mana value) is less than or equal to (?<than>[^,]+)$", Options);

        private Condition ParseLastCondition(string text)
        {
            var match = AtMostRevealed.Match(text);
            if (match.Success)
            {
                var one = ParseExpression("its " + match.Groups["stat"].Value);
                var than = one == null ? null : ParseExpression(match.Groups["than"].Value);
                return than == null ? null : new Condition(text, c => one.Evaluate(c) <= than.Evaluate(c));
            }
            return null;
        }

        // ---------------------------------------------------------------- Lines

        private static readonly Regex FoodChain = new Regex(@"^(?<cost>Exile a creature you control): Add X mana of any one color, where X is 1 plus the exiled creature's mana value\. Spend this mana only (?<limit>[^.]+)\.$", Options);
        private static readonly Regex FromGraveyardBy = new Regex("^You may cast ~ from your graveyard by removing (?<cost>[^.]+) in addition to paying its other costs\\.$", Options);

        private static readonly Regex IsElsewhere = new Regex(@"^As long as ~ isn't on the battlefield, it's an? (?<power>\d+)/(?<toughness>\d+) (?<type>[A-Z][a-z]+) creature in addition to its other types\.$", Options);

        private static readonly Regex LikeTheTopCard = new Regex(@"^As long as the top card of your library is an? (?<what>[a-z]+ card), ~ has all activated abilities of that card\.$", Options);

        private bool TryLastLine(string line)
        {
            var top = LikeTheTopCard.Match(line);
            if (top.Success)
            {
                var noun = ParseNoun(top.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return false;
                _behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => c.Controller.Library.Take(1).Where(card => noun.Filter.Matches(card, c)) } });
                return true;
            }
            var elsewhere = IsElsewhere.Match(line);
            if (elsewhere.Success)
            {
                var type = ParseType(elsewhere.Groups["type"].Value);
                if (type == null) return false;
                _behavior.ElsewhereIs = new Modification { AddTypes = new[] { "Creature", type }, SetPower = int.Parse(elsewhere.Groups["power"].Value), SetToughness = int.Parse(elsewhere.Groups["toughness"].Value) };
                return true;
            }
            var match = FoodChain.Match(line);
            if (match.Success)
            {
                // How much it makes is only known once something is exiled, so it is no option of the automatic payment. It does not use the stack. (605.3b)
                var cost = ParseCost(match.Groups["cost"].Value);
                var restriction = ParseRestriction(match.Groups["limit"].Value);
                if (cost == null || restriction == null) return false;
                var count = new Amount("1 plus its mana value", c => 1 + c.Paid.Where(p => p.Kind == CostKind.ExilePermanent).Sum(p => p.Card.ManaValue));
                _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(line, new AddMana(count) { IsOneColor = true, Restriction = restriction })) { IsSpecialAction = true });
                return true;
            }
            match = FromGraveyardBy.Match(line);
            if (match.Success)
            {
                var cost = ParseCost("Remove " + match.Groups["cost"].Value);
                if (cost == null) return false;
                _behavior.CastingOptions.Add(new CastingOption("From the graveyard") { IsFromGraveyard = true, StaysAfterwards = true, Extra = cost });
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] LastStaticRules =
        {
            new StaticRule(@"Creatures can't attack you(?<walkers> or planeswalkers you control)? unless their controller pays (?<symbol>\{[^}]*[A-Z][^}]*\}) for each of those creatures", (p, m) =>
                m.Groups["symbol"].Value == "{X}" ? null : Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, ManaSymbol = m.Groups["symbol"].Value, OnlyToPlayers = !m.Groups["walkers"].Success })),
            new StaticRule(@"Creatures can't block unless their controller pays \{(?<n>\d+)\} for each of those creatures", (p, m) => Only(m, new RuleChange(RuleType.BlockTax) { Number = int.Parse(m.Groups["n"].Value) })),
            new StaticRule(@"~ can attack players who attacked you during their last turn as though it didn't have defender", (p, m) =>
            {
                var rule = new RuleChange(RuleType.AttacksDespiteDefender) { Player = Side.Any, Cards = new CardFilter("this") { Where = (card, c) => card == c.Source } };
                rule.OnlyPlayersWho = (state, id) => state.GetPlayer(id).AttackedInLastTurn.Contains(state.ActivePlayerId);
                return Only(m, rule);
            }),
            new StaticRule(@"All cards that aren't on the battlefield, spells, and permanents are colorless", (p, m) => new[]
            {
                Rules(m, new RuleChange(RuleType.EverythingIsColorless)),
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = new CardFilter("permanents"), Change = new Modification { SetColors = Array.Empty<ManaType>() } }
            })
        };

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex LoyaltyAgain = new Regex("^for each planeswalker you control, you may activate one of its loyalty abilities once this turn as though none of its loyalty abilities have been activated this turn$", Options);

        private Effect ParseLastSentence(string text)
        {
            // It changes the rules for the turn, so it is also about planeswalkers that come later.
            if (LoyaltyAgain.IsMatch(text)) return new ChangeRules(new[] { new StaticAbility(text) { Rule = new RuleChange(RuleType.LoyaltyOnceMore) { Player = Side.You, Cards = new CardFilter("planeswalkers", "Planeswalker") } } }, Duration.EndOfTurn);
            return null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LastPassages =
        {
            new Rule(@"Search your library for (?<what>an? [^.]+?) and cast that card without paying its mana cost\. Then shuffle\.", (p, m) =>
            {
                var noun = p.ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                return noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit ? null : new Script(c => LastScripts.SearchAndCast(c, noun.Filter));
            })
        };
    }
}

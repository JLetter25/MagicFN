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
    // Words of the sets that came out since the middle of 2025. Like the rules for seldom played cards, these are only used for lines that nothing
    // else explains. Whole lines are in OracleParser.NewSetsLines.cs, and sentences in OracleParser.NewSetsSentences.cs and OracleParser.NewSetsPassages.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] NewSetRewords = new[]
        {
            // Heroes and villains are "he", "she" and "they".
            (@"\b(if) (?:he|she) (was|wasn't|is|isn't|has|had) ", "$1 it $2 "),
            (@"\b(?:He|She)'s an? ([^.""]+?) in addition to (?:his|her) other types\b", "It's a $1 in addition to its other types"),
            (@"^(Whenever ~) become (tapped|untapped), (.+?) on them\.$", "$1 becomes $2, $3 on it."),
            (@"^(Whenever ~) become (tapped|untapped), ", "$1 becomes $2, "),

            // Preparation cards.
            (@"\b(if ~ isn't prepared,) it becomes prepared\b", "$1 ~ becomes prepared"),

            (@"^Search your library for (an? [^,.]+ card), reveal it, and put it into your hand\. If (this spell|~) was cast from a graveyard, put that card onto the battlefield instead\. Then shuffle\.$",
                "If $2 was cast from a graveyard, search your library for $1, put it onto the battlefield, then shuffle. Otherwise, search your library for $1, reveal it, put it into your hand, then shuffle."),
            // All of them are created together.
            (@"\bfor each card you've discarded this turn, create a token that's a copy of ~, except the token isn't legendary\. The tokens enter tapped and attacking\. Exile the tokens\b",
                "create X tapped and attacking tokens that are copies of ~, except they aren't legendary, where X is the number of cards you've discarded this turn. Exile those tokens"),
            (@"\byou may play the top card of your library\b", "you may play lands and cast spells from the top of your library"),
            (@"\bThe owner of ((?:up to one )?(?:other )?target [^.]+?) puts it ", "Choose $1. Its owner puts it "),
            (@"\bthe owner of ((?:up to one )?(?:other )?target [^.]+?) puts it ", "choose $1. Its owner puts it "),
            (@"^(This spell|~) costs (\{\d+\}) less to cast during your turn\.$", "$1 costs $2 less to cast if it's your turn."),
            (@"\b(Spend this mana only to cast [A-Z][a-z]+ spells) and activate abilities of ([A-Z][a-z]+ sources)\b", "$1 or activate abilities of $2"),
            (@"\b(if|as long as) there(?:'s| is) an? ([^,.""]+?) card in your graveyard\b", "$1 there are one or more $2 cards in your graveyard"),
            (@"^(Create) ([a-z]+) ([^.""]+? tokens?)\. If (?:this spell|~)'s sneak cost was paid, they enter tapped and attacking\.$",
                "If this spell's sneak cost was paid, create $2 tapped and attacking $3. Otherwise, create $2 $3."),
            (@"(?<=\bfor mana, )add an additional (?=\{)", "add "),
            (@"\b(Put a \+1/\+1 counter on ~\.) It becomes (an? [^.""]+?) in addition to its other types until end of turn\.", "$1 Until end of turn, ~ becomes $2 in addition to its other types."),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static string RewordNewSets(string line)
        {
            foreach (var (from, to) in NewSetRewords) line = from.Replace(line, to);
            return line;
        }

        // ---------------------------------------------------------------- Cards, conditions and numbers

        private static readonly Reading<CardSet>[] NewSetCards =
        {
        };

        private static readonly Reading<Condition>[] NewSetConditions =
        {
            // The price was paid as the ability was activated, so it does not matter what has become of the planeswalker.
            new Reading<Condition>("you removed (?<n>#) or more loyalty counters to activate it", (p, m) =>
            {
                var least = WordIn(m, "n");
                return new Condition(m.Value, c => c.Trigger?.Item is StackItem item && item.Ability is ActivatedAbility used &&
                    -(used.Cost.IsLoyaltyX ? -item.X : used.Cost.Loyalty ?? 0) - ActionRules.FindMoreLoyalty(c.State, c.State.GetPlayer(item.ControllerId)) >= least);
            }),
            new Reading<Condition>("that player is you", (p, m) =>
            {
                var who = p.ParsePlayers("that player");
                return who == null ? null : new Condition(m.Value, c => who.Find(c).Any(o => o.PlayerId == c.ControllerId));
            }),
            new Reading<Condition>("a creature is attacking and a creature is blocking", (p, m) => new Condition(m.Value, c => c.State.Combat is CombatState combat && combat.Attackers.Any() && combat.Attackers.Any(a => a.BlockerIds.Count > 0))),
            new Reading<Condition>("a player was dealt (?<n>#) or more combat damage this turn", (p, m) =>
            {
                var least = WordIn(m, "n");
                return new Condition(m.Value, c => c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.IsCombatDamage).GroupBy(e => e.PlayerId).Any(g => g.Sum(e => e.Amount) >= least));
            }),
        };

        private static readonly Reading<Amount>[] NewSetAmounts =
        {
        };

        // ---------------------------------------------------------------- What triggers an ability

        private static readonly Reading<List<TriggerCondition>>[] NewSetEvents =
        {
            // However many creatures get them at that moment, it triggers once.
            new Reading<List<TriggerCondition>>(@"you put one or more (?<type>[+-]\d+/[+-]\d+|[a-z]+) counters on one or more (?<cards>.+)", (p, m) =>
            {
                var type = m.Groups["type"].Value;
                return p.ParsePermanents(m.Groups["cards"].Value) is not CardFilter cards ? null : One(new TriggerCondition(TriggerType.CounterPlaced, TriggerSubject.Matching, cards)
                {
                    CounterType = type, IsOncePerMoment = true, Fits = (e, c) => e.DoneBy == c.ControllerId
                });
            }),
            new Reading<List<TriggerCondition>>("the end of combat on your turn", (p, m) => p.ParseEvent("end of combat on your turn")),
        };

        // ---------------------------------------------------------------- Costs

        private static readonly Reading<Func<Cost, bool>>[] NewSetCosts =
        {
            new Reading<Func<Cost, bool>>("get (?<n>#) poison counters", (p, m) => cost => (cost.Poison = WordIn(m, "n")) > 0),
            // "Exile any number of black cards from your graveyard with fifteen or more black mana symbols among their mana costs."
            new Reading<Func<Cost, bool>>("exile any number of (?<what>[a-z ]+ cards) from your graveyard with (?<n>#) or more (?<color>white|blue|black|red|green) mana symbols among their mana costs", (p, m) => cost =>
            {
                var (filter, least, color) = (p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options)), WordIn(m, "n"), ParseColor(m.Groups["color"].Value));
                if (filter == null || color == null || least < 1 || cost.Gathering != null) return false;
                cost.Gathering = new CostGathering($"{m.Groups["what"].Value} with {least} or more {m.Groups["color"].Value} mana symbols", CostKind.ExileFromGraveyard, filter,
                    (cards, _) => cards.Sum(o => o.Face.ManaCost?.CountSymbols(color.Value) ?? 0) >= least);
                return true;
            }),
            // Another card in the hand, and a permanent that is there as the card is discarded.
            new Reading<Func<Cost, bool>>("discard an? (?<what>[a-z ]*)card with the same name as an? (?<which>[a-z ]*permanent) you control", (p, m) => cost =>
            {
                if (cost.DiscardCount > 0 || p.ParsePileCards(m.Groups["what"].Value + "card") is not CardFilter held || p.ParsePermanents(m.Groups["which"].Value + " you control") is not CardFilter there) return false;
                cost.Discard = new CardFilter(m.Value.Substring("discard ".Length)) { Where = (card, c) => held.Matches(card, c) && c.State.Battlefield.Any(o => there.Matches(o, c) && card.HasNameOf(o)) };
                return (cost.DiscardCount = 1) == 1;
            }),
        };

        private bool? AddNewSetCost(Cost cost, string part) => ReadFrom(NewSetCosts, part) is Func<Cost, bool> add ? add(cost) : (bool?)null;

        // ---------------------------------------------------------------- What cards are like

        private static readonly Reading<Func<CardInstance, EffectContext, bool>>[] NewSetQualifiers =
        {
        };
    }
}

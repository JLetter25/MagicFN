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
    // More words of the newest sets, for the cards that are played less. See OracleParser.NewSets.cs. Whole lines, sentences and passages are in the
    // other files whose names begin with OracleParser.NewSetsMore.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] MoreNewSetRewords = new[]
        {
            (@"\beach non-([AEIOU][a-z]+) creature and each (opponent|player)\b", "each creature that isn't an $1 and each $2"),
            (@"\beach non-([A-Z][a-z]+) creature and each (opponent|player)\b", "each creature that isn't a $1 and each $2"),
            (@"\bassign (?:his|her) combat damage as though (?:he|she) weren't blocked\b", "assign its combat damage as though it weren't blocked"),
            (@"^You can't sacrifice ([A-Z][a-z]+ tokens)\.$", "$1 you control can't be sacrificed."),
            (@"\b(Whenever you) play a card from exile\b", "$1 play a land from exile or cast a spell from exile"),
            (@"\bYou may play it for as long as it remains exiled\. Mana of any type can be spent to cast a spell this way\.",
                "You may play that card for as long as it remains exiled, and you may spend mana as though it were mana of any type to cast that spell."),
            (@"\b(becomes an? [^.,""]+? with base power and toughness \d+/\d+ and) (protection from )", "$1 gains $2"),
            (@"\b(That creature can't be blocked this turn) and (has base power and toughness \d+/\d+ until end of turn)\b", "$1. It $2"),
            (@"\b(entering) the battlefield (don't cause abilities to trigger)\b", "$1 $2"),
            (@"\bShuffle your library, then mill ([a-z]+) cards\.", "Shuffle your library. Mill $1 cards."),
            (@"\bPut each ([a-z ]+? card) milled this way (onto the battlefield)\.", "Put all $1s from among the milled cards $2."),
            (@"\bAt the beginning of the next end step, return those creatures to their owner's hand\.", "Return them to their owner's hand at the beginning of the next end step."),
            (@"^Untap (one or two target creatures)\. They (each get [+-]\d+/[+-]\d+ until end of turn)\.", "$1 $2. Untap them."),
            (@"\bhas a counter on it\b", "has one or more counters on it"),
            (@"\b([Cc]reate X [^.""]+? tokens named [A-Z][a-z]+), (where X is [^.""]+)\. The tokens have ("".+?"")", "$1 with $3, $2."),
            (@"\byou and another target player each\b", "you and target opponent each"),
            (@"\bif (?:his|her) ([a-z]+ cost was paid)\b", "if its $1"),
            (@"\b(whenever|and|,) (?:he|she) (deals|gains|gets)\b", "$1 it $2"),
            (@"\bthat attacking creature\b", "that creature"),
            (@"\bit also (gains|deals|gets)\b", "it $1"),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Conditions and numbers

        private static readonly Reading<Condition>[] MoreNewSetConditions =
        {
            new Reading<Condition>("(?:that creature|that permanent|it) was cast for its (?<name>[a-z]+) cost", (p, m) =>
            {
                var name = Wording.Capitalize(m.Groups["name"].Value.ToLowerInvariant());
                return (p._scope.That ?? p._scope.It) is CardSet cards ? new Condition(m.Value, c => cards.Recall(c).Any(o => CastingOption.Includes(c.Remember(o).CastingOption, name))) : null;
            }),
            // A planeswalker or a battle that is attacked is not the player.
            new Reading<Condition>("a creature is attacking you", (p, m) => new Condition(m.Value, c => c.State.Combat?.Attackers.Any(a => a.Target.PlayerId == c.ControllerId) == true)),
        };

        private static readonly Reading<Amount>[] MoreNewSetAmounts =
        {
            // Of spells that have left the stack it counts what they were as they were cast, also the one that asks.
            new Reading<Amount>("the number of colors among permanents you control and spells you've cast this turn", (p, m) => new Amount(m.Value, c => c.Controller.Battlefield.SelectMany(o => o.Effective.Colors)
                .Concat(c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot != null).SelectMany(e => e.Snapshot.Looks.Colors)).Distinct().Count())),
            // What cannot be found counts as 0 (107.2).
            new Reading<Amount>("the difference between that spell's mana value and that nonland card's mana value", (p, m) => new Amount(m.Value, c =>
                c.Trigger?.Card == null ? 0 : Math.Abs(c.Remember(c.Trigger.Card).ManaValue - (c.Selected.Count == 0 ? 0 : c.State.GetCard(c.Selected[0]).ManaValue)))),
        };

        // ---------------------------------------------------------------- What triggers an ability

        private static readonly Reading<List<TriggerCondition>>[] MoreNewSetEvents =
        {
            new Reading<List<TriggerCondition>>("(?<who>.+?) attacks the monarch", (p, m) =>
                p.ParseEvent(m.Groups["who"].Value + " attacks a player") is List<TriggerCondition> found ? Demand(found, (e, c) => e.DoneTo is int player && c.State.MonarchId == player) : null),
            new Reading<List<TriggerCondition>>("an? (?<what>[A-Z][a-z]+) crewed by ~ this turn attacks", (p, m) =>
            {
                if (p.ParsePermanents(m.Groups["what"].Value) is not CardFilter what) return null;
                p._scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, what)
                {
                    Fits = (e, c) => c.State.History.Any(o => o.Type == TriggerType.ActivatesAbility && o.IsAboutSame(e) && o.Item?.Ability is ActivatedAbility used && used.Cost.TapPower > 0 &&
                        o.Item.PaidCards.Any(paid => paid.Kind == CostKind.Tap && paid.Card.CardId == c.Source.InstanceId && paid.Card.ZoneChangeCount == c.Source.ZoneChangeCount))
                });
            }),
            // It triggers once as blockers are declared, and also when an effect adds the blocker that makes them so many (509.3e).
            new Reading<List<TriggerCondition>>("(?<who>an? [^,]+?)(?<them> attacking (?:one of your opponents|an opponent))? becomes blocked by (?<n>#) or more creatures", (p, m) =>
            {
                var (least, onlyThem) = (WordIn(m, "n"), m.Groups["them"].Success);
                if (least < 2 || p.ParseEvent(m.Groups["who"].Value + " becomes blocked by a creature") is not List<TriggerCondition> found) return null;
                // Not one of those that block it.
                p._scope.That = p._scope.Mention(CardSet.TriggerCard);
                return Demand(found, (e, c) =>
                {
                    var attack = c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == e.Card.InstanceId);
                    if (attack == null || (onlyThem && !(attack.Target.PlayerId is int player && player != c.ControllerId))) return false;
                    return e.Moment == null ? attack.BlockerIds.Count == least : attack.BlockerIds.Count >= least && attack.BlockerIds.Last() == e.Source.InstanceId;
                });
            }),
            new Reading<List<TriggerCondition>>("you discard ~", (p, m) => One(new TriggerCondition(TriggerType.Discards, TriggerSubject.Source) { Player = Side.You })),
        };
    }
}

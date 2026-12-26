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
            (@"(?<=\. )Sacrifice those lands (at the beginning of your next end step)\.", "Sacrifice them $1."),
            (@"\b(You may cast that card without paying its mana cost if that spell's mana value is) equal to or less than\b", "$1 less than or equal to"),
            (@"\b([a-z]+ or more|the number of) differently named (lands)( you control)?\b", "$1 $2$3 with different names"),
            (@"~'s base power and toughness become (\d+/\d+)\.", "~ has base power and toughness $1."),
            (@"\b(For each opponent, choose up to one target creature that player controls\. ~ deals [^.]+?) to each of the chosen creatures\.", "$1 to each of those creatures."),
            (@"\bPut each card exiled with ~ into its owner's graveyard, then create\b", "Put all cards exiled with ~ into their owners' graveyards. Create"),
            (@"\b(becomes a copy of that creature) until ~ leaves the battlefield\.", "$1 for as long as ~ remains on the battlefield."),
            (@"\b(mana value less than or equal to) (?:his|her) power\b", "$1 ~'s power"),
            (@"\b(if ~ (?:didn't enter|entered) this turn, [a-z]+) it\b", "$1 ~"),
            // Names that stand for several people.
            (@"~ deal (?=(?:\d+|X|damage|that much|twice)\b)", "~ deals "),
            (@"\bdraw a card for each card type among\b", "draw cards equal to the number of card types among"),
            (@"\bThat nonland card (gains "".+"")", "That card $1"),
            (@"\b(Put one) (into your hand and the other into your graveyard)\.", "$1 of them $2."),
            (@"\byou may pay ((?:\{[^}]+\})+)\. If you don't, (blight [a-z0-9]+)\.", "$2 unless you pay $1."),
            (@"^For every ([a-z]+ [A-Z][a-z]+ you control), (.+? get \+\d+/\+\d+)\.$", "$2 for every $1."),
            (@"\bif ([a-z]+ or more cards) are in your graveyard\b", "if there are $1 in your graveyard"),
            (@"\bget \+1/\+0 until end of turn for each color of mana spent to cast that spell\b", "get +X/+0 until end of turn, where X is the number of colors of mana spent to cast it"),
            (@"~'s base power and toughness become (\d+/\d+) and (?:they|it) gains? ", "~ has base power and toughness $1 and gains "),
            (@"\bEach of those creatures has ("".+?"" for as long as)\b", "Each of those creatures gains $1"),
            (@"\bfor each time (?:he|she) was kicked\b", "for each time it was kicked"),
            // Names that stand for several people.
            (@"\buntil ~ leave the battlefield\b", "until ~ leaves the battlefield"),
            (@"\bwhere X is the number of times (?:he|she) was kicked\b", "where X is the number of times it was kicked"),
            (@"\bif there are ([a-z]+ or more ([a-z]+) counters) on ~, remove them\.", "if there are $1 on it, remove all $2 counters from it."),
            // The mana comes at once, so nothing can change between the two moments at which it is checked.
            (@"^Whenever (you tap [^,.]+ for mana), if (there are [^,.]+ counters on ~), (add an additional [^.]+)\.$", "As long as $2, whenever $1, $3."),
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
            new Reading<Condition>("it(?:'s not| isn't) your main phase", (p, m) => p.ParseCondition("it's your main phase")?.Not),
            new Reading<Condition>("it's a combat phase", (p, m) => new Condition(m.Value, c => c.State.Step.IsCombat())),
            new Reading<Condition>("that card is still on top of your library", (p, m) => (p._scope.That ?? p._scope.It) is CardSet cards
                ? new Condition(m.Value, c => c.Controller.Library.FirstOrDefault() is CardInstance top && cards.Find(c).Contains(top)) : null),
            // Of the turn right before this one, whoever's it was. All players are asked, also those who have left since.
            new Reading<Condition>("an opponent was dealt noncombat damage last turn", (p, m) =>
                new Condition(m.Value, c => c.State.PastTurns.LastOrDefault().Events?.Any(e => e.Type == TriggerType.PlayerIsDealtDamage && !e.IsCombatDamage && e.PlayerId != c.ControllerId) == true)),
            new Reading<Condition>("you put (?:a counter|one or more counters) on ~ this turn", (p, m) =>
                new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.CounterPlaced && e.DoneBy == c.ControllerId && c.HappenedToSource(e)))),
            // As it was right before it left the battlefield, if it did.
            new Reading<Condition>("(?:it|that creature) wasn't attacking", (p, m) =>
                (p._scope.That ?? p._scope.It) is CardSet cards ? new Condition(m.Value, c => cards.Recall(c).Any(o => c.Remember(o).Attacks.IsNone)) : null),
            new Reading<Condition>("~ dealt damage to (?:it|that creature) this turn", (p, m) => (p._scope.That ?? p._scope.It) is CardSet cards && cards.Text != CardSet.Source.Text
                ? new Condition(m.Value, c => cards.Recall(c).Any(o => c.State.History.Any(e => e.Type == TriggerType.IsDealtDamage && c.WasDoneBySource(e) && c.HappenedTo(o, e)))) : null),
            new Reading<Condition>("~ didn't enter this turn", (p, m) => p.ParseCondition("~ entered this turn")?.Not),
            // What attacked counts as it was then, whatever has become of it since.
            new Reading<Condition>(@"you attacked with (?<n>#) or more (?<what>[^.,]+?) this turn", (p, m) =>
            {
                var (least, what) = (WordIn(m, "n"), p.ParsePermanents(m.Groups["what"].Value));
                return least < 1 || what == null ? null : new Condition(m.Value, c => c.State.History.Where(e => e.Type == TriggerType.Attacks && e.Card != null && e.Snapshot.ControllerId == c.ControllerId && what.MatchesSnapshot(e.Snapshot, c))
                    .Select(e => (e.Snapshot.CardId, e.Snapshot.ZoneChangeCount)).Distinct().Count() >= least);
            }),
            new Reading<Condition>("you've activated a loyalty ability this turn", (p, m) =>
                new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.ActivatesAbility && e.PlayerId == c.ControllerId && IsLoyaltyAbility(e)))),
            // Of creatures that have left meanwhile it counts what they were then.
            new Reading<Condition>("any of those creatures have power or toughness equal to the chosen number", (p, m) => !p._choosesNumber ? null : new Condition(m.Value, c =>
                int.TryParse(c.ChosenType, out var number) && c.Trigger?.Moment is List<AttackingCreature> attack &&
                attack.Where(a => a.Target.PlayerId != null && a.Target.PlayerId == c.Trigger.DoneTo).Select(a => c.Remember(c.State.GetCard(a.CardId))).Any(o => o.Power == number || o.Toughness == number))),
        };

        private static readonly Reading<Amount>[] MoreNewSetAmounts =
        {
            // Of spells that have left the stack it counts what they were as they were cast, also the one that asks.
            new Reading<Amount>("the number of colors among permanents you control and spells you've cast this turn", (p, m) => new Amount(m.Value, c => c.Controller.Battlefield.SelectMany(o => o.Effective.Colors)
                .Concat(c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot != null).SelectMany(e => e.Snapshot.Looks.Colors)).Distinct().Count())),
            // All nine card types count, but no supertypes.
            new Reading<Amount>("the number of card types among spells you've cast this turn", (p, m) => new Amount(m.Value, c => c.State.History
                .Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot != null).SelectMany(e => CardTypes.Where(e.Snapshot.Looks.HasType)).Distinct().Count())),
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
                    return e.Moment is DeclareBlockers ? attack.BlockerIds.Count >= least && attack.BlockerIds.Last() == e.Source.InstanceId : attack.BlockerIds.Count == least;
                });
            }),
            new Reading<List<TriggerCondition>>("the beginning of combat on each player's turn", (p, m) =>
            {
                var found = p.ParseEvent("the beginning of each combat");
                p._scope.ThatPlayer = new PlayerSet("that player", c => new[] { c.State.GetPlayer(c.State.ActivePlayerId) });
                return found;
            }),
            new Reading<List<TriggerCondition>>(@"you cast a spell with power, toughness, or mana value (?<n>\d+)", (p, m) =>
            {
                var n = int.Parse(m.Groups["n"].Value);
                return p.DemandOfSpell("you cast a spell", (e, _) => e.Card != null && (e.Card.ManaValue == n || (e.Card.IsCreature && (e.Card.Power == n || e.Card.Toughness == n))));
            }),
            new Reading<List<TriggerCondition>>("you discard ~", (p, m) => One(new TriggerCondition(TriggerType.Discards, TriggerSubject.Source) { Player = Side.You })),
            new Reading<List<TriggerCondition>>("(?<who>~|equipped creature|enchanted creature) deals damage to an? (?<what>[a-z ]*creature|[A-Z][a-z]+)", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter what)) return null;
                var isAttached = m.Groups["who"].Value != "~";
                p._scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.IsDealtDamage)
                {
                    IsForEachSource = true, Fits = (e, c) => e.Card.IsCreature && e.Source != null && (isAttached ? e.Source.InstanceId == c.Source.AttachedToId : e.Source == c.Source) && what.Matches(e.Card, c)
                });
            }),
            new Reading<List<TriggerCondition>>("you attack with exactly (?<n>one|two|three) (?<what>creatures?)", (p, m) =>
            {
                var (n, what) = (WordIn(m, "n"), p.ParsePermanents(m.Groups["what"].Value));
                if (n < 1 || what == null) return null;
                p._scope.Those = p._scope.Mention(Together("those creatures", ZoneType.Battlefield, c => FindTogether(c, TriggerType.Attacks, what)));
                return One(new TriggerCondition(TriggerType.Attacks) { Player = Side.You, Fits = (_, c) => c.State.Combat?.Attackers.Count == n });
            }),
            // Once for each of these libraries, however many cards it were.
            new Reading<List<TriggerCondition>>("a spell or ability you control causes one or more cards to be exiled from an opponent's library", (p, m) =>
            {
                p._scope.ThatPlayer = PlayerSet.TriggerPlayer;
                p._scope.Those = p._scope.Mention(Together("those cards", ZoneType.Exile, c => FindTogether(c, TriggerType.PutIntoExile, null).Where(e => e.CameFrom == ZoneType.Library && e.PlayerId == c.Trigger.PlayerId)));
                return One(new TriggerCondition(TriggerType.PutIntoExile)
                {
                    Player = Side.Opponent, IsOncePerMoment = true, IsOncePerPlayer = true, Fits = (e, c) => e.CameFrom == ZoneType.Library && c.State.Resolving?.ControllerId == c.ControllerId
                });
            }),
        };
    }
}

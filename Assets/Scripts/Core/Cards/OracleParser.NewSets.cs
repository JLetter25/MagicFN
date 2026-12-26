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
    // Words of the sets that came out since the middle of 2025. They are only used for lines that nothing else explains, also not the rules for
    // seldom played cards, so they cannot change a card that works (_isLast). Whole lines are in OracleParser.NewSetsLines.cs, and sentences in
    // OracleParser.NewSetsSentences.cs and OracleParser.NewSetsPassages.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] NewSetRewords = new[]
        {
            // Heroes and villains are "he", "she" and "they".
            (@"\b(if) (?:he|she) (was|wasn't|is|isn't|has|had) ", "$1 it $2 "),
            (@"\b(?:He|She)'s an? ([^.""]+?) in addition to (?:his|her|its) other types\b", "It's a $1 in addition to its other types"),
            (@"\b(until (?:end of turn|your next turn), )(?:he|she) (becomes|gains|gets|has) ", "$1it $2 "),
            (@"^(Whenever ~) become (tapped|untapped), (.+?) on them\.$", "$1 becomes $2, $3 on it."),
            (@"^(Whenever ~) become (tapped|untapped), ", "$1 becomes $2, "),

            // Preparation cards.
            (@"\b(if ~ isn't prepared,) it becomes prepared\b", "$1 ~ becomes prepared"),

            (@"^Search your library for (an? [^,.]+ card), reveal it, and put it into your hand\. If (this spell|~) was cast from a graveyard, put that card onto the battlefield instead\. Then shuffle\.$",
                "If $2 was cast from a graveyard, search your library for $1, put it onto the battlefield, then shuffle. Otherwise, search your library for $1, reveal it, put it into your hand, then shuffle."),
            (@"\bif you cast (?:him|her)\b", "if you cast it"),
            (@"\b([Ee]xile an? [a-z ]*?card(?: with mana value [^,.]+?)?) from your graveyard at random\.", "$1 at random from your graveyard."),
            // All of them are created together.
            (@"\bfor each card you've discarded this turn, create a token that's a copy of ~, except the token isn't legendary\. The tokens enter tapped and attacking\. Exile the tokens\b",
                "create X tapped and attacking tokens that are copies of ~, except they aren't legendary, where X is the number of cards you've discarded this turn. Exile those tokens"),
            (@"\byou may play the top card of your library\b", "you may play lands and cast spells from the top of your library"),
            (@"\bThe owner of ((?:up to one )?(?:other )?target [^.]+?) puts it (?!on their choice)", "Choose $1. Its owner puts it "),
            (@"\bthe owner of ((?:up to one )?(?:other )?target [^.]+?) puts it (?!on their choice)", "choose $1. Its owner puts it "),
            (@"^(This spell|~) costs (\{\d+\}) less to cast during your turn\.$", "$1 costs $2 less to cast if it's your turn."),
            (@"\b(Spend this mana only to cast [A-Z][a-z]+ spells) and activate abilities of ([A-Z][a-z]+ sources)\b", "$1 or activate abilities of $2"),
            (@"\b(if|as long as) there(?:'s| is) an? ([^,.""]+?) card in your graveyard\b", "$1 there are one or more $2 cards in your graveyard"),
            (@"^(Create) ([a-z]+) ([^.""]+? tokens?)\. If (?:this spell|~)'s sneak cost was paid, they enter tapped and attacking\.$",
                "If ~'s sneak cost was paid, create $2 tapped and attacking $3. Otherwise, create $2 $3."),
            (@"(?<=\bfor mana(?: this turn)?, )add an additional (?=\{)", "add "),
            (@"^(Target creature you control) and (target creature an opponent controls) each gain ([a-z ]+ until end of turn)\.", "$1 gains $3. $2 gains $3."),
            (@"\bAn opponent chooses one of the piles\.", "An opponent chooses one of those piles."),
            (@"\bmill cards equal to (its power)\b", "mill X cards, where X is $1"),
            (@"\b(on|from) (?:him|her)\b(?=[.,])", "$1 ~"),
            (@"\bChoose (target creature you control)\. Until end of turn, (all damage that would be dealt to you and creatures you control is dealt to )the chosen creature instead ?\.", "Until end of turn, $2$1 instead."),
            (@"^Until end of turn, creatures you control get (\+\d+/\+\d+) and gain ([a-z]+) and ("".+"")$", "Creatures you control get $1 and gain $2 until end of turn. Until end of turn, creatures you control gain $3"),
            (@"\bcast a card (exiled with ~ without paying its mana cost)", "cast a spell from among cards $1"),
            (@"\bChoose a color\. Add one mana of that color for each different power among creatures you control\.", "Choose a color. Add an amount of mana of that color equal to the number of different powers among creatures you control."),
            (@"\bChoose a color\. Add one mana of that color for each ([a-z]+) counter on ~\.", "Choose a color. Add an amount of mana of that color equal to the number of $1 counters on ~."),
            (@"\b(If you don't, you may cast the exiled )nonland (card until end of turn)\b", "$1$2"),
            (@"(?<=\byou may discard a card\. If you do, put (?:an?|two|three) [+-]\d/[+-]\d counters? on )it\b", "~"),
            (@"^(Whenever ~ [^,.]+, you may remove a counter from) it\.", "$1 ~."),
            (@"\bShe's a land named ([A-Z][a-z]+)\. (?:She|it) gains ", "It's a land named $1. It gains "),
            (@"\b(If (?:this spell|~) was cast using teamwork, it) also (deals )", "$1 $2"),
            (@"^Put onto the battlefield under your control (all [^.]+?)\. They are ", "Put $1 onto the battlefield under your control. They're "),
            (@"\b(if it had counters on it, put )those (counters on )", "$1its $2"),
            (@"\b(if ~ is in your graveyard, (?:you may )?return )(?:it|~) (to the battlefield tapped and attacking)\b", "$1~ from your graveyard $2"),
            (@"\b(search your hand and/or library for an? [^.]+? card) and put it onto the battlefield\. If you search your library this way, shuffle\.", "$1, put it onto the battlefield, and if you search your library this way, shuffle."),
            (@"\b(put an? [^ ]+ counter on ~\.) If (it has [^.,]+? counters on it), sacrifice it\. If you do, ", "$1 Then if $2, sacrifice it. If you do, "),
            (@"^(III — )?(Target creature you control) gets \+1/\+1 until end of turn for each card in your hand and can't be blocked this turn\.", "$1$2 gets +X/+X until end of turn, where X is the number of cards in your hand. It can't be blocked this turn."),
            (@"\bWhen the creature an opponent controls dies this turn\b", "When that creature dies this turn"),
            (@"^(~ doesn't untap during your untap step) unless you have an enduring story\.$", "As long as you don't have an enduring story, $1."),
            (@"\bDraw cards equal to (the greatest [a-z ]+)\. You lose life equal to the number of cards drawn this way\.", "Draw X cards, where X is $1. You lose 1 life for each card drawn this way."),
            (@"\b(Put a \+1/\+1 counter on ~\.) It becomes (an? [^.""]+?) in addition to its other types until end of turn\.", "$1 Until end of turn, ~ becomes $2 in addition to its other types."),
            (@"\bWhenever a creature blocks (this creature|~), that creature ", "Whenever $1 becomes blocked by a creature, that creature "),
            (@"^Each Equipment you control has living weapon\.$", "Equipment you control have \"When this Equipment enters, create a 0/0 black Phyrexian Germ creature token, then attach this Equipment to it.\""),
            (@"^(Whenever ~) attack or block, ", "$1 attacks or blocks, "),
            (@"\bexcept (they're \d+/\d+) and (they aren't legendary)\b", "except $2 and $1"),
            (@"\b((?:up to one )?(?:other )?target [a-z ]+?)'s owner puts it (?=into their library (?:second|third) from the top or on the bottom)", "choose $1. Its owner puts it "),
            (@"\bYou mill a card for each ([a-z]+) vote, then (?=~ deals )", "You mill X cards, where X is the number of $1 votes. "),
            (@"\bExile the top card of your library for each ([a-z]+) vote\. Until the end of your next turn, you may play the exiled cards\.", "Exile the top X cards of your library, where X is the number of $1 votes. Until the end of your next turn, you may play those cards."),
            (@"\b(Put (?:a|two|three) time counters? on) that card\.", "$1 it."),
            // "Her power" has become "it power" before.
            (@"\bequal to it power\b", "equal to ~'s power"),
            (@"\b(up to one target [a-z ]+?) that player controls (with mana value \d+ or (?:greater|less))(?=[.,])", "$1 $2 that player controls"),
            (@"\bYou may play them without paying their mana costs for as long as they remain exiled\.", "You may play those cards for as long as they remain exiled without paying their mana costs."),
            (@"\bput ~'s counters on that token\b", "put its counters on that token"),
            (@"\battach ~ to the amassed Army\b", "attach ~ to that Army"),
            (@", then choose a card exiled this way\.", ". Choose one of them."),
            (@"\bIf you discard an? ([a-z]+) card this way, put it from your graveyard onto the battlefield( tapped)?\.", "If a $1 card is discarded this way, return it from your graveyard to the battlefield$2."),
            (@"^(When you cast ~ while [^,]+, copy) ~\. You may choose a new target for the copy\.", "$1 it. You may choose new targets for the copy."),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private Effect ParseNewSetSentence(string text) => _isLast ? Apply(NewSetSentences, text) ?? Apply(MoreNewSetSentences, text) : null;

        private static string RewordNewSets(string line)
        {
            foreach (var (from, to) in NewSetRewords.Concat(MoreNewSetRewords)) line = from.Replace(line, to);
            return line;
        }

        // ---------------------------------------------------------------- Cards, conditions and numbers

        private static readonly Reading<CardSet>[] NewSetCards =
        {
        };

        private static readonly Reading<Condition>[] NewSetConditions =
        {
            new Reading<Condition>("you don't have (?<what>an? .+)", (p, m) => p.ParseCondition("you have " + m.Groups["what"].Value)?.Not),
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
            // The controller as it died counts, and tokens die as well.
            new Reading<Condition>("a creature died under an opponent's control this turn", (p, m) =>
                new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.Dies && e.Snapshot?.Looks.HasType("Creature") == true && e.Snapshot.ControllerId != c.ControllerId))),
            new Reading<Condition>("one or more cards were put into exile this turn", (p, m) => new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.PutIntoExile))),
            // Everything that began the game in the deck, with the commander (702.139b), wherever it is now.
            new Reading<Condition>(@"you had (?<n>\d+) or more cards in your starting deck", (p, m) =>
            {
                var least = int.Parse(m.Groups["n"].Value);
                return new Condition(m.Value, c => c.State.Cards.Count(o => o.OwnerId == c.ControllerId && !o.IsToken && !o.IsCompanion && !o.IsEmblem) >= least);
            }),
            new Reading<Condition>("a player was dealt (?<n>#) or more combat damage this turn", (p, m) =>
            {
                var least = WordIn(m, "n");
                return new Condition(m.Value, c => c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.IsCombatDamage).GroupBy(e => e.PlayerId).Any(g => g.Sum(e => e.Amount) >= least));
            }),
            new Reading<Condition>("you've (?<one>scried|surveilled)(?: or (?<two>scried|surveilled))? this turn", (p, m) =>
            {
                var words = m.Value.ToLowerInvariant();
                return new Condition(m.Value, c => c.State.History.Any(e => e.PlayerId == c.ControllerId && (e.Type == TriggerType.Scries && words.Contains("scried") || e.Type == TriggerType.Surveils && words.Contains("surveilled"))));
            }),
            // Also of a spell that was countered just now. What it cost to cast does not matter, only what was really spent.
            new Reading<Condition>("the amount of mana spent to cast that spell was less than its mana value", (p, m) => (p._scope.That ?? p._scope.It) is CardSet spell && spell.Text != CardSet.TriggerCard.Text
                ? new Condition(m.Value, c => spell.Recall(c).Any(o => c.CountManaSpent(o) < c.Remember(o).ManaValue)) : null),
            // An attack on a planeswalker or a battle is not one on its controller.
            new Reading<Condition>("a player attacked you during their last turn", (p, m) => new Condition(m.Value, c => c.State.Players.Any(o => o.PlayerId != c.ControllerId &&
                c.State.PastTurns.LastOrDefault(t => t.PlayerId == o.PlayerId).Events?.Any(e => e.Type == TriggerType.Attacks && e.Card != null && e.Snapshot.Attacks.PlayerId == c.ControllerId) == true))),
            new Reading<Condition>("(?:that creature|that permanent|it) (?<was>was|wasn't) dealt damage this turn", (p, m) =>
            {
                var isNot = m.Groups["was"].Value.Length > 3;
                return (p._scope.That ?? p._scope.It) is CardSet cards ? new Condition(m.Value, c => cards.Recall(c).Any(o => c.State.History.Any(e => e.Type == TriggerType.IsDealtDamage && c.HappenedTo(o, e))) != isNot) : null;
            }),
            new Reading<Condition>("~ wasn't cast from your hand", (p, m) => p._isSpell ? p.ParseCondition("~ was cast from your hand")?.Not : null),
        };

        private static readonly Reading<Amount>[] NewSetAmounts =
        {
            new Reading<Amount>("the number of opponents who control more (?<what>[^,.]+?) than you", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is not CardFilter what ? null : new Amount(m.Value, c =>
                {
                    int Count(PlayerState o) => o.Battlefield.Count(card => what.Matches(card, c));
                    return PlayerSet.Opponents.Find(c).Count(o => Count(o) > Count(c.Controller));
                })),
            new Reading<Amount>("the number of different powers among (?<what>[^,.]+)", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is not CardFilter what ? null : new Amount(m.Value, c => what.FindIn(ZoneType.Battlefield, c).Select(o => o.Power).Distinct().Count())),
            new Reading<Amount>("the number of counters? removed this way", (p, m) => Amount.ThatMany),
            new Reading<Amount>("the number of players? who discarded a card this turn", (p, m) =>
                new Amount(m.Value, c => c.State.History.Where(e => e.Type == TriggerType.Discards).Select(e => e.PlayerId).Distinct().Count())),
            // Cards that have left the graveyard since then count as well.
            new Reading<Amount>("the number of cards that were put into (?<who>target (?:player|opponent))'s graveyard from their library this turn", (p, m) => p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who
                ? new Amount(m.Value, c => who.Find(c).Sum(o => c.State.History.Count(e => e.Type == TriggerType.PutIntoGraveyard && e.CameFrom == ZoneType.Library && e.PlayerId == o.PlayerId))) : null),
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
                    CounterType = type, IsOncePerMoment = true, IsOnceForAllPlayers = true, Fits = (e, c) => e.DoneBy == c.ControllerId
                });
            }),
            new Reading<List<TriggerCondition>>("the end of combat on your turn", (p, m) => p.ParseEvent("end of combat on your turn")),
            // Two commanders that attack together set it off once (702.124e).
            new Reading<List<TriggerCondition>>("you attack with your commander", (p, m) => One(new TriggerCondition(TriggerType.Attacks)
            {
                Player = Side.You, Fits = (_, c) => c.State.Combat?.Attackers.Select(a => c.State.GetCard(a.CardId)).Any(o => o.IsCommander && o.OwnerId == c.ControllerId) == true
            })),
            new Reading<List<TriggerCondition>>("you cast ~ while (?<if>.+)", (p, m) =>
            {
                // It only has to be so as the ability triggers, unlike with "if" (603.4).
                var found = p._isSpell ? p.ParseEvent("you cast ~") : null;
                return found != null && p.ParseCondition(m.Groups["if"].Value) is Condition condition ? Demand(found, (_, c) => condition.IsMet(c)) : null;
            }),
            // One event, so a spell that is both sets it off once.
            new Reading<List<TriggerCondition>>("you cast (?<one>an? [^,]+? spell) or a spell that targets an? (?<what>[^,]+)", (p, m) =>
            {
                var (kind, what) = (p.ParseSpells(m.Groups["one"].Value)?.Filter, p.ParsePermanents(m.Groups["what"].Value));
                return kind == null || what == null ? null : Demand(p.ParseEvent("you cast a spell"), (e, c) => kind.Matches(e.Card, c) ||
                    e.Item?.Targets.Any(t => t.CardId is int id && c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && what.Matches(card, c)) == true);
            }),
            new Reading<List<TriggerCondition>>("one or more cards are put into a library from anywhere", (p, m) => One(new TriggerCondition(TriggerType.PutIntoLibrary) { IsOncePerMoment = true, IsOnceForAllPlayers = true })),
            // No other creature is declared as an attacker of that player. Others may attack other players (506.6).
            new Reading<List<TriggerCondition>>("(?<who>an? [^,]+?) attacks a player alone", (p, m) => Demand(p.ParseEvent(m.Groups["who"].Value + " attacks a player"),
                (e, _) => e.DoneTo is int player && e.Moment is List<AttackingCreature> attackers && attackers.Count(a => a.Target.PlayerId == player) == 1)),
            new Reading<List<TriggerCondition>>("one or more opponents are dealt noncombat damage", (p, m) =>
                One(new TriggerCondition(TriggerType.PlayerIsDealtDamage) { Player = Side.Opponent, IsOncePerMoment = true, IsOnceForAllPlayers = true, Fits = (e, _) => !e.IsCombatDamage })),
            // Everything is still where it was when the event is told, so creatures that die together are compared with each other.
            new Reading<List<TriggerCondition>>("a creature an opponent controls with the greatest power among creatures that player controls dies", (p, m) =>
            {
                p._scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Dies, TriggerSubject.Matching, new CardFilter("creature an opponent controls", "Creature") { Side = Side.Opponent })
                {
                    Fits = (e, c) => !c.State.Battlefield.Any(o => o.IsCreature && o.ControllerId == e.Snapshot.ControllerId && o.Power > e.Snapshot.Power)
                });
            }),
            new Reading<List<TriggerCondition>>("(?<who>an opponent|you|a player) activates? a loyalty ability", (p, m) =>
            {
                p._scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.ActivatesAbility) { Player = ParseSide(m.Groups["who"].Value), Fits = (e, _) => IsLoyaltyAbility(e) });
            }),
            // That is the copy that a prepared creature lets its controller cast (723.3).
            new Reading<List<TriggerCondition>>("you cast a prepared spell", (p, m) =>
                Demand(p.ParseEvent("you cast a spell"), (e, _) => e.Card.OnlyFace == 1 && e.Card.Definition.Layout == "prepare")),
        };

        // ---------------------------------------------------------------- Costs

        private static readonly Reading<Func<Cost, bool>>[] NewSetCosts =
        {
            new Reading<Func<Cost, bool>>("get (?<n>#) poison counters", (p, m) => cost => (cost.Poison = WordIn(m, "n")) > 0),
            new Reading<Func<Cost, bool>>("behold (?<n>two|three|four) (?<type>[A-Z][a-z]+)", (p, m) => cost =>
            {
                if (cost.Reveal != null || ParseType(m.Groups["type"].Value) is not string type) return false;
                (cost.Reveal, cost.RevealCount, cost.IsBeheld) = (new CardFilter(type, type), WordIn(m, "n"), true);
                return true;
            }),
            new Reading<Func<Cost, bool>>("behold an? (?<type>[A-Z][a-z]+) creature", (p, m) => cost =>
            {
                if (cost.Reveal != null || ParseType(m.Groups["type"].Value) is not string type) return false;
                (cost.Reveal, cost.RevealCount, cost.IsBeheld) = (new CardFilter(type + " creature", type) { Where = (card, _) => card.Effective.HasType("Creature") }, 1, true);
                return true;
            }),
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

        private bool? AddNewSetCost(Cost cost, string part) => ReadLast(NewSetCosts, part) is Func<Cost, bool> add ? add(cost) : (bool?)null;

        // ---------------------------------------------------------------- Later

        /// <summary>
        /// A delayed ability about certain cards. What it targets is chosen when it triggers, and not by the spell or ability that sets it up (603.7, 603.3d).
        /// </summary>
        private Effect WatchWithTargets(string text, CardSet cards, TriggerType type, string then, Duration lasts, bool isRepeated, Func<TriggerEvent, EffectContext, bool> fits = null)
        {
            if (cards == null) return null;
            var before = _scope;
            _scope = before.Copy();
            _scope.Targets = new List<TargetSpec>();
            _scope.Mention(CardSet.TriggerCard);
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            _scope.ThatMuch = type == TriggerType.DealsCombatDamage ? Amount.FromTrigger : null;
            var effect = ParseEffect(Wording.Capitalize(then.TrimEnd('.')) + ".");
            var targets = _scope.Targets.ToArray();
            _scope = before;
            return effect == null ? null : new SetUpTrigger(Wording.Capitalize(text), new TriggerCondition(type) { OnlyToPlayers = type == TriggerType.DealsCombatDamage, Fits = fits }, effect)
            {
                Cards = cards, IsRepeated = isRepeated, Lasts = lasts, Targets = targets
            };
        }

        /// <summary>
        /// "Exile target creature with mana value 3 or less. If this spell was cast using teamwork, instead exile target creature": there is one target, and what
        /// it can be depends on how the spell is cast, which is decided before (601.2b, 601.2c).
        /// </summary>
        private CardSet AddTeamTarget(string few, string many)
        {
            var index = _scope.Targets.Count;
            if (ParseCards(few) == null || _scope.Targets.Count != index + 1) return null;
            var limited = _scope.Targets[index];
            _scope.Targets.RemoveAt(index);
            if (ParseCards(many) == null || _scope.Targets.Count != index + 1) return null;
            var any = _scope.Targets[index];
            if (limited.Zone != any.Zone || limited.Cards == null || any.Cards == null) return null;
            var isTeam = Condition.CastWith("Teamwork");
            _scope.Targets[index] = any.Narrow(new CardFilter(limited.Cards.Text) { Where = (card, c) => isTeam.IsMet(c) || limited.Cards.Matches(card, c) });
            return _scope.Mention(CardSet.Target(index));
        }

        // ---------------------------------------------------------------- What cards are like

        private static readonly Reading<Func<CardInstance, EffectContext, bool>>[] NewSetQualifiers =
        {
            // Zero is even.
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) with mana value of the chosen quality", (p, m) => (card, c) =>
                c.Source.ChosenType is string half && card.ManaValue % 2 == (half == OddAndEven[0] ? 1 : 0)),
            // Whoever controls the Equipment.
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) with an? (?<what>[A-Z][a-z]+) attached to (?:it|them)", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter what ? (card, c) => c.State.Battlefield.Any(o => o.AttachedToId == card.InstanceId && what.Matches(o, c)) : null),
        };
    }
}

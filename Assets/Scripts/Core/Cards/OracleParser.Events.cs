using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Whole families of events. They are put together from parts: who, what they do, to whom, from where and when.
    // They are only tried when nothing else knows the text.
    internal sealed partial class OracleParser
    {
#pragma warning disable UAL0010, UAL0013 // Tables that never change.
        private const string EventVerbs = "enters?|attacks?|dies?|casts?|plays?|draws?|discards?|sacrifices?|mills?|scry|surveil|gains?|loses?|leaves?|becomes?|transforms?|deals?|fights?|blocks?|explores?|taps?|phases? (?:in|out)|creates?|copy|copies|cycles?|is|are";
        private static readonly Regex StartsWithVerb = new Regex($@"^(?:{EventVerbs})\b", Options);
        private static readonly Regex FindVerb = new Regex($@" (?:{EventVerbs})\b", Options);

        private static readonly Regex PlayerAttacks = new Regex(@"^(?<who>you|an opponent|a player|another player) attacks?(?: (?<whom>a player|you|an opponent|another opponent|one or more of your opponents))?(?<walker>(?: and/or one or more| or an?) planeswalkers? (?:you|they) control)?" +
            @"(?: with (?:creatures with total power (?<total>\d+) or greater|(?<n>[a-z]+) or more (?<what>.+)))?$", Options);
        private static readonly Regex CreatureAttacks = new Regex(@"^(?:(?<group>[a-z]+) or more )?(?<who>.+?) attacks?(?: (?<whom>a player|you|an opponent|one or more players|one or more of your opponents|the player with the most life or tied for most life)(?<limit> (?:who|with) .+?)?)?(?<walker> or a planeswalker (?:you|they) control)?(?<unblocked> and (?:isn't|aren't) blocked)?$", Options);
        private static readonly Regex DamageToPlayers = new Regex(@"^(?:(?<group>one or more) )?(?<who>.+?) deals? (?<kind>combat |noncombat )?damage to (?<whom>you|a player|an opponent|one or more players|one or more of your opponents|your opponents)(?<limit> (?:who|with) .+)?$", Options);
        private static readonly Regex PlayersDamaged = new Regex("^(?<who>you're|your opponents are|an opponent is|a player is) dealt (?<kind>combat |noncombat )?damage$", Options);
        private static readonly Regex DiscardsCards = new Regex("^(?<who>you|an opponent|a player|another player) (?<does>discard|mill)s? (?<n>one or more|an?|another) (?<what>.*?)cards?$", Options);
        private static readonly Regex MilledCards = new Regex("^one or more (?<what>.*?)cards are milled$", Options);
        private static readonly Regex ToAnyGraveyard = new Regex("^(?<group>one or more |an?(?:other)? )(?<what>.+?) (?:is|are) put into (?<whose>your|an opponent's|a) graveyard(?: from (?<from>the battlefield|(?:your|their|a) library|anywhere)(?<except> other than the battlefield)?)?$", Options);
        private static readonly Regex LeavesAnyGraveyard = new Regex("^(?<group>one or more |an? )(?<what>.+? cards?) leaves? (?<whose>your|an opponent's|a) graveyard$", Options);
        private static readonly Regex SpellFrom = new Regex("^(?<rest>.+ casts? .+?) from (?<zone>(?:your|their) hand|exile|(?:your|their|a) graveyard|anywhere other than (?:your|their) hand|(?:your|their) library)$", Options);
        private static readonly Regex SpellAt = new Regex("^(?<rest>.+ casts? .+?) that targets? (?<only>only )?(?<single>a single )?(?<what>.+)$", Options);
        private static readonly Regex PlaysOrCasts = new Regex("^(?<who>you|an opponent|a player) plays? (?<land>an? (?:[a-z]+ )?land)(?<first> from .+?)? or casts? (?<spell>.+?)(?<from> from .+)?$", Options);
        private static readonly Regex PlaysLandFrom = new Regex("^(?<who>you|an opponent|a player) plays? (?:an?|another) (?<what>(?:[a-z]+ )?land)(?: from (?<zone>exile|(?:your|their) graveyard|anywhere other than (?:your|their) hand))?$", Options);
        private static readonly Regex EntersFrom = new Regex("^(?<rest>.+ enters?(?: under your control)?) from (?<zone>your hand|exile|your graveyard|a graveyard|anywhere other than your hand)$", Options);
        private static readonly Regex Battalion = new Regex("^(?<who>~|equipped creature) and at least (?<n>[a-z]+) other creatures? attack$", Options);
        private static readonly Regex CounterOnto = new Regex(@"^(?:(?<you>you put) an? (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counter|an? (?<type>[+-]1/[+-]1|[a-z]+) counter is put) on (?<who>.+)$", Options);
        private static readonly Regex CounterOff = new Regex(@"^an? (?<type>[+-]1/[+-]1|[a-z]+) counter is removed from (?<who>.+)$", Options);
        private static readonly Regex MoreSteps = new Regex("^(?:the beginning of (?:each of (?<your>your) postcombat main phases|combat on (?<opponent>each opponent's) turn|each (?<opponent>other player's) (?<step>upkeep|draw step|end step))|(?<end>end of combat)(?<your> on your turn)?)$", Options);
        private static readonly Regex Aimed = new Regex("^(?<who>.+?) becomes? the target of (?<what>a spell or ability|an ability|an activated ability|an activated or triggered ability|a spell)(?: (?<by>you control|an opponent controls))?$", Options);
        private static readonly Regex DealtDamageBefore = new Regex("^(?<who>.+? creature)(?:(?<this> this turn)? dealt damage| dealt damage)(?: this turn)? by (?<by>~|equipped creature|enchanted creature)(?: this turn)? dies$", Options);
        private static readonly Regex Explores = new Regex("^(?<who>.+?) explores?(?: an? (?<what>.*card))?$", Options);
        private static readonly Regex CreatesTokens = new Regex("^you create (?<n>one or more|an?) (?<what>.*tokens?)$", Options);
        private static readonly Regex Transforms = new Regex("^(?<who>.+?) transforms(?<into> into ~)?$", Options);
        private static readonly Regex Phases = new Regex("^(?<group>one or more )?(?<who>.+?) phases? (?<how>in|out)$", Options);
        private static readonly Regex BlocksCreature = new Regex("^(?<who>.+?) (?<how>becomes blocked by|blocks) (?<whom>an? .+)$", Options);
        private static readonly Regex HoldsState = new Regex(@"^(?:~ has|there are) .+ counters on (?:it|~)$|^you control (?:no|[a-z]+ or more) .+$|^you have (?:no cards in hand|[a-z0-9]+ or (?:more|less) life)$", Options);
#pragma warning restore UAL0010, UAL0013

        private List<TriggerCondition> ParseEventFamily(string text)
        {
            text = Regex.Replace(text, "^~ (?=enter$|attack$|enter | attack )", "~ ", Options);
            if (ParseTruceEvent(text) is List<TriggerCondition> truce) return truce;
            if (ParseEnchantedPlayerEvent(text) is List<TriggerCondition> cursed) return cursed;
            if (Regex.IsMatch(text, "^~ (?:enter|attack|die)$", Options)) return ParseEvent(text + "s");
            var simpler = Regex.Replace(Regex.Replace(text, "(?:another )one of your opponents", "another opponent", Options), "one of your opponents", "an opponent", Options);
            if (simpler != text) return ParseEvent(simpler);
            return ParsePlainEvent(text) ?? ParseBroadEvent(text) ?? ParseRemainingEvent(text) ?? (_isSeldom ? ParseSeldomEvent(text) : null) ?? ParseSceneEvent(text) ?? ParseLastTextEvent(text) ?? ParseFaceUpEvent(text) ?? ParseDesignationEvent(text) ?? ParseEventSuffix(text) ?? ParseSpellSuffix(text) ?? ParseAttackEvent(text) ?? ParseCardEvent(text) ?? ParseOtherEvent(text) ?? ParseEitherEvent(text) ?? ParseMoreEvents(text) ?? ParseMiddleEvent(text) ?? ReadFrom(MoreMiddleEvents, text) ?? ReadFrom(LateMiddleEvents, text) ?? (_isSeldom ? ReadFrom(LastMiddleEvents, text) ?? ParseRareState(text) : null);
        }

        private void ForgetEvent() => _scope = new Scope();

        /// <summary>Adds one more demand to all of the events.</summary>
        private static List<TriggerCondition> Demand(List<TriggerCondition> found, Func<TriggerEvent, EffectContext, bool> also)
        {
            foreach (var one in found ?? new List<TriggerCondition>())
            {
                var before = one.Fits;
                one.Fits = before == null ? also : (e, c) => before(e, c) && also(e, c);
            }
            return found;
        }

        // ---------------------------------------------------------------- When

        /// <summary>"... during your turn", "... for the first time each turn", "... while you're the monarch".</summary>
        private List<TriggerCondition> ParseEventSuffix(string text)
        {
            var match = Regex.Match(text, "^(?<rest>.+) for the first time each turn$", Options);
            if (match.Success)
            {
                var found = ParseEvent(match.Groups["rest"].Value);
                if (found == null) return null;
                foreach (var one in found) one.IsFirstOfItsKind = true;
                return found;
            }
            match = Regex.Match(text, "^(?<rest>.+?) (?:during (?<when>your turn|each of your turns|an opponent's turn|each opponent's turn|each of their turns|their turn|combat|your untap step|the declare attackers step)|on (?<when>your turn|an opponent's turn))$", Options);
            if (match.Success)
            {
                var rest = match.Groups["rest"].Value;
                // "Their second spell during their turn" still counts the spells of one turn.
                if (Regex.IsMatch(rest, @"^(?:you|an opponent|a player) (?:casts?|draws?) (?:their|your) (?:first|second|third|fourth|fifth) ", Options)) rest += " each turn";
                var when = match.Groups["when"].Value.ToLowerInvariant();
                var during = ParseEvent(rest);
                // "Whenever you cast your first spell during each opponent's turn, ... that player": whose turn it is.
                if (when.EndsWith("opponent's turn", StringComparison.Ordinal) && rest.StartsWith("you ", StringComparison.OrdinalIgnoreCase)) _scope.ThatPlayer = new PlayerSet("the active player", c => new[] { c.State.GetPlayer(c.State.ActivePlayerId) });
                return Demand(during, (e, c) =>
                {
                    switch (when)
                    {
                        case "your turn":
                        case "each of your turns": return c.State.ActivePlayerId == c.ControllerId;
                        case "an opponent's turn":
                        case "each opponent's turn": return c.State.ActivePlayerId != c.ControllerId;
                        case "combat": return c.State.Step >= TurnStep.BeginningOfCombat && c.State.Step <= TurnStep.EndOfCombat;
                        case "your untap step": return c.State.Step == TurnStep.Untap && c.State.ActivePlayerId == c.ControllerId;
                        case "the declare attackers step": return c.State.Step == TurnStep.DeclareAttackers;
                        default: return e.PlayerId == c.State.ActivePlayerId;
                    }
                });
            }
            match = Regex.Match(text, "^(?<rest>.+?) while (?<if>.+)$", Options);
            if (!match.Success || Regex.IsMatch(match.Groups["if"].Value, "exiled|saddled", Options)) return null;
            var events = ParseEvent(match.Groups["rest"].Value);
            // "You cycle ~ or cycle another card while ~ is on the battlefield" says this about the other card only, and abilities about others work nowhere else.
            if (events == null || match.Groups["if"].Value.Equals("~ is on the battlefield", StringComparison.OrdinalIgnoreCase)) return events;
            var meaning = _scope;
            var condition = ParseCondition(match.Groups["if"].Value);
            _scope = meaning;
            return condition == null ? null : Demand(events, (e, c) => condition.IsMet(EffectContext.ForEvent(c.State, c.Source, e)));
        }

        /// <summary>"~ enters or a planeswalker you control dies", "you scry or surveil": two events with the same words around them.</summary>
        private List<TriggerCondition> ParseEitherEvent(string text)
        {
            foreach (Match or in Regex.Matches(text, " or ", Options))
            {
                var (left, right) = (text.Substring(0, or.Index), text.Substring(or.Index + or.Length));
                if (StartsWithVerb.IsMatch(right))
                {
                    var verb = FindVerb.Match(left);
                    if (!verb.Success) continue;
                    right = left.Substring(0, verb.Index) + " " + right;
                }
                else if (!FindVerb.IsMatch(right))
                {
                    continue;
                }
                ForgetEvent();
                var first = ParseEvent(left);
                if (first == null) continue;
                var one = _scope;
                ForgetEvent();
                var second = ParseEvent(right);
                if (second == null) continue;
                KeepSharedMeaning(one, AreAboutThemselves(first.Concat(second)));
                return first.Concat(second).ToList();
            }
            return null;
        }

        /// <summary>"~" after two events, one of which may be its own death: only the event still knows a card that has left.</summary>
        private static readonly CardSet SelfInTrigger = new CardSet("this",
            c => (c.Trigger?.Card == c.Source ? CardSet.TriggerCard : CardSet.Source).Find(c), c => new[] { c.Source });

        /// <summary>Whether what happens happens to the card itself or to what it is attached to.</summary>
        private static bool AreAboutThemselves(IEnumerable<TriggerCondition> events) => events.All(w => w.Subject == TriggerSubject.Source || w.Subject == TriggerSubject.Attached);

        /// <summary>Words such as "it" and "that player" can only be used when they mean the same after both events.</summary>
        private void KeepSharedMeaning(Scope other, bool areBothAboutCards = false)
        {
            // "Whenever ~ or equipped creature attacks, ... its power" is about the one that did it.
            if (other.It?.Text != _scope.It?.Text) _scope.It = _scope.That = areBothAboutCards ? CardSet.TriggerCard : null;
            if (other.ThatPlayer?.Text != _scope.ThatPlayer?.Text) _scope.ThatPlayer = null;
            if (other.ThatMuch != _scope.ThatMuch) _scope.ThatMuch = null;
            if (other.This.Text != _scope.This.Text) _scope.This = SelfInTrigger;
            _scope.IsAboutCastSpell &= other.IsAboutCastSpell;
        }

        // ---------------------------------------------------------------- Spells and lands

        private static Func<ZoneType?, bool> ParseOrigin(string zone)
        {
            zone = zone.ToLowerInvariant();
            if (zone.StartsWith("anywhere other", StringComparison.Ordinal)) return z => z != ZoneType.Hand;
            var wanted = zone.EndsWith("hand", StringComparison.Ordinal) ? ZoneType.Hand : zone.EndsWith("graveyard", StringComparison.Ordinal) ? ZoneType.Graveyard : zone.EndsWith("library", StringComparison.Ordinal) ? ZoneType.Library : ZoneType.Exile;
            return z => z == wanted;
        }

        private List<TriggerCondition> ParseSpellSuffix(string text)
        {
            var match = PlaysOrCasts.Match(text);
            if (match.Success)
            {
                var (who, from) = (match.Groups["who"].Value, match.Groups["from"].Value);
                var origin = match.Groups["first"].Success ? match.Groups["first"].Value : from;
                var verb = who.Equals("you", StringComparison.OrdinalIgnoreCase) ? "" : "s";
                var lands = ParseEvent($"{who} play{verb} {match.Groups["land"].Value}{origin}");
                if (lands == null) return null;
                var meaning = _scope;
                ForgetEvent();
                var spells = ParseEvent($"{who} cast{verb} {match.Groups["spell"].Value}{from}");
                if (spells == null) return null;
                KeepSharedMeaning(meaning);
                return lands.Concat(spells).ToList();
            }
            match = PlaysLandFrom.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null) return null;
                var origin = match.Groups["zone"].Success ? ParseOrigin(match.Groups["zone"].Value) : null;
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.PlaysLand, TriggerSubject.Matching, filter) { Player = ParseSide(match.Groups["who"].Value), Fits = origin == null ? (Func<TriggerEvent, EffectContext, bool>)null : (e, _) => origin(e.CameFrom) });
            }
            match = SpellFrom.Match(text);
            if (match.Success)
            {
                var origin = ParseOrigin(match.Groups["zone"].Value);
                return DemandOfSpell(match.Groups["rest"].Value, (e, _) => e.Item != null && origin(e.Item.CastFrom));
            }
            match = SpellAt.Match(text);
            if (match.Success)
            {
                var (isOnly, isSingle, what) = (match.Groups["only"].Success, match.Groups["single"].Success, match.Groups["what"].Value);
                var isSource = what == "~";
                var isYou = what.Equals("you", StringComparison.OrdinalIgnoreCase);
                var filter = isSource || isYou ? null : ParsePermanents(Regex.Replace(what, "^(?:an?|one or more) ", "", Options));
                if (!isSource && !isYou && filter == null) return null;
                bool IsIt(GameTarget target, EffectContext c) => isYou ? target.PlayerId == c.ControllerId
                    : target.CardId is int id && c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && (isSource ? card == c.Source : filter.Matches(card, c));
                var found = DemandOfSpell(match.Groups["rest"].Value, (e, c) =>
                {
                    var targets = e.Item?.Targets.Where(t => !t.IsNone).Distinct().ToList();
                    if (targets == null || targets.Count == 0) return false;
                    return isOnly ? targets.All(t => IsIt(t, c)) && (!isSingle || targets.Count == 1) : targets.Any(t => IsIt(t, c));
                });
                // Heroic: "Whenever you cast a spell that targets this creature, put a +1/+1 counter on it."
                if (isSource) _scope.It = _scope.This;
                // "Gain control of those permanents" is about what the spell targets, and not about the spell.
                if (what.StartsWith("one or more ", StringComparison.OrdinalIgnoreCase)) _scope.Those = new CardSet("those permanents", c => MiddleScripts.FindTargetsOf(c).Where(o => filter.Matches(o, c)).ToList());
                return found;
            }
            match = EntersFrom.Match(text);
            if (match.Success)
            {
                var origin = ParseOrigin(match.Groups["zone"].Value);
                var isYours = match.Groups["zone"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase);
                var found = ParseEvent(match.Groups["rest"].Value);
                if (found == null || found.Any(f => f.Type != TriggerType.EntersBattlefield)) return null;
                // A permanent spell comes from where it was cast.
                return Demand(found, (e, c) => origin(e.CameFrom == ZoneType.Stack && e.Card.WasCast ? e.Card.CastFrom : e.CameFrom) && (!isYours || e.Card.OwnerId == c.ControllerId));
            }
            return null;
        }

        private List<TriggerCondition> DemandOfSpell(string rest, Func<TriggerEvent, EffectContext, bool> also)
        {
            // "Your first spell from exile each turn" would have to count only those.
            var found = ParseEvent(rest);
            return found == null || found.Any(f => f.Type != TriggerType.CastSpell || f.NumberThisTurn > 0) ? null : Demand(found, also);
        }

        // ---------------------------------------------------------------- Attacks and damage

        private static AttackingCreature FindAttack(TriggerEvent happened, EffectContext c) => c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == happened.Card?.InstanceId);

        /// <summary>"Who controls more lands than you", "with one or fewer cards in hand", of the player it happens to.</summary>
        private Func<PlayerState, EffectContext, bool> ParsePlayerLimit(string text)
        {
            text = text.Trim();
            var poisoned = Regex.Match(text, "^(?:who has|with) (?<n>[a-z]+) or more poison counters$", Options);
            if (poisoned.Success && ParseWord(poisoned.Groups["n"].Value.ToLowerInvariant()) is var poison && poison > 0) return (p, _) => p.PoisonCounters >= poison;
            if (Regex.IsMatch(text, "^who lost life this turn$", Options)) return (p, c) => c.State.History.Any(e => e.Type == TriggerType.LoseLife && e.PlayerId == p.PlayerId);
            var match = Regex.Match(text, "^who controls (?:more (?<more>.+) than you|(?<n>[a-z]+) or more (?<what>.+)|(?<no>no) (?<what>.+)|an? (?<what>.+))$", Options);
            if (!match.Success) match = Regex.Match(text, "^who (?<no>doesn't control) (?:an? |any )(?<what>.+)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["more"].Success ? match.Groups["more"].Value : match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                var (isMore, isNone) = (match.Groups["more"].Success, match.Groups["no"].Success);
                if (n < 0) return null;
                return (p, c) =>
                {
                    var count = p.Battlefield.Count(card => filter.Matches(card, c));
                    return isMore ? count > c.Controller.Battlefield.Count(card => filter.Matches(card, c)) : isNone ? count == 0 : count >= n;
                };
            }
            match = Regex.Match(text, "^(?:who has|with) (?:more (?<more>life|cards in hand) than you|(?<n>[a-z]+|\\d+) or (?<limit>more|fewer|less) (?<what>life|cards in hand)|no cards in hand)$", Options);
            if (!match.Success) return null;
            var isLife = (match.Groups["more"].Value + match.Groups["what"].Value).Equals("life", StringComparison.OrdinalIgnoreCase);
            int Count(PlayerState p) => isLife ? p.Life : p.Hand.Count;
            if (match.Groups["more"].Success) return (p, c) => Count(p) > Count(c.Controller);
            var number = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 0;
            var isMinimum = match.Groups["limit"].Value.Equals("more", StringComparison.OrdinalIgnoreCase);
            return number < 0 ? (Func<PlayerState, EffectContext, bool>)null : (p, _) => isMinimum ? Count(p) >= number : Count(p) <= number;
        }

        private List<TriggerCondition> ParseAttackEvent(string text)
        {
            var match = PlayerAttacks.Match(text);
            if (match.Success) return ParsePlayerAttack(match);
            match = Battalion.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (n < 1) return null;
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.Attacks, match.Groups["who"].Value == "~" ? TriggerSubject.Source : TriggerSubject.Attached) { Fits = (_, c) => c.State.Combat?.Attackers.Count > n });
            }
            match = Regex.Match(text, "^you attack with ~ and another (?<what>.+)$", Options);
            if (match.Success)
            {
                var other = ParsePermanents(match.Groups["what"].Value);
                if (other == null) return null;
                _scope.Mention(CardSet.Source);
                return One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source) { Fits = (_, c) => c.State.Combat?.Attackers.Any(a => a.CardId != c.Source.InstanceId && other.Matches(c.State.GetCard(a.CardId), c)) == true });
            }
            match = CreatureAttacks.Match(text);
            if (match.Success) return ParseCreatureAttack(match);

            match = DamageToPlayers.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                var limit = match.Groups["limit"].Success ? ParsePlayerLimit(match.Groups["limit"].Value) : null;
                if (match.Groups["limit"].Success && limit == null) return null;
                var whom = match.Groups["whom"].Value.ToLowerInvariant();
                var isCombat = match.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase);
                var isOther = match.Groups["kind"].Value.StartsWith("non", StringComparison.OrdinalIgnoreCase);
                var type = isCombat ? TriggerType.DealsCombatDamage : TriggerType.DealsDamage;
                var isGroup = match.Groups["group"].Success;
                _scope.Mention(isGroup ? TogetherWithTrigger(type, cards) : subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                if (isGroup) _scope.Those = _scope.It;
                _scope.ThatMuch = isGroup ? CountTogether(type, cards) : Amount.FromTrigger;
                var isSeveral = whom.StartsWith("one or more", StringComparison.Ordinal) || whom == "your opponents";
                // Several players at once are nobody in particular.
                _scope.ThatPlayer = isSeveral ? null : whom == "you" ? PlayerSet.ControllerOf(CardSet.TriggerCard) : PlayerSet.TriggerPlayer;
                if (isSeveral) _scope.ThatMuch = null;
                return One(new TriggerCondition(type, subject, cards)
                {
                    OnlyToPlayers = true, IsOncePerMoment = isGroup || isSeveral, IsOnceForAllPlayers = isSeveral,
                    Player = whom == "you" ? Side.You : whom.Contains("opponent") ? Side.Opponent : Side.Any,
                    Fits = (e, c) => !(isOther && e.IsCombatDamage) && (limit == null || limit(c.State.GetPlayer(e.PlayerId.Value), c))
                });
            }
            match = PlayersDamaged.Match(text);
            if (match.Success)
            {
                var kind = match.Groups["kind"].Value.Trim().ToLowerInvariant();
                var isAll = match.Groups["who"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase);
                _scope.ThatPlayer = isAll ? null : PlayerSet.TriggerPlayer;
                _scope.ThatMuch = isAll ? null : Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.PlayerIsDealtDamage)
                {
                    Player = match.Groups["who"].Value.StartsWith("you'", StringComparison.OrdinalIgnoreCase) ? Side.You : match.Groups["who"].Value.StartsWith("a player", StringComparison.OrdinalIgnoreCase) ? Side.Any : Side.Opponent,
                    IsOncePerMoment = isAll, IsOnceForAllPlayers = isAll, Fits = (e, _) => kind.Length == 0 || e.IsCombatDamage == (kind == "combat")
                });
            }
            match = BlocksCreature.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                var whom = ParsePermanents(Regex.Replace(match.Groups["whom"].Value, "^an? ", "", Options));
                if (subject == TriggerSubject.Anything || whom == null) return null;
                var isBlocker = match.Groups["how"].Value.Equals("blocks", StringComparison.OrdinalIgnoreCase);
                bool IsSubject(CardInstance card, EffectContext c) => subject == TriggerSubject.Source ? card == c.Source : subject == TriggerSubject.Attached ? card.InstanceId == c.Source.AttachedToId : cards.Matches(card, c);
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : isBlocker ? OtherInTrigger : CardSet.TriggerCard);
                _scope.That = isBlocker ? CardSet.TriggerCard : OtherInTrigger;
                return One(new TriggerCondition(TriggerType.IsBlockedBy, TriggerSubject.Matching, new CardFilter("creatures"))
                {
                    Fits = (e, c) => !(isBlocker && e.IsEntering) && IsSubject(isBlocker ? e.Source : e.Card, c) && whom.Matches(isBlocker ? e.Card : e.Source, c)
                });
            }
            return null;
        }

        /// <summary>What did it to the card of the event: the blocker, or the source of damage.</summary>
        private static readonly CardSet OtherInTrigger = new CardSet("the other one", c => c.Trigger?.Source is CardInstance card && card.Zone == ZoneType.Battlefield ? new[] { card } : Enumerable.Empty<CardInstance>());

        private List<TriggerCondition> ParsePlayerAttack(Match match)
        {
            var what = match.Groups["what"].Success ? ParsePermanents(match.Groups["what"].Value) : null;
            var n = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
            if ((match.Groups["what"].Success && what == null) || n < 1) return null;
            var total = match.Groups["total"].Success ? int.Parse(match.Groups["total"].Value) : 0;
            var who = ParseSide(match.Groups["who"].Value.Replace("another player", "an opponent"));
            bool IsEnough(IEnumerable<AttackingCreature> attacks, EffectContext c)
            {
                var cards = attacks.Select(a => c.State.GetCard(a.CardId)).Where(card => what == null || what.Matches(card, c)).ToList();
                return cards.Count >= n && cards.Sum(card => Math.Max(0, card.Power)) >= total;
            }
            if (!match.Groups["whom"].Success)
            {
                if (match.Groups["walker"].Success) return null;
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                _scope.Mention(new CardSet("the attacking creatures", c => (c.State.Combat?.Attackers ?? Array.Empty<AttackingCreature>()).Select(a => c.State.GetCard(a.CardId)).Where(card => what == null || what.Matches(card, c))));
                _scope.Those = _scope.It;
                return One(new TriggerCondition(TriggerType.Attacks) { Player = who, Fits = (_, c) => IsEnough(c.State.Combat?.Attackers ?? Array.Empty<AttackingCreature>(), c) });
            }

            var whom = match.Groups["whom"].Value.ToLowerInvariant();
            var orWalkers = match.Groups["walker"].Success;
            bool IsAt(AttackingCreature attack, EffectContext c) => (attack.Target.PlayerId != null || (orWalkers && attack.Target.CardId is int id && c.State.GetCard(id).IsPlaneswalker)) &&
                (whom == "a player" || (attack.DefendingPlayerId == c.ControllerId) == (whom == "you")) && !(whom == "another opponent" && c.State.ActivePlayerId == c.ControllerId);
            // Who is attacked is "that player", except when that is you.
            _scope.ThatPlayer = whom == "you" ? PlayerSet.ControllerOf(CardSet.TriggerCard) : whom.StartsWith("one or more", StringComparison.Ordinal) ? null : PlayerSet.TriggerPlayer;
            _scope.Mention(new CardSet("the creatures attacking that player", c => (c.State.Combat?.Attackers ?? Array.Empty<AttackingCreature>())
                .Where(a => a.DefendingPlayerId == c.Trigger?.PlayerId && IsAt(a, c)).Select(a => c.State.GetCard(a.CardId)).Where(card => what == null || what.Matches(card, c))));
            _scope.Those = _scope.It;
            if (!whom.StartsWith("one or more", StringComparison.Ordinal)) _scope.ThatMuch = CountAttackers(what, orWalkers);
            return One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, new CardFilter("creatures"))
            {
                IsOncePerMoment = true, IsOncePerPlayer = !whom.StartsWith("one or more", StringComparison.Ordinal),
                Fits = (e, c) => FindAttack(e, c) is AttackingCreature attack && IsAt(attack, c) && (who == Side.Any || (e.Card.ControllerId == c.ControllerId) == (who == Side.You)) &&
                    IsEnough(c.State.Combat.Attackers.Where(a => a.DefendingPlayerId == attack.DefendingPlayerId && IsAt(a, c)), c)
            });
        }

        /// <summary>For "that many": how many creatures attacked the same player at that moment, also when some of them are gone by now.</summary>
        private static Amount CountAttackers(CardFilter what, bool orWalkers) => new Amount("that many", c => c.Trigger == null ? 0 : c.State.History.Count(e => e.Type == TriggerType.Attacks && e.Card != null &&
            Equals(e.Moment, c.Trigger.Moment) && e.PlayerId == c.Trigger.PlayerId && (orWalkers || e.DoneTo != null) && what?.Matches(e.Card, c) != false));

        private List<TriggerCondition> ParseCreatureAttack(Match match)
        {
            var isUnblocked = match.Groups["unblocked"].Success;
            if (!match.Groups["whom"].Success && (!isUnblocked && !match.Groups["group"].Success || match.Groups["walker"].Success)) return null;
            var (subject, cards) = ParseSubject(match.Groups["who"].Value);
            if (subject == TriggerSubject.Anything) return null;
            var n = match.Groups["group"].Success ? ParseWord(match.Groups["group"].Value.ToLowerInvariant()) : 0;
            if (n < 0 || (n > 0 && subject != TriggerSubject.Matching)) return null;
            var limit = match.Groups["limit"].Success ? ParsePlayerLimit(match.Groups["limit"].Value) : null;
            if (match.Groups["limit"].Success && limit == null) return null;
            var whom = match.Groups["whom"].Value.ToLowerInvariant();
            var orWalkers = match.Groups["walker"].Success;
            bool IsAt(AttackingCreature attack, EffectContext c)
            {
                if (whom.Length == 0) return true;
                if (attack.Target.PlayerId == null && !(orWalkers && attack.Target.CardId is int id && c.State.GetCard(id).IsPlaneswalker)) return false;
                var player = c.State.GetPlayer(attack.DefendingPlayerId);
                if (limit != null && !limit(player, c)) return false;
                if (whom.StartsWith("the player", StringComparison.Ordinal)) return player.Life >= c.State.LivingPlayers.Max(p => p.Life);
                return whom == "you" ? player == c.Controller : !whom.Contains("opponent") || player != c.Controller;
            }
            var isSeveral = whom.StartsWith("one or more", StringComparison.Ordinal);
            _scope.Mention(n == 0 ? subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard
                : new CardSet("those creatures", c => (c.State.Combat?.Attackers ?? Array.Empty<AttackingCreature>()).Where(a => (isSeveral || whom.Length == 0 || a.DefendingPlayerId == c.Trigger?.PlayerId) && IsAt(a, c)).Select(a => c.State.GetCard(a.CardId)).Where(card => cards.Matches(card, c))));
            if (n > 0) _scope.Those = _scope.It;
            if (n > 0 && !isSeveral && whom.Length > 0) _scope.ThatMuch = CountAttackers(cards, orWalkers);
            _scope.ThatPlayer = whom == "you" ? PlayerSet.ControllerOf(CardSet.TriggerCard) : isSeveral || (n > 0 && whom.Length == 0) ? null : PlayerSet.TriggerPlayer;
            return One(new TriggerCondition(isUnblocked ? TriggerType.IsUnblocked : TriggerType.Attacks, subject, cards)
            {
                IsOncePerMoment = n > 0, IsOncePerPlayer = n > 0 && !isSeveral && whom.Length > 0,
                Fits = (e, c) => FindAttack(e, c) is AttackingCreature attack && IsAt(attack, c) &&
                    (n <= 1 || c.State.Combat.Attackers.Count(a => (isSeveral || whom.Length == 0 || a.DefendingPlayerId == attack.DefendingPlayerId) && IsAt(a, c) && cards.Matches(c.State.GetCard(a.CardId), c)) >= n)
            });
        }

        // ---------------------------------------------------------------- Cards that move

        private List<TriggerCondition> ParseCardEvent(string text)
        {
            var match = DiscardsCards.Match(text);
            var milled = match.Success ? Match.Empty : MilledCards.Match(text);
            if (match.Success || milled.Success)
            {
                var words = (match.Success ? match : milled).Groups["what"].Value;
                var filter = words.Length == 0 ? null : ParseCardFilter(words + "card");
                if (words.Length > 0 && filter == null) return null;
                var type = milled.Success || match.Groups["does"].Value.StartsWith("mill", StringComparison.OrdinalIgnoreCase) ? TriggerType.Mills : TriggerType.Discards;
                var isGroup = milled.Success || match.Groups["n"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase);
                if (isGroup)
                {
                    IEnumerable<CardInstance> All(EffectContext c) => FindTogether(c, type, filter).Select(e => e.Card).Distinct();
                    _scope.Mention(new CardSet("those cards", c => All(c).Where(card => card.Zone == ZoneType.Graveyard), All));
                    _scope.Those = _scope.It;
                    _scope.ThatMuch = CountTogether(type, filter);
                    if (type == TriggerType.Discards) _scope.DiscardedTogether = _scope.ThatMuch;
                }
                else
                {
                    _scope.Mention(CardSet.TriggerCard);
                }
                _scope.ThatPlayer = milled.Success ? null : PlayerSet.TriggerPlayer;
                var isOther = match.Success && match.Groups["n"].Value.Equals("another", StringComparison.OrdinalIgnoreCase);
                return One(new TriggerCondition(type, filter == null ? TriggerSubject.Anything : TriggerSubject.Matching, filter)
                {
                    Player = match.Success ? ParseSide(match.Groups["who"].Value.Replace("another player", "an opponent")) : Side.Any,
                    IsOncePerMoment = isGroup, IsOncePerPlayer = isGroup && !milled.Success, Fits = isOther ? (e, c) => e.Card != c.Source : (Func<TriggerEvent, EffectContext, bool>)null
                });
            }
            match = ToAnyGraveyard.Match(text);
            if (match.Success)
            {
                var what = match.Groups["what"].Value;
                var isGroup = match.Groups["group"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase);
                var whose = match.Groups["whose"].Value.ToLowerInvariant();
                var from = match.Groups["from"].Value.ToLowerInvariant();
                var isCard = Regex.IsMatch(what, @"\bcards?$", Options);
                // Only what is called a card can come from somewhere else.
                var isDeath = !isCard && (from == "the battlefield" || from.Length == 0);
                if (!isDeath && !isCard) return null;
                if (match.Groups["group"].Value.StartsWith("another", StringComparison.OrdinalIgnoreCase)) what = "another " + what;
                var filter = isDeath ? ParsePermanents(what) : ParseCardFilter(what);
                if (filter == null) return null;
                var type = isDeath ? TriggerType.Dies : TriggerType.PutIntoGraveyard;
                bool IsTheirs(TriggerEvent e, EffectContext c) => whose == "a" || (e.Card.OwnerId == c.ControllerId) == (whose == "your");
                if (isGroup)
                {
                    IEnumerable<CardInstance> All(EffectContext c) => FindTogether(c, type, filter).Where(e => IsTheirs(e, c)).Select(e => e.Card).Distinct();
                    _scope.Mention(new CardSet("those cards", c => All(c).Where(card => card.Zone == ZoneType.Graveyard), All));
                    _scope.Those = _scope.It;
                    _scope.ThatMuch = new Amount("that many", c => FindTogether(c, type, filter).Count(e => IsTheirs(e, c)));
                }
                else
                {
                    _scope.Mention(CardSet.TriggerCard);
                }
                _scope.ThatPlayer = whose == "your" ? PlayerSet.You : isGroup && whose == "a" ? null : PlayerSet.OwnerOf(CardSet.TriggerCard);
                return One(new TriggerCondition(type, TriggerSubject.Matching, filter)
                {
                    IsOncePerMoment = isGroup, ExceptFromBattlefield = match.Groups["except"].Success,
                    Fits = (e, c) => IsTheirs(e, c) && (isDeath || from.Length == 0 || from == "anywhere" || (from == "the battlefield" ? e.IsFromBattlefield : e.CameFrom == ZoneType.Library))
                });
            }
            match = LeavesAnyGraveyard.Match(text);
            if (match.Success)
            {
                var filter = ParseCardFilter(match.Groups["what"].Value);
                if (filter == null) return null;
                var isGroup = match.Groups["group"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase);
                _scope.Mention(isGroup ? null : CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                if (isGroup) _scope.ThatMuch = CountTogether(TriggerType.LeavesGraveyard, filter);
                return One(new TriggerCondition(TriggerType.LeavesGraveyard, TriggerSubject.Matching, filter)
                {
                    IsOncePerMoment = isGroup, Player = match.Groups["whose"].Value.Equals("your", StringComparison.OrdinalIgnoreCase) ? Side.You : match.Groups["whose"].Length > 1 ? Side.Opponent : Side.Any
                });
            }
            return null;
        }

        /// <summary>"Nonland card", "artifact and/or creature cards". Null if it is not understood, or says where the cards are.</summary>
        private CardFilter ParseCardFilter(string text)
        {
            var noun = ParseNoun(Regex.Replace(text.Replace(" and/or ", " or "), "s$", "", Options));
            return noun == null || !noun.IsCard || noun.HasZone || noun.Filter.Side != Side.Any ? null : noun.Filter;
        }

        // ---------------------------------------------------------------- Everything else

        private List<TriggerCondition> ParseOtherEvent(string text)
        {
            var match = Regex.Match(text, "^(?<who>you|an opponent|a player) (?<does>scry|scries|surveils?|proliferates?|investigates?)$", Options);
            if (match.Success)
            {
                var does = match.Groups["does"].Value.ToLowerInvariant();
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(does.StartsWith("sc", StringComparison.Ordinal) ? TriggerType.Scries : does.StartsWith("su", StringComparison.Ordinal) ? TriggerType.Surveils
                    : does.StartsWith("p", StringComparison.Ordinal) ? TriggerType.Proliferates : TriggerType.Investigates) { Player = ParseSide(match.Groups["who"].Value) });
            }
            match = Regex.Match(text, "^you expend (?<n>\\d+)$", Options);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                return One(new TriggerCondition(TriggerType.SpendsMana) { Player = Side.You, Fits = (e, _) => e.Total >= n && e.Total - e.Amount < n });
            }
            match = Regex.Match(text, "^(?<who>an opponent|a player) loses the game$", Options);
            if (match.Success)
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.LosesGame) { Player = ParseSide(match.Groups["who"].Value) });
            }
            match = MoreSteps.Match(text);
            if (match.Success)
            {
                var step = match.Groups["step"].Value.ToLowerInvariant();
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(match.Groups["end"].Success ? TriggerType.EndOfCombat : step == "upkeep" ? TriggerType.BeginningOfUpkeep : step == "draw step" ? TriggerType.DrawStep
                    : step == "end step" ? TriggerType.EndStep : match.Groups["opponent"].Success ? TriggerType.BeginningOfCombat : TriggerType.PostcombatMain)
                {
                    Player = match.Groups["your"].Success ? Side.You : match.Groups["opponent"].Success ? Side.Opponent : Side.Any
                });
            }
            match = CounterOnto.Match(text);
            var off = match.Success ? Match.Empty : CounterOff.Match(text);
            if (match.Success || off.Success)
            {
                var found = match.Success ? match : off;
                var (subject, cards) = ParseSubject(found.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                var isYou = match.Success && match.Groups["you"].Success;
                return One(new TriggerCondition(match.Success ? TriggerType.CounterPlaced : TriggerType.CounterRemoved, subject, cards)
                {
                    CounterType = found.Groups["type"].Success ? found.Groups["type"].Value : null, IsForEach = true, Fits = isYou ? (e, c) => e.DoneBy == c.ControllerId : (Func<TriggerEvent, EffectContext, bool>)null
                });
            }
            match = Aimed.Match(text);
            if (match.Success) return ParseAimed(match);
            match = DealtDamageBefore.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject != TriggerSubject.Matching) return null;
                var isSource = match.Groups["by"].Value == "~";
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.Dies, subject, cards)
                {
                    Fits = (e, c) => c.State.History.Any(h => h.Type == TriggerType.IsDealtDamage && h.Card == e.Card && h.Snapshot.ZoneChangeCount == e.Snapshot.ZoneChangeCount && h.Source != null &&
                        (isSource ? h.Source == c.Source : h.Source.InstanceId == c.Source.AttachedToId))
                });
            }
            match = Explores.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                var what = match.Groups["what"].Success ? ParseCardFilter(match.Groups["what"].Value) : null;
                if (subject == TriggerSubject.Anything || (match.Groups["what"].Success && what == null)) return null;
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Explores, subject, cards) { Fits = (e, c) => what == null || (e.Source != null && what.Matches(e.Source, c)) });
            }
            match = CreatesTokens.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null) return null;
                var isGroup = match.Groups["n"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase);
                _scope.Mention(isGroup ? TogetherWithTrigger(TriggerType.TokenCreated, filter) : CardSet.TriggerCard);
                if (isGroup) (_scope.Those, _scope.ThatMuch) = (_scope.It, CountTogether(TriggerType.TokenCreated, filter));
                return One(new TriggerCondition(TriggerType.TokenCreated, TriggerSubject.Matching, filter) { Player = Side.You, IsOncePerMoment = isGroup });
            }
            match = Transforms.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Transforms, subject, cards));
            }
            match = Phases.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(match.Groups["how"].Value.ToLowerInvariant() == "in" ? TriggerType.PhasesIn : TriggerType.PhasesOut, subject, cards) { IsOncePerMoment = match.Groups["group"].Success });
            }
            match = Regex.Match(text, "^you exert (?<who>.+)$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Exerts, subject, cards) { Player = Side.You });
            }
            match = Regex.Match(text, "^(?<who>.+?) enlists a creature$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Enlists, subject, cards));
            }
            match = Regex.Match(text, "^an? (?<who>.+?) is championed with ~$", Options);
            if (match.Success)
            {
                var (_, cards) = ParseSubject("a " + match.Groups["who"].Value);
                return cards == null ? null : One(new TriggerCondition(TriggerType.IsChampioned, TriggerSubject.Matching, cards) { Fits = (e, c) => e.Source == c.Source });
            }
            match = Regex.Match(text, "^(?<who>.+?) mutates$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Mutates, subject, cards));
            }
            match = Regex.Match(text, "^(?<who>.+?) fights?$", Options);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Fights, subject, cards));
            }
            if (HoldsState.IsMatch(text))
            {
                var condition = ParseCondition(Regex.Replace(text, @"(\d),(?=\d{3})", "$1"));
                ForgetEvent();
                _scope.Mention(CardSet.Source);
                return condition == null ? null : One(new TriggerCondition(TriggerType.StateHolds) { Fits = (_, c) => condition.IsMet(c) });
            }
            return null;
        }

        private List<TriggerCondition> ParseAimed(Match match)
        {
            var who = Regex.Match(match.Groups["who"].Value, "^you or (?<rest>.+)$", Options);
            var (subject, cards) = ParseSubject(who.Success ? who.Groups["rest"].Value : match.Groups["who"].Value);
            var isOnlyYou = !who.Success && match.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase);
            if (subject == TriggerSubject.Anything && !isOnlyYou) return null;
            var what = match.Groups["what"].Value.ToLowerInvariant();
            var by = match.Groups["by"].Success ? match.Groups["by"].Value.StartsWith("you", StringComparison.OrdinalIgnoreCase) ? Side.You : Side.Opponent : Side.Any;
            bool Fits(TriggerEvent e, EffectContext _) => what == "a spell or ability" || (what == "a spell") == (e.Item.Kind == StackItemKind.Spell) && (what != "an activated ability" || e.Item.Ability is ActivatedAbility);
            var results = new List<TriggerCondition>();
            if (!isOnlyYou) results.Add(new TriggerCondition(TriggerType.BecomesTarget, subject, cards) { Player = by, Fits = Fits });
            if (who.Success || isOnlyYou) results.Add(new TriggerCondition(TriggerType.PlayerBecomesTarget) { Player = by, Fits = (e, c) => e.DoneTo == c.ControllerId && Fits(e, c) });
            if (results.Count == 1 && !isOnlyYou) _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            return results;
        }
    }
}

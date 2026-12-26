using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // "When", "Whenever" and "At".
    internal sealed partial class OracleParser
    {
        private static readonly Regex TriggerLine = new Regex(@"^(?:When|Whenever|At) (?<when>.+?), (?<text>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex OncePerTurn = new Regex(@" This ability triggers only once each turn\.$", Options);
        private static readonly Regex Intervening = new Regex(@"^if (?<condition>[^,]+), (?<rest>.+)$", Options | RegexOptions.Singleline);

        private static readonly Regex AddsMana = new Regex(@"\badds?\b[^.]*(?:\bmana\b|\{[WUBRGC]\})", Options);

        private bool TryTrigger(string line)
        {
            var isOnce = OncePerTurn.IsMatch(line);
            var text = OncePerTurn.Replace(line, "");
            // The event itself may contain commas, so later ones are tried as well.
            var match = TriggerLine.Match(text);
            for (var start = match.Success ? match.Groups["text"].Index : -1; start > 0; start = NextPart(text, start))
            {
                var head = text.IndexOf(' ') + 1;
                _scope = new Scope();
                var conditions = ParseEvent(text.Substring(head, start - 2 - head));
                if (conditions != null && TryTriggerText(line, text.Substring(start), conditions, isOnce)) return true;
            }
            return false;
        }

        /// <summary>"Do this only once each turn": the effect does it once, and after that the ability does not trigger any more in this turn.</summary>
        private Effect DoOnce(Effect effect)
        {
            if (effect is OptionalMay may) may.IsOncePerTurn = true;
            _scope.DoneOnce = effect;
            return effect;
        }

        private static int NextPart(string text, int start)
        {
            var comma = text.IndexOf(", ", start, StringComparison.Ordinal);
            var end = text.IndexOf(". ", start, StringComparison.Ordinal);
            return comma < 0 || (end >= 0 && end < comma) ? -1 : comma + 2;
        }

        private bool TryTriggerText(string line, string text, List<TriggerCondition> conditions, bool isOnce)
        {
            // That is a mana ability, which does not use the stack (605.1b). They are rules of the kind ExtraMana, and others would come too late.
            if (conditions.All(c => c.Type == TriggerType.TapsForMana) && AddsMana.IsMatch(text)) return false;
            Condition condition = null;
            _manaSaved = null;
            var isAlsoInCommandZone = false;
            ZoneType? onlyIn = null;
            _scope.EventCard = _scope.That;
            _scope.EventTypes = conditions.Count == 1 && conditions[0].Cards != null ? conditions[0].Cards.AllOf : Array.Empty<string>();
            var intervening = Intervening.Match(text);
            if (intervening.Success)
            {
                condition = ParseCondition(intervening.Groups["condition"].Value);
                if (condition == null) return false;
                isAlsoInCommandZone = AlsoInCommandZone.IsMatch(intervening.Groups["condition"].Value);
                onlyIn = OnlyInExile.IsMatch(intervening.Groups["condition"].Value) ? ZoneType.Exile : OnlyInGraveyard.IsMatch(intervening.Groups["condition"].Value) ? ZoneType.Graveyard : (ZoneType?)null;
                text = intervening.Groups["rest"].Value;
                RememberFromCondition(intervening.Groups["condition"].Value);
                // "If ~ has fewer than three charge counters on it, put a charge counter on it" is about this card, whatever the event was about.
                if (Regex.IsMatch(intervening.Groups["condition"].Value, "^~(?:'s| is| isn't| has| hasn't| had| was| wasn't| does| doesn't)\\b")) _scope.It = _scope.This;
            }
            if (_scope.X == null && conditions.All(c => c.Type == TriggerType.CastSpell && (_hasX && c.Subject == TriggerSubject.Source || SpellWithX.IsMatch(line)))) _scope.X = XOfTheSpell;
            var modes = ParseModes(text, out var minimum, out var maximum);
            // Only "when this enters" knows the X that was paid.
            var knowsX = _hasX && conditions.All(c => c.Type == TriggerType.EntersBattlefield && c.Subject == TriggerSubject.Source);
            if (modes == null || (_scope.UsesX && _scope.X == null && !knowsX)) return false;
            var limit = (isOnce || _onlyNewModes) && conditions.Count > 1 ? new object() : null;
            foreach (var when in conditions)
            {
                var ability = WithModes(new TriggeredAbility(line, when, modes.ToArray())
                {
                    IsOncePerTurn = isOnce,
                    SharedLimit = limit,
                    DoneOnce = _scope.DoneOnce,
                    Condition = condition,
                    IsAlsoInCommandZone = isAlsoInCommandZone,
                    Zone = onlyIn ?? when.WorksIn ?? ((FindZoneOfEffect(text) == ZoneType.Graveyard || (_isSeldom && ExilesItself.IsMatch(text))) && when.Subject != TriggerSubject.Source && when.Subject != TriggerSubject.Attached ? ZoneType.Graveyard : ZoneType.Battlefield)
                }, minimum, maximum);
                _behavior.Triggers.Add(ability);
                _scope.KeepsThisAbility?.Abilities.Triggers.Add(ability);
            }
            return true;
        }

        /// <summary>
        /// The events in "~ enters or attacks", and what "it" and "that player" mean for them. Null if unknown.
        /// </summary>
        private List<TriggerCondition> ParseEvent(string text)
        {
            if (ParseKnownEvent(text) is List<TriggerCondition> known) return known;
            ForgetEvent();
            return ParseEventFamily(text.Trim());
        }

        private List<TriggerCondition> ParseKnownEvent(string text)
        {
            text = text.Trim();
            // "~ enters and whenever you cast a creature spell"
            var several = Regex.Split(text, " and (?:when(?:ever)?|at) ", Options);
            // "~ enters and whenever it deals combat damage to a player"
            if (several[0].StartsWith("~ ", StringComparison.Ordinal)) several = several.Select(s => Regex.Replace(s, "^it |(?<= )it$", w => w.Value.Replace("it", "~"), Options)).ToArray();
            if (several.Length > 1)
            {
                var all = new List<TriggerCondition>();
                (CardSet It, CardSet That, PlayerSet Player, Amount Much)? meaning = null;
                CardSet self = null;
                foreach (var one in several)
                {
                    _scope = new Scope();
                    var found = ParseEvent(one);
                    if (found == null) return null;
                    all.AddRange(found);
                    self = self == null || self.Text == _scope.This.Text ? _scope.This : SelfInTrigger;
                    var now = (_scope.It, _scope.That, _scope.ThatPlayer, _scope.ThatMuch);
                    // Words such as "it" can only be used when they mean the same after each event.
                    meaning = meaning == null || (meaning.Value.It?.Text == now.It?.Text && meaning.Value.Player?.Text == now.ThatPlayer?.Text) ? now : (null, null, null, null);
                }
                (_scope.It, _scope.That, _scope.ThatPlayer, _scope.ThatMuch) = meaning.Value;
                _scope.This = self;
                return all;
            }
            if (ParseRareEvent(text) is List<TriggerCondition> rare) return rare;
            var alone = Regex.Match(text, "^(?<who>.+) attacks alone$", Options);
            if (alone.Success)
            {
                var (who1, cards1) = ParseSubject(alone.Groups["who"].Value);
                if (who1 == TriggerSubject.Anything) return null;
                _scope.Mention(who1 == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.Attacks, who1, cards1) { IsAlone = true });
            }
            var step = ParseStep(text) ?? ParsePlaytestEvent(text);
            if (step != null) return One(step);
            var cast = ParsePlayerEvent(text);
            if (cast != null) return One(cast);

            var counters = Regex.Match(text, @"^one or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters are put on (?<who>.+)$", Options);
            if (counters.Success)
            {
                var (on, permanents) = ParseSubject(counters.Groups["who"].Value);
                if (on == TriggerSubject.Anything) return null;
                _scope.Mention(on == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                var type = counters.Groups["type"].Success ? counters.Groups["type"].Value : null;
                _scope.ThatMuch = CountersPlaced(type);
                return One(new TriggerCondition(TriggerType.CounterPlaced, on, permanents) { CounterType = type, IsOncePerMoment = true });
            }

            if (text.StartsWith("one or more ", StringComparison.OrdinalIgnoreCase)) return ParseGroupEvent(text.Substring("one or more ".Length));
            var match = Regex.Match(text, @"^(?<who>.+?) (?<events>enters or attacks|enters or dies|enters or is put into a graveyard from the battlefield|enters or leaves the battlefield|enters or deals combat damage to (?<player>a player)|dies or is put into exile from the battlefield|attacks or blocks|attacks or becomes the target of a spell|attacks or dies|enters|dies|leaves the battlefield|is put into a graveyard from the battlefield|" +
                @"attacks|blocks|becomes blocked|becomes tapped|becomes the target of a spell or ability(?: an opponent controls)?|becomes the target of a spell|is dealt damage|deals combat damage to (?<player>a player|an opponent|a player or battle|a player or planeswalker)|deals combat damage|deals damage to (?<player>a player|an opponent)|deals damage)" +
                @"(?: (?<under>under your control))?$", Options);
            if (!match.Success) return null;

            var who = match.Groups["who"].Value;
            var results = new List<TriggerCondition>();
            foreach (var part in Regex.Split(who, " or (?=another )", Options))
            {
                var (subject, cards) = ParseSubject(part);
                if (subject == TriggerSubject.Anything) return null;
                if (match.Groups["under"].Success && cards != null) cards.Side = Side.You;
                // "Enchanted creature or another modified creature": the enchanted one is not another one, whatever modifies it.
                var isOther = subject == TriggerSubject.Matching && results.Any(r => r.Subject == TriggerSubject.Attached);
                foreach (var one in Regex.Split(match.Groups["events"].Value, " or (?=attacks|dies|blocks|is put|leaves|deals|becomes)", Options))
                {
                    // "Dies or is put into exile" needs an event that this engine does not have.
                    if (one.StartsWith("is put into exile", StringComparison.OrdinalIgnoreCase)) return null;
                    results.Add(new TriggerCondition(ParseEventType(one), subject, cards)
                    {
                        OnlyFromSpells = one.EndsWith("of a spell", StringComparison.OrdinalIgnoreCase),
                        OnlyToPlayers = match.Groups["player"].Success && one.StartsWith("deals", StringComparison.OrdinalIgnoreCase),
                        OrToPlaneswalkers = match.Groups["player"].Value == "a player or planeswalker",
                        OrToBattles = match.Groups["player"].Value == "a player or battle",
                        Player = match.Groups["player"].Value == "an opponent" || one.EndsWith("an opponent controls", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.Any,
                        Fits = isOther ? (e, c) => e.Card?.InstanceId != c.Source.AttachedToId : (Func<TriggerEvent, EffectContext, bool>)null
                    });
                }
            }

            var isAboutItself = results.All(r => r.Subject == TriggerSubject.Source);
            var isLeaving = results.All(r => r.Type == TriggerType.Dies || r.Type == TriggerType.LeavesBattlefield);
            // A card that has died is a new object, which only the event still knows.
            _scope.Mention(isAboutItself && !isLeaving ? CardSet.Source : CardSet.TriggerCard);
            if (isLeaving && isAboutItself) _scope.This = CardSet.TriggerCard;
            // When something of your own enters or leaves, "that player" is not you, but somebody who is named later, such as whoever controls the target.
            var isYours = results.All(r => (r.Type == TriggerType.EntersBattlefield || r.Type == TriggerType.Dies || r.Type == TriggerType.LeavesBattlefield) && (r.Subject == TriggerSubject.Source || r.Cards?.Side == Side.You));
            _scope.ThatPlayer = who.EndsWith(" an opponent owns", StringComparison.OrdinalIgnoreCase) ? PlayerSet.OwnerOf(CardSet.TriggerCard) : isYours ? null : PlayerSet.TriggerPlayer;
            if (results.All(r => r.Type == TriggerType.DealsCombatDamage || r.Type == TriggerType.DealsDamage || r.Type == TriggerType.IsDealtDamage)) _scope.ThatMuch = Amount.FromTrigger;
            return results;
        }

        private static List<TriggerCondition> One(TriggerCondition condition) => new List<TriggerCondition> { condition };

        private static TriggerType ParseEventType(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "enters": return TriggerType.EntersBattlefield;
                case "dies":
                case "is put into a graveyard from the battlefield": return TriggerType.Dies;
                case "leaves the battlefield": return TriggerType.LeavesBattlefield;
                case "attacks": return TriggerType.Attacks;
                case "blocks": return TriggerType.Blocks;
                case "becomes blocked": return TriggerType.BecomesBlocked;
                case "becomes tapped": return TriggerType.BecomesTapped;
                case "is dealt damage": return TriggerType.IsDealtDamage;
                default: if (text.StartsWith("becomes the target", StringComparison.OrdinalIgnoreCase)) return TriggerType.BecomesTarget;
                    return text.StartsWith("deals combat damage", StringComparison.OrdinalIgnoreCase) ? TriggerType.DealsCombatDamage : TriggerType.DealsDamage;
            }
        }

        /// <summary>What an Aura or Equipment is attached to. With an article or in the plural, it is about anything that has an Aura or Equipment.</summary>
        private static readonly Regex AttachedOne = new Regex("^(?:equipped creature|fortified land|enchanted (?:creature|permanent|land|artifact|planeswalker|enchantment|Forest|Island|Swamp|Mountain|Plains))$", Options);

        /// <summary>Which card an ability is about. "Anything" means that the phrase was not understood.</summary>
        private (TriggerSubject Subject, CardFilter Cards) ParseSubject(string text)
        {
            text = text.Trim();
            if (text == "~") return (TriggerSubject.Source, null);
            if (AttachedOne.IsMatch(text)) return (TriggerSubject.Attached, null);
            var filter = ParsePermanents(Regex.Replace(text, "^(?:an?|each|all) ", "", Options)) ?? ParseSeveralKinds(text);
            return filter == null ? (TriggerSubject.Anything, null) : (TriggerSubject.Matching, filter);
        }

        /// <summary>What follows "one or more": it triggers once for everything that happens at the same time.</summary>
        private List<TriggerCondition> ParseGroupEvent(string text)
        {
            var match = Regex.Match(text, @"^(?<who>.+?) (?<event>enter(?: the battlefield)?|die|attack|leave the battlefield|deal combat damage to (?<player>a player|an opponent)|deal combat damage|are sacrificed)(?<under> under your control)?$", Options);
            if (!match.Success) return null;
            var cards = ParsePermanents(match.Groups["who"].Value);
            if (cards == null) return null;
            if (match.Groups["under"].Success) cards.Side = Side.You;
            var type = ParseEventType(Regex.Replace(match.Groups["event"].Value, "^(enter|die|attack|leave|deal)", "$1s", Options));
            _scope.Mention(TogetherWithTrigger(type, cards));
            _scope.Those = _scope.It;
            _scope.ThatMuch = CountTogether(type, cards);
            if (type == TriggerType.DealsCombatDamage && match.Groups["player"].Success) _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            return One(new TriggerCondition(type, TriggerSubject.Matching, cards)
            {
                IsOncePerMoment = true,
                OnlyToPlayers = match.Groups["player"].Success,
                Player = match.Groups["player"].Value == "an opponent" ? Side.Opponent : Side.Any
            });
        }

        private static readonly string[] Ordinals = { "first", "second", "third", "fourth", "fifth" };

        private TriggerCondition ParseStep(string text)
        {
            var match = Regex.Match(text, @"^the beginning of (?:(?<whose>each of your|your|each opponent's|each player's|each|the) |(?=combat))(?:next )?(?<step>upkeep|end step|draw step|precombat main phase|first main phase|main phases|second main phase|postcombat main phase|combat(?: on your turn)?)$", Options);
            if (!match.Success || text.Contains("next")) return null;
            var whose = match.Groups["whose"].Value.ToLowerInvariant();
            var step = match.Groups["step"].Value.ToLowerInvariant();
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            return new TriggerCondition(step == "upkeep" ? TriggerType.BeginningOfUpkeep
                : step == "end step" ? TriggerType.EndStep
                : step == "draw step" ? TriggerType.DrawStep
                : step == "main phases" ? TriggerType.MainPhase
                : step == "second main phase" || step == "postcombat main phase" ? TriggerType.PostcombatMain
                : step.StartsWith("combat", StringComparison.Ordinal) ? TriggerType.BeginningOfCombat : TriggerType.PrecombatMain)
            {
                Player = whose == "your" || whose == "each of your" || step.EndsWith("your turn", StringComparison.Ordinal) ? Side.You : whose == "each opponent's" ? Side.Opponent : Side.Any,
                Fits = step == "second main phase" ? (_, c) => c.State.MainPhasesThisTurn == 2 : (Func<TriggerEvent, EffectContext, bool>)null
            };
        }

        private TriggerCondition ParsePlayerEvent(string text)
        {
            if (Regex.IsMatch(text, "^you cast ~$", Options))
            {
                _scope.Mention(CardSet.TriggerCard);
                _scope.IsAboutCastSpell |= _isSeldom;
                return new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source);
            }
            if (Regex.IsMatch(text, "^you attack$", Options)) return new TriggerCondition(TriggerType.Attacks) { Player = Side.You };
            if (Regex.IsMatch(text, "^you create a token$", Options)) return new TriggerCondition(TriggerType.TokenCreated) { Player = Side.You };

            // "Their second spell each turn", "your first creature spell each turn", "their second card each turn"
            var nth = Regex.Match(text, @"^(?<who>you|an opponent|a player) (?<what>casts?|draws?) (?:their|your) (?<nth>first|second|third|fourth|fifth) (?<noun>.+?) each turn$", Options);
            if (nth.Success)
            {
                var isDraw = nth.Groups["what"].Value.StartsWith("draw", StringComparison.OrdinalIgnoreCase);
                var spell = isDraw ? null : ParseNoun(nth.Groups["noun"].Value);
                if (isDraw ? nth.Groups["noun"].Value != "card" : spell == null || !spell.IsSpell || spell.Filter.Side != Side.Any) return null;
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                if (!isDraw) _scope.Mention(CardSet.TriggerCard);
                _scope.IsAboutCastSpell = !isDraw;
                return new TriggerCondition(isDraw ? TriggerType.DrawsCard : TriggerType.CastSpell, isDraw ? TriggerSubject.Anything : TriggerSubject.Matching, spell?.Filter)
                {
                    Player = nth.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase) ? Side.You : nth.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.Any,
                    NumberThisTurn = Array.IndexOf(Ordinals, nth.Groups["nth"].Value.ToLowerInvariant()) + 1
                };
            }
            var exceptFirst = Regex.Match(text, @"^(?<rest>.+ draws? a card) except the first one (?:you|they) draw in each of (?:your|their) draw steps$", Options);
            if (exceptFirst.Success)
            {
                var draw = ParsePlayerEvent(exceptFirst.Groups["rest"].Value);
                if (draw != null) draw.ExceptFirstInDrawStep = true;
                return draw;
            }

            var match = Regex.Match(text, @"^(?<who>you|an opponent|a player) (?<what>casts?(?<copy> or cop(?:y|ies))? (?<spell>.+)|gains? life|loses? life|draws? a card|discards? a card|sacrifices? (?<sacrifice>.+))$", Options);
            if (!match.Success) return null;
            var who = match.Groups["who"].Value.ToLowerInvariant();
            var side = who == "you" ? Side.You : who == "an opponent" ? Side.Opponent : Side.Any;
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;

            if (match.Groups["spell"].Success)
            {
                var spell = Regex.Replace(match.Groups["spell"].Value, "^(?:an?|another) ", "", Options);
                var noun = ParseNoun(spell);
                if (noun == null || !noun.IsSpell || noun.Filter.Side != Side.Any) return null;
                _scope.Mention(CardSet.TriggerCard);
                _scope.IsAboutCastSpell = true;
                return new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, noun.Filter) { Player = side, OrCopies = match.Groups["copy"].Success };
            }
            if (match.Groups["sacrifice"].Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["sacrifice"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(CardSet.TriggerCard);
                return new TriggerCondition(TriggerType.Sacrificed, subject, cards) { Player = side };
            }

            var what = match.Groups["what"].Value.ToLowerInvariant();
            if (what.EndsWith("life", StringComparison.Ordinal)) _scope.ThatMuch = Amount.FromTrigger;
            if (Regex.IsMatch(what, "^discards? a card$")) _scope.Mention(CardSet.TriggerCard);
            return new TriggerCondition(what.StartsWith("gain", StringComparison.Ordinal) ? TriggerType.GainLife
                : what.StartsWith("lose", StringComparison.Ordinal) ? TriggerType.LoseLife
                : what.StartsWith("draw", StringComparison.Ordinal) ? TriggerType.DrawsCard : TriggerType.Discards) { Player = side };
        }
    }
}

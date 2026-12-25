using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // More events, and events that say the same as others in other words. Tried after OracleParser.Events.cs.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] SameEvent = new[]
        {
            ("^(?:the )?beginning of the upkeep of enchanted (creature|permanent)'s controller$", "the beginning of enchanted $1's controller's upkeep"),
            ("^you attack with ~$", "~ attacks"),
            ("^(.+?) and/or one or more other (.+?) you control enter$", "one or more $2 you control enter"),
            ("^your commander (.+)$", "a commander you own $1"),
            ("^(.+) one or more of your opponents$", "$1 an opponent")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static readonly Regex SacrificesSeveral = new Regex("^(?<who>you|an opponent|a player) sacrifices? one or more (?<what>.+)$", Options);
        private static readonly Regex DealtToIt = new Regex("^(?<who>.+?) is dealt (?<kind>combat|noncombat) damage$", Options);
        private static readonly Regex CopiesASpell = new Regex("^you copy an? (?<what>.*)spell$", Options);
        private static readonly Regex OwnGraveyard = new Regex("^(?<who>.+?) (?:is|are) put into your graveyard from the battlefield$", Options);
        private static readonly Regex LeavesAlive = new Regex("^(?<who>.+? leaves? the battlefield) without dying$", Options);
        private static readonly Regex FirstOrSecond = new Regex("^(?<who>you (?:draw|cast)|an opponent (?:draws|casts)) (?<whose>your|their) (?<one>first|second|third) or (?<two>second|third|fourth) (?<what>card|spell) each turn$", Options);
        private static readonly Regex SameNameInGraveyard = new Regex("^(?<rest>an opponent casts .+ spell) with the same name as a card in their graveyard$", Options);
        private static readonly Regex NotTheFirst = new Regex("^you cast a spell during your turn other than your first spell that turn$", Options);
        private static readonly Regex TwoSubjects = new Regex($@"^(?<one>(?:~|an? |another |equipped |enchanted ).+?|~) or (?<two>(?:an? |another |equipped |enchanted ).+?) (?<does>(?:{EventVerbs})\b.*)$", Options);
        private static readonly Regex TwoSpells = new Regex("^(?<who>you|an opponent|a player) (?<does>casts?) (?<one>an? .+? spell) or (?<two>an? .+? spell)$", Options);
        private static readonly Regex CountersASpell = new Regex("^a spell or ability you control counters a spell$", Options);
        private static readonly Regex Connives = new Regex("^(?<who>.+?) connives$", Options);
        private static readonly Regex GoesToExile = new Regex("^one or more cards are put into exile from your library and/or your graveyard$", Options);

        private List<TriggerCondition> ParseMoreEvents(string text)
        {
            foreach (var (from, to) in SameEvent)
            {
                if (from.IsMatch(text) && ParseEvent(from.Replace(text, to)) is List<TriggerCondition> same) return same;
                if (from.IsMatch(text)) ForgetEvent();
            }

            var match = SacrificesSeveral.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                _scope.ThatMuch = CountTogether(TriggerType.Sacrificed, filter);
                return One(new TriggerCondition(TriggerType.Sacrificed, TriggerSubject.Matching, filter) { Player = ParseSide(match.Groups["who"].Value), IsOncePerMoment = true, IsOncePerPlayer = true });
            }
            match = DealtToIt.Match(text);
            if (match.Success)
            {
                var isCombat = match.Groups["kind"].Value.Equals("combat", StringComparison.OrdinalIgnoreCase);
                var found = ParseEvent(match.Groups["who"].Value + " is dealt damage");
                return found == null || found.Any(f => f.Type != TriggerType.IsDealtDamage) ? null : Demand(found, (e, _) => e.IsCombatDamage == isCombat);
            }
            match = CopiesASpell.Match(text);
            if (match.Success)
            {
                var words = match.Groups["what"].Value;
                var noun = words.Length == 0 ? null : ParseNoun(words + "spell");
                if (words.Length > 0 && noun?.IsSpell != true) return null;
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.CopiesSpell, noun == null ? TriggerSubject.Anything : TriggerSubject.Matching, noun?.Filter) { Player = Side.You });
            }
            match = OwnGraveyard.Match(text);
            if (match.Success) return Demand(ParseEvent(match.Groups["who"].Value + " is put into a graveyard from the battlefield"), (e, c) => e.Card?.OwnerId == c.ControllerId);
            match = LeavesAlive.Match(text);
            if (match.Success)
            {
                var found = ParseEvent(match.Groups["who"].Value);
                return found == null || found.Any(f => f.Type != TriggerType.LeavesBattlefield) ? null : Demand(found, (e, _) => !e.IsDeath);
            }
            match = SameNameInGraveyard.Match(text);
            if (match.Success) return DemandOfSpell(match.Groups["rest"].Value, (e, c) => e.PlayerId != null && c.State.GetPlayer(e.PlayerId.Value).Graveyard.Any(card => card.Name == e.Card.Name));
            if (NotTheFirst.IsMatch(text))
            {
                return Demand(ParseEvent("you cast a spell"), (e, c) => c.State.ActivePlayerId == c.ControllerId && c.State.History.Count(h => h.Type == TriggerType.CastSpell && h.PlayerId == c.ControllerId && h != e) > 0);
            }
            if (CountersASpell.IsMatch(text))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.CountersSpell) { Player = Side.You });
            }
            match = Connives.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.Connives, subject, cards));
            }
            if (GoesToExile.IsMatch(text))
            {
                _scope.ThatPlayer = PlayerSet.You;
                return One(new TriggerCondition(TriggerType.PutIntoExile)
                {
                    Player = Side.You, IsOncePerMoment = true, Fits = (e, _) => e.CameFrom == ZoneType.Library || e.CameFrom == ZoneType.Graveyard
                });
            }

            match = FirstOrSecond.Match(text);
            if (match.Success)
            {
                string Say(string n) => $"{match.Groups["who"].Value} {match.Groups["whose"].Value} {match.Groups[n].Value} {match.Groups["what"].Value} each turn";
                return ParseBoth(Say("one"), Say("two"));
            }
            match = TwoSpells.Match(text);
            if (match.Success)
            {
                string Say(string n) => $"{match.Groups["who"].Value} {match.Groups["does"].Value} {match.Groups[n].Value}";
                var both = ParseBoth(Say("one"), Say("two"));
                // A spell that is both is still one spell.
                if (both?.Count == 2)
                {
                    var (one, before) = (both[0], both[1].Fits);
                    if (one.Type != TriggerType.CastSpell || one.Cards == null || one.Fits != null || one.NumberThisTurn > 0) return null;
                    both[1].Fits = (e, c) => (before == null || before(e, c)) && !one.Cards.Matches(e.Card, c);
                }
                return both;
            }
            match = TwoSubjects.Match(text);
            if (match.Success)
            {
                var does = match.Groups["does"].Value;
                var first = match.Groups["one"].Value;
                var both = ParseBoth($"{first} {does}", $"{match.Groups["two"].Value} {does}");
                // The card itself may also be what the second half is about.
                if (both == null || both.Count != 2 || both.Any(b => b.IsOncePerMoment)) return null;
                if (first == "~")
                {
                    var before = both[1].Fits;
                    both[1].Fits = (e, c) => (before == null || before(e, c)) && e.Card != c.Source;
                }
                return both;
            }
            return ParseThreeEvents(text) ?? ParseTailEvent(text) ?? ParseLateEvent(text) ?? ParseManaEvent(text) ?? ParseWiderEvent(text);
        }

        private List<TriggerCondition> ParseBoth(string one, string two)
        {
            ForgetEvent();
            var first = ParseEvent(one);
            if (first == null) return null;
            var meaning = _scope;
            ForgetEvent();
            var second = ParseEvent(two);
            if (second == null) return null;
            KeepSharedMeaning(meaning, AreAboutThemselves(first.Concat(second)));
            return first.Concat(second).ToList();
        }

        // ---------------------------------------------------------------- What a permanent is like

        private static readonly Regex ThirdQualifier = new Regex("^(?<rest>.+?),? (?:(?<dressed>that(?:'s| is| are) enchanted or equipped)|(?<aura>that(?:'s| is| are) enchanted by an Aura you control)|(?<equal>with power equal to its toughness)|" +
            "with base power (?<base>\\d+)|(?<owned>owned by another player))$", Options);

        private static bool AddMoreQualifiers(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = ThirdQualifier.Match(text);
            if (!match.Success) return AddCostQualifier(ref text, conditions) || AddTailQualifier(ref text, conditions) || AddTailWordingQualifier(ref text, conditions) || AddLateQualifier(ref text, conditions);
            if (match.Groups["dressed"].Success) conditions.Add((card, _) => card.FindAttachments().Any());
            else if (match.Groups["aura"].Success) conditions.Add((card, c) => card.FindAttachments().Any(a => a.Type == "Aura" && a.ControllerId == c.ControllerId));
            else if (match.Groups["equal"].Success) conditions.Add((card, _) => card.Power == card.Toughness);
            else if (match.Groups["owned"].Success) conditions.Add((card, c) => card.OwnerId != c.ControllerId);
            else
            {
                var power = int.Parse(match.Groups["base"].Value);
                conditions.Add((card, _) => card.Effective.BasePower == power);
            }
            text = match.Groups["rest"].Value;
            return true;
        }

        // ---------------------------------------------------------------- More conditions

        private static readonly Regex MostLife = new Regex("^(?:you have|(?<they>that player has)) the most life or (?:(?:are|is) )?tied for most life$", Options);
        private static readonly Regex HasCounters = new Regex("^~ has (?<type>[a-z]+) counters on it$", Options);
        private static readonly Regex OpponentsHaveNone = new Regex("^your opponents control no (?<what>.+)$", Options);

        private Condition ParseFifthCondition(string text)
        {
            var match = MostLife.Match(text);
            if (match.Success)
            {
                var who = match.Groups["they"].Success ? _scope.ThatPlayer : PlayerSet.You;
                return who == null ? null : new Condition(text, c => who.Find(c).Any(p => c.State.LivingPlayers.All(o => o.Life <= p.Life)));
            }
            match = HasCounters.Match(text);
            if (match.Success && !Regex.IsMatch(match.Groups["type"].Value, "^(?:no|more|the)$", Options))
            {
                var type = match.Groups["type"].Value.ToLowerInvariant();
                return new Condition(text, c => c.Source.GetCounters(type) > 0);
            }
            match = OpponentsHaveNone.Match(text);
            if (match.Success && ParsePermanents(match.Groups["what"].Value) is CardFilter filter && filter.Side == Side.Any)
            {
                return new Condition(text, c => !c.State.Battlefield.Any(card => card.ControllerId != c.ControllerId && filter.Matches(card, c)));
            }
            return ParseStapleCondition(text) ?? ParseTailCondition(text) ?? ParseTailWordingCondition(text) ?? ParseLateCondition(text) ?? ParseOtherCondition(text) ?? ParseWiderCondition(text) ?? ParseSentenceCondition(text);
        }
    }
}

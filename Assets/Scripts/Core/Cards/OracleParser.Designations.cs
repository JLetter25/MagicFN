using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Things that a permanent or the game can be, such as prepared, unlocked, monstrous, saddled and night, and the keywords
    // that came with them.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Keywords

        /// <summary>Keywords that stand for sentences, or for a small part of the engine of their own.</summary>
        private bool TryNewKeyword(Match match, string text)
        {
            var name = match.Groups["name"].Value.ToLowerInvariant();
            var number = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : 0;
            var hasCost = match.Groups["cost"].Success;
            if (hasCost || _isSpell) return false;
            switch (name)
            {
                case "job select": return Expand("When ~ enters, create a 1/1 colorless Hero creature token, then attach ~ to it.");
                case "ravenous":
                    // Its X is known as it enters, and the ability that draws a card remembers it.
                    if (!_hasX || _behavior.Enters?.CounterType != null) return false;
                    return Expand("~ enters with X +1/+1 counters on it.", "When ~ enters, if X is 5 or more, draw a card.");
                case "living metal":
                    _behavior.Statics.Add(new StaticAbility(text) { AppliesTo = TriggerSubject.Source, Condition = Condition.YourTurn, Change = new Modification { AddTypes = new[] { "Artifact", "Creature" } } });
                    return true;
                case "increment":
                    AddTrigger(text, new TriggerCondition(TriggerType.CastSpell) { Player = Side.You }, new AddCounters(CardSet.Source, CounterType.PlusOnePlusOne, 1), new Condition("more mana was spent than its power or toughness",
                        c => c.Source.IsCreature && c.Trigger?.Item != null && c.Trigger.Item.ManaSpent.Count > Math.Min(c.Source.Power, c.Source.Toughness)));
                    return true;
                case "exploit":
                    AddTrigger(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Exploit());
                    return true;
                case "saddle" when number > 0:
                    _behavior.Activated.Add(new ActivatedAbility(text, new Cost { TapPower = number }, new Mode(text,
                        new Act(c => c.Game.Saddle(c.Source.InstanceId, c.Paid.Where(p => p.Kind == CostKind.Tap).Select(p => (p.Card.CardId, p.Card.ZoneChangeCount)).ToList())))) { IsSorcerySpeed = true });
                    return true;
                case "graft" when number > 0:
                    return _behavior.Enters?.CounterType == null && Expand($"~ enters with {(number == 1 ? "a +1/+1 counter" : Wording.Number(number) + " +1/+1 counters")} on it.",
                        "Whenever another creature enters, if ~ has a +1/+1 counter on it, you may move a +1/+1 counter from ~ onto that creature.");
                case "devour" when number > 0:
                    if (_behavior.Enters?.CounterType != null || _behavior.Enters?.Devours > 0) return false;
                    _behavior.Enters = _behavior.Enters ?? new EntersRule();
                    _behavior.Enters.Devours = number;
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Effects

        private static readonly Rule[] DesignationRules =
        {
            new Rule("(?<cards>.+?) becomes (?<not>un)?prepared", (p, m) => p.On(m, c => new Act(x => { foreach (var card in c.Find(x)) x.Game.SetPrepared(card.InstanceId, !m.Groups["not"].Success); }))),
            new Rule("(?<cards>.+?) becomes saddled(?: until end of turn)?", (p, m) => p.On(m, c => new Act(x => { foreach (var card in c.Find(x)) x.Game.Saddle(card.InstanceId, Array.Empty<(int, int)>()); }))),
            new Rule("monstrosity (?<n>#)", (p, m) => p._isSpell ? null : p.With(m, n => new Act(c => { if (c.IsSourceStillThere) c.Game.BecomeMonstrous(c.Source.InstanceId, Math.Max(0, n.Evaluate(c))); }))),
            new Rule("it becomes (?<what>day|night)", (p, m) => new Act(c => c.Game.SetNight(m.Groups["what"].Value.Equals("night", StringComparison.OrdinalIgnoreCase)))),
            new Rule("unlock a locked door of (?<cards>.+)", (p, m) => p.On(m, c => new UnlockDoor(c)))
        };

        // ---------------------------------------------------------------- Events

        private List<TriggerCondition> ParseDesignationEvent(string text)
        {
            switch (text.ToLowerInvariant())
            {
                case "you unlock this door":
                    _scope.Mention(CardSet.Source);
                    // Only the half with this text, and not the other one.
                    var name = _name;
                    return One(new TriggerCondition(TriggerType.UnlocksDoor, TriggerSubject.Source) { Fits = (e, _) => e.Door == name });
                case "you fully unlock a room":
                    return One(new TriggerCondition(TriggerType.UnlocksDoor) { Player = Side.You, Fits = (e, _) => e.IsFullyUnlocked });
                case "you unlock a door":
                    return One(new TriggerCondition(TriggerType.UnlocksDoor) { Player = Side.You });
                case "~ becomes monstrous":
                    _scope.Mention(CardSet.Source);
                    _scope.X = Amount.FromTrigger;
                    return One(new TriggerCondition(TriggerType.BecomesMonstrous, TriggerSubject.Source));
                case "day becomes night or night becomes day": return One(new TriggerCondition(TriggerType.DayChanges));
                case "~ exploits a creature":
                    _scope.Mention(CardSet.Source);
                    _scope.Sacrificed = CardSet.TriggerCard;
                    return One(new TriggerCondition(TriggerType.Exploits) { Fits = (e, c) => e.Source == c.Source });
                case "a creature you control exploits a creature":
                    return One(new TriggerCondition(TriggerType.Exploits) { Player = Side.You });
                case "~ becomes saddled for the first time each turn":
                    _scope.Mention(CardSet.Source);
                    return One(new TriggerCondition(TriggerType.BecomesSaddled, TriggerSubject.Source));
            }
            var match = Regex.Match(text, "^(?<rest>.+ attacks) while saddled$", Options);
            return match.Success ? Demand(ParseEvent(match.Groups["rest"].Value), (e, _) => e.Card.IsSaddled) : null;
        }

        // ---------------------------------------------------------------- Conditions

        private Condition ParseDesignationCondition(string text)
        {
            var match = Regex.Match(text, "^(?:~|it|this creature)(?: is|'s) (?<not>not |n't )?(?<what>monstrous|saddled|prepared)$", Options);
            if (!match.Success) match = Regex.Match(text, "^(?:~|it) (?<not>isn't) (?<what>monstrous|saddled|prepared)$", Options);
            if (match.Success && (text[0] == '~' || _scope.It == null || _scope.It.Text == CardSet.Source.Text))
            {
                var what = match.Groups["what"].Value.ToLowerInvariant();
                var found = new Condition(text, c => what == "monstrous" ? c.IsSourceMonstrous : what == "saddled" ? c.IsSourceSaddled : c.Source.PreparedCopyId != null);
                return match.Groups["not"].Success ? found.Not : found;
            }
            switch (text.ToLowerInvariant())
            {
                case "it's night": return new Condition(text, c => c.State.IsNight == true);
                case "it's day": return new Condition(text, c => c.State.IsNight == false);
                case "it's neither day nor night": return new Condition(text, c => c.State.IsNight == null);
            }
            return null;
        }

        /// <summary>"~ enters prepared." and "If it's neither day nor night, it becomes day as ~ enters."</summary>
        private bool TryDesignationLine(string line)
        {
            if (_isSpell) return false;
            if (Regex.IsMatch(line, @"^~ enters prepared\.$", Options))
            {
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                return _behavior.Enters.IsPrepared = true;
            }
            if (!Regex.IsMatch(line, @"^If it's neither day nor night, it becomes day as ~ enters\.$", Options)) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            return _behavior.Enters.StartsDay = true;
        }
    }
}

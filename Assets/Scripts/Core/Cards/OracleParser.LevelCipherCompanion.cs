using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Level up with the levels below it (702.87 and 711), cipher (702.99) and companion (702.139).
    internal sealed partial class OracleParser
    {
        private static readonly Regex LevelUp = new Regex(@"^level up(?: |—)(?<cost>[^.]+)\.?$", Options);
        private static readonly Regex LevelRange = new Regex(@"^LEVEL (?<from>\d+)(?:-(?<to>\d+)|\+)$", RegexOptions.CultureInvariant);
        private static readonly Regex LevelStats = new Regex(@"^(?<power>\d+)/(?<toughness>\d+)$", RegexOptions.CultureInvariant);

        // ---------------------------------------------------------------- Level up

        /// <summary>The level that the lines being read belong to, or null above the first one.</summary>
        private Condition _levelRange;

        private bool TryLevelUp(string text)
        {
            var match = LevelUp.Match(text);
            var cost = match.Success && !_isSpell ? ParseCost(match.Groups["cost"].Value) : null;
            if (cost == null) return false;
            _behavior.Activated.Add(new ActivatedAbility(text, cost, new Mode("Put a level counter on ~.", new AddCounters(CardSet.Source, CounterType.Level, 1))) { IsSorcerySpeed = true });
            return true;
        }

        /// <summary>"LEVEL 1-4", "1/2" and the abilities below them. Null when the line does not belong to a level.</summary>
        private bool? TryLevelerLine(string original)
        {
            var range = LevelRange.Match(original.Trim());
            if (range.Success)
            {
                var (from, to) = (int.Parse(range.Groups["from"].Value), range.Groups["to"].Success ? int.Parse(range.Groups["to"].Value) : int.MaxValue);
                var name = to == int.MaxValue ? $"{from} or more level counters" : $"{from} to {to} level counters";
                _levelRange = new Condition(name, c => c.Source.GetCounters(CounterType.Level) >= from && c.Source.GetCounters(CounterType.Level) <= to);
                return true;
            }
            if (_levelRange == null) return null;
            var stats = LevelStats.Match(original.Trim());
            if (!stats.Success) return TryLineWhile(_levelRange, original, original);
            _behavior.Statics.Add(new StaticAbility(original)
            {
                AppliesTo = TriggerSubject.Source, Condition = _levelRange,
                Change = new Modification { SetPower = int.Parse(stats.Groups["power"].Value), SetToughness = int.Parse(stats.Groups["toughness"].Value) }
            });
            return true;
        }

        // ---------------------------------------------------------------- Cipher

        private bool TryCipher(string text)
        {
            if (!Keyword.Is(text, "Cipher") || !_isSpell || _behavior.Spell != null || _spellModes.Count == 0) return false;
            _spellModes.Add(new Mode("Cipher", new EncodeSpell()));
            return true;
        }

        // ---------------------------------------------------------------- Companion

        private bool TryCompanion(string text)
        {
            var match = Regex.Match(text, @"^companion — (?<asks>.+?)\.?$", Options);
            if (!match.Success || !(Companions.Parse(match.Groups["asks"].Value) is CompanionRule rule)) return false;
            _behavior.Companion = rule;
            const string move = "Put it into your hand.";
            _behavior.Activated.Add(new ActivatedAbility(move, Cost.OfMana("{3}"), new Mode(move, new Act(c => c.Game.MoveCards(new[] { c.Source.InstanceId }, ZoneType.Hand))))
            {
                Zone = ZoneType.Command, IsSpecialAction = true, IsCompanionMove = true, IsSorcerySpeed = true, Condition = new Condition("it is your companion", c => c.Source.IsCompanion)
            });
            return true;
        }
    }
}

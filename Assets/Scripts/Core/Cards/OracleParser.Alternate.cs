using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Keywords that are about the other lines of the card: cleave and backup.
    internal sealed partial class OracleParser
    {
        /// <summary>The numbers of "Backup 1, backup 1".</summary>
        private readonly List<int> _backups = new List<int>();

        /// <summary>"You may cast this spell for its cleave cost. If you do, remove the words in square brackets."</summary>
        private void AddCleave(string oracleText)
        {
            if (_behavior.Alternate == null) return;
            var lines = SplitLines(Regex.Replace(oracleText, @" ?\[[^\]]*\]", "", RegexOptions.CultureInvariant)).ToList();
            var text = string.Join("\n", lines.Skip(1));
            var meaning = Parse(_name, "", _typeLine, text);
            (_behavior.Alternate.Text, _behavior.Alternate.Meaning) = (text, meaning);
            if (meaning.UnimplementedLines.Count == 0) return;
            _behavior.Alternate = null;
            _behavior.ImplementedLines.Remove(SplitLines(oracleText).First());
            _behavior.UnimplementedLines.Add(SplitLines(oracleText).First());
        }

        private static readonly Regex AwakenLine = new Regex(@"^Awaken (?<n>\d+)—(?<cost>(?:\{[^}]+\})+)(?: \(.*\))?$", Options);

        /// <summary>"If you cast this spell for its awaken cost, also put six +1/+1 counters on target land you control, and it becomes a 0/0 Elemental creature with haste. It's still a land."</summary>
        private void AddAwaken(string oracleText)
        {
            if (_behavior.Alternate?.Name != AlternateFace.Awaken) return;
            var lines = SplitLines(oracleText).ToList();
            var line = lines.First(o => AwakenLine.IsMatch(o));
            var number = AwakenLine.Match(line).Groups["n"].Value;
            var text = string.Join("\n", lines.Where(o => o != line).Append($"Put {number} +1/+1 counters on target land you control. It becomes a 0/0 Elemental creature with haste that's still a land."));
            var meaning = Parse(_name, "", _typeLine, text);
            (_behavior.Alternate.Text, _behavior.Alternate.Meaning) = (text, meaning);
            if (meaning.UnimplementedLines.Count == 0) return;
            _behavior.Alternate = null;
            _behavior.ImplementedLines.Remove(line);
            _behavior.UnimplementedLines.Add(line);
        }

        private bool TryAwaken(string line)
        {
            var match = AwakenLine.Match(line);
            if (match.Success && _isSpell) _behavior.Alternate = new AlternateFace(AlternateFace.Awaken) { Cost = ManaCost.Parse(match.Groups["cost"].Value) };
            return match.Success && _isSpell;
        }

        private bool TryAlternateLine(string line)
        {
            var other = Regex.Match(line, @"^You may cast ~ from your graveyard using its (?<name>bestow|mutate) ability\.$", Options);
            if (other.Success && string.Equals(_behavior.Alternate?.Name, other.Groups["name"].Value, StringComparison.OrdinalIgnoreCase))
            {
                return _behavior.Alternate.IsFromGraveyardToo = true;
            }
            // Two bonuses that are counted apart: "each get +1/+1 for each creature you control and +1/+1 for each Aura you control".
            var match = Regex.Match(line, @"^(?<who>[^.""]+? (?:gets?)) (?<one>\+\d+/\+\d+ for each [^.""]+?) and (?<two>\+\d+/\+\d+ for each [^.""]+)\.$", Options);
            return match.Success && !_isSpell && Expand($"{match.Groups["who"].Value} {match.Groups["one"].Value}.", $"{match.Groups["who"].Value} {match.Groups["two"].Value}.");
        }

        private static readonly Regex YourChoice = new Regex("^(?<before>.*?)your choice of (?<list>[^.]+?)(?<after> (?:until|on|to) .+)?$", Options);

        /// <summary>
        /// "Target creature gains your choice of flying, vigilance, or lifelink until end of turn": the same sentence once for each
        /// choice, of which one happens.
        /// </summary>
        private Effect ParseYourChoice(string text)
        {
            var match = YourChoice.Match(text);
            var choices = !match.Success ? Array.Empty<string>() : Regex.Split(match.Groups["list"].Value, ", or |, | or ", Options);
            if (choices.Length < 2) return null;
            // "A +1/+1, first strike, or trample counter": the first and last word belong to all of them.
            if (choices.Last().EndsWith(" counter", StringComparison.Ordinal) && choices.Take(choices.Length - 1).All(c => !c.EndsWith("counter", StringComparison.Ordinal)))
            {
                choices = choices.Select(c => "a " + Regex.Replace(Regex.Replace(c, "^an? ", "", Options), " counter$", "", Options) + " counter").ToArray();
            }
            var before = _scope;
            var modes = new List<(string, Effect)>();
            foreach (var choice in choices)
            {
                // Each reads the same target as the others.
                _scope = before.Copy();
                var effect = ParseClause(match.Groups["before"].Value + choice + match.Groups["after"].Value);
                if (effect == null || (modes.Count > 0 && _scope.Targets.Count != before.Targets.Count && choice.Contains("target")))
                {
                    _scope = before;
                    return null;
                }
                modes.Add((Capitalize(choice), effect));
            }
            return new ModalChoice(_who, modes.ToArray());
        }

        /// <summary>
        /// "When this creature enters, put a +1/+1 counter on target creature. If that's another creature, it gains the following
        /// abilities until end of turn."
        /// </summary>
        private void AddBackup(string oracleText)
        {
            if (_backups.Count == 0) return;
            var below = SplitLines(oracleText).SkipWhile(l => !l.StartsWith("Backup", StringComparison.Ordinal)).Skip(1).ToList();
            var given = new OracleParser("", "", "Creature") { _seldomLines = _seldomLines, _lastLines = _lastLines };
            foreach (var line in below) given.ParseLine(line);
            given.WriteNames("this creature");
            foreach (var count in _backups)
            {
                var text = $"Backup {count}";
                _behavior.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source),
                    new Mode(text, new Sequence(new AddCounters(CardSet.Target(), CounterType.PlusOnePlusOne, count), new Act(c =>
                    {
                        var others = CardSet.Target().Find(c).Where(o => o != c.Source).ToList();
                        if (others.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(others, new Modification { Abilities = given._behavior }, Duration.EndOfTurn, c.ControllerId));
                    })), new TargetSpec("target creature", CardFilter.Creature))));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Kinds of sentences that were found missing when two people played: permanents that turn into creatures, "for the
    // first time each turn", whose turn it is, exhaust, and mana with a purpose.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Permanents that are also creatures

        // "a 4/4 Elemental creature", "1/1 black creatures", "an artifact creature with power and toughness each equal to its mana value"
        private const string CreatureLook = @"(?:an? )?(?:(?<p>\d+)/(?<t>\d+) )?(?<words>(?:[A-Za-z'\-]+,? )*?)creatures?" +
            @"(?: with (?:base )?power and toughness (?:(?<p>\d+)/(?<t>\d+)|(?<value>each equal to its mana value)))?(?: with (?<keywords>[a-z ,]+?))?" +
            @"(?<keeps> in addition to (?:its|their) other (?:[a-z]+ )*types|,? (?:that's|that is|that are) still (?:an? )?(?:land|artifact|enchantment)s?)?";

        private static readonly Regex IsCreature = new Regex($@"^(?<who>[^,.""]+?) (?:is|are) {CreatureLook}(?<value> and (?:has|have) base power and (?:base )?toughness each equal to (?:its|their) mana value)?$", Options);

        /// <summary>"All lands are 1/1 creatures that are still lands" and the like, with everything they get apart from other abilities.</summary>
        private StaticAbility ParseIsCreature(string text, string line)
        {
            var match = IsCreature.Match(text);
            if (!match.Success) return null;
            var look = ReadCreatureLook(match, mayKeepStats: false);
            if (look == null) return null;
            var (subject, cards) = ParseSubject(match.Groups["who"].Value);
            return subject == TriggerSubject.Anything ? null : new StaticAbility(line) { AppliesTo = subject, Cards = cards, Change = look };
        }

        /// <summary>
        /// What <see cref="CreatureLook"/> describes. Null when a word is unknown, when it does not say how large the creature is, or
        /// when it may stop being what it was before: only "in addition to", "still" and "artifact creature" keep that (205.1b).
        /// </summary>
        private Modification ReadCreatureLook(Match m, bool mayKeepStats)
        {
            var types = new List<string> { "Creature" };
            var colors = new List<ManaType>();
            var isColorless = false;
            foreach (var word in m.Groups["words"].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and"))
            {
                if (ParseColor(word) is ManaType color) colors.Add(color);
                else if (word.Equals("colorless", StringComparison.OrdinalIgnoreCase)) isColorless = true;
                else if (ParseType(word) is string type && (type == "Artifact" || Subtypes.IsCreatureType(type))) types.Add(type);
                else return null;
            }
            if (!m.Groups["keeps"].Success && !types.Contains("Artifact")) return null;
            var keywords = m.Groups["keywords"].Success ? ParseKeywords(m.Groups["keywords"].Value) : new string[0];
            if (keywords == null || !(m.Groups["p"].Success || m.Groups["value"].Success || mayKeepStats)) return null;
            var look = new Modification { AddTypes = types, SetColors = colors.Count > 0 || isColorless ? colors : null, Keywords = keywords };
            if (m.Groups["p"].Success) (look.SetPower, look.SetToughness) = (int.Parse(m.Groups["p"].Value), int.Parse(m.Groups["t"].Value));
            else if (m.Groups["value"].Success) look.SetPower = look.SetToughness = new Amount("its mana value", c => c.Affected?.ManaValue ?? 0);
            return look;
        }

        private static readonly Rule[] PlaytestCardRules =
        {
            // "This Vehicle becomes an artifact creature." Without a time it stays that way.
            new Rule($@"(?<cards>[^,.""]+?) (?:becomes?|is|are) {CreatureLook}(?<eot> until end of turn)?", (p, m) =>
            {
                var isOwnVehicle = m.Groups["cards"].Value == "~" && p._typeLine.Contains("Vehicle") && m.Groups["words"].Value.Trim().Equals("artifact", StringComparison.OrdinalIgnoreCase);
                var look = p.ReadCreatureLook(m, isOwnVehicle);
                if (look == null) return null;
                return p.On(m, c => new ChangeUntilEot(c, _ => look) { Duration = m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent });
            })
        };

        // ---------------------------------------------------------------- When something happens

        private static readonly Regex FirstTime = new Regex("^(?<what>(?:you|an opponent|a player) (?:gains?|loses?) life) for the first time (?:each turn|(?<own>during each of (?:your|their) turns))$", Options);

        /// <summary>"An opponent loses life for the first time during each of their turns", "you activate an exhaust ability".</summary>
        private TriggerCondition ParsePlaytestEvent(string text)
        {
            var match = FirstTime.Match(text);
            if (match.Success)
            {
                var when = ParsePlayerEvent(match.Groups["what"].Value);
                when.NumberThisTurn = 1;
                if (match.Groups["own"].Success) when.Fits = (e, c) => c.State.ActivePlayerId == e.PlayerId;
                return when;
            }
            if (text.Equals("you activate a power-up ability", StringComparison.OrdinalIgnoreCase))
            {
                return new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility used && used.IsPowerUp };
            }
            if (text.Equals("you activate a boast ability", StringComparison.OrdinalIgnoreCase))
            {
                return new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility used && used.IsBoast };
            }
            if (!text.Equals("you activate an exhaust ability", StringComparison.OrdinalIgnoreCase)) return null;
            return new TriggerCondition(TriggerType.ActivatesExhaustAbility) { Player = Side.You };
        }

        /// <summary>"It's their turn", about the player who did something.</summary>
        private Condition ParsePlaytestCondition(string text)
        {
            var match = Regex.Match(text, "^it(?:'s| is)(?<not>(?: not|n't))? (?:their|that player's) turn$", Options);
            if (!match.Success) match = Regex.Match(text, "^it(?<not> isn't) (?:their|that player's) turn$", Options);
            if (!match.Success || !(_scope.ThatPlayer is PlayerSet who)) return null;
            var isTheirs = new Condition(text, c => who.Find(c).Any(p => p.PlayerId == c.State.ActivePlayerId));
            return match.Groups["not"].Success ? isTheirs.Not : isTheirs;
        }

        /// <summary>
        /// "Whenever a player casts a spell, ~ deals 4 damage to them." One card is always "it", so "them" is the player, and
        /// not the spell, which no damage can be dealt to.
        /// </summary>
        private PlayerSet ParseThemAsPlayer(string text) =>
            text.Equals("them", StringComparison.OrdinalIgnoreCase) && (_scope.It == null || _scope.It.Text == CardSet.TriggerCard.Text) ? _scope.ThatPlayer : null;

        // ---------------------------------------------------------------- Exhaust and power-up

        /// <summary>"Exhaust — {3}: ..." and "Power-up — {3}: ..." are activated abilities that each object can use only once.</summary>
        private bool TryExhaust(string line)
        {
            var isPowerUp = line.StartsWith("Power-up", StringComparison.Ordinal);
            var word = isPowerUp ? "Power-up — " : "Exhaust — ";
            if (!line.StartsWith(word, StringComparison.Ordinal)) return false;
            var (abilities, mana) = (_behavior.Activated.Count, _behavior.ManaOptions.Count);
            if (!TryLine(line.Substring(word.Length))) return false;
            if (_behavior.Activated.Count != abilities + 1 || _behavior.ManaOptions.Count != mana)
            {
                // The automatic payment knows no such limit. ExhaustsForMana reads the mana abilities.
                _behavior.Activated.RemoveRange(abilities, _behavior.Activated.Count - abilities);
                _behavior.ManaOptions.RemoveRange(mana, _behavior.ManaOptions.Count - mana);
                return false;
            }
            var ability = _behavior.Activated[abilities];
            (ability.IsExhaust, ability.IsPowerUp, ability.IsOnlyOnceEver) = (!isPowerUp, isPowerUp, ability.IsOnlyOnceEver || isPowerUp);
            ability.Text = word + ability.Text;
            return true;
        }

        // ---------------------------------------------------------------- Mana and numbers

        private static readonly Rule[] PlaytestPassages =
        {
            // "Add four mana of any one color. Spend this mana only to activate abilities."
            new Rule(@"(?<add>add\b[^.]*\.) Spend this mana only (?<limit>[^.]+)\.(?<kept> Until end of turn, you don't lose this mana as steps and phases end\.)?", (p, m) =>
            {
                if (!(p.ParseEffect(m.Groups["add"].Value + m.Groups["kept"].Value) is AddMana mana)) return null;
                return (mana.Restriction = p.ParseRestriction(m.Groups["limit"].Value)) == null ? null : mana;
            })
        };

        /// <summary>"The mana value of the sacrificed artifact" is "the sacrificed artifact's mana value", and so on.</summary>
        private Amount ParsePlaytestExpression(string text)
        {
            var match = Regex.Match(text, "^the (?<stat>power|toughness|mana value) of (?<what>the sacrificed (?:creature|permanent|artifact)|the chosen card|that (?:creature|card|permanent|spell|artifact|enchantment|land|token))$", Options);
            return match.Success ? ParseExpression($"{match.Groups["what"].Value}'s {match.Groups["stat"].Value}") : null;
        }
    }
}

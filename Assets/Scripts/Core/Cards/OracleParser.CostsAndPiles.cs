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
    // Costs that depend on the targets or on what else is paid, cards that are exiled face down to be played later, and exchanges.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- What the card itself costs

        private static readonly Regex IfCostsLess = new Regex(@"^If (?<if>[^.]+?), (?<rest>~ costs \{\d+\} less to cast)\.$", Options);
        private static readonly Regex LessForTarget = new Regex(@"^~ costs \{(?<n>\d+)\} less to cast if it targets (?<what>[^.]+)\.$", Options);
        private static readonly Regex MayPayAnyNumber = new Regex(@"^As an additional cost to cast ~, you may (?<verb>exile|sacrifice|tap) any number of (?<what>[^.]+?)\. ~ costs \{(?<n>\d+)\} less to cast for each (?:card|creature|permanent|artifact|land) (?:exiled|sacrificed|tapped) this way\.$", Options);
        private static readonly Regex LifeForOneSymbol = new Regex(@"^As an additional cost to cast (?<what>[a-z]+ permanent spells), you may pay 2 life\. Those spells cost \{(?<color>[WUBRG])\} less to cast if you paid life this way\. This effect reduces only the amount of [a-z]+ mana you pay\.$", Options);

        private bool TryUnusualCost(string line)
        {
            var match = IfCostsLess.Match(line);
            if (match.Success) return TryCastingLine($"{Capitalize(match.Groups["rest"].Value)} if {match.Groups["if"].Value}.");

            match = LessForTarget.Match(line);
            if (match.Success)
            {
                if (_behavior.CostsLessForTarget != null || !(ParseTargetOfCost(match.Groups["what"].Value) is CardFilter wanted)) return false;
                var less = int.Parse(match.Groups["n"].Value);
                _behavior.CostsLessForTarget = (target, c) => wanted.Matches(target, c) ? less : 0;
                return true;
            }

            match = MayPayAnyNumber.Match(line);
            if (match.Success)
            {
                if (_behavior.CastingOptions.Count > 0 || _behavior.AdditionalCost != null) return false;
                var (verb, what, each) = (match.Groups["verb"].Value.ToLowerInvariant(), match.Groups["what"].Value, int.Parse(match.Groups["n"].Value));
                var two = ParseCost($"{verb} two {what}");
                if (two == null || two.HasX || two.Mana != null || (two.SacrificeCount == 2 ? 1 : 0) + (two.ExileCount == 2 ? 1 : 0) + (two.TapCount == 2 ? 1 : 0) != 1) return false;
                _behavior.CastingOptions.Add(new CastingOption("Pay more")
                {
                    Variants = c => Enumerable.Range(1, (verb == "exile" ? c.Controller.Hand : c.Controller.Battlefield).Count(o => (two.Sacrifice ?? two.Exile ?? two.Tap).Matches(o, c))).Select(n => new CastingOption($"{Capitalize(verb)} {n}")
                    {
                        CostsLess = n * each,
                        Extra = verb == "sacrifice" ? new Cost { Sacrifice = two.Sacrifice, SacrificeCount = n } : verb == "exile" ? new Cost { Exile = two.Exile, ExileCount = n } : new Cost { Tap = two.Tap, TapCount = n }
                    })
                });
                return true;
            }

            match = LifeForOneSymbol.Match(line);
            if (!match.Success) return false;
            var noun = ParseNoun(match.Groups["what"].Value);
            if (noun == null || !noun.IsSpell) return false;
            // Two life in place of one of the symbols is the same as an additional cost that takes the symbol off.
            Always(line, new RuleChange(RuleType.PaysLifeForOneSymbol) { Player = Side.You, Cards = noun.Filter, ManaSymbol = $"{{{match.Groups["color"].Value.ToUpperInvariant()}}}" });
            return true;
        }

        /// <summary>"A creature", "one or more commanders you control" and "~" as what something targets.</summary>
        private CardFilter ParseTargetOfCost(string text) => ParseRuleCards(Regex.Replace(text, "^one or more ", "", Options)) ?? ParsePermanents(Regex.Replace(text, "^(?:one or more|an?) ", "", Options));

        // ---------------------------------------------------------------- What other spells and abilities cost

        private static readonly StaticRule[] TargetCostRules =
        {
            new StaticRule(@"(?<what>[^""]*?spells) (?<who>you|your opponents) cast that target (?<target>[^"".]+?) cost \{(?<n>\d+)\} (?<how>less|more) to cast", (p, m) =>
            {
                var you = Regex.Match(m.Groups["target"].Value, "^you(?: or (?<more>.+))?$", Options);
                var isOnlyYou = you.Success && !you.Groups["more"].Success;
                var spells = p.ParseNoun(m.Groups["what"].Value);
                var wanted = isOnlyYou ? null : p.ParseTargetOfCost(you.Success ? you.Groups["more"].Value : m.Groups["target"].Value);
                if (spells == null || !spells.IsSpell || (wanted == null && !isOnlyYou)) return null;
                var (cost, isLess) = (ManaCost.Parse($"{{{m.Groups["n"].Value}}}"), m.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase));
                var caster = m.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase) ? Side.You : Side.Opponent;
                return new[] { new StaticAbility(m.Value) { CostChange = new CostChange(spells.Filter, caster, isLess ? cost : null, isLess ? null : cost) { IfTarget = wanted, IfTargetsYou = you.Success } } };
            }),
            new StaticRule(@"(?:(?<equip>equip) |(?<of>activated )?)abilities (?:(?<who>you|your opponents) activate|of (?<cards>[^"".]+?)) that target (?<target>[^"".]+?) cost \{(?<n>\d+)\} (?<how>less|more) to activate", (p, m) =>
            {
                var wanted = p.ParseTargetOfCost(m.Groups["target"].Value);
                var cards = m.Groups["cards"].Success ? p.ParseRuleCards(m.Groups["cards"].Value) : null;
                if (wanted == null || (m.Groups["cards"].Success && cards == null)) return null;
                var n = int.Parse(m.Groups["n"].Value);
                return Only(m, new RuleChange(RuleType.AbilitiesCostLess)
                {
                    Player = m.Groups["who"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : m.Groups["who"].Success ? Side.You : Side.Any,
                    OnlyEquip = m.Groups["equip"].Success, Cards = cards, IfTarget = wanted, Amount = m.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase) ? n : -n
                });
            })
        };

        // ---------------------------------------------------------------- Cards that are exiled face down

        private static readonly Regex LookAndExile = new Regex(@"\b(?<look>looks? at) the top (?<cards>(?:[a-z]+ )?cards?) of (?<whose>[^.,""]+? library)(?:,| and|,? then|, and then) (?<exile>exiles?) (?:it|them|those cards) face down", Options);
        private static readonly Regex PlayWhileExiled = new Regex(@"\bFor as long as (?<which>that card|those cards|it|they) remains? exiled, you may (?<verb>play|cast) (?:it|them)\b", Options);

        /// <summary>Whoever has looked at a card before it was exiled face down may look at it for as long as it stays there (406.3).</summary>
        private static string JoinFaceDown(string line)
        {
            if (line.IndexOf("exile", StringComparison.OrdinalIgnoreCase) < 0) return line;
            line = LookAndExile.Replace(line, m => $"{(m.Groups["look"].Value[0] == 'L' ? "Exile" : "exile")}{(m.Groups["look"].Value.EndsWith("s", StringComparison.Ordinal) ? "s" : "")} the top {m.Groups["cards"].Value} of {m.Groups["whose"].Value} face down after looking at them");
            line = PlayWhileExiled.Replace(line, m =>
            {
                var isOne = m.Groups["which"].Value.StartsWith("it", StringComparison.OrdinalIgnoreCase) || m.Groups["which"].Value.EndsWith("card", StringComparison.OrdinalIgnoreCase);
                return $"You may {m.Groups["verb"].Value} {(isOne ? "that card" : "those cards")} for as long as {(isOne ? "it remains" : "they remain")} exiled";
            });
            return Regex.Replace(line, @"\byou may look at and play (?=that card|those cards)", m => m.Value.Replace("look at and ", ""), Options);
        }

        private static readonly Rule[] PilePassages =
        {
            new Rule(@"Look at the top (?<n>#) cards of (?<whose>your|that player's|target opponent's|target player's|their) library(?:,|\.) (?:then )?exile (?<k>one|two|three|four)(?: of them)? face down(?:,|\.)?(?: then| and)? put the (?:rest|others?) (?<where>on the bottom of (?:your|that|their) library(?: in (?<order>any|a random) order)?|into (?:their|your|that player's) graveyard)\.(?<rest>.*)", (p, m) =>
            {
                var whose = m.Groups["whose"].Value.ToLowerInvariant().Replace("'s", "");
                var who = whose == "your" ? PlayerSet.You : p.ParsePlayers(whose == "their" ? "that player" : whose);
                var count = p.ParseNumber(m.Groups["n"].Value);
                if (who == null || count == null) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new ExileFromTop(who, count, ParseWord(m.Groups["k"].Value.ToLowerInvariant()))
                {
                    RestToGraveyard = m.Groups["where"].Value.StartsWith("into", StringComparison.OrdinalIgnoreCase),
                    IsInAnyOrder = m.Groups["order"].Value.Equals("any", StringComparison.OrdinalIgnoreCase)
                });
            })
        };

        // ---------------------------------------------------------------- Exchanges

        private static readonly Regex ExchangeTwo = new Regex("^exchange control of (?:(?<both>two target [^,]+?)|(?<one>.+?) and (?<other>.+))$", Options);

        private static readonly Regex TargetSpell = new Regex(@"^target [^.""]*\bspell$", Options);

        private Effect ParseExchange(string text)
        {
            var match = ExchangeTwo.Match(text);
            if (!match.Success) return null;
            if (match.Groups["both"].Success)
            {
                if (Regex.IsMatch(text, "different players|that share", Options)) return null;
                return ParseCards(match.Groups["both"].Value) is CardSet both ? new ExchangeControl(both, null) : null;
            }
            if (TargetSpell.IsMatch(match.Groups["one"].Value))
            {
                var spell = AddStackTarget(match.Groups["one"].Value);
                if (spell < 0 || ParseCards(match.Groups["other"].Value) == null || _scope.Targets.Count != spell + 2) return null;
                return new Script(c => LastMiddleStack.TradeForSpell(c, spell, CardSet.Target(spell + 1), false));
            }
            var one = ParseCards(match.Groups["one"].Value);
            var other = one == null ? null : ParseCards(match.Groups["other"].Value);
            return other == null ? null : new ExchangeControl(one, other);
        }
    }
}

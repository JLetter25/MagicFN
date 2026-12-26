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
    // Wordings about damage that is prevented, wholly or in part, and damage that can't be.
    internal sealed partial class OracleParser
    {
        private const string DamageKind = "(?<kind>combat |noncombat )?damage";

        /// <summary>What happens with the damage, and what else is done because of it.</summary>
        private const string Prevented = @"prevent (?:(?<all>that damage)|all but (?<rest>\d+) of that damage|(?<part>\d+) of that damage|half that damage, rounded (?<round>up|down))(?:(?: and |\. )(?<then>.+))?";

        private static readonly StaticRule[] DamageStaticRules =
        {
            new StaticRule($@"Prevent all {DamageKind} that would be dealt(?:(?<both> to and dealt by) (?<cards>.+?)|(?: to (?<to>.+?))?(?: by (?<by>.+?))?)(?<turn> during your turn)?", (p, m) =>
            {
                var who = m.Groups[m.Groups["both"].Success ? "cards" : "to"];
                var to = p.PreventAll(m);
                if (who.Success && !p.SetHarmed(to, who.Value)) return null;
                if (m.Groups["by"].Success && !p.SetDealer(to, m.Groups["by"].Value)) return null;
                if (!m.Groups["both"].Success) return DuringYourTurn(m, Rules(m, to));
                var by = p.PreventAll(m);
                return p.SetDealer(by, who.Value) ? DuringYourTurn(m, Rules(m, to), Rules(m, by)) : null;
            }),
            new StaticRule($"Prevent all {DamageKind} (?:that )?(?<by>.+?) would deal(?: to (?<to>.+?))?", (p, m) =>
            {
                var rule = p.PreventAll(m);
                return p.SetDealer(rule, m.Groups["by"].Value) && (!m.Groups["to"].Success || p.SetHarmed(rule, m.Groups["to"].Value)) ? Only(m, rule) : null;
            }),
            new StaticRule($"If (?<by>.+?) would deal {DamageKind}(?: to (?<to>.+?))?, {Prevented}", (p, m) =>
            {
                var rule = p.PreventAll(m);
                // "A source" stands for each of them, and "damage" for everything that is dealt at the same time.
                rule.IsForEachSource = true;
                return p.SetDealer(rule, m.Groups["by"].Value) && (!m.Groups["to"].Success || p.SetHarmed(rule, m.Groups["to"].Value)) && p.SetPrevented(rule, m) ? Only(m, rule) : null;
            }),
            new StaticRule($"If (?:{DamageKind} would be dealt to (?<to>.+?)|(?<to>.+?) would be dealt {DamageKind})(?<while> while it has an? (?<counter>[^ ]+) counter on it)?, {Prevented}", (p, m) =>
            {
                var rule = p.PreventAll(m);
                if (!p.SetHarmed(rule, m.Groups["to"].Value) || !p.SetPrevented(rule, m)) return null;
                if (m.Groups["while"].Success)
                {
                    if (!(rule.HarmedCards is CardFilter cards)) return null;
                    var counter = m.Groups["counter"].Value;
                    rule.HarmedCards = new CardFilter(cards.Text) { Where = (card, c) => card.GetCounters(counter) > 0 && cards.Matches(card, c) };
                }
                return Only(m, rule);
            }),
            new StaticRule("(?<combat>combat )?damage(?: that would be dealt by (?<by>.+?))? can't be prevented", (p, m) =>
            {
                var rule = new RuleChange(RuleType.DamageCannotBePrevented) { OnlyCombat = m.Groups["combat"].Success };
                return !m.Groups["by"].Success || p.SetDealer(rule, m.Groups["by"].Value) ? Only(m, rule) : null;
            }),
            new StaticRule("All damage is dealt(?<you> to you)? as though its source had (?<keyword>wither|infect)", (p, m) => Only(m, new RuleChange(RuleType.DamageHasKeyword)
            {
                Keyword = Capitalize(m.Groups["keyword"].Value.ToLowerInvariant()), OnlyToPlayers = m.Groups["you"].Success, Harmed = m.Groups["you"].Success ? Side.You : Side.Any
            })),
            new StaticRule("You don't lose the game for having 0 or less life", (p, m) => Only(m, new RuleChange(RuleType.SurvivesWithoutLife) { Player = Side.You }))
        };

        private static readonly Rule[] DamageCardRules =
        {
            new Rule($"prevent all {DamageKind} (?:that would be dealt (?:(?<both>to and dealt by)|(?<to>to)|by) (?<cards>target .+?)|(?<cards>target .+?) would deal) until your next turn", (p, m) => p.On(m, c => new PreventDamage(c)
            {
                OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase), DealtBy = !m.Groups["to"].Success, DealtTo = m.Groups["to"].Success || m.Groups["both"].Success, Duration = Duration.UntilYourNextTurn
            })),
            new Rule("prevent all (?<combat>combat )?damage that would be dealt to (?<cards>those (?:creatures|permanents)) this turn", (p, m) => p.On(m, c => new PreventDamage(c) { OnlyCombat = m.Groups["combat"].Success, DealtTo = true })),
            new Rule("prevent all (?<combat>combat )?damage (?<cards>target .+?) would deal this turn", (p, m) => p.On(m, c => new PreventDamage(c) { OnlyCombat = m.Groups["combat"].Success, DealtBy = true })),
            new Rule(@"prevent the next (?<n>\d+|X) damage that would be dealt to (?<to>.+?) this turn", (p, m) => p.With(m, n => p.ParseHarmed(m.Groups["to"].Value) is Func<EffectContext, IEnumerable<GameTarget>> to ? new ShieldFromDamage(n, to) : null)),
            new Rule(@"the next time an? (?:(?<what>[a-z ]+) )?source of your choice would deal damage(?: to (?<to>you|any target|target .+?))? this turn, prevent that damage", (p, m) =>
            {
                var kind = m.Groups["what"].Success ? new RuleChange(RuleType.Damage) : null;
                if (kind != null && !p.SetDealer(kind, m.Groups["what"].Value + " source")) return null;
                var to = m.Groups["to"].Success ? p.ParseHarmed(m.Groups["to"].Value) : null;
                return to == null && m.Groups["to"].Success ? null : p.Run(c => SingleCards.PreventFromChosenSource(c, kind?.Cards, to, null));
            })
        };

        private RuleChange PreventAll(Match m) => new RuleChange(RuleType.Damage)
        {
            Prevents = true,
            OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase),
            OnlyNoncombat = m.Groups["kind"].Value.StartsWith("non", StringComparison.OrdinalIgnoreCase)
        };

        private static StaticAbility[] DuringYourTurn(Match m, params StaticAbility[] rules)
        {
            if (m.Groups["turn"].Success) foreach (var rule in rules) rule.Condition = Condition.YourTurn;
            return rules;
        }

        /// <summary>Whom or what the damage would be dealt to: "you", "~", "you and creatures you control".</summary>
        private bool SetHarmed(RuleChange rule, string text)
        {
            text = text.Trim();
            switch (text.ToLowerInvariant())
            {
                case "you": (rule.Harmed, rule.OnlyToPlayers) = (Side.You, true); return true;
                case "a permanent or player": case "a player or permanent": return true;
                case "a player": case "players": rule.OnlyToPlayers = true; return true;
                case "an opponent": (rule.Harmed, rule.OnlyToPlayers) = (Side.Opponent, true); return true;
                case "an opponent or a permanent an opponent controls": rule.Harmed = Side.Opponent; return true;
            }
            var both = Regex.Match(text, "^you (?:and|or)(?<other> other| another)? (?:an? )?(?<what>.+ you control)$", Options);
            if (both.Success)
            {
                var kinds = ParseSubject(both.Groups["what"].Value).Cards;
                if (kinds == null) return false;
                var isOther = both.Groups["other"].Success;
                rule.Harmed = Side.You;
                rule.HarmedCards = new CardFilter(text) { Where = (card, c) => (!isOther || card != c.Source) && kinds.Matches(card, c) };
                rule.IncludesPlayer = true;
                return true;
            }
            rule.HarmedCards = ParseRuleCards(Regex.Replace(text, "^another ", "other ", Options));
            return rule.HarmedCards != null;
        }

        /// <summary>What would deal the damage: "a source you control", "black and/or red sources", "a spell", "creatures".</summary>
        private bool SetDealer(RuleChange rule, string text)
        {
            text = Regex.Replace(text.Trim(), "^(?:an?|any) ", "", Options);
            var source = Regex.Match(text, "^(?:(?<colors>[a-z/ ]+) )?(?:sources?|(?<spell>spells?))(?: (?:(?<you>you control)|(?<they>you don't control|an opponent controls|your opponents control)))?$", Options);
            if (!source.Success) return (rule.Cards = ParseRuleCards(text)) != null;
            rule.Player = source.Groups["you"].Success ? Side.You : source.Groups["they"].Success ? Side.Opponent : Side.Any;
            var colors = Regex.Split(source.Groups["colors"].Value, " and/or | or | and ").Where(w => w.Length > 0).Select(ParseColor).ToList();
            if (colors.Contains(null)) return false;
            var isSpell = source.Groups["spell"].Success;
            if (isSpell || colors.Count > 0)
            {
                rule.Cards = new CardFilter(text) { Where = (card, _) => (!isSpell || card.Zone == ZoneType.Stack) && (colors.Count == 0 || colors.Any(o => card.Effective.Colors.Contains(o.Value))) };
            }
            return true;
        }

        private bool SetPrevented(RuleChange rule, Match m)
        {
            if (m.Groups["rest"].Success) rule.LeavesDamage = int.Parse(m.Groups["rest"].Value);
            if (m.Groups["part"].Success) rule.PreventsOnly = int.Parse(m.Groups["part"].Value);
            if (m.Groups["round"].Success) rule.PreventsHalf = m.Groups["round"].Value.Equals("up", StringComparison.OrdinalIgnoreCase) ? Rounding.Up : Rounding.Down;
            if (!m.Groups["then"].Success) return true;
            // "This way" counts what was really prevented. Everything else happens for damage that can't be prevented too (615.12).
            rule.ActsOnAllDamage = !m.Groups["then"].Value.Contains("prevented this way");
            rule.WhenPrevented = ParseWhenPrevented(m.Groups["then"].Value);
            return rule.WhenPrevented != null;
        }

        private static Action<IGameEffects, EffectContext, CardInstance, GameTarget, int> ParseWhenPrevented(string text)
        {
            const string where = "(?:(?<this>~)|it|him|her|that creature)";
            // The permanent that would have been dealt the damage, or else the one with the ability.
            int Find(Match m, EffectContext c, GameTarget target) => m.Groups["this"].Success ? c.Source.InstanceId : target.CardId ?? c.Source.InstanceId;

            var add = Regex.Match(text, $@"^put (?<n>that many|an?) (?<type>[^ ]+) counters? on {where}(?<each> for each 1 damage prevented this way)?$", Options);
            if (add.Success)
            {
                var isMany = add.Groups["each"].Success || add.Groups["n"].Value.Equals("that many", StringComparison.OrdinalIgnoreCase);
                return (game, c, _, target, amount) => game.AddCounters(Find(add, c, target), add.Groups["type"].Value, isMany ? amount : 1);
            }
            var remove = Regex.Match(text, $@"^remove (?<n>that many|an?) (?<type>[^ ]+) counters? from {where}$", Options);
            if (remove.Success)
            {
                var isMany = remove.Groups["n"].Value.Equals("that many", StringComparison.OrdinalIgnoreCase);
                return (game, c, _, target, amount) =>
                {
                    var card = game.State.GetCard(Find(remove, c, target));
                    var count = Math.Min(isMany ? amount : 1, card.GetCounters(remove.Groups["type"].Value));
                    if (count > 0) game.AddCounters(card.InstanceId, remove.Groups["type"].Value, -count);
                };
            }
            var mill = Regex.Match(text, "^(?:you )?mill (?<times>twice )?that many cards$", Options);
            if (mill.Success)
            {
                return (game, c, _, __, amount) => game.MoveCards(c.Controller.Library.Take(game.FindMillCount(c.ControllerId, amount * (mill.Groups["times"].Success ? 2 : 1))).Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
            }
            if (Regex.IsMatch(text, "^an opponent of your choice gains control of (?:it|~)$", Options)) return (game, c, _, __, ___) => game.DoAsItHappens(c.Source, new Script(LastMiddleScripts.GiveToOpponent));
            var radiates = Regex.Match(text, @"^remove that many (?<type>[^ ]+) counters from (?:it|~), then give each player a rad counter for each \k<type> counter removed this way$", Options);
            if (radiates.Success)
            {
                return (game, c, _, __, amount) =>
                {
                    var count = Math.Min(amount, c.Source.GetCounters(radiates.Groups["type"].Value));
                    if (count <= 0) return;
                    game.AddCounters(c.Source.InstanceId, radiates.Groups["type"].Value, -count);
                    foreach (var player in c.State.LivingPlayers.ToList()) game.AddPlayerCounters(player.PlayerId, CounterType.Rad, count);
                };
            }
            var draw = Regex.Match(text, "^(?:you|~'s controller) and that player each draw (?:that many cards|(?<half>half) that many cards, rounded (?<round>up|down))$", Options);
            if (draw.Success)
            {
                return (game, c, _, target, amount) =>
                {
                    var count = !draw.Groups["half"].Success ? amount : draw.Groups["round"].Value.Equals("up", StringComparison.OrdinalIgnoreCase) ? (amount + 1) / 2 : amount / 2;
                    var both = new PlayerSet("both players", o => o.State.TurnOrderFrom(o.State.ActivePlayerId).Where(p => p.PlayerId == o.ControllerId || p.PlayerId == target.PlayerId));
                    if (count > 0) game.DoAsItHappens(c.Source, new DrawCards(both, count));
                };
            }
            return null;
        }

        /// <summary>Whom a shield is for. Adds a target if there is one.</summary>
        private Func<EffectContext, IEnumerable<GameTarget>> ParseHarmed(string text)
        {
            if (text.Equals("any target", StringComparison.OrdinalIgnoreCase))
            {
                var index = _scope.Targets.Count;
                _scope.Targets.Add(TargetSpec.AnyTarget);
                return c => new[] { c.Targets[index] }.Where(t => !t.IsNone);
            }
            if (ParsePlayers(text) is PlayerSet players) return c => players.Find(c).Select(p => GameTarget.Player(p.PlayerId));
            return ParseCards(text) is CardSet cards ? c => cards.Find(c).Select(o => GameTarget.Card(o.InstanceId)) : (Func<EffectContext, IEnumerable<GameTarget>>)null;
        }
    }
}

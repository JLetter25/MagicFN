using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    // Curses and other Auras that enchant a player. Most sentences are read as if they were about any player, and then only
    // count for the one who is enchanted.
    internal sealed partial class OracleParser
    {
        private const string EnchantedPlayer = "enchanted (?:player|opponent)";

        private static bool IsEnchanted(EffectContext c, int? playerId) => playerId != null && c.Source.AttachedToPlayerId == playerId;

        private bool TryEnchantPlayer(string text)
        {
            var match = Regex.Match(text, "^enchant (?<who>player|opponent)$", Options);
            if (!match.Success) return false;
            var isOpponent = match.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase);
            _behavior.Enchant = new TargetSpec(isOpponent ? "an opponent to enchant" : "a player to enchant", null) { Players = isOpponent ? Side.Opponent : Side.Any };
            return true;
        }

        private List<TriggerCondition> ParseEnchantedPlayerEvent(string text)
        {
            if (!Regex.IsMatch(text, EnchantedPlayer, Options)) return null;
            List<TriggerCondition> found = null;
            if (Regex.IsMatch(text, $"^{EnchantedPlayer} is attacked$", Options)) found = DemandEnchantedDefender(ParseEvent("a player attacks a player"));
            else if (Regex.Match(text, $"^(?<rest>you attack) {EnchantedPlayer}$", Options) is var attack && attack.Success) found = DemandEnchantedDefender(ParseEvent(attack.Groups["rest"].Value + " a player"));
            else if (Regex.Match(text, $"^the beginning of (?:each of )?{EnchantedPlayer}'s (?<step>.+)$", Options) is var step && step.Success)
            {
                found = Demand(ParseEvent("the beginning of each player's " + step.Groups["step"].Value.TrimEnd('s')), (e, c) => IsEnchanted(c, c.State.ActivePlayerId));
            }
            else if (Regex.Match(text, $"^(?<what>.+?) {EnchantedPlayer} controls (?<rest>.+)$", Options) is var things && things.Success)
            {
                found = Demand(ParseEvent($"{things.Groups["what"].Value} {things.Groups["rest"].Value}"), (e, c) => IsEnchanted(c, e.Snapshot?.ControllerId ?? e.Card?.ControllerId));
            }
            else if (Regex.Match(text, $"^{EnchantedPlayer} (?<rest>.+)$", Options) is var does && does.Success)
            {
                found = Demand(ParseEvent("a player " + does.Groups["rest"].Value), (e, c) => IsEnchanted(c, e.PlayerId));
            }
            else if (Regex.Match(text, $"^(?<rest>.+ deals (?:combat )?damage to) {EnchantedPlayer}$", Options) is var damage && damage.Success)
            {
                found = Demand(ParseEvent(damage.Groups["rest"].Value + " a player"), (e, c) => IsEnchanted(c, e.PlayerId));
            }
            if (found != null) _scope.ThatPlayer = PlayerSet.Enchanted;
            return found;
        }

        private static List<TriggerCondition> DemandEnchantedDefender(List<TriggerCondition> events) =>
            Demand(events, (e, c) => FindAttack(e, c) is AttackingCreature attack && IsEnchanted(c, attack.DefendingPlayerId));

#pragma warning disable UAL0010, UAL0013 // Tables that never change.
        /// <summary>The engine looks these up for one player at a time.</summary>
        private static readonly HashSet<RuleType> RulesForOnePlayer = new HashSet<RuleType>
        {
            RuleType.CannotCast, RuleType.SpellLimit, RuleType.CannotGainLife, RuleType.LifeCannotChange, RuleType.DrawLimit, RuleType.CannotSearchLibraries, RuleType.OnlySorceryTiming, RuleType.OnlyOwnTurn
        };
#pragma warning restore UAL0010, UAL0013

        /// <summary>"Enchanted player can't gain life." The same rule for all players is known, and here it only counts for one of them.</summary>
        private bool TryEnchantedPlayerRule(string line)
        {
            var match = Regex.Match(line, $"^{EnchantedPlayer} (?<rest>(?:can't|can|don't|doesn't|skips?) .+)$", Options);
            if (!match.Success) return false;
            var rest = match.Groups["rest"].Value;
            var rules = new[] { "Players ", "Each player " }.Select(who => ParseStaticRules(who + rest)).FirstOrDefault(r => r != null);
            if (rules == null || rules.Any(r => r.Rule == null || r.Rule.Player != Side.Any || !RulesForOnePlayer.Contains(r.Rule.Type))) return false;
            foreach (var rule in rules) rule.Rule.IsOnlyForEnchanted = true;
            _behavior.Statics.AddRange(rules);
            return true;
        }

        /// <summary>
        /// Who attacks the player that a Curse triggered for: whoever controls a creature that is attacking that player when this is asked.
        /// Once all of them are gone, nobody does.
        /// </summary>
        private static readonly PlayerSet OpponentsAttackingThatPlayer = new PlayerSet("each opponent attacking that player", c =>
            (c.State.Combat?.Attackers ?? Array.Empty<AttackingCreature>()).Where(a => a.Target.PlayerId != null && a.Target.PlayerId == c.Trigger?.PlayerId)
            .Select(a => c.State.GetCard(a.CardId).ControllerId).Where(id => id != c.ControllerId).Distinct().Select(c.State.GetPlayer));

        /// <summary>"Whenever enchanted player is attacked, create a Gold token. Each opponent attacking that player does the same."</summary>
#pragma warning disable UAL0010, UAL0013 // Tables that never change.
        private static readonly Rule[] EnchantedPlayerPassages =
        {
            new Rule(@"(?<you>you )?(?<what>[^.]+)\. Each opponent attacking that player does the same\.", (p, m) =>
            {
                var own = p.ParsePredicate(PlayerSet.You, m.Groups["what"].Value);
                var theirs = own == null ? null : p.ParsePredicate(OpponentsAttackingThatPlayer, m.Groups["what"].Value);
                return theirs == null ? null : new Sequence(own, theirs);
            }),
            new Rule(@"untap all nonland permanents you control\. Each opponent attacking that player untaps all nonland permanents they control\.", (p, m) =>
                new Act(c =>
                {
                    var players = OpponentsAttackingThatPlayer.Find(c).Select(o => o.PlayerId).Append(c.ControllerId).ToList();
                    foreach (var card in c.State.Battlefield.Where(o => !o.Effective.HasType("Land") && players.Contains(o.ControllerId)).ToList()) c.Game.SetTapped(card.InstanceId, false);
                }))
        };
#pragma warning restore UAL0010, UAL0013
    }
}

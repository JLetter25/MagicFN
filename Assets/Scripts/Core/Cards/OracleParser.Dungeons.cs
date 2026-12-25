using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Dungeons and the initiative.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] DungeonPlayerRules =
        {
            new Rule("ventures? into the dungeon(?<twice> twice)?", (p, m) => m.Groups["twice"].Success ? new Sequence(new Venture(p._who), new Venture(p._who)) : (Effect)new Venture(p._who)),
            // "Each player loses 2 life unless they discard a card": each of them decides.
            new Rule("(?<what>[^,.]+?) unless (?:they|that player) (?<cost>(?:sacrifices?|discards?|exiles?|returns?) [^.]+)", (p, m) => p.IsYou ? null : p.EachUnless(m, p.ParsePredicate(PlayerSet.Deciding, ToBaseVerb(m.Groups["what"].Value) ?? m.Groups["what"].Value), p._who)),
            // "Sacrifice a creature, an artifact, and a land": one of each.
            new Rule("(?<cards>sacrifices? an? [a-z]+(?:, an? [a-z]+)*,? and an? [a-z]+)", (p, m) =>
            {
                var steps = Regex.Split(Regex.Replace(m.Groups["cards"].Value, "^sacrifices? ", "", Options), ",? and |, ", Options).Select(card => p.ParsePredicate(p._who, "sacrifice " + card)).ToArray();
                return steps.Contains(null) ? null : new Sequence(steps);
            }),
            new Rule("takes? the initiative", (p, m) =>
            {
                var who = p._who;
                return new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) c.Game.TakeInitiative(player.PlayerId);
                });
            })
        };

        private Effect EachUnless(Match match, Effect effect, PlayerSet who)
        {
            var text = match.Groups["cost"].Value;
            var plain = Regex.Replace(ToBaseVerb(text) ?? text, " of their choice$", "", Options);
            var gives = Regex.Match(plain, "^sacrifice an? (?<what>.+)$", Options);
            var filter = effect != null && gives.Success ? ParsePermanents(gives.Groups["what"].Value) : null;
            var cost = effect == null ? null : filter != null ? new Cost { Sacrifice = filter } : ParseCost(plain);
            return cost == null ? null : new EachUnless(who, new[] { (Capitalize(ToBaseVerb(text) ?? text), cost) }, effect);
        }

        private static readonly Regex ForEachOpponentUnless = new Regex("^for each opponent, (?<what>you [^,.]+?) unless that player (?<cost>(?:sacrifices|discards) [^.]+)$", Options);

        private Effect ParseForEachOpponentUnless(string text)
        {
            var match = ForEachOpponentUnless.Match(text);
            return match.Success ? EachUnless(match, ParseClause(match.Groups["what"].Value), PlayerSet.Opponents) : null;
        }

        private static Condition ParseDungeonCondition(string text)
        {
            if (Regex.IsMatch(text, "^you have the initiative$", Options)) return new Condition(text, c => c.State.InitiativeId == c.ControllerId);
            if (Regex.IsMatch(text, "^you've completed a dungeon$", Options)) return new Condition(text, c => c.Controller.CompletedDungeons.Count > 0);
            var match = Regex.Match(text, "^you haven't completed (?<name>.+)$", Options);
            return match.Success && Dungeons.Names.Contains(match.Groups["name"].Value) ? new Condition(text, c => !c.Controller.CompletedDungeons.Contains(match.Groups["name"].Value)) : null;
        }

        private static List<TriggerCondition> ParseDungeonEvent(string text) =>
            Regex.IsMatch(text, "^you complete a dungeon$", Options) ? One(new TriggerCondition(TriggerType.CompletesDungeon) { Player = Side.You })
            : Regex.IsMatch(text, "^you take the initiative$", Options) ? One(new TriggerCondition(TriggerType.TakesInitiative) { Player = Side.You }) : null;

        private static readonly StaticRule DungeonStaticRule = new StaticRule("Room abilities of dungeons you own trigger an additional time", (p, m) => new[]
        {
            new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Cause = TriggerType.EntersRoom, CausedBy = new CardFilter("dungeon"), Cards = new CardFilter("dungeons you own") { Where = (card, c) => Dungeons.IsDungeon(card) && card.OwnerId == c.ControllerId } } }
        });
    }
}

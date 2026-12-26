using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;

namespace Commander.Core.State
{
    /// <summary>
    /// Says in short lines why a card is not what is printed on it. The rules engine works out what applies, so this cannot
    /// differ from the game.
    /// </summary>
    public static class CardReasons
    {
        /// <summary>The most letters of a rule of the card that does nothing.</summary>
        private const int MostText = 80;

        public static IReadOnlyList<string> Get(GameState state, CardInstance card, int viewerId)
        {
            var lines = new List<string>();
            // Without this a player waits for something that never happens.
            lines.AddRange(card.Face.Behavior.UnimplementedLines.Select(l => $"Does nothing in this game yet: \"{Wording.Shorten(l.Replace("\n", " "), MostText)}\""));
            if (card.Zone != ZoneType.Battlefield || card.HasLeftGame) return lines;

            if (card.MeldedAs != null) lines.Add($"Melded from {string.Join(" and ", new[] { card }.Concat(card.MergedCards).Select(c => c.GetFace(0).Name))}. When it leaves the battlefield, both cards go there.");
            else if (card.MergedCards.Count > 0) lines.Add($"Several cards in one, because of mutate: {DescribeParts(card)}. It has the abilities of all of them.");
            else if (card.Face.Form is string form && card.Face.Name == card.GetFace(0).Name) lines.Add($"It entered as {form}, which its controller chose.");
            else if (card.CopiedFace != null && !card.IsToken) lines.Add($"A copy. The card itself is {card.GetFace(card.CurrentFaceIndex).Name}.");
            AddControl(lines, state, card, viewerId);
            if (card.IsCreature && card.DamageMarked > 0) lines.Add($"{card.DamageMarked} damage this turn, so {card.ToughnessLeft} of its {card.Toughness} toughness is left. The damage goes away when the turn ends.");
            var counters = card.GetCounters(CounterType.PlusOnePlusOne) - card.GetCounters(CounterType.MinusOneMinusOne);
            if (card.IsCreature && HasOtherStats(card)) lines.Add($"{card.Power}/{card.Toughness} now, {DescribeOwnStats(card)}:");
            var changes = IsUnchanged(card) ? new List<AppliedChange>() : state.GetAppliedChanges(card).ToList();
            var reasons = new List<string>();
            foreach (var change in changes.GroupBy(c => (c.Source, c.Effect)))
            {
                var what = DescribeAll(state, card, change.ToList(), viewerId);
                if (what.Count > 0) reasons.Add(Join(what) + DescribeSource(state, card, change.Key.Source, change.Key.Effect, viewerId));
            }
            // The same ability may have done the same thing many times.
            lines.AddRange(reasons.GroupBy(r => r).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} ({g.Count()} times)"));
            // Such as haste after unearth, dash or suspend. No other card is behind it.
            var own = card.GrantedKeywords.Concat(card.HasSuspendHaste ? new[] { Keyword.Haste } : Array.Empty<string>()).Except(card.Face.Behavior.Keywords, StringComparer.OrdinalIgnoreCase).Where(card.HasKeyword).ToList();
            if (own.Count > 0) lines.Add(Join(own.Select(k => NameKeyword(state, k, viewerId)).ToList()) + " because of how it was put onto the battlefield");
            if (card.IsCreature && counters != 0) lines.Add($"{Signed(counters)}/{Signed(counters)} from counters");
            var (power, toughness) = card.FindOtherStatCounters();
            // Such as the -0/-1 counters on a Wall of Roots.
            if (card.IsCreature && (power, toughness) != (0, 0)) lines.Add($"{Signed(power, toughness)}/{Signed(toughness, power)} from counters");
            foreach (var equipment in state.Battlefield.Where(c => card.IsCreature && c.AttachedToId == card.InstanceId && c.IsEquipment && c.GetCounters(CounterType.Hone) > 0))
            {
                lines.Add($"+{equipment.GetCounters(CounterType.Hone)}/+0 from hone counters on {equipment.Name}");
            }
            return lines;
        }

        /// <summary>1 when a creature is stronger than its card says, -1 when it is weaker, and otherwise 0.</summary>
        public static int GetStatsTrend(CardInstance card)
        {
            // A star can be any number, so it is never stronger or weaker than that.
            if (card.Zone != ZoneType.Battlefield || !card.IsCreature || !card.Face.HasType("Creature") || HasStar(card)) return 0;
            return Math.Sign(card.Power + card.Toughness - card.Face.Power - card.Face.Toughness);
        }

        /// <summary>All cards of a merged creature, the one on top first. A face-down one stays secret.</summary>
        private static string DescribeParts(CardInstance card)
        {
            var others = new[] { card }.Concat(card.MergedCards).Where(c => c != card.TopPart);
            string NameOf(CardInstance part) => part == card && card.IsFaceDown ? "a face-down card" : part.GetFace(0).Name;
            return $"{NameOf(card.TopPart)} on top, with {string.Join(" and ", others.Select(NameOf))}";
        }

        private static bool HasStar(CardInstance card) => card.Face.Behavior.Power != null || card.Face.Behavior.Toughness != null;

        private static bool HasOtherStats(CardInstance card) => HasStar(card) || card.Power != card.Face.Power || card.Toughness != card.Face.Toughness;

        private static string DescribeOwnStats(CardInstance card) => !card.Face.HasType("Creature") ? "and not a creature by itself"
            : HasStar(card) ? "and its own text says how to count it" : $"and {card.Face.Power}/{card.Face.Toughness} on the card";

        /// <summary>Most permanents are what they say, and the whole board has to be worked out again for an answer.</summary>
        private static bool IsUnchanged(CardInstance card)
        {
            var now = card.Effective;
            var face = card.Face;
            return !HasStar(card) && now.Power == face.Power && now.Toughness == face.Toughness && now.HasLostAbilities == false && now.IsEveryCreatureType == face.IsEveryCreatureType
                && now.Types.Count == face.Types.Distinct().Count() && face.Types.All(now.Types.Contains)
                && now.Colors.Count == face.Colors.Distinct().Count() && face.Colors.All(now.Colors.Contains)
                && now.Keywords.SequenceEqual(face.Behavior.Keywords) && now.Triggers.Count == face.Behavior.Triggers.Count
                && now.Activated.Count == face.Behavior.Activated.Count && now.ManaOptions.Count == face.Behavior.ManaOptions.Count;
        }

        // ---------------------------------------------------------------- What a change does

        private static List<string> DescribeAll(GameState state, CardInstance card, IReadOnlyList<AppliedChange> steps, int viewerId)
        {
            var parts = new List<string>();
            foreach (var step in steps)
            {
                var before = step.Before;
                var after = step.After;
                if (after.HasLostAbilities && !before.HasLostAbilities) parts.Add("no abilities of its own");
                var stats = card.IsCreature ? DescribeStats(step, card.Face.HasType("Creature")) : null;
                if (stats != null) parts.Add(stats);
                var gained = after.Types.Except(before.Types).ToList();
                if (after.IsEveryCreatureType && !before.IsEveryCreatureType) parts.Add("every creature type");
                if (gained.Count > 0) parts.Add("also " + string.Join(" ", gained));
                var lost = before.Types.Except(after.Types).ToList();
                if (lost.Count > 0) parts.Add("not " + string.Join(" ", lost) + " any more");
                if (!after.Colors.OrderBy(c => c).SequenceEqual(before.Colors.OrderBy(c => c))) parts.Add(DescribeColors(after.Colors));
                if (!after.HasLostAbilities || before.HasLostAbilities)
                {
                    parts.AddRange(Without(before.Keywords, after.Keywords).Select(k => "no " + NameKeyword(state, k, viewerId)));
                }
                parts.AddRange(Without(after.Keywords, before.Keywords).Select(k => NameKeyword(state, k, viewerId)));
                var abilities = after.Triggers.Except(before.Triggers).Cast<Ability>().Concat(after.Activated.Except(before.Activated)).Select(a => $"\"{Wording.Shorten(a.Text, MostText)}\"").ToList();
                parts.AddRange(abilities);
                if (abilities.Count == 0 && after.ManaOptions.Count > before.ManaOptions.Count) parts.Add("a mana ability");
            }
            return parts;
        }

        private static string DescribeStats(AppliedChange step, bool wasCreature)
        {
            var power = step.After.Power - step.Before.Power;
            var toughness = step.After.Toughness - step.Before.Toughness;
            if (step.SetsStats) return wasCreature ? $"{step.After.Power}/{step.After.Toughness} instead of {step.Before.Power}/{step.Before.Toughness}" : $"{step.After.Power}/{step.After.Toughness}";
            return power == 0 && toughness == 0 ? null : $"{Signed(power, toughness)}/{Signed(toughness, power)}";
        }

        /// <summary>What the first list has more of, because a keyword may be there twice.</summary>
        private static IEnumerable<string> Without(IEnumerable<string> keywords, IEnumerable<string> known)
        {
            var left = keywords.ToList();
            foreach (var keyword in known) left.Remove(keyword);
            return left.Distinct();
        }

        /// <summary>Some keywords are only for the engine and have the number of a player.</summary>
        private static string NameKeyword(GameState state, string keyword, int viewerId)
        {
            string Whom(string prefix) => int.TryParse(keyword.Substring(prefix.Length), out var id) ? id == viewerId ? "you" : state.GetPlayer(id).Name : "somebody";
            if (keyword.StartsWith(Keyword.GoadedBy, StringComparison.Ordinal)) return $"goaded by {Whom(Keyword.GoadedBy)}, so it has to attack";
            if (keyword.StartsWith(Keyword.AttacksOthersThan, StringComparison.Ordinal)) return $"it has to attack somebody else than {Whom(Keyword.AttacksOthersThan)}, if it can";
            if (keyword.StartsWith(Keyword.MustAttackPlayer, StringComparison.Ordinal)) return keyword.Contains(",") ? "it has to attack an opponent with the most life" : $"it has to attack {Whom(Keyword.MustAttackPlayer)}";
            if (keyword.StartsWith(Keyword.MustBlockCard, StringComparison.Ordinal))
            {
                return $"it has to block {(int.TryParse(keyword.Substring(Keyword.MustBlockCard.Length), out var id) && state.TryGetCard(id, out var attacker) ? attacker.Name : "a creature")}";
            }
            if (keyword.StartsWith(Keyword.BlocksMore, StringComparison.Ordinal))
            {
                var more = keyword.Substring(Keyword.BlocksMore.Length);
                return more == "1" ? "can block an additional creature" : $"can block {more} additional creatures";
            }
            return char.ToLowerInvariant(keyword[0]) + keyword.Substring(1);
        }

        private static string DescribeColors(IReadOnlyCollection<ManaType> colors)
        {
            var names = colors.OrderBy(c => c).Select(NameColor).ToList();
            return names.Count == 0 ? "colorless" : string.Join(" and ", names);
        }

        internal static string NameColor(ManaType color)
        {
            switch (color)
            {
                case ManaType.W: return "white";
                case ManaType.U: return "blue";
                case ManaType.B: return "black";
                case ManaType.R: return "red";
                case ManaType.G: return "green";
                default: return "colorless";
            }
        }

        // ---------------------------------------------------------------- Where it comes from

        private static string DescribeSource(GameState state, CardInstance card, CardInstance source, ContinuousEffect effect, int viewerId)
        {
            var isOwn = (source?.InstanceId ?? effect?.SourceCardId) == card.InstanceId;
            var name = source?.Name ?? (effect?.SourceCardId is int id && state.TryGetCard(id, out var from) ? from.Name : null);
            var origin = isOwn ? " from its own ability" : name == null ? "" : $" from {name}";
            return origin + DescribeEnd(state, effect, viewerId);
        }

        private static string DescribeEnd(GameState state, ContinuousEffect effect, int viewerId)
        {
            if (effect == null) return "";
            var whose = effect.ControllerId == viewerId ? "your" : $"{state.GetPlayer(effect.ControllerId).Name}'s";
            switch (effect.Duration)
            {
                case Duration.EndOfTurn: return ", until end of turn";
                case Duration.EndOfCombat: return ", until end of combat";
                case Duration.UntilYourNextTurn: return $", until {whose} next turn";
                case Duration.UntilEndOfYourNextTurn: return $", until the end of {whose} next turn";
                case Duration.UntilYourNextEndStep: return $", until {whose} next end step";
                default: return "";
            }
        }

        private static void AddControl(List<string> lines, GameState state, CardInstance card, int viewerId)
        {
            if (card.ControllerId == card.OwnerId) return;
            var who = card.ControllerId == viewerId ? "You control it" : $"{state.GetPlayer(card.ControllerId).Name} controls it";
            var aura = state.Battlefield.Where(c => c.AttachedToId == card.InstanceId && c.Effective.Statics.Any(s => s.GrantsControl)).OrderBy(c => c.Timestamp).LastOrDefault();
            var effect = state.ContinuousEffects.Where(e => e.NewControllerId == card.ControllerId && e.Affects(card)).OrderBy(e => e.Timestamp).LastOrDefault();
            if (aura != null && (effect == null || aura.Timestamp > effect.Timestamp)) lines.Add($"{who} because of {aura.Name}");
            else if (effect != null) lines.Add(who + DescribeSource(state, card, null, effect, viewerId).Replace(" from ", " because of "));
            else lines.Add($"{who}, and it belongs to {(card.OwnerId == viewerId ? "you" : state.GetPlayer(card.OwnerId).Name)}");
        }

        // ---------------------------------------------------------------- Words

        private static string Signed(int number, int other = 0) => number > 0 || (number == 0 && other >= 0) ? "+" + number : number == 0 ? "-0" : number.ToString();

        private static string Join(IReadOnlyList<string> parts) => string.Concat(char.ToUpperInvariant(parts[0][0]), parts[0].Substring(1), parts.Count == 1 ? "" : ", " + string.Join(", ", parts.Skip(1)));
    }
}

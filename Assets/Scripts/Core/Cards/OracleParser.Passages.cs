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
    // Phrases that MorePassages and the tables in OracleParser.Wordings.cs share.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- "One or more"

        /// <summary>"Those creatures" after "whenever one or more creatures you control enter": all that did so at that moment.</summary>
        private static CardSet TogetherWithTrigger(TriggerType type, CardFilter cards)
        {
            // "Whenever one or more creatures deal combat damage to a player" happens for each player, so it is not about those that dealt it to others.
            return Together("the ones that did", type == TriggerType.Dies || type == TriggerType.PutIntoGraveyard ? (ZoneType?)null : ZoneType.Battlefield,
                c => FindTogether(c, type, cards).Where(e => (type != TriggerType.DealsCombatDamage && type != TriggerType.DealsDamage) || e.PlayerId == c.Trigger.PlayerId));
        }

        /// <summary>The cards of several events. An effect finds those that have not gone somewhere else since (400.7).</summary>
        /// <param name="text">For descriptions.</param>
        /// <param name="zone">Where an effect finds them, or null for anywhere.</param>
        /// <param name="find">The events.</param>
        private static CardSet Together(string text, ZoneType? zone, Func<EffectContext, IEnumerable<TriggerEvent>> find) => new CardSet(text,
            c => find(c).Where(e => e.IsCardStillThere && (zone == null || e.Card.Zone == zone)).Select(e => e.Card).Distinct(),
            c => find(c).Where(e => e.Card != null).Select(e => e.Card).Distinct());

        private static IEnumerable<TriggerEvent> FindTogether(EffectContext c, TriggerType type, CardFilter cards)
        {
            if (c.Trigger == null) return Enumerable.Empty<TriggerEvent>();
            // Something that happened alone has no moment.
            return c.Trigger.Moment == null ? new[] { c.Trigger } : c.State.History.Where(e => e.Type == type && Equals(e.Moment, c.Trigger.Moment) && (cards == null || cards.MatchesSnapshot(e.Snapshot, c)));
        }

        /// <summary>
        /// The attacks that were declared together with the one of the trigger, whoever has left combat since. Creatures that
        /// something puts into combat later did not attack. After "attacks and isn't blocked" those that were not blocked.
        /// </summary>
        /// <param name="c">The ability.</param>
        /// <param name="who">Which creatures, or null for all of them.</param>
        /// <param name="orWalkers">Whether an attack on a planeswalker counts as well. Attacks on battles never do. Null counts all of them.</param>
        /// <param name="onSamePlayer">Whether only those on the player of the trigger count.</param>
        private static IEnumerable<TriggerEvent> FindAttacks(EffectContext c, CardFilter who, bool? orWalkers, bool onSamePlayer) => FindTogether(c, c.Trigger?.Type ?? TriggerType.Attacks, who).Where(e => e.Card != null &&
            (orWalkers == null || e.DoneTo != null || (orWalkers.Value && e.IsToPlaneswalker)) && (!onSamePlayer || e.PlayerId == c.Trigger.PlayerId));

        /// <summary>For "that many": how many creatures attacked the same player at that moment, also when some of them are gone by now.</summary>
        private static Amount CountAttackers(CardFilter who, bool orWalkers) => new Amount("that many", c => FindAttacks(c, who, orWalkers, onSamePlayer: true).Count());

        private static Amount CountTogether(TriggerType type, CardFilter cards) => type == TriggerType.DealsCombatDamage || type == TriggerType.DealsDamage
            ? new Amount("the damage they dealt", c => FindTogether(c, type, cards).Where(e => e.PlayerId != null && e.PlayerId == c.Trigger.PlayerId).Sum(e => e.Amount))
            : new Amount("that many", c => FindTogether(c, type, cards).Count());

        // ---------------------------------------------------------------- Tokens and copies

        private static readonly Regex TokenThatCounts = new Regex(@"^(?<colors>(?:white|blue|black|red|green|colorless)(?:(?:,| and|, and) (?:white|blue|black|red|green))*) (?<types>[A-Z][A-Za-z]*(?: [A-Z][A-Za-z]*)*) (?:(?<kind>artifact|enchantment) )?creature tokens?(?: with (?<keywords>[a-z ,]+?))?,?(?: with| and) ""(?<quote>(?:This token|This creature|~)'s power and toughness are each equal to [^""]+)""$", RegexOptions.CultureInvariant);
        private static readonly Regex ObjectToken = new Regex(@"^(?<legendary>legendary )?colorless (?<snow>snow )?(?:(?<type>[A-Z][a-z]+) )?artifact tokens? named (?<name>[^""]+?) with (?:(?<keywords>[a-z][a-z ,]*?) and )?""(?<quote>[^""]+)""$", RegexOptions.CultureInvariant);

        private static readonly Regex LandToken = new Regex(@"^(?:colorless )?(?:(?<type>[A-Z][a-z]+) )?land tokens?(?: named (?<name>[^""]+?))? with ""(?<quote>[^""]+)""$", RegexOptions.CultureInvariant);

        /// <summary>Tokens without fixed power and toughness, and tokens that are no creatures.</summary>
        private static Func<EffectContext, CardDefinition> ParseOtherToken(string what)
        {
            if (LandToken.Match(what) is { Success: true } land)
            {
                var (type, name) = (land.Groups["type"].Value, land.Groups["name"].Success ? land.Groups["name"].Value : land.Groups["type"].Value);
                if (name.Length == 0 || (type.Length > 0 && ParseType(type) == null)) return null;
                var made = Tokens.Thing(name, "Token Land" + (type.Length > 0 ? " — " + type : ""), land.Groups["quote"].Value);
                return CardCharacteristics.Of(made, 0).Behavior.UnimplementedLines.Count == 0 ? _ => made : (Func<EffectContext, CardDefinition>)null;
            }
            if (ParseEquipmentToken(what) is CardDefinition equipment) return _ => equipment;
            if (ParseVehicleToken(what) is CardDefinition vehicle) return _ => vehicle;
            var thing = ObjectToken.Match(what);
            var match = thing.Success ? Match.Empty : TokenThatCounts.Match(what);
            if (!thing.Success && !match.Success) return null;
            CardDefinition token;
            if (thing.Success)
            {
                if (thing.Groups["type"].Success && ParseType(thing.Groups["type"].Value) == null) return null;
                var kinds = $"{(thing.Groups["snow"].Success ? "Snow " : "")}Token {(thing.Groups["legendary"].Success ? "Legendary " : "")}Artifact{(thing.Groups["type"].Success ? " — " + thing.Groups["type"].Value : "")}";
                token = Tokens.Thing(thing.Groups["name"].Value, kinds, (thing.Groups["keywords"].Success ? thing.Groups["keywords"].Value + "\n" : "") + thing.Groups["quote"].Value);
            }
            else
            {
                var types = match.Groups["types"].Value;
                if (types.Split(' ').Any(t => ParseType(t) == null)) return null;
                var colors = Regex.Matches(match.Groups["colors"].Value, "white|blue|black|red|green", Options).Cast<Match>().Select(c => "WUBRG"[(int)ParseColor(c.Value).Value].ToString()).ToArray();
                var text = (match.Groups["keywords"].Success ? match.Groups["keywords"].Value + "\n" : "") + match.Groups["quote"].Value;
                token = Tokens.Creature(types, 0, 0, colors, text, match.Groups["kind"].Success ? new[] { Capitalize(match.Groups["kind"].Value) } : null);
            }
            return CardCharacteristics.Of(token, 0).Behavior.UnimplementedLines.Count == 0 ? _ => token : (Func<EffectContext, CardDefinition>)null;
        }

        /// <summary>"It's a 4/4 black Zombie", "it's a 2/2 black Zombie in addition to its other colors and types" and "its name is ~".</summary>
        private static bool ParseNewSelf(string part, CopyChanges changes)
        {
            var match = Regex.Match(part, @"^it's an? (?<legend>legendary )?(?<p>\d+)/(?<t>\d+)(?<words>(?: [A-Za-z]+)*?)(?: (?:creatures?))?(?<more> in addition to (?:its|their) other (?:colors and )?(?:creature )?types)?$", Options);
            if (!match.Success)
            {
                match = Regex.Match(part, @"^it's (?<p>\d+)/(?<t>\d+)(?<words>(?: [A-Za-z]+)*?)(?: (?:creatures?))?(?<more> in addition to (?:its|their) other (?:colors and )?(?:creature )?types)?$", Options);
                if (!match.Success) return false;
            }
            var (types, colors) = (new List<string>(), new List<ManaType>());
            foreach (var word in match.Groups["words"].Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and"))
            {
                if (ParseColor(word) is ManaType color) colors.Add(color);
                else if (ParseType(word) is string type) types.Add(type);
                else return false;
            }
            if (match.Groups["more"].Success && types.Count + colors.Count == 0) return false;
            (changes.Power, changes.Toughness) = (int.Parse(match.Groups["p"].Value), int.Parse(match.Groups["t"].Value));
            changes.AddTypes.AddRange(types);
            if (match.Groups["more"].Success && part.IndexOf("creature", StringComparison.OrdinalIgnoreCase) >= 0) changes.AddTypes.Add("Creature");
            if (colors.Count > 0) (changes.Colors, changes.AddsColors) = (colors, match.Groups["more"].Value.Contains("colors"));
            changes.ReplacesCreatureTypes = !match.Groups["more"].Success && types.Count > 0;
            if (match.Groups["legend"].Success) changes.AddTypes.Add("Legendary");
            return true;
        }

        /// <summary>"Skeletons you control and other Zombies you control", "Auras, Equipment, and modified creatures you control".</summary>
        private CardFilter ParseSeveralKinds(string text)
        {
            var parts = Regex.Split(text, ",? and |, ", Options);
            if (parts.Length < 2 || !text.Contains(" you")) return null;
            var end = Regex.Match(text, " (?:you control|your opponents control)$", Options).Value;
            var filters = parts.Select(p => ParsePermanents(p.EndsWith("control", StringComparison.OrdinalIgnoreCase) ? p : p + end)).ToList();
            return filters.Contains(null) || end.Length == 0 ? null : new CardFilter(text) { Side = filters[0].Side, Where = (card, c) => filters.Any(f => f.Matches(card, c)) };
        }

        // ---------------------------------------------------------------- Damage

        private Effect ParseMoreDamage(Amount amount, string to)
        {
            var match = Regex.Match(to, "^each (?<who>opponent|player) and each (?<cards>.+?)(?<they> (?:they|your opponents) control)?$", Options);
            if (match.Success)
            {
                var isOpponent = match.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase);
                var filter = ParsePermanents(match.Groups["cards"].Value);
                if (filter == null || (isOpponent && !match.Groups["they"].Success)) return null;
                if (isOpponent) filter.Side = Side.Opponent;
                return new DealDamage(amount, CardSet.All(filter), isOpponent ? PlayerSet.Opponents : PlayerSet.Everyone);
            }
            match = Regex.Match(to, "^you and each (?<cards>.+? you control)$", Options);
            if (match.Success) return ParsePermanents(match.Groups["cards"].Value) is CardFilter yours ? new DealDamage(amount, CardSet.All(yours), PlayerSet.You) : null;
            match = Regex.Match(to, "^each (?<cards>creature[^,]*?) and each (?<who>opponent|player)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                return filter == null ? null : new DealDamage(amount, CardSet.All(filter), match.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : PlayerSet.Everyone);
            }
            match = Regex.Match(to, "^(?:any (?<other>other )?target|any target that isn't an? (?<not>[A-Z][a-z]+))$", Options);
            if (match.Success && !to.Equals("any target", StringComparison.OrdinalIgnoreCase))
            {
                var spec = TargetSpec.AnyTarget;
                if (match.Groups["not"].Success)
                {
                    if (!(ParseType(match.Groups["not"].Value) is string type)) return null;
                    spec.Cards.NoneOf = new[] { type };
                }
                // "Other" is other than whatever deals the damage.
                else spec.Cards.Where = (card, c) => card != c.Source && card.InstanceId != c.Source.AttachedToId;
                _scope.Targets.Add(spec);
                return new DealDamage(amount, _scope.Targets.Count - 1);
            }
            return null;
        }

        // ---------------------------------------------------------------- Lines made of parts

        private static readonly Regex AboutTheHost = new Regex("^As long as (?<if>it's [^,.]+), it (?<does>gets|has)(?: an additional)? (?<what>[^.]+)\\.$", Options);
        private static readonly Regex HostAgain = new Regex("^It (?=(?:gets|has|loses|can|can't|doesn't|is|must|attacks|blocks) )", Options);

        /// <summary>"During your turn, ..." and two abilities on one line, which are the same as two lines.</summary>
        private bool TryLineInParts(string line)
        {
            var before = (_behavior.Triggers.Count, _behavior.Statics.Count, _behavior.Activated.Count);
            bool TryAll(params string[] parts)
            {
                foreach (var part in parts)
                {
                    _scope = new Scope();
                    if (TryStatic(part)) continue;
                    // Nothing else can have been added, since a failed line adds nothing.
                    _behavior.Statics.RemoveRange(before.Item2, _behavior.Statics.Count - before.Item2);
                    return false;
                }
                return true;
            }
            var turn = Regex.Match(line, "^During (?<whose>your|each opponent's) turns?, (?<rest>.+)$", Options);
            if (turn.Success && turn.Groups["whose"].Value.Equals("your", StringComparison.OrdinalIgnoreCase) && TryAll("As long as it's your turn, " + turn.Groups["rest"].Value)) return true;
            if (line.Contains("\"")) return false;

            var sentences = SplitSentences(line).ToArray();
            // "Equipped creature gets +1/+1. As long as it's red, it has trample. It can't be blocked.": it is the creature, and not the Equipment.
            var host = Regex.Match(line, "^(?:Equipped|Enchanted) (?:creature|permanent|land)", Options);
            if (host.Success) sentences = sentences.Select(s => HostAgain.Replace(AboutTheHost.Replace(s, host.Value + " ${does} ${what} as long as ${if}."), host.Value + " ")).ToArray();
            if (sentences.Length > 1) return TryAll(sentences);
            // "Saproling creatures and other Treefolk creatures get +1/+1."
            var groups = Regex.Match(line, @"^(?<one>[A-Z][a-z]+ creatures(?: you control)?) and (?<two>other [^,.]+? creatures(?: you control)?) (?<does>(?:get|have) .+)$");
            if (groups.Success) return TryAll($"{groups.Groups["one"].Value} {groups.Groups["does"].Value}", $"{Capitalize("other")} {groups.Groups["two"].Value.Substring("other ".Length)} {groups.Groups["does"].Value}");
            var match = Regex.Match(line, @"^(?<if>As long as [^,]+, )?(?<who>Equipped creature|Enchanted (?:creature|permanent|land)|~|[^,.]+? (?:you control|your opponents control)) (?<first>.+?)(?:,| and|, and) (?<second>(?:can't|can|has|have|gets?|is|are|loses?|enters?|don't|doesn't) .+)\.$", Options);
            if (!match.Success) return false;
            for (; match.Success; match = Regex.Match(line, @"^(?<if>As long as [^,]+, )?(?<who>Equipped creature|Enchanted (?:creature|permanent|land)|~|[^,.]+? (?:you control|your opponents control)) (?<first>.{" + (match.Groups["first"].Length + 1) + @",}?)(?:,| and|, and) (?<second>(?:can't|can|has|have|gets?|is|are|loses?|enters?|don't|doesn't) .+)\.$", Options))
            {
                var start = match.Groups["if"].Value + match.Groups["who"].Value + " ";
                if (TryAll(start + match.Groups["first"].Value + ".", start + match.Groups["second"].Value + ".")) return true;
                var secondHalf = start + match.Groups["second"].Value + ".";
                if (TryAll(start + match.Groups["first"].Value + ".") && TryLineInParts(secondHalf)) return true;
                _behavior.Statics.RemoveRange(before.Item2, _behavior.Statics.Count - before.Item2);
            }
            return false;
        }
    }
}

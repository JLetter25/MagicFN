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
    // Damage that a spell or ability prevents, redirects or increases for a while, put together from what the damage is, whom it would be dealt to,
    // what would deal it, and what happens instead. What permanents always do is in OracleParser.Damage.cs.
    internal sealed partial class OracleParser
    {
        private const string WouldBeDealt = "(?:that would be dealt(?: to (?<to>.+?))?(?: by (?<by>.+?))?|(?:that )?(?<by>.+?) would deal(?: to (?<to>.+?))?)";

        /// <summary>"All damage that would be dealt to you", "the next 3 damage that a source of your choice would deal".</summary>
        private static readonly Regex SomeDamage = new Regex($@"^(?<prevent>prevent )?(?:all|the next (?<n>\d+|X)) {DamageKind} {WouldBeDealt}(?: is dealt to (?<taker>.+) instead)?$", Options);

        /// <summary>"The next time damage would be dealt to ~", "the next time that creature would deal combat damage", "if damage would be dealt to that creature".</summary>
        private static readonly Regex NextDamage = new Regex($@"^(?:(?<next>the next time)|if) (?:{DamageKind} would be dealt(?: to (?<to>.+?))?(?: by (?<by>.+?))?|(?<by>.+?) would deal {DamageKind}(?: to (?<to>.+?))?), " +
            $"(?:{Prevented}|(?:that damage is dealt|(?:it|that (?:source|creature|spell)) deals that damage) to (?<taker>.+) instead|it deals (?<times>double|triple) that damage instead)$", Options);

        private static readonly Regex DividedShields = new Regex($"^prevent the next (?<n>[0-9]+|X) {DamageKind} that would be dealt to any number of targets, divided as you choose$", Options);
        private static readonly Regex ToAndBy = new Regex($"^prevent all {DamageKind} that would be dealt to and dealt by (?<those>.+)$", Options);
        private static readonly Regex DamageTime = new Regex(" (?<when>this turn|this combat|until end of turn|until your next turn)(?![a-z])", Options);

        /// <summary>One player or permanent, or several that are known when the spell or ability resolves. All others are a kind of permanents.</summary>
        private static readonly Regex KnownObjects = new Regex("^(?:you|~|it|he|she|him|her|this [a-z]+|any (?:other )?target|(?:up to one )?(?:another |other )?target .+|each .+|(?:that|those|enchanted|equipped) .+|the chosen .+)$", Options);

        /// <summary>What a spell or ability does to certain damage for a while. Null for everything else.</summary>
        private Effect ParseDamageForNow(string text)
        {
            var times = DamageTime.Matches(text).Cast<Match>().Select(m => m.Groups["when"].Value.ToLowerInvariant()).Distinct().ToList();
            if (times.Count != 1 || text.IndexOf("damage", StringComparison.OrdinalIgnoreCase) < 0) return null;
            var rest = DamageTime.Replace(text, "").Replace(" (if it's still on the battlefield)", "");
            var match = ToAndBy.Match(rest);
            if (match.Success)
            {
                if (!KnownObjects.IsMatch(match.Groups["those"].Value) || !(ParseCards(match.Groups["those"].Value) is CardSet those)) return null;
                var (to, by) = (Start(PreventAll(match)), Start(PreventAll(match)));
                (to.To, by.By) = (c => those.Find(c).Select(o => GameTarget.Card(o.InstanceId)), those);
                return new Sequence(to, by);
            }
            match = DividedShields.Match(rest);
            if (match.Success)
            {
                var shields = Start(PreventAll(match));
                var first = _scope.Targets.Count;
                AddAnyTargets(MaximumTargets, 1);
                ShareOut(shields.Most = ParseNumber(match.Groups["n"].Value), "damage to prevent", first);
                var count = _scope.Targets.Count - first;
                (shields.IsDivided, shields.To) = (true, c => c.Targets.Skip(first).Take(count).Where(t => !t.IsNone));
                return shields;
            }
            match = SomeDamage.Match(rest);
            if (match.Success ? match.Groups["prevent"].Success == match.Groups["taker"].Success : !(match = NextDamage.Match(rest)).Success) return null;

            var rule = PreventAll(match);
            var effect = Start(rule);
            effect.IsOnce = match.Groups["next"].Success;
            var (whom, dealer) = (match.Groups["to"], match.Groups["by"]);
            // Targets are chosen in the order of the text.
            if (dealer.Success && (!whom.Success || dealer.Index < whom.Index) && !SetDealerForNow(effect, rule, dealer.Value)) return null;
            if (whom.Success && !SetHarmedForNow(effect, rule, whom.Value)) return null;
            if (dealer.Success && whom.Success && dealer.Index > whom.Index && !SetDealerForNow(effect, rule, dealer.Value)) return null;
            if (match.Groups["n"].Success && (effect.Most = ParseNumber(match.Groups["n"].Value)) == null) return null;
            // Everything that needs no choice, no target and no shield is an ordinary rule that ends after a while. See ParseTemporaryRule.
            if (!match.Groups["taker"].Success && effect.Most == null && !effect.IsOnce && !effect.IsChosen && effect.By == null && effect.To == null) return null;
            if (match.Groups["taker"].Success)
            {
                rule.Prevents = false;
                if ((effect.Taker = ParseTaker(match.Groups["taker"].Value, rule.OnlyToPlayers || IsAboutPlayer(whom))) == null) return null;
            }
            else if (match.Groups["times"].Success)
            {
                (rule.Prevents, rule.Times) = (false, match.Groups["times"].Value.Equals("double", StringComparison.OrdinalIgnoreCase) ? 2 : 3);
            }
            else if (!SetPrevented(rule, match)) return null;
            else _scope.Shield = effect;
            return effect;

            ChangeDamage Start(RuleChange what) => new ChangeDamage(Wording.Capitalize(text), what)
            {
                Duration = times[0] == "until your next turn" ? Duration.UntilYourNextTurn : Duration.EndOfTurn, OnlyThisCombat = times[0] == "this combat"
            };
        }

        /// <summary>Whether "its controller" after it means what deals the damage, because players have none.</summary>
        private static bool IsAboutPlayer(Group whom) => !whom.Success || Regex.IsMatch(whom.Value, "^(?:you|target (?:player|opponent)|that player)$", Options);

        /// <summary>"A red source of your choice", "target attacking creature", "it", "unblocked creatures".</summary>
        private bool SetDealerForNow(ChangeDamage effect, RuleChange rule, string text)
        {
            var chosen = Regex.Match(text, "^an? (?<what>.+?) of your choice(?<more> .+)?$", Options);
            if (chosen.Success)
            {
                effect.IsChosen = true;
                return SetDealer(rule, chosen.Groups["what"].Value + chosen.Groups["more"].Value);
            }
            return KnownObjects.IsMatch(text) ? (effect.By = ParseCards(text)) != null : SetDealer(rule, text);
        }

        /// <summary>"You and/or creatures you control", "~ and/or you", "any target", "each creature you control".</summary>
        private bool SetHarmedForNow(ChangeDamage effect, RuleChange rule, string text)
        {
            var both = Regex.Match(text, "^(?<one>~|enchanted creature) and(?:/or)? you$", Options);
            if (both.Success)
            {
                if (!(ParseCards(both.Groups["one"].Value) is CardSet one)) return false;
                (effect.To, effect.IsShared) = (c => one.Find(c).Select(o => GameTarget.Card(o.InstanceId)).Append(GameTarget.Player(c.ControllerId)), true);
                return true;
            }
            return KnownObjects.IsMatch(text) ? (effect.To = ParseHarmed(text)) != null : SetHarmed(rule, text);
        }

        /// <summary>Who is dealt damage instead: "~", "you", "target creature you control", "its controller". Adds a target if there is one.</summary>
        /// <param name="text">What the card says.</param>
        /// <param name="isAboutPlayer">The damage would be dealt to a player, so "its controller" is that of what deals it.</param>
        private DamageTaker ParseTaker(string text, bool isAboutPlayer)
        {
            var whose = Regex.Match(text, "^(?:(?<its>its)|(?:that|the) (?:source|spell|creature)'s) (?:controller|(?<owner>owner))$", Options);
            if (whose.Success)
            {
                var isOwner = whose.Groups["owner"].Success;
                if (whose.Groups["its"].Success && !isAboutPlayer)
                {
                    return new DamageTaker(text, (part, harmed) => harmed.CardId is int id && part.Source.Game.GetCard(id) is var card ? GameTarget.Player(isOwner ? card.OwnerId : card.ControllerId) : GameTarget.None);
                }
                return new DamageTaker(text, (part, _) => GameTarget.Player(isOwner ? part.Source.OwnerId : part.ControllerId));
            }
            if (text.Equals("itself", StringComparison.OrdinalIgnoreCase)) return new DamageTaker(text, (part, _) => part.LastKnown == null ? GameTarget.Card(part.Source.InstanceId) : GameTarget.None);
            var ofOthers = Regex.Match(text, "^(?<target>target .+) of an opponent's choice$", Options);
            if (ofOthers.Success)
            {
                var count = _scope.Targets.Count;
                if (ParseCards(ofOthers.Groups["target"].Value) == null || _scope.Targets.Count != count + 1) return null;
                _scope.Targets[count].ChosenBy = OpponentsChoose;
                return DamageTaker.OfTarget(count);
            }
            if (AddAnyTarget(text) is int index) return DamageTaker.OfTarget(index);
            if (text.Equals("you", StringComparison.OrdinalIgnoreCase)) return DamageTaker.Of(PlayerSet.You);
            return ParseCards(text) is CardSet cards ? DamageTaker.Of(cards) : ParsePlayers(text) is PlayerSet players ? DamageTaker.Of(players) : null;
        }

        /// <summary>Adds "any target", also in older words. Returns its number, or null for other texts.</summary>
        private int? AddAnyTarget(string text)
        {
            var any = Regex.Match(text, "^(?:any (?<other>other )?target|(?<other>another )?target creature, planeswalker, or player)$", Options);
            var isPlayer = text.Equals("target player or planeswalker", StringComparison.OrdinalIgnoreCase);
            if (!any.Success && !isPlayer) return null;
            var target = isPlayer ? new TargetSpec(text, new CardFilter(text, "Planeswalker")) { Players = Side.Any } : TargetSpec.AnyTarget;
            target.IsDistinct = any.Groups["other"].Success;
            _scope.Targets.Add(target);
            return _scope.Targets.Count - 1;
        }

        private static readonly Regex DamageIsSure = new Regex("^(?<damage>.+ deals? .*damage .+) and the damage can't be prevented$", Options);

        /// <summary>"It deals 10 damage to that permanent or player and the damage can't be prevented."</summary>
        private Effect ParseSureDamage(string text) => DamageIsSure.Match(text) is Match match && match.Success ? SureDamage(ParseClause(match.Groups["damage"].Value)) : null;

        /// <summary>The damage of an effect can't be prevented, but other damage of the same spell or ability can.</summary>
        private static Effect SureDamage(Effect damage) => damage == null ? null : new Sequence(new Act(c => c.Item.DamageIsSure = true), damage, new Act(c => c.Item.DamageIsSure = false));

        // ---------------------------------------------------------------- What else happens then

        private static readonly Regex PreventedThisWay = new Regex(@"^(?:(?:if|(?<when>when)) damage(?: from an? (?<from>[a-z ]+?) source)? is prevented this way, (?<then>.+)|(?<life>you gain life equal to the damage prevented this way)|" +
            @"for each 1 damage prevented this way, (?:put an? (?<type>[^ ]+) counter on (?<on>that creature|it)|create an? (?<token>.+? token)(?<with> with [^.]+)?)|(?<exile>exile cards from the top of your library equal to the damage prevented this way))$", Options);

        /// <summary>The sentence after the one that prevents damage, such as "you gain life equal to the damage prevented this way".</summary>
        private Effect ParsePreventedThisWay(string text)
        {
            var match = _scope.Shield == null ? Match.Empty : PreventedThisWay.Match(text);
            if (!match.Success) return null;
            var shield = _scope.Shield;
            var much = _scope.ThatMuch = Amount.OfPrevented;
            Effect then;
            if (match.Groups["life"].Success) then = new GainLife(PlayerSet.You, much);
            else if (match.Groups["exile"].Success) then = new ExileTop(PlayerSet.You, much);
            else if (match.Groups["type"].Success) then = ParseCards(match.Groups["on"].Value) is CardSet cards ? new AddCounters(cards, match.Groups["type"].Value, much) : null;
            else if (match.Groups["token"].Success) then = ParseClause($"create that many {match.Groups["token"].Value}s{match.Groups["with"].Value}");
            else if (match.Groups["when"].Success) then = ParseWhenYouDo(match.Groups["then"].Value);
            else then = ParseClause(match.Groups["then"].Value) is Effect effect && (!effect.HasChoice || effect is DealDamage) ? effect : null;
            if (then == null) return null;
            if (match.Groups["from"].Success)
            {
                var from = new RuleChange(RuleType.Damage);
                if (!SetDealer(from, match.Groups["from"].Value + " source")) return null;
                shield.ThenOnlyFrom = from.Cards;
            }
            shield.Then = then;
            if (Regex.IsMatch(match.Value, "\\b(?:that|the) source's?\\b", Options)) shield.IsForEachSource = true;
            _scope.Shield = null;
            return new Sequence();
        }
    }
}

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
    // Several sentences that belong together, on cards that are seldom played: what happens because of something "this way",
    // the same thing "instead" in one case, tables of die rolls with something added, and things that are chosen first.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] SeldomPhrases = new[]
        {
            (@"\bconvert (~|(?:it|target|that|them)\b)", "transform $1"),
            (@"\bto the battlefield converted\b", "to the battlefield transformed"),
            (@"\bthat (?:has|have) (an? \+1/\+1 counter) on (?:it|them)\b", "with $1 on it"),
            (@"\bIf (~ (?:is|isn't) an? [A-Za-z ]+), it becomes\b", "If $1, ~ becomes"),
            (@"\bIf any source you control would deal damage to a permanent or player this turn, it deals (double|triple) that damage to that permanent or player instead\.", "If a source you control would deal damage to a permanent or player this turn, it deals $1 that damage instead."),
            (@"\bdeals damage to the player or planeswalker it's attacking equal to ([^.]+)\.", "deals damage equal to $1 to the player or planeswalker it's attacking."),
            (@"\bsearch your graveyard, hand, and library for\b", "search your graveyard, hand, and/or library for"),
            (@"(?<=\btokens that are copies of [^.,]+), except they have """, ", except it has \""),
            (@"\bthe chosen creature\b(?= from combat| gains| gets| deals| can't)", "that creature"),
            (@"\bthe creature that attacked\b(?= gains| gets)", "that creature"),
            (@"\breveal (?:it|them) and put a (\w+) counter on ~\.", "reveal it. If you do, put a $1 counter on ~."),
            (@"\bMove all \+1/\+1 counters from\b", "Move all +1/+1 counters from"),
            (@"\bthe number of card in your graveyard\b", "the number of cards in your graveyard"),
            (@"\bChoose (another target [^.]+?|target [^.]+?)\. When that creature dies this turn, return it to the battlefield\b", "When $1 dies this turn, return that card to the battlefield")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex IsOneOfTypes = new Regex("^(?<what>it|that creature|that card|that permanent|~)(?:'s| is| was) an? (?<types>[A-Z][a-z]+(?:, (?:an? )?[A-Z][a-z]+)*,? or (?:an? )?[A-Z][a-z]+)(?<card>(?: creature| permanent)? card)?$", RegexOptions.CultureInvariant);
        private static readonly Regex SpentToCast = new Regex("^(?:at least )?(?<n>[a-z]+)(?: or more)? mana was spent to cast (?:that spell|it)$", Options);
        private static readonly Regex DifferentValuesExiled = new Regex("^cards with (?<n>[a-z]+) or more different mana values are exiled with ~$", Options);
        private static readonly Regex TheirLifeThisTurn = new Regex("^(?<who>an opponent|that player|you|a player) (?<how>lost|gained) (?<n>\\d+) or more life this turn$", Options);
        private static readonly Regex DealtDamageThisTurn = new Regex("^(?<who>an opponent|that player|a player|target opponent) was dealt (?<combat>combat )?damage this turn$", Options);
        private static readonly Regex CrewedNow = new Regex("^an? (?<what>[A-Za-z]+) crewed (?:it|~) this turn$", Options);
        private static readonly Regex SharesTypeWithExiled = new Regex("^it shares a card type with the exiled card$", Options);
        private static readonly Regex KickedWithMana = new Regex(@"^(?:it|~) was kicked with its (?<mana>(?:\{[^}]+\})+) kicker$", Options);
        private static readonly Regex YouControlledIt = new Regex("^you controlled that (?:creature|permanent)$", Options);
        private static readonly Regex DefenderHasRads = new Regex("^defending player has an? (?<type>[a-z]+) counter$", Options);
        private static readonly Regex NoneLost = new Regex("^no life (?:is|was) lost this way$", Options);
        private static readonly Regex DrewNothing = new Regex("^you (?:didn't draw|drew no) cards this way$", Options);
        private static readonly Regex HasKeywordNow = new Regex("^it has (?<keyword>madness)$", Options);

        /// <summary>The creatures that were tapped to crew this Vehicle since the turn began.</summary>
        internal static IEnumerable<CardSnapshot> FindCrewOf(EffectContext c) => c.State.History.Where(e => e.Type == TriggerType.ActivatesAbility && e.Item?.SourceCardId == c.Source.InstanceId && e.Item.Ability is ActivatedAbility crew && crew.Cost.TapPower > 0)
            .SelectMany(e => e.Item.PaidCards).Where(p => p.Kind == CostKind.Tap).Select(p => p.Card);

        private Condition ParseStoryCondition(string text)
        {
            var match = IsOneOfTypes.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value);
                var types = Regex.Split(match.Groups["types"].Value, ",? or |, ").Select(t => Regex.Replace(t, "^an? ", "")).ToList();
                if (cards == null || types.Any(t => Subtypes.Find(t) == null)) return null;
                return new Condition(text, c => cards.Recall(c).Any(o => types.Any(c.Remember(o).Looks.HasType)));
            }
            match = SpentToCast.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                _scope.ThatMuch = new Amount("the mana spent", c => c.Trigger?.Card?.ManaSpent?.Count ?? 0);
                return n < 1 ? null : new Condition(text, c => c.Trigger?.Card?.ManaSpent?.Count >= n);
            }
            match = DifferentValuesExiled.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => CardSet.ExiledWithSource.Find(c).Select(o => o.ManaValue).Distinct().Count() >= n);
            }
            match = TheirLifeThisTurn.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : match.Groups["who"].Value.StartsWith("a ", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Everyone : ParsePlayers(match.Groups["who"].Value);
                var (type, n) = (match.Groups["how"].Value.Equals("lost", StringComparison.OrdinalIgnoreCase) ? TriggerType.LoseLife : TriggerType.GainLife, int.Parse(match.Groups["n"].Value));
                return who == null ? null : new Condition(text, c => who.Find(c).Any(o => c.State.History.Where(e => e.Type == type && e.PlayerId == o.PlayerId).Sum(e => e.Amount) >= n));
            }
            match = DealtDamageThisTurn.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : match.Groups["who"].Value.StartsWith("a ", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Everyone : ParsePlayers(match.Groups["who"].Value);
                var type = match.Groups["combat"].Success ? TriggerType.DealsCombatDamage : TriggerType.DealsDamage;
                return who == null ? null : new Condition(text, c => who.Find(c).Any(o => c.State.History.Any(e => e.Type == type && !e.IsAllDamage && e.PlayerId == o.PlayerId)));
            }
            match = CrewedNow.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new Condition(text, c => FindCrewOf(c).Any(o => filter.MatchesSnapshot(o, c)));
            }
            if (SharesTypeWithExiled.IsMatch(text)) return _scope.It is CardSet it ? new Condition(text, c => it.Recall(c).Any(o => CardSet.ExiledWithSource.Find(c).Any(e => CardTypes.Any(t => c.Remember(o).Looks.HasType(t) && e.Face.HasType(t))))) : null;
            match = KickedWithMana.Match(text);
            if (match.Success) return Condition.WasKickedWith(match.Groups["mana"].Value);
            if (YouControlledIt.IsMatch(text)) return _scope.That is CardSet that ? new Condition(text, c => that.Recall(c).Any(o => c.Remember(o).ControllerId == c.ControllerId)) : null;
            match = DefenderHasRads.Match(text);
            if (match.Success)
            {
                var type = match.Groups["type"].Value.ToLowerInvariant();
                return new Condition(text, c => c.Source.AttackTarget is GameTarget target && (target.PlayerId ?? (target.CardId is int id ? c.State.GetCard(id).ControllerId : (int?)null)) is int player &&
                    (type == "poison" ? c.State.GetPlayer(player).PoisonCounters : c.State.GetPlayer(player).GetCounters(type)) > 0);
            }
            if (NoneLost.IsMatch(text)) return new Condition(text, c => !c.State.History.Skip(c.EventsBefore).Any(e => e.Type == TriggerType.LoseLife && e.Amount > 0));
            if (DrewNothing.IsMatch(text)) return new Condition(text, c => !c.State.History.Skip(c.EventsBefore).Any(e => e.Type == TriggerType.DrawsCard && e.PlayerId == c.ControllerId));
            match = HasKeywordNow.Match(text);
            if (match.Success) return _scope.It is CardSet card ? new Condition(text, c => c.Trigger?.IsUnknown != true && card.Recall(c).Any(o => o.Face.Behavior.Madness != null)) : null;
            return null;
        }

        // ---------------------------------------------------------------- What is counted

        private static readonly Regex HurtByIt = new Regex("^(?:the number of )?creatures? dealt damage this way$", Options);
        private static readonly Regex DealtToThem = new Regex("^the (?:total )?amount of damage dealt to (?:your opponents|(?<who>that player)) this turn$", Options);
        private static readonly Regex TypesAmongThose = new Regex("^(?:the number of )?card types? among (?<which>those cards|them|the (?:exiled|milled|discarded) cards)$", Options);
        private static readonly Regex TappedForIt = new Regex("^(?:the number of )?(?<what>[A-Za-z]+) tapped this way$", Options);
        private static readonly Regex ThatCrewedIt = new Regex("^(?:the number of )?creatures? that crewed (?:it|~) this turn$", Options);
        private static readonly Regex ThatBlockIt = new Regex("^(?:the number of )?creatures? blocking (?:it|that creature)$", Options);
        private static readonly Regex OfExiledBySource = new Regex("^the (?<which>exiled|discarded|milled|revealed) card's (?<stat>power|toughness|mana value)$", Options);
        private static readonly Regex PlayersWithMore = new Regex("^the number of (?<who>players|opponents) who control at least (?<n>[a-z]+) more (?<what>[a-z]+) than you$", Options);
        private static readonly Regex OwnedInBoth = new Regex("^the (?:total )?number of cards you own in exile and in your graveyard that (?<what>.+)$", Options);
        private static readonly Regex CountersAmongTheirs = new Regex("^the number of (?<type>[+-]1/[+-]1 |[a-z]+ )?counters among (?<what>[a-z]+) (?<who>target player|target opponent|that player|your opponents) controls?$", Options);
        private static readonly Regex ThosePlayersHave = new Regex("^the (?:total )?number of (?<what>[a-z ]+?) those players control$", Options);
        private static readonly Regex GreatestAmongMoved = new Regex("^the (?<how>greatest|total) (?<stat>power|toughness|mana value) (?:among|of) (?:the )?(?<what>cards|creatures|permanents|creature cards) (?<verb>exiled|discarded|sacrificed|destroyed|milled) this way$", Options);
        private static readonly Regex PlusAnother = new Regex("^(?<n>one|two|three|four|five) plus (?<more>.+)$", Options);
        private static readonly Regex PaidOnEntering = new Regex("^(?:the life paid as ~ entered|the last noted life total for ~)$", Options);

        private Amount ParseStoryAmount(string text)
        {
            if (PaidOnEntering.IsMatch(text)) return new Amount(text, c => c.Remember(c.Source).NotedNumber);
            if (HurtByIt.IsMatch(text)) return new Amount(text, c => SeldomPlays.FindHurt(c).Count);
            var match = DealtToThem.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Success ? _scope.ThatPlayer : PlayerSet.Opponents;
                return who == null ? null : new Amount(text, c =>
                {
                    var ids = who.Find(c).Select(o => o.PlayerId).ToList();
                    return c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId is int id && ids.Contains(id)).Sum(e => e.Amount);
                });
            }
            match = TypesAmongThose.Match(text);
            if (match.Success)
            {
                var cards = _scope.Those ?? _scope.That ?? _scope.It;
                return cards == null ? null : new Amount(text, c => CardTypes.Count(t => cards.Recall(c).Any(o => o.Face.HasType(t))));
            }
            if (TappedForIt.IsMatch(text)) return _scope.HasTappedSome ? Amount.ThatMany : null;
            if (ThatCrewedIt.IsMatch(text)) return new Amount(text, c => FindCrewOf(c).Select(o => o.CardId).Distinct().Count());
            if (ThatBlockIt.IsMatch(text)) return (_scope.That ?? _scope.It) is CardSet blocked ? CountBlockers(text, blocked) : null;
            match = OfExiledBySource.Match(text);
            if (match.Success)
            {
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                var to = match.Groups["which"].Value.Equals("exiled", StringComparison.OrdinalIgnoreCase) ? ZoneType.Exile : ZoneType.Graveyard;
                if (match.Groups["which"].Value.Equals("revealed", StringComparison.OrdinalIgnoreCase)) return null;
                return new Amount(text, c =>
                {
                    var moved = c.MovedCards.LastOrDefault(m => m.To == to).Card;
                    var card = moved == null && to == ZoneType.Exile ? CardSet.ExiledWithSource.Find(c).LastOrDefault() : moved == null ? null : c.State.TryGetCard(moved.CardId, out var found) ? found : null;
                    return card == null ? 0 : stat == "power" ? card.Power : stat == "toughness" ? card.Toughness : card.ManaValue;
                });
            }
            match = PlayersWithMore.Match(text);
            if (match.Success)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value));
                return n < 1 || filter == null ? null : new Amount(text, c =>
                {
                    int Count(PlayerState o) => o.Battlefield.Count(card => filter.Matches(card, c));
                    return c.State.LivingPlayers.Count(o => Count(o) >= Count(c.Controller) + n);
                });
            }
            match = OwnedInBoth.Match(text);
            if (match.Success)
            {
                var kinds = Regex.Split(match.Groups["what"].Value, ",? and/or | or |, ", Options).Select(ParseCardKind).ToList();
                return kinds.Contains(null) ? null : new Amount(text, c => c.State.Cards.Count(o => o.OwnerId == c.ControllerId && !o.HasLeftGame && !o.IsHidden && (o.Zone == ZoneType.Exile || o.Zone == ZoneType.Graveyard) && kinds.Any(k => k(o))));
            }
            match = CountersAmongTheirs.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                var who = filter == null ? null : match.Groups["who"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : ParsePlayers(match.Groups["who"].Value);
                var type = match.Groups["type"].Value.Trim().ToLowerInvariant();
                return who == null ? null : new Amount(text, c => who.Find(c).SelectMany(o => o.Battlefield).Where(o => filter.Matches(o, c)).Sum(o => type.Length > 0 ? o.GetCounters(type) : o.Counters.Values.Sum()));
            }
            match = ThosePlayersHave.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                var who = _scope.ThatPlayer;
                return filter == null || who == null ? null : new Amount(text, c => who.Find(c).SelectMany(o => o.Battlefield).Count(o => filter.Matches(o, c)));
            }
            match = GreatestAmongMoved.Match(text);
            if (match.Success)
            {
                var (stat, verb, isTotal) = (match.Groups["stat"].Value.ToLowerInvariant(), match.Groups["verb"].Value.ToLowerInvariant(), match.Groups["how"].Value.Equals("total", StringComparison.OrdinalIgnoreCase));
                var onlyCreatures = match.Groups["what"].Value.StartsWith("creature", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c =>
                {
                    var moved = c.MovedCards.Where(m => (verb == "exiled" ? m.To == ZoneType.Exile : verb == "discarded" ? m.Card.Cause == MoveCause.Discarded : verb == "milled" ? m.Card.Cause == MoveCause.Milled && EffectContext.IsPublic(m.To)
                            : m.From == ZoneType.Battlefield && (m.To == ZoneType.Graveyard || m.Card.Cause == (verb == "destroyed" ? MoveCause.Destroyed : MoveCause.Sacrificed))) &&
                        (!onlyCreatures || m.Card.Looks.HasType("Creature"))).Select(m => stat == "power" ? m.Card.Power : stat == "toughness" ? m.Card.Toughness : m.Card.ManaValue).ToList();
                    return moved.Count == 0 ? 0 : isTotal ? moved.Sum() : moved.Max();
                });
            }
            match = PlusAnother.Match(text);
            if (match.Success)
            {
                var more = ParseExpression(match.Groups["more"].Value);
                return more?.Plus(ParseWord(match.Groups["n"].Value.ToLowerInvariant()));
            }
            return null;
        }

        private static Amount CountBlockers(string text, CardSet blocked) => new Amount(text, c => blocked.Find(c).Sum(o => c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == o.InstanceId)?.BlockerIds.Count ?? 0));

        /// <summary>"Are instant cards", "are named ~" or "have an Adventure".</summary>
        private Func<CardInstance, bool> ParseCardKind(string text)
        {
            text = text.Trim();
            var named = Regex.Match(text, "^are named (?<name>.+)$", Options);
            if (named.Success)
            {
                var name = named.Groups["name"].Value.Replace("~", _name);
                return card => card.IsNamed(name);
            }
            if (Regex.IsMatch(text, "^have an Adventure$", Options)) return card => card.Definition.Layout == "adventure";
            var type = Regex.Replace(Regex.Replace(text, "^are ", "", Options), " cards?$", "", Options);
            var one = Subtypes.Find(type) ?? CardTypes.FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase));
            return one == null ? (Func<CardInstance, bool>)null : card => card.Face.HasType(one);
        }

        private static readonly Regex StoryQualifier = new Regex("^(?<noun>.+?)(?:, | )(?:" +
            "that (?:has|have) (?<adventure>an Adventure)|" +
            "that (?:doesn't|don't) have the same name as (?<other>an? [^.,]+? you control)|" +
            "(?:with the same name as|that has the same name as) (?<same>that card|that creature|it)|" +
            "other than (?<not>that creature|that permanent|that card))$", Options);

        private bool AddStoryQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = StoryQualifier.Match(text);
            if (!match.Success) return false;
            if (match.Groups["adventure"].Success) conditions.Add((card, _) => card.Definition.Layout == "adventure");
            else if (match.Groups["other"].Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["other"].Value, "^an? ", "", Options));
                if (filter == null) return false;
                conditions.Add((card, c) => !filter.FindIn(ZoneType.Battlefield, c).Any(card.HasNameOf));
            }
            else
            {
                var isSame = match.Groups["same"].Success;
                var that = FindMeant(match.Groups[isSame ? "same" : "not"].Value) ?? _scope.That;
                if (that == null) return false;
                if (isSame) conditions.Add((card, c) => that.Recall(c).Any(o => card.HasNameOf(c.Remember(o).Names)));
                else conditions.Add((card, c) => !that.Find(c).Contains(card));
            }
            text = match.Groups["noun"].Value;
            return true;
        }
    }
}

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
    // Wordings of cards that are seldom played: what a condition compares, what is counted, and the same said in other words.
    // OracleParser.SeldomScenes.cs has what they do, and OracleParser.SeldomRules.cs their events and rules that are always true.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static string RewordSeldom(string line)
        {
            foreach (var (from, to) in SeldomRewords.Concat(SeldomPhrases).Concat(DeedRewords).Concat(TwistRewords).Concat(StepRewords).Concat(LineRewords).Concat(OfferRewords).Concat(RestRewords).Concat(EndRewords).Concat(OwnRewords).Concat(OddRewords).Concat(ExtractionRewords).Concat(AbilityWordRewords).Concat(BandRewords)) line = from.Replace(line, to);
            // What comes after a cost begins with a capital letter again.
            return AfterCost.Replace(line, m => m.Groups["cost"].Value + m.Groups["letter"].Value.ToUpperInvariant());
        }

        private static readonly Regex AfterCost = new Regex("^(?<cost>[^\"\\n]+?: )(?<letter>[a-z])", RegexOptions.CultureInvariant);
        private static readonly (Regex From, string To)[] SeldomRewords = new[]
        {
            (@"\bfrom among the milled cards\b", "from among them"),
            (@"\breturn ((?:an?|up to (?:one|two|three)|any number of) [^.,]*?cards?) from among them to your hand\b", "put $1 from among them into your hand"),
            (@"\bMill (\w+) cards, then put any number of ([^.,]*?cards) milled this way into your hand\.", "Mill $1 cards, then put any number of $2 from among them into your hand."),
            (@"\bUntil end of turn, (target creature [^,.]*?) assigns combat damage equal to its toughness rather than its power\.", "$1 assigns combat damage equal to its toughness rather than its power this turn."),
            (@"\bput \+1/\+1 counters on (that creature|it|~|target creature[^,.]*?) equal to ([^.]+)\.", "put a number of +1/+1 counters on $1 equal to $2."),
            (@"\bas this ability resolves\b", ""),
            (@"(?<=, where X is the number of [^.,]+?) as this ability resolves\b", ""),
            (@"(?<=\byou get [^.]*?), then you may pay ((?:any amount of|one or more|an amount of|X|[a-z]+) \{E\})", ". You may pay $1"),
            (@"\bThen you may pay ((?:any amount of|one or more|an amount of) \{E\})", "You may pay $1"),
            (@"\b(exile (?:up to one )?target [^.]+\.) If you do, copy it\.", "$1 Copy it."),
            (@"\bThe owner of (target [^.,]+?) puts it on their choice of the top or bottom of their library\b", "$1's owner puts it on their choice of the top or bottom of their library"),
            (@"\bAll creatures your opponents control able to block (.+?) this turn do so\.", "All creatures able to block $1 this turn do so."),
            (@"\b(amass [A-Z][a-z]+ \w+), then the Army you amassed (deals .+?)\.", "$1. That creature $2."),
            (@"\bunless its controller pays twice \{X\}", "unless its controller pays {X}{X}"),
            (@"(?<=\btoken named [^.]+)\. It has (indestructible), (""[^""]+""),? and (equip (?:\{\d+\})+)\.", " with $1, $2, and $3."),
            (@"\ball black and all red (creature cards)\b", "all black or red $1"),
            (@"^Return to (your hand|the battlefield(?: tapped)?) (all [^.]+?)\.", "Return $2 to $1."),
            (@"\b(Each player) returns to the battlefield (all [^.]+?)\.", "$1 returns $2 to the battlefield."),
            (@"\bPut onto the battlefield under your control (all creature cards in all graveyards[^.]*?)\.", "Put $1 onto the battlefield under your control."),
            (@"\bExile all cards from all hands and graveyards\.", "Exile all cards from all hands. Exile all graveyards."),
            (@"\bchoose up to that many (target [^.]+?)\. Put a \+1/\+1 counter on each of them\.", "put a +1/+1 counter on each of up to X $1, where X is that amount."),
            (@"\bThat card enters under your control if\b", "It enters under your control if"),
            (@"\bChoose another player\.", "Choose an opponent."),
            (@"\bthe number of your opponents (who|with)\b", "the number of opponents $1")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Conditions

        private static readonly (Regex From, string To)[] SeldomConditions = new[]
        {
            (@"^(that [a-z]+|~) has (power|toughness|mana value) (\w+(?: or greater| or less)?)$", "$1's $2 is $3"),
            (@"^(?:it|he|she) has (power|toughness|mana value) (\w+(?: or greater| or less)?)$", "its $1 is $2"),
            (@"^the creature had (power|toughness|mana value) (\w+(?: or greater| or less)?)$", "its $1 was $2"),
            (@"^you had a land enter under your control this turn$", "a land entered under your control this turn"),
            (@"^an? (\w+) entered the battlefield under your control this turn$", "a $1 entered under your control this turn")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static readonly Regex ManaValuesInGraveyard = new Regex("^there are (?<n>[a-z]+) or more (?:different )?mana values among cards in your graveyard$", Options);
        private static readonly Regex ResolvesFirst = new Regex("^(?:this is|it's) the (?<n>first|second|third) time this ability has resolved this turn$", Options);
        private static readonly Regex HasEveryColor = new Regex("^(?<what>it|that [a-z]+)(?: is|'s| was) all colors$", Options);
        private static readonly Regex CountersOnThings = new Regex(@"^(?<what>it|~|that [a-z]+) has (?<exact>exactly )?(?<n>[a-z]+)(?: or (?<limit>more|fewer))? (?<type>[+-]1/[+-]1|[a-z]+) counters on it$", Options);
        private static readonly Regex ComparesStats = new Regex("^(?<one>(?:its|~'s|that [a-z]+'s|the sacrificed [a-z]+'s) (?:power|toughness|mana value)|your life total) is (?<how>greater|less) than(?<equal> or equal to)? (?<two>.+)$", Options);
        private static readonly Regex DiffersFromBase = new Regex("^its power (?:is|was) different from its base power$", Options);
        private static readonly Regex HasLowerValue = new Regex("^(?:it|that [a-z]+) has mana value less than (?<than>.+)$", Options);
        private static readonly Regex OpponentControlsSome = new Regex("^(?<who>an opponent|target opponent|that player) controls at least (?<n>[a-z]+) more (?<what>[a-z ]+) than you$", Options);
        private static readonly Regex DidThisTurn = new Regex("^you control an? (?<what>[a-z ]+) that (?<did>fought|dealt damage|dealt combat damage to a player) this turn$", Options);
        private static readonly Regex TreasurePaysAbility = new Regex("^mana from an? (?<what>Treasure) was spent to activate this ability$", Options);
        private static readonly Regex PutSomewhere = new Regex("^you put (?<n>an?|no) (?<what>[A-Za-z, /-]*?cards?) into your (?<where>hand|graveyard) this way$", Options);
        private static readonly Regex IsAttackingNow = new Regex("^(?<what>it|he|she|that creature)(?: is|'s) (?<how>attacking|blocking|tapped|untapped)$", Options);
        private static readonly Regex TwoShareTypes = new Regex("^two cards that share all their card types were milled this way$", Options);
        private static readonly Regex HalfOfStart = new Regex("^your life total is (?<how>less|greater) than(?<equal> or equal to)? half your starting life total$", Options);
        private static readonly Regex CountersAmongMany = new Regex("^there are (?<n>[a-z-]+) or more (?<type>[a-z]+) counters among (?<what>[A-Za-z ]+)$", Options);
        private static readonly Regex OfColorless = new Regex("^there are (?<n>[a-z]+) or more (?<what>card types) among the sacrificed permanents$", Options);
        private static readonly Regex CameFromLibrary = new Regex("^(?:it|~) (?<entered>entered from your library or )?was cast from your library$", Options);

        /// <summary>The cards that "it", "that creature" or the name of the card stand for. Null if the text did not name any.</summary>
        private CardSet FindMeant(string what)
        {
            what = what.ToLowerInvariant();
            return what[0] == '~' ? _scope.This : what.StartsWith("that", StringComparison.Ordinal) ? _scope.That : _scope.It;
        }

        private static readonly Regex GiverByName = new Regex("^the permanent named (?<name>.+)$", Options);

        /// <summary>"Whenever this creature attacks, you may have it fight Grothama": the card that gave another one this ability.</summary>
        private CardSet ParseSeldomCards(string text)
        {
            var match = GiverByName.Match(text);
            return match.Success ? _scope.Mention(ParseGiver(match.Groups["name"].Value)) : null;
        }

        private static CardSet ParseGiver(string name) => new CardSet(name, c => FindGiver(name, c) is CardInstance giver ? new[] { giver } : Array.Empty<CardInstance>(),
            c => (c.Giver is (int, int) giver ? c.State.GetCard(giver.CardId) : FindGiver(name, c)) is CardInstance card ? new[] { card } : Array.Empty<CardInstance>());

        /// <summary>
        /// The permanent that gave an ability in which its name is written (201.5a). What the ability itself has sacrificed, exiled or returned is meant where it is now. For a token it
        /// is what has created it, and for everything else the one with that name, first of all the one that is attached to the owner of the ability.
        /// </summary>
        private static CardInstance FindGiver(string name, EffectContext context)
        {
            if ((context.Giver ?? context.Source.Face.Behavior.Giver) is (int, int) by)
            {
                var giver = context.State.GetCard(by.CardId);
                var hasMovedByThis = giver.ZoneChangeCount == by.ZoneChanges + 1 && EffectContext.IsPublic(giver.Zone) &&
                    (context.Paid.Any(p => p.Card.CardId == giver.InstanceId) || context.MovedCards.Any(m => m.Card.CardId == giver.InstanceId));
                // Once that permanent is gone, no other one takes its place.
                return giver.ZoneChangeCount == by.ZoneChanges || hasMovedByThis ? giver : null;
            }
            return context.State.Battlefield.Where(o => o.IsNamed(name)).OrderByDescending(o => o.AttachedToId == context.Source.InstanceId).FirstOrDefault();
        }

        private Condition ParseSeldomCondition(string text)
        {
            if ((ParseStoryCondition(text) ?? ParseDeedCondition(text) ?? ParseStepCondition(text) ?? ParseLineCondition(text) ?? ParseOfferCondition(text) ?? ParseRestCondition(text) ?? ParseEndCondition(text) ?? ReadFrom(OwnConditions, text) ?? ReadFrom(OddConditions, text)) is Condition told) return told;
            foreach (var (from, to) in SeldomConditions)
            {
                if (from.IsMatch(text)) return ParseCondition(from.Replace(text, to));
            }
            var match = ManaValuesInGraveyard.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => c.Controller.Graveyard.Select(o => o.ManaValue).Distinct().Count() >= n);
            }
            if (text.Equals("you win the clash", StringComparison.OrdinalIgnoreCase)) return new Condition(text, c => c.HasWonClash);
            match = ResolvesFirst.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.Equals("first", StringComparison.OrdinalIgnoreCase) ? "one" : match.Groups["n"].Value.Equals("second", StringComparison.OrdinalIgnoreCase) ? "two" : "three");
                return new Condition(text, c => c.CountResolutions() == n);
            }
            match = HasEveryColor.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value);
                return cards == null ? null : new Condition(text, c => cards.Recall(c).Any(o => c.Remember(o).Looks.Colors.Count == 5));
            }
            match = CountersOnThings.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value);
                var (n, type, limit) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value.ToLowerInvariant(), match.Groups["limit"].Value.ToLowerInvariant());
                if (cards == null || n < 1 || match.Groups["exact"].Success == match.Groups["limit"].Success) return null;
                return new Condition(text, c => cards.Recall(c).Any(o =>
                {
                    var count = c.Remember(o).Counters.TryGetValue(type, out var found) ? found : 0;
                    return limit == "more" ? count >= n : limit == "fewer" ? count <= n : count == n;
                }));
            }
            match = HalfOfStart.Match(text);
            if (match.Success)
            {
                var (isLess, orEqual) = (match.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase), match.Groups["equal"].Success);
                return new Condition(text, c =>
                {
                    var difference = (2 * c.Controller.Life).CompareTo(c.State.Rules.StartingLife);
                    return difference == 0 ? orEqual : difference < 0 == isLess;
                });
            }
            match = ComparesStats.Match(text);
            if (match.Success)
            {
                var (one, two) = (ParseExpression(match.Groups["one"].Value), ParseExpression(match.Groups["two"].Value));
                var (isGreater, orEqual) = (match.Groups["how"].Value.Equals("greater", StringComparison.OrdinalIgnoreCase), match.Groups["equal"].Success);
                return one == null || two == null ? null : new Condition(text, c =>
                {
                    var difference = one.Evaluate(c).CompareTo(two.Evaluate(c));
                    return difference == 0 ? orEqual : difference > 0 == isGreater;
                });
            }
            if (DiffersFromBase.IsMatch(text)) return _scope.It is CardSet it ? new Condition(text, c => it.Recall(c).Select(c.Remember).Any(s => s.Power != s.Looks.BasePower)) : null;
            match = HasLowerValue.Match(text);
            if (match.Success)
            {
                var (cards, than) = (FindMeant(text.Split(' ')[0]), ParseExpression(match.Groups["than"].Value));
                return cards == null || than == null ? null : new Condition(text, c => cards.Recall(c).Any(o => c.Remember(o).ManaValue < than.Evaluate(c)));
            }
            match = OpponentControlsSome.Match(text);
            if (match.Success)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value));
                var who = match.Groups["who"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : ParsePlayers(match.Groups["who"].Value);
                if (n < 1 || filter == null || who == null || filter.Side != Side.Any) return null;
                return new Condition(text, c =>
                {
                    int Count(PlayerState o) => o.Battlefield.Count(card => filter.Matches(card, c));
                    return who.Find(c).Any(o => Count(o) >= Count(c.Controller) + n);
                });
            }
            match = DidThisTurn.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value + " you control");
                var did = match.Groups["did"].Value.ToLowerInvariant();
                var type = did == "fought" ? TriggerType.Fights : did == "dealt damage" ? TriggerType.DealsDamage : TriggerType.DealsCombatDamage;
                return filter == null ? null : new Condition(text, c => filter.FindIn(ZoneType.Battlefield, c).Any(o =>
                    c.State.History.Any(e => e.Type == type && e.Card == o && (type != TriggerType.DealsCombatDamage || e.PlayerId != null) && (e.Snapshot == null || e.Snapshot.ZoneChangeCount == o.ZoneChangeCount))));
            }
            if (TreasurePaysAbility.IsMatch(text)) return new Condition(text, c => c.Item?.Payment.Any(u => u.IsFromTreasure) == true);
            match = PutSomewhere.Match(text);
            if (match.Success)
            {
                var filter = ParseMoved(Regex.Replace(match.Groups["what"].Value, "cards$", "card", Options));
                var (isNone, to) = (match.Groups["n"].Value.Equals("no", StringComparison.OrdinalIgnoreCase), match.Groups["where"].Value.Equals("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard);
                return filter == null ? null : new Condition(text, c => c.MovedCards.Any(m => m.To == to && m.Card.OwnerId == c.ControllerId && filter.MatchesSnapshot(m.Card, c)) != isNone);
            }
            match = IsAttackingNow.Match(text);
            if (match.Success)
            {
                var (cards, how) = (FindMeant(match.Groups["what"].Value), match.Groups["how"].Value.ToLowerInvariant());
                return cards == null ? null : new Condition(text, c => cards.Find(c).Any(o => o.Zone == ZoneType.Battlefield && (how == "attacking" ? c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true
                    : how == "blocking" ? c.State.Combat?.IsBlocking(o.InstanceId) == true : o.IsTapped == (how == "tapped"))));
            }
            if (TwoShareTypes.IsMatch(text))
            {
                return new Condition(text, c =>
                {
                    var milled = c.Milled.Select(m => string.Join(" ", CardTypes.Where(m.Looks.HasType))).ToList();
                    return milled.Distinct().Count() < milled.Count;
                });
            }
            match = CountersAmongMany.Match(text);
            if (match.Success)
            {
                var (n, filter, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value), match.Groups["type"].Value.ToLowerInvariant());
                if (match.Groups["n"].Value.Equals("twenty-five", StringComparison.OrdinalIgnoreCase)) n = 25;
                return n < 1 || filter == null ? null : new Condition(text, c => filter.FindIn(ZoneType.Battlefield, c).Sum(o => o.GetCounters(type)) >= n);
            }
            match = OfColorless.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => CardTypes.Count(t => c.Paid.Any(o => o.Kind == CostKind.Sacrifice && o.Card.Looks.HasType(t))) >= n);
            }
            match = CameFromLibrary.Match(text);
            if (match.Success)
            {
                var orEntered = match.Groups["entered"].Success;
                return new Condition(text, c => c.Source.OwnerId == c.ControllerId && (c.Remember(c.Source).CastFrom == ZoneType.Library || (orEntered && c.Trigger?.Type == TriggerType.EntersBattlefield && c.Trigger.CameFrom == ZoneType.Library)));
            }
            return null;
        }

        // ---------------------------------------------------------------- What is counted

        private static readonly Regex SeldomQualifier = new Regex("^(?<noun>.+?)(?:, | )(?:" +
            "that (?:was|were) (?<away>(?:discarded|cycled) or )?put there from (?<from>anywhere|a library|anywhere other than the battlefield|(?:your|their) library) this turn|" +
            "that you (?<tossed>cycled or discarded|discarded) this turn|" +
            "with (?<color>one or more colors)|" +
            "that (?:is|are|'s) in (?<face>exile))$", Options);

        /// <summary>What can be said about a card after its kind and place, such as "that was put there from anywhere this turn".</summary>
        private bool AddSeldomQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            if (AddStoryQualifier(ref text, conditions) || AddStepQualifier(ref text, conditions) || AddLineQualifier(ref text, conditions) || AddOfferQualifier(ref text, conditions) || AddRestQualifier(ref text, conditions) || AddOwnQualifier(ref text, conditions) || AddExtractionQualifier(ref text, conditions) || AddBandQualifier(ref text, conditions)) return true;
            var match = SeldomQualifier.Match(text);
            if (!match.Success || match.Groups["face"].Success) return false;
            if (match.Groups["from"].Success)
            {
                var (from, orHand) = (match.Groups["from"].Value.ToLowerInvariant(), match.Groups["away"].Success);
                conditions.Add((card, c) => c.State.History.LastOrDefault(e => e.Type == TriggerType.PutIntoGraveyard && e.Card == card) is TriggerEvent put && card.Zone == ZoneType.Graveyard &&
                    (from == "anywhere" || (from.EndsWith("library", StringComparison.Ordinal) ? put.CameFrom == ZoneType.Library || (orHand && put.CameFrom == ZoneType.Hand) : put.CameFrom != ZoneType.Battlefield)));
            }
            else if (match.Groups["tossed"].Success)
            {
                // With madness it was in exile in between, and can still be found (400.7k).
                conditions.Add((card, c) => c.State.History.Any(e => e.Type == TriggerType.Discards && e.Card == card && e.PlayerId == c.ControllerId) &&
                    c.State.History.LastOrDefault(e => e.Type == TriggerType.PutIntoGraveyard && e.Card == card)?.CameFrom is ZoneType from &&
                    (from == ZoneType.Hand || (from == ZoneType.Exile && card.Face.Behavior.Madness != null)));
            }
            else conditions.Add((card, _) => card.Effective.Colors.Count > 0);
            text = match.Groups["noun"].Value;
            return true;
        }

        private static readonly Regex BasePowerOf = new Regex("^(?<what>its|~'s|that creature's) base power$", Options);
        private static readonly Regex EnergyYouHave = new Regex(@"^the (?:amount|number) of \{E\} you have$", Options);
        private static readonly Regex EnergyPaidNow = new Regex(@"^the (?:amount|number) of \{E\} paid this way$", Options);
        private static readonly Regex OpponentsWithSome = new Regex("^the number of opponents (?:who have|with) (?<n>[a-z]+) or more (?<what>poison counters|cards in (?:their )?hand)$", Options);
        private static readonly Regex BuriedFrom = new Regex("^the number of cards (?:that were )?put into your graveyard from your (?<one>hand|library)(?: or (?<two>hand|library))? this turn$", Options);
        private static readonly Regex WalkerTypes = new Regex("^the number of planeswalker types among (?<what>planeswalkers you control)$", Options);
        private static readonly Regex GreatestSpellValue = new Regex("^the greatest mana value among (?<what>[a-z ]*?spells) you've cast this turn$", Options);
        private static readonly Regex SeenWhileScrying = new Regex("^the number of cards looked at while scrying this way$", Options);
        private static readonly Regex OwnersOf = new Regex("^the difference between (?<one>[^,]+?) and (?<two>[^,]+)$", Options);
        private static readonly Regex LostByOpponents = new Regex("^the (?:total )?amount of life your opponents have lost this turn$", Options);

        private Amount ParseSeldomAmount(string text)
        {
            if ((ReadLast(NewSetAmounts, text) ?? ReadLast(MoreNewSetAmounts, text) ?? ParseStoryAmount(text) ?? ParseDeedAmount(text) ?? ParseStepAmount(text) ?? ParseLineAmount(text) ?? ParseOfferAmount(text) ?? ParseRestAmount(text) ?? ParseEndAmount(text) ?? ReadFrom(OwnAmounts, text) ?? ReadFrom(AbilityWordAmounts, text)) is Amount told) return told;
            var match = BasePowerOf.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value.Equals("its", StringComparison.OrdinalIgnoreCase) ? "it" : match.Groups["what"].Value);
                return cards == null ? null : new Amount(text, c => cards.Recall(c).Sum(o => c.Remember(o).Looks.BasePower));
            }
            if (EnergyPaidNow.IsMatch(text)) return EnergyPaid;
            if (EnergyYouHave.IsMatch(text)) return new Amount(text, c => c.Controller.GetCounters(CounterType.Energy));
            match = OpponentsWithSome.Match(text);
            if (match.Success)
            {
                var (n, isPoison) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["what"].Value.StartsWith("poison", StringComparison.OrdinalIgnoreCase));
                return n < 1 ? null : new Amount(text, c => PlayerSet.Opponents.Find(c).Count(o => (isPoison ? o.PoisonCounters : o.Hand.Count) >= n));
            }
            match = BuriedFrom.Match(text);
            if (match.Success)
            {
                var from = new[] { "one", "two" }.Where(g => match.Groups[g].Success).Select(g => match.Groups[g].Value.Equals("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Library).ToList();
                return new Amount(text, c => c.State.History.Count(e => e.Type == TriggerType.PutIntoGraveyard && e.PlayerId == c.ControllerId && e.CameFrom is ZoneType zone && from.Contains(zone)));
            }
            match = WalkerTypes.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new Amount(text, c => filter.FindIn(ZoneType.Battlefield, c).SelectMany(o => Subtypes.PlaneswalkerTypes.Where(o.Effective.HasType)).Distinct().Count());
            }
            match = GreatestSpellValue.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                return spells == null ? null : new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot != null && spells.Value.Filter.MatchesSnapshot(e.Snapshot, c)).Select(e => e.Snapshot.ManaValue).DefaultIfEmpty(0).Max());
            }
            if (SeenWhileScrying.IsMatch(text)) return Amount.FromTrigger;
            if (LostByOpponents.IsMatch(text)) return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId != c.ControllerId).Sum(e => e.Amount));
            match = OwnersOf.Match(text);
            if (match.Success)
            {
                var (one, two) = (ParseExpression(match.Groups["one"].Value), ParseExpression(match.Groups["two"].Value));
                return one == null || two == null ? null : new Amount(text, c => Math.Abs(one.Evaluate(c) - two.Evaluate(c)));
            }
            return null;
        }
    }
}

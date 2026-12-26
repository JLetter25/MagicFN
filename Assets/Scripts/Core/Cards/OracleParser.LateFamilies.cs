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
    // More parts of sentences: which cards something is about, what is true, how much it is, and rules that are always true,
    // such as abilities that can be used at any time and players who cannot be attacked.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] LateMeanings = new[]
        {
            ("^that player gains control of ~, untaps it, and puts (.+? counters?) on it$", "that player gains control of ~. Untap ~. Put $1 on ~"),
            ("^search your library for any card, (.+)$", "search your library for a card, $1"),
            ("^for as long as that card remains exiled, you may (play|cast) it$", "you may $1 that card for as long as it remains exiled"),
            ("^for as long as those cards remain exiled, you may (play|cast) them$", "you may $1 those cards for as long as they remain exiled"),
            ("^(.+? deals (?:[0-9]+|X) damage) to (target opponent|target player) and each creature they control$", "$1 to $2. ~ deals damage to each creature that player controls"),
            ("^put a (\\S+) counter on it if it's a creature and a (\\S+) counter on it if it's a planeswalker$", "if it's a creature, put a $1 counter on it. If it's a planeswalker, put a $2 counter on it"),
            ("^(create .+? tokens?), where X is the number of opponents who control (.+)$", "$1, where X is the number of opponents that control $2")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Which cards

        private static readonly Regex LateQualifier = new Regex(@"^(?<rest>.+?) (?:with (?:an )?(?<parity>even|odd) mana values?|(?<worn>(?:that's |that are )?attached to a creature)|(?<shares>that shares? a card type with the exiled card)|" +
            @"(?<fighting>(?:that's |that are )?blocking or blocked by an? (?<foes>[A-Z][a-z]+(?: or [A-Z][a-z]+)?))|(?<fresh>that was put there this turn)|that (?:isn't|aren't) an? (?<not>[A-Z][a-z]+(?:, [A-Z][a-z]+)+,? or [A-Z][a-z]+))$", Options);

        private static bool AddLateQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = LateQualifier.Match(text);
            if (!match.Success) return false;
            if (match.Groups["parity"].Success)
            {
                // Zero is even.
                var rest = match.Groups["parity"].Value.Equals("even", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                conditions.Add((card, _) => card.ManaValue % 2 == rest);
            }
            else if (match.Groups["worn"].Success) conditions.Add((card, c) => card.AttachedToId is int id && c.State.TryGetCard(id, out var host) && host.IsCreature);
            else if (match.Groups["shares"].Success)
            {
                conditions.Add((card, c) => FindExiledWith(c).Any(exiled => CardTypes.Any(t => exiled.Effective.HasType(t) && card.Effective.HasType(t))));
            }
            else if (match.Groups["fighting"].Success)
            {
                var types = Regex.Split(match.Groups["foes"].Value, " or ", Options).Select(ParseType).ToList();
                if (types.Contains(null)) return false;
                conditions.Add((card, c) => FindOpposing(c.State, card).Any(foe => types.Any(foe.Effective.HasType)));
            }
            else if (match.Groups["fresh"].Success) conditions.Add((card, c) => c.State.Moves.Any(m => m.Card.CardId == card.InstanceId && m.To == card.Zone && m.Card.ZoneChangeCount == card.ZoneChangeCount - 1));
            else
            {
                var types = Regex.Split(match.Groups["not"].Value, ",? or |, ", Options).Select(ParseType).ToList();
                if (types.Contains(null)) return false;
                conditions.Add((card, _) => !types.Any(card.Effective.HasType));
            }
            text = match.Groups["rest"].Value;
            return true;
        }

        /// <summary>What a creature blocks and what blocks it.</summary>
        private static IEnumerable<CardInstance> FindOpposing(GameState state, CardInstance card) => state.Combat == null ? Enumerable.Empty<CardInstance>()
            : state.Combat.Attackers.Where(a => a.CardId == card.InstanceId).SelectMany(a => a.BlockerIds)
                .Concat(state.Combat.Attackers.Where(a => a.BlockerIds.Contains(card.InstanceId)).Select(a => a.CardId)).Select(state.GetCard);

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex HasFewCards = new Regex(@"^there are fewer than (?<n>[a-z]+) cards in your graveyard$", Options);
        private static readonly Regex AheadOfStart = new Regex(@"^you have at least (?<n>\d+) life more than your starting life total$", Options);
        private static readonly Regex IsFighting = new Regex(@"^it's blocking or blocked by an? (?<foes>.+)$", Options);
        private static readonly Regex OtherReturned = new Regex(@"^another (?<what>[A-Za-z ]+?) was returned this way$", Options);
        private static readonly Regex NoneAttackedYou = new Regex(@"^none of those creatures attacked you$", Options);
        private static readonly Regex WasHurtBy = new Regex(@"^an opponent was dealt combat damage by an? (?<who>[a-z ]*creature) this turn$", Options);
        private static readonly Regex EitherIsTrue = new Regex(@" or (?=(?:you|there|it|~|an opponent|that) )", Options);

        private Condition ParseLateCondition(string text)
        {
            if (ParsePaid(text) is Condition paid) return paid;
            if (Regex.IsMatch(text, "^you(?:'ve)? played a land this turn$", Options)) return new Condition(text, c => c.Controller.LandsPlayedThisTurn > 0);
            var match = HasFewCards.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => c.Controller.Graveyard.Count < n);
            }
            match = AheadOfStart.Match(text);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                return new Condition(text, c => c.Controller.Life >= c.State.Rules.StartingLife + n);
            }
            match = IsFighting.Match(text);
            if (match.Success)
            {
                var types = Regex.Split(match.Groups["foes"].Value, " or (?:an? )?", Options).Select(ParseType).ToList();
                // "Equipped creature has first strike as long as it's ...": the creature, and not the Equipment.
                var cards = _scope.It ?? CardSet.Attached;
                return types.Contains(null) ? null : new Condition(text, c => cards.Find(c).Any(card => FindOpposing(c.State, card).Any(foe => types.Any(foe.Effective.HasType))));
            }
            match = OtherReturned.Match(text);
            if (match.Success)
            {
                var filter = ParseMoved(match.Groups["what"].Value);
                return filter == null ? null : new Condition(text, c => c.MovedCards.Any(m => m.From == ZoneType.Battlefield && m.To == ZoneType.Hand && m.Card.CardId != c.Source.InstanceId && filter.MatchesSnapshot(m.Card, c)));
            }
            if (NoneAttackedYou.IsMatch(text)) return new Condition(text, c => c.State.Combat?.Attackers.Any(a => a.Target.PlayerId == c.ControllerId) != true);
            match = WasHurtBy.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["who"].Value);
                return filter == null ? null : new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.DealsCombatDamage && e.PlayerId is int id && id != c.ControllerId && e.Snapshot != null && filter.MatchesSnapshot(e.Snapshot, c)));
            }
            // "There are twenty or more counters on it or you have twenty or more cards in hand"
            foreach (Match or in EitherIsTrue.Matches(text))
            {
                var before = _scope;
                _scope = before.Copy();
                var one = ParseCondition(text.Substring(0, or.Index));
                var two = one == null ? null : ParseCondition(text.Substring(or.Index + or.Length));
                if (two != null && _scope.Targets.Count == before.Targets.Count) return new Condition(text, c => one.IsMet(c) || two.IsMet(c));
                _scope = before;
            }
            return null;
        }

        // ---------------------------------------------------------------- Amounts

        private static readonly Regex GreatestInExile = new Regex(@"^the greatest mana value among cards in exile$", Options);
        private static readonly Regex OpponentsWho = new Regex(@"^(?<who>opponents|players) (?:who|that) control (?<what>an? .+)$", Options);
        private static readonly Regex CountPlus = new Regex(@"^the number of (?<one>.+?) plus the number of (?<two>.+)$", Options);
        private static readonly Regex OtherSpells = new Regex(@"^the total mana value of other spells you've cast this turn$", Options);

        private static readonly Regex CountersOnAll = new Regex(@"^(?:the number of )?(?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters (?:among|on) (?<what>[^,.]+? you control)$", Options);

        private Amount ParseLateAmount(string text)
        {
            var counters = CountersOnAll.Match(text);
            if (counters.Success)
            {
                var among = ParsePermanents(counters.Groups["what"].Value);
                var type = counters.Groups["type"].Success ? counters.Groups["type"].Value : null;
                return among == null ? null : new Amount(text, c => c.State.Battlefield.Where(o => among.Matches(o, c)).Sum(o => type == null ? o.Counters.Values.Sum() : o.GetCounters(type)));
            }
            if (GreatestInExile.IsMatch(text)) return new Amount(text, c => c.State.Cards.Where(o => o.Zone == ZoneType.Exile && !o.IsHidden).Select(o => o.ManaValue).DefaultIfEmpty(0).Max());
            if (OtherSpells.IsMatch(text)) return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Item != c.Item && e.Snapshot != null).Sum(e => e.Snapshot.ManaValue));
            var match = CountPlus.Match(text);
            if (match.Success)
            {
                var one = ParseCount(match.Groups["one"].Value);
                var two = one == null ? null : ParseCount(match.Groups["two"].Value);
                return two == null ? null : new Amount(text, c => one.Evaluate(c) + two.Evaluate(c));
            }
            match = OpponentsWho.Match(text);
            if (!match.Success) return null;
            var filter = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options));
            if (filter == null || filter.Side != Side.Any) return null;
            var isAnybody = match.Groups["who"].Value.Equals("players", StringComparison.OrdinalIgnoreCase);
            return new Amount(text, c => c.State.LivingPlayers.Count(p => (isAnybody || p.PlayerId != c.ControllerId) && p.Battlefield.Any(o => filter.Matches(o, c))));
        }

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] LateStaticRules =
        {
            new StaticRule(@"(?<turn>During your turn, )?(?:Y|y)ou may activate (?:(?<equip>equip abilities)|(?:the )?loyalty abilities of (?<cards>planeswalkers you control|~)|(?:his|her|its|their) loyalty abilities)(?: on any player's turn)? any time you could cast an instant", (p, m) =>
            {
                var rule = new RuleChange(RuleType.ActivatesAnyTime) { Player = Side.You, OnlyEquip = m.Groups["equip"].Success, OnlyLoyalty = !m.Groups["equip"].Success };
                if (rule.OnlyLoyalty) rule.Cards = m.Groups["cards"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? new CardFilter("planeswalkers you control", "Planeswalker") { Side = Side.You } : p.ParseRuleCards("~");
                return new[] { new StaticAbility(m.Value) { Rule = rule, Condition = m.Groups["turn"].Success ? new Condition("it's your turn", c => c.State.ActivePlayerId == c.ControllerId) : null } };
            }),
            new StaticRule(@"~ can't attack (?:(?<owner>its owner)(?<walkers> or planeswalkers its owner controls)?|(?<again>a player it has already attacked this turn))", (p, m) =>
            {
                var (isOwner, walkers) = (m.Groups["owner"].Success, m.Groups["walkers"].Success);
                return Only(m, new RuleChange(RuleType.AttackBan)
                {
                    Cards = p.ParseRuleCards("~"),
                    Forbids = (state, card, target, defenderId) => isOwner ? (walkers ? ActionRules.IsAttackOn(state, target, card.OwnerId) : target.PlayerId == card.OwnerId)
                        : target.PlayerId != null && state.History.Any(e => e.Type == TriggerType.Attacks && e.Card == card && e.DoneTo == defenderId && e.Snapshot?.ZoneChangeCount == card.ZoneChangeCount)
                });
            }),
            new StaticRule(@"~ can't be attacked", (p, m) => Only(m, new RuleChange(RuleType.AttackBan) { OtherCards = p.ParseRuleCards("~") })),
            new StaticRule(@"No more than one creature can attack ~ each combat", (p, m) => Only(m, new RuleChange(RuleType.AttackBan) { Number = 1, OtherCards = p.ParseRuleCards("~") })),
            new StaticRule(@"(?<who>~|equipped creature|enchanted creature) can't be sacrificed", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                return new[] { new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { Keywords = new[] { Keyword.CannotBeSacrificed } } } };
            }),
            new StaticRule(@"Your opponents can't block with (?<who>creatures .+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["who"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                filter.Side = Side.Opponent;
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = filter, Change = new Modification { Keywords = new[] { Keyword.CannotBlock } } } };
            }),
            new StaticRule(@"Each opponent can't cast (?<what>.*?spells) with mana value greater than the number of lands that player controls", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var (filter, before) = (spells.Value.Filter, spells.Value.Filter.Where);
                // Whoever casts it is the player who is asked about here.
                filter.Where = (card, c) => before?.Invoke(card, c) != false && card.ManaValue > c.Controller.Battlefield.Count(o => o.Effective.HasType("Land"));
                return Only(m, new RuleChange(RuleType.CannotCast) { Player = Side.Opponent, Cards = filter });
            }),
            new StaticRule(@"(?:Each|All) (?<what>[a-z ]+?) cards? in your graveyard (?:has|have) flashback\. The flashback cost is equal to (?:that card's|its|their) mana costs?", (p, m) =>
            {
                var rule = p.CreateGraveyardRule(m, null, Keyword.Flashback);
                return rule == null ? null : Only(m, rule);
            }),
            new StaticRule(@"(?<if>If you control a creature, )?damage that would reduce your life total to less than (?<n>\d+) reduces it to \k<n> instead", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    Rule = new RuleChange(RuleType.DamageLeavesLife) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value) },
                    Condition = m.Groups["if"].Success ? new Condition("you control a creature", c => c.Controller.Battlefield.Any(o => o.IsCreature)) : null
                }
            }),
            new StaticRule(@"Players can't untap more than one (?<what>(?:nonbasic |basic )?land|artifact|creature) during their untap steps", (p, m) =>
                Only(m, new RuleChange(RuleType.UntapLimit) { Cards = p.ParsePermanents(m.Groups["what"].Value), Number = 1 })),
            new StaticRule(@"If you would copy a spell one or more times, instead copy it that many times plus an additional time", (p, m) => Only(m, new RuleChange(RuleType.CopiesSpellsMore) { Player = Side.You })),
            new StaticRule(@"If an opponent would search a library, that player searches the top (?<n>[a-z]+) cards of that library instead", (p, m) =>
                Only(m, new RuleChange(RuleType.SearchesOnlyTop) { Player = Side.Opponent, Number = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) })),
            new StaticRule(@"(?<who>.+?) (?:have|has) base power and toughness each equal to (?<what>.+)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                var amount = subject == TriggerSubject.Anything ? null : p.ParseExpression(m.Groups["what"].Value);
                return amount == null ? null : new[] { new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { SetPower = amount, SetToughness = amount } } };
            }),
            new StaticRule(@"~ is every nonbasic land type", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { AddTypes = Subtypes.NonbasicLandTypes } }
            }),
            new StaticRule(@"Permanent cards in graveyards can't enter(?: the battlefield)?", (p, m) => Only(m, new RuleChange(RuleType.CannotEnterFromGraveyardOrLibrary) { Cards = new CardFilter("cards in graveyards") { Where = (card, _) => card.Zone == ZoneType.Graveyard } }))
        };
    }
}

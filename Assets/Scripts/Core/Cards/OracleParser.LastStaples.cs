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
    // What the last of the often played cards say: costs of two parts or with a value of X, cards that are revealed as a cost,
    // loyalty abilities that planeswalkers get, and what happens to a permanent because of how it was played.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] LastRewords = new[]
        {
            // Where else would a discarded card be?
            (@"^(Whenever (?:an opponent|a player|you) discards? a card, )exile (?:it|that card) from (?:their|your|that player's) graveyard\b", "$1exile that card")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Costs

        private static readonly Regex OfValueX = new Regex("^(?<verb>discard|sacrifice) (?<what>an? [a-z ]+?) with mana value X(?<other> other than ~)?$", Options);
        private static readonly Regex RevealsCard = new Regex($"^reveal (?<count>{Number}) (?<what>[^.,]+? cards?) from your hand$", Options);
        private static readonly Regex OfDifferentNames = new Regex("^(?<what>sacrifice [a-z]+ [^.,]+?) with different names$", Options);
        private static readonly Regex TwoSacrifices = new Regex("^sacrifice (?<one>an? [a-z ]+?) and (?<two>an? [a-z ]+)$", Options);

        private static readonly Regex UsesGiver = new Regex("^(?<how>unattach|exile) the permanent named (?<name>.+)$", Options);

        /// <summary>Null when it is no cost of these kinds, and otherwise whether it was understood.</summary>
        private bool? AddLastCost(Cost cost, string part)
        {
            if (part.Equals("unattach ~", StringComparison.OrdinalIgnoreCase)) return cost.UnattachesSource = true;
            if (UsesGiver.Match(part) is var giver && giver.Success)
            {
                (cost.UsesGiver, cost.GiverKind) = (giver.Groups["name"].Value, giver.Groups["how"].Value.StartsWith("u", StringComparison.OrdinalIgnoreCase) ? CostKind.Unattach : CostKind.ExilePermanent);
                // "It" is the Equipment then, and not the creature that has the ability.
                if (cost.GiverKind == CostKind.Unattach) _scope.It = ParseGiver(cost.UsesGiver);
                return true;
            }
            var match = OfValueX.Match(part);
            if (match.Success && (!match.Groups["other"].Success || _isSeldom))
            {
                if (!AddCost(cost, $"{match.Groups["verb"].Value} {match.Groups["what"].Value}")) return false;
                if (match.Groups["other"].Success) (cost.Sacrifice ?? cost.Discard).ExcludesSource = true;
                return cost.IsOfValueX = true;
            }
            match = OfDifferentNames.Match(part);
            if (match.Success) return AddCost(cost, match.Groups["what"].Value) && cost.Sacrifice != null && (cost.HasDifferentNames = true);
            match = RevealsCard.Match(part);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                cost.RevealCount = ParseWord(match.Groups["count"].Value.ToLowerInvariant());
                if (noun == null || !noun.IsCard || noun.HasZone || cost.RevealCount < 1 || cost.Reveal != null) return false;
                cost.Reveal = noun.Filter;
                return true;
            }
            match = TwoSacrifices.Match(part);
            if (!match.Success || cost.Sacrifice != null) return null;
            cost.Also = new Cost();
            return AddCost(cost, "sacrifice " + match.Groups["one"].Value) && AddCost(cost.Also, "sacrifice " + match.Groups["two"].Value);
        }

        /// <summary>What was revealed to pay for this. It is still in the hand, so its numbers are those of the card.</summary>
        private static CardSet RevealedCard => new CardSet("the revealed card", c => c.Paid.Where(p => p.Kind == CostKind.Reveal).Select(p => c.State.GetCard(p.Card.CardId)));

        private static readonly Regex OfRevealed = new Regex("^the revealed card's (?<stat>power|toughness|mana value)$", Options);

        private Amount ParseLastAmount(string text)
        {
            var match = OfRevealed.Match(text);
            if (match.Success && _behavior.AdditionalCost?.Reveal != null)
            {
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                return stat == "power" ? Amount.PowerOf(RevealedCard) : stat == "toughness" ? Amount.ToughnessOf(RevealedCard) : Amount.ManaValueOf(RevealedCard);
            }
            return null;
        }

        private static readonly Regex AtMostRevealed = new Regex("^its (?<stat>power|mana value) is less than or equal to (?<than>[^,]+)$", Options);

        private Condition ParseLastCondition(string text)
        {
            var match = AtMostRevealed.Match(text);
            if (match.Success)
            {
                var one = ParseExpression("its " + match.Groups["stat"].Value);
                var than = one == null ? null : ParseExpression(match.Groups["than"].Value);
                return than == null ? null : new Condition(text, c => one.Evaluate(c) <= than.Evaluate(c));
            }
            return null;
        }

        // ---------------------------------------------------------------- Lines

        private static readonly Regex FoodChain = new Regex(@"^(?<cost>Exile a creature you control): Add X mana of any one color, where X is 1 plus the exiled creature's mana value\. Spend this mana only (?<limit>[^.]+)\.$", Options);
        private static readonly Regex FromGraveyardBy = new Regex("^You may cast ~ from your graveyard by removing (?<cost>[^.]+) in addition to paying its other costs\\.$", Options);

        private static readonly Regex IsElsewhere = new Regex(@"^As long as ~ isn't on the battlefield, it's an? (?<power>\d+)/(?<toughness>\d+) (?<type>[A-Z][a-z]+) creature in addition to its other types\.$", Options);

        private static readonly Regex LikeTheTopCard = new Regex(@"^As long as the top card of your library is an? (?<what>[a-z]+ card), ~ has all activated abilities of that card\.$", Options);

        private static readonly Regex ForAnOpponent = new Regex("^~ enters under the control of an opponent of your choice\\.$", Options);

        private bool TryLastLine(string line)
        {
            if (ForAnOpponent.IsMatch(line)) return (_behavior.Enters = _behavior.Enters ?? new EntersRule()).IsForOpponent = true;
            var top = LikeTheTopCard.Match(line);
            if (top.Success)
            {
                var noun = ParseNoun(top.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return false;
                _behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => c.Controller.Library.Take(1).Where(card => noun.Filter.Matches(card, c)) } });
                return true;
            }
            var elsewhere = IsElsewhere.Match(line);
            if (elsewhere.Success)
            {
                var type = ParseType(elsewhere.Groups["type"].Value);
                if (type == null) return false;
                _behavior.ElsewhereIs = new Modification { AddTypes = new[] { "Creature", type }, SetPower = int.Parse(elsewhere.Groups["power"].Value), SetToughness = int.Parse(elsewhere.Groups["toughness"].Value) };
                return true;
            }
            var match = FoodChain.Match(line);
            if (match.Success)
            {
                // How much it makes is only known once something is exiled, so it is no option of the automatic payment. It does not use the stack. (605.3b)
                var cost = ParseCost(match.Groups["cost"].Value);
                var restriction = ParseRestriction(match.Groups["limit"].Value);
                if (cost == null || restriction == null) return false;
                var count = new Amount("1 plus its mana value", c => 1 + c.Paid.Where(p => p.Kind == CostKind.ExilePermanent).Sum(p => p.Card.ManaValue));
                _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(line, new AddMana(count) { IsOneColor = true, Restriction = restriction })) { IsSpecialAction = true });
                return true;
            }
            match = FromGraveyardBy.Match(line);
            if (match.Success)
            {
                var cost = ParseCost("Remove " + match.Groups["cost"].Value);
                if (cost == null) return false;
                _behavior.CastingOptions.Add(new CastingOption("From the graveyard") { IsFromGraveyard = true, StaysAfterwards = true, Extra = cost });
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] LastStaticRules =
        {
            new StaticRule(@"Creatures can't attack you(?<walkers> or planeswalkers you control)? unless their controller pays (?<symbol>\{[^}]*[A-Z][^}]*\}) for each of those creatures", (p, m) =>
                m.Groups["symbol"].Value == "{X}" ? null : Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, ManaSymbol = m.Groups["symbol"].Value, OnlyToPlayers = !m.Groups["walkers"].Success })),
            new StaticRule(@"Creatures can't block unless their controller pays \{(?<n>\d+)\} for each of those creatures", (p, m) => Only(m, new RuleChange(RuleType.BlockTax) { Number = int.Parse(m.Groups["n"].Value) })),
            new StaticRule(@"~ can attack players who attacked you during their last turn as though it didn't have defender", (p, m) =>
            {
                var rule = new RuleChange(RuleType.AttacksDespiteDefender) { Player = Side.Any, Cards = new CardFilter("this") { Where = (card, c) => card == c.Source } };
                rule.OnlyPlayersWho = (state, id) => state.GetPlayer(id).AttackedInLastTurn.Contains(state.ActivePlayerId);
                return Only(m, rule);
            }),
            new StaticRule(@"All cards that aren't on the battlefield, spells, and permanents are colorless", (p, m) => new[]
            {
                Rules(m, new RuleChange(RuleType.EverythingIsColorless)),
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = new CardFilter("permanents"), Change = new Modification { SetColors = Array.Empty<ManaType>() } }
            }),
            new StaticRule(@"Once during each of your turns, you may cast a spell from your hand or the top of your library without paying its mana cost", (p, m) => Once(m, Condition.YourTurn,
                new[] { ZoneType.Hand, ZoneType.Library }.Select(zone => new RuleChange(RuleType.PlayFromZone) { Zone = zone, ForSpells = true, IsFree = true }).ToArray())),
            new StaticRule(@"Once each turn, you may pay \{0\} rather than pay the mana cost for a spell you cast from exile", (p, m) => Once(m, null,
                new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Exile, OfAnyOwner = true, ForSpells = true, IsFree = true, OnlyIfCastable = true })),
            new StaticRule(@"Once during each of your turns, you may play a land from your graveyard or cast an? (?<what>[^.]+? spell(?: with [^.]+?)?) from your graveyard", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Once(m, Condition.YourTurn, new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Graveyard, ForLands = true },
                    new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Graveyard, ForSpells = true, Cards = spells.Value.Filter });
            }),
            new StaticRule(@"(?<rule>(?:Once during each of your turns, you|You) may [^""]+?)\. If you (?:cast an? [a-z ]*spell this way|do), it gains (?<what>[^."" ]+|"".+"")(?<now> until end of turn)?", (p, m) =>
            {
                var rules = p.ParseStaticRules(m.Groups["rule"].Value);
                var change = new Modification();
                if (m.Groups["what"].Value[0] == '"') change.Abilities = ParseQuoted(m.Groups["what"].Value.Trim('"'));
                else change.Keywords = ParseKeywords(m.Groups["what"].Value) ?? Array.Empty<string>();
                if (rules == null || (change.Abilities == null && change.Keywords.Count == 0) || rules.Any(r => r.Rule?.Type != RuleType.PlayFromZone)) return null;
                foreach (var rule in rules) rule.Rule.Gift = new ManaGift { Change = change, IsOnlyThisTurn = m.Groups["now"].Success };
                return rules;
            }),
            new StaticRule(@"You may play cards you don't own with (?<type>[a-z]+) counters on them from exile, and mana of any type can be spent to cast those spells", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return Once(m, null, false, new RuleChange(RuleType.PlayFromZone)
                {
                    Zone = ZoneType.Exile, OfAnyOwner = true, ForLands = true, ForSpells = true, Spends = ManaUse.AnyType,
                    Cards = new CardFilter($"cards you don't own with {type} counters") { Where = (card, c) => card.OwnerId != c.ControllerId && card.GetCounters(type) > 0 }
                });
            }),
            new StaticRule(@"(?<start>The first [^.]+? you cast each turn costs) (?<cost>\{[WUBRG]\})(?: \(or \{1\}\))? (?<end>less to cast for each .+)", (p, m) =>
            {
                var rules = p.ParseStaticRules($"{m.Groups["start"].Value} {{1}} {m.Groups["end"].Value}");
                if (rules == null || rules.Count != 1 || !(rules[0].CostChange is CostChange change)) return null;
                return new[] { new StaticAbility(m.Value) { CostChange = new CostChange(change.Spells, change.Caster, ManaCost.Parse(m.Groups["cost"].Value)) { Times = change.Times, Applies = change.Applies } } };
            })
        };

        /// <summary>Rules about playing cards that share one limit: "once during each of your turns".</summary>
        private static List<StaticAbility> Once(Match match, Condition condition, params RuleChange[] rules) => Once(match, condition, true, rules);

        private static List<StaticAbility> Once(Match match, Condition condition, bool isOnce, params RuleChange[] rules)
        {
            var limit = new object();
            foreach (var rule in rules) (rule.Player, rule.IsOncePerTurn, rule.SharedLimit) = (Side.You, isOnce, isOnce ? limit : null);
            return rules.Select(r => new StaticAbility(match.Value) { Rule = r, Condition = condition }).ToList();
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex LoyaltyAgain = new Regex("^for each planeswalker you control, you may activate one of its loyalty abilities once this turn as though none of its loyalty abilities have been activated this turn$", Options);

        private static readonly Regex UnlessEnergy = new Regex(@"^(?<rest>(?:(?!, then ).)+) unless you pay an amount of \{E\} equal to (?<what>.+)$", Options);

        private Effect ParseLastSentence(string text)
        {
            var match = UnlessEnergy.Match(text);
            if (match.Success)
            {
                var rest = ParseClause(match.Groups["rest"].Value);
                var much = rest == null ? null : ParseExpression(match.Groups["what"].Value);
                return much == null ? null : new UnlessPays(PlayerSet.You, c => Math.Max(0, much.Evaluate(c)) is var n && n > 0 ? new Cost { Energy = n } : Cost.OfMana("{0}"), rest);
            }
            // It changes the rules for the turn, so it is also about planeswalkers that come later.
            if (LoyaltyAgain.IsMatch(text)) return new ChangeRules(new[] { new StaticAbility(text) { Rule = new RuleChange(RuleType.LoyaltyOnceMore) { Player = Side.You, Cards = new CardFilter("planeswalkers", "Planeswalker") } } }, Duration.EndOfTurn);
            return null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static Condition HasExchanged => new Condition("they were exchanged", c => c.Selected.Count == 2);

        private static readonly Rule[] LastPassages =
        {
            new Rule(@"(?<exchange>Exchange control of [^.]+)\. If you do, (?<then>.+)", (p, m) =>
            {
                var exchange = p.ParseExchange(m.Groups["exchange"].Value);
                var then = exchange == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(exchange, new Conditional(HasExchanged, then));
            }),
            new Rule(@"(?<exchange>Exchange control of [^.]+)\. If you don't(?: or can't make an exchange)?, (?<then>[^.]+)\.(?<still> This ability still resolves if its target becomes illegal\.)?", (p, m) =>
            {
                var exchange = p.ParseExchange(m.Groups["exchange"].Value);
                var then = exchange == null ? null : p.ParseSentence(m.Groups["then"].Value);
                if (then == null) return null;
                foreach (var target in p._scope.Targets) target.MayBecomeIllegal = m.Groups["still"].Success;
                return new Sequence(exchange, new Conditional(HasExchanged, new Nothing(), then));
            }),
            new Rule(@"Choose a counter on (?<cards>target [^.]+)\. Put an additional counter of that kind on that (?:permanent|creature)\.", (p, m) => p.On(m, cards => new Script(c => LastScripts.AddOneOfAKind(c, cards)))),
            new Rule(@"(?<who>its controller|they) exiles? the top card of (?<whose>that [a-z]+)'s library face down(?<seen> after looking at them)?\. They may play that card for as long as it remains exiled\. Mana of any type can be spent to cast a spell this way\.", (p, m) =>
            {
                var (who, whose) = (p.ParsePlayers(m.Groups["who"].Value), p.ParsePlayers("that player"));
                return who == null || whose == null ? null : new Sequence(new ExileTop(whose, 1) { IsHidden = true, KnownTo = m.Groups["seen"].Success ? who : null }, new AllowPlaying(CardSet.Selected, Duration.Permanent) { Who = who, Spends = ManaUse.AnyType });
            }),
            new Rule(@"Search your library for (?<what>an? [^.]+?) and cast that card without paying its mana cost\. Then shuffle\.", (p, m) =>
            {
                var noun = p.ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                return noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit ? null : new Script(c => LastScripts.SearchAndCast(c, noun.Filter));
            })
        };
    }
}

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
    // Odd and even numbers, exchanges with a condition, coins of other players, searches in which an opponent decides, additional
    // upkeep steps, and rules for whoever has attacked or cast a spell this turn.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] PlainFamilyRewords = new[]
        {
            (@"\b(?:It's|That land is) an? (Plains|Island|Swamp|Mountain|Forest) in addition to its other types for as long as it has an? ([a-z]+) counter on it\.", "It becomes a $1 in addition to its other types for as long as it has a $2 counter on it."),
            (@"^(~) has (hexproof|indestructible|shroud) unless it's attacking or blocking\.$", "$1 has $2 as long as it's neither attacking nor blocking."),
            (@"\breturn (two|three) ([a-z ]*?)cards at random from your graveyard to (your hand|the battlefield)\.", "return a $2card at random from your graveyard to $3. Return a $2card at random from your graveyard to $3.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Odd and even

        private static readonly Regex OddOrEven = new Regex("^(?<noun>.+?) with (?:an )?(?<which>odd|even) (?<stat>mana value|power|toughness)$", Options);

        /// <summary>"Creature card with an even mana value". Zero is even.</summary>
        private static bool AddPlainQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = OddOrEven.Match(text);
            if (!match.Success) return false;
            var rest = match.Groups["which"].Value.Equals("odd", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            var stat = match.Groups["stat"].Value.ToLowerInvariant();
            conditions.Add((card, _) => Math.Abs(stat == "power" ? card.Power : stat == "toughness" ? card.Toughness : card.ManaValue) % 2 == rest);
            text = match.Groups["noun"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex CountersOddOrEven = new Regex("^(?<cards>~|it) has an (?<which>odd|even) number of (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters on it$", Options);
        private static readonly Regex ControlsNeither = new Regex("^you control neither (?:creature|permanent|artifact|of them)$", Options);

        private Condition ParsePlainFamilyCondition(string text)
        {
            var match = CountersOddOrEven.Match(text);
            if (match.Success)
            {
                var cards = match.Groups["cards"].Value == "~" ? _scope.This : _scope.It;
                if (cards == null) return null;
                var type = match.Groups["type"].Success ? match.Groups["type"].Value : null;
                var rest = match.Groups["which"].Value.Equals("odd", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                return new Condition(text, c => cards.Recall(c).Take(1).Select(o => c.Remember(o).Counters).Any(o => (type == null ? o.Values.Sum() : o.TryGetValue(type, out var n) ? n : 0) % 2 == rest));
            }
            if (ControlsNeither.IsMatch(text) && _scope.Exchanged is CardSet both) return new Condition(text, c => both.Find(c).All(o => o.ControllerId != c.ControllerId));
            if (text.Equals("it's neither attacking nor blocking", StringComparison.OrdinalIgnoreCase))
            {
                return new Condition(text, c => c.State.Combat == null || (c.State.Combat.Attackers.All(a => a.CardId != c.Source.InstanceId) && !c.State.Combat.FindBlockedBy(c.Source.InstanceId).Any()));
            }
            return null;
        }

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] PlainFamilyPassages =
        {
            new Rule(@"Choose odd or even\. (?<then>.+)", (p, m) =>
            {
                var text = m.Groups["then"].Value;
                if (!Regex.IsMatch(text, " (?:of the chosen quality|of that quality)", Options)) return null;
                var start = p._scope.Copy();
                // Each of the two is read with its own word in place of "the chosen quality".
                Effect Read(string which) => p.ParseEffect(Regex.Replace(text, "with (mana value|power|toughness) of (?:the chosen|that) quality", $"with an {which} $1", Options));
                var odd = Read("odd");
                var after = p._scope;
                p._scope = start;
                var even = odd == null ? null : Read("even");
                p._scope = after;
                return even == null || p._scope.Targets.Count > 0 ? null : new ModalChoice(PlayerSet.You, ("Odd", odd), ("Even", even));
            }),
            new Rule($@"(?<who>that player|you) flips? a coin\. (?:If (?:they|that player) win the flip, (?<win>{Whole}){End} ?)?(?:If (?:they|that player) loses? the flip, (?<lose>{Whole}){End})?(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                if (who == null || !(m.Groups["win"].Success || m.Groups["lose"].Success)) return null;
                var (it, that) = (p._scope.It, p._scope.That);
                Effect Read(string group)
                {
                    (p._scope.It, p._scope.That) = (it, that);
                    return m.Groups[group].Success ? p.ParseEffect(m.Groups[group].Value + ".") : null;
                }
                var (won, lost) = (Read("win"), Read("lose"));
                if ((m.Groups["win"].Success && won == null) || (m.Groups["lose"].Success && lost == null)) return null;
                return p.Then(m, new FlipCoin(won, lost) { Who = who });
            }),
            new Rule(@"Search your library for up to (?<n>[a-z]+) (?<what>[a-z ]*?)cards (?:with|that have) different names and reveal them\. (?<who>An opponent|Target opponent) chooses (?<k>one|two) of those cards\. Put the chosen cards? into your graveyard and the (?:rest|others?) (?<to>into your hand|onto the battlefield)(?<tapped> tapped)?(?:, then shuffle\.|\. Then shuffle\.)", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + "card");
                var (n, k) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), ParseWord(m.Groups["k"].Value.ToLowerInvariant()));
                if (filter == null || n < 1) return null;
                var isTarget = m.Groups["who"].Value.StartsWith("t", StringComparison.OrdinalIgnoreCase);
                var who = isTarget ? p.AddPlayerTarget(TargetSpec.Opponent) : null;
                var (toHand, isTapped) = (m.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), m.Groups["tapped"].Success);
                return new Script(c => SingleCards.SearchAndOpponentChooses(c, m.Groups["what"].Value + "cards with different names", o => filter.Matches(o, c), n, k, who, toHand, isTapped));
            }),
            new Rule(@"You may cast (?<what>target [^.]*?cards?(?: with [^.]*?)? from (?:your|that player's|a|an opponent's) graveyard), and mana of any type can be spent to cast that spell\.(?<exile> If that (?:spell|card) would be put into (?:your|a) graveyard(?: this turn)?, exile it instead\.)?(?<rest>.*)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["what"].Value);
                return cards == null ? null : p.Then(m, new CastNow(cards) { IsFree = false, Spends = ManaUse.AnyType, ExilesAfterwards = m.Groups["exile"].Success });
            })
        };

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex ExchangeOf = new Regex("^exchange control of (?<both>two target [^,]+?) (?:(?<players>controlled by different players)|that share a (?<type>permanent|card) type)$", Options);
        private static readonly Regex MoreUpkeeps = new Regex("^(?:you get|that player gets) (?<n>an|that many) additional upkeep steps? after this (?<what>phase|step)$", Options);
        private static readonly Regex FlipsOnly = new Regex("^flip a coin until you lose a flip$", Options);

        private Effect ParsePlainFamilySentence(string text)
        {
            var match = ExchangeOf.Match(text);
            if (match.Success)
            {
                var start = _scope.Targets.Count;
                if (!(ParseCards(match.Groups["both"].Value) is CardSet both)) return null;
                foreach (var target in _scope.Targets.Skip(start))
                {
                    if (match.Groups["players"].Success) target.HasOwnController = true;
                    else target.SharesCardType = true;
                }
                _scope.Exchanged = both;
                return new ExchangeControl(both, null);
            }
            match = MoreUpkeeps.Match(text);
            if (match.Success)
            {
                var count = match.Groups["n"].Value.Equals("an", StringComparison.OrdinalIgnoreCase) ? 1 : ParseNumber("that many");
                var isStep = match.Groups["what"].Value.Equals("step", StringComparison.OrdinalIgnoreCase);
                return count == null ? null : new Act(c => c.Game.AddUpkeepSteps(count.Evaluate(c), isStep));
            }
            return FlipsOnly.IsMatch(text) ? new FlipCoins(null, null, null) : null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] PlainFamilyStaticRules =
        {
            new StaticRule("if you would flip a coin, instead flip two coins and ignore one", (p, m) => Only(m, new RuleChange(RuleType.FlipsTwoCoins) { Player = Side.You })),
            new StaticRule("each opponent who attacked with a creature this turn can't cast spells", (p, m) => Only(m, new RuleChange(RuleType.CannotCast)
            {
                Player = Side.Opponent, Cards = new CardFilter("spells"), OnlyPlayersWho = (state, player) => state.History.Any(e => e.Type == TriggerType.Attacks && e.Card == null && e.PlayerId == player)
            })),
            new StaticRule("each opponent who cast a spell this turn can't attack with creatures", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Matching, Change = new Modification { Keywords = new[] { Keyword.CannotAttack } },
                    Cards = new CardFilter("creatures", "Creature")
                    {
                        Side = Side.Opponent, Where = (card, c) => c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == card.ControllerId)
                    }
                }
            }),
            new StaticRule(@"(?:each )?(?<what>.+?) enters? with an additional (?<type>[+-]1/[+-]1|[a-z]+) counter on (?:it|them) for each mana from a Treasure spent to cast (?:it|them)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = filter, CounterType = m.Groups["type"].Value, AmountFor = card => card.TreasureMana }
                    }
                };
            })
        };
    }
}

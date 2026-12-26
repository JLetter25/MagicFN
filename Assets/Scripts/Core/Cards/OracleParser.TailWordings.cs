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
    // More parts of sentences that kept otherwise known cards from working: a color that is chosen first, a die that a new
    // ability asks about, digging up to a total mana value, and spells that are cast right away from a graveyard.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] TailWordingMeanings = new[]
        {
            // "They" is about tokens or cards here, even when a player was mentioned before.
            ("^they (gain|get|have) (.+)$", "those creatures $1 $2"),
            ("^double its (power|toughness|power and toughness) until end of turn$", "double the $1 of it until end of turn"),
            // A land cannot be cast anyway.
            ("^if (?:it's|that card is) a nonland card, (you may cast .+)$", "$1"),
            ("^that player exiles the top card of their library$", "that player exiles the top one cards of their library")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Events

        private static readonly Regex UpkeepOfAttached = new Regex(@"^the beginning of the upkeep of enchanted (?<what>creature|land|artifact|permanent)'s controller$", Options);
        private static readonly Regex FightsOrTargeted = new Regex(@"^(?<who>.+?) attacks, blocks, or becomes the target of (?<what>a spell(?: or ability)?)$", Options);

        private List<TriggerCondition> ParseTailEvent(string text)
        {
            if (UpkeepOfAttached.IsMatch(text))
            {
                _scope.Mention(CardSet.Attached);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.BeginningOfUpkeep)
                {
                    Fits = (e, c) => c.Source.AttachedToId is int id && c.State.TryGetCard(id, out var card) && card.ControllerId == e.PlayerId
                });
            }
            var match = FightsOrTargeted.Match(text);
            if (!match.Success) return null;
            var (who, both) = (match.Groups["who"].Value, ParseBoth($"{match.Groups["who"].Value} attacks or blocks", $"{match.Groups["who"].Value} becomes the target of {match.Groups["what"].Value}"));
            if (who == "~" && both != null) _scope.Mention(CardSet.Source);
            return both;
        }

        // ---------------------------------------------------------------- Amounts, conditions and qualifiers

        private static readonly Regex LifeLostThisTurn = new Regex(@"^1 life your opponents have lost this turn$", Options);
        private static readonly Regex SacrificedStat = new Regex(@"^the sacrificed (?:creature|permanent)'s (?<stat>power|toughness|mana value) was (?<n>\d+) or (?<how>greater|less)$", Options);
        private static readonly Regex TailWording = new Regex(@"^(?<rest>.+?) (?:(?<attacks>(?:that's |that are )?attacking one of your opponents)|(?<hurt>that dealt combat damage to you this turn)|(?<taps>that has an activated ability with \{T\} in its cost)|" +
            @"(?<legend>that shares a color with a legendary creature you control))$", Options);

        private static bool AddTailWordingQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = TailWording.Match(text);
            if (!match.Success) return false;
            if (match.Groups["attacks"].Success)
            {
                conditions.Add((card, c) => c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == card.InstanceId)?.Target.PlayerId is int id && id != c.ControllerId);
            }
            else if (match.Groups["hurt"].Success)
            {
                conditions.Add((card, c) => c.State.History.Any(e => e.Type == TriggerType.DealsCombatDamage && e.PlayerId == c.ControllerId && e.Card == card));
            }
            else if (match.Groups["legend"].Success)
            {
                conditions.Add((card, c) => c.Controller.Battlefield.Any(o => o.Effective.HasType("Legendary") && o.IsCreature && o.Effective.Colors.Any(m => m != ManaType.C && card.Effective.Colors.Contains(m))));
            }
            else conditions.Add((card, _) => card.Effective.Activated.Any(a => a.Cost.TapsSource) || card.Effective.ManaOptions.Any(o => o.TapsSource));
            text = match.Groups["rest"].Value;
            return true;
        }

        private Condition ParseTailWordingCondition(string text)
        {
            var match = SacrificedStat.Match(text);
            if (!match.Success || _scope.Sacrificed == null) return null;
            var cards = _scope.Sacrificed;
            var amount = match.Groups["stat"].Value.ToLowerInvariant() is var stat && stat == "power" ? Amount.PowerOf(cards) : stat == "toughness" ? Amount.ToughnessOf(cards) : Amount.ManaValueOf(cards);
            var (n, isMinimum) = (int.Parse(match.Groups["n"].Value), match.Groups["how"].Value.Equals("greater", StringComparison.OrdinalIgnoreCase));
            return new Condition(text, c => cards.Recall(c).Any() && (isMinimum ? amount.Evaluate(c) >= n : amount.Evaluate(c) <= n));
        }

        // ---------------------------------------------------------------- Clauses

        private static readonly Regex TwiceX = new Regex(@"^(?<cards>.+?) gets? twice (?<size>[+-]X/[+-]X) until end of turn$", Options);
        private static readonly Regex TheyGrow = new Regex(@"^(?<who>target player|target opponent|that player) puts (?<n>an?|two|three|X) (?<type>[+-]1/[+-]1) counters? on each creature they control$", Options);
        private static readonly Regex BelowTheTop = new Regex(@"^put (?<cards>it|~|that card|target [^,.]+?) into its owner's library (?<place>second|third|fourth|fifth) from the top$", Options);
        private static readonly Regex CopiesAgain = new Regex(@"^copy (?<what>target (?:activated or triggered ability|triggered ability|activated ability|(?:instant or sorcery |instant |sorcery |permanent |creature )?spell)(?: you control)?) (?<n>twice|(?:X|two|three|four) times)$", Options);
        private static readonly Regex MoreBeginning = new Regex(@"^there is an additional beginning phase after this phase$", Options);

        private static readonly Regex LifeBecomes = new Regex(@"^(?<who>your|that player's|target player's|target opponent's|each player's|each opponent's) life total becomes (?<n>.+)$", Options);

        private Effect ParseTailWording(string text)
        {
            if (text.Equals("you recruit", StringComparison.OrdinalIgnoreCase)) return new Script(TailScripts.Recruit);
            var match = LifeBecomes.Match(text);
            if (match.Success)
            {
                // The number belongs to the player who uses it, so it is worked out only once.
                var who = ParsePlayers(match.Groups["who"].Value.Equals("your", StringComparison.OrdinalIgnoreCase) ? "you" : match.Groups["who"].Value.Replace("'s", ""));
                var life = Regex.IsMatch(match.Groups["n"].Value, @"^\d+$") ? int.Parse(match.Groups["n"].Value) : ParseExpression(match.Groups["n"].Value);
                return who == null || life == null ? null : new Act(c => TailScripts.SetLife(c, who, life.Evaluate(c)));
            }
            match = TwiceX.Match(text);
            if (match.Success)
            {
                var before = _scope.X;
                _scope.X = (before ?? Amount.X).Times(2);
                var effect = ParseClause($"{match.Groups["cards"].Value} gets {match.Groups["size"].Value} until end of turn");
                _scope.X = before;
                _scope.UsesX = true;
                return effect;
            }
            match = TheyGrow.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? _scope.ThatPlayer
                    : AddPlayerTarget(match.Groups["who"].Value.EndsWith("opponent", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Opponent : TargetSpec.Player);
                var count = ParseNumber(match.Groups["n"].Value);
                if (who == null || count == null) return null;
                return new AddCounters(CardSet.All(new CardFilter("creatures they control", "Creature") { Where = (card, c) => who.Find(c).Any(p => p.PlayerId == card.ControllerId) }), match.Groups["type"].Value, count);
            }
            match = BelowTheTop.Match(text);
            if (match.Success)
            {
                var place = Array.IndexOf(new[] { "", "", "second", "third", "fourth", "fifth" }, match.Groups["place"].Value.ToLowerInvariant());
                return On(match, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) TailScripts.PutBelowTheTop(c, card, place);
                }));
            }
            match = CopiesAgain.Match(text);
            if (match.Success)
            {
                var index = AddStackTarget(match.Groups["what"].Value);
                if (index < 0) return null;
                var n = match.Groups["n"].Value.ToLowerInvariant();
                var times = n == "twice" ? 2 : ParseNumber(n.Replace(" times", "").Replace("x", "X"));
                return times == null ? null : _scope.Copied = new CopyOnStack(c => StackTargets.Find(c, index), times);
            }
            match = MoreBeginning.Match(text);
            // The upkeep and draw steps follow by themselves.
            return match.Success ? new AddPhases("", TurnStep.Untap) : null;
        }

        /// <summary>Whether everybody has a number of their own, as in "mills cards equal to the number of cards in their hand".</summary>
        private static bool HasOwnNumber(string does) => Regex.IsMatch(does, @"\b(?:they (?:control|lost)|in their (?:hand|graveyard)|that player)\b", Options) && Regex.IsMatch(does, "equal to|for each|where X", Options);

        private Effect ParseWithOwnNumber(PlayerSet who, string text)
        {
            _scope.ThatPlayer = _scope.Subject = PlayerSet.Deciding;
            var each = Regex.Match(text, "^(?<do>.+?) for each (?<what>.+)$", Options);
            if (each.Success && (_scope.Factor = ParseCount(each.Groups["what"].Value)) == null) return null;
            var does = each.Success ? each.Groups["do"].Value : text;
            var effect = ParsePredicate(PlayerSet.Deciding, ToBaseVerb(does) ?? does);
            var isUsed = _scope.UsesFactor;
            (_scope.Factor, _scope.UsesFactor) = (null, false);
            return effect == null || (each.Success && !isUsed) ? null : new ForEachPlayer(who, effect);
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] TailWordingPassages =
        {
            // A new ability, which chooses its targets when the result is known.
            new Rule(@"Roll a d(?<n>\d+)\. When you do, (?<then>.+?), where X is the result\.", (p, m) =>
            {
                var before = p._scope.X;
                p._scope.X = Amount.ThatMany;
                var usedX = p._scope.UsesX;
                var then = p.ParseWhenYouDo(m.Groups["then"].Value + ".");
                (p._scope.X, p._scope.UsesX) = (before, usedX);
                return then == null ? null : new Sequence(new RollDie(int.Parse(m.Groups["n"].Value)), then);
            }),
            new Rule(@"(?<who>That player|Target player|Target opponent) may (?<pay>pay [^.]+)\. If (?:they do|(?:the|that) player does), (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = who == null ? null : p.ParseCost(m.Groups["pay"].Value);
                var then = cost == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new OptionalMay("P" + m.Groups["pay"].Value.Substring(1) + "?", then) { Who = who, Cost = cost });
            }),
            new Rule(@"Choose a color\. (?<cards>[^.]+?) gains? (?:(?<also>[^.]+?) and )?(?<kind>protection|hexproof) from that color until end of turn\.(?<block> It can't be blocked by creatures of that color this turn\.)?(?<rest>.*)", (p, m) =>
            {
                var also = m.Groups["also"].Success ? p.ParseSentence($"{m.Groups["cards"].Value} gains {m.Groups["also"].Value} until end of turn") : null;
                if (m.Groups["also"].Success && also == null) return null;
                var cards = also == null ? p.ParseCards(m.Groups["cards"].Value) : p._scope.It;
                if (cards == null) return null;
                Effect protect = new ProtectFromChosenColor(cards, m.Groups["kind"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? Keyword.ProtectionFrom : Keyword.HexproofFrom) { AlsoCannotBeBlocked = m.Groups["block"].Success };
                return p.Then(m, also == null ? protect : new Sequence(also, protect));
            }),
            new Rule(@"Exile cards from the top of your library until you exile cards with total mana value (?<n>\d+) or greater\.(?<rest>.*)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Act(c => TailScripts.ExileUpToTotal(c, PlayerSet.You, int.Parse(m.Groups["n"].Value))));
            }),
            new Rule(@"Each opponent exiles cards from the top of their library until (?:that player has|they have) exiled cards with total mana value (?<n>\d+) or greater\.(?<rest>.*)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Act(c => TailScripts.ExileUpToTotal(c, PlayerSet.Opponents, int.Parse(m.Groups["n"].Value))));
            }),
            new Rule(@"You may cast (?<what>target [^.]*?card from (?:your|that player's|a|an opponent's) graveyard) without paying its mana cost\.(?<exile> If that (?:spell|card) would be put into (?:your|a) graveyard(?: this turn)?, exile it instead\.)?(?<rest>.*)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["what"].Value);
                return cards == null ? null : p.Then(m, new CastNow(cards) { ExilesAfterwards = m.Groups["exile"].Success });
            }),
            new Rule(@"Reveal the top (?<count>#) cards of your library\. Put all (?<what>[^.]*?cards) from among them (?<to>into your hand|onto the battlefield(?: tapped)?) and the rest (?<rest1>on the bottom of your library in (?:any|a random) order|into your graveyard)\.(?<rest>.*)",
                (p, m) => p.TakeFromTop(m, "any number of " + m.Groups["what"].Value, takesAll: true)),
            new Rule(@"(?:Look at|Reveal) the top (?<count>#) cards of your library\. (?<may>You may )?(?:reveal |put )(?<what>[^.]+?) from among them (?:and put (?:it|that card|them) )?(?<to>into your hand|onto the battlefield(?: tapped)?)\. Then shuffle(?<rest1> the rest into your library)?\.(?<rest>.*)", (p, m) =>
            {
                // The others are already in the library.
                var effect = p.TakeFromTop(m, m.Groups["what"].Value);
                return effect is TakeFromTop take ? new Sequence(take, new ShuffleLibrary(PlayerSet.You)) : null;
            })
        };
    }
}

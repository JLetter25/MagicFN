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
    // Parts of sentences that kept otherwise known cards from working: other words for the same thing, amounts that are about
    // each player or about counters of any kind, costs with two things in one, and "the difference".
    internal sealed partial class OracleParser
    {
        private static readonly Regex NoZero = new Regex(@"(?: |^)X can't be 0\.", Options);

        /// <summary>What "the difference" is: how much is missing to the number that the condition before it names.</summary>
        private Amount _difference;

        private static string RewordTail(string line)
        {
            line = Regex.Replace(line, @"(?<!protection from )\beach of your opponents\b", "each opponent", Options);
            line = Regex.Replace(line, @"\bcreature that's attacking (?=one of your opponents)", "creature attacking ", Options);
            line = Regex.Replace(line, @"\bcreature that's attacking (?=has|gets)", "attacking creature ", Options);
            line = Regex.Replace(line, @"(?<=\bsacrifices [^.,]+) of their choice (?=that )", " ", Options);
            return Regex.Replace(line, @"\bits owner shuffles it into their library\b", "shuffle it into its owner's library", Options);
        }

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex TurnsInto = new Regex(@"^As long as (?<if>~ [^,]+), it's an? (?<type>land|artifact|enchantment)\.$", Options);
        private static readonly Regex KeywordWithX = new Regex(@"^(?<keyword>firebending X, where X is [^.]+)\.$", Options);

        private bool TryTailLine(string line)
        {
            if (_isSpell) return false;
            _scope = new Scope();
            var match = KeywordWithX.Match(line);
            if (match.Success) return TryMechanicKeyword(match.Groups["keyword"].Value);
            match = TurnsInto.Match(line);
            if (!match.Success) return false;
            _scope.It = CardSet.Source;
            var condition = ParseCondition(match.Groups["if"].Value);
            if (condition == null) return false;
            // It is not what it was before, such as a creature.
            _behavior.Statics.Add(new StaticAbility(line)
            {
                AppliesTo = TriggerSubject.Source, Condition = condition, Change = new Modification { ReplacesTypes = true, AddTypes = new[] { ParseType(match.Groups["type"].Value) } }
            });
            return true;
        }

        // ---------------------------------------------------------------- Other words for the same

        private static readonly (Regex From, string To)[] TailMeanings = new[]
        {
            ("^(that token|it|target creature[^.,]*|that creature) gains (.+?) until end of turn and attacks this (combat|turn) if able$", "$1 gains $2 until end of turn. It attacks this $3 if able"),
            ("^(those tokens|they|those creatures) gain (.+?) until end of turn and attack this (combat|turn) if able$", "$1 gain $2 until end of turn. They attack this $3 if able"),
            // Who sacrifices chooses anyway.
            ("^(.*may (?:sacrifice|discard) .+?) of their choice$", "$1"),
            ("^untap (it|~|that creature) and all (.+)$", "untap $1. Untap all $2"),
            ("^(.+?) must be blocked each combat this turn if able$", "$1 must be blocked this turn if able"),
            ("^(you may [^.]+?) if (it|~|that creature|that card) (was|is) (.+)$", "if $2 $3 $4, $1"),
            ("^(draw [^.]+?|create [^.]+?|each opponent [^.]+?|put [^.]+?) if (it|~|that creature|that card) (was|is) (attacking|blocking|tapped|untapped|legendary|a token|a [A-Za-z]+(?: card)?|an [A-Za-z]+(?: card)?)$", "if $2 $3 $4, $1")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Costs

        private static readonly Regex SacrificesTwo = new Regex(@"^sacrifice (?<one>~|an? (?<first>[^,]+?)) and an? (?<second>[^,]+)$", Options);

        /// <summary>"Sacrifice ~ and a legendary artifact" and "sacrifice a Swamp and a Forest".</summary>
        private bool? AddTailCost(Cost cost, string part)
        {
            var match = SacrificesTwo.Match(part);
            if (!match.Success) return null;
            if (cost.Sacrifice != null) return false;
            var second = ParsePermanents(match.Groups["second"].Value);
            if (second == null) return false;
            if (match.Groups["one"].Value == "~")
            {
                (cost.Sacrifice, cost.SacrificeCount) = (second, 1);
                second.ExcludesSource = true;
                return cost.SacrificesSource = true;
            }
            // "A Swamp and a Forest" would need two costs of the same kind.
            return null;
        }

        // ---------------------------------------------------------------- Amounts

        private const string Counters = @"(?:(?<type>[+-]1/[+-]1|(?!other|more|the|those)[a-z]+) )?counters?";
        private static readonly Regex CountersOn = new Regex($@"^{Counters} on (?<what>[^,]+)$", Options);
        private static readonly Regex ControlledByTarget = new Regex(@"^(?<what>[^,]+?) target (?<who>player|opponent) controls$", Options);
        private static readonly Regex ColorsOf = new Regex(@"^(?:of (?<what>that [a-z]+|its)(?:'s)? colors|colors? of (?<what>that [a-z]+|it))$", Options);
        private static readonly Regex StatOf = new Regex(@"^the (?<stat>power|toughness|mana value) of (?<cards>(?:another )?target .+|that [a-z]+)$", Options);
        private static readonly Regex OwnCommander = new Regex(@"^the (?<greatest>greatest )?mana value of a commander you own on the battlefield or in the command zone$", Options);
        private static readonly Regex DamageThisTurn = new Regex(@"^the (?:total )?amount of (?<non>non)?combat damage dealt to (?<who>your opponents|you) this turn$", Options);

        private Amount ParseTailCount(string text)
        {
            var match = ColorsOf.Match(text);
            if (match.Success)
            {
                var cards = match.Groups["what"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? _scope.That : _scope.It;
                return cards == null ? null : new Amount(text, c => cards.Recall(c).Take(1).Sum(card => c.Remember(card).Looks.Colors.Count(m => m != ManaType.C)));
            }
            if (LifeLostThisTurn.IsMatch(text))
            {
                return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId != c.ControllerId).Sum(e => e.Amount));
            }
            match = ControlledByTarget.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                var who = AddPlayerTarget(match.Groups["who"].Value.Equals("player", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Player : TargetSpec.Opponent);
                return new Amount(text, c => who.Find(c).Sum(p => p.Battlefield.Count(card => filter.Matches(card, c))));
            }
            match = CountersOn.Match(text);
            if (!match.Success) return null;
            var type = match.Groups["type"].Success ? match.Groups["type"].Value.ToLowerInvariant() : null;
            int Count(IEnumerable<KeyValuePair<string, int>> counters) => counters.Where(n => type == null || n.Key == type).Sum(n => Math.Max(0, n.Value));
            var what = match.Groups["what"].Value;
            if (Regex.IsMatch(what, "^(?:~|it|that [a-z]+)$", Options))
            {
                var cards = what == "~" ? _scope.This : what.Equals("it", StringComparison.OrdinalIgnoreCase) ? _scope.It : _scope.That;
                return cards == null ? null : new Amount(text, c => cards.Recall(c).Sum(card => Count(c.Remember(card).Counters)));
            }
            var among = ParsePermanents(Regex.Replace(what, "^among ", "", Options));
            return among == null ? null : new Amount(text, c => among.FindIn(ZoneType.Battlefield, c).Sum(card => Count(card.Counters)));
        }

        private Amount ParseTailExpression(string text)
        {
            if (text.Equals("the difference", StringComparison.OrdinalIgnoreCase)) return _difference;
            var match = StatOf.Match(text);
            if (match.Success)
            {
                var cards = ParseCards(match.Groups["cards"].Value);
                if (cards == null) return null;
                return match.Groups["stat"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? Amount.PowerOf(cards)
                    : match.Groups["stat"].Value.StartsWith("t", StringComparison.OrdinalIgnoreCase) ? Amount.ToughnessOf(cards) : Amount.ManaValueOf(cards);
            }
            if (text.Equals("your starting life total", StringComparison.OrdinalIgnoreCase)) return new Amount(text, c => c.State.Rules.StartingLife);
            match = OwnCommander.Match(text);
            if (match.Success)
            {
                Amount value = null;
                value = new Amount(text, c => c.Settled.TryGetValue(value, out var chosen) ? chosen : ChooseCommander.Find(c).Select(o => o.ManaValue).DefaultIfEmpty(0).Max());
                if (!match.Groups["greatest"].Success) _scope.Before.Add(new ChooseCommander(value));
                return value;
            }
            match = DamageThisTurn.Match(text);
            if (!match.Success) return null;
            var (isCombat, isYou) = (!match.Groups["non"].Success, match.Groups["who"].Value.Equals("you", StringComparison.OrdinalIgnoreCase));
            return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.IsCombatDamage == isCombat && (e.PlayerId == c.ControllerId) == isYou).Sum(e => e.Amount));
        }

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex TooFew = new Regex(@"^(?<who>you have|target player has|target opponent has) fewer than (?<n>[a-z]+) (?<what>cards in hand|poison counters)$", Options);
        private static readonly Regex FullGraveyard = new Regex(@"^a graveyard has (?<n>[a-z]+) or more cards in it$", Options);
        private static readonly Regex IsOneOf = new Regex(@"^(?<what>that [a-z]+|it|~)(?:'s| is| was) (?<not>not )?an? (?<types>[A-Za-z]+(?:, [A-Za-z]+)*,? or (?:an? )?[A-Za-z]+)$", Options);

        private Condition ParseTailCondition(string text)
        {
            var match = TooFew.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (n < 1) return null;
                var who = match.Groups["who"].Value.ToLowerInvariant() is var words && words.StartsWith("you", StringComparison.Ordinal) ? PlayerSet.You : AddPlayerTarget(words.Contains("opponent") ? TargetSpec.Opponent : TargetSpec.Player);
                var isHand = match.Groups["what"].Value.StartsWith("cards", StringComparison.OrdinalIgnoreCase);
                int Missing(EffectContext c) => who.Find(c).Take(1).Sum(p => Math.Max(0, n - (isHand ? p.Hand.Count : p.PoisonCounters)));
                _difference = new Amount("the difference", Missing);
                return new Condition(text, c => Missing(c) > 0);
            }
            match = FullGraveyard.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => c.State.Players.Any(p => p.Graveyard.Count >= n));
            }
            match = IsOneOf.Match(text);
            if (match.Success)
            {
                var types = Regex.Split(match.Groups["types"].Value, ",? or (?:an? )?|, ", Options).Select(ParseType).ToList();
                var what = match.Groups["what"].Value;
                var cards = what == "~" ? _scope.This : what.Equals("it", StringComparison.OrdinalIgnoreCase) ? _scope.It : _scope.That;
                if (cards == null || types.Contains(null)) return null;
                var isNot = match.Groups["not"].Success;
                return new Condition(text, c => cards.Recall(c).Any(card => types.Any(c.Remember(card).Looks.HasType)) != isNot);
            }
            return null;
        }

        // ---------------------------------------------------------------- Which cards

        private static readonly Regex ManaValueList = new Regex(@"^(?<rest>.+?) with mana value (?<list>\d+(?:, \d+)*,? or \d+)$", Options);
        private static readonly Regex WithoutEither = new Regex(@"^(?<rest>.+?) without (?<one>[a-z]+) or (?<two>[a-z]+)$", Options);

        private static bool AddTailQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = ManaValueList.Match(text);
            if (match.Success)
            {
                var values = Regex.Matches(match.Groups["list"].Value, @"\d+").Cast<Match>().Select(m => int.Parse(m.Value)).ToList();
                conditions.Add((card, _) => values.Contains(card.ManaValue));
                text = match.Groups["rest"].Value;
                return true;
            }
            match = WithoutEither.Match(text);
            if (!match.Success) return false;
            var keywords = new[] { ParseKeywords(match.Groups["one"].Value), ParseKeywords(match.Groups["two"].Value) };
            if (keywords.Any(k => k == null || k.Length != 1)) return false;
            conditions.Add((card, _) => !keywords.Any(k => card.HasKeyword(k[0])));
            text = match.Groups["rest"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] TailStaticRules =
        {
            new StaticRule(@"Players can't activate planeswalkers' loyalty abilities", (p, m) => Only(m, new RuleChange(RuleType.CannotActivate) { Cards = new CardFilter("planeswalkers", "Planeswalker"), OnlyLoyalty = true })),
            new StaticRule(@"(?:You may activate (?:the )?loyalty abilities of planeswalkers you control twice each turn rather than only once)", (p, m) =>
                Only(m, new RuleChange(RuleType.LoyaltyTwice) { Player = Side.You, Cards = new CardFilter("planeswalkers", "Planeswalker") })),
            new StaticRule(@"Spells and abilities(?<you> you control)? can't be countered", (p, m) => Only(m, new RuleChange(RuleType.SpellsCannotBeCountered) { Player = m.Groups["you"].Success ? Side.You : Side.Any, AlsoAbilities = true })),
            new StaticRule(@"(?:P|p)layers can't lose life", (p, m) => Only(m, new RuleChange(RuleType.CannotLoseLife))),
            new StaticRule(@"(?:P|p)layers can't lose the game(?: or win the game)?", (p, m) => Only(m, new RuleChange(RuleType.CannotLoseTheGame))),
            new StaticRule(@"Each (?<who>opponent |player |other player )who has cast an? (?<what>[a-z ]*?spell) this turn can't cast additional (?<again>[a-z ]*?spells)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["again"].Value);
                if (spells == null || m.Groups["again"].Value != m.Groups["what"].Value + "s") return null;
                return Only(m, new RuleChange(RuleType.SpellLimit) { Player = m.Groups["who"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? Side.Any : Side.Opponent, Cards = spells.Value.Filter, Number = 1 });
            }),
            new StaticRule(@"Once (?<yours>during )?each (?:of your )?turns?, you may pay \{0\} rather than pay the mana cost for (?<what>an? .*?spell) you cast(?<hand> from your hand)?(?<value> with mana value X or less, where X is (?<x>[^,.]+))?", (p, m) =>
            {
                var noun = p.ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var most = m.Groups["value"].Success ? p.ParseExpression(m.Groups["x"].Value) : null;
                if (noun == null || !noun.IsSpell || (m.Groups["value"].Success && most == null)) return null;
                var before = noun.Filter.Where;
                if (most != null) noun.Filter.Where = (card, c) => before?.Invoke(card, c) != false && card.ManaValue <= most.Evaluate(new EffectContext(c.State, c.Source, c.ControllerId));
                var free = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, ForSpells = true, IsFree = true, Cards = noun.Filter, IsOncePerTurn = true, SharedLimit = new object() };
                return free.ForEveryZone().Where(rule => rule.Zone == ZoneType.Hand || !m.Groups["hand"].Success).Select(rule => Rules(m, rule)).ToArray();
            })
        };

        // ---------------------------------------------------------------- Clauses

        private static readonly Regex Endures = new Regex(@"^(?<cards>it|~|that creature|target [^,.""]+?) endures (?<n>X|\d+)$", Options);
        private static readonly Regex Incubates = new Regex(@"^incubate (?<n>X|that many|\d+)(?<twice> twice)?$", Options);
        private static readonly Regex HurtsByOwnAmount = new Regex(@"^(?<source>~|it) deals damage to each (?<who>player|opponent|other player) equal to (?<amount>.+)$", Options);
        private static readonly Regex EitherCounter = new Regex(@"^put an? (?<one>[+-]1/[+-]1|[a-z]+) counter or an? (?<two>[+-]1/[+-]1|[a-z]+) counter on (?<cards>.+)$", Options);
        private static readonly Regex EitherSize = new Regex(@"^(?<cards>.+?) gets (?<one>[+-]\d+/[+-]\d+) or (?<two>[+-]\d+/[+-]\d+) until end of turn$", Options);
        private static readonly Regex DoublesOwn = new Regex(@"^double the number of each kind of counter you have$", Options);
        private static readonly Regex ReturnsAtRandom = new Regex(@"^return an? (?<what>.*?card) at random from your graveyard to (?<to>your hand|the battlefield)(?<tapped> tapped)?$", Options);
        private static readonly Regex HalfOfX = new Regex(@"^create half X (?<rest>.+), rounded (?<how>up|down)$", Options);
        private static readonly Regex SetsBasePower = new Regex(@"^(?<cards>.+?)'s base power becomes equal to (?<amount>.+) until end of turn$", Options);

        private static readonly Regex IfOneOf = new Regex(@"^if (?<if>that [a-z]+ (?:is|was|isn't|wasn't) an? [A-Z][a-z]+(?:, [A-Z][a-z]+)+,? or (?:an? )?[A-Z][a-z]+), (?<then>.+)$", Options);

        private Effect ParseTailClause(string text)
        {
            var match = IfOneOf.Match(text);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                var then = condition == null ? null : ParseClause(match.Groups["then"].Value);
                return then == null ? null : new Conditional(condition, then);
            }
            match = Endures.Match(text);
            if (match.Success)
            {
                var count = ParseNumber(match.Groups["n"].Value);
                return count == null ? null : On(match, c => new Endure(c, count));
            }
            match = Incubates.Match(text);
            if (match.Success)
            {
                var count = ParseNumber(match.Groups["n"].Value);
                if (count == null) return null;
                return match.Groups["twice"].Success ? new Sequence(new Incubate(count), new Incubate(count)) : (Effect)new Incubate(count);
            }
            match = HurtsByOwnAmount.Match(text);
            if (match.Success) return ParseOwnDamage(match);
            match = EitherCounter.Match(text);
            if (match.Success)
            {
                Effect Put(string type) => ParseClause($"put a {type} counter on {match.Groups["cards"].Value}");
                return ChooseBetween(match.Groups["cards"].Value, Put, match.Groups["one"].Value, match.Groups["two"].Value, "Put a {0} counter on it");
            }
            match = EitherSize.Match(text);
            if (match.Success)
            {
                return ChooseBetween(match.Groups["cards"].Value, size => ParseClause($"{match.Groups["cards"].Value} gets {size} until end of turn"), match.Groups["one"].Value, match.Groups["two"].Value, "{0} until end of turn");
            }
            if (DoublesOwn.IsMatch(text))
            {
                return new Act(c => c.Game.PutTogether(() =>
                {
                    if (c.Controller.PoisonCounters > 0) c.Game.AddPoison(c.ControllerId, c.Controller.PoisonCounters);
                    foreach (var type in c.Controller.Counters.Where(n => n.Value > 0).Select(n => n.Key).ToList()) c.Game.AddPlayerCounters(c.ControllerId, type, c.Controller.GetCounters(type));
                }));
            }
            match = ReturnsAtRandom.Match(text);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                noun.Filter.Side = Side.You;
                var (toHand, isTapped) = (match.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), match.Groups["tapped"].Success);
                _scope.Mention(CardSet.Selected);
                return new Script(c => TailScripts.ReturnAtRandom(c, noun.Filter, toHand, isTapped));
            }
            match = HalfOfX.Match(text);
            if (match.Success)
            {
                var before = _scope.X;
                _scope.X = (before ?? Amount.X).Half(match.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase));
                var create = ParseClause("create X " + match.Groups["rest"].Value);
                _scope.X = before;
                _scope.UsesX = true;
                return create;
            }
            match = SetsBasePower.Match(text);
            if (match.Success)
            {
                var amount = ParseExpression(match.Groups["amount"].Value);
                return amount == null ? null : On(match, cards => new ChangeUntilEot(cards, c => new Modification { SetPower = amount.Evaluate(c) }));
            }
            return null;
        }

        /// <summary>The same thing with one of two values, which the player chooses while it happens. A target is only chosen once.</summary>
        private Effect ChooseBetween(string cards, Func<string, Effect> build, string one, string two, string label)
        {
            var start = _scope.Copy();
            var first = build(one);
            var after = _scope;
            _scope = start;
            var second = first == null ? null : build(two);
            _scope = after;
            return second == null ? null : new ModalChoice(PlayerSet.You, (string.Format(label, one), first), (string.Format(label, two), second));
        }

        /// <summary>"~ deals damage to each opponent equal to the number of artifacts they control": another amount for each of them.</summary>
        private Effect ParseOwnDamage(Match match)
        {
            var text = Regex.Replace(match.Groups["amount"].Value, @"\bthat opponent\b", "that player", Options);
            if (!Regex.IsMatch(text, @"\b(?:that player|they|their)\b", Options)) return null;
            var before = _scope.ThatPlayer;
            _scope.ThatPlayer = new PlayerSet("that player", c => c.CurrentPlayerId is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());
            var life = Regex.Match(text, @"^half that player's life total, rounded (?<how>up|down)$", Options);
            var amount = life.Success ? new Amount(text, c => c.CurrentPlayerId is int id ? c.State.GetPlayer(id).Life : 0).Half(life.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase))
                : ParseExpression(Regex.Replace(text, @"\bthey control\b", "that player controls", Options));
            _scope.ThatPlayer = before;
            if (amount == null) return null;
            var who = match.Groups["who"].Value.Equals("player", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Everyone : PlayerSet.Opponents;
            var source = match.Groups["source"].Value == "~" ? _scope.This : _scope.It;
            return source == null ? null : new Act(c => TailScripts.HurtEach(c, source, who, amount));
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] TailPassages =
        {
            new Rule(@"(?<choose>Choose two target [^.]+?) controlled by different players\.(?<rest>.*)", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                var effect = p.ParseSentence(m.Groups["choose"].Value);
                if (effect == null || p._scope.Targets.Count == start) return null;
                foreach (var target in p._scope.Targets.Skip(start)) target.HasOwnController = true;
                return p.Then(m, effect);
            }),
            new Rule(@"(?<once>.+?\.) Repeat this process (?<n>once|two|three|four|five|six) more(?: times?)?\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                var once = p.ParseEffect(m.Groups["once"].Value);
                var times = m.Groups["n"].Value.Equals("once", StringComparison.OrdinalIgnoreCase) ? 1 : ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return once == null || times < 1 || p._scope.Targets.Count > start ? null : new Repeat(times + 1, once);
            }),
            new Rule(@"(?<then>[^.]+?) if (?<if>(?:it|~|that creature) was [^.,]+)\. Otherwise, (?<else>[^.]+)\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var then = condition == null ? null : p.ParseEffect(m.Groups["then"].Value + ".");
                var other = then == null ? null : p.ParseEffect(m.Groups["else"].Value + ".");
                return other == null ? null : new Conditional(condition, then, other);
            }),
            // "They" are the ones who could.
            new Rule(@"(?<who>Each opponent|Target opponent|Each player) may (?<do>[^.]+)\. If (?:they|that player) (?:don't|doesn't), (?<else>[^.]+)\.", (p, m) =>
            {
                var does = Regex.Replace(m.Groups["do"].Value, " of their choice$", "", Options);
                var isAll = m.Groups["who"].Value.StartsWith("each", StringComparison.OrdinalIgnoreCase);
                if (isAll)
                {
                    var they = Regex.Match(m.Groups["else"].Value, "^they (?<does>.+)$", Options);
                    if (!they.Success) return null;
                    var second = $"Each {m.Groups["who"].Value.Substring(5).ToLowerInvariant()} who doesn't {ToThird(they.Groups["does"].Value)}.";
                    return p.ParseEffect($"{m.Groups["who"].Value} may {does}. {second}");
                }
                var may = p.ParseEffect($"{m.Groups["who"].Value} may {does}.");
                var other = may == null ? null : p.ParseEffect(Capitalize(m.Groups["else"].Value.Substring(0, 1)) + m.Groups["else"].Value.Substring(1) + ".");
                return other == null ? null : new Sequence(may, new Conditional(new Condition("they did not", c => c.AmountByPlayer.Values.All(n => n == 0)), other));
            })
        };

        /// <summary>"lose 3 life" to "loses 3 life".</summary>
        private static string ToThird(string does) => Regex.Replace(does, "^(?<verb>[a-z]+)", m => m.Value.EndsWith("s", StringComparison.Ordinal) ? m.Value : m.Value + "s");
    }
}

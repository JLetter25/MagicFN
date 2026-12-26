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
    // Wordings that several of the most played cards share. Texts of a single card are in OracleParser.SingleCards.cs.
    internal sealed partial class OracleParser
    {
        /// <summary>Reads a line as a card of its own, which gives it a condition or a new owner more easily.</summary>
        private CardBehavior ParseAlone(string line)
        {
            var parser = new OracleParser(_name, "", _typeLine) { _seldomLines = SeldomLikeThis(line) };
            parser.ParseLine(line);
            var behavior = parser._behavior;
            return behavior.UnimplementedLines.Count > 0 || behavior.Enters != null || behavior.EntersAsCopy != null || behavior.Keywords.Count > 0 || behavior.CastingOptions.Count > 0 || behavior.Spell != null ? null : behavior;
        }

        private bool IncludeIf(Condition condition, string line)
        {
            if (!(ParseAlone(line) is CardBehavior behavior)) return false;
            foreach (var one in behavior.Triggers) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.Statics) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.Activated) one.Condition = And(condition, one.Condition);
            foreach (var one in behavior.ManaOptions) one.Condition = And(condition, one.Condition);
            behavior.ImplementedLines.Clear();
            _behavior.Include(behavior);
            return true;
        }

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex ChooseOneOf = new Regex(@"^As ~ enters, choose (?<a>[A-Z]\w+) or (?<b>[A-Z]\w+)\.\n• (?<first>[A-Z]\w+) — (?<do>[^\n]+)\n• (?<second>[A-Z]\w+) — (?<then>[^\n]+)$", RegexOptions.CultureInvariant);
        private static readonly Regex Exert = new Regex(@"^(?<first>If ~ hasn't been exerted this turn, )?you may exert (?:~|it) as (?:~|it|he|she|they) attacks?\.(?: When you do, (?<then>.+))?$", Options);
        private static readonly Regex EscapesWith = new Regex(@"^~ escapes with (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? on it\.$".Replace("#", Number), Options);
        private static readonly Regex OwnStat = new Regex(@"^~'s (?<stat>power|toughness) is equal to (?<what>[^.]+)\.$", Options);

        private static bool HasExerted(GameState state, CardInstance card) =>
            state.History.Any(e => e.Type == TriggerType.Exerts && e.Card == card && e.Snapshot.ZoneChangeCount == card.ZoneChangeCount);

        private bool TryPopularLines(string line)
        {
            if (SingleLines.TryGetValue(line, out var add))
            {
                add(this, line);
                return true;
            }
            if (_isSpell) return line.StartsWith("When you cycle ~,", StringComparison.OrdinalIgnoreCase) && TryTrigger(line);

            var match = ChooseOneOf.Match(line);
            if (match.Success)
            {
                var (a, b) = (match.Groups["a"].Value, match.Groups["b"].Value);
                if (match.Groups["first"].Value != a || match.Groups["second"].Value != b) return false;
                Condition Chose(string name) => new Condition($"{name} was chosen", c => c.ChosenType == name);
                if (!IncludeIf(Chose(a), match.Groups["do"].Value) || !IncludeIf(Chose(b), match.Groups["then"].Value)) return false;
                _behavior.ChoosesTypeFrom = new[] { a, b };
                return true;
            }
            match = Exert.Match(line);
            if (match.Success)
            {
                _scope.Mention(CardSet.Source);
                Effect exert = new Exert(CardSet.Source);
                if (match.Groups["then"].Success)
                {
                    var then = ParseWhenYouDo(match.Groups["then"].Value);
                    if (then == null || _scope.UsesX) return false;
                    exert = new Sequence(exert, then);
                }
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    AsItAttacks = new OptionalMay("Exert ~, so that it doesn't untap during your next untap step?", exert),
                    Condition = match.Groups["first"].Success ? new Condition("it hasn't been exerted this turn", c => !HasExerted(c.State, c.Source)) : null
                });
                return true;
            }
            match = Regex.Match(line, "^Boast — (?<rest>.+)$", RegexOptions.CultureInvariant);
            if (match.Success)
            {
                var before = _behavior.Activated.Count;
                if (!TryLine(match.Groups["rest"].Value) || _behavior.Activated.Count != before + 1) return false;
                var boast = _behavior.Activated[before];
                boast.IsOncePerTurn = boast.IsBoast = true;
                boast.Condition = And(new Condition("it attacked this turn", c => c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card == c.Source && e.Snapshot.ZoneChangeCount == c.Source.ZoneChangeCount)), boast.Condition);
                return true;
            }
            match = EscapesWith.Match(line);
            if (match.Success)
            {
                var number = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (number < 1) return false;
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                _behavior.Enters.MoreCounters.Add((match.Groups["type"].Value, new Amount("escaped", c => Condition.CastWith("Escape").IsMet(c) ? number : 0)));
                return true;
            }
            match = OwnStat.Match(line);
            if (match.Success && ParseExpression(match.Groups["what"].Value) is Amount stat && !_scope.UsesX && _scope.Targets.Count == 0)
            {
                if (match.Groups["stat"].Value == "power") _behavior.Power = stat;
                else _behavior.Toughness = stat;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] PopularPassages =
        {
            new Rule(@"(?<a>.+?)\. (?:Then )?if this is the (?<n>second|third|fourth) time this ability has resolved this turn, (?<b>.+?)(?<instead> instead)?\.", (p, m) =>
            {
                var number = Array.IndexOf(Ordinals, m.Groups["n"].Value.ToLowerInvariant()) + 1;
                var first = p.ParseEffect(m.Groups["a"].Value + ".");
                var second = first == null ? null : p.ParseEffect(m.Groups["b"].Value + ".");
                if (second == null) return null;
                var isIt = new Condition($"it is time {number}", c => c.Item?.Ability != null && c.Source.GetResolutions(c.Item.Ability) == number);
                return m.Groups["instead"].Success ? new Conditional(isIt, second, first) : (Effect)new Sequence(first, new Conditional(isIt, second));
            }),
            // "Draw two cards. If the sacrificed creature was legendary, draw three cards instead."
            new Rule(@"(?<a>[^\n]+)\. If (?<if>[^,.]+), (?:(?<early>instead )(?<b>.+)|(?<b>[^.]+?) instead)\.", (p, m) => p.OneOrOther(m.Groups["a"].Value + ".", m.Groups["if"].Value, m.Groups["b"].Value + ".")),
            new Rule(@"(?<a>[^\n]+)\. (?<b>[^.]+?) instead if (?<if>[^.]+)\.", (p, m) => p.OneOrOther(m.Groups["a"].Value + ".", m.Groups["if"].Value, m.Groups["b"].Value + ".")),
            new Rule(@"Each (?<what>[a-z ]+?) card in your graveyard gains flashback until end of turn\. The flashback cost is equal to (?:its|that card's) mana cost\.", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value + " card");
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                // Only the ones that are there now (611.2c).
                return new AllowPlaying(new CardSet("the cards in your graveyard", c => c.Controller.Graveyard.Where(o => noun.Filter.Matches(o, c))), Duration.EndOfTurn) { OnlySpells = true, ExilesAfterwards = true };
            }),
            new Rule(@"~ deals X damage to each of up to (?<n>two|three) targets\.", (p, m) =>
            {
                p._scope.UsesX = true;
                return p.DamageEach(Amount.X, ParseWord(m.Groups["n"].Value.ToLowerInvariant()), false);
            }),
            new Rule(@"~ deals (?<n>two|three|four|five) times X damage to each of up to X targets\.", (p, m) =>
            {
                p._scope.UsesX = true;
                return p.DamageEach(Amount.X.Times(ParseWord(m.Groups["n"].Value.ToLowerInvariant())), MaximumTargets, true);
            })
        };

        /// <summary>Several different targets that may be players. Whoever says "no target" for one is not asked for the ones after it.</summary>
        /// <param name="count">How many there can be.</param>
        /// <param name="needed">How many there have to be.</param>
        /// <param name="isX">Whether X limits their number.</param>
        private void AddAnyTargets(int count, int needed, bool isX = false)
        {
            // The same filter for all of them shows that they belong together.
            var cards = TargetSpec.AnyTarget.Cards;
            for (var i = 0; i < count; i++) _scope.Targets.Add(new TargetSpec("any target", cards) { Players = Side.Any, IsDistinct = true, IsOptional = i >= needed, CanStop = true, NeedsX = isX ? i + 1 : 0 });
        }

        private Effect DamageEach(Amount amount, int count, bool isX)
        {
            var start = _scope.Targets.Count;
            AddAnyTargets(count, 0, isX);
            // All of them are dealt it at the same time.
            return new Act(c =>
            {
                var (targets, much) = (c.Targets.Skip(start).Take(count).Where(t => !t.IsNone).ToList(), amount.Evaluate(c));
                c.Game.DealDamage(c.Source.InstanceId, targets, much);
                c.LastAmount = Math.Max(0, much) * targets.Count;
            });
        }

        private static readonly Regex TokenOfTarget = new Regex("^create an? .*token that's a copy of (?:another )?target [^,.]+\\.$", Options);

        /// <summary>One thing or another. Both have to need the same targets, because those are chosen before anybody knows which it is.</summary>
        private Effect OneOrOther(string usual, string condition, string other)
        {
            // The other thing would be missing the cards that only the first one looks at.
            if (Regex.IsMatch(usual, "^(?:Look at|Reveal) the top ", Options) && Regex.IsMatch(other, "\\b(?:those cards|them)\\b", Options)) return null;
            var first = ParseEffect(usual);
            var targets = _scope.Targets.Count;
            // "Create a token that's a copy of target token. If that token is a Squirrel, ...": the one that is copied, because there is no other one yet.
            if (first != null && TokenOfTarget.IsMatch(usual) && condition.StartsWith("that ", StringComparison.OrdinalIgnoreCase)) _scope.It = _scope.That = CardSet.Target(targets - 1);
            var isMet = first == null ? null : ParseCondition(condition);
            var second = isMet == null ? null : ParseEffect(other);
            return second == null || _scope.Targets.Count != targets ? null : Instead(isMet, second, first);
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex ForEachOpponentTarget = new Regex(@"^for each opponent, (?<before>.*?)up to one (?<other>other )?target (?<what>[^,.]+?) that player controls(?<after>.*)$", Options);
        private static readonly Regex GetsKeywordAbility = new Regex(@"^(?<cards>.+?) gains? (?<keyword>(?:firebending|annihilator) \d+|undying|persist|exalted|myriad|prowess|melee) until end of turn$", Options);
        private static readonly Regex AlsoIsA = new Regex(@"^(?<cards>it|~|that creature|that card|that token|those creatures|they)(?:'s| is| are|'re| becomes?) (?:an? )?(?<colors>(?:(?:white|blue|black|red|green)(?: and )?)+ )?(?<types>[A-Z][A-Za-z]+(?: [A-Z][A-Za-z]+)*(?: artifact| enchantment)?) in addition to (?:its|their) other (?:colors and )?(?:creature )?types$", Options);

        private Effect ParsePopularClause(string text)
        {
            var match = ForEachOpponentTarget.Match(text);
            if (match.Success)
            {
                var start = _scope.Targets.Count;
                for (var i = 1; i <= 3; i++)
                {
                    var number = i;
                    var noun = ParseNoun(match.Groups["what"].Value);
                    if (noun == null || noun.IsSpell || noun.IsCard || noun.HasOpenLimit) return null;
                    var filter = noun.Filter;
                    var spec = new TargetSpec($"up to one {match.Groups["what"].Value} of opponent {i}", new CardFilter(filter.Text)
                    {
                        // Counted by seat, so that it stays the same opponent when another one leaves.
                        Where = (card, c) => number < c.State.Players.Count && card.ControllerId == (c.ControllerId + number) % c.State.Players.Count && card.ControllerId != c.ControllerId && filter.Matches(card, c)
                    });
                    _scope.Targets.Add(Optional(spec));
                }
                _scope.Mention(null);
                _scope.Those = new CardSet("those permanents", c => Enumerable.Range(start, 3).SelectMany(i => CardSet.Target(i).Find(c)).ToList(), c => Enumerable.Range(start, 3).SelectMany(i => CardSet.Target(i).Recall(c)).ToList());
                return ParseClause($"{match.Groups["before"].Value}those permanents{match.Groups["after"].Value}");
            }

            match = Regex.Match(text, @"^(?<rest>.+?) if (?<if>you control .+|there are .+|you attacked .+)$", Options);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                var rest = condition == null ? null : ParseClause(Regex.Replace(match.Groups["rest"].Value, " also ", " ", Options));
                return rest == null ? null : new Conditional(condition, rest);
            }

            match = GetsKeywordAbility.Match(text);
            if (match.Success && ParseQuoted(match.Groups["keyword"].Value) is CardBehavior gained)
                return On(match, c => new ChangeUntilEot(c, _ => new Modification { Abilities = gained }), allowGroups: true);

            match = AlsoIsA.Match(text);
            if (match.Success)
            {
                var types = match.Groups["types"].Value.Split(' ').Select(Capitalize).ToArray();
                if (types.Any(t => !Subtypes.IsCreatureType(t) && t != "Artifact" && t != "Enchantment")) return null;
                var colors = Regex.Matches(match.Groups["colors"].Value, "white|blue|black|red|green", Options).Cast<Match>().Select(o => ParseColor(o.Value).Value).ToArray();
                CardSet cards;
                switch (match.Groups["cards"].Value.ToLowerInvariant())
                {
                    case "~": cards = _scope.This; break;
                    case "it": cards = _scope.It; break;
                    case "they":
                    case "those creatures": cards = _scope.Those ?? _scope.That; break;
                    default: cards = _scope.That; break;
                }
                return cards == null ? null : new Act(c =>
                {
                    foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())
                    {
                        var all = colors.Length == 0 ? null : card.Effective.Colors.Where(o => o != ManaType.C).Concat(colors).Distinct().ToArray();
                        c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = types, SetColors = all }, Duration.Permanent, c.ControllerId));
                    }
                });
            }
            return null;
        }

        private static readonly Regex OneKindOfCounter = new Regex(@"(?<n>an?|two|three|four|\d+) (?<type>[+-]1/[+-]1|[a-z]+(?: strike)?) counters?", Options);

        private static readonly Rule[] PopularCardRules =
        {
            // "Counter target spell that targets a permanent you control"
            new Rule("counter target (?<what>spell|spell or ability|instant or sorcery spell) that targets (?<aim>you|a creature you control|a permanent you control|you or a (?:creature|permanent) you control)", (p, m) =>
            {
                var aim = m.Groups["aim"].Value.ToLowerInvariant();
                bool Aims(StackItem item, EffectContext c) => item != null && item.Targets.Any(t => t.PlayerId is int player ? player == c.ControllerId && aim.StartsWith("you", StringComparison.Ordinal)
                    : t.CardId is int id && aim != "you" && c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && card.ControllerId == c.ControllerId && (aim.Contains("permanent") || card.IsCreature));
                var isInstant = m.Groups["what"].Value.StartsWith("instant", StringComparison.OrdinalIgnoreCase);
                var spells = new CardFilter("spell", isInstant ? new[] { "Instant", "Sorcery" } : new string[0]) { Where = (card, c) => Aims(c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId), c) };
                p._scope.Targets.Add(new TargetSpec("target " + m.Groups["what"].Value + " that targets " + aim, null) { AlsoSpells = spells, Abilities = m.Value.Contains("ability") ? Aims : (Func<StackItem, EffectContext, bool>)null });
                return new CounterOnStack(p._scope.Targets.Count - 1);
            }),
            // Wash Away
            new Rule("counter target spell that wasn't cast from its owner's hand", (p, m) =>
            {
                var elsewhere = new CardFilter("spell that wasn't cast from its owner's hand") { Where = (card, c) => c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId) is StackItem item && item.CastFrom != (item.ControllerId == card.OwnerId ? ZoneType.Hand : StackItem.HandOfAnother) };
                p._scope.Targets.Add(new TargetSpec("target " + elsewhere.Text, null) { AlsoSpells = elsewhere });
                return new CounterOnStack(p._scope.Targets.Count - 1);
            }),
            // "Put a +1/+1 counter, a reach counter, and a deathtouch counter on target creature"
            new Rule("put (?<list>(?:(?:an?|two|three|four|\\d+) (?:[+-]1/[+-]1|[a-z]+(?: strike)?) counters?(?:, and |, | and )?){2,}) on (?<cards>.+)", (p, m) =>
            {
                var kinds = OneKindOfCounter.Matches(m.Groups["list"].Value).Cast<Match>().Select(o => (Type: o.Groups["type"].Value, Count: ParseWord(o.Groups["n"].Value.ToLowerInvariant()))).ToList();
                if (kinds.Any(k => k.Count < 1)) return null;
                return p.On(m, c => new Sequence(kinds.Select(k => (Effect)new AddCounters(c, k.Type, k.Count)).ToArray()), allowGroups: true);
            }),
            new Rule("creatures can't attack this turn", (p, m) => new ChangeEvenLater(CardFilter.Creature, _ => new Modification { Keywords = new[] { Keyword.CannotAttack } }, Duration.EndOfTurn)),
            new Rule("prevent all combat damage that would be dealt this turn by (?<cards>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["cards"].Value);
                return filter == null ? null : new ChangeRules(new[] { new StaticAbility("Prevent combat damage") { Rule = new RuleChange(RuleType.Damage) { Prevents = true, OnlyCombat = true, Cards = filter } } }, Duration.EndOfTurn);
            }),
            new Rule("(?:it|~|that creature) deals that much damage to each other opponent", (p, m) => p._scope.ThatMuch == null || p._scope.ThatPlayer == null || p._scope.It == null ? null
                : new DealDamage(p._scope.ThatMuch, null, new PlayerSet("each other opponent", c => PlayerSet.Opponents.Find(c).Where(o => o.PlayerId != c.Trigger?.PlayerId))) { From = p._scope.It })
        };

        private static readonly Rule[] PopularPlayerRules =
        {
            new Rule("sacrifice an? (?<what>[^,]+?) with the greatest (?<stat>mana value|power) among (?<same>[^,]+?) that player controls", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return filter == null ? null : new SacrificeGreatest(p._who, filter, c => isPower ? c.Power : c.ManaValue);
            }),
            new Rule(@"(?:put|may put) up to (?<n>#) (?<what>[^,]+? cards?) from your hand onto the battlefield(?<tapped> tapped)?", (p, m) =>
            {
                var noun = p.IsYou ? p.ParseNoun(m.Groups["what"].Value) : null;
                return noun == null || !noun.IsCard || noun.HasZone ? null : p.With(m, n => new Sequence(new ChooseCards(PlayerSet.You, new CardFilter(noun.Filter.Text) { Side = Side.You, Where = noun.Filter.Matches }, ZoneType.Hand, n) { IsUpTo = true },
                    new MoveToZone(CardSet.Selected, ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success, UnderYourControl = true }));
            })
        };

        // ---------------------------------------------------------------- Phrases

        private CardSet ParsePopularCards(string text)
        {
            if (Regex.IsMatch(text, "^those permanents$", Options)) return _scope.Those;
            var match = Regex.Match(text, "^(?:(?:each|all) )?(?<what>[^,.]+?) target (?<who>player|opponent) controls$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null) return null;
                var who = AddPlayerTarget(match.Groups["who"].Value.Equals("player", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Player : TargetSpec.Opponent);
                return _scope.Mention(CardSet.All(new CardFilter(Regex.Replace(text, "^(?:each|all) ", "", Options)) { Where = (card, c) => filter.Matches(card, c) && who.Find(c).Any(o => o.PlayerId == card.ControllerId) }));
            }
            return null;
        }

        private Amount ParsePopularCount(string text)
        {
            if (Regex.IsMatch(text, "^colors of mana spent to cast (?:~|it|this spell)$", Options)) return new Amount(text, c => c.Item?.ManaSpent.Where(m => m != ManaType.C).Distinct().Count() ?? 0);
            var match = Regex.Match(text, "^(?<kinds>Auras?|Equipment) attached to (?:it|~)$", Options);
            if (match.Success)
            {
                var kind = match.Groups["kinds"].Value.StartsWith("aura", StringComparison.OrdinalIgnoreCase) ? "Aura" : "Equipment";
                return new Amount(text, c => c.State.Battlefield.Count(o => o.AttachedToId == c.Source.InstanceId && o.Effective.HasType(kind)));
            }
            match = Regex.Match(text, "^opponents? who controls? (?<what>.+)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options));
                return filter == null ? null : new Amount(text, c => c.State.LivingPlayers.Count(o => o.PlayerId != c.ControllerId && o.Battlefield.Any(card => filter.Matches(card, c))));
            }
            return null;
        }

        private Amount ParsePopularExpression(string text)
        {
            var match = Regex.Match(text, "^the greatest number of (?<what>.+?) an opponent controls$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : new Amount(text, c => c.State.LivingPlayers.Where(o => o.PlayerId != c.ControllerId).Select(o => o.Battlefield.Count(card => filter.Matches(card, c))).DefaultIfEmpty(0).Max());
            }
            if (Regex.IsMatch(text, "^the number of cards you've drawn this turn(?<less> minus one)?$", Options))
            {
                var less = text.EndsWith("minus one", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                return new Amount(text, c => Math.Max(0, c.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == c.ControllerId) - less));
            }
            if (Regex.IsMatch(text, "^the number of lands you control and land cards in your graveyard$", Options)) return new Amount(text, c => c.Controller.Battlefield.Concat(c.Controller.Graveyard).Count(o => o.Effective.HasType("Land")));
            return null;
        }

        private Condition ParsePopularCondition(string text)
        {
            if ((ParsePhaseCondition(text) ?? ParseThirdCondition(text) ?? ParseSumCondition(text)) is Condition phase) return phase;
            if (Regex.IsMatch(text, "^it escaped$", Options)) return new Condition(text, c => c.Remember(c.Source).CastingOption == "Escape");
            if (Regex.IsMatch(text, "^it had no counters on it$", Options)) return new Condition(text, c => c.Trigger?.Snapshot != null && c.Trigger.Snapshot.Counters.Values.Sum() == 0);
            if (Regex.IsMatch(text, "^its toughness was less than 1$", Options)) return new Condition(text, c => c.Trigger?.Snapshot?.Toughness < 1);
            if (Regex.IsMatch(text, "^it's untapped$", Options)) return new Condition(text, c => !c.IsSourceTapped);
            var match = Regex.Match(text, "^the discarded card (?<not>wasn't|was) an? (?<type>[a-z]+) card$", Options);
            if (match.Success && ParseType(match.Groups["type"].Value) is string discarded)
            {
                var isNot = match.Groups["not"].Value.Equals("wasn't", StringComparison.OrdinalIgnoreCase);
                return new Condition(text, c => c.Paid.Any(o => o.Kind == CostKind.Discard && o.Card.Looks.HasType(discarded) != isNot));
            }
            match = Regex.Match(text, "^the sacrificed (?:creature|permanent) was (?:an? )?(?<type>[a-z]+)$", Options);
            if (match.Success)
            {
                var type = match.Groups["type"].Value.Equals("legendary", StringComparison.OrdinalIgnoreCase) ? "Legendary" : ParseType(match.Groups["type"].Value);
                return type == null ? null : new Condition(text, c => c.Paid.Any(o => o.Kind == CostKind.Sacrifice && o.Card.Looks.HasType(type)));
            }
            match = Regex.Match(text, "^~ has (?<limit>fewer than (?<n>[a-z]+)|(?<n>[a-z]+) or more) (?<type>[+-]1/[+-]1|[a-z]+) counters on it$", Options);
            if (match.Success)
            {
                var (n, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value);
                var isFewer = match.Groups["limit"].Value.StartsWith("fewer", StringComparison.OrdinalIgnoreCase);
                return n < 1 ? null : new Condition(text, c => c.CountOnSource(type) >= n != isFewer);
            }
            match = Regex.Match(text, @"^(?:you have at least (?<n>\d+) life more than your starting life total|your life total is (?<greater>greater than(?<or> or equal to)?) your starting life total)$", Options);
            if (match.Success)
            {
                var more = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : match.Groups["or"].Success ? 0 : 1;
                return new Condition(text, c => c.Controller.Life >= c.State.Rules.StartingLife + more);
            }
            match = Regex.Match(text, "^you have (?<n>[a-z]+) or more (?<what>[a-z ]*?cards) in your graveyard$", Options);
            if (match.Success)
            {
                var (n, noun) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParseNoun(match.Groups["what"].Value));
                return n < 1 || noun == null || !noun.IsCard || noun.HasZone ? null : new Condition(text, c => c.Controller.Graveyard.Count(card => noun.Filter.Matches(card, c)) >= n);
            }
            match = Regex.Match(text, "^you control (?<n>[a-z]+) or more permanents you don't own$", Options);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => c.Controller.Battlefield.Count(o => o.OwnerId != c.ControllerId) >= n);
            }
            match = Regex.Match(text, "^your opponents control (?<n>[a-z]+) or more (?<what>.+)$", Options);
            if (match.Success)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value));
                return n < 1 || filter == null ? null : new Condition(text, c => c.State.Battlefield.Count(o => o.ControllerId != c.ControllerId && filter.Matches(o, c)) >= n);
            }
            if (Regex.IsMatch(text, "^you've drawn more than one card this turn$", Options)) return new Condition(text, c => c.State.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == c.ControllerId) > 1);
            if (Regex.IsMatch(text, "^you didn't cast it from your hand$", Options)) return new Condition(text, c => c.Trigger?.Card != null && !(c.Remember(c.Trigger.Card) is CardSnapshot it && it.CastById == c.ControllerId && it.CastFrom == ZoneType.Hand));
            if (Regex.IsMatch(text, "^that player has more cards in hand than each other player$", Options))
            {
                return new Condition(text, c => c.Trigger?.PlayerId is int id && c.State.LivingPlayers.All(o => o.PlayerId == id || o.Hand.Count < c.State.GetPlayer(id).Hand.Count));
            }
            return null;
        }

        // ---------------------------------------------------------------- Events

        private List<TriggerCondition> ParsePopularEvent(string text)
        {
            var match = Regex.Match(text, "^you attack with (?<n>one|two|three) or more (?<what>.+)$", Options);
            if (match.Success)
            {
                var (n, filter) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), ParsePermanents(match.Groups["what"].Value));
                if (filter != null) _scope.ThatMuch = new Amount("that many", c => c.State.Combat?.Attackers.Count(a => filter.Matches(c.State.GetCard(a.CardId), c)) ?? 0);
                return filter == null ? null : One(new TriggerCondition(TriggerType.Attacks) { Player = Side.You, Fits = (_, c) => c.State.Combat?.Attackers.Count(a => filter.Matches(c.State.GetCard(a.CardId), c)) >= n });
            }
            if (Regex.IsMatch(text, "^you cast a spell from your hand$", Options))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.CastSpell) { Player = Side.You, Fits = (e, _) => e.Item?.CastFrom == ZoneType.Hand });
            }
            match = Regex.Match(text, "^your commander enters or attacks$", Options);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                var yours = new CardFilter("your commander") { Where = (card, c) => card.IsCommander && card.OwnerId == c.ControllerId };
                return new List<TriggerCondition> { new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Matching, yours), new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, yours) };
            }
            match = Regex.Match(text, "^(?<who>an?.*?) enters untapped$", Options);
            if (match.Success && ParseEvent(match.Groups["who"].Value + " enters") is List<TriggerCondition> untapped)
            {
                foreach (var one in untapped)
                {
                    if (one.Type != TriggerType.EntersBattlefield || one.Fits != null) return null;
                    one.Fits = (e, _) => !e.Card.IsTapped;
                }
                return untapped;
            }
            match = Regex.Match(text, "^one or more (?<what>[a-z ]+? )?cards are put into your graveyard from your library$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value + "card");
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                var own = new CardFilter(match.Value) { Where = (card, c) => card.OwnerId == c.ControllerId && noun.Filter.Matches(card, c) };
                _scope.Mention(new CardSet("those cards", c => FindMilled(c, own).Where(o => o.Zone == ZoneType.Graveyard)));
                _scope.Those = _scope.It;
                return One(new TriggerCondition(TriggerType.PutIntoGraveyard, TriggerSubject.Matching, own) { IsOncePerMoment = true, Fits = (e, _) => e.CameFrom == ZoneType.Library });
            }
            match = Regex.Match(text, "^one or more (?<what>.+?) leave the battlefield without dying$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                return filter == null ? null : One(new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Matching, filter) { IsOncePerMoment = true, Fits = (e, _) => !e.IsDeath });
            }
            if (Regex.IsMatch(text, "^damage that would be dealt to you is prevented$", Options))
            {
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.DamagePrevented) { Player = Side.You });
            }
            match = Regex.Match(text, @"^an? (?<type>[+-]1/[+-]1|[a-z]+) counter is put on ~$", Options);
            if (match.Success) return One(new TriggerCondition(TriggerType.CounterPlaced, TriggerSubject.Source) { CounterType = match.Groups["type"].Value, IsForEach = true });
            match = Regex.Match(text, "^(?<who>~|equipped creature|enchanted creature) deals combat damage to a creature$", Options);
            if (match.Success)
            {
                var isAttached = match.Groups["who"].Value != "~";
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.IsDealtDamage)
                {
                    IsForEachSource = true, Fits = (e, c) => e.IsCombatDamage && e.Card.IsCreature && e.Source != null && (isAttached ? e.Source.InstanceId == c.Source.AttachedToId : e.Source == c.Source)
                });
            }
            match = Regex.Match(text, "^(?<who>an opponent|a player) commits a crime$", Options);
            if (match.Success)
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.CommitsCrime) { Player = ParseSide(match.Groups["who"].Value) });
            }
            match = Regex.Match(text, "^a goaded creature attacks$", Options);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, new CardFilter("goaded creature", "Creature") { Where = (card, _) => card.Effective.Keywords.Any(k => k.StartsWith(Keyword.GoadedBy, StringComparison.Ordinal)) }));
            }
            match = Regex.Match(text, "^an ability of (?<who>equipped creature|~) is activated, if it isn't a mana ability$", Options);
            if (match.Success) return One(new TriggerCondition(TriggerType.ActivatesAbility, match.Groups["who"].Value == "~" ? TriggerSubject.Source : TriggerSubject.Attached));
            if (Regex.IsMatch(text, "^you cast a spell that targets a creature you control$", Options))
            {
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("spell"))
                {
                    Player = Side.You, Fits = (e, c) => e.Item != null && e.Item.Targets.Any(t => t.CardId is int id && c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && card.IsCreature && card.ControllerId == c.ControllerId)
                });
            }
            match = Regex.Match(text, "^~ attacks while (?<if>you control .+)$", Options);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                _scope.Mention(CardSet.Source);
                return condition == null ? null : One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Source) { Fits = (_, c) => condition.IsMet(c) });
            }
            return null;
        }

        private static IEnumerable<CardInstance> FindMilled(EffectContext c, CardFilter own) => c.Trigger == null ? Enumerable.Empty<CardInstance>()
            : (c.Trigger.Moment == null ? new List<TriggerEvent> { c.Trigger } : c.State.History.Where(e => e.Type == TriggerType.PutIntoGraveyard && e.CameFrom == ZoneType.Library && Equals(e.Moment, c.Trigger.Moment)).ToList())
                .Select(e => e.Card).Where(card => own.Matches(card, c)).Distinct();
    }
}

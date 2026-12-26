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
    // Two known things in one sentence: sums of two counts, lists of three conditions, "gains hexproof until end of turn and can't be
    // blocked this turn", and what the owner or controller of a target does with it.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in another order

        private const string OneCounter = @"(?:[+-]1/[+-]1|first strike|double strike|(?!your )[a-z]+)";

        private static readonly (Regex From, string To)[] NearSentenceRewords = new[]
        {
            (@"\bchoose ((?:[a-z ]+, )*[a-z ]+,? or [a-z ]+)\. ([^."",]+? gains?) that ability until end of turn\.", "$2 your choice of $1 until end of turn."),
            (@"\bSearch your library for ([^.,]+?) and reveal (?:them|those cards)\. Put one into your hand and the other into your graveyard\. Then shuffle\.",
                "Search your library for $1, reveal them, put one into your hand and the other into your graveyard, then shuffle."),
            (@"\bSearch your library for ([^.,]+?) and (put (?:it|that card) into your graveyard)\. Then shuffle\.", "Search your library for $1, $2, then shuffle."),
            ($@"\bput an? ({OneCounter}(?:, {OneCounter})*,? or {OneCounter}) counter on\b", "put your choice of a $1 counter on"),
            (@"\b(they|those creatures) don't untap during (?:that player's|their controllers?'s?) next untap steps?\b", "those permanents don't untap during their controllers' next untap steps"),
            (@"\b(you control an? [^,."";]+), (an? [^,."";]+), or (an? [^,."";]+), ", "$1 or $2 or $3, "),
            (@"^(When ~ leaves the battlefield, .*?\bexiled with )it\b", "$1~"),
            (@"\bif you have ([a-z]+ or more) ([a-z/ ]*cards) in your graveyard\b", "if there are $1 $2 in your graveyard"),
            (@"^Return to (the battlefield(?: tapped)?|your hand) (all [^.]+? cards?) (?:in|from) your graveyard( that were put there from the battlefield this turn)?\.", "Return $2 in your graveyard$3 to $1."),
            (@"\b([Ee]xile up to one target [^.]+? from your graveyard) with (an? [a-z]+ counter) on it\. Then ", "$1. Put $2 on that card. Then "),
            (@"\bWhen you spend this mana to cast ", "When that mana is spent to cast "),
            (@"^(~ is) also (an? [^."";]+)\.$", "$1 $2 in addition to its other types."),
            (@"^(~ can't attack) during extra turns\.$", "$1 as long as it's an extra turn."),
            (@"^You can't cast ~ during your first, second, or third turns of the game\.$", "You can't cast ~ unless it's not one of your first turns.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>The same for one sentence, which can become two.</summary>
        private static readonly (Regex From, string To)[] SentenceMeanings = new[]
        {
            ("^(?<verb>return|destroy|exile|tap|untap) (?<one>target [^,]+?) and (?<two>target [^,]+?) to their owners' hands$", "${verb} ${one} to its owner's hand. ${verb} ${two} to its owner's hand"),
            ("^(?<rest>.+ unless) that player sacrifices (?<what>.+?)(?: of their choice)?$", "${rest} they sacrifice ${what}"),
            ("^(?<rest>.+ unless) that player discards (?<what>.+?)$", "${rest} they discard ${what}"),
            ("^sacrifice each other (?<what>.+)$", "sacrifice all other ${what}")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Amounts and conditions

        /// <summary>"For each other Assassin you control and each Assassin card in your graveyard", "cards in target player's graveyard".</summary>
        private Amount ParseSentenceCount(string text)
        {
            if ((ParsePlainCount(text) ?? ParseBroadCount(text) ?? ParseRemainingCount(text)) is Amount plain) return plain;
            var match = Regex.Match(text, "^(?<one>[^,]+?) and each (?<two>[^,]+)$", Options);
            if (match.Success)
            {
                var one = ParseCount(match.Groups["one"].Value);
                var two = one == null ? null : ParseCount(match.Groups["two"].Value);
                _scope.Those = null;
                return two == null ? null : new Amount(text, c => one.Evaluate(c) + two.Evaluate(c));
            }
            match = Regex.Match(text, "^(?<what>(?:[a-z]+ )*?cards?) in target (?<who>player|opponent)'s graveyard$", Options);
            if (match.Success)
            {
                var filter = ParsePileCards(match.Groups["what"].Value);
                if (filter == null) return null;
                var who = AddPlayerTarget(match.Groups["who"].Value.Equals("player", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Player : TargetSpec.Opponent);
                return new Amount(text, c => who.Find(c).Take(1).Sum(p => p.Graveyard.Count(card => filter.Matches(card, c))));
            }
            match = Regex.Match(text, "^poison counters? (?<who>your opponents|target opponent|target player|that player) ha(?:ve|s)$", Options);
            if (match.Success)
            {
                var poisoned = match.Groups["who"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : ParsePlayers(match.Groups["who"].Value);
                return poisoned == null ? null : new Amount(text, c => poisoned.Find(c).Sum(p => p.PoisonCounters));
            }
            var own = ParseOwnExiled(text);
            if (own != null) return new Amount(text, c => own(c).Count());
            match = Regex.Match(text, "^cards? your opponents own in exile$", Options);
            if (match.Success) return new Amount(text, c => PlayerSet.Opponents.Find(c).Sum(p => p.Exile.Count));
            match = Regex.Match(text, "^different mana values? among (?<what>.+)$", Options);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                if (noun == null || noun.IsSpell || (noun.IsCard && !noun.HasZone)) return null;
                return new Amount(text, c => noun.Filter.FindIn(noun.Zone, c).Select(card => card.ManaValue).Distinct().Count());
            }
            match = Regex.Match(text, "^graveyards? with (?<n>[a-z]+) or more cards in (?:it|them)$", Options);
            if (!match.Success) return null;
            var least = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
            return least < 1 ? null : new Amount(text, c => c.State.LivingPlayers.Count(p => p.Graveyard.Count >= least));
        }

        /// <summary>"Creature cards you own in exile with a memory counter on them".</summary>
        private Func<EffectContext, IEnumerable<CardInstance>> ParseOwnExiled(string text)
        {
            var match = Regex.Match(text, "^(?<what>(?:[a-z]+ )*?cards?) you own in exile(?<and> and in your graveyard)?(?: with an? (?<type>[a-z]+) counter on (?:it|them))?$", Options);
            var filter = match.Success ? ParsePileCards(match.Groups["what"].Value) : null;
            if (filter == null) return null;
            var (isBoth, type) = (match.Groups["and"].Success, match.Groups["type"].Value);
            return c => c.Controller.Exile.Concat(isBoth ? c.Controller.Graveyard : Enumerable.Empty<CardInstance>())
                .Where(card => !card.IsHidden && filter.Matches(card, c) && (type.Length == 0 || card.GetCounters(type) > 0));
        }

        private Amount ParseSentenceAmount(string text)
        {
            if ((ParseCraftAmount(text) ?? ParsePlainAmount(text) ?? ParseBroadAmount(text) ?? ParseRemainingAmount(text)) is Amount early) return early;
            if (Regex.IsMatch(text, "^your speed$", Options)) return new Amount("your speed", c => c.Controller.Speed);
            if (Regex.IsMatch(text, "^the amount of (?:combat )?damage (?:it|~|that creature) dealt to that player$", Options)) return _scope.ThatMuch?.Text == Amount.FromTrigger.Text ? _scope.ThatMuch : null;
            var life = Regex.Match(text, "^the (?<how>highest|lowest) life total among (?<who>your opponents|all players)$", Options);
            if (life.Success)
            {
                var all = life.Groups["who"].Value.StartsWith("all", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Everyone : PlayerSet.Opponents;
                var isHighest = life.Groups["how"].Value.Equals("highest", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c => all.Find(c).Select(p => isHighest ? p.Life : -p.Life).DefaultIfEmpty(0).Max() * (isHighest ? 1 : -1));
            }
            var less = Regex.Match(text, "^(?<one>the number of [^,]+?) minus (?<two>the number of [^,]+)$", Options);
            if (less.Success)
            {
                var (all, without) = (ParseExpression(less.Groups["one"].Value), ParseExpression(less.Groups["two"].Value));
                return all == null || without == null ? null : new Amount(text, c => Math.Max(0, all.Evaluate(c) - without.Evaluate(c)));
            }
            var match = Regex.Match(text, "^(?<one>the number of [^,]+?) plus (?<two>the number of [^,]+)$", Options);
            if (!match.Success) return null;
            var one = ParseExpression(match.Groups["one"].Value);
            var two = one == null ? null : ParseExpression(match.Groups["two"].Value);
            _scope.Those = null;
            return two == null ? null : new Amount(text, c => one.Evaluate(c) + two.Evaluate(c));
        }

        private Condition ParseSentenceCondition(string text)
        {
            if ((ParseCraftCondition(text) ?? ParsePlainCondition(text) ?? ParsePlainFamilyCondition(text) ?? ParseBroadCondition(text) ?? ParseRemainingCondition(text)) is Condition early) return early;
            if (Regex.IsMatch(text, "^it's an extra turn$", Options)) return new Condition(text, c => c.State.IsExtraTurn);
            if (Regex.IsMatch(text, "^it's not one of your first turns$", Options)) return ParseCondition("it's your first, second, or third turn of the game")?.Not;
            var exiled = Regex.Match(text, "^there are (?<n>[a-z]+) or more cards in exile$", Options);
            if (exiled.Success)
            {
                var least = ParseWord(exiled.Groups["n"].Value.ToLowerInvariant());
                return least < 1 ? null : new Condition(text, c => c.State.Cards.Count(o => o.Zone == ZoneType.Exile) >= least);
            }
            var strongest = Regex.Match(text, "^you control (?:a|the) creature with the greatest (?<stat>power|toughness)(?: among creatures on the battlefield| or tied for the greatest (?:power|toughness)(?: among creatures on the battlefield)?)$", Options);
            if (strongest.Success)
            {
                var isPower = strongest.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return new Condition(text, c =>
                {
                    var all = c.State.Battlefield.Where(o => o.IsCreature).ToList();
                    return all.Count > 0 && all.Any(o => o.ControllerId == c.ControllerId && (isPower ? o.Power == all.Max(x => x.Power) : o.Toughness == all.Max(x => x.Toughness)));
                });
            }
            var match = Regex.Match(text, "^you control (?<what>it|that creature|that permanent)$", Options);
            var cards = !match.Success ? null : match.Groups["what"].Value.Equals("it", StringComparison.OrdinalIgnoreCase) ? _scope.It : _scope.That;
            return cards == null ? null : new Condition(text, c => cards.Recall(c).Any(o => c.Remember(o).ControllerId == c.ControllerId));
        }

        // ---------------------------------------------------------------- Nouns

        private static readonly Regex ControlledLast = new Regex(@"^(?<rest>.+? with(?:out)? [a-z ]+) (?<who>you control|your opponents control|an opponent controls)$", Options);
        private static readonly Regex PowerOrToughness = new Regex(@"^(?<rest>.+?) with (?:power or toughness|toughness or power) (?<n>\d+) or (?<limit>greater|less)$", Options);
        private static readonly Regex WithAbility = new Regex("^(?<rest>.+?) with a mana ability$", Options);

        private static readonly Regex WithOneOf = new Regex(@"^(?<rest>.+?) with (?<list>[a-z ]+(?:, [a-z ]+)*,? and/or [a-z ]+)$", Options);
        private static readonly Regex OfSize = new Regex(@"^(?<p>\d+)/(?<t>\d+) (?<rest>(?:[a-z]+ )?creatures?\b.*)$", Options);

        private bool AddSentenceQualifier(ref string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var size = OfSize.Match(text);
            if (size.Success)
            {
                var (power, toughness) = (int.Parse(size.Groups["p"].Value), int.Parse(size.Groups["t"].Value));
                conditions.Add((card, _) => card.Power == power && card.Toughness == toughness);
                text = size.Groups["rest"].Value;
                return true;
            }
            var several = WithOneOf.Match(text);
            var kinds = !several.Success ? null : Regex.Split(several.Groups["list"].Value, ",? and/or |, ", Options).Select(ParseKeywords).ToList();
            if (kinds != null && kinds.All(k => k?.Length == 1))
            {
                conditions.Add((card, _) => kinds.Any(k => card.HasKeyword(k[0])));
                text = several.Groups["rest"].Value;
                return true;
            }
            // "Each creature with flying your opponents control": who controls it can also be said last.
            var match = ControlledLast.Match(text);
            if (match.Success && noun.Filter.Side == Side.Any) noun.Filter.Side = match.Groups["who"].Value.StartsWith("you ", StringComparison.OrdinalIgnoreCase) ? Side.You : Side.Opponent;
            else if ((match = PowerOrToughness.Match(text)).Success)
            {
                var (n, isLeast) = (int.Parse(match.Groups["n"].Value), match.Groups["limit"].Value.Equals("greater", StringComparison.OrdinalIgnoreCase));
                conditions.Add((card, _) => isLeast ? card.Power >= n || card.Toughness >= n : card.Power <= n || card.Toughness <= n);
            }
            else if ((match = WithAbility.Match(text)).Success) conditions.Add((card, _) => card.Effective.HasManaAbility);
            else return false;
            text = match.Groups["rest"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Tokens

        private static readonly Regex VehicleToken = new Regex(@"^(?<legendary>legendary )?(?<p>\d+)/(?<t>\d+) colorless Vehicle artifact tokens?(?: named (?<name>[A-Za-z' ]+?))? with (?<text>[a-z0-9 ,]+)$", Options);

        private static CardDefinition ParseVehicleToken(string what)
        {
            var match = VehicleToken.Match(what);
            if (!match.Success) return null;
            var text = string.Join("\n", Regex.Split(match.Groups["text"].Value, ", and |, | and ").Select(t => t.Substring(0, 1).ToUpperInvariant() + t.Substring(1)));
            var token = Tokens.Thing(match.Groups["name"].Success ? match.Groups["name"].Value : "Vehicle", match.Groups["legendary"].Success ? "Token Legendary Artifact — Vehicle" : "Token Artifact — Vehicle", text);
            (token.Power, token.Toughness) = (match.Groups["p"].Value, match.Groups["t"].Value);
            return CardCharacteristics.Of(token, 0).Behavior.UnimplementedLines.Count == 0 ? token : null;
        }

        private static readonly Regex EquipmentToken = new Regex(@"^(?<legendary>legendary )?colorless Equipment artifact tokens? named (?<name>[A-Z][A-Za-z' ]*?) with (?:(?<keyword>[a-z]+), )?""(?<quote>[^""]+)"",? and equip (?<cost>(?:\{[^}]+\})+)$");

        private static CardDefinition ParseEquipmentToken(string what)
        {
            var match = EquipmentToken.Match(what);
            if (!match.Success) return null;
            var quote = match.Groups["quote"].Value.Replace('\'', '"').TrimEnd('.', ',');
            var token = Tokens.Thing(match.Groups["name"].Value, match.Groups["legendary"].Success ? "Token Legendary Artifact — Equipment" : "Token Artifact — Equipment", $"{(match.Groups["keyword"].Success ? UpperFirst(match.Groups["keyword"].Value) + "\n" : "")}{quote}{(quote.EndsWith("\"", StringComparison.Ordinal) ? "" : ".")}\nEquip {match.Groups["cost"].Value}");
            return CardCharacteristics.Of(token, 0).Behavior.UnimplementedLines.Count == 0 ? token : null;
        }

        // ---------------------------------------------------------------- What a player does

        private static readonly Rule[] SentencePlayerRules =
        {
            new Rule(@"(?:(?<discard>discard) half the cards in (?:their|your) hand|sacrifice half the (?<what>[^,]+?) (?:they|you) control(?: of their choice)?), rounded (?<how>up|down)", (p, m) =>
            {
                var filter = m.Groups["discard"].Success ? null : p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null && !m.Groups["discard"].Success) return null;
                var (who, isUp) = (p._who, m.Groups["how"].Value.Equals("up", StringComparison.OrdinalIgnoreCase));
                return NearScripts.LoseHalf(who, filter, isUp);
            })
        };

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex TwoLengths = new Regex(@"^(?<cards>[^"",]+?) (?<one>(?:gains?|gets?|becomes?) [^""]+? until end of turn) and (?<two>(?:can't be blocked|can't block|attacks?|must be blocked) this turn(?: if able)?)$", Options);
        private static readonly Regex GainsAbilities = new Regex(@"^(?<cards>[^"",]+?) (?:gets? (?<p>[+-](?:\d+|X))/(?<t>[+-](?:\d+|X)) and )?gains? (?<keywords>[a-z0-9, ]+?) until (?<when>end of turn|your next turn)$", Options);
        private static readonly Regex AddSame = new Regex(@"^add (?<n>six|seven|eight|nine|ten) (?<mana>\{[WUBRGC]\})$", Options);
        private static readonly Regex RemovesCounters = new Regex(@"^remove (?<n>a|any number of) counters? from (?<cards>(?:target|an?) [^,.]+)$", Options);
        private static readonly Regex BecomesColor = new Regex("^(?<cards>.+?) becomes the color of your choice until end of turn$", Options);
        private static readonly Regex OwnerOfTarget = new Regex("^(?<cards>target [^',]+?)'s (?<who>owner|controller) (?<does>.+)$", Options);
        private static readonly Regex CopiesExiled = new Regex("^for each (?<cards>[^,]+ you own in exile[^,]*), create a tapped and attacking token that's a copy of it$", Options);
        private static readonly Regex OwnerPutsIt = new Regex(@"^its owner puts (?:it|that card|~) (?:on (?<either>(?:their choice of )?the top or bottom)|(?<bottom>on the bottom)|(?<top>on (?:the )?top)) of their library$", Options);
        private static readonly Regex GainBasics = new Regex("^(?<cards>.+?) gains? all basic land types until end of turn$", Options);
        private static readonly Regex GroupStaysTapped = new Regex("^(?:each (?<one>[^,]+?) doesn't|(?<all>(?!they |those |it )[^,]*?s(?: [^,]*)?) don't) untap during (?:its|their) controller(?:'s|s') next untap steps?$", Options);
        private static readonly Regex ChoosesToKeep = new Regex(@"^search your library for (?:up to )?two (?<what>[^.,]+?) cards(?:, reveal (?:them|those cards))?, put one into your hand and the other into your graveyard, then shuffle$", Options);

        private static readonly Regex TradesLife = new Regex("^exchange life totals with (?<who>target opponent|target player|that player)$", Options);
        private static readonly Regex HurtsItself = new Regex("^each (?<what>[^,]*?creature[^,]*?) deals damage to itself equal to its power$", Options);
        private static readonly Regex GraveyardOf = new Regex("^exile (?<who>target opponent|that player|defending player)'s graveyard$", Options);
        private static readonly Regex AttachAll = new Regex("^attach any number of (?<what>Equipment you control|Auras and Equipment you control) to (?<cards>.+)$", Options);
        private static readonly Regex TheirsStayTapped = new Regex("^(?<cards>[^,]+?) (?<who>target (?:opponent|player)) controls don't untap during (?:that player's|their controller's) next untap step$", Options);
        private static readonly Regex ThatDeals = new Regex("^that creature (?<deals>deals .+)$", Options);

        private Effect ParseNearSentence(string text)
        {
            if ((ParseNewSetSentence(text) ?? ParseMeldClause(text) ?? Try(() => ParseOwnerAndOthers(text)) ?? Try(() => ParsePlainSentence(text)) ?? Try(() => ParsePlainFamilySentence(text)) ?? Try(() => ParseBroadSentence(text)) ?? Try(() => ParseRemainingSentence(text)) ?? Try(() => ParseSceneSentence(text)) ?? Try(() => ParseSharedSentence(text)) ?? Try(() => ParseMiddleSentence(text)) ?? Try(() => ParseLastSentence(text)) ?? Try(() => ParseLastTextSentence(text)) ?? (_isSeldom ? Apply(MoreMiddleSentences, text) ?? Apply(LateMiddleSentences, text) ?? Apply(LastMiddleSentences, text) ?? Apply(RareRuleSentences, text) ?? Apply(RareKeywordSentences, text) ?? Apply(OldFamilySentences, text) ?? Apply(ExtractionSentences, text) ?? Apply(AbilityWordSentences, text) ?? Apply(AssimilationSentences, text) ?? Apply(BandSentences, text) ?? Apply(GivenKeywordSentences, text) ?? Apply(LastMiddleCastingSentences, text) ?? Apply(LastMiddleStackSentences, text) ?? Apply(LastMiddleSingleSentences, text) ?? Try(() => ParseSeldomSentence(text)) : null)) is Effect early) return early;
            var other = TradesLife.Match(text);
            if (other.Success)
            {
                var who = ParsePlayers(other.Groups["who"].Value);
                return who == null ? null : new Act(c => NearScripts.TradeLife(c, c.Controller, who.Find(c).FirstOrDefault()));
            }
            other = HurtsItself.Match(text);
            if (other.Success)
            {
                var filter = ParsePermanents(other.Groups["what"].Value);
                return filter == null ? null : new Act(c =>
                {
                    c.Game.DealDamage(filter.FindIn(ZoneType.Battlefield, c).Select(card => (card.InstanceId, GameTarget.Card(card.InstanceId), card.Power)).ToList());
                });
            }
            other = GraveyardOf.Match(text);
            if (other.Success)
            {
                var who = ParsePlayers(other.Groups["who"].Value);
                return who == null ? null : new ExilePermanent(_scope.Mention(new CardSet("that graveyard", c => who.Find(c).SelectMany(p => p.Graveyard).ToList())));
            }
            other = AttachAll.Match(text);
            if (other.Success)
            {
                var filter = ParsePermanents(other.Groups["what"].Value);
                return filter == null ? null : On(other, c => new Script(x => NearScripts.AttachAny(x, filter, c)));
            }
            other = TheirsStayTapped.Match(text);
            if (other.Success)
            {
                // It changes the rules and not these permanents, so it is also about the ones that come later (611.2c).
                var filter = ParsePermanents(other.Groups["cards"].Value);
                var who = filter == null ? null : ParsePlayers(other.Groups["who"].Value);
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) c.Game.SkipNextUntap(player.PlayerId, card => filter.Matches(card, c));
                });
            }
            other = ThatDeals.Match(text);
            if (other.Success && _scope.That != null && _scope.That.Text == _scope.It?.Text) return ParseClause("it " + other.Groups["deals"].Value);
            if (text.Equals("double your life total", StringComparison.OrdinalIgnoreCase)) return new Act(c => c.Game.ChangeLife(c.ControllerId, c.Controller.Life));
            if (text.Equals("its controller sacrifices it", StringComparison.OrdinalIgnoreCase) && _scope.It is CardSet it) return new Sacrifice(it) { IsByTheirControllers = true };

            var match = TwoLengths.Match(text);
            if (match.Success)
            {
                var first = ParseClause($"{match.Groups["cards"].Value} {match.Groups["one"].Value}");
                if (first == null) return null;
                // The same target is meant, and not one more.
                var who = IsTargeting(match.Groups["cards"].Value) ? match.Groups["cards"].Value.StartsWith("target", StringComparison.OrdinalIgnoreCase) ? "it" : null : match.Groups["cards"].Value;
                var second = who == null ? null : ParseClause($"{who} {match.Groups["two"].Value}");
                return second == null ? null : new Sequence(first, second);
            }
            match = GainsAbilities.Match(text);
            var change = new Modification();
            // Plain keywords are read elsewhere. These are abilities of their own, such as "gains haste and myriad".
            if (match.Success && ParseKeywords(match.Groups["keywords"].Value) == null && GrantKeywords(match.Groups["keywords"].Value, change)) return On(match, c =>
            {
                var (power, toughness) = match.Groups["p"].Success ? (ParseBonus(match.Groups["p"].Value), ParseBonus(match.Groups["t"].Value)) : (null, null);
                return new ChangeUntilEot(c, x => new Modification { Keywords = change.Keywords, Abilities = change.Abilities, Power = power?.Evaluate(x), Toughness = toughness?.Evaluate(x) })
                {
                    Duration = match.Groups["when"].Value.StartsWith("your", StringComparison.OrdinalIgnoreCase) ? Duration.UntilYourNextTurn : Duration.EndOfTurn
                };
            }, allowGroups: true);
            match = AddSame.Match(text);
            if (match.Success) return ParseClause("add " + string.Concat(Enumerable.Repeat(match.Groups["mana"].Value, ParseWord(match.Groups["n"].Value.ToLowerInvariant()))));
            match = RemovesCounters.Match(text);
            if (match.Success)
            {
                var isAny = match.Groups["n"].Value.Length > 1;
                return On(match, c => new RemoveUpTo(c, isAny ? int.MaxValue : 1) { IsExact = !isAny });
            }
            match = BecomesColor.Match(text);
            if (match.Success) return On(match, c => new Script(x => NearScripts.BecomeColor(x, c)));
            match = OwnerOfTarget.Match(text);
            if (match.Success)
            {
                var target = ParseCards(match.Groups["cards"].Value);
                if (target == null) return null;
                _scope.Mention(target);
                return ParseClause($"its {match.Groups["who"].Value} {match.Groups["does"].Value}");
            }
            match = CopiesExiled.Match(text);
            if (match.Success && IsYou)
            {
                if (!(ParseOwnExiled(match.Groups["cards"].Value) is Func<EffectContext, IEnumerable<CardInstance>> find)) return null;
                var copies = new CreateTokenCopy(new CardSet(match.Groups["cards"].Value, c => find(c).ToList()), 1) { IsTapped = true };
                _scope.Mention(CardSet.Selected);
                return new Sequence(copies, new JoinAttack(CardSet.Selected));
            }
            match = OwnerPutsIt.Match(text);
            if (match.Success)
            {
                if (_scope.It is not CardSet one) return null;
                var before = _scope.Copy();
                var top = ParseClause("put it on top of its owner's library");
                _scope = before;
                var bottom = ParseClause("put it on the bottom of its owner's library");
                if (top == null || bottom == null) return null;
                return match.Groups["top"].Success ? top : match.Groups["bottom"].Success ? bottom
                    : new AskPlayer(PlayerSet.OwnerOf(one), new Question("Where in your library does <0> go?", ("it", (c, _) => NameAll(one, c))), top, bottom) { Answers = ("On top", "On the bottom") };
            }
            match = GainBasics.Match(text);
            if (match.Success) return On(match, c => new ChangeUntilEot(c, _ => new Modification { AddTypes = BasicLandTypes }), allowGroups: true);
            match = GroupStaysTapped.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["one"].Success ? match.Groups["one"].Value : match.Groups["all"].Value);
                return filter == null ? null : new SkipUntap(CardSet.All(filter));
            }
            match = ChoosesToKeep.Match(text);
            if (!match.Success) return null;
            var kept = ParsePileCards(match.Groups["what"].Value + " card");
            return kept == null ? null : new SearchLibrary(kept, ZoneType.Hand, ZoneType.Graveyard);
        }
    }
}

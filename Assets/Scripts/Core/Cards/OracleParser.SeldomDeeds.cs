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
    // The second round of wordings that only seldom played cards have: sentences that decide between two results, that say
    // more about cards which were chosen, tapped, milled or created just before, and that change what the next spell costs.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] DeedRewords = new[]
        {
            (@"\bconvert (~|it\b)", "transform $1"),
            (@"\bgets an additional ([+-]\d+/[+-]\d+)", "gets $1"),
            (@"\bget an additional ([+-]\d+/[+-]\d+)", "get $1"),
            (@"\bput another (\+1/\+1|[a-z]+) counter on\b", "put a $1 counter on"),
            (@"\bThe token enters with (X|[a-z]+) (\+1/\+1 counters?) on it\b", "Put $1 $2 on it"),
            (@"\bexile the top ([a-z]+) cards instead\.", "exile the top $1 cards of your library instead."),
            (@"\b(put target [^.]+? from an opponent's graveyard onto the battlefield[^.]*)\. Then that player (mills)\b", "$1. Then its owner $2"),
            (@"\b(Bolster \d+)\. The chosen creature\b", "$1. That creature"),
            (@"\b(any number of [a-z]+(?:, [a-z]+)*), and/or ([a-z]+)\b", "$1, and $2")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex IsNotNow = new Regex("^(?<what>~|it|that [a-z]+) (?:isn't|is not) (?<rest>an? .+)$", Options);
        private static readonly Regex HadAsCast = new Regex("^you controlled (?<what>an? .+) as you cast ~$", Options);
        private static readonly Regex AttacksOpponent = new Regex("^(?<what>it|~|that creature)(?:'s| is) attacking one of your opponents$", Options);
        private static readonly Regex IsOneOfKinds = new Regex("^(?:(?<what>it|that [a-z]+)(?:'s| is)) (?<kinds>an? [A-Z][a-z]+(?:, (?:or )?(?:an? )?[A-Z][a-z]+)+)(?: [a-z]+)*$", Options);

        private Condition ParseDeedCondition(string text)
        {
            var match = IsNotNow.Match(text);
            if (match.Success) return ParseCondition($"{match.Groups["what"].Value}{(match.Groups["what"].Value.Equals("it", StringComparison.OrdinalIgnoreCase) ? "'s" : " is")} {match.Groups["rest"].Value}")?.Not;
            match = HadAsCast.Match(text);
            if (match.Success)
            {
                var condition = _isSpell ? ParseCondition("you control " + match.Groups["what"].Value) : null;
                var known = condition == null ? null : NoteAsCast(new Amount(text, c => condition.IsMet(c) ? 1 : 0));
                return known == null ? null : new Condition(text, c => known.Evaluate(c) > 0);
            }
            match = AttacksOpponent.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value);
                return cards == null ? null : new Condition(text, c => cards.Find(c).Any(o => o.AttackTarget.PlayerId is int id && id != c.ControllerId));
            }
            match = IsOneOfKinds.Match(text);
            if (match.Success)
            {
                var cards = FindMeant(match.Groups["what"].Value);
                var kinds = Regex.Matches(match.Groups["kinds"].Value, "[A-Z][a-z]+").Cast<Match>().Select(k => ParseType(k.Value)).ToList();
                return cards == null || kinds.Contains(null) ? null : new Condition(text, c => cards.Recall(c).Any(o => kinds.Any(k => c.Remember(o).Looks.HasType(k))));
            }
            return null;
        }

        /// <summary>What was true or how many there were when the spell was cast. A copy of the spell was not cast.</summary>
        private Amount NoteAsCast(Amount amount)
        {
            var place = _behavior.AsCast.Count;
            _behavior.AsCast.Add(amount);
            return new Amount(amount.Text, c => c.Item != null && c.Item.AsCast.Count > place ? c.Item.AsCast[place] : 0);
        }

        // ---------------------------------------------------------------- Amounts

        private static readonly Regex GreatestAsCast = new Regex("^(?<what>the greatest (?:power|toughness|mana value) among [a-z ]+? you control)led as you cast ~$", Options);

        private static readonly Regex OfThatEvent = new Regex("^(?:that amount|the amount of life you (?:gained|lost))$", Options);
        private static readonly Regex OfYourSacrificed = new Regex("^the toughness of the creature you sacrificed this way$", Options);
        private static readonly Regex OfExiledSpell = new Regex("^that spell's mana value$", Options);
        private static readonly Regex AmongThem = new Regex("^the (?:greatest|highest) (?<stat>power|toughness|mana value) among them$", Options);
        private static readonly Regex PowersApart = new Regex("^the difference between the chosen creatures' powers$", Options);
        private static readonly Regex OfGoaded = new Regex("^the total power of creatures goaded this way$", Options);
        private static readonly Regex CountersRemoved = new Regex("^the number of counters removed this way$", Options);

        private Amount ParseDeedAmount(string text)
        {
            if (PowersApart.IsMatch(text) && _scope.Chosen is CardSet chosen)
            {
                return new Amount(text, c =>
                {
                    var powers = chosen.Find(c).Select(o => o.Power).ToList();
                    return powers.Count < 2 ? 0 : powers.Max() - powers.Min();
                });
            }
            if (OfThatEvent.IsMatch(text)) return _scope.ThatMuch;
            if (OfYourSacrificed.IsMatch(text)) return new Amount(text, c => c.MovedCards.Where(o => o.From == ZoneType.Battlefield && o.To == ZoneType.Graveyard && o.Card.ControllerId == c.ControllerId).Sum(o => o.Card.Toughness));
            if (OfExiledSpell.IsMatch(text) && _isSpell && _scope.That == null) return new Amount(text, c => c.MovedCards.Where(o => o.From == ZoneType.Stack).Sum(o => o.Card.ManaValue));
            if (AmongThem.Match(text) is Match among && among.Success)
            {
                var stat = among.Groups["stat"].Value.ToLowerInvariant();
                return !((_scope.Those ?? _scope.That) is CardSet them) ? null : new Amount(text, c => them.Recall(c).Select(o => stat == "power" ? c.Remember(o).Power : stat == "toughness" ? c.Remember(o).Toughness : c.Remember(o).ManaValue).DefaultIfEmpty(0).Max());
            }
            if (OfGoaded.IsMatch(text)) return _scope.That is CardSet goaded ? new Amount(text, c => goaded.Find(c).Sum(o => o.Power)) : null;
            if (CountersRemoved.IsMatch(text)) return Amount.ThatMany;
            var asCast = GreatestAsCast.Match(text);
            if (asCast.Success && _isSpell) return ParseExpression(asCast.Groups["what"].Value) is Amount greatest ? NoteAsCast(greatest) : null;
            return null;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomDeeds =
        {
            new Rule(@"choose (?:(?<any>any number of)|exactly (?<n>two|three)) (?<what>(?!target)[A-Za-z ,]+?)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = p._scope.Chosen = CardSet.Selected;
                var n = m.Groups["any"].Success ? 0 : ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return new Script(c => SeldomDeed.Choose(c, filter, n));
            }),
            new Rule(@"(?<cards>they|those creatures|that creature|it|target creature[^,]*?) blocks? this turn if able", (p, m) =>
                p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Keywords = new[] { Keyword.MustBlock } }), allowGroups: true)),
            // "Exile target sorcery card from your graveyard and target sorcery card from an opponent's graveyard."
            new Rule(@"(?<verb>exile|destroy|tap|untap) (?<one>target [^,]+?) and (?<two>target [^,]+)", (p, m) =>
            {
                var one = p.ParseCards(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseCards(m.Groups["two"].Value);
                if (two == null) return null;
                var both = p._scope.Mention(new CardSet("both targets", c => one.Find(c).Concat(two.Find(c)).Distinct()));
                p._scope.Those = both;
                switch (m.Groups["verb"].Value.ToLowerInvariant())
                {
                    case "destroy": return p._scope.Destroyed = new DestroyPermanent(both);
                    case "tap": return new TapPermanent(both);
                    case "untap": return new UntapPermanent(both);
                    default: return new ExilePermanent(both);
                }
            }),
            new Rule(@"for each opponent, create (?<n>an?|[a-z]+) (?<token>[^"".]+? tokens?(?: with [a-z, ]+?)?) that attacks? that opponent this turn if able", (p, m) =>
            {
                var (n, token) = (ParseWord(Regex.Replace(m.Groups["n"].Value.ToLowerInvariant(), "^an?$", "one")), p.ParseTokenDefinition(m.Groups["token"].Value));
                if (n < 1 || token == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.Those = CardSet.Selected;
                return new Act(c => SeldomDeed.SendTokens(c, token(c), n));
            }),
            new Rule(@"you may reveal (?:it|that card) and (?<then>.+)", (p, m) =>
            {
                var card = p._scope.It ?? p._scope.That;
                var then = card == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new OptionalMay(m.Value.Substring("you may ".Length) + "?", new Sequence(new Act(c => c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", card.Find(c).Select(o => o.Name))}.")), then));
            }),
            new Rule(@"(?<does>.+?) unless its controller pays \{X\}\{X\}", (p, m) =>
            {
                var does = p.ParseSentence(m.Groups["does"].Value);
                var x = p.ParseNumber("X").Times(2);
                return does == null || p._scope.That == null && p._scope.Targets.Count == 0 ? null : p.ParsePlayers("its controller") is PlayerSet who ? new UnlessPays(who, c => Cost.OfMana("{" + Math.Max(0, x.Evaluate(c)) + "}"), does) : null;
            }),
            new Rule(@"you draw cards and lose life equal to (?<what>.+)", (p, m) =>
                p.ParseExpression(m.Groups["what"].Value) is Amount count ? new Script(c => SeldomDeed.DrawAndLose(c, count.Evaluate(c))) : null),
            new Rule(@"its controller amasses (?<type>[A-Z][a-z]+)s (?<n>#)", (p, m) =>
                p._scope.That is CardSet it ? p.With(m, n => new Amass(Subtypes.Find(m.Groups["type"].Value) ?? m.Groups["type"].Value, n) { Who = PlayerSet.ControllerOf(it) }) : null),
            new Rule(@"its controller incubates (?<n>#)", (p, m) =>
                (p._scope.That ?? p._scope.It) is CardSet it ? p.With(m, n => new Incubate(n) { Who = PlayerSet.ControllerOf(it) }) : null),
            new Rule(@"(?<cards>up to [a-z]+ target [^,.""]+?) connives?(?: (?<n>#))?", (p, m) =>
                p.On(m, cards => m.Groups["n"].Success ? p.With(m, n => new Connive(cards, n)) : new Connive(cards, 1), allowGroups: true)),
            // "If a source you control would deal noncombat damage to a permanent or player this turn, it deals that much damage plus X instead."
            new Rule(@"if a source(?<yours> you control)? would deal (?<kind>combat |noncombat )?damage to (?<to>a player or battle|a permanent or player|a player) this turn, it deals that much damage plus (?<n>#) instead", (p, m) => p.With(m, n => new Act(c =>
            {
                var rule = new RuleChange(RuleType.Damage)
                {
                    Cards = new CardFilter("source") { Side = m.Groups["yours"].Success ? Side.You : Side.Any }, Number = n.Evaluate(c), OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase),
                    OnlyNoncombat = m.Groups["kind"].Value.StartsWith("noncombat", StringComparison.OrdinalIgnoreCase), OnlyToPlayers = m.Groups["to"].Value.EndsWith("a player", StringComparison.OrdinalIgnoreCase)
                };
                if (m.Groups["to"].Value.EndsWith("battle", StringComparison.OrdinalIgnoreCase)) (rule.HarmedCards, rule.IncludesPlayer) = (new CardFilter("battle", "Battle"), true);
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = rule }, Duration.EndOfTurn);
            }))),
            new Rule(@"(?<cards>.+?) can't be blocked by (?<who>[^,.""]+?) this turn", (p, m) =>
            {
                var rules = p.ParseStaticRules($"Creatures can't be blocked by {m.Groups["who"].Value}.");
                var keywords = rules?.SelectMany(r => r.Change?.Keywords ?? Array.Empty<string>()).ToArray();
                return rules == null || rules.Any(r => r.Rule != null || r.Change == null) || keywords.Length == 0 ? null : p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Keywords = keywords }));
            }),
            new Rule(@"(?<from>~|it) deals damage equal to (?<n>[^,]+?) to (?<one>target [^,]+?) and that much damage to (?<two>up to one target [^,]+|target [^,]+)", (p, m) =>
            {
                var n = p.ParseExpression(m.Groups["n"].Value);
                var one = n == null || p._scope.It?.Text != CardSet.Source.Text && m.Groups["from"].Value != "~" ? null : p.ParseDamage(n, m.Groups["one"].Value);
                var two = one == null ? null : p.ParseDamage(n, m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule(@"remove any number of counters from among permanents on the battlefield", (p, m) => new Script(c => SeldomDeed.RemoveAnywhere(c))),
            new Rule(@"distribute (?<n>[a-z]+|that many) (?<type>\+1/\+1|[a-z]+) counters among any number of (?<what>(?!target)[a-z ]+)", (p, m) =>
            {
                var (n, filter) = (m.Groups["n"].Value == "X" ? p.ParseNumber("X") : m.Groups["n"].Value.Equals("that many", StringComparison.OrdinalIgnoreCase) ? p._scope.ThatMuch : ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int number && number > 0 ? number : (Amount)null, p.ParsePermanents(m.Groups["what"].Value));
                return n == null || filter == null ? null : new Script(c => SeldomDeed.Distribute(c, filter, m.Groups["type"].Value.ToLowerInvariant(), n));
            }),
            new Rule(@"(?<cards>.+?) loses all landwalk abilities until end of turn", (p, m) =>
                p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { RemoveKeywords = Landwalks }))),
            new Rule(@"(?<cards>target .+?) loses (?<one>[a-z ]+?) or (?<two>[a-z ]+?) until end of turn", (p, m) =>
            {
                var (one, two) = (ParseKeywords(m.Groups["one"].Value), ParseKeywords(m.Groups["two"].Value));
                return one == null || two == null ? null : p.On(m, cards =>
                {
                    Effect Without(string[] keywords) => new ChangeUntilEot(cards, _ => new Modification { RemoveKeywords = keywords });
                    return new ModalChoice(PlayerSet.You, ("It loses " + m.Groups["one"].Value, Without(one)), ("It loses " + m.Groups["two"].Value, Without(two)));
                });
            }),
            // "The next instant or sorcery spell you cast this turn costs {X} less to cast, where X is ..."
            new Rule(@"the next (?<what>[a-z, -]*?spell) you cast this turn costs \{(?<n>\d+|X)\} less to cast(?:, where X is (?<x>.+)| for each (?<each>.+))?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var amount = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value.Trim()) : m.Groups["each"].Success ? p.ParseCount(m.Groups["each"].Value) : p.ParseNumber(m.Groups["n"].Value);
                return spells == null || amount == null || (m.Groups["each"].Success && m.Groups["n"].Value != "1") ? null : new Act(c => SeldomDeed.MakeNextCheaper(c, m.Value, spells.Value.Filter, amount.Evaluate(c)));
            }),
            new Rule(@"spells you cast this turn that are (?<colors>[a-z/ ]+) cost \{X\} less to cast", (p, m) =>
            {
                var colors = Regex.Split(m.Groups["colors"].Value, " and/or | or ", Options).Select(ParseColor).ToList();
                if (colors.Contains(null)) return null;
                var x = p.ParseNumber("X");
                return new Act(c =>
                {
                    var spells = new CardFilter(m.Groups["colors"].Value + " spell") { Where = (card, _) => colors.Any(o => card.Effective.Colors.Contains(o.Value)) };
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { CostChange = new CostChange(spells, Side.You, ManaCost.Parse("{" + Math.Max(0, x.Evaluate(c)) + "}")) }, Duration.EndOfTurn);
                });
            }),
            new Rule(@"for each card you put on top of your library, (?<does>.+)", (p, m) =>
                p.ParseSentence(m.Groups["does"].Value) is Effect does ? new Script(c => SeldomDeed.ForEachKept(c, does)) : null),
            new Rule(@"transform any number of (?<what>[A-Za-z ]+)", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? new Script(c => SeldomDeed.TransformAny(c, filter)) : null),
            // The same with "unless" and with "then" between two parts that are understood by themselves.
            new Rule(@"(?<does>.+?) unless (?<if>.+)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var does = condition == null ? null : p.ParseSentence(m.Groups["does"].Value);
                return does == null ? null : new Conditional(condition.Not, does);
            }),
            new Rule(@"(?<one>[^""]+?), then (?<two>[^""]+)", (p, m) =>
            {
                var one = p.ParseSentence(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseSentence(m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            })
        };

        private static readonly string[] Landwalks = { "Plainswalk", "Islandwalk", "Swampwalk", "Mountainwalk", "Forestwalk", "Desertwalk", Keyword.NonbasicLandwalk };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Regex OneOfToken = new Regex(@"^create (?<n>an?|one|two|three) (?<token>.+?)(?<more> and you gain \d+ life)?$", Options);

        private static readonly Rule[] SeldomDeedPassages =
        {
            // "Create a token. If the creature had power 4 or greater, create two of those tokens instead."
            new Rule(@"(?<first>create (?:an?|one|two|three) (?:[^""]|""[^""]+"")+?)\.? If (?<if>[^.,]+(?:, [A-Z][a-z]+)*(?:, or [A-Z][a-z]+)?), (?:instead )?create (?<n>[a-z]+|X) of those tokens(?<also> and [^.]+?)?(?: instead)?\.(?<rest>.*)", (p, m) =>
            {
                var made = OneOfToken.Match(m.Groups["first"].Value);
                if (!made.Success) return null;
                var before = p._scope.Copy();
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (first == null) return null;
                var after = p._scope;
                p._scope = before.Copy();
                // The target of the first half is the one of the second, and "that creature" of the condition.
                p._scope.Targets = after.Targets;
                if (after.Targets.Count > before.Targets.Count) p._scope.It = p._scope.That = CardSet.Target(after.Targets.Count - 1);
                var condition = p.ParseCondition(m.Groups["if"].Value);
                if (condition == null) return null;
                p._scope.It = p._scope.That;
                var token = Regex.Replace(Regex.Replace(made.Groups["token"].Value, @"\btoken that's a copy of (?:another )?target [^,]+", "tokens that are copies of that creature", Options), @"\btoken\b", "tokens", Options);
                var then = p.ParseSentence($"create {m.Groups["n"].Value} {token}{m.Groups["also"].Value}");
                if (then == null || p._scope.Targets.Count != after.Targets.Count) return null;
                p._scope = after;
                return p.Then(m, new Conditional(condition, then, first));
            }),
            new Rule(@"Choose (?<one>target creature you control) and (?<two>target creature [^.]+?)\. (?<then>.+)", (p, m) =>
            {
                var one = p.ParseCards(m.Groups["one"].Value);
                var two = one == null ? null : p.ParseCards(m.Groups["two"].Value);
                if (two == null) return null;
                var fights = Regex.Match(m.Groups["then"].Value, @"^(?<before>.*?)(?:Then )?those creatures fight each other\.$", Options);
                p._scope.Mention(one);
                p._scope.Those = new CardSet("both creatures", c => one.Find(c).Concat(two.Find(c)));
                var text = Regex.Replace(fights.Success ? fights.Groups["before"].Value.Trim() : m.Groups["then"].Value, @"\bthe creature you control\b", "it", Options);
                var before = text.Length == 0 ? new Sequence() : p.ParseEffect(text);
                return before == null ? null : fights.Success ? new Sequence(before, new Fight(one, two)) : before;
            }),
            // "You may sacrifice two Foods. If you do, create a Giant. Otherwise, create three Food tokens."
            new Rule(@"You may (?<cost>(?:pay|sacrifice|discard|exile|return|tap|remove) [^.]+)\. If you do, (?<then>[^.]+)\. (?:Otherwise|If you don't), (?<else>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var cost = p.ParseCost(m.Groups["cost"].Value);
                if (cost == null || cost.HasX) return null;
                var (it, that, targets) = (p._scope.It, p._scope.That, p._scope.Targets.Count);
                if (cost.Sacrifice != null) p._scope.Mention(cost.SacrificeCount == 1 ? p._scope.Sacrificed = CardSet.Sacrificed : null);
                var then = p.ParseSentence(m.Groups["then"].Value);
                (p._scope.It, p._scope.That) = (it, that);
                var otherwise = then == null ? null : p.ParseSentence(m.Groups["else"].Value);
                if (otherwise == null || p._scope.Targets.Count != targets) return null;
                var question = Wording.Capitalize(m.Groups["cost"].Value) + "?";
                return p.Then(m, new Script(c => SeldomDeed.PayOr(c, cost, question, then, otherwise)));
            }),
            // "Sacrifice this. If you do, each of that player's opponents draws three cards."
            new Rule(@"(?<first>(?:sacrifice|exile|tap|untap|discard|return|destroy|remove|put) [^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var then = first == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Script(c => MiddleScripts.IfDone(c, first, then)));
            }),
            new Rule(@"You may exile (?<what>an? [^.]+? card(?: [^.]+?)?) from your hand\. If you do, it becomes plotted\.", (p, m) =>
                p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options)) is CardFilter filter ? new Script(c => SeldomDeed.PlotOne(c, filter)) : null),
            new Rule(@"Counter (?<what>target (?:[a-z]+ )*?spell)\. If (?<kinds>an? [a-z ]+?) spell is countered this way, put that card onto the battlefield under your control instead of into its owner's graveyard\.", (p, m) =>
            {
                var (target, kinds) = (p.AddStackTarget(m.Groups["what"].Value), p.ParseSpells(Regex.Replace(m.Groups["kinds"].Value, "^an? ", "", Options) + " spell"));
                return target < 0 || kinds == null ? null : new Script(c => SeldomDeed.CounterAndKeep(c, target, kinds.Value.Filter));
            }),
            new Rule(@"If (?<if>~ was kicked), untap all (?<what>[A-Z][a-z]+) put onto the battlefield this way\. They become (?<look>[^.]+? creatures(?: with [a-z, ]+?)?) that are still lands\.", (p, m) =>
            {
                var (condition, those) = (p.ParseCondition(m.Groups["if"].Value), new CardSet("those lands", c => c.MovedCards.Where(o => o.To == ZoneType.Battlefield).Select(o => c.State.GetCard(o.Card.CardId))));
                if (condition == null) return null;
                p._scope.Mention(those);
                p._scope.Those = those;
                p._scope.StaysWhatItWas = true;
                var look = p.ParseBecoming("They become " + m.Groups["look"].Value);
                p._scope.StaysWhatItWas = false;
                return look == null ? null : new Conditional(condition, new Sequence(new UntapPermanent(those), look));
            }),
            // "Search your library for a Plains card. If target opponent controls more lands than you, you may search for another."
            new Rule(@"Search your library for an? (?<what>[A-Za-z ]+?) card\. If target opponent controls more lands than you, you may search your library for an additional \k<what> card\. Reveal (?:those cards|them), put them into your hand, then shuffle\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                var one = p.ParseEffect($"Search your library for a {m.Groups["what"].Value} card, reveal it, put it into your hand, then shuffle.");
                var two = one == null ? null : p.ParseEffect($"Search your library for up to two {m.Groups["what"].Value} cards, reveal them, put them into your hand, then shuffle.");
                int Lands(PlayerState player) => player.Battlefield.Count(o => o.Effective.HasType("Land"));
                return two == null ? null : new Conditional(new Condition("that opponent controls more lands than you", c => who.Find(c).Any(o => Lands(o) > Lands(c.Controller))), two, one);
            }),
            new Rule(@"Search your library for (?<one>[^.,]+? card)\. If (?<if>[^.,]+), instead search your library for (?<two>[^.,]+? card)\. Reveal that card, put it into your hand, then shuffle\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var ways = condition == null ? null : new[] { "one", "two" }.Select(g => p.ParseEffect($"Search your library for {m.Groups[g].Value}, reveal it, put it into your hand, then shuffle.")).ToArray();
                return ways == null || ways.Contains(null) ? null : new Conditional(condition, ways[1], ways[0]);
            }),
            new Rule(@"(?<mill>Mill (?:#) cards)\. Then put (?<n>an?|up to two|two) (?<what>[^.]+?)(?: cards?)? from among them (?<to>into your hand|onto the battlefield(?<tapped> tapped)?)\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card") ?? p.ParseOneOfKinds(m.Groups["what"].Value);
                var mill = filter == null ? null : p.ParseSentence(m.Groups["mill"].Value);
                if (mill == null) return null;
                p._scope.Mention(CardSet.Selected);
                var (n, toHand, isTapped) = (m.Groups["n"].Value.EndsWith("two", StringComparison.OrdinalIgnoreCase) ? 2 : 1, m.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), m.Groups["tapped"].Success);
                return p.Then(m, new Sequence(mill, new Script(c => SeldomDeed.TakeBuried(c, filter, n, m.Groups["n"].Value.StartsWith("up", StringComparison.OrdinalIgnoreCase), toHand, isTapped))));
            })
        };

        /// <summary>"Instant, sorcery, or Faerie", where the words are of different kinds.</summary>
        private CardFilter ParseOneOfKinds(string text)
        {
            var types = Regex.Split(text, ", or |, and/or |, | and/or | or ", Options).Select(ParseType).ToList();
            return types.Count < 2 || types.Contains(null) ? null : new CardFilter(text) { Where = (card, _) => types.Any(card.Effective.HasType) };
        }
    }
}

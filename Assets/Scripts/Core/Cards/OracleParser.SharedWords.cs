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
    // Wordings that several of the less often played cards share: tables of die rolls with an open end, abilities that any player may
    // activate, spells that cannot be cast, taxes on attacks, searches for one card of each kind, and effects that a player can avoid.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] SharedRewords = new[]
        {
            (@"\bunless its controller pays \{1\} for each ([^.]+)\.", "unless its controller pays {X}, where X is the number of $1."),
            (@"^(Noncreature spells|[A-Z][a-z]+ spells) with ([^.]+) can't be cast\.$", "Players can't cast $1 with $2."),
            (@"^Until end of turn, (target player|target opponent) can't cast ([a-z ]*spells), and that player can't activate abilities that aren't mana abilities\.", "$1 can't cast $2 this turn. That player can't activate abilities that aren't mana abilities this turn."),
            (@", then roll a d20\.\n", ". Roll a d20.\n"),
            (@"\bRoll a d20 and add ([^.\n]+)\.\n", "Roll a d20, plus $1.\n"),
            (@"^Creature cards in graveyards can't enter(?: the battlefield)?\.", "Creature cards that are in graveyards can't enter."),
            (@"^You may cast the first creature spell you cast each turn as though it had flash\.$", "You may cast your first creature spell each turn as though it had flash."),
            (@"^(The first creature spell you cast each turn costs \{\d+\} less to cast) and can be cast as though it had flash\.$", "$1. You may cast your first creature spell each turn as though it had flash."),
            (@"\bhalf their life, then discards half the cards in their hand, then sacrifices half the (creatures|permanents) they control of their choice\. Round (up|down) each time\.",
                "half their life, rounded $2. Each player discards half the cards in their hand, rounded $2. Each player sacrifices half the $1 they control, rounded $2."),
            (@"\band put one onto the battlefield tapped and the rest into your hand\. Then shuffle\.", "put one onto the battlefield tapped and the other into your hand, then shuffle."),
            (@"^Until end of turn, (target creature [^,.]*?)(?: gets \+0/\+0 and)? assigns combat damage equal to its toughness rather than its power\.", "$1 assigns combat damage equal to its toughness rather than its power this turn."),
            (@"\bSearch your library for (an? [^.,]+? card), (an? [^.,]+? card), and (an? [^.,]+? card)\. (Reveal|Put) those cards", "Search your library for $1, $2, $3. $4 those cards"),
            (@"\bSearch your library for (an? [^.,]+? card), (an? [^.,]+? card), (an? [^.,]+? card), (an? [^.,]+? card), and (an? [^.,]+? card)\. (Reveal|Put) those cards", "Search your library for $1, $2, $3, $4, $5. $6 those cards")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Who may activate it, and how often

        private static readonly Regex AnyoneActivates = new Regex(@" (?:Any player|(?<only>Only your opponents)) may activate this ability(?: and (?<when>only as a sorcery))?\.", Options);
        private static readonly Regex OnlyOnceEver = new Regex(@" Activate only once\.", Options);

        private static readonly Regex PaysToIgnore = new Regex(@"^(?<rule>Players can't .+)\. Any player may pay (?<cost>(?:\{[^}]+\})+) for that player to ignore this effect until end of turn\.$", Options);

        private bool TrySharedLine(string line)
        {
            var match = PaysToIgnore.Match(line);
            if (!match.Success) return false;
            var start = _behavior.Statics.Count;
            if (!TryStatic(match.Groups["rule"].Value + ".")) return false;
            foreach (var rule in _behavior.Statics.Skip(start)) rule.Rule.CanBeIgnored = true;
            _behavior.Activated.Add(new ActivatedAbility(line, Cost.OfMana(match.Groups["cost"].Value), new Mode("Ignore this effect until end of turn", new Act(c => c.Source.UseOncePerTurn(RuleChange.IgnoreKey(c.ControllerId)))))
            {
                IsSpecialAction = true, IsForOthers = true, Condition = new Condition("you don't ignore it already", c => !c.Source.WasUsedThisTurn(RuleChange.IgnoreKey(c.ControllerId)))
            });
            return true;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] SharedStaticRules =
        {
            new StaticRule(@"creature cards that are in graveyards can't enter", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotEnterFromGraveyardOrLibrary) { Cards = new CardFilter("creature cards in graveyards") { Where = (card, _) => card.Zone == ZoneType.Graveyard && card.Face.IsCreature } })),
            new StaticRule(@"you may cast your first creature spell each turn as though it had flash", (p, m) => Only(m, new RuleChange(RuleType.CastAsThoughFlash)
            {
                Player = Side.You, Cards = new CardFilter("your first creature spell each turn", "Creature") { Where = (card, c) => !c.State.History.Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && (e.Snapshot?.Looks.HasType("Creature") ?? e.Card.IsCreature)) }
            })),
            new StaticRule(@"players can't cast (?<what>noncreature spells) with \{X\} in their mana costs", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = new CardFilter("noncreature spells with {X}") { NoneOf = new[] { "Creature" }, Where = (card, _) => card.Face.ManaCost.XCount > 0 } })),
            new StaticRule(@"players can't cast noncreature spells with mana value equal to the chosen number", (p, m) =>
                Only(m, new RuleChange(RuleType.CannotCast) { Player = Side.Any, Cards = new CardFilter("noncreature spells of the chosen number") { NoneOf = new[] { "Creature" }, Where = (card, c) => c.ChosenType == card.ManaValue.ToString() } })),
            new StaticRule(@"(?<cards>~|enchanted creature) can't be the targets? of (?:non(?<not>[a-z]+) )?spells(?: your opponents control)? or abilities(?: from non(?<same>[a-z]+) sources)? your opponents control", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["cards"].Value);
                var color = m.Groups["not"].Success ? ParseColor(m.Groups["not"].Value) : null;
                if (cards == null || m.Groups["not"].Value != m.Groups["same"].Value || (m.Groups["not"].Success && color == null)) return null;
                return Only(m, new RuleChange(RuleType.CannotBeTargeted)
                {
                    Player = Side.Opponent, Cards = cards, OtherCards = color == null ? null : new CardFilter("other sources") { Where = (card, _) => !card.Effective.Colors.Contains(color.Value) }
                });
            }),
            new StaticRule(@"(?:enchanted creature's controller may have it|for each (?<each>[^,]+?), you may have that creature|(?<one>~'s controller|you) may have ~) assign its combat damage as though it weren't blocked", (p, m) =>
            {
                var cards = m.Groups["each"].Success ? p.ParsePermanents(m.Groups["each"].Value) : p.ParseRuleCards(m.Groups["one"].Success ? "~" : "enchanted creature");
                return cards == null ? null : Only(m, new RuleChange(RuleType.DamageAsUnblocked) { Cards = cards });
            }),
            new StaticRule(@"spells you cast but don't own cost \{(?<n>\d+)\} less to cast", (p, m) => new[]
            {
                new StaticAbility(m.Value) { CostChange = new CostChange(new CardFilter("spells you don't own") { Where = (card, c) => card.OwnerId != c.ControllerId }, Side.You, ManaCost.Parse($"{{{m.Groups["n"].Value}}}")) }
            })
        };

        // ---------------------------------------------------------------- Conditions and kinds of cards

        private static readonly Regex WasBuried = new Regex("^(?<what>an? [^,]+?) was put into your graveyard from the battlefield this turn$", Options);

        private Condition ParseSharedCondition(string text)
        {
            var match = WasBuried.Match(text);
            var filter = match.Success ? ParsePermanents(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options)) : null;
            return filter == null || filter.Side != Side.Any ? null : new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.LeavesBattlefield && e.MovesTo == ZoneType.Graveyard && e.Card.OwnerId == c.ControllerId && filter.MatchesSnapshot(e.Snapshot, c)));
        }

        private static readonly Regex SharedQualifier = new Regex("^(?<noun>.+?) (?:with the same name as the (?<exiled>exiled card))$", Options);

        private static bool AddSharedQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = SharedQualifier.Match(text);
            if (!match.Success) return false;
            conditions.Add((card, c) => FindExiledWith(c.State, c.Source).Any(o => o.Zone == ZoneType.Exile && !o.IsFaceDown && o.Name == card.Name));
            text = match.Groups["noun"].Value;
            return true;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex LosesThird = new Regex("^(?<who>each player|each opponent|target player|target opponent) loses a third of their life, rounded up$", Options);
        private static readonly Regex HitsWithToughness = new Regex("^(?<cards>.+?) assigns? combat damage equal to (?:its|their) toughness rather than (?:its|their) power this turn$", Options);
        private static readonly Regex CannotBeStopped = new Regex("^(?<what>target [a-z ]*?spell) can't be countered$", Options);
        private static readonly Regex DamageForThisTurn = new Regex(@"^if (?<source>.+?) would deal (?<kind>.*?)damage(?<to> to .+?)? this turn, (?<then>it deals .+? instead)$", Options);
        private static readonly Regex MayHaveFight = new Regex("^you may have (?<who>enchanted creature|equipped creature|~) fight (?<whom>.+)$", Options);
        private static readonly Regex OnlyManaAbilities = new Regex("^(?<who>target player|target opponent|that player) can't activate abilities that aren't mana abilities this turn$", Options);
        private static readonly Regex OwnersCalls = new Regex("^~'s controller (?<does>.+)$", Options);

        private Effect ParseSharedSentence(string text)
        {
            var match = LosesThird.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new ForEachOwnAmount(who, (o, _) => (Math.Max(0, o.Life) + 2) / 3, (o, n) => new LoseLife(o, n));
            }
            match = HitsWithToughness.Match(text);
            if (match.Success)
            {
                return On(match, cards => new Act(c =>
                {
                    var those = Fixed(cards.Find(c), cards.Text);
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.DamageByToughness) { Cards = those } }, Duration.EndOfTurn);
                }), allowGroups: true);
            }
            match = CannotBeStopped.Match(text);
            if (match.Success)
            {
                var index = AddStackTarget(match.Groups["what"].Value);
                return index < 0 ? null : new Act(c =>
                {
                    if (!(StackTargets.Find(c, index) is StackItem item)) return;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.SpellsCannotBeCountered) { Player = Side.Any, Cards = Fixed(new[] { c.State.GetCard(item.SourceCardId) }, "that spell") } }, Duration.EndOfTurn);
                });
            }
            match = DamageForThisTurn.Match(text);
            if (match.Success) return ForThisTurn($"If {match.Groups["source"].Value} would deal {match.Groups["kind"].Value}damage{match.Groups["to"].Value}, {match.Groups["then"].Value}.");
            match = MayHaveFight.Match(text);
            if (match.Success)
            {
                var fight = ParseSentence($"{match.Groups["who"].Value} fights {match.Groups["whom"].Value}");
                return fight == null ? null : new OptionalMay($"Have {(match.Groups["who"].Value == "~" ? "~" : "the " + match.Groups["who"].Value)} fight?", fight);
            }
            match = OnlyManaAbilities.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new Act(c =>
                {
                    var ids = who.Find(c).Select(o => o.PlayerId).ToList();
                    if (ids.Count > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("A player can only activate mana abilities this turn.") { Rule = new RuleChange(RuleType.CannotActivate) { Player = Side.Any, OnlyPlayerIds = ids, AllowsMana = true } }, Duration.EndOfTurn);
                });
            }
            match = OwnersCalls.Match(text);
            if (match.Success)
            {
                var before = _scope.ThatPlayer;
                _scope.ThatPlayer = new PlayerSet("its controller", c => new[] { c.State.GetPlayer(c.IsSourceStillThere ? c.Source.ControllerId : c.Item.SourceSnapshot.ControllerId) });
                var does = ParseSentence("that player " + match.Groups["does"].Value);
                _scope.ThatPlayer = before;
                return does;
            }
            return null;
        }

        /// <summary>These cards, as long as they do not move.</summary>
        private static CardFilter Fixed(IEnumerable<CardInstance> cards, string text)
        {
            var those = cards.ToDictionary(o => o.InstanceId, o => o.ZoneChangeCount);
            return new CardFilter(text) { Where = (card, _) => those.TryGetValue(card.InstanceId, out var count) && count == card.ZoneChangeCount };
        }

        /// <summary>A sentence that a permanent could have too, as an effect until the end of the turn. Null if it is unknown.</summary>
        private Effect ForThisTurn(string line)
        {
            var start = _behavior.Statics.Count;
            var isKnown = TryStatic(line);
            var added = _behavior.Statics.Skip(start).ToList();
            _behavior.Statics.RemoveRange(start, added.Count);
            return isKnown && added.Count > 0 && added.All(s => s.Rule != null) ? new ChangeRules(added, Duration.EndOfTurn) : null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Regex OpenDieRow = new Regex(@"^(?<from>\d+)(?:(?<open>\+)|[—–-](?<to>\d+))? (?:\||—) (?<text>.+?)(?<again> You may roll again\.)?$", Options);

        private static readonly Rule[] SharedPassages =
        {
            new Rule(@"(?<before>[\s\S]+? )?Roll a (?:d(?<sides>\d+)|(?<six>six-sided die))(?:, plus (?<plus>[^.\n]+))?\.(?<table>\n[\s\S]+)", (p, m) =>
            {
                var before = m.Groups["before"].Success ? p.ParseEffect(m.Groups["before"].Value.Trim()) : null;
                var plus = m.Groups["plus"].Success ? p.ParseExpression(m.Groups["plus"].Value) : null;
                if ((before == null && m.Groups["before"].Success) || (plus == null && m.Groups["plus"].Success)) return null;
                var rows = new List<(int, int, Effect)>();
                var again = new HashSet<int>();
                foreach (var line in m.Groups["table"].Value.Trim().Split('\n'))
                {
                    var row = OpenDieRow.Match(line);
                    if (!row.Success) return null;
                    var (it, that, player) = (p._scope.It, p._scope.That, p._scope.ThatPlayer);
                    var effect = p.ParseEffect(row.Groups["text"].Value);
                    if (effect == null) return null;
                    (p._scope.It, p._scope.That, p._scope.ThatPlayer) = (it, that, player);
                    var from = int.Parse(row.Groups["from"].Value);
                    if (row.Groups["again"].Success) again.Add(from);
                    rows.Add((from, row.Groups["open"].Success ? int.MaxValue : row.Groups["to"].Success ? int.Parse(row.Groups["to"].Value) : from, effect));
                }
                var roll = new Script(c => SharedScripts.RollOnTable(c, m.Groups["six"].Success ? 6 : int.Parse(m.Groups["sides"].Value), plus, rows, again));
                return before == null ? (Effect)roll : new Sequence(before, roll);
            }),
            new Rule(@"(?:You may )?cast (?<what>an? [a-z ]*?spell) from your hand with mana value (?:equal to (?<exact>[^.]+?)|less than or equal to (?<most>[^.]+?)) without paying its mana cost\.(?: If you don't, (?<else>[^.]+)\.)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                var isExact = m.Groups["exact"].Success;
                var value = p.ParseExpression(m.Groups[isExact ? "exact" : "most"].Value);
                var otherwise = m.Groups["else"].Success ? p.ParseSentence(m.Groups["else"].Value) : null;
                if (spells == null || value == null || (m.Groups["else"].Success && otherwise == null)) return null;
                var cards = new CardSet("cards in your hand", c =>
                {
                    var n = value.Evaluate(c);
                    return c.Controller.Hand.Where(o => isExact ? o.ManaValue == n : o.ManaValue <= n).ToList();
                });
                var cast = new Sequence(new Act(c => c.LastAmount = 0), new CastNow(cards, spells.Value.Filter));
                return otherwise == null ? cast : new Sequence(cast, new Conditional(new Condition("you didn't", c => c.LastAmount == 0), otherwise));
            }),
            new Rule(@"(?<first>Exile target [^.]+)\. For as long as that card remains exiled, its owner may (?<verb>play|cast) it(?<free> without paying its mana cost)?\.(?: A spell cast by an opponent this way costs (?<more>\{\d+\}) more to cast\.)?", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (!(first is ExilePermanent exile)) return null;
                exile.SelectsCards = true;
                return new Sequence(first, new AllowPlaying(CardSet.Selected, Duration.Permanent)
                {
                    Who = PlayerSet.OwnerOf(CardSet.Selected), OnlySpells = m.Groups["verb"].Value == "cast", IsFree = m.Groups["free"].Success, MoreForOpponents = m.Groups["more"].Success ? ManaCost.Parse(m.Groups["more"].Value) : null
                });
            }),
            new Rule(@"Reveal any number of (?<what>[a-z ]*?cards) in your hand\. Return an? (?<back>[a-z ]*?card) from your graveyard to your hand for each card revealed this way\.", (p, m) =>
            {
                var (what, back) = (p.ParsePileCards(m.Groups["what"].Value), p.ParsePileCards(m.Groups["back"].Value));
                return what == null || back == null ? null : new Script(c => SharedScripts.RevealToReturn(c, what, back));
            }),
            new Rule(@"Search your library for (?<list>an? [^.,]+? card(?:, an? [^.,]+? card){2,4})\. (?<reveal>Reveal those cards, put them into your hand|Put those cards into your graveyard), then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var nouns = m.Groups["list"].Value.Split(new[] { ", " }, StringSplitOptions.None).Select(n => p.ParseNoun(Regex.Replace(n, "^an? ", "", Options))).ToList();
                if (nouns.Any(n => n == null || !n.IsCard || n.HasZone || n.HasOpenLimit)) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new SearchForEach(nouns.Select(n => n.Filter).ToArray(), m.Groups["reveal"].Value.StartsWith("R", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard, false));
            })
        };
    }
}

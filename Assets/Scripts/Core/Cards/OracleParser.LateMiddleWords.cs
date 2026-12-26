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
    // The last words that cards of middling popularity need. It is built like OracleParser.MoreMiddleWords.cs, and its words also count only
    // in lines that nothing else explains. The sentences are in OracleParser.LateMiddleSentences.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] LateMiddleRewords = new (string, string)[]
        {
            (@"(\bcreature token with [a-z, ]+ and )'([^']+\.)'", "$1\"$2\""),
            (@"\b([a-z]+), ([a-z]+), and/or ([a-z]+) cards\b", "$1, $2, or $3 cards"),
            (@"\bput a creature card exiled with it onto\b", "put a creature card exiled with ~ onto"),
            (@"\b(You gain \d+ life)\. Add (\{[WUBRG]\}), (\{[WUBRG]\}), or (\{[WUBRG]\})\.( Spend this mana only [^.]+\.)?", "Add $2, $3, or $4.$5 $1."),
            (@"^If ([^,]+), rather than pay ~'s mana cost, you may ([^.]+)\.$", "If $1, you may $2 rather than pay ~'s mana cost."),
            (@"\b(mill [a-z]+ cards)\. Then put (an? [^.]+ from among the milled cards)\b", "$1. Put $2"),
            // The cost itself does not allow more than that.
            (@"\b(blight X)\. X can't be greater than the greatest toughness among creatures you control\.", "$1."),
            (@"^Untap (.+?) during each opponent's untap step\.$", "Untap $1 during each other player's untap step."),
            (@"\bbecomes a (\d+/\d+) ([A-Z][a-z]+) artifact creature and gains ([a-z, ]+), and ""([^""]+)""", "becomes a $1 $2 artifact creature with $3 and \"$4\""),
            (@"\bfor (an? [^,.]+? card), (an? [^,.]+? card), or (an? [^,.]+? card)(?=,)", "for $1 or $2 or $3"),
            (@"^(Whenever .+ this combat), this creature becomes prepared\.$", "$1, ~ becomes prepared."),
            (@"^Whenever (an opponent|a player) is dealt combat damage by one or more ([^,]+? you control), ", "Whenever one or more $2 deal combat damage to $1, "),
            (@"\b(it's the first [a-z]+ spell), (the first [a-z]+ spell), or (the first [a-z]+ spell(?: other than ~)? you've cast this turn)", "$1 and/or $2 and/or $3"),
            (@"\b([Cc])onvert ~", "transform ~"),
            (@"\bup to (one|two|three) ([a-z]+), ([a-z]+), or ([a-z]+ cards) with\b", "up to $1 $2 or $3 or $4 with"),
            (@"\b(Then if ~ has [^,.]+ counters on it), (transform|sacrifice|exile) it\.", "$1, $2 ~."),
            (@"\bput on a permanent your team controls\b", "put on a permanent you control"),
            (@"\bReturn to the battlefield (target [^.]+? card) in your graveyard with ([^.]+)\.", "Return $1 from your graveyard with $2 to the battlefield."),
            (@"^If (a source you control would deal (?:noncombat |combat )?damage to a permanent or player) while ([^,]+), (it deals double that damage instead)\.$", "As long as $2, if $1, $3."),
            (@"\band all abilities your opponents control\. Create (an? [^.]+? token[^.]*?) for each spell and ability countered this way", "and all abilities your opponents control. Create $1 for each of them"),
            (@"^(Whenever an opponent attacks) with creatures, if two or more of those creatures are attacking you and/or planeswalkers you control, ", "$1 you and/or one or more planeswalkers you control with two or more creatures, "),
            (@" as you activate this ability(?=[.,])", ""),
            (@"\b(target creatures(?: you control)?) each gain ", "$1 gain "),
            (@"\b(Until end of turn, target creature you control gets [+-]\d+/[+-]\d+), gains (""[^""]+""),? and can attack as though it didn't have defender\.", "$1 and gains $2. It can attack this turn as though it didn't have defender."),
            (@"(?<=^|: )For each ([a-z ]+? card in your graveyard), create a token that's a copy of it(?=[.,])", "Create a token that's a copy of each $1"),
            (@"\b(have [a-z, ]+), ""Ward—Pay (\d+) life\."", and ""([^""]+)""$", "$1, ward—Pay $2 life, and \"$3\""),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>What a sentence after "add that much {R}" can still say: whether that mana stays until the end of the turn. Null without such mana.</summary>
        private bool[] _keepsLateMana;

        /// <summary>For "whenever you roll a 4 or higher": the 4.</summary>
        private int? _leastRoll;

        /// <summary>For "the difference between those players' life totals". Null without two target players.</summary>
        private Amount _lifeOfTwo;

        /// <summary>Lines that would otherwise count as a list of keywords.</summary>
        private static readonly Regex LateKeyword = new Regex(@"^(?:[A-Z][a-z]+ offering$|Equip—Pay .+ or )", Options);

        // ---------------------------------------------------------------- Whole lines

        private static readonly Reading<object>[] LateMiddleLines =
        {
            new Reading<object>(@"(?<copy>You may have ~ enter as a copy of [^.""]+\.) When you do, (?<then>[^.]+\.)", (p, m) =>
            {
                if (!p.TryEntersAsCopy(m.Groups["copy"].Value)) return null;
                p._scope = new Scope();
                p._scope.Mention(CardSet.Selected);
                var text = Regex.Replace(m.Groups["then"].Value, "the copied creature", "that creature", Options);
                var then = p.ParseEffect(Capitalize(text));
                if (then == null || p._scope.Targets.Count > 0) return p._behavior.EntersAsCopy = null;
                p._behavior.EntersAsCopy.WhenDone = new WhenYouDo("When you do, " + text, new Mode(text, then));
                return true;
            }),
            // Exceptions that count only sometimes
            new Reading<object>(@"(?<copy>You may have ~ enter as a copy of [^.,""]+), except (?<except>[^.""]+?) if you control that creature\.", (p, m) =>
            {
                var changes = new CopyChanges();
                var counter = Regex.Match(m.Groups["except"].Value, "^it enters with an? (?<type>[a-z]+) counter on it$", Options);
                if (!counter.Success || !p.TryEntersAsCopy(m.Groups["copy"].Value + ".")) return null;
                changes.Counters.Add((counter.Groups["type"].Value.ToLowerInvariant(), null));
                p._behavior.EntersAsCopy.ChangesFor = (_, original, controllerId) => original.ControllerId == controllerId ? changes : null;
                return true;
            }),
            new Reading<object>(@"(?<copy>You may have ~ enter as a copy of [^.,""]+), except (?<always>[^.""]+?) and, if it's a creature, (?<except>it [^.""]+?) and has (?<keyword>[a-z]+)\.", (p, m) =>
            {
                var always = m.Groups["always"].Value;
                var (usual, creature) = (ParseCopyChanges(always), ParseCopyChanges($"{always}, {m.Groups["except"].Value}, and it has {m.Groups["keyword"].Value}"));
                if (usual == null || creature == null || !p.TryEntersAsCopy(m.Groups["copy"].Value + ".")) return null;
                p._behavior.EntersAsCopy.ChangesFor = (_, original, __) => original.FaceToCopy.HasType("Creature") ? creature : usual;
                return true;
            }),
            // Only the token that embalm makes has no mana cost of its own.
            new Reading<object>(@"(?<copy>You may have ~ enter as a copy of [^.,""]+), except if ~ was embalmed, the token has no mana cost, it's white, and it's a Zombie in addition to its other types\.", (p, m) =>
            {
                if (!p.TryEntersAsCopy(m.Groups["copy"].Value + ".")) return null;
                var changes = new CopyChanges { HasNoManaCost = true, Colors = new[] { ManaType.W } };
                changes.AddTypes.Add("Zombie");
                p._behavior.EntersAsCopy.ChangesFor = (own, _, __) => own.ManaCost == null ? changes : null;
                return true;
            }),
            new Reading<object>(@"~ enters with an additional loyalty counter on (?:it|him|her) for each (?<each>[^.]+)\.", (p, m) =>
            {
                if (!(p.ParseCount(m.Groups["each"].Value) is Amount count)) return null;
                p._behavior.Enters = p._behavior.Enters ?? new EntersRule();
                p._behavior.Enters.MoreCounters.Add((CounterType.Loyalty, count));
                return true;
            }),
            new Reading<object>("As ~ enters, choose left or right\\.", (p, m) =>
            {
                if (p._behavior.ChoosesTypeFrom != null) return null;
                p._behavior.ChoosesTypeFrom = Directions.Both;
                return true;
            }),
            new Reading<object>(@"If (?<if>[^,]+), you may have an opponent gain (?<n>\d+) life rather than pay ~'s mana cost\.", (p, m) =>
            {
                if (!(p.ParseCondition(m.Groups["if"].Value) is Condition condition)) return null;
                var life = int.Parse(m.Groups["n"].Value);
                p._behavior.CastingOptions.Add(new CastingOption($"An opponent gains {life} life")
                {
                    IsWithoutMana = true, Condition = condition,
                    Variants = c => PlayerSet.Opponents.Find(c).Select(o => new CastingOption($"{o.Name} gains {life} life") { IsWithoutMana = true, Extra = new Cost { Gives = (o, life) } })
                });
                return true;
            }),
            // The sacrificed permanent takes its own mana cost off the cost (702.48).
            new Reading<object>("(?<what>[A-Z][a-z]+) offering", (p, m) =>
            {
                var type = ParseType(m.Groups["what"].Value);
                if (type == null) return null;
                p._behavior.CastingOptions.Add(new CastingOption(m.Value)
                {
                    IsAnyTime = true,
                    Variants = c => c.Controller.Battlefield.Where(o => o.Effective.HasType(type) && c.Source.GetFace(0).ManaCost != null).Select(o =>
                    {
                        var id = o.InstanceId;
                        var cost = c.Source.GetFace(0).ManaCost;
                        return new CastingOption($"{m.Value}: {o.Name}")
                        {
                            IsAnyTime = true, InsteadOfMana = o.Face.ManaCost == null ? cost : cost.Minus(o.Face.ManaCost),
                            Extra = new Cost { SacrificeCount = 1, Sacrifice = new CardFilter(o.Name) { Where = (other, _) => other.InstanceId == id } }
                        };
                    })
                });
                return true;
            }),
            // Instants and sorceries that do something from a library or a graveyard
            new Reading<object>("(?:When ~ is put into your graveyard from your library, .+|Whenever .+ exile (?:~|this card) from your graveyard\\..*)", (p, m) => p._isSpell && p.TryTrigger(m.Value) ? true : (object)null),
            // The life takes the place of the mana, so there is nothing to choose.
            new Reading<object>(@"Rather than pay \{2\} for each previous time you've cast (?:this spell|~) from the command zone this game, pay 2 life that many times\.", (p, m) => p._behavior.PaysLifeForTax = true),
        };

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] LateMiddleStaticRules =
        {
            new StaticRule("if one or more tokens would be created under your control, twice that many of those tokens are created instead", (p, m) =>
                new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, Times = 2 } } }),
            new StaticRule(@"equipped permanent isn't a planeswalker and is a creature in addition to its other types", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Attached, Change = new Modification { RemoveTypes = new[] { "Planeswalker" }, AddTypes = new[] { "Creature" } } }
            }),
            // It stays one, whatever happens to the permanent with this ability.
            new StaticRule(@"as an? (?<what>[^,.]+? you control) enters, it becomes a (?<p>\d+)/(?<t>\d+) (?<type>[A-Z][a-z]+) creature in addition to its other types", (p, m) =>
            {
                var (filter, type) = (p.ParsePermanents(m.Groups["what"].Value), Subtypes.Find(m.Groups["type"].Value));
                return filter == null || type == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters)
                        {
                            Cards = filter, AmountFor = _ => 0,
                            Becomes = new Modification { AddTypes = new[] { "Creature", type }, SetPower = int.Parse(m.Groups["p"].Value), SetToughness = int.Parse(m.Groups["t"].Value) }
                        }
                    }
                };
            }),
            new StaticRule("each player may attack only the nearest opponent in the chosen direction and planeswalkers controlled by that opponent", (p, m) => p._behavior.ChoosesTypeFrom != Directions.Both ? null
                : Only(m, new RuleChange(RuleType.AttackBan) { Player = Side.Any, ForbidsBySource = (source, state, attacker, _, defenderId) => source.ChosenType != null && defenderId != Directions.FindNearest(state, attacker.ControllerId, source.ChosenType) })),
            new StaticRule("as long as enchanted creature is face down, it can't be turned face up", (p, m) => Only(m, new RuleChange(RuleType.CannotTurnFaceUp) { Player = Side.Any, Cards = p.ParseRuleCards("enchanted creature") })),
            new StaticRule(@"if you would lose the game, instead exile ~ and your life total becomes (?<n>\d+)", (p, m) => Only(m, new RuleChange(RuleType.InsteadOfLosing) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value) })),
            new StaticRule("you draw a card during each opponent's draw step", (p, m) => Only(m, new RuleChange(RuleType.DrawsInOtherTurns) { Player = Side.You })),
            new StaticRule("(?<what>(?:[a-z]+ )?(?:lands|creatures|permanents|artifacts) you control) enter tapped", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter
                ? new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.EntersTapped) { Cards = filter } } } : null),
            new StaticRule("~ can't be blocked unless all creatures defending player controls block it", (p, m) =>
                new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { Keywords = new[] { Keyword.NeedsAllBlockers } } } }),
            new StaticRule("nonland permanents you control and permanent spells you control are (?<type>enchantments|artifacts) in addition to their other types", (p, m) =>
            {
                var kind = m.Groups["type"].Value;
                var (permanents, spells) = (p.ParseStaticRules($"nonland permanents you control are {kind} in addition to their other types"), p.ParseStaticRules($"spells you control are {kind} in addition to their other types"));
                return permanents == null || spells == null ? null : permanents.Concat(spells).ToArray();
            }),
            new StaticRule("once each turn, you may pay \\{0\\} rather than pay the mana cost for an? (?<what>[a-z ]+ spell) you cast from exile", (p, m) => p.ParseSpells(m.Groups["what"].Value)?.Filter is CardFilter spells
                ? Once(m, null, new RuleChange(RuleType.PlayFromZone) { Zone = ZoneType.Exile, OfAnyOwner = true, ForSpells = true, IsFree = true, OnlyIfCastable = true, Cards = spells }) : null),
            new StaticRule(@"you may (?:play (?<cards>cards)|cast (?<what>[A-Za-z ]*?spells)(?: from among cards)?(?<own> you own)?) exiled with ~(?<any>, and you may spend mana as though it were mana of any (?:color|type) to cast (?:those|them|that) ?(?:spells?)?)?" +
                @"(?: by (?<cost>removing (?<n>one|two|three|four) counters from among creatures you control|foraging) in addition to paying their other costs)?(?:\. If you cast a spell this way, that creature enters with an? (?<counter>[a-z]+) counter on it)?", (p, m) =>
            {
                var spells = m.Groups["cards"].Success ? null : p.ParseSpells(m.Groups["what"].Value);
                if (p._isSpell || (!m.Groups["cards"].Success && spells == null)) return null;
                var extra = m.Groups["cost"].Success ? p.ParseCost(m.Groups["n"].Success ? $"remove {m.Groups["n"].Value} counters from among creatures you control" : "forage") : null;
                if (m.Groups["cost"].Success && extra == null) return null;
                return Only(m, new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = ZoneType.Exile, OnlyExiledWithIt = true, OnlyOwnCards = m.Groups["own"].Success, ForSpells = true, ForLands = m.Groups["cards"].Success, Cards = spells?.Filter, SpendsAnyMana = m.Groups["any"].Success,
                    Extra = extra, Gift = m.Groups["counter"].Success ? new ManaGift { Counter = m.Groups["counter"].Value.ToLowerInvariant() } : null
                });
            }),
            // To forage is one of two costs, so there are two ways to cast each of them.
            new StaticRule(@"you may cast (?<what>[a-z ]*?spells) from your graveyard by foraging in addition to paying their other costs\. If you cast a spell this way, that creature enters with an? (?<counter>[a-z]+) counter on it", (p, m) =>
                p.ParseSpells(m.Groups["what"].Value)?.Filter is CardFilter spells ? new[] { "exile three cards from your graveyard", "sacrifice a Food" }.Select(way => new StaticAbility(m.Value)
                {
                    Rule = new RuleChange(RuleType.PlayFromZone)
                    {
                        Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = spells, Extra = p.ParseCost(way), Gift = new ManaGift { Counter = m.Groups["counter"].Value.ToLowerInvariant() }
                    }
                }).ToArray() : null),
            new StaticRule("you gain life rather than lose life from radiation", (p, m) => Only(m, new RuleChange(RuleType.RadiationGivesLife) { Player = Side.You })),
            new StaticRule("your opponents play with their hands revealed", (p, m) => Only(m, new RuleChange(RuleType.HandIsRevealed) { Player = Side.Opponent })),
            new StaticRule("(?:each player plays|players play) with their hands? revealed", (p, m) => Only(m, new RuleChange(RuleType.HandIsRevealed) { Player = Side.Any })),
            new StaticRule("if a creature an opponent controls attacks, all creatures that opponent controls attack if able", (p, m) => Only(m, new RuleChange(RuleType.AttacksTogether) { Player = Side.Opponent })),
            new StaticRule(@"creatures can't attack planeswalkers you control unless their controller pays \{(?<n>\d+)\} for each creature they control that's attacking a planeswalker you control", (p, m) =>
                Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), OnlyToPlaneswalkers = true })),
            // The damage is not dealt at all, whether it could be prevented or not.
            new StaticRule(@"if (?<source>an? [^,]+? you control) would deal (?<combat>combat )?damage to (?<whom>a player|an opponent), instead that player mills that many cards", (p, m) =>
            {
                var sources = p.ParsePermanents(Regex.Replace(m.Groups["source"].Value, "^an? ", "", Options)) ?? p.ParsePermanents(Regex.Replace(m.Groups["source"].Value, "^an? ([^ ]+)", "$1s", Options));
                return sources == null ? null : Only(m, new RuleChange(RuleType.Damage)
                {
                    Player = Side.You, Cards = sources, OnlyCombat = m.Groups["combat"].Success, OnlyToPlayers = true, Harmed = m.Groups["whom"].Value.StartsWith("an", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.Any,
                    Prevents = true, IsReplacement = true, WhenPrevented = (game, c, _, target, n) =>
                    {
                        if (target.PlayerId is int id) game.Mill(id, c.State.GetPlayer(id).Library.Take(n).Select(o => o.InstanceId).ToList());
                    }
                });
            }),
            new StaticRule(@"spells you cast cost \{1\} less to cast for each card type they share with cards exiled with ~", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    CostChange = new CostChange(new CardFilter("spells"), Side.You, ManaCost.Parse("{1}"))
                    {
                        TimesFor = (c, card) => FindExiledWith(c.State, c.Source).Where(o => o.Zone == ZoneType.Exile).SelectMany(o => o.Face.Types).Where(CardTypes.Contains).Distinct().Count(card.Face.HasType)
                    }
                }
            }),
            new StaticRule(@"planeswalkers you control aren't put into their owners' graveyards for having 0 loyalty", (p, m) => Only(m, new RuleChange(RuleType.SurvivesWithoutLoyalty) { Player = Side.You })),
            new StaticRule(@"whenever enchanted land is tapped for mana, its controller adds an additional (?<mana>\{[WUBRGC]\}) for each (?<each>.+)", (p, m) => p.ParseCount(m.Groups["each"].Value) is Amount count
                ? Only(m, new RuleChange(RuleType.ExtraMana) { Player = Side.Any, Cards = new CardFilter("enchanted land") { Where = (card, c) => card.InstanceId == c.Source.AttachedToId }, AddsMana = ParseMana(m.Groups["mana"].Value), Amount = count }) : null),
            new StaticRule(@"each legendary spell you cast that's one or more colors has (?<keyword>[a-z-]+) (?<cost>(?:\{[^}]+\})+)", (p, m) =>
            {
                var given = GetGivenKeyword($"{Wording.Capitalize(m.Groups["keyword"].Value)} {m.Groups["cost"].Value}", false);
                return given == null || given.CastingOptions.Count == 0 ? null : Only(m, new RuleChange(RuleType.SpellsHaveAbilities)
                {
                    Player = Side.You, Cards = new CardFilter("legendary spells of one or more colors", "Legendary") { Where = (card, _) => card.Effective.Colors.Count > 0 }, Gives = card => card.Face.IsLand ? null : given
                });
            }),
        };

        // ---------------------------------------------------------------- Conditions

        private static readonly Reading<Condition>[] LateMiddleConditions =
        {
            new Reading<Condition>("that creature isn't legendary", (p, m) => (p._scope.That ?? p._scope.It) is not CardSet cards ? null
                : new Condition(m.Value, c => cards.Recall(c).Any(o => !c.Remember(o).Looks.HasType("Legendary")))),
            new Reading<Condition>("you've paid or lost (?<n>two|three|four|five|six|seven|eight) or more \\{E\\} this turn", (p, m) => new Condition(m.Value, c => c.Controller.EnergyLostThisTurn >= WordIn(m, "n"))),
            // "The first instant spell, the first sorcery spell, or the first Otter spell other than ~ you've cast this turn"
            new Reading<Condition>("it's (?<list>the first [^,.]+?spell(?: and/or the first [^,.]+?spell)+(?: other than ~)?) you've cast this turn", (p, m) =>
            {
                if (!p._scope.IsAboutCastSpell) return null;
                var kinds = new List<CardFilter>();
                foreach (var part in Regex.Split(m.Groups["list"].Value, " and/or the first |^the first ", Options).Where(o => o.Length > 0))
                {
                    var filter = p.ParseSpells(Regex.Replace(part, " other than ~$", "", Options) + "s")?.Filter;
                    if (filter == null) return null;
                    if (part.EndsWith("~", StringComparison.Ordinal)) filter.ExcludesSource = true;
                    kinds.Add(filter);
                }
                return new Condition(m.Value, c => c.Trigger?.Snapshot is CardSnapshot spell && kinds.Any(k => k.MatchesSnapshot(spell, c) &&
                    c.State.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Snapshot != null && k.MatchesSnapshot(e.Snapshot, c)) == 1));
            }),
            new Reading<Condition>(@"that player lost less than (?<n>\d+) life this turn", (p, m) =>
            {
                if (!(p._scope.ThatPlayer is PlayerSet who)) return null;
                var n = int.Parse(m.Groups["n"].Value);
                int Lost(EffectContext c) => who.Find(c).Select(o => c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId == o.PlayerId).Sum(e => e.Amount)).DefaultIfEmpty(n).First();
                p._manaSaved = new Amount("the difference", c => Math.Max(0, n - Lost(c)));
                return new Condition(m.Value, c => Lost(c) < n);
            }),
            new Reading<Condition>(@"you control an? (?<what>.+?) other than that creature or ~", (p, m) =>
            {
                var (filter, other) = (p.ParsePermanents(m.Groups["what"].Value + "s"), p._scope.That ?? p._scope.It);
                return filter == null || other == null ? null : new Condition(m.Value, c =>
                {
                    var not = other.Recall(c).Select(o => o.InstanceId).ToList();
                    return c.Controller.Battlefield.Any(o => o != c.Source && !not.Contains(o.InstanceId) && filter.Matches(o, c));
                });
            }),
        };

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Reading<Func<CardInstance, EffectContext, bool>>[] LateMiddleQualifiers =
        {
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+? cards?) with mana value X plus (?<n>one|two|\\d+)(?<zone> from .+)?", (p, m) =>
            {
                p._scope.UsesX = true;
                var more = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return (card, c) => c.IsXOpen || card.ManaValue == c.X + more; // While X is open, some X will fit.
            }),
        };

        // ---------------------------------------------------------------- Amounts

        private static readonly Reading<Amount>[] LateMiddleAmounts =
        {
            new Reading<Amount>(@"(?:the number of )?\{S\} spent to cast (?:~|this spell)", (p, m) => new Amount(m.Value, c => c.Item?.Payment.Count(u => u.IsSnow) ?? 0)),
            new Reading<Amount>("the amount of life you gained", (p, m) => p._scope.ThatMuch == null ? null : p._scope.ThatMuch),
            new Reading<Amount>("the number of cards looked at while scrying this way", (p, m) => new Amount(m.Value, c => c.Trigger?.Amount ?? 0)),
            new Reading<Amount>("equipped creature's (?<what>power|toughness)", (p, m) => new Amount(m.Value, c => CardSet.Attached.Find(c).Select(o => m.Groups["what"].Value.Equals("power", StringComparison.OrdinalIgnoreCase) ? o.Power : o.Toughness).FirstOrDefault())),
            new Reading<Amount>("the number of rad counters? you have", (p, m) => new Amount(m.Value, c => c.Controller.GetCounters(CounterType.Rad))),
            new Reading<Amount>("the difference between those players' life totals", (p, m) => p._lifeOfTwo),
        };

        // ---------------------------------------------------------------- Events

        private static readonly Reading<List<TriggerCondition>>[] LateMiddleEvents =
        {
            new Reading<List<TriggerCondition>>("a spell or ability an opponent controls destroys an? (?<what>.+)", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                p._scope.ThatPlayer = new PlayerSet("that opponent", c => c.Trigger?.DoneBy is int id ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());
                return One(new TriggerCondition(TriggerType.IsDestroyed, TriggerSubject.Matching, filter) { Fits = (e, c) => e.DoneBy is int id && id != c.ControllerId });
            }),
            new Reading<List<TriggerCondition>>(@"you roll an? (?<n>\d+) or higher", (p, m) =>
            {
                var least = int.Parse(m.Groups["n"].Value);
                p._leastRoll = least;
                return One(new TriggerCondition(TriggerType.RollsDice) { Player = Side.You, Fits = (e, _) => e.Dice?.Results.Any(r => r >= least) == true });
            }),
            new Reading<List<TriggerCondition>>("the end of the first combat phase on your turn", (p, m) => One(new TriggerCondition(TriggerType.EndOfCombat) { Player = Side.You, Fits = (_, c) => c.State.CombatsThisTurn == 1 })),
        };

        // ---------------------------------------------------------------- Costs

        private static readonly Regex DiscardsOneAndAnother = new Regex("^discard (?<one>an? .+? card) and another card$", Options);
        private static readonly Regex ExilesXBuried = new Regex("^exile X (?<what>(?:.+ )?cards) from your graveyard$", Options);

        /// <summary>Null when it is not one of these.</summary>
        private bool? AddLateMiddleCost(Cost cost, string part)
        {
            if (!_isSeldom) return null;
            if (Regex.IsMatch(part, "^put ~ on the bottom of its owner's library$", Options)) return cost.PutsSourceOnBottom = true;
            if (Regex.IsMatch(part, "^blight X$", Options)) return cost.IsBlightX = true;
            if (Regex.IsMatch(part, "^remove a counter from ~$", Options) && cost.TakesCountersFrom == null)
            {
                cost.TakesCountersFrom = new CardFilter("this") { Where = (o, c) => o == c.Source };
                return (cost.TakesCounterCount = 1) == 1;
            }
            var match = DiscardsOneAndAnother.Match(part);
            if (match.Success && cost.Also == null)
            {
                cost.Also = new Cost { DiscardCount = 1 };
                return AddCost(cost, "discard " + match.Groups["one"].Value);
            }
            match = ExilesXBuried.Match(part);
            if (match.Success && cost.GraveyardExile == null) return cost.IsGraveyardExileX = (cost.GraveyardExile = ParsePileCards(match.Groups["what"].Value)) != null;
            return null;
        }

        // ---------------------------------------------------------------- Mana

        /// <summary>"Until end of turn, you don't lose this mana as steps and phases end": it is about the mana of the sentence before.</summary>
        private Effect KeepLateMana()
        {
            if (_keepsLateMana == null) return null;
            _keepsLateMana[0] = true;
            return new Sequence();
        }

        /// <summary>What a mana ability makes, in words that only these cards use.</summary>
        private List<ManaOption> ParseLateMana(string text)
        {
            if (!_isSeldom) return null;
            if (Regex.IsMatch(text, "^add one mana of any of (?:its|this creature's|~'s) colors$", Options)) return OfColors("one of its colors", c => new[] { c.Source });
            return null;
        }

        private static readonly Regex LateAfterMana = new Regex(@"^(?:Remove an? [a-z]+ counter from ~|When you next cast an? [^,.]+? spell this turn, that spell gains sunburst)\.$", Options);
    }
}

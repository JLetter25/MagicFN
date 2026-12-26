using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

// Tables of patterns that never change. See OracleParser.Effects.cs.
#pragma warning disable UAL0010, UAL0013

namespace Commander.Core.Cards
{
    // Cards that change the rules: what players can and can't do, from where they can play cards, and what happens to damage.
    internal sealed partial class OracleParser
    {
        /// <summary>A sentence that is true all the time, or for a while when an effect says so.</summary>
        private sealed class StaticRule
        {
            private readonly Regex _pattern;
            private readonly Func<OracleParser, Match, IEnumerable<StaticAbility>> _build;

            public StaticRule(string pattern, Func<OracleParser, Match, IEnumerable<StaticAbility>> build)
            {
                _pattern = new Regex("^(?:" + pattern.Replace("#", Number).Replace("MANA", Mana) + ")$", Options);
                _build = build;
            }

            public bool Fits(string text) => _pattern.IsMatch(text);

            /// <returns>Null when the text means something else, or a part of it is not understood.</returns>
            public List<StaticAbility> Apply(OracleParser parser, string text)
            {
                var match = _pattern.Match(text);
                var found = match.Success ? _build(parser, match)?.ToList() : null;
                return found == null || found.Contains(null) ? null : found;
            }
        }

        private static StaticAbility Rules(Match m, RuleChange rule) => rule == null ? null : new StaticAbility(m.Value) { Rule = rule };

        private static StaticAbility[] Only(Match m, RuleChange rule) => new[] { Rules(m, rule) };

        private static Side ParseSide(string who)
        {
            who = who.ToLowerInvariant();
            return who.StartsWith("you", StringComparison.Ordinal) && !who.StartsWith("your opp", StringComparison.Ordinal) ? Side.You : who.Contains("opponent") ? Side.Opponent : Side.Any;
        }

        private const string Players = "(?<who>Your opponents|Each opponent|Opponents|Each player|Players|You)";

        private static readonly StaticRule[] StaticRules =
        {
            // What players can't do.
            new StaticRule(Players + @" can't cast (?<what>spells|[a-z, ]+ spells|(?:[a-z, ]+ )?spells with [^.,]*?mana values?[^.,]*?)(?<from> from anywhere other than their hands?| from graveyards or libraries| from graveyards)?(?<and> (?:or|and) activate abilities of (?<abilities>[a-z, ]+?)(?<mana> unless they're mana abilities)?)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var from = m.Groups["from"].Value;
                var rules = new List<StaticAbility>
                {
                    Rules(m, new RuleChange(RuleType.CannotCast)
                    {
                        Player = ParseSide(m.Groups["who"].Value), Cards = spells.Value.Filter, Zone = from.Contains("anywhere") ? ZoneType.Hand : (ZoneType?)null,
                        NotFrom = from.Contains("graveyards") ? from.Contains("libraries") ? new[] { ZoneType.Graveyard, ZoneType.Library } : new[] { ZoneType.Graveyard } : null
                    })
                };
                if (m.Groups["and"].Success) rules.Add(p.ForbidAbilities(m, m.Groups["abilities"].Value, ParseSide(m.Groups["who"].Value)));
                return rules;
            }),
            new StaticRule(Players + @" can't cast more than (?<n>one|two) (?<what>.*?)spells? each turn", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value + "spells");
                return spells == null ? null : Only(m, new RuleChange(RuleType.SpellLimit) { Player = ParseSide(m.Groups["who"].Value), Cards = spells.Value.Filter, Number = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) });
            }),
            new StaticRule(Players + @" can't draw more than (?<n>one|two) cards? each turn", (p, m) =>
                Only(m, new RuleChange(RuleType.DrawLimit) { Player = ParseSide(m.Groups["who"].Value), Number = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) })),
            new StaticRule(Players + @" can't activate abilities of (?<abilities>[a-z, ]+?)(?<mana> unless they're mana abilities)?", (p, m) => new[] { p.ForbidAbilities(m, m.Groups["abilities"].Value, ParseSide(m.Groups["who"].Value)) }),
            new StaticRule(@"Activated abilities of (?<abilities>[a-z, ]+?) can't be activated(?<mana> unless they're mana abilities)?", (p, m) => new[] { p.ForbidAbilities(m, m.Groups["abilities"].Value, Side.Any) }),
            new StaticRule(Players + @" can't search libraries", (p, m) => Only(m, new RuleChange(RuleType.CannotSearchLibraries) { Player = ParseSide(m.Groups["who"].Value) })),
            new StaticRule(Players + @" can't gain life", (p, m) => Only(m, new RuleChange(RuleType.CannotGainLife) { Player = ParseSide(m.Groups["who"].Value) })),
            new StaticRule(@"Your life total can't change", (p, m) => Only(m, new RuleChange(RuleType.LifeCannotChange) { Player = Side.You })),
            new StaticRule(@"You can't lose the game and your opponents can't win the game", (p, m) => Only(m, new RuleChange(RuleType.CannotLoseTheGame) { Player = Side.You })),
            new StaticRule(@"(?<what>.+? cards) in graveyards and libraries can't enter", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                return noun == null || !noun.IsCard || noun.HasZone ? null : Only(m, new RuleChange(RuleType.CannotEnterFromGraveyardOrLibrary) { Cards = noun.Filter });
            }),

            // Attacking and blocking.
            new StaticRule(@"Creatures can't attack you(?<walkers> or planeswalkers you control)? unless their controller pays \{(?<n>\d+|X)\} for each (?:creature they control that's attacking you(?: or a planeswalker you control)?|of those creatures)(?:, where X is (?<x>.+))?", (p, m) =>
            {
                var amount = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : int.TryParse(m.Groups["n"].Value, out var n) ? n : (Amount)null;
                return amount == null ? null : Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, Amount = amount, OnlyToPlayers = !m.Groups["walkers"].Success });
            }),
            new StaticRule(@"No more than (?<n>one|two) creatures? can attack you each combat", (p, m) =>
                Only(m, new RuleChange(RuleType.AttackLimit) { Player = Side.You, Number = ParseWord(m.Groups["n"].Value.ToLowerInvariant()) })),
            new StaticRule(@"(?<who>.+?) can't attack you", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["who"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.AttackLimit) { Player = Side.You, Cards = cards });
            }),
            new StaticRule(@"(?<who>.+?) can't be blocked(?<except> except)? by (?<by>[a-z].+?)", (p, m) =>
            {
                var attackers = p.ParseRuleCards(m.Groups["who"].Value);
                if (attackers == null) return null;
                if (Regex.IsMatch(m.Groups["by"].Value, "^(?:two or more creatures|only one creature)$", Options)) return null;
                var blockers = p.ParsePermanents(m.Groups["by"].Value);
                if (blockers == null) return null;
                var isExcept = m.Groups["except"].Success;
                return Only(m, new RuleChange(RuleType.BlockRestriction)
                {
                    Cards = attackers, OtherCards = isExcept ? blockers : new CardFilter("other creatures") { Where = (card, context) => !blockers.Matches(card, context) }
                });
            }),
            new StaticRule(@"Creatures with power less than ~'s power can't block creatures you control", (p, m) => Only(m, new RuleChange(RuleType.BlockRestriction)
            {
                Cards = CardFilter.YourCreatures, OtherCards = new CardFilter("creatures with enough power") { Where = (card, context) => card.Power >= context.Source.Power }
            })),
            new StaticRule(@"You may activate abilities of (?<who>creatures you control|~) as though (?:those creatures|it) had haste", (p, m) =>
                Only(m, new RuleChange(RuleType.IgnoresSummoningSickness) { Player = Side.You, Cards = p.ParseRuleCards(m.Groups["who"].Value) })),

            // Casting.
            new StaticRule(@"(?<who>You|Any player|Players|Each player) may cast (?<what>spells|.+? spells) as though they had flash", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.CastAsThoughFlash) { Player = ParseSide(m.Groups["who"].Value), Cards = spells.Value.Filter });
            }),
            new StaticRule(@"(?<what>spells|.+? spells)(?<you> you control| you cast)? can't be countered(?: by spells or abilities)?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.SpellsCannotBeCountered) { Player = m.Groups["you"].Success ? Side.You : Side.Any, Cards = spells.Value.Filter });
            }),
            new StaticRule(@"(?<what>spells|.+? spells) you cast have (?<keyword>convoke|improvise|delve)", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.SpellsHaveKeyword) { Player = Side.You, Cards = spells.Value.Filter, Keyword = Capitalize(m.Groups["keyword"].Value) });
            }),
            new StaticRule(@"(?<who>You|Players) may spend mana as though it were mana of any color", (p, m) => Only(m, new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = ParseSide(m.Groups["who"].Value), Spends = ManaUse.AnyColor })),
            new StaticRule(@"Activated abilities of (?<who>.+?) cost \{(?<n>\d+)\} less to activate(?<limit>\. This effect can't reduce the mana in that cost to less than one mana)?", (p, m) =>
            {
                var cards = p.ParseRuleCards(m.Groups["who"].Value);
                return cards == null ? null : Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Any, Cards = cards, Amount = int.Parse(m.Groups["n"].Value), LeavesOneMana = m.Groups["limit"].Success });
            }),

            // Playing cards from other places.
            new StaticRule(@"You may look at the top card of your library any time", (p, m) => Only(m, new RuleChange(RuleType.SeesTopOfLibrary) { Player = Side.You })),
            new StaticRule(@"Play with the top card of your library revealed", (p, m) => Only(m, new RuleChange(RuleType.SeesTopOfLibrary) { Player = Side.You, IsRevealed = true })),
            new StaticRule(@"(?<once>Once during each of your turns, you|Once each turn, you|You) may (?:(?<lands>play (?:lands|a land|cards))|(?<spells>cast (?:an? )?(?<what>[A-Za-z, ]*?spells?(?: of the chosen type| with (?:mana value|power|toughness) \d+ or (?:less|greater))?)))(?: and (?:(?<lands>play lands)|(?<spells>cast (?<what>[A-Za-z, ]*?spells(?: of the chosen type| with (?:mana value|power|toughness) \d+ or (?:less|greater))?))))? " +
                @"from (?:the top of )?(?<zone>your graveyard|your library)(?: by (?<extra>[^.]+?) in addition to paying (?:its|their) other costs)?" +
                @"(?<life>\. If you cast a spell this way, pay life equal to its mana value rather than pay its mana cost)?(?<exile>\. If (?:a|an|that) [a-z ]*(?:spell|card|permanent|creature)[a-z ]* would (?:be put into your graveyard|leave the battlefield), exile it instead)?", (p, m) =>
            {
                var zone = m.Groups["zone"].Value.EndsWith("graveyard", StringComparison.OrdinalIgnoreCase) ? ZoneType.Graveyard : ZoneType.Library;
                if (m.Groups["exile"].Value.Contains("leave the battlefield")) return null;
                var isOnce = !m.Groups["once"].Value.Equals("You", StringComparison.OrdinalIgnoreCase);
                var cards = m.Groups["lands"].Value.EndsWith("cards", StringComparison.OrdinalIgnoreCase);
                Cost extra = null;
                if (m.Groups["extra"].Success)
                {
                    extra = p.ParseCost(Regex.Replace(Regex.Replace(m.Groups["extra"].Value, "^paying ", "pay ", Options), "^(sacrific|discard|exil)ing ", x => x.Groups[1].Value + (x.Groups[1].Value.ToLowerInvariant() == "discard" ? " " : "e "), Options));
                    if (extra == null) return null;
                }
                RuleChange Create() => new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = zone, Extra = extra, PaysLifeInstead = m.Groups["life"].Success, ExilesAfterwards = m.Groups["exile"].Success, IsOncePerTurn = isOnce
                };
                var rules = new List<StaticAbility>();
                if (m.Groups["lands"].Success)
                {
                    var forLands = Create();
                    (forLands.ForLands, forLands.ForSpells) = (true, cards);
                    rules.Add(Rules(m, forLands));
                }
                if (m.Groups["spells"].Success)
                {
                    var spells = p.ParseSpells(m.Groups["what"].Value);
                    if (spells == null) return null;
                    var forSpells = Create();
                    (forSpells.ForSpells, forSpells.Cards) = (true, spells.Value.Filter);
                    rules.Add(Rules(m, forSpells));
                }
                // "Once" is for a land or a spell, and not for one of each.
                if (isOnce && rules.Count > 1) return null;
                if (m.Groups["once"].Value.Contains("your turns")) foreach (var rule in rules) rule.Condition = Condition.YourTurn;
                return rules;
            }),

            // Players and their permanents.
            new StaticRule(@"You(?<and> and (?<what>[a-z ]+ you control))? (?:have|gain) (?<keyword>hexproof from [a-z ]+|hexproof|shroud|protection from [a-z ]+)", (p, m) =>
            {
                var keywords = ParseKeywords(m.Groups["keyword"].Value);
                if (keywords == null) return null;
                var rules = keywords.Select(k => Rules(m, new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = k })).ToList();
                if (!m.Groups["and"].Success) return rules;
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                if (cards == null) return null;
                rules.Add(new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = cards, Change = new Modification { Keywords = keywords } });
                return rules;
            }),
            new StaticRule(@"Untap (?<what>(?:all|each) .+?|~) during each other player's untap step", (p, m) =>
            {
                var cards = p.ParseRuleCards(Regex.Replace(m.Groups["what"].Value, "^(?:all|each) ", "", Options));
                return cards == null ? null : Only(m, new RuleChange(RuleType.UntapsInOtherTurns) { Cards = cards });
            }),
            new StaticRule(@"(?<who>You|Each player) may play (?<n>an|two|three|up to three) additional lands?(?: on each of (?:your|their) turns)?", (p, m) => new[]
            {
                new StaticAbility(m.Value) { ExtraLandPlays = ParseWord(Regex.Replace(m.Groups["n"].Value.ToLowerInvariant(), "^up to ", "")), IsForEveryone = m.Groups["who"].Value.StartsWith("Each", StringComparison.OrdinalIgnoreCase) }
            }),
            new StaticRule(@"(?<who>You have|Each player has|Players have) no maximum hand size", (p, m) => new[]
            {
                new StaticAbility(m.Value) { RemovesMaximumHandSize = true, IsForEveryone = !m.Groups["who"].Value.StartsWith("You", StringComparison.OrdinalIgnoreCase) }
            }),

            // Damage.
            new StaticRule(@"If (?<source>an? .*?sources?(?: you control| an opponent controls)?|an? .+? you control|~) would deal (?<kind>combat damage|noncombat damage|damage) to (?<to>a permanent or player|a player or permanent|an opponent or a permanent an opponent controls|an opponent|a player|a permanent|a creature|you), " +
                @"it deals (?:(?<times>double|triple) that damage|that much damage plus (?<plus>\d+))(?: to that [a-z ]+)? instead", (p, m) =>
            {
                var text = Regex.Replace(m.Groups["source"].Value, "^an? ", "", Options);
                CardFilter from;
                if (text == "~") from = p.ParseRuleCards("~");
                else
                {
                    var noun = p.ParseNoun(Regex.Replace(text, @"\bsources?\b", "card", Options));
                    if (noun == null || noun.HasZone) return null;
                    from = noun.Filter;
                }
                var to = m.Groups["to"].Value.ToLowerInvariant();
                return Only(m, new RuleChange(RuleType.Damage)
                {
                    Cards = from,
                    Times = m.Groups["times"].Success ? m.Groups["times"].Value.ToLowerInvariant() == "double" ? 2 : 3 : 1,
                    Number = m.Groups["plus"].Success ? int.Parse(m.Groups["plus"].Value) : 0,
                    OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase),
                    OnlyNoncombat = m.Groups["kind"].Value.StartsWith("noncombat", StringComparison.OrdinalIgnoreCase),
                    Harmed = to.StartsWith("an opponent", StringComparison.Ordinal) ? Side.Opponent : to == "you" ? Side.You : Side.Any,
                    OnlyToPlayers = to == "an opponent" || to == "a player" || to == "you",
                    OnlyToPermanents = to == "a permanent" || to == "a creature",
                    HarmedCards = to == "a creature" ? CardFilter.Creature : null
                });
            }),
            new StaticRule(@"Prevent all (?<kind>combat |noncombat )?damage that would be dealt(?: to (?<to>you|~|(?:other )?[a-z ]+ you control))?(?: by (?<by>[a-z ]+))?", (p, m) =>
            {
                var to = m.Groups["to"].Value;
                var by = m.Groups["by"].Success ? p.ParsePermanents(m.Groups["by"].Value) : null;
                if (m.Groups["by"].Success && by == null) return null;
                var rule = new RuleChange(RuleType.Damage)
                {
                    Prevents = true, Cards = by, OnlyCombat = m.Groups["kind"].Value.StartsWith("combat", StringComparison.OrdinalIgnoreCase), OnlyNoncombat = m.Groups["kind"].Value.StartsWith("non", StringComparison.OrdinalIgnoreCase)
                };
                if (to.Equals("you", StringComparison.OrdinalIgnoreCase)) (rule.Harmed, rule.OnlyToPlayers) = (Side.You, true);
                else if (m.Groups["to"].Success && (rule.HarmedCards = p.ParseRuleCards(to)) == null) return null;
                return Only(m, rule);
            })
        };

        /// <summary>"Spells" or "creature spells with mana value 3 or less". The filter is null when all spells are meant.</summary>
        private (CardFilter Filter, bool IsKnown)? ParseSpells(string text)
        {
            text = Regex.Replace(text.Trim(), "^an? ", "", Options);
            if (Regex.IsMatch(text, "^spells?$", Options)) return (null, true);
            var noun = ParseNoun(text);
            return noun == null || !noun.IsSpell || noun.Filter.Side != Side.Any ? ((CardFilter, bool)?)null : (noun.Filter, true);
        }

        private StaticAbility ForbidAbilities(Match m, string what, Side who)
        {
            var cards = ParsePermanents(what.Trim());
            if (cards == null) return null;
            // "Artifacts" are only those on the battlefield, so an artifact card can still be cycled.
            var permanents = new CardFilter(cards.Text) { Where = (card, c) => card.Zone == ZoneType.Battlefield && cards.Matches(card, c) };
            return Rules(m, new RuleChange(RuleType.CannotActivate) { Player = who, Cards = permanents, AllowsMana = m.Groups["mana"].Success });
        }

        /// <summary>The permanents a rule is about, which can be the card itself or what it is attached to.</summary>
        private CardFilter ParseRuleCards(string text)
        {
            var (subject, cards) = ParseSubject(text);
            switch (subject)
            {
                case TriggerSubject.Source: return new CardFilter("this") { Where = (card, context) => card == context.Source };
                case TriggerSubject.Attached: return new CardFilter("the attached permanent") { Where = (card, context) => card.InstanceId == context.Source.AttachedToId };
                case TriggerSubject.Matching: return cards;
                default: return null;
            }
        }

        private List<StaticAbility> ParseStaticRules(string text)
        {
            text = text.Trim().TrimEnd('.');
            foreach (var rule in TargetCostRules.Concat(CraftStaticRules).Concat(PlainStaticRules).Concat(PlainFamilyStaticRules).Concat(BroadStaticRules).Concat(RemainingStaticRules).Concat(SharedStaticRules).Concat(MiddleStaticRules).Concat(LastStaticRules).Concat(LateMiddleStaticRules).Concat(_isSeldom ? MoreMiddleStaticRules.Concat(LastMiddleStaticRules).Concat(LastMiddleCastingRules).Concat(LastMiddleSingleRules).Concat(SeldomStaticRules).Concat(SeldomLineStatics).Concat(SeldomRestStatics).Concat(SeldomEndStatics).Concat(OwnStatics).Concat(OddStatics) : Array.Empty<StaticRule>()).Append(NameStaticRule).Append(DungeonStaticRule).Append(VoteStaticRule).Concat(SumStaticRules).Concat(StaticRules).Concat(RareStaticRules).Concat(MoreStaticRules).Concat(InteractionStaticRules).Concat(DamageStaticRules).Concat(FamilyStaticRules).Append(NewThingRule).Concat(StapleStaticRules).Concat(TailStaticRules).Concat(LateStaticRules).Concat(OtherStaticRules).Concat(NearStaticRules))
            {
                if (!rule.Fits(text)) continue;
                var before = _scope;
                _scope = before.Copy();
                _scope.UsesX = false;
                var found = rule.Apply(this, text);
                var isUsable = found != null && !(_scope.UsesX && _scope.X == null) && _scope.Targets.Count == before.Targets.Count;
                _scope.UsesX |= before.UsesX;
                if (isUsable) return found;
                _scope = before;
            }
            return null;
        }

        // ---------------------------------------------------------------- For a while

        private static readonly Regex ForNow = new Regex(@"(?:^(?<when>until end of turn|until your next turn|this turn|during your next turn|until the end of your next turn), | (?<when>this turn|until end of turn|until your next turn|until the end of your next turn)(?= |$))", Options);

        private static readonly Regex OneCard = new Regex(@"^you may (?:cast|play) an? ", Options);

        /// <summary>"Your opponents can't cast spells this turn."</summary>
        private Effect ParseTemporaryRule(string text)
        {
            var times = ForNow.Matches(text).Cast<Match>().Select(t => t.Groups["when"].Value.ToLowerInvariant()).Distinct().ToList();
            if (times.Count != 1 || times[0].StartsWith("during", StringComparison.Ordinal)) return null;
            var rest = ForNow.Replace(text, "").Trim();

            var next = Regex.Match(rest, @"^The next (?<what>[a-z, ]*?)spell you cast (?:(?<never>can't be countered)|has (?<keyword>improvise|convoke|delve)|enters with an additional (?<counter>[+-]1/[+-]1) counter on it)$", Options);
            if (next.Success)
            {
                var spells = ParseSpells(next.Groups["what"].Value + "spell");
                if (spells == null) return null;
                var rule = new RuleChange(next.Groups["never"].Success ? RuleType.SpellsCannotBeCountered : next.Groups["counter"].Success ? RuleType.SpellsGetMore : RuleType.SpellsHaveKeyword)
                {
                    Player = Side.You, Cards = spells.Value.Filter, IsOnlyNext = true, Keyword = next.Groups["keyword"].Success ? Capitalize(next.Groups["keyword"].Value) : null,
                    Gift = next.Groups["counter"].Success ? new ManaGift { Counter = next.Groups["counter"].Value } : null
                };
                return new ChangeRules(new[] { new StaticAbility(text) { Rule = rule } }, Duration.EndOfTurn);
            }

            var rules = ParseStaticRules(Regex.Replace(rest, "^(?:you) gain ", "You have ", Options));
            // What permanents look like is only changed for those that are there now, which other effects do.
            if (rules == null) return null;
            var looks = rules.Where(r => r.Change != null).ToList();
            if (looks.Any(l => l.AppliesTo != TriggerSubject.Matching)) return null;
            if (OneCard.IsMatch(rest)) foreach (var rule in rules.Where(r => r.Rule?.Type == RuleType.PlayFromZone)) rule.Rule.IsForOneCard = true;
            var duration = times[0] == "until your next turn" ? Duration.UntilYourNextTurn : times[0] == "until the end of your next turn" ? Duration.UntilEndOfYourNextTurn : Duration.EndOfTurn;
            var steps = new List<Effect> { new ChangeRules(rules.Except(looks).ToList(), duration) };
            steps.AddRange(looks.Select(l => new ChangeUntilEot(CardSet.All(l.Cards), _ => l.Change) { Duration = duration }));
            return steps.Count == 1 ? steps[0] : new Sequence(steps.ToArray());
        }

        private static readonly Regex MayPlay = new Regex(@"^(?:(?:Until|Through) (?<until>end of turn|the end of your next turn|your next turn|your next end step), )?you may (?<verb>play|cast) (?<cards>that card|those cards|it|them|cards exiled this way|(?:any number of )?spells from among (?:those cards|them|those exiled cards)|the exiled cards?)" +
            @"(?: (?<when>this turn|until (?:the )?end of (?:your next )?turn|until your next end step|for as long as (?:it|they) remains? exiled))?(?<free> without paying (?:its|their) mana costs?)?(?:(?:,)? and (?:you may spend )?mana of any type can be spent to cast (?:it|them|those spells|that spell)|(?<any>,? and you may spend (?:colorless )?mana as though it were mana of any (?:color|type) to cast (?:it|them|those spells|that spell)))?$", Options);

        /// <summary>"You may play that card this turn", which is something the player can do later and not a question now.</summary>
        private Effect ParsePermission(string text)
        {
            var match = MayPlay.Match(text);
            if (!match.Success) return null;
            var when = (match.Groups["until"].Success ? match.Groups["until"].Value : match.Groups["when"].Value).ToLowerInvariant();
            if (when.Length == 0 || (match.Groups["until"].Success && match.Groups["when"].Success)) return null;
            var phrase = match.Groups["cards"].Value.ToLowerInvariant();
            var isAmong = phrase.Contains("spells from among");
            // "Mill a card. You may play that card this turn."
            if (phrase == "that card" || phrase == "those cards") MentionMilled();
            var cards = isAmong || phrase == "cards exiled this way" ? OtherCards() : ParseCards(phrase);
            if (cards == null) return null;
            var duration = when.EndsWith("your next end step", StringComparison.Ordinal) ? Duration.UntilYourNextEndStep : when.Contains("as long as") ? Duration.Permanent : when.Contains("your next turn") ? when.Contains("end of") ? Duration.UntilEndOfYourNextTurn : Duration.UntilYourNextTurn : Duration.EndOfTurn;
            return _scope.Permission = new AllowPlaying(cards, duration)
            {
                OnlySpells = match.Groups["verb"].Value.Equals("cast", StringComparison.OrdinalIgnoreCase), IsFree = match.Groups["free"].Success, Spends = FindManaUse(text)
            };
        }

        private static readonly Regex CastSpellNow = new Regex(@"^you may cast (?<what>that card|it|that spell|the copy|(?<any>any number of )?(?<noun>an? [a-z, ]*?spell|[a-z, ]*?spells)(?<value> with mana value (?:(?<n>\d+|X) or less|less than or equal to (?<amount>[^.]+?)))?" +
            @" from (?<from>your hand|your graveyard|among (?:them|those cards|the exiled cards|those exiled cards)))(?<value> with mana value (?:(?<n>\d+|X) or less|less than or equal to (?<amount>[^.]+?)))? without paying (?:its|their) mana costs?(?: if (?:it's|that spell is) (?<if>an? [a-z, ]*?spell(?: with mana value \d+ or less)?))?$", Options);

        /// <summary>For "from among them", which never means this card itself. Null if nothing before says which cards they are.</summary>
        private CardSet OtherCards() => _scope.It?.Text == CardSet.Source.Text ? null : _scope.It;

        /// <summary>The cards that were milled are the ones that are meant, unless others were mentioned since then.</summary>
        private void MentionMilled()
        {
            if (_scope.Milled.Mill == null || _scope.Milled.Before != _scope.It) return;
            _scope.Milled.Mill.SelectsCards = true;
            _scope.Mention(CardSet.Selected);
        }

        /// <summary>"You may cast it without paying its mana cost", which happens right away.</summary>
        private Effect ParseFreeCast(string text)
        {
            var match = CastSpellNow.Match(text);
            if (!match.Success) return null;
            CardSet cards;
            CardFilter filter = null;
            Amount maximum = null;
            if (!match.Groups["from"].Success)
            {
                cards = ParseCards(match.Groups["what"].Value);
                if (match.Groups["if"].Success)
                {
                    var spells = ParseSpells(match.Groups["if"].Value);
                    if (spells == null) return null;
                    filter = spells.Value.Filter;
                }
            }
            else
            {
                var spells = ParseSpells(match.Groups["noun"].Value);
                if (spells == null || match.Groups["if"].Success) return null;
                filter = spells.Value.Filter;
                var from = match.Groups["from"].Value.ToLowerInvariant();
                if (from.StartsWith("among", StringComparison.Ordinal)) MentionMilled();
                cards = from.StartsWith("among", StringComparison.Ordinal) ? OtherCards()
                    : CardSet.All(new CardFilter("cards") { Side = Side.You }, from == "your hand" ? ZoneType.Hand : ZoneType.Graveyard);
            }
            if (cards == null) return null;
            if (match.Groups["n"].Success) maximum = ParseNumber(match.Groups["n"].Value);
            else if (match.Groups["amount"].Success) maximum = ParseExpression(match.Groups["amount"].Value);
            if (match.Groups["value"].Success && maximum == null) return null;
            return _scope.FreeCast = new CastNow(cards, filter) { IsAnyNumber = match.Groups["any"].Success || match.Groups["noun"].Value.EndsWith("spells", StringComparison.OrdinalIgnoreCase), MaximumManaValue = maximum };
        }

        // ---------------------------------------------------------------- Spells and abilities on the stack

        private static readonly Regex OnStack = new Regex(@"^target (?<what>spell or ability|activated ability, triggered ability, or (?:[a-z]+ )*spell|instant spell, sorcery spell, or triggered ability|triggered ability or (?:[a-z]+ )*spell|spell, activated ability, or triggered ability|instant or sorcery spell, activated ability, or triggered ability|activated or triggered ability|triggered ability|activated ability|[a-z, ]*?spell)(?<side> you control| you don't control)?(?: from an? (?:(?<from>[a-z]+) source))?(?<single> with a single target)?$", Options);

        /// <summary>Adds a target on the stack. Returns its number, or -1.</summary>
        private int AddStackTarget(string text)
        {
            var match = OnStack.Match(text.Trim());
            if (!match.Success) return -1;
            var what = match.Groups["what"].Value.ToLowerInvariant().Replace("instant spell, sorcery spell,", "instant or sorcery spell,");
            var side = !match.Groups["side"].Success ? Side.Any : match.Groups["side"].Value.Contains("don't") ? Side.Opponent : Side.You;
            var isSingle = match.Groups["single"].Success;
            CardFilter from = null;
            if (match.Groups["from"].Success && (!what.Contains("ability") || what.Contains("spell") || (from = ParsePermanents(match.Groups["from"].Value + " permanents")) == null)) return -1;
            CardFilter spells = null;
            var spell = Regex.Match(what, @"^(?<noun>[a-z, ]*?spell)(?=$| or ability|, )", Options);
            if (spell.Success)
            {
                var noun = ParseNoun(spell.Groups["noun"].Value);
                if (noun == null || !noun.IsSpell) return -1;
                spells = noun.Filter;
                spells.Side = side;
                if (isSingle)
                {
                    var before = spells.Where;
                    spells.Where = (card, context) => before?.Invoke(card, context) != false && context.State.Stack.Any(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId && StackTargets.HasSingleTarget(i));
                }
            }
            var spec = new TargetSpec(text.Trim(), spells, ZoneType.Stack);
            if (what.Contains("ability"))
            {
                var activated = what.Contains("activated") || what.Contains("or ability");
                var triggered = what.Contains("triggered") || what.Contains("or ability");
                spec.Abilities = (item, context) => (from == null || from.MatchesSnapshot(item.SourceSnapshot, context)) && (side == Side.Any || (item.ControllerId == context.ControllerId) == (side == Side.You)) && (!isSingle || StackTargets.HasSingleTarget(item)) &&
                    (item.Ability is ActivatedAbility ? activated : triggered);
            }
            _scope.Targets.Add(spec);
            if (spells != null && spec.Abilities == null) _scope.Mention(CardSet.Target(_scope.Targets.Count - 1));
            if (spec.Abilities != null)
            {
                var target = _scope.Targets.Count - 1;
                _scope.ControllerOnStack = new PlayerSet("its controller", c => c.TargetControllers.TryGetValue(target, out var id) ? new[] { c.State.GetPlayer(id) } : Array.Empty<PlayerState>());
            }
            return _scope.Targets.Count - 1;
        }

        private static readonly Rule[] StackRules =
        {
            new Rule(@"counter (?<upto>up to one )?(?<what>target .*abilit.*)", (p, m) =>
            {
                var target = p.AddStackTarget(m.Groups["what"].Value);
                if (target >= 0 && m.Groups["upto"].Success) Optional(p._scope.Targets[target]);
                return target < 0 ? null : new CounterOnStack(target);
            }),
            new Rule(@"you may choose new targets for (?<what>target .+)", (p, m) =>
            {
                var target = p.AddStackTarget(m.Groups["what"].Value);
                return target < 0 ? null : new Retarget(target);
            }),
            new Rule(@"(?<may>you may )?change (?:the|a) target of (?<what>target .+?)(?: to (?<to>~))?", (p, m) =>
            {
                var target = p.AddStackTarget(m.Groups["what"].Value);
                if (target < 0 || (!m.Groups["what"].Value.EndsWith("single target", StringComparison.OrdinalIgnoreCase))) return null;
                var effect = new Retarget(target) { To = m.Groups["to"].Success ? p._scope.This : null, MustChange = !m.Groups["to"].Success && !m.Groups["may"].Success };
                return m.Groups["to"].Success && m.Groups["may"].Success ? new OptionalMay("Change the target?", effect) : (Effect)effect;
            }),
            new Rule(@"(?<may>you may )?copy (?<what>target .+)", (p, m) =>
            {
                var target = p.AddStackTarget(m.Groups["what"].Value);
                if (target < 0) return null;
                p._scope.Copied = new CopyOnStack(c => StackTargets.Find(c, target));
                return m.Groups["may"].Success ? new OptionalMay("Copy it?", p._scope.Copied) : (Effect)p._scope.Copied;
            }),
            new Rule(@"(?<may>you may )?copy (?<what>that spell|it)(?:, except (?:the copy isn't|it isn't) (?<legend>legendary))?", (p, m) =>
            {
                if (!p.IsSpellThatWasCast(m.Groups["what"].Value)) return null;
                p._scope.Copied = new CopyOnStack(StackTargets.OfTrigger) { Changes = m.Groups["legend"].Success ? new CopyChanges { IsNotLegendary = true } : null };
                return m.Groups["may"].Success ? new OptionalMay("Copy it?", p._scope.Copied) : (Effect)p._scope.Copied;
            }),
            new Rule(@"(?<may>you may )?copy ~(?<new> and (?:you )?may choose (?:a new target|new targets) for (?:the|that) copy)?", (p, m) =>
            {
                if (!p._isSpell) return null;
                // "When you cast this spell, copy it" is about the spell, and not about that ability.
                p._scope.Copied = new CopyOnStack(c => c.Item?.Kind == StackItemKind.Ability && c.Trigger?.Type == TriggerType.CastSpell ? c.Trigger.Item : c.Item) { MayChooseTargets = m.Groups["new"].Success };
                return m.Groups["may"].Success ? new OptionalMay("Copy it?", p._scope.Copied) : (Effect)p._scope.Copied;
            }),
            new Rule(@"you may choose (?:a )?new targets? for (?:the|that|those|each) cop(?:y|ies)", (p, m) =>
            {
                if (p._scope.Copied == null) return null;
                p._scope.Copied.MayChooseTargets = true;
                return new Nothing();
            }),

            // Sentences that say more about a permission or a free spell.
            new Rule(@"(?:and )?(?:you may spend (?:colorless )?mana as though it were mana of any (?:color|type) to cast (?:that spell|those spells|it|them|spells this way)|mana of any type can be spent to cast (?:that spell|those spells|it|them))", (p, m) =>
            {
                if (p._scope.Permission == null) return null;
                p._scope.Permission.Spends = FindManaUse(m.Value);
                return new Nothing();
            }),
            new Rule(@"if (?:that spell|a spell cast this way|that card|an instant or sorcery spell cast this way|those spells|a card cast this way) would be put into (?:a|your|their|its owner's) graveyard(?: this turn)?, exile it instead", (p, m) =>
            {
                if (p._scope.Permission != null) p._scope.Permission.ExilesAfterwards = true;
                else if (p._scope.FreeCast != null) p._scope.FreeCast.ExilesAfterwards = true;
                else return null;
                return new Nothing();
            }),

            new Rule(@"exile the top (?:card|(?<n>#) cards) of (?<whose>your library|each player's library|each opponent's library|that player's library|their library|target player's library|target opponent's library)(?<hidden> face down(?<seen> after looking at them)?)?", (p, m) =>
            {
                var whose = m.Groups["whose"].Value.ToLowerInvariant().Replace("'s library", "");
                var who = whose == "your library" ? PlayerSet.You : p.ParsePlayers(whose == "their library" ? "that player" : whose);
                var count = m.Groups["n"].Success ? p.ParseNumber(m.Groups["n"].Value) : 1;
                if (who == null || count == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.HasPile = true;
                return new ExileTop(who, count) { IsHidden = m.Groups["hidden"].Success, KnownTo = m.Groups["seen"].Success ? PlayerSet.You : null };
            }),
            new Rule(@"after this (?<what>main phase|phase|one|combat phase), there is an additional combat phase(?<main> followed by an additional main phase)?", (p, m) =>
                m.Groups["main"].Success ? new AddPhases(m.Groups["what"].Value, TurnStep.BeginningOfCombat, TurnStep.PostcombatMain) : new AddPhases(m.Groups["what"].Value, TurnStep.BeginningOfCombat)),
            new Rule(@"you have no maximum hand size for the rest of the game", (p, m) => new RemoveMaximumHandSize()),
            new Rule(@"you get an emblem with ""(?<text>[^""]+)""(?: and ""(?<more>[^""]+)"")?", (p, m) =>
            {
                return CreateEmblemOf(m.Groups["text"].Value + (m.Groups["more"].Success ? "\n" + m.Groups["more"].Value : "")) is CardDefinition emblem ? new CreateEmblem(emblem) : null;
            }),
            new Rule(@"(?<cards>it|that creature|target creature|those creatures|those permanents|that permanent|target .+?) (?:doesn't|don't) untap during (?:its controller's|their controllers'|its owner's|your) next untap steps?", (p, m) => p.On(m, c => new SkipUntap(c))),
            new Rule(@"prevent all (?<combat>combat )?damage that would be dealt (?:(?<both>to and dealt by)|(?<to>to)|(?<by>by)) (?<cards>that creature|target .+?|it|~) this turn", (p, m) => p.On(m, c => new PreventDamage(c)
            {
                OnlyCombat = m.Groups["combat"].Success, DealtBy = !m.Groups["to"].Success, DealtTo = !m.Groups["by"].Success
            }))
        };
    }
}

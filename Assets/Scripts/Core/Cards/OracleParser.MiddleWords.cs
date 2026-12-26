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
    // Words that cards of middling popularity share: other ways to say the same, conditions, events, kinds of cards, amounts and rules
    // that are always true. Their sentences are in OracleParser.MiddleSentences.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] MiddleRewords = new[]
        {
            (@"\bnoncreature, nonland (card)", "noncreature nonland $1"),
            (@", Remove (\S+) ([a-z]+) counters from ~ and exile it:", ", Remove $1 $2 counters from ~, Exile ~:"),
            (@"\bwith power (\d+), (\d+), or (\d+), ", "with power $1 or greater with power $3 or less, "),
            // The rows of a table for dice have names that only decorate them.
            (@"((?:^|\n)\d+(?:—\d+|\+)? \| )[A-Z][^—|\n.]*? — ", "$1"),
            (@"\bChoose a color of a permanent you control\. Add one mana of that color\.", "Add one mana of any color among permanents you control."),
            (@"\bto each opponent and each planeswalker you don't control\b", "to each opponent and each planeswalker they control"),
            (@"\bput it into (?:his|her) hand\b", "put it into its owner's hand"),
            (@"\bSearch your library for (an? [^.,]+? card) and/or (an? [^.,]+? card), reveal them, put them into your hand, then shuffle\.", "Search your library for $1 and $2, reveal those cards, put them into your hand, then shuffle."),
            (@"\bthat permanent card\b", "that card"),
            (@"\b(target permanent) that player controls (with an? (?:even|odd) mana value)", "$1 $2 that player controls"),
            (@"\bLook at twice X cards from the top of your library\.", "Look at the top twice X cards of your library."),
            (@"\byour graveyard and hand into your library\b", "your hand and graveyard into your library"),
            (@"\bput a number of (\S+ counters) on ((?!each)[^.]+?) equal to (the (?!difference|result)[^.]+)\.", "put X $1 on $2, where X is $3."),
            (@"\bPut a \+1/\+1 counter and a lifelink counter on that creature and a \+1/\+1 counter and a lifelink counter on ~\.", "Put a +1/+1 counter and a lifelink counter on that creature. Put a +1/+1 counter and a lifelink counter on ~."),
            (@"\bReturn to their owners' hands (all [^.]+)\.", "Return $1 to their owners' hands."),
            (@"\bReturn to the battlefield (target [^.]*? card) in your graveyard ([^.]+)\.", "Return $1 $2 from your graveyard to the battlefield."),
            (@"\bReturn the exiled cards to the battlefield (tapped )?under their owners' control at the beginning\b", "Return those cards to the battlefield $1under their owners' control at the beginning"),
            (@"\b1,000\b", "1000"),
            (@"^Prowl—", "Prowl "),
            (@"\band has mana value equal to 1 plus that creature's mana value\b", "and with mana value equal to 1 plus the sacrificed creature's mana value"),
            (@"^(Put a -1/-1 counter on target creature), (two -1/-1 counters on another target creature), and (three -1/-1 counters on a third target creature)\.$", "$1. Put $2. Put $3."),
            (@"^(Put a \+1/\+1 counter on (?:another )?target creature), (two \+1/\+1 counters on another target creature), and (three \+1/\+1 counters on a third target creature)\.$", "$1. Put $2. Put $3."),
            (@"\bthere are at least ([a-z]+) ([^.,]+? cards) in\b", "there are $1 or more $2 in"),
            (@"\ba third target creature\b", "another target creature"),
            (@"\bcreate [A-Z][a-z]+, an? (legendary [^.""]+? token)\. ([A-Z][a-z]+) enters tapped and attacking\.", "create a tapped and attacking $1 named $2."),
            (@"^(.+?) have ([a-z ]+?) and (renown \d+)\.$", "$1 have $2 and \"$3.\""),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex EitherCost = new Regex(@"^(?<one>[^:""]+?, \{T\}) or (?<two>[^:""]+?, \{T\}): (?<text>.+)$", Options);
        private static readonly Regex ManaForEachCounter = new Regex(@"^(?<cost>[^:""]*\bRemove )any number of (?<type>[a-z]+) (?<from>counters from ~): Add (?<mana>\{[WUBRGC]\}) for each \k<type> counter removed this way\.(?<only> Spend this mana only [^.]+\.)?$", Options);

        private static readonly Regex ManaOfTwoForX = new Regex(@"^\{T\}: Add X (?<one>\{[WUBRGC]\}) or X (?<two>\{[WUBRGC]\}), where X is (?<x>[^.]+)\.$", Options);
        private static readonly Regex Renowns = new Regex(@"^Renown (?<n>\d+)\.?$", Options);
        private static readonly Regex Poisons = new Regex(@"^Poisonous (?<n>\d+)\.?$", Options);
        private static readonly Regex Flanks = new Regex(@"^Flanking\.?$", Options);
        private const string GivenNames = "prowl|evoke|replicate|emerge|blitz|dash|spectacle|buyback|offspring|warp|flashback|mayhem|ninjutsu|foretell|miracle|encore|freerunning|sneak";
        private const string GivenWithoutCost = @"conspire|casualty \d+";
        private static readonly Regex GivenToSpells = new Regex($@"^(?:Each )?(?<what>[A-Za-z ,-]*?spells?(?: with mana value \d+ or (?:greater|less))?) you cast(?<from> from (?:your hand|exile))?(?: that(?:'s|'re| are) exactly (?<colors>two|three|four) colors)?" +
            $@" (?:has|have|gains?) (?<name>{GivenNames}|{GivenWithoutCost})(?: (?<cost>\{{[^. ]+\}}))?(?: as you cast (?:it|them))?\." +
            @"(?<equal> (?:The|Its) \k<name> cost is equal to (?:its|that card's) mana cost(?: reduced by \{(?<less>\d+)\})?\.)?$", Options);
        private static readonly Regex GivenToCards = new Regex($@"^(?<turn>During your turn, )?(?:each )?(?<what>[A-Za-z ,-]+? cards?)(?: and (?<other>[A-Za-z ,-]+? cards?))? in your (?<where>hand|graveyard)(?: without (?<without>[a-z]+))? (?:has|have) (?<name>{GivenNames})" +
            @"(?: (?<cost>\{[^., ]+\}))?(?<value>, where X is its mana value)?\.(?<equal> (?:The|Its) \k<name> cost is equal to (?:its|that card's) mana cost(?: reduced by \{(?<less>\d+)\})?\.)?$", Options);
        private static readonly Regex AlsoFromGraveyard = new Regex("^You may cast (?:~|this card) from your graveyard using its (?<name>warp|evoke|dash|blitz) ability\\.$", Options);
        private static readonly Regex FromGraveyardFor = new Regex(@"^You may cast (?:~|this card) from your graveyard by paying (?<mana>\{\S+\}) and exiling (?<n>[a-z]+) other cards from your graveyard rather than paying its mana cost\.$", Options);
        private static readonly Regex CheaperFlashback = new Regex(@"^Flashback (?<mana>\{\S+\})\. (?:This spell|~) costs \{X\} less to cast this way, where X is (?<x>[^.]+)\.$", Options);

        /// <summary>For "You may cast this card from your graveyard using its warp ability": the option is only known once the whole card has been read.</summary>
        private string _alsoFromGraveyard;

        private void AddGraveyardOption()
        {
            if (_alsoFromGraveyard == null) return;
            var option = _behavior.CastingOptions.FirstOrDefault(o => o.Name == _alsoFromGraveyard);
            if (option == null) _behavior.UnimplementedLines.Add($"You may cast this card from your graveyard using its {_alsoFromGraveyard.ToLowerInvariant()} ability.");
            else _behavior.CastingOptions.Add(option.FromGraveyard());
        }

        /// <summary>What a keyword with a cost does on a card that gets it from another one. Null if it does nothing on such a card.</summary>
        private static CardBehavior GetGivenKeyword(string text, bool isSpell) => GivenKeywords.GetOrAdd((text, isSpell), key =>
        {
            var parser = new OracleParser("", "", key.IsSpell ? "Instant" : "Creature");
            parser.ParseLine(key.Text);
            // A cost with X, such as for the miracle of The Meathook Massacre.
            if (parser._behavior.UnimplementedLines.Count > 0)
            {
                parser = new OracleParser("", "", key.IsSpell ? "Instant" : "Creature") { _seldomLines = new HashSet<string> { key.Text } };
                parser.ParseLine(key.Text);
            }
            WriteNames(parser._behavior, "that card");
            if (parser._behavior.UnimplementedLines.Count > 0) return null;
            foreach (var option in parser._behavior.CastingOptions) option.Given = parser._behavior;
            return parser._behavior;
        });
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Text, bool IsSpell), CardBehavior> GivenKeywords = new System.Collections.Concurrent.ConcurrentDictionary<(string Text, bool IsSpell), CardBehavior>();

        /// <summary>
        /// "Until end of turn, each creature card in your graveyard gains 'Escape—{3}{B}, ...'": the cards that are there now
        /// (611.2c). Lasting effects change only permanents, so a rule gives the abilities to these cards.
        /// </summary>
        private static Effect GiveInGraveyard(string line, CardFilter filter, CardBehavior abilities) => new Act(c =>
        {
            var cards = Fixed(c.Controller.Graveyard.Where(card => filter.Matches(card, c)).ToList(), filter.Text);
            c.Game.AddRule(c.Source, c.ControllerId, abilities.CastingOptions.Count > 0
                ? new StaticAbility(line) { Rule = new RuleChange(RuleType.SpellsHaveAbilities) { Player = Side.You, Cards = cards, Zone = ZoneType.Graveyard, Gives = _ => abilities } }
                : new StaticAbility(line) { GivesElsewhere = new GivenAbilities(cards, ZoneType.Graveyard, false, abilities) }, Duration.EndOfTurn);
        });

        /// <summary>"Each Sliver spell you cast has replicate", "Each creature card in your hand has ninjutsu {2}{U}{B}".</summary>
        private bool TryGivenKeyword(string line)
        {
            var match = GivenToSpells.Match(line);
            var isSpells = match.Success;
            if (!isSpells) match = GivenToCards.Match(line);
            if (!match.Success) return false;
            var name = Capitalize(match.Groups["name"].Value);
            var hasCost = !Regex.IsMatch(name, $"^(?:{GivenWithoutCost})$", Options);
            if (hasCost ? match.Groups["cost"].Success == match.Groups["equal"].Success : match.Groups["cost"].Success || match.Groups["equal"].Success) return false;
            var filters = new List<CardFilter>();
            foreach (var what in new[] { match.Groups["what"], match.Groups["other"] }.Where(g => g.Success))
            {
                if (!isSpells) filters.Add(ParsePileCards(Regex.Replace(what.Value, "cards$", "card")));
                else if (ParseSpells(what.Value) is var spells && spells == null) return false;
                else filters.Add(spells.Value.Filter ?? new CardFilter("spells"));
            }
            if (filters.Contains(null)) return false;
            var filter = filters.Count == 1 ? filters[0] : new CardFilter(match.Groups["what"].Value) { Where = (card, c) => filters.Any(f => f.Matches(card, c)) };
            if (match.Groups["colors"].Success)
            {
                var (such, colors) = (filter, ParseWord(match.Groups["colors"].Value.ToLowerInvariant()));
                filter = new CardFilter($"{such.Text} of exactly {match.Groups["colors"].Value} colors") { Where = (card, c) => card.Effective.Colors.Count == colors && such.Matches(card, c) };
            }
            var (cost, less, isValue) = (match.Groups["cost"].Value, match.Groups["less"].Success ? ManaCost.Parse($"{{{match.Groups["less"].Value}}}") : null, match.Groups["value"].Success);
            if (isValue != (cost == "{X}")) return false;
            var unless = match.Groups["without"].Success ? Capitalize(match.Groups["without"].Value) : null;
            if (unless != null && unless != name) return false;

            CardBehavior Give(CardInstance card)
            {
                var face = card.Face;
                if (face.IsLand || (unless != null && face.Behavior.Activated.Any(a => a.Text.StartsWith(unless, StringComparison.OrdinalIgnoreCase)))) return null;
                if (!hasCost) return GetGivenKeyword(name, face.HasType("Instant") || face.HasType("Sorcery"));
                if (cost.Length == 0 && face.ManaCost == null) return null;
                var price = isValue ? $"{{{card.ManaValue}}}" : cost.Length > 0 ? cost : (less == null ? face.ManaCost : face.ManaCost.Minus(less)).Text;
                return GetGivenKeyword($"{name} {price}", face.HasType("Instant") || face.HasType("Sorcery"));
            }

            var text = hasCost ? name + " {1}" : name;
            var example = GetGivenKeyword(text, false) ?? GetGivenKeyword(text, true);
            if (example == null) return false;
            ZoneType? zone = isSpells ? (!match.Groups["from"].Success ? (ZoneType?)null : match.Groups["from"].Value.EndsWith("exile", StringComparison.OrdinalIgnoreCase) ? ZoneType.Exile : ZoneType.Hand)
                : match.Groups["where"].Value == "hand" ? ZoneType.Hand : ZoneType.Graveyard;
            var ability = example.CastingOptions.Count > 0
                ? new StaticAbility(line) { Rule = new RuleChange(RuleType.SpellsHaveAbilities) { Player = Side.You, Cards = filter, Zone = zone, Gives = Give } }
                : zone == null ? null : new StaticAbility(line) { GivesElsewhere = new GivenAbilities(filter, zone.Value, false, new CardBehavior()) { Of = Give } };
            if (ability == null) return false;
            if (match.Groups["turn"].Success) ability.Condition = Condition.YourTurn;
            _behavior.Statics.Add(ability);
            return true;
        }
        /// <summary>Renown, poisonous and flanking, as printed or as another card gives them.</summary>
        private bool TryMiddleKeyword(string line)
        {
            var match = Renowns.Match(line);
            if (match.Success)
            {
                var count = int.Parse(match.Groups["n"].Value);
                _behavior.Triggers.Add(new TriggeredAbility($"Renown {count}", new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Source) { OnlyToPlayers = true }, new Mode(line, new Act(c =>
                {
                    if (!c.IsSourceStillThere || c.Source.IsRenowned) return;
                    c.Game.AddCounters(c.Source.InstanceId, CounterType.PlusOnePlusOne, count);
                    c.Source.IsRenowned = true;
                    c.Game.Write($"{c.Source.Name} becomes renowned.");
                }))) { Condition = new Condition("it isn't renowned", c => !c.Source.IsRenowned) });
                return true;
            }
            match = Poisons.Match(line);
            if (match.Success) return TryLine($"Whenever ~ deals combat damage to a player, that player gets {(match.Groups["n"].Value == "1" ? "a poison counter" : match.Groups["n"].Value + " poison counters")}.");
            if (Flanks.IsMatch(line))
            {
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.IsBlockedBy, TriggerSubject.Source) { Fits = (e, _) => e.Source != null && !HasFlanking(e.Source) },
                    new Mode(line, new ModifyStatsUntilEot(new CardSet("the blocking creature", c => c.Trigger?.Source is CardInstance blocker && blocker.Zone == ZoneType.Battlefield ? new[] { blocker } : Array.Empty<CardInstance>()), -1, -1))));
                return true;

                bool HasFlanking(CardInstance card) => card.Effective.Triggers.Any(t => Flanks.IsMatch(t.Text));
            }
            return false;
        }

        private bool TryMiddleLine(string line)
        {
            var match = EitherCost.Match(line);
            if (match.Success) return TryBoth($"{match.Groups["one"].Value}: {match.Groups["text"].Value}", $"{match.Groups["two"].Value}: {match.Groups["text"].Value}");
            match = ManaOfTwoForX.Match(line);
            if (match.Success)
            {
                string For(string mana) => $"{{T}}: Add an amount of {match.Groups[mana].Value} equal to {match.Groups["x"].Value}.";
                return TryBoth(For("one"), For("two"));
            }
            match = ManaForEachCounter.Match(line);
            if (match.Success)
            {
                // As in ManaForCounters: no option of the automatic payment, but still without the stack. (605.3b)
                var cost = ParseCost($"{match.Groups["cost"].Value}X {match.Groups["type"].Value} {match.Groups["from"].Value}");
                if (cost == null || !cost.HasX || match.Groups["only"].Success) return false;
                var mana = ParseColor(match.Groups["mana"].Value.Trim('{', '}')) ?? ManaType.C;
                _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(line, new Act(c => c.Game.AddMana(c.ControllerId, Enumerable.Repeat(mana, c.X).ToArray())))) { IsSpecialAction = true });
                return true;
            }
            if (TryMiddleKeyword(line)) return true;
            if (TryGivenKeyword(line)) return true;
            match = AlsoFromGraveyard.Match(line);
            if (match.Success)
            {
                _alsoFromGraveyard = Capitalize(match.Groups["name"].Value);
                return true;
            }
            match = FromGraveyardFor.Match(line);
            if (match.Success)
            {
                var extra = ParseCost($"Exile {match.Groups["n"].Value} other cards from your graveyard");
                if (extra == null) return false;
                _behavior.CastingOptions.Add(new CastingOption("From the graveyard") { InsteadOfMana = ManaCost.Parse(match.Groups["mana"].Value), Extra = extra, IsFromGraveyard = true, StaysAfterwards = true });
                return true;
            }
            match = CheaperFlashback.Match(line);
            if (match.Success)
            {
                var less = ParseExpression(match.Groups["x"].Value);
                if (!_isSpell || less == null) return false;
                _behavior.CastingOptions.Add(new CastingOption(Keyword.Flashback) { InsteadOfMana = ManaCost.Parse(match.Groups["mana"].Value), IsFromGraveyard = true, CostsLess = less });
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] MiddleStaticRules =
        {
            new StaticRule(@"~ can't block or be blocked by non-(?<type>[A-Z][a-z]+) creatures", (p, m) =>
            {
                var type = m.Groups["type"].Value;
                return new[]
                {
                    Rules(m, new RuleChange(RuleType.BlockRestriction) { Cards = p.ParseRuleCards("~"), OtherCards = new CardFilter(type + "s") { Where = (card, _) => card.Effective.HasType(type) } }),
                    Rules(m, new RuleChange(RuleType.BlockRestriction)
                    {
                        Cards = new CardFilter("other creatures") { Where = (card, _) => !card.Effective.HasType(type) }, OtherCards = new CardFilter("other blockers") { Where = (card, c) => card != c.Source }
                    })
                };
            }),
        };

        // ---------------------------------------------------------------- Conditions

        private static readonly Regex HurtBeyondDeath = new Regex("^(?:a|an) (?<what>.+?) (?<side>an opponent controlled|you controlled) was dealt excess damage this turn$", Options);
        private static readonly Regex XIsAtLeast = new Regex(@"^X is (?<n>#|\S+) or more$".Replace("#", @"\d+"), Options);
        private static readonly Regex ManaTypeSpent = new Regex("^at least (?<n>[a-z]+) (?<color>colorless|white|blue|black|red|green) mana was spent to cast ~$", Options);
        private static readonly Regex HurtByType = new Regex("^any of that damage was dealt by an? (?<type>[A-Z][a-z]+)$", Options);
        private static readonly Regex NotAttacking = new Regex("^it isn't being declared as an attacker$", Options);
        private static readonly Regex OpponentWithHand = new Regex("^the player is your opponent and has (?<n>[a-z]+) or more cards in hand$", Options);
        private static readonly Regex CardAndCard = new Regex("^there (?:is|are) an? (?<one>[a-z]+) card and an? (?<two>[a-z]+) card in your graveyard$", Options);
        private static readonly Regex CrewedByCount = new Regex("^it was crewed by exactly (?<n>[a-z]+) creatures$", Options);
        private static readonly Regex SearchedThisTurn = new Regex("^an opponent searched their library this turn$", Options);
        private static readonly Regex AimedAtCommander = new Regex("^that spell targets a commander you control$", Options);

        private static readonly Regex MoreReturned = new Regex("^you return (?<n>[a-z]+) or more nontoken permanents you control this way$", Options);
        private static readonly Regex TypeOrReturned = new Regex("^you control an? (?<type>[A-Z][a-z]+) or returned an? \\k<type> card to your hand this way$", Options);
        private static readonly Regex BeatsDamage = new Regex(@"^the result is greater than the damage dealt or the result is (?<n>\d+)$", Options);
        private static readonly Regex NoneStronger = new Regex("^no other creature has greater power$", Options);
        private static readonly Regex ProwlPaid = new Regex("^~'s prowl cost was paid$", Options);
        private static readonly Regex DamagedPlayerWithType = new Regex("^you dealt combat damage to a player this turn with an? (?<type>[A-Z][a-z]+)$", Options);
        private static readonly Regex EquippedWith = new Regex("^(?<n>[a-z]+) or more (?<what>Equipment|Auras) are attached to (?:~|it)$", Options);
        private static readonly Regex HasCounterOnIt = new Regex(@"^that creature has an? (?<type>[+-]1/[+-]1|[a-z]+) counter on it$", Options);
        private static readonly Regex AttackedByYours = new Regex("^they were attacked this turn by an? (?<type>[A-Z][a-z]+) you controlled$", Options);
        private static readonly Regex LoreAmongSagas = new Regex("^there are (?<n>[a-z]+) or more (?<type>[a-z]+) counters among (?<cards>[^,.]+)$", Options);
        private Condition ParseMiddleCondition(string text)
        {
            var match = HurtBeyondDeath.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                var isYours = match.Groups["side"].Value.StartsWith("y", StringComparison.OrdinalIgnoreCase);
                return filter == null || filter.Side != Side.Any ? null : new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.IsDealtDamage && e.Excess > 0 && (e.PlayerId == c.ControllerId) == isYours && filter.MatchesSnapshot(e.Snapshot ?? new CardSnapshot(e.Card), c)));
            }
            match = XIsAtLeast.Match(text);
            if (match.Success && ParseWord(match.Groups["n"].Value.ToLowerInvariant()) is int least && least > 0)
            {
                var x = _scope.X ?? Amount.X;
                _scope.UsesX = true;
                return new Condition(text, c => x.Evaluate(c) >= least);
            }
            match = ManaTypeSpent.Match(text);
            if (match.Success)
            {
                var type = match.Groups["color"].Value.Equals("colorless", StringComparison.OrdinalIgnoreCase) ? ManaType.C : ParseColor(match.Groups["color"].Value);
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return type == null || count < 1 ? null : new Condition(text, c => c.Source.ManaSpent.Count(o => o == type) >= count);
            }
            match = HurtByType.Match(text);
            if (match.Success)
            {
                var type = match.Groups["type"].Value;
                return ParseType(type) == null ? null : new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.DealsDamage && e.Moment == c.Trigger?.Moment && e.PlayerId is int id && id != c.ControllerId &&
                    (e.Snapshot?.Looks ?? e.Card.Effective).HasType(type)));
            }
            if (NotAttacking.IsMatch(text)) return new Condition(text, c => !(c.State.Step == TurnStep.DeclareAttackers && c.State.Combat?.Attackers.Any(a => a.CardId == c.Trigger?.Card?.InstanceId) == true && c.State.Stack.Count == 0));
            match = OpponentWithHand.Match(text);
            if (match.Success && _scope.ThatPlayer is PlayerSet player)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return count < 1 ? null : new Condition(text, c => player.Find(c).Any(o => o.PlayerId != c.ControllerId && o.Hand.Count >= count));
            }
            match = CardAndCard.Match(text);
            if (match.Success)
            {
                var (one, two) = (Capitalize(match.Groups["one"].Value), Capitalize(match.Groups["two"].Value));
                return ParseType(one) == null || ParseType(two) == null ? null : new Condition(text, c => c.Controller.Graveyard.Any(o => o.Effective.HasType(one)) && c.Controller.Graveyard.Any(o => o.Effective.HasType(two)));
            }
            match = CrewedByCount.Match(text);
            if (match.Success)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return count < 1 ? null : new Condition(text, c => MiddleScripts.FindCrew(c, c.Trigger?.Card ?? c.Source).Count == count);
            }
            if (SearchedThisTurn.IsMatch(text)) return new Condition(text, c => c.State.History.Any(e => e.Type == TriggerType.SearchesLibrary && e.PlayerId is int id && id != c.ControllerId));
            match = MoreReturned.Match(text);
            if (match.Success)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return count < 1 ? null : new Condition(text, c => c.MovedCards.Count(o => o.From == ZoneType.Battlefield && o.To == ZoneType.Hand && o.Card.ControllerId == c.ControllerId && !c.State.GetCard(o.Card.CardId).IsToken) >= count);
            }
            match = TypeOrReturned.Match(text);
            if (match.Success)
            {
                var type = Capitalize(match.Groups["type"].Value);
                return ParseType(type) == null ? null : new Condition(text, c => c.Controller.Battlefield.Any(o => o.Effective.HasType(type)) ||
                    c.MovedCards.Any(o => o.From == ZoneType.Graveyard && o.To == ZoneType.Hand && o.Card.OwnerId == c.ControllerId && o.Card.Looks.HasType(type)));
            }
            match = BeatsDamage.Match(text);
            if (match.Success)
            {
                var also = int.Parse(match.Groups["n"].Value);
                return new Condition(text, c => c.DieResult > (c.Trigger?.Amount ?? 0) || c.DieResult == also);
            }
            if (NoneStronger.IsMatch(text) && _scope.It is CardSet strongest)
            {
                return new Condition(text, c => strongest.Find(c).FirstOrDefault() is CardInstance one && c.State.Battlefield.All(o => o == one || !o.IsCreature || o.Power <= one.Power));
            }
            if (ProwlPaid.IsMatch(text)) return Condition.CastWith("Prowl");
            match = DamagedPlayerWithType.Match(text);
            if (match.Success)
            {
                var type = Capitalize(match.Groups["type"].Value);
                return ParseType(type) == null ? null : new Condition(text, c => MiddleScripts.HasHitWith(c.State, c.ControllerId, type));
            }
            match = EquippedWith.Match(text);
            if (match.Success)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var type = match.Groups["what"].Value == "Auras" ? "Aura" : "Equipment";
                // "Equipped creature has double strike as long as two or more Equipment are attached to it": the creature is meant.
                var isHost = text.EndsWith(" it", StringComparison.OrdinalIgnoreCase);
                return count < 1 ? null : new Condition(text, c =>
                {
                    var id = isHost && c.Source.AttachedToId is int host ? host : c.Source.InstanceId;
                    return c.State.Battlefield.Count(o => o.AttachedToId == id && o.Effective.HasType(type)) >= count;
                });
            }
            match = HasCounterOnIt.Match(text);
            if (match.Success && _scope.It is CardSet counted)
            {
                var type = match.Groups["type"].Value.ToLowerInvariant();
                return new Condition(text, c => counted.Find(c).Any(o => o.GetCounters(type) > 0));
            }
            match = AttackedByYours.Match(text);
            if (match.Success)
            {
                var type = Capitalize(match.Groups["type"].Value);
                return ParseType(type) == null ? null : new Condition(text, c => c.Trigger?.PlayerId is int id && c.State.History.Any(e => e.Type == TriggerType.Attacks && e.PlayerId == id && (e.Snapshot?.ControllerId ?? e.Card.ControllerId) == c.ControllerId && (e.Snapshot?.Looks ?? e.Card.Effective).HasType(type)));
            }
            match = LoreAmongSagas.Match(text);
            if (match.Success)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var filter = ParsePermanents(match.Groups["cards"].Value);
                var type = match.Groups["type"].Value.ToLowerInvariant();
                return count < 1 || filter == null ? null : new Condition(text, c => filter.FindIn(ZoneType.Battlefield, c).Sum(o => o.GetCounters(type)) >= count);
            }
            return null;
        }

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Regex MiddleQualifier = new Regex("^(?<noun>.+?) (?:with an? (?<parity>even|odd) mana value|(?<exiled>exiled with ~))$", Options);

        private static readonly Regex MilledThisTurn = new Regex("^(?<noun>.+?) that (?:was|were) milled this turn$", Options);
        private static readonly Regex SharesWithSacrificed = new Regex("^(?<noun>.+?) that shares a creature type with the sacrificed creature(?: and(?<more> with .+)?)?$", Options);
        private static readonly Regex AtMostAmount = new Regex("^(?<noun>.+?) with mana value less than or equal to (?<what>the (?:number|amount|total|greatest) .+)$", Options);
        private static readonly Regex OtherThanTypes = new Regex("^(?<noun>[a-z ]*creatures?) other than (?<one>[A-Z][a-z]+)(?: and (?<two>[A-Z][a-z]+))?$", Options);
        private bool AddMiddleQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var milled = MilledThisTurn.Match(text);
            if (milled.Success)
            {
                // It has to be the same object, so not one that has left the graveyard and come back.
                conditions.Add((card, c) => c.State.History.Any(e => e.Type == TriggerType.Mills && e.Card == card && e.Snapshot?.ZoneChangeCount == card.ZoneChangeCount));
                text = milled.Groups["noun"].Value;
                return true;
            }
            var shares = SharesWithSacrificed.Match(text);
            if (shares.Success)
            {
                conditions.Add((card, c) => c.Paid.Any(o => o.Kind == CostKind.Sacrifice && LibraryPiles.Share(card.Effective, o.Card.Looks, "creature type")));
                // What follows "and" may have been understood already.
                text = shares.Groups["noun"].Value + shares.Groups["more"].Value;
                return true;
            }
            var most = AtMostAmount.Match(text);
            if (most.Success)
            {
                var amount = ParseExpression(most.Groups["what"].Value);
                if (amount == null) return false;
                conditions.Add((card, c) => card.ManaValue <= amount.Evaluate(c));
                text = most.Groups["noun"].Value;
                return true;
            }
            var other = OtherThanTypes.Match(text);
            if (other.Success)
            {
                var types = new[] { other.Groups["one"], other.Groups["two"] }.Where(g => g.Success).Select(g => ParseType(g.Value)).ToList();
                if (types.Contains(null)) return false;
                conditions.Add((card, _) => !types.Any(card.Effective.HasType));
                text = other.Groups["noun"].Value;
                return true;
            }
            var match = MiddleQualifier.Match(text);
            if (!match.Success || match.Groups["exiled"].Success) return false;
            var isOdd = match.Groups["parity"].Value.Equals("odd", StringComparison.OrdinalIgnoreCase);
            // Zero is even.
            conditions.Add((card, _) => card.ManaValue % 2 == (isOdd ? 1 : 0));
            text = match.Groups["noun"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Amounts

        private static readonly Regex OfTheExiled = new Regex("^the (?<stat>power|toughness|mana value) of the (?:creature|permanent|card|artifact|enchantment) exiled this way$", Options);
        private static readonly Regex DamageToOpponents = new Regex("^the damage dealt to your opponents this turn$", Options);
        private static readonly Regex CommanderValue = new Regex("^the greatest mana value of a commander you own on the battlefield or in the command zone$", Options);
        private static readonly Regex CounteredThisWay = new Regex("^the number of spells? and (?:ability|abilities) countered this way$", Options);
        private static readonly Regex ValueOfThatSaga = new Regex("^that Saga's mana value$", Options);
        private Amount ParseMiddleAmount(string text)
        {
            Match match;
            match = OfTheExiled.Match(text);
            if (match.Success)
            {
                var stat = match.Groups["stat"].Value.ToLowerInvariant();
                return new Amount(text, c => c.MovedCards.Where(o => o.To == ZoneType.Exile).Select(o => stat == "power" ? o.Card.Power : stat == "toughness" ? o.Card.Toughness : o.Card.ManaValue).DefaultIfEmpty(0).Last());
            }
            if (DamageToOpponents.IsMatch(text)) return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId is int id && id != c.ControllerId).Sum(e => e.Amount));
            if (CommanderValue.IsMatch(text)) return new Amount(text, c => MiddleScripts.GreatestCommander(c, c.ControllerId));
            if (CounteredThisWay.IsMatch(text)) return Amount.ThatMany;
            if (ValueOfThatSaga.IsMatch(text) && _scope.It is CardSet saga) return Amount.ManaValueOf(saga);
            return null;
        }

        /// <summary>One more thing after "a copy of ..., except". False if it is unknown.</summary>
        private static bool ParseMiddleCopyChange(string part, CopyChanges changes)
        {
            // "It's a 4/4 Dragon creature with flying in addition to its other types"
            var match = Regex.Match(part, @"^(?<self>it's an? \d+/\d+ [A-Za-z ]+?) with (?<keywords>[a-z, ]+?)(?<more> in addition to its other (?:creature )?types)?$", Options);
            if (match.Success)
            {
                var keywords = ParseKeywords(match.Groups["keywords"].Value);
                if (keywords == null || !ParseNewSelf(match.Groups["self"].Value + match.Groups["more"].Value, changes)) return false;
                changes.Abilities.Keywords.AddRange(keywords);
                return true;
            }
            match = Regex.Match(part, @"^it's a (?<type>Food|Treasure|Clue) artifact with ""(?<quote>[^""]+?)[,.]?""$", Options);
            if (match.Success)
            {
                var abilities = ParseQuoted(match.Groups["quote"].Value + ".");
                if (abilities == null) return false;
                changes.AddTypes.AddRange(new[] { "Artifact", Capitalize(match.Groups["type"].Value) });
                changes.Abilities.Include(abilities);
                return changes.ReplacesCardTypes = true;
            }
            return changes.ReplacesCardTypes && Regex.IsMatch(part, "^it loses all other card types$", Options);
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex LoseExactly = new Regex("^one or more opponents each lose exactly (?<n>\\d+) life$", Options);
        private static readonly Regex FinalChapter = new Regex("^the final chapter ability of a Saga you control (?<how>triggers|resolves)$", Options);
        private static readonly Regex FightOrBlocked = new Regex("^one or more creatures you control fight or become blocked$", Options);
        private static readonly Regex ExactDamage = new Regex("^another source you control deals exactly (?<n>\\d+) damage to a permanent or player$", Options);
        private static readonly Regex UntapsInStep = new Regex("^you untap one or more permanents during your untap step$", Options);
        private static readonly Regex PaysLifeEvent = new Regex("^you pay life$", Options);
        private static readonly Regex Renowned = new Regex("^a renowned (?<rest>creature you control .+)$", Options);
        private static readonly Regex TapsLand = new Regex("^an opponent taps a land for mana$", Options);
        private static readonly Regex HurtByYourType = new Regex("^another creature dealt damage this turn by an? (?<type>[A-Z][a-z]+) you controlled dies$", Options);
        private static readonly Regex HurtsWalker = new Regex("^(?<who>an? creature .+?) deals damage to a planeswalker$", Options);
        private static readonly Regex OpponentHurtsYours = new Regex("^a source an opponent controls deals damage to you or a permanent you control$", Options);
        private static readonly Regex HurtsThis = new Regex("^a source deals damage to ~$", Options);
        private static readonly Regex UsesNinjutsu = new Regex("^you activate a ninjutsu ability$", Options);
        private static readonly Regex Foretells = new Regex("^you foretell a card$", Options);
        private static readonly Regex TargetedByAbility = new Regex("^a player or permanent becomes the target of an ability you control$", Options);
        private static readonly Regex DiesOrCommand = new Regex("^(?<who>an? .+?) dies or is put into the command zone$", Options);
        private static readonly Regex SacrificesThisOr = new Regex("^you sacrifice ~ or another (?<what>[a-z]+)$", Options);
        private static readonly Regex SomebodyLoses = new Regex("^a player loses the game$", Options);
        private List<TriggerCondition> ParseMiddleEvent(string text)
        {
            Match match;
            match = LoseExactly.Match(text);
            if (match.Success)
            {
                var exactly = int.Parse(match.Groups["n"].Value);
                return One(new TriggerCondition(TriggerType.LoseLife) { Player = Side.Opponent, IsOncePerMoment = true, Fits = (e, _) => e.Amount == exactly });
            }
            match = FinalChapter.Match(text);
            if (match.Success)
            {
                _scope.Mention(CardSet.TriggerCard);
                var type = match.Groups["how"].Value.StartsWith("t", StringComparison.OrdinalIgnoreCase) ? TriggerType.FinalChapterTriggers : TriggerType.FinalChapterResolves;
                return One(new TriggerCondition(type, TriggerSubject.Matching, new CardFilter("Sagas you control") { Side = Side.You }));
            }
            if (FightOrBlocked.IsMatch(text))
            {
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.Fights, TriggerSubject.Matching, CardFilter.YourCreatures) { IsOncePerMoment = true },
                    new TriggerCondition(TriggerType.BecomesBlocked, TriggerSubject.Matching, CardFilter.YourCreatures) { IsOncePerMoment = true }
                };
            }
            match = ExactDamage.Match(text);
            if (match.Success)
            {
                var exactly = int.Parse(match.Groups["n"].Value);
                _scope.HurtInEvent = true;
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.IsDealtDamage) { IsForEachSource = true, Fits = (e, c) => e.Amount == exactly && e.Source != null && e.Source != c.Source && e.Source.ControllerId == c.ControllerId },
                    new TriggerCondition(TriggerType.DealsDamage) { OnlyToPlayers = true, Fits = (e, c) => e.Amount == exactly && e.Card != c.Source && e.Card.ControllerId == c.ControllerId }
                };
            }
            if (UntapsInStep.IsMatch(text))
            {
                _scope.ThatMuch = new Amount("that many", c => c.Trigger == null ? 0 : c.State.History.Count(e => e.Type == TriggerType.BecomesUntapped && Equals(e.Moment, c.Trigger.Moment) && e.PlayerId == c.ControllerId));
                return One(new TriggerCondition(TriggerType.BecomesUntapped) { Player = Side.You, IsOncePerMoment = true, Fits = (e, c) => c.State.Step == TurnStep.Untap && c.State.ActivePlayerId == c.ControllerId });
            }
            if (PaysLifeEvent.IsMatch(text))
            {
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.PaysLife) { Player = Side.You });
            }
            match = Renowned.Match(text);
            if (match.Success) return Demand(ParseEvent("a " + match.Groups["rest"].Value), (e, _) => e.Card?.IsRenowned == true);
            if (TapsLand.IsMatch(text))
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.TapsForMana, TriggerSubject.Matching, new CardFilter("lands", "Land")) { Player = Side.Opponent });
            }
            match = HurtByYourType.Match(text);
            if (match.Success)
            {
                var type = Capitalize(match.Groups["type"].Value);
                _scope.Mention(CardSet.TriggerCard);
                return ParseType(type) == null ? null : One(new TriggerCondition(TriggerType.Dies, TriggerSubject.Matching, new CardFilter("another creature", "Creature") { ExcludesSource = true })
                {
                    // A creature that has left since was controlled by whoever controlled it last.
                    Fits = (e, c) => c.State.History.Any(o => o.Type == TriggerType.IsDealtDamage && o.Card == e.Card && o.Snapshot?.ZoneChangeCount == e.Snapshot?.ZoneChangeCount && o.Source != null &&
                        o.Source.ControllerId == c.ControllerId && o.Source.Effective.HasType(type))
                });
            }
            match = HurtsWalker.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(Regex.Replace(match.Groups["who"].Value, "^an? ", "", Options));
                _scope.Mention(CardSet.TriggerCard);
                return filter == null ? null : One(new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Matching, new CardFilter("planeswalker") { Where = (card, _) => card.IsPlaneswalker }) { IsForEachSource = true, Fits = (e, c) => e.Source != null && filter.Matches(e.Source, c) });
            }
            if (OpponentHurtsYours.IsMatch(text))
            {
                _scope.ControllerOfSource = true;
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.IsDealtDamage) { IsForEachSource = true, Player = Side.You, Fits = (e, c) => e.Source != null && e.Source.ControllerId != c.ControllerId },
                    new TriggerCondition(TriggerType.DealsDamage) { OnlyToPlayers = true, Fits = (e, c) => e.PlayerId == c.ControllerId && e.Card.ControllerId != c.ControllerId }
                };
            }
            if (HurtsThis.IsMatch(text))
            {
                _scope.ControllerOfSource = true;
                return One(new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Source) { IsForEachSource = true });
            }
            if (UsesNinjutsu.IsMatch(text))
            {
                return One(new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility used && (used.Text.StartsWith("ninjutsu", StringComparison.OrdinalIgnoreCase) || used.Text.StartsWith("commander ninjutsu", StringComparison.OrdinalIgnoreCase)) });
            }
            if (Foretells.IsMatch(text)) return One(new TriggerCondition(TriggerType.Foretells) { Player = Side.You });
            if (TargetedByAbility.IsMatch(text))
            {
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.BecomesTarget) { Fits = IsAbilityOfYours },
                    new TriggerCondition(TriggerType.PlayerBecomesTarget) { Fits = IsAbilityOfYours }
                };
                bool IsAbilityOfYours(TriggerEvent e, EffectContext c) => e.Item != null && e.Item.Kind != StackItemKind.Spell && e.Item.ControllerId == c.ControllerId;
            }
            match = DiesOrCommand.Match(text);
            if (match.Success)
            {
                var dies = ParseEvent(match.Groups["who"].Value + " dies");
                var leaves = dies == null ? null : Demand(ParseEvent(match.Groups["who"].Value + " leaves the battlefield"), (e, _) => e.MovesTo == ZoneType.Command);
                return leaves == null ? null : dies.Concat(leaves).ToList();
            }
            match = SacrificesThisOr.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                _scope.Mention(CardSet.TriggerCard);
                return filter == null ? null : One(new TriggerCondition(TriggerType.Sacrificed) { Player = Side.You, Fits = (e, c) => e.Card == c.Source || filter.MatchesSnapshot(e.Snapshot, c) });
            }
            if (SomebodyLoses.IsMatch(text))
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.LosesGame));
            }
            return null;
        }
    }
}

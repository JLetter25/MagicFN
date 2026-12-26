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
    // More words that cards of middling popularity share, as in OracleParser.MiddleWords.cs. Each kind of words has a table here.
    // Their sentences are in OracleParser.MoreMiddleSentences.cs.
    internal sealed partial class OracleParser
    {
        /// <summary>A pattern and what it means: a condition, an amount, an event, a kind of card or a whole line.</summary>
        private sealed class Reading<T>
        {
            private readonly Regex _pattern;
            private readonly Func<OracleParser, Match, T> _build;

            public Reading(string pattern, Func<OracleParser, Match, T> build)
            {
                _pattern = new Regex("^(?:" + pattern.Replace("#", Number).Replace("MANA", Mana) + ")$", Options);
                _build = build;
            }

            /// <returns>False when the text means something else. What was found may still be nothing.</returns>
            public bool TryApply(OracleParser parser, string text, out T found, out Match match)
            {
                match = _pattern.Match(text);
                found = match.Success ? _build(parser, match) : default;
                return match.Success;
            }
        }

        /// <summary>These words are only looked for in a line that nothing else explains, like the ones in OracleParser.SeldomWords.cs. So a card that works stays as it is.</summary>
        private T ReadFrom<T>(IEnumerable<Reading<T>> table, string text) where T : class
        {
            if (!_isSeldom) return null;
            foreach (var reading in table) if (reading.TryApply(this, text, out var found, out _) && found != null) return found;
            return null;
        }

        /// <summary>For the words in the files OracleParser.NewSets*.cs. They come first, but only count for a line that also the seldom ones do not explain.</summary>
        private T ReadLast<T>(IEnumerable<Reading<T>> table, string text) where T : class => _isLast ? ReadFrom(table, text) : null;

        /// <summary>What a text says about the mana that can be spent.</summary>
        private static ManaUse FindManaUse(string text)
        {
            bool Says(string words) => text.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0;
            return Says("mana of any type") ? ManaUse.AnyType : Says("colorless mana as though it were mana of any color") ? ManaUse.ColorlessAsAnyColor
                : Says("mana as though it were mana of any color") ? ManaUse.AnyColor : ManaUse.AsItIs;
        }

        private static int WordIn(Match m, string group) => ParseWord(m.Groups[group].Value.ToLowerInvariant());

        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] MoreMiddleRewords = new (string, string)[]
        {
            (@"\bcard to your hand, then choose an opponent\. ", "card to your hand. Choose an opponent. "),
            (@"^(As an additional cost to cast (?:this spell|~), )behold an? ([A-Z][a-z]+) and exile it\.", "$1exile an $2 you control or exile an $2 card from your hand."),
            (@"\bif seven or more land cards are in your graveyard\b", "if there are seven or more land cards in your graveyard"),
            (@"^During your turn, (?:as long as|if) ([^,.]+), you may (play|cast) ", "As long as it's your turn and $1, you may $2 "),
            (@"\bcreate a token that's a copy of ([^.]+)\. The token enters tapped and attacking that player\.", "create a token that's a copy of $1. It enters tapped and attacking that player."),
            (@"\bcreate [A-Z][a-z]+, an? (legendary [a-z ]+ [A-Z][a-z]+ creature token) with ""([A-Z][a-z]+)'s power and toughness are each equal to ([^.""]+)\.""", "create a $1 named $2 with \"This token's power and toughness are each equal to $3.\""),
            (@"\b(their hand|that player's hand), then they draw that many cards\b", "$1. They draw that many cards"),
            (@"\bcreate a token that's a copy of ~ tapped and attacking that player, except ", "create a tapped token that's a copy of ~ attacking that player, except "),
            (@"\bfor each other opponent, create a tapped token that's a copy of ([^.,]+) attacking that player\b", "for each other opponent, create a tapped token that's a copy of $1 attacking that player"),
            (@"^You can spend mana of any type to cast ", "You may spend mana as though it were mana of any type to cast "),
            (@"\bput a \+1/\+1 counter on it for each lore counter removed this way\b", "put a +1/+1 counter on ~ for each lore counter removed this way"),
            (@"\bcreate a number of (\d+/\d+ [^.""]+? tokens) equal to ([^.""]+)\. They have ""([^""]+)\.""", "create a number of $1 with \"$3\" equal to $2."),
            (@"^(During your turn, |As long as [^,.]+, )?(~(?: [^.]+?)?) is legendary, gets? (\+\d+/\+\d+), and has ([a-z, ]+)\.$", "$1$2 gets $3 and has $4 and is legendary."),
            (@"^When this card is put into your graveyard from your library, ", "When ~ is put into your graveyard from your library, "),
            (@"\breveal those cards, put them into (your|their) hand, then shuffle\b", "reveal them, put them into $1 hand, then shuffle"),
            (@"\b(search your library for up to X [^.]+? cards), where X is ([^.]+)\. Reveal (?:those cards|them), put them into your hand, then shuffle\.", "$1, where X is $2, reveal them, put them into your hand, then shuffle."),
            (@"\bin addition to (?:his|her) other types\b", "in addition to its other types"),
            (@"\b(?:he|she) phases out\b", "~ phases out"),
            (@"\b(gets?) an additional (\+\d+/\+\d+)", "$1 $2"),
            (@"\bchoose (up to one target [^.]+)\. Until end of turn, it becomes ", "until end of turn, $1 becomes "),
            (@"\bonto the battlefield from your hand or graveyard with ", "from your hand or graveyard onto the battlefield with "),
            (@"\byou may sacrifice one or more ([A-Z][a-z]+s)\. (If|When) you do, ", "you may sacrifice any number of $1. $2 you do, "),
            (@"\bfrom each of any number of ([^.]+?)\. Put a \+1/\+1 counter on (~|it) for each ", "from each of any number of $1. Put a +1/+1 counter on ~ for each "),
            (@"^If (an? [^,.]*?creature[^,.]*?) would die, instead exile it and put an? ([a-z]+) counter on it\.", "If $1 would die, exile it with a $2 counter on it instead."),
            (@"\byou may play (target [A-Z][a-z]+ card from your graveyard) without paying its mana cost\b", "you may cast $1 without paying its mana cost"),
            (@"\bcan't block, and they can't attack\b", "can't block and can't attack"),
            (@"(\bgains ""[^""]+)"" and it can't be blocked this turn\b", "$1.\" It can't be blocked this turn"),
            (@"^During your turn, as long as ([^,.]+), it (has|gets|can't) ", "As long as it's your turn and $1, ~ $2 "),
            (@"^(~ is all colors\.) This ability doesn't affect its color identity\.$", "$1"),
            (@"^All ([A-Z][a-z]+) creatures have poisonous 1\.$", "All $1 creatures have \"Whenever this creature deals combat damage to a player, that player gets a poison counter.\""),
            (@"\bfor each opponent you attacked\.", "for each opponent you attacked this turn."),
            (@"\breturn to the battlefield (target [^.]*?card) in your graveyard( with mana value [^.]+)?\.", "return $1$2 from your graveyard to the battlefield."),
            (@"\bbase power and base toughness\b", "base power and toughness"),
            (@"\bmana of any type can be spent to cast (?:that spell|those spells|spells this way)\b", "you may spend mana as though it were mana of any type to cast that spell"),
            (@"^Creatures you control have ""([^""]+?) to gain a Class level\.""$", "Creatures you control have \"$1 to gain a Class level\""),
            (@"\bto your hand, then choose an opponent\. ", "to your hand. Choose an opponent. "),
            (@"\bbecomes a (\d+/\d+ [^.]+? creature) and gains (flying|trample|haste)\b", "becomes a $1 with $2"),
            (@"\ban? (basic land card) or ([A-Z][a-z]+ card)\b", "a $1 or a $2"),
            (@"\b(has (?:ten|four|three) or more ([a-z]+) counters on it), remove them all and ", "$1, remove all $2 counters from ~ and "),
            (@"^(\{T\}, Remove (?:two|three|four) [a-z]+ counters from ~) and sacrifice it:", "$1, Sacrifice ~:"),
            (@"^(~ gets \+\d+/\+\d+) as long as (your life total is at least [^,.]+)\.$", "As long as $2, $1."),
            (@"\bpay eight \{E\}\. If you pay, untap all creatures you control, and after this phase\b", "pay {E}{E}{E}{E}{E}{E}{E}{E}. If you do, untap all creatures you control and after this phase"),
            (@"\bput an? ([a-z]+ counter) on each of up to one (target [a-z]+) and up to one (target [a-z]+)\.", "put an $1 on up to one $2. Put an $1 on up to one $3."),
            (@"\bput a number of (\+1/\+1 counters) on (up to one other target creature you control) equal to ([^.]+)\.", "put a number of $1 equal to $3 on $2."),
            (@"\b(it's a \d+/\d+ creature in addition to its other types) and it has\b", "$1 and has"),
            (@"^During your turn, as long as ~ has one or more loyalty counters on (?:him|her|it), (?:he|she|it)'s ", "As long as it's your turn and ~ has one or more loyalty counters on it, ~ is "),
            (@" and copy it\. You may cast the copy", ". Copy it. You may cast the copy"),
            (@"\bsearch your library and/or graveyard for (an? [^.]+? card) and put it onto the battlefield\. If you search your library this way, shuffle\.", "search your library and/or graveyard for $1, put it onto the battlefield, and if you search your library this way, shuffle."),
            (@"\bWhen you don't control an? (legendary [A-Z][a-z]+), ", "When you control no $1s, "),
            (@"^(During your turn), (each [^.]+? card in your graveyard has flashback\.)", "As long as it's your turn, $2"),
            (@"\beach opponent chooses (an? [^.,]+? they control) and exiles it\b", "each opponent exiles $1"),
            (@"\bcopy of that creature except it's\b", "copy of that creature, except it's"),
            (@"^(As long as ~ has [^,.]+ counters on it), it's ", "$1, ~ is "),
            (@"^Whenever (an? [^,.""]*?creature[^,.""]*?) blocks or becomes blocked by ~, ", "Whenever ~ blocks or becomes blocked by $1, "),
            (@"""Whenever (an? [^,.""]*?creature[^,.""]*?) blocks or becomes blocked by (this creature|~), ", "\"Whenever $2 blocks or becomes blocked by $1, "),
            (@"\b(you get (?:\{E\})+), then you may pay\b", "$1. You may pay"),
            (@"^(Whenever equipped creature attacks, draw a card and reveal it\.) The creature gets ([^.]+) where X is that card's mana value\.", "$1 Equipped creature gets $2 where X is the drawn card's mana value."),
            (@"^([^""]*\b(?:with|has|have) )'([^']+\.)'$", "$1\"$2\""),
            (@"\b(create an? (?:legendary )?)((?:white|blue|black|red|green)(?: [a-z]+)* [A-Z][a-z]+ creature token (?:named [^""]+? )?with ""This token's power and toughness are each equal to )", "${1}0/0 $2"),
            (@"\bif a player controls no creatures, sacrifice ~, then put\b", "if a player controls no creatures, sacrifice ~. Then put"),
            (@"\bthen each opponent who has less life than you\b", "then for each opponent who has less life than you"),
            (@"\bexile cards equal to its mana value from the top of target player's library\b", "exile a number of cards equal to its mana value from the top of target player's library"),
            (@"^If your life total is less than your starting life total, (this spell|~) costs \{X\} less to cast, where X is the difference\.$", "$1 costs {X} less to cast, where X is the life you have lost since the game began."),
            (@"\bEquip ([A-Z][a-z]+), ([A-Z][a-z]+), or ([A-Z][a-z]+) (\{\d+\})", "Equip $1 or $2 or $3 $4"),
            (@"\bThen (if a graveyard has twenty or more cards in it, you draw three cards\. Otherwise, )", "$1"),
            (@"^(When ~ dies, put a number of \+1/\+1 counters equal to) its power (on each )", "$1 ~'s power $2"),
            (@"^When ~ dies, put a number of (\+1/\+1 counters) equal to ~'s power on (each creature you control(?: named ~)?)\.$", "When ~ dies, put X $1 on $2, where X is ~'s power."),
            (@"\b(create an? [^.""]+? token) and (put X \+1/\+1 counters on it)\.", "$1. $2."),
            (@"\bcopy all spells you control, then copy all other activated and triggered abilities you control\. You may choose new targets for the copies\.", "copy all spells and abilities you control and you may choose new targets for the copies."),
            (@"\bfor each tapped ([A-Z][a-z]+), ([A-Z][a-z]+), and/or ([A-Z][a-z]+) you control\b", "for each tapped permanent you control that's an $1 or $2 or $3"),
            (@"\badd one mana of any of this creature's colors\b", "add one mana of any of its colors"),
            (@"^Enchanted creature is legendary, (gets? [^.]+)\.$", "Enchanted creature $1 and is legendary."),
            (@"^(Enchanted creature gets [+-]\d+/[+-]\d+), and has ", "$1 and has "),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static string Uncapitalize(string text) => char.ToLowerInvariant(text[0]) + text.Substring(1);

        private static string RewordMoreMiddle(string line)
        {
            foreach (var (from, to) in MoreMiddleRewords) line = from.Replace(line, to);
            foreach (var (from, to) in LateMiddleRewords) line = from.Replace(line, to);
            foreach (var (from, to) in LastMiddleRewords) line = from.Replace(line, to);
            return line;
        }

        // ---------------------------------------------------------------- Whole lines

        /// <summary>The result is false when the line cannot do what it says.</summary>
        private static readonly Reading<object>[] MoreMiddleLines =
        {
            new Reading<object>(@"\{T\}: Reveal any number of (?<what>[a-z]+) cards in your hand\. Add (?<mana>MANA) for each card revealed this way\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                if (filter == null) return null;
                var count = new Amount("the revealed cards", c => c.Controller.Hand.Count(o => filter.Matches(o, c)));
                p._behavior.ManaOptions.Add(new ManaOption(ParseMana(m.Groups["mana"].Value))
                {
                    CountOf = count, After = new Act(c =>
                    {
                        var shown = c.Controller.Hand.Where(o => filter.Matches(o, c)).ToList();
                        if (shown.Count > 0) c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", shown.Select(o => o.Name))}.");
                    })
                });
                return true;
            }),
            new Reading<object>(@"(?<cards>Each creature you control) has (?<list>[a-z ]+ if it's (?:white|blue|black|red|green)(?:,(?: and)? [a-z ]+ if it's (?:white|blue|black|red|green))+)\.", (p, m) =>
            {
                foreach (Match part in Regex.Matches(m.Groups["list"].Value, "(?:^|, (?:and )?)(?<keyword>[a-z ]+?) if it's (?<color>[a-z]+)", Options))
                {
                    if (!p.TryLine($"Each {part.Groups["color"].Value.ToLowerInvariant()} creature you control has {part.Groups["keyword"].Value}.")) return false;
                }
                return true;
            }),
            // "The chosen player" is only known on a card that chooses one.
            new Reading<object>(@"~'s (?<what>power and toughness are each|power is) equal to the number of cards in the chosen player's (?<where>graveyard|hand)\.", (p, m) =>
            {
                if (!p._choosesPlayer) return false;
                var isHand = m.Groups["where"].Value == "hand";
                var count = new Amount("cards of the chosen player", c => c.State.Players.Where(o => c.Remember(c.Source).ChosenPlayerIds.Contains(o.PlayerId)).Sum(o => isHand ? o.Hand.Count : o.Graveyard.Count));
                p._behavior.Power = count;
                if (m.Groups["what"].Value.StartsWith("power and", StringComparison.OrdinalIgnoreCase)) p._behavior.Toughness = count;
                return true;
            }),
            // Two sentences about the same cards are two abilities.
            new Reading<object>(@"(?<who>[^.,]+) (?<one>gets? \+\d+/\+\d+)\. As long as (?<if>[^,.]+), they also have (?<more>[a-z, ]+)\.", (p, m) =>
                p.TryLine($"{m.Groups["who"].Value} {m.Groups["one"].Value}.") && p.TryLine($"As long as {m.Groups["if"].Value}, {Uncapitalize(m.Groups["who"].Value)} have {m.Groups["more"].Value}.")),
            new Reading<object>(@"(?<who>Enchanted creature|Equipped creature) is legendary, (?<one>gets \+\d+/\+\d+), and (?<two>has [a-z, ]+)\.", (p, m) =>
                p.TryLine($"{m.Groups["who"].Value} is legendary.") && p.TryLine($"{m.Groups["who"].Value} {m.Groups["one"].Value} and {m.Groups["two"].Value}.")),
            // Types that also count for spells and for cards outside the battlefield.
            new Reading<object>(@"(?<who>(?<kind>(?:Other c|C)reatures|Lands|Nonland permanents) you control)(?<cards> and [a-z ]+ cards you own that aren't on the battlefield)? (?<are>are [A-Za-z]+ in addition to their other types)\.(?<same> The same is true for (?:creature|permanent) spells you control and (?:creature|nonland permanent) cards you own that aren't on the battlefield\.)?", (p, m) =>
            {
                var ability = m.Groups["cards"].Success == m.Groups["same"].Success ? null : p.ParseModification($"{m.Groups["who"].Value} {m.Groups["are"].Value}", m.Value);
                if (ability == null) return null;
                ability.AppliesInAllZones = true;
                ability.CardsElsewhere = m.Groups["kind"].Value.ToLowerInvariant() switch
                {
                    "creatures" or "other creatures" => looks => looks.HasType("Creature"),
                    "lands" => looks => looks.HasType("Land"),
                    _ => looks => !looks.HasType("Land") && !looks.HasType("Instant") && !looks.HasType("Sorcery")
                };
                p._behavior.Statics.Add(ability);
                return true;
            }),
            // Two texts in quotes are two abilities.
            new Reading<object>(@"(?<who>(?:Enchanted creature|Equipped creature|Commander creatures you own|Creatures you control) (?:has|have)) ""(?<one>[^""]+?)\.?"" and ""(?<two>[^""]+)""\.?", (p, m) =>
                p.TryLine($"{m.Groups["who"].Value} \"{m.Groups["one"].Value}.\"") && p.TryLine($"{m.Groups["who"].Value} \"{m.Groups["two"].Value}\"")),
            new Reading<object>(@"Equip—Pay (?<mana>MANA) or (?<other>[^.]+)\.", (p, m) =>
                p.TryEquip(m.Groups["mana"].Value, TargetSpec.YourCreature, m.Value) && p.TryEquip(Wording.Capitalize(m.Groups["other"].Value), TargetSpec.YourCreature, m.Value)),
            // A card that names itself in the ability of a token means the kind of planeswalker that it is.
            new Reading<object>(@"(?<before>.+ on each )~( you control.+)", (p, m) =>
            {
                var type = p._typeLine.Contains("Planeswalker —") ? p._typeLine.Substring(p._typeLine.IndexOf('—') + 1).Trim() : null;
                return type == null || type.Contains(' ') ? null : (object)p.TryLine($"{m.Groups["before"].Value}{type}{m.Groups[1].Value}");
            }),
        };

        private bool TryMoreMiddleLine(string line) => (ReadFrom(MoreMiddleLines, line) ?? ReadFrom(LateMiddleLines, line) ?? ReadFrom(LastMiddleLines, line) ?? ReadFrom(LastMiddleCastingLines, line) ?? ReadFrom(LastMiddleStackLines, line) ?? ReadFrom(LastMiddleSingleLines, line)) is bool isDone && isDone;

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] MoreMiddleStaticRules =
        {
            new StaticRule(@"Equip abilities of ~ cost \{(?<n>\d+)\} less to activate|~'s equip abilities cost \{(?<n>\d+)\} less to activate", (p, m) =>
                Only(m, new RuleChange(RuleType.AbilitiesCostLess) { Player = Side.Any, OnlyEquip = true, Cards = p.ParseRuleCards("~"), Amount = int.Parse(m.Groups["n"].Value) })),
            new StaticRule(@"Each creature with one or more counters on it can't attack you(?<walkers> or planeswalkers you control)? unless its controller pays \{X\}, where X is the number of counters on that creature", (p, m) =>
                Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, AmountFor = card => card.Counters.Values.Sum(), OnlyToPlayers = !m.Groups["walkers"].Success })),
            new StaticRule(@"(?<type>[A-Z][a-z]+) counters can't be removed from (?<cards>permanents your opponents control)", (p, m) =>
                p.ParsePermanents(m.Groups["cards"].Value) is CardFilter filter ? Only(m, new RuleChange(RuleType.KeepsCounters) { Player = Side.Any, Cards = filter, CounterType = m.Groups["type"].Value.ToLowerInvariant() }) : null),
            new StaticRule(@"(?<cards>~|equipped creature|enchanted creature) gets \+(?<p>\d+)/\+(?<t>\d+) for each (?<each>counter on (?:it|~)|other creature you control that shares a creature type with it)", (p, m) =>
            {
                var isHost = !m.Groups["cards"].Value.StartsWith("~", StringComparison.Ordinal);
                var isCounter = m.Groups["each"].Value.StartsWith("counter", StringComparison.OrdinalIgnoreCase);
                var each = new Amount(m.Groups["each"].Value, c =>
                {
                    var card = isHost ? c.Source.AttachedToId is int id ? c.State.GetCard(id) : null : c.Source;
                    if (card == null) return 0;
                    return isCounter ? card.Counters.Values.Sum() : c.State.GetPlayer(c.ControllerId).Battlefield.Count(o => o != card && o.IsCreature && o.SharesCreatureType(card));
                });
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = p.ParseRuleCards(m.Groups["cards"].Value), Change = new Modification { Power = each.Times(int.Parse(m.Groups["p"].Value)), Toughness = each.Times(int.Parse(m.Groups["t"].Value)) } } };
            }),
            new StaticRule(@"if a creature you control would explore, instead it explores\. it explores", (p, m) => Only(m, new RuleChange(RuleType.ExploresAgain) { Player = Side.You })),
            new StaticRule(@"if an? (?<what>[^,]*?creature[^,]*?) would die, (?:instead exile (?:it|that card) and create an? (?<token>[^.]+ token)|exile it with an? (?<type>[a-z]+) counter on it instead)", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                if (cards == null) return null;
                var instead = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = cards, OnlyFromBattlefield = true };
                if (m.Groups["type"].Success) instead.AfterExile = (game, card) => game.AddCounters(card.InstanceId, m.Groups["type"].Value.ToLowerInvariant(), 1);
                else
                {
                    var token = p.ParseTokenDefinition(m.Groups["token"].Value);
                    if (token == null) return null;
                    instead.AlsoCreates = token;
                }
                return new[] { new StaticAbility(m.Value) { Replacement = instead } };
            }),
            new StaticRule(@"the first activated ability (?:of an? (?<what>[a-z]+) )?you activate (?<when>each turn|during your turn)(?<target> that targets a creature you control)? costs \{(?<n>\d+)\} less to activate", (p, m) =>
            {
                var filter = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : null;
                if (m.Groups["what"].Success && filter == null) return null;
                var (onlyYourTurn, needsTarget) = (m.Groups["when"].Value.StartsWith("during", StringComparison.OrdinalIgnoreCase), m.Groups["target"].Success);
                // It may have been sacrificed for that. Mana abilities count, too.
                bool Counts(TriggerEvent e, EffectContext c) => e.PlayerId == c.ControllerId && (filter == null || (e.Snapshot != null && filter.MatchesSnapshot(e.Snapshot, c))) &&
                    (e.Type == TriggerType.ActivatesAbility ? !needsTarget || e.Item?.Targets.Any(t => t.CardId is int id && c.State.GetCard(id) is var card && card.IsCreature && card.ControllerId == c.ControllerId) == true
                        : e.Type == TriggerType.ActivatesManaAbility && !needsTarget);
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Condition = new Condition("the first one this turn", c => (!onlyYourTurn || c.State.ActivePlayerId == c.ControllerId) && !c.State.History.Any(e => Counts(e, c))),
                        Rule = new RuleChange(RuleType.AbilitiesCostLess)
                        {
                            Player = Side.You, Cards = filter, Amount = int.Parse(m.Groups["n"].Value), Number = int.Parse(m.Groups["n"].Value), IfTarget = needsTarget ? CardFilter.YourCreatures : null, IsForFirst = true
                        }
                    }
                };
            }),
            new StaticRule(@"your devotion to each color and each combination of colors is increased by (?<n>one|two)", (p, m) => Only(m, new RuleChange(RuleType.MoreDevotion) { Player = Side.You, Number = WordIn(m, "n") })),
            new StaticRule(@"(?<what>[A-Z][a-z]+s your opponents control) can't block, and they can't attack you or planeswalkers you control", (p, m) =>
            {
                var (one, two) = (p.ParseStaticRules($"{m.Groups["what"].Value} can't block"), p.ParseStaticRules($"{m.Groups["what"].Value} can't attack you or planeswalkers you control"));
                return one == null || two == null ? null : one.Concat(two).ToArray();
            }),
            new StaticRule(@"each spell that would cost less than (?<n>three|two) mana to cast costs \k<n> mana to cast", (p, m) => Only(m, new RuleChange(RuleType.LeastSpellCost) { Player = Side.Any, Number = WordIn(m, "n") })),
            new StaticRule(@"if a land is tapped for two or more mana, it produces \{(?<color>[WUBRGC])\} instead of any other type and amount", (p, m) =>
                Only(m, new RuleChange(RuleType.LandsProduceOnly) { OnlyFor = ParseManaLetter(m.Groups["color"].Value), Number = 2 })),
            new StaticRule(@"each spell a player casts costs (?<n>\{\d+\}) more to cast for each other spell that player has cast this turn", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    CostChange = new CostChange(new CardFilter("spells"), Side.Any, null, ManaCost.Parse(m.Groups["n"].Value))
                    {
                        TimesForCaster = player => player.Game.History.Count(e => e.Type == TriggerType.CastSpell && e.PlayerId == player.PlayerId)
                    }
                }
            }),
            new StaticRule(@"players can't untap more than (?<n>two|three) permanents during their untap steps", (p, m) => Only(m, new RuleChange(RuleType.UntapLimit) { Cards = new CardFilter("permanents"), Number = WordIn(m, "n") })),
            new StaticRule(@"spells and abilities your opponents control can't cause you to sacrifice permanents", (p, m) => Only(m, new RuleChange(RuleType.CannotMakeYou) { Player = Side.You, Keyword = "sacrifice" })),
            new StaticRule(@"you may look at an additional (?<n>two|three) cards each time you surveil", (p, m) => Only(m, new RuleChange(RuleType.SurveilsMore) { Player = Side.You, Number = WordIn(m, "n") })),
            new StaticRule(@"planeswalkers' loyalty abilities you activate cost an additional \[\+(?<n>\d)\] to activate", (p, m) =>
                Only(m, new RuleChange(RuleType.LoyaltyCostsMore) { Player = Side.You, Number = int.Parse(m.Groups["n"].Value) })),
            new StaticRule(@"each spell you cast has (?<keyword>split second) if mana from an artifact was spent to cast it", (p, m) => Only(m, new RuleChange(RuleType.SpellsHaveKeyword)
            {
                Player = Side.You, Keyword = Capitalize(m.Groups["keyword"].Value), Cards = new CardFilter("spells paid with an artifact") { Where = (card, _) => card.ArtifactMana > 0 }
            })),
            new StaticRule(@"(?:each )?(?<what>.+?) enters? with an additional (?<type>[+-]1/[+-]1|[a-z]+) counter on (?:it|them) for each mana from an artifact source spent to cast (?:it|them)", (p, m) =>
                p.EntersWithExtra(m, card => card.ArtifactMana)),
            new StaticRule(@"each (?<what>.+?) enters with an additional (?<type>[+-]1/[+-]1) counter on it if its mana value is (?<most>\d+) or less\. Otherwise, it enters with (?<n>two|three) additional \k<type> counters on it", (p, m) =>
                p.EntersWithExtra(m, card => card.ManaValue <= int.Parse(m.Groups["most"].Value) ? 1 : WordIn(m, "n"))),
            new StaticRule(@"each (?<what>.+?) has bloodthirst (?<n>\d+)", (p, m) =>
            {
                m = Regex.Match(m.Value + " +1/+1", @"^each (?<what>.+?) has bloodthirst (?<n>\d+) (?<type>.+)$", Options);
                return p.EntersWithExtra(m, card => card.Game.History.Any(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId is int id && id != card.ControllerId) ? int.Parse(m.Groups["n"].Value) : 0);
            }),
            new StaticRule(@"if a source would deal damage to the chosen player or a permanent they control, it deals (?<times>double|triple) that damage instead", (p, m) => !p._choosesPlayer ? null
                : Only(m, new RuleChange(RuleType.Damage) { Times = m.Groups["times"].Value == "double" ? 2 : 3, HarmsChosenPlayer = true })),
            new StaticRule(@"if a source you control would deal (?<kind>noncombat )?damage to an opponent or a permanent an opponent controls, instead it deals that much damage plus X, where X is (?<x>~'s power|[^.]+)", (p, m) =>
                p.ParseExpression(m.Groups["x"].Value) is Amount more ? Only(m, new RuleChange(RuleType.Damage) { Player = Side.You, Harmed = Side.Opponent, Amount = more, OnlyNoncombat = m.Groups["kind"].Success }) : null),
            new StaticRule(@"(?<once>once during each of your turns, )you may (?<how>play a land or cast a permanent spell|cast an? (?<what>[a-z ]*?spell)) from among cards in your graveyard that were (?<came>milled|put there from your library|put there from anywhere other than the battlefield) this turn", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Success ? m.Groups["what"].Value : "permanent spell");
                if (spells == null) return null;
                var came = m.Groups["came"].Value.ToLowerInvariant();
                var inner = spells.Value.Filter;
                bool Fits(CardInstance card, EffectContext c) => c.State.History.Any(e => e.Card == card && e.Snapshot != null && card.ZoneChangeCount == e.Snapshot.ZoneChangeCount &&
                    (came == "milled" ? e.Type == TriggerType.Mills : e.Type == TriggerType.PutIntoGraveyard && (came.EndsWith("library", StringComparison.Ordinal) ? e.CameFrom == ZoneType.Library : e.CameFrom != ZoneType.Battlefield)));
                var limit = new object();
                RuleChange Create(CardFilter filter) => new RuleChange(RuleType.PlayFromZone)
                {
                    Player = Side.You, Zone = ZoneType.Graveyard, IsOncePerTurn = true, SharedLimit = limit, Cards = new CardFilter("those cards") { Where = (card, c) => Fits(card, c) && filter?.Matches(card, c) != false }
                };
                var rules = new List<StaticAbility>();
                if (m.Groups["how"].Value.StartsWith("play", StringComparison.OrdinalIgnoreCase))
                {
                    var lands = Create(null);
                    lands.ForLands = true;
                    rules.Add(new StaticAbility(m.Value) { Rule = lands, Condition = Condition.YourTurn });
                }
                var cast = Create(inner);
                cast.ForSpells = true;
                rules.Add(new StaticAbility(m.Value) { Rule = cast, Condition = Condition.YourTurn });
                return rules.ToArray();
            }),
            new StaticRule(@"commander creatures you own (?:have ""~ enters|enter) with an additional \+1/\+1 counter on (?:it|them)\.?""?", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters)
                    {
                        Cards = new CardFilter("commander creatures you own", "Creature") { Where = (card, c) => card.IsCommander && card.OwnerId == c.ControllerId }, CounterType = CounterType.PlusOnePlusOne, AmountFor = _ => 1
                    }
                }
            }),
            new StaticRule(@"players can't pay life or sacrifice (?<what>creatures|nonland permanents) to cast spells or activate abilities", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? Only(m, new RuleChange(RuleType.CannotPayWith) { Player = Side.Any, Cards = filter }) : null),
            new StaticRule(@"if an opponent would draw two or more cards, instead you and that player each draw a card", (p, m) => Only(m, new RuleChange(RuleType.SharesDraws) { Player = Side.Opponent })),
            // "He's a 3/4 Ninja creature": nothing else any more, so that damage takes no loyalty from him.
            new StaticRule(@"~ is an? (?<power>\d+)/(?<toughness>\d+) (?<type>[A-Z][a-z]+) creature(?: and has (?<keyword>hexproof|indestructible|flying|trample|haste|vigilance|lifelink|menace|deathtouch))?", (p, m) =>
            {
                var keyword = m.Groups["keyword"].Success ? Capitalize(m.Groups["keyword"].Value) : null;
                if (Subtypes.Find(m.Groups["type"].Value) is not string type) return null;
                return new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Source, Change = new Modification
                        {
                            ReplacesTypes = true, AddTypes = new[] { "Creature", type }, SetPower = int.Parse(m.Groups["power"].Value), SetToughness = int.Parse(m.Groups["toughness"].Value),
                            Keywords = keyword == null ? Array.Empty<string>() : new[] { keyword }
                        }
                    }
                };
            }),
            new StaticRule(@"each other (?<what>[^,.]+?) enters with an additional (?<type>[+-]1/[+-]1) counter on it", (p, m) =>
            {
                var rules = p.EntersWithExtra(m, _ => 1);
                if (rules != null) rules[0].Replacement.Cards.ExcludesSource = true;
                return rules;
            }),
            new StaticRule(@"each non-(?<not>[A-Z][a-z]+) (?<what>instant and sorcery) card in your graveyard has flashback\. The flashback cost is equal to (?:that card's|its) mana cost", (p, m) =>
            {
                var (rule, type) = (p.CreateGraveyardRule(m, null, Keyword.Flashback), Subtypes.Find(m.Groups["not"].Value));
                if (rule == null || type == null) return null;
                var before = rule.Cards.Where;
                rule.Cards.Where = (card, c) => before?.Invoke(card, c) != false && !card.Effective.HasType(type);
                return Only(m, rule);
            }),
            new StaticRule(@"(?<main>enchanted creature gets [^.]+?) and is legendary", (p, m) =>
            {
                if (p.ParseModification(m.Groups["main"].Value, m.Value) is not StaticAbility main) return null;
                return new[] { main, new StaticAbility(m.Value) { AppliesTo = main.AppliesTo, Cards = main.Cards, Change = new Modification { AddTypes = new[] { "Legendary" } } } };
            }),
        };

        /// <summary>Permanents that enter with a number of counters that depends on each of them.</summary>
        private StaticAbility[] EntersWithExtra(Match m, Func<CardInstance, int> count)
        {
            var filter = ParsePermanents(Regex.Replace(m.Groups["what"].Value, " and (?=creature )", " or "));
            return filter == null ? null
                : new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = filter, CounterType = m.Groups["type"].Value, AmountFor = count } } };
        }

        // ---------------------------------------------------------------- Conditions

        private static readonly Reading<Condition>[] MoreMiddleConditions =
        {
            new Reading<Condition>("this is the first or second time this ability has resolved this turn", (p, m) => new Condition(m.Value, c => c.Item?.Ability != null && c.CountResolutions() <= 2)),
            new Reading<Condition>("(?<cards>its|that creature's) (?<stat>power|toughness) is (?<how>less|greater) than ~'s (?<other>power|toughness)", (p, m) =>
            {
                var cards = m.Groups["cards"].Value.Equals("its", StringComparison.OrdinalIgnoreCase) ? p._scope.It : p._scope.That;
                if (cards == null) return null;
                var (isPower, isLess, ofPower) = (m.Groups["stat"].Value == "power", m.Groups["how"].Value == "less", m.Groups["other"].Value == "power");
                return new Condition(m.Value, c => cards.Recall(c).Select(c.Remember).Any(o =>
                {
                    var own = c.Remember(c.Source);
                    var difference = (isPower ? o.Power : o.Toughness) - (ofPower ? own.Power : own.Toughness);
                    return isLess ? difference < 0 : difference > 0;
                }));
            }),
            new Reading<Condition>("there are no (?<type>[a-z]+) counters on ~", (p, m) => new Condition(m.Value, c => c.CountOnSource(m.Groups["type"].Value.ToLowerInvariant()) == 0)),
            new Reading<Condition>("there are ten or more creature cards total in all graveyards", (p, m) => new Condition(m.Value, c => c.State.Players.Sum(o => o.Graveyard.Count(card => card.Face.IsCreature)) >= 10)),
            new Reading<Condition>("that creature had to attack this combat", (p, m) => p._scope.That == null ? null : new Condition(m.Value, c => c.Trigger?.Card is CardInstance card && c.State.Combat?.HadToAttack.Contains(card.InstanceId) == true)),
            new Reading<Condition>("you control an? (?<list>[^,.]+, an? [^,.]+, or an? [^,.]+)", (p, m) =>
            {
                var filters = Regex.Split(m.Groups["list"].Value, ", (?:or )?an? ", Options).Select(p.ParsePermanents).ToList();
                return filters.Contains(null) ? null : new Condition(m.Value, c => c.Controller.Battlefield.Any(card => filters.Any(f => f.Matches(card, c))));
            }),
            new Reading<Condition>("(?:~|it) is your Ring-bearer and the Ring has tempted you (?<n>two|three|four) or more times this game", (p, m) =>
                new Condition(m.Value, c => c.Controller.RingBearer == c.Source && c.Controller.TimesTempted >= WordIn(m, "n"))),
            new Reading<Condition>("they don't have any (?<type>poison|rad) counters", (p, m) => p._scope.ThatPlayer is not PlayerSet who ? null
                : new Condition(m.Value, c => who.Find(c).All(o => (m.Groups["type"].Value == "poison" ? o.PoisonCounters : o.GetCounters(m.Groups["type"].Value)) == 0))),
            new Reading<Condition>("(?<one>the gift was promised|~ was kicked) and that creature isn't legendary", (p, m) =>
            {
                var (one, cards) = (p.ParseCondition(m.Groups["one"].Value), p._scope.That ?? p._scope.It);
                return one == null || cards == null ? null : new Condition(m.Value, c => one.IsMet(c) && cards.Recall(c).Any(o => !c.Remember(o).Looks.HasType("Legendary")));
            }),
            new Reading<Condition>("a graveyard has (?<n>twenty|ten) or more cards in it", (p, m) => new Condition(m.Value, c => c.State.Players.Any(o => o.Graveyard.Count >= (m.Groups["n"].Value == "ten" ? 10 : 20)))),
            new Reading<Condition>("it has the greatest power or is tied for greatest power among creatures on the battlefield", (p, m) => !((p._scope.That ?? p._scope.It) is CardSet cards) ? null : new Condition(m.Value, c =>
                cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).Any(o => o.Power >= c.State.Battlefield.Where(b => b.IsCreature).Max(b => b.Power)))),
            new Reading<Condition>("(?:~|it) has an (?<how>even|odd) number of counters on it", (p, m) => new Condition(m.Value, c => c.SourceCounters.Values.Sum() % 2 == (m.Groups["how"].Value == "even" ? 0 : 1))),
            new Reading<Condition>("(?:~|it|this creature|this token) isn't a token", (p, m) => new Condition(m.Value, c => !c.Source.IsToken)),
            new Reading<Condition>("you(?:'ve| have)? sacrificed an? (?<what>[^,.]+?) this turn", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is not CardFilter filter ? null
                : new Condition(m.Value, c => c.State.History.Any(e => e.Type == TriggerType.Sacrificed && e.PlayerId == c.ControllerId && e.Snapshot != null && filter.MatchesSnapshot(e.Snapshot, c)))),
            new Reading<Condition>("your life total is at least (?<n>\\d+) greater than your starting life total", (p, m) =>
                new Condition(m.Value, c => c.Controller.Life >= c.State.Rules.StartingLife + int.Parse(m.Groups["n"].Value))),
            new Reading<Condition>("there are cards exiled with (?:it|~)", (p, m) => new Condition(m.Value, c => FindExiledWith(c).Any(o => o.Zone == ZoneType.Exile))),
            new Reading<Condition>("it targets one or more other permanents you control", (p, m) => !p._scope.IsAboutCastSpell ? null : new Condition(m.Value, c => MiddleScripts.FindTargetsOf(c).Any(o => o != c.Source && o.ControllerId == c.ControllerId))),
            new Reading<Condition>("(?:they|that player) didn't attack you that turn", (p, m) => p._scope.ThatPlayer is not PlayerSet who ? null : new Condition(m.Value, c =>
            {
                var ids = who.Find(c).Select(o => (int?)o.PlayerId).ToList();
                return !c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Snapshot != null && ids.Contains(e.Snapshot.ControllerId) && e.Snapshot.Attacks.PlayerId == c.ControllerId);
            })),
            new Reading<Condition>("it's your turn and (?<if>.+)", (p, m) => p.ParseCondition(m.Groups["if"].Value) is Condition more ? new Condition(m.Value, c => c.State.ActivePlayerId == c.ControllerId && more.IsMet(c)) : null),
            new Reading<Condition>("a player controls no (?<what>creatures|lands|artifacts)", (p, m) => p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter
                ? new Condition(m.Value, c => c.State.LivingPlayers.Any(o => !o.Battlefield.Any(card => filter.Matches(card, c)))) : null),
        };

        // ---------------------------------------------------------------- Kinds of cards

        /// <summary>What is left after a kind of cards stands in the group "noun".</summary>
        private static readonly Reading<Func<CardInstance, EffectContext, bool>>[] MoreMiddleQualifiers =
        {
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+? cards?) with mana value (?:less than (?<power>~'s power)|less than or equal to the amount of life you lost this turn)(?<zone> from .+)?", (p, m) =>
            {
                if (m.Groups["power"].Success) return (card, c) => card.ManaValue < c.Source.Power;
                var lost = p.ParseExpression("the amount of life you lost this turn");
                return lost == null ? null : (card, c) => card.ManaValue <= lost.Evaluate(c);
            }),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) with another Aura attached to it", (p, m) => (card, c) => c.State.Battlefield.Any(o => o != c.Source && o.IsAura && o.AttachedToId == card.InstanceId)),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+? cards? in an opponent's graveyard) that (?:was|were) put there from their library this turn", (p, m) => (card, c) =>
                c.State.History.Any(e => e.Type == TriggerType.PutIntoGraveyard && e.Card == card && e.CameFrom == ZoneType.Library && card.ZoneChangeCount == e.Snapshot?.ZoneChangeCount)),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) that shares? (?:a|at least one) creature type with (?<with>it|that creature)", (p, m) =>
            {
                var other = m.Groups["with"].Value == "it" ? p._scope.It : p._scope.That;
                return other == null ? null : (card, c) => other.Recall(c).Any(o => LibraryPiles.Share(card.Effective, c.Remember(o).Looks, "creature type"));
            }),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) controlled by a player who was dealt combat damage by (?<n>two|three|four) or more (?<what>[A-Z][a-z]+)s this turn", (p, m) =>
            {
                var (type, n) = (m.Groups["what"].Value, WordIn(m, "n"));
                return (card, c) => c.State.History.Where(e => e.Type == TriggerType.DealsCombatDamage && e.PlayerId == card.ControllerId && !e.IsAllDamage && e.Snapshot?.Looks.HasType(type) == true).Select(e => e.Card).Distinct().Count() >= n;
            }),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) that shares? a creature type with the sacrificed creature", (p, m) => p._scope.Sacrificed is not CardSet sacrificed ? null
                : (card, c) => sacrificed.Recall(c).Any(o => LibraryPiles.Share(card.Effective, c.Remember(o).Looks, "creature type"))),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) that saddled (?:it|~) this turn", (p, m) => (card, c) => c.Remember(c.Source).SaddledBy.Contains((card.InstanceId, card.ZoneChangeCount))),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) that (?:are|is) (?<one>[A-Z][a-z]+)(?:,| and/or|, and/or) (?<two>[A-Z][a-z]+)", (p, m) =>
            {
                var types = new[] { "one", "two" }.Select(g => Subtypes.Find(m.Groups[g].Value)).ToList();
                return types.Contains(null) ? null : (card, _) => types.Any(card.Effective.HasType);
            }),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) (?:that's |that are |that is )?attacking (?<whom>that player|your opponents and/or planeswalkers they control)", (p, m) =>
            {
                var who = m.Groups["whom"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? p._scope.ThatPlayer : PlayerSet.Opponents;
                var alsoWalkers = who == PlayerSet.Opponents;
                return who == null ? null : (card, c) => c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == card.InstanceId) is { } attack &&
                    (alsoWalkers || attack.Target.PlayerId != null) && who.Find(c).Any(o => o.PlayerId == attack.DefendingPlayerId);
            }),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>[^,.]*?creatures?[^,.]*?) that didn't attack this turn", (p, m) => (card, c) =>
                !c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card == card && e.Snapshot?.ZoneChangeCount == card.ZoneChangeCount)),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+? cards? in a graveyard) that was milled this turn", (p, m) => (card, c) =>
                c.State.History.Any(e => e.Type == TriggerType.Mills && e.Card == card && card.ZoneChangeCount == e.Snapshot?.ZoneChangeCount)),
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+?) named ~", (p, m) =>
            {
                var name = p._name;
                return (card, _) => card.IsNamed(name);
            }),
        };

        private bool AddMoreMiddleQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            if (!_isSeldom) return false;
            foreach (var reading in MoreMiddleQualifiers.Concat(LateMiddleQualifiers).Concat(LastMiddleQualifiers).Concat(_isLast ? NewSetQualifiers : Array.Empty<Reading<Func<CardInstance, EffectContext, bool>>>()))
            {
                if (!reading.TryApply(this, text, out var fits, out var match) || fits == null) continue;
                conditions.Add(fits);
                text = match.Groups["noun"].Value + match.Groups["zone"].Value;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Amounts

        private static readonly Reading<Amount>[] MoreMiddleAmounts =
        {
            new Reading<Amount>("(?:~'s|its) loyalty", (p, m) => Amount.CountersOn(CardSet.Source, CounterType.Loyalty)),
            // After "draw a card and reveal it". The card is what was selected.
            new Reading<Amount>("the drawn card's mana value", (p, m) => new Amount(m.Value, c => c.Selected.Select(id => c.State.GetCard(id).ManaValue).DefaultIfEmpty(0).Max())),
            new Reading<Amount>("the greatest mana value among your commanders", (p, m) => new Amount(m.Value, c => c.State.Cards.Where(o => o.IsCommander && o.OwnerId == c.ControllerId).Select(o => o.ManaValue).DefaultIfEmpty(0).Max())),
            new Reading<Amount>("the number of opponents that were dealt combat damage this turn", (p, m) => new Amount(m.Value, c =>
                c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.IsCombatDamage && e.PlayerId is int id && id != c.ControllerId).Select(e => e.PlayerId).Distinct().Count())),
            new Reading<Amount>("the number of nonland cards milled this way", (p, m) => new Amount(m.Value, c =>
                c.State.History.Count(e => e.Type == TriggerType.Mills && Equals(e.Moment, c.Trigger?.Moment) && e.Snapshot?.Looks.HasType("Land") != true))),
            new Reading<Amount>("the sacrificed (?:enchantment|land|token|vehicle|equipment)'s (?<stat>power|toughness|mana value)", (p, m) => p._scope.Sacrificed == null ? null
                : m.Groups["stat"].Value == "power" ? Amount.PowerOf(p._scope.Sacrificed) : m.Groups["stat"].Value == "toughness" ? Amount.ToughnessOf(p._scope.Sacrificed) : Amount.ManaValueOf(p._scope.Sacrificed)),
            new Reading<Amount>("the amount of damage dealt to (?:it|~) this turn", (p, m) => new Amount(m.Value, c => c.State.History.Where(e => e.Type == TriggerType.IsDealtDamage && !e.IsAllDamage && c.HappenedToSource(e)).Sum(e => e.Amount))),
            new Reading<Amount>("the (?:amount of )?damage dealt to (?<who>target opponent|that player) this turn", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new Amount(m.Value, c =>
                {
                    var ids = who.Find(c).Select(o => (int?)o.PlayerId).ToList();
                    return c.State.History.Where(e => e.Type == TriggerType.PlayerIsDealtDamage && ids.Contains(e.PlayerId)).Sum(e => e.Amount);
                });
            }),
            new Reading<Amount>("the number of lands defending player controls", (p, m) => new Amount(m.Value, c =>
            {
                var attack = c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == c.Source.InstanceId);
                return attack == null ? 0 : c.State.GetPlayer(attack.DefendingPlayerId).Battlefield.Count(o => o.Effective.HasType("Land"));
            })),
            new Reading<Amount>("the number of players who control more lands than you", (p, m) => new Amount(m.Value, c =>
            {
                static int Lands(PlayerState player) => player.Battlefield.Count(o => o.Effective.HasType("Land"));
                return c.State.LivingPlayers.Count(o => Lands(o) > Lands(c.Controller));
            })),
            new Reading<Amount>("the total number of rad counters among players", (p, m) => new Amount(m.Value, c => c.State.LivingPlayers.Sum(o => o.GetCounters("rad")))),
            new Reading<Amount>("the number of kinds? of counters? on (?<what>it|~)", (p, m) =>
            {
                var cards = m.Groups["what"].Value == "~" ? p._scope.This : p._scope.It;
                return cards == null ? null : new Amount(m.Value, c => cards.Recall(c).Take(1).Sum(o => c.Remember(o).Counters.Count(n => n.Value > 0)));
            }),
            new Reading<Amount>("the amassed Army's power", (p, m) => Amount.PowerOf(CardSet.Selected)),
            new Reading<Amount>("the greatest power among creatures sacrificed this way", (p, m) => new Amount(m.Value, c => c.MovedCards.Where(o => o.From == ZoneType.Battlefield && o.Card.Looks.HasType("Creature")).Select(o => o.Card.Power).DefaultIfEmpty(0).Max())),
            new Reading<Amount>("the number of (?<type>[a-z]+) counters? removed this way", (p, m) => Amount.ThatMany),
            new Reading<Amount>("the number of creatures that were exiled under your opponents' control this turn", (p, m) => new Amount(m.Value, c => c.State.History.Count(e =>
                e.Type == TriggerType.LeavesBattlefield && e.MovesTo == ZoneType.Exile && e.Snapshot?.Looks.HasType("Creature") == true && e.Snapshot.ControllerId != c.ControllerId))),
            new Reading<Amount>("the number of noncreature spells (?<who>they've|that player has) cast this turn", (p, m) => p._scope.ThatPlayer is not PlayerSet who ? null : new Amount(m.Value, c =>
            {
                var ids = who.Find(c).Select(o => (int?)o.PlayerId).ToList();
                return c.State.History.Count(e => e.Type == TriggerType.CastSpell && ids.Contains(e.PlayerId) && e.Snapshot?.Looks.HasType("Creature") != true);
            })),
            new Reading<Amount>("the number of cards (?:they|that player) owns? in exile with an? (?<type>[a-z]+) counter on (?:it|them)", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return p._scope.ThatPlayer is not PlayerSet who ? null : new Amount(m.Value, c => who.Find(c).Sum(o => c.State.Cards.Count(card => card.OwnerId == o.PlayerId && card.Zone == ZoneType.Exile && card.GetCounters(type) > 0)));
            }),
            new Reading<Amount>("the number of players? who (?:has|have) lost the game", (p, m) => new Amount(m.Value, c => c.State.Players.Count(o => o.HasLost))),
            new Reading<Amount>("the number of times you descended this turn", (p, m) => new Amount(m.Value, c => c.State.History.Count(e =>
                e.Type == TriggerType.PutIntoGraveyard && e.Card?.IsToken == false && e.Card.OwnerId == c.ControllerId && e.Snapshot?.Face.IsPermanent == true))),
            new Reading<Amount>("the number of counters? it had on it", (p, m) => new Amount(m.Value, c => c.Trigger?.Snapshot?.Counters.Values.Sum() ?? 0)),
            new Reading<Amount>("the number of opponents dealt damage this way", (p, m) => new Amount(m.Value, c => c.State.History.Where(e =>
                e.Type == TriggerType.DealsCombatDamage && Equals(e.Moment, c.Trigger?.Moment) && e.PlayerId is int id && id != c.ControllerId).Select(e => e.PlayerId).Distinct().Count())),
            new Reading<Amount>("the life you have lost since the game began", (p, m) => new Amount(m.Value, c => Math.Max(0, c.State.Rules.StartingLife - c.Controller.Life))),
            new Reading<Amount>("the number of (?<noun>creatures?) that player controls that didn't attack this turn", (p, m) => p._scope.ThatPlayer is not PlayerSet who ? null : new Amount(m.Value, c => who.Find(c).Sum(o =>
                o.Battlefield.Count(card => card.IsCreature && !c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card == card && e.Snapshot?.ZoneChangeCount == card.ZoneChangeCount))))),
            new Reading<Amount>("the number of (?<type>[+-]1/[+-]1) counters? you've put on creatures under your control this turn", (p, m) => new Amount(m.Value, c => c.State.History.Where(e =>
                e.Type == TriggerType.CounterPlaced && e.DoneBy == c.ControllerId && e.PlayerId == c.ControllerId && e.CounterType == m.Groups["type"].Value && e.Snapshot?.Looks.HasType("Creature") == true).Sum(e => e.Amount))),
            new Reading<Amount>("the number of creatures? you controlled that died this turn", (p, m) => new Amount(m.Value, c => c.State.History.Count(e => e.Type == TriggerType.Dies && e.Snapshot?.ControllerId == c.ControllerId))),
            new Reading<Amount>("the number of (?<tapped>tapped )?(?<list>[A-Z][a-z]+s?(?:, [A-Z][a-z]+s?)*,? (?:and/or|or) [A-Z][a-z]+s?) you control", (p, m) =>
            {
                var types = Regex.Split(m.Groups["list"].Value, ",? (?:and/or|or) |, ").Select(Subtypes.Find).ToList();
                return types.Contains(null) ? null : new Amount(m.Value, c => c.Controller.Battlefield.Count(o => (o.IsTapped || !m.Groups["tapped"].Success) && types.Any(o.Effective.HasType)));
            }),
        };

        // ---------------------------------------------------------------- Events

        private static readonly Reading<List<TriggerCondition>>[] MoreMiddleEvents =
        {
            new Reading<List<TriggerCondition>>("you cast an? (?<what>.*?spell) that shares a creature type with ~", (p, m) => Demand(p.ParseEvent($"you cast a {m.Groups["what"].Value}"), (e, c) => e.Card?.SharesCreatureType(c.Source) == true)),
            new Reading<List<TriggerCondition>>("the chosen player (?<does>.+)", (p, m) => !p._choosesPlayer ? null : Demand(p.ParseEvent($"a player {m.Groups["does"].Value}"), (e, c) => e.PlayerId is int who && c.Remember(c.Source).ChosenPlayerIds.Contains(who))),
            // The creature's own keyword has put counters on it (702.100d, 702.149c).
            new Reading<List<TriggerCondition>>("(?<who>~|a creature you control) (?:(?<evolve>evolves)|trains)", (p, m) =>
            {
                var keyword = m.Groups["evolve"].Success ? "evolve" : "training";
                return Demand(p.ParseEvent($"one or more +1/+1 counters are put on {m.Groups["who"].Value}"), (e, c) => e.ByKeyword == keyword);
            }),
            new Reading<List<TriggerCondition>>("one or more creatures you control become the target of an activated ability", (p, m) => One(new TriggerCondition(TriggerType.BecomesTarget, TriggerSubject.Matching, CardFilter.YourCreatures)
            {
                IsOncePerMoment = true, Fits = (e, c) => e.Item != null && e.Item.Ability is ActivatedAbility
            })),
            new Reading<List<TriggerCondition>>("(?<who>~|enchanted creature|equipped creature) becomes tapped for the first time during each of your turns", (p, m) => Demand(p.ParseEvent($"{m.Groups["who"].Value} becomes tapped"), (e, c) =>
                c.State.ActivePlayerId == c.ControllerId && c.State.History.Count(h => h.Type == TriggerType.BecomesTapped && h.IsAboutSame(e)) <= 1)),
            new Reading<List<TriggerCondition>>("one or more (?<what>.+? (?:you control|an opponent controls)) deal combat damage to one or more of your opponents", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null ? null : One(new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, filter)
                {
                    OnlyToPlayers = true, IsOncePerMoment = true, Fits = (e, c) => e.PlayerId is int id && id != c.ControllerId
                });
            }),
            new Reading<List<TriggerCondition>>("you attack with one or more (?<what>[A-Z][a-z]+s)", (p, m) =>
            {
                var when = p.ParseEvent($"one or more {m.Groups["what"].Value} you control attack");
                var filter = p.ParsePermanents($"{m.Groups["what"].Value} you control");
                if (when == null || filter == null) return null;
                p._scope.ThatMuch = CountTogether(TriggerType.Attacks, filter);
                return when;
            }),
            new Reading<List<TriggerCondition>>("~ is put into your graveyard from your library", (p, m) => One(new TriggerCondition(TriggerType.PutIntoGraveyard, TriggerSubject.Source) { Fits = (e, _) => e.CameFrom == ZoneType.Library })),
            new Reading<List<TriggerCondition>>("a spell or ability an opponent controls causes you to discard ~", (p, m) =>
                One(new TriggerCondition(TriggerType.Discards, TriggerSubject.Source) { Fits = (e, c) => e.DoneBy is int id && id != c.ControllerId })),
        };
    }
}

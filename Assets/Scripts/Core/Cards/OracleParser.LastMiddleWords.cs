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
    // Words of cards that need a mechanic of their own. Like those in OracleParser.LateMiddleWords.cs they only count in lines that nothing else
    // explains. The sentences are in OracleParser.LastMiddleSentences.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] LastMiddleRewords = new (string, string)[]
        {
            (@"\bPut up to one ([a-z, ]+ card) milled this way into your hand\b", "You may put a $1 from among them into your hand"),
            (@"\bthe other chosen player also loses\b", "the other chosen player loses"),
            (@"\bprevent that damage, (remove that many [^ ]+ counters from it, then give each player a rad counter)", "prevent that damage and $1"),
            // Loyalty symbols in an effect, and not in front of an ability, mean the counters themselves.
            (@"\[\+(\d+)\], and you may activate\b", "put $1 loyalty counters on ~. You may activate"),
            (@"(?<=— |, then )\[\+(\d+)\](?!:)", "put $1 loyalty counters on ~"),
            (@"(?<=— |, then )\[[-\u2212](\d+)\](?!:)", "remove $1 loyalty counters from ~"),
            (@"(?<=~ deals damage equal to the number of loyalty counters on )it\b", "~"),
            (@"(?<=^Whenever you waterbend, earthbend, firebend, or airbend, .+ if you've )done all four\b", "waterbent and earthbent and firebent and airbent"),
            // A Commander game has no cards outside the game (903.11), so only the other places are left.
            (@"\bYou may reveal an? [^.""]*?card you own from outside the game or (choose an? face-up [^.""]*?card you own in exile\.)", "You may $1"),
            (@"\b(search your library), graveyard, and/or outside the game for (an? [^.,""]*?card) you own\b", "$1 and/or graveyard for $2"),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        /// <summary>The card has chosen a creature that its other abilities are about. It is in <see cref="CardInstance.NotedCard"/>.</summary>
        private bool _notesCreature;

        private static CardSet NotedCreature => new CardSet("the chosen creature", c => c.Remember(c.Source).NotedCard is (int id, int zoneChanges) && c.State.TryGetCard(id, out var card) && card.ZoneChangeCount == zoneChanges ? new[] { card } : Array.Empty<CardInstance>());

        /// <summary>"As ~ enters, ...": what is done before its counters are counted.</summary>
        private bool DoFirst(Effect first)
        {
            if (first == null) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            _behavior.Enters.First = _behavior.Enters.First == null ? first : new Sequence(_behavior.Enters.First, first);
            return true;
        }

        private bool DoAsItHappens(TriggerType when, Effect does)
        {
            if (does == null) return false;
            _behavior.AsHappens.Add((when, does));
            return true;
        }

        private static readonly Reading<object>[] LastMiddleLines =
        {
            // Spells have the type as well.
            new Reading<object>(@"(?<who>Nonland permanents you control) and permanent spells you control (?<are>are [A-Za-z]+ in addition to their other types)\.", (p, m) =>
            {
                if (p.ParseModification($"{m.Groups["who"].Value} {m.Groups["are"].Value}", m.Value) is not StaticAbility ability) return null;
                (ability.AppliesInAllZones, ability.OnlySpellsElsewhere) = (true, true);
                ability.CardsElsewhere = looks => !looks.HasType("Instant") && !looks.HasType("Sorcery");
                p._behavior.Statics.Add(ability);
                return true;
            }),
            new Reading<object>(@"As ~ enters, choose two players\.", (p, m) => (p._choosesPlayer = true) && p.DoFirst(new Script(c => LastMiddleScripts.ChoosePlayers(c, 2)))),
            new Reading<object>(@"As ~ enters, choose (?<n>two|three) abilities from among (?<all>[a-z, ]+)\.", (p, m) =>
                ParseKeywords(m.Groups["all"].Value) is string[] all && all.Length >= ParseWord(m.Groups["n"].Value.ToLowerInvariant())
                    ? p.DoFirst(new Script(c => LastMiddleScripts.ChooseKeywords(c, all, ParseWord(m.Groups["n"].Value.ToLowerInvariant())))) : (object)null),
            new Reading<object>(@"As ~ enters, (?<first>[^.""]+)\. (?:It|~) enters with (?:X (?<type>[+-]1/[+-]1|[a-z]+) counters on it, where X is|a number of (?<type>[+-]1/[+-]1|[a-z]+) counters on it equal to) (?<count>[^.""]+)\.", (p, m) =>
            {
                var roll = Regex.Match(m.Groups["first"].Value, $@"^roll (?<n>{Number}) d(?<sides>\d+)$", Options);
                var first = roll.Success ? p.ParseRoll(roll) : p.ParseEffect(m.Groups["first"].Value + ".");
                var count = first == null ? null : p.ParseExpression(m.Groups["count"].Value);
                if (count == null || !p.DoFirst(first)) return null;
                p._behavior.Enters.MoreCounters.Add((m.Groups["type"].Value.ToLowerInvariant(), count));
                return true;
            }),
            new Reading<object>(@"You may have ~ enter tapped\. If you do, (?<then>[^.""]+\.)", (p, m) =>
            {
                var then = p._behavior.Enters?.MayTapFor == null ? p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value)) : null;
                if (then == null) return null;
                p._behavior.Enters = p._behavior.Enters ?? new EntersRule();
                (p._behavior.Enters.MayTapFor, p._behavior.Enters.MayTapForText) = (then, m.Groups["then"].Value.TrimEnd('.'));
                return true;
            }),
            new Reading<object>(@"As ~ becomes attached to a creature, choose a creature card name and a creature type\.", (p, m) => (p._notesNameAndType = true) &&
                p.DoAsItHappens(TriggerType.BecomesAttached, new Script(LastMiddleScripts.ChooseNameAndType))),
            new Reading<object>(@"(?<rest>Equipped creature .+), and its name and creature type are the last chosen name and creature type\.", (p, m) =>
            {
                if (!p._notesNameAndType || !p.TryStatic(m.Groups["rest"].Value.Replace(", it can't be blocked", " and can't be blocked") + ".")) return null;
                p._behavior.NamesHostAsChosen = true;
                p._behavior.Statics.Add(new StaticAbility(m.Value)
                {
                    AppliesTo = TriggerSubject.Attached, Change = new Modification { RemovesCreatureTypes = true, AddsChosenType = true }, Condition = new Condition("a type was chosen", c => c.Source.ChosenType != null)
                });
                return true;
            }),
            new Reading<object>(@"As ~ is turned face up, you may attach it to an? (?<to>[^.""]+)\.", (p, m) =>
                p.ParsePermanents(m.Groups["to"].Value) is CardFilter to ? p.DoAsItHappens(TriggerType.TurnedFaceUp, new Script(c => LastMiddleScripts.MayAttach(c, to))) : (object)null),
            new Reading<object>(@"As ~ transforms into (?:~|[^.,""]+), choose an opponent\.", (p, m) => (p._choosesPlayer = true) &&
                p.DoAsItHappens(TriggerType.Transforms, new Script(c => LastMiddleScripts.ChoosePlayers(c, 1, onlyOpponents: true)))),
            new Reading<object>(@"As long as enchanted creature is face down, it can't be turned face up\.", (p, m) =>
            {
                p.Always(m.Value, new RuleChange(RuleType.CannotTurnFaceUp) { Player = Side.Any, Cards = new CardFilter("the enchanted creature") { Where = (card, c) => card.InstanceId == c.Source.AttachedToId } });
                return true;
            }),
        };

        // ---------------------------------------------------------------- Rules

        private bool _notesNameAndType;

        private static readonly StaticRule[] LastMiddleStaticRules =
        {
            new StaticRule("(?<what>[a-z ]+?) have each of the chosen abilities", (p, m) => p._behavior.Enters?.First == null || p.ParsePermanents(m.Groups["what"].Value) is not CardFilter who ? null : new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = who, Change = new Modification { KeywordsOf = c => c.Source.ChosenKeywords } }
            }),
            new StaticRule(@"(?<what>[a-z ]+? you control) are (?<type>[a-z]+) in addition to their other types and have (?<all>"".+)", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter those && ParseType(m.Groups["type"].Value) is string type && ParseAbilityList(m.Groups["all"].Value) is CardBehavior abilities ? new[]
                {
                    new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = those, Change = new Modification { AddTypes = new[] { type }, Abilities = abilities } }
                } : null),
            new StaticRule($@"you may cast (?<what>[a-z ]+?spells) from your graveyard using their (?<name>{GivenNames}) abilities", (p, m) => p.ParseSpells(m.Groups["what"].Value)?.Filter is CardFilter spells
                ? Only(m, new RuleChange(RuleType.GraveyardSpellsUse) { Player = Side.You, Cards = spells, Keyword = Wording.Capitalize(m.Groups["name"].Value) }) : null),
            new StaticRule(@"mana abilities of ~ cost an additional (?<n>\d+) life to activate", (p, m) => new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { LifeForMana = int.Parse(m.Groups["n"].Value) } } }),
            // Other tokens, if the player wants them
            new StaticRule("if you would create one or more tokens, you may instead create that many (?<one>.+? tokens with [a-z ]+?) or that many (?<two>.+? tokens with [a-z ]+)", (p, m) =>
            {
                var tokens = new[] { "one", "two" }.Select(g => p.ParseTokenDefinition(m.Groups[g].Value)).ToList();
                return tokens.Contains(null) ? null : Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, MayBecome = tokens.Select(t => t(null)).ToList() });
            }),
            new StaticRule("the first time you would create one or more tokens (?:each turn|(?<own>during each of your turns)), you may instead (?:choose an? (?<what>[^,.]+?) and create that many tokens that are copies of that creature|create that many tokens that are copies of (?:enchanted permanent|equipped creature))", (p, m) =>
            {
                var filter = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : null;
                if (m.Groups["what"].Success && filter == null) return null;
                return Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, OnlyFirstEachTurn = true, MayCopy = filter == null ? CardSet.Attached : CardSet.All(filter) },
                    m.Groups["own"].Success ? Condition.YourTurn : null);
            }),
            new StaticRule("if one or more artifact tokens would be created under your control, that many (?<instead>.+? tokens?(?: with [a-z ]+)?) are created instead", (p, m) =>
                p.ParseTokenDefinition(m.Groups["instead"].Value) is Func<EffectContext, CardDefinition> token
                    ? Replace(m, new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, InsteadToken = token(null), OnlyWithTokensOf = "Artifact" }) : null),
        };

        // ---------------------------------------------------------------- Cards, conditions, amounts and events

        private static readonly Reading<CardSet>[] LastMiddleCards =
        {
            new Reading<CardSet>("target (?<what>[a-z ]+? card from your graveyard) or exiled card with flashback you own", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || noun.Zone != ZoneType.Graveyard) return null;
                p._scope.Targets.Add(new TargetSpec(m.Value, noun.Filter, noun.Zone)
                {
                    AlsoInExile = new CardFilter("exiled card with flashback you own") { Side = Side.You, Where = (card, _) => !card.IsHidden && card.Face.Behavior.CastingOptions.Any(o => o.Name == Keyword.Flashback) }
                });
                return p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
            })
        };

        private static readonly Reading<Condition>[] LastMiddleConditions =
        {
            // The whole turn counts, also before the card with this was there.
            new Reading<Condition>("you've (?<all>(?:water|earth|fire|air)bent(?: and (?:water|earth|fire|air)bent)*) this turn", (p, m) =>
            {
                var elements = FindElements(m.Groups["all"].Value);
                return new Condition(m.Value, c => elements.All(e => c.State.History.Any(h => h.Type == TriggerType.Bends && h.PlayerId == c.ControllerId && h.Element == e)));
            }),
        };

        private static readonly Reading<Amount>[] LastMiddleAmounts =
        {
            new Reading<Amount>("the number of rad counters? you have", (p, m) => new Amount(m.Value, c => c.Controller.GetCounters(CounterType.Rad))),
            new Reading<Amount>("the amount of mana ~ produced", (p, m) => p._scope.ThatMuch),
            new Reading<Amount>("the total of those results", (p, m) => p._scope.HasRolled ? new Amount(m.Value, c => c.DieResults.Sum()) : null),
            new Reading<Amount>("twice (?<what>the number of counters removed this way)", (p, m) => p.ParseExpression(m.Groups["what"].Value) is Amount one ? new Amount(m.Value, c => 2 * one.Evaluate(c)) : null),
        };

        /// <summary>"water" and the like from "waterbend, earthbend, firebend, or airbend".</summary>
        private static List<string> FindElements(string text) => Regex.Matches(text, "(water|earth|fire|air)ben[dt]", Options).Cast<Match>().Select(m => m.Groups[1].Value.ToLowerInvariant()).ToList();

        private static readonly Reading<List<TriggerCondition>>[] LastMiddleEvents =
        {
            new Reading<List<TriggerCondition>>("you (?<any>(?:water|earth|fire|air)bend(?:(?:, or |, | or )(?:water|earth|fire|air)bend)*)", (p, m) =>
            {
                var elements = FindElements(m.Groups["any"].Value);
                return One(new TriggerCondition(TriggerType.Bends) { Player = Side.You, Fits = (e, _) => elements.Contains(e.Element) });
            }),
            new Reading<List<TriggerCondition>>("damage is dealt to one of the chosen players", (p, m) => p._choosesPlayer ? Demand(p.ParseEvent("a player is dealt damage"), (e, c) => e.PlayerId is int who && c.Remember(c.Source).ChosenPlayerIds.Contains(who)) : null),
            new Reading<List<TriggerCondition>>("you lose control of (?:~|it)", (p, m) => new List<TriggerCondition>
            {
                new TriggerCondition(TriggerType.LosesControl, TriggerSubject.Source), new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Source)
            }),
            new Reading<List<TriggerCondition>>("a mana ability of ~ resolves", (p, m) =>
            {
                p._scope.Mention(CardSet.Source);
                p._scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.ManaAbilityResolves, TriggerSubject.Source));
            }),
            new Reading<List<TriggerCondition>>("the chosen creature leaves the battlefield", (p, m) => !p._notesCreature ? null
                : One(new TriggerCondition(TriggerType.LeavesBattlefield, TriggerSubject.Anything) { Fits = (e, c) => c.Source.NotedCard is (int id, int zoneChanges) && e.Card.InstanceId == id && (e.Snapshot?.ZoneChangeCount ?? e.Card.ZoneChangeCount) == zoneChanges })),
        };

        // ---------------------------------------------------------------- Abilities and words

        /// <summary>A list of abilities with and without quotes: "equip {3} and "Equipped creature gets +3/+3"". Null if any of them is unknown.</summary>
        private static CardBehavior ParseAbilityList(string text)
        {
            var all = new CardBehavior();
            // A comma after a text in quotes stands inside of them.
            foreach (var part in Regex.Split(Regex.Replace(text.Trim(), "([,.])\"(?= |$)", "\"$1"), "(?:,? and |, )(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)", Options))
            {
                if (ParseQuoted(Wording.Capitalize(part.Trim('"', '.', ' '))) is not CardBehavior one) return null;
                all.Include(one);
            }
            return all;
        }

        private static readonly Regex CapitalWord = new Regex("(?<![A-Za-z'])[A-Z][A-Za-z']*(?:-[A-Z][A-Za-z']+)*");

        /// <summary>A text with one creature type instead of another, also in the plural and in "non-Human". The name of the card stays.</summary>
        internal static string ReplaceType(string text, string name, string from, string to)
        {
            if (string.IsNullOrEmpty(text)) return text;
            const string placeholder = "\u0001";
            text = (name.Length == 0 ? text : text.Replace(name, placeholder)).Replace(Subtypes.TimeLord, "Time-Lord");
            text = CapitalWord.Replace(text, m => ParseType(m.Value) != from ? m.Value : m.Value.Equals(from.Replace(' ', '-'), StringComparison.Ordinal) ? to : to + "s");
            text = Regex.Replace(text, $@"\b([Aa])n? (?={to}\b)", "AEIOU".Contains(to[0]) ? "$1n " : "$1 ");
            return text.Replace("Time-Lord", Subtypes.TimeLord).Replace(placeholder, name);
        }

        private static readonly string[] ColorWords = { "white", "blue", "black", "red", "green" };
        private static readonly string[] BasicLandWords = { "Plains", "Island", "Swamp", "Mountain", "Forest" };

        /// <summary>Everything that an effect can choose from when it replaces a word of this kind.</summary>
        internal static IReadOnlyList<string> GetWords(WordKind kind) => kind == WordKind.Color ? ColorWords : kind == WordKind.BasicLandType ? BasicLandWords : (IReadOnlyList<string>)Subtypes.CreatureTypes;

        /// <summary>A text with one word instead of another of the same kind, such as "nonblue" for "nonred" or "swampwalk" for "plainswalk" (612.2). The names of cards stay.</summary>
        internal static string ReplaceWord(WordKind kind, string text, string name, string from, string to)
        {
            if (kind == WordKind.CreatureType || string.IsNullOrEmpty(text)) return ReplaceType(text, name, from, to);
            var names = new List<string>();
            string Hide(string found)
            {
                names.Add(found);
                return $"\u0001{names.Count - 1}\u0002";
            }

            if (name.Length > 0) text = text.Replace(name, Hide(name));
            text = NamedCard.Replace(text, m => m.Groups["before"].Value + Hide(m.Groups["name"].Value));
            var word = kind == WordKind.Color ? from : from.TrimEnd('s') + "s?";
            text = Regex.Replace(text, $@"(?<![A-Za-z'])(?<an>an? )?(?<non>non-?)?(?<word>{word})(?<tail>walk|cycling)?(?![A-Za-z'])", m =>
            {
                var found = m.Groups["word"].Value;
                var isPlural = kind == WordKind.BasicLandType && !m.Groups["tail"].Success && (from == "Plains" ? !m.Groups["an"].Success && !OnePlains.IsMatch(text.Substring(0, m.Index)) &&
                    !text.Substring(m.Index + m.Length).StartsWith(" card", StringComparison.Ordinal) : found.EndsWith("s", StringComparison.Ordinal));
                var other = isPlural ? to.TrimEnd('s') + "s" : to;
                other = char.IsUpper(found[0]) ? Wording.Capitalize(other) : other.ToLowerInvariant();
                var article = !m.Groups["an"].Success ? "" : m.Groups["an"].Value.Substring(0, 1) + (!m.Groups["non"].Success && "AEIOUaeiou".IndexOf(other[0]) >= 0 ? "n " : " ");
                return article + m.Groups["non"].Value + other + m.Groups["tail"].Value;
            }, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return HiddenName.Replace(text, m => names[int.Parse(m.Groups["n"].Value)]);
        }

        // A word that stands before one Plains, which looks like several.
        private static readonly Regex OnePlains = new Regex(@"\b(?:an?|another|target|each|every|enchanted|this|that|one|basic)(?: \w+)? $", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NamedCard = new Regex(@"(?<before>\bnamed )(?<name>[A-Z][\w'’-]*(?:,? (?:(?:of|the|and|to|in|for|from|a|an) )*[A-Z][\w'’-]*)*)", RegexOptions.CultureInvariant);
        private static readonly Regex HiddenName = new Regex("\u0001(?<n>[0-9]+)\u0002", RegexOptions.CultureInvariant);

        // ---------------------------------------------------------------- Kinds of cards

        /// <summary>What is left after a kind of cards stands in the group "noun".</summary>
        private static readonly Reading<Func<CardInstance, EffectContext, bool>>[] LastMiddleQualifiers =
        {
            new Reading<Func<CardInstance, EffectContext, bool>>("(?<noun>.+? other than ~) and the chosen creature", (p, m) => !p._notesCreature ? null : (card, c) => !NotedCreature.Find(c).Contains(card)),
            new Reading<Func<CardInstance, EffectContext, bool>>($"(?<noun>.+?) with (?<n>{Number}) or more colored mana symbols in (?:its|their) mana costs?", (p, m) =>
            {
                var least = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return least < 1 ? null : (card, _) => card.Face.ManaCost?.ColoredCount >= least;
            }),
        };

        // ---------------------------------------------------------------- Costs

        /// <summary>Null when it is not one of these.</summary>
        private bool? AddLastMiddleCost(Cost cost, string part)
        {
            if (!_isSeldom) return null;
            var match = BuriesExiled.Match(part);
            if (match.Success && cost.FromExile == null)
            {
                var kind = ParsePileCards(match.Groups["what"].Value);
                if (kind == null) return false;
                cost.FromExile = new CardFilter($"{match.Groups["what"].Value} exiled with it") { Where = (card, c) => FindExiledWith(c.State, c.Source).Contains(card) && !card.IsHidden && kind.Matches(card, c) };
                return (cost.FromExileCount = 1) == 1;
            }
            match = ExilesWithOthers.Match(part);
            if (match.Success && cost.PermanentExile == null)
            {
                cost.PermanentExile = ParsePermanents("other " + match.Groups["what"].Value);
                cost.PermanentExileCount = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return cost.ExilesSource = cost.PermanentExile != null && cost.PermanentExileCount > 0;
            }
            return null;
        }

        private static readonly Regex BuriesExiled = new Regex("^put an? (?<what>[a-z ]*?card) exiled with ~ into its owner's graveyard$", Options);
        private static readonly Regex ExilesWithOthers = new Regex($"^exile ~ and (?<n>{Number}) other (?<what>.+ you control)$", Options);
    }
}

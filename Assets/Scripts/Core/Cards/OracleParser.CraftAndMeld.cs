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
    // Craft (702.167) and meld (701.42), and what the cards with them say about what was exiled for it.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in fewer words

        private static readonly (Regex From, string To)[] CraftRewords = new[]
        {
            (@"^(~ has) each activated ability of the exiled cards used to craft it\. You may activate each of those abilities only once each turn\.$", "$1 all activated abilities of the exiled cards once each turn."),
            (@"\ban exiled ((?:[a-z]+ )*?card) used to craft (?:it|~)(?!\w)", "a $1 exiled with ~"),
            (@"\bthe exiled cards? used to craft (?:it|~)(?!\w)", "the cards exiled with ~"),
            (@"^As long as ([^,]+?) has ([a-z ]+), ([^,]+?) (has|have) \2\. The same is true for ", "$3 $4 $2 as long as $1 has $2. The same is true for "),
            (@"^(Whenever you activate an ability) that isn't a mana ability, copy it\b", "$1, if it isn't a mana ability, copy that ability"),
            (@"\bOnly if ~ or another ([a-z ]+) entered under your control this turn\b", "only if an $1 entered under your control this turn")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>The names in a sentence about melding have commas and dots of their own, so it becomes a short one without them.</summary>
        private string RewordCraftAndMeld(string line)
        {
            foreach (var (from, to) in CraftRewords) line = from.Replace(line, to);
            if (!(MeldedCards.Find(_name) is MeldPair pair)) return line;
            var partner = Regex.Escape(pair.Partner);
            line = Regex.Replace(line, $@"\byou both own and control ~ and an? {pair.PartnerType} named {partner}(?=,)", "you could meld ~", Options);
            line = Regex.Replace(line, $@"(?<=\b[Ii]f )~ and an? {pair.PartnerType} named {partner} are attacking, and you both own and control them(?=,)", "you could meld ~ while attacking", Options);
            return Regex.Replace(line, @"\bexile them, then meld them into [^.]+\.(?<attacks> It enters tapped and attacking\.)?", m => m.Groups["attacks"].Success ? "meld ~ tapped and attacking." : "meld ~.", Options);
        }

        // ---------------------------------------------------------------- Meld

        private static readonly Regex CouldMeld = new Regex("^you could meld ~(?<attacking> while attacking)?$", Options);
        private static readonly Regex Melds = new Regex("^meld ~(?<attacking> tapped and attacking)?$", Options);

        private Effect ParseMeldClause(string text)
        {
            var match = Melds.Match(text);
            if (!match.Success || !(MeldedCards.Find(_name) is MeldPair pair)) return null;
            var isAttacking = match.Groups["attacking"].Success;
            var meld = new Script(c => MeldScripts.Meld(c, pair, isAttacking));
            return isAttacking ? (Effect)new Sequence(meld, new JoinAttack(CardSet.Selected)) : meld;
        }

        // ---------------------------------------------------------------- Craft

        private static readonly Regex CraftLine = new Regex(@"^Craft with (?<what>[^{]+?) (?<cost>(?:\{[^}]+\})+)$", Options);
        private static readonly Regex HowMany = new Regex(@"^(?<n>one|two|three|four|five|six|seven|eight|nine|ten)(?<more> or more)?(?: (?<what>.+))?$", Options);
        private static readonly Regex OneOfEach = new Regex(@"^an? [^,]+(?:, an? [^,]+)*,? and an? [^,]+$", Options);

        private bool TryCraft(string line)
        {
            var match = CraftLine.Match(line);
            if (!match.Success || _isSpell) return false;
            var cost = ParseCost(match.Groups["cost"].Value);
            var materials = cost == null || cost.HasX ? null : ParseMaterials(match.Groups["what"].Value);
            if (materials == null) return false;
            cost.ExilesSource = true;
            cost.Craft = materials;
            _behavior.Activated.Add(new ActivatedAbility(line, cost, new Mode(line, new Script(MeldScripts.ReturnCrafted))) { IsSorcerySpeed = true });
            return true;
        }

        private CraftMaterials ParseMaterials(string text)
        {
            if (OneOfEach.IsMatch(text))
            {
                var each = Regex.Split(text, ",? and |, ", Options).Select(w => ParseMaterial(Regex.Replace(w, "^an? ", "", Options))).ToList();
                return each.Contains(null) ? null : new CraftMaterials(text, each);
            }
            var match = HowMany.Match(text);
            if (!match.Success) return ParseMaterial(text) is CardFilter one ? new CraftMaterials(Wording.One(text), new[] { one }) : null;
            var (count, what) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["what"].Value);
            var share = Regex.IsMatch(what, "^that share a card type$", Options);
            var filter = share || what.Length == 0 ? new CardFilter("card") : ParseMaterial(what);
            if (filter == null || count < 1) return null;
            var name = share ? $"{match.Groups["n"].Value} cards that share a card type" : what.Length == 0 ? text + " cards" : text;
            return new CraftMaterials(name, Enumerable.Repeat(filter, count).ToList()) { OrMore = match.Groups["more"].Success, ShareCardType = share };
        }

        /// <summary>Without the word "card" it is a permanent or a card in the graveyard (702.167b), and which of both is up to the player.</summary>
        private CardFilter ParseMaterial(string text)
        {
            if (Regex.IsMatch(text, "^nonlands? with activated abilities$", Options))
            {
                return new CardFilter(text) { Where = (card, _) => !card.Effective.HasType("Land") && (card.Face.Behavior.Activated.Any(a => !a.IsByRules) || card.Face.Behavior.ManaOptions.Count > 0) };
            }
            return ParsePileCards(Regex.IsMatch(text, "cards?$", Options) ? text : text + " card") ?? ParsePermanents(text);
        }

        // ---------------------------------------------------------------- What was exiled with it

        private Condition ParseCraftCondition(string text)
        {
            var match = CouldMeld.Match(text);
            if (!match.Success || !(MeldedCards.Find(_name) is MeldPair pair)) return null;
            var isAttacking = match.Groups["attacking"].Success;
            return new Condition($"you both own and control {pair.Name} and {pair.Partner}{(isAttacking ? ", and both are attacking" : "")}", c => MeldScripts.FindPartners(c, pair, isAttacking).Count > 0);
        }

        private static readonly Regex OfExiled = new Regex(@"^(?:the )?(?:total (?<total>power|toughness|mana value) of|(?<value>mana value) of|number of (?<colors>colors) among) (?:the |a )?(?:exiled cards?|cards? exiled with (?:~|it))$", Options);

        private Amount ParseCraftAmount(string text)
        {
            var match = OfExiled.Match(text);
            if (!match.Success || _isSpell) return null;
            var what = match.Groups["total"].Success ? match.Groups["total"].Value.ToLowerInvariant() : match.Groups["value"].Success ? "mana value" : "colors";
            return new Amount(text, c =>
            {
                var cards = FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile).ToList();
                switch (what)
                {
                    case "power": return cards.Sum(o => o.Power);
                    case "toughness": return cards.Sum(o => o.Toughness);
                    case "colors": return cards.SelectMany(o => o.Effective.Colors).Distinct().Count();
                    default: return cards.Sum(o => o.ManaValue);
                }
            });
        }

        // ---------------------------------------------------------------- "The same is true for ..."

        private static readonly StaticRule[] CraftStaticRules =
        {
            new StaticRule(@"(?<who>[^,]+?) (?:has|have) (?<one>[a-z ]+) as long as (?<from>[^,]+?) has (?<if>[a-z ]+)\. The same is true for (?<more>[^.]+)", (p, m) =>
            {
                var (subject, cards) = p.ParseSubject(m.Groups["who"].Value);
                var find = p.ParseKeywordSource(m.Groups["from"].Value);
                var names = ParseSharedKeywords(m.Groups["one"].Value + ", " + m.Groups["more"].Value);
                if (subject == TriggerSubject.Anything || find == null || names == null || !m.Groups["one"].Value.Equals(m.Groups["if"].Value, StringComparison.OrdinalIgnoreCase)) return null;
                return new[]
                {
                    new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = new Modification { KeywordsOf = c => find(c).Where(o => o != c.Affected).SelectMany(o => MeldScripts.FindKeywords(o, names)) } }
                };
            }),
            new StaticRule(@"You may activate (?:the )?loyalty abilities of ~ twice each turn rather than only once", (p, m) =>
                Only(m, new RuleChange(RuleType.LoyaltyTwice) { Player = Side.You, Cards = new CardFilter("this planeswalker") { Where = (card, c) => card == c.Source } })),
            new StaticRule(@"(?<who>~) has all activated abilities of the exiled cards once each turn", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => FindExiledWith(c), OnceEachOf = true } }
            })
        };

        /// <summary>"A card exiled with ~", "a creature card in your graveyard", "a creature you control".</summary>
        private Func<EffectContext, IEnumerable<CardInstance>> ParseKeywordSource(string text)
        {
            if (Regex.IsMatch(text, "^a card exiled with (?:~|it)$", Options)) return c => FindExiledWith(c);
            var noun = ParseNoun(Regex.Replace(text, "^an? ", "", Options));
            if (noun == null || noun.IsSpell || noun.HasOpenLimit || (noun.IsCard && !noun.HasZone)) return null;
            var (filter, zone) = (noun.Filter, noun.IsCard ? noun.Zone : ZoneType.Battlefield);
            return c => filter.FindIn(zone, c);
        }

        private static readonly string[] SharedKeywords =
        {
            "Flying", "First strike", "Double strike", "Deathtouch", "Haste", "Hexproof", "Indestructible", "Lifelink", "Menace", "Protection", "Reach", "Trample", "Vigilance", "Skulk", "Shroud", "Fear",
            "Intimidate", "Shadow"
        };

        /// <summary>Unlike other lists it can have "protection", from whatever it is.</summary>
        private static IReadOnlyList<string> ParseSharedKeywords(string text)
        {
            var names = Regex.Split(text, ",? and |, ", Options).Select(w => SharedKeywords.FirstOrDefault(k => k.Equals(w.Trim(), StringComparison.OrdinalIgnoreCase))).ToList();
            return names.Contains(null) ? null : names;
        }
    }
}

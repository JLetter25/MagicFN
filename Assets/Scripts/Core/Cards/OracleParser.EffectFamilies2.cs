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
    // More families of effects: hands, players who did or did not do something, excess damage, and what mana may pay for.
    internal sealed partial class OracleParser
    {
        private static readonly Rule[] HandPassages =
        {
            // "Target opponent reveals their hand. You choose a nonland card from it. That player discards that card."
            new Rule(@"(?<who>Target player|Target opponent|That player) reveals their hand(?:\.| and) you choose (?<n>an?|one|two) (?<what>[^.]*?cards?) from it(?<limit> with mana value \d+ or (?:less|greater))?" +
                @"(?:\. (?:(?<discard>That player discards (?:that card|those cards))|Exile (?:that card|those cards))| and exile (?:that card|those cards))\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var noun = who == null ? null : p.ParseNoun(m.Groups["what"].Value + m.Groups["limit"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.ThatPlayer = who;
                return p.Then(m, new Sequence(new ShowHand(who), new TakeFromHand(who, noun.Filter, Math.Max(1, ParseWord(m.Groups["n"].Value.ToLowerInvariant()))) { Discards = m.Groups["discard"].Success }));
            }),
            new Rule($@"If (?<what>excess damage was dealt (?:to (?:that creature|a permanent) )?this way), (?<then>{Whole}?)(?:, where X is that excess damage)?{End}(?<rest>.*)", (p, m) =>
            {
                var (x, much, usesX) = (p._scope.X, p._scope.ThatMuch, p._scope.UsesX);
                (p._scope.X, p._scope.ThatMuch) = (Excess, Excess);
                var then = p.ParseSentence(m.Groups["then"].Value);
                (p._scope.X, p._scope.ThatMuch, p._scope.UsesX) = (x, much, usesX);
                return then == null ? null : p.Then(m, new Conditional(new Condition(m.Groups["what"].Value, c => Excess.Evaluate(c) > 0), then));
            })
        };

        /// <summary>Damage beyond what was lethal, dealt since this spell or ability began to resolve (120.4a).</summary>
        private static Amount Excess => new Amount("the excess damage", c => c.State.ExcessDamage - c.ExcessBefore);

        private static readonly Regex PlayersWho = new Regex("^each (?<group>opponent|player|other player) (?<limit>(?:who|with) .+)$", Options);
        private static readonly Regex DidOrNot = new Regex("^who (?:(?<not>can't|couldn't|don't|doesn't|didn't)|(?:do|does|did))$", Options);
        private static readonly Regex DidThis = new Regex("^who (?<what>sacrificed|discarded) an? (?:card|permanent|creature|land|artifact)? ?this way$", Options);
        private static readonly Regex PlayersWhoDo = new Regex("^(?<who>each (?:opponent|player|other player) (?:who|with) .+?) (?<does>(?:loses|gains|draws|discards|sacrifices|creates|mills|exiles|gets|puts|returns|shuffles|scries) .+)$", Options);

        /// <summary>"Each opponent who can't", "each player who controls a creature".</summary>
        private PlayerSet ParsePlayersWho(string text)
        {
            var match = PlayersWho.Match(text);
            if (!match.Success) return null;
            var all = match.Groups["group"].Value.Equals("player", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Everyone : PlayerSet.Opponents;
            if (_scope.IsVoteForPlayer && match.Groups["limit"].Value.Equals("who received no votes", StringComparison.OrdinalIgnoreCase)) return new PlayerSet(text, c => all.Find(c).Where(p => Vote.CountFor(c, p.PlayerId) == 0).ToList());
            var did = DidOrNot.Match(match.Groups["limit"].Value);
            if (did.Success || DidThis.IsMatch(match.Groups["limit"].Value))
            {
                if (!_scope.EachActed) return null;
                var isNot = did.Groups["not"].Success;
                return new PlayerSet(text, c => all.Find(c).Where(p => (c.AmountByPlayer.TryGetValue(p.PlayerId, out var n) && n > 0) != isNot).ToList());
            }
            var fits = ParsePlayerLimit(match.Groups["limit"].Value);
            return fits == null ? null : new PlayerSet(text, c => all.Find(c).Where(p => fits(p, c)).ToList());
        }

        private static readonly Regex TimesX = new Regex($"^(?<rest>proliferate|populate|investigate|bolster 1|amass [A-Z][a-z]+ 1) (?<n>twice|{Number} times)$", Options);
        private static readonly Regex AttachTargets = new Regex("^attach (?<what>(?:up to one )?target (?:Equipment|Aura).*?) to (?<cards>.+)$", Options);

        private Effect ParseSecondFamily(string text)
        {
            var match = PlayersWhoDo.Match(text);
            if (match.Success)
            {
                var who = ParsePlayersWho(match.Groups["who"].Value);
                if (who == null) return null;
                var does = ToBaseVerb(match.Groups["does"].Value);
                _scope.ThatPlayer = who;
                return does == null ? null : ParsePredicate(who, does);
            }
            match = TimesX.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Value;
                var times = n.Equals("twice", StringComparison.OrdinalIgnoreCase) ? 2 : ParseNumber(n.Substring(0, n.Length - " times".Length));
                var one = times == null ? null : ParseClause(match.Groups["rest"].Value);
                return one == null ? null : new Repeat(times, one);
            }
            if (ParseExchange(text) is Effect exchange) return exchange;
            match = AttachTargets.Match(text);
            if (match.Success)
            {
                // In "attach target Equipment to it", "it" is still what was mentioned before.
                var before = _scope.It;
                var what = ParseCards(match.Groups["what"].Value);
                if (match.Groups["cards"].Value.Equals("it", StringComparison.OrdinalIgnoreCase)) return what == null || before == null ? null : new AttachTo(what, before);
                return what == null ? null : On(match, c => new AttachTo(what, c));
            }
            return null;
        }

        // ---------------------------------------------------------------- What mana may pay for

        private static readonly Regex NextPurpose = new Regex(@" or (?=to |cast |activate |spells |an? (?:[a-z]+ )*spell|[a-z]+ spells)", Options);

        /// <summary>
        /// "To cast a Dragon spell or an Omen spell, or to activate an ability of a Dragon": any one of these. Null if one of them is unknown.
        /// </summary>
        private ManaRestriction ParsePurposes(string text)
        {
            if (_isSeldom && ParseLineRestriction(text) is ManaRestriction seldom) return seldom;
            // With two commanders, it is for both of them (702.124e).
            if (_isSeldom && Regex.IsMatch(text, "^to cast your commander$", Options)) return new ManaRestriction("only " + text, p => p.SpellCard?.IsCommander == true && p.SpellCard.OwnerId == p.SpellCard.ControllerId);
            var allowed = new List<Func<ManaPurpose, bool>>();
            var verb = "";
            foreach (var part in NextPurpose.Split(text.Replace(", or to ", " or to ")))
            {
                var words = Regex.Replace(part.Trim(), "^to ", "", Options);
                var first = Regex.Match(words, "^(?<verb>cast|activate|on costs) (?<rest>.+)$", Options);
                if (first.Success) (verb, words) = (first.Groups["verb"].Value.ToLowerInvariant(), first.Groups["rest"].Value);
                var one = Regex.IsMatch(words, "^gain a Class level$", Options) ? p => p.Ability?.Modes.Any(mode => mode.Effect is SetClassLevel) == true : verb == "cast" ? ParseSpellPurpose(words) : verb == "activate" ? ParseAbilityPurpose(words)
                    : verb == "on costs" && words == "that contain {X}" ? p => p.HasX : (Func<ManaPurpose, bool>)null;
                if (one == null) return null;
                allowed.Add(one);
            }
            return allowed.Count == 0 ? null : new ManaRestriction("only " + text, p => allowed.Any(a => a(p)));
        }

        private Func<ManaPurpose, bool> ParseSpellPurpose(string text)
        {
            // Only the card knows whose it is and who is casting it.
            if (Regex.IsMatch(text, "^spells you don't own$", Options)) return p => p.SpellCard != null && p.SpellCard.OwnerId != p.SpellCard.ControllerId;
            if (text.Contains("don't own")) return null;
            ZoneType? from = null;
            var where = Regex.Match(text, "^(?<rest>(?:.+? )?spells?) from (?<zone>exile|your graveyard|(?<other>anywhere other than your hand))$", Options);
            if (where.Success)
            {
                from = where.Groups["other"].Success ? ZoneType.Hand : where.Groups["zone"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase) ? ZoneType.Exile : ZoneType.Graveyard;
                text = where.Groups["rest"].Value;
            }
            text = Regex.Replace(text, "^an? ", "", Options);
            var isOtherZone = where.Groups["other"].Success;
            var devoid = Regex.IsMatch(text, "^spells? with devoid$", Options);
            if (Regex.IsMatch(text, "^spells? that ha(?:s|ve) freerunning$", Options)) return p => p.Spell?.Behavior.CastingOptions.Any(o => o.Name == "Freerunning") == true;
            // "Vampire, Cleric, and/or Demon spells" and "Time Lord or Alien spell"
            var list = Regex.Match(text, "^(?<types>(?:[A-Z][A-Za-z]+,? (?:and/or |or )?)+)spells?$", Options);
            var types = list.Success ? Regex.Split(list.Groups["types"].Value.Trim(), ",? and/or |,? or |, ").Select(ParseType).ToList() : null;
            CardFilter filter = null;
            if (types != null && types.Count > 1)
            {
                if (types.Contains(null)) return null;
            }
            else if (!devoid && !Regex.IsMatch(text, "^spells?$", Options))
            {
                types = null;
                var spells = ParseSpells(text);
                if (spells == null) return null;
                filter = spells.Value.Filter;
            }
            else types = null;
            return p =>
            {
                if (p.Spell == null) return false;
                if (from != null && (p.SpellCard == null || (p.SpellCard.Zone == from) == isOtherZone)) return false;
                if (devoid) return p.Spell.Behavior.Keywords.Contains("Devoid");
                return types != null ? types.Any(p.IsSpellOf) : filter == null || p.IsSpellThat(filter);
            };
        }

        private Func<ManaPurpose, bool> ParseAbilityPurpose(string text)
        {
            if (Regex.IsMatch(text, "^(?:an ability|abilities)$", Options)) return p => p.AbilitySource != null;
            if (Regex.IsMatch(text, "^(?:an equip ability|equip abilities)$", Options)) return p => p.Ability?.IsEquip == true;
            if (Regex.IsMatch(text, "^(?:a power-up ability|power-up abilities)$", Options)) return p => p.Ability?.IsPowerUp == true;
            var match = Regex.Match(text, "^(?:an ability|abilities) of (?:an? )?(?<source>.+?)(?: sources?)?$", Options);
            if (!match.Success) return null;
            var types = Regex.Split(match.Groups["source"].Value, ",? or |, ").Select(t => ParseType(t) ?? ParseType(Regex.Replace(t, "s$", ""))).ToList();
            var isInAnyZone = IsAboutSources(text);
            return types.Contains(null) ? (Func<ManaPurpose, bool>)null : p => (isInAnyZone || p.IsAbilityOfPermanent) && types.Any(p.IsAbilityOf);
        }
    }
}

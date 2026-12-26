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
    // Sentences that are close to known ones: limits that depend on what just happened ("with lesser mana value"), the same words in
    // another order, abilities of spells in the graveyard, and what the commander has done so far.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Limits that the event sets

        private static readonly Regex OfEvent = new Regex(@"^(?:that (?:creature|spell|card|permanent|artifact|enchantment|land|token)'s|its) (?:power|toughness|mana value)$|^(?:the amount of (?:life (?:you )?(?:lost|gained)(?: this turn)?|damage dealt)|that (?:much|damage))$", Options);

        /// <summary>
        /// Whether a number is already known when targets are chosen, because it is about the card of the event: "whenever you cast a
        /// spell, return target permanent with mana value less than or equal to that spell's mana value to its owner's hand".
        /// </summary>
        private bool IsAboutEvent(string text)
        {
            if (_isSeldom && text.Equals("the number of cards looked at while scrying this way", StringComparison.OrdinalIgnoreCase)) return true;
            if (!OfEvent.IsMatch(text)) return false;
            if (!text.Contains("'s ") && !text.StartsWith("its ", StringComparison.OrdinalIgnoreCase)) return text.Contains("this turn") || _scope.ThatMuch?.Text == Amount.FromTrigger.Text;
            var about = text.StartsWith("its ", StringComparison.OrdinalIgnoreCase) ? _scope.It : _scope.That;
            return about?.Text == CardSet.TriggerCard.Text;
        }

        /// <summary>"With lesser mana value": less than that of the card that the event was about, or of the one that was sacrificed.</summary>
        private bool AddLesser(Match match, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var other = _scope.That ?? _scope.It;
            var isEarly = other?.Text == CardSet.TriggerCard.Text;
            if (other == null || (!isEarly && other.Text != CardSet.Sacrificed.Text)) return false;
            var most = match.Groups["lesser"].Value.StartsWith("equal", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            noun.HasOpenLimit = true;
            noun.IsLimitKnownEarly = isEarly;
            var stat = match.Groups["lessof"].Value.ToLowerInvariant();
            conditions.Add((card, c) => other.Recall(c).Any(o =>
            {
                var past = c.Remember(o);
                return stat == "power" ? card.Power <= past.Power - most : stat == "toughness" ? card.Toughness <= past.Toughness - most : card.ManaValue <= past.ManaValue - most;
            }));
            return true;
        }

        // ---------------------------------------------------------------- The same in another order

        private static readonly (Regex From, string To)[] NearRewords = new[]
        {
            (@"\breveal them, put one onto the battlefield tapped and the other into your hand\b", "reveal those cards, put one onto the battlefield tapped and the other into your hand"),
            (@"\b(return all [^.,]+?) to (their owners' hands) except for ([^.]+)\.", "$1 except for $3 to $2."),
            (@"^Whenever you attack(?: with one or more creatures)?, create that many\b", "Whenever one or more creatures you control attack, create that many"),
            (@"\b([a-z ]*creatures) you had enter(?: the battlefield)? under your control this turn\b", "$1 that entered under your control this turn"),
            (@"\bthat entered the battlefield under your control this turn\b", "that entered under your control this turn"),
            (@"\btarget commander you own from the battlefield to your hand\b", "target commander you own to its owner's hand"),
            (@"\bup to one hundred target\b", "any number of target"),
            (@"\bany of the exiled cards' colors\b", "any of the exiled card's colors")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static string RewordNear(string line)
        {
            foreach (var (from, to) in NearRewords.Concat(NearSentenceRewords).Concat(PlainRewords).Concat(PlainFamilyRewords).Concat(BroadRewords).Concat(RemainingRewords).Concat(SceneRewords).Concat(SharedRewords).Concat(GapRewords).Concat(MiddleRewords).Concat(LastWordRewords).Concat(LastTextRewords)) line = from.Replace(line, to);
            return line;
        }

        private static readonly (Regex From, string To)[] NearMeanings = new[]
        {
            // Nothing can happen between two of them, so one after the other is the same.
            ("^(?<verb>tap|untap) (?<one>all [^,.]+?) and (?<two>all .+)$", "${verb} ${one}. ${verb} ${two}"),
            ("^(?<many>(?:up to [a-z]+|any number of) target [a-z ]+?s) each (?<does>(?:gets?|gains?) .+)$", "${many} ${does}"),
            ("^each opponent loses (?:life equal to the number of|1 life for each) creatures? attacking them$", "each opponent is hurt by who attacks them"),
            ("^(?<rest>each (?:opponent|player) (?:sacrifices|exiles) an? [^,]+? with the greatest (?:mana value|power) among [^,]+?) that player controls$", "${rest} they control")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex OfThisSpell = new Regex(@"\b(?:return|exile|put) ~ from your graveyard\b", Options);
        private static readonly Regex OwnCost = new Regex(@"(?:^|, )(?:discard ~|exile ~ from your (?:graveyard|hand))$", Options);

        private bool TryNearLine(string line)
        {
            // Instants and sorceries can have abilities that work while the card is somewhere else.
            if (!_isSpell) return false;
            if (Regex.IsMatch(line, "^(?:When|Whenever|At) ", Options)) return OfThisSpell.IsMatch(line) && TryAbilityOfCard(() => TryTrigger(line), ZoneType.Graveyard);
            if (Regex.IsMatch(line, @"^You may cast ~ from your graveyard\.$", Options)) return TryRareEntersLine(line);
            var activated = ActivatedLine.Match(line);
            return activated.Success && OwnCost.IsMatch(activated.Groups["cost"].Value) && TryActivated(activated.Groups["cost"].Value, activated.Groups["text"].Value, line);
        }

        /// <summary>Only counts when all that it has added works in that zone, because a spell is never on the battlefield.</summary>
        private bool TryAbilityOfCard(Func<bool> read, ZoneType zone)
        {
            var start = _behavior.Triggers.Count;
            if (!read()) return false;
            if (_behavior.Triggers.Skip(start).All(t => t.Zone == zone)) return true;
            _behavior.Triggers.RemoveRange(start, _behavior.Triggers.Count - start);
            return false;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] NearStaticRules =
        {
            new StaticRule(@"(?:As long as (?<if>[^,]+), )?if a triggered ability of (?<what>[^,]+?) triggers(?: while (?<while>[^,]+))?, that ability triggers an additional time", (p, m) =>
            {
                Condition condition = null;
                foreach (var name in new[] { "if", "while" })
                {
                    if (m.Groups[name].Success && (condition = p.ParseCondition(m.Groups[name].Value)) == null) return null;
                }
                var filters = Regex.Split(m.Groups["what"].Value, " or ", Options).Select(p.ParseAbilityOwner).ToList();
                return filters.Contains(null) ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Condition = condition,
                        Replacement = new ReplacementEffect(ReplacementType.TriggersAgain)
                        {
                            Cards = new CardFilter(m.Groups["what"].Value) { Where = (card, c) => filters.Any(f => f.Matches(card, c)) }, IncludesSpells = Regex.IsMatch(m.Groups["what"].Value, @"\bspell\b", Options)
                        }
                    }
                };
            }),
            new StaticRule(@"if (?:(?<damage>an? (?<by>.+?) dealing combat damage to a player)|(?<draw>a player drawing a card)|(?<hurt>an? (?<by>.+?) being dealt damage)|(?<up>turning a face-down permanent face up)) causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time", (p, m) =>
            {
                var by = m.Groups["by"].Success ? p.ParsePermanents(m.Groups["by"].Value) : new CardFilter("cards");
                return by == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Replacement = new ReplacementEffect(ReplacementType.TriggersAgain)
                        {
                            Cards = new CardFilter("permanents you control") { Side = Side.You }, CausedBy = by,
                            Cause = m.Groups["damage"].Success ? TriggerType.DealsCombatDamage : m.Groups["draw"].Success ? TriggerType.DrawsCard : m.Groups["hurt"].Success ? TriggerType.IsDealtDamage : TriggerType.TurnedFaceUp
                        }
                    }
                };
            }),
            new StaticRule(@"(?<you>your opponents and )?creatures your opponents control(?: with hexproof)? can be the targets of spells and abilities(?<mine> you control)? as though they didn't have hexproof(?<ward>\. Ward abilities of those creatures don't trigger)?", (p, m) =>
                m.Groups["ward"].Success ? null : Only(m, new RuleChange(RuleType.IgnoresHexproof) { Player = m.Groups["mine"].Success ? Side.You : Side.Any, AlsoPlayers = m.Groups["you"].Success, Cards = new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent } })),
            new StaticRule(@"if an? (?<what>[^,]+?) would enter and it wasn't cast, exile it instead", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter cards ? Only(m, new RuleChange(RuleType.ExilesUncast) { Cards = cards }) : null)
        };

        /// <summary>Whose triggered abilities are meant: "~", "an Equipment attached to it", "a colorless spell you control".</summary>
        private CardFilter ParseAbilityOwner(string text)
        {
            text = Regex.Replace(text, @"\battached to it\b", "attached to ~", Options);
            if (text == "~") return new CardFilter("this") { Where = (card, c) => card == c.Source };
            var one = Regex.Replace(text, "^an? ", "", Options);
            if (!Regex.IsMatch(one, @"\bspell you control$", Options)) return ParsePermanents(one);
            var spell = ParseNoun(Regex.Replace(one, " you control$", "", Options));
            return spell == null || !spell.IsSpell ? null : new CardFilter(one) { Where = (card, c) => card.Zone == ZoneType.Stack && card.ControllerId == c.ControllerId && spell.Filter.Matches(card, c) };
        }

        // ---------------------------------------------------------------- Nouns

        private bool AddNearQualifier(ref string text, Noun noun, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            if (AddSentenceQualifier(ref text, noun, conditions) || AddPlainQualifier(ref text, conditions) || AddBroadQualifier(ref text, conditions) || AddRemainingQualifier(ref text, conditions) || AddSharedQualifier(ref text, conditions) || AddMiddleQualifier(ref text, conditions) || AddMoreMiddleQualifier(ref text, conditions) || (_isSeldom && AddSeldomQualifier(ref text, conditions))) return true;
            if (!text.EndsWith("commander you own", StringComparison.OrdinalIgnoreCase)) return false;
            conditions.Add((card, c) => card.OwnerId == c.ControllerId);
            text = text.Substring(0, text.Length - " you own".Length);
            return true;
        }

        // ---------------------------------------------------------------- Amounts, conditions and events

        private static readonly Regex CommanderCasts = new Regex(@"^times? (?:(?<who>you've|they've) cast (?:your|a|their) commander|(?<it>it's|that card's|~'s) been cast) from the command zone this game$", Options);

        private Amount ParseNearCount(string text)
        {
            if (CastFromElsewhere.IsMatch(text)) return new Amount(text, c => CountCastFromElsewhere(c));
            if (ParseSentenceCount(text) is Amount sum) return sum;
            var match = CommanderCasts.Match(text);
            if (match.Success)
            {
                int Casts(PlayerState player) => player.CommanderTaxByCardId.Values.Sum() / GameEngine.CommanderTaxStep;
                if (match.Groups["who"].Success)
                {
                    if (match.Groups["who"].Value.StartsWith("y", StringComparison.OrdinalIgnoreCase)) return new Amount(text, c => Casts(c.Controller));
                    var they = _scope.ThatPlayer;
                    return they == null ? null : new Amount(text, c => they.Find(c).Take(1).Sum(Casts));
                }
                var it = match.Groups["it"].Value.StartsWith("~", StringComparison.Ordinal) ? CardSet.Source : _scope.It;
                return it == null ? null : new Amount(text, c => it.Recall(c).Take(1).Sum(card => c.State.GetPlayer(card.OwnerId).CommanderTaxByCardId.TryGetValue(card.InstanceId, out var tax) ? tax / GameEngine.CommanderTaxStep : 0));
            }
            match = Regex.Match(text, "^(?<who>opponents?|players?) (?<limit>(?:who|with) .+)$", Options);
            if (match.Success && ParsePlayerLimit(match.Groups["limit"].Value) is Func<PlayerState, EffectContext, bool> fits)
            {
                var isOpponents = match.Groups["who"].Value.StartsWith("o", StringComparison.OrdinalIgnoreCase);
                // Who lost life this turn still counts after losing the game.
                var isPast = match.Groups["limit"].Value.EndsWith(" this turn", StringComparison.OrdinalIgnoreCase);
                return new Amount(text, c => (isPast ? c.State.Players : c.State.LivingPlayers).Count(p => !(isOpponents && p.PlayerId == c.ControllerId) && fits(p, c)));
            }
            match = Regex.Match(text, "^greatest number of creatures you control that have a creature type in common$", Options);
            return match.Success ? MostOfOneType : null;
        }

        private static Amount MostOfOneType => new Amount("the most creatures of one type", c =>
        {
            var creatures = c.Controller.Battlefield.Where(o => o.IsCreature).ToList();
            return creatures.Count == 0 ? 0 : Math.Max(creatures.Count(o => Subtypes.CreatureTypes.All(o.Effective.HasType)),
                creatures.SelectMany(o => Subtypes.CreatureTypes.Where(o.Effective.HasType)).GroupBy(t => t).Select(g => g.Count()).DefaultIfEmpty(0).Max());
        });

        private Amount ParseNearAmount(string text)
        {
            if ((ParseSentenceAmount(text) ?? ParseSharedAmount(text) ?? ParseMiddleAmount(text) ?? ReadFrom(MoreMiddleAmounts, text) ?? ReadFrom(LateMiddleAmounts, text) ?? ParseLastAmount(text) ?? ParseLastTextAmount(text) ?? (_isSeldom ? ReadFrom(LastMiddleAmounts, text) ?? ParseSeldomAmount(text) : null)) is Amount amount) return amount;
            if (Regex.IsMatch(text, "^the greatest number of creatures you control that have a creature type in common$", Options)) return MostOfOneType;
            return Regex.IsMatch(text, "^the number of times? .+ command zone this game$", Options) ? ParseNearCount(text.Substring("the number of ".Length)) : null;
        }

        // ---------------------------------------------------------------- What a player does

        private static readonly Rule[] NearPassages =
        {
            new Rule(@"Each player chooses (?<n>an?|one|two|three|four|five) (?<what>[^.]+?) they control\. (?<do>Return all) (?<all>[^.]+?) not chosen this way to their owners' hands\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var all = p.ParsePermanents(m.Groups["all"].Value);
                if (filter == null || all == null || p.ParsePermanents(m.Groups["what"].Value + "s")?.Text != all.Text && Regex.Replace(all.Text, "s$", "") != filter.Text) return null;
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new KeepChosen(filter, ParseWord(m.Groups["n"].Value.ToLowerInvariant()), "return"));
            }),
            new Rule(@"You may behold an? (?<type>[a-z]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var then = p.ParseSentence(m.Groups["then"].Value);
                var type = ParseType(m.Groups["type"].Value);
                return type == null || then == null ? null : p.Then(m, new Script(c => NearScripts.Behold(c, type, then)));
            })
        };

        private static readonly Rule[] NearPlayerRules =
        {
            new Rule("sacrifice an? (?<what>[^,]+?) with the least (?<stat>power|toughness|mana value) among (?<same>[^,]+?)(?: they control| you control)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null || p.ParsePermanents(m.Groups["same"].Value) == null || !m.Groups["same"].Value.StartsWith(m.Groups["what"].Value, StringComparison.OrdinalIgnoreCase)) return null;
                var stat = m.Groups["stat"].Value.ToLowerInvariant();
                p._scope.Mention(CardSet.Selected);
                return new SacrificeGreatest(p._who, filter, card => -(stat == "power" ? card.Power : stat == "toughness" ? card.Toughness : card.ManaValue));
            }),
            new Rule("exile an? (?<what>[^,]+?) with the greatest (?<stat>mana value|power) among (?<same>[^,]+?)(?: they control| you control)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null || p.ParsePermanents(m.Groups["same"].Value) == null || !m.Groups["same"].Value.StartsWith(m.Groups["what"].Value, StringComparison.OrdinalIgnoreCase)) return null;
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                p._scope.Mention(CardSet.Selected);
                return new SacrificeGreatest(p._who, filter, card => isPower ? card.Power : card.ManaValue) { IsExile = true };
            })
        };

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex NewMonarch = new Regex("^(?<who>target player|target opponent|that player|defending player) becomes the monarch$", Options);
        private static readonly Regex TransformsAll = new Regex("^transform (?<cards>all .+|target .+|each .+)$", Options);
        private static readonly Regex AttacksThem = new Regex(@"^(?<create>create .+?) (?:that's|that are) (?:tapped and )?attacking (?:that player|that opponent)$", Options);
        private static readonly Regex DifferentColors = new Regex("^add two mana of different colors$", Options);
        private static readonly Regex BackFromThisWay = new Regex(@"^return (?<n>an?|each|up to one|up to two) (?<what>[a-z ]*?card) put into (?:a|your|their) graveyard this way to the battlefield(?<tapped> tapped)?(?<yours> under your control)?$", Options);
        private static readonly Regex OthersOfThat = new Regex("^(?:each of that player's opponents|each opponent of that player) (?<does>.+)$", Options);

        private Effect ParseNearClause(string text)
        {
            if (ParseNearSentence(text) is Effect sentence) return AfterChoices(sentence, text);
            var match = NewMonarch.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).Take(1).ToList()) c.Game.BecomeMonarch(player.PlayerId);
                });
            }
            match = TransformsAll.Match(text);
            if (match.Success) return On(match, c => new Transform(c), allowGroups: true);
            if (text.Equals("each opponent is hurt by who attacks them", StringComparison.OrdinalIgnoreCase))
            {
                return new Act(c =>
                {
                    foreach (var player in PlayerSet.Opponents.Find(c).ToList())
                    {
                        var count = c.State.Combat?.Attackers.Count(a => a.Target.PlayerId == player.PlayerId) ?? 0;
                        if (count > 0) c.Game.ChangeLife(player.PlayerId, -count);
                    }
                });
            }
            match = AttacksThem.Match(text);
            if (match.Success)
            {
                if (_scope.ThatPlayer == null) return null;
                _scope.AttacksWhom = _scope.ThatPlayer;
                var create = ParseClause($"{match.Groups["create"].Value} that's tapped and attacking");
                _scope.AttacksWhom = null;
                return create;
            }
            if (DifferentColors.IsMatch(text)) return new Script(NearScripts.AddTwoColors);
            match = BackFromThisWay.Match(text);
            if (match.Success)
            {
                if (_scope.Destroyed == null) return null;
                _scope.Destroyed.SelectsCards = true;
                var filter = ParsePileCards(match.Groups["what"].Value);
                if (filter == null) return null;
                var n = match.Groups["n"].Value.ToLowerInvariant();
                var (most, isUpTo) = (n == "each" ? int.MaxValue : n.EndsWith("two", StringComparison.Ordinal) ? 2 : 1, n.StartsWith("up", StringComparison.Ordinal));
                var isOwn = text.IndexOf("into your graveyard", StringComparison.OrdinalIgnoreCase) >= 0;
                var place = new PilePlace { Zone = ZoneType.Battlefield, IsTapped = match.Groups["tapped"].Success, IsYours = match.Groups["yours"].Success };
                _scope.Mention(CardSet.Selected);
                return new Script(c => NearScripts.ReturnGone(c, filter, most, isUpTo, isOwn, place));
            }
            match = OthersOfThat.Match(text);
            if (match.Success && _scope.ThatPlayer is PlayerSet that)
            {
                var others = new PlayerSet("each opponent of that player", c => that.Find(c).Take(1).SelectMany(p => c.State.TurnOrderFrom(p.PlayerId).Where(o => o.PlayerId != p.PlayerId)).ToList());
                var may = Regex.Match(match.Groups["does"].Value, "^may (?<does>.+)$", Options);
                if (!may.Success) return ParseParts(others, match.Groups["does"].Value) ?? ParsePredicate(others, match.Groups["does"].Value);
                var question = AskWhether(others, may.Groups["does"].Value);
                var does = ParsePredicate(PlayerSet.Deciding, may.Groups["does"].Value);
                return does == null ? null : new AskPlayer(others, question, does, new Sequence());
            }
            return null;
        }
    }
}

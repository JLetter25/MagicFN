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
    // Wordings that the most played cards still missed: abilities that are gained for good, permanents that become another
    // thing altogether, prices for entering, counters that move from one permanent to another, copies of exiled cards,
    // creature cards that come back with an Aura on them, and abilities that have to be harnessed.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex HadCounters = new Regex(@"^When(?:ever)? [^.]*?(?:leaves the battlefield|dies)[^.]*?, if it had (?:one or more )?counters on it, ", Options);
        private static readonly Regex PaysToEnter = new Regex(@"^If ~ would enter, (?<may>you may )?(?<how>discard|sacrifice) (?<n>an?|two|three) (?<what>[^.]+?) instead\. If you do, put ~ onto the battlefield\. If you don't, put it into its owner's graveyard\.$", Options);
        private static readonly Regex LuckyStart = new Regex(@"^If ~ is in your opening hand and you're not the starting player, you may begin the game with ~ on the battlefield with a (?<type>[a-z]+) counter on it\. If you do, exile a card from your hand\.$", Options);
        private static readonly Regex Hurried = new Regex(@"^You may cast ~ as though it had flash\. If you cast it any time a sorcery couldn't have been cast, the controller of the permanent it becomes sacrifices it at the beginning of the next cleanup step\.$", Options);
        private static readonly Regex Reanimates = new Regex(@"^When ~ enters, if it's on the battlefield, it (?:loses ""enchant creature card in a graveyard"" and gains|(?<becomes>becomes an Aura with)) ""enchant creature put onto the battlefield with ~\."" " +
            @"(?:Return|Put) (?:enchanted creature card|(?<target>target creature card from a graveyard)) (?:on)?to the battlefield (?<tapped>tapped )?under your control and attach ~ to it\. When ~ leaves the battlefield, that creature's controller sacrifices it\.$", Options);
        private static readonly Regex ExilesFinds = new Regex(@"^While an opponent is searching their library, they exile each card they find\. You may play those cards for as long as they remain exiled, and you may spend mana as though it were mana of any color to cast them\.$", Options);
        private static readonly Regex SpliceOnto = new Regex($@"^Splice onto (?<onto>Arcane) (?<cost>{Mana})$", Options);
        private static readonly Regex CopyWithRest = new Regex(@"^You may have ~ enter as a copy of (?<cards>[^,.]+), except it has ~'s other abilities\.$", Options);
        private static readonly Regex GrowsByAttacks = new Regex(@"^(?<cards>Each creature you control|~) gets \+1/\+0 for each time it has attacked this turn\.$", Options);
        private static readonly Regex BuriedElsewhere = new Regex(@"^If a card would be put into (?<whose>an opponent's|your|a) graveyard from anywhere, instead exile it with an? (?<type>[a-z]+) counter on it\.$", Options);

        /// <summary>True while a line is read that is about the counters of something that has just left.</summary>
        private bool _hadCounters;

        /// <summary>What <see cref="CopyRule"/> gets once all lines are read: "except it has ~'s other abilities".</summary>
        private CopyChanges _keepsRest;

        private bool TryStapleLine(string line)
        {
            _hadCounters = HadCounters.IsMatch(line);
            if (_isSpell) return false;

            var match = PaysToEnter.Match(line);
            if (match.Success)
            {
                var isDiscard = match.Groups["how"].Value.Equals("discard", StringComparison.OrdinalIgnoreCase);
                var noun = ParseNoun(match.Groups["what"].Value);
                if (noun == null || noun.IsSpell || noun.IsCard != isDiscard || noun.HasZone || _behavior.Enters?.Price != null) return false;
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                _behavior.Enters.Price = new EntersPrice
                {
                    Cards = noun.Filter, Count = Math.Max(1, ParseWord(match.Groups["n"].Value.ToLowerInvariant())), IsDiscard = isDiscard, IsOptional = match.Groups["may"].Success
                };
                return true;
            }
            match = LuckyStart.Match(line);
            if (match.Success)
            {
                _behavior.MayBeginInPlay = true;
                _behavior.BeginsLaterWith = match.Groups["type"].Value.ToLowerInvariant();
                return true;
            }
            if (Hurried.IsMatch(line))
            {
                _behavior.Keywords.Add(Keyword.Flash);
                return _behavior.IsSacrificedAfterFlash = true;
            }
            match = Reanimates.Match(line);
            if (match.Success)
            {
                var becomes = match.Groups["becomes"].Success;
                // One of them targets the card, and the other one is on it already.
                if (becomes != match.Groups["target"].Success) return false;
                var card = becomes ? Aim("target creature card from a graveyard") : new CardSet("the enchanted card", c => c.Source.AttachedToId is int id && c.State.GetCard(id) is CardInstance host && host.Zone == ZoneType.Graveyard ? new[] { host } : Array.Empty<CardInstance>());
                When(line, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Reanimate(card, match.Groups["tapped"].Success, becomes), new Condition("it's on the battlefield", c => c.IsSourceStillThere));
                return true;
            }
            // The other half of Opposition Agent. The rule itself comes from "You control your opponents while they're searching their libraries."
            if (ExilesFinds.IsMatch(line)) return _behavior.Statics.Any(s => s.Rule?.Type == RuleType.TakesSearches);
            match = CopyWithRest.Match(line);
            if (match.Success && _behavior.EntersAsCopy == null)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                if (filter == null) return false;
                _behavior.EntersAsCopy = new CopyRule(filter, _keepsRest = new CopyChanges());
                return true;
            }
            match = GrowsByAttacks.Match(line);
            if (match.Success)
            {
                var filter = match.Groups["cards"].Value == "~" ? Such("~", (card, c) => card == c.Source) : Kind("creatures you control");
                Always(line, filter, new Modification { Power = new Amount("the times it has attacked", c => c.State.History.Count(e => e.Type == TriggerType.Attacks && c.Affected != null && e.IsAbout(c.Affected))) });
                return true;
            }
            match = BuriedElsewhere.Match(line);
            if (match.Success)
            {
                var whose = match.Groups["whose"].Value.ToLowerInvariant();
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    Replacement = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Player = whose == "a" ? Side.Any : whose == "your" ? Side.You : Side.Opponent, OnlyCards = true, CounterType = match.Groups["type"].Value.ToLowerInvariant() }
                });
                return true;
            }
            return false;
        }

        private bool TrySplice(string text)
        {
            var match = SpliceOnto.Match(text);
            if (!match.Success || !_isSpell) return false;
            _behavior.Splice = (match.Groups["onto"].Value, ManaCost.Parse(match.Groups["cost"].Value));
            return true;
        }

        /// <summary>For "except it has ~'s other abilities", which are only known once the whole card has been read.</summary>
        private void KeepRest()
        {
            if (_keepsRest == null) return;
            var rest = new CardBehavior();
            rest.Include(_behavior);
            _keepsRest.Abilities.Include(rest);
        }

        // ---------------------------------------------------------------- Becoming another thing

        private static readonly Regex NewThing = new Regex(@"^(?<cards>.+?)(?:'s| is| becomes?) an? (?<look>[A-Za-z ]+?) with (?:""(?<quoted>[^""]+)""|(?<keyword>crew \d+)),?(?: and (?:it )?loses all other (?<lost>card types and abilities|abilities|card types))$", Options);

        /// <summary>"... is a colorless land with "{T}: Add {C}" and loses all other card types and abilities".</summary>
        private Modification ParseNewThing(Match match)
        {
            var (types, colors) = (new List<string>(), (ManaType[])null);
            foreach (var word in match.Groups["look"].Value.Split(' '))
            {
                if (word.Equals("colorless", StringComparison.OrdinalIgnoreCase)) colors = Array.Empty<ManaType>();
                else if (ParseColor(word) is ManaType color) colors = new[] { color };
                else if (ParseType(word) is string type) types.Add(type);
                else return null;
            }
            // A new creature would need power and toughness, which this does not say.
            if (types.Count == 0 || types.Contains("Creature")) return null;
            var abilities = ParseQuoted(match.Groups["quoted"].Success ? match.Groups["quoted"].Value : Capitalize(match.Groups["keyword"].Value));
            return abilities == null ? null : new Modification
            {
                AddTypes = types, ReplacesTypes = true, SetColors = colors, Abilities = abilities, RemovesAbilities = match.Groups["lost"].Value.EndsWith("abilities", StringComparison.OrdinalIgnoreCase)
            };
        }

        private static readonly StaticRule[] StapleStaticRules =
        {
            new StaticRule(@"Creatures you control can boast twice during each of your turns rather than once", (p, m) => Only(m, new RuleChange(RuleType.BoastsTwice) { Player = Side.You })),
            new StaticRule(@"You control your opponents while they're searching their libraries", (p, m) => Only(m, new RuleChange(RuleType.TakesSearches) { Player = Side.Opponent })),
        };

        private static readonly StaticRule NewThingRule = new StaticRule(@"(?<all>enchanted (?:permanent|creature|land|artifact) is an? .+ loses all other .+)", (p, m) =>
        {
            var match = NewThing.Match(m.Value);
            var change = match.Success ? p.ParseNewThing(match) : null;
            var (subject, cards) = change == null ? (TriggerSubject.Anything, null) : p.ParseSubject(match.Groups["cards"].Value);
            return subject != TriggerSubject.Attached ? null : new[] { new StaticAbility(m.Value) { AppliesTo = subject, Cards = cards, Change = change } };
        });

        // ---------------------------------------------------------------- Sentences

        private static readonly Regex GainsForGood = new Regex(@"^(?<cards>.+?) gains? ""(?<one>[^""]+)""(?: and ""(?<two>[^""]+)"")?$", Options);
        private static readonly Regex PutsThoseCounters = new Regex(@"^put those counters on (?<cards>.+)$", Options);
        private static readonly Regex MovesCounters = new Regex(@"^move (?<n>all|any number of) counters from (?<cards>.+?) (?:on)?to (?<to>.+)$", Options);
        private static readonly Regex Harness = new Regex(@"^harness ~$", Options);

        /// <summary>Text within a text in quotation marks has single ones, which become double ones when it is read by itself.</summary>
        private static string Unnest(string quoted) => Regex.Replace(quoted, @"(?<=^|\s)'(?<inner>[^']*(?:'(?:s|t|re)\b[^']*)*)'", "\"${inner}\"");

        /// <summary>"A second target creature" is another one than the first.</summary>
        private CardSet ParseSecondTarget(string text) => ParseCards(Regex.Replace(text, "^a second target", "another target", Options));

        private Effect ParseStapleClause(string text)
        {
            var match = GainsForGood.Match(text);
            if (match.Success)
            {
                var gained = new CardBehavior();
                foreach (var quoted in new[] { match.Groups["one"], match.Groups["two"] }.Where(g => g.Success))
                {
                    var one = ParseQuoted(Unnest(quoted.Value));
                    if (one == null) return null;
                    gained.Include(one);
                }
                return On(match, c => new GainForGood(c, gained));
            }
            match = NewThing.Match(text);
            if (match.Success)
            {
                var change = ParseNewThing(match);
                return change == null ? null : On(match, c => new ChangeUntilEot(c, _ => change) { Duration = Duration.Permanent });
            }
            match = PutsThoseCounters.Match(text);
            if (match.Success)
            {
                return !_hadCounters ? null : On(match, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) foreach (var pair in c.Trigger?.Snapshot?.Counters ?? new Dictionary<string, int>()) c.Game.AddCounters(card.InstanceId, pair.Key, pair.Value);
                }));
            }
            match = MovesCounters.Match(text);
            if (match.Success)
            {
                var from = ParseCards(match.Groups["cards"].Value);
                var to = from == null ? null : ParseSecondTarget(match.Groups["to"].Value);
                return to == null ? null : new MoveCounters(from, to, match.Groups["n"].Value.Equals("all", StringComparison.OrdinalIgnoreCase));
            }
            if (Harness.IsMatch(text))
            {
                return new Act(c =>
                {
                    if (!c.IsSourceStillThere || c.Source.IsHarnessed) return;
                    c.Source.IsHarnessed = true;
                    c.State.Touch();
                    c.Game.Write($"{c.Source.Name} is harnessed.");
                });
            }
            return null;
        }

        private static Condition Harnessed => new Condition("it is harnessed", c => c.Source.IsHarnessed);

        // ---------------------------------------------------------------- Several sentences

        private const string CopyIt = @"For each card exiled this way, copy it, and you may cast the copy without paying its mana cost\.";

        private static readonly Rule[] StaplePassages =
        {
            new Rule(@"(?<before>.*?any number of target [^.]*?cards?) that each have a different mana value(?<limit> X or less)?(?<after>[^.]*)\.(?<rest>.*)", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                var limit = m.Groups["limit"].Success ? " with mana value X or less" : "";
                var before = Regex.Replace(m.Groups["before"].Value, "^Return from your graveyard to the battlefield (?<what>.+)$", "Return ${what}" + limit + " from your graveyard to the battlefield", Options);
                var effect = p.ParseSentence(before.Contains(" with mana value X or less") ? before + m.Groups["after"].Value : before + limit + m.Groups["after"].Value);
                if (effect == null || p._scope.Targets.Count == start) return null;
                foreach (var target in p._scope.Targets.Skip(start)) target.HasOwnManaValue = true;
                return p.Then(m, effect);
            }),
            // With "each" it is the overloaded spell.
            new Rule(@"Exile (?<how>target|each) card that's an instant or sorcery from your graveyard\. " + CopyIt + "(?<rest>.*)", (p, m) =>
            {
                var filter = new CardFilter("instant or sorcery card", "Instant", "Sorcery") { Side = Side.You };
                var cards = CardSet.All(filter, ZoneType.Graveyard);
                if (m.Groups["how"].Value.Equals("target", StringComparison.OrdinalIgnoreCase))
                {
                    p._scope.Targets.Add(new TargetSpec("target instant or sorcery card in your graveyard", filter, ZoneType.Graveyard));
                    cards = CardSet.Target(p._scope.Targets.Count - 1);
                }
                return p.Then(m, new Script(c => StapleScripts.ExileAndCopy(c, cards)));
            }),
            new Rule(@"You may copy the exiled card\. If you do, you may cast the copy without paying its mana cost\.", (p, m) => new Script(c => StapleScripts.CastCopies(c, CardSet.ExiledWithSource.Find(c).ToList()))),
            new Rule(@"Proliferate, then choose any number of permanents you control that had a counter put on them this way\. Those permanents phase out\.", (p, m) => new Script(StapleScripts.ProliferateAndHide)),
            new Rule(@"Search your library for a card, exile it face down, then shuffle\. If ~ was bargained, you may cast the exiled card without paying its mana cost if that spell's mana value is (?<n>\d+) or less\. Put the exiled card into your hand if it wasn't cast this way\.", (p, m) =>
            {
                var (wasBargained, most) = (Condition.CastWith("Bargain"), int.Parse(m.Groups["n"].Value));
                return new Script(c => StapleScripts.BeseechTheMirror(c, wasBargained, most));
            }),
            new Rule(@"Each player puts a (?<type>[a-z]+) counter on a creature they control and sacrifices the rest\. Each of those creatures can't attack you or planeswalkers you control for as long as it has a \k<type> counter on it\.", (p, m) =>
                new Script(c => StapleScripts.PromiseOfLoyalty(c, m.Groups["type"].Value.ToLowerInvariant()))),
            new Rule(@"Choose an exiled card an opponent owns with an? (?<type>[a-z]+) counter on it\. You may play it this turn without paying its mana cost\.", (p, m) =>
                new Script(c => StapleScripts.PlayMarkedCard(c, m.Groups["type"].Value.ToLowerInvariant()))),
            new Rule(@"there's an additional combat phase after this phase\. At the beginning of that combat, (?<then>.+)", (p, m) =>
            {
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count > 0 ? null : new AddCombatWith(m.Groups["then"].Value, then);
            })
        };

        // ---------------------------------------------------------------- Parts of sentences

        private static readonly Regex OneOfThreeEvents = new Regex(@"^(?<who>an opponent|a player|you) (?<one>[^,]+), (?<two>[^,]+), or (?<three>[^,]+)$", Options);
        private static readonly Regex PutThisWay = new Regex(@"^you put an? (?<what>[A-Za-z, -]+?) onto the battlefield this way$", Options);
        private static readonly Regex HasAnyCounters = new Regex(@"^~ has counters on it$", Options);
        private static readonly Regex WithCost = new Regex(@"^(?<rest>.+?) with mana cost (?<one>(?:\{[^{}]+\})+)(?: or (?<two>(?:\{[^{}]+\})+))?$", Options);

        private List<TriggerCondition> ParseThreeEvents(string text)
        {
            var match = OneOfThreeEvents.Match(text);
            if (!match.Success) return null;
            string Say(string n) => $"{match.Groups["who"].Value} {match.Groups[n].Value}";
            var first = ParseBoth(Say("one"), Say("two"));
            if (first == null) return null;
            var meaning = _scope;
            ForgetEvent();
            var third = ParseEvent(Say("three"));
            if (third == null) return null;
            KeepSharedMeaning(meaning);
            return first.Concat(third).ToList();
        }

        private Condition ParseStapleCondition(string text)
        {
            var match = PutThisWay.Match(text);
            if (match.Success)
            {
                var filter = ParseMoved(match.Groups["what"].Value);
                if (filter == null) return null;
                var moved = FindMoved("put onto the battlefield", new CardFilter("card"), false);
                // What it is on the battlefield counts, which may be more than what is printed on it.
                return new Condition(text, c => moved(c).Any(s => c.State.GetCard(s.CardId) is var card && card.Zone == ZoneType.Battlefield ? filter.Matches(card, c) : filter.MatchesSnapshot(s, c)));
            }
            return HasAnyCounters.IsMatch(text) ? new Condition(text, c => c.SourceCounters.Any(n => n.Value > 0)) : null;
        }

        private static readonly Regex DiedThisTurn = new Regex(@"^(?<rest>.+ graveyard) that (?:was|were) put there from the battlefield this turn$", Options);

        private static bool AddCostQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = DiedThisTurn.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => c.State.History.LastOrDefault(e => e.Type == TriggerType.PutIntoGraveyard && e.Card == card)?.CameFrom == ZoneType.Battlefield);
                text = match.Groups["rest"].Value;
                return true;
            }
            match = WithCost.Match(text);
            if (!match.Success) return false;
            var costs = new[] { match.Groups["one"], match.Groups["two"] }.Where(g => g.Success).Select(g => ManaCost.Parse(g.Value).Text).ToArray();
            // A land has no mana cost at all, which is not the same as {0}.
            conditions.Add((card, _) => !string.IsNullOrEmpty(card.Face.ManaCost?.Text) && costs.Contains(card.Face.ManaCost.Text));
            text = match.Groups["rest"].Value;
            return true;
        }
    }
}

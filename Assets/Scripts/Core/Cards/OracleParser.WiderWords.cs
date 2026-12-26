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
    // Families of sentences about several players or things at once: "for each player, ... target creature that player controls",
    // "each player puts ... from their hand", "and all other permanents with the same name", villainous choices, and more ways to
    // be a copy.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] WiderMeanings = new[]
        {
            ("^(?:he|she) (?<rest>(?:connives|gains|gets|deals|fights|becomes|has|explores|endures) ?.*)$", "it ${rest}"),
            ("^you and target opponent each (?<verb>draw|gain|lose) (?<what>.+)$", "${verb} ${what}. Target opponent ${verb}s ${what}"),
            ("^you and (?<who>the attacking player|that player) each (?<one>draw) (?<n>a card|[a-z]+ cards) and (?<two>lose) (?<m>[0-9]+ life)$", "you draw ${n} and lose ${m}. ${who} draws ${n} and loses ${m}"),
            ("^(?<verb>target creature(?: you control)?|~|it|that creature) (?<gets>gets [+-][0-9X]+/[+-][0-9X]+) until end of turn and (?<then>can't be blocked (?:by [^.]+ )?this turn|gains .+ until end of turn)$", "${verb} ${gets} until end of turn. It ${then}"),
            ("^each creature deals damage to itself equal to its power$", "each creature damages itself"),
            // What happened to a target, or to each creature with overload, is all that it can mean.
            (@"^(?<do>.+? )each (?<kind>creature|artifact) that had an? [^.]+? counter put on it this way$", "${do}those ${kind}s"),
            ("^(?<many>one or two target [a-z ]+?s) each (?<does>gets? .+)$", "${many} ${does}")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] WiderPassages =
        {
            // All of them decide before anything moves (101.4).
            new Rule("(?<who>Each (?:player|opponent|other player)) may (?<verb>put|return|exile) an? (?<what>[^.]+? from their (?:hand or graveyard|hand|graveyard)(?: onto the battlefield| to the battlefield)?(?: tapped)?)\\.(?<rest>)", (p, m) =>
                p.ParseSentence($"{m.Groups["who"].Value} {m.Groups["verb"].Value}s up to one {m.Groups["what"].Value}")),
            new Rule(@"(?<all>.*for each [a-z]+ exiled this way, its controller searches their library for a basic land card)\. Those players put those cards onto the battlefield tapped, then shuffle\.", (p, m) =>
                p.ParseEffect(m.Groups["all"].Value + ", puts it onto the battlefield tapped, then shuffles.")),
            new Rule(@"Choose (?<how>target|each) (?<what>[^.]+)\. For each [a-z]+ chosen this way, create a token that's a copy of it\.", (p, m) => p.ParseEffect(
                m.Groups["how"].Value.Equals("each", StringComparison.OrdinalIgnoreCase) ? $"For each {m.Groups["what"].Value}, create a token that's a copy of it." : $"Create a token that's a copy of target {m.Groups["what"].Value}."))
        };

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex AsLongAsHere = new Regex("^As long as ~ is on the battlefield, it(?<rest>'s an? .+)$", Options);
        private static readonly Regex CheaperIfItHas = new Regex(@"^Each (?<what>[a-z ]*?)spell you cast costs (?<n>\{\d+\}) less to cast if it has (?<keyword>[a-z]+)\.$", Options);
        private static readonly Regex DevourKind = new Regex(@"^Devour (?<what>[A-Za-z]+) (?<n>\d+)$", Options);

        private static readonly Regex PlayTheseLands = new Regex("^You may play (?<lands>(?!lands)[A-Za-z ]*?lands|Plains|Islands|Swamps|Mountains|Forests)(?: and (?<spells>cast [^.]+? spells))? from (?<top>the top of )?your (?<zone>graveyard|library)\\.$", Options);
        private static readonly Regex LookAndMore = new Regex("^(?<look>You may look at the top card of your library any time), and (?<then>you may (?:play|cast) [^.]+\\.)$", Options);

        private bool TryWiderLine(string line)
        {
            var both = LookAndMore.Match(line);
            if (both.Success) return TryLine(both.Groups["look"].Value + ".") && TryLine(Capitalize(both.Groups["then"].Value));
            var play = PlayTheseLands.Match(line);
            if (play.Success)
            {
                var isLibrary = play.Groups["zone"].Value.Equals("library", StringComparison.OrdinalIgnoreCase);
                var lands = ParsePermanents(play.Groups["lands"].Value);
                if (lands == null || isLibrary != play.Groups["top"].Success) return false;
                if (play.Groups["spells"].Success && !TryLine($"You may {play.Groups["spells"].Value} from {(isLibrary ? "the top of " : "")}your {play.Groups["zone"].Value}.")) return false;
                _behavior.Statics.Add(Rules(play, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = isLibrary ? ZoneType.Library : ZoneType.Graveyard, ForLands = true, ForSpells = false, Cards = lands }));
                return true;
            }
            var match = AsLongAsHere.Match(line);
            if (match.Success) return TryLine("~ is" + match.Groups["rest"].Value.Substring(2));
            match = CheaperIfItHas.Match(line);
            if (match.Success) return TryLine($"{Capitalize(match.Groups["what"].Value + "spells")} you cast with {match.Groups["keyword"].Value} cost {match.Groups["n"].Value} less to cast.");
            return false;
        }

        private bool TryDevourKind(string text)
        {
            var match = DevourKind.Match(text);
            if (!match.Success || _behavior.Enters?.CounterType != null || _behavior.Enters?.Devours > 0) return false;
            var prey = ParsePermanents(match.Groups["what"].Value);
            if (prey == null) return false;
            _behavior.Enters = _behavior.Enters ?? new EntersRule();
            (_behavior.Enters.Devours, _behavior.Enters.DevoursOnly) = (int.Parse(match.Groups["n"].Value), prey);
            return true;
        }

        // ---------------------------------------------------------------- Nouns

        private static readonly Regex SameNameAs = new Regex("^(?<rest>.+?) with the same name as (?<as>that [a-z]+|it|~)$", Options);
        private static readonly Regex ExceptFor = new Regex("^(?<rest>.+?) except for (?<but>.+)$", Options);

        private bool AddWiderQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = SameNameAs.Match(text);
            if (match.Success)
            {
                var other = match.Groups["as"].Value == "~" ? CardSet.Source : _scope.That ?? _scope.It;
                if (other == null) return false;
                conditions.Add((card, c) => other.Recall(c).Any(o => card.HasNameOf(c.Remember(o).Names)));
                text = match.Groups["rest"].Value;
                return true;
            }
            var sum = Regex.Match(text, @"^(?<rest>.+?) with total power and toughness (?<n>\d+) or less$", Options);
            if (sum.Success)
            {
                var most = int.Parse(sum.Groups["n"].Value);
                conditions.Add((card, _) => card.Power + card.Toughness <= most);
                text = sum.Groups["rest"].Value;
                return true;
            }
            match = ExceptFor.Match(text);
            if (!match.Success) return false;
            var spared = Regex.Split(match.Groups["but"].Value, ",? and |, ", Options).Select(ParsePermanents).ToList();
            if (spared.Contains(null)) return false;
            conditions.Add((card, c) => !spared.Any(s => s.Matches(card, c)));
            text = match.Groups["rest"].Value;
            return true;
        }

        // ---------------------------------------------------------------- Amounts and conditions

        /// <summary>
        /// "The number of colors of mana spent to cast it": of this card, or of another spell in "whenever you cast a creature spell, ..." and "that spell".
        /// </summary>
        private Amount ParseColorsSpent(string text)
        {
            var match = Regex.Match(text, "^colors? of mana spent to cast (?<what>~|it|this spell|that spell)$", Options);
            if (!match.Success) return null;
            var what = match.Groups["what"].Value.ToLowerInvariant();
            var isOther = what == "that spell" || (what == "it" && _scope.It?.Text == CardSet.TriggerCard.Text);
            IReadOnlyList<ManaType> Find(EffectContext c) => isOther ? c.Trigger?.Item?.ManaSpent ?? c.Trigger?.Card?.ManaSpent
                : c.Item?.Kind == StackItemKind.Spell && c.Item.SourceCardId == c.Source.InstanceId ? c.Item.ManaSpent : c.Remember(c.Source).ManaSpent;
            return new Amount(text, c => Find(c)?.Where(m => m != ManaType.C).Distinct().Count() ?? 0);
        }

        private Amount ParseWiderCount(string text)
        {
            if (Regex.IsMatch(text, "^times (?:~|it) has mutated$", Options)) return new Amount(text, c => c.Source.TimesMutated);
            if (Regex.IsMatch(text, "^cards? exiled with (?:~|it)$", Options)) return new Amount(text, c => FindExiledWith(c).Count(o => o.Zone == ZoneType.Exile));
            if (ParseColorsSpent(text) is Amount colors) return colors;
            var match = Regex.Match(text, "^unspent (?<color>white|blue|black|red|green) mana you have$", Options);
            return match.Success && ManaCost.TryParseColor(match.Groups["color"].Value, out var color) ? new Amount(text, c => c.Controller.ManaPool[color]) : null;
        }

        private Amount ParseWiderAmount(string text)
        {
            if (Regex.IsMatch(text, "^that excess damage|the excess$", Options)) return new Amount(text, c => c.Trigger?.Excess ?? 0);
            return text.StartsWith("the number of ", StringComparison.OrdinalIgnoreCase) ? ParseWiderCount(text.Substring("the number of ".Length)) : null;
        }

        private static Condition ParseWiderCondition(string text) => Regex.IsMatch(text, "^it has mutate$", Options)
            ? new Condition(text, c => c.Trigger?.Item?.Kind == StackItemKind.Spell && c.State.GetCard(c.Trigger.Item.SourceCardId).GetFace(0).HasKeyword(AlternateFace.Mutate)) : null;

        private static readonly Regex DealtExcess = new Regex("^(?<who>.+?) (?<be>is|are) dealt excess (?<kind>noncombat |combat )?damage$", Options);

        private List<TriggerCondition> ParseWiderEvent(string text)
        {
            var match = DealtExcess.Match(text);
            if (!match.Success) return null;
            var found = Demand(ParseEvent($"{match.Groups["who"].Value} {match.Groups["be"].Value} dealt {match.Groups["kind"].Value}damage"), (e, _) => e.Excess > 0);
            if (found != null) _scope.ThatMuch = new Amount("that excess damage", c => c.Trigger?.Excess ?? 0);
            return found;
        }

        // ---------------------------------------------------------------- What a player does with cards of their own

        private static readonly Rule[] WiderPlayerRules =
        {
            new Rule(@"(?<verb>put|return|exile) (?<upto>up to )?(?<n>#) (?<what>[^.""]+?) from (?:your|their) (?<from>hand or graveyard|graveyard or hand|hand|graveyard)(?: (?<to>onto the battlefield|to the battlefield|into (?:your|their) hand|to (?:your|their) hand))?(?<tapped> tapped)?", (p, m) =>
            {
                var isExile = m.Groups["verb"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase);
                if (isExile == m.Groups["to"].Success || IsTargeting(m.Groups["what"].Value)) return null;
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                var from = m.Groups["from"].Value.ToLowerInvariant();
                if (filter == null) return null;
                var zones = new[] { ZoneType.Hand, ZoneType.Graveyard }.Where(z => from.Contains(z.ToString().ToLowerInvariant())).ToArray();
                var to = isExile ? new PilePlace { Zone = ZoneType.Exile }
                    : m.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase) ? new PilePlace { Zone = ZoneType.Hand } : new PilePlace { Zone = ZoneType.Battlefield, IsYours = p.IsYou, IsTapped = m.Groups["tapped"].Success };
                var who = p._who;
                return p.With(m, n =>
                {
                    p._scope.Mention(CardSet.Selected);
                    return new Script(c => WiderScripts.MoveOwn(c, who, filter, n, zones, to, m.Groups["upto"].Success))
                    {
                        Needs = c => m.Groups["upto"].Success || who.Find(c).Any(o => zones.SelectMany(o.GetZone).Count(card => filter.Matches(card, c)) >= n.Evaluate(c))
                    };
                });
            }),
            new Rule(@"exile all (?:but the bottom (?:(?<n>#) )?)?cards? (?:of|from) (?:your|their) library(?<hidden> face down)?", (p, m) =>
            {
                var but = !m.Value.Contains(" but ") ? 0 : m.Groups["n"].Success ? p.ParseNumber(m.Groups["n"].Value) : 1;
                var who = p._who;
                var isHidden = m.Groups["hidden"].Success;
                return but == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList())
                    {
                        var cards = player.Library.Take(Math.Max(0, player.Library.Count - but.Evaluate(c))).Select(o => o.InstanceId).ToList();
                        if (isHidden) c.Game.ExileFaceDown(cards, null);
                        else c.Game.MoveCards(cards, ZoneType.Exile);
                    }
                });
            }),
            new Rule("exile all (?:the )?cards from (?:your|their) hand|exile (?:your|their) hand", (p, m) =>
            {
                var who = p._who;
                p._scope.Mention(CardSet.Selected);
                p._scope.ThatMuch = Amount.ThatMany;
                return new Act(c =>
                {
                    var cards = who.Find(c).SelectMany(o => o.Hand).Select(o => o.InstanceId).ToList();
                    ExileChosen(c, cards);
                });
            }),
            new Rule("exile (?<n>#) (?:(?<what>[^.]+?) )?cards? (?:at random from (?:your|their) graveyard|from (?:your|their) graveyard at random)", (p, m) =>
            {
                var who = p._who;
                var filter = m.Groups["what"].Success ? p.ParsePileCards(m.Groups["what"].Value + " card") : new CardFilter("card");
                return filter == null ? null : p.With(m, n =>
                {
                    p._scope.Mention(CardSet.Selected);
                    return new Act(c =>
                    {
                        var chosen = new List<int>();
                        foreach (var player in who.Find(c).ToList())
                        {
                            var cards = player.Graveyard.Where(o => filter.Matches(o, c)).Select(o => o.InstanceId).ToList();
                            c.State.Random.Shuffle(cards);
                            chosen.AddRange(cards.Take(n.Evaluate(c)));
                        }
                        ExileChosen(c, chosen);
                    });
                });
            }),
            new Rule(@"blights? (?<n>#)", (p, m) =>
            {
                var who = p._who;
                return p.With(m, n => new Script(c => LateScripts.Blight(c, who, n.Evaluate(c))) { Needs = c => LateScripts.CanBlight(c, who) });
            })
        };

        private static void ExileChosen(EffectContext c, IReadOnlyList<int> cards)
        {
            c.Game.MoveCards(cards, ZoneType.Exile);
            if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, cards, false);
            c.Selected.Clear();
            c.Selected.AddRange(cards.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
            c.LastAmount = c.Selected.Count;
        }

        private static bool IsTargeting(string text) => Regex.IsMatch(text, @"\btarget\b", Options);

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex OfEachPlayer2 = new Regex(@"^for each (?<who>opponent|player), (?:you )?(?<before>.*?)(?<upto>up to one )?(?<other>other )?target (?<what>[^.]+?) (?:(?:that (?:player|opponent) controls|they control)|(?<grave>(?:in|from) that (?:player|opponent)'s graveyard))(?<after>.*)$", Options);
        private static readonly Regex ChooseForEach = new Regex(@"^for each (?<who>opponent|player), (?:you )?choose (?:an?|(?<upto>up to one)) (?!target|of )(?<other>other )?(?<what>[^.]+?) (?:(?:that (?:player|opponent) controls|they control)|(?<grave>in that (?:player|opponent)'s graveyard))$", Options);
        private static readonly Regex AndTheSame = new Regex(@"^(?<verb>destroy|exile|return|tap) (?<one>(?:up to one )?target [^,]+?) and all (?:other )?(?<two>[^,]+? with the same name as that [a-z]+)(?<from> from your graveyard)?(?<after> to (?:your|their owners'|its owner's) hands?| to the battlefield(?: tapped)?)?$", Options);
        private static readonly Regex AndTokens = new Regex(@" (?:that player|its controller) controls with the same name", Options);
        private static readonly Regex Villainous = new Regex(@"^(?<who>.+?) faces a villainous choice — (?<what>.+)$", Options);
        private static readonly Regex Suspects = new Regex("^suspect (?<cards>.+)$", Options);
        private static readonly Regex CountsOn = new Regex("^put (?:its|~'s|that creature's) counters on (?<cards>target .+)$", Options);
        private static readonly Regex CountersOneOf = new Regex(@"^counter target activated ability, triggered ability, or (?<what>[a-z ]+ spell)$", Options);
        private static readonly Regex AnyNumberOf = new Regex(@"^any number of target (?<who>opponents|players) (?:each )?(?<does>.+)$", Options);
        private static readonly Regex SpellOrCreature = new Regex(@"^return target spell or (?<what>creature) to its owner's hand$", Options);
        private static readonly Regex PlaceOrPlace = new Regex(@"^(?<before>(?:you may )?(?:put|search|return) .+? )(?<one>onto the battlefield|into your hand) or (?<two>(?:into your )?(?:hand|graveyard))(?<after>, .+)?$", Options);
        private static readonly Regex BecomesCopy = new Regex(@"^(?<cards>.+?) becomes? a copy of (?<of>.+?)(?<eot> until end of turn)?(?:, except (?<except>.+?))?(?<eot> until end of turn)?$", Options);
        private static readonly Regex ThisAbilityToo = new Regex(@"(?:^|,? and |, )(?:it |he |she )?(?:has )?this ability$", Options);

        private Effect ParseWiderClause(string text)
        {
            var match = OfEachPlayer2.Match(text);
            if (match.Success) return Try(() => ParseTargetOfEach(match));
            match = ChooseForEach.Match(text);
            if (match.Success)
            {
                var isGrave = match.Groups["grave"].Success;
                var noun = ParseNoun((match.Groups["other"].Success ? "other " : "") + match.Groups["what"].Value);
                if (noun == null || noun.IsSpell || noun.IsCard != isGrave || noun.HasZone || noun.HasOpenLimit) return null;
                var (onlyOpponents, isUpTo) = (match.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase), match.Groups["upto"].Success);
                _scope.Mention(CardSet.Selected);
                _scope.Those = CardSet.Selected;
                return new Script(c => WiderScripts.ChooseOfEach(c, onlyOpponents, noun.Filter, isGrave ? ZoneType.Graveyard : ZoneType.Battlefield, isUpTo));
            }
            match = AndTheSame.Match(text);
            if (match.Success) return ParseWithSameName(match);
            match = Villainous.Match(text);
            if (match.Success) return ParseVillainousChoice(match);
            match = Suspects.Match(text);
            if (match.Success)
            {
                return ParseCards(match.Groups["cards"].Value) is CardSet suspects ? new Act(c => WiderScripts.Suspect(c, suspects)) : null;
            }
            match = CountsOn.Match(text);
            if (match.Success)
            {
                var from = text.StartsWith("put ~", StringComparison.OrdinalIgnoreCase) ? CardSet.Source : text.StartsWith("put that", StringComparison.OrdinalIgnoreCase) ? _scope.That : _scope.It;
                var to = from == null ? null : ParseCards(match.Groups["cards"].Value);
                return to == null ? null : new Act(c =>
                {
                    if (from.Recall(c).FirstOrDefault() is CardInstance card) WiderScripts.PassOnCounters(c, card, to);
                });
            }
            match = CountersOneOf.Match(text);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                if (spells == null) return null;
                _scope.Targets.Add(new TargetSpec("target " + text.Substring("counter target ".Length), spells.Value.Filter, ZoneType.Stack) { Abilities = (_, __) => true });
                var index = _scope.Targets.Count - 1;
                return new CounterOnStack(index);
            }
            match = Regex.Match(text, "^counter (?:each|all) (?<what>[a-z ]*?spells?)(?<others> you don't control)?$", Options);
            if (match.Success)
            {
                var spells = ParseSpells(match.Groups["what"].Value);
                var onlyOthers = match.Groups["others"].Success;
                return spells == null ? null : new Act(c =>
                {
                    foreach (var item in c.State.Stack.Where(i => i.Kind == StackItemKind.Spell && i != c.Item && (!onlyOthers || i.ControllerId != c.ControllerId) && (spells.Value.Filter == null || spells.Value.Filter.Matches(c.State.GetCard(i.SourceCardId), c))).ToList())
                        c.Game.CounterStackItem(item.Id);
                });
            }
            match = AnyNumberOf.Match(text);
            // An amount such as "the number of cards in their graveyard" is another one for each of them, which is read elsewhere.
            if (match.Success && !match.Groups["does"].Value.Contains("equal to"))
            {
                const int most = 4;
                var does = Regex.Replace(match.Groups["does"].Value, "\\btheir hands\\b", "their hand", Options);
                var start = _scope.Targets.Count;
                for (var i = 0; i < most; i++) _scope.Targets.Add(new TargetSpec("target " + match.Groups["who"].Value, null) { Players = match.Groups["who"].Value.StartsWith("o", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.Any, IsOptional = true, IsDistinct = true });
                var who = new PlayerSet("those players", c => Enumerable.Range(start, most).SelectMany(i => PlayerSet.Target(i).Find(c)).ToList());
                return ParseParts(who, does) ?? ParsePredicate(who, does);
            }
            if (SpellOrCreature.IsMatch(text))
            {
                _scope.Targets.Add(new TargetSpec("target spell or creature", CardFilter.Creature) { AlsoSpells = new CardFilter("spell") });
                return new ReturnSpellOrPermanent(_scope.Mention(CardSet.Target(_scope.Targets.Count - 1)), ZoneType.Hand);
            }
            match = PlaceOrPlace.Match(text);
            if (match.Success) return ParseEitherPlace(match);
            if (text.Equals("each creature damages itself", StringComparison.OrdinalIgnoreCase))
            {
                return new Act(c =>
                {
                    c.Game.DealDamage(c.State.Battlefield.Where(o => o.IsCreature).Select(o => (o.InstanceId, GameTarget.Card(o.InstanceId), o.Power)).ToList());
                });
            }
            match = BecomesCopy.Match(text);
            return match.Success ? Try(() => ParseBecomesCopy(match)) : null;
        }

        /// <summary>"For each player, destroy up to one target creature that player controls."</summary>
        private Effect ParseTargetOfEach(Match match)
        {
            const int seats = 4;
            var (start, first) = (_scope.Targets.Count, match.Groups["who"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            var isGrave = match.Groups["grave"].Success;
            var what = match.Groups["what"].Value;
            for (var i = first; i < seats; i++)
            {
                var number = i;
                var noun = ParseNoun((match.Groups["other"].Success ? "other " : "") + what);
                if (noun == null || noun.IsSpell || noun.IsCard != isGrave || noun.HasZone || noun.HasOpenLimit) return null;
                var filter = noun.Filter;
                _scope.Targets.Add(new TargetSpec($"{(match.Groups["upto"].Success ? "up to one " + what : Wording.One(what))} of {(i == 0 ? "yours" : "opponent " + i)}", new CardFilter(filter.Text)
                {
                    // Counted by seat, so that it stays the same player when another one leaves.
                    Where = (card, c) => number < c.State.Players.Count && (isGrave ? card.OwnerId : card.ControllerId) == (c.ControllerId + number) % c.State.Players.Count && filter.Matches(card, c)
                }, isGrave ? ZoneType.Graveyard : ZoneType.Battlefield)
                {
                    IsOptional = true, IsNeededIfPossible = !match.Groups["upto"].Success,
                    IsRequired = match.Groups["upto"].Success ? (Func<EffectContext, bool>)null : c => number < c.State.Players.Count && !c.State.GetPlayer((c.ControllerId + number) % c.State.Players.Count).HasLost
                });
            }
            var count = seats - first;
            var all = new CardSet("those permanents", c => Enumerable.Range(start, count).SelectMany(i => CardSet.Target(i).Find(c)).ToList(), c => Enumerable.Range(start, count).SelectMany(i => CardSet.Target(i).Recall(c)).ToList());
            _scope.Mention(all);
            _scope.Those = all;
            var before = match.Groups["before"].Value;
            if (before.Equals("choose ", StringComparison.OrdinalIgnoreCase) && match.Groups["after"].Length == 0) return new Nothing();
            return ParseClause($"{before}those {(isGrave ? "cards" : "permanents")}{match.Groups["after"].Value}");
        }

        /// <summary>"Destroy target permanent and all other permanents with the same name as that permanent."</summary>
        private Effect ParseWithSameName(Match match)
        {
            var from = match.Groups["from"].Value;
            var one = ParseCards(match.Groups["one"].Value + from);
            if (one == null) return null;
            _scope.Mention(one);
            var two = match.Groups["two"].Value;
            var isSameController = AndTokens.IsMatch(two);
            var noun = ParseNoun(AndTokens.Replace(two, " with the same name") + from);
            if (noun == null || noun.IsSpell || noun.HasOpenLimit) return null;
            var zone = noun.IsCard ? ZoneType.Graveyard : ZoneType.Battlefield;
            if (noun.IsCard && !noun.HasZone) return null;
            var filter = noun.Filter;
            IReadOnlyList<CardInstance> Find(EffectContext c) => one.Find(c).SelectMany(o => new[] { o }.Concat(filter.FindIn(zone, c).Where(x => !isSameController || x.ControllerId == o.ControllerId))).Distinct().ToList();
            // Found once, because the first one may be gone when the others are looked for.
            var found = new Act(c =>
            {
                var ids = Find(c).Select(o => o.InstanceId).ToList();
                c.Selected.Clear();
                c.Selected.AddRange(ids);
            });
            _scope.Mention(CardSet.Selected);
            _scope.Those = CardSet.Selected;
            if (isSameController) _scope.ThatPlayer = PlayerSet.ControllerOf(one);
            var then = ParseClause($"{match.Groups["verb"].Value} those {(noun.IsCard ? "cards" : "permanents")}{match.Groups["after"].Value}".TrimStart());
            return then == null ? null : new Sequence(found, then);
        }

        /// <summary>"Each opponent faces a villainous choice — That player sacrifices a creature, or you draw a card." They choose what happens (701.55).</summary>
        private Effect ParseVillainousChoice(Match match)
        {
            var who = ParsePlayers(match.Groups["who"].Value);
            if (who == null) return null;
            var what = match.Groups["what"].Value;
            foreach (Match or in Regex.Matches(what, ", or ", Options))
            {
                var both = Try(() =>
                {
                    Effect Read(string part)
                    {
                        _scope.ThatPlayer = PlayerSet.Deciding;
                        part = Wording.Capitalize(Regex.Replace(part, "^they ", "that player ", Options));
                        // "They exile the top four cards of their library and ~ deals damage equal to the total mana value of those exiled cards": the one after the other.
                        var both = Regex.Match(part, "^(?<one>.+?) and (?<two>~ deals .+)$", Options);
                        if (both.Success) return ParseEffect($"{both.Groups["one"].Value}. {both.Groups["two"].Value.Replace("those exiled cards", "those cards")}.");
                        return ParseSentence(part) ?? ParseEffect(part.TrimEnd('.') + ".") ?? (part.StartsWith("You ") ? ParseSentence(Wording.Capitalize(part.Substring("You ".Length))) : null);
                    }
                    var (left, right) = (what.Substring(0, or.Index), what.Substring(or.Index + or.Length));
                    var one = Read(left);
                    var two = one == null ? null : Read(right);
                    if (two == null) return null;
                    var choice = new ModalChoice(PlayerSet.Deciding, (Wording.Capitalize(left), one), (Wording.Capitalize(right), two)) { AllowsImpossible = true };
                    return new ForEachPlayer(who, new Script(c => SeldomScripts.FaceChoice(c, choice)));
                });
                if (both != null) return both;
            }
            return null;
        }

        /// <summary>"Put that card onto the battlefield or into your hand."</summary>
        private Effect ParseEitherPlace(Match match)
        {
            var (before, one, two, after) = (match.Groups["before"].Value, match.Groups["one"].Value, match.Groups["two"].Value, match.Groups["after"].Value);
            if (!two.StartsWith("into", StringComparison.OrdinalIgnoreCase)) two = "into your " + two;
            var scope = _scope.Copy();
            var first = ParseClause(before + one + after);
            if (first == null || _scope.Targets.Count != scope.Targets.Count) return null;
            _scope = scope;
            var second = ParseClause(before + two + after);
            return second == null ? null : new ModalChoice(PlayerSet.You, (Capitalize(one.Trim()), first), (Capitalize(two.Trim()), second));
        }

        private Effect ParseBecomesCopy(Match match)
        {
            var who = match.Groups["cards"].Value;
            var of = Regex.Replace(match.Groups["of"].Value, "^a second target ", "another target ", Options);
            // "That spell" is what was named before this sentence, and not the target in it.
            var original = Regex.IsMatch(of, "^(?:that |it$)", Options) ? ParseCards(of) : null;
            CardSet cards;
            if (who.StartsWith("each ", StringComparison.OrdinalIgnoreCase)) cards = ParsePermanents(who.Substring("each ".Length)) is CardFilter filter ? CardSet.All(filter) : null;
            else cards = ParseCards(who);
            if (cards != null) original = original ?? ParseCards(of);
            if (cards == null || original == null) return null;
            var except = match.Groups["except"].Value;
            CopyChanges changes = null;
            if (except.Length > 0)
            {
                var keepsThis = ThisAbilityToo.IsMatch(except);
                var rest = ThisAbilityToo.Replace(except, "");
                changes = rest.Length == 0 ? new CopyChanges() : ParseCopyChanges(rest);
                if (changes == null) return null;
                if (keepsThis) _scope.KeepsThisAbility = changes;
            }
            // "Then put a +1/+1 counter on her": on the one that is the copy now.
            _scope.Mention(cards);
            return new BecomeCopy(cards, original, changes, match.Groups["eot"].Success);
        }

        // ---------------------------------------------------------------- Exceptions of copies

        private static readonly Regex OnlyThat = new Regex(@"^it's an? (?<types>[A-Za-z ]+?)(?: with (?<keyword>crew \d+))?$", Options);

        /// <summary>"It's an artifact" without "in addition to its other types": it loses the card types that it copies.</summary>
        private static bool ParseWiderCopyChange(string part, CopyChanges changes)
        {
            if (Regex.IsMatch(part, "^it loses all other card types$", Options)) return changes.ReplacesCardTypes;
            var match = OnlyThat.Match(part);
            if (!match.Success) return false;
            var types = match.Groups["types"].Value.Split(' ').Select(ParseType).ToList();
            if (types.Contains(null) || !types.Any(CardTypes.Contains)) return false;
            if (match.Groups["keyword"].Success)
            {
                var ability = ParseQuoted(Capitalize(match.Groups["keyword"].Value));
                if (ability == null) return false;
                changes.Abilities.Include(ability);
            }
            changes.AddTypes.AddRange(types);
            return changes.ReplacesCardTypes = true;
        }
    }
}

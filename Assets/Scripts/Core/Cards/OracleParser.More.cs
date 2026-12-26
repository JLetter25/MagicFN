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
    // Wordings that only a few cards have. They come after the common ones.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] RarePassages =
        {
            new Rule(@"(?<first>Counter target [^.]+)\. If that spell is countered this way, exile it instead of putting it into its owner's graveyard\.(?<rest>.*)", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is CounterSpell counter)) return null;
                counter.Exiles = true;
                return p.Then(m, counter);
            }),
            new Rule(@"(?<first>(?:Destroy|Exile) [^.]+)\. For each [a-z ]+ (?:destroyed|exiled|put into a graveyard) this way, (?<then>its controller [^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (!p.RemembersSelection(first)) return null;
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Sequence(first, new ForEachSelected(then)));
            }),
            new Rule(@"(?<may>you may )?destroy (?<cards>(?:another )?target [^.]+)\. If (?:a|that) [a-z]+ is destroyed this way, (?<then>[^.]+)\.(?<rest>.*)", (p, m) => p.On(m, c =>
            {
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseSentence(m.Groups["then"].Value);
                if (then == null) return null;
                Effect effect = new Sequence(new DestroyPermanent(c) { SelectsCards = true }, new Conditional(new Condition("it was destroyed", x => x.Selected.Count > 0), then));
                return p.Then(m, m.Groups["may"].Success ? new OptionalMay(PutAsQuestion(PlayerSet.You, "destroy " + m.Groups["cards"].Value), effect) : effect);
            })),
            new Rule(@"(?<first>Destroy [^.]+)\. If that creature dies this way, its controller creates two tokens that are copies of that creature, except their power is half that creature's power and their toughness is half that creature's toughness\. Round up each time\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is DestroyPermanent destroy)) return null;
                destroy.SelectsCards = true;
                // It did not die when it was destroyed and went somewhere else than into the graveyard (700.4).
                return new Sequence(destroy, new SplitInHalf(new CardSet("what died", c => c.MovedCards.Where(moved => moved.To == ZoneType.Graveyard && c.Selected.Contains(moved.Card.CardId)).Select(moved => c.State.GetCard(moved.Card.CardId)).Distinct())));
            }),
            new Rule(@"Sacrifice (?<what>an? [^.]+)\. If you do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                if (filter == null) return null;
                p._scope.Mention(CardSet.Sacrificed);
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Sequence(new Sacrifice(PlayerSet.You, 1, filter), new Conditional(new Condition("you did", c => c.LastAmount > 0), then)));
            }),
            new Rule(@"(?:(?<may>You may )(?<first>[^.]+)|(?<first>[^.]+))\. When you do, (?<then>.+)", (p, m) =>
            {
                var may = m.Groups["may"].Success;
                var question = p.AskWhether(PlayerSet.You, m.Groups["first"].Value);
                var cost = may ? p.ParseCost(m.Groups["first"].Value) : null;
                var first = cost != null ? new Nothing() : p.ParseSentence(m.Groups["first"].Value);
                if (first == null) return null;
                if (cost?.Sacrifice != null && cost.SacrificeCount == 1) p._scope.Mention(CardSet.Sacrificed);
                else if (cost != null) p._scope.Mention(null);
                var whenYouDo = p.ParseWhenYouDo(m.Groups["then"].Value);
                if (whenYouDo == null) return null;
                var both = WhenDone(first, whenYouDo);
                return !may ? both : new OptionalMay(question, both) { Cost = cost };
            }),
            new Rule(@"Repeat the following process (?<n>#) times\. (?<then>.+)", (p, m) =>
            {
                var times = p.ParseNumber(m.Groups["n"].Value);
                var targets = p._scope.Targets.Count;
                var then = times == null ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count != targets ? null : new Repeat(times, then);
            }),
            new Rule(@"(?<who>Each player|Each opponent) sacrifices an? (?<what>[^.]+?) of their choice\. Each (?:player|opponent) who can't discards a card\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null ? null : p.Then(m, new SacrificeOrDiscard(p.ParsePlayers(m.Groups["who"].Value), filter));
            }),
            new Rule(@"Search your library and/or graveyard for (?<what>[^.]+?)(?:, reveal it,)? and put it (?<to>onto the battlefield|into your hand)\. If you search your library this way, shuffle\.(?<rest>.*)", (p, m) =>
                p.ParseSearchBoth(m)),
            new Rule(@"Search your library and/or graveyard for (?<what>[^.]+?), reveal it, and put it (?<to>into your hand)\. If you search your library this way, shuffle\.(?<rest>.*)", (p, m) => p.ParseSearchBoth(m)),
            new Rule(@"Search your library for (?<what>[^.]+?)(?<x>, where X is [^.]+)?\. Put (?:that card|those cards) (?<to>onto the battlefield|into your hand)(?<tapped> tapped)?, then shuffle\.(?<rest>.*)", (p, m) =>
                p.Then(m, p.ParseSentence($"Search your library for {m.Groups["what"].Value}, put that card {m.Groups["to"].Value}{m.Groups["tapped"].Value}, then shuffle{m.Groups["x"].Value}"))),
            new Rule(@"Choose (?<cards>two target [^.]+)\. (?<rest>.+)", (p, m) =>
            {
                if (!m.Groups["rest"].Value.Contains("the chosen ")) return null;
                var cards = p.ParseCards(m.Groups["cards"].Value);
                p._scope.Chosen = cards;
                return cards == null ? null : p.ParseEffect(m.Groups["rest"].Value);
            }),
            new Rule(@"Search your library for a creature card with mana value X or less, where X is (?<x>[^.]+)\. Put that card onto the battlefield, then shuffle\.(?<rest>.*)", (p, m) =>
            {
                if (p._behavior.AdditionalCost?.Sacrifice != null) p._scope.Sacrificed = CardSet.Sacrificed;
                p._scope.X = p.ParseExpression(m.Groups["x"].Value);
                var effect = p._scope.X == null ? null : p.ParseSentence("Search your library for a creature card with mana value X or less, put it onto the battlefield, then shuffle");
                p._scope.X = null;
                return p.Then(m, effect);
            }),
            new Rule(@"You may draw two additional cards\. If you do, choose two cards in your hand drawn this turn\. For each of those cards, pay 4 life or put the card on top of your library\.", (p, m) => new SylvanLibrary()),
            new Rule(@"Look at the top three cards of your library\. Put one of them into your hand, put one of them on the bottom of your library, and exile one of them\. (?<then>You may play the exiled card this turn\.)", (p, m) =>
                new Sequence(new SortThree(), new AllowPlaying(CardSet.Selected, Duration.EndOfTurn))),
            new Rule(@"Roll a d(?<n>\d+)\. (?<then>You create a number of (?<what>[A-Z][a-z]+) tokens equal to the result)\.", (p, m) =>
            {
                p._scope.ThatMuch = Amount.ThatMany;
                var then = p.ParseSentence($"create that many {m.Groups["what"].Value} tokens");
                return then == null ? null : new Sequence(new RollDie(int.Parse(m.Groups["n"].Value)), then);
            }),
            new Rule(@"If ~ was cast from your hand and you've cast another spell named ~ this game, you win the game\. Otherwise, put ~ into its owner's library seventh from the top and you gain (?<n>\d+) life\.", (p, m) => new Conditional(
                new Condition("it is the second one", c => c.Item.IsFromHandOf(c.ControllerId) && c.State.SpellsCast.Count(s => s.PlayerId == c.ControllerId && s.Name == p._name) > 1),
                new EndGame(PlayerSet.You, wins: true),
                new Sequence(new PutIntoLibraryAt(CardSet.Source, 7), new GainLife(PlayerSet.You, int.Parse(m.Groups["n"].Value))))),
            new Rule(@"Move a counter from (?<cards>target .+?) onto (?<to>a second target .+?)\.", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["cards"].Value);
                var to = from == null ? null : p.ParseSecondTarget(m.Groups["to"].Value);
                return to == null ? null : new MoveCounter(from, to);
            }),
            new Rule(@"Mill (?<n>#) cards(?:\. |, then )(?<may>You may )?put (?<what>an? [^.]+?) from among (?:them|those cards|the milled cards|the cards milled this way) into your hand\.(?<rest>.*)", (p, m) => p.TakeFromMilled(m)),
            new Rule(@"Exile the top card of your library face down\. Put (?:that card|it) into your hand at the beginning of (?<when>your next end step|the next end step)\.", (p, m) =>
                new Sequence(new ExileTop(PlayerSet.You, 1) { IsHidden = true }, new SetUpTrigger("Put it into your hand.", ParseLaterStep(m.Groups["when"].Value), new ReturnToHand(CardSet.Selected)))),
            new Rule(@"Shuffle your library, then exile the top card\.(?<rest>.*)", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                return p.Then(m, new Sequence(new ShuffleLibrary(PlayerSet.You), new ExileTop(PlayerSet.You, 1)));
            }),
            new Rule(@"Reveal the top (?<n>five) cards of your library\. An opponent separates those cards into two piles\. Put one pile into your hand and the other into your graveyard\.", (p, m) => new SplitIntoPiles(ParseWord(m.Groups["n"].Value))),
            new Rule(@"Look at the top X cards of your library, where X is (?<x>[^.]+)\. Put up to one of them on top of your library and the rest on the bottom of your library in a random order\. If X is greater than or equal to the number of cards in your library, you win the game\.", (p, m) =>
            {
                var x = p.ParseExpression(m.Groups["x"].Value);
                // Both counts are made after the cards have been put back.
                return x == null ? null : new Sequence(new KeepOneOnTop(x), new Conditional(new Condition("X is the library or more", c => x.Evaluate(c) >= c.Controller.Library.Count), new EndGame(PlayerSet.You, wins: true)));
            }),
            new Rule(@"Put any number of cards from your hand on the bottom of your library, then draw that many cards(?<more> plus one)?\.", (p, m) => new ExchangeHand(m.Groups["more"].Success ? 1 : 0)),
            new Rule(@"Each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts all cards they exiled this way onto the battlefield\.", (p, m) => new SwapWithGraveyard(CardFilter.Creature)),
            new Rule(@"Target (?<what>[a-z ]+?) card in your graveyard gains flashback until end of turn\. The flashback cost is equal to its mana cost\.", (p, m) =>
            {
                var match = Regex.Match(m.Value, "^(?<cards>Target .+? card in your graveyard) gains", Options);
                return p.On(match, c => new AllowPlaying(c, Duration.EndOfTurn) { OnlySpells = true, ExilesAfterwards = true, Name = Keyword.Flashback, IsInsteadOfMana = true });
            }),
            new Rule(@"(?<first>(?:.+?\b)?add\b[^.]*)\. Until end of turn, you don't lose this mana as steps and phases end\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is AddMana mana)) return null;
                mana.IsKept = true;
                return mana;
            })
        };

        /// <summary>"Mill three cards. You may put a land card from among them into your hand."</summary>
        private Effect TakeFromMilled(Match m)
        {
            var count = ParseNumber(m.Groups["n"].Value);
            var noun = ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
            if (noun == null || !noun.IsCard || noun.HasZone || count == null) return null;
            _scope.Mention(CardSet.Selected);
            return Then(m, new Sequence(new Mill(PlayerSet.You, count) { SelectsCards = true },
                new ChooseCards(PlayerSet.You, noun.Filter, ZoneType.Graveyard, 1) { IsFromSelected = true, IsUpTo = m.Groups["may"].Success }, new ReturnToHand(CardSet.Selected)));
        }

        private Effect SearchAndMore(Match m)
        {
            var search = ParseSearch(m);
            var then = search == null ? null : ParseClause(m.Groups["then"].Value);
            return then == null ? null : new Sequence(search, then);
        }

        /// <summary>"Exile target artifact. If this spell was kicked, exile target nonland permanent instead.", where each half has its own target.</summary>
        private bool TryKickedInstead(string line)
        {
            var match = Regex.Match(line, @"^(?<first>[^.]+\.) If ~ was kicked, (?:instead (?<then>[^.]+)|(?<then>[^.]+) instead)\.$", Options);
            var kicker = _behavior.CastingOptions.FirstOrDefault(o => o.Name == Keyword.Kicker);
            if (!match.Success || kicker == null || _spellModes.Count > 0) return false;
            var before = _scope;
            var spells = new[] { match.Groups["first"].Value, match.Groups["then"].Value + "." }.Select(text =>
            {
                _scope = new Scope();
                var modes = ParseModes(Capitalize(text.Substring(0, 1)) + text.Substring(1), out _, out _);
                return modes == null || modes.Count != 1 || (_scope.UsesX && !_hasX) ? null : new SpellAbility(line, modes.ToArray());
            }).ToList();
            _scope = before;
            if (spells.Contains(null)) return false;
            (_behavior.Spell, kicker.Ability) = (spells[0], spells[1]);
            return true;
        }

        private bool TryRareEntersLine(string line)
        {
            var fromGraveyard = Regex.Match(line, @"^You may cast ~ from your graveyard(?: (?:as long as|if) (?<if>[^.]+))?\.$", Options);
            if (fromGraveyard.Success)
            {
                var condition = fromGraveyard.Groups["if"].Success ? ParseCondition(fromGraveyard.Groups["if"].Value) : null;
                if (condition == null && fromGraveyard.Groups["if"].Success) return false;
                _behavior.CastingOptions.Add(new CastingOption("From the graveyard") { IsFromGraveyard = true, StaysAfterwards = true, Condition = condition });
                return true;
            }
            if (Regex.IsMatch(line, @"^If ~ is in your opening hand, you may begin the game with it on the battlefield\.$", Options)) return _behavior.MayBeginInPlay = true;
            if (Regex.IsMatch(line, @"^If ~ would be put into a graveyard from anywhere, (?:reveal ~ and )?shuffle it into its owner's library instead\.$", Options)) return _behavior.ShufflesInsteadOfGraveyard = true;
            var match = Regex.Match(line, @"^As ~ enters, you may have it become a copy of any (?<cards>[^,.]+) until end of turn(?:, except (?<except>[^.]+))?\.$", Options);
            if (match.Success && _behavior.EntersAsCopy == null)
            {
                var filter = ParsePermanents(match.Groups["cards"].Value);
                var changes = match.Groups["except"].Success ? ParseCopyChanges(match.Groups["except"].Value) : null;
                if (filter == null || (match.Groups["except"].Success && changes == null)) return false;
                _behavior.EntersAsCopy = new CopyRule(filter, changes) { IsUntilEndOfTurn = true };
                return true;
            }
            match = Regex.Match(line, @"^~ enters tapped\. As it enters, choose a color other than (?<color>white|blue|black|red|green)\.$", Options);
            if (!match.Success || _behavior.Enters != null || _behavior.ChoosesTypeFrom != null) return false;
            var color = match.Groups["color"].Value;
            _behavior.Enters = new EntersRule { IsTapped = true };
            _behavior.ChoosesTypeFrom = new[] { "White", "Blue", "Black", "Red", "Green" }.Where(c => !c.Equals(color, StringComparison.OrdinalIgnoreCase)).ToArray();
            return _choosesColor = true;
        }

        private Condition ParseRareCondition(string text)
        {
            if ((ParseMoreCondition(text) ?? ParsePlaytestCondition(text)) is Condition more) return more;
            if (Regex.IsMatch(text, "^you cast ~ during your main phase$", Options))
            {
                // Nothing moves on while it is on the stack, so it is still the same phase. A copy was never cast (707.10).
                return new Condition(text, c => c.Item?.IsCastBy(c.ControllerId) == true && c.State.ActivePlayerId == c.ControllerId && c.State.Step.IsMainPhase());
            }
            var total = Regex.Match(text, "^creatures you control have total power (?<n>\\d+) or greater$", Options);
            if (total.Success)
            {
                var needed = int.Parse(total.Groups["n"].Value);
                return new Condition(text, c => c.Controller.Battlefield.Where(o => o.IsCreature).Sum(o => o.Power) >= needed);
            }
            var counted = Regex.Match(text, "^~ has (?<n>[a-z]+) or more (?<type>[a-z]+) counters on it$", Options);
            if (counted.Success)
            {
                var needed = ParseWord(counted.Groups["n"].Value.ToLowerInvariant());
                return needed < 1 ? null : new Condition(text, c => c.Remember(c.Source).Counters.TryGetValue(counted.Groups["type"].Value, out var n) && n >= needed);
            }
            if (Regex.IsMatch(text, "^~ was cast from a graveyard$", Options)) return _isSpell ? new Condition(text, c => c.Item.CastFrom == ZoneType.Graveyard) : null;
            if (Regex.IsMatch(text, "^it (?:isn't|is not|'s not) that player's turn$", Options))
            {
                var player = _scope.ThatPlayer;
                return player == null ? null : new Condition(text, c => player.Find(c).All(p => p.PlayerId != c.State.ActivePlayerId));
            }
            if (Regex.IsMatch(text, "^its power is greater than each other creature's power$", Options))
            {
                var it = _scope.It;
                return it == null ? null : new Condition(text, c => it.Recall(c).FirstOrDefault() is CardInstance one && c.State.Battlefield.Where(o => o != one && o.IsCreature).All(o => o.Power < c.Remember(one).Power));
            }
            if (Regex.IsMatch(text, "^it doesn't have the same name as another creature you control or a creature card in your graveyard$", Options))
            {
                var it = _scope.It;
                return it == null ? null : new Condition(text, c =>
                {
                    if (!(it.Recall(c).FirstOrDefault() is CardInstance one)) return false;
                    // The same card is another object once it has moved, such as into the graveyard.
                    var then = c.Remember(one);
                    bool HasItsName(CardInstance o) => (o != one || then.ZoneChangeCount != one.ZoneChangeCount) && o.HasNameOf(then.Names);
                    return !c.Controller.Battlefield.Any(o => o.IsCreature && HasItsName(o)) && !c.Controller.Graveyard.Any(o => o.Face.HasType("Creature") && HasItsName(o));
                });
            }
            var match = Regex.Match(text, "^you control the (?<what>[a-z]+) with the greatest (?<stat>mana value|power) or tied for the greatest (?:mana value|power)$", Options);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                var isPower = match.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                int Size(CardInstance card) => isPower ? card.Power : card.ManaValue;
                return filter == null ? null : new Condition(text, c =>
                {
                    var all = filter.FindIn(ZoneType.Battlefield, c).ToList();
                    return all.Count > 0 && all.Where(o => Size(o) == all.Max(Size)).Any(o => o.ControllerId == c.ControllerId);
                });
            }
            match = Regex.Match(text, "^(?<who>equipped|enchanted) (?:creature|permanent) is (?:an? )?(?<noun>[a-z ]+)$", Options);
            if (match.Success)
            {
                var noun = ParseNounOrAdjective(match.Groups["noun"].Value);
                return noun == null || noun.HasZone ? null : new Condition(text, c => CardSet.Attached.Find(c).Any(card => noun.Filter.Matches(card, c)));
            }
            // "You control an Urza's Mine and an Urza's Tower"
            match = Regex.Match(text, "^you control (?<first>an? [^,]+?) and (?<second>an? [^,]+)$", Options);
            if (match.Success)
            {
                var (first, second) = (ParseCondition("you control " + match.Groups["first"].Value), ParseCondition("you control " + match.Groups["second"].Value));
                return first == null || second == null ? null : And(first, second);
            }
            match = Regex.Match(text, "^an opponent was dealt (?<n>\\d+) or more damage this turn$", Options);
            if (!match.Success) return null;
            var minimum = int.Parse(match.Groups["n"].Value);
            return new Condition(text, c => c.State.LivingPlayers.Where(p => p != c.Controller).Any(p => c.State.History.Where(e => e.Type == TriggerType.DealsDamage && !e.IsAllDamage && e.PlayerId == p.PlayerId).Sum(e => e.Amount) >= minimum));
        }

        private Effect ParseSearchBoth(Match m)
        {
            var noun = ParseNoun(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
            if (noun == null || !noun.IsCard || noun.HasZone) return null;
            _scope.Mention(CardSet.Selected);
            return Then(m, new SearchLibraryAndGraveyard(noun.Filter, m.Groups["to"].Value.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand));
        }

        /// <summary>Makes an effect remember what it destroyed or exiled, if it can.</summary>
        private bool RemembersSelection(Effect effect)
        {
            switch (effect)
            {
                case DestroyPermanent destroy: return destroy.SelectsCards = true;
                case ExilePermanent exile: return exile.SelectsCards = true;
                default: return false;
            }
        }

        // ---------------------------------------------------------------- Classes

        /// <summary>The level that the abilities being read belong to. They work from that level on.</summary>
        private int _level = 1;

        /// <summary>"{2}{U}: Level 2" on a Class.</summary>
        private bool TryLevelLine(string line, string original)
        {
            var match = Regex.Match(line, $@"^(?<cost>{Mana}): Level (?<n>\d+)$", Options);
            var cost = match.Success ? ParseCost(match.Groups["cost"].Value) : null;
            if (cost == null || int.Parse(match.Groups["n"].Value) != _level + 1) return false;
            var level = ++_level;
            _behavior.Activated.Add(new ActivatedAbility(original, cost, new Mode(original, new SetClassLevel(level)))
            {
                IsSorcerySpeed = true, Condition = new Condition($"it is level {level - 1}", c => c.Source.ClassLevel == level - 1)
            });
            _behavior.ImplementedLines.Add(original);
            return true;
        }

        /// <summary>Makes what a line has added depend on the level of the Class.</summary>
        /// <returns>False when the line did something that cannot depend on it.</returns>
        private bool TryLimitToLevel((int Triggers, int Statics, int Activated) before)
        {
            if (_level == 1) return true;
            var level = _level;
            var isReached = new Condition($"it is level {level}", c => c.Source.ClassLevel >= level);
            var added = _behavior.Triggers.Count - before.Triggers + _behavior.Statics.Count - before.Statics + _behavior.Activated.Count - before.Activated;
            foreach (var one in _behavior.Triggers.Skip(before.Triggers)) one.Condition = And(isReached, one.Condition);
            foreach (var one in _behavior.Statics.Skip(before.Statics)) one.Condition = And(isReached, one.Condition);
            foreach (var one in _behavior.Activated.Skip(before.Activated)) one.Condition = And(isReached, one.Condition);
            return added > 0;
        }

        // ---------------------------------------------------------------- What players do

        private static readonly Rule[] RarePlayerRules =
        {
            new Rule("add (?<mana>MANA) for each (?<each>.+)", (p, m) =>
            {
                var (mana, count) = (ParseMana(m.Groups["mana"].Value), p.IsYou ? p.ParseCount(m.Groups["each"].Value) : null);
                return mana == null || count == null ? null : new AddMana(mana) { Times = count };
            }),
            new Rule("add (?<mana>MANA) or (?<other>MANA) for each (?<each>.+)", (p, m) =>
            {
                var (mana, count) = (ParseMana(m.Groups["mana"].Value + m.Groups["other"].Value), p.IsYou ? p.ParseCount(m.Groups["each"].Value) : null);
                return mana == null || count == null ? null : new AddMana(count) { Colors = mana };
            }),
            new Rule("add an amount of (?<mana>MANA) equal to (?<what>.+)", (p, m) =>
            {
                var mana = ParseMana(m.Groups["mana"].Value);
                return !p.IsYou || mana == null ? null : p.WithExpression(m, n => new AddMana(mana) { Times = n });
            }),
            new Rule("add (?<n>#) mana (?:(?<one>of any one color)|in any combination of (?:colors|(?<mana>MANA)(?: and/or |,? and )(?<other>MANA)))", (p, m) =>
            {
                var colors = m.Groups["mana"].Success ? ParseMana(m.Groups["mana"].Value + m.Groups["other"].Value) : null;
                if (!p.IsYou || (m.Groups["mana"].Success && colors == null)) return null;
                return p.With(m, n =>
                {
                    var mana = new AddMana(n) { IsOneColor = m.Groups["one"].Success };
                    if (colors != null) mana.Colors = colors;
                    return mana;
                });
            }),
            new Rule("discard (?<n>#) cards? at random", (p, m) => p.With(m, n => new DiscardAtRandom(p._who, n))),
            new Rule("draw up to (?<n>#) cards?", (p, m) => p.With(m, n => new DrawUpTo(p._who, n))),
            new Rule("look at (?<who>target player|target opponent|that player)'s hand", (p, m) => 
            {
                if (!p.IsYou || !(p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who)) return null;
                p._scope.It = CardSet.Selected;
                return LookAtCards.Hand(who);
            }),
            new Rule("reveal (?:your|their) hand", (p, m) => new ShowHand(p._who)),
            new Rule("search (?:your|their) library for (?<what>an? (?:basic )?(?:[A-Z][a-z]+, )+or [A-Z][a-z]+ card), put it (?<to>onto the battlefield)(?<tapped> tapped)?, then shuffle", (p, m) => p.ParseSearch(m)),
            new Rule("search (?:your|their) library for (?<what>[^,]+), put it (?<to>onto the battlefield)(?<tapped> tapped)?, then shuffle and (?<then>you gain \\d+ life)", (p, m) => p.SearchAndMore(m)),
            new Rule("search (?:your|their) library for (?<what>an? (?:basic )?(?:[A-Z][a-z]+, )+or [A-Z][a-z]+ card), put it (?<to>onto the battlefield)(?<tapped> tapped)?, then shuffle and (?<then>you gain \\d+ life)", (p, m) => p.SearchAndMore(m)),
            new Rule("search (?:your|their) library for any number of (?<what>[^,]+), put (?:them|those cards) (?<to>onto the battlefield|into your hand)(?<tapped> tapped)?, then shuffle", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                p._scope.Mention(CardSet.Selected);
                return new SearchLibrary(noun.Filter, Enumerable.Repeat(m.Groups["to"].Value.StartsWith("onto", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand, 100).ToArray()) { Who = p._who, IsTapped = m.Groups["tapped"].Success };
            }),
            new Rule("search (?:your|their) library for up to two basic land cards that share a land type, put them onto the battlefield(?<tapped> tapped)?, then shuffle", (p, m) =>
                new SearchLibrary(new CardFilter("basic land card", "Land") { AllOf = new[] { "Basic" } }, ZoneType.Battlefield, ZoneType.Battlefield) { Who = p._who, IsTapped = m.Groups["tapped"].Success, MustShareLandType = true }),
            new Rule("lose (?<n>#) life unless that player sacrifices (?<what>an? .+?) of their choice or discards a card", (p, m) =>
            {
                var filter = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                if (filter == null) return null;
                // "For each blight counter on it, ...": they choose that often, and not once about all of it.
                var times = p._scope.Factor ?? 1;
                (p._scope.Factor, p._scope.UsesFactor) = (null, true);
                return p.With(m, n => new EachUnless(p._who, new[] { ("Sacrifice " + m.Groups["what"].Value, new Cost { Sacrifice = filter }), ("Discard a card", new Cost { DiscardCount = 1 }) }, new LoseLife(PlayerSet.Deciding, n)) { Times = times });
            }),
            new Rule("shuffle (?:your|their) (?<which>hand and graveyard|graveyard|hand) into (?:your|their) library", (p, m) =>
            {
                var (who, which) = (p._who, m.Groups["which"].Value.ToLowerInvariant());
                return new ShuffleIntoLibrary(new CardSet("the " + which, c => who.Find(c).SelectMany(o =>
                    (which.Contains("hand") ? o.Hand : Enumerable.Empty<CardInstance>()).Concat(which.Contains("graveyard") ? o.Graveyard : Enumerable.Empty<CardInstance>())))) { AlsoShuffles = who };
            }),
            new Rule("mill cards equal to (?<what>.+)", (p, m) => p.WithExpression(m, n => new Mill(p._who, n))),
            new Rule("search (?:your|their) library for (?<what>[^,]+), put (?:that card|it) into (?:your|their) hand, discard a card at random, then shuffle", (p, m) =>
            {
                var search = p.ParseSearch(Regex.Match(m.Groups["what"].Value + "|into your hand", @"^(?<what>[^|]+)\|(?<to>.+)$"));
                return search == null ? null : new Sequence(search, new DiscardAtRandom(p._who, 1));
            }),
            new Rule("gain control of (?<cards>~|it|that [a-z]+)", (p, m) => p.IsYou ? null : p.On(m, c => new GiveControl(c, p._who))),
            new Rule("sacrifice all (?<what>.+?)(?: they control)?(?<colored> that are one or more colors)?", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                if (m.Groups["colored"].Success && filter.Where == null) filter.Where = (card, _) => card.Effective.Colors.Any(c => c != ManaType.C);
                else if (m.Groups["colored"].Success) return null;
                var who = p._who;
                return new Sacrifice(who, int.MaxValue, filter);
            })
        };

        // ---------------------------------------------------------------- What happens to cards

        private static readonly Rule[] RareCardRules =
        {
            // "Them" is the player in the event that set off the ability.
            new Rule("(?:~|it) deals (?<n>#) damage to them", (p, m) => p._scope.ThatPlayer?.Text != PlayerSet.TriggerPlayer.Text || p._scope.ThatPlayer == null || p._scope.Those != null ? null
                : p.With(m, n => new DealDamage(n, null, p._scope.ThatPlayer))),
            new Rule("return ~ from your graveyard to (?<to>the battlefield|your hand)(?<tapped> tapped)?", (p, m) =>
            {
                p._scope.Mention(CardSet.Selected);
                // An Aura that somebody else controlled goes to its owner's graveyard, and "your" is about who controlled it.
                var inYours = new CardSet(CardSet.Source.Text, c => CardSet.Source.Find(c).Where(o => o.Zone == ZoneType.Graveyard && o.OwnerId == c.ControllerId));
                return new MoveToZone(inYours, m.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success, SelectsCards = true };
            }),
            new Rule("put ~ from your hand onto the battlefield(?<tapped> tapped)?", (p, m) => new MoveToZone(CardSet.Source, ZoneType.Battlefield) { IsTapped = m.Groups["tapped"].Success }),
            new Rule("remove (?<cards>target attacking .+?) from combat(?<untap> and untap it)?", (p, m) => p.On(m, c =>
                m.Groups["untap"].Success ? new Sequence(new RemoveFromCombat(c), new UntapPermanent(c)) : (Effect)new RemoveFromCombat(c))),
            new Rule("(?<cards>.+?) phases? out", (p, m) => p.On(m, c => new PhaseOut(c), allowGroups: true)),
            new Rule("each (?<cards>creature) deals (?<n>#) damage to its controller", (p, m) => p.With(m, n => new HurtControllers(CardSet.All(CardFilter.Creature), n))),
            new Rule("(?<cards>target .+?|~) deals damage equal to its power to each other creature(?<players> and each opponent| and each player)?", (p, m) => p.On(m, c => new DealDamage(Amount.PowerOf(c),
                CardSet.All(new CardFilter("other creatures", "Creature") { Where = (card, x) => !c.Recall(x).Contains(card) }),
                !m.Groups["players"].Success ? null : m.Groups["players"].Value.EndsWith("opponent", StringComparison.OrdinalIgnoreCase) ? PlayerSet.Opponents : PlayerSet.Everyone) { From = c })),
            new Rule("an opponent gains control of (?<cards>~|it|that [a-z]+|target .+)", (p, m) => p.On(m, c => new GiveControl(c, PlayerSet.Opponents))),
            new Rule("double (?:(?<what>the power and toughness|the power|the toughness) of (?<cards>.+?)|(?<cards>~|target .+?|equipped creature|that creature)'s (?<what>power and toughness|power|toughness)) until end of turn", (p, m) =>
                p.On(Regex.Match(Regex.Replace(m.Groups["cards"].Value, "^each ", "all ", Options), "^(?<cards>.+)$"), c => new DoubleStats(c, m.Groups["what"].Value.Contains("power"), m.Groups["what"].Value.Contains("toughness")))),
            new Rule(@"double the number of (?:(?<type>[+-]1/[+-]1|[a-z]+) counters|(?<all>each kind of counter)) on (?<cards>.+)", (p, m) =>
                p.On(m, c => new DoubleCounters(c, m.Groups["all"].Success ? null : m.Groups["type"].Value))),
            new Rule(@"distribute (?<n>two|three|four|five) (?<type>[+-]1/[+-]1) counters among (?<cards>one or two target .+|one, two, or three target .+|up to (?:two|three) target .+|any number of target .+)", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                return p.On(m, c =>
                {
                    var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                    // Nobody can target more creatures than there are counters.
                    if (p._scope.Targets.Count(t => t.IsDistinct) > count) return null;
                    p.ShareAmongTargets(first, new Division(count, m.Groups["type"].Value + " counters"));
                    return new DistributeCounters(c, m.Groups["type"].Value, count);
                });
            }),
            new Rule(@"put (?<n>#) (?<type>[+-]1/[+-]1|first strike|double strike|[a-z]+) counters? on each of (?<cards>.+)", (p, m) => p.On(m, c => p.With(m, n => new AddCounters(c, m.Groups["type"].Value, n)))),
            new Rule("for each opponent, create (?:a|one) (?<what>.+? creature token(?: with [^\"]+?)?) that's tapped and attacking that player(?<walkers> or a planeswalker they control)?", (p, m) =>
                p.ParseTokenDefinition(m.Groups["what"].Value) is Func<EffectContext, CardDefinition> token ? new CreateAttackerForEachOpponent(token(null)) { OrTheirPlaneswalker = m.Groups["walkers"].Success } : null),
            new Rule("for each (?<what>[^,]+? you control(?: that entered this turn)?), create a (?<tapped>tapped and attacking )?token that's a copy of (?:that [a-z]+|it)", (p, m) =>
            {
                if (!(p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter)) return null;
                var before = p._scope.That;
                p._scope.That = CardSet.All(filter);
                var made = p.ParseClause($"create a {m.Groups["tapped"].Value}token that's a copy of that creature");
                if (made == null) p._scope.That = before;
                p._scope.Those = CardSet.Selected;
                return made;
            }),
            // One copy of each, and not that many copies of all of them.
            new Rule("for each (?:creature|permanent|artifact|enchantment|land|planeswalker) destroyed this way, create a token that's a copy of (?:that [a-z]+|it)", (p, m) =>
            {
                if (p._scope.Destroyed == null) return null;
                p._scope.Destroyed.SelectsCards = true;
                p._scope.It = p._scope.That = p._scope.Those = CardSet.Selected;
                return new CreateTokenCopy(CardSet.Selected, 1);
            }),
            new Rule("(?<cards>~|it|target .+?) becomes? a copy of (?<of>.+?)(?:, except (?<except>.+?))?(?<eot> until end of turn)?", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                var original = cards == null ? null : p.ParseCards(m.Groups["of"].Value);
                if (original == null) return null;
                var keepsThis = Regex.Match(m.Groups["except"].Value, "^it has this ability(?: and \"(?<quoted>[^\"]+)\")?$", Options);
                var more = keepsThis.Groups["quoted"].Success ? ParseQuoted(keepsThis.Groups["quoted"].Value) : null;
                if (keepsThis.Groups["quoted"].Success && more == null) return null;
                var changes = keepsThis.Success ? p._scope.KeepsThisAbility = new CopyChanges() : m.Groups["except"].Success ? ParseCopyChanges(m.Groups["except"].Value) : null;
                if (more != null) changes.Abilities.Include(more);
                return m.Groups["except"].Success && changes == null ? null : new BecomeCopy(cards, original, changes, m.Groups["eot"].Success);
            }),
            new Rule("(?<cards>.+?) gains? (?<kind>protection|hexproof) from the color of your choice until end of turn", (p, m) => p.On(m, c =>
                new ProtectFromChosenColor(c, m.Groups["kind"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? Keyword.ProtectionFrom : Keyword.HexproofFrom), allowGroups: true)),
            new Rule("(?<cards>.+?) becomes? an? (?<types>[A-Za-z ]+?) in addition to its other types(?<eot> until end of turn)?", (p, m) =>
            {
                var types = m.Groups["types"].Value.Split(' ').Select(ParseType).ToArray();
                if (types.Contains(null) || types.Contains("Creature")) return null;
                return p.On(m, c => new ChangeUntilEot(c, _ => new Modification { AddTypes = types }) { Duration = m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent });
            }),
            new Rule(@"(?<cards>.+?) becomes? an? (?<p>\d+|X)/(?<t>\d+|X) (?<words>[A-Za-z ,\-]*?)creatures?(?: with (?<keywords>[a-z, ]+?))?(?<still>(?:\.|,)? (?:that's|that are|it's|they're) still (?:an? )?[a-z]+)?(?<eot> until end of turn)(?<still>\. (?:it's|they're) still (?:an? )?[a-z]+)?", (p, m) => p.ParseAnimation(m)),
            new Rule("it's an (?<type>artifact|enchantment)", (p, m) =>
            {
                var types = new[] { Capitalize(m.Groups["type"].Value) };
                return p._scope.It == null ? null : new ChangeUntilEot(p._scope.It, _ => new Modification { ReplacesTypes = true, AddTypes = types }) { Duration = Duration.Permanent };
            }),
            new Rule("(?<cards>.+?) loses? (?<keywords>[a-z, ]+?)(?: and can't have [a-z, ]+?)? until end of turn", (p, m) =>
            {
                var keywords = Regex.IsMatch(m.Groups["keywords"].Value, "abilities|types", Options) ? null : ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { RemoveKeywords = keywords, RemovesForGood = m.Value.Contains("can't have") }), allowGroups: true);
            }),
            new Rule("(?<cards>.+?) (?:loses?) all abilities until end of turn", (p, m) => p.On(m, c => new ChangeUntilEot(c, _ => new Modification { RemovesAbilities = true }), allowGroups: true)),
            new Rule("(?<cards>[a-z ]+ your opponents control) attack this turn if able", (p, m) => p.ParsePermanents(m.Groups["cards"].Value) is CardFilter filter
                ? new ChangeEvenLater(filter, _ => new Modification { Keywords = new[] { Keyword.MustAttack } }, Duration.EndOfTurn) : null),
            new Rule("(?<cards>target .+?|that creature|it|that token|those tokens|those creatures|they) attacks? (?:this turn|this combat) if able", (p, m) =>
                p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = new[] { Keyword.MustAttack } }) { IsOnlyThisCombat = m.Value.Contains("this combat") }, allowGroups: true)),
            new Rule("(?<cards>.+? your opponents control) attack each combat if able and attack a player other than you if able until your next turn", (p, m) => p.ParsePermanents(m.Groups["cards"].Value) is CardFilter filter
                ? new ChangeEvenLater(filter, c => new Modification { Keywords = new[] { Keyword.MustAttack, Keyword.AttacksOthersThan + c.ControllerId } }, Duration.UntilYourNextTurn) : null),
            new Rule("(?<cards>.+?) gains? (?<keywords>[a-z, ]+?),? and \"(?<quoted>[^\"]+)\" until end of turn", (p, m) =>
            {
                var (keywords, abilities) = (ParseKeywords(m.Groups["keywords"].Value), ParseQuoted(m.Groups["quoted"].Value));
                return keywords == null || abilities == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = keywords, Abilities = abilities }), allowGroups: true);
            }),
            new Rule("destroy (?<first>target [a-z]+)(?<more>(?:, target [a-z]+)+), and (?<last>target [a-z]+)", (p, m) =>
            {
                var sets = new[] { m.Groups["first"].Value }.Concat(m.Groups["more"].Value.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries)).Concat(new[] { m.Groups["last"].Value }).Select(p.ParseCards).ToList();
                return sets.Contains(null) ? null : new DestroyPermanent(new CardSet("the targets", c => sets.SelectMany(s => s.Find(c)).Distinct()));
            }),
            new Rule("attach that Equipment to (?<cards>target .+)", (p, m) =>
            {
                var what = p._scope.It;
                return what == null ? null : p.On(m, c => new AttachTo(what, c));
            }),
            new Rule("transform ~", (p, m) => new Transform(p._scope.This)),
            new Rule("return it to the battlefield tapped and transformed under its owner's control", (p, m) => p._scope.It == null ? null : new ExileAndReturnTransformed(p._scope.It) { IsTapped = true, FromGraveyard = true }),
            new Rule("(?<cards>it|that token|that creature|those tokens|those creatures|they) gains? (?<keywords>[a-z, ]+) until end of turn", (p, m) => ParseKeywords(m.Groups["keywords"].Value) is string[] gained ? p.On(m, c => new GrantKeywordUntilEot(c, gained)) : null),
            new Rule("change a target of (?<what>target .+?) to ~", (p, m) =>
            {
                var target = p.AddStackTarget(m.Groups["what"].Value);
                return target < 0 ? null : new Retarget(target) { To = p._scope.This };
            }),
            // With two commanders there, you choose one.
            new Rule("put your commander into your hand from the command zone", (p, m) => new Sequence(
                new ChooseCards(PlayerSet.You, new CardFilter("commander you own") { Where = (card, _) => card.IsCommander }, ZoneType.Command, 1) { IsFromOwn = true, Sentence = m.Value }, new MoveToZone(CardSet.Selected, ZoneType.Hand))),
            new Rule("copy (?:~|this spell)(?<times> twice)?(?:(?:\\.| and) (?:you )?may choose (?:a )?new targets? for the cop(?:y|ies))?", (p, m) =>
                // In "When you cast this spell, ... you may copy it" the spell is what was cast, and not the ability that is resolving.
                !p._isSpell ? null : new CopyOnStack(StackTargets.ThisSpell, m.Groups["times"].Success ? 2 : 1) { MayChooseTargets = m.Value.Contains("choose") })
        };

        /// <summary>"Becomes a 4/4 blue Elemental creature with flying until end of turn. It's still a land."</summary>
        private Effect ParseAnimation(Match m)
        {
            var (colors, types) = (new List<ManaType>(), new List<string> { "Creature" });
            foreach (var word in m.Groups["words"].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != "and"))
            {
                if (ParseColor(word) is ManaType color) colors.Add(color);
                else if (word.Equals("colorless", StringComparison.OrdinalIgnoreCase)) continue;
                else if (ParseType(word) is string type) types.Add(type);
                else return null;
            }
            var isEveryType = TakeAllCreatureTypes(m.Groups["keywords"].Value, out var with);
            var keywords = with.Length > 0 ? ParseKeywords(with) : new string[0];
            var (power, toughness) = (ParseNumber(m.Groups["p"].Value), ParseNumber(m.Groups["t"].Value));
            if (keywords == null || power == null || toughness == null) return null;
            // Without "it's still a land", or being an artifact creature, it stops being what it was (205.1a), as planeswalkers do for Sarkhan the Masterless.
            var isReplaced = !_saysStill && !types.Contains("Artifact");
            return On(m, c => new ChangeUntilEot(c, x => new Modification
            {
                ReplacesTypes = isReplaced, AddTypes = types, SetColors = colors.Count > 0 ? colors : null, Keywords = keywords, SetPower = power.Evaluate(x), SetToughness = toughness.Evaluate(x),
                AddsEveryCreatureType = isEveryType
            }), allowGroups: true);
        }

        /// <summary>"With vigilance and all creature types": the types are no ability, and it does not have changeling.</summary>
        private static bool TakeAllCreatureTypes(string words, out string rest)
        {
            rest = Regex.Replace(words, "(?:^|,? and )all creature types$", "", Options);
            return rest.Length < words.Length;
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex TappedForMana = new Regex(@"^(?:(?<who>you tap|a player taps) (?<cards>.+?)|(?<cards>.+?) is tapped) for mana$", Options);
        private static readonly Regex PlaysLand = new Regex("^(?<who>you|an opponent|a player) plays? a land$", Options);
        private static readonly Regex Searches = new Regex("^(?<who>you|an opponent|a player) search(?:es)? (?:your|their) library$", Options);
        private static readonly Regex ToGraveyard = new Regex("^(?<group>one or more|an?) (?<cards>(?:[a-z]+ )?cards?) (?:is|are) put into (?<who>your|an opponent's|a) graveyard from anywhere(?<except> other than the battlefield)?$", Options);
        private static readonly Regex FromGraveyard = new Regex("^(?<group>one or more|an?) (?<cards>(?:[a-z]+ )?cards?) leaves? (?<who>your|an opponent's|a) graveyard$", Options);

        private List<TriggerCondition> ParseRareEvent(string text)
        {
            if (ParseMoreEvent(text) is List<TriggerCondition> more) return more;
            // "Another creature dies, or a creature card is put into a graveyard from anywhere other than the battlefield, or ..."
            var parts = Regex.Split(text, ", or ", Options);
            if (parts.Length > 1)
            {
                var all = new List<TriggerCondition>();
                foreach (var part in parts)
                {
                    var found = Regex.IsMatch(part, ", ") ? null : ParseEvent(part);
                    if (found == null) return null;
                    all.AddRange(found);
                }
                // "It" and "that player" would mean something else after each of them.
                _scope = new Scope();
                return all;
            }

            var reached = Regex.Match(text, @"^~ becomes level (?<n>\d+)$", Options);
            if (reached.Success) return One(new TriggerCondition(TriggerType.ReachesLevel, TriggerSubject.Source) { Chapter = int.Parse(reached.Groups["n"].Value) });
            if (Regex.IsMatch(text, "^you create or sacrifice a token$", Options))
            {
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.TokenCreated) { Player = Side.You },
                    new TriggerCondition(TriggerType.Sacrificed, TriggerSubject.Matching, new CardFilter("tokens") { Where = (card, _) => card.IsToken }) { Player = Side.You }
                };
            }
            if (text.EndsWith(" enters untapped", StringComparison.OrdinalIgnoreCase) && ParseEvent(text.Substring(0, text.Length - " untapped".Length)) is List<TriggerCondition> untapped)
            {
                foreach (var one in untapped) one.OnlyUntapped = true;
                return untapped;
            }
            if (text.EndsWith(" attacks for the first time each turn", StringComparison.OrdinalIgnoreCase) && ParseEvent(text.Substring(0, text.Length - " for the first time each turn".Length)) is List<TriggerCondition> firsts)
            {
                foreach (var one in firsts) one.IsFirstThisTurn = true;
                return firsts;
            }
            var nth = Regex.Match(text, @"^the (?<n>first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|twelfth) (?<type>[a-z]+) counter is put on ~$", Options);
            if (nth.Success)
            {
                _scope.Mention(CardSet.Source);
                return One(new TriggerCondition(TriggerType.CounterPlaced, TriggerSubject.Source)
                {
                    CounterType = nth.Groups["type"].Value,
                    CounterNumber = Array.IndexOf(new[] { "", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth" }, nth.Groups["n"].Value.ToLowerInvariant())
                });
            }
            var match = TappedForMana.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["cards"].Value);
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                return One(new TriggerCondition(TriggerType.TapsForMana, subject, cards) { Player = ParseSide(match.Groups["who"].Value) });
            }
            match = PlaysLand.Match(text);
            var searches = match.Success ? null : Searches.Match(text);
            if (match.Success || searches.Success)
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                if (match.Success) _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(match.Success ? TriggerType.PlaysLand : TriggerType.SearchesLibrary) { Player = ParseSide((match.Success ? match : searches).Groups["who"].Value) });
            }
            var into = ToGraveyard.Match(text);
            match = into.Success ? into : FromGraveyard.Match(text);
            if (!match.Success) return null;
            var noun = ParseNoun(Regex.Replace(match.Groups["cards"].Value, "s$", "", Options));
            if (noun == null || !noun.IsCard || noun.HasZone) return null;
            var isGroup = match.Groups["group"].Value.StartsWith("one", StringComparison.OrdinalIgnoreCase);
            _scope.Mention(isGroup ? null : CardSet.TriggerCard);
            _scope.ThatPlayer = PlayerSet.TriggerPlayer;
            if (isGroup && _isSeldom && !into.Success) _scope.TriggeredTogether = new CardSet("those cards", c => FindTogether(c, TriggerType.LeavesGraveyard, noun.Filter).Select(e => e.Card).Distinct());
            return One(new TriggerCondition(into.Success ? TriggerType.PutIntoGraveyard : TriggerType.LeavesGraveyard, TriggerSubject.Matching, noun.Filter)
            {
                Player = match.Groups["who"].Value.ToLowerInvariant() == "your" ? Side.You : match.Groups["who"].Value.Length > 1 ? Side.Opponent : Side.Any,
                IsOncePerMoment = isGroup, ExceptFromBattlefield = match.Groups["except"].Success
            });
        }

        // ---------------------------------------------------------------- Rules that permanents change

        private static readonly StaticRule[] RareStaticRules =
        {
            // Mana.
            new StaticRule(@"Whenever enchanted (?:land|permanent|Forest|Island|Swamp|Mountain|Plains) is tapped for mana, its controller adds an additional (?:(?<mana>MANA)|(?<any>one mana of any color)|(?<chosen>one mana of the chosen color))", (p, m) =>
            {
                if (m.Groups["chosen"].Success && !p._choosesColor) return null;
                return Only(m, p.CreateExtraMana(m, new CardFilter("the enchanted permanent") { Where = (card, context) => card.InstanceId == context.Source.AttachedToId }, Side.Any));
            }),
            new StaticRule(@"Whenever (?<who>you tap|a player taps) (?<what>an? [a-z ]+?) for (?:mana|(?<only>\{C\}))(?: while (?<if>you're the monarch))?, (?:that player adds?|add) (?:(?:an additional )?(?<mana>MANA)|an additional (?<any>one mana of any color)|(?<same>one mana of any type that (?:land|permanent|creature|artifact) produced)|one mana of any type (?<same>that [a-z]+ produced))", (p, m) =>
            {
                var cards = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var condition = m.Groups["if"].Success ? p.ParseCondition(m.Groups["if"].Value) : null;
                if (cards == null || m.Groups["if"].Success != (condition != null)) return null;
                var rule = p.CreateExtraMana(m, cards, ParseSide(m.Groups["who"].Value));
                if (m.Groups["only"].Success) rule.OnlyFor = ManaType.C;
                return new[] { new StaticAbility(m.Value) { Rule = rule, Condition = condition } };
            }),
            new StaticRule(@"If you tap a permanent for mana, it produces (?<n>twice|three times) as much of that mana instead", (p, m) => Only(m,
                new RuleChange(RuleType.ExtraMana) { Player = Side.You, Cards = new CardFilter("permanents"), Times = m.Groups["n"].Value.StartsWith("tw", StringComparison.OrdinalIgnoreCase) ? 2 : 3 })),

            new StaticRule(@"Whenever a land's ability causes you to add one or more mana of the chosen color, add an additional one mana of that color", (p, m) => !p._choosesColor ? null : Only(m,
                new RuleChange(RuleType.ExtraMana) { Player = Side.You, Cards = new CardFilter("lands", "Land"), AddsChosenColor = true, OnlyForChosenColor = true, CountsUntapped = true })),

            // Playing cards from other places.
            new StaticRule(@"Each (?<what>[a-z ]+?) card in your graveyard has escape\. The escape cost is equal to the card's mana cost plus exile (?<n>three) other cards from your graveyard", (p, m) =>
                Only(m, p.CreateGraveyardRule(m, new Cost { GraveyardExileCount = 3, GraveyardExile = new CardFilter("other cards from your graveyard") }, "Escape"))),
            new StaticRule(@"(?:Each )?(?<what>[a-z ]+?) cards? in your graveyard (?:has|have) retrace", (p, m) =>
                Only(m, p.CreateGraveyardRule(m, new Cost { DiscardCount = 1, Discard = new CardFilter("land card", "Land") }, null))),
            new StaticRule(@"Each (?<what>[a-z ]+?) card in your graveyard (?:has|gains) flashback\. The flashback cost is equal to its mana cost", (p, m) => Only(m, p.CreateGraveyardRule(m, null, Keyword.Flashback))),
            new StaticRule(@"You may cast (?<what>spells|[a-z ,]+? spells) from your hand without paying their mana costs", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Hand, ForSpells = true, IsFree = true, Cards = spells.Value.Filter });
            }),

            new StaticRule(@"You gain (?<keyword>protection from everything)", (p, m) => Only(m, new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = Keyword.ProtectionFrom + "everything" })),

            new StaticRule(@"Each creature gets \+1/\+1 for each other creature on the battlefield that shares at least one creature type with it", (p, m) =>
            {
                var others = new Amount("the other creatures that share a type with it", c => c.Affected == null ? 0
                    : c.State.Battlefield.Count(o => o != c.Affected && o.IsCreature && Subtypes.ShareCreatureType(o.Effective, c.Affected.Effective)));
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = CardFilter.Creature, Change = new Modification { Power = others, Toughness = others } } };
            }),
            new StaticRule(@"Permanents entering don't cause abilities of permanents your opponents control to trigger", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.DoesNotTrigger) { Cards = new CardFilter("permanents your opponents control") { Side = Side.Opponent }, Cause = TriggerType.EntersBattlefield, CausedBy = new CardFilter("permanents") } }
            }),

            // Replacements.
            new StaticRule(@"If a triggered ability of (?<what>an? .+? or another .+? you control) triggers, that ability triggers an additional time", (p, m) =>
            {
                var filters = Regex.Split(m.Groups["what"].Value, " or (?=another )", Options).Select(w => p.ParsePermanents(Regex.Replace(w, "^an? ", "", Options) + (w.EndsWith("control", StringComparison.OrdinalIgnoreCase) ? "" : " you control"))).ToList();
                return filters.Contains(null) ? null : new[]
                {
                    new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = new CardFilter(m.Groups["what"].Value) { Where = (card, context) => filters.Any(f => f.Matches(card, context)) } } }
                };
            }),
            new StaticRule(@"The ""legend rule"" doesn't apply to permanents you control", (p, m) => Only(m, new RuleChange(RuleType.IgnoresLegendRule) { Player = Side.You })),
            new StaticRule(@"If you would draw a card except the first one you draw in each of your draw steps, draw two cards instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.DrawsOtherwise) { Player = Side.You, Instead = new DrawCards(PlayerSet.You, 2), ExceptFirstInDrawStep = true } }
            }),
            new StaticRule(@"If (?:an effect would put one or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead|you would put one or more counters on a permanent(?: or player)?, put twice that many of each of those kinds of counters on that permanent(?: or player)? instead)", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Cards = new CardFilter("permanents you control") { Side = Side.You }, Times = 2, OnlyByEffects = m.Value.StartsWith("If an effect", StringComparison.OrdinalIgnoreCase) } }
            }.Where(_ => !m.Value.Contains("player"))),
            new StaticRule(@"If you would create (?:a|one or more) (?<names>Clue, Food, or Treasure) tokens?, instead create one of each", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, OneOfEach = new[] { "Clue", "Food", "Treasure" } } }
            }),
            new StaticRule(@"If you would create one or more (?<name>[A-Z][a-z]+) tokens, instead create those tokens plus an additional (?<same>[A-Z][a-z]+) token", (p, m) =>
                m.Groups["name"].Value != m.Groups["same"].Value ? null : new[] { new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, Plus = 1, OnlyTokenName = m.Groups["name"].Value } } }),
            new StaticRule(@"If one or more creature tokens would be created under your control, (?<n>twice|three times) that many of those tokens are created instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, Times = m.Groups["n"].Value.StartsWith("tw", StringComparison.OrdinalIgnoreCase) ? 2 : 3, OnlyCreatureTokens = true } }
            }),
            new StaticRule(@"If one or more tokens would be created under your control, those tokens plus (?:(?<one>an additional)|(?<each>that many)) (?<what>.+? tokens?) are created instead", (p, m) =>
            {
                var token = p.ParseTokenDefinition(m.Groups["what"].Value);
                return token == null ? null : new[]
                {
                    new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.CreateTokens) { Player = Side.You, ExtraToken = token(null), IsExtraForEach = m.Groups["each"].Success } }
                };
            }),
            new StaticRule(@"If an opponent would lose life during your turn, they lose twice that much life instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.LoseLife) { Player = Side.Opponent, Times = 2 }, Condition = Condition.YourTurn }
            }),
            new StaticRule(@"If (?:(?<cast>(?:you )?casting or copying an instant or sorcery spell|you casting or copying a spell)|an? (?<what>.+?) (?<event>entering|dying|attacking)) causes a triggered ability of (?:a permanent you control|(?<own>~ or an emblem you own)) to trigger, that ability triggers an additional time", (p, m) =>
            {
                TriggerType cause;
                CardFilter by;
                if (m.Groups["cast"].Success)
                {
                    (cause, by) = (TriggerType.CastSpell, m.Groups["cast"].Value.Contains("instant") ? new CardFilter("instants and sorceries", "Instant", "Sorcery") : new CardFilter("spells"));
                }
                else
                {
                    by = p.ParsePermanents(m.Groups["what"].Value);
                    cause = m.Groups["event"].Value == "entering" ? TriggerType.EntersBattlefield : m.Groups["event"].Value == "dying" ? TriggerType.Dies : TriggerType.Attacks;
                }
                return by == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        Replacement = new ReplacementEffect(ReplacementType.TriggersAgain)
                        {
                            Cards = !m.Groups["own"].Success ? new CardFilter("permanents you control") { Side = Side.You } : new CardFilter("~ and your emblems") { Where = (card, c) => card == c.Source || (card.IsEmblem && card.OwnerId == c.ControllerId) },
                            Cause = cause, CausedBy = by, IncludesEmblems = m.Groups["own"].Success
                        }
                    }
                };
            })
        };

        private RuleChange CreateExtraMana(Match m, CardFilter cards, Side who) => new RuleChange(RuleType.ExtraMana)
        {
            Player = who, Cards = cards, AddsMana = m.Groups["mana"].Success ? ParseMana(m.Groups["mana"].Value) : null,
            AddsAnyColor = m.Groups["any"].Success, AddsChosenColor = m.Groups["chosen"].Success, AddsSameMana = m.Groups["same"].Success
        };

        /// <param name="instead">Flashback or escape, which take the place of the mana cost, or null for retrace, which is only an additional cost.</param>
        private RuleChange CreateGraveyardRule(Match m, Cost extra, string instead)
        {
            var noun = ParseNoun(m.Groups["what"].Value + " card");
            if (noun == null || !noun.IsCard || noun.HasZone) return null;
            return new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = noun.Filter, Extra = extra, ExilesAfterwards = instead == Keyword.Flashback, WayToCast = instead, IsInsteadOfMana = instead != null };
        }
    }
}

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
    // Soulbond, strive, players and numbers that are chosen as something enters, "when you next cast ...", and more sentences.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex Strive = new Regex(@"^~ costs (?<cost>(?:\{[^}]+\})+) more to cast for each target beyond the first\.$", Options);
        private static readonly Regex PairedLine = new Regex(@"^As long as ~ is paired with another creature, (?:each of those creatures|both creatures|those creatures) (?<does>.+)\.?$", Options);
        private static readonly Regex OnlyUnless = new Regex(@"^You can't cast ~ unless (?<if>[^.]+)\.$", Options);
        private static readonly Regex ChoosesPlayer = new Regex(@"^As ~ enters, choose (?<who>a player|an opponent)\.$", Options);
        private static readonly Regex ChoosesNumber = new Regex(@"^As ~ enters, choose a number(?: between (?<from>\d+) and (?<to>\d+))?\.$", Options);
        private static readonly Regex KeywordCounts = new Regex(@"^~ has annihilator X, where X is (?<what>[^.]+)\.$", Options);
        private static readonly Regex SorceryModes = new Regex(@"^(?<start>[^\n]+: Choose [a-z ]+?)\. Activate only as a sorcery\.\n(?<modes>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex ChosenLandType = new Regex(@"^~ is the chosen type\.$", Options);
        private const int GreatestNumber = 20;
        private bool _choosesPlayer;
        private bool _choosesNumber;

        private bool TryLateLine(string line)
        {
            var match = Strive.Match(line);
            if (match.Success)
            {
                _behavior.Strive = ManaCost.Parse(match.Groups["cost"].Value);
                return true;
            }
            if (_isSpell) return false;
            match = PairedLine.Match(line);
            if (match.Success) return TryPaired(match.Groups["does"].Value.TrimEnd('.'), line);
            match = OnlyUnless.Match(line);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                if (condition == null) return false;
                _behavior.CastOnlyIf = And(_behavior.CastOnlyIf, condition);
                return true;
            }
            match = ChoosesPlayer.Match(line);
            if (match.Success)
            {
                _behavior.ChoosesPlayer = match.Groups["who"].Value.EndsWith("opponent", StringComparison.OrdinalIgnoreCase) ? Side.Opponent : Side.Any;
                return _choosesPlayer = true;
            }
            match = ChoosesNumber.Match(line);
            if (match.Success && _behavior.ChoosesTypeFrom == null)
            {
                // Any number may be chosen, but nothing costs more than this.
                var (from, to) = match.Groups["from"].Success ? (int.Parse(match.Groups["from"].Value), int.Parse(match.Groups["to"].Value)) : (0, GreatestNumber);
                _behavior.ChoosesTypeFrom = Enumerable.Range(from, to - from + 1).Select(n => n.ToString()).ToArray();
                return _choosesNumber = true;
            }
            match = KeywordCounts.Match(line);
            if (match.Success) return TryLine($"Whenever ~ attacks, defending player sacrifices X permanents of their choice, where X is {match.Groups["what"].Value}.");
            match = SorceryModes.Match(line);
            if (match.Success)
            {
                var before = _behavior.Activated.Count;
                if (!TryLine($"{match.Groups["start"].Value} —\n{match.Groups["modes"].Value}") || _behavior.Activated.Count != before + 1) return false;
                return _behavior.Activated[before].IsSorcerySpeed = true;
            }
            if (ChosenLandType.IsMatch(line) && _behavior.ChoosesTypeFrom?.All(BasicLandTypes.Contains) == true)
            {
                _behavior.Statics.Add(new StaticAbility(line) { AppliesTo = TriggerSubject.Source, Change = new Modification { AddsChosenType = true } });
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Soulbond

        /// <summary>Soulbond (702.95): two triggers that may pair two unpaired creatures of the same player.</summary>
        private void AddSoulbond()
        {
            const string Text = "Soulbond (You may pair this creature with another unpaired creature when either enters.)";
            bool IsFree(CardInstance card) => card.IsCreature && card.FindPartner() == null;
            _behavior.Triggers.Add(new TriggeredAbility(Text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Source), new Mode(Text, new Script(LateScripts.PairThis)))
            {
                Condition = new Condition("you control another unpaired creature", c => IsFree(c.Source) && c.Controller.Battlefield.Any(o => o != c.Source && IsFree(o)))
            });
            _behavior.Triggers.Add(new TriggeredAbility(Text, new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Matching, new CardFilter("another creature you control", "Creature") { Side = Side.You, ExcludesSource = true }),
                new Mode(Text, new Script(LateScripts.PairWithNew)))
            {
                Condition = new Condition("both are unpaired", c => IsFree(c.Source) && c.Trigger?.Card != null && IsFree(c.Trigger.Card))
            });
        }

        private bool TryPaired(string does, string line)
        {
            var filter = new CardFilter("the paired creatures", "Creature") { Where = (card, c) => c.Source.FindPartner() is CardInstance partner && (card == c.Source || card == partner) };
            does = Regex.Replace(does, "^(gets|has|gains)\\b", m => m.Value.ToLowerInvariant() == "gets" ? "get" : "have", Options);
            var ability = ParseModification("Creatures " + does, line);
            if (ability?.Change == null || _scope.Targets.Count > 0) return false;
            (ability.AppliesTo, ability.Cards) = (TriggerSubject.Matching, filter);
            _behavior.Statics.Add(ability);
            return true;
        }

        // ---------------------------------------------------------------- Events

        private static readonly (Regex From, string To)[] LateEvents = new[]
        {
            ("^another player (.+)$", "an opponent $1"),
            ("^(.+?) deals? combat damage to the chosen player$", "$1 deals combat damage to a player")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        private static readonly Regex OwnerOf = new Regex(@"^an opponent who controls an? (?<what>.+?) (?<does>(?:draws|gains|casts|loses|discards) .+)$", Options);
        private static readonly Regex PutsCounters = new Regex(@"^you put one or more (?:(?<type>[+-]1/[+-]1|[a-z]+) )?counters on (?<who>.+?)(?<player> or player)?$", Options);
        private static readonly Regex WithCommander = new Regex(@"^you attack with ~ and/or your commander$", Options);
        private static readonly Regex UsesLoyalty = new Regex(@"^you activate a loyalty ability(?: of (?<who>.+))?$", Options);
        private static readonly Regex EqualToNumber = new Regex(@"^(?<rest>an opponent casts a spell|a player casts a spell|you cast a spell) with mana value(?<stats>, power, or toughness)? equal to the chosen number$", Options);

        private List<TriggerCondition> ParseLateEvent(string text)
        {
            foreach (var (from, to) in LateEvents.Take(1))
            {
                if (from.IsMatch(text) && ParseEvent(from.Replace(text, to)) is List<TriggerCondition> same) return same;
            }
            var match = OwnerOf.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                ForgetEvent();
                return Demand(ParseEvent("an opponent " + match.Groups["does"].Value), (e, c) => e.PlayerId is int id && c.State.GetPlayer(id).Battlefield.Any(o => filter.Matches(o, c)));
            }
            match = PutsCounters.Match(text);
            if (match.Success)
            {
                var (subject, cards) = ParseSubject(match.Groups["who"].Value);
                if (subject == TriggerSubject.Anything) return null;
                var type = match.Groups["type"].Success ? match.Groups["type"].Value : null;
                _scope.Mention(subject == TriggerSubject.Source ? CardSet.Source : CardSet.TriggerCard);
                _scope.ThatMuch = CountersPlaced(type);
                Func<TriggerEvent, EffectContext, bool> isYou = (e, c) => e.DoneBy == c.ControllerId;
                var found = One(new TriggerCondition(TriggerType.CounterPlaced, subject, cards) { CounterType = type, IsOncePerMoment = true, Fits = isYou });
                if (match.Groups["player"].Success) found.Add(new TriggerCondition(TriggerType.GetsCounters) { IsOncePerMoment = true, Fits = (e, c) => isYou(e, c) && (type == null || e.CounterType == type) });
                return found;
            }
            if (WithCommander.IsMatch(text))
            {
                return One(new TriggerCondition(TriggerType.Attacks) { Player = Side.You, Fits = (e, c) => c.State.Combat?.Attackers.Any(a => a.CardId == c.Source.InstanceId || (c.State.GetCard(a.CardId) is CardInstance card && card.IsCommander && card.OwnerId == c.ControllerId)) == true });
            }
            match = UsesLoyalty.Match(text);
            if (match.Success)
            {
                var (subject, cards) = match.Groups["who"].Success ? ParseSubject(match.Groups["who"].Value) : (TriggerSubject.Matching, new CardFilter("planeswalkers", "Planeswalker"));
                if (subject == TriggerSubject.Anything) return null;
                _scope.Mention(CardSet.TriggerCard);
                return One(new TriggerCondition(TriggerType.ActivatesAbility, subject, cards) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility used && used.IsLoyalty });
            }
            match = EqualToNumber.Match(text);
            if (match.Success && _choosesNumber)
            {
                var withStats = match.Groups["stats"].Success;
                return DemandOfSpell(match.Groups["rest"].Value, (e, c) => int.TryParse(c.ChosenType, out var number) && e.Card != null &&
                    (e.Card.ManaValue == number || (withStats && e.Card.IsCreature && (e.Card.Power == number || e.Card.Toughness == number))));
            }
            return null;
        }

        /// <summary>
        /// "That many" after "one or more counters are put on ...": all that were put on the same permanent or player at the same moment, such as by proliferate or by
        /// two creatures with toxic.
        /// </summary>
        /// <param name="type">Only those of this kind, or null for all.</param>
        private static Amount CountersPlaced(string type) => new Amount("that many", c => !(c.Trigger is TriggerEvent first) ? 0 : first.Moment == null ? first.Amount
            : c.State.History.Where(e => e.Type == first.Type && Equals(e.Moment, first.Moment) && e.PlayerId == first.PlayerId && e.DoneBy == first.DoneBy && e.IsAboutSame(first) &&
                (type == null || string.Equals(e.CounterType, type, StringComparison.OrdinalIgnoreCase))).Sum(e => e.Amount));

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex EachCombat = new Regex(@"^at the beginning of each combat this turn, (?<then>.+)$", Options);
        private static readonly Regex TwoCombats = new Regex(@"^after this (?<what>main )?phase, there (?:is an|are (?<two>two)) additional combat phases?$", Options);
        private static readonly Regex HalfLibrary = new Regex(@"^(?<who>you|target player|target opponent|that player|each opponent|each player) (?<does>exiles?|mills?) the top half of (?:their|your) library, rounded (?<how>up|down)$", Options);
        private static readonly Regex TakesSpell = new Regex(@"^gain control of (?<what>target [a-z ]*spell|that spell)$", Options);
        private static readonly Regex HandToBottom = new Regex(@"^(?:(?<who>that player|you|each player) )?puts? the cards in (?:their|your) hand on the bottom of (?:their|your) library in any order, then draws? that many cards$", Options);
        private static readonly Regex FromAGraveyard = new Regex(@"^put (?:that card|it) from a graveyard onto the battlefield under your control$", Options);
        private static readonly Regex OneOfThem = new Regex(@"^(?:put|return) (?:one of (?:them|those cards)) (?<to>onto the battlefield|to the battlefield|into your hand|to your hand)(?<tapped> tapped)?$", Options);
        private static readonly Regex ExileFound = new Regex(@"^search your library for (?<what>an? .*?card), exile it(?<hidden> face down)?, then shuffle$", Options);
        private static readonly Regex SwapsLife = new Regex(@"^exchange your life total with ~'s (?<stat>power|toughness)$", Options);
        private static readonly Regex WhileCounted = new Regex(@"^(?<rest>.+?) for as long as (?<cards>it|that creature|that land|that permanent) has an? (?<type>[a-z]+) counter on it$", Options);
        private static readonly Regex WhenNext = new Regex(@"^when you next cast an? (?<what>[^,.""]*?spell) this turn, (?<then>that (?:creature|permanent|spell).+|.+)$", Options);
        private static readonly Regex EntersWithMore = new Regex(@"^(?:that creature|that permanent|it) enters with (?<n>an|one|two|three|X) additional (?<type>[+-]1/[+-]1|[a-z]+) counters? on it$", Options);
        private static readonly Regex UsesLibraryDifferentNames = new Regex(@"^search your library for (?:up to (?<n>[a-z]+)|(?<any>any number of)) (?<what>.+? cards)(?: not named ~)?(?<different> that (?:each )?have different names)?, reveal them, (?:put them into your hand, then shuffle|(?<top>then shuffle and put those cards on top in any order))$", Options);
        private static readonly Regex UnattachesOwn = new Regex(@"^unattach an Equipment from a creature you control$", Options);
        private static readonly Regex AttackingToo = new Regex(@"^(?<rest>put .+? onto the battlefield)(?<tapped> tapped and)? attacking(?<whom> that opponent| that player)?$", Options);
        private static readonly Regex BecomesSized = new Regex(@"^(?<cards>.+?) becomes an artifact creature with (?:base )?power and toughness each equal to its mana value(?<when> until your next turn| until end of turn)?$", Options);
        private static readonly Regex GreaterOrLess = new Regex(@"^(?<cards>.+?) gets (?<one>[+-]X/[+-]X) or (?<two>[+-]X/[+-]X) until end of turn$", Options);

        private Effect ParseLateClause(string text)
        {
            var match = EachCombat.Match(text);
            if (match.Success)
            {
                var then = ParseClause(match.Groups["then"].Value);
                return then == null || _scope.Targets.Count > 0 ? null : new SetUpTrigger(text, new TriggerCondition(TriggerType.BeginningOfCombat), then) { IsRepeated = true, IsOnlyThisTurn = true };
            }
            match = TwoCombats.Match(text);
            if (match.Success) return match.Groups["two"].Success ? new AddPhases(match.Groups["what"].Value, TurnStep.BeginningOfCombat, TurnStep.BeginningOfCombat) : new AddPhases(match.Groups["what"].Value, TurnStep.BeginningOfCombat);
            match = HalfLibrary.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                if (who == null) return null;
                var (isUp, mills) = (match.Groups["how"].Value == "up", match.Groups["does"].Value.StartsWith("mill", StringComparison.OrdinalIgnoreCase));
                _scope.Mention(CardSet.Selected);
                return new Act(c => LateScripts.TakeHalf(c, who, isUp, mills));
            }
            match = TakesSpell.Match(text);
            if (match.Success)
            {
                if (match.Groups["what"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase))
                {
                    if (_scope.That == null) return null;
                    var spell = _scope.That;
                    _scope.Taken = new TakeSpell(c => spell.Find(c).Select(card => c.State.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId)).FirstOrDefault());
                    return _scope.Taken;
                }
                var index = AddStackTarget(match.Groups["what"].Value);
                return index < 0 ? null : _scope.Taken = new TakeSpell(c => StackTargets.Find(c, index));
            }
            if (_scope.Taken != null && Regex.IsMatch(text, "^you may choose new targets for (?:it|that spell)$", Options))
            {
                _scope.Taken.MayChooseTargets = true;
                return new Nothing();
            }
            match = HandToBottom.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Success ? ParsePlayers(match.Groups["who"].Value) : PlayerSet.You;
                return who == null ? null : new Script(c => LateScripts.HandToBottom(c, who));
            }
            if (FromAGraveyard.IsMatch(text))
            {
                var card = _scope.That;
                if (card == null) return null;
                _scope.Mention(CardSet.Selected);
                return new MoveToZone(InGraveyard(card), ZoneType.Battlefield) { UnderYourControl = true, SelectsCards = true };
            }
            match = OneOfThem.Match(text);
            if (match.Success && _scope.HasPile && ParsePileMove(text, false) is Effect fromPile) return fromPile;
            if (match.Success)
            {
                var cards = _scope.Those ?? _scope.That;
                if (cards == null) return null;
                _scope.Mention(CardSet.Selected);
                var (toHand, isTapped) = (match.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), match.Groups["tapped"].Success);
                return new Script(c => LateScripts.PutOneOf(c, cards, toHand, isTapped));
            }
            match = ExileFound.Match(text);
            if (match.Success)
            {
                var noun = ParseNoun(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options));
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                _scope.Mention(CardSet.Selected);
                return new Script(c => LateScripts.SearchAndExile(c, noun.Filter, match.Groups["hidden"].Success));
            }
            match = SwapsLife.Match(text);
            if (match.Success)
            {
                var isPower = match.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return new Act(c => LateScripts.SwapLife(c, c.Controller, isPower));
            }
            match = WhileCounted.Match(text);
            if (match.Success)
            {
                var cards = _scope.That ?? _scope.It;
                var type = match.Groups["type"].Value.ToLowerInvariant();
                // "It's an Island in addition to its other types" lasts, and so does "it loses all abilities".
                var rest = match.Groups["rest"].Value;
                var effect = cards == null ? null : Try(() => ParseClause(rest + " until end of turn")) ?? Try(() => ParseClause(rest));
                return effect == null ? null : new WhileItHasCounter(effect, cards, type);
            }
            match = WhenNext.Match(text);
            if (match.Success) return ParseWhenNext(match);
            match = EntersWithMore.Match(text);
            if (match.Success && _scope.IsAboutCastSpell)
            {
                var count = ParseNumber(match.Groups["n"].Value);
                var type = match.Groups["type"].Value;
                return count == null ? null : new Act(c => LateScripts.AddGift(c, new ManaGift { Counter = type, IsOnlyThisTurn = false }, count.Evaluate(c)));
            }
            if (_scope.IsAboutCastSpell && Regex.IsMatch(text, "^(?:that spell|it) gains rebound$", Options)) return new Act(c => LateMiddleScripts.GiveSpell(c, Keyword.Rebound));
            // After "create a token" it is about that one.
            if (_scope.IsAboutCastSpell && _scope.It?.Text != CardSet.Selected.Text && Regex.IsMatch(text, "^(?:that creature|it) gains haste until end of turn$", Options)) return new Act(c => LateScripts.AddGift(c, new ManaGift { GivesHaste = true, IsOnlyThisTurn = true }, 1));
            match = UsesLibraryDifferentNames.Match(text);
            if (match.Success)
            {
                var noun = ParseNoun(match.Groups["what"].Value);
                var n = match.Groups["any"].Success ? int.MaxValue : ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                if (noun == null || !noun.IsCard || noun.HasZone || n < 1) return null;
                var (isDifferent, toTop, leftOut) = (match.Groups["different"].Success, match.Groups["top"].Success, text.Contains(" not named ~") ? _name : null);
                _scope.Mention(CardSet.Selected);
                return new Script(c => LateScripts.SearchSeveral(c, noun.Filter, n, isDifferent, toTop, leftOut));
            }
            if (UnattachesOwn.IsMatch(text))
            {
                _scope.Mention(CardSet.Selected);
                return new Script(LateScripts.UnattachOwn) { Needs = c => LateScripts.FindWorn(c).Count > 0 };
            }
            match = AttackingToo.Match(text);
            if (match.Success)
            {
                var whom = match.Groups["whom"].Success ? _scope.ThatPlayer : null;
                var put = ParseClause(match.Groups["rest"].Value + (match.Groups["tapped"].Success ? " tapped" : ""));
                if (put == null || (match.Groups["whom"].Success && whom == null)) return null;
                _scope.Mention(CardSet.Selected);
                return new Sequence(put, new JoinAttack(CardSet.Selected) { Whom = whom });
            }
            match = BecomesSized.Match(text);
            if (match.Success)
            {
                var duration = !match.Groups["when"].Success ? Duration.Permanent : match.Groups["when"].Value.EndsWith("end of turn", StringComparison.OrdinalIgnoreCase) ? Duration.EndOfTurn : Duration.UntilYourNextTurn;
                return On(match, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList())
                    {
                        var size = card.ManaValue;
                        foreach (var _ in new ChangeUntilEot(new CardSet(card.Name, x => new[] { card }), x => new Modification { AddTypes = new[] { "Artifact", "Creature" }, SetPower = size, SetToughness = size }) { Duration = duration }.Run(c)) { }
                    }
                }));
            }
            match = GreaterOrLess.Match(text);
            if (match.Success && _scope.X != null)
            {
                return ChooseBetween(match.Groups["cards"].Value, size => ParseClause($"{match.Groups["cards"].Value} gets {size} until end of turn"), match.Groups["one"].Value, match.Groups["two"].Value, "{0} until end of turn");
            }
            return null;
        }

        /// <summary>"When you next cast a creature spell this turn, that creature enters with an additional counter on it."</summary>
        private Effect ParseWhenNext(Match match)
        {
            var noun = ParseNoun(match.Groups["what"].Value);
            if (noun == null || !noun.IsSpell || noun.HasOpenLimit) return null;
            var outer = _scope;
            _scope = new Scope { IsAboutCastSpell = true, X = outer.X };
            _scope.Mention(CardSet.TriggerCard);
            var then = ParseClause(match.Groups["then"].Value);
            var isUsable = then != null && _scope.Targets.Count == 0;
            var usesX = _scope.UsesX;
            _scope = outer;
            _scope.UsesX |= usesX;
            return !isUsable ? null : new SetUpTrigger(Capitalize(match.Groups["then"].Value) + ".",
                new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, noun.Filter) { Player = Side.You }, then) { IsOnlyThisTurn = true };
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LatePassages =
        {
            // What is sacrificed here is what the sentences before were about, and not the card with this text.
            new Rule(@"Its controller may sacrifice (?:it|that [a-z]+)\. If they don't, (?<then>.+)", (p, m) =>
            {
                var cards = p._scope.That ?? p._scope.It;
                if (cards == null || cards.Text == CardSet.Source.Text) return null;
                var who = PlayerSet.ControllerOf(cards);
                p._scope.ThatPlayer = who;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new AskPlayer(who, new Question("Sacrifice <0>?", ("it", (c, _) => NameAll(cards, c))), new Sacrifice(cards) { IsByTheirControllers = true }, then);
            }),
            // "They may pay {2}. If they don't, you may copy that spell."
            new Rule(@"(?<who>That player|They|Its controller|Target player|Target opponent) may (?<pay>pay [^.]+|sacrifice (?!it\b|that\b)[^.]+|discard [^.]+)\. If (?:they|(?:the|that) player) (?:don't|doesn't), (?<then>.+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = who == null ? null : p.ParseCost(m.Groups["pay"].Value);
                var then = cost == null || cost.HasX ? null : p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new UnlessPays(who, cost, then);
            }),
            new Rule(@"(?<who>They|Its controller) may (?<pay>pay [^.]+)\. If they do, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cost = who == null ? null : p.ParseCost(m.Groups["pay"].Value);
                if (cost == null || cost.HasX) return null;
                var question = p.AskWhether(who, m.Groups["pay"].Value);
                var before = p._scope.ThatPlayer;
                p._scope.ThatPlayer = who;
                var then = p.ParseSentence(m.Groups["then"].Value);
                p._scope.ThatPlayer = before;
                return then == null ? null : p.Then(m, new OptionalMay(question, then) { Who = who, Cost = cost });
            }),
            new Rule(@"(?:Then )?you may choose (?<what>an? [^.]+? you control)\. If you do, (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Battlefield, 1) { IsUpTo = true }, new Conditional(new Condition("one was chosen", c => c.Selected.Count > 0), then));
            }),
            new Rule(@"put them into their owner's graveyard, then ~ deals that much damage to each opponent\.", (p, m) => new Script(LateScripts.EmptyExploration)),
            new Rule(@"You may pay any amount of \{(?<color>[WUBRGC])\}\. When you do, (?<then>.+)", (p, m) =>
            {
                var before = p._scope.ThatMuch;
                p._scope.ThatMuch = Amount.X;
                var then = p.ParseWhenYouDo(m.Groups["then"].Value);
                p._scope.ThatMuch = before;
                return then == null ? null : new PayAnyX("{X}", then) { Symbol = "{" + m.Groups["color"].Value + "}" };
            }),
            new Rule(@"Reveal cards from the top of your library until you reveal X (?<what>[a-z ]*cards)\. Put those (?:[a-z]+ )?cards onto the battlefield(?<tapped> tapped)? and the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                if (noun == null || !noun.IsCard || noun.HasZone) return null;
                p._scope.UsesX = true;
                return new RevealUntil(noun.Filter, p._scope.X ?? Amount.X) { Destination = ZoneType.Battlefield, PutsRestOnBottom = true, IsTapped = m.Groups["tapped"].Success };
            }),
            new Rule(@"Each player chooses (?<n>an?|two|three) (?<what>[^.]+?)(?: they control)?, then sacrifices the rest\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null || filter.Side != Side.Any ? null : p.Then(m, new KeepSome(PlayerSet.Everyone, ParseWord(m.Groups["n"].Value.ToLowerInvariant()), filter));
            }),
            new Rule(@"Choose up to (?<n>one|two|three) creatures, then destroy the rest\.", (p, m) => new Script(c => LateScripts.SpareSome(c, ParseWord(m.Groups["n"].Value.ToLowerInvariant())))),
            new Rule(@"Choose a number between (?<from>\d+) and (?<to>\d+)\. Destroy all creatures with power (?<how>greater|less) than or equal to the chosen number\.", (p, m) =>
                new Script(c => LateScripts.DestroyByNumber(c, int.Parse(m.Groups["from"].Value), int.Parse(m.Groups["to"].Value), m.Groups["how"].Value == "greater")))
        };
    }
}

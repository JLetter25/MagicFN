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
    // Cases, Seasons, optional additional costs, cards "from among them", and more sentences.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] LateMechanicMeanings = new[]
        {
            ("^for any number of opponents, (destroy|exile|tap) target (.+?) that player controls$", "for each opponent, $1 up to one target $2 that player controls"),
            ("^(.+? deals (?:[0-9]+|X) damage) to itself$", "$1 to ~"),
            ("^you and (that player|target opponent) each (gain|lose|draw) (.+)$", "you and $1 $2 $3"),
            ("^(?:they|those [a-z]+) don't untap during their controller's next untap step$", "those permanents don't untap during their controllers' next untap steps"),
            ("^put a number of ([^ ]+) counters equal to (.+?) on ((?:another |up to one |up to one other )?target .+|~|it|that creature)$", "put a number of $1 counters on $3 equal to $2"),
            ("^(.+? spells you cast) this turn can't be countered$", "$1 can't be countered this turn"),
            ("^return (that card|it) under your control( .*)?$", "return $1 to the battlefield under your control$2"),
            ("^you put (.+?)$", "put $1"),
            ("^you choose (.+?)$", "choose $1")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        /// <summary>Words that say nothing new, in a whole line.</summary>
        private static string RewordLate(string line)
        {
            // Only a card with a name of its own is "he" or "she", and never the token that the sentence before has made.
            line = Regex.Replace(line, @"\b(?:he|she) deals\b", "~ deals", Options);
            line = Regex.Replace(line, @"\b(?:he|she) (gets|gains|fights|has)\b", "it $1", Options);
            line = Regex.Replace(line, @"^~ enters with a number of (\S+) counters on it equal to ([^.]+)\.$", "~ enters with X $1 counters on it, where X is $2.", Options);
            line = Regex.Replace(line, @"\bUntil end of turn, (whenever (?!a player taps).+?), (?=(?:draw|create|you|put|it|that|each|target|~|scry|add|exile|untap|tap)\b)", "$1 this turn, ", Options);
            line = Regex.Replace(line, @"^Creatures you control also (get|have) ", "Creatures you control $1 ", Options);
            return Regex.Replace(line, @"\b(?:the rest of the turn|the remainder of the turn)\b", "this turn", Options);
        }

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex ToSolve = new Regex(@"^To solve — (?<if>[^.]+)\.$", Options);
        private static readonly Regex WhenSolved = new Regex(@"^Solved — (?<does>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex Season = new Regex(@"^Choose up to (?<n>three|four|five|six) \{P\} worth of modes\. You may choose the same mode more than once\.\n(?<modes>.+)$", Options | RegexOptions.Singleline);
        private static readonly Regex SeasonMode = new Regex(@"^(?<worth>(?:\{P\})+) — (?<text>.+)$", Options);
        private static readonly Regex MayPayMore = new Regex(@"^As an additional cost to cast ~, you may (?<cost>[^.]+)\.$", Options);
        private static readonly Regex FlashForMore = new Regex($@"^You may cast ~ as though it had flash if you pay (?<cost>{Mana}) more to cast it\.$", Options);
        private static readonly Regex EitherMana = new Regex(@"^\{T\}: Add (?<one>\{[WUBRGC]\})\. If (?<if>[^,.]+), add (?<two>(?:\{[WUBRGC]\})+) instead\.$", Options);
        private static readonly Regex ChoosesBasicType = new Regex(@"^As ~ enters, choose a (?<what>card type|basic land type)\.(?: Then (?<rest>.+))?$", Options);
        private static readonly Regex OfThatCreature = new Regex(@"^(?<cost>[^:""]*Sacrifice (?:another creature|a creature|a nontoken creature|an artifact or creature)): (?<text>[^""]*\bthat creature's [^""]*)$", Options);
        private const string MorePaid = "Additional cost";

        private static Condition IsSolved => new Condition("it is solved", c => c.Source.IsSolved);

        private bool TryLateMechanicLine(string line)
        {
            var match = MayPayMore.Match(line);
            if (match.Success && !_behavior.NeedsOption && ParseCost(match.Groups["cost"].Value) is Cost more && !more.HasX)
            {
                _behavior.CastingOptions.Add(new CastingOption(MorePaid) { Extra = more });
                return true;
            }
            match = FlashForMore.Match(line);
            if (match.Success)
            {
                _behavior.CastingOptions.Add(new CastingOption("With flash") { Extra = Cost.OfMana(match.Groups["cost"].Value), IsAnyTime = true });
                return true;
            }
            match = Season.Match(line);
            if (match.Success) return _isSpell && TrySeason(match, line);
            if (_isSpell) return Regex.IsMatch(line, "^If ~ would be put into a graveyard from anywhere, ", Options) && TryRareEntersLine(line);
            match = ToSolve.Match(line);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                if (condition == null) return false;
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.EndStep) { Player = Side.You }, new Mode("Solve this Case.", new Act(c =>
                {
                    if (!c.IsSourceStillThere || c.Source.IsSolved) return;
                    c.Source.Exhaust(CardInstance.Solved);
                    c.State.Touch();
                    c.Game.Write($"{c.Source.Name} is solved.");
                })))
                {
                    Condition = And(IsSolved.Not, condition)
                });
                return true;
            }
            match = WhenSolved.Match(line);
            if (match.Success) return IncludeIf(IsSolved, match.Groups["does"].Value);
            match = EitherMana.Match(line);
            if (match.Success)
            {
                var condition = ParseCondition(match.Groups["if"].Value);
                return condition != null && IncludeIf(condition.Not, $"{{T}}: Add {match.Groups["one"].Value}.") && IncludeIf(condition, $"{{T}}: Add {match.Groups["two"].Value}.");
            }
            match = ChoosesBasicType.Match(line);
            if (match.Success && _behavior.ChoosesTypeFrom == null)
            {
                _behavior.ChoosesTypeFrom = match.Groups["what"].Value.StartsWith("card", StringComparison.OrdinalIgnoreCase) ? CardTypes : BasicLandTypes;
                if (!match.Groups["rest"].Success || TryEntersLine("As ~ enters, " + match.Groups["rest"].Value)) return true;
                _behavior.ChoosesTypeFrom = null;
                return false;
            }
            match = OfThatCreature.Match(line);
            if (match.Success) return TryLine($"{match.Groups["cost"].Value}: {Regex.Replace(match.Groups["text"].Value, @"\bthat creature's\b", "the sacrificed creature's", Options)}");
            return false;
        }

        /// <summary>The Seasons: every mode is worth one to three pawprints, and all of them together at most five.</summary>
        private bool TrySeason(Match match, string line)
        {
            if (_behavior.Spell != null || _spellModes.Count > 0) return false;
            var modes = new List<Mode>();
            foreach (var option in match.Groups["modes"].Value.Split('\n'))
            {
                var parts = SeasonMode.Match(option);
                if (!parts.Success) return false;
                _scope = new Scope();
                var effect = ParseEffect(parts.Groups["text"].Value);
                if (effect == null || (_scope.UsesX && _scope.X == null)) return false;
                modes.Add(new Mode(option, effect, _scope.Targets.ToArray()) { Worth = parts.Groups["worth"].Value.Length / "{P}".Length });
            }
            var worth = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
            _behavior.Spell = new SpellAbility(line, modes.ToArray()) { MinimumModes = 0, MaximumModes = worth, MayRepeatModes = true, MaximumWorth = worth };
            return true;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex PutsFromAmong = new Regex(@"^put (?<n>all|any number of|up to (?:one|two|three|four)|an?|one|two) (?<what>.*?cards?) from among (?:them|those cards|the (?:milled|exiled|revealed) cards|the cards (?:milled|exiled|revealed) this way) (?<to>onto the battlefield|into your hand)(?<tapped> tapped)?(?: under your control)?$", Options);
        private static readonly Regex AlreadyAttacking = new Regex(@"^(?<rest>create (?!.*\btapped\b)[^""]+? tokens?(?: with [^""]+?)?) (?:that's|that are) attacking$", Options);
        private static readonly Regex ExilesOwn = new Regex(@"^(?<who>defending player|that player|each opponent|each player|target opponent|target player) exiles? (?<n>an?|one|two|three) (?<what>(?!cards?\b)[a-z ]+?) (?:they|that player) controls?(?<hand> or an? card from their hand)?$", Options);
        private static readonly Regex ExilesEither = new Regex(@"^(?<who>each opponent|each player|target opponent|that player) exiles an? card from their hand or an? (?<what>[a-z ]+?) they control$", Options);
        private static readonly Regex LosesIf = new Regex(@"^(?<who>each (?:opponent|player) who (?:doesn't control|controls) .+?|each player ~ attacked this turn) loses the game$", Options);
        private static readonly Regex Shares = new Regex(@"^distribute (?<n>X|that many|up to that many|[a-z]+) (?<type>[+-]1/[+-]1) counters among any number of (?<other>other )?target (?<what>.+)$", Options);
        private static readonly Regex IfItCosts = new Regex(@"^(?<does>[a-z]+ (?:up to one )?target [^,]+?) if it has (?<what>mana value|power|toughness) (?<n>\d+) or (?<how>less|greater)$", Options);
        private static readonly Regex OneOrTheOther = new Regex(@"^add (?<one>\{[WUBRGC]\}) or (?<two>\{[WUBRGC]\})$", Options);
        private static readonly Regex OwnerMayCast = new Regex(@"^for as long as (?:that card|those cards) remains? exiled, (?:its|their) owners? may (?<verb>cast|play) (?:it|them)$", Options);
        private static readonly Regex OthersEmblem = new Regex(@"^(?<who>each opponent|each player|target opponent|target player|that player) gets an emblem with ""(?<text>[^""]+)""$", Options);
        private static readonly Regex FromAnyGraveyard = new Regex(@"^put (?<what>an? [^,.]*?cards?) from (?:a|any) graveyard onto the battlefield under your control(?<tapped> tapped)?$", Options);
        private static readonly Regex UntilWhenever = new Regex(@"^until end of turn, whenever (?<rest>.+)$", Options);
        private static readonly Regex CastsCommander = new Regex(@"^you may cast your commander from the command zone without paying its mana cost$", Options);
        private static readonly Regex TimesOne = new Regex(@"^(?<who>each opponent|each player|target opponent|that player) blights? (?<n>\d+)$", Options);
        private static readonly Regex TopToBottom = new Regex(@"^you may put that card on the bottom of (?:that player's|its owner's|their) library$", Options);

        private Effect ParseLateMechanic(string text)
        {
            var match = PutsFromAmong.Match(text);
            if (match.Success)
            {
                var noun = ParseNoun(Regex.Replace(match.Groups["what"].Value, "^cards?$", "card", Options));
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit || (_scope.Those ?? _scope.That)?.Text != CardSet.Selected.Text) return null;
                var n = match.Groups["n"].Value.ToLowerInvariant();
                var (all, optional) = (n == "all", n.StartsWith("any", StringComparison.Ordinal) || n.StartsWith("up", StringComparison.Ordinal));
                var count = all || n.StartsWith("any", StringComparison.Ordinal) ? int.MaxValue : ParseWord(n.Split(' ').Last());
                var (toHand, isTapped) = (match.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), match.Groups["tapped"].Success);
                _scope.Mention(CardSet.Selected);
                return new Script(c => LateScripts.PutFromAmong(c, noun.Filter, count, all, optional, toHand, isTapped));
            }
            match = AlreadyAttacking.Match(text);
            if (match.Success)
            {
                var create = ParseClause(match.Groups["rest"].Value);
                return create == null || !IsYou ? null : new Sequence(create, new JoinAttack(CardSet.Selected));
            }
            match = ExilesOwn.Match(text);
            if (!match.Success) match = ExilesEither.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var filter = who == null ? null : ParsePermanents(match.Groups["what"].Value);
                if (filter == null || filter.Side != Side.Any) return null;
                var count = match.Groups["n"].Success ? ParseWord(match.Groups["n"].Value.ToLowerInvariant()) : 1;
                var orHand = !match.Groups["n"].Success || match.Groups["hand"].Success;
                _scope.Mention(CardSet.Selected);
                return new Script(c => LateScripts.ExileOwn(c, who, filter, count, orHand));
            }
            match = LosesIf.Match(text);
            if (match.Success)
            {
                var who = match.Groups["who"].Value.EndsWith("attacked this turn", StringComparison.OrdinalIgnoreCase)
                    ? new PlayerSet("each player it attacked", c => c.State.LivingPlayers.Where(p => c.State.History.Any(e => e.Type == TriggerType.Attacks && c.HappenedToSource(e) && e.DoneTo == p.PlayerId)))
                    : ParsePlayersWho(match.Groups["who"].Value);
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).ToList()) c.Game.LoseGame(player.PlayerId, $"{player.Name} loses the game because of {c.Source.Name}.");
                });
            }
            match = Shares.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Value.ToLowerInvariant();
                var count = n.EndsWith("that many", StringComparison.Ordinal) ? _scope.ThatMuch : ParseNumber(n == "x" ? "X" : n);
                var filter = count == null ? null : ParsePermanents((match.Groups["other"].Success ? "other " : "") + match.Groups["what"].Value);
                if (filter == null) return null;
                var first = _scope.Targets.Count;
                // Nobody can target more creatures than there are counters.
                for (var i = 0; i < MaximumTargets; i++) _scope.Targets.Add(new TargetSpec("target " + match.Groups["what"].Value, filter) { IsOptional = true, CanStop = true, IsDistinct = true, NeedsX = i + 1, Number = count });
                var cards = _scope.Mention(TargetRange(first, MaximumTargets));
                ShareAmongTargets(first, new Division(count, match.Groups["type"].Value + " counters"));
                return new DistributeCounters(cards, match.Groups["type"].Value, count);
            }
            match = IfItCosts.Match(text);
            if (match.Success)
            {
                var does = ParseClause(match.Groups["does"].Value);
                var it = _scope.It;
                if (does == null || it == null) return null;
                var (n, isMaximum, what) = (int.Parse(match.Groups["n"].Value), match.Groups["how"].Value.Equals("less", StringComparison.OrdinalIgnoreCase), match.Groups["what"].Value.ToLowerInvariant());
                return new Conditional(new Condition($"it has {what} {n} or {match.Groups["how"].Value}", c => it.Find(c).Any(card =>
                {
                    var stat = what == "power" ? card.Power : what == "toughness" ? card.Toughness : card.ManaValue;
                    return isMaximum ? stat <= n : stat >= n;
                })), does);
            }
            match = OneOrTheOther.Match(text);
            if (match.Success && IsYou)
            {
                var (one, two) = (match.Groups["one"].Value, match.Groups["two"].Value);
                return new ModalChoice(PlayerSet.You, ("Add " + one, new AddMana(ParseMana(one))), ("Add " + two, new AddMana(ParseMana(two))));
            }
            match = OwnerMayCast.Match(text);
            if (match.Success)
            {
                var cards = _scope.That;
                var forLands = match.Groups["verb"].Value.Equals("play", StringComparison.OrdinalIgnoreCase);
                return cards == null ? null : new Act(c => LateScripts.LetOwnersPlay(c, cards, forLands));
            }
            match = OthersEmblem.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                return who == null || !(CreateEmblemOf(match.Groups["text"].Value) is CardDefinition emblem) ? null : new CreateEmblem(emblem) { Who = who };
            }
            match = FromAnyGraveyard.Match(text);
            if (match.Success && IsYou)
            {
                var noun = ParseNoun(Regex.Replace(match.Groups["what"].Value, "^an? ", "", Options));
                if (noun == null || !noun.IsCard || noun.HasZone || noun.HasOpenLimit) return null;
                _scope.Mention(CardSet.Selected);
                var isTapped = match.Groups["tapped"].Success;
                return new Script(c => LateScripts.TakeFromGraveyard(c, noun.Filter, isTapped));
            }
            match = UntilWhenever.Match(text);
            if (match.Success) return ParseUntilWhenever(match.Groups["rest"].Value, text);
            if (CastsCommander.IsMatch(text)) return new CastNow(new CardSet("your commander", c => c.Controller.GetZone(ZoneType.Command).Where(x => x.IsCommander && x.OwnerId == c.ControllerId)));
            match = TimesOne.Match(text);
            if (match.Success)
            {
                var who = ParsePlayers(match.Groups["who"].Value);
                var count = int.Parse(match.Groups["n"].Value);
                return who == null ? null : new Script(c => LateScripts.Blight(c, who, count));
            }
            if (TopToBottom.IsMatch(text) && _scope.That is CardSet top)
            {
                return new OptionalMay(AskWhether(PlayerSet.You, text.Substring("you may ".Length)), new Act(c => c.Game.MoveCards(top.Find(c).Where(o => o.Zone == ZoneType.Library).Select(o => o.InstanceId).ToList(), ZoneType.Library, toLibraryBottom: true)));
            }
            return null;
        }

        /// <summary>The event may have commas of its own, so every one of them could be where it ends.</summary>
        private Effect ParseUntilWhenever(string text, string original)
        {
            for (var comma = text.IndexOf(", ", StringComparison.Ordinal); comma > 0; comma = text.IndexOf(", ", comma + 1, StringComparison.Ordinal))
            {
                var (when, then) = (text.Substring(0, comma), text.Substring(comma + 2));
                var outer = _scope;
                _scope = new Scope { X = outer.X };
                var events = ParseEvent(when);
                var effect = events == null || events.Count != 1 ? null : ParseClause(then);
                var isUsable = effect != null && _scope.Targets.Count == 0;
                _scope = outer;
                if (isUsable) return new SetUpTrigger(Capitalize(original.Substring(0, 1)) + original.Substring(1) + ".", events[0], effect) { IsRepeated = true, IsOnlyThisTurn = true };
            }
            return null;
        }

        /// <summary>What the emblem can do is written like the text of a card. Quotes inside its quotes are single ones.</summary>
        private static CardDefinition CreateEmblemOf(string text, string name = "Emblem")
        {
            text = Regex.Replace(text, @"(?<=\b(?:have|has|gain|gains|with|and) )'([^']+(?:\.|\)))'", "\"$1\"", Options);
            text = Regex.Replace(text, @"(?<=\w)(?=\n|$)", ".");
            // Players read this on the table and in the log.
            var shown = WithNames(text, name == "Emblem" ? "this emblem" : name);
            var emblem = new CardDefinition { Id = "emblem:" + text, OracleId = "emblem:" + text, Name = name, Layout = "emblem", TypeLine = "Emblem", OracleText = shown };
            return CardCharacteristics.Of(emblem, 0).Behavior.UnimplementedLines.Count == 0 ? emblem : null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] LateMechanicPassages =
        {
            new Rule(@"Destroy target creature if it has mana value (?<a>\d+) or less\. (?:Revolt — )?Destroy that creature if it has mana value (?<b>\d+) or less instead if (?<if>[^.]+)\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                if (condition == null) return null;
                p._scope.Targets.Add(new TargetSpec("target creature", CardFilter.Creature));
                var (one, two) = (int.Parse(m.Groups["a"].Value), int.Parse(m.Groups["b"].Value));
                var target = p._scope.Mention(CardSet.Target(p._scope.Targets.Count - 1));
                return new Conditional(new Condition("its mana value is low enough", c => target.Find(c).Any(o => o.ManaValue <= (condition.IsMet(c) ? two : one))), new DestroyPermanent(target));
            }),
            new Rule(@"Choose any number of target opponents\. (?<then>.+)", (p, m) =>
            {
                const int Most = 5;
                var start = p._scope.Targets.Count;
                for (var i = 0; i < Most; i++) p._scope.Targets.Add(Optional(TargetSpec.Opponent));
                p._scope.ThatPlayer = new PlayerSet("the target opponents", c => Enumerable.Range(start, Most).SelectMany(i => PlayerSet.Target(i).Find(c)).Distinct());
                return p.ParseEffect(m.Groups["then"].Value.Replace("those opponents control", "that player controls"));
            }),
            new Rule(@"Choose (?<cards>any number of target [^.]+)\. For each of them, (?<then>create a token that's a copy of that [^.]+\..*)", (p, m) =>
                p.ParseCards(m.Groups["cards"].Value) == null ? null : p.ParseEffect(m.Groups["then"].Value)),
            new Rule(@"(?<mill>(?:Then )?mill (?<n>#) cards)(?:\.|, then) (?<then>(?!you may put an? [^.]+ into your hand)(?:you may )?put .+? from among .+? (?:onto the battlefield|into your hand).*)", (p, m) =>
                p.With(m, n =>
                {
                    p._scope.Mention(CardSet.Selected);
                    var then = p.ParseEffect(Capitalize(m.Groups["then"].Value.Substring(0, 1)) + m.Groups["then"].Value.Substring(1));
                    return then == null ? null : new Sequence(new Mill(PlayerSet.You, n) { SelectsCards = true }, then);
                })),
            new Rule(@"You may pay X life, where X is (?<x>[^.]+)\. If you do, (?<then>.+)", (p, m) =>
            {
                var x = p.ParseExpression(m.Groups["x"].Value);
                if (x == null) return null;
                var before = (p._scope.X, p._scope.UsesX);
                p._scope.X = x;
                var then = p.ParseEffect(m.Groups["then"].Value);
                (p._scope.X, p._scope.UsesX) = before;
                return then == null ? null : new Script(c => LateScripts.PayLifeFor(c, x, then, Regex.IsMatch(m.Groups["then"].Value, "^(?:draw|gain) X ", Options)));
            }),
            new Rule(@"(?<may>You may )?sacrifice any number of (?<what>[^.,]+?)(?:, then|\. If you do,|(?<when>\. When you do,)) (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.ThatMuch = Amount.ThatMany;
                if (m.Groups["when"].Success)
                {
                    // Its targets are chosen when it is known how many there were.
                    var later = p.ParseWhenYouDo(Capitalize(m.Groups["then"].Value.Trim().Substring(0, 1)) + m.Groups["then"].Value.Trim().Substring(1) + ".");
                    return later == null ? null : p.Then(m, new Sequence(new SacrificeAnyNumber(filter), new Conditional(new Condition("you did", c => c.LastAmount > 0), later)));
                }
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Sequence(new SacrificeAnyNumber(filter), then));
            }),
            new Rule(@"(?<first>.+?\.) If (?:~'s additional cost was paid|the (?<cost>(?:\{[^}]+\})+) cost was paid), (?:instead (?<then>[^.]+)|(?<then>[^.]+) instead)\.(?<rest>.*)", (p, m) =>
                p.ParsePaidInstead(m))
        };

        /// <summary>"Exile the top two cards. If this spell's additional cost was paid, exile the top three cards instead."</summary>
        private Effect ParsePaidInstead(Match m)
        {
            var paid = ParsePaid(m.Groups["cost"].Success ? "the " + m.Groups["cost"].Value + " cost was paid" : "~'s additional cost was paid");
            var before = _scope.Copy();
            var first = paid == null ? null : ParseEffect(m.Groups["first"].Value);
            var meaning = _scope;
            // The sentence that takes the place of the first must not have targets of its own.
            if (first == null || _scope.Targets.Count != before.Targets.Count) return null;
            _scope = before;
            var then = ParseSentence(m.Groups["then"].Value);
            if (then == null || _scope.Targets.Count != meaning.Targets.Count) return null;
            return Then(m, new Conditional(paid, then, first));
        }

        private Condition ParsePaid(string text)
        {
            if (Regex.IsMatch(text, "^~'s additional cost was paid$", Options)) return _behavior.CastingOptions.Any(o => o.Name == MorePaid) ? Condition.CastWith(MorePaid) : null;
            var other = Regex.Match(text, @"^the (?<cost>(?:\{[^}]+\})+) cost was paid$", Options);
            var option = !other.Success ? null : _behavior.CastingOptions.FirstOrDefault(o => o.InsteadOfMana?.Text == other.Groups["cost"].Value);
            return option == null ? null : Condition.CastWith(option.Name);
        }
    }
}

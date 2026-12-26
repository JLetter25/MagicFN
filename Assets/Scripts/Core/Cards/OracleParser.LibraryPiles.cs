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
    // Cards from the top of a library, sentence by sentence. One sentence looks at them, reveals them or exiles them, others take
    // some of them, and one says where the rest goes. Every sentence is understood alone, so that they fit together in any way.
    // Passages for the most common wordings come first. See LibraryPile for what happens in the game.
    internal sealed partial class OracleParser
    {
        private const string Library = @"(?<whose>your|target player's|target opponent's|that player's|each player's|each opponent's|their|its owner's|the|that) library";
        private const string Place = @"(?:into (?:your|their|its owner's|their owners'|that player's) (?:hand|graveyard)s?|onto the battlefield(?: tapped)?(?: and attacking(?: that (?:player|opponent))?)?(?: under your control| under its owner's control)?(?: with an? [a-z+/0-9-]+ counter on it)?" +
            @"|on (?:the )?(?:top|bottom)(?: of (?:your|their|that|that player's|its owner's|the) library)?(?: in (?:any|a random) order)?|back on top(?: of (?:your|their|that) library)?(?: in any order)?|back in any order|into (?:your|their) library)";
        private const string FromThem = @"from among (?:them|those cards|the revealed cards)";
        private const string TheRest = @"(?:the (?:rest|others?)(?: of (?:those|the(?: revealed| exiled)?) cards)?|all other cards revealed this way|(?:the|all) (?:exiled |revealed )?cards (?:that weren't|not|exiled this way that weren't) cast(?: this way)?|all (?:revealed )?cards not cast this way)";

        private static readonly Regex PileOpens = new Regex($@"^(?<how>look at|reveal|exile) the top (?:(?<n>{Number}|X plus one) cards|card) of {Library}(?<hidden> face down)?$", Options);
        private static readonly Regex PileUntil = new Regex($@"^(?<how>reveal|exile)s? cards from the top of {Library} until (?:you|they|that player) (?:reveals?|exiles?) (?<n>{Number}) (?<what>.+)$", Options);
        private static readonly Regex PileTake = new Regex($@"^(?<does>put|reveal|choose|exile) (?<what>.+?)(?<total> with total mana value (?<max>\d+|X) or less)? {FromThem}(?<total> with total mana value (?<max>\d+|X) or less)?(?<hidden> face down)?(?:(?:,? and|,? then) put (?:it|that card|them|those cards|the revealed cards?|the chosen cards?))?(?: (?<to>{Place}))?(?: and {TheRest} (?<rest>{Place}))?$", Options);
        private static readonly Regex PileTakeSome = new Regex($@"^(?<does>put|exile) (?<n>{Number}|up to {Number}|any number|each) of (?:them|those cards)(?<hidden> face down)?(?: (?<to>{Place}))?(?: and (?:(?:put )?{TheRest}|the other) (?<rest>{Place}))?$", Options);
        private static readonly Regex PileTakeAll = new Regex($@"^put all (?<what>.+?) (?:(?:revealed|exiled) this way|{FromThem}) (?<to>{Place})(?: and {TheRest} (?<rest>{Place}))?$", Options);
        private static readonly Regex PileFound = new Regex($@"^(?:reveal (?:it|that card) and )?put (?:it|that card|them|those (?:[A-Za-z]+ )*cards|the revealed cards?|the exiled card|the chosen cards?) (?<to>{Place})(?:,? and {TheRest} (?<rest>{Place}))?$", Options);
        private static readonly Regex PileExileIt = new Regex($@"^exile (?:it|that card|them|those cards)(?<hidden> face down)?(?: and put {TheRest} (?<rest>{Place}))?$", Options);
        private static readonly Regex PileCastSome = new Regex(@"^you may cast up to (?<n>[a-z]+|X) (?<what>[a-z/ ]*spells) from among them without paying their mana costs$", Options);
        // It counts whether you control it when you play the card, and not when it was exiled.
        private static readonly Regex PlayIfControlled = new Regex("^you may (?<verb>play|cast) (?:that card|those cards) for as long as (?:it remains|they remain) exiled if (?<if>you control [^,.]+)$", Options);
        /// <summary>For "for as long as you control ~".</summary>
        private static readonly Condition StillYours = new Condition("you still control it", c => c.IsSourceStillThere && c.Source.Zone == ZoneType.Battlefield && c.Source.ControllerId == c.ControllerId);

        private static readonly Regex PlayWhile = new Regex(@"^(?:during any turn (?<if>[^,]+), )?you may (?<verb>play|cast) (?:it|that card|them|those cards)(?: (?:for as long as (?<control>you control ~)|until you exile (?<another>another card with ~)))?$", Options);
        private static readonly Regex PileRest = new Regex($@"^(?:(?<who>that player|the player|they|you) )?(?:puts? {TheRest} (?<to>{Place})|(?<exile>exile) {TheRest}|(?<shuffle>shuffles?) {TheRest} into (?:your|their) library)$", Options);
        private static readonly Regex PileChoose = new Regex(@"^(?:then )?choose one(?: of (?:them|those cards))?$", Options);
        private static readonly Regex PileEachKind = new Regex(@"^for each (?<what>card type|color pair), (?:you may (?<may>put) a card of that type|choose a card that's exactly those colors) from among (?:them|the revealed cards)(?: into your hand)?$", Options);
        private static readonly Regex PileIfNot = new Regex(@"^(?:then )?if you (?:don't|didn't)(?: (?:cast|play|put|reveal|exile) [^,]+)?, (?<then>.+)$", Options);
        private static readonly Regex PileCastIf = new Regex(@"^(?<rest>you may cast (?:that card|it) without paying its mana cost) if (?:its mana value is|the spell's mana value is|that spell's mana value is|it's a spell with mana value) (?:(?<n>\d+) or less|(?<odd>odd)|less than (?<equal>or equal to )?(?<what>.+))$|^(?<rest>you may cast (?:that card|it) without paying its mana cost) if it's a spell with (?<lesser>lesser) mana value$", Options);
        private static readonly Regex PilePermission = new Regex($@"^(?:until (?<until>the end of your next turn|your next turn|your next end step), )?you may (?<verb>cast|play) (?<what>(?:any number of )?(?:[a-z, ]+? )??(?:spells?|cards)|(?:one|up to two) of (?:them|those cards)) ?(?:{FromThem})?(?<when> this turn| until end of turn| until (?:the end of )?your next turn| until your next end step)?(?<free> without paying (?:its|their) mana costs?)?(?<when2> until end of turn| this turn)?(?<any> and (?:you may spend mana as though it were mana of any (?:color|type)|mana of any type can be spent) to cast (?:it|them|that spell|those spells))?$", Options);
        private static readonly Regex PaysLifeForIt = new Regex(@"^if you cast a spell this way, (?:(?<life>pay life equal to its mana value rather than pay(?:ing)? its mana cost)|you may spend mana as though it were mana of any (?:color|type) to cast it|mana of any type can be spent to cast it)$", Options);

        /// <summary>Different words for the same cards.</summary>
        private static readonly (Regex From, string To)[] SamePile = new[]
        {
            (@"from among (?:cards exiled this way|the exiled cards|those exiled cards|those nonland cards|the nonland cards|cards revealed this way)", "from among them"),
            (@"^(.*)\b(?:the exiled card|the nonland card they exiled|the card you exiled this way|the revealed card)\b(.*)$", "$1that card$2"),
            (@"^(.*)\bthe exiled cards\b(.*)$", "$1those cards$2"),
            (@"^(.*)\bif an? ([a-z ]+?) card (?:is|was) revealed this way\b(.*)$", "$1if it's a $2 card$3"),
            (@"^(.*)\bthe card's mana value\b(.*)$", "$1that card's mana value$2"),
            (@"^if (that card|it) is ([a-z]+), (.+)$", "if it's a $2 card, $3"),
            (@"^(.*)\bif you reveal an? ([a-z ]+?) card this way\b(.*)$", "$1if it's a $2 card$3"),
            (@"^(you may (?:cast|play)) (up to .+?|any number of .+?|an? .+?) with mana value (.+?) from among them without (.+)$", "$1 $2 from among them with mana value $3 without $4")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Regex Related = new Regex(@"^(?<noun>.+?)(?: that shares an? (?<share>creature type|card type|color) with (?<with>it|that (?:creature|permanent|card|spell)|the sacrificed (?:creature|permanent))| with (?<less>lesser|equal or lesser) mana value| (?<named>with the chosen name)| (?<kind>of the chosen kind|of the chosen type))$", Options);

        /// <summary>"Creature cards", and with what is said about another card: "a creature card that shares a creature type with it".</summary>
        private CardFilter ParsePileCards(string text)
        {
            text = Regex.Replace(text.Trim(), "^cards$", "card", Options);
            var match = Related.Match(text);
            if (!match.Success)
            {
                var noun = ParseNoun(text);
                return noun == null || !noun.IsCard || noun.HasZone ? null : noun.Filter;
            }
            var filter = Regex.IsMatch(match.Groups["noun"].Value, "^cards?$", Options) ? new CardFilter("card") : ParsePileCards(match.Groups["noun"].Value);
            if (filter == null) return null;
            var before = filter.Where;
            Func<CardInstance, EffectContext, bool> fits;
            if (match.Groups["named"].Success)
            {
                fits = (card, c) => card.IsNamed(c.ChosenType);
            }
            else if (match.Groups["kind"].Success)
            {
                if (_scope.Kinds == null) return null;
                var kinds = _scope.Kinds;
                fits = (card, c) => kinds.Any(k => k.Text == c.ChosenType && k.Matches(card, c));
            }
            else
            {
                var other = match.Groups["with"].Success && match.Groups["with"].Value.StartsWith("the", StringComparison.OrdinalIgnoreCase) ? _scope.Sacrificed : _scope.That ?? _scope.It;
                if (other == null) return null;
                if (match.Groups["less"].Success)
                {
                    var most = match.Groups["less"].Value.StartsWith("equal", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                    fits = (card, c) => other.Recall(c).Any(o => card.ManaValue <= c.Remember(o).ManaValue - most);
                }
                else
                {
                    var share = match.Groups["share"].Value.ToLowerInvariant();
                    fits = (card, c) => other.Recall(c).Any(o => LibraryPiles.Share(card.Effective, c.Remember(o).Looks, share));
                }
            }
            filter.Where = (card, c) => before?.Invoke(card, c) != false && fits(card, c);
            return filter;
        }

        /// <summary>"A creature card and/or a land card", "an Angel card, a Demon card, and/or a Dragon card", "up to two land cards", "all Elf cards".</summary>
        private (CardFilter, Amount)[] ParsePileKinds(string text, out bool isOptional)
        {
            isOptional = false;
            var found = new List<(CardFilter, Amount)>();
            foreach (var part in Regex.Split(text, @",? and/or (?=an? )|, (?=an? )| and (?=an? |up to )", Options))
            {
                var match = Regex.Match(part.Trim(), $@"^(?:(?<any>any number of)|(?<all>all)|(?<upto>up to )?(?<n>{Number})) (?<what>.+)$", Options);
                var filter = match.Success ? ParsePileCards(match.Groups["what"].Value) : null;
                var count = filter == null ? null : match.Groups["any"].Success ? (Amount)int.MaxValue : match.Groups["n"].Success ? ParseNumber(match.Groups["n"].Value) : null;
                if (filter == null || (count == null && !match.Groups["all"].Success)) return null;
                isOptional |= match.Groups["any"].Success || match.Groups["upto"].Success;
                found.Add((filter, count));
            }
            return found.ToArray();
        }

        private static PilePlace ParsePlace(string text, bool isByOwner = false)
        {
            text = text.ToLowerInvariant();
            if (text.StartsWith("onto", StringComparison.Ordinal))
            {
                var counter = Regex.Match(text, " with an? (?<type>[^ ]+) counter on it$");
                return new PilePlace
                {
                    Zone = ZoneType.Battlefield, IsTapped = text.Contains(" tapped"), IsAttacking = text.Contains(" attacking"),
                    IsYours = !text.Contains("owner's control") && (!isByOwner || text.Contains("under your control")), Counter = counter.Success ? counter.Groups["type"].Value : null
                };
            }
            if (text.Contains("hand")) return new PilePlace { Zone = ZoneType.Hand };
            if (text.Contains("graveyard")) return new PilePlace { Zone = ZoneType.Graveyard };
            if (text.StartsWith("into", StringComparison.Ordinal)) return new PilePlace { Zone = ZoneType.Library, IsShuffled = true };
            return new PilePlace { Zone = ZoneType.Library, IsOnTop = !text.Contains("bottom"), IsRandom = text.Contains("random") };
        }

        // ---------------------------------------------------------------- Sentences

        /// <summary>The sentence that begins it, as something that <see cref="_who"/> does.</summary>
        private static readonly Rule[] PileRules =
        {
            new Rule(@"(?<all>(?:look at|reveal|exile)s? (?:the top|(?:(?:that many|X) )?cards from the top) .+)", (p, m) => p.OpensPile(m.Groups["all"].Value)),
            // "That player puts that card onto the battlefield": it is under that player's control.
            new Rule(@"(?<all>(?:put|shuffle)s? .+)", (p, m) => p.IsYou || !p._scope.HasPile ? null : p.ParsePileMove(m.Groups["all"].Value, isByOwner: true))
        };

        private Effect OpensPile(string text)
        {
            text = Regex.Replace(text, "^(look|reveal|exile)s ", "$1 ", Options);
            text = Regex.Replace(text, "^(look at|reveal|exile) (that many|X) cards from the top of ", "$1 the top $2 cards of ", Options);
            var match = PileOpens.Match(text);
            var isUntil = !match.Success;
            if (isUntil) match = PileUntil.Match(text);
            if (!match.Success) return null;
            var whose = match.Groups["whose"].Value.ToLowerInvariant();
            var who = whose == "your" ? _who : whose == "their" || whose == "the" || whose == "that" ? (IsYou ? ParsePlayers("that player") : _who) : ParsePlayers(whose.Replace("'s", ""));
            var filter = isUntil ? ParsePileCards(match.Groups["what"].Value) : null;
            var n = match.Groups["n"].Value;
            var count = n.Length == 0 ? 1 : n.EndsWith("plus one", StringComparison.OrdinalIgnoreCase) ? ParseNumber("X")?.Plus(1) : ParseNumber(n);
            // "Exile all creatures you control, then reveal cards until you reveal that many creature cards."
            if (count == null && n.Equals("that many", StringComparison.OrdinalIgnoreCase)) count = _scope.ThatMuch ?? (ParseThisWayAmount("cards exiled this way") == null ? null : new Amount("that many", c => c.CountExiled()));
            if (who == null || count == null || (isUntil && filter == null)) return null;
            var how = match.Groups["how"].Value.ToLowerInvariant();
            _scope.Mention(CardSet.Selected);
            if (who.Text != PlayerSet.You.Text) _scope.ThatPlayer = who;
            _scope.HasPile = true;
            return new OpenPile(who, how == "exile" ? match.Groups["hidden"].Success ? PileSight.ExileFaceDown : PileSight.Exile : how == "reveal" ? PileSight.Reveal : PileSight.LookAt, count) { Until = filter };
        }

        private Effect OfPile(Effect effect)
        {
            _scope.HasPile = true;
            _scope.Mention(CardSet.Selected);
            _scope.ThatMuch = Amount.ThatMany;
            return effect;
        }

        private Effect ParseShuffled(string text)
        {
            var match = Regex.Match(text, "^shuffle your library, then (?<then>(?:reveal|exile) cards from the top of )it (?<rest>until .+)$", Options);
            var open = match.Success ? OpensPile($"{match.Groups["then"].Value}your library {match.Groups["rest"].Value}") : null;
            return open == null ? null : new Sequence(new ShuffleLibrary(PlayerSet.You), open);
        }

        private static readonly Rule[] LibraryPassages =
        {
            new Rule(@"(?<all>.*\brepeat this process\.)(?<rest>.*)", (p, m) =>
            {
                if (p._scope.CanRepeat) return null;
                p._scope.CanRepeat = true;
                var once = p.ParseEffect(m.Groups["all"].Value);
                p._scope.CanRepeat = false;
                return once == null ? null : p.Then(m, new RepeatProcess(once));
            }),
            new Rule(@"Put one of (?:them|those cards) into your hand, one on top of your library, and one on the bottom of your library\.(?<rest>.*)", (p, m) =>
            {
                Effect Take(string to) => new TakeFromPile(ParsePlace(to), (new CardFilter("card"), 1));
                return !p._scope.HasPile ? null : p.Then(m, new Sequence(Take("into your hand"), Take("on top of your library"), Take("on the bottom of your library")));
            }),
            // Two kinds with a place of their own.
            new Rule($@"You may put (?<one>[^.]+?) {FromThem} (?<to1>{Place}) and (?<two>[^.]+?) {FromThem} (?<to2>{Place})\.(?<rest>.*)", (p, m) =>
            {
                if (!p._scope.HasPile) return null;
                var (one, two) = (p.ParsePileKinds(m.Groups["one"].Value, out _), p.ParsePileKinds(m.Groups["two"].Value, out _));
                return one == null || two == null ? null : p.Then(m, new Sequence(new TakeFromPile(ParsePlace(m.Groups["to1"].Value), one) { IsOptional = true }, new TakeFromPile(ParsePlace(m.Groups["to2"].Value), two) { IsOptional = true }));
            })
        };

        private Effect ParsePileClause(string text)
        {
            if (Regex.Match(text, "^choose (?<one>[a-z]+) or (?<two>[a-z]+)$", Options) is var kinds && kinds.Success)
            {
                var both = new[] { kinds.Groups["one"].Value, kinds.Groups["two"].Value }.Select(k => (Name: k.ToLowerInvariant(), Filter: ParseNoun(k + " card")?.Filter)).ToArray();
                if (both.Any(k => k.Filter == null)) return null;
                _scope.Kinds = both.Select(k => new CardFilter(k.Name) { Where = (card, c) => k.Filter.Matches(card, c) }).ToArray();
                return new Script(c => LibraryPiles.ChooseKind(c, both.Select(k => k.Name).ToArray()));
            }
            if (PaysLifeForIt.Match(text) is var pays && pays.Success)
            {
                if (_scope.Permission == null) return null;
                if (pays.Groups["life"].Success) _scope.Permission.PaysLifeInstead = true;
                else _scope.Permission.Spends = FindManaUse(text);
                return new Nothing();
            }
            if (text.Equals("repeat this process", StringComparison.OrdinalIgnoreCase)) return _scope.CanRepeat ? new Act(c => c.Repeats = true) : null;
            if (!_scope.HasPile) return ParseShuffled(text);
            if (ParsePileMove(text, false) is Effect move) return move;
            Match match;
            if (PileChoose.IsMatch(text))
            {
                _scope.Mention(CardSet.Selected);
                return new TakeFromPile(null, (new CardFilter("card"), 1));
            }
            match = PileEachKind.Match(text);
            if (match.Success)
            {
                _scope.Mention(CardSet.Selected);
                var isMay = match.Groups["may"].Success;
                if (isMay != text.EndsWith("into your hand", StringComparison.OrdinalIgnoreCase)) return null;
                return new TakeFromPile(isMay ? new PilePlace { Zone = ZoneType.Hand } : null, isMay ? LibraryPiles.EachType : LibraryPiles.EachColorPair) { IsOptional = isMay };
            }
            match = PileIfNot.Match(text);
            if (match.Success)
            {
                var then = ParseClause(match.Groups["then"].Value);
                return then == null ? null : new Conditional(new Condition("nothing was done with it", c => c.Selected.Any(id => c.Pile?.IsUntouched(id) == true) || c.Selected.Count == 0), then);
            }
            match = Regex.Match(text, "^(?:then )?if you do, (?<then>.+)$", Options);
            if (match.Success)
            {
                // "Look at the top seven cards. Then you may sacrifice a creature. If you do, ...": it is not about the cards of the library.
                var isSacrifice = _scope.It?.Text == CardSet.Sacrificed.Text;
                var then = ParseClause(match.Groups["then"].Value);
                if (then != null && isSacrifice) return new Conditional(new Condition("something was sacrificed", c => c.Paid.Any(p => p.Kind == CostKind.Sacrifice)), then);
                return then == null ? null : new Conditional(new Condition("something was done with it", c => c.Selected.Any(id => c.Pile != null && !c.Pile.IsUntouched(id))), then);
            }
            if (Regex.IsMatch(text, "^(?:it|that card) becomes plotted$", Options))
            {
                return new AllowPlaying(CardSet.Selected, Duration.Permanent) { Who = PlayerSet.OwnerOf(CardSet.Selected), OnlySpells = true, IsForLaterTurns = true, IsFree = true, IsSorcerySpeed = true, Name = "Plot" };
            }
            match = PileCastIf.Match(text);
            if (match.Success)
            {
                var most = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value) : match.Groups["lesser"].Success ? Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1) : match.Groups["what"].Success ? ParseExpression(match.Groups["what"].Value)?.Plus(match.Groups["equal"].Success ? 0 : -1) : null;
                if (most == null && !match.Groups["odd"].Success) return null;
                if (!(ParseFreeCast(match.Groups["rest"].Value) is CastNow cast)) return null;
                if (most != null) cast.MaximumManaValue = most;
                else return new Conditional(new Condition("its mana value is odd", c => c.Selected.All(id => c.State.GetCard(id).ManaValue % 2 == 1)), cast);
                return cast;
            }
            match = PileCastSome.Match(text);
            if (match.Success)
            {
                var (most, spells) = (ParseNumber(match.Groups["n"].Value), ParseSpells(match.Groups["what"].Value));
                return most == null || spells == null ? null : _scope.FreeCast = new CastNow(CardSet.Selected, spells.Value.Filter) { IsAnyNumber = true, Most = most };
            }
            match = PlayWhile.Match(text);
            if (match.Success && (match.Groups["if"].Success || match.Groups["control"].Success || match.Groups["another"].Success))
            {
                var usable = match.Groups["control"].Success ? StillYours
                    : match.Groups["another"].Success ? new Condition("nothing else was exiled with it", c => FindExiledLast(c) is int last && c.Selected.Contains(last))
                    : ParseCondition(match.Groups["if"].Value + " this turn");
                return usable == null || _isSpell ? null : _scope.Permission = new AllowPlaying(CardSet.Selected, Duration.Permanent)
                {
                    Whenever = usable == StillYours ? null : usable, AsLongAs = usable == StillYours ? usable : null, OnlySpells = match.Groups["verb"].Value.Equals("cast", StringComparison.OrdinalIgnoreCase)
                };
            }
            match = PlayIfControlled.Match(text);
            if (match.Success)
            {
                var control = ParseCondition(match.Groups["if"].Value);
                return control == null ? null : _scope.Permission = new AllowPlaying(CardSet.Selected, Duration.Permanent) { Whenever = control, OnlySpells = match.Groups["verb"].Value.Equals("cast", StringComparison.OrdinalIgnoreCase) };
            }
            match = PilePermission.Match(text);
            if (match.Success && ParsePilePermission(match) is Effect permission) return permission;
            foreach (var (from, to) in SamePile)
            {
                var other = from.Replace(text, to);
                if (other != text) return ParseClause(other);
            }
            return null;
        }

        /// <summary>Sentences that move some of the cards, or all that are left.</summary>
        private Effect ParsePileMove(string text, bool isByOwner)
        {
            var match = PileTake.Match(text);
            if (match.Success)
            {
                var does = match.Groups["does"].Value.ToLowerInvariant();
                var takes = ParsePileKinds(match.Groups["what"].Value, out var isOptional);
                // "Reveal a creature card from among them" goes nowhere, and only "choose" or "exile" do without a place.
                if (takes == null || (!match.Groups["to"].Success && does != "choose" && does != "exile")) return null;
                var total = match.Groups["total"].Success ? ParseNumber(match.Groups["max"].Value) : null;
                return TakesFromPile(match, does, new TakeFromPile(FindPlace(match, does, isByOwner), takes) { IsOptional = isOptional, TotalManaValue = total });
            }
            match = PileTakeSome.Match(text);
            if (match.Success)
            {
                var n = match.Groups["n"].Value.ToLowerInvariant();
                var count = n == "any number" ? int.MaxValue : n == "each" ? null : ParseNumber(n.Replace("up to ", ""));
                var does = match.Groups["does"].Value.ToLowerInvariant();
                if ((count == null && n != "each") || (does == "put") != match.Groups["to"].Success) return null;
                return TakesFromPile(match, does, new TakeFromPile(FindPlace(match, does, isByOwner), (new CardFilter("card"), count)) { IsOptional = n.StartsWith("up", StringComparison.Ordinal) || n.StartsWith("any", StringComparison.Ordinal) });
            }
            match = PileTakeAll.Match(text);
            if (match.Success)
            {
                var filter = ParsePileCards(match.Groups["what"].Value);
                return filter == null ? null : TakesFromPile(match, "put", new TakeFromPile(FindPlace(match, "put", isByOwner), (filter, null)));
            }
            match = PileFound.Match(text);
            if (match.Success) return TakesFromPile(match, "put", new TakeFromPile(FindPlace(match, "put", isByOwner)) { TakesFound = true });
            match = PileExileIt.Match(text);
            if (match.Success) return TakesFromPile(match, "exile", new TakeFromPile(FindPlace(match, "exile", false)) { TakesFound = true });
            match = PileRest.Match(text);
            if (match.Success)
            {
                return new PutPileAway(match.Groups["exile"].Success ? new PilePlace { Zone = ZoneType.Exile } : match.Groups["shuffle"].Success ? new PilePlace { Zone = ZoneType.Library, IsShuffled = true } : ParsePlace(match.Groups["to"].Value, isByOwner));
            }
            return null;
        }

        private static PilePlace FindPlace(Match match, string does, bool isByOwner) => match.Groups["to"].Success ? ParsePlace(match.Groups["to"].Value, isByOwner)
            : does == "exile" ? new PilePlace { Zone = ZoneType.Exile, IsFaceDown = match.Groups["hidden"].Success } : null;

        private Effect TakesFromPile(Match match, string does, TakeFromPile take)
        {
            // "Exile a card from among them onto ..." and the like are no sentences.
            if (does == "exile" && match.Groups["to"].Success) return null;
            if (match.Groups["rest"].Success) take.Rest = ParsePlace(match.Groups["rest"].Value);
            _scope.Mention(CardSet.Selected);
            _scope.ThatMuch = Amount.ThatMany;
            return take;
        }

        private Effect ParsePilePermission(Match match)
        {
            var what = match.Groups["what"].Value.ToLowerInvariant();
            var when = new[] { "until", "when", "when2" }.Select(g => match.Groups[g]).Where(g => g.Success).Select(g => g.Value.Trim().ToLowerInvariant()).ToList();
            if (when.Count != 1) return null;
            var most = Regex.IsMatch(what, "^(?:one of|an?) ") ? 1 : what.StartsWith("up to two", StringComparison.Ordinal) ? 2 : (Amount)null;
            var isSpell = what.Contains("spell");
            if (isSpell && !match.Value.Contains("from among")) return null;
            CardFilter filter = null;
            if (isSpell && !Regex.IsMatch(what, "^(?:a |any number of )?spells?$"))
            {
                filter = ParseSpells(what.Replace("any number of ", ""))?.Filter;
                if (filter == null) return null;
            }
            else if (!isSpell && what != "cards" && !Regex.IsMatch(what, "^(?:one|up to two) of ")) return null;
            var duration = when[0] == "this turn" || when[0].EndsWith("until end of turn", StringComparison.Ordinal) ? Duration.EndOfTurn
                : when[0].EndsWith("your next end step", StringComparison.Ordinal) ? Duration.UntilYourNextEndStep : when[0].Contains("end of your next turn") ? Duration.UntilEndOfYourNextTurn : Duration.UntilYourNextTurn;
            return _scope.Permission = new AllowPlaying(new CardSet("the cards that are left", c => c.Selected.Select(c.State.GetCard)), duration)
            {
                OnlySpells = match.Groups["verb"].Value.Equals("cast", StringComparison.OrdinalIgnoreCase), IsFree = match.Groups["free"].Success, Spends = FindManaUse(match.Groups["any"].Value), Spells = filter, Most = most
            };
        }

        /// <summary>The card that a permanent has exiled last.</summary>
        private static int? FindExiledLast(EffectContext c) => c.State.LinkedExiles.LastOrDefault(l => l.SourceId == c.Source.InstanceId)?.CardId;

        private static readonly Regex SeenThisWay = new Regex(@"^(?<what>[A-Za-z ]*?cards?) revealed this way$", Options);

        private Amount ParsePileAmount(string text)
        {
            var match = SeenThisWay.Match(text);
            if (!match.Success || !_scope.HasPile) return null;
            var filter = ParsePileCards(match.Groups["what"].Value);
            return filter == null ? null : new Amount(text, c => c.Pile?.All.Count(o => filter.Matches(o, c)) ?? 0);
        }
    }
}

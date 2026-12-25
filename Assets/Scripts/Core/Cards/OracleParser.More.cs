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
            new Rule(@"(?<first>(?:Destroy|Exile) [^.]+)\. For each [a-z ]+ (?:destroyed|exiled) this way, (?<then>its controller [^.]+)\.(?<rest>.*)", (p, m) =>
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
                return p.Then(m, m.Groups["may"].Success ? new OptionalMay("Destroy it?", effect) : effect);
            })),
            new Rule(@"(?<first>Destroy [^.]+)\. If that creature dies this way, its controller creates two tokens that are copies of that creature, except their power is half that creature's power and their toughness is half that creature's toughness\. Round up each time\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is DestroyPermanent destroy)) return null;
                destroy.SelectsCards = true;
                return new Sequence(destroy, new SplitInHalf(new CardSet("what died", c => c.Selected.Select(c.State.GetCard).Where(x => x.Zone == ZoneType.Graveyard || x.IsToken))));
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
                var cost = may ? p.ParseCost(m.Groups["first"].Value) : null;
                var first = cost != null ? new Nothing() : p.ParseSentence(m.Groups["first"].Value);
                if (first == null) return null;
                if (cost?.Sacrifice != null && cost.SacrificeCount == 1) p._scope.Mention(CardSet.Sacrificed);
                else if (cost != null) p._scope.Mention(null);
                var outer = p._scope;
                p._scope = outer.Copy();
                p._scope.Targets.Clear();
                // Targets of the first part cannot be mentioned by number any more.
                if (outer.Targets.Count > 0) p._scope.Mention(null);
                var then = p.ParseEffect(m.Groups["then"].Value);
                var targets = p._scope.Targets.ToArray();
                var usesX = p._scope.UsesX;
                p._scope = outer;
                p._scope.UsesX |= usesX;
                if (then == null) return null;
                var whenYouDo = new WhenYouDo("When you do, " + m.Groups["then"].Value, new Mode(m.Groups["then"].Value, then, targets));
                if (!may) return new Sequence(first, whenYouDo);
                return new OptionalMay(Capitalize(m.Groups["first"].Value.Substring(0, 1)) + m.Groups["first"].Value.Substring(1) + "?", new Sequence(first, whenYouDo)) { Cost = cost };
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
                return p.On(match, c => new AllowPlaying(c, Duration.EndOfTurn) { OnlySpells = true, ExilesAfterwards = true });
            }),
            new Rule(@"(?<first>.+?\badd\b[^.]*)\. Until end of turn, you don't lose this mana as steps and phases end\.", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is AddMana mana)) return null;
                mana.IsKept = true;
                return mana;
            })
        };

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
            new Rule("look at (?<who>target player|target opponent|that player)'s hand", (p, m) => !p.IsYou ? null : p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who ? new ShowHand(who) : null),
            new Rule("reveal (?:your|their) hand", (p, m) => new ShowHand(p._who)),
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
            new Rule(@"distribute (?<n>two|three|four|five) (?<type>[+-]1/[+-]1) counters among (?<cards>one or two target .+|one, two, or three target .+|any number of target .+)", (p, m) =>
                p.On(m, c =>
                {
                    var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                    // Nobody can target more creatures than there are counters.
                    return p._scope.Targets.Count(t => t.IsDistinct) > count ? null : new DistributeCounters(c, m.Groups["type"].Value, count);
                })),
            new Rule(@"put (?<n>#) (?<type>[+-]1/[+-]1|[a-z]+) counters? on each of (?<cards>.+)", (p, m) => p.On(m, c => p.With(m, n => new AddCounters(c, m.Groups["type"].Value, n)))),
            new Rule("for each opponent, create (?:a|one) (?<what>.+? creature token(?: with [^\"]+?)?) that's tapped and attacking that player(?: or a planeswalker they control)?", (p, m) =>
                p.ParseTokenDefinition(m.Groups["what"].Value) is Func<EffectContext, CardDefinition> token ? new CreateAttackerForEachOpponent(token(null)) : null),
            new Rule("for each (?<what>.+? you control), create a token that's a copy of (?:that [a-z]+|it)", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? new CreateTokenCopy(CardSet.All(filter), 1) : null),
            new Rule("(?<cards>~|it|target .+?) becomes? a copy of (?<of>.+?)(?:, except (?<except>.+?))?(?<eot> until end of turn)?", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                var original = cards == null ? null : p.ParseCards(m.Groups["of"].Value);
                if (original == null) return null;
                var keepsThis = m.Groups["except"].Value.Equals("it has this ability", StringComparison.OrdinalIgnoreCase);
                var changes = keepsThis ? p._scope.KeepsThisAbility = new CopyChanges() : m.Groups["except"].Success ? ParseCopyChanges(m.Groups["except"].Value) : null;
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
            new Rule("it's an enchantment", (p, m) => p._scope.It == null ? null : new ChangeUntilEot(p._scope.It, _ => new Modification { ReplacesTypes = true, AddTypes = new[] { "Enchantment" } }) { Duration = Duration.Permanent }),
            new Rule("(?<cards>.+?) loses? (?<keywords>[a-z, ]+?)(?: and can't have [a-z, ]+?)? until end of turn", (p, m) =>
            {
                var keywords = Regex.IsMatch(m.Groups["keywords"].Value, "abilities|types", Options) ? null : ParseKeywords(m.Groups["keywords"].Value);
                return keywords == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { RemoveKeywords = keywords, RemovesForGood = m.Value.Contains("can't have") }), allowGroups: true);
            }),
            new Rule("(?<cards>.+?) (?:loses?) all abilities until end of turn", (p, m) => p.On(m, c => new ChangeUntilEot(c, _ => new Modification { RemovesAbilities = true }), allowGroups: true)),
            new Rule("(?<cards>.+? your opponents control|target .+?|that creature|it) attacks? (?:this turn|this combat) if able", (p, m) =>
                p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = new[] { Keyword.MustAttack } }), allowGroups: true)),
            new Rule("(?<cards>.+? your opponents control) attack each combat if able and attack a player other than you if able until your next turn", (p, m) => p.On(m, c => new Goad(c), allowGroups: true)),
            new Rule("(?<cards>.+?) gains? (?<keywords>[a-z, ]+?),? and \"(?<quoted>[^\"]+)\" until end of turn", (p, m) =>
            {
                var (keywords, abilities) = (ParseKeywords(m.Groups["keywords"].Value), ParseQuoted(m.Groups["quoted"].Value));
                return keywords == null || abilities == null ? null : p.On(m, c => new ChangeUntilEot(c, _ => new Modification { Keywords = keywords, Abilities = abilities }), allowGroups: true);
            }),
            new Rule("put your commander into your hand from the command zone", (p, m) => new MoveToZone(new CardSet("your commander", c => c.Controller.GetZone(ZoneType.Command).Where(x => x.IsCommander).Take(1)), ZoneType.Hand)),
            new Rule("copy (?:~|this spell)(?<times> twice)?(?:(?:\\.| and) (?:you )?may choose (?:a )?new targets? for the cop(?:y|ies))?", (p, m) =>
                !p._isSpell ? null : new CopyOnStack(c => c.Item, m.Groups["times"].Success ? 2 : 1) { MayChooseTargets = m.Value.Contains("choose") })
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
            var keywords = m.Groups["keywords"].Success ? ParseKeywords(m.Groups["keywords"].Value) : new string[0];
            var (power, toughness) = (ParseNumber(m.Groups["p"].Value), ParseNumber(m.Groups["t"].Value));
            if (keywords == null || power == null || toughness == null) return null;
            // Without "it's still a land", or being an artifact creature, it would stop being what it was. No card with this wording means that.
            return On(m, c => new ChangeUntilEot(c, x => new Modification
            {
                AddTypes = types, SetColors = colors.Count > 0 ? colors : null, Keywords = keywords, SetPower = power.Evaluate(x), SetToughness = toughness.Evaluate(x)
            }), allowGroups: true);
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex TappedForMana = new Regex(@"^(?:(?<who>you tap|a player taps) (?<cards>.+?)|(?<cards>.+?) is tapped) for mana$", Options);
        private static readonly Regex PlaysLand = new Regex("^(?<who>you|an opponent|a player) plays? a land$", Options);
        private static readonly Regex Searches = new Regex("^(?<who>you|an opponent|a player) search(?:es)? (?:your|their) library$", Options);
        private static readonly Regex ToGraveyard = new Regex("^(?<group>one or more|an?) (?<cards>(?:[a-z]+ )?cards?) (?:is|are) put into (?<who>your|an opponent's|a) graveyard from anywhere(?<except> other than the battlefield)?$", Options);
        private static readonly Regex FromGraveyard = new Regex("^(?<group>one or more|an?) (?<cards>(?:[a-z]+ )?cards?) leaves? (?<who>your|an opponent's|a) graveyard$", Options);

        private List<TriggerCondition> ParseRareEvent(string text)
        {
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

            if (Regex.IsMatch(text, "^you create or sacrifice a token$", Options))
            {
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.TokenCreated) { Player = Side.You },
                    new TriggerCondition(TriggerType.Sacrificed, TriggerSubject.Matching, new CardFilter("tokens") { Where = (card, _) => card.IsToken }) { Player = Side.You }
                };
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
            new StaticRule(@"Whenever (?<who>you tap|a player taps) (?<what>an? [a-z ]+?) for (?:mana|(?<only>\{C\})), (?:that player adds?|add) (?:an additional (?<mana>MANA)|(?<same>one mana of any type that (?:land|permanent|creature|artifact) produced)|one mana of any type (?<same>that [a-z]+ produced))", (p, m) =>
            {
                var cards = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                if (cards == null) return null;
                var rule = p.CreateExtraMana(m, cards, ParseSide(m.Groups["who"].Value));
                if (rule != null && m.Groups["only"].Success) rule.OnlyFor = ManaType.C;
                return Only(m, rule);
            }),
            new StaticRule(@"If you tap a permanent for mana, it produces (?<n>twice|three times) as much of that mana instead", (p, m) => Only(m,
                new RuleChange(RuleType.ExtraMana) { Player = Side.You, Cards = new CardFilter("permanents"), Times = m.Groups["n"].Value.StartsWith("tw", StringComparison.OrdinalIgnoreCase) ? 2 : 3 })),

            // Playing cards from other places.
            new StaticRule(@"Each (?<what>[a-z ]+?) card in your graveyard has escape\. The escape cost is equal to the card's mana cost plus exile (?<n>three) other cards from your graveyard", (p, m) =>
                Only(m, p.CreateGraveyardRule(m, new Cost { GraveyardExileCount = 3, GraveyardExile = new CardFilter("cards") }, exiles: false))),
            new StaticRule(@"(?:Each )?(?<what>[a-z ]+?) cards? in your graveyard (?:has|have) retrace", (p, m) =>
                Only(m, p.CreateGraveyardRule(m, new Cost { DiscardCount = 1, Discard = new CardFilter("land card", "Land") }, exiles: false))),
            new StaticRule(@"Each (?<what>[a-z ]+?) card in your graveyard (?:has|gains) flashback\. The flashback cost is equal to its mana cost", (p, m) => Only(m, p.CreateGraveyardRule(m, null, exiles: true))),
            new StaticRule(@"You may cast (?<what>spells|[a-z ,]+? spells) from your hand without paying their mana costs", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                return spells == null ? null : Only(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Hand, ForSpells = true, IsFree = true, Cards = spells.Value.Filter });
            }),

            new StaticRule(@"If you would draw a card while your library has no cards in it, you win the game instead", (p, m) => Only(m, new RuleChange(RuleType.WinsInsteadOfDrawing) { Player = Side.You })),
            new StaticRule(@"You gain (?<keyword>protection from everything)", (p, m) => Only(m, new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = Keyword.ProtectionFrom + "everything" })),

            // Replacements.
            new StaticRule(@"If you would draw a card except the first one you draw in each of your draw steps, draw two cards instead", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.Draw) { Player = Side.You, Times = 2, ExceptFirstInDrawStep = true } }
            }),
            new StaticRule(@"If (?:an effect would put one or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead|you would put one or more counters on a permanent(?: or player)?, put twice that many of each of those kinds of counters on that permanent(?: or player)? instead)", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.PlaceCounters) { Cards = new CardFilter("permanents you control") { Side = Side.You }, Times = 2 } }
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
            new StaticRule(@"If (?:(?<cast>(?:you )?casting or copying an instant or sorcery spell|you casting a spell)|an? (?<what>.+?) (?<event>entering|dying|attacking)) causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time", (p, m) =>
            {
                TriggerType cause;
                CardFilter by;
                if (m.Groups["cast"].Success)
                {
                    // Copying is another event, which only one of the two would find.
                    return null;
                }
                else
                {
                    by = p.ParsePermanents(m.Groups["what"].Value);
                    cause = m.Groups["event"].Value == "entering" ? TriggerType.EntersBattlefield : m.Groups["event"].Value == "dying" ? TriggerType.Dies : TriggerType.Attacks;
                }
                return by == null ? null : new[]
                {
                    new StaticAbility(m.Value) { Replacement = new ReplacementEffect(ReplacementType.TriggersAgain) { Cards = new CardFilter("permanents you control") { Side = Side.You }, Cause = cause, CausedBy = by } }
                };
            })
        };

        private RuleChange CreateExtraMana(Match m, CardFilter cards, Side who) => new RuleChange(RuleType.ExtraMana)
        {
            Player = who, Cards = cards, AddsMana = m.Groups["mana"].Success ? ParseMana(m.Groups["mana"].Value) : null,
            AddsAnyColor = m.Groups["any"].Success, AddsChosenColor = m.Groups["chosen"].Success, AddsSameMana = m.Groups["same"].Success
        };

        private RuleChange CreateGraveyardRule(Match m, Cost extra, bool exiles)
        {
            var noun = ParseNoun(m.Groups["what"].Value + " card");
            if (noun == null || !noun.IsCard || noun.HasZone) return null;
            return new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = noun.Filter, Extra = extra, ExilesAfterwards = exiles };
        }
    }
}

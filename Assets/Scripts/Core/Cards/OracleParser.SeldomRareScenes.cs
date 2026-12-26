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
    // What the cards in OracleParser.SeldomRare.cs do, in one sentence or in several.
    internal sealed partial class OracleParser
    {
        /// <summary>Reads a part in which X stands for something that is said here, so that nobody is asked for it.</summary>
        private T WithX<T>(Amount x, Func<T> read)
        {
            var before = (_scope.X, _scope.UsesX);
            _scope.X = x;
            var result = read();
            (_scope.X, _scope.UsesX) = before;
            return result;
        }

        private static readonly Rule[] OddSentences =
        {
            // Assimilation Aegis
            new Rule("for as long as ~ remains attached to it, that creature becomes a copy of a creature card exiled with (?:~|it)", (p, m) => new Script(SeldomLast.CopyWhileAttached)),
            // Koh, the Face Stealer
            new Rule("choose a creature card exiled with ~", (p, m) => new Script(SeldomLast.ChooseExiled)),
            new Rule("(?<cards>it|that creature) gains ~'s other abilities", (p, m) => p.On(m, cards => new Act(c => SeldomRare.HandOnAbilities(c, cards)))),
            new Rule("for as long as (?:it|that card) remains exiled, (?<cards>it|that card) has \"You may cast (?:~|this card) from exile(?: as long as (?<if>[^\"]+?))?\\.\"", (p, m) =>
            {
                var condition = m.Groups["if"].Success ? p.ParseCondition(m.Groups["if"].Value) : null;
                return m.Groups["if"].Success && condition == null ? null : p.On(m, cards => new Act(c => SeldomRare.LetOwnersCast(c, cards, condition)));
            }),
            // Mana abilities are activated abilities as well.
            new Rule("(?<first>this turn, )?(?<who>that player|target player|target opponent) can't cast spells or activate abilities(?<open> and plays with their hand revealed)?(?<last> this turn)?", (p, m) =>
                m.Groups["first"].Success == m.Groups["last"].Success || !(p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who) ? null
                    : new Act(c => SeldomRare.Silence(c, who, m.Value, m.Groups["open"].Success))),
            new Rule("you may play lands and cast spells from that player's hand this turn", (p, m) => !(p.ParsePlayers("that player") is PlayerSet who) ? null : new Act(c => SeldomRare.ShareHand(c, who, m.Value))),
            new Rule("you may reselect which player ~ is attacking", (p, m) => new Script(c => LastTextScripts.Reselect(c, CardSet.Source, onlyPlayers: true))),
            new Rule(@"~ gains your choice of (?<one>[a-z ]+?) or (?<two>[a-z ]+?) at random until end of turn", (p, m) =>
            {
                var keywords = new[] { "one", "two" }.Select(g => ParseKeywords(m.Groups[g].Value)).ToList();
                if (keywords.Any(k => k == null || k.Length != 1)) return null;
                return new Script(c => new GrantKeywordUntilEot(CardSet.Source, keywords[c.State.Random.Next(2)][0]).Run(c));
            }),
            new Rule("if that spell would be put into a graveyard, put it on the bottom of its owner's library instead", (p, m) =>
            {
                if (p._scope.Permission != null) p._scope.Permission.GoesUnderLibrary = true;
                else if (p._scope.FreeCast != null) p._scope.FreeCast.GoesUnderLibrary = true;
                else return null;
                return new Nothing();
            }),
            new Rule("exile (?:that card|it) with an? (?<type>[a-z]+) counter on it instead of putting it into your graveyard as it resolves", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return !p._scope.IsAboutCastSpell ? null : new Act(c => SeldomRare.EndDifferently(c, new SpellEnd { OnlyOwn = true, CounterType = type }));
            }),
            new Rule("you may exile (?:that spell|it) instead of putting it into its owner's graveyard as it resolves", (p, m) => !p._scope.IsAboutCastSpell ? null
                : new Act(c => SeldomRare.EndDifferently(c, new SpellEnd { AskedPlayerId = c.ControllerId, With = c.Item.SourceSnapshot }))),
            // Volo, Itinerant Scholar
            new Rule("note one of its creature types that hasn't been noted for ~", (p, m) => p._scope.It is CardSet it ? new Script(c => SeldomLast.NoteType(c, it)) : null),
            new Rule("draw a card for each creature type noted for (?<cards>target .+)", (p, m) =>
                p.On(m, cards => new DrawCards(PlayerSet.You, new Amount("the noted creature types", c => cards.Find(c).Sum(o => o.NotedWords.Count))))),
            new Rule("lock or unlock a door of (?<cards>target .+)", (p, m) => p.On(m, rooms => new Script(c => SeldomRare.TurnKey(c, rooms)))),
            new Rule("exile (?<n>#) cards? from the bottom of your library", (p, m) =>
            {
                var count = p.ParseNumber(m.Groups["n"].Value);
                if (count == null) return null;
                p._scope.Mention(CardSet.Selected);
                p._scope.HasPile = true;
                return new ExileTop(PlayerSet.You, count) { FromBottom = true };
            }),
            new Rule(@"you and each opponent who voted for a choice you voted for may scry (?<n>\d+)", (p, m) => new Script(c => SeldomRare.ScryWithAllies(c, int.Parse(m.Groups["n"].Value)))),
            new Rule("(?<first>until your next turn, )?(?<cards>target .+?) becomes a copy of target (?<what>(?:[a-z]+ )*?card) in exile with an? (?<type>[a-z]+) counter on it(?<last> until your next turn)?", (p, m) =>
            {
                var (filter, type) = (p.ParsePileCards(m.Groups["what"].Value), m.Groups["type"].Value.ToLowerInvariant());
                if (filter == null || m.Groups["first"].Success == m.Groups["last"].Success || !(p.ParseCards(m.Groups["cards"].Value) is CardSet cards)) return null;
                var text = $"{m.Groups["what"].Value} in exile with {Wording.One(type + " counter")} on it";
                p._scope.Targets.Add(new TargetSpec("target " + text, new CardFilter(text) { Where = (card, c) => !card.IsHidden && filter.Matches(card, c) && card.GetCounters(type) > 0 }, ZoneType.Exile));
                return new BecomeCopy(cards, CardSet.Target(p._scope.Targets.Count - 1), null, false) { Lasts = Duration.UntilYourNextTurn };
            })
        };

        private static readonly Rule[] OddPassages =
        {
            // Garth One-Eye
            new Rule("Choose a card name that hasn't been chosen from among (?<names>[^.]+)\\. Create a copy of the card with the chosen name\\. You may cast the copy\\.(?: (?<rest>.+))?", (p, m) =>
            {
                var cards = Regex.Split(m.Groups["names"].Value, ", and |, ", Options).Select(Tokens.FindCopiedCard).ToList();
                return cards.Contains(null) ? null : p.Then(m, new Script(c => SeldomLast.CastByName(c, cards)));
            }),
            // Abstract Performance
            new Rule("Exile the top (?<n>#) cards of your library in a face-down pile, then exile the top \\k<n> cards of your library in a face-up pile\\. An opponent chooses one of those piles\\. Put that pile into your graveyard\\. Look at the cards in the other pile\\.(?: (?<rest>.+))?", (p, m) => p.With(m, n =>
            {
                p._scope.Mention(CardSet.Selected);
                p._scope.HasPile = true;
                return p.Then(m, new Script(c => SeldomLast.LoseOnePile(c, n.Evaluate(c))));
            })),
            // Elrond of the White Council
            new Rule("For each (?<vote>[a-z]+) vote, the voter chooses an? (?<what>[a-z]+) they control\\. You gain control of each \\k<what> chosen this way, and they gain \"(?<quote>[^\"]+)\"(?: (?<then>.+))?", (p, m) =>
            {
                var (vote, what, given) = (p.FindVote(m.Groups["vote"].Value), p.ParsePermanents(m.Groups["what"].Value), ParseQuoted(m.Groups["quote"].Value));
                if (vote < 0 || what == null || given == null) return null;
                var take = new Script(c => SeldomLast.TakeVoted(c, vote, what, given));
                if (!m.Groups["then"].Success) return take;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(take, then);
            }),
            new Rule(@"That player exiles the top card of their library\. If it's a land card, the player puts it onto the battlefield\. Otherwise, the player casts it without paying its mana cost if able\.",
                (p, m) => p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomLine.PlayFromTop(c, who)) : null),
            // Bronzehide Lion, Harold and Bob
            new Rule("Return (?:it|~) to the battlefield\\. It's an Aura enchantment with enchant (?<what>[^\"]+?) and \"(?<quote>.+?)[,.]?\"(?:,? and it| ~) loses all other abilities\\.", (p, m) =>
            {
                var hosts = p.ParsePermanents(m.Groups["what"].Value);
                var given = ParseQuoted(Regex.Replace(m.Groups["quote"].Value, "'(\\{T\\}.+?)'?$", "\"$1\"") + ".");
                return hosts == null || given == null ? null : new Script(c => SeldomRare.ReturnAsAura(c, new TargetSpec("something to enchant", hosts), given));
            }),
            // Etrata, for face-down creatures
            new Rule(@"Turn ~ face up\. If you can't, exile it, then you may cast the exiled card without paying its mana cost\.", (p, m) => new Script(SeldomRare.TurnUpOrCast)),
            new Rule(@"You may copy it\. If you do, those spells gain (?<keyword>wither|deathtouch|lifelink|infect)\. You may choose new targets for the copy\.", (p, m) => !p._scope.IsAboutCastSpell ? null
                : new Script(c => SeldomRare.CopyAndGive(c, Capitalize(m.Groups["keyword"].Value), those => Fixed(those, "those spells")))),
            new Rule(@"Exile (?<cards>it|~) face down\. It becomes foretold\.", (p, m) => p.On(m, cards => new Act(c => SeldomRare.BecomeForetold(c, cards)))),
            // Channel
            new Rule(@"Until end of turn, any time you could activate a mana ability, you may pay (?<n>\d+) life\. If you do, add (?<mana>(?:\{[WUBRGC]\})+)\.", (p, m) =>
            {
                var may = CreateEmblemOf($"Pay {m.Groups["n"].Value} life: Add {m.Groups["mana"].Value}.", p._name);
                return may == null ? null : new Act(c => c.Game.CreateEmblem(c.ControllerId, may, onlyThisTurn: true));
            }),
            new Rule(@"You may cast (?<what>target [^.]*?card from your graveyard) without paying its mana cost\. If an instant or sorcery spell cast this way would be put into your graveyard, exile it instead\.", (p, m) =>
                p.ParseCards(m.Groups["what"].Value) is CardSet cards ? new CastNow(cards) { ExilesWhich = o => o.Face.HasType("Instant") || o.Face.HasType("Sorcery") } : null),
            new Rule(@"(?<first>Choose (?<n>two|three) target creatures\..+?)(?<add>After this main phase, there is an additional combat phase)\. Only the chosen creatures can attack during that combat phase\.", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                var (first, add) = (p.ParseEffect(m.Groups["first"].Value.Trim()), p.ParseSentence(m.Groups["add"].Value));
                var count = WordIn(m, "n");
                return first == null || add == null || p._scope.Targets.Count != index + count ? null
                    : new Sequence(first, new Act(c => SeldomRare.AddCombatForChosen(c, add, TargetRange(index, count))));
            }),
            new Rule(@"Choose target (?<what>[^.,]+?) you own\. If ~ was kicked, instead choose any number of target [^.,]+? you own\. Return each chosen [a-z]+ to your hand\. (?<when>At the beginning of [^,.]+), create an? (?<token>[^.]+? token)(?<with> with [^.]+?)? for each [a-z]+ returned to your hand this way\.", (p, m) =>
            {
                var (noun, same) = (p.ParsePermanents(m.Groups["what"].Value + " you own"), p.ParsePermanents(m.Groups["what"].Value + " you own"));
                if (noun == null) return null;
                // One target, or as many as the player wants. How it was cast decides which of them there are.
                p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value} you own", noun) { IsOptional = true, NeedsX = 1, Number = new Amount("one", c => Condition.WasKicked.IsMet(c) ? 0 : 1) });
                // They have a filter of their own, because the first target is none of them.
                for (var i = 0; i < MaximumTargets; i++)
                {
                    p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value} you own", same)
                    {
                        IsOptional = true, IsDistinct = true, DistinctFrom = 1, CanStop = true, NeedsX = i + 1, Number = new Amount("any number", c => Condition.WasKicked.IsMet(c) ? MaximumTargets : 0)
                    });
                }
                var targets = p._scope.Targets.Count;
                var later = p.WithX(new Amount("the number of cards returned this way", c => c.ChosenNumber),
                    () => p.ParseSentence($"{m.Groups["when"].Value}, create X {m.Groups["token"].Value}s{m.Groups["with"].Value}"));
                return later == null || p._scope.Targets.Count != targets ? null : new Script(c => SeldomRare.ReturnAndCount(c, TargetRange(0, targets), later));
            }),
            new Rule(@"Target opponent exiles cards from the top of their library until they exile an? (?<what>[^.]+? card)\. You may cast that card without paying its mana cost\. If you cast an? (?<kind>[a-z]+) spell this way, it gains (?<keyword>[a-z]+) and ""(?<quote>[^""]+)""", (p, m) =>
            {
                var (wanted, kind) = (p.ParsePileCards(m.Groups["what"].Value), p.ParsePileCards(m.Groups["kind"].Value + " card"));
                var (keywords, given) = (ParseKeywords(m.Groups["keyword"].Value), ParseQuoted(m.Groups["quote"].Value));
                if (wanted == null || kind == null || keywords == null || given == null) return null;
                p._scope.Targets.Add(new TargetSpec("target opponent", null) { Players = Side.Opponent });
                var gift = new ManaGift { Spells = kind, Change = new Modification { Keywords = keywords, Abilities = given } };
                return new Script(c => SeldomRare.CastFromTheirs(c, wanted, gift));
            }),
            new Rule(@"You may choose X and sacrifice X (?<what>[A-Z][a-z]+)s\. When you do, (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value + " you control");
                var then = filter == null ? null : p.WithX(Amount.ThatMany, () => p.ParseWhenYouDo(m.Groups["then"].Value));
                return then == null ? null : new Script(c => SeldomRare.SacrificeX(c, filter, then));
            }),
            new Rule(@"(?<first>Each [^.]+? you control gains all activated abilities of (?<of>target [^.]+?) until end of turn)\. You may spend (?<color>white|blue|black|red|green) mana as though it were mana of any color to activate those abilities\.", (p, m) =>
            {
                var target = p._scope.Targets.Count;
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (first == null || p._scope.Targets.Count != target + 1) return null;
                var color = ParseColor(m.Groups["color"].Value).Value;
                return new Sequence(first, new Act(c =>
                {
                    var abilities = CardSet.Target(target).Find(c).SelectMany(o => o.Effective.Activated).ToList();
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = Side.You, ForAbilities = true, SpendsOnly = color, OnlyAbilities = abilities.Contains }
                    }, Duration.EndOfTurn);
                }));
            })
        };
    }
}

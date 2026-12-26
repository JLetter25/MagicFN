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
    // Sentences of cards that are seldom played, sorted by what they do: copies, returning, casting, counters, and damage.
    internal sealed partial class OracleParser
    {
        private Effect ParseSeldomTable(string text)
        {
            foreach (var rule in SeldomSentences.Concat(SeldomDeeds).Concat(SeldomTwists).Concat(SeldomSteps).Concat(SeldomLineRules).Concat(SeldomOffers).Concat(SeldomRests).Concat(SeldomEndRules).Concat(OwnSentences).Concat(OddSentences))
            {
                if (Try(() => rule.Apply(this, text)) is Effect effect) return effect;
            }
            return null;
        }

        /// <summary>"The spell" of an ability that triggers when something is cast, also when that is the card itself.</summary>
        private static readonly Regex EachTimeCast = new Regex("^(?:time you've cast your commander from the command zone this game|time you have cast your commander from the command zone this game)$", Options);

        private Amount ParseCopyCount(string text)
        {
            if (EachTimeCast.IsMatch(text)) return new Amount("the casts of your commander", c => c.Controller.CommanderTaxByCardId.Values.Sum() / GameEngine.CommanderTaxStep);
            if (Regex.IsMatch(text, "^(?:other )?spell cast before it this turn$", Options)) return SpellsBefore;
            if (Regex.IsMatch(text, "^permanent put into a graveyard from the battlefield this turn$", Options))
            {
                return new Amount("the permanents put into graveyards", c => c.State.History.Count(e => e.Type == TriggerType.PutIntoGraveyard && e.CameFrom == ZoneType.Battlefield));
            }
            return ParseCount(text);
        }

        /// <summary>The tokens, or whatever the sentence before was about.</summary>
        private CardSet FindThose(string what)
        {
            what = what.ToLowerInvariant();
            if (what.Contains("token")) return CardSet.Selected;
            return what.StartsWith("the", StringComparison.Ordinal) || what.StartsWith("those", StringComparison.Ordinal) ? _scope.Those ?? _scope.It ?? _scope.That : FindMeant(what);
        }

        private static readonly Rule[] SeldomSentences =
        {
            // ------------------------------------------------------------ Copies

            new Rule(@"(?<may>you may )?copy (?:it|~|that spell)(?: (?<twice>twice)| for each (?<each>[^.]+?))?(?<new>(?: and|,)(?: you)? may choose (?:new targets|a new target) for the cop(?:y|ies))?", (p, m) =>
            {
                var isOwn = p._isSpell && p._scope.It?.Text == CardSet.Source.Text;
                if (!isOwn && (!p._scope.IsAboutCastSpell || p._scope.It?.Text != CardSet.TriggerCard.Text)) return null;
                var count = m.Groups["twice"].Success ? 2 : m.Groups["each"].Success ? p.ParseCopyCount(m.Groups["each"].Value) : (Amount)1;
                if (count == null) return null;
                p._scope.Copied = new CopyOnStack(StackTargets.OfTrigger, count) { MayChooseTargets = m.Groups["new"].Success };
                return m.Groups["may"].Success ? new OptionalMay("Copy it?", p._scope.Copied) : (Effect)p._scope.Copied;
            }),
            // "For each artifact you control, create a token that's a copy of it."
            new Rule(@"for each (?:(?<those>of (?:those [a-z]+|them))|(?<what>[A-Za-z ]+? you control)), create a (?<tapped>tapped )?token that's a copy of (?:it|that [a-z]+)(?<more>, except .+)?", (p, m) =>
            {
                var filter = m.Groups["what"].Success ? p.ParsePermanents(m.Groups["what"].Value) : null;
                var cards = m.Groups["those"].Success ? p._scope.Those ?? p._scope.That ?? p._scope.It : filter == null ? null : CardSet.All(filter);
                if (cards == null) return null;
                var before = p._scope.That;
                p._scope.That = cards;
                var made = p.ParseClause($"create a {m.Groups["tapped"].Value}token that's a copy of that creature{m.Groups["more"].Value}");
                if (made == null) p._scope.That = before;
                p._scope.Those = CardSet.Selected;
                return made;
            }),
            new Rule(@"for each (?<what>[A-Za-z ]+?), create an? (?<role>[A-Z][a-z]+(?: [A-Z][a-z]+)*) Role token attached to (?:that [A-Za-z]+|it)", (p, m) =>
            {
                var (filter, role) = (p.ParsePermanents(m.Groups["what"].Value), Tokens.FindRole(m.Groups["role"].Value));
                return filter == null || role == null ? null : new CreateRole(role, CardSet.All(filter));
            }),
            new Rule(@"each creature you control other than (?:the chosen creature|that creature|it) becomes a copy of that creature until end of turn(?<more>, except it isn't legendary)?", (p, m) =>
            {
                if (!(p._scope.That is CardSet original)) return null;
                var others = new CardSet("the other creatures", c => c.Controller.Battlefield.Where(o => o.IsCreature).Except(original.Find(c)));
                return new BecomeCopy(others, original, new CopyChanges { IsNotLegendary = m.Groups["more"].Success }, isUntilEndOfTurn: true);
            }),
            new Rule(@"(?<who>~|each [A-Za-z ]+? you control) gains all activated abilities of (?<of>.+?) until end of turn", (p, m) =>
            {
                var filter = m.Groups["who"].Value == "~" ? null : p.ParsePermanents(m.Groups["who"].Value.Substring("each ".Length));
                var who = m.Groups["who"].Value == "~" ? p._scope.This : filter == null ? null : CardSet.All(filter);
                var of = who == null ? null : p.ParseCards(m.Groups["of"].Value);
                return of == null ? null : new ChangeUntilEot(who, c =>
                {
                    // What it has at this moment counts, and not what it gains or loses later (611.2c).
                    var abilities = new CardBehavior();
                    foreach (var card in of.Find(c))
                    {
                        abilities.Activated.AddRange(card.Effective.Activated);
                        abilities.ManaOptions.AddRange(card.Effective.ManaOptions);
                    }
                    return new Modification { Abilities = abilities };
                });
            }),

            // ------------------------------------------------------------ Returning

            // "Each player returns all creature cards in their graveyard that were put there from the battlefield this turn to the battlefield."
            new Rule(@"(?:(?<each>each player) returns|return|put) all (?<what>[a-z, ]+? cards) (?:(?:in|from) )(?<where>their graveyard|your graveyard|all graveyards)(?: that were put there from (?<from>the battlefield|anywhere) this turn)? (?:to|onto) (?:the battlefield(?<tapped> tapped)?(?<yours> under your control)?|(?<hand>your hand))", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options)) ?? p.ParseSeveralKinds(m.Groups["what"].Value);
                var where = m.Groups["where"].Value.ToLowerInvariant();
                if (filter == null || m.Groups["each"].Success != where.StartsWith("their", StringComparison.Ordinal) || (where.StartsWith("all", StringComparison.Ordinal) && !m.Groups["yours"].Success)) return null;
                p._scope.Mention(CardSet.Selected);
                bool? onlyDead = m.Groups["from"].Success ? !m.Groups["from"].Value.Equals("anywhere", StringComparison.OrdinalIgnoreCase) : (bool?)null;
                return new Script(c => SeldomMoves.ReturnTheDead(c, filter, where.StartsWith("your", StringComparison.Ordinal), onlyDead, m.Groups["hand"].Success, m.Groups["tapped"].Success, m.Groups["yours"].Success));
            }),
            new Rule(@"at the beginning of the next combat, (?<then>.+)", (p, m) =>
            {
                var targets = p._scope.Targets.Count;
                var then = p.ParseClause(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count != targets ? null : new SetUpTrigger(Wording.Capitalize(m.Groups["then"].Value) + ".", new TriggerCondition(TriggerType.BeginningOfCombat), then);
            }),
            new Rule(@"when target creature(?<own> you control| other than ~)? (?:dies|is put into (?<yours>your) graveyard) this turn, return (?:that card|it) to the battlefield(?<under> under your control| under its owner's control)?", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["own"].Value.Contains("other") ? "another target creature" : "target creature" + m.Groups["own"].Value);
                if (cards == null) return null;
                var (onlyYours, isYours) = (m.Groups["yours"].Success, m.Groups["under"].Value.Contains("your"));
                return new SetUpTrigger("Return that card to the battlefield.", new TriggerCondition(TriggerType.Dies) { Fits = (e, c) => !onlyYours || e.Card.OwnerId == c.ControllerId },
                    new MoveToZone(CardSet.TriggerCard, ZoneType.Battlefield) { UnderYourControl = isYours }) { Cards = cards, IsOnlyThisTurn = true };
            }),
            new Rule(@"when ~ dies this turn, return (?:that card|it) to the battlefield transformed under your control", (p, m) => new SetUpTrigger("Return it to the battlefield transformed.", new TriggerCondition(TriggerType.Dies),
                new Script(c => PlainScripts.ReturnTransformed(c, CardSet.TriggerCard, isYours: true, isTapped: false))) { Cards = CardSet.Source, IsOnlyThisTurn = true }),
            new Rule(@"return target Aura or Equipment card from your graveyard to the battlefield attached to an? (?<to>creature you control)", (p, m) =>
            {
                var (cards, host) = (p.ParseCards("target Aura or Equipment card from your graveyard"), p.ParsePermanents(m.Groups["to"].Value));
                return cards == null || host == null ? null : new Script(c => SeldomMoves.ReturnAttached(c, cards, host));
            }),

            // ------------------------------------------------------------ Playing and casting

            new Rule(@"until end of turn, each (?<what>[a-z ]+? card) in your graveyard gains ""You may play (?:~|this card) from your graveyard\.""", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new AllowPlaying(new CardSet("cards in your graveyard", c => c.Controller.Graveyard.Where(o => filter.Matches(o, c))), Duration.EndOfTurn) : null),
            new Rule(@"during any turn (?<if>you [^,]+), you may (?<how>play|cast) (?<what>that card|those cards|it)", (p, m) =>
            {
                var cards = m.Groups["what"].Value.StartsWith("those", StringComparison.OrdinalIgnoreCase) ? p._scope.Those ?? p._scope.That : p._scope.It ?? p._scope.That;
                var condition = p.ParseCondition(m.Groups["if"].Value + (m.Groups["if"].Value.EndsWith("this turn", StringComparison.OrdinalIgnoreCase) ? "" : " this turn"));
                return cards == null || condition == null ? null : p._scope.Permission = new AllowPlaying(cards, Duration.Permanent) { Whenever = condition, OnlySpells = m.Groups["how"].Value.Equals("cast", StringComparison.OrdinalIgnoreCase) };
            }),
            new Rule(@"(?:then )?you may cast (?<n>an?|any number of) (?<what>[A-Za-z ]*?spells?) from among (?:(?<with>cards exiled with ~)|cards you own in exile with (?<type>[a-z]+) counters on them) without paying (?:its|their) mana costs?", (p, m) =>
            {
                var spells = p.ParseSpells(m.Groups["what"].Value);
                if (spells == null) return null;
                var type = m.Groups["type"].Value.ToLowerInvariant();
                var cards = m.Groups["with"].Success ? CardSet.ExiledWithSource : new CardSet("those cards", c => c.State.Cards.Where(o => o.Zone == ZoneType.Exile && o.OwnerId == c.ControllerId && o.GetCounters(type) > 0));
                return p._scope.FreeCast = new CastNow(cards, spells.Value.Filter) { IsAnyNumber = m.Groups["n"].Value.StartsWith("any", StringComparison.OrdinalIgnoreCase) };
            }),
            new Rule(@"(?:then )?you may cast an? (?<what>[A-Za-z ]*?spell) from (?:that player's|their) graveyard without paying its mana cost", (p, m) =>
            {
                var (spells, who) = (p.ParseSpells(m.Groups["what"].Value), p._scope.ThatPlayer);
                return spells == null || who == null ? null : p._scope.FreeCast = new CastNow(new CardSet("their graveyard", c => who.Find(c).SelectMany(o => o.Graveyard)), spells.Value.Filter);
            }),
            new Rule(@"you may cast an? spell with (?<how>equal or lesser|lesser) mana value(?<kind> that shares a card type with it)? from your hand without paying its mana cost", (p, m) =>
            {
                var than = p._scope.That ?? p._scope.It;
                if (than == null) return null;
                var less = m.Groups["how"].Value.Equals("lesser", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                var hasKind = m.Groups["kind"].Success;
                var fits = new CardFilter("spell") { Where = (card, c) => !hasKind || than.Recall(c).Any(o => CardTypes.Any(t => o.Face.HasType(t) && card.Face.HasType(t))) };
                return p._scope.FreeCast = new CastNow(new CardSet("your hand", c => c.Controller.Hand), hasKind ? fits : null)
                {
                    MaximumManaValue = new Amount("its mana value", c => than.Recall(c).Select(o => c.Remember(o).ManaValue).DefaultIfEmpty(0).Max() - less)
                };
            }),
            new Rule(@"you may cast the exiled card without paying its mana cost", (p, m) => p._isSpell ? null : p._scope.FreeCast = new CastNow(CardSet.ExiledWithSource)),
            new Rule(@"(?:until end of turn, )?you may play an? card exiled with ~ without paying its mana cost", (p, m) => new AllowPlaying(CardSet.ExiledWithSource, Duration.EndOfTurn) { Most = 1, IsFree = true }),
            new Rule(@"until end of turn, (?<who>that creature's controller|that player) may play that card(?<any> and they may spend mana as though it were mana of any color to cast that spell)?", (p, m) =>
            {
                var (who, cards) = (p.ParsePlayers(m.Groups["who"].Value), p._scope.That ?? p._scope.It);
                return who == null || cards == null ? null : new AllowPlaying(cards, Duration.EndOfTurn) { Who = who, SpendsAnyMana = m.Groups["any"].Success };
            }),
            new Rule(@"as you cast spells from your hand this turn, they gain (?<what>[a-z]+)", (p, m) => p.ForThisTurn($"Spells you cast from your hand have {m.Groups["what"].Value}.")),

            // ------------------------------------------------------------ Counters

            // "Put three +1/+1 counters on target creature you control and three +1/+1 counters on target creature an opponent controls."
            new Rule(@"put (?<one>(?:#) (?:[+-]1/[+-]1|[a-z]+) counters? on (?:target|that|it|up to one)[^.]*?) and (?<two>(?:#) (?:[+-]1/[+-]1|[a-z]+) counters? on .+)", (p, m) =>
            {
                var one = p.ParseClause("put " + m.Groups["one"].Value);
                var two = one == null ? null : p.ParseClause("put " + m.Groups["two"].Value);
                return two == null ? null : new Sequence(one, two);
            }),
            new Rule(@"put its counters on (?<to>.+)", (p, m) =>
            {
                var from = p._scope.It;
                var to = from == null ? null : p.ParseCards(m.Groups["to"].Value);
                return to == null ? null : new Act(c => from.Recall(c).ForEach(o =>
                {
                    foreach (var host in to.Find(c)) foreach (var counter in c.Remember(o).Counters.Where(n => n.Value > 0)) c.Game.AddCounters(host.InstanceId, counter.Key, counter.Value);
                }));
            }),
            new Rule(@"it explores (?<n>X|#) times", (p, m) => p._scope.It is CardSet it ? p.With(m, n => new Repeat(n, new Explore(it))) : null),
            new Rule(@"incubate (?<n>#) (?<times>X) times", (p, m) =>
            {
                p._scope.UsesX = true;
                return p.With(m, n => new Repeat(p._scope.X ?? Amount.X, new Incubate(n)));
            }),
            new Rule(@"(?<who>its controller) incubates X, where X is its mana value", (p, m) =>
                (p._scope.That ?? p._scope.It) is CardSet it ? new Incubate(Amount.ManaValueOf(it)) { Who = PlayerSet.ControllerOf(it) } : null),
            new Rule(@"its controller amasses (?<type>[A-Z][a-z]+)s X, where X is that creature's power", (p, m) =>
                p._scope.That is CardSet it ? new Amass(Subtypes.Find(m.Groups["type"].Value) ?? m.Groups["type"].Value, Amount.PowerOf(it)) { Who = PlayerSet.ControllerOf(it) } : null),

            // ------------------------------------------------------------ Damage

            new Rule(@"~ deals (?<x>#) damage to target creature and (?<n>#) damage to each other creature with the same controller", (p, m) =>
            {
                var (x, n) = (p.ParseNumber(m.Groups["x"].Value), p.ParseNumber(m.Groups["n"].Value));
                var aimed = x == null || n == null ? null : p.ParseCards("target creature");
                return aimed == null ? null : new Act(c =>
                {
                    if (!(aimed.Find(c).FirstOrDefault() is CardInstance card)) return;
                    var others = c.State.GetPlayer(card.ControllerId).Battlefield.Where(o => o.IsCreature && o != card).Select(o => GameTarget.Card(o.InstanceId)).ToList();
                    c.Game.DealDamage(c.Source.InstanceId, GameTarget.Card(card.InstanceId), x.Evaluate(c));
                    c.Game.DealDamage(c.Source.InstanceId, others, n.Evaluate(c));
                });
            }),
            new Rule(@"~ deals X damage to target player or planeswalker and each creature that player or that planeswalker's controller controls", (p, m) =>
            {
                p._scope.UsesX = true;
                var harmed = p.ParseHarmed("target player or planeswalker");
                return harmed == null ? null : new Act(c =>
                {
                    var target = harmed(c).FirstOrDefault();
                    var player = target.PlayerId ?? (target.CardId is int id ? c.State.GetCard(id).ControllerId : (int?)null);
                    if (player == null) return;
                    c.Game.DealDamage(c.Source.InstanceId, c.State.GetPlayer(player.Value).Battlefield.Where(o => o.IsCreature).Select(o => GameTarget.Card(o.InstanceId)).Append(target).ToList(), c.X);
                });
            }),

            // ------------------------------------------------------------ Combat and the rest

            new Rule(@"(?<who>they're|they are|it's|the tokens? (?:is|are)|that creature is|those creatures are) goaded for the rest of the game", (p, m) =>
            {
                var cards = p.FindThose(m.Groups["who"].Value.StartsWith("they", StringComparison.OrdinalIgnoreCase) ? "those" : m.Groups["who"].Value.StartsWith("it", StringComparison.OrdinalIgnoreCase) ? "it" : m.Groups["who"].Value);
                return cards == null ? null : new Act(c => c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Goads = true }, Duration.Permanent, c.ControllerId)));
            }),
            new Rule(@"~ isn't an? (?<type>creature) until end of turn", (p, m) => new ChangeUntilEot(p._scope.This, _ => new Modification { RemoveTypes = new[] { "Creature" }, RemovesCreatureTypes = true })),
            new Rule(@"end the combat phase", (p, m) => new Act(c => c.Game.EndCombat())),
            new Rule(@"target player returns each commander they control from the battlefield to the command zone", (p, m) =>
                p.ParsePlayers("target player") is PlayerSet who ? new Act(c => c.Game.MoveCards(who.Find(c).SelectMany(o => o.Battlefield.Where(card => card.IsCommander)).Select(o => o.InstanceId).ToList(), ZoneType.Command)) : null),
            new Rule(@"target creature becomes the color or colors of your choice until end of turn", (p, m) => p.ParseCards("target creature") is CardSet cards ? new Script(c => SeldomMoves.BecomeColors(c, cards)) : null),
            new Rule(@"learn", (p, m) => new OptionalMay("Discard a card to draw a card?", new DrawCards(PlayerSet.You, 1)) { Cost = p.ParseCost("discard a card") }),
            new Rule(@"you may have your life total become (?<what>.+)", (p, m) =>
                p.ParseExpression(m.Groups["what"].Value) is Amount life ? new OptionalMay("Change your life total?", new Act(c => c.Game.ChangeLife(c.ControllerId, life.Evaluate(c) - c.Controller.Life))) : null),
            new Rule(@"you win the game if you control a land of each basic land type and a creature of each color", (p, m) => new Conditional(new Condition("you control all of those", c =>
                BasicLandTypes.All(t => c.Controller.Battlefield.Any(o => o.Effective.HasType("Land") && o.Effective.HasType(t))) &&
                new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.All(t => c.Controller.Battlefield.Any(o => o.IsCreature && o.Effective.Colors.Contains(t)))),
                new Act(c => c.Game.WinGame(c.ControllerId, $"{c.Controller.Name} won with {c.Source.Name}")))),

            // ------------------------------------------------------------ More of all kinds

            new Rule(@"(?:then )?note your life total", (p, m) => new Act(c => c.Source.NotedNumber = c.Controller.Life)),
            new Rule(@"add an amount of (?<mana>\{[WUBRGC]\}) equal to (?<what>.+)", (p, m) =>
                p.ParseExpression(m.Groups["what"].Value) is Amount count ? new AddMana((ManaType)Enum.Parse(typeof(ManaType), m.Groups["mana"].Value.Trim('{', '}').ToUpperInvariant())) { Times = count } : null),
            new Rule(@"(?<cards>it|that creature|target creature|~) has base (?<stat>power|toughness) (?<n>\d+) until end of turn", (p, m) => p.On(m, cards => new ChangeUntilEot(cards, _ => m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase)
                ? new Modification { SetPower = int.Parse(m.Groups["n"].Value) } : new Modification { SetToughness = int.Parse(m.Groups["n"].Value) }))),
            new Rule(@"(?<cards>.+?) can't be blocked this turn except by (?<who>[A-Za-z ]+)", (p, m) =>
            {
                var rules = p.ParseStaticRules("Creatures can't be blocked except by " + m.Groups["who"].Value);
                var keywords = rules?.SelectMany(r => r.Change?.Keywords ?? Array.Empty<string>()).ToArray();
                return rules == null || rules.Any(r => r.Rule != null || r.Change == null) || keywords.Length == 0 ? null : p.On(m, cards => new ChangeUntilEot(cards, _ => new Modification { Keywords = keywords }));
            }),
            new Rule(@"you may cast the exiled card(?<free> without paying its mana cost)? for as long as it remains exiled(?<any>, and you may spend mana as though it were mana of any color to cast that spell)?", (p, m) =>
                new AllowPlaying(new CardSet("the exiled card", c => c.MovedCards.Where(o => o.To == ZoneType.Exile).Select(o => c.State.GetCard(o.Card.CardId)).Where(o => o.Zone == ZoneType.Exile)), Duration.Permanent) { OnlySpells = true, IsFree = m.Groups["free"].Success, SpendsAnyMana = m.Groups["any"].Success }),
            new Rule(@"you may cast spells from among those cards for as long as they remain exiled(?<any>, and mana of any type can be spent to cast them)?", (p, m) =>
                (p._scope.Those ?? p._scope.It ?? CardSet.Selected) is CardSet cards ? new AllowPlaying(cards, Duration.Permanent) { OnlySpells = true, SpendsAnyMana = m.Groups["any"].Success } : null),
            new Rule(@"exile cards equal to (?<n>its power|its toughness) from the top of its owner's library", (p, m) =>
            {
                var card = p._scope.It ?? p._scope.That;
                var count = p.ParseExpression(m.Groups["n"].Value);
                if (card == null || count == null) return null;
                p._scope.Those = CardSet.Selected;
                return new ExileTop(PlayerSet.OwnerOf(card), count);
            }),
            new Rule(@"exile (?<what>those tokens|that token|it) when ~ leaves the battlefield", (p, m) =>
                p.FindThose(m.Groups["what"].Value) is CardSet cards ? new Script(c =>
                {
                    var ids = cards.Find(c).Select(o => (o.InstanceId, o.ZoneChangeCount)).ToList();
                    var exile = new Act(x => x.Game.MoveCards(ids.Where(o => x.State.TryGetCard(o.InstanceId, out var card) && card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.InstanceId).ToList(), ZoneType.Exile));
                    return new SetUpTrigger("Exile them.", new TriggerCondition(TriggerType.LeavesBattlefield), exile) { Cards = CardSet.Source }.Run(c);
                }) : null),
            new Rule(@"untap (?<cards>~|it|that creature) and remove (?:it|~) from combat", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c))
                {
                    c.Game.SetTapped(card.InstanceId, false);
                    c.Game.RemoveFromCombat(card.InstanceId);
                }
            }))),
            new Rule(@"(?<cards>creatures you control|permanents you control|other creatures you control) gain (?<keywords>[a-z ,]+)", (p, m) =>
            {
                // Without an end this lasts for the rest of the game, for those that are there now (611.2c).
                var (filter, keywords) = (p.ParsePermanents(m.Groups["cards"].Value), ParseKeywords(m.Groups["keywords"].Value));
                return filter == null || keywords == null ? null : new ChangeUntilEot(CardSet.All(filter), _ => new Modification { Keywords = keywords.ToArray() }) { Duration = Duration.Permanent };
            }),
            new Rule(@"each other player (?<may>may )?cop(?:y|ies) that spell(?: and may choose new targets for the copy they control)?", (p, m) =>
                !p._scope.IsAboutCastSpell ? null : new Script(c => SeldomPlays.LetOthersCopy(c, m.Groups["may"].Success))),
            new Rule(@"each of those players may choose new targets for their copy", (p, m) => p._scope.IsAboutCastSpell ? new Nothing() : null),
            new Rule(@"for each 1 life you lost, exile a permanent you control or a card from your hand or graveyard", (p, m) => new Script(SeldomPlays.LoseToMastery)),
            new Rule(@"put all cards exiled with ~ into their owners' (?<where>hands|graveyards)", (p, m) =>
                new Act(c => c.Game.MoveCards(CardSet.ExiledWithSource.Find(c).Select(o => o.InstanceId).ToList(), m.Groups["where"].Value.StartsWith("hand", StringComparison.OrdinalIgnoreCase) ? ZoneType.Hand : ZoneType.Graveyard))),
            new Rule(@"return each other card exiled with ~ to its owner's hand", (p, m) => new Act(c => c.Game.MoveCards(CardSet.ExiledWithSource.Find(c).Where(o => !c.Selected.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList(), ZoneType.Hand))),
            new Rule(@"return (?<n>an?|all) (?<what>[a-z ]*?cards?) exiled with ~ to the battlefield(?<yours> under your control| under (?:its owner's|their owners') control)?", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null) return null;
                var (isAll, isYours) = (m.Groups["n"].Value.Equals("all", StringComparison.OrdinalIgnoreCase), m.Groups["yours"].Value.Contains("your"));
                p._scope.Mention(CardSet.Selected);
                return new Script(c => SeldomPlays.ReturnExiled(c, filter, isAll, isYours));
            }),
            new Rule(@"put (?<cards>it|~) into (?:your|its owner's) library (?<n>second|third|fourth|fifth|sixth|seventh) from the top", (p, m) => p.On(m, cards =>
                new PutIntoLibraryAt(cards, Array.IndexOf(new[] { "", "", "second", "third", "fourth", "fifth", "sixth", "seventh" }, m.Groups["n"].Value.ToLowerInvariant())))),
            new Rule(@"(?:then )?put an? (?<type>[+-]1/[+-]1|[a-z]+) counter on either of them", (p, m) =>
                (p._scope.Those ?? p._scope.That ?? p._scope.It) is CardSet cards ? new Script(c => SeldomPlays.PutOnEither(c, cards, m.Groups["type"].Value.ToLowerInvariant())) : null),
            new Rule(@"(?<verb>return|destroy|exile) target (?<what>[a-z ]+?) and each other (?<other>[a-z ]+?) with the same (?<by>mana value|power|name) as that (?:permanent|creature)(?: to their owners' hands)?", (p, m) =>
            {
                var (cards, others) = (p.ParseCards("target " + m.Groups["what"].Value), p.ParsePermanents(m.Groups["other"].Value));
                if (cards == null || others == null) return null;
                var by = FindDifference(m.Groups["by"].Value + "s");
                var all = new CardSet("those permanents", c => cards.Find(c).SelectMany(o => others.FindIn(ZoneType.Battlefield, c).Where(x => x != o && Equals(by(x), by(o))).Prepend(o)));
                var verb = m.Groups["verb"].Value.ToLowerInvariant();
                return verb == "return" ? new ReturnToHand(all) : verb == "destroy" ? new DestroyPermanent(all) : (Effect)new ExilePermanent(all);
            }),
            new Rule(@"return the top (?<what>[a-z]+) card of your graveyard to (?<to>the battlefield|your hand)", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                // The last card is the one on top.
                var top = new CardSet("the top card", c => c.Controller.Graveyard.Where(o => filter.Matches(o, c)).Reverse().Take(1));
                return new MoveToZone(top, m.Groups["to"].Value.StartsWith("the", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand) { SelectsCards = true };
            }),
            new Rule(@"return (?<one>~|(?:up to one )?(?:other )?target [^.]+? card) and (?<two>(?:up to one )?(?:other )?target [^.]+? card) from your graveyard to (?<to>the battlefield|your hand)", (p, m) =>
            {
                CardSet Find(string text) => text == "~" ? CardSet.Source : p.ParseCards(Regex.Replace(text, "^(?<opt>up to one )?other target", "${opt}another target", Options).Replace("up to one another", "up to one other") + " from your graveyard");
                var one = Find(m.Groups["one"].Value);
                var two = one == null ? null : Find(m.Groups["two"].Value);
                if (two == null) return null;
                var both = p._scope.Mention(new CardSet("those cards", c => one.Find(c).Where(o => o.Zone == ZoneType.Graveyard).Concat(two.Find(c)).Distinct()));
                p._scope.Those = both;
                return new MoveToZone(both, m.Groups["to"].Value.StartsWith("the", StringComparison.OrdinalIgnoreCase) ? ZoneType.Battlefield : ZoneType.Hand);
            }),
            new Rule(@"shuffle ~ and (?<what>target [^.]+?) into their owners' libraries", (p, m) => p.ParseCards(m.Groups["what"].Value) is CardSet cards ? new Act(c =>
            {
                var both = cards.Find(c).Concat(CardSet.Source.Find(c).Where(o => c.IsSourceStillThere)).Distinct().ToList();
                var owners = both.Where(o => !o.IsToken).Select(o => o.OwnerId).Distinct().ToList();
                c.Game.MoveCards(both.Select(o => o.InstanceId).ToList(), ZoneType.Library);
                foreach (var owner in owners) c.Game.Shuffle(owner);
            }) : null),
            new Rule(@"sacrifice it unless you sacrifice any number of creatures with total power (?<n>\d+) or greater", (p, m) => new Script(c => SeldomPlays.SacrificeForPower(c, int.Parse(m.Groups["n"].Value)))),
            new Rule(@"(?<cards>target [^.]+?) gains protection from (?<what>[a-z]+) or from the color of your choice until end of turn", (p, m) => p.On(m, cards =>
            {
                var quality = ParseKeywords("protection from " + m.Groups["what"].Value);
                if (quality == null) return null;
                var colors = new[] { "white", "blue", "black", "red", "green" };
                var ways = quality.Concat(colors.Select(o => Keyword.ProtectionFrom + o));
                return new ModalChoice(PlayerSet.You, ways.Select(k => (Wording.Capitalize(k), (Effect)new ChangeUntilEot(cards, _ => new Modification { Keywords = new[] { k } }))).ToArray());
            })),
            new Rule(@"for as long as ~ remains on the battlefield, gain control of (?<what>that permanent|that creature), it loses all abilities, and it can't attack or block", (p, m) =>
                p._scope.That is CardSet cards && !p._isSpell ? new ForAsLongAs(new Act(c =>
                {
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { RemovesAbilities = true }, Duration.Permanent, c.ControllerId));
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Keywords = new[] { Keyword.CannotAttack, Keyword.CannotBlock } }, Duration.Permanent, c.ControllerId) { NewControllerId = c.ControllerId });
                }), (card, _) => card.Zone == ZoneType.Battlefield) : null),
            new Rule(@"each of (?<cards>X target [^.]+?) connives?", (p, m) =>
            {
                p._scope.UsesX = true;
                return p.ParseCards(m.Groups["cards"].Value) is CardSet cards ? new Connive(p._scope.Mention(cards), 1) : null;
            }),
            new Rule(@"you may have any number of (?<which>them|those creatures) phase out", (p, m) =>
                (p._scope.Those ?? p._scope.That ?? p._scope.It) is CardSet cards ? new Script(c => SeldomPlays.PhaseOutAny(c, cards)) : null),
            // "You create two Treasure tokens" is what others call "create two Treasure tokens".
            new Rule(@"you (?<does>(?:create|put|exile|destroy|return|search|reveal|tap|untap|sacrifice|populate|proliferate|investigate|choose) .+|populate|proliferate|investigate)", (p, m) => p.ParseClause(m.Groups["does"].Value)),
        };
    }
}

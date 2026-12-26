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
    // Sentences of seldom played cards that offer something: "you may ...", with a price, a choice from a hand or a library, or a spell
    // to cast. The effects are in Effects/SeldomOffers.cs.
    internal sealed partial class OracleParser
    {
        /// <summary>An ability with this cost only works while the card is in a graveyard.</summary>
        private static readonly Regex ExilesItself = new Regex(@"\b(?:may )?exile ~ from your graveyard\b", Options);

        private static readonly (Regex From, string To)[] OfferRewords = new[]
        {
            (@"^(When you cast ~, (?:if [^,]+, )?(?:you may )?copy) ~\b", "$1 it"),
            (@"\b(when you next cast an? [^.]+ this turn, copy it for each spell cast before it this turn)\. You may choose new targets for the copies\.", "$1 and you may choose new targets for the copies."),
            (@"\byou may have (target creature) block (?:it|~) this turn if able\b", "you may have $1 become forced to block ~ this turn"),
            (@"\bdeals damage equal to (?:his|her) power\b", "deals damage equal to its power"),
            (@"\bdeals that amount of damage to\b", "deals that much damage to"),
            (@"\bgets \+1/\+1 until end of turn for each card looked at while scrying this way\b", "gets +X/+X until end of turn, where X is the number of cards looked at while scrying this way"),
            (@"\byou may convert ~\. When you do\b", "you may transform ~. When you do"),
            (@"\byou may pay life equal to its power\. If you do, put that many \+1/\+1 counters on it\.", "you may pay life equal to its power. If you do, put a number of +1/+1 counters on it equal to its power."),
            (@"^(At the beginning of your upkeep, if ~ has one or more \+1/\+1 counters on it, you may remove) all of them\.", "$1 all +1/+1 counters from ~."),
            (@"\b(creature card with mana value) X or less (from your graveyard to the battlefield), where X is the amount of damage ~ dealt to that player\b", "$1 less than or equal to that damage $2"),
            (@"\bif one or more creatures died this turn, you gain that much life and distribute that many \+1/\+1 counters among any number of creatures you control\b",
                "if one or more creatures died this turn, you gain X life and distribute X +1/+1 counters among any number of creatures you control, where X is the number of creatures that died this turn"),
            (@"\ba copy of that (?:Wizard|Dragon|Elf|Goblin|Zombie|Vampire|Human)\b", "a copy of that creature"),
            (@"\bpaying life equal to the spell's mana value\b", "paying life equal to its mana value"),
            (@"\bbecomes a (\d+/\d+) creature with ([a-z]+) and all creature types\b", "becomes a $1 Shapeshifter creature with $2 and changeling"),
            (@"\b(becomes a copy of [^.]+?, except) his name is ~ and he's (an? [^.]+)\.", "$1 his name is ~ and he's $2."),
            (@"\bYou win the game if (?!you control a land of each)([^.]+)\.", "If $1, you win the game."),
            (@"\b(target [a-z ]*?card) (with power less than ~'s|with mana value less than or equal to (?:~'s power|the number of counters on that creature)) from your graveyard\b", "$1 from your graveyard $2"),
            (@"\bequal to the excess damage dealt this way\b", "equal to the amount of excess damage dealt this way"),
            (@"\bThe token gains haste\. Exile it at\b", "That token gains haste. Exile it at"),
            (@"\bexcept it has this ability and (?="")", "except it has this ability and it has "),
            (@"\bThen choose odd or even\.", "Choose odd or even."),
            (@"\bbecomes a copy of the exiled creature\b", "becomes a copy of the exiled card"),
            (@"\bthat doesn't share a creature type with a creature you control\b(?! or )", "unlike your creatures"),
            (@"\bfrom among those cards(?= and put it into your hand)", "from among them")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Nouns, conditions and amounts

        private static readonly Regex SharesNoType = new Regex("^(?<noun>.+?) unlike your creatures$", Options);
        private static readonly Regex WeakerThanThis = new Regex("^(?<noun>.+?) with power less than ~'s(?: power)?$", Options);
        private static readonly Regex OwnedButNotControlled = new Regex("^permanents? you own that your opponents control$", Options);

        private bool AddOfferQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = SharesNoType.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => !c.Controller.Battlefield.Any(o => o.IsCreature && o != card && SeldomOffer.ShareCreatureType(o, card)));
                text = match.Groups["noun"].Value;
                return true;
            }
            match = WeakerThanThis.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => card.Power < c.Remember(c.Source).Power);
                text = match.Groups["noun"].Value;
                return true;
            }
            if (OwnedButNotControlled.IsMatch(text))
            {
                conditions.Add((card, c) => card.OwnerId == c.ControllerId && card.ControllerId != c.ControllerId);
                text = "permanent";
                return true;
            }
            return false;
        }

        private static readonly Regex ManyDoorNames = new Regex("^there are (?<n>[a-z]+) or more different names among unlocked doors of Rooms you control$", Options);

        private Condition ParseOfferCondition(string text)
        {
            var match = ManyDoorNames.Match(text);
            if (match.Success)
            {
                var n = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => SeldomOffer.FindOpenDoors(c.Controller).Distinct().Count() >= n);
            }
            return null;
        }

        private static readonly Regex HurtInCombat = new Regex("^the number of (?:your )?opponents who were dealt combat damage by ~ or an? (?<what>[A-Za-z]+) this turn$", Options);
        private static readonly Regex PutIntoYourHand = new Regex("^(?:the number of )?cards? you put into your hand this way$", Options);
        private static readonly Regex ShuffledAway = new Regex("^the number of cards shuffled into your library this way$", Options);

        private static readonly Regex GreatestOfThose = new Regex("^the greatest (?<stat>power|mana value) among those (?:cards|creatures)$", Options);

        private Amount ParseOfferAmount(string text)
        {
            var match = HurtInCombat.Match(text);
            if (match.Success && ParsePermanents(match.Groups["what"].Value) is CardFilter filter)
            {
                return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.DealsCombatDamage && e.PlayerId != null && e.PlayerId != c.ControllerId
                    && (e.Card == c.Source || filter.MatchesSnapshot(e.Snapshot, c))).Select(e => e.PlayerId.Value).Distinct().Count());
            }
            if (PutIntoYourHand.IsMatch(text)) return new Amount(text, c => c.MovedCards.Count(o => o.To == ZoneType.Hand && o.Card.OwnerId == c.ControllerId));
            match = GreatestOfThose.Match(text);
            if (match.Success && (_scope.TriggeredTogether ?? _scope.Those) is CardSet those)
            {
                return new Amount(text, c => those.Recall(c).Select(o => c.Remember(o)).Select(o => match.Groups["stat"].Value.StartsWith("p", StringComparison.OrdinalIgnoreCase) ? o.Power : o.ManaValue).DefaultIfEmpty(0).Max());
            }
            return ShuffledAway.IsMatch(text) ? new Amount(text, c => c.MovedCards.Count(o => o.To == ZoneType.Library && o.Card.OwnerId == c.ControllerId)) : null;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomOffers =
        {
            // "You may have other attacking creatures get +X/+X until end of turn."
            new Rule(@"you may have (?<who>[^,.""]+?) (?<verb>get|gain|become|deal|attack|block)(?<rest> [^.""]+)", (p, m) =>
            {
                var isMany = Regex.IsMatch(m.Groups["who"].Value, "^(?:other|all|each of|any number|up to|creatures|attacking|those|them)\\b", Options);
                var plain = m.Groups["who"].Value + " " + m.Groups["verb"].Value + (isMany ? "" : "s") + m.Groups["rest"].Value;
                return p.ParseClause(plain) is Effect effect ? new OptionalMay(Wording.Capitalize(plain) + "?", effect) : null;
            }),
            new Rule(@"(?<cards>target creature|that creature) becomes forced to block ~ this turn", (p, m) => p.On(m, cards => new Act(c =>
            {
                if (!(SeldomOffer.FindAttacker(c) is CardInstance attacker)) return;
                c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Keywords = new[] { Keyword.MustBlockCard + attacker.InstanceId } }, Duration.EndOfTurn, c.ControllerId));
            }))),
            new Rule(@"the base power and toughness of (?<cards>[^.]+?) becomes? equal to ~'s power and toughness until end of turn", (p, m) => p.On(m, cards => new Act(c =>
            {
                var (power, toughness) = (c.Remember(c.Source).Power, c.Remember(c.Source).Toughness);
                c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { SetPower = power, SetToughness = toughness }, Duration.EndOfTurn, c.ControllerId));
            }), allowGroups: true)),
            new Rule(@"you may have ~'s base power become equal to that creature's power until end of turn", (p, m) => p._scope.That is CardSet that ? new OptionalMay("Change its base power?", new Act(c =>
            {
                if (!(that.Recall(c).FirstOrDefault() is CardInstance one)) return;
                c.Game.AddContinuousEffect(new ContinuousEffect(CardSet.Source.Find(c), new Modification { SetPower = c.Remember(one).Power }, Duration.EndOfTurn, c.ControllerId));
            })) : null),
            new Rule(@"put (?<n>an?|one|two|three|X) (?<type>[+-]1/[+-]1|[a-z]+) counters? on a (?<what>creature|permanent|planeswalker)", (p, m) => p.With(m, n =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                p._scope.Mention(CardSet.Selected);
                return new Sequence(new Script(c => SeldomDeed.Choose(c, filter, 1)), new AddCounters(CardSet.Selected, m.Groups["type"].Value.ToLowerInvariant(), n));
            })),
            new Rule(@"you may put (?<n>an?|one|two|three|X) (?<type>[+-]1/[+-]1|[a-z]+) counters? on a (?<what>creature|permanent|planeswalker)", (p, m) =>
                p.ParseClause(m.Value.Substring("you may ".Length)) is Effect put ? new OptionalMay(Wording.Capitalize(m.Value.Substring("you may ".Length)) + "?", put) : null),
            new Rule(@"until your next turn, ~ becomes a copy of up to one target creature on the battlefield or creature card in a graveyard, except (?<except>.+)|~ becomes a copy of up to one target creature on the battlefield or creature card in a graveyard, except (?<except>.+) until your next turn", (p, m) =>
            {
                var changes = ParseCopyChanges(m.Groups["except"].Value);
                if (changes == null) return null;
                p._scope.Targets.Add(new TargetSpec("up to one target creature on the battlefield or creature card in a graveyard", CardFilter.Creature) { IsOptional = true, AlsoInGraveyards = new CardFilter("creature card", "Creature") });
                return new BecomeCopy(CardSet.Source, CardSet.Target(p._scope.Targets.Count - 1), changes, false) { Lasts = Duration.UntilYourNextTurn };
            }),
            new Rule(@"you may put a creature card from your hand that shares a creature type with each creature tapped this way onto the battlefield", (p, m) => new Script(SeldomOffer.PutThroughGateway)),
            new Rule(@"you may cast that card by paying life equal to its mana value rather than paying its mana cost", (p, m) => (p._scope.That ?? p._scope.It) is CardSet cards ? new Script(c => SeldomOffer.CastForLife(c, cards)) : null),
            new Rule(@"~ becomes an? (?<types>[A-Z][a-z]+) creature in addition to its other types and gains ""(?<text>[^""]+)""", (p, m) =>
            {
                var (type, abilities) = (ParseType(m.Groups["types"].Value), ParseQuoted(m.Groups["text"].Value));
                if (type == null || abilities == null || p._isSpell) return null;
                return new Act(c =>
                {
                    var here = CardSet.Source.Find(c).FirstOrDefault();
                    // What is counted later is what its controller has then.
                    Amount Now(Amount amount) => amount == null || here == null ? null : new Amount(amount.Text, _ => amount.Evaluate(new EffectContext(c.State, here, here.ControllerId)));
                    c.Game.AddContinuousEffect(new ContinuousEffect(CardSet.Source.Find(c), new Modification
                    {
                        AddTypes = new[] { "Creature", type }, Abilities = abilities, SetPower = Now(abilities.Power), SetToughness = Now(abilities.Toughness)
                    }, Duration.Permanent, c.ControllerId));
                });
            }),
            new Rule(@"when you next cast a spell with \{X\} in its mana cost this turn, (?<then>.+)", (p, m) =>
            {
                var outer = p._scope;
                p._scope = new Scope { IsAboutCastSpell = true, X = new Amount("X", c => c.Trigger?.Item?.X ?? 0) };
                p._scope.Mention(CardSet.TriggerCard);
                var then = p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value) + ".");
                var isUsable = then != null && p._scope.Targets.Count == 0;
                p._scope = outer;
                return !isUsable ? null : new SetUpTrigger(Wording.Capitalize(m.Groups["then"].Value) + ".", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching,
                    new CardFilter("a spell with {X} in its mana cost") { Where = (card, _) => card.Face.ManaCost?.Text.Contains("{X}") == true }) { Player = Side.You }, then) { IsOnlyThisTurn = true };
            }),
            new Rule(@"(?<cards>~) deals? (?<n>#|X) damage to target opponent or battle", (p, m) => p.With(m, n => new DealDamage(n, p.AddOpponentOrBattle()))),
            new Rule(@"(?<cards>~) deals? (?<n>#|X) damage to target opponent or battle and you gain (?<life>#|X) life", (p, m) => p.With(m, n =>
            {
                var hurt = new DealDamage(n, p.AddOpponentOrBattle());
                return p.ParseClause($"you gain {m.Groups["life"].Value} life") is Effect gain ? new Sequence(hurt, gain) : null;
            })),
            new Rule(@"~ deals (?<n>#|X) damage to target player or planeswalker and each creature that player or that planeswalker's controller controls", (p, m) => p.With(m, n =>
            {
                if (!(p.ParseClause($"~ deals {m.Groups["n"].Value} damage to target player or planeswalker") is Effect)) return null;
                var index = p._scope.Targets.Count - 1;
                return new Act(c => SeldomOffer.Sweep(c, c.Targets[index], n.Evaluate(c)));
            })),
            new Rule(@"~ deals damage to you equal to (?<n>.+)", (p, m) => p.ParseExpression(m.Groups["n"].Value) is Amount n ? new Act(c =>
            {
                var many = n.Evaluate(c);
                if (many > 0) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(c.ControllerId), many);
            }) : null),
            new Rule(@"until your next turn, your opponents can't cast spells with the same mana value as that spell|your opponents can't cast spells with the same mana value as that spell until your next turn", (p, m) => !p._scope.IsAboutCastSpell ? null : new Act(c =>
            {
                if (!(c.Trigger?.Card is CardInstance spell)) return;
                var value = c.Remember(spell).ManaValue;
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"Your opponents can't cast spells with mana value {value} until your next turn.")
                {
                    Rule = new RuleChange(RuleType.CannotCast) { Player = Side.Opponent, Cards = new CardFilter($"spells with mana value {value}") { Where = (card, _) => card.ManaValue == value } }
                }, Duration.UntilYourNextTurn);
            })),
            new Rule(@"you may cast (?:it|~) from your graveyard as an Adventure until the end of your next turn", (p, m) => new Act(SeldomOffer.AllowAdventure)),
            new Rule(@"you may cast (?<cards>target [^.]+? card from your graveyard with mana value less than or equal to ~'s power) without paying its mana cost", (p, m) =>
                p.ParseCards(m.Groups["cards"].Value) is CardSet cards ? p._scope.FreeCast = new CastNow(cards) : null),
            new Rule(@"(?<may>you may )?copy (?:it|that spell), except the copy is an artifact in addition to its other types", (p, m) =>
            {
                if (!p._scope.IsAboutCastSpell) return null;
                var copy = new CopyOnStack(StackTargets.OfTrigger) { Changes = new CopyChanges() };
                copy.Changes.AddTypes.Add("Artifact");
                return m.Groups["may"].Success ? new OptionalMay("Copy it?", copy) : (Effect)copy;
            }),
            new Rule(@"you may exchange control of (?<one>target [^.]+? you control) and (?<two>target [^.]+? an opponent controls) with equal or lesser mana value", (p, m) =>
            {
                var one = p.ParseCards(m.Groups["one"].Value);
                var first = p._scope.Targets.Count - 1;
                var two = one == null ? null : p.ParseCards(m.Groups["two"].Value);
                if (two == null) return null;
                var last = p._scope.Targets.Count - 1;
                p._scope.Targets[last].FitsAfter = (target, before, state) =>
                    target.CardId is int theirs && before.Count > first && before[first].CardId is int mine && state.GetCard(theirs).ManaValue <= state.GetCard(mine).ManaValue;
                return new OptionalMay("Exchange control of them?", new ExchangeControl(one, two));
            }),
            new Rule(@"you may put an Aura card from your hand onto the battlefield attached to (?<cards>it|that creature|~)", (p, m) => p.On(m, cards => new Script(c => SeldomOffer.PutAura(c, cards)))),
            new Rule(@"(?<may>you may )?return ~ from your graveyard to the battlefield attached to (?<cards>that creature)", (p, m) => p._scope.That is CardSet that ? new Script(c => SeldomOffer.ReturnOnto(c, that, m.Groups["may"].Success)) : null),
            new Rule(@"you may return ~ from your graveyard to the battlefield face up or face down", (p, m) => new Script(SeldomOffer.ReturnEitherWay)),
            new Rule(@"(?<may>you may )?return that card to the battlefield at the beginning of the next end step if ~ is still on the battlefield", (p, m) =>
                p._scope.That is CardSet that ? new Script(c => SeldomOffer.ReturnIfStillThere(c, that, m.Groups["may"].Success)) : null),
            new Rule(@"you may attach ~ to that player", (p, m) => p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomOffer.AttachToPlayer(c, who)) : null),
            new Rule(@"you may move an? (?<type>[a-z]+) counter from ~ onto (?<to>that [a-z]+)", (p, m) => p._scope.That is CardSet that ? new OptionalMay("Move a counter?", new Act(c =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                if (!c.IsSourceStillThere || c.Source.GetCounters(type) == 0 || !(that.Find(c).FirstOrDefault() is CardInstance to) || !c.Game.CanGetCounters(to.InstanceId, type)) return;
                c.Game.AddCounters(c.Source.InstanceId, type, -1);
                c.Game.AddCounters(to.InstanceId, type, 1);
            })) : null),
            new Rule(@"you may activate loyalty abilities of ~ twice this turn rather than only once", (p, m) => new Act(c =>
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.LoyaltyTwice) { Player = Side.You, Cards = Fixed(CardSet.Source.Find(c), "it") } }, Duration.EndOfTurn))),
            new Rule(@"you may search your library for an? (?<what>[^,]+? card), put it onto the battlefield tapped under target player's control, then shuffle", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                if (filter == null) return null;
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => SeldomOffer.SearchFor(c, who, filter));
            }),
            new Rule(@"you may search your library for a Curse card that doesn't have the same name as a Curse attached to enchanted player, put it onto the battlefield attached to that player, then shuffle", (p, m) => new Script(SeldomOffer.SearchCurse)),
            new Rule(@"you may have target player other than its controller create a token that's a copy of it, then you draw a card if an opponent created a token this way", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target player other than its controller", null) { Players = Side.Any, PlayersWho = (player, c) => c.Trigger?.Card is CardInstance token && c.Remember(token).ControllerId != player.PlayerId });
                var who = PlayerSet.Target(p._scope.Targets.Count - 1);
                return new OptionalMay("Let them create a copy of it?", new Script(c => SeldomOffer.ShareToken(c, who)));
            }),
            new Rule(@"until the end of defending player's next turn, that player gets two rad counters whenever they cast a spell|that player gets two rad counters whenever they cast a spell until the end of defending player's next turn", (p, m) => new Act(SeldomOffer.Irradiate)),
            new Rule(@"you may cast a spell with lesser mana value that shares a card type with it from your hand without paying its mana cost", (p, m) => p._scope.IsAboutCastSpell ? new Script(c => SeldomOffer.CastLesser(c, null)) : null),
        };

        private int AddOpponentOrBattle()
        {
            _scope.Targets.Add(new TargetSpec("target opponent or battle", new CardFilter("battle", "Battle")) { Players = Side.Opponent });
            return _scope.Targets.Count - 1;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomOfferPassages =
        {
            // Of two things joined by "then", only both together can be chosen.
            new Rule(@"You may (?<all>[^.]+, then [^.]+)\. Do this only once each turn\.", (p, m) =>
                p.ParseEffect(Wording.Capitalize(m.Groups["all"].Value) + ".") is Effect all ? new OptionalMay(Wording.Capitalize(m.Groups["all"].Value) + "?", all) { IsOncePerTurn = true } : null),
            new Rule(@"You may exile ~ from your graveyard\. If you do, (?<then>.+)", (p, m) =>
                p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value)) is Effect then ? new Script(c => SeldomOffer.ExileItself(c, then)) : null),
            new Rule(@"You may pay (?<cost>(?:\{[^}]+\})+) if (?<if>[^.]+)\. (?<then>When you do, .+)", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var pay = condition == null ? null : p.ParseEffect($"You may pay {m.Groups["cost"].Value}. {m.Groups["then"].Value}");
                return pay == null ? null : new Conditional(condition, pay);
            }),
            new Rule(@"You may choose a color\. If you do, (?<then>.+)", (p, m) =>
                p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value).Replace("protection from the chosen color", "protection from the color of your choice")) is Effect choose ? new OptionalMay("Choose a color?", choose) : null),
            // What each half targets is only chosen after the flip.
            new Rule(@"Flip a coin\. When you win the flip, (?<win>.+?) When you lose the flip, (?<lose>.+)", (p, m) =>
            {
                var win = p.ParseWhenYouDo(m.Groups["win"].Value);
                var lose = win == null ? null : p.ParseWhenYouDo(m.Groups["lose"].Value);
                return lose == null ? null : new FlipCoin(win, lose);
            }),
            new Rule(@"Mill a card\. You may play that card this turn\.", (p, m) => new Sequence(new Mill(PlayerSet.You, 1) { SelectsCards = true }, new AllowPlaying(CardSet.Selected, Duration.EndOfTurn))),
            new Rule(@"You may sacrifice an? (?<what>[A-Za-z ]+)\. If you do, (?<then>(?:mill (?:#) cards\. You may put .+? from among them|flip a coin\.) .+)", (p, m) =>
            {
                var cost = p.ParseCost("Sacrifice a " + m.Groups["what"].Value);
                var then = cost == null ? null : p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value));
                return then == null ? null : new Script(c => SeldomDeed.PayOr(c, cost, $"Sacrifice a {m.Groups["what"].Value}?", then, null));
            }),
            new Rule(@"(?:You )?mill (?<n>#|that many|X) cards\. You may put an? (?<a>[A-Za-z ]+?) card and/or an? (?<b>[A-Za-z ]+?) card from among them (?<to>into your hand|onto the battlefield)\.", (p, m) =>
            {
                var n = m.Groups["n"].Value.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? p._scope.ThatMuch ?? Amount.FromTrigger : p.ParseNumber(m.Groups["n"].Value);
                var (one, two) = (p.ParsePileCards(m.Groups["a"].Value + " card"), p.ParsePileCards(m.Groups["b"].Value + " card"));
                return n == null || one == null || two == null ? null : new Sequence(new Mill(PlayerSet.You, n) { SelectsCards = true },
                    new Script(c => SeldomOffer.TakeEach(c, new[] { one, two }, m.Groups["to"].Value.StartsWith("into", StringComparison.OrdinalIgnoreCase))));
            }),
            new Rule(@"Each player mills (?<n>#) cards\. You may exile a creature card from among the cards milled this way\. If you do, ~ becomes a copy of that card, except it has this ability\.", (p, m) =>
                p.With(m, n => new Sequence(new Mill(PlayerSet.Everyone, n) { SelectsCards = true }, new Script(SeldomOffer.BecomeMilled)))),
            new Rule(@"You may sacrifice up to (?<n>#) (?<what>[A-Z][a-z]+)s\. When you sacrifice one or more \k<what>s this way, each opponent sacrifices that many creatures of their choice\.", (p, m) =>
            {
                var filter = p.ParsePermanents($"{m.Groups["what"].Value} you control");
                p._scope.X = Amount.ThatMany;
                var then = p.ParseEffect("Each opponent sacrifices X creatures of their choice.");
                (p._scope.X, p._scope.UsesX) = (null, false);
                return filter == null || then == null ? null : p.With(m, n => new Script(c => SeldomOffer.SacrificeSome(c, filter, n.Evaluate(c), then)));
            }),
            new Rule(@"You may discard one or more (?<what>[a-z]+) cards\. When you do, return up to that many target (?<cards>[^.]+? cards) from your graveyard to your hand\.", (p, m) =>
            {
                var (filter, buried) = (p.ParsePileCards(m.Groups["what"].Value + " card"), p.ParsePileCards(Regex.Replace(m.Groups["cards"].Value, "cards$", "card", Options)));
                return filter == null || buried == null ? null : new Script(c => SeldomOffer.DiscardToReturn(c, filter, buried));
            }),
            new Rule(@"Look at (?<who>target (?:player|opponent))'s hand\. You may (?:choose|exile) an? (?<what>[a-z ]*?card) from it(?<until> until ~ leaves the battlefield)?\.(?<then> .+)?", (p, m) =>
            {
                var who = p.AddPlayerTarget(m.Groups["who"].Value.EndsWith("player", StringComparison.OrdinalIgnoreCase) ? TargetSpec.Player : TargetSpec.Opponent);
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                if (filter == null) return null;
                if (m.Groups["until"].Success) return m.Groups["then"].Success ? null : new Script(c => SeldomOffer.LookAndTake(c, who, filter, SeldomOffer.FromHand.ExileWhileHere));
                switch (m.Groups["then"].Value.Trim().ToLowerInvariant())
                {
                    case "if you do, that player discards that card, then draws a card.": return new Script(c => SeldomOffer.LookAndTake(c, who, filter, SeldomOffer.FromHand.Discard));
                    case "if you do, that player reveals the chosen card, puts it on the bottom of their library, then draws a card.": return new Script(c => SeldomOffer.LookAndTake(c, who, filter, SeldomOffer.FromHand.Bottom));
                    case "for as long as that card remains exiled, its owner may play it. a spell cast this way costs {2} more to cast.": return new Script(c => SeldomOffer.LookAndTake(c, who, filter, SeldomOffer.FromHand.ExileTaxed));
                    default: return null;
                }
            }),
            new Rule(@"Look at the top X cards of your library, where X is that spell's mana value\. You may cast a spell with mana value less than X from among them without paying its mana cost\. Put the rest on the bottom of your library in a random order\.", (p, m) =>
                p._scope.IsAboutCastSpell ? new Script(SeldomOffer.CastFromDepths) : null),
            new Rule(@"(?:Then if you cast it from your hand, )?exile cards from the top of your library until you exile a nonland card\. You may cast that card by paying an amount of \{E\} equal to its mana value rather than paying its mana cost\.", (p, m) =>
            {
                var cast = new Script(SeldomOffer.CastForEnergy);
                return m.Value.StartsWith("Then", StringComparison.OrdinalIgnoreCase) ? p.ParseCondition("you cast it from your hand") is Condition condition ? new Conditional(condition, cast) : null : (Effect)cast;
            }),
            new Rule(@"Counter (?<what>target [^.]+)\. If that spell is countered this way, exile it instead of putting it into its owner's graveyard\. You may cast that card without paying its mana cost for as long as it remains exiled\.", (p, m) =>
            {
                var counter = p.ParseEffect($"Counter {m.Groups["what"].Value}. If that spell is countered this way, exile it instead of putting it into its owner's graveyard.");
                return counter == null ? null : new Sequence(counter, new AllowPlaying(new CardSet("that card", c => c.MovedCards.Where(o => o.From == ZoneType.Stack && o.To == ZoneType.Exile).Select(o => c.State.GetCard(o.Card.CardId)).Where(o => o.Zone == ZoneType.Exile)), Duration.Permanent) { OnlySpells = true, IsFree = true });
            }),
            new Rule(@"You may collect evidence X\. When you do, (?<then>.+)", (p, m) =>
            {
                p._scope.X = new Amount("X", c => c.ChosenNumber);
                var when = p.ParseWhenYouDo(m.Groups["then"].Value, null);
                (p._scope.X, p._scope.UsesX) = (null, false);
                return when == null ? null : new Script(c => SeldomOffer.CollectEvidence(c, when));
            }),
            new Rule(@"You may copy a card exiled with ~\. If you do, you may cast the copy without paying its mana cost\.", (p, m) => p._isSpell ? null : new Script(SeldomOffer.CopyImprinted)),
            new Rule(@"You may exile any number of cards from your graveyard with (?<n>[a-z]+) or more card types among them\. If you do, put a permanent card from among them onto the battlefield with an? (?<type>[a-z]+) counter on it\.", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new Script(c => SeldomOffer.ExileForDelirium(c, n, m.Groups["type"].Value.ToLowerInvariant())) : null),
            new Rule(@"You may exile ~ and (?<n>[a-z]+) cards named ~ from your graveyard\. If you do, (?<then>.+)", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 && p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value)) is Effect then ? new Script(c => SeldomOffer.ExileNamesakes(c, n, then)) : null),
            new Rule(@"Tap all creatures target player controls\. You may pay any amount of \{E\}\. If you do, choose up to that many creatures tapped this way\. Put a stun counter on each of them\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => SeldomOffer.Suppress(c, who));
            }),
            new Rule(@"Pay any amount of mana\. Look at the top that many cards of your library(?<then>.+)", (p, m) => p.ParseEffect("You may pay {X}. If you do, look at the top X cards of your library" + m.Groups["then"].Value)),
            new Rule(@"You may pay \{1\} and exile it\. If you do, create (?<token>.+?)\. It gains ""When (?:~|this token) deals combat damage to a player, sacrifice it and return the exiled card to the battlefield tapped\.""", (p, m) =>
                p.ParseTokenDefinition(Regex.Replace(m.Groups["token"].Value, "^an? ", "", Options)) is Func<EffectContext, CardDefinition> token ? new Script(c => SeldomOffer.TurnIntoBat(c, token(c))) : null),
            new Rule(@"You may pay \{3\} and sacrifice it\. If you do, choose a land you control\. Then search your library for up to two basic land cards which have the same name as the chosen land, put them onto the battlefield tapped, then shuffle\.", (p, m) => new Script(SeldomOffer.Scout)),
            new Rule(@"You may remove an? (?<type>[+-]1/[+-]1|[a-z]+) counter from each of two creatures you control\. If you do, (?<then>.+)", (p, m) =>
                p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value)) is Effect then ? new Script(c => SeldomOffer.RemoveFromTwo(c, m.Groups["type"].Value, then)) : null),
            new Rule(@"Look at the top five cards of your library\. You may reveal a creature card with mana value 3 or less from among them\. You may put it onto the battlefield if it's your turn\. If you don't put it onto the battlefield, put it into your hand\. Put the rest on the bottom of your library in a random order\.", (p, m) => new Script(SeldomOffer.FindMouse)),
            new Rule(@"Look at the top card of your library\. You may reveal it if it's an? (?<what>[a-z]+) card\. (?<token>Create .+?) if you revealed it this way\. Then draw a card\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                var create = filter == null ? null : p.ParseSentence(m.Groups["token"].Value);
                return create == null ? null : new Sequence(new Script(c => SeldomOffer.ShowTop(c, filter, create)), new DrawCards(PlayerSet.You, 1));
            }),
            new Rule(@"Look at the top card of your library\. You may reveal that card\. If (?:a|an) (?<what>[^.]+? card(?: with [^.,]+?)?) is revealed this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                var then = filter == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => SeldomOffer.ShowTop(c, new CardFilter("card"), new Script(x => filter.Matches(x.Controller.Library[0], x) ? then.Run(x) : Enumerable.Empty<ChoiceRequest>())));
            }),
            new Rule(@"You may search your library for a basic land card and put it onto the battlefield tapped\. If you search your library this way, put ~ on the bottom of its owner's library, then shuffle\.", (p, m) => new Script(SeldomOffer.TradeForLand)),
            new Rule(@"You may search your library for an? (?<what>[a-z]+ card) and reveal it\. Put it onto the battlefield if its mana value is (?<n>\d+) or less\. Otherwise, put it into your hand\. If you search your library this way, shuffle\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => SeldomOffer.SearchAndPlace(c, filter, int.Parse(m.Groups["n"].Value))) : null),
            new Rule(@"Exile cards from the top of your library until you exile a nonland card, then put that card into your hand\. If the card's mana value is (?<n>\d+) or greater, repeat this process\. ~ deals 1 damage to you for each card put into your hand this way\.", (p, m) =>
                new Act(c => SeldomOffer.DigForMore(c, int.Parse(m.Groups["n"].Value)))),
            new Rule(@"Reveal cards from the top of your library until you reveal an? (?<what>[a-z ]+? card)\. Put that card onto the battlefield and the rest on the bottom of your library in a random order\. ~ deals damage to you equal to the number of cards revealed this way\.", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value) is CardFilter filter ? new Script(c => SeldomOffer.Reshape(c, filter)) : null),
            new Rule(@"You get \{E\}\. You may pay one or more \{E\}\. If you do, each creature you control with power equal to the amount of \{E\} paid this way gains indestructible until end of turn\.", (p, m) =>
                new Sequence(p.ParseSentence("You get {E}"), new Script(c => SeldomScripts.PayEnergy(c, null, 1, new Act(SeldomOffer.Protect), false)))),
            new Rule(@"You may cast a spell with lesser mana value that shares a card type with it from your hand without paying its mana cost\. If you don't, (?<else>.+)", (p, m) =>
                p._scope.IsAboutCastSpell && p.ParseEffect(Wording.Capitalize(m.Groups["else"].Value)) is Effect otherwise ? new Script(c => SeldomOffer.CastLesser(c, otherwise)) : null),
            new Rule(@"You and target opponent each flip a coin\. ~ deals 1 damage to each player whose coin comes up tails\. Repeat this process until both players' coins come up heads on the same flip\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                return new Act(c => SeldomOffer.ClashOfCoins(c, who));
            }),
            new Rule(@"You and defending player each discard a card or sacrifice a permanent\. You draw a card for each land card put into a graveyard this way\.", (p, m) => new Script(SeldomOffer.Waste)),
            new Rule(@"Put two quest counters on ~\. When you do, ~ deals damage equal to the number of quest counters on it to up to one target creature unless that creature's controller has ~ deal that much damage to them\.", (p, m) =>
                new Script(SeldomOffer.TakeAim)),
            new Rule(@"You may have (?<do>target opponent gain control of target permanent you control)\. When you do, (?<then>.+)", (p, m) =>
            {
                var give = p.ParseSentence("target opponent gains control of target permanent you control");
                var when = give == null ? null : p.ParseWhenYouDo(m.Groups["then"].Value, null);
                return when == null ? null : new OptionalMay("Give it to them?", new Sequence(give, when));
            }),
            new Rule(@"Until end of turn, you may play that card and you may spend mana as though it were mana of any color to cast it\. When you cast a spell this way, its owner loses life equal to its mana value\.", (p, m) =>
                (p._scope.That ?? p._scope.It ?? CardSet.Selected) is CardSet cards ? new Act(c => SeldomOffer.PlayWithPain(c, cards)) : null),
            new Rule(@"You may return one of them to its owner's hand\. If you do, (?<then>.+)", (p, m) =>
                (p._scope.Those ?? p._scope.It) is CardSet cards && p.ParseEffect(Wording.Capitalize(m.Groups["then"].Value)) is Effect then ? new Script(c => SeldomOffer.ReturnOneOf(c, cards, then)) : null),
        };
    }
}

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
    // What kept the last of the often played cards from being understood: small words between two sentences that were understood alone
    // ("for each of them", "among them", "that player's"), cards that are chosen without a target, protection from the card type of your
    // choice, and effects on whoever was dealt damage.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- The same in other words

        private static readonly (Regex From, string To)[] RemainingRewords = new[]
        {
            (@"\benter, for each of them, create a tapped token that's a copy of it\.", "enter, create a tapped token that's a copy of each of them."),
            (@"\bput (?:him|her) into (?:his|her) owner's library\b", "put it into its owner's library"),
            (@"\b(you may cast spells from your graveyard this turn), and if a card would\b", "$1. If a card would"),
            (@"\bpays mana equal to ([^.]+)\.", "pays {X}, where X is $1."),
            (@"\binstead copy it that many times plus an additional time\. You may choose new targets for the additional copy\.", "instead copy it that many times plus an additional time."),
            (@"^(Spells? .*?|.*? spells you cast .*?)have ""Cascade, cascade\.""$", "$1have cascade twice."),
            (@"\bfrom your graveyard, then draw a card\.$", "from your graveyard. Draw a card."),
            (@"\bShuffle this card into your library from your graveyard\.", "Shuffle this card into your library."),
            (@"\ba token that's a copy of a card exiled with ~", "a token that's a copy of the exiled card"),
            (@"\bUntil end of turn, for each nonland card type, you may cast a spell of that type\b", "Until end of turn, you may cast a spell of each nonland card type"),
            (@"\ban? (creature|land) card and/or an? (creature|land) card from among them onto the battlefield\. Put the rest on the bottom in a random order\.",
                "a $1 card and/or a $2 card from among them onto the battlefield. Put the rest on the bottom of your library in a random order."),
            (@"^(Whenever .+?), until end of turn, (that creature can't be blocked) by creatures your opponents control\.$", "$1, $2 this turn."),
            (@"\breturn (?:that|the) card to the battlefield under its owner's control\. Return this card to the battlefield attached to that creature at the beginning of the next end step\.",
                "return that card to the battlefield under its owner's control, and this card attached to it later.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex KickerOfX = new Regex(@"^Kicker \{X\}\. X can't be 0\.$", Options);
        private static readonly Regex CascadeTwice = new Regex(@"^(?<what>.+? spells you cast .*?)have cascade twice\.$", Options);
        private static readonly Regex SacrificesAny = new Regex("^As an additional cost to cast ~, you may sacrifice one or more (?<what>[a-z]+)\\. When you do, copy ~ for each [a-z]+ sacrificed this way\\.$", Options);
        private static readonly Regex XPerPlayer = new Regex("^X can't be greater than the number of players in the game\\.$", Options);
        private static readonly Regex FromCommandZone = new Regex(@"^(?<cost>(?:\{[^}]+\})+): Put ~ onto the battlefield from the command zone\.$", Options);
        private static readonly Regex ExilesOthersCards = new Regex("^If a card you didn't control would be put into an opponent's graveyard from anywhere, exile it instead\\.$", Options);
        private static readonly Regex AsItTransforms = new Regex("^As ~ transforms into [^\"]+?, (?<then>you get an emblem with .+)$", Options);
        private static readonly Regex ChoosesCardType = new Regex("^As ~ enters, choose a card type\\.$", Options);

        private bool TryRemainingLine(string line)
        {
            if (KickerOfX.IsMatch(line))
            {
                if (!TryLine("Kicker {X}")) return false;
                var kicker = _behavior.CastingOptions.FirstOrDefault(o => o.Name == "Kicker");
                if (kicker == null) return false;
                kicker.MinimumX = 1;
                return true;
            }
            var match = CascadeTwice.Match(line);
            if (match.Success) return TryBoth(match.Groups["what"].Value + "have cascade.", match.Groups["what"].Value + "have cascade.");
            match = SacrificesAny.Match(line);
            if (match.Success && _isSpell && !_hasX)
            {
                if (!TryLine($"As an additional cost to cast this spell, sacrifice X {match.Groups["what"].Value}.")) return false;
                AddTrigger(line, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Source), new CopyOnStack(StackTargets.OfTrigger, new Amount("what was sacrificed", c => c.Trigger?.Item?.X ?? 0)));
                return true;
            }
            if (XPerPlayer.IsMatch(line) && _hasX)
            {
                _behavior.GreatestX = state => state.Players.Count(p => !p.HasLost);
                return true;
            }
            match = FromCommandZone.Match(line);
            if (match.Success)
            {
                _behavior.Activated.Add(new ActivatedAbility(line, new Cost { Mana = ManaCost.Parse(match.Groups["cost"].Value) },
                    new Mode(line, new Script(c => c.Source.Zone == ZoneType.Command && c.IsSourceStillThere ? c.Game.PutOntoBattlefield(c.Source.InstanceId, c.ControllerId, false) : Enumerable.Empty<ChoiceRequest>())))
                {
                    Zone = ZoneType.Command
                });
                return true;
            }
            if (ExilesOthersCards.IsMatch(line))
            {
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    Replacement = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard)
                    {
                        Player = Side.Opponent, OnlyCards = true, Cards = new CardFilter("cards you don't control") { Where = (card, c) => (card.Zone != ZoneType.Battlefield && card.Zone != ZoneType.Stack) || card.ControllerId != c.ControllerId }
                    }
                });
                return true;
            }
            match = AsItTransforms.Match(line);
            if (match.Success)
            {
                var emblem = ParseEffect(match.Groups["then"].Value);
                if (emblem == null) return false;
                AddTrigger(line, new TriggerCondition(TriggerType.Transforms, TriggerSubject.Source), emblem);
                return true;
            }
            if (ChoosesCardType.IsMatch(line) && _behavior.ChoosesTypeFrom == null)
            {
                _behavior.ChoosesTypeFrom = CardTypesToChoose;
                return true;
            }
            return false;
        }

        /// <summary>The card types that a player may want to choose. (300.1)</summary>
        private static string[] CardTypesToChoose => new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };

        private bool ChoosesACardType => _behavior.ChoosesTypeFrom?.Contains("Planeswalker") == true;

        // ---------------------------------------------------------------- Amounts, conditions and events

        private Amount ParseRemainingAmount(string text)
        {
            if (Regex.IsMatch(text, "^the amount of damage those creatures dealt to that player$", Options))
            {
                return new Amount(text, c => DamageOfMoment(c).Sum(e => e.Amount));
            }
            var difference = Regex.Match(text, "^(?:the )?total mana value of (?:the )?(?:other )?spells you've cast this turn$", Options);
            if (difference.Success)
            {
                return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId && e.Card != c.Source).Sum(e => e.Snapshot?.ManaValue ?? e.Card.ManaValue));
            }
            return null;
        }

        /// <summary>The damage of one moment, of the player that the trigger is about, by the creatures that it is about.</summary>
        private static IEnumerable<TriggerEvent> DamageOfMoment(EffectContext c, bool ofAllPlayers = false)
        {
            var when = (c.Item?.Ability as TriggeredAbility)?.When;
            return c.Trigger == null ? Enumerable.Empty<TriggerEvent>() : c.State.History.Where(e => e.Type == c.Trigger.Type && !e.IsAllDamage && e.PlayerId != null && Equals(e.Moment, c.Trigger.Moment) &&
                (ofAllPlayers || e.PlayerId == c.Trigger.PlayerId) && (when?.Cards == null || (e.Snapshot != null ? when.Cards.MatchesSnapshot(e.Snapshot, c) : when.Cards.Matches(e.Card, c))));
        }

        private Amount ParseRemainingCount(string text)
        {
            if (Regex.IsMatch(text, "^card types? among cards discarded this way$", Options))
            {
                return new Amount(text, c => c.MovedCards.Where(m => m.From == ZoneType.Hand).SelectMany(m => m.Card.Looks.Types).Where(CardTypes.Contains).Distinct().Count());
            }
            if (Regex.IsMatch(text, "^opponents? dealt damage$", Options)) return new Amount(text, c => DamageOfMoment(c, ofAllPlayers: true).Where(e => e.PlayerId != c.ControllerId).Select(e => e.PlayerId).Distinct().Count());
            return null;
        }

        private Condition ParseRemainingCondition(string text)
        {
            if (ParseSceneCondition(text) is Condition scene) return scene;
            if (Regex.IsMatch(text, "^it's the first end step of the turn$", Options)) return new Condition(text, c => c.State.History.Count(e => e.Type == TriggerType.EndStep) <= 1);
            if (Regex.IsMatch(text, "^an opponent controls more lands than you$", Options))
            {
                return new Condition(text, c => PlayerSet.Opponents.Find(c).Any(p => p.Battlefield.Count(o => o.Effective.HasType("Land")) > c.Controller.Battlefield.Count(o => o.Effective.HasType("Land"))));
            }
            var counter = Regex.Match(text, "^it had an? (?<type>[a-z]+) counter on it$", Options);
            if (counter.Success)
            {
                var type = counter.Groups["type"].Value.ToLowerInvariant();
                return new Condition(text, c => c.Trigger?.Snapshot?.Counters.TryGetValue(type, out var n) == true && n > 0);
            }
            var ahead = Regex.Match(text, "^you have at least (?<n>\\d+) life more than your starting life total$", Options);
            if (ahead.Success) return new Condition(text, c => c.Controller.Life >= c.State.Rules.StartingLife + int.Parse(ahead.Groups["n"].Value));
            return null;
        }

        private List<TriggerCondition> ParseRemainingEvent(string text)
        {
            var match = Regex.Match(text, "^(?<rest>one or more lands enter under (?:an opponent's|your) control) without being played$", Options);
            if (match.Success)
            {
                return Demand(ParseEvent(match.Groups["rest"].Value.Replace("enter under an opponent's control", "your opponents control enter")),
                    (e, c) => !c.State.History.Any(p => p.Type == TriggerType.PlaysLand && p.Card == e.Card));
            }
            match = Regex.Match(text, "^one or more opponents lose life$", Options);
            if (match.Success) return One(new TriggerCondition(TriggerType.LoseLife) { Player = Side.Opponent, IsOncePerMoment = true });
            return null;
        }

        // ---------------------------------------------------------------- Kinds of cards

        private static readonly Regex RemainingQualifier = new Regex(@"^(?<noun>.+?) (?:(?<blocks>it's blocking)|that shares a permanent type with (?<shares>it)|(?<own>that doesn't have the same name as another permanent you control))$", Options);

        private bool AddRemainingQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = RemainingQualifier.Match(text);
            if (!match.Success) return false;
            if (match.Groups["shares"].Success)
            {
                if (!((_scope.That ?? _scope.It) is CardSet other)) return false;
                conditions.Add((card, c) => other.Recall(c).Any(o => TypesOfPermanents.Any(t => card.Effective.HasType(t) && c.Remember(o).Looks.HasType(t))));
            }
            else if (match.Groups["own"].Success) conditions.Add((card, c) => !c.Controller.Battlefield.Any(o => o != card && o.Name == card.Name));
            // Its blocker may have been sacrificed for the ability, so the fight itself is asked and not the table.
            else conditions.Add((card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true && c.State.History.Any(e => e.Type == TriggerType.IsBlockedBy && e.Card == card && e.Source == c.Source));
            text = match.Groups["noun"].Value;
            return true;
        }


        private static string[] TypesOfPermanents => new[] { "Artifact", "Battle", "Creature", "Enchantment", "Land", "Planeswalker" };

        // ---------------------------------------------------------------- Whole passages

        private static readonly Rule[] RemainingPassages =
        {
            new Rule(@"(?<first>(?:.+?\b)?add\b[^.]*\.(?: This mana can't be spent[^.]*\.)? Until end of turn, you don't lose this mana as steps and phases end\.) (?<rest>.+)", (p, m) => p.Then(m, p.ParseEffect(m.Groups["first"].Value))),
            new Rule(@"(?<first>add\b[^.]*)\. (?<limit>This mana can't be spent to cast non(?<type>[a-z]+) spells)\.(?<kept> Until end of turn, you don't lose this mana as steps and phases end\.)?", (p, m) =>
            {
                if (!(p.ParseSentence(m.Groups["first"].Value) is AddMana mana)) return null;
                var type = Capitalize(m.Groups["type"].Value.ToLowerInvariant());
                if (!CardTypes.Contains(type)) return null;
                mana.Restriction = new ManaRestriction($"not to cast non{type.ToLowerInvariant()} spells", use => use.Spell == null || use.IsSpellOf(type)) { AllowsOtherCosts = true };
                mana.IsKept = m.Groups["kept"].Success;
                return mana;
            }),
            new Rule(@"Choose artifact or enchantment\. Destroy all permanents of the chosen type\.(?<rest>.*)", (p, m) =>
                p.Then(m, new ModalChoice(PlayerSet.You, ("Destroy all artifacts", new DestroyPermanent(CardSet.All(new CardFilter("artifacts", "Artifact")))), ("Destroy all enchantments", new DestroyPermanent(CardSet.All(new CardFilter("enchantments", "Enchantment"))))))),
            // A choice, and not a target. The sentences after it say "it".
            new Rule(@"Choose (?:an?|(?<other>another)) (?<what>[^.]*?you control)\. (?<then>.+)", (p, m) =>
            {
                var filter = p.ParsePermanents((m.Groups["other"].Success ? "another " : "") + m.Groups["what"].Value);
                if (filter == null) return null;
                p._scope.Mention(CardSet.Selected);
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new ChooseCards(PlayerSet.You, filter, ZoneType.Battlefield, 1), new Conditional(new Condition("something was chosen", c => c.Selected.Count > 0), then));
            }),
            new Rule(@"Copy (?<what>target creature spell you control), except it isn't legendary if the spell is legendary\.", (p, m) =>
                p.ParseSentence($"Copy {m.Groups["what"].Value}") is CopyOnStack copy ? WithChanges(copy, new CopyChanges { IsNotLegendary = true }) : null),
            new Rule(@"If target player has fewer than nine poison counters, they get a number of poison counters equal to the difference\.", (p, m) =>
            {
                var who = p.ParsePlayers("target player");
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c).Where(o => o.PoisonCounters < 9)) c.Game.AddPoison(player.PlayerId, 9 - player.PoisonCounters);
                });
            }),
            new Rule(@"Choose a player with the most life or tied for most life\. Target creature can't be blocked by creatures that player controls this turn\.", (p, m) =>
                p.On(Regex.Match("target creature", "(?<cards>.+)"), cards => new Script(c => RemainingScripts.CannotBeBlockedByPlayer(c, cards)))),
            new Rule(@"Choose target opponent\. (?<when>Whenever a creature you control deals combat damage to that player this turn), (?<then>[^.]+)\.", (p, m) =>
            {
                var who = p.ParsePlayers("target opponent");
                var then = who == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c =>
                {
                    var hurt = who.Find(c).Select(o => o.PlayerId).ToList();
                    var when = new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, CardFilter.YourCreatures) { OnlyToPlayers = true, Fits = (e, _) => e.PlayerId is int id && hurt.Contains(id) };
                    return new SetUpTrigger(UpperFirst(m.Groups["then"].Value) + ".", when, then) { IsRepeated = true, IsOnlyThisTurn = true }.Run(c);
                });
            }),
            new Rule(@"Mill (?<n>[a-z]+) cards, then you may return (?<one>an? [^.,]+? card) or (?<two>an? [^.,]+? card) from your graveyard to your hand\.", (p, m) =>
            {
                var mill = p.ParseSentence($"Mill {m.Groups["n"].Value} cards");
                var either = p.EitherCard(m.Groups["one"].Value, m.Groups["two"].Value);
                return mill == null || either == null ? null : new Sequence(mill, new ChooseCards(PlayerSet.You, either, ZoneType.Graveyard, 1) { IsUpTo = true }, new ReturnToHand(CardSet.Selected));
            }),
            new Rule(@"If (?<if>[^,.]+), (?<then>prevent all [^.]+)\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var then = condition == null ? null : p.ParseEffect(UpperFirst(m.Groups["then"].Value) + ".");
                return then == null ? null : new Conditional(condition, then);
            }),
            new Rule(@"Until end of turn, you may look at the top card of your library any time and you may play cards from the top of your library\. If you cast a spell this way, pay life equal to its mana value rather than pay its mana cost\.", (p, m) =>
                new ChangeRules(new[]
                {
                    new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.SeesTopOfLibrary) { Player = Side.You } },
                    new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Library, ForLands = true, ForSpells = true, PaysLifeInstead = true } }
                }, Duration.EndOfTurn)),
            new Rule(@"Choose another target player\. ~ deals (?<much>damage equal to [^.]+?) to the chosen player\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("another target player", null) { Players = Side.Any, PlayersWho = (player, c) => c.Trigger?.PlayerId != player.PlayerId });
                p._scope.ThatPlayer = PlayerSet.Target(p._scope.Targets.Count - 1);
                return p.ParseSentence($"~ deals {m.Groups["much"].Value} to that player");
            }),
            new Rule(@"For each attacking creature, its owner puts it on their choice of the top or bottom of their library\.", (p, m) => new Script(c => RemainingScripts.OwnersPutAway(c, c.State.Battlefield.Where(o => c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true).ToList()))),
            new Rule(@"Sacrifice any number of (?<what>[a-z]+, [a-z]+, and/or tokens)\. Return that many (?<cards>[^.]+? cards) from your graveyard to the battlefield\.", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["cards"].Value, "cards$", "card"));
                var types = m.Groups["what"].Value.Split(',').Take(2).Select(t => ParseType(t.Trim().TrimEnd('s'))).ToList();
                if (filter == null || types.Contains(null)) return null;
                var what = new CardFilter(m.Groups["what"].Value) { Side = Side.You, Where = (card, _) => card.IsToken || types.Any(card.Effective.HasType) };
                return new Script(c => RemainingScripts.SacrificeAndReturn(c, what, filter));
            }),
            new Rule(@"(?<all>All creatures gain [^.]+ until end of turn\.) Players gain hexproof until end of turn\. Players can't lose life this turn and players can't lose the game or win the game this turn\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["all"].Value);
                var last = p.ParseEffect("Players can't lose life this turn and players can't lose the game or win the game this turn.");
                return first == null || last == null ? null : new Sequence(first,
                    new ChangeRules(new[] { new StaticAbility("Players have hexproof.") { Rule = new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.Any, Keyword = Keyword.Hexproof } } }, Duration.EndOfTurn), last);
            }),
            new Rule(@"Exile target permanent you control\. Return that card to the battlefield under its owner's control at the beginning of the next end step\. If it enters as a creature, it enters with an additional \+1/\+1 counter on it\.", (p, m) =>
                p.On(Regex.Match("target permanent you control", "(?<cards>.+)"), cards => new Sequence(new ExilePermanent(cards) { SelectsCards = true },
                    new SetUpTrigger("Return it to the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(c => RemainingScripts.ReturnGrown(c, _ => (CounterType.PlusOnePlusOne, "Creature"))))))),
            new Rule(@"Exile any number of target creatures and/or planeswalkers you control\. At the beginning of the next end step, return each of them to the battlefield under its owner's control\. Each of them enters with an additional \+1/\+1 counter on it if it's a creature and an additional loyalty counter on it if it's a planeswalker\.", (p, m) =>
                p.On(Regex.Match("any number of target creatures and/or planeswalkers you control", "(?<cards>.+)"), cards => new Sequence(new ExilePermanent(cards) { SelectsCards = true },
                    new SetUpTrigger("Return them to the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(c => RemainingScripts.ReturnGrown(c, card => card.IsCreature ? (CounterType.PlusOnePlusOne, "Creature") : ("loyalty", "Planeswalker"))))))),
            new Rule(@"Return it to the battlefield with one fewer (?<type>[a-z]+) counter on it at the beginning of the next end step\.", (p, m) =>
            {
                var type = m.Groups["type"].Value.ToLowerInvariant();
                return new Script(c => RemainingScripts.ReturnWithFewer(c, type));
            })
        };

        private static CopyOnStack WithChanges(CopyOnStack copy, CopyChanges changes)
        {
            copy.Changes = changes;
            return copy;
        }

        /// <summary>"A non-Avatar creature card or a planeswalker card".</summary>
        private CardFilter EitherCard(string one, string two)
        {
            var filters = new[] { one, two }.Select(t => ParsePileCards(Regex.Replace(t, "^an? ", "", Options))).ToList();
            return filters.Contains(null) ? null : new CardFilter($"{one} or {two}") { Where = (card, c) => filters.Any(f => f.Matches(card, c)) };
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Regex DoesOpponent = new Regex("^an opponent (?<does>(?:draws|gains|creates|discards|loses|mills) [^,]+)$", Options);
        private static readonly Regex AddsEndStep = new Regex("^there is an additional end step after this step$", Options);
        private static readonly Regex ShareType = new Regex("^(?<n>two|three) target creatures you control that share a creature type (?<does>.+)$", Options);
        private static readonly Regex ConvokersConnive = new Regex("^each creature that convoked ~ connives$", Options);

        private Effect ParseRemainingSentence(string text)
        {
            var match = DoesOpponent.Match(text);
            if (match.Success)
            {
                var before = _scope.ThatPlayer;
                _scope.ThatPlayer = ChooseOpponent.Chosen;
                var does = ParseSentence("that player " + match.Groups["does"].Value);
                _scope.ThatPlayer = before;
                return does == null ? null : new Sequence(new ChooseOpponent(PlayerSet.Opponents, false), does);
            }
            if (AddsEndStep.IsMatch(text)) return new Act(c => c.Game.AddEndStep());
            match = ShareType.Match(text);
            if (match.Success)
            {
                var first = _scope.Targets.Count;
                var does = ParseSentence($"{match.Groups["n"].Value} target creatures you control {match.Groups["does"].Value}");
                if (does == null) return null;
                foreach (var target in _scope.Targets.Skip(first)) target.SharesCreatureType = true;
                return does;
            }
            if (ConvokersConnive.IsMatch(text)) return new Connive(new CardSet("the creatures that convoked it", c => c.Source.Convokers.Where(o => o.Card.Zone == ZoneType.Battlefield && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card)), 1);
            return null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] RemainingStaticRules =
        {
            new StaticRule(@"Whenever (?<what>an? [a-z ]+?) is tapped for mana(?<color> of the chosen color)?, its controller adds (?:an additional )?(?:one mana of (?<same>any type that land produced|that color))", (p, m) =>
            {
                var cards = p.ParsePermanents(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var isColor = m.Groups["color"].Success;
                if (cards == null || isColor != m.Groups["same"].Value.Equals("that color", StringComparison.OrdinalIgnoreCase) || (isColor && !p._choosesColor)) return null;
                return Only(m, new RuleChange(RuleType.ExtraMana) { Player = Side.Any, Cards = cards, AddsSameMana = !isColor, AddsChosenColor = isColor, OnlyForChosenColor = isColor });
            }),
            new StaticRule(@"Whenever a land with the same name as the exiled card is tapped for mana, its controller adds one mana of any type that land produced", (p, m) => Only(m, new RuleChange(RuleType.ExtraMana)
            {
                Player = Side.Any, AddsSameMana = true, Cards = new CardFilter("lands named like the exiled card", "Land") { Where = (card, c) => FindExiledWith(c).Any(o => o.Zone == ZoneType.Exile && o.Name == card.Name) }
            })),
            new StaticRule(@"If you tap a basic land for mana, it produces (?<n>twice|three times) as much of that mana instead", (p, m) => Only(m,
                new RuleChange(RuleType.ExtraMana) { Player = Side.You, Cards = new CardFilter("basic lands") { AllOf = new[] { "Basic", "Land" } }, Times = m.Groups["n"].Value.StartsWith("tw", StringComparison.OrdinalIgnoreCase) ? 2 : 3 })),
            new StaticRule(@"Whenever you tap an artifact token for mana, add one mana of any type that artifact token produced", (p, m) => Only(m,
                new RuleChange(RuleType.ExtraMana) { Player = Side.You, Cards = new CardFilter("artifact tokens", "Artifact") { IsToken = true }, AddsSameMana = true })),
            new StaticRule(@"Spells you cast that share a card type with the exiled card cost \{(?<n>\d+)\} less to cast", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    CostChange = new CostChange(new CardFilter("spells that share a card type with the exiled card")
                    {
                        Where = (card, c) => FindExiledWith(c).Any(o => o.Zone == ZoneType.Exile && LibraryPiles.Share(card.Effective, o.Effective, "card type"))
                    }, Side.You, ManaCost.Parse($"{{{m.Groups["n"].Value}}}"))
                }
            }),
            new StaticRule(@"(?<you>You and )?(?<what>creatures you control) have protection from the chosen card type", (p, m) =>
            {
                var filter = p.ChoosesACardType ? p.ParsePermanents(m.Groups["what"].Value) : null;
                if (filter == null) return null;
                var all = new List<StaticAbility>
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Matching, Cards = filter,
                        Change = new Modification { KeywordsOf = c => c.Source.ChosenType == null ? Enumerable.Empty<string>() : new[] { ProtectionFromType(c.Source.ChosenType) } }
                    }
                };
                if (m.Groups["you"].Success)
                {
                    // One for each type, because a player's keywords are fixed.
                    all.AddRange(CardTypesToChoose.Select(type => new StaticAbility(m.Value)
                    {
                        Rule = new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = ProtectionFromType(type) }, Condition = new Condition("the chosen type is " + type, c => c.Source.ChosenType == type)
                    }));
                }
                return all.ToArray();
            }),
            new StaticRule(@"~ has all activated abilities of all creatures your opponents control\. You may spend mana as though it were mana of any color to activate those abilities", (p, m) => new[]
            {
                new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { ActivatedOf = c => c.State.Battlefield.Where(o => o.IsCreature && o.ControllerId != c.ControllerId && o != c.Source) } },
                new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.SpendsManaAsAnyColor) { Player = Side.You, ForAbilities = true, Cards = new CardFilter("~") { Where = (card, c) => card == c.Source } } }
            }),
            new StaticRule(@"creatures your opponents control can be the targets of spells and abilities as though they didn't have hexproof\. Ward abilities of those creatures don't trigger", (p, m) =>
                Only(m, new RuleChange(RuleType.IgnoresHexproof) { Player = Side.You, Cards = new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent }, IgnoresWard = true }))
        };

        private static string ProtectionFromType(string type) => Keyword.ProtectionFrom + (type == "Sorcery" ? "sorceries" : type.ToLowerInvariant() + "s");
    }
}

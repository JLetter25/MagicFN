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
    // Wordings that only one or two of the often played cards have. What can be read as a pattern is a pattern, with the names,
    // numbers and kinds of cards left open.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] LastTextRewords = new[]
        {
            (@"\bwith a mana cost that contains \{X\}", "with {X} in its mana cost")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Lines

        private static readonly Regex LandMayhem = new Regex(@"^Mayhem\.?$", Options);
        private static readonly Regex NoCopies = new Regex(@" This ability can't be copied(?:\.| and(?= X can't be 0\.))", Options);
        private static readonly Regex CopiesWhatHasX = new Regex(@"^Whenever you cast an? (?<spell>[a-z ]+ spell) or activate an ability, if that spell's mana cost or that ability's activation cost contains \{X\}, copy that spell or ability(?:\. You| and you) may choose new targets for the copy\.$", Options);
        private static readonly Regex CannotBeAttackedAndHas = new Regex(@"^(?<if>As long as [^,]+), ~ can't be attacked and has (?<quote>"".+"")\.?$", Options);
        private static readonly Regex LooksLikeExiled = new Regex(@"^As long as a card exiled with ~ is a creature card, ~ has the power, toughness, and creature types of the last creature card exiled with (?:~|it)\. It's still an? [A-Z][a-z]+\.$", Options);
        private static readonly Regex ExchangesText = new Regex(@"^As ~ enters, you may exchange (?:his|her|its|their) text box and another creature's\.$", Options);
        private static readonly Regex RaisesDamage = new Regex(@"^If an? (?<what>[^,]+?) (?:source )?you control would deal an amount of noncombat damage less than ~'s power to an opponent, that source deals damage equal to ~'s power instead\.$", Options);
        private static readonly Regex NamesHost = new Regex(@"^(?<rest>Enchanted creature [^""]+?) named (?<name>[^.""]+)\.$", Options);
        private static readonly Regex LessForStack = new Regex(@"^~ costs \{(?<n>\d+)\} less to cast if it targets a spell or ability that targets (?<what>an? [^.]+)\.$", Options);

        private static readonly Regex LibraryInsteadOfGraveyard = new Regex(@"^If an effect causes you to discard a card, discard it, but you may put it on top of your library instead of into your graveyard\.$", Options);
        private static readonly Regex TriggersWhenPrevented = new Regex(@"^(?<first>If [^.]+?, prevent that damage\.) When damage is prevented this way, (?<then>.+)$", Options);

        /// <summary>For "Equip worthy {1}": a legendary creature that is no Villain and is red, white or both.</summary>
        private static CardFilter WorthyCreature => new CardFilter("worthy creature", "Creature")
        {
            Where = (card, _) => card.Effective.HasType("Legendary") && !card.Effective.HasType("Villain") && (card.Effective.Colors.Contains(ManaType.R) || card.Effective.Colors.Contains(ManaType.W))
        };

        private bool TryLastTextLine(string line)
        {
            // On a land, mayhem has no cost, because lands are played and not cast.
            if (_typeLine.Contains("Land") && LandMayhem.IsMatch(line))
            {
                _behavior.PlaysFromGraveyardIf = DiscardedThisTurn;
                return true;
            }
            if (LibraryInsteadOfGraveyard.IsMatch(line))
            {
                _behavior.Statics.Add(new StaticAbility(line) { Rule = new RuleChange(RuleType.DiscardsOntoLibrary) { Player = Side.You } });
                return true;
            }
            if (ExchangesText.IsMatch(line))
            {
                (_behavior.Enters = _behavior.Enters ?? new EntersRule()).ExchangesText = true;
                return true;
            }
            if (LooksLikeExiled.IsMatch(line))
            {
                CardInstance Last(EffectContext c) => FindExiledWith(c.State, c.Source).LastOrDefault(o => o.Zone == ZoneType.Exile && !o.IsHidden && o.Face.IsCreature);
                _behavior.Statics.Add(new StaticAbility(line)
                {
                    AppliesTo = TriggerSubject.Source,
                    Condition = new Condition("a creature card is exiled with it", c => Last(c) != null),
                    Change = new Modification
                    {
                        SetPower = new Amount("that card's power", c => Last(c)?.Power ?? 0), SetToughness = new Amount("that card's toughness", c => Last(c)?.Toughness ?? 0),
                        TypesOf = c => Last(c) is CardInstance card ? Subtypes.CreatureTypes.Where(card.Effective.HasType) : Array.Empty<string>()
                    }
                });
                return true;
            }
            if (CannotBeAttackedAndHas.Match(line) is var both && both.Success)
            {
                return TryStatic($"{both.Groups["if"].Value}, ~ can't be attacked.") && TryStatic($"{both.Groups["if"].Value}, ~ has {both.Groups["quote"].Value}");
            }
            if (CopiesWhatHasX.Match(line) is var copies && copies.Success)
            {
                const string copy = " and you may choose new targets for the copy.";
                if (!TryTrigger($"Whenever you cast an {copies.Groups["spell"].Value} with {{X}} in its mana cost, copy that spell{copy}")) return false;
                _scope = new Scope();
                return TryTrigger($"Whenever you activate an ability with {{X}} in its activation cost, copy that ability{copy}");
            }
            var prevented = TriggersWhenPrevented.Match(line);
            if (prevented.Success)
            {
                var count = _behavior.Statics.Count;
                if (!TryStatic(prevented.Groups["first"].Value) || _behavior.Statics.Count != count + 1 || _behavior.Statics[count].Rule?.Prevents != true) return false;
                _scope.ThatMuch = Amount.ThatMany;
                _scope.Mention(CardSet.Source);
                var then = ParseWhenYouDo(prevented.Groups["then"].Value);
                if (then == null) return false;
                _behavior.Statics[count].Rule.Worth = 1;
                _behavior.Statics[count].Rule.WhenPrevented = (game, c, _, __, amount) =>
                {
                    c.LastAmount = amount;
                    then.SetUp(game, c);
                };
                return true;
            }
            var match = RaisesDamage.Match(line);
            if (match.Success)
            {
                // A source can be a spell as well.
                var filter = ParseDamageSource(match.Groups["what"].Value + " source you control");
                if (filter == null) return false;
                _behavior.Statics.Add(new StaticAbility(line) { Rule = new RuleChange(RuleType.Damage)
                {
                    OnlyNoncombat = true, OnlyToPlayers = true, Harmed = Side.Opponent, Player = Side.You, Cards = filter, RaisesTo = Amount.PowerOf(CardSet.Source)
                } });
                return true;
            }
            match = NamesHost.Match(line);
            if (match.Success)
            {
                if (!TryStatic(match.Groups["rest"].Value + ".")) return false;
                _behavior.NewNameOfHost = match.Groups["name"].Value;
                return true;
            }
            match = LessForStack.Match(line);
            if (match.Success)
            {
                var wanted = ParseTargetOfCost(match.Groups["what"].Value);
                if (wanted == null || !_isSpell) return false;
                var less = int.Parse(match.Groups["n"].Value);
                _behavior.CostsLessForStackTarget = (item, c) => item.Targets.Any(t => t.CardId is int id && c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && wanted.Matches(card, c)) ? less : 0;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex CausesItsOwn = new Regex("^an? (?<who>.+?) (?:(?<attacks>attacking)|entering(?: under (?<side>your|an opponent's) control)?) causes a triggered ability of that creature to trigger$", Options);
        private static readonly Regex EnterWithIt = new Regex("^~ and/or one or more (?<what>other .+?) enter$", Options);
        private static readonly Regex BrokenTruce = new Regex("^you attack enchanted (?:opponent|player) or a planeswalker they control or when they attack you or a planeswalker you control$", Options);

        private List<TriggerCondition> ParseLastTextEvent(string text)
        {
            if (text.Equals("you activate an ability with {X} in its activation cost", StringComparison.OrdinalIgnoreCase))
            {
                return One(new TriggerCondition(TriggerType.ActivatesAbility) { Player = Side.You, Fits = (e, _) => e.Item?.Ability is ActivatedAbility ability && ability.Cost.Mana?.XCount > 0 });
            }
            var match = CausesItsOwn.Match(text);
            if (match.Success)
            {
                var filter = ParsePermanents(match.Groups["who"].Value);
                if (filter == null) return null;
                if (match.Groups["side"].Success) filter.Side = match.Groups["side"].Value.StartsWith("y", StringComparison.OrdinalIgnoreCase) ? Side.You : Side.Opponent;
                _scope.Mention(CardSet.TriggerCard);
                var cause = match.Groups["attacks"].Success ? TriggerType.Attacks : TriggerType.EntersBattlefield;
                return One(new TriggerCondition(TriggerType.CausesTrigger, TriggerSubject.Matching, filter) { Fits = (e, _) => e.Cause == cause });
            }
            match = EnterWithIt.Match(text);
            if (!match.Success) return null;
            var others = ParsePermanents(match.Groups["what"].Value);
            if (others == null) return null;
            var all = new CardFilter(text) { Where = (card, c) => card == c.Source || others.Matches(card, c) };
            _scope.Mention(TogetherWithTrigger(TriggerType.EntersBattlefield, all));
            _scope.Those = _scope.It;
            return One(new TriggerCondition(TriggerType.EntersBattlefield, TriggerSubject.Matching, all) { IsOncePerMoment = true });
        }

        /// <summary>For Tenuous Truce: an attack by its controller on the enchanted player, or the other way around.</summary>
        private static List<TriggerCondition> ParseTruceEvent(string text) => !BrokenTruce.IsMatch(text) ? null : One(new TriggerCondition(TriggerType.Attacks, TriggerSubject.Matching, new CardFilter("creatures"))
        {
            IsOncePerMoment = true,
            Fits = (e, c) => FindAttack(e, c) is AttackingCreature attack && (attack.Target.PlayerId != null || (attack.Target.CardId is int id && c.State.GetCard(id).IsPlaneswalker)) &&
                (e.Card.ControllerId == c.ControllerId ? IsEnchanted(c, attack.DefendingPlayerId) : IsEnchanted(c, e.Card.ControllerId) && attack.DefendingPlayerId == c.ControllerId)
        });

        // ---------------------------------------------------------------- Conditions and amounts

        private static readonly Regex AsItWasCast = new Regex("^(?<what>the .+) you controlled as you cast (?:~|it)$", Options);

        /// <summary>"The greatest power among creatures you controlled as you cast ~": worked out when it is cast, and kept.</summary>
        private Amount ParseLastTextAmount(string text)
        {
            var match = AsItWasCast.Match(text);
            if (!match.Success || !_isSpell || _behavior.NotedAsCast != null) return null;
            _behavior.NotedAsCast = ParseExpression(match.Groups["what"].Value + " you control");
            return _behavior.NotedAsCast == null ? null : new Amount(text, c => c.Item?.Noted ?? 0);
        }

        private static readonly Regex NoCountersOnIt = new Regex(@"^there are no (?<type>[a-z]+|[+-]1/[+-]1) counters on ~$", Options);
        private static readonly Regex NoManaSpent = new Regex("^none of them were cast or no mana was spent to cast them$", Options);
        private static readonly Regex ColoredDamageThisTurn = new Regex(@"^(?<what>[a-z]+) sources you controlled dealt (?<n>\d+) or more noncombat damage this turn$", Options);

        private Condition ParseLastTextCondition(string text)
        {
            if (NoManaSpent.IsMatch(text) && _scope.Those is CardSet entered) return new Condition(text, c => entered.Recall(c).All(card => !(card.ManaSpent?.Count > 0)));
            if (NoCountersOnIt.IsMatch(text)) return ParseCondition(NoCountersOnIt.Replace(text, "~ has no ${type} counters on it"));
            var match = ColoredDamageThisTurn.Match(text);
            if (!match.Success || !ManaCost.TryParseColor(Capitalize(match.Groups["what"].Value), out var color)) return null;
            var least = int.Parse(match.Groups["n"].Value);
            return new Condition(text, c => c.State.History.Where(e => e.Type == TriggerType.DealsDamage && e.IsAllDamage && !e.IsCombatDamage && e.Snapshot != null &&
                e.Snapshot.ControllerId == c.ControllerId && e.Snapshot.Looks.Colors.Contains(color)).Sum(e => e.Amount) >= least);
        }

        // ---------------------------------------------------------------- What spells and abilities do

        /// <summary>Noted on a creature that adapts as though it had no +1/+1 counters, the next time this turn.</summary>
        private const string AdaptsFreely = "adapts freely";

        private static readonly Regex DoublesX = new Regex("^double the value of X$", Options);
        private static readonly Regex NotesMana = new Regex("^note the type of mana spent to pay this activation cost$", Options);

        private Effect ParseLastTextSentence(string text)
        {
            if (DoublesX.IsMatch(text) && _scope.IsAboutCastSpell)
            {
                return new Act(c =>
                {
                    if (!(c.Trigger?.Item is StackItem spell)) return;
                    spell.X *= 2;
                    c.State.GetCard(spell.SourceCardId).SpellX = spell.X;
                });
            }
            return !NotesMana.IsMatch(text) ? null : new Act(c =>
            {
                if (c.IsSourceStillThere && c.Item.ManaSpent?.Count > 0) c.Source.NotedMana = c.Item.ManaSpent[0];
            });
        }

        private static readonly Regex LastNotedType = new Regex("^add one mana of ~'s last noted type$", Options);

        private static List<ManaOption> ParseNotedMana(string text) => !LastNotedType.IsMatch(text) ? null :
            Colors.Concat(new[] { ManaType.C }).Select(m => new ManaOption(m) { Condition = new Condition("the noted type", c => c.Source.NotedMana == m) }).ToList();

        private static readonly Rule[] LastTextPassages =
        {
            // Yedora, Grave Gardener
            new Rule(@"You may return (?<cards>it|that card) to the battlefield face down under its owner's control\. It's a Forest land\.", (p, m) => p.On(m, cards => new Script(c => LastTextScripts.ReturnAsForest(c, cards)))),
            // Bumi, Unleashed
            new Rule(@"(?<first>(?:.+ )?After this (?:main )?phase, there is an additional combat phase\.) Only (?<what>[a-z ]+) can attack during that combat phase\.", (p, m) =>
            {
                var (first, filter) = (p.ParseEffect(m.Groups["first"].Value), p.ParsePermanents(m.Groups["what"].Value));
                return first == null || filter == null ? null : new Act(c => LastTextScripts.AddCombatOnlyFor(c, first, filter));
            }),
            // Court of Vantress
            new Rule(@"Choose (?<cards>up to one other target [^.]+)\.(?<rest> .+)", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                if (cards == null) return null;
                p._scope.Mention(cards);
                var cases = Regex.Split(m.Groups["rest"].Value.Trim(), @"(?<=\.) (?=If )");
                if (cases.Length == 1) return p.Then(m, new Nothing());
                // "If you're the monarch, ... a copy of it. If you're not, ... a copy of it": both are about what was chosen, not about the new token.
                var effects = cases.Select(text => { p._scope.Mention(cards); return p.ParseEffect(text); }).ToArray();
                return effects.Contains(null) ? null : new Sequence(effects);
            }),
            // Out of the Tombs
            new Rule(@"(?<return>Return an? (?<what>[^.]+? card) from your graveyard to the battlefield)\. If you can't, (?<then>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var noun = p.ParseNoun(m.Groups["what"].Value);
                var does = noun == null || !noun.IsCard || noun.HasOpenLimit ? null : p.ParseSentence(m.Groups["return"].Value);
                var then = does == null ? null : p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : p.Then(m, new Conditional(new Condition("there is such a card", c => c.Controller.Graveyard.Any(o => noun.Filter.Matches(o, c))), does, then));
            }),
            // Gogo, Mysterious Mime
            new Rule(@"You may have ~ become (?<copy>a copy of another target creature [^.]+)\. If you do, ~ and that creature each (?<then>[^.]+)\.", (p, m) =>
            {
                var copy = p.ParseSentence("~ becomes " + m.Groups["copy"].Value);
                if (copy == null || p._scope.Targets.Count != 1) return null;
                var other = CardSet.Target(0);
                var both = new CardSet("those creatures", c => CardSet.Source.Find(c).Concat(other.Find(c)).ToList());
                p._scope.Mention(both);
                p._scope.Those = both;
                var then = p.ParseSentence("Those creatures " + m.Groups["then"].Value);
                return then == null ? null : new OptionalMay($"Have ~ become {m.Groups["copy"].Value}?", new IfYouDo(copy, then));
            }),
            // Ifrit, Warden of Inferno
            new Rule(@"(?<first>.+\.) If ~ has (?<n>[a-z]+) or more (?<type>[a-z]+) counters on (?:it|him|her), exile (?:it|him|her), then return (?:it|him|her) to the battlefield(?: \(front face up\)| )?\.", (p, m) =>
            {
                var (first, n, type) = (p.ParseEffect(m.Groups["first"].Value), ParseWord(m.Groups["n"].Value.ToLowerInvariant()), m.Groups["type"].Value);
                return first == null || n < 1 ? null : new Sequence(first, new Conditional(new Condition("enough counters", c => c.IsSourceStillThere && c.Source.GetCounters(type) >= n), new Script(LastTextScripts.ReturnItself)));
            }),
            // Comet Storm
            new Rule(@"Choose any target, then choose another target for each time ~ was kicked\. ~ deals (?<n>#) damage to each of them\.", (p, m) => p.With(m, n =>
            {
                var start = p._scope.Targets.Count;
                var times = TimesPaid(Keyword.Kicker);
                var kicked = new Amount("the times it was kicked", c => c.AnnouncedTimes?.Invoke(Keyword.Kicker) ?? times.Evaluate(c));
                for (var i = 0; i < MaximumTargets; i++)
                {
                    var target = TargetSpec.AnyTarget;
                    (target.IsDistinct, target.IsOptional, target.NeedsX, target.Number) = (true, i > 0, i, kicked);
                    p._scope.Targets.Add(target);
                }
                return new Act(c => c.Game.DealDamage(c.Source.InstanceId, c.Targets.Skip(start).Take(MaximumTargets).Where(t => !t.IsNone).ToList(), n.Evaluate(c)));
            })),
            // Wheel of Misfortune
            new Rule(@"Each player secretly chooses a number 0 or greater, then all players reveal those numbers simultaneously and determine the highest and lowest numbers revealed this way\. ~ deals damage equal to the highest number to each player who chose that number\. Each player who didn't choose the lowest number (?<then>discards their hand, then draws (?<n>[a-z]+) cards)\.", (p, m) =>
            {
                var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return count < 1 ? null : new Script(c => LastTextScripts.SecretNumbers(c, count));
            }),
            // Explore the Vastlands
            new Rule(@"Each player looks at the top (?<n>[a-z]+) cards of their library and may reveal an? (?<one>[a-z ]+?) card and/or an? (?<two>[a-z ]+?) card from among them\. Each player puts the cards they revealed this way into their hand and the rest on the bottom of their library in a random order\.(?<rest>.*)", (p, m) =>
            {
                var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                var (one, two) = (p.ParseNoun(m.Groups["one"].Value + " card"), p.ParseNoun(m.Groups["two"].Value + " card"));
                if (count < 1 || one == null || two == null || !one.IsCard || !two.IsCard || one.HasZone || two.HasZone) return null;
                return p.Then(m, new Script(c => LastTextScripts.EachTakesTwoKinds(c, count, one.Filter, two.Filter)));
            }),
            // Goblin Welder
            new Rule(@"Choose target (?<what>[a-z]+) a player controls and target \k<what> card in that player's graveyard\. If both targets are still legal as (?:this ability|~) resolves, that player simultaneously sacrifices the \k<what> and returns the \k<what> card to the battlefield\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                if (filter == null) return null;
                var index = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value}", new CardFilter(filter.Text)
                {
                    // Without a card in the graveyard there would be no second target.
                    Where = (card, c) => filter.Matches(card, c) && c.State.GetPlayer(card.ControllerId).Graveyard.Any(o => filter.Matches(o, c))
                }));
                p._scope.Targets.Add(new TargetSpec($"target {m.Groups["what"].Value} card in that player's graveyard", filter, ZoneType.Graveyard)
                {
                    FitsAfter = (target, before, state) => target.CardId is int id && before.Count > index && before[index].CardId is int first && state.GetCard(id).OwnerId == state.GetCard(first).ControllerId
                });
                return new Script(c => LastTextScripts.Weld(c, index));
            }),
            // Druid Class
            new Rule(@"(?<cards>target land you control) becomes a creature with (?<keywords>[^"".]+?) and ""(?<quoted>[^""]+)"" It's still a land\.", (p, m) =>
            {
                var (keywords, abilities, cards) = (ParseKeywords(m.Groups["keywords"].Value), ParseQuoted(m.Groups["quoted"].Value), p.ParseCards(m.Groups["cards"].Value));
                if (keywords == null || abilities == null || cards == null || abilities.Power == null || abilities.Toughness == null) return null;
                return new ChangeUntilEot(cards, c =>
                {
                    // What is counted later is what its controller has then, and not what is there now.
                    var land = cards.Find(c).FirstOrDefault();
                    Amount OfLand(Amount amount) => new Amount(amount.Text, _ => land == null ? 0 : amount.Evaluate(new EffectContext(c.State, land, land.ControllerId)));
                    return new Modification { AddTypes = new[] { "Creature" }, Keywords = keywords, Abilities = abilities, SetPower = OfLand(abilities.Power), SetToughness = OfLand(abilities.Toughness) };
                }) { Duration = Duration.Permanent };
            }),
            // Gift of Immortality
            new Rule(@"(?<first>Return that card to the battlefield[^.]*\.) Return ~ to the battlefield attached to that creature at the beginning of the next end step\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                return first == null ? null : new Sequence(first, new Script(LastTextScripts.ReturnAttachedLater));
            }),
            // Lightning, Army of One
            new Rule(@"Until your next turn, if a source would deal damage to that player or a permanent that player controls, it deals double that damage instead\.", (p, m) =>
            {
                var who = p.ParsePlayers("that player");
                return who == null ? null : new Act(c =>
                {
                    foreach (var player in who.Find(c)) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.Damage) { Times = 2, HarmedSideOf = player.PlayerId } }, Duration.UntilYourNextTurn);
                });
            }),
            // Fighter Class
            new Rule(@"(?<upto>Up to one )?(?<cards>target creature[^.]*?) blocks (?<whom>it|~|that creature) this combat if able\.", (p, m) =>
            {
                var whom = m.Groups["whom"].Value == "~" ? p._scope.This : p._scope.That ?? p._scope.It;
                var cards = whom == null ? null : p.ParseCards(m.Groups["upto"].Value + m.Groups["cards"].Value);
                return cards == null ? null : new Act(c =>
                {
                    foreach (var blocker in cards.Find(c)) foreach (var attacker in whom.Find(c)) c.State.Combat?.RequiredBlocks.Add(new BlockDeclaration(blocker.InstanceId, attacker.InstanceId));
                });
            }),
            // Aminatou's Augury
            new Rule(@"(?<first>Exile the top [a-z]+ cards of your library\.) (?<land>You may put a land card from among them onto the battlefield\. )?Until end of turn, for each nonland card type, you may cast a spell of that type from among the exiled cards without paying its mana cost\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                return first == null ? null : new Sequence(first, new Script(c => LastTextScripts.CastOneOfEachType(c, m.Groups["land"].Success)));
            }),
            // Mimic Vat
            new Rule(@"You may exile that card\. If you do, return each other card exiled with ~ to its owner's graveyard\.", (p, m) =>
            {
                var card = p._scope.That;
                return card == null ? null : new Script(c => LastTextScripts.ImprintAnother(c, card));
            }),
            // Zack Fair
            new Rule(@"(?<first>.+\.) Put ~'s counters on that creature and attach an Equipment that was attached to ~ to that creature\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value);
                var to = p._scope.That;
                return first == null || to == null ? null : new Sequence(first, new Script(c => LastTextScripts.HandOver(c, to)));
            }),
            // Wand of Wonder
            new Rule(@"Roll a d20\. Each opponent exiles cards from the top of their library until they exile an instant or sorcery card, then shuffles the rest into their library\. You may cast up to X instant and/or sorcery spells from among cards exiled this way without paying their mana costs\.\n1[—–-]9 \| X is one\.\n10[—–-]19 \| X is two\.\n20 \| X is three\.", (p, m) =>
                new Script(LastTextScripts.WandOfWonder)),
            // Lae'zel's Acrobatics
            new Rule(@"Exile all nontoken creatures you control\. Roll a d20\.\n1[—–-]9 \| Return those cards to the battlefield under their owner's control at the beginning of the next end step\.\n10[—–-]20 \| Return those cards to the battlefield under their owner's control, then exile them again\. Return those cards to the battlefield under their owner's control at the beginning of the next end step\.", (p, m) =>
                new Script(LastTextScripts.Acrobatics)),
            // Comeuppance
            new Rule(@"(?<first>Prevent all damage [^.]+\.) If damage from a creature source is prevented this way, ~ deals that much damage to that creature\. If damage from a noncreature source is prevented this way, ~ deals that much damage to the source's controller\.", (p, m) =>
            {
                if (!(p.ParseEffect(m.Groups["first"].Value) is ChangeRules rules) || rules.Abilities.Any(a => a.Rule?.Prevents != true)) return null;
                foreach (var rule in rules.Abilities.Select(a => a.Rule))
                {
                    (rule.IsForEachSource, rule.Worth) = (true, 1);
                    rule.WhenPrevented = (game, c, source, _, amount) =>
                    {
                        var isCreature = source.Effective.HasType("Creature");
                        if (!isCreature || source.Zone == ZoneType.Battlefield) game.DealDamage(c.Source.InstanceId, isCreature ? GameTarget.Card(source.InstanceId) : GameTarget.Player(source.ControllerId), amount);
                    };
                }
                return rules;
            }),
            // Biomancer's Familiar
            new Rule(@"The next time (?<cards>target creature[^.]*?) adapts this turn, it adapts as though it had no \+1/\+1 counters on it\.", (p, m) =>
                p.On(m, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c)) card.UseOncePerTurn(AdaptsFreely);
                }))),
            // Misleading Signpost
            new Rule(@"(?:Y|y)ou may reselect which player or permanent (?<cards>target attacking creature) is attacking\.", (p, m) => p.On(m, cards => new Script(c => LastTextScripts.Reselect(c, cards)))),
            // Wyll's Reversal
            new Rule(@"Choose target spell or ability with one or more targets\. Roll a d20, plus the greatest power among creatures you control\.\n1[—–-]14 \| You may choose new targets for that spell or ability\.\n15\+ \| You may choose new targets for that spell or ability\. Then copy it(?:\. You| and you) may choose new targets for the copy\.", (p, m) =>
            {
                var index = p.AddStackTarget("target spell or ability");
                if (index < 0) return null;
                var spec = p._scope.Targets[index];
                var (abilities, spells) = (spec.Abilities, spec.Cards.Where);
                spec.Abilities = (item, c) => abilities(item, c) && item.Targets.Any(t => !t.IsNone);
                spec.Cards.Where = (card, c) => spells?.Invoke(card, c) != false && c.State.Stack.Any(i => i.Kind == StackItemKind.Spell && i.SourceCardId == card.InstanceId && i.Targets.Any(t => !t.IsNone));
                return new Script(c => LastTextScripts.Reversal(c, index));
            })
        };
    }
}

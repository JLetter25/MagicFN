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
    // Sentences of seldom played cards about what somebody else does or gets: owners, players who are chosen, permanents that change
    // sides, and what lasts longer or shorter than a turn.
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] LineRewords = new[]
        {
            (@"\bon enchanted planeswalker\b", "on enchanted permanent"),
            (@"\b(The (?:flashback|embalm|unearth|encore|escape) cost is equal to) that card's mana cost\b", "$1 its mana cost"),
            (@"\bthat player mills a card for each 1 damage dealt to them\. If the player mills at least one ([a-z]+) card this way, you\b", "that player mills that many cards. If a $1 card was milled this way, you"),
            (@"\bthe next spell you cast this turn has cascade and you may planeswalk\b", "the next spell you cast this turn has cascade"),
            (@"\bfor each of your opponents who\b", "for each opponent who"),
            (@"\breturn to your hand (all [^.]+? cards in your graveyard that were put there from (?:anywhere|the battlefield) this turn)\b", "return $1 to your hand"),
            (@"\bReturn to the battlefield tapped (all [^.]+? cards in your graveyard that were put there from (?:anywhere|the battlefield) this turn)\b", "Return $1 to the battlefield tapped"),
            (@"\bSacrifice those creatures at the beginning of the next end step\b", "Sacrifice them at the beginning of the next end step"),
            (@"\bSacrifice any number of artifacts, creatures, and(?:/or)? lands\.", "Sacrifice any number of artifacts or creatures or lands you control."),
            (@"\bThe next (creature|[a-z]+) spell you cast this turn can be cast as though it had flash\. That spell can't be countered\. That creature enters with", "The next $1 spell you cast this turn can be cast as though it had flash. The next $1 spell you cast this turn can't be countered. When you next cast a creature spell this turn, that creature enters with"),
            (@"\bThis turn, (each creature you control enters with [^.]+)\.", "$1 this turn."),
            (@"\b(if ~ attacked this turn, (?:return|exile|sacrifice|untap|tap)) it\b", "$1 ~"),
            (@"\bThis mana can't be spent to cast spells from your hand\.", "Spend this mana only on costs other than spells from your hand."),
            (@"\bbecomes a legendary (\d+/\d+) ", "becomes a $1 legendary "),
            (@"~'s owner shuffles ~ into their library\b", "shuffle ~ into its owner's library"),
            (@"\bThat player loses the game if they (own [^.]+)\.", "If they $1, that player loses the game."),
            (@"\btarget creature that (crewed|saddled) it this turn\b", "target creature that $1 ~ this turn"),
            (@"\b(add an amount of \{[WUBRG]\} equal to [^.]+)\. Until end of combat, you don't lose this mana as steps end\.", "$1 until end of combat.")
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Nouns, players, conditions and amounts

        private static readonly Regex CrewedOrSaddledIt = new Regex("^(?<noun>.+?) that (?:crewed|saddled) ~ this turn$", Options);
        private static readonly Regex Nonattacking = new Regex("^nonattacking (?<noun>.+)$", Options);
        private static readonly Regex NotChosen = new Regex("^(?<noun>creatures?|permanents?) except (?:creatures|permanents|those) chosen this way$", Options);
        private static readonly Regex WithTinyBase = new Regex("^(?<noun>creatures?) (?:each )?with base power or toughness (?<n>\\d+) or less$", Options);

        private bool AddLineQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = CrewedOrSaddledIt.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => MiddleScripts.FindCrew(c, c.Source).Contains(card));
                text = match.Groups["noun"].Value;
                return true;
            }
            match = Nonattacking.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => c.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) != true);
                text = match.Groups["noun"].Value;
                return true;
            }
            match = NotChosen.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => !c.Selected.Contains(card.InstanceId));
                text = match.Groups["noun"].Value;
                return true;
            }
            match = WithTinyBase.Match(text);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                conditions.Add((card, c) => card.Effective.BasePower <= n || card.Effective.BaseToughness <= n);
                text = match.Groups["noun"].Value;
                return true;
            }
            return false;
        }

        private static readonly Regex HurtBadly = new Regex("^each opponent who lost (?<n>\\d+) or more life this turn$", Options);
        private static readonly Regex SacrificedSome = new Regex("^each player who sacrificed (?:a permanent|permanents) this way$", Options);

        private PlayerSet ParseLinePlayers(string text)
        {
            if (Regex.IsMatch(text, "^the exiled card's owner$", Options)) return _isSpell ? null : PlayerSet.OwnerOf(CardSet.ExiledWithSource);
            if (Regex.IsMatch(text, "^the active player$", Options)) return new PlayerSet("the active player", c => new[] { c.State.GetPlayer(c.State.ActivePlayerId) });
            if (Regex.IsMatch(text, "^those players$", Options)) return _scope.Those == null ? null : PlayerSet.ControllerOf(_scope.Those);
            var match = HurtBadly.Match(text);
            if (match.Success)
            {
                var n = int.Parse(match.Groups["n"].Value);
                return new PlayerSet(text, c => PlayerSet.Opponents.Find(c).Where(p => c.State.History.Where(e => e.Type == TriggerType.LoseLife && e.PlayerId == p.PlayerId).Sum(e => e.Amount) >= n));
            }
            return !SacrificedSome.IsMatch(text) ? null
                : new PlayerSet(text, c => c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(p => c.MovedCards.Any(o => o.From == ZoneType.Battlefield && o.Card.ControllerId == p.PlayerId)));
        }

        private static readonly Regex OwnsMarked = new Regex("^they own (?<n>[a-z]+) or more exiled cards with (?<type>[a-z]+) counters on them$", Options);
        private static readonly Regex SecondLand = new Regex("^that player had another land enter the battlefield under their control this turn$", Options);

        private Condition ParseLineCondition(string text)
        {
            var match = OwnsMarked.Match(text);
            if (match.Success && _scope.ThatPlayer is PlayerSet who)
            {
                var (n, type) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), match.Groups["type"].Value.ToLowerInvariant());
                return n < 1 ? null : new Condition(text, c => who.Find(c).Any(p => c.State.Cards.Count(o => o.Zone == ZoneType.Exile && o.OwnerId == p.PlayerId && o.GetCounters(type) > 0) >= n));
            }
            if (Regex.IsMatch(text, "^evidence was collected$", Options)) return ParseCondition("~'s additional cost was paid");
            if (SecondLand.IsMatch(text))
            {
                return new Condition(text, c => c.Trigger?.Card is CardInstance land && c.State.History.Count(e => e.Type == TriggerType.EntersBattlefield && e.Snapshot?.Looks.HasType("Land") == true && e.Snapshot.ControllerId == c.Remember(land).ControllerId) > 1);
            }
            return null;
        }

        private static readonly Regex AttackedPlayers = new Regex("^the number of players being attacked$", Options);

        private Amount ParseLineAmount(string text)
        {
            if (AttackedPlayers.IsMatch(text)) return new Amount(text, c => c.State.Combat?.Attackers.Select(a => a.Target.PlayerId).Where(p => p != null).Distinct().Count() ?? 0);
            return null;
        }

        /// <summary>"This ability costs {X} less to activate, where X is the greatest power among Wurms you control."</summary>
        private static readonly Regex CostsAmountLess = new Regex(@" This ability costs \{(?:X\} less to activate, where X is (?<x>[^.]+)|(?<n>\d+)\} less to activate if it targets (?<count>two) (?<what>[^.]+))\.", Options);

        private Amount ParseAbilityReduction(Match m, out Func<CardInstance, EffectContext, int> forTarget)
        {
            forTarget = null;
            if (m.Groups["x"].Success) return ParseExpression(m.Groups["x"].Value);
            // The first target is always one of these, so it is the other one that counts.
            var (filter, n) = (ParsePermanents(m.Groups["what"].Value), int.Parse(m.Groups["n"].Value));
            if (filter != null) forTarget = (target, c) => c.State.Battlefield.Contains(target) && filter.Matches(target, c) ? n : 0;
            return null;
        }

        private static readonly Regex ReturnsThose = new Regex(@"(?<=^Choose up to two\. Return those cards from your graveyard to your hand\.\n(?:.*\n)*• )Target (?<what>[a-z]+ card)\.", Options | RegexOptions.Multiline);
        private static readonly Regex ChosenSizes = new Regex(@"(?<=^Until end of turn, (?<does>.+? and has) the chosen base power and toughness\.\n(?:.*\n)*• [^\n]+ — )(?<size>\d+/\d+)\.", Options | RegexOptions.Multiline);
        private static readonly Regex ThenForAll = new Regex(@"^(?<choose>Choose one —)\n(?<modes>(?:• [^\n]+\n)+)(?<then>Then [^\n•]+)$", Options | RegexOptions.Multiline);

        /// <summary>
        /// Texts whose modes share a sentence, which only make sense when all lines are read together. Each mode gets the whole sentence.
        /// The new lines count as seldom ones.
        /// </summary>
        private static string RewordWhole(string text, HashSet<string> seldomLines)
        {
            var changed = ReturnsThose.Replace(text, "Return target ${what} from your graveyard to your hand.");
            if (changed != text) changed = changed.Replace("Choose up to two. Return those cards from your graveyard to your hand.", "Choose up to two —");
            var before = changed;
            changed = ChosenSizes.Replace(changed, m => $"Until end of turn, {m.Groups["does"].Value} base power and toughness {m.Groups["size"].Value}.");
            if (changed != before) changed = Regex.Replace(changed, @"^Until end of turn, .+? the chosen base power and toughness\.\n", "", Options | RegexOptions.Multiline);
            changed = ThenForAll.Replace(changed, m => m.Groups["choose"].Value + "\n" + string.Join("\n", m.Groups["modes"].Value.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(o => o + " " + m.Groups["then"].Value)));
            if (changed != text) foreach (var line in SplitLines(changed).Except(SplitLines(text))) seldomLines.Add(line);
            return changed;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomLineRules =
        {
            new Rule(@"(?<cards>that creature|it|~|target creature(?: you control)?) can't be blocked by (?<by>creatures with power (?<n>\d+) or (?<side>less|greater)|(?<of>[A-Z][a-z]+)s) this turn", (p, m) => p.On(m, cards =>
            {
                var kind = m.Groups["of"].Success ? ParseType(m.Groups["of"].Value) : null;
                if (m.Groups["of"].Success && kind == null) return null;
                var (n, isLess) = (m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value) : 0, m.Groups["side"].Value.Equals("less", StringComparison.OrdinalIgnoreCase));
                return LimitBlocks(cards, m.Value, card => kind != null ? !card.Effective.HasType(kind) : isLess ? card.Power > n : card.Power < n);
            })),
            new Rule(@"(?<cards>that creature|it|~|(?:another )?target creature(?: you control)?|target [A-Z][a-z]+(?: creature)?(?: you control)?) can't be blocked this turn except by (?<of>[A-Z][a-z]+)s", (p, m) => p.On(m, cards =>
                ParseType(m.Groups["of"].Value) is string kind ? LimitBlocks(cards, m.Value, card => card.Effective.HasType(kind)) : null)),
            new Rule(@"the active player adds (?<mana>(?:\{[WUBRGC]\})+) for each (?<n>.+)", (p, m) =>
                p.ParseCount(m.Groups["n"].Value) is Amount count ? new Act(c =>
                {
                    var one = ParseMana(m.Groups["mana"].Value);
                    var many = count.Evaluate(c);
                    if (many > 0) c.Game.AddMana(c.State.ActivePlayerId, Enumerable.Range(0, many).SelectMany(_ => one).ToArray());
                }) : null),
            new Rule(@"the next spell you cast this turn has cascade", (p, m) =>
                new SetUpTrigger("Cascade.", new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("spells")) { Player = Side.You }, new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false)) { IsOnlyThisTurn = true }),
            new Rule(@"that spell gains rebound", (p, m) => !p._scope.IsAboutCastSpell ? null : new Act(c =>
            {
                if (!(c.Trigger?.Card is CardInstance spell) || spell.Zone != ZoneType.Stack) return;
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{spell.Name} has rebound.") { Rule = new RuleChange(RuleType.SpellsHaveKeyword) { Player = Side.You, Cards = Fixed(new[] { spell }, "that spell"), Keyword = Keyword.Rebound } }, Duration.EndOfTurn);
            })),
            new Rule(@"the exiled card's owner may cast that card without paying its mana cost", (p, m) => p._isSpell ? null : new CastNow(CardSet.ExiledWithSource) { Who = PlayerSet.OwnerOf(CardSet.ExiledWithSource) }),
            new Rule(@"that player taps an untapped (?<what>[^.]+?) they control for each (?<n>.+)", (p, m) =>
            {
                var (who, count) = (p._scope.ThatPlayer, p.ParseCount(m.Groups["n"].Value));
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return who == null || count == null || filter == null ? null : new Script(c => SeldomLine.TapOwn(c, who, filter, count));
            }),
            new Rule(@"they return a land they control to its owner's hand", (p, m) => p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomLine.ReturnOwn(c, who, new CardFilter("land", "Land"))) : null),
            new Rule(@"they can't attack you(?<walkers> or planeswalkers you control)? this turn", (p, m) => p._scope.ThatPlayer is PlayerSet who ? KeepFromAttacking(who, m.Groups["walkers"].Success) : null),
            new Rule(@"you may activate loyalty abilities of (?<what>[A-Z][a-z]+ planeswalkers you control) on any player's turn any time you could cast an instant until end of turn", (p, m) =>
                p.ParsePermanents(m.Groups["what"].Value) is CardFilter filter ? new Act(c => c.Game.AddRule(c.Source, c.ControllerId,
                    new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.ActivatesAnyTime) { Player = Side.You, OnlyLoyalty = true, Cards = filter } }, Duration.EndOfTurn)) : null),
            new Rule(@"each (?<what>[a-z]+ )?card in your graveyard gains ""You may play ~ from your graveyard\.?"" until end of turn", (p, m) =>
            {
                var filter = m.Groups["what"].Success ? p.ParsePileCards(m.Groups["what"].Value + "card") : new CardFilter("card");
                return filter == null ? null : new AllowPlaying(new CardSet("those cards", c => c.Controller.Graveyard.Where(o => filter.Matches(o, c)).ToList()), Duration.EndOfTurn);
            }),
            new Rule(@"you may play (?<which>cards|a card) exiled with ~(?<free> without paying its mana cost)?(?: until end of turn| this turn)", (p, m) =>
                new AllowPlaying(CardSet.ExiledWithSource, Duration.EndOfTurn) { IsFree = m.Groups["free"].Success, Most = m.Groups["which"].Value.Equals("a card", StringComparison.OrdinalIgnoreCase) ? 1 : null }),
            new Rule(@"(?<cards>target [^.,]+?)'s owner puts it on their choice of the top or bottom of their library", (p, m) => p.On(m, cards => new Script(c => RemainingScripts.OwnersPutAway(c, cards.Find(c).ToList())))),
            new Rule(@"add an amount of \{(?<mana>[WUBRG])\} equal to (?<n>[^.]+) until end of combat", (p, m) =>
                p.ParseExpression(m.Groups["n"].Value) is Amount count ? new Act(c =>
                {
                    var many = count.Evaluate(c);
                    if (many > 0) c.Game.AddCombatMana(c.ControllerId, (ManaType)Enum.Parse(typeof(ManaType), m.Groups["mana"].Value.ToUpperInvariant()), many);
                }) : null),
            new Rule(@"(?<who>they|that player|you|each opponent|its owner|target player) shuffles? (?:a|an|another) (?<what>[a-z]+) they own into their library", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var who = filter == null ? null : p.ParsePlayers(m.Groups["who"].Value);
                return who == null ? null : new Script(c => SeldomLine.ShuffleOwn(c, who, filter));
            }),
            new Rule(@"unattach ~, then transform it", (p, m) => new Act(c =>
            {
                if (!c.IsSourceStillThere) return;
                c.Game.Unattach(c.Source.InstanceId);
                c.Game.Transform(c.Source.InstanceId);
            })),
            new Rule(@"turn that creature face up or put a \+1/\+1 counter on it", (p, m) => p._scope.That is CardSet that ? new Script(c => SeldomLine.TurnUpOrGrow(c, that)) : null),
            new Rule(@"put the same number of each kind of counter on that creature", (p, m) => p._scope.That is CardSet that ? new Act(c =>
            {
                var counters = c.Remember(c.Source).Counters.Where(o => o.Value > 0).ToList();
                foreach (var card in that.Find(c).ToList()) foreach (var one in counters) c.Game.AddCounters(card.InstanceId, one.Key, one.Value);
            }) : null),
            new Rule(@"put (?<cards>target face-up exiled card) into its owner's graveyard", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target face-up exiled card", new CardFilter("face-up exiled card") { Where = (card, _) => !card.IsFaceDown }, ZoneType.Exile));
                return new MoveToZone(CardSet.Target(p._scope.Targets.Count - 1), ZoneType.Graveyard);
            }),
            new Rule(@"put (?<cards>target [^.]+?) into its owner's library just beneath the top (?<n>X|#) cards of that library", (p, m) => p.On(m, cards => p.With(m, n => new Act(c => SeldomLine.Bury(c, cards, n.Evaluate(c)))))),
            new Rule(@"(?<cards>target creature) an opponent controls attacks during its controller's next combat phase if able", (p, m) =>
                p.ParseCards("target creature an opponent controls") is CardSet cards ? new Act(c => SeldomLine.MakeAttackNext(c, cards)) : null),
            new Rule(@"return (?<cards>target [^.]+? from your graveyard) to the battlefield if its mana value is less than or equal to their total power", (p, m) =>
            {
                var those = p._scope.Those ?? p._scope.It;
                return those == null ? null : p.On(m, cards => new Script(c =>
                {
                    var worth = those.Recall(c).Sum(o => c.Remember(o).Power);
                    var found = cards.Find(c).Where(o => o.ManaValue <= worth).Select(o => o.InstanceId).ToList();
                    return c.Game.PutOntoBattlefieldTogether(found, _ => c.ControllerId, false);
                }));
            }),
            new Rule(@"those creatures attack this turn if able|they block this turn if able", (p, m) =>
                (p._scope.Those ?? p._scope.It) is CardSet cards ? new Act(c => c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification { Keywords = new[] { m.Value.StartsWith("they", StringComparison.OrdinalIgnoreCase) ? Keyword.MustBlock : Keyword.MustAttack } }, Duration.EndOfTurn, c.ControllerId))) : null),
            new Rule(@"(?<cards>target .+?|each .+?) becomes? a copy of (?<of>target .+?) until your next turn", (p, m) =>
            {
                var cards = p.ParseCards(m.Groups["cards"].Value);
                var original = cards == null ? null : p.ParseCards(m.Groups["of"].Value);
                return original == null ? null : new BecomeCopy(cards, original, null, false) { Lasts = Duration.UntilYourNextTurn };
            }),
            new Rule(@"(?<cards>.+? you control) become copies of it until the next end step", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["cards"].Value);
                return filter == null || p._scope.It == null ? null : new BecomeCopy(CardSet.All(filter), p._scope.It, null, false) { Lasts = Duration.UntilYourNextEndStep, IsLastKnown = true };
            }),
            new Rule(@"secretly choose an opponent", (p, m) => new Script(SeldomLine.ChooseSecretly)),
            new Rule(@"reveal the player you chose, then exile (?<cards>target creature that's attacking you) if it's controlled by the chosen player", (p, m) => p.On(m, cards => new Act(c => SeldomLine.ExileOfSecret(c, cards)))),
            new Rule(@"tap all untapped creatures that player controls that didn't attack this turn", (p, m) => p._scope.ThatPlayer is PlayerSet who ? new Act(c =>
            {
                var lazy = who.Find(c).SelectMany(o => o.Battlefield).Where(o => o.IsCreature && !o.IsTapped && !c.State.History.Any(e => e.Type == TriggerType.Attacks && e.Card == o && e.Snapshot?.ZoneChangeCount == o.ZoneChangeCount)).ToList();
                foreach (var card in lazy) c.Game.SetTapped(card.InstanceId, true);
                c.LastAmount = lazy.Count;
            }) : null),
            new Rule(@"~ deals damage to (?:the|that) player equal to the number of creatures tapped this way", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? new Act(c => { if (c.LastAmount > 0) foreach (var player in who.Find(c).ToList()) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(player.PlayerId), c.LastAmount); }) : null),
            new Rule(@"tap each creature dealt damage this way", (p, m) => new Act(c =>
            {
                foreach (var card in SeldomPlays.FindHurt(c).Where(o => o.IsCreature).ToList()) c.Game.SetTapped(card.InstanceId, true);
            })),
            new Rule(@"players dealt damage this way can't cast noncreature spells this turn", (p, m) => new Act(c =>
            {
                var hurt = c.State.History.Skip(c.EventsBefore).Where(e => e.Type == TriggerType.PlayerIsDealtDamage && e.PlayerId != null).Select(e => e.PlayerId.Value).Distinct().ToList();
                if (hurt.Count == 0) return;
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Players dealt damage this way can't cast noncreature spells this turn.")
                {
                    Rule = new RuleChange(RuleType.CannotCast) { Player = Side.Any, OnlyPlayerIds = hurt, Cards = new CardFilter("noncreature spells") { NoneOf = new[] { "Creature" } } }
                }, Duration.EndOfTurn);
            })),
            new Rule(@"choose another attacking creature with lesser power", (p, m) =>
            {
                var than = p._scope.It ?? p._scope.That;
                if (than == null) return null;
                p._scope.Mention(CardSet.Selected);
                return new Script(c => SeldomDeed.Choose(c, new CardFilter("another attacking creature with lesser power", "Creature")
                {
                    Where = (card, x) => x.State.Combat?.Attackers.Any(a => a.CardId == card.InstanceId) == true && than.Recall(x).FirstOrDefault() is CardInstance one && one != card && card.Power < x.Remember(one).Power
                }, 1));
            }),
            new Rule(@"those players sacrifice those permanents", (p, m) => p._scope.Those is CardSet those ? new Sacrifice(those) { IsByTheirControllers = true } : null),
            new Rule(@"each player who sacrificed a permanent this way reveals the top card of their library, then puts it onto the battlefield if it's a permanent card", (p, m) =>
                new Script(c => SeldomLine.RevealForNew(c, p.ParseLinePlayers("each player who sacrificed a permanent this way")))),
            new Rule(@"remove all counters from up to one target permanent or opponent", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("up to one target permanent or opponent", new CardFilter("permanent")) { Players = Side.Opponent, IsOptional = true });
                var index = p._scope.Targets.Count - 1;
                return new Act(c => SeldomLine.RemoveAll(c, c.Targets[index]));
            }),
            new Rule(@"the next spell you cast this turn costs \{1\} less to cast for each counter removed this way", (p, m) => new Act(c => { if (c.LastAmount > 0) SeldomDeed.MakeNextCheaper(c, m.Value, new CardFilter("spells"), c.LastAmount); })),
            new Rule(@"each creature you control enters with an additional \+1/\+1 counter on it this turn", (p, m) => new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
            {
                Replacement = new ReplacementEffect(ReplacementType.EntersWithCounters) { Cards = new CardFilter("creature you control", "Creature") { Side = Side.You }, CounterType = CounterType.PlusOnePlusOne, Amount = 1 }
            }, Duration.EndOfTurn))),
        };

        /// <summary>A sentence such as "It can't be blocked by Walls this turn."</summary>
        private static Effect LimitBlocks(CardSet cards, string text, Func<CardInstance, bool> canBlock) => new Act(c =>
        {
            var those = Fixed(cards.Find(c), "that creature");
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.BlockRestriction) { Cards = those, OtherCards = new CardFilter("creatures that can block it") { Where = (card, _) => canBlock(card) } } }, Duration.EndOfTurn);
        });

        private static Effect KeepFromAttacking(PlayerSet who, bool alsoPlaneswalkers) => new Act(c =>
        {
            var (ids, you) = (who.Find(c).Select(o => o.PlayerId).ToList(), c.ControllerId);
            c.Game.AddRule(c.Source, you, new StaticAbility("They can't attack you" + (alsoPlaneswalkers ? " or planeswalkers you control" : "") + " this turn.")
            {
                Rule = new RuleChange(RuleType.AttackBan) { Cards = new CardFilter("creatures", "Creature"), Forbids = (_, card, target, defenderId) => ids.Contains(card.ControllerId) && defenderId == you && (alsoPlaneswalkers || target.PlayerId != null) }
            }, Duration.EndOfTurn);
        });

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomLinePassages =
        {
            new Rule(@"(?<cards>target [^.]+?) gains (?<name>embalm|eternalize|unearth|encore|scavenge) until end of turn\. The \k<name> cost is equal to its mana cost\.", (p, m) => p.On(m, cards => new Act(c =>
            {
                foreach (var card in cards.Find(c).Where(o => o.Face.ManaCost != null).ToList())
                {
                    var given = ParseGiven($"{m.Groups["name"].Value} {card.Face.ManaCost.Text}");
                    if (given == null) continue;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{card.Name} has {m.Groups["name"].Value}.") { GivesElsewhere = new GivenAbilities(Fixed(new[] { card }, card.Name), ZoneType.Graveyard, false, given) }, Duration.EndOfTurn);
                }
            }))),
            new Rule(@"(?<first>.+? milled this way|.+?) onto the battlefield face down under your control\. They're (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creatures)\.", (p, m) =>
                Regex.Match(m.Groups["first"].Value, @"^(?<mill>.+\. )?Put all (?<what>[a-z]+) cards milled this way$", Options) is Match put && put.Success && p.ParseEffect(put.Groups["mill"].Value.Trim()) is Effect mill && p.ParsePileCards(put.Groups["what"].Value + " card") is CardFilter filter
                    ? new Sequence(mill, new Script(c => SeldomLine.EnterAsStrangers(c, c.MovedCards.Where(o => o.From == ZoneType.Library && o.To == ZoneType.Graveyard).Select(o => c.State.GetCard(o.Card.CardId)).Where(o => o.Zone == ZoneType.Graveyard && filter.Matches(o, c)).Distinct().ToList(), StrangerTypes(m.Groups["look"].Value), false))) : null),
            new Rule(@"return it to the battlefield under your control face down(?<tapped> and tapped)?\. It's a (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creature)\.", (p, m) =>
                p._scope.It is CardSet it ? new Script(c => SeldomLine.EnterAsStrangers(c, it.Find(c).ToList(), StrangerTypes(m.Groups["look"].Value), m.Groups["tapped"].Success)) : null),
            new Rule(@"turn any number of target tapped nontoken creatures face down\. They're (?<look>2/2 [A-Z][a-z]+ creatures)\.", (p, m) =>
                p.ParseCards("any number of target tapped nontoken creatures") is CardSet cards ? new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList())
                    {
                        var wasDown = card.IsFaceDown;
                        c.Game.TurnFaceDown(card.InstanceId);
                        if (!wasDown && card.IsFaceDown) SeldomLine.MakeStranger(c, card, StrangerTypes(m.Groups["look"].Value));
                    }
                }) : null),
            new Rule(@"reveal cards from the top of your library until you reveal (?<n>X|#) (?<what>[a-z]+) cards(?:, where X is (?<x>[^.]+))?\. Put any number of those \k<what> cards onto the battlefield, then put the rest of the revealed cards on the bottom of your library in a random order\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value + " card");
                var count = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : p.ParseNumber(m.Groups["n"].Value);
                return filter == null || count == null ? null : new Script(c => SeldomLine.RevealAndPut(c, filter, count));
            }),
            new Rule(@"reveal cards from the top of your library until you reveal X creature cards, where X is the number of opponents you have\. Put those creature cards onto the battlefield, then shuffle\. They're goaded for the rest of the game\. For each of those permanents, choose a different opponent\. Each opponent gains control of the permanent for which they were chosen\.", (p, m) => new Script(SeldomLine.GiveOneToEach)),
            new Rule(@"Put those cards onto the battlefield under your control\. They're (?<look>[a-z]+ [A-Z][a-z]+s) in addition to their other colors and types and they gain (?<keyword>[a-z]+)\.", (p, m) =>
            {
                var words = m.Groups["look"].Value.Split(' ');
                var (color, type, keywords) = (ParseColor(words[0]), ParseType(words[1].TrimEnd('s')), ParseKeywords(m.Groups["keyword"].Value));
                if (color == null || type == null || keywords == null || p._scope.Those == null) return null;
                var those = p._scope.Those;
                return new Script(c => SeldomLine.Raise(c, those, color.Value, type, keywords));
            }),
            new Rule(@"(?<first>.+)\. If you do, create a number of (?<token>[^.]+?) tokens equal to its (?<stat>toughness|power)\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var token = first == null ? null : p.ParseTokenDefinition(m.Groups["token"].Value + " token");
                var it = p._scope.It;
                if (token == null || it == null) return null;
                var isPower = m.Groups["stat"].Value.Equals("power", StringComparison.OrdinalIgnoreCase);
                return new Script(c => MiddleScripts.IfDone(c, first, new Act(x =>
                {
                    var one = it.Recall(x).FirstOrDefault() ?? x.Source;
                    var count = isPower ? x.Remember(one).Power : x.Remember(one).Toughness;
                    if (count > 0) x.Game.CreateTokens(x.ControllerId, token(x), count, false);
                })));
            }),
            new Rule(@"Return target creature card from an opponent's graveyard to the battlefield under their control with a (?<type>[a-z]+) counter on it\. For as long as that creature has a \k<type> counter on it, it is goaded, can't attack you or a permanent you control, and can't block creatures you control\.", (p, m) =>
                p.ParseCards("target creature card from an opponent's graveyard") is CardSet cards ? new Script(c => SeldomLine.Oblige(c, cards, m.Groups["type"].Value.ToLowerInvariant())) : null),
            new Rule(@"Roll two d(?<sides>\d+) and choose one result\. (?<first>.+? with )(?:a number of|X) (?<type>\+1/\+1|[a-z]+) counters on it(?: equal to|, where X is) that result\. (?:Then )?(?<then>.+?), where X is the other result\.", (p, m) =>
            {
                var chosen = new Amount("the chosen result", c => c.DieResults.Count > 0 ? c.DieResults[0] : 0);
                var other = new Amount("the other result", c => c.DieResults.Count > 1 ? c.DieResults[1] : 0);
                var before = p._scope.X;
                p._scope.X = chosen;
                var first = p.ParseEffect($"{m.Groups["first"].Value}X {m.Groups["type"].Value} counters on it.");
                p._scope.X = other;
                var then = first == null ? null : p.ParseEffect(m.Groups["then"].Value + ".");
                p._scope.X = before;
                return then == null ? null : new Sequence(new RollDice(2, int.Parse(m.Groups["sides"].Value)), new Script(SeldomLine.ChooseResult), first, then);
            }),
            new Rule(@"search that player's library for a card, then that player chooses a card name\. If you searched for a creature card that doesn't have that name, you may put it onto the battlefield under your control\. Then that player shuffles\.", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomLine.Riddle(c, who)) : null),
            new Rule(@"search your graveyard, hand, and(?:/or)? library for a card named (?<name>[^.,]+), put it onto the battlefield, then shuffle\.", (p, m) => new Script(c => SeldomLine.FetchNamed(c, m.Groups["name"].Value))),
            new Rule(@"Search your library for a basic land card\. If (?<if>[^,.]+), instead search your library for (?<what>[^.]+? card)\. Reveal that card, put it into your hand, then shuffle\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var one = p.ParseSentence("search your library for a basic land card, reveal it, put it into your hand, then shuffle");
                var two = p.ParseSentence($"search your library for {m.Groups["what"].Value}, reveal it, put it into your hand, then shuffle");
                return condition == null || one == null || two == null ? null : new Conditional(condition, two, one);
            }),
            new Rule(@"Exile (?<cards>target [^.]+? from your graveyard)\. Search your library for any number of cards with the same name as that card, reveal them, put them into your hand, then shuffle\.", (p, m) => p.On(m, cards => new Script(c => SeldomLine.Salvage(c, cards)))),
            new Rule(@"Until end of turn, you may play cards exiled with ~\. Spells you cast this way cost \{(?<n>\d+)\} less to cast\.", (p, m) => new AllowPlaying(CardSet.ExiledWithSource, Duration.EndOfTurn) { CostsLess = int.Parse(m.Groups["n"].Value) }),
            new Rule(@"spells you cast from exile this turn cost \{X\} less to cast, where X is the number of players being attacked\. (?<then>Exile the top X cards of your library\. .+)", (p, m) =>
            {
                var before = p._scope.X;
                p._scope.X = p.ParseLineAmount("the number of players being attacked");
                var then = p.ParseEffect(m.Groups["then"].Value);
                var many = p._scope.X;
                (p._scope.X, p._scope.UsesX) = (before, false);
                return then == null ? null : new Sequence(new Act(c =>
                {
                    var less = many.Evaluate(c);
                    if (less > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"Spells you cast from exile this turn cost {{{less}}} less to cast.") { CostChange = new CostChange(new CardFilter("spells from exile") { Where = (card, _) => card.Zone == ZoneType.Exile || card.CastFrom == ZoneType.Exile }, Side.You, ManaCost.Parse($"{{{less}}}")) }, Duration.EndOfTurn);
                }), then);
            }),
            new Rule(@"Exile all nontoken permanents\. Starting with you, each player chooses one of the exiled cards and puts it onto the battlefield tapped under their control\. Repeat this process until all cards exiled this way have been chosen\.", (p, m) => new Script(SeldomLine.Auction)),
            new Rule(@"Starting with you, each player may pay any amount of life\. Repeat this process until no one pays life\. Each player creates (?<token>an? [^.]+? token) for each 1 life they paid this way\.", (p, m) =>
                p.ParseTokenDefinition(Regex.Replace(m.Groups["token"].Value, "^an? ", "", Options)) is Func<EffectContext, CardDefinition> token ? new Script(c => SeldomLine.PayInTurns(c, token(c))) : null),
            new Rule(@"Target creature's owner shuffles it into their library, then faces a villainous choice — (?<what>.+)", (p, m) =>
            {
                var card = p.ParseCards("target creature");
                p._scope.It = p._scope.That = card;
                var choice = p.ParseEffect("Its owner faces a villainous choice — " + m.Groups["what"].Value);
                return choice == null ? null : new Sequence(new ShuffleIntoLibrary(card), choice);
            }),
            new Rule(@"Target opponent chooses X cards from their hand\. Look at those cards\. You may cast a spell from among them without paying its mana cost\.", (p, m) =>
                p.ParsePlayers("target opponent") is PlayerSet who ? p.ParseNumber("X") is Amount n ? new Script(c => SeldomLine.PickBrain(c, who, n)) : null : null),
            new Rule(@"target opponent gains control of any number of target permanents you control\. Draw a card for each one they gained control of this way\.", (p, m) =>
            {
                var who = p.ParsePlayers("target opponent");
                var cards = who == null ? null : p.ParseCards("any number of target permanents you control");
                return cards == null ? null : new Script(c =>
                {
                    var given = cards.Find(c).Where(o => o.ControllerId == c.ControllerId).ToList();
                    if (!(who.Find(c).FirstOrDefault() is PlayerState player) || given.Count == 0) return Enumerable.Empty<ChoiceRequest>();
                    c.Game.AddContinuousEffect(new ContinuousEffect(given, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = player.PlayerId });
                    return new DrawCards(PlayerSet.You, given.Count).Run(c);
                });
            }),
            new Rule(@"(?<who>target opponent|target player) gains control of (?<cards>up to [a-z]+ target [^.]+?)(?<eot> until end of turn)?\. (?<then>.+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var cards = who == null ? null : p.ParseCards(m.Groups["cards"].Value);
                if (cards == null) return null;
                p._scope.It = p._scope.That = p._scope.Those = cards;
                var then = p.ParseEffect(m.Groups["then"].Value);
                return then == null ? null : new Sequence(new Act(c =>
                {
                    if (who.Find(c).FirstOrDefault() is PlayerState player) c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c), new Modification(), m.Groups["eot"].Success ? Duration.EndOfTurn : Duration.Permanent, c.ControllerId) { NewControllerId = player.PlayerId });
                }), then);
            }),
            new Rule(@"It's goaded for the rest of the game and it gains (?<quote>""[^""]+"")", (p, m) =>
            {
                var it = p._scope.It;
                var gains = it == null ? null : p.ParseSentence($"it gains {m.Groups["quote"].Value}");
                return gains == null ? null : new Sequence(new Act(c => c.Game.AddContinuousEffect(new ContinuousEffect(it.Find(c), new Modification { Goads = true }, Duration.Permanent, c.ControllerId))), gains);
            }),
            new Rule(@"(?<who>Target opponent|Target player|That player|defending player) reveals cards from the top of their library until (?<n>[a-z]+) (?<what>[a-z]+) cards are revealed\. That player puts all cards revealed this way into their graveyard\.", (p, m) =>
            {
                var (who, n, filter) = (p.ParsePlayers(m.Groups["who"].Value), ParseWord(m.Groups["n"].Value.ToLowerInvariant()), p.ParsePileCards(m.Groups["what"].Value + " card"));
                return who == null || n < 1 || filter == null ? null : new Act(c => SeldomLine.MillUntil(c, who, filter, n));
            }),
            new Rule(@"defending player reveals cards from the top of their library until they reveal an? (?<what>[a-z]+) card\. The creature gets \+(?<p>\d+)/\+(?<t>\d+) until end of turn for each card revealed this way\. That player puts the revealed cards into their graveyard\.", (p, m) =>
            {
                var (who, filter) = (p.ParsePlayers("defending player"), p.ParsePileCards(m.Groups["what"].Value + " card"));
                return who == null || filter == null ? null : new Act(c =>
                {
                    var count = SeldomLine.MillUntil(c, who, filter, 1);
                    if (count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(CardSet.TriggerCard.Find(c), new Modification { Power = count * int.Parse(m.Groups["p"].Value), Toughness = count * int.Parse(m.Groups["t"].Value) }, Duration.EndOfTurn, c.ControllerId));
                });
            }),
            new Rule(@"(?<who>Target player) draws (?<n>X|#) cards plus an additional card for each time they've cast a commander from the command zone this game\.", (p, m) =>
                p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who ? p.With(m, n => new Script(c => new DrawCards(who, n.Evaluate(c) + who.Find(c).Sum(o => o.CommanderTaxByCardId.Values.Sum() / 2)).Run(c))) : null),
            new Rule(@"that player copies that spell for each other creature they control that the spell could target\. Each copy targets a different one of those creatures\.", (p, m) => new Script(SeldomLine.CopyForTheirOthers)),
            new Rule(@"that player reveals a card at random from their hand\. If it's a land card, the player puts it onto the battlefield\. Otherwise, the player casts it without paying its mana cost if able\.", (p, m) => p._scope.ThatPlayer is PlayerSet who ? new Script(c => SeldomLine.Evoke(c, who)) : null),
            new Rule(@"Copy target creature spell you control\. The copy gains haste and (?<quote>""[^""]+"")", (p, m) =>
            {
                var index = p.AddStackTarget("target creature spell you control");
                var given = index < 0 ? null : ParseQuoted(m.Groups["quote"].Value.Trim('"'));
                if (given == null || given.UnimplementedLines.Count > 0) return null;
                var changes = new CopyChanges();
                changes.Abilities.Keywords.Add(Keyword.Haste);
                changes.Abilities.Triggers.AddRange(given.Triggers);
                return new CopyOnStack(c => StackTargets.Find(c, index)) { Changes = changes };
            }),
            new Rule(@"the next time target creature would deal combat damage to one or more players this combat, prevent that damage\. If damage is prevented this way, create that many (?<token>[^.]+? tokens with .+)", (p, m) =>
            {
                var card = p.ParseCards("target creature");
                var token = p.ParseTokenDefinition(m.Groups["token"].Value.TrimEnd('.'));
                return token == null ? null : new Act(c => SeldomLine.TurnDamageIntoTokens(c, card, token(c)));
            }),
            new Rule(@"The owner of (?<cards>target spell, nonland permanent, or card in a graveyard) puts it on their choice of the top or bottom of their library\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target spell, nonland permanent, or card in a graveyard", new CardFilter("nonland permanent") { NoneOf = new[] { "Land" } }) { AlsoSpells = new CardFilter("spell"), AlsoInGraveyards = new CardFilter("card") });
                var index = p._scope.Targets.Count - 1;
                return new Script(c => c.Targets[index].CardId is int id ? RemainingScripts.OwnersPutAway(c, new[] { c.State.GetCard(id) }) : Enumerable.Empty<ChoiceRequest>());
            }),
            new Rule(@"Reveal the top five cards of your library\. Put one of them into your hand\. Then choose an opponent\. They put one on the bottom of your library\. Then you put one into your hand\. Then they put one on the bottom of your library\. Put the other into your hand\.", (p, m) => new Script(SeldomLine.Remember)),
            new Rule(@"double the number of each kind of counter on it\. Then for each nontoken permanent attached to it, create a token that's a copy of that permanent attached to that creature\.", (p, m) =>
                p.ParseSentence("double the number of each kind of counter on it") is Effect twice && p._scope.It is CardSet it ? new Sequence(twice, new Script(c => SeldomLine.CopyGear(c, it))) : null),
            new Rule(@"Mill (?<n>[a-z]+) cards\. Then starting with the next opponent in turn order, each opponent chooses a creature card in your graveyard that hasn't been chosen\. Return each card chosen this way to the battlefield under your control\.", (p, m) =>
                p.ParseSentence($"mill {m.Groups["n"].Value} cards") is Effect mill ? new Sequence(mill, new Script(SeldomLine.LetOpponentsRaise)) : null),
            new Rule(@"(?<first>.+)\. Then you may remove up to (?<n>[a-z]+) (?<type>[a-z]+) counters from among all permanents\. Draw cards equal to the number of \k<type> counters removed this way\.", (p, m) =>
            {
                var (first, n) = (p.ParseEffect(m.Groups["first"].Value + "."), ParseWord(m.Groups["n"].Value.ToLowerInvariant()));
                return first == null || n < 1 ? null : new Sequence(first, new Script(c => SeldomLine.RemoveToDraw(c, m.Groups["type"].Value.ToLowerInvariant(), n)));
            }),
            new Rule(@"two target players each reveal the top card of their library\. They each lose life equal to the mana value of the card revealed by the other player\. Then they each put the card they revealed into their hand\.", (p, m) =>
            {
                var start = p._scope.Targets.Count;
                p._scope.Targets.Add(new TargetSpec("target player", null) { Players = Side.Any, IsDistinct = true });
                p._scope.Targets.Add(new TargetSpec("another target player", null) { Players = Side.Any, IsDistinct = true });
                return new Act(c => SeldomLine.TradeLuck(c, start));
            }),
            new Rule(@"Gain control of all creatures target opponent controls until end of turn\. Untap those creatures\. They gain haste until end of turn\. You can't attack that player this turn\. You can't sacrifice those creatures this turn\.", (p, m) =>
                p.ParsePlayers("target opponent") is PlayerSet who ? new Act(c => SeldomLine.Borrow(c, who)) : null),
            new Rule(@"Until end of turn, (?<cards>target noncreature artifact you control) becomes an artifact creature and gains (?<keywords>[a-z ]+)\. If it's not a Vehicle, it has base power and toughness (?<p>\d+)/(?<t>\d+) until end of turn\.", (p, m) =>
                ParseKeywords(m.Groups["keywords"].Value) is string[] keywords ? p.On(m, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList())
                    {
                        var hasOwn = card.Effective.HasType("Vehicle");
                        c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification
                        {
                            AddTypes = new[] { "Artifact", "Creature" }, Keywords = keywords, SetPower = hasOwn ? null : (Amount)int.Parse(m.Groups["p"].Value), SetToughness = hasOwn ? null : (Amount)int.Parse(m.Groups["t"].Value)
                        }, Duration.EndOfTurn, c.ControllerId));
                    }
                })) : null),
            new Rule(@"Until end of turn, that creature gets \+(?<p>\d+)/\+(?<t>\d+)(?:,? and|,) gains (?<k1>[a-z]+) if it's (?<c1>[a-z]+)(?:,? and|,) gains (?<k2>[a-z]+) if it's (?<c2>[a-z]+)\.", (p, m) =>
            {
                var gifts = new[] { ("k1", "c1"), ("k2", "c2") }.Select(g => (Keywords: ParseKeywords(m.Groups[g.Item1].Value), Color: ParseColor(m.Groups[g.Item2].Value))).ToList();
                if (p._scope.That == null || gifts.Any(g => g.Keywords == null || g.Color == null)) return null;
                var that = p._scope.That;
                return new Act(c =>
                {
                    foreach (var card in that.Find(c).ToList())
                    {
                        c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification
                        {
                            Power = int.Parse(m.Groups["p"].Value), Toughness = int.Parse(m.Groups["t"].Value), Keywords = gifts.Where(g => card.Effective.Colors.Contains(g.Color.Value)).SelectMany(g => g.Keywords).ToArray()
                        }, Duration.EndOfTurn, c.ControllerId));
                    }
                });
            }),
            new Rule(@"Until end of turn, that permanent becomes saddled if it's a Mount and becomes an artifact creature if it's a Vehicle\.", (p, m) => p._scope.That is CardSet that ? new Act(c =>
            {
                foreach (var card in that.Find(c).ToList())
                {
                    if (card.Effective.HasType("Mount")) c.Game.Saddle(card.InstanceId, Array.Empty<int>());
                    if (card.Effective.HasType("Vehicle")) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = new[] { "Artifact", "Creature" } }, Duration.EndOfTurn, c.ControllerId));
                }
            }) : null),
            new Rule(@"that player exiles the top card of their library\. Until end of turn, that creature's controller may play that card and they may spend mana as though it were mana of any color to cast that spell\.", (p, m) =>
            {
                var (who, creature) = (p._scope.ThatPlayer, p._scope.That ?? p._scope.It);
                return who == null || creature == null ? null : new Sequence(new ExileTop(who, 1), new AllowPlaying(CardSet.Selected, Duration.EndOfTurn) { Who = PlayerSet.ControllerOf(creature), SpendsAnyMana = true });
            }),
            new Rule(@"sacrifice ~ unless you pay \{(?<n>\d+)\}\. This cost is reduced by \{(?<less>\d+)\} for each (?<each>[^.]+)\.", (p, m) =>
                p.ParseCount(m.Groups["each"].Value) is Amount each ? new Script(c => SeldomLine.PayUpkeep(c, Math.Max(0, int.Parse(m.Groups["n"].Value) - int.Parse(m.Groups["less"].Value) * each.Evaluate(c)))) : null)
        };

        private static string[] StrangerTypes(string look) => Regex.Matches(look, "[A-Za-z]+").Cast<Match>().Select(w => w.Value.EndsWith("creatures", StringComparison.Ordinal) ? "Creature" : Wording.Capitalize(w.Value)).ToArray();

        private static ManaRestriction ParseLineRestriction(string text)
        {
            if (Regex.IsMatch(text, "^on costs other than spells from your hand$", Options)) return new ManaRestriction("not to cast spells from your hand", p => p.Spell == null || (p.SpellCard != null && p.SpellCard.Zone != ZoneType.Hand)) { AllowsOtherCosts = true };
            if (Regex.IsMatch(text, "^to turn permanents face up$", Options)) return new ManaRestriction("only " + text, p => p.AbilitySource?.IsFaceDown == true);
            return !Regex.IsMatch(text, @"^to cast a spell that's one or more colors without \{X\} in its mana cost$", Options) ? null
                : new ManaRestriction("only " + text, p => p.Spell != null && p.Spell.Colors.Any(o => o != ManaType.C) && !(p.Spell.ManaCost?.XCount > 0));
        }

        private static readonly Regex OrFromGraveyard = new Regex(@"^(?<main>.+\.) This ability triggers only if ~ is on the battlefield or if ~ is in your graveyard and (?<if>[^.]+)\.$", Options);

        /// <summary>The same trigger twice: from the battlefield, and from the graveyard with a condition.</summary>
        private bool TryGraveyardTrigger(string line)
        {
            var match = OrFromGraveyard.Match(line);
            var condition = match.Success ? ParseCondition(match.Groups["if"].Value) : null;
            var count = _behavior.Triggers.Count;
            if (condition == null || !TryLine(match.Groups["main"].Value) || _behavior.Triggers.Count != count + 1) return false;
            var one = _behavior.Triggers[count];
            _behavior.Triggers.Add(new TriggeredAbility(one.Text, one.When, one.Modes.ToArray()) { Zone = ZoneType.Graveyard, Condition = one.Condition == null ? condition : And(one.Condition, condition) });
            return true;
        }

        // ---------------------------------------------------------------- Rules that are always true

        private static readonly StaticRule[] SeldomLineStatics =
        {
            new StaticRule(@"Whenever a player taps a land for mana, (?<if>if ~ is tapped, )?that player adds one mana of any type that land produced(?:, and ~|\. Then that land) deals (?<n>\d+) damage to (?:the|that) player", (p, m) =>
            {
                var needsTap = m.Groups["if"].Success ? new Condition("~ is tapped", c => c.Source.IsTapped) : null;
                var byLand = m.Value.Contains("that land deals");
                var lands = new CardFilter("lands", "Land");
                p.AddTrigger(m.Value, new TriggerCondition(TriggerType.TapsForMana, TriggerSubject.Matching, lands), new Act(c =>
                {
                    if (c.Trigger?.PlayerId is int id) c.Game.DealDamage(byLand && c.Trigger.Card != null ? c.Trigger.Card.InstanceId : c.Source.InstanceId, GameTarget.Player(id), int.Parse(m.Groups["n"].Value));
                }), needsTap);
                return new[] { new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.ExtraMana) { Player = Side.Any, Cards = lands, AddsSameMana = true }, Condition = needsTap } };
            }),
            new StaticRule(@"Each opponent who attacked you(?<walkers> or a planeswalker you control)? this turn can't cast spells", (p, m) => Only(m, new RuleChange(RuleType.CannotCast)
            {
                Player = Side.Opponent, Cards = new CardFilter("spells"),
                OnlyWhoAttackedYou = true
            })),
            new StaticRule(@"Whenever enchanted land is tapped for mana, its controller adds an additional two mana in any combination of colors", (p, m) =>
            {
                var land = new CardFilter("enchanted land") { Where = (card, c) => card.InstanceId == c.Source.AttachedToId };
                return Enumerable.Range(0, 2).Select(_ => new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.ExtraMana) { Player = Side.Any, Cards = land, AddsAnyColor = true } }).ToArray();
            })
        };
    }
}

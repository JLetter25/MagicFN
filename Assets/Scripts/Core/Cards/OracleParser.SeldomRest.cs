using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Effects;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Cards
{
    /// <summary>
    /// Whole lines that seldom played cards have: what is always true, what happens instead, and what a planeswalker or a Saga
    /// does in one step. Only used for lines that nothing else explains. The longer effects are in <see cref="SeldomRest"/>.
    /// </summary>
    internal sealed partial class OracleParser
    {
        private static readonly (Regex From, string To)[] RestRewords = new[]
        {
            // The names of abilities, such as "... Catch" and "Lizard Formula". They mean nothing by themselves.
            (@"^(?:\.\.\. [A-Z][a-z]+|~(?: [A-Z][a-z]+)+) — ", ""),
            (@"\bthat's still a planeswalker\b", "in addition to its other types"),
            (@"\b(creature tokens? with [a-z ]+?) that's all colors\b", "$1 and it's all colors"),
            (@"^Each creature spell you cast with mana value (\d+) or greater has blitz\.", "Each creature spell with mana value $1 or greater you cast has blitz."),
            (@"\benters? with an additional X \+1/\+1 counters on it\b", "enters with X additional +1/+1 counters on it"),
            (@"^Enchanted creature is (an? [A-Z][a-z]+ with base power and toughness \d+/\d+)\. It has ([a-z]+) and loses all other abilities\.$", "Enchanted creature loses all abilities and is $1 and $2."),
            (@"\b(target creatures you control) each gain\b", "$1 gain"),
            (@"^As long as another player controls enchanted creature, it can't attack or block\. Otherwise, ~ has umbra armor\.$",
                "As long as an opponent controls enchanted creature, enchanted creature can't attack or block.\nAs long as you control enchanted creature, ~ has umbra armor."),
            (@"\bIf at least one ([A-Z][a-z]+) card is milled this way, ", "If a $1 card was milled this way, "),
            (@"\bfor each ([A-Z][a-z]+), ([A-Z][a-z]+), and/or ([A-Z][a-z]+) you control\b", "for each permanent that's one of $1/$2/$3 you control"),
            (@"^At the beginning of your end step, (.+)\. Do this only (once) each turn\.$", "At the beginning of your end step, $1."),
            (@"\bshuffles? him into (?:their|his) library\b", "shuffles ~ into their library"),
            (@"\bif you would draw a card, you may instead search\b", "if you would draw a card, you may search"),
        }.Select(r => (new Regex(r.Item1, Options), r.Item2)).ToArray();

        // ---------------------------------------------------------------- Nouns, conditions and amounts

        private static readonly Regex GrownByYou = new Regex(@"^(?<noun>.+?) that you've put one or more \+1/\+1 counters on this turn$", Options);
        private static readonly Regex NotSick = new Regex("^(?<noun>.+?) without summoning sickness$", Options);
        private static readonly Regex OneOfThree = new Regex("^permanents? that's one of (?<types>[A-Za-z/]+)(?<rest> you control)?$", Options);

        private bool AddRestQualifier(ref string text, List<Func<CardInstance, EffectContext, bool>> conditions)
        {
            var match = GrownByYou.Match(text);
            if (match.Success)
            {
                conditions.Add((card, c) => c.State.History.Any(e => e.Type == TriggerType.CounterPlaced && e.CounterType == CounterType.PlusOnePlusOne && e.Card == card && (e.DoneBy ?? e.PlayerId) == c.ControllerId));
                text = match.Groups["noun"].Value;
                return true;
            }
            match = NotSick.Match(text);
            if (match.Success)
            {
                conditions.Add((card, _) => !card.IsHeldBySummoningSickness);
                text = match.Groups["noun"].Value;
                return true;
            }
            match = OneOfThree.Match(text);
            if (match.Success)
            {
                var types = match.Groups["types"].Value.Split('/').Select(ParseType).ToList();
                if (types.Contains(null)) return false;
                conditions.Add((card, _) => types.Any(card.Effective.HasType));
                text = "permanent" + match.Groups["rest"].Value;
                return true;
            }
            return false;
        }

        private static readonly Regex TopCardIs = new Regex("^the top card of your library is (?:an? )?(?<what>white|blue|black|red|green|colorless|[a-z]+ card)$", Options);
        private static readonly Regex HasNotHurt = new Regex("^(?:~|it) hasn't dealt damage yet$", Options);
        private static readonly Regex ManyAttackers = new Regex("^the number of attacking creatures is greater than (?<than>[^,.]+)$", Options);
        private static readonly Regex AttacksAlone = new Regex("^(?:it's|~ is) attacking alone$", Options);
        private static readonly Regex WereCreature = new Regex("^(?:they were|it was|he was|she was) a creature$", Options);
        private static readonly Regex MilledOne = new Regex("^an? (?<what>[A-Za-z]+) card was milled this way$", Options);
        private static readonly Regex CastWithOption = new Regex("^(?:they were|it was|he was|she was|~ was) cast using (?<name>web-slinging|teamwork|mayhem|sneak)$", Options);

        private Condition ParseRestCondition(string text)
        {
            var match = TopCardIs.Match(text);
            if (match.Success)
            {
                var what = match.Groups["what"].Value;
                var filter = what.EndsWith("card", StringComparison.OrdinalIgnoreCase) ? ParsePileCards(what) : null;
                if (filter != null) return new Condition(text, c => c.Controller.Library.FirstOrDefault() is CardInstance top && filter.Matches(top, c));
                if (what.EndsWith("card", StringComparison.OrdinalIgnoreCase)) return null;
                var color = ParseColor(what);
                return new Condition(text, c => c.Controller.Library.FirstOrDefault() is CardInstance top && (color == null ? top.Effective.Colors.Count == 0 : top.Effective.Colors.Contains(color.Value)));
            }
            if (HasNotHurt.IsMatch(text)) return new Condition(text, c => !c.Source.HasDealtDamage);
            match = ManyAttackers.Match(text);
            if (match.Success)
            {
                var than = ParseExpression(match.Groups["than"].Value) ?? (ParseWord(match.Groups["than"].Value) is int n && n >= 0 ? n : (Amount)null);
                return than == null ? null : new Condition(text, c => (c.State.Combat?.Attackers.Count(a => a.Target != GameTarget.None && c.State.GetCard(a.CardId).IsCreature) ?? 0) > than.Evaluate(c));
            }
            if (AttacksAlone.IsMatch(text)) return new Condition(text, c => c.State.Combat is CombatState combat && combat.Attackers.Count == 1 && combat.Attackers[0].CardId == c.Source.InstanceId);
            if (WereCreature.IsMatch(text)) return new Condition(text, c => (c.Trigger?.Snapshot ?? c.Item?.SourceSnapshot)?.Looks.HasType("Creature") == true);
            match = MilledOne.Match(text);
            if (match.Success && ParseType(match.Groups["what"].Value) is string type) return new Condition(text, c => c.MovedCards.Any(o => o.From == ZoneType.Library && o.To == ZoneType.Graveyard && o.Card.Looks.HasType(type)));
            match = CastWithOption.Match(text);
            if (match.Success)
            {
                var name = match.Groups["name"].Value;
                return new Condition(text, c => name.Equals(Condition.FindOption(c), StringComparison.OrdinalIgnoreCase));
            }
            return null;
        }

        private static readonly Regex AllHands = new Regex("^(?:the total number of|the number of) cards in all players' hands$", Options);
        private static readonly Regex ColorsItHas = new Regex("^the number of colors (?:it is|that creature is)$", Options);
        private static readonly Regex HeadsCount = new Regex("^the number of (?:coins that came up heads|flips you won)$", Options);
        private static readonly Regex PowerOfFallen = new Regex("^the total power of (?<what>[A-Za-z]+?)s that died this turn$", Options);

        private Amount ParseRestAmount(string text)
        {
            if (AllHands.IsMatch(text)) return new Amount(text, c => c.State.LivingPlayers.Sum(p => p.Hand.Count));
            if (ColorsItHas.IsMatch(text) && (_scope.It ?? _scope.That) is CardSet it) return new Amount(text, c => it.Find(c).Select(o => o.Effective.Colors.Count).DefaultIfEmpty(0).Max());
            if (HeadsCount.IsMatch(text)) return new Amount(text, c => c.LastAmount);
            var match = PowerOfFallen.Match(text);
            if (match.Success && ParseType(match.Groups["what"].Value) is string type)
            {
                return new Amount(text, c => c.State.History.Where(e => e.Type == TriggerType.Dies && e.Snapshot?.Looks.HasType(type) == true).Sum(e => Math.Max(0, e.Snapshot.Power)));
            }
            return null;
        }

        // ---------------------------------------------------------------- One sentence

        private static readonly Rule[] SeldomRests =
        {
            new Rule(@"turn all other nontoken creatures face down", (p, m) => new Act(c =>
            {
                foreach (var card in c.State.Battlefield.Where(o => o != c.Source && o.IsCreature && !o.IsToken && !o.IsFaceDown).ToList()) c.Game.TurnFaceDown(card.InstanceId);
            })),
            new Rule(@"exchange your hand and library, then shuffle", (p, m) => new Act(SeldomRest.ExchangeHandAndLibrary)),
            new Rule(@"exile all but the bottom (?:card|(?<n>[a-z]+) cards) of (?<who>[^.]+?)'s library", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var n = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 1;
                return who == null || n < 1 ? null : new Act(c => c.Game.MoveCards(who.Find(c).SelectMany(o => o.Library.Take(Math.Max(0, o.Library.Count - n))).Select(o => o.InstanceId).ToList(), ZoneType.Exile));
            }),
            new Rule(@"flip (?<n>[a-z]+) coins", (p, m) => ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 1 ? new Script(c => SeldomRest.FlipSeveral(c, n)) : null),
            new Rule(@"(?<who>target opponent|target player|that player|you) skips? (?:their|your) next X turns, where X is (?<x>[^.]+)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var x = who == null ? null : p.ParseExpression(m.Groups["x"].Value);
                return x == null ? null : new Act(c =>
                {
                    var n = x.Evaluate(c);
                    if (n > 0) foreach (var player in who.Find(c)) c.Game.SkipNext(player.PlayerId, null, n);
                });
            }),
            new Rule(@"(?<who>that player|target player|target opponent) exiles a card from their hand", (p, m) =>
                p.ParsePlayers(m.Groups["who"].Value) is PlayerSet who ? new Script(c => SeldomScripts.ExileTheirChoice(c, who, new CardFilter("card"), ZoneType.Hand, false, false)) : null),
            new Rule(@"you may exile an? (?<what>[A-Za-z ]+?) card from each graveyard", (p, m) =>
                p.ParsePileCards(m.Groups["what"].Value + " card") is CardFilter filter ? new Script(c => SeldomRest.ExileFromEachGraveyard(c, filter)) : null),
            new Rule(@"you may cast up to (?<n>[a-z]+) spells from among face-up cards your opponents own from exile without paying their mana costs", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new Script(c => SeldomRest.CastTheirExiled(c, n)) : null),
            new Rule(@"(?:until end of turn, )?you may cast spells from among cards exiled with ~, and (?:mana of any type can be spent to cast them|you may spend mana as though it were mana of any (?:color|type) to cast (?:those spells|that spell))(?: until end of turn)?", (p, m) =>
                new AllowPlaying(CardSet.ExiledWithSource, Duration.EndOfTurn) { OnlySpells = true, Spends = FindManaUse(m.Value) }),
            new Rule(@"return ~ and the exiled card to their owner's hand", (p, m) =>
                new Act(c => c.Game.MoveCards(CardSet.Source.Find(c).Concat(CardSet.ExiledWithSource.Find(c)).Select(o => o.InstanceId).ToList(), ZoneType.Hand))),
            new Rule(@"search your library for a card named (?<name>.+?) or an? (?<what>[A-Za-z ]+? card), reveal it, put it into your hand, then shuffle", (p, m) =>
            {
                var (name, filter) = (m.Groups["name"].Value, p.ParsePileCards(m.Groups["what"].Value));
                return filter == null ? null : new SearchLibrary(new CardFilter($"{filter.Text} or {name}") { Where = (card, c) => card.Face.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || filter.Matches(card, c) }, ZoneType.Hand);
            }),
            new Rule(@"the next spell you cast this turn has affinity for (?<what>[a-z]+)", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value + " you control");
                return filter == null ? null : new Act(c => c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value)
                {
                    CostChange = new CostChange(new CardFilter("spells"), Side.You, ManaCost.Parse("{1}")) { IsOnlyNext = true, Times = Amount.CountOf(filter) }
                }, Duration.EndOfTurn));
            }),
            new Rule(@"creatures your opponents control attack each combat if able until your next turn", (p, m) =>
                new ChangeEvenLater(new CardFilter("creatures your opponents control", "Creature") { Side = Side.Opponent }, _ => new Modification { Keywords = new[] { Keyword.MustAttack } }, Duration.UntilYourNextTurn)),
            new Rule(@"you may attach an Equipment you control to (?<it>it|that token|that creature|~)", (p, m) =>
                p.FindMeant(m.Groups["it"].Value) is CardSet host ? new Script(c => SeldomRest.AttachOne(c, host)) : null),
        };

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] SeldomRestPassages =
        {
            new Rule(@"You get an emblem with ""(?<text>[^""]+)""\.?", (p, m) => CreateEmblemOf(m.Groups["text"].Value) is CardDefinition emblem ? new CreateEmblem(emblem) : null),
            new Rule(@"(?<first>Return an? [^.]+? card from your graveyard to your hand)\. If you can't, (?<then>[^.]+)\.", (p, m) =>
            {
                var (first, then) = (p.ParseSentence(m.Groups["first"].Value), p.ParseSentence(m.Groups["then"].Value));
                return first == null || then == null ? null : new Sequence(first, new Conditional(new Condition("you couldn't", c => !c.MovedCards.Any(o => o.From == ZoneType.Graveyard && o.To == ZoneType.Hand)), then));
            }),
            new Rule(@"Choose a nonland card name, then reveal the top (?<n>[a-z]+) cards of your library\. Put all cards with the chosen name from among them into your hand and the rest into your graveyard\.", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new Script(c => SeldomRest.NameAndTake(c, n)) : null),
            new Rule(@"Choose a card name\. (?<when>Whenever a creature with the chosen name deals combat damage to a player this turn, (?<then>[^.]+)\.)", (p, m) =>
            {
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null || p._scope.Targets.Count > 0 ? null : new Sequence(new Script(SeldomRest.ChooseName), new Script(c => new SetUpTrigger(m.Groups["when"].Value,
                    new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Matching, SeldomRest.Named(c.ChosenType)) { OnlyToPlayers = true }, then) { IsRepeated = true, IsOnlyThisTurn = true }.Run(c)));
            }),
            new Rule(@"Choose any number of artifact tokens and/or creature tokens you control with different names\. For each of them, create a token that's a copy of it\.", (p, m) => new Script(SeldomRest.CopyDifferentTokens)),
            new Rule(@"Choose (?<cards>up to [a-z]+ target creatures)\. For each of them, put X \+1/\+1 counters on it, where X is the number of colors it is\.", (p, m) =>
                p.ParseCards(m.Groups["cards"].Value) is CardSet cards ? new Act(c =>
                {
                    foreach (var card in cards.Find(c)) if (card.Effective.Colors.Count > 0) c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, card.Effective.Colors.Count);
                }) : null),
            new Rule(@"(?:Starting with you, )?each player chooses (?:(?<n>[a-z]+) (?<what>[a-z ]+?)s|an? (?<what>[a-z ]+?)) they control\. (?:Destroy|(?<sac>Sacrifice)) (?:all other \k<what>s|the rest)\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                var n = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 1;
                return filter == null || n < 1 || m.Groups["sac"].Success ? null : new Script(c => SeldomRest.KeepSome(c, filter, n));
            }),
            new Rule(@"(?:Starting with you, )?each player chooses a creature\. Destroy each creature chosen this way\.", (p, m) => new Script(SeldomRest.DestroyChosen)),
            new Rule(@"You may put an? (?<what>[a-z]+) card from your hand onto the battlefield\. If that card is an? (?<if>[a-z]+) card, it enters tapped and attacking\.", (p, m) =>
            {
                var (filter, type) = (p.ParsePileCards(m.Groups["what"].Value + " card"), ParseType(m.Groups["if"].Value));
                return filter == null || type == null ? null : new Script(c => SeldomRest.PutFromHand(c, filter, type));
            }),
            new Rule(@"For each player, search that player's library for a nonland card and exile it, then that player shuffles\. You may cast those cards without paying their mana costs\.", (p, m) =>
                new Sequence(new Script(SeldomRest.SearchEveryLibrary), new CastNow(CardSet.Selected) { IsAnyNumber = true })),
            new Rule(@"Put all creature cards exiled with ~ onto the battlefield face down under your control\. They're (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creatures)\.", (p, m) => FaceDown.FindFace(m.Groups["look"].Value) is int face
                ? new Script(c => SeldomLine.EnterAsStrangers(c, CardSet.ExiledWithSource.Find(c).Where(o => o.Zone == ZoneType.Exile && o.Face.IsCreature).ToList(), face, false)) : null),
            new Rule(@"You may put the exiled card onto the battlefield if it's an? (?<what>[a-z]+) card\. If you don't put it onto the battlefield, put it into its owner's hand\.", (p, m) =>
                ParseType(m.Groups["what"].Value) is string type ? new Script(c => SeldomRest.EnterOrTake(c, type)) : null)
        };

        // ---------------------------------------------------------------- Whole lines

        private static readonly Regex CascadesUpToX = new Regex("^(?<yours>During your turn, )?spells you cast from your hand with mana value X or less have cascade, where X is (?<x>[^.]+)\\.$", Options);
        private static readonly Regex RevealsFirstDraw = new Regex(@"^Reveal the first card you draw on each of your turns\. Whenever you reveal a land card this way, (?<land>.+?\.) Whenever you reveal a nonland card this way, (?<other>.+)$", Options);
        private static readonly Regex TurnsOthersDown = new Regex("^As ~ enters, turn all other nontoken creatures face down\\.$", Options);
        private static readonly Regex KeepsItsCounters = new Regex("^Counters remain on ~ as it moves to any zone other than a player's hand or library\\.$", Options);
        private static readonly Regex EntersStunned = new Regex(@"^~ enters with a number of (?<type>[a-z]+) counters on it equal to (?<n>[a-z]+) minus X\. If X is (?<x>\d+) or less, it enters tapped\.$", Options);

        private bool TryRestLine(string line)
        {
            var match = CascadesUpToX.Match(line);
            if (match.Success)
            {
                _scope = new Scope();
                if (!(ParseExpression(match.Groups["x"].Value) is Amount most)) return false;
                var isYours = match.Groups["yours"].Success;
                _behavior.Triggers.Add(new TriggeredAbility(line, new TriggerCondition(TriggerType.CastSpell, TriggerSubject.Matching, new CardFilter("spells"))
                {
                    Player = Side.You, Fits = (e, c) => e.Item?.CastFrom == ZoneType.Hand && (!isYours || c.State.ActivePlayerId == c.ControllerId) && e.Card.ManaValue <= most.Evaluate(c)
                }, new Mode(line, new DigForSpell(Amount.ManaValueOf(CardSet.TriggerCard).Plus(-1), isDiscover: false))));
                return true;
            }
            match = RevealsFirstDraw.Match(line);
            if (match.Success)
            {
                return new[] { ("land", true), ("other", false) }.All(half =>
                {
                    _scope = new Scope();
                    _scope.Mention(CardSet.TriggerCard);
                    var modes = ParseModes(Wording.Capitalize(match.Groups[half.Item1].Value), out var minimum, out var maximum);
                    if (modes == null || (_scope.UsesX && _scope.X == null)) return false;
                    var when = new TriggerCondition(TriggerType.DrawsCard)
                    {
                        Player = Side.You, NumberThisTurn = 1, Fits = (e, c) => c.State.ActivePlayerId == c.ControllerId && e.Drawn != null && e.Drawn.Face.HasType("Land") == half.Item2
                    };
                    _behavior.Triggers.Add(WithModes(new TriggeredAbility(line, when, modes.ToArray()), minimum, maximum));
                    return true;
                });
            }
            if (TurnsOthersDown.IsMatch(line))
            {
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                _behavior.Enters.Does = (game, card) =>
                {
                    foreach (var other in card.Game.Battlefield.Where(o => o != card && o.IsCreature && !o.IsToken && !o.IsFaceDown).ToList()) game.TurnFaceDown(other.InstanceId);
                };
                return true;
            }
            if (KeepsItsCounters.IsMatch(line)) return _behavior.KeepsCounters = true;
            match = EntersStunned.Match(line);
            if (match.Success && !_isSpell && _hasX)
            {
                var (n, x) = (ParseWord(match.Groups["n"].Value.ToLowerInvariant()), int.Parse(match.Groups["x"].Value));
                if (n < 1) return false;
                _behavior.Enters = _behavior.Enters ?? new EntersRule();
                _behavior.Enters.IsTapped = true;
                _behavior.Enters.UntappedIf = new Condition($"X is more than {x}", c => c.X > x);
                _behavior.Enters.MoreCounters.Add((match.Groups["type"].Value.ToLowerInvariant(), new Amount($"{n} minus X", c => Math.Max(0, n - c.X))));
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- Events

        private static readonly Regex AimedAtOrCast = new Regex("^a creature you control or a creature spell you control becomes the target of a spell or ability an opponent controls$", Options);
        private static readonly Regex StruckByFoe = new Regex("^(?:a source an opponent controls deals damage to ~|(?<creature>a creature) deals combat damage to ~)$", Options);
        private static readonly Regex GetsAttached = new Regex("^(?:an? (?<what>Aura|Equipment) you control|(?<it>~)) becomes attached to a creature(?: you control)?$", Options);
        private static readonly Regex HurtsItsOnlyTarget = new Regex("^an instant or sorcery spell you control that targets only a single creature deals damage to that creature$", Options);
        private static readonly Regex AttacksWalkers = new Regex("^an opponent attacks one or more planeswalkers you control$", Options);
        private static readonly Regex LaterSpells = new Regex("^enchanted player casts a spell other than the first spell they cast each turn or copies a spell$", Options);
        private static readonly Regex FightsDressed = new Regex("^equipped creature blocks or becomes blocked by one or more creatures$", Options);

        private List<TriggerCondition> ParseRestEvent(string text)
        {
            if (AimedAtOrCast.IsMatch(text))
            {
                var found = ParseEvent("a creature you control becomes the target of a spell or ability an opponent controls");
                return found?.Append(new TriggerCondition(TriggerType.SpellBecomesTarget)
                {
                    Fits = (e, c) => e.Card.Face.IsCreature && e.Card.ControllerId == c.ControllerId && e.Item.ControllerId != c.ControllerId
                }).ToList();
            }
            var match = StruckByFoe.Match(text);
            if (match.Success)
            {
                var isCreature = match.Groups["creature"].Success;
                _scope.Mention(DamageSource);
                _scope.ThatMuch = Amount.FromTrigger;
                _scope.ThatPlayer = new PlayerSet("that source's controller", c => c.Trigger?.Source == null ? Array.Empty<PlayerState>() : new[] { c.State.GetPlayer(c.Trigger.Source.ControllerId) });
                return One(new TriggerCondition(TriggerType.IsDealtDamage, TriggerSubject.Source)
                {
                    IsForEachSource = true, Fits = (e, c) => e.Source != null && (isCreature ? e.IsCombatDamage && e.Source.IsCreature : e.Source.ControllerId != c.ControllerId)
                });
            }
            match = GetsAttached.Match(text);
            if (match.Success)
            {
                var (type, isIt, isYours) = (match.Groups["what"].Value, match.Groups["it"].Success, match.Value.EndsWith("a creature you control", StringComparison.OrdinalIgnoreCase));
                var host = new CardSet("that creature", c => c.Trigger == null ? Array.Empty<CardInstance>() : new[] { c.State.GetCard(c.Trigger.Amount) }.Where(o => o.Zone == ZoneType.Battlefield));
                _scope.Mention(host);
                return One(new TriggerCondition(TriggerType.BecomesAttached, isIt ? TriggerSubject.Source : TriggerSubject.Anything)
                {
                    Player = isIt ? Side.Any : Side.You,
                    Fits = (e, c) => (isIt || e.Card.Effective.HasType(Wording.Capitalize(type))) && c.State.GetCard(e.Amount) is CardInstance to && to.IsCreature && (!isYours || to.ControllerId == c.ControllerId)
                });
            }
            if (HurtsItsOnlyTarget.IsMatch(text))
            {
                _scope.Mention(CardSet.TriggerCard);
                _scope.ThatMuch = Amount.FromTrigger;
                return One(new TriggerCondition(TriggerType.IsDealtDamage)
                {
                    IsForEachSource = true, Fits = (e, c) => e.Card.IsCreature && e.Source != null && e.SourceItem is StackItem spell && spell.Kind == StackItemKind.Spell && spell.ControllerId == c.ControllerId &&
                        (e.Source.Face.HasType("Instant") || e.Source.Face.HasType("Sorcery")) && spell.Targets.Count > 0 && spell.Targets.All(t => t.CardId == e.Card.InstanceId)
                });
            }
            if (AttacksWalkers.IsMatch(text))
            {
                return One(new TriggerCondition(TriggerType.Attacks)
                {
                    Player = Side.Opponent, Fits = (e, c) => e.Card == null && c.State.Combat?.Attackers.Any(a => a.Target.CardId is int id && c.State.GetCard(id) is CardInstance walker && walker.IsPlaneswalker && walker.ControllerId == c.ControllerId) == true
                });
            }
            if (LaterSpells.IsMatch(text))
            {
                _scope.ThatPlayer = PlayerSet.TriggerPlayer;
                bool IsEnchanted(TriggerEvent e, EffectContext c) => e.PlayerId == c.Source.AttachedToPlayerId;
                return new List<TriggerCondition>
                {
                    new TriggerCondition(TriggerType.CastSpell) { Fits = (e, c) => IsEnchanted(e, c) && c.State.History.Count(o => o.Type == TriggerType.CastSpell && o.PlayerId == e.PlayerId) > 1 },
                    new TriggerCondition(TriggerType.CopiesSpell) { Fits = IsEnchanted }
                };
            }
            if (FightsDressed.IsMatch(text))
            {
                _scope.Those = new CardSet("those creatures", c => c.Trigger?.Card == null || c.State.Combat == null ? Enumerable.Empty<CardInstance>()
                    : c.State.Combat.Attackers.Where(a => a.CardId == c.Trigger.Card.InstanceId).SelectMany(a => a.BlockerIds)
                        .Concat(c.State.Combat.Attackers.Where(a => a.BlockerIds.Contains(c.Trigger.Card.InstanceId)).Select(a => a.CardId)).Distinct().Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Battlefield));
                return new List<TriggerCondition> { new TriggerCondition(TriggerType.Blocks, TriggerSubject.Attached), new TriggerCondition(TriggerType.BecomesBlocked, TriggerSubject.Attached) };
            }
            return null;
        }

        // ---------------------------------------------------------------- Rules

        private static readonly StaticRule[] SeldomRestStatics =
        {
            new StaticRule(@"(?:~ is|it's) an? (?<sub>[A-Z][a-z]+ )?(?<artifact>artifact )?creature(?: in addition to its other types)?", (p, m) =>
            {
                var sub = m.Groups["sub"].Success ? ParseType(m.Groups["sub"].Value.Trim()) : null;
                if (m.Groups["sub"].Success && sub == null) return null;
                var types = new[] { "Creature", m.Groups["artifact"].Success ? "Artifact" : null, sub }.Where(t => t != null).ToArray();
                return new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Source, Change = new Modification { AddTypes = types } } };
            }),
            new StaticRule(@"All (?<land>[A-Z][a-z]+)s and all (?<type>[A-Z][a-z]+)s are 1/1 (?<color>[a-z]+) \k<type> creatures and \k<land> lands in addition to their other types", (p, m) =>
            {
                var (land, type, color) = (ParseType(m.Groups["land"].Value), ParseType(m.Groups["type"].Value), ParseColor(m.Groups["color"].Value));
                return land == null || type == null || color == null ? null : new[]
                {
                    new StaticAbility(m.Value)
                    {
                        AppliesTo = TriggerSubject.Matching, Cards = new CardFilter($"{land}s and {type}s", land, type),
                        Change = new Modification { AddTypes = new[] { "Creature", "Land", type, land }, SetColors = new[] { color.Value }, SetPower = 1, SetToughness = 1 }
                    }
                };
            }),
            new StaticRule(@"(?<who>[^,.]+?) (?:has|have) exploit", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["who"].Value);
                return filter == null || !(ParseGiven("Exploit") is CardBehavior exploits) ? null : new[] { new StaticAbility(m.Value) { AppliesTo = TriggerSubject.Matching, Cards = filter, Change = new Modification { Abilities = exploits } } };
            }),
            new StaticRule(@"(?<who>nonblack|nonwhite|nonblue|nonred|nongreen|black|white|blue|red|green|[a-z]+) creatures can't attack you(?<walkers> or planeswalkers you control)? unless their controller pays \{(?<n>\d+)\} for each creature they control that's attacking you", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["who"].Value + " creatures");
                return cards == null ? null : Only(m, new RuleChange(RuleType.AttackTax) { Player = Side.You, Amount = int.Parse(m.Groups["n"].Value), OnlyToPlayers = !m.Groups["walkers"].Success, Cards = cards });
            }),
            new StaticRule(@"(?:during your turn, )?you may cast cards exiled with ~ and you may cast them as though they had flash\. (?:Mana of any type can be spent to cast those spells|you may spend mana as though it were mana of any (?:color|type) to cast that spell)", (p, m) => new[]
            {
                new StaticAbility(m.Value)
                {
                    Condition = m.Value.StartsWith("during", StringComparison.OrdinalIgnoreCase) ? Condition.YourTurn : null,
                    Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Exile, OfAnyOwner = true, OnlyExiledWithIt = true, ForSpells = true, IsAnyTime = true, Spends = FindManaUse(m.Value) }
                }
            }),
            new StaticRule(@"you may play lands and cast spells from among cards exiled with ~\. (?:Mana of any type can be spent to cast those spells|(?:If you cast a spell this way, )?you may spend mana as though it were mana of any (?:color|type) to cast (?:it|that spell))", (p, m) =>
                Only(m, new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Exile, OfAnyOwner = true, OnlyExiledWithIt = true, ForSpells = true, ForLands = true, Spends = FindManaUse(m.Value) })),
            new StaticRule(@"once during each of your turns, you may cast a spell from your hand by paying life equal to its mana value rather than paying its mana cost", (p, m) => new[]
            {
                new StaticAbility(m.Value) { Condition = Condition.YourTurn, Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Hand, ForSpells = true, PaysLifeInstead = true, IsOncePerTurn = true } }
            }),
            new StaticRule(@"if an? (?<what>[^,]*?creature[^,]*?) would die, instead exile it and put a number of \+1/\+1 counters equal to that creature's power on ~", (p, m) =>
            {
                var cards = p.ParsePermanents(m.Groups["what"].Value);
                if (cards == null) return null;
                return Replace(m, new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = cards, OnlyFromBattlefield = true, ExilesFor = (game, source, exiled) =>
                {
                    if (exiled.Power > 0 && source.Zone == ZoneType.Battlefield) game.AddCounters(source.InstanceId, CounterType.PlusOnePlusOne, exiled.Power);
                } });
            }),
            new StaticRule(@"if ~ would be put into a graveyard from the battlefield, instead exile it and take an extra turn after this one", (p, m) =>
                Replace(m, new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard)
                {
                    Cards = new CardFilter("this") { Where = (card, c) => card == c.Source }, OnlyFromBattlefield = true, ExilesFor = (game, _, exiled) => game.AddExtraTurn(exiled.ControllerId)
                })),
            new StaticRule(@"if ~ would deal combat damage to a creature, prevent that damage and that creature's owner shuffles it into their library", (p, m) =>
                Only(m, new RuleChange(RuleType.Damage)
                {
                    Player = Side.Any, Cards = new CardFilter("this") { Where = (card, c) => card == c.Source }, HarmedCards = CardFilter.Creature, OnlyToPermanents = true, OnlyCombat = true, Prevents = true,
                    WhenPrevented = (game, c, _, target, __) =>
                    {
                        if (!(target.CardId is int id)) return;
                        var ownerId = c.State.GetCard(id).OwnerId;
                        game.MoveCard(id, ZoneType.Library);
                        game.Shuffle(ownerId);
                    }
                })),
            new StaticRule(@"if a player would draw a card, that player exiles that card face up instead", (p, m) =>
                Only(m, new RuleChange(RuleType.DrawsOtherwise) { Player = Side.Any, Instead = new Act(c =>
                {
                    if (!(c.Controller.Library.FirstOrDefault() is CardInstance top)) return;
                    c.Game.MoveCard(top.InstanceId, ZoneType.Exile);
                    c.Game.LinkExiledCards(c.Item, new[] { top.InstanceId }, false);
                }) })),
            new StaticRule(@"if a spell or ability an opponent controls causes you to discard a card, you may reveal that card and put it on top of your library instead of putting it anywhere else", (p, m) =>
                Only(m, new RuleChange(RuleType.DiscardsOntoLibrary) { Player = Side.You, OnlyByOpponents = true })),
            new StaticRule(@"if a creature you control would connive, instead you draw a card, then that creature connives", (p, m) => Only(m, new RuleChange(RuleType.DrawsBeforeConniving) { Player = Side.You })),
            new StaticRule(@"as you cascade, you may put a land card from among the exiled cards onto the battlefield tapped", (p, m) => Only(m, new RuleChange(RuleType.TakesLandWhileCascading) { Player = Side.You })),
            new StaticRule(@"a player losing unspent mana causes that player to lose that much life", (p, m) => Only(m, new RuleChange(RuleType.UnspentManaHurts) { Player = Side.Any })),
            new StaticRule(@"Sagas you control have read ahead", (p, m) => Only(m, new RuleChange(RuleType.SagasReadAhead) { Player = Side.You })),
            new StaticRule(@"the first spell you cast from anywhere other than your hand each turn has demonstrate", (p, m) =>
            {
                p._behavior.Triggers.Add(new TriggeredAbility(m.Value, new TriggerCondition(TriggerType.CastSpell)
                {
                    Player = Side.You,
                    Fits = (e, c) => e.Item != null && e.Item.CastFrom != ZoneType.Hand && c.State.History.Count(o => o.Type == TriggerType.CastSpell && o.PlayerId == e.PlayerId && o.Item != null && o.Item.CastFrom != ZoneType.Hand) == 1
                }, new Mode(m.Value, new Demonstrate())));
                return Array.Empty<StaticAbility>();
            })
        };
    }
}

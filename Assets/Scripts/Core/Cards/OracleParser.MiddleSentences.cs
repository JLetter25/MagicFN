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
    // Sentences that cards of middling popularity share. What they do is in Effects/MiddleEffects.cs.
    internal sealed partial class OracleParser
    {
        // ---------------------------------------------------------------- One sentence

        private static readonly Regex BringsBackAtRandom = new Regex("^return (?<n>an?|two|three) (?<what>.*?cards?) at random from your graveyard to (?<to>your hand|the battlefield)(?<tapped> tapped)?$", Options);
        private static readonly Regex ExilesAtRandom = new Regex("^exile an? (?<what>.*?card(?: with mana value [^,.]+?)?) at random from your graveyard$", Options);
        private static readonly Regex AttachesAllTo = new Regex("^attach all (?<what>(?:Equipment|Auras|Auras and Equipment) you control) to (?<to>~|that creature|it)$", Options);
        private static readonly Regex GoadedWhile = new Regex("^as long as ~ remains on the battlefield, (?<cards>that creature) is also goaded$", Options);
        private static readonly Regex SacrificesUnlessEnergy = new Regex(@"^at the beginning of the next end step, sacrifice that token unless you pay an amount of \{E\} equal to its mana value$", Options);
        private static readonly Regex CopiesForExiled = new Regex(@"^copy (?:it|that card)(?: (?<n>two|three|four) times)?$", Options);
        private static readonly Regex CountersEverything = new Regex("^counter all spells your opponents control and all abilities your opponents control$", Options);
        private static readonly Regex GreatestCommander = new Regex("^each player may discard their hand and draw cards equal to the greatest mana value of a commander they own on the battlefield or in the command zone$", Options);
        private static readonly Regex OthersCopyIt = new Regex("^each player other than its controller creates a token that's a copy of it$", Options);
        private static readonly Regex AttachesEach = new Regex("^for each Aura and Equipment you control, you may attach it to a creature you control$", Options);
        private static readonly Regex PaysLifePerCreature = new Regex("^for each creature, its controller sacrifices it unless they pay X life$", Options);
        private static readonly Regex DeniesEach = new Regex(@"^for each spell and ability your opponents control, counter it unless its controller pays \{(?<n>\d+)\}$", Options);
        private static readonly Regex ReturnsToldLater = new Regex("^return it to the battlefield under its owner's control at the beginning of the next end step$", Options);
        private static readonly Regex NoLifeEver = new Regex("^(?<who>they|that player) can't gain life for the rest of the game$", Options);
        private static readonly Regex HurtInTurn = new Regex("^sacrifice (?<what>that token|it) unless (?<cost>.+)$", Options);
        private static readonly Regex GivesCreatureAbility = new Regex(@"^(?<cards>creature cards in your graveyard) gain ""You may cast ~ from your graveyard"" until end of turn$", Options);
        private static readonly Regex PutsInAnyOrder = new Regex("^put (?<n>[a-z]+) counters? of any kind on it$", Options);

        private static readonly Regex HurtsWhatWasHurt = new Regex(@"^(?:~|it) deals (?<n>\d+) damage to that permanent or player$", Options);
        private static readonly Regex BecomesOtherType = new Regex("^it's an? (?<type>[A-Z][a-z]+) in addition to its other types and has no abilities$", Options);
        private static readonly Regex DestroysThatWalker = new Regex("^destroy that planeswalker$", Options);
        private static readonly Regex TapsAllOf = new Regex("^tap all lands that player controls$", Options);
        private static readonly Regex LosesUnless = new Regex(@"^that source's controller loses (?<n>\d+) life unless they pay \{(?<cost>\d+)\}$", Options);
        private static readonly Regex LosesProtections = new Regex("^(?<cards>permanents your opponents control) lose hexproof, indestructible, protection, shroud, and ward until end of turn$", Options);
        private static readonly Regex NoPlanes = new Regex("^(?:roll the planar die|planeswalk|chaos ensues)$", Options);
        private static readonly Regex TurnsFaceDown = new Regex("^turn (?<cards>target creature) face down$", Options);
        private static readonly Regex ExilesUnlessBearer = new Regex("^at the beginning of the next end step, exile that token unless ~ is your Ring-bearer$", Options);
        private static readonly Regex TakesCommanders = new Regex("^put all commanders you own from the command zone and from your graveyard into your hand$", Options);
        private static readonly Regex FreesPrisoner = new Regex(@"^put (?<cards>target (?:creature )?card with mana value X exiled with ~) into its owner's graveyard$", Options);
        private static readonly Regex PutsOneOrBoth = new Regex("^(?<may>you may )put an? (?<one>[a-z]+ card) and/or an? (?<two>[a-z]+ card) from your hand onto the battlefield$", Options);
        private static readonly Regex FreesAll = new Regex("^return all cards exiled with ~ to their owner's hand and you lose that much life$", Options);
        private static readonly Regex StunsOthers = new Regex("^put a stun counter on each of those creatures (?:you don't control|your opponents control)$", Options);
        private static readonly Regex StaysTappedWhile = new Regex("^(?:it|that creature|that permanent) doesn't untap during its controller's untap step for as long as you control ~$", Options);
        private static readonly Regex TurnsUp = new Regex("^(?:you may )?turn a (?:face-down )?permanent you control face up$", Options);
        private Effect ParseMiddleSentence(string text)
        {
            var match = BringsBackAtRandom.Match(text);
            if (match.Success)
            {
                var count = ParseWord(match.Groups["n"].Value.ToLowerInvariant());
                var filter = ParsePileCards(Regex.Replace(match.Groups["what"].Value, "cards$", "card", Options));
                if (filter == null || count < 1) return null;
                filter.Side = Side.You;
                var (toHand, isTapped) = (match.Groups["to"].Value.EndsWith("hand", StringComparison.OrdinalIgnoreCase), match.Groups["tapped"].Success);
                _scope.Mention(CardSet.Selected);
                return new Script(c => MiddleScripts.ReturnAtRandom(c, filter, count, toHand, isTapped));
            }
            match = ExilesAtRandom.Match(text);
            if (match.Success)
            {
                var filter = ParsePileCards(match.Groups["what"].Value);
                if (filter == null) return null;
                filter.Side = Side.You;
                _scope.Mention(CardSet.Selected);
                return new Act(c =>
                {
                    var options = filter.FindIn(ZoneType.Graveyard, c).ToList();
                    c.Selected.Clear();
                    if (options.Count == 0) return;
                    var card = options[c.State.Random.Next(options.Count)];
                    c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                    if (card.Zone == ZoneType.Exile) c.Selected.Add(card.InstanceId);
                });
            }
            match = AttachesAllTo.Match(text);
            if (match.Success)
            {
                var what = ParsePermanents(match.Groups["what"].Value);
                var to = ParseCards(match.Groups["to"].Value);
                return what == null || to == null ? null : new Act(c =>
                {
                    var host = to.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
                    if (host == null) return;
                    foreach (var card in what.FindIn(ZoneType.Battlefield, c).Where(o => o != host && SceneScripts.CanBeAttached(o, host, c)).ToList()) c.Game.Attach(card.InstanceId, host.InstanceId);
                });
            }
            match = GoadedWhile.Match(text);
            if (match.Success)
            {
                return On(match, cards => new Act(c =>
                {
                    if (!c.IsSourceStillThere) return;
                    var (source, zoneChanges) = (c.Source, c.Source.ZoneChangeCount);
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards.Find(c).ToList(), new Modification { Keywords = new[] { Keyword.GoadedBy + c.ControllerId } }, Duration.Permanent, c.ControllerId)
                    {
                        IsOver = () => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != zoneChanges
                    });
                }));
            }
            if (SacrificesUnlessEnergy.IsMatch(text))
            {
                if (!((_scope.That ?? _scope.It) is CardSet token)) return null;
                return new SetUpTrigger("Sacrifice that token unless you pay {E} equal to its mana value.", new TriggerCondition(TriggerType.EndStep), new Script(c =>
                {
                    var card = token.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
                    if (card == null) return Enumerable.Empty<ChoiceRequest>();
                    var sacrifice = new Sacrifice(new CardSet("that token", _ => new[] { card }));
                    return card.ManaValue == 0 ? Enumerable.Empty<ChoiceRequest>() : new UnlessPays(PlayerSet.You, new Cost { Energy = card.ManaValue }, sacrifice).Run(c);
                }));
            }
            if (CountersEverything.IsMatch(text)) return new Act(c => c.LastAmount = MiddleScripts.CounterAll(c, i => i.ControllerId != c.ControllerId));
            if (GreatestCommander.IsMatch(text)) return new Script(MiddleScripts.TradeHandsForCommanders);
            if (OthersCopyIt.IsMatch(text) && _scope.It is CardSet copied)
            {
                return new Script(c =>
                {
                    var card = copied.Recall(c).FirstOrDefault();
                    if (card == null) return Enumerable.Empty<ChoiceRequest>();
                    var controller = c.Remember(card).ControllerId;
                    return new CreateTokenCopy(copied, 1, new PlayerSet("each other player", x => PlayerSet.Everyone.Find(x).Where(o => o.PlayerId != controller).ToList()), null).Run(c);
                });
            }
            if (AttachesEach.IsMatch(text)) return new Script(MiddleScripts.AttachEach);
            if (PaysLifePerCreature.IsMatch(text))
            {
                _scope.UsesX = true;
                return new Script(MiddleScripts.KillingWave);
            }
            match = DeniesEach.Match(text);
            if (match.Success)
            {
                var price = match.Groups["n"].Value;
                return new Script(c => MiddleScripts.DenyEach(c, price));
            }
            match = NoLifeEver.Match(text);
            if (match.Success)
            {
                var who = _scope.ThatPlayer;
                return who == null ? null : new Act(c =>
                {
                    var ids = who.Find(c).Select(o => o.PlayerId).ToList();
                    if (ids.Count > 0) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("A player can't gain life for the rest of the game.") { Rule = new RuleChange(RuleType.CannotGainLife) { Player = Side.Any, OnlyPlayerIds = ids } }, Duration.Permanent);
                });
            }
            match = GivesCreatureAbility.Match(text);
            if (match.Success)
            {
                return new Act(c =>
                {
                    var cards = Fixed(c.Controller.Graveyard.Where(o => o.Face.IsCreature), "those creature cards");
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("You may cast those creature cards from your graveyard this turn.") { Rule = new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Graveyard, ForSpells = true, Cards = cards } }, Duration.EndOfTurn);
                });
            }
            match = HurtsWhatWasHurt.Match(text);
            if (match.Success)
            {
                if (!_scope.HurtInEvent)
                {
                    // It is the target of the sentence before.
                    var index = _scope.Targets.FindIndex(t => t.Players == Side.Any && t.Cards != null);
                    return index < 0 || _scope.Targets.Count > 1 ? null : new DealDamage(int.Parse(match.Groups["n"].Value), index);
                }
                return new Act(c =>
                {
                    var target = c.Trigger?.Type == TriggerType.IsDealtDamage ? GameTarget.Card(c.Trigger.Card.InstanceId) : c.Trigger?.PlayerId is int id ? GameTarget.Player(id) : GameTarget.None;
                    if (!target.IsNone) c.Game.DealDamage(c.Source.InstanceId, target, int.Parse(match.Groups["n"].Value));
                });
            }
            match = BecomesOtherType.Match(text);
            if (match.Success && ParseType(match.Groups["type"].Value) != null && _scope.It is CardSet changed)
            {
                var type = match.Groups["type"].Value;
                return new ChangeUntilEot(changed, _ => new Modification { AddTypes = new[] { type }, RemovesAbilities = true }) { Duration = Duration.Permanent };
            }
            if (DestroysThatWalker.IsMatch(text) && _scope.It is CardSet walker) return new DestroyPermanent(walker);
            if (TapsAllOf.IsMatch(text) && _scope.ThatPlayer is PlayerSet owner)
            {
                return new TapPermanent(new CardSet("lands", c => owner.Find(c).SelectMany(o => o.Battlefield).Where(o => o.Effective.HasType("Land")).ToList()));
            }
            match = LosesUnless.Match(text);
            if (match.Success)
            {
                if (!_scope.ControllerOfSource) return null;
                var who = MiddleScripts.ControllerOfSource;
                return new UnlessPays(who, Cost.OfMana($"{{{match.Groups["cost"].Value}}}"), new LoseLife(who, int.Parse(match.Groups["n"].Value)));
            }
            match = LosesProtections.Match(text);
            if (match.Success)
            {
                return On(match, cards => new ChangeUntilEot(cards, c => new Modification
                {
                    RemoveKeywords = cards.Find(c).SelectMany(o => o.Effective.Keywords).Where(k => k.StartsWith(Keyword.ProtectionFrom, StringComparison.OrdinalIgnoreCase) || k.StartsWith("Ward", StringComparison.OrdinalIgnoreCase))
                        .Concat(new[] { Keyword.Hexproof, Keyword.Indestructible, Keyword.Shroud }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                }), allowGroups: true);
            }
            // There are no planes in this game, so nothing happens. (901.3, and the rulings of these cards)
            if (NoPlanes.IsMatch(text)) return new Act(c => c.Game.Write("This is not a Planechase game, so nothing happens."));
            match = TurnsFaceDown.Match(text);
            if (match.Success)
            {
                return On(match, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c).ToList()) c.Game.TurnFaceDown(card.InstanceId);
                }));
            }
            if (ExilesUnlessBearer.IsMatch(text) && _scope.That is CardSet wraith)
            {
                return new SetUpTrigger("Exile that token unless ~ is your Ring-bearer.", new TriggerCondition(TriggerType.EndStep), new Script(c =>
                    RingBearer.Find(c).Contains(c.Source) ? Enumerable.Empty<ChoiceRequest>() : new ExilePermanent(wraith).Run(c)));
            }
            if (TakesCommanders.IsMatch(text))
            {
                return new Act(c => c.Game.MoveCards(c.State.Cards.Where(o => o.IsCommander && o.OwnerId == c.ControllerId && (o.Zone == ZoneType.Command || o.Zone == ZoneType.Graveyard)).Select(o => o.InstanceId).ToList(), ZoneType.Hand));
            }
            if (FreesPrisoner.IsMatch(text))
            {
                var index = _scope.Targets.Count;
                var isCreature = Regex.IsMatch(text, " creature card ", Options);
                _scope.UsesX = true;
                _scope.Targets.Add(new TargetSpec($"target {(isCreature ? "creature " : "")}card with mana value X exiled with ~", new CardFilter("card exiled with it") { Where = (card, c) => (!isCreature || (!card.IsHidden && card.Face.HasType("Creature"))) && (c.IsXOpen || card.ManaValue == c.X) && FindExiledWith(c.State, c.Source).Contains(card) }, ZoneType.Exile) { DependsOnX = true });
                return new Act(c =>
                {
                    foreach (var card in CardSet.Target(index).Find(c).ToList()) c.Game.MoveCard(card.InstanceId, ZoneType.Graveyard);
                });
            }
            match = PutsOneOrBoth.Match(text);
            if (match.Success)
            {
                var (one, two) = (ParseSentence($"you may put a {match.Groups["one"].Value} from your hand onto the battlefield"), ParseSentence($"you may put a {match.Groups["two"].Value} from your hand onto the battlefield"));
                return one == null || two == null ? null : new Sequence(one, two);
            }
            if (FreesAll.IsMatch(text))
            {
                return new Act(c =>
                {
                    var cards = FindExiledWith(c.State, c.Source).ToList();
                    c.Game.MoveCards(cards.Select(o => o.InstanceId).ToList(), ZoneType.Hand);
                    if (cards.Count > 0) c.Game.ChangeLife(c.ControllerId, -cards.Count);
                });
            }
            if (StunsOthers.IsMatch(text) && (_scope.Those ?? _scope.It) is CardSet tapped)
            {
                return new Act(c =>
                {
                    foreach (var card in tapped.Find(c).Where(o => o.ControllerId != c.ControllerId).ToList()) c.Game.AddCounters(card.InstanceId, CounterType.Stun, 1);
                });
            }
            if (StaysTappedWhile.IsMatch(text) && (_scope.That ?? _scope.It) is CardSet frozen)
            {
                return new Act(c =>
                {
                    if (!c.IsSourceStillThere || c.Source.ControllerId != c.ControllerId) return;
                    var (source, zoneChanges, you) = (c.Source, c.Source.ZoneChangeCount, c.ControllerId);
                    c.Game.AddContinuousEffect(new ContinuousEffect(frozen.Find(c).ToList(), new Modification { Keywords = new[] { Keyword.DoesNotUntap } }, Duration.Permanent, you)
                    {
                        IsOver = () => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != zoneChanges || source.ControllerId != you
                    });
                });
            }
            if (TurnsUp.IsMatch(text)) return new Script(c => MiddleScripts.TurnOneUp(c, c.Controller.Battlefield.Where(o => o.IsFaceDown).ToList()));
            return null;
        }

        // ---------------------------------------------------------------- Several sentences

        private static readonly Rule[] MiddlePassages =
        {
            // "Sacrifice a creature. If you do, draw a card." Whether that was done shows in what has happened.
            new Rule(@"(?<all>(?!You may (?:pay|sacrifice|discard) |If |Choose |Flip |Roll ).+?\.""? If (?:you|they|that player|the player|that opponent) (?:do|does), .+)", (p, m) =>
            {
                var sentences = SplitSentences(m.Groups["all"].Value).ToList();
                if (sentences.Count < 2) return null;
                var done = Regex.Match(sentences[1], "^If (?:you|they|that player|the player|that opponent) (?:do|does), (?<then>.+)$", Options);
                if (!done.Success || Regex.IsMatch(done.Groups["then"].Value, @"\binstead\b", Options)) return null;
                // "Create a Treasure token, then you may sacrifice an artifact. If you do, ..." is only about the last part.
                var last = Regex.Match(sentences[0], "^(?<before>[^\"]+), then (?<last>you may [^\"]+)$", Options);
                var before = last.Success ? p.ParseSentence(last.Groups["before"].Value) : null;
                if (last.Success && before == null) return null;
                var first = p.ParseSentence(last.Success ? last.Groups["last"].Value : sentences[0]);
                var then = first == null ? null : p.ParseSentence(done.Groups["then"].Value);
                if (then == null) return null;
                Effect effect = new Script(c => MiddleScripts.IfDone(c, first, then));
                if (before != null) effect = new Sequence(before, effect);
                if (sentences.Count == 2) return effect;
                var rest = p.ParseEffect(string.Join(" ", sentences.Skip(2)));
                return rest == null ? null : new Sequence(effect, rest);
            }),
            // Targets that the sentences after it are about.
            new Rule(@"Choose (?<cards>(?:any number of|up to (?:#|X)|X|one, two, or three|one or two|two|three) target [^.]+?|(?:another )?target [^.]+?)(?<equal> with equal toughness)?\. (?<rest>.+)", (p, m) =>
            {
                var first = p._scope.Targets.Count;
                var cards = p.ParseCards(m.Groups["cards"].Value);
                if (cards == null) return null;
                if (m.Groups["equal"].Success) foreach (var target in p._scope.Targets.Skip(first)) target.SharesToughness = true;
                p._scope.Mention(cards);
                p._scope.Those = p._scope.Chosen = cards;
                return p.Then(m, new Sequence());
            }),
            new Rule(@"Choose an opponent\. (?<rest>.+)", (p, m) =>
            {
                p._scope.ThatPlayer = ChooseOpponent.Chosen;
                return p.Then(m, new ChooseOpponent(PlayerSet.Opponents, false));
            }),
            new Rule(@"(?<who>You and (?:that player|target opponent)) each (?<does>[^.]+)\.(?<rest>.*)", (p, m) =>
            {
                var who = p.ParsePlayers(m.Groups["who"].Value);
                var does = who == null ? null : p.ParseParts(PlayerSet.Deciding, m.Groups["does"].Value);
                return does == null ? null : p.Then(m, new ForEachPlayer(who, does));
            }),
            new Rule(@"Choose a color\. Target opponent exiles the top X cards of their library\. For each card of the chosen color exiled this way, (?<then>[^.]+)\.", (p, m) =>
            {
                p._scope.UsesX = true;
                var who = p.AddPlayerTarget(TargetSpec.Opponent);
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => MiddleScripts.ExileColor(c, who, then));
            }),
            new Rule(@"Choose a counter on target permanent or player\. Give that permanent or player another counter of that kind\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target permanent or player", new CardFilter("permanent")) { Players = Side.Any });
                var index = p._scope.Targets.Count - 1;
                return new Script(c => MiddleScripts.AddSameCounter(c, index));
            }),
            new Rule(@"For each (?<what>creature you control of the chosen type), create a token that's a copy of that creature\. Those tokens gain haste\. Exile them at the beginning of the next end step\.", (p, m) =>
            {
                var filter = p.ParsePermanents(m.Groups["what"].Value);
                return filter == null ? null : p.ParseEffect("Create a token that's a copy of each creature you control of the chosen type. Those tokens gain haste. Exile them at the beginning of the next end step.");
            }),
            new Rule(@"They look at the top four cards of your library and separate them into a face-down pile and a face-up pile\. Put one pile into your hand and the other into your graveyard\.(?<rest>.*)", (p, m) =>
                p._scope.ThatPlayer is PlayerSet who ? p.Then(m, new Script(c => MiddleScripts.HiddenPiles(c, who, 4))) : null),
            new Rule(@"Exile the top three cards of your library in a face-down pile, then exile the top three cards of your library in another face-down pile\. Look at the cards in each pile, then turn a pile of your choice face up\. An opponent chooses one of those piles\. Put that pile into your hand and the other into your graveyard\.(?<rest>.*)", (p, m) =>
                p.Then(m, new Script(c => MiddleScripts.TwoHiddenPiles(c, 3)))),
            new Rule(@"(?<who>~ deals damage to you) equal to the total mana value of those cards\. Put them onto the battlefield under your control\.", (p, m) =>
            {
                if (!(p._scope.Those is CardSet those)) return null;
                return new Sequence(new DealDamage(new Amount("the total mana value", c => those.Find(c).Sum(o => o.ManaValue)), null, PlayerSet.You), new MoveToZone(those, ZoneType.Battlefield) { UnderYourControl = true, SelectsCards = true });
            }),
            new Rule(@"Choose artifact, creature, or land\. Tap all untapped permanents of the chosen type target player controls, or untap all tapped permanents of that type that player controls\.", (p, m) =>
            {
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => MiddleScripts.Turnabout(c, who));
            }),
            new Rule(@"(?<exile>(?:.+, then )?exile (?:target instant or sorcery card from (?:a|your) graveyard|an? [a-z ]*?card at random from your graveyard))\. Copy (?:it|that card)(?: (?:(?<n>two|three|four) times|X times, where X is (?<x>[^.]+)))?\. You may cast the cop(?:y|ies) without paying (?:its|their) mana costs?\.(?<rest>.*)", (p, m) =>
            {
                var exile = p.ParseSentence(m.Groups["exile"].Value);
                if (exile == null || !(p._scope.It is CardSet card)) return null;
                var count = m.Groups["x"].Success ? p.ParseExpression(m.Groups["x"].Value) : m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : (Amount)1;
                return count == null ? null : p.Then(m, new Sequence(exile, new Script(c => MiddleScripts.CastCopies(c, card, count.Evaluate(c)))));
            }),
            // Chandra, Pyromaster
            new Rule(@"(?<exile>Exile the top [a-z]+ cards of your library)\. Choose an? (?<what>[a-z ]+? card) exiled this way(?: and copy it|\. Copy it)(?: (?<n>two|three|four) times)?\. You may cast the cop(?:y|ies) without paying (?:its|their) mana costs?\.(?<rest>.*)", (p, m) =>
            {
                var (exile, filter) = (p.ParseSentence(m.Groups["exile"].Value), p.ParsePileCards(m.Groups["what"].Value));
                var count = m.Groups["n"].Success ? ParseWord(m.Groups["n"].Value.ToLowerInvariant()) : 1;
                return exile == null || filter == null ? null : p.Then(m, new Sequence(exile, new Script(c => MiddleScripts.CopyOneOf(c, FindExiledNow(c).Where(o => filter.Matches(o, c)).ToList(), count))));
            }),
            new Rule(@"For each opponent, choose a (?<what>creature) that player controls\. Create a token that's a copy of one of those creatures, except its power is equal to the total power of those creatures, its toughness is equal to the total toughness of those creatures, and it's a colorless Eldrazi creature\.", (p, m) =>
                new Script(MiddleScripts.CombineCreatures)),
            new Rule(@"For each opponent, choose a nonland permanent that player controls\. Destroy one of them chosen at random\.", (p, m) =>
            {
                var filter = p.ParsePermanents("nonland permanent");
                return new Sequence(new Script(c => WiderScripts.ChooseOfEach(c, true, filter, ZoneType.Battlefield, false)), new Act(c =>
                {
                    if (c.Selected.Count > 0) c.Game.Destroy(new[] { c.Selected[c.State.Random.Next(c.Selected.Count)] });
                }));
            }),
            new Rule(@"(?<first>Put .+ onto the battlefield under your control)\. Each of them enters with an additional (?<type>[+-]1/[+-]1) counter on it\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                return first == null ? null : new Sequence(first, new AddCounters(CardSet.Selected, m.Groups["type"].Value, 1));
            }),
            new Rule(@"Each opponent exiles cards from the top of their library until they have exiled cards with total mana value (?<n>\d+) or greater this way\. Until end of turn, you may cast cards exiled this way without paying their mana costs\.", (p, m) =>
                new Sequence(new Act(c => TailScripts.ExileUpToTotal(c, PlayerSet.Opponents, int.Parse(m.Groups["n"].Value))), new AllowPlaying(CardSet.Selected, Duration.EndOfTurn) { OnlySpells = true, IsFree = true })),
            new Rule(@"Choose target instant or sorcery spell\. Each opponent may copy that spell and may choose new targets for the copy they control\. You copy that spell once plus an additional time for each opponent who copied the spell this way\. You may choose new targets for the copies you control\.", (p, m) =>
            {
                var index = p.AddStackTarget("target instant or sorcery spell");
                return index < 0 ? null : new Script(c => MiddleScripts.TemptWithCopies(c, index));
            }),
            new Rule(@"Each opponent secretly chooses silence or snitch, then the choices are revealed\. If each opponent chose silence, ~ deals (?<all>\d+) damage to each of them\. If each opponent chose snitch, ~ deals (?<none>\d+) damage to each of them\. Otherwise, ~ deals (?<some>\d+) damage to each opponent who chose silence\.", (p, m) =>
                new Script(c => MiddleScripts.PrisonersDilemma(c, int.Parse(m.Groups["all"].Value), int.Parse(m.Groups["none"].Value), int.Parse(m.Groups["some"].Value)))),
            new Rule(@"Each opponent separates the creatures they control into two piles\. For each opponent, you choose one of their piles\. Each opponent sacrifices the creatures in their chosen pile\.", (p, m) => new Script(MiddleScripts.MakeAnExample)),
            new Rule(@"Each player exiles all cards from their hand face down and draws (?<n>[a-z]+) cards\. At the beginning of the next end step, each player discards their hand and returns to their hand each card they exiled this way\.", (p, m) =>
                ParseWord(m.Groups["n"].Value.ToLowerInvariant()) is int n && n > 0 ? new Script(c => MiddleScripts.BorrowHands(c, n)) : null),
            new Rule(@"(?:(?<first>Draw a card)\. )?Each player may put a land card from their hand onto the battlefield, then each opponent who didn't draws a card\.", (p, m) =>
            {
                var may = new Script(MiddleScripts.EachMayPutLand);
                return m.Groups["first"].Success ? new Sequence(new DrawCards(PlayerSet.You, 1), may) : (Effect)may;
            }),
            new Rule(@"Remove up to X counters from target permanent\. For each counter removed this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var cards = p.ParseCards("target permanent");
                p._scope.UsesX = true;
                if (cards == null) return null;
                p._scope.Factor = Amount.ThatMany;
                var then = p.ParseSentence(m.Groups["then"].Value);
                p._scope.Factor = null;
                p._scope.UsesFactor = false;
                return then == null ? null : new Sequence(new Script(c => MiddleScripts.RemoveAnyCounters(c, cards, c.X)), then);
            }),
            new Rule(@"For each player, choose friend or foe\. (?<rest>.+)", (p, m) =>
            {
                // "Each friend" and "each foe" in the sentences after it.
                var friends = new PlayerSet("each friend", c => c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(o => c.Votes.Any(v => v.PlayerId == o.PlayerId && v.Choice == 1)).ToList());
                var foes = new PlayerSet("each foe", c => c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(o => c.Votes.Any(v => v.PlayerId == o.PlayerId && v.Choice == 0)).ToList());
                var steps = new List<Effect> { new Script(MiddleScripts.ChooseFriends) };
                foreach (var sentence in SplitSentences(m.Groups["rest"].Value))
                {
                    var one = Regex.Match(sentence, "^Each (?<who>friend|foe) (?<does>[^.]+)\\.$", Options);
                    if (!one.Success) return null;
                    var does = p.ParseParts(PlayerSet.Deciding, one.Groups["does"].Value);
                    if (does == null) return null;
                    steps.Add(new ForEachPlayer(one.Groups["who"].Value.Equals("friend", StringComparison.OrdinalIgnoreCase) ? friends : foes, does));
                }
                return new Sequence(steps.ToArray());
            }),
            new Rule(@"If a permanent you control would be put into a graveyard from the battlefield this turn, exile it instead\. Return it to the battlefield under its owner's control at the beginning of the next end step\.", (p, m) =>
                new Script(c => MiddleScripts.SaveEverything(c))),
            new Rule(@"(?<first>Counter target activated or triggered ability)\. If a permanent's ability is countered this way, activated abilities of that permanent can't be activated this turn\.", (p, m) =>
            {
                var index = p.AddStackTarget("target activated or triggered ability");
                return index < 0 ? null : new Act(c =>
                {
                    var item = StackTargets.Find(c, index);
                    if (item == null) return;
                    c.Game.CounterStackItem(item.Id);
                    var card = c.State.GetCard(item.SourceCardId);
                    if (c.State.Stack.Contains(item) || card.Zone != ZoneType.Battlefield) return;
                    c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(m.Value) { Rule = new RuleChange(RuleType.CannotActivate) { Player = Side.Any, Cards = Fixed(new[] { card }, "that permanent") } }, Duration.EndOfTurn);
                });
            }),
            new Rule(@"Choose target permanent card in your graveyard\. If it has mana value (?<n>\d+) or less, you may put it onto the battlefield\. If you don't put it onto the battlefield, put it into your hand\.(?<rest>.*)", (p, m) =>
            {
                var cards = p.ParseCards("target permanent card in your graveyard");
                return cards == null ? null : p.Then(m, new Script(c => SceneScripts.ReturnToEither(c, cards, cards.Find(c).Any(o => o.ManaValue <= int.Parse(m.Groups["n"].Value)), false)));
            }),
            new Rule(@"Counter target spell\. If that spell targets a commander you control, instead counter that spell, (?<then>[^.]+)\.", (p, m) =>
            {
                var index = p.AddStackTarget("target spell");
                var then = p.ParseSentence(m.Groups["then"].Value);
                if (index < 0 || then == null) return null;
                return new Script(c =>
                {
                    var item = StackTargets.Find(c, index);
                    if (item == null) return Enumerable.Empty<ChoiceRequest>();
                    var isAimed = item.Targets.Any(t => t.CardId is int id && c.State.TryGetCard(id, out var card) && card.IsCommander && card.Zone == ZoneType.Battlefield && card.ControllerId == c.ControllerId);
                    c.Game.CounterSpell(item.SourceCardId);
                    return isAimed ? then.Run(c) : Enumerable.Empty<ChoiceRequest>();
                });
            }),
            new Rule(@"Counter target spell\. If that spell is countered this way, exile it instead of putting it into its owner's graveyard, then you may cast it without paying its mana cost\.", (p, m) =>
            {
                var index = p.AddStackTarget("target spell");
                return index < 0 ? null : new Script(c =>
                {
                    var item = StackTargets.Find(c, index);
                    if (item == null) return Enumerable.Empty<ChoiceRequest>();
                    var card = c.State.GetCard(item.SourceCardId);
                    c.Game.CounterAndExile(card.InstanceId);
                    return card.Zone != ZoneType.Exile ? Enumerable.Empty<ChoiceRequest>() : new CastNow(new CardSet("it", _ => new[] { card })).Run(c);
                });
            }),
            new Rule(@"As many times as you choose, you may exile the top card of your library\. If the total mana value of the cards exiled this way is (?<n>\d+) or less, you may cast any number of spells from among those cards without paying their mana costs\.", (p, m) =>
                new Script(c => MiddleScripts.DanceWithCalamity(c, int.Parse(m.Groups["n"].Value)))),
            new Rule(@"Flip a coin until you lose a flip or choose to stop flipping\. If you lose a flip, ~ has no effect\. If you win one or more flips, ~ deals 3 damage to target creature\. If you win two or more flips, ~ deals 6 damage to each opponent\. If you win three or more flips, draw nine cards and untap all lands you control\.", (p, m) =>
            {
                var target = p.ParseCards("target creature");
                return new Script(c => MiddleScripts.FieryGambit(c, target));
            }),
            new Rule(@"(?<exile>For each player, exile up to one target nonland permanent that player controls)\. For each permanent exiled this way, its controller cloaks the top card of their library\.", (p, m) =>
            {
                var exile = p.ParseSentence(m.Groups["exile"].Value);
                return exile == null ? null : new Script(c => MiddleScripts.ExileAndCloak(c, exile));
            }),
            new Rule(@"(?<exile>Exile all creatures)\. For each card exiled this way, you may play that card for as long as it remains exiled, and mana of any type can be spent to cast that spell\.(?<rest>.*)", (p, m) =>
                p.Then(m, new Sequence(new Act(c =>
                {
                    var cards = c.State.Battlefield.Where(o => o.IsCreature).Select(o => o.InstanceId).ToList();
                    c.Game.MoveCards(cards, ZoneType.Exile);
                    c.Selected.Clear();
                    c.Selected.AddRange(cards.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
                }), new AllowPlaying(CardSet.Selected, Duration.Permanent) { Spends = ManaUse.AnyType }))),
            new Rule(@"(?<first>Exile the top (?<n>[a-z]+) cards of your library)\. Until the end of your next turn, you may play those cards\. If (?<if>~ was cast from a graveyard), you may play cards this way without paying their mana costs\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                var condition = first == null ? null : p.ParseCondition(m.Groups["if"].Value);
                return condition == null ? null : new Sequence(first, new Conditional(condition, new AllowPlaying(CardSet.Selected, Duration.UntilEndOfYourNextTurn) { IsFree = true }, new AllowPlaying(CardSet.Selected, Duration.UntilEndOfYourNextTurn)));
            }),
            new Rule(@"Create (?<n>[a-z]+) tapped (?<token>[^.]+)\. If (?<if>[^,.]+), instead create \k<n> of those tokens that are tapped and attacking\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var (some, many) = (p.ParseSentence($"create {m.Groups["n"].Value} tapped {m.Groups["token"].Value}"), p.ParseSentence($"create {m.Groups["n"].Value} tapped and attacking {m.Groups["token"].Value}"));
                return condition == null || some == null || many == null ? null : new Conditional(condition, many, some);
            }),
            new Rule(@"Search your library for up to two (?<what>[^,.]+), reveal those cards,(?: and)? put one onto the battlefield tapped and the (?:other|rest) into your hand(?:\. Then|, then) shuffle\. If (?<if>[^,.]+), search your library for up to three \k<what> instead of two\.", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card"));
                var condition = p.ParseCondition(m.Groups["if"].Value);
                return filter == null || condition == null ? null : new Script(c => MiddleScripts.SearchAndDivide(c, filter, condition.IsMet(c) ? 3 : 2, 1));
            }),
            new Rule(@"Search your library for up to (?<n>[a-z]+) (?<what>[^,.]+?) and reveal them\. Put (?<few>[a-z]+) of them onto the battlefield tapped and the other into your hand, then shuffle\.", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "cards$", "card"));
                var (n, few) = (ParseWord(m.Groups["n"].Value.ToLowerInvariant()), ParseWord(m.Groups["few"].Value.ToLowerInvariant()));
                return filter == null || n < 1 || few < 1 ? null : new Script(c => MiddleScripts.SearchAndDivide(c, filter, n, few));
            }),
            new Rule(@"Each player may draw a card\. Each opponent who does can't attack you or permanents you control during their next turn\.", (p, m) => new Script(MiddleScripts.CivilOffer)),
            new Rule(@"(?<first>It deals [^.]+? damage to any (?:other )?target)\. If a player is dealt damage this way, (?<then>[^.]+)\.", (p, m) =>
            {
                var index = p._scope.Targets.Count;
                var first = p.ParseSentence(m.Groups["first"].Value);
                if (first == null || p._scope.Targets.Count != index + 1) return null;
                p._scope.ThatPlayer = PlayerSet.Target(index);
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Sequence(first, new Conditional(new Condition("a player was dealt damage", c => c.State.History.Skip(c.EventsBefore).Any(e => e.Type == TriggerType.PlayerIsDealtDamage)), then));
            }),
            new Rule(@"(?<cards>(?:target|each) .+?) becomes an? 0/0 artifact creature\. Put (?<n>[a-z]+) \+1/\+1 counters on each artifact that became a creature this way\.", (p, m) =>
            {
                var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return count < 1 ? null : p.On(m, cards => new Script(c =>
                {
                    c.Selected.Clear();
                    c.Selected.AddRange(cards.Find(c).Select(o => o.InstanceId).ToList());
                    return new Sequence(new ChangeUntilEot(CardSet.Selected, _ => new Modification { AddTypes = new[] { "Artifact", "Creature" }, SetPower = 0, SetToughness = 0 }) { Duration = Duration.Permanent },
                        new AddCounters(CardSet.Selected, CounterType.PlusOnePlusOne, count)).Run(c);
                }));
            }),
            new Rule(@"Sacrifice an artifact\. If you do, search your library for an artifact card\. If that card's mana value is less than or equal to the sacrificed artifact's mana value, put it onto the battlefield\. If it's greater, you may pay \{X\}, where X is the difference\. If you do, put it onto the battlefield\. If you don't, put it into its owner's graveyard\. Then shuffle\.", (p, m) => new Script(MiddleScripts.Transmute)),
            new Rule(@"Return each Aura card from your graveyard to the battlefield\. Only creatures can be enchanted this way\.", (p, m) => new Script(c => MiddleScripts.PutOnCreatures(c, c.Controller.Graveyard.Where(o => o.Effective.HasType("Aura")).ToList(), null))),
            new Rule(@"(?<first>Return target creature card from your graveyard to the battlefield), then return (?<cards>up to two target Aura and/or Equipment cards from your graveyard) to the battlefield attached to that creature\.", (p, m) =>
            {
                var first = p.ParseSentence(m.Groups["first"].Value);
                return first == null ? null : p.On(m, cards => new Sequence(first, new Script(c => MiddleScripts.PutOnCreatures(c, cards.Find(c).ToList(), c.Selected.Select(c.State.GetCard).FirstOrDefault(o => o.Zone == ZoneType.Battlefield)))));
            }),
            new Rule(@"Search your library for up to two basic land cards and/or (?<type>[A-Z][a-z]+) cards with different names, put them onto the battlefield tapped, then shuffle\.", (p, m) =>
            {
                var type = m.Groups["type"].Value;
                var filter = new CardFilter($"basic land or {type} card") { Where = (card, _) => (card.Effective.HasType("Basic") && card.Effective.HasType("Land")) || card.Effective.HasType(type) };
                return ParseType(type) == null ? null : new Script(c => MiddleScripts.SearchDifferent(c, filter, 2, ZoneType.Battlefield, true));
            }),
            new Rule(@"Search your library for (?<one>an? [^.,]+? card)\. If ~ was kicked, instead search your library for \k<one> and (?<two>an? [^.,]+? card)\. Reveal those cards, put them into your hand, then shuffle\.(?<rest>.*)", (p, m) =>
            {
                var one = p.ParseSentence($"search your library for {m.Groups["one"].Value}, reveal it, put it into your hand, then shuffle");
                var both = p.ParseSentence($"search your library for {m.Groups["one"].Value} and {m.Groups["two"].Value}, reveal those cards, put them into your hand, then shuffle");
                var kicked = p.ParseCondition("~ was kicked");
                return one == null || both == null || kicked == null ? null : p.Then(m, new Conditional(kicked, both, one));
            }),
            new Rule(@"Put a land card from their graveyard onto the battlefield tapped under your control\. It gains ""If ~ would leave the battlefield, exile it instead of putting it anywhere else\.""", (p, m) =>
                !(p._scope.ThatPlayer is PlayerSet who) ? null : new Sequence(new Script(c => MiddleScripts.TakeLandFrom(c, who)), new ExileWhenLeaving(CardSet.Selected))),
            new Rule(@"Roll X six-sided dice, where X is the number of Bobbleheads you control\. Create a tapped Treasure token for each even result\. If you rolled 6 exactly seven times, you win the game\.", (p, m) => new Script(MiddleScripts.LuckBobblehead)),
            new Rule(@"(?<choose>For each player, choose up to one other target artifact or creature that player controls)\. For as long as ~ remains on the battlefield, the chosen permanents become Treasure artifacts with ""(?<quote>[^""]+)"" and lose all other abilities\.", (p, m) =>
            {
                var tap = p.ParseSentence("for each player, tap up to one other target artifact or creature that player controls");
                var treasure = ParseQuoted(m.Groups["quote"].Value);
                if (tap == null || treasure == null) return null;
                var count = p._scope.Targets.Count;
                return new Act(c =>
                {
                    if (!c.IsSourceStillThere) return;
                    var (source, zoneChanges) = (c.Source, c.Source.ZoneChangeCount);
                    var cards = Enumerable.Range(0, count).SelectMany(i => CardSet.Target(i).Find(c)).ToList();
                    c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { AddTypes = new[] { "Artifact", "Treasure" }, ReplacesTypes = true, RemovesAbilities = true, Abilities = treasure }, Duration.Permanent, c.ControllerId)
                    {
                        IsOver = () => source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != zoneChanges
                    });
                });
            }),
            new Rule(@"Each opponent exiles a creature with the greatest power among creatures that player controls\. If (?<if>[^,.]+), ~ deals damage to each opponent equal to the power of the creature they exiled\.", (p, m) =>
                p.ParseCondition(m.Groups["if"].Value) is Condition condition ? new Script(c => MiddleScripts.SearingLight(c, condition)) : null),
            new Rule(@"Exile another target creature you control\. You may return that card to the battlefield under its owner's control\. If you don't, at the beginning of the next end step, return that card to the battlefield under its owner's control with a vigilance counter and a lifelink counter on it\.", (p, m) =>
            {
                var cards = p.ParseCards("another target creature you control");
                return new Script(c => MiddleScripts.ReturnNowOrLater(c, cards, new[] { "vigilance", "lifelink" }));
            }),
            new Rule(@"Search your library for a card\. If it's an? (?<type>[a-z]+) card, you may put it onto the battlefield\. Otherwise, put (?:it|that card) into your hand\. Then shuffle\.", (p, m) =>
                p.ParsePileCards(m.Groups["type"].Value + " card") is CardFilter type ? new Script(c => MiddleScripts.FindAny(c, type)) : null),
            new Rule(@"Search your library for a card\. If it's an? (?<type>[a-z]+) card, you may put it onto the battlefield\. Otherwise, put (?:it|that card) into its owner's hand, then shuffle\.", (p, m) =>
                p.ParsePileCards(m.Groups["type"].Value + " card") is CardFilter type ? new Script(c => MiddleScripts.FindAny(c, type)) : null),
            new Rule(@"Move a counter of each kind not on ~ from (?<cards>another target permanent you control) onto ~\.", (p, m) => p.On(m, cards => new Act(c =>
            {
                var from = cards.Find(c).FirstOrDefault();
                if (from == null || !c.IsSourceStillThere) return;
                foreach (var kind in from.Counters.Where(o => o.Value > 0 && c.Source.GetCounters(o.Key) == 0).Select(o => o.Key).ToList())
                {
                    c.Game.MoveCounters(from.InstanceId, c.Source.InstanceId, kind);
                }
            }))),
            new Rule(@"Move one or more counters from ~ onto (?<cards>another target permanent you control)\. If you do, (?<then>[^.]+)\.", (p, m) => p.On(m, cards =>
            {
                var then = p.ParseSentence(m.Groups["then"].Value);
                return then == null ? null : new Script(c => MiddleScripts.IfDone(c, new Script(x => MiddleScripts.MoveSomeCounters(x, cards)), then));
            })),
            new Rule(@"Turn (?<cards>target creature) face down\. It's a (?<look>2/2 [A-Z][a-z]+ (?:artifact )?creature)\.", (p, m) => FaceDown.FindFace(m.Groups["look"].Value) is int face
                ? p.On(m, cards => new Act(c =>
                {
                    foreach (var card in cards.Find(c)) c.Game.TurnFaceDown(card.InstanceId, face);
                }))
                : null),
            new Rule(@"Choose (?<cards>target creature you control)\. If damage would be dealt to that creature this turn, prevent that damage and put that many \+1/\+1 counters on it\.", (p, m) => p.On(m, cards => new Act(c =>
            {
                var those = Fixed(cards.Find(c), "that creature");
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("If damage would be dealt to that creature this turn, prevent that damage and put that many +1/+1 counters on it.")
                {
                    Rule = new RuleChange(RuleType.Damage) { Player = Side.Any, OtherCards = those, Prevents = true, ActsOnAllDamage = true, Worth = 1, WhenPrevented = (game, _, __, target, n) => { if (target.CardId is int id) game.AddCounters(id, CounterType.PlusOnePlusOne, n); } }
                }, Duration.EndOfTurn);
            }))),
            new Rule(@"You may exchange control of ~ and that spell\. If you do, you may choose new targets for the spell\.", (p, m) => new Script(MiddleScripts.TradeWithSpell)),
            new Rule(@"(?<first>.+)\. If you put fewer than (?<n>[a-z]+) lands onto the battlefield this way, proliferate a number of times equal to the difference\.", (p, m) =>
            {
                var first = p.ParseEffect(m.Groups["first"].Value + ".");
                var count = ParseWord(m.Groups["n"].Value.ToLowerInvariant());
                return first == null || count < 1 ? null : new Sequence(first, new Repeat(new Amount("the difference", c => Math.Max(0, count - c.MovedCards.Count(o => o.To == ZoneType.Battlefield))), new Proliferate()));
            }),
            new Rule(@"Choose a color\. Target player adds three mana of the chosen color for each artifact sacrificed this way\.", (p, m) =>
            {
                p._scope.UsesX = true;
                var who = p.AddPlayerTarget(TargetSpec.Player);
                return new Script(c => MiddleScripts.GiveColor(c, who, 3 * c.Paid.Count(o => o.Kind == CostKind.Sacrifice)));
            }),
            new Rule(@"Search your library for (?<what>an? [^.]+? card) with mana value less than or equal to (?<n>[^.]+?), exile that card, then shuffle\. You may cast that card without paying its mana cost\.", (p, m) =>
            {
                var filter = p.ParsePileCards(Regex.Replace(m.Groups["what"].Value, "^an? ", "", Options));
                var most = p.ParseExpression(m.Groups["n"].Value);
                if (filter == null || most == null) return null;
                return new Script(c =>
                {
                    var limit = most.Evaluate(c);
                    var small = new CardFilter(filter.Text) { Where = (card, x) => card.ManaValue <= limit && filter.Matches(card, x) };
                    return new Sequence(new Script(x => LateScripts.SearchAndExile(x, small, false)), new CastNow(CardSet.Selected)).Run(c);
                });
            }),
            new Rule(@"Destroy (?<cards>target creature) if no other creature has greater power\.", (p, m) => p.On(m, cards => new Conditional(p.ParseCondition("no other creature has greater power"), new DestroyPermanent(cards)))),
            new Rule(@"(?<then>[^.]+?) if (?<if>that creature has an? \S+ counter on it)\. If it doesn't, (?<else>[^.]+)\.", (p, m) =>
            {
                var condition = p.ParseCondition(m.Groups["if"].Value);
                var (yes, no) = condition == null ? (null, null) : (p.ParseSentence(m.Groups["then"].Value), p.ParseSentence(m.Groups["else"].Value));
                return yes == null || no == null ? null : new Conditional(condition, yes, no);
            }),
            new Rule(@"Return (?<list>up to one target [a-z]+ card(?:, (?:and )?up to one target [a-z]+ card)+) from your graveyard to your hand\.", (p, m) =>
                p.ParseEffect(string.Join(" ", Regex.Split(m.Groups["list"].Value, ", (?:and )?", Options).Select(one => $"Return {one} from your graveyard to your hand.")))),
            new Rule(@"Reveal target face-down permanent\. If it's a creature card, you may turn it face up\.", (p, m) =>
            {
                p._scope.Targets.Add(new TargetSpec("target face-down permanent", new CardFilter("face-down permanent") { Where = (card, _) => card.IsFaceDown }));
                var index = p._scope.Targets.Count - 1;
                return new Script(c => MiddleScripts.RevealAndTurnUp(c, CardSet.Target(index)));
            }),
            new Rule(@"Search your library for an? (?<what>[^.,]+? card) and put it into your graveyard\. If you do, ~ becomes a copy of that card until end of turn\. Then shuffle\.", (p, m) =>
            {
                var filter = p.ParsePileCards(m.Groups["what"].Value);
                return filter == null ? null : new Sequence(new SearchLibrary(filter, ZoneType.Graveyard), new BecomeCopy(CardSet.Source, CardSet.Selected, null, true));
            }),
            new Rule(@"(?<first>(?<one>Target creature you control) deals damage equal to its power to (?<two>target creature[^.]*))\. If (?<if>~ was kicked), the creature you control deals twice that much damage instead\.", (p, m) =>
            {
                var from = p.ParseCards(m.Groups["one"].Value);
                var to = from == null ? null : p.ParseCards(m.Groups["two"].Value);
                var kicked = p.ParseCondition(m.Groups["if"].Value);
                if (to == null || kicked == null) return null;
                var power = Amount.PowerOf(from);
                return new DealDamage(new Amount("its power, or twice that much", c => power.Evaluate(c) * (kicked.IsMet(c) ? 2 : 1)), to) { From = from };
            }),
            new Rule(@"you may pay (?<cost>\{\S+\})\. If you do, at the beginning of the next end step, (?<then>create a token that's a copy of that [a-z]+)\.", (p, m) =>
            {
                if (!(p._scope.It is CardSet card)) return null;
                var then = new SetUpTrigger(Capitalize(m.Groups["then"].Value) + ".", new TriggerCondition(TriggerType.EndStep), new CreateTokenCopy(card, 1, null, null));
                return new OptionalMay($"Pay {m.Groups["cost"].Value}?", then) { Cost = p.ParseCost(m.Groups["cost"].Value) };
            }),
            new Rule(@"Sacrifice X (?<type>[A-Z][a-z]+)s, then reveal cards from the top of your library until you reveal a number of \k<type> creature cards equal to the number of \k<type>s sacrificed this way\. Put those cards onto the battlefield and the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                var type = m.Groups["type"].Value;
                p._scope.UsesX = true;
                return ParseType(type) == null ? null : new Script(c => MiddleScripts.ReplaceAll(c, type));
            }),
            new Rule(@"For each opponent, choose up to one target (?<what>[^.]+?) that player controls\. For each permanent chosen this way, its controller may exile it\. Then if one or more of the chosen permanents are still on the battlefield, you search your library for up to that many land cards, put them onto the battlefield tapped, then shuffle\.", (p, m) =>
            {
                var tap = p.ParseSentence($"for each opponent, tap up to one target {m.Groups["what"].Value} that player controls");
                var count = p._scope.Targets.Count;
                return tap == null ? null : new Script(c => MiddleScripts.DisorientingChoice(c, count));
            }),
            new Rule(@"Reveal the top X plus one cards of your library\. Choose a creature card and/or a land card from among them\. Put those cards into your hand and the rest on the bottom of your library in a random order\. If X is 5 or more, instead put the chosen cards onto the battlefield or into your hand and the rest on the bottom of your library in a random order\.", (p, m) =>
            {
                p._scope.UsesX = true;
                return new Script(MiddleScripts.GreenSunsTwilight);
            }),
        };
    }
}

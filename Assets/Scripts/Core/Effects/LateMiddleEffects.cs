using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LateMiddleSentences.cs do.</summary>
    internal static class LateMiddleScripts
    {
        /// <summary>"You may cast a spell from your hand. If you don't, you may put a land onto the battlefield."</summary>
        public static IEnumerable<ChoiceRequest> IfYouDoNot(EffectContext c, Effect first, Effect then)
        {
            var before = c.State.History.Count;
            bool? isDone = null;
            foreach (var request in first.Run(c))
            {
                yield return request;
                isDone ??= request.IsYes;
            }
            var isYes = isDone == true;
            if (first is CastNow) isYes = c.State.History.Skip(before).Any(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId);
            if (isYes) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Choose an opponent. At the beginning of that player's next end step, you draw a card if they didn't attack you that turn. Otherwise, ..."</summary>
        public static IEnumerable<ChoiceRequest> WatchNextTurn(EffectContext c, string text, Effect peace, Effect attacked)
        {
            foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
            if (!(c.ChosenPlayerId is int watched)) yield break;
            var you = c.ControllerId;
            var didAttack = new Condition("they attacked you", x => x.State.History.Any(e => e.Type == TriggerType.Attacks && e.Snapshot?.ControllerId == watched && e.Snapshot.Attacks.PlayerId == you));
            var later = new SetUpTrigger(text, new TriggerCondition(TriggerType.EndStep) { Fits = (e, x) => x.State.ActivePlayerId == watched }, new Conditional(didAttack, attacked, peace));
            foreach (var request in later.Run(c)) yield return request;
        }

        /// <summary>"Untap all creatures, then those creatures phase out until this leaves the battlefield", with a counter for each.</summary>
        public static void PhaseOutAll(EffectContext c, string counter)
        {
            var creatures = c.State.Battlefield.Where(o => o.IsCreature).ToList();
            foreach (var card in creatures) c.Game.SetTapped(card.InstanceId, false);
            if (!c.IsSourceStillThere || c.Source.Zone != ZoneType.Battlefield) return;
            c.Game.PhaseOut(creatures.Select(o => o.InstanceId).ToList(), c.Source, false);
            var count = creatures.Count(o => o.Zone == ZoneType.PhasedOut);
            if (count > 0) c.Game.AddCounters(c.Source.InstanceId, counter, count);
        }

        private static IEnumerable<ChoiceRequest> ChooseDirection(EffectContext c)
        {
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose left or right.", Directions.Both.Select((d, i) => new ChoiceOption(
                $"{d} ({string.Join(", ", c.State.TurnOrderFrom(c.ControllerId).Select(o => $"{o.Name} to {c.State.GetPlayer(Directions.FindNearest(c.State, o.PlayerId, d)).Name}"))})", value: i)), c.Source.InstanceId);
            yield return ask;
            c.ChosenType = Directions.Both[ask.Value];
            c.Game.Write($"{c.Controller.Name} chooses {c.ChosenType.ToLowerInvariant()}.");
        }

        /// <summary>"Each player gains control of all nonland permanents controlled by the next player in the chosen direction."</summary>
        public static IEnumerable<ChoiceRequest> PassAround(EffectContext c, CardFilter filter)
        {
            foreach (var request in ChooseDirection(c)) yield return request;
            var gains = c.State.TurnOrderFrom(c.ControllerId).Select(o => (o.PlayerId, Cards: filter.FindIn(ZoneType.Battlefield, c).Where(b => b.ControllerId == Directions.FindNearest(c.State, o.PlayerId, c.ChosenType)).ToList())).ToList();
            foreach (var (playerId, cards) in gains.Where(g => g.Cards.Count > 0))
            {
                c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = playerId });
            }
        }

        /// <summary>"Until your next turn, each player may attack only the nearest opponent in the last chosen direction."</summary>
        public static IEnumerable<ChoiceRequest> AttackOneWay(EffectContext c, string text)
        {
            foreach (var request in ChooseDirection(c)) yield return request;
            var direction = c.ChosenType;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text)
            {
                Rule = new RuleChange(RuleType.AttackBan) { Player = Side.Any, Forbids = (state, attacker, _, defenderId) => defenderId != Directions.FindNearest(state, attacker.ControllerId, direction) }
            }, Duration.UntilYourNextTurn);
        }

        /// <summary>"Each player rolls a d20. If one or more opponents had the highest result, this can't attack those players this combat."</summary>
        public static void RollToAttack(EffectContext c, int sides, string text)
        {
            var results = new Dictionary<int, int>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                RollDice.Roll(c, 1, sides, player);
                results[player.PlayerId] = c.DieResult;
            }
            var barred = results.Where(r => r.Key != c.ControllerId && r.Value == results.Values.Max()).Select(r => r.Key).ToList();
            var (cardId, moves) = (c.Source.InstanceId, c.Source.ZoneChangeCount);
            if (barred.Count == 0) return;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text)
            {
                Rule = new RuleChange(RuleType.AttackBan) { Player = Side.Any, Forbids = (_, attacker, __, defenderId) => attacker.InstanceId == cardId && attacker.ZoneChangeCount == moves && barred.Contains(defenderId) }
            }, Duration.EndOfTurn);
        }

        /// <summary>"The next time they would draw a card this turn, instead they exile the top card of their library. They may play it this turn."</summary>
        public static void ExileInsteadOfDraw(EffectContext c, PlayerSet who, string text)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var instead = new Sequence(new ExileTop(PlayerSet.You, 1), new AllowPlaying(CardSet.Selected, Duration.EndOfTurn));
                c.Game.AddRule(c.Source, player.PlayerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.DrawsOtherwise) { Player = Side.You, Instead = instead, IsOnlyNext = true } }, Duration.EndOfTurn);
            }
        }

        /// <summary>"Remove all attacking creatures from combat and untap them."</summary>
        public static void StopAttack(EffectContext c)
        {
            foreach (var card in c.State.Battlefield.Where(o => c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true).ToList())
            {
                c.Game.RemoveFromCombat(card.InstanceId);
                c.Game.SetTapped(card.InstanceId, false);
            }
        }

        /// <summary>For Illusionist's Gambit: the attackers have to attack again, but not the player who says so.</summary>
        public static void StartOver(EffectContext c, string text)
        {
            var attackers = c.State.Battlefield.Where(o => c.State.Combat?.Attackers.Any(a => a.CardId == o.InstanceId) == true).ToList();
            StopAttack(c);
            c.Game.AddExtraPhases(TurnStep.BeginningOfCombat);
            if (attackers.Count == 0) return;
            var (you, number) = (c.ControllerId, c.State.CombatsThisTurn + 1);
            var moves = attackers.ToDictionary(o => o.InstanceId, o => o.ZoneChangeCount);
            c.Game.AddRule(c.Source, you, new StaticAbility(text)
            {
                Rule = new RuleChange(RuleType.AttackBan)
                {
                    Player = Side.Any, Forbids = (state, attacker, _, defenderId) => defenderId == you && state.CombatsThisTurn == number && moves.TryGetValue(attacker.InstanceId, out var n) && n == attacker.ZoneChangeCount
                }
            }, Duration.EndOfTurn);
            c.Game.AddContinuousEffect(new ContinuousEffect(attackers, new Modification { Keywords = new[] { Keyword.MustAttack } }, Duration.EndOfTurn, you) { IsOver = () => c.State.CombatsThisTurn > number });
        }

        /// <summary>"It gains rebound" for a spell, which no continuous effect can change.</summary>
        public static void GiveSpell(EffectContext c, string keyword)
        {
            if (!(c.Trigger?.Item is StackItem item) || !c.State.TryGetCard(item.SourceCardId, out var card) || card.Zone != ZoneType.Stack) return;
            var given = new CardBehavior();
            if (card.Given != null) given.Include(card.Given);
            given.Keywords.Add(keyword);
            card.Given = item.Given = given;
            c.State.Touch();
        }

        /// <summary>For Rona: a random card from a hand is exiled, and you may put it onto the battlefield or cast it.</summary>
        public static IEnumerable<ChoiceRequest> UseRandomCard(EffectContext c, PlayerSet who)
        {
            var hand = who.Find(c).FirstOrDefault()?.Hand.ToList();
            if (hand == null || hand.Count == 0) yield break;
            var card = hand[c.State.Random.Next(hand.Count)];
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            c.Game.Write($"{card.Name} is exiled.");
            if (card.Zone != ZoneType.Exile) yield break;
            if (card.Face.IsLand)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: put {card.Name} onto the battlefield under your control?", card.InstanceId, "Put it onto the battlefield", "Don't");
                yield return ask;
                if (ask.IsYes) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                yield break;
            }
            foreach (var request in new CastNow(new CardSet("that card", _ => new[] { card })).Run(c)) yield return request;
        }

        /// <summary>"Starting with you, each player chooses up to one permanent from among permanents your opponents control. Exile those permanents."</summary>
        public static IEnumerable<ChoiceRequest> EachChoosesToExile(EffectContext c, CardFilter filter)
        {
            var chosen = new List<int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => !chosen.Contains(o.InstanceId)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: choose a permanent that is exiled.", options, "Exile {0}", "Choose nothing");
                yield return ask;
                if (ask.CardId is int id) chosen.Add(id);
            }
            c.Game.MoveCards(chosen, ZoneType.Exile);
        }

        /// <summary>"You may cast up to two instant and/or sorcery spells with total mana value 6 or less from your graveyard and/or hand."</summary>
        public static IEnumerable<ChoiceRequest> CastWithTotal(EffectContext c, int count, int total)
        {
            for (var i = 0; i < count; i++)
            {
                var before = c.State.History.Count;
                var most = total;
                var fitting = new CardFilter("instant or sorcery spell", "Instant", "Sorcery") { Where = (card, _) => card.ManaValue <= most };
                var cast = new CastNow(new CardSet("your cards", x => x.Controller.Hand.Concat(x.Controller.Graveyard).Where(o => o.PlayableFaces.Any(f => o.GetFace(f).HasType("Instant") || o.GetFace(f).HasType("Sorcery")))), fitting) { ExilesAfterwards = true };
                foreach (var request in cast.Run(c)) yield return request;
                var done = c.State.History.Skip(before).LastOrDefault(e => e.Type == TriggerType.CastSpell && e.PlayerId == c.ControllerId);
                if (done == null) yield break;
                total -= done.Snapshot?.ManaValue ?? done.Card.ManaValue;
            }
        }

        /// <summary>"Target player adds two mana of any one color. The next spell they cast this turn has cascade."</summary>
        public static IEnumerable<ChoiceRequest> GiveManaAndCascade(EffectContext c, PlayerSet who, int count)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var ask = ChooseCreatureType.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, new[] { "White", "Blue", "Black", "Red", "Green" });
                yield return ask;
                c.Game.AddMana(player.PlayerId, Enumerable.Repeat((ManaType)ask.Value, count).ToArray());
                var cascade = new DigForSpell(new Amount("less than that spell", x => (x.Trigger?.Card?.ManaValue ?? 0) - 1), false);
                c.Game.AddDelayedTrigger(new DelayedTrigger
                {
                    Ability = new TriggeredAbility("Cascade", new TriggerCondition(TriggerType.CastSpell) { Player = Side.You }, new Mode("Cascade", cascade)),
                    Source = c.Source, SourceSnapshot = new CardSnapshot(c.Source), ControllerId = player.PlayerId, Memory = new EffectMemory(c), IsOnlyThisTurn = true
                });
            }
        }

        /// <summary>"Exile up to one target black card from your graveyard and copy it. You may cast the copy. If you do, you lose 2 life."</summary>
        public static IEnumerable<ChoiceRequest> CastExiledCopy(EffectContext c, Effect exile, CardSet cards, Effect then)
        {
            var card = cards.Recall(c).FirstOrDefault();
            foreach (var request in exile.Run(c)) yield return request;
            if (card == null || card.Zone != ZoneType.Exile) yield break;
            var copy = c.Game.CopyInExile(card.InstanceId, c.ControllerId);
            c.LastAmount = 0;
            foreach (var request in new CastNow(new CardSet(copy.Name, _ => new[] { copy })) { IsFree = false }.Run(c)) yield return request;
            if (copy.Zone == ZoneType.Exile) c.State.StrayTokens.Add(copy);
            if (c.LastAmount == 0) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Choose a nonlegendary creature that saddled it this turn and create a tapped and attacking token that's a copy of it", several times.</summary>
        public static IEnumerable<ChoiceRequest> CopyRiders(EffectContext c, CardFilter filter, int times)
        {
            for (var i = 0; i < times; i++)
            {
                var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose a creature to copy.", options, "Copy {0}", null);
                yield return ask;
                var original = c.State.GetCard(ask.CardId.Value);
                var copy = new Sequence(new CreateTokenCopy(new CardSet(original.Name, _ => new[] { original }), 1) { IsTapped = true }, new JoinAttack(CardSet.Selected),
                    new SetUpTrigger("Sacrifice that token.", new TriggerCondition(TriggerType.EndStep), new Sacrifice(CardSet.Selected)));
                foreach (var request in copy.Run(c)) yield return request;
            }
        }

        /// <summary>"Choose a number between 1 and 5. Flip that many coins.", with something for each of them and for five that were won.</summary>
        public static IEnumerable<ChoiceRequest> FlipForFortune(EffectContext c, IReadOnlyList<StaticAbility> freeSpells)
        {
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: choose how many coins to flip.", Enumerable.Range(1, 5).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            var won = 0;
            var flips = new FlipCoins(ask.Value, new Act(_ => won++), null);
            foreach (var request in flips.Run(c)) yield return request;
            for (var i = 0; i < won; i++) foreach (var request in new DrawCards(PlayerSet.You, 1).Run(c)) yield return request;
            for (var i = won; i < ask.Value; i++) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(c.ControllerId), 2);
            if (won < 5) yield break;
            foreach (var request in new ChangeRules(freeSpells, Duration.EndOfTurn).Run(c)) yield return request;
        }

        /// <summary>The friends or the foes, once <see cref="ChooseFriends"/> has asked.</summary>
        public static PlayerSet SideOf(string text, bool isFriend) => new PlayerSet(text, c => c.State.TurnOrderFrom(c.ControllerId).Where(o => c.AmountByPlayer.TryGetValue(o.PlayerId, out var side) && (side == 1) == isFriend).ToList());

        /// <summary>"For each player, choose friend or foe."</summary>
        public static IEnumerable<ChoiceRequest> ChooseFriends(EffectContext c)
        {
            c.AmountByPlayer.Clear();
            var sides = new Dictionary<int, int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var name = player.PlayerId == c.ControllerId ? "you" : player.Name;
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: friend or foe for {name}?", c.Source.InstanceId, "Friend", "Foe");
                yield return ask;
                sides[player.PlayerId] = ask.IsYes ? 1 : 0;
            }
            foreach (var (id, side) in sides.Select(o => (o.Key, o.Value))) c.AmountByPlayer[id] = side;
        }

        /// <summary>"Copy any number of target instant and/or sorcery spells. You may choose new targets for the copies."</summary>
        public static IEnumerable<ChoiceRequest> CopySpells(EffectContext c, int first)
        {
            var spells = Enumerable.Range(first, Math.Max(0, c.Targets.Count - first)).Select(i => StackTargets.Find(c, i)).Where(o => o != null).ToList();
            foreach (var spell in spells)
            {
                foreach (var request in new CopyOnStack(_ => spell) { MayChooseTargets = true }.Run(c)) yield return request;
            }
        }

        /// <summary>Arvinox, the Mind Flail</summary>
        public static void ExileBottomCards(EffectContext c)
        {
            var cards = PlayerSet.Opponents.Find(c).Where(o => o.Library.Count > 0).Select(o => o.Library[o.Library.Count - 1].InstanceId).ToList();
            c.Selected.Clear();
            if (cards.Count == 0) return;
            c.Game.ExileFaceDown(cards, c.ControllerId);
            c.Game.LinkExiledCards(c.Item, cards, false);
            c.Selected.AddRange(cards);
        }

        /// <summary>Winnowing: all are chosen first, and then all creatures are sacrificed together.</summary>
        public static IEnumerable<ChoiceRequest> Winnow(EffectContext c)
        {
            var kept = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"Which creature does {player.Name} keep, together with all that share a creature type with it?", creatures, "{0}", null);
                yield return ask;
                if (ask.CardId is int id) kept.Add(c.State.GetCard(id));
            }
            var lost = kept.SelectMany(k => c.State.GetPlayer(k.ControllerId).Battlefield.Where(o => o != k && o.IsCreature && !Subtypes.ShareCreatureType(o.Effective, k.Effective))).ToList();
            c.Game.Sacrifice(lost.Select(o => o.InstanceId).ToList());
        }

        // ---------------------------------------------------------------- Who was attacked or hurt

        private static IEnumerable<TriggerEvent> FindSameMoment(EffectContext c, CardSet cards)
        {
            if (c.Trigger == null) return Enumerable.Empty<TriggerEvent>();
            var ids = cards.Recall(c).Select(o => o.InstanceId).ToList();
            return c.State.History.Where(e => e.Type == c.Trigger.Type && e.Card != null && Equals(e.Moment, c.Trigger.Moment) && ids.Contains(e.Card.InstanceId));
        }

        public static List<int> FindAttackedPlayers(EffectContext c, CardSet attackers) => FindSameMoment(c, attackers).Where(e => e.DoneTo != null).Select(e => e.DoneTo.Value).Distinct().ToList();

        public static List<int> FindHurtPlayers(EffectContext c, CardSet sources) => FindSameMoment(c, sources).Where(e => e.PlayerId != null && !e.IsAllDamage).Select(e => e.PlayerId.Value).Distinct().ToList();

        // ---------------------------------------------------------------- Chance

        public static IEnumerable<ChoiceRequest> PutExiledAtRandom(EffectContext c, bool isTapped)
        {
            var cards = OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile).ToList();
            c.Selected.Clear();
            if (cards.Count == 0) yield break;
            var card = cards[c.State.Random.Next(cards.Count)];
            c.Game.Write($"{card.Name} is chosen at random.");
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, isTapped)) yield return request;
            c.Selected.Add(card.InstanceId);
        }

        public static IEnumerable<ChoiceRequest> CastOneAtRandom(EffectContext c, CardSet cards)
        {
            var options = cards.Find(c).Where(o => o.Zone == ZoneType.Exile).ToList();
            if (options.Count == 0) yield break;
            var card = options[c.State.Random.Next(options.Count)];
            c.Game.Write($"{card.Name} is chosen at random.");
            foreach (var request in new CastNow(new CardSet(card.Name, _ => new[] { card })).Run(c)) yield return request;
        }

        public static void AddRandomKind(EffectContext c, IReadOnlyList<string> kinds)
        {
            if (!c.IsSourceStillThere) return;
            var options = kinds.Where(k => c.Source.GetCounters(k) == 0).ToList();
            if (options.Count > 0) c.Game.AddCounters(c.Source.InstanceId, options[c.State.Random.Next(options.Count)], 1);
        }

        // ---------------------------------------------------------------- Cards from elsewhere

        public static IEnumerable<ChoiceRequest> SearchToExile(EffectContext c, CardFilter filter, int count)
        {
            var found = new List<CardInstance>();
            foreach (var request in SingleCards.Search(c, c.Controller, c.Controller, filter.Text, o => filter.Matches(o, c), count, found, true)) yield return request;
            var ids = found.Select(o => o.InstanceId).ToList();
            c.Selected.Clear();
            if (ids.Count > 0)
            {
                c.Game.MoveCards(ids, ZoneType.Exile);
                c.Game.LinkExiledCards(c.Item, ids, false);
                c.Selected.AddRange(ids);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        public static IEnumerable<ChoiceRequest> ChooseFromYourGraveyard(EffectContext c, PlayerSet who, CardFilter filter)
        {
            c.Selected.Clear();
            var cards = c.Controller.Graveyard.Where(o => filter.Matches(o, c)).ToList();
            var chooser = who.Find(c).FirstOrDefault();
            if (chooser == null || cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(chooser.PlayerId, $"{c.Source.Name}: choose a card in the graveyard of {c.Controller.Name}.", cards, "Choose {0}");
            yield return ask;
            if (ask.CardId is int id) c.Selected.Add(id);
        }

        public static IEnumerable<ChoiceRequest> SurveilAndTake(EffectContext c, int count, CardFilter filter)
        {
            var before = c.Controller.Graveyard.ToList();
            foreach (var request in new Scry(count, isSurveil: true).Run(c)) yield return request;
            var cards = c.Controller.Graveyard.Except(before).Where(o => filter.Matches(o, c)).Select(o => o.InstanceId).Take(1).ToList();
            if (cards.Count > 0) c.Game.MoveCards(cards, ZoneType.Hand);
        }

        public static void GrindMinds(EffectContext c)
        {
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var (cards, lands) = (new List<int>(), 0);
                foreach (var card in player.Library)
                {
                    if (lands >= c.X) break;
                    cards.Add(card.InstanceId);
                    if (card.Face.IsLand) lands++;
                }
                if (cards.Count == 0) continue;
                c.Game.Write($"{player.Name} reveals {Wording.Count(cards.Count, "card")}, {lands} of them lands.");
                c.Game.MoveCards(cards, ZoneType.Graveyard);
            }
        }

        // ---------------------------------------------------------------- Spells that become something else

        /// <summary>Feather, the Redeemed, and River Song's Diary. Nothing happens to a spell that does not resolve.</summary>
        public static void ExileAsItResolves(EffectContext c, bool onlyOwn, bool returns)
        {
            if (!(c.Trigger?.Item is StackItem spell) || spell.Kind != StackItemKind.Spell || !c.State.Stack.Contains(spell)) return;
            spell.ExiledAsItResolves.Add((onlyOwn, card =>
            {
                if (!returns)
                {
                    c.Game.LinkExiledCards(c.Item, new[] { card.InstanceId }, false);
                    return;
                }
                var (id, count) = (card.InstanceId, card.ZoneChangeCount);
                foreach (var _ in new SetUpTrigger($"Return {card.Name} to your hand.", new TriggerCondition(TriggerType.EndStep), new Act(later =>
                {
                    if (later.State.TryGetCard(id, out var there) && there.Zone == ZoneType.Exile && there.ZoneChangeCount == count) later.Game.MoveCard(id, ZoneType.Hand);
                })).Run(c)) { }
            }));
        }

        /// <summary>Possibility Storm: the original spell is one of the cards that go to the bottom.</summary>
        public static IEnumerable<ChoiceRequest> BrewStorm(EffectContext c)
        {
            if (!(c.Trigger?.Item is StackItem spell) || !(c.Trigger.PlayerId is int id)) yield break;
            var (player, original) = (c.State.GetPlayer(id), c.State.GetCard(spell.SourceCardId));
            var types = OracleParser.CardTypes.Where(t => c.Trigger.Snapshot.Looks.HasType(t)).ToList();
            var exiled = new List<CardInstance>();
            if (c.State.Stack.Contains(spell))
            {
                c.Game.TakeFromStack(original.InstanceId, ZoneType.Exile);
                if (original.Zone == ZoneType.Exile) exiled.Add(original);
            }
            CardInstance found = null;
            while (found == null && player.Library.Count > 0)
            {
                var card = player.Library[0];
                c.Game.MoveCards(new[] { card.InstanceId }, ZoneType.Exile);
                if (card.Zone == ZoneType.Exile) exiled.Add(card);
                if (types.Any(card.Face.HasType)) found = card;
            }
            if (found != null)
            {
                c.Game.Write($"{found.Name} takes the place of {original.Name}.");
                foreach (var request in new CastNow(new CardSet(found.Name, _ => new[] { found })) { Who = new PlayerSet("that player", _ => new[] { player }) }.Run(c)) yield return request;
            }
            SingleCards.PutOnBottomAtRandom(c, exiled.Where(o => o.Zone == ZoneType.Exile));
        }

        public static IEnumerable<ChoiceRequest> UsePool(EffectContext c)
        {
            if (!(c.Trigger?.Item is StackItem spell) || !(c.Trigger.PlayerId is int id) || !c.State.Stack.Contains(spell)) yield break;
            var original = c.State.GetCard(spell.SourceCardId);
            c.Game.TakeFromStack(original.InstanceId, ZoneType.Exile);
            if (original.Zone != ZoneType.Exile) yield break;
            c.Game.LinkExiledCards(c.Item, new[] { original.InstanceId }, false);
            var others = new CardSet("the other exiled cards", o => OracleParser.FindExiledWith(o).Where(card => card.Zone == ZoneType.Exile && card != original).ToList());
            foreach (var request in new CastNow(others) { Who = new PlayerSet("that player", o => new[] { o.State.GetPlayer(id) }) }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> CounterAllAndCreate(EffectContext c, Effect create)
        {
            c.LastAmount = MiddleScripts.CounterAll(c, item => item.ControllerId != c.ControllerId);
            if (c.LastAmount > 0) foreach (var request in create.Run(c)) yield return request;
        }

        /// <summary>Finale of Promise</summary>
        public static IEnumerable<ChoiceRequest> FinishPromise(EffectContext c, int first, int least)
        {
            var (cards, x) = (new CardSet("the targets", o => CardSet.Target(first).Find(o).Concat(CardSet.Target(first + 1).Find(o)).Distinct()), c.X);
            var before = c.State.Stack.Select(i => i.Id).ToList();
            foreach (var request in new CastNow(cards) { ExilesAfterwards = true, IsAnyNumber = true }.Run(c)) yield return request;
            if (x < least) yield break;
            foreach (var spell in c.State.Stack.Where(i => i.Kind == StackItemKind.Spell && !before.Contains(i.Id) && !i.IsCopy).ToList())
            {
                foreach (var request in new CopyOnStack(_ => spell, 2) { MayChooseTargets = true }.Run(c)) yield return request;
            }
        }

        /// <summary>Esper Origins: a card with only one face stays in exile.</summary>
        public static IEnumerable<ChoiceRequest> ReturnAsPermanent(EffectContext c, string counter)
        {
            if (c.Item?.CastFrom != ZoneType.Graveyard || c.Item.IsCopy) yield break;
            var card = c.Source;
            c.Game.TakeFromStack(card.InstanceId, ZoneType.Exile);
            if (card.Zone != ZoneType.Exile || card.Definition.CardFaces.Length < 2) yield break;
            var put = new Script(_ => c.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false, 1));
            foreach (var request in EnterAs.Create(put, new AddCounters(CardSet.Selected, counter, 1)).Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Other things

        public static void ExchangeLife(EffectContext c, PlayerSet one, PlayerSet two)
        {
            if (!(one.Find(c).FirstOrDefault() is PlayerState a) || !(two.Find(c).FirstOrDefault() is PlayerState b)) return;
            var difference = b.Life - a.Life;
            c.Game.ChangeLife(a.PlayerId, difference);
            c.Game.ChangeLife(b.PlayerId, -difference);
        }

        /// <summary>Ochre Jelly</summary>
        public static void SplitLater(EffectContext c, CardSet it, int counters, string text)
        {
            var split = EnterAs.Create(new CreateTokenCopy(it, 1), new AddCounters(CardSet.Selected, CounterType.PlusOnePlusOne, counters));
            foreach (var _ in new SetUpTrigger(text, new TriggerCondition(TriggerType.EndStep), split).Run(c)) { }
        }

        /// <summary>Colfenor's Urn</summary>
        public static IEnumerable<ChoiceRequest> OpenUrn(EffectContext c, CardSet cards)
        {
            var exiled = cards.Find(c).Select(o => o.InstanceId).ToList();
            if (!c.IsSourceStillThere || c.Source.ControllerId != c.ControllerId) yield break;
            var before = c.Source.ZoneChangeCount;
            c.Game.Sacrifice(new[] { c.Source.InstanceId });
            if (c.Source.ZoneChangeCount == before) yield break;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(exiled, card => card.OwnerId, false)) yield return request;
        }

        /// <summary>Fatespinner</summary>
        public static IEnumerable<ChoiceRequest> SkipSomething(EffectContext c, string text)
        {
            if (!(c.Trigger?.PlayerId is int id) || c.State.GetPlayer(id).HasLost) yield break;
            var options = new[] { ("Draw step", new[] { TurnStep.Draw }), ("Main phases", new[] { TurnStep.PrecombatMain, TurnStep.PostcombatMain }), ("Combat phase", new[] { TurnStep.BeginningOfCombat }) };
            var ask = new ChoiceRequest(ChoiceType.Mode, id, $"{c.Source.Name}: what do you skip this turn?", options.Select((o, i) => new ChoiceOption(o.Item1, value: i)), c.Source.InstanceId);
            yield return ask;
            c.Game.Write($"{c.State.GetPlayer(id).Name} skips: {options[ask.Value].Item1}.");
            foreach (var step in options[ask.Value].Item2) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = new RuleChange(RuleType.SkipsStep) { Player = Side.Any, OnlyPlayerIds = new[] { id }, Step = step } }, Duration.EndOfTurn);
        }

        public static IEnumerable<ChoiceRequest> AddForSacrificed(EffectContext c, PlayerSet who, int each)
        {
            var count = CardSet.Sacrificed.Recall(c).Count();
            var ask = new ChoiceRequest(ChoiceType.Color, c.ControllerId, $"{c.Source.Name}: which color of mana?", new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.Select(m => new ChoiceOption(CardReasons.NameColor(m), value: (int)m)), c.Source.InstanceId);
            yield return ask;
            foreach (var player in who.Find(c)) c.Game.AddMana(player.PlayerId, Enumerable.Repeat((ManaType)ask.Value, count * each).ToArray(), false);
        }
    }

    /// <summary>For "choose left or right". The next player in turn order sits to the left.</summary>
    internal static class Directions
    {
        public static readonly string[] Both = { "Left", "Right" };

        public static int FindNearest(GameState state, int playerId, string direction)
        {
            var others = state.TurnOrderFrom(playerId).Select(p => p.PlayerId).Where(id => id != playerId).ToList();
            return others.Count == 0 ? playerId : direction == "Right" ? others[others.Count - 1] : others[0];
        }
    }
}

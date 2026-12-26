using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomLines.cs do.</summary>
    internal static class SeldomLine
    {
        private static void Select(EffectContext c, IEnumerable<int> ids)
        {
            var all = ids.ToList();
            c.Selected.Clear();
            c.Selected.AddRange(all);
        }

        private static IReadOnlyList<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();

        private static string Names(IEnumerable<CardInstance> cards) => string.Join(", ", cards.Select(o => o.Name).DefaultIfEmpty("nothing"));

        // ---------------------------------------------------------------- Permanents of others

        public static IEnumerable<ChoiceRequest> TapOwn(EffectContext c, PlayerSet who, CardFilter filter, Amount count)
        {
            foreach (var player in who.Find(c).ToList())
            {
                for (var left = count.Evaluate(c); left > 0; left--)
                {
                    var options = player.Battlefield.Where(o => !o.IsTapped && filter.Matches(o, c)).ToList();
                    if (options.Count == 0) break;
                    if (options.Count > left)
                    {
                        var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which permanent do you tap? {left} more to tap.", options, "Tap {0}");
                        yield return ask;
                        c.Game.SetTapped(ask.CardId.Value, true);
                    }
                    else c.Game.SetTapped(options[0].InstanceId, true);
                }
            }
        }

        public static IEnumerable<ChoiceRequest> ReturnOwn(EffectContext c, PlayerSet who, CardFilter filter)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var options = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {filter.Text} returns to its owner's hand?", options, "Return {0}");
                yield return ask;
                c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
            }
        }

        /// <summary>A permanent is chosen by its owner, whoever controls it.</summary>
        public static IEnumerable<ChoiceRequest> ShuffleOwn(EffectContext c, PlayerSet who, CardFilter filter)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var options = c.State.Battlefield.Where(o => o.OwnerId == player.PlayerId && !o.IsToken && filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {filter.Text} do you shuffle into your library?", options, "Shuffle {0}");
                yield return ask;
                foreach (var request in new ShuffleIntoLibrary(new CardSet("it", _ => new[] { c.State.GetCard(ask.CardId.Value) })).Run(c)) yield return request;
            }
        }

        public static IEnumerable<ChoiceRequest> TurnUpOrGrow(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var isUp = false;
                if (card.IsFaceDown)
                {
                    var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: turn it face up, or put a +1/+1 counter on it?", card.InstanceId, "Turn it face up", "Put a counter on it");
                    yield return ask;
                    isUp = ask.IsYes;
                }
                if (!isUp) c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 1);
                else foreach (var request in c.Game.TurnFaceUp(card.InstanceId)) yield return request;
            }
        }

        /// <summary>Puts permanents beneath the top cards of their owners' libraries.</summary>
        public static void Bury(EffectContext c, CardSet cards, int count)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                c.Game.MoveCard(card.InstanceId, ZoneType.Library);
                if (card.Zone != ZoneType.Library) continue;
                var library = c.State.GetPlayer(card.OwnerId).Library;
                var above = library.Where(o => o != card).Take(count).ToList();
                c.Game.ArrangeLibraryTop(card.OwnerId, Ids(above.Append(card)));
            }
        }

        /// <summary>"Attacks during its controller's next combat phase if able."</summary>
        public static void MakeAttackNext(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var (state, who) = (c.State, card.ControllerId);
                // A combat phase that has begun is not the next one.
                var began = state.ActivePlayerId == who && state.Step >= TurnStep.BeginningOfCombat ? state.TurnNumber : -1;
                var (turn, isOver) = (-1, false);
                c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Keywords = new[] { Keyword.MustAttack } }, Duration.Permanent, c.ControllerId)
                {
                    IsOver = () =>
                    {
                        if (state.ActivePlayerId == who && state.TurnNumber != began && state.Step >= TurnStep.DeclareAttackers && state.Step <= TurnStep.EndOfCombat) turn = state.TurnNumber;
                        return isOver |= turn >= 0 && (state.TurnNumber != turn || state.Step > TurnStep.EndOfCombat);
                    }
                });
            }
        }

        // ---------------------------------------------------------------- Face down as something known

        public static void MakeStranger(EffectContext c, CardInstance card, IReadOnlyList<string> types)
        {
            // Only as long as it stays face down. Nothing lets its controller turn it up for its mana cost.
            card.IsManifested = false;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = types, ReplacesTypes = true }, Duration.Permanent, c.ControllerId) { IsOver = () => !card.IsFaceDown });
        }

        public static IEnumerable<ChoiceRequest> EnterAsStrangers(EffectContext c, IReadOnlyList<CardInstance> cards, IReadOnlyList<string> types, bool isTapped)
        {
            foreach (var card in cards)
            {
                foreach (var request in c.Game.PutFaceDown(card.InstanceId, c.ControllerId, false, isTapped)) yield return request;
                if (card.Zone == ZoneType.Battlefield && card.IsFaceDown) MakeStranger(c, card, types);
            }
        }

        // ---------------------------------------------------------------- From a library or graveyard

        /// <summary>Exactly enough cards are revealed, and what is put onto the battlefield is chosen from those that were looked for.</summary>
        public static IEnumerable<ChoiceRequest> RevealAndPut(EffectContext c, CardFilter filter, Amount count)
        {
            var (seen, found) = (new List<CardInstance>(), new List<CardInstance>());
            var wanted = count.Evaluate(c);
            foreach (var card in c.Controller.Library.TakeWhile(_ => found.Count < wanted))
            {
                seen.Add(card);
                if (filter.Matches(card, c)) found.Add(card);
            }
            if (seen.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {Names(seen)}.");
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, $"{c.Source.Name}: which cards do you put onto the battlefield?", "Put {0}", picked => found.Except(picked), chosen)) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, false)) yield return request;
            var rest = seen.Where(o => o.Zone == ZoneType.Library).ToList();
            c.State.Random.Shuffle(rest);
            c.Game.MoveCards(Ids(rest), ZoneType.Library, toLibraryBottom: true);
        }

        /// <summary>For Dack Fayden, Helping Hand.</summary>
        public static IEnumerable<ChoiceRequest> GiveOneToEach(EffectContext c)
        {
            var opponents = PlayerSet.Opponents.Find(c).ToList();
            var (seen, found) = (new List<CardInstance>(), new List<CardInstance>());
            foreach (var card in c.Controller.Library.TakeWhile(_ => found.Count < opponents.Count))
            {
                seen.Add(card);
                if (card.GetFace(0).HasType("Creature")) found.Add(card);
            }
            c.Game.Write($"{c.Controller.Name} reveals {Names(seen)}.");
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => c.ControllerId, false)) yield return request;
            c.Game.Shuffle(c.ControllerId);
            var there = found.Where(o => o.Zone == ZoneType.Battlefield).ToList();
            c.Game.AddContinuousEffect(new ContinuousEffect(there, new Modification { Goads = true }, Duration.Permanent, c.ControllerId));
            var gifts = new List<(CardInstance Card, int PlayerId)>();
            foreach (var card in there)
            {
                if (opponents.Count == 0) break;
                var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: who gains control of {card.Name}?", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), card.InstanceId);
                yield return ask;
                gifts.Add((card, ask.Value));
                opponents.RemoveAll(p => p.PlayerId == ask.Value);
            }
            foreach (var (card, playerId) in gifts) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = playerId });
        }

        public static IEnumerable<ChoiceRequest> Raise(EffectContext c, CardSet cards, ManaType color, string type, IReadOnlyList<string> keywords)
        {
            var those = cards.Find(c).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(those), _ => c.ControllerId, false)) yield return request;
            foreach (var card in those.Where(o => o.Zone == ZoneType.Battlefield))
            {
                c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification
                {
                    AddTypes = new[] { type }, Keywords = keywords, SetColors = card.Effective.Colors.Where(o => o != ManaType.C).Append(color).Distinct().ToArray()
                }, Duration.Permanent, c.ControllerId));
            }
        }

        /// <summary>For Immortal Obligation.</summary>
        public static IEnumerable<ChoiceRequest> Oblige(EffectContext c, CardSet cards, string counter)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false)) yield return request;
            if (card.Zone != ZoneType.Battlefield) yield break;
            c.Game.AddCounters(card.InstanceId, counter, 1);
            if (card.GetCounters(counter) == 0) yield break;
            var (you, changes) = (c.ControllerId, card.ZoneChangeCount);
            bool IsBound(CardInstance o) => o == card && o.ZoneChangeCount == changes && o.GetCounters(counter) > 0;
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Goads = true }, Duration.Permanent, you) { IsOver = () => !IsBound(card) });
            var text = $"For as long as it has a {counter} counter on it, it can't attack you or a permanent you control, and can't block creatures you control.";
            var one = new CardFilter("that creature") { Where = (o, _) => IsBound(o) };
            c.Game.AddRule(c.Source, you, new StaticAbility(text) { Rule = new RuleChange(RuleType.AttackBan) { Cards = one, Forbids = (_, o, __, defenderId) => defenderId == you } }, Duration.Permanent);
            c.Game.AddRule(c.Source, you, new StaticAbility(text)
            {
                Rule = new RuleChange(RuleType.BlockRestriction) { Cards = new CardFilter("creatures you control", "Creature") { Side = Side.You }, OtherCards = new CardFilter("other creatures") { Where = (o, _) => !IsBound(o) } }
            }, Duration.Permanent);
        }

        /// <summary>For Secret Salvage.</summary>
        public static IEnumerable<ChoiceRequest> Salvage(EffectContext c, CardSet cards)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            var name = card.Name;
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            var chosen = new List<CardInstance>();
            c.Game.ReportSearch(c.ControllerId);
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, $"{c.Source.Name}: which cards named {name} do you put into your hand?", "Take {0}", picked => c.Controller.Library.Where(o => o.Name == name).Except(picked), chosen)) yield return request;
            c.Game.Write($"{c.Controller.Name} reveals {Names(chosen)}.");
            c.Game.MoveCards(Ids(chosen), ZoneType.Hand);
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Kassandra, Eagle Bearer.</summary>
        public static IEnumerable<ChoiceRequest> FetchNamed(EffectContext c, string name)
        {
            c.Game.ReportSearch(c.ControllerId);
            var found = c.Controller.Graveyard.Concat(c.Controller.Hand).Concat(c.Controller.Library).Where(o => o.GetFace(0).Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which {name} do you put onto the battlefield?", found, "{0}", "None");
                yield return ask;
                if (ask.CardId is int id) foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Sphinx Ambassador. The other player does not see the card before they name one.</summary>
        public static IEnumerable<ChoiceRequest> Riddle(EffectContext c, PlayerSet who)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            c.Game.ReportSearch(c.ControllerId);
            CardInstance card = null;
            if (player.Library.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card of {player.Name}'s library do you choose?", player.Library.OrderBy(o => o.IsCreature ? 0 : 1).ThenBy(o => o.Name, StringComparer.Ordinal).ToList(), "{0}", "None");
                yield return ask;
                if (ask.CardId is int id) card = c.State.GetCard(id);
            }
            var guess = ChooseCardName.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, "creature");
            yield return guess;
            c.Game.Write($"{player.Name} names {guess.Answer.Label}.");
            if (card != null && card.GetFace(0).HasType("Creature") && card.Name != guess.Answer.Label)
            {
                var put = ChoiceRequest.YesOrNo(c.ControllerId, $"Put {card.Name} onto the battlefield under your control?", card.InstanceId);
                yield return put;
                if (put.IsYes) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
            }
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>Reveals cards until enough were found, and puts all of them into the graveyard. Returns how many were revealed.</summary>
        public static int MillUntil(EffectContext c, PlayerSet who, CardFilter filter, int count)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) return 0;
            var (seen, found) = (new List<CardInstance>(), 0);
            foreach (var card in player.Library.TakeWhile(_ => found < count))
            {
                seen.Add(card);
                if (filter.Matches(card, c)) found++;
            }
            if (seen.Count == 0) return 0;
            c.Game.Write($"{player.Name} reveals {Names(seen)}.");
            c.Game.MoveCards(Ids(seen), ZoneType.Graveyard);
            return seen.Count;
        }

        /// <summary>For Vaevictis Asmadi, the Dire.</summary>
        public static IEnumerable<ChoiceRequest> RevealForNew(EffectContext c, PlayerSet who)
        {
            var entering = new List<CardInstance>();
            foreach (var player in who.Find(c).ToList())
            {
                if (player.Library.Count == 0) continue;
                var card = player.Library[0];
                c.Game.Write($"{player.Name} reveals {card.Name}.");
                if (!card.GetFace(0).HasType("Instant") && !card.GetFace(0).HasType("Sorcery")) entering.Add(card);
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(entering), o => o.OwnerId, false)) yield return request;
        }

        /// <summary>For Rejoin the Fight.</summary>
        public static IEnumerable<ChoiceRequest> LetOpponentsRaise(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).Where(p => p.PlayerId != c.ControllerId).ToList())
            {
                var options = c.Controller.Graveyard.Where(o => o.IsCreature && !chosen.Contains(o)).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which creature card returns to the battlefield under {c.Controller.Name}'s control?", options, "{0}");
                yield return ask;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
                c.Game.Write($"{player.Name} chooses {chosen[chosen.Count - 1].Name}.");
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(chosen), _ => c.ControllerId, false)) yield return request;
        }

        /// <summary>For Memories Returning.</summary>
        public static IEnumerable<ChoiceRequest> Remember(EffectContext c)
        {
            var cards = c.Controller.Library.Take(5).ToList();
            if (cards.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {Names(cards)}.");
            var chooser = c.ControllerId;
            for (var turn = 0; turn < 5 && cards.Count > 0; turn++)
            {
                var isYours = turn % 2 == 0;
                if (turn == 1)
                {
                    foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                    chooser = c.ChosenPlayerId ?? c.ControllerId;
                }
                var card = cards[0];
                if (cards.Count > 1)
                {
                    var ask = ChoiceRequest.ForCards(isYours ? c.ControllerId : chooser, $"{c.Source.Name}: which card goes {(isYours ? "into your hand" : $"on the bottom of {c.Controller.Name}'s library")}?", cards, "{0}");
                    yield return ask;
                    card = c.State.GetCard(ask.CardId.Value);
                }
                cards.Remove(card);
                if (isYours) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
                else c.Game.MoveCard(card.InstanceId, ZoneType.Library, toLibraryBottom: true);
            }
        }

        /// <summary>For Parker Luck.</summary>
        public static void TradeLuck(EffectContext c, int firstTarget)
        {
            var players = new[] { firstTarget, firstTarget + 1 }.Select(i => i < c.Targets.Count && c.Targets[i].PlayerId is int id ? c.State.GetPlayer(id) : null).ToList();
            var cards = players.Select(p => p?.Library.FirstOrDefault()).ToList();
            for (var i = 0; i < 2; i++) if (cards[i] != null) c.Game.Write($"{players[i].Name} reveals {cards[i].Name}.");
            var values = cards.Select(o => o?.ManaValue ?? 0).ToList();
            for (var i = 0; i < 2; i++) if (players[i] != null && values[1 - i] > 0) c.Game.ChangeLife(players[i].PlayerId, -values[1 - i]);
            foreach (var card in cards.Where(o => o != null)) c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
        }

        // ---------------------------------------------------------------- Taking turns

        /// <summary>For Thieves' Auction.</summary>
        public static IEnumerable<ChoiceRequest> Auction(EffectContext c)
        {
            var all = c.State.Battlefield.Where(o => !o.IsToken).ToList();
            c.Game.MoveCards(Ids(all), ZoneType.Exile);
            var left = all.Where(o => o.Zone == ZoneType.Exile).ToList();
            while (left.Count > 0)
            {
                foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
                {
                    if (left.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which card do you put onto the battlefield?", left, "{0}");
                    yield return ask;
                    var card = c.State.GetCard(ask.CardId.Value);
                    left.Remove(card);
                    // An Aura that has nothing to enchant stays in exile (303.4g).
                    foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, player.PlayerId, true)) yield return request;
                }
            }
        }

        /// <summary>For Plague of Vermin.</summary>
        public static IEnumerable<ChoiceRequest> PayInTurns(EffectContext c, CardDefinition token)
        {
            var paid = new Dictionary<int, int>();
            var players = c.State.TurnOrderFrom(c.ControllerId).ToList();
            while (true)
            {
                var sum = 0;
                foreach (var player in players)
                {
                    if (player.Life <= 0) continue;
                    var ask = new ChoiceRequest(ChoiceType.X, player.PlayerId, $"{c.Source.Name}: how much life do you pay? You get {token.Name} tokens for it, {(paid.TryGetValue(player.PlayerId, out var before) ? before : 0)} so far.",
                        Enumerable.Range(0, player.Life + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
                    yield return ask;
                    if (ask.Value <= 0) continue;
                    c.Game.ChangeLife(player.PlayerId, -ask.Value);
                    c.Game.Write($"{player.Name} pays {ask.Value} life.");
                    paid[player.PlayerId] = (paid.TryGetValue(player.PlayerId, out var already) ? already : 0) + ask.Value;
                    sum += ask.Value;
                }
                if (sum == 0) break;
            }
            foreach (var player in players) if (paid.TryGetValue(player.PlayerId, out var count)) c.Game.CreateTokens(player.PlayerId, token, count, false);
        }

        // ---------------------------------------------------------------- Secrets and dice

        /// <summary>For Stalking Leonin. The log does not say who it is.</summary>
        public static IEnumerable<ChoiceRequest> ChooseSecretly(EffectContext c)
        {
            var opponents = PlayerSet.Opponents.Find(c).ToList();
            if (opponents.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Player, c.ControllerId, $"{c.Source.Name}: which opponent do you choose? Nobody else is told.", opponents.Select(p => new ChoiceOption(p.Name, value: p.PlayerId)), c.Source.InstanceId);
            yield return ask;
            if (c.IsSourceStillThere) (c.Source.NotedNumber, c.Source.NotedBy) = (ask.Value + 1, c.ControllerId);
            c.Game.Write($"{c.Controller.Name} secretly chooses an opponent for {c.Source.Name}.");
        }

        public static void ExileOfSecret(EffectContext c, CardSet cards)
        {
            var number = c.Remember(c.Source).NotedNumber;
            if (number == 0) return;
            var player = c.State.GetPlayer(number - 1);
            c.Game.Write($"{c.Controller.Name} reveals the chosen player: {player.Name}.");
            c.Game.MoveCards(Ids(cards.Find(c).Where(o => o.ControllerId == player.PlayerId)), ZoneType.Exile);
        }

        /// <summary>Two dice were rolled. The chosen one comes first from now on.</summary>
        public static IEnumerable<ChoiceRequest> ChooseResult(EffectContext c)
        {
            var results = c.DieResults;
            if (results.Count < 2 || results[0] == results[1]) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: which result do you choose first?", results.Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value == results[1]) c.DieResults = new[] { results[1], results[0] };
        }

        // ---------------------------------------------------------------- Spells

        /// <summary>For Extract Brain. The others may not see the cards.</summary>
        public static IEnumerable<ChoiceRequest> PickBrain(EffectContext c, PlayerSet who, Amount count)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var chosen = new List<CardInstance>();
            for (var left = Math.Min(count.Evaluate(c), player.Hand.Count); left > 0; left--)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: choose a card that {c.Controller.Name} may look at and cast. {left} to choose.", player.Hand.Except(chosen).ToList(), "{0}");
                yield return ask;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            foreach (var request in new CastNow(new CardSet("those cards", _ => chosen.Where(o => o.Zone == ZoneType.Hand))).Run(c)) yield return request;
        }

        /// <summary>For Wild Evocation.</summary>
        public static IEnumerable<ChoiceRequest> Evoke(EffectContext c, PlayerSet who)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player) || player.Hand.Count == 0) yield break;
            var card = player.Hand[c.State.Random.Next(player.Hand.Count)];
            c.Game.Write($"{player.Name} reveals {card.Name}.");
            foreach (var request in MakePlay(c, player, card)) yield return request;
        }

        /// <summary>For Omen Machine.</summary>
        public static IEnumerable<ChoiceRequest> PlayFromTop(EffectContext c, PlayerSet who)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player) || !(player.Library.FirstOrDefault() is CardInstance card)) yield break;
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            c.Game.LinkExiledCards(c.Item, new[] { card.InstanceId }, false);
            if (card.Zone == ZoneType.Exile) foreach (var request in MakePlay(c, player, card)) yield return request;
        }

        /// <summary>"If it's a land card, the player puts it onto the battlefield. Otherwise, the player casts it without paying its mana cost if able."</summary>
        private static IEnumerable<ChoiceRequest> MakePlay(EffectContext c, PlayerState player, CardInstance card)
        {
            if (card.GetFace(0).IsLand) return c.Game.PutOntoBattlefield(card.InstanceId, player.PlayerId, false);
            var permission = new PlayPermission { PlayerId = player.PlayerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, IsFree = true, IsAnyTime = true, IsForced = true, ForLands = false };
            return c.Game.Cast(player.PlayerId, card.InstanceId, permission, null, new Outcome());
        }

        /// <summary>For Mirrorwing Dragon: the copies belong to whoever cast the spell.</summary>
        public static IEnumerable<ChoiceRequest> CopyForTheirOthers(EffectContext c)
        {
            var spell = c.Trigger?.Item;
            var index = spell == null ? -1 : spell.Targets.ToList().FindIndex(t => !t.IsNone);
            if (index < 0 || index >= spell.TargetSpecs.Count) yield break;
            var context = new EffectContext(c.State, c.State.GetCard(spell.SourceCardId), spell.ControllerId, spell.SourceSnapshot) { AnnouncedX = spell.X };
            var others = c.State.GetPlayer(spell.ControllerId).Battlefield.Where(o => o.IsCreature && o != c.Source && Targeting.GetError(spell.TargetSpecs[index], GameTarget.Card(o.InstanceId), context) == null).ToList();
            foreach (var other in others)
            {
                foreach (var request in c.Game.CopyStackItem(spell, spell.ControllerId, false)) yield return request;
                c.Game.ChangeTarget(c.State.Stack[c.State.Stack.Count - 1], GameTarget.Card(other.InstanceId));
            }
        }

        public static IEnumerable<ChoiceRequest> PayUpkeep(EffectContext c, int price)
        {
            if (price > 0)
            {
                var outcome = new Outcome();
                var cost = new Cost { Mana = ManaCost.Parse($"{{{price}}}") };
                if (c.Game.CouldPay(c.ControllerId, cost, c.Source)) foreach (var request in c.Game.Pay(c.ControllerId, cost, $"Pay {{{price}}} for {c.Source.Name}? Otherwise it is sacrificed.", c.Source, outcome)) yield return request;
                if (outcome.IsSuccess) yield break;
            }
            else yield break;
            if (c.IsSourceStillThere) c.Game.Sacrifice(new[] { c.Source.InstanceId });
        }

        // ---------------------------------------------------------------- Counters, damage and control

        public static void RemoveAll(EffectContext c, GameTarget target)
        {
            var removed = 0;
            if (target.CardId is int id)
            {
                foreach (var one in c.State.GetCard(id).Counters.Where(o => o.Value > 0).ToList())
                {
                    removed += one.Value;
                    c.Game.AddCounters(id, one.Key, -one.Value);
                }
            }
            else if (target.PlayerId is int playerId)
            {
                var player = c.State.GetPlayer(playerId);
                removed += player.PoisonCounters;
                if (player.PoisonCounters > 0) c.Game.AddPoison(playerId, -player.PoisonCounters);
                foreach (var one in player.Counters.Where(o => o.Value > 0).ToList())
                {
                    removed += one.Value;
                    c.Game.AddPlayerCounters(playerId, one.Key, -one.Value);
                }
            }
            c.LastAmount = removed;
        }

        /// <summary>For Sensational Spider-Man.</summary>
        public static IEnumerable<ChoiceRequest> RemoveToDraw(EffectContext c, string type, int most)
        {
            var removed = 0;
            while (removed < most)
            {
                var options = c.State.Battlefield.Where(o => o.GetCounters(type) > 0).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: remove {Wording.AddArticle(type)} counter to draw a card? {most - removed} more at most.", options, "From {0}", "No more");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                c.Game.AddCounters(id, type, -1);
                removed++;
            }
            if (removed > 0) c.Game.DrawCards(c.ControllerId, removed);
        }

        /// <summary>For Arna Kennerüd: the copy enters attached to the same creature.</summary>
        public static IEnumerable<ChoiceRequest> CopyGear(EffectContext c, CardSet cards)
        {
            foreach (var host in cards.Find(c).ToList())
            {
                foreach (var gear in c.State.Battlefield.Where(o => !o.IsToken && o.AttachedToId == host.InstanceId).ToList())
                {
                    var made = new List<int>();
                    foreach (var request in c.Game.CreateTokenCopies(c.ControllerId, new[] { new CardSnapshot(gear) }, 1, false, null, made)) yield return request;
                    foreach (var id in made) if (c.State.GetCard(id).AttachedToId != host.InstanceId) c.Game.Attach(id, host.InstanceId);
                }
            }
        }

        /// <summary>For Call for Aid.</summary>
        public static void Borrow(EffectContext c, PlayerSet who)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) return;
            var (cards, you) = (player.Battlefield.Where(o => o.IsCreature).ToList(), c.ControllerId);
            c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { Keywords = new[] { Keyword.Haste, Keyword.CannotBeSacrificed } }, Duration.EndOfTurn, you) { NewControllerId = you });
            foreach (var card in cards) c.Game.SetTapped(card.InstanceId, false);
            c.Game.AddRule(c.Source, you, new StaticAbility($"You can't attack {player.Name} this turn.")
            {
                Rule = new RuleChange(RuleType.AttackBan) { Cards = new CardFilter("creatures", "Creature"), Forbids = (_, card, target, __) => card.ControllerId == you && target.PlayerId == player.PlayerId }
            }, Duration.EndOfTurn);
        }

        /// <summary>For Ria Ivor: all combat damage that the creature deals to players at once is prevented, and only once.</summary>
        public static void TurnDamageIntoTokens(EffectContext c, CardSet cards, CardDefinition token)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) return;
            var (state, you, combat, changes) = (c.State, c.ControllerId, c.State.CombatsThisTurn, card.ZoneChangeCount);
            var usedAt = (Turn: -1, Step: default(TurnStep));
            bool IsNow() => usedAt.Turn < 0 || (usedAt.Turn == state.TurnNumber && usedAt.Step == state.Step);
            c.Game.AddRule(c.Source, you, new StaticAbility($"The next time {card.Name} would deal combat damage to players this combat, prevent that damage.")
            {
                Rule = new RuleChange(RuleType.Damage)
                {
                    Player = Side.Any, OnlyCombat = true, OnlyToPlayers = true, Cards = new CardFilter(card.Name) { Where = (o, _) => o == card && o.ZoneChangeCount == changes && state.CombatsThisTurn == combat && IsNow() }, Prevents = true,
                    WhenPrevented = (game, _, __, ___, n) =>
                    {
                        usedAt = (state.TurnNumber, state.Step);
                        game.CreateTokens(you, token, n, false);
                    }
                }
            }, Duration.EndOfTurn);
        }
    }
}

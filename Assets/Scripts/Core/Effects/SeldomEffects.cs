using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the wordings in OracleParser.SeldomScenes.cs do.</summary>
    internal static class SeldomScripts
    {
        // ---------------------------------------------------------------- Payments

        /// <summary>Pays energy. Later effects find the amount as <see cref="EffectContext.ChosenNumber"/>.</summary>
        /// <param name="amount">What has to be paid, or null when the player chooses.</param>
        /// <param name="least">The least that the player may choose.</param>
        /// <param name="then">What follows.</param>
        /// <param name="isAlways">Whether that follows even if nothing was paid.</param>
        public static IEnumerable<ChoiceRequest> PayEnergy(EffectContext c, Amount amount, int least, Effect then, bool isAlways)
        {
            var have = c.Controller.GetCounters(CounterType.Energy);
            var hasPaid = false;
            c.ChosenNumber = 0;
            if (amount != null)
            {
                var n = amount.Evaluate(c);
                if (n <= have)
                {
                    var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: pay {n} of your {have} energy?", c.Source.InstanceId, $"Pay {n} energy", "Don't pay");
                    yield return ask;
                    hasPaid = ask.IsYes;
                    if (hasPaid) c.ChosenNumber = n;
                }
            }
            else if (have >= least)
            {
                var options = Enumerable.Range(least, have - least + 1).Select(n => new ChoiceOption(n == 0 ? "Pay nothing" : $"Pay {n} energy", value: n)).ToList();
                if (least > 0) options.Insert(0, new ChoiceOption("Pay nothing"));
                var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how much energy do you pay? You have {have}.", options, c.Source.InstanceId);
                yield return ask;
                c.ChosenNumber = ask.Value;
                hasPaid = ask.Value > 0;
            }
            if (c.ChosenNumber > 0)
            {
                c.Controller.ChangeCounters(CounterType.Energy, -c.ChosenNumber);
                c.Game.Write($"{c.Controller.Name} pays {c.ChosenNumber} energy.");
            }
            if (!hasPaid && !isAlways) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>
        /// Asks players in turn order whether they do something or let it happen, also when somebody else already does. Then all of them do it at
        /// the same time. If none of them does, something else happens.
        /// </summary>
        /// <param name="isAny">For "if a player does": what follows happens once, and not for each of them.</param>
        /// <param name="isOnce">Whether it can only be done once, so that nobody else is asked after that.</param>
        /// <param name="yes">What happens, or null if it is a cost.</param>
        public static IEnumerable<ChoiceRequest> LetThem(EffectContext c, PlayerSet who, bool isAny, bool isOnce, Question question, Effect yes, Cost cost, Effect then, Effect otherwise)
        {
            var before = c.DecidingPlayerId;
            var (doing, payments, players) = (new List<PlayerState>(), new List<Outcome>(), who.Find(c));
            foreach (var player in players)
            {
                c.DecidingPlayerId = player.PlayerId;
                if (cost != null)
                {
                    var payment = new Outcome { IsHeld = true };
                    foreach (var request in c.Game.Pay(player.PlayerId, cost.For(c), question.For(c, player), c.Source, payment)) yield return request;
                    if (!payment.IsSuccess) continue;
                    payments.Add(payment);
                }
                else
                {
                    // "Take 3 damage?" is easier to answer than "have it deal that much damage to you?".
                    var words = yes?.DescribeForDeciding(c) is string shorter ? shorter + "?" : question.For(c, player);
                    var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: {words}", c.Source.InstanceId);
                    yield return ask;
                    if (players.Count > 1) c.Game.Write($"{player.Name} says {(ask.IsYes ? "yes" : "no")} to {c.Source.Name}.");
                    if (!ask.IsYes) continue;
                }
                doing.Add(player);
                if (isOnce) break;
            }
            c.Game.PayTogether(payments);
            if (c.State.IsMoveOpen) yield return null;
            if (yes != null) foreach (var request in Effect.RunFor(doing, yes, c)) yield return request;
            if (then != null) foreach (var request in Effect.RunFor(isAny ? doing.Take(1).ToList() : doing, then, c)) yield return request;
            c.DecidingPlayerId = before;
            if (doing.Count > 0 || otherwise == null) yield break;
            foreach (var request in otherwise.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Choices of other players

        /// <summary>"Return a nonland card of an opponent's choice from your graveyard to your hand." You choose the opponent.</summary>
        public static IEnumerable<ChoiceRequest> LetOpponentReturn(EffectContext c, CardFilter filter)
        {
            c.Selected.Clear();
            foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
            var cards = c.Controller.Graveyard.Where(o => filter.Matches(o, c)).ToList();
            if (!(c.ChosenPlayerId is int chooser) || cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(chooser, $"{c.Source.Name}: which card returns to {c.Controller.Name}'s hand?", cards, "Return {0}").OrSomebodyElse();
            yield return ask;
            c.Selected.Add(ask.CardId.Value);
            c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
        }

        /// <summary>Each of the players exiles a card of their choice from their hand or graveyard. All of them are exiled together.</summary>
        public static IEnumerable<ChoiceRequest> ExileTheirChoice(EffectContext c, PlayerSet who, CardFilter filter, ZoneType zone, bool isUntilSourceLeaves, bool isFaceDown)
        {
            c.Selected.Clear();
            if (isUntilSourceLeaves && (!c.IsSourceStillThere || c.Source.Zone != ZoneType.Battlefield)) yield break;
            var chosen = new List<int>();
            foreach (var player in who.Find(c))
            {
                var cards = (zone == ZoneType.Hand ? player.Hand : player.Graveyard).Where(o => filter.Matches(o, c)).ToList();
                if (cards.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which card do you exile from your {(zone == ZoneType.Hand ? "hand" : "graveyard")}?", cards, "Exile {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            if (isFaceDown) c.Game.ExileFaceDown(chosen);
            else c.Game.MoveCards(chosen, ZoneType.Exile);
            if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, chosen, isUntilSourceLeaves);
            c.Selected.AddRange(chosen.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
        }

        /// <summary>A player chooses one of their own permanents, which is not targeted.</summary>
        public static IEnumerable<ChoiceRequest> ChooseOwn(EffectContext c, PlayerSet who, CardFilter filter)
        {
            c.Selected.Clear();
            foreach (var player in who.Find(c))
            {
                var cards = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                if (cards.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {filter.Text} do you choose?", cards, "{0}");
                yield return ask;
                c.Selected.Add(ask.CardId.Value);
            }
        }

        /// <summary>Exiles one card from any graveyard, which is chosen now and not a target.</summary>
        public static IEnumerable<ChoiceRequest> ExileFromAnyGraveyard(EffectContext c, CardFilter filter)
        {
            c.Selected.Clear();
            var cards = c.State.LivingPlayers.SelectMany(o => o.Graveyard).Where(o => filter.Matches(o, c)).ToList();
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you exile from a graveyard?", cards, "Exile {0}");
            yield return ask;
            c.Game.MoveCard(ask.CardId.Value, ZoneType.Exile);
            if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, new[] { ask.CardId.Value }, false);
            if (c.State.GetCard(ask.CardId.Value).Zone == ZoneType.Exile) c.Selected.Add(ask.CardId.Value);
        }

        /// <summary>"Each player chooses a creature type. Destroy all creatures that aren't of a type chosen this way."</summary>
        public static IEnumerable<ChoiceRequest> DestroyOtherTypes(EffectContext c, bool canRegenerate)
        {
            var chosen = new List<string>();
            foreach (var player in PlayerSet.Everyone.Find(c))
            {
                var ask = ChooseCreatureType.CreateRequest(c.State, player.PlayerId, c.Source, c.Source.Name, Subtypes.CreatureTypes);
                yield return ask;
                if (ask.WasLeftOpen) continue;
                chosen.Add(ask.Answer.Label);
                c.Game.Write($"{player.Name} chooses {ask.Answer.Label}.");
            }
            c.Game.Destroy(c.State.Battlefield.Where(o => o.IsCreature && !chosen.Any(o.Effective.HasType)).Select(o => o.InstanceId).ToList(), canRegenerate);
        }

        /// <summary>Pox: a third of the life, then of the hand, the creatures and the lands, each rounded up.</summary>
        public static IEnumerable<ChoiceRequest> LoseThirds(EffectContext c)
        {
            int Third(int n) => (Math.Max(0, n) + 2) / 3;
            var steps = new Effect[]
            {
                new ForEachOwnAmount(PlayerSet.Everyone, (o, _) => Third(o.Life), (o, n) => new LoseLife(o, n)),
                new ForEachOwnAmount(PlayerSet.Everyone, (o, _) => Third(o.Hand.Count), (o, n) => new DiscardCards(o, n)),
                new ForEachOwnAmount(PlayerSet.Everyone, (o, _) => Third(o.Battlefield.Count(card => card.IsCreature)), (o, n) => new Sacrifice(o, n, CardFilter.Creature)),
                new ForEachOwnAmount(PlayerSet.Everyone, (o, _) => Third(o.Battlefield.Count(card => card.Effective.HasType("Land"))), (o, n) => new Sacrifice(o, n, new CardFilter("land", "Land")))
            };
            foreach (var step in steps) foreach (var request in step.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Numbers, types and kinds of counters

        public static IEnumerable<ChoiceRequest> ChooseNumber(EffectContext c, int from, int to)
        {
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: choose a number.", Enumerable.Range(from, to - from + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            c.ChosenNumber = ask.Value;
            c.Game.Write($"{c.Controller.Name} chooses {ask.Value}.");
        }

        private static readonly string[] PermanentTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Land", "Planeswalker" };

        public static IEnumerable<ChoiceRequest> ReturnAllOfType(EffectContext c)
        {
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which kind of card returns to your hand?", PermanentTypes.Select((t, i) => new ChoiceOption($"{t} ({c.Controller.Graveyard.Count(o => o.Face.HasType(t))})", value: i)), c.Source.InstanceId);
            yield return ask;
            c.Game.MoveCards(c.Controller.Graveyard.Where(o => o.Face.HasType(PermanentTypes[ask.Value])).Select(o => o.InstanceId).ToList(), ZoneType.Hand);
        }

        /// <summary>Creatures of which no two have the same power. They are found as the selected cards.</summary>
        public static IEnumerable<ChoiceRequest> ChooseDifferentPowers(EffectContext c, CardFilter filter)
        {
            c.Selected.Clear();
            while (true)
            {
                var taken = c.Selected.Select(id => c.State.GetCard(id).Power).ToList();
                var left = filter.FindIn(ZoneType.Battlefield, c).Where(o => !taken.Contains(o.Power)).ToList();
                if (left.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose creatures with different powers.", left, "{0}", c.Selected.Count == 0 ? "None" : "Nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                c.Selected.Add(ask.CardId.Value);
            }
        }

        /// <summary>"Choose a counter on a permanent you control. Put a counter of that kind on target permanent you control."</summary>
        /// <param name="onlyNew">Whether nothing happens to a permanent that has such a counter.</param>
        public static IEnumerable<ChoiceRequest> CopyKindOfCounter(EffectContext c, CardFilter from, CardSet to, bool onlyNew)
        {
            var kinds = from.FindIn(ZoneType.Battlefield, c).SelectMany(o => o.Counters.Where(n => n.Value > 0).Select(n => (Card: o, Kind: n.Key))).ToList();
            if (kinds.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which kind of counter?", kinds.Select((k, i) => new ChoiceOption($"{k.Kind} counter on {k.Card.Name}", value: i)), c.Source.InstanceId);
            yield return ask;
            var (source, kind) = kinds[ask.Value];
            foreach (var card in to.Find(c).Where(o => o != source || to.Text.StartsWith("target", StringComparison.Ordinal)).Where(o => !onlyNew || o.GetCounters(kind) == 0).ToList()) c.Game.AddCounters(card.InstanceId, kind, 1);
        }

        /// <summary>"They may discard up to X cards. Then they draw a card for each card discarded this way."</summary>
        public static IEnumerable<ChoiceRequest> DiscardToDraw(EffectContext c, PlayerSet who, Amount most)
        {
            var choices = new List<(int PlayerId, List<int> Cards)>();
            foreach (var player in who.Find(c))
            {
                var (chosen, limit) = (new List<int>(), most.Evaluate(c));
                while (chosen.Count < limit && chosen.Count < player.Hand.Count)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: discard up to {limit} cards ({chosen.Count} so far)? You draw as many.", player.Hand.Where(o => !chosen.Contains(o.InstanceId)), "Discard {0}", chosen.Count == 0 ? "Discard nothing" : "Nothing more");
                    yield return ask;
                    if (ask.CardId == null) break;
                    chosen.Add(ask.CardId.Value);
                }
                if (chosen.Count > 0) choices.Add((player.PlayerId, chosen));
            }
            foreach (var (playerId, cards) in choices) foreach (var request in c.Game.DiscardByEffect(playerId, cards)) yield return request;
            foreach (var (playerId, cards) in choices) foreach (var request in Draws.Take(c, playerId, cards.Count)) yield return request;
        }

        // ---------------------------------------------------------------- Clash

        /// <summary>Both players reveal their top card and put it back on top or on the bottom. The greater mana value wins (701.23).</summary>
        public static IEnumerable<ChoiceRequest> Clash(EffectContext c, PlayerSet with)
        {
            c.HasWonClash = false;
            var other = with?.Find(c).FirstOrDefault();
            if (with == null)
            {
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                other = ChooseOpponent.Chosen.Find(c).FirstOrDefault();
            }
            if (other == null) yield break;
            // The active player decides first, and both cards are put back at the same time.
            var shown = new[] { c.Controller, other }.OrderByDescending(p => p.PlayerId == c.State.ActivePlayerId).Select(p => (Player: p, Card: p.Library.FirstOrDefault())).Where(s => s.Card != null).ToList();
            foreach (var (player, card) in shown) c.Game.Write($"{player.Name} reveals {card.Name} for the clash.");
            var toBottom = new List<int>();
            foreach (var (player, card) in shown)
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: where does {card.Name} go?", card.InstanceId, "Put it on the bottom", "Leave it on top");
                yield return ask;
                if (ask.IsYes) toBottom.Add(card.InstanceId);
            }
            int? ValueOf(PlayerState player) => shown.Where(s => s.Player == player).Select(s => (int?)s.Card.ManaValue).FirstOrDefault();
            var (mine, theirs) = (ValueOf(c.Controller), ValueOf(other));
            c.Game.MoveCards(toBottom, ZoneType.Library, toLibraryBottom: true);
            var winner = mine != null && mine > (theirs ?? -1) ? c.Controller : theirs != null && theirs > (mine ?? -1) ? other : null;
            c.HasWonClash = winner == c.Controller;
            c.Game.Write(winner == null ? "Nobody wins the clash." : $"{winner.Name} wins the clash.");
            if (winner != null) c.Game.Report(new TriggerEvent(TriggerType.WinsClash) { PlayerId = winner.PlayerId });
        }

        /// <summary>"..., then clash with an opponent. If you win, repeat this process."</summary>
        public static IEnumerable<ChoiceRequest> RepeatWhileWinning(EffectContext c, Effect effect)
        {
            // An end for libraries whose top cards never change.
            for (var i = 0; i < 100; i++)
            {
                foreach (var request in effect.Run(c)) yield return request;
                foreach (var request in Clash(c, null)) yield return request;
                if (!c.HasWonClash || c.Controller.HasLost || c.Controller.Library.Count == 0) yield break;
            }
        }

        /// <summary>A villainous choice, which a card may have a player face more than once.</summary>
        public static IEnumerable<ChoiceRequest> FaceChoice(EffectContext c, Effect choice)
        {
            var player = c.State.Players.FirstOrDefault(p => p.PlayerId == c.DecidingPlayerId);
            var times = 1 + (player == null ? 0 : c.State.FindRules(RuleType.FacesChoicesAgain, player).Count());
            for (; times > 0; times--)
            {
                foreach (var request in choice.Run(c)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Later

        /// <summary>Returns a card at the beginning of the next upkeep of a player, under that player's control.</summary>
        public static void ReturnInUpkeepOf(EffectContext c, CardSet cards, PlayerSet who, bool isTapped)
        {
            var found = cards.Find(c);
            // "Sacrifice this creature: return this creature": the cost has moved it already.
            if (found.Count == 0) found = c.Paid.Where(p => p.Card.CardId == c.Source.InstanceId && p.Card.ZoneChangeCount + 1 == c.Source.ZoneChangeCount).Select(_ => c.Source).Take(1).ToList();
            foreach (var player in who.Find(c))
            {
                var (id, waiting) = (player.PlayerId, found.Where(o => o.Zone == ZoneType.Graveyard || o.Zone == ZoneType.Exile).Select(o => (Card: o, o.ZoneChangeCount)).ToList());
                if (waiting.Count == 0) continue;
                var back = new Script(later => later.Game.PutOntoBattlefieldTogether(waiting.Where(w => w.Card.ZoneChangeCount == w.ZoneChangeCount).Select(w => w.Card.InstanceId).ToList(), _ => id, isTapped));
                var when = new TriggerCondition(TriggerType.BeginningOfUpkeep) { Fits = (e, _) => e.PlayerId == id };
                foreach (var _ in new SetUpTrigger($"At the beginning of {player.Name}'s next upkeep, return {waiting[0].Card.Name} to the battlefield.", when, back).Run(c)) { }
            }
        }

        // ---------------------------------------------------------------- Copies of cards

        /// <summary>Copies cards that are in exile, and lets the controller cast the copies.</summary>
        /// <param name="pay">What a copy costs instead, or null.</param>
        /// <param name="isForced">For "Cast the copies if able".</param>
        public static IEnumerable<ChoiceRequest> CastCopies(EffectContext c, CardSet cards, bool isFree, ManaCost pay, bool isForced = false)
        {
            var copies = cards.Find(c).Where(o => o.Zone == ZoneType.Exile).Select(o => c.Game.CopyCard(o.InstanceId, c.ControllerId)).ToList();
            foreach (var request in new CastNow(new CardSet("the copies", _ => copies)) { IsAnyNumber = true, IsFree = isFree, InsteadOfMana = pay, IsForced = isForced }.Run(c)) yield return request;
            foreach (var copy in copies.Where(o => o.Zone == ZoneType.Exile && !c.State.StrayTokens.Contains(o))) c.State.StrayTokens.Add(copy);
        }
    }
}

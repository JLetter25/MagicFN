using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.MoreMiddleSentences.cs do.</summary>
    internal static partial class MiddleScripts
    {
        /// <summary>One token for each of the players, which attacks that player.</summary>
        public static IEnumerable<ChoiceRequest> AttackEach(EffectContext c, PlayerSet who, Effect createTapped)
        {
            var all = new List<int>();
            foreach (var player in who.Find(c).ToList())
            {
                foreach (var request in createTapped.Run(c)) yield return request;
                foreach (var id in c.Selected.Where(id => !all.Contains(id)).ToList())
                {
                    all.Add(id);
                    if (c.State.Combat != null && c.State.ActivePlayerId == c.ControllerId) c.Game.PutIntoAttack(id, GameTarget.Player(player.PlayerId));
                }
            }
            c.Selected.Clear();
            c.Selected.AddRange(all);
        }

        /// <summary>For Reins of Power.</summary>
        public static void SwapCreatures(EffectContext c, PlayerSet who)
        {
            var other = who.Find(c).FirstOrDefault();
            c.Selected.Clear();
            if (other == null) return;
            var (yours, theirs) = (c.Controller.Battlefield.Where(o => o.IsCreature).ToList(), other.Battlefield.Where(o => o.IsCreature).ToList());
            if (yours.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(yours, new Modification(), Duration.EndOfTurn, c.ControllerId) { NewControllerId = other.PlayerId });
            if (theirs.Count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(theirs, new Modification(), Duration.EndOfTurn, c.ControllerId) { NewControllerId = c.ControllerId });
            c.Selected.AddRange(yours.Concat(theirs).Select(o => o.InstanceId));
        }

        /// <summary>For Slippery Bogbonder: counters are picked one kind of one creature at a time.</summary>
        public static IEnumerable<ChoiceRequest> GatherCounters(EffectContext c, CardSet to)
        {
            var target = to.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
            while (target != null)
            {
                var options = c.Controller.Battlefield.Where(o => o.IsCreature && o != target).SelectMany(o => o.Counters.Where(p => p.Value > 0 && c.Game.CanGetCounters(target.InstanceId, p.Key)).Select(p => (Card: o, Kind: p.Key, Count: p.Value))).ToList();
                if (options.Count == 0) yield break;
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: move a counter onto {target.Name}?",
                    options.Select((o, i) => new ChoiceOption($"{o.Kind} counter from {o.Card.Name} ({o.Count} there)", o.Card.InstanceId, value: i)).Append(new ChoiceOption("Nothing more", value: -1)), target.InstanceId);
                yield return ask;
                if (ask.Value < 0) yield break;
                c.Game.MoveCounters(options[ask.Value].Card.InstanceId, target.InstanceId, options[ask.Value].Kind);
            }
        }

        /// <summary>"Starting with you, each player may pay any amount of mana."</summary>
        public static IEnumerable<ChoiceRequest> JoinForces(EffectContext c, string total)
        {
            const int most = 30;
            var sum = 0;
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var possible = Enumerable.Range(1, most).TakeWhile(n => c.Game.CouldPay(player.PlayerId, Cost.OfMana($"{{{n}}}"), c.Source)).ToList();
                if (possible.Count == 0) continue;
                var ask = new ChoiceRequest(ChoiceType.X, player.PlayerId, $"{c.Source.Name}: how much mana do you add? So far it is {sum}.",
                    new[] { new ChoiceOption("Pay nothing", value: 0) }.Concat(possible.Select(n => new ChoiceOption($"Pay {n}", value: n))), c.Source.InstanceId);
                yield return ask;
                if (ask.Value == 0) continue;
                var payment = new Outcome();
                foreach (var request in c.Game.Pay(player.PlayerId, Cost.OfMana($"{{{ask.Value}}}"), $"Pay {ask.Value}?", c.Source, payment)) yield return request;
                if (payment.IsSuccess) sum += ask.Value;
            }
            c.RememberAs(total, new[] { sum });
        }

        /// <summary>For Kefka, Dancing Mad.</summary>
        public static IEnumerable<ChoiceRequest> DancingMad(EffectContext c)
        {
            var cards = new List<CardInstance>();
            foreach (var player in PlayerSet.Opponents.Find(c).Where(o => o.Graveyard.Count > 0).ToList()) cards.Add(player.Graveyard[c.State.Random.Next(player.Graveyard.Count)]);
            c.Game.MoveCards(cards.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            cards.RemoveAll(o => o.Zone != ZoneType.Exile);
            foreach (var request in new CastNow(new CardSet("those cards", _ => cards.Where(o => o.Zone == ZoneType.Exile).ToList())) { IsAnyNumber = true }.Run(c)) yield return request;
            foreach (var card in cards.Where(o => o.Zone == ZoneType.Stack)) c.Game.ChangeLife(card.OwnerId, -card.ManaValue);
        }

        /// <summary>For Crabomination.</summary>
        public static IEnumerable<ChoiceRequest> Crabomination(EffectContext c, PlayerSet who)
        {
            var player = who.Find(c).FirstOrDefault();
            if (player == null) yield break;
            var cards = new List<CardInstance>();
            foreach (var pile in new[] { player.Library.Take(1).ToList(), player.Graveyard.ToList(), player.Hand.ToList() }) if (pile.Count > 0) cards.Add(pile[pile.Count == 1 ? 0 : c.State.Random.Next(pile.Count)]);
            c.Game.MoveCards(cards.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            cards.RemoveAll(o => o.Zone != ZoneType.Exile);
            foreach (var request in new CastNow(new CardSet("those cards", _ => cards)).Run(c)) yield return request;
        }

        /// <summary>For Noble Heritage: who takes the counters leaves the owner of the ability alone until their next turn.</summary>
        public static IEnumerable<ChoiceRequest> NobleHeritage(EffectContext c, int count)
        {
            var takers = new List<PlayerState>();
            foreach (var request in OfferCounters(c, PlayerSet.Everyone, count, $"{c.Controller.Name} then has protection from you until their next turn.", takers)) yield return request;
            foreach (var player in takers.Where(p => p != c.Controller))
            {
                c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{c.Controller.Name} has protection from {player.Name}.")
                {
                    Rule = new RuleChange(RuleType.PlayerHasKeyword) { Player = Side.You, Keyword = Keyword.ProtectionFrom + Quality.OfPlayer(player.PlayerId) }
                }, Duration.UntilYourNextTurn);
            }
        }

        /// <summary>Each player may put +1/+1 counters on a creature they control. All of them choose before anybody gets counters (101.4).</summary>
        /// <param name="c">The context.</param>
        /// <param name="who">Who is asked.</param>
        /// <param name="count">How many counters.</param>
        /// <param name="price">What the counters mean for anybody but the controller of the effect.</param>
        /// <param name="takers">Gets the players who took them.</param>
        public static IEnumerable<ChoiceRequest> OfferCounters(EffectContext c, PlayerSet who, int count, string price, List<PlayerState> takers)
        {
            var chosen = new List<int>();
            foreach (var player in who.Find(c).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: put {count} +1/+1 counters on a creature?{(player == c.Controller ? "" : " " + price)}", creatures, "Put them on {0}", "No counters");
                yield return ask;
                c.Game.Write(ask.CardId is int id ? $"{player.Name} chooses {c.State.GetCard(id).Name} for the counters." : $"{player.Name} wants no counters.");
                if (ask.CardId == null) continue;
                chosen.Add(ask.CardId.Value);
                takers.Add(player);
            }
            for (var i = 0; i < chosen.Count; i++) c.Game.AddCounters(chosen[i], CounterType.PlusOnePlusOne, count, byPlayerId: takers[i].PlayerId);
        }

        /// <summary>One counter from each of as many permanents as the player wants. How many there were is "that many".</summary>
        public static IEnumerable<ChoiceRequest> RemoveFromEach(EffectContext c, CardFilter filter, string type)
        {
            var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => o.GetCounters(type) > 0).ToList();
            var count = 0;
            while (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: remove a {type} counter?", options, "Remove one from {0}", count == 0 ? "Remove none" : "No more");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                c.Game.AddCounters(id, type, -1);
                options.RemoveAll(o => o.InstanceId == id);
                count++;
            }
            c.LastAmount = count;
        }

        /// <summary>
        /// "Any player may ... If a player does, ...": everybody is asked in turn, and then all who want to do it at the same time (101.4). What
        /// follows happens only once, however many do it.
        /// </summary>
        /// <param name="cost">What it costs, or null for half of the player's life.</param>
        public static IEnumerable<ChoiceRequest> AskWhoPays(EffectContext c, PlayerSet who, Cost cost, string question, Effect then)
        {
            var (players, payments) = (who.Find(c).ToList(), new List<Outcome>());
            foreach (var player in players)
            {
                var payment = new Outcome { IsHeld = players.Count > 1 };
                foreach (var request in c.Game.Pay(player.PlayerId, cost?.For(c) ?? new Cost { Life = (player.Life + 1) / 2 }, question, c.Source, payment)) yield return request;
                if (payment.IsSuccess) payments.Add(payment);
            }
            c.Game.PayTogether(payments);
            if (c.State.IsMoveOpen) yield return null;
            if (payments.Count > 0) foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Combustion Man.</summary>
        public static IEnumerable<ChoiceRequest> DestroyUnlessHurt(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var damage = Math.Max(0, c.Remember(c.Source).Power);
                var ask = new ChoiceRequest(ChoiceType.Mode, card.ControllerId, $"{c.Source.Name}: take {damage} damage, or lose {card.Name}?",
                    new[] { new ChoiceOption($"Take {damage} damage", value: 1), new ChoiceOption($"{card.Name} is destroyed", value: 0) }, c.Source.InstanceId);
                yield return ask;
                if (ask.Value == 1) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(card.ControllerId), damage);
                else c.Game.Destroy(new[] { card.InstanceId });
                if (c.State.IsMoveOpen) yield return null;
            }
        }

        /// <summary>Selects the permanents whose coin came up tails.</summary>
        public static IEnumerable<ChoiceRequest> FlipForEach(EffectContext c, CardFilter filter)
        {
            var tails = new List<int>();
            foreach (var card in filter.FindIn(ZoneType.Battlefield, c).ToList())
            {
                foreach (var request in new FlipCoin(new Act(_ => { }), new Act(_ => tails.Add(card.InstanceId))).Run(c)) yield return request;
            }
            c.Selected.Clear();
            c.Selected.AddRange(tails);
        }
        /// <summary>"Put a creature card from your graveyard onto the battlefield with a finality counter on it."</summary>
        public static IEnumerable<ChoiceRequest> PutWithCounters(EffectContext c, Effect put, string type, int count)
        {
            var moves = c.State.Moves.Count;
            foreach (var request in put.Run(c)) yield return request;
            foreach (var card in c.State.Moves.Skip(moves).Where(o => o.To == ZoneType.Battlefield).Select(o => c.State.GetCard(o.Card.CardId)).Distinct().Where(o => o.Zone == ZoneType.Battlefield).ToList())
            {
                c.Game.AddCounters(card.InstanceId, type, count);
            }
        }

        /// <summary>For Inferno of the Star Mounts.</summary>
        public static IEnumerable<ChoiceRequest> ReachPower(EffectContext c, Effect pump, int power, Effect then)
        {
            var before = c.Source.Power;
            foreach (var request in pump.Run(c)) yield return request;
            if (c.Source.Zone != ZoneType.Battlefield || before == power || c.Source.Power != power) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Espers to Magicite.</summary>
        public static IEnumerable<ChoiceRequest> ExileGraveyards(EffectContext c, string name, Effect then)
        {
            var ids = PlayerSet.Opponents.Find(c).SelectMany(o => o.Graveyard).Select(o => o.InstanceId).ToList();
            c.Game.MoveCards(ids, ZoneType.Exile);
            c.RememberAs(name, ids.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile).ToList());
            return ids.Count == 0 ? Enumerable.Empty<ChoiceRequest>() : then.Run(c);
        }

        /// <summary>For Drana, the Last Bloodchief.</summary>
        public static IEnumerable<ChoiceRequest> ReturnByOther(EffectContext c, PlayerSet who, CardFilter filter, string type)
        {
            var player = who.Find(c).FirstOrDefault();
            var options = c.Controller.Graveyard.Where(o => filter.Matches(o, c)).ToList();
            if (player == null || options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which card does {c.Controller.Name} get back?", options, "Return {0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
            if (card.Zone != ZoneType.Battlefield) yield break;
            c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 1);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { AddTypes = new[] { type } }, Duration.Permanent, c.ControllerId));
        }

        /// <summary>The permanents that the spell of the event had as targets then, for "that permanent".</summary>
        public static CardSet TargetedThen { get; } = new CardSet("that permanent", c => TargetsThen(c).Where(o => o.Zone == ZoneType.Battlefield), TargetsThen);

        private static IEnumerable<CardInstance> TargetsThen(EffectContext c) => (c.Trigger?.Targets ?? Array.Empty<GameTarget>()).Where(t => t.CardId != null).Select(t => c.State.GetCard(t.CardId.Value)).Distinct();

        /// <summary>The permanents that the spell of the event has as targets now.</summary>
        public static IEnumerable<CardInstance> FindTargetsOf(EffectContext c) => (c.Trigger?.Item?.Targets ?? Array.Empty<GameTarget>()).Where(t => t.CardId != null).Select(t => c.State.GetCard(t.CardId.Value))
            .Where(o => o.Zone == ZoneType.Battlefield).Distinct();

        /// <summary>For Orvar.</summary>
        public static IEnumerable<ChoiceRequest> CopyOneTarget(EffectContext c)
        {
            var options = FindTargetsOf(c).Where(o => o != c.Source && o.ControllerId == c.ControllerId).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: create a copy of which permanent?", options, "Copy {0}");
            yield return ask;
            foreach (var request in c.Game.CreateTokenCopies(c.ControllerId, new[] { new CardSnapshot(c.State.GetCard(ask.CardId.Value)) }, 1, false, null, new List<int>())) yield return request;
        }

        /// <summary>"... to that player or a planeswalker that player controls": the controller of the ability chooses.</summary>
        public static IEnumerable<ChoiceRequest> HurtPlayerOrWalker(EffectContext c, PlayerSet who, Amount much)
        {
            var hits = new List<(GameTarget Target, int Amount)>();
            var damage = much.Evaluate(c);
            foreach (var player in who.Find(c).ToList())
            {
                var walkers = player.Battlefield.Where(o => o.Effective.HasType("Planeswalker")).ToList();
                var target = GameTarget.Player(player.PlayerId);
                if (walkers.Count > 0 && damage > 0)
                {
                    var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: who takes {damage} damage?", walkers, "{0}", player.Name);
                    yield return ask;
                    if (ask.CardId is int id) target = GameTarget.Card(id);
                }
                hits.Add((target, damage));
            }
            c.Game.DealDamage(c.Source.InstanceId, hits);
        }

        public static IEnumerable<ChoiceRequest> AttachOne(EffectContext c, CardFilter filter, CardSet to)
        {
            var host = to.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
            if (host == null) yield break;
            var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => o != host && o.AttachedToId != host.InstanceId && SceneScripts.CanBeAttached(o, host, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you attach to {host.Name}?", options, "Attach {0}");
            yield return ask;
            c.Game.Attach(ask.CardId.Value, host.InstanceId);
        }

        /// <summary>For Danitha: an Aura or Equipment card from the hand or the graveyard.</summary>
        public static IEnumerable<ChoiceRequest> PutAttachedToSource(EffectContext c, CardFilter filter)
        {
            // An Aura that cannot enchant it stays where it is. An Equipment enters in any case.
            var isThere = c.IsSourceStillThere && c.Source.Zone == ZoneType.Battlefield;
            var options = c.Controller.Hand.Concat(c.Controller.Graveyard)
                .Where(o => filter.Matches(o, c) && (!o.Face.HasType("Aura") || (isThere && SceneScripts.CanBeAttached(o, c.Source, c)))).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: put a card onto the battlefield attached to it?", options, "Put {0}", "Put nothing");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            foreach (var request in SceneScripts.PutAttached(c, new[] { c.State.GetCard(id) }, isThere ? CardSet.Source : new CardSet("nothing", x => Array.Empty<CardInstance>()))) yield return request;
        }

        /// <summary>For Yorion: which of them, chosen one after the other, and exiled together.</summary>
        public static IEnumerable<ChoiceRequest> ExileAnyNumber(EffectContext c, CardFilter filter)
        {
            var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => o.OwnerId == c.ControllerId && o.ControllerId == c.ControllerId).ToList();
            var chosen = new List<int>();
            while (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile a permanent?", options, "Exile {0}", chosen.Count == 0 ? "Exile nothing" : "No more");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                chosen.Add(id);
                options.RemoveAll(o => o.InstanceId == id);
            }
            c.Game.MoveCards(chosen, ZoneType.Exile);
            c.Selected.Clear();
            c.Selected.AddRange(chosen.Where(id => c.State.GetCard(id).Zone == ZoneType.Exile));
        }

        public static IEnumerable<ChoiceRequest> ExileFromEachGraveyard(EffectContext c, CardFilter filter)
        {
            var chosen = new List<int>();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var options = player.Graveyard.Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile which card of {player.Name}?", options, "Exile {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            c.Game.MoveCards(chosen, ZoneType.Exile);
            c.Game.LinkExiledCards(c.Item, chosen, false);
            c.Selected.Clear();
            c.Selected.AddRange(chosen);
        }

        private static readonly Regex PartnerLine = new Regex(@"^Partner(?: with .+)?(?: \(.+)?$", RegexOptions.Multiline);

        /// <summary>For Akroma, Vision of Ixidor: +1/+1 for each of the keywords.</summary>
        public static void PraiseKeywords(EffectContext c, IReadOnlyList<string> keywords)
        {
            foreach (var card in c.Controller.Battlefield.Where(o => o.IsCreature && o != c.Source).ToList())
            {
                // Protection and hexproof count in every form that they have. Partner matters nowhere else in a game, so it is only in the text.
                var count = keywords.Count(k => k == "partner" ? PartnerLine.IsMatch(card.Face.OracleText) : card.Effective.Keywords.Any(o => o.Equals(k, StringComparison.OrdinalIgnoreCase) || o.StartsWith(k + " ", StringComparison.OrdinalIgnoreCase)));
                if (count > 0) c.Game.AddContinuousEffect(new ContinuousEffect(new[] { card }, new Modification { Power = count, Toughness = count }, Duration.EndOfTurn, c.ControllerId));
            }
        }

        public static IEnumerable<ChoiceRequest> OwnerDiscovers(EffectContext c, string owner)
        {
            if (!(c.Recalled(owner).Cast<int?>().FirstOrDefault() is int id)) yield break;
            foreach (var request in new DigForSpell(c.Recalled(owner + "'s card").FirstOrDefault(), true) { Who = new PlayerSet(owner, x => new[] { x.State.GetPlayer(id) }) }.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> DiscardAnyNumber(EffectContext c, Effect then)
        {
            var (options, chosen) = (c.Controller.Hand.ToList(), new List<int>());
            while (options.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: discard a card?", options, "Discard {0}", chosen.Count == 0 ? "Discard nothing" : "No more");
                yield return ask;
                if (!(ask.CardId is int id)) break;
                chosen.Add(id);
                options.RemoveAll(o => o.InstanceId == id);
            }
            if (chosen.Count == 0) yield break;
            foreach (var request in c.Game.DiscardByEffect(c.ControllerId, chosen)) yield return request;
            c.LastAmount = chosen.Count;
            foreach (var request in then.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> RetargetAndCopy(EffectContext c, CardSet cards)
        {
            var card = cards.Find(c).FirstOrDefault();
            var item = card == null ? null : c.State.Stack.FirstOrDefault(o => o.Kind == StackItemKind.Spell && o.SourceCardId == card.InstanceId);
            if (item == null) yield break;
            foreach (var request in c.Game.ChooseNewTargets(item, c.ControllerId)) yield return request;
            foreach (var request in c.Game.CopyStackItem(item, c.ControllerId, true)) yield return request;
        }

        /// <summary>For Summon: Valefor. Each opponent picks one of those that are tied.</summary>
        public static IEnumerable<ChoiceRequest> PickGreatest(EffectContext c, Func<CardInstance, int> size, string verb)
        {
            var chosen = new List<int>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var most = creatures.Max(size);
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which of your largest creatures?", creatures.Where(o => size(o) == most).ToList(), "{0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            if (verb == "destroy") c.Game.Destroy(chosen);
            else c.Game.MoveCards(chosen, verb == "exile" ? ZoneType.Exile : ZoneType.Hand);
        }

        /// <summary>For Conspiracy Theorist: one of the nonland cards that were discarded together.</summary>
        public static IEnumerable<ChoiceRequest> ExileOneDiscarded(EffectContext c)
        {
            var options = c.State.History.Where(e => e.Type == TriggerType.Discards && Equals(e.Moment, c.Trigger?.Moment) && e.PlayerId == c.ControllerId && e.Card?.Zone == ZoneType.Graveyard && !e.Card.Face.IsLand)
                .Select(e => e.Card).Distinct().ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile a discarded card, to cast it this turn?", options, "Exile {0}", "Exile nothing");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCard(id, ZoneType.Exile);
            var card = c.State.GetCard(id);
            if (card.Zone == ZoneType.Exile) c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = id, ZoneChanges = card.ZoneChangeCount, ForLands = false });
        }

        /// <summary>For Call the Spirit Dragons. One permanent may get counters for several colors, but counts once.</summary>
        public static IEnumerable<ChoiceRequest> CallSpirits(EffectContext c, string type)
        {
            var given = new HashSet<int>();
            var names = new[] { (ManaType.W, "white"), (ManaType.U, "blue"), (ManaType.B, "black"), (ManaType.R, "red"), (ManaType.G, "green") };
            foreach (var (color, name) in names)
            {
                var options = c.Controller.Battlefield.Where(o => o.Effective.HasType(type) && o.Effective.Colors.Contains(color)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which {name} {type} gets a +1/+1 counter?", options, "{0}");
                yield return ask;
                given.Add(ask.CardId.Value);
                c.Game.AddCounters(ask.CardId.Value, CounterType.PlusOnePlusOne, 1);
            }
            if (given.Count >= 5) c.Game.WinGame(c.ControllerId, c.Source.Name);
        }

        /// <summary>For Snort.</summary>
        public static IEnumerable<ChoiceRequest> NewHands(EffectContext c, int count, int damage)
        {
            var willing = new List<PlayerState>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: discard your hand and draw {count} cards?", c.Source.InstanceId, "Discard and draw", "Keep my hand");
                yield return ask;
                if (ask.IsYes) willing.Add(player);
            }
            foreach (var player in willing) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, player.Hand.Select(o => o.InstanceId).ToList())) yield return request;
            foreach (var player in willing) foreach (var request in Draws.Take(c, player.PlayerId, count)) yield return request;
            var hurt = willing.Where(o => o.PlayerId != c.ControllerId).Select(o => GameTarget.Player(o.PlayerId)).ToList();
            if (hurt.Count > 0) c.Game.DealDamage(c.Source.InstanceId, hurt, damage);
        }

        /// <summary>For Bonus Round: the copy belongs to whoever cast the spell.</summary>
        public static IEnumerable<ChoiceRequest> CasterCopies(EffectContext c) =>
            c.Trigger?.Item is StackItem spell && c.Trigger.PlayerId is int id ? c.Game.CopyStackItem(spell, id, true) : Enumerable.Empty<ChoiceRequest>();

        /// <summary>For Everything Comes to Dust.</summary>
        public static void TurnToDust(EffectContext c)
        {
            var helpers = (c.Item?.Convokers ?? Array.Empty<(CardInstance Card, int ZoneChangeCount)>()).Select(o => o.Card.ZoneChangeCount == o.ZoneChangeCount ? o.Card.Effective : o.Card.LastKnown?.Looks ?? o.Card.Effective).ToList();
            c.Game.MoveCards(c.State.Battlefield.Where(o => o.Effective.HasType("Artifact") || o.Effective.HasType("Enchantment") ||
                (o.IsCreature && !helpers.Any(h => LibraryPiles.Share(o.Effective, h, "creature type")))).Select(o => o.InstanceId).ToList(), ZoneType.Exile);
        }

        /// <summary>For Ulalek.</summary>
        public static IEnumerable<ChoiceRequest> CopyAllOfYours(EffectContext c)
        {
            foreach (var kind in new[] { StackItemKind.Spell, StackItemKind.Ability })
            {
                foreach (var item in c.State.Stack.Where(o => o.Kind == kind && o.ControllerId == c.ControllerId && o != c.Item).ToList())
                {
                    foreach (var request in c.Game.CopyStackItem(item, c.ControllerId, true)) yield return request;
                }
            }
        }

        /// <summary>For Bringer of the Last Gift.</summary>
        public static IEnumerable<ChoiceRequest> LastGift(EffectContext c)
        {
            var back = c.State.LivingPlayers.SelectMany(o => o.Graveyard).Where(o => o.Face.IsCreature).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            c.Game.Sacrifice(c.State.Battlefield.Where(o => o.IsCreature && o != c.Source).Select(o => o.InstanceId).ToList());
            if (c.State.IsMoveOpen) yield return null;
            var ids = back.Where(o => o.Card.Zone == ZoneType.Graveyard && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card.InstanceId).ToList();
            foreach (var request in c.Game.PutOntoBattlefieldTogether(ids, o => o.OwnerId, false)) yield return request;
        }

        /// <summary>For Chain Lightning.</summary>
        public static IEnumerable<ChoiceRequest> Chain(EffectContext c, int damage, Cost cost)
        {
            if (c.Targets.Count == 0 || c.Targets[0].IsNone) yield break;
            var target = c.Targets[0];
            var who = target.PlayerId ?? c.Remember(c.State.GetCard(target.CardId.Value)).ControllerId;
            c.Game.DealDamage(c.Source.InstanceId, target, damage);
            if (c.State.IsMoveOpen) yield return null;
            if (c.State.GetPlayer(who).HasLost) yield break;
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(who, cost, $"pay {cost.Mana} to copy it?", c.Source, payment)) yield return request;
            if (!payment.IsSuccess) yield break;
            foreach (var request in c.Game.CopyStackItem(c.Item, who, true)) yield return request;
        }

        /// <summary>For Karn, Scion of Urza.</summary>
        public static IEnumerable<ChoiceRequest> OpponentPicks(EffectContext c, string counter)
        {
            var cards = c.Controller.Library.Take(2).ToList();
            if (cards.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(" and ", cards.Select(o => o.Name))}.");
            var opponents = PlayerSet.Opponents.Find(c).ToList();
            var who = opponents.FirstOrDefault();
            if (opponents.Count > 1)
            {
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                who = ChooseOpponent.Chosen.Find(c).FirstOrDefault() ?? who;
            }
            var toHand = cards[0];
            if (who != null && cards.Count > 1)
            {
                var ask = ChoiceRequest.ForCards(who.PlayerId, $"{c.Source.Name}: which card goes into {c.Controller.Name}'s hand?", cards, "{0}").OrSomebodyElse();
                yield return ask;
                toHand = c.State.GetCard(ask.CardId.Value);
            }
            c.Game.MoveCard(toHand.InstanceId, ZoneType.Hand);
            foreach (var card in cards.Where(o => o != toHand))
            {
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (card.Zone == ZoneType.Exile) c.Game.AddCounters(card.InstanceId, counter, 1);
            }
        }

        public static IEnumerable<ChoiceRequest> TakeMarked(EffectContext c, string counter)
        {
            var options = c.State.Cards.Where(o => o.Zone == ZoneType.Exile && o.OwnerId == c.ControllerId && o.GetCounters(counter) > 0).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card do you take?", options, "Take {0}");
            yield return ask;
            c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
        }

        public static IEnumerable<ChoiceRequest> CounterOfChoice(EffectContext c, CardSet cards, IReadOnlyList<string> kinds)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which counter besides the +1/+1 counter?", kinds.Select((k, i) => new ChoiceOption($"A {k} counter", value: i)), card.InstanceId);
            yield return ask;
            c.Game.AddCounters(card.InstanceId, CounterType.PlusOnePlusOne, 1);
            c.Game.AddCounters(card.InstanceId, kinds[ask.Value], 1);
        }

        /// <summary>For Cataclysmic Gearhulk. One permanent may be chosen for two of its types.</summary>
        public static IEnumerable<ChoiceRequest> KeepOneOfEach(EffectContext c, IReadOnlyList<string> types, PlayerSet who = null)
        {
            var (kept, all) = (new HashSet<int>(), new List<CardInstance>());
            foreach (var player in (who ?? PlayerSet.Everyone).Find(c).ToList())
            {
                var own = player.Battlefield.Where(o => !o.Effective.HasType("Land")).ToList();
                all.AddRange(own);
                foreach (var type in types)
                {
                    var options = own.Where(o => o.Effective.HasType(type)).ToList();
                    if (options.Count == 0) continue;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which {type.ToLowerInvariant()} do you keep? You sacrifice the rest.", options, "Keep {0}");
                    yield return ask;
                    kept.Add(ask.CardId.Value);
                }
            }
            c.Game.Sacrifice(all.Where(o => !kept.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList());
        }

        /// <summary>For Thada Adel.</summary>
        public static IEnumerable<ChoiceRequest> StealFromLibrary(EffectContext c, PlayerSet who, CardFilter filter)
        {
            var player = who.Find(c).FirstOrDefault();
            if (player == null) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, player, c.Controller, filter.Text, o => filter.Matches(o, c), 1, found)) yield return request;
            c.Game.MoveCards(found.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            c.Game.Shuffle(player.PlayerId);
            foreach (var card in found.Where(o => o.Zone == ZoneType.Exile)) c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount });
        }

        /// <summary>For Sadistic Shell Game.</summary>
        public static IEnumerable<ChoiceRequest> SadisticGame(EffectContext c)
        {
            var chosen = new List<int>();
            var order = c.State.TurnOrderFrom(c.ControllerId).ToList();
            foreach (var player in order.Skip(1).Concat(order.Take(1)))
            {
                var options = c.State.Battlefield.Where(o => o.IsCreature && o.ControllerId != c.ControllerId).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which creature is destroyed?", options, "{0}");
                yield return ask;
                if (!ask.WasLeftOpen) chosen.Add(ask.CardId.Value);
            }
            c.Game.Destroy(chosen.Distinct().ToList());
        }

        /// <summary>For Loyal Inventor.</summary>
        public static IEnumerable<ChoiceRequest> FindForHandOrTop(EffectContext c, CardFilter filter, Condition toHand)
        {
            var wants = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: search your library?", c.Source.InstanceId, "Search", "Don't search");
            yield return wants;
            if (!wants.IsYes) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, filter.Text, o => filter.Matches(o, c), 1, found)) yield return request;
            foreach (var card in found) c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            c.Game.Shuffle(c.ControllerId);
            if (found.Count == 0) yield break;
            if (toHand.IsMet(c)) c.Game.MoveCard(found[0].InstanceId, ZoneType.Hand);
            else c.Game.ArrangeLibraryTop(c.ControllerId, new[] { found[0].InstanceId });
        }

        /// <summary>For Mission Briefing.</summary>
        public static IEnumerable<ChoiceRequest> ChooseToCastLater(EffectContext c)
        {
            var options = c.Controller.Graveyard.Where(o => o.Face.HasType("Instant") || o.Face.HasType("Sorcery")).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card may you cast this turn?", options, "{0}");
            yield return ask;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, ExilesAfterwards = true });
        }

        /// <summary>For Zara, Renegade Recruiter.</summary>
        public static IEnumerable<ChoiceRequest> Recruit(EffectContext c, PlayerSet who)
        {
            var player = who.Find(c).FirstOrDefault();
            if (player == null) yield break;
            foreach (var request in new LookAtCards(who, o => o.Hand).Run(c)) yield return request;
            var options = player.Hand.Where(o => o.Face.IsCreature).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature fights for you this turn?", options, "Take {0}", "None of them");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var card = c.State.GetCard(id);
            foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, true)) yield return request;
            if (card.Zone != ZoneType.Battlefield) yield break;
            foreach (var request in AttackPlayerOrWalker(c, card, player)) yield return request;
            var count = card.ZoneChangeCount;
            foreach (var request in new SetUpTrigger("Return it to its owner's hand.", new TriggerCondition(TriggerType.EndStep), new Act(later =>
            {
                if (card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == count) later.Game.MoveCard(id, ZoneType.Hand);
            })).Run(c)) yield return request;
        }

        private static IEnumerable<ChoiceRequest> AttackPlayerOrWalker(EffectContext c, CardInstance card, PlayerState player)
        {
            if (c.State.Combat == null || !card.IsCreature || c.State.ActivePlayerId != c.ControllerId) yield break;
            var target = GameTarget.Player(player.PlayerId);
            var walkers = player.Battlefield.Where(o => o.Effective.HasType("Planeswalker")).ToList();
            if (walkers.Count > 0)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: whom does {card.Name} attack?", walkers, "{0}", player.Name);
                yield return ask;
                if (ask.CardId is int id) target = GameTarget.Card(id);
            }
            c.Game.PutIntoAttack(card.InstanceId, target);
        }

        /// <summary>For Jolted Awake.</summary>
        public static IEnumerable<ChoiceRequest> JoltAwake(EffectContext c, int energy)
        {
            c.Game.AddPlayerCounters(c.ControllerId, "energy", energy);
            var card = CardSet.Target(0).Find(c).FirstOrDefault();
            if (card == null) yield break;
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, new Cost { Energy = card.ManaValue }, $"pay {card.ManaValue} energy to return {card.Name}?", c.Source, payment)) yield return request;
            if (payment.IsSuccess) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
        }

        /// <summary>For Arcum Dagsson.</summary>
        public static IEnumerable<ChoiceRequest> TradeIn(EffectContext c, CardSet cards, CardFilter filter)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            var player = c.State.GetPlayer(card.ControllerId);
            c.Game.Sacrifice(new[] { card.InstanceId });
            var wants = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: search your library for a {filter.Text}?", c.Source.InstanceId, "Search", "Don't search");
            yield return wants;
            if (!wants.IsYes) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, player, player, filter.Text, o => filter.Matches(o, c), 1, found)) yield return request;
            foreach (var one in found) foreach (var request in c.Game.PutOntoBattlefield(one.InstanceId, player.PlayerId, false)) yield return request;
            c.Game.Shuffle(player.PlayerId);
        }

        /// <summary>For Profane Transfusion.</summary>
        public static void Transfuse(EffectContext c, Func<EffectContext, CardDefinition> token)
        {
            var players = c.Targets.Where(t => t.PlayerId != null).Select(t => c.State.GetPlayer(t.PlayerId.Value)).ToList();
            if (players.Count < 2) return;
            var difference = players[0].Life - players[1].Life;
            c.Game.ChangeLife(players[0].PlayerId, -difference);
            c.Game.ChangeLife(players[1].PlayerId, difference);
            c.LastAmount = Math.Abs(players[0].Life - players[1].Life);
            c.Game.CreateTokens(c.ControllerId, token(c), 1, false);
        }

        /// <summary>For Rocco, Street Chef: each player may play the card of their own library.</summary>
        public static void StreetFood(EffectContext c)
        {
            var top = c.State.LivingPlayers.Where(o => o.Library.Count > 0).Select(o => (o.PlayerId, Card: o.Library[0])).ToList();
            c.Game.MoveCards(top.Select(o => o.Card.InstanceId).ToList(), ZoneType.Exile);
            foreach (var (playerId, card) in top.Where(o => o.Card.Zone == ZoneType.Exile))
            {
                c.Game.AllowPlaying(new PlayPermission { PlayerId = playerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, Duration = Duration.UntilYourNextEndStep });
            }
        }

        /// <summary>For Green Slime.</summary>
        public static void CounterAndDestroy(EffectContext c)
        {
            var item = c.Targets.Count == 0 || !(c.Targets[0].AbilityId is int id) ? null : c.State.Stack.FirstOrDefault(o => o.Id == id);
            if (item == null) return;
            var source = c.State.GetCard(item.SourceCardId);
            c.Game.CounterStackItem(item.Id);
            if (!c.State.Stack.Contains(item) && source.Zone == ZoneType.Battlefield && item.SourceSnapshot?.ZoneChangeCount == source.ZoneChangeCount) c.Game.Destroy(new[] { source.InstanceId });
        }

        /// <summary>For Najeela: whoever attacks gets the token, and it attacks too.</summary>
        public static IEnumerable<ChoiceRequest> JoinTheAttacker(EffectContext c, Func<EffectContext, CardDefinition> token)
        {
            if (!(c.Trigger?.Snapshot is CardSnapshot attacker)) yield break;
            var player = c.State.GetPlayer(attacker.ControllerId);
            var definition = token(c);
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: does {player.Name} get an attacking {definition.Name} token?", c.Source.InstanceId, "Create it", "No token");
            yield return ask;
            if (!ask.IsYes) yield break;
            var created = c.Game.CreateTokens(player.PlayerId, definition, 1, true);
            if (c.State.Combat == null || c.State.ActivePlayerId != player.PlayerId) yield break;
            foreach (var id in created)
            {
                var targets = c.State.LivingPlayers.Where(o => o != player).Select(o => GameTarget.Player(o.PlayerId)).ToList();
                var choose = new ChoiceRequest(ChoiceType.Player, player.PlayerId, $"{c.Source.Name}: whom does the token attack?", targets.Select(t => new ChoiceOption(c.State.GetPlayer(t.PlayerId.Value).Name, value: t.PlayerId.Value)), id);
                yield return choose;
                c.Game.PutIntoAttack(id, GameTarget.Player(choose.Value));
            }
        }

        /// <summary>For Vastwood Hydra: which creatures, and then how many for each.</summary>
        public static IEnumerable<ChoiceRequest> SpreadCounters(EffectContext c, Amount count, CardFilter filter)
        {
            var left = count.Evaluate(c);
            while (left > 0)
            {
                var options = filter.FindIn(ZoneType.Battlefield, c).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: who gets a +1/+1 counter? {left} left.", options, "{0}", left == count.Evaluate(c) ? "Nobody" : null);
                yield return ask;
                if (!(ask.CardId is int id)) yield break;
                var number = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: how many counters for {c.State.GetCard(id).Name}?", Enumerable.Range(1, left).Reverse().Select(n => new ChoiceOption($"{n}", value: n)), id);
                if (left > 1) yield return number;
                var given = left > 1 ? number.Value : 1;
                c.Game.AddCounters(id, CounterType.PlusOnePlusOne, given);
                left -= given;
            }
        }

        /// <summary>For Descendants' Fury: one of the creatures that dealt damage together.</summary>
        public static IEnumerable<ChoiceRequest> SacrificeOneOfThem(EffectContext c, Effect then)
        {
            var options = c.State.History.Where(e => e.Type == TriggerType.DealsCombatDamage && Equals(e.Moment, c.Trigger?.Moment) && e.PlayerId == c.Trigger?.PlayerId && e.Card?.Zone == ZoneType.Battlefield &&
                e.Card.ControllerId == c.ControllerId && e.Card.ZoneChangeCount == e.Snapshot?.ZoneChangeCount).Select(e => e.Card).Distinct().ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: sacrifice one of them?", options, "Sacrifice {0}", "Sacrifice nothing");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var before = new CardSnapshot(c.State.GetCard(id));
            c.Game.Sacrifice(new[] { id });
            if (c.State.IsMoveOpen) yield return null;
            if (c.State.GetCard(id).Zone == ZoneType.Battlefield) yield break;
            c.RememberAs("the sacrificed creature", new[] { id });
            c.Pay(new[] { (CostKind.Sacrifice, before) });
            foreach (var request in then.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> PayLifeFor(EffectContext c, Amount life, Effect then)
        {
            var amount = life.Evaluate(c);
            var payment = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, new Cost { Life = amount }, $"pay {amount} life?", c.Source, payment)) yield return request;
            if (!payment.IsSuccess) yield break;
            c.LastAmount = amount;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Arcbond: the creature that was hurt deals the damage.</summary>
        public static void ArcBack(EffectContext c)
        {
            if (!(c.Trigger?.Card is CardInstance hurt) || c.Trigger.Amount <= 0) return;
            var targets = c.State.Battlefield.Where(o => o.IsCreature && o != hurt).Select(o => GameTarget.Card(o.InstanceId)).Concat(c.State.LivingPlayers.Select(o => GameTarget.Player(o.PlayerId))).ToList();
            c.Game.DealDamage(hurt.InstanceId, targets, c.Trigger.Amount);
        }
    }
}

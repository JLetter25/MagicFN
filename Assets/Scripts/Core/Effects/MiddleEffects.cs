using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.MiddleSentences.cs do.</summary>
    internal static partial class MiddleScripts
    {
        // ---------------------------------------------------------------- Parts that many sentences need

        /// <summary>"Remove a counter from ~. If you do, draw a card." It was done when anything has happened.</summary>
        public static IEnumerable<ChoiceRequest> IfDone(EffectContext c, Effect first, Effect then)
        {
            // "Sacrifice it and attach this Aura to a creature you control. If you do, ...": both have to be done.
            foreach (var part in first is Sequence sequence && !sequence.IsBySentence ? sequence.Steps : new[] { first })
            {
                var before = Measure(c.State);
                foreach (var request in part.Run(c)) yield return request;
                if (Measure(c.State) == before) yield break;
            }
            foreach (var request in then.Run(c)) yield return request;
        }

        internal static (int, int, int, long) Measure(GameState state) =>
            (state.Moves.Count, state.History.Count, state.Cards.Sum(o => (o.Counters.Count == 0 ? 0 : o.Counters.Sum(p => p.Value * (p.Key.Length + 1))) + (o.AttachedToId ?? 0)),
                // "Target opponent gains control of ~. If they do, ..."
                state.Cards.Where(o => o.Zone == ZoneType.Battlefield).Sum(o => (long)o.InstanceId * (o.ControllerId + 1)));

        /// <summary>The creatures that were tapped the last time that a Vehicle was crewed, from the turn's history.</summary>
        public static IReadOnlyList<CardInstance> FindCrew(EffectContext c, CardInstance vehicle)
        {
            var item = c.State.History.LastOrDefault(e => e.Type == TriggerType.ActivatesAbility && e.Card == vehicle && e.Item?.Ability is ActivatedAbility ability && ability.Cost.TapPower > 0)?.Item;
            return item == null ? new List<CardInstance>() : item.PaidCards.Where(o => o.Kind == CostKind.Tap).Select(o => c.State.GetCard(o.Card.CardId)).Distinct().ToList();
        }

        // ---------------------------------------------------------------- By chance

        public static IEnumerable<ChoiceRequest> ReturnAtRandom(EffectContext c, CardFilter filter, int count, bool toHand, bool isTapped)
        {
            var options = filter.FindIn(ZoneType.Graveyard, c).ToList();
            var cards = new List<int>();
            for (; count > 0 && options.Count > 0; count--)
            {
                var card = options[c.State.Random.Next(options.Count)];
                options.Remove(card);
                cards.Add(card.InstanceId);
            }
            c.Selected.Clear();
            if (cards.Count == 0) yield break;
            if (toHand) c.Game.MoveCards(cards, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(cards, _ => c.ControllerId, isTapped)) yield return request;
            c.Selected.AddRange(cards);
        }

        // ---------------------------------------------------------------- Counting on everybody

        public static int CounterAll(EffectContext c, Func<StackItem, bool> which)
        {
            var count = 0;
            foreach (var item in c.State.Stack.Where(i => i != c.Item && which(i)).ToList())
            {
                if (item.Kind == StackItemKind.Spell) c.Game.CounterSpell(item.SourceCardId);
                else c.Game.CounterStackItem(item.Id);
                if (!c.State.Stack.Contains(item)) count++;
            }
            return count;
        }

        /// <summary>For Whirlwind Denial: each of them can be saved for itself.</summary>
        public static IEnumerable<ChoiceRequest> DenyEach(EffectContext c, string price)
        {
            foreach (var item in c.State.Stack.Where(i => i != c.Item && i.ControllerId != c.ControllerId).Reverse().ToList())
            {
                var who = new PlayerSet("its controller", x => new[] { x.State.GetPlayer(item.ControllerId) });
                var counter = new Act(x =>
                {
                    if (item.Kind == StackItemKind.Spell) x.Game.CounterSpell(item.SourceCardId);
                    else x.Game.CounterStackItem(item.Id);
                });
                foreach (var request in new UnlessPays(who, Cost.OfMana($"{{{price}}}"), counter).Run(c)) yield return request;
            }
        }

        /// <summary>For Killing Wave: everybody decides how many creatures to pay for, and then all others are sacrificed together.</summary>
        public static IEnumerable<ChoiceRequest> KillingWave(EffectContext c)
        {
            var (kept, bills, price) = (new HashSet<int>(), new List<(PlayerState Player, int Life)>(), Math.Max(0, c.X));
            var creatures = c.State.Battlefield.Where(o => o.IsCreature).ToList();
            foreach (var player in PlayerSet.Everyone.Find(c).ToList())
            {
                var spared = new List<CardInstance>();
                var theirs = creatures.Where(o => o.ControllerId == player.PlayerId).ToList();
                foreach (var card in theirs)
                {
                    if (price > 0 && (player.Life < price * (spared.Count + 1) || !c.Game.CouldPay(player.PlayerId, new Cost { Life = price }, c.Source))) continue;
                    if (price > 0)
                    {
                        var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: pay {price} life to keep {card.Name}?", card.InstanceId, $"Pay {price} life", "Sacrifice it");
                        yield return ask;
                        if (!ask.IsYes) continue;
                    }
                    spared.Add(card);
                }
                kept.UnionWith(spared.Select(o => o.InstanceId));
                if (price == 0 || theirs.Count == 0) continue;
                bills.Add((player, price * spared.Count));
                c.Game.Write(spared.Count == 0 ? $"{player.Name} will not pay for any creature." : $"{player.Name} will pay {price * spared.Count} life for {string.Join(", ", spared.Select(o => o.Name))}.");
            }
            // Only when everybody has decided do they pay and sacrifice, all at the same time.
            foreach (var (player, life) in bills.Where(b => b.Life > 0)) c.Game.ChangeLife(player.PlayerId, -life);
            c.Game.Sacrifice(creatures.Where(o => !kept.Contains(o.InstanceId)).Select(o => o.InstanceId).ToList());
        }

        /// <summary>For Imposing Grandeur.</summary>
        public static IEnumerable<ChoiceRequest> TradeHandsForCommanders(EffectContext c)
        {
            var chosen = new List<(PlayerState Player, int Count)>();
            foreach (var player in PlayerSet.Everyone.Find(c).ToList())
            {
                var count = GreatestCommander(c, player.PlayerId);
                if (!c.State.CanDraw(player, count)) continue;
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: discard your hand and draw {Wording.Count(count, "card")}?", c.Source.InstanceId, "Discard and draw", "Keep your hand");
                yield return ask;
                if (ask.IsYes) chosen.Add((player, count));
            }
            foreach (var (player, _) in chosen) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, player.Hand.Select(o => o.InstanceId).ToList())) yield return request;
            foreach (var (player, count) in chosen) foreach (var request in Draws.Take(c, player.PlayerId, count)) yield return request;
        }

        /// <summary>The greatest mana value of a commander that a player owns on the battlefield or in the command zone.</summary>
        public static int GreatestCommander(EffectContext c, int playerId) => c.State.Cards.Where(o => o.IsCommander && o.OwnerId == playerId && (o.Zone == ZoneType.Battlefield || o.Zone == ZoneType.Command))
            .Select(o => o.ManaValue).DefaultIfEmpty(0).Max();

        /// <summary>For Prisoner's Dilemma. The answers are only told when all have chosen.</summary>
        public static IEnumerable<ChoiceRequest> PrisonersDilemma(EffectContext c, int allSilent, int allSnitch, int otherwise)
        {
            var silent = new Dictionary<PlayerState, bool>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: silence or snitch? Nobody sees it before everybody has chosen.", c.Source.InstanceId, "Silence", "Snitch");
                yield return ask;
                if (!ask.WasLeftOpen) silent[player] = ask.IsYes;
            }
            if (silent.Count == 0) yield break;
            c.Game.Write(string.Join(", ", silent.Select(p => $"{p.Key.Name} chose {(p.Value ? "silence" : "snitch")}")) + ".");
            var isSame = silent.Values.Distinct().Count() == 1;
            var damage = !isSame ? otherwise : silent.Values.First() ? allSilent : allSnitch;
            c.Game.DealDamage(c.Source.InstanceId, silent.Where(p => isSame || p.Value).Select(p => GameTarget.Player(p.Key.PlayerId)).ToList(), damage);
        }

        /// <summary>"For each player, choose friend or foe." 1 is a friend and 0 a foe.</summary>
        public static IEnumerable<ChoiceRequest> ChooseFriends(EffectContext c)
        {
            c.Votes.Clear();
            foreach (var player in c.State.TurnOrderFrom(c.ControllerId).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: is {(player.PlayerId == c.ControllerId ? "yourself" : player.Name)} friend or foe?", c.Source.InstanceId, "Friend", "Foe");
                yield return ask;
                c.Votes.Add((player.PlayerId, ask.IsYes ? 1 : 0));
                c.Game.Write($"{c.Controller.Name} chooses {(ask.IsYes ? "friend" : "foe")} for {player.Name}.");
            }
        }

        /// <summary>For Tempt with Mayhem.</summary>
        public static IEnumerable<ChoiceRequest> TemptWithCopies(EffectContext c, int target)
        {
            var item = StackTargets.Find(c, target);
            if (item == null) yield break;
            var count = 1;
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: copy {item.Describe()}? {c.Controller.Name} then gets one more copy.", item.SourceCardId, "Copy it", "Don't");
                yield return ask;
                if (!ask.IsYes) continue;
                count++;
                foreach (var request in c.Game.CopyStackItem(item, player.PlayerId, true)) yield return request;
            }
            foreach (var request in new CopyOnStack(_ => item, count) { MayChooseTargets = true }.Run(c)) yield return request;
        }

        /// <summary>"Each player may put a land card from their hand onto the battlefield, then each opponent who didn't draws a card."</summary>
        public static IEnumerable<ChoiceRequest> EachMayPutLand(EffectContext c)
        {
            var chosen = new List<CardInstance>();
            foreach (var player in PlayerSet.Everyone.Find(c).ToList())
            {
                var lands = player.Hand.Where(o => o.Face.IsLand).ToList();
                if (lands.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: put a land card from your hand onto the battlefield?", lands, "Put {0} onto the battlefield", "None");
                yield return ask;
                if (ask.CardId is int id) chosen.Add(c.State.GetCard(id));
            }
            foreach (var request in c.Game.PutOntoBattlefieldTogether(chosen.Select(o => o.InstanceId).ToList(), o => o.OwnerId, false)) yield return request;
            foreach (var player in PlayerSet.Opponents.Find(c).Where(o => chosen.All(l => l.OwnerId != o.PlayerId)).ToList()) foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
        }

        /// <summary>"Exile all cards from that player's hand. They draw that many cards."</summary>
        public static IEnumerable<ChoiceRequest> ExileHandAndDraw(EffectContext c, PlayerSet who)
        {
            var hands = who.Find(c).Select(p => (Player: p, Cards: p.Hand.Select(o => o.InstanceId).ToList())).ToList();
            c.Game.MoveCards(hands.SelectMany(h => h.Cards).ToList(), ZoneType.Exile);
            foreach (var (player, cards) in hands) foreach (var request in Draws.Take(c, player.PlayerId, cards.Count)) yield return request;
        }

        /// <summary>For Memory Jar: the hands wait face down until the end of the turn.</summary>
        public static IEnumerable<ChoiceRequest> BorrowHands(EffectContext c, int count)
        {
            var hidden = new List<(CardInstance Card, int ZoneChangeCount)>();
            foreach (var player in PlayerSet.Everyone.Find(c).ToList())
            {
                var cards = player.Hand.Select(o => o.InstanceId).ToList();
                c.Game.ExileFaceDown(cards);
                hidden.AddRange(cards.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Exile).Select(o => (o, o.ZoneChangeCount)));
            }
            foreach (var player in PlayerSet.Everyone.Find(c).ToList()) foreach (var request in Draws.Take(c, player.PlayerId, count)) yield return request;
            foreach (var request in new SetUpTrigger("Each player discards their hand and takes back the cards that they exiled.", new TriggerCondition(TriggerType.EndStep), new Script(x => TakeHandsBack(x, hidden))).Run(c)) yield return request;
        }

        private static IEnumerable<ChoiceRequest> TakeHandsBack(EffectContext c, IReadOnlyList<(CardInstance Card, int ZoneChangeCount)> hidden)
        {
            foreach (var player in PlayerSet.Everyone.Find(c).ToList()) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, player.Hand.Select(o => o.InstanceId).ToList())) yield return request;
            c.Game.MoveCards(hidden.Where(o => o.Card.Zone == ZoneType.Exile && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card.InstanceId).ToList(), ZoneType.Hand);
        }

        // ---------------------------------------------------------------- Piles

        /// <summary>An opponent makes two piles of some of your cards, and only one of them can be seen.</summary>
        public static IEnumerable<ChoiceRequest> HiddenPiles(EffectContext c, PlayerSet who, int count)
        {
            var cards = c.Controller.Library.Take(count).ToList();
            var player = who.Find(c).FirstOrDefault();
            if (cards.Count == 0 || player == null) yield break;
            var open = new List<CardInstance>();
            while (open.Count < cards.Count)
            {
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which cards go into the face-up pile ({open.Count} so far)?", cards.Except(open), "{0} face up", "The others face down").OrSomebodyElse();
                yield return ask;
                if (ask.CardId == null) break;
                open.Add(c.State.GetCard(ask.CardId.Value));
            }
            var hidden = cards.Except(open).ToList();
            foreach (var request in TakePile(c, c.ControllerId, open, hidden)) yield return request;
        }

        /// <summary>For Hostile Negotiations.</summary>
        public static IEnumerable<ChoiceRequest> TwoHiddenPiles(EffectContext c, int count)
        {
            var piles = new[] { new List<CardInstance>(), new List<CardInstance>() };
            foreach (var pile in piles)
            {
                pile.AddRange(c.Controller.Library.Take(count));
                c.Game.ExileFaceDown(pile.Select(o => o.InstanceId).ToList(), c.ControllerId);
                pile.RemoveAll(o => o.Zone != ZoneType.Exile);
            }
            string Name(List<CardInstance> pile) => pile.Count == 0 ? "no cards" : string.Join(", ", pile.Select(o => o.Name));
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which pile do you turn face up?", piles.Select((pile, i) => new ChoiceOption(Name(pile), value: i)), c.Source.InstanceId)
                .Showing(piles.SelectMany(p => p), o => piles[0].Contains(o) ? "first pile" : "second pile");
            yield return ask;
            var (open, hidden) = (piles[ask.Value], piles[1 - ask.Value]);
            var opponents = PlayerSet.Opponents.Find(c);
            var chooser = c.ControllerId;
            if (opponents.Count > 0)
            {
                foreach (var request in new ChooseOpponent(PlayerSet.Opponents, false).Run(c)) yield return request;
                chooser = c.ChosenPlayerId.Value;
            }
            foreach (var request in TakePile(c, chooser, open, hidden)) yield return request;
        }

        private static IEnumerable<ChoiceRequest> TakePile(EffectContext c, int chooser, List<CardInstance> open, List<CardInstance> hidden)
        {
            var shown = open.Count == 0 ? "no cards" : string.Join(", ", open.Select(o => o.Name));
            c.Game.Write($"{c.Source.Name}: the face-up pile has {shown}, and the face-down pile {Wording.Count(hidden.Count, "card")}.");
            var ask = new ChoiceRequest(ChoiceType.Mode, chooser, $"{c.Source.Name}: which pile goes to the hand of {c.Controller.Name}? The other goes to the graveyard.", new[]
            {
                new ChoiceOption("Face up: " + shown, value: 0), new ChoiceOption($"Face down: {Wording.Count(hidden.Count, "card")}", value: 1)
            }, c.Source.InstanceId).Showing(open, _ => "face up").OrSomebodyElse();
            yield return ask;
            c.Game.MoveCards((ask.Value == 0 ? open : hidden).Select(o => o.InstanceId).ToList(), ZoneType.Hand);
            c.Game.MoveCards((ask.Value == 0 ? hidden : open).Select(o => o.InstanceId).ToList(), ZoneType.Graveyard);
        }

        /// <summary>For Make an Example.</summary>
        public static IEnumerable<ChoiceRequest> MakeAnExample(EffectContext c)
        {
            var piles = new List<(PlayerState Player, List<CardInstance> One, List<CardInstance> Two)>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var one = new List<CardInstance>();
                while (one.Count < creatures.Count)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which creatures go into the first pile ({one.Count} so far)? You lose one of the piles.", creatures.Except(one), "{0} in the first pile", "The others in the second pile");
                    yield return ask;
                    if (ask.CardId == null) break;
                    one.Add(c.State.GetCard(ask.CardId.Value));
                }
                piles.Add((player, one, creatures.Except(one).ToList()));
            }
            var lost = new List<int>();
            foreach (var (player, one, two) in piles)
            {
                string Name(List<CardInstance> pile) => pile.Count == 0 ? "Nothing" : string.Join(", ", pile.Select(o => o.Name));
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which pile does {player.Name} sacrifice?", new[] { new ChoiceOption(Name(one), value: 0), new ChoiceOption(Name(two), value: 1) }, c.Source.InstanceId);
                yield return ask;
                lost.AddRange((ask.Value == 0 ? one : two).Select(o => o.InstanceId));
            }
            c.Game.Sacrifice(lost);
        }

        // ---------------------------------------------------------------- One effect each

        /// <summary>For Oona: the opponent exiles cards, and something happens for each of the chosen color.</summary>
        public static IEnumerable<ChoiceRequest> ExileColor(EffectContext c, PlayerSet who, Effect then)
        {
            var colors = new[] { ("White", ManaType.W), ("Blue", ManaType.U), ("Black", ManaType.B), ("Red", ManaType.R), ("Green", ManaType.G) };
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose a color.", colors.Select((o, i) => new ChoiceOption(o.Item1, value: i)), c.Source.InstanceId);
            yield return ask;
            var player = who.Find(c).FirstOrDefault();
            if (player == null) yield break;
            var cards = player.Library.Take(Math.Max(0, c.X)).ToList();
            c.Game.MoveCards(cards.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            var count = cards.Count(o => o.Zone == ZoneType.Exile && o.Effective.Colors.Contains(colors[ask.Value].Item2));
            for (var i = 0; i < count; i++) foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Animation Module.</summary>
        public static IEnumerable<ChoiceRequest> AddSameCounter(EffectContext c, int target)
        {
            var chosen = c.Targets[target];
            var card = chosen.CardId is int id && c.State.TryGetCard(id, out var found) && found.Zone == ZoneType.Battlefield ? found : null;
            var player = chosen.PlayerId is int playerId ? c.State.GetPlayer(playerId) : null;
            var kinds = card != null ? card.Counters.Where(p => p.Value > 0).Select(p => p.Key).ToList() : player == null ? new List<string>()
                : player.Counters.Where(p => p.Value > 0).Select(p => p.Key).Concat(player.PoisonCounters > 0 ? new[] { "poison" } : new string[0]).Distinct().ToList();
            if (kinds.Count == 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which counter?", kinds.Select((k, i) => new ChoiceOption($"Another {k} counter", value: i)), card?.InstanceId ?? c.Source.InstanceId);
            yield return ask;
            var kind = kinds[ask.Value];
            if (card != null) c.Game.AddCounters(card.InstanceId, kind, 1);
            else if (kind == "poison") c.Game.AddPoison(player.PlayerId, 1);
            else c.Game.AddPlayerCounters(player.PlayerId, kind, 1);
        }

        /// <summary>For Hex Parasite: the player picks the counters one by one.</summary>
        public static IEnumerable<ChoiceRequest> RemoveAnyCounters(EffectContext c, CardSet cards, int most)
        {
            c.LastAmount = 0;
            var card = cards.Find(c).FirstOrDefault();
            while (card != null && c.LastAmount < most && card.Zone == ZoneType.Battlefield)
            {
                var kinds = card.Counters.Where(p => p.Value > 0).Select(p => p.Key).ToList();
                if (kinds.Count == 0) yield break;
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: remove a counter from {card.Name}? You can still remove {most - c.LastAmount}.",
                    kinds.Select((k, i) => new ChoiceOption($"Remove a {k} counter", value: i)).Append(new ChoiceOption("Nothing more", value: -1)), card.InstanceId);
                yield return ask;
                if (ask.Value < 0) yield break;
                c.Game.AddCounters(card.InstanceId, kinds[ask.Value], -1);
                c.LastAmount++;
            }
        }

        /// <summary>For Turnabout.</summary>
        public static IEnumerable<ChoiceRequest> Turnabout(EffectContext c, PlayerSet who)
        {
            var types = new[] { "Artifact", "Creature", "Land" };
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which type, and what happens to it?",
                types.SelectMany((t, i) => new[] { new ChoiceOption($"Tap all untapped {t.ToLowerInvariant()}s", value: 2 * i), new ChoiceOption($"Untap all tapped {t.ToLowerInvariant()}s", value: 2 * i + 1) }), c.Source.InstanceId);
            yield return ask;
            var isTap = ask.Value % 2 == 0;
            foreach (var card in who.Find(c).SelectMany(o => o.Battlefield).Where(o => o.IsTapped != isTap && o.Effective.HasType(types[ask.Value / 2])).ToList()) c.Game.SetTapped(card.InstanceId, isTap);
        }

        /// <summary>For Mnemonic Deluge: copies of an exiled card that can be cast at once. Those that are not cast are gone.</summary>
        public static IEnumerable<ChoiceRequest> CastCopies(EffectContext c, CardSet cards, int count)
        {
            var card = cards.Recall(c).FirstOrDefault(o => o.Zone == ZoneType.Exile);
            if (card == null) yield break;
            for (var i = 0; i < count; i++) foreach (var request in new CastCopyFromExile(card).Run(c)) yield return request;
        }

        /// <summary>For Chandra, Pyromaster: one of the cards that were just exiled is copied, and each copy can be cast. The card itself stays in exile.</summary>
        public static IEnumerable<ChoiceRequest> CopyOneOf(EffectContext c, IReadOnlyList<CardInstance> cards, int count)
        {
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, count == 1 ? $"{c.Source.Name}: which card do you copy?" : $"{c.Source.Name}: which card do you copy {count} times?", cards, "Copy {0}");
            yield return ask;
            var card = cards.First(o => o.InstanceId == ask.CardId);
            foreach (var request in CastCopies(c, new CardSet("that card", _ => new[] { card }), count)) yield return request;
        }

        /// <summary>For Benthic Anomaly.</summary>
        public static IEnumerable<ChoiceRequest> CombineCreatures(EffectContext c)
        {
            foreach (var request in WiderScripts.ChooseOfEach(c, true, CardFilter.Creature, ZoneType.Battlefield, false)) yield return request;
            var chosen = c.Selected.Select(c.State.GetCard).ToList();
            if (chosen.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of them does the token copy?", chosen, "Copy {0}");
            yield return ask;
            var original = c.State.GetCard(ask.CardId.Value);
            var changes = new CopyChanges { Power = chosen.Sum(o => o.Power), Toughness = chosen.Sum(o => o.Toughness), Colors = new ManaType[0], ReplacesCreatureTypes = true, ReplacesCardTypes = true };
            changes.AddTypes.AddRange(new[] { "Creature", "Eldrazi" });
            foreach (var request in new CreateTokenCopy(new CardSet("that creature", _ => new[] { original }), 1, PlayerSet.You, changes).Run(c)) yield return request;
        }

        /// <summary>For Inventory Management.</summary>
        public static IEnumerable<ChoiceRequest> AttachEach(EffectContext c)
        {
            foreach (var card in c.Controller.Battlefield.Where(o => o.IsAura || o.IsEquipment).ToList())
            {
                var hosts = c.Controller.Battlefield.Where(o => o != card && o.IsCreature && o.InstanceId != card.AttachedToId && SceneScripts.CanBeAttached(card, o, c)).ToList();
                if (hosts.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: attach {card.Name} to which creature?", hosts, "Attach it to {0}", "Leave it");
                yield return ask;
                if (ask.CardId is int id) c.Game.Attach(card.InstanceId, id);
            }
        }

        /// <summary>For Cosmic Intervention: what would die this turn is exiled, and comes back at the next end step.</summary>
        public static IEnumerable<ChoiceRequest> SaveEverything(EffectContext c)
        {
            var (source, you) = (c.Source, c.ControllerId);
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility("Permanents you control are exiled instead of put into a graveyard this turn.")
            {
                Replacement = new ReplacementEffect(ReplacementType.ExileInsteadOfGraveyard) { Cards = new CardFilter("permanents you control") { Side = Side.You }, OnlyFromBattlefield = true, AfterExile = (game, card) =>
                {
                    var zoneChanges = card.ZoneChangeCount;
                    if (card.IsToken) return;
                    var back = new Script(x => card.Zone == ZoneType.Exile && card.ZoneChangeCount == zoneChanges ? x.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false) : Enumerable.Empty<ChoiceRequest>());
                    var text = $"Return {card.Name} to the battlefield under its owner's control.";
                    game.AddDelayedTrigger(new DelayedTrigger { Ability = new TriggeredAbility(text, new TriggerCondition(TriggerType.EndStep), new Mode(text, back)), Source = source, SourceSnapshot = new CardSnapshot(source), ControllerId = you });
                } }
            }, Duration.EndOfTurn);
            yield break;
        }

        /// <summary>For Dance with Calamity.</summary>
        public static IEnumerable<ChoiceRequest> DanceWithCalamity(EffectContext c, int most)
        {
            c.Selected.Clear();
            var total = 0;
            while (c.Controller.Library.Count > 0)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: exile the top card of your library? The exiled cards have a total mana value of {total}, and {most} is the most.", c.Source.InstanceId, "Exile it", "Stop");
                yield return ask;
                if (!ask.IsYes) break;
                var card = c.Controller.Library[0];
                c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
                if (card.Zone != ZoneType.Exile) continue;
                c.Selected.Add(card.InstanceId);
                total += card.ManaValue;
            }
            c.Game.Write($"The total mana value is {total}.");
            if (total <= most) foreach (var request in new CastNow(CardSet.Selected) { IsAnyNumber = true }.Run(c)) yield return request;
        }

        /// <summary>For Fiery Gambit.</summary>
        public static IEnumerable<ChoiceRequest> FieryGambit(EffectContext c, CardSet target)
        {
            var wins = 0;
            while (true)
            {
                var hasLost = false;
                foreach (var request in new FlipCoins(1, new Act(_ => wins++), new Act(_ => hasLost = true)).Run(c)) yield return request;
                if (hasLost) yield break;
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: you have won {Wording.Count(wins, "flip")}. Flip again? If you lose, nothing happens.", c.Source.InstanceId, "Flip again", "Stop");
                yield return ask;
                if (!ask.IsYes) break;
            }
            foreach (var card in target.Find(c).ToList()) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Card(card.InstanceId), 3);
            if (c.State.IsMoveOpen) yield return null;
            if (wins >= 2) c.Game.DealDamage(c.Source.InstanceId, PlayerSet.Opponents.Find(c).Select(o => GameTarget.Player(o.PlayerId)).ToList(), 6);
            if (c.State.IsMoveOpen) yield return null;
            if (wins < 3) yield break;
            foreach (var request in Draws.Take(c, c.ControllerId, 9)) yield return request;
            foreach (var land in c.Controller.Battlefield.Where(o => o.Effective.HasType("Land") && o.IsTapped).ToList()) c.Game.SetTapped(land.InstanceId, false);
        }

        /// <summary>For Unexplained Absence.</summary>
        public static IEnumerable<ChoiceRequest> ExileAndCloak(EffectContext c, Effect exile)
        {
            var before = c.State.Moves.Count;
            foreach (var request in exile.Run(c)) yield return request;
            foreach (var controller in c.State.Moves.Skip(before).Where(o => o.From == ZoneType.Battlefield && o.To == ZoneType.Exile).Select(o => o.Card.ControllerId).ToList())
            {
                foreach (var request in new Manifest(new PlayerSet("its controller", x => new[] { x.State.GetPlayer(controller) }), 1) { IsCloak = true }.Run(c)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Second part

        /// <summary>For "that source's controller" after damage to you or to your permanents.</summary>
        public static PlayerSet ControllerOfSource => new PlayerSet("that source's controller", c => (c.Trigger?.Source ?? c.Trigger?.Card) is CardInstance card ? new[] { c.State.GetPlayer(card.ControllerId) } : Array.Empty<PlayerState>());

        /// <summary>Whether a creature of a type has dealt combat damage to a player for you this turn, as it was then.</summary>
        public static bool HasHitWith(GameState state, int playerId, string type) => state.History.Any(e => e.Type == TriggerType.DealsCombatDamage && !e.IsAllDamage && e.PlayerId != null &&
            (e.Snapshot?.ControllerId ?? e.Card.ControllerId) == playerId && (e.Snapshot?.Looks ?? e.Card.Effective).HasType(type));

        /// <summary>"Search for up to three cards. Put two of them onto the battlefield tapped and the other into your hand."</summary>
        public static IEnumerable<ChoiceRequest> SearchAndDivide(EffectContext c, CardFilter filter, int count, int toBattlefield)
        {
            var (you, found) = (c.Controller, new List<CardInstance>());
            foreach (var request in Searching.Choose(c, you, you, _ => $"{Wording.One(filter.Text)} to put onto the battlefield tapped", o => filter.Matches(o, c), toBattlefield, found)) yield return request;
            if (found.Count == toBattlefield) foreach (var request in Searching.Choose(c, you, you, _ => $"{Wording.One(filter.Text)} to put into your hand", o => filter.Matches(o, c), count, found)) yield return request;
            Searching.Finish(c, you, you, found);
            if (found.Count > 0) c.Game.Write($"{you.Name} reveals {string.Join(", ", found.Select(o => o.Name))}.");
            foreach (var request in c.Game.PutOntoBattlefieldTogether(found.Take(toBattlefield).Select(o => o.InstanceId).ToList(), _ => c.ControllerId, true)) yield return request;
            c.Game.MoveCards(found.Skip(toBattlefield).Select(o => o.InstanceId).ToList(), ZoneType.Hand);
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>"Search your library for up to two cards with different names."</summary>
        public static IEnumerable<ChoiceRequest> SearchDifferent(EffectContext c, CardFilter filter, int count, ZoneType to, bool isTapped)
        {
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, Wording.One(filter.Text), o => filter.Matches(o, c), count, found, hasDifferentNames: true)) yield return request;
            var ids = found.Select(o => o.InstanceId).ToList();
            if (to == ZoneType.Battlefield) foreach (var request in c.Game.PutOntoBattlefieldTogether(ids, _ => c.ControllerId, isTapped)) yield return request;
            else c.Game.MoveCards(ids, to);
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>"Search your library for a card. If it's an artifact card, you may put it onto the battlefield. Otherwise, put that card into your hand."</summary>
        public static IEnumerable<ChoiceRequest> FindAny(EffectContext c, CardFilter mayEnter)
        {
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, "a card", _ => true, 1, found, mustFind: true)) yield return request;
            foreach (var card in found)
            {
                var enters = false;
                if (mayEnter.Matches(card, c))
                {
                    var where = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: put {card.Name} onto the battlefield?", card.InstanceId, "Onto the battlefield", "Into your hand");
                    yield return where;
                    enters = where.IsYes;
                }
                if (enters) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                else c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For The Second Doctor: who takes the card leaves you alone in their next turn.</summary>
        public static IEnumerable<ChoiceRequest> CivilOffer(EffectContext c)
        {
            var takers = new List<PlayerState>();
            foreach (var player in PlayerSet.Everyone.Find(c).Where(p => c.State.CanDraw(p)).ToList())
            {
                var isYou = player.PlayerId == c.ControllerId;
                var ask = ChoiceRequest.YesOrNo(player.PlayerId, $"{c.Source.Name}: draw a card?{(isYou ? "" : $" Then you can't attack {c.Controller.Name} during your next turn.")}", c.Source.InstanceId, "Draw", "Don't");
                yield return ask;
                if (ask.IsYes) takers.Add(player);
            }
            foreach (var player in takers) foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
            foreach (var player in takers.Where(o => o.PlayerId != c.ControllerId)) KeepAway(c, player.PlayerId);
        }

        /// <summary>That player can't attack you or your permanents during their next turn.</summary>
        /// <param name="onlyYou">Your planeswalkers and battles can still be attacked.</param>
        public static void KeepAway(EffectContext c, int playerId, bool onlyYou = false)
        {
            var (you, turn) = (c.ControllerId, c.State.TurnNumber);
            int? banned = null;
            c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility($"{c.State.GetPlayer(playerId).Name} can't attack {c.Controller.Name} during their next turn.")
            {
                Rule = new RuleChange(RuleType.AttackBan)
                {
                    Player = Side.Any, Cards = new CardFilter("their creatures") { Where = (card, _) => card.ControllerId == playerId },
                    Forbids = (state, _, target, defender) =>
                    {
                        if (onlyYou && target.PlayerId == null) return false;
                        // The first turn of theirs that begins after this one.
                        if (state.ActivePlayerId != playerId || state.TurnNumber <= turn) return false;
                        if (banned == null) banned = state.TurnNumber;
                        return banned == state.TurnNumber && defender == you;
                    }
                }
            }, Duration.Permanent);
        }

        /// <summary>For Transmute Artifact.</summary>
        public static IEnumerable<ChoiceRequest> Transmute(EffectContext c)
        {
            var artifact = new CardFilter("artifact", "Artifact");
            var before = c.State.Moves.Count;
            foreach (var request in new Sacrifice(PlayerSet.You, 1, artifact).Run(c)) yield return request;
            var lost = c.State.Moves.Skip(before).Where(o => o.From == ZoneType.Battlefield).Select(o => o.Card).FirstOrDefault();
            if (lost == null) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, c.Controller, c.Controller, $"an artifact card. You pay for what it costs more than {lost.ManaValue}", o => o.Effective.HasType("Artifact"), 1, found)) yield return request;
            foreach (var card in found)
            {
                var price = card.ManaValue - lost.ManaValue;
                var payment = new Outcome { IsSuccess = price <= 0 };
                var cost = Cost.OfMana($"{{{Math.Max(0, price)}}}");
                if (price > 0 && c.Game.CouldPay(c.ControllerId, cost, c.Source)) foreach (var request in c.Game.Pay(c.ControllerId, cost, $"Pay {{{price}}} to put {card.Name} onto the battlefield?", c.Source, payment)) yield return request;
                if (payment.IsSuccess) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                else c.Game.MoveCard(card.InstanceId, ZoneType.Graveyard);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>Auras and Equipment enter attached to creatures. What cannot be attached to any stays where it is, except Equipment.</summary>
        /// <param name="c">The effect.</param>
        /// <param name="cards">What enters.</param>
        /// <param name="only">The creature that they are attached to, or null when the player chooses for each of them.</param>
        public static IEnumerable<ChoiceRequest> PutOnCreatures(EffectContext c, IReadOnlyList<CardInstance> cards, CardInstance only)
        {
            var hosts = new Dictionary<CardInstance, CardInstance>();
            foreach (var card in cards)
            {
                var options = (only != null ? new[] { only } : c.State.Battlefield.Where(o => o.IsCreature)).Where(o => o.IsCreature && SceneScripts.CanBeAttached(card, o, c)).ToList();
                if (options.Count == 0) continue;
                if (options.Count == 1)
                {
                    hosts[card] = options[0];
                    continue;
                }
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creature does {card.Name} enchant?", options, "Attach it to {0}");
                yield return ask;
                hosts[card] = c.State.GetCard(ask.CardId.Value);
            }
            foreach (var pair in hosts) foreach (var request in SceneScripts.PutAttached(c, new[] { pair.Key }, new CardSet("that creature", _ => new[] { pair.Value }))) yield return request;
        }

        /// <summary>"Put a land card from their graveyard onto the battlefield tapped under your control."</summary>
        public static IEnumerable<ChoiceRequest> TakeLandFrom(EffectContext c, PlayerSet who)
        {
            c.Selected.Clear();
            var lands = who.Find(c).SelectMany(o => o.Graveyard).Where(o => o.Face.IsLand).ToList();
            if (lands.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which land do you put onto the battlefield tapped?", lands, "Take {0}");
            yield return ask;
            foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, true)) yield return request;
            if (c.State.GetCard(ask.CardId.Value).Zone == ZoneType.Battlefield) c.Selected.Add(ask.CardId.Value);
        }

        /// <summary>For Luck Bobblehead.</summary>
        public static IEnumerable<ChoiceRequest> LuckBobblehead(EffectContext c)
        {
            var count = c.Controller.Battlefield.Count(o => o.Effective.HasType("Bobblehead"));
            if (count == 0) yield break;
            foreach (var request in new RollDice(count, 6).Run(c)) yield return request;
            var results = c.DieResults.ToList();
            var treasures = results.Count(o => o % 2 == 0);
            if (treasures > 0) foreach (var request in new CreateToken(Tokens.FindArtifact("Treasure"), treasures) { IsTapped = true }.Run(c)) yield return request;
            if (results.Count(o => o == 6) == 7) c.Game.WinGame(c.ControllerId, c.Source.Name);
        }

        /// <summary>For Olórin's Searing Light.</summary>
        public static IEnumerable<ChoiceRequest> SearingLight(EffectContext c, Condition alsoHurts)
        {
            var chosen = new List<CardInstance>();
            foreach (var player in PlayerSet.Opponents.Find(c).ToList())
            {
                var creatures = player.Battlefield.Where(o => o.IsCreature).ToList();
                if (creatures.Count == 0) continue;
                var strongest = creatures.Where(o => o.Power == creatures.Max(x => x.Power)).ToList();
                if (strongest.Count == 1)
                {
                    chosen.Add(strongest[0]);
                    continue;
                }
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: which of your strongest creatures do you exile?", strongest, "Exile {0}");
                yield return ask;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            var before = chosen.Select(o => (o.ControllerId, o.Power)).ToList();
            c.Game.MoveCards(chosen.Select(o => o.InstanceId).ToList(), ZoneType.Exile);
            if (!alsoHurts.IsMet(c)) yield break;
            c.Game.DealDamage(c.Source.InstanceId, before.Select(o => (GameTarget.Player(o.ControllerId), o.Power)).ToList());
        }

        /// <summary>For Gilraen: a creature that comes back at once, or at the end of the turn with counters on it.</summary>
        public static IEnumerable<ChoiceRequest> ReturnNowOrLater(EffectContext c, CardSet cards, IReadOnlyList<string> counters)
        {
            var card = cards.Find(c).FirstOrDefault();
            if (card == null) yield break;
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            if (card.Zone != ZoneType.Exile || card.IsToken) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: return {card.Name} now? Otherwise it returns at the end of the turn with {string.Join(" and ", counters.Select(o => $"a {o} counter"))}.", card.InstanceId, "Return it now", "Return it later");
            yield return ask;
            if (ask.IsYes)
            {
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false)) yield return request;
                yield break;
            }
            var zoneChanges = card.ZoneChangeCount;
            foreach (var request in new SetUpTrigger($"Return {card.Name} to the battlefield with counters on it.", new TriggerCondition(TriggerType.EndStep), new Script(x => Return(x))).Run(c)) yield return request;

            IEnumerable<ChoiceRequest> Return(EffectContext x)
            {
                if (card.Zone != ZoneType.Exile || card.ZoneChangeCount != zoneChanges) yield break;
                foreach (var request in x.Game.PutOntoBattlefield(card.InstanceId, card.OwnerId, false)) yield return request;
                if (card.Zone == ZoneType.Battlefield) foreach (var type in counters) x.Game.AddCounters(card.InstanceId, type, 1);
            }
        }

        /// <summary>"Move one or more counters from ~ onto target permanent."</summary>
        public static IEnumerable<ChoiceRequest> MoveSomeCounters(EffectContext c, CardSet to)
        {
            var host = to.Find(c).FirstOrDefault(o => o.Zone == ZoneType.Battlefield);
            var moved = 0;
            while (host != null && c.IsSourceStillThere)
            {
                var kinds = c.Source.Counters.Where(o => o.Value > 0 && c.Game.CanGetCounters(host.InstanceId, o.Key)).Select(o => o.Key).ToList();
                if (kinds.Count == 0) yield break;
                var options = kinds.Select((k, i) => new ChoiceOption($"Move a {k} counter", value: i)).ToList();
                if (moved > 0) options.Add(new ChoiceOption("Nothing more", value: -1));
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which counter do you move onto {host.Name}?", options, host.InstanceId);
                yield return ask;
                if (ask.Value < 0) yield break;
                if (c.Game.MoveCounters(c.Source.InstanceId, host.InstanceId, kinds[ask.Value]) == 0) yield break;
                moved++;
            }
        }

        /// <summary>For Perplexing Chimera. Whoever controls the ability decides, also when somebody else has the creature by now (ruling).</summary>
        public static IEnumerable<ChoiceRequest> TradeWithSpell(EffectContext c)
        {
            var item = c.Trigger?.Item;
            if (item == null || !c.IsSourceStillThere || !CanTrade(c, item, c.Source)) yield break;
            var (one, other) = (c.State.GetPlayer(item.ControllerId).Name, c.State.GetPlayer(c.Source.ControllerId).Name);
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, c.Source.ControllerId == c.ControllerId ? $"{c.Source.Name}: give {c.Source.Name} to {one} and take control of {item.Name}?"
                : $"{c.Source.Name}: give {c.Source.Name} to {one} and {item.Name} to {other}?", item.SourceCardId, "Exchange", "Don't");
            yield return ask;
            if (!ask.IsYes) yield break;
            Trade(c, item, c.Source);
            foreach (var request in c.Game.ChooseNewTargets(item, c.ControllerId)) yield return request;
        }

        /// <summary>Both have to be there, and two different players have to control them (701.12a, 701.12b).</summary>
        public static bool CanTrade(EffectContext c, StackItem spell, CardInstance permanent) =>
            spell != null && c.State.Stack.Contains(spell) && permanent?.Zone == ZoneType.Battlefield && permanent.ControllerId != spell.ControllerId;

        /// <summary>Exchanges control of a spell and a permanent. Each part lasts for itself.</summary>
        public static void Trade(EffectContext c, StackItem spell, CardInstance permanent)
        {
            var (one, other) = (spell.ControllerId, permanent.ControllerId);
            c.Game.GiveSpell(spell, other);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { permanent }, new Modification(), Duration.Permanent, c.ControllerId) { NewControllerId = one });
        }

        /// <summary>For Radiant Lotus.</summary>
        public static IEnumerable<ChoiceRequest> GiveColor(EffectContext c, PlayerSet who, int count)
        {
            var colors = new[] { ("White", ManaType.W), ("Blue", ManaType.U), ("Black", ManaType.B), ("Red", ManaType.R), ("Green", ManaType.G) };
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: choose a color.", colors.Select((o, i) => new ChoiceOption(o.Item1, value: i)), c.Source.InstanceId);
            yield return ask;
            foreach (var player in who.Find(c).ToList()) if (count > 0) c.Game.AddMana(player.PlayerId, Enumerable.Repeat(colors[ask.Value].Item2, count).ToArray());
        }
        /// <summary>"You may turn a permanent you control face up."</summary>
        public static IEnumerable<ChoiceRequest> TurnOneUp(EffectContext c, IReadOnlyList<CardInstance> cards)
        {
            if (cards.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: Turn a permanent face up?", cards, "Turn up {0}", "Turn up nothing");
            yield return ask;
            if (ask.CardId is int id) foreach (var request in c.Game.TurnFaceUp(id)) yield return request;
        }

        /// <summary>"Reveal target face-down permanent. If it's a creature card, you may turn it face up."</summary>
        public static IEnumerable<ChoiceRequest> RevealAndTurnUp(EffectContext c, CardSet cards)
        {
            var card = cards.Find(c).FirstOrDefault(o => o.IsFaceDown);
            if (card == null) yield break;
            c.Game.Write($"{c.Source.Name} reveals {card.Definition.Name}.");
            if (!card.GetFace(0).HasType("Creature")) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: Turn {card.Definition.Name} face up?", card.InstanceId, "Turn it face up", "Leave it face down");
            yield return ask;
            if (ask.IsYes) foreach (var request in c.Game.TurnFaceUp(card.InstanceId)) yield return request;
        }

        /// <summary>"Sacrifice X Zombies, then reveal cards until you reveal that many Zombie creature cards. Put them onto the battlefield."</summary>
        public static IEnumerable<ChoiceRequest> ReplaceAll(EffectContext c, string type)
        {
            var before = c.State.History.Count;
            var filter = new CardFilter(type) { Side = Side.You, Where = (card, _) => card.Effective.HasType(type) && card.CanBeSacrificed };
            var count = Math.Min(c.X, filter.FindIn(ZoneType.Battlefield, c).Count());
            if (count == 0) yield break;
            var chosen = new List<int>();
            while (chosen.Count < count)
            {
                var options = filter.FindIn(ZoneType.Battlefield, c).Where(o => !chosen.Contains(o.InstanceId)).ToList();
                if (options.Count == 0) break;
                if (options.Count <= count - chosen.Count)
                {
                    chosen.AddRange(options.Select(o => o.InstanceId));
                    break;
                }
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: Sacrifice {count - chosen.Count} more.", options, "Sacrifice {0}", null);
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            c.Game.Sacrifice(chosen);
            if (c.State.IsMoveOpen) yield return null;
            var sacrificed = c.State.History.Skip(before).Count(e => e.Type == TriggerType.Sacrificed && chosen.Contains(e.Card.InstanceId));
            var (found, rest) = (new List<int>(), new List<int>());
            foreach (var card in c.Controller.Library.ToList())
            {
                if (found.Count == sacrificed) break;
                (card.Effective.HasType(type) && card.Effective.HasType("Creature") ? found : rest).Add(card.InstanceId);
            }
            if (found.Count + rest.Count > 0) c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", found.Concat(rest).Select(id => c.State.GetCard(id).Name))}.");
            foreach (var request in c.Game.PutOntoBattlefieldTogether(found, _ => c.ControllerId, false)) yield return request;
            CardOrders.PutOnBottomAtRandom(c, rest.Select(c.State.GetCard));
        }

        /// <summary>Disorienting Choice: every controller may exile what was chosen, and what stays brings you a land.</summary>
        public static IEnumerable<ChoiceRequest> DisorientingChoice(EffectContext c, int count)
        {
            var chosen = Enumerable.Range(0, count).SelectMany(i => CardSet.Target(i).Find(c)).ToList();
            var gone = new List<int>();
            foreach (var card in chosen)
            {
                var ask = ChoiceRequest.YesOrNo(card.ControllerId, $"{c.Source.Name}: Exile {card.Name}? Otherwise {c.Controller.Name} gets a land.", card.InstanceId, "Exile it", "Keep it");
                yield return ask;
                if (ask.IsYes) gone.Add(card.InstanceId);
            }
            var (left, zoneChanges) = (chosen.Where(o => !gone.Contains(o.InstanceId)).ToList(), chosen.ToDictionary(o => o, o => o.ZoneChangeCount));
            c.Game.MoveCards(gone, ZoneType.Exile);
            var still = chosen.Count(o => o.Zone == ZoneType.Battlefield && o.ZoneChangeCount == zoneChanges[o]);
            if (still == 0) yield break;
            foreach (var request in new SearchLibrary(new CardFilter("land card", "Land"), Enumerable.Repeat(ZoneType.Battlefield, still).ToArray()) { IsTapped = true }.Run(c)) yield return request;
        }

        /// <summary>Green Sun's Twilight: the best creature and land of the top cards, onto the battlefield if X is 5 or more.</summary>
        public static IEnumerable<ChoiceRequest> GreenSunsTwilight(EffectContext c)
        {
            var top = c.Controller.Library.Take(c.X + 1).ToList();
            if (top.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", top.Select(o => o.Name))}.");
            var chosen = new List<CardInstance>();
            foreach (var type in new[] { "Creature", "Land" })
            {
                var options = top.Where(o => !chosen.Contains(o) && o.Effective.HasType(type)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: Take a {type.ToLowerInvariant()} card.", options, "Take {0}", "Take none").Showing(top, o => chosen.Contains(o) ? "taken" : null);
                yield return ask;
                if (ask.CardId is int id) chosen.Add(c.State.GetCard(id));
            }
            var ids = chosen.Select(o => o.InstanceId).ToList();
            var toBattlefield = false;
            if (c.X >= 5 && ids.Count > 0)
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: Where do the chosen cards go?", c.Source.InstanceId, "Onto the battlefield", "Into your hand");
                yield return ask;
                toBattlefield = ask.IsYes;
            }
            if (toBattlefield) foreach (var request in c.Game.PutOntoBattlefieldTogether(ids, _ => c.ControllerId, false)) yield return request;
            else c.Game.MoveCards(ids, ZoneType.Hand);
            CardOrders.PutOnBottomAtRandom(c, top.Where(o => !chosen.Contains(o)));
        }

        /// <summary>For prowl: a creature that shares a type with this card dealt combat damage to a player this turn.</summary>
        public static bool HasHitWithTypeOf(EffectContext c) => c.State.History.Any(e => e.Type == TriggerType.DealsCombatDamage && !e.IsAllDamage && e.PlayerId != null &&
            (e.Snapshot?.ControllerId ?? e.Card.ControllerId) == c.ControllerId && LibraryPiles.Share(c.Source.Effective, e.Snapshot?.Looks ?? e.Card.Effective, "creature type"));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the texts in OracleParser.SeldomOffers.cs do.</summary>
    internal static class SeldomOffer
    {
        /// <summary>What happens to a card that was chosen from a hand that only you look at.</summary>
        public enum FromHand { Discard, Bottom, ExileWhileHere, ExileTaxed }

        private static IReadOnlyList<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();

        private static string Names(IEnumerable<CardInstance> cards) => string.Join(", ", cards.Select(o => o.Name).DefaultIfEmpty("nothing"));

        private static ChoiceRequest Ask(EffectContext c, string question, IEnumerable<CardInstance> options, string label, string none = null) =>
            ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: {question}", options, label, none);

        private static ChoiceRequest AskWhether(EffectContext c, string question, string yes = "Yes", string no = "No") =>
            ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: {question}", c.Source.InstanceId, yes, no);

        public static bool ShareCreatureType(CardInstance one, CardInstance other) => Subtypes.ShareCreatureType(one.Effective, other.Effective);

        // ---------------------------------------------------------------- Rooms, combat and damage

        /// <summary>The names of all halves of a player's Rooms that are unlocked.</summary>
        public static IEnumerable<string> FindOpenDoors(PlayerState player) =>
            player.Battlefield.Where(o => o.IsRoom).SelectMany(o => Enumerable.Range(0, 2).Where(o.IsUnlocked).Select(half => o.Doors[half].Name));

        /// <summary>For Lavalanche: a player or planeswalker, and all creatures of that player or of the planeswalker's controller.</summary>
        public static void Sweep(EffectContext c, GameTarget target, int amount)
        {
            if (amount <= 0 || target.IsNone) return;
            var playerId = target.PlayerId ?? c.State.GetCard(target.CardId.Value).ControllerId;
            c.Game.DealDamage(c.Source.InstanceId, new[] { target }.Concat(c.State.GetPlayer(playerId).Battlefield.Where(o => o.IsCreature && o.InstanceId != target.CardId).Select(o => GameTarget.Card(o.InstanceId))).ToList(), amount);
        }

        /// <summary>For Nuka-Nuke Launcher.</summary>
        public static void Irradiate(EffectContext c)
        {
            if (!(c.Trigger?.PlayerId is int id)) return;
            var (state, victim) = (c.State, c.State.GetPlayer(id));
            var last = victim.TurnsTaken + 1;
            bool IsOver() => victim.TurnsTaken > last || (victim.TurnsTaken == last && state.ActivePlayerId != id);
            var when = new TriggerCondition(TriggerType.CastSpell) { Player = Side.Any, Fits = (happened, _) => happened.PlayerId == id && !IsOver() };
            var text = $"{state.GetPlayer(id).Name} gets two rad counters whenever they cast a spell.";
            c.Game.AddDelayedTrigger(new DelayedTrigger
            {
                Ability = new TriggeredAbility(text, when, new Mode(text, new Act(x => x.Game.AddPlayerCounters(id, CounterType.Rad, 2)))),
                Source = c.Source, SourceSnapshot = c.IsSourceStillThere ? new CardSnapshot(c.Source) : c.Item.SourceSnapshot, ControllerId = c.ControllerId,
                Memory = new EffectMemory(c), IsRepeated = true
            });
        }

        /// <summary>For Mana Clash. The limit is only there so that it ends in any case.</summary>
        public static IEnumerable<ChoiceRequest> ClashOfCoins(EffectContext c, PlayerSet who)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState other)) yield break;
            for (var round = 0; round < 100; round++)
            {
                var coins = new[] { new Coin(c.Controller), new Coin(other) };
                foreach (var request in new CoinFlips(c, isCalled: false).Flip(coins)) yield return request;
                var tails = coins.Where(o => !o.IsGood).Select(o => o.Player).ToList();
                if (tails.Count == 0) yield break;
                c.Game.DealDamage(c.Source.InstanceId, tails.Select(p => GameTarget.Player(p.PlayerId)).ToList(), 1);
                if (c.State.IsMoveOpen) yield return null;
            }
        }

        public static void Protect(EffectContext c) => c.Game.AddContinuousEffect(new ContinuousEffect(c.Controller.Battlefield.Where(o => o.IsCreature && o.Power == c.ChosenNumber).ToList(),
            new Modification { Keywords = new[] { Keyword.Indestructible } }, Duration.EndOfTurn, c.ControllerId));

        // ---------------------------------------------------------------- Casting

        /// <summary>For Mosswood Dreadknight: only the Adventure can be cast.</summary>
        public static void AllowAdventure(EffectContext c)
        {
            var card = c.Source;
            if (card.Zone != ZoneType.Graveyard || card.ZoneChangeCount != c.Remember(card).ZoneChangeCount + 1) return;
            c.Game.AllowPlaying(new PlayPermission
            {
                PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = false, Duration = Duration.UntilEndOfYourNextTurn, OnlyType = "Adventure"
            });
        }

        /// <summary>For Kiora, Sovereign of the Deep.</summary>
        public static IEnumerable<ChoiceRequest> CastFromDepths(EffectContext c)
        {
            if (!(c.Trigger?.Card is CardInstance spell)) yield break;
            var x = c.Remember(spell).ManaValue;
            var cards = c.Controller.Library.Take(x).ToList();
            c.Game.LookAt(c.ControllerId, cards);
            foreach (var request in new CastNow(new CardSet("those cards", _ => cards.Where(o => o.Zone == ZoneType.Library))) { MaximumManaValue = x - 1 }.Run(c)) yield return request;
            PutOnBottom(c, cards);
        }

        private static void PutOnBottom(EffectContext c, IEnumerable<CardInstance> cards) => CardOrders.PutOnBottomAtRandom(c, cards.Where(o => o.Zone == ZoneType.Library));

        /// <summary>For Amped Raptor.</summary>
        public static IEnumerable<ChoiceRequest> CastForEnergy(EffectContext c)
        {
            var seen = new List<CardInstance>();
            foreach (var card in c.Controller.Library)
            {
                seen.Add(card);
                if (!card.Face.IsLand) break;
            }
            c.Game.MoveCards(Ids(seen), ZoneType.Exile);
            var last = seen.LastOrDefault();
            if (last == null || last.Zone != ZoneType.Exile || last.Face.IsLand) yield break;
            var permission = new PlayPermission { PlayerId = c.ControllerId, CardId = last.InstanceId, ZoneChanges = last.ZoneChangeCount, PaysEnergyInstead = true, IsAnyTime = true, ForLands = false };
            foreach (var request in OfferForValue(c, last, permission, "energy")) yield return request;
        }

        /// <summary>Asks about a spell that costs as much of something as its mana value is. A card with two sides has two of them.</summary>
        private static IEnumerable<ChoiceRequest> OfferForValue(EffectContext c, CardInstance card, PlayPermission permission, string of)
        {
            var sides = c.Game.FindSidesToCast(c.ControllerId, card.InstanceId, permission, null);
            if (sides.Count == 0) yield break;
            var prices = string.Join(" or ", sides.Select(i => $"{card.NameSide(i)} for {card.GetFace(i).ManaCost?.ManaValue ?? 0} {of}"));
            var ask = AskWhether(c, $"cast {prices}?", "Cast it", "Don't cast it").Showing(new[] { card });
            yield return ask;
            if (ask.IsYes) foreach (var request in c.Game.Cast(c.ControllerId, card.InstanceId, permission, null, new Outcome())) yield return request;
        }

        /// <summary>"You may cast that card by paying life equal to the spell's mana value rather than paying its mana cost."</summary>
        public static IEnumerable<ChoiceRequest> CastForLife(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                var permission = new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, PaysLifeInstead = true, IsAnyTime = true, ForLands = false };
                foreach (var request in OfferForValue(c, card, permission, "life")) yield return request;
            }
        }

        /// <summary>For Baral and Kari Zev.</summary>
        /// <param name="otherwise">What happens if no spell was cast, or null.</param>
        public static IEnumerable<ChoiceRequest> CastLesser(EffectContext c, Effect otherwise)
        {
            if (!(c.Trigger?.Card is CardInstance spell)) yield break;
            var before = c.Remember(spell);
            var types = new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Planeswalker", "Sorcery" }.Where(before.Looks.HasType).ToList();
            var spells = new CardFilter("spells that share a card type with it") { AnyOf = types.ToArray() };
            var hand = c.Controller.Hand.ToList();
            foreach (var request in new CastNow(new CardSet("cards in your hand", _ => hand.Where(o => o.Zone == ZoneType.Hand)), spells) { MaximumManaValue = before.ManaValue - 1 }.Run(c)) yield return request;
            if (otherwise != null && hand.All(o => o.Zone == ZoneType.Hand)) foreach (var request in otherwise.Run(c)) yield return request;
        }

        /// <summary>For Panoptic Mirror.</summary>
        public static IEnumerable<ChoiceRequest> CopyImprinted(EffectContext c)
        {
            var cards = CardSet.ExiledWithSource.Find(c);
            if (cards.Count == 0) yield break;
            var ask = Ask(c, "which card do you copy?", cards, "Copy {0}", "None");
            yield return ask;
            if (ask.CardId is int id) foreach (var request in StapleScripts.CastCopies(c, new[] { c.State.GetCard(id) })) yield return request;
        }

        /// <summary>For The Ruinous Powers.</summary>
        public static void PlayWithPain(EffectContext c, CardSet cards)
        {
            foreach (var card in cards.Find(c).ToList())
            {
                c.Game.AllowPlaying(new PlayPermission { PlayerId = c.ControllerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, Spends = ManaUse.AnyColor, Duration = Duration.EndOfTurn });
                var changes = card.ZoneChangeCount;
                var when = new TriggerCondition(TriggerType.CastSpell) { Player = Side.You, Fits = (happened, _) => happened.Card == card && card.ZoneChangeCount == changes + 1 };
                foreach (var _ in new SetUpTrigger("When you cast a spell this way, its owner loses life equal to its mana value.", when, new Act(x => x.Game.ChangeLife(card.OwnerId, -x.Remember(card).ManaValue))) { IsOnlyThisTurn = true }.Run(c)) { }
            }
        }

        // ---------------------------------------------------------------- Hands

        /// <summary>Only the controller looks at the cards, so the others learn nothing but what becomes of one.</summary>
        public static IEnumerable<ChoiceRequest> LookAndTake(EffectContext c, PlayerSet who, CardFilter filter, FromHand then)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            c.Game.Write(player.Hand.Count == 0 ? $"{player.Name} has no cards in hand." : $"{c.Controller.Name} looks at the hand of {player.Name}.");
            if (player.Hand.Count == 0) yield break;
            c.Game.LookAt(c.ControllerId, player.Hand);
            var options = player.Hand.Where(o => filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, $"do you choose a card from {player.Name}'s hand?", options, "Choose {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            var card = c.State.GetCard(id);
            switch (then)
            {
                case FromHand.Discard:
                    foreach (var request in c.Game.DiscardByEffect(player.PlayerId, new[] { id })) yield return request;
                    foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
                    break;
                case FromHand.Bottom:
                    c.Game.Write($"{player.Name} reveals {card.Name}.");
                    c.Game.MoveCard(id, ZoneType.Library, toLibraryBottom: true);
                    foreach (var request in Draws.Take(c, player.PlayerId, 1)) yield return request;
                    break;
                case FromHand.ExileWhileHere:
                    // If the permanent is gone already, nothing is exiled (610.3b).
                    if (!c.IsSourceStillThere) yield break;
                    c.Game.MoveCard(id, ZoneType.Exile);
                    if (card.Zone == ZoneType.Exile) c.Game.LinkExiledCards(c.Item, new[] { id }, true);
                    break;
                default:
                    c.Game.MoveCard(id, ZoneType.Exile);
                    if (card.Zone == ZoneType.Exile)
                    {
                        c.Game.AllowPlaying(new PlayPermission
                        {
                            PlayerId = card.OwnerId, CardId = id, ZoneChanges = card.ZoneChangeCount, Duration = Duration.Permanent, Extra = new Cost { Mana = ManaCost.Parse("{2}") }
                        });
                    }
                    break;
            }
        }

        public static IEnumerable<ChoiceRequest> DiscardToReturn(EffectContext c, CardFilter filter, CardFilter buried)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, "which cards do you discard", "Discard {0}", picked => c.Controller.Hand.Where(o => filter.Matches(o, c)).Except(picked), chosen)) yield return request;
            if (chosen.Count == 0) yield break;
            foreach (var request in c.Game.DiscardByEffect(c.ControllerId, Ids(chosen))) yield return request;
            var yours = new CardFilter(buried.Text + " from your graveyard") { Where = (card, x) => card.OwnerId == x.ControllerId && buried.Matches(card, x) };
            var targets = chosen.Select(_ => new TargetSpec("target " + yours.Text, yours, ZoneType.Graveyard) { IsOptional = true, CanStop = true, IsDistinct = true }).ToArray();
            var text = $"When you do, return up to {chosen.Count} target cards from your graveyard to your hand.";
            var all = new CardSet("those cards", x => Enumerable.Range(0, targets.Length).SelectMany(i => CardSet.Target(i).Find(x)));
            foreach (var request in new WhenYouDo(text, new Mode(text, new ReturnToHand(all), targets)).Run(c)) yield return request;
        }

        /// <summary>For Eumidian Wastewaker.</summary>
        public static IEnumerable<ChoiceRequest> Waste(EffectContext c)
        {
            var defender = c.State.Combat?.Attackers.FirstOrDefault(a => a.CardId == c.Source.InstanceId)?.DefendingPlayerId ?? c.Trigger?.DoneTo;
            var players = c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(p => p.PlayerId == c.ControllerId || p.PlayerId == defender).ToList();
            var chosen = new List<(PlayerState Player, CardInstance Card)>();
            foreach (var player in players)
            {
                var options = player.Hand.Where(_ => !c.State.IsKeptFrom(player, "discard")).Concat(player.Battlefield.Where(o => o.CanBeSacrificed)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: discard a card or sacrifice a permanent.", options, "{0}");
                yield return ask;
                chosen.Add((player, c.State.GetCard(ask.CardId.Value)));
            }
            var before = chosen.ToDictionary(o => o.Card.InstanceId, o => o.Card.ZoneChangeCount);
            foreach (var (player, card) in chosen.Where(o => o.Card.Zone == ZoneType.Hand)) foreach (var request in c.Game.DiscardByEffect(player.PlayerId, new[] { card.InstanceId })) yield return request;
            c.Game.Sacrifice(Ids(chosen.Select(o => o.Card).Where(o => o.Zone == ZoneType.Battlefield)));
            if (c.State.IsMoveOpen) yield return null;
            var lands = chosen.Count(o => !o.Card.IsToken && o.Card.Zone == ZoneType.Graveyard && o.Card.ZoneChangeCount == before[o.Card.InstanceId] + 1 && o.Card.Face.IsLand);
            foreach (var request in Draws.Take(c, c.ControllerId, lands)) yield return request;
        }

        // ---------------------------------------------------------------- What was milled or lies in a graveyard

        /// <summary>One card of each kind from among those that were milled.</summary>
        public static IEnumerable<ChoiceRequest> TakeEach(EffectContext c, IReadOnlyList<CardFilter> kinds, bool toHand)
        {
            var (milled, taken) = (c.FindSelected(), new List<CardInstance>());
            foreach (var kind in kinds)
            {
                var options = milled.Where(o => kind.Matches(o, c)).Except(taken).ToList();
                if (options.Count == 0) continue;
                var ask = Ask(c, $"which {kind.Text} do you put {(toHand ? "into your hand" : "onto the battlefield")}?", options, "Take {0}", "None");
                yield return ask;
                if (ask.CardId is int id) taken.Add(c.State.GetCard(id));
            }
            if (toHand) c.Game.MoveCards(Ids(taken), ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(taken), _ => c.ControllerId, false)) yield return request;
        }

        /// <summary>For Shadow Kin.</summary>
        public static IEnumerable<ChoiceRequest> BecomeMilled(EffectContext c)
        {
            var options = c.FindSelected().Where(o => o.Face.HasType("Creature")).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which creature card do you exile, to become a copy of it?", options, "Exile {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCard(id, ZoneType.Exile);
            var card = c.State.GetCard(id);
            if (card.Zone != ZoneType.Exile) yield break;
            var changes = new CopyChanges();
            changes.Abilities.Triggers.Add((TriggeredAbility)c.Item.Ability);
            foreach (var request in new BecomeCopy(CardSet.Source, new CardSet("that card", _ => new[] { card }), changes, false).Run(c)) yield return request;
        }

        /// <summary>For Winter, Cynical Opportunist.</summary>
        public static IEnumerable<ChoiceRequest> ExileForDelirium(EffectContext c, int types, string counter)
        {
            var kinds = new[] { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };
            int Count(IEnumerable<CardInstance> cards) => kinds.Count(t => cards.Any(o => o.Face.HasType(t)));
            if (Count(c.Controller.Graveyard) < types) yield break;
            var ask = AskWhether(c, $"exile cards with {types} or more card types among them from your graveyard, to put one of them onto the battlefield?", "Exile cards", "Don't");
            yield return ask;
            if (!ask.IsYes) yield break;
            var chosen = new List<CardInstance>();
            while (true)
            {
                var isEnough = Count(chosen) >= types && chosen.Any(o => o.Face.IsPermanent);
                var options = c.Controller.Graveyard.Except(chosen).ToList();
                if (options.Count == 0) break;
                var pick = Ask(c, $"which card do you exile? {Count(chosen)} card types so far.", options, "Exile {0}", isEnough ? "No more cards" : null);
                yield return pick;
                if (!(pick.CardId is int id)) break;
                chosen.Add(c.State.GetCard(id));
            }
            c.Game.MoveCards(Ids(chosen), ZoneType.Exile);
            if (Count(chosen) < types) yield break;
            var permanents = chosen.Where(o => o.Zone == ZoneType.Exile && o.Face.IsPermanent).ToList();
            if (permanents.Count == 0) yield break;
            var put = Ask(c, "which card do you put onto the battlefield?", permanents, "{0}");
            yield return put;
            var card = c.State.GetCard(put.CardId.Value);
            foreach (var request in EnterWith.Create(new MoveToZone(new CardSet("it", _ => new[] { card }), ZoneType.Battlefield) { UnderYourControl = true }, counter, 1).Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> ExileItself(EffectContext c, Effect then)
        {
            var card = c.Source;
            if (card.Zone != ZoneType.Graveyard || !c.IsSourceStillThere) yield break;
            var ask = AskWhether(c, "exile it from your graveyard?", "Exile it", "Leave it");
            yield return ask;
            if (!ask.IsYes) yield break;
            c.Game.MoveCard(card.InstanceId, ZoneType.Exile);
            if (card.Zone == ZoneType.Exile) foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Dragon's Approach. The spell itself is still on the stack.</summary>
        public static IEnumerable<ChoiceRequest> ExileNamesakes(EffectContext c, string name, int count, Effect then)
        {
            var others = c.Controller.Graveyard.Where(o => o.IsNamed(name)).Take(count).ToList();
            if (others.Count < count || c.Source.Zone != ZoneType.Stack) yield break;
            var ask = AskWhether(c, $"exile this spell and {count} cards named {name} from your graveyard?", "Exile them", "Don't");
            yield return ask;
            if (!ask.IsYes) yield break;
            foreach (var request in new ExilePermanent(CardSet.Source).Run(c)) yield return request;
            c.Game.MoveCards(Ids(others), ZoneType.Exile);
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>X is what the player chooses, and the cards may be worth more. (701.59)</summary>
        public static IEnumerable<ChoiceRequest> CollectEvidence(EffectContext c, Effect then)
        {
            var most = c.Controller.Graveyard.Sum(o => o.ManaValue);
            if (most <= 0) yield break;
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: collect evidence X? The cards in your graveyard have a total mana value of {most}.",
                Enumerable.Range(0, most + 1).Select(n => new ChoiceOption(n == 0 ? "Don't collect evidence" : n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            if (ask.Value <= 0) yield break;
            var left = ask.Value;
            var chosen = new List<CardInstance>();
            while (left > 0)
            {
                var pick = Ask(c, $"which card do you exile as evidence? {left} to go.", c.Controller.Graveyard.Except(chosen).Where(o => o.ManaValue > 0).ToList(), "Exile {0}");
                yield return pick;
                chosen.Add(c.State.GetCard(pick.CardId.Value));
                left -= chosen[chosen.Count - 1].ManaValue;
            }
            c.Game.MoveCards(Ids(chosen), ZoneType.Exile);
            c.ChosenNumber = ask.Value;
            foreach (var request in then.Run(c)) yield return request;
        }

        // ---------------------------------------------------------------- Permanents

        public static IEnumerable<ChoiceRequest> SacrificeSome(EffectContext c, CardFilter filter, int most, Effect then)
        {
            var chosen = new List<CardInstance>();
            foreach (var request in SeldomPlays.PickAny(c, c.ControllerId, $"which {Wording.Several(filter.Text)} do you sacrifice", "Sacrifice {0}", picked => c.Controller.Battlefield.Where(o => o.CanBeSacrificed && filter.Matches(o, c)).Except(picked), chosen, most)) yield return request;
            if (chosen.Count == 0) yield break;
            c.Game.Sacrifice(Ids(chosen));
            if (c.State.IsMoveOpen) yield return null;
            var many = chosen.Count(o => o.Zone != ZoneType.Battlefield);
            if (many == 0) yield break;
            c.LastAmount = many;
            var text = $"When you do, each opponent sacrifices {many} creatures of their choice.";
            foreach (var request in new WhenYouDo(text, new Mode(text, new Sequence(new Act(x => x.LastAmount = many), then))).Run(c)) yield return request;
        }

        /// <summary>For Suppression Ray.</summary>
        public static IEnumerable<ChoiceRequest> Suppress(EffectContext c, PlayerSet who)
        {
            var tapped = who.Find(c).SelectMany(p => p.Battlefield).Where(o => o.IsCreature && !o.IsTapped).ToList();
            foreach (var card in tapped) c.Game.SetTapped(card.InstanceId, true);
            tapped.RemoveAll(o => !o.IsTapped);
            foreach (var request in SeldomScripts.PayEnergy(c, null, 0, new Script(Stun), false)) yield return request;

            IEnumerable<ChoiceRequest> Stun(EffectContext x)
            {
                var chosen = new List<CardInstance>();
                foreach (var request in SeldomPlays.PickAny(x, x.ControllerId, "which creatures get a stun counter", "Stun {0}", picked => tapped.Except(picked), chosen, x.ChosenNumber)) yield return request;
                x.Game.PutTogether(() => { foreach (var card in chosen) x.Game.AddCounters(card.InstanceId, "stun", 1); });
            }
        }

        public static IEnumerable<ChoiceRequest> RemoveFromTwo(EffectContext c, string type, Effect then)
        {
            List<CardInstance> Find() => c.Controller.Battlefield.Where(o => o.IsCreature && o.GetCounters(type) > 0).ToList();
            if (Find().Count < 2) yield break;
            var ask = AskWhether(c, $"remove {Wording.AddArticle(type)} counter from each of two creatures you control?", "Remove them", "Don't");
            yield return ask;
            if (!ask.IsYes) yield break;
            var chosen = new List<CardInstance>();
            while (chosen.Count < 2)
            {
                var pick = Ask(c, "which creature loses a counter?", Find().Except(chosen).ToList(), "{0}");
                yield return pick;
                chosen.Add(c.State.GetCard(pick.CardId.Value));
            }
            foreach (var card in chosen) c.Game.AddCounters(card.InstanceId, type, -1);
            foreach (var request in then.Run(c)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> ReturnOneOf(EffectContext c, CardSet cards, Effect then)
        {
            var options = cards.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "do you return one of them to its owner's hand?", options, "Return {0}", "None");
            yield return ask;
            if (!(ask.CardId is int id)) yield break;
            c.Game.MoveCard(id, ZoneType.Hand);
            if (c.State.IsMoveOpen) yield return null;
            if (c.State.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>For Lucy MacLean.</summary>
        public static IEnumerable<ChoiceRequest> ShareToken(EffectContext c, PlayerSet who)
        {
            if (!(c.Trigger?.Card is CardInstance token) || !(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var created = new List<int>();
            foreach (var request in c.Game.CreateTokenCopies(player.PlayerId, new[] { c.Remember(token) }, 1, false, null, created)) yield return request;
            if (created.Count > 0 && player.PlayerId != c.ControllerId) foreach (var request in Draws.Take(c, c.ControllerId, 1)) yield return request;
        }

        /// <summary>For Timothar, Baron of Bats: the token remembers the card.</summary>
        public static IEnumerable<ChoiceRequest> TurnIntoBat(EffectContext c, CardDefinition token)
        {
            if (!(c.Trigger?.Card is CardInstance dead) || dead.Zone != ZoneType.Graveyard || dead.ZoneChangeCount != c.Remember(dead).ZoneChangeCount + 1) yield break;
            var outcome = new Outcome();
            foreach (var request in c.Game.Pay(c.ControllerId, Cost.OfMana("{1}"), $"pay {{1}} and exile {dead.Name}, for a Bat that can bring it back?", c.Source, outcome)) yield return request;
            if (!outcome.IsSuccess) yield break;
            c.Game.MoveCard(dead.InstanceId, ZoneType.Exile);
            if (dead.Zone != ZoneType.Exile) yield break;
            var changes = dead.ZoneChangeCount;
            var created = new List<int>();
            foreach (var request in c.CreateTokens(c.ControllerId, token, 1, created: created)) yield return request;
            // All Bats get it, but not what somebody else's effect creates along with them.
            var bats = created.Select(c.State.GetCard).Where(o => o.Name == token.Name).ToList();
            const string text = "When this token deals combat damage to a player, sacrifice it and return the exiled card to the battlefield tapped.";
            var back = new Script(Return);
            var ability = new CardBehavior();
            ability.Triggers.Add(new TriggeredAbility(text, new TriggerCondition(TriggerType.DealsCombatDamage, TriggerSubject.Source) { OnlyToPlayers = true }, new Mode(text, back)));
            c.Game.AddContinuousEffect(new ContinuousEffect(bats, new Modification { Abilities = ability }, Duration.Permanent, c.ControllerId));

            IEnumerable<ChoiceRequest> Return(EffectContext x)
            {
                if (x.IsSourceStillThere && x.Source.ControllerId == x.ControllerId) x.Game.Sacrifice(new[] { x.Source.InstanceId });
                if (x.State.IsMoveOpen) yield return null;
                if (dead.Zone == ZoneType.Exile && dead.ZoneChangeCount == changes) foreach (var request in x.Game.PutOntoBattlefield(dead.InstanceId, x.ControllerId, true)) yield return request;
            }
        }

        // ---------------------------------------------------------------- Returning and attaching

        /// <summary>An Aura that could not be there stays in the hand.</summary>
        public static IEnumerable<ChoiceRequest> PutAura(EffectContext c, CardSet cards)
        {
            if (!(cards.Find(c).FirstOrDefault() is CardInstance host)) yield break;
            var options = c.Controller.Hand.Where(o => o.Face.HasType("Aura") && SceneScripts.CanBeAttached(o, host, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, $"which Aura do you put onto the battlefield, attached to {host.Name}?", options, "{0}", "None");
            yield return ask;
            if (ask.CardId is int id) foreach (var request in SceneScripts.PutAttached(c, new[] { c.State.GetCard(id) }, new CardSet("it", _ => new[] { host }))) yield return request;
        }

        /// <summary>For Cryptic Gateway.</summary>
        public static IEnumerable<ChoiceRequest> PutThroughGateway(EffectContext c)
        {
            var tapped = c.Item.PaidCards.Where(o => o.Kind == CostKind.Tap).Select(o => c.Update(o.Card).Looks).ToList();
            if (tapped.Count == 0) yield break;
            var options = c.Controller.Hand.Where(o => o.Face.HasType("Creature") && tapped.All(t => Subtypes.ShareCreatureType(t, o.Effective))).ToList();
            if (options.Count == 0) yield break;
            var ask = Ask(c, "which creature card do you put onto the battlefield?", options, "{0}", "None");
            yield return ask;
            if (ask.CardId is int id) foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> ReturnOnto(EffectContext c, CardSet hosts, bool isMay)
        {
            var card = c.Source;
            if (card.Zone != ZoneType.Graveyard || !c.IsSourceStillThere || !(hosts.Find(c).FirstOrDefault() is CardInstance host) || !SceneScripts.CanBeAttached(card, host, c)) yield break;
            if (isMay)
            {
                var ask = AskWhether(c, $"return it to the battlefield attached to {host.Name}?", "Return it", "Leave it");
                yield return ask;
                if (!ask.IsYes) yield break;
            }
            foreach (var request in SceneScripts.PutAttached(c, new[] { card }, new CardSet("it", _ => new[] { host }))) yield return request;
        }

        /// <summary>For Deathmist Raptor.</summary>
        public static IEnumerable<ChoiceRequest> ReturnEitherWay(EffectContext c)
        {
            if (c.Source.Zone != ZoneType.Graveyard || !c.IsSourceStillThere) yield break;
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: return it from your graveyard to the battlefield?",
                new[] { new ChoiceOption("Face up", value: 0), new ChoiceOption("Face down", value: 1), new ChoiceOption("Leave it there", value: 2) }, c.Source.InstanceId);
            yield return ask;
            if (ask.Value == 0) foreach (var request in c.Game.PutOntoBattlefield(c.Source.InstanceId, c.ControllerId, false)) yield return request;
            if (ask.Value != 1) yield break;
            // It is not manifested, so only its megamorph cost turns it up.
            foreach (var request in c.Game.PutFaceDownAs(c.Source.InstanceId, c.ControllerId, SpecialFace.FaceDown)) yield return request;
        }

        /// <summary>For Shirei, Shizo's Caretaker.</summary>
        public static IEnumerable<ChoiceRequest> ReturnIfStillThere(EffectContext c, CardSet cards, bool isMay)
        {
            var those = cards.Find(c).Where(o => o.Zone == ZoneType.Graveyard).Select(o => (Card: o, o.ZoneChangeCount)).ToList();
            if (those.Count == 0) yield break;
            if (isMay)
            {
                var ask = AskWhether(c, $"return {Names(those.Select(o => o.Card))} at the beginning of the next end step?", "Return it", "Leave it");
                yield return ask;
                if (!ask.IsYes) yield break;
            }
            var (source, changes) = (c.Source, c.Remember(c.Source).ZoneChangeCount);
            foreach (var request in new SetUpTrigger("Return that card to the battlefield if ~ is still on the battlefield.", new TriggerCondition(TriggerType.EndStep), new Script(x =>
                source.Zone != ZoneType.Battlefield || source.ZoneChangeCount != changes ? Enumerable.Empty<ChoiceRequest>()
                    : x.Game.PutOntoBattlefieldTogether(Ids(those.Where(o => o.Card.Zone == ZoneType.Graveyard && o.Card.ZoneChangeCount == o.ZoneChangeCount).Select(o => o.Card)), _ => x.ControllerId, false))).Run(c)) yield return request;
        }

        /// <summary>For Archnemesis.</summary>
        public static IEnumerable<ChoiceRequest> AttachToPlayer(EffectContext c, PlayerSet who)
        {
            if (!c.IsSourceStillThere || !(who.Find(c).FirstOrDefault() is PlayerState player) || c.Source.AttachedToPlayerId == player.PlayerId) yield break;
            if (c.Source.Face.Behavior.Enchant?.Players == Side.Opponent && player.PlayerId == c.Source.ControllerId) yield break;
            var ask = AskWhether(c, $"attach it to {player.Name}?", "Attach it", "Leave it");
            yield return ask;
            if (ask.IsYes) c.Game.AttachToPlayer(c.Source.InstanceId, player.PlayerId);
        }

        // ---------------------------------------------------------------- Libraries

        /// <summary>Finds up to a number of cards in your library. The library is not shuffled yet.</summary>
        private static IEnumerable<ChoiceRequest> Search(EffectContext c, Func<CardInstance, bool> fits, int most, List<CardInstance> found, string what) =>
            Searching.Run(c, c.Controller, c.Controller, Wording.One(what), fits, most, found);

        public static IEnumerable<ChoiceRequest> SearchFor(EffectContext c, PlayerSet who, CardFilter filter)
        {
            if (!(who.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var ask = AskWhether(c, $"search your library for {Wording.One(filter.Text)} for {player.Name}?", "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Search(c, o => filter.Matches(o, c), 1, found, filter.Text)) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => player.PlayerId, true)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Curse of Misfortunes.</summary>
        public static IEnumerable<ChoiceRequest> SearchCurse(EffectContext c)
        {
            if (!(PlayerSet.Enchanted.Find(c).FirstOrDefault() is PlayerState player)) yield break;
            var ask = AskWhether(c, $"search your library for a Curse for {player.Name}?", "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes) yield break;
            var names = c.State.Battlefield.Where(o => o.AttachedToPlayerId == player.PlayerId && o.Effective.HasType("Curse")).SelectMany(o => o.Names).ToList();
            var found = new List<CardInstance>();
            foreach (var request in Search(c, o => o.Face.HasType("Curse") && !o.HasNameOf(names) && (o.Face.Behavior.Enchant?.Players != Side.Opponent || player.PlayerId != c.ControllerId), 1, found, "Curse")) yield return request;
            foreach (var card in found)
            {
                foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false))
                {
                    // Whom it enchants is not a choice here.
                    var there = request?.Type == ChoiceType.Player ? request.Options.FirstOrDefault(o => o.Value == player.PlayerId) : null;
                    if (there != null) request.Answer = there;
                    else yield return request;
                }
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Canoptek Wraith.</summary>
        public static IEnumerable<ChoiceRequest> Scout(EffectContext c)
        {
            if (!c.IsSourceStillThere) yield break;
            var outcome = new Outcome();
            var cost = new Cost { Mana = ManaCost.Parse("{3}"), SacrificesSource = true };
            foreach (var request in c.Game.Pay(c.ControllerId, cost, $"pay {{3}} and sacrifice it, to search for two basic lands?", c.Source, outcome)) yield return request;
            var lands = c.Controller.Battlefield.Where(o => o.Effective.HasType("Land")).ToList();
            if (!outcome.IsSuccess) yield break;
            IReadOnlyList<string> names = Array.Empty<string>();
            if (lands.Count > 0)
            {
                var ask = Ask(c, "which land do you choose?", lands.GroupBy(o => o.Name).Select(g => g.First()).ToList(), "{0}");
                yield return ask;
                names = c.State.GetCard(ask.CardId.Value).Names;
            }
            var found = new List<CardInstance>();
            foreach (var request in Search(c, o => o.Face.HasType("Basic") && o.Face.IsLand && o.HasNameOf(names), 2, found, "basic land")) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => c.ControllerId, true)) yield return request;
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Unlucky Cabbage Merchant.</summary>
        public static IEnumerable<ChoiceRequest> TradeForLand(EffectContext c)
        {
            var ask = AskWhether(c, "search your library for a basic land card, and put this on the bottom?", "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes || !Searching.IsPossible(c, c.Controller)) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Search(c, o => o.Face.HasType("Basic") && o.Face.IsLand, 1, found, "basic land")) yield return request;
            foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(found), _ => c.ControllerId, true)) yield return request;
            var owner = c.Source.OwnerId;
            if (c.IsSourceStillThere) c.Game.MoveCard(c.Source.InstanceId, ZoneType.Library, toLibraryBottom: true);
            c.Game.Shuffle(owner);
            if (owner != c.ControllerId) c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Guidelight Pathmaker.</summary>
        public static IEnumerable<ChoiceRequest> SearchAndPlace(EffectContext c, CardFilter filter, int most)
        {
            var ask = AskWhether(c, $"search your library for {Wording.One(filter.Text)}?", "Search", "Don't search");
            yield return ask;
            if (!ask.IsYes) yield break;
            var found = new List<CardInstance>();
            foreach (var request in Search(c, o => filter.Matches(o, c), 1, found, filter.Text)) yield return request;
            foreach (var card in found)
            {
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                if (card.ManaValue <= most) foreach (var request in c.Game.PutOntoBattlefield(card.InstanceId, c.ControllerId, false)) yield return request;
                else c.Game.MoveCard(card.InstanceId, ZoneType.Hand);
            }
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Whiskervale Forerunner.</summary>
        public static IEnumerable<ChoiceRequest> FindMouse(EffectContext c)
        {
            var cards = c.Controller.Library.Take(5).ToList();
            var options = cards.Where(o => o.Face.HasType("Creature") && o.ManaValue <= 3).ToList();
            c.Game.LookAt(c.ControllerId, cards);
            var ask = Ask(c, "which creature card do you reveal?", options, "Reveal {0}", "None").Showing(cards);
            yield return ask;
            if (ask.CardId is int id)
            {
                var card = c.State.GetCard(id);
                c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
                if (c.State.ActivePlayerId == c.ControllerId)
                {
                    var put = AskWhether(c, $"put {card.Name} onto the battlefield, or into your hand?", "Battlefield", "Hand").Showing(new[] { card });
                    yield return put;
                    if (put.IsYes) foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, false)) yield return request;
                }
                if (card.Zone == ZoneType.Library) c.Game.MoveCard(id, ZoneType.Hand);
            }
            PutOnBottom(c, cards);
        }

        /// <summary>The controller looks at the top card and may reveal it if it fits.</summary>
        /// <param name="otherwise">What happens when it is not revealed, if anything.</param>
        public static IEnumerable<ChoiceRequest> ShowTop(EffectContext c, CardFilter filter, Effect then, Effect otherwise = null)
        {
            if (c.Controller.Library.Count == 0) yield break;
            var card = c.Controller.Library[0];
            c.Game.LookAt(c.ControllerId, new[] { card });
            var isShown = false;
            if (filter.Matches(card, c))
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: the top card of your library is {card.Name}. Reveal it?", card.InstanceId, "Reveal it", "Keep it hidden");
                yield return ask;
                isShown = ask.IsYes;
            }
            if (isShown) c.Game.Write($"{c.Controller.Name} reveals {card.Name}.");
            else if (otherwise == null) yield break;
            foreach (var request in (isShown ? then : otherwise).Run(c)) yield return request;
        }

        /// <summary>For Demonlord Belzenlok.</summary>
        public static IEnumerable<ChoiceRequest> DigForMore(EffectContext c, int least)
        {
            var hits = 0;
            while (true)
            {
                var seen = new List<CardInstance>();
                foreach (var card in c.Controller.Library)
                {
                    seen.Add(card);
                    if (!card.Face.IsLand) break;
                }
                if (seen.Count == 0) break;
                c.Game.MoveCards(Ids(seen), ZoneType.Exile);
                var last = seen[seen.Count - 1];
                if (last.Face.IsLand || last.Zone != ZoneType.Exile) break;
                c.Game.MoveCard(last.InstanceId, ZoneType.Hand);
                if (c.State.IsMoveOpen) yield return null;
                if (last.Zone == ZoneType.Hand) hits++;
                if (last.ManaValue < least) break;
            }
            if (hits > 0) c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(c.ControllerId), hits);
        }

        /// <summary>For Audacious Reshapers.</summary>
        public static IEnumerable<ChoiceRequest> Reshape(EffectContext c, CardFilter filter)
        {
            var seen = new List<CardInstance>();
            foreach (var card in c.Controller.Library)
            {
                seen.Add(card);
                if (filter.Matches(card, c)) break;
            }
            if (seen.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {Names(seen)}.");
            var last = seen[seen.Count - 1];
            if (filter.Matches(last, c)) foreach (var request in c.Game.PutOntoBattlefield(last.InstanceId, c.ControllerId, false)) yield return request;
            PutOnBottom(c, seen);
            c.Game.DealDamage(c.Source.InstanceId, GameTarget.Player(c.ControllerId), seen.Count);
        }
    }
}

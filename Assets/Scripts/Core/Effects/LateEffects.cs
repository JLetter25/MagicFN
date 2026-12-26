using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    // What the wordings in OracleParser.LateWordings.cs do.

    /// <summary>"Gain control of target spell. You may choose new targets for it." A permanent spell then enters under the new controller.</summary>
    internal sealed class TakeSpell : Effect
    {
        private readonly Func<EffectContext, StackItem> _find;
        public TakeSpell(Func<EffectContext, StackItem> find) => _find = find;
        public bool MayChooseTargets { get; set; }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var item = _find(context);
            if (item == null || !context.State.Stack.Contains(item)) yield break;
            context.Game.GiveSpell(item, context.ControllerId);
            if (!MayChooseTargets) yield break;
            foreach (var request in context.Game.ChooseNewTargets(item, context.ControllerId)) yield return request;
        }
    }

    /// <summary>"... for as long as it has a filibuster counter on it."</summary>
    internal sealed class WhileItHasCounter : Effect
    {
        private readonly Effect _effect;
        private readonly CardSet _cards;
        private readonly string _type;

        public WhileItHasCounter(Effect effect, CardSet cards, string type)
        {
            _effect = effect;
            _cards = cards;
            _type = type;
        }

        protected override IEnumerable<ChoiceRequest> Do(EffectContext context)
        {
            var before = context.State.ContinuousEffects.ToList();
            foreach (var request in _effect.Run(context)) yield return request;
            var cards = _cards.Find(context).Select(c => (Card: c, c.ZoneChangeCount)).ToList();
            foreach (var effect in context.State.ContinuousEffects.Except(before).ToList())
            {
                effect.Duration = Duration.Permanent;
                effect.IsOver = () => cards.All(c => c.Card.ZoneChangeCount != c.ZoneChangeCount || c.Card.GetCounters(_type) == 0);
            }
        }
    }

    internal static class LateScripts
    {
        private static CardSet These(IEnumerable<CardInstance> cards)
        {
            var list = cards.ToList();
            return new CardSet("those cards", _ => list);
        }

        private static List<int> Ids(IEnumerable<CardInstance> cards) => cards.Select(o => o.InstanceId).ToList();

        // ---------------------------------------------------------------- Soulbond

        private static bool IsFree(CardInstance card) => card.Zone == ZoneType.Battlefield && card.IsCreature && card.FindPartner() == null;

        /// <summary>The creature itself entered, and may be paired with any other unpaired creature of the same player.</summary>
        public static IEnumerable<ChoiceRequest> PairThis(EffectContext c)
        {
            if (!c.IsSourceStillThere || !IsFree(c.Source) || c.Source.ControllerId != c.ControllerId) yield break;
            var options = c.Controller.Battlefield.Where(o => o != c.Source && IsFree(o)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: pair it with another creature?", options, "Pair with {0}", "Do not pair");
            yield return ask;
            if (ask.CardId != null) Pair(c, c.State.GetCard(ask.CardId.Value));
        }

        /// <summary>Another creature entered, and may be paired with this one.</summary>
        public static IEnumerable<ChoiceRequest> PairWithNew(EffectContext c)
        {
            var other = CardSet.TriggerCard.Find(c).FirstOrDefault();
            if (other == null || !c.IsSourceStillThere || !IsFree(c.Source) || !IsFree(other) || c.Source.ControllerId != c.ControllerId || other.ControllerId != c.ControllerId) yield break;
            var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: pair it with {other.Name}?", c.Source.InstanceId, "Pair them", "Do not pair");
            yield return ask;
            if (ask.IsYes) Pair(c, other);
        }

        private static void Pair(EffectContext c, CardInstance other)
        {
            c.Source.PairWith(other);
            c.Game.Write($"{c.Source.Name} is paired with {other.Name}.");
        }

        // ---------------------------------------------------------------- Libraries

        public static void TakeHalf(EffectContext c, PlayerSet who, bool isUp, bool mills)
        {
            c.Selected.Clear();
            var cards = who.Find(c).ToList().SelectMany(player =>
            {
                var count = (player.Library.Count + (isUp ? 1 : 0)) / 2;
                return Ids(player.Library.Take(mills ? c.Game.FindMillCount(player.PlayerId, count) : count));
            }).ToList();
            if (mills) c.Game.Mill(cards);
            else c.Game.MoveCards(cards, ZoneType.Exile);
            c.Selected.AddRange(cards);
        }

        /// <summary>Teferi's Puzzle Box: the hand goes to the bottom in an order of the player's choice, and as many cards come back.</summary>
        public static IEnumerable<ChoiceRequest> HandToBottom(EffectContext c, PlayerSet who)
        {
            var hands = who.Find(c).Select(player => (player.PlayerId, Cards: Ids(player.Hand).ToList())).ToList();
            c.Game.MoveCards(hands.SelectMany(h => h.Cards).ToList(), ZoneType.Library, toLibraryBottom: true);
            foreach (var (playerId, cards) in hands) foreach (var request in Draws.Take(c, playerId, cards.Count)) yield return request;
        }

        public static IEnumerable<ChoiceRequest> SearchAndExile(EffectContext c, CardFilter filter, bool isHidden)
        {
            c.Selected.Clear();
            var you = c.Controller;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, you, you, Wording.One(filter.Text), o => filter.Matches(o, c), 1, found)) yield return request;
            if (found.Count > 0)
            {
                if (isHidden) c.Game.ExileFaceDown(Ids(found), you.PlayerId);
                else c.Game.MoveCards(Ids(found), ZoneType.Exile);
                c.Selected.AddRange(Ids(found.Where(o => o.Zone == ZoneType.Exile)));
                if (c.Item != null) c.Game.LinkExiledCards(c.Item, c.Selected.ToList(), false);
            }
            c.Game.Shuffle(you.PlayerId);
        }

        /// <summary>Several cards for the hand, or for the top of the library in an order that the player chooses, but none with the name that is left out.</summary>
        public static IEnumerable<ChoiceRequest> SearchSeveral(EffectContext c, CardFilter filter, int count, bool isDifferent, bool toTop, string leftOut)
        {
            c.Selected.Clear();
            var you = c.Controller;
            var found = new List<CardInstance>();
            foreach (var request in Searching.Run(c, you, you, Wording.One(filter.Text), o => filter.Matches(o, c) && (leftOut == null || !o.IsNamed(leftOut)), count, found, isDifferent)) yield return request;
            if (found.Count > 0) c.Game.Write($"{you.Name} reveals {string.Join(", ", found.Select(o => o.Name))}.");
            if (!toTop) c.Game.MoveCards(Ids(found), ZoneType.Hand);
            c.Game.Shuffle(you.PlayerId);
            if (toTop)
            {
                var order = new List<int>();
                foreach (var request in CardOrders.Arrange(c, you, found, order)) yield return request;
                c.Game.ArrangeLibraryTop(you.PlayerId, order);
            }
            c.Selected.AddRange(Ids(found));
        }

        /// <summary>One card out of several that were just exiled, revealed or put into a graveyard.</summary>
        public static IEnumerable<ChoiceRequest> PutOneOf(EffectContext c, CardSet cards, bool toHand, bool isTapped)
        {
            var options = cards.Find(c).Where(o => toHand || o.Effective.IsPermanent).ToList();
            c.Selected.Clear();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose one of them.", options, toHand ? "Take {0}" : "Put {0} onto the battlefield");
            yield return ask;
            c.Selected.Add(ask.CardId.Value);
            if (toHand) c.Game.MoveCard(ask.CardId.Value, ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, isTapped)) yield return request;
        }

        // ---------------------------------------------------------------- The battlefield

        /// <summary>Exchanging a life total with a stat: the life changes by the difference, and the stat becomes the old life total.</summary>
        public static void SwapLife(EffectContext c, PlayerState player, bool isPower)
        {
            if (player == null || !c.IsSourceStillThere || !c.Source.IsCreature) return;
            var (life, stat) = (player.Life, isPower ? c.Source.Power : c.Source.Toughness);
            if (!NearScripts.CanLifeBecome(c, player, stat)) return;
            c.Game.ChangeLife(player.PlayerId, stat - life);
            c.Game.AddContinuousEffect(new ContinuousEffect(new[] { c.Source }, isPower ? new Modification { SetPower = life } : new Modification { SetToughness = life }, Duration.Permanent, c.ControllerId));
        }

        /// <summary>The Equipment on creatures that the player controls.</summary>
        public static List<CardInstance> FindWorn(EffectContext c) =>
            c.State.Battlefield.Where(o => o.Effective.HasType("Equipment") && o.AttachedToId is int id && c.State.GetCard(id).ControllerId == c.ControllerId && c.State.GetCard(id).IsCreature).ToList();

        /// <summary>"Unattach an Equipment from a creature you control": "that creature" is found as <see cref="CardSet.Selected"/>.</summary>
        public static IEnumerable<ChoiceRequest> UnattachOwn(EffectContext c)
        {
            c.Selected.Clear();
            var options = FindWorn(c);
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which Equipment comes off?", options, "Unattach {0}");
            yield return ask;
            c.Selected.Add(c.State.GetCard(ask.CardId.Value).AttachedToId.Value);
            c.Game.Unattach(ask.CardId.Value);
        }

        /// <summary>"Choose up to two creatures, then destroy the rest."</summary>
        public static IEnumerable<ChoiceRequest> SpareSome(EffectContext c, int count)
        {
            var spared = new List<CardInstance>();
            while (spared.Count < count)
            {
                var options = c.State.Battlefield.Where(o => o.IsCreature && !spared.Contains(o)).OrderBy(o => o.ControllerId == c.ControllerId ? 0 : 1).ToList();
                if (options.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which creatures are not destroyed ({spared.Count} of {count})?", options, "Spare {0}", "Nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                spared.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Game.Destroy(Ids(c.State.Battlefield.Where(o => o.IsCreature && !spared.Contains(o))));
        }

        public static IEnumerable<ChoiceRequest> DestroyByNumber(EffectContext c, int from, int to, bool isGreater)
        {
            var ask = new ChoiceRequest(ChoiceType.X, c.ControllerId, $"{c.Source.Name}: choose a number.", Enumerable.Range(from, to - from + 1).Select(n => new ChoiceOption(n.ToString(), value: n)), c.Source.InstanceId);
            yield return ask;
            c.Game.Write($"{c.Controller.Name} chooses {ask.Value} for {c.Source.Name}.");
            c.Game.Destroy(Ids(c.State.Battlefield.Where(o => o.IsCreature && (isGreater ? o.Power >= ask.Value : o.Power <= ask.Value))));
        }

        /// <summary>Valakut Exploration: the cards that nobody has played go to the graveyard and burn the opponents.</summary>
        public static IEnumerable<ChoiceRequest> EmptyExploration(EffectContext c)
        {
            var cards = OracleParser.FindExiledWith(c).ToList();
            c.Game.MoveCards(Ids(cards), ZoneType.Graveyard);
            if (c.State.IsMoveOpen) yield return null;
            c.Game.DealDamage(c.Source.InstanceId, PlayerSet.Opponents.Find(c).Select(o => GameTarget.Player(o.PlayerId)).ToList(), cards.Count(o => o.Zone == ZoneType.Graveyard));
        }

        /// <summary>A spell on the stack gets something for the permanent that it becomes.</summary>
        public static void AddGift(EffectContext c, ManaGift gift, int count)
        {
            var item = c.Trigger?.Item;
            if (item != null) item.ManaGifts = item.ManaGifts.Concat(Enumerable.Repeat(gift, Math.Max(0, count))).ToList();
        }

        // ---------------------------------------------------------------- For OracleParser.LateMechanics.cs

        /// <summary>Takes some of the cards that were just milled, exiled or revealed.</summary>
        public static IEnumerable<ChoiceRequest> PutFromAmong(EffectContext c, CardFilter filter, int count, bool all, bool isOptional, bool toHand, bool isTapped)
        {
            var options = c.Selected.Select(c.State.GetCard).Where(o => !o.HasLeftGame && o.Zone != ZoneType.Battlefield && filter.Matches(o, c)).ToList();
            var taken = all ? options.ToList() : new List<CardInstance>();
            while (!all && taken.Count < count && taken.Count < options.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {Wording.One(filter.Text)}.", options.Except(taken), toHand ? "Take {0}" : "Put {0} onto the battlefield", isOptional ? "Nothing more" : null);
                yield return ask;
                if (ask.CardId == null) break;
                taken.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Selected.Clear();
            c.Selected.AddRange(Ids(taken));
            if (toHand) c.Game.MoveCards(Ids(taken), ZoneType.Hand);
            else foreach (var request in c.Game.PutOntoBattlefieldTogether(Ids(taken), _ => c.ControllerId, isTapped)) yield return request;
        }

        /// <summary>"That player exiles two permanents they control", or a card from their hand if they like that better.</summary>
        public static IEnumerable<ChoiceRequest> ExileOwn(EffectContext c, PlayerSet who, CardFilter filter, int count, bool orHand)
        {
            var gone = new List<CardInstance>();
            foreach (var player in who.Find(c).ToList())
            {
                for (var i = 0; i < count; i++)
                {
                    var options = player.Battlefield.Where(o => filter.Matches(o, c)).Concat(orHand ? player.Hand : Enumerable.Empty<CardInstance>()).Except(gone).ToList();
                    if (options.Count == 0) break;
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: exile a card.", options, "Exile {0}");
                    yield return ask;
                    gone.Add(c.State.GetCard(ask.CardId.Value));
                }
            }
            c.Game.MoveCards(Ids(gone), ZoneType.Exile);
            if (c.Item?.SourceSnapshot != null) c.Game.LinkExiledCards(c.Item, Ids(gone), false);
            c.Selected.Clear();
            c.Selected.AddRange(Ids(gone));
        }

        public static void LetOwnersPlay(EffectContext c, CardSet cards, bool forLands)
        {
            foreach (var card in cards.Find(c).Where(o => o.Zone == ZoneType.Exile))
            {
                c.Game.AllowPlaying(new PlayPermission { PlayerId = card.OwnerId, CardId = card.InstanceId, ZoneChanges = card.ZoneChangeCount, ForLands = forLands, Name = c.Source.Name, Duration = Duration.Permanent });
            }
        }

        public static IEnumerable<ChoiceRequest> TakeFromGraveyard(EffectContext c, CardFilter filter, bool isTapped)
        {
            c.Selected.Clear();
            var options = c.State.LivingPlayers.SelectMany(p => p.Graveyard).Where(o => filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {Wording.One(filter.Text)}.", options, "Put {0} onto the battlefield");
            yield return ask;
            c.Selected.Add(ask.CardId.Value);
            foreach (var request in c.Game.PutOntoBattlefield(ask.CardId.Value, c.ControllerId, isTapped)) yield return request;
        }

        /// <summary>"Each opponent blights 1": they put a -1/-1 counter on a creature of their own.</summary>
        /// <summary>Nobody can choose to blight who has no creature that can get the counters (701.68b).</summary>
        public static bool CanBlight(EffectContext c, PlayerSet who) => who.Find(c).Any(p => FindForBlight(c, p).Any());

        internal static IEnumerable<CardInstance> FindForBlight(EffectContext c, PlayerState player) => player.Battlefield.Where(o => o.IsCreature && c.Game.CanGetCounters(o.InstanceId, CounterType.MinusOneMinusOne));

        public static IEnumerable<ChoiceRequest> Blight(EffectContext c, PlayerSet who, int count)
        {
            var hurt = new List<(int CardId, int PlayerId)>();
            foreach (var player in who.Find(c).ToList())
            {
                var options = FindForBlight(c, player).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: blight {count}. Which creature gets {Wording.Count(count, "-1/-1 counter")}?", options, "{0}");
                yield return ask;
                hurt.Add((ask.CardId.Value, player.PlayerId));
            }
            c.Game.PutTogether(() => { foreach (var (id, playerId) in hurt) c.Game.AddCounters(id, CounterType.MinusOneMinusOne, count, playerId); });
        }

        /// <param name="isOnlyX">Whether nothing at all follows when X is 0. Everybody can pay 0 life (119.4b).</param>
        public static IEnumerable<ChoiceRequest> PayLifeFor(EffectContext c, Amount amount, Effect then, bool isOnlyX)
        {
            var life = Math.Max(0, amount.Evaluate(c));
            if (life == 0 ? isOnlyX : !c.Controller.CanPayLife(life)) yield break;
            var payment = new Outcome();
            if (life > 0) foreach (var request in c.Game.Pay(c.ControllerId, new Cost { Life = life }, $"Pay {life} life?", c.Source, payment)) yield return request;
            else
            {
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: Pay 0 life?", c.Source.InstanceId);
                yield return ask;
                payment.IsSuccess = ask.IsYes;
            }
            if (!payment.IsSuccess) yield break;
            foreach (var request in then.Run(c)) yield return request;
        }
    }
}

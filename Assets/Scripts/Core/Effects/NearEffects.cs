using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>Steps for the sentences in OracleParser.NearWords.cs.</summary>
    internal static class NearScripts
    {
        /// <summary>"Add two mana of different colors."</summary>
        public static IEnumerable<ChoiceRequest> AddTwoColors(EffectContext c)
        {
            var left = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G }.ToList();
            var mana = new List<ManaType>();
            for (var i = 0; i < 2; i++)
            {
                var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which color?", left.Select(m => new ChoiceOption($"Add {{{m}}}", value: (int)m)), c.Source.InstanceId);
                yield return ask;
                mana.Add((ManaType)ask.Value);
                left.Remove((ManaType)ask.Value);
            }
            c.Game.AddMana(c.ControllerId, mana.ToArray());
        }

        /// <summary>"Target permanent becomes the color of your choice until end of turn."</summary>
        public static IEnumerable<ChoiceRequest> BecomeColor(EffectContext c, CardSet cards)
        {
            var all = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
            var names = new[] { "White", "Blue", "Black", "Red", "Green" };
            var ask = new ChoiceRequest(ChoiceType.Mode, c.ControllerId, $"{c.Source.Name}: which color?", names.Select((n, i) => new ChoiceOption(n, value: i)), c.Source.InstanceId);
            yield return ask;
            var colors = new[] { all[ask.Value] };
            foreach (var request in new ChangeUntilEot(cards, _ => new Modification { SetColors = colors }).Run(c)) yield return request;
        }

        /// <summary>"Discards half the cards in their hand, rounded down", and the same with sacrificed permanents.</summary>
        /// <param name="filter">What is sacrificed, or null for cards from the hand.</param>
        public static IEnumerable<ChoiceRequest> LoseHalf(EffectContext c, PlayerSet who, CardFilter filter, bool isUp)
        {
            foreach (var player in who.Find(c).ToList())
            {
                var all = filter == null ? player.Hand.Count : player.Battlefield.Count(o => filter.Matches(o, c));
                var half = (all + (isUp ? 1 : 0)) / 2;
                if (half == 0) continue;
                var one = new PlayerSet(player.Name, x => new[] { x.State.GetPlayer(player.PlayerId) });
                foreach (var request in (filter == null ? (Effect)new DiscardCards(one, half) : new Sacrifice(one, half, filter)).Run(c)) yield return request;
            }
        }

        /// <summary>Both life totals are looked at before either changes (701.12c).</summary>
        public static void TradeLife(EffectContext c, PlayerState one, PlayerState two)
        {
            if (one == null || two == null || one == two) return;
            var (first, second) = (one.Life, two.Life);
            if (first == second) return;
            // If one of them could not get the other number, nothing happens (119.7 and 119.8).
            var (gains, loses) = first < second ? (one, two) : (two, one);
            if (c.State.FindRules(RuleType.LifeCannotChange, one).Concat(c.State.FindRules(RuleType.LifeCannotChange, two)).Any()) return;
            if (c.State.FindRules(RuleType.CannotGainLife, gains).Any() || c.State.FindRules(RuleType.CannotLoseLife, loses).Any()) return;
            c.Game.ChangeLife(one.PlayerId, second - first);
            c.Game.ChangeLife(two.PlayerId, first - second);
        }

        /// <summary>"Attach any number of Equipment you control to it."</summary>
        public static IEnumerable<ChoiceRequest> AttachAny(EffectContext c, CardFilter filter, CardSet to)
        {
            var card = to.Find(c).FirstOrDefault();
            if (card == null) yield break;
            while (true)
            {
                var left = filter.FindIn(ZoneType.Battlefield, c).Where(o => o.AttachedToId != card.InstanceId && SceneScripts.CanBeAttached(o, card, c)).ToList();
                if (left.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: what do you attach to {card.Name}?", left, "Attach {0}", "Nothing more");
                yield return ask;
                if (ask.CardId == null) yield break;
                var before = c.State.GetCard(ask.CardId.Value).AttachedToId;
                c.Game.Attach(ask.CardId.Value, card.InstanceId);
                // Something that cannot be attached to it would be offered forever.
                if (c.State.GetCard(ask.CardId.Value).AttachedToId == before) yield break;
            }
        }

        /// <summary>"You may behold a Dragon. If you do, ...": choose one that you control, or reveal one from your hand (701.4).</summary>
        public static IEnumerable<ChoiceRequest> Behold(EffectContext c, string type, Effect then)
        {
            var options = c.Controller.Battlefield.Concat(c.Controller.Hand).Where(o => o.Effective.HasType(type)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which {type} do you behold?", options, "Behold {0}", "None");
            yield return ask;
            if (ask.CardId == null) yield break;
            var card = c.State.GetCard(ask.CardId.Value);
            c.Game.Write(card.Zone == ZoneType.Hand ? $"{c.Controller.Name} reveals {card.Name} from their hand." : $"{c.Controller.Name} beholds {card.Name}.");
            foreach (var request in then.Run(c)) yield return request;
        }

        /// <summary>"Return a creature card put into a graveyard this way to the battlefield": from what was just destroyed.</summary>
        public static IEnumerable<ChoiceRequest> ReturnGone(EffectContext c, CardFilter filter, int most, bool isUpTo, bool isOwn, PilePlace to)
        {
            var gone = c.Selected.Select(c.State.GetCard).Where(o => o.Zone == ZoneType.Graveyard && !o.IsToken && (!isOwn || o.OwnerId == c.ControllerId) && filter.Matches(o, c)).Distinct().ToList();
            var chosen = most >= gone.Count && !isUpTo ? gone.ToList() : new List<CardInstance>();
            while (chosen.Count < most && chosen.Count < gone.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card returns to the battlefield?", gone.Except(chosen), "Return {0}", isUpTo ? "Nothing more" : null);
                yield return ask;
                if (ask.CardId == null) break;
                chosen.Add(c.State.GetCard(ask.CardId.Value));
            }
            c.Selected.Clear();
            c.Selected.AddRange(chosen.Select(o => o.InstanceId));
            c.LastAmount = chosen.Count;
            foreach (var request in to.Put(c, chosen)) yield return request;
        }
    }
}

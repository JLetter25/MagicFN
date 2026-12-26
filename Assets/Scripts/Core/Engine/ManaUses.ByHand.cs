using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Effects;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    // The mana abilities that only players use themselves. The game does not decide what to give up for them.
    internal sealed partial class ManaUses
    {
        /// <summary>
        /// Adds what the player could make mana with by hand. It only serves to find out what could be paid, so each use counts for what comes of it at
        /// most. That a card is used up by several of them is not always noticed, and then the player is asked although it is not enough.
        /// </summary>
        private static IReadOnlyList<ManaSupply> AddByHand(GameState state, PlayerState player, IReadOnlyList<ManaSupply> supplies, CardInstance begun)
        {
            // Nobody can do in the middle of a payment what takes priority, or the time for a sorcery.
            var (before, all) = (state.IsPaying, new ManaUses(state, player, begun));
            state.IsPaying = true;
            try
            {
                var uses = player.Battlefield.Concat(player.Hand).Concat(player.Graveyard).Concat(player.CommandZone.Where(c => c.IsEmblem)).SelectMany(all.FindByHand).ToList();
                if (uses.Count == 0) return supplies;
                // A creature can be tapped for its mana first, or for another ability, and then be sacrificed for more.
                var staying = new HashSet<CardInstance>(supplies[0].Sources.SelectMany(s => s.Uses).Concat(uses).Where(u => u.TakesCard && !u.Leaves && u.Part.What == null).Select(u => u.Card));
                foreach (var use in uses.Where(u => u.By != null && u.Leaves && staying.Contains(u.Card))) use.Part = ("leaves", 1);
                return supplies.Select(s => s.With(uses)).ToList();
            }
            finally
            {
                state.IsPaying = before;
            }
        }

        /// <summary>
        /// Those abilities whose mana helps to pay for what the pool does not pay for yet, directly or by paying for another of them. Food Chain, for example,
        /// only pays for creature spells, and Phyrexian Altar only offers the colors that are missing.
        /// </summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who pays.</param>
        /// <param name="actions">What the player can use now.</param>
        /// <param name="paying">What they pay for.</param>
        public static IEnumerable<GameAction> FindHelpful(GameState state, PlayerState player, IReadOnlyList<GameAction> actions, Announcement paying)
        {
            var all = new ManaUses(state, player, paying.Begun);
            var costs = new List<(ManaCost Cost, PaymentTerms Terms, IReadOnlyList<ManaUnit> Paid)> { (paying.Mana, paying.Terms, player.ManaPool.Units) };
            bool Serves(CardUse use, (ManaCost Cost, PaymentTerms Terms, IReadOnlyList<ManaUnit> Paid) cost) => use.Mana.Any(m => m.Types.Any(type =>
                cost.Cost.IsServedBy(m.As(type), cost.Paid, cost.Terms) || (cost.Terms.Accepts(m.As(type)) && cost.Terms.Wishes.Any(wish => wish.Contains(type)))));
            // What costs mana itself may only be possible after something else, so all of that counts and not only what can be used now.
            var filters = FindSupplies(state, player, paying.Begun, isByHand: true).SelectMany(s => s.Sources).SelectMany(s => s.Uses).Where(u => u.Price?.Count > 0).GroupBy(u => (u.Card, u.Option, u.Price.Kind)).Select(g => g.First()).ToList();
            for (var i = 0; i < costs.Count; i++)
            {
                var useful = filters.Where(u => Serves(u, costs[i])).ToList();
                filters.RemoveAll(useful.Contains);
                // The pool may be needed for the rest, so it does not count here.
                costs.AddRange(useful.Select(u => (u.Price.Cost, u.Price.Terms, (IReadOnlyList<ManaUnit>)Array.Empty<ManaUnit>())));
            }
            return actions.Where(a => all.FindUses(a).Any(use => costs.Any(c => Serves(use, c))));
        }

        /// <summary>The permanents with which a player can give up others for mana by hand, such as Ashnod's Altar, each with all that it could give up.</summary>
        public static IReadOnlyList<(CardInstance Giver, IReadOnlyList<CardInstance> GivenUp)> FindGivers(GameState state, PlayerState player)
        {
            var all = new ManaUses(state, player, null);
            IReadOnlyList<CardInstance> FindGivenUp(CardInstance giver) =>
                all.FindByHand(giver).SelectMany(use => new[] { use.Card, use.By }.Where(card => card?.Zone == ZoneType.Battlefield && use.Removes(card))).Distinct().ToList();
            return player.Battlefield.Select(card => (card, FindGivenUp(card))).Where(g => g.Item2.Count > 0).ToList();
        }

        private IEnumerable<CardUse> FindUses(GameAction action)
        {
            var card = _state.GetCard(ManaByHand.GetCardId(action));
            if (!(action is TapForMana tap)) return FindByHand(card, card.Effective.Activated[((ActivateAbility)action).AbilityIndex]);
            var option = card.Effective.ManaOptions[tap.OptionIndex];
            return IsAutomatic(card, option) ? Find(card, option, default) : FindByHand(card, option);
        }

        private IEnumerable<CardUse> FindByHand(CardInstance card)
        {
            var options = card.Effective.ManaOptions.Where(o => !o.IsForAnother && !IsAutomatic(card, o) && ActionRules.GetManaError(_state, _player, card, o, ignoresMana: true) == null);
            var others = card.Effective.Activated.Where(a => a.IsManaAbility && ActionRules.GetUseError(_state, _player, card, a) == null);
            return options.SelectMany(o => FindByHand(card, o)).Concat(others.SelectMany(a => FindByHand(card, a)));
        }

        private IEnumerable<CardUse> FindByHand(CardInstance card, ManaOption option)
        {
            var extra = option.Extra;
            var (kind, count) = option.Sacrifice != null ? (CostKind.Sacrifice, 1) : FindPicked(extra);
            var cards = option.Sacrifice != null ? ActionRules.GetSacrificesForMana(_state, _player, card, option).ToList()
                : count > 0 ? Announcement.ForMana(_state, _player, card, option).GetCostOptions(extra, kind).ToList() : new List<CardInstance>();
            var whenTapped = option.TapsSource ? FindWatchers(card) : default;
            if (count == 1 && option.OnceFor == null)
            {
                return cards.SelectMany(taken => Find(card, option, whenTapped, default, option.Sacrifice == null ? null : taken).Select(use => use.Taking(taken, kind == CostKind.Tap)));
            }
            if (extra?.TakesSource == true) return Find(card, option, whenTapped).Select(use => use.Taking(card, false));
            if (option.TakesCard) return Find(card, option, whenTapped);
            // Nothing happens to the card itself, so the player can do it again as long as there is something left to give up.
            var times = option.OnceFor != null || extra?.UntapsSource == true ? 1
                : count > 0 ? cards.Count / count
                : extra?.RemovesCounterCount > 0 ? card.GetCounters(extra.RemovesCounterType) / extra.RemovesCounterCount
                : option.Cost == null && option.LifeCost > 0 ? _player.Life / option.LifeCost
                : MostTimes;
            var what = option.OnceFor ?? extra?.Text ?? "life";
            return Enumerable.Range(1, Math.Min(MostCounters, times)).SelectMany(n => Find(card, option, default, (what, n), option.Sacrifice == null ? null : cards[0]));
        }

        /// <summary>An ability whose amount is only known once it is used, or that does more than make mana.</summary>
        private IEnumerable<CardUse> FindByHand(CardInstance card, ActivatedAbility ability)
        {
            var (cost, used) = (ability.Cost, Announcement.ForActivated(_state, _player, card, ability, tapsForMana: true));
            var (kind, count) = FindPicked(cost);
            var isOnlyOnce = ability.IsOncePerTurn || ability.IsExhaust || ability.IsOnlyOnceEver;
            var option = new ManaOption { TapsSource = cost.TapsSource, SacrificesSource = cost.SacrificesSource, Extra = cost };
            var changes = FindChanges(_state, _player, card, option);
            var life = Lose(null, cost.Life) + changes.Damage.Sum(d => Lose(d.Source, d.Amount)) + (cost.TapsSource ? FindWatchers(card).Damage : 0);
            // Of what is removed or tapped, as much as possible is worth the most. If X is mana, less of it can be enough.
            var numbers = used.Mana.XCount > 0 ? Enumerable.Range(1, MostTimes) : new[] { used.HasX ? used.GetMaximumX() : 0 };
            foreach (var x in numbers)
            {
                var prices = used.FindPrices(x).ToList();
                foreach (var taken in count == 1 ? used.GetCostOptions(cost, kind).ToList() : new List<CardInstance> { card })
                {
                    var context = new EffectContext(_state, card, _player.PlayerId) { AnnouncedX = x };
                    if (count == 1) context.Pay(new[] { (kind, new CardSnapshot(taken)) });
                    foreach (var own in ability.Modes.SelectMany(m => m.Effect.FindMana(context, CreateMana(card))).Where(m => m.Count > 0))
                    {
                        // The player still chooses types, unless another card has changed them.
                        var yield = changes.Apply(own.Select(m => m.As(m.Types[0])).ToList());
                        var mana = ComingMana.Join(yield.Own.Select((u, i) => own[i % own.Count].Types.Contains(u.Type) ? new ComingMana(u, own[i % own.Count].Types) : new ComingMana(u, new[] { u.Type }))
                            .Concat(yield.Added.Select(a => new ComingMana(a.As(a.Types[0]), a.Types))));
                        foreach (var price in prices)
                        {
                            var use = new CardUse(card, option, mana, life + Lose(null, price.Life), price) { Leaves = cost.TakesSource, Part = option.TakesCard ? default : (ability.Text, 1) };
                            yield return count == 1 && !isOnlyOnce ? use.Taking(taken, kind == CostKind.Tap) : use;
                        }
                    }
                }
            }
        }

        /// <summary>The other cards that have to be picked for a cost, and how many.</summary>
        private static (CostKind Kind, int Count) FindPicked(Cost cost) =>
            cost == null ? default : Announcement.CostKinds.Select(k => (Kind: k, Count: cost.GetCount(k, 0))).FirstOrDefault(k => k.Count > 0);
    }
}

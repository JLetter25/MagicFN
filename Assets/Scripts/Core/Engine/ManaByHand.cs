using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.State;

namespace Commander.Core.Engine
{
    /// <summary>A spell or an ability for which it makes a difference that a player makes the mana while they cast or activate it (601.2g). See <see cref="CastSpell.PaysByHand"/>.</summary>
    public sealed class PlayByHand
    {
        internal PlayByHand(GameAction play, IReadOnlyList<int> giverIds)
        {
            Play = play;
            GiverIds = giverIds;
        }

        public GameAction Play { get; }

        /// <summary>True when the game cannot pay for it by itself.</summary>
        public bool IsOnlyWay => GiverIds.Count == 0;

        /// <summary>
        /// When the game could pay for it as well, the permanents that give up something for mana without which it would cost more, such as Ashnod's Altar
        /// for Blasphemous Act.
        /// </summary>
        public IReadOnlyList<int> GiverIds { get; }
    }

    /// <summary>Lists the mana abilities that players use themselves, one by one.</summary>
    internal static class ManaByHand
    {
        /// <summary>Everything of a player that can make mana, whether or not it can be used now. Those abilities whose amount is only known later are <see cref="ActivateAbility"/> instead.</summary>
        public static IEnumerable<TapForMana> FindOptions(PlayerState player) =>
            player.Battlefield.Concat(player.Hand).Concat(player.Graveyard).Concat(player.CommandZone.Where(c => c.IsEmblem)).SelectMany(card => card.Effective.ManaOptions
                .Select((option, i) => (option.Zone, Index: i)).Where(o => o.Zone == card.Zone || card.IsEmblem).Select(o => new TapForMana(player.PlayerId, card.InstanceId, o.Index)));

        /// <summary>
        /// The mana abilities that a player can use while they pay for something (605.3a). The game taps for what they cost themselves. Of several that
        /// do the same there is only one, and those whose mana cannot be spent on it are left out.
        /// </summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who pays.</param>
        /// <param name="paying">What they pay for. What that needs besides mana cannot be used up.</param>
        public static IReadOnlyList<GameAction> Find(GameState state, PlayerState player, Announcement paying)
        {
            var before = state.Paying;
            state.Paying = paying;
            try
            {
                return state.Ask(() =>
                {
                    var all = FindOptions(player).Where(a => !GetOption(state, a).IsForAnother).Concat(FindAbilities(state, player)).Where(a => ActionRules.GetManaAbilityError(state, player, a) == null)
                        .GroupBy(a => (a.Describe(state), DescribeCounters(state.GetCard(GetCardId(a))), CountMana(state, player, a))).Select(g => g.First()).ToList();
                    return ManaUses.FindHelpful(state, player, all, paying).ToList();
                });
            }
            finally
            {
                state.Paying = before;
            }
        }

        /// <summary>Whether a player has to make mana by hand for this, or could use something for it that the game never uses by itself.</summary>
        public static bool IsWanted(GameState state, PlayerState player, Announcement paying) =>
            !paying.CanBePaid(tapsForMana: true) || (!paying.CanBePaid(tapsForMana: false) && Find(state, player, paying).Any(a => !(a is TapForMana tap && ManaUses.IsAutomatic(state.GetCard(tap.CardId), GetOption(state, tap)))));

        /// <summary>Whether a player has a mana ability that the game never uses by itself, even if it cannot be used at the moment.</summary>
        public static bool IsAvailable(GameState state, PlayerState player) => FindOptions(player).Any(a => GetOption(state, a) is var option && !option.IsForAnother && !ManaUses.IsAutomatic(state.GetCard(a.CardId), option)) || FindAbilities(state, player).Any();

        /// <summary>
        /// The spells and abilities for which it makes a difference that a player makes the mana while they cast or activate them (601.2g). Either the game cannot
        /// pay for them by itself, or they would cost more after something has been given up for mana, as Blasphemous Act does with fewer creatures.
        /// </summary>
        /// <param name="state">The game.</param>
        /// <param name="player">Who has priority.</param>
        /// <param name="plays">Everything that the player might cast or activate, whether or not it is possible.</param>
        public static IReadOnlyList<PlayByHand> FindPlays(GameState state, PlayerState player, IEnumerable<GameAction> plays)
        {
            var found = new List<PlayByHand>();
            var payable = new List<(GameAction Play, ActivatedAbility Ability, List<(string Way, int Mana)> Prices)>();
            if (!IsAvailable(state, player)) return found;
            IEnumerable<(string Way, int Mana)> FindPrices(IEnumerable<Announcement> ways) => ways.Where(w => w.Mana != null).Select(w => ($"{w.Option?.Name}, {w.Permission?.Name}, {w.Permission?.From}", w.LeastMana));
            foreach (var play in plays)
            {
                var ability = play is ActivateAbility use ? state.GetCard(use.CardId).Effective.Activated[use.AbilityIndex] : null;
                if (ability?.IsManaAbility == true) continue;
                SetByHand(play, false);
                var isPayable = ActionRules.GetError(state, play) == null;
                SetByHand(play, true);
                if (!isPayable)
                {
                    if (ActionRules.GetError(state, play) == null) found.Add(new PlayByHand(play, Array.Empty<int>()));
                    continue;
                }
                var ways = ActionRules.FindWays(state, play, ability).ToList();
                // Another way to cast it may be cheaper, but not possible now.
                if (ways.Count > 1) ways.RemoveAll(w => w.FindProblem() != null);
                // What the pool is enough for needs no more mana.
                var prices = FindPrices(ways).Where(p => p.Mana > player.ManaPool.Total).ToList();
                if (prices.Count > 0) payable.Add((play, ability, prices));
            }
            var givers = payable.Count == 0 ? Array.Empty<(CardInstance, IReadOnlyList<CardInstance>)>() : ManaUses.FindGivers(state, player);
            if (givers.Count == 0) return found;
            // A way that is gone with a permanent, as when Realmwalker allowed it, counts like one that costs more.
            List<(GameAction Play, ActivatedAbility Ability, List<(string Way, int Mana)> Prices)> FindDearer(IEnumerable<CardInstance> gone) => state.WithoutPermanents(gone.Distinct().ToList(), () => payable.Where(p =>
            {
                var later = FindPrices(ActionRules.FindWays(state, p.Play, p.Ability)).ToList();
                return p.Prices.Any(now => !later.Any(l => l.Way == now.Way && l.Mana <= now.Mana));
            }).ToList());
            payable = FindDearer(givers.SelectMany(g => g.GivenUp));
            if (payable.Count == 0) return found;
            var dearer = givers.Select(g => (g.Giver.InstanceId, Plays: givers.Count == 1 ? payable : FindDearer(g.GivenUp))).ToList();
            foreach (var play in payable)
            {
                var ids = dearer.Where(d => d.Plays.Contains(play)).Select(d => d.InstanceId).ToList();
                // It may take what several of them give up together.
                found.Add(new PlayByHand(play.Play, ids.Count > 0 ? ids : givers.Select(g => g.Giver.InstanceId).ToList()));
            }
            return found;
        }

        private static void SetByHand(GameAction play, bool isByHand)
        {
            if (play is CastSpell cast) cast.PaysByHand = isByHand;
            else ((ActivateAbility)play).PaysByHand = isByHand;
        }

        /// <summary>The card whose ability it is.</summary>
        public static int GetCardId(GameAction action) => action is TapForMana tap ? tap.CardId : ((ActivateAbility)action).CardId;

        private static ManaOption GetOption(GameState state, TapForMana tap) => state.GetCard(tap.CardId).Effective.ManaOptions[tap.OptionIndex];

        private static IEnumerable<GameAction> FindAbilities(GameState state, PlayerState player) => player.Battlefield.Concat(player.CommandZone.Where(c => c.IsEmblem))
            .SelectMany(card => card.Effective.Activated.Select((ability, i) => (ability, i)).Where(a => a.ability.IsManaAbility).Select(a => new ActivateAbility(player.PlayerId, card.InstanceId, a.i) { TapsForMana = true }));

        /// <summary>A land with more counters is not the same as one with less, and neither is one that Wild Growth adds mana to.</summary>
        private static string DescribeCounters(CardInstance card) => string.Join(", ", card.Counters.Select(c => $"{c.Value} {c.Key}"));

        private static int CountMana(GameState state, PlayerState player, GameAction action) =>
            action is TapForMana tap && GetOption(state, tap) is ManaOption option && option.Sacrifice == null ? ManaUses.FindYield(state, player, state.GetCard(tap.CardId), option).Count : 0;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What cards do that say it like no other card. See OracleParser.SeldomOwn.cs and OracleParser.SeldomOwnScenes.cs.</summary>
    internal static class SeldomOwn
    {
        internal static readonly string[] CardTypes = { "Artifact", "Battle", "Creature", "Enchantment", "Instant", "Kindred", "Land", "Planeswalker", "Sorcery" };

        /// <summary>"Copy that card and you may cast the copy. That copy costs {2} less to cast." The copy is created in the hand (707.12), also when the card is not there any more.</summary>
        public static IEnumerable<ChoiceRequest> CastCopyFromHand(EffectContext c, int less)
        {
            if (!(c.Trigger?.Card is CardInstance card)) yield break;
            var copy = c.Game.CopyCard(card.InstanceId, c.ControllerId, ZoneType.Hand);
            foreach (var request in new CastNow(new CardSet("the copy", _ => new[] { copy })) { IsFree = false, CostsLess = less }.Run(c)) yield return request;
            if (copy.Zone == ZoneType.Hand && !c.State.StrayTokens.Contains(copy)) c.State.StrayTokens.Add(copy);
        }

        /// <summary>A permanent spell keeps the color as the permanent that it becomes.</summary>
        public static void Recolor(EffectContext c, CardSet what, ManaType color)
        {
            var cards = what.Find(c).ToList();
            var spells = cards.Where(o => o.Zone == ZoneType.Stack).ToDictionary(o => o, o => o.ZoneChangeCount);
            c.Game.AddContinuousEffect(new ContinuousEffect(cards, new Modification { SetColors = new[] { color } }, Duration.EndOfTurn, c.ControllerId)
            {
                AlsoLater = spells.Count == 0 ? null : (Func<CardInstance, bool>)(o => spells.TryGetValue(o, out var count) &&
                    (o.ZoneChangeCount == count || (o.Zone == ZoneType.Battlefield && o.ZoneChangeCount == count + 1)))
            });
        }

        /// <summary>For Xanathar: the target can't cast spells, and you see and play the top card of their library, for the rest of the turn.</summary>
        public static void TakeOverLibrary(EffectContext c, string text)
        {
            var player = PlayerSet.Target().Find(c).FirstOrDefault();
            if (player == null) return;
            foreach (var rule in new[]
            {
                new RuleChange(RuleType.CannotCast) { Player = Side.Any, OnlyPlayerIds = new[] { player.PlayerId } },
                new RuleChange(RuleType.SeesTopOfLibrary) { Player = Side.You, ZoneOf = player.PlayerId },
                new RuleChange(RuleType.PlayFromZone) { Player = Side.You, Zone = ZoneType.Library, ZoneOf = player.PlayerId, OfAnyOwner = true, ForLands = true, ForSpells = true, Spends = ManaUse.AnyColor }
            }) c.Game.AddRule(c.Source, c.ControllerId, new StaticAbility(text) { Rule = rule }, Duration.EndOfTurn);
        }

        /// <summary>For Yidaro: the card that was cycled goes back into the library or, after some times, onto the battlefield. The library is shuffled even without the card.</summary>
        public static IEnumerable<ChoiceRequest> ShuffleOrPut(EffectContext c, bool isPut)
        {
            var isThere = c.IsSourceStillThere && c.Source.Zone == ZoneType.Graveyard;
            if (isPut)
            {
                if (isThere) foreach (var request in c.Game.PutOntoBattlefield(c.Source.InstanceId, c.ControllerId, false)) yield return request;
                yield break;
            }
            if (isThere) c.Game.MoveCard(c.Source.InstanceId, ZoneType.Library);
            c.Game.Shuffle(c.ControllerId);
        }

        /// <summary>For Game of Chaos: whoever wins a flip decides whether there is another one, for twice as much life.</summary>
        public static IEnumerable<ChoiceRequest> FlipForLife(EffectContext c)
        {
            // Nobody has a billion life, so more flips than that change nothing.
            const int maximum = 30;
            var opponent = PlayerSet.Target().Find(c).FirstOrDefault();
            if (opponent == null) yield break;
            for (var (stakes, flips) = (1, 1); ; stakes *= 2, flips++)
            {
                var (coins, coin) = (new CoinFlips(c), new Coin(c.Controller));
                foreach (var request in coins.Call().Concat(coins.Flip(coin))) yield return request;
                var winner = coin.IsGood ? c.Controller : opponent;
                // In the order of the text: what happens to you comes first.
                foreach (var player in new[] { c.Controller, opponent }) c.Game.ChangeLife(player.PlayerId, player == winner ? stakes : -stakes);
                if (flips == maximum) yield break;
                var ask = ChoiceRequest.YesOrNo(winner.PlayerId, $"{c.Source.Name}: flip again for {stakes * 2} life?", c.Source.InstanceId);
                yield return ask;
                if (!ask.IsYes) yield break;
            }
        }

        /// <summary>"For each opponent, choose an artifact or land that player controls. Destroy the chosen permanents."</summary>
        public static IEnumerable<ChoiceRequest> DestroyOneEach(EffectContext c, CardFilter filter)
        {
            var chosen = new List<int>();
            foreach (var opponent in PlayerSet.Opponents.Find(c).ToList())
            {
                var cards = opponent.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                if (cards.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose {Wording.One(filter.Text)} of {opponent.Name}.", cards, "Destroy {0}");
                yield return ask;
                chosen.Add(ask.CardId.Value);
            }
            c.Game.Destroy(chosen);
        }

        /// <summary>For Celebr-8000: something for each 1, an ability for each other result, and one more for doubles.</summary>
        public static IEnumerable<ChoiceRequest> GainByDice(EffectContext c, Effect forOne, IReadOnlyDictionary<int, string[]> abilities, string[] forDoubles)
        {
            foreach (var request in RollDice.Roll(c, 2, 6)) yield return request;
            var results = c.DieResults.ToList();
            foreach (var result in results)
            {
                if (result == 1) foreach (var request in forOne.Run(c)) yield return request;
                else if (abilities.TryGetValue(result, out var keywords)) foreach (var request in new GrantKeywordUntilEot(CardSet.Source, keywords).Run(c)) yield return request;
            }
            if (results.Distinct().Count() < results.Count) foreach (var request in new GrantKeywordUntilEot(CardSet.Source, forDoubles).Run(c)) yield return request;
        }
    }
}

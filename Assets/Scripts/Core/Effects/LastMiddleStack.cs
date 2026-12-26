using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.LastMiddleStack.cs do when it takes more than a few lines.</summary>
    internal static class LastMiddleStack
    {
        // ---------------------------------------------------------------- Cards exiled with something

        /// <summary>Picks one card in the hand of each of these players, who have revealed them. They are all found as <see cref="CardSet.Selected"/>.</summary>
        public static IEnumerable<ChoiceRequest> PickOneOfEachHand(EffectContext c, PlayerSet whose, CardFilter cards)
        {
            c.Selected.Clear();
            // Whoever picks has seen all hands before the first choice.
            foreach (var player in whose.Find(c).ToList())
            {
                var options = player.Hand.Where(o => cards.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: exile {Wording.One(cards.Text)} from {player.Name}'s hand.", options, "Exile {0}");
                yield return ask;
                if (ask.CardId is int id) c.Selected.Add(id);
            }
        }

        /// <summary>Chooses one of the cards that this permanent has exiled.</summary>
        public static IEnumerable<ChoiceRequest> PickExiledWithIt(EffectContext c, Func<CardInstance, bool> isIt)
        {
            c.Selected.Clear();
            var options = OracleParser.FindExiledWith(c).Where(isIt).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose a card that was exiled with it.", options, "Choose {0}");
            yield return ask;
            if (ask.CardId is int id) c.Selected.Add(id);
        }

        // ---------------------------------------------------------------- Spells that change hands

        /// <summary>"... that targets only a single permanent or player": what a spell targets, as long as that is still there (115.9b, 115.9c). Null for other spells.</summary>
        public static GameTarget? FindOnlyTarget(GameState state, CardInstance spell)
        {
            var item = state.Stack.FirstOrDefault(i => i.Kind == StackItemKind.Spell && i.SourceCardId == spell.InstanceId);
            var targets = item?.Targets.Select((t, i) => (Target: t, Moves: item.TargetZoneChanges[i])).Where(t => !t.Target.IsNone).Distinct().ToList();
            if (targets?.Count != 1) return null;
            var (target, moves) = targets[0];
            if (target.PlayerId is int playerId) return state.GetPlayer(playerId).HasLost ? (GameTarget?)null : target;
            return target.CardId is int id && state.TryGetCard(id, out var card) && card.Zone == ZoneType.Battlefield && card.ZoneChangeCount == moves ? target : (GameTarget?)null;
        }

        /// <summary>For Chef's Kiss: takes a spell, copies it, and gives both of them targets at random that are not on your side.</summary>
        public static IEnumerable<ChoiceRequest> TurnAround(EffectContext c, int target)
        {
            if (!(StackTargets.Find(c, target) is StackItem item)) yield break;
            c.Game.GiveSpell(item, c.ControllerId);
            var before = c.State.Stack.ToList();
            foreach (var request in new CopyOnStack(_ => item).Run(c)) yield return request;
            bool IsOfOthers(GameTarget t) => t.PlayerId is int playerId ? playerId != c.ControllerId
                : !(t.CardId is int id) || c.State.GetCard(id).Zone != ZoneType.Battlefield || c.State.GetCard(id).ControllerId != c.ControllerId;
            foreach (var one in c.State.Stack.Where(i => i == item || !before.Contains(i)).ToList()) c.Game.ReselectTargets(one, IsOfOthers);
        }

        /// <summary>Exchanges control of a spell and a permanent.</summary>
        /// <param name="c">The effect that is happening.</param>
        /// <param name="spell">The number of the target that is a spell.</param>
        /// <param name="permanent">What is exchanged for it.</param>
        /// <param name="mayRetarget">Whether whoever controls the spell then may choose new targets, also when nothing was exchanged (ruling on Sudden Substitution).</param>
        public static IEnumerable<ChoiceRequest> TradeForSpell(EffectContext c, int spell, CardSet permanent, bool mayRetarget)
        {
            var (item, card) = (StackTargets.Find(c, spell), permanent.Find(c).FirstOrDefault());
            if (item == null) yield break;
            if (MiddleScripts.CanTrade(c, item, card)) MiddleScripts.Trade(c, item, card);
            if (!mayRetarget) yield break;
            foreach (var request in c.Game.ChooseNewTargets(item, item.ControllerId)) yield return request;
        }

        // ---------------------------------------------------------------- Spells of several players

        /// <summary>For Guff Rewrites History: whose permanent goes back into a library gets a spell from the top of their own.</summary>
        public static IEnumerable<ChoiceRequest> RewriteHistory(EffectContext c, CardSet permanents, CardFilter until)
        {
            var controllers = permanents.Find(c).Select(o => o.ControllerId).Distinct().ToList();
            foreach (var request in new ShuffleIntoLibrary(permanents).Run(c)) yield return request;
            foreach (var request in Effect.CatchUp(c.Game)) yield return request;
            var found = new Dictionary<int, CardInstance>();
            foreach (var player in c.State.TurnOrderFrom(c.State.ActivePlayerId).Where(p => controllers.Contains(p.PlayerId)))
            {
                var exiled = SingleCards.ExileUntil(c, player, o => until.Matches(o, c));
                if (exiled.LastOrDefault() is CardInstance last && until.Matches(last, c)) found[player.PlayerId] = last;
                CardOrders.PutOnBottomAtRandom(c, exiled.Where(o => !found.ContainsValue(o)));
            }
            foreach (var (playerId, card) in found.Select(f => (f.Key, f.Value)).ToList())
            {
                var one = new PlayerSet(c.State.GetPlayer(playerId).Name, x => new[] { x.State.GetPlayer(playerId) });
                foreach (var request in new CastNow(new CardSet(card.Name, _ => new[] { card })) { Who = one }.Run(c)) yield return request;
            }
        }
    }
}

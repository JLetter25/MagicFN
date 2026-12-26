using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>
    /// The one way in which effects let players draw cards. First comes what is about the number of cards (121.2a). Then the cards
    /// are drawn one after the other, and something else may happen instead of each of these draws: "if you would draw a card,
    /// instead ...", a draw that another player takes, or dredge. Whoever would draw decides when there are several (616.1),
    /// and none of them applies twice to the same draw (614.5).
    /// </summary>
    internal static class Draws
    {
        public static IEnumerable<ChoiceRequest> Take(EffectContext context, int playerId, int count)
        {
            // What goes to a library first may be what is drawn.
            if (context.State.IsMoveOpen) yield return null;
            foreach (var request in Take(context.State, context.Game, context.State.GetPlayer(playerId), count, context.UsedDraws)) yield return request;
            if (count > 0) context.UsedDraws.Remove(StillFirst(playerId));
        }

        /// <summary>How many cards this player has drawn this turn. What came into the hand without the word "draw" does not count (121.5).</summary>
        public static int CountThisTurn(GameState state, int playerId) => state.History.Count(e => e.Type == TriggerType.DrawsCard && e.PlayerId == playerId);

        /// <summary>False when the player simply draws, so that nobody has to be asked anything.</summary>
        public static bool CanBeReplaced(GameState state, PlayerState player) =>
            Dredge.IsPossible(player) || FindOthers(state, player, Array.Empty<object>(), false, IsFirstOfTurn(state, player), IsFirstFurther(state, player)).Any() || state.FindRules(RuleType.SharesDraws, player).Any() || state.FindStatics(s => s.Replacement?.Type == ReplacementType.DrawSeveral).Any();

        /// <param name="state">The game.</param>
        /// <param name="game">Does what is decided here.</param>
        /// <param name="player">Who draws.</param>
        /// <param name="count">How many cards.</param>
        /// <param name="used">What has already changed these draws.</param>
        public static IEnumerable<ChoiceRequest> Take(GameState state, IGameEffects game, PlayerState player, int count, IReadOnlyCollection<object> used)
        {
            if (player.HasLost || count <= 0) yield break;
            var isCounted = (nameof(ReplacementType.DrawSeveral), player.PlayerId);
            while (true)
            {
                var sharers = count < 2 ? new List<ActiveStatic>() : state.FindRules(RuleType.SharesDraws, player).Where(r => !used.Contains(KeyOf(r))).ToList();
                if (sharers.Count > 0)
                {
                    var choice = 0;
                    if (sharers.Select(r => r.ControllerId).Distinct().Count() > 1)
                    {
                        var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, "Who draws a card together with you?", sharers.Select((r, i) => new ChoiceOption($"{state.GetPlayer(r.ControllerId).Name}, because of {r.Source.Name}", value: i)), sharers[0].Source.InstanceId);
                        yield return ask;
                        choice = ask.Value;
                    }
                    var (sharer, you) = (sharers[choice], state.GetPlayer(sharers[choice].ControllerId));
                    game.Write($"{sharer.Source.Name}: {you.Name} and {player.Name} each draw a card instead.");
                    var after = used.Append(KeyOf(sharer)).ToList();
                    foreach (var one in state.TurnOrderFrom(state.ActivePlayerId).Where(p => p == you || p == player).ToList())
                    {
                        foreach (var request in Take(state, game, one, 1, after)) yield return request;
                    }
                    yield break;
                }
                if (used.Contains(isCounted)) break;
                count = game.CountDraws(player.PlayerId, count);
                used = used.Append(isCounted).ToList();
            }

            // A draw that is not possible cannot be replaced either (614.17c).
            for (; count > 0 && state.CanDraw(player); count--)
            {
                // Where the last card went, dredged or drawn, can matter for the next one.
                if (state.IsMoveOpen) yield return null;
                var isFirst = IsFirstOfTurn(state, player) || used.Contains(StillFirst(player.PlayerId));
                player.LastDrawTurn = state.TurnNumber;
                var isForDrawStep = game.IsFirstDrawInDrawStep(player.PlayerId);
                var isFirstFurther = !isForDrawStep && (IsFirstFurther(state, player) || used.Contains(StillFirst(player.PlayerId)));
                if (!isForDrawStep) player.LastFurtherDrawTurn = state.TurnNumber;
                used = used.Where(o => !StillFirst(player.PlayerId).Equals(o)).ToList();
                var others = FindOthers(state, player, used, isForDrawStep, isFirst, isFirstFurther);
                var canDredge = Dredge.IsPossible(player);
                if (others.Count == 0 && !canDredge)
                {
                    // Nothing changes the draws after it either, unless only the first one of a draw step is left alone, or the library runs out before the last one.
                    var isPlain = FindOthers(state, player, used, false, false, IsFirstFurther(state, player)).Count == 0 &&
                        (count <= player.Library.Count || !state.FindRules(RuleType.DrawsOtherwise, player).Any(r => r.Ability.Rule.OnlyWithoutLibrary));
                    game.DrawCards(player.PlayerId, isPlain ? count : 1);
                    if (isPlain) break;
                    continue;
                }
                var isForced = others.Any(o => !o.Ability.Rule.IsChoice);
                var choice = others.Count == 0 ? Normally : 0;
                // Two of them that only change the number give the same result in any order.
                if (others.Count > 0 && (!isForced || canDredge || (others.Count > 1 && !others.All(o => o.Ability.Rule.Instead is DrawCards))))
                {
                    var options = others.Select((o, i) => new ChoiceOption(o.Ability.Rule.Type == RuleType.StealsDraws ? $"{state.GetPlayer(o.ControllerId).Name} draws it, because of {o.Source.Name}" : $"Use {o.Source.Name}", value: i)).ToList();
                    if (canDredge || !isForced) options.Add(new ChoiceOption(!canDredge ? "Draw a card" : isForced ? "Dredge" : "Draw or dredge", value: Normally));
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, "What happens instead of drawing a card?", options, others[0].Source.InstanceId);
                    yield return ask;
                    choice = ask.Value;
                }
                if (choice == Normally)
                {
                    foreach (var request in Dredge.DrawOne(state, game, player, !isForced)) yield return request;
                    continue;
                }
                var (source, ability) = others[choice];
                var now = used.Append(KeyOf(others[choice])).ToList();
                if (ability.Rule.Type == RuleType.StealsDraws)
                {
                    var thief = state.GetPlayer(others[choice].ControllerId);
                    // All that is left goes the same way when there is nothing to decide, neither here nor there.
                    var isSimple = others.Count == 1 && !canDredge && !CanBeReplaced(state, thief);
                    var number = isSimple ? count : 1;
                    game.Write($"{source.Name}: {thief.Name} draws {(number == 1 ? "a card" : number + " cards")} instead of {player.Name}.");
                    foreach (var request in Take(state, game, thief, number, now)) yield return request;
                    if (isSimple) yield break;
                    continue;
                }
                game.Write($"{source.Name} changes how {player.Name} draws.");
                var item = new StackItem(state.NextId++, StackItemKind.Ability, player.PlayerId, source) { SourceSnapshot = new CardSnapshot(source) };
                var context = new EffectContext(game, item, Array.Empty<GameTarget>());
                context.UsedDraws.AddRange(now);
                if (isFirst || isFirstFurther) context.UsedDraws.Add(StillFirst(player.PlayerId));
                if (ability.Rule.IsOnlyNext) state.RuleEffects.RemoveAll(e => e.Ability == ability);
                foreach (var request in ability.Rule.Instead.Run(context)) yield return request;
            }
            if (state.IsMoveOpen) yield return null;
        }

        /// <summary>"Shuffles the cards from their hand into their library, then draws that many cards."</summary>
        public static IEnumerable<ChoiceRequest> ShuffleHandsAndDraw(EffectContext context, PlayerSet who)
        {
            var hands = who.Find(context).Select(p => (Player: p, p.Hand.Count)).ToList();
            context.Game.MoveCards(hands.SelectMany(h => h.Player.Hand).Select(c => c.InstanceId).ToList(), ZoneType.Library);
            foreach (var hand in hands) context.Game.Shuffle(hand.Player.PlayerId);
            foreach (var hand in hands) foreach (var request in Take(context, hand.Player.PlayerId, hand.Count)) yield return request;
        }

        /// <summary>
        /// "Draw a card and reveal it": <see cref="EffectContext.Selected"/> has it afterwards. When something else happened instead of
        /// the draw, there is no such card, even if other cards were drawn because of that (121.6c).
        /// </summary>
        public static IEnumerable<ChoiceRequest> DrawAndReveal(EffectContext context)
        {
            var (you, before) = (context.ControllerId, CountThisTurn(context.State, context.ControllerId));
            foreach (var request in Take(context, you, 1)) yield return request;
            context.Selected.Clear();
            var drawn = context.State.History.Where(e => e.Type == TriggerType.DrawsCard && e.PlayerId == you).Skip(before).ToList();
            if (drawn.Count != 1) yield break;
            context.Selected.Add(drawn[0].Drawn.InstanceId);
            context.Game.Write($"{context.Controller.Name} reveals {drawn[0].Drawn.Name}.");
        }

        /// <summary>The choice to draw the card after all, or to dredge.</summary>
        private const int Normally = -1;

        /// <summary>What can happen instead of a single draw of this player, without dredge. The player's own cards come first.</summary>
        private static List<ActiveStatic> FindOthers(GameState state, PlayerState player, IReadOnlyCollection<object> used, bool isFirstInDrawStep, bool isFirstOfTurn, bool isFirstFurther) =>
            state.FindRules(RuleType.DrawsOtherwise, player).Concat(state.FindRules(RuleType.StealsDraws, player))
                .Where(r => !used.Contains(KeyOf(r)) && !(isFirstInDrawStep && r.Ability.Rule.ExceptFirstInDrawStep) && (!r.Ability.Rule.OnlyWithoutLibrary || player.Library.Count == 0) &&
                    (!r.Ability.Rule.OnlyFirstDraw || (r.Ability.Rule.ExceptFirstInDrawStep ? isFirstFurther : isFirstOfTurn))).ToList();

        /// <summary>For "the first time you would draw a card each turn", also when something else happened instead.</summary>
        private static bool IsFirstOfTurn(GameState state, PlayerState player) => player.LastDrawTurn != state.TurnNumber;

        /// <summary>For "the first time you would draw a card each turn except the first card you draw during each of your draw steps".</summary>
        private static bool IsFirstFurther(GameState state, PlayerState player) => player.LastFurtherDrawTurn != state.TurnNumber;

        /// <summary>Among what changed a draw already: the next draw of this player is a part of what happens instead of the first one, and so it is still the first.</summary>
        private static object StillFirst(int playerId) => (nameof(RuleChange.OnlyFirstDraw), playerId);

        /// <summary>Two permanents with the same text count each on their own.</summary>
        private static object KeyOf(ActiveStatic rule) => (rule.Source.InstanceId, rule.Ability);
    }
}

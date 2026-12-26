using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.OtherWords.cs do.</summary>
    internal static class OtherScripts
    {
        /// <summary>Players add mana, each of a color they choose when no mana is given.</summary>
        public static IEnumerable<ChoiceRequest> GiveMana(EffectContext c, PlayerSet who, ManaType[] mana)
        {
            foreach (var player in who.Find(c).ToList())
            {
                if (mana != null)
                {
                    c.Game.AddMana(player.PlayerId, mana);
                    continue;
                }
                var colors = new[] { ManaType.W, ManaType.U, ManaType.B, ManaType.R, ManaType.G };
                var ask = new ChoiceRequest(ChoiceType.Color, player.PlayerId, $"{c.Source.Name}: which color of mana?", colors.Select(m => new ChoiceOption(CardReasons.NameColor(m), value: (int)m)), c.Source.InstanceId);
                yield return ask;
                c.Game.AddMana(player.PlayerId, new[] { (ManaType)ask.Value });
            }
        }

        public static IEnumerable<ChoiceRequest> AttachToOne(EffectContext c, CardSet what, CardFilter to)
        {
            foreach (var card in what.Find(c).Where(o => o.Zone == ZoneType.Battlefield).ToList())
            {
                var options = to.FindIn(ZoneType.Battlefield, c).Where(o => o != card).ToList();
                if (options.Count == 0) yield break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: choose what {card.Name} is attached to.", options, "Attach it to {0}");
                yield return ask;
                c.Game.Attach(card.InstanceId, ask.CardId.Value);
            }
        }

        public static void MarkExiled(EffectContext c, CardSet cards, string type, int count)
        {
            foreach (var card in cards.Find(c).Concat(c.MovedCards.Where(m => m.To == ZoneType.Exile).Select(m => c.State.GetCard(m.Card.CardId))).Distinct().Where(o => o.Zone == ZoneType.Exile && !o.HasLeftGame).ToList())
            {
                c.Game.AddCounters(card.InstanceId, type, count);
            }
        }

        /// <summary>Each of the players may put counters on something of their own.</summary>
        public static IEnumerable<ChoiceRequest> EachMayGrow(EffectContext c, PlayerSet who, CardFilter filter, string type, int count)
        {
            c.Selected.Clear();
            foreach (var player in who.Find(c).ToList())
            {
                var options = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                if (options.Count == 0) continue;
                var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: what gets {type} counters?", options, "Choose {0}", "Nothing");
                yield return ask;
                if (ask.CardId != null) c.Selected.Add(ask.CardId.Value);
            }
            foreach (var id in c.Selected.ToList()) c.Game.AddCounters(id, type, count);
        }

        /// <summary>Each of the players returns something of their own. All of them choose first.</summary>
        public static IEnumerable<ChoiceRequest> ReturnOwn(EffectContext c, PlayerSet who, CardFilter filter, int count)
        {
            c.Selected.Clear();
            foreach (var player in who.Find(c).ToList())
            {
                var options = player.Battlefield.Where(o => filter.Matches(o, c)).ToList();
                for (var i = 0; i < count && options.Count > 0; i++)
                {
                    var ask = ChoiceRequest.ForCards(player.PlayerId, $"{c.Source.Name}: what goes back to your hand?", options, "Return {0}");
                    yield return ask;
                    c.Selected.Add(ask.CardId.Value);
                    options.RemoveAll(o => o.InstanceId == ask.CardId);
                }
            }
            c.Game.MoveCards(c.Selected.ToList(), ZoneType.Hand);
        }

        /// <summary>"Put a card exiled with this into its owner's graveyard."</summary>
        public static IEnumerable<ChoiceRequest> TakeExiledWith(EffectContext c, CardFilter filter, ZoneType zone, bool isOptional, bool isTapped = false)
        {
            c.Selected.Clear();
            var options = OracleParser.FindExiledWith(c).Where(o => o.Zone == ZoneType.Exile && filter.Matches(o, c)).ToList();
            if (options.Count == 0) yield break;
            var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which of the exiled cards?", options, "Choose {0}", isOptional ? "None" : null);
            yield return ask;
            if (ask.CardId == null) yield break;
            var id = ask.CardId.Value;
            if (zone != ZoneType.Battlefield) c.Game.MoveCard(id, zone);
            else foreach (var request in c.Game.PutOntoBattlefield(id, c.ControllerId, isTapped)) yield return request;
            c.Selected.Add(id);
        }
    }

    /// <summary>
    /// Draws that something else may take the place of: dredge, and "if you would draw a card, instead ...". The one who draws
    /// decides when there are several, and none of them applies twice to the same draw (614.5).
    /// </summary>
    internal static class Draws
    {
        private static IEnumerable<ActiveStatic> FindOthers(GameState state, PlayerState player, DrawHistory history, bool isFirst) => state.FindRules(RuleType.DrawsOtherwise, player)
            .Where(r => history?.Used.Contains((r.Source, r.Ability.Rule)) != true && (!r.Ability.Rule.OnlyWithoutLibrary || player.Library.Count == 0) && (!r.Ability.Rule.OnlyFirstDraw || isFirst));

        /// <summary>Whether the player would draw for the first time in this turn.</summary>
        private static bool IsFirst(GameState state, PlayerState player, DrawHistory history) => history?.IsFirst == true || player.LastDrawTurn != state.TurnNumber;

        public static bool CanBeReplaced(GameState state, PlayerState player, DrawHistory history = null) =>
            state.CanDraw(player) && (Dredge.IsPossible(player) || FindOthers(state, player, history, IsFirst(state, player, history)).Any());

        /// <param name="state">The game.</param>
        /// <param name="game">Does it.</param>
        /// <param name="player">Who draws.</param>
        /// <param name="count">How many cards.</param>
        /// <param name="history">For a draw that is part of what happens instead of another one. Otherwise null.</param>
        public static IEnumerable<ChoiceRequest> Draw(GameState state, IGameEffects game, PlayerState player, int count, DrawHistory history = null)
        {
            history = history ?? new DrawHistory();
            // A draw that is not possible cannot be replaced either (rule 614.17c).
            for (; count > 0 && state.CanDraw(player); count--)
            {
                var isFirst = IsFirst(state, player, history);
                (history.IsFirst, player.LastDrawTurn) = (false, state.TurnNumber);
                var others = FindOthers(state, player, history, isFirst).ToList();
                if (others.Count == 0)
                {
                    foreach (var request in Dredge.Draw(state, game, player, history)) yield return request;
                    continue;
                }
                var isForced = others.Any(o => !o.Ability.Rule.IsChoice);
                var canDredge = Dredge.IsPossible(player);
                var choice = 0;
                if (!isForced || others.Count > 1 || canDredge)
                {
                    var options = others.Select((o, i) => new ChoiceOption($"Use {o.Source.Name}", value: i)).ToList();
                    if (canDredge || !isForced) options.Add(new ChoiceOption(canDredge ? "Draw or dredge" : "Draw a card", value: -1));
                    var ask = new ChoiceRequest(ChoiceType.Mode, player.PlayerId, "What happens instead of drawing a card?", options, others[0].Source.InstanceId);
                    yield return ask;
                    choice = ask.Value;
                }
                if (choice < 0)
                {
                    foreach (var request in Dredge.Draw(state, game, player, history)) yield return request;
                    continue;
                }
                var (source, ability) = others[choice];
                game.Write($"{source.Name} changes how {player.Name} draws.");
                var item = new StackItem(state.NextId++, StackItemKind.Ability, player.PlayerId, source) { SourceSnapshot = new CardSnapshot(source) };
                var context = new EffectContext(game, item, Array.Empty<GameTarget>());
                context.DrawHistory = new DrawHistory { Thieves = history.Thieves, IsFirst = isFirst };
                context.DrawHistory.Used.AddRange(history.Used);
                context.DrawHistory.Used.Add((source, ability.Rule));
                if (ability.Rule.IsOnlyNext) state.RuleEffects.RemoveAll(e => e.Ability == ability);
                foreach (var request in ability.Rule.Instead.Run(context)) yield return request;
                if (state.IsMoveOpen) yield return null;
            }
        }
    }
}

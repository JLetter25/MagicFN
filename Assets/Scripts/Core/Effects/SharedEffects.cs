using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Cards;
using Commander.Core.Engine;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Core.Effects
{
    /// <summary>What the sentences in OracleParser.SharedWords.cs do.</summary>
    internal static class SharedScripts
    {
        /// <summary>"Reveal any number of green cards in your hand. Return an enchantment card from your graveyard to your hand for each card revealed this way."</summary>
        public static IEnumerable<ChoiceRequest> RevealToReturn(EffectContext c, CardFilter what, CardFilter back)
        {
            var (shown, options) = (new List<CardInstance>(), back.FindIn(ZoneType.Graveyard, c).Where(o => o.OwnerId == c.ControllerId).ToList());
            while (shown.Count < options.Count)
            {
                var left = c.Controller.Hand.Where(o => what.Matches(o, c) && !shown.Contains(o)).ToList();
                if (left.Count == 0) break;
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which cards do you reveal ({shown.Count} so far)? Each brings a card back.", left, "Reveal {0}", "Nothing more");
                yield return ask;
                if (ask.CardId == null) break;
                shown.Add(c.State.GetCard(ask.CardId.Value));
            }
            if (shown.Count == 0) yield break;
            c.Game.Write($"{c.Controller.Name} reveals {string.Join(", ", shown.Select(o => o.Name))}.");
            var returned = new List<int>();
            while (returned.Count < shown.Count)
            {
                var ask = ChoiceRequest.ForCards(c.ControllerId, $"{c.Source.Name}: which card returns to your hand?", options.Where(o => !returned.Contains(o.InstanceId)), "Return {0}");
                yield return ask;
                returned.Add(ask.CardId.Value);
            }
            c.Game.MoveCards(returned, ZoneType.Hand);
        }

        /// <summary>Something that begins after the second main phase of the turn, whenever it was cast.</summary>
        public static IEnumerable<ChoiceRequest> AfterSecondMain(EffectContext c, string text, Effect then)
        {
            var count = c.State.MainPhasesThisTurn;
            if (count == 2 && c.State.Step == TurnStep.PostcombatMain) return then.Run(c);
            var second = new TriggerCondition(TriggerType.PostcombatMain) { Fits = (_, x) => x.State.MainPhasesThisTurn == 2 };
            return count >= 2 ? Enumerable.Empty<ChoiceRequest>() : new SetUpTrigger(text, second, then) { IsOnlyThisTurn = true }.Run(c);
        }

        /// <summary>Rolls a die, and does what its table says. Some results allow another roll.</summary>
        /// <param name="plus">What is added to the result, or null.</param>
        /// <param name="again">The first number of each row that lets the player roll once more.</param>
        public static IEnumerable<ChoiceRequest> RollOnTable(EffectContext c, int sides, Amount plus, IReadOnlyList<(int From, int To, Effect Effect)> rows, ISet<int> again)
        {
            var selected = c.Selected.ToList();
            while (true)
            {
                foreach (var request in new RollDice(1, sides) { Plus = plus ?? 0 }.Run(c)) yield return request;
                var result = c.DieResult;
                var row = rows.FirstOrDefault(r => result >= r.From && result <= r.To);
                if (row.Effect == null) yield break;
                foreach (var request in row.Effect.Run(c)) yield return request;
                if (!again.Contains(row.From) || c.Controller.HasLost) yield break;
                var ask = ChoiceRequest.YesOrNo(c.ControllerId, $"{c.Source.Name}: roll again?", c.Source.InstanceId, "Roll again", "Stop");
                yield return ask;
                if (!ask.IsYes) yield break;
                c.Selected.Clear();
                c.Selected.AddRange(selected);
            }
        }
    }
}

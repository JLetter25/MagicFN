using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using Commander.Core.State;

namespace Commander.Table3D
{
    /// <summary>How a question is best answered.</summary>
    public enum QuestionLook
    {
        /// <summary>By reading a few answers.</summary>
        Answers,

        /// <summary>By looking at cards that do not lie open on the table, such as those in a library.</summary>
        Pictures,

        /// <summary>By selecting cards or players on the table.</summary>
        OnTable
    }

    /// <summary>Something the game asks you, sorted for showing it.</summary>
    public sealed class TableQuestion
    {
        internal TableQuestion(QuestionLook look, IReadOnlyList<TableAction> cards, IReadOnlyList<TableAction> others)
        {
            Look = look;
            Cards = cards;
            Others = others;
        }

        public QuestionLook Look { get; }

        /// <summary>The answers that stand for a card.</summary>
        public IReadOnlyList<TableAction> Cards { get; }

        /// <summary>All other answers, such as "Find nothing" or a player. Those that read the same are there once.</summary>
        public IReadOnlyList<TableAction> Others { get; }

        /// <returns>Null when you are not asked anything.</returns>
        internal static TableQuestion Find(Table table)
        {
            if (table.YourDecision != DecisionType.Choice && table.YourDecision != DecisionType.AssignDamage) return null;
            var answers = table.GetActions();
            if (answers.Count == 0) return null;
            var cards = answers.Where(a => table.GetCard(a) != null).ToList();
            var others = answers.Except(cards).GroupBy(a => a.Text).Select(g => g.First()).ToList();
            var look = cards.Any(a => !IsOpen(table.GetCard(a), table.NearSeat)) ? QuestionLook.Pictures
                : cards.Count > 0 || others.Any(a => a.PlayerId != null) ? QuestionLook.OnTable : QuestionLook.Answers;
            return new TableQuestion(look, cards, others);
        }

        /// <summary>True for a card that can be seen and selected on the table.</summary>
        private static bool IsOpen(TableCard card, int nearSeat) => card.Zone == ZoneType.Battlefield || card.Zone == ZoneType.Command || card.Zone == ZoneType.Stack ||
                                                      (card.Zone == ZoneType.Hand && card.SeatId == nearSeat);
    }
}

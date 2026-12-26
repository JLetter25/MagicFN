using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Table3D;

namespace Commander.Tests
{
    /// <summary>Plays at a table as an impatient person without a plan would. It only uses what the screen uses.</summary>
    internal sealed class TableClicker
    {
        private readonly Random _random;

        public TableClicker(int seed)
        {
            _random = new Random(seed);
        }

        /// <summary>How often it had something to decide.</summary>
        public int Decisions { get; private set; }

        public static IEnumerable<TableCard> AllCards(TableView view) => view.Stack.Concat(view.Seats.SelectMany(s =>
            s.CommandZone.Concat(s.Hand).Concat(s.Battlefield).Concat(new[] { s.Library, s.Graveyard, s.Exile }.Where(p => p != null))));

        /// <summary>Does something if there is anything to do.</summary>
        public void Act(Table table)
        {
            if (!table.IsWaitingForYou && (!table.IsResponding || _random.Next(4) > 0)) return;
            var cards = AllCards(table.GetView()).ToList();
            if (table.Picks != null)
            {
                Fight(table, cards);
                return;
            }
            var all = table.GetActions().Concat(cards.SelectMany(table.GetActions)).ToList();
            if (_random.Next(8) == 0) all.AddRange(cards.SelectMany(table.GetManaActions));
            // Something is only taken back when that is the only answer.
            var actions = all.Any(a => !a.IsQuiet) ? all.Where(a => !a.IsQuiet).ToList() : all;
            var button = _random.Next(6) == 0 ? table.SecondButton ?? table.MainButton : table.MainButton;
            if (actions.Count > 0 && (button == null || _random.Next(3) > 0)) table.Submit(actions[_random.Next(actions.Count)]);
            else if (button != null) button.Press();
            else return;
            Decisions++;
        }

        private void Fight(Table table, IReadOnlyList<TableCard> cards)
        {
            if (table.MainButton == null && table.Picks.Undecided.Count == 0) return; // Already sent.
            table.Picks.StartOver();
            // The picks can be wrong together, for example a single creature against menace. Then a later try is without any.
            if (_random.Next(3) > 0)
            {
                foreach (var card in cards.Where(table.CanPick).Where(_ => _random.Next(2) == 0))
                {
                    table.Pick(card);
                    while (table.Picks.Undecided.Count > 0) table.Picks.Choose(table.Picks.Options[_random.Next(table.Picks.Options.Count)]);
                }
            }
            table.MainButton?.Press();
            Decisions++;
        }
    }
}

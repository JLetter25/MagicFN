using System;
using System.Collections.Generic;
using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>What everybody did in numbers: in this turn, in the one before, and in the whole game.</summary>
    internal sealed class StatsPanel : VisualElement
    {
        private const string StyleSheetResource = "StatsPanel";

        private enum Span { Turn, LastTurn, Game }

        private static readonly (Span Value, string Name)[] Spans = { (Span.Turn, "This Turn"), (Span.LastTurn, "Last Turn"), (Span.Game, "Whole Game") };

        private readonly Dictionary<Span, Button> _spans = new Dictionary<Span, Button>();
        private readonly VisualElement _players;
        private TableStats _stats;
        private Func<int, string> _nameOf;
        private Span _span = Span.Game;

        public StatsPanel()
        {
            styleSheets.Add(Styles);
            AddToClassList("window-back");
            name = "stats";
            var window = this.Add(new VisualElement(), "stats-window");
            window.AddToClassList("window");
            var top = window.Add(new VisualElement(), "stats-top");
            top.Add(new Label("Stats"), "title").AddToClassList("stats-title");
            foreach (var span in Spans)
            {
                _spans[span.Value] = top.Add(new Button(() => Show(span.Value)) { text = span.Name, name = "stats-" + span.Value.ToString().ToLowerInvariant() }, "choice");
            }
            top.Add(new VisualElement(), "stats-space");
            top.Add(new Button(Close) { text = "Close", name = "close-stats" }, "primary-button");
            _players = window.Add(new VisualElement(), "stats-players");
            Close();
        }

        public bool IsOpen => style.display == DisplayStyle.Flex;

        public void Close() => style.display = DisplayStyle.None;

        /// <param name="stats">The numbers of now.</param>
        /// <param name="nameOf">What to call a player.</param>
        public void Open(TableStats stats, Func<int, string> nameOf)
        {
            style.display = DisplayStyle.Flex;
            Refresh(stats, nameOf);
        }

        /// <summary>Shows newer numbers, because an online game goes on behind the window.</summary>
        public void Refresh(TableStats stats, Func<int, string> nameOf)
        {
            (_stats, _nameOf) = (stats, nameOf);
            Show(_span);
        }

        private void Show(Span span)
        {
            _span = span;
            foreach (var button in _spans) button.Value.EnableInClassList("choice--on", button.Key == span);
            var players = span == Span.Turn ? _stats.Turn : span == Span.LastTurn ? _stats.LastTurn : _stats.Game;
            _players.Clear();
            for (var i = 0; i < players.Count; i++)
            {
                var player = _players.Add(new VisualElement(), "stats-player");
                player.Add(new Label(_nameOf(i)), "heading").AddToClassList("player-color-" + i);
                AddRows(player, players[i]);
            }
        }

        /// <summary>One line for each number. Those that are zero stay quiet.</summary>
        /// <param name="place">Needs the style sheet of this panel.</param>
        internal static void AddRows(VisualElement place, PlayerStats stats)
        {
            foreach (var kind in PlayerStats.Kinds)
            {
                var row = place.Add(new VisualElement(), "stats-row");
                row.EnableInClassList("stats-row--zero", stats[kind] == 0);
                row.Add(new Label(PlayerStats.NameOf(kind)), "stats-name");
                row.Add(new Label(stats[kind].ToString()), "stats-number");
            }
        }

        internal static StyleSheet Styles => Resources.Load<StyleSheet>(StyleSheetResource);
    }
}

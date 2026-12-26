using Commander.Client;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>Explains on one page how to play, for people who are new to the game or to this client.</summary>
    public sealed class HelpPanel : VisualElement
    {
        public const string StyleSheetResource = "HelpPanel";

        private static readonly (string Title, string[] Lines)[] Parts =
        {
            ("Your turn", new[]
            {
                "Click a glowing card to play it. You can play one land per turn, and your lands pay for everything else by themselves.",
                "Go to Combat, click a creature, and then the player it should attack. Your creatures can usually attack from the turn after they came.",
                "After combat you can play more cards. End Turn passes the turn on."
            }),
            ("When others play", new[]
            {
                "If you can answer what somebody does, your cards glow for a moment and a bar shows the time. Click one, or do nothing. Wait stops the time.",
                "When creatures attack you, click one of yours and then the attacker it should block. Damage you do not block costs you life."
            }),
            ("Reading the table", new[]
            {
                "The round symbols on a card are its abilities. One with a golden edge comes from another card. Point at the card to see what they are called.",
                "The numbers of a creature are its power, and the toughness it has left this turn. They are green when it is stronger than its card says, and red when it is weaker or damaged.",
                "Tokens and lands that are the same share one place, with their number on it. When you attack or block, each click takes one of them.",
                "Colored circles next to a player's name are mana that is not spent yet. It is lost when that part of the turn ends, and then it is also shown above the buttons. A golden ring means that it can only be spent on some things.",
                "Click a card on the table to see everything that it can do, what that costs, and why something is not possible now. Point at a line to see what it could be aimed at."
            }),
            ("How it ends", new[]
            {
                "You usually start at 40 life and are out at 0. In the normal rules you are also out after 21 combat damage from the same commander, or when you have to draw from an empty deck. The last player wins.",
                "Your commander waits next to your cards. If it dies you can bring it back there and cast it again, for 2 more mana each time."
            })
        };

        private static readonly (string Key, string Meaning)[] Keys =
        {
            ("Space", "Press the large button"),
            ("W", "Wait: stop the time to respond"),
            ("E", "Stop at every step, for full control"),
            ("B, 1-4, F", "The full board, one player, or a free view"),
            ("L", "The full log"),
            ("S", "Stats of the turn and the game"),
            ("H", "This page"),
            ("Escape", "Settings")
        };

        public HelpPanel()
        {
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("window-back");
            name = "help";
            var window = this.Add(new VisualElement(), "help-window");
            window.AddToClassList("window");
            var top = window.Add(new VisualElement(), "help-top");
            top.Add(new Label("How to Play"), "title");
            top.Add(new Button(Close) { text = "Close", name = "close-help" }, "primary-button");

            var text = window.Add(new ScrollView(), "help-text");
            foreach (var (title, lines) in Parts)
            {
                text.Add(new Label(title), "heading").AddToClassList("help-part");
                foreach (var line in lines) text.Add(new Label(line), "help-line");
            }
            text.Add(new Label("Keys"), "heading").AddToClassList("help-part");
            var keys = text.Add(new VisualElement(), "help-keys");
            foreach (var (key, meaning) in Keys)
            {
                var row = keys.Add(new VisualElement(), "help-key");
                row.Add(new Label(key), "strong");
                row.Add(new Label(meaning));
            }
            Close();
        }

        public bool IsOpen => style.display == DisplayStyle.Flex;
        public void Open() => style.display = DisplayStyle.Flex;
        public void Close() => style.display = DisplayStyle.None;
    }
}

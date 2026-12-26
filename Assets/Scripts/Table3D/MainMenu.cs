using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Network;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// The first screen: what you can do, your deck with the art of its commander, and which version this is. Decks and
    /// players are chosen in <see cref="MatchMenu"/>, which comes after it.
    /// </summary>
    internal sealed class MainMenu : VisualElement, IDisposable
    {
        private const string StyleSheetResource = "MainMenu";
        private const string ShownClass = "home--shown";
        private const string FirstClass = "home-entry--first";

        /// <summary>What the entries do.</summary>
        public sealed class Actions
        {
            public Action Continue;

            /// <summary>Opens the menu for the match, which is also where friends meet.</summary>
            public Action Play;
            public Action Online;
            public Action Decks;
            public Action Settings;
            public Action Styles;
            public Action Help;

            /// <summary>Null when this app does not update itself.</summary>
            public Action LookForUpdate;
        }

        private readonly MatchMenu _match;
        private readonly OnlinePlay _online;
        private readonly CardArt _art;
        private readonly Func<bool> _canContinue;
        private readonly BackdropImage _background;
        private readonly List<Button> _entries = new List<Button>();
        private readonly Button _continue;
        private readonly Button _lobby;
        private readonly Button _leave;
        private readonly Button _play;
        private readonly Button _playOnline;
        private readonly Label _notice;
        private readonly Button _deck;
        private readonly VisualElement _deckArt;
        private readonly Label _deckName;
        private readonly Label _deckCommanders;
        private readonly ManaCostView _deckColors;
        private readonly Label _deckCredit;
        private readonly Label _version;
        private readonly Label _updateStatus;
        private readonly Button _look;

        /// <param name="match">Knows your deck.</param>
        /// <param name="online">The friends who play along.</param>
        /// <param name="art">For the picture of your commander.</param>
        /// <param name="canContinue">Tells whether a game is waiting at the table.</param>
        /// <param name="actions">What the entries do.</param>
        /// <param name="updates">Tells about a new version, or null.</param>
        public MainMenu(MatchMenu match, OnlinePlay online, CardArt art, Func<bool> canContinue, Actions actions, UpdateBar updates)
        {
            _match = match;
            _online = online;
            _art = art;
            _canContinue = canContinue;
            styleSheets.Add(Resources.Load<StyleSheet>(StyleSheetResource));
            AddToClassList("home");
            name = "main-menu";
            _background = new BackdropImage(this);

            var middle = this.Add(new VisualElement(), "home-middle");
            var left = middle.Add(new VisualElement(), "home-left");
            left.Add(new Wordmark());
            left.Add(new Label("Commander"), "home-format");
            _continue = AddEntry(left, "continue-game", "Continue Game", "Back to the table", actions.Continue);
            _lobby = AddEntry(left, "open-lobby", "Back to the Lobby", "Where everybody chooses a deck", actions.Play);
            _leave = AddEntry(left, "leave-game", "", "", () =>
            {
                _match.Leave();
                ShowState();
            });
            _leave.AddToClassList("home-entry--leave");
            _play = AddEntry(left, "play", "Play", "Against one to three bots", actions.Play);
            _playOnline = AddEntry(left, "play-online", "Play Online", "Host a game, or join a friend with a code", actions.Online);
            AddEntry(left, "open-decks", "Decks", "Look through your decks, or add one from Archidekt", actions.Decks);
            var small = left.Add(new VisualElement(), "home-small");
            small.Add(new Button(actions.Styles) { text = "Mats & Backs", name = "open-styles" }, "plain-button");
            small.Add(new Button(actions.Settings) { text = "Settings", name = "open-settings" }, "plain-button");
            small.Add(new Button(actions.Help) { text = "How to Play", name = "how-to-play" }, "plain-button");
            if (!Application.isEditor) small.Add(new Button(Application.Quit) { text = "Quit", name = "quit" }, "plain-button");
            _notice = left.Add(new Label { name = "home-notice" }, "home-notice");

            // The art stays free of text, as Scryfall asks. What it shows is told below it.
            _deck = middle.Add(new Button(actions.Decks) { name = "home-deck", tooltip = "Open your decks" }, "home-deck");
            _deckArt = _deck.Add(new VisualElement(), "art");
            _deckArt.AddToClassList("home-deck-art");
            _deckCredit = _deck.Add(new Label(), "home-deck-credit");
            var title = _deck.Add(new VisualElement(), "home-deck-title");
            _deckName = title.Add(new Label(), "home-deck-name");
            _deckColors = title.Add(new ManaCostView(), "home-deck-colors");
            _deckCommanders = _deck.Add(new Label(), "home-deck-commanders");

            if (updates != null) Add(updates);

            var bottom = this.Add(new VisualElement(), "home-bottom");
            _version = bottom.Add(new Label { name = "version" }, "strong");
            _updateStatus = bottom.Add(new Label { name = "update-status" }, "note");
            _look = bottom.Add(new Button(actions.LookForUpdate) { text = "Check for Updates", name = "look-for-update" }, "quiet-button");
            _look.style.display = actions.LookForUpdate == null ? DisplayStyle.None : DisplayStyle.Flex;
            bottom.Add(new Button(() => Application.OpenURL(ReleasePage.Address)) { text = "What's New", name = "whats-new", tooltip = "Opens the page with all versions in your browser" }, "quiet-button");
            bottom.Add(new Label("An unofficial fan project. Card images and art are © Wizards of the Coast and come from Scryfall."), "home-credit");
            ShowVersion(isBeta: false, "", canLook: true);

            _match.DeckChanged += ShowDeck;
            Close();
        }

        public void Open()
        {
            Tell("");
            _match.ForgetLeaving();
            ShowState();
            ShowDeck();
            style.display = DisplayStyle.Flex;
            // Added after the first layout, so that it fades in.
            schedule.Execute(() => AddToClassList(ShownClass)).StartingIn(20);
        }

        public void Close()
        {
            style.display = DisplayStyle.None;
            RemoveFromClassList(ShownClass);
        }

        public void Dispose()
        {
            _match.DeckChanged -= ShowDeck;
            _art.Forget(_deckArt);
            _background.Dispose();
        }

        /// <summary>Something to know now, for example before you quit while others are playing.</summary>
        public void Tell(string notice)
        {
            _notice.text = notice;
            _notice.style.display = notice.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        /// <summary>Which entries there are. The first one is what you most likely want.</summary>
        public void ShowState()
        {
            ShowEntry(_continue, _canContinue());
            ShowEntry(_lobby, _online.IsReady);
            ShowEntry(_leave, _online.IsReady);
            _leave.Q<Label>(className: "home-entry-name").text = _match.LeaveText;
            _leave.Q<Label>(className: "home-entry-note").text = _online.IsHost ? "Closes your online game for everybody" : "Leaves the online game";
            ShowEntry(_play, !_online.IsReady);
            ShowEntry(_playOnline, !_online.IsReady);
            var first = _entries.First(e => e.style.display == DisplayStyle.Flex);
            foreach (var entry in _entries) entry.EnableInClassList(FirstClass, entry == first);
        }

        /// <param name="isBeta">This version is still being tried.</param>
        /// <param name="updateStatus">Whether it is the newest one, in a few words, or nothing.</param>
        /// <param name="canLook">False while somebody is looking for a new version, or one has been found.</param>
        public void ShowVersion(bool isBeta, string updateStatus, bool canLook)
        {
            _version.text = $"Version {Application.version}{(isBeta ? " (beta)" : "")}";
            _updateStatus.text = updateStatus;
            _look.SetEnabled(canLook);
        }

        private Button AddEntry(VisualElement parent, string entryName, string text, string note, Action action)
        {
            var entry = parent.Add(new Button(action) { name = entryName }, "home-entry");
            entry.Add(new Label(text), "home-entry-name");
            entry.Add(new Label(note), "home-entry-note");
            entry.style.display = DisplayStyle.Flex;
            _entries.Add(entry);
            return entry;
        }

        private static void ShowEntry(Button entry, bool isShown) => entry.style.display = isShown ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Nothing is shown until its cards are known, which takes a moment after the start.</summary>
        private void ShowDeck()
        {
            var deck = _match.YourDeck;
            var commanders = _match.FindCommanders(deck);
            _deck.EnableInClassList("home-deck--shown", commanders.Count > 0);
            _deck.SetEnabled(commanders.Count > 0);
            if (commanders.Count == 0) return;
            _background.Show(commanders);
            _art.Show(_deckArt, commanders[0]);
            _deckCredit.text = DeckView.GetCredit(commanders[0]);
            _deckName.text = deck.Name;
            _deckCommanders.text = string.Join(" + ", commanders.Select(c => c.Name));
            _deckColors.Show(DeckView.GetColors(commanders));
        }
    }
}

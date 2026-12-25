using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using Commander.Network;
using UnityEngine.UIElements;

namespace Commander.Table3D
{
    /// <summary>
    /// What counts in the next match, always in sight next to the decks. Whoever decides about the match changes the most
    /// important things right here and the rest in the settings. A guest sees everything that the host has set.
    /// </summary>
    internal sealed class MatchPanel : VisualElement
    {
        /// <summary>What can be changed here, so it needs no line of its own below.</summary>
        private const int FactsWithButtons = 4;

        private readonly GameSetup _setup;
        private readonly Action _onChange;
        private readonly Action _onMore;
        private readonly Label _note;
        private readonly ScrollView _rows;
        private string _shown;

        /// <param name="setup">Has the settings of the next match.</param>
        /// <param name="onChange">After a change.</param>
        /// <param name="onMore">Opens all settings.</param>
        public MatchPanel(GameSetup setup, Action onChange, Action onMore)
        {
            _setup = setup;
            _onChange = onChange;
            _onMore = onMore;
            name = "match-panel";
            AddToClassList("panel");
            this.Add(new Label("This match"), "heading").AddToClassList("match-title");
            _note = this.Add(new Label { name = "match-note" }, "note");
            _rows = this.Add(new ScrollView(), "match-rows");
        }

        /// <param name="isGuest">True when somebody else decides about the match.</param>
        /// <param name="lobby">What the host has told, or null.</param>
        /// <param name="isGameWaiting">True when there is a game that was started with other settings.</param>
        public void Show(bool isGuest, Lobby lobby, bool isGameWaiting)
        {
            var host = lobby?.Players.FirstOrDefault()?.Name;
            var facts = isGuest ? lobby?.Rules ?? new MatchFact[0] : _setup.Match.Describe();
            // Only made anew after a change, because news about the others must not take a click away.
            var shown = $"{isGuest}|{host}|{isGameWaiting}|{string.Join("|", facts.Select(f => $"{f.Name}={f.Value}"))}";
            if (shown == _shown) return;
            _shown = shown;

            _note.text = isGuest ? host == null ? "Waiting for the host..." : $"{host} decides about these."
                : isGameWaiting ? "For the next game. Only the time to respond counts at once." : "The same for everybody.";
            var place = _rows.scrollOffset;
            _rows.Clear();
            if (!isGuest) AddButtons(_setup.Match);
            foreach (var fact in facts.Skip(isGuest ? 0 : FactsWithButtons)) AddFact(fact);
            if (!isGuest) _rows.Add(new Button(_onMore) { text = "More Match Settings", name = "more-match-settings" }, "plain-button").AddToClassList("match-more");
            _rows.scrollOffset = place;
        }

        private void AddButtons(MatchSettings match)
        {
            AddChoices("Starting life", "life", MatchChoices.GetLives(match.StartingLife), match.StartingLife, value => match.StartingLife = value);
            AddChoices("Time to respond", "response", MatchChoices.ResponseTimes, match.ResponseSeconds, value => match.ResponseSeconds = value);
            AddChoices("Highest bracket", "bracket", MatchChoices.Brackets, match.HighestBracket, value => match.HighestBracket = value);
            _rows.Add(new Label(MatchChoices.ExplainBrackets(match.HighestBracket)) { name = "match-brackets" }, "note").AddToClassList("match-explanation");
            AddChoices("Officially banned cards", "banned", MatchChoices.BannedCards, match.AllowsBannedCards, value => match.AllowsBannedCards = value);
        }

        private void AddChoices<T>(string text, string id, IReadOnlyList<(T Value, string Name)> choices, T chosen, Action<T> set)
        {
            _rows.Add(new Label(text), "match-name");
            var row = _rows.Add(new VisualElement(), "match-choices");
            foreach (var choice in choices)
            {
                var button = row.Add(new Button(() =>
                {
                    set(choice.Value);
                    _onChange();
                }) { text = choice.Name, name = $"match-{id}-{choice.Value}".ToLowerInvariant() }, "choice");
                button.AddToClassList("match-choice");
                button.EnableInClassList("choice--on", EqualityComparer<T>.Default.Equals(choice.Value, chosen));
            }
        }

        /// <summary>What differs from a normal game stands out.</summary>
        private void AddFact(MatchFact fact)
        {
            var row = _rows.Add(new VisualElement(), "match-fact");
            row.EnableInClassList("match-fact--changed", fact.IsChanged);
            row.Add(new Label(fact.Name), "match-fact-name");
            row.Add(new Label(fact.Value), "match-fact-value");
        }
    }
}

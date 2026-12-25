using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>
    /// What is settled before a game: which deck you play, how many bots there are, and what they play. A bot has a
    /// practice deck unless you give it another one.
    /// </summary>
    public sealed class GameSetup
    {
        private const int NamedBannedCards = 3;

        private readonly Pick[] _picks = new Pick[GameEngine.MaximumPlayers];

        private sealed class Pick
        {
            public DeckList Deck;
            public IReadOnlyDictionary<string, CardDefinition> Cards;
        }

        /// <summary>You and the bots.</summary>
        public int PlayerCount { get; private set; } = GameEngine.MinimumPlayers;

        /// <summary>Who gets the next deck that is chosen: you, unless you have selected a bot.</summary>
        public int ChoosingPlayer { get; private set; } = TableGame.You;

        /// <summary>The rules of the next game.</summary>
        public MatchSettings Match { get; set; } = new MatchSettings();

        /// <summary>
        /// You need a deck of your own, so that nobody ends up at the table with cards they never saw. Nobody may have a
        /// banned card.
        /// </summary>
        public bool CanStart => HasDeck(TableGame.You) && BanProblem == null;

        /// <summary>Whose deck has banned cards and which, or null.</summary>
        private string BanProblem
        {
            get
            {
                for (var player = 0; player < PlayerCount; player++)
                {
                    var pick = _picks[player];
                    if (pick == null && player == TableGame.You) continue;
                    var banned = Match.FindBannedCards(pick?.Deck ?? CreatePracticeDeck(player), pick?.Cards);
                    if (banned.Count == 0) continue;
                    var names = string.Join(", ", banned.Take(NamedBannedCards)) + (banned.Count > NamedBannedCards ? $" and {banned.Count - NamedBannedCards} more" : "");
                    return $"{(player == TableGame.You ? "Your deck" : $"The deck of {GetPlayerName(player)}")} has banned cards: {names}. " +
                           "Choose another deck, or change the match settings.";
                }
                return null;
            }
        }

        /// <summary>What to do next.</summary>
        public string Hint => ChoosingPlayer != TableGame.You
            ? $"Open a deck on the left to give it to {GetPlayerName(ChoosingPlayer)}. Select You to go back to your own deck."
            : BanProblem is string problem ? problem
            : CanStart ? "Ready. To choose what a bot plays, select the bot first."
            : "Open a deck on the left, look through it, then select Play This Deck.";

        /// <summary>The practice decks that the bots of this game play. Their cards have to be looked up before it starts.</summary>
        public IReadOnlyList<DeckList> PracticeDecks => Bots.Where(b => !HasDeck(b)).Select(CreatePracticeDeck).ToList();

        private IEnumerable<int> Bots => Enumerable.Range(1, PlayerCount - 1);

        /// <summary>The name in the game. The person at the screen is "You" wherever it is not part of a sentence.</summary>
        public static string GetPlayerName(int player) => player == TableGame.You ? "Player 1" : "Bot " + player;

        public bool HasDeck(int player) => _picks[player] != null;

        /// <summary>The name of the player's deck, or null if you have not chosen one.</summary>
        public string GetDeckName(int player) => _picks[player]?.Deck.Name ?? (player == TableGame.You ? null : CreatePracticeDeck(player).Name);

        /// <summary>Bots that drop out keep their deck, in case they come back.</summary>
        public void SetPlayerCount(int count)
        {
            if (count < GameEngine.MinimumPlayers || count > GameEngine.MaximumPlayers) throw new ArgumentOutOfRangeException(nameof(count));
            PlayerCount = count;
            if (ChoosingPlayer >= count) ChoosingPlayer = TableGame.You;
        }

        public void SelectPlayer(int player)
        {
            if (player < 0 || player >= PlayerCount) throw new ArgumentOutOfRangeException(nameof(player));
            ChoosingPlayer = player;
        }

        /// <summary>Gives the selected player this deck.</summary>
        /// <param name="deck">The deck.</param>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>, as the Scryfall client returns it.</param>
        public void Choose(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards) => _picks[ChoosingPlayer] = new Pick { Deck = deck, Cards = cards };

        /// <summary>Gives the selected bot its practice deck back.</summary>
        public void TakeBack()
        {
            if (ChoosingPlayer != TableGame.You) _picks[ChoosingPlayer] = null;
        }

        /// <summary>One seat per player, with you in the first one.</summary>
        /// <param name="practiceCards">
        /// Card data for <see cref="PracticeDecks"/>. A bot whose cards are not all there, as without a connection, gets a
        /// simpler built-in deck that has no pictures.
        /// </param>
        public IReadOnlyList<PlayerSeat> CreateSeats(IReadOnlyDictionary<string, CardDefinition> practiceCards) =>
            Enumerable.Range(0, PlayerCount).Select(player => CreateSeat(player, practiceCards)).ToList();

        private PlayerSeat CreateSeat(int player, IReadOnlyDictionary<string, CardDefinition> practiceCards)
        {
            var name = GetPlayerName(player);
            if (_picks[player] is Pick pick) return PlayerSeat.FromDeck(name, pick.Deck, pick.Cards);
            var practice = CreatePracticeDeck(player);
            return practice.AllEntries.All(e => practiceCards.ContainsKey(e.LookupKey))
                ? PlayerSeat.FromDeck(name, practice, practiceCards)
                : MockDecks.CreateSeat(player - 1, name);
        }

        /// <summary>The ready-made decks in order, without those that somebody has chosen.</summary>
        private DeckList CreatePracticeDeck(int bot)
        {
            var chosen = _picks.Take(PlayerCount).Where(p => p != null).Select(p => p.Deck.SourceId).ToList();
            var decks = Core.Engine.PracticeDecks.CreateAll().Where(d => !chosen.Contains(d.SourceId)).ToList();
            return decks[(bot - 1) % decks.Count];
        }
    }
}

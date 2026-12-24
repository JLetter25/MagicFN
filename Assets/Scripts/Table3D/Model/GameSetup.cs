using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>What is settled before a game: how many players there are, and which deck each of them plays.</summary>
    public sealed class GameSetup
    {
        private readonly Pick[] _picks = new Pick[GameEngine.MaximumPlayers];

        private sealed class Pick
        {
            public DeckList Deck;
            public IReadOnlyDictionary<string, CardDefinition> Cards;
        }

        public int PlayerCount { get; private set; } = GameEngine.MinimumPlayers;

        /// <summary>The player, counted from 0, who gets the next deck that is chosen.</summary>
        public int ChoosingPlayer { get; private set; }

        /// <summary>A game needs at least one chosen deck, so nobody ends up at the table with a deck they never saw.</summary>
        public bool CanStart => Players.Any(HasDeck);

        /// <summary>What to do next, or what is still missing.</summary>
        public string Hint
        {
            get
            {
                if (!CanStart) return "Open a deck on the left, look through it, then choose who plays it.";
                var missing = Players.Where(p => !HasDeck(p)).Select(GetPlayerName).ToList();
                return missing.Count == 0 ? "Everyone has a deck. To change one, select the player and choose again."
                    : $"No deck yet: {string.Join(", ", missing)}. Without one, they play a simple built-in deck that has no card pictures.";
            }
        }

        private IEnumerable<int> Players => Enumerable.Range(0, PlayerCount);

        public static string GetPlayerName(int player) => "Player " + (player + 1);

        /// <summary>Null while the player has no deck.</summary>
        public DeckList GetDeck(int player) => _picks[player]?.Deck;

        /// <summary>Players who drop out keep their deck, in case they come back.</summary>
        public void SetPlayerCount(int count)
        {
            if (count < GameEngine.MinimumPlayers || count > GameEngine.MaximumPlayers) throw new ArgumentOutOfRangeException(nameof(count));
            PlayerCount = count;
            if (ChoosingPlayer >= count || HasDeck(ChoosingPlayer)) MoveOn();
        }

        public void SelectPlayer(int player)
        {
            if (player < 0 || player >= PlayerCount) throw new ArgumentOutOfRangeException(nameof(player));
            ChoosingPlayer = player;
        }

        /// <summary>Gives the choosing player this deck. Then it is the turn of the next player without one.</summary>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>, as the Scryfall client returns it.</param>
        public void Choose(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards)
        {
            _picks[ChoosingPlayer] = new Pick { Deck = deck, Cards = cards };
            MoveOn();
        }

        /// <summary>One seat per player, with a built-in deck for those who have none.</summary>
        public IReadOnlyList<PlayerSeat> CreateSeats() => Players.Select(p => _picks[p] is Pick pick
            ? PlayerSeat.FromDeck(GetPlayerName(p), pick.Deck, pick.Cards)
            : MockDecks.CreateSeat(p, GetPlayerName(p))).ToList();

        private bool HasDeck(int player) => _picks[player] != null;

        private void MoveOn()
        {
            var next = Players.Where(p => !HasDeck(p)).DefaultIfEmpty(-1).First();
            if (next >= 0) ChoosingPlayer = next;
            else if (ChoosingPlayer >= PlayerCount) ChoosingPlayer = 0;
        }
    }
}

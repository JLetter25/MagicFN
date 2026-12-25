using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>
    /// What is settled before a game: which deck you play, who else plays, and what the bots play. A bot has a practice deck
    /// unless you give it another one. Guests from other computers choose their own decks. They sit between you and the bots.
    /// </summary>
    public sealed class GameSetup
    {
        private const int NamedBannedCards = 3;

        private readonly Pick[] _picks = new Pick[GameEngine.MaximumPlayers];

        private readonly List<Guest> _guests = new List<Guest>();

        /// <summary>Somebody who plays from another computer.</summary>
        public sealed class Guest
        {
            public Guest(string name)
            {
                Name = name;
            }

            public string Name { get; }

            /// <summary>Null until the guest has chosen one.</summary>
            public DeckList Deck { get; private set; }
            public IReadOnlyDictionary<string, CardDefinition> Cards { get; private set; }

            public void Choose(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards) => (Deck, Cards) = (deck, cards);
        }

        private sealed class Pick
        {
            public DeckList Deck;
            public IReadOnlyDictionary<string, CardDefinition> Cards;
        }

        /// <summary>You, the guests and the bots.</summary>
        public int PlayerCount { get; private set; } = GameEngine.MinimumPlayers;

        /// <summary>Who gets the next deck that is chosen: you, unless you have selected a bot.</summary>
        public int ChoosingPlayer { get; private set; } = TableGame.You;

        /// <summary>The rules of the next game.</summary>
        public MatchSettings Match { get; set; } = new MatchSettings();

        /// <summary>Of the tokens that the cards of the next game can make, or null.</summary>
        public TokenPictures TokenPictures { get; set; }

        /// <summary>What others call you in an online game.</summary>
        public string YourName { get; set; } = "Player 1";

        /// <summary>In the order in which they sit, from player 1 on.</summary>
        public IReadOnlyList<Guest> Guests => _guests;

        /// <summary>Gives a guest the place of a bot, or a new one when there is no bot.</summary>
        /// <returns>False when everybody at a full table is a person.</returns>
        public bool AddGuest(Guest guest)
        {
            if (_guests.Count + 1 >= GameEngine.MaximumPlayers) return false;
            _guests.Add(guest);
            PlayerCount = Math.Max(PlayerCount, _guests.Count + 1);
            KeepChoiceValid();
            return true;
        }

        /// <summary>The place goes away with the guest, unless only you would be left.</summary>
        public void RemoveGuest(Guest guest)
        {
            if (!_guests.Remove(guest)) return;
            PlayerCount = Math.Max(GameEngine.MinimumPlayers, PlayerCount - 1);
            KeepChoiceValid();
        }

        /// <summary>For a game on this computer alone.</summary>
        public void RemoveGuests()
        {
            while (_guests.Count > 0) RemoveGuest(_guests[_guests.Count - 1]);
        }

        public Guest FindGuest(int player) => player >= 1 && player <= _guests.Count ? _guests[player - 1] : null;

        private void KeepChoiceValid()
        {
            if (ChoosingPlayer >= PlayerCount || FindGuest(ChoosingPlayer) != null) ChoosingPlayer = TableGame.You;
        }

        /// <summary>
        /// Every person needs a deck of their own, so that nobody ends up at the table with cards they never saw. Every deck has
        /// to fit the match.
        /// </summary>
        public bool CanStart => HasDeck(TableGame.You) && _guests.All(g => g.Deck != null) && DeckProblem == null;

        /// <summary>The first problem with anybody's deck and what to do about it, or null.</summary>
        private string DeckProblem => Enumerable.Range(0, PlayerCount).Select(p => FindProblem(p, isYours: p == TableGame.You)).FirstOrDefault(p => p != null) is string problem
            ? problem + " Choose another deck, or change the match settings." : null;

        /// <summary>Why the player's deck may not be played in this match, or null when it may or there is none.</summary>
        /// <param name="player">Whose deck.</param>
        /// <param name="isYours">Whether the player is the one who reads this.</param>
        public string FindProblem(int player, bool isYours)
        {
            var deck = FindDeck(player);
            if (deck == null) return null;
            var cards = GetPick(player)?.Cards;
            var whose = isYours ? "Your deck" : $"The deck of {NameOf(player)}";
            var problems = new List<string>();
            var banned = Match.FindBannedCards(deck, cards);
            if (banned.Count > 0)
            {
                var names = string.Join(", ", banned.Take(NamedBannedCards)) + (banned.Count > NamedBannedCards ? $" and {banned.Count - NamedBannedCards} more" : "");
                problems.Add($"{whose} has banned cards: {names}.");
            }
            var report = BracketReport.Create(deck, cards);
            if (report.Bracket > Match.HighestBracket) problems.Add(ExplainLimit(whose, report, isYours));
            return problems.Count == 0 ? null : string.Join(" ", problems);
        }

        private string ExplainLimit(string whose, BracketReport report, bool isYours)
        {
            var limit = Match.HighestBracket == CommanderBrackets.Lowest ? "only bracket 1" : $"brackets {MatchSettings.DescribeBrackets(Match.HighestBracket)}";
            var why = report.LowestPossible > Match.HighestBracket ? $"It has {report.Reason}." : isYours ? "You gave it that bracket yourself." : "Its owner gave it that bracket.";
            return $"{whose} is {report.Label}, and this match is for {limit}. {why}";
        }

        /// <summary>A short name for the bracket of the player's deck, such as "bracket 3+", or null while there is no deck.</summary>
        public string GetBracketLabel(int player) => FindDeck(player) is DeckList deck ? BracketReport.Create(deck, GetPick(player)?.Cards).Label.Replace(" or higher", "+") : null;

        /// <summary>
        /// With a limit, people should know whose deck was only judged by its cards. It is no reason not to play, because a limit
        /// is an agreement and not a proof.
        /// </summary>
        private string UnstatedBrackets
        {
            get
            {
                if (Match.HighestBracket == CommanderBrackets.Highest) return "";
                var unstated = Enumerable.Range(0, PlayerCount).Where(p => !IsBot(p) && !BracketReport.Create(FindDeck(p), GetPick(p).Cards).IsStated).ToList();
                return unstated.Count == 0 ? "" : unstated[0] == TableGame.You ? " You have not said which bracket your deck is, so only its cards were checked."
                    : $" {NameOf(unstated[0])} has not said which bracket their deck is, so only its cards were checked.";
            }
        }

        /// <summary>What to do next.</summary>
        public string Hint => ChoosingPlayer != TableGame.You
            ? $"Open a deck on the left to give it to {GetPlayerName(ChoosingPlayer)}. Select You to go back to your own deck."
            : DeckProblem is string problem ? problem
            : HasDeck(TableGame.You) && _guests.FirstOrDefault(g => g.Deck == null) is Guest waiting ? $"{waiting.Name} is still choosing a deck."
            : CanStart ? "Ready. To choose what a bot plays, select the bot first." + UnstatedBrackets
            : "Open a deck on the left, look through it, then select Play This Deck.";

        /// <summary>The practice decks that the bots of this game play. Their cards have to be looked up before it starts.</summary>
        public IReadOnlyList<DeckList> PracticeDecks => Bots.Where(b => !HasDeck(b)).Select(CreatePracticeDeck).ToList();

        private IEnumerable<int> Bots => Enumerable.Range(1, PlayerCount - 1).Where(IsBot);

        public bool IsBot(int player) => player > _guests.Count;

        private Pick GetPick(int player) =>
            FindGuest(player) is Guest guest ? guest.Deck == null ? null : new Pick { Deck = guest.Deck, Cards = guest.Cards } : _picks[player];

        /// <summary>The name in the game. The person at the screen is "You" wherever it is not part of a sentence.</summary>
        public static string GetPlayerName(int player) => player == TableGame.You ? "Player 1" : "Bot " + player;

        /// <summary>What to call a player before and in the next game.</summary>
        public string NameOf(int player) => FindGuest(player)?.Name ?? (player == TableGame.You ? YourName : GetPlayerName(player));

        public bool HasDeck(int player) => GetPick(player) != null;

        /// <summary>The deck that was chosen for the player, or null.</summary>
        public DeckList GetDeck(int player) => GetPick(player)?.Deck;

        /// <summary>The deck that the player has in the next game, which can be a practice deck, or null if a person has not chosen one.</summary>
        public DeckList FindDeck(int player) => GetDeck(player) ?? (IsBot(player) ? CreatePracticeDeck(player) : null);

        /// <summary>Stands for a player who has no picture. Players whose names only differ by their number stay apart.</summary>
        public static string GetInitials(string name) =>
            name.Length > 1 && char.IsDigit(name[name.Length - 1]) ? name.Substring(0, 1) + name[name.Length - 1] : name.Substring(0, 1);

        /// <summary>The name of the player's deck, or null if a person has not chosen one.</summary>
        public string GetDeckName(int player) => FindDeck(player)?.Name;

        /// <summary>Bots that drop out keep their deck, in case they come back.</summary>
        public void SetPlayerCount(int count)
        {
            if (count < GameEngine.MinimumPlayers || count > GameEngine.MaximumPlayers) throw new ArgumentOutOfRangeException(nameof(count));
            PlayerCount = Math.Max(count, _guests.Count + 1);
            KeepChoiceValid();
        }

        public void SelectPlayer(int player)
        {
            if (player < 0 || player >= PlayerCount || FindGuest(player) != null) throw new ArgumentOutOfRangeException(nameof(player));
            ChoosingPlayer = player;
        }

        /// <summary>Gives the selected player this deck.</summary>
        /// <param name="deck">The deck.</param>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>, as the Scryfall client returns it.</param>
        public void Choose(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards) => _picks[ChoosingPlayer] = new Pick { Deck = deck, Cards = cards };

        /// <summary>Notes what the owner says about a deck, for you and the bots that have it.</summary>
        /// <param name="deckId">See <see cref="DeckList.SourceId"/>.</param>
        /// <param name="bracket">One of the official brackets, or null.</param>
        public void SetBracket(string deckId, int? bracket)
        {
            foreach (var pick in _picks.Where(p => p?.Deck.SourceId == deckId)) pick.Deck.StatedBracket = bracket;
        }

        /// <summary>Gives the selected bot its practice deck back.</summary>
        public void TakeBack()
        {
            if (ChoosingPlayer != TableGame.You) _picks[ChoosingPlayer] = null;
        }

        /// <summary>The cards of everybody who plays in the next game.</summary>
        /// <param name="practiceCards">See <see cref="CreateSeats"/>.</param>
        public IEnumerable<CardDefinition> FindAllCards(IReadOnlyDictionary<string, CardDefinition> practiceCards) =>
            Enumerable.Range(0, PlayerCount).Select(GetPick).Where(p => p != null).SelectMany(p => p.Cards.Values).Concat(practiceCards.Values);

        /// <summary>What the engine needs to know about the next game, apart from who plays.</summary>
        public GameOptions CreateOptions() => new GameOptions { Rules = Match.CreateRules(), TokenPictures = TokenPictures, SkipsFaults = true };

        /// <summary>One seat per player, with you in the first one.</summary>
        /// <param name="practiceCards">
        /// Card data for <see cref="PracticeDecks"/>. A bot whose cards are not all there, as without a connection, gets a
        /// simpler built-in deck that has no pictures.
        /// </param>
        public IReadOnlyList<PlayerSeat> CreateSeats(IReadOnlyDictionary<string, CardDefinition> practiceCards) =>
            Enumerable.Range(0, PlayerCount).Select(player => CreateSeat(player, practiceCards)).ToList();

        private PlayerSeat CreateSeat(int player, IReadOnlyDictionary<string, CardDefinition> practiceCards)
        {
            var name = NameOf(player);
            if (GetPick(player) is Pick pick) return PlayerSeat.FromDeck(name, pick.Deck, pick.Cards);
            var practice = CreatePracticeDeck(player);
            return practice.AllEntries.All(e => practiceCards.ContainsKey(e.LookupKey))
                ? PlayerSeat.FromDeck(name, practice, practiceCards)
                : MockDecks.CreateSeat(player - 1, name);
        }

        /// <summary>The ready-made decks in order, without those that somebody has chosen.</summary>
        private DeckList CreatePracticeDeck(int bot)
        {
            var chosen = Enumerable.Range(0, PlayerCount).Select(GetPick).Where(p => p != null).Select(p => p.Deck.SourceId).ToList();
            var decks = Core.Engine.PracticeDecks.CreateAll().Where(d => !chosen.Contains(d.SourceId)).ToList();
            return decks[(bot - 1) % decks.Count];
        }
    }
}

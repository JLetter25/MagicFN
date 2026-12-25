using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>One thing that was agreed on for a match, in words.</summary>
    public sealed class MatchFact
    {
        public MatchFact(string name, string value, bool isChanged)
        {
            Name = name;
            Value = value;
            IsChanged = isChanged;
        }

        public string Name { get; }
        public string Value { get; }

        /// <summary>True when it differs from a normal game.</summary>
        public bool IsChanged { get; }
    }

    /// <summary>What the buttons for the match offer, in the lobby and in the settings.</summary>
    public static class MatchChoices
    {
        public static readonly IReadOnlyList<(MulliganRule Value, string Name)> Mulligans = new[]
        {
            (MulliganRule.Official, "Official"), (MulliganRule.FirstIsFree, "First one free"), (MulliganRule.AllAreFree, "All free"), (MulliganRule.None, "None")
        };

        public static readonly IReadOnlyList<(int Value, string Name)> TurnTimes = new[] { (0, "Off"), (60, "1 min"), (120, "2 min"), (180, "3 min"), (300, "5 min") };
        public static readonly IReadOnlyList<(int Value, string Name)> ResponseTimes = new[] { (3, "3 s"), (6, "6 s"), (10, "10 s"), (0, "No limit") };
        public static readonly IReadOnlyList<(bool Value, string Name)> BannedCards = new[] { (false, "Not allowed"), (true, "Allowed") };

        public static readonly IReadOnlyList<(int Value, string Name)> Brackets = new[] { CommanderBrackets.Highest, 4, 3, 2, CommanderBrackets.Lowest }
            .Select(b => (b, b == CommanderBrackets.Highest ? "All" : b.ToString())).ToArray();

        /// <summary>Says below the choice that lower brackets are welcome, too.</summary>
        public static string ExplainBrackets(int highest) => highest == CommanderBrackets.Highest ? "Every deck can play."
            : highest == CommanderBrackets.Lowest ? "Only decks of bracket 1 can play."
            : $"Decks of brackets {MatchSettings.DescribeBrackets(highest)} can play. Lower ones are always fine.";

        /// <summary>The usual amounts, and the chosen one if it is another.</summary>
        public static IReadOnlyList<(int Value, string Name)> GetLives(int chosen) =>
            new[] { 20, 30, 40, 60, chosen }.Distinct().OrderBy(l => l).Select(l => (l, l.ToString())).ToArray();
    }

    /// <summary>What you agree on before a game. A new one has the official rules and no turn timer.</summary>
    public sealed class MatchSettings
    {
        public const int MostCommanderDamage = 60;
        public const int MostPoison = 30;
        public const int MostTimeOuts = 5;

        /// <summary>The shortest one leaves time to read a card. 0 is no timer.</summary>
        public const int ShortestTurn = 15;
        public const int LongestTurn = 3600;

        public const int MostStartingLife = 120;

        /// <summary>In seconds.</summary>
        public const int LongestResponse = 60;

        /// <summary>In <see cref="ToText"/>. Before it was agreed on for a match, it was saved with the same name in <see cref="LocalSettings"/>.</summary>
        private const string ResponseName = "response-time";

        private int _startingLife = MatchRules.OfficialStartingLife;
        private int _responseSeconds = 6;
        private int _highestBracket = CommanderBrackets.Highest;
        private int _commanderDamage = MatchRules.OfficialCommanderDamage;
        private int _poison = MatchRules.OfficialPoison;
        private int _turnSeconds;
        private int _timeOuts = 2;
        private IReadOnlyList<string> _bannedCards = Array.Empty<string>();

        public int StartingLife { get => _startingLife; set => _startingLife = Clamp(value, 1, MostStartingLife); }

        /// <summary>How long everybody has to respond to somebody else, or 0 for as long as they like.</summary>
        public int ResponseSeconds { get => _responseSeconds; set => _responseSeconds = Clamp(value, 0, LongestResponse); }

        /// <summary>Decks up to this one of the official brackets may play. <see cref="CommanderBrackets.Highest"/> allows all.</summary>
        public int HighestBracket { get => _highestBracket; set => _highestBracket = Clamp(value, CommanderBrackets.Lowest, CommanderBrackets.Highest); }

        public MulliganRule Mulligans { get; set; }

        /// <summary>Whether enough damage by one commander makes a player lose.</summary>
        public bool HasCommanderDamage { get; set; } = true;
        public int CommanderDamage { get => _commanderDamage; set => _commanderDamage = Clamp(value, 1, MostCommanderDamage); }

        /// <summary>Whether enough poison counters make a player lose.</summary>
        public bool HasPoison { get; set; } = true;
        public int Poison { get => _poison; set => _poison = Clamp(value, 1, MostPoison); }

        /// <summary>How long you may think in one turn, or 0 for as long as you like.</summary>
        public int TurnSeconds { get => _turnSeconds; set => _turnSeconds = value <= 0 ? 0 : Clamp(value, ShortestTurn, LongestTurn); }

        /// <summary>How often per game you get more time when it has run out.</summary>
        public int TimeOuts { get => _timeOuts; set => _timeOuts = Clamp(value, 0, MostTimeOuts); }

        /// <summary>Whether decks may have cards that are banned in Commander.</summary>
        public bool AllowsBannedCards { get; set; }

        /// <summary>Names of cards that you do not want in this game, on top of the official list.</summary>
        public IReadOnlyList<string> BannedCards
        {
            get => _bannedCards;
            set => _bannedCards = value.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public MatchRules CreateRules() => new MatchRules(Mulligans, HasPoison ? Poison : (int?)null, HasCommanderDamage ? CommanderDamage : (int?)null, StartingLife);

        /// <summary>Everything that was agreed on, for a list that all players see. The first ones matter most.</summary>
        public IReadOnlyList<MatchFact> Describe()
        {
            var official = new MatchSettings();
            return new[]
            {
                new MatchFact("Starting life", StartingLife.ToString(), StartingLife != official.StartingLife),
                new MatchFact("Time to respond", ResponseSeconds == 0 ? "No limit" : $"{ResponseSeconds} seconds", ResponseSeconds != official.ResponseSeconds),
                new MatchFact("Brackets", DescribeBrackets(HighestBracket), HighestBracket != official.HighestBracket),
                new MatchFact("Banned cards", AllowsBannedCards ? "Allowed" : "Not allowed", AllowsBannedCards),
                new MatchFact("Also banned", BannedCards.Count == 0 ? "Nothing" : string.Join(", ", BannedCards), BannedCards.Count > 0),
                new MatchFact("Turn timer", TurnSeconds == 0 ? "Off" : $"{FormatTime(TurnSeconds)}, {TimeOuts} time-out{(TimeOuts == 1 ? "" : "s")}", TurnSeconds > 0),
                new MatchFact("Mulligans", MatchChoices.Mulligans.First(m => m.Value == Mulligans).Name, Mulligans != official.Mulligans),
                new MatchFact("Commander damage", HasCommanderDamage ? $"{CommanderDamage} to lose" : "Off", !HasCommanderDamage || CommanderDamage != official.CommanderDamage),
                new MatchFact("Poison", HasPoison ? $"{Poison} to lose" : "Off", !HasPoison || Poison != official.Poison)
            };
        }

        /// <summary>Which decks may play. It names the lower brackets, so that nobody has to ask whether they are welcome.</summary>
        public static string DescribeBrackets(int highest) => highest >= CommanderBrackets.Highest ? "All"
            : highest == CommanderBrackets.Lowest ? "Only 1" : highest == 2 ? "1 and 2" : $"1 to {highest}";

        /// <summary>For example "1:30".</summary>
        public static string FormatTime(float seconds)
        {
            var whole = (int)Math.Ceiling(seconds);
            return $"{whole / 60}:{whole % 60:00}";
        }

        /// <summary>The cards of a deck that may not be played, by name.</summary>
        /// <param name="deck">The deck.</param>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>. Without it only names can be compared.</param>
        public IReadOnlyList<string> FindBannedCards(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards = null)
        {
            bool IsBanned(CardEntry entry)
            {
                CardDefinition card = null;
                cards?.TryGetValue(entry.LookupKey, out card);
                if (!AllowsBannedCards && card?.CommanderLegality == "banned") return true;
                return BannedCards.Any(name => string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase) || card?.HasName(name) == true);
            }
            return deck.AllEntries.Where(IsBanned).Select(e => e.Name).Distinct().ToList();
        }

        public string ToText()
        {
            var text = new SettingsText();
            text.Set("starting-life", StartingLife);
            text.Set(ResponseName, ResponseSeconds);
            text.Set("highest-bracket", HighestBracket);
            text.Set("mulligans", (int)Mulligans);
            text.Set("has-commander-damage", HasCommanderDamage);
            text.Set("commander-damage", CommanderDamage);
            text.Set("has-poison", HasPoison);
            text.Set("poison", Poison);
            text.Set("turn-seconds", TurnSeconds);
            text.Set("time-outs", TimeOuts);
            text.Set("allows-banned-cards", AllowsBannedCards);
            text.Set("banned-cards", BannedCards);
            return text.ToString();
        }

        /// <param name="saved">From <see cref="ToText"/>.</param>
        /// <param name="savedLocal">The saved <see cref="LocalSettings"/>, which had the time to respond in older versions.</param>
        public static MatchSettings FromText(string saved, string savedLocal = null)
        {
            var text = new SettingsText(saved);
            var settings = new MatchSettings();
            settings.StartingLife = text.Get("starting-life", settings.StartingLife);
            settings.ResponseSeconds = text.Get(ResponseName, new SettingsText(savedLocal).Get(ResponseName, settings.ResponseSeconds));
            settings.HighestBracket = text.Get("highest-bracket", settings.HighestBracket);
            var mulligans = (MulliganRule)text.Get("mulligans", 0);
            if (Enum.IsDefined(typeof(MulliganRule), mulligans)) settings.Mulligans = mulligans;
            settings.HasCommanderDamage = text.Get("has-commander-damage", settings.HasCommanderDamage);
            settings.CommanderDamage = text.Get("commander-damage", settings.CommanderDamage);
            settings.HasPoison = text.Get("has-poison", settings.HasPoison);
            settings.Poison = text.Get("poison", settings.Poison);
            settings.TurnSeconds = text.Get("turn-seconds", settings.TurnSeconds);
            settings.TimeOuts = text.Get("time-outs", settings.TimeOuts);
            settings.AllowsBannedCards = text.Get("allows-banned-cards", settings.AllowsBannedCards);
            settings.BannedCards = text.GetLines("banned-cards");
            return settings;
        }

        private static int Clamp(int value, int least, int most) => Math.Max(least, Math.Min(most, value));
    }
}

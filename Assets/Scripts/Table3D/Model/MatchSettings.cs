using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Engine;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>What you agree on before a game. A new one has the official rules and no turn timer.</summary>
    public sealed class MatchSettings
    {
        public const int MostCommanderDamage = 60;
        public const int MostPoison = 30;
        public const int MostTimeOuts = 5;

        /// <summary>The shortest one leaves time to read a card. 0 is no timer.</summary>
        public const int ShortestTurn = 15;
        public const int LongestTurn = 3600;

        private int _commanderDamage = MatchRules.OfficialCommanderDamage;
        private int _poison = MatchRules.OfficialPoison;
        private int _turnSeconds;
        private int _timeOuts = 2;
        private IReadOnlyList<string> _bannedCards = Array.Empty<string>();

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

        public MatchRules CreateRules() => new MatchRules(Mulligans, HasPoison ? Poison : (int?)null, HasCommanderDamage ? CommanderDamage : (int?)null);

        /// <summary>What differs from a normal game, in a few words each.</summary>
        public IReadOnlyList<string> Describe()
        {
            var changes = new List<string>();
            if (Mulligans == MulliganRule.FirstIsFree) changes.Add("first mulligan free");
            if (Mulligans == MulliganRule.AllAreFree) changes.Add("free mulligans");
            if (Mulligans == MulliganRule.None) changes.Add("no mulligans");
            if (!HasCommanderDamage) changes.Add("no commander damage");
            else if (CommanderDamage != MatchRules.OfficialCommanderDamage) changes.Add($"{CommanderDamage} commander damage");
            if (!HasPoison) changes.Add("no poison");
            else if (Poison != MatchRules.OfficialPoison) changes.Add($"{Poison} poison");
            if (TurnSeconds > 0) changes.Add($"{FormatTime(TurnSeconds)} per turn");
            if (AllowsBannedCards) changes.Add("banned cards allowed");
            if (BannedCards.Count > 0) changes.Add($"{BannedCards.Count} more banned");
            return changes;
        }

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
            return deck.Commanders.Concat(deck.Mainboard).Where(IsBanned).Select(e => e.Name).Distinct().ToList();
        }

        public string ToText()
        {
            var text = new SettingsText();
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

        public static MatchSettings FromText(string saved)
        {
            var text = new SettingsText(saved);
            var settings = new MatchSettings();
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

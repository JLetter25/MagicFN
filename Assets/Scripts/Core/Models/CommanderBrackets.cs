using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Models
{
    /// <summary>
    /// The official Commander brackets, which say how strong a deck is meant to be, as of the update of December 14, 2026:
    /// https://magic.wizards.com/en/news/announcements/commander-brackets-beta-update-december-14-2026
    /// </summary>
    /// <remarks>
    /// Wizards changes the brackets and the Game Changers a few times a year, so the numbers, the names and the lists here belong
    /// together and change together. Scryfall lists the Game Changers under "is:gamechanger".
    /// </remarks>
    public static class CommanderBrackets
    {
        public const int Lowest = 1;
        public const int Highest = 5;

        /// <summary>When the rules here were published.</summary>
        public const string RulesDate = "December 14, 2026";

        internal const int MostGameChangersInThree = 3;
        internal const int MostGameChangersInFour = 6;
        internal const int MostFastManaInFour = 3;

        private static readonly string[] Names = { "Exhibition", "Battlecruiser", "Clash", "High-Power", "Unlimited" };

        /// <summary>Game Changers that are also Permanent Fast Mana. Sol Ring is not among them.</summary>
        private static readonly HashSet<string> FastMana = CreateSet(
            "Ancient Tomb", "Chrome Mox", "Gaea's Cradle", "Gemstone Caverns", "Grim Monolith", "Lion's Eye Diamond", "Mana Vault",
            "Mishra's Workshop", "Mox Amber", "Mox Diamond", "Mox Opal", "Serra's Sanctum");

        private static readonly HashSet<string> OtherGameChangers = CreateSet(
            "Drannith Magistrate", "Enlightened Tutor", "Farewell", "Humility", "Smothering Tithe", "Teferi's Protection",
            "Cyclonic Rift", "Displacer Kitten", "Fierce Guardianship", "Force of Will", "Gifts Ungiven", "Intuition", "Mana Drain",
            "Mystical Tutor", "Narset, Parter of Veils", "Rhystic Study", "Thassa's Oracle",
            "Ad Nauseam", "Bolas's Citadel", "Braids, Cabal Minion", "Demonic Consultation", "Demonic Tutor", "Entomb", "Griselbrand",
            "Imperial Seal", "Necropotence", "Opposition Agent", "Orcish Bowmasters", "Tainted Pact", "Tergrid, God of Fright", "Vampiric Tutor",
            "Gamble", "Jeska's Will", "Underworld Breach",
            "Crop Rotation", "Natural Order", "Seedborn Muse", "Survival of the Fittest", "Sylvan Primordial", "Worldly Tutor",
            "Aura Shards", "Grand Arbiter Augustin IV", "Notion Thief",
            "Field of the Dead", "Glacial Chasm", "The One Ring", "The Tabernacle at Pendrell Vale");

        /// <summary>
        /// Cards that usually take away, lock or change four or more lands of a player. Wizards describes them without a list, so
        /// this one was chosen for this game from Scryfall's tag "mass-land-denial", without cards that do so only at times.
        /// </summary>
        private static readonly HashSet<string> LandDenial = CreateSet(
            "Acid Rain", "Apocalypse", "Armageddon", "Back to Basics", "Balancing Act", "Bearer of the Heavens", "Bend or Break", "Blood Moon", "Boil",
            "Boiling Seas", "Boom // Bust", "Burning of Xinye", "Burning Sands", "Cataclysm", "Catastrophe", "Choke", "Contamination",
            "Death Cloud", "Decree of Annihilation", "Desolation Angel", "Destructive Force", "Devastating Dreams", "Devastation",
            "Dimensional Breach", "Epicenter", "Fall of the Thran", "Flashfires", "Glaciers", "Global Ruin", "Hall of Gemstone",
            "Harbinger of the Seas", "Hokori, Dust Drinker", "Impending Disaster", "Infernal Darkness", "Jokulhaups", "Keldon Firebombers",
            "Land Equilibrium", "Magus of the Balance", "Magus of the Moon", "Mana Breach", "Mana Vortex", "Mist of Stagnation", "Myojin of Infinite Rage",
            "Naked Singularity", "Obliterate", "Omen of Fire", "Overburden", "Quicksilver Fountain", "Ravages of War", "Razia's Purification", "Reality Twist",
            "Realm Razer", "Restore Balance", "Rising Waters", "Ritual of Subdual", "Ruination", "Stasis", "Static Orb", "Storm Cauldron",
            "Sunder", "Sway of the Stars", "Tectonic Break", "Thoughts of Ruin", "Tsunami", "Wake of Destruction", "Wildfire",
            "Winter Moon", "Winter Orb", "Worldfire", "Worldpurge", "Worldslayer");

        /// <summary>Cards that are mostly played for an extra turn, chosen for this game from Scryfall's tag "extra-turn".</summary>
        private static readonly HashSet<string> ExtraTurns = CreateSet(
            "Alrund's Epiphany", "Beacon of Tomorrows", "Capture of Jingzhou", "Chance for Glory", "Expropriate", "Final Fortune",
            "Karn's Temporal Sundering", "Last Chance", "Lighthouse Chronologist", "Magistrate's Scepter", "Medomai the Ageless", "Nexus of Fate",
            "Notorious Throng", "Part the Waterveil", "Plea for Power", "Regenerations Restored", "Rise of the Eldrazi", "Sage of Hours",
            "Savor the Moment", "Second Chance", "Stitch in Time", "Temporal Extortion", "Temporal Manipulation", "Temporal Mastery",
            "Temporal Trespass", "Time Sieve", "Time Stretch", "Time Warp", "Ugin's Nexus", "Walk the Aeons", "Wanderwine Prophets", "Warrior's Oath");

        /// <summary>For example "Clash" for 3.</summary>
        public static string GetName(int bracket) => Names[bracket - Lowest];

        internal static bool IsFastMana(string name) => Has(FastMana, name);
        public static bool IsGameChanger(string name) => IsFastMana(name) || Has(OtherGameChangers, name);
        internal static bool IsLandDenial(string name) => Has(LandDenial, name);
        internal static bool IsExtraTurn(string name) => Has(ExtraTurns, name);

        internal static IEnumerable<string> GameChangers => FastMana.Concat(OtherGameChangers);

        private static HashSet<string> CreateSet(params string[] names) => new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

        /// <summary>A card with two faces can be written with both names or only the first.</summary>
        private static bool Has(HashSet<string> names, string name)
        {
            if (names.Contains(name)) return true;
            var split = name.IndexOf(" // ", StringComparison.Ordinal);
            return split > 0 && names.Contains(name.Substring(0, split));
        }
    }

    /// <summary>
    /// What the cards of a deck say about its bracket. They only give the lowest one that is possible: a deck without any
    /// special card can still be built to win early, or have a combo of two cards. Only its owner knows that.
    /// </summary>
    public sealed class BracketReport
    {
        private const int NamedCards = 3;

        private BracketReport(IReadOnlyList<string> names, int? stated)
        {
            GameChangers = names.Where(CommanderBrackets.IsGameChanger).ToList();
            var fastMana = names.Where(CommanderBrackets.IsFastMana).ToList();
            var landDenial = names.Where(CommanderBrackets.IsLandDenial).ToList();
            var extraTurns = names.Where(CommanderBrackets.IsExtraTurn).ToList();

            // Each reason with the lowest bracket that it allows.
            var reasons = new List<(int Bracket, string Text)>();
            if (GameChangers.Count > 0)
            {
                reasons.Add((GameChangers.Count > CommanderBrackets.MostGameChangersInFour ? 5 : GameChangers.Count > CommanderBrackets.MostGameChangersInThree ? 4 : 3,
                    $"{Count(GameChangers.Count, "Game Changer")} ({List(GameChangers)})"));
            }
            if (fastMana.Count > 0)
            {
                reasons.Add((fastMana.Count > CommanderBrackets.MostFastManaInFour ? 5 : 4,
                    $"{Count(fastMana.Count, "Game Changer")} for fast mana ({List(fastMana)})"));
            }
            if (landDenial.Count > 0) reasons.Add((5, $"mass land denial ({List(landDenial)})"));
            // One is fine. Whether several are meant to be played in a row is up to the owner, but Wizards suggests no more than one.
            if (extraTurns.Count > 1) reasons.Add((4, $"{extraTurns.Count} cards for extra turns ({List(extraTurns)})"));

            LowestPossible = reasons.Select(r => r.Bracket).DefaultIfEmpty(CommanderBrackets.Lowest).Max();
            Reason = string.Join(" and ", reasons.Where(r => r.Bracket == LowestPossible).Select(r => r.Text));
            Stated = stated;
        }

        /// <summary>The lowest bracket that these cards are allowed in.</summary>
        public int LowestPossible { get; }

        /// <summary>The cards that rule out the brackets below <see cref="LowestPossible"/>, in words, or an empty text.</summary>
        public string Reason { get; }

        public IReadOnlyList<string> GameChangers { get; }

        /// <summary>What the owner of the deck says, or null.</summary>
        public int? Stated { get; }

        /// <summary>What counts: what the owner says, unless the cards do not allow so low a bracket.</summary>
        public int Bracket => Math.Max(Stated ?? CommanderBrackets.Lowest, LowestPossible);

        /// <summary>True when the owner has said which bracket it is, and the cards allow that.</summary>
        public bool IsStated => Stated >= LowestPossible;

        /// <summary>A few words, such as "bracket 3", "bracket 3 or higher" or "bracket not set".</summary>
        public string Label => IsStated || Bracket == CommanderBrackets.Highest ? $"bracket {Bracket}"
            : LowestPossible == CommanderBrackets.Lowest ? "bracket not set" : $"bracket {LowestPossible} or higher";

        /// <param name="deck">The deck, with what its owner says about it.</param>
        /// <param name="cards">Card data by <see cref="CardEntry.LookupKey"/>. Without it the names in the deck count.</param>
        public static BracketReport Create(DeckList deck, IReadOnlyDictionary<string, CardDefinition> cards = null)
        {
            string FindName(CardEntry entry) => cards != null && cards.TryGetValue(entry.LookupKey, out var card) ? card.Name : entry.Name;
            return new BracketReport(deck.AllEntries.Select(FindName).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), deck.StatedBracket);
        }

        private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? "" : "s")}";

        private static string List(IReadOnlyCollection<string> names) =>
            string.Join(", ", names.Take(NamedCards)) + (names.Count > NamedCards ? $" and {names.Count - NamedCards} more" : "");
    }
}

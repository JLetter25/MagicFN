using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Models
{
    /// <summary>A deck as it was imported, before its cards are looked up.</summary>
    public sealed class DeckList
    {
        public string Name { get; set; } = "";
        public string SourceId { get; set; } = "";
        public string SourceUrl { get; set; } = "";

        /// <summary>When this copy was saved, or null when it was just downloaded.</summary>
        public DateTimeOffset? SavedAt { get; set; }

        /// <summary>
        /// Which of the official brackets the owner says it is, or null. The cards alone cannot tell, see <see cref="BracketReport"/>.
        /// </summary>
        public int? StatedBracket { get; set; }

        public List<CardEntry> Commanders { get; } = new List<CardEntry>();
        public List<CardEntry> Mainboard { get; } = new List<CardEntry>();

        /// <summary>
        /// A card with companion that starts outside the game, or null. It is not one of the 100 cards, so it is among the
        /// <see cref="Excluded"/> as well.
        /// </summary>
        public CardEntry Companion { get; set; }

        /// <summary>Cards on the deck page that are not part of the deck, such as the maybeboard.</summary>
        public List<ExcludedCard> Excluded { get; } = new List<ExcludedCard>();

        /// <summary>Problems found while importing that did not stop the import.</summary>
        public List<string> ImportWarnings { get; } = new List<string>();

        /// <summary>Commanders first, then the mainboard, and the companion last.</summary>
        public IEnumerable<CardEntry> AllEntries => Commanders.Concat(Mainboard).Concat(Companion == null ? Enumerable.Empty<CardEntry>() : new[] { Companion });

        /// <summary>Number of cards including commanders, counting every copy, but without the companion.</summary>
        public int TotalCards => Commanders.Concat(Mainboard).Sum(entry => entry.Quantity);
    }

    /// <summary>One line of a deck list: a number of copies of one printing.</summary>
    public sealed class CardEntry
    {
        public string Name { get; set; } = "";
        public int Quantity { get; set; } = 1;
        public string SetCode { get; set; } = "";

        /// <summary>Case matters: Scryfall knows "TMP-315" but not "tmp-315".</summary>
        public string CollectorNumber { get; set; } = "";

        /// <summary>The deck owner's category tags, with the primary one first.</summary>
        public List<string> Categories { get; } = new List<string>();

        /// <summary>Scryfall's oracle ID when the deck source supplies it, otherwise empty.</summary>
        public string OracleId { get; set; } = "";

        public bool HasPrinting => !string.IsNullOrEmpty(SetCode) && !string.IsNullOrEmpty(CollectorNumber);

        /// <summary>
        /// Identifies the requested printing, or the card name when no printing is known. This is the key
        /// used in the resolved card map.
        /// </summary>
        public string LookupKey => HasPrinting
            ? "set:" + SetCode.ToLowerInvariant() + "/" + CollectorNumber
            : NameKey(Name);

        public static string NameKey(string name) => "name:" + (name ?? "").Trim().ToLowerInvariant();

        public override string ToString() => $"{Quantity}x {Name}";
    }

    public sealed class ExcludedCard
    {
        public ExcludedCard(CardEntry entry, string reason)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Reason = reason ?? "";
        }

        public CardEntry Entry { get; }
        public string Reason { get; }
    }
}

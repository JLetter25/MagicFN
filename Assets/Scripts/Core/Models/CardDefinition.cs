using System;
using System.Collections.Generic;
using Commander.Core.State;

namespace Commander.Core.Models
{
    /// <summary>
    /// The printed characteristics of a card, as Scryfall describes them. One instance is shared by
    /// every copy of the card, so treat it as read-only once it has been created.
    /// </summary>
    /// <remarks>
    /// Scryfall leaves several root fields out for multi-face cards. The parser fills those gaps from
    /// the front face, because only the front face's characteristics count outside the battlefield and
    /// stack. <see cref="OracleText"/> is the exception: it holds the text of every face.
    /// </remarks>
    public sealed class CardDefinition
    {
        public string Id { get; set; } = "";
        public string OracleId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Layout { get; set; } = "";
        public string SetCode { get; set; } = "";
        public string CollectorNumber { get; set; } = "";

        public string ManaCost { get; set; } = "";
        public double Cmc { get; set; }
        public string TypeLine { get; set; } = "";
        public string OracleText { get; set; } = "";
        public IReadOnlyList<string> Colors { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> ColorIdentity { get; set; } = Array.Empty<string>();
        public IReadOnlyList<string> Keywords { get; set; } = Array.Empty<string>();

        /// <summary>Null when the card has no power. A string because values such as "*" and "1+*" exist.</summary>
        public string Power { get; set; }
        public string Toughness { get; set; }
        public string Loyalty { get; set; }

        /// <summary>For battles.</summary>
        public string Defense { get; set; }

        /// <summary>Who painted the front, for the credit that art without its frame needs.</summary>
        public string Artist { get; set; } = "";

        /// <summary>Scryfall's numbers of the tokens that this card can make.</summary>
        public IReadOnlyList<string> TokenIds { get; set; } = Array.Empty<string>();

        /// <summary>Format name to status, e.g. "commander" to "legal", "not_legal", "banned" or "restricted".</summary>
        public IReadOnlyDictionary<string, string> Legalities { get; set; } = new Dictionary<string, string>();

        /// <summary>Null when each face has its own image (see <see cref="CardFace.ImageUris"/>).</summary>
        public CardImageUris ImageUris { get; set; }

        /// <summary>Empty for single-face cards.</summary>
        public CardFace[] CardFaces { get; set; } = Array.Empty<CardFace>();

        /// <summary>Commander legality status, or null when Scryfall did not report one.</summary>
        public string CommanderLegality =>
            Legalities.TryGetValue("commander", out var status) ? status : null;

        public bool IsCommanderLegal => CommanderLegality == "legal";

        /// <summary>The type line of the front face, which is the only one that matters for deck building.</summary>
        public string FrontTypeLine
        {
            get
            {
                var separator = TypeLine.IndexOf(" // ", StringComparison.Ordinal);
                return separator < 0 ? TypeLine : TypeLine.Substring(0, separator);
            }
        }

        /// <summary>How many separately downloadable card images exist: 2 for transform/MDFC cards, otherwise 1.</summary>
        public int ImageCount => ImageUris == null && CardFaces.Length > 0 ? CardFaces.Length : 1;

        /// <summary>The images for one side, or null when Scryfall has none.</summary>
        public CardImageUris GetImageUris(int faceIndex = 0)
        {
            if (ImageUris != null) return ImageUris;
            return faceIndex >= 0 && faceIndex < CardFaces.Length ? CardFaces[faceIndex].ImageUris : null;
        }

        /// <summary>
        /// True when <paramref name="name"/> is this card's full name or the name of one of its faces.
        /// </summary>
        public bool HasName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (string.Equals(Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var face in CardFaces)
            {
                if (string.Equals(face.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>What the rules engine has worked out about each face, so that it does so only once.</summary>
        internal CardCharacteristics[] Characteristics { get; set; }

        public override string ToString() => $"{Name} [{SetCode} {CollectorNumber}]";
    }

    /// <summary>One face of a split, flip, adventure, transform, modal double-faced or reversible card.</summary>
    public sealed class CardFace
    {
        public string Name { get; set; } = "";
        public string ManaCost { get; set; } = "";
        public string TypeLine { get; set; } = "";
        public string OracleText { get; set; } = "";
        public IReadOnlyList<string> Colors { get; set; } = Array.Empty<string>();
        public string Power { get; set; }
        public string Toughness { get; set; }
        public string Loyalty { get; set; }
        public string Defense { get; set; }

        /// <summary>Null when all faces share one image, as on split and adventure cards.</summary>
        public CardImageUris ImageUris { get; set; }
    }

    /// <summary>
    /// Image links for one side of a card. Only PNG and JPG sizes are kept, because Unity cannot
    /// decode Scryfall's WebP sizes ("thumb", "grid" and "display").
    /// </summary>
    public sealed class CardImageUris
    {
        public string Small { get; set; }
        public string Normal { get; set; }
        public string Large { get; set; }
        public string Png { get; set; }

        /// <summary>Art without the frame. Whoever displays it must credit the artist nearby.</summary>
        public string ArtCrop { get; set; }

        /// <summary>The best available image of the whole card, or null.</summary>
        public string BestFullCard => Png ?? Large ?? Normal ?? Small;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Core.Models
{
    /// <summary>
    /// The printed tokens that belong to the cards of a game. The engine makes its tokens from the rules text, so they have no
    /// picture of their own. This finds the printed token that looks the same.
    /// </summary>
    public sealed class TokenPictures
    {
        private readonly List<Side> _sides = new List<Side>();

        /// <summary>A token card can have another token on its back.</summary>
        private sealed class Side
        {
            public string Name;
            public string TypeLine;
            public string Text;
            public string Power;
            public string Toughness;
            public IReadOnlyList<string> Colors;
            public CardImageUris Images;
        }

        /// <param name="printed">Token cards, as Scryfall describes them.</param>
        public TokenPictures(IEnumerable<CardDefinition> printed)
        {
            foreach (var card in printed)
            {
                if (card.ImageUris != null)
                {
                    _sides.Add(new Side
                    {
                        Name = card.Name, TypeLine = card.TypeLine, Text = card.OracleText, Power = card.Power, Toughness = card.Toughness, Colors = card.Colors, Images = card.ImageUris
                    });
                    continue;
                }
                _sides.AddRange(card.CardFaces.Where(f => f.ImageUris != null).Select(f => new Side
                {
                    Name = f.Name, TypeLine = f.TypeLine, Text = f.OracleText, Power = f.Power, Toughness = f.Toughness, Colors = f.Colors, Images = f.ImageUris
                }));
            }
        }

        /// <returns>The pictures, or null when no printed token has the same name, colors, power and toughness.</returns>
        public CardImageUris Find(CardDefinition token) => _sides
            .Where(s => string.Equals(s.Name, token.Name, StringComparison.OrdinalIgnoreCase) && IsCreature(s.TypeLine) == IsCreature(token.TypeLine)
                && IsSameNumber(s.Power, token.Power) && IsSameNumber(s.Toughness, token.Toughness) && s.Colors.OrderBy(c => c).SequenceEqual(token.Colors.OrderBy(c => c)))
            // A Spirit that flies and one that does not can both be white and 1/1.
            .OrderBy(s => string.IsNullOrEmpty(s.Text) == string.IsNullOrEmpty(token.OracleText) ? 0 : 1)
            .ThenBy(s => string.Equals(s.Text, token.OracleText, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .FirstOrDefault()?.Images;

        private static bool IsCreature(string typeLine) => typeLine.Contains("Creature");

        /// <summary>A printed star stands for any number.</summary>
        private static bool IsSameNumber(string printed, string number) => printed == number || (printed != null && number != null && printed.Contains("*"));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Commander.Core.Models;

namespace Commander.Table3D
{
    /// <summary>What players can choose for the look of their side of the table. The numbers are sent to other computers.</summary>
    public enum StyleKind : byte { Mat, Back }

    /// <summary>A play mat or a card back that comes with the game.</summary>
    public sealed class ReadyStyle
    {
        internal ReadyStyle(StyleKind kind, string id, string name, char color, float light = 0, float focus = 0.5f)
        {
            Kind = kind;
            Id = id;
            Name = name;
            Color = color;
            Light = light;
            Focus = focus;
        }

        public StyleKind Kind { get; }

        /// <summary>Saved in the settings and sent to other computers, so it never changes. It is also the name of the file.</summary>
        public string Id { get; }
        public string Name { get; }

        /// <summary>A letter from WUBRG for decks of that color, C for colorless ones, or a space for none of them.</summary>
        public char Color { get; }

        /// <summary>How bright the picture is, see <see cref="MatShape.FindShade"/>.</summary>
        public float Light { get; }

        /// <summary>Where on the picture is what tells its color best, from 0 at the left to 1 at the right.</summary>
        public float Focus { get; }

        /// <summary>Where Unity finds the picture.</summary>
        public string Resource => (Kind == StyleKind.Mat ? "Mats/" : "Backs/") + Id;
    }

    /// <summary>What a player has chosen: something that comes with the game, a picture of their own, or what fits their deck.</summary>
    public readonly struct StyleChoice : IEquatable<StyleChoice>
    {
        private const string PlainText = "plain";
        private const string OwnPrefix = "own:";
        private readonly string _text;

        private StyleChoice(string text)
        {
            _text = text;
        }

        /// <summary>In the colors of the deck. Everybody has this until they choose something, also the bots.</summary>
        public static StyleChoice Automatic => default;

        /// <summary>A mat without a picture.</summary>
        public static StyleChoice Plain => new StyleChoice(PlainText);
        public static StyleChoice Of(ReadyStyle style) => new StyleChoice(style.Id);
        public static StyleChoice Of(OwnPicture picture) => new StyleChoice(OwnPrefix + picture.Hash);

        public bool IsAutomatic => string.IsNullOrEmpty(_text);
        public bool IsPlain => _text == PlainText;

        /// <summary>Which picture of the player's own it is, or null.</summary>
        public string OwnHash => _text != null && _text.StartsWith(OwnPrefix, StringComparison.Ordinal) ? _text.Substring(OwnPrefix.Length) : null;

        /// <summary>What it is of the things that come with the game, or null.</summary>
        public ReadyStyle FindReady(StyleKind kind)
        {
            var id = _text;
            return TableStyles.Get(kind).FirstOrDefault(s => s.Id == id);
        }

        public override string ToString() => _text ?? "";

        /// <summary>Text from a file or another computer. What this version does not know counts as not chosen.</summary>
        public static StyleChoice Parse(StyleKind kind, string text)
        {
            var choice = new StyleChoice(text);
            if (choice.OwnHash is string hash) return PictureFile.IsHash(hash) ? choice : Automatic;
            return (choice.IsPlain && kind == StyleKind.Mat) || choice.FindReady(kind) != null ? choice : Automatic;
        }

        public bool Equals(StyleChoice other) => ToString() == other.ToString();
        public override bool Equals(object other) => other is StyleChoice choice && Equals(choice);
        public override int GetHashCode() => ToString().GetHashCode();
    }

    /// <summary>The mat and the card back of one player, with the pictures if they are their own.</summary>
    public sealed class PlayerStyle
    {
        public static readonly PlayerStyle Automatic = new PlayerStyle(default, default);

        /// <param name="mat">The play mat.</param>
        /// <param name="back">The card back.</param>
        /// <param name="matPicture">When the mat is a picture of the player's own. Null while it is not here yet.</param>
        /// <param name="backPicture">The same for the back.</param>
        public PlayerStyle(StyleChoice mat, StyleChoice back, OwnPicture matPicture = null, OwnPicture backPicture = null)
        {
            Mat = mat;
            Back = back;
            MatPicture = matPicture;
            BackPicture = backPicture;
        }

        public StyleChoice Mat { get; }
        public StyleChoice Back { get; }
        public OwnPicture MatPicture { get; }
        public OwnPicture BackPicture { get; }

        public StyleChoice Get(StyleKind kind) => kind == StyleKind.Mat ? Mat : Back;
        public OwnPicture GetPicture(StyleKind kind) => kind == StyleKind.Mat ? MatPicture : BackPicture;

        /// <summary>For whoever does not want to see the pictures of others: what comes with the game stays.</summary>
        public PlayerStyle WithoutPictures() => new PlayerStyle(Mat.OwnHash == null ? Mat : default, Back.OwnHash == null ? Back : default);
    }

    /// <summary>What there is to choose from, and what fits a deck.</summary>
    public static class TableStyles
    {
        private const string Colors = "WUBRG";
        private const char Colorless = 'C';

        public static readonly IReadOnlyList<ReadyStyle> Mats = new[]
        {
            new ReadyStyle(StyleKind.Mat, "white-castle", "White Castle", 'W', 0.319f, 0.62f), new ReadyStyle(StyleKind.Mat, "blue-island", "Blue Island", 'U', 0.253f, 0.36f),
            new ReadyStyle(StyleKind.Mat, "black-castle", "Black Castle", 'B', 0.056f, 0.56f), new ReadyStyle(StyleKind.Mat, "red-burning-village", "Burning Village", 'R', 0.058f, 0.24f),
            new ReadyStyle(StyleKind.Mat, "green-forest", "Green Forest", 'G', 0.083f), new ReadyStyle(StyleKind.Mat, "colorless-steelyard", "Steelyard", Colorless, 0.113f)
        };

        public static readonly IReadOnlyList<ReadyStyle> Backs = new[]
        {
            new ReadyStyle(StyleKind.Back, "crown", "Crown", ' '), new ReadyStyle(StyleKind.Back, "dawn", "Dawn", 'W'), new ReadyStyle(StyleKind.Back, "tide", "Tide", 'U'),
            new ReadyStyle(StyleKind.Back, "night", "Night", 'B'), new ReadyStyle(StyleKind.Back, "ember", "Ember", 'R'), new ReadyStyle(StyleKind.Back, "grove", "Grove", 'G'),
            new ReadyStyle(StyleKind.Back, "gears", "Gears", Colorless)
        };

        public static IReadOnlyList<ReadyStyle> Get(StyleKind kind) => kind == StyleKind.Mat ? Mats : Backs;

        /// <summary>
        /// What fits a deck. All screens have to show the same for the same commanders, so this only looks at what is known on all of them. For a mat
        /// it is one for each color, which <see cref="MatBlend"/> puts together. Of the card backs it is always one, which depends on the name.
        /// </summary>
        /// <param name="kind">Mat or back.</param>
        /// <param name="commanders">The commanders as they lie on the table when the game begins. There may be none.</param>
        /// <returns>Nothing for no picture.</returns>
        public static IReadOnlyList<ReadyStyle> FindAutomatic(StyleKind kind, IReadOnlyList<TableCard> commanders) =>
            FindAutomatic(kind, commanders.Select(c => c.Name).FirstOrDefault(), FindColors(commanders));

        /// <summary>The same before there is a table.</summary>
        public static IReadOnlyList<ReadyStyle> FindAutomatic(StyleKind kind, IReadOnlyList<CardDefinition> commanders)
        {
            var faces = commanders.Select(c => c.CardFaces.Length > 0 ? c.CardFaces[0] : new CardFace { Name = c.Name, ManaCost = c.ManaCost, OracleText = c.OracleText }).ToList();
            return FindAutomatic(kind, faces.Select(f => f.Name).FirstOrDefault(), FindColors(string.Concat(faces.Select(f => f.ManaCost + f.OracleText))));
        }

        private static IReadOnlyList<ReadyStyle> FindAutomatic(StyleKind kind, string name, IReadOnlyList<string> colors)
        {
            if (name == null) return kind == StyleKind.Mat ? new ReadyStyle[0] : new[] { Backs[0] };
            ReadyStyle Find(char color) => Get(kind).First(s => s.Color == color);
            if (colors.Count == 0) return new[] { Find(Colorless) };
            return kind == StyleKind.Mat ? colors.Select(c => Find(c[0])).ToList() : new List<ReadyStyle> { Find(colors[name.Sum(c => c) % colors.Count][0]) };
        }

        /// <summary>The colors of the mana symbols on some cards, as letters from WUBRG and in that order.</summary>
        public static IReadOnlyList<string> FindColors(IReadOnlyList<TableCard> cards) => FindColors(string.Concat(cards.Select(c => c.ManaCost + c.Text)));

        /// <summary>Reminder text does not count (903.4), such as the white and black symbol in that of extort.</summary>
        private static IReadOnlyList<string> FindColors(string text)
        {
            var symbols = Regex.Replace(text, @"\([^)]*\)", "").Split('{').Skip(1).Select(s => s.Split('}')[0]).ToList();
            return Colors.Where(c => symbols.Any(s => s.IndexOf(c) >= 0)).Select(c => c.ToString()).ToList();
        }
    }

    /// <summary>One of the mats in a <see cref="MatBlend"/>. It covers everything from its left edge on, until the next one covers it.</summary>
    public readonly struct MatLayer
    {
        internal MatLayer(ReadyStyle mat, float shade, float shift, float? edge, float fade)
        {
            Mat = mat;
            Shade = shade;
            Shift = shift;
            Edge = edge;
            Fade = fade;
        }

        public ReadyStyle Mat { get; }

        /// <summary>By how much it has to be darkened, so that no part of the whole is brighter than the others.</summary>
        public float Shade { get; }

        /// <summary>How far the picture is moved to the right, so that what matters on it can be seen. All measures are parts of the width.</summary>
        public float Shift { get; }

        /// <summary>Where it begins at half the height. Null for the first one, which lies under all others.</summary>
        public float? Edge { get; }

        /// <summary>From so far left of the edge to so far right of it, the picture slowly appears.</summary>
        public float Fade { get; }
    }

    /// <summary>
    /// The mats of several colors side by side, one flowing into the next. It is what a deck of these colors has until its player chooses something else.
    /// </summary>
    public static class MatBlend
    {
        /// <summary>The edges lean by this much from the bottom to the top.</summary>
        public const float Slant = 0.12f;
        private const float MostFade = 0.1f;

        /// <summary>The mats of opponents are narrower, and there the sides of the picture are cut off. All colors share what can always be seen.</summary>
        private const float Middle = 0.78f;

        /// <param name="mats">Those of the colors, from left to right.</param>
        public static IReadOnlyList<MatLayer> Make(IReadOnlyList<ReadyStyle> mats)
        {
            var layers = new List<MatLayer>();
            var part = Middle / mats.Count;
            var fade = Math.Min(MostFade, part * 0.45f);
            for (var i = 0; i < mats.Count; i++)
            {
                var (left, right) = (i == 0 ? 0 : (1 - Middle) / 2 + i * part, i == mats.Count - 1 ? 1 : (1 - Middle) / 2 + (i + 1) * part);
                // A picture must not end where it can still be seen.
                var most = i == 0 ? 0 : left - fade - Slant / 2;
                var least = i == mats.Count - 1 ? 0 : right + fade + Slant / 2 - 1;
                var shift = mats.Count == 1 ? 0 : Math.Max(least, Math.Min(most, (left + right) / 2 - mats[i].Focus));
                layers.Add(new MatLayer(mats[i], MatShape.FindShade(mats[i].Light), shift, i == 0 ? (float?)null : left, fade));
            }
            return layers;
        }
    }

    /// <summary>How a picture of any shape is laid on a mat.</summary>
    public static class MatShape
    {
        /// <summary>On average a mat is not brighter than this, so that cards and texts stand out from every picture. In linear light, from 0 to 1.</summary>
        private const float MostLight = 0.046f;

        /// <summary>Also a dark picture is a little darker than the cards.</summary>
        private const float LeastShade = 0.62f;

        /// <summary>The mats that come with the game have a drawn frame. As their shape on the table is another, a part of it would be cut off, so it is left out.</summary>
        public const float FrameWidth = 0.055f;

        /// <summary>By how much a picture has to be darkened.</summary>
        /// <param name="light">Its average brightness in linear light, from 0 to 1.</param>
        public static float FindShade(float light) => Math.Min(LeastShade, MostLight / Math.Max(0.001f, light));

        /// <summary>The largest part of the picture that has the shape of the mat, from its middle. Nothing is stretched.</summary>
        /// <param name="picture">Width of the picture divided by its height.</param>
        /// <param name="mat">The same for the place on the table.</param>
        /// <param name="frame">How much to leave out on each side, as a part of the height.</param>
        /// <returns>In parts of the picture, from its lower left.</returns>
        public static (float X, float Y, float Width, float Height) Fit(float picture, float mat, float frame = 0)
        {
            var (width, height) = (picture - 2 * frame, 1 - 2 * frame);
            if (width / height > mat) width = height * mat;
            else height = width / mat;
            return ((picture - width) / 2 / picture, (1 - height) / 2, width / picture, height);
        }
    }
}

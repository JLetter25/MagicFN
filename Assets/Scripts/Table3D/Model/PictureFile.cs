using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Commander.Table3D
{
    /// <summary>A picture that somebody has added for their mat or card back, ready to be saved, sent and shown.</summary>
    public sealed class OwnPicture
    {
        private OwnPicture(StyleKind kind, byte[] bytes)
        {
            Kind = kind;
            Bytes = bytes;
            Hash = PictureFile.FindHash(bytes);
        }

        public StyleKind Kind { get; }

        /// <summary>A JPEG file. Do not change it.</summary>
        public byte[] Bytes { get; }

        /// <summary>Names the picture. Another picture has another one.</summary>
        public string Hash { get; }

        /// <returns>Null when it is not one that <see cref="PictureFile.Check"/> allows.</returns>
        public static OwnPicture TryCreate(StyleKind kind, byte[] bytes) => PictureFile.Check(kind, bytes) == null ? new OwnPicture(kind, bytes) : null;
    }

    /// <summary>What the first bytes of a picture say about it.</summary>
    public readonly struct PictureInfo
    {
        public PictureInfo(int width, int height, int turn, bool isPlainJpeg)
        {
            Width = width;
            Height = height;
            Turn = turn;
            IsPlainJpeg = isPlainJpeg;
        }

        /// <summary>As it is saved, before it is turned.</summary>
        public int Width { get; }
        public int Height { get; }

        /// <summary>How a camera was held, as a number from 1 to 8 (Exif). 1 is upright.</summary>
        public int Turn { get; }

        /// <summary>A JPEG of the simplest kind, with one picture in it. Only these are taken from other computers.</summary>
        public bool IsPlainJpeg { get; }
    }

    /// <summary>
    /// Looks at the files of pictures before anything is drawn from them. Those of other players come from other computers, so nothing in
    /// them can be relied on: they have to be small, of one simple kind, and as large as they say.
    /// </summary>
    public static class PictureFile
    {
        /// <summary>What a picture is made smaller to, in pixels and bytes. Larger ones are not accepted from others either.</summary>
        public const int LongestMat = 1600;
        public const int BackWidth = 512;
        public const int BackHeight = 716;
        private const int ShortestSide = 64;
        public const int MostMatBytes = 400 * 1024;
        public const int MostBackBytes = 160 * 1024;

        /// <summary>For the files that people choose on their own computer.</summary>
        public const int MostFileBytes = 40 * 1024 * 1024;
        private const long MostPixels = 40_000_000;
        private const int HashLength = 64;

        public static int GetMostBytes(StyleKind kind) => kind == StyleKind.Mat ? MostMatBytes : MostBackBytes;

        public static string FindHash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2")));
        }

        /// <summary>It becomes the name of a file, so nothing else may be in it.</summary>
        public static bool IsHash(string text) => text?.Length == HashLength && text.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        /// <summary>Whether this can be saved, sent and shown as a mat or a back.</summary>
        /// <returns>What is wrong, or null.</returns>
        public static string Check(StyleKind kind, byte[] bytes)
        {
            if (bytes.Length > GetMostBytes(kind)) return "The file is too large.";
            if (!(Read(bytes) is PictureInfo info) || !info.IsPlainJpeg) return "This is not a simple JPEG picture.";
            var (width, height) = kind == StyleKind.Mat ? (LongestMat, LongestMat) : (BackWidth, BackHeight);
            return info.Width > width || info.Height > height ? "The picture has too many pixels." : Math.Min(info.Width, info.Height) < ShortestSide ? "The picture is too small." : null;
        }

        /// <summary>Whether a file that somebody chose on their own computer can be made into one.</summary>
        /// <returns>What is wrong, in a sentence for them, or null.</returns>
        public static string CheckChosen(byte[] bytes, out PictureInfo info)
        {
            info = default;
            if (!(Read(bytes) is PictureInfo read)) return "Only JPEG and PNG pictures work. Save it as one of these first.";
            info = read;
            return Math.Min(info.Width, info.Height) < ShortestSide ? "That picture is too small." : (long)info.Width * info.Height > MostPixels ? "That picture is too large. Make it smaller first." : null;
        }

        /// <returns>Null for anything but a JPEG or PNG file.</returns>
        public static PictureInfo? Read(byte[] bytes)
        {
            try
            {
                return IsPng(bytes) ? ReadPng(bytes) : ReadJpeg(bytes);
            }
            catch (IndexOutOfRangeException)
            {
                return null; // It ends too early.
            }
        }

        private static readonly byte[] PngStart = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 };

        private static bool IsPng(byte[] bytes) => bytes.Length > 24 && PngStart.Where((b, i) => bytes[i] != b).Any() == false;

        private static PictureInfo? ReadPng(byte[] bytes)
        {
            var (width, height) = (ReadNumber(bytes, 16, 4, false), ReadNumber(bytes, 20, 4, false));
            return width > 0 && height > 0 ? new PictureInfo(width, height, 1, false) : (PictureInfo?)null;
        }

        /// <summary>Goes through all parts of the file. One that has a second picture in it could say one size and have another.</summary>
        private static PictureInfo? ReadJpeg(byte[] bytes)
        {
            if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8) return null;
            var (width, height, turn, frames, scans, isPlain) = (0, 0, 1, 0, 0, true);
            for (var at = 2;;)
            {
                if (bytes[at] != 0xFF) return null;
                while (bytes[at] == 0xFF) at++;
                var marker = bytes[at++];
                if (marker == 0xD9) break;
                if (marker == 0 || marker == 1 || (marker >= 0xD0 && marker <= 0xD8)) return null;
                var length = ReadNumber(bytes, at, 2, false);
                if (length < 2 || at + length > bytes.Length) return null;
                var isFrame = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isFrame)
                {
                    if (++frames > 1) return null;
                    (height, width) = (ReadNumber(bytes, at + 3, 2, false), ReadNumber(bytes, at + 5, 2, false));
                    isPlain = marker == 0xC0;
                }
                else if (marker == 0xE1 && turn == 1) turn = ReadTurn(bytes, at + 2, at + length);
                at += length;
                if (marker != 0xDA) continue;
                scans++;
                if (frames == 0) return null;
                // The picture itself. In it, FF is followed by 0 or by a mark for starting anew.
                while (bytes[at] != 0xFF || bytes[at + 1] == 0 || (bytes[at + 1] >= 0xD0 && bytes[at + 1] <= 0xD7)) at++;
            }
            return width > 0 && height > 0 && scans > 0 ? new PictureInfo(width, height, turn, isPlain && scans == 1) : (PictureInfo?)null;
        }

        /// <summary>Most cameras save the picture as the sensor sees it, and only note how they were held.</summary>
        private static int ReadTurn(byte[] bytes, int start, int end)
        {
            if (end - start < 14 || bytes[start] != 'E' || bytes[start + 1] != 'x' || bytes[start + 2] != 'i' || bytes[start + 3] != 'f') return 1;
            var tiff = start + 6;
            var isLittle = bytes[tiff] == 'I';
            var list = tiff + ReadNumber(bytes, tiff + 4, 4, isLittle);
            if (list < tiff || list + 2 > end) return 1;
            var count = ReadNumber(bytes, list, 2, isLittle);
            for (var i = 0; i < count && list + 14 + 12 * i <= end; i++)
            {
                var entry = list + 2 + 12 * i;
                if (ReadNumber(bytes, entry, 2, isLittle) != 0x0112) continue;
                var turn = ReadNumber(bytes, entry + 8, 2, isLittle);
                return turn >= 1 && turn <= 8 ? turn : 1;
            }
            return 1;
        }

        private static int ReadNumber(byte[] bytes, int at, int length, bool isLittle)
        {
            var number = 0;
            for (var i = 0; i < length; i++) number |= bytes[at + i] << 8 * (isLittle ? i : length - 1 - i);
            return number;
        }
    }

    /// <summary>Works out how a chosen picture becomes a mat or a back: how much smaller, which part, and which way up.</summary>
    public sealed class PicturePlan
    {
        private readonly int _turn;

        public PicturePlan(StyleKind kind, PictureInfo picture)
        {
            _turn = picture.Turn;
            var isOnSide = _turn >= 5;
            var (width, height) = isOnSide ? (picture.Height, picture.Width) : (picture.Width, picture.Height);
            if (kind == StyleKind.Mat)
            {
                var scale = Math.Min(1, PictureFile.LongestMat / (double)Math.Max(width, height));
                (Width, Height) = (Scale(width, scale), Scale(height, scale));
                (width, height) = (Width, Height);
            }
            else
            {
                // A back has the shape of a card, so that something is cut off from most pictures.
                (Width, Height) = (PictureFile.BackWidth, PictureFile.BackHeight);
                var scale = Math.Max(Width / (double)width, Height / (double)height);
                (width, height) = (Math.Max(Width, Scale(width, scale)), Math.Max(Height, Scale(height, scale)));
            }
            (ScaledWidth, ScaledHeight) = isOnSide ? (height, width) : (width, height);
        }

        /// <summary>The size to draw the whole picture in, the way it was saved.</summary>
        public int ScaledWidth { get; }
        public int ScaledHeight { get; }

        /// <summary>The size of the finished one.</summary>
        public int Width { get; }
        public int Height { get; }

        private static int Scale(int length, double scale) => Math.Max(1, (int)Math.Round(length * scale));

        /// <summary>Takes the middle of the picture, upright.</summary>
        /// <param name="pixels">Of the scaled picture, row by row from the lower left, as Unity has them.</param>
        public T[] Arrange<T>(T[] pixels)
        {
            if (pixels.Length != ScaledWidth * ScaledHeight) throw new ArgumentException("These are not the pixels of this picture.", nameof(pixels));
            var isOnSide = _turn >= 5;
            var (fullWidth, fullHeight) = isOnSide ? (ScaledHeight, ScaledWidth) : (ScaledWidth, ScaledHeight);
            var (left, top) = ((fullWidth - Width) / 2, (fullHeight - Height) / 2);
            var result = new T[Width * Height];
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    // Counted from the upper left, as the numbers of Exif are meant.
                    var (column, row) = FindSource(x + left, y + top);
                    result[(Height - 1 - y) * Width + x] = pixels[(ScaledHeight - 1 - row) * ScaledWidth + column];
                }
            }
            return result;
        }

        private (int Column, int Row) FindSource(int x, int y)
        {
            var (right, bottom) = (ScaledWidth - 1, ScaledHeight - 1);
            switch (_turn)
            {
                case 2: return (right - x, y);
                case 3: return (right - x, bottom - y);
                case 4: return (x, bottom - y);
                case 5: return (y, x);
                case 6: return (y, bottom - x);
                case 7: return (right - y, bottom - x);
                case 8: return (right - y, x);
                default: return (x, y);
            }
        }
    }

    /// <summary>The pictures that you have added, each in a file of its own.</summary>
    public sealed class OwnPictures
    {
        /// <summary>Of each kind. More would not be easy to look through.</summary>
        public const int Most = 24;

        private readonly string _folder;

        /// <param name="folder">Made when the first picture is added.</param>
        public OwnPictures(string folder)
        {
            _folder = folder;
        }

        /// <summary>Those that can be shown, the newest first.</summary>
        public System.Collections.Generic.IReadOnlyList<OwnPicture> GetAll(StyleKind kind)
        {
            var folder = new DirectoryInfo(GetFolder(kind));
            if (!folder.Exists) return Array.Empty<OwnPicture>();
            return folder.GetFiles("*.jpg").OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => Find(kind, Path.GetFileNameWithoutExtension(f.Name))).Where(p => p != null).Take(Most).ToList();
        }

        /// <returns>Null when it is not there any more, or was changed by something else.</returns>
        public OwnPicture Find(StyleKind kind, string hash)
        {
            if (!PictureFile.IsHash(hash)) return null;
            var file = new FileInfo(GetPath(kind, hash));
            if (!file.Exists || file.Length > PictureFile.GetMostBytes(kind)) return null;
            var picture = OwnPicture.TryCreate(kind, File.ReadAllBytes(file.FullName));
            return picture?.Hash == hash ? picture : null;
        }

        public void Add(OwnPicture picture)
        {
            Directory.CreateDirectory(GetFolder(picture.Kind));
            File.WriteAllBytes(GetPath(picture.Kind, picture.Hash), picture.Bytes);
        }

        public void Remove(OwnPicture picture) => File.Delete(GetPath(picture.Kind, picture.Hash));

        /// <summary>The style with the pictures that it needs. A picture that is gone counts as not chosen.</summary>
        public PlayerStyle Complete(StyleChoice mat, StyleChoice back)
        {
            var matPicture = mat.OwnHash is string matHash ? Find(StyleKind.Mat, matHash) : null;
            var backPicture = back.OwnHash is string backHash ? Find(StyleKind.Back, backHash) : null;
            return new PlayerStyle(mat.OwnHash != null && matPicture == null ? default : mat, back.OwnHash != null && backPicture == null ? default : back, matPicture, backPicture);
        }

        private string GetFolder(StyleKind kind) => Path.Combine(_folder, kind == StyleKind.Mat ? "Mats" : "Backs");
        private string GetPath(StyleKind kind, string hash) => Path.Combine(GetFolder(kind), hash + ".jpg");
    }
}

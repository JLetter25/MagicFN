using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Commander.Services
{
    /// <summary>Keeps Scryfall card JSON and card images on disk.</summary>
    /// <remarks>
    /// Cards are stored under the key they were requested with, so a printing Scryfall does not know
    /// still hits the cache next time, even though it was found by name.
    /// </remarks>
    public sealed class ScryfallDiskCache
    {
        public static readonly TimeSpan DefaultTimeToLive = TimeSpan.FromHours(24);

        private readonly string _cardFolder;
        private readonly string _imageFolder;
        private readonly TimeSpan _timeToLive;
        private readonly Func<DateTimeOffset> _utcNow;

        /// <param name="rootFolder">In Unity: Application.persistentDataPath + "/ScryfallCache".</param>
        /// <param name="timeToLive">How long card JSON counts as fresh. Defaults to 24 hours.</param>
        /// <param name="utcNow">Test hook: the current time.</param>
        public ScryfallDiskCache(string rootFolder, TimeSpan? timeToLive = null, Func<DateTimeOffset> utcNow = null)
        {
            _cardFolder = Path.Combine(rootFolder, "cards");
            _imageFolder = Path.Combine(rootFolder, "images");
            _timeToLive = timeToLive ?? DefaultTimeToLive;
            _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
            Directory.CreateDirectory(_cardFolder);
            Directory.CreateDirectory(_imageFolder);
        }

        /// <summary>Reads a cached card. Expired cards are returned too, with <paramref name="isFresh"/> false.</summary>
        /// <returns>False when the card is not cached or its file is unreadable.</returns>
        public bool TryReadCard(string key, out JObject card, out bool isFresh)
        {
            card = null;
            isFresh = false;
            var path = CardPath(key);
            try
            {
                if (!File.Exists(path)) return false;
                var envelope = JObject.Parse(File.ReadAllText(path));
                card = envelope["card"] as JObject;
                if (card == null) return false;

                var age = _utcNow() - DateTimeOffset.FromUnixTimeSeconds(envelope.Value<long>("cached_at"));
                isFresh = age >= TimeSpan.Zero && age < _timeToLive;
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException
                                      || e is FormatException || e is ArgumentException)
            {
                // A damaged file is the same as a missing one: it is downloaded again and overwritten.
                card = null;
                return false;
            }
        }

        public void WriteCard(string key, JObject card)
        {
            var envelope = new JObject
            {
                ["key"] = key,
                ["cached_at"] = _utcNow().ToUnixTimeSeconds(),
                ["card"] = card
            };
            AtomicFile.Write(CardPath(key), Encoding.UTF8.GetBytes(envelope.ToString(Formatting.None)));
        }

        /// <summary>
        /// Where an image is cached. Scryfall adds a version number to image links, and it is part of the
        /// file name, so a replaced scan is downloaded again.
        /// </summary>
        public string ImagePath(Uri imageUri)
        {
            var extension = Path.GetExtension(imageUri.AbsolutePath);
            var name = imageUri.AbsolutePath.Substring(0, imageUri.AbsolutePath.Length - extension.Length);
            return Path.Combine(_imageFolder, SafeFileName(name.Trim('/') + imageUri.Query) + extension);
        }

        public void WriteImage(string path, byte[] bytes) => AtomicFile.Write(path, bytes);

        private string CardPath(string key) => Path.Combine(_cardFolder, SafeFileName(key) + ".json");

        /// <summary>
        /// A readable file name plus a short hash, because set codes such as "con" and collector numbers
        /// such as "12★" are not safe as Windows file names, and replacing characters could cause clashes.
        /// </summary>
        private static string SafeFileName(string key)
        {
            var readable = new string(key.Select(c => c < 128 && char.IsLetterOrDigit(c) ? c : '-').ToArray());
            if (readable.Length > 80) readable = readable.Substring(0, 80);

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                return readable + "_" + BitConverter.ToString(hash, 0, 4).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}

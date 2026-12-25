using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Commander.Services
{
    /// <summary>
    /// Keeps the last downloaded copy of each deck, exactly as the deck site sent it, one file per deck ID.
    /// </summary>
    public sealed class DeckDiskCache
    {
        private readonly string _folder;

        /// <param name="folder">In Unity: Application.persistentDataPath + "/DeckCache".</param>
        public DeckDiskCache(string folder)
        {
            _folder = folder;
            Directory.CreateDirectory(folder);
        }

        /// <returns>False when the deck was never saved or its file cannot be read.</returns>
        public bool TryRead(string deckId, out string json, out DateTimeOffset savedAt)
        {
            json = null;
            savedAt = default;
            try
            {
                var path = PathOf(deckId);
                if (!File.Exists(path)) return false;
                json = File.ReadAllText(path);
                savedAt = File.GetLastWriteTime(path);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>The IDs of all saved decks, the last one saved first.</summary>
        public IReadOnlyList<string> GetDeckIds()
        {
            try
            {
                return new DirectoryInfo(_folder).GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc)
                    .Select(f => Path.GetFileNameWithoutExtension(f.Name)).ToList();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }

        public void Write(string deckId, string json) => AtomicFile.Write(PathOf(deckId), Encoding.UTF8.GetBytes(json));

        /// <returns>False when the deck was never saved or its file cannot be deleted.</returns>
        public bool Remove(string deckId)
        {
            try
            {
                if (!File.Exists(PathOf(deckId))) return false;
                File.Delete(PathOf(deckId));
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Deck IDs contain only digits, so they are safe as file names.</summary>
        private string PathOf(string deckId) => Path.Combine(_folder, deckId + ".json");
    }
}

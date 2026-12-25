using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Commander.Client;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>Loads the images of the cards on the table in the background, and lets go of those not needed any more.</summary>
    internal sealed class CardImages : IDisposable
    {
        /// <summary>A full-size card image takes about 4 MB.</summary>
        private const int MaximumImages = 80;

        private readonly ScryfallClient _scryfall;
        private readonly Action _onLoaded;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();
        private int _generation;

        private sealed class Entry
        {
            /// <summary>Null while loading, and for good if that failed.</summary>
            public Texture2D Texture;
            public int LastUsed;
        }

        public CardImages(ScryfallClient scryfall, Action onLoaded)
        {
            _scryfall = scryfall;
            _onLoaded = onLoaded;
        }

        /// <summary>The image, or null if there is none or it is not here yet.</summary>
        public Texture2D Get(TableCard card)
        {
            // Tokens with different pictures can have the same number, so the address of the picture stands for it.
            var key = card.IsFaceUp ? card.Definition.GetImageUris(card.ImageIndex)?.BestFullCard : null;
            if (key == null) return null;
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = _entries[key] = new Entry();
                Load(card.Definition, card.ImageIndex, entry);
            }
            entry.LastUsed = _generation;
            return entry.Texture;
        }

        /// <summary>Call this once everything on the table has asked for its image.</summary>
        public void ReleaseUnused()
        {
            var unused = _entries.Where(e => e.Value.Texture != null && e.Value.LastUsed < _generation)
                .OrderBy(e => e.Value.LastUsed).Take(Math.Max(0, _entries.Count - MaximumImages)).ToList();
            foreach (var pair in unused)
            {
                Object.Destroy(pair.Value.Texture);
                _entries.Remove(pair.Key);
            }
            _generation++;
        }

        public void Dispose()
        {
            _cancellation.Cancel();
            _cancellation.Dispose();
            foreach (var entry in _entries.Values.Where(e => e.Texture != null)) Object.Destroy(entry.Texture);
            _entries.Clear();
        }

        private async void Load(CardDefinition card, int imageIndex, Entry entry)
        {
            var token = _cancellation.Token;
            try
            {
                var path = await _scryfall.GetCardImageAsync(card, imageIndex, token);
                token.ThrowIfCancellationRequested();
                if (path == null) return;
                var texture = await CardTextureLoader.LoadAsync(path, token);
                if (token.IsCancellationRequested)
                {
                    Object.Destroy(texture);
                    return;
                }
                entry.Texture = texture;
                _onLoaded();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The table was closed.
            }
            catch (Exception e)
            {
                // The card stays readable without its image, so this does not stop the game.
                Debug.LogWarning($"No image for {card.Name}: {e.Message}");
            }
        }
    }
}

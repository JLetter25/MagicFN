using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Commander.Client
{
    /// <summary>
    /// Shows the art of cards, without the frame, as the background of parts of the interface. Scryfall asks whoever does this
    /// to name the artist nearby or to show the full card as well, and not to change the colors of the art or draw over it.
    /// </summary>
    internal sealed class CardArt : IDisposable
    {
        /// <summary>On every element that has its art, for example to hide the letter that stands for it until then.</summary>
        public const string ShownClass = "has-art";

        private readonly ScryfallClient _scryfall;
        private readonly CancellationTokenSource _closing = new CancellationTokenSource();
        private readonly Dictionary<string, Task<Texture2D>> _pictures = new Dictionary<string, Task<Texture2D>>();

        /// <summary>What each element should show, because another card can be asked for before the first one has arrived.</summary>
        private readonly Dictionary<VisualElement, string> _wanted = new Dictionary<VisualElement, string>();

        public CardArt(ScryfallClient scryfall) => _scryfall = scryfall;

        /// <param name="element">What gets the art as its background.</param>
        /// <param name="card">Null for no art.</param>
        public async void Show(VisualElement element, CardDefinition card)
        {
            var url = card?.GetImageUris()?.ArtCrop;
            if (_wanted.TryGetValue(element, out var last) && last == url) return;
            _wanted[element] = url;
            Set(element, null);
            if (url == null) return;
            if (!_pictures.TryGetValue(url, out var loading)) loading = _pictures[url] = LoadAsync(card);
            var picture = await loading;
            if (!_closing.IsCancellationRequested && _wanted.TryGetValue(element, out var wanted) && wanted == url) Set(element, picture);
        }

        /// <summary>Call this for elements that are not used any more.</summary>
        public void Forget(VisualElement element) => _wanted.Remove(element);

        public void Dispose()
        {
            _closing.Cancel();
            _wanted.Clear();
            foreach (var picture in _pictures.Values)
            {
                if (picture.Status == TaskStatus.RanToCompletion && picture.Result != null) Object.Destroy(picture.Result);
            }
            _pictures.Clear();
        }

        private static void Set(VisualElement element, Texture2D picture)
        {
            element.style.backgroundImage = picture == null ? new StyleBackground(StyleKeyword.Null) : new StyleBackground(picture);
            element.EnableInClassList(ShownClass, picture != null);
        }

        /// <returns>Null when there is no picture. Everything can be used without it.</returns>
        private async Task<Texture2D> LoadAsync(CardDefinition card)
        {
            var token = _closing.Token;
            try
            {
                var path = await _scryfall.GetArtAsync(card, token);
                if (path == null) return null;
                var picture = await CardTextureLoader.LoadAsync(path, token);
                if (!token.IsCancellationRequested) return picture;
                Object.Destroy(picture);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // The screen was closed.
            }
            catch (Exception e)
            {
                Debug.LogWarning($"No art for {card.Name}: {e.Message}");
            }
            return null;
        }
    }
}

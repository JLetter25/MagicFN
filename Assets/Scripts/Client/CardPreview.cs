using System;
using System.Threading;
using Commander.Core.Models;
using Commander.Services;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Commander.Client
{
    /// <summary>One card, large enough to read: its Scryfall image, and its name, type and rules text.</summary>
    internal sealed class CardPreview : VisualElement, IDisposable
    {
        private readonly ScryfallClient _scryfall;
        private readonly Image _image;
        private readonly Label _imageStatus;
        private readonly Button _flipButton;
        private readonly Label _name;
        private readonly ManaCostView _cost;
        private readonly Label _type;
        private readonly Label _text;

        private CardDefinition _card;
        private int _face;
        private Texture2D _texture;
        private CancellationTokenSource _loading;

        public CardPreview(ScryfallClient scryfall)
        {
            _scryfall = scryfall;
            AddToClassList("preview-column");
            _image = this.Add(new Image { name = "card-image", scaleMode = ScaleMode.ScaleToFit }, "card-image");
            _imageStatus = _image.Add(new Label(), "image-status");
            _flipButton = this.Add(new Button(Flip) { text = "Show other side", name = "flip-card" }, "primary-button");
            _flipButton.AddToClassList("flip-button");
            var top = this.Add(new VisualElement(), "card-name-row");
            _name = top.Add(new Label(), "card-name");
            _cost = top.Add(new ManaCostView(), "card-cost");
            _type = this.Add(new Label(), "card-type");
            _text = this.Add(new ScrollView(), "card-text-area").Add(new Label(), "card-text");
            ShowNothing();
        }

        public void ShowNothing() => Show(null, "", "", "Select a card to preview it.");

        /// <param name="name">The name in the deck list, for a card that was not found.</param>
        /// <param name="card">Null when the card could not be found.</param>
        public void Show(string name, CardDefinition card)
        {
            if (card == null) Show(null, name, "", "This card was not found on Scryfall.");
            else Show(card, card.Name, card.TypeLine + FormatStats(card), card.OracleText);
        }

        public void Dispose()
        {
            CancelLoading();
            ReplaceTexture(null);
        }

        private void Show(CardDefinition card, string name, string type, string text)
        {
            _card = card;
            _face = 0;
            _name.text = name;
            _cost.Show(card?.ManaCost);
            _type.text = type;
            _text.text = ManaCostView.ToReadable(text);
            _flipButton.style.display = card != null && card.ImageCount > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            LoadImage();
        }

        private static string FormatStats(CardDefinition card)
        {
            if (card.Power != null) return $"  ({card.Power}/{card.Toughness})";
            return card.Loyalty != null ? $"  (loyalty {card.Loyalty})" : "";
        }

        private void Flip()
        {
            if (_card == null) return;
            _face = (_face + 1) % _card.ImageCount;
            LoadImage();
        }

        private async void LoadImage()
        {
            CancelLoading();
            ReplaceTexture(null);
            _imageStatus.text = "";
            if (_card == null) return;

            var token = (_loading = new CancellationTokenSource()).Token;
            _imageStatus.text = "Loading image...";
            try
            {
                var path = await _scryfall.GetCardImageAsync(_card, _face, token);
                token.ThrowIfCancellationRequested();
                if (path == null)
                {
                    _imageStatus.text = "Scryfall has no image for this card.";
                    return;
                }

                var texture = await CardTextureLoader.LoadAsync(path, token);
                ReplaceTexture(texture);
                _imageStatus.text = "";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Another card was selected first.
            }
            catch (Exception e)
            {
                if (!(e is ServiceException)) Debug.LogException(e);
                if (!token.IsCancellationRequested) _imageStatus.text = e.Message;
            }
        }

        private void ReplaceTexture(Texture2D texture)
        {
            _image.image = texture;
            if (_texture != null) Object.Destroy(_texture);
            _texture = texture;
        }

        private void CancelLoading()
        {
            _loading?.Cancel();
            _loading?.Dispose();
            _loading = null;
        }
    }
}

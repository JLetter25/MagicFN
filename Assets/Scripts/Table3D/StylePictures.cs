using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Client;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>A play mat or a card back as it is drawn.</summary>
    internal readonly struct StylePicture
    {
        public StylePicture(Texture2D texture, float light, float frame)
        {
            Texture = texture;
            Light = light;
            Frame = frame;
        }

        public Texture2D Texture { get; }

        /// <summary>See <see cref="MatShape.FindShade"/>.</summary>
        public float Light { get; }

        /// <summary>See <see cref="MatShape.FrameWidth"/>.</summary>
        public float Frame { get; }
    }

    /// <summary>Loads the pictures of play mats and card backs, those that come with the game and those that people have added.</summary>
    internal sealed class StylePictures : IDisposable
    {
        private readonly Dictionary<string, Texture2D> _own = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, float> _light = new Dictionary<string, float>();
        private readonly HashSet<string> _used = new HashSet<string>();

        /// <summary>What a player's mat or back looks like.</summary>
        /// <param name="kind">Mat or back.</param>
        /// <param name="style">What the player has chosen. For bots, <see cref="PlayerStyle.Automatic"/>.</param>
        /// <param name="commander">Decides when nothing was chosen, or when the chosen picture is not here.</param>
        /// <returns>Null for no picture.</returns>
        public StylePicture? Find(StyleKind kind, PlayerStyle style, TableCard commander)
        {
            var choice = style.Get(kind);
            if (choice.IsPlain) return null;
            if (style.GetPicture(kind) is OwnPicture own && Get(own) is Texture2D texture) return new StylePicture(texture, _light[own.Hash], 0);
            var ready = choice.FindReady(kind) ?? TableStyles.FindAutomatic(kind, commander);
            var picture = ready == null ? null : Get(ready);
            return picture == null ? (StylePicture?)null : new StylePicture(picture, ready.Light, kind == StyleKind.Mat ? MatShape.FrameWidth : 0);
        }

        public Texture2D Get(ReadyStyle style) => Resources.Load<Texture2D>(style.Resource);

        /// <returns>Null when it cannot be read.</returns>
        public Texture2D Get(OwnPicture picture)
        {
            _used.Add(picture.Hash);
            if (_own.TryGetValue(picture.Hash, out var known)) return known;
            var texture = CardTextureLoader.CreateTexture(picture.Hash);
            var info = PictureFile.Read(picture.Bytes);
            // It has to be as large as its first bytes said when it was checked.
            if (!texture.LoadImage(picture.Bytes, markNonReadable: false) || texture.width != info?.Width || texture.height != info?.Height)
            {
                Object.Destroy(texture);
                return _own[picture.Hash] = null;
            }
            _light[picture.Hash] = FindLight(texture);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return _own[picture.Hash] = texture;
        }

        private static float FindLight(Texture2D texture)
        {
            // A smaller version of the picture says it as well.
            var colors = texture.GetPixels(Math.Min(4, texture.mipmapCount - 1));
            return colors.Average(c => Mathf.GammaToLinearSpace(0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b));
        }

        /// <summary>Call this once everything that is shown has asked for its picture.</summary>
        public void ReleaseUnused()
        {
            foreach (var hash in _own.Keys.Where(k => !_used.Contains(k)).ToList())
            {
                if (_own[hash] != null) Object.Destroy(_own[hash]);
                _own.Remove(hash);
            }
            _used.Clear();
        }

        public void Dispose()
        {
            _used.Clear();
            ReleaseUnused();
        }
    }
}

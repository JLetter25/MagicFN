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
        public StylePicture(Texture2D texture, float shade, float frame)
        {
            Texture = texture;
            Shade = shade;
            Frame = frame;
        }

        public Texture2D Texture { get; }

        /// <summary>By how much a mat is darkened, see <see cref="MatShape.FindShade"/>.</summary>
        public float Shade { get; }

        /// <summary>See <see cref="MatShape.FrameWidth"/>.</summary>
        public float Frame { get; }
    }

    /// <summary>Loads the pictures of play mats and card backs, those that come with the game and those that people have added.</summary>
    internal sealed class StylePictures : IDisposable
    {
        /// <summary>The own pictures by their hashes, and the blends by the mats that are in them.</summary>
        private readonly Dictionary<string, Texture2D> _made = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, float> _light = new Dictionary<string, float>();
        private readonly HashSet<string> _used = new HashSet<string>();

        /// <summary>What a player's mat or back looks like.</summary>
        /// <param name="kind">Mat or back.</param>
        /// <param name="style">What the player has chosen. For bots, <see cref="PlayerStyle.Automatic"/>.</param>
        /// <param name="commanders">They decide when nothing was chosen, or when the chosen picture is not here.</param>
        /// <returns>Null for no picture.</returns>
        public StylePicture? Find(StyleKind kind, PlayerStyle style, IReadOnlyList<TableCard> commanders)
        {
            var choice = style.Get(kind);
            if (choice.IsPlain) return null;
            if (style.GetPicture(kind) is OwnPicture own && Get(own) is Texture2D texture) return new StylePicture(texture, MatShape.FindShade(_light[own.Hash]), 0);
            return Get(choice.FindReady(kind) is ReadyStyle ready ? new[] { ready } : TableStyles.FindAutomatic(kind, commanders));
        }

        /// <summary>What <see cref="TableStyles.FindAutomatic(StyleKind, IReadOnlyList{TableCard})"/> has found, as one picture.</summary>
        /// <returns>Null for no picture.</returns>
        public StylePicture? Get(IReadOnlyList<ReadyStyle> styles)
        {
            if (styles.Count == 0) return null;
            if (styles.Count > 1) return Blend(styles);
            var picture = Get(styles[0]);
            return picture == null ? (StylePicture?)null : new StylePicture(picture, MatShape.FindShade(styles[0].Light), styles[0].Kind == StyleKind.Mat ? MatShape.FrameWidth : 0);
        }

        public Texture2D Get(ReadyStyle style) => Resources.Load<Texture2D>(style.Resource);

        /// <returns>Null when it cannot be read.</returns>
        public Texture2D Get(OwnPicture picture)
        {
            _used.Add(picture.Hash);
            if (_made.TryGetValue(picture.Hash, out var known)) return known;
            var texture = CardTextureLoader.CreateTexture(picture.Hash);
            var info = PictureFile.Read(picture.Bytes);
            // It has to be as large as its first bytes said when it was checked.
            if (!texture.LoadImage(picture.Bytes, markNonReadable: false) || texture.width != info?.Width || texture.height != info?.Height)
            {
                Object.Destroy(texture);
                return _made[picture.Hash] = null;
            }
            _light[picture.Hash] = FindLight(texture);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return _made[picture.Hash] = texture;
        }

        private StylePicture? Blend(IReadOnlyList<ReadyStyle> mats)
        {
            var layers = MatBlend.Make(mats);
            // The picture is as bright as it can be, because it is also shown in the settings, and the table darkens it as a whole.
            var shade = layers.Max(l => l.Shade);
            var key = string.Join("+", mats.Select(m => m.Id));
            _used.Add(key);
            if (!_made.TryGetValue(key, out var texture)) _made[key] = texture = MatBlender.Draw(key, layers, shade, Get);
            return texture == null ? (StylePicture?)null : new StylePicture(texture, shade, 0);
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
            foreach (var hash in _made.Keys.Where(k => !_used.Contains(k)).ToList())
            {
                if (_made[hash] != null) Object.Destroy(_made[hash]);
                _made.Remove(hash);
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

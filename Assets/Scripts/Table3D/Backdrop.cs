using System;
using System.Collections.Generic;
using System.Linq;
using Commander.Core.Models;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>The background of the menu, and of the table when the play mat has no picture. See <see cref="BackdropPainter"/>.</summary>
    internal static class Backdrop
    {
        private const int Width = 768;
        private const int Height = 432;
        public static readonly Color Edge = new Color(BackdropPainter.Edge.R, BackdropPainter.Edge.G, BackdropPainter.Edge.B);

        /// <summary>The caller destroys it.</summary>
        /// <param name="colors">Letters from WUBRG, or none.</param>
        public static Texture2D Create(IEnumerable<string> colors = null)
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGB24, mipChain: false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            texture.LoadRawTextureData(BackdropPainter.Paint(Width, Height, colors));
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }

        /// <summary>The same for everybody who has these colors, to notice when another background is needed.</summary>
        public static string GetKey(IEnumerable<string> colors) => string.Concat((colors ?? new string[0]).OrderBy(c => c));
    }

    /// <summary>The backdrop behind a whole screen, lit by the colors of a deck.</summary>
    internal sealed class BackdropImage : IDisposable
    {
        private readonly VisualElement _screen;
        private Texture2D _picture;
        private string _colors;

        public BackdropImage(VisualElement screen)
        {
            _screen = screen;
            Show(new CardDefinition[0]);
        }

        public void Show(IEnumerable<CardDefinition> commanders)
        {
            var colors = commanders.SelectMany(c => c.ColorIdentity).Distinct().ToList();
            var key = Backdrop.GetKey(colors);
            if (key == _colors) return;
            _colors = key;
            var last = _picture;
            _picture = Backdrop.Create(colors);
            _screen.style.backgroundImage = new StyleBackground(_picture);
            if (last != null) Object.Destroy(last);
        }

        public void Dispose() => Object.Destroy(_picture);
    }
}

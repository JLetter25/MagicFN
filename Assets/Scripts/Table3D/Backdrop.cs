using System.Collections.Generic;
using System.Linq;
using UnityEngine;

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
}

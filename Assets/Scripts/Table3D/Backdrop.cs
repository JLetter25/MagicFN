using UnityEngine;

namespace Commander.Table3D
{
    /// <summary>The background of the menu, and of the table when the play mat has no picture: lighter in the middle.</summary>
    internal static class Backdrop
    {
        private const int Width = 512;
        private const int Height = 288;
        public static readonly Color Edge = new Color32(12, 17, 29, 255);
        private static readonly Color Middle = new Color32(38, 58, 84, 255);

        /// <summary>The caller destroys it.</summary>
        public static Texture2D Create()
        {
            var texture = new Texture2D(Width, Height, TextureFormat.RGBA32, mipChain: false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var random = new System.Random(1);
            var pixels = new Color[Width * Height];
            for (var i = 0; i < pixels.Length; i++)
            {
                var x = (i % Width + 0.5f) / Width * 2 - 1;
                var y = (i / Width + 0.5f) / Height * 2 - 1;
                var color = Color.Lerp(Middle, Edge, Mathf.SmoothStep(0, 1, Mathf.Sqrt(x * x * 0.8f + y * y * 0.6f)));
                // A little noise, because a smooth dark color change shows as stripes.
                var noise = ((float)random.NextDouble() - 0.5f) / 128;
                pixels[i] = new Color(color.r + noise, color.g + noise, color.b + noise);
            }
            texture.SetPixels(pixels);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }
    }
}

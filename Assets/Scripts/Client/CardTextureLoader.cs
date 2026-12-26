using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Commander.Client
{
    /// <summary>Turns cached card image files into textures.</summary>
    public static class CardTextureLoader
    {
        /// <summary>Loads a PNG or JPG file. Call it from the main thread. The caller destroys the texture.</summary>
        public static async Task<Texture2D> LoadAsync(string path, CancellationToken cancellationToken = default)
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var texture = CreateTexture(Path.GetFileNameWithoutExtension(path));
            if (texture.LoadImage(bytes, markNonReadable: false))
            {
                DarkenCorners(texture);
                texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                return texture;
            }

            Object.Destroy(texture);
            File.Delete(path); // Unreadable, so let the next attempt download it again.
            throw new InvalidDataException("The saved card image was damaged. Select the card again to download it.");
        }

        /// <summary>
        /// For a picture that is loaded into it. Cards are often drawn much smaller than their image. Without the smaller versions of a
        /// mip chain, the text and lines on them break up into dots.
        /// </summary>
        public static Texture2D CreateTexture(string name) => new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true)
        {
            name = name,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
            mipMapBias = -0.5f,
            hideFlags = HideFlags.DontSave
        };

        /// <summary>
        /// The see-through corners of a card image are white underneath, which shows as light marks when the image is drawn
        /// smaller. This only changes what cannot be seen.
        /// </summary>
        private static void DarkenCorners(Texture2D texture)
        {
            var size = texture.width / 12;
            foreach (var x in new[] { 0, texture.width - size })
            {
                foreach (var y in new[] { 0, texture.height - size })
                {
                    var pixels = texture.GetPixels(x, y, size, size);
                    for (var i = 0; i < pixels.Length; i++)
                    {
                        if (pixels[i].a < 1) pixels[i] = new Color(0, 0, 0, pixels[i].a);
                    }
                    texture.SetPixels(x, y, size, size, pixels);
                }
            }
        }
    }
}

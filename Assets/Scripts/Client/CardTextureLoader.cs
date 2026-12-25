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

            // Cards are often drawn much smaller than their image. Without the smaller versions of a mip chain, the
            // text and lines on them break up into dots.
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true)
            {
                name = Path.GetFileNameWithoutExtension(path),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
                mipMapBias = -0.5f,
                hideFlags = HideFlags.DontSave
            };
            if (texture.LoadImage(bytes, markNonReadable: false))
            {
                texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                return texture;
            }

            Object.Destroy(texture);
            File.Delete(path); // Unreadable, so let the next attempt download it again.
            throw new InvalidDataException("The saved card image was damaged. Select the card again to download it.");
        }
    }
}

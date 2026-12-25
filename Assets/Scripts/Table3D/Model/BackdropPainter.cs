using System;
using System.Collections.Generic;
using System.Linq;

namespace Commander.Table3D
{
    /// <summary>
    /// Works out the background of the menu and the table: dark, with soft light in the colors of a commander, so that every
    /// deck has a mood of its own and the cards still stand out.
    /// </summary>
    public static class BackdropPainter
    {
        /// <summary>The color at the edges, as red, green and blue from 0 to 1. It is also what lies behind the picture.</summary>
        public static readonly (float R, float G, float B) Edge = (0.035f, 0.043f, 0.078f);

        private static readonly (float R, float G, float B) Plain = (0.15f, 0.23f, 0.36f);

        private static readonly Dictionary<char, (float R, float G, float B)> Lights = new Dictionary<char, (float, float, float)>
        {
            ['W'] = (0.42f, 0.35f, 0.22f),
            ['U'] = (0.07f, 0.30f, 0.50f),
            ['B'] = (0.29f, 0.17f, 0.42f),
            ['R'] = (0.50f, 0.16f, 0.11f),
            ['G'] = (0.09f, 0.36f, 0.25f)
        };

        /// <summary>Where the light of each color falls, from -1 to 1 with up being positive, and how far it reaches.</summary>
        private static readonly (float X, float Y, float Reach)[] Places = { (-0.45f, 0.35f, 1.15f), (0.55f, -0.30f, 1.1f), (0.35f, 0.75f, 0.85f), (-0.65f, -0.75f, 0.85f), (0, 0, 0.7f) };

        /// <param name="width">In pixels.</param>
        /// <param name="height">In pixels.</param>
        /// <param name="colors">Letters from WUBRG, or none for a plain blue.</param>
        /// <returns>Red, green and blue for each pixel, from the lower left on.</returns>
        public static byte[] Paint(int width, int height, IEnumerable<string> colors)
        {
            var lights = (colors ?? new string[0]).Where(c => c.Length == 1 && Lights.ContainsKey(c[0])).Select(c => Lights[c[0]]).Distinct().ToList();
            if (lights.Count == 0) lights.Add(Plain);
            if (lights.Count == 1) lights.Add(lights[0]);
            // With many colors, each has to be weaker, or all of them together would be too bright.
            var strength = lights.Count <= 2 ? 0.78f : 0.62f;

            var pixels = new byte[width * height * 3];
            var random = new Random(1);
            for (var i = 0; i < width * height; i++)
            {
                var x = (i % width + 0.5f) / width * 2 - 1;
                var y = (i / width + 0.5f) / height * 2 - 1;
                var (r, g, b) = Edge;
                for (var light = 0; light < lights.Count; light++)
                {
                    var (placeX, placeY, reach) = Places[light];
                    var far = (float)Math.Sqrt((x - placeX) * (x - placeX) + (y - placeY) * (y - placeY) * 0.7f) / reach;
                    var share = Fade(1 - far) * strength;
                    r += lights[light].R * share;
                    g += lights[light].G * share;
                    b += lights[light].B * share;
                }
                // Darker towards the corners, so that the eye stays in the middle.
                var shade = 1 - 0.55f * Fade((x * x + y * y - 0.55f) / 1.3f);
                // A little noise, because a smooth dark color change shows as stripes.
                var noise = ((float)random.NextDouble() - 0.5f) / 110;
                pixels[i * 3] = ToByte(r * shade + noise);
                pixels[i * 3 + 1] = ToByte(g * shade + noise);
                pixels[i * 3 + 2] = ToByte(b * shade + noise);
            }
            return pixels;
        }

        private static float Fade(float part)
        {
            part = Math.Max(0, Math.Min(1, part));
            return part * part * (3 - 2 * part);
        }

        private static byte ToByte(float part) => (byte)Math.Max(0, Math.Min(255, part * 255 + 0.5f));
    }
}

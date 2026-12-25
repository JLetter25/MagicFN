using System;

namespace Commander.Table3D
{
    /// <summary>How large the interface is drawn. All its sizes are made for a screen of 1600 by 900.</summary>
    public static class ScreenScale
    {
        private const float Width = 1600;
        private const float Height = 900;

        /// <summary>That of a screen with 1920 by 1080 pixels, the smallest one that the layout is made for.</summary>
        private const float FullHd = 1.2f;

        /// <summary>
        /// Larger screens show more instead of only the same in larger. With 1 everything would grow with the screen, and with
        /// 0 nothing.
        /// </summary>
        private const float Growth = 0.75f;

        /// <param name="width">Of the window, in pixels.</param>
        /// <param name="height">Of the window, in pixels.</param>
        /// <param name="percent">What the player prefers, see <see cref="LocalSettings.InterfaceSize"/>.</param>
        /// <returns>How many pixels one unit of the interface takes.</returns>
        public static float Find(int width, int height, int percent)
        {
            var fit = Math.Max(0.1f, Math.Min(width / Width, height / Height));
            var scale = fit <= FullHd ? fit : FullHd * (float)Math.Pow(fit / FullHd, Growth);
            // What does not fit is worse than small text.
            return Math.Min(fit, scale * percent / 100);
        }
    }
}

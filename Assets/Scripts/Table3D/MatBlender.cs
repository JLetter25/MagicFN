using System;
using System.Collections.Generic;
using Commander.Client;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>Draws a <see cref="MatBlend"/> into a picture, once for each combination of colors that is on the table.</summary>
    internal static class MatBlender
    {
        /// <summary>A soft edge is drawn in so many strips.</summary>
        private const int FadeSteps = 12;

        /// <param name="name">For the picture.</param>
        /// <param name="layers">What to draw.</param>
        /// <param name="brightest">The shade that is left as it is. The others are darkened in relation to it.</param>
        /// <param name="load">Loads the picture of a mat.</param>
        /// <returns>Null when a mat is missing.</returns>
        public static Texture2D Draw(string name, IReadOnlyList<MatLayer> layers, float brightest, Func<ReadyStyle, Texture2D> load)
        {
            var pictures = new List<Texture2D>();
            foreach (var layer in layers)
            {
                var picture = load(layer.Mat);
                if (picture == null) return null;
                pictures.Add(picture);
            }

            // Without the drawn frame, which would end in the middle of the mat.
            var frame = MatShape.FrameWidth * pictures[0].height;
            var (width, height) = (Mathf.RoundToInt(pictures[0].width - 2 * frame), Mathf.RoundToInt(pictures[0].height - 2 * frame));
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var material = FlatShapes.CreateMaterial(Color.white);
            var before = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(clearDepth: true, clearColor: true, Color.black);
                GL.PushMatrix();
                GL.LoadOrtho();
                for (var i = 0; i < layers.Count; i++)
                {
                    material.mainTexture = pictures[i];
                    material.SetPass(0);
                    DrawLayer(layers[i], layers[i].Shade / brightest, (float)pictures[i].width / pictures[i].height);
                }
                GL.PopMatrix();

                var texture = CardTextureLoader.CreateTexture(name);
                texture.Reinitialize(width, height);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, recalculateMipMaps: false);
                texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                return texture;
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(material);
            }
        }

        private static void DrawLayer(MatLayer layer, float shade, float shape)
        {
            var part = MatShape.Fit(shape, (shape - 2 * MatShape.FrameWidth) / (1 - 2 * MatShape.FrameWidth), MatShape.FrameWidth);
            void AddLine(float x, float slant, float alpha)
            {
                // Mixed in linear light, as everything on the table.
                GL.Color(new Color(shade, shade, shade, alpha));
                for (var y = 0; y <= 1; y++)
                {
                    var place = x + (y - 0.5f) * slant;
                    GL.TexCoord2(part.X + (place - layer.Shift) * part.Width, part.Y + y * part.Height);
                    GL.Vertex3(place, y, 0);
                }
            }

            GL.Begin(GL.TRIANGLE_STRIP);
            if (layer.Edge is float edge)
            {
                for (var i = 0; i <= FadeSteps; i++)
                {
                    var t = (float)i / FadeSteps;
                    AddLine(edge + (2 * t - 1) * layer.Fade, MatBlend.Slant, Mathf.SmoothStep(0, 1, t));
                }
            }
            else AddLine(0, 0, 1);
            AddLine(1, 0, 1);
            GL.End();
        }
    }
}

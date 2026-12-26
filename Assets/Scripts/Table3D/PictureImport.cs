using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Commander.Table3D
{
    /// <summary>Lets you choose a picture on your computer, and makes a play mat or a card back from it.</summary>
    internal static class PictureImport
    {
        private const string Title = "Choose a JPEG or PNG picture";

        /// <summary>From the best on. The first one that is small enough is taken.</summary>
        private static readonly int[] Qualities = { 88, 80, 72, 62, 50, 38, 25 };

        /// <summary>
        /// Opens the window of the computer for choosing a file. The game goes on meanwhile, because friends may be waiting.
        /// </summary>
        /// <returns>The path, or null when none was chosen.</returns>
        public static Task<string> ChooseFileAsync()
        {
#if UNITY_EDITOR
            var path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(Title, "", new[] { "Pictures", "jpg,jpeg,png" });
            return Task.FromResult(string.IsNullOrEmpty(path) ? null : path);
#else
            switch (Application.platform)
            {
                case RuntimePlatform.OSXPlayer: return Task.Run(ChooseOnMac);
                case RuntimePlatform.WindowsPlayer: return ChooseOnWindows();
                default: throw new PlatformNotSupportedException();
            }
#endif
        }

        /// <param name="kind">What it is for.</param>
        /// <param name="path">The file that was chosen.</param>
        /// <param name="picture">Made smaller, and without anything that a camera has noted in the file, such as the place.</param>
        /// <returns>What is wrong, or null.</returns>
        public static string Make(StyleKind kind, string path, out OwnPicture picture)
        {
            picture = null;
            if (new FileInfo(path).Length > PictureFile.MostFileBytes) return "That file is too large. Choose one of at most 40 MB.";
            var bytes = File.ReadAllBytes(path);
            if (PictureFile.CheckChosen(bytes, out var info) is string problem) return problem;
            var loaded = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            try
            {
                if (!loaded.LoadImage(bytes) || loaded.width != info.Width || loaded.height != info.Height) return "That picture cannot be read. Try to save it anew as a PNG or JPEG file.";
                var plan = new PicturePlan(kind, info);
                var pixels = plan.Arrange(Scale(loaded, plan.ScaledWidth, plan.ScaledHeight));
                picture = Encode(kind, pixels, plan.Width, plan.Height);
                return picture == null ? "That picture has too many details. Try a smaller one." : null;
            }
            finally
            {
                Object.Destroy(loaded);
            }
        }

        private static Color32[] Scale(Texture2D picture, int width, int height)
        {
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            var read = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
            try
            {
                Graphics.Blit(picture, target);
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                return read.GetPixels32();
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(read);
            }
        }

        private static OwnPicture Encode(StyleKind kind, Color32[] pixels, int width, int height)
        {
            // Nothing lies behind the see-through parts of a picture, so they become dark.
            for (var i = 0; i < pixels.Length; i++)
            {
                var pixel = pixels[i];
                pixels[i] = new Color32((byte)(pixel.r * pixel.a / 255), (byte)(pixel.g * pixel.a / 255), (byte)(pixel.b * pixel.a / 255), 255);
            }
            var texture = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            try
            {
                texture.SetPixels32(pixels);
                foreach (var quality in Qualities)
                {
                    if (OwnPicture.TryCreate(kind, texture.EncodeToJPG(quality)) is OwnPicture picture) return picture;
                }
                return null;
            }
            finally
            {
                Object.Destroy(texture);
            }
        }

        // ---------------------------------------------------------------- Mac

        /// <summary>A small script of the system shows the window, because Unity has no way to do it.</summary>
        private static string ChooseOnMac()
        {
            var start = new ProcessStartInfo("/usr/bin/osascript") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            foreach (var line in new[] { "activate", $"POSIX path of (choose file with prompt \"{Title}\" of type {{\"public.jpeg\", \"public.png\"}})" })
            {
                start.ArgumentList.Add("-e");
                start.ArgumentList.Add(line);
            }
            using (var script = Process.Start(start))
            {
                var problem = script.StandardError.ReadToEndAsync();
                var path = script.StandardOutput.ReadToEnd().TrimEnd('\n');
                script.WaitForExit();
                if (script.ExitCode == 0 && path.Length > 0) return path;
                return problem.Result.Contains("-128") ? null : throw new IOException(problem.Result); // The number of Cancel.
            }
        }

        // ---------------------------------------------------------------- Windows

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int Size;
            public IntPtr Owner;
            public IntPtr Instance;
            public string Filter;
            public IntPtr CustomFilter;
            public int MaxCustomFilter;
            public int FilterIndex;
            public IntPtr File;
            public int MaxFile;
            public IntPtr FileTitle;
            public int MaxFileTitle;
            public string InitialFolder;
            public string Title;
            public int Flags;
            public short FileOffset;
            public short FileExtension;
            public string DefaultExtension;
            public IntPtr CustomData;
            public IntPtr Hook;
            public IntPtr TemplateName;
            public IntPtr Reserved;
            public int MoreReserved;
            public int MoreFlags;
        }

        // Explorer look, existing files only, no box for read-only, and the current folder stays.
        private const int DialogFlags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000004 | 0x00000008;
        private const int LongestPath = 4096;

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetOpenFileNameW(ref OpenFileName settings);

        [DllImport("comdlg32.dll")]
        private static extern int CommDlgExtendedError();

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        /// <summary>It needs a thread of its own, or the whole game would stand still until it is closed.</summary>
        private static Task<string> ChooseOnWindows()
        {
            var owner = GetActiveWindow();
            var result = new TaskCompletionSource<string>();
            var thread = new Thread(() =>
            {
                var file = Marshal.AllocHGlobal(LongestPath * 2);
                try
                {
                    Marshal.WriteInt16(file, 0);
                    var settings = new OpenFileName
                    {
                        Size = Marshal.SizeOf<OpenFileName>(), Owner = owner, Filter = "Pictures (JPEG, PNG)\0*.jpg;*.jpeg;*.png\0\0", FilterIndex = 1,
                        File = file, MaxFile = LongestPath, Title = Title, Flags = DialogFlags
                    };
                    if (GetOpenFileNameW(ref settings)) result.SetResult(Marshal.PtrToStringUni(file));
                    else if (CommDlgExtendedError() is int problem && problem != 0) result.SetException(new IOException("The window for files answered " + problem + "."));
                    else result.SetResult(null);
                }
                catch (Exception e)
                {
                    result.TrySetException(e);
                }
                finally
                {
                    Marshal.FreeHGlobal(file);
                }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return result.Task;
        }
    }
}

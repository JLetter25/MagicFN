using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Commander.Services
{
    /// <summary>The page on GitHub with the finished apps. It is told nothing but what every download tells.</summary>
    public sealed class ReleasePage
    {
        /// <summary>For people who download it themselves.</summary>
        public const string Address = "https://github.com/JLetter25/MagicFN/releases/latest";

        private const string NewestAddress = "https://api.github.com/repos/JLetter25/MagicFN/releases/latest";
        private const string FilesAddress = "https://github.com/JLetter25/MagicFN/releases/download/";
        private const string ChecksumKind = "sha256:";

        private readonly HttpClient _http;
        private readonly TimeSpan _patience;

        /// <param name="patience">How long a download may stand still. 30 seconds when left out.</param>
        public ReleasePage(HttpClient http, TimeSpan? patience = null)
        {
            _http = http;
            _patience = patience ?? TimeSpan.FromSeconds(30);
        }

        /// <summary>The name of the zip file that the app builder makes.</summary>
        public static string GetFileName(Version version, string system) => $"MagicFN-{version}-{system}.zip";

        /// <param name="system">"Mac" or "Windows".</param>
        /// <returns>The newest version, or null when there is none for this system that is newer than the current one.</returns>
        /// <exception cref="ServiceException">The page did not answer.</exception>
        public async Task<GameUpdate> FindAsync(Version current, string system, CancellationToken token)
        {
            try
            {
                using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, NewestAddress, "application/vnd.github+json"))
                using (var response = await ServiceHttp.SendAsync(_http, request, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotFound) return null; // Nothing has been published yet.
                    if (!response.IsSuccessStatusCode) throw new ServiceException($"Looking for a new version failed: {(int)response.StatusCode}.");
                    return Read(await response.Content.ReadAsStringAsync().ConfigureAwait(false), current, system);
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is JsonException || e is IOException || (e is OperationCanceledException && !token.IsCancellationRequested))
            {
                throw new ServiceException("Looking for a new version failed.", e);
            }
        }

        private static GameUpdate Read(string text, Version current, string system)
        {
            var release = JObject.Parse(text);
            var tag = Regex.Match((string)release["tag_name"] ?? "", @"^v(\d{1,6}\.\d{1,6}\.\d{1,6})$");
            if (!tag.Success) return null;
            var version = Version.Parse(tag.Groups[1].Value);
            if (version <= current || !(release["assets"] is JArray files)) return null;
            foreach (var file in files)
            {
                if ((string)file["name"] != GetFileName(version, system)) continue;
                var url = (string)file["browser_download_url"] ?? "";
                var checksum = (string)file["digest"] ?? "";
                var size = (long?)file["size"] ?? 0;
                // Without a checksum nobody could tell whether the download is whole.
                if (!url.StartsWith(FilesAddress, StringComparison.Ordinal) || !Regex.IsMatch(checksum, "^" + ChecksumKind + "[0-9a-f]{64}$") || size <= 0) return null;
                return new GameUpdate(version, url, size, checksum.Substring(ChecksumKind.Length));
            }
            return null;
        }

        /// <param name="onProgress">Gets how much has arrived, from 0 to 1, on any thread.</param>
        /// <exception cref="ServiceException">The file did not arrive as it was published.</exception>
        public async Task DownloadAsync(GameUpdate update, string path, Action<float> onProgress, CancellationToken token)
        {
            try
            {
                using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, update.Url, "application/octet-stream"))
                using (var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                using (var hash = SHA256.Create())
                using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    if (!response.IsSuccessStatusCode) throw new ServiceException($"The new version could not be downloaded: {(int)response.StatusCode}.");
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        var buffer = new byte[1 << 16];
                        long total = 0;
                        int count;
                        while ((count = await ReadAsync(stream, buffer, token).ConfigureAwait(false)) > 0)
                        {
                            total += count;
                            if (total > update.Size) break;
                            hash.TransformBlock(buffer, 0, count, null, 0);
                            file.Write(buffer, 0, count);
                            onProgress?.Invoke((float)total / update.Size);
                        }
                        hash.TransformFinalBlock(buffer, 0, 0);
                        if (total != update.Size || ToText(hash.Hash) != update.Sha256) throw new ServiceException("The new version did not arrive as it was published.");
                    }
                }
            }
            catch (Exception e) when (e is HttpRequestException || e is WebException || e is IOException || e is TimeoutException || (e is OperationCanceledException && !token.IsCancellationRequested))
            {
                token.ThrowIfCancellationRequested();
                throw new ServiceException("The new version could not be downloaded.", e);
            }
        }

        /// <summary>The time limit of the HTTP client ends with the headers, and Unity's Mono does not always notice a cancellation here.</summary>
        private async Task<int> ReadAsync(Stream stream, byte[] buffer, CancellationToken token)
        {
            using (var waiting = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                var read = stream.ReadAsync(buffer, 0, buffer.Length, token);
                if (await Task.WhenAny(read, Task.Delay(_patience, waiting.Token)).ConfigureAwait(false) != read)
                {
                    _ = read.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted); // It fails when the stream is closed.
                    token.ThrowIfCancellationRequested();
                    throw new TimeoutException();
                }
                waiting.Cancel();
                return await read.ConfigureAwait(false);
            }
        }

        private static string ToText(byte[] bytes)
        {
            var text = new StringBuilder();
            foreach (var value in bytes) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }
}

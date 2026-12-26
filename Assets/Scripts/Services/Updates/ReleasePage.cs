using System;
using System.IO;
using System.Linq;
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
        /// <summary>What the app and its files are called. Up to version 0.16.0 it was <see cref="OldName"/>.</summary>
        public const string AppName = "ManaFN";
        public const string OldName = "MagicFN";

        /// <summary>For people who download it themselves. GitHub leads on from the old name of the page to the new one, but not the other way.</summary>
        public const string Address = "https://github.com/JLetter25/MagicFN/releases";

        /// <summary>The newest stable version. Those that are marked as pre-releases, the betas, are only in the list.</summary>
        /// <remarks>By the number of the repository, which stays the same when its name changes.</remarks>
        private const string NewestAddress = "https://api.github.com/repositories/1509083033/releases/latest";
        private const string ListAddress = "https://api.github.com/repositories/1509083033/releases?per_page=30";
        private const string ChecksumKind = "sha256:";
        private static readonly string[] Names = { AppName, OldName };

        private readonly HttpClient _http;
        private readonly TimeSpan _patience;

        /// <param name="patience">How long a download may stand still. 30 seconds when left out.</param>
        public ReleasePage(HttpClient http, TimeSpan? patience = null)
        {
            _http = http;
            _patience = patience ?? TimeSpan.FromSeconds(30);
        }

        /// <summary>The name of the zip file that the app builder makes.</summary>
        public static string GetFileName(Version version, string system, string app = AppName) => $"{app}-{version}-{system}.zip";

        private static bool IsOnThisPage(string url) => Names.Any(n => url.StartsWith($"https://github.com/JLetter25/{n}/releases/download/", StringComparison.Ordinal));

        /// <summary>Finds the version that this app should become.</summary>
        /// <param name="system">"Mac" or "Windows".</param>
        /// <param name="wantsBetas">Whether versions that are still being tried count, too. Null goes on with what the current one is.</param>
        /// <exception cref="ServiceException">The page did not answer.</exception>
        public async Task<ReleaseNews> FindAsync(Version current, string system, bool? wantsBetas, CancellationToken token)
        {
            try
            {
                // Two answers, because the list is cut off somewhere, and the last stable version may be older than all in it.
                var stable = await GetAsync(NewestAddress, token).ConfigureAwait(false);
                var list = await GetAsync(ListAddress, token).ConfigureAwait(false) as JArray ?? new JArray();
                var betas = list.Where(r => (bool?)r["prerelease"] == true && (bool?)r["draft"] != true).ToList();
                var isBeta = betas.Any(r => ReadVersion(r) == current);
                var getsBetas = wantsBetas ?? isBeta;

                var best = stable == null ? null : Read(stable, system);
                if (getsBetas)
                {
                    foreach (var beta in betas.Select(b => Read(b, system)).Where(b => b != null))
                    {
                        if (best == null || beta.Version > best.Version) best = beta;
                    }
                }
                // Whoever leaves the betas goes back to the stable version. Nobody else ever gets an older one.
                var isBetter = best != null && (best.Version > current || (isBeta && !getsBetas && best.Version != current));
                return new ReleaseNews(isBetter ? best : null, isBeta);
            }
            catch (Exception e) when (e is HttpRequestException || e is JsonException || e is IOException || (e is OperationCanceledException && !token.IsCancellationRequested))
            {
                throw new ServiceException("Looking for a new version failed.", e);
            }
        }

        /// <returns>Null when there is no such page, as before the first stable version.</returns>
        private async Task<JToken> GetAsync(string address, CancellationToken token)
        {
            using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, address, "application/vnd.github+json"))
            using (var response = await ServiceHttp.SendAsync(_http, request, token).ConfigureAwait(false))
            {
                if (response.StatusCode == HttpStatusCode.NotFound) return null;
                if (!response.IsSuccessStatusCode) throw new ServiceException($"Looking for a new version failed: {(int)response.StatusCode}.");
                return JToken.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
        }

        private static Version ReadVersion(JToken release)
        {
            var tag = Regex.Match((string)release["tag_name"] ?? "", @"^v(\d{1,6}\.\d{1,6}\.\d{1,6})$");
            return tag.Success ? Version.Parse(tag.Groups[1].Value) : null;
        }

        /// <returns>Null when the release has no file for this system that can be checked.</returns>
        private static GameUpdate Read(JToken release, string system)
        {
            var version = ReadVersion(release);
            if (version == null || !(release["assets"] is JArray files)) return null;
            // Older versions, which people get who leave the betas, have only the old name.
            foreach (var file in Names.SelectMany(n => files.Where(f => (string)f["name"] == GetFileName(version, system, n))))
            {
                var url = (string)file["browser_download_url"] ?? "";
                var checksum = (string)file["digest"] ?? "";
                var size = (long?)file["size"] ?? 0;
                // Without a checksum nobody could tell whether the download is whole.
                if (!IsOnThisPage(url) || !Regex.IsMatch(checksum, "^" + ChecksumKind + "[0-9a-f]{64}$") || size <= 0) return null;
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

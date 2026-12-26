using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Commander.Services
{
    /// <summary>Shared HTTP settings for every online service.</summary>
    public static class ServiceHttp
    {
        /// <summary>Scryfall requires this to name the application accurately, so keep the version current.</summary>
        public const string UserAgent = "CommanderClient/0.15.0";

        public static HttpClient CreateClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        }

        public static HttpRequestMessage CreateRequest(HttpMethod method, string url, string accept)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.TryAddWithoutValidation("Accept", accept);
            return request;
        }

        /// <summary>
        /// Sends a request and waits for the whole reply. A download that is cut off halfway makes Unity's Mono
        /// throw a WebException, which HttpClient should not let through. It becomes a cancellation or an
        /// HttpRequestException here, so that callers only have to know those.
        /// </summary>
        public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            try
            {
                return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (WebException e)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new HttpRequestException(e.Message, e);
            }
        }
    }

    /// <summary>A deck or card service could not do what was asked. The message is fit to show to the player.</summary>
    public class ServiceException : Exception
    {
        public ServiceException(string message, Exception inner = null) : base(message, inner) { }
    }
}

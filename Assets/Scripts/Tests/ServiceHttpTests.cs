using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Commander.Services;
using NUnit.Framework;

namespace Commander.Tests
{
    public sealed class ServiceHttpTests
    {
        [Test]
        public void ADownloadThatIsCancelledHalfwayCountsAsCancelled()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                Assert.That(Send(cancellation.Cancel, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
            }
        }

        [Test]
        public void AConnectionThatDropsHalfwayCountsAsANetworkError()
        {
            Assert.That(Send(() => { }, CancellationToken.None), Throws.TypeOf<HttpRequestException>());
        }

        private static TestDelegate Send(Action beforeFailing, CancellationToken token) => () =>
        {
            using (var http = new HttpClient(new BrokenDownload(beforeFailing)))
            using (var request = ServiceHttp.CreateRequest(HttpMethod.Get, "https://example.com/", "*/*"))
            {
                Task.Run(() => ServiceHttp.SendAsync(http, request, token)).GetAwaiter().GetResult();
            }
        };

        /// <summary>Fails the way Unity's Mono does when the reply stops in the middle.</summary>
        private sealed class BrokenDownload : HttpMessageHandler
        {
            private readonly Action _beforeFailing;

            public BrokenDownload(Action beforeFailing)
            {
                _beforeFailing = beforeFailing;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                _beforeFailing();
                throw new WebException("The request was aborted.");
            }
        }
    }
}

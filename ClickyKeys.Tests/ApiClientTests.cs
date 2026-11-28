using System.Net;
using System.Net.Http;
using System.Text;
using Xunit;

namespace ClickyKeys.Tests
{
    public class ApiClientTests
    {
        private const string Primary = "https://primary.test";
        private const string Secondary = "https://secondary.test";

        private sealed record Payload(int Value);

        /// <summary>Answers each request according to a per-host behaviour and records the calls.</summary>
        private sealed class FakeHandler : HttpMessageHandler
        {
            public Dictionary<string, Func<CancellationToken, Task<HttpResponseMessage>>> Hosts { get; } = new();
            public List<string> Urls { get; } = new();
            public List<string> Bodies { get; } = new();
            public List<string> UserAgents { get; } = new();

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Urls.Add(request.RequestUri!.AbsoluteUri);
                UserAgents.Add(request.Headers.UserAgent.ToString());
                if (request.Content != null)
                    Bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));

                var host = request.RequestUri.GetLeftPart(UriPartial.Authority);
                return await Hosts[host](cancellationToken);
            }
        }

        private static Func<CancellationToken, Task<HttpResponseMessage>> Respond(
            HttpStatusCode status, string body = "", string mediaType = "application/json") =>
            _ => Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, mediaType)
            });

        private static readonly Func<CancellationToken, Task<HttpResponseMessage>> Ok =
            Respond(HttpStatusCode.OK, "{\"value\":1}");

        private static readonly Func<CancellationToken, Task<HttpResponseMessage>> ConnectionFails =
            _ => throw new HttpRequestException("connection failed");

        private static readonly Func<CancellationToken, Task<HttpResponseMessage>> Hangs =
            async cancellationToken =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("unreachable");
            };

        private static (ApiClient client, FakeHandler handler) Create(
            Func<CancellationToken, Task<HttpResponseMessage>> primary,
            Func<CancellationToken, Task<HttpResponseMessage>> secondary)
        {
            var handler = new FakeHandler();
            handler.Hosts[Primary] = primary;
            handler.Hosts[Secondary] = secondary;
            return (new ApiClient(handler, [Primary, Secondary], TimeSpan.FromMilliseconds(100)), handler);
        }

        [Fact]
        public async Task Get_HealthyPrimary_DoesNotTouchSecondary()
        {
            var (client, handler) = Create(Ok, ConnectionFails);

            var result = await client.GetJsonAsync<Payload>("/api/x.php?a=1");

            Assert.Equal(1, result.Value);
            Assert.Equal([Primary + "/api/x.php?a=1"], handler.Urls);
        }

        public static TheoryData<string> PrimaryFailures => new()
        {
            "connection", "timeout", "status500", "status404", "htmlParkingPage", "emptyBody", "jsonNull",
        };

        private static Func<CancellationToken, Task<HttpResponseMessage>> Failure(string kind) => kind switch
        {
            "connection" => ConnectionFails,
            "timeout" => Hangs,
            "status500" => Respond(HttpStatusCode.InternalServerError),
            "status404" => Respond(HttpStatusCode.NotFound),
            "htmlParkingPage" => Respond(HttpStatusCode.OK, "<html>For sale</html>", "text/html"),
            "emptyBody" => Respond(HttpStatusCode.OK),
            "jsonNull" => Respond(HttpStatusCode.OK, "null"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        [Theory]
        [MemberData(nameof(PrimaryFailures))]
        public async Task Get_PrimaryFails_UsesSecondaryWithSamePath(string failure)
        {
            var (client, handler) = Create(Failure(failure), Ok);

            var result = await client.GetJsonAsync<Payload>("/api/x.php?a=1");

            Assert.Equal(1, result.Value);
            Assert.Equal([Primary + "/api/x.php?a=1", Secondary + "/api/x.php?a=1"], handler.Urls);
        }

        [Fact]
        public async Task BaseUrlPathPrefix_IsKeptOnEveryHost()
        {
            var handler = new FakeHandler();
            handler.Hosts[Primary] = ConnectionFails;
            handler.Hosts[Secondary] = Ok;
            var client = new ApiClient(
                handler, [Primary + "/clickykeys", Secondary], TimeSpan.FromMilliseconds(100));

            await client.GetJsonAsync<Payload>("/api/x.php?a=1");

            Assert.Equal([Primary + "/clickykeys/api/x.php?a=1", Secondary + "/api/x.php?a=1"], handler.Urls);
        }

        [Fact]
        public async Task Get_AllHostsFail_ThrowsWithLastError()
        {
            var (client, handler) = Create(ConnectionFails, Respond(HttpStatusCode.BadGateway));

            var ex = await Assert.ThrowsAsync<HttpRequestException>(
                () => client.GetJsonAsync<Payload>("/api/x.php"));

            Assert.NotNull(ex.InnerException);
            Assert.Equal(2, handler.Urls.Count);
        }

        [Fact]
        public async Task Get_AfterFailover_StartsFromWorkingHost()
        {
            var (client, handler) = Create(ConnectionFails, Ok);

            await client.GetJsonAsync<Payload>("/api/x.php");
            handler.Urls.Clear();
            await client.GetJsonAsync<Payload>("/api/x.php");

            Assert.Equal([Secondary + "/api/x.php"], handler.Urls);
        }

        [Fact]
        public async Task Get_WorkingHostDies_WrapsAroundToFirstHost()
        {
            var (client, handler) = Create(ConnectionFails, Ok);
            await client.GetJsonAsync<Payload>("/api/x.php");

            handler.Hosts[Primary] = Ok;
            handler.Hosts[Secondary] = ConnectionFails;
            handler.Urls.Clear();
            await client.GetJsonAsync<Payload>("/api/x.php");

            Assert.Equal([Secondary + "/api/x.php", Primary + "/api/x.php"], handler.Urls);
        }

        [Fact]
        public async Task Get_AllHostsFail_KeepsPreferredHost()
        {
            var (client, handler) = Create(ConnectionFails, Ok);
            await client.GetJsonAsync<Payload>("/api/x.php");

            handler.Hosts[Secondary] = ConnectionFails;
            await Assert.ThrowsAsync<HttpRequestException>(() => client.GetJsonAsync<Payload>("/api/x.php"));

            handler.Hosts[Secondary] = Ok;
            handler.Urls.Clear();
            await client.GetJsonAsync<Payload>("/api/x.php");

            Assert.Equal([Secondary + "/api/x.php"], handler.Urls);
        }

        [Theory]
        [InlineData(HttpStatusCode.OK, "{\"ok\":true}")]
        [InlineData(HttpStatusCode.OK, "")]
        [InlineData(HttpStatusCode.NoContent, "")]
        public async Task Post_ApiResponse_CountsAsDelivered(HttpStatusCode status, string body)
        {
            var (client, handler) = Create(Respond(status, body), ConnectionFails);

            await client.PostJsonAsync("/api/t.php", "{}");

            Assert.Equal([Primary + "/api/t.php"], handler.Urls);
        }

        [Fact]
        public async Task Post_HtmlParkingPage_ResendsFullBodyToSecondary()
        {
            var (client, handler) = Create(
                Respond(HttpStatusCode.OK, "  <!doctype html><html></html>", "text/html"),
                Respond(HttpStatusCode.NoContent));

            await client.PostJsonAsync("/api/t.php", "{\"a\":1}");

            Assert.Equal([Primary + "/api/t.php", Secondary + "/api/t.php"], handler.Urls);
            Assert.Equal(["{\"a\":1}", "{\"a\":1}"], handler.Bodies);
        }

        [Fact]
        public async Task Post_AllHostsFail_Throws()
        {
            var (client, _) = Create(ConnectionFails, Respond(HttpStatusCode.ServiceUnavailable));

            await Assert.ThrowsAsync<HttpRequestException>(() => client.PostJsonAsync("/api/t.php", "{}"));
        }

        [Fact]
        public async Task UserAgent_CarriesIdentity_AndTriggerOnlyOnRequest()
        {
            var (client, handler) = Create(Ok, ConnectionFails);

            await client.GetJsonAsync<Payload>("/a");
            await client.GetJsonAsync<Payload>("/b", includeTrigger: true);

            var identity = $"ClickyKeysApp/{BuildInfo.Version} Distro/{BuildInfo.Distribution} Type/application";
            Assert.Equal(identity, handler.UserAgents[0]);
            Assert.Equal($"{identity} Trigger/{App.LaunchTrigger}", handler.UserAgents[1]);
        }

        [Fact]
        public void Constructor_NoHosts_Throws()
        {
            Assert.Throws<ArgumentException>(
                () => new ApiClient(new FakeHandler(), [], TimeSpan.FromSeconds(1)));
        }

        [Fact]
        public void BuildInfoBaseUrls_AreDistinctHttpsUrls()
        {
            Assert.True(BuildInfo.ApiBaseUrls.Length >= 2);
            Assert.Equal(BuildInfo.ApiBaseUrls.Length, BuildInfo.ApiBaseUrls.Distinct().Count());
            Assert.All(BuildInfo.ApiBaseUrls, host =>
            {
                Assert.StartsWith("https://", host);
                Assert.False(host.EndsWith('/'), "Paths start with '/', so a host must not end with one.");
            });
        }
    }
}

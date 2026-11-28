using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ClickyKeys
{
    /// <summary>
    /// The single gateway to the ClickyKeys API. Tries the hosts from
    /// <see cref="BuildInfo.ApiBaseUrls"/> in turn, so the app keeps working when
    /// one domain is switched off.
    ///
    /// <para>
    /// Any failed attempt moves on to the next host: no connection, a timeout,
    /// a non-2xx status, or a response that isn't what the API sends. The last
    /// case matters because a retired domain often answers 200 with an HTML
    /// parking page. The host that last worked is tried first for the rest of
    /// the session; it is deliberately not persisted, so each launch starts from
    /// the primary host and returns to it on its own once it recovers.
    /// </para>
    ///
    /// <para>
    /// When every host fails, the call throws, leaving each caller's existing
    /// error handling in charge of what the user sees.
    /// </para>
    /// </summary>
    internal sealed class ApiClient
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        /// <summary>The client every API call in the app goes through.</summary>
        public static ApiClient Default { get; } = new(
            new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(4) },
            BuildInfo.ApiBaseUrls,
            attemptTimeout: TimeSpan.FromSeconds(8));

        private readonly HttpClient _http;
        private readonly IReadOnlyList<string> _hosts;
        private readonly TimeSpan _attemptTimeout;
        private volatile int _preferredHost;

        internal ApiClient(HttpMessageHandler handler, IReadOnlyList<string> hosts, TimeSpan attemptTimeout)
        {
            if (hosts.Count == 0)
                throw new ArgumentException("At least one API host is required.", nameof(hosts));

            _hosts = hosts;
            _attemptTimeout = attemptTimeout;

            // Each attempt enforces its own timeout, so one dead host can't use
            // up the time budget of the next.
            _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        }

        /// <summary>
        /// GETs <paramref name="pathAndQuery"/> and deserializes the JSON
        /// response. A body that isn't valid JSON counts as a failed attempt.
        /// </summary>
        /// <param name="pathAndQuery">Path from the host root, e.g. <c>/api/releases.php</c>.</param>
        /// <param name="includeTrigger">Adds the launch-trigger User-Agent token.</param>
        public Task<T> GetJsonAsync<T>(string pathAndQuery, bool includeTrigger = false) where T : class
        {
            return SendWithFailoverAsync(
                host => CreateRequest(HttpMethod.Get, host + pathAndQuery, includeTrigger),
                async (response, cancellationToken) =>
                {
                    var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    return JsonSerializer.Deserialize<T>(json, JsonOptions)
                        ?? throw new InvalidDataException("The API returned a JSON null.");
                });
        }

        /// <summary>
        /// POSTs a JSON body. The response body isn't used, but an HTML one
        /// counts as a failed attempt, since it means the request reached a
        /// parking page rather than the API.
        /// </summary>
        /// <param name="path">Path from the host root, e.g. <c>/api/telemetry.php</c>.</param>
        /// <param name="json">The serialized request body.</param>
        public Task PostJsonAsync(string path, string json)
        {
            return SendWithFailoverAsync(
                host =>
                {
                    var request = CreateRequest(HttpMethod.Post, host + path, includeTrigger: false);
                    request.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    return request;
                },
                async (response, cancellationToken) =>
                {
                    var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    if (body.TrimStart().StartsWith('<'))
                        throw new InvalidDataException("The host returned HTML instead of an API response.");
                    return true;
                });
        }

        private async Task<T> SendWithFailoverAsync<T>(
            Func<string, HttpRequestMessage> createRequest,
            Func<HttpResponseMessage, CancellationToken, Task<T>> readResponse)
        {
            int firstHost = _preferredHost;
            Exception? lastError = null;

            for (int attempt = 0; attempt < _hosts.Count; attempt++)
            {
                int hostIndex = (firstHost + attempt) % _hosts.Count;
                string host = _hosts[hostIndex];

                try
                {
                    using var timeout = new CancellationTokenSource(_attemptTimeout);
                    using var request = createRequest(host);
                    using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                    response.EnsureSuccessStatusCode();

                    var result = await readResponse(response, timeout.Token).ConfigureAwait(false);
                    _preferredHost = hostIndex;
                    return result;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    Debug.WriteLine($"ApiClient: {host} failed: {ex.GetType().Name}: {ex.Message}");
                }
            }

            throw new HttpRequestException("All API hosts failed.", lastError);
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string url, bool includeTrigger)
        {
            var request = new HttpRequestMessage(method, url);

            // Distribution and version drive server-side targeting, so they
            // come from BuildInfo, not from config.json, which the user can edit.
            var userAgent = request.Headers.UserAgent;
            userAgent.Add(new ProductInfoHeaderValue("ClickyKeysApp", BuildInfo.Version));
            userAgent.Add(new ProductInfoHeaderValue("Distro", BuildInfo.Distribution.ToString()));
            userAgent.Add(new ProductInfoHeaderValue("Type", "application"));
            if (includeTrigger)
                userAgent.Add(new ProductInfoHeaderValue("Trigger", App.LaunchTrigger));

            return request;
        }
    }
}

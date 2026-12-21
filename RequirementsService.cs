using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>
    /// Fetches Workshop pages - a mod's or a collection's - the way a
    /// browser would, and reads what this app takes from them.
    ///
    /// Steam does not expose requirements or the gallery through the
    /// key-free Web API: the ISteamRemoteStorage endpoint returns no children
    /// for regular items, and IPublishedFileService/GetDetails?includechildren=true
    /// answers 401 without an API key. The page is therefore the only
    /// key-free source - one request per mod, which Steam limits.
    ///
    /// Measured on 2026-12-21: 20 pages in quick succession went through,
    /// the 21st and everything after it was refused with status 429, and the
    /// refusal ended within a minute. So every page request goes through one
    /// pacer, spaced out, and a refusal is waited out rather than ending the
    /// work.
    /// </summary>
    public static class RequirementsService
    {
        /// <summary>Time between two page requests, whoever makes them.</summary>
        public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(2);

        /// <summary>
        /// The first wait when Steam refuses; each further refusal in a row
        /// doubles it. Asking again every minute was seen to keep the refusal
        /// going, so the waits grow: 1, 2, 4, 8 and 16 minutes. In the live
        /// run of 2026-12-21 Steam answered again only after the 8-minute
        /// wait, 15 minutes in - the fifth wait is the margin.
        /// </summary>
        public static readonly TimeSpan FirstRefusalWait = TimeSpan.FromSeconds(60);

        /// <summary>Waits in a row before a refusal is passed on as final.</summary>
        public const int MaxRefusalWaits = 5;

        /// <summary>
        /// Raised when Steam refused and the pacer waits before trying again,
        /// with the length of the wait. For the status line: the work has not
        /// stopped, it is waiting.
        /// </summary>
        public static event Action<TimeSpan> WaitingForSteam;

        /// <summary>
        /// Fetches a page through the built-in browser's session, when the
        /// app has one (see BrowserPageFetcher); null reads pages with the
        /// app's own client. Steam answered the signed-in browser while it
        /// refused the app.
        /// </summary>
        public static Func<string, CancellationToken, Task<(HttpStatusCode Status, string Html)>> BrowserFetch { get; set; }

        /// <summary>
        /// Raised once when the browser could not fetch a page and the app's
        /// own client took over, with the reason. For the log.
        /// </summary>
        public static event Action<string> BrowserFetchFailed;

        private static readonly HttpClient http = CreateClient();
        private static readonly SemaphoreSlim gate = new(1, 1);
        private static DateTime lastRequestUtc = DateTime.MinValue;

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

            // Steam serves a stripped placeholder page to clients that do not
            // look like a browser, so a realistic User-Agent is required.
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");

            return client;
        }

        /// <summary>
        /// Fetches a mod's Workshop page and reads requirements, gallery and
        /// authors from it. Throws UnrecognisedPageException when the page is
        /// not one this version can read, and HttpRequestException on network
        /// and HTTP failures - with status 429 only once Steam has kept
        /// refusing through every wait.
        /// </summary>
        public static async Task<WorkshopPage> FetchWorkshopPageAsync(string modId, CancellationToken cancellationToken)
        {
            return WorkshopPageParser.Parse(await FetchPageAsync(modId, cancellationToken));
        }

        /// <summary>
        /// The HTML of a Workshop page, paced and with refusals waited out.
        /// Throws on network and HTTP failures; an HttpRequestException
        /// carries the status code, so a lasting 429 can be told apart.
        /// </summary>
        public static async Task<string> FetchPageAsync(string id, CancellationToken cancellationToken)
        {
            var url = $"https://steamcommunity.com/sharedfiles/filedetails/?id={id}";

            // One request at a time across the app: the requirement check, the
            // gallery and the collection archive share Steam's limit. A wait
            // for a refusal holds the others back as well, which is the point.
            await gate.WaitAsync(cancellationToken);
            try
            {
                for (int refusals = 0; ; refusals++)
                {
                    var due = lastRequestUtc + MinimumInterval - DateTime.UtcNow;
                    if (due > TimeSpan.Zero) await Task.Delay(due, cancellationToken);
                    lastRequestUtc = DateTime.UtcNow;

                    var (status, html) = await GetAsync(url, cancellationToken);
                    var refused = status == HttpStatusCode.TooManyRequests;

                    if (!refused)
                    {
                        if ((int)status < 200 || (int)status > 299)
                        {
                            throw new HttpRequestException(
                                $"Steam answered {(int)status} for the Workshop page", null, status);
                        }

                        // The same refusal, should Steam ever send it as a page
                        refused = WorkshopPageParser.IsRateLimitPage(html);
                    }

                    if (!refused) return html;

                    if (refusals >= MaxRefusalWaits)
                    {
                        throw new HttpRequestException(
                            "Steam is refusing requests (too many requests)", null, HttpStatusCode.TooManyRequests);
                    }

                    var wait = TimeSpan.FromTicks(FirstRefusalWait.Ticks << refusals);
                    WaitingForSteam?.Invoke(wait);
                    await Task.Delay(wait, cancellationToken);
                }
            }
            finally
            {
                gate.Release();
            }
        }

        /// <summary>
        /// One request for a page: through the browser session if there is
        /// one, else - or when the browser fails - with the app's own client.
        /// </summary>
        private static async Task<(HttpStatusCode Status, string Html)> GetAsync(string url, CancellationToken cancellationToken)
        {
            var viaBrowser = BrowserFetch;
            if (viaBrowser != null)
            {
                try
                {
                    return await viaBrowser(url, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Stop using a browser that failed; one report is enough
                    BrowserFetch = null;
                    BrowserFetchFailed?.Invoke(ex.Message);
                }
            }

            using var response = await http.GetAsync(url, cancellationToken);
            var html = response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(cancellationToken) : "";
            return (response.StatusCode, html);
        }

        /// <summary>Reads the requirements from an item page. Exposed for testing.</summary>
        public static ModRequirements Parse(string html) => WorkshopPageParser.ParseRequirements(html);

        /// <summary>Reads requirements, gallery and authors from a page. Exposed for testing.</summary>
        public static WorkshopPage ParsePage(string html) => WorkshopPageParser.Parse(html);

        /// <summary>The people under "Created by", in page order.</summary>
        public static System.Collections.Generic.List<ModAuthor> ParseAuthors(string html) =>
            WorkshopPageParser.ParseAuthors(html);
    }
}

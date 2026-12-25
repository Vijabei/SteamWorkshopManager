using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>What a "myworkshopfiles" address of a Steam profile lists.</summary>
    public enum WorkshopListKind
    {
        /// <summary>Items the profile's owner published.</summary>
        Published,

        /// <summary>Items by others the owner marked as favourites.</summary>
        Favourites,

        /// <summary>Subscriptions - Steam shows them only to the owner, signed in.</summary>
        Subscriptions,

        /// <summary>Collections, guides and other things that are not mods.</summary>
        NotMods
    }

    /// <summary>The mods found on all pages of a list.</summary>
    public class WorkshopList
    {
        /// <summary>Name of the profile's owner, empty if the page did not tell.</summary>
        public string OwnerName { get; set; } = "";

        /// <summary>How many entries Steam says the list has, 0 if unknown.</summary>
        public int Total { get; set; }

        public List<string> Ids { get; } = new();
    }

    /// <summary>
    /// Reads the Workshop item lists of a Steam profile
    /// (steamcommunity.com/id/NAME/myworkshopfiles), all pages of them (#13).
    /// "appid" in the address limits a list to one game.
    ///
    /// A pasted address is read from here, signed out. In the browser tab,
    /// <see cref="CollectScript"/> does the same inside the page, with the
    /// user's own session - the only way to read subscriptions.
    /// </summary>
    public static class WorkshopListPages
    {
        /// <summary>The most Steam shows per page.</summary>
        private const int PerPage = 30;
        private const int PageDelayMs = 500;

        /// <summary>
        /// From this many mods the app asks before reading a whole list: the
        /// favourites of the author in #13 are 3,741 mods, and checking what
        /// 500 mods require takes hours at Steam's page limit.
        /// </summary>
        public const int LargeList = 500;

        private static readonly Regex AddressPattern = new(
            @"^(?:https?://)?(?:www\.)?steamcommunity\.com/(?<owner>id/[^/?#\s]+|profiles/\d+)/myworkshopfiles/?(?:\?(?<query>[^#\s]*))?(?:#\S*)?$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // <a href="https://steamcommunity.com/sharedfiles/filedetails/?id=1" class="ugc" data-appid="4000" data-publishedfileid="1">
        private static readonly Regex ItemPattern = new(
            @"<a\b[^>]*\bdata-publishedfileid=""(?<id>\d+)""", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // <span id="HeaderUserInfoName"> <a href="...">Name</a>
        private static readonly Regex OwnerPattern = new(
            @"id=""HeaderUserInfoName""[^>]*>\s*<a\b[^>]*>(?<name>[^<]*)</a>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // <div class="workshopBrowsePagingInfo">Showing 1-30 of 283 entries</div>
        private static readonly Regex PagingPattern = new(
            @"class=""workshopBrowsePagingInfo""[^>]*>(?<text>[^<]*)<", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HttpClient http = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SteamWorkshopManager/1.0");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
            return client;
        }

        /// <summary>True if the text is the address of a profile's Workshop items.</summary>
        public static bool IsListAddress(string input) =>
            !string.IsNullOrWhiteSpace(input) && AddressPattern.IsMatch(input.Trim());

        public static WorkshopListKind KindOf(string address)
        {
            var query = QueryOf(address);

            // Steam ignores sections it does not know and shows the items
            var section = Value(query, "section");
            if (section is "collections" or "guides") return WorkshopListKind.NotMods;

            return Value(query, "browsefilter") switch
            {
                "mysubscriptions" => WorkshopListKind.Subscriptions,
                "myfavorites" => WorkshopListKind.Favourites,
                _ => WorkshopListKind.Published
            };
        }

        /// <summary>
        /// The address of one page of the list. Filters such as the game stay;
        /// the page, its size and the language are ours to choose.
        /// </summary>
        internal static string PageAddress(string address, int page)
        {
            var match = AddressPattern.Match(address.Trim());
            var query = QueryOf(address)
                .Where(p => p.Key is not ("p" or "numperpage" or "l"))
                .Append(new KeyValuePair<string, string>("numperpage", PerPage.ToString()))
                .Append(new KeyValuePair<string, string>("p", page.ToString()));

            return $"https://steamcommunity.com/{match.Groups["owner"].Value}/myworkshopfiles/?" +
                   string.Join("&", query.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
        }

        /// <summary>
        /// Reads every page of a public list. Throws when a page cannot be
        /// read, so half a list never passes for a whole one. With
        /// <paramref name="confirmLarge"/>, a list of <see cref="LargeList"/>
        /// mods or more is read on only if it returns true for the count
        /// Steam gives on the first page; otherwise the read is cancelled.
        /// </summary>
        public static async Task<WorkshopList> ReadAllAsync(
            string address, CancellationToken cancellationToken, IProgress<string> status = null,
            Func<int, bool> confirmLarge = null)
        {
            var list = new WorkshopList();
            var seen = new HashSet<string>();
            int pages = 1;

            for (int page = 1; page <= pages; page++)
            {
                if (page > 1) await Task.Delay(PageDelayMs, cancellationToken);
                status?.Report(page == 1
                    ? "Reading the author's Workshop pages..."
                    : $"Reading the author's Workshop pages, {page} of {pages}...");

                var html = await FetchAsync(PageAddress(address, page), cancellationToken);
                var owner = ParseOwner(html);
                if (owner.Length == 0)
                {
                    throw new InvalidOperationException(
                        "Steam shows no Workshop items at this address. The profile may not exist or be private.");
                }

                if (page == 1)
                {
                    list.OwnerName = owner;
                    list.Total = ParseTotal(html);
                    pages = Math.Max(1, (list.Total + PerPage - 1) / PerPage);

                    if (list.Total >= LargeList && confirmLarge != null && !confirmLarge(list.Total))
                    {
                        throw new OperationCanceledException("The user chose not to read the whole list.");
                    }
                }

                list.Ids.AddRange(ParseItemIds(html).Where(seen.Add));
            }

            return list;
        }

        internal static List<string> ParseItemIds(string html) =>
            ItemPattern.Matches(html ?? "").Select(m => m.Groups["id"].Value).Distinct().ToList();

        internal static string ParseOwner(string html) =>
            WebUtility.HtmlDecode(OwnerPattern.Match(html ?? "").Groups["name"].Value).Trim();

        /// <summary>
        /// The largest number in "Showing 1-30 of 1,283 entries", whatever the
        /// thousands separator ("1.283", "1 283"). The rules for reading these
        /// lists are shared with the softknight.de browser script:
        /// steamcmd-generator, docs/steam-list-pages.md.
        /// </summary>
        internal static int ParseTotal(string html)
        {
            var text = Regex.Replace(PagingPattern.Match(html ?? "").Groups["text"].Value, @"[.,\s\u00a0]", "");
            return Regex.Matches(text, @"[0-9]+")
                .Select(m => int.TryParse(m.Value, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        }

        private static async Task<string> FetchAsync(string url, CancellationToken cancellationToken)
        {
            using var response = await HttpCalls.Run(() => http.GetAsync(url, cancellationToken), cancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new InvalidOperationException("Steam is limiting requests right now. Please try again in a few minutes.");
            }
            response.EnsureSuccessStatusCode();

            // A list Steam does not show to everyone ends at its sign-in page
            if (response.RequestMessage?.RequestUri?.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase) == true)
            {
                throw new InvalidOperationException(
                    "Steam shows this list only when signed in. Open it on the Workshop Browser tab, sign in " +
                    "there, and use \"Collect items from all pages\".");
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        private static List<KeyValuePair<string, string>> QueryOf(string address)
        {
            var query = AddressPattern.Match((address ?? "").Trim()).Groups["query"].Value;
            return query.Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2))
                .Select(part => new KeyValuePair<string, string>(
                    WebUtility.UrlDecode(part[0]).ToLowerInvariant(),
                    part.Length > 1 ? WebUtility.UrlDecode(part[1]) : ""))
                .ToList();
        }

        private static string Value(List<KeyValuePair<string, string>> query, string key) =>
            query.LastOrDefault(p => p.Key == key).Value?.ToLowerInvariant() ?? "";

        /// <summary>
        /// Collects the ids from all pages of the list on screen and posts
        /// them to the app. This is the local equivalent of the softknight.de
        /// Tampermonkey script: pages are fetched in the page context (using
        /// the user's own session) with a polite delay between requests.
        ///
        /// Subscription lists carry a ".workshopItemSubscription" per item;
        /// lists of published items and favourites only have the item links.
        /// </summary>
        public const string CollectScript = @"
(async () => {
    window.__wmCollectCancel = false;
    try {
        const parseIds = (doc) => {
            const subscribed = Array.from(doc.querySelectorAll('.workshopItemSubscription'))
                .map(el => (el.id.match(/Subscription(\d+)/) || [])[1])
                .filter(Boolean);
            return subscribed.length ? subscribed
                : Array.from(doc.querySelectorAll('.workshopItem a[data-publishedfileid]'))
                    .map(el => el.dataset.publishedfileid);
        };

        let total = 0;
        let totalPages = 1;
        const pagingInfo = document.querySelector('.workshopBrowsePagingInfo');
        if (pagingInfo) {
            const nums = (pagingInfo.textContent.replace(/[.,\s\u00a0]/g, '').match(/\d+/g) || []).map(Number);
            if (nums.length) {
                total = Math.max(...nums);
                totalPages = Math.ceil(total / 30);
            }
        }

        // Steam lets the reader pick how many items a page shows and keeps
        // the choice in the address; without one, subscriptions come in 30s
        // and published items in 9s. The page count above assumes 30, so
        // every page is fetched with 30 - the one on screen included, unless
        // its address says it already shows 30.
        const perPage = 30;
        const ids = new Set(parseIds(document));
        const url = new URL(location.href);
        const shown = new URL(location.href).searchParams;
        url.searchParams.set('numperpage', String(perPage));

        for (let p = 1; p <= totalPages; p++) {
            if (window.__wmCollectCancel) {
                window.chrome.webview.postMessage(JSON.stringify({ ok: false, cancelled: true }));
                return;
            }
            const current = shown.get('p') || '1';
            if (String(p) === current && shown.get('numperpage') === String(perPage)) continue;
            url.searchParams.set('p', String(p));
            const resp = await fetch(url.toString(), { credentials: 'same-origin' });
            if (!resp.ok) throw new Error('Steam answered page ' + p + ' with status ' + resp.status);
            const doc = new DOMParser().parseFromString(await resp.text(), 'text/html');
            parseIds(doc).forEach(id => ids.add(id));
            await new Promise(r => setTimeout(r, 500));
        }

        const appId = new URLSearchParams(location.search).get('appid') || '';
        const owner = document.querySelector('#HeaderUserInfoName a');
        window.chrome.webview.postMessage(JSON.stringify({
            ok: true, appId, total, owner: owner ? owner.textContent.trim() : '', ids: [...ids]
        }));
    } catch (err) {
        window.chrome.webview.postMessage(JSON.stringify({ ok: false, error: String(err) }));
    }
})();";

        /// <summary>Stops <see cref="CollectScript"/> before its next page.</summary>
        public const string CancelCollectScript = "window.__wmCollectCancel = true;";

        /// <summary>
        /// The number of entries the list on screen says it has, 0 if it does
        /// not say - read before collecting, to ask about a large list.
        /// </summary>
        public const string TotalScript = @"
(() => {
    const info = document.querySelector('.workshopBrowsePagingInfo');
    const nums = ((info ? info.textContent : '').replace(/[.,\s\u00a0]/g, '').match(/\d+/g) || []).map(Number);
    return nums.length ? Math.max(...nums) : 0;
})();";
    }
}

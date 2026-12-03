using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>A required workshop item or DLC.</summary>
    public class ModRequirement
    {
        /// <summary>Workshop id for mods, Steam app id for DLC.</summary>
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";

        public override string ToString() =>
            string.IsNullOrEmpty(Name) ? Id : $"{Name} ({Id})";
    }

    public class ModRequirements
    {
        public List<ModRequirement> RequiredMods { get; } = new();
        public List<ModRequirement> RequiredDlc { get; } = new();
    }

    /// <summary>One of the people a Workshop page names under "Created by".</summary>
    public class ModAuthor
    {
        public string Name { get; set; } = "";
        public string ProfileUrl { get; set; } = "";
    }

    /// <summary>
    /// What a mod's Workshop page tells beyond the Web API: the declared
    /// requirements, the gallery and the authors. All three come from the
    /// same page, so one request serves the requirement check, the gallery
    /// and the info file alike.
    /// </summary>
    public class WorkshopPage
    {
        public ModRequirements Requirements { get; set; } = new();

        /// <summary>Original-size URLs of the gallery images, in page order.</summary>
        public List<string> GalleryUrls { get; set; } = new();

        public List<ModAuthor> Authors { get; set; } = new();
    }

    /// <summary>
    /// Reads the "Required Items" and "Required DLC" blocks from a workshop
    /// item page.
    ///
    /// Steam does not expose this through the key-free Web API: the
    /// ISteamRemoteStorage endpoint returns no children for regular items,
    /// and IPublishedFileService/GetDetails?includechildren=true answers 401
    /// without an API key. The item page is therefore the only key-free
    /// source, which means one HTTP request per mod - call this lazily, not
    /// for a whole collection at once.
    /// </summary>
    public class RequirementsService
    {
        // Each required item is an anchor carrying the workshop id wrapped
        // around a div holding the title.
        private static readonly Regex RequiredItemPattern = new(
            @"<a\s+href=""[^""]*[?&]id=(?<id>\d+)""[^>]*>\s*<div\s+class=""requiredItem"">\s*(?<name>[^<]*?)\s*</div>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // The DLC name sits in its own span, itself wrapping a store link.
        private static readonly Regex RequiredDlcPattern = new(
            @"<span\s+class=""requiredDLCName"">\s*<a\s+href=""[^""]*store\.steampowered\.com/app/(?<id>\d+)[^""]*""[^>]*>\s*(?<name>[^<]*?)\s*</a>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Each author is a block with a link to the profile and the name as
        // the first text of its content.
        private static readonly Regex AuthorPattern = new(
            @"class=""friendBlockLinkOverlay""\s+href=""(?<url>https://steamcommunity\.com/[^""]+)""[\s\S]*?class=""friendBlockContent"">\s*(?<name>[^<]*?)\s*<br",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly HttpClient http = CreateClient();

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
        /// Fetches the requirements declared by a single workshop item.
        /// Returns an empty result when the item declares none; throws only
        /// on network/HTTP failures.
        /// </summary>
        public async Task<ModRequirements> FetchAsync(string modId, CancellationToken cancellationToken)
        {
            return Parse(await FetchPageAsync(modId, cancellationToken));
        }

        /// <summary>
        /// Fetches a mod's Workshop page and reads everything this app takes
        /// from it. Throws only on network/HTTP failures.
        /// </summary>
        public static async Task<WorkshopPage> FetchWorkshopPageAsync(string modId, CancellationToken cancellationToken)
        {
            return ParsePage(await FetchPageAsync(modId, cancellationToken));
        }

        /// <summary>Reads requirements, gallery and authors from a page. Exposed for testing.</summary>
        public static WorkshopPage ParsePage(string html) => new()
        {
            Requirements = Parse(html),
            GalleryUrls = GalleryService.Parse(html),
            Authors = ParseAuthors(html)
        };

        /// <summary>The people under "Created by", in page order.</summary>
        public static List<ModAuthor> ParseAuthors(string html)
        {
            var authors = new List<ModAuthor>();
            if (string.IsNullOrEmpty(html)) return authors;

            var start = html.IndexOf("creatorsBlock", StringComparison.Ordinal);
            if (start < 0) return authors;

            // The block ends with the next page panel; the cap guards against
            // a layout without that marker.
            var end = html.IndexOf("<!--", start, StringComparison.Ordinal);
            if (end < 0 || end - start > 30000) end = Math.Min(html.Length, start + 30000);

            foreach (Match match in AuthorPattern.Matches(html.Substring(start, end - start)))
            {
                var name = WebUtilityDecode(match.Groups["name"].Value);
                var url = match.Groups["url"].Value;
                if (authors.Exists(a => a.ProfileUrl == url)) continue;
                authors.Add(new ModAuthor { Name = name, ProfileUrl = url });
            }

            return authors;
        }

        /// <summary>
        /// The HTML of a mod's Workshop page, fetched the way a browser would.
        /// Also used for the gallery, which is likewise only on the page.
        /// Throws on network and HTTP failures; an HttpRequestException carries
        /// the status code, so a 429 from Steam can be told apart.
        /// </summary>
        public static async Task<string> FetchPageAsync(string modId, CancellationToken cancellationToken)
        {
            var url = $"https://steamcommunity.com/sharedfiles/filedetails/?id={modId}";

            using var response = await http.GetAsync(url, cancellationToken);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }

        /// <summary>Parses an item page. Exposed for testing.</summary>
        public static ModRequirements Parse(string html)
        {
            var result = new ModRequirements();
            if (string.IsNullOrEmpty(html)) return result;

            // Only look inside the required items container - the page links
            // plenty of other workshop items (author's other files, etc.).
            var containerIndex = html.IndexOf("id=\"RequiredItems\"", StringComparison.OrdinalIgnoreCase);
            if (containerIndex >= 0)
            {
                // Cut at the comment that starts the next page panel, so the
                // author's other workshop links can never leak in. The cap
                // guards against a page layout without that marker.
                var sectionEnd = html.IndexOf("<!--", containerIndex, StringComparison.Ordinal);
                if (sectionEnd < 0 || sectionEnd - containerIndex > 20000)
                {
                    sectionEnd = Math.Min(html.Length, containerIndex + 20000);
                }

                var section = html.Substring(containerIndex, sectionEnd - containerIndex);

                foreach (Match match in RequiredItemPattern.Matches(section))
                {
                    Add(result.RequiredMods, match.Groups["id"].Value, match.Groups["name"].Value);
                }
            }

            foreach (Match match in RequiredDlcPattern.Matches(html))
            {
                Add(result.RequiredDlc, match.Groups["id"].Value, match.Groups["name"].Value);
            }

            return result;
        }

        private static void Add(List<ModRequirement> list, string id, string name)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (list.Exists(r => r.Id == id)) return;

            list.Add(new ModRequirement
            {
                Id = id,
                Name = WebUtilityDecode(name)
            });
        }

        private static string WebUtilityDecode(string value) =>
            string.IsNullOrEmpty(value) ? "" : System.Net.WebUtility.HtmlDecode(value).Trim();
    }
}

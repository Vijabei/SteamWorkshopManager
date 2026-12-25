using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using WorkshopManager;

namespace WorkshopManager.Canary
{
    /// <summary>
    /// Reads two Workshop pages whose contents have not changed in years and
    /// checks that the app's parser still finds what it should. A failure
    /// means Steam changed its pages before users notice that requirements
    /// and galleries are no longer found.
    ///
    /// Exit 0: pages read as expected, or Steam refused the requests (no
    /// verdict - reported as a warning). Exit 1: a page is not in the known
    /// layout, or the expected contents are missing.
    /// </summary>
    internal static class Program
    {
        // Vanilla Expanded Framework (RimWorld): requires Harmony, several authors
        private const string RequirementPage = "2023507013";
        private const string Harmony = "2009463077";

        // Solar's GDCW P226 (Garry's Mod): four gallery images since 2017
        private const string GalleryPage = "884461846";

        // The author from issue #13, filtered to Garry's Mod: several pages
        private const string AuthorList = "https://steamcommunity.com/id/Mikethemic/myworkshopfiles/?appid=4000";

        private static readonly HttpClient http = CreateClient();

        private static async Task<int> Main()
        {
            var failures = 0;

            var vef = await ReadAsync(RequirementPage);
            if (vef == null) return Inconclusive();
            failures += Check(WorkshopPageParser.IsRecognised(vef), $"{RequirementPage}: page in the known layout");
            failures += Check(WorkshopPageParser.ParseRequirements(vef).RequiredMods.Any(r => r.Id == Harmony),
                $"{RequirementPage}: required item Harmony ({Harmony}) found");
            failures += Check(WorkshopPageParser.ParseAuthors(vef).Count >= 2, $"{RequirementPage}: authors found");

            await Task.Delay(TimeSpan.FromSeconds(3));

            var p226 = await ReadAsync(GalleryPage);
            if (p226 == null) return Inconclusive();
            failures += Check(WorkshopPageParser.IsRecognised(p226), $"{GalleryPage}: page in the known layout");
            failures += Check(WorkshopPageParser.ParseGallery(p226).Count >= 1, $"{GalleryPage}: gallery images found");
            failures += Check(WorkshopPageParser.ParseAuthors(p226).Any(a => a.ProfileUrl.StartsWith("https://steamcommunity.com/")),
                $"{GalleryPage}: author with profile link found");

            await Task.Delay(TimeSpan.FromSeconds(3));

            // A pasted profile list: every page, every item Steam counts
            WorkshopList list;
            try
            {
                list = await WorkshopListPages.ReadAllAsync(AuthorList, CancellationToken.None);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("limiting"))
            {
                return Inconclusive();
            }
            failures += Check(list.Total > 30, $"author list: Steam counts {list.Total} items, more than one page");
            failures += Check(list.Ids.Distinct().Count() == list.Total, $"author list: {list.Ids.Distinct().Count()} of {list.Total} items read");
            failures += Check(list.OwnerName.Length > 0, $"author list: author name \"{list.OwnerName}\"");

            if (failures > 0)
            {
                Console.WriteLine("::error::The Workshop pages are no longer read as expected - Steam has probably " +
                                  "changed their layout. Update WorkshopPageParser.cs, or for the author list " +
                                  "WorkshopListPages.cs (and the softknight.de browser script alike).");
                return 1;
            }

            Console.WriteLine("Workshop pages read as expected.");
            return 0;
        }

        /// <summary>The page, or null when Steam keeps refusing requests.</summary>
        private static async Task<string> ReadAsync(string id)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                using var response = await http.GetAsync($"https://steamcommunity.com/sharedfiles/filedetails/?id={id}");
                if (response.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    response.EnsureSuccessStatusCode();
                    var html = await response.Content.ReadAsStringAsync();
                    if (!WorkshopPageParser.IsRateLimitPage(html)) return html;
                }

                Console.WriteLine($"Steam refused the request for {id} (too many requests), attempt {attempt} of 3");
                if (attempt < 3) await Task.Delay(TimeSpan.FromSeconds(60));
            }
            return null;
        }

        private static int Inconclusive()
        {
            // The runner shares its address with others; a refusal says
            // nothing about the pages themselves.
            Console.WriteLine("::warning::Steam refused the requests; no verdict on the page layout today.");
            return 0;
        }

        private static int Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
            return ok ? 0 : 1;
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

            // As the app does: Steam serves a stripped page to non-browsers
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 " +
                "(KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
            return client;
        }
    }
}

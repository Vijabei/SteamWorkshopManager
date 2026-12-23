using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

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
    /// Thrown for a page that is not a Workshop item page as this app knows
    /// it: Steam changed the layout, or served an error page in its place.
    /// Reading nothing from such a page must never pass for "no
    /// requirements" or "no gallery".
    /// </summary>
    public class UnrecognisedPageException : Exception
    {
        public UnrecognisedPageException(string message) : base(message) { }
    }

    /// <summary>
    /// Steam showed its content warning ("This item contains content you have
    /// asked not to see") in place of the page. Not a changed layout: it must
    /// not count towards the stop for unreadable pages.
    /// </summary>
    public class ContentWarningException : Exception
    {
        public ContentWarningException(string message) : base(message) { }
    }

    /// <summary>
    /// Reads a Workshop item page. Kept free of anything but the page text,
    /// so the daily check against live Steam (tests/WorkshopCanary) runs
    /// exactly this code.
    /// </summary>
    public static class WorkshopPageParser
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

        // The page builds its image viewer from a script array:
        //   var rgFullScreenshotURLs = [
        //       { 'previewid' : '6849942', 'url': 'https://images.steamusercontent.com/ugc/221.../F54.../?imw=5000&...' },
        //   ];
        // Only screenshots are listed there - not the main preview, and not
        // videos, which are YouTube links.
        private static readonly Regex FullScreenshotPattern = new(
            @"\{\s*'previewid'\s*:\s*'(?<id>\d+)'\s*,\s*'url'\s*:\s*'(?<url>https://[^']+)'\s*\}",
            RegexOptions.Compiled);

        /// <summary>
        /// What every item page carries in the layout this app reads, with
        /// or without requirements and gallery: the title, the (possibly
        /// empty) list of screenshots, and the "Created by" block. Checked
        /// on 2026-12-21 against 30 item pages of two games.
        /// </summary>
        private static readonly string[] LayoutMarkers =
        {
            "class=\"workshopItemTitle\"",
            "rgFullScreenshotURLs",
            "creatorsBlock"
        };

        /// <summary>
        /// True if the page is a Workshop item page in the layout this app
        /// reads. False for Steam's error pages - "too many requests", an
        /// item that is gone or hidden - and for a layout Steam has changed.
        /// </summary>
        public static bool IsRecognised(string html)
        {
            if (string.IsNullOrEmpty(html)) return false;
            foreach (var marker in LayoutMarkers)
            {
                if (html.IndexOf(marker, StringComparison.Ordinal) < 0) return false;
            }
            return true;
        }

        /// <summary>
        /// True if the page is Steam's "too many requests" error. Steam sends
        /// it with status 429, but an error page served as 200 is caught here
        /// as well.
        /// </summary>
        /// <summary>
        /// True for Steam's content warning in place of an item page - shown
        /// to anyone not signed in for items marked as mature content.
        /// </summary>
        public static bool IsContentWarningPage(string html) =>
            !string.IsNullOrEmpty(html) &&
            html.IndexOf("contentcheck_header", StringComparison.Ordinal) >= 0;

        public static bool IsRateLimitPage(string html) =>
            !string.IsNullOrEmpty(html) &&
            html.IndexOf("made too many requests recently", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Reads requirements, gallery and authors from an item page. Throws
        /// UnrecognisedPageException for a page this app cannot read, so a
        /// changed layout never turns into "none".
        /// </summary>
        public static WorkshopPage Parse(string html)
        {
            if (!IsRecognised(html))
            {
                if (IsContentWarningPage(html))
                {
                    throw new ContentWarningException(
                        "Steam shows a content warning (mature content) in place of the Workshop page");
                }
                throw new UnrecognisedPageException(
                    "The Workshop page is not in the layout this version reads - Steam may have changed it");
            }

            return new WorkshopPage
            {
                Requirements = ParseRequirements(html),
                GalleryUrls = ParseGallery(html),
                Authors = ParseAuthors(html)
            };
        }

        /// <summary>The "Required Items" and "Required DLC" blocks of a page.</summary>
        public static ModRequirements ParseRequirements(string html)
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

        /// <summary>
        /// The original-size URLs of the gallery images, in page order. The
        /// query string asks Steam's image service for a letterboxed copy;
        /// without it the CDN serves the file as uploaded.
        /// </summary>
        public static List<string> ParseGallery(string html)
        {
            var urls = new List<string>();
            if (string.IsNullOrEmpty(html)) return urls;

            var start = html.IndexOf("rgFullScreenshotURLs", StringComparison.Ordinal);
            if (start < 0) return urls;

            var end = html.IndexOf("];", start, StringComparison.Ordinal);
            var section = end > start ? html.Substring(start, end - start) : html.Substring(start);

            foreach (Match match in FullScreenshotPattern.Matches(section))
            {
                var url = match.Groups["url"].Value;
                var query = url.IndexOf('?');
                if (query >= 0) url = url.Substring(0, query);

                if (!urls.Contains(url)) urls.Add(url);
            }

            return urls;
        }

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
                var name = Decode(match.Groups["name"].Value);
                var url = match.Groups["url"].Value;
                if (authors.Exists(a => a.ProfileUrl == url)) continue;
                authors.Add(new ModAuthor { Name = name, ProfileUrl = url });
            }

            return authors;
        }

        private static void Add(List<ModRequirement> list, string id, string name)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (list.Exists(r => r.Id == id)) return;

            list.Add(new ModRequirement { Id = id, Name = Decode(name) });
        }

        private static string Decode(string value) =>
            string.IsNullOrEmpty(value) ? "" : WebUtility.HtmlDecode(value).Trim();
    }
}

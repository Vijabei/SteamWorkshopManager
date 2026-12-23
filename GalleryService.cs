using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    /// <summary>
    /// Saves the image gallery of a mod's Workshop page - the screenshots
    /// beyond the one preview the Web API returns. Archive mode only.
    ///
    /// The key-free API knows only the main preview, so the gallery is read
    /// from the Workshop page - usually read already by the requirement
    /// check - and then one request per image. That is many requests for a
    /// large collection, and Steam answers too many with a temporary block
    /// (HTTP 429). The option says so, the requests are spaced out, and on a
    /// block the remaining images are recorded as missing instead of
    /// hammering on. The record in the info file lets a later run fetch just
    /// those, and keeps an update from downloading the gallery again.
    ///
    /// It also depends on the page's markup and stops finding anything when
    /// Steam changes it. It then saves nothing; installing is not affected.
    /// </summary>
    public class GalleryService
    {
        /// <summary>Subfolder of a mod's folder that holds its gallery.</summary>
        public const string FolderName = "Workshop gallery";

        private const int DelayBetweenImagesMs = 400;

        private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };

        private readonly Logger logger;

        /// <summary>
        /// Set once Steam has refused a request as too many. Later mods of the
        /// same run then skip the gallery.
        /// </summary>
        public bool Blocked { get; private set; }

        /// <summary>
        /// Set once five Workshop pages in a row, with none read in between,
        /// were not in a layout this version reads - Steam has most likely
        /// changed them. Later mods of the run then ask for no page; images
        /// already known from the info file are still fetched.
        /// </summary>
        public bool PagesUnreadable { get; private set; }

        private int unrecognisedInRow;
        private bool anyPageRead;

        public GalleryService(Logger logger)
        {
            this.logger = logger;
        }

        /// <summary>The original-size URLs of the gallery images on a Workshop page, in page order.</summary>
        public static List<string> Parse(string html) => WorkshopPageParser.ParseGallery(html);

        /// <summary>
        /// Brings the gallery in a mod's folder up to date and returns the
        /// record of it for the info file. Never throws for a mod that has
        /// no gallery or whose gallery cannot be read - only cancellation
        /// propagates.
        ///
        /// Nothing already saved is downloaded again, and nothing is
        /// deleted: an image the author has since taken off the page stays
        /// in the archive. Images that fail are recorded as missing, so a
        /// later run fetches exactly those.
        ///
        /// With readPage the Workshop page is consulted for new images -
        /// unless the requirement check has read it in this session already,
        /// which costs nothing. Without it, only the images the record knows
        /// to be missing are fetched, which needs no page request at all;
        /// a mod whose page was never read is then read all the same.
        /// </summary>
        public async Task<GalleryRecord> SaveAsync(
            WorkshopItem mod, string modDir, GalleryRecord previous, bool readPage,
            CancellationToken cancellationToken)
        {
            var record = previous?.Copy() ?? new GalleryRecord();
            var directory = Path.Combine(modDir, FolderName);

            List<string> pageUrls = null;
            if (readPage || !record.Read)
            {
                pageUrls = mod.GalleryUrls;
                if (pageUrls == null)
                {
                    if (Blocked || PagesUnreadable) return record;

                    try
                    {
                        var page = await RequirementsService.FetchWorkshopPageAsync(mod.ModId, cancellationToken);
                        mod.ApplyPage(page);
                        pageUrls = page.GalleryUrls;
                        unrecognisedInRow = 0;
                        anyPageRead = true;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (UnrecognisedPageException ex)
                    {
                        // Left unread, so a later run reads it again
                        logger.Warning($"Could not read the Workshop page of mod {mod.ModId} for its gallery: {ex.Message}");
                        if (!anyPageRead && ++unrecognisedInRow >= 5 && !PagesUnreadable)
                        {
                            PagesUnreadable = true;
                            logger.Warning("Five Workshop pages in a row could not be read - Steam has probably changed " +
                                           "their layout. No more pages are asked for in this run.");
                        }
                        return record;
                    }
                    catch (Exception ex)
                    {
                        NoteFailure(mod, "read the Workshop page", ex);
                        return record;
                    }
                }

                // Folders archived before the record existed were numbered
                // in page order. Take those files over rather than download
                // the same images a second time.
                if (!record.Read) record.AdoptNumberedFiles(directory, pageUrls);

                record.Merge(pageUrls);
                record.Read = true;
            }

            // Missing images, and saved ones whose file has since been removed
            // by hand. What Steam no longer has is not asked for again.
            var todo = record.Entries.Where(e =>
                e.State == GalleryImageState.Missing ||
                (e.State == GalleryImageState.Saved && !File.Exists(Path.Combine(directory, e.FileName ?? ""))))
                .ToList();
            if (todo.Count == 0) return record;

            Directory.CreateDirectory(directory);

            int saved = 0;
            foreach (var entry in todo)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (Blocked)
                {
                    entry.State = GalleryImageState.Missing;
                    continue;
                }

                if (saved > 0) await Task.Delay(DelayBetweenImagesMs, cancellationToken);

                try
                {
                    var file = await SaveImageAsync(entry.Url, directory, entry.Number, cancellationToken);
                    if (file.Path != null)
                    {
                        entry.FileName = Path.GetFileName(file.Path);
                        entry.State = GalleryImageState.Saved;
                        saved++;
                    }
                    else
                    {
                        // Not an image format known here - retrying will not change that
                        entry.State = GalleryImageState.Gone;
                        logger.Warning($"Gallery image {entry.Number} of mod {mod.ModId} is in a format that was not recognised; not saved");
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Gone from the CDN: retrying cannot bring it back
                    entry.State = ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone }
                        ? GalleryImageState.Gone
                        : GalleryImageState.Missing;
                    NoteFailure(mod, $"save gallery image {entry.Number}", ex);
                }
            }

            logger.Info($"Gallery of mod {mod.ModId}: {saved} image(s) saved now, " +
                        $"{record.Count(GalleryImageState.Saved)} of {record.Entries.Count} on disk" +
                        (record.MissingCount > 0 ? $", {record.MissingCount} missing" : ""));
            return record;
        }

        private static async Task<(string Path, DateTime? Uploaded)> SaveImageAsync(
            string url, string directory, int number, CancellationToken cancellationToken)
        {
            var image = await FetchOriginalAsync(url, cancellationToken);
            if (image.Extension == null) return (null, null);

            var file = Path.Combine(directory, FileName(number, image.OriginalName, image.Extension));
            await File.WriteAllBytesAsync(file, image.Bytes, cancellationToken);
            ImageCache.StampDate(file, image.Uploaded);

            return (file, image.Uploaded);
        }

        /// <summary>
        /// Downloads an image from Steam's CDN as the original file: its bytes,
        /// the format they turn out to be (null if not an image format known
        /// here), the upload date the CDN reports and the uploader's file name.
        /// Pass the URL without the image service's query string to get the
        /// original rather than a resized copy. Throws on network and HTTP
        /// failures.
        /// </summary>
        internal static async Task<(byte[] Bytes, string Extension, DateTime? Uploaded, string OriginalName)> FetchOriginalAsync(
            string url, CancellationToken cancellationToken)
        {
            using var response = await HttpCalls.Run(() => http.GetAsync(url, cancellationToken), cancellationToken);
            response.EnsureSuccessStatusCode();

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);

            // The CDN serves the upload date, as for the preview image
            return (bytes, ImageCache.ExtensionFor(bytes),
                response.Content.Headers.LastModified?.UtcDateTime, OriginalName(response));
        }

        /// <summary>A CDN image URL without the image service's resize options.</summary>
        internal static string OriginalUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return url;
            var query = url.IndexOf('?');
            return query >= 0 ? url.Substring(0, query) : url;
        }

        /// <summary>
        /// The file name the author uploaded, which Steam still sends along.
        /// Worth keeping: it often holds the original capture date.
        /// </summary>
        private static string OriginalName(HttpResponseMessage response)
        {
            // Read raw: Steam ends the header with a stray ";", and .NET's
            // parser rejects the whole header for it.
            if (!response.Content.Headers.TryGetValues("Content-Disposition", out var values)) return "";
            return OriginalName(string.Join(";", values));
        }

        /// <summary>The file name in a Content-Disposition header, "" if none.</summary>
        internal static string OriginalName(string disposition)
        {
            if (string.IsNullOrEmpty(disposition)) return "";

            var encoded = Regex.Match(disposition, @"filename\*\s*=\s*[^']*'[^']*'(?<name>[^;]+)", RegexOptions.IgnoreCase);
            if (encoded.Success)
            {
                try
                {
                    return Uri.UnescapeDataString(encoded.Groups["name"].Value.Trim());
                }
                catch (Exception)
                {
                    // Badly encoded - try the plain form below
                }
            }

            var plain = Regex.Match(disposition, @"filename\s*=\s*""?(?<name>[^"";]+)", RegexOptions.IgnoreCase);
            return plain.Success ? plain.Groups["name"].Value.Trim() : "";
        }

        /// <summary>
        /// "01 - original name.jpg": numbered so the page order survives and
        /// two images with the same original name cannot collide.
        /// </summary>
        internal static string FileName(int number, string originalName, string extension)
        {
            var prefix = number.ToString("00");

            var stem = InstallationService.SanitiseFolderName(Path.GetFileNameWithoutExtension(originalName ?? ""));
            if (stem.Length > 100) stem = stem.Substring(0, 100).TrimEnd(' ', '.');

            return stem.Length == 0 ? prefix + extension : $"{prefix} - {stem}{extension}";
        }

        private void NoteFailure(WorkshopItem mod, string what, Exception ex)
        {
            if (ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
            {
                if (!Blocked)
                {
                    logger.Warning("Steam is refusing further requests for now (too many requests). " +
                                   "Gallery images are skipped for the rest of this run; the mods themselves " +
                                   "are installed as usual. Run it again later: only the missing images are fetched.");
                }
                Blocked = true;
                return;
            }

            logger.Warning($"Could not {what} for mod {mod.ModId}: {ex.Message}");
        }
    }

    public enum GalleryImageState
    {
        Saved,

        /// <summary>Not saved yet; a later run tries again.</summary>
        Missing,

        /// <summary>Steam no longer has it, or it is no image. Not retried.</summary>
        Gone
    }

    public class GalleryEntry
    {
        /// <summary>Position the image got when first seen; the file name starts with it.</summary>
        public int Number { get; set; }
        public GalleryImageState State { get; set; } = GalleryImageState.Missing;
        public string FileName { get; set; } = "";
        public string Url { get; set; } = "";
    }

    /// <summary>
    /// What is known about a mod's gallery, kept in its info file: every
    /// image the page has listed, the file it was saved as, and whether it
    /// is still missing. This is what lets a later run fetch only the
    /// images that failed, without asking for the Workshop page again.
    ///
    /// In the info file:
    ///   Gallery Read: yes
    ///   Gallery Dates: file dates as sent by Steam's image server - ...
    ///   Gallery Image: 01|saved|01 - screenshot.jpg|https://images.steamusercontent.com/ugc/...
    ///   Gallery Image: 02|missing||https://images.steamusercontent.com/ugc/...
    /// </summary>
    public class GalleryRecord
    {
        public const string ReadKey = "Gallery Read";
        public const string ImageKey = "Gallery Image";
        public const string DatesKey = "Gallery Dates";

        /// <summary>Every key of the record, for rewriting it in an info file.</summary>
        public static readonly string[] Keys = { ReadKey, DatesKey, ImageKey };

        /// <summary>
        /// Where the images' file dates come from. Steam's image server sends
        /// a date with each image, and for most it is the upload; for some
        /// it is evidently later - two images of a mod from 2017 came with a
        /// date in 2025, likely when Steam moved the files. The info file says
        /// so, rather than passing that date off as the upload.
        /// </summary>
        public const string DatesNote =
            "file dates as sent by Steam's image server - usually the upload, sometimes when Steam last stored the file";

        /// <summary>True once the page's gallery has been read for this mod.</summary>
        public bool Read { get; set; }

        public List<GalleryEntry> Entries { get; } = new();

        public int MissingCount => Count(GalleryImageState.Missing);

        public int Count(GalleryImageState state) => Entries.Count(e => e.State == state);

        public GalleryRecord Copy()
        {
            var copy = new GalleryRecord { Read = Read };
            foreach (var e in Entries)
            {
                copy.Entries.Add(new GalleryEntry { Number = e.Number, State = e.State, FileName = e.FileName, Url = e.Url });
            }
            return copy;
        }

        /// <summary>
        /// Adds the images the page lists that the record does not know yet,
        /// numbered after the highest number in use, so a file never gets a
        /// number another image already has.
        /// </summary>
        public void Merge(IEnumerable<string> pageUrls)
        {
            if (pageUrls == null) return;

            foreach (var url in pageUrls)
            {
                if (Entries.Any(e => e.Url == url)) continue;
                var number = Entries.Count == 0 ? 1 : Entries.Max(e => e.Number) + 1;
                Entries.Add(new GalleryEntry { Number = number, Url = url, State = GalleryImageState.Missing });
            }
        }

        /// <summary>
        /// Takes over gallery files saved before the record existed (1.3.1
        /// betas): those were named "NN - name" or "NN" in page order, so file
        /// NN is taken to be the page's image NN. Wrong only if the author
        /// reordered the gallery since - the image then exists twice rather
        /// than not at all.
        /// </summary>
        public void AdoptNumberedFiles(string directory, IReadOnlyList<string> pageUrls)
        {
            if (pageUrls == null || !Directory.Exists(directory)) return;

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var name = Path.GetFileName(file);
                var number = LeadingNumber(name);
                if (number < 1 || number > pageUrls.Count) continue;

                var url = pageUrls[number - 1];
                if (Entries.Any(e => e.Url == url || e.Number == number)) continue;

                Entries.Add(new GalleryEntry { Number = number, Url = url, FileName = name, State = GalleryImageState.Saved });
            }

            Entries.Sort((a, b) => a.Number.CompareTo(b.Number));
        }

        private static int LeadingNumber(string fileName)
        {
            int digits = 0;
            while (digits < fileName.Length && char.IsDigit(fileName[digits])) digits++;
            if (digits == 0 || digits > 4) return -1;

            var rest = fileName.Substring(digits);
            if (!(rest.StartsWith(" - ") || rest.StartsWith("."))) return -1;

            return int.Parse(fileName.Substring(0, digits), CultureInfo.InvariantCulture);
        }

        /// <summary>The record as info file lines, without line breaks.</summary>
        public IEnumerable<string> ToInfoLines()
        {
            yield return $"{ReadKey}: {(Read ? "yes" : "no")}";
            if (Entries.Any(e => e.State == GalleryImageState.Saved)) yield return $"{DatesKey}: {DatesNote}";

            foreach (var e in Entries.OrderBy(e => e.Number))
            {
                var state = e.State switch
                {
                    GalleryImageState.Saved => "saved",
                    GalleryImageState.Gone => "gone",
                    _ => "missing"
                };
                yield return $"{ImageKey}: {e.Number:00}|{state}|{e.FileName}|{e.Url}";
            }
        }

        /// <summary>
        /// Reads one info file line into the record. Returns false for a line
        /// that is not about the gallery.
        /// </summary>
        public bool ReadInfoLine(string key, string value)
        {
            if (key.Equals(ReadKey, StringComparison.OrdinalIgnoreCase))
            {
                Read = value.Equals("yes", StringComparison.OrdinalIgnoreCase);
                return true;
            }

            // A note for people reading the file; nothing to read back
            if (key.Equals(DatesKey, StringComparison.OrdinalIgnoreCase)) return true;

            if (!key.Equals(ImageKey, StringComparison.OrdinalIgnoreCase)) return false;

            // number|state|file name|url - the URL holds no "|", a file name
            // could, so the URL is taken from the end.
            var first = value.IndexOf('|');
            var second = first < 0 ? -1 : value.IndexOf('|', first + 1);
            var last = value.LastIndexOf('|');
            if (second < 0 || last <= second) return true;

            if (!int.TryParse(value.Substring(0, first).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
            {
                return true;
            }

            var state = value.Substring(first + 1, second - first - 1).Trim().ToLowerInvariant() switch
            {
                "saved" => GalleryImageState.Saved,
                "gone" => GalleryImageState.Gone,
                _ => GalleryImageState.Missing
            };

            Entries.Add(new GalleryEntry
            {
                Number = number,
                State = state,
                FileName = value.Substring(second + 1, last - second - 1).Trim(),
                Url = value.Substring(last + 1).Trim()
            });
            return true;
        }

        /// <summary>The gallery record in an info file, null if it has none.</summary>
        public static GalleryRecord FromInfoFile(string infoPath)
        {
            try
            {
                if (string.IsNullOrEmpty(infoPath) || !File.Exists(infoPath)) return null;

                var record = new GalleryRecord();
                var any = false;

                foreach (var line in File.ReadLines(infoPath))
                {
                    if (line.StartsWith("# Description", StringComparison.OrdinalIgnoreCase)) break;

                    var separator = line.IndexOf(':');
                    if (separator < 0) continue;

                    any |= record.ReadInfoLine(line.Substring(0, separator).Trim(), line.Substring(separator + 1).Trim());
                }

                return any ? record : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}

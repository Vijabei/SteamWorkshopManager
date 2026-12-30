using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace WorkshopManager
{
    public class InstallationProgress
    {
        public int TotalMods { get; set; }
        public int ProcessedMods { get; set; }
        public string CurrentOperation { get; set; }
        public int ProgressPercentage => TotalMods == 0 ? 0 : (ProcessedMods * 100) / TotalMods;
    }

    public class InstallationOptions
    {
        public bool CleanupWorkshopFiles { get; set; }
        public bool SkipInstalledMods { get; set; } = true;
        public int BatchSize { get; set; } = 30;
        public int MaxRetries { get; set; } = 2;

        /// <summary>Steam account SteamCMD is signed in with; empty for anonymous only.</summary>
        public string SteamAccount { get; set; } = "";

        /// <summary>When the account is used: SteamAccount.UseForFailed or SteamAccount.UseAlways.</summary>
        public string SteamAccountUse { get; set; } = WorkshopManager.SteamAccount.UseForFailed;

        /// <summary>
        /// Games whose mods are downloaded with the account from the start.
        /// The run adds those it finds out about.
        /// </summary>
        public ISet<string> GamesNeedingAccount { get; set; } = new HashSet<string>();
    }

    public class InstallationResult
    {
        public int Installed { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }

        /// <summary>True if SteamCMD could not sign in to the Steam account given - expired or never done.</summary>
        public bool AccountSignInFailed { get; set; }

        /// <summary>True if the Steam account was used for some downloads in this run.</summary>
        public bool AccountUsed { get; set; }

        /// <summary>
        /// Of the failed ones, those that were downloaded but could not be
        /// put in place - a file the game holds open, a folder without write
        /// access. A Steam login does not help with those.
        /// </summary>
        public int FailedAfterDownload { get; set; }

        /// <summary>Of the failed ones, those no longer on the Workshop.</summary>
        public int FailedRemoved { get; set; }

        /// <summary>Gallery images that could not be saved and are worth another try.</summary>
        public int GalleryImagesMissing { get; set; }

        /// <summary>Mods with at least one such image, or whose page could not be read for the gallery.</summary>
        public int GalleryModsIncomplete { get; set; }

        /// <summary>True if Steam refused requests as too many during the run.</summary>
        public bool SteamRefused { get; set; }

        /// <summary>True if the Workshop pages were not in a layout this version reads.</summary>
        public bool PagesUnreadable { get; set; }
    }

    /// <summary>
    /// Downloads workshop items via SteamCMD (in batches, with retries) and
    /// installs them into the per-game target directory.
    /// </summary>
    public class InstallationService
    {
        private readonly Logger logger;
        private readonly string steamCmdPath;
        private readonly string targetDir;
        private readonly ModLayout layout;

        /// <summary>
        /// Installed mods as found on disk. Built lazily and kept for the
        /// lifetime of this service, which is one installation run; every mod
        /// installed in the run is recorded in it as it goes.
        /// </summary>
        private InstalledIndex index = new();

        /// <summary>One per run, so a block by Steam is remembered across mods.</summary>
        private GalleryService gallery;

        public InstallationService(Logger logger, string steamCmdPath, string targetDir, ModLayout layout)
        {
            this.logger = logger;
            this.steamCmdPath = steamCmdPath;
            this.targetDir = targetDir;
            this.layout = layout ?? new ModLayout();
        }

        private string WorkshopContentBase => Path.Combine(
            Path.GetDirectoryName(steamCmdPath),
            "steamapps",
            "workshop",
            "content"
        );

        /// <summary>
        /// Resolves the install directory for a game: a per-game rule from
        /// the settings wins, otherwise the global target directory is used.
        /// </summary>
        public static string ResolveTargetDir(ModLayout layout, string defaultTargetDir, string appId)
        {
            if (layout?.GameRules != null &&
                !string.IsNullOrEmpty(appId) &&
                layout.GameRules.TryGetValue(appId, out var rule) &&
                !string.IsNullOrWhiteSpace(rule?.TargetDirectory))
            {
                return rule.TargetDirectory;
            }

            return defaultTargetDir;
        }

        /// <summary>
        /// Turns a Workshop title into something a file system accepts.
        /// Returns "" when nothing usable is left, so callers fall back to
        /// the mod id.
        /// </summary>
        public static string SanitiseFolderName(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";

            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(title.Length);

            foreach (var c in title)
            {
                // Control characters survive GetInvalidFileNameChars on some
                // platforms, and they have no business in a folder name.
                if (Array.IndexOf(invalid, c) >= 0 || char.IsControl(c)) builder.Append(' ');
                else builder.Append(c);
            }

            // Collapse the runs of spaces the replacements leave behind
            var name = Regex.Replace(builder.ToString(), @"\s+", " ").Trim();

            // Windows rejects a trailing dot or space, and very long names
            // break once the path around them grows.
            name = name.TrimEnd('.', ' ');
            if (name.Length > 100) name = name.Substring(0, 100).TrimEnd('.', ' ');

            return name;
        }

        /// <summary>
        /// Where a mod's existing installation is, or null if it is not
        /// installed below its game's install folder.
        /// </summary>
        public static InstallLocation FindInstalled(
            ModLayout layout, string defaultTargetDir, WorkshopItem mod, InstalledIndex index)
        {
            var gameTarget = ResolveTargetDir(layout, defaultTargetDir, mod.AppId);
            return index.Find(gameTarget, mod.ModId);
        }

        /// <summary>
        /// Decides where a mod is installed.
        ///
        /// A mod that is already installed is updated where it is, whatever
        /// the settings say now. Moving it would mean deleting the old copy,
        /// and a mod that belongs to two collections would hop between their
        /// folders. New settings therefore apply to mods installed from then
        /// on - the same rule folders named by title have always followed.
        /// </summary>
        public static InstallLocation PlanLocation(
            ModLayout layout, string defaultTargetDir, WorkshopItem mod, InstalledIndex index)
        {
            var gameTarget = ResolveTargetDir(layout, defaultTargetDir, mod.AppId);

            var existing = index.Find(gameTarget, mod.ModId);
            if (existing != null) return existing;

            var (baseDir, collection) = CollectionDir(layout, gameTarget, mod, index);

            return new InstallLocation
            {
                ModId = mod.ModId,
                BaseDir = baseDir,
                FolderName = NewFolderName(layout, mod, baseDir),
                InfoInside = layout?.InfoInside == true,
                CollectionTitle = collection,
                LinkedCollectionTitle = collection.Length > 0 ? mod.LinkedCollectionTitle : ""
            };
        }

        /// <summary>
        /// The folder a new mod goes into: a folder named after the
        /// collection it was added from, when that option is on, otherwise
        /// the game's install folder itself. A mod that came in through a
        /// linked collection goes one level further, into "[linked title]",
        /// so the collections stay apart. A mod added from an author's list
        /// goes into a folder named after the author (#13).
        /// </summary>
        private static (string Dir, string Collection) CollectionDir(
            ModLayout layout, string gameTarget, WorkshopItem mod, InstalledIndex index)
        {
            if (layout?.CollectionFolders != true) return (gameTarget, "");

            var name = SanitiseFolderName(mod.CollectionTitle);
            if (name.Length == 0) return (AuthorDir(gameTarget, mod, index), "");

            var dir = Path.Combine(gameTarget, name);

            // A mod named like the collection may already have that folder.
            // Mods must never end up inside another mod.
            if (index.IsModFolder(gameTarget, dir)) dir = Path.Combine(gameTarget, name + " (collection)");

            var linked = SanitiseFolderName(mod.LinkedCollectionTitle);
            if (linked.Length > 0)
            {
                var linkedDir = Path.Combine(dir, $"[{linked}]");
                if (index.IsModFolder(gameTarget, linkedDir)) linkedDir = Path.Combine(dir, $"[{linked}] (collection)");
                dir = linkedDir;
            }

            return (dir, mod.CollectionTitle);
        }

        private static string AuthorDir(string gameTarget, WorkshopItem mod, InstalledIndex index)
        {
            var name = SanitiseFolderName(mod.AuthorFolder);
            if (name.Length == 0) return gameTarget;

            var dir = Path.Combine(gameTarget, name);
            return index.IsModFolder(gameTarget, dir) ? Path.Combine(gameTarget, name + " (author)") : dir;
        }

        /// <summary>
        /// The name for a new mod's own folder. The id is the default because
        /// games and this app identify mods by it; titles are for people who
        /// archive mods.
        /// </summary>
        private static string NewFolderName(ModLayout layout, WorkshopItem mod, string baseDir)
        {
            if (layout?.FoldersByTitle != true) return mod.ModId;

            var name = SanitiseFolderName(mod.Title);
            if (name.Length == 0) return mod.ModId;

            // Titles are not unique, and this mod is not installed yet - so a
            // folder of that name belongs to something else. Keep them apart
            // rather than merging two mods into one folder.
            if (Directory.Exists(Path.Combine(baseDir, name))) return $"{name} [{mod.ModId}]";

            return name;
        }

        /// <summary>
        /// Stamps a freshly installed mod with the dates the Workshop reports
        /// instead of the moment SteamCMD happened to write the files.
        ///
        /// Steam does not transmit the authors' original file dates - every
        /// download carries the time it was written - so this is the closest
        /// truthful answer available: the date this version was published.
        /// </summary>
        private void ApplyWorkshopDates(string root, WorkshopItem mod)
        {
            if (mod.TimeUpdated <= 0 || !Directory.Exists(root)) return;

            var updated = DateTimeOffset.FromUnixTimeSeconds(mod.TimeUpdated).UtcDateTime;
            var created = mod.TimeCreated > 0
                ? DateTimeOffset.FromUnixTimeSeconds(mod.TimeCreated).UtcDateTime
                : updated;

            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    File.SetCreationTimeUtc(file, created);
                    File.SetLastWriteTimeUtc(file, updated);
                }

                // Directories last: writing a file inside one updates its own
                // timestamp again, so stamping them first would be undone.
                foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories))
                {
                    Directory.SetCreationTimeUtc(dir, created);
                    Directory.SetLastWriteTimeUtc(dir, updated);
                }

                Directory.SetCreationTimeUtc(root, created);
                Directory.SetLastWriteTimeUtc(root, updated);
            }
            catch (Exception ex)
            {
                // Not worth failing an installation over - the mod is on disk
                logger.Warning($"Could not apply the workshop dates to {root}: {ex.Message}");
            }
        }

        /// <summary>
        /// Reads the "Time Updated" unix timestamp from a mod info file.
        /// Returns null for legacy info files that don't carry it.
        /// </summary>
        public static long? GetInstalledTimeUpdated(string infoFilePath)
        {
            try
            {
                if (!File.Exists(infoFilePath)) return null;

                foreach (var line in File.ReadAllLines(infoFilePath))
                {
                    if (line.StartsWith("Time Updated:", StringComparison.OrdinalIgnoreCase) &&
                        long.TryParse(line.Substring("Time Updated:".Length).Trim(),
                            NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
                    {
                        return value;
                    }
                }
            }
            catch
            {
                // Unreadable info file -> treat as unknown
            }

            return null;
        }

        /// <summary>
        /// Reads a mod_&lt;id&gt;.info file back into a WorkshopItem.
        /// Returns null if the file carries no workshop id. Tolerates the
        /// shorter info files written by earlier versions, which have no
        /// tags, preview URL or description.
        /// </summary>
        public static WorkshopItem ReadInfoFile(string infoFilePath)
        {
            try
            {
                var item = new WorkshopItem { Status = WorkshopItemStatus.Installed };
                var description = new List<string>();
                bool inDescription = false;

                foreach (var line in File.ReadAllLines(infoFilePath))
                {
                    if (line.StartsWith("# Description", StringComparison.OrdinalIgnoreCase))
                    {
                        inDescription = true;
                        continue;
                    }

                    if (inDescription)
                    {
                        description.Add(line);
                        continue;
                    }

                    // Split on the first colon only - values such as the
                    // preview URL contain colons themselves.
                    int separator = line.IndexOf(':');
                    if (separator < 0 || line.StartsWith("#")) continue;

                    var key = line.Substring(0, separator).Trim();
                    var value = line.Substring(separator + 1).Trim();

                    switch (key.ToLowerInvariant())
                    {
                        case "steam workshop id": item.ModId = value; break;
                        case "game id": item.AppId = value; break;
                        case "title": item.Title = value; break;
                        case "collection": item.CollectionTitle = value; break;
                        case "linked collection": item.LinkedCollectionTitle = value; break;
                        case "tags": item.Tags = value; break;
                        case "preview image": item.PreviewUrl = value; break;
                        case "author id": item.Creator = value; break;
                        case "content manifest": item.ContentManifest = value; break;
                        case "created by": AddAuthor(item.Authors, value); break;
                        case "requires mod": AddRequirement(item.RequiredMods, value); break;
                        case "requires dlc": AddRequirement(item.RequiredDlc, value); break;
                        case "requirements checked":
                            item.RequirementsChecked = value.Equals("yes", StringComparison.OrdinalIgnoreCase);
                            break;
                        case "time updated":
                            if (long.TryParse(value, NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out var updated))
                            {
                                item.TimeUpdated = updated;
                            }
                            break;
                        case "time created":
                            if (long.TryParse(value, NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out var created))
                            {
                                item.TimeCreated = created;
                            }
                            break;
                    }
                }

                if (string.IsNullOrEmpty(item.ModId)) return null;

                item.Description = string.Join(Environment.NewLine, description).Trim();
                if (string.IsNullOrEmpty(item.Title)) item.Title = $"Mod {item.ModId}";

                return item;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Parses an "id|name" or "id|name|link" requirement line from an
        /// info file. Earlier versions wrote no link; a name may contain "|"
        /// itself, so the link is only split off when it looks like one.
        /// </summary>
        private static void AddRequirement(List<ModRequirement> target, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;

            var parts = value.Split('|', 2);
            var id = parts[0].Trim();
            if (id.Length == 0) return;

            var name = parts.Length > 1 ? parts[1] : "";
            var link = name.LastIndexOf("|http", StringComparison.OrdinalIgnoreCase);
            if (link >= 0) name = name.Substring(0, link);

            target.Add(new ModRequirement
            {
                Id = id,
                Name = name.Trim()
            });
        }

        /// <summary>Parses a "name|profile link" author line from an info file.</summary>
        private static void AddAuthor(List<ModAuthor> target, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;

            var link = value.LastIndexOf("|http", StringComparison.OrdinalIgnoreCase);
            target.Add(link >= 0
                ? new ModAuthor { Name = value.Substring(0, link).Trim(), ProfileUrl = value.Substring(link + 1).Trim() }
                : new ModAuthor { Name = value.Trim() });
        }

        /// <summary>
        /// Collects every mod installed under the configured target
        /// directories by reading the mod_&lt;id&gt;.info files written at
        /// install time. Works entirely offline.
        /// </summary>
        public static List<WorkshopItem> LoadInstalledMods(ModLayout layout, string defaultTargetDir)
        {
            var directories = new List<string>();
            if (!string.IsNullOrWhiteSpace(defaultTargetDir)) directories.Add(defaultTargetDir);

            if (layout?.GameRules != null)
            {
                foreach (var rule in layout.GameRules.Values)
                {
                    if (!string.IsNullOrWhiteSpace(rule?.TargetDirectory))
                    {
                        directories.Add(rule.TargetDirectory);
                    }
                }
            }

            var mods = new List<WorkshopItem>();
            var seen = new HashSet<string>();
            var index = new InstalledIndex();

            foreach (var directory in directories.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                // Includes info files inside mod folders and collection folders
                foreach (var location in index.All(directory))
                {
                    var item = ReadInfoFile(location.InfoPath);
                    if (item != null && seen.Add(item.ModId)) mods.Add(item);
                }
            }

            return mods;
        }

        public async Task<InstallationResult> InstallModsAsync(
            IReadOnlyList<WorkshopItem> mods,
            InstallationOptions options,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken,
            Action<WorkshopItem> statusChanged = null)
        {
            var result = new InstallationResult();
            var installProgress = new InstallationProgress { TotalMods = mods.Count };
            var processedGameIds = new HashSet<string>();
            var pending = new List<WorkshopItem>();

            // The disk may have changed since this service was created
            index = new InstalledIndex();
            gallery = layout.Gallery ? new GalleryService(logger) : null;

            // The message is built after the counter is raised, so a message
            // can name the number of mods finished including this one. Passing
            // a ready-made string would report the count from before it.
            void ReportProcessed(Func<string> describe)
            {
                installProgress.ProcessedMods++;
                installProgress.CurrentOperation = describe();
                progress.Report(installProgress);
            }

            try
            {
                // First the collections' own details (#7). They do not depend
                // on any download, and a run that skips every mod as already
                // installed still brings an older archive up to date.
                if (layout.IsArchive && layout.CollectionFolders)
                {
                    await ArchiveCollectionsAsync(mods, cancellationToken);
                }

                // Pre-filter: mods without a game id can't be downloaded;
                // already installed mods are skipped on request.
                foreach (var mod in mods)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // Gone from the Workshop: Steam tells nothing about it any
                    // more, not even its game, and nothing can bring it back.
                    // It keeps its "Removed from Steam" row; a login would not help.
                    if (mod.Status == WorkshopItemStatus.Removed)
                    {
                        logger.Warning($"Mod {mod.ModId} is no longer on the Workshop and cannot be downloaded");
                        result.Failed++;
                        result.FailedRemoved++;
                        ReportProcessed(() => $"Skipped mod {mod.ModId} (no longer on the Workshop)");
                        continue;
                    }

                    if (string.IsNullOrEmpty(mod.AppId))
                    {
                        mod.Status = WorkshopItemStatus.Failed;
                        statusChanged?.Invoke(mod);
                        logger.Error($"Mod {mod.ModId} has no game id and cannot be downloaded");
                        result.Failed++;
                        ReportProcessed(() => $"Skipped mod {mod.ModId} (no game id)");
                        continue;
                    }

                    processedGameIds.Add(mod.AppId);

                    if (options.SkipInstalledMods &&
                        mod.Status != WorkshopItemStatus.UpdateAvailable &&
                        FindInstalled(layout, targetDir, mod, index) != null)
                    {
                        mod.Status = WorkshopItemStatus.Skipped;
                        statusChanged?.Invoke(mod);
                        logger.Info($"Skipping already installed mod {mod.ModId} ({mod.Title})");
                        result.Skipped++;
                        ReportProcessed(() => $"Skipped installed mod {mod.ModId}");
                        continue;
                    }

                    pending.Add(mod);
                }

                // Download and install in batches to keep SteamCMD sessions
                // short (large sessions tend to run into timeouts).
                int batchSize = Math.Max(1, options.BatchSize);
                for (int offset = 0; offset < pending.Count; offset += batchSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var batch = pending.Skip(offset).Take(batchSize).ToList();
                    await DownloadBatchAsync(batch, options, result, installProgress, progress,
                        cancellationToken, statusChanged);

                    foreach (var mod in batch)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (mod.Status == WorkshopItemStatus.Failed)
                        {
                            result.Failed++;
                            ReportProcessed(() => $"Download failed for mod {mod.ModId}");
                            continue;
                        }

                        await InstallModAsync(mod, result, cancellationToken);
                        statusChanged?.Invoke(mod);

                        // Downloaded is not installed: copying into place can
                        // still fail - a file the game holds open, say.
                        if (mod.Status == WorkshopItemStatus.Failed)
                        {
                            result.Failed++;
                            result.FailedAfterDownload++;
                            ReportProcessed(() => $"Installing failed for mod {mod.ModId}");
                            continue;
                        }

                        result.Installed++;
                        ReportProcessed(() => $"Installed {installProgress.ProcessedMods} of {installProgress.TotalMods} mods");
                    }
                }

                // Mods skipped as installed still get what their archive lacks:
                // gallery images that failed last time, requirements that
                // were not known then. Only the missing parts are fetched.
                var skipped = mods.Where(m => m.Status == WorkshopItemStatus.Skipped).ToList();
                if (skipped.Count > 0)
                {
                    await CompleteInstalledAsync(skipped, installProgress, progress, result, cancellationToken);
                }

                if (options.CleanupWorkshopFiles)
                {
                    await CleanupWorkshopFilesAsync(processedGameIds, cancellationToken);
                }

                result.SteamRefused = gallery?.Blocked == true;
                result.PagesUnreadable = gallery?.PagesUnreadable == true;

                logger.Info($"Installation finished: {result.Installed} installed, " +
                            $"{result.Skipped} skipped, {result.Failed} failed");
                return result;
            }
            catch (OperationCanceledException)
            {
                logger.Warning("Installation was cancelled by user");
                ResetUnfinished(mods, statusChanged);
                throw;
            }
            catch (Exception ex)
            {
                logger.Error($"Installation failed: {ex.Message}");
                ResetUnfinished(mods, statusChanged);
                throw;
            }
        }

        /// <summary>
        /// Puts mods that a stopped run left "Downloading" or "Downloaded"
        /// back to "Pending".
        /// Nothing else would: the status refresh leaves a downloading row
        /// alone, so after Cancel such rows kept saying "Downloading" until
        /// the list was loaded again. Returns how many were reset.
        /// </summary>
        public static int ResetUnfinished(IEnumerable<WorkshopItem> mods, Action<WorkshopItem> statusChanged = null)
        {
            var reset = 0;
            foreach (var mod in mods)
            {
                if (mod.Status is not (WorkshopItemStatus.Downloading or WorkshopItemStatus.Downloaded)) continue;
                mod.Status = WorkshopItemStatus.Pending;
                statusChanged?.Invoke(mod);
                reset++;
            }
            return reset;
        }

        /// <summary>
        /// Downloads a batch. Mods of games known to need the Steam account
        /// go first and with it, in a SteamCMD run of their own: failing
        /// anonymously first costs about 15 s per mod and attempt.
        /// </summary>
        private async Task DownloadBatchAsync(
            List<WorkshopItem> batch,
            InstallationOptions options,
            InstallationResult result,
            InstallationProgress installProgress,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken,
            Action<WorkshopItem> statusChanged)
        {
            var always = options.SteamAccountUse == SteamAccount.UseAlways;
            var withAccount = always
                ? batch
                : batch.Where(mod => options.GamesNeedingAccount.Contains(mod.AppId)).ToList();
            var others = batch.Except(withAccount).ToList();

            foreach (var (mods, accountFirst) in new[] { (withAccount, true), (others, false) })
            {
                if (mods.Count == 0) continue;
                await DownloadGroupAsync(mods, accountFirst, options, result, installProgress, progress,
                    cancellationToken, statusChanged);
            }
        }

        private async Task DownloadGroupAsync(
            List<WorkshopItem> batch,
            bool accountFirst,
            InstallationOptions options,
            InstallationResult result,
            InstallationProgress installProgress,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken,
            Action<WorkshopItem> statusChanged)
        {
            var remaining = batch.ToList();
            var refused = new HashSet<string>();
            var maxRetries = options.MaxRetries;

            // The Steam account, if one is set and its sign-in has not failed
            // earlier in this run: from the start, or only for the mods that
            // could not be downloaded anonymously.
            var account = SteamAccount.IsValidName(options.SteamAccount) && !result.AccountSignInFailed
                ? options.SteamAccount
                : null;
            accountFirst = accountFirst && account != null;
            if (accountFirst) result.AccountUsed = true;

            // The row says "Downloaded" as soon as SteamCMD reports the mod
            void ItemDownloaded(string modId)
            {
                var mod = remaining.FirstOrDefault(m => m.ModId == modId);
                if (mod == null || mod.Status != WorkshopItemStatus.Downloading) return;

                mod.Status = WorkshopItemStatus.Downloaded;
                statusChanged?.Invoke(mod);
                installProgress.CurrentOperation =
                    $"Downloaded {batch.Count(m => m.Status == WorkshopItemStatus.Downloaded)} of {batch.Count} mods via SteamCMD...";
                progress.Report(installProgress);
            }

            for (int attempt = 0; attempt <= maxRetries && remaining.Count > 0; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (attempt > 0)
                {
                    logger.Warning($"Retrying {remaining.Count} incomplete downloads (attempt {attempt + 1})");
                    await Task.Delay(2000, cancellationToken);
                }

                foreach (var mod in remaining)
                {
                    mod.Status = WorkshopItemStatus.Downloading;
                    statusChanged?.Invoke(mod);
                }

                installProgress.CurrentOperation = $"Downloading {remaining.Count} mods via SteamCMD...";
                progress.Report(installProgress);

                foreach (var appId in ForgetStaleWorkshopState(Path.GetDirectoryName(steamCmdPath), remaining))
                {
                    logger.Warning($"SteamCMD's record for game {appId} listed mods whose files are gone (for instance " +
                                   "after \"Clean up workshop files\"); removed it, so they are downloaded again");
                }

                if (!await RunSteamCmdAsync(CollectionService.GenerateScript(remaining, accountFirst ? account : null),
                        accountFirst ? account : null, cancellationToken, ItemDownloaded, refused))
                {
                    // The sign-in failed, so nothing was downloaded: the same
                    // attempt again anonymously, and the rest of the run too
                    NoteSignInFailed(result);
                    accountFirst = false;
                    account = null;
                    attempt--;
                    continue;
                }

                remaining = remaining.Where(mod => !DownloadSucceeded(mod)).ToList();
            }

            // Mods SteamCMD could not fetch anonymously: once more, signed in
            var triedWithAccount = accountFirst;
            if (remaining.Count > 0 && account != null && !accountFirst && !result.AccountSignInFailed)
            {
                cancellationToken.ThrowIfCancellationRequested();
                logger.Info($"Trying {remaining.Count} mod(s) again with the Steam account set in the settings");
                installProgress.CurrentOperation = $"Downloading {remaining.Count} mods with your Steam account...";
                progress.Report(installProgress);
                result.AccountUsed = true;
                triedWithAccount = true;

                var failedWithout = remaining;
                foreach (var mod in remaining)
                {
                    mod.Status = WorkshopItemStatus.Downloading;
                    statusChanged?.Invoke(mod);
                }

                ForgetStaleWorkshopState(Path.GetDirectoryName(steamCmdPath), remaining);
                if (await RunSteamCmdAsync(CollectionService.GenerateScript(remaining, account), account, cancellationToken, ItemDownloaded))
                {
                    remaining = remaining.Where(mod => !DownloadSucceeded(mod)).ToList();
                    LearnAccountGames(options, batch, failedWithout, remaining, refused);
                }
                else
                {
                    NoteSignInFailed(result);
                }
            }

            foreach (var mod in remaining)
            {
                mod.Status = WorkshopItemStatus.Failed;
                statusChanged?.Invoke(mod);
                logger.Error($"Download failed for mod {mod.ModId} ({mod.Title}) after retries. " +
                             (triedWithAccount && !result.AccountSignInFailed
                                 ? "It failed with the Steam account as well: the account may not own the game, or the item is no longer available."
                                 : "The item may require a Steam login or is no longer available."));
            }
        }

        /// <summary>
        /// Remembers the games whose mods Steam refused anonymously and gave
        /// out with the account. Not a game that also had a mod come through
        /// anonymously: there the account is not what made the difference.
        /// </summary>
        private void LearnAccountGames(InstallationOptions options, List<WorkshopItem> batch,
            List<WorkshopItem> failedWithout, List<WorkshopItem> stillFailed, HashSet<string> refused)
        {
            var games = failedWithout.Except(stillFailed)
                .Where(mod => refused.Contains(mod.ModId))
                .Select(mod => mod.AppId)
                .Except(batch.Except(failedWithout).Select(mod => mod.AppId))
                .ToList();

            foreach (var game in games)
            {
                if (!options.GamesNeedingAccount.Add(game)) continue;
                logger.Info($"Mods of game {game} need the Steam account; from now on they are downloaded with it from the start");
            }
        }

        private void NoteSignInFailed(InstallationResult result)
        {
            if (result.AccountSignInFailed) return;
            result.AccountSignInFailed = true;
            logger.Warning("SteamCMD could not sign in to the Steam account set in the settings - the sign-in has " +
                           "expired or was never made. Sign in again under Settings > Downloading. " +
                           "The rest of this run does without the account.");
        }

        /// <summary>
        /// SteamCMD keeps a record per game, steamapps/workshop/appworkshop_&lt;appid&gt;.acf,
        /// of the mods it believes it has. When their files are gone - the
        /// "Clean up workshop files" option deletes them - it still answers
        /// "Success. Downloaded item" and downloads nothing, so every update
        /// or reinstall of such a mod failed (seen 2026-12-23). Before a
        /// download, the record of each game is removed if a mod about to be
        /// downloaded has no files: SteamCMD then fetches it and writes the
        /// record anew. Returns the games whose record was removed.
        /// </summary>
        public static List<string> ForgetStaleWorkshopState(string steamCmdDir, IEnumerable<WorkshopItem> mods)
        {
            var forgotten = new List<string>();
            if (string.IsNullOrEmpty(steamCmdDir)) return forgotten;

            var workshopDir = Path.Combine(steamCmdDir, "steamapps", "workshop");
            foreach (var game in mods.Where(m => !string.IsNullOrEmpty(m.AppId)).GroupBy(m => m.AppId))
            {
                var record = Path.Combine(workshopDir, $"appworkshop_{game.Key}.acf");
                if (!File.Exists(record)) continue;

                // Only a mod the record lists as there, while its files are
                // gone, makes SteamCMD skip it. A mod about to be downloaded
                // for the first time has no files either, but is not in the
                // record - checking for missing files alone threw the record
                // away before every batch, with a warning that was not true.
                string listed;
                try
                {
                    listed = File.ReadAllText(record);
                }
                catch (Exception)
                {
                    continue;
                }

                // Only the "installed" list counts: SteamCMD also notes a mod
                // it merely tried - a failed download - under its details,
                // and such a mod has no files for good reason (seen
                // 2026-12-24 with game 4348910).
                var installed = InstalledSection(listed);

                var anyStale = game.Any(m =>
                {
                    if (installed.IndexOf($"\"{m.ModId}\"", StringComparison.Ordinal) < 0) return false;
                    var dir = Path.Combine(workshopDir, "content", game.Key, m.ModId);
                    return !Directory.Exists(dir) || !Directory.EnumerateFileSystemEntries(dir).Any();
                });
                if (!anyStale) continue;

                try
                {
                    File.Delete(record);
                    forgotten.Add(game.Key);
                }
                catch (Exception)
                {
                    // Then SteamCMD may skip the mod again; the run reports it as failed
                }
            }
            return forgotten;
        }

        /// <summary>
        /// The "WorkshopItemsInstalled" block of an appworkshop_&lt;appid&gt;.acf
        /// file - the mods SteamCMD takes for downloaded - or "" if there is none.
        /// </summary>
        internal static string InstalledSection(string record)
        {
            var key = record.IndexOf("\"WorkshopItemsInstalled\"", StringComparison.Ordinal);
            if (key < 0) return "";
            var open = record.IndexOf('{', key);
            if (open < 0) return "";

            var depth = 0;
            for (int i = open; i < record.Length; i++)
            {
                if (record[i] == '{') depth++;
                else if (record[i] == '}' && --depth == 0) return record.Substring(open, i - open + 1);
            }
            return record.Substring(open);
        }

        private bool DownloadSucceeded(WorkshopItem mod)
        {
            var dir = Path.Combine(WorkshopContentBase, mod.AppId, mod.ModId);
            return Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any();
        }

        /// <summary>
        /// Runs a SteamCMD script. False if SteamCMD could not sign in to the
        /// given account; with no account, always true. Calls
        /// <paramref name="itemDownloaded"/> with the id of each mod SteamCMD
        /// reports as downloaded, while it runs, and collects the ids of those
        /// Steam refused in <paramref name="refused"/>.
        /// </summary>
        private async Task<bool> RunSteamCmdAsync(string scriptContent, string account, CancellationToken cancellationToken,
            Action<string> itemDownloaded = null, HashSet<string> refused = null)
        {
            var signInFailed = false;
            string scriptPath = Path.Combine(Path.GetTempPath(), $"workshop_script_{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(scriptPath, scriptContent, cancellationToken);

            try
            {
                logger.Info("Starting SteamCMD...");

                using var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = steamCmdPath,
                        Arguments = $"+runscript \"{scriptPath}\"",
                        WorkingDirectory = Path.GetDirectoryName(steamCmdPath),
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    },
                    EnableRaisingEvents = true
                };

                var tcs = new TaskCompletionSource<bool>();

                process.OutputDataReceived += (s, e) =>
                {
                    if (string.IsNullOrEmpty(e.Data)) return;
                    if (account != null && SteamAccount.IsSignInFailure(e.Data)) signInFailed = true;

                    // The account name stays out of the log, which people show to others
                    logger.Info($"SteamCMD: {SteamAccount.Mask(e.Data, account)}");

                    if (refused != null && SteamAccount.RefusedItem(e.Data) is { } refusedId) lock (refused) refused.Add(refusedId);
                    if (itemDownloaded != null && SteamAccount.DownloadedItem(e.Data) is { } id) itemDownloaded(id);
                };

                process.Exited += (s, e) => tcs.TrySetResult(true);

                using (cancellationToken.Register(() =>
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                        tcs.TrySetCanceled();
                    }
                    catch { }
                }))
                {
                    process.Start();
                    process.BeginOutputReadLine();

                    await tcs.Task;

                    // SteamCMD frequently exits non-zero even when downloads
                    // succeeded; success is verified per mod on disk instead.
                    if (process.ExitCode != 0)
                    {
                        logger.Warning($"SteamCMD exited with code {process.ExitCode}; verifying downloads on disk");
                    }
                }
            }
            finally
            {
                try { File.Delete(scriptPath); } catch { }
            }
            return !signInFailed;
        }

        private async Task InstallModAsync(WorkshopItem mod, InstallationResult result, CancellationToken cancellationToken)
        {
            // Known outside the try, so a cancelled run can still record a
            // mod whose files are already in place (see the catch below)
            InstallLocation location = null;
            GalleryRecord previousGallery = null;
            string gameTarget = null;
            string installedTo = null;
            var infoWritten = false;

            try
            {
                logger.Info($"Installing mod {mod.ModId} ({mod.Title})...");

                string sourceDir = Path.Combine(WorkshopContentBase, mod.AppId, mod.ModId);
                gameTarget = ResolveTargetDir(layout, targetDir, mod.AppId);

                location = PlanLocation(layout, targetDir, mod, index);
                Directory.CreateDirectory(location.BaseDir);

                // Read before the folder is replaced: the info file may sit inside it
                // Kept even with the gallery option off now, so the record of
                // what an earlier run saved is not lost on an update.
                previousGallery = layout.IsArchive ? GalleryRecord.FromInfoFile(location.InfoPath) : null;

                // Some games (e.g. mods shipping a "mods" folder) expect the
                // folder contents merged into the target; everything else is
                // installed as its own subfolder.
                // An archive keeps every mod in a folder of its own instead.
                string modsSubDir = Path.Combine(sourceDir, "mods");
                bool merged = layout.MergeModsFolder && Directory.Exists(modsSubDir);

                // Merged mods have no folder of their own to hold the info file
                if (merged) location.InfoInside = false;

                await Task.Run(() =>
                {
                    if (merged)
                    {
                        // The mod brings its own layout; the folder names in
                        // there are the game's business, not ours. Merged into
                        // a shared folder, it cannot be replaced as a whole,
                        // so files removed by an update stay behind here.
                        CopyDirectory(modsSubDir, location.BaseDir, cancellationToken);
                    }
                    else
                    {
                        ReplaceDirectory(sourceDir, location.ModDir, cancellationToken,
                            keepFolder: layout.IsArchive ? GalleryService.FolderName : null);
                        installedTo = location.ModDir;
                    }
                }, cancellationToken);

                // The order matters: files are added to the mod's folder
                // first - extras, then the info file if it lives in there -
                // because creating a file changes its folder's date, and the
                // dates are set last.
                (string Path, DateTime? Uploaded) preview = (null, null);
                GalleryRecord galleryRecord = installedTo != null ? previousGallery : null;
                if (installedTo != null)
                {
                    preview = await AddArchiveExtrasAsync(installedTo, mod, cancellationToken);
                    if (gallery != null)
                    {
                        galleryRecord = await gallery.SaveAsync(mod, installedTo, previousGallery, readPage: true, cancellationToken);
                        CountGallery(galleryRecord, result);
                    }
                }

                await WriteInfoFileAsync(location, mod, layout.WorkshopDates, galleryRecord, cancellationToken);
                infoWritten = true;
                index.Record(gameTarget, location);

                if (installedTo != null && layout.WorkshopDates)
                {
                    // Every gallery image carries the day it was uploaded -
                    // the kept ones from earlier runs as much as the new ones.
                    // That is the truer date for a picture, so it survives the
                    // stamping. Changing a file's date leaves its folder's alone.
                    var galleryDates = FileDates(Path.Combine(installedTo, GalleryService.FolderName));

                    ApplyWorkshopDates(installedTo, mod);

                    if (preview.Path != null) ImageCache.StampDate(preview.Path, preview.Uploaded);
                    RestoreFileDates(galleryDates);
                }

                mod.Status = WorkshopItemStatus.Installed;
                logger.Info($"Mod {mod.ModId} installed successfully");
            }
            catch (OperationCanceledException)
            {
                // Stopped after the mod's files were put in place - while its
                // gallery was being fetched, say. Without an info file the
                // next run would take the folder for someone else's and
                // archive the mod a second time beside it. Recorded as it
                // stands instead: the next run sees it installed and fetches
                // only the gallery images still missing.
                if (installedTo != null && !infoWritten) RecordStoppedInstall(mod, location, gameTarget, previousGallery);
                throw;
            }
            catch (Exception ex)
            {
                mod.Status = WorkshopItemStatus.Failed;
                logger.Error($"Error installing mod {mod.ModId}: {ex.Message}");
            }
        }

        /// <summary>
        /// Writes the info file of a mod whose files are in place but whose
        /// run was stopped before it was finished. The gallery record is the
        /// one from before the run, or none: images saved meanwhile are taken
        /// over by their numbers on the next run, as for archives from before
        /// the record existed.
        /// </summary>
        private void RecordStoppedInstall(WorkshopItem mod, InstallLocation location, string gameTarget,
            GalleryRecord previousGallery)
        {
            try
            {
                WriteInfoFileAsync(location, mod, layout.WorkshopDates, previousGallery, CancellationToken.None)
                    .GetAwaiter().GetResult();
                index.Record(gameTarget, location);
                logger.Warning($"Mod {mod.ModId} was stopped after its files were in place; recorded as installed, " +
                               "the next run completes what is missing");
            }
            catch (Exception ex)
            {
                logger.Warning($"Mod {mod.ModId} was stopped after its files were in place, and could not be recorded: {ex.Message}");
            }
        }

        /// <summary>
        /// Removes the raw workshop downloads for all games that were part of
        /// this run (not just the last one, which was a bug in earlier versions).
        /// </summary>
        private async Task CleanupWorkshopFilesAsync(IEnumerable<string> gameIds, CancellationToken cancellationToken)
        {
            logger.Info("Cleaning up workshop files...");

            if (!Directory.Exists(WorkshopContentBase))
            {
                logger.Warning("Workshop directory not found for cleanup");
                return;
            }

            foreach (var gameId in gameIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string gameDir = Path.Combine(WorkshopContentBase, gameId);
                if (!Directory.Exists(gameDir))
                {
                    logger.Warning($"Game directory {gameId} not found for cleanup");
                    continue;
                }

                try
                {
                    await Task.Run(() =>
                    {
                        // Delete contents of the game directory but keep the
                        // directory itself
                        foreach (var item in Directory.GetFileSystemEntries(gameDir))
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            if (Directory.Exists(item))
                            {
                                Directory.Delete(item, true);
                            }
                            else
                            {
                                File.Delete(item);
                            }
                        }
                    }, cancellationToken);

                    // Without its files SteamCMD's record of the game is wrong,
                    // and it would skip these mods next time; let it start over.
                    var record = Path.Combine(Path.GetDirectoryName(steamCmdPath), "steamapps", "workshop",
                        $"appworkshop_{gameId}.acf");
                    if (File.Exists(record)) File.Delete(record);

                    logger.Info($"Workshop content for game {gameId} cleaned up successfully");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.Error($"Failed to cleanup workshop content for game {gameId}: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Writes the mod_&lt;id&gt;.info file, beside the mod's folder or
        /// inside it.
        ///
        /// The description is archived here on purpose: once an item is
        /// removed from the Workshop its metadata can no longer be fetched, so
        /// it has to be captured at install time. One line per requirement
        /// keeps names containing separators harmless and makes the file
        /// readable by hand.
        ///
        /// With Workshop dates the file is dated by the Workshop too, so it
        /// leaves out the local installation date: the file would otherwise
        /// contradict its own date, and that date says when this copy was
        /// made rather than anything about the mod. Nothing reads the line
        /// back; the library keeps its own record of first installation.
        /// </summary>
        private static async Task WriteInfoFileAsync(
            InstallLocation location, WorkshopItem mod, bool workshopDates,
            GalleryRecord gallery, CancellationToken cancellationToken)
        {
            location.TimeUpdated = mod.TimeUpdated;

            var text = new StringBuilder();
            void Line(string line) => text.Append(line).Append('\n');

            Line("# Mod Info");
            Line($"Steam Workshop ID: {mod.ModId}");
            Line($"Game ID: {mod.AppId}");
            if (!string.IsNullOrEmpty(mod.AppId)) Line($"Game Store Page: {WorkshopItem.StoreUrlOf(mod.AppId)}");
            Line($"Title: {mod.Title}");
            Line($"Folder: {location.FolderName}");
            // Lets the app find this file again when it is not beside
            // the mod folder, where older versions always put it.
            Line($"Info Inside Folder: {(location.InfoInside ? "yes" : "no")}");
            Line($"Collection: {location.CollectionTitle}");
            var collectionPage = PageOfCollection(mod.Collection, location.CollectionTitle);
            if (collectionPage != null) Line($"Collection Page: {collectionPage}");
            Line($"Linked Collection: {location.LinkedCollectionTitle}");
            var linkedPage = PageOfCollection(mod.LinkedCollection, location.LinkedCollectionTitle);
            if (linkedPage != null) Line($"Linked Collection Page: {linkedPage}");
            Line($"Time Updated: {mod.TimeUpdated}");
            Line($"Time Updated (readable): {mod.TimeUpdatedText}");
            Line($"Time Created: {mod.TimeCreated}");
            Line($"Time Created (readable): {mod.TimeCreatedText}");
            if (mod.FileSize > 0)
            {
                Line($"File Size: {mod.FileSize}");
                Line($"File Size (readable): {mod.FileSizeText}");
            }
            // Changes with every update, so it names the exact version kept here
            if (!string.IsNullOrEmpty(mod.ContentManifest)) Line($"Content Manifest: {mod.ContentManifest}");
            if (!string.IsNullOrEmpty(mod.Creator))
            {
                Line($"Author ID: {mod.Creator}");
                Line($"Author Profile: https://steamcommunity.com/profiles/{mod.Creator}");
            }
            foreach (var author in mod.Authors) Line($"Created By: {author.Name}|{author.ProfileUrl}");
            Line($"Tags: {mod.Tags}");
            Line($"Preview Image: {mod.PreviewUrl}");
            Line($"Workshop Page: {mod.WorkshopUrl}");
            Line($"Requirements Checked: {(mod.RequirementsChecked ? "yes" : "no")}");
            foreach (var r in mod.RequiredMods) Line($"Requires Mod: {r.Id}|{r.Name}|{WorkshopItem.WorkshopUrlOf(r.Id)}");
            foreach (var r in mod.RequiredDlc) Line($"Requires DLC: {r.Id}|{r.Name}|{WorkshopItem.StoreUrlOf(r.Id)}");
            if (gallery != null)
            {
                foreach (var line in gallery.ToInfoLines()) Line(line);
            }
            Line($"Written By: Workshop Manager {UpdateService.GetCurrentVersion()}");
            // Local time, in the same form as the other dates in the file -
            // not in the form of the Windows language setting
            if (!workshopDates) Line($"Installation Date: {DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)}");
            Line("");
            Line("# Description");
            text.Append(mod.Description);

            await File.WriteAllTextAsync(location.InfoPath, text.ToString(), cancellationToken);
        }

        /// <summary>
        /// The Workshop page of the collection a mod was filed under, if the
        /// collection it came from in this session is that one. A mod kept
        /// where an earlier collection put it gets no link to the current one.
        /// </summary>
        private static string PageOfCollection(CollectionNode node, string filedUnder)
        {
            if (node == null || string.IsNullOrEmpty(filedUnder)) return null;
            return node.Title == filedUnder ? node.WorkshopUrl : null;
        }

        /// <summary>
        /// Rewrites the given keys of an existing info file and leaves every
        /// other line as it is - for a mod that was not installed again, whose
        /// file must keep describing the version on disk. Lines with those
        /// keys are dropped and the new ones put where the first of them was,
        /// or else before the description. With keepDates the file keeps its
        /// dates, as everything stamped with Workshop dates must.
        /// </summary>
        internal static void UpdateInfoLines(string infoPath, IReadOnlyCollection<string> keys,
            IEnumerable<string> newLines, bool keepDates)
        {
            var created = File.GetCreationTimeUtc(infoPath);
            var written = File.GetLastWriteTimeUtc(infoPath);

            // Only the header is touched. The description is kept byte for
            // byte as Steam delivered it - with its "\r\n" line endings, which
            // splitting it into lines and joining them again used to drop.
            var text = File.ReadAllText(infoPath);
            int descriptionStart;
            if (text.StartsWith("# Description", StringComparison.OrdinalIgnoreCase))
            {
                descriptionStart = 0;
            }
            else
            {
                var at = text.IndexOf("\n# Description", StringComparison.OrdinalIgnoreCase);
                descriptionStart = at < 0 ? text.Length : at + 1;
            }

            var lines = text.Substring(0, descriptionStart).Split('\n').ToList();
            var tail = text.Substring(descriptionStart);

            int insertAt = -1;
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var separator = lines[i].IndexOf(':');
                if (separator < 0) continue;

                var key = lines[i].Substring(0, separator).Trim();
                if (!keys.Any(k => k.Equals(key, StringComparison.OrdinalIgnoreCase))) continue;

                lines.RemoveAt(i);
                insertAt = i;
            }

            if (insertAt < 0)
            {
                // Before the blank line(s) that separate the description,
                // and before the empty piece a final "\n" leaves
                insertAt = lines.Count;
                while (insertAt > 0 && lines[insertAt - 1].TrimEnd('\r').Length == 0) insertAt--;
            }

            lines.InsertRange(insertAt, newLines);

            // Written in place, as the app writes info files: "\n" endings in
            // the header, and no new file that would change the folder's date.
            File.WriteAllText(infoPath, string.Join("\n", lines) + tail);

            if (!keepDates) return;
            File.SetCreationTimeUtc(infoPath, created);
            File.SetLastWriteTimeUtc(infoPath, written);
        }

        /// <summary>
        /// Files directly in a folder with both their dates; empty if the
        /// folder is not there. Both, because a file someone put there
        /// themselves has a creation date of its own - put back as it was,
        /// not set to the modification date.
        /// </summary>
        private static List<(string File, DateTime Created, DateTime Modified)> FileDates(string directory)
        {
            var dates = new List<(string, DateTime, DateTime)>();
            if (!Directory.Exists(directory)) return dates;

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                dates.Add((file, File.GetCreationTimeUtc(file), File.GetLastWriteTimeUtc(file)));
            }
            return dates;
        }

        /// <summary>Puts dates taken with FileDates back; a file that cannot be touched keeps what it has.</summary>
        private static void RestoreFileDates(IEnumerable<(string File, DateTime Created, DateTime Modified)> dates)
        {
            foreach (var (file, created, modified) in dates)
            {
                try
                {
                    File.SetCreationTimeUtc(file, created);
                    File.SetLastWriteTimeUtc(file, modified);
                }
                catch (Exception)
                {
                    // A date is not worth failing an installation over
                }
            }
        }

        private static void CountGallery(GalleryRecord record, InstallationResult result)
        {
            if (record == null) return;

            if (!record.Read || record.MissingCount > 0) result.GalleryModsIncomplete++;
            result.GalleryImagesMissing += record.MissingCount;
        }

        /// <summary>
        /// Completes the archive of mods that are installed already, without
        /// installing them again: gallery images still missing, and the
        /// requirements when the info file was written before they were known.
        /// Only what is missing is fetched; a gallery whose page has been read
        /// once needs no page request for that.
        ///
        /// Used for the mods a run skips, and on its own to try the missing
        /// gallery images again.
        /// </summary>
        public async Task<InstallationResult> CompleteInstalledAsync(
            IReadOnlyList<WorkshopItem> mods, CancellationToken cancellationToken)
        {
            var result = new InstallationResult();
            index = new InstalledIndex();
            gallery = layout.Gallery ? new GalleryService(logger) : null;

            await CompleteInstalledAsync(mods, null, null, result, cancellationToken);

            result.SteamRefused = gallery?.Blocked == true;
                result.PagesUnreadable = gallery?.PagesUnreadable == true;
            return result;
        }

        private async Task CompleteInstalledAsync(
            IReadOnlyList<WorkshopItem> mods, InstallationProgress installProgress,
            IProgress<InstallationProgress> progress, InstallationResult result,
            CancellationToken cancellationToken)
        {
            for (int i = 0; i < mods.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var mod = mods[i];
                var location = FindInstalled(layout, targetDir, mod, index);
                if (location == null || !File.Exists(location.InfoPath)) continue;

                try
                {
                    await CompleteOneAsync(mod, location, result, cancellationToken, () =>
                    {
                        if (progress == null || installProgress == null) return;
                        installProgress.CurrentOperation = $"Completing the archive of {mod.Title} ({i + 1} of {mods.Count})";
                        progress.Report(installProgress);
                    });
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.Warning($"Could not complete the archive of mod {mod.ModId}: {ex.Message}");
                }
            }
        }

        private async Task CompleteOneAsync(
            WorkshopItem mod, InstallLocation location, InstallationResult result,
            CancellationToken cancellationToken, Action reportStart)
        {
            // The gallery first: if it has to read the Workshop page, the
            // requirements come with it and are recorded below as well.
            if (gallery != null) await CompleteGalleryAsync(mod, location, result, cancellationToken, reportStart);

            // Requirements learned since the file was written, or required
            // mods renamed since - the file would otherwise keep a name the
            // mod's author dropped long ago.
            var onDisk = ReadInfoFile(location.InfoPath);
            if (mod.RequirementsChecked && onDisk != null &&
                (!onDisk.RequirementsChecked || !RequirementLines(onDisk).SequenceEqual(RequirementLines(mod))))
            {
                var learned = !onDisk.RequirementsChecked;
                UpdateInfoLines(location.InfoPath,
                    new[] { "Requirements Checked", "Requires Mod", "Requires DLC" },
                    RequirementLines(mod), layout.WorkshopDates);
                logger.Info(learned
                    ? $"Recorded the requirements of installed mod {mod.ModId} in its info file"
                    : $"Updated the requirements of installed mod {mod.ModId} in its info file");
            }
        }

        private async Task CompleteGalleryAsync(
            WorkshopItem mod, InstallLocation location, InstallationResult result,
            CancellationToken cancellationToken, Action reportStart)
        {
            var modDir = location.ModDir;
            if (!Directory.Exists(modDir) || SamePath(modDir, location.BaseDir)) return;

            var previous = GalleryRecord.FromInfoFile(location.InfoPath);
            if (previous != null && previous.Read && previous.MissingCount == 0 &&
                previous.Entries.Where(e => e.State == GalleryImageState.Saved)
                    .All(e => File.Exists(Path.Combine(modDir, GalleryService.FolderName, e.FileName))))
            {
                return;
            }

            reportStart();

            // Adding files changes the dates of the folders they go into;
            // the archive's folders keep the dates they were given.
            var galleryDir = Path.Combine(modDir, GalleryService.FolderName);
            var modDirDates = (Directory.GetCreationTimeUtc(modDir), Directory.GetLastWriteTimeUtc(modDir));
            var galleryExisted = Directory.Exists(galleryDir);
            var galleryDirDates = galleryExisted
                ? (Directory.GetCreationTimeUtc(galleryDir), Directory.GetLastWriteTimeUtc(galleryDir))
                : default;

            var record = await gallery.SaveAsync(mod, modDir, previous, readPage: false, cancellationToken);
            CountGallery(record, result);

            UpdateInfoLines(location.InfoPath, GalleryRecord.Keys,
                record.ToInfoLines(), layout.WorkshopDates);

            if (!layout.WorkshopDates) return;

            try
            {
                Directory.SetCreationTimeUtc(modDir, modDirDates.Item1);
                Directory.SetLastWriteTimeUtc(modDir, modDirDates.Item2);

                if (galleryExisted)
                {
                    Directory.SetCreationTimeUtc(galleryDir, galleryDirDates.Item1);
                    Directory.SetLastWriteTimeUtc(galleryDir, galleryDirDates.Item2);
                }
                else if (Directory.Exists(galleryDir))
                {
                    // New, so it takes the mod's dates like every folder in it
                    Directory.SetCreationTimeUtc(galleryDir, modDirDates.Item1);
                    Directory.SetLastWriteTimeUtc(galleryDir, modDirDates.Item2);
                }
            }
            catch (Exception ex)
            {
                logger.Warning($"Could not restore the folder dates of {modDir}: {ex.Message}");
            }
        }

        private static IEnumerable<string> RequirementLines(WorkshopItem mod)
        {
            yield return $"Requirements Checked: {(mod.RequirementsChecked ? "yes" : "no")}";
            foreach (var r in mod.RequiredMods) yield return $"Requires Mod: {r.Id}|{r.Name}|{WorkshopItem.WorkshopUrlOf(r.Id)}";
            foreach (var r in mod.RequiredDlc) yield return $"Requires DLC: {r.Id}|{r.Name}|{WorkshopItem.StoreUrlOf(r.Id)}";
        }

        private static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar),
                          Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Adds the optional archive files to a mod's folder: the preview
        /// image and a shortcut to the Workshop page. Neither is worth
        /// failing an installation over, so problems are only logged.
        /// Returns where the preview went, so its date can be restored after
        /// the folder has been stamped.
        /// </summary>
        private async Task<(string Path, DateTime? Uploaded)> AddArchiveExtrasAsync(
            string modDir, WorkshopItem mod, CancellationToken cancellationToken)
        {
            (string Path, DateTime? Uploaded) preview = (null, null);

            if (layout.WorkshopLink)
            {
                try
                {
                    await File.WriteAllTextAsync(
                        Path.Combine(modDir, WorkshopLinkFileName),
                        "[InternetShortcut]\r\nURL=" + mod.WorkshopUrl + "\r\n",
                        cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.Warning($"Could not create the Workshop link for mod {mod.ModId}: {ex.Message}");
                }
            }

            if (layout.PreviewImage)
            {
                if (string.IsNullOrWhiteSpace(mod.PreviewUrl))
                {
                    logger.Info($"Mod {mod.ModId} has no preview image to save");
                }
                else
                {
                    try
                    {
                        preview = await ImageCache.SaveOriginalAsync(mod.ModId, mod.PreviewUrl, modDir, cancellationToken);
                        if (preview.Path == null)
                        {
                            logger.Warning($"The preview of mod {mod.ModId} is in a format that was not recognised; not saved");
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.Warning($"Could not save the preview image of mod {mod.ModId}: {ex.Message}");
                    }
                }
            }

            return preview;
        }

        private async Task ArchiveCollectionsAsync(IReadOnlyList<WorkshopItem> mods, CancellationToken cancellationToken)
        {
            var folders = CollectionArchive.PlanFolders(mods, mod => PlanLocation(layout, targetDir, mod, index));
            if (folders.Count == 0) return;

            var linkedInRun = folders.Where(f => f.Value.Parent != null).Select(f => f.Key).ToList();
            var archive = new CollectionArchive(logger, layout);

            foreach (var (node, (directory, parent)) in folders)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await archive.SaveAsync(node, parent, directory, linkedInRun, cancellationToken);
            }
        }

        /// <summary>Name of the shortcut to the Workshop page in a mod folder.</summary>
        public const string WorkshopLinkFileName = "Workshop page.url";

        /// <summary>
        /// Installs a fresh copy of a mod in place of the old one.
        ///
        /// Copying over the old folder would leave behind every file the
        /// author removed in an update - a stale assembly is enough to break a
        /// mod. The new copy is assembled beside the old one first and only
        /// swapped in once it is complete, so a failed or cancelled copy
        /// leaves the installed version untouched.
        ///
        /// Only call this for a folder that belongs to this one mod.
        /// </summary>
        private void ReplaceDirectory(string sourceDir, string destDir, CancellationToken cancellationToken,
            string keepFolder = null)
        {
            var staging = destDir + ".installing";
            var previous = destDir + ".previous";

            // Left over from a run that was killed halfway
            DeleteIfExists(staging);
            DeleteIfExists(previous);

            Directory.CreateDirectory(staging);
            try
            {
                CopyDirectory(sourceDir, staging, cancellationToken);
            }
            catch
            {
                TryDelete(staging);
                throw;
            }

            if (Directory.Exists(destDir))
            {
                // A rename either succeeds as a whole or not at all. Deleting
                // first could stop halfway on a locked file - say, the game is
                // running - and leave a half-deleted mod behind.
                try
                {
                    Directory.Move(destDir, previous);
                }
                catch
                {
                    TryDelete(staging);
                    throw;
                }
            }

            try
            {
                Directory.Move(staging, destDir);
            }
            catch
            {
                // Put the old version back rather than leave nothing at all
                if (Directory.Exists(previous) && !Directory.Exists(destDir)) Directory.Move(previous, destDir);
                TryDelete(staging);
                throw;
            }

            if (keepFolder != null && !CarryOver(Path.Combine(previous, keepFolder), Path.Combine(destDir, keepFolder)))
            {
                // Deleting the old copy now would delete what the archive
                // was meant to keep. Leave it for the user to rescue.
                logger.Warning($"Installed, but the previous version stays at {previous}: " +
                               $"its \"{keepFolder}\" folder could not be moved into the new one");
                return;
            }

            try
            {
                DeleteIfExists(previous);
            }
            catch (Exception ex)
            {
                // The new version is in place; the old copy is only clutter
                logger.Warning($"Installed, but could not remove the previous version at {previous}: {ex.Message}");
            }
        }

        /// <summary>
        /// Moves a folder the archive added - the gallery - from the
        /// previous version of a mod into the new one, so an update does not
        /// throw away images the Workshop may no longer have. Files the new
        /// version brings itself are left alone. Returns false if anything
        /// could not be moved.
        /// </summary>
        private bool CarryOver(string from, string to)
        {
            if (!Directory.Exists(from)) return true;

            try
            {
                if (!Directory.Exists(to))
                {
                    Directory.Move(from, to);
                    return true;
                }

                var complete = true;
                foreach (var file in Directory.EnumerateFiles(from))
                {
                    var target = Path.Combine(to, Path.GetFileName(file));
                    if (File.Exists(target)) continue;

                    try
                    {
                        File.Move(file, target);
                    }
                    catch (Exception ex)
                    {
                        complete = false;
                        logger.Warning($"Could not keep {file}: {ex.Message}");
                    }
                }
                return complete;
            }
            catch (Exception ex)
            {
                logger.Warning($"Could not keep {from}: {ex.Message}");
                return false;
            }
        }

        private static void DeleteIfExists(string directory)
        {
            if (!Directory.Exists(directory)) return;

            // Directory.Delete refuses read-only files, and mods occasionally
            // ship some.
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                }
            }

            Directory.Delete(directory, recursive: true);
        }

        /// <summary>Cleanup on an error path: must not hide the original error.</summary>
        private static void TryDelete(string directory)
        {
            try { DeleteIfExists(directory); } catch { }
        }

        private void CopyDirectory(string sourceDir, string destinationDir, CancellationToken cancellationToken)
        {
            try
            {
                foreach (var file in Directory.GetFiles(sourceDir))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string fileName = Path.GetFileName(file);
                    string destFile = Path.Combine(destinationDir, fileName);
                    File.Copy(file, destFile, true);
                }

                foreach (var dir in Directory.GetDirectories(sourceDir))
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string dirName = Path.GetFileName(dir);
                    string destDir = Path.Combine(destinationDir, dirName);
                    Directory.CreateDirectory(destDir);
                    CopyDirectory(dir, destDir, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new IOException($"Error copying directory: {ex.Message}", ex);
            }
        }
    }
}
